"""The Brain service: the game posts a character's Perception and the options its rules allow; the Brain answers
with the option the character chooses (and a one-line thought).

    POST /decide   DecideRequest -> DecideResponse    (an explorer picks among its rules' options)
    POST /talk     TalkRequest   -> TalkResponse      (the player speaks on the radio; the explorer answers, may act)
    POST /direct   DirectRequest -> DirectResponse    (the Director picks the next camera move / twist, narrates)
    GET  /health   mode, providers, call statistics

It never blocks the game for long and never fails a request: if the LLM is slow, over budget, unavailable or
answers with something that isn't one of the options, the answer is the rules' default (source "fallback").
"""

from __future__ import annotations

import logging
import time
from contextlib import asynccontextmanager

import httpx
from fastapi import FastAPI

from brain.config import Settings, load_settings
from brain.llm import LLMService
from brain.listen import Listener
from brain.mock import mock_banter, mock_decide, mock_direct, mock_talk
from brain.prompts import (banter_messages, decide_messages, direct_messages, parse_banter, parse_choice, parse_speak,
                           parse_talk, talk_messages)
from brain.schemas import (BanterRequest, BanterResponse, DecideRequest, DecideResponse, DirectRequest, DirectResponse,
                           Health, ListenResponse, SpeakRequest, TalkRequest, TalkResponse)
from brain.voice import DEFAULT_VOICES, SarvamVoice, Voice
from brain.journal import Journal
from fastapi import Request, Response
from brain.config import BRAIN_ROOT

log = logging.getLogger("brain")


def make_voice(settings: Settings, client: httpx.AsyncClient) -> SarvamVoice | None:
    if not settings.has_voice:
        return None
    voices = dict(DEFAULT_VOICES)
    for role, speaker in settings.voice_speakers:
        voices[role] = Voice(speaker, voices.get(role, Voice(speaker)).pace)
    return SarvamVoice(settings.sarvam_api_key, client, model=settings.sarvam_model, language=settings.voice_language,
                       voices=voices, chars_per_minute=settings.voice_chars_per_minute,
                       cache_dir=BRAIN_ROOT / ".cache" / "tts")


def make_listener(settings: Settings, client: httpx.AsyncClient) -> Listener:
    groq = next((p for p in settings.providers if p.name == "groq"), None)
    return Listener(client, sarvam_key=settings.sarvam_api_key, groq=groq)


def create_app(settings: Settings | None = None, llm: LLMService | None = None,
               voice: SarvamVoice | None = None, listener: Listener | None = None) -> FastAPI:
    settings = settings or load_settings()

    @asynccontextmanager
    async def lifespan(app: FastAPI):
        client = httpx.AsyncClient()
        app.state.llm = llm if llm is not None else LLMService.from_settings(settings, client)
        app.state.voice = voice if voice is not None else make_voice(settings, client)
        app.state.listener = listener if listener is not None else make_listener(settings, client)
        log.info("Voices: %s", app.state.voice.label if app.state.voice else "off (no SARVAM_API_KEY)")
        mode = "live (" + ", ".join(settings.labels) + ")" if app.state.llm else "mock"
        log.info("Brain ready: %s", mode)
        yield
        await client.aclose()

    app = FastAPI(title="Off Script 3D — Brain", version="0.9", lifespan=lifespan)
    app.state.settings = settings
    app.state.mock_calls = 0
    app.state.journal = Journal(settings.data_dir)

    @app.get("/health", response_model=Health)
    async def health() -> Health:
        service: LLMService | None = app.state.llm
        stats = service.stats.as_dict() if service else {"mock_calls": app.state.mock_calls}
        v: SarvamVoice | None = app.state.voice
        return Health(mode="live" if service else "mock", providers=settings.labels if service else [], stats=stats,
                      voice=v.label if v else "off", voice_stats=v.stats.as_dict() if v else {},
                      listen=app.state.listener.label if getattr(app.state, "listener", None) else "off")

    # ------------------------------------------------------------------ Phase 11: the team journal

    @app.post("/runs")
    async def add_run(record: dict) -> dict:
        """A finished run's record: stored, the tested lesson judged, new lessons found."""
        if not isinstance(record.get("characters"), list) or "ending" not in record:
            return {"id": None, "verdict": "rejected: not a run record", "new_lessons": 0}
        return app.state.journal.add_run(record)

    @app.get("/journal")
    async def journal() -> dict:
        return app.state.journal.summary()

    @app.get("/journal/plan")
    async def journal_plan(test: int = 0, tag: str = "") -> dict:
        return {"lessons": app.state.journal.plan(bool(test))}

    @app.delete("/journal")
    async def journal_reset() -> dict:
        app.state.journal.reset()
        return {"status": "reset"}

    @app.post("/speak")
    async def speak(req: SpeakRequest) -> Response:
        """WAV audio of the line in the role's voice; 204 (no content) when voices are off or unavailable."""
        v: SarvamVoice | None = app.state.voice
        audio = await v.speak(req.role, req.text, req.language) if v else None
        if audio is None:
            return Response(status_code=204)
        return Response(content=audio, media_type="audio/wav")

    @app.post("/decide", response_model=DecideResponse)
    async def decide(req: DecideRequest) -> DecideResponse:
        start = time.monotonic()
        service: LLMService | None = app.state.llm
        if service is None:
            app.state.mock_calls += 1
            i, thought = mock_decide(req)
            return DecideResponse(choice=i, strategy=req.options[i].strategy, thought=thought, source="mock",
                                  latency_ms=int((time.monotonic() - start) * 1000))
        answer = await service.complete(decide_messages(req), max_tokens=160, temperature=0.5)
        if answer is None:
            return _fallback(req, start, "no LLM answer (budget, timeout or provider error)")
        parsed = parse_choice(answer.text, len(req.options))
        if parsed is None:
            return _fallback(req, start, "the answer didn't name one of the options")
        i, thought = parsed
        return DecideResponse(choice=i, strategy=req.options[i].strategy, thought=thought, source="llm",
                              provider=f"{answer.provider}:{answer.model}", latency_ms=answer.latency_ms)

    @app.post("/talk", response_model=TalkResponse)
    async def talk(req: TalkRequest) -> TalkResponse:
        start = time.monotonic()
        service: LLMService | None = app.state.llm
        if service is None:
            app.state.mock_calls += 1
            reply, action, value = mock_talk(req)
            return TalkResponse(reply=reply, action=action, value=value, source="mock",
                                latency_ms=int((time.monotonic() - start) * 1000))
        # the player is waiting for this one: more room for the answer than a background decision gets
        answer = await service.complete(talk_messages(req), max_tokens=320, temperature=0.7)
        parsed = parse_talk(answer.text, req) if answer else None
        if parsed is None:
            # no usable answer: a short in-character acknowledgement, nothing happens
            log.info("Radio reply fell back for %s: %s", req.character,
                     "no LLM answer (budget, timeout or provider error)" if answer is None
                     else "unusable answer: " + " ".join(answer.text.split())[:160])
            reply, action, value = mock_talk(req)
            return TalkResponse(reply=reply, action=action, value=value, source="fallback",
                                latency_ms=int((time.monotonic() - start) * 1000),
                                note="no LLM answer" if answer is None else "the answer wasn't usable")
        reply, action, value = parsed
        speak = parse_speak(answer.text) if req.language == "hinglish" else None
        return TalkResponse(reply=reply, speak=speak, action=action, value=value, source="llm",
                            provider=f"{answer.provider}:{answer.model}", latency_ms=answer.latency_ms)

    @app.post("/direct", response_model=DirectResponse)
    async def direct(req: DirectRequest) -> DirectResponse:
        start = time.monotonic()
        service: LLMService | None = app.state.llm
        if service is None:
            app.state.mock_calls += 1
            i, narration = mock_direct(req)
            return DirectResponse(choice=i, strategy=req.choices[i].strategy, narration=narration, source="mock",
                                  latency_ms=int((time.monotonic() - start) * 1000))
        answer = await service.complete(direct_messages(req), max_tokens=160, temperature=0.8)
        parsed = parse_choice(answer.text, len(req.choices), text_key="narration") if answer else None
        if parsed is None:
            i, narration = mock_direct(req)
            return DirectResponse(choice=i, strategy=req.choices[i].strategy, narration=narration, source="fallback",
                                  latency_ms=int((time.monotonic() - start) * 1000),
                                  note="no LLM answer" if answer is None else "the answer didn't name one of the choices")
        i, narration = parsed
        speak = parse_speak(answer.text) if req.language == "hinglish" else None
        return DirectResponse(choice=i, strategy=req.choices[i].strategy, narration=narration, speak=speak, source="llm",
                              provider=f"{answer.provider}:{answer.model}", latency_ms=answer.latency_ms)

    @app.post("/banter", response_model=BanterResponse)
    async def banter(req: BanterRequest) -> BanterResponse:
        """Two explorers meet and exchange a line each, from what each of them knows."""
        start = time.monotonic()
        service: LLMService | None = app.state.llm
        answer = await service.complete(banter_messages(req), max_tokens=220, temperature=0.9) if service else None
        parsed = parse_banter(answer.text) if answer else None
        if parsed is None:
            if service is None:
                app.state.mock_calls += 1
            a, b = mock_banter(req)
            return BanterResponse(a_line=a, b_line=b, source="mock" if service is None else "fallback",
                                  latency_ms=int((time.monotonic() - start) * 1000))
        a, b, a_speak, b_speak = parsed
        hindi = req.language == "hinglish"
        return BanterResponse(a_line=a, b_line=b, a_speak=a_speak if hindi else None, b_speak=b_speak if hindi else None,
                              source="llm", provider=f"{answer.provider}:{answer.model}", latency_ms=answer.latency_ms)

    @app.post("/listen", response_model=ListenResponse)
    async def listen(request: Request, lang: str = "en") -> ListenResponse:
        """The radio's microphone: a WAV recording in the body, what the player said back."""
        start = time.monotonic()
        wav = await request.body()
        text, language, source = await app.state.listener.transcribe(wav, hinglish=lang == "hinglish")
        return ListenResponse(text=text[:240], language=language, source=source,
                              latency_ms=int((time.monotonic() - start) * 1000))

    return app


def _fallback(req: DecideRequest, start: float, note: str) -> DecideResponse:
    return DecideResponse(choice=0, strategy=req.options[0].strategy, thought=None, source="fallback",
                          latency_ms=int((time.monotonic() - start) * 1000), note=note)
