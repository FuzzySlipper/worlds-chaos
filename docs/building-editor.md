# Buildings and towns

**Build new architecture at 6.25 cm per cube.** Sixteen cells make a metre.
Chaos and Asset Studio’s Voxel Lab accept **256 cells on each axis**, so
one model can span 16 m including eaves, steps and the top of the chimney.
The terrain, Redgate granary and coarse comparison house keep their 12.5 cm
cells. Half-cell surface relief is finer again.

## Compare style sets

Open [Buildings → Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles).
The catalogue includes three period studies, the necromancer works,
the Court of Hours, Still Current, the Painted Heights, the Long Caravan
and the Winter Porte. Patch
wants a town's allegiance to read from a distance while the buildings still
belong to the same world. See [the art direction for towns](environment-art.md#reading-a-town-from-the-road).

[![Three frontages at the same scale in the Studio skyline comparison](art/style-sets/sky.webp)](art/style-sets/sky.webp)

1. **Collection** shows the entire set. Filter to **Buildings**, **Interiors**
   or **Blocks** to look across one kind. Switch sets to keep comparing
   that kind. Select any piece to change which sets include it.
2. **Assign** lists the saved catalogue with search, an unassigned filter
   and the other sets that already use each piece. A townhouse variant has
   its own membership. Each named room and each cottage household can be
   shared independently of its building. The building and cottage editors
   also link directly to the corresponding memberships.
3. **New set** starts an empty collection. In **Set details**, write down
   what to look for from the road and from inside. Pick a palette for
   models built from material roles. Cottages keep their own paint.
4. **Save sets & blocks** writes all the assignments together. On main,
   unlock editing in the header first. The dot on the tab marks a draft.
   Save a new building or household in its own editor before assigning it.
5. Open [Skylines](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles%2Fskylines),
   enable **Silhouette** and **Hide names**, then try to identify each
   frontage. Reveal the names to check. Compare native, 50 cm and 2 m
   models from the same angle and at the same scale. These are the game's
   downsampled models in Studio lighting. Test actual sightlines, fog,
   vegetation and movement in the game.

In the interior comparison households usually borrow the mapmaker's room
so trade, means and textile decisions are visible under the same conditions.
Caravan households use the first matching tent in the catalogue to show
the circular wall, high ledges and roof ring. If the tent is missing the
household can still be compared in the reference room.
Named rooms from authored buildings appear as cutaways of their own storey.

[![Five households compared at the same desk using the room atlas](art/style-sets/rooms.webp)](art/style-sets/rooms.webp)

## Draw a town block

[Town blocks](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=blocks)
opens the [28 m block editor](town-blocks.md). Draw both sides of a street,
reserve a yard, choose where the doors go and give each plot a fixed house
or a selection. In **Seeded town**, compare an ordinary rectangle with
the [three Silk Market outlines](town-blocks.md#the-silk-market). The
editor and the game use the same plan.

[![Winter Porte block with plots on both sides](art/town-blocks/editor.webp)](town-blocks.md)

## Keep a frontage study

**Town blocks → [Frontages](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=blocks%2Ffrontages)**
keeps the thirteen original comparisons. Here you can add and order
plots along one south-facing frontage. A new frontage
joins the selected set. Change its memberships independently. A borrowed
house is labelled in the block editor and the collection flags a mixed
frontage. Changing a block's tags leaves its individual buildings alone.

[![Four south-facing plots, their measured widths and the editing controls](art/style-sets/block.webp)](art/style-sets/block.webp)

The trial side length of 36 m is shared by the frontage collection.
It fits the three cottage shells on Mill Lane. The game places a 4 m
east–west street through the centre, allows a metre of pavement and spreads
the remaining width between plots. The [builder](../src/Chaos/Buildings/BuildingStyles.cs)
uses the model bounds including eaves, turns the front toward the street
and checks the result with Rusty Worlds' `BlockSet`. The garden, well and
other detached scenery sit outside this test. The 16 m building model
limit and a building's individual plot metadata are separate measurements.

The [style catalogue](../content/buildings/rules/style-sets.json) keeps
stable IDs for sets, named blocks and members. The editor, CLI and strict
building check read the same file. The generated Worlds block carries the
matching set IDs in `Block.Words` and each plot names its requested design
in `Plot.Words`. The frontage tool builds a flat row. The separate
[Painted Heights study](#climb-the-painted-heights) uses the same house
catalogue to try a terraced town. Site ownership and selection of a
faction's buildings in the running world remain open.

## Visit the reference cottage

Open [Cottage rules](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=cottages).
The best first comparison is the
mapmaker and field office. One surveyor inhabits both. Watch what happens to
the writing table, its light and the route around the chair as the room grows.

[![The Buildings tab showing the mapmaker’s cottage, architectural controls and linked household](art/cottages/checked-editor.webp)](art/cottages/checked-editor.webp)

## Make a variation

1. Pick **Mapmaker’s cottage** and **Duplicate home**. Give the copy a name.
   The code under **In the game** uses the stable ID, independent of the name.
2. Add up to three half-metre bays to the east and rear. The front door and
   chimney corner stay put. The ridge follows the depth. Removing the stone
   turret makes room for another window. Try the porch roof, dormer, shutters
   and boxes one at a time. Upkeep changes moss and climbing ivy.
3. Choose a household or **Make independent copy** before changing the trade,
   means or textiles for just this house. A shared household carries its things
   to every home that uses it. The controls show how many homes share it.
4. In **Floor plan**, turn on **Spots**. Each marker needs standing room and a
   clear walk from just inside the entrance. Look through **Inside** for the
   table, mantel and window treatments. Check the roof at 50 cm and 2 m.
5. **Save family** checks all the homes together. On main, unlock editing in the
   header first. If someone changed the file, keep a copy of your changes and
   reload before saving. Run the command shown in the sidebar in the same
   checkout to see the garden, moving door, weather, light and final shading.

| Floor plan with a turret added to a stillroom draft | Mapmaker’s room in the editor |
| --- | --- |
| [![Cutaway with a green entrance and four gold work and rest markers](art/cottages/edited-layout.webp)](art/cottages/edited-layout.webp) | [![Mapped paper, fire, curtains and rug in the unlit model preview](art/cottages/room-real.webp)](art/cottages/room-real.webp) |

The source is [rules/cottages.json](../content/buildings/rules/cottages.json).
[The plan](../src/Chaos/Buildings/CottageRules.cs) keeps form and household
separate. [The shell](../src/Chaos/Voxels/ChaosCottage.cs),
[furniture](../src/Chaos/Voxels/ChaosCottageRoom.cs), collision, lighting and
[small objects and painted surfaces](../src/Chaos/Voxels/ChaosCottageDetails.cs)
share the same anchors. See [environment art](environment-art.md) for the
balance of painted and solid detail.

**Export model** bakes a separate Voxel Lab copy of the above-ground solids on
a flat plot. Put [surfaces.json](../content/buildings/surfaces.json) beside it.
The copy uses the general building material roles. It includes the furniture
and room metadata. The moving door leaf, buried foundations, garden, fine
pottery, painted details and lights stay with the procedural cottage. Sculpting
the copy leaves the rules unchanged.

## Six homes in the clearing

In `rusty dev --live-debug`, open the console with the backtick key. Use
`chaos.home list`, then `chaos.home mapmaker` or another ID below. Switch to
**Menu → Studies → Door latch**. Press **E** to open the door and walk
with **W**. Choose **World → Cottage path** to return. Each command
reloads the saved rules and replaces the study in the same clearing.

The captures pair exteriors in the clearing with interiors in
[Orchard Cross](orchard-interiors.md). Select a view for full size.

| Home | From the path | At the table |
| --- | --- | --- |
| **Mapmaker’s cottage** · `mapmaker`<br>Reference with a rug and curtains | [![Mapmaker’s turret, dormer and porch](art/cottages/mapmaker-front.webp)](art/cottages/mapmaker-front.webp) | [![River chart, candle, rug and curtains](art/orchard-rooms/cottage.jpg)](art/orchard-rooms/cottage.jpg) |
| **Surveyor’s field office** · `fieldoffice`<br>Same household, 1.5 m wider and 1 m deeper | [![Broad front with a second window and clean roof](art/cottages/fieldoffice-front.webp)](art/cottages/fieldoffice-front.webp) | [![Surveyor’s table in the larger room](art/orchard-rooms/survey.jpg)](art/orchard-rooms/survey.jpg) |
| **Herbalist’s stillroom** · `stillroom`<br>Overgrown, with curtains and bare boards | [![Shuttered windows under a dormer](art/cottages/stillroom-front.webp)](art/cottages/stillroom-front.webp) | [![Lavender and marigolds above the folio](art/orchard-rooms/herbs.jpg)](art/orchard-rooms/herbs.jpg) |
| **Potter’s croft** · `kiln`<br>Simple roof and no textiles | [![A plain gable without a turret or dormer](art/cottages/kiln-front.webp)](art/cottages/kiln-front.webp) | [![Slipware on the turning wheel](art/orchard-rooms/wheel.jpg)](art/orchard-rooms/wheel.jpg) |
| **Riverside bindery** · `bindery`<br>Books, brass and both textiles | [![Well-kept roof with a turret and porch](art/cottages/bindery-front.webp)](art/cottages/bindery-front.webp) | [![Books against the partition](art/orchard-rooms/shelves.jpg)](art/orchard-rooms/shelves.jpg) |
| **Old tollhouse** · `tollhouse`<br>Ledger, wicket and box bed | [![Ivy against the tollhouse tower](art/cottages/tollhouse-front.webp)](art/cottages/tollhouse-front.webp) | [![Toll bell and pass-through](art/orchard-rooms/bell.jpg)](art/orchard-rooms/bell.jpg) |

`chaos.home seeded` restores the choice for the world seed. Seed 7, plot 0
keeps the reference home. Other seed and plot pairs score the stable home IDs
independently of file order and cosmetic rolls. Adding a home can change which
one wins. In the valley, `chaos.goto rural` puts the six designs within
walking distance. The houses use the same [interior rules](../src/Chaos/Voxels/OrchardInterior.cs)
in both settings. Two other plots vary with the seed.

The trade and the available space determine the rural layout. Smaller
shells keep the original compact room. For the two binder households,
choose the archivist for book work or the clerk for the road toll.

| Interior | Household | Minimum extra bays, east × rear | Turret |
| --- | --- | --- | --- |
| Field office | Surveyor | 3 × 2 | Off |
| Stillroom | Herbalist | 0 × 1 | Off |
| Potter’s croft | Potter | 1 × 0 | Off |
| Bindery | Archivist | 2 × 1 | Either |
| Tollhouse | Clerk | 1 × 2 | Either |

## Compare the verandas

Open the [colonial set in Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles)
or choose **House type** under [Cottage rules](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=cottages).
The three studies share the door and latch and have verandas about 2.4 m
deep. [Survey Strand](survey-strand-interiors.md) shows the different
layouts. The double gallery has two storeys with a staircase leading to
the salon and upper veranda. Keep the surveyor household and at least two
rear bays for the full plans. The ordinary cottage picker skips the
veranda studies. District plots can request them by ID.

| ID | House | Width × depth × height in cells | Above-ground solid cells |
| --- | --- | --- | ---: |
| `bungalow` | River bungalow | 191 × 160 × 92 | 431,299 |
| `gallery` | Double gallery | 191 × 160 × 141 | 679,110 |
| `portico` | Customs residence | 191 × 166 × 88 | 450,684 |

Try each ID with `chaos.pair` for the [side-by-side views](environment-art.md#three-veranda-houses).
The left house is a static reference with its own ivy and a closed door.
Use `chaos.home` for a single house. Select **Studies → Door latch**,
then press **E** and walk forward with **W**.
The comparison blocks in Studio include the rural reference as a borrowed
building. Changing its tags is unnecessary.

The seed 7 camera positions below are in world coordinates. After each
`chaos.pair` repeat the first `chaos.view` for the same framing. On the porch,
toggle relief without moving. This changes the renderer setting for the scene.

```text
chaos.gun false
chaos.weather fine
chaos.sun 66 37
chaos.pair gallery
chaos.view -1920 63.15 3.35 180 3
chaos.home bungalow
chaos.sun 69 38
chaos.view -1923.05 75.7 2.44 130 -3
chaos.relief false
chaos.relief true
chaos.sun 0 -1
chaos.gun true
chaos.home seeded
```

## Compare the utilitarian houses

Under **European utilitarian** in [Cottage rules](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=cottages),
choose a house type. The [four designs](environment-art.md#railway-cut)
use the existing 6.25 cm grid with relief on the brickwork, ashlar, boards
and slate. The arches, window bars, ironwork and changing roof shapes have
real depth in the [builder](../src/Chaos/Voxels/ChaosQuayHouses.cs).

| ID | Exterior | Household | Minimum extra bays, east × rear |
| --- | --- | --- | --- |
| `lodgings` | Railway lodgings | Porter | 0 × 1 |
| `warehouse` | Canal warehouse | Weighmaster | 0 × 3 |
| `station` | Station house | Telegrapher | 0 × 2 |
| `works` | Northlight works | Machinist | 2 × 2 |

These pairings give the [four working interiors](railway-interiors.md).
Smaller footprints and other trades retain the compact cottage layout.
Visit `chaos.goto utilitarian` to hear the station line and enter all four
buildings on the same walk.

- `chaos.row warehouse` places the selected study between the mapmaker’s
  cottage and the double gallery. Substitute any of the four IDs.
- `chaos.home warehouse` shows the house alone. As with the verandas, these
  studies stay outside the six seeded rural choices.
- `chaos.row railway_cut` loads the ordered frontage from
  [Town blocks → Frontages](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=blocks%2Ffrontages).
  This works with any saved row of urban studies, including the fantasy sets. The
  [comparison](../src/Chaos/Voxels/CottageComparison.cs) uses the Worlds
  plot centres across the block, turns the row toward the camera, aligns
  the thresholds and continues each stair down to the ground. Keep the
  strip within the clearing. There is no generated street surface or
  adjoining town in this view.

One door is live. In a mixed comparison it belongs to the middle house.
On a saved frontage it belongs to the house nearest the centre, currently
the warehouse. The console reports its ID. Choose **Studies → Door latch**,
then use **E** and **W** to walk into the furnished ground floor. The neighbours, upper storeys,
clock, hoist and valve are scenery.

Use seed 7 and repeat the first two views after each change of house.

```text
chaos.gun false
chaos.weather fine
chaos.sun 66 37
chaos.row warehouse
chaos.view -1921.1 60.35 3.95 180 2.4
chaos.view -1915.5 67.95 4.05 -160 2.5
chaos.row railway_cut
chaos.view -1920 59.6 4.45 180 2
chaos.view -1912.55 67.5 2.34 -151 5
chaos.weather rain
chaos.weather fine
chaos.sun 0 -1
chaos.gun true
chaos.home seeded
```

## Visit the necromancer works

Open **Necromancer works** under [Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles)
for the four buildings, the registrar’s room and the **Night shift** block.
In **Cottage rules** choose a house type from the same group. The 6.25 cm
view poses the machinery at 2.75 seconds. The two coarser views,
structural tests, cube counts and Voxel Lab exports cover the fixed shell.
Use the [in-game views](environment-art.md#night-shift) for motion and light.

| ID | Use | Fixed shell in X, Z, Y cells | Above-ground solids |
| --- | --- | --- | ---: |
| `pump` | Drainage station | 131 × 132 × 99 | 302,924 |
| `lift` | Bonded freight lift | 139 × 134 × 139 | 394,650 |
| `exchange` | Telegraph exchange | 147 × 124 × 111 | 317,938 |
| `pumphall` | Main engine hall | 211 × 132 × 99 | 462,392 |

On seed 7 the first view below is the whole street. The next three move
from the pump to the hoist and the telegraph drums. The middle door
opens onto the winding floor. For the larger factory use
`chaos.row pumphall` or [visit the Green Register](green-register.md).
Choose **~ → Studies → Door latch**, press **E**, then walk forward with **W**. Use `chaos.home exchange`
to visit that office alone or `chaos.row lift` to see the lift between
the cottage and double gallery.

```text
chaos.gun false
chaos.weather fine
chaos.sun 66 37
chaos.row night_shift
chaos.view -1920.25 62.25 4.95 180 1
chaos.view -1909.27 74.48 2.7 -160 -3.6
chaos.view -1920.62 67.65 4.94 175 3.8
chaos.view -1928.55 73.76 2.12 -166 -4
chaos.home seeded
chaos.sun 0 -1
chaos.gun true
```

The [fixed bays](../src/Chaos/Voxels/ChaosMunicipalWorks.cs) stand on
the same grid as the cottage. [Shared meshes](../src/Chaos/Voxels/ShiftMesh.cs)
carry the beam, flywheels and cage. [The cycles](../src/Chaos/Voxels/ShiftMotion.cs)
run off the view clock. The architecture supplies operator positions
for town simulation. The study contains no actors, cargo transfer, water
flow or telegram service.
The six seeded homes are unchanged.

## Visit the Court of Hours

Select **Wizards of the Court of Hours** under [Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles).
The [three designs](environment-art.md#court-of-hours) are available
under **Court of Hours** in the Cottage rules house type menu. Choose
**Glazed mosaic interior** on the household to bring the tile dado,
ceiling inlay and painted sheets to another room. Household edits apply
to all its homes. For the [two-room plans](court-interiors.md) keep the
mosaic and the matching trade. The lodge needs the binder with three
east bays and one rear bay. The tower needs the mapmaker with one east
and two rear. The pavilion needs the potter with two of each. These are
minimum bay counts. Smaller or differently paired houses keep the
compact study. The moving ornaments inside depend on the two-room plan.

| Compare with the cottage and double gallery | Household | Shell in X, Z, Y cells | Above-ground solids |
| --- | --- | --- | ---: |
| [`chaos.row lodge`](art/court/lodge-mixed.webp) | Poet | 147 × 120 × 173 | 486,341 |
| [`chaos.row astrolabe`](art/court/astrolabe-mixed.webp) | Astronomer | 129 × 126 × 235 | 563,910 |
| [`chaos.row ember`](art/court/ember-mixed.webp) | Lampmaker | 137 × 126 × 192 | 571,957 |

On seed 7 use the following views for the complete row, then the lamps,
brass instrument and fire. Select **Studies → Door latch** to try the middle door.
Use `chaos.home lodge` or `chaos.home ember` for the other ground floors.
The upper chambers are exterior studies. All three are opt-in.

```text
chaos.gun false
chaos.weather fine
chaos.sun 66 37
chaos.row court_of_hours
chaos.view -1923.5 60.7 5.64 169.4 6.2
chaos.view -1909.43 71.99 7.29 174 5.25
chaos.view -1918.68 72.41 13.35 -168 .6
chaos.view -1930.11 73.29 7.84 -164 2
chaos.home seeded
chaos.sun 0 -1
chaos.gun true
```

The [portals and rooms](../src/Chaos/Voxels/ChaosCourtOfHours.cs) and
[towers](../src/Chaos/Voxels/ChaosCourtTowers.cs) use 6.25 cm cells.
[Moving ornaments](../src/Chaos/Voxels/CourtMotion.cs) use separate meshes.
The upper ring rises above the last fixed course. Native previews show
the full instrument at rest. Structural counts, coarse previews and model
exports omit moving parts. The [paintings](../scripts/atelier/room.mjs)
use the same room atlas and regeneration path as the cottage.

## Visit Reedbank Street

Select **Still Current** in [Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles).
The four [Reedbank shops](environment-art.md#still-current) fit the
36 m frontage. Choose the exterior and the household separately in
**Cottage rules**. In a Reedbank shell the household selects a
[two-room layout](reedbank-rooms.md) if the bays can hold it. A smaller
shop or a cottage keeps the compact arrangement with the trade’s own
screens, stove, work light and desk objects. Choose the native view to see
the moving fittings in a fixed pose. The two coarser views, Voxel Lab
export and counts below cover the fixed shell.

| Compare with the cottage and gallery | Trade | Shell in X, Z, Y cells | Above-ground solids |
| --- | --- | --- | ---: |
| [`chaos.row silk`](art/reedbank/silk-mixed.webp) | Weaver | 137 × 137 × 110 | 450,044 |
| [`chaos.row post`](art/reedbank/post-mixed.webp) | Postmaster | 121 × 145 × 136 | 485,580 |
| [`chaos.row cistern`](art/reedbank/cistern-mixed.webp) | Waterkeeper | 119 × 123 × 141 | 466,700 |
| [`chaos.row teahouse`](art/reedbank/teahouse-mixed.webp) | Tea merchant | 137 × 128 × 115 | 410,593 |

A comparison composed entirely of these shops gets a two-metre stone
walk with a covered drain and lamps. Its outer limits follow the end
plots. Steps rise to the walk at the active door. A single shop or a
mixed street keeps the individual stairs. The walk is part of the game
preview, outside each model and the Studio plot widths.

On seed 7 use the views below for the row, the shuttle, the mail rail,
the water lift and the pouring tea. Choose **~ → Studies → Door latch**, press **E** and walk with **W**
to enter the letter house. Try `chaos.home teahouse` to enter the tea
merchant’s room. Use the same command with the other IDs. Only the
selected ground floor opens. These visits leave the seeded choices alone.

```text
chaos.gun false
chaos.weather fine
chaos.sun 66 37
chaos.row reedbank
chaos.view -1920 60.85 4.9 180 .94
chaos.view -1905.75 74.3 2.48 162 -4
chaos.view -1915.87 71.23 5.15 179 -.6
chaos.view -1921.42 71.36 4.8 -172 .5
chaos.view -1935.55 74.67 2.36 -166 -10
chaos.home seeded
chaos.sun 0 -1
chaos.gun true
```

Edit [roofs and walks](../src/Chaos/Voxels/ChaosCanalShops.cs),
[counters](../src/Chaos/Voxels/CanalFittings.cs) and
[the workroom](../src/Chaos/Voxels/CanalRoom.cs) on the 6.25 cm grid.
[Moving pieces](../src/Chaos/Voxels/CanalMotion.cs) include half-cell
water and quarter-cell tea ware. The [atlas](../scripts/atelier/room.mjs)
supplies the scroll, bridge scene, abacus, waybill and cloth. These are
scenic cycles. The street does not deliver mail, transfer water or
change the supply of goods in the economic simulation.

## Climb the Painted Heights

Run `chaos.fort 7` in the valley. Hold **W** from the foot of the
approach. Go through the gate and up two flights to the signal house.
**~ → Studies → Door latch** puts you at its latch. Press **E** and walk in with **W**. The
side buildings are closed on this walk. To enter a particular workroom
use `chaos.home` with its house ID, for example `chaos.home dyeworks`.
Return to the normal clearing with `chaos.home seeded`.

[![The gate and two stairs in the inhabited fort](art/heights/terraces.webp)](art/heights/terraces.webp)

The [plan](../src/Chaos/Voxels/HeightsPlan.cs) gives Worlds nine 12 m
blocks, one entrance and three bands of ground. The pattern is fixed.
The seed affects the choice of houses on the flanks. Worlds places
seven houses and supplies the ledges and the two 5 m wide flights. Each
climbs 3 m in a run of 6 m. The bottom terrace is 4 m above the clearing
datum. Chaos builds the outer approach down to the local ground.

The [fort](../src/Chaos/Voxels/PaintedFort.cs) reads those levels,
wall lines and stair endpoints to place the stonework and walking
surfaces. The [side rooms and stands](../src/Chaos/Voxels/HeightsDistrict.cs)
fill the gaps by hand. They are scenery outside the seven plots.
The [battery](../src/Chaos/Voxels/HeightsFittings.cs) reuses one 3.125 cm
mesh for all sixteen guns. [The incline and semaphore](art/heights/heights.mp4)
cycle in 14 and 12 seconds. The car carries scenery, the signal sends
no orders and the guns do not fire. This is a dense test site for
art and traversal, outside normal town generation and simulation.

For a flat comparison open **Painted Heights** in
[Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles).
Run [`chaos.row high_market`](art/heights/market.webp) to see the
saved 36 m frontage. This has its own layout. Editing that row does
not move the terraces. The [houses](../src/Chaos/Voxels/HeightsHouses.cs)
and [trades](../src/Chaos/Voxels/HeightsRoom.cs) are separate choices
in Cottage rules. Pair each trade with its original roof to see the
[rooms around the courts](heights-rooms.md). Keep at least one east bay,
one rear bay for the cacao exchange and two rear bays for the other
three. With less space or a different pairing, the trade keeps its
compact room. The counts below include foundation skirts.

| Between cottage and gallery | Household | Width × depth × height in cells | Solid cells |
| --- | --- | ---: | ---: |
| [`chaos.row cacao`](art/heights/cacao-mixed.webp) | Cacao factor | 129 × 119 × 76 | 380,394 |
| [`chaos.row raincourt`](art/heights/raincourt-mixed.webp) | Cistern keeper | 129 × 127 × 86 | 431,324 |
| [`chaos.row dyeworks`](art/heights/dyeworks-mixed.webp) | Dyer | 129 × 127 × 122 | 519,821 |
| [`chaos.row signal`](art/heights/signal-mixed.webp) | Signaller | 129 × 127 × 197 | 521,746 |

On world seed 7 these views show the approach, the star from above, the
east battery, the first landing and the signal arms. A fixed view leaves
the walking study. Run `chaos.fort 7` again to start at the foot.

```text
chaos.weather fine
chaos.sun 66 37
chaos.fort 7
chaos.gun false
chaos.view -1902 35 20 -158 -14
chaos.view -1920 79 57.5 180 -89
chaos.view -1897.76 45.93 7.75 -169 -3
chaos.view -1920 61.6 6.15 180 8
chaos.view -1917 83 19 -161 4
chaos.home seeded
chaos.sun 0 -1
chaos.gun true
```

## Visit the Long Caravan

Use `chaos.goto long_caravan` to walk into all [four textile interiors](wind-road-interiors.md)
in the valley. In Cottage rules match the four trades below to their
exteriors. Each needs a rear bay. The silk yard and council need an
east bay too, and the council needs a second rear bay. Smaller or mixed
designs use the compact arrangement. **Rug** places the floor covering.
**Curtains** extends the fringed border out to the sides.

Run `chaos.camp` on valley seed 7. Walk forward with **W** between the
house wagon and the cloth shelter, past the wind harp and up to the hall.
Use `chaos.goto latch` to stand by the handle, press **E**, then walk in.
The three neighbouring workshops and the smaller tents are closed here.
Use `chaos.home silkyard`, `chaos.home wheelwright` or `chaos.home sailmill`
to enter those workrooms individually. `chaos.home seeded` restores the
usual clearing.

[![Wagon ruts entering the camp in late light](art/caravan/dusk.webp)](art/caravan/dusk.webp)

The [camp](../src/Chaos/Voxels/CaravanCamp.cs) arranges four main buildings
on the slope. It sets each neighbour's sill from the ground under its
footprint, then places the ropes, signs and moving fittings relative to it.
The travel tents, loaded wagons and [shared yards](../src/Chaos/Voxels/CaravanCommons.cs)
are scenery. The site is a composition study. It has no resident species
assigned and no travel, milling, trade or sound simulation.

In [Buildings → Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles),
choose **The Long Caravan**. [`chaos.row wind_road`](art/caravan/frontage.webp)
shows the same buildings along the level 36 m test frontage. Choose the
trade and the exterior separately in Cottage rules. A saved row changes
the frontage. The camp uses the four named house rules in its own layout.

| Between cottage and gallery | Household | Width × depth × height in cells | Solid cells |
| --- | --- | ---: | ---: |
| [`chaos.row silkyard`](art/caravan/silkyard-mixed.webp) | Silk merchant | 135 × 130 × 118 | 234,042 |
| [`chaos.row council`](art/caravan/council-mixed.webp) | Route keeper | 133 × 142 × 164 | 246,916 |
| [`chaos.row wheelwright`](art/caravan/wheelwright-mixed.webp) | Wheelwright | 125 × 124 × 97 | 165,443 |
| [`chaos.row sailmill`](art/caravan/sailmill-mixed.webp) | Miller | 125 × 124 × 156 | 230,632 |

The structural figures cover the fixed, above-ground model. Edit the
[cover and crown](../src/Chaos/Voxels/CaravanHouses.cs), [yards](../src/Chaos/Voxels/CaravanYards.cs)
and [interior](../src/Chaos/Voxels/CaravanRoom.cs) on the 6.25 cm grid.
The [motion](../src/Chaos/Voxels/CaravanMotion.cs) uses an instanced
half-cell sail, short linked sections of silk and separate pivots for
the brass tubes and their clappers. The mill completes a turn in 18
seconds. Studio shows the sails, silk, tassels, wheel and millstone at a fixed instant.

The first three views below show the camp, house wagon and mill. The
last two are the entrance and the inside of the hall. Run `chaos.camp`
again to leave the fixed views and walk.

```text
chaos.weather fine
chaos.sun 66 37
chaos.camp
chaos.gun false
chaos.view -1923.4 50.81 8.07 173 -6.35
chaos.view -1906.55 56 4.7 -166 -2
chaos.view -1934.3 73.48 6.71 -159 -1.5
chaos.view -1916.29 68.09 3.71 -163 3.4
chaos.view -1918.3 78.5 2.12 -146 -6
chaos.home seeded
chaos.sun 0 -1
chaos.gun true
```

## Playable plots

Use **Playable interior in the valley** on a plot in Town blocks. The
turquoise dot marks its front door. The [district guide](valley-districts.md)
pairs a street with a furnished room for each set and lists the travel commands.

## Cross to the Winter Porte

For the [town in the valley](town-blocks.md#high-steps-to-the-ferry), use
**~ → World → Winter Porte** or `chaos.goto porte`. The same four
harbour designs line the quay here, with an opening for the street to
the market. `chaos.goto porte-road` joins the road from Northbank.
Use `chaos.goto porte-quay` and **E** at a water-facing door to
[walk inside and test a breach](town-blocks.md#through-the-customs-house).
The seasonal and Studio studies keep their own unedited copies.

### Seasonal harbour study

Open **~ → Studies → The Winter Porte** and choose **Ferry season** or
**Ice road**. The console equivalents are `chaos.porte summer` and
`chaos.porte winter`. Hold **W** from the end of the landing or follow
the red stakes across the ice. Both routes climb the same nine steps to
the customs office. **Studies → Door latch**, **E**, then **W** takes
you inside. **Return to the seeded cottage** or `chaos.home seeded`
restores the usual clearing.

[![A paddle steamer below the customs lantern](art/winter-porte/gold.webp)](art/winter-porte/gold.webp)

The [landing](../src/Chaos/Voxels/PorteLanding.cs) uses the valley’s
harbour site. In this study the customs house stands on the pier axis.
On valley seed 7 it is at X 1468, Z −2724 with the quay
2.25 m above sea level. The front and rear rows, jib, lamps and boarding
platform are a [district study](../src/Chaos/Voxels/PorteQuay.cs).
Only the customs door opens in this view. Use `chaos.home yali`,
`chaos.home packet` or `chaos.home baths` to visit another ground floor.

The [ship](../src/Chaos/Voxels/PorteShip.cs) and [sledge](../src/Chaos/Voxels/PorteSledge.cs)
are moving scenery on 30-second cycles. They carry no simulated passengers
or cargo. They do not block movement, take damage or offer rides. The
harbour uses the Engine ocean with a darker water colour and sheltered
waves near the landing. Winter adds a local ice surface, snow on the
architecture and a flagged walking route. Selecting the season rebuilds
this site only. It leaves the calendar, regional weather and normal
settlements alone.

The [Style sets](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles)
collection **The Winter Porte** includes the four harbour houses, three
adjoining shop designs, all seven trades and the
[Imperial quay](art/winter-porte/row.webp) frontage.
`chaos.row winter_quay` places the four on level ground. The 36 m
frontage and the waterfront share the building rules but have different
spacing. The fixed model figures below exclude the door leaf, animated
parts, room fittings on finer grids and the seasonal scenery.

| Between cottage and gallery | Household | Width × depth × height in cells | Solid cells |
| --- | --- | ---: | ---: |
| [`chaos.row baths`](art/winter-porte/baths-mixed.webp) | Bath keeper | 125 × 127 × 124 | 384,670 |
| [`chaos.row packet`](art/winter-porte/packet-mixed.webp) | Purser | 145 × 134 × 126 | 448,988 |
| [`chaos.row customs`](art/winter-porte/customs-mixed.webp) | Customs inspector | 137 × 135 × 250 | 543,527 |
| [`chaos.row yali`](art/winter-porte/yali-mixed.webp) | Importer | 137 × 133 × 126 | 480,894 |
| `chaos.row mercer` | Mercer | 112 × 104 × 143 | 351,355 |
| `chaos.row chandler` | Chandler | 112 × 104 × 126 | 328,018 |
| `chaos.row coffee` | Coffee seller | 112 × 104 × 135 | 362,436 |

For seed 7, compare the same skyline below in both seasons. The
remaining views show the team on the ice and the watch gallery. Use a
season command again to get back to the walk after a fixed view.

```text
chaos.gun false
chaos.weather fine
chaos.sun 60 24
chaos.porte summer
chaos.view 1473.92 -2763.18 7.69 -172 3.68
chaos.porte winter
chaos.view 1473.92 -2763.18 7.69 -172 3.68
chaos.view 1460 -2751 4.4 174 .6
chaos.view 1464.37 -2733.86 13.55 158 7
chaos.home seeded
chaos.sun 0 -1
chaos.gun true
```

## Structural checks and cost

[BuildingCheck](../authoring/tools/buildings/BuildingCheck/Program.cs) compiles
against the game. [The cottage proof](../src/Chaos/Voxels/ChaosCottageProof.cs)
builds the same walls and furniture as the clearing, then checks face-connected
support, openings, doorstep, floor and headroom. The ground-floor route test
uses a 25 cm radius and 1.75 m of headroom. It visits the desk, settle,
hearth and dresser. Test the moving door in the game as well.

The mapmaker’s model measures 158 × 121 × 158 cells (width × depth × height)
with 398,618 solid cells. The live count includes the yard and foundations.
[Inspect the elevations, cutaway, distance models and blast](art/cottages/proof-sheet.webp).

For other buildings, the **Buildings** tab edits the `chaos` metadata of
[authored Voxel Lab models](../content/buildings). **Sculpt Cubes in Voxel Lab**
opens the solid geometry. [Surfaces](../content/buildings/surfaces.json)
name roles such as wall, quoin and beam. [Palettes](../content/buildings/palettes.json)
assign them to Redgate, the poor quarter, the rich quarter and Northbank.
The granary matches the original 59,325 solid cells. The two townhouses both
measure 7.5 × 7 × 8 m. The five variants now keep the same envelope at either
pitch, including the [closed 10.375 m hip roof](art/cottages/tall-0625.webp)
and the 8.75 m merchant frontage. A design too large for its eaves reports
the usable body dimensions.

| Pitch | Base house solids | Base greedy faces | Street solids | Street greedy faces |
| --- | ---: | ---: | ---: | ---: |
| 12.5 cm | 36,984 | 2,068 | 654,040 | 31,134 |
| 6.25 cm | 292,835 | 3,294 | 5,349,928 | 46,070 |

The street counts come from 20 live townhouses using five forms and two
palettes. The fine street occupied 1,362 chunks in its own spatial session.
One run on a shared machine took 11.45 s to build at 6.25 cm and 3.54 s at
12.5 cm. The editor comparison projects one palette across the whole street,
so the number of faces that merge can differ. Measure before filling a town.

```text
chaos.compare redgate
chaos.building townhouse_0625 rich_quarter tall
chaos.street 125 poor_quarter rich_quarter 20
chaos.street 0625 poor_quarter rich_quarter 20
chaos.building.clear
```

## Reproduce the checks

```bash
dotnet build -c Release authoring/tools/buildings/BuildingCheck
check=authoring/tools/buildings/BuildingCheck/bin/Release/net10.0/BuildingCheck.dll
dotnet "$check" check content/buildings --strict
dotnet "$check" styles content/buildings --strict
dotnet "$check" style-view content/buildings home/mapmaker --lod mid > /tmp/mapmaker-mid.json
dotnet "$check" style-view content/buildings household/surveyor > /tmp/surveyor.json
dotnet "$check" cottage content/buildings --all --strict
dotnet "$check" cottage content/buildings --seed 91 --plot 3
dotnet "$check" cottage content/buildings --id mapmaker --model --strict > /tmp/mapmaker.json
cp content/buildings/surfaces.json /tmp/surfaces.json
studio voxel validate /tmp/mapmaker.json
dotnet "$check" check content/buildings mapmaker /tmp/mapmaker.json --strict
dotnet test tests/Chaos.Tests --filter 'FullyQualifiedName~BuildingStyleTests|FullyQualifiedName~CottageRulesTests|FullyQualifiedName~BuildingTests'

cli=authoring/tools/buildings/chaos_buildings.py
python3 "$cli" list
python3 "$cli" check stillroom
python3 "$cli" compare
python3 "$cli" render-sheet mapmaker --out /tmp/mapmaker-proof.png
python3 "$cli" render-sheet townhouse_0625 --variant tall --out /tmp/townhouse-proof.png
python3 "$cli" render-compare --out /tmp/cube-size-compare.png
python3 "$cli" render-street --out /tmp/street-variants.png
```

`scripts/check.sh` runs the strict catalogue check. Use `--rules path/to/draft.json`
on the cottage command to check a draft without changing the saved family.
