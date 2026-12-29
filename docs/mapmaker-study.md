# Ivar at Orchard Cross

One new adult resident to judge against the [six rural interiors](orchard-interiors.md).
On seed 7 choose **~ → Studies → Mapmaker study → By the hearth**. Allow a few
seconds for the district and figure to appear. Walk around him or use the
other viewpoints. [Watch the idle and blink in the game](art/mapmaker-study/ivar.mp4).

**Room light** is my starting choice for the next fitting. At the fireplace
the window side of the face stays cool, the ear picks up amber, and the
waistcoat still belongs with the painted dresser. Look at the light shirt
outside too. The plain finish loses some folds to the sun. The old portrait
treatment gives a stronger outline to the face but warms the fabric and
takes colour out of the fine checks.

## Compare the paint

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

The two additional seed 7 angles use `chaos.ivar cottage` followed by
`chaos.view -3112.75 -812.469 1.67 60 -5`, and `chaos.ivar path` followed
by `chaos.view -3112.813 -806.156 1.67 332 -8`. The study uses the landmark
positions in each house to place the figure, including rotated houses.
The third finish uses the cloth colour treatment without a second height
map. The room finish uses the [house lighting convention](../content/shaders/mapmaker.wgsl)
with the window and hearth positions for these two rooms.

## What is painted

Ivar uses the Victor base and a new [face and outfit recipe](../scripts/atelier/resident/ivar.json).
His longer nose, hollow temples and creases beneath the eyes are part of
the fit. The folded linen shirt has a fine pinstripe. Dark piping edges the
spruce tweed and picks out the slant of its pockets. Brass buttons keep
their own geometry. The oval bronze spectacle rims are fixed to the head,
with open centres so the eye paint and blink show through.

The reference is the Wandering Years
[resident fitting workflow](https://github.com/FuzzySlipper/rusty-wandering/blob/964d3c6f/authoring/tools/people/README.md).
In its `face-variety/Preparation.zip`, `build.mjs` supplies `stampDabs`
and `steppedLocks`. The cut brush tests contact on the mesh, then samples
the wet footprint in rest space. Its pitches are 3.85 mm on the face,
5 mm on other skin, 8.75 mm on cloth, 6.2 mm on leather and about 2.19 mm
on seams. Accent strokes get a finer grid. The drawn lids and lips stay
fine. The hair uses the split 32 × 52 dry brush with five levels of pickup.
There is no final pixel filter over the finished character.

[Chaos’s bake](../scripts/atelier/resident/bake.mjs) combines that brush with
the settled everyday trade pattern. The [packer](../scripts/atelier/resident/pack.mjs)
uses Studio’s character light copy, Wandering’s
[iris painter](https://github.com/FuzzySlipper/rusty-wandering/blob/964d3c6f/authoring/tools/people/irises.mjs)
and [surface whiskers](https://github.com/FuzzySlipper/rusty-wandering/blob/964d3c6f/authoring/tools/people/gear/whiskers.js).
Chaos keeps one complete figure. The [idle fitting](../scripts/atelier/resident/fit.mjs)
softens the grip and brings the elbows in. The head drives the short beard
and glasses in this standing study.

## Rebuild and review

Use Node 24, unzip, the two authoring checkouts with their assets installed,
and a WebGPU device for cloth. The study used Asset Studio `8508633` and
Wandering `964d3c6f`. Wandering’s private tailoring archives and Studio’s
MetaHuman study inputs stay in their authoring projects. From the Chaos root
run the following with absolute checkout paths.

```sh
npm ci --prefix scripts/atelier
node scripts/atelier/resident/bake.mjs "$STUDIO" "$WANDERING"
node scripts/atelier/resident/pack.mjs "$STUDIO" "$WANDERING"
```

The first command after installation writes the settled source, brush
maps and report under `local/resident/bake`. The second writes
`content/atelier/ivar.glb`, `ivar.png` and `ivar-dry.png`. The game loads
these only for the study. The supplied figure has 56,705 triangles including
the beard and wire frames, a 4096-square paint sheet and a 125-joint rig.

This is a visual fitting. Ivar has no collision, schedule, dialogue or
saved identity. The mapmaker’s original room, the three visitors and the
Winter Porte population keep their existing roles. Before using the outfit
in crowds, check the shirt against the waistcoat through a walk and sit.
The cloth solver still reported 20 layer intersections after settling, with
a maximum depth of about 21 mm. The beard edge is also quite coarse in
close view. A moving resident would need lighting that follows their
position and a separate distance model.
