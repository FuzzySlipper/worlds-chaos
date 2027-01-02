# First-person combat and procedural animation

In country play, **R** starts, pauses or resumes work on the selected
firearm. **X** and **Z** switch items. Fire with left mouse or **U**.
Use middle mouse or **Enter** for the second blow, including a bash or
pistol whip during a reload. With a rifle, **O** toggles the bayonet.
Right mouse aims guns or guards with melee weapons. **Q** guards.
**G** casts [alongside the weapon](spellbook.md#cast-alongside-a-weapon).
**T** readies or cancels a projectile.

Try this at **~ → Range → Jump to firing range** (`chaos.goto range`). Fire once, start reloading and pause
when the ramrod comes out. Switch to the revolver, fire, then return
to the carbine. Press **R** as it comes up. Watch for the rod to return
to the interrupted stroke and the reserve to stay unchanged.

The [cottage study](cottage-party.md) has separate controls and its own
preview clocks. Use **K** there to try the motion without changing country
inventory. The free-hand and spell studies remain available there. In the
country, press **V** to [cast from the first person](range-mage.md#cast-from-the-first-person).
The same [SpellCast](../src/Chaos/Field/SpellCast.cs) gestures now follow
the actual shared attack phases. Under **~ → Range** you can duel a mage.

| Where to look | What it owns today |
| --- | --- |
| [CottageParty](../src/Chaos/Field/CottageParty.cs) | Visual reference. `Advance` steps the actions. `Present` handles study controls, root transforms, hands and effects. |
| [ChaosProduct](../src/Chaos/ChaosProduct.cs) | `HandleCountryWeaponInput`, `StepWorld` and the choice between the study and normal play. Entering the study disposes the country arms. |
| [ChaosWorld](../src/Chaos/World/ChaosWorld.cs) | `BeginPlayerAttack`, live aim, Rusty Worlds `Strikes` and `Harm`, actor and breakable outcomes. |
| [ThrownBombs](../src/Chaos/World/ThrownBombs.cs) | `IBlastRules` adapter over Rusty Worlds `Blasts` (`#13077`): pack debit at `LetsGo`, loose-cargo `Bumps`, 12.5 cm voxel craters and crate shattering in `WentOff`, fuse sparks, and explosion VFX while Worlds owns 120 Hz ballistic flight, bounce, 3-ray cover-attenuated harm/push, mind warnings, and `LitState` saves. |
| [ChaosArmory](../src/Chaos/Range/ChaosArmory.cs) | Selected item, ammunition, reserves, reload progress, sabre alternation and each rifle's bayonet state. |
| Worlds `HeldHands` and [GripTiming](../src/Chaos/Range/GripTiming.cs) | Shown item, swap, draw, support hand, regrip and usable work time. |
| [PlayerWeapons](../src/Chaos/Player/PlayerWeapons.cs) and [PlayerCasting](../src/Chaos/Player/PlayerCasting.cs) | Independent trigger and spell presses through Worlds `Presses`. |
| [GunReload](../src/Chaos/Range/GunReload.cs) | One gun's elapsed work and duration, with the mapping to the authored motion, transfer cues and HUD stage. |
| [ChaosCountryArms](../src/Chaos/Range/ChaosCountryArms.cs) | Country presentation. Loads arms and weapons, steps motion, chooses the clips and publishes viewmodel facts. |
| [ClipArms](../src/Chaos/Range/ClipArms.cs) | The player's arms. Plays the chosen clips, blends them and says where the weapon goes. |
| [Field](../src/Chaos/Field) controllers | Each action's length, cues and recoil, and the weapon's moving parts. In the cottage party study they also move the old gloves. |

## How the motion is built

The player's arms are a Parahuman on the shared first-person rig. They play
keyed clips, which also hold the weapon: [First-person arms, weapons and
clips](first-person-clips.md) says how to change them. C# keeps the clock. A
controller says how far its action is, and the clip shows that moment, so a
pose changes in Studio and a duration changes in C#. Controllers also move a
weapon's own parts, such as the hammer, cylinder and ramrod.

The [cottage party](cottage-party.md) study still has the earlier gloves, which
the same controllers move joint by joint. The table marks what only it uses.

| Phase | What to keep together |
| --- | --- |
| Start | Keep one controller per item across frames. Resolve joints by name when loading the rig. Start accepted strikes once. Sample an active country reload from the armory. |
| Step | Advance elapsed seconds with `Step`. Detect a cue when `previous < cue && current >= cue`. A long step may cross several cues. |
| Position (study) | `FieldKit.Pose` gives the base carry. The action's `Hold` moves the whole item and its fixed grip. Publish that transform on `RenderLayer.Viewmodel`. Punches keep the common root and move the two arms through joints. |
| Articulate (study) | Pass the same final hold to the hand solver. Submit the returned overrides with `engine.Animation.SetPose`. The buffers are reused, so consume them before sampling again. An empty cached result from `SupportHand.Pose` means leave the last pose alone. |
| Finish | Apply the resting overrides once, including persistent parts such as the cylinder and blade. Clear transient props and queued inputs on interruption. Dispose instances when leaving the presentation. |

For the study, the [workshop](../scripts/atelier/workshop.mjs) authors in centimetres with
`+Z` forward. Runtime holds use metres, radians and `-Z` forward. The viewmodel
has a 55.1° vertical field of view. Keep contact on the prop in model space,
then solve the [sleeve](../src/Chaos/Field/Sleeve.cs) back to the shoulder.
For a handoff, move the glove and prop together until the receiving joint
takes over. The [art guide](art-direction.md#make-motion-sell-the-weight)
shows the wrist and silhouette checks.

## One accepted action, one visual start

1. `HandleCountryWeaponInput` requests an attack. A press during a draw
   waits for the new grip. One early trigger and one spell can wait together.
   Another weapon selection,
   starting a reload or entering flight clears it. When drawn, wait out
   any remaining `DoingIs.Recovery` from the previous strike, then use
   the current aim and the deed for that item.
2. `BeginPlayerAttack` can return true for a handled refusal. Only
   `ChaosWorld.Began` for the player spends ammunition, alternates the
   stroke and invokes `OnPlayerAttackBegan`. Pass the accepted name to
   `TriggerAttack`. A refused attack gets no shot or recoil.
3. `StepCubeGround` returns whether the world took the step. Advance
   handling, work and motion on those same steps. Keep aiming through
   wind-up, including between pan flash and discharge. Flight hides
   the viewmodel while the world continues. Consume hidden effect cues
   so they cannot flash when the hands return. A redraw with zero steps
   can sample a pose without changing ammunition or elapsed work.
4. `Strikes` and Chaos resolve reach, arc, occlusion, projectile flight
   and damage. A viewmodel uses a separate lens and shortened distances.
   Combat must work even with `HasVisuals == false`.

## Country grip transitions

The armory calls `Grips.Step(seconds, doing)` once before `Strikes.Step`.
Only `Right.WorkAvailable` advances a reload. The hand can finish lowering,
swap, come up, regrip and spend the leftover time on work in one step.
A new selection forgets the early trigger. Returning to the shown item
mid-draw reverses the motion at its current height. Input retries after
the combat step, with the latest aim and the actual hands the deed needs.

A carbine travels in the right hand. Firing takes both. While casting a
left-handed spell the left hand can come off the stock. During recovery
the stock and casting rigs meet at a common wrist position under the
fore-end. The return follows Worlds' `SupportShare`. It adds no cooldown.
The [cottage study](cottage-party.md) keeps its independent preview controls.

[![The returning glove approaches the fore-end in the shared grip, right](art/grip-return.jpg)](art/grip-return.jpg)

`ArmorySave` keeps `HeldHandsState`, the absolute play time when the
gun mechanism settles, and the existing per-gun work. A release of the
trigger, pause or redraw cannot spend ammunition again. The view reads
`HeldSample` and never advances the grip. Saves from before the migration
equip their selected item directly. Loading discards queued key presses
and stows dedicated spell hands.

## Resuming a reload

`ChaosArmory` keeps a `GunReload` for each unfinished gun. The active
weapon is the only one that advances. `CancelReload` releases the hands
and retains the exact elapsed time, including partial strokes. A queued
start with no work can simply disappear. Changing items or beginning
a melee attack pauses work. Selecting a gun never starts reloading it
on its own. **R** resumes. The HUD shows the stage and percentage, with
a resume hint when no interaction prompt needs the space.

`HeldHands` lowers the old grip in 140 ms and raises the new one in
220 ms. A swap can start after contact. An early **R** waits for the
draw or the active stroke to finish. On resuming, the hand returns to
the saved pose over 140 ms before work advances. Only the remaining part
of a step counts toward work. Pausing withdraws the tool in about a
quarter second. A new action can take over during withdrawal.

| Gun | What changes in the armory | What the hands follow |
| --- | --- | --- |
| Dispatch revolver | At ejection return unfired rounds to reserve and empty the cylinder. At seating transfer up to six reserve rounds and turn one notch. Spent brass stays in its chamber until ejection. | [RevolverReload](../src/Chaos/Field/RevolverReload.cs) samples the hinge, extractor, hand and loader. Six separate cartridge joints match a partial cylinder. The cylinder owns the rounds from the seat cue. |
| Percussion carbine | Debit one cartridge as the paper enters the muzzle. The weapon becomes fireable at the end of the reload. | [MuzzleWork](../src/Chaos/Field/MuzzleWork.cs) feeds, rams and returns the rod. [CarbineReload](../src/Chaos/Field/CarbineReload.cs) sets the cap. A fitted cap remains visible through interruption. |
| Both flintlocks | Debit one shared cartridge at feed. Once charged, either can finish with an empty pouch. A gun paused before feed still needs a cartridge. | Map the shared muzzle work into each gun's timing. The flask, pan cover and cock follow the remainder of [FlintlockShot](../src/Chaos/Field/FlintlockShot.cs). |

After pausing a revolver, firing a retained or newly seated round
supersedes the unfinished action. Between ejection and seating the
cylinder stays empty. Pausing after seating closes the frame. On
resume the thumb checks the latch with the loader already put away.
For a one-shot gun, pause after feed and the
charge remains inside, even if the player uses the stock in melee.

`ArmorySave` records the selected item, both bayonet flags, cylinder
position and brass count, ammunition, active gun and all unfinished
timelines. Reload duration is captured when the work starts. Tuning
changes apply to the next fresh load. On restore, sample the saved pose
directly. A paused gun stays paused. An active gun continues. Older
saves without these fields start with no unfinished work and use the
old brass flag. Draw transitions, queued input and flying brass are
transient. Each rifle restores its own blade from its mounted flag.
Toggling **O** still sets that flag immediately while the glove plays
the fit or removal.

### Tuning checks

Change `ReloadSeconds` in [weapons.json](../content/tuning/weapons.json)
or use `range.set revolver reload 4` to stretch a whole sequence.
Change the shared cue in `GunReload` to move a transfer relative to the
hands. Cross cues in order in `ChaosArmory.Step`, including when one
step passes several. Keep presentation side effects out of that method.

At the default 2.60 s, the revolver ejects at about 0.52 s and seats
at 1.44 s. Both come from the same 3.48 s study curve. After one shot
from a fresh gun, pause near 0.85 s and expect 0 loaded and 41 in
reserve. Resume to 1.70 s of work and expect 6 loaded and 35 in
reserve. Repeated pauses or a save between those points must preserve
the counts.

### Motion from the world

[HandResponse](../src/Chaos/Field/HandResponse.cs) takes landing speed
from the player controller and the actual displacement of a shove
after collision resolution. A critically damped response produces a
short camera-space lag, bounded to 32 mm per axis. Aiming fades it out
to keep the sights centred. Tune impulse strength and damping there.

Solve the hand contacts first. Apply the response and draw to the
whole assembly, including the loader. Pass the same adjustment to
the unrecoiled release transform for the muzzle effects. Keep the
aim ray and collision results independent of that cosmetic offset.
The same response checks a swing more sharply against an immovable
surface than against a loose object.

## Firearms and cover

Open the developer menu with the backquote key (**~**). The **Range**
page has the following repeatable trials. Use **Restock ammo** if you want
to try another shot without waiting for a reload.

| Range control | What to look for |
| --- | --- |
| Shoot through oak | The carbine points through the closed half of the Northbank loading door at a blue case. One shot punches through the leaf and hits the case with less force. The other half of the doorway stays open. |
| Repair loading door | Restore just the missing cells in the oak, braces and handle. The case, walls and ground retain their damage. Visiting the station again resets the case and leaves the door alone. |
| Shoot loose cases | Fire at the red case, then reset and try a glancing hit. The point of impact affects the spin. Lower impulse to zero to try repeated hits on one case and see the slats split. |
| Blast at crosshair | Carve a large persistent crater, independently of the selected gun. |

**Equip** changes what is in hand. **Tuning weapon** chooses which entry
the sliders edit. The streak switch and powder smoke slider only affect
presentation. Smoke starts at 100%. Set it to 0% to isolate impact
dust and the flight streak. Keep the shot log open to see material, cells removed and
the remaining fraction of the original force at a case.

**Face customs door** (`chaos.goto customs-door`) aims at Winter Porte's
existing waterfront door. [Town walls and doors](valley-districts.md#shooting-through-buildings)
now use the same through-cover flight as the loading door. Their smaller
cells and rotated poses are handled in the building's local coordinates.

The wilderness cottage at `chaos.goto cottage` is an art study. Its 6.25 cm
scene and the separate hinged door mesh are outside the collision session
used by country shots. A bolt or bullet can fly through the visible house.
For a destructible door use **Shoot through oak** at Northbank. The
[carbine impact](art/northbank-loading-door.jpg) shows the opening and the case behind it.

### One shot through multiple surfaces

Worlds `Strikes` owns release, movement, collision order and the terminal
outcome. The player can change aim up to discharge. Once in flight the
shot travels along that direction at its configured speed, testing the
travelled segment on each step. The short warm streak follows the travelled path.
It has no collision of its own. No physics ball remains after impact.

[PowderShots](../src/Chaos/World/PowderShots.cs) answers `Through` at
each real contact with a solid surface or breakable. A continuation gives
Worlds a thickness in metres and a fraction of the original force. Worlds
spends time and range crossing the material and applies the remaining
travel to the same shot. Reaching empty space or unready ground produces
no artificial ground impact. A person stops the shot and takes one wound
scaled by the remaining force.

[ShotDamage](../src/Chaos/Voxels/ShotDamage.cs) reads the material of the
actual 12.5 cm cells. The length of the path through wood, plaster or
glass spends penetration power. A diagonal shot usually pays more. The
splintered area around the bore is wider than the path used to calculate
the cost. Stone and metal normally lose one cell and stop the shot. Earth
takes a shallow gouge. Moving cargo uses its current world-axis bounds
as a Worlds breakable. Cases take damage and a point impulse, with
temporary physical planks when they break. The interactive West Gate and
transitions between places remain separate from voxel doors.

| Gun | Reach in m | Speed in m/s | Penetration power | Impulse in N·s |
| --- | ---: | ---: | ---: | ---: |
| Carbine | 76 | 900 | 6 | 26 |
| Flintlock rifle | 76 | 900 | 7 | 30 |
| Revolver | 72 | 720 | 3 | 16 |
| Flintlock pistol | 72 | 680 | 4 | 21 |

Change the defaults in [weapons.json](../content/tuning/weapons.json) and
[ChaosWeaponData](../src/Chaos/Range/ChaosWeaponData.cs) together. One
unit of power covers one full cell at strength 1. Actor damage, impulse
and penetration are separate values. [BallEffects](../src/Chaos/Field/BallEffects.cs)
puts the flash of a moving shot along its travelled path and gives each
material its own burst. The barrel belongs to the camera model and only
supplies the visual origin.

### Firearm reach and active ground

The [detailed terrain](land-and-voxels.md#walking-a-street-of-20-houses)
extends 80 m around the player. Actors and shots use the inner 76 m.
Rifles use that full distance and pistols reach 72 m. Flight is straight
and the distance spent passing through cover counts against reach.

**~ → Range → Reach** allows up to 120 m for testing. A shot that leaves
active ground ends with “beyond ready ground” in the log. The 8 m
walking and 34 m practice range checks control how much ground must
finish loading before play can resume. The two practice lanes remain 32 m.

## Melee impacts

Choose **~ → Range → Melee at the wharf** or run `chaos.goto impacts`
to stand at the Northbank wharf with a sabre. The red mark identifies
the front case. Strike it with **U**, choose the same station again
and press **U** once more. The next cut
comes from the other side. Try **Enter** for a thrust. The case slides
back between the other two. Aim at a corner to put more spin on it.
Aim down at the fixed stack for a cut in wood. Resetting the loose cases
leaves damage to the wharf intact. For masonry, switch to the pickaxe.

* **Contact.** [MeleeContacts](../src/Chaos/World/MeleeContacts.cs) uses the
  accepted attack and the player's current eye and aim at the end of
  wind-up. A ray along the crosshair stops at the nearest solid within
  the weapon's reach. The Worlds line query accounts for a nearer actor
  or target board. A nearer case or wall blocks hits behind it for the
  whole contact window. The physical response happens once, after
  `Strikes.Step` confirms the swing. A cancelled wind-up cannot carve a hole.
* **Direction.** [MeleeStroke](../src/Chaos/Range/MeleeStroke.cs) samples the
  striking point on the same procedural curves as the hands, at contact
  and 20 ms earlier. The difference gives the incoming velocity, even on
  a headless host. Turn the camera-space result into right, up and forward
  before applying it in the scene. Actor pushes use the same direction
  with Worlds' horizontal movement, weight and guard rules.
* **Loose objects.** [LooseCargo](../src/Chaos/World/LooseCargo.cs) passes
  the contact point and impulse to Engine Dynamics. Effective mass and
  speed determine impulse, capped at 32 N·s. The solver handles spin,
  bounce, gravity and collisions against the streamed terrain. The three
  wharf cases and the blue depot case keep their positions, orientations,
  damage and velocities in the world save. Distant cases pause outside the live collider area. Flying chips are temporary and share a limit of
  32 bodies with the cases.
* **Fixed surfaces.** [ChaosVoxelCountry.Cut](../src/Chaos/Voxels/ChaosVoxelCountry.cs)
  starts at the exact 12.5 cm cell. Material strength and tool power decide
  whether it gives way. Sideways travel can take adjacent cells along the
  face. The pick can also bite one layer deeper. The sapper sledgehammer
  routes through [ChaosVoxelCountry.Smash](../src/Chaos/Voxels/ChaosVoxelCountry.cs)
  with a wider destruction pocket (0.42 m overhead crush, 0.36 m sweep)
  tuned to break masonry, brick, timber, and crates in heavy chunks. Iron
  bombs route through [ThrownBombs](../src/Chaos/World/ThrownBombs.cs) and
  [ChaosVoxelCountry.BlastAt](../src/Chaos/Voxels/ChaosVoxelCountry.cs) to
  excavate 2.6 m persistent craters while shattering nearby loose cargo
  and dealing line-of-sight-attenuated blast damage. The ordinary terrain
  edit path updates collision, distant rings, navigation, bridges and saves.
  A stopped blow still checks the hands. See `range.blows list` for the result.

This applies to country melee, including fists, pistol whips, stock bashes
and bayonets. The cottage pose study is separate. An idle weapon still
uses its camera-space hold when close to a wall.

## Timing to preserve

Seconds from the start of the motion. Contact is the centre crossing for
melee or the instant a shot leaves the bore. The last column is the
authored return to rest. A legal next input can come earlier.

| Action | Controller | Contact or release | Return to rest |
| --- | --- | ---: | ---: |
| Left jab / right cross / right hook | [Fists](../src/Chaos/Field/Fists.cs) | 5/30, 0.20, 0.30 | 0.40, 0.50, 0.72 |
| Sabre cut / thrust | [Sabre](../src/Chaos/Field/Sabre.cs) | 0.30, 8/30 | 0.84, 0.78 |
| Both rifles, bayonet / stock | [RifleMelee](../src/Chaos/Field/RifleMelee.cs) | 0.30, 0.40 | 0.90, 1.10 |
| Revolver / flintlock pistol whip | [PistolWhip](../src/Chaos/Field/PistolWhip.cs) | 8/30, 10/30 | 0.76, 0.88 |
| Pickaxe | [PickaxeSwing](../src/Chaos/Field/PickaxeSwing.cs) | 0.60 | 1.56 |
| Sapper sledgehammer crush / sweep | [SledgehammerSwing](../src/Chaos/Field/SledgehammerSwing.cs) | 0.72, 0.56 | 1.68, 1.46 |
| Iron bomb throw / short lob | [HandAction](../src/Chaos/Field/HandAction.cs) | 19/30 | 1.17 (2.0 s / 1.5 s fuse via [ThrownBombs](../src/Chaos/World/ThrownBombs.cs)) |
| Revolver | [RevolverShot](../src/Chaos/Field/RevolverShot.cs) | 4/30 | 0.49 (reload 3.48 via [RevolverReload](../src/Chaos/Field/RevolverReload.cs)) |
| Percussion carbine | [CarbineShot](../src/Chaos/Field/CarbineShot.cs) | 0.095 | 0.785 shot, 6.98 reload (scaled to `ReloadSeconds`) |
| Flintlock pistol / rifle | [FlintlockShot](../src/Chaos/Field/FlintlockShot.cs) | 0.20 | 0.88 shot, 9.04 / 10.58 reload (scaled to `ReloadSeconds`) |

The attack deeds in [weapons.json](../content/tuning/weapons.json)
start with `WindUp` matching these cues. [WeaponSpec.ToAttack](../src/Chaos/Range/ChaosWeaponData.cs)
also carries `Lasts` for the melee contact window and `Recovery` for
gameplay readiness. Changing `windup` with `range.set` leaves the procedural
curves unchanged today. Use the accepted attack's timing. Map anticipation to
the available wind-up, keep the final drive sharp and blend out of the
return when the next action starts. For a faster action, shorten the
gather first. Handle zero wind-up as immediate release.

Keep the characteristic 58–80 ms snap on the punches and firearm melee.
The pick spends 0.52 s lifting and only 0.08 s driving down. Its repeat
goes from `Gather` at 1.29 back to `Catch` at 0.25 while both hands keep
their grips. The sabre can link at `Contact + 0.16`. The fists accept one
follow-up after contact and start it at the end of the current punch.
Treat these as visual transition points. Check that a new legal attack
actually starts a new pose, especially where a controller ignores
`Begin` while active.

## Guards

| High guard | Pistol guard in the cottage |
| --- | --- |
| [![Both gloves covering the face](art/high-guard.jpg)](art/high-guard.jpg) | [![The left arm covers while the revolver drops](art/pistol-guard.jpg)](art/pistol-guard.jpg) |

In the country, the world supplies guard height. Pistols block with the
left arm, the sabre with the right, and fists, long guns and tools use both.
Resolve protection with the defender state, facing and timing in
`ChaosWorld.Guards`. Both sides spend the same persistent
[breath gauge](living.md) on held guards and blocked blows. The study also has **G** guards for the other
weapons. To use the pistol block, the off hand needs the fists mesh
with `offHandOnly: true` and must be free of the loader.

## Effects and verification

[ShotEffects](../src/Chaos/Field/ShotEffects.cs) projects the **unrecoiled**
carry from the viewmodel lens into the world lens. On the flintlock,
deliver scrape at 0.083 s, pan at 0.120 s and discharge at 0.200 s.
Process `Pan` before `Fire` if both are due, then call the controller's
`Presented()` once consumed. Use the final hold for `ShotEffects.Present`
to fade the light. A redraw must never fire again. Preserve origin shifts
and let smoke drift independently of the hands.

Run the focused baselines from the repository root.

```sh
dotnet test tests/Chaos.Tests --filter 'FullyQualifiedName~CottagePartyTests|FullyQualifiedName~RangeTests|FullyQualifiedName~ReloadTests|FullyQualifiedName~MeleeTests|FullyQualifiedName~PowderTests'
```

The [firearm tests](../tests/Chaos.Tests/PowderTests.cs) exercise a weak
shot, two screens in front of a soldier, the depot door, cargo breakup,
stone impacts, saved edits and repair.
The [pose tests](../tests/Chaos.Tests/CottagePartyTests.cs) sample real
rigs. The [range tests](../tests/Chaos.Tests/RangeTests.cs) exercise
combat directly. [Reload tests](../tests/Chaos.Tests/ReloadTests.cs)
cover save/load at each stage, ammunition accounting, the actual input
and GLB path during draws, the flight camera, the restored bayonet and
a landing with the real player controller.
[Melee tests](../tests/Chaos.Tests/MeleeTests.cs) compare the two cuts
and the thrust on one body, turn during wind-up, check obstruction and
reach, and verify persistent damage across travel and save/load.

Compare `chaos.goto fists` and the [other study controls](cottage-party.md)
with `chaos.goto range`. Use `range.select pistol`, `range.restock`,
`range.blows true` and `range.blows list`. Test actual country input too.
Use **U** to fire, **Enter** for melee and **R** to start, pause or resume.
The [debug commands](../src/Chaos/Range/ChaosRangeDebug.cs) can change the
armory directly, bypassing visual triggers. Compare the close board with
the soldier, turn during a flintlock wind-up and check a wall with
`range.wall east true`. Restore it with `range.wall east false`.
Record at normal speed and step the study with **J** then **N** to
inspect the contact. A pose alone cannot demonstrate that damage was
applied or blocked.
