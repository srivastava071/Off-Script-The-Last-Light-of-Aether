# Off Script 3D — The Last Light of Aether (open-world version)

This folder holds the **3D open-world version** of *Off Script: The Last Light of Aether*.
It is a separate project from the 2D web game in `../backend` and `../frontend`:
nothing here imports from, edits, or depends on those folders. The story, characters and
rules are the same; the code and assets are new.

## Status

**Phase 0 done — project set up.** `UnityProject/` is a Unity **6000.3.28f1 (Unity 6.3 LTS)** URP 3D
project, not linked to Unity Cloud. Packages added on top of the template: Cinemachine 3.1.7,
Terrain Tools 5.3.3, Splines 2.9.2, and `com.unity.pipeline` (lets the Unity CLI drive the Editor);
AI Navigation, Input System, Timeline and URP come with the template. Folder layout from DESIGN §9.3
is under `Assets/_Project/`. Large files go through Git LFS (see `.gitattributes`).

Open it: Unity Hub → Add → `OffScript3D/UnityProject`, or `unity open OffScript3D/UnityProject`.

**Phase 1 done — greybox island.** Open `Assets/_Project/Scenes/Island.unity` and press Play to walk the
whole island as a test capsule (controls and measurements: [Docs/PHASE1_GREYBOX.md](Docs/PHASE1_GREYBOX.md)).
76 fps average on this laptop at 1080p.

**Phase 2 done — real characters.** Aria, Kabir and Meera are animated, clothed 3D characters (free CC0
Quaternius assets); Aria climbs the ravine walls; sprint has stamina ([Docs/PHASE2_CHARACTERS.md](Docs/PHASE2_CHARACTERS.md)).

**Phase 3 done — environment art.** Painterly terrain and grass, 576 real trees, rocks and bushes, stylized
water, a dressed harbour, a striped lighthouse, a rope bridge, a temple and a flooded chamber
([Docs/PHASE3_ENVIRONMENT.md](Docs/PHASE3_ENVIRONMENT.md)). 37 fps average at 1080p on the highest preset;
the Medium preset for this laptop comes in Phase 4.

**Phase 4 done — the sky is the clock.** Golden hour → overcast → storm → last storm, driven by one storm value;
lighting the beacon clears the sky and sweeps the island with the lighthouse beam. Low / Medium / High presets:
Medium runs at ~70 fps (forest ~50) on this laptop, even in the storm ([Docs/PHASE4_ATMOSPHERE.md](Docs/PHASE4_ATMOSPHERE.md)).

**Phase 5 done — the team.** Aria, Kabir and Meera are all on the island at once; hold Tab to switch (the camera
flies over the island), press O to order the others around; they find their own way on the NavMesh, respect the
broken bridge / hidden trail / locked gate, and answer on the radio ([Docs/PHASE5_PARTY.md](Docs/PHASE5_PARTY.md)).

**Phase 6 done — the story is playable.** All the 2D game's rules in 3D: carry the timber and gear, repair the bridge,
find the hidden trail, mark the snares, open the temple, outrun the flood with the Sun Crystal, light the beacon before the
storm — or watch the team do it alone (F8). All four endings verified ([Docs/PHASE6_STORY.md](Docs/PHASE6_STORY.md)).

**Phase 7 done — menus, HUD and sound.** A main menu over the island, character select, pause and settings; an objective
line and gold marker that always say what your explorer should do next; a minimap, a full map with the Mind View; an
ending report; music that follows the storm, sea, wind, rain, thunder, footsteps and story sounds (all CC0)
([Docs/PHASE7_HUD_AUDIO.md](Docs/PHASE7_HUD_AUDIO.md)). A test player following only the HUD finishes the story.

**Phase 8 done — performance and polish.** A whole story runs at 55–58 fps on Medium in the Windows build (1% low 35–43);
opening and ending cutscenes; Shift runs fast; the harbour is finally dressed and the characters stand on the ground
([Docs/PHASE8_PERFORMANCE_POLISH.md](Docs/PHASE8_PERFORMANCE_POLISH.md)). The graphics part (Part A) is complete.

**Phase 9 done — the LLM Brain.** `Brain/` is a small local service (FastAPI) that lets an LLM choose what the AI
explorers do, among the options their rules allow, grounded in what each one knows; free tiers (Groq, Gemini,
OpenRouter) or a mock; the game never waits for it. A whole story directed by a live LLM reached *The Light Returns*
([Docs/PHASE9_BRAIN.md](Docs/PHASE9_BRAIN.md), [Brain/README.md](Brain/README.md)). Start it with `Brain/start_brain.bat`.

**Phase 10 done — talk to them, and a Director.** Press **Enter** and talk to a teammate in your own words: they answer
in character from what they know and may act on it (or refuse). In Watch Mode an LLM Director chooses whose moment the
camera shows and narrates it ([Docs/PHASE10_RADIO_DIRECTOR.md](Docs/PHASE10_RADIO_DIRECTOR.md)).

**Phase 11 done — learning and evaluation.** Every run is recorded; a team journal turns long waits into lessons, tests
one per Watch run and keeps only what helps; a batch runner and report compare rules, LLM and learning
([Docs/PHASE11_LEARNING_EVALUATION.md](Docs/PHASE11_LEARNING_EVALUATION.md), [Docs/eval/EVALUATION.md](Docs/eval/EVALUATION.md)).
**All roadmap phases (0–11) are done.**

Read the design:

| Document | What it covers |
|---|---|
| [Docs/DESIGN.md](Docs/DESIGN.md) | Vision, how the story becomes a 3D island, characters, camera and controls, art direction, lighting and the storm, systems architecture, performance budget for this laptop, assets |
| [Docs/ROADMAP.md](Docs/ROADMAP.md) | The build order, phase by phase, each with a "done when" check. Graphics first, LLM later |
| [Docs/island_map.svg](Docs/island_map.svg) | Top-down layout of the island with real-world distances |

## Folder layout (planned)

```
OffScript3D/
  README.md          this file
  Docs/              design documents (start here)
  UnityProject/      the Unity 6 URP project (created in Phase 0)
  ArtSource/         raw downloads and source files (Blender etc.), stored with Git LFS
  Brain/             the LLM service that directs the characters (added in the LLM phases)
```

## Rule for this folder

Everything for the new version lives inside `OffScript3D/`. Story facts are copied from the
2D game's `backend/app/engine/aether.py` into this project's own data files, never referenced
across folders, so both versions can change independently.
