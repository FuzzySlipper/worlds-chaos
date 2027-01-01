# Dress at the Court of Hours

Stand far enough back to see the whole [Tower of the Wandering Star](court-interiors.md).
From here the Court wears its colours in much the same proportions as
the building. A little turquoise and brass goes a long way on lapis.
The ochre, green and madder of the workshops break up the blue.

[![Twelve wearers beneath the tower](art/hours-wardrobe/twelve.webp)](art/hours-wardrobe/twelve.webp)

In [Wardrobe](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe)
open **Village cast → Court of Hours**, seed **18**. These are the same
twelve adults as [Orchard Cross](orchard-wardrobe.md), [Railway Cut](railway-wardrobe.md)
and [Winter Porte](porte-wardrobe.md). Try another town with a face or
build pinned. The wearer travels and the clothes stay with the town.
This fitting lives outside the population and its schedules.
For the light that travels from a reader’s cheek to the back of
the hand, see [Traces of a working](court-traces.md).

## From the steps

[![The Court in three groups of four, outside the observatory](art/hours-wardrobe/town.webp)](art/hours-wardrobe/town.webp)

| Group | Left | Centre left | Centre right | Right |
| --- | --- | --- | --- | --- |
| First | Lida, keeper of folios | Oskar, astronomer | Nels, instrument engraver | Anja, illuminator |
| Second | Ida, mirror polisher | Silas, hour herald | Mara, Lady of the Meridian | Finn, lamplighter |
| Third | Bela, master of the calendar | Petra, apothecary | Linus, lens grinder | Rosa, court poet |

Compare [the wraps, veils and caps](art/hours-wardrobe/caps.webp) with
the portal behind them. The crest of the veil or the crossed folds of
a turban should still tell you something about the wearer when you
can no longer see the setting of a stone. Look for the simpler felt
caps, sleeves clear of the bench and short jackets in the workshops.
Keep the long [split skirts of the coats](art/hours-wardrobe/stride.webp)
for people who can afford to walk slowly.

## The moving jewel

[![Two readings of Oskar's robe, first and final](art/hours-wardrobe/weave.webp)](art/hours-wardrobe/weave.webp)

On the left, the checks run all the way from collar to belt. On the
right the eye can follow the chain to its instrument. Keep this second
arrangement as the starting point for a rich coat. Bela can afford
the extra bands because his ruby star stands still.

The [woven star](../scripts/atelier/resident/hours-weave.mjs) has nine
rows. On an 81 mm border each step is 9 mm. Use the same chart on
narrower belts and wider hems, letting the pitch follow the cloth.
Leave space between stars. Paint the light in the same steps and let
the folds turn a whole band into shadow.

[![The Court astronomer and the Lady of the Meridian](art/hours-wardrobe/scholars.webp)](art/hours-wardrobe/scholars.webp)

[Watch both instruments turn beside the armillary](art/hours-wardrobe/dial.mp4).
In **Details**, turn the figure and watch the bright stone and its
ruby counterweight. The hand moves one sixteenth of a turn every half
second in the standing pose. Both pieces use a joint in the garment.
The body fit moves the whole instrument forward as one. The plate
stays round even when the fabric under it stretches. This is a small
piece of animation, independent of the time on the world clock.

## Meridian Guard

[![Solar, Alabaster and Vesper on the same four guards](art/hours-wardrobe/guard.webp)](art/hours-wardrobe/guard.webp)

Read the four [service silhouettes](art/hours-wardrobe/helms.webp) from
left to right. The master of the watch wears a sash over a long coat.
The sentinel has a nasal guard and a deep breastplate. The mounted
lancer wears a shorter plate and a single plume. The keeper of the
flame carries the red of the pavilion at the throat.

**Solar** is the everyday blue of the observatory. **Alabaster** gives
the whole unit a pale coat with red facings. **Vesper** puts the same
steel, silk and gilt against plum. Select one issue for the four guards
in Wardrobe. The game dyes the cloth, cuffs and cap bands together and
keeps the colours of the armour, stones and embroidery.

## Visit the fitting

On world seed **7**, open **~ → Studies → Court of Hours residents**.
Use the commands below for cast seed **18** or substitute `saved` to
see the latest cast from a new build.

| Command | View |
| --- | --- |
| `chaos.dress celestial 18 green` | All twelve on the forecourt |
| `chaos.dress celestial 18 first` | First four. Also try `second` and `third` |
| `chaos.dress celestial 18 oskar` | Portrait beside the armillary |
| `chaos.dress celestial 18 mara-home` | [Full robe in the chart room](art/hours-wardrobe/vault.webp) |
| `chaos.dress celestial 18 rosa-path` | Outside the tower |
| `chaos.dress celestial 18 bela-walk` | A stride across the entrance |
| `chaos.dress meridian_guard saved green` | Four guards in the saved colours |
| `chaos.dress alabaster 18 green` | Temporary colours. Also try `solar` or `vesper` |
| `chaos.ivar off` | End the fitting |

## Rebuild

Use the [village prerequisites](orchard-wardrobe.md#rebuild), the
[town patterns](railway-wardrobe.md#refit-the-cuts) and the
[weather layers](porte-wardrobe.md#rebuild). Keep the plain fitted
patterns in `local/resident/village`. The [cuts and trade choices](../content/atelier/village/roster.json)
specify which underlying cloth to use. The [robe](../scripts/atelier/resident/hours-tailor.mjs),
[dial](../scripts/atelier/resident/hours-dial.mjs) and
[headdress](../scripts/atelier/resident/hours-hats.mjs) are fitted in Chaos.
The [skirt braid](../scripts/atelier/resident/braid.mjs) follows the actual
pleats in both the Court and Winter Porte.

```sh
node scripts/atelier/resident/tailor.mjs hours
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --hours
node scripts/atelier/resident/stride.mjs
OPENBLAS_NUM_THREADS=1 python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
node authoring/tools/wardrobe/build.mjs
```
