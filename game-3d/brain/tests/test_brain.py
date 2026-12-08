"""Brain service tests: answer parsing, the mock, fallbacks, the provider chain and the budget. No network."""

import asyncio

import httpx
import pytest
from fastapi.testclient import TestClient

from brain.app import create_app
from brain.config import ProviderConfig, Settings, load_settings
from brain.llm import LLMError, LLMService, OpenAICompatibleProvider
from brain.mock import mock_decide
from brain.prompts import decide_messages, parse_choice
from brain.schemas import DecideRequest


def request(character="Kabir", options=None, **perception):
    options = options or [
        {"strategy": "gather_gear", "summary": "Pick up the brass gear at the harbour"},
        {"strategy": "repair_bridge", "summary": "Repair the broken bridge"},
        {"strategy": "regroup", "summary": "Meet the others at the lighthouse"},
    ]
    p = {"place": "Abandoned Harbour", "time_seconds": 12, "storm_in_seconds": 588,
         "carrying": ["toolkit"], "beliefs": ["The bridge is broken."]}
    p.update(perception)
    return DecideRequest(character=character, trigger="The run started.", perception=p, options=options)


# ---------------------------------------------------------------- parsing

@pytest.mark.parametrize("text,expected", [
    ('{"choice": 2, "thought": "The bridge first."}', (1, "The bridge first.")),
    ('<think>hmm, maybe 3</think>{"choice": 1, "thought": "Gear."}', (0, "Gear.")),
    ('Sure! {"choice": "3", "thought": "  Regroup   now. "}', (2, "Regroup now.")),
    ("2", (1, None)),
    ("Option 3.", (2, None)),
])
def test_parse_valid(text, expected):
    assert parse_choice(text, 3) == expected


@pytest.mark.parametrize("text", ['{"choice": 4}', '{"choice": 0}', "I will swim to the temple.", "", '{"choice": "x"}', "12"])
def test_parse_rejects_anything_not_an_option(text):
    assert parse_choice(text, 3) is None


def test_thought_is_limited():
    i, thought = parse_choice('{"choice": 1, "thought": "' + "a" * 500 + '"}', 3)
    assert i == 0 and len(thought) <= 220


def test_prompt_only_contains_what_the_game_sent():
    msgs = decide_messages(request(beliefs=["The bridge is broken."], memories=["Meera found a trail."]))
    text = msgs[0]["content"] + msgs[1]["content"]
    assert "Kabir" in text and "The bridge is broken." in text and "Meera found a trail." in text
    assert "1. Pick up the brass gear at the harbour  (your current plan)" in text
    assert "JSON" in msgs[0]["content"]


# ---------------------------------------------------------------- mock

def test_mock_leans_by_personality():
    assert mock_decide(request("Kabir"))[0] == 1                      # Kabir: "Repair the broken bridge"
    meera = request("Meera", options=[{"strategy": "decode_symbols", "summary": "Decode the symbols"},
                                      {"strategy": "mark_traps", "summary": "Mark the snares on the hidden trail"}])
    assert mock_decide(meera)[0] == 1
    aria = request("Aria", options=[{"strategy": "regroup", "summary": "Meet the others at the lighthouse"}])
    i, thought = mock_decide(aria)
    assert i == 0 and thought


# ---------------------------------------------------------------- the service

def client(settings=None, llm=None):
    return TestClient(create_app(settings or Settings(), llm))


def test_health_and_mock_decide():
    with client() as c:
        assert c.get("/health").json()["mode"] == "mock"
        r = c.post("/decide", json=request().model_dump()).json()
        assert r["source"] == "mock" and r["strategy"] == "repair_bridge" and r["choice"] == 1


def test_rejects_bad_requests():
    with client() as c:
        body = request().model_dump()
        body["options"] = []
        assert c.post("/decide", json=body).status_code == 422
        body = request().model_dump()
        body["character"] = "Bob"
        assert c.post("/decide", json=body).status_code == 422


class FakeProvider:
    def __init__(self, name, answers):
        self.name, self.model, self.answers, self.calls = name, "m", list(answers), 0

    async def chat(self, messages, *, max_tokens, temperature):
        self.calls += 1
        a = self.answers.pop(0) if self.answers else LLMError("empty", retryable=False)
        if isinstance(a, Exception):
            raise a
        return a


def live(*providers, per_minute=20):
    return LLMService(list(providers), max_calls_per_minute=per_minute, max_retries=1)


def test_live_choice_and_thought():
    llm = live(FakeProvider("groq", ['{"choice": 3, "thought": "Time to regroup."}']))
    with client(llm=llm) as c:
        r = c.post("/decide", json=request().model_dump()).json()
    assert (r["source"], r["strategy"], r["thought"], r["provider"]) == ("llm", "regroup", "Time to regroup.", "groq:m")


def test_invented_action_falls_back_to_the_rules():
    llm = live(FakeProvider("groq", ['{"choice": 7, "thought": "I will build a raft."}']))
    with client(llm=llm) as c:
        r = c.post("/decide", json=request().model_dump()).json()
    assert r["source"] == "fallback" and r["choice"] == 0 and r["strategy"] == "gather_gear" and r["thought"] is None


def test_next_provider_after_failures():
    groq = FakeProvider("groq", [LLMError("429", retryable=True), LLMError("429", retryable=True)])
    gemini = FakeProvider("gemini", ['{"choice": 2}'])
    with client(llm=live(groq, gemini)) as c:
        r = c.post("/decide", json=request().model_dump()).json()
    assert r["source"] == "llm" and r["provider"] == "gemini:m" and groq.calls == 2


def test_all_providers_down_falls_back():
    bad = FakeProvider("groq", [LLMError("bad key", retryable=False)])
    with client(llm=live(bad)) as c:
        r = c.post("/decide", json=request().model_dump()).json()
    assert r["source"] == "fallback" and r["strategy"] == "gather_gear" and bad.calls == 1


def test_budget_skips_calls_beyond_the_limit():
    p = FakeProvider("groq", ['{"choice": 1}'] * 5)
    llm = live(p, per_minute=2)
    with client(llm=llm) as c:
        sources = [c.post("/decide", json=request().model_dump()).json()["source"] for _ in range(4)]
    assert sources == ["llm", "llm", "fallback", "fallback"] and llm.stats.skipped_budget == 2


# ---------------------------------------------------------------- providers and config

def test_http_errors_never_contain_the_key():
    def handler(request: httpx.Request) -> httpx.Response:
        assert request.headers["Authorization"] == "Bearer SECRET-KEY"
        return httpx.Response(401, text="invalid key SECRET-KEY")

    async def run():
        async with httpx.AsyncClient(transport=httpx.MockTransport(handler)) as http:
            prov = OpenAICompatibleProvider(ProviderConfig("groq", "https://x", "m", "SECRET-KEY"), http, 5)
            with pytest.raises(LLMError) as e:
                await prov.chat([{"role": "user", "content": "hi"}], max_tokens=5, temperature=0)
            return str(e.value), e.value.retryable

    message, retryable = asyncio.run(run())
    assert "SECRET-KEY" not in message and not retryable


def test_settings_mock_by_default_and_keys_hidden(tmp_path):
    s = load_settings(env={}, env_file=tmp_path / "missing.env")
    assert s.provider == "mock" and not s.is_live
    env = tmp_path / ".env"
    env.write_text("BRAIN_PROVIDER=live\nGEMINI_API_KEY=abc123\nBRAIN_PROVIDER_ORDER=gemini,groq\n", encoding="utf-8")
    s = load_settings(env={}, env_file=env)
    assert s.is_live and s.labels == ["gemini:gemini-flash-lite-latest"]
    assert "abc123" not in repr(s)
