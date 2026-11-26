"""Character voices (Sarvam TTS): request shape, caching, budget, failures, the /speak endpoint. No network."""

import asyncio
import base64
import json

import httpx
from fastapi.testclient import TestClient

from brain.app import create_app
from brain.config import Settings, load_settings
from brain.voice import SarvamVoice, clip_text

WAV = b"RIFF" + b"\x00" * 40


def fake_sarvam(log, status=200, audio=WAV):
    def handler(request: httpx.Request) -> httpx.Response:
        log.append({"url": str(request.url), "key": request.headers.get("api-subscription-key"),
                    "body": json.loads(request.content)})
        if status != 200:
            return httpx.Response(status, json={"error": {"message": "bad key SECRET"}})
        return httpx.Response(200, json={"request_id": "r1", "audios": [base64.b64encode(audio).decode()]})
    return handler


def run(coro):
    return asyncio.run(coro)


def voice_with(handler, tmp_path=None, **kw):
    client = httpx.AsyncClient(transport=httpx.MockTransport(handler))
    return SarvamVoice("SECRET", client, cache_dir=tmp_path, **kw), client


def test_request_shape_and_voices(tmp_path):
    log = []
    v, _ = voice_with(fake_sarvam(log), tmp_path)
    assert run(v.speak("Kabir", "The bridge comes first.")) == WAV
    req = log[0]
    assert req["url"] == "https://api.sarvam.ai/text-to-speech" and req["key"] == "SECRET"
    assert req["body"]["speaker"] == "kabir" and req["body"]["language_code"] == "en-IN"
    assert req["body"]["model"] == "bulbul:v3" and req["body"]["output_audio_codec"] == "wav"
    run(v.speak("Aria", "On it!"))
    run(v.speak("Narrator", "The storm gathers."))
    assert [r["body"]["speaker"] for r in log[1:]] == ["priya", "anand"]


def test_each_line_is_paid_for_once(tmp_path):
    log = []
    v, _ = voice_with(fake_sarvam(log), tmp_path)
    for _ in range(3):
        assert run(v.speak("Meera", "Got it.")) == WAV
    assert len(log) == 1 and v.stats.cache_hits == 2
    # a fresh service reuses the cache on disk
    v2, _ = voice_with(fake_sarvam(log), tmp_path)
    assert run(v2.speak("Meera", "Got it.")) == WAV and len(log) == 1


def test_budget_per_minute(tmp_path):
    log = []
    v, _ = voice_with(fake_sarvam(log), tmp_path, chars_per_minute=30)
    assert run(v.speak("Aria", "Twenty characters!!")) == WAV
    assert run(v.speak("Aria", "Another twenty chars")) is None
    assert v.stats.skipped_budget == 1 and len(log) == 1


def test_failures_return_none_and_hide_the_key(tmp_path):
    log = []
    v, _ = voice_with(fake_sarvam(log, status=403), tmp_path)
    assert run(v.speak("Kabir", "Hello.")) is None
    assert v.stats.failures == 1 and "SECRET" not in (v.stats.last_error or "")
    v2, _ = voice_with(fake_sarvam(log, audio=b"not audio"), tmp_path)
    assert run(v2.speak("Kabir", "Hello again.")) is None
    assert run(v2.speak("Nobody", "Hi")) is None


def test_long_lines_are_cut_at_a_sentence():
    text = "First sentence here. " * 30
    out = clip_text(text, 100)
    assert len(out) <= 100 and out.endswith(".")
    assert clip_text("<b>Bold</b>   spaced   text") == "Bold spaced text"


def test_speak_endpoint(tmp_path):
    with TestClient(create_app(Settings())) as c:                 # no key: voices off
        assert c.post("/speak", json={"role": "Aria", "text": "Hi"}).status_code == 204
        assert c.get("/health").json()["voice"] == "off"
    log = []
    v, _ = voice_with(fake_sarvam(log), tmp_path)
    with TestClient(create_app(Settings(), voice=v)) as c:
        r = c.post("/speak", json={"role": "Meera", "text": "The snares come first."})
        assert r.status_code == 200 and r.headers["content-type"] == "audio/wav" and r.content == WAV
        assert c.get("/health").json()["voice"] == "sarvam:bulbul:v3"
        assert c.post("/speak", json={"role": "Bob", "text": "Hi"}).status_code == 422


def test_settings_voice(tmp_path):
    env = tmp_path / ".env"
    env.write_text("SARVAM_API_KEY=xyz\nVOICE_ARIA=simran\n", encoding="utf-8")
    s = load_settings(env={}, env_file=env)
    assert s.has_voice and ("Aria", "simran") in s.voice_speakers and "xyz" not in repr(s)
    assert not load_settings(env={}, env_file=tmp_path / "none.env").has_voice
