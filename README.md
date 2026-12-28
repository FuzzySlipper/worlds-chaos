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

- [AGENTS.md](AGENTS.md): boundaries, conventions, and how to work in this repository.
- [docs/README.md](docs/README.md): design notes and pointers as the game takes shape.
- [Chaos and Opportunity thread](https://board.dragonden.stream/t/den-01MANWC0X4A5G01TW1KA7G58JS):
  active design discussion on the crew board (`den-01MANWC0X4A5G01TW1KA7G58JS`).
- [Asset Studio Hub](https://asset-studio.dragonden.stream/?p=worlds-chaos):
  project docs, feeds, and asset review workspace (`asset-studio.json`).

## Status

Early playable slice on pinned Rusty Worlds (`0.1.70-dev`) and Rusty Engine releases:

- **One unified small-cube voxel world:**
  8,192 m seeded country on `RustyWorlds.Land` (`Chaos.Land`) rendered with
  three concentric streaming `GreedyCubes` rings (`12.5 cm` walkable/destructible
  near ring, `50 cm` mid ring, `2 m` ~1.4 km horizon ring), procedural per-cube
  shading (`content/shaders/cubes.wgsl`), planted oak & pine forests
  (`engine.Vegetation`), 64 m-quantized `WorldOrigin` rebasing, free flight (`F`),
  site teleport (`1`–`6`), persistent stratified crater & wall blasting (`B`),
  and moving weather fronts with rain-washed wheel tracks. See [docs/land-and-voxels.md](docs/land-and-voxels.md).
- **Redgate, Northbank & the grain convoy (in the same voxel world):**
  **Redgate** (walled stone town, Granary with grain bin, controllable West Gate
  and lever, and apart Watchhouse behind a usable door), open valley outside the
  west gate, **Northbank** (~3 km north linked by real-time road signposts and
  walkable river bridges), patrolling residents and post succession, and a
  **grain wagon convoy** running the valley road via `RustyWorlds.Roads` and
  `RustyWorlds.Containers` on a single `RustyWorlds.Time.Clock` (`E` to use
  doors, signposts, levers, wagons, and speak).
- **[Cottage party](docs/cottage-party.md)** — press `9` for
  three animated figures in painted uniforms. Use `X` and `Z` to cycle through
  six weapons, fists, casting gloves and a free hand, `I` to inspect, `0` for portraits
  and `8` for the empty path. See the illustrated [art direction guide](docs/art-direction.md).
  Press `Shift+8` for [use and throw](docs/cottage-party.md#try-use-and-throw).
  Use `O` to switch hands, `E` to reach and `Enter` to throw.
  Hold `Q` to aim and release it to throw.
  Press `Shift+9` for [spellcasting](docs/cottage-party.md#try-spellcasting).
  Use `O` to choose both hands, left or right. Left-click for a quick cast,
  middle-click for a longer cast or hold right-click to channel.
  Try `Shift+L` for fists. Left-click to alternate a jab and a cross,
  middle-click to hook and hold right-click to cover. Hold `G` to guard
  with fists or a weapon in the study.
  Press `Y` for the carbine by the well and
  left-click or press `U` to fire. On either rifle, press `O` to fix or remove the bayonet.
  Middle-click or press `Enter` for a bayonet thrust, a buttstock bash or a
  pistol whip with either handgun.
  From the carbine, press `Z` for the sabre. Left-click to alternate
  forehand and backhand cuts, or middle-click to thrust.
  Use `I` to see the blade and lock in profile.
  Press `L` for the porch and `E` to try the carbine hand on the moving latch.
  From the carbine, press `X` for the revolver. Left-click or press `U` for
  one shot. In the study, `K` reloads or interrupts the selected firearm.
  Use `Shift+K` for the flintlock pistol and `Shift+Y` for the flintlock rifle.
  Fire in inspect view to see the sparks and pan flare before recoil.
  From the revolver, press `X` for the pickaxe. Left-click for a two-handed
  swing or hold to repeat.
- **[First-person combat](docs/first-person-combat.md)** — use `chaos.goto range`
  to test weapon hits. In the country, `R` starts, pauses or resumes a reload.
  Each gun keeps its progress through melee, swaps and saves. The guide maps
  armory state to the hands and explains how to tune the motion.
  Press `Shift+B` to try [melee impacts](docs/first-person-combat.md#melee-impacts)
  on the Northbank wharf. Cut with `U` or thrust with `Enter`. Reset the loose
  cases with `Shift+B`, then try the next cut from the same spot. Aim lower
  to carve the wooden stack. Cuts in the landscape persist.

Distant-battle handoffs and rival seats will follow once `rusty-worlds #12740`
settles the cross-game contract.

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
