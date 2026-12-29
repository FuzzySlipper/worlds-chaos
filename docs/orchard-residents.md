# Three faces at Orchard Cross

On seed 7 choose **~ → Studies → Orchard Cross residents**. Start with
**All three on the green**. From left to right are Pavel the potter,
[Ivar the mapmaker](mapmaker-study.md) and Marta the herbalist.

[![Pavel, Ivar and Marta outside the mapmaker’s cottage](art/orchard-cast/green.webp)](art/orchard-cast/green.webp)

The shared brush scale is **4 mm** on faces, hands and leather and **9 mm**
on cloth. The same warm and cool steps that pick out Ivar’s lapels follow
the long gathers in Marta’s skirt. The green stone at her collar and two
brass rivets on Pavel’s apron are small solid fittings. Keep those accents
legible from the doorway. The broad panels of fabric carry no printed repeat.

| Marta in the stillroom | Pavel beside the wheel |
| --- | --- |
| [![Sage blouse, madder skirt and button boots](art/orchard-cast/stillroom.webp)](art/orchard-cast/stillroom.webp) | [![Faded blue shirt and apron marked with dried slip](art/orchard-cast/wheel.webp)](art/orchard-cast/wheel.webp) |
| [Collar and brooch](art/orchard-cast/pin.webp) · [Watch the skirt](art/orchard-cast/marta.mp4) | [Apron and straps](art/orchard-cast/shelves.webp) · [Watch the apron](art/orchard-cast/pavel.mp4) |

Compare the [portrait and cloth brush trials](portrait-paint.md) on all
three faces at the same poses.

The stills are unscaled crops of 3840 × 2160 world frames. Each walk is a
five-second recording from the game at 1920 × 1080 and 20 frames per second.

## Visit the workrooms

| Command | View |
| --- | --- |
| `chaos.orchard marta home` | The stillroom between the hearth and the drying rack |
| `chaos.orchard pavel home` | The potter’s shelves and throwing wheel |
| `chaos.orchard marta portrait` | Close enough to see the eyes and the collar clasp |
| `chaos.orchard pavel path` | Daylight on the green |
| `chaos.orchard marta walk` | One crossing of the lane, then back to idle |
| `chaos.orchard all green` | All three at the same distance in sunlight |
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

Follow the [mapmaker prerequisites](mapmaker-study.md#rebuild-and-review).
The two recipes are [Marta](../scripts/atelier/resident/marta.json) and
[Pavel](../scripts/atelier/resident/pavel.json). From the Chaos root run

```sh
for resident in marta pavel; do
  node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" "$resident"
  node scripts/atelier/resident/pack.mjs "$STUDIO" "$WANDERING" "$resident"
done
node scripts/atelier/resident/paint.test.mjs
node scripts/atelier/resident/walk.test.mjs
```

Omitting the name still builds Ivar. Each fit has its own model, colour
atlas and dry hair tile in `content/atelier`. The wardrobe assembly keeps
the face morphs for blinks and speech, the idle and the walk.
