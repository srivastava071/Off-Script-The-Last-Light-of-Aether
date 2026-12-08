# Phase 4 — Light, sky, storm and quality: results

*2026-11-19 · Unity 6000.3.28f1*

## The sky is the clock

One value, **storm progress** (0 → 1), drives the whole mood. Same spot by the bridge, looking east:

| 0 · Golden hour | 0.5 · Overcast | 0.8 · Storm | 1 · Last storm |
|---|---|---|---|
| ![](images/phase4_storm_0.png) | ![](images/phase4_storm_05.png) | ![](images/phase4_storm_08.png) | ![](images/phase4_storm_1.png) |

The beacon at the height of the storm, seen from the harbour (before → 9 s after lighting it):

| Storm, beacon dark | Beacon lit: the clouds break, the beam sweeps |
|---|---|
| ![](images/phase4_beacon_off.png) | ![](images/phase4_beacon_on.png) |

What the storm progress controls (`Scripts/Environment/StormController.cs`, four keyframes + a "clearing" look):

| | Golden hour (0) | Overcast (0.5) | Storm (0.8) | Last storm (1) | Beacon lit |
|---|---|---|---|---|---|
| Sun | warm, 1.6, 22° | grey-white, 1.0 | cold, 0.45 | 0.32 | low warm dusk |
| Fog | 140–950 m warm | 100–700 m | 40–330 m | 25–230 m | 110–800 m warm |
| Colour grade | +10 sat, warm | −5 sat, cool | −25 sat | −40 sat, dark | +15 sat, warm |
| Wind (foliage sway) | 0.1 | 0.45 | 0.85 | 1.0 | 0.25 |
| Rain | — | drizzle | heavy | full | stops |
| Sea | calm turquoise | grey-green, waves | dark, big waves | darkest | calm |
| Storm wall (east) | thin band 1.15 km out | 800 m | 560 m, towering | 470 m | retreats and sinks |
| Lightning | — | — | every ~4–12 s | every ~3–5 s | — |
| Barrier shimmer | faint, steady | flickers | flickers hard | failing | strong, steady |

Also: the lighthouse beam (two rotating cones, lamp light, glowing lamp room) fades in when the beacon is lit; the
Sun Crystal's light breathes; leaves, bushes and grass sway (new `OffScript/Foliage` shader, grass most, tree
canopies least).

**Try it:** Play the Island scene · `[` / `]` scrub the storm · **F5** play the whole arc in 3 minutes ·
**L** light the beacon · **F6** cycle Low / Medium / High. Phase 6 will drive the storm from the story clock.

## Quality presets

| | Low | **Medium** (default) | High |
|---|---|---|---|
| Render scale | 0.7 | 0.8 | 1.0 |
| Shadows | 45 m, 1 cascade, 1K, hard | 80 m, 2 cascades, 2K, soft | 120 m, 4 cascades, 2K, soft |
| Grass distance / density | 22 m / 55 % | 35 m / 80 % | 60 m / 100 % |
| LOD bias | 0.6 | 1.0 | 1.5 |

All presets: HDR on, MSAA off, the unused "opaque texture" copy off, depth texture on (water), vSync on.
Set up by **Off Script → Set Up Quality Presets**.

## Frame rate on this laptop (Windows build, 1920×1080, Intel Iris Xe)

| Preset · weather | Overall avg | 1 % low | Forest (worst place) | Harbour |
|---|---|---|---|---|
| **Medium · golden hour** | **70.7** | 49.0 | **50.2** | 77.8 |
| **Medium · storm (rain, lightning)** | **70.2** | 47.1 | **49.0** | 80.1 |
| Low · storm | 100.6 | 80.2 | 84.6 | 106.7 |
| High · golden hour | 47.5 | 28.5 | 28.9 | 59.7 |
| *Phase 3 (old "PC" preset, no storm)* | *36.8* | *26.9* | *28.7* | *46.7* |

**Done-when met:** the storm arc tells the story's mood, and Medium holds ~50 fps or better everywhere on this
laptop, in calm and in storm (target: 30 minimum, 45–60 goal). High is meant for dedicated graphics cards; on Iris Xe
its forest sits at 29 fps. Rain and lightning cost almost nothing (−0.5 fps).

## Known limits

- The wind sways foliage but not the tree trunks; fine for this style.
- No thunder or rain sound yet (audio is Phase 7).
- Lightning flashes light the sky, fog and storm wall, but there are no visible bolts yet.
- The sun's position is fixed in the west; it only lowers and changes colour.
