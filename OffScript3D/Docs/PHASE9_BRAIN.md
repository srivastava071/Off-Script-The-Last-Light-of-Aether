# Phase 9 — The Brain service: results

*2026-11-24 · `OffScript3D/Brain` (Python, FastAPI) + `LlmBrain` in Unity*

![Mind View: Kabir's current step was chosen by the LLM](images/phase9_mindview_ai.jpg)

## What it is

```
 Unity (each AI explorer)                                   Brain service (127.0.0.1:8765)
 ScriptedBrain ──Options()──► LlmBrain ──POST /decide──►  prompt (persona + Perception + numbered options)
   keeps acting                 │  Perception: only what     │  mock  │  live: Groq → Gemini → OpenRouter
   on its rules                 │  this character believes   ▼        ▼
       ▲                        │                          strict parse: one of the options, or the default
       └──── Prefer(strategy) ◄─┴── answer (if still allowed) ◄── {choice, strategy, thought, source}
```

- **The rules list the options.** `ScriptedBrain.Options()` runs the same rules the planner uses but collects *every*
  strategy that applies right now (options[0] = what the rules would do). The LLM chooses among them; it can't add any.
- **When an explorer thinks:** after something that matters (bridge repaired, trail found, horn, gate open, flood
  warnings, a twist, its own failed action…) or when its options change — at most once every 10 real seconds, and at
  most 40 times per run per explorer. Never for the player's own explorer, nor while it follows a radio order.
- **The Perception** is built from that explorer's beliefs: where it is, what it carries, the bridge, the hidden trail
  (only if it knows it) and whether it thinks it's trapped, the temple lock, the flood clock, where the crystal is,
  the lamp, where its teammates are and what they're doing, and its recent memories.
- **Never blocking:** the explorer keeps doing its rule-based plan while the request is out. The answer becomes its
  *preferred* strategy only if it's still allowed when it arrives (else dropped as stale); the preference lasts while the
  rules still allow it (max 2 minutes). Late, invalid or failed answers change nothing.
- **Mind View** shows *"Chosen by the AI Brain (llm, groq:…)"* with the explorer's thought, or *"Chosen by its rules"*
  with the rules' reason; the header says *Directed by the AI Brain*. The map and the pause menu show the Brain's status.
- **Off switch:** Settings → *AI teammates: LLM Brain / Rules only*; `-noBrain`; `-brain http://host:port`.

## Verified

| Test | Result |
|---|---|
| Service tests (`python -m pytest`, no network) | **23 passed**: answer parsing (JSON, think-blocks, bare numbers), rejecting anything that isn't an option, length limits, grounding, mock choices, provider fallback chain, per-minute budget, keys never in errors, settings |
| One live decision (Meera, after the bridge was repaired) | Groq, 597 ms: *mark_traps* — "I need to clear the path for the team before we risk anyone stepping on a hidden snare." |
| **Watch Mode, whole story, live LLM (×2)** | **The Light Returns** at ~5:50. 26 decisions, 26 answered by Groq (avg 678 ms), 0 failures, 0 fallbacks; the LLM chose something other than the rules' default 5 times (Kabir 4, Meera 1) |
| Watch Mode, whole story, mock | The Light Returns; 29 decisions; thoughts in the Mind View |
| Brain not running | "rules only — Brain service not running"; no requests, no errors; the story plays on the rules |

Examples of the explorers' own words during the live run:
- Kabir: *"The bridge is a critical bottleneck, and I am the only one equipped to fix it, so I must prioritize this repair."*
- Aria: *"The tunnel is underwater, so I can't go back that way — I'll take the crystal straight to Meera at the lighthouse!"*
- Kabir (overriding the default): *"The chamber is flooding, so I must not linger here; I need to move to the lighthouse."*

## Notes

- The game talks to `http://127.0.0.1` — allowed by Unity even with "Allow downloads over HTTP: Not allowed".
- Keys live in `OffScript3D/Brain/.env` (git-ignored); copied from the project `.env` with the user's OK.
- Frame rate: the requests are asynchronous; no measurable cost.

## Next (Phase 10)

Radio conversations (type an order or a question; the explorer answers in character, grounded in what it knows), and
the LLM Director in Watch Mode (camera, music, allowed twists).
