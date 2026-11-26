"""Phase 10 tests: radio conversations (/talk) and the Director (/direct). No network."""

import pytest
from fastapi.testclient import TestClient

from brain.app import create_app
from brain.config import Settings
from brain.llm import LLMError, LLMService
from brain.mock import mock_direct, mock_talk
from brain.prompts import direct_messages, parse_choice, parse_talk, talk_messages
from brain.schemas import DirectRequest, TalkRequest

PLACES = [{"id": "temple", "name": "Temple Entrance"}, {"id": "lighthouse", "name": "Lighthouse"},
          {"id": "bridge", "name": "Broken Bridge"}]


def talk(message, character="Kabir", can_follow=True, options=None):
    return TalkRequest(
        character=character, player_as="Aria", message=message, can_follow=can_follow, places=PLACES,
        perception={"place": "Broken Bridge", "time_seconds": 90, "carrying": ["toolkit", "timber planks"],
                    "beliefs": ["The Main Bridge over the ravine is broken."]},
        options=options or [{"strategy": "repair_bridge", "summary": "Repair the broken bridge"},
                            {"strategy": "regroup_at_lighthouse", "summary": "Meet the others at the lighthouse"}])


def direct(recent=None, focus="Aria"):
    return DirectRequest(
        time_seconds=120, storm="Overcast", focus=focus, story=["The team lands at the Abandoned Harbour"],
        recent=recent or [], characters=[{"name": "Aria", "place": "Temple Entrance", "doing": "waiting"},
                                         {"name": "Kabir", "place": "Broken Bridge", "doing": "repairing the bridge"}],
        choices=[{"strategy": "stay", "summary": "Stay on Aria"}, {"strategy": "follow_Kabir", "summary": "Cut to Kabir"},
                 {"strategy": "twist_coast_road", "summary": "Twist: a tree falls across the Coast Road"}])


# ---------------------------------------------------------------- parsing radio answers

@pytest.mark.parametrize("answer,expected", [
    ('{"reply": "On my way to the temple.", "action": "goto:temple"}', ("On my way to the temple.", "goto", "temple")),
    ('{"reply": "Fixing it now.", "action": "option:1"}', ("Fixing it now.", "option", "repair_bridge")),
    ('<think>x</think>{"reply": "Right behind you.", "action": "follow"}', ("Right behind you.", "follow", None)),
    ('{"reply": "Holding here.", "action": "WAIT"}', ("Holding here.", "wait", None)),
    ('{"reply": "Back to it.", "action": "carry_on"}', ("Back to it.", "carry_on", None)),
    ('{"reply": "I am at the bridge."}', ("I am at the bridge.", "none", None)),
])
def test_parse_talk(answer, expected):
    assert parse_talk(answer, talk("hi")) == expected


@pytest.mark.parametrize("answer", [
    '{"reply": "Swimming to the chamber!", "action": "goto:chamber"}',      # not an offered place
    '{"reply": "Sure.", "action": "option:9"}',                             # no such option
    '{"reply": "I will build a raft.", "action": "build_raft"}',            # invented action
])
def test_disallowed_actions_become_just_words(answer):
    reply, kind, value = parse_talk(answer, talk("hi"))
    assert kind == "none" and value is None and reply


def test_follow_and_wait_need_the_player_in_game_mode():
    assert parse_talk('{"reply": "Coming.", "action": "follow"}', talk("hi", can_follow=False))[1] == "none"
    assert parse_talk('{"reply": "Holding.", "action": "wait"}', talk("hi", can_follow=False))[1] == "none"
    assert mock_talk(talk("wait there", can_follow=False))[1] == "none"


@pytest.mark.parametrize("answer", ["Sure thing!", '{"action": "wait"}', '{"reply": "", "action": "wait"}', "[1,2]"])
def test_unusable_talk_answers(answer):
    assert parse_talk(answer, talk("hi")) is None


def test_reply_is_limited():
    reply, _, _ = parse_talk('{"reply": "' + "x" * 500 + '", "action": "none"}', talk("hi"))
    assert len(reply) <= 220


def test_talk_prompt_lists_only_allowed_actions():
    text = "".join(m["content"] for m in talk_messages(talk("Kabir, fix the bridge", can_follow=False)))
    assert '"option:1" = Repair the broken bridge' in text and '"goto:temple" = go to Temple Entrance' in text
    assert '"follow"' not in text and "Aria" in text and "fix the bridge" in text


# ---------------------------------------------------------------- mock radio

@pytest.mark.parametrize("message,kind,value", [
    ("Kabir, fix the bridge please", "option", "repair_bridge"),
    ("go to the temple", "goto", "temple"),
    ("follow me", "follow", None),
    ("wait there", "wait", None),
    ("carry on with your plan", "carry_on", None),
    ("where are you?", "none", None),
    ("what are you carrying?", "none", None),
])
def test_mock_talk(message, kind, value):
    reply, k, v = mock_talk(talk(message))
    assert (k, v) == (kind, value) and reply


def test_mock_where_uses_only_the_perception():
    assert "Broken Bridge" in mock_talk(talk("where are you?"))[0]


# ---------------------------------------------------------------- the Director

def test_director_parse_and_prompt():
    assert parse_choice('{"choice": 2, "narration": "Kabir hammers against the wind."}', 3, "narration") == (1, "Kabir hammers against the wind.")
    assert parse_choice('{"choice": 5, "narration": "x"}', 3, "narration") is None
    text = "".join(m["content"] for m in direct_messages(direct(["[100s] Kabir repaired the Main Bridge."])))
    assert "3. Twist: a tree falls across the Coast Road" in text and "Kabir repaired" in text


def test_mock_director_follows_the_latest_actor_and_never_twists():
    i, narration = mock_direct(direct(["[90s] Meera found a trail.", "[100s] Kabir repaired the Main Bridge."]))
    assert i == 1 and narration == "Kabir repaired the Main Bridge."
    assert mock_direct(direct([]))[0] == 0


# ---------------------------------------------------------------- endpoints

class Fake:
    def __init__(self, answers):
        self.name, self.model, self.answers = "groq", "m", list(answers)

    async def chat(self, messages, *, max_tokens, temperature):
        a = self.answers.pop(0)
        if isinstance(a, Exception):
            raise a
        return a


def client(*answers):
    llm = LLMService([Fake(answers)], max_calls_per_minute=50, max_retries=0) if answers else None
    return TestClient(create_app(Settings(), llm))


def test_talk_endpoint_mock_and_live():
    with client() as c:
        r = c.post("/talk", json=talk("go to the temple").model_dump()).json()
        assert (r["source"], r["action"], r["value"]) == ("mock", "goto", "temple")
    with client('{"reply": "The bridge first, then I will come.", "action": "option:1"}') as c:
        r = c.post("/talk", json=talk("Kabir, come to the temple").model_dump()).json()
        assert (r["source"], r["action"], r["value"], r["reply"]) == ("llm", "option", "repair_bridge", "The bridge first, then I will come.")


def test_talk_falls_back_when_the_llm_fails():
    with client(LLMError("down", retryable=False)) as c:
        r = c.post("/talk", json=talk("where are you?").model_dump()).json()
    assert r["source"] == "fallback" and r["reply"] and r["action"] == "none"


def test_direct_endpoint():
    with client() as c:
        r = c.post("/direct", json=direct(["[100s] Kabir repaired the Main Bridge."]).model_dump()).json()
        assert (r["source"], r["strategy"]) == ("mock", "follow_Kabir")
    with client('{"choice": 3, "narration": "A crack of thunder, and the coast road vanishes."}') as c:
        r = c.post("/direct", json=direct().model_dump()).json()
        assert (r["source"], r["strategy"]) == ("llm", "twist_coast_road")
    with client('{"choice": 7}') as c:
        r = c.post("/direct", json=direct().model_dump()).json()
        assert r["source"] == "fallback" and r["strategy"] in ("stay", "follow_Kabir")


def test_bad_talk_requests():
    with client() as c:
        body = talk("hi").model_dump()
        body["message"] = ""
        assert c.post("/talk", json=body).status_code == 422
        body["message"] = "x" * 1000
        assert c.post("/talk", json=body).status_code == 422
