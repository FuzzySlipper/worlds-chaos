---
id: two-sighted
title: The Two-Sighted on Wind Road
type: reference
status: active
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
[the wind reader’s walk](art/two-sighted/reader.mp4). The longer neck is now the default for the Two-Sighted. Both fits keep the original walking clips.

![Four Wind Lancers in Storm Blue outside the meeting hall](art/two-sighted/escort.webp)

The [twelve civilians](art/two-sighted/road.webp) and the escort
above use the longer fitting. Twelve caps, wraps and helmets have an
extra shape called `horn-seat`. It opens the curtain behind each ear,
moves the silk merchant’s beads back and takes in the sides of a brim.
It adds to the ordinary fit for that skull. The four open caps already
clear the ears. Human wearers keep their earlier shapes.

## The cobbler at Wind Road

![Caravan, Festival and Lancer shoes on the same route keeper](art/cobbler/lasts.webp)

A cobbler has to take four toe measurements for each customer. The two
boxes of each boot share a heel and instep strap. Each has its own
welt and sole, so one can wear down faster than its neighbour. The
little brass pieces protect the seam at the front. The ankle band
comes from the [same loom](caravan-wardrobe.md) as the coat.

* **Caravan** in oxblood hide is the ordinary walking shoe.
* **Festival** has an upturned blue-green toe and a bright woven return.
  The speaker, silk merchant, dyer and carpet weaver wear these.
* **Lancer** takes the indigo of the riding coat and leaves the toes low.

Compare the [pairs from the front](art/cobbler/shoes.webp) and
[from the side](art/cobbler/outside.webp).
[Watch the festival shoes cross the paving](art/cobbler/walk.mp4).
The curve is strongest above the welt. The sole keeps rolling over
the existing ball joint.

![The heel lifting on the step](art/cobbler/walking.webp)

## A working hand

![Wheat, sable and winter hands at the cuff](art/cobbler/hands.webp)

Follow the cheek stripe down to the fingers. The broad cream blaze
breaks at the knuckles, with two pale spots on either side. Leave the
pads free to feel a thread and give the tips a short plate of dark horn.

![Filed, horn and hook on the route keeper and wind reader](art/cobbler/nails.webp)

Read each row from left to right. **Filed** takes the plate down to
the pad. **Horn**, the short blunt plate in the middle, is the chosen fit. **Hook** carries the point farther
around the tip. These are visual choices. Grip and damage stay the same.

In **Wardrobe → Village cast → Wind Road**, choose **Mixed**, then
**Hand** or **Boots**. Try **Fingertips** and **Shoes** in the fitting
row. By trade restores the shoe in the cut recipe. These preview
controls leave the saved cast alone.

![The boot view in Wardrobe](art/cobbler/wardrobe.webp)

## Wind Road residents

![The first camp recipes above the Wind Lancers](art/cobbler/camp.webp)

Use `chaos.circuit first` at world seed 7. The last traveller grew up
in Orchard Cross. Their boots and swept horns travel with them into the
village wardrobe. The second row above is the Storm Blue fitting.
Use `chaos.circuit second` for the camp’s trade counts.

The place file is `content/places/wind-road.json`. Pin
`"ancestry": "two_sighted"` or specify `"horns": "plume"` to choose
a crest as well. All three have equal weight. The provisional weights
for Long Caravan origin give the Two-Sighted five shares and humans one.
The face supplies the fleece. A change of work keeps the person’s horns
and fleece and selects the new cut’s shoes. These are population draws
in the study. The live town renderer is a separate integration.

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
| `chaos.horns long_caravan swift 18 oskar-listen-short` | The route keeper on the ordinary frame |
| `chaos.horns long_caravan mixed 18 mara-walk-tall` | The wind reader takes three strides past the hall |
| `chaos.horns long_caravan mixed 18 first-tall` | The first household group. Also try second, third and green. |
| `chaos.horns storm-blue mixed 18 green-tall` | The four riders on foot |
| `chaos.ivar off` | Close the study |

Append `-short` for the earlier neck. The listening gesture is a timed
study with no dialogue trigger.

For a closer look, use `chaos.cobbler caravan horn oskar-hand`.
Choose `filed` or `hook` for the comparison, or try `mara-hand` for
the wind reader. Use `chaos.cobbler festival horn oskar-boots` and
substitute `caravan` or `lancer` to compare the lasts. Use `oskar-side`
for a profile and `oskar-stride` for a low camera beside the road.

## Rebuild

Use the [same dependencies as the Caravan clothes](caravan-wardrobe.md).
The sculpt moves the eye surfaces and lids together and recalculates
each facial shape from its two endpoints. The renderer uses the
original adult rigs and walks. The two paint charts and crest
assignments live in `content/atelier/village/roster.json`.
After changing a coat pattern, rebuild the hand paint and the upper
detail mask that clears its sewn-in shoes. Rebuild the boots and nails
after changes to the frame, body fits or walk. The two held props use
their own arm clips, so the cobbler takes the nail pose from those cuts.

```sh
p=scripts/atelier/resident
node "$p/millinery.mjs" "$STUDIO" "$WANDERING" --horns
node "$p/stride.mjs"
node "$p/wind-faces.mjs"
node "$p/wind-horns.mjs"
node "$p/wind-hands.mjs"
node "$p/wind-cobbler.mjs"
node "$p/village.test.mjs"
node authoring/tools/wardrobe/build.mjs
```
