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
- **`household`** — tentative wild-faction parameters (`tentative: true`) split
  into `territory` (pass radius, approach strip, retreat radius, warning dwell,
  repeat-threat dwell scale, stand-down & threat-memory durations), `signals`
  (amber-lining fan open/hold/close timings, post relay delay, warning escalation,
  messenger speeds, max sight range), and `ventilation` (draught flip hours, smoke
  sensing radius/threshold/clear time, cistern drain/rain/tending rates, vent
  clearing duration, and relocation grace when all openings are lost).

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

## Household, signals & ventilation (Milestone 2)

`DenSimulation` (owned by `ChaosWorld` and ticked on Chaos's single `Clock.Now`)
gives every placed den a **finite household** shared across ridge watchers and
lower-mouth defenders, and `LivingDenRenderer` draws every occupied figure in
live play with its approved amber-lining handoff, independent crown gaze,
weighted hem sway, and rolling 7-lid blink:

- **Safe passage & heedable warning:** Ordinary travellers passing inside
  `passRadius` outside the approach strip are tracked by the rotating crowns and
  allowed through (`PassagesAllowed++`) with no alarm. Lingering inside the
  approach strip past `warningDwellSeconds` opens the spotting post's amber lining;
  backing clear before escalation stands the den down (`WarningsHeeded++`) with
  zero violence.
- **No omniscient updates:** The amber warning propagates strictly from occupied
  post to occupied post along unobstructed sightlines (checked against real Engine
  voxel collision via `Walk.Barriers.Stops(Reaching.Look, ...)` when loaded). If
  an answering post is missing (diverted to tend the cistern, clear a vent, or
  lost) or obstructed, the visual relay breaks (`RelayBrokenCount++`) and an
  actual household member leaves its perch to carry the message physically down
  `ReturnPath` (`CarryingMessage`) — the lower party stays uninformed until the
  runner arrives.
- **Paired air mouths, smoke, cistern & relocation:** Draught alternates between
  `Outward` and `Inward` on the world clock; inward draught pulls nearby fire or
  smoke (`ChaosFire.Burning` or debug smoke) into the nursery (`SmokeHazard`) and
  stands down once the air clears. Low cistern water or a partially blocked air
  vent diverts outer ridge watchers off their perches; losing all upper vents or
  the lower mouth past `relocationGraceSeconds` relocates surviving household
  members into another open den (`Abandoned` → `RelocatedToDenId`).
- **Save/load:** Full household rosters, threat memory, cistern/smoke state,
  active messengers, defender combat state, and counters persist in `ChaosSave.Dens`.

## Lower-party AI & combat (Milestone 3)

`DenLowerParty` ([DenLowerPartyCombat.cs](../src/Chaos/Dens/DenLowerPartyCombat.cs))
drives **Tongs**, **Crook**, and **Smother** from `household.combat` in
[`content/dens/high-mantles.json`](../content/dens/high-mantles.json):

- **Distinct role actions & target priorities:**
  - **Tongs** (`Intruder → FactionActor → Fire → Convoy → Smoke`): closes in,
    clamps with a brief interruptible **seize** (`Holding` + `SeizeActor`), or
    lifts embers clear.
  - **Crook** (`Fire → Convoy → Intruder → FactionActor → Smoke`): long-reach
    hook (`2.85 m`) that **draws targets back** (`pullMetres: 2.4 m`) toward the
    den or off a fire/wagon.
  - **Smother** (`Fire → Smoke → Intruder → FactionActor → Convoy`): spreads a
    heavy soaked-felt screen that **shoves** targets outward (`pushMetres: 1.8 m`),
    drains breath, and **physically douses** real Engine voxel fires via
    `ChaosFire.SplashWater`.
- **Clear-air convoy rule:** Passing convoys in clear air are left untouched
  unless smoky, during a `SmokeHazard`, or remembered as a repeat threat.
- **Live slope pathing, readable tells, dodging, interruption & retreat:**
  Defenders track moving targets on real 12.5 cm slopes (`NearRing.RoomFrom` with
  `maxSlopeGrade` cap), lock strike aim 70% through `Tell` so players can dodge
  out of contact radius, stagger/interrupt on hits above `staggerThreshold`
  (releasing Tongs's seize), and retreat back to the chamber when badly wounded,
  beyond leash, or after the fire/threat clears.
- **No double-applied clip displacement:** `DenDefenderMotion.BakedForwardOffset`
  analytically matches `scripts/atelier/mantles/stride.mjs` (`pulse(1.3, 2.8, 4.0, 5.8)`)
  and subtracts the baked forward travel from `LivingDenRenderer`'s transform so
  live AI drives 100% of world translation.

## Offscreen/live single-clock equivalence & layer boundaries (Milestone 4)

- **One simulation owner on the common clock:** `ChaosWorld.Dens` (`DenSimulation`)
  is the sole owner of every living den's state whether the player is standing in
  the cave mouth, walking across the valley, inside an `Apart` interior, resting
  (`Rest`), or travelling (`RoadTravel`). It registers directly on
  `ChaosWorld.Clock` via `new Due("dens", () => Dens.NextDueAt, at => Dens.Step(at))`.
- **Step-size & save/reload invariance:** `DenHouseholdState.AdvanceTo` splits
  any long jump cleanly at internal due timestamps (cistern tending thresholds,
  draught flips, post relays, messenger arrivals, relocation grace, and threat
  expiry) so **one long jump**, **many short steps**, and **save/reload midway**
  reach identical outcomes without double-applying any event or simulating past
  `Clock.Now`.
- **Layer boundary review:**
  - **Rusty Engine:** All required capabilities already live in Engine (`VoxelStreamer`
    + persistent `VoxelEdit`, multi-layer `WalkGrid` via `SupportsPerColumn = 6`,
    voxel line-of-sight via `Walk.Barriers.Stops(Reaching.Look, ...)`, `IFireService`
    + `SplashWater`, and `IAnimationService` clip layers + `JointOverride`). No
    Engine changes were needed.
  - **Rusty Worlds:** Consumes `Clock`/`Due`, `WalkGrid`/`Wayfinder`, `WalkedGround`,
    `Harm`/`Blow`/`Fate`, and `RoadTravel` directly. The High Mantles cave
    carving, paired air mouths, amber handoff, and Tongs/Crook/Smother combat are
    Chaos-specific game rules; no premature Worlds extraction was added before a
    second game needs wild-faction dens.
  - **Future studio tooling:** `content/dens/*.json` + `chaos.dens json`
    (`{ Den, Household }[]`) provide the stable data contract for a future Asset
    Studio den/creature inspector without scraping console text.

## Observability & debug commands

The opt-in art studies (`chaos.mantles ...`) remain intact as reference views
(and temporarily yield live den rendering while active). For inspecting live
placed dens (and wiring future Asset Studio tooling):

| Command | Purpose |
| --- | --- |
| `chaos.dens` | Lists every placed den on the current seed with tier, mouth coords, road distance, live opening/vent passability, edit count, and household state. |
| `chaos.dens json` | Emits `{ Den, Household }[]` (`DenInspectionSnapshot` + `DenHouseholdSnapshot`) as JSON for external tools and scripts. |
| `chaos.den.state 1` | Prints full household, occupied/obstructed posts, amber fan openings, draught, smoke, cistern, active messengers, threats, and counters. |
| `chaos.den.smoke 1 0.8\|off` | Injects or clears smoke at Den 1 (forcing inward draught when set) to observe `SmokeHazard` and stand-down live. |
| `chaos.den.draught 1 inward\|outward\|auto` | Overrides or resets paired air-mouth draught direction. |
| `chaos.den.obstruct 1 1 on\|off` | Toggles sight obstruction on a watch post to observe broken visual relays and physical messenger fallback. |
| `chaos.den.divert 1 1 cistern\|clear\|watch\|lost` | Reassigns a watch post member to inspect missing-post consequences. |
| `chaos.den 1 mouth\|chamber\|ridge\|vent` | Jumps to Den 1's approach apron, interior nursery chamber floor, primary ridge perch, or upper air crevice mouth. |
