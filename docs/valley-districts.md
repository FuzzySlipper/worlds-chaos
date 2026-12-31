---
id: valley-districts
title: Nine districts in the valley
type: reference
status: active
topic: places
summary: Seed 7 travel, street and room views, site selection and physical damage across all nine districts.
related: [factions, orchard-cross, grain-road]
---

# Nine districts in the valley

See [Factions of the valley](../wiki/factions/overview.md) for the working
relationships between a town, its builders and whoever holds the gate.

On seed 7, **~ → World → Travel** offers a district for each architectural
set. Use **E** while looking at a door from within 2.5 m. The first
arrivals take a few seconds to draw. `chaos.districts` lists the
coordinates, floors and approach lengths for the current world.
`chaos.porte.status` reports the active district.

These are first districts, with a mix of closed buildings and furnished
interiors. Seed 7 has 110 buildings, 39 of them playable. Each row
below pairs a view from the valley with a room reached through its door.
The names are working names. Winter Porte now has 20 named parahuman
residents on `RustyWorlds.Towns` (`~ → Winter Porte`, `chaos.porte.town`,
`chaos.porte.people`, `chaos.porte.hour`); the other eight districts do not
claim political territories or have resident populations of their own yet.
Use `chaos.walk <district> [startBackMetres]` to walk into any district
along its routed approach road.

| Destination and playable buildings | Street | Room |
| --- | --- | --- |
| **Winter Porte** · `chaos.goto porte` · 20 buildings. Coffee house, mercer, chandler and the four [waterfront halls](winter-porte-rooms.md). | [![Lantern Row](art/districts/market.webp)](art/districts/market.webp) | [![Coffee house](art/porte-rooms/coffee.jpg)](art/porte-rooms/coffee.jpg) |
| **Painted Heights** · `chaos.goto heights` · 17 buildings. [Cacao market, dye house, rain court and signal hall](heights-rooms.md). Four gun positions overlook the slope. | [![Maize square](art/districts/court.webp)](art/districts/court.webp) | [![The dyer’s court](art/heights-rooms/dye.jpg)](art/heights-rooms/dye.jpg) |
| **Court of Hours** · `chaos.goto celestial` · 9 buildings. [Lodge, observatory and lampmakers’ hall](court-interiors.md). | [![The domes on the upper court](art/districts/towers.webp)](art/districts/towers.webp) | [![The meridian chamber](art/hours-rooms/meridian.jpg)](art/hours-rooms/meridian.jpg) |
| **Reedbank** · `chaos.goto still_current` · 17 buildings. [Silk shop, letter house, tea house and water office](reedbank-rooms.md). | [![Reedbank](art/districts/still_current.webp)](art/districts/still_current.webp) | [![Tea counter and moon gate](art/reedbank-rooms/tea.jpg)](art/reedbank-rooms/tea.jpg) |
| **The Green Register** · `chaos.goto necromancers` · 11 buildings. [Main engine hall, drainage station, freight lift and telegraph exchange](green-register.md). | [![The pressure mains](art/green-register/lane.jpg)](art/green-register/lane.jpg) | [![Inside the main engine hall](art/green-register/drives.jpg)](art/green-register/drives.jpg) |
| **Wind Road** · `chaos.goto long_caravan` · 5 buildings. [Council tent, silk yard, wheelwright and sail mill](wind-road-interiors.md). | [![Wind Road](art/districts/long_caravan.webp)](art/districts/long_caravan.webp) | [![Route keeper’s table](art/wind-rooms/council.jpg)](art/wind-rooms/council.jpg) |
| **[Survey Strand](survey-strand-interiors.md)** · `chaos.goto colonial` · 5 buildings. Double gallery, bungalow and customs residence. | [![Double gallery](art/districts/gallery.webp)](art/districts/gallery.webp) | [![Upstairs salon](art/strand-rooms/salon.jpg)](art/strand-rooms/salon.jpg) |
| **[Railway Cut](railway-interiors.md)** · `chaos.goto utilitarian` · 18 buildings. Station, bonded warehouse, Northlight Works and lodgings. | [![Railway Cut](art/districts/utilitarian.webp)](art/districts/utilitarian.webp) | [![Ticket window and departures](art/railway-rooms/station.jpg)](art/railway-rooms/station.jpg) |
| **[Orchard Cross](orchard-interiors.md)** · `chaos.goto rural` · 8 buildings. Mapmaker, field office, herbalist, potter, bindery and tollhouse. | [![Mill green](art/districts/rural.webp)](art/districts/rural.webp) | [![The stillroom](art/orchard-rooms/herbs.jpg)](art/orchard-rooms/herbs.jpg) |

## How a district finds its ground

[DistrictSites](../src/Chaos/Land/DistrictSites.cs) measures the ground
after the original settlements, ferry and grain routes have been placed.
It ranks candidates by style before checking the footprint and approach.
The narrowest choices go first. Worlds’ PlaceFinder prefers 1,440 m
spacing and can relax that to 1,100 or 810 m between candidate centres.
If there is no fit, that district can be absent.

* Painted Heights needs high ground rising to the south. The two climbs
  can differ, in 75 cm increments between 1.5 and 3 m. The court also
  climbs, with one rise between 75 cm and 2.25 m.
* Reedbank and the Green Register favour fresh water. Survey Strand
  favours a warmer low bank. All three require a water sample within
  80 m of a side of the district. The existing ferry keeps its separate
  navigable coast requirement.
* Wind Road needs broad upland. Orchard Cross prefers moist soil and
  accepts a small rise. Railway Cut requires an existing road within
  480 m of the site centre.

Each new district starts with three 28 m blocks across and one to three
rows. The north entrance meets a level apron. The terrain comes to
12.5 cm below the visible paving. The selection rejects samples in water
or on other works and rows needing more than 4 m of cut or fill.
[DistrictRoads](../src/Chaos/Land/DistrictRoads.cs) grows branches from
existing roads and adds physical spans at wet crossings. It tries other
junctions for too steep a road or too deep a cutting. A missing route
shows as **no road**. The grain convoy keeps its own route.

The sampled roads on seeds 1, 7, 11, 19, 30 and 42 reached all eight
new districts with dry footing at the road samples. The walking test
on seed 7 starts outside each door. It checks entry, roof cover and
that doors stay open across district changes and a save round trip.
This is not an end-to-end wagon test.

## Shooting through buildings

Use **~ → Range → Face customs door** (`chaos.goto customs-door`) on seed
7. This moves you to the existing Winter Porte customs house. It leaves
the door, your equipment and any earlier holes as they are. Use a spare
save if you want to keep the building intact. With a loaded carbine,
fire once and inspect `range.blows list`. Aim at surviving wood to open
the door with **E**. Aiming through the hole reaches whatever is behind it.

| After one carbine shot | The same door swung open |
| --- | --- |
| [![The bore under the window](art/districts/door-shot.jpg)](art/districts/door-shot.jpg) | [![Door open into the customs room](art/districts/door-open.jpg)](art/districts/door-open.jpg) |

The same ball can cross a timber door, hit a person or piece of furniture
and lodge in a wall. Each layer consumes force according to the distance
travelled inside it. Glass, wood and plaster can give way. Iron and masonry
take a chip and stop an ordinary shot. A second shot can use an existing
opening. A hinged door carries its holes as it turns.

Closed buildings have their own collision shells too. Their doors are
part of the wall and have no latch. A breach does not furnish an interior.
Matching shops share the original grid, collision surface and appearance
until a particular plot takes damage. The edited copy belongs to that
plot. Keep plot names and local origins stable across art changes.

The separate [building previews](building-studies.md) are for inspection.

## Fireballs and spreading fire

Use **~ → Range → Face customs door** in a spare game, back up a few
paces, press **V** for spell hands, choose **2** and cast with **U** or
left mouse. Watch the boards just inside the breach and the timber over
the entrance. `range.blows list` reports the impact. `chaos.fire` shows
what is burning now and the counts of charred and lost cells.
`chaos.fire.wet` wets the area under the crosshair.

To try the shop wall from the same quay, use
`chaos.view 1455.5 -2731.2 1.6 209 8` before casting.

| Across the shop wall | The same shop after loading |
| --- | --- |
| [![Flames climbing the windows](art/districts/shop-fire.jpg)](art/districts/shop-fire.jpg) | [![Burned boards and broken panes](art/districts/shop-burnt.jpg)](art/districts/shop-burnt.jpg) |

The [fireball settings](../content/tuning/spells.json) give the blast a
2 m radius against people and a smaller destructive core (`BreachShare`).
The flame reaches beyond the hole (`FlameReach` times the blast radius).
Casting strength scales the impact power and heat (`FlameJoules`).
Surviving material, rain and wind decide how the fire develops. The
practice mage keeps his repairable craters and cannot start a town fire.

[ChaosFire](../src/Chaos/Voxels/ChaosFire.Towns.cs) gives the Engine
32-cell blocks of each nearby wall, shopfront and door as heat reaches
them. These share the same fire as the terrain, without extra collision
or physics. The town retains the original cell addresses. It applies the
Engine's charring, burn-out and glass breakage by part, checks what lost
support and updates collision for the breach. A door carries its burning
cells when it moves. Scorched wood and holes persist per plot. Active
flames run only on live buildings and are not saved.
Use the actual district to check fire, movement, damage and persistence.

## Drawing and breaking rooms

In [Buildings → Town blocks](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Abuildings&view=blocks),
choose a set and **Seeded town**. Click a roof to open that drawing.
**Playable interior in the valley** assigns the room to that plot. A
turquoise dot marks its entrance. Every possible house on the plot must
be a furnished home. Keep the plot name and local model origin stable
to preserve saved damage. Studio shows a nominal rise of 1.5 m per row.
The live site uses measured floors. The isolated study keeps closed doors.

For a short test on seed 7 use `chaos.goto porte` and then
`chaos.view 1466.05 -2667.59 1.6 270 -6`. Press **E**, walk inside and
look toward the middle of the divan. In a test save try
`chaos.blast 1.68`, then `chaos.reload`.

The original damage study shows the [earlier coffee house](art/districts/fresh.webp)
and [the same room after reloading](art/districts/reload.webp).

The wall, furniture and door use 6.25 cm cells. Textile prints, pottery and
flame sprites are small scenic fittings. Cuts in their support area remove
them. They do not each have physical debris. `ChaosVoxelCountry` now streams
every district within `640 m` simultaneously (unloading non-primary skylines
beyond `720 m` with disjoint 1M Engine ID bands per district) and shares one
central `PorteHouseState` store so doors and wall breaches survive across
district boundaries and save/reload even when two distant skylines overlap.
