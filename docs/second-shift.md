# Second shift

The fitter still carries a spanner and still pushes his safety glasses
up out of the way. The same office issues the apron, the cap and the
little enamel three on his chest. Keep that continuity with the
[living staff](register-wardrobe.md). A person arriving in town might
recognise the job a second before they notice the hands.

[![Two pipe fitters outside the engine hall](art/second-shift/pair.webp)](art/second-shift/pair.webp)

[Watch the walk and two revolutions inside the engine hall](art/second-shift/inside.mp4).
Thirteen seconds of game time at 15 frames per second. The first shot
shows the stride and the other two show the same fitting from either
side of the handle. The copper arm passes across the foreground on the
last turn.

## From the ledgers

[![Fitter, boiler tender, inspector and conduit sapper](art/second-shift/second.webp)](art/second-shift/second.webp)

**Fitter.** Let the goggles sit on the cap. The glasses belong to
his occupation and the open sockets belong to his face. Leave them
empty. The light in this room belongs to the machinery.

**Boiler tender.** A slightly longer face under a low roll of wool.
The leather at the front is dark with soot. Check the finger bones
against that apron and the light floor.

**Inspector.** Leave the high forehead uncovered. The counter from
the day shift is still ticking. At a distance the repeated reading on
his harness is a bigger movement than anything in his face.

**Sapper.** A broad jaw, the green of the [Works Reserve](register-wardrobe.md#works-reserve)
and an iron seam over the helmet. Use this one to judge the silhouette
[through the end window](art/second-shift/window.webp).
The [Sixth Regiment](sixth-regiment.md) adds field equipment, enlisted
and officer distinctions, a march and a salute on this same rig.

[![The faces at speaking distance](art/second-shift/looks.webp)](art/second-shift/looks.webp)

## Bone in the same light as wool

[![The first pale fitting and the weathered version](art/second-shift/face.webp)](art/second-shift/face.webp)

On the left, a first look at the proportions in the hall. On the right,
the deeper values leave the front of the jaw and the clean edge of the
brow in the light. The two frames also catch different phases of the
moving light. Keep the cheek, temple and sockets cool. Leave a little
warmth between the teeth and on the ends of the fingers. Let a joint
interrupt the light. Keep the jaw seated. A deliberate grin, chatter
on each step or a luminous eye would have a very different effect.

[![The fitter at the pressure gallery](art/second-shift/worker.webp)](art/second-shift/worker.webp)

The [geometry](../scripts/atelier/resident/operator/anatomy.mjs) uses
22 skull bones, 28 teeth, seven cervical vertebrae and the paired
forearms and hands. Each piece is assigned to one existing joint.
The same adult rig bends the cloth. There is no human skin inside the
sleeves, no face under the skull and no extra skeleton model hidden
under the shirt. Only the exposed anatomy and enough overlap inside
the clothing are built. The jaw stays with the head.

The [paint](../scripts/atelier/resident/operator/bone-paint.mjs) starts
with light sampled from 84 directions. Project each surface onto its
broadest plane in the rest pose. Keep the steps about 3 mm across on
the skull, 2.6 mm on the hands and 1.65 mm on teeth. The texels belong
to the model and travel with it. Use the same point sampling and room
shader as the other residents.

## An operator at a bay

[![A shift at the winding key](art/second-shift/spindle.webp)](art/second-shift/spindle.webp)

The [four drives](../src/Chaos/Voxels/ShiftMotion.cs) already turn at
one revolution per four seconds. The removable winding key slips over
the axle on the aisle side of the guard. The [working clip](../scripts/atelier/resident/operator/winding.mjs)
bakes a two-link reach with planted feet, a small lean and a delayed
turn of the head. The fingers wrap the 36 mm grip individually.
Use the hall's presentation time, direction and phase at each bay.
Keep the actor's idle offset out of that calculation.

The four figures are fittings on one shared adult frame with different
head shapes and garment builds. They appear only on request. They have
no schedules or collision and do not affect the population, saved game,
work output or damage state. The mechanisms still turn without them.
The key leaves with the operator. Nothing here attaches a citizen to
the building. The positions are for an intact hall.

## Views

On world seed **7** open **~ → Studies → Second shift**.
Use these console commands to repeat the views.

| Command | View |
| --- | --- |
| `chaos.shift pair green` | Living and skeletal pipe fitters |
| `chaos.shift all green` | All four outside the works |
| `chaos.shift all floor` | Working stroke in the aisle |
| `chaos.shift all glass` | Look in from the east above the crossbar |
| `chaos.shift fitter portrait` | Close view by the drives |
| `chaos.shift inspector home` | Inside, full length |
| `chaos.shift stoker path` | Street light |
| `chaos.shift sapper walk` | [Cross the yard](art/second-shift/street.webp) |
| `chaos.ivar off` | Clear the study |

In **Wardrobe → Village cast → Second shift**, try **Portrait**, **Walk**
and **Wind**. Drag to turn. These four fittings are read-only. Changing
sets leaves the saved living cast alone.

## Refit

Start with the [published work coats](register-wardrobe.md#rebuild).
Install the [atelier packages](../scripts/atelier/package.json) and
supply a local folder of uncompressed OBJ files from the
[credited BodyParts3D 4.3 collection](../content/atelier/village/operator/CREDITS.md).
Use the collection's `meshes` directory or just the FJ identifiers
selected in the anatomy script. Both the original filenames and short
names like `FJ6310.obj` work. Fetch the actual mesh data with Git LFS
before authoring. The game reads the checked-in fits directly.

```sh
node scripts/atelier/resident/operator/bake.mjs "$BODY_PARTS_3D/meshes"
node scripts/atelier/resident/operator/operator.test.mjs
node scripts/atelier/resident/village.test.mjs
```

The [four recipes](../content/atelier/village/operator/shift.json)
select the cut, adult fitting, dye, head and optional hat. Rebuild after
altering a pattern or fit. Check the [renderer](../src/Chaos/Field/OrchardSitter.cs)
against all three poses and inspect the cuff and helmet edge at both
ends of the stroke. The fit test samples the middle knuckle relative
to the rotating handle 129 times, including between animation keys.
