# Chaos and Opportunity — Docs

Design documents, technical notes, and playtest records for **Chaos and
Opportunity** live here and are surfaced in
[Asset Studio Hub](https://asset-studio.dragonden.stream/?p=worlds-chaos).

Start with [the setting wiki](../wiki/overview.md) or go straight to
[Factions of the valley](../wiki/factions/overview.md). Each entry links
the people, uniforms and buildings to the power that might claim them.
For the places you can visit now, see [Nine districts](valley-districts.md).

## Documents

- [High Mantles](mantle-study.md) — three ridge watchers and the silent signal between them.
- [Living Dens & Wild Factions](living-dens.md) — data-driven `content/dens/*.json` recipes, hillside placement & fallback, carved cave geometry, multi-layer navigation, and `chaos.dens` / `chaos.den` inspection commands.

- [Traces of a working](court-traces.md) — the Court of Hours, seen in a mirror polisher’s hand and an astronomer’s two small moons.

- [The Two-Sighted on Wind Road](two-sighted.md) — horns, travelling caps and the listening gesture.

- [Railway Cut population recipes](porcelain.md#population-recipes) and
  [three tides at Survey Strand](river-folk.md) — ancestry, glazes and the river fittings.

- [game-design.md](game-design.md) — gameplay feel, player loop, two-tier magic
  and neutrality cost, soft-X4 stakes, run endings, and explicit non-goals.
- [South Gate watch and fire brigades](watch-and-brigades.md) — the enlisted
  uniform, port trades and nine local issues of the pump coat.

- [art-direction.md](art-direction.md) — illustrated field guide to colour, pixel
  scale, materials, figures, first-person animation and effects.
- [environment-art.md](environment-art.md) — the broken-sun study, painted
  turf, oak and pine silhouettes, cottage materials, flowers, climbing ivy,
  the mapmaker’s room and views to check in motion.
- [building-editor.md](building-editor.md) — compare style sets and block
  skylines, build at 6.25 cm, vary the cottage and check the walk inside.
- [town-blocks.md](town-blocks.md) — draw a neighbourhood, compare the
  seeded markets and walk down to the Winter Porte ferry in the valley.
- [cottage-party.md](cottage-party.md) — playable visual study, costume and carbine
  sources, Studio Brushwork recipe, shaders and instructions for rebuilding the art.
- [range-mage.md](range-mage.md) — cast from the first person, fight the mage,
  and tune the four spells shared by players and NPCs.
- [living.md](living.md) — player and NPC health, conditions, focus, breath,
  fire exposure, save state and the handoff to spell actions.
- [first-person-combat.md](first-person-combat.md) — integration guide for procedural
  arms, attack timing, guards, reloads and effects in country combat.
- [first-person-clips.md](first-person-clips.md) — the same arms as clips, edited key by key
  in Asset Studio's FPS Studio tab.
- [land-and-voxels.md](land-and-voxels.md) — `RustyWorlds.Land` country recipe,
  stratified terrain columns, and how they feed the upcoming small-cube voxel
  terrain stage.
- [people-rendering.md](people-rendering.md) — shared piece-based person
  renderer (`PieceAssemblyPlanner` + `ChaosPersonRenderer`), desktop Vulkan
  measurements at 20 / 50 / 100 wearers, far-form recommendation, and
  browser/WASM loading budget.

## Current References

- [Chaos and Opportunity design thread](https://board.dragonden.stream/t/den-01MANWC0X4A5G01TW1KA7G58JS)
  (`den-01MANWC0X4A5G01TW1KA7G58JS` on board `rusty-worlds`) — active evolving
  design covering the premise, asymmetric seats, physical logistics, news &
  wireless, and simulation LOD.
- [Rusty Worlds design](https://github.com/FuzzySlipper/rusty-worlds/blob/main/docs/design.md) —
  shared layer architecture (`time.md`, `actors.md`, `places.md`).
- [Rusty Engine changes](https://wiki.dragonden.stream/wiki/rusty-engine/changes) —
  voxel volumes, destruction, crowds, fire, water, smoke, blasts, and weather
  fronts.
