# Winter Porte from the doorway

Start by deciding where someone coming in off the street would stop.
Can they see the person they came to speak to? Is there room to set down
a trunk? Should the next person through the door see what happens beyond
the first turn?

## Down by the ferry

Use `chaos.goto porte-quay`. Look inland and walk from right to left.
Aim at a door and press **E**. The [quay guide](town-blocks.md#through-the-customs-house)
also covers breaking through the back wall.

| Room | From inside |
| --- | --- |
| **Merchant’s house.** Offer tea near the entrance. A pair of timber bays frames the view through to a daybed. Draw the curtains close around the bed so there is still a private corner in a single hall. | [![Curtained alcove beyond the reception rug](art/porte-rooms/yali.jpg)](art/porte-rooms/yali.jpg) |
| **Customs.** Catch arrivals at the short arm of the counter. The clerk can pass papers through the grille while a trunk is opened for inspection at the other end. Keep the way past the stove clear. | [![A seal and papers on the inspection counter](art/porte-rooms/customs.jpg)](art/porte-rooms/customs.jpg) |
| **Packet station.** Leave a straight aisle for luggage between facing benches. Hang the clock where the queue divides between three ticket windows. Leave a way around the end for the purser. | [![Suspended clock and three ticket windows](art/porte-rooms/packet.jpg)](art/porte-rooms/packet.jpg) |
| **Timber baths.** Leave the linen by the door. Duckboards lead past the tiled plunge towards a folding screen and a dry bench. Give the wet side a pale floor so the change of surface is legible from the entrance. | [![Taps, plunge, duckboards and screen](art/porte-rooms/baths.jpg)](art/porte-rooms/baths.jpg) |

## Up the High Steps

Use `chaos.goto porte` for the land gate. Follow the main street downhill.

| Room | From inside |
| --- | --- |
| **Coffee house.** Let the long bar lead into little groups of low seats. Leave a serving passage between the brass pots and the tables. | [![Low tea table and patterned cushions opposite a bar](art/porte-rooms/coffee.jpg)](art/porte-rooms/coffee.jpg) |
| **Mercer.** A length of cloth determines the table. Leave enough space to walk its full length and step back to compare the hanging samples. | [![Folded cloth on a long measuring table](art/porte-rooms/mercer.jpg)](art/porte-rooms/mercer.jpg) |
| **Chandler.** Start at the hot end with the wax pan. Follow the hanging pairs of tapers to the drying rail and leave a clear strip of counter for wrapping the finished bundles. | [![Dipping rack and wax pan beside the open fire](art/porte-rooms/chandler.jpg)](art/porte-rooms/chandler.jpg) |

## Keeping the plans playable

These are seed 7 views in the valley. The clock and textile edges were
adjusted slightly after capture. The fixtures tell the story of the trade.
The plunge is painted voxels and the ticket windows have no sales interaction.

The [plans](../src/Chaos/Voxels/PorteRoom.cs) share a sill, window rhythm
and chimney. Keep the door swing clear and the model origin fixed for saved
edits. The [standing positions](../src/Chaos/Voxels/ChaosCottageProof.cs)
belong on reachable floor beside the furniture. Check the bare voxel plan
first, then add [fabric and small fittings](../src/Chaos/Voxels/ChaosCottageDetails.cs)
where the supporting surface can carry them.
