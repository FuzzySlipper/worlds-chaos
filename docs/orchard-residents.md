# Three faces at Orchard Cross

On seed 7 choose **~ → Studies → Orchard Cross residents**. Start with
**All three on the green**. From left to right are Pavel the potter,
[Ivar the mapmaker](mapmaker-study.md) and Marta the herbalist.

[![Pavel, Ivar and Marta outside the mapmaker’s cottage](art/orchard-cast/green.webp)](art/orchard-cast/green.webp)

Use the [grouped skin brush](portrait-paint.md). The cheek, forehead
and neck share an **8 mm** ground, with **4 mm** detail on the features,
hands and leather and **9 mm** on cloth. The same warm and cool steps that pick out Ivar’s lapels follow
the long gathers in Marta’s skirt. The green stone at her collar and two
brass rivets on Pavel’s apron are small solid fittings. Keep those accents
legible from the doorway. The broad panels of fabric carry no printed repeat.

| Marta in the stillroom | Pavel beside the wheel |
| --- | --- |
| [![Sage blouse, madder skirt and button boots](art/orchard-cast/stillroom.webp)](art/orchard-cast/stillroom.webp) | [![Faded blue shirt and apron marked with dried slip](art/orchard-cast/wheel.webp)](art/orchard-cast/wheel.webp) |
| [Collar and brooch](art/orchard-cast/pin.webp) · [Watch the skirt](art/orchard-cast/marta.mp4) | [Apron and straps](art/orchard-cast/shelves.webp) · [Watch the apron](art/orchard-cast/pavel.mp4) |

The stills above show the earlier face paint. Each walk is a
five-second recording from the game at 1920 × 1080 and 20 frames per second.

## Wardrobe

| Marta · Moss | Ivar · Hazel | Pavel · Umber |
| --- | --- | --- |
| [![Marta in the stillroom](art/orchard-eyes/marta-moss.webp)](art/orchard-eyes/marta-moss.webp) | [![Ivar by the hearth](art/orchard-eyes/ivar-hazel.webp)](art/orchard-eyes/ivar-hazel.webp) | [![Pavel in the pottery](art/orchard-eyes/pavel-umber.webp)](art/orchard-eyes/pavel-umber.webp) |

In [Asset Studio → People → Wardrobe](https://asset-studio.dragonden.stream/?p=worlds-chaos&tab=plugin%3Awardrobe),
choose **Eye studies** for these three portraits or **Village cast** for the
[twelve generated residents](orchard-wardrobe.md). In the studies,
use **Compare eyes** to try a colour on everyone. **Individual** returns
to your choices. Pick a swatch under a portrait to change that person.
**Save recipes** writes the assignments to the project's
[wardrobe](../content/atelier/wardrobe.json). The next game build reads
the file directly. You can change a choice without fitting a new head.

Open any portrait at actual size. The previews are lossless crops of
3840 × 2160 game frames. The pose is held for comparison. The hearth
can still flicker. From left to right below are **moss, hazel, umber,
slate and peat**.

[![Five paints on Marta, Ivar and Pavel](art/orchard-eyes/eye-paints.webp)](art/orchard-eyes/eye-paints.webp)

The [old pupil](art/orchard-eyes/marta-original.webp) occupied one
square on Marta's five-cell eye. Only a narrow strip showed between the
lids. The new [24 × 24 drawing](../scripts/atelier/resident/eye-paint.mjs)
gives the pupil a round edge, warms the whites, shades the top of the
iris and puts one light on the same side of both eyes. Keep the lower
edge soft enough to lose part of it against the lid.

For a new head, check the gaze straight on, in three-quarter view and
through a blink. Adjust `irisDropMm` in the fitting recipe if the glint
disappears behind the upper lid. Marta uses the centred drawing, Ivar
uses 1 mm and Pavel 0.65 mm. The fitted projection stays with the head
through every colour change.

## Visit the workrooms

| Command | View |
| --- | --- |
| `chaos.orchard marta home` | The stillroom between the hearth and the drying rack |
| `chaos.orchard pavel home` | The potter’s shelves and throwing wheel |
| `chaos.orchard marta portrait` | Close enough to see the eyes and the collar clasp |
| `chaos.orchard pavel path` | Daylight on the green |
| `chaos.orchard marta walk` | One crossing of the lane, then back to idle |
| `chaos.orchard all green` | All three at the same distance in sunlight |
| `chaos.eyes next` | Cycle each visible person's swatch in place |
| `chaos.eyes slate` | Try one named paint on everyone in view |
| `chaos.eyes 7` | Draw colours for this cast from a seed and each person's stable identity |
| `chaos.eyes recipe` | Restore the saved choices |
| `chaos.ivar off` | End the study and restore the ordinary equipment view |

Home, portrait, path and walk accept any of `marta`, `pavel` and `ivar`.
Repeat the walk command to restart it. The existing `chaos.ivar paint`,
`room` and `crunch` controls switch the finish on whoever is in view.
The two new homes use the [furnished Orchard Cross layouts](orchard-interiors.md).
The figures are an opt-in art study. They have no schedule, interactions
or saved identity. The crossing is a short animation test on level paving.

## How the clothes move

The [fitting](../scripts/atelier/resident/pack.mjs) uses the settled Studio
mesh and the garment parts that survive reduction. Wandering’s skirt and
apron tools transfer those parts to the legs. Keep the high part of the
skirt with the hips and share the lower folds between both knees. The
[gathers](../scripts/atelier/resident/trades.mjs) inform both the silhouette
and the darker channels of colour. The painted cloth stays attached to the
rig. There is no live cloth solve.

Pavel’s bib spreads under the neck loop. His two pale marks are dried clay
where his palms wipe the apron. The [metal fittings](../scripts/atelier/resident/fastenings.mjs)
inherit joint weights from the garment underneath. The [walk fit](../scripts/atelier/resident/walk.mjs)
uses the lowest boot sole at each pelvis key to correct the imported
stride. Check both directions of the swing, especially the rear boot
as it passes the hem. A free walk over steps and slopes still needs a
separate check before using these figures in the live town.

## Rebuild

To revise the common drawing or the three iris colours in a palette
(shadow, body, light), run `node scripts/atelier/resident/eye-paint.mjs`.
It writes one small PNG per palette in `content/atelier/eyes`. To update
Studio's portraits after a paint or fit change, capture the portrait
view for each swatch as `docs/art/orchard-eyes/<fit>-<paint>.webp`.
The current 504 × 648 crops start at (1706, 686) for Marta,
(1700, 710) for Ivar and (1686, 580) for Pavel.

Follow the [mapmaker prerequisites](mapmaker-study.md#rebuild-and-review).
The two recipes are [Marta](../scripts/atelier/resident/marta.json) and
[Pavel](../scripts/atelier/resident/pavel.json). From the Chaos root run

```sh
for resident in marta pavel; do
  node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" "$resident"
  node scripts/atelier/resident/pack.mjs "$STUDIO" "$WANDERING" "$resident"
done
node scripts/atelier/resident/paint.test.mjs
node scripts/atelier/resident/eyes.test.mjs
node scripts/atelier/resident/walk.test.mjs
```

Omitting the name still builds Ivar. Each fit has its own model, colour
atlas and dry hair tile in `content/atelier`. The wardrobe assembly keeps
the face morphs for blinks and speech, the idle and the walk.

### Casting more residents

Marta, Pavel and Ivar each keep a single fitted outfit. The
[village wardrobe](orchard-wardrobe.md) separates heads, hair and
clothing on two common frames. Keep the resolved paint ID with that
person when the roster becomes persistent. Changing jobs or outfits
should leave the gaze and colour alone.

This follows Wandering's [fitEyes](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/authoring/tools/people/irises.mjs),
[FittedWardrobe](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/src/CraftSurvive.Game/Modules/People/FittedWardrobe.cs)
and [Wardrobe plug-in](https://github.com/FuzzySlipper/rusty-wandering/blob/1d895ab1/authoring/tools/people/wardrobe/plugin.mjs).
Chaos knows the original globe vertices during [packing](../scripts/atelier/resident/eyes.mjs),
so it matches those directly. Both globes share material slot 4 ahead
of any metal fittings. Studio edits the small runtime catalogue directly
and uses captured game portraits for this first group of three.
