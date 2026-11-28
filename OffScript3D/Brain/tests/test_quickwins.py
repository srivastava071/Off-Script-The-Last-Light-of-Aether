"""Quick wins: Hinglish replies and narration, teammates chatting (/banter) and voice input (/listen). No network."""

import asyncio
import json

import httpx
import pytest
from fastapi.testclient import TestClient

from brain.app import create_app
from brain.config import ProviderConfig, Settings
from brain.listen import Listener
from brain.llm import LLMError, LLMService
from brain.mock import mock_banter
from brain.prompts import banter_messages, direct_messages, parse_banter, parse_speak, talk_messages
from brain.schemas import BanterRequest
from tests.test_phase10 import Fake, direct, talk

WAV = b"RIFF" + b"\x00" * 200


def side(name, beliefs=None, carrying=None, t=60):
    return {"name": name, "doing": "walking to the bridge",
            "perception": {"place": "Broken Bridge", "time_seconds": t, "beliefs": beliefs or [], "carrying": carrying or []}}


def banter(language="en", **kw):
    return BanterRequest(place="Broken Bridge", a=side("Aria", **kw), b=side("Kabir", **kw), language=language)


def client(*answers, listener=None):
    llm = LLMService([Fake(answers)], max_calls_per_minute=50, max_retries=0) if answers else None
    return TestClient(create_app(Settings(), llm, listener=listener))


# ---------------------------------------------------------------- Hinglish

def test_hinglish_prompts_ask_for_roman_letters_and_devanagari():
    t = talk("kahan ho?")
    t.language = "hinglish"
    system = talk_messages(t)[0]["content"]
    assert "Roman" in system and '"speak"' in system and "Devanagari" in system
    assert '"speak"' not in talk_messages(talk("where are you?"))[0]["content"]
    d = direct()
    d.language = "hinglish"
    assert '"speak"' in direct_messages(d)[0]["content"]


def test_parse_speak():
    assert parse_speak('{"reply": "Bridge ready hai", "speak": "ब्रिज रेडी है", "action": "none"}') == "ब्रिज रेडी है"
    assert parse_speak('{"reply": "hi"}') is None
    assert parse_speak("not json") is None


def test_talk_returns_the_devanagari_line_only_in_hinglish():
    answer = '{"reply": "Main aa raha hoon.", "speak": "मैं आ रहा हूँ।", "action": "none"}'
    t = talk("jaldi aao")
    t.language = "hinglish"
    with client(answer) as c:
        r = c.post("/talk", json=t.model_dump()).json()
    assert (r["reply"], r["speak"]) == ("Main aa raha hoon.", "मैं आ रहा हूँ।")
    with client(answer) as c:
        r = c.post("/talk", json=talk("come quickly").model_dump()).json()
    assert r["speak"] is None


# ---------------------------------------------------------------- teammates chatting

def test_banter_prompt_uses_both_perceptions_and_forbids_inventing():
    req = banter(beliefs=["The Main Bridge over the ravine is broken; it needs timber and Kabir's tools."])
    system, user = (m["content"] for m in banter_messages(req))
    assert "never invent" in system and "Aria" in system and "Kabir" in system
    assert user.count("The Main Bridge over the ravine is broken") == 2


def test_parse_banter():
    assert parse_banter('{"a": "Bridge done?", "b": "Almost."}') == ("Bridge done?", "Almost.", None, None)
    assert parse_banter('{"a": "Only one line"}') is None
    assert parse_banter("nothing") is None
    long = parse_banter(json.dumps({"a": "x" * 500, "b": "y"}))
    assert len(long[0]) <= 120


def test_mock_banter_follows_what_they_believe():
    flood = banter(beliefs=["The chamber below the temple floods in 40 seconds."])
    assert "water" in " ".join(mock_banter(flood)).lower() or "sea" in " ".join(mock_banter(flood)).lower() \
        or "move" in " ".join(mock_banter(flood)).lower()
    bridge = banter(beliefs=["The Main Bridge over the ravine is broken; it needs timber and Kabir's tools."])
    assert "bridge" in " ".join(mock_banter(bridge)).lower()


def test_banter_endpoint():
    with client() as c:
        r = c.post("/banter", json=banter().model_dump()).json()
        assert r["source"] == "mock" and r["a_line"] and r["b_line"]
    with client('{"a": "Kabir, kitna time?", "b": "Do minute, bas.", "a_speak": "कबीर, कितना टाइम?", "b_speak": "दो मिनट, बस।"}') as c:
        r = c.post("/banter", json=banter(language="hinglish").model_dump()).json()
        assert (r["source"], r["a_line"], r["b_speak"]) == ("llm", "Kabir, kitna time?", "दो मिनट, बस।")
    with client(LLMError("down", retryable=False)) as c:
        r = c.post("/banter", json=banter().model_dump()).json()
        assert r["source"] == "fallback" and r["a_line"]


def test_banter_needs_two_different_explorers():
    with client() as c:
        bad = banter().model_dump()
        bad["b"]["name"] = "Aria"
        assert c.post("/banter", json=bad).status_code == 422


# ---------------------------------------------------------------- voice input

def make_listener(handler, sarvam="sk", groq=True, per_minute=12):
    http = httpx.AsyncClient(transport=httpx.MockTransport(handler))
    g = ProviderConfig(name="groq", base_url="https://api.groq.com/openai/v1", model="m", api_key="gk") if groq else None
    return Listener(http, sarvam_key=sarvam, groq=g, per_minute=per_minute)


def test_sarvam_request_shape_and_modes():
    seen = []

    def handler(request: httpx.Request):
        seen.append(request)
        return httpx.Response(200, json={"transcript": " Kabir,  fix the bridge ", "language_code": "en-IN"})

    lis = make_listener(handler)
    assert asyncio.run(lis.transcribe(WAV)) == ("Kabir, fix the bridge", "en-IN", "sarvam")
    asyncio.run(lis.transcribe(WAV, hinglish=True))
    first, second = (r.content.decode("latin-1") for r in seen)
    assert seen[0].url == "https://api.sarvam.ai/speech-to-text" and seen[0].headers["api-subscription-key"] == "sk"
    assert "saaras:v4" in first and "transcribe" in first and "en-IN" in first and "Meera" in first
    assert "translit" in second


def test_falls_back_to_groq_whisper():
    def handler(request: httpx.Request):
        if "sarvam" in str(request.url):
            return httpx.Response(503)
        assert request.headers["Authorization"] == "Bearer gk"
        return httpx.Response(200, json={"text": "follow me"})

    assert asyncio.run(make_listener(handler).transcribe(WAV)) == ("follow me", None, "groq")


def test_listener_off_bad_audio_and_budget():
    ok = lambda request: httpx.Response(200, json={"transcript": "wait", "language_code": "en-IN"})  # noqa: E731
    assert asyncio.run(make_listener(ok, sarvam="", groq=False).transcribe(WAV))[2] == "off"
    lis = make_listener(ok, per_minute=1)
    assert asyncio.run(lis.transcribe(b"not a wav"))[2] == "failed"
    assert asyncio.run(lis.transcribe(WAV))[2] == "sarvam"
    assert asyncio.run(lis.transcribe(WAV))[2] == "failed"           # over the per-minute budget


def test_listen_endpoint_and_health():
    def handler(request: httpx.Request):
        return httpx.Response(200, json={"transcript": "Meera, go to the temple", "language_code": "en-IN"})

    with client(listener=make_listener(handler)) as c:
        assert c.get("/health").json()["listen"] == "sarvam"
        r = c.post("/listen?lang=en", content=WAV, headers={"Content-Type": "audio/wav"}).json()
        assert (r["text"], r["source"]) == ("Meera, go to the temple", "sarvam")
    with client(listener=make_listener(handler, sarvam="", groq=False)) as c:
        assert c.post("/listen", content=WAV).json()["source"] == "off"
