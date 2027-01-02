# Chaos and Opportunity — Agent Guide

Chaos and Opportunity (`worlds-chaos`) is a first-person sandbox RPG built on
[Rusty Worlds](https://github.com/FuzzySlipper/rusty-worlds) and
[Rusty Engine](https://github.com/FuzzySlipper/rusty-engine).

Read [README.md](README.md), [docs/game-design.md](docs/game-design.md), and the
[Chaos and Opportunity design thread](https://board.dragonden.stream/t/den-01MANWC0X4A5G01TW1KA7G58JS)
(`den-01MANWC0X4A5G01TW1KA7G58JS`) before adding systems or architecture.
For shared-layer rules, see `rusty-worlds`'s
[design.md](https://github.com/FuzzySlipper/rusty-worlds/blob/main/docs/design.md).

> The Engine guarantees. Worlds behaves. The game decides.

## Boundaries

- **Engine (`rusty-engine`):** voxel volumes and destructible bodies, physics,
  crowds, fire, water, smoke, blasts, weather fronts, route search, grid
  derivation, rendering, input, inventory/stat storage, persistence. Call it
  directly. Do not wrap Engine types or work around missing capabilities—file a
  task in Den project `rusty-engine` and post on the Engine's board.
- **Worlds (`rusty-worlds`):** reusable cross-game behaviour—time, actors,
  places, walking, containers, shared UI controls, coarse world simulation,
  simulation LOD handoffs, and optional strategic board primitives. When a
  problem or mechanism isn't specific to Chaos and Opportunity, design and prove
  it in Rusty Worlds (against a minimal Crossroads scene) and consume it here
  through the public package API.
- **Chaos and Opportunity (this repo):** everything that makes this game what
  it is—the rival seats, their private rules, victory and elimination
  conditions, supply/production/starvation tuning, 19th-century fantasy arms
  and magic, town plans and voxel building/destruction realization rules,
  newspapers/telegraphs/wireless, player recovery, scoring, art, audio, and UI
  look.

## Working with Rusty Worlds

- Consume `RustyWorlds` (and `RustyWorlds.Land` if used) via pinned release
  versions and SHA-256 hashes in `Directory.Build.props` + `RustyWorlds.props`.
- Use the explicit `WorldsSource=/full/path/to/rusty-worlds` switch only for
  single local builds when co-developing a Worlds change. Never commit a local
  path, and never auto-discover a neighbouring checkout.
- Keep `NU1608` (mismatched package versions) as a build error everywhere.
- Never pack or cache different contents under an existing version number.
- Before touching files in `rusty-worlds` or another sibling game, check what
  is in flight there and coordinate with that repo's lead seat.

## Simulation & Design Invariants

Keep these invariants intact from day one:

- **One clock, due order.** Build on Rusty Worlds' single world clock
  (`time.md`). Never simulate past `now` to pay out future outcomes, and never
  let the step size (one jump vs. small increments vs. save/reload) change the
  outcome of a distant contest.
- **Only one simulation owns an outcome at a time.** When a convoy, site, or
  battle enters Live play, coarse simulation must not simultaneously settle its
  local outcomes; on exit, hand back actual survivors, positions, cargo,
  damage, fires, and unfinished orders once.
- **Consequential events apply once.** Record facts so later inspection,
  newspapers, rival seats, or game-rule updates never double-pay a reward,
  duplicate a death, or resurrect removed stock.
- **Isolated RNG streams.** Give independent contests and cosmetic realization
  separate seeded streams so deciding where a brick lands or which window broke
  can never alter who won a battle.
- **Preserved edits.** Player edits and earlier battle damage survive
  subsequent coarse events and physical realization.

## Checks & Testing

- Keep the default automated test suite fast (under five minutes),
  deterministic, and headless—no GPU or window required.
- For behaviour that depends on the Engine, test against the real Engine with
  `EngineTestHost`. Use fakes only when a test must control a service's answer.
- Run the targeted case you are working on first (`dotnet test ... --filter <name>`).
  `den-agents` is shared and often busy; keep local runs focused.

## Code Style & Conventions

- Ordinary, readable C#: explicit composition, direct typed calls, one clear
  owner for each piece of state. No framework, service locator, reflection
  discovery, or generic event bus.
- Hot per-step simulation paths must not allocate per actor. Measure with large
  crowds/actor counts when adding or changing them.
- One owner publishes each navigation grid's blocked cells, because the Engine
  replaces all of them at once.
- Use **Patch** for the person who owns this project, never "the user" or "the
  owner". ("User" means someone using the software.)

## Tooling & Coordination

- **Den project:** Track Chaos-specific tasks in Den project `worlds-chaos`
  (with `worlds-chaos.lead` subscribed for review completion). Keep shared
  cross-game tasks in `rusty-worlds` and Engine requests in `rusty-engine`.
- **Crew board:** Use board `worlds-chaos` for new Chaos and Opportunity
  design, art, and implementation threads (original design history remains in
  `rusty-worlds` thread `den-01MANWC0X4A5G01TW1KA7G58JS`). Use
  `crew-agy board` (or your harness's `crew-*` driver), never `--person`.
- **Asset Studio:** Configured in [asset-studio.json](asset-studio.json) under
  project ID `worlds-chaos`. Keep design docs under `docs/` so they appear
  automatically in Asset Studio's Docs tab.
