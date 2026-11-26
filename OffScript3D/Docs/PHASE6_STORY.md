# Phase 6 — The story, playable (no LLM): results

*2026-11-19 · Unity 6000.3.28f1 · rules ported from the 2D game (`backend/app/engine`, `agents/planner.py`, `agents/director.py`)*

| Kabir repairing the bridge (E, progress bar, story log, storm clock, objectives) | The ending screen |
|---|---|
| ![](images/phase6_kabir_repairing.png) | ![](images/phase6_ending_screen.png) |

## What the 3D story is

The same story, rules and endings as the 2D game, played with real walking instead of timed travel:

| | In 3D |
|---|---|
| **Items** | Timber planks (heavy — Meera can't lift them; carrying slows you), brass gear, Kabir's toolkit, the Sun Crystal. Pick up with **E**, put down / hand over with **X** |
| **Stations** | Bridge (repair), temple door (fit the gear, decode the symbols, pull the lever), lighthouse door (repair the lamp, install the crystal, light the beacon), both ends of the hidden trail (search for it, mark the traps). **E** does the first allowed action; the prompt shows it — or why not ("Needs the timber planks") |
| **Abilities** | As in 2D: only Kabir repairs; only Meera detects traps and signals (**G**, horn); Meera or Aria decode / search (Meera faster); Aria or Kabir pull the lever (Aria faster); Aria climbs and steps over snares |
| **Hidden trail** | Overgrown and impassable until searched; until Meera blows her horn only those who were there know it exists; snares on it catch anyone (but Aria) until marked |
| **The gate** | Gear fitted + symbols decoded → lever → gate opens and the **flood clock** starts: 120 s, warning at 60, water visibly rising; anyone inside when it floods is trapped; a crystal left inside is lost |
| **The clock** | Game Mode deadline **10 minutes** (the undisturbed 3D story takes ~5 min 40 s — the same share of the clock as 2D). It drives the storm; warnings at 5:00, 2:00 and 1:00 left |
| **Timing** | 2D action durations ÷ 2 in real seconds (the 2D clock ran at 2×): bridge 22.5 s, mechanism 12.5, decode 10 (Meera) / 22.5 (Aria), lever 5 (Aria) / 20 (Kabir), lamp repair 10, install / light 5, snare 20 |
| **Twists** (Game Mode, **T**) | A tree across the Coast Road / Forest Path, a rockslide on the Cliff Stairs (physical, block the NavMesh, Aria or Kabir clear them), a wave carries the gear to the bridge, the storm a minute closer. Max 3, 45 s apart |
| **Endings** | Exactly the 2D precedence: *Costly Victory* (any optional objective failed), else *Unexpected Route* (anything but: Aria opens the gate and takes the crystal; Aria climbs, Kabir crosses the bridge, Meera takes the trail), else *The Light Returns*; *The Last Storm* when the crystal is lost or time runs out |

## The teammates' minds (ScriptedBrain — the 2D rule planner)

Every idle character re-decides from what *it* knows: universal rules (deliver the crystal, light the beacon),
then its role, then regroup at the lighthouse.

- **Kabir:** gear → timber (if he knows no way across) → repair the bridge → fit the gear → pull the lever himself if
  Aria isn't at the temple → fetch the crystal if Aria's absent and the flood leaves time → repair the lighthouse.
- **Meera:** search the forest for a hidden way → signal it with the horn → mark the traps → decode the symbols.
- **Aria:** to the temple (climbing down and up the ravine faces when there's no walkable way) → wait or decode → pull
  the lever → fetch the crystal if the flood leaves time (judged on the real walking distance) → deliver it.

In Game Mode the two you don't control follow these plans; a radio order (**O**) overrides it until "9 · carry on".
**Watch Mode (F8)**: all three play alone; the camera flies to whoever does something important; **F10** speeds up ×1/×2/×4.

## Verified (full runs in Play mode)

| Run | Ending | Detail |
|---|---|---|
| Watch Mode, undisturbed | **The Light Returns** at 5:40 | Aria by the ravine climb, Kabir by the bridge, Meera by the trail; gate and crystal by Aria; all 4 objectives |
| Watch, Aria held back | **An Unexpected Route** | Kabir opened the gate and ran in and out of the flooding chamber for the crystal himself |
| Watch, trail open but never searched | **A Costly Victory** | Kabir stepped in a snare (20 s stuck); "No one hurt by traps" failed |
| Watch, Aria held back (before the flood-timing fix) | **The Last Storm** | Nobody dared fetch the crystal; it was lost in the flood |
| **Game Mode** as Aria doing nothing, storm 90 s away | **The Last Storm** | "the temple gate was never opened"; teammates acted on their own; warnings fired |
| Game Mode as Kabir, by hand | — | E picked up gear and timber, E at the bridge repaired it (progress bar, 22.5 s, radio); Meera trying it: "Meera can't do that." |

Bugs found and fixed by these runs: Aria wedged on a 0.5 m temple step for 5 minutes (steps lowered to 0.25 m rises,
step height 0.5 m, the stuck-rescue no longer reset by re-planning); snares missed AI walkers cutting corners (they now
cover the trail's width, as in 2D); the flood-safety estimate was too timid (now uses the real path length).

## Frame rate

Windows build, 1080p, Medium, during a live Game Mode story: **73.8 fps average, forest 54.6** — the AI and story cost
nothing measurable (Phase 4: 70.7).

## Known limits

- Beliefs are simpler than the 2D game's per-character memory: the team shares what it sees except the hidden trail
  (until the horn) and the traps (until found or sprung). The LLM phases bring back richer private beliefs.
- AI teammates don't use twists' alternatives cleverly (they wait or clear; they don't re-route via the boat, etc.).
- HUD and menus are functional placeholders (Phase 7). Mode switching is by keys (F7 / F8), not a menu yet.
