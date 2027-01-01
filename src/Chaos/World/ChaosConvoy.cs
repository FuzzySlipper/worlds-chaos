using System.Numerics;
using Chaos.Residents;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>Gate state and optional scheduled open/shut times on the world clock.</summary>
internal readonly record struct GateTimes(bool Shut = false, double? Shuts = null, double? Opens = null);

/// <summary>
/// Manages the Northbank-to-Redgate grain convoy on <see cref="ChaosMap.GrainRoad"/>:
/// its driver and escort, cargo container, physical wagon obstacle and rendering, and Redgate's West Gate.
/// </summary>
internal sealed class ChaosConvoy : IJourneyRules
{
    /// <summary>Convoy travel speed in metres per second of play (scaled by clock pace so world arrival is invariant).</summary>
    internal const double Speed = 1.4;

    /// <summary>Offsets behind the driver for the wagon and its escort, in metres.</summary>
    internal const float Trace = 1.9f, FirstGuard = 3.6f;

    /// <summary>Seconds of play for an escort to take the reins if the driver is lost.</summary>
    internal const double HandsOver = 10;

    internal static readonly ActorOrigin CarterOrigin = ActorOrigin.Named("carter"), EscortOrigin = ActorOrigin.Named("escort-1");

    internal static readonly Vector3 WagonSize = new(1.2f, 1.4f, 1.8f);
    internal static readonly Shape WagonShape = new(new Extent(new(-WagonSize.X / 2, 0, -WagonSize.Z / 2), new(WagonSize.X / 2, WagonSize.Y, WagonSize.Z / 2)));

    private const float Ahead = .7f, Heels = .3f, Brushes = .02f, EscortRun = 3.0f;
    private const double Hair = .001;

    // Shares the standard "take" verb name (with Portions = false) so Ownership.StealWords names it as stealing
    // and TakingWitnesses records completed takings uniformly alongside Search/HoldsThings takes.
    private static readonly Verb TakeVerb = new("take", "Takes one sack of grain from the wagon.");
    private static readonly Verb OpenGateVerb = new("open-gate", "Opens Redgate's West Gate.");
    private static readonly Verb ShutGateVerb = new("shut-gate", "Shuts Redgate's West Gate.");
    private static readonly Verb CheckBinVerb = new("check-granary", "Checks how much grain is in the bin.");

    private static readonly Color
        CarterCoat = new(.58f, .42f, .20f, 1),
        EscortCoat = new(.24f, .38f, .30f, 1),
        Skin = new(.82f, .65f, .50f, 1),
        HatDark = new(.24f, .22f, .20f, 1);

    private readonly ChaosValleyLayout layout;
    private readonly Ledger<ActorKept, string> ledger;
    private readonly Roster roster;
    private readonly Atlas atlas;
    private readonly ChaosGround ground;
    private readonly WalkGround walk;
    private readonly Things things;
    private readonly Contents contents;
    private readonly Uses uses;
    private readonly Ownership ownership;
    private readonly ChaosGoods goods;
    private readonly Doorways doorways;
    private readonly Nearby nearby = new();
    private readonly double pace;
    private readonly Action<string> notify;
    private readonly Func<ActorId> playerId;
    private readonly Func<Spot, bool> isGroundReady;
    private readonly Func<IReadOnlyList<ActorId>>? getDispatchCrew;
    private readonly Action<ulong, double, string?>? onUnloaded;
    private readonly Action<double, IReadOnlyList<ActorId>>? onReturnedHome;
    private readonly Action<ulong, double>? onPlayerObservedWagon;
    private readonly Func<ActorId, Vector3?>? getPursuitGoal;
    private readonly Func<bool> isPlayerTravelling;
    private readonly Action? onGateOpened;
    private readonly Action? onGateChanged;
    private readonly Action? onConvoyEnded;
    private readonly Func<Spot?>? getLandingPlayerSpot;
    private readonly Func<string, string> resolveName;
    private GateTimes gate;
    private ulong carried;
    private ulong inGranary;
    private bool delivered;
    private bool returning;
    private bool wagonAtNorthbank;
    private bool bringReturnInPlay;
    private bool endingForBridgeCollapse;
    private bool suppressEndedCallbacks;
    private Action<string, Spot, double>? onLandmarkPassed;
    private double? arrivedAt;
    private string? lastHeldBy;
    private long craterCacheVersion = -1;
    private readonly List<double> outboundCraterStops = [];
    private readonly List<double> returnCraterStops = [];

    internal ChaosConvoy(
        ChaosValleyLayout layout,
        Ledger<ActorKept, string> ledger,
        Roster roster,
        Atlas atlas,
        ChaosGround ground,
        WalkGround walk,
        Things things,
        Contents contents,
        Uses uses,
        Ownership ownership,
        ChaosGoods goods,
        Doorways doorways,
        double pace,
        GateTimes gate,
        Action<string> notify,
        Func<ActorId> playerId,
        Func<Spot, bool> isGroundReady,
        Func<IReadOnlyList<ActorId>>? getDispatchCrew = null,
        Action<ulong, double, string?>? onUnloaded = null,
        Action<double, IReadOnlyList<ActorId>>? onReturnedHome = null,
        Action<ulong, double>? onPlayerObservedWagon = null,
        Func<ActorId, Vector3?>? getPursuitGoal = null,
        Func<bool>? isPlayerTravelling = null,
        Action? onGateOpened = null,
        Action? onGateChanged = null,
        Action? onConvoyEnded = null,
        Func<Spot?>? getLandingPlayerSpot = null,
        Func<string, string>? resolveName = null)
    {
        (this.layout, this.ledger, this.roster, this.atlas, this.ground, this.walk, this.things, this.contents, this.uses, this.ownership, this.goods, this.doorways, this.pace, this.gate, this.notify, this.playerId, this.isGroundReady, this.getDispatchCrew, this.onUnloaded, this.onReturnedHome, this.onPlayerObservedWagon) =
            (layout, ledger, roster, atlas, ground, walk, things, contents, uses, ownership, goods, doorways, pace, gate, notify, playerId, isGroundReady, getDispatchCrew, onUnloaded, onReturnedHome, onPlayerObservedWagon);
        this.getPursuitGoal = getPursuitGoal;
        this.isPlayerTravelling = isPlayerTravelling ?? (() => false);
        this.onGateOpened = onGateOpened;
        this.onGateChanged = onGateChanged;
        this.onConvoyEnded = onConvoyEnded;
        this.getLandingPlayerSpot = getLandingPlayerSpot;
        this.resolveName = resolveName ?? ChaosPeople.DisplayName;
        Carter = ledger.Know(CarterOrigin);
        Escort = ledger.Know(EscortOrigin);
        Journeys = new Journeys(ledger, roster, this);
    }

    internal Journeys Journeys { get; }
    internal ChaosRoadBand? BandDelegate { get; set; }
    internal Road OutboundRoad => layout.GrainRoad;
    internal Road ReturnRoad => layout.GrainRoadReturn;
    internal double OutboundTravelSeconds => layout.GrainRoad.Length / (Speed / pace);
    internal ActorId Carter { get; }
    internal ActorId Escort { get; }
    internal Journey? Way => Journeys.TryGet(ChaosMap.GrainWagonId, out Journey? one) ? one : null;
    internal bool IsOnConvoy(ActorId who) => Way is Journey one && IndexOf(one, who) >= 0;

    /// <summary>Releases a dead or downed driver or escort from the active wagon journey so an escort takes over or the wagon strands.</summary>
    internal void OnCrewLost(ActorId who, double now)
    {
        if (Way is not Journey one || IndexOf(one, who) < 0) return;
        // Journeys already knows how to place a dead traveller at the time of death.
        // A downed traveller still needs explicitly releasing from the journey.
        if (ledger.FateOf(who) == Fate.Dead)
        {
            Journeys.Look(one);
            return;
        }
        Spot fallen = roster.Where(who) is Spot at ? at : one.SpotAt(one.At(now));
        bool drove = one.People.Count > 0 && one.People[0] == who;
        if (drove && one.InPlay)
        {
            roster.Send(who, Whereabouts.DirectedBy("down"));
            Journeys.Look(one);
            roster.Send(who, Whereabouts.At(fallen));
        }
        else
        {
            roster.Send(who, Whereabouts.At(fallen));
            Journeys.Look(one);
        }
    }
    internal string? ActiveDriverOrigin => Way is { People.Count: > 0 } one ? ledger.OriginOf(one.People[0]).Name : null;
    internal GateTimes Gate => gate;
    internal bool GateShut => gate.Shut;
    internal bool Delivered => delivered;
    internal bool Returning => returning;
    internal bool WagonAtNorthbank => wagonAtNorthbank;
    internal bool IsWagonHome => Way is null && !returning && wagonAtNorthbank;
    internal double? ArrivedAt => arrivedAt;
    internal ulong OnWagon => contents.TryGet(ChaosMap.GrainWagonId, out HoldsThings? its) ? CountGrain(its) : carried;
    internal ulong InGranary => contents.TryGet(ChaosMap.GranaryBinId, out HoldsThings? its) ? CountGrain(its) : inGranary;

    /// <summary>Current Valley world feet of the active wagon along its road (or its parked spot when stopped).</summary>
    internal Vector3? WagonWorldFeet(double moment)
    {
        if (Way is Journey one)
        {
            double along = one.InPlay ? one.Body : one.At(moment);
            Spot spot = Behind(one, along, Trace);
            return atlas.In(ChaosMap.Valley, spot).Feet;
        }
        return things.WhereIs(ChaosMap.GrainWagonId) is Spot parked && atlas.Together(parked.Place, ChaosMap.Valley)
            ? atlas.In(ChaosMap.Valley, parked).Feet
            : null;
    }

    internal float GateOpenFraction =>
        things.TryGet(ChaosMap.WestGateId, out Actor? leaf) ? leaf.Get<Openable>().Far : gate.Shut ? 0f : 1f;

    internal string? EffectiveHeldBy =>
        Way is not Journey way ? null
        : way.Held is { } held ? held.By
        : way.Speed <= 0 && IsCraterNear(way, way.At(roster.Now)) ? "crater"
        : null;

    internal string StatusSummary
    {
        get
        {
            if (Way is Journey way)
            {
                double left = Math.Max(0, way.Road.Length - way.At(roster.Now));
                string? heldBy = EffectiveHeldBy;
                string state = heldBy is not null ? $"halted ({heldBy})" : way.InPlay ? "in sight" : "on the valley road";
                return returning
                    ? $"Convoy: empty wagon returning · {state} ({left:0} m to Northbank)"
                    : $"Convoy: {OnWagon} grain · {state} ({left:0} m to Redgate)";
            }
            if (delivered && wagonAtNorthbank) return $"Convoy: at Northbank depot · {InGranary} grain in Redgate Granary";
            if (delivered) return $"Convoy: delivered (wagon away) · {InGranary} grain in Redgate Granary";
            return $"Convoy: stranded with {OnWagon} grain";
        }
    }

    /// <summary>Next world moment at which an unseen rolling convoy will reach a blasted road crater, or null if clear.</summary>
    internal double? NextCraterHitAt
    {
        get
        {
            if (!layout.Land.HasVoxelEdits) return null;
            if (Way is not { InPlay: false, Held: null, Speed: > 0 } one) return null;
            double now = roster.Now;
            double cur = one.At(now);
            if (FindNextCraterStop(one.Road, cur) is not double stopAt) return null;
            if (stopAt <= cur) return now;
            return Math.Round(now + (stopAt - cur) / one.Speed, 3);
        }
    }

    /// <summary>Halts an unseen convoy at the exact crater edge (same rule as watched <see cref="InTheWay"/>).</summary>
    internal void ApplyCraterHalt(double moment)
    {
        if (!layout.Land.HasVoxelEdits) return;
        if (Way is not { InPlay: false, Held: null, Speed: > 0 } one) return;
        double cur = one.At(moment);
        if (FindNextCraterStop(one.Road, Math.Max(0, cur - 0.1)) is not double stopAt || stopAt > cur + 0.05) return;
        Journeys.SetSpeed(one, 0);
    }

    /// <summary>Resumes an unseen crater-halted convoy if its road crater has since been cleared/restored.</summary>
    internal void RefreshRoadCraters(double now)
    {
        if (Way is { InPlay: false, Held: null, Speed: <= 0 } one && !IsCraterNear(one, one.At(now)))
            Journeys.SetSpeed(one, Speed / pace);
    }

    /// <summary>Starts a fresh grain convoy leaving Northbank for Redgate.</summary>
    internal void StartFresh(ulong load = ChaosGoods.WagonLoad, double departedAt = 12 * 3600)
    {
        delivered = false;
        returning = false;
        wagonAtNorthbank = false;
        arrivedAt = null;
        Spot startSpot = layout.GrainRoad.At(0);
        AddWagon(Behind(startSpot, startSpot, Trace));
        contents.Change(ChaosMap.GrainWagonId, (edit, its) => carried = edit.Add(its, ChaosGoods.Grain.Id, load, WhenFull.RefuseAll).Added);
        Journeys.SetOut(ChaosMap.GrainWagonId, layout.GrainRoad, Speed / pace, [Carter, Escort]);
        onLandmarkPassed?.Invoke($"{ChaosMap.GrainWagonId} (outbound) at northbank-depot", startSpot, departedAt);
        onConvoyEnded?.Invoke();
        if (!isPlayerTravelling())
        {
            Journeys.Step(0, pace);
            SeeToTheWagon(Way?.InPlay != false);
        }
        else
        {
            SeeToTheWagon(stands: false);
        }
    }

    /// <summary>
    /// Dispatches a new convoy (daily scheduled load or replacement wagon) from Northbank only when the
    /// wagon has actually returned home to Northbank depot and a post holder can drive it.
    /// </summary>
    internal bool DispatchNext(ulong load, double departedAt = 0)
    {
        if (load == 0 || !IsWagonHome) return false;

        IReadOnlyList<ActorId> crew = ResolveDispatchCrew();
        if (crew.Count == 0) return false;

        delivered = false;
        returning = false;
        wagonAtNorthbank = false;
        lastHeldBy = null;

        Spot startSpot = layout.GrainRoad.At(0);
        Spot depotSpot = Behind(startSpot, startSpot, Trace);
        things.Move(ChaosMap.GrainWagonId, OnFloorSpot(depotSpot));
        contents.Change(ChaosMap.GrainWagonId, (edit, its) =>
        {
            ulong before = goods.Count(its, ChaosGoods.Grain);
            ulong added = edit.Add(its, ChaosGoods.Grain.Id, load, WhenFull.MoveWhatFits).Added;
            carried = before + added;
        });
        Journeys.SetOut(ChaosMap.GrainWagonId, layout.GrainRoad, Speed / pace, crew);
        onLandmarkPassed?.Invoke($"{ChaosMap.GrainWagonId} (outbound) at northbank-depot", startSpot, departedAt);
        onConvoyEnded?.Invoke();
        if (!isPlayerTravelling())
        {
            Journeys.Step(0, pace);
            SeeToTheWagon(Way?.InPlay != false);
        }
        else
        {
            SeeToTheWagon(stands: false);
        }
        return true;
    }

    /// <summary>Consumes up to <paramref name="want"/> grain sacks from Redgate Granary for daily rations.</summary>
    internal ulong ConsumeFromGranary(ulong want)
    {
        if (want == 0) return 0;
        ulong eaten = 0;
        contents.Change(ChaosMap.GranaryBinId, (edit, its) =>
        {
            ulong have = goods.Count(its, ChaosGoods.Grain);
            eaten = Math.Min(want, have);
            if (eaten > 0) edit.Use(its, ChaosGoods.Grain.Id, eaten);
            inGranary = have - eaten;
        });
        return eaten;
    }

    /// <summary>Restores convoy journeys and cached counts from a saved game.</summary>
    internal void Restore(IReadOnlyList<JourneyState> savedJourneys, bool wasDelivered, double? savedArrivedAt, bool wasReturning = false, bool wasWagonAtNorthbank = false, bool skipLiveActivation = false)
    {
        delivered = wasDelivered;
        arrivedAt = savedArrivedAt;
        returning = wasReturning;
        wagonAtNorthbank = wasWagonAtNorthbank;
        Journeys.Restore(savedJourneys, name => name switch
        {
            ChaosMap.GrainRoadName => layout.GrainRoad,
            ChaosMap.GrainRoadReturnName => layout.GrainRoadReturn,
            ChaosMap.BandPorteRoadName => layout.BandPorteRoad ?? layout.BandGrainRoad,
            ChaosMap.BandRidgeRoadName => layout.BandRidgeRoad ?? layout.BandGrainRoad,
            ChaosMap.BandRidgeRoadReturnName => layout.BandRidgeRoadReturn ?? layout.BandGrainRoadReturn,
            ChaosMap.BandGrainRoadName => layout.BandGrainRoad,
            ChaosMap.BandGrainRoadReturnName => layout.BandGrainRoadReturn,
            _ => throw new InvalidOperationException($"Unknown road '{name}'."),
        });
        contents.Change(ChaosMap.GrainWagonId, (_, its) => carried = goods.Count(its, ChaosGoods.Grain));
        contents.Change(ChaosMap.GranaryBinId, (_, its) => inGranary = goods.Count(its, ChaosGoods.Grain));
        if (!skipLiveActivation && !isPlayerTravelling())
        {
            Journeys.Step(0, pace);
            SeeToTheWagon(Way?.InPlay != false);
        }
        else
        {
            SeeToTheWagon(stands: false);
        }
    }

    /// <summary>Wires the callback that stamps directional wheel tracks into <see cref="ChaosWorld.RoadTraces"/> at departures, forks, gates, and bridges.</summary>
    internal void SetLandmarkTrackListener(Action<string, Spot, double>? listener) =>
        onLandmarkPassed = listener;

    /// <summary>Refreshes wagon visibility after an interior part loads.</summary>
    internal void OnPartLoaded(Part part) =>
        SeeToTheWagon(Way?.InPlay != false);

    /// <summary>Registers Redgate's West Gate leaf, lever, and Granary bin on live Valley cube ground.</summary>
    internal void RegisterRedgateThings()
    {
        Shape leafShape = layout.WestGateLeaf.Shape();
        Shape openShape = leafShape.Swung(layout.WestGateHinge - layout.WestGateLeaf.Centre, right: false);
        things.Add(ChaosMap.WestGateId, new Spot(ChaosMap.Valley, layout.RedgateOrigin + layout.WestGateLeaf.Centre), leafShape, leaf => leaf
            .Give(new Openable(doorways, new(OpenGateVerb, "Open")) { Takes = .5f, Begins = true, NoHand = "Use the lever beside the gate.", WhenOpen = openShape })
            .Give(new ClosesWay(doorways))
            .Give(new Called(ChaosMap.WestGateId, Kind: ThingKind.Place)));

        things.Add(ChaosMap.WestGateLeverId, new Spot(ChaosMap.Valley, layout.RedgateOrigin + layout.WestGateLeverBox.Centre), layout.WestGateLeverBox.Shape(), lever => lever
            .Give(new GateLever(() => gate.Shut, shut => SetGate(shut, byHand: true), new(ShutGateVerb, "Shut the West Gate"), new(OpenGateVerb, "Open the West Gate"))));

        things.Add(ChaosMap.GranaryBinId, new Spot(ChaosMap.Valley, layout.RedgateOrigin + layout.GranaryBinBox.Centre), layout.GranaryBinBox.Shape(), bin => bin
            .Give(new HoldsThings(contents)
            {
                Look = ChaosInventory.LookInGranary,
                LookEmpty = ChaosInventory.LookInGranaryEmpty,
            })
            .Give(new OneUse(new(CheckBinVerb, "Check Redgate Granary stores"), _ =>
            {
                notify($"Redgate Granary holds {InGranary} sacks of grain.");
                return null;
            })));

        WorkTheGate();
        doorways.Step(1);
    }

    /// <summary>
    /// Called when bridge <paramref name="bridgeIndex"/> loses its intact wagon-width deck strip.
    /// If the wagon is currently between the two banks of that bridge, it and its cargo fall into the river.
    /// </summary>
    internal void HandleBridgeBroken(int bridgeIndex, double moment)
    {
        if (Way is not Journey one) return;
        Land.ChaosBridgeCrossing? crossing = null;
        foreach (Land.ChaosBridgeCrossing b in layout.Land.Bridges)
            if (b.Index == bridgeIndex) { crossing = b; break; }
        if (crossing is null) return;

        double along = one.At(moment);
        double alongOut = one.Road.Name == ChaosMap.GrainRoadName ? along : one.Road.Length - along;
        if (alongOut < crossing.StartAlongRoad || alongOut > crossing.EndAlongRoad) return;

        Spot at = one.SpotAt(along);
        Land.ChaosColumn col = layout.Land.ColumnAt(at.Feet.X, at.Feet.Z);
        double bankAlong = one.Road.Name == ChaosMap.GrainRoadName
            ? Math.Max(0, crossing.StartAlongRoad - 2.0)
            : Math.Max(0, one.Road.Length - crossing.EndAlongRoad - 2.0);
        Spot bankSpot = OnFloorSpot(one.Road.At(bankAlong));
        ActorId[] crew = [.. one.People];

        if (one.InPlay) Journeys.BackToTheRoad();
        endingForBridgeCollapse = true;
        try { Journeys.End(one); }
        finally { endingForBridgeCollapse = false; }
        foreach (ActorId who in crew)
            if (ledger.FateOf(who) == Fate.Alive)
                roster.Send(who, Whereabouts.At(bankSpot));

        ulong lost = 0;
        contents.Change(ChaosMap.GrainWagonId, (edit, wagon) =>
        {
            lost = goods.Count(wagon, ChaosGoods.Grain);
            if (lost > 0) edit.Use(wagon, ChaosGoods.Grain.Id, lost);
            carried = 0;
        });

        Spot riverBedSpot = new(ChaosMap.Valley, new(at.Feet.X, (float)col.SurfaceY, at.Feet.Z), at.Yaw);
        things.Move(ChaosMap.GrainWagonId, riverBedSpot);
        returning = false;
        wagonAtNorthbank = false;
        lastHeldBy = null;
        SeeToTheWagon(stands: true);
        onConvoyEnded?.Invoke();
        notify(lost > 0
            ? $"Bridge #{bridgeIndex} collapsed under the grain wagon — the wagon and {lost} sacks fell into the river!"
            : $"Bridge #{bridgeIndex} collapsed under the empty wagon — it fell into the river!");
    }

    /// <summary>Notifies halted journeys that a collapsed river bridge has been repaired.</summary>
    internal void NotifyBridgeRestored(int bridgeIndex) => Journeys.TryAgain(ChaosValleyLayout.BridgeGateName(bridgeIndex));

    /// <summary>Applies a scheduled gate shut event at its exact due moment.</summary>
    internal void ApplyScheduledShut()
    {
        gate = gate with { Shuts = null };
        SetGate(shut: true);
    }

    /// <summary>Applies a scheduled gate open event at its exact due moment.</summary>
    internal void ApplyScheduledOpen()
    {
        gate = gate with { Opens = null };
        SetGate(shut: false);
    }

    internal void SetGate(bool shut, bool byHand = false)
    {
        if (gate.Shut == shut) return;
        gate = gate with { Shut = shut };
        if (byHand) notify(shut ? "You shut Redgate's West Gate." : "You open Redgate's West Gate.");
        if (!shut)
        {
            Journeys.TryAgain(ChaosMap.WestGateId);
            onGateOpened?.Invoke();
        }
        onGateChanged?.Invoke();
    }

    /// <summary>Steps escort marching, gate leaf animation, and cached cargo counts.</summary>
    internal void StepAfterClock(float seconds, ulong step)
    {
        if (isPlayerTravelling())
        {
            carried = OnWagon;
            inGranary = InGranary;
            return;
        }
        if (bringReturnInPlay)
        {
            bringReturnInPlay = false;
            Journeys.Step(0, pace);
        }
        WorkTheGate();
        doorways.Step(seconds);
        if (Way is { InPlay: true } one) MarchEscorts(one, seconds, step);
        else if (roster.PresenceOf(Escort) == Presence.Awake && getPursuitGoal?.Invoke(Escort) is Vector3 pursuitGoal)
            MovePursuer(Escort, pursuitGoal, seconds, step);
        BandDelegate?.StepInPlay(seconds, step);
        carried = OnWagon;
        inGranary = InGranary;
        string? heldBy = EffectiveHeldBy;
        if (heldBy != lastHeldBy)
        {
            lastHeldBy = heldBy;
            if (heldBy is not null) notify($"The grain wagon halts ({heldBy}).");
        }
    }

    /// <summary>Refreshes local wagon and gate state after a clock stop/jump.</summary>
    internal void OnClockStop(bool allowDuringLanding = false)
    {
        if (!allowDuringLanding && isPlayerTravelling())
        {
            carried = OnWagon;
            inGranary = InGranary;
            return;
        }
        Journeys.Step(0, pace);
        BandDelegate?.FlushPendingReconcile(roster.Now);
        WorkTheGate();
        doorways.Step(1);
        carried = OnWagon;
        inGranary = InGranary;
    }

    /// <summary>Synchronizes the cached cargo counter with the live wagon container.</summary>
    internal void SyncCargoCount() => carried = OnWagon;

    /// <summary>
    /// Transfers up to <paramref name="amount"/> grain sacks from the wagon into <paramref name="taker"/>'s pack,
    /// routing through the shared <see cref="Uses"/> + <see cref="Ownership"/> + <see cref="TakingWitnesses"/> path
    /// whenever the live wagon is within hand reach, and preserving ownership marks and capacity otherwise.
    /// </summary>
    internal ulong TakeFromWagon(ActorId taker, ulong amount)
    {
        if (amount == 0 || !roster.TryGet(taker, out Actor? actor) || Contents.PackOf(actor) is not HoldsThings pack) return 0;
        return TakeFromWagon(taker, pack, amount);
    }

    internal ulong TakeFromWagon(ActorId taker, HoldsThings pack, ulong amount)
    {
        if (amount == 0) return 0;
        ulong before = OnWagon;
        ulong want = Math.Min(amount, before);
        if (want == 0) return 0;

        if (things.TryGet(ChaosMap.GrainWagonId, out Usable wagon)
            && wagon.Actor.TryGet(out HoldsThings? wagonHolds)
            && uses.Reaches(taker, wagon) == InHand.Yes)
        {
            foreach (Lot lot in wagonHolds.Lots)
            {
                if (lot.Item != ChaosGoods.Grain.Id) continue;
                ulong ask = Math.Min(want, lot.Count);
                uses.Begin(taker, ChaosMap.GrainWagonId, contents.Take.Verb.Name, new Portion(lot, ask));
                break;
            }
            carried = OnWagon;
            return before > carried ? before - carried : 0;
        }

        ulong moved = TransferGrainMarked(taker, pack, want, hands: null, out _);
        carried = OnWagon;
        if (moved > 0 && taker == playerId())
            onPlayerObservedWagon?.Invoke(carried, roster.Now);
        return moved;
    }

    private ulong TransferGrainMarked(ActorId taker, HoldsThings pack, ulong amount, Handover? hands, out string? refusalText)
    {
        refusalText = null;
        if (amount == 0) return 0;

        if (things.TryGet(ChaosMap.GrainWagonId, out Usable wagon) && wagon.Actor.TryGet(out HoldsThings? wagonHolds))
        {
            Leave leave = ownership.IsTheirs(taker, ChaosOwnerRules.GuildOwner) ? Leave.InTrust : Leave.No;
            ulong total = 0;
            ulong remaining = amount;
            IReadOnlyList<Lot> lots = [.. wagonHolds.Lots];
            foreach (Lot lot in lots)
            {
                if (remaining == 0) break;
                if (lot.Item != ChaosGoods.Grain.Id) continue;
                ulong ask = Math.Min(remaining, lot.Count);
                Goes goes = new(wagonHolds, pack, new Portion(lot, ask)) { With = leave, AsFarAsItFits = true };
                Handover? moved = contents.Do(new Deal(goes), out Refused? why);
                if (moved is not null && moved.Went.Count > 0)
                {
                    foreach (Handed h in moved.Went)
                    {
                        hands?.Add(h);
                        total += h.Count;
                    }
                    remaining = amount > total ? amount - total : 0;
                }
                if (why is { } stopped)
                {
                    refusalText ??= stopped.Said;
                    break;
                }
            }
            return total;
        }

        ulong fallback = 0;
        contents.Change(ChaosMap.GrainWagonId, (edit, wagonContainer) =>
        {
            ulong have = goods.Count(wagonContainer, ChaosGoods.Grain);
            fallback = edit.Add(pack.Container, ChaosGoods.Grain.Id, Math.Min(amount, have), WhenFull.MoveWhatFits).Added;
            if (fallback > 0) edit.Use(wagonContainer, ChaosGoods.Grain.Id, fallback);
            carried = have - fallback;
        });
        return fallback;
    }

    /// <summary>Whether a player meeting landing spot stands clear of the coming wagon's driver lane and cart footprints.</summary>
    internal bool ClearOfComingWagon(in Spot candidate, float radius, double moment)
    {
        if (Way is not { InPlay: false } one) return true;
        if (!atlas.Together(candidate.Place, ChaosMap.Valley)) return true;
        double along = one.At(moment);
        Spot driver = one.SpotAt(along);
        Vector3 driverFeet = atlas.In(ChaosMap.Valley, driver).Feet;
        // Keep the player clear of both Tomas's immediate step and the narrow rolling lane ahead of him so he rolls past.
        const float laneAhead = 4.2f;
        Slab driverLane = new(driverFeet + Facing.Forward(driver.Yaw) * ((laneAhead - Heels) / 2), driver.Yaw, WagonSize.X / 2 + 0.25f, (laneAhead + Heels) / 2 + 0.2f);
        Spot cart = Behind(one, along, Trace);
        Vector3 cartFeet = atlas.In(ChaosMap.Valley, cart).Feet;
        Slab cartSlab = new(cartFeet, cart.Yaw, WagonSize.X / 2 + 0.25f, WagonSize.Z / 2 + 0.2f);
        Vector3 candFeet = atlas.In(ChaosMap.Valley, candidate).Feet;
        Slab person = Slab.Of(candFeet, radius, 0);
        return !driverLane.Meets(person) && !cartSlab.Meets(person);
    }

    /// <summary>Returns a clear placement spot for a convoy member coming into play.</summary>
    internal Spot? RoomForConvoyMember(ActorId who, in Spot near, BodySize body, Func<ActorId, Spot, BodySize, Spot?> fallback)
    {
        if (Way is not Journey one) return fallback(who, near, body);
        int index = IndexOf(one, who);
        if (index < 0) return fallback(who, near, body);
        double along = one.At(roster.Now);
        if (index == 0)
        {
            Spot behind = Behind(one, along, Trace);
            if (InTheWay(one, along) is not null || IsInShutGate(one, along) || !isGroundReady(behind)) return null;
            Spot landed = OnFloorSpot(near);
            if (!walk.Fits(body, roster.InScene(landed.Place, landed.Feet))) return null;
            return landed;
        }
        Spot march = Behind(one, along, FirstGuard + (index - 1) * 1.2f);
        return fallback(who, OnFloorSpot(march), body);
    }

    /// <summary>Appends the wagon's solid obstacle box (if present in the scene) for player body collision.</summary>
    internal void AppendWagonObstacles(List<CharacterObstacle> into)
    {
        if (!things.TryGet(ChaosMap.GrainWagonId, out Usable wagon)) return;
        Extent box = wagon.Placed.Shape.Boxes[0];
        Vector3 half = (box.Max - box.Min) / 2;
        Vector3 middle = wagon.Placed.At + Vector3.UnitY * half.Y;
        Door asDoor = new(wagon.Actor.Entity.Value, middle - half, middle + half, Shut: true, wagon.Placed.Turn);
        foreach ((Vector3 min, Vector3 max) in asDoor.Upright())
            into.Add(new CharacterObstacle(wagon.Actor.Entity.Value, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), min, max, true, Vector3.Zero, Vector3.Zero));
    }

    /// <summary>Draws the West Gate, lever, Granary grain sacks, wagon, and convoy crew.</summary>
    internal void Draw(BoxWorld boxes, ref ulong id, ChaosPersonRenderer? renderer = null, ChaosValleyCast? cast = null, double played = 0)
    {
        ulong next = id;

        if (ground.IsRedgateLoaded)
        {
            Vector3 redgateOffset = roster.InScene(ChaosMap.Redgate, Vector3.Zero);
            (Box leaf, float swung) = layout.WestGateLeafAt(GateOpenFraction);
            boxes.Draw(next++, leaf with { Centre = leaf.Centre + redgateOffset }, swung);
            boxes.Draw(next++, layout.WestGateLeverBox with { Centre = layout.WestGateLeverBox.Centre + redgateOffset });
            Box handle = layout.WestGateHandleAt(gate.Shut);
            boxes.Draw(next++, handle with { Centre = handle.Centre + redgateOffset });
            DrawGrainStack(layout.GranaryBinBox.Centre + redgateOffset + Vector3.UnitY * (layout.GranaryBinBox.Size.Y / 2), 0, layout.GranaryBinBox.Size, InGranary);
        }

        if (things.TryGet(ChaosMap.GrainWagonId, out Usable wagon))
        {
            Vector3 at = wagon.Placed.At;
            float yaw = wagon.Placed.Turn;
            Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X);
            // Wagon bed, shafts, and four iron wheels.
            DrawPart(new(0, .65f, 0), new(WagonSize.X, .50f, WagonSize.Z), ChaosMap.Timber);
            DrawPart(new(0, .55f, WagonSize.Z / 2 + .4f), new(.08f, .08f, .80f), ChaosMap.PaleTimber);
            foreach (float side in (ReadOnlySpan<float>)[-1, 1])
                foreach (float end in (ReadOnlySpan<float>)[-1, 1])
                    DrawPart(new(side * .56f, .30f, end * .56f), new(.10f, .60f, .60f), ChaosMap.Iron);
            DrawGrainStack(at + Vector3.UnitY * .90f, yaw, WagonSize, OnWagon);

            void DrawPart(Vector3 off, Vector3 size, Color color) =>
                boxes.Draw(next++, new Box(at + aside * off.X + ahead * off.Z + Vector3.UnitY * off.Y, size, color), yaw);
        }

        bool rolling = Way is { InPlay: true, Held: null, Speed: > 0 };
        DrawCrew(Carter, "carter", CarterCoat);
        DrawCrew(Escort, "escort-1", EscortCoat);
        BandDelegate?.Draw(boxes, ref next, renderer, cast, played);
        id = next;

        void DrawCrew(ActorId who, string originName, Color coat)
        {
            if (roster.PresenceOf(who) == Presence.Away) return;
            Standing s = roster.StandingOf(who);
            bool down = s.Fate != Fate.Alive;
            if (renderer is not null && cast is not null)
            {
                bool marching = rolling && IsOnConvoy(who);
                PersonMove move = down ? PersonMove.Lie : marching ? PersonMove.Walk : PersonMove.Stand;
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

        void DrawGrainStack(Vector3 top, float yaw, Vector3 footprint, ulong count)
        {
            Vector3 ahead = Facing.Forward(yaw), aside = new(-ahead.Z, 0, ahead.X);
            float step = MathF.Min(footprint.X, footprint.Z) / 3;
            for (ulong i = 0; i < count; i++)
                boxes.Draw(next++, new Box(
                    top + aside * ((i % 3 - 1f) * step) + ahead * ((i / 3 % 4 - 1.5f) * step) + Vector3.UnitY * (.10f + i / 12 * .22f),
                    new(step * .80f, .20f, step * .80f),
                    ChaosMap.GrainGold), yaw);
        }
    }

    // IJourneyRules

    public bool MayPass(Journey journey, Gate roadGate, double moment)
    {
        if (journey.Name == ChaosMap.RoadBandId && BandDelegate is { } band)
            return band.MayPass(journey, roadGate, moment);
        bool may;
        if (roadGate.Name == ChaosMap.WestGateId) may = !gate.Shut;
        else if (ChaosValleyLayout.TryParseBridgeGate(roadGate.Name, out int bridgeIndex))
            may = !layout.Land.IsBridgeDestroyed(bridgeIndex);
        else
            may = true; // pass-through road fork landmark

        if (may && onLandmarkPassed is not null)
        {
            Spot at = journey.Road.At(roadGate.Metres);
            string dir = journey.Road.Name == ChaosMap.GrainRoadReturnName ? "return" : "outbound";
            onLandmarkPassed($"{journey.Name} ({dir}) at {roadGate.Name}", at, moment);
        }
        return may;
    }

    public Rolled Roll(Journey journey, double from, double to)
    {
        if (journey.Name == ChaosMap.RoadBandId && BandDelegate is { } band)
            return band.Roll(journey, from, to);
        if (InTheWay(journey, to) is not string blocker)
        {
            PutConvoy(journey, to);
            return Rolled.There;
        }
        if (InTheWay(journey, from) is string already) return Rolled.StoppedBy(already, from);
        (double clear, double blocked) = (from, to);
        while (blocked - clear > Hair)
        {
            double mid = (clear + blocked) / 2;
            if (InTheWay(journey, mid) is string hit) (blocked, blocker) = (mid, hit);
            else clear = mid;
        }
        PutConvoy(journey, clear);
        return Rolled.StoppedBy(blocker, clear);
    }

    public bool StaysInTheWay(Journey journey, string what) => what == "crater";

    public IReadOnlyList<Vector3>? WayBack(Journey journey, Vector3 from, Vector3 to)
    {
        Vector3 sceneFrom = roster.InScene(journey.Road.Place, from) with { Y = .8f };
        Vector3 sceneTo = roster.InScene(journey.Road.Place, to) with { Y = .8f };
        return walk.Barriers.Stops(Reaching.Body, sceneFrom, sceneTo) ? null : [];
    }

    public Takeover? TakesOver(Journey journey, double moment)
    {
        if (journey.Name == ChaosMap.RoadBandId && BandDelegate is { } band)
            return band.TakesOver(journey, moment);
        if (journey.InPlay)
            notify($"{resolveName(ledger.OriginOf(journey.People[0]).Name)} takes the reins of the grain wagon.");
        return new Takeover(journey.People[0], HandsOver * pace);
    }

    public void Came(Journey journey)
    {
        if (journey.Name == ChaosMap.RoadBandId && BandDelegate is { } band)
        {
            band.Came(journey);
            return;
        }
        // If halted unseen at a crater (Speed == 0), restore cruising speed so Roll hands it to Held(InTheWay, "crater") or resumes if repaired.
        if (journey.Speed <= 0 && journey.Held is null)
            Journeys.SetSpeed(journey, Speed / pace);
        PutWagon(journey, journey.Body, stands: true);
    }
    public void Went(Journey journey)
    {
        if (journey.Name == ChaosMap.RoadBandId)
        {
            BandDelegate?.Went(journey);
            return;
        }
        SeeToTheWagon(stands: false);
    }

    public void Arrived(Journey journey, double moment)
    {
        if (journey.Name == ChaosMap.RoadBandId && BandDelegate is { } band)
        {
            band.Arrived(journey, moment);
            return;
        }
        bool nearPlayer = journey.InPlay || isGroundReady(journey.Road.At(journey.Road.Length));
        if (journey.Road.Name == ChaosMap.GrainRoadReturnName)
        {
            returning = false;
            wagonAtNorthbank = true;
            if (!journey.InPlay) PutWagon(journey, journey.Road.Length, stands: true);
            carried = OnWagon;
            onReturnedHome?.Invoke(moment, journey.People);
            if (nearPlayer)
                notify("The empty grain wagon returns to Northbank depot.");
            return;
        }

        delivered = true;
        arrivedAt = moment;
        wagonAtNorthbank = false;
        if (!journey.InPlay) PutWagon(journey, journey.Road.Length, stands: true);
        ulong has = 0, went = 0;
        contents.Change(ChaosMap.GrainWagonId, (_, its) => has = goods.Count(its, ChaosGoods.Grain));
        if (has > 0) contents.Change(ChaosMap.GranaryBinId, (edit, its) => went = edit.Add(its, ChaosGoods.Grain.Id, has, WhenFull.MoveWhatFits).Added);
        if (went > 0) contents.Change(ChaosMap.GrainWagonId, (edit, its) => edit.Use(its, ChaosGoods.Grain.Id, went));
        carried = has - went;
        contents.Change(ChaosMap.GranaryBinId, (_, its) => inGranary = goods.Count(its, ChaosGoods.Grain));
        string? driverOrigin = journey.People.Count > 0 && ledger.FateOf(journey.People[0]) == Fate.Alive
            ? ledger.OriginOf(journey.People[0]).Name
            : null;
        onUnloaded?.Invoke(went, moment, driverOrigin);
        if (nearPlayer)
            notify($"The grain convoy arrives at Redgate Granary and delivers {went} of {has} sacks.");

        // Drive the unloaded wagon back to Northbank with the crew physically at Redgate so it never teleports home.
        List<ActorId> crew = [];
        foreach (ActorId who in journey.People)
            if (ledger.FateOf(who) == Fate.Alive && !crew.Contains(who)) crew.Add(who);
        if (crew.Count > 0)
        {
            returning = true;
            lastHeldBy = null;
            bringReturnInPlay = journey.InPlay;
            Journeys.SetOut(ChaosMap.GrainWagonId, layout.GrainRoadReturn, Speed / pace, crew);
            onLandmarkPassed?.Invoke($"{ChaosMap.GrainWagonId} (return) at redgate-depot", layout.GrainRoadReturn.At(0), moment);
            onConvoyEnded?.Invoke();
        }
    }

    /// <summary>Replaces a single journey's position in the shared <see cref="Journeys"/> without disturbing other active journeys.</summary>
    internal void ReplaceJourneyState(string journeyName, JourneyState replacement, Func<string, Road> resolveRoad)
    {
        List<JourneyState> states = [.. Journeys.Read()];
        states.RemoveAll(j => string.Equals(j.Name, journeyName, StringComparison.Ordinal));
        states.Add(replacement);

        Journeys.BackToTheRoad();
        List<Journey> active = [.. Journeys.All];
        suppressEndedCallbacks = true;
        try
        {
            for (int i = 0; i < active.Count; i++)
                Journeys.End(active[i]);
        }
        finally
        {
            suppressEndedCallbacks = false;
        }
        Journeys.Restore(states, resolveRoad);
        foreach (Journey one in Journeys.All)
        {
            if (one.People.Count <= 1) continue;
            ActorId lead = one.People[0];
            for (int i = 1; i < one.People.Count; i++)
            {
                ActorId companion = one.People[i];
                if (ledger.FateOf(companion) is Fate.Alive or Fate.Down)
                    roster.Send(companion, Whereabouts.InCompanyOf(lead));
            }
        }
    }

    public void Ended(Journey journey, in Spot stands, double moment)
    {
        if (suppressEndedCallbacks) return;
        if (journey.Name == ChaosMap.RoadBandId && BandDelegate is { } band)
        {
            band.Ended(journey);
            return;
        }
        if (endingForBridgeCollapse) return;
        bool wasReturning = returning || journey.Road.Name == ChaosMap.GrainRoadReturnName;
        returning = false;
        wagonAtNorthbank = false;
        if (!journey.InPlay) PutWagon(journey, journey.At(moment), stands: true);
        carried = OnWagon;
        onConvoyEnded?.Invoke();
        if (!journey.InPlay) return;
        notify(wasReturning
            ? "The empty grain wagon stops on the road with nobody left to drive it."
            : $"The grain wagon stops on the road with {carried} sacks and nobody left to drive it.");
    }

    private IReadOnlyList<ActorId> ResolveDispatchCrew()
    {
        if (getDispatchCrew is not null)
        {
            List<ActorId> chosen = [];
            foreach (ActorId who in getDispatchCrew())
                if (ledger.FateOf(who) == Fate.Alive && !chosen.Contains(who)) chosen.Add(who);
            return chosen;
        }
        List<ActorId> crew = [];
        if (ledger.FateOf(Carter) == Fate.Alive) crew.Add(Carter);
        if (ledger.FateOf(Escort) == Fate.Alive) crew.Add(Escort);
        return crew;
    }

    // Internal helpers

    private void AddWagon(in Spot at) => things.Add(ChaosMap.GrainWagonId, at, WagonShape, wagon => wagon
        .Give(new OneUse(new(TakeVerb, "Take 1 grain sack"), asking =>
        {
            if (!roster.TryGet(asking.Who, out Actor? actor) || Contents.PackOf(actor) is not HoldsThings pack)
                return "You have nothing to carry it in.";
            ulong taken = TransferGrainMarked(asking.Who, pack, 1, asking.Hands, out string? refusal);
            carried = OnWagon;
            if (taken == 0) return refusal ?? (OnWagon == 0 ? "The wagon is empty." : "Your pack is full.");
            notify($"You take 1 sack of grain from the wagon ({OnWagon} left).");
            return null;
        })
        {
            WhyNot = () => OnWagon == 0 ? "empty" : null,
        })
        .Give(new HoldsThings(contents)
        {
            Look = ChaosInventory.LookInWagon,
            LookEmpty = ChaosInventory.LookInWagon,
        })
        .Give(new Belongs(ownership, ChaosOwnerRules.GuildOwner)));

    private void PutConvoy(Journey one, double along)
    {
        Spot driver = one.SpotAt(along);
        Vector3 sceneFeet = OnFloorScene(roster.InScene(driver.Place, driver.Feet));
        roster.Walk(one.People[0], sceneFeet, driver.Yaw);
        PutWagon(one, along, stands: true);
    }

    private void PutWagon(Journey one, double along, bool stands)
    {
        Spot at = Behind(one, along, Trace);
        things.Move(ChaosMap.GrainWagonId, OnFloorSpot(at));
        SeeToTheWagon(stands);
    }

    internal void SeeToTheWagon(bool stands)
    {
        bool here = things.TryGet(ChaosMap.GrainWagonId, out Usable _);
        Spot? where = things.WhereIs(ChaosMap.GrainWagonId);
        bool ready = stands && !isPlayerTravelling() && where is Spot at && isGroundReady(at);
        if (ready && !here)
        {
            AddWagon(where!.Value);
            things.ComeAll();
        }
        else if (here && !ready) things.Leave(ChaosMap.GrainWagonId);
    }

    private void WorkTheGate()
    {
        if (!things.TryGet(ChaosMap.WestGateId, out Actor? leafActor)) return;
        Openable leaf = leafActor.Get<Openable>();
        if (!gate.Shut)
        {
            if (leaf.State is Opened.Shut or Opened.Shutting) leaf.Open();
        }
        else if (leaf.State is Opened.Open or Opened.Opening && !StillPassingGate()) leaf.Close();
    }

    private bool StillPassingGate()
    {
        if (Way is not { InPlay: true } one) return false;
        if (!TryGetPassedWestGateMetres(one, out double gateMetres)) return false;
        return one.Body - gateMetres < Trace + WagonSize.Z / 2 + .6;
    }

    private bool IsInShutGate(Journey one, double along)
    {
        if (!gate.Shut || !TryGetPassedWestGateMetres(one, out double gateMetres)) return false;
        return along - gateMetres < FirstGuard + .6;
    }

    private static bool TryGetPassedWestGateMetres(Journey one, out double gateMetres)
    {
        int limit = Math.Min(one.Passed, one.Road.Gates.Count);
        for (int i = 0; i < limit; i++)
        {
            if (one.Road.Gates[i].Name == ChaosMap.WestGateId)
            {
                gateMetres = one.Road.Gates[i].Metres;
                return true;
            }
        }
        gateMetres = 0;
        return false;
    }

    private void MarchEscorts(Journey one, float seconds, ulong step)
    {
        for (int i = 1; i < one.People.Count; i++)
        {
            ActorId who = one.People[i];
            if (roster.PresenceOf(who) != Presence.Awake) continue;
            if (getPursuitGoal?.Invoke(who) is Vector3 pursuitGoal)
            {
                MovePursuer(who, pursuitGoal, seconds, step);
                continue;
            }
            Spot target = Behind(one, one.Body, FirstGuard + (i - 1) * 1.2f);
            Vector3 goal = OnFloorScene(roster.InScene(target.Place, target.Feet));
            Walker walker = roster.WalkerOf(who);
            Vector3 off = (goal - walker.Feet) with { Y = 0 };
            float dist = off.Length(), stride = EscortRun * seconds;
            if (dist < .02f) continue;
            if (dist < .5f)
            {
                roster.Walk(who, OnFloorScene(walker.Feet + off * MathF.Min(1, stride / dist)), target.Yaw);
                continue;
            }
            if (ground.GetWalkFor(roster.Where(who)!.Value) is not (Wayfinder ways, ulong[] grids)) continue;
            WalkStep next = ways.Step(walker, new WalkRequest(goal, stride, seconds, grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay)) roster.Walk(who, next.Feet, next.Yaw);
        }
    }

    private void MovePursuer(ActorId who, Vector3 targetScene, float seconds, ulong step)
    {
        if (roster.PresenceOf(who) != Presence.Awake || ledger.FateOf(who) != Fate.Alive) return;
        Vector3 goal = OnFloorScene(targetScene);
        Walker walker = roster.WalkerOf(who);
        Vector3 off = (goal - walker.Feet) with { Y = 0 };
        float dist = off.Length(), stride = EscortRun * seconds;
        if (dist < 0.8f)
        {
            if (dist > 0.05f) roster.Walk(who, walker.Feet, Facing.Yaw(off));
            return;
        }
        if (ground.GetWalkFor(roster.Where(who)!.Value) is (Wayfinder ways, ulong[] grids))
        {
            WalkStep next = ways.Step(walker, new WalkRequest(goal, stride, seconds, grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay))
            {
                roster.Walk(who, next.Feet, next.Yaw);
                return;
            }
        }
        Vector3 stepVec = off * MathF.Min(1f, stride / dist);
        Vector3 nextFeet = walker.Feet + stepVec;
        if (!walk.Barriers.Stops(Reaching.Body, walker.Feet + Vector3.UnitY * 0.6f, nextFeet + Vector3.UnitY * 0.6f))
            roster.Walk(who, OnFloorScene(nextFeet), Facing.Yaw(off));
    }

    /// <summary>Single crater rule shared by both watched rolling and unseen clock settlement.</summary>
    private bool IsCraterAt(Road road, double along)
    {
        Spot spot = road.At(Math.Clamp(along, 0, road.Length));
        return layout.Land.IsRoadCratered(spot.Feet.X, spot.Feet.Z, spot.Feet.Y);
    }

    private bool IsCraterNear(Journey one, double along) =>
        IsCraterAt(one.Road, along) || IsCraterAt(one.Road, Math.Min(one.Road.Length, along + 0.25));

    private double? FindNextCraterStop(Road road, double fromAlong)
    {
        if (!layout.Land.HasVoxelEdits) return null;
        EnsureCraterCache();
        List<double> stops = road.Name == ChaosMap.GrainRoadReturnName ? returnCraterStops : outboundCraterStops;
        for (int i = 0; i < stops.Count; i++)
            if (stops[i] >= fromAlong - 0.1)
                return Math.Max(fromAlong, stops[i]);
        // Also check if already standing inside a crater interval.
        return IsCraterAt(road, fromAlong) ? fromAlong : null;
    }

    private void EnsureCraterCache()
    {
        long ver = layout.Land.EditVersion;
        if (craterCacheVersion == ver) return;
        craterCacheVersion = ver;
        outboundCraterStops.Clear();
        returnCraterStops.Clear();
        if (!layout.Land.HasVoxelEdits) return;

        ScanRoadCraters(layout.GrainRoad, outboundCraterStops);
        ScanRoadCraters(layout.GrainRoadReturn, returnCraterStops);
    }

    private void ScanRoadCraters(Road road, List<double> into)
    {
        const double coarseStep = 0.5;
        bool inside = false;
        double len = road.Length;
        for (double d = 0; d <= len; d += coarseStep)
        {
            Spot s = road.At(d);
            if (!layout.Land.HasEditsInArea(s.Feet.X - 1.0, s.Feet.X + 1.0, s.Feet.Z - 1.0, s.Feet.Z + 1.0))
            {
                inside = false;
                continue;
            }
            bool hit = layout.Land.IsRoadCratered(s.Feet.X, s.Feet.Z, s.Feet.Y);
            if (hit && !inside)
            {
                // Binary-search exact edge down to Hair (matching Roll's watched stop precision).
                double clear = Math.Max(0, d - coarseStep);
                double blocked = d;
                if (IsCraterAt(road, clear))
                {
                    into.Add(clear);
                }
                else
                {
                    while (blocked - clear > Hair)
                    {
                        double mid = 0.5 * (clear + blocked);
                        if (IsCraterAt(road, mid)) blocked = mid;
                        else clear = mid;
                    }
                    into.Add(clear);
                }
                inside = true;
            }
            else if (!hit)
            {
                inside = false;
            }
        }
    }

    private string? InTheWay(Journey one, double along)
    {
        if (IsCraterAt(one.Road, along))
            return "crater";

        Spot driverSpot = one.SpotAt(along);
        bool travelling = isPlayerTravelling();
        Spot? landingSpot = getLandingPlayerSpot?.Invoke();
        ActorId player = playerId();

        Vector3 driverScene = roster.InScene(driverSpot.Place, driverSpot.Feet);
        Slab way = new(driverScene + Facing.Forward(driverSpot.Yaw) * ((Ahead - Heels) / 2), driverSpot.Yaw, WagonSize.X / 2, (Ahead + Heels) / 2);
        roster.Near(driverSpot.Place, driverScene, 3, nearby);
        foreach (ref readonly Standing other in nearby.All)
        {
            if (travelling && other.Who == player) continue;
            if (other.Fate == Fate.Alive && IndexOf(one, other.Who) < 0 && way.Meets(Slab.Of(other.Feet, other.Body.Radius, 0)))
                return ledger.OriginOf(other.Who).Name;
        }

        Spot wagonSpot = Behind(one, along, Trace);
        Vector3 wagonScene = roster.InScene(wagonSpot.Place, wagonSpot.Feet);
        Slab wagonSlab = new(wagonScene, wagonSpot.Yaw, WagonSize.X / 2 - Brushes, WagonSize.Z / 2 - Brushes);
        if (landingSpot is Spot planned)
        {
            Vector3 plannedScene = roster.InScene(planned.Place, planned.Feet);
            Slab plannedPerson = Slab.Of(plannedScene, ChaosPeople.PersonSize.Radius, 0);
            if (way.Meets(plannedPerson) || wagonSlab.Meets(plannedPerson))
                return "player";
        }
        else if (!travelling)
        {
            Standing playerStanding = roster.StandingOf(player);
            if (wagonSlab.Meets(Slab.Of(playerStanding.Feet, playerStanding.Body.Radius, 0)))
                return "player";
        }
        return null;
    }

    private static Spot Behind(Journey one, double along, float far) => Behind(one.SpotAt(along), one.SpotAt(along - far), far);

    private static Spot Behind(in Spot front, in Spot back, float far)
    {
        Vector3 way = (front.Feet - back.Feet) with { Y = 0 };
        way = way.LengthSquared() < .0001f ? Facing.Forward(front.Yaw) : Vector3.Normalize(way);
        return new Spot(front.Place, front.Feet - way * far, Facing.Yaw(way));
    }

    private Vector3 OnFloorScene(Vector3 sceneFeet) =>
        sceneFeet with { Y = MathF.Round(walk.FloorUnder(sceneFeet, .5f, 1) ?? sceneFeet.Y, 3) };

    private Spot OnFloorSpot(in Spot spot)
    {
        if (isGroundReady(spot))
        {
            Vector3 scene = roster.InScene(spot.Place, spot.Feet);
            if (walk.FloorUnder(scene, .5f, 1) is float hitY)
                return spot with { Feet = spot.Feet with { Y = MathF.Round(spot.Feet.Y + (hitY - scene.Y), 3) } };
        }
        if (atlas.Together(spot.Place, ChaosMap.Valley))
        {
            Vector3 inValley = atlas.In(ChaosMap.Valley, spot).Feet;
            float standY = (float)layout.Land.StandHeightAt(inValley.X, inValley.Z);
            return spot with { Feet = spot.Feet with { Y = MathF.Round(spot.Feet.Y + (standY - inValley.Y), 3) } };
        }
        return spot;
    }

    private static int IndexOf(Journey one, ActorId who)
    {
        for (int i = 0; i < one.People.Count; i++) if (one.People[i] == who) return i;
        return -1;
    }

    private static ulong CountGrain(HoldsThings its)
    {
        ulong sum = 0;
        foreach (Lot lot in its.Lots) if (lot.Item == ChaosGoods.Grain.Id) sum += lot.Count;
        return sum;
    }

    private sealed class GateLever(Func<bool> isShut, Action<bool> setShut, Use shutUse, Use openUse) : IOffersUses
    {
        public IReadOnlyList<Verb> Verbs { get; } = [shutUse.Verb, openUse.Verb];
        public void Offer(in Asking asking, List<Use> uses) => uses.Add(isShut() ? openUse : shutUse);
        public string? Do(in Asking asking, Verb verb)
        {
            setShut(verb == shutUse.Verb);
            return null;
        }
    }

    private readonly record struct Slab(Vector3 Middle, float Yaw, float Aside, float Ahead)
    {
        private const float Leans = .001f;
        internal static Slab Of(Vector3 feet, float radius, float yaw) => new(feet, yaw, radius, radius);
        internal bool Meets(in Slab other) => !IsPast(other) && !other.IsPast(this);

        private bool IsPast(in Slab other)
        {
            Vector3 off = other.Middle - Middle, ahead = Facing.Forward(Yaw), aside = new(-ahead.Z, 0, ahead.X);
            return MathF.Abs(Vector3.Dot(off, ahead)) >= Ahead + other.Reach(ahead) - Leans
                || MathF.Abs(Vector3.Dot(off, aside)) >= Aside + other.Reach(aside) - Leans;
        }

        private float Reach(Vector3 way)
        {
            Vector3 ahead = Facing.Forward(Yaw);
            return Ahead * MathF.Abs(Vector3.Dot(ahead, way)) + Aside * MathF.Abs(ahead.X * way.Z - ahead.Z * way.X);
        }
    }
}
