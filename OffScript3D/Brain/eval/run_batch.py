"""Play many Watch Mode runs in the background (no window) to compare how the team does under different conditions.

    python eval/run_batch.py --runs 3 --learning-runs 6           (from OffScript3D/Brain, with the Brain running)

Conditions (each run tagged with its condition; the game posts its record to the Brain's team journal):
  rules     the rule-based planner only (-noLLM -noLearn)                         x8 speed
  llm       explorers ask the LLM (live or mock, whatever the Brain is set to)    x2 speed (LLM questions are paced in real time)
  learning  rules + the team journal: each run tests one lesson (-noLLM -learn)   x8 speed, run in sequence
Then build the report:  python eval/report.py
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]                     # OffScript3D/
EXE = ROOT / "UnityProject" / "Builds" / "Phase7" / "OffScript3D.exe"
BRAIN = "http://127.0.0.1:8765"

CONDITIONS = {
    "rules": (["-noLLM", "-noLearn"], 8),
    "llm": (["-noLearn"], 2),
    "learning": (["-noLLM", "-learn"], 8),
}


def brain_ok() -> bool:
    try:
        with urllib.request.urlopen(BRAIN + "/health", timeout=3) as r:
            return json.load(r).get("status") == "ok"
    except OSError:
        return False


def run_once(exe: Path, tag: str, args: list[str], speed: int, log_dir: Path, i: int, timeout: int) -> float:
    log = log_dir / f"{tag}_{i:02d}.log"
    cmd = [str(exe), "-batchmode", "-nographics", "-watch", "-speed", str(speed), "-noIntro", "-quitAtEnd",
           "-runTag", tag, "-logFile", str(log), *args]
    start = time.time()
    try:
        subprocess.run(cmd, timeout=timeout, check=False)
    except subprocess.TimeoutExpired:
        print(f"  {tag} #{i}: timed out after {timeout} s")
    return time.time() - start


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--exe", type=Path, default=EXE)
    ap.add_argument("--runs", type=int, default=3, help="runs per condition (rules, llm)")
    ap.add_argument("--learning-runs", type=int, default=6, help="runs in the learning sequence")
    ap.add_argument("--only", default="rules,llm,learning", help="comma-separated conditions")
    ap.add_argument("--timeout", type=int, default=420)
    a = ap.parse_args()
    if not a.exe.is_file():
        print(f"Game not found: {a.exe}")
        return 1
    if not brain_ok():
        print(f"The Brain isn't answering at {BRAIN}. Start it first: python -m brain")
        return 1
    log_dir = Path(__file__).resolve().parent / "logs"
    log_dir.mkdir(exist_ok=True)
    for tag in [c.strip() for c in a.only.split(",") if c.strip()]:
        args, speed = CONDITIONS[tag]
        n = a.learning_runs if tag == "learning" else a.runs
        for i in range(1, n + 1):
            took = run_once(a.exe, tag, args, speed, log_dir, i, a.timeout)
            print(f"  {tag} #{i}: {took:.0f} s", flush=True)
    print("Done. Now: python eval/report.py")
    return 0


if __name__ == "__main__":
    sys.exit(main())
