# Actor health, conditions and ground effects

The player, soldiers, convoy crew and residents all go through
[ChaosWorld.Make](../src/Chaos/World/ChaosWorld.cs). Each actor has Engine
stats and tracks, a Worlds `Condition` and one identity in the ledger.
[ChaosLiving](../src/Chaos/World/ChaosLiving.cs) supplies the game's rules for
`Bodies` and `Zones`. The same world clock drives the people, the wagon and
the effects.

## Try it

In country play open **~ → Living → Visit firing range**. The page shows you
and the nearest awake person. Its buttons affect the real actors and the
changes can enter your saves.

1. Spend focus and fortify either person. The maximum health rises for 15
   seconds. Existing wounds remain. Focus starts recovering after two quiet
   seconds. Its low mark comes on at 20% and clears at 40%.
2. Start bleeding. Use a field bandage from the pack to stop it. A bandage
   works even before the first point of health is lost.
3. Lay a scorch circle. You and the close soldier should each lose half a
   point after a second. Walk out or clear the circle. Lay a recovery circle
   to heal those still standing. A downed soldier needs help up or a range
   reset. Save and reload partway through a circle to check the next tick.
4. The same effects apply in ordinary play around spreading voxel fires.
   Standing in flames hurts. Leaving the heat stops that exposure.

For live debugging, `living.status` prints both actors. `living.try player focus`
accepts an awake actor number in place of `player` and also understands
`bleed`, `cure` and `fortify`. The ground commands are `living.zone scorch`,
`living.zone refuge` and `living.zone clear`. Clear removes the trial circles
only. The cottage spell studies still preview arm motion separately.

## Permanent deaths and vacancies

Only the player and the firing range's practice soldiers go down when they
run out of health. Townspeople, including named post holders, wagon crew and
Winter Porte residents, die. **~ → Living** affects the real world. Starting
a fire or putting a damaging circle under a resident can kill them.
**Help up** and `chaos.revive` still help someone already down, including
in an older save. They cannot raise the dead.

A death changes the ledger once. The body stays at the place of death with
the pack that person had. Many residents currently carry nothing. At each
death, `Roster.ClearOldest` keeps up to **12** bodies on the same connected
ground, set by `BodiesToKeep` in [living.json](../content/tuning/living.json).
The valley shares a limit across settlements. The separate Watchhouse has
its own. Where there is no loaded body, use the wagon's position or the
resident's usual place. In Winter Porte that means their assigned spot,
then a doorstep or the town gate if no spot was assigned. Clearing an old body removes its belongings and leaves the person
dead across saves.

### What Redgate sees

The existing two-hour handover applies to an empty post. The examples
assume the usual deputies are alive and available.

| Loss | Consequence |
| --- | --- |
| Bram, Northbank factor | A scheduled dispatch can wait for Osric to take the desk. He can read the surviving depot book and receipts waiting there. Bram's private conversations stay with Bram. |
| Maren, storekeeper | The wagon can still unload grain during the vacancy. Nobody signs for that load, so the factor can send an inquiry. Hale can take over. If Hale is gone too, Mercer can do both the watch and the store. New receipts bear the actual signer's name. |
| Tomas, wagon driver | The escort can take the reins after ten seconds on the road. Osric can fill the next driver vacancy. Losing both crew strands the wagon with its cargo until someone deals with it. Filling a post cannot move that wagon home. |
| Mercer, watch captain | The watch follows the same succession rules. The west gate and lever remain physical objects. A new title does not create another patrol. |

If nobody is eligible, `chaos.grain` shows the unfilled post. In Winter
Porte, death releases the resident's place at work, in the market or at
home. The town runs its ordinary seat assignments for the survivors. It
does not spawn a replacement shopkeeper. Use `chaos.porte.people` to inspect
the roster.

The post schedule and what people know are separate. A nearby, awake
witness can see a death within **20 m** (`WitnessMetres`) in a forward
120-degree cone with a clear line of sight. A witness can tell the player
in conversation. A distant death creates no automatic news bulletin.
`chaos.knows` inspects one person's accounts. Orders keep the identity of
the factor who issued them and signed receipts keep their signer in transit.

[MortalityTests](../tests/Chaos.Tests/MortalityTests.cs) follows near and
distant vacancies through a save and three days, checks grain conservation,
empties Winter Porte, and exercises protection, witnesses and carried goods.

## Add an ability

The [range mage](range-mage.md) uses the shared spell catalogue for bolts,
fireballs, beams and shields. See that guide for costs, timing and controls.

- Use one definition for the player and NPCs. Give it the actor id that paid
  and the actor or place it reached. Let Worlds decide the action timing and
  contacts. A hand animation can follow the action without paying for it or
  dealing a second hit.
- Check a cost before committing and call `Living.SpendFocus(who, cost)` at
  the payment point. A failed payment leaves the gauge alone. Use
  `Bodies.Change` for other instant gauge changes. Guard costs and rations
  already use the breath gauge.
- Send a direct injury or recovery through `Harm.Hurt` or `Harm.Heal`.
  Protection belongs in `ChaosWorld.Protects` and individual ledger overrides.
  The player and practice soldiers go down at zero. Other people die. The ledger owns fate and its time.
- Give timed changes through `Bodies.Give` with the source actor in `by`.
  For example, `Fortified` changes an Engine stat for its lifetime. A pulse's
  `Takes` function must be pure because Worlds also uses it to find the next
  consequence. Positive values harm and negative values heal. Use
  `Bodies.EndAll` with a specific selection for a cure.
- Lay a ground effect with `Zones.Lay(kind, spot.Place, spot.Feet, lasts, by: caster)`.
  Use place coordinates, including after a scene rebase. Declare whether
  walkers avoid it, its height, how it stacks and what happens to the
  condition when someone goes down or leaves. Register stable save names in
  `EffectNamed` and `ZoneNamed`. Keep strengths, limits and rates in
  [living.json](../content/tuning/living.json), embedded at build time.
- Durations passed to Worlds are world seconds. Multiply a duration in
  play seconds by `Clock.Pace` and divide a per-play-second rate by the pace.

## Saves and the clock

`ActorKept` stores pack and layout independently of current health, permanent
changes to base maxima and `ConditionState` (effects, gauges, marks and
recovery delays). A full health track needs no saved wound. Make the base
stats first, restore the condition once, then restore health against the
resulting maximum. This also reads older saves that have only gear. A
packless person can have a wound, and an emptied pack stays empty.

The steady clock line advances awake bodies before `Roster.Lived`. Time
passages use `Roster.Pass`. The roster calls `Bodies.CatchUp` for elapsed
time. The due lines for bodies and zones precede posts and journeys. Use a
scoped `Roster.Visit` when an absent person's present state matters. It can
settle a wound, so read their fate after the visit. The existing post and
wagon rules use the ledger's actual time of falling.

In Worlds 0.1.103-dev, `Bodies.Next` covers awake actors. Until Worlds exposes
the next consequence for an absent person, `CheckWhileAway` schedules roster
visits at the bleeding effect's own beats for the small pool of post candidates
and crew. A long wait can then include the handover while their ground is
unloaded. The visit list is rebuilt from conditions on load.

`Zones.Step` observes bodies after movement. Contact effects end on departure.
The signpost passage excludes the traveller's parked body while a wound travels
with them. A future road encounter must use the traveller's actual road
position. The grids use `ZoneCells` for routing and `Zones.MayStep` for local
movement. These checks let a walker move out of danger.

`ZonesState` keeps timed circles, owners, occupants and pulse timing.
[Live fire](../src/Chaos/World/ChaosLiving.Fire.cs) uses place-owned zones
derived from burning cells. Each four-metre tile narrows the search. Engine
samples at the feet and torso decide exposure. Only present, simulated fire
creates these zones. They disappear when the fire is gone. This adds no
independent save of the fire simulation. An ongoing attack, cast or shot
in flight still needs the shared Worlds combat save work.

[LivingTests](../tests/Chaos.Tests/LivingTests.cs) exercises byte round trips,
streaming, overlapped areas, a signpost journey, gauge timing and a distant
handover. Run it with `dotnet test tests/Chaos.Tests --filter LivingTests`.
