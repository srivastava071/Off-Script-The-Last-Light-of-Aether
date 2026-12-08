# Phase 2 — Real characters: results

*2026-11-19 · Unity 6000.3.28f1*

| Aria — the Explorer | Kabir — the Engineer | Meera — the Scout |
|---|---|---|
| ![Aria](images/aria.png) | ![Kabir](images/kabir.png) | ![Meera](images/meera.png) |

![Aria climbing the ravine wall](images/aria_climbing.png) ![Meera sprinting](images/meera_running.png)

## What exists

- **Three animated characters** built from free CC0 Quaternius packs (see `art-source/LICENSES.md`):
  each is an outfit body (Peasant / Peasant / hooded Ranger) + a head cut from a base body + eyes, eyebrows and
  hair, all skinned to one Humanoid skeleton. Character colours from the design: Aria amber/brown,
  Kabir blue (tinted), Meera green.
- **Animation**: idle → walk → jog → sprint blend, jump start / in air / land, falling, climb, climb-over-the-top.
  Clips play faster or slower to match each character's speed (Aria ×1.25, Meera ×1.0, Kabir ×0.8).
- **Aria's climbing** (only Aria): a sheer rock face on each ravine wall, 30 m north of the bridge.
  E or Space in front of the foot of a face, or at the top edge, starts the climb; W/S up/down, A/D sideways,
  Space lets go; climbing past the top edge pulls her over onto the rim. Hands and feet are placed on the rock
  with IK (the free libraries have no wall-climb loop), with a ledge pull-up clip at the top.
- **Sprint stamina**: 100 points, sprinting drains 18/s, refills 22/s after 0.8 s; when empty, sprint returns at 30.
- **Camera feel**: pulls back when sprinting (+1.1 m) and while climbing (+2.2 m, centred behind her).
- **Character switching for testing**: 1/2/3 swap the model, speed and abilities (the real switch wheel with
  the sky camera is Phase 5).

## How it's built (re-runnable)

| Menu (Off Script →) | What it does |
|---|---|
| Build Characters | Makes `Prefabs/Characters/{Aria,Kabir,Meera}.prefab`, their materials, the cut-out head meshes and `Art/Animation/Character.controller` |
| Build Greybox Island | Rebuilds the island scene, now with the three characters under the Player and the two climb faces |

Import rules for everything under `Assets/ThirdParty/Quaternius/` (Humanoid rig, axis conversion, looping
`_Loop` clips, 1K textures) are applied automatically by `Scripts/Editor/QuaterniusImportSettings.cs`.

## Verified (automated Play-mode test)

| Check | Result |
|---|---|
| Sprint speed Aria / Meera / Kabir | 10.0 / 8.0 / 6.4 m/s (8 m/s × 1.25 / 1.0 / 0.8) |
| Stamina drains while sprinting | 100 → ~20 after ~4.5 s |
| Aria climbs from the ravine floor | mounts at 3.5 m, climbs ~1.8 m/s, pulls over onto the rim at 25 m |
| Aria climbs down from the rim | mounts at the top edge, reaches the floor, steps off |
| Kabir tries to climb | refused (stays on the ground) |
| Animation clips | all found; no missing bones on hair, head or outfit parts |

## Budget

Measured: Aria 22.1 k triangles (8 meshes), Kabir 19.8 k (9), Meera 30.9 k (11; the ranger boots alone are 9 k),
1K textures. DESIGN §10 allows 15–25 k each; Meera is over, so Phase 8 can drop her bracers/belts at distance
or swap the boots. Only the active character is drawn in this phase. The full-island frame-rate
benchmark is re-run after Phase 3, when the environment art lands; the Phase 1 headroom (76 fps) easily covers
one skinned character.

## Known limits

- The climb is IK on a hanging pose, not a hand-animated climb cycle; good from the gameplay camera, a bit
  stiff up close. A proper climb loop (e.g. Mixamo, with an Adobe account) can replace it later without code changes.
- Kabir's blue is a tint over the Peasant texture, so his trousers also read slightly blue.
- Climbing exists only on the two marked faces; Phase 3 dresses them as real rock.
