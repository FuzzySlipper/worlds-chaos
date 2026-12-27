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
`VoxelSurfaceMode.GreedyCubes` `SpatialSession` rings backed by
`PreparationJobs` + deferred `ApplyResidency`:

| Ring | Cube size | Chunk width (`32³`) | Radius | Coverage | Role |
|---|---|---|---|---|---|
| **Near** (`Ring 0`) | `0.125 m` (12.5 cm) | `4 m` | 10 chunks (`40 m`) | `80 × 80 m` | Walkable, collidable, destructible (with persistent edit deltas) |
| **Mid** (`Ring 1`) | `0.5 m` (50 cm) | `16 m` | 11 chunks (`176 m`) | `352 × 352 m` | Non-collidable mid-distance terrain (10 m tucked skirt under Ring 0) |
| **Far** (`Ring 2`) | `2.0 m` | `64 m` | 11 chunks (`704 m`) | `1.4 × 1.4 km` | Non-collidable horizon terrain (28 m tucked skirt under Ring 1) fading into valley fog |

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
- **Planted forests (`ChaosCubeTrees`, cycle with `T` or `chaos.trees cubes|hybrid|painted`)**:
  4 oak + 4 pine templates sharing their placement and crown anchors,
  streamed lazily in 64 m tiles through
  `engine.Vegetation` bound to Ring 0's `SpatialSession` (reaching `480 m`):
  - **`cubes`**: full tiny-cube trunks, limbs, and multi-lobe leaf clusters (4 cube-mesh LOD steps `1, 2, 4, 8`).
  - **`hybrid`**: identical small-cube trunks & branches paired with VGA pixel-art alpha-cutout sprite leaf cards (`content/textures/foliage/oak-leaves.png` & `pine-bough.png`, `NearestMipmapped`, wind flutter).
  - **`painted`** uses tapered, forked oak limbs, straight pine trunks, [painted bark](../content/shaders/bark.wgsl) and tiered sprays with less flutter. See the [environment guide](environment-art.md).
- **Grass methods (`ChaosGrassSystem` + Ring 0 voxel grass, cycle with `G` or `chaos.grass none|voxels|cube-flora|dagger-flora|painted`)**:
  - **`voxels`**: actual non-collidable 12.5 cm grass & wildflower cubes baked directly into Ring 0's `SpatialSession` (no wind sway, 40 m Ring 0 reach).
  - **`cube-flora`**: fake 6.25 cm square cube-stalk clumps & cube wildflower buds scattered via `VoxelScenePresentation.SetScatter` across Ring 0 & Ring 1 (78 m reach, swaying in wind, zero alpha overdraw).
  - **`dagger-flora`**: rusty-dagger style perturbed fake-voxel jagged blade prisms + crossed pixel-art `dagger-tuft.png` cards via `SetScatter` across Ring 0 & Ring 1 (78 m reach, swaying in wind).
  - **`painted`** uses a matte turf material on grass, meadow and forest floor in all three rings. Two sizes of wind-bent fans grow in patches. Short grass fades by 32 m and the taller tufts by 56 m. Switching treatments changes the presentation of the ground without editing the voxels.

## Measured Vulkan Performance (1280×720, AMD Radeon RX 9070 XT)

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
- **Volumetrics & Atmosphere**: `VolumetricCloudsQuality.High` (3D raymarched cumulus), `VolumetricFogQuality.High` (crepuscular sunlit forest god-rays), blended `noon.png`/`sunset.png` sky dome, `SetAutoExposure`, `SetBloom`, and 4 live weather presets (`V` / `chaos.weather fine|mist|rain|storm`) including storm precipitation streaks and gleaming surface wetness (`SetWetness`).
- **Real 3D Ocean & Reflective River Water**: `engine.Ocean` (`OceanWater.Temperate`, bound to Ring 0's `SpatialSession` at `SeaLevel` so waves rebase automatically) paired with animated `MaterialWater` (`foam.png` + `ripples.png`) on inland rivers & lakes and `ScreenReflectionsQuality.High`.
- **Multi-Bounce Indirect GI**: 3-bounce `IndirectLightRequest` probe volume following the viewer in 16 m strides.
- **Live Wind**: `CameraView.SetWind` drives the meadow and the canopies. The painted tufts bend at the root and flutter at the tips. The trunks sway more slowly.
- **Custom Post-Process (`content/shaders/atmosphere-grade.wgsl`)**: filmic warm/cool split-tone grade, non-sky micro-contrast, and soft vignette (`P` / `chaos.post true|false`).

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
- `F`: toggle free flight (`32 m/s`, hold `Shift` for `96 m/s`)
- `V`: cycle weather (`Fine` → `Mist` → `Rain` → `Storm`)
- `M`: toggle graphics preset (`MAX 11/11` ↔ `Classic crisp`)
- `P`: toggle custom filmic post-process image effect
- **G** cycles grass outside the party (`None` → `Voxels` → `CubeFlora` → `DaggerFlora` → `Painted`).
- **T** cycles trees (`Cubes` → `HybridSprites` → `Painted`).
- **Shift+T** compares the painted pair with `DaggerFlora` and `HybridSprites`, including in the party.
- `B`: blast a stratified crater at the crosshair
- `1`–`6`: jump between Redgate, Northbank, Millford, Stonebridge, Ashvale, and Highwatch (`7`: scenic coastal headland, `8`: 6.25 cm wilderness cottage, `9`: cottage party)
- `` ` `` (backquote): toggle the in-game live-debug developer shell (Developer menu, Console, Renderer metrics, Scene tree) when running `rusty dev --live-debug`
- Live debug commands: `chaos.inspect`, `chaos.weather fine|mist|rain|storm`, `chaos.forecast`, `chaos.storm`, `chaos.push`, `chaos.tracks`, `chaos.graphics max|classic`, `chaos.post true|false`, `chaos.grass none|voxels|cube-flora|dagger-flora|painted`, `chaos.trees cubes|hybrid|painted`, `chaos.goto <site|coast|cottage|range>`, `chaos.fly true|false`, `chaos.blast [radius]`, `chaos.view <x> <z> <height> <yaw> <pitch>`
