# On shift in Railway Cut

Use `chaos.goto utilitarian` on seed 7. The station and bonded warehouse
face one another across Station Yard. Look west for the sawtooth roof
of Northlight Works and east for the porters’ lodgings in Freight Siding.
Open each door with **E**.

[Watch the four mechanisms and hear the station sounder](art/railway-rooms/shift.mp4).
The clip pairs held-step captures with a separate recording of the same
call from the valley, aligned to the first closing stroke. The station
is the only one of these rooms with new audio.

## Station house

A traveller can read the board, see the clock through the doorway and
hear the sounder from [the bench](art/railway-rooms/waiting.jpg). Walk through the partition and turn
right for the brass lever, twin copper coils and blue glass insulators.
Keep the smallest details at desk height. The upright lettering and
coloured boards should still read from the street door.

| Waiting room | Ticket counter | Sorting pigeonholes | Sounder |
| --- | --- | --- | --- |
| [![Enamel departure board](art/railway-rooms/station.jpg)](art/railway-rooms/station.jpg) | [![Bench and ticket grille](art/railway-rooms/tickets.jpg)](art/railway-rooms/tickets.jpg) | [![Clock above the mail](art/railway-rooms/mail.jpg)](art/railway-rooms/mail.jpg) | [![The brass arm and its stop](art/railway-rooms/wire.jpg)](art/railway-rooms/wire.jpg) |

The line repeats **CUT 7** in Morse. A dot lasts eight steps at 60 Hz.
The two stops make distinct impacts, then the room goes quiet for about
three seconds after the number. The [arm](../src/Chaos/Voxels/RailwayMotion.cs)
and the [valley audio](../src/Chaos/Voxels/StationSounder.cs) sample the same
switch. The sound carries up to ten metres. A listener returning to the
office hears the next change. The clock and departure times are painted.

## Northlight Works

A glass partition separates the tool office from the machine. The drawing
on the desk shows how the crank drives the slide. Let the eye follow the
pin through a complete turn and down to the brass stock between the guides.
The die just meets the work at the bottom of its stroke.

| Window bays | Press | Drawing board | Tool drawers |
| --- | --- | --- | --- |
| [![Light on the frame](art/railway-rooms/floor.jpg)](art/railway-rooms/floor.jpg) | [![Crank and slide](art/railway-rooms/press.jpg)](art/railway-rooms/press.jpg) | [![Two sections of the press](art/railway-rooms/drawing.jpg)](art/railway-rooms/drawing.jpg) | [![Fittings under the works plate](art/railway-rooms/tools.jpg)](art/railway-rooms/tools.jpg) |

## Bonded warehouse

The receiving desk sits just inside the door. Carry the cargo through
the wide brick opening. The Northbank lot numbers face the aisle and
light from the second row of windows falls on both pans. The beam rocks
and settles with the pans hanging vertically throughout.

| Receiving desk | Weigh house | Beam | Iron weight |
| --- | --- | --- | --- |
| [![Ledger by the window](art/railway-rooms/receiving.jpg)](art/railway-rooms/receiving.jpg) | [![Goods in bond](art/railway-rooms/bond.jpg)](art/railway-rooms/bond.jpg) | [![Parcel on a brass pan](art/railway-rooms/scales.jpg)](art/railway-rooms/scales.jpg) | [![Ring handle and marked lots](art/railway-rooms/weight.jpg)](art/railway-rooms/weight.jpg) |

## Porters’ lodgings

Use the same red, green and cream as the signs outside. Here the red is
in the curtains, the checks on the blankets and a faded print of the
viaduct. The last machine of the day is a kettle. Its lid lifts a little
as it comes to the boil.

| By the stove | Kettle | Letter home | Behind the partition |
| --- | --- | --- | --- |
| [![The mess and the sleeping room](art/railway-rooms/stove.jpg)](art/railway-rooms/stove.jpg) | [![Copper kettle and railway print](art/railway-rooms/kettle.jpg)](art/railway-rooms/kettle.jpg) | [![A letter and a cup](art/railway-rooms/mess.jpg)](art/railway-rooms/mess.jpg) | [![Checked wool and a vase of flowers](art/railway-rooms/beds.jpg)](art/railway-rooms/beds.jpg) |

## Revisit the rooms

The [four household pairings](building-editor.md#compare-the-utilitarian-houses)
control the interior plans. The mechanisms are animated scenery. Removing
a mounting cell takes its fitting out of the scene, including after reload.
There is no passenger timetable, freight transaction or industrial output
attached to the animations.

Use `chaos.gun false`, `chaos.weather fine` and `chaos.sun 111 33` in the
district. For the kettle use `chaos.sun 155 43`.

| View | Command |
| --- | --- |
| Waiting room | `chaos.view 2843.906 432.969 1.67 270 -2` |
| Sounder | `chaos.view 2840.969 431.594 1.67 282 -18` |
| Press | `chaos.view 2813.969 434 1.67 334 7` |
| Scales | `chaos.view 2858.438 449.594 1.67 70 1` |
| Kettle | `chaos.view 2888.719 434.438 1.67 53 -5` |
