# Dress on Survey Strand

Stand on the customs steps and look along the hats. The people on this
stretch of river take a little of the veranda's shade with them.

[![The field botanist, chief surveyor, packet pilot and botanical illustrator at customs](art/strand-wardrobe/veranda.webp)](art/strand-wardrobe/veranda.webp)

## Three wardrobes at one address

[![Lida, Oskar, Nels and Anja in Orchard Cross, Railway Cut and Survey Strand dress, from top to bottom](art/strand-wardrobe/compare.webp)](art/strand-wardrobe/compare.webp)

Keep a common stock of shirts, work skirts and stout shoes. A family from
[Orchard Cross](orchard-wardrobe.md) could bring those to any town.
At [Railway Cut](railway-wardrobe.md) look for the high dark collar, the
fitted waist and the line of a long coat. On the river, take the eye
sideways along the brim, a short cape, the square collar of a sailor's
blouse or the edge of a parasol. Leave air between the shirt and the
belt. Give a pilot room to step from a landing into a boat.

Use unbleached drill in sunlight and cool indigo under a brim. Save
the clearest colour for a turned edge, the seal on a leather case or
a piece of printed cotton. Check the eyes in [the portraits](art/strand-wardrobe/portraits.webp).
Tip the front of a garden hat up enough to see who is speaking.

## From the garden to the river

[![Anja's printed parasol and Rosa's painted fan](art/strand-wardrobe/shade.webp)](art/strand-wardrobe/shade.webp)

Look for the large red flower and its little bud on the second specimen
plate in the [river bungalow](survey-strand-interiors.md#river-bungalow).
Lida takes the plant home in a tin. Anja draws it. Cut it into a
small printing block and it can travel on an indigo skirt, around a
[shell-pink hem and over the ribs of a parasol](art/strand-wardrobe/parasol.webp).
Leave long stretches of plain cloth between impressions.

At customs, the blue compass rose from the dinner service opens across
[Rosa's fan](art/strand-wardrobe/fan.webp). The Corps wears a smaller
version in brass on its belt buckles.

[Watch the fan and the parasol in motion](art/strand-wardrobe/strand.mp4).
Both use the left hand. Set the fingers around the shaft and take the
movement of the fan through the wrist. Keep the parasol steady overhead
as the illustrator walks. The indoor and portrait studies fold the
canopy along the stick. It stays in the same hand.

[![The botanist, illustrator, surveyor and painter in their rooms](art/strand-wardrobe/rooms.webp)](art/strand-wardrobe/rooms.webp)

## Twelve people at customs

[![Three groups in order on cast seed 18](art/strand-wardrobe/people.webp)](art/strand-wardrobe/people.webp)

| Group | Left | Centre left | Centre right | Right |
| --- | --- | --- | --- | --- |
| First | Lida, field botanist | Oskar, chief surveyor | Nels, packet pilot | Anja, botanical illustrator |
| Second | Ida, customs housekeeper | Silas, sounding assistant | Mara, customs examiner | Finn, steamer fitter |
| Third | Bela, collector of duties | Petra, nursery keeper | Linus, packet master | Rosa, porcelain painter |

Look at the pockets on the second and third rows. The steamer fitter's
spanners and the nursery keeper's seed packets need much the same apron.
The customs examiner keeps the seals to hand. The housekeeper carries
the keys. Compare [everyone together](art/strand-wardrobe/twelve.webp)
and [the same trades on cast seed 31](art/strand-wardrobe/other.webp).

## River Survey Corps

[![Survey major, river pioneer, landing rifleman and signals lieutenant](art/strand-wardrobe/corps.webp)](art/strand-wardrobe/corps.webp)

Start with the people who know the channel. The river pioneer carries
the sounding assistant's line, lead and marked staff into service.
Give the major a sword and a broad sash. Cross the rifleman's cotton
belts between the ammunition boxes and hang a sun curtain from the
back of the cap. Keep the sky visible through the open brass frame
of the lieutenant's sextant.

[![White Station, Ochre Bank and Blue Water, from top to bottom](art/strand-wardrobe/service.webp)](art/strand-wardrobe/service.webp)

**White Station** is the ordinary issue at customs. **Ochre Bank**
takes the party upriver and **Blue Water** suits a ship's company.
Keep the sun helmets, belts and instruments legible across all three.
These are wardrobe studies. The kit travels with each outfit. The
studies leave the town population, schedules and combat equipment alone.

## Fit and visit

Choose **Wardrobe → Village cast → Survey Strand** or **River Survey Corps**.
For Anja, compare **Outfit** and **Walk** with **Details** and **Portrait**.
Change a hat in the civilian wardrobe or the issue for the Corps and
save the choices separately.

In game on world seed 7 open **~ → Studies → Survey Strand residents**.
The number in the commands chooses a cast independently of the world
seed. Use `saved` for the cast from Wardrobe.

| Command | View |
| --- | --- |
| `chaos.dress rural 18 strand` | The first four at customs in Orchard Cross clothes |
| `chaos.dress utilitarian 18 strand` | Same people and camera, Railway Cut |
| `chaos.dress colonial 18 strand` | Same people and camera, Survey Strand |
| `chaos.dress colonial 18 green` | All twelve. Use `first`, `second` or `third` for four at a time |
| `chaos.dress colonial 18 lida-home` | Bungalow. Try `anja-home`, `oskar-home` and `rosa-home` for the folded parasol, survey office and fan |
| `chaos.dress colonial 18 anja-walk` | Along the street with the parasol open |
| `chaos.dress survey_corps saved green` | All four in the saved issue |
| `chaos.dress white-station 18 green` | Temporary issue. Also try `ochre-bank` and `blue-water` |
| `chaos.ivar off` | Clear the fitting |

## Rebuild

Use the [village workbench](orchard-wardrobe.md#rebuild) with the
[town](railway-wardrobe.md#refit-the-cuts) and [weather](porte-wardrobe.md#rebuild)
patterns. The [clothes](../scripts/atelier/resident/strand-tailor.mjs)
and [headwear](../scripts/atelier/resident/strand-hats.mjs) share the
[print blocks](../scripts/atelier/resident/strand-print.mjs).
Fit the [kit](../scripts/atelier/resident/strand-kit.mjs) and check
the [grip](../scripts/atelier/resident/strand-hand.mjs) on both clips
before publishing the pieces with their [recipes](../content/atelier/village/roster.json).

```sh
node scripts/atelier/resident/tailor.mjs strand
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --strand
node scripts/atelier/resident/stride.mjs
OPENBLAS_NUM_THREADS=1 python3 scripts/atelier/resident/bodies.py "$STUDIO" --trims strand
node scripts/atelier/resident/village.test.mjs
node authoring/tools/wardrobe/build.mjs
```

Use `--trims strand` when only this collection changed. Omit it after
changing body or hair inputs so all affected pieces are fitted again.
