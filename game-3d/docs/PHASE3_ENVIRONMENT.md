# Phase 3 — Environment art: results

*2026-11-19 · Unity 6000.3.28f1 · all art CC0 (see `art-source/LICENSES.md`)*

| Harbour | Lighthouse | Broken Bridge |
|---|---|---|
| ![](images/phase3_harbour.png) | ![](images/phase3_lighthouse.png) | ![](images/phase3_bridge.png) |
| **Whispering Forest** | **Temple Entrance** | **Gate tunnel → Flooded Chamber** |
| ![](images/phase3_forest.png) | ![](images/phase3_temple.png) | ![](images/phase3_chamber.png) |

![The island from the lighthouse](images/phase3_view_from_lighthouse.png)

## What was added

| Area | What you see | Source |
|---|---|---|
| Terrain | Painterly grass, rock, sand and dirt-path textures: Poly Haven photos blurred and re-coloured to a stylized palette, with their normal maps | Poly Haven + code |
| Grass | Instanced grass tufts, wispy grass, flowers and clover on the grass areas, drawn up to 45 m | Quaternius Nature |
| Trees | 576 trees: common trees and pines (forest + open land), 15 giant twisted trees deep in the forest, 28 dead trees. Each has a cheap stand-in beyond ~60 m and disappears into the fog at distance | Quaternius Nature |
| Rocks and plants | 232 boulders (ravine walls, coast, lighthouse cliff), 326 bushes / ferns / flowers / mushrooms | Quaternius Nature |
| Thorn wall | 110 dense bushes and dead trees; the hidden-trail overgrowth's bushes disappear when the trail opens | Quaternius Nature |
| Water | Custom stylized water shader: depth colour, shoreline foam, waves and ripples, sun glint. Sea, a stream along the ravine floor, the chamber pool | `Art/Shaders/StylizedWater.shader` |
| Harbour | Wooden docks on the three piers, the wrecked ship, two houses, barrels, chests, anchor, a moored boat, fence posts, stones | Quaternius Pirate |
| Lighthouse | Generated tapered tower with red/white bands, stone plinth, iron gallery and railing, glass lamp room, red roof, door, empty crystal socket; keeper's cottage | Code + Pirate house |
| Rope bridge | 63 planks with sag, hand ropes and hangers; snapped ropes and dangling planks while broken; new pale planks appear when repaired (F1) | Code |
| Climb faces | Rock-textured with chalked orange hand-holds | Code |
| Temple | Stone-block facade, two columns, steps, glowing glyphs and seam on the door (they vanish when the gate opens), the gear mechanism with an empty axle where the harbour gear will go | Code |
| Chamber | Pool of water, ring of rock pillars, stone pedestal and the glowing Sun Crystal | Code + Nature |

Gameplay is unchanged: greybox blocks keep their colliders and only lose their renderers. The route and barrier
report run on the dressed scene gives the same numbers as Phase 1 (temple still unreachable until the bridge or
trail opens; all routes within 1 m of before).

## How it's built (re-runnable)

**Off Script → Build Greybox Island**, then **Off Script → Dress Island (Art Pass)**. The art pass
(`Scripts/Editor/IslandArtPass.cs`) re-creates everything under the `Art` object in about 2 seconds; materials,
generated meshes and textures live under `Assets/_Project/Art/`. Imported models get our URP materials through
material remaps saved in their `.meta` files.

## Frame rate on this laptop

Windows build, 1920×1080 full screen, Intel Iris Xe, **PC quality preset — the highest** (full resolution,
4 shadow cascades, 2K shadow map):

| View | Phase 1 greybox | **Phase 3 art** | 1% low |
|---|---|---|---|
| Abandoned Harbour | 73.7 | **46.7** | 40.2 |
| Lighthouse | 68.1 | **32.4** | 30.2 |
| Broken Bridge | 79.1 | **35.0** | 33.0 |
| Whispering Forest | 76.6 | **28.7** | 24.1 |
| Temple Entrance | 75.5 | **34.0** | 32.8 |
| Flooded Chamber | 70.7 | **40.7** | 38.6 |
| Overview from lighthouse | 80.0 | **42.9** | 41.0 |
| Fly-through: forest path | 84.5 | **34.2** | 26.0 |
| **Overall** | 76.0 | **36.8** | 26.9 |

The forest dips just below the 30 fps minimum **on the highest preset**. DESIGN §10 sets the target on the
**Medium** preset (render scale 0.8, 2 shadow cascades, 80 m shadows), which Phase 4 creates together with Low and
High. Easy wins already identified for Medium: render scale 0.8, 2 cascades, turn off the unused "opaque texture"
copy, grass distance 35 m. Phase 4 must re-run this benchmark and show the forest ≥ 30 fps on Medium.

## Known limits

- Leaves and grass don't sway yet (wind is Phase 4, with the storm).
- The ravine's lower walls still show the terrain's 2 m steps in places; boulders cover most of them.
- Lighting is a fixed late-afternoon baseline; the sky/storm progression is Phase 4.
- Floating place-name labels are still on (developer aid); the real HUD is Phase 7.
