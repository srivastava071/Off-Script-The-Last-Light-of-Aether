# Phase 1 — Greybox island: results

*2026-11-18 · Unity 6000.3.28f1 · scene `Assets/_Project/Scenes/Island.unity`*

## What exists

The whole island in grey blocks, generated from one data file so it can be reshaped and rebuilt in a minute:

| File | Role |
|---|---|
| `Scripts/World/IslandLayout.cs` | The island in numbers: places, coastline, ravine, paths, heights, thorn wall |
| `Scripts/Editor/IslandGreyboxBuilder.cs` | **Off Script → Build Greybox Island**: terrain shape and paint, sea, landmarks, barriers, 576 trees, labels, player and camera |
| `Scripts/Editor/IslandRouteReport.cs` | **Off Script → Measure Routes and Sightlines**: NavMesh route lengths and times, barrier check, sightlines |
| `Scripts/Characters/GreyboxPlayerController.cs` | Test character: third-person movement, deep-water and fall safety, speed presets |
| `Scripts/Core/DebugHud.cs` | Overlay: fps, position, place, route stopwatch, obstacle switches |
| `Scripts/World/GreyboxToggles.cs` | F1 bridge repaired · F2 hidden trail discovered · F3 temple gate open |
| `Scripts/Core/GreyboxBenchmark.cs` | `-benchmark` run of a player build: fixed views + fly-through, writes a report |

Edit `IslandLayout.cs`, then run **Build Greybox Island** again. The scene is regenerated. Don't hand-edit it.

## How to play it

Open `Island.unity`, press Play, click the Game view.
WASD move · mouse look · Shift sprint · Ctrl walk · Space jump · **1/2/3** play at Aria / Kabir / Meera speed ·
**R** respawn · **H** hide overlay · **F1/F2/F3** open the bridge / trail / gate · Esc release mouse.
Walking from one place to another prints its time in the overlay and the Console (`[RouteTimer]`).

## Route lengths and times (NavMesh, jog 5 m/s × character speed)

| Route | Metres | Aria ×1.25 | Meera ×1.0 | Kabir ×0.8 |
|---|---|---|---|---|
| Cliff Stairs: Harbour → Lighthouse | 337 | 54 s | 67 s | 84 s |
| Coast Road: Harbour → Bridge | 236 | 38 s | 47 s | 59 s |
| Forest Path: Harbour → Forest | 366 | 58 s | 73 s | 91 s |
| Main Bridge (repaired): Bridge → Temple | 248 | 40 s | 50 s | 62 s |
| Hidden Trail: Forest → Temple | 294 | 47 s | 59 s | 73 s |
| Temple Gate: Temple → Chamber | 209 | 33 s | 42 s | 52 s |
| Return with the crystal: Chamber → Lighthouse via bridge | 850 | 136 s | 170 s | 213 s |
| Return with the crystal: Chamber → Lighthouse via trail | 737 | 118 s | 147 s | 184 s |

**What this means for the story clock:** the 2D game's routes took 20–70 s; in 3D they take 1–2× that. The
undisturbed story (walk to the bridge, ~45 s repair, temple, ~50 s mechanism, chamber, return to lighthouse,
~20 s repair) is about 9–11 minutes of walking plus work. The 2D Game Mode deadline of 600 s is too tight;
**recommend a 15-minute deadline in 3D**, to tune in Phase 6 when the story runs. The flood clock (120 s after
the gate opens) still fits: Temple → Chamber → out takes 70–100 s.

## Barrier check (automatic)

With the bridge broken, the trail hidden and the gate locked:

- Harbour → Temple: **blocked** ✔ (the ravine, the thorn wall and deep water hold)
- Harbour → Bridge: reachable ✔
- Temple → Chamber with the gate locked: **blocked** ✔ (roofed tunnel + rim wall)

Fixes found by this check: AI could walk round the ravine mouth on the seabed (now: deep water > 1.2 m is
not walkable for anyone); the bridge gap was jumpable (now 9.6 m); the tunnel was open from the plateau and
the chamber pit could be jumped into (now roofed / walled).

## Sightlines (DESIGN §4.3)

| From → to | Result |
|---|---|
| Harbour → lighthouse lamp | visible (341 m) |
| Harbour → bridge rope posts | visible (235 m) — posts made 6 m tall for it |
| Lighthouse → temple | visible (518 m) |
| Lighthouse → bridge | blocked by a tree trunk — fine in greybox; check again after the art pass |
| Bridge → temple facade | visible (240 m) |
| Temple → lighthouse lamp | visible (519 m) |
| Forest → lighthouse lamp | visible (266 m) |

## Frame rate on this laptop

Windows player build, 1920×1080 full screen, **PC quality preset (the highest; no Low/Medium yet)**,
Intel Iris Xe (Direct3D 11), i5-1235U, Unity Editor open in the background:

| View | avg fps | 1% low | worst frame |
|---|---|---|---|
| Abandoned Harbour | 73.7 | 65.8 | 16.1 ms |
| Lighthouse | 68.1 | 60.4 | 17.7 ms |
| Broken Bridge | 79.1 | 69.8 | 18.0 ms |
| Whispering Forest | 76.6 | 69.1 | 15.7 ms |
| Temple Entrance | 75.5 | 67.6 | 15.1 ms |
| Flooded Chamber | 70.7 | 62.5 | 16.5 ms |
| Overview from lighthouse | 80.0 | 71.3 | 16.5 ms |
| Fly-through: forest path | 84.5 | 70.6 | 15.1 ms |
| **Overall** | **76.0** | **63.6** | **18.0 ms** |

Greybox blocks are cheap, so this is the **ceiling**, not the final number: real models, textures, water,
rain and lighting in Phases 3–4 will cost a lot of it. The budget in DESIGN §10 (30 fps minimum, 45–60 goal
on Medium) has good headroom. Re-run after every art phase:

```
Builds\Greybox\OffScript3D.exe -benchmark -benchmarkOut C:\path\benchmark.txt -screen-width 1920 -screen-height 1080 -screen-fullscreen 1
```

## Known greybox limits (fixed in later phases)

- Ravine walls look jagged (2 m terrain resolution on near-vertical slopes): Phase 3 covers them with rock meshes.
- The "hidden" trail is a painted path through the thorn-wall gap; discovery, traps and climbing come in Phase 6.
- Trees are cylinders + spheres placed as separate objects (576); Phase 3 replaces them with instanced models and LODs.
- The player is a capsule with no animation; Phase 2 brings Aria's model and climbing.
- The player build was made with the Unity Editor open; numbers may be a few % better with it closed.
- The benchmark build had a since-fixed bug where the terrain paint (rock / sand / path) was lost on rebuild.
  Rendering cost is the same (same shader, same 4 layers), so the numbers stand.
