# Duel the range mage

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

## What the tells mean

| Spell | Warning | Recovery | Effect | Focus |
| --- | ---: | ---: | --- | ---: |
| Blue diamond · bolt | 0.5 s | 0.4 s | 18 m/s, 1.6 damage | 4 |
| Orange ring · fireball | 1.5 s | 0.7 s | 12 m/s, bursts over 2 m, up to 5 damage including the caster | 12 |
| Violet triangles · beam | 0.6 s | 0.6 s | 12 m, turns at 40°/s, 0.4 damage every 0.25 s for up to 3 s | 4 per beat |
| Gold ward · shield | 0.3 s | 0.3 s | Blocks magic within about 70° either side of facing. Bullets and melee pass through. | 4 every 0.5 s |

The Crossroads ring uses 8%, 25% and 2% of a full health bar for a bolt,
fireball and beam beat. Chaos multiplies those percentages by the starting
20 HP once. A tougher target withstands more hits. The ring's four light hits
translate to 4 HP for this practice opponent. Weapon damage still comes from
the Chaos weapon table. A flinch leaves a cast intact. A stagger breaks it.
Ordinary carbine shots currently flinch. A close bomb blast can stagger.

The mage rolls one attack after a 1.2–2 s pause. The default chances are
50% fireball, 20% beam and 30% bolt. A separate roll gives him a 50% chance
to raise a ward against an incoming spell or a firearm aimed his way during
its wind-up. He drops it 0.4 s after the threat passes. The firearm reaction
lets you draw out his shield with the equipment currently available.
You can keep moving through a cast. He walks slowly with a beam and turns
at the beam's rate. A full beam staggers the person still caught at the end.

`range.mage` reports the current action, distance, health, focus and flying
shots. `range.mage.only beam` and `range.mage.only all` change the next choice.
`range.mage.stop` leaves the craters in place. `range.reset` repairs them.
The Range sliders change the active world's tuning. Use `range.mage.defaults`
to restore [spells.json](../content/tuning/spells.json). Edit that file and
rebuild for lasting changes.

## Connecting a player or another caster

[ChaosSpells](../src/Chaos/World/ChaosSpells.cs) owns the common rules.
[RangeMage](../src/Chaos/Range/RangeMage.cs) owns only the opponent's
decisions, movement and practice cleanup. A player action can use the same
call the tests use today.

```csharp
world.Spells.Begin(world.Player, ChaosSpells.Bolt, aim: gaze.Forward);
world.Spells.Begin(world.Player, ChaosSpells.Beam, aim: gaze.Forward);
```

These are alternatives. Use `target:` with an actor id for a tracked target.
For an aimed line, keep feeding the look direction to `Strikes.Aim`. The bolt
and fireball support `hold: true`. Use `Strikes.LetsGo` to release a held
spell or end a channel, and `Strikes.PutsAway` to put away a readied spell.
No spell is bound to player input yet.

- `ChaosWorld.AttackOf` builds one Worlds attack from the spell definition.
  `Strikes` owns the action, interruptions, travel, contacts and beat timing.
  `LetsGo` pays once at release. `Pays` pays for subsequent beats only.
  A broken wind-up costs time. Already paid beats stay paid. Both actors
  use the [focus gauge](living.md) and health goes through `Harm`.
- `Cast.Bursts` sends the fireball through the existing `Blasts` rules.
  The practice version digs real craters on the range and records those
  cells for repair. It skips existing edits, spreading fire, town damage,
  cargo, cannons and powder chains. Other casts can use normal blast damage.
- [SpellView](../src/Chaos/World/SpellView.cs) follows the warning, flying
  shots and the actual length of each beam in `KeptUp`. The mage wears the
  existing guard outfit and uses its Motion Studio movement clips. The
  floating seals are the current casting cue. Bespoke casting poses and
  connecting the [first-person hand studies](first-person-combat.md) remain
  separate art and player-control work.
- Saving retains wounds, spent focus and repairable terrain damage.
  Loading leaves the duel off. Worlds 0.1.103-dev does not restore active
  strikes, channels or flying shots. Shared combat saves are tracked in
  rusty-worlds #13157.

Run `dotnet test tests/Chaos.Tests --filter "MageTests|DuelTests"` to check
the caster, the shared rules and the existing sabre duel.
