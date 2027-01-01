# Art direction

**A bright nineteenth-century fantasy seen through a VGA painting.** Aim for
the moment when you can almost feel the weight of the walnut stock, the nap
of the sleeve and the cool air under the trees. The shapes should be
convincing before the pixels go on. The pixels should make the brushwork
feel deliberate.

![The three Redgate figures on the cottage path, with the carbine in the foreground](art/cottage-party.jpg)

*The cottage study is our starting point. Look at how little of the scene
needs to be scarlet, polished brass or sunlit plaster for it to feel colourful.*

Use Mark Ferrari’s *Living Worlds* for the way a whole landscape holds
together as the light changes. Look to classic Westwood and Sierra portraits
for how a few connected marks describe the planes of a face. Carry that
economy into a moving camera, changing light and physical scenery.

For the landscape and buildings, see [Environment art](environment-art.md).
It follows the light from the meadow into the woods and up to the cottage
door, with the in-game views and starting colours for each material.

## Compose in colour

- **Block in three distances.** Give the thing in the hand a strong silhouette,
  keep the face or doorway legible behind it and group the far trees into
  quieter masses. Squint at the frame. If every blade of grass demands as
  much attention as an eye, simplify the meadow first.
- **Paint the light.** Let the sunny side lean towards cream, ochre and
  copper. Carry blue, plum and cool green into the shade. Keep colour in a
  dark glove. Save the lightest marks for a blade edge, a wet eye or a
  polished screw.
- **Spend saturation locally.** Start with moss, slate, walnut and linen.
  Put vermilion on the braid or a roof, then let the neighbouring colour
  make it sing. A uniformly electric lawn and a brown wash over everything
  both lose that relationship.

## Choose the scale by what moves

| Subject | Start here | What should survive at play distance |
| --- | --- | --- |
| Terrain, masonry, structural wood | Small cubes where the world can break or change. Step the silhouette and recess the joints. | A course of stone, a heavy lintel, a lip on a roof. |
| Foliage | Group leaves into lit clumps. Try cutout cards around the woody volume. | A canopy with shade underneath, gaps through to sky and a broken edge. |
| People | Keep a skinned anatomical mesh, painted in its rest pose. | A particular person in a garment with a cut, a weight and a job. |
| Equipment | Model the profile, moving pieces and hand contacts. Put the fine surface work in the material. | The tool, what it is made of and how the hand is using it. |

**A sprite texel can be smaller than a voxel.** A cube has a size in the
world and its projection changes with distance. The [cottage](../src/Chaos/Voxels/ChaosCottage.cs)
uses 6.25 cm cubes with half-cell relief. Matching that spacing on a hand
would cost us the fingers. Match the apparent size and contrast of clusters
in the finished view. A few fine marks inside a broad shape work beautifully.
A constant fizz of isolated highlights as the camera moves calls for grouping
or fading the detail.

The [study’s post effect](../content/shaders/atmosphere-grade.wgsl) samples
the held item on a 640 × 360 grid at 1280 × 720. The near scene shares that
two-pixel step, fading to the ordinary scene sample from 3.5 to 7 metres.
The sky stays smooth. Check a slow walk and a pan before changing the
resolution.

| Cube leaves | Painted leaf cards |
| --- | --- |
| [![Cottage framed by cube trees](art/cube-leaves.jpg)](art/cube-leaves.jpg) | [![Cottage framed by hybrid trees](art/leaf-cards.jpg)](art/leaf-cards.jpg) |

*Open the frames at full size and compare the crowns to the left of the
turret. The same trunks carry both treatments. The cards break up the
skyline, while the cubes give the clumps a more solid underside.*

### Foliage study

| Dagger grass and hybrid trees | Painted grass and trees |
| --- | --- |
| [![Tall grass at the party's feet](art/party-dagger.png)](art/party-dagger.png) | [![Low turf across the path and shaded oak branches](art/party-painted.png)](art/party-painted.png) |

Visit **World → Cottage path** or **Studies → Cottage party** in the
tilde menu. Under **World → Vegetation**, compare Dagger grass and
hybrid trees with the painted pair. Give the trees a moment to load. Compare each pair from the
same spot. The party has its own exposure range and green balance.

Look for a low verge beside the flagstones and taller, wind-bent fans in
the field beyond the well. The [turf](../content/shaders/meadow.wgsl)
carries the colour between tufts and beyond the last one. On the oaks,
follow a dark fork out to the sky. Look for small sprays of leaves breaking
the edge of the heavier masses. Walk under a branch and turn slowly to
check the [cutouts](../content/shaders/foliage-cards.wgsl) edge-on.

The [environment guide](environment-art.md) follows this study into the
woods, including the new forked oak trunks and the atlas rebuild. Use
**World → Trees** to compare all three treatments at the same tree positions.
**World → Grass** lets you compare just the grass.

## Keep the person under the paint

[The mapmaker study](mapmaker-study.md) compares direct brush paint,
light from the room and the original cottage shader on one new face.
Use **grouped skin** on new residents. Lay in the broad planes of
the cheek, forehead and neck at **8 mm**. Keep **4 mm** marks where the
lid, nose and lip turn. Give the [eyes](orchard-residents.md#wardrobe)
a round pupil under the upper lid and a single warm glint. Check the
gaze from both sides and through glasses.

Use **9 mm** cloth marks on the linen, waistcoat and trousers. Follow the
[first-person sleeve](../scripts/atelier/sleeve.mjs) for how much to
paint. Let the colour change in groups of marks. A shoulder can turn
from slate to sage over the width of a hand. Keep the sharp changes
for folds, the turn of the lapel and the shadow under a pocket flap.
At the doorway it should still read as one plain wool waistcoat.
Check the [other Orchard Cross residents](orchard-residents.md) for how
a long skirt and a work apron carry the same colour steps in motion.
Check the [twelve village fits](orchard-wardrobe.md) at the same distance.
A job should suggest a cut. Let different wearers bring their own
colour, height, hairline and face to it.

Try the [same twelve in Railway Cut](railway-wardrobe.md). Carry the
town's character in the outline of a coat, the set of a collar and the
material at the throat. A watch chain can catch the light on a dark waistcoat
without a pattern across the entire chest. For uniforms, keep the cut and
equipment readable across the street even if two units wear the same wool.
Give the whole unit a small palette chosen together. Keep brass, linen
straps and leather in their own colours.

On [Survey Strand](strand-wardrobe.md), throw the veranda's shade over
one face. Keep a broad light brim, a dark underside and a narrow strip
of grosgrain. Take the red bloom on the specimen plate through the
printing block to a dress hem. Use the garden and the packet steamer
to distinguish the river clothes from the station's dark, fitted wool.
Let everyday work clothes at Orchard Cross travel freely between towns.

For the [Two-Sighted](two-sighted.md), let the horn sweep back in the
same direction as the flying scarves. Keep the eye visible in profile
and the pupils horizontal. Test the edge of a cap through a full turn
before hanging beads from it.

For the [river families](river-folk.md), keep the gaze legible under
a survey hat. Put the strongest change in silhouette behind the ear.
Let cloth show through the membrane between the pale rays. Save the
smallest marks for the second lid and the string of pearls below it.

For the [Porcelain Folk](porcelain.md), keep the eyes alive under the
brim. Let a glint travel across the hard face while the neck and hands
stay matte. The narrow join at the jaw should read at speaking distance.
Save the fine brush for the underglaze, lip and lash.

In the [Court of Hours](hours-wardrobe.md), show wealth by the amount
of cloth, the shape of the headdress and where the light catches a
setting. Keep the same brush size as the village. Let a few broad
stitches carry the colour of the tiles across a shoulder. Leave room
around a scholar's instrument so the eye can follow its motion.

In the [Painted Heights](heights-wardrobe.md), cut the garment around
the weaving. A V woven into the shoulder cloth decides where the neck
opens. A pair of silver pins holds a wrap over fitted sleeves. Repeat
the dyer's stepped diamonds on wide bands, then leave a field of plain
wool behind a tool or a bundle of counting cords.

For [the Long Caravan](caravan-wardrobe.md), start at the loom. Put a
small version of a household hanging on a travelling bag. Give a rider
the same panel on the back of a coat. Recognise the escort by its
diagonal sash from the front, then read where each rider came from as
they pass. Leave room in the outline for the wind to move the cloth.

On [Reedbank Street](current-wardrobe.md), follow the fastening from
the collar to the side of a work jacket or straight down a service coat.
Give the elbows and knees room. Save the brightest colour for a wax seal,
the amber contact behind it or a single white edge at the throat. The
carrier's box should look repairable in the same shop as the water lift.

For the [Green Register](register-wardrobe.md), start with a common
issue. Change what a job wears out or gets dirty. A pipe fitter needs
a leather front, the ward needs washable linen and a night shift at the
lift needs an oilskin. A small enamel check belongs to the department.
The living leave the machinery aisle free for the next shift.

On the [second shift](second-shift.md) leave the work clothes ordinary.
The raised goggles, boot soles and little numbered plate belong to both
shifts. Use bone geometry at the collar and cuffs. Keep the brush steps
visible at the brow and knuckles. The unsettling part is how carefully
the worker follows the handle with empty sockets.

With [the Sixth Regiment](sixth-regiment.md), read rank first from the
back. A high roll behind the neck, the hang of a scabbard or the longer
line of a storm cape should still tell you who is in charge in the rain.
Reserve the small marks on the sleeve and shoulder for speaking distance.

Draw adults from the [approved body presets](orchard-wardrobe.md#body-presets).
Keep most people within the everyday range. Give men some breadth
across the shoulders even in a trim fit. On women, let the cut follow
the bust, waist and hips through the layers. Check the same person at
three-quarter view and in profile. Keep the beard rooted along the
jaw and the moustache clear of the mouth corners as the head turns.

Read [hats and bonnets](orchard-wardrobe.md#hats-and-bonnets) across the
street first. A toll clerk's short peak, a field hand's wide straw brim
and a beekeeper's linen hood should tell us something about their day.
Keep a broad area of quiet colour around one strong detail such as a
ribbon, a pair of feathers or a brass pin. Let the brim cool the brow
while the eyes stay legible. Turn the head to check the fit at the ear
and the nape, especially where a bun or two plaits leave the bonnet.

Check the packed paint with nearest sampling, at actual size.
Look at the eyes at talking distance, then step back. If the linen
sleeve is the brightest thing in the room, adjust how it takes the
window light before changing the colour of the cloth.

![Painted portrait showing the planes of the face and the construction of the uniform](art/portrait.jpg)

*Follow the change of plane from lid to cheek, then compare that soft edge
with the piping on the coat. The piping can hold a sharper contrast.*

Start with believable human proportions. A uniform is a fitted wool coat
with a few things sewn onto it. Keep the shoulder, cuff, fingers and
epaulettes slim. Let a broad plane of cloth run into a small group of
compression folds at the elbow. Check the outline against a period
photograph before adding trim. Thickening every edge makes the coat read
like armour.

The cottage figures use the original animated heads and eyes. The
[cast baker](../scripts/atelier/cast.mjs) runs Studio Brushwork along the
rest surfaces. Bake pigment and thickness together so the strokes stay
put when the figure turns. We kept the face mix at 38% to preserve the
brows and lips. The [portrait shader](../content/shaders/painted.wgsl)
lights the paint ridges up close and eases them out at distance. It uses
finer value steps for skin than cloth and a small moving catchlight.
Check a blink, a greeting and a three-quarter view under a hat brim.

## Give every object a maker

| Carbine in the light | Flintlock with the bayonet fitted |
| --- | --- |
| [![The grain and brass fittings of the carbine](art/walnut.jpg)](art/walnut.jpg) | [![Flintlock rifle with the blade fitted at the muzzle](art/flint-rifle.jpg)](art/flint-rifle.jpg) |

*The blade, ring, stock and lock should read separately. The long run
of quiet wood gives the little brass fittings room to show.*

Give the object one detail worth turning it over for. On the carbine, the
grain bends around a knot at the wrist of the stock. On the sabre, the
fuller catches the light as the blade rolls. Ask where the material was
cut, which edges rub and where the hand polishes it. Follow the whole
workpiece with the marks. Repeating a small square of wood grain loses
the sense that somebody selected and shaped that piece of wood.

These are three stops from each eleven-colour [equipment ramp](../scripts/atelier/workshop.mjs).
Use them to start a neighbouring finish. The [material shader](../content/shaders/carbine.wgsl)
does the work of picking and breaking up the steps as the object turns.

| Finish | Shadow | Middle | Light | Mark |
| --- | --- | --- | --- | --- |
| Walnut | `#21151a` | `#7c4129` | `#f0bf81` | Long, irregular flow along the cut |
| Steel | `#151520` | `#555e6a` | `#fff0d0` | Cool planes and a narrow travelling glint |
| Gold trim | `#2b1816` | `#b18448` | `#fff4d2` | Warm reflected light broken by dark recesses |
| Leather | `#16141b` | `#54413a` | `#dabc90` | Short, worn touches over knuckles and seams |
| Wool | `#151a21` | `#506460` | `#d7c493` | Broad folds with longer, softer strokes |

## Make motion sell the weight

![The support hand bringing the bayonet ring up to the rifle muzzle](art/bayonet.jpg)

*Watch the gap between ring and barrel close. The glove and the hilt
travel together until the catch seats.*

1. **Pose the contact first.** The first-person gloves are fitted to the
   props. Move a rigid grasp with its object. Open the fingers for a
   handoff, close them in sequence, then let the elbow follow the wrist.
   For a reach, come up from low centre with room to extend. Keep a hint of
   the elbow and a fold at the cuff so the arm never reads as a stretching tube.
2. **Check the thumb.** Hold the left hand upright, fingers up. Palm
   towards the camera puts the thumb on screen left. Knuckles towards the
   camera puts it on the right. Roll the forearm into the work. Favour
   flexion towards the palm and use very little sideways bend. The
   [loose grasp](../src/Chaos/Field/SupportGlove.cs) has starting guides
   of 37° in, 19° back and 11° sideways.
3. **Show intent, snap through the centre, recover.** Put the point,
   stock heel or pistol butt on the centre ray at contact. The rifle thrust
   takes 60 ms to drive home and the bash takes 80 ms. The heavy pick gets
   its weight from the long lift and the effort to pull it free. Watch the
   strike at full speed before stepping through the contact.
4. **Give effects a cause and an order.** Let the moving lock tell us which
   gun fired. The cap gets a small local flash. On the flintlock, show the
   scrape, the pan flare and then the muzzle blast and recoil. Catch the
   flash on the metal. Let smoke linger in the world when the gun moves away.

### Leave room to see over a guard

| Both hands free | Off hand with a revolver |
| --- | --- |
| [![Raised gloves either side of the centre line](art/high-guard.jpg)](art/high-guard.jpg) | [![Left arm raised with the revolver kept outboard](art/pistol-guard.jpg)](art/pistol-guard.jpg) |

Keep a narrow window between the fists. Turn the rear glove enough to
show the thumb crossing the fingers. The lead glove shows more of the
stitched back. Give a closed fist its own shape, with the fingertips
tucked into the palm. Removing a handle from a weapon grasp leaves a
visible hollow. For the [pistol guard](cottage-party.md#try-the-punches-and-guards),
bring the left forearm across that window and move the gun to the side
so the two silhouettes stay distinct.

## Review a new piece

Run the [cottage study](cottage-party.md) and compare at normal game size.
Choose **~ → Studies → Cottage party** for the group, **0** for faces and **I** to inspect equipment.
Toggle **World → Post processing** to isolate what the paint and the final sampling each contribute.
Change **World → Weather** from fine weather into mist and rain. Look for lost eyes, a
vanishing edge, repeating marks or a sparkling silhouette.

Then walk, turn, aim and use the item. **J** pauses the hands and **N** steps
them at 30 Hz. Check the frame before contact, the contact itself and the
first frame back at rest. Keep a normal-speed clip alongside a still when
proposing a change. The [rebuild notes](cottage-party.md#rebuild-the-art)
list the shared sources and the models to regenerate.
