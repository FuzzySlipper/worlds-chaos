# Drawing Winter Porte streets

Patch wants to design the places that people recognise. A house, a corner,
a market and the approach to a public building can each be composed by
hand. A seed chooses a connected arrangement of those pieces and fills
the plots from the choices their authors left open.

[Open Buildings → Town blocks](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=blocks).
Start with **Bay window lane**. The two fixed houses set its character.
The other two plots can borrow any of three neighbours. Choose a roof
to see the allowed houses and the full dimensions including the eaves.

[![A plot with three permitted Winter Porte houses](art/town-blocks/pool.webp)](art/town-blocks/pool.webp)

## What to decide by hand

- **Draw block.** Pick a street shape. Edit north, east, south and west
  separately. A street meets its neighbour at the middle of an edge.
  Open ground, closed edges and water normally meet their own kind. Use
  **Boundary pairings** to allow an extra combination across the library.
- **Ground.** Drag a brush to paint one-metre tiles. Auto restores the
  paving and roads implied by the street shape. The other brushes leave
  persistent marks. A block marked as a square takes the traffic around
  an open centre, so a well or market can occupy it.
- **Plot.** Click to add one, drag to move in quarter metres and choose
  a facing. Width runs along the facade. The triangle marks the front.
  A fixed house must fit. A pool can filter by set, kind and a handpicked
  list. Leaving the list clear allows every fitting member of that pool.
  The editor sketches one possible roof. The seeded preview shows the
  actual choice.
- **Prop and Spot.** A stall occupies space. A spot records where the
  seller or customer could stand. Place these separately. The well,
  lamp, cart, crates, bench, tree, stall and fence share their footprints
  with the game preview. Spots have an activity, a user group and a facing.
- **Orientations.** The view menu shows all eight. The checkboxes control
  which the generator may use. Mirroring flips north and south before
  rotation. A house keeps its own handedness, including an off-centre
  door. Inspector numbers stay in the original drawing's coordinates.
- **Occurrences.** Set a minimum and a maximum for a block in one town.
  Both Customs green and Fountain market occur once. The orchard may
  occur once or be absent. Duplicate a block to try a variant, and
  assign it to one or more style sets.
- **Check, Undo, Redo.** One brush stroke or drag is one edit. The town
  shares its draft file with the existing styles and frontages. A save
  checks the whole draft and keeps the existing main-checkout lock and
  stale-tab protection. The map and generator can be tried while locked.

[![An open square with a clear road around the well](art/town-blocks/market.webp)](art/town-blocks/market.webp)

## Compare sizes

Open **Compare sizes** to try any current catalogue member on the same
scale. A 4 m street and 1 m of pavement on each side leave 9 m each way
on a 24 m block, or 11 m on a 28 m block. These counts measure a single
building including its eaves, before leaving extra space for neighbours.

| Side | Fits on either side of a street | Fits in a crossing quadrant | Winter Porte corners |
| --- | ---: | ---: | ---: |
| 24 m | 43 of 48 | 36 of 48 | 3 of 4 |
| 28 m | 48 of 48 | 45 of 48 | 4 of 4 |

[![The 9.0625 m packet station at both block sizes](art/town-blocks/sizes.webp)](art/town-blocks/sizes.webp)

The packet station misses a 9 m corner by a single architectural cube.
The new drawings use **28 m**. The bungalow, double gallery and customs
residence need a wider plot along a street. Existing 36 m frontage
comparisons and the Painted Heights' specialised 12 m terraces keep
their own dimensions.

## Three walks from the same ten drawings

Select **Seeded town**, pick **The Winter Porte** and click **Lay out town**.
Try **Next seed**. Pin a drawing at cell 5 when comparing its surroundings.
Numbers on the map lead back to the drawing and its placed orientation.
A raised row is 1.5 m higher than the preceding one. The darker line marks
the retaining wall and the yellow treads mark a connection.

Save before using the command under the preview. In game, open
**~ → Studies → Town blocks**. The three entries below start at a
north entrance. **W** walks into the street. Use **World → Free flight**
to look down. Return to the path with **Studies → Return to the path**.

| Layout | Studio | From above | On foot |
| --- | --- | --- | --- |
| `chaos.town 7` · 20 houses | [![Seed 7 plan](art/town-blocks/plan-7.webp)](art/town-blocks/plan-7.webp) | [![Seed 7 roofs](art/town-blocks/over-7.webp)](art/town-blocks/over-7.webp) | [![Seed 7 lane](art/town-blocks/street-7.webp)](art/town-blocks/street-7.webp) |
| `chaos.town 19` · 19 houses | [![Seed 19 plan](art/town-blocks/plan-19.webp)](art/town-blocks/plan-19.webp) | [![Seed 19 roofs](art/town-blocks/over-19.webp)](art/town-blocks/over-19.webp) | [![Seed 19 offices](art/town-blocks/street-19.webp)](art/town-blocks/street-19.webp) |
| `chaos.town.plan 30 winter_porte 3 true auto 0` · 23 houses | [![Seed 30 plan](art/town-blocks/plan-30.webp)](art/town-blocks/plan-30.webp) | [![Seed 30 roofs](art/town-blocks/over-30.webp)](art/town-blocks/over-30.webp) | [![Seed 30 steps](art/town-blocks/street-30.webp)](art/town-blocks/street-30.webp) |

The [model town](art/town-blocks/overview.webp) is a walkable layout
study on a temporary platform in the seed 7 valley. Find the
[well](art/town-blocks/well.webp), compare [the terraces](art/town-blocks/lanes.webp)
and climb [the first flight](art/town-blocks/steps.webp). The houses use
their actual voxel designs, with shared meshes for repeated models.
The preview uses simple solid bounds and closed doors. The square,
stair flights and props are inspectable scenery. Ordinary play resumes
when you leave. Live site ownership, residents, saved town state, town
walls and multiple open interiors belong to the later settlement work.

These scenes do not measure the cost of a destructible, populated town.
The separate six- and twenty-house terrain benchmark uses a different
representation. Keep its frame times separate from these block walks.

## File and checks

The `town` member in [style-sets.json](../content/buildings/rules/style-sets.json)
holds the square drawings. The older `blocks` member holds the
[frontages](building-editor.md#keep-a-frontage-study).
Coordinates are east and south from the north-west corner in metres.
Facings 0–3 point north, east, south and west. Turns 4–7 add the mirror
before rotation. In ground rows, `.` means automatic, `r` street, `p`
paving, `e` earth, `g` grass, `f` garden and `w` water.

```sh
dotnet build -c Release authoring/tools/buildings/BuildingCheck
check=authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll
dotnet "$check" styles content/buildings --strict
dotnet "$check" town content/buildings --set winter_porte --seed 19 --rows 3 --strict
dotnet "$check" town content/buildings --rules /tmp/my-style-sets.json --set winter_porte --seed 7 --rows 2 --tiers --pin market_square --turn 5 --strict
```

The last case corresponds to `chaos.town.plan 7 winter_porte 2 true market_square 5`
once the draft is saved. An impossible combination returns the planner's
reason. In the game use `auto 0` for an unpinned preview.

[The catalogue](../src/Chaos/Buildings/TownCatalogue.cs) builds a Worlds
`BlockSet`. [The access check](../src/Chaos/Buildings/BlockAccess.cs)
tests the 1.25 m wagon line at every street mouth and bend, and a 0.75 m
walk from plot fronts and public spots. In a streetless yard that walk
must reach an open edge. [The sketch](../src/Chaos/Buildings/TownSketch.cs)
asks Worlds' `TownMaker` for cell choices and house assignments.
[The walk](../src/Chaos/Voxels/TownWalk.cs) draws the same choices and
uses Worlds' turned positions, stair runs and ledges.

Two useful comparisons when extending the tools are Wandering's
`authoring/tools/cms/web/src/pages/TownBlockEdit.tsx` (`BlockEditPanel`)
and `src/CraftSurvive.Game/Modules/Towns/TownBlocks.cs` at dc0c8070,
and Dagger's `src/WorldRpg.Rulesets.Daggerfall/Content/DaggerfallLocationAssembly.cs`
at 1b4bd78f5. Wandering separates ground, places for buildings, pieces
and markers. Dagger places a whole authored block at a grid position.
Chaos keeps these layers and leaves rotations, neighbours and seed
selection to Worlds. All ten layouts here were drawn for Chaos.
