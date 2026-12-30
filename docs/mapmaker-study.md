# Ivar at Orchard Cross

One new adult resident to judge against the [six rural interiors](orchard-interiors.md).
On seed 7 choose **~ → Studies → Mapmaker study → By the hearth**. Allow a few
seconds for the district and figure to appear. Walk around him or use the
other viewpoints. Compare him with [Marta and Pavel](orchard-residents.md)
on the green.

## Stepped colour by the hearth

The [current portrait](art/orchard-eyes/ivar-hazel.webp) has grouped
skin and hazel eyes. The pictures below record the earlier cloth trials.
The features, beard, hands and leather keep the **4 mm** brush. The folds
and dye on the shirt, waistcoat and trousers use **9 mm** marks. Watch
how the blue in the shadow by the pocket gives way to sage on the
shoulder. The shirt turns from warm cream to grey at the elbow.

[![Ivar by the fire in spruce wool and warm linen](art/mapmaker-study/stepped-wool.png)](art/mapmaker-study/stepped-wool.png)

Compare the [4 mm folds](art/mapmaker-study/folds.webp),
[9 mm folds alone](art/mapmaker-study/coarser-folds.webp) and
[9 mm with stepped colour](art/mapmaker-study/stepped-dye.webp).
Enlarging the marks breaks up the creases. The change in colour
across the open areas helps the wool sit beside the painted skin.
At 12.5 mm the sharp turns of the linen collar started to disappear.

## Earlier plain cloth trial

Look first from the doorway. The buttons and turned lapels should tell
you what Ivar is wearing. Up close, the sleeve gathers into a few
shadows at the elbow. Leave the rest of the linen open to the light.

[![The mapmaker in plain spruce wool and linen](art/mapmaker-study/plain-wool.png)](art/mapmaker-study/plain-wool.png)

The [first-person sleeve](../scripts/atelier/sleeve.mjs) was the reference.
The [equipment colours](../scripts/atelier/workshop.mjs) put most of the
interest at the cuff and glove. Here it falls on the face and glasses.
This trial kept the fitted beard and used **4 mm** for skin and clothes.
On a plain panel many neighbouring cells carried exactly the same colour.

Compare [herringbone](art/mapmaker-study/print.webp),
[plain dye](art/mapmaker-study/dye.webp) and
[fold shadows](art/mapmaker-study/folds.webp). These are lossless crops
from the same camera with the same 4 mm face, pose and fitted geometry.
The current study builds on the fold shadows and keeps Ivar's idle and blink.

## Earlier brush sizes on printed cloth

The first fitting used a striped shirt and spruce herringbone.
It used **5 mm** on the resting surface. The wool changes colour more
often while the face holds longer planes.

| By the fire | Outside the cottage |
| --- | --- |
| [![Hearth light on the beard, linen and tweed](art/mapmaker-study/fireside.png)](art/mapmaker-study/fireside.png) | [![The same head and waistcoat in sunlight](art/mapmaker-study/daylight.png)](art/mapmaker-study/daylight.png) |

Open the crops at actual size. Each comes straight from a 3840 × 2160
world frame. In the pitch trial the body, pose, UVs and camera stayed
fixed. The left and right halves of each pair come from the same frame.
The hearth can flicker slightly between frames.

- [4 mm](art/mapmaker-study/pitch-4.png) keeps the clearest turn of the lip and more small marks in the skin.
- [5 mm](art/mapmaker-study/pitch-5.png) groups the cheek colour while keeping the seam of the mouth and the dark turn of the collar.
- [6.25 mm](art/mapmaker-study/pitch-625.png) makes the brows and bridge of the nose start to join into bars.

Change `clothPitchMm` in the [recipe](../scripts/atelier/resident/ivar.json)
to try another cloth scale. `pitchMm` controls the rest of the figure
and supplies the default when `clothPitchMm` is omitted.
A new cloth simulation can move the folds a little. Keep a settled
fitting for a controlled comparison.

## Earlier lighting study

The [idle and blink](art/mapmaker-study/ivar.mp4) and the six rows below
show the original separate whiskers and mixed brush pitches. Use these
720p captures for the lighting comparison. For the current paint use the
lossless crops above.

One rig, one set of brush marks and the same camera within each row. Captured
in fine weather at `chaos.sun 102 46`. Two fixed steps separate adjacent
captures so the idle, blink and hearth can move slightly. Open any view for
the original 1280 × 720 frame.

| View | Brush paint | Room light | Full crunch |
| --- | --- | --- | --- |
| By the fire | [![By the fire · paint](art/mapmaker-study/detail-paint.jpg)](art/mapmaker-study/detail-paint.jpg) | [![By the fire · room](art/mapmaker-study/detail-room.jpg)](art/mapmaker-study/detail-room.jpg) | [![By the fire · crunch](art/mapmaker-study/detail-crunch.jpg)](art/mapmaker-study/detail-crunch.jpg) |
| Conversation | [![Conversation · paint](art/mapmaker-study/portrait-paint.jpg)](art/mapmaker-study/portrait-paint.jpg) | [![Conversation · room](art/mapmaker-study/portrait-room.jpg)](art/mapmaker-study/portrait-room.jpg) | [![Conversation · crunch](art/mapmaker-study/portrait-crunch.jpg)](art/mapmaker-study/portrait-crunch.jpg) |
| Doorway | [![Doorway · paint](art/mapmaker-study/cottage-paint.jpg)](art/mapmaker-study/cottage-paint.jpg) | [![Doorway · room](art/mapmaker-study/cottage-room.jpg)](art/mapmaker-study/cottage-room.jpg) | [![Doorway · crunch](art/mapmaker-study/cottage-crunch.jpg)](art/mapmaker-study/cottage-crunch.jpg) |
| Across the mill | [![Across the mill · paint](art/mapmaker-study/survey-paint.jpg)](art/mapmaker-study/survey-paint.jpg) | [![Across the mill · room](art/mapmaker-study/survey-room.jpg)](art/mapmaker-study/survey-room.jpg) | [![Across the mill · crunch](art/mapmaker-study/survey-crunch.jpg)](art/mapmaker-study/survey-crunch.jpg) |
| In sunlight | [![In sunlight · paint](art/mapmaker-study/linen-paint.jpg)](art/mapmaker-study/linen-paint.jpg) | [![In sunlight · room](art/mapmaker-study/linen-room.jpg)](art/mapmaker-study/linen-room.jpg) | [![In sunlight · crunch](art/mapmaker-study/linen-crunch.jpg)](art/mapmaker-study/linen-crunch.jpg) |
| From the path | [![From the path · paint](art/mapmaker-study/path-paint.jpg)](art/mapmaker-study/path-paint.jpg) | [![From the path · room](art/mapmaker-study/path-room.jpg)](art/mapmaker-study/path-room.jpg) | [![From the path · crunch](art/mapmaker-study/path-crunch.jpg)](art/mapmaker-study/path-crunch.jpg) |

## Try it in the valley

| Command | Result |
| --- | --- |
| `chaos.ivar cottage` | Stand in the doorway facing Ivar and the fire. |
| `chaos.ivar portrait` | Approach him at eye height with the normal game lens. |
| `chaos.ivar survey` | Look across the surveyor’s relief model towards the window. |
| `chaos.ivar path` | Check his full height and silhouette outside the cottage. |
| `chaos.ivar paint` | Show the baked brushwork with standard scene lighting. |
| `chaos.ivar room` | Use window and hearth bounce inside, sun outside and a light value step. |
| `chaos.ivar crunch` | Use the original cottage portrait shader on the painted face and clothes. |
| `chaos.ivar off` | Release the study and return to the ordinary weapon view. |

To reproduce the views, use seed 7, fine weather and `chaos.sun 102 46`.
Indoors use `chaos.ivar portrait` followed by
`chaos.view -3112.937 -812.281 1.67 55 -17`. For the three cloth samples use
`chaos.view -3113.5625 -812.4375 1.67 74 -25`. Outside use `chaos.ivar path`
and `chaos.view -3112.813 -806.156 1.67 332 -11`. The study uses the landmark
positions in each house to place the figure, including rotated houses.
The third finish uses the cloth colour treatment without a second height
map. The room finish uses the [house lighting convention](../content/shaders/mapmaker.wgsl)
with the window and hearth positions for these two rooms.

## What is painted

Ivar uses the Victor base and a new [face and outfit recipe](../scripts/atelier/resident/ivar.json).
His longer nose, hollow temples and creases beneath the eyes are part of
the fit. The shirt is warm linen and the waistcoat is spruce wool. Brass
buttons keep their own geometry. The oval bronze spectacle rims are fixed to the head,
with open centres so the eye paint and blink show through.

The [bake](../scripts/atelier/resident/bake.mjs) uses Wandering’s fitting
workbench and stepped hair brush. The [surface painter](../scripts/atelier/resident/paint.mjs)
gives Studio one sample per [resting cell](../scripts/atelier/resident/cells.mjs)
before painting begins. Two UV islands can share a cell, while opposite
sides of a fold can keep different colours.
The hair tile approximates the pitch over its repeating locks. The
[eye paint](orchard-residents.md#wardrobe) has its own scale. Ivar’s
iris sits 1 mm lower on the globe to keep the glint visible under his
lid and behind the wire frames.

For unprinted garments the [fold painter](../scripts/atelier/resident/folds.mjs)
reads the curvature of the settled fabric and how sheltered each fold is.
The raised lapels, button strip and pocket flaps cast short shadows on
the panel beneath them. Starting with the outfit dye, the painter steps
brightness and warmth separately. Broad colour changes follow height,
surface direction and exposure. Smaller groups of marks break the
edges of those transitions. All are baked in the resting pose, so they
move with the fabric. Giving a garment an explicit print or trim still
selects the Studio stencil painter.

The [cropped beard](../scripts/atelier/resident/beard.mjs) uses the same
pattern for the pigment on the cheek and the small change of silhouette
under the jaw. The face carries both. The moustache turns down towards
the mouth corners and leaves the lip seam free. This fit depends on
Ivar’s landmarks. Check the profile and a speaking pose before adapting
it to another head or a longer beard.

The [packer](../scripts/atelier/resident/pack.mjs) uses Studio’s light copy
with face cleanup off and [point sampling](../scripts/atelier/resident/point.mjs)
for the atlas. The 4096-square sheet holds the stepped edges around
curved surfaces. The [game](../src/Chaos/Field/OrchardSitter.cs) binds
the atlas, lock tile and eye paint with `TextureFilter.Nearest` for all
three finishes. No mip blending. Check for shimmer on the edges from
the doorway when moving. The [idle fitting](../scripts/atelier/resident/fit.mjs)
softens the grip and brings the elbows in.

## Rebuild and review

Use Node 24, unzip, the two authoring checkouts with their assets installed,
and a WebGPU device for cloth. The study used Asset Studio `917cc5c` and
Wandering `29d7ffee`. Wandering’s private tailoring archives and Studio’s
MetaHuman study inputs stay in their authoring projects. From the Chaos root
run the following with absolute checkout paths.

```sh
npm ci --prefix scripts/atelier
node scripts/atelier/resident/paint.test.mjs
node scripts/atelier/resident/eye-paint.mjs
node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING"
node scripts/atelier/resident/pack.mjs "$STUDIO" "$WANDERING"
node scripts/atelier/resident/eyes.test.mjs
```

`bake.mjs` writes the settled source, brush maps and report under
`local/resident/bake`. The packer writes
`content/atelier/ivar.glb`, `ivar.png` and `ivar-dry.png`. The game loads
these only for the study. The supplied figure has about 47,500 triangles including
the beard and wire frames, a 4096-square paint sheet and a 125-joint rig.

This is a visual fitting. Ivar has no collision, schedule, dialogue or
saved identity. The mapmaker’s original room, the three visitors and the
Winter Porte population keep their existing roles. Before using the outfit
in crowds, check the shirt against the waistcoat through a walk and sit.
This cloth solve reported 17 layer intersections with a maximum depth of
about 17 mm. A moving resident will also need lighting that follows their
position and a separate distance model.
