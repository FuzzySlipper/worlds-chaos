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

### Winter Porte road approach (1280 × 720 and 2560 × 1440 KWin windows)

These timings predate the [four playable waterfront interiors](town-blocks.md#through-the-customs-house).
That earlier pass had 47 meshes and 339 active instances at the quay.
The [district pass](valley-districts.md) adds three more playable shops,
room fittings and eight new sites. The measurements below do not cover
these changes, editing or resuming a save indoors.

Walking into the live terraced coastal port (**Winter Porte**: 9 blocks,
20 fine 6.25 cm buildings, 42 unique meshes, 335 active instances, south
wagon gate + enclosure walls, two High Steps flights, Silk Market, waterfront
quay, and 42.25 m seaward ferry pier) runs through `ChaosValleyTown` without
the 4.8–8.9 s one-shot freeze of `chaos.street`:

- **Dormant far away (`> 640 m`):** spawning at Redgate (`4.54 km` away) leaves
  Winter Porte `Dormant` (`0` meshes, `0 ms` startup cost).
- **Background blueprint + deferred GPU meshing:** entering `640 m` runs
  `PorteTownFactory.Build`, fine grid construction, tight empty-air cropping,
  and 50 cm coarse LOD downsampling on a background worker (`2.40–3.04 s` off
  the main thread). Meshes submit via `CubeMeshRequest.Deferred` (capped at 3
  in-flight workers, deduplicating `GenerateCoarseLod = false` assets so single
  paving/prop/revetment meshes upload once). Each building stays on its coarse
  silhouette until `IGraphicsService.ReadResourcePreparation().CompletedBatch`
  confirms its fine batch is resident, then swaps atomically on crossing `175 m`.

Each run started a fresh seed 7 game (`chaos.new`, `chaos.weather fine`,
`chaos.sun 120 48`, carbine visible, maximum graphics, painted grass and
trees, probe lighting off) on a private 60 Hz KWin Wayland window (`Vulkan on
AMD Radeon RX 9070 XT`, `60c1fca` + deferred runtime), then walked `360 m`
along the routed Northbank ferry road (`chaos.walk.porte 360`), through the
South Wagon Gate, down the upper High Steps, east around the Silk Market
pavilion, down the lower High Steps, across the quay, and onto the ferry pier
(`pos = (1468.0, 2.6, -2742.9)`), spanning 3 lockstep 64 m origin rebases.

| Window (actual render) | Host CPU idle | Approach FPS (in-town FPS) | Gap med / p95 / max | Gaps > 100 ms / > 500 ms | Draw med / p95 | GPU passes (gate / pier) | Prep (bg) / Peak upload | Peak RSS |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `1280 × 720` (`1280 × 684`) | 9.5% | 44.0 (49.4) | 18.9 / 48.9 / 150.1 ms | 9 / **0** | 15.6 / 41.3 ms | 10.1 / 5.2 ms | 3.04 s / 21.7 ms (`pier/0`) | 4,879 MiB |
| `2560 × 1440` (`2560 × 1404`) | 27.3% | 42.9 (48.5) | 20.3 / 46.1 / 168.7 ms | 8 / **0** | 16.7 / 37.2 ms | 12.2 / 11.3 ms | 2.40 s / 23.2 ms (`home/customs`) | 4,252 MiB |

- **No multi-second freeze:** zero gaps over `500 ms` at either resolution. All
  42 coarse + 42 fine meshes finished deferred preparation in `4.2–4.4 s` while
  the player was still `262 m` outside the South Gate, well ahead of the `175 m`
  coarse-to-fine display transition.
- **GPU headroom at 4× pixel area:** top-level median GPU passes stayed inside
  a 16.67 ms (60 Hz) budget at both resolutions — at `2560 × 1404`, `ray-direct`
  rose from `3.15 ms` to `6.24 ms` at the South Gate and `world` (including
  `ocean-surface` at `2.53 ms`) rose from `1.72 ms` to `4.45 ms` on the pier.
- **Shared-host CPU contention:** both walks ran on a busy shared machine
  (9.5–27.3% CPU idle); inside-town FPS (`48.5–49.4 FPS`) matches the earlier
  busy-host 20-house reading (`48.6 FPS` at 13–58% idle). Terrain streaming
  `streamMs` stayed `0.1 ms` median (`24.6–31.0 ms` p95 across origin rebases).

### Winter Porte with 20 parahuman residents (1280 × 720 and 2560 × 1440 KWin windows)

Populating Winter Porte on `RustyWorlds.Towns` (`ChaosPorteTownSource`,
`ChaosPorteDay`, `ChaosPorteLife`) with **20 named parahuman residents**
(8 licensed Asset Studio GNM v4 outfits with near/far LODs at 18 m / 16 m +
4 Motion Studio clip packs, shared `WalkCrowd` on a dedicated `0.25 m`
`WalkGrid`, `0` `TownFaults` and `0` live `SpotCheck` faults across 34 beds and
9 guest beds) was benchmarked on the exact same `360 m` Northbank road approach
(`chaos.new`, `chaos.porte.hour 8`, `chaos.weather fine`, `chaos.sun 120 48`,
`chaos.gun true`, `chaos.walk.porte 360`, `slow.on`) on the RX 9070 XT before
enabling simultaneous multi-district skylines:

| Window (actual render) | Host CPU idle | Approach FPS (in-town FPS) | In-town gap med / p95 / max | Typical CPU `Update` (`Timings`) | GPU passes (gate / market / pier) | GPU `skinning` | Resident `WalkCrowd` / `TownFaults` |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| `1280 × 720` (`1280 × 684`) | 73.9% | **57.87** (**58.58**) | 16.46 / 23.43 / **97.47 ms** | **0.85 ms** | 10.98 / **9.88** / 8.15 ms | **0.08 ms** | `0` stuck / `0` faults |
| `2560 × 1440` (`2560 × 1404`) | 67.0% | **49.98** (**56.51**) | 16.50 / 28.98 / **157.34 ms** | **0.98 ms** | 16.01 / **10.92** / 9.54 ms | **0.07 ms** | `0` stuck / `0` faults |

- **Near-zero steady-state resident cost (`Timings` + `SlowDebugModule`):**
  all 20 residents combined take **`0.03 ms`** median in `winter porte residents`
  (`0.001 ms` in `WalkCrowd`), **`0.03 ms`** in `winter porte draw`, and
  **`0.07–0.08 ms`** GPU skinning (with animated `ray-blas` at `~2.85 ms`,
  keeping total Silk Market GPU passes at `9.88 ms` at 720p and `10.92 ms` at
  1440p — comfortably inside the 16.67 ms 60 Hz budget).
- **Staggered body preloading:** `ChaosBodies` caches walk stride once per
  motion pack (4 packs instead of 16 meshes) and trickles 1 GLB/pack every 10
  frames starting at `260 m` (`2.9 ms` median, `4.6–5.7 ms` max per file) so
  waking at `140 m` never blocks a frame opening all 20 assets at once.
- **Rebase and autosave bottlenecks caught by `Timings`:** wiring `Timings`
  immediately surfaced (1) `WalkGrid.MoveOrigin` synchronously re-deriving
  Winter Porte's `0.25 m` grid (`673 ms` -> dropped to **`0.68–0.72 ms`** via
  deferred re-derivation on 64 m origin rebase), (2) 60 Hz weather polling
  inside `ChaosPorteLife` (`2.0 ms/frame` -> **`0.03 ms/frame`** via 10 s clock
  polling + weather revision check), and (3) `Skies.Fell` flushing 11 convoy
  wheel tracks across a 20-hour clock jump on autosave (`8,096 ms` -> `2,723 ms`
  after adding a 64 m `FrontsByLand` column cache and 180 s integration step;
  remaining cost lives inside `Skies.Fell` / `FrontsByLand.Near` allocations).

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
- **Ocean and inland water.** The coast uses `engine.Ocean` at sea level, fed a `513 × 513` (`16 m` spacing) bathymetry, Winter Porte harbour shelter, and sea-share grid via `engine.Ocean.SetCoast` ([ChaosCoast.cs](../src/Chaos/Land/ChaosCoast.cs), `#13322`) so storm swells damp out in shallows and never wash over dry coastal flats while open sea keeps full storm swell. [ChaosInlandWater](../src/Chaos/Voxels/ChaosInlandWater.cs) draws lakes and rivers on a continuous surface over the voxel beds. Its 64 m tiles sample `WalkedGround` every 2 m and share edge heights. Lakes stay level and river surfaces follow the channel under bridges. Keeping water out of the overlapping terrain rings prevents visible vertical faces and double reflections. The waterline comes from the seeded land and does not simulate flooding.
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

### Measured `SetCoast` Load & Warmed Ocean GPU Cost (`#13322`, 1280×720, AMD RX 9070 XT)

Measured at the identical settled shoreline view (`Seed 7`, `chaos.goto coast`, `pos=(-2776.0, 3.3, -1576.0)`, `weather=Storm`, `gfx=max`, 120 warmed frames, Engine `0.1.0-dev.b81924fe4b1e` / Worlds `0.1.127-dev`):

- **One-time load cost (cached per seed):** `ChaosCoast.Build` (`513 × 513`, `16 m` spacing) **`33.6–37.8 ms`** (Seeds 7/11/23 on `den-k8`) + `engine.Ocean.SetCoast` **`17.2 ms`**; **`0.00 ms/frame`** C# cost.
- **Per-frame GPU ocean passes (`gpu.passes`, 120-frame medians) & VRAM (`gpu.ocean.bytes`):**

| Pass / Metric | Without `SetCoast` (`9777757`) | With `SetCoast` (`#13322`) | Delta |
| --- | ---: | ---: | ---: |
| `ocean-surface` (med / max) | 1.456 / 2.486 ms | **1.340** / 2.056 ms | **-0.116 ms** |
| `ocean-waves` (med / max) | 0.115 / 0.539 ms | 0.151 / 0.534 ms | +0.035 ms |
| `ocean-rays` (med / max) | 0.074 / 0.178 ms | 0.080 / 0.376 ms | +0.006 ms |
| `ocean-mirror` (med / max) | 0.079 / 0.119 ms | 0.077 / 0.317 ms | -0.002 ms |
| `ocean-under` (med / max) | 0.160 / 0.402 ms | 0.185 / 0.480 ms | +0.025 ms |
| **Sum of ocean pass medians** | **1.884 ms** | **1.832 ms** | **-0.052 ms** |
| `world` total (med) | 2.416 ms | 2.351 ms | -0.065 ms |
| `gpu.ocean.bytes` | 43.2 MiB (`45,315,690 B`) | 47.2 MiB (`49,526,394 B`) | +4.0 MiB |

## Controls & Debug Commands

Launching via `rusty dev --live-debug` opens directly on Redgate's 12.5 cm cobblestone plateau in the single unified world:

- `WASD` / `Space` / `C`: walk, jump, crouch on 12.5 cm small cubes
- `E`: use doors, road signposts, levers, grain wagons, and speak to residents
- Press **~** (backquote) for the developer menu, console, renderer metrics and scene tree.
- **World** offers travel to sites and the coast, free flight (32 m/s, hold Shift for 96 m/s), weather, graphics, post processing, probes, grass and tree comparisons.
- **Winter Porte** shows the live `TownDrawing` SVG plan, bed/fault/resident counts, quick time-of-day jumps (`08:00`, `13:00`, `18:00`, `23:00`), and revive.
- **Stuck** and **Slow moments** expose Rusty Worlds' `WalkCrowd` stuck tracker (`stuck.*`) and update profiler (`slow.on|off|list|show|parts`).
- **Range** offers live shooting and melee trials, weapon tuning and **Blast at crosshair**.
- **Studies** opens the cottage, cast, latch and handling previews.

- Live debug commands: `chaos.inspect`, `chaos.weather fine|mist|rain|storm`, `chaos.forecast`, `chaos.storm`, `chaos.push`, `chaos.tracks`, `chaos.graphics max|classic`, `chaos.post true|false`, `chaos.grass none|voxels|cube-flora|dagger-flora|painted`, `chaos.trees cubes|hybrid|painted`, `chaos.goto <site|porte|porte-road|porte-quay|coast|cottage|range|powder|penetration|impacts>`, `chaos.porte.status`, `chaos.porte.town`, `chaos.porte.people`, `chaos.porte.hour <0..24>`, `chaos.walk <district> [startBackMetres]`, `chaos.walk.porte [startBackMetres]`, `chaos.fly true|false`, `chaos.blast [radius]`, `chaos.view <x> <z> <height> <yaw> <pitch>`, `stuck.list`, `slow.on|off|list|show|parts`
