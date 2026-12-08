# Phase 7 — HUD, menus and audio: results

*2026-11-19 · Unity 6000.3.28f1 · uGUI built in code (`Scripts/UI`), sound in `Scripts/Audio`*

| Main menu (over the island, camera swinging along the west coast) | Character select |
|---|---|
| ![](images/phase7_menu.jpg) | ![](images/phase7_characters.jpg) |
| **In play:** storm clock, one objective line, gold marker with distance, minimap, controls card | **Map (M) and Mind View:** everyone's goal as a dotted line, route status, Kabir's plan and beliefs |
| ![](images/phase7_hud.jpg) | ![](images/phase7_map_mindview.jpg) |
| **Ending report:** objectives, how the story went, one card per explorer, what next | **Settings** (saved automatically) |
| ![](images/phase7_ending_report.jpg) | ![](images/phase7_settings.jpg) |

## What a new player sees

1. **Main menu** over the island at golden hour: *Play · Watch the team · How to play · Settings · Quit*, with the
   premise in two sentences. Menu music (a sea shanty), waves and wind.
2. **Who will you be?** Three cards (Aria, Kabir, Meera) with what each is good at. A click starts the run *in place*:
   the camera flies down from the menu to the character — no loading screen the first time.
3. **In play** (DESIGN §6.4):
   - top right: **STORM IN 09:46**, the sky's phase, and **one objective line** — what *your* character should do next,
     with the distance. It comes from the same rules the teammates use (the planner is asked "what would you do?"
     without acting), so it is always right for the current state, for any character, after any twist.
     When it changes, it flashes and chimes.
   - a **gold marker** in the world (pinned to the screen edge when off-screen) and on the minimap;
   - the objectives list (fades out after 9 s without change; hold **H** to see it);
   - bottom: the context prompt in a pill (`[E] Repair the bridge 22.5 s`, or why not), progress bar, and radio
     subtitles (two lines, speaker in their colour);
   - **banners** for big moments (THE BRIDGE IS REPAIRED, A HIDDEN TRAIL!, THE STORM IS COMING …);
   - a short feed of what teammates did, fading after 8 s; a controls card for the first 16 s (**H** brings it back).
   - Aria gets climbing help: "Reach the temple across the ravine — climb down the ravine wall (**[E]** at the rock face)",
     the marker on the top of the climb.
4. **Map (M)**, pauses the game: the island from above (rendered by the editor), place names, the three explorers as
   arrows, a dotted line to where each is heading, the gold objective, the hidden trail once found (red until the
   snares are marked), and the state of every route. **Mind View** (1/2/3 or click): *doing now*, *why* (in the
   character's voice), what they carry, **believes vs reality** (red where they're wrong, e.g. "A hidden trail leads to
   the temple: thinks no — really yes"), and their recent memories — the 2D game's "look inside their head".
5. **Esc pauses:** Resume · How to play · Settings · Restart this run · Main menu · Quit. Music ducks, the world's sound pauses.
6. **Ending report** (after 2.5 s so the moment plays): the ending title and why, ✓/✗ objectives, the story beats with
   times, a card per explorer (route, how they reached the temple, metres walked, key tasks, snares), and *Play again as
   … · Play as … · Watch the team play it · Main menu*.

Watch Mode shows the planner's step for whoever the camera follows, plus a caption with **1 2 3**, **F10** and **M**.

## Sound

Everything is CC0 (fonts: SIL OFL) — sources, authors and pages in `art-source/LICENSES.md` and
`art-source/Extracted/Audio/MANIFEST.md`. Field recordings were made seamless (last seconds crossfaded into the start)
and converted to Ogg by a script; clips live in `Resources/Audio/<Music|Ambience|SFX|UI>/`.

| Layer | What drives it |
|---|---|
| **Music** | Menu (sea shanty) → *calm* until storm 0.4 → *tense* → *urgent* when the gate is open, under 90 s left, or storm > 0.78 → *ending* (triumphant-sad for wins, a short bittersweet piece for The Last Storm). Slow crossfades; ducked under the pause menu |
| **Sea** | Loud on the coast, fading inland (distance to the coastline polygon), stronger in the storm |
| **Wind, rain** | Wind with storm progress (half once the beacon is lit); light and heavy rain loops follow the rain amount |
| **Birds** | Fair weather only, louder in the forest |
| **Thunder** | Six claps; each plays after its lightning flash, delayed by how far away it struck |
| **Flooding chamber** | A 3D rushing-water loop at the chamber from the moment the gate opens |
| **Footsteps** | Every explorer, by stride and speed; grass / dirt (paths) / sand / stone from the terrain layer underfoot, wood on bridge and piers; landings |
| **Story** | Pick-up, put down, gear clank, hammering while repairing, lever + grinding gate, conch horn, snare, crystal chime, beacon, splash, twist rumble, warnings, radio blip |
| **UI** | Click, confirm, back, open, map open/close, objective chime |

**Mixer:** a code mixer (`AudioBus`): Master × Music / Effects / Ambience, set in Settings and saved (PlayerPrefs).
Unity's AudioMixer assets can't be created from editor scripts, and four buses are all this game needs.

## Verified

| Check | Result |
|---|---|
| Menu → Play → Play as Kabir | Story starts in place, objective "Pick up the brass gear at the harbour", marker at the gear |
| M / 1-2-3 / Esc / Esc / Resume | Map opens and pauses (time scale 0); Esc closes the map *without* opening the pause menu; second Esc pauses; Resume restores |
| **"New player" run, following only the HUD** (a test bot that goes to the marker and presses what the prompt says) as Kabir | gear → timber → repair bridge → fit gear → wait for Meera → repair lamp → regroup → light the beacon: **ending reached, all 4 objectives** |
| Watch Mode ×4 to the end | *The Light Returns* (Aria climb / Kabir bridge / Meera trail), ending report shown, ending music playing |
| Sound in the menu | menu music, waves, wind |
| Sound in play | calm music, birds, waves, wind, footsteps of all three on grass |
| Game Mode, time runs out | *The Last Storm* report (shown above) |

Bugs found and fixed: full-screen dims barely darkened bright HDR scenery (now near-opaque); E offered finished jobs
("The lamp already works") — finished jobs are no longer options; the toolkit's "Put down" prompt sat permanently
under Kabir — hidden unless it's the only thing to do with a teammate near; the old floating greybox place names are
hidden (the minimap names places now); the storm debug keys (L lit the beacon!) are off in story runs; the debug
overlay moved from H to F9 (H is the controls card).

## Frame rate

Windows build, 1080p, Medium, live Game Mode story with the full HUD, minimap and sound:

| | Phase 6 | Phase 7 |
|---|---|---|
| Golden hour, overall | 73.8 | **65.3** (forest 46.0) |
| Real storm (0.85) | — (the story clock overrode it) | **62.9** (forest 44.0) |

The HUD (several canvases rebuilt every frame) and ~15 audio sources cost about 8 fps — well inside the 30 fps budget;
Phase 8 can trim it (canvas splitting, fewer text rebuilds). The storm benchmark is now real: with `-storm` the story
clock is paused.

## Controls (complete)

| Key | | Key | |
|---|---|---|---|
| WASD / mouse | move / look | Tab (hold) · 1 2 3 | switch explorer |
| Shift / Ctrl / Space | sprint / walk / jump | O | radio orders (9 = carry on) |
| E | act on what's here, or climb | M | map + Mind View |
| X | put down / hand over | T | write a twist (Game Mode) |
| G | Meera's horn | H | controls card + objectives |
| Esc | pause / close | R | unstuck |
| F7 / F8 / F10 | quick new run / Watch Mode / Watch speed | F9 | developer overlay |

## Build order

`StorySetupBuilder.Run()` then **`HudSetupBuilder.Run()`** (renders the map picture to `Resources/UI/IslandMap.png`, adds
`GameUI` with the menus, map, audio and the menu camera), then the NavMesh bake.

## Known limits

- The menu backdrop shows mid-distance trees at their simplest LOD and a faint edge of the storm wall on the horizon
  (Phase 8: LOD tuning, wall fade).
- Freesound clips are the HQ previews (128 kbps MP3 → Ogg). Fine for ambience; originals can replace them later.
- The UI is mouse + keyboard; gamepad navigation works in menus (Input System UI module) but isn't tuned.
- Text is built with uGUI Text, not TextMesh Pro: simpler for code-built UI; very large scales look softer.
