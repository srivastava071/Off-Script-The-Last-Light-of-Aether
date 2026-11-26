# Off Script 3D — Design Document

*Version 0.1 · 2026-11-18 · Phase 0 (design)*

This document turns the existing story of *Off Script: The Last Light of Aether* into a 3D,
third-person, open-world game in Unity. It is written to be argued with: every big choice
states why it was made and what it costs, so the team can change it on purpose rather than by
accident.

---

## 1. Vision in one paragraph

Three explorers land on Aether Island at dusk with a storm wall closing in. The island is one
continuous 3D world you can walk, run and climb across, from the rotting harbour to the dark
lighthouse on the northern cliff. You play as one of them in third person, GTA-style, and can
switch between them at any time. The other two keep living their own plans: you see Kabir
hauling timber to the broken bridge while you, as Aria, climb the ravine wall. The sky tells
you how much time is left: warm golden light at landing, bruised purple clouds by mid-game,
lightning and rain at the end, until the lighthouse beam cuts through the storm, or doesn't.
Later, an LLM takes over as the mind of the characters and the Director, choosing what they do
and say inside rules the game enforces.

## 2. Design pillars

Each feature must serve at least one pillar. If it serves none, it waits.

1. **The island is the story.** Every story beat happens at a physical place you can see from
   somewhere else. The lighthouse is visible from almost everywhere; the broken bridge is visible
   from the coast road; the temple's glow is visible across the ravine.
2. **The sky is the clock.** No big countdown timer in your face. Light, weather, wind and
   music carry the deadline. (A small timer stays on the HUD for clarity.)
3. **Characters live without you.** Teammates walk, work, talk and change plans on their own.
   You can watch them, order them, or ignore them.
4. **Each character plays differently.** Aria climbs and jumps, Kabir builds and repairs, Meera
   sees what others can't. Switching character changes how you move through the same island.
5. **Runs well on the laptop we have.** The target machine is the team's own: Intel Iris Xe
   integrated graphics, i5-1235U, 16 GB RAM. A beautiful game that stutters is a worse game.

## 3. What "GTA style" means here (and what it doesn't)

We take the **structure** of a modern open-world game, not its scale or its content.

| We take | We leave out (for now) | Why |
|---|---|---|
| One seamless world, no loading screens between places | Huge city scale | The story has 6 places; a compact, dense island feels richer than a big empty one, and fits integrated graphics |
| Third-person over-the-shoulder camera, run / sprint / jump / climb | Combat, weapons, police | The story has no combat; Meera "cannot defeat creatures directly" |
| Character switching with a sky-camera transition | — | Fits three protagonists perfectly |
| Minimap with objective markers, full-screen map | — | Navigation in a 3D world needs it |
| Context prompts ("E · Repair bridge") | — | Replaces the 2D action panel |
| Radio to talk to teammates | — | The 2D game's radio command bar becomes in-world |
| Day → storm progression, weather | — | It *is* the deadline |
| Vehicles | Cars | Stretch goal only: a rowboat along the coast (an "unexpected route") |

## 4. The island

### 4.1 Scale

The 2D map coordinates are kept and scaled to metres (1 map pixel = 0.8 m), so the 3D island
keeps the same shape the team already knows. The playable land is about **850 m × 600 m**, on a
1 km × 1 km terrain surrounded by sea. That is small enough to cross in about 3 minutes of
jogging and big enough to feel like a real place. See [island_map.svg](island_map.svg).

| Place | Position (x, z) m | Height | Character |
|---|---|---|---|
| Abandoned Harbour | (152, 96) | 2 m | South-west shore. Rotting piers, wrecked supply ship half-sunk, crates. **Start point.** Timber planks and the brass gear lie in the wreck. |
| Lighthouse | (104, 424) | 55 m | North-west cliff top. Tall stone tower, empty crystal socket, a lamp room you can climb into. **Visible from almost everywhere.** |
| Broken Bridge | (376, 144) | 25 m | Rope-and-plank bridge over a 40 m deep, 18 m wide ravine. Middle span torn away, planks swinging in the wind. |
| Whispering Forest | (360, 392) | 20 m | Dense old forest in the island's centre. Fog pools between trunks, hunters' snares hidden under leaves. |
| Temple Entrance | (592, 256) | 30 m | East plateau beyond the ravine. Carved stone doorway sealed by a mechanism of gears and glowing symbols. |
| Flooded Chamber | (704, 424) | 4 m (28 m below the plateau) | Sunken hall in the north-east plateau, reached only through the roofed temple gate tunnel; a rim wall stops anyone dropping in from above. The Sun Crystal glows on a pedestal while water rises around it. |

### 4.2 The ravine shapes everything

A ravine runs from the south coast northward and ends inside the forest. It splits the island in
two: **west** (harbour, lighthouse, forest) and **east** (temple, chamber). Every route to the
temple must deal with it, which is exactly what the story's puzzle is:

| Route (story id) | In 3D | Who | Story rule kept |
|---|---|---|---|
| Cliff Stairs (`cliff_stairs`) | Switchback stone steps up the north-west cliff, harbour → lighthouse | Anyone | Normal path |
| Coast Road (`coast_road`) | Dirt track along the southern shore, harbour → bridge | Anyone | Normal path |
| Main Bridge (`main_bridge`) | The rope bridge itself. Broken: a visible gap you cannot cross. Kabir rebuilds it plank by plank with the timber | Anyone once repaired | Starts `BROKEN`; repaired with timber + toolkit by Kabir |
| Ravine Climb (`ravine_climb`) | Climbable rock face with handholds down and up the ravine | **Aria only** | Needs the climb ability; slower than the bridge; can't be blocked |
| Forest Path (`forest_path`) | Trail from harbour north-east into the forest | Anyone | Normal path |
| Hidden Forest Trail (`forest_trail`) | Overgrown animal track around the head of the ravine. Hidden until Meera discovers it. Snares along it | Anyone after discovery | Hidden; traps until Meera marks them; Aria can bypass traps by climbing |
| Temple Gate (`temple_gate`) | Tunnel behind the temple door down into the chamber | Anyone once open | Locked until the mechanism is repaired (gear) and symbols decoded; floods 120 s after opening |

North of the ravine's head, a **thorn wall** of dense undergrowth runs to the north coast; the hidden trail
is the only gap in it. Deep water (more than 1.2 m) can't be waded, by the player or by AI, so nobody
walks round the ravine mouth through the sea. The greybox route report checks all of this
automatically: with the bridge broken, the trail hidden and the gate locked, the temple is unreachable.

Because the ravine is a real 3D object, the player can *try* things the story didn't plan:
look for another way down, watch Aria climb from the bridge, see the hidden trail from the
lighthouse once it's discovered. That is the "Off Script" idea in physical form.

### 4.3 Sightlines (pillar 1)

Planned in greybox before any art is made:

- From the harbour: lighthouse silhouette on the cliff (north), bridge ropes (east along shore).
- From the lighthouse: the whole island, including the temple glow — the best "map" view.
- From the bridge: the temple plateau directly across; Aria's climb route below.
- From the forest: almost nothing (it's claustrophobic on purpose), except the lighthouse top
  through gaps in the canopy.
- From the temple: the lighthouse far to the west, so you always know where the crystal must go.

### 4.4 Life on the island

The island is abandoned, so no crowds. Life comes from: wind in grass and trees, seabirds,
crabs on the beach, swinging bridge planks, flickering barrier shimmer at the coastline,
waves, and the three characters themselves. All cheap to render.

## 5. Characters

Same three characters, same abilities and limits as the 2D game.

| | Aria — The Explorer | Kabir — The Engineer | Meera — The Scout |
|---|---|---|---|
| Colour | Amber `#f2a541` | Blue `#4fa3d1` | Green `#7bc67e` |
| Look | Light jacket, rolled sleeves, climbing gloves, satchel | Work overalls, tool belt with the toolkit, goggles on forehead | Hooded cloak, short bow-like signalling horn, map case |
| Move speed (jog) | 6.25 m/s (×1.25) | 4.0 m/s (×0.8) | 5.0 m/s (×1.0) |
| Special movement | **Climb** marked rock faces, **jump** gaps | Can't jump gaps | — |
| Special interaction | **Inspect clues** (highlights hints) | **Repair** bridge, mechanism, lighthouse; **build** bridge | **Detect traps**, **discover routes**, **decode symbols**, **signal** (horn reaches all teammates), **distract** |
| Special view | — | "Diagnose" view: shows what a broken thing needs | **Scout Sense** (hold Q): world desaturates, traps and hidden trails glow |
| Carry | 2 items, heavy OK | 3 items, heavy OK | 2 items, no heavy |

Each character's colour is used consistently: outfit accent, minimap icon, radio subtitle
colour, name tag. Players should recognise who is who from 100 m away by silhouette and colour.

### 5.1 Animation set (per character)

Locomotion (idle, walk, jog, sprint, turn, jump, fall, land), climbing (Aria), carry heavy
object (two-handed), pick up, hammer / repair loop, crank / pull lever, kneel and inspect,
talk gestures, signal horn (Meera), wade through water, celebrate, exhausted. All humanoid
rigs so one animation can be shared across all three.

## 6. Player experience

### 6.1 Modes (same as the 2D game)

- **Game Mode:** you choose a character; the other two are autonomous. Deadline enforced.
- **Watch Mode (Default Mode):** all three are autonomous. The camera becomes a director's
  camera that cuts between characters at story moments (a free fly camera is also available).
  This is also the best demo mode for the capstone presentation.

### 6.2 Controls (keyboard + mouse; gamepad mapped the same way)

| Action | Key | Gamepad |
|---|---|---|
| Move / look | WASD / mouse | Left / right stick |
| Sprint (stamina) | Shift | Left stick click |
| Jump / climb (Aria) | Space | A |
| Interact (context prompt) | E | X |
| Scout Sense (Meera) / Diagnose (Kabir) | Hold Q | LB |
| Switch character | Hold Tab → wheel | D-pad down |
| Radio: type or speak an order | T (V to push-to-talk) | D-pad up |
| Map | M | View |
| Pause menu | Esc | Menu |

### 6.3 Camera

Cinemachine third-person follow camera, slightly over the right shoulder. It pulls back when
sprinting and when the character is near a big landmark, tightens indoors (temple tunnel,
chamber), and frames both the character and the rock face while climbing. Character switch:
the camera rises into the sky above the current character, pans across the island, and drops
down onto the new one (about 2 seconds). This is also a natural moment to show the storm's
progress from above.

### 6.4 HUD (minimal, UI Toolkit)

- Bottom-left: round **minimap** with location names, teammates as coloured arrows, objective
  marker, discovered routes.
- Top-right: current objective in one line, small storm timer.
- Bottom-centre: context prompt ("E · Pick up Timber Planks").
- Radio subtitles: speaker name in their colour, two lines max.
- Full-screen map (M): the island from above, teammates' current goals, discovered routes,
  Mind View access (the 2D game's "look inside their head" feature stays).
- Everything fades out after a few seconds of no change, so the island is the screen.

## 7. Art direction

### 7.1 Style: stylized realism

**Recommendation: stylized, not photorealistic.** Think painterly, slightly chunky shapes,
strong silhouettes, rich colour, clean readable materials.

Why:
- **Hardware.** Photorealism needs high-resolution textures, many polygons, heavy lighting and
  lots of video memory. Iris Xe shares system RAM and would run it at a low frame rate.
- **Assets.** We can't make realistic humans ourselves, and free realistic assets come from many
  sources with clashing looks. Free stylized packs (see §11) share one coherent style.
- **Readability.** The story depends on seeing a broken bridge, a marked trap, a glowing crystal
  from far away. Stylized shapes and colour do that better.
- **It ages well.** Stylized games look good for years; cheap realism looks dated at once.

If the team later moves to a stronger GPU, the same scenes can take higher-quality materials,
shadows and post-processing through the quality presets (§10) without rebuilding the world.

### 7.2 Colour script (the sky is the clock)

The storm clock (0 → deadline) drives one value, `stormProgress` (0 → 1). Everything below
blends from it, so the mood changes continuously, not in jumps.

| Story time | Sky and light | Fog | Weather | Sound |
|---|---|---|---|---|
| 0 % landing | Golden-hour sun low in the west, long warm shadows, teal sea | Light, warm | Calm, gentle wind | Waves, birds, soft theme |
| 50 % "half the time is gone" | Sun behind clouds, light turns cooler, purple storm wall on the horizon | Thicker, blue-grey | Wind rises, trees sway harder, first drops | Gulls leave; low drums |
| 80 % "lightning strikes the harbour" | Dark, green-grey sky, lightning flashes light the island | Heavy | Rain, strong wind, waves crash | Thunder, rain, tense theme |
| Beacon lit | Lighthouse beam sweeps the island, clouds break, warm light returns | Clears | Rain stops | Theme resolves |
| Last Storm (failure) | Total darkness, only lightning, the barrier shimmer fails | Full | Storm | Theme collapses |

### 7.3 Signature visuals (where we spend effort)

1. **The lighthouse beam** at the end: volumetric-looking beam (cheap cone mesh + additive
   shader), sweeping light, cloud break. The emotional payoff.
2. **The Sun Crystal**: emissive, pulsing, lights the chamber and the carrier's face as they run.
3. **The flooding chamber**: water plane rising in real time over 120 s, with caustics on the walls.
4. **The storm wall** on the horizon: huge scrolling cloud card that creeps closer.
5. **The barrier shimmer** around the island's coast, flickering more as time runs out.
6. **Scout Sense**: screen desaturates, traps and hidden trails glow in Meera's green.

### 7.4 Rendering setup

- **Unity 6 (latest LTS) with URP** (Universal Render Pipeline). URP is built for mid- and
  low-end GPUs; HDRP is not an option on Iris Xe.
- One real-time directional light (sun/moon) driven by `stormProgress`; ambient from a gradient
  that blends with it. No baked global illumination, because the light changes all game.
  Light probes for characters in the forest and temple tunnel.
- Post-processing (URP Volume): tone mapping (ACES/Neutral), colour grading per story phase,
  bloom (crystal, beam, lightning), vignette (subtle), light depth of field only in cutscenes.
  SSAO only on the High preset.
- Custom Shader Graph shaders: stylized water (depth colour, foam, waves), wind sway for
  foliage, barrier shimmer, crystal glow, Scout Sense highlight.

## 8. How the story becomes 3D set pieces

The nine story beats of the 2D game, each as something the player sees:

| Beat | 3D moment |
|---|---|
| The team lands | Opening shot: rowboat bumps the pier, camera rises to show the island, storm on the horizon, lighthouse dark. Control fades in. |
| Bridge found broken | Arriving at the bridge, a plank snaps off and falls into the ravine; the camera briefly frames the gap. |
| A way across is found | Bridge: Kabir carries timber, kneels, hammers planks in one by one (visible progress). Climb: Aria descends the rock face. Trail: Meera's horn call, the trail glows on the map. |
| Team reaches the temple | The door's gear mechanism and symbols glow as someone approaches. |
| Mechanism solved, gate opens | Kabir fits the brass gear, Meera decodes symbols (UI overlay of glyphs), lever pulled, door grinds open with dust and rumble. The 120 s flood clock starts: water sound below. |
| Someone wades into the chamber | Tunnel down, light shifts to crystal blue, water at the knees. |
| Crystal retrieved | Lifting the crystal: flash of light, the chamber starts to flood faster. Run! |
| Crystal reaches the lighthouse | Carrier climbs the spiral stairs, crystal in hands lights the walls. |
| Beacon lit | Crystal installed, Kabir's repair done, the beam ignites, ending sequence. |

**Twists** (player-written in the 2D game: "a tree falls across the Coast Road") become physical:
a tree actually falls, a rockslide blocks a path, a wave washes an item away. Each twist type
maps to a prefab that can be spawned at a route.

**Endings:** The Light Returns, A Costly Victory, An Unexpected Route, The Last Storm — each with
its own short in-engine ending shot, then the ending report screen (objectives, routes each
character took, adaptations, graphs).

## 9. Systems architecture

### 9.1 The key idea: the "brain" is separate from the body

The 2D game's best decision was: *the AI chooses, the rules decide.* We keep it.

```
            ┌───────────────────────────── Unity (OffScript3D/UnityProject) ─────────────────────────────┐
            │                                                                                             │
 Input ───► │  PlayerBrain ─┐                                                                             │
            │               ├─► Intent ─► RuleBook (validate) ─► CharacterBody (NavMesh + Animator) ─► World│
 Story AI ─►│  ScriptedBrain┤      ▲                                                                      │
            │               │      │  "MoveTo(bridge)", "PickUp(timber)", "RepairBridge", "Say(...)"       │
 LLM (later)│  LlmBrain ────┘      │                                                                      │
            │                Perception ◄── what this character can see / knows (not the whole world)     │
            │                                                                                             │
            │  StoryDirector: clock, beats, objectives, storm, twists, endings                            │
            └─────────────────────────────────────────────────────────────────────────────────────────────┘
                     ▲ later: HTTP/WebSocket
                     ▼
            OffScript3D/Brain  (LLM service: character minds + Director, free-tier providers, mock by default)
```

- **CharacterBody** knows how to *do* things in 3D: walk with a NavMeshAgent, play animations,
  carry objects, climb. It never decides anything.
- **Brains** decide. Every brain receives the same **Perception** (what this character can see
  and remembers, not the whole truth) and returns an **Intent**. The player's controller is
  just another brain. This is what makes "LLM controls the characters" a drop-in later step
  instead of a rewrite.
- **RuleBook** checks every intent against the story rules (abilities, carrying, route status)
  and returns a reason when it says no, so characters can explain refusals, exactly like the
  2D game.
- **StoryDirector** owns time, story beats, objectives, storm warnings, twists and endings.

### 9.2 Data

Story data (locations, routes, objects, character profiles, beats, objectives, timings) lives in
Unity **ScriptableObjects** under `Assets/_Project/Data/`, copied from the 2D game's
`aether.py`. Locations in 3D are scene markers (`LocationAnchor`) that link to their data asset,
so designers can move a place in the editor without touching code.

### 9.3 Project structure (inside UnityProject/Assets)

```
_Project/
  Art/          Materials, Shaders (Shader Graph), Textures, VFX, Models (imported)
  Audio/        Music, Ambience, SFX, Mixers
  Data/         ScriptableObjects: Characters, Locations, Routes, Objects, Story
  Prefabs/      Characters, Interactables, Environment, Twists, UI
  Scenes/       Boot, MainMenu, Island (one big scene), Sandbox (test scenes)
  Scripts/
    Core/       GameBootstrap, GameClock, Services
    Story/      StoryDirector, Beats, Objectives, Endings, Twists
    World/      WorldState, Routes, Interactables, LocationAnchor, Hazards
    Characters/ CharacterBody, Abilities, Carry, Climb, Animation
    Brains/     IBrain, Perception, Intent, PlayerBrain, ScriptedBrain, (LlmBrain later)
    Rules/      RuleBook, ActionCatalog
    Camera/     ThirdPersonRig, SwitchCamera, DirectorCamera
    Environment/StormController, SkyController, Water, Wind, Lighthouse
    UI/         HUD, Minimap, Map, Radio, Menus, EndingReport
  Settings/     URP assets per quality preset, Volume profiles, Input actions
ThirdParty/     imported asset packs, kept untouched so they can be updated
```

### 9.4 Packages

URP, Input System, Cinemachine, AI Navigation (NavMesh), Terrain Tools, Shader Graph, VFX Graph
(only if it runs well on Iris Xe; otherwise the built-in Particle System), UI Toolkit,
TextMeshPro, Timeline (cutscenes), Splines (roads, bridge ropes), Unity's Starter Assets Third
Person Controller as a starting point for movement.

## 10. Performance budget (Intel Iris Xe)

| Item | Budget |
|---|---|
| Target | 1080p window, URP render scale 0.8, **stable 30 fps minimum, 45–60 fps goal** on Medium |
| Draw calls (after SRP batching) | < 800 visible |
| Triangles on screen | < 1.0 M |
| Characters | 3 main (~15–25 k triangles each), simple wildlife (< 2 k) |
| Shadows | 1 directional, 2 cascades, 80 m distance (Medium) |
| Terrain | One terrain, 1 km², 4 texture layers, details (grass) to 60 m |
| Trees | GPU-instanced, LOD groups ending in billboards at ~150 m |
| Texture memory | < 1 GB (atlases, 1K–2K textures, compression on) |
| Transparency | Minimal overdraw: rain as particles near the camera only, fog as a post effect |
| Culling | Occlusion culling baked for the forest and temple interiors |

Three **quality presets**: Low (integrated graphics minimum), Medium (target for this laptop),
High (dedicated GPUs: SSAO, longer shadows, denser grass, higher render scale). Phase 8
profiles the real game on this laptop with the Unity Profiler and Frame Debugger.

## 11. Assets: where they come from

Only assets with licences that allow use in a student project, recorded in
`OffScript3D/ArtSource/LICENSES.md` as they are added.

| Need | Source (free) | Notes |
|---|---|---|
| Characters | **Quaternius** Universal Base Characters + Modular Character Outfits – Fantasy (CC0) — *in use since Phase 2* | Outfit body + head cut from the base body + hair; tinted to the character colours |
| Animations | **Quaternius** Universal Animation Library 1 & 2 (CC0) — *in use*; Mixamo optional later | Locomotion, jump, repair, carry, ledge pull-up; wall climbing done with IK |
| Nature, rocks, props | **Quaternius**, **Kenney** (CC0) | Stylized, consistent |
| Textures, sky | **Poly Haven** (CC0) | Terrain textures, HDRI skies (stylized via grading) |
| Movement starter | Unity **Starter Assets – Third Person** | Official, free |
| Sound | Freesound (check each licence), Kenney audio | Waves, wind, thunder, footsteps |
| Unique hero pieces | Made in Blender by the team | Lighthouse, temple door mechanism, rope bridge, Sun Crystal |

Hero pieces are built by us because they *are* the story; nobody else's lighthouse will match.

## 12. The LLM part (later — designed now so the graphics work doesn't block it)

Not built in the graphics phases, but the architecture above is shaped for it:

- **LlmBrain** sends a character's Perception (compact JSON: where it is, what it carries, what
  it knows, its goal, recent events, teammates' messages, the player's orders) to the Brain
  service and receives an Intent chosen from the list of actions the RuleBook says are possible
  right now. It can choose; it cannot invent actions.
- **LLM Director** watches the story and can stage moments: move the camera, trigger an
  allowed twist, change the music, choose which character's moment to show in Watch Mode.
- **Dialogue:** characters answer the player's radio messages in character, grounded only in
  what they know; replies shown as radio subtitles (and optionally spoken with text-to-speech).
- **Never blocks the game:** characters keep doing their ScriptedBrain plan while the LLM
  thinks; slow or invalid answers are discarded. Mock provider by default, free tiers
  (Groq, Gemini, OpenRouter) when keys are set — same approach as the 2D game.

## 13. Risks and how we handle them

| Risk | Impact | Plan |
|---|---|---|
| Iris Xe can't hold frame rate | Choppy game | Stylized art, budgets in §10, profile from Phase 1, quality presets |
| Unity is new to the team | Slow progress | Small phases, each ending in something playable; Sandbox scenes to learn safely |
| Mismatched free assets look cheap | Ugly game | One style source per category, unified colour grading, recolour to the palette |
| Large binary files bloat Git | Slow clones, broken repo | Git LFS for models, textures, audio; Unity `.gitignore` excludes `Library/` |
| One big island scene causes merge conflicts | Lost work | Additive sub-scenes per area (Harbour, Ravine, Forest, Temple, Lighthouse) so teammates edit different files |
| 3D travel takes longer than 2D | Story feels slow | Deadline retuned after greybox playtests (expect ~15–20 min story) |
| LLM latency in a real-time 3D game | Characters freeze | ScriptedBrain keeps acting; LLM answers are suggestions applied when they arrive |

## 14. Decisions to confirm

1. **Art style:** stylized realism (recommended) vs. realistic.
2. **Unity version:** latest Unity 6 LTS, installed with the Unity CLI and a free Unity Personal licence.
3. **Single large island scene** split into additive area sub-scenes (recommended for teamwork).
4. **Character source:** Quaternius-style stylized models + Mixamo animations.
