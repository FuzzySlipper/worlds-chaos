---
id: hollow-choir-study
title: Field study of the Hollow Choir
type: reference
status: draft
topic: peoples
tags: [working, visual-ref, water]
summary: Three sculpted wetland creatures. Follow the clay relief, changes of stance and ten-second exchange on foot.
related: [hollow-choir, peoples, art-direction, environment-art]
---

# Voices of the clay bank

[Watch the lake take with sound](art/choir/bank.mp4).
Listen for two knocks, one long breath across the bell and the
disturbed water inside a Drumback.

![Three voices on the bank](art/choir/shore.webp)

The two figures in Patch’s references suggested a way to make a
creature recognisable in profile as well as from across the river.
Carry the broad horizontal eye seam into the low, dark animal.
Give the ivory animal the open space around the face. Let the
incised lines turn and widen with the body. A knee can have a
worn patch where a groove would get rubbed away.

## At arm's length

[Three close views in sequence](art/choir/detail.mp4). The lake
and detail films use frames from the game, with the same original
effects timed to the animation for the clips. Distance and direction
in the live game depend on where the player is standing.

![Sounder lowering a hand and Caller lifting the bell](art/choir/pair.webp)

* **Sounder.** One palm supports the body as the other beats the
  ground. Leave the eyes almost shut until it has something to hear.
* **Caller.** The two sides of the crown turn at their roots. There
  should still be daylight inside the heart at the top of the call.
* **Drumback.** Keep the pool close to level as the body tips.
  The little ripple should reach the pads before the flower has
  finished opening.

![Drumback and the pool between its shoulders](art/choir/drumback.webp)

## Visit on world seed 7

Open **~ → Studies → Hollow Choir**. The console takes
`chaos.choir` and one of the following views.

| View | Study |
| --- | --- |
| `lake` | All three at the grassy water's edge. |
| `bank` | The full exchange against the sand. |
| `bend` or `alder` | Other riverbanks in the valley. |
| `sounder`, `caller` or `drumback` | A single creature and its voice. |
| `approach` | Come within 7 m of the Sounder and wait for one exchange. Go beyond 10 m before approaching again. |
| `off` | Remove the group and stop its sounds. |

The other views loop every ten seconds. This approach uses distance
as a stand-in for a disturbance. It does not yet hear footsteps or
trains. The [wild faction notes](../wiki/factions/hollow-choir.md)
describe a possible reason for its travels.

## Authoring

From the repository root, install the atelier dependencies with
`npm ci --prefix scripts/atelier` on a fresh checkout. The call
generator also uses FFmpeg.

```sh
node scripts/atelier/choir/build.mjs
node scripts/atelier/choir/calls.mjs
node scripts/atelier/choir/choir.test.mjs
dotnet test tests/Chaos.Tests --filter FullyQualifiedName~ChoirTests
```

[Clay](../scripts/atelier/choir/clay.mjs) cuts the relief, paints
the raised and recessed edges and writes the response mask from
one drawing. The [shader](../content/shaders/choir.wgsl) samples it
at the original pitch. [Bodies](../scripts/atelier/choir/bodies.mjs)
solves the bent limbs and bakes the result at 30 frames per second.
[The pool](../scripts/atelier/choir/bowl.mjs) has an independent
joint. Its surface, leaves and petals are animated geometry.

[HollowChoir](../src/Chaos/Field/HollowChoir.cs) shares a presentation
clock across the figures, the marks and the spatial effects. The
assets load only in the study. The poses were made for the shelf on
seed 7 and have no runtime foot placement on other terrain.
