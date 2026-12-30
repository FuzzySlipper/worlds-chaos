# The weavers of Wind Road

Use `chaos.goto long_caravan` on seed 7. Four of the five buildings here
open with **E**. The separate [camp study](building-editor.md#visit-the-long-caravan)
has one active door. [Watch the four interiors in motion](art/wind-rooms/road.mp4).

Each household carries a design across the valley. The silk merchant sells
all four. Keep the space between the crown posts open to the rafters.
The things that travel together divide the room into places for meeting,
working and sleeping.

See [the Wind Road wardrobe](caravan-wardrobe.md) for what goes on the
road with each household. Compare the swifts on the silk merchant's
travelling bag with the two on the hanging inside the yard.

## Hall of the Winds

Two house wagons cross a pass at the end of the day. Below them the route
keeper has spread out a chart on a round, brass-bound table. Use the red
of the roof again in the carpet, with a dark outline where one meets the
other. Follow the plaited bands up the two posts to the lantern ring.

| From the door | Map table | Under the crown |
| --- | --- | --- |
| [![The red hall](art/wind-rooms/council.jpg)](art/wind-rooms/council.jpg) | [![Low table and chart](art/wind-rooms/route.jpg)](art/wind-rooms/route.jpg) | [![Woven bands under the roof wheel](art/wind-rooms/crown.jpg)](art/wind-rooms/crown.jpg) |

## Silk yard

Two swifts fly in opposite directions across a blue-green field. Echo
their split tails in the chevrons over the cutting table. Let visitors
step back from the bolts to see the entire design. Keep a row of cloth
samples clear of the tall spars that carry the saddle roof.

| From the door | The cutting table | The merchant’s hanging |
| --- | --- | --- |
| [![Indigo lining and rolled silks](art/wind-rooms/silk.jpg)](art/wind-rooms/silk.jpg) | [![Hanging samples and folded bolts](art/wind-rooms/samples.jpg)](art/wind-rooms/samples.jpg) | [![Swifts, tassels and the upper berth](art/wind-rooms/swifts.jpg)](art/wind-rooms/swifts.jpg) |

## Wheelwright’s ger

Start with the twelve spokes of the wheel on the stand. Put the same
spokes and red pins in the cloth over the tool chest. A narrow indigo
runner leaves bare boards between the workbench and the truing stand.
The upper resting ledge has a woven edge and a grip within reach.

| From the bench | Truing stand | Sleeping ledges |
| --- | --- | --- |
| [![New ash spokes and the workshop](art/wind-rooms/wheelwright.jpg)](art/wind-rooms/wheelwright.jpg) | [![The wheel and its woven counterpart](art/wind-rooms/wheel.jpg)](art/wind-rooms/wheel.jpg) | [![Two blankets and a hanging grip](art/wind-rooms/ledges.jpg)](art/wind-rooms/ledges.jpg) |

## Sail mill

Three ears of grain grow against a plum disc. Bring a strip of the same
fringed cloth around the hopper. Stand where you can see the sacks
beside the turning runner stone. The sails take eighteen seconds to
turn once. The runner turns six times in that interval.

| From the door | Millstones | Grain hanging |
| --- | --- | --- |
| [![Grain measure, sacks and mill](art/wind-rooms/mill.jpg)](art/wind-rooms/mill.jpg) | [![Timber hopper and stone](art/wind-rooms/hopper.jpg)](art/wind-rooms/hopper.jpg) | [![The miller’s hanging](art/wind-rooms/grain.jpg)](art/wind-rooms/grain.jpg) |

## Making another set

The [loom script](../scripts/atelier/caravan-loom.mjs) draws four invented
motifs, their rugs, borders and cushion faces. Regenerate the entire
[room sheet](../content/textures/cottage-room.png) with
`node scripts/atelier/room.mjs`. The original paintings and eight hearth
frames occupy the left 512 pixels. Each half has its own palette before
the two are joined.

Use [cloth faces](../src/Chaos/Voxels/WindRoadCloth.cs) for thin work.
Follow the fold around a ledge and give each hanging a little slack and
a free fringe. The [posts, racks, workbenches and chests](../src/Chaos/Voxels/WindRoadInterior.cs)
are solid. Keep the [moving parts](../src/Chaos/Voxels/CaravanMotion.cs)
separate and pick an actual supporting cell for each pivot. The motion
is scenic. It produces no grain or trade and assumes no resident species.

For the four film views set fine weather and wait for the district
to report `FineReady`.

```text
chaos.gun false
chaos.sun 97 28
chaos.view -455.781 -1646.313 1.67 157 -10
chaos.view -434.719 -1662.063 1.67 17 -3
chaos.view -488.781 -1660.250 1.67 312 -5
chaos.view -422.906 -1645.250 1.67 121 -10
```
