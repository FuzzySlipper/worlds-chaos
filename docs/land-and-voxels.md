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
- **Planted small-cube forests (`ChaosCubeTrees`)**: 4 oak and 4 pine 12.5 cm
  cube-mesh templates (`Graphics.CreateCubeMesh` with 4 LOD steps `1, 2, 4, 8`
  reaching `480 m`) streamed lazily in 64 m tiles through `engine.Vegetation`
  bound to Ring 0's `SpatialSession` so trees track `WorldOrigin` rebases across
  the entire 8.192 km country.
- **Stratified destruction & persistence**: blasting a crater (`B` or
  `chaos.blast`) carves a ragged, material-strength-weighted sphere into Ring
  0's 12.5 cm cubes, exposing topsoil and underlying shale/sandstone/limestone/
  granite bedrock. Every cleared voxel is recorded in Ring 0's persistent edit
  table and replayed automatically whenever a chunk is evicted and re-admitted.

## Controls & Debug Commands

Launching via `rusty dev --live-debug` opens directly in **country mode** on
Redgate's 12.5 cm cobblestone plateau (~13M solid cubes resident across the 3
rings, ~2 s initial fill, < 1 ms steady-state streaming):

- `WASD` / `Space` / `C`: walk, jump, crouch on 12.5 cm small cubes
- `F`: toggle free flight (`32 m/s`, hold `Shift` for `96 m/s`)
- `B`: blast a stratified crater at the crosshair
- `1`–`6`: jump between Redgate, Northbank, Millford, Stonebridge, Ashvale, and Highwatch
- `F2`: toggle between **country mode** (small-cube terrain) and **town mode** (Redgate interiors + Northbank grain convoy)
- Live debug commands: `chaos.inspect`, `chaos.mode country|town`, `chaos.goto <site>`, `chaos.fly true|false`, `chaos.blast [radius]`, `chaos.view <x> <z> <height> <yaw> <pitch>`
