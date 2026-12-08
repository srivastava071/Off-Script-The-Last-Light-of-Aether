"""The team journal: learning across runs (adapted from the 2D game's agents/learning.py).

After a run, each explorer looks back at its long waits — stretches spent waiting while its own rules offered
something else to do. Each becomes a candidate lesson in its words ("Last time I waited 48 s at the Temple Entrance.
Next time: Decode the symbols on the temple door"). The next Watch run tests ONE candidate (so any change in the
result is down to it): a better ending, or the same ending at least 10 s sooner → kept; otherwise → rejected, with
the reason. Kept lessons are used by the explorers in later runs and told to the LLM. A lesson can only ever pick one
of the rules' own options, so learning never breaks a rule.
"""

from __future__ import annotations

import json
import threading
from pathlib import Path
from typing import Any

MIN_WAIT_SECONDS = 15            # the 3D clock runs at half the 2D one (2D used 30 s)
SOONER_BY = 40                   # "same ending, sooner" must beat run-to-run noise (identical rules runs spread ~34 s)
NOT_TRIGGERED_LIMIT = 2          # a lesson whose situation never came up is dropped after this many tries
IGNORE = {"regroup", "regroup_at_lighthouse", "mission_lost"}   # the end of a story, not a wait worth changing

RANK = {"LightReturns": 4, "UnexpectedRoute": 3, "CostlyVictory": 2, "LastStorm": 1}
TITLES = {"LightReturns": "The Light Returns", "UnexpectedRoute": "An Unexpected Route",
          "CostlyVictory": "A Costly Victory", "LastStorm": "The Last Storm"}
PLACES = {"harbour": "Abandoned Harbour", "lighthouse": "Lighthouse", "bridge": "Broken Bridge",
          "forest": "Whispering Forest", "temple": "Temple Entrance", "chamber": "Flooded Chamber"}


def condition(record: dict) -> str:
    """Runs are only compared with runs of the same kind."""
    return f"{record.get('mode', '?')}/{record.get('brain', '?')}"


def score(record: dict) -> tuple[int, float]:
    return RANK.get(record.get("ending", ""), 0), float(record.get("story_seconds", 0))


def verdict(baseline: tuple[int, float], tested: tuple[int, float]) -> tuple[bool, str]:
    (br, bs), (tr, ts) = baseline, tested
    if tr > br:
        return True, f"a better ending ({_title(tr)} instead of {_title(br)})"
    if tr < br:
        return False, f"a worse ending ({_title(tr)} instead of {_title(br)})"
    if ts <= bs - SOONER_BY:
        return True, f"the same ending {bs - ts:.0f} s sooner"
    if ts >= bs + SOONER_BY:
        return False, f"the same ending {ts - bs:.0f} s later"
    return False, f"no real difference (same ending, {ts - bs:+.0f} s)"


def _title(rank: int) -> str:
    return next((TITLES[k] for k, v in RANK.items() if v == rank), "no ending")


class Journal:
    def __init__(self, data_dir: Path):
        self.dir = data_dir
        self.runs_dir = data_dir / "runs"
        self.runs_dir.mkdir(parents=True, exist_ok=True)
        self.file = data_dir / "journal.json"
        self._lock = threading.Lock()
        self.state: dict[str, Any] = {"lessons": [], "baseline": {}}
        if self.file.is_file():
            try:
                self.state = json.loads(self.file.read_text(encoding="utf-8"))
            except ValueError:
                pass
        self.state.setdefault("lessons", [])
        self.state.setdefault("baseline", {})

    def _save(self) -> None:
        self.file.write_text(json.dumps(self.state, indent=2), encoding="utf-8")

    @property
    def lessons(self) -> list[dict]:
        return self.state["lessons"]

    def lesson(self, lesson_id: str) -> dict | None:
        return next((l for l in self.lessons if l["id"] == lesson_id), None)

    # ------------------------------------------------------------------ after a run

    def add_run(self, record: dict) -> dict:
        with self._lock:
            run_id = str(record.get("run_id") or f"run{len(list(self.runs_dir.glob('*.json'))) + 1}")
            run_id = "".join(c for c in run_id if c.isalnum() or c in "-_")[:64] or "run"
            record["run_id"] = run_id
            result = {"id": run_id, "verdict": "recorded", "new_lessons": 0}
            cond = condition(record)
            tested = record.get("lessons_testing")
            applied = {lid for c in record.get("characters", []) for lid in c.get("lessons_applied", [])}
            if tested and (l := self.lesson(tested)) is not None and l["status"] == "candidate":
                if tested not in applied:
                    l["tries"] = l.get("tries", 0) + 1
                    result["verdict"] = f"lesson {tested} never came up"
                    if l["tries"] >= NOT_TRIGGERED_LIMIT:
                        l["status"], l["verdict"] = "rejected", "its situation never came up"
                elif cond in self.state["baseline"]:
                    keep, why = verdict(tuple(self.state["baseline"][cond]), score(record))
                    l["status"] = "kept" if keep else "rejected"
                    l["verdict"] = why
                    l["tested_in"] = run_id
                    result["verdict"] = f"lesson {tested} {'kept' if keep else 'rejected'}: {why}"
                    if keep:
                        self.state["baseline"][cond] = list(score(record))
            if not tested or cond not in self.state["baseline"]:
                self.state["baseline"][cond] = list(score(record))       # this run is now the yardstick
            if record.get("mode") == "watch":
                result["new_lessons"] = self._find_candidates(record)
            record["journal_verdict"] = result["verdict"]
            (self.runs_dir / f"{run_id}.json").write_text(json.dumps(record, indent=1), encoding="utf-8")
            self._save()
            return result

    def _find_candidates(self, record: dict) -> int:
        new = 0
        known = {l["id"] for l in self.lessons}
        for c in record.get("characters", []):
            name = c.get("name", "?")
            for w in c.get("waits", []):
                waited = float(w.get("end", 0)) - float(w.get("start", 0))
                strat = w.get("strategy", "")
                if waited < MIN_WAIT_SECONDS or strat in IGNORE:
                    continue
                place = PLACES.get(w.get("place", ""), "the island")
                for alt in w.get("alternatives", []):
                    prefer = alt.get("strategy", "")
                    if not prefer or prefer in IGNORE or prefer == strat:
                        continue
                    lid = f"{name.lower()}:{strat}->{prefer}"
                    if lid in known:
                        continue
                    known.add(lid)
                    self.lessons.append({
                        "id": lid, "character": name, "instead_of": strat, "prefer": prefer,
                        "text": f"Last time I waited {waited:.0f} s at the {place}. Next time: {alt.get('summary', prefer)}.",
                        "waited": round(waited), "status": "candidate", "evidence": f"run {record['run_id']}",
                        "verdict": None, "tries": 0})
                    new += 1
        return new

    # ------------------------------------------------------------------ before a run

    def plan(self, test: bool) -> list[dict]:
        """Kept lessons, plus (when testing) the candidate from the longest wait, marked "testing"."""
        out = [dict(l) for l in self.lessons if l["status"] == "kept"]
        if test:
            candidates = sorted((l for l in self.lessons if l["status"] == "candidate"), key=lambda l: -l.get("waited", 0))
            busy = {(l["character"], l["instead_of"]) for l in out}
            for l in candidates:
                if (l["character"], l["instead_of"]) not in busy:      # one rule per situation
                    out.append(dict(l, status="testing"))
                    break
        return out

    def kept_texts(self, character: str, limit: int = 4) -> list[str]:
        return [l["text"] for l in self.lessons if l["status"] == "kept" and l["character"] == character][:limit]

    # ------------------------------------------------------------------ reading

    def runs(self, limit: int = 200) -> list[dict]:
        out = []
        for f in sorted(self.runs_dir.glob("*.json")):
            try:
                out.append(json.loads(f.read_text(encoding="utf-8")))
            except ValueError:
                continue
        return out[-limit:]

    def summary(self, limit: int = 40) -> dict:
        rows = []
        for r in self.runs(limit):
            rows.append({"id": r.get("run_id"), "started": r.get("started"), "tag": r.get("tag", ""),
                         "mode": r.get("mode"), "brain": r.get("brain"), "ending": r.get("ending"),
                         "ending_title": TITLES.get(r.get("ending", ""), r.get("ending")),
                         "story_seconds": r.get("story_seconds"),
                         "objectives": sum(1 for v in (r.get("objectives") or {}).values() if v),
                         "verdict": r.get("journal_verdict")})
        return {"runs": rows, "lessons": self.lessons}

    def reset(self) -> None:
        with self._lock:
            for f in self.runs_dir.glob("*.json"):
                f.unlink()
            self.state = {"lessons": [], "baseline": {}}
            self._save()
