---
id: two-sighted
title: The Two-Sighted on Wind Road
type: reference
status: draft
topic: peoples
tags: [visual-ref, working]
summary: Three backward horn profiles on the same silk merchant, a choice of neck lengths and a six-second listening study on both adult frames.
related: [peoples, long-caravan, caravan-wardrobe, art-direction, river-folk]
---

# The Two-Sighted on Wind Road

[Watch the silk merchant listen](art/two-sighted/silk.mp4).
Wait through the pause. When she gives you the other eye, the
shape of the horns changes completely.

![Merchant and route keeper with a turn to each side](art/two-sighted/listeners.webp)

The [route keeper](art/two-sighted/route.mp4) wears a lower crest.
Try him from across the table. Keep the shoulders at ease. Let the
head lead the turn a little and settle into a small tilt. The
listener holds each side long enough to take in an answer.

## At the silk yard

![Front and profile of Swift, Bow and Plume on the same wearer](art/two-sighted/horns.webp)

From left to right in both rows.

| Form | Look for |
| --- | --- |
| Swift | A long pale blade running almost level with the edge of the cap. The tip darkens like the last flight feather of a wing. |
| Bow | A heavy root, low sweep and ivory tip curling up behind the ear. The speaker of the wagons wears this one. |
| Plume | Three lengths of fluted horn sharing one root. The short lower tine sits just above the folded cloth. |

![The speaker, wind reader, wheelwright and carpet weaver](art/two-sighted/faces.webp)

Sable, wheat and winter fleeces share the village paint grid.
Follow the light stripe below each eye to the nose. Each skull has
its own blaze, eyelids and mouth. Look for the little cord bound
to one horn with red thread and brass. A [possible custom](../wiki/factions/long-caravan.md#both-eyes-on-the-bargain)
gives those beads a place in the life of a household.

## At the collar

![The route keeper on the normal frame at left and with the longer neck at right](art/two-sighted/neck.webp)

The right column adds 32 mm before stature scaling. Half goes
to the neck joint and half to the head. The longer fitting leaves
space under the jaw for a high winter collar. Compare it in
[the wind reader’s walk](art/two-sighted/reader.mp4). The ordinary
frame remains the default. Both fits keep the original walking clips.

![Four Wind Lancers in Storm Blue outside the meeting hall](art/two-sighted/escort.webp)

The [twelve civilians](art/two-sighted/road.webp) and the escort
above use the longer fitting. Twelve caps, wraps and helmets have an
extra shape called `horn-seat`. It opens the curtain behind each ear,
moves the silk merchant’s beads back and takes in the sides of a brim.
It adds to the ordinary fit for that skull. The four open caps already
clear the ears. Human wearers keep their earlier shapes.

## Try it

In **Wardrobe → Village cast**, choose The Long Caravan, seed 18,
Portrait and a Wind Road crest. Turn the sitter with the mouse.
Mixed keeps each crest with its wearer through a uniform change.
Switch to Human to recover the saved eye, whisker and hair colours.

![Twelve heads and the crest controls in Wardrobe](art/two-sighted/wardrobe.webp)

In Chaos use **~ → Studies → Horned travellers** on world seed 7.

| Command | View |
| --- | --- |
| `chaos.horns long_caravan plume 18 lida-listen-tall` | The merchant considers the offer. Substitute swift or bow to compare. |
| `chaos.horns long_caravan swift 18 oskar-listen` | The route keeper on the ordinary frame |
| `chaos.horns long_caravan mixed 18 mara-walk-tall` | The wind reader takes three strides past the hall |
| `chaos.horns long_caravan mixed 18 first-tall` | The first household group. Also try second, third and green. |
| `chaos.horns storm-blue mixed 18 green-tall` | The four riders on foot |
| `chaos.ivar off` | Close the study |

Omit `-tall` to keep the standard neck. The gesture is a timed
study. It has no dialogue trigger. These heads remain a fitting
while the [river](river-folk.md#residents) and [porcelain](porcelain.md#population-recipes)
finishes participate in population draws.

## Rebuild

Use the [same dependencies as the Caravan clothes](caravan-wardrobe.md).
The sculpt moves the eye surfaces and lids together and recalculates
each facial shape from its two endpoints. The renderer uses the
original adult rigs and walks. The two paint charts and crest
assignments live in `content/atelier/village/roster.json`.

```sh
p=scripts/atelier/resident
node "$p/millinery.mjs" "$STUDIO" "$WANDERING" --horns
node "$p/stride.mjs"
node "$p/wind-faces.mjs"
node "$p/wind-horns.mjs"
node "$p/village.test.mjs"
node authoring/tools/wardrobe/build.mjs
```
