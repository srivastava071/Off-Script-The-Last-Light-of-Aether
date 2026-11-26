# Off Script 3D — Roadmap

Graphics first, LLM later. One phase at a time; each phase ends in something you can **play or
see**, checked against its "done when" line before the next one starts.

## Part A — The world and its look

### Phase 0 · Setup — ✅ done 2026-11-18
- Install Unity Hub/CLI and the latest **Unity 6 LTS** with Windows build support.
- Sign in, activate the free Unity Personal licence (needs your OK).
- Create `OffScript3D/UnityProject` from the **URP 3D** template.
- Git: Unity `.gitignore`, Git LFS for models/textures/audio, folder structure from DESIGN §9.3.
- Packages: Input System, Cinemachine, AI Navigation, Terrain Tools, Shader Graph, Splines, Timeline.
- **Done when:** the empty project opens, enters Play mode, and is committed with LFS working.

### Phase 1 · Greybox island — ✅ done 2026-11-18 ([results](PHASE1_GREYBOX.md))
- 1 km terrain sculpted to the shape in [island_map.svg](island_map.svg): coast, north-west cliff,
  ravine, central forest area, east plateau, sunken chamber.
- Grey blocks for every place: piers and wreck, lighthouse tower, bridge with gap, temple door,
  chamber, routes as flattened paths.
- A capsule with Starter Assets third-person movement to walk everything.
- **Done when:** you can walk every route, timings are written down, sightlines in DESIGN §4.3
  work, and the frame rate on this laptop is measured.

### Phase 2 · Real characters — ✅ done 2026-11-19, all three ([results](PHASE2_CHARACTERS.md))
- Aria imported, humanoid rig, Mixamo locomotion set, Cinemachine over-shoulder camera.
- Sprint with stamina, jump, and climbing on marked rock faces.
- **Done when:** Aria runs from the harbour to the bridge and climbs the ravine, and it feels good.

### Phase 3 · Environment art pass — ✅ done 2026-11-19 ([results](PHASE3_ENVIRONMENT.md))
- Terrain materials, grass, trees with LODs, rocks, beach, shoreline.
- Stylized water shader (sea, ravine river, chamber).
- Hero pieces: lighthouse, rope bridge (with missing span), temple door mechanism, chamber, wreck.
- Props: timber planks, brass gear, toolkit, Sun Crystal.
- **Done when:** a screenshot from each of the six places looks like a finished game.

### Phase 4 · Light, sky and storm — ✅ done 2026-11-19 ([results](PHASE4_ATMOSPHERE.md))
- `StormController` driving sun, sky, fog, wind, clouds, rain, lightning and post-processing from
  one `stormProgress` value (DESIGN §7.2). Debug slider to scrub 0 → 1.
- Lighthouse beam, crystal glow, barrier shimmer, storm wall.
- Quality presets Low / Medium / High.
- **Done when:** scrubbing the slider tells the whole mood arc of the story, at budget frame rate.

### Phase 5 · All three characters — ✅ done 2026-11-19 ([results](PHASE5_PARTY.md))
- Kabir and Meera with their own looks and animations.
- `CharacterBody` (NavMeshAgent + Animator) so non-player characters walk the island.
- Character switch wheel with sky-camera transition.
- **Done when:** you can switch between all three, and the other two walk to a place you choose.

### Phase 6 · The story, playable (no LLM) — ✅ done 2026-11-19 ([results](PHASE6_STORY.md))
- ScriptableObject story data copied from the 2D game.
- `RuleBook`, `Intent`, `Perception`, `ScriptedBrain` (port of the 2D rule-based planner).
- Interactables: pick up, carry, give, repair bridge, detect traps, discover trail, repair
  mechanism, decode symbols, pull lever, flood timer, install crystal, activate lighthouse.
- `StoryDirector`: beats, objectives, storm warnings, twists as physical prefabs, four endings.
- Watch Mode with the director camera.
- **Done when:** a full run can end in each of the four endings, in Game Mode and Watch Mode.

### Phase 7 · HUD, menus and audio — ✅ done 2026-11-19 ([results](PHASE7_HUD_AUDIO.md))
- Minimap, full map, objective line, context prompts, radio subtitles, Mind View, ending report.
- Main menu, character select, pause, settings (quality preset, sensitivity, volume).
- Music that follows `stormProgress`, ambience, footsteps, SFX, mixer.
- **Done when:** a new player can finish a run without anyone explaining it.

### Phase 8 · Performance and polish — ✅ done 2026-11-24 ([results](PHASE8_PERFORMANCE_POLISH.md))
- Profile on this laptop; fix the worst offenders; occlusion culling; LOD tuning.
- Opening and ending cutscenes (Timeline).
- Windows build.
- **Done when:** the Windows build runs a full story at ≥ 30 fps on Medium on this laptop.

## Part B — The LLM directs the characters

### Phase 9 · Brain service — ✅ done 2026-11-24 ([results](PHASE9_BRAIN.md))
- `OffScript3D/Brain`: a small service (Python/FastAPI, mock provider by default, free-tier LLM
  providers when keys are set) that receives a Perception and returns a chosen Intent.
- `LlmBrain` in Unity, non-blocking; ScriptedBrain keeps acting while it waits.

### Phase 10 · LLM characters and Director — ✅ done 2026-11-24 ([results](PHASE10_RADIO_DIRECTOR.md))
- Characters choose strategies and react to surprises through the LLM.
- Radio: type or speak orders and questions; characters answer in character.
- LLM Director stages moments in Watch Mode (camera, music, allowed twists).

### Phase 11 · Learning and evaluation — ✅ done 2026-11-26 ([results](PHASE11_LEARNING_EVALUATION.md))
- Team journal / lessons across runs (from the 2D game), gameplay graphs, comparison of
  scripted vs. LLM runs for the capstone report.
