---
id: river-folk
title: Three tides at Survey Strand
type: reference
status: active
topic: peoples
tags: [visual-ref, working]
summary: A Soundings fitting on twelve adult heads. Compare Mist, Lagoon and Dusk on the porcelain painter and see the survey staff on the customs steps.
related: [peoples, soundings-company, porcelain, art-direction]
---

# Three tides at Survey Strand

![Rosa, front and in profile. Mist, Lagoon and Dusk in each row](art/river-folk/tides.webp)

[Watch the light cross Rosa’s cheek](art/river-folk/turn.mp4).
The little fan behind her ear and the folding fan she carries in her
hand have much the same ribs. Imagine a painter picking the colours
for a commission by asking the sitter to turn towards the window.

## In the shade

![The field botanist in Lagoon, turned towards the window](art/river-folk/botanist.webp)

Start with **Lagoon**. Amber irises stand out under the shadow of the
brim. Look for the second lid, the row of pearl spots that climbs the
cheek and the three folds below the ear. **Mist** takes its colours
from the inside of a shell. **Dusk** carries the violet from deep
shade into the fins. Try the quieter colours together on the same boat.

![Packet pilot in Lagoon beside the chief surveyor in Dusk](art/river-folk/packet.webp)

## In the sun

The survey helmet still has to sit low. Keep the upper ray of the
fan beneath the brim and carry the lower rays back past the hair.
Check the [botanical illustrator](art/river-folk/illustrator.webp)
against the shadow of her parasol.

![Survey Strand civilians above the River Survey Corps](art/river-folk/quay.webp)

## Residents

Use `chaos.landing first` for the four named recipes beside the customs
house and `chaos.landing second` for four fresh draws from trade counts.
The file is `content/places/survey-strand.json`. Pin `"ancestry": "river"`
on any resident or give them a particular `tide` of `mist`, `lagoon` or
`dusk`. Each tide has equal weight. The initial mix in `ancestryWeights`
gives river folk five shares and humans one among people of `colonial`
origin. A change of trade or coat keeps the tide and the face together.

![Four residents from the Survey Strand trade counts](art/river-folk/landing.webp)

## Fitting

In **Wardrobe → Village cast**, choose Survey Strand, seed 18,
then a Soundings finish. Mixed holds each finish to the same head
as you change clothes. Switch to River Survey Corps to check a neck curtain
or a sun helmet. Human restores the normal eye and hair colours.
The river palette temporarily supplies both. Save cast leaves this
preview out of the recipes.

![The twelve fittings under the neutral light in Wardrobe](art/river-folk/wardrobe.webp)

In Chaos, use world seed 7 and **~ → Studies → Soundings · River folk**.
Try these views, then clear the study with `chaos.ivar off`.

| Command | View |
| --- | --- |
| `chaos.tide colonial lagoon 18 rosa` | The painter with her folding fan. Try `mist` and `dusk` here too |
| `chaos.tide colonial lagoon 18 nels` | The packet pilot |
| `chaos.tide colonial dusk 18 oskar` | The chief surveyor |
| `chaos.tide colonial mixed 18 first` | Four on the customs steps |
| `chaos.tide colonial lagoon 18 anja-walk` | The illustrator crossing the street |
| `chaos.tide white-station mixed 18 green` | The Corps in station uniform |

Run `node scripts/atelier/resident/soundings.mjs` with the Atelier
dependencies to rebuild the fittings. The painter shares the 2 mm
grid and face landmarks with [the Porcelain Folk](porcelain.md).
The fans reuse each frame’s head joint and follow the idle and walk.
The second lid and gill folds are painted. The fans have translucent
membranes and stay open. The fitting leaves breathing and swimming mechanics alone.
