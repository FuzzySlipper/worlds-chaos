# The Long Caravan on Wind Road

For the horned fitting and the listening gesture, see [the Two-Sighted](two-sighted.md).

Follow the four riders out of camp. From the front, the diagonal band
from shoulder to belt tells you which company is coming. As they pass,
look for a small square of weaving between the shoulder blades. Each
household sends someone with a piece of home.

[![Captain, heavy lancer, outrider and standard bearer at the meeting hall](art/caravan-wardrobe/escort.webp)](art/caravan-wardrobe/escort.webp)

## Wind Lancers

[![From behind, grain, swifts, the wheel and the mountain pass](art/caravan-wardrobe/rear.webp)](art/caravan-wardrobe/rear.webp)

The company issues a bolt of coat cloth and a roll for sashes, facings
and cap linings. The people who made the [hangings on Wind Road](wind-road-interiors.md)
finish the edges and supply the riding kit. Let the different jobs
decide how much weight each rider carries.

| Post | Household mark | From across the road |
| --- | --- | --- |
| Convoy captain | A covered wagon below the pass | A pale fleece collar, a crested helm, the longest skirt and a narrow stripe of gold |
| Heavy lancer | The pinned wheel | Iron laced over padding, overlapping shoulder plates and two guards over the thighs |
| Outrider | Two swifts | A turned felt cap, scarf, short coat and cartridge belt. Keep the shoulders free |
| Standard bearer | Three ears of grain | A leather breast guard and a forked signal cloth on a back frame |

[![Wind Lancers in Storm Blue, Red Pass and White Felt](art/caravan-wardrobe/lancers.webp)](art/caravan-wardrobe/lancers.webp)

**Storm Blue** is the ordinary issue. The red crossing shows well
against the indigo at a distance. **Red Pass** borrows the meeting
hall's madder and saffron. **White Felt** carries the lake green of
the silk yard. Keep the household weaving, brass, leather and iron
in their own colours when changing issue.

## Four travelling cloths

[![Three groups outside the Hall of the Winds](art/caravan-wardrobe/people.webp)](art/caravan-wardrobe/people.webp)

| Group | Left | Centre left | Centre right | Right |
| --- | --- | --- | --- | --- |
| First | Lida, silk merchant | Oskar, route keeper | Nels, wheelwright | Anja, sailmaker |
| Second | Ida, miller | Silas, relay rider | Mara, wind reader | Finn, harness maker |
| Third | Bela, speaker of the wagons | Petra, silk dyer | Linus, drover | Rosa, carpet weaver |

Use the [same dye lots](../scripts/atelier/caravan-loom.mjs) as the
rooms. Redraw the story for a smaller cloth. A wagon has to keep both
wheels, each swift its forked tail, and the wheelwright needs all
twelve spokes. Give a bag a square of 31 by 31 stitches. On a 24 cm
flap that puts a stitch just under 8 mm across. Narrow the pattern to
eleven rows for the bands on a skirt, boot or folded cap.

[![The silk merchant, route keeper, wheelwright and wind reader in their own rooms](art/caravan-wardrobe/inside.webp)](art/caravan-wardrobe/inside.webp)

Leave some plain wool between the patterned edges. Use the sheen of a
turned lining and the shadow under a belt to separate cloths of similar
value. Save the strongest contrast for a piece of the story, a brass
weight or the end of a tool. A working apron should tell you which
tools travel in it. Nels has a pair of dividers. Finn carries a coil
of tack and wears the straps he makes.

[![Folded caps, pearl strings, a riding cap and the speaker's high crown](art/caravan-wardrobe/portrait.webp)](art/caravan-wardrobe/portrait.webp)

## Reading the wind

[![Mara as wind reader and standard bearer, photographed on the same stretch of road](art/caravan-wardrobe/mara.webp)](art/caravan-wardrobe/mara.webp)

[Watch the sail gauge, silk merchant and standard bearer](art/caravan-wardrobe/crossing.mp4).
Repeat the [mill's red-tipped sails](wind-road-interiors.md#sail-mill)
at [shoulder height](art/caravan-wardrobe/reader.webp). Keep the spindle and frame still against the coat as
the sails turn. At the other end of the line, the short lower ribbon
on the standard follows the first two bends of the longer one. Stagger
the crests so the ripple moves away from the staff.

Both motions are part of the garment's standing and walking clips.
The wind reader carries a visual instrument. Its speed is independent of
the simulated weather. The riders are shown on foot. Scabbards and
cartridges belong to the outfits. Mounts, combat abilities and population
schedules are outside this fitting. The faction's species remains open.
The study uses the same adult cast as the [other wardrobes](orchard-wardrobe.md).

## Fit and visit

Choose **Wardrobe → Village cast → The Long Caravan** or **Wind Lancers**.
Use **Mara → Details** to see the gauge or standard, and **Walk** to
check the split hems. Seed 18 shows every civilian cut and headpiece.
Compare [all twelve together](art/caravan-wardrobe/gathering.webp) and
[a second cast on seed 31](art/caravan-wardrobe/other.webp). Pin a dye
or hat in one wardrobe without changing the other towns.

In game on world seed 7, open **~ → Studies → The Long Caravan**. The
number in each command sets the cast independently of the world seed.

| Command | View |
| --- | --- |
| `chaos.dress long_caravan 18 green` | Everyone at the Hall of the Winds |
| `chaos.dress long_caravan 18 first` | Four at a time. Also try `second` or `third` |
| `chaos.dress long_caravan 18 lida-home` | Silk yard. Try `oskar-home`, `nels-home` or `mara-home` for the hall, wheelwright's ger or mill |
| `chaos.dress long_caravan 18 mara-path` | The wind reader in the open |
| `chaos.dress wind_lancers saved green` | All four wearing Wardrobe's current issue |
| `chaos.dress storm-blue 18 green` | Temporary issue. Try `red-pass` and `white-felt` |
| `chaos.dress storm-blue 18 mara-walk` | Standard bearer crossing the road |
| `chaos.ivar off` | Clear the fitting |

## Rebuild

Keep the plain [town](railway-wardrobe.md#refit-the-cuts) and
[weather](porte-wardrobe.md#rebuild) patterns from the village workbench.
The [coat](../scripts/atelier/resident/road-tailor.mjs) and
[headwear](../scripts/atelier/resident/road-hats.mjs) use a common
[weaving chart](../scripts/atelier/resident/road-weave.mjs).
Fit the [loads](../scripts/atelier/resident/road-equipment.mjs)
and [signals](../scripts/atelier/resident/road-signals.mjs) before
publishing the body shapes. Keep the pieces with their
[recipes](../content/atelier/village/roster.json).

```sh
node scripts/atelier/resident/tailor.mjs road
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --road
node scripts/atelier/resident/stride.mjs
OPENBLAS_NUM_THREADS=1 python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
node authoring/tools/wardrobe/build.mjs
```
