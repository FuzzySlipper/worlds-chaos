---
id: living-dens
title: Living Dens & Wild Factions
type: reference
topic: world
status: draft
tags: [working, data-driven, dens]
summary: Data-driven wild den definitions (`content/dens/*.json`), hillside placement and fallback rules, real-voxel cave geometry, multi-layer navigation, and observability hooks for future studio tooling.
related: [high-mantles, mantle-study, land-and-voxels, game-design]
---

# Living Dens & Wild Factions

Living dens are real, destructible, multi-level voxel caves carved directly into
the valley's hillside terrain from data-driven archetypes in `content/dens/*.json`.
The [High Mantles](../wiki/factions/high-mantles.md) are the first wild faction
built on this pipeline.

## Data-driven layout (`content/dens/*.json`)

Each den archetype lives in its own JSON file under `content/dens/` (starting
with [`content/dens/high-mantles.json`](../content/dens/high-mantles.json)).
`DenCatalog` loads live files from disk when present (so tuning edits and future
Asset Studio tooling do not require recompiling C#) and falls back to build-embedded
resources in headless tests.

Key sections in every archetype:

- **`placement`** — `minCount`/`maxCount`, elevation above sea level, hillside
  slope band, rockiness, town/road/water/edge clearances, den spacing, and
  Tier-2 fallback bounds (`allowFallbackSlope`, `fallbackMinSlope`,
  `fallbackMinElevationAboveSea`).
- **`geometry`** — voxel pitch (`0.125` m), minimum solid roof cover, rocky brow
  height/overhang, approach ramp dimensions, lower traffic mouth (`width`,
  `height`, `jambFlare`), curved leaning throat (`length`, `bend`, `minWidth`,
  `minHeight`), vaulted nursery chamber (`length`, `width`, `height`, cistern
  radius/depth), paired upper air crevices (`count`, `width`, `depth`, rim), and
  exterior watcher perches (`role`, `across`, `depth`, `yawOffset`).
- **`clearance`** — explicit body envelopes validated on load:
  - `playerStanding` (`r=0.35 m`, `h=1.80 m`)
  - `defenderWorking` (`r=0.55 m`, `h=2.50 m` — Tongs, Crook, Smother)
  - `watcherFolded` (`r=0.45 m`, `h=2.65 m` — folded ridge watchers getting home)
  - `watcherUnfolded` (`r=0.55 m`, `h=4.15 m` — standing inside the nursery chamber)
  - `airCreviceMaxHumanWidth` (`0.65 m` — keeps upper vents passable to air/smoke
    while narrower than a standing human)
- **`materials`** — named palette keys (`sandstone`, `shale`, `granite`,
  `dark_sandstone`, `dark_shale`, `water`, etc.) resolved to Chaos's standard
  voxel palette so dens blend into valley geology and participate in normal
  blasts, pickaxe cuts, and rock overhang collapses.
- **`household`** — tentative wild-faction parameters (`tentative: true`) kept
  beside the geometry so Milestones 2–4 (household motives, warning relay,
  ventilation/smoke rules, relocation) stay data-driven from day one.

## Placement & seed fallback

`DenPlacer.PlaceAll` runs during `ChaosLand.BuildSeedData` on an isolated RNG
stream (never perturbing town, road, or weather generation):

1. **Tier 1 (`Preferred`)** — dry inland hillsides overlooking valley roads,
   oriented with local `+Forward` pointing uphill into the ridge and `-Forward`
   facing downhill toward the approach road.
2. **Tier 2 (`Fallback`)** — if a gentler seed yields fewer than `minCount`
   preferred sites and `allowFallbackSlope` is enabled, relaxes rockiness, road
   distance, and minimum slope while reinforcing the sculpted rock brow and roof
   shell so the cave remains solid and navigable.
3. **No fitting ground (`NoFittingGround`)** — on seeds where no dry valid
   ground matches (or fallback is disabled), places zero dens cleanly and records
   a structured `DenKindPlacementReport` without throwing or placing underwater.

## Voxel carving, navigation & preserved edits

- **All three voxel rings (`near` 12.5 cm, `mid` 50 cm, `far` 2 m)** stamp dens
  after natural terrain/rock and structures, and **before** `ChaosLand`'s
  persistent player voxel edits. Columns overlapping a den expand `floorVoxel`
  below the chamber/cistern floor so blasts never punch into the void.
- **Preserved edits & destruction:** Pickaxes, sledgehammers, bombs, and cannons
  fracture den rock lips, walls, and vents via normal `ChaosVoxelCountry` tools;
  every edit persists across chunk eviction, travel, and save/reload.
- **Multi-layer navigation:** `ChaosGround`'s valley `WalkGrid` uses
  `SupportsPerColumn = 6` so a single column tracks both the carved interior
  cave floor and the exterior ridge roof above it simultaneously.

## Observability & debug commands

The opt-in art studies (`chaos.mantles ...`) remain intact as reference views.
For inspecting live placed dens (and wiring future Asset Studio tooling):

| Command | Purpose |
| --- | --- |
| `chaos.dens` | Lists every placed den on the current seed with tier, mouth coords, road distance, live opening/vent passability, and edit count. |
| `chaos.dens json` | Emits the full `DenInspectionSnapshot[]` array as JSON for external tools and scripts. |
| `chaos.den 1 mouth` | Jumps to Den 1's exterior approach apron looking into the lower mouth. |
| `chaos.den 1 chamber` | Places feet directly on the cave floor inside Den 1's nursery chamber. |
| `chaos.den 1 ridge` | Jumps to Den 1's primary watcher perch on the rocky brow. |
| `chaos.den 1 vent` | Jumps to Den 1's upper air crevice mouth on the hillside above the chamber. |
