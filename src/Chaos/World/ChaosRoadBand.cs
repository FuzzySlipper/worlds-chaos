using System.Numerics;
using Chaos.Range;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Serializable state for the independent Ridge Outriders patrol/raiding band on the shared
/// <see cref="Journeys"/> clock, keeping its encounter run counter and current player-spotted ambush state.
/// </summary>
internal sealed record RoadBandSave(
    int EncounterRun = 1,
    double? SpottedPlayerAt = null,
    bool ReturningOnGrainRoad = false);

/// <summary>
/// One independent armed road band ("Ridge outriders": Vane and scout Tamsin) riding on the shared
/// <see cref="ChaosConvoy.Journeys"/> and world <see cref="RustyWorlds.Time.Clock"/>.
/// Rides south from Winter Porte ridge onto the Grain Road behind the noon watch, patrols between
/// Northbank's south approach and Redgate's outer road (stopping short of the Crown's West Gate),
/// spots travellers asymmetrically via <see cref="RoadSightings"/>, pursues strictly through
/// <see cref="ChaosNoticing"/>, and fights by the shared <see cref="Strikes"/> / <see cref="Doing"/> ring rules.
/// </summary>
internal sealed class ChaosRoadBand
{
    /// <summary>Outrider road speed in metres per second of play (brisker than the 1.4 m/s grain wagon).</summary>
    internal const double Speed = 1.85;

    /// <summary>Spacing between leader Vane and scout Tamsin when riding/marching in formation.</summary>
    internal const float ScoutSpacing = 2.6f;

    /// <summary>Pursuit run speed in m/s when closing on a spotted target on live cube ground.</summary>
    private const float PursuitSpeed = 3.2f;

    /// <summary>Window (world seconds) after spotting the player during which closing contact forces an ambush meeting.</summary>
    internal const double AmbushMemorySeconds = 180.0;

    internal static readonly ActorOrigin
        LeaderOrigin = ActorOrigin.Named("raider-lead"),
        ScoutOrigin = ActorOrigin.Named("raider-scout");

    private static readonly Color
        LeaderCoat = new(.52f, .18f, .16f, 1),
        ScoutCoat = new(.36f, .34f, .22f, 1),
        Skin = new(.80f, .63f, .48f, 1),
        HatDark = new(.18f, .16f, .16f, 1);

    private readonly ChaosWorld world;
    private readonly double pace;
    private readonly Dictionary<ActorId, float> swingCooldowns = [];
    private int encounterRun = 1;
    private double? spottedPlayerAt;
    private bool returningOnGrainRoad;

    internal ChaosRoadBand(ChaosWorld world, double pace, RoadBandSave? saved = null)
    {
        this.world = world;
        this.pace = pace;
        Leader = world.Ledger.Know(LeaderOrigin);
        Scout = world.Ledger.Know(ScoutOrigin);
        if (saved is not null)
        {
            encounterRun = Math.Max(1, saved.EncounterRun);
            spottedPlayerAt = saved.SpottedPlayerAt;
            returningOnGrainRoad = saved.ReturningOnGrainRoad;
        }
    }

    internal ActorId Leader { get; }
    internal ActorId Scout { get; }
    internal int EncounterRun => encounterRun;
    internal double? SpottedPlayerAt => spottedPlayerAt;
    internal bool ReturningOnGrainRoad => returningOnGrainRoad;

    internal Journey? Way =>
        world.Convoy.Journeys.TryGet(ChaosMap.RoadBandId, out Journey? one) ? one : null;

    internal bool IsMember(ActorId who) => who == Leader || who == Scout;

    internal static bool IsMemberOrigin(string originName) =>
        string.Equals(originName, LeaderOrigin.Name, StringComparison.Ordinal)
        || string.Equals(originName, ScoutOrigin.Name, StringComparison.Ordinal);

    internal bool HasActiveFighters =>
        world.Ledger.FateOf(Leader) == Fate.Alive || world.Ledger.FateOf(Scout) == Fate.Alive;

    internal bool HasActiveAmbushOnPlayer(double now)
    {
        if (!HasActiveFighters) return false;
        if (world.Sightings.SeesNow(ChaosMap.RoadBandId, "player")) return true;
        return spottedPlayerAt is double seenAt && now - seenAt <= AmbushMemorySeconds;
    }

    internal RoadBandSave Save() => new(encounterRun, spottedPlayerAt, returningOnGrainRoad);

    internal Container CreateBandPack(ActorId who, EntityId owner, ChaosGoods goods) =>
        goods.BandPack(owner, isLeader: who == Leader);

    /// <summary>Starts the Ridge Outriders on their independent high-ridge patrol (Painted Heights road).</summary>
    internal void Start()
    {
        if (Way is not null || !HasActiveFighters) return;
        List<ActorId> members = AliveMembers();
        if (members.Count == 0) return;

        Road startRoad = world.Layout.BandRidgeRoad ?? world.Layout.BandPorteRoad ?? world.Layout.BandGrainRoad;
        returningOnGrainRoad = false;
        world.Convoy.Journeys.SetOut(ChaosMap.RoadBandId, startRoad, Speed / pace, members);
        world.Ranges.Refresh(ChaosMap.RoadBandId);
    }

    /// <summary>Repositions the active band directly onto the Grain Road (for deterministic testing / developer inspection).</summary>
    internal void PlaceOnGrainRoad(double alongMetres, bool returning, double now)
    {
        List<ActorId> members = AliveMembers();
        if (members.Count == 0) return;

        Road targetRoad = returning ? world.Layout.BandGrainRoadReturn : world.Layout.BandGrainRoad;
        double clampedAlong = Math.Clamp(alongMetres, 0.0, Math.Max(0.0, targetRoad.Length - 20.0));
        int passed = 0;
        for (int i = 0; i < targetRoad.Gates.Count; i++)
            if (targetRoad.Gates[i].Metres <= clampedAlong) passed++;
        returningOnGrainRoad = returning;
        encounterRun++;
        spottedPlayerAt = null;

        JourneyState replacement = new(ChaosMap.RoadBandId, targetRoad.Name, clampedAlong, now, Speed / pace, passed, [.. members]);
        world.Convoy.ReplaceJourneyState(ChaosMap.RoadBandId, replacement, world.ResolveJourneyRoad);
        world.Ranges.Refresh(ChaosMap.RoadBandId);
        world.Ranges.SettleAt(now);
        world.Sightings.SettleAt(now);
    }

    internal void OnBandSpottedPlayer(double moment)
    {
        if (!HasActiveFighters) return;
        spottedPlayerAt = moment;
    }

    internal void OnBandLostSightOfPlayer()
    {
        // Keep brief AmbushMemorySeconds from spottedPlayerAt so a band that just saw you duck around a bend
        // stays alert on contact, then naturally expires without inventing a separate chase timer.
    }

    /// <summary>
    /// Marks all living awake band members hostile in <see cref="ChaosNoticing"/> when an ambush or hostile meeting
    /// lands on live cube ground, handing pursuit &amp; map-escape refusal cleanly to the shared #13145 path.
    /// </summary>
    internal void EngageAmbushInPlay(double now, bool announce = true)
    {
        bool anyEngaged = false;
        foreach (ActorId who in AliveMembers())
        {
            if (world.Roster.PresenceOf(who) != Presence.Awake) continue;
            string origin = world.Ledger.OriginOf(who).Name;
            world.NoticingRules.MarkHostile(origin);
            world.Notices.Touches(origin, ChaosNoticing.PlayerSubjectId, now);
            anyEngaged = true;
        }
        if (anyEngaged)
        {
            world.Notices.Step(now);
            if (announce)
                world.LastNotice = "Vane (Ridge outrider): \"Stand and pay the road toll, or draw steel!\"";
        }
    }

    internal void OnCrewLost(ActorId who, double now)
    {
        if (!IsMember(who)) return;
        world.NoticingRules.ClearHostile(world.Ledger.OriginOf(who).Name);
        if (Way is not { } one) return;
        int idx = -1;
        for (int i = 0; i < one.People.Count; i++)
            if (one.People[i] == who) { idx = i; break; }
        if (idx < 0) return;

        if (world.Ledger.FateOf(who) == Fate.Dead)
        {
            world.Convoy.Journeys.Look(one);
            return;
        }
        Spot fallen = world.Roster.Where(who) is Spot at ? at : one.SpotAt(one.At(now));
        if (idx == 0 && one.InPlay)
        {
            world.Roster.Send(who, Whereabouts.DirectedBy("down"));
            world.Convoy.Journeys.Look(one);
            world.Roster.Send(who, Whereabouts.At(fallen));
        }
        else
        {
            world.Roster.Send(who, Whereabouts.At(fallen));
            world.Convoy.Journeys.Look(one);
        }
    }

    // Delegated IJourneyRules callbacks for ChaosMap.RoadBandId

    internal bool MayPass(Journey journey, Gate roadGate, double moment)
    {
        bool may = !ChaosValleyLayout.TryParseBridgeGate(roadGate.Name, out int bridgeIndex)
            || !world.Layout.Land.IsBridgeDestroyed(bridgeIndex);
        if (may && ChaosValleyLayout.TryParseBridgeGate(roadGate.Name, out _))
        {
            // Stamp directional boot & hoof tracks at bridges on the shared RoadTraces store.
            Spot at = journey.Road.At(roadGate.Metres);
            string dir = journey.Road.Name == ChaosMap.BandGrainRoadReturnName ? "return" : "outbound";
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} ({dir}) at {roadGate.Name}", moment, at);
        }
        return may;
    }

    internal Rolled Roll(Journey journey, double from, double to)
    {
        if (journey.People.Count == 0) return Rolled.There;
        ActorId lead = journey.People[0];
        if (world.NoticingRules.PursuitGoalFor(lead) is not null)
            return Rolled.There;

        Spot at = journey.SpotAt(to);
        Vector3 sceneFeet = OnFloorScene(world.Roster.InScene(at.Place, at.Feet));
        world.Roster.Walk(lead, sceneFeet, at.Yaw);
        return Rolled.There;
    }

    internal Takeover? TakesOver(Journey journey, double moment) =>
        journey.People.Count > 0 ? new Takeover(journey.People[0], 2.0 * pace) : null;

    internal void Came(Journey journey)
    {
        // Position the trailing scout neatly behind the leader on the road when waking into live play.
        if (journey.People.Count > 1 && world.Roster.PresenceOf(journey.People[1]) == Presence.Awake)
        {
            double behind = Math.Max(0.0, journey.Body - ScoutSpacing);
            Spot spot = journey.SpotAt(behind);
            world.Roster.Walk(journey.People[1], OnFloorScene(world.Roster.InScene(spot.Place, spot.Feet)), spot.Yaw);
        }
        if (HasActiveAmbushOnPlayer(world.Clock.Now))
            EngageAmbushInPlay(world.Clock.Now, announce: true);
    }

    internal void Arrived(Journey journey, double moment)
    {
        List<ActorId> crew = AliveMembers();
        if (crew.Count == 0) return;

        Road nextRoad;
        if (journey.Road.Name == ChaosMap.BandRidgeRoadName && world.Layout.BandRidgeRoadReturn is { } ridgeBack)
        {
            nextRoad = ridgeBack;
            returningOnGrainRoad = true;
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (return) at ridge-foot", moment, nextRoad.At(0));
        }
        else if (journey.Road.Name == ChaosMap.BandRidgeRoadReturnName && world.Layout.BandRidgeRoad is { } ridgeOut)
        {
            nextRoad = ridgeOut;
            returningOnGrainRoad = false;
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (outbound) at ridge-head", moment, nextRoad.At(0));
        }
        else if (journey.Road.Name == ChaosMap.BandPorteRoadName)
        {
            nextRoad = world.Layout.BandGrainRoad;
            returningOnGrainRoad = false;
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (outbound) at northbank-depot", moment, nextRoad.At(0));
        }
        else if (journey.Road.Name == ChaosMap.BandGrainRoadName)
        {
            nextRoad = world.Layout.BandGrainRoadReturn;
            returningOnGrainRoad = true;
        }
        else
        {
            nextRoad = world.Layout.BandGrainRoad;
            returningOnGrainRoad = false;
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (outbound) at northbank-depot", moment, nextRoad.At(0));
        }

        encounterRun++;
        world.Convoy.Journeys.SetOut(ChaosMap.RoadBandId, nextRoad, Speed / pace, crew);
        world.Ranges.Refresh(ChaosMap.RoadBandId);
    }

    internal void Ended(Journey journey)
    {
        world.Ranges.Refresh(ChaosMap.RoadBandId);
    }

    /// <summary>
    /// Advances live Ridge Outriders on cube ground: marches trailing members behind the leader,
    /// drives hostile pursuit strictly from <see cref="ChaosNoticing.PursuitGoalFor"/>, and executes
    /// melee blows strictly through the shared <see cref="Strikes"/> / <see cref="Doing"/> ring rules.
    /// </summary>
    internal void StepInPlay(float seconds, ulong step)
    {
        if (seconds <= 0f) return;
        Journey? way = Way;

        foreach (ActorId who in (ReadOnlySpan<ActorId>)[Leader, Scout])
        {
            if (world.Ledger.FateOf(who) != Fate.Alive) continue;
            if (world.Roster.PresenceOf(who) != Presence.Awake) continue;

            if (swingCooldowns.TryGetValue(who, out float cd) && cd > 0f)
                swingCooldowns[who] = MathF.Max(0f, cd - seconds);

            if (world.NoticingRules.PursuitGoalFor(who) is Vector3 pursuitGoal)
            {
                StepHostileFighter(who, pursuitGoal, seconds, step);
                continue;
            }

            // If peaceful/unaware and travelling as a secondary member behind the leader, keep formation.
            if (way is { InPlay: true } && way.People.Count > 1 && who == way.People[1])
            {
                double behind = Math.Max(0.0, way.Body - ScoutSpacing);
                Spot target = way.SpotAt(behind);
                Vector3 goal = OnFloorScene(world.Roster.InScene(target.Place, target.Feet));
                MoveAlongWalkGrid(who, goal, target.Yaw, (float)Speed, seconds, step);
            }
        }
    }

    private void StepHostileFighter(ActorId who, Vector3 pursuitGoal, float seconds, ulong step)
    {
        if (!world.Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) return;
        Standing he = world.Roster.StandingOf(who);
        Standing playerStanding = world.Roster.StandingOf(world.Player);
        string origin = world.Ledger.OriginOf(who).Name;
        bool seesPlayerNow = world.Notices.Of(origin, ChaosNoticing.PlayerSubjectId) is { How: Awareness.Knows };

        Vector3 targetPoint = seesPlayerNow ? playerStanding.Feet : pursuitGoal;
        Vector3 toTarget = (targetPoint - he.Feet) with { Y = 0 };
        float dist = toTarget.Length();
        float desiredYaw = dist > 0.05f ? Facing.Yaw(toTarget) : he.Yaw;

        DoingIs state = doing.Of(Hands.Right).Is;
        if (state is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Recovery)
        {
            // Keep facing target during active ring blow; Strikes owns body lunge & hit resolution.
            world.Roster.Walk(who, he.Feet, desiredYaw);
            return;
        }

        const float strikeReach = 2.0f;
        if (dist > strikeReach - 0.25f)
        {
            MoveAlongWalkGrid(who, targetPoint, desiredYaw, PursuitSpeed, seconds, step);
            he = world.Roster.StandingOf(who);
            toTarget = (targetPoint - he.Feet) with { Y = 0 };
            dist = toTarget.Length();
        }
        else
        {
            world.Roster.Walk(who, he.Feet, desiredYaw);
        }

        // Fight strictly by the rules of the ring (Strikes.Begin + Doing + Guard + MeleeContacts).
        if (seesPlayerNow && world.Ledger.FateOf(world.Player) == Fate.Alive && dist <= strikeReach + 0.35f)
        {
            float cd = swingCooldowns.GetValueOrDefault(who);
            if (cd <= 0f && world.SoldierBlows.All.Count > 0)
            {
                SoldierBlowSpec blow = world.SoldierBlows.All[0];
                Vector3 aim = dist > 1e-4f ? Vector3.Normalize(toTarget) : Facing.Forward(he.Yaw);
                if (world.Strikes.Begin(who, blow.Id, aim, at: world.Player))
                    swingCooldowns[who] = 1.6f;
            }
        }
    }

    private void MoveAlongWalkGrid(ActorId who, Vector3 goalScene, float fallbackYaw, float moveSpeed, float seconds, ulong step)
    {
        Vector3 goal = OnFloorScene(goalScene);
        Walker walker = world.Roster.WalkerOf(who);
        Vector3 off = (goal - walker.Feet) with { Y = 0 };
        float dist = off.Length();
        float stride = moveSpeed * seconds;
        if (dist < 0.05f) return;
        float yaw = Facing.Yaw(off);
        if (dist < 0.5f)
        {
            world.Roster.Walk(who, OnFloorScene(walker.Feet + off * MathF.Min(1f, stride / dist)), fallbackYaw);
            return;
        }
        if (world.Roster.Where(who) is Spot cur && world.LoadedGround.GetWalkFor(cur) is (Wayfinder ways, ulong[] grids))
        {
            WalkStep next = ways.Step(walker, new WalkRequest(goal, stride, seconds, grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay))
            {
                world.Roster.Walk(who, next.Feet, next.Yaw);
                return;
            }
        }
        Vector3 stepVec = off * MathF.Min(1f, stride / dist);
        Vector3 moved = world.MoveActorStoppingAtWalls(who, walker.Feet, stepVec);
        world.Roster.Walk(who, moved, yaw);
    }

    internal void Draw(BoxWorld boxes, ref ulong id)
    {
        ulong next = id;
        DrawMember(Leader, LeaderCoat);
        DrawMember(Scout, ScoutCoat);
        id = next;

        void DrawMember(ActorId who, Color coat)
        {
            if (world.Roster.PresenceOf(who) == Presence.Away) return;
            Standing s = world.Roster.StandingOf(who);
            if (s.Fate != Fate.Alive)
            {
                boxes.Draw(next++, new Box(s.Feet + Vector3.UnitY * .15f, new(.50f, .30f, 1.6f), HatDark), s.Yaw);
                return;
            }
            Vector3 forward = Facing.Forward(s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, .72f, 0), new(.50f, 1.44f, .34f), coat), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.58f, 0), new(.28f, .30f, .28f), Skin), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.75f, 0), new(.36f, .10f, .36f), HatDark), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.58f, 0) + forward * .15f, new(.16f, .08f, .04f), HatDark), s.Yaw);
        }
    }

    internal string DescribeMovement(double now)
    {
        if (Way is not { } way) return "Ridge outriders off the road";
        if (way.Road.Name == ChaosMap.BandRidgeRoadName)
            return $"Ridge outriders riding down {world.Layout.BandRidgeRoadLabel}";
        if (way.Road.Name == ChaosMap.BandRidgeRoadReturnName)
            return $"Ridge outriders riding up {world.Layout.BandRidgeRoadLabel}";
        if (way.Road.Name == ChaosMap.BandPorteRoadName)
            return "Ridge outriders riding down from Winter Porte toward Northbank";
        if (way.Road.Name == ChaosMap.BandGrainRoadReturnName)
            return "Ridge outriders riding north along Grain road toward Northbank";
        return "Ridge outriders riding south along Grain road toward Redgate";
    }

    private List<ActorId> AliveMembers()
    {
        List<ActorId> list = [];
        if (world.Ledger.FateOf(Leader) == Fate.Alive) list.Add(Leader);
        if (world.Ledger.FateOf(Scout) == Fate.Alive) list.Add(Scout);
        return list;
    }

    internal Spot? RoomForMember(ActorId who, in Spot near, BodySize body, Func<ActorId, Spot, BodySize, Spot?> fallback)
    {
        Spot baseSpot = near;
        if (Way is { } one && one.People.Count > 1 && who == one.People[1])
        {
            double behind = Math.Max(0.0, one.At(world.Roster.Now) - ScoutSpacing);
            baseSpot = one.SpotAt(behind);
        }
        return fallback(who, OnFloorSpot(baseSpot), body);
    }

    private Spot OnFloorSpot(in Spot spot)
    {
        Vector3 scene = world.Roster.InScene(spot.Place, spot.Feet);
        if (world.Walk.FloorUnder(scene, 2.5f, 3.0f) is float floor)
            return spot with { Feet = spot.Feet with { Y = MathF.Round(spot.Feet.Y + (floor - scene.Y), 3) } };
        if (world.Atlas.Together(spot.Place, ChaosMap.Valley))
        {
            Vector3 inValley = world.Atlas.In(ChaosMap.Valley, spot).Feet;
            float standY = (float)world.Layout.Land.StandHeightAt(inValley.X, inValley.Z);
            return spot with { Feet = spot.Feet with { Y = MathF.Round(spot.Feet.Y + (standY - inValley.Y), 3) } };
        }
        return spot;
    }

    private Vector3 OnFloorScene(Vector3 sceneFeet) =>
        world.Walk.FloorUnder(sceneFeet, 2.5f, 3.0f) is float floor ? sceneFeet with { Y = MathF.Round(floor, 3) } : sceneFeet;
}
