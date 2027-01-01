# Chaos and Opportunity

Chaos and Opportunity is a first-person sandbox RPG built on
[Rusty Worlds](https://github.com/FuzzySlipper/rusty-worlds) and
[Rusty Engine](https://github.com/FuzzySlipper/rusty-engine), alongside
[Rusty Dagger](https://github.com/FuzzySlipper/rusty-dagger) and
[Rusty Wandering](https://github.com/FuzzySlipper/rusty-wandering).

You play one person in a sprawling, unruly world. Everyone else has their own
business, enemies, and reasons to act. Behind the open world runs an asymmetric
strategic contest of rival seats—powers with different rules, economies,
victory conditions, and ways to be eliminated—whose moves collide in the same
physical, destructible landscape.

- [docs/game-design.md](docs/game-design.md): gameplay feel, player loop, combat/magic rules, soft-X4 stakes, run endings, and explicit non-goals.
- [The valley](wiki/overview.md) and [its factions](wiki/factions/overview.md) — the setting wiki, with town and wardrobe studies alongside draft political ideas.
- [AGENTS.md](AGENTS.md): boundaries, conventions, and how to work in this repository.
- [docs/README.md](docs/README.md): design notes and pointers as the game takes shape.
- [Chaos and Opportunity thread](https://board.dragonden.stream/t/den-01MANWC0X4A5G01TW1KA7G58JS):
  active design discussion on the crew board (`den-01MANWC0X4A5G01TW1KA7G58JS`).
- [Asset Studio Hub](https://asset-studio.dragonden.stream/?p=worlds-chaos):
  project docs, feeds, and asset review workspace (`asset-studio.json`).

## Status

Early playable slice on pinned Rusty Worlds (`0.1.88-dev`) and Rusty Engine releases:

- **One unified small-cube voxel world:**
  8,192 m seeded country on `RustyWorlds.Land` (`Chaos.Land`) rendered with
  three concentric streaming `GreedyCubes` rings (`12.5 cm` walkable/destructible
  near ring, `50 cm` mid ring, `2 m` ~1.4 km horizon ring), procedural per-cube
  shading (`content/shaders/cubes.wgsl`), planted oak & pine forests
  (`engine.Vegetation`), 64 m-quantized `WorldOrigin` rebasing, free flight,
  site teleport, persistent stratified crater and wall blasting,
  and moving weather fronts with rain-washed wheel tracks. See [docs/land-and-voxels.md](docs/land-and-voxels.md).
- **Redgate, Northbank & the grain convoy (in the same voxel world):**
  **Redgate** (walled stone town, Granary with grain bin, controllable West Gate
  and lever, and apart Watchhouse behind a usable door), open valley outside the
  west gate, **Northbank** (~3 km north linked by real-time road signposts and
  walkable river bridges), patrolling residents and post succession, and a
  **grain wagon convoy** running the valley road via `RustyWorlds.Roads` and
  `RustyWorlds.Containers` on a single `RustyWorlds.Time.Clock` (`E` to use
  doors, signposts, levers, wagons, and speak).
- **Developer menu** — run `rusty dev --live-debug` and press **~** (the
  backquote key). **World** contains travel, flight, graphics, weather and
  vegetation comparisons. **[Living](docs/living.md)** shows your health,
  breath, focus and conditions alongside a nearby NPC. Townspeople can die
  permanently, including from the trial circles. **Studies** opens the [cottage party](docs/cottage-party.md),
  portraits, the [Orchard Cross](docs/orchard-wardrobe.md),
  [Railway Cut](docs/railway-wardrobe.md), [Winter Porte](docs/porte-wardrobe.md),
  [Court of Hours](docs/hours-wardrobe.md), [Painted Heights](docs/heights-wardrobe.md),
  [Still Current](docs/current-wardrobe.md), [the Long Caravan](docs/caravan-wardrobe.md),
  [Survey Strand](docs/strand-wardrobe.md)
  and [Green Register](docs/register-wardrobe.md)
  wardrobes, [the second shift](docs/second-shift.md), [the Sixth Regiment](docs/sixth-regiment.md),
  door latch, free hands, spellcasting and weapon previews.
  Choose **Return to the path** to leave a handling study. The
  [temporary buildings](docs/building-studies.md) start off. **Studies →
  Clear test buildings** removes the active preview and returns to Redgate.
- **[Spellbook and quick wheel](docs/spellbook.md)** — press **B** to arrange
  spells and pick a hand. Hold **F**, point and release to change spells
  while keeping your weapon equipped. **G** casts, **T** readies or cancels.
  Try [firing a revolver while holding a ward](docs/spellbook.md#cast-alongside-a-weapon).
- **[Player casting](docs/range-mage.md#cast-from-the-first-person)** — **V**
  draws or stows spell hands. Choose **1–4** or **Z/X**. Left click casts
  a projectile, or hold for beam and shield. Right click readies a projectile
  or cancels it. **O** changes hands.
- **[Range mage](docs/range-mage.md)** — **~ → Range → Start mage duel**
  pits your current weapon against a bolt, fireball, beam and shield.
  **Reset range** repairs the mage's craters.
- **[First-person combat](docs/first-person-combat.md)** — in country play,
  left-click or press **U** to attack. Middle-click or **Enter** uses the
  second blow. **Z/X** cycles weapons. **R** starts, pauses or resumes a
  reload. Each gun keeps its progress through melee, swaps and saves.
  Rifles reach 76 m and pistols 72 m inside the 80 m detailed terrain ring.
  Under **~ → Range**, try **Shoot through oak** at the Northbank loading
  door, **Shoot loose cases** or **Melee at the wharf**. Choose **Restock
  ammo** between trials. The two shooting stations equip a carbine.
  Terrain damage persists. **Repair loading door** restores just that leaf.
  **Face customs door** takes you to a [live Winter Porte house](docs/valley-districts.md#shooting-through-buildings).
  Holes in the walls and moving door persist in your save.
  The [art guide](docs/art-direction.md) covers the look of the hands,
  equipment and characters.

Distant-battle handoffs and rival seats will follow once `rusty-worlds #12740`
settles the cross-game contract.

See [Nine districts in the valley](docs/valley-districts.md) for travel,
playable buildings, terrain selection and the roads connecting them.

## Relationship to Rusty Worlds and Rusty Engine

> The Engine guarantees. Worlds behaves. The game decides.

- **Rusty Engine** supplies the physical systems: small cube voxels and voxel
  volumes, destruction, physics, crowds, fire, water, smoke, blasts, weather
  fronts, navigation, rendering, input, and storage.
- **Rusty Worlds** supplies reusable cross-game systems: time, actors, places,
  walking, containers, shared UI controls, and the coarse-simulation / LOD
  handoff machinery.
- **Chaos and Opportunity** owns the specific game: rival seats, asymmetric
  goals and victory/elimination rules, physical supply and starvation, armies,
  19th-century fantasy technology and magic, towns and building realization
  rules, news and wireless broadcasts, player recovery, scoring, and look.

## Run and Test

Pin updates move `RustyEnginePackageVersion`, `WorldsVersion`, and `WorldsSha256`
together in [Directory.Build.props](Directory.Build.props) (never run `rusty update`
on its own, since a Worlds release matches one Engine version).

```bash
rusty install
rusty dev --live-debug
```

To run the headless tests or the full local check (matching GitHub Actions):

```bash
dotnet test tests/Chaos.Tests
scripts/check.sh
```

For local co-development against a `rusty-worlds` checkout, pass `WorldsSource`
for that command only (never commit local paths):

```bash
WorldsSource="/path/to/rusty-worlds" rusty dev --live-debug
```

## Prerequisites (Linux x64)

Same baseline as Rusty Worlds / Crossroads:

- glibc 2.43 or later (e.g. Ubuntu 26.04)
- Git, `curl`, and `tar`
- .NET 10 SDK
- Node.js 22+ with npm
- A Vulkan driver and ALSA (`libasound2t64` on Ubuntu)
