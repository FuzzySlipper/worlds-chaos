# Inside the Court of Hours

Start a seed 7 game and use `chaos.goto celestial`. Approach a door and
press **E**. The three furnished ground floors are in the [valley](valley-districts.md).
The towers above them remain exterior studies.

[Watch the passing star, the turning leaf and the suspended flame](art/hours-rooms/instruments.mp4).
Each view lasts four seconds of game time. The rings take sixteen seconds
to come home, the book six and the fire four.

## Tower of the Wandering Star

Use `chaos.dress celestial 18 oskar` to compare the [astronomer's
working dial](hours-wardrobe.md#the-moving-jewel) with the rings in
the room. Use `chaos.ivar off` to clear the fitting.

The chart room and the instrument share a sightline from the street.
The two hemispheres on the desk let the astronomer compare a drawing
with the star turning above the dial. Keep the lower centre of the
arch open. Turn the gaze upwards with the stepped gold ribs of the vault.

[![Through the cobalt arch](art/hours-rooms/portico.jpg)](art/hours-rooms/portico.jpg)

| Chart room | Meridian chamber | Vault |
| --- | --- | --- |
| [![Two star charts at the writing table](art/hours-rooms/chart.jpg)](art/hours-rooms/chart.jpg) | [![The instrument above its divided base](art/hours-rooms/meridian.jpg)](art/hours-rooms/meridian.jpg) | [![Inlaid stars overhead](art/hours-rooms/vault.jpg)](art/hours-rooms/vault.jpg) |

## House of Listening

Leave space for the host to pour tea and for listeners to sit against
two walls. Let visitors glimpse the lectern through a side arch. There
is only one book open in the whole library. An illuminated page turns
back and forth between miniature paintings. Its marks are invented.

[![The opening from the salon](art/hours-rooms/arch.jpg)](art/hours-rooms/arch.jpg)

| Listening salon | Library | Illuminated leaf |
| --- | --- | --- |
| [![Tea service, rugs and cushions](art/hours-rooms/salon.jpg)](art/hours-rooms/salon.jpg) | [![Shelves beneath a shallow vault](art/hours-rooms/library.jpg)](art/hours-rooms/library.jpg) | [![A page rises from the gold-banded rest](art/hours-rooms/leaf.jpg)](art/hours-rooms/leaf.jpg) |

## Pavilion of the Last Ember

The twin openings separate the lampmaker’s samples from the central
flame. The three footed lamps put the colours of the workshop at eye
height. Around the bowl the same garnet, turquoise and gold rise to a
canopy carried by four slender columns.

[![The two garnet arches](art/hours-rooms/twins.jpg)](art/hours-rooms/twins.jpg)

| Flame bowl | Lamp collection | Canopy |
| --- | --- | --- |
| [![Six lights circling the flame](art/hours-rooms/bowl.jpg)](art/hours-rooms/bowl.jpg) | [![Turned lamp bodies in three niches](art/hours-rooms/lamps.jpg)](art/hours-rooms/lamps.jpg) | [![The stepped cupola above the bowl](art/hours-rooms/dome.jpg)](art/hours-rooms/dome.jpg) |

## Authoring and damage

Use the [Court section of Cottage rules](building-editor.md#visit-the-court-of-hours)
for trade and bay requirements. The [rooms](../src/Chaos/Voxels/CourtInterior.cs)
use the 6.25 cm grid for the arches, pierced screens, inlaid floor, shelves
and seats. Use the finer meshes and prints for small marks. The pages
use one eighth of the architecture pitch. The [motion](../src/Chaos/Voxels/CourtMotion.cs)
shares the roof clock. The book, dial, bowl and each lamp name their
own supporting cell. A missing cell hides its linked pieces, including
after a reload. The warm colour on surrounding surfaces is a painted
material effect. It persists after damage. These are visual enchantments
with no spells, dialogue or resident schedules attached.

To repeat the three film shots after the district reports `FineReady`,
use the commands below in order.

```text
chaos.gun false
chaos.weather fine
chaos.sun 275 27
chaos.view -1700.594 -2013.813 1.67 195 10
chaos.view -1709.875 -2057.281 1.67 158 -14
chaos.sun 36 34
chaos.view -1678.719 -2032.125 1.67 98 5
```
