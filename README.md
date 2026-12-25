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

Early playable slice on pinned Rusty Worlds (`0.1.25-dev`) and Rusty Engine releases:
**Redgate** (joined town, joined Granary with grain bin, controllable West Gate
and lever, and apart Watchhouse behind a usable door), open valley outside the
west gate, **Northbank** (a second Guild town 1.2 km north linked by road
signposts with origin rebasing), patrolling and interactable residents, a
**grain wagon convoy** running the 1,266.5 m valley road from Northbank to
Redgate Granary via `RustyWorlds.Roads` and `RustyWorlds.Containers` on a single
`RustyWorlds.Time.Clock` (`E` to use doors, signposts, levers, wagons, and
speak), and a standalone Engine-free **`Chaos.Land`** country generator on
`RustyWorlds.Land` producing stratified small-cube-ready terrain columns,
voxel-aligned settlement pads, and road corridors (see [docs/land-and-voxels.md](docs/land-and-voxels.md)).
Small-cube voxel terrain rendering and distant-battle handoffs will follow as
dedicated stages.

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
