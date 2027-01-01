# Environment art

**A bright afternoon in a place that has been lived in for a long time.**
You step off the road. A gust shows the pale backs of the grass. Under the
first oak the air looks cool, and the trunk is thick enough to take cover
behind. Across the field, sunlight has reached a strip of grass beyond
the well. The cottage door is still in shade.

That is the *broken sun* direction for Chaos and Opportunity. Patch picked
the quieter meadow and the combination of forked oaks and painted bark.
Keep the pleasure of a colourful VGA landscape and the weight of the
nineteenth-century world underneath it. These are game captures. The
[art direction guide](art-direction.md) covers the figures, equipment and
how the finished image is sampled.

[![Warm grass and cool shade under the forked oaks near the cottage](art/painted-oaks.webp)](art/painted-oaks.webp)

*Follow the low limb on the left. Its silhouette steps, the light turns
across it, and the end disappears into a mass of leaves. The little gap
between the two trunks opens as you walk.*

Compare [the streets and working rooms of all nine districts](valley-districts.md).
A desk can share its construction across the valley. Put the work where it
catches the window light. The registrar has a row of live contacts among the
quiet ones, the surveyor a linen chart between teak battens, the station
clerk a parcel and rows of tickets under the clock.

## What carries the picture

At a glance, read the ground you can cross, the shelter of the trees and
the way into the building. At arm’s length, find a split in the bark,
a worn edge or the joint between two boards. Step back again. Most of
those marks should have joined up into larger shapes.

- **Spend the light unevenly.** A strip of honey-green meadow can carry
  the sunshine for a whole view. Let the neighbouring field stay olive.
  The underside of a crown can go as far as bottle green. Let a distant
  trunk take on the colour of the air between you and it.
- **Leave room for the people.** Put a quiet patch of ground behind a boot
  and a broad shadow behind a face. Give the strongest small glints to
  steel, glass and the eyes. A warm window still needs a dark recess.
- **Let the construction show.** Keep cubes where a player could follow
  a joint, stand on a step or break a wall. Carry the colour of a single
  piece of stone or timber across many cubes. Reserve changes of colour
  for changes in the material, the light or the way a surface has worn.
- **Give motion a scale.** A patch of grass bends together. A few sprays
  stir at the rim of a heavy crown. Keep the trunk, roots and the dark
  mass above a fork quiet enough to see that movement against them.

Bright grass, round crowns, crisply outlined stones and cheerful yellow
windows can each work in isolation. Put the same little highlight on all
of them and a town starts to look like a toy. First take detail out of
the surface that is drawing the eye away from the action.

## Exposed rock above the lake

[![Light on the broken sandstone and moss in the sheltered joints above the lake](art/lakeside-rock.jpg)](art/lakeside-rock.jpg)

A single ledge can catch a band of warm light across many small cubes.
Keep the line of that ledge as you turn the corner. Let a mineral seam
break across its face and leave cooler pockets for moss under the lip.

The [rock shader](../content/shaders/rock.wgsl) uses the slope of the hill
at a distance. Up close, a [local map](../src/Chaos/Voxels/RockLightMap.cs)
of the actual cubes carries the light around corners and into cuts.
A worker updates that map as the player moves or breaks rock. The cubes
still determine where a boot lands and what a shot hits.

On seed 7 use `chaos.view 2100 621 0 335 -6` to look up the climb.
Turn left to 261° for the broad wall, or right to 65° for the shelf over
the water. Compare the same climb in fine weather and rain.

## From the verge into the woods

[![Pine in a clearing among lower spreading oaks, with a band of sunlight across the grass](art/northbank-pine.webp)](art/northbank-pine.webp)

*Compare the pine’s single upright line to the oak on the right. The grass
carries the slope through the gaps between the tall seed heads.*

**Paint the ground first.** The [meadow shader](../content/shaders/meadow.wgsl)
gives grass, meadow and forest floor connected patches of colour. The
[short fans and taller clumps](../src/Chaos/Voxels/ChaosGrassSystem.cs)
break their edges in the wind. Match the root of a tuft to the ground
showing between its blades. Save individual strokes for the few seed
heads above a patch. In a yard, keep the walk to the door clear. Let
growth get away from the gardener against a post, a ditch or a wall.

**Grow the oak from both ends.** Start with a substantial foot and roots
that enter the earth at different distances. A few unequal limbs fork
as they reach neighbouring parts of the crown. The
[wood is still made of 12.5 cm cubes](../src/Chaos/Voxels/ChaosCubeTrees.cs).
Blend some of the surrounding curve into the light on each face and let
[long marks in the bark](../content/shaders/bark.wgsl) carry across the
steps. Keep a pine straighter. Extra stubs sticking out in regular ranks
made it look like a ladder in the study.

**Give leaves a shaded underside.** A dark fork, overlapping middle
tones, a few lighter edges and irregular holes for the sky make one
crown. Use [smaller sprays](../content/shaders/foliage-cards.wgsl)
to break its outline. Keep a few places where a branch is visible
between two masses. Walk under it and look back towards the sun.
Watch for a whole card turning white, a flat slice cutting across the
view or a row of highlights crawling along a branch.

The [atlas source](../scripts/atelier/foliage.mjs) paints the oak sprays,
grass fans, flowers and ivy. Change their shapes and colour steps there. Run
`npm ci --prefix scripts/atelier` and `node scripts/atelier/foliage.mjs`
from the repository root to rebuild them.

## Reading a town from the road

The [faction guide](../wiki/factions/overview.md) pairs each skyline with
its people and a reason they might be on that road.

Try to name the town's allegiance before you can see a flag or read a
sign. Give the eye a clue at each distance. Start with the gaps between
roofs and the height of the street against the sky. At the gate, look at
how the buildings meet the road. At the table, look for the local hand in
how a shelf is made, how cloth hangs or where a lamp goes.

These are **working directions** for the [style sets](building-editor.md#compare-style-sets).
The first rows reuse the current catalogue so we can see which pieces
travel well and where we still need a new design.

| Study | Across the valley | At the door and inside |
| --- | --- | --- |
| 19th-century colonial | A broad, low run of roofs, measured gaps, an occasional raised centre | Try a deep, continuous gallery throwing shade on pale plaster. Carry its dark timber into airy rooms with linen, maps and fitted writing surfaces. Choose a specific place and period before settling the details. |
| European utilitarian | Close frontages, taller service buildings and stacks breaking the ridge | Let the width of a loading door or a stair window explain the proportions. Try brick reveals, ironwork, work-worn cabinets, ledgers and plain serviceable cloth. |
| European rural | A relaxed, uneven edge of clay roofs, garden gaps and a single tower | Let a path bend past a low wall to a sheltered door. Warm the oak and limewash with a hearth, a bench in the window and cloth pieced together over years. |
| Necromancer works | A slow beam, tall winding wheels, low wires and a glint of green glass | Ordered entrances and repeated green brickwork suggest municipal ownership. Show the working floor through glass. Leave the workforce to the town. |
| Court of Hours | A brass sky turning over a high turquoise dome, a slotted wind tower and a low dome sheltering a light | Let the glazed geometry tighten as you approach a deep portal. Repeat one motif in the book, instrument or chart on the desk. |
| Still Current | A close run of ink-grey roofs, stepped white walls and a square tank on short legs | Let an amber contact in a standard casing tell you the shop has power. Show what the power does in the cup, shuttle or sealed letter. |
| Painted Heights | A stair of inhabited terraces between low, pointed batteries. Signal arms move above a red roof crest. | Keep the lower wall quiet. Turn a band of stone mosaic around the corner and take its colours inside in cloth and clay. |
| The Long Caravan | A red meeting hall over low round roofs, an open bow of timber, the slow turn of cloth sails | Show where a rope takes the strain. Broad wool covers shelter painted posts, rolled cloth and a stove small enough to carry. |
| The Winter Porte | A lantern between two hanging crimson standards, above dark green roofs at a landing | Let the window bays reach out over the quay. Carry one brass diamond from the customs pediment to a gate, sign or painted freight chest. |

Keep the sun broken, shadow cool and wear local to the material across
all nine. A surveyor can carry the same river chart from a village to a
port. Look for the change in window depth and the daylight on the desk.
Keep the bright accents small enough that they reward walking up close.

| 50 cm silhouettes | 2 m silhouettes |
| --- | --- |
| [![The tower, tall roof and paired low wings read in the three rows](art/style-sets/half.webp)](art/style-sets/half.webp) | [![Coarse blocks reduce the tower and chimneys to larger steps](art/style-sets/far.webp)](art/style-sets/far.webp) |

In the first [skyline comparison](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=styles%2Fskylines),
the rural tower loses its point at 2 m. The paired low wings on Survey Row
and the tight spacing on Warehouse Quay still read. Try changing a whole
roof span or leaving a courtyard open before adding another small ornament.

## Three veranda houses

The mapmaker’s cottage is the friendly rural reference. For a different
family on the same road, take the shelter out to the edge of the house.
Leave air between the posts and daylight through the railings. A pale
cornice should run the length of the building above a band of cool shade.
Look for the dark shutters behind that band. Keep the lamp small enough
to see the front door in daylight.

Each comparison puts the two buildings 13 m apart in the running game
with the same sun direction and camera. Carry that sense of air into the
[Survey Strand interiors](survey-strand-interiors.md). Use high slats
above the partitions, light through opposing sashes and ink-blue cloth
against warm wood. Save the busiest marks for things seen at arm's length,
like flowers on a field plate or the pattern around a porcelain rim.

In [the Survey Strand wardrobe](strand-wardrobe.md), repeat the shade
line on a straw brim, the sprig from the quilt on a skirt, the rose
from the dinner service on a belt plate. A visitor should be able to
find the source of a printed flower by walking into the bungalow.

| Study | Beside the mapmaker’s cottage | From the path |
| --- | --- | --- |
| **River bungalow** · long zinc hip, crossed green rails and a low line against the trees. Try this for a quieter house out of town. | [![The low blue roof beside the tower](art/veranda/bungalow-row.webp)](art/veranda/bungalow-row.webp) | [![The porch turns both front corners](art/veranda/bungalow-house.webp)](art/veranda/bungalow-house.webp) |
| **Double gallery** · two open bands of shade, red tiles and a pair of flower boxes. Try this silhouette where the street should identify the town. | [![Red roofs shared by the two houses, with a very different shape below each](art/veranda/gallery-row.webp)](art/veranda/gallery-row.webp) | [![Two levels of square posts and railings over a slatted skirt](art/veranda/gallery-full.webp)](art/veranda/gallery-full.webp) |
| **Customs residence** · a projecting pediment, heavy piers and a fan vent. Try this for a house with a public duty. | [![Ochre and ivory portico beside the timber gable](art/veranda/portico-row.webp)](art/veranda/portico-row.webp) | [![The shadow under the pediment marks the entry](art/veranda/portico-house.webp)](art/veranda/portico-house.webp) |

### What the surface relief buys

| Relief off | Relief on |
| --- | --- |
| [![The porch with flat shutter panels and floor](art/veranda/detail-off.webp)](art/veranda/detail-off.webp) | [![Louvres, edge cuts and seams appear at the same viewing position](art/veranda/detail-on.webp)](art/veranda/detail-on.webp) |

Both bungalow frames have 528,087 solid cells in 128 live chunks, including
the footings and path. The [building palette](../src/Chaos/Voxels/ChaosCottagePalette.cs)
registers `CubeReliefRequest` with `IGraphicsService.SetCubeRelief` before
the scene takes its materials. In a picture, a dot cuts half a cube and a
hash stays proud. Preserve the border of the patch and repeat its middle.
On our 6.25 cm structure the cuts are 3.125 cm deep. This costs extra
render geometry close up. The collision, damage and saved grid still work
on whole cubes.

The [Tales of Rust surface set](https://github.com/FuzzySlipper/tales-rust/blob/6972313/modules/rust-art/relief.json#L1914)
names patterns for materials. Its [renderer](https://github.com/FuzzySlipper/rusty-tales/blob/5e47273f/src/RustyTales.Game/Presentation/Scene/VoxelSurfaceMaterials.cs#L190-L193)
registers the same Engine requests. Chaos keeps its patterns with the
materials in C#. Use this for louvres, weatherboard courses and dressed
wood. Keep structural gaps, brackets, roof edges and anything you can walk
through in the [solid model](../src/Chaos/Voxels/ChaosVeranda.cs). Small
round objects like the candle and bottle use separate 1.5625 cm cube meshes.
Use the game for this comparison. Studio's box preview shows the structural
shapes without the close surface cuts.

[Reproduce the veranda studies](building-editor.md#compare-the-verandas).

## Railway Cut

Four studies for the European utilitarian set. The stone under the steps,
the height of the first window sill and the spacing of the iron bars tie
the houses together. Each change in the roof has a job. The warehouse
takes goods straight up from the quay. The upright panes on the workshop
bring daylight deep into the hall.

Inside [Railway Cut](railway-interiors.md), let each machine set the pace
of the room. A telegram arrives in bursts. The press keeps an even stroke,
and the weigh house falls still between parcels. Give that rhythm a quiet
place to end in the porters’ lodgings. A travel poster above the stove
brings the railway home.

[![The station, lodgings, warehouse and northlight workshop together in the clearing](art/quay/railway-row.webp)](art/quay/railway-row.webp)

Keep the mapmaker on the left and the double gallery on the right to judge
the middle building. These are views from the same two camera positions in
the game. Open a frame to see the brick courses, sill projections and
recesses in the doors.

| Study | From the meadow | On the approach |
| --- | --- | --- |
| **Railway lodgings** · a steep slate mansard, three dormers and narrow iron guards. One window box gives the street a domestic scale. | [![Lodgings with a pale upper floor between the two reference houses](art/quay/lodgings-wide.webp)](art/quay/lodgings-wide.webp) | [![A timber door, geraniums against the iron and the cellar grilles](art/quay/lodgings-close.webp)](art/quay/lodgings-close.webp) |
| **Canal warehouse** · a stepped gable, hoist and two loading doors. Repeat this upright shape along a working waterfront. | [![A dark red stepped gable between the rural and veranda houses](art/quay/warehouse-wide.webp)](art/quay/warehouse-wide.webp) | [![Banded cases on the platform below the jib and hook](art/quay/warehouse-close.webp)](art/quay/warehouse-close.webp) |
| **Station house** · a brick clock dormer, chimney pots, a pressed metal canopy and a cool stone band. Use the clock sparingly. | [![The smaller station clock and low slate roof in the three-house view](art/quay/station-wide.webp)](art/quay/station-wide.webp) | [![The canopy and brackets above the station door](art/quay/station-close.webp)](art/quay/station-close.webp) |
| **Northlight works** · three glazed roof spans and a tapering stack. At street height, look for the low canopy and red valve on the riser. | [![The sawtooth roof and banded stack against the trees](art/quay/works-wide.webp)](art/quay/works-wide.webp) | [![The valve, iron windows and upright glazing](art/quay/works-close.webp)](art/quay/works-close.webp) |

The strongest clue at a distance is the succession of roof profiles.
Try the lodgings for the everyday street and keep the tower, clock and
stack far enough apart that each marks a particular place. The common
sill line still reads across the block when rain takes the colour out of
the brick. In a final town, vary the entrances and paving further.

| Looking along the row | The same view in rain |
| --- | --- |
| [![Dormers in sun above an iron rail and a loading platform](art/quay/railway-below.webp)](art/quay/railway-below.webp) | [![Cool rain and warm panes along the row](art/quay/railway-rain-near.webp)](art/quay/railway-rain-near.webp) |

[See the whole row in rain](art/quay/railway-rain.webp) or
[reproduce the comparison](building-editor.md#compare-the-utilitarian-houses).

## Night shift

**Keep the work in plain sight.** Patch wants a public utility run with
austere, almost bureaucratic precision. The dead are part of the citizenry.
Never build a worker into a house or attach one to a moving part. Give
the town places to put them, a tool to reach and a clear way to the next
station. An empty building should show an empty shift.

[![The four bays of the main engine hall](art/green-register/hall.jpg)](green-register.md)

**Let repetition give the work its scale.** In the engine hall a beam
spans four drives. Through the street glass you can follow its stroke
past successive rows of iron mullions. From the other end of the hall
you should be able to see all the way down the tiled aisle. Keep the
windows at its ends clear. The clerk has a second pane between the
ledger and the machines.

| The working floor | The pressure gallery |
| --- | --- |
| [![Flywheels along the aisle](art/green-register/drives.jpg)](art/green-register/drives.jpg) | [![The return pipes behind the glass](art/green-register/gallery.jpg)](art/green-register/gallery.jpg) |

**Use the same municipal fittings across the district.** Keep the dark
clinker, oxidised copper, pale ceramic collars and cast numbers. The
copper wears bright at the handle. A few small green contacts indicate
current. The movement of heavy iron should be easier to spot than the
light. Check the [street in rain](art/green-register/rain.jpg) and the
[three smaller works side by side](art/green-register/row.jpg).

The [living staff](register-wardrobe.md) wear the same materials in
miniature. A band just above a work skirt's hem repeats the line on the
wall. A green check and a single numeral identify the office. Look for
the stroke counter on the inspector's harness from inside the glass.

On the [second shift](second-shift.md), watch the fingers on the handle
and the slight lean at the top of the stroke. From the end window the
workers should come into view between the posts. Leave the aisle free
when they go off duty.

[Watch one stroke from each side of the glass](art/green-register/shift.mp4)
or [visit the works in game](building-editor.md#visit-the-necromancer-works).

## Court of Hours

Patch chose this as the direction for the learned, aristocratic school
of magic. Its scholars have time to perfect an instrument and wealth
enough to carry the pattern on its face across a whole vault.

These wizards put their finest work where a traveller can see it against
the sky. Keep the great dome and turning brass rings rare. The shaded
benches of the lodge, the coloured window heads and the modest brick
rooms below the towers could carry an entire neighbourhood.

[![A windcatcher, the high blue observatory and the open fire pavilion in the clearing](art/court/day.webp)](art/court/day.webp)

This is an invented school of magic. The three buildings draw on
different Iranian traditions. Use the architectural references to decide
where people gather, where light enters and how a craftsperson makes a
surface. The wizards have their own instruments and signs. Keep prayers,
sacred inscriptions and ritual emblems out of the spell effects.

**Spend the ornament where the scholar looks.** Compare the
[three valley interiors](court-interiors.md). In the tower a pointed
opening frames the moving heavens. In the lodge the library is just
visible from the divans. In the pavilion two arches offer different
views of the same experiment in light. Keep a stretch of quiet plaster
between the tile dado and the upper band. Give the closest object the
finest work, down to the painted margin of a turning page.

[![The armillary sphere beneath the star vault](art/hours-rooms/meridian.jpg)](court-interiors.md)

**Carry the room into the street.** The [Court wardrobe](hours-wardrobe.md)
takes the turquoise step of the dado around a collar, the brass of the
armillary down to a moving pin and the low tile course around a skirt.
Keep the panel between collar and sash as quiet as the plaster.

[![Mara in the chart room beside the brass sky](art/hours-wardrobe/vault.webp)](hours-wardrobe.md)

| From the approach | Against the sky | First desk study |
| --- | --- | --- |
| [![House of Listening, a broad reading gallery under a wind tower](art/court/lodge.webp)](art/court/lodge.webp) | [![Five swaying lamps and the smaller dome](art/court/wind.webp)](art/court/wind.webp) | [![The poet’s painted folio](art/court/poet.webp)](art/court/poet.webp) |
| [![Tower of the Wandering Star, a tall round observatory above a deep tiled entrance](art/court/astrolabe.webp)](art/court/astrolabe.webp) | [![Pierced brass rings turning over a lobed blue dome](art/court/star.webp)](art/court/star.webp) | [![Two charts of an invented sky](art/court/astronomer.webp)](art/court/astronomer.webp) |
| [![Pavilion of the Last Ember and its round entry arch](art/court/ember.webp)](art/court/ember.webp) | [![A suspended flame above a dish between four brick piers](art/court/fire.webp)](art/court/fire.webp) | [![The lampmaker’s glazes beside the hearth](art/court/lampmaker.webp)](art/court/lampmaker.webp) |

**House of Listening.** The mix of study, hospitality and retreat draws
on the [Sufi lodge at Ardabil](https://whc.unesco.org/en/list/1345/).
Set a book down on the bench before entering. The slot pattern above
comes from the [bādgīr](https://www.iranicaonline.org/articles/badgir-traditional-structure-for-passive-air-conditioning/),
a windcatcher used for cooling. The five pendants trace the passing air.

**Tower of the Wandering Star.** [A brass astrolabe attributed to Mashhad](https://www.metmuseum.org/art/collection/search/451699)
suggested the fine work and pierced metal. Our rooftop instrument is a
fantasy armillary sphere. Its circling stars appear again in the chart
above the writing table. Study [geometric interlace in Iranian buildings](https://www.iranicaonline.org/articles/gereh-sazi-ii-architecture/)
for the relationship between the wood screens and the [glazed portal](art/court/portal.webp).
The same two rotated squares can give a jewelled border at hand scale
and large, legible petals when laid in courses around the dome.

**Pavilion of the Last Ember.** The [čahārṭāq](https://www.iranicaonline.org/articles/cahartaq/cahartaq-i-in-pre-islamic-iran/)
gives the room its four arches and domed centre. This form had many uses.
The idea of tending a lasting light draws separately on the
[Zoroastrian house of fire](https://www.iranicaonline.org/articles/ataskada/).
The open rooftop, floating flame and bowl belong to this fictional order.
Keep the light small enough to see the opposite arch through the room.

[Watch the three roof studies](art/court/hours.mp4), check
[the same frontage in rain](art/court/rain.webp) or
[repeat the walk](building-editor.md#visit-the-court-of-hours).

## Still Current

Patch liked how the local influences read in the ordinary buildings
and how the technology sat alongside the other factions. Keep the
roofline and the shop openings legible before adding machinery.

An ordinary commercial street in a nineteenth-century city. Take in the
long tiled eaves, the worn elm counter and the little square service box.
Stay for a cup of tea. The kettle rises, pours and settles back on the
warming plate without anyone touching it.

[![Four shops sharing a raised walk on Reedbank Street](art/reedbank/day.webp)](art/reedbank/day.webp)

For this study, take the rhythm of shops alongside the water from
[Liantang](https://english.shanghai.gov.cn/en-HeritageZones/20250109/763bee369a004b05b15da9e4e1dc13b6.html).
Look at the [lower Yangtze waterfront towns](https://whc.unesco.org/en/tentativelists/5328/)
for the dark roof tile against pale walls. Borrow the steps and deep
caps of [Huizhou’s horse-head walls](https://www.frommers.com/destinations/tunxi/in-depth/)
to divide the pitches above the shops. This is an invented district.
Use one shallow sweep at a free end and let the other roofs end against
the masonry. Save colour for indigo cloth, a tea tin or a seal on a parcel.

**Magic comes with the premises.** The necromancers let you trace the
force from a working body up a rod to the beam. In the Court of Hours a
scholar might spend a lifetime setting brass rings in motion. Here the
same enamel case serves a whole row of trades. A repairer can open the
cover and check the ceramic contacts. The brightest point is the size of
a switch. Leave a sliver of daylight under a moving pot or between two
measures of rising water to show the impossible part.

Use the same rule for the [people on the street](current-wardrobe.md).
A sealed letter leaving a chest pouch needs a little clear air beneath
it. Look at the bank of gauges through the glass before choosing the
water engineer's instrument and the signal lieutenant's receiver.

### A second room

In [Reedbank’s four open shops](reedbank-rooms.md), decide what someone
at the front door should see of the work beyond. Frame the tea table in
a round opening. Give the postmaster a view through the hatch. Turn the
loom sideways to the customer and let the clerk see the gauges through
glass. Leave one continuous path of clear floor through every opening.
Test both directions at eye height. The new view when turning back should
explain where you came from.

| Trade | From the walk | At work | First single-room study |
| --- | --- | --- | --- |
| **布 · Cloth**. A high strip of glazing lights the weaving room. Two sets of threads trade places and the batten beats the last course tight. | [![Low weaving room with a raised light above the ridge](art/reedbank/silk.webp)](art/reedbank/silk.webp) | [![The moving shuttle above an indigo border](art/reedbank/loom.webp)](art/reedbank/loom.webp) | [![Cloth samples and folded bolts at the weaver’s table](art/reedbank/silk-room.webp)](art/reedbank/silk-room.webp) |
| **信 · Letter**. Follow the little red seal between the letter house terminals. Give the carrier time to dock. | [![The narrow letter house between stepped end walls](art/reedbank/post.webp)](art/reedbank/post.webp) | [![A sealed letter on a pair of bars above the awning](art/reedbank/carrier.webp)](art/reedbank/carrier.webp) | [![An abacus, stamped waybill and parcel](art/reedbank/post-room.webp)](art/reedbank/post-room.webp) |
| **水 · Water**. The covered tank is the landmark. Keep the lift open so one can see the measures leave the trough and pass through the rain roof. | [![Bolted tank on the low water office](art/reedbank/cistern.webp)](art/reedbank/cistern.webp) | [![Measures of water rising through the open lift](art/reedbank/lift.webp)](art/reedbank/lift.webp) | [![Sample bottles and a small meter](art/reedbank/cistern-room.webp)](art/reedbank/cistern-room.webp) |
| **茶 · Tea**. The reed shades hang at different heights above the common room. Two small bowls and a steaming-hot pot are the busiest part of the counter. | [![Tea house and a timber balcony in shade](art/reedbank/teahouse.webp)](art/reedbank/teahouse.webp) | [![The kettle tips over a blue-rimmed bowl](art/reedbank/pour.webp)](art/reedbank/pour.webp) | [![A tray and a set of cups behind the shop](art/reedbank/teahouse-room.webp)](art/reedbank/teahouse-room.webp) |

Check [the street in rain](art/reedbank/rain.webp) and
[the view along the counters](art/reedbank/walk.webp). Let the line of
the drain carry from one trade to the next. The lamps belong between
signs when seen from the road. Leave the signs legible at an angle.

[Watch all four mechanisms](art/reedbank/current.mp4) or
[visit the row in game](building-editor.md#visit-reedbank-street).

| Still Current | Municipal works | Court of Hours |
| --- | --- | --- |
| [![Still Current and its square water tank](art/reedbank/reedbank.webp)](art/reedbank/reedbank.webp) | [![The municipal winding house](art/green-register/lift.jpg)](art/green-register/lift.jpg) | [![The moving sky above the Court of Hours](art/reedbank/court.webp)](art/reedbank/court.webp) |

## Painted Heights

Patch liked the way the faction studies, including these tiered streets,
already suggest very different places on a contested map. Check each new
town against its neighbours at road distance before doing the small work.

Imagine an independent Maya city building in the nineteenth century.
The first thing the builders give you is a view of the next landing.
From below the gate, you can see the signal arms turn above the roofs.
Through the arch, the street opens onto a market. Higher up, a car
of baled cloth passes you on the incline while you climb the stairs.

[![The upper court, market terraces and iron guns above the forest](art/heights/fort.webp)](art/heights/fort.webp)

Take the long rows of rooms and stone mosaic from the
[Puuc architecture of Sayil](https://lugares.inah.gob.mx/en/node/5455).
Look at [painted stucco at Tikal](https://www.metmuseum.org/es/essays/tikal-sacred-architecture)
when imagining how much colour a maintained wall could carry. For the
outline of the defences, look separately at the bastions of
[colonial Campeche](https://whc.unesco.org/en/list/895/). The four-point
fort, its government and the way its industries grew up the slope are
inventions for Chaos.

| Above the parapet | From the market | Looking downhill |
| --- | --- | --- |
| [![Four projecting batteries and a recessed gate in plan](art/heights/plan.webp)](art/heights/plan.webp) | [![Both stairs seen from just inside the gate](art/heights/climb.webp)](art/heights/climb.webp) | [![A freight car above the walk back to the gate](art/heights/downhill.webp)](art/heights/downhill.webp) |

**Let everyday needs shape the height.** Keep the guns low and outside
the line of the houses. Leave room for their crews on the stone decks.
Keep the first shops low enough to see the balconies behind them.
Reserve the top of the silhouette for something that needs a clear
view over the trees. Here the town sends dispatches by semaphore.

**Renew the plaster.** A warm expanse of lime gives the eye somewhere
to rest. Save the deepest shadow for the stone fret above the shutters.
Use iron darkened by handling on the [battery](art/heights/battery.webp)
and narrow flashes of bronze on the rain pipes. Keep the painted birds
on the [gateway](art/heights/gate.webp) big enough to find on the way
home. These are invented emblems. Leave the smaller marks to the weaver.

**Follow the light from the roof.** In the [four valley interiors](heights-rooms.md)
a half-metre stone wall divides the rooms. Pass through the short span
under the corbels, then turn to see where the daylight comes from. Spend
the brightest patch on a job that needs it. The factor checks the colour
of the beans, the dyer compares wet cloth and the keeper reads the water
level. The semaphore needs its roof intact. Trace the bronze rods over
the map instead.

Follow one length of cloth [from the dye works to the people on the
stairs](heights-wardrobe.md). The white diamond above the vats appears
again on a folded mantle. At a distance the red and the blue-green of
the two workshops should still be easy to pick out in the crowd.

Keep some unpainted wall between patterns. Bring the long fret inside at
lintel height. A lower stripe can turn a corner or pick out a tread. Use
the worn flagstones to quiet the floor under a bright open shaft.

| Trade | Terrace | First workroom study |
| --- | --- | --- |
| Cacao factor. The red and blue awnings cast shade over trays of goods. | [![Cacao exchange tucked behind the gate](art/heights/cacao.webp)](art/heights/cacao.webp) | [![A tied bale and small earthenware vessels](art/heights/cacao-room.webp)](art/heights/cacao-room.webp) |
| Cistern keeper. Let the bronze downpipes show where the roof drains. | [![Rain court with bronze pipes and deep basins](art/heights/raincourt.webp)](art/heights/raincourt.webp) | [![A measuring board and clay samples](art/heights/raincourt-room.webp)](art/heights/raincourt-room.webp) |
| Dyer. Carry the woven diamonds out onto the balcony. | [![Three lengths of cloth in the sun](art/heights/dyeworks.webp)](art/heights/dyeworks.webp) | [![Folded samples and an indigo rug](art/heights/dyeworks-room.webp)](art/heights/dyeworks-room.webp) |
| Signaller. Raise the mast through a pierced crest, directly above the door. | [![The signal house from the upper stair](art/heights/signal.webp)](art/heights/signal.webp) | [![Brass keys and a map on the dispatch table](art/heights/signal-room.webp)](art/heights/signal-room.webp) |

Follow the [freight car](art/heights/incline.webp) up to the
[semaphore](art/heights/semaphore.webp). Check the stair in
[rain](art/heights/rain.webp), [watch both machines](art/heights/heights.mp4) or
[walk through the gate](building-editor.md#climb-the-painted-heights).

## The Long Caravan

Patch liked the colour of the camp and the connection between wind
power and travel. Treat the vehicles and the mill as part of the
architecture when judging this faction from the road.

Take a town apart in your head. What goes on the cart, what rolls up
and what stays in the ground when the last wheels pull out? Leave a
pair of ruts between the loaded wagon and the traders’ shelter. Give the
route keeper a map of the same river the surveyor drew in the cottage.

[![Low sun across the loaded wagons and felt houses](art/caravan/dusk.webp)](art/caravan/dusk.webp)

Look at the [craft of the Mongol ger](https://ich.unesco.org/en/RL/traditional-craftsmanship-of-the-mongol-ger-and-its-associated-customs-00872)
for the mix of hand-painted wood, canvas, felt and rope. Follow the
[rafters from the folding lattice to the crown](https://ichcourier.unesco-ichcap.org/board.es?act=view&bid=A102&list_no=434&mid=a10501000000).
The [trading stops along the Silk Roads](https://www.unesco.org/en/silk-roads/about-silk-roads)
suggest a place to change loads, rest, eat, mend a wheel and meet someone
who knows the next stretch of road.

The Long Caravan is a fantasy faction. Patch wants a rougher life with
less heavy industry. Let a patched cover or a spare rim show the miles.
Give the people of this town considerable skill in fitting, bending,
splicing and dyeing. Reserve bright colour for a few bands on a roof,
the lining of a stall and the wood that is carried indoors at dusk.

| The road | The wagon | The court |
| --- | --- | --- |
| [![Ruts between two low rails lead to the red meeting hall](art/caravan/road.webp)](art/caravan/road.webp) | [![A whole felt room on the deck of a wagon](art/caravan/wagon.webp)](art/caravan/wagon.webp) | [![A shared cooking pot beside the silk merchant’s stall](art/caravan/kitchen.webp)](art/caravan/kitchen.webp) |

The [wind harp](art/caravan/wind.webp) is an invented landmark. The same curve that holds
the signal cloth at its tip braces the tall meeting hall. Repeat a small
oddity at the door and inside. Two padded ledges share a bay, one almost
at shoulder height, with a grip hanging beside it. Leave room for Patch
to decide who would settle there. No species or body plan is fixed.

**Let the weaver describe the trade.** Carry the modest bands of colour on
the outside into whole fields of madder, deep blue, lake green and saffron
inside. A hanging over a chest shows what the household carries, makes
or needs on the next leg. Repeat one detail in the room itself. Compare
the wheel on the stand with the twelve spokes in the wheelwright’s rug.

Follow that wheel onto the [wheelwright's apron and the heavy lancer's
back](caravan-wardrobe.md). Cut a fresh pattern for the smaller cloth.
Keep the red pins bright and the twelve spokes separate. On the road,
the mill's six cloth sails reappear on the wind reader's gauge.

[![Map of the road and the woven pass above it](art/wind-rooms/route.jpg)](wind-road-interiors.md)

Keep one volume under the crown. Let the low seats, changes of floor
covering and the fall of the cloth mark out different uses. Keep the
lattice visible between hangings. See the [four current interiors](wind-road-interiors.md)
and [their moving fittings](art/wind-rooms/road.mp4).

| On Wind Road | Outside | First interior study |
| --- | --- | --- |
| Silk yard. Dip the ridge between two high poles. Hang woven lengths behind the counter in the shade. | [![An indigo tent and two striped stalls](art/caravan/silkyard.webp)](art/caravan/silkyard.webp) | [![A stack of silks under the sloped cover](art/caravan/silkyard-room.webp)](art/caravan/silkyard-room.webp) |
| Hall of the Winds. Keep the red roof, lantern ring and long split streamer above the eaves of the rest of the camp. | [![Bowed ribs and a deep porch](art/caravan/council.webp)](art/caravan/council.webp) | [![The route keeper’s chart and a stove across the rug](art/caravan/council-room.webp)](art/caravan/council-room.webp) |
| Wheelwright’s ger. Give the two sides of the door different jobs. Stack rough ash on one side and display the fitted wheel on the other. | [![The low pale roof and completed wheel](art/caravan/wheelwright.webp)](art/caravan/wheelwright.webp) | [![Spares, tools and another wheel beside the sleeping ledges](art/caravan/wheelwright-room.webp)](art/caravan/wheelwright-room.webp) |
| Sail mill. Make the cloth sag behind the spar. Leave grain and tied sacks where a cart can reach them. | [![Six sails on a timber mill above a saffron roof](art/caravan/sailmill.webp)](art/caravan/sailmill.webp) | [![A grain sample on the miller’s table](art/caravan/sailmill-room.webp)](art/caravan/sailmill-room.webp) |

Compare the [approach](art/caravan/approach.webp), [camp from above](art/caravan/overhead.webp)
and [court at walking height](art/caravan/court.webp).
Check the [camp in rain](art/caravan/rain.webp), look up through the
[roof ring](art/caravan/crown.webp) or watch the [brass tubes and sails
move](art/caravan/caravan.mp4). See [the walk and model sizes](building-editor.md#visit-the-long-caravan).

## The Winter Porte

Patch chose the combination of Ottoman and Tsarist influences and the
melancholy of an ageing empire. Picture an official walking down from
the lantern room to light the first lamp on the ice road. The lamps
are polished, the timber at the waterline is black and the port has
spent another winter mending the same steps.

[![The last sun beyond the west bank and a black paddle packet](art/winter-porte/harbour.webp)](art/winter-porte/harbour.webp)

Start with the wide, low windows of the [Bosphorus waterfront houses](https://goturkiye.com/istanbul/the-sea-mansions)
and the nineteenth-century [steam ferry service](https://sehirhatlari.istanbul/en/corporate/sirketi-hayriye-overview-102).
Look at [Kostroma on the Volga](https://files.athena-publishing.com/series/atssh/ahti-22/articles/158/view)
for the mixture of traditional wooden housing, formal public buildings,
trade and a fire lookout. The empire, its lantern tower and the crossing
below it are inventions for Chaos.

**Keep the skyline through the change of season.** From the other bank
find the two red drops of cloth first, then the line of ochre columns.
Down at the water, the vessel can briefly hide an entire shop. In winter
the low team and its load pass beneath the line of windows.

| Ferry season | The same landing in winter |
| --- | --- |
| [![The packet passing behind the landing stage](art/winter-porte/morning.webp)](art/winter-porte/morning.webp) | [![The snow-covered roofs from the same spot on the frozen channel](art/winter-porte/winter.webp)](art/winter-porte/winter.webp) |

Use oxblood for a merchant who can afford to repaint the boards.
Use slate blue and worn cream on the older gables. Let the public
buildings keep a few sheets of bright metal. The small lights in
the [gallery](art/winter-porte/gallery.webp) and the line of glass
under a deep eave should be warmer than the sky.

Carry that balance into [the clothes on the quay](porte-wardrobe.md).
Repeat the seal on a clasp and the deep red standards in a single sash.
Check a long coat against the snow and again in the half light of the
customs office. From the landing, a pilot's cloak and a fur collar
should be easier to pick out than the weave at a cuff.

| At the landing | Outside | Inside |
| --- | --- | --- |
| Timber baths. Cut a pale fringe under the double gable. The high loft and the stacked wood should explain the use of heat. | [![Lattice screens and two steep gables](art/winter-porte/baths.webp)](art/winter-porte/baths.webp) | [![Folded linen and a basin beside the tiled stove](art/winter-porte/baths-room.webp)](art/winter-porte/baths-room.webp) |
| Packet station. The board over the entrance swings in the same wind as the pennant. Leave a dry place for the queue. | [![Covered ticket bays under a raised roof](art/winter-porte/packet.webp)](art/winter-porte/packet.webp) | [![The purser’s ticket rack and waybill](art/winter-porte/packet-room.webp)](art/winter-porte/packet-room.webp) |
| Imperial customs house. Spend the vertical space on the lookout. Echo the shape of the seal on the pediment and the freight chest. | [![The watch rising from a restrained classical portico](art/winter-porte/customs.webp)](art/winter-porte/customs.webp) | [![A chart, seal and ink on the inspector’s table](art/winter-porte/customs-room.webp)](art/winter-porte/customs-room.webp) |
| Waterside house. Cant the outer corners so somebody upstairs can see the boat coming. Repeat the width of that room in a long divan. | [![Red timber and carved cream trim above the public walk](art/winter-porte/yali.webp)](art/winter-porte/yali.webp) | [![Tea on a brass tray by the importer’s divan](art/winter-porte/yali-room.webp)](art/winter-porte/yali-room.webp) |

Stand beside the [cargo crane](art/winter-porte/cargo.webp) or
look down on the [rear row](art/winter-porte/above.webp). Check
the [white cap on the lantern](art/winter-porte/snow.webp) against
the [late sun on the ice](art/winter-porte/ice.webp).
Compare [rain](art/winter-porte/rain.webp), [sea mist](art/winter-porte/mist.webp)
and the [horse team at ice level](art/winter-porte/sledge.webp).
[Watch the two crossings](art/winter-porte/winter-porte.mp4) or
[visit them in the game](building-editor.md#cross-to-the-winter-porte).
The design question for later is what happens when the channel stops
being a barrier. Which towns keep collecting tolls when a winter road
can make landfall a mile from the customs house?

### The market streets

[![A line of shops leading towards the fountain](art/silk-market/steps-lane.webp)](art/silk-market/steps-lane.webp)

Let the street close in before the square opens out. On the
[north approach](art/silk-market/steps-stairs.webp), light catches
the stone edges of the steps. The [next flight](art/silk-market/steps-second.webp)
frames the little roof over the water. From the west in the Elbow,
the [customs lantern](art/silk-market/elbow-corner.webp) shows above it.
Give the player a landmark that survives the turn.

The [three shop designs](../src/Chaos/Voxels/PorteShops.cs) share a
7 × 6.5 m footprint. Run the seams and rainwater to the street and
yard. Keep the side walls blind and flush right up to the coping.
Put the life of the upper rooms out front. Look for the mercer’s
carpet over the balcony, the chandlery’s dormer and the coffee
house’s timber screen [across the well](art/silk-market/across.webp).
Keep the baths, packet station, merchant’s bay and customs tower
freestanding. They have hip roofs, side windows or projecting work.

Give the middle room for trade. Leave a clear walk round the
[covered fountain](art/silk-market/steps-rain.webp) and keep the
[cloth stalls](art/silk-market/elbow-road.webp) just off the road.
At the [outer green](art/silk-market/elbow-green.webp), the trees
take over the work of framing the street. Compare the
[three plans](town-blocks.md#the-silk-market) from above before
adding more decoration.

### From the arch to the ferry

[![Winter Porte from the valley side](art/ferry-steps/abovegate.webp)](art/ferry-steps/abovegate.webp)

Keep a view through the arch to the fountain. The customs tower stands
just west of that line, so on the second descent you see the sea between
the buildings. From the ferry the tower and its brass seal lead back to
the arch. The upper shops sit shoulder to shoulder. Let the town thin out
to an [orchard by the wall](art/ferry-steps/orchard.webp) and cargo yards
beside the water. Check that you can still pick out the tower and the
warm coffee house windows [in rain](art/ferry-steps/rainlane.webp).

The inland faces of the customs house and packet office now carry a
barred counter and a timetable. The two seasonal views keep the old
harbour composition. The [valley walk](town-blocks.md#high-steps-to-the-ferry)
uses the same piers, crane, lamps and paddle boat, with the actual streets
in place of the twelve scenic wings behind the harbour.

### A room with two ways out

[![Customs grille, inspection counter and seal](art/porte-rooms/customs.jpg)](winter-porte-rooms.md)

The four valley waterfront halls open straight onto the quay. Give each
trade a different route from the threshold. At customs, the counter turns
to stop you at the seal. In the packet station a passage between waiting
passengers leads towards the clock. In the baths, keep the changing
corner out of sight. Compare [all seven rooms](winter-porte-rooms.md) with the
[first customs study](art/ferry-steps/customs-room.webp).

Look back from [the lane after a blast](art/ferry-steps/customs-alley.webp).
Keep the construction legible in section. Let boards split along longer
runs and stonework break in shorter, staggered courses. Floorboards,
trim, furnishings and door leaves all need to give way where they are hit.
Keep the walkable opening as wide as the hole you can see.

## From the gate to the doorstep

| Earlier cottage | Material study |
| --- | --- |
| [![The earlier roof, tower and pale path in fine weather](art/cottage-before.webp)](art/cottage-before.webp) | [![Limewashed gables, coursed stone, fired clay and a cooler path](art/cottage-path.webp)](art/cottage-path.webp) |

*The same 6.25 cm cubes carry both treatments. Start at the well. Follow
the line of its roof back to the dormer, then come down the wall to the
lit panes. Look at how little green the main roof needs once the trees
and shutters frame the clay.*

[Watch the approach from the garden path](art/cottage-approach.mp4).
This four-second camera move uses one frame every three simulation steps
at 60 Hz. Look along the turret edge as the sun comes into view.

**Paint in the units the builder handled.** Start with the span of a
beam, the run of a course or the face of a paving stone. A step can be
one cube high without needing a new colour on every cube. On a round
wall let the light turn across several steps together. Keep a deep
reveal around a window and a narrow edge of light on its sill.

[![Staggered clay tiles on the main pitch, dormer, turret and well](art/cottage-tiles.webp)](art/cottage-tiles.webp)

*Look along the eaves. The joints change places from row to row, and
the rows shorten up the cone. Give the moss a damp place to start,
then let it cross a few tiles. Leave stretches of clean roof where
the sun and wind can dry it.*

**Give the house an interior.** Carry the warmth of a room low in
the glass. Let the top panes sit back under the lintel. A little dormer
seen across a roof may have room for just one warm mark. Save a stronger
light for the lantern. The darker grain on the door and the ironwork
should still separate when the player reaches for the latch.

[![Wood grain, a shaded upper row of panes and warm glass behind a window box](art/cottage-window.webp)](art/cottage-window.webp)

The following are starting colours in the [cottage palette](../src/Chaos/Voxels/ChaosCottagePalette.cs).
Judge them in the light of the scene. The
[cottage builder](../src/Chaos/Voxels/ChaosCottage.cs) places the materials
and the [surface shader](../content/shaders/cubes.wgsl) shapes the light
across them.

| Material | Starting sRGB colours | Keep at play distance |
| --- | --- | --- |
| Fired clay | `#844834` tile, `#693C32` darker firing, `#585633` moss | One roof plane, a darker eave and a few irregular runs of colour |
| Stone | `#928C82` fieldstone, `#AEA28A` dressed edge, `#726D6C` darker course | Weight at the foot of the building and a clear shape around the opening |
| Limewash and oak | `#DBCAAB` plaster, `#54332B` timber, `#39242A` deep framing | Broad pale bays between beams, small marks at the joints |
| Window | `#3E5D51` shutter, `#5E5D65` upper glass, `#D7954C` warm glass | A cool frame around the local light |
| Paving | `#827D78` worn flag, `#625F67` slate | Whole slabs leading the eye to the steps, even after rain |

## Where the wood ends and the flowers begin

[![Geraniums growing over the rim of the timber box below the lit panes](art/geraniums.webp)](art/geraniums.webp)

**Walk past the object and watch what separates.** The sill sticks out
from the wall. The front board hides the soil, then you see over it.
Give both edges real depth. A geranium stem built from the same cubes
would be as thick as the board. Paint the stem and let its leaves cross
the edge. Keep the dark line beneath the box.

Try the same test on other props. A sign needs a thick board and a
bracket. Paint the lettering on the board. A torn notice can lie flat
against the wall until a corner lifts away. That corner earns a small
cutout of its own. Check what remains if the wall comes down.

[![Spikes of lavender, red geraniums and patches of calendula beside the solid pumpkins](art/kitchen-garden.webp)](art/kitchen-garden.webp)

**Plant in groups.** Give lavender a tall, narrow stroke. Hold the red
geranium heads lower and save the old gold for a few gaps. Leave earth
between clumps. Keep the pumpkins solid enough to see one shoulder
pass in front of the next.

[Watch the turn between the beds](art/garden-turn.mp4). Follow a single
red head as the camera passes it. The [flower cutouts](../src/Chaos/Voxels/ChaosCottageFlowers.cs)
stay planted in the top soil cubes. A narrow side and a small top keep
the main flower visible as the wider spray turns edge on. Both faces
take light from the sky. A solid layer of green cubes underneath gave
the window box a second straight rim, so the leaves meet the soil directly.
These flowers are scenery. Something the player can pick needs its own
interaction and persistent state.

## Ivy on stone

| The corner by the woodpile | The turret |
| --- | --- |
| [![An ivy shoot turns past the shutter onto the gable](art/ivy-corner.webp)](art/ivy-corner.webp) | [![Uneven patches of ivy beside a clear arched window](art/ivy-turret.webp)](art/ivy-turret.webp) |

**Give a climber a route.** Follow the old stem up from the damp foot
of the wall. It turns at a projecting block, splits under the sill and
sends a thin shoot around the corner. Leave enough stem bare for the
eye to follow it. Let one side of the arch grow heavy. Keep the glass
clear and leave stretches of bare stone where the courses can be read.

Use broad, dark leaves in overlapping groups. A handful of new leaves
can show a pale fold against the shutter. Check the sunny face of the
house too. If every vein catches the light, the whole plant can turn
chalky against the stone.

[Watch the turn past the woodpile and around the turret](art/ivy-turn.mp4).
The shoot above the woodpile comes into view as the leaves beside the
shutter turn edge on. The [ivy study](../src/Chaos/Voxels/ChaosCottageIvy.cs)
uses thin painted stems and angled leaf cutouts. It samples the finished
voxel walls when the cottage is built. The plant is scenery fixed to that
shape. A wall that can lose stones during play will also need to shed
unsupported growth.

## Inside the mapmaker’s cottage

[Orchard Cross](orchard-interiors.md) brings the whole family together.
Keep the fire and the hand-height rail around the walls as common points.
Let the work decide the rest. A high drying rack changes the space above a
desk, a throwing wheel leaves the middle of the room open, and books turn
the back of a partition into a place to sit.

The mill appears as a painting over the fire and as a model on the survey
table. Paint the river and the far bank on the flat panel. On the table,
give the bridge a shadow and turn the wheel in front of the mill. Reserve
the smallest cubes for that model. Both should reward a closer look.

Use the [six cottage examples](building-editor.md#six-homes-in-the-clearing)
to test the same choices across a settlement. Compare the mapmaker and
field office first. Their walls move, but the candle, ink and river chart
still belong together. Then try the potter. Take away the turret and
textiles and see whether the roof, recesses and firelight still carry the room.

| Bare boards | Rug and curtains |
| --- | --- |
| [![Firelight and two patches of sun on the boards beside a writing table](art/mapmakers-plain.webp)](art/mapmakers-plain.webp) | [![An indigo rug and gathered rust curtains pick up the colours of the books](art/mapmakers-room.webp)](art/mapmakers-room.webp) |

Start with [the empty room](art/cottage-shell.webp). From the open door
you should see what someone was doing when they stepped outside. Here a
pen stands in an ink bottle beside a river chart. Let the window light
find the work surface. Give the eye a second place to rest by the fire.
Leave a clear walk between them.

**Decide by the view from the side.** Keep the book thick enough to
cast a shadow over the one below. Paint the page edges and the gold on
its spine. Walk round the desk and look down into the mouth of the
bottle. That little ellipse earns its depth. The feather can turn almost
edge on while the nib stays in the ink.

[![A turned ink bottle, quill, stitched books, folded river chart and candlestick seen from the chair](art/mapmakers-desk.webp)](art/mapmakers-desk.webp)

| What the player sees | What carries it in this study |
| --- | --- |
| Beams, hearth, table, chair, settle and cabinets | [6.25 cm cubes](../src/Chaos/Voxels/ChaosCottageRoom.cs). The big pieces also stop a walker. Keep the swing of the door and a route to the window clear. |
| Candle, brass holder, ink bottle and pottery on the counter | [1.56 cm cubes](../src/Chaos/Voxels/ChaosCottageDetails.cs) for small volumes seen from above and from both sides. Reserve that pitch for objects that benefit from it. |
| Map, rug, painting, book covers and page edges | Painted surfaces. Lay them against solid support. Lift the near edge of the paper just enough to catch the light. |
| Quill, drying herbs, pans, plates and high shelf jars | Cutouts attached to the worktop or wall. Recess a flat profile on a shelf. Angle a second spray out from a bunch of herbs to break the silhouette. |
| Fire | Keep the hearth, grate, coals and logs solid. Overlap two [animated flame cutouts](../content/shaders/hearth.wgsl) down among the logs. |

**Keep the rug and curtains in the mapmaker’s cottage.** Patch chose
the textile version for the warmth of a room someone lives in. From the
door, the beams, hearth and table still define the space. Up close,
the fringe on the boards and the folds at the window suggest how the
wool and linen feel. Let the rug carry most of the colour, echo it in a
quieter stripe at the windows and keep the plaster plain.

The bare boards are a useful reference for a more sparsely furnished
household. The chart is decorative and the small props have no inventory
or use actions.

[Move from the threshold to the map and turn towards the fire](art/mapmakers-room.mp4).
For the [view with the carbine](art/mapmakers-player.webp), choose **~ → Studies → Door latch**
to stand at the latch, **E** to work it and **W** once the opening is
clear. Back out with **S**. Check that the room still reads with a hand
and weapon in the foreground.

The [room shader](../content/shaders/cottage-room.wgsl) shares the window
light and warm reflections across the cubes and the printed surfaces.
Edit the [atlas source](../scripts/atelier/room.mjs) and run
`node scripts/atelier/room.mjs` with the same dependencies as the
foliage study. Revisit the whole room with
`chaos.view -1918.61 78.61 2.32 -132 -10` and the chart with
`chaos.view -1920.15 79.7 2.18 157 -38`.

## Review at walking height

[![Rain softens the woodland behind the cottage while the window and path remain visible](art/cottage-rain.webp)](art/cottage-rain.webp)

*Check the wet flags against the grass and follow the trees back into
the weather. The view should still tell you where to take shelter.*

Use the same camera, weather and post setting for each pair of captures.
The party has its own exposure range and treatment of greens. Judge
the difference within each view. Start at 1280 × 720 and keep a short
normal-speed turn or walk with the stills.

| View | Look for |
| --- | --- |
| **~ → World → Cottage path** on the path | The route to the door reads through the grass. The roof stays distinct from the trees behind it. |
| Through the garden gate | The plants stay put as you turn. Look down for a flower collapsing to a line or a leaf poking through a board. |
| **~ → Studies → Cottage party** with the party | The coats, faces and carbine hold attention. The turf leaves space around the feet. |
| **~ → World → Vegetation** in either view | Compare painted grass and trees with Dagger grass and hybrid trees. Let the crowns finish loading. Use **Trees** or **Grass** to vary one at a time. |
| **World → Weather** through mist and rain | The far tree line recedes. A wet stone catches light while the field keeps its colour. |
| Walk towards a sunlit edge, turn and retrace the route | Tall clumps settle into the colour of the ground at distance. Painted marks stay with their surfaces. |

For the seed 7 woodland frames above use `chaos.weather fine`,
`chaos.grass painted` and `chaos.trees painted`, then
`chaos.view -1908 75 1.7 123 12` for the oaks or
`chaos.view 2607 -827 1.7 109 8` for the pine. These are starting views
for a walk. The light and weather can change while you look.

For the roof, use `chaos.view -1925 70 6 157 -8`. For the window, use
`chaos.view -1923.6 74.9 1.7 153 9`. Return to the path with **~ → World → Cottage path**, then
walk to the porch and turn past the well. Watch for a bright seam that
walks across the tower or a row of tiles that sparkles more than the
glass. Try **~ → Studies → Door latch** and **E** to check the hand against the working door.

See the window box at `chaos.view -1922.65 75.5 1.7 161 -14`. Start the
garden turn at `chaos.view -1919 73.6 1.7 85 -25` and look down at the
bed from `chaos.view -1916.7 72.9 1.7 151 -48`.

Look along the ivy at `chaos.view -1924.75 76.1 1.7 127 -2`, then face
the turret at `chaos.view -1917.1 73.55 1.7 173 9`. For direct sun on
the rear wall try `chaos.view -1916.4 85.4 1.7 -15 1`.
