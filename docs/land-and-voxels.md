# Land Generation & Large-Scale Small-Cube Voxel Terrain

Chaos and Opportunity uses [`RustyWorlds.Land`](https://github.com/FuzzySlipper/rusty-worlds/blob/main/docs/land.md)
for seeded 8.192 km country geography (`Chaos.Land`) and renders the playable
landscape with **small-cube voxels** ([Rusty Engine small cubes](https://wiki.dragonden.stream/wiki/rusty-engine/small-cubes):
merged `GreedyCubes` chunks with per-cube procedural shading, vertex occlusion,
Engine cube levels, and planted cube-mesh trees—not heightfields or smooth voxels).

## Architecture

### 1. Engine-free stratified country (`src/Chaos/Land/`)

- **`ChaosLandRecipe` & `ChaosLand`**: deterministic 8,192 m × 8,192 m country
  (`48 m` terrain spacing, coastal bay, central river valley, northern
  highlands, drowned lakes, rock strata). `PlaceFinder` selects **Redgate**,
  **Northbank** (≥ 1 km away), and four outposts (**Millford**, **Stonebridge**,
  **Ashvale**, **Highwatch**).
- **Stratified columns (`ChaosColumn`)**: every `(x, z)` query returns surface
  elevation, water surface/kind, slope, biome, rock kind, soil depth, and three
  material strata (`TopMaterial`, `SubsurfaceMaterial`, `BedrockMaterial`).
  `SampleChunkColumns` pre-filters site pads and road segments by chunk bounds
  and computes slopes from a 1-cell halo so background workers fill voxel chunks
  at < 1 ms per column.
- **Voxel-aligned pads & roads (`ChaosSitePad`, `ChaosRoadSegment`)**: settlement
  pads snap to the 12.5 cm cube pitch so greedy meshing merges town yards into
  minimal faces while blending smoothly into surrounding hills.

### 2. Concentric streaming small-cube rings (`src/Chaos/Voxels/`)

To span kilometres of open country while keeping playable ground at 12.5 cm
destructible resolution, `ChaosVoxelCountry` runs three concentric
`VoxelSurfaceMode.GreedyCubes` `SpatialSession` rings. Each uses the
Engine’s `VoxelStreamer` to load and evict chunks around the player.

| Ring | Cube size | Chunk width (`32³`) | Radius | Coverage | Role |
|---|---|---|---|---|---|
| **Near** (`Ring 0`) | `0.125 m` (12.5 cm) | `4 m` | 20 chunks (`80 m`) | `160 × 160 m` | Walkable, collidable, destructible (with persistent edit deltas) |
| **Mid** (`Ring 1`) | `0.5 m` (50 cm) | `16 m` | 11 chunks (`176 m`) | `352 × 352 m` | Non-collidable mid-distance terrain (8 m overlap under Ring 0) |
| **Far** (`Ring 2`) | `2.0 m` | `64 m` | 11 chunks (`704 m`) | `1.4 × 1.4 km` | Non-collidable horizon terrain (28 m tucked skirt under Ring 1) fading into valley fog |

The [active simulation](../src/Chaos/World/ChaosGround.cs) extends 76 m
around the player, leaving a 4 m chunk beyond it. The middle ring starts
at 72 m. Its inner edge follows the centres of the 4 m chunks and only
moves once the detailed surface covers the new opening plus a metre.
See [firearm reach](first-person-combat.md#firearm-reach-and-active-ground).

- **Lockstep `WorldOrigin` rebasing**: all three rings rebase together on
  **64-metre multiples** (an exact chunk boundary for Ring 2, Ring 1, and Ring 0)
  whenever the viewer moves ≥ 192 m from the current origin or teleports to
  another settlement.
- **Procedural small-cube shader (`content/shaders/cubes.wgsl`)**: driven purely
  from `ChaosVoxelPalette` linear base colours (no external textures), providing
  per-cube tone variation, brick-like strata patches, broad landscape stretches,
  close-up micro-grain, vertex-occlusion corner grime (`CornerShade = 0.42`),
  and odd-cube accents while respecting `surface.cube_width` for Engine cube
  levels (`SmallestCube = 2`).
- **Planted forests (`ChaosCubeTrees`, use **~ → World → Trees** or `chaos.trees cubes|hybrid|painted`)**:
  4 oak + 4 pine templates sharing their placement and crown anchors,
  streamed lazily in 64 m tiles through
  `engine.Vegetation` bound to Ring 0's `SpatialSession` (reaching `480 m`):
  - **`cubes`**: full tiny-cube trunks, limbs, and multi-lobe leaf clusters (4 cube-mesh LOD steps `1, 2, 4, 8`).
  - **`hybrid`**: identical small-cube trunks & branches paired with VGA pixel-art alpha-cutout sprite leaf cards (`content/textures/foliage/oak-leaves.png` & `pine-bough.png`, `NearestMipmapped`, wind flutter).
  - **`painted`** uses tapered, forked oak limbs, straight pine trunks, [painted bark](../content/shaders/bark.wgsl) and tiered sprays with less flutter. See the [environment guide](environment-art.md).
- **Grass methods (`ChaosGrassSystem` + Ring 0 voxel grass, use **~ → World → Grass** or `chaos.grass none|voxels|cube-flora|dagger-flora|painted`)**:
  - **`voxels`**: actual non-collidable 12.5 cm grass & wildflower cubes baked directly into Ring 0's `SpatialSession` (no wind sway, 80 m Ring 0 reach).
  - **`cube-flora`**: fake 6.25 cm square cube-stalk clumps & cube wildflower buds scattered via `VoxelScenePresentation.SetScatter` across Ring 0 & Ring 1 (78 m reach, swaying in wind, zero alpha overdraw).
  - **`dagger-flora`**: rusty-dagger style perturbed fake-voxel jagged blade prisms + crossed pixel-art `dagger-tuft.png` cards via `SetScatter` across Ring 0 & Ring 1 (78 m reach, swaying in wind).
  - **`painted`** uses a matte turf material on grass, meadow and forest floor in all three rings. Two sizes of wind-bent fans grow in patches. Short grass fades by 32 m and the taller tufts by 56 m. Switching treatments changes the presentation of the ground without editing the voxels.

## Measured Vulkan Performance (1280×720, AMD Radeon RX 9070 XT)

### Walking a street of 20 houses

The near ring streams the detailed terrain, its building meshes and their
collision together. Doubling its radius tests the cost of all three.

These walks used the terrain at `fe816a9`, with the street jump fixed to
move the player and the active ground together. Each run started a new
seed 7 game on the pinned Linux CoreCLR host, with six logical processors
reported to .NET, maximum graphics, painted trees and grass, the carbine
visible and probe lighting off. The RX 9070 XT rendered a 1280 × 720
Vulkan stream on a shared i7-12700K. Frame intervals include readback
and encoding. The next section
has window timing; the cost of a crowd remains open.

```text
chaos.street 125 poor_quarter rich_quarter 20
chaos.weather fine
chaos.sun 120 48
```

After the rings settled, the player walked down the middle of the
street at 4.5 m/s for 20 seconds, turned for 1.5 seconds, and walked
back for 20 seconds. The view turned about 29° to either side every
five seconds. Each run used the character controller and 2,490 fixed
steps. Only `NearSpec.RadiusChunks` changed between the two settings,
from 10 to 20. The 36 m live area and 32 m inner edge of the middle
ring stayed fixed.

| Walk | Near radius | Stream FPS | p95 frame gap | Gaps over 100 ms | p95 terrain update | Peak process RAM |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| First pair | 40 m | 23.63 | 63.1 ms | 3 | 14.5 ms | 1,928 MiB |
| First pair | 80 m | 19.93 | 80.5 ms | 12 | 20.9 ms | 2,782 MiB |
| Quieter pair | 40 m | 27.94 | 56.8 ms | 2 | 11.8 ms | 1,775 MiB |
| Quieter pair | 80 m | 28.32 | 53.7 ms | 8 | 14.6 ms | 2,830 MiB |

Frame gaps use the publication times from `engine.renderer`, deduplicated
by timestamp and simulation step. The p95 value is the 95th percentile
over one walk. Terrain update covers `ChaosVoxelCountry.Step` including
the three rings, refreshing the scene, trees and atmosphere. RAM is peak
sampled process RSS, taken every two seconds. A separate pair overlapped
a large test run, stretching one walk to 79 seconds, so both are excluded.

The FPS difference varied between pairs under different machine loads.
Both pairs showed more long gaps at 80 m. The typical resident count rose
from 978 to about 3,000 near chunks. The same path brought in 1,980
chunks at 40 m and 3,170 at 80 m. The player stayed grounded and reported
ready collision on every sampled update.

An additional 80 m walk moved the start of the middle ring to 72 m
to preserve 8 m of overlap and expanded the simulation radius to 76 m.
It delivered 28.86 FPS, a 51.5 ms p95 frame gap, two gaps over 100 ms,
14.6 ms p95 terrain update and 2,901 MiB peak RAM. This single run
changed both settings together, so it cannot identify which affected
the long gaps. This last configuration is now the default.

### 6 and 20 houses in 12.5 cm and 6.25 cm cubes

In a window on a quiet machine, 20 houses of 6.25 cm cubes hold 60 frames
a second, standing and walking, as do the other three streets. These runs
used `4d88bad` with the default 80 m near ring, seed 7, maximum graphics
and six logical processors, on the same machine as above. The window
drew 1280 × 684 with vsync on, on a private 60 Hz KWin display. No
residents or crowd were in the street, and larger windows were not measured.

```text
chaos.street 125|0625 poor_quarter rich_quarter 6|20
chaos.weather fine
chaos.sun 120 48
```

Each run started a new game, stood still for 20 seconds, then walked at
4.5 m/s: 90 m and back with 20 houses, 29 m and back three times with 6.
The table has the walks during which at least 75% of the machine's
processor time was idle.

| Street | Walks | Window FPS | Gaps over 25 ms | Processor drawing, median / p95 | GPU passes | p95 update | Peak process RAM |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 6 houses, 12.5 cm | 1 | 60.0 | 0.9% | 6.0 / 12.3 ms | 10.9 ms | 7.0 ms | 3,160 MiB |
| 6 houses, 6.25 cm | 1 | 60.0 | 0.7% | 6.6 / 12.3 ms | 10.2 ms | 7.0 ms | 3,345 MiB |
| 20 houses, 12.5 cm | 2 | 60.0 | 0.9% | 6.1 / 12.6 ms | 10.1–10.3 ms | 8.8–9.1 ms | 3,260–3,380 MiB |
| 20 houses, 6.25 cm | 3 | 59.2–60.0 | 0.7–3.2% | 7.3–8.0 / 13.0–17.0 ms | 9.8–9.9 ms | 8.4–9.5 ms | 3,162–3,576 MiB |

A gap over 25 ms means a missed refresh. GPU passes are the sum of the
median pass times. The card lowered its clock to about 2.0–2.3 GHz under
this load, so these times are not its limit.

Other work on the machine mattered more than the street. With only 13–58%
of the processor time idle, 6 coarse houses fell to 55.3 FPS, 6 fine to
57.7, 20 coarse to 56.4–59.6 and 20 fine to 48.6.

- **Graphics:** ray-traced direct light (3.6–3.9 ms) and the world pass
  (3.0–3.7 ms) are the largest passes, whatever the street.
- **Loading while walking:** the terrain's near ring brings in about 3,200
  chunks on the long walk with either cube size. Updates averaged 6–12 ms
  in frames over 25 ms and 1.2–1.5 ms in the others. Fine houses add
  nothing here, because they stay loaded in a session of their own.
- **Memory:** the street added 351–479 MiB of process RAM with coarse
  houses and 412–715 MiB with fine ones. The ranges overlap and include
  whatever else the game loaded meanwhile. GPU memory differed by about
  30 MiB between all window walks.

| Street | Cubes | Faces | Time to put up |
| --- | ---: | ---: | ---: |
| 6 houses, 12.5 cm | 183,254 | 8,896 | 1.0–1.2 s |
| 6 houses, 6.25 cm | 1,492,528 | 13,235 | 2.0–2.2 s |
| 20 houses, 12.5 cm | 654,040 | 31,134 | 1.3–1.4 s |
| 20 houses, 6.25 cm | 5,349,928 | 46,070 | 4.8–6.4 s |

One command builds all fine houses at once. On a busy machine 20 of them
took up to 8.9 s.

Through the 1280 × 720 stream the same streets reached 32–45 FPS at rest
and 27–37 FPS walking, leaving out one walk at 16.0 FPS with only 10% idle.
Reading back and encoding took a median of 16–20 ms per frame, so stream
FPS says little about the window.

### View A — Meadow & River Valley Hillside (Ashvale, ~15M solid cubes resident across 3 rings)

| Grass | Trees | World GPU | Shadows GPU | AO GPU | Scatter-Select GPU | Ring 0 Voxels |
|---|---|---:|---:|---:|---:|---:|
| `none` | `cubes` | 0.70 ms | 2.60 ms | 0.23 ms | 0.03 ms | 8,977,296 |
| `voxels` | `cubes` | 1.10 ms | 2.60 ms | 0.32 ms | 0.02 ms | 9,174,940 (+198k) |
| `cube-flora` | `cubes` | 1.25 ms | 2.36 ms | 0.41 ms | 0.03 ms | 8,977,296 |
| `dagger-flora` | `cubes` | 1.25 ms | 2.35 ms | 0.41 ms | 0.03 ms | 8,977,296 |
| `cube-flora` | `hybrid` | 1.35 ms | **0.81 ms** | 0.55 ms | 0.03 ms | 8,977,296 |
| `dagger-flora` | `hybrid` | 1.36 ms | **1.94 ms** | 0.57 ms | 0.03 ms | 8,977,296 |

### View B — Dense Woodland Close-Up (Northbank forest canopy)

| Grass | Trees | Stream FPS | Render ms | World GPU | Shadows GPU |
|---|---|---:|---:|---:|---:|
| `voxels` | `cubes` | 17.0 | 4.80 ms | 1.30 ms | 6.90 ms |
| `cube-flora` | `cubes` | 15.0 | 6.06 ms | 1.95 ms | 6.91 ms |
| `cube-flora` | `hybrid` | **28.6** | 5.83 ms | 2.39 ms | 6.93 ms |
| `dagger-flora` | `hybrid` | **39.4** | 5.37 ms | 2.11 ms | 7.10 ms |

## Full Engine Graphics Suite ("Cranked to 11", `ChaosAtmosphere`)

Fresh games in the [foliage study](art-direction.md#foliage-study) start with painted grass and trees. Saves remember both choices. The following renderer settings are shared across the treatments.

- **Hardware Ray Tracing** (`Chaos.csproj` manifest + `RendererSettings`): `RayTracedShadows`, `RayTracedDirectLight`, and `RayTracedReflections` (active on ray-query GPUs such as RX 9070 XT).
- **Volumetrics & Atmosphere**: `VolumetricCloudsQuality.High` (3D raymarched cumulus), `VolumetricFogQuality.High` (crepuscular sunlit forest god-rays), blended `noon.png`/`sunset.png` sky dome, `SetAutoExposure`, `SetBloom`, and 4 live weather presets (**~ → World → Weather** / `chaos.weather fine|mist|rain|storm`) including storm precipitation streaks and gleaming surface wetness (`SetWetness`).
- **Ocean and inland water.** The coast uses `engine.Ocean` at sea level. [ChaosInlandWater](../src/Chaos/Voxels/ChaosInlandWater.cs) draws lakes and rivers on a continuous surface over the voxel beds. Its 64 m tiles sample `WalkedGround` every 2 m and share edge heights. Lakes stay level and river surfaces follow the channel under bridges. Keeping water out of the overlapping terrain rings prevents visible vertical faces and double reflections. The waterline comes from the seeded land and does not simulate flooding.
- **Ripples.** The Engine's `MaterialWater` scrolls two [independently generated normal maps](../authoring/tools/water_normals.py) over a 48 m base repeat. The same local wind, rain and fog as the sky control ripple strength and roughness. To compare `chaos.weather fine`, `mist`, `rain` and `storm` on seed 7, use `chaos.view 2100 621 0 113 -16` for the ridge, `chaos.view 2121 666 0 100 -8` for the bank or `chaos.view 2625 -721 7 121 -20` for the Northbank bridge.
- **Multi-Bounce Indirect GI**: 3-bounce `IndirectLightRequest` probe volume following the viewer in 16 m strides.
- **Live Wind**: `CameraView.SetWind` drives the meadow and the canopies. The painted tufts bend at the root and flutter at the tips. The trunks sway more slowly.
- **Custom Post-Process (`content/shaders/atmosphere-grade.wgsl`)**: filmic warm/cool split-tone grade, non-sky micro-contrast, and soft vignette (**~ → World → Post processing** / `chaos.post true|false`).

### Measured 11/11 GPU Pass Breakdown (1280×720, AMD RX 9070 XT)

| Pass | Non-RT Volumetrics+Ocean | Full Hardware RT (`11/11`) | Notes |
|---|---:|---:|---|
| `world` | 3.10 ms | 2.27–4.81 ms | 3 concentric rings + scatter + hybrid trees |
| `shadows` / `ray-direct` | 1.76–1.92 ms | 0.44–5.39 ms (`ray-direct`) | RT direct light replaces shadow maps |
| `ray-blas` + `ray-scene` | — | ~30.9 ms (on rebuild) + 0.63 ms | Dominant RT cost when streaming chunks |
| `clouds` + `cloudscape` | 0.53 ms | 0.56–0.64 ms | High volumetric 3D cumulus |
| `volumetric-fog` | 0.24 ms | 0.37–1.07 ms | Forest god-rays / crepuscular shafts |
| `ocean-waves` + `surface` + `rays` | 0.19 ms | 0.78–1.45 ms | Rolling 3D sea + ray-traced reflections |
| `precipitation` (Storm) | 0.06 ms | 0.06 ms | 36,000 rain streaks |
| `image-effect` | 0.02 ms | 0.01–0.02 ms | `atmosphere-grade.wgsl` |

## Controls & Debug Commands

Launching via `rusty dev --live-debug` opens directly on Redgate's 12.5 cm cobblestone plateau in the single unified world:

- `WASD` / `Space` / `C`: walk, jump, crouch on 12.5 cm small cubes
- `E`: use doors, road signposts, levers, grain wagons, and speak to residents
- Press **~** (backquote) for the developer menu, console, renderer metrics and scene tree.
- **World** offers travel to sites and the coast, free flight (32 m/s, hold Shift for 96 m/s), weather, graphics, post processing, probes, grass and tree comparisons.
- **Range** offers live shooting and melee trials, weapon tuning and **Blast at crosshair**.
- **Studies** opens the cottage, cast, latch and handling previews.

- Live debug commands: `chaos.inspect`, `chaos.weather fine|mist|rain|storm`, `chaos.forecast`, `chaos.storm`, `chaos.push`, `chaos.tracks`, `chaos.graphics max|classic`, `chaos.post true|false`, `chaos.grass none|voxels|cube-flora|dagger-flora|painted`, `chaos.trees cubes|hybrid|painted`, `chaos.goto <site|coast|cottage|range|powder|penetration|impacts>`, `chaos.fly true|false`, `chaos.blast [radius]`, `chaos.view <x> <z> <height> <yaw> <pitch>`
