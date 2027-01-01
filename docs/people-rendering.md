# Rendering People from Recipes

How **Chaos and Opportunity** draws any recipe-generated person (`DrawnPerson`)
— townsfolk, guards, convoy travellers, and soldiers — through one shared
piece-based renderer, what crowds of 20, 50, and 100 people cost on desktop
Vulkan, when a thinned far form becomes worthwhile, and how the browser page
stays within a practical download budget.

## Inspect a place

On level ground try `chaos.people.place court-of-hours all drawn`.
This runs the actual place generator and draws its household ahead
of you with the shared renderer. To see a single resident close up,
try `chaos.people.place wind-road road-guest drawn`. Substitute
`plain`, `stars`, `eclipse` or `wanderer` for `drawn` to compare a
different trace for this preview only. Clear the line with
`chaos.people.place off all drawn`. This shares the benchmark's
preview slot. It gives nobody a new schedule or a new home.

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

[ChaosFittings](../src/Chaos/Residents/ChaosFittings.cs) adds the
river fans, horns, footwear and wandering sun to both plans where
needed. Preloading uses the same list. The eight piece slots also
set the spacing between two wearers' draw IDs. [Court traces](court-traces.md#population-recipes)
can appear over any of the finishes. A star chart changes the head
and coat appearance keys, an eclipse changes the head alone and a
wandering sun adds a separate animated piece. The underlying face
and coat meshes stay shared.

### Chaos renderer (`src/Chaos/Residents/ChaosPersonRenderer.cs`)

- **Shared resources across all wearers:** meshes (`RenderResource`), textures
  (`TextureFilter.Nearest`), outdoor painted materials (`shaders/mapmaker.wgsl`
  with `settings = (surface, 0, 0, 0)` — zero per-wearer GPU materials), and
  piece `Appearance` handles (keyed by `(MeshPath, AppearanceKey)` so distinct
  hair or beard styles never collide) are cached and reused across every wearer
  sharing a cut, colour, face, hair, beard, ink, or hat.
  The material key includes the trace, mask and cutout flag. Read
  the optional mask as linear data alongside the sRGB skin. The
  same dye and pose calculations serve the street and the fitting
  room in [ResidentPaint](../src/Chaos/Field/ResidentPaint.cs).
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

Measured on desktop Vulkan using the in-game crowd benchmark
(`chaos.people.bench <count|off> [street|near|far]` and `chaos.people.stats`):

- **Hardware / setup:** `Vulkan on AMD Radeon RX 9070 XT (RADV GFX1201)`,
  `1920×880` headless stream, Seed 7 (`porte-road`), `gfx=max` (RT shadows, RT
  direct light, volumetric fog/clouds, ocean), Engine `0.1.0-dev.b81924fe4b1e`.
- **Two distinct latency metrics** (both measured from a single batch start at
  `chaos.people.bench` spawn):
  - **C# Publish + Pose (`firstPublished` / `allPublished`):** elapsed time in
    `ChaosPersonRenderer.Play()` *after* `boxes.Draw`, `boxes.Publish()`,
    `CreateInstance`, `SetMorphWeights`, and `SetLayers` have all run (binding
    and host-side publication only; includes already-bound wearers on repeats).
  - **Rendered Frame Visible (`firstVisible` / `fullVisible`):** elapsed wall
    time until a live RGBA frame captured from `/__rusty/product/runtime/frames/capture`
    shows actual rendered wearers on the street (verified both by lower-frame
    pixel diff strictly above ambient foliage drift and by inspecting the
    captured PNGs), after deferred GPU mesh/texture uploads complete.
- **Visual proofs:** Asset Studio Hub batch `fd-20270101-040025-ecbc03f1`
  (`20 street`, `50 street`, `100 street`, `100 far`).

### Cold Starts (Fresh Process per Size, Zero Wardrobe Assets Preloaded)

Each cold-start row ran in its own fresh `rusty dev` process with zero people
meshes or textures loaded beforehand (cold baseline RSS `2324.8–2335.3 MiB`,
`render = 11.19 ms`, `21.4 fps`, `skinning = 0.000 ms`, `ray-blas = 1.199 ms`):

| Cold Scenario | Wearers (Near / Far) | Drawn Parts | Distinct Meshes / Tex / Mat / App | Disk Loaded | Process RSS (Delta) | Render ms (FPS) | GPU `skinning` | GPU `world` | GPU `ray-blas` | C# Publish+Pose (First / All) | Rendered Visible (First / Full) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **0 (cold baseline)** | 0 (0 / 0) | 0 | 0 / 0 / 0 / 0 | 0.0 MiB | 2335.3 MiB (—) | 11.19 ms (21.4) | 0.000 ms | 6.602 ms | 1.199 ms | — | — |
| **Cold 20 street** | 20 (20 / 0) | 89 | 56 / 49 / 162 / 77 | 102.1 MiB | 2557.6 MiB (+222 MiB) | 13.69 ms (19.2) | 0.427 ms | 6.935 ms | **10.378 ms** | 76.9 ms / 624.9 ms | **533.0 ms** / **798.9 ms** |
| **Cold 50 street** | 50 (41 / 9) | 206 | 78 / 62 / 276 / 142 | 151.8 MiB | 2611.6 MiB (+281 MiB) | 20.31 ms (18.5) | 0.948 ms | 6.571 ms | **9.540 ms** | 64.4 ms / 822.8 ms | **396.6 ms** / **1049.7 ms** |
| **Cold 100 street** | 100 (40 / 60) | 356 | 92 / 70 / 349 / 193 | 187.9 MiB | 2749.0 MiB (+424 MiB) | 26.19 ms (13.0) | 1.542 ms | 7.275 ms | **10.288 ms** | 74.3 ms / 1258.5 ms | **481.5 ms** / **1499.7 ms** |

### Warm Repeats & Warm Increments (Same Process After Cold 20 Street)

Subsequent steps in Session 1 reuse already-loaded wardrobe meshes, textures,
materials, and appearances. Each increment except the in-place repeat clears to
an empty street first so pixel-diff visibility starts from 0 wearers:

| Warm Scenario | Wearers (Near / Far) | Drawn Parts | Distinct Meshes / Tex / Mat / App | Disk Loaded | Process RSS (Delta) | Render ms (FPS) | GPU `skinning` | GPU `world` | GPU `ray-blas` | C# Publish+Pose (First / All) | Rendered Visible (First / Full) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Warm repeat 20 street (in-place)** | 20 (20 / 0) | 89 | 56 / 49 / 162 / 77 | 102.1 MiB | 2565.1 MiB (+230 MiB) | 14.02 ms (19.7) | 0.427 ms | 6.930 ms | **10.379 ms** | 19.1 ms / 19.1 ms | 113.2 ms / 232.5 ms |
| **Warm increment 50 street** | 50 (39 / 11) | 203 | 77 / 62 / 273 / 140 | 151.2 MiB | 2648.7 MiB (+313 MiB) | 18.14 ms (19.6) | 0.970 ms | 4.131 ms | **10.481 ms** | 19.5 ms / 206.9 ms | **123.4 ms** / **366.9 ms** |
| **Warm increment 100 street** | 100 (39 / 61) | 357 | 94 / 70 / 357 / 202 | 190.4 MiB | 2710.1 MiB (+375 MiB) | 23.05 ms (19.1) | 1.710 ms | 4.277 ms | **10.347 ms** | 14.3 ms / 174.7 ms | **106.2 ms** / **349.4 ms** |
| **Warm 100 far (forced Far)** | 100 (0 / 100) | 300 | 94 / 70 / 357 / 202 | 190.4 MiB | 2717.5 MiB (+382 MiB) | 22.00 ms (19.1) | 1.566 ms | 4.175 ms | **10.310 ms** | 10.7 ms / 10.7 ms | **192.5 ms** / **192.5 ms** |
| **Warm 100 near (forced Near)** | 100 (100 / 0) | 436 | 102 / 70 / 376 / 237 | 195.8 MiB | 2746.6 MiB (+411 MiB) | 26.71 ms (17.1) | 1.865 ms | 4.474 ms | **10.349 ms** | 15.4 ms / 62.3 ms | **127.9 ms** / **252.8 ms** |

### What the numbers show

1. **Sharing scales sub-linearly.** Multiplying a cold crowd 5× (`20 -> 100`
   wearers) grows distinct meshes less than 2× (`56 -> 92`), disk footprint less
   than 2× (`102.1 -> 187.9 MiB`), and RSS delta less than 2×
   (`+222 -> +424 MiB`). Across 356–436 drawn parts, shared outdoor materials
   and appearances stay tightly bounded (`349–376` materials / `193–237`
   appearances).
2. **Cold first-visible appearance vs. C# publish latency.** With
   `MaxOpensPerFrame = 2` and `Deferred = true` GPU uploads, C# finishes binding,
   publishing, and posing the first wearer in **64–77 ms**, and the first
   visibly rendered wearers appear in captured Vulkan frames at **~400–533 ms**
   cold (reflecting deferred GPU mesh/texture upload + first rasterized frame).
   The full crowd settles visibly in **~0.80 s** (20 cold), **~1.05 s** (50
   cold), and **~1.50 s** (100 cold) without multi-second stalls. On a warm
   cache (re-entering a street or expanding a crowd), first visible frames land
   in **~106–128 ms** and full crowds settle in **~0.19–0.37 s**.
3. **GPU skinning itself is modest — `ray-blas` is the real cliff.** On RX 9070
   XT, skinning scales cleanly (`0.427 ms` at 20, `0.948–0.970 ms` at 50,
   `1.542–1.710 ms` at 100 street, `1.865 ms` at 100 near). However, the moment
   skinned pieces are active under `gfx=max`, **`ray-blas` jumps from `~1.2 ms`
   to `9.5–10.5 ms`** rebuilding ray-tracing BLASes for 89–436 skinned
   sub-meshes every frame.
4. **Why piece-dropping alone barely moves the needle at `100 far`.** Each
   atelier piece GLB is full-detail geometry (~28k tris coat, ~14.8k head, ~4.1k
   hair, ~7.3k beard, ~3.1k hat on a 125-joint rig — ~50–57k tris/person Near,
   ~44k tris/person Far). Dropping hair and beard at `> 22 m` trims `100 near`
   -> `100 far` from `436 -> 300` parts (-31%) and skinning from `1.865 -> 1.566 ms`
   (-16%), while `ray-blas` stays at `10.310 ms`.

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
    the `~9 ms` `ray-blas` cliff for distant crowds).

## Browser / WASM Loading Budget

The full seven-faction wardrobe library on disk is **~737 MiB** across all cuts,
faces, hairs, beards, hats, and textures. A single town like Winter Porte needs
only **~102 MiB** (`56` meshes, `49` textures) for 20 varied residents, and
Winter Porte plus a large Straits Guard crowd (`100 street`) touches **~188–190 MiB**.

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
   appear smoothly (~0.4–0.5 s to first visible frame cold, ~0.8 s full 20-person
   street).
