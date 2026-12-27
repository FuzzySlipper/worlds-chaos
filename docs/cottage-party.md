# The cottage party

Run `rusty dev` and press **9** in country mode. The three people stand on the
path at the wilderness cottage. The dev console command is `chaos.goto party`.
The same path without the party is **8**. No Studio process is needed to play.

| Control | Effect |
| --- | --- |
| Mouse, WASD | Move around the figures. Walk up to see the paint on the coat and cuffs. |
| 0 | Frame Bruce, Jelena, Zuri, then the group. Walking also exits the portrait lens. |
| E | Greet the person in front of you. Watch the cuff and the shoulder as they wave. |
| X / Z | Cycle forward or back through the carbine, pistol, pickaxe and sword. |
| I | Turn the item to inspect it. Cycle while inspecting to compare details. |
| Hold right mouse or Q | Sight the carbine or pistol, brace the pick, or raise the sabre into guard. Release to carry. |
| R | Stow or draw the selected item. |
| V | Cycle golden hour, noon, mist and storm. |
| P | Toggle the final pixel sampling and grade. The paint stays on the models. |
| H | Hide or restore the control hints. |
| 1–8, F2 | Leave the study for another destination or town mode. |

This is a visual study. The figures have collision, an idle pose, blinking and
a greeting. They have no jobs or combat behaviour. The holds demonstrate
equipment without firing, digging or attacking. The sleeves and skirt use bone weights fitted for
these poses. Check new poses at the elbow, hem and shoulder before using them.

## How the paint gets into the game

The inputs are Asset Studio's three dressed MetaHuman **30k game examples**
from the mesh detail comparison. The game keeps their heads, original eyes,
hands, hair, boots and rig. [The tailor](../scripts/atelier/costumes.mjs)
sets out each coat in millimetres from the eye line, fits the limbs to the
rest skeleton, then adds the insignia, fastenings and piping as separate
shapes. The coat, sleeves, cap, skirt and breeches each get their own UVs.

[The baker](../scripts/atelier/cast.mjs) calls Studio's
[`readFigure` and `paintFigure`](https://github.com/FuzzySlipper/asset-studio/blob/main/docs/pipelines/brushwork.md)
on the rest surfaces with a fixed seed per wearer. The oil portrait pass
follows the form of the cloth. Its contribution on the face is 38% so the
original brows and lips remain legible. Each figure ships as one skinned
GLB with a skin map, a cloth atlas and matching paint thickness. Keep the
material order in the baker and `CottageParty.Dress` together.

[Painted shading](../content/shaders/painted.wgsl) uses the thickness gradient
to light the strokes up close. It mixes a warm key and cool shadow colours with
the Engine's light and steps the values more finely on faces. The effect uses
the original silhouettes and the moving eyelids. There is no 3D cell field
or sprite sheet in this path. The near image and the weapon share a 2-pixel
step at 720p when post-processing is enabled.

[The carbine](../scripts/atelier/carbine.mjs) is built in centimetres from the
breech. The gloved hands are fitted to this stock. The shooting thumb has its
own joint so it rolls clear as the sights line up. Each finish has an eleven-
colour ramp. [The shader](../content/shaders/carbine.wgsl) draws the grain
along the entire length of the walnut, with the figure of the wood bending
around a knot at the wrist. The barrel bands, screws, wire and lock are mesh
detail. The viewmodel uses its own vertical field of view.

The [revolver](../scripts/atelier/pistol.mjs) has a raked walnut grip and a
fluted cylinder. The [pickaxe](../scripts/atelier/pickaxe.mjs) has a wrapped,
pinned haft and a rougher finish on the forged head. The
[sabre](../scripts/atelier/sword.mjs) has a recessed fuller, swept guard
and a garnet in the centre of the sunburst. All three use the
[same gauntlet](../scripts/atelier/glove.mjs), fitted around each grip.
On brushed metal the two texture coordinates follow the workpiece and
vertex colours carry the amount of polish. [FieldKit](../src/Chaos/Field/FieldKit.cs)
places each hold relative to the eye and lowers it before swapping models.

## Rebuild the art

The game consumes the checked-in files in `content/atelier/`. Run these commands
from the game root with Node 24 to replace them. The four held models build
independently of Studio. Rebuild the carbine when changing the shared palette.

```sh
npm ci --prefix scripts/atelier
node scripts/atelier/carbine.mjs
node scripts/atelier/pistol.mjs
node scripts/atelier/pickaxe.mjs
node scripts/atelier/sword.mjs
node scripts/atelier/cast.mjs "$STUDIO"
```

Set `STUDIO` to the absolute path of an Asset Studio checkout with its workspace
dependencies installed. The cast baker reads
`workspace/metahuman-faces/detail/<name>/<name>_30k.glb` and loads the painter
from `packages/parahuman/src/paint`. Append `bruce`, `jelena` or `zuri` to the
last command to repaint just that figure. To prepare the inputs, use Studio's
[game mesh comparison](https://github.com/FuzzySlipper/asset-studio/blob/4d7de69/packages/parahuman/studies/metahuman-faces/README.md#four-demo-characters)
with the original demo cast and `--compare`. The inputs for this study predate
the later change to the demo wardrobe. Keep the source GLBs in Studio.

After a rebuild, compare the portraits and inspect view in motion. Check the
braid against the buttons, that a blink closes both eyes, the thumb moving
below the sight line, and that the wood grain stays fixed as the lock turns.
