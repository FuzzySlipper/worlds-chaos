---
id: porcelain
title: Four glazes at Railway Cut
type: reference
status: active
topic: peoples
tags: [visual-ref]
summary: Compare the same railway cast in human dress and four porcelain finishes. See Lida and her earlier face at the ticket window.
related: [porcelain-folk, iron-counties, railway-wardrobe, railway-interiors]
---

# Four glazes at Railway Cut

On world seed 7 use **~ → Studies → Porcelain Folk**. Start with
**Lida’s first face** or type `chaos.caller`. Look for the matching
sprig on the station mistress and [her earlier face](../wiki/peoples/porcelain-folk.md).

![The ticket window, the little caller and Lida at Railway Cut](art/porcelain/tickets.webp)

[Watch the two departures](art/porcelain/caller.mp4). The enamel flap
turns from Northbank at 06.40 to Redgate at 08.10 and back. Those are
the first two entries on the [station board](railway-interiors.md#station-house).
The lips part and round with each call. The clip is silent. The flap
runs on an eight-second display cycle, independent of the world clock.
The box leaves with the fitting. It adds no collision, saved changes
or train service.

## The same face

![Lida in ivory and celadon above honey and ink](art/porcelain/stationmistress.webp)

Read across each row. **Ivory** shows the cobalt flower most clearly.
**Celadon** catches the window in a much cooler light. **Honey** carries
green under the glaze. **Ink** leaves a line of gold under the jaw.
Try [a turn towards the ticket window](art/porcelain/turn.webp), starting
with the human version.

Keep the village eyelids, expression shapes and separate eye paint.
The dark join, a sliver of light and the inside border all follow one
contour. Look along the cheek towards the ear to see the edge of the
plate. The clay behind it takes a softer light. Keep the hat, hair,
whiskers and skin below the cuff on their usual fits.

![Oskar and Mara in celadon, Anja in ink and Nels in honey](art/porcelain/staff.webp)

## On the platform

Compare [the first four before and after](art/porcelain/compare.webp),
[three groups of four](art/porcelain/yard.webp) and the
[Railway Garrison](art/porcelain/guard.webp). From across the road it
should still be possible to tell a station mistress from a telegrapher.
Check [the hands and collars outdoors](art/porcelain/day.webp).

![Ivory, celadon and the mixed cast from the same mark on the street](art/porcelain/finishes.webp)

**Station and visitors** reads `content/places/railway-cut.json`.
From the left stand Lida, a human freight agent from the Iron Counties,
a porcelain guard and a celadon visitor in Orchard Cross clothes.
Use `chaos.platform first` to see them.

![Four people from the station file](art/river-folk/platform.webp)

**Railway shift** draws another four from trade counts. Try
`chaos.platform second` or `chaos.platform green` for all eight.
Both groups come through the population generator. These views stage
the residents at the station and leave live town schedules alone.

![Four more residents drawn from counts](art/river-folk/shift.webp)

### Population recipes

`people` gives cultural origin. A person carries their `ancestry` and
`glaze` across changes of coat, trade or allegiance. In a place file,
a named resident can pin either or both.

```json
{ "id": "rail-orchard", "trade": "traveller", "people": "rural", "ancestry": "porcelain", "glaze": "celadon" }
```

For fresh draws edit `ancestryWeights` in `content/atelier/village/roster.json`.
The starting weights for `utilitarian` origin are five porcelain and one
human. Survey Strand has [river families](river-folk.md#residents). Remaining origins default to human. A glaze pin alone implies porcelain.
The weights on the four `porcelain` entries give ivory and celadon four
shares each, honey and ink one each. Each choice uses the person's ID
and seed. Changing a face leaves its glaze alone. Kept looks retain
both fields and earlier saved looks default to human.

The **Mixed** fitting below gives equal space to all four finishes.
It uses the face lists for comparison and leaves the population draw alone.

## Try the fitting

In **Wardrobe → Village cast**, select **Railway Cut** and cast seed
**18**. Try **Mixed**, a single finish or **Human**. Turn the model,
then switch to **Railway garrison**. A wearer's glaze follows their
face across sets. The glaze buttons are a preview and leave **Save cast**
alone. The skeletal fittings keep their own paint.

![The cast and the glaze controls in Wardrobe](art/porcelain/workbench.webp)

| Command | Study |
| --- | --- |
| `chaos.dress utilitarian 18 lida` | Ordinary human reference |
| `chaos.porcelain utilitarian ivory 18 lida` | Same hat and face. Try `celadon`, `honey` or `ink` |
| `chaos.porcelain utilitarian mixed 18 first` | Four railway staff. Use `second`, `third` or `green` for the other groups or all twelve |
| `chaos.porcelain utilitarian mixed 18 anja-walk` | The telegrapher in daylight |
| `chaos.porcelain midnight mixed 18 green` | Four service cuts |
| `chaos.porcelain rural mixed 18 oskar-home` | Carry the same head to Orchard Cross |
| `chaos.ivar off` | Clear the study |

## Paint and rebuild

The glazes and mixed assignments live in the `porcelain` section of
`content/atelier/village/roster.json`. Use the Atelier Node dependencies
and the fitted heads already in the repository. From the game root run

```sh
node scripts/atelier/resident/porcelain.mjs
node scripts/atelier/resident/village.test.mjs
node authoring/tools/wardrobe/build.mjs
```

Pass face IDs such as `lilac alder` to repaint selected heads. Check
their landmarks in millimetres after a refit. The painter samples the
resting mesh on a 2 mm grid, grouping the larger planes into colour
steps. The 1024 px sheet carries those marks through the original UVs.
Wardrobe uses neutral light. In the game the room shader adds two
stepped reflections to the face.

Rebuilding `lilac` also cuts the caller from the same plate outline.
The lids are baked shut. The jaw movement falls away towards the edge,
leaving the rim seated while a separate joint turns the name board.
