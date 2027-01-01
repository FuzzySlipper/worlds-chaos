# Winter Porte dress

Open [Wardrobe](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe)
on cast seed **18**. Follow the same twelve adults from
[Orchard Cross](orchard-wardrobe.md) and [Railway Cut](railway-wardrobe.md)
into **Winter Porte**. Their faces, builds, heights and hair travel
with them. Clothes, hats and trade belong to the set. These are
fittings separate from the twenty people who live in the valley port.

[Compare the first four wearers in all three towns](art/porte-wardrobe/change.webp)
or [see the whole group on the frozen crossing](art/porte-wardrobe/twelve.webp).

## The customs quay

[![The three groups outside the customs house](art/porte-wardrobe/town.webp)](art/porte-wardrobe/town.webp)

Look for the shoulders first. The weight of a turned collar, a rolled
headcloth or a cloak caught up out of the spray should give the port
a different outline from the buttoned coats of Railway Cut. Use the
[harbour's colours](environment-art.md#the-winter-porte) in cloth.
Let the light break along a worn silk sash, a line of coins or a few
toggles. Save the richest combination for the silk market.

| Group | First | Second | Third | Fourth |
| --- | --- | --- | --- | --- |
| Customs and ferry | Lida, customs registrar | Oskar, harbour master | Nels, packet stoker | Anja, lamplighter |
| Baths and market | Ida, bathhouse keeper | Silas, imperial courier | Mara, silk mercer | Finn, ice pilot |
| Harbour households | Bela, shipowner | Petra, coffee house keeper | Linus, lighterman | Rosa, yalı hostess |

Open the [twelve portraits](art/porte-wardrobe/caps.webp) for the
close view. Use **Hats & bonnets** to inspect the back of the headcloth over
a bun or braids. Check the tassel from the wearer's left. In **Walk**,
watch the braid on the lower skirt cross the advancing knee. It
should turn in and out with the pleats.

## The Straits Guard

The [South Gate watch](watch-and-brigades.md) gives Sera the enlisted
coat and keys. Compare the watch with the four original service cuts
below. The same guide covers the missing quay trades and fire brigades.

[![Four service cuts in three palettes](art/porte-wardrobe/guard.webp)](art/porte-wardrobe/guard.webp)

From left to right, identify the **fleet commander** by the diagonal
sash and cap cords, the **quay sentry** by the slanted fastening and
fez, the **ice patrol** by the rows of cartridge cases above riding
boots, and the **lantern officer** by the loops over the long coat.
The brass diamond on the customs house returns on the cap plates,
throat pins and clasps. [See the four jackets up close](art/porte-wardrobe/detail.webp).

**Deep water** takes its green and red from the roofs and signal
cloth. **Ice road** pairs pale wool with dark wine facings.
**Imperial wine** gives the heavier parade coat a seam of old gold.
Select the whole issue at once. As at Railway Cut the game dyes
the cloth and cap band. Leather, pile, metal and woven motifs keep
their own paint. The fourth colour also picks out the crowns on
the sentries' fezzes.

[![Ice Road wool against the snow at Winter Porte](art/porte-wardrobe/ice.webp)](art/porte-wardrobe/ice.webp)

## See them in the game

On world seed **7**, open **~ → Studies → Winter Porte residents**.
The cast starts on the quay in the lived-in valley. The frozen
crossing uses the existing seasonal harbour study, with its own
customs house, ice, wayposts and passing sledge.

| Command | View |
| --- | --- |
| `chaos.dress winter_porte 18 green` | All twelve |
| `chaos.dress winter_porte 18 second` | Four at a time. Also try `first` and `third` |
| `chaos.dress winter_porte 18 oskar` | Portrait in the customs house |
| `chaos.dress winter_porte 18 lida-home` | Full-length indoor fit |
| `chaos.dress winter_porte 18 mara-path` | On the quay |
| `chaos.dress winter_porte 18 finn-walk` | Walk along the water |
| `chaos.dress quay_guard saved green` | The four guards in the saved issue |
| `chaos.dress deep-water 18 green` | Temporary issue. Also try `ice-road` or `imperial-wine` |
| `chaos.dress ice-road 18 ice` | Open the winter crossing with the Guard on the ice |
| `chaos.home seeded` | Leave the seasonal harbour and restore the original clearing |

In the frozen study the group commands use the ice. Individual
fittings still use the quay or the customs house. **End resident
study** (`chaos.ivar off`) takes the models out. **Leave the harbour
study** also puts the live towns back.

## Rebuild

Use the [village prerequisites](orchard-wardrobe.md#rebuild), the
[shared town patterns](railway-wardrobe.md#refit-the-cuts) and the
same two adult frames. The additional patterns come from
[Wandering's weather workbench](https://github.com/FuzzySlipper/rusty-wandering/tree/84e21840/authoring/assets/parahuman-work/metahuman-tailoring/fitted-weather).
For the two cape lengths its solve settles the layers underneath
first. [seatCape](https://github.com/FuzzySlipper/rusty-wandering/blob/84e21840/authoring/tools/people/cape.mjs)
fits the sector over the shoulders before painting. The pilot's
version omits the rucksack clearance. Preserve the original village
day dress and use its plain cut for the coffee house.

```sh
for cut in capote duster postrider wayfarer shearling hearth capelet; do
  node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" "$cut"
  node scripts/atelier/resident/separate.mjs "$STUDIO" "$WANDERING" "$cut"
done
node scripts/atelier/resident/separate.mjs "$STUDIO" "$WANDERING" rue --plain
node scripts/atelier/resident/tailor.mjs strait
node scripts/atelier/resident/millinery.mjs "$STUDIO" "$WANDERING" --porte
node scripts/atelier/resident/stride.mjs
python3 scripts/atelier/resident/bodies.py "$STUDIO"
node scripts/atelier/resident/village.test.mjs
```

[Port tailoring](../scripts/atelier/resident/porte-tailor.mjs)
lays the narrow bands on the actual triangulated cloth, interpolating
joint weights where the ribbon passes through a triangle. The
[hat patterns](../scripts/atelier/resident/porte-hats.mjs) use the
same pressed crown as the earlier hats. For a change to fastenings
or headwear alone, start at the corresponding fitting script. Retain
the processed cuts in `local/resident/village/<pattern>/plain.glb`.
Published meshes, the cloth palette and
[the roster](../content/atelier/village/roster.json) travel together.
