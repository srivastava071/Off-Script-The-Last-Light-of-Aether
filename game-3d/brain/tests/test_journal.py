"""Phase 11: the team journal — lessons from long waits, one tested at a time, kept or rejected by the result."""

from fastapi.testclient import TestClient

from brain.app import create_app
from brain.config import Settings
from brain.journal import Journal, verdict
from brain.prompts import situation
from brain.schemas import Perception


def record(ending="LightReturns", seconds=340.0, testing=None, applied=(), waits=None, mode="watch", brain="rules", run_id=None):
    aria_waits = waits if waits is not None else [
        {"strategy": "wait_at_temple", "place": "temple", "start": 120, "end": 168,
         "alternatives": [{"strategy": "decode_myself", "summary": "Decode the symbols on the temple door"},
                          {"strategy": "regroup_at_lighthouse", "summary": "Meet the others at the lighthouse"}]},
        {"strategy": "wait_at_temple", "place": "temple", "start": 200, "end": 206, "alternatives": []},   # too short
    ]
    return {"run_id": run_id, "mode": mode, "brain": brain, "ending": ending, "story_seconds": seconds,
            "lessons_testing": testing,
            "characters": [{"name": "Aria", "lessons_applied": list(applied), "waits": aria_waits},
                           {"name": "Kabir", "lessons_applied": [], "waits": [
                               {"strategy": "regroup", "place": "lighthouse", "start": 250, "end": 340,
                                "alternatives": [{"strategy": "secure_lighthouse", "summary": "Repair the lamp"}]}]}]}


def test_candidates_come_from_long_waits_only(tmp_path):
    j = Journal(tmp_path)
    r = j.add_run(record(run_id="r1"))
    assert r["new_lessons"] == 1                                   # short wait, regroup and "regroup" alternative ignored
    l = j.lessons[0]
    assert l["id"] == "aria:wait_at_temple->decode_myself" and l["status"] == "candidate"
    assert l["text"] == "Last time I waited 48 s at the Temple Entrance. Next time: Decode the symbols on the temple door."
    j.add_run(record(run_id="r2"))
    assert len(j.lessons) == 1                                     # not found twice


def test_one_lesson_tested_at_a_time_and_kept_when_sooner(tmp_path):
    j = Journal(tmp_path)
    j.add_run(record(run_id="base", seconds=340))
    plan = j.plan(test=True)
    assert [l["status"] for l in plan] == ["testing"]
    lid = plan[0]["id"]
    r = j.add_run(record(run_id="t1", seconds=320, testing=lid, applied=[lid]))
    assert "rejected" in r["verdict"] and "no real difference" in r["verdict"]   # 20 s is within run-to-run noise
    j2 = Journal(tmp_path / "b")
    j2.add_run(record(run_id="base", seconds=340))
    lid = j2.plan(test=True)[0]["id"]
    r = j2.add_run(record(run_id="t1", seconds=290, testing=lid, applied=[lid]))
    assert "kept" in r["verdict"] and "50 s sooner" in r["verdict"]
    j = j2
    assert j.lesson(lid)["status"] == "kept"
    assert [l["status"] for l in j.plan(test=False)] == ["kept"]
    assert j.kept_texts("Aria")[0].startswith("Last time I waited 48 s")


def test_rejected_when_worse_and_untouched_baseline(tmp_path):
    j = Journal(tmp_path)
    j.add_run(record(run_id="base", seconds=340))
    lid = j.plan(test=True)[0]["id"]
    r = j.add_run(record(run_id="t1", ending="LastStorm", seconds=600, testing=lid, applied=[lid]))
    assert "rejected" in r["verdict"] and "worse ending" in r["verdict"]
    assert j.state["baseline"]["watch/rules"] == [4, 340.0]


def test_lesson_that_never_came_up_is_dropped_after_two_tries(tmp_path):
    j = Journal(tmp_path)
    j.add_run(record(run_id="base"))
    lid = j.plan(test=True)[0]["id"]
    j.add_run(record(run_id="t1", testing=lid, applied=[]))
    assert j.lesson(lid)["status"] == "candidate"
    j.add_run(record(run_id="t2", testing=lid, applied=[]))
    assert j.lesson(lid)["status"] == "rejected"


def test_conditions_are_compared_separately(tmp_path):
    j = Journal(tmp_path)
    j.add_run(record(run_id="a", brain="rules", seconds=340))
    j.add_run(record(run_id="b", brain="live", seconds=500))
    assert j.state["baseline"] == {"watch/rules": [4, 340.0], "watch/live": [4, 500.0]}


def test_verdict_rules():
    assert verdict((3, 300), (4, 400))[0]
    assert not verdict((4, 300), (3, 200))[0]
    assert verdict((4, 300), (4, 255))[0]
    assert not verdict((4, 300), (4, 275))[0]


def test_game_mode_runs_do_not_make_lessons(tmp_path):
    j = Journal(tmp_path)
    assert j.add_run(record(run_id="g", mode="game"))["new_lessons"] == 0


def test_lessons_reach_the_llm_prompt():
    text = situation(Perception(place="Temple Entrance", lessons=["Last time I waited 48 s. Next time: decode."]))
    assert "Lessons from your past games: Last time I waited 48 s." in text


def test_journal_endpoints(tmp_path):
    with TestClient(create_app(Settings(data_dir=tmp_path))) as c:
        assert c.post("/runs", json={"nonsense": 1}).json()["verdict"].startswith("rejected")
        r = c.post("/runs", json=record(run_id="../evil")).json()
        assert r["id"] == "evil" and r["new_lessons"] == 1 and (tmp_path / "runs" / "evil.json").is_file()
        plan = c.get("/journal/plan?test=1").json()["lessons"]
        assert plan[0]["status"] == "testing"
        s = c.get("/journal").json()
        assert s["runs"][0]["ending_title"] == "The Light Returns" and len(s["lessons"]) == 1
        assert c.delete("/journal").json()["status"] == "reset" and c.get("/journal").json()["runs"] == []
