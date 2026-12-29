# Spellbook and quick wheel

In country play, press **B** to open the book. It pauses the world. Choose a
spell on the left to see its cost, cast time, effect and available hands.
**Select** closes the book with that spell chosen. Your weapon stays out.
The medallion beside the item bar shows which spell **V** will draw.

[![Fireball selected with the Dispatch Revolver equipped](art/spellbook/spellbook.jpg)](art/spellbook/spellbook.jpg)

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

[![Choosing the left hand for Beam on the wheel](art/spellbook/quick-wheel.jpg)](art/spellbook/quick-wheel.jpg)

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
| Draw or stow magic | V | Y |

## Hands and weapons

With a revolver, flintlock pistol, sabre or iron bomb, choose left or right.
A long gun or two-handed tool leaves the left hand for magic. With fists,
the book selects both hands. A forced grip leaves the spell's preferred
hand intact. The book records edits as you make them. On the wheel a hand
change is a preview until you release on that spell.

[![Fireball beside the weapon and item bar](art/spellbook/shortcut.jpg)](art/spellbook/shortcut.jpg)

For now **V** still draws [the existing casting rig](range-mage.md#cast-from-the-first-person).
With magic drawn, all three gestures are available and **1–4** still select
the four spells in their original order. Changing a wheel slot leaves both
that order and the item bar intact. Independent weapon actions, hand-specific
recovery and power differences await the shared hand work.

## Wiring

- [SpellFolio](../src/Chaos/Player/SpellFolio.cs) reads the same spell
  definitions as the player and mage. It owns a separate Worlds hotbar for
  the wheel. Its press chooses the spell through `PlayerCasting`. Only the
  existing cast action can start a spell.
- The [book and compass](../ui/spell-folio.ts) send book edits through the
  `chaos.spells` intent. Chaos resolves the equipment restrictions and
  projects the current choices, bindings and numbers. Mouse and stick aim
  reach the wheel before camera rotation. Worlds controls the time rate.
- `ChaosSave.Spells` keeps the chosen spell, hand preferences, any hand
  forced by that selection, and eight spell IDs or empty places. Older
  saves get the compass defaults. No menu, pointer, preview or pending
  button press survives a load.
- When independent hands arrive in Worlds (#13181), feed the grip choices
  from the shared action rules into `SpellFolio.Grip`. Keep power, timing,
  action overlap and interruption in combat. The UI should display those
  answers for the current equipment.

Run `dotnet test tests/Chaos.Tests --filter "SpellFolioTests|PlayerCastingTests"`
for selection, saves, modal input and the handoff to first-person casting.
