"""Free rules: the player's radio orders may bend the rules (only the listed "do:" actions). No network."""

from fastapi.testclient import TestClient

from brain.app import create_app
from brain.config import Settings
from brain.llm import LLMService
from brain.prompts import parse_talk, talk_messages
from brain.schemas import Option
from tests.test_phase10 import Fake, talk

FREE = [{"strategy": "repair_bridge", "summary": "Repair the Main Bridge, even without timber or tools (not your skill)"},
        {"strategy": "pickup:timber", "summary": "Pick up the timber planks, however heavy"}]


def free_talk(message="Meera, fix the bridge!", free=True):
    t = talk(message, character="Meera")
    t.free, t.free_actions = free, [Option(**a) for a in FREE] if free else []
    return t


def test_free_prompt_lists_do_actions_and_explains():
    system, user = (m["content"] for m in talk_messages(free_talk()))
    assert "FREE RULES" in system and '"do:repair_bridge"' in user and '"do:pickup:timber"' in user
    strict_system, strict_user = (m["content"] for m in talk_messages(free_talk(free=False)))
    assert "FREE RULES" not in strict_system and "do:" not in strict_user


def test_parse_do_only_when_free_and_listed():
    answer = '{"reply": "Me? Fixing a bridge? Fine, here goes!", "action": "do:repair_bridge"}'
    assert parse_talk(answer, free_talk()) == ("Me? Fixing a bridge? Fine, here goes!", "do", "repair_bridge")
    assert parse_talk(answer, free_talk(free=False))[1] == "none"                     # strict: words only
    assert parse_talk('{"reply": "Flying!", "action": "do:fly_to_temple"}', free_talk())[1] == "none"   # not listed


def test_talk_endpoint_free_order():
    llm = LLMService([Fake(['{"reply": "On it, even without tools.", "action": "do:repair_bridge"}'])],
                     max_calls_per_minute=50, max_retries=0)
    with TestClient(create_app(Settings(), llm)) as c:
        r = c.post("/talk", json=free_talk().model_dump()).json()
    assert (r["action"], r["value"], r["source"]) == ("do", "repair_bridge", "llm")
