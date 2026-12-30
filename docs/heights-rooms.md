# Inside the Painted Heights

On seed 7, travel with `chaos.goto heights` and press **E** near a door.
Follow the stairs from the cacao awnings to the dye house and rain court
on opposite sides of the square. Finish under the semaphore. These four
ground floors open in the valley. The upper rooms are scenery.

See the [Painted Heights wardrobe](heights-wardrobe.md) for the same
rooms with their tradespeople beside the counters.

| Trade | From the front | Past the stone piers | Detail |
| --- | --- | --- | --- |
| **Cacao exchange.** Keep a clear circuit from the beam balance to the sunlit trays. A second opening beside the scale leads to the baled goods. | [![Weighing counter](art/heights-rooms/weigh.jpg)](art/heights-rooms/weigh.jpg) | [![Cacao drying beneath the opening](art/heights-rooms/trays.jpg)](art/heights-rooms/trays.jpg) | [![Tied bales and second passage](art/heights-rooms/bales.jpg)](art/heights-rooms/bales.jpg) |
| **Rain court.** Three shallow treads put the shutoff wheel within reach. The keeper can see the basin from the dry gallery. Look up from the foot of the pipe to see the sky. | [![Pipe and inspection steps](art/heights-rooms/rain.jpg)](art/heights-rooms/rain.jpg) | [![Measuring bench in the gallery](art/heights-rooms/gallery.jpg)](art/heights-rooms/gallery.jpg) | [![Sky between the walls of the collector](art/heights-rooms/sky.jpg)](art/heights-rooms/sky.jpg) |
| **Dye works.** The folded samples face the street. Compare them through the long opening with cloth hung above the vats in a two-storey shaft. Repeat the diamonds from the balcony. | [![Rug and samples](art/heights-rooms/cloth.jpg)](art/heights-rooms/cloth.jpg) | [![Drying lengths](art/heights-rooms/dye.jpg)](art/heights-rooms/dye.jpg) | [![The vats from the far end](art/heights-rooms/vats.jpg)](art/heights-rooms/vats.jpg) |
| **Signal house.** Carry the map on the thick spine under the mast. Follow the rods above the chart into the relay room, with the dispatch desk beside the window. | [![Route chart and doorway](art/heights-rooms/chart.jpg)](art/heights-rooms/chart.jpg) | [![Drums and levers](art/heights-rooms/relay.jpg)](art/heights-rooms/relay.jpg) | [![Dispatch desk](art/heights-rooms/desk.jpg)](art/heights-rooms/desk.jpg) |

## Drawing and walking

The [partitions](../src/Chaos/Buildings/CottageRules.cs) are eight
architectural cells thick, or 50 cm. Leave the centre of each opening
clear above a standing head. Keep a continuous level path from the street
to both rooms. The inspection walk rises 37.5 cm beside that route.

The [courts](../src/Chaos/Voxels/HeightsInterior.cs) cut through the joists
and roof. Their stone linings meet the roof finish above the catchment
waterline or clear of the drying shade and vents. Retain the solid roof
beneath the signal mast. Use the [matching roof and trade](building-editor.md#climb-the-painted-heights)
in Studio to see the full plan. The smaller plan keeps the shop equipment
on a single worktable.

The house, stairs and partitions share the editable voxel grid. The basin,
dye, scales and indoor mechanisms are scenic. The outside semaphore
continues its display cycle independently.

## Repeat the views

With fine weather and the weapon hidden, wait for `chaos.porte.status`
to report `FineReady` after travelling. These are the seed 7 views above,
grouped by sun position.

```text
chaos.sun 210 40
chaos.view 1741.531 372.469 1.67 243 -7
chaos.view 1740.406 376.531 1.67 55 -12
chaos.view 1769.844 400.719 1.67 322 -4
chaos.view 1747.281 440.844 1.67 129 -7
chaos.view 1750.281 443.344 1.67 33 -9

chaos.sun 134 66
chaos.view 1740.906 376.469 1.67 299 -10
chaos.view 1771.344 397.094 1.67 257 -8
chaos.view 1719.344 413.094 1.67 125 -7
chaos.view 1719.281 415.531 1.67 108 -7
chaos.view 1723.656 415.531 1.67 243 -9
chaos.view 1746.969 442.031 1.67 149 -9

chaos.sun 74 59
chaos.view 1770.219 399.594 1.67 301 38
```
