---
id: register-works
title: Inside the Green Register
type: reference
status: active
topic: places
summary: The engine hall, drainage station, winding house and exchange, with positions for their operators.
related: [green-register, second-shift]
---

# Inside the Green Register

See [the Green Register](../wiki/factions/green-register.md) for the
proposed terms of municipal service and what they mean for the dead.

A shift can change without the building changing. The masonry carries
the machines. The town will supply the people who work them, including
the dead. Look through the first pane from the street and the second
from the clerk’s side. From both sides the floor between them should
be visible.

[![Looking down the pressure mains](art/green-register/lane.jpg)](art/green-register/lane.jpg)

Use `chaos.goto necromancers` on seed 7. The drainage station is on the
west side of the approach. The long hall stands southwest of the square.
The winding house stands under two high sheaves and the exchange under
the three runs of wire. Press **E** within reach of a door.

[Watch the engine hall from the street and inside](art/green-register/shift.mp4).
Each view covers four seconds of game time, captured at 15 frames per
second. The outside and inside takes start at different points in the cycle.

| Works | From the street | Operating aisle | Service room |
| --- | --- | --- | --- |
| **Main engine hall** · The long beam spans four flywheels. Eight operator positions share a continuous aisle, with the pressure gallery on the far side of the glass. | [![Engine hall](art/green-register/hall.jpg)](art/green-register/hall.jpg) | [![Four drives](art/green-register/drives.jpg)](art/green-register/drives.jpg) | [![Pressure gallery](art/green-register/gallery.jpg)](art/green-register/gallery.jpg) |
| **Drainage station** · The opposite strokes of two cranks rock one beam. Trace the mains past the end windows to the shutoffs. | [![Pumping station](art/green-register/pump.jpg)](art/green-register/pump.jpg) | [![Crank at the rail](art/green-register/crank.jpg)](art/green-register/crank.jpg) | [![Pressure gauges](art/green-register/gauges.jpg)](art/green-register/gauges.jpg) |
| **Bonded lift** · The winding wheel and brake face the aisle. The cargo rises as the counterweight falls. Leave the store behind the glazed divider. | [![Glazed lift](art/green-register/lift.jpg)](art/green-register/lift.jpg) | [![Winder](art/green-register/winder.jpg)](art/green-register/winder.jpg) | [![Bonded stock](art/green-register/store.jpg)](art/green-register/store.jpg) |
| **Telegraph exchange** · Four distributor wheels turn behind the keys. The clerks see the operating floor from the relay desk. | [![Exchange](art/green-register/exchange.jpg)](art/green-register/exchange.jpg) | [![Distributors](art/green-register/keys.jpg)](art/green-register/keys.jpg) | [![Switchboard](art/green-register/relay.jpg)](art/green-register/relay.jpg) |

See the [living staff and Works Reserve](register-wardrobe.md) in the
aisle. The inspector's counter, the pressure telltales and the glass
on a fitter's cap share the green of the contacts on the machinery.
Use `chaos.shift all floor` to see the [second shift](second-shift.md)
turn the winding keys. Use `chaos.ivar off` to clear the aisle.

## For the inhabitants pass

The [building metadata](../src/Chaos/Voxels/ChaosCottageProof.cs) marks
two places per bay on clear floor. Select `goodFor=work` and
`forWhom=operator`. The IDs are `bay_0_left`, `bay_0_right` and so on,
local to the plot. Transform them with the house. The positions face
local north towards the glass. Between them and the service-room divider
keep the path clear for someone walking behind the shift.

These are unassigned positions. The [machinery](../src/Chaos/Voxels/ShiftMotion.cs)
currently cycles without labour or power. The [fixed structure](../src/Chaos/Voxels/ChaosMunicipalWorks.cs),
windows, rails and [service fittings](../src/Chaos/Voxels/MunicipalRoom.cs)
use the destructible house grid. Moving parts remain scenic. Breaking a
bearing does not yet stop the machines.

## Repeat the film

In the valley use a fresh seed 7 game and wait for `chaos.porte.status`
to report `FineReady`. The last two commands visit the outside and inside
camera positions.

```text
chaos.goto necromancers
chaos.gun false
chaos.weather fine
chaos.sun 43 42
chaos.view -243.031 848.688 1.67 174 8
chaos.view -243.531 858.563 1.67 62 -1
```

The separate [Night shift study](building-editor.md#visit-the-necromancer-works)
retains the three smaller façades for comparison. The main engine hall
has its own Studio entry, `home/pumphall`.
