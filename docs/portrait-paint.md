# Orchard Cross portrait trials

The [three residents](orchard-residents.md#wardrobe) now wear **Grouped**
skin and the original **9 mm** plain cloth. Grouping the cheeks brought
the face closer to the cloth. The extra fabric tones made little
difference in the rooms. These comparisons predate the new eye paint.

## Brushwork

Each strip reads **Original · Quiet · Grouped · Cut**, left to right.
Open a strip at actual size. The clothes are the same in all four views.

[![Marta in the stillroom, four face treatments](art/portrait-paint/marta.webp)](art/portrait-paint/marta.webp)

On Marta, follow the colour from the lower lid to the side of the nose.
Quiet reduces the broken colour but leaves fairly conspicuous freckles.
Grouped lets the warmth hold across more of the cheek.

[![Ivar by the hearth, four face treatments](art/portrait-paint/ivar.webp)](art/portrait-paint/ivar.webp)

On Ivar, compare the neck with the shirt opening. The broad ground
carries the light down from the jaw. The hardest step in Cut can
leave a band across the forehead. The beard stays attached to the jaw.

[![Pavel at the pottery, four face treatments](art/portrait-paint/pavel.webp)](art/portrait-paint/pavel.webp)

Pavel is a good check on how much shadow the bridge and the sockets
need. Keep the turn under the eye and the warm plane of the cheek.
Check that the jaw still rounds into the neck.

## Cloth and skin together

Each of these wider strips reads **Original · Extra cloth tones · Grouped face · Both**.
The second and fourth use the same 9 mm fabric marks, with intermediate
steps in brightness and hue and another broad wash across each panel.

[![Marta’s blouse and collar](art/portrait-paint/marta-cloth.webp)](art/portrait-paint/marta-cloth.webp)
[![Ivar’s wool and linen](art/portrait-paint/ivar-cloth.webp)](art/portrait-paint/ivar-cloth.webp)
[![Pavel’s shirt and apron](art/portrait-paint/pavel-cloth.webp)](art/portrait-paint/pavel-cloth.webp)

The captures use the same settled clothes, mesh, pose, camera and
room finish within each strip. The hearth can flicker between frames.
Each panel is a lossless crop of a 3840 × 2160 world frame.

## Trying a treatment

The optional last argument of the [resident bake](../scripts/atelier/resident/bake.mjs)
chooses a treatment. Omit it for grouped skin and plain folds. For example,
after the [authoring setup](mapmaker-study.md#rebuild-and-review), run

```sh
node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING" marta grouped
```

The bake writes to the local fitting folder. Packing the resulting
figure replaces that resident’s game assets. As with the original
fitting, rerunning the cloth solver can move a fold.

| Argument | Skin | Cloth |
| --- | --- | --- |
| `current` | Original 4 mm painter, saved under its trial name | Original |
| `quiet` | Wider brushes, less dry pigment and weaker accents | Original |
| `grouped` | 8 mm ground mixed into the 4 mm paint on the head and neck | Original |
| `cut` | More of the broad ground and harder light steps | Original |
| `cloth` | Original | Extra tones |
| `balance` | Grouped | Extra tones |

The [portrait rules](../scripts/atelier/resident/portrait.mjs) use the
fitted eyes, nose and mouth to keep the finer brush where features turn
tightly. Grouped and Cut deposit the same base strokes on both grids in
the resting pose. The drawn lines stay on the fine grid. The skin brush
also affects visible hands, but the broad ground fades out below the neck.
All versions retain point sampling. The wardrobe chooses the eyes separately.
