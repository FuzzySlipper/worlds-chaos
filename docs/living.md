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

## Add an ability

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
  The current player, range soldiers and named residents go down at zero.
  An unprotected actor can die. The ledger owns fate and its time.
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
