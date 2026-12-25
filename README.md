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

Early design and bootstrap. The core simulation mechanisms (coarse world
simulation, simulation level-of-detail handoffs, and strategic board primitives)
are being designed alongside [Rusty Worlds](https://github.com/FuzzySlipper/rusty-worlds)
and proven first in Crossroads before scaling out here.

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

## Building with Rusty Worlds (once scaffolded)

Like Crossroads and the other Rusty Worlds games, this project will pin its
matching Engine and Worlds releases in `Directory.Build.props` using
`RustyWorlds.props`:

1. Copy `RustyWorlds.props` from
   [rusty-worlds](https://github.com/FuzzySlipper/rusty-worlds/blob/main/crossroads/RustyWorlds.props)
   and pin `RustyEnginePackageVersion`, `WorldsVersion`, and `WorldsSha256`.
2. Run `rusty install` to fetch the pinned Engine pair, then `rusty dev --live-debug`.
3. For local co-development against a `rusty-worlds` checkout, pass
   `WorldsSource` for that command only (never commit local paths):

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
