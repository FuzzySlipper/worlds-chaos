# Still Current on Reedbank Street

From across the street, look for the high neck, the narrow bands of
dark cloth across the chest and the loose trouser gathered below the
knee. Walk up to the carrier and watch the red seal.

[![The Canal Rifles at the Water Board](art/current-wardrobe/side.webp)](art/current-wardrobe/side.webp)

## Canal Rifles

The four men in Patch's uniform photograph gave us two different cuts.
The enlisted pair have padded jackets, short peaks and a belt loaded
with pouches. The other two wear long, comparatively smooth tunics,
standing collars and low hats with a wide flat brim. Keep the loop
fastenings visible on both. The names, colours, jobs and equipment in
this study are inventions for Chaos.

[![Sergeant, rifleman, captain and signal lieutenant in three issues](art/current-wardrobe/rifles.webp)](art/current-wardrobe/rifles.webp)

From left to right are the section sergeant, rifleman, company captain
and signal lieutenant. The standard issue in the first row is Sluice
Grey. **Soundings** puts the same cuts into deep blue. **Field Drab**
makes the black cord and the officer's pale inner collar easier to see.
Use a single dye choice for the whole company. Let the puttees, leather,
brass plate and enamel receiver keep their own colours.

The pocket receiver has two contacts and one small amber light.
Compare it with the water engineer's level gauge. Both should look
serviceable by the fitter a few doors down.

## Four shops

[![All twelve civilian fittings in three groups of four](art/current-wardrobe/residents.webp)](art/current-wardrobe/residents.webp)

| Group | Left | Centre left | Centre right | Right |
| --- | --- | --- | --- | --- |
| First | Lida, tea proprietor | Oskar, postmaster | Nels, lock mechanic | Anja, loom tender |
| Second | Ida, letter sorter | Silas, rail carrier | Mara, water engineer | Finn, kettle fitter |
| Third | Bela, tea broker | Petra, tea server | Linus, barge pilot | Rosa, head weaver |

Give the postmaster enough cloth for a long coat. Leave his seal at
hand. On the loom tender's short jacket, lead the fastening out to
one side so she can reach the two wooden shuttles. The head weaver can
afford a wide pleated skirt with a single band of the shop's best work.
Save the palest colours for tea, clean paper and the turned inner collar.

[![Lida, Anja and Linus above Silas, Mara and Rosa](art/current-wardrobe/caps.webp)](art/current-wardrobe/caps.webp)

Study the cut inside [the four working rooms](reedbank-rooms.md).
The tea merchant's comb takes its position from the dressed hair.
The braid over the loom tender's shoulder has a separate fit for
the thickness of the jacket. It follows the build under the cloth and
can still tuck under a kerchief.

[![The moon gate, sorting room, loom and water office](art/current-wardrobe/work.webp)](art/current-wardrobe/work.webp)

## A letter in the air

[Watch the delivery, the loom tender and a captain on the street](art/current-wardrobe/crossing.mp4).
The carrier wears a small version of the [letter house rail](environment-art.md#still-current).
Keep a sliver of daylight between the envelope and its holder. The wax
and the folded paper travel together. The envelope lifts twice in the
eight-second idle clip and stays in its slot throughout the walk. This
is a clothing detail. It carries no inventory or quest state.

## Try a fitting

Choose **Wardrobe → Village cast → Still Current** or **Canal Rifles**
in Asset Studio. Try **Silas → Details** and watch the letter. Seed 18
shows [the twelve on one landing](art/current-wardrobe/twelve.webp).
Seed 31 gives [a second reading](art/current-wardrobe/other.webp) with
the same occupations. As in [Orchard Cross](orchard-wardrobe.md), the
people keep their faces and builds when changing sets. Edits to a
garment, a hat or a company's issue stay with the set.

On world seed 7, try **~ → Studies → Still Current residents** or use
the commands below. The number after the wardrobe selects the cast
independently of the world seed. These visits use temporary models.
Town populations and schedules stay unchanged.

| Command | View |
| --- | --- |
| `chaos.dress still_current 18 green` | All twelve outside the Water Board |
| `chaos.dress still_current 18 first` | First four. Also try `second` and `third` |
| `chaos.dress still_current 18 silas-home` | The letter lift. Try `lida-home`, `mara-home` and `anja-home` in the other shops |
| `chaos.dress still_current 18 rosa` | Portrait in the weaving room |
| `chaos.dress still_current 18 anja-walk` | Walk past the water lift |
| `chaos.dress canal_rifles saved green` | Wardrobe's saved issue |
| `chaos.dress sluicegrey 18 green` | Try `field-drab` or `soundings` for a different issue |
| `chaos.ivar off` | Clear the fitting |

## Rebuild

Use the plain [village](orchard-wardrobe.md#rebuild),
[town](railway-wardrobe.md#refit-the-cuts) and
[weather](porte-wardrobe.md#rebuild) patterns. Fit the
[jackets](../scripts/atelier/resident/canal-tailor.mjs),
[trousers](../scripts/atelier/resident/canal-legs.mjs),
[trade equipment](../scripts/atelier/resident/canal-equipment.mjs)
and [headwear](../scripts/atelier/resident/canal-hats.mjs)
with the [roster](../content/atelier/village/roster.json).
The gathered leg replaces the original lower garment in the same
material slot. For `boundLegs`, both renderers take the fold paint
from the canal swatches and tint it with the third dye.

```sh
node scripts/atelier/resident/tailor.mjs canal
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --canal
node scripts/atelier/resident/stride.mjs
OPENBLAS_NUM_THREADS=1 python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
node authoring/tools/wardrobe/build.mjs
```
