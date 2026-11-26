# Phase 5 — Three characters, AI teammates, switching: results

*2026-11-19 · Unity 6000.3.28f1*

| The sky switch (camera over the island) | After switching to Meera: Kabir runs off to the bridge on his own |
|---|---|
| ![](images/phase5_sky_switch.png) | ![](images/phase5_meera_kabir_ordered.png) |

## The design, now in code (DESIGN §9.1 — "the brain decides, the body does")

| Piece | File | Job |
|---|---|---|
| **CharacterBody** | `Scripts/Characters/CharacterBody.cs` | Moves, climbs (Aria only), sprints on stamina, animates. Takes a `MoveCommand` each frame; decides nothing. |
| **PlayerBrain** | `Scripts/Brains/PlayerBrain.cs` | Keyboard + mouse → commands for whoever the player controls. |
| **AiBrain** | `Scripts/Brains/AiBrain.cs` | Orders *wait*, *follow*, *go to a place*: plans on the NavMesh, steers the same body, gets unstuck, reports by radio. |
| **Party** | `Scripts/Brains/Party.cs` | Who the player is; the sky-camera switch; orders; the radio log. |
| **PartyUI** | `Scripts/UI/PartyUI.cs` | Switch wheel, order menu, radio subtitles (placeholder look until Phase 7). |
| **AI NavMesh** | `Editor/IslandNavMeshBuilder.cs` | Baked with every path open; the broken bridge, hidden trail and locked gate **carve it while closed**, so opening a path in the story opens it for the AI instantly. |

Because the player and the AI drive identical bodies through the same command, the LLM phases only replace *what
is decided*, never how characters move.

## Controls

| Key | Action |
|---|---|
| **Hold Tab** | Switch wheel: world slows to ¼ speed, the three cards show who's doing what; move the mouse toward a card (or press 1/2/3), release Tab to switch |
| **1 / 2 / 3** | Switch to Aria / Kabir / Meera straight away |
| **O** | Radio orders: pick a teammate (1–3), then a place (1 Harbour · 2 Lighthouse · 3 Bridge · 4 Forest · 5 Temple · 6 Chamber), 7 Follow me, 8 Wait there |
| WASD, mouse, Shift, Ctrl, Space, E, R | As before (Aria climbs the orange faces) |

The switch: the camera rises ~110 m above the current character, flies across the island, and drops behind the
new one (~3.5 s). The character you leave stays where you left them (GTA rule); teammates who were following you
now follow the new character.

## Verified in Play mode (automated)

| Check | Result |
|---|---|
| Teammates follow the player | Kabir and Meera trail Aria as she walks off |
| Order Kabir → Broken Bridge | "On my way to the Broken Bridge. About 223 m." … arrives: "I'm at the Broken Bridge." |
| Order Meera → Temple while the bridge is broken and the trail hidden | "There's no way through to the Temple Entrance yet. I'll get as close as I can." |
| Switch Aria → Meera (sky camera) | Meera becomes the player, Aria waits where she was, no errors |
| Repair the bridge, order Kabir → Temple | A 250 m path now exists; he walks straight over the new planks |
| Route/barrier report after all this | unchanged (temple unreachable until a path opens) |

Not covered by the automated test (needs a real keyboard): the Tab wheel's mouse selection and the O menu
keystrokes. Both call the same `SwitchTo` / `OrderGoTo` that the test exercised.

## Known limits

- AI teammates walk, they don't climb (Aria's ravine climb is player-only for now) and don't use abilities yet — that
  arrives with the story in Phase 6.
- Teammates have no avoidance between each other beyond their colliders; fine for three characters.
- The radio is text only; voice and the LLM conversation are Part B.
