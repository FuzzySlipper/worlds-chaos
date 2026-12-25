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
- **Planted forests (`ChaosCubeTrees`, toggle with `T` or `chaos.trees cubes|hybrid`)**:
  4 oak + 4 pine templates sharing the exact same 12.5 cm gnarled small-cube
  root/trunk/limb skeleton, streamed lazily in 64 m tiles through
  `engine.Vegetation` bound to Ring 0's `SpatialSession` (reaching `480 m`):
  - **`cubes`**: full tiny-cube trunks, limbs, and multi-lobe leaf clusters (4 cube-mesh LOD steps `1, 2, 4, 8`).
  - **`hybrid`**: identical small-cube trunks & branches paired with VGA pixel-art alpha-cutout sprite leaf cards (`content/textures/foliage/oak-leaves.png` & `pine-bough.png`, `NearestMipmapped`, wind flutter).
- **Grass methods (`ChaosGrassSystem` + Ring 0 voxel grass, cycle with `G` or `chaos.grass none|voxels|cube-flora|dagger-flora`)**:
  - **`voxels`**: actual non-collidable 12.5 cm grass & wildflower cubes baked directly into Ring 0's `SpatialSession` (no wind sway, 40 m Ring 0 reach).
  - **`cube-flora`**: fake 6.25 cm square cube-stalk clumps & cube wildflower buds scattered via `VoxelScenePresentation.SetScatter` across Ring 0 & Ring 1 (78 m reach, swaying in wind, zero alpha overdraw).
  - **`dagger-flora`**: rusty-dagger style perturbed fake-voxel jagged blade prisms + crossed pixel-art `dagger-tuft.png` cards via `SetScatter` across Ring 0 & Ring 1 (78 m reach, swaying in wind).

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

## Controls & Debug Commands

Launching via `rusty dev --live-debug` opens directly in **country mode** on
Redgate's 12.5 cm cobblestone plateau:

- `WASD` / `Space` / `C`: walk, jump, crouch on 12.5 cm small cubes
- `F`: toggle free flight (`32 m/s`, hold `Shift` for `96 m/s`)
- `G`: cycle grass mode (`None` → `Voxels` → `CubeFlora` → `DaggerFlora`)
- `T`: toggle tree mode (`Cubes` ↔ `HybridSprites`)
- `B`: blast a stratified crater at the crosshair
- `1`–`6`: jump between Redgate, Northbank, Millford, Stonebridge, Ashvale, and Highwatch
- `F2`: toggle between **country mode** (small-cube terrain) and **town mode** (Redgate interiors + Northbank grain convoy)
- Live debug commands: `chaos.inspect`, `chaos.mode country|town`, `chaos.grass <none|voxels|cube-flora|dagger-flora>`, `chaos.trees <cubes|hybrid>`, `chaos.goto <site>`, `chaos.fly true|false`, `chaos.blast [radius]`, `chaos.view <x> <z> <height> <yaw> <pitch>`
