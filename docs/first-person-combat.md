# Integrating procedural first-person animation with combat

**Start with the attack acceptance path.** The game already plays the six
weapon models in country combat. The [cottage study](cottage-party.md)
also has punches, a high guard and a guard for every weapon. Those poses
are ready to reuse. The country armory still has six items, no punch
deeds and no rule for mitigating a blow with a guard.

This describes the code at `5cedce4`. The integration steps below are
recommendations. Damage, reach, guard coverage and interruption costs
are gameplay decisions still to make.

For the later [spellcasting study](cottage-party.md#try-spellcasting), see
[SpellCast](../src/Chaos/Field/SpellCast.cs). A single motion can drive
either arm or the pair. A channel keeps a wrapping visual phase, so
measure gameplay duration and costs independently of that phase.

| Where to look | What it owns today |
| --- | --- |
| [CottageParty](../src/Chaos/Field/CottageParty.cs) | Visual reference. `Advance` steps the actions. `Present` handles study controls, root transforms, hands and effects. |
| [ChaosProduct](../src/Chaos/ChaosProduct.cs) | `HandleCountryWeaponInput`, `StepWorld` and the choice between the study and normal play. Entering the study disposes the country arms. |
| [ChaosWorld](../src/Chaos/World/ChaosWorld.cs) | `BeginPlayerAttack`, live aim, Rusty Worlds `Strikes` and `Harm`, actor and breakable outcomes. |
| [ChaosArmory](../src/Chaos/Range/ChaosArmory.cs) | Selected item, ammunition, reserves, reload progress, sabre alternation and each rifle's bayonet state. |
| [ChaosCountryArms](../src/Chaos/Range/ChaosCountryArms.cs) | Country presentation. Loads the rigs, steps motion, publishes viewmodel facts and applies joint overrides. Extend this path with the existing [Field](../src/Chaos/Field) controllers. |

## How the motion is built

The first-person arms are custom skinned meshes. The GLBs supply geometry,
joint pivots, weights and fitted grips. C# supplies the motion at runtime.
The third-person cast uses a separate rig and clips. You can tune a punch
or a reload in C# without opening Studio or rebaking the mesh.

| Phase | What to keep together |
| --- | --- |
| Start | Keep one controller per item across frames. Resolve joints by name when loading the rig. Call `Begin` once for the chosen action, or `Input` for the pick. |
| Step | Advance elapsed seconds with `Step`. Detect a cue when `previous < cue && current >= cue`. A long step may cross several cues. |
| Position | `FieldKit.Pose` gives the base carry. The action's `Hold` moves the whole item and its fixed grip. Publish that transform on `RenderLayer.Viewmodel`. Punches keep the common root and move the two arms through joints. |
| Articulate | Pass the same final hold to the hand solver. Submit the returned overrides with `engine.Animation.SetPose`. The buffers are reused, so consume them before sampling again. An empty cached result from `SupportHand.Pose` means leave the last pose alone. |
| Finish | Apply the resting overrides once, including persistent parts such as the cylinder and blade. Clear transient props and queued inputs on interruption. Dispose instances when leaving the presentation. |

The [workshop](../scripts/atelier/workshop.mjs) authors in centimetres with
`+Z` forward. Runtime holds use metres, radians and `-Z` forward. The viewmodel
has a 55.1° vertical field of view. Keep contact on the prop in model space,
then solve the [sleeve](../src/Chaos/Field/Sleeve.cs) back to the shoulder.
For a handoff, move the glove and prop together until the receiving joint
takes over. The [art guide](art-direction.md#make-motion-sell-the-weight)
shows the wrist and silhouette checks.

## One accepted action, one visual start

1. **Separate an attempt from a start.** `HandleCountryWeaponInput`
   currently calls `TriggerAttack` when `BeginPlayerAttack` returns
   `true`. That can mean a refusal was handled. The unmounted bayonet
   case in [RangeTests](../tests/Chaos.Tests/RangeTests.cs) returns
   `true` **and** records `Refused`. Use the player branch of
   `ChaosWorld.Began` as the positive signal. It already calls
   `Armory.OnAttackBegan` once to pay the cost. Pass the accepted
   `attack.Name` and its start time to the presentation once, replacing
   the old trigger. Keep rendering calls out of the world. The optional
   blow log is useful for diagnosis only.
2. **Choose the stroke once.** Pass through the accepted forehand,
   backhand, jab, cross or hook. The study's `Sabre.Begin` and
   `Fists.Begin` choose the next side internally. Give combat a way to
   start the explicit stroke so a refused press, swap or recreated rig
   cannot reverse the sequence. A buffered press requests another action
   when eligible. Start its motion only on acceptance. Each repeated pick
   blow also needs its own accepted attack.
3. **Advance on admitted game time.** Keep `AimPlayerAttack` updating
   through wind-up. A flintlock can turn between the pan flash and the
   shot. Step the motion once per fixed step alongside the attack. Use
   host elapsed time for visual transitions such as inspection. Rendering
   twice without a step must leave ammo, damage and action time unchanged.
   When catching up after a delayed start, account for the elapsed steps
   once. Avoid advancing the same interval again in `ChaosCountryArms.Step`.
4. **Let combat resolve contact.** The animation puts the striking end
   on the centre ray at the intended instant. World reach, arc, occlusion,
   projectile flight and damage belong to `Strikes` and the game rules.
   The short distances used to frame hands in front of the camera are
   unsuitable as world hit distances. Combat must also work with
   `HasVisuals == false`.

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
| Revolver | [RevolverShot](../src/Chaos/Field/RevolverShot.cs) | 4/30 | 0.49 (reload 3.48 via [RevolverReload](../src/Chaos/Field/RevolverReload.cs)) |
| Percussion carbine | [CarbineShot](../src/Chaos/Field/CarbineShot.cs) | 0.095 | 0.785 shot; 6.98 reload (scaled to `ReloadSeconds`) |
| Flintlock pistol / rifle | [FlintlockShot](../src/Chaos/Field/FlintlockShot.cs) | 0.20 | 0.88 shot; 9.04 / 10.58 reload (scaled to `ReloadSeconds`) |

The fourteen existing deeds in [weapons.json](../content/tuning/weapons.json)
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

## Bring fists and guards into country play

| High guard | Pistol guard |
| --- | --- |
| [![Both gloves covering the face](art/high-guard.jpg)](art/high-guard.jpg) | [![The left arm covers while the revolver drops](art/pistol-guard.jpg)](art/pistol-guard.jpg) |

1. Add fists to the armory's item order, normalization, primary and melee
   choices, saved selection and `ChaosCountryArms.ItemFromName`. Add the
   three punch deeds to `WeaponIds`, built-in defaults and JSON. Today
   an unknown item can silently select the carbine. The inventory key
   `pistol` already maps to the `revolver` deed.
2. Load [fists.glb](../content/atelier/fists.glb) as in `CottageParty`.
   Use finish rows **2, 3, 5, 6, 7, 8, 9, 10** in that order. The mesh
   uses eight slots. Append its appearance at `(int)FieldItem.Fists`.
   [FieldKit](../src/Chaos/Field/FieldKit.cs) cycles fists before the
   sabre but stores the fists slot after it. Verify `HasVisuals` with
   real content since the country constructor catches load failures.
3. Keep guard intent, the visual blend and effective protection distinct.
   Call `kit.StepGuard(seconds, held)` once per step when the hands are
   available. Release it on stow or swap. The study raises fists in
   0.15 s, rifles in 0.25 s, the pick in 0.28 s and the other weapons
   in 0.19 s. All lower in 0.17 s. It permits punches and sabre attacks
   from guard and keeps guns and pick idle until guard clears.
4. In `BuildFacts` and `UpdatePoses`, pass `kit.Guard` to
   `SupportHand.Pose`, `FlintlockShot.Pose` and `PickaxeSwing.Pose`.
   The pick needs updates throughout the lift and one after release.
   The sabre uses its raised hold. For fists call `Fists.Pose(hold, guard)`.
   For either pistol, publish a second viewmodel with its own stable ID,
   the fists appearance and an identity root. Use that root for
   `Fists.Pose(identity, guard, offHandOnly: true)`. The pistol already
   has the right glove. Keep the loader and this block mutually exclusive.
5. Decide the country binding explicitly. **G** guards in the study and
   cycles grass outside it. Right mouse and **Q** aim guns. If guard
   reduces damage, evaluate defender state, facing and timing when the
   incoming blow resolves. `ChaosWorld.BlowOf` is the current game rule
   for actor damage. Keep those decisions independent of camera pose and
   the availability of a rendered player.

## Resolve state differences before relying on the pictures

| Area | Current difference | Integration guidance |
| --- | --- | --- |
| Selection | The armory changes immediately. `FieldKit.Selected` can differ from `Showing` until the weapon drops out of frame. `Busy` freezes that draw. | Resolve a press during a swap before accepting a deed. Keep one item in charge of both hands. Cover input, debug selection, save/load and returning from the cottage. |
| Bayonet | `ToggleBayonet` changes the combat flag immediately. [RifleBayonet](../src/Chaos/Field/RifleBayonet.cs) seats at 1.51 s of a 2.52 s fit and reverses faster on removal. | Restrict the toggle to rifles. Agree on when the fitted deed becomes available. Restore each blade directly from its own flag, including after an interrupted fit. |
| Carbine and flintlocks | Split: firing plays only recoil and leaves the lock spent (half-cock, cap gone / frizzen open). Reload (`R` in country play, `K` in the cottage study) triggers [muzzle work](../src/Chaos/Field/MuzzleWork.cs), capping/priming, and smooth cancellation in lockstep with `ChaosArmory`. | Preserve the mounted bayonet cant, cap or priming work, spent lock state across swaps/saves, and regrip. |
| Revolver | [RevolverReload](../src/Chaos/Field/RevolverReload.cs) scales its pacing to `ChaosArmory.ReloadDuration`, syncs brass/rounds when idle, and routes cancellation to both hands and armory. | Still future work: drive eject/seat milestones from one shared event if partial-stage resumable reloads are added. |

For the planned ability to fumble out of a reload, keep completed stages
on the weapon. Record irreversible changes once. After ejection, cancelling
must leave empty chambers. Once rounds are transferred, resuming must
neither seat them twice nor refund the spent reserve. Withdraw the tool
and recover the hands before another grip takes over. `ArmorySave`
currently saves load, cases, reserves, selection and bayonets. Resumable
reload stages are future work.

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
dotnet test tests/Chaos.Tests --filter 'FullyQualifiedName~CottagePartyTests|FullyQualifiedName~RangeTests'
```

The [pose tests](../tests/Chaos.Tests/CottagePartyTests.cs) sample real
rigs. The [range tests](../tests/Chaos.Tests/RangeTests.cs) exercise
combat directly. Add a test through normal product input that observes
both the accepted deed and the displayed motion. Try a refused attack,
a fast follow-up, a switch during recovery and a cancelled reload on
each side of a transfer. Check one outcome per accepted action and no
attack effects on refusal.

Compare `chaos.goto fists` and the [other study controls](cottage-party.md)
with `chaos.goto range`. Use `range.select pistol`, `range.restock`,
`range.blows true` and `range.blows list`. Test actual country input too.
Use **U** to fire, **Enter** for melee and **R** to reload or cancel.
The [debug commands](../src/Chaos/Range/ChaosRangeDebug.cs) can change the
armory directly, bypassing visual triggers. Compare the close board with
the soldier, turn during a flintlock wind-up and check a wall with
`range.wall east true`. Restore it with `range.wall east false`.
Record at normal speed and step the study with **J** then **N** to
inspect the contact. A pose alone cannot demonstrate that damage was
applied or blocked.
