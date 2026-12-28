# The cottage party

Run `rusty dev` and press **9**. The three people stand on the
path at the wilderness cottage. The dev console command is `chaos.goto party`.
The same path without the party is **8**. No Studio process is needed to play.
See [Art direction](art-direction.md) for visual references and drawing,
material and motion choices. For gameplay wiring, see
[Integrating procedural first-person animation with combat](first-person-combat.md).

| Control | Effect |
| --- | --- |
| Mouse, WASD | Move around the figures. Walk up to see the paint on the coat and cuffs. |
| 0 | Frame Bruce, Jelena, Zuri, then the group. Walking also exits the portrait lens. |
| E | Reach with a free hand, greet a person or operate the latch with the carbine. Press again to leave the latch. |
| L | Go straight to the porch and reset the latch. |
| Shift+L | Raise both fists by the well. |
| Shift+8 | Use or throw with either hand. |
| Shift+9 | Equip the casting gloves by the well. |
| Hold G | Guard with a weapon or both fists. Outside the study G cycles grass. |
| Y | Equip the carbine by the well and clear the study's powder smoke. |
| Shift+K / Shift+Y | Equip the flintlock pistol or rifle by the well. |
| O | Switch the free hand, change casting hands or toggle a rifle bayonet. |
| Middle click or Enter | Throw, long cast, hook, sabre or bayonet thrust, buttstock bash or pistol whip. |
| Left click or U | Reach, quick cast, jab or cross, fire the drawn gun, cut with the sabre or swing the pickaxe. Hold to repeat pickaxe swings. |
| K | Reload or interrupt the selected firearm. With another type of item, equip the revolver by the well. |
| J / N | Pause or resume the hand and weapon animation. Advance the paused action by 1/30 second. |
| X / Z | Cycle through the carbine, revolver, pickaxe, flintlock pistol, flintlock rifle, casting gloves, free hand, fists and sabre. |
| I | Turn the item to inspect it. Cycle while inspecting to compare details. |
| Hold right mouse or Q | Aim a throw, channel a spell, sight a gun, brace the pick, or guard with the sabre or both fists. |
| R | Stow or draw the selected item. |
| V | Cycle fine weather, mist, rain and storm. |
| T | Compare cube and hybrid sprite trees. |
| P | Toggle the final pixel sampling and grade. The paint stays on the models. |
| H | Hide or restore the control hints. |
| 1–8 | Leave the study for another destination. |

This is a visual study. The figures have collision, an idle pose, blinking and
a greeting. They have no jobs or combat behaviour. The sleeves and skirt use
bone weights fitted for these poses. Check new poses at the elbow, hem and
shoulder before using them.

## Try use and throw

Press **Shift+8** or run `chaos.goto hands`. The hand starts below the
frame. Tap **O** between actions to switch sides.

- **E**, left click or **U** reaches towards the centre of the view. The
  fingers close at 0.30 s, turn and pull slightly, then release. The hand
  returns below the frame by 0.84 s.
- Middle click or **Enter** throws a stitched practice ball. The hand draws
  it up, snaps forward and releases at 19/30 s. Recovery ends at 1.17 s.
- Hold right mouse or **Q** to stay at the 0.50 s wind-up. Aim and release
  to finish the throw. Stow with **R** or switch items before committing
  to lower the ball instead. **J** pauses the hand and flight together.

[HandAction](../src/Chaos/Field/HandAction.cs) shares the [open glove](../src/Chaos/Field/OpenGlove.cs)
with casting. The round grip fits a 32 mm radius. Keep an object at
`Prop(hold)` while `ShowProp` is true. On the release step the same method
samples the exact release pose, even if the wrist has moved beyond it.
[PracticeBall](../src/Chaos/Field/PracticeBall.cs) changes from the hand
lens to the scene lens, then follows a spinning arc in world space.

These are visual studies. A gameplay interaction can use the crossing of
`HandAction.Contact` to time the grasp. For a throwable, replace the
practice flight with one world launch at `Releasing` and acknowledge it
with `Presented()`. The preview ball has no inventory, impact or damage
effects. The porch latch keeps its own handle-specific motion.

## Try spellcasting

Press **Shift+9** or run `chaos.goto spell`. Start with both hands, then
tap **O** between casts to try left, right and both again. Repeat the same
gesture to compare the silhouettes. **J** pauses and **N** steps the hands
and light together. For a paused channel, hold **Q** as you step, then
release **Q** and keep stepping to see the exit.

| Input | Gesture | Timing |
| --- | --- | --- |
| Left click / U | Pinch, then flick two fingers forward. | Release at 0.20 s, ready at 0.52 s. |
| Middle click / Enter | Turn the palms up, gather the light and press forward. | Release at 1.10 s, ready at 1.56 s. |
| Hold right mouse / Q | Sustain a pulse. Let go at any point, including during the lift. | 0.15 s in, 1.20 s per cycle, up to 0.17 s out. |

![The two casting gloves drawing together around the amber light](art/casting.jpg)

The [casting rig](../scripts/atelier/casting.mjs) has a root for each arm,
individual finger joints and the same sleeve construction as the fists.
The [controller](../src/Chaos/Field/SpellCast.cs) reflects a single gesture
for either hand. With both hands active, the left leads and the wrists pulse
slightly out of phase. One-handed casts hide the unused arm completely.

For gameplay, call `Select(CastHands)` while idle, then `Begin(CastMotion)`
once. Step on admitted game time with `Step(seconds, held)`. For quick and
long casts use the crossing of `Release` as the visual cue. For a channel,
keep passing the held state until release and continue stepping while it
eases out. Its `Time` wraps each cycle. The hand choice stays fixed for the
action. Submit `Pose(hold)` and its resulting `Light` on the same instance.
The spark is visual only. Spell costs, targeting and hits belong to combat.

## Try the punches and guards

Press **Shift+L** or run `chaos.goto fists`. Left-click for a left jab,
then again for a right cross. Middle-click for a heavier right hook.
Press after contact to queue one follow-up. A hook preserves the next
straight punch. Hold right mouse or **Q** through the exchange to have
each punch return to high guard.

| Punch | Drive to contact | Contact from start | Ready again |
| --- | ---: | ---: | ---: |
| Jab | 58 ms | 167 ms | 400 ms |
| Cross | 58 ms | 200 ms | 500 ms |
| Hook | 73 ms | 300 ms | 720 ms |

Hold **G** to compare all seven guards. Both rifle hands lift the stock
across the view, including with a bayonet fitted. Either pistol drops
outboard while the left forearm covers the face. The pick uses a
two-handed brace across the haft. The sabre uses its diagonal guard.
Lower a gun or pick out of guard before using it. To examine the lift
frame by frame, press **J**, hold **G** and tap **N**. Release **G**
and continue stepping for the return.

The [boxing gloves](../scripts/atelier/fists.mjs) have closed fingers and
an outside thumb. Three raised seams follow the leather over the back of
each hand. The [punches](../src/Chaos/Field/Fists.cs) place the knuckles
first, solve the elbow with the fist and forearm in line and turn the
glove about that line. For a pistol block only the left arm is visible.
These poses belong to the cottage study. Hit and damage rules at the
firing range are separate.

## Try the carbine

Press **Y** or run `chaos.goto carbine` to face the meadow.
Left-click or press **U** to fire. Hold **Q** for a braced shot through the
sights. Press **I** to see the mechanism in profile. To examine the strike,
pause with **J**, press **U** and tap **N** three times. The smoke, sparks
and light follow world time even when the pose is paused.

[CarbineShot](../src/Chaos/Field/CarbineShot.cs) pulls the trigger with the
index finger. The hammer swings on the lockplate screw and drives the pin
into its socket. A brief spark escapes beside the cap and lights the cheek
of the hammer. At the strike the shot takes the muzzle position and barrel
direction from the pose before recoil, compensating for the two camera
lenses. Both gloves stay on the stock as it kicks back and rises.

After recoil, press **K** to [reload](../src/Chaos/Field/CarbineReload.cs).
The stock drops below the frame as the left hand reaches for a paper
cartridge. The hand changes grip twice on the rod, returns it under the
barrel and brings a fresh copper cap to the lock. The reload takes
6.98 seconds. Press **Y** to reset at any point. This is a visual sequence
with no projectile, damage or ammunition count.

The flash and sparks use the Engine's Skirmish effects tuned for a close
view. A point light catches the grass and smoke. The same pulse lights the
carbine's painted surfaces. The denser plume belongs to `PowderSmoke` and
drifts in the scene wind after you turn away. This open-air smoke can pass
through walls. Resetting the study or leaving it clears the plume.

## Try the flintlocks

Use **Shift+K** for the pistol or **Shift+Y** for the rifle. The console
commands are `chaos.goto flint-pistol` and `chaos.goto flint-rifle`.
Press **I** to turn the lock into profile. Left-click or press **U** to
fire. Hold **Q** or the right mouse button to fire through the sights.

The [lock animation](../src/Chaos/Field/FlintlockShot.cs) has three cues.
The flint scrapes the steel at 83 ms, the pan flares at 120 ms, and the
barrel fires at 200 ms. The frizzen flips clear while the cock follows
through. Only the last cue kicks the gun back. To study those poses,
pause with **J**, press **U** and advance with **N**. The particles and
lighting continue in world time.

The [muzzle work](../src/Chaos/Field/MuzzleWork.cs) is shared with the
percussion carbine. The pistol uses a single draw of its short rod and
the rifle uses two grasps. Both turn the pan toward the player for the
brass flask. The left hand closes the cover and draws the cock back,
then leaves the pistol or returns to the rifle stock.

| Weapon | Time from pressing K to ready in the study |
| --- | ---: |
| Percussion carbine | 6.98 s |
| Flintlock pistol | 9.04 s |
| Flintlock rifle | 10.58 s |

Press **K** after recoil to reload either flintlock. Selecting the same
shortcut again resets the pose and clears the smoke. For persistent
reloads use [country play](first-person-combat.md#resuming-a-reload).

## Try the bayonet

Press **Y** for the carbine or **Shift+Y** for the flintlock rifle,
then **O**. The left hand lets go of the stock and draws
the bayonet from below the frame. The right hand rolls the rifle to
bring the side bar within reach. The ring slips over the muzzle and the
catch seats on the bar. Press **I** to see the curved blade in profile.
Press **O** again to release the catch and return the blade to the belt.
Use **J** to pause either action and **N** to step through it.

Each [rifle](../src/Chaos/Field/RifleHandling.cs) keeps its own
[bayonet](../src/Chaos/Field/RifleBayonet.cs) state when you stow it or
switch equipment during the visit. Try aiming with
**Q** and firing with **U**. The sights stay aligned and the right hand
turns the stock to keep the blade clear of the ramrod during the reload.

## Try the rifle and pistol strikes

With either rifle drawn and its bayonet off, middle-click or press **Enter**. The muzzle
swings left and the brass heel of the stock sweeps in from the right.
The stock drops on the return. Fix the blade with **O**, then use the
same control to draw back and drive the point toward the centre of the
view. Try either from the sights or inspection view.

Equip the revolver with **K** or the flintlock pistol with **Shift+K**.
The same input delivers a [pistol whip](../src/Chaos/Field/PistolWhip.cs).
The grip rises on the right, strikes through the centre and returns low.
The flintlock takes longer to lift and recover. The finger stays clear of
the trigger and the revolver keeps the same chamber under the hammer.

| Stroke | Wind-up | Strike | Centre of view | Ready again |
| --- | ---: | ---: | ---: | ---: |
| Bayonet thrust | 240 ms | 60 ms | 300 ms | 0.90 s |
| Buttstock bash | 320 ms | 80 ms | 400 ms | 1.10 s |
| Revolver whip | 202 ms | 65 ms | 267 ms | 0.76 s |
| Flintlock pistol whip | 268 ms | 65 ms | 333 ms | 0.88 s |

The last two columns give elapsed time from the start of the animation.
The weapon accelerates into contact and slows on the return.

[RifleMelee](../src/Chaos/Field/RifleMelee.cs) keeps the shooting
hand on the stock while the fore-end turns in the left palm. Both elbows
move with the shoulders. **J** pauses and **N** steps through the stroke.
Each press starts one stroke when the hands are free. These are handling
animations only, with no hit detection or damage.

## Try the sabre

Run `chaos.goto sword`, or press **Y** and then **Z** once the carbine is
drawn. Left-click or press **U** to cut. The first cut travels from right
to left. The next turns the edge over for a backhand. Middle-click or
press **Enter** to thrust. A thrust leaves the next cut direction unchanged.
Hold **Q** or the right mouse button to start and finish in guard.

Try a second cut as soon as the blade crosses the centre, then a thrust
as the backhand goes through. [Sabre](../src/Chaos/Field/Sabre.cs) accepts
one follow-up after contact. If the blade is still following through, the
next wind-up starts as soon as that finishes. Otherwise it starts from
the current recovery pose. Stowing or changing equipment clears the queue.

The cuts sweep through centre in 80 ms, with the sharpened edge on the
reticle at 300 ms. The thrust drives forward in 60 ms and places the
curved point on the reticle at about 267 ms. Use **J** and **N** to
pause and step through the three animations. These strokes do no damage.

## Try the pickaxe

Run `chaos.goto pickaxe`, or press **K** and then **X** once the revolver
is drawn. Left-click or press **U** for one blow. The left hand takes the
lower grip as the right lifts the head. The right hand slides down the
haft during the downswing and climbs back up as the pick comes free.

[PickaxeSwing](../src/Chaos/Field/PickaxeSwing.cs) spends 520 ms getting
the head up, then drives the point to centre in 80 ms. The point stays
put for 240 ms while the handle rocks. The full motion takes 1.56 seconds.
Hold the attack button to keep both hands on the haft and repeat every
1.04 seconds. A second click during the pull-out queues one more blow.
Stowing or switching tools clears it.

Hold **Q** to brace. Use **J** to pause and **N** to step through the
grip change. This is a handling study. The point follows the reticle
and the swing does not change the terrain.

## Try the revolver

Use `chaos.goto reload` or cycle to the revolver. With a non-firearm
selected, **K** also opens this study. Left-click or
press **U** for one shot. Hold **Q** or the right mouse button to aim.
Press **I** to watch the hammer and the brass diamond on the cylinder.
Press **K** again to reload where you stand, including after drawing the
revolver with **X** or **Z**. **R** stows or draws the weapon.

[RevolverShot](../src/Chaos/Field/RevolverShot.cs) drives the index finger,
trigger and hammer. Each pull turns the cylinder one chamber. To inspect
the timing, pause with **J**, press **U** and tap **N** three times.
The hammer is back and the cylinder is nearly locked. The fourth step
drops the hammer. A live round produces a muzzle flash, sparks and a
small jet at each side of the cylinder gap. The [effects](../src/Chaos/Field/ShotEffects.cs)
leave the gun before the wrist lifts. Smoke drifts on world time.

The study starts with six rounds. A spent case stays in its chamber
until ejection. After the sixth shot, another pull cycles the mechanism
without recoil, light or smoke. Reload with **K** to fire again.

The right thumb works the catch and the top of the revolver tips down.
The extractor lifts the cases and each one tumbles away. The left hand lifts
the speedloader from low in the centre of the view and tips it down onto
the cylinder. The thumb rests on the cap to the left of the index finger.
The hand turns the release and withdraws. The right wrist snaps the frame
closed. The full action takes 3.48 seconds.

To test an interruption, press **K** while the hand is approaching. Aiming,
inspecting or switching items also withdraws the tool before changing the
hold. The action remembers what was in the cylinder.

| When interrupted | What happens on the next reload |
| --- | --- |
| Before ejection at 0.70 s | The previous round count and the brass stay in the cylinder. |
| After ejection, before seating at 1.93 s | The chambers are empty. The hand can bring in a new charge without throwing brass a second time. |
| After seating | All six rounds stay in the cylinder. Once the hand is clear the closing motion finishes normally. |

[RevolverReload](../src/Chaos/Field/RevolverReload.cs) drives the joints
from elapsed time. The gun and loading hand share the same camera transform.
Before seating, the rounds follow the tool. After seating they follow the
face of the cylinder through closure. Ejected cases take independent paths
in camera space. The round count belongs to this visit to the cottage.
There is no ammunition inventory, projectile, damage or persistent brass
on the ground.

## Try the latch

Press **L** or run `chaos.goto latch`. This puts the carbine
in your hands on the porch. Press **E** and keep looking at the latch. When
the door swings clear, **W** takes you inside. The door waits for you to come
back out before closing. Press **L** at any time to reset the test.

Try a short sidestep first, or crouch and look up at the handle. Press **E**
a second time while reaching. Before the latch trips, the hand lets go and
the door stays shut. Once it trips, the door keeps swinging. Turning away,
walking out of reach, aiming or changing equipment also interrupts the reach.

**J** pauses and resumes the latch action. While paused, **N** advances the
action by 1/30 second. You can still look and move. To see how the fingers
leave the stock, press **L**, **J**, **E**, then tap **N**.

[SupportHand](../src/Chaos/Field/SupportHand.cs) drives the carbine glove
directly. The closed grasp is the model's rest pose. Each finger opens in
three places as the wrist clears the stock. The palm follows the wooden
[lever](../scripts/atelier/latch.mjs) through the turn, then the wrist rolls
back under the stock. At rest the pose controls the shooting thumb for
aiming and the visibility of the bayonet.

[CottageLatch](../src/Chaos/Field/CottageLatch.cs) times the catch at 1.24 s,
hand release at 1.57 s and return to carry at 2.52 s. The scene and equipment
cameras have different fields of view, so the hand tracks the handle's
projected position. The finger shapes are fitted to this particular lever
and stock. There is no finger collision or full-body arm solve. The hinge
uses a timed swing and the player meets the door's axis-aligned bounds.
This experiment is local to the cottage party and the carbine.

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
detail. Both rifle rigs include the [sword bayonet](../scripts/atelier/bayonet.mjs).
The muzzle position sets the location of the ring and side bar.
The hilt is the pivot for the curved blade and guard.
The release button has its own joint. The red-tipped front sight sits
above the barrel, separate from the bar on the right. The viewmodel
uses its own vertical field of view.

The [revolver](../scripts/atelier/pistol.mjs) has a raked walnut grip and a
hinged barrel. The [cylinder and speedloader](../scripts/atelier/dispatch.mjs)
share a six-hole pattern. The [pickaxe](../scripts/atelier/pickaxe.mjs) has a wrapped,
pinned haft and a rougher finish on the forged head. The
[sabre](../scripts/atelier/sword.mjs) has a recessed fuller, swept guard
and a garnet in the centre of the sunburst. All three use the
[right gauntlet](../scripts/atelier/glove.mjs), fitted around each grip.
On brushed metal the two texture coordinates follow the workpiece and
vertex colours carry the amount of polish. [FieldKit](../src/Chaos/Field/FieldKit.cs)
places each hold relative to the eye and lowers it before swapping models.

The carbine, flintlocks, loader and pickaxe share a [left glove rig](../scripts/atelier/support-glove.mjs)
and [wrist and finger controls](../src/Chaos/Field/SupportGlove.cs). The exporter
builds one glove into each model. The latch uses the carbine's glove throughout
the reach and return. Only the thumb's resting curl differs between models.
Keep the thumb root beside the index finger (finger 3, toward +Z in the
workshop). Check it with the palm facing the player, where the thumb should
appear on the left. On the loader the index finger curls over the wood next
to the cap and the little finger sits by the brass collar.

On this glove and the revolver's right hand, the [leather surface](../scripts/atelier/leather.mjs)
blends the finger roots into the palm before meshing. Leave space between the
tips of adjacent digits so they can move independently. The distance field
is only used during export. The game loads ordinary skinned meshes.

Both first-person arms use the same [wool sleeve](../scripts/atelier/sleeve.mjs).
The oval cuff fits closely around the leather wrist. Let the fabric widen
gradually toward the elbow, with shallow creases where it bends. The narrow
braid and flat brass buttons carry the uniform detail. Check the cut during
the reload and the door reach, when the player sees the whole forearm.

The left elbow bends between the glove and a shoulder just outside the
camera view. The forearm keeps its fitted length of 23.5 cm. The cuff can
roll with the hand, and a separate joint supports the fabric in the crook
of the elbow. For a distant handle, ease the glove closer to the camera
along the same viewing ray to preserve contact on screen. Check the bend
with **J** and **N** as the loader lines up and the latch starts to turn.

For a new reach, start with the wrist in line with the middle knuckles.
Roll the forearm so the wrist can bend toward the palm. On a round
handle, let the grasp turn around the handle before asking the wrist to
bend back. Tune `SupportGlove.Reach` in hand space. Its starting guides
allow 37° toward the palm, 19° back and 11° sideways. These are animation
preferences. At oblique angles the fingers still need to surround the wood.
For a rigid hold like the speedloader, turn the object and glove together
so the fingertips keep their contacts.

## Rebuild the art

The game consumes the checked-in files in `content/atelier/`. Run these commands
from the game root with Node 24 to replace them. The first-person models build
independently of Studio. Rebuild the carbine when changing the shared palette.
The pistol command also writes `loader.glb`. After a change to the shared left
glove, rebuild the carbine, pistol, pickaxe and flintlocks. A sleeve
change needs all six weapons, the fists and the casting gloves rebuilt. The carbine and flintlock
rifle share the [stock grip](../scripts/atelier/longarm.mjs).
The [flintlock builder](../scripts/atelier/flintlocks.mjs) writes both
`flint-pistol.glb` and `flint-rifle.glb`.

```sh
npm ci --prefix scripts/atelier
node scripts/atelier/carbine.mjs
node scripts/atelier/flintlocks.mjs
node scripts/atelier/latch.mjs
node scripts/atelier/pistol.mjs
node scripts/atelier/pickaxe.mjs
node scripts/atelier/sword.mjs
node scripts/atelier/fists.mjs
node scripts/atelier/casting.mjs
node scripts/atelier/practice-ball.mjs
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
