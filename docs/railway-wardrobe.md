# A change at Railway Cut

See the [Porcelain Folk](porcelain.md) to keep the same railway clothes
and try four glazes on the faces, or visit Lida at the ticket window.

Open [Wardrobe](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe)
on cast seed 18. Switch from **Orchard Cross** to **Railway Cut**.
The same twelve adults keep their faces, hair, builds, heights and
whiskers. Their work, clothes and hats change. This is a fitting
study in the [station yard and waiting room](railway-interiors.md).
The cast has no simulation duties or saved positions.
For the same twelve in a different climate and the same four service
wearers on the ice, switch to [Winter Porte](porte-wardrobe.md).

[Compare the first four outfits in both towns](art/railway-wardrobe/change.webp)
or [see the twelve together at street distance](art/railway-wardrobe/exchange.webp).

[![The twelve in station dress](art/railway-wardrobe/town.webp)](art/railway-wardrobe/town.webp)

## Reading the street

Look at Oskar's watch chain, the length of Bela's frock coat and
the boots on Finn. Give the railway a respectable public face and
leave room in the sleeves for the people who handle the luggage.
The carriage mantle and the long pelisse give different outlines
even at a distance. A bow at the neck and a few flashes of brass
are enough close up. Keep the large areas of wool quiet.

The order matches the [village](orchard-wardrobe.md). The jobs stay
put across seeds. A job can have more than one cut.

| Group | First | Second | Third | Fourth |
| --- | --- | --- | --- | --- |
| Station | Lida, station mistress | Oskar, chief engineer | Nels, weighmaster | Anja, telegrapher |
| Train crew | Ida, lodging house keeper | Silas, conductor | Mara, works secretary | Finn, porter |
| Freight | Bela, railway director | Petra, booking clerk | Linus, freight broker | Rosa, draughtswoman |

[![Lida beside the telegraph office in the waiting room](art/railway-wardrobe/waiting.webp)](art/railway-wardrobe/waiting.webp)

## One issue of cloth

Choose **Railway garrison** and switch between **Midnight**, **Madder**
and **Fir**. All four wearers change together. The figures are the same
people in all three rows. The colours are trials, open to revision.

[![Four uniforms shown in three issues of cloth](art/railway-wardrobe/colours.webp)](art/railway-wardrobe/colours.webp)

| Wearer | Look for |
| --- | --- |
| Oskar, staff | Double row of buttons, broad service cap and sash over a greatcoat |
| Nels, line infantry | Tall shako and buff crossbelt against a plain tunic |
| Silas, mounted rifles | Low forage cap, braided breast, breeches and tall boots |
| Mara, signals | Long divided coat over a skirt, service ribbons and a leather strap |

[Compare caps, collar tabs and crossbelts up close](art/railway-wardrobe/details.webp)
and [check the coats and skirt in profile during a stride](art/railway-wardrobe/motion.webp).

**Choose the colours together and apply them at runtime.** In the
[roster](../content/atelier/village/roster.json), each palette specifies
the coat, shirt, trousers or skirt, then the facing. The cap crown and
band share the coat and facing colours. Three-colour village palettes
use the lower garment colour for any extra trim. Buckles, straps,
visors and buttons keep their own paint. A new issue only needs a
palette entry and its name in `sets.garrison.liveries`.

The light cloth underneath still has the warm and cool steps of the
[fold painting](portrait-paint.md). The game multiplies by the dye in
linear light. Save a separate mesh for a change of silhouette or
equipment. The four military cuts share the civilian cloth atlases,
including the long coat and riding habit, and use one additional
[trim sheet](../content/atelier/village/trims.png).

## Compare and save

- **Next cast** changes the wearers. Pin a build, face or hairstyle to
  follow that person across the sets. A hat or coat pin belongs to the
  current set. A regiment shares a single livery.
- **Save cast** writes those choices. The game sees them on the next
  build. Choosing a livery in the console is a temporary fitting.
- In the game on world seed 7, open **~ → Studies → Railway Cut residents**.
  For individual looks use the commands below. The panes of the ticket
  office and the white shirtfront make a useful pair of light references.

| Command | View |
| --- | --- |
| `chaos.cast 18 green` | Orchard Cross |
| `chaos.dress utilitarian 18 green` | All twelve outside the station |
| `chaos.dress utilitarian 18 first` | First group of four. Also try `second` and `third` |
| `chaos.dress utilitarian 18 lida-home` | Waiting room |
| `chaos.dress utilitarian 18 bela` | Portrait |
| `chaos.dress garrison saved green` | Saved livery and cast |
| `chaos.dress fir 18 green` | One issue. Also try `midnight` and `madder` |
| `chaos.dress midnight 18 nels-walk` | Infantry across the yard. Use `nels-path` for an outdoor fitting |
| `chaos.ivar off` | Leave the study |

## Refit the cuts

Start with the [Orchard Cross prerequisites and heads](orchard-wardrobe.md#rebuild).
The new [pattern list](../scripts/atelier/resident/neighbours.mjs)
uses the adult frames and the fitted jackets, everyday and weather sets
from [Wandering's tailoring studies](https://github.com/FuzzySlipper/rusty-wandering/tree/53c843a0/authoring/assets/parahuman-work/metahuman-tailoring).
[fitOuter](https://github.com/FuzzySlipper/rusty-wandering/blob/53c843a0/authoring/tools/people/coat.mjs)
supports the hem over the layers below. The
[cap blocks](https://github.com/FuzzySlipper/rusty-wandering/blob/53c843a0/authoring/tools/people/gear/millinery.js)
supply the fitted bands. Chaos uses its own
[service caps](../scripts/atelier/resident/hats.mjs) and
[tailoring pass](../scripts/atelier/resident/tailor.mjs) for neckwear,
watch guards, turned cuffs, buttoned fronts and belts.

```sh
for cut in merchant formal reefer warden greatcoat habit pelisse mantle; do
  node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" "$cut"
  node scripts/atelier/resident/separate.mjs "$STUDIO" "$WANDERING" "$cut"
done
node scripts/atelier/resident/tailor.mjs
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --service
node scripts/atelier/resident/stride.mjs
python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
```

Keep the plain fits in `local/resident/village/<cut>/plain.glb` for
iteration. Pass one or more pattern names to `tailor.mjs` to refresh
only their civilian and military variants, then run stride and publish
bodies. A palette edit needs no new mesh or texture.
