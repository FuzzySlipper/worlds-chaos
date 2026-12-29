# Drawing Winter Porte streets

See [Nine districts in the valley](valley-districts.md) for the other style sets, playable plot controls and the land rules.

Patch wants to design the places that people recognise. A house, a corner,
a market and the approach to a public building can each be composed by
hand. A seed chooses a connected arrangement of those pieces and fills
the plots from the choices their authors left open.

[Open Buildings → Town blocks](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=blocks).
Start with **Lantern Row** for adjoining shops or **Bay window lane**
for detached houses. In the latter the two fixed houses set its character.
The other two plots can borrow any of three neighbours. Choose a roof
to see the allowed houses and the full dimensions including the eaves.

[![A plot with three permitted Winter Porte houses](art/town-blocks/pool.webp)](art/town-blocks/pool.webp)

## High Steps to the ferry

[![The valley harbour from the water](art/ferry-steps/skyline.webp)](art/ferry-steps/skyline.webp)

On world seed 7 the road from Northbank reaches Winter Porte on the
south side. In **~ → World → Travel** choose **Winter Porte** to arrive at
the arch. Use **Winter Porte road** to join the approach about 240 m
out, or **Winter Porte quay** to look back up the steps. The console
commands are `chaos.goto porte`, `chaos.goto porte-road` and
`chaos.goto porte-quay`. To check the state of the scenery after a
long jump use `chaos.porte.status`.

| From the valley | From the sea |
| --- | --- |
| [![Road into the south arch](art/ferry-steps/gatefront.webp)](art/ferry-steps/gatefront.webp) | [![Ferry at the packet shed](art/ferry-steps/ferry.webp)](art/ferry-steps/ferry.webp) |
| [![Lantern Row](art/ferry-steps/alley.webp)](art/ferry-steps/alley.webp) | [![Looking in from the jetty](art/ferry-steps/jetty.webp)](art/ferry-steps/jetty.webp) |
| [![The first descent to the Silk Market](art/ferry-steps/downlook.webp)](art/ferry-steps/downlook.webp) | [![The steps behind the two offices](art/ferry-steps/deck.webp)](art/ferry-steps/deck.webp) |
| [![The second flight and ferry landing](art/ferry-steps/sight.webp)](art/ferry-steps/sight.webp) | [![The tower, packet office and ship](art/ferry-steps/harbour.webp)](art/ferry-steps/harbour.webp) |

Walk through the arch and along the shops. After the first flight, go
around the fountain and return to the middle of the street. Look for
the two lamps at the second flight. The street passes between the
yellow customs house and the red packet office to the pier. The road
through the gate is level. The steps beyond it are for people on foot.

### Through the customs house

Choose **~ → World → Travel → Winter Porte quay** or `chaos.goto porte-quay`.
Stand on the pier looking inland. From right to left the four open
buildings are the merchant’s house, yellow customs house, red packet
office and baths. The front doors face the water. Aim at the door
within 2.5 m and press **E**. Step clear of its inward swing to close
it from the room side. The upper floors are scenery.

See [the seven working layouts](winter-porte-rooms.md) for the current
interiors. The door and breach sequence below shows the earlier furniture.

| At the customs door | After pressing E |
| --- | --- |
| [![Door shut](art/ferry-steps/customs-closed.webp)](art/ferry-steps/customs-closed.webp) | [![Entrance from the portico](art/ferry-steps/customs-open.webp)](art/ferry-steps/customs-open.webp) |

On seed 7, `chaos.view 1459.72 -2728.59 1.6 180 -4` faces that door.
Walk in, try a sledgehammer (**7**, then **U**) or an iron bomb. A ball
chips the first surface it strikes. Use `chaos.blast 1.78` for a repeatable
breach aimed at the right end of the window seat. Then `chaos.reload`
in the room and walk out through the hole. This changes the saved world.
Use a fresh test game for comparisons.

| Window seat | The same view after blasting and reloading |
| --- | --- |
| [![Before](art/ferry-steps/customs-room.webp)](art/ferry-steps/customs-room.webp) | [![After reload](art/ferry-steps/customs-reload.webp)](art/ferry-steps/customs-reload.webp) |

[![Looking back from the lane](art/ferry-steps/customs-alley.webp)](art/ferry-steps/customs-alley.webp)

### How to edit it

Choose **Seeded town → The Winter Porte → Market · Ferry steps** in
Studio. Seed 7 and **Rise 1.5 m per row** match the valley layout on
that seed. Click a numbered cell to edit the source drawing. The command
`chaos.market 7 winter_porte ferry true` is the isolated block study.
To see the actual wall, ship, road and terrain use the World commands
above. The valley uses the world seed and the local rise. Reload the
game after saving new drawings.

The nine cells use the `ferry` entry under `town.quarters` in
[style-sets.json](../content/buildings/rules/style-sets.json).
Here the `choices` table lists which drawings may fill each letter.
**Named layouts only** keeps the new waterfront pieces out of ordinary
towns. The seed chooses matching turns, sides for the two courts and
the gardens, and a house for each open plot.

| Row from the water | West | Middle | East | Seed 7 floor |
| --- | --- | --- | --- | ---: |
| W Q E | Bale wharf | Packet steps | Bath wharf | 4.25 m |
| c M c | Porters’ court | Silk Market | Sailmakers’ court | 5.75 m |
| g + g | Walled orchard | Lantern Row | Gate garden | 7.25 m |

The first row carries four buildings, the next two eight apiece.
Keep the centre line clear at X 42 m from the west edge. On seed 7 the
gate is at X 1468, Z −2650, and the pier axis reaches the water at the
north edge. The sea is at Y 2 m. The wall ends on the two flanks above
the quay. Compare the [gate and orchard](art/ferry-steps/abovegate.webp)
with the [market axis](art/ferry-steps/fromtown.webp) and the
[lower terrace](art/ferry-steps/backharbour.webp).

The [site and road](../src/Chaos/Land/ChaosPorteSite.cs) supply the
terrace heights to the same [Worlds plan](../src/Chaos/Buildings/TownSketch.cs)
as Studio. [PorteTownArt](../src/Chaos/Voxels/PorteTownArt.cs) adds the
gate, wall, piers, signals and boat. The [valley loader](../src/Chaos/Voxels/ChaosValleyTown.cs)
prepares the mesh sources off the main thread. Thirteen uphill houses share drawings with closed doors and simple bounds. The coffee house, mercer, chandler and four fixed waterfront plots each have their own [room and hinged door](../src/Chaos/Voxels/PorteHouse.cs).
The valley uses the 6.25 cm cells for visible damage and [solid surfaces](../src/Chaos/Voxels/PorteShell.cs).
Changing a cell affects cover immediately. The renderer shows the previous
mesh until the replacement is ready. Detached pieces disappear. The quay
itself, perimeter walls and boat remain scenery.

Save identities include the block coordinates, plot name and drawing ID.
Keep these and the local voxel origin stable when revising a lived-in town.
Removed cells are stored separately for the building and the door. A
reused drawing on another plot stays intact. Residents come later.

## The Silk Market

[![The compact centre seen over the roofs towards the sea](art/silk-market/wharf-edge.webp)](art/silk-market/wharf-edge.webp)

In **Seeded town**, choose **The Winter Porte**, a **Market** layout
and a seed. For High Steps, tick **Rise 1.5 m per row**. Click **Lay out
town**. Click a roof to open the source drawing in its placed orientation.
Use **Next seed** to change the streets and households within the same
outline. Save any edits before following the game command below the map.

In game open **~ → Studies → Town blocks**. Start on the north approach
and hold **W** towards the fountain. Each of these three examples has
33 buildings on nine blocks. The three view columns show the same place
from the street, from just over the eaves and from directly overhead.

| Market walk | On foot | Square | Outline |
| --- | --- | --- | --- |
| Wharf Street · `chaos.market 7 winter_porte wharf false` | [![Wharf shops](art/silk-market/wharf-shops.webp)](art/silk-market/wharf-shops.webp) | [![Market from the south](art/silk-market/wharf-edge.webp)](art/silk-market/wharf-edge.webp) | [![Long waterfront](art/silk-market/wharf-above.webp)](art/silk-market/wharf-above.webp) |
| Elbow · `chaos.market 19 winter_porte elbow false` | [![Looking towards customs](art/silk-market/elbow-corner.webp)](art/silk-market/elbow-corner.webp) | [![West turn](art/silk-market/elbow-arcade.webp)](art/silk-market/elbow-arcade.webp) | [![Off-centre square](art/silk-market/elbow-above.webp)](art/silk-market/elbow-above.webp) |
| High Steps · `chaos.market 30 winter_porte steps true` | [![Shop street on the first terrace](art/silk-market/steps-lane.webp)](art/silk-market/steps-lane.webp) | [![Looking down the upper stair](art/silk-market/steps-high.webp)](art/silk-market/steps-high.webp) | [![Four stepped rows](art/silk-market/steps-above.webp)](art/silk-market/steps-above.webp) |

Compare the [long quay](art/silk-market/wharf-over.webp), the
[crooked return](art/silk-market/elbow-over.webp) and the
[terraced approach](art/silk-market/steps-over.webp). The outer blocks
have zero to two houses each. Four inner streets have five to seven
each. Lantern Row has a continuous side of four shops. Dyers’ Turn
wraps a corner, Linen Fork makes a T and Weighhouse Lane lets a cart
through to the yard. Silk Market has four corner shops, stalls and a
covered fountain inside the wagon circuit.

**Use in town** assigns a drawing to ordinary layouts, the market
square, a market approach, or the outskirts. Outskirts also occur in
ordinary layouts. In the three market plans, each new drawing has a
maximum of one. The first four approaches therefore use all four
different streets. Duplicate one and assign it the same role to offer
another choice. Keep the north road clear into the square.

The outlines are drawn in `town.quarters` in
[style-sets.json](../content/buildings/rules/style-sets.json). For
example, the columns and rows below are Wharf Street. A dot leaves
the ground alone, `o` asks for an outer block, `+` for a dense street
and `M` for the market.

```text
.o+..
o+M+o
..+o.
```

Worlds fills the market first and works outwards. For each drawing at
each site we draw one turn per distinct set of edge connections. This
keeps all the painted orientations in play without spending the search
budget retrying identical road connections. Cell numbers are positions
in the full grid, so the holes leave gaps in the numbering.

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
  In ordinary layouts Customs green and Fountain market occur once. The orchard may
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
| 24 m | 46 of 51 | 39 of 51 | 6 of 7 |
| 28 m | 51 of 51 | 48 of 51 | 7 of 7 |

[![The 9.0625 m packet station at both block sizes](art/town-blocks/sizes.webp)](art/town-blocks/sizes.webp)

The packet station misses a 9 m corner by a single architectural cube.
The new drawings use **28 m**. The bungalow, double gallery and customs
residence need a wider plot along a street. Existing 36 m frontage
comparisons and the Painted Heights' specialised 12 m terraces keep
their own dimensions.

## Three walks from the same ten drawings

Select **Seeded town**, pick **The Winter Porte**, choose **Ordinary · 3 × 3**
and click **Lay out town**.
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
study on temporary ground at the seed 7 shore. A street leading out can
end abruptly at the edge. These plans have no connections to valley roads.
Find the
[well](art/town-blocks/well.webp), compare [the terraces](art/town-blocks/lanes.webp)
and climb [the first flight](art/town-blocks/steps.webp). The houses use
their actual voxel designs, with shared meshes for repeated models.
The preview uses simple solid bounds and closed doors. The square,
stair flights and props are inspectable scenery. Ordinary play resumes
when you leave. For persistent damage and open rooms use the
[actual waterfront](#through-the-customs-house).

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
dotnet "$check" town content/buildings --set winter_porte --seed 30 --quarter steps --tiers --strict
dotnet "$check" town content/buildings --set winter_porte --seed 7 --quarter ferry --tiers --strict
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
selection to Worlds. All the drawings here were made for Chaos.
