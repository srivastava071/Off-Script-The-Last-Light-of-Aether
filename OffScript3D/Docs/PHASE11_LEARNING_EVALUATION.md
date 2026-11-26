# Phase 11 — Learning and evaluation: results

*2026-11-26 · run records (Unity `RunRecorder`) · team journal (`Brain/brain/journal.py`) · batch runs and report
(`Brain/eval/`) · full numbers and charts: [eval/EVALUATION.md](eval/EVALUATION.md)*

![The Team Journal in the main menu](images/phase11_team_journal.jpg)

## 1. Every run is recorded

At the ending the game writes a record of the run and sends it to the Brain (and keeps a copy in
`%USERPROFILE%/AppData/LocalLow/DefaultCompany/UnityProject/runs/`): mode, who decided (rules / mock / live LLM),
ending, story and real time, frame rate, objectives, the story beats with times, the events, who opened the gate and
took the crystal, how each explorer reached the temple, and per explorer: distance walked, key tasks, snares, LLM
questions and how often the LLM chose differently from the rules, lessons applied, and every **wait** with the options
its rules offered at that moment.

## 2. The team journal: learning across runs

Adapted from the 2D game. After a Watch run each explorer looks back at its long waits (≥ 15 s; not the final regroup)
where its rules also offered something else; each becomes a candidate lesson in its own words. The next Watch run tests
**one** candidate (so any change is down to it):

- a **better ending**, or the same ending at least **40 s sooner** → **kept**; otherwise → **rejected**, with the reason;
- a lesson whose situation never comes up gets one more try, then is dropped;
- runs are only compared with runs of the same kind (mode and who decides).

Kept lessons steer the planner in later runs (Mind View: *"Lesson from a past game: …"*, header *Remembering a past
game*) and are given to the LLM as *"Lessons from your past games"*. A lesson can only choose one of the rules' own
options, so learning never breaks a rule. Settings → *Learning from past games* (on by default; needs the Brain).

Why 40 s: identical rules-only runs are not frame-perfect; in one batch they spread over 34 s (5:28–6:02), in the next
over 5 s. A "sooner" smaller than the worst spread would be judging noise.

The **Team journal** page in the main menu lists recent runs (ending, time, objectives, mode, who decided, the journal's
verdict) and the lessons with their status.

## 3. Evaluation: rules vs. LLM vs. learning

`Brain/eval/run_batch.py` plays Watch runs in the background (`-batchmode -nographics`, no window; a whole story takes
~50 s at ×8, ~3 min at ×2 for the LLM so it gets a fair number of decisions), and `Brain/eval/report.py` turns the
records into the charts and tables in [eval/EVALUATION.md](eval/EVALUATION.md).

| Condition | Runs | Endings | Median story time | Objectives | LLM decisions / run | LLM chose differently / run |
|---|---|---|---|---|---|---|
| Rules only | 3 | 3× The Light Returns | 5:57 | 4 / 4 | — | — |
| **LLM Brain** (Groq) | 3 | 3× An Unexpected Route | **5:38** | 4 / 4 | 25.3 | 6.7 |
| Rules + learning | 6 | 5× The Light Returns, 1× An Unexpected Route | 5:57 | 4 / 4 | — | — |

| Endings | Story time (each dot one run) |
|---|---|
| ![](eval/endings.png) | ![](eval/times.png) |

**What the numbers say**

- **The LLM-directed team finished faster** (median 5:38 against 5:57; all 4 objectives every time) — and took a
  different route every time. In all three LLM runs **Aria chose to decode the temple symbols herself** (at 2:00–2:11)
  instead of waiting for Meera — the very alternative the journal tested — so **Meera never went to the temple**: she
  found and marked the hidden trail in two runs and didn't search for it at all in the first. The LLM chose differently
  from the rules about 7 times per run. The beacon was lit sooner, but the story's "planned route" (Meera takes the
  hidden trail to the temple) was not followed, so the story calls it *An Unexpected Route* rather than *The Light
  Returns*. That is what the ending is for: the team found a way the plan never foresaw.
- **The rules are reliable and nearly deterministic**: the same ending every time, within a few seconds.
- **The journal learned one thing — by rejecting it.** Its only candidate was Aria's 78 s wait at the temple (*"Next
  time: decode the symbols myself"*). Tested in learning run 1, Aria decoded the symbols herself; with no reason left for
  Meera to come to the temple, the route changed and the ending dropped to *An Unexpected Route* — so the lesson was
  rejected, with that reason. Runs 2–6 had nothing left to test and stayed inside the rules-only spread (see the
  learning chart in EVALUATION.md). On this story the rule planner is already close to its best, so there is little
  for the journal to improve; scenarios with twists would give it more to learn from.

## Verified

| Check | Result |
|---|---|
| Brain tests | **69 passed** (9 for the journal: lessons only from long waits, one tested at a time, kept/rejected verdicts, a lesson that never comes up, conditions kept apart, endpoints) |
| Background runs | 12 stories in the built game with no window, each recorded and judged by the journal |
| Team Journal page | Shows the real runs and the rejected lesson with its reason |

## How to repeat the evaluation

```
cd OffScript3D/Brain
python -m brain                                     # in one terminal (or start_brain.bat)
python eval/run_batch.py --runs 3 --learning-runs 6  # ~20 min, no window
python eval/report.py                                # writes Docs/eval/
```
(`curl -X DELETE http://127.0.0.1:8765/journal` clears the journal for a fresh experiment.)

## Known limits

- Three runs per condition: enough to show the pattern, small for statistics; the LLM is not deterministic.
- The learning loop has few candidates on the undisturbed story (the planner rarely waits with a real alternative).
- LLM runs at ×2 game speed make fewer LLM decisions per story minute than at ×1 (questions are paced in real time).
