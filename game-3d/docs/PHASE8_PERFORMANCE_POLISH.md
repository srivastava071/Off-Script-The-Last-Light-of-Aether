# Phase 8 — Performance and polish: results

*2026-11-24 · Windows build on this laptop (Intel Iris Xe, i5-1235U, 16 GB) · 1920×1080 · Medium*

| Opening: the dark lighthouse | Opening ends on your explorer | The Last Storm ending | Running fast (Shift) |
|---|---|---|---|
| ![](images/phase8_opening.jpg) | ![](images/phase8_opening_hero.jpg) | ![](images/phase8_ending_laststorm.jpg) | ![](images/phase8_sprint.jpg) |

## Done when: a full story at ≥ 30 fps on Medium — ✅

Measured in the Windows build by the new run profiler (`-fpsLog report.txt`): every frame from the moment the story
starts to the ending report.

| Whole story | Average | 1% low | Worst frame |
|---|---|---|---|
| Watch Mode → *The Light Returns* (6:19 story time, 20 842 frames) | **55.6 fps** | **35.3 fps** | 320 ms (once, at the bridge) |
| Game Mode as Kabir, played → *The Light Returns* (6:22, 21 795 frames) | **57.7 fps** | **43.0 fps** | 81 ms |
| Storm at 0.85, fixed views (Phase 7 benchmark, `-storm` now really holds the storm) | 62.9 fps | | |

Per place (Game Mode run): lighthouse 59.9 · temple 59.5 · harbour 59.4 · bridge 58.4 · **forest 46.3** (the
heaviest: 576 trees, grass) · on the paths 56.6. Render: ~345 batches (max 674, budget 800), ~78 SetPass calls,
~1.3 M triangles. The frame rate is capped at 60.

## What was found and fixed

| Problem (measured) | Cause | Fix |
|---|---|---|
| Frames snapping to 16.7 / 33 / 66 ms; 1% low exactly 30 | V-Sync: a frame that missed 60 fps waited a whole extra refresh | V-Sync **off by default with a 60 fps cap**; Settings → *V-Sync* to switch it back on. 1% low 30 → 42.6 |
| "CPU-bound?" — main thread 17 ms | It wasn't: 6.5–11 ms of it is the frame cap's wait; the game itself takes ~6–10 ms | — (no CPU work needed) |
| A 3 s freeze at the start of a run | The scene's very first frame (terrain grass and objects waking up) and first-use shader compilation | The opening cutscene now covers the first frame; the **49 shader variants** the island really uses (recorded in a full play-through, every storm phase, the beacon) are compiled at startup in ~40 ms. (Compiling *all* variants instead caused a 38 s freeze — reverted.) |
| The storm benchmark showed golden hour | The story clock drove the sky over the `-storm` value | The benchmark pauses the story clock when `-storm` is given |
| *Play again* froze on an empty sea | The opening was asked to play before its screen existed (reloaded island) | Built in `Awake` |

Not needed after measuring: **occlusion culling** (the GPU holds 46–60 fps everywhere; the only "hidden" interior is
the chamber, which is small) and **tree LOD changes in play** (the forest is the one place under 50 and still far
above 30). Menus and cutscenes, which are slow wide shots, now keep full-detail trees 3× further out.

## Polish

- **Opening cutscene** (~15 s, any key skips; the storm clock starts after it): from the sea toward the harbour,
  the dark lighthouse, over the broken bridge to the temple, then down onto your explorer — letterboxed, captions in
  the title font. Plays for every new run, also *Play again* and Watch Mode.
- **Ending cutscene** before the report: a slow arc round the lighthouse — lit and sweeping the island with its beam,
  or dark under rain and lightning for *The Last Storm*. HUD, minimap and radio hide during cutscenes.
- **Running fast:** Shift (left *or* right) now runs 2.2× walking speed for ~14 s of stamina (Aria 13.7 m/s,
  Meera 11, Kabir 8.8), works while carrying the timber (a hurried 4.4 m/s), shows a stamina bar, widens the camera
  while running, and plays the run animation faster so the feet keep up. AI teammates keep their old speeds, so the
  story's timings are unchanged. Verified in the built game with real key presses.
- **Storm wall:** its two ends fade raggedly instead of ending in a hard vertical edge.
- **Characters:** stood knee-deep in the ground — the animator used Unity's editor-only `__preview__` animation copies;
  now the real clips (12 states).
- **Harbour:** the Pirate Kit models (docks, ships, houses, barrels, the timber planks, Kabir's toolkit) were all drawn
  at 1 % size since Phase 3 (a ×100 root scale replaced by every builder); the scale is now baked in on import, so
  the harbour is dressed and the planks are visible. The NavMesh and the map were re-baked.

## Tools added

| | |
|---|---|
| `-fpsLog file [-quitAtEnd] [-profileSeconds N]` | Whole-story frame-rate report: per place, per storm phase, render counters, main-thread breakdown, worst frame and when |
| `-noIntro` | Skip the opening (benchmarks, tests) |
| `-inputDebug` | Log keys, speed and who controls the body once a second |
| `Resources/ShaderWarmup.shadervariants` | Shader variants to compile at startup (re-record after big visual changes) |

## Known limits

- The menu backdrop's distant trees and the forest are the heaviest views; a billboard LOD for trees would help if a
  slower laptop is targeted.
- One 0.3 s frame in one of the two full runs (bridge, 75 s in) — not reproduced in the other run.
- Cutscenes are code-driven camera moves (Cinemachine blends), not Timeline assets: simpler to keep in step with the
  procedurally built island.
