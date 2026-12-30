using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chaos.Land;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;

namespace Chaos.World;

/// <summary>One road bridge previously seen broken by the player (never populated before stopping there).</summary>
internal sealed record KnownBridgeBlock(int BridgeIndex, double SeenAt);

/// <summary>Serializable snapshot of road blocks the player has actually encountered and remembers.</summary>
internal sealed record KnownRoadBlocksSave(IReadOnlyList<KnownBridgeBlock>? Bridges = null, double? WestGateShutAt = null);

/// <summary>
/// Read-only preview of a grain-road stretch from the player's actual road position (or within 6 m clear of solids and water).
/// Computed through <see cref="RoadNetwork.TryPrice"/> using <see cref="ChaosRoutePolicy"/> so expected time uses the exact
/// same arithmetic as <see cref="RoadTravel"/> without ever leaking unseen bridge breaks, craters, or hidden gate closures.
/// </summary>
internal sealed record GrainRoadPreview(
    bool OnGrainRoad,
    bool CanSetOut,
    bool HasKnownBlocker,
    string? Refusal,
    string? KnownBlockNotice,
    string OriginLabel,
    string DestinationLabel,
    RoadDirection Direction,
    double FromMetres,
    double ToMetres,
    double ApproachMetres,
    double StretchMetres,
    double ExpectedWorldSeconds,
    IReadOnlyList<RouteLeg>? Legs,
    int? StartPassed);

/// <summary>
/// Single authoritative travel snapshot shared by both the compact signpost road strip (<c>ui/travel.ts</c>)
/// and the 3D relief map trip overlay (<c>ui/relief-map.ts</c>) so both views always agree identically on every field.
/// </summary>
internal sealed record TravelViewSummary(
    string Route,
    string Origin,
    string Destination,
    RoadDirection Direction,
    string Phase,
    string PhaseLabel,
    string ClockText,
    double ClockNow,
    double ClockPace,
    string WeatherName,
    string PlaceName,
    string BankName,
    string ConvoyLine,
    ulong PackGrain,
    float FacingYawDegrees,
    double Metres,
    double TargetMetres,
    double Length,
    double Fraction,
    double TargetFraction,
    double ElapsedSeconds,
    double ElapsedDistanceMetres,
    double RemainingMetres,
    double ExpectedRemainingSeconds,
    string DistanceText,
    string ElapsedText,
    string RemainingText,
    double Playback,
    string SpeedText,
    bool CanResume,
    bool CanHalt,
    bool CanWait,
    bool CanReverse,
    bool CanStepDown,
    bool Arrived,
    bool Blocked,
    bool SteppingDown,
    bool HasMeetingOffer,
    string? MeetingPrompt,
    bool CanMeet,
    bool CanPass,
    string StatusText);

/// <summary>
/// Traveller-belief <see cref="IRoutePolicy"/> for grain-road route previews: uses only what the traveller has already
/// discovered (never reading live bridge destruction, unseen road craters, or unseen gate closures).
/// </summary>
internal sealed class ChaosRoutePolicy(ChaosWorld world, ChaosTravelRules rules, RoadDirection direction, bool ignoreKnownBlocks = false) : IRoutePolicy
{
    public bool MayUse(RouteLeg leg, out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
    {
        if (ignoreKnownBlocks || road.Name != ChaosMap.TravelGrainRoadName)
        {
            whyNot = null;
            return true;
        }
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out bool isNorthApproach)
            && rules.KnownBlockedBridges.ContainsKey(bridgeIndex))
        {
            bool approaching = (direction == RoadDirection.Forward && isNorthApproach)
                || (direction == RoadDirection.Backward && !isNorthApproach);
            if (approaching)
            {
                whyNot = $"Bridge #{bridgeIndex} was broken when you last saw it.";
                return false;
            }
        }
        if (rules.KnownShutWestGateAt is not null)
        {
            bool approaching = (gate.Name == ChaosMap.WestGateOutsideId && direction == RoadDirection.Forward)
                || (gate.Name == ChaosMap.WestGateInsideId && direction == RoadDirection.Backward);
            if (approaching)
            {
                whyNot = "Redgate's West Gate was shut when you last saw it.";
                return false;
            }
        }
        whyNot = null;
        return true;
    }

    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
        new(world.Layout.TravelSpeedAt(world.Clock.Pace));
}

/// <summary>
/// Chaos's <see cref="ITravelRules"/> for <see cref="RoadTravel"/> along <see cref="ChaosValleyLayout.TravelGrainRoad"/>,
/// plus dynamic road crater discovery (both ways), last-seen block knowledge, shared route previews, and view summaries.
/// Never leaks unseen bridge breaks or unseen craters before the traveller approaches them.
/// </summary>
internal sealed class ChaosTravelRules(ChaosWorld world) : ITravelRules, IRangeRules, IMeetingRules
{
    internal const double MaxRoadJoinMetres = 6.0;
    internal const double MaxRoadPickMetres = 26.0;
    private const double ApproachLegMinMetres = 0.1;
    private const double Hair = 0.001;
    private const double EdgeTolerance = 0.002;
    private const double CoarseCraterStep = 0.5;

    private long craterCacheVersion = -1;
    private readonly List<(double Start, double End)> craterIntervals = [];
    private readonly Dictionary<int, double> knownBlockedBridges = [];
    private double? knownShutWestGateAt;
    private int? passedConvoyId;

    /// <summary>How many times the traveller reached the end of the road or planned stop on this world instance.</summary>
    internal int ArrivalsCount { get; private set; }

    /// <summary>How many times the traveller completed stepping down into live play.</summary>
    internal int SteppedDownCount { get; private set; }

    /// <summary>Most recent road-travel event summary (block, crater, meeting, arrival, step-down, or landing failure).</summary>
    internal string LastEvent { get; private set; } = "";

    /// <summary>Bridges the player has physically stopped at and knows to be broken (bridge index -> world clock seen).</summary>
    internal IReadOnlyDictionary<int, double> KnownBlockedBridges => knownBlockedBridges;

    /// <summary>World clock time when the player last encountered Redgate's West Gate shut, or null.</summary>
    internal double? KnownShutWestGateAt => knownShutWestGateAt;

    /// <summary>Convoy ID the player explicitly passed on the current road trip (prevents a second offer for that wagon on this trip).</summary>
    internal int? PassedConvoyId => passedConvoyId;

    internal void RestorePassedConvoy(int? saved) => passedConvoyId = saved;

    public string MovingDoing => ChaosLiving.Travelling;
    public string WaitingDoing => "waiting-on-road";
    public string StepDownWhy => "travel-step-down";
    string IMeetingRules.StepDownWhy => "road-meeting";

    public string? RefusesToGo(bool settingOut) => settingOut ? world.ThreatUnderWay() : world.Meetings.WhyNotGo;

    public TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment) =>
        new(world.Layout.TravelSpeedAt(world.Clock.Pace));

    public bool MayPass(RoadCourse course, Gate gate, double moment)
    {
        if (gate.Name == ChaosMap.WestGateOutsideId)
        {
            bool approaching = course.Direction == RoadDirection.Forward;
            bool ok = !approaching || !world.Convoy.GateShut;
            if (approaching && ok) knownShutWestGateAt = null;
            return ok;
        }

        if (gate.Name == ChaosMap.WestGateInsideId)
        {
            bool approaching = course.Direction == RoadDirection.Backward;
            bool ok = !approaching || !world.Convoy.GateShut;
            if (approaching && ok) knownShutWestGateAt = null;
            return ok;
        }

        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out bool isNorthApproach))
        {
            bool approaching = (course.Direction == RoadDirection.Forward && isNorthApproach)
                || (course.Direction == RoadDirection.Backward && !isNorthApproach);
            bool ok = !approaching || !world.Land.IsBridgeDestroyed(bridgeIndex);
            if (approaching && ok) knownBlockedBridges.Remove(bridgeIndex);
            return ok;
        }

        // Pass-through road fork landmark.
        return true;
    }

    public void LeftScene(RoadCourse course)
    {
        passedConvoyId = null;
        string destination = world.Travel.Destination ?? DestinationName(course.Direction);
        LastEvent = $"Set out along the grain road toward {destination}.";
        world.OnTravelLeftScene(course, LastEvent);
    }

    public void Blocked(RoadCourse course, Gate gate, double moment)
    {
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out _))
            knownBlockedBridges[bridgeIndex] = moment;
        else if (gate.Name == ChaosMap.WestGateOutsideId || gate.Name == ChaosMap.WestGateInsideId)
            knownShutWestGateAt = moment;

        LastEvent = DescribeGateBlock(gate.Name);
        world.LastNotice = LastEvent;
    }

    public void Arrived(RoadCourse course, double moment)
    {
        ArrivalsCount++;
        string destination = world.Travel.Destination ?? DestinationName(course.Direction);
        LastEvent = $"Arrived at {destination}. Stand here to enter, or turn back.";
        world.LastNotice = LastEvent;
    }

    public void SteppedDown(in Spot landed)
    {
        passedConvoyId = null;
        SteppedDownCount++;
        world.OnTravelSteppedDown(landed);
        LastEvent = $"Stepped down in {world.CurrentPlaceName}.";
    }

    public void LandingFailed(in TripEnd end)
    {
        LastEvent = end.How == TripOutcome.NoRoom
            ? "No clear room to step down here — retry, wait, or turn back."
            : end.Why ?? $"Could not step down ({end.How}).";
        world.OnTravelLandingFailed(end, LastEvent);
    }

    // IRangeRules

    public bool MayMeet(RangeWatch watch, double moment, in Spot first, in Spot second)
    {
        if (!world.Atlas.Together(first.Place, second.Place) || !world.Atlas.Together(first.Place, ChaosMap.Valley))
            return false;
        Vector3 a = world.Atlas.In(ChaosMap.Valley, first).Feet;
        Vector3 b = world.Atlas.In(ChaosMap.Valley, second).Feet;
        if (MathF.Abs(a.Y - b.Y) > 2.5f) return false;

        // Prevent meeting across a river gap when a bridge is broken or flooded.
        if (world.Land.ColumnAt(0.5 * (a.X + b.X), 0.5 * (a.Z + b.Z)).IsUnderWater)
            return false;

        // A shut West Gate separates travellers standing on opposite sides of the leaf.
        if (world.Convoy.GateShut)
        {
            double da = world.Layout.ProjectGrainRoad(a.X, a.Z, out _, out double distA, skipDestroyedBridges: false);
            double db = world.Layout.ProjectGrainRoad(b.X, b.Z, out _, out double distB, skipDestroyedBridges: false);
            double gateMid = 0.5 * (world.Layout.WestGateOutsideMetres + world.Layout.WestGateInsideMetres);
            if (distA <= 10.0 && distB <= 10.0
                && Math.Abs(da - gateMid) <= 20.0 && Math.Abs(db - gateMid) <= 20.0
                && (da < gateMid) != (db < gateMid))
                return false;
        }
        return true;
    }

    public void Entered(RangeEvent entered) => world.Meetings.ContactEntered(entered);

    public void Exited(RangeEvent exited) => world.Meetings.ContactExited(exited);

    // IMeetingRules

    public MeetingDecision OnContact(RangeEvent entered)
    {
        if (!string.Equals(entered.Kind, "contact", StringComparison.Ordinal))
            return MeetingDecision.Pass;
        if (world.Convoy.Way is null)
            return MeetingDecision.Pass;
        if (passedConvoyId is int passed && passed == world.Grain.ActiveConvoyId)
            return MeetingDecision.Pass;

        string prompt = world.Convoy.Returning
            ? "The empty grain wagon is on the road ahead — meet it or pass?"
            : "The grain wagon is on the road ahead — meet the convoy or pass?";
        return MeetingDecision.Offer(prompt, to: null, journey: ChaosMap.GrainWagonId);
    }

    public void Offered(MeetingOffer offer)
    {
        LastEvent = offer.Why;
        world.LastNotice = offer.Why;
    }

    public void Passed(MeetingOffer offer)
    {
        passedConvoyId = world.Grain.ActiveConvoyId;
        LastEvent = "Passed the grain wagon on the road.";
        world.LastNotice = LastEvent;
    }

    public void Met(MeetingOffer offer, in Spot landed)
    {
        passedConvoyId = null;
        LastEvent = "Stepped down to meet the grain convoy.";
        world.LastNotice = LastEvent;
    }

    public void LandingFailed(MeetingOffer offer, in TripEnd end)
    {
        LastEvent = end.How == TripOutcome.NoRoom
            ? "No clear room for both you and the convoy here — retry, wait, or pass."
            : end.Why ?? $"Could not meet the convoy ({end.How}).";
        world.OnTravelLandingFailed(end, LastEvent);
    }

    internal KnownRoadBlocksSave? SaveKnownBlocks()
    {
        if (knownBlockedBridges.Count == 0 && knownShutWestGateAt is null) return null;
        KnownBridgeBlock[]? bridges = knownBlockedBridges.Count == 0
            ? null
            : [.. knownBlockedBridges.OrderBy(kv => kv.Key).Select(kv => new KnownBridgeBlock(kv.Key, kv.Value))];
        return new KnownRoadBlocksSave(bridges, knownShutWestGateAt);
    }

    internal void RestoreKnownBlocks(KnownRoadBlocksSave? saved)
    {
        knownBlockedBridges.Clear();
        knownShutWestGateAt = saved?.WestGateShutAt;
        if (saved?.Bridges is null) return;
        for (int i = 0; i < saved.Bridges.Count; i++)
            knownBlockedBridges[saved.Bridges[i].BridgeIndex] = saved.Bridges[i].SeenAt;
    }

    /// <summary>
    /// Plans and prices a grain-road trip from the player's actual underfoot position (or current trip position) to an
    /// endpoint, direction, or picked road coordinate, using <see cref="RoadNetwork.TryPrice"/> and <see cref="ChaosRoutePolicy"/>.
    /// Never moves the player, advances the clock, or leaks unseen bridge breaks or craters.
    /// </summary>
    internal GrainRoadPreview PlanGrainRoadTrip(
        string? targetQuery = null,
        double? targetWorldX = null,
        double? targetWorldZ = null,
        string? targetLabel = null,
        RoadDirection? directionOverride = null)
    {
        Road grainRoad = world.Layout.TravelGrainRoad;

        // 1. Resolve target along the static charted grain road (never reads live voxel edits or bridge breaks).
        if (!TryResolveTargetOnGrainRoad(targetQuery, targetWorldX, targetWorldZ, targetLabel, directionOverride,
                out double targetMetres, out string destLabel))
        {
            string offLabel = string.IsNullOrWhiteSpace(targetLabel) ? "Off-road destination" : targetLabel!;
            return new GrainRoadPreview(
                OnGrainRoad: false,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: "Off-road travel comes later — pick Northbank, Redgate, or a stop along the grain road.",
                KnownBlockNotice: null,
                OriginLabel: world.CurrentPlaceName,
                DestinationLabel: offLabel,
                Direction: RoadDirection.Forward,
                FromMetres: 0,
                ToMetres: 0,
                ApproachMetres: 0,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        // 2. Resolve origin (active trip position, <= 6 m clear projection on/beside road including in-town stretches, or signpost fallback).
        if (!TryResolveOrigin(targetMetres, out double fromMetres, out int? startPassed, out string originLabel,
                out RouteLeg? approachLeg, out string? originRefusal))
        {
            return new GrainRoadPreview(
                OnGrainRoad: true,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: originRefusal,
                KnownBlockNotice: null,
                OriginLabel: originLabel,
                DestinationLabel: destLabel,
                Direction: RoadDirection.Forward,
                FromMetres: fromMetres,
                ToMetres: targetMetres,
                ApproachMetres: 0,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        // Check signpost-identical refusals when starting a new trip on foot.
        if (!world.Travel.IsActive && world.SignpostTravelRefusal() is string signpostRefusal)
        {
            return new GrainRoadPreview(
                OnGrainRoad: true,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: signpostRefusal,
                KnownBlockNotice: null,
                OriginLabel: originLabel,
                DestinationLabel: destLabel,
                Direction: targetMetres >= fromMetres ? RoadDirection.Forward : RoadDirection.Backward,
                FromMetres: fromMetres,
                ToMetres: targetMetres,
                ApproachMetres: approachLeg?.Distance ?? 0,
                StretchMetres: Math.Abs(targetMetres - fromMetres),
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        double approachDist = approachLeg?.Distance ?? 0;
        double roadDelta = targetMetres - fromMetres;
        if (Math.Abs(roadDelta) < 0.5 && approachLeg is null)
        {
            return new GrainRoadPreview(
                OnGrainRoad: true,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: $"Already at {destLabel}.",
                KnownBlockNotice: null,
                OriginLabel: originLabel,
                DestinationLabel: destLabel,
                Direction: RoadDirection.Forward,
                FromMetres: fromMetres,
                ToMetres: targetMetres,
                ApproachMetres: 0,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        RoadDirection direction = Math.Abs(roadDelta) > 1e-6
            ? (roadDelta > 0 ? RoadDirection.Forward : RoadDirection.Backward)
            : (directionOverride ?? RoadDirection.Forward);
        List<RouteLeg> legs = [];
        if (approachLeg is RouteLeg app)
            legs.Add(app);
        if (Math.Abs(roadDelta) >= 0.5 || legs.Count == 0)
            legs.Add(new RouteLeg(grainRoad, fromMetres, targetMetres, direction));

        // Ensure first leg respects startPassed when already on TravelGrainRoad (preserving gate side when halted at a shut gate/bridge).
        int? firstStartPassed = approachLeg is not null ? 0 : startPassed;

        // 3. Price using RoadNetwork.TryPrice with traveller knowledge (ChaosRoutePolicy).
        ChaosRoutePolicy knownPolicy = new(world, this, direction, ignoreKnownBlocks: false);
        bool knownClear = world.Layout.TravelNetwork.TryPrice(
            legs, world.Clock.Now, knownPolicy, out RoutePreview? priced, out RouteRefusal? knownRefusal, firstStartPassed);

        string? knownBlockNotice = null;
        if (!knownClear)
        {
            knownBlockNotice = knownRefusal?.Why;
            // Still price the static distance/time ignoring known blocks so the player sees the stretch and can choose to test whether it was repaired.
            ChaosRoutePolicy nominalPolicy = new(world, this, direction, ignoreKnownBlocks: true);
            world.Layout.TravelNetwork.TryPrice(
                legs, world.Clock.Now, nominalPolicy, out priced, out _, firstStartPassed);
        }

        double totalDist = priced?.Distance ?? (approachDist + Math.Abs(roadDelta));
        double expectedSec = priced?.Duration ?? Math.Round(totalDist / world.Layout.TravelSpeedAt(world.Clock.Pace), RoadCourse.TimeDigits);

        return new GrainRoadPreview(
            OnGrainRoad: true,
            CanSetOut: true,
            HasKnownBlocker: !knownClear,
            Refusal: null,
            KnownBlockNotice: knownBlockNotice,
            OriginLabel: originLabel,
            DestinationLabel: destLabel,
            Direction: direction,
            FromMetres: fromMetres,
            ToMetres: targetMetres,
            ApproachMetres: approachDist,
            StretchMetres: totalDist,
            ExpectedWorldSeconds: expectedSec,
            Legs: legs,
            StartPassed: firstStartPassed);
    }

    private bool TryResolveTargetOnGrainRoad(
        string? targetQuery,
        double? targetWorldX,
        double? targetWorldZ,
        string? targetLabel,
        RoadDirection? directionOverride,
        out double targetMetres,
        out string destLabel)
    {
        Road grainRoad = world.Layout.TravelGrainRoad;
        targetMetres = 0;
        destLabel = "";

        if (!string.IsNullOrWhiteSpace(targetQuery))
        {
            string norm = targetQuery.Trim().ToLowerInvariant();
            if (norm is "northbank" or "nb" or "backward" or "back")
            {
                targetMetres = 0;
                destLabel = "Northbank";
                return true;
            }
            if (norm is "redgate" or "rg" or "forward")
            {
                targetMetres = grainRoad.Length;
                destLabel = "Redgate";
                return true;
            }
            if (norm is "bend" or "grain-bend" or "road-bend" or "grain bend"
                && world.ValleyMapBook.PrimaryGrainBend is { } bend)
            {
                targetMetres = Math.Clamp(bend.AlongMetres, 0, grainRoad.Length);
                destLabel = "Grain road bend";
                return true;
            }
            if (world.ValleyMapBook.TryResolveNamedPoint(targetQuery, out string id, out string name, out _, out double nwx, out double nwz))
            {
                if (id.Equals("northbank", StringComparison.OrdinalIgnoreCase))
                {
                    targetMetres = 0;
                    destLabel = "Northbank";
                    return true;
                }
                if (id.Equals("redgate", StringComparison.OrdinalIgnoreCase))
                {
                    targetMetres = grainRoad.Length;
                    destLabel = "Redgate";
                    return true;
                }
                double projected = world.Layout.ProjectGrainRoad(nwx, nwz, out _, out double dist, skipDestroyedBridges: false);
                if (dist <= MaxRoadPickMetres)
                {
                    targetMetres = projected;
                    destLabel = name;
                    return true;
                }
                return false;
            }
        }

        if (targetWorldX is double wx && targetWorldZ is double wz)
        {
            double projected = world.Layout.ProjectGrainRoad(wx, wz, out _, out double dist, skipDestroyedBridges: false);
            if (dist <= MaxRoadPickMetres)
            {
                targetMetres = projected;
                destLabel = !string.IsNullOrWhiteSpace(targetLabel)
                    ? targetLabel!
                    : string.Create(CultureInfo.InvariantCulture, $"Grain road ({projected:0} m)");
                return true;
            }
            return false;
        }

        if (directionOverride is RoadDirection dir)
        {
            targetMetres = dir == RoadDirection.Forward ? grainRoad.Length : 0;
            destLabel = DestinationName(dir);
            return true;
        }

        return false;
    }

    private bool TryResolveOrigin(
        double targetMetres,
        out double fromMetres,
        out int? startPassed,
        out string originLabel,
        out RouteLeg? approachLeg,
        out string? refusal)
    {
        Road grainRoad = world.Layout.TravelGrainRoad;
        fromMetres = 0;
        startPassed = null;
        originLabel = world.CurrentPlaceName;
        approachLeg = null;
        refusal = null;

        if (world.Travel.IsActive)
        {
            if (world.Travel.IsSteppingDown)
            {
                refusal = "Wait for landing to finish.";
                return false;
            }
            OnRoad current = world.Travel.CurrentPoint!.Value;
            if (current.Road.Name == ChaosMap.TravelGrainRoadName)
            {
                fromMetres = current.Metres;
                startPassed = current.Passed;
                originLabel = world.Layout.DescribeBankAt(fromMetres, world.Travel.Held?.By);
                return true;
            }
            if (world.Layout.TryParseApproachRoad(current.Road.Name, out _, out double joinMetres))
            {
                fromMetres = joinMetres;
                double remainingApproach = current.Road.Length - current.Metres;
                if (remainingApproach > ApproachLegMinMetres)
                    approachLeg = new RouteLeg(current.Road, current.Metres, current.Road.Length, RoadDirection.Forward);
                originLabel = world.Layout.DescribeBankAt(joinMetres);
                return true;
            }
            refusal = "Not on the grain road.";
            return false;
        }

        if (!world.IsOnValley)
        {
            refusal = "Leave the Watchhouse and walk to the grain road first.";
            return false;
        }

        Vector3 playerValley = world.PlayerValleyWorldFeet();
        double rawJoinAlong = world.Layout.ProjectGrainRoad(playerValley.X, playerValley.Z, out Vector3 rawJoinValley, out double rawDist, skipDestroyedBridges: true);

        if (rawDist > MaxRoadJoinMetres)
        {
            // Keep signpost-side departures working when standing at a town signpost that sits outside the 6 m road band (e.g. Redgate's NorthbankPost).
            string place = world.PlayerSpot.Place;
            if (place == ChaosMap.Redgate && IsNearSignpost(playerValley, world.Layout.NorthbankPost.At))
            {
                fromMetres = grainRoad.Length;
                originLabel = "Redgate";
                return true;
            }
            if (place == ChaosMap.Northbank && IsNearSignpost(playerValley, world.Layout.RedgatePost.At))
            {
                fromMetres = 0;
                originLabel = "Northbank";
                return true;
            }
            fromMetres = rawJoinAlong;
            originLabel = world.Layout.DescribeBankAt(rawJoinAlong);
            refusal = "Walk to the grain road first.";
            return false;
        }

        double effectiveJoin = world.Layout.PreserveObstacleApproachSide(rawJoinAlong, targetMetres);
        Vector3 effectiveJoinValley = effectiveJoin == rawJoinAlong ? rawJoinValley : grainRoad.At(effectiveJoin).Feet;
        double approachDist = double.Hypot(playerValley.X - effectiveJoinValley.X, playerValley.Z - effectiveJoinValley.Z);
        fromMetres = effectiveJoin;
        originLabel = world.Layout.DescribeBankAt(effectiveJoin);

        if (CheckApproachObstruction(playerValley, effectiveJoinValley, approachDist) is string blockedWhy)
        {
            refusal = blockedWhy;
            return false;
        }

        if (approachDist > ApproachLegMinMetres)
        {
            Road approach = world.Layout.BuildApproachRoad(playerValley, effectiveJoin);
            approachLeg = new RouteLeg(approach, 0, approach.Length, RoadDirection.Forward);
        }
        return true;
    }

    private bool IsNearSignpost(Vector3 playerValley, in Spot signpostSpot)
    {
        Vector3 postValley = world.Atlas.In(ChaosMap.Valley, signpostSpot).Feet;
        return double.Hypot(playerValley.X - postValley.X, playerValley.Z - postValley.Z) <= 3.0;
    }

    /// <summary>
    /// Verifies that no water, crater, sheer drop, solid wall, rock, building, or shut gate lies between
    /// the player's standing spot and the grain-road join point.
    /// </summary>
    private string? CheckApproachObstruction(Vector3 playerValley, Vector3 joinValley, double dist)
    {
        int steps = Math.Max(2, (int)Math.Ceiling(dist / 0.5));
        double prevY = world.Land.ColumnAt(playerValley.X, playerValley.Z).SurfaceY;
        for (int i = 0; i <= steps; i++)
        {
            double frac = (double)i / steps;
            double sx = playerValley.X + (joinValley.X - playerValley.X) * frac;
            double sz = playerValley.Z + (joinValley.Z - playerValley.Z) * frac;
            ChaosColumn col = world.Land.ColumnAt(sx, sz);
            if (col.IsUnderWater)
                return "Water stands between you and the grain road — walk to a dry stretch first.";
            if (world.Land.IsRoadCratered(sx, sz, col.SurfaceY))
                return "A crater stands between you and the grain road — walk to a clear stretch first.";
            if (i > 0 && Math.Abs(col.SurfaceY - prevY) > 1.6)
                return "Steep ground stands between you and the grain road — walk onto the road first.";
            prevY = col.SurfaceY;
        }

        if (dist > 0.05 && world.Roster.PresenceOf(world.Player) == Presence.Awake)
        {
            Vector3 playerScene = world.PlayerSceneFeet;
            Vector3 joinScene = world.Roster.InScene(ChaosMap.Valley, joinValley);
            if (world.Walk.Walled(ChaosPeople.PersonSize, playerScene, joinScene))
                return "Something solid stands between you and the grain road — walk around to the road first.";
        }
        return null;
    }

    /// <summary>Next world clock moment at which a moving road trip reaches a blasted road crater in its direction of travel.</summary>
    internal double? NextCraterHitAt
    {
        get
        {
            if (!world.Land.HasVoxelEdits || world.Clock.StoppedBy is not null) return null;
            RoadTravel travel = world.Travel;
            if (!travel.IsActive || travel.Phase != TravelPhase.Moving || travel.Course is not RoadCourse course) return null;
            if (course.Road.Name != ChaosMap.TravelGrainRoadName) return null;
            if (!(course.Speed > 0)) return null;
            if (FindNextCraterStop(course, course.At(world.Clock.Now)) is not double stopAt) return null;

            double delta = course.Direction == RoadDirection.Forward
                ? stopAt - course.Metres
                : course.Metres - stopAt;
            if (delta <= 0) return Math.Max(course.Since, world.Clock.Now);
            return Math.Max(course.Since, Math.Round(course.Since + delta / course.Speed, RoadCourse.TimeDigits));
        }
    }

    /// <summary>Interrupts a moving road trip cleanly at the exact crater edge discovered on approach.</summary>
    internal void HandleCraterAt(double moment)
    {
        if (!world.Land.HasVoxelEdits) return;
        RoadTravel travel = world.Travel;
        if (!travel.IsActive || travel.Phase != TravelPhase.Moving || travel.Course is not RoadCourse course) return;
        if (course.Road.Name != ChaosMap.TravelGrainRoadName) return;

        double cur = course.At(moment);
        double probe = course.Direction == RoadDirection.Forward
            ? Math.Max(0, cur - 0.05)
            : Math.Min(course.Road.Length, cur + 0.05);
        if (FindNextCraterStop(course, probe) is not double stopAt) return;
        if (Math.Abs(stopAt - cur) > 0.05) return;

        const string why = "The road ahead is broken by a crater.";
        LastEvent = "Stopped before a road crater. Stand here, wait, or turn back.";
        world.LastNotice = LastEvent;
        world.Clock.Interrupt("crater", why);
    }

    internal static string OriginName(RoadDirection direction) =>
        direction == RoadDirection.Forward ? "Northbank" : "Redgate";

    internal static string DestinationName(RoadDirection direction) =>
        direction == RoadDirection.Forward ? "Redgate" : "Northbank";

    internal static string DescribeGateBlock(string gateName)
    {
        if (gateName == ChaosMap.WestGateOutsideId)
            return "Stopped outside Redgate's shut West Gate. Wait for it to open, stand here, or turn back.";
        if (gateName == ChaosMap.WestGateInsideId)
            return "Stopped inside Redgate's shut West Gate. Wait for it to open, stand here, or turn back.";
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gateName, out int bridgeIndex, out bool isNorthApproach))
        {
            string side = isNorthApproach ? "Northbank" : "Redgate";
            return $"Stopped on the {side} dry approach before broken Bridge #{bridgeIndex}. Wait, stand here, or turn back.";
        }
        return $"Stopped at {gateName}.";
    }

    internal static string FormatDuration(double worldSeconds)
    {
        double clamped = Math.Max(0, worldSeconds);
        TimeSpan ts = TimeSpan.FromSeconds(clamped);
        if (ts.TotalHours >= 1)
            return FormattableString.Invariant($"{(int)ts.TotalHours}h {ts.Minutes:D2}m {ts.Seconds:D2}s");
        if (ts.TotalMinutes >= 1)
            return FormattableString.Invariant($"{ts.Minutes}m {ts.Seconds:D2}s");
        return FormattableString.Invariant($"{clamped:0.#}s");
    }

    /// <summary>Builds the single authoritative travel summary rendered by both the road strip and the relief map.</summary>
    internal TravelViewSummary? ReadSummary(string clockText, string weatherName, string noticeText)
    {
        RoadTravel travel = world.Travel;
        if (!travel.IsActive || travel.Course is not RoadCourse course) return null;

        Road grainRoad = world.Layout.TravelGrainRoad;
        double length = grainRoad.Length;
        double roadMetres;
        double targetMetres;
        RoadDirection displayDir;

        if (course.Road.Name == ChaosMap.TravelGrainRoadName)
        {
            roadMetres = travel.Metres!.Value;
            targetMetres = course.Destination;
            displayDir = course.Direction;
        }
        else if (world.Layout.TryParseApproachRoad(course.Road.Name, out _, out double joinMetres))
        {
            roadMetres = joinMetres;
            IReadOnlyList<RouteLeg> remLegs = travel.RemainingLegs;
            if (remLegs.Count > 1 && remLegs[^1].Road.Name == ChaosMap.TravelGrainRoadName)
            {
                targetMetres = remLegs[^1].ToMetres;
                displayDir = remLegs[^1].Direction;
            }
            else
            {
                targetMetres = joinMetres;
                displayDir = RoadDirection.Forward;
            }
        }
        else
        {
            roadMetres = travel.Metres!.Value;
            targetMetres = course.Destination;
            displayDir = course.Direction;
        }

        double remaining = RemainingTripMetres(travel);
        double speed = world.Layout.TravelSpeedAt(world.Clock.Pace);
        double expectedRemaining = speed > 0 ? Math.Round(remaining / speed, RoadCourse.TimeDigits) : 0;
        double elapsedSeconds = travel.Elapsed;
        double elapsedDistance = travel.Distance;

        double fraction = length > 0 ? Math.Clamp(roadMetres / length, 0, 1) : 0;
        double targetFraction = length > 0 ? Math.Clamp(targetMetres / length, 0, 1) : 0;

        string origin = OriginName(displayDir);
        string dest = travel.Destination ?? DestinationName(displayDir);
        string bankName = world.Layout.DescribeBankAt(roadMetres, travel.Held?.By);

        MeetingOffer? offer = world.Meetings.Offer;
        bool hasOffer = offer is not null;

        string phaseLabel = travel.IsSteppingDown ? "Stepping down…"
            : hasOffer ? "Convoy ahead"
            : travel.Phase switch
            {
                TravelPhase.Moving => "Travelling",
                TravelPhase.Paused => "Paused",
                TravelPhase.Waiting => "Waiting in place",
                TravelPhase.Blocked => "Blocked ahead",
                TravelPhase.Arrived => $"Arrived at {dest}",
                _ => travel.Phase.ToString(),
            };

        string stopText = travel.IsSteppingDown
            ? "Loading ground and colliders — world time held."
            : hasOffer && world.Meetings.LastFailure is { Arrived: false } meetFailed
                ? (meetFailed.How == TripOutcome.NoRoom ? "No clear room for both you and the convoy here — retry, wait, or pass." : meetFailed.Why ?? $"Could not meet ({meetFailed.How}).")
                : hasOffer
                    ? offer!.Why
                    : travel.LastLanding is { Arrived: false } failed
                        ? (failed.How == TripOutcome.NoRoom ? "No clear room to stand here — retry, wait, or turn back." : failed.Why ?? $"Landing failed ({failed.How}).")
                        : travel.Held is { } held
                            ? DescribeGateBlock(held.By)
                            : travel.Pending is { } pending
                                ? pending.Why
                                : noticeText;

        string distanceText = string.Create(CultureInfo.InvariantCulture,
            $"{elapsedDistance:0} m travelled · {remaining:0} m to {dest} (metre {roadMetres:0} / {length:0} m)");
        string elapsedText = string.Create(CultureInfo.InvariantCulture,
            $"Elapsed {FormatDuration(elapsedSeconds)} · {elapsedDistance:0} m");
        string remainingText = travel.HasArrived
            ? $"Arrived at {dest}"
            : string.Create(CultureInfo.InvariantCulture,
                $"Remaining {remaining:0} m · ~{FormatDuration(expectedRemaining)}");
        string speedText = string.Create(CultureInfo.InvariantCulture,
            $"{travel.Playback:0.#}×");

        return new TravelViewSummary(
            Route: $"{origin} → {dest}",
            Origin: origin,
            Destination: dest,
            Direction: displayDir,
            Phase: travel.IsSteppingDown ? "loading" : travel.Phase.ToString().ToLowerInvariant(),
            PhaseLabel: phaseLabel,
            ClockText: clockText,
            ClockNow: world.Clock.Now,
            ClockPace: world.Clock.Pace,
            WeatherName: weatherName,
            PlaceName: world.CurrentPlaceName,
            BankName: bankName,
            ConvoyLine: world.PlayConvoyLine,
            PackGrain: world.PlayerGrain,
            FacingYawDegrees: world.PlayerYawDegrees,
            Metres: roadMetres,
            TargetMetres: targetMetres,
            Length: length,
            Fraction: fraction,
            TargetFraction: targetFraction,
            ElapsedSeconds: elapsedSeconds,
            ElapsedDistanceMetres: elapsedDistance,
            RemainingMetres: remaining,
            ExpectedRemainingSeconds: expectedRemaining,
            DistanceText: distanceText,
            ElapsedText: elapsedText,
            RemainingText: remainingText,
            Playback: travel.Playback,
            SpeedText: speedText,
            CanResume: !travel.IsSteppingDown && !travel.HasArrived && travel.Phase != TravelPhase.Moving,
            CanHalt: !travel.IsSteppingDown && travel.Phase is TravelPhase.Moving or TravelPhase.Waiting,
            CanWait: !travel.IsSteppingDown && travel.Phase != TravelPhase.Waiting,
            CanReverse: !travel.IsSteppingDown,
            CanStepDown: !travel.IsSteppingDown && offer?.Forced != true,
            Arrived: travel.HasArrived,
            Blocked: travel.Phase == TravelPhase.Blocked || travel.Pending?.By == "crater",
            SteppingDown: travel.IsSteppingDown,
            HasMeetingOffer: hasOffer,
            MeetingPrompt: offer?.Why,
            CanMeet: hasOffer && !travel.IsSteppingDown,
            CanPass: hasOffer && !offer!.Forced && !travel.IsSteppingDown,
            StatusText: stopText);
    }

    internal static double RemainingTripMetres(RoadTravel travel)
    {
        if (!travel.IsActive || travel.Course is not RoadCourse course) return 0;
        double here = travel.Metres!.Value;
        double total = Math.Abs(course.Destination - here);
        IReadOnlyList<RouteLeg> rem = travel.RemainingLegs;
        for (int i = 1; i < rem.Count; i++)
            total += rem[i].Distance;
        return total;
    }

    internal string DescribeTravelStatus()
    {
        RoadTravel travel = world.Travel;
        if (!travel.IsActive)
            return FormattableString.Invariant(
                $"active=false place=\"{world.CurrentPlaceName}\" clock={world.Clock.Now:0.###} pace={world.Clock.Pace:0.###} packGrain={world.PlayerGrain} arrivals={ArrivalsCount} steppedDown={SteppedDownCount}");

        RoadCourse course = travel.Course!.Value;
        double metres = travel.Metres!.Value;
        double remaining = RemainingTripMetres(travel);
        Spot where = world.PlayerSpot;
        Vector3 valley = world.PlayerValleyWorldFeet();
        string heldBy = travel.Held?.By ?? "none";
        string pendingBy = travel.Pending?.By ?? "none";
        string lastLand = travel.LastLanding?.How.ToString() ?? "none";
        string dest = travel.Destination ?? DestinationName(course.Direction);
        double roadMetres = course.Road.Name == ChaosMap.TravelGrainRoadName
            ? metres
            : world.Layout.TryParseApproachRoad(course.Road.Name, out _, out double jm) ? jm : metres;
        string bank = world.Layout.DescribeBankAt(roadMetres, travel.Held?.By);

        return FormattableString.Invariant(
            $"active=true phase={travel.Phase} dir={course.Direction} route=\"{OriginName(course.Direction)}->{dest}\" ")
            + FormattableString.Invariant(
            $"metres={roadMetres:0.###}/{world.Layout.TravelGrainRoad.Length:0.###} target={course.Destination:0.###} remaining={remaining:0.###} elapsed={travel.Elapsed:0.###} dist={travel.Distance:0.###} ")
            + FormattableString.Invariant(
            $"clock={world.Clock.Now:0.###} pace={world.Clock.Pace:0.###} playback={travel.Playback:0.###} ")
            + FormattableString.Invariant(
            $"held={heldBy} pending={pendingBy} meeting={world.Meetings.Phase.ToString().ToLowerInvariant()} arrived={travel.HasArrived} steppingDown={travel.IsSteppingDown} lastLanding={lastLand} ")
            + FormattableString.Invariant(
            $"place=\"{where.Place}\" bank=\"{bank}\" pos=({valley.X:0.0},{valley.Y:0.0},{valley.Z:0.0}) yaw={world.PlayerYawDegrees:0.0} packGrain={world.PlayerGrain} wagon=\"{world.Convoy.StatusSummary}\"");
    }

    private double? FindNextCraterStop(in RoadCourse course, double fromAlong)
    {
        EnsureCraterIntervals(course.Road);
        if (craterIntervals.Count == 0) return null;

        double nextStop = course.NextStop;
        if (course.Direction == RoadDirection.Forward)
        {
            for (int i = 0; i < craterIntervals.Count; i++)
            {
                (double start, double end) = craterIntervals[i];
                if (fromAlong > start && fromAlong < end && IsCraterAt(course.Road, fromAlong))
                    return fromAlong;
                if (start >= fromAlong - EdgeTolerance && start <= nextStop)
                    return Math.Max(fromAlong, start);
            }
            return null;
        }

        for (int i = craterIntervals.Count - 1; i >= 0; i--)
        {
            (double start, double end) = craterIntervals[i];
            if (fromAlong > start && fromAlong < end && IsCraterAt(course.Road, fromAlong))
                return fromAlong;
            if (end <= fromAlong + EdgeTolerance && end >= nextStop)
                return Math.Min(fromAlong, end);
        }
        return null;
    }

    private bool IsCraterAt(Road road, double along)
    {
        Spot spot = road.At(Math.Clamp(along, 0, road.Length));
        return world.Land.IsRoadCratered(spot.Feet.X, spot.Feet.Z, spot.Feet.Y);
    }

    private void EnsureCraterIntervals(Road road)
    {
        long version = world.Land.EditVersion;
        if (craterCacheVersion == version) return;
        craterCacheVersion = version;
        craterIntervals.Clear();
        if (!world.Land.HasVoxelEdits) return;

        bool inside = false;
        double startEdge = 0;
        double len = road.Length;
        for (double d = 0; d <= len; d += CoarseCraterStep)
        {
            Spot s = road.At(d);
            bool hit = world.Land.HasEditsInArea(s.Feet.X - 1.0, s.Feet.X + 1.0, s.Feet.Z - 1.0, s.Feet.Z + 1.0)
                && world.Land.IsRoadCratered(s.Feet.X, s.Feet.Z, s.Feet.Y);

            if (hit && !inside)
            {
                double clear = Math.Max(0, d - CoarseCraterStep);
                double blocked = d;
                if (IsCraterAt(road, clear))
                {
                    startEdge = clear;
                }
                else
                {
                    while (blocked - clear > Hair)
                    {
                        double mid = 0.5 * (clear + blocked);
                        if (IsCraterAt(road, mid)) blocked = mid;
                        else clear = mid;
                    }
                    startEdge = clear;
                }
                inside = true;
            }
            else if (!hit && inside)
            {
                double blocked = Math.Max(0, d - CoarseCraterStep);
                double clear = d;
                while (clear - blocked > Hair)
                {
                    double mid = 0.5 * (blocked + clear);
                    if (IsCraterAt(road, mid)) blocked = mid;
                    else clear = mid;
                }
                craterIntervals.Add((startEdge, clear));
                inside = false;
            }
        }
        if (inside)
            craterIntervals.Add((startEdge, len));
    }
}

/// <summary>Typed UI bridge for the in-transit road progress strip (<c>ui/travel.ts</c>).</summary>
internal sealed class ChaosTravelUi
{
    internal static UiIntent Intent { get; } = new("chaos.travel", "chaos.travel.v1");

    internal bool TryHandle(ChaosWorld world, in ProductInputEvent ev, out bool openMapRequested)
    {
        openMapRequested = false;
        if (!Intent.TryRead(ev, TravelUiJson.Default.TravelUiRequest, out TravelUiRequest? req))
            return false;
        if (!world.Travel.IsActive) return true;

        RoadTravel travel = world.Travel;
        if (travel.IsSteppingDown && req.Act != "cancel-landing") return true;

        switch (req.Act)
        {
            case "map":
                openMapRequested = true;
                return true;
            case "halt":
                if (travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                    travel.Halt("Paused on the road.");
                return true;
            case "resume":
                if (travel.HasArrived) return true;
                travel.Resume();
                return true;
            case "wait":
                double? duration = req.Seconds is double secs && secs > 0
                    ? secs * world.Clock.Pace
                    : null;
                travel.Wait(duration);
                return true;
            case "reverse":
                bool autoResume = travel.Phase is TravelPhase.Moving or TravelPhase.Blocked or TravelPhase.Arrived;
                travel.Reverse(resume: autoResume);
                return true;
            case "speed":
                if (req.Playback is double pb && double.IsFinite(pb) && pb >= 0)
                    travel.Playback = Math.Clamp(pb, 0, 240);
                return true;
            case "meet":
                if (world.Meetings.Offer is not null)
                    world.Meetings.Meet();
                return true;
            case "pass":
                if (world.Meetings.Pass() && !travel.HasArrived && travel.Phase == TravelPhase.Paused)
                    travel.Resume();
                return true;
            case "step-down":
                travel.StepDown();
                return true;
            default:
                return true;
        }
    }

    internal static uint WriteSummary(UiValueBuilder values, TravelViewSummary s, string controlsLine) =>
        values.Object(
            ("route", values.String(s.Route)),
            ("origin", values.String(s.Origin)),
            ("destination", values.String(s.Destination)),
            ("direction", values.String(s.Direction == RoadDirection.Forward ? "forward" : "backward")),
            ("phase", values.String(s.Phase)),
            ("phaseLabel", values.String(s.PhaseLabel)),
            ("clock", values.String(s.ClockText)),
            ("clockNow", values.Number(Math.Round(s.ClockNow, 3))),
            ("clockPace", values.Number(s.ClockPace)),
            ("weather", values.String(s.WeatherName)),
            ("place", values.String(s.PlaceName)),
            ("bank", values.String(s.BankName)),
            ("convoy", values.String(s.ConvoyLine)),
            ("packGrain", values.Number(s.PackGrain)),
            ("facingYaw", values.Number(Math.Round(s.FacingYawDegrees, 1))),
            ("metres", values.Number(Math.Round(s.Metres, 3))),
            ("targetMetres", values.Number(Math.Round(s.TargetMetres, 3))),
            ("length", values.Number(Math.Round(s.Length, 3))),
            ("fraction", values.Number(s.Fraction)),
            ("targetFraction", values.Number(s.TargetFraction)),
            ("elapsedSeconds", values.Number(Math.Round(s.ElapsedSeconds, 3))),
            ("elapsedDistance", values.Number(Math.Round(s.ElapsedDistanceMetres, 2))),
            ("remainingMetres", values.Number(Math.Round(s.RemainingMetres, 2))),
            ("expectedRemaining", values.Number(Math.Round(s.ExpectedRemainingSeconds, 3))),
            ("distanceText", values.String(s.DistanceText)),
            ("elapsedText", values.String(s.ElapsedText)),
            ("remainingText", values.String(s.RemainingText)),
            ("playback", values.Number(s.Playback)),
            ("speedText", values.String(s.SpeedText)),
            ("canResume", values.Boolean(s.CanResume)),
            ("canHalt", values.Boolean(s.CanHalt)),
            ("canWait", values.Boolean(s.CanWait)),
            ("canReverse", values.Boolean(s.CanReverse)),
            ("canStepDown", values.Boolean(s.CanStepDown)),
            ("arrived", values.Boolean(s.Arrived)),
            ("blocked", values.Boolean(s.Blocked)),
            ("steppingDown", values.Boolean(s.SteppingDown)),
            ("hasMeetingOffer", values.Boolean(s.HasMeetingOffer)),
            ("meetingPrompt", s.MeetingPrompt is null ? values.Null() : values.String(s.MeetingPrompt)),
            ("canMeet", values.Boolean(s.CanMeet)),
            ("canPass", values.Boolean(s.CanPass)),
            ("status", values.String(s.StatusText)),
            ("controls", values.String(controlsLine)));

    internal uint Write(UiValueBuilder values, ChaosWorld world, string clockText, string weatherName, string noticeText)
    {
        TravelViewSummary? summary = world.TravelRules.ReadSummary(clockText, weatherName, noticeText);
        if (summary is null) return values.Null();
        string controls = summary.SteppingDown
            ? "Loading ground — world time held."
            : summary.HasMeetingOffer
                ? "Enter / E meet convoy · Space pass and go on · M relief map · W wait · R turn back · F5/F9 save/load"
                : "Space pause / resume · M relief map · W wait · R turn back · 1-4 speed · E stand here · F5/F9 save/load";
        return WriteSummary(values, summary, controls);
    }
}

internal sealed record TravelUiRequest(string Act, double? Seconds = null, double? Playback = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TravelUiRequest))]
internal sealed partial class TravelUiJson : JsonSerializerContext;
