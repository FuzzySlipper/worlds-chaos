# Rendering People from Recipes

How **Chaos and Opportunity** draws any recipe-generated person (`DrawnPerson`)
— townsfolk, guards, convoy travellers, and soldiers — through one shared
piece-based renderer, what crowds of 20, 50, and 100 people cost on desktop
Vulkan, when a thinned far form becomes worthwhile, and how the browser page
stays within a practical download budget.

## Architecture

### Game-agnostic core (`src/Chaos/Residents/Core/PieceAssembly.cs`)

`PieceAssemblyPlanner` holds the reusable rules with no Chaos names, paths, or
Engine types (ready to move into `RustyWorlds` alongside `PlacePeopleGenerator`
once Winter Porte runs on it):

- **Near/far LOD with hysteresis (`PersonLodTuning`):** enters `Far` at `22 m`,
  returns to `Near` at `19 m` (3 m hysteresis band so nobody flickers while
  walking past the boundary), culls beyond `115 m`, and caps on-demand mesh
  opens at `MaxOpensPerFrame = 2`.
- **Piece planning (`PieceAssemblyPlanner.Plan`):**
  - **Near (`<= 22 m`):** `Coat` + `Head` + `Hair` + `Beard` (if worn) + `Hat`
    (if worn), plus blinking and synchronized multi-part head/neck turning.
  - **Far (`> 22 m`):** preserves `Coat` (outline and four-colour dye), `Head`
    silhouette, and `Hat`; drops `Beard`, blinking, and neck IK; drops `Hair`
    only when covered by a hat so bare-headed people never go bald at 22 m.
- **Deterministic far-first preload order (`CollectPreloadMeshes`):** deduplicates
  mesh paths for a place and puts far-visible pieces (`Coat`, `Head`, `Hat`)
  before near-only `Hair` and `Beard` so approaching a town shows silhouettes
  first.

### Chaos renderer (`src/Chaos/Residents/ChaosPersonRenderer.cs`)

- **Shared resources across all wearers:** meshes (`RenderResource`), textures
  (`TextureFilter.Nearest`), outdoor painted materials (`shaders/mapmaker.wgsl`
  with `settings = (surface, 0, 0, 0)` — zero per-wearer GPU materials), and
  piece `Appearance` handles are cached and reused across every wearer sharing a
  cut, colour, face, ink, or hat.
- **Strict on-demand streaming:** nothing is loaded at boot. Opening is bounded
  to `MaxOpensPerFrame = 2` (with `Deferred = true` GPU uploads) and
  `QueuePreload` / `PreloadOne` lets places trickle-load ahead of arrival. When a
  wearer upgrades from `Far` to `Near` while their extra near pieces are still
  opening, they keep drawing their existing `Far` parts rather than flickering
  invisible.
- **Motion and posture:** plays stride-matched `Standing-Idle` and `Walk`
  (measuring `ball_l`/`ball_r` stride once per frame), near-only `blink_L`/
  `blink_R` morphs, and synchronized `neck_01`/`head` joint overrides across all
  attached pieces. `ShiftOrigin` rebases tracked feet on 64 m world-origin
  shifts. Sitting and lying animations are tracked separately (`#13332`); until
  those clips land, `Lie` uses a laid-down transform and `Sit` stands cleanly at
  the seat spot.

## Desktop Vulkan Measurements (20 / 50 / 100 Wearers)

Measured from a **cold start** (zero people loaded beforehand) on desktop Vulkan
using the in-game crowd benchmark (`chaos.people.bench <count|off> [street|near|far]`
and `chaos.people.stats`):

- **Hardware / setup:** `Vulkan on AMD Radeon RX 9070 XT (RADV GFX1201)`,
  `1920×880` headless stream, Seed 7 (`porte-road`), `gfx=max` (RT shadows, RT
  direct light, volumetric fog/clouds, ocean), Engine `0.1.0-dev.b81924fe4b1e`.
- **Visual proofs:** Asset Studio Hub batch `fd-20270101-040025-ecbc03f1`
  (`20 street`, `50 street`, `100 street`, `100 far`).

| Scenario | Wearers (Near / Far) | Drawn Parts | Distinct Meshes / Tex / Mat / App | Disk Loaded | Process RSS (Delta) | Render ms (FPS) | GPU `skinning` | GPU `world` | GPU `ray-blas` | First / Full Appear |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **0 (cold baseline)** | 0 (0 / 0) | 0 | 0 / 0 / 0 / 0 | 0.0 MiB | 2304.7 MiB (—) | 7.80 ms (24.3) | 0.000 ms | 6.209 ms | 0.000 ms | — |
| **20 street** | 20 (20 / 0) | 89 | 56 / 49 / 162 / 72 | 102.1 MiB | 2481.7 MiB (+177 MiB) | 23.54 ms (16.5) | 0.469 ms | 5.108 ms | **9.739 ms** | 61.7 ms / 657.4 ms (771 ms wall) |
| **50 street** | 50 (38 / 12) | 201 | 78 / 62 / 274 / 131 | 151.8 MiB | 2558.5 MiB (+254 MiB) | 17.41 ms (21.1) | 1.001 ms | 4.150 ms | **9.671 ms** | warm / 236.3 ms |
| **100 street** | 100 (39 / 61) | 355 | 96 / 70 / 358 / 189 | 191.3 MiB | 2636.3 MiB (+332 MiB) | 24.69 ms (15.2) | 1.726 ms | 5.536 ms | **9.561 ms** | warm / 159.8 ms |
| **100 far** | 100 (0 / 100) | 300 | 96 / 70 / 358 / 189 | 191.3 MiB | 2644.5 MiB (+340 MiB) | 25.49 ms (17.0) | 1.648 ms | 4.969 ms | **9.515 ms** | 57.8 ms / 61.4 ms |
| **100 near** | 100 (100 / 0) | 436 | 102 / 70 / 374 / 199 | 195.8 MiB | 2663.7 MiB (+359 MiB) | 27.51 ms (15.5) | 1.947 ms | 5.453 ms | **9.527 ms** | 9.4 ms / 71.6 ms |

### What the numbers show

1. **Sharing scales sub-linearly.** Multiplying the crowd 5× (`20 -> 100`
   wearers) grows distinct meshes less than 2× (`56 -> 96`), disk footprint less
   than 2× (`102.1 -> 191.3 MiB`), and RSS delta less than 2×
   (`+177 -> +332 MiB`). Across 355–436 drawn parts, shared outdoor materials
   and appearances stay tightly bounded (`358` materials / `189` appearances at
   `100 street`).
2. **First appearance is responsive.** With `MaxOpensPerFrame = 2`, the first
   wearer renders in **61.7 ms** from a cold cache, and a full 20-person Winter
   Porte street streams in **~0.66 s** (`771 ms` wall) with zero multi-second
   boot or entry hitch.
3. **GPU skinning itself is modest — `ray-blas` is the real cliff.** On RX 9070
   XT, skinning scales cleanly (`0.469 ms` at 20, `1.001 ms` at 50, `1.726 ms`
   at 100 street, `1.947 ms` at 100 near). However, the moment *any* skinned
   pieces are active under `gfx=max`, **`ray-blas` jumps from `0.000 ms` to a
   flat `9.5–9.7 ms`** rebuilding ray-tracing BLASes for 89–436 skinned
   sub-meshes every frame.
4. **Why piece-dropping alone barely moves the needle at `100 far`.** Each
   atelier piece GLB is full-detail geometry (~28k tris coat, ~14.8k head, ~4.1k
   hair, ~7.3k beard, ~3.1k hat on a 125-joint rig — ~50–57k tris/person Near,
   ~44k tris/person Far). Dropping hair and beard at `> 22 m` trims `100 near`
   -> `100 far` from `436 -> 300` parts (-31%) and skinning from `1.947 -> 1.648 ms`
   (-15%), while `ray-blas` stays at `9.515 ms`.

## Far-Form Recommendation (Before Building Any Far Form)

- **For 20–50 people (Winter Porte's 20 residents, road convoys, Redgate /
  Northbank garrisons):** The shared piece renderer as built is ready to ship
  in Landings 3 and 4 without waiting for bespoke far assets.
- **For 50–100+ crowds, mid-range GPUs, and browser WebGPU:** Dropping only hair
  and beard leaves ~4.4M skinned triangles across 300 parts at 100 far people.
  Before authoring a far form, our recommendation is:
  - **Do not** bake one mesh per wearer (destroys piece sharing and multiplies
    disk and VRAM usage).
  - **Do not** use flat billboard sprites (breaks depth, shadow casting, and
    lighting against small-cube voxel streets).
  - **Do** build **one decimated low-poly body per `cut` plus low-poly `hat`**
    (or 1-mesh silhouette per `(cut, hat)`, ~1.5–2.5k tris total on a simplified
    ~25–30 bone walk/idle rig) that reuses the exact same 4-colour `mapmaker.wgsl`
    palette so coat outline, colours, and headwear stay unmistakable from afar,
    paired with an **Engine option to exclude distant (`> 22 m`) far-LOD skinned
    meshes from RT BLAS rebuilds** (letting raster shadows handle distant crowds).
    At 100 far wearers this cuts `300 parts / ~4.4M tris` down to `100 parts /
    ~0.2M tris` (~20× fewer triangles, 3× fewer animation instances, and removes
    the `9.5 ms` `ray-blas` cost for distant crowds).

## Browser / WASM Loading Budget

The full seven-faction wardrobe library on disk is **~737 MiB** across all cuts,
faces, hairs, beards, hats, and textures. A single town like Winter Porte needs
only **~102 MiB** (`56` meshes, `49` textures) for 20 varied residents, and
Winter Porte plus a large Straits Guard crowd (`100 street`) touches **~191 MiB**.

To keep the browser/WASM build usable without a multi-hundred-MiB upfront wait:

1. **Strictly on-demand per place:** never preload all seven factions at page
   load. Only request pieces worn by the active place (via `CollectPreloadMeshes`
   and `MaxOpensPerFrame = 2`).
2. **Far-first streaming:** `CollectPreloadMeshes` already orders `Coat`, `Head`,
   and `Hat` ahead of near-only `Hair` and `Beard`. Once the decimated far
   silhouettes above exist, the browser page should fetch the compact town far
   pack (~10–15 MiB per town) first and stream full-detail near pieces only as a
   wearer comes within `22 m`.
3. **No boot stall:** all mesh and texture opens use `Deferred = true` and obey
   `MaxOpensPerFrame = 2`, so the page enters gameplay immediately while people
   appear smoothly over the first ~0.7 s.
