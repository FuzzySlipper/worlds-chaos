using System.Numerics;
using Chaos.Range;
using Chaos.Residents;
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
/// <see cref="Journeys"/> clock, keeping its encounter run counter and encounter-warning state.
/// </summary>
internal sealed record RoadBandSave(
    int EncounterRun = 1,
    bool ReturningOnGrainRoad = false,
    bool EncounterWarned = false);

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

    /// <summary>Maximum horizontal distance from the road body before the leader must walk back and reconcile before resuming road travel.</summary>
    private const double RejoinThresholdMetres = 2.5;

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
    private bool returningOnGrainRoad;
    private bool encounterWarned;
    private bool wasLiveDisplacedOrFighting;
    private Vector3 lastRefreshedLivePos;
    private double? pendingReconcileAlong;
    private string? pendingReconcileRoadName;

    internal ChaosRoadBand(ChaosWorld world, double pace, RoadBandSave? saved = null)
    {
        this.world = world;
        this.pace = pace;
        Leader = world.Ledger.Know(LeaderOrigin);
        Scout = world.Ledger.Know(ScoutOrigin);
        if (saved is not null)
        {
            encounterRun = Math.Max(1, saved.EncounterRun);
            returningOnGrainRoad = saved.ReturningOnGrainRoad;
            encounterWarned = saved.EncounterWarned;
        }
    }

    internal ActorId Leader { get; }
    internal ActorId Scout { get; }
    internal int EncounterRun => encounterRun;
    internal bool ReturningOnGrainRoad => returningOnGrainRoad;

    internal Journey? Way =>
        world.Convoy.Journeys.TryGet(ChaosMap.RoadBandId, out Journey? one) ? one : null;

    internal bool IsMember(ActorId who) => who == Leader || who == Scout;

    internal static bool IsMemberOrigin(string originName) =>
        string.Equals(originName, LeaderOrigin.Name, StringComparison.Ordinal)
        || string.Equals(originName, ScoutOrigin.Name, StringComparison.Ordinal);

    internal bool HasActiveFighters =>
        world.Ledger.FateOf(Leader) == Fate.Alive || world.Ledger.FateOf(Scout) == Fate.Alive;

    /// <summary>
    /// Whether the Ridge Outriders currently have active awareness of the player via shared
    /// <see cref="RoadSightings"/> or shared <see cref="ChaosNoticing"/> (zero separate timers).
    /// </summary>
    internal bool HasActiveAmbushOnPlayer()
    {
        if (!HasActiveFighters) return false;
        if (world.Sightings.SeesNow(ChaosMap.RoadBandId, "player")) return true;
        foreach (ActorId who in (ReadOnlySpan<ActorId>)[Leader, Scout])
        {
            if (world.Ledger.FateOf(who) != Fate.Alive) continue;
            string origin = world.Ledger.OriginOf(who).Name;
            if (world.NoticingRules.IsHostile(origin)
                && world.Notices.Of(origin, ChaosNoticing.PlayerSubjectId) is { How: Awareness.Knows or Awareness.Uneasy })
            {
                return true;
            }
        }
        return false;
    }

    internal bool TryConsumeEncounterWarning()
    {
        if (encounterWarned) return false;
        encounterWarned = true;
        return true;
    }

    internal void ResetEncounterWarning() => encounterWarned = false;

    internal RoadBandSave Save() => new(encounterRun, returningOnGrainRoad, encounterWarned);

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
        encounterWarned = false;
        pendingReconcileAlong = null;
        pendingReconcileRoadName = null;

        JourneyState replacement = new(ChaosMap.RoadBandId, targetRoad.Name, clampedAlong, now, Speed / pace, passed, [.. members]);
        world.Convoy.ReplaceJourneyState(ChaosMap.RoadBandId, replacement, world.ResolveJourneyRoad);
        world.Ranges.Refresh(ChaosMap.RoadBandId);
        world.Ranges.SettleAt(now);
        world.Sightings.SettleAt(now);
    }

    /// <summary>
    /// Supplies the patrol's motion to shared <see cref="RoadRanges"/> and <see cref="RoadSightings"/>:
    /// while live in play and fighting or walking back to the road, reports the leader's actual live spot
    /// instead of a phantom moving journey.
    /// </summary>
    internal RoadMotion MotionAt(double moment)
    {
        if (!HasActiveFighters || Way is not { } one) return RoadMotion.Absent;
        if (TryGetLiveDisplacedOrFightingSpot(one, out Spot liveSpot))
            return RoadMotion.Standing(liveSpot);
        if (one.Held is not null || !(one.Speed > 0))
            return RoadMotion.Standing(one.SpotAt(one.At(moment)));
        return RoadMotion.Moving(new RoadCourse(one.Road, one.At(moment), moment, one.Speed, one.Passed, RoadDirection.Forward), until: one.Next);
    }

    /// <summary>Current authoritative spot of the band (actual live actor spot while fighting/rejoining, otherwise journey spot).</summary>
    internal Spot? CurrentSpot(double moment)
    {
        if (!HasActiveFighters || Way is not { } one) return null;
        if (TryGetLiveDisplacedOrFightingSpot(one, out Spot liveSpot))
            return liveSpot;
        return one.SpotAt(one.At(moment));
    }

    /// <summary>True whenever any living awake outrider has an active <see cref="ChaosNoticing"/> pursuit goal or active melee blow.</summary>
    internal bool IsInCombatOrPursuit()
    {
        foreach (ActorId who in (ReadOnlySpan<ActorId>)[Leader, Scout])
        {
            if (world.Ledger.FateOf(who) != Fate.Alive) continue;
            if (world.Roster.PresenceOf(who) != Presence.Awake) continue;
            if (world.NoticingRules.PursuitGoalFor(who) is not null) return true;
            if (world.TryDoingOf(who) is { } doing
                && doing.Of(Hands.Right).Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Recovery)
            {
                return true;
            }
        }
        return false;
    }

    internal void FlushPendingReconcile(double now)
    {
        if (pendingReconcileAlong is not double along || pendingReconcileRoadName is null) return;
        string roadName = pendingReconcileRoadName;
        pendingReconcileAlong = null;
        pendingReconcileRoadName = null;
        if (Way is { } one && string.Equals(one.Road.Name, roadName, StringComparison.Ordinal))
            ReconcileJourneyToAlong(one, along, now, keepInPlay: false);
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
                world.LastNotice = $"{world.DisplayName(LeaderOrigin.Name)}: \"Stand and pay the road toll, or draw steel!\"";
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

    internal static string TrackDirectionTag(string roadName) => roadName switch
    {
        ChaosMap.BandRidgeRoadName => "ridge-down",
        ChaosMap.BandRidgeRoadReturnName => "ridge-up",
        ChaosMap.BandPorteRoadName => "porte-south",
        ChaosMap.BandGrainRoadReturnName => "return",
        _ => "outbound",
    };

    internal bool MayPass(Journey journey, Gate roadGate, double moment)
    {
        bool may = !ChaosValleyLayout.TryParseBridgeGate(roadGate.Name, out int bridgeIndex)
            || !world.Layout.Land.IsBridgeDestroyed(bridgeIndex);
        if (may && ChaosValleyLayout.TryParseBridgeGate(roadGate.Name, out _))
        {
            // Stamp directional boot & hoof tracks at bridges on the shared RoadTraces store.
            Spot at = journey.Road.At(roadGate.Metres);
            string dir = TrackDirectionTag(journey.Road.Name);
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} ({dir}) at {roadGate.Name}", moment, at);
        }
        return may;
    }

    internal Rolled Roll(Journey journey, double from, double to)
    {
        if (journey.People.Count == 0) return Rolled.There;
        // Suspend road progress completely while any fighter is pursuing or swinging.
        if (IsInCombatOrPursuit())
            return Rolled.StoppedBy("combat", from);

        ActorId lead = journey.People[0];
        // If the leader fought off-road and hasn't walked back to the road body yet, hold road progress until reconciled.
        if (world.Roster.Where(lead) is Spot liveSpot && IsDisplacedFromSpot(liveSpot, journey.SpotAt(from)))
            return Rolled.StoppedBy("rejoining-road", from);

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
        // Only engage ambush from Came when shared RoadSightings sees the player right now (never reviving lost pursuit).
        if (world.Sightings.SeesNow(ChaosMap.RoadBandId, "player"))
            EngageAmbushInPlay(world.Clock.Now, announce: true);
    }

    internal void Went(Journey journey)
    {
        if (journey.People.Count > 0 && world.Roster.Where(journey.People[0]) is Spot liveSpot
            && IsDisplacedFromSpot(liveSpot, journey.SpotAt(journey.Body)))
        {
            Vector3 valleyFeet = world.Atlas.In(ChaosMap.Valley, liveSpot).Feet;
            pendingReconcileAlong = ProjectAlongRoad(journey.Road, valleyFeet);
            pendingReconcileRoadName = journey.Road.Name;
        }
        wasLiveDisplacedOrFighting = false;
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
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (ridge-up) at ridge-foot", moment, nextRoad.At(0));
        }
        else if (journey.Road.Name == ChaosMap.BandRidgeRoadReturnName && world.Layout.BandRidgeRoad is { } ridgeOut)
        {
            nextRoad = ridgeOut;
            returningOnGrainRoad = false;
            world.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (ridge-down) at ridge-head", moment, nextRoad.At(0));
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
        encounterWarned = false;
        world.Convoy.Journeys.SetOut(ChaosMap.RoadBandId, nextRoad, Speed / pace, crew);
        world.Ranges.Refresh(ChaosMap.RoadBandId);
    }

    internal void Ended(Journey journey)
    {
        wasLiveDisplacedOrFighting = false;
        world.Ranges.Refresh(ChaosMap.RoadBandId);
    }

    /// <summary>
    /// Advances live Ridge Outriders on cube ground: marches trailing members behind the leader,
    /// drives hostile pursuit strictly from <see cref="ChaosNoticing.PursuitGoalFor"/>, executes
    /// melee blows strictly through the shared <see cref="Strikes"/> / <see cref="Doing"/> ring rules,
    /// and walks displaced leaders smoothly back onto the road before reconciling road travel.
    /// </summary>
    internal void StepInPlay(float seconds, ulong step)
    {
        if (seconds <= 0f) return;
        FlushPendingReconcile(world.Clock.Now);
        Journey? way = Way;
        bool fighting = IsInCombatOrPursuit();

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

            if (way is { InPlay: true } && way.People.Count > 0)
            {
                if (who == way.People[0] && !fighting
                    && world.Roster.Where(who) is Spot leadSpot
                    && IsDisplacedFromSpot(leadSpot, way.SpotAt(way.Body)))
                {
                    StepRejoinRoad(way, who, leadSpot, seconds, step);
                    continue;
                }

                // Trailing member keeps formation behind the leader (either behind their live spot while rejoining, or road body).
                if (way.People.Count > 1 && who == way.People[1])
                {
                    if (fighting || (world.Roster.Where(way.People[0]) is Spot lSpot && IsDisplacedFromSpot(lSpot, way.SpotAt(way.Body))))
                    {
                        Standing leadSt = world.Roster.StandingOf(way.People[0]);
                        Vector3 behindLead = leadSt.Feet - Facing.Forward(leadSt.Yaw) * ScoutSpacing;
                        MoveAlongWalkGrid(who, behindLead, leadSt.Yaw, (float)Speed, seconds, step);
                    }
                    else
                    {
                        double behind = Math.Max(0.0, way.Body - ScoutSpacing);
                        Spot target = way.SpotAt(behind);
                        Vector3 goal = OnFloorScene(world.Roster.InScene(target.Place, target.Feet));
                        MoveAlongWalkGrid(who, goal, target.Yaw, (float)Speed, seconds, step);
                    }
                }
            }
        }

        // Keep RoadRanges & RoadSightings synced to the leader's real live position while fighting or rejoining.
        if (way is not null)
        {
            bool liveOverride = TryGetLiveDisplacedOrFightingSpot(way, out Spot liveSpot);
            if (liveOverride)
            {
                Vector3 vPos = world.Atlas.In(ChaosMap.Valley, liveSpot).Feet;
                if (!wasLiveDisplacedOrFighting || Vector3.DistanceSquared(vPos, lastRefreshedLivePos) >= 1.5f * 1.5f)
                {
                    wasLiveDisplacedOrFighting = true;
                    lastRefreshedLivePos = vPos;
                    world.Ranges.Refresh(ChaosMap.RoadBandId);
                }
            }
            else if (wasLiveDisplacedOrFighting)
            {
                wasLiveDisplacedOrFighting = false;
                world.Ranges.Refresh(ChaosMap.RoadBandId);
            }
        }
    }

    private void StepRejoinRoad(Journey way, ActorId lead, in Spot leadSpot, float seconds, ulong step)
    {
        Vector3 valleyFeet = world.Atlas.In(ChaosMap.Valley, leadSpot).Feet;
        double nearestAlong = ProjectAlongRoad(way.Road, valleyFeet);
        Spot rejoinSpot = way.SpotAt(nearestAlong);
        Vector3 rejoinScene = OnFloorScene(world.Roster.InScene(rejoinSpot.Place, rejoinSpot.Feet));
        Vector3 leadScene = world.Roster.StandingOf(lead).Feet;
        float distToRoad = ((rejoinScene - leadScene) with { Y = 0 }).Length();
        if (distToRoad > 1.8f)
        {
            MoveAlongWalkGrid(lead, rejoinScene, rejoinSpot.Yaw, (float)Speed, seconds, step);
            return;
        }
        if (Math.Abs(nearestAlong - way.Body) > RejoinThresholdMetres)
        {
            ReconcileJourneyToAlong(way, nearestAlong, world.Clock.Now, keepInPlay: true);
        }
        else
        {
            world.Roster.Walk(lead, OnFloorScene(world.Roster.InScene(way.SpotAt(way.Body).Place, way.SpotAt(way.Body).Feet)), rejoinSpot.Yaw);
        }
    }

    private void ReconcileJourneyToAlong(Journey way, double alongMetres, double now, bool keepInPlay)
    {
        List<ActorId> members = AliveMembers();
        if (members.Count == 0) return;
        double clampedAlong = Math.Clamp(alongMetres, 0.0, Math.Max(0.0, way.Road.Length - 2.0));
        int passed = 0;
        for (int i = 0; i < way.Road.Gates.Count; i++)
            if (way.Road.Gates[i].Metres <= clampedAlong) passed++;

        JourneyState replacement = new(ChaosMap.RoadBandId, way.Road.Name, clampedAlong, now, Speed / pace, passed, [.. members]);
        world.Convoy.ReplaceJourneyState(ChaosMap.RoadBandId, replacement, world.ResolveJourneyRoad);
        if (keepInPlay && !world.Travel.IsActive)
            world.Convoy.Journeys.Step(0, pace);
        world.Ranges.Refresh(ChaosMap.RoadBandId);
    }

    private bool TryGetLiveDisplacedOrFightingSpot(Journey one, out Spot liveSpot)
    {
        if (one.InPlay && one.People.Count > 0
            && world.Roster.PresenceOf(one.People[0]) == Presence.Awake
            && world.Roster.Where(one.People[0]) is Spot spot
            && (IsInCombatOrPursuit() || IsDisplacedFromSpot(spot, one.SpotAt(one.Body))))
        {
            liveSpot = spot;
            return true;
        }
        liveSpot = default;
        return false;
    }

    private bool IsDisplacedFromSpot(in Spot actorSpot, in Spot roadSpot)
    {
        if (!world.Atlas.Together(actorSpot.Place, roadSpot.Place)) return true;
        Vector3 a = world.Atlas.In(ChaosMap.Valley, actorSpot).Feet;
        Vector3 b = world.Atlas.In(ChaosMap.Valley, roadSpot).Feet;
        return double.Hypot(a.X - b.X, a.Z - b.Z) > RejoinThresholdMetres;
    }

    private static double ProjectAlongRoad(Road road, in Vector3 valleyFeet)
    {
        IReadOnlyList<Vector3> pts = road.Points;
        if (pts.Count == 0) return 0.0;
        double bestDistSq = double.PositiveInfinity;
        double bestAlong = 0.0;
        double accum = 0.0;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector3 p0 = pts[i];
            Vector3 p1 = pts[i + 1];
            double dx = p1.X - p0.X;
            double dz = p1.Z - p0.Z;
            double segLenSq = dx * dx + dz * dz;
            double segLen = Math.Sqrt(segLenSq);
            double t = segLenSq > 1e-8
                ? Math.Clamp(((valleyFeet.X - p0.X) * dx + (valleyFeet.Z - p0.Z) * dz) / segLenSq, 0.0, 1.0)
                : 0.0;
            double px = p0.X + dx * t;
            double pz = p0.Z + dz * t;
            double dSq = (valleyFeet.X - px) * (valleyFeet.X - px) + (valleyFeet.Z - pz) * (valleyFeet.Z - pz);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestAlong = accum + segLen * t;
            }
            accum += segLen;
        }
        return Math.Clamp(bestAlong, 0.0, road.Length);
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

    internal void Draw(BoxWorld boxes, ref ulong id, ChaosPersonRenderer? renderer = null, ChaosValleyCast? cast = null, double played = 0)
    {
        ulong next = id;
        bool riding = Way is { InPlay: true, Held: null, Speed: > 0 } && !IsInCombatOrPursuit();
        DrawMember(Leader, LeaderOrigin.Name, LeaderCoat);
        DrawMember(Scout, ScoutOrigin.Name, ScoutCoat);
        id = next;

        void DrawMember(ActorId who, string originName, Color coat)
        {
            if (world.Roster.PresenceOf(who) == Presence.Away) return;
            Standing s = world.Roster.StandingOf(who);
            bool down = s.Fate != Fate.Alive;
            if (renderer is not null && cast is not null)
            {
                PersonMove move = down ? PersonMove.Lie : riding ? PersonMove.Walk : PersonMove.Stand;
                if (cast.Show(renderer, originName, move, s.Feet, down ? s.Yaw + MathF.PI : s.Yaw, played))
                    return;
            }
            if (down)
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
