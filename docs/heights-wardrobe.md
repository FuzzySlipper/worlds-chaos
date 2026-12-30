# Painted Heights at the dye court

Start with the two women at the dyeworks. Lida can show a customer the
finished cloth without taking it off. Anja has to untangle a skein,
so her sleeves stop above the elbow. They wear the same colours in
the samples at their belts.

[![The master dyer, cacao accountant, mason and yarn grader outside the dye works](art/heights-wardrobe/street.webp)](art/heights-wardrobe/street.webp)

## Cut from the loom

The [terraced city](environment-art.md#painted-heights) draws on Maya
architecture. For the clothes, imagine a separate Inka weaving tradition
still setting the terms of dress in an independent industrial town.
The combination and the trades here belong to Chaos.

The Met's [tapestry tunic](https://www.metmuseum.org/art/collection/search/751901)
has a slit formed in the weaving and a deep red yoke. Keep that uninterrupted
field over both shoulders. Fit the sleeves beneath it, put a standing
collar around the slit and let a long coat part over the boots. On the
accountant, leave the chest dark and plain below the yoke. The important
work is at his waist.

The Met describes how [pins hold a wrap and shoulder cloth](https://www.metmuseum.org/art/collection/search/315606).
Here, use two pins where the working dress folds over the shoulders.
Run its tucked edge down the skirt to the hem band. Give the heavier
mantle one large pin. On the keeper of rain, lift it a little off centre
so the graduated blue-green steps can run across the breast.

[![Lida, Oskar and Anja above Petra, Mara and Rosa](art/heights-wardrobe/caps.webp)](art/heights-wardrobe/caps.webp)

The broad weaves have eleven rows. A handbreadth of cloth lets a single
stitch land at about the same scale as a painted fold. Keep the shading
on those steps. Look for the diamond on the cloth hanging behind Anja,
the stair over the rain pipes and the two changes of direction in Rosa's
woven border. The weaver has the most intricate hem in the square.

## Twelve adults, four workplaces

[![Three groups of four in front of the dyeworks](art/heights-wardrobe/makers.webp)](art/heights-wardrobe/makers.webp)

| Group | Left | Centre left | Centre right | Right |
| --- | --- | --- | --- | --- |
| First | Lida, master dyer | Oskar, cacao accountant | Nels, rain court mason | Anja, yarn grader |
| Second | Ida, weigh house clerk | Silas, dispatch runner | Mara, keeper of rain | Finn, vat tender |
| Third | Bela, cacao factor | Petra, signal clerk | Linus, incline brakeman | Rosa, pattern weaver |

[![Inside the dyeworks, exchange, rain court and signal house](art/heights-wardrobe/work.webp)](art/heights-wardrobe/work.webp)

Follow [the accountant and the dyer across the square](art/heights-wardrobe/crossing.mp4).
The exchange issues a little rail for counting deliveries, inspired
by the [knotted records described by the National Museum of the American Indian](https://americanindian.si.edu/inkaroad/pdf/inka-teachers-guide.pdf#page=6).
Nine cords hang from it in three bunches. Each has a pivot on the
pelvis with its own timing in the standing and walking clips. The
whole rail shifts with the fit of the coat. The knots are a visual
detail and carry no game state.

## Terrace Guard

[![Four uniforms in rampart red, snowline wool and night watch blue](art/heights-wardrobe/guard.webp)](art/heights-wardrobe/guard.webp)

Snowline, the pale middle row, is the ordinary issue.
From left to right, the battery commander, gun captain, gate rifleman
and signal officer. Keep the two rows of dark and light squares easy to
see at a distance. The officers wear them across the shoulders and the
other two across the chest. Up close, compare the number of slots in
the brow plate, the gun captain's tool loop and the dispatch tucked in
the signal officer's pouch. Change the coat and its facings together
with the cap. Leave the check, leather and brass in their own colours.

## Fit and visit

In **Wardrobe → Village cast**, choose **Painted Heights** or **Terrace
Guard**. Seed 18 wears all twelve civilian cuts and hats. Try seed 31
for a [second cast](art/heights-wardrobe/other.webp). The job keeps its
tools. The cast seed can change the dye, headwear and wearer. Use
**Details** to see the counting cords, **Walk** to check a hem and
**Hats & bonnets** to try a different fold.

In game use **~ → Studies → Painted Heights residents** on world seed
7. The study borrows the [four working rooms](heights-rooms.md) in
the valley. The cast seed after the set name is independent of the
world seed. These are temporary fittings. The town's population and
schedules stay unchanged.

| Command | View |
| --- | --- |
| `chaos.dress heights 18 green` | [All twelve](art/heights-wardrobe/twelve.webp) on the landing |
| `chaos.dress heights 18 first` | A group of four. Try `second` or `third` |
| `chaos.dress heights 18 lida-home` | Samples and hanging cloth. Also try `oskar-home`, `mara-home` and `petra-home` |
| `chaos.dress heights 18 anja` | Portrait at the dye works |
| `chaos.dress heights 18 oskar-walk` | Three strides in front of the dye works |
| `chaos.dress terrace_guard saved green` | The four uniforms using Wardrobe's current seed and issue |
| `chaos.dress rampart 18 green` | One issue for this visit. Also try `snowline` and `nightwatch` |
| `chaos.ivar off` | End the fitting |

## Rebuild

Keep the plain [village](orchard-wardrobe.md#rebuild),
[town](railway-wardrobe.md#refit-the-cuts) and
[weather](porte-wardrobe.md#rebuild) patterns. The
[cut](../scripts/atelier/resident/terrace-tailor.mjs),
[tools](../scripts/atelier/resident/terrace-tools.mjs) and
[headwear](../scripts/atelier/resident/terrace-hats.mjs) share a
[weaving chart](../scripts/atelier/resident/terrace-weave.mjs).
Publish the fitted pieces with their [recipes](../content/atelier/village/roster.json).

```sh
node scripts/atelier/resident/tailor.mjs terrace
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --terrace
node scripts/atelier/resident/stride.mjs
OPENBLAS_NUM_THREADS=1 python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
```
