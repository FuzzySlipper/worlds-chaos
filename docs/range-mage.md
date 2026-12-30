# Player casting and the range mage

Press **G** to [cast with equipment out](spellbook.md#cast-alongside-a-weapon) or **V** to [draw spell hands](#cast-from-the-first-person).
Open **~ → Range → Start mage duel** or enter `range.mage.start`.
You arrive with your current equipment. Start a sabre duel to switch opponents,
or use **Reset range** to dismiss the mage, disarm his remaining shots and
fill the holes from his fireballs. The mage counts as a practice target.
Start again to bring him back to his feet.

Try walking across the beam, getting behind a wall during the warning, and
shooting through the gold ward. Use **Mage casts** to isolate one spell.
The pictures below are from the country runtime at a distance of 5.5 m.
The default distance is 7 m.

| Bolt | Shield |
| --- | --- |
| [![Cold blue bolt leaving the mage](art/mage/bolt.jpg)](art/mage/bolt.jpg) | [![The mage behind the gold ward](art/mage/shield.jpg)](art/mage/shield.jpg) |
| **Fireball** | **Beam** |
| [![Fireball in flight](art/mage/fireball.jpg)](art/mage/fireball.jpg) | [![A violet beam reaches the player](art/mage/beam.jpg)](art/mage/beam.jpg) |

## Cast from the first person

Use **B** for the [spellbook](spellbook.md) or hold **F** for the quick
wheel. Either can choose the next spell while a weapon is out.

In country play press **V** to draw spell hands. The four-place spell
hotbar temporarily replaces the item row. Press **V** again to return to
the same weapon. An interrupted reload keeps its progress. Use **R** to
resume it once the weapon is back.

| Action | Mouse and keyboard | Standard controller |
| --- | --- | --- |
| Draw or stow spell hands | V | Y / Triangle |
| Choose bolt, fireball, beam or shield | 1, 2, 3, 4 | Cycle with the bumpers |
| Previous or next spell | Z / X | LB / RB |
| Cast bolt or fireball | Left click / U | Right trigger |
| Prepare a projectile and hold it ready, or cancel it | Right click / Q | Left trigger |
| Channel a beam or shield | Hold left mouse / U | Hold right trigger |
| Cycle both hands, left hand and right hand | O | Press the right stick |

Tap primary to cast a projectile immediately with its usual wind-up.
Alternatively press secondary to gather it first. Look around while it
waits, then press primary to send it with a short release. You can request
that release before the gather finishes. Press secondary again or change
spells to cancel for free. After ten seconds ready, the spell fades.

By default the bolt starts in the right hand, the fireball and beam use both hands,
and the ward starts in the left. Change a spell's hand choice between
casts. Beam always needs both. The choice changes the gesture and
[spell strength](spellbook.md#cast-alongside-a-weapon). The crosshair still aims the spell. The beam follows turns at its own rate and slows your walk.
You can move while casting, but cannot jump during a cast. The HUD shows
focus remaining and the cost per release or channel beat.

| Right-handed bolt | Two-handed beam |
| --- | --- |
| [![Pointing a bolt toward the cottage](art/player-casting/bolt.jpg)](art/player-casting/bolt.jpg) | [![Channelling while stepping sideways](art/player-casting/beam.jpg)](art/player-casting/beam.jpg) |
| **Fireball held ready** | **Fireball leaving both hands** |
| [![Both hands cupping a readied fireball](art/player-casting/ready.jpg)](art/player-casting/ready.jpg) | [![Opening the hands to release](art/player-casting/fireball.jpg)](art/player-casting/fireball.jpg) |

[![Stopping a beam at the shield](art/player-casting/shield.jpg)](art/player-casting/shield.jpg)

To try a block, set **Mage casts** to **beam** in **~ → Range** and start
the duel. Turn toward the mage and keep your shield up. Let it fall while
the beam is still on you to see the difference. **Player fireballs cause
ordinary world damage**, including fires, friendly fire and damage to you.
Reset repairs practice craters from the mage only.


## What the tells mean

| Spell | Warning | Recovery | Effect | Focus |
| --- | ---: | ---: | --- | ---: |
| Blue diamond · bolt | 0.5 s | 0.4 s | 18 m/s, 1.6 damage | 4 |
| Orange ring · fireball | 1.5 s | 0.7 s | 12 m/s, bursts over 2 m, up to 5 damage including the caster | 12 |
| Violet triangles · beam | 0.6 s | 0.6 s | 12 m, turns at 40°/s, 0.4 damage every 0.25 s for up to 3 s | 4 per beat |
| Gold ward · shield | 0.3 s | 0.3 s | Blocks magic within about 70° either side of facing. Bullets and melee pass through. | 4 every 0.5 s |

The table gives base values before hand modifiers. The Crossroads ring uses 8%, 25% and 2% of a full health bar for a bolt,
fireball and beam beat. Chaos multiplies those percentages by the starting
20 HP once. A tougher target withstands more hits. The ring's four light hits
translate to 4 HP for this practice opponent. Weapon damage still comes from
the Chaos weapon table. A flinch leaves a cast intact. A stagger breaks it.
Ordinary carbine shots currently flinch. A close bomb blast can stagger.

The mage rolls one attack after a 1.2–2 s pause. The default chances are
50% fireball, 20% beam and 30% bolt. A separate roll gives him a 50% chance
to raise a ward against an incoming spell or a firearm aimed his way during
its wind-up. He drops it 0.4 s after the threat passes. A carbine shot can draw his shield and still hit him.
You can keep moving through a cast. He walks slowly with a beam and turns
at the beam's rate. A full beam staggers the person still caught at the end.

`range.mage` reports the current action, distance, health, focus and flying
shots. `range.mage.only beam` and `range.mage.only all` change the next choice.
`range.mage.stop` leaves the craters in place. `range.reset` repairs them.
The Range sliders change the active world's tuning. Use `range.mage.defaults`
to restore [spells.json](../content/tuning/spells.json). Edit that file and
rebuild for lasting changes.

## How player and NPC casting connect

[ChaosSpells](../src/Chaos/World/ChaosSpells.cs) owns the common rules.
[RangeMage](../src/Chaos/Range/RangeMage.cs) owns only the opponent's
decisions, movement and practice cleanup. [PlayerCasting](../src/Chaos/Player/PlayerCasting.cs)
uses Engine input actions and a Worlds hotbar to choose one of the same definitions.

```csharp
world.Spells.Begin(world.Player, ChaosSpells.Bolt, aim: gaze.Forward);
world.Spells.Begin(world.Player, ChaosSpells.Beam, aim: gaze.Forward);
```

These are alternatives. Use `target:` with an actor id for a tracked target.
For an aimed line, keep feeding the look direction to `Strikes.Aim`. The bolt
and fireball support `hold: true`. Use `Strikes.LetsGo` to release a held
spell or end a channel, and `Strikes.PutsAway` to put away a readied spell.
The armory owns the draw transition. A press during the draw waits for the
hands to come up. Opening the pack or map cancels a prepared cast. Leaving
by signpost stows magic and hands the keys over to travel.

- `ChaosWorld.AttackOf` builds one Worlds attack from the spell definition.
  `Strikes` owns the action, interruptions, travel, contacts and beat timing.
  `LetsGo` pays once at release. `Pays` pays for subsequent beats only.
  A broken wind-up costs time. Already paid beats stay paid. Both actors
  use the [focus gauge](living.md) and health goes through `Harm`.
- `Cast.Bursts` sends the fireball through the existing `Blasts` rules.
  The practice version digs real craters on the range and records those
  cells for repair. It skips existing edits, spreading fire, town damage,
  cargo, cannons and powder chains. A live fireball can
  [blow through a building and start a fire](valley-districts.md#fireballs-and-spreading-fire).
- [SpellView](../src/Chaos/World/SpellView.cs) follows the warning, flying
  shots and the actual length of each beam in `KeptUp`. The mage wears the
  existing guard outfit and uses its Motion Studio movement clips. The
  floating seals are his current casting cue. For the player,
  [SpellCast.Follow](../src/Chaos/Field/SpellCast.cs) samples the procedural
  glove rig from the current warning, ready, release and recovery phases.
  The beam joins the projected hand light to the contact point. Where the
  shield blocks a beam, its visible end lands on the ward.
- Saving retains spell choices, wounds, spent focus and repairable terrain damage.
  Worlds 0.1.109-dev resumes both hands and flying shots. Player actions
  that depended on held keys are released. A practice duel stays off on
  load. See [the handoff rules](spellbook.md#wiring).

Run `dotnet test tests/Chaos.Tests --filter "PlayerCastingTests|MageTests|DuelTests"` to check
the caster, the shared rules and the existing sabre duel.
