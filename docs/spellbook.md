# Spellbook and quick wheel

In country play, press **B** to open the book. It pauses the world. Choose a
spell on the left to see its cost, cast time, effect and available hands.
**Select** closes the book with that spell chosen. Your weapon stays out.
The medallion beside the item bar shows the spell and its key.

[![Shield selected with the Dispatch Revolver equipped](art/spellbook/spellbook.jpg)](art/spellbook/spellbook.jpg)

## Arrange the wheel

Drag a spell to one of eight slots or click a slot to put the highlighted
spell there. Moving an assigned spell onto another trades their places.
Right-click to clear a slot. Removing a shortcut leaves the spell in the book.
The four starting spells sit at the compass points, leaving the diagonals free.

Hold **F** to slow the world to 15% speed. Move the mouse toward a spell
and release **F** to select it. You can still be hit. Right-click to
cancel. Releasing over an empty slot or tapping **F** without aiming also
keeps the previous choice. Opening either screen puts away a prepared spell
and ends a channel. Selecting a spell spends no focus.

[![Choosing the left hand for Shield on the wheel](art/spellbook/quick-wheel.jpg)](art/spellbook/quick-wheel.jpg)

| Action | Keyboard and mouse | Standard controller |
| --- | --- | --- |
| Open or close the book | B | Press left stick |
| Browse spells in the book | Up / Down | D-pad up / down |
| Assign in the book | 1–8 or drag | Bumpers to point, X to assign |
| Clear a slot in the book | Left / Right then Delete, or right-click | Bumpers then Y |
| Select from the book | Enter or click Select | A |
| Hold the wheel open | F | D-pad down |
| Point on the wheel | Mouse, 1–8 or Z / X | Right stick or bumpers |
| Change hand when available | O | Press right stick |
| Cancel the wheel | Right-click or Backspace | B |
| Cast or sustain with equipment out | G | LB / L1 |
| Ready or cancel with equipment out | T | RB / R1 |
| Weapon attack and guard | Left mouse / Q | Right / left trigger |
| Draw or stow magic | V | Y |

## Cast alongside a weapon

[![Shield ready beside the revolver hotbar](art/spellbook/shortcut.jpg)](art/spellbook/shortcut.jpg)

Select the revolver with **2**. Hold **F**, point left at Shield on the
default wheel and release **F**. Hold **G** until the gold ward rises,
then fire with the left mouse button. The right hand can shoot while the
left keeps the ward up. Release **G** to lower it. Try the same thing with
the sabre in slot **5**. The ward stops frontal magic. A blade or bullet
still gets through.

| Revolver and ward | Sabre and ward |
| --- | --- |
| [![Firing while keeping up the ward](art/independent-hands/wardshot.jpg)](art/independent-hands/wardshot.jpg) | [![Cutting with the sabre while guarding against spells](art/independent-hands/sabre.jpg)](art/independent-hands/sabre.jpg) |

- **G** casts the selected projectile. Hold it to sustain a ward or beam.
  **T** prepares a projectile. Press **G** to release it at the latest aim
  or **T** again to cancel for free. With a pistol, try firing a shot while
  holding a left-handed bolt ready.
- **Q** guards with the weapon or an empty arm. The pistol guard uses the
  left hand, so it can accompany a shot but must give way to a left-hand
  spell. The sabre guards with the right. Long guns and two-handed tools
  need both hands. Right mouse still aims a gun.
- **V** puts the weapon away and draws spell hands. Use the existing
  [casting controls](range-mage.md#cast-from-the-first-person) in this mode.
  Press **V** again to return to your weapon.

| Hand | Starting strength | What stays available |
| --- | ---: | --- |
| Left | 80% | A pistol, a sabre or a thrown bomb in the right hand |
| Right | 100% | The left arm can guard with a pistol. The right must finish spell recovery before it can attack or guard again. |
| Both | 125% | Neither hand. Use fists or put the weapon away with V. |

With a pistol, sabre or bomb, change hands in the book or point to a spell
on the wheel and press **O**. Long guns, picks and sledges lend the left
hand. It must come back before a shot, swing or reload. Casting interrupts
a reload without discarding the stage or refunding a cartridge. Use **R** to
resume it once the hand returns.

[![Preparing a fireball while carrying the carbine](art/independent-hands/rifleball.jpg)](art/independent-hands/rifleball.jpg)

Fists use both hands. **Beam always needs both**, so switch to **V** first
if holding equipment. In dedicated casting mode **O** can still change
the other spells between left, right and both. The book remembers the
preference for each spell. Forced grips leave that preference intact.

Strength scales spell damage, the ward's protection angle, and the force
and impulse of a fireball. Focus prices and blast radii stay fixed. The
range mage keeps the practice values. The percentages live in
[spells.json](../content/tuning/spells.json).

## Wiring

[SpellFolio](../src/Chaos/Player/SpellFolio.cs) and
[PlayerCasting](../src/Chaos/Player/PlayerCasting.cs) resolve the selected
hand before the shared spell rules create an attack. The book projects
the same cost and strength. The wheel uses its own Worlds hotbar. Neither
screen starts a deed. The item row stays available until **V**.

- Weapon and soldier attacks declare `Needs` in the tuning tables. Player
  weapons also declare `GuardWith`. Spells declare their normal hand or
  require both. `Strikes.Begin` decides whether the hands are free. Its
  returned deed number distinguishes a start from a refused command.
  The spell and the weapon share one actor, guard, stagger and clock.
- Read `Doing.Of(hand)` for contact, aiming, held spells and the view.
  Release or cancel by deed. A spell can be active while the aggregate
  view shows a weapon. `ChaosCountryArms` uses the existing glove rig and
  samples the warning and recovery. The armory's [shared grip](first-person-combat.md#country-grip-transitions)
  returns the support hand on the same recovery that frees it to fire.
- `ChaosSave.Spells` stores selection, preferences and slots. Worlds'
  fight save stores both actions and shots. On load, ordinary casts and
  attacks continue. Release the player's guard and channels and put away
  spells waiting for a key, leaving the other hand alone. NPCs keep
  their own orders. Restore fireball force from the saved shots by deed.
  Match the blast name too so an ignited keg uses its own strength.

Run `dotnet test tests/Chaos.Tests --filter "IndependentHandsTests|SpellFolioTests|PlayerCastingTests|FightSaveTests"`.
