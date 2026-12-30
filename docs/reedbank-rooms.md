# Reedbank through two rooms

Use `chaos.goto still_current` and try **E** at the door. The water
office stands under the tank on the Water Board block. At the other
three shops look for the pouring kettle, the suspended mail rail and
the moving shuttle. The interior openings are always open. The equipment
inside is scenery.

The [Still Current wardrobe](current-wardrobe.md) brings the four trades
into these rooms. Look through the moon gate past the tea proprietor,
then compare the postmaster's hand seal to the carrier's letter lift.

| Shop | From the public side | Beyond the partition |
| --- | --- | --- |
| **Willow tea house** · Set the print between two windows on the centreline of the moon gate. Leave a clear walk between the low tables. | [![Tea tins and a round opening](art/reedbank-rooms/tea.jpg)](art/reedbank-rooms/tea.jpg) | [![Afternoon light on the bench cushions](art/reedbank-rooms/willow.jpg)](art/reedbank-rooms/willow.jpg) |
| **Letter house** · Pass parcels across a deep sill. Put the sorting table behind it, with a separate opening at the stove end for the carrier. | [![Abacus and parcels at the hatch](art/reedbank-rooms/counter.jpg)](art/reedbank-rooms/counter.jpg) | [![Behind the hatch looking towards the pigeonholes](art/reedbank-rooms/sorting.jpg)](art/reedbank-rooms/sorting.jpg) |
| **Indigo weaving room** · Stand the partition lengthwise. Show a few threads through an open lattice before the turn towards the loom. | [![Folded silk and hanging lengths](art/reedbank-rooms/samples.jpg)](art/reedbank-rooms/samples.jpg) | [![The warp, batten and patterned cloth](art/reedbank-rooms/loom.jpg)](art/reedbank-rooms/loom.jpg) |
| **Water office** · Keep the ledgers on dry boards. Glaze the partition so the keeper can read the levels from the desk. Change to slate under the pipes. | [![The gauge bank behind glass](art/reedbank-rooms/office.jpg)](art/reedbank-rooms/office.jpg) | [![Measuring scales and sample bottles](art/reedbank-rooms/gauges.jpg)](art/reedbank-rooms/gauges.jpg) |

## In Studio

The [shop plans](../src/Chaos/Buildings/CottageRules.cs) measure extra
bays east and rear from the standard shell. The tea merchant needs at
least one of each, the weaver two of each. The postmaster needs three
rear bays and the waterkeeper one. Try changing the household on the
silk shop to tea merchant, then reducing both bay counts to zero to
see the compact version.

The [partition](../src/Chaos/Voxels/CanalRoom.cs) takes four cells of
depth. Keep the street door, the model origin and the window reveals
fixed. The public space retains the room ID `hall`. The second space
uses `inner`. Check the route from the street to the standing positions
on both sides and the width of the opening at floor and shoulder level.
The latch study uses obstacle boxes. In the valley the solid cells
themselves stop the player and can be damaged.

## Repeat the views

On seed 7 use `chaos.goto still_current`, `chaos.weather fine`,
`chaos.sun 102 46` and `chaos.gun false`. Wait for `chaos.porte.status`
to report `FineReady`, then try these pairs in table order.

```text
chaos.view -1714.938 401.219 1.67 87 -9
chaos.view -1712.250 398.906 1.67 154 -9

chaos.view -1755.406 386.281 1.67 283 -5
chaos.view -1758.781 383.344 1.67 181 -6

chaos.view -1784.406 385.719 1.67 326 -7
chaos.view -1788.594 386.094 1.67 16 -8

chaos.view -1750.406 429.594 1.67 70 -6
chaos.view -1747.781 428.469 1.67 141 -11
```
