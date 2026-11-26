"""Evaluation report from the team journal's run records: graphs (PNG) and EVALUATION.md for the capstone report.

    python eval/report.py            (from OffScript3D/Brain; reads data/runs, writes ../Docs/eval/)
"""

from __future__ import annotations

import argparse
import json
import statistics as st
from collections import Counter, defaultdict
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

BRAIN = Path(__file__).resolve().parents[1]
OUT = BRAIN.parent / "Docs" / "eval"

# validated with the dataviz palette checker (categorical, light surface); aqua needs labels -> every mark is labelled
COND = {"rules": ("Rules only", "#2a78d6"), "llm": ("LLM Brain", "#eb6834"), "learning": ("Rules + learning", "#1baf7a")}
ENDINGS = [("LastStorm", "The Last Storm", "#86b6ef"), ("CostlyVictory", "A Costly Victory", "#3987e5"),
           ("UnexpectedRoute", "An Unexpected Route", "#1c5cab"), ("LightReturns", "The Light Returns", "#0d366b")]
BEATS = [("bridge_broken", "Bridge found broken"), ("way_across", "Way across found"), ("temple_reached", "Temple reached"),
         ("puzzle_solved", "Gate opens"), ("crystal_retrieved", "Crystal taken"), ("return_journey", "Crystal at lighthouse"),
         ("beacon_lit", "Beacon lit")]
SURFACE, INK, MUTED, GRID = "#fcfcfb", "#0b0b0b", "#6b6a64", "#e6e5e0"


def style(ax, title):
    ax.set_facecolor(SURFACE)
    ax.set_title(title, loc="left", fontsize=12, fontweight="bold", color=INK, pad=12)
    for s in ("top", "right"):
        ax.spines[s].set_visible(False)
    for s in ("left", "bottom"):
        ax.spines[s].set_color(GRID)
    ax.tick_params(colors=MUTED, labelsize=9)
    ax.grid(axis="x", color=GRID, linewidth=0.8)
    ax.set_axisbelow(True)


def load(data: Path) -> list[dict]:
    runs = []
    for f in sorted((data / "runs").glob("*.json")):
        try:
            runs.append(json.loads(f.read_text(encoding="utf-8")))
        except ValueError:
            pass
    return runs


def by_tag(runs):
    g = defaultdict(list)
    for r in runs:
        if r.get("tag") in COND:
            g[r["tag"]].append(r)
    return g


def fmt(sec):
    return f"{int(sec // 60)}:{int(sec % 60):02d}"


# ---------------------------------------------------------------- charts

def chart_endings(groups, path):
    tags = [t for t in COND if groups.get(t)]
    fig, ax = plt.subplots(figsize=(8.5, 0.9 + 0.75 * len(tags)), facecolor=SURFACE)
    style(ax, "How each run ended")
    for y, t in enumerate(tags):
        counts = Counter(r.get("ending") for r in groups[t])
        left = 0
        for eid, title, color in ENDINGS:
            n = counts.get(eid, 0)
            if n:
                ax.barh(y, n, left=left, height=0.55, color=color, edgecolor=SURFACE, linewidth=2)
                ax.text(left + n / 2, y, str(n), ha="center", va="center", color="white" if eid != "LastStorm" else INK, fontsize=9)
                left += n
    ax.set_yticks(range(len(tags)), [COND[t][0] for t in tags], color=INK)
    ax.invert_yaxis()
    ax.set_xlabel("runs", color=MUTED)
    handles = [plt.Rectangle((0, 0), 1, 1, color=c) for _, _, c in ENDINGS]
    ax.legend(handles, [t for _, t, _ in ENDINGS], ncol=4, frameon=False, fontsize=8, loc="upper left", bbox_to_anchor=(0, -0.25 - 0.05 * len(tags)))
    fig.tight_layout()
    fig.savefig(path, dpi=160)
    plt.close(fig)


def chart_times(groups, path):
    tags = [t for t in COND if groups.get(t)]
    fig, ax = plt.subplots(figsize=(8.5, 1.2 + 0.8 * len(tags)), facecolor=SURFACE)
    style(ax, "Story time to the end of the run (each dot is one run; line = median)")
    for y, t in enumerate(tags):
        times = [r["story_seconds"] for r in groups[t]]
        won = [r.get("ending") != "LastStorm" for r in groups[t]]
        for i, (x, w) in enumerate(zip(times, won)):
            ax.scatter(x, y + (i - (len(times) - 1) / 2) * 0.06, s=64, color=COND[t][1] if w else SURFACE,
                       edgecolors=COND[t][1], linewidths=2, zorder=3)
        m = st.median(times)
        ax.plot([m, m], [y - 0.28, y + 0.28], color=INK, linewidth=2)
        ax.text(m, y - 0.36, f"median {fmt(m)}", ha="center", va="bottom", fontsize=8, color=INK)
    ax.set_yticks(range(len(tags)), [COND[t][0] for t in tags], color=INK)
    ax.set_ylim(len(tags) - 0.4, -0.7)
    ax.set_xlabel("story seconds (deadline 600 s) — hollow dot: The Last Storm", color=MUTED)
    fig.tight_layout()
    fig.savefig(path, dpi=160)
    plt.close(fig)


def chart_beats(groups, path):
    tags = [t for t in COND if groups.get(t)]
    fig, ax = plt.subplots(figsize=(8.5, 4.2), facecolor=SURFACE)
    style(ax, "When the story beats happen (median story time)")
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    for t in tags:
        xs, ys = [], []
        for i, (bid, _) in enumerate(BEATS):
            vals = [b["time"] for r in groups[t] for b in r.get("beats", []) if b["id"] == bid]
            if vals:
                xs.append(i)
                ys.append(st.median(vals))
        ax.plot(xs, ys, color=COND[t][1], linewidth=2, marker="o", markersize=7, markeredgecolor=SURFACE, markeredgewidth=2, label=COND[t][0])
    ax.set_xticks(range(len(BEATS)), [b for _, b in BEATS], rotation=20, ha="right")
    ax.set_ylabel("story seconds", color=MUTED)
    ax.legend(frameon=False, fontsize=8, loc="upper left")
    fig.tight_layout()
    fig.savefig(path, dpi=160)
    plt.close(fig)


def chart_learning(runs, path):
    seq = [r for r in runs if r.get("tag") == "learning"]
    if not seq:
        return False
    fig, ax = plt.subplots(figsize=(8.5, 3.8), facecolor=SURFACE)
    style(ax, "Learning across runs (rules + team journal)")
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    rules = [r["story_seconds"] for r in runs if r.get("tag") == "rules"]
    if rules:   # how much identical rules-only runs differ: anything inside this band is noise, not learning
        ax.axhspan(min(rules), max(rules), color=COND["rules"][1], alpha=0.10, linewidth=0)
        ax.text(len(seq) + 0.35, (min(rules) + max(rules)) / 2, "spread of\nrules-only runs", va="center", fontsize=8, color=MUTED)
        ax.set_xlim(0.6, len(seq) + 1.3)
    xs = list(range(1, len(seq) + 1))
    ys = [r["story_seconds"] for r in seq]
    ax.plot(xs, ys, color=COND["learning"][1], linewidth=2, zorder=2)
    for x, y, r in zip(xs, ys, seq):
        v = (r.get("journal_verdict") or "")
        kept, rejected = "kept" in v, "rejected" in v
        ax.scatter(x, y, s=70, color=COND["learning"][1] if not rejected else SURFACE, edgecolors=COND["learning"][1], linewidths=2, zorder=3)
        label = ("lesson kept" if kept else "lesson rejected" if rejected else "lesson didn't come up" if "never" in v
                 else "first run" if x == 1 else "nothing left to test")
        ax.annotate(label, (x, y), xytext=(0, 10), textcoords="offset points", ha="center", fontsize=8, color=INK)
    ax.set_xticks(xs, [f"run {x}" for x in xs])
    ax.set_ylabel("story seconds to the end", color=MUTED)
    fig.tight_layout()
    fig.savefig(path, dpi=160)
    plt.close(fig)
    return True


# ---------------------------------------------------------------- markdown

def table(groups):
    rows = ["| Condition | Runs | Endings | Median time | Objectives (avg of 4) | LLM decisions / run | LLM chose differently / run |",
            "|---|---|---|---|---|---|---|"]
    for t, (name, _) in COND.items():
        rs = groups.get(t)
        if not rs:
            continue
        endings = ", ".join(f"{n}× {dict((e, ti) for e, ti, _ in ENDINGS).get(k, k)}" for k, n in Counter(r["ending"] for r in rs).most_common())
        objs = st.mean(sum(1 for v in r.get("objectives", {}).values() if v) for r in rs)
        asks = st.mean(sum(c.get("llm_asks", 0) for c in r["characters"]) for r in rs)
        over = st.mean(sum(c.get("llm_overrides", 0) for c in r["characters"]) for r in rs)
        rows.append(f"| {name} | {len(rs)} | {endings} | {fmt(st.median(r['story_seconds'] for r in rs))} | {objs:.1f} | {asks:.1f} | {over:.1f} |")
    return "\n".join(rows)


def routes_table(runs):
    rows = ["| Condition | Ending | Gate opened by | Crystal taken by | Aria reached the temple by | Kabir | Meera |",
            "|---|---|---|---|---|---|---|"]
    names = {"ravine_climb": "climbing the ravine", "main_bridge": "the bridge", "forest_trail": "the hidden trail", None: "—"}
    for r in runs:
        if r.get("tag") not in COND or "temple_routes" not in r:
            continue
        tr = r["temple_routes"]
        rows.append(f"| {COND[r['tag']][0]} | {r.get('ending_title') or r.get('ending')} | {r.get('gate_opened_by') or '—'} | "
                    f"{r.get('crystal_taken_by') or '—'} | {names.get(tr.get('Aria'), tr.get('Aria'))} | "
                    f"{names.get(tr.get('Kabir'), tr.get('Kabir'))} | {names.get(tr.get('Meera'), tr.get('Meera'))} |")
    return "\n".join(rows)


def lessons_table(data: Path):
    f = data / "journal.json"
    if not f.is_file():
        return "_No journal yet._"
    lessons = json.loads(f.read_text(encoding="utf-8")).get("lessons", [])
    if not lessons:
        return "_No lessons found yet._"
    rows = ["| Explorer | Lesson | Status | Why |", "|---|---|---|---|"]
    order = {"kept": 0, "rejected": 1, "candidate": 2}
    for l in sorted(lessons, key=lambda l: (order.get(l["status"], 3), -l.get("waited", 0))):
        rows.append(f"| {l['character']} | {l['text']} | **{l['status']}** | {l.get('verdict') or '—'} |")
    return "\n".join(rows)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", type=Path, default=BRAIN / "data")
    ap.add_argument("--out", type=Path, default=OUT)
    a = ap.parse_args()
    runs = load(a.data)
    groups = by_tag(runs)
    a.out.mkdir(parents=True, exist_ok=True)
    chart_endings(groups, a.out / "endings.png")
    chart_times(groups, a.out / "times.png")
    chart_beats(groups, a.out / "beats.png")
    has_learning = chart_learning(runs, a.out / "learning.png")
    seq = [r for r in runs if r.get("tag") == "learning"]
    seq_rows = "\n".join(f"| {i} | {r.get('ending')} | {fmt(r['story_seconds'])} | {r.get('lessons_testing') or '—'} | {r.get('journal_verdict')} |"
                         for i, r in enumerate(seq, 1))
    md = f"""# Evaluation — rules vs. LLM vs. learning

*Generated by `Brain/eval/report.py` from {len(runs)} recorded runs (`Brain/data/runs`). Watch Mode, all three explorers
autonomous, played in the background by `Brain/eval/run_batch.py`.*

## Summary

{table(groups)}

![How each run ended](endings.png)

![Story time to the end](times.png)

![When the story beats happen](beats.png)

## Which way each run went

*The Light Returns* needs the planned route: Aria climbs the ravine, Kabir crosses the bridge, Meera takes the hidden
trail, and Aria opens the gate and takes the crystal. Any other way that still lights the beacon is *An Unexpected Route*.

{routes_table(runs)}

## Learning across runs

{"![Learning across runs](learning.png)" if has_learning else ""}

| Run | Ending | Story time | Lesson tested | Journal's verdict |
|---|---|---|---|---|
{seq_rows}

### The team journal's lessons

{lessons_table(a.data)}
"""
    (a.out / "EVALUATION.md").write_text(md, encoding="utf-8")
    print(f"Wrote {a.out / 'EVALUATION.md'} and charts ({len(runs)} runs)")


if __name__ == "__main__":
    main()
