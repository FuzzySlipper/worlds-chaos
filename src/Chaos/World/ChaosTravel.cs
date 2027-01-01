using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chaos.Land;
using Chaos.Map;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>Player travel mode on the valley map: on foot (roads and open country) or by wagon (faster on graded roads, roads-only).</summary>
internal enum ChaosTravelMode : byte
{
    Foot = 0,
    Wagon = 1,
}

/// <summary>One road bridge previously seen broken by the player (never populated before stopping there).</summary>
internal sealed record KnownBridgeBlock(int BridgeIndex, double SeenAt);

/// <summary>Serializable snapshot of road blocks the player has actually encountered and remembers.</summary>
internal sealed record KnownRoadBlocksSave(IReadOnlyList<KnownBridgeBlock>? Bridges = null, double? WestGateShutAt = null);

/// <summary>One candidate priced route option returned by <see cref="RoadNetwork.Routes"/> or <see cref="FieldNetwork.Routes"/>.</summary>
internal sealed record RoadRouteOption(
    int Index,
    string Label,
    string Summary,
    double DistanceMetres,
    double ExpectedWorldSeconds,
    bool HasKnownBlocker,
    string? KnownBlockNotice,
    IReadOnlyList<RouteLeg> Legs,
    int? StartPassed,
    Vector3[] Waypoints,
    bool IsFieldRoute = false,
    string? WeatherNote = null,
    string? CostSummary = null,
    IReadOnlyList<TravelCost>? Costs = null);

/// <summary>
/// Read-only preview of road-network and/or across-country foot routes from the player's actual position.
/// Computed through <see cref="RoadNetwork.Routes"/> / <see cref="RoadNetwork.TryPrice"/> and <see cref="FieldNetwork"/>
/// using belief-only policies (<see cref="ChaosRoutePolicy"/> / <see cref="ChaosFieldRoutePolicy"/>) so expected time
/// matches live <see cref="RoadTravel"/> without ever leaking unseen bridge breaks, craters, or hidden gate closures.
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
    int? StartPassed,
    IReadOnlyList<RoadRouteOption>? Options = null,
    int SelectedOptionIndex = 0,
    string? RouteSummary = null,
    bool IsFieldRoute = false,
    bool IsFieldPreparing = false,
    ChaosTravelMode TravelMode = ChaosTravelMode.Foot,
    string? WeatherNote = null,
    string? CostSummary = null,
    IReadOnlyList<TravelCost>? Costs = null)
{
    internal int OptionCount => Options?.Count ?? (Legs is { Count: > 0 } ? 1 : 0);

    /// <summary>
    /// Returns the index of the quickest eligible route option (minimum <see cref="RoadRouteOption.ExpectedWorldSeconds"/>
    /// among options without a known blocker, or overall when every option has a known blocker). Keeps earlier order on ties.
    /// </summary>
    internal int FastestEligibleOptionIndex()
    {
        if (Options is not { Count: > 1 } opts) return 0;
        bool anyClear = false;
        for (int i = 0; i < opts.Count; i++)
        {
            if (!opts[i].HasKnownBlocker)
            {
                anyClear = true;
                break;
            }
        }
        int bestIdx = -1;
        double bestSecs = double.PositiveInfinity;
        for (int i = 0; i < opts.Count; i++)
        {
            if (anyClear && opts[i].HasKnownBlocker) continue;
            if (opts[i].ExpectedWorldSeconds + 1e-6 < bestSecs)
            {
                bestSecs = opts[i].ExpectedWorldSeconds;
                bestIdx = i;
            }
        }
        return bestIdx >= 0 ? bestIdx : 0;
    }

    internal GrainRoadPreview WithSelectedOption(int optionIndex)
    {
        if (Options is null || Options.Count == 0) return this;
        int idx = ((optionIndex % Options.Count) + Options.Count) % Options.Count;
        RoadRouteOption opt = Options[idx];
        RouteLeg mainLeg = opt.Legs[^1];
        bool hasApproach = opt.Legs.Count > 1
            && (opt.Legs[0].Road.Name.StartsWith(ChaosValleyLayout.ApproachRoadPrefix, StringComparison.Ordinal)
                || opt.Legs[0].Road.Name.StartsWith(ChaosValleyLayout.NetworkApproachRoadPrefix, StringComparison.Ordinal));
        RoadDirection dir = hasApproach ? opt.Legs[1].Direction : opt.Legs[0].Direction;
        return this with
        {
            OnGrainRoad = !opt.IsFieldRoute,
            IsFieldRoute = opt.IsFieldRoute,
            SelectedOptionIndex = idx,
            HasKnownBlocker = opt.HasKnownBlocker,
            KnownBlockNotice = opt.KnownBlockNotice,
            Direction = dir,
            ToMetres = mainLeg.ToMetres,
            StretchMetres = opt.DistanceMetres,
            ExpectedWorldSeconds = opt.ExpectedWorldSeconds,
            Legs = opt.Legs,
            StartPassed = opt.StartPassed,
            RouteSummary = opt.Summary,
            WeatherNote = opt.WeatherNote,
            CostSummary = opt.CostSummary,
            Costs = opt.Costs,
        };
    }
}

/// <summary>
/// Single authoritative travel snapshot shared by both the compact signpost road strip (<c>ui/travel.ts</c>)
/// and the 3D relief map trip overlay (<c>ui/relief-map.ts</c>) so both views always agree identically on every field.
/// </summary>
internal sealed record TravelViewSummary(
    string Route,
    string RoadName,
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
    string StatusText,
    bool IsGrainRoadOnly = true,
    int LegIndex = 0,
    int LegCount = 1,
    string ModeLabel = "On foot",
    string CostText = "");

/// <summary>
/// Traveller-belief <see cref="IRoutePolicy"/> for road-network previews: uses only what the traveller has already
/// discovered (never reading live bridge destruction, unseen road craters, or unseen gate closures).
/// </summary>
internal sealed class ChaosRoutePolicy(
    ChaosWorld world,
    ChaosTravelRules rules,
    RoadDirection defaultDirection = RoadDirection.Forward,
    bool ignoreKnownBlocks = false,
    ChaosTravelMode? modeOverride = null) : IRoutePolicy
{
    private readonly ChaosWorld world = world;
    private readonly RoadDirection fallbackDirection = defaultDirection;
    private Road? currentRoad;
    private RoadDirection currentDirection = defaultDirection;
    private ChaosTravelMode ActiveMode => modeOverride ?? rules.TravelMode;

    public bool MayUse(RouteLeg leg, out string? whyNot)
    {
        currentRoad = leg.Road;
        currentDirection = leg.Direction;
        return rules.KnownMayUseBuiltRoadLeg(leg, ignoreKnownBlocks, out whyNot);
    }

    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
    {
        RoadDirection dir = ReferenceEquals(currentRoad, road) ? currentDirection : fallbackDirection;
        return rules.KnownMayPassBuiltRoadGate(road, gate, dir, ignoreKnownBlocks, out whyNot);
    }

    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment)
    {
        currentRoad = road;
        currentDirection = direction;
        return rules.RoadConditionAt(road, direction, along, moment, ActiveMode);
    }
}

/// <summary>
/// Traveller-belief <see cref="IFieldRoutePolicy"/> for across-country &amp; mixed road+field previews over
/// <see cref="ChaosOpenGround"/>: uses only what the traveller has already seen (remembered broken bridges and
/// known shut West Gate), never reading live bridge destruction, unseen craters, or unseen gate closures.
/// </summary>
internal sealed class ChaosFieldRoutePolicy(
    ChaosWorld world,
    ChaosTravelRules rules,
    bool ignoreKnownBlocks = false,
    bool allowRoads = true,
    ChaosTravelMode mode = ChaosTravelMode.Foot) : IFieldRoutePolicy
{
    private Road? currentRoad;
    private RoadDirection currentDirection = RoadDirection.Forward;

    public string ModeKey => mode == ChaosTravelMode.Wagon
        ? "wagon"
        : (ignoreKnownBlocks ? "foot-nominal" : "foot");
    public ulong PolicyRevision => !ignoreKnownBlocks && rules.KnownShutWestGateAt is not null ? 1UL : 0UL;

    public bool MayUseField(out string? whyNot)
    {
        if (mode == ChaosTravelMode.Wagon)
        {
            whyNot = ChaosTravelRules.WagonOffRoadRefusal;
            return false;
        }
        whyNot = null;
        return true;
    }

    public double MaxSlopeRadians => mode == ChaosTravelMode.Wagon ? 0.25 : 0.62;
    public double MaxStepUp => mode == ChaosTravelMode.Wagon ? 0.25 : 0.6;
    public double MaxDrop => mode == ChaosTravelMode.Wagon ? 0.25 : 0.6;
    public double BodyWidth => mode == ChaosTravelMode.Wagon ? 1.6 : 0.6;
    public double MaxJoinElevationDiff => 1.2;

    public bool MayUse(RouteLeg leg, out string? whyNot)
    {
        currentRoad = leg.Road;
        currentDirection = leg.Direction;
        if (!FieldRoad.IsFieldRoad(leg.Road))
        {
            if (!allowRoads)
            {
                whyNot = "direct across-country walk requested";
                return false;
            }
            return rules.KnownMayUseBuiltRoadLeg(leg, ignoreKnownBlocks, out whyNot);
        }
        whyNot = null;
        return true;
    }

    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
    {
        if (ignoreKnownBlocks)
        {
            whyNot = null;
            return true;
        }
        if (ChaosOpenGround.TryParseBridgeCrossing(gate.Name, out int bridgeIndex)
            && rules.KnownBlockedBridges.ContainsKey(bridgeIndex))
        {
            whyNot = $"Bridge #{bridgeIndex} was broken when you last saw it.";
            return false;
        }
        if (FieldRoad.TryParseAreaGate(gate.Name, out ulong areaId)
            && areaId == ChaosOpenGround.WestGateAreaId
            && rules.KnownShutWestGateAt is not null)
        {
            whyNot = "Redgate's West Gate was shut when you last saw it.";
            return false;
        }
        RoadDirection dir = ReferenceEquals(currentRoad, road) ? currentDirection : RoadDirection.Forward;
        return rules.KnownMayPassBuiltRoadGate(road, gate, dir, ignoreKnownBlocks: false, out whyNot);
    }

    public bool KnownMayCross(FieldCrossing crossing, double moment, out string? whyNot)
    {
        if (mode == ChaosTravelMode.Wagon)
        {
            whyNot = ChaosTravelRules.WagonOffRoadRefusal;
            return false;
        }
        if (!ignoreKnownBlocks
            && ChaosOpenGround.TryParseBridgeCrossing(crossing.Name, out int bridgeIndex)
            && rules.KnownBlockedBridges.ContainsKey(bridgeIndex))
        {
            whyNot = $"Bridge #{bridgeIndex} was broken when you last saw it.";
            return false;
        }
        whyNot = null;
        return true;
    }

    public bool KnowsArea(FieldArea area) =>
        !ignoreKnownBlocks && area.Id == ChaosOpenGround.WestGateAreaId && rules.KnownShutWestGateAt is not null;

    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment)
    {
        currentRoad = road;
        currentDirection = direction;
        return FieldRoad.IsFieldRoad(road)
            ? FieldRoad.ConditionAt(world.OpenGround, road, direction, along, moment, MaxJoinElevationDiff,
                (pt, a, m, nextM) => ExpectedFieldConditionAt(pt, a, m, nextM))
            : rules.RoadConditionAt(road, direction, along, moment, mode);
    }

    public TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres) =>
        rules.FieldConditionAt(point, along, moment, nextBoundaryMetres, mode);
}

/// <summary>
/// Chaos's <see cref="ITravelRules"/> for <see cref="RoadTravel"/> across <see cref="ChaosValleyLayout.TravelNetwork"/>,
/// plus dynamic road crater discovery (both ways on any road), last-seen block knowledge, multi-option route previews,
/// and shared view summaries. Never leaks unseen bridge breaks or unseen craters before the traveller approaches them.
/// </summary>
internal sealed class ChaosTravelRules(ChaosWorld world) : ITravelRules, IRangeRules, IMeetingRules
{
    internal const double MaxRoadJoinMetres = 6.0;
    internal const double MaxRoadPickMetres = 26.0;
    internal const string WagonOffRoadRefusal = "A wagon must keep to built roads and cannot cross open country — switch to On foot to leave the road.";
    private const double ApproachLegMinMetres = 0.1;
    private const double Hair = 0.001;
    private const double EdgeTolerance = 0.002;
    private const double CoarseCraterStep = 0.5;
    private const double WeatherSampleStepSeconds = 300.0;
    private const double WeatherSampleStepMetres = 256.0;

    private static readonly TravelCostRate[] FootRoadRates = [new("effort", perMetre: 1.0 / 1000.0)];
    private static readonly TravelCostRate[] FootDryFieldRates = [new("effort", perMetre: 1.45 / 1000.0)];
    private static readonly TravelCostRate[] FootRainFieldRates = [new("effort", perMetre: 2.60 / 1000.0)];
    private static readonly TravelCostRate[] FootStormFieldRates = [new("effort", perMetre: 3.40 / 1000.0)];
    private static readonly TravelCostRate[] WagonDryRoadRates = [new("effort", perMetre: 0.35 / 1000.0), new("wear", perMetre: 1.0 / 1000.0)];
    private static readonly TravelCostRate[] WagonRainRoadRates = [new("effort", perMetre: 0.35 / 1000.0), new("wear", perMetre: 1.4 / 1000.0)];
    private static readonly TravelCostRate[] WagonStormRoadRates = [new("effort", perMetre: 0.45 / 1000.0), new("wear", perMetre: 2.1 / 1000.0)];

    private readonly record struct FieldRouteCacheKey(
        long FromX10,
        long FromZ10,
        long ToX10,
        long ToZ10,
        long StartTime10,
        int Pace1000,
        int BeliefVersion,
        int WeatherRevision,
        ChaosTravelMode Mode,
        bool PreferDirectField,
        string DestLabel);

    private readonly record struct FieldRouteCacheEntry(
        FieldRouteCacheKey Key,
        RoadRouteOption? Option,
        string? Refusal);

    private const int FieldRouteCacheCapacity = 16;

    private long craterCacheVersion = -1;
    private readonly Dictionary<Road, List<(double Start, double End)>> craterIntervalsByRoad = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, double> knownBlockedBridges = [];
    private double? knownShutWestGateAt;
    private int beliefVersion;
    private ChaosTravelMode travelMode = ChaosTravelMode.Foot;
    private readonly FieldRouteCacheEntry[] fieldRouteCache = new FieldRouteCacheEntry[FieldRouteCacheCapacity];
    private int fieldRouteCacheCount;
    private int fieldRouteCacheNext;
    private int? passedConvoyId;
    private int? passedBandRun;
    private string? tripOriginLabel;
    private ChaosFieldRoutePolicy? footFieldPolicy;
    private ChaosFieldRoutePolicy? footDirectFieldPolicy;
    private ChaosFieldRoutePolicy? nominalFootFieldPolicy;
    private ChaosFieldRoutePolicy? nominalFootDirectFieldPolicy;
    private ChaosFieldRoutePolicy? wagonFieldPolicy;

    internal int BeliefVersion => beliefVersion;
    internal ChaosTravelMode TravelMode => travelMode;
    internal ChaosTravelMode NextToggleMode => travelMode == ChaosTravelMode.Foot ? ChaosTravelMode.Wagon : ChaosTravelMode.Foot;
    internal string TravelModeLabel => travelMode == ChaosTravelMode.Wagon ? "By wagon" : "On foot";
    internal bool CanSwitchTravelMode => TravelModeSwitchRefusal(NextToggleMode) is null;

    internal string? TravelModeSwitchRefusal(ChaosTravelMode mode)
    {
        if (travelMode == mode) return null;
        if (mode == ChaosTravelMode.Wagon && world.Travel.IsActive)
        {
            if (world.Travel.Course is RoadCourse c && FieldRoad.IsFieldRoad(c.Road))
                return "Bring your journey onto a built road before switching to a wagon.";
            IReadOnlyList<RouteLeg> rem = world.Travel.RemainingLegs;
            for (int i = 0; i < rem.Count; i++)
            {
                if (FieldRoad.IsFieldRoad(rem[i].Road))
                    return "Choose an all-road route before switching to a wagon.";
            }
        }
        return null;
    }

    internal bool SetTravelMode(ChaosTravelMode mode, out string? refusal)
    {
        refusal = TravelModeSwitchRefusal(mode);
        if (refusal is not null)
            return false;
        travelMode = mode;
        return true;
    }

    internal bool ToggleTravelMode(out string? refusal) =>
        SetTravelMode(NextToggleMode, out refusal);

    internal void RestoreTravelMode(ChaosTravelMode mode) =>
        travelMode = mode is ChaosTravelMode.Foot or ChaosTravelMode.Wagon ? mode : ChaosTravelMode.Foot;

    internal ChaosFieldRoutePolicy FootFieldPolicy => footFieldPolicy ??= new(world, this, ignoreKnownBlocks: false, allowRoads: true, mode: ChaosTravelMode.Foot);
    internal ChaosFieldRoutePolicy FootDirectFieldPolicy => footDirectFieldPolicy ??= new(world, this, ignoreKnownBlocks: false, allowRoads: false, mode: ChaosTravelMode.Foot);
    internal ChaosFieldRoutePolicy NominalFootFieldPolicy => nominalFootFieldPolicy ??= new(world, this, ignoreKnownBlocks: true, allowRoads: true, mode: ChaosTravelMode.Foot);
    internal ChaosFieldRoutePolicy NominalFootDirectFieldPolicy => nominalFootDirectFieldPolicy ??= new(world, this, ignoreKnownBlocks: true, allowRoads: false, mode: ChaosTravelMode.Foot);
    internal ChaosFieldRoutePolicy WagonFieldPolicy => wagonFieldPolicy ??= new(world, this, ignoreKnownBlocks: false, allowRoads: true, mode: ChaosTravelMode.Wagon);
    internal bool NeedsNominalFieldGrid => knownBlockedBridges.Count > 0 || knownShutWestGateAt is not null;

    internal bool KnownMayUseBuiltRoadLeg(RouteLeg leg, bool ignoreKnownBlocks, out string? whyNot)
    {
        if (ignoreKnownBlocks)
        {
            whyNot = null;
            return true;
        }
        double lo = Math.Min(leg.FromMetres, leg.ToMetres);
        double hi = Math.Max(leg.FromMetres, leg.ToMetres);
        if (knownBlockedBridges.Count > 0
            && world.Layout.RoadMetaByName.TryGetValue(leg.Road.Name, out ChaosRoadMeta? meta))
        {
            for (int i = 0; i < meta.Bridges.Count; i++)
            {
                ChaosRoadBridge br = meta.Bridges[i];
                if (knownBlockedBridges.ContainsKey(br.Index) && hi > br.StartAlong && lo < br.EndAlong)
                {
                    whyNot = $"Bridge #{br.Index} was broken when you last saw it.";
                    return false;
                }
            }
        }
        if (leg.Road.Name == ChaosMap.TravelGrainRoadName && knownShutWestGateAt is not null)
        {
            double gateMid = 0.5 * (world.Layout.WestGateOutsideMetres + world.Layout.WestGateInsideMetres);
            if (lo < gateMid && hi > gateMid)
            {
                whyNot = "Redgate's West Gate was shut when you last saw it.";
                return false;
            }
        }
        whyNot = null;
        return true;
    }

    internal bool KnownMayPassBuiltRoadGate(Road road, Gate gate, RoadDirection dir, bool ignoreKnownBlocks, out string? whyNot)
    {
        if (ignoreKnownBlocks)
        {
            whyNot = null;
            return true;
        }
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out bool isNorthApproach)
            && knownBlockedBridges.ContainsKey(bridgeIndex))
        {
            bool approaching = (dir == RoadDirection.Forward && isNorthApproach)
                || (dir == RoadDirection.Backward && !isNorthApproach);
            if (approaching)
            {
                whyNot = $"Bridge #{bridgeIndex} was broken when you last saw it.";
                return false;
            }
        }
        if (road.Name == ChaosMap.TravelGrainRoadName && knownShutWestGateAt is not null)
        {
            bool approaching = (gate.Name == ChaosMap.WestGateOutsideId && dir == RoadDirection.Forward)
                || (gate.Name == ChaosMap.WestGateInsideId && dir == RoadDirection.Backward);
            if (approaching)
            {
                whyNot = "Redgate's West Gate was shut when you last saw it.";
                return false;
            }
        }
        whyNot = null;
        return true;
    }

    private static double NextWeatherMoment(double moment) =>
        Math.Floor(moment / WeatherSampleStepSeconds + 1.0) * WeatherSampleStepSeconds;

    /// <summary>Graded built-road speed and costs for <paramref name="mode"/>, accounting for real weather at <paramref name="moment"/>.</summary>
    internal TravelCondition RoadConditionAt(Road road, RoadDirection direction, double along, double moment, ChaosTravelMode mode)
    {
        double baseRoad = world.Layout.TravelSpeedAt(world.Clock.Pace);
        if (mode == ChaosTravelMode.Foot)
            return new(baseRoad, rates: FootRoadRates);

        Spot spot = road.At(Math.Clamp(along, 0, road.Length));
        string weather = world.WeatherKindAt(spot.Feet.X, spot.Feet.Z, moment);
        (double factor, TravelCostRate[] rates) = weather switch
        {
            "Storm" => (0.95, WagonStormRoadRates),
            "Rain" => (1.20, WagonRainRoadRates),
            _ => (1.45, WagonDryRoadRates),
        };
        double? untilMetres = direction == RoadDirection.Forward
            ? (along + WeatherSampleStepMetres < road.Length - 1e-3 ? along + WeatherSampleStepMetres : null)
            : (along - WeatherSampleStepMetres > 1e-3 ? along - WeatherSampleStepMetres : null);
        return new(baseRoad * factor, rates: rates, until: NextWeatherMoment(moment), untilMetres: untilMetres, note: weather);
    }

    /// <summary>Open-ground speed and costs for <paramref name="mode"/>: dry fields move briskly on foot while rain/storm mud favours graded roads.</summary>
    internal TravelCondition FieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres, ChaosTravelMode mode)
    {
        double baseRoad = world.Layout.TravelSpeedAt(world.Clock.Pace);
        if (point.Kind is "road" or "bridge" or "settlement")
        {
            if (mode == ChaosTravelMode.Foot)
                return new(baseRoad, rates: FootRoadRates, untilMetres: nextBoundaryMetres);
            string wRoad = world.WeatherKindAt(point.Feet.X, point.Feet.Z, moment);
            (double wf, TravelCostRate[] wr) = wRoad switch
            {
                "Storm" => (0.95, WagonStormRoadRates),
                "Rain" => (1.20, WagonRainRoadRates),
                _ => (1.45, WagonDryRoadRates),
            };
            return new(baseRoad * wf, rates: wr, until: NextWeatherMoment(moment), untilMetres: nextBoundaryMetres, note: wRoad);
        }

        string weather = world.WeatherKindAt(point.Feet.X, point.Feet.Z, moment);
        (double factor, TravelCostRate[] rates) = weather switch
        {
            "Storm" => (0.36, FootStormFieldRates),
            "Rain" => (0.48, FootRainFieldRates),
            _ => (0.90, FootDryFieldRates),
        };
        return new(baseRoad * factor, rates: rates, until: NextWeatherMoment(moment), untilMetres: nextBoundaryMetres, note: weather);
    }

    /// <summary>Effective foot speed on the given ground kind under current weather at the player's spot.</summary>
    internal double FootSpeedOnGround(string surfaceKind, double pace, string? weatherKind = null)
    {
        double roadSpeed = world.Layout.TravelSpeedAt(pace);
        if (surfaceKind is "road" or "bridge" or "settlement") return roadSpeed;
        return weatherKind switch
        {
            "Storm" => roadSpeed * 0.36,
            "Rain" => roadSpeed * 0.48,
            _ => roadSpeed * 0.90,
        };
    }

    internal string DescribeRouteWeather(IReadOnlyList<RouteLeg> legs, double startTime, bool hasFieldLeg, ChaosTravelMode mode)
    {
        string worst = "Fine";
        int worstRank = 0;
        for (int i = 0; i < legs.Count; i++)
        {
            RouteLeg leg = legs[i];
            Spot mid = leg.Road.At(0.5 * (leg.FromMetres + leg.ToMetres));
            string kind = world.WeatherKindAt(mid.Feet.X, mid.Feet.Z, startTime);
            int rank = kind switch { "Storm" => 3, "Rain" => 2, "Mist" => 1, _ => 0 };
            if (rank > worstRank)
            {
                worstRank = rank;
                worst = kind;
            }
        }
        if (hasFieldLeg)
        {
            return worst switch
            {
                "Storm" => "Storm · sodden mud",
                "Rain" => "Rain · muddy fields",
                "Mist" => "Mist · firm ground",
                _ => "Fine · dry fields",
            };
        }
        if (mode == ChaosTravelMode.Wagon)
        {
            return worst switch
            {
                "Storm" => "Storm · heavy wagon haul",
                "Rain" => "Rain · wet road",
                "Mist" => "Mist · brisk wagon road",
                _ => "Fine · fast wagon road",
            };
        }
        return worst switch
        {
            "Storm" => "Storm · firm graded road",
            "Rain" => "Rain · firm graded road",
            "Mist" => "Mist · graded road",
            _ => "Fine · graded road",
        };
    }

    internal static string FormatCosts(IReadOnlyList<TravelCost>? costs)
    {
        if (costs is null || costs.Count == 0) return "";
        List<string> parts = new(costs.Count);
        for (int i = 0; i < costs.Count; i++)
        {
            TravelCost c = costs[i];
            if (c.Amount < 0.05) continue;
            string label = c.Kind switch
            {
                "effort" => "Effort",
                "wear" => "Wagon wear",
                _ => c.Kind,
            };
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{label} {c.Amount:0.0}"));
        }
        return string.Join(" · ", parts);
    }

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
    internal int? PassedBandRun => passedBandRun;

    internal void RestorePassedConvoy(int? saved) => passedConvoyId = saved;
    internal void RestorePassedBandRun(int? saved) => passedBandRun = saved;

    internal void SetTripOrigin(string? originLabel) => tripOriginLabel = string.IsNullOrWhiteSpace(originLabel) ? null : originLabel;

    public string MovingDoing => ChaosLiving.Travelling;
    public string WaitingDoing => "waiting-on-road";
    public string StepDownWhy => "travel-step-down";
    string IMeetingRules.StepDownWhy => "road-meeting";

    public string? RefusesToGo(bool settingOut) => settingOut ? world.ThreatUnderWay() : world.Meetings.WhyNotGo;

    public TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment)
    {
        if (FieldRoad.IsFieldRoad(road))
        {
            return FieldRoad.ConditionAt(
                world.OpenGround,
                road,
                direction,
                along,
                moment,
                FootFieldPolicy.MaxJoinElevationDiff,
                (pt, a, m, nextM) => FieldConditionAt(pt, a, m, nextM, ChaosTravelMode.Foot));
        }
        return RoadConditionAt(road, direction, along, moment, travelMode);
    }

    public bool MayPass(RoadCourse course, Gate gate, double moment)
    {
        if (gate.Name == ChaosMap.WestGateOutsideId)
        {
            bool approaching = course.Direction == RoadDirection.Forward;
            bool ok = !approaching || !world.Convoy.GateShut;
            if (approaching && ok && knownShutWestGateAt is not null) { knownShutWestGateAt = null; beliefVersion++; }
            return ok;
        }

        if (gate.Name == ChaosMap.WestGateInsideId)
        {
            bool approaching = course.Direction == RoadDirection.Backward;
            bool ok = !approaching || !world.Convoy.GateShut;
            if (approaching && ok && knownShutWestGateAt is not null) { knownShutWestGateAt = null; beliefVersion++; }
            return ok;
        }

        if (FieldRoad.TryParseAreaGate(gate.Name, out ulong areaId) && areaId == ChaosOpenGround.WestGateAreaId)
        {
            bool ok = !world.Convoy.GateShut;
            if (ok && knownShutWestGateAt is not null) { knownShutWestGateAt = null; beliefVersion++; }
            return ok;
        }

        if (ChaosOpenGround.TryParseBridgeCrossing(gate.Name, out int fieldBridgeIndex))
        {
            bool ok = !world.Land.IsBridgeDestroyed(fieldBridgeIndex);
            if (ok && knownBlockedBridges.Remove(fieldBridgeIndex)) beliefVersion++;
            return ok;
        }

        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out bool isNorthApproach))
        {
            bool approaching = (course.Direction == RoadDirection.Forward && isNorthApproach)
                || (course.Direction == RoadDirection.Backward && !isNorthApproach);
            bool ok = !approaching || !world.Land.IsBridgeDestroyed(bridgeIndex);
            if (approaching && ok && knownBlockedBridges.Remove(bridgeIndex)) beliefVersion++;
            return ok;
        }

        // Pass-through road fork landmark.
        return true;
    }

    public void LeftScene(RoadCourse course)
    {
        passedConvoyId = null;
        passedBandRun = null;
        string destination = world.Travel.Destination ?? DestinationLabelFor(course.Road, course.Direction);
        if (FieldRoad.IsFieldRoad(course.Road))
        {
            LastEvent = $"Set out across country toward {destination}.";
        }
        else
        {
            string roadName = world.Layout.RoadDisplayName(course.Road.Name).ToLowerInvariant();
            LastEvent = course.Road.Name == ChaosMap.TravelGrainRoadName
                ? $"Set out along the grain road toward {destination}."
                : $"Set out along the {roadName} toward {destination}.";
        }
        world.OnTravelLeftScene(course, LastEvent);
    }

    public void ChangedLeg(RouteLeg completed, RouteLeg next, double moment)
    {
        string nextName = world.Layout.RoadDisplayName(next.Road.Name);
        LastEvent = FieldRoad.IsFieldRoad(next.Road)
            ? "Continued across country."
            : $"Turned onto {nextName}.";
        world.LastNotice = LastEvent;
    }

    public void Blocked(RoadCourse course, Gate gate, double moment)
    {
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out _)
            || ChaosOpenGround.TryParseBridgeCrossing(gate.Name, out bridgeIndex))
        {
            knownBlockedBridges[bridgeIndex] = moment;
            beliefVersion++;
        }
        else if (gate.Name == ChaosMap.WestGateOutsideId
            || gate.Name == ChaosMap.WestGateInsideId
            || (FieldRoad.TryParseAreaGate(gate.Name, out ulong areaId) && areaId == ChaosOpenGround.WestGateAreaId))
        {
            knownShutWestGateAt = moment;
            beliefVersion++;
        }

        LastEvent = DescribeGateBlock(gate.Name);
        world.LastNotice = LastEvent;
    }

    public void Arrived(RoadCourse course, double moment)
    {
        if (world.ContinueEscortOnLegArrival(moment)) return;
        ArrivalsCount++;
        string destination = world.Travel.Destination ?? DestinationLabelFor(course.Road, course.Direction);
        LastEvent = $"Arrived at {destination}. Stand here to enter, or turn back.";
        world.LastNotice = LastEvent;
    }

    public void SteppedDown(in Spot landed)
    {
        passedConvoyId = null;
        passedBandRun = null;
        tripOriginLabel = null;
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
        // Sighting and trace watches defer weather/terrain line-of-sight and track checks to ChaosSightings.
        if (!string.Equals(watch.Kind, "contact", StringComparison.Ordinal))
            return true;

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

    public void Entered(RangeEvent entered)
    {
        if (string.Equals(entered.Kind, "contact", StringComparison.Ordinal))
            world.Meetings.ContactEntered(entered);
        else
            world.Sightings.RangeEntered(entered);
    }

    public void Exited(RangeEvent exited)
    {
        if (string.Equals(exited.Kind, "contact", StringComparison.Ordinal))
        {
            world.Meetings.ContactExited(exited);
        }
        else
        {
            world.Sightings.RangeExited(exited);
            if (string.Equals(exited.WatchId, ChaosSightings.BandSightingRangeWatchId, StringComparison.Ordinal))
                world.RoadBand.ResetEncounterWarning();
        }
    }

    // IMeetingRules

    public MeetingDecision OnContact(RangeEvent entered)
    {
        if (!string.Equals(entered.Kind, "contact", StringComparison.Ordinal))
            return MeetingDecision.Pass;

        if (string.Equals(entered.WatchId, ChaosWorld.BandContactWatchId, StringComparison.Ordinal))
            return OnRoadBandContact(entered);

        if (world.Convoy.Way is null)
            return MeetingDecision.Pass;
        if (passedConvoyId is int passed && passed == world.Grain.ActiveConvoyId)
            return MeetingDecision.Pass;

        string prompt = world.Convoy.Returning
            ? "The empty grain wagon is on the road ahead — meet it or pass?"
            : "The grain wagon is on the road ahead — meet the convoy or pass?";
        Spot? roadside = ComputeConvoyMeetingSpot(entered, world.Convoy.Way);
        return MeetingDecision.Offer(prompt, to: roadside, journey: ChaosMap.GrainWagonId);
    }

    private MeetingDecision OnRoadBandContact(RangeEvent entered)
    {
        if (!world.RoadBand.HasActiveFighters || world.RoadBand.Way is not { } bandWay)
            return MeetingDecision.Pass;

        bool ambushed = world.RoadBand.HasActiveAmbushOnPlayer();
        if (!ambushed && passedBandRun is int passed && passed == world.RoadBand.EncounterRun)
            return MeetingDecision.Pass;

        Spot? roadside = ComputeBandMeetingSpot(entered, bandWay);
        if (ambushed)
        {
            // Band spotted the player first (or closed while alert): forced ambush handover stated strictly in
            // terms the player can know right at contact.
            return MeetingDecision.MeetNow(
                "Armed riders step out across the road ahead, shouting for you to halt!",
                to: roadside,
                journey: ChaosMap.RoadBandId);
        }

        return MeetingDecision.Offer(
            "The Ridge outriders are just ahead on the road — confront them or slip past?",
            to: roadside,
            journey: ChaosMap.RoadBandId);
    }

    private Spot? ComputeBandMeetingSpot(RangeEvent entered, Journey way)
    {
        bool playerFirst = entered.First.Actor == world.Player;
        Spot playerAt = world.Atlas.In(ChaosMap.Valley, playerFirst ? entered.First.Spot : entered.Second.Spot);
        Spot bandAt = world.Atlas.In(ChaosMap.Valley, playerFirst ? entered.Second.Spot : entered.First.Spot);
        double along = way.At(entered.At);
        Spot roadSpot = world.Atlas.In(ChaosMap.Valley, way.SpotAt(along));
        Vector3 fromBand = (playerAt.Feet - bandAt.Feet) with { Y = 0 };
        Vector3 dir = fromBand.LengthSquared() >= 1e-4f ? Vector3.Normalize(fromBand) : Facing.Forward(roadSpot.Yaw);
        Vector3 right = new(-dir.Z, 0f, dir.X);

        ReadOnlySpan<(double Forward, double Lateral)> tries =
        [
            (6.5, 0.0), (6.5, 2.0), (6.5, -2.0), (8.0, 0.0), (5.0, 2.2), (5.0, -2.2), (9.5, 2.0), (9.5, -2.0)
        ];
        for (int i = 0; i < tries.Length; i++)
        {
            double cx = bandAt.Feet.X + dir.X * tries[i].Forward + right.X * tries[i].Lateral;
            double cz = bandAt.Feet.Z + dir.Z * tries[i].Forward + right.Z * tries[i].Lateral;
            ChaosColumn col = world.Land.ColumnAt(cx, cz);
            if (col.IsUnderWater || (col.WaterKind != ChaosWaterKind.None && col.StandY <= col.WaterY + 0.15))
                continue;
            if (!IsDryGentleShoulder(cx, cz, col.StandY, out _))
                continue;
            Vector3 candFeet = new((float)cx, (float)col.StandY, (float)cz);
            Vector3 toBand = (bandAt.Feet - candFeet) with { Y = 0 };
            float yaw = toBand.LengthSquared() >= 1e-4f ? Facing.Yaw(toBand) : Facing.Yaw(-dir);
            Spot cand = new(ChaosMap.Valley, candFeet, yaw);
            if (world.LoadedGround.InABox(cand)) continue;
            return cand;
        }
        return null;
    }

    /// <summary>
    /// Chooses a dry roadside vantage 4–6 m ahead of the wagon (or beside the road on the player's approach side
    /// when overtaking from behind), laterally clear of Tomas and the wagon's lane so the convoy rolls smoothly past,
    /// and turned to face the approaching wagon.
    /// </summary>
    private Spot? ComputeConvoyMeetingSpot(RangeEvent entered, Journey way)
    {
        bool playerFirst = entered.First.Actor == world.Player;
        Spot playerAt = world.Atlas.In(ChaosMap.Valley, playerFirst ? entered.First.Spot : entered.Second.Spot);
        Spot otherAt = world.Atlas.In(ChaosMap.Valley, playerFirst ? entered.Second.Spot : entered.First.Spot);

        double driverAlong = way.At(entered.At);
        double wagonAlong = Math.Max(0.0, driverAlong - ChaosConvoy.Trace);
        Spot driverSpot = world.Atlas.In(ChaosMap.Valley, way.SpotAt(driverAlong));
        Spot wagonSpot = world.Atlas.In(ChaosMap.Valley, way.SpotAt(wagonAlong));

        Spot aheadRef = world.Atlas.In(ChaosMap.Valley, way.SpotAt(Math.Min(way.Road.Length, driverAlong + 1.0)));
        Vector3 travelFwd = (aheadRef.Feet - driverSpot.Feet) with { Y = 0 };
        travelFwd = travelFwd.LengthSquared() >= 1e-4f
            ? Vector3.Normalize(travelFwd)
            : Facing.Forward(driverSpot.Yaw);

        Vector3 fromOther = (playerAt.Feet - otherAt.Feet) with { Y = 0 };
        Vector3 approachDir = fromOther.LengthSquared() >= 1e-4f
            ? Vector3.Normalize(fromOther)
            : -Facing.Forward(playerAt.Yaw);
        bool approachingAhead = Vector3.Dot(approachDir, travelFwd) >= -0.1f;

        // Head-on (primary robbery path): 4–6 m ahead of the wagon (~2.1–4.1 m ahead of Tomas).
        // Overtaking from behind: beside the road on the player's trailing approach side so they never warp ahead.
        ReadOnlySpan<double> alongOffsets = approachingAhead
            ? [5.0, 4.5, 5.5, 4.0, 6.0]
            : [-4.5, -4.0, -5.0, -3.5, -5.5];
        ReadOnlySpan<double> lateralDistances = [2.2, 2.5, 1.9, 2.8, 3.1];
        ReadOnlySpan<int> sides = [1, -1];

        Spot? best = null;
        double bestScore = double.PositiveInfinity;

        for (int a = 0; a < alongOffsets.Length; a++)
        {
            double offset = alongOffsets[a];
            double candAlong = Math.Clamp(wagonAlong + offset, 1.0, Math.Max(1.0, way.Road.Length - 1.0));
            Spot roadSpot = world.Atlas.In(ChaosMap.Valley, way.SpotAt(candAlong));
            Spot tanPrev = world.Atlas.In(ChaosMap.Valley, way.SpotAt(Math.Max(0.0, candAlong - 0.5)));
            Spot tanNext = world.Atlas.In(ChaosMap.Valley, way.SpotAt(Math.Min(way.Road.Length, candAlong + 0.5)));
            Vector3 roadFwd = (tanNext.Feet - tanPrev.Feet) with { Y = 0 };
            roadFwd = roadFwd.LengthSquared() >= 1e-4f ? Vector3.Normalize(roadFwd) : travelFwd;
            Vector3 roadRight = new(-roadFwd.Z, 0f, roadFwd.X);

            for (int l = 0; l < lateralDistances.Length; l++)
            {
                double lateral = lateralDistances[l];
                for (int s = 0; s < sides.Length; s++)
                {
                    int side = sides[s];
                    double cx = roadSpot.Feet.X + roadRight.X * side * lateral;
                    double cz = roadSpot.Feet.Z + roadRight.Z * side * lateral;

                    ChaosColumn col = world.Land.ColumnAt(cx, cz);
                    if (col.IsUnderWater || (col.WaterKind != ChaosWaterKind.None && col.StandY <= col.WaterY + 0.15))
                        continue;

                    double dy = Math.Abs(col.StandY - roadSpot.Feet.Y);
                    if (dy > 1.35) continue;

                    // Require dry, reasonably gentle footing within a body margin around the standing spot.
                    if (!IsDryGentleShoulder(cx, cz, col.StandY, out double maxSlope))
                        continue;

                    Vector3 candFeet = new((float)cx, (float)col.StandY, (float)cz);
                    Vector3 toWagon = (wagonSpot.Feet - candFeet) with { Y = 0 };
                    float yaw = toWagon.LengthSquared() >= 1e-4f ? Facing.Yaw(toWagon) : Facing.Yaw(-travelFwd);
                    Spot cand = new(ChaosMap.Valley, candFeet, yaw);

                    if (Vector3.Dot((candFeet - otherAt.Feet) with { Y = 0 }, approachDir) < 1.55f)
                        continue;
                    if (world.LoadedGround.InABox(cand))
                        continue;
                    if (!world.Convoy.ClearOfComingWagon(cand, ChaosPeople.PersonSize.Radius, entered.At))
                        continue;

                    // Strongly prefer the dry side of the road when one shoulder runs along water.
                    double waterPenalty = 0.0;
                    double outer1X = roadSpot.Feet.X + roadRight.X * side * (lateral + 1.5);
                    double outer1Z = roadSpot.Feet.Z + roadRight.Z * side * (lateral + 1.5);
                    if (world.Land.ColumnAt(outer1X, outer1Z).IsUnderWater) waterPenalty += 12.0;
                    double outer2X = roadSpot.Feet.X + roadRight.X * side * (lateral + 3.5);
                    double outer2Z = roadSpot.Feet.Z + roadRight.Z * side * (lateral + 3.5);
                    if (world.Land.ColumnAt(outer2X, outer2Z).IsUnderWater) waterPenalty += 5.0;

                    double idealAlong = approachingAhead ? 5.0 : -4.5;
                    double score = waterPenalty
                        + dy * 1.6
                        + maxSlope * 2.2
                        + Math.Abs(offset - idealAlong) * 0.30
                        + Math.Abs(lateral - 2.25) * 0.45;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = cand;
                    }
                }
            }
        }
        return best;
    }

    private bool IsDryGentleShoulder(double x, double z, double centerY, out double maxSlope)
    {
        const double probe = 0.65;
        maxSlope = 0.0;
        ReadOnlySpan<(double Dx, double Dz)> offsets = [(probe, 0), (-probe, 0), (0, probe), (0, -probe)];
        for (int i = 0; i < offsets.Length; i++)
        {
            ChaosColumn c = world.Land.ColumnAt(x + offsets[i].Dx, z + offsets[i].Dz);
            if (c.IsUnderWater || (c.WaterKind != ChaosWaterKind.None && c.StandY <= c.WaterY + 0.1))
                return false;
            double slope = Math.Abs(c.StandY - centerY) / probe;
            if (slope > 0.65) return false;
            if (slope > maxSlope) maxSlope = slope;
        }
        return true;
    }

    public void Offered(MeetingOffer offer)
    {
        LastEvent = offer.Why;
        world.LastNotice = offer.Why;
    }

    public void Passed(MeetingOffer offer)
    {
        if (string.Equals(offer.Journey, ChaosMap.RoadBandId, StringComparison.Ordinal))
        {
            passedBandRun = world.RoadBand.EncounterRun;
            LastEvent = "Slipped past the Ridge outriders on the road.";
            world.LastNotice = LastEvent;
            return;
        }
        passedConvoyId = world.Grain.ActiveConvoyId;
        LastEvent = "Passed the grain wagon on the road.";
        world.LastNotice = LastEvent;
    }

    public void Met(MeetingOffer offer, in Spot landed)
    {
        passedConvoyId = null;
        passedBandRun = null;
        tripOriginLabel = null;
        if (string.Equals(offer.Journey, ChaosMap.RoadBandId, StringComparison.Ordinal))
        {
            LastEvent = offer.Forced
                ? "Ambush on the road — the Ridge outriders bar the way!"
                : "Stepped down to face the Ridge outriders.";
            world.LastNotice = LastEvent;
            if (offer.Forced || world.RoadBand.HasActiveAmbushOnPlayer())
                world.RoadBand.EngageAmbushInPlay(world.Clock.Now, announce: true);
            return;
        }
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
        beliefVersion++;
        if (saved?.Bridges is null) return;
        for (int i = 0; i < saved.Bridges.Count; i++)
            knownBlockedBridges[saved.Bridges[i].BridgeIndex] = saved.Bridges[i].SeenAt;
    }

    /// <summary>
    /// Plans and prices road-network routes and (when <paramref name="allowField"/> is true) direct across-country foot
    /// routes from the player's actual position to any named place, outpost, road stop, or open-country coordinate.
    /// Uses belief-only policies (<see cref="ChaosRoutePolicy"/> and <see cref="ChaosFieldRoutePolicy"/>) so expected
    /// time matches live <see cref="RoadTravel"/> without ever moving the player, advancing the clock, or leaking unseen
    /// bridge breaks, craters, or shut gates.
    /// </summary>
    internal GrainRoadPreview PlanGrainRoadTrip(
        string? targetQuery = null,
        double? targetWorldX = null,
        double? targetWorldZ = null,
        string? targetLabel = null,
        RoadDirection? directionOverride = null,
        int selectedOption = 0,
        bool allowField = true,
        bool allowSyncFieldPrepare = true)
    {
        RoadNetwork network = world.Layout.TravelNetwork;

        // 1. Resolve destination: built road stop (if any) AND valley world coordinates (for across-country foot routes).
        bool hasRoadTarget = TryResolveTargetOnNetwork(targetQuery, targetWorldX, targetWorldZ, targetLabel, directionOverride,
            out OnRoad targetOnRoad, out string destLabel, out string? targetRefusal, out Vector3? targetWorldPoint);

        if (!hasRoadTarget && (!allowField || targetWorldPoint is null))
        {
            string offLabel = string.IsNullOrWhiteSpace(targetLabel)
                ? (string.IsNullOrWhiteSpace(destLabel) ? "Off-road destination" : destLabel)
                : targetLabel!;
            return new GrainRoadPreview(
                OnGrainRoad: false,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: targetRefusal ?? "Off-road travel is not available here — pick a town, port, district, or stop along a built road.",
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

        // 2. Universal departure refusals (Watchhouse interior, stepping down, chased/dead refusal).
        if (world.Travel.IsActive && world.Travel.IsSteppingDown)
        {
            return new GrainRoadPreview(
                OnGrainRoad: hasRoadTarget, CanSetOut: false, HasKnownBlocker: false,
                Refusal: "Wait for landing to finish.", KnownBlockNotice: null,
                OriginLabel: world.CurrentPlaceName, DestinationLabel: destLabel,
                Direction: RoadDirection.Forward, FromMetres: 0, ToMetres: hasRoadTarget ? targetOnRoad.Metres : 0,
                ApproachMetres: 0, StretchMetres: 0, ExpectedWorldSeconds: 0, Legs: null, StartPassed: null);
        }

        if (!world.Travel.IsActive && !world.IsOnValley)
        {
            return new GrainRoadPreview(
                OnGrainRoad: hasRoadTarget, CanSetOut: false, HasKnownBlocker: false,
                Refusal: "Leave the Watchhouse and walk to the grain road first.", KnownBlockNotice: null,
                OriginLabel: world.CurrentPlaceName, DestinationLabel: destLabel,
                Direction: RoadDirection.Forward, FromMetres: 0, ToMetres: hasRoadTarget ? targetOnRoad.Metres : 0,
                ApproachMetres: 0, StretchMetres: 0, ExpectedWorldSeconds: 0, Legs: null, StartPassed: null);
        }

        if (!world.Travel.IsActive && world.SignpostTravelRefusal() is string signpostRefusal)
        {
            return new GrainRoadPreview(
                OnGrainRoad: hasRoadTarget, CanSetOut: false, HasKnownBlocker: false,
                Refusal: signpostRefusal, KnownBlockNotice: null,
                OriginLabel: world.CurrentPlaceName, DestinationLabel: destLabel,
                Direction: RoadDirection.Forward, FromMetres: 0, ToMetres: hasRoadTarget ? targetOnRoad.Metres : 0,
                ApproachMetres: 0, StretchMetres: 0, ExpectedWorldSeconds: 0, Legs: null, StartPassed: null);
        }

        // 3. Resolve origin (both road-network origin if within 6 m clear of a built road, and valley open-ground point).
        Vector3 originWorldPoint = world.Travel.IsActive
            ? world.Atlas.In(ChaosMap.Valley, world.Travel.Where()).Feet
            : world.PlayerValleyWorldFeet();

        OnRoad fromOnRoad = default;
        string roadOriginLabel = "";
        RouteLeg? approachLeg = null;
        string? originRefusal = null;
        bool hasRoadOrigin = hasRoadTarget && TryResolveOrigin(
            targetOnRoad, out fromOnRoad, out roadOriginLabel,
            out approachLeg, out originRefusal);

        string originLabel = hasRoadOrigin && !string.IsNullOrWhiteSpace(roadOriginLabel)
            ? roadOriginLabel
            : world.Layout.DescribeOpenGroundAt(originWorldPoint);

        // Same-spot refusal (either identical road spot or within 4 m on open ground when not stepping onto a road).
        bool sameRoadSpot = hasRoadOrigin && hasRoadTarget
            && fromOnRoad.Road == targetOnRoad.Road
            && Math.Abs(targetOnRoad.Metres - fromOnRoad.Metres) < 0.5
            && approachLeg is null;
        bool sameFieldSpot = targetWorldPoint is Vector3 twpCheck
            && double.Hypot(originWorldPoint.X - twpCheck.X, originWorldPoint.Z - twpCheck.Z) < 4.0
            && approachLeg is null
            && (!hasRoadOrigin || !hasRoadTarget || fromOnRoad.Road == targetOnRoad.Road);

        if (sameRoadSpot || sameFieldSpot)
        {
            return new GrainRoadPreview(
                OnGrainRoad: hasRoadTarget,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: $"Already at {destLabel}.",
                KnownBlockNotice: null,
                OriginLabel: originLabel,
                DestinationLabel: destLabel,
                Direction: RoadDirection.Forward,
                FromMetres: hasRoadOrigin ? fromOnRoad.Metres : 0,
                ToMetres: hasRoadTarget ? targetOnRoad.Metres : 0,
                ApproachMetres: 0,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        double startTime = world.Clock.Now;

        // 4. Collect built-road options (if both origin and target attach to the road network).
        GrainRoadPreview? roadPreview = null;
        if (hasRoadOrigin && hasRoadTarget)
        {
            OnRoad searchFrom = approachLeg is not null ? new OnRoad(fromOnRoad.Road, fromOnRoad.Metres) : fromOnRoad;
            int? firstStartPassed = approachLeg is not null ? 0 : fromOnRoad.Passed;
            roadPreview = BuildRoutePreviewFromNetwork(
                network, searchFrom, targetOnRoad, originLabel, destLabel,
                approachLeg, firstStartPassed, startTime, directionOverride, selectedOption);
        }
        else if (!allowField)
        {
            return new GrainRoadPreview(
                OnGrainRoad: hasRoadTarget,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: originRefusal ?? targetRefusal ?? $"No road connects {originLabel} to {destLabel}.",
                KnownBlockNotice: null,
                OriginLabel: !string.IsNullOrWhiteSpace(roadOriginLabel) ? roadOriginLabel : originLabel,
                DestinationLabel: destLabel,
                Direction: RoadDirection.Forward,
                FromMetres: fromOnRoad.Road is not null ? fromOnRoad.Metres : 0,
                ToMetres: hasRoadTarget ? targetOnRoad.Metres : 0,
                ApproachMetres: 0,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        // 5. Collect across-country / mixed road+field option via Worlds FieldNetwork (roads: Layout.TravelNetwork).
        RoadRouteOption? fieldOption = null;
        string? fieldRefusal = null;
        bool fieldPreparing = false;
        bool hasClearRoadOption = roadPreview is { CanSetOut: true, Options.Count: > 0 } && !roadPreview.Options.All(o => o.HasKnownBlocker);
        if (allowField && targetWorldPoint is Vector3 twp)
            TryPlanDirectFieldOption(originWorldPoint, twp, startTime, destLabel, allowSyncFieldPrepare, preferDirectField: hasClearRoadOption, out fieldOption, out fieldRefusal, out fieldPreparing);

        // 6. Compose final option list:
        //    - Unblocked built-road options stay first (keeping C2b grain road & road defaults unchanged).
        //    - Distinct unblocked "Across country" / "Road & fields" walk joins beside them as one more choice (or becomes Option 0 when
        //      no road connects or when every built road is known-blocked while across country is clear).
        List<RoadRouteOption> combined = [];
        bool hasRoadOptions = roadPreview is { CanSetOut: true, Options.Count: > 0 };
        bool roadAllKnownBlocked = hasRoadOptions && roadPreview!.Options!.All(o => o.HasKnownBlocker);

        if (hasRoadOptions && !roadAllKnownBlocked)
        {
            combined.AddRange(roadPreview!.Options!);
            if (fieldOption is not null && !fieldOption.HasKnownBlocker && IsFieldOptionWorthShowingBesideRoad(fieldOption, roadPreview.Options![0]))
            {
                double baseDist = roadPreview.Options[0].DistanceMetres;
                double delta = fieldOption.DistanceMetres - baseDist;
                string deltaText = FormatSignedDeltaMetres(delta);
                if (combined.Count == 1)
                {
                    RoadRouteOption r0 = combined[0];
                    combined[0] = r0 with { Label = $"Way 1 · {r0.Summary}" };
                }
                string fieldPrefix = fieldOption.Summary;
                combined.Add(fieldOption with
                {
                    Index = combined.Count,
                    Label = $"{fieldPrefix} ({deltaText}) · on foot",
                });
            }
        }
        else if (fieldOption is not null && !fieldOption.HasKnownBlocker)
        {
            combined.Add(fieldOption with
            {
                Index = 0,
                Label = hasRoadOptions ? $"{fieldOption.Summary} · on foot (clear detour)" : $"{fieldOption.Summary} · on foot",
            });
            if (hasRoadOptions)
            {
                foreach (RoadRouteOption blockedRoad in roadPreview!.Options!)
                    combined.Add(blockedRoad with { Index = combined.Count });
            }
        }
        else if (hasRoadOptions)
        {
            combined.AddRange(roadPreview!.Options!);
            if (fieldOption is not null)
                combined.Add(fieldOption with { Index = combined.Count, Label = $"{fieldOption.Summary} · on foot" });
        }
        else if (fieldOption is not null)
        {
            combined.Add(fieldOption with { Index = 0, Label = $"{fieldOption.Summary} · on foot" });
        }

        if (combined.Count == 0)
        {
            string refusal = fieldPreparing
                ? FormattableString.Invariant($"Surveying open country… {world.FieldPreparationPercent} %")
                : travelMode == ChaosTravelMode.Wagon
                    ? (hasRoadTarget && !hasRoadOrigin
                        ? "A wagon must start from a built road — walk to a road or switch to On foot."
                        : fieldRefusal ?? WagonOffRoadRefusal)
                    : fieldRefusal
                        ?? roadPreview?.Refusal
                        ?? originRefusal
                        ?? targetRefusal
                        ?? $"No way reaches {destLabel}.";
            return new GrainRoadPreview(
                OnGrainRoad: hasRoadTarget,
                CanSetOut: false,
                HasKnownBlocker: false,
                Refusal: refusal,
                KnownBlockNotice: null,
                OriginLabel: originLabel,
                DestinationLabel: destLabel,
                Direction: RoadDirection.Forward,
                FromMetres: hasRoadOrigin ? fromOnRoad.Metres : 0,
                ToMetres: hasRoadTarget ? targetOnRoad.Metres : 0,
                ApproachMetres: approachLeg?.Distance ?? 0,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null,
                IsFieldPreparing: fieldPreparing,
                TravelMode: travelMode);
        }

        for (int i = 0; i < combined.Count; i++)
            combined[i] = combined[i] with { Index = i };

        int sel = ((selectedOption % combined.Count) + combined.Count) % combined.Count;
        RoadRouteOption picked = combined[sel];
        RouteLeg firstLeg = picked.Legs[0];
        bool pickedHasApproach = picked.Legs.Count > 1
            && (firstLeg.Road.Name.StartsWith(ChaosValleyLayout.ApproachRoadPrefix, StringComparison.Ordinal)
                || firstLeg.Road.Name.StartsWith(ChaosValleyLayout.NetworkApproachRoadPrefix, StringComparison.Ordinal));
        RouteLeg mainDirLeg = pickedHasApproach ? picked.Legs[1] : firstLeg;

        return new GrainRoadPreview(
            OnGrainRoad: !picked.IsFieldRoute,
            CanSetOut: true,
            HasKnownBlocker: picked.HasKnownBlocker,
            Refusal: null,
            KnownBlockNotice: picked.KnownBlockNotice,
            OriginLabel: originLabel,
            DestinationLabel: destLabel,
            Direction: mainDirLeg.Direction,
            FromMetres: picked.IsFieldRoute ? 0 : (hasRoadOrigin ? fromOnRoad.Metres : 0),
            ToMetres: picked.Legs[^1].ToMetres,
            ApproachMetres: picked.IsFieldRoute ? 0 : (approachLeg?.Distance ?? 0),
            StretchMetres: picked.DistanceMetres,
            ExpectedWorldSeconds: picked.ExpectedWorldSeconds,
            Legs: picked.Legs,
            StartPassed: picked.StartPassed,
            Options: combined,
            SelectedOptionIndex: sel,
            RouteSummary: picked.Summary,
            IsFieldRoute: picked.IsFieldRoute,
            IsFieldPreparing: fieldPreparing,
            TravelMode: travelMode,
            WeatherNote: picked.WeatherNote,
            CostSummary: picked.CostSummary,
            Costs: picked.Costs);
    }

    private void TryPlanDirectFieldOption(
        Vector3 fromWorld,
        Vector3 toWorld,
        double startTime,
        string destLabel,
        bool allowSyncFieldPrepare,
        bool preferDirectField,
        out RoadRouteOption? option,
        out string? refusal,
        out bool fieldPreparing)
    {
        option = null;
        refusal = null;
        fieldPreparing = false;

        if (travelMode == ChaosTravelMode.Wagon)
        {
            WagonFieldPolicy.MayUseField(out string? wagonWhy);
            refusal = wagonWhy ?? WagonOffRoadRefusal;
            return;
        }

        FieldNetwork fieldNet = world.FieldNetwork;
        if (!allowSyncFieldPrepare && !fieldNet.IsPrepared(FootFieldPolicy))
        {
            fieldPreparing = true;
            return;
        }

        FieldRouteCacheKey key = new(
            (long)Math.Round(fromWorld.X * 10.0),
            (long)Math.Round(fromWorld.Z * 10.0),
            (long)Math.Round(toWorld.X * 10.0),
            (long)Math.Round(toWorld.Z * 10.0),
            (long)Math.Round(startTime * 10.0),
            (int)Math.Round(world.Clock.Pace * 1000.0),
            beliefVersion,
            world.WeatherRevision,
            travelMode,
            preferDirectField,
            destLabel);

        for (int i = 0; i < fieldRouteCacheCount; i++)
        {
            if (fieldRouteCache[i].Key.Equals(key))
            {
                option = fieldRouteCache[i].Option;
                refusal = fieldRouteCache[i].Refusal;
                return;
            }
        }

        ChaosOpenGround og = world.OpenGround;
        TravelPoint fromTp = TravelPoint.Field(new Spot(ChaosMap.Valley, fromWorld, 0), layer: 0);
        TravelPoint toTp = TravelPoint.Field(new Spot(ChaosMap.Valley, toWorld, 0), layer: 0);

        List<TravelPoint>? waypoints = BuildRedgateGateWaypoints(og, fromWorld, toWorld);

        RouteChoices Query(IFieldRoutePolicy policy, int maxRoutes) =>
            waypoints is { Count: > 0 }
                ? fieldNet.RoutesVia(fromTp, waypoints, toTp, startTime, policy, maxRoutes: maxRoutes)
                : fieldNet.Routes(fromTp, toTp, startTime, policy, maxRoutes: maxRoutes);

        static RoutePreview? PickBestFieldBearing(RouteChoices choices)
        {
            if (!choices.HasRoute) return null;
            for (int i = 0; i < choices.Options.Count; i++)
            {
                RoutePreview cand = choices.Options[i];
                if (cand.RouteLegs.Count > 0 && cand.RouteLegs.Any(l => FieldRoad.IsFieldRoad(l.Road)))
                    return cand;
            }
            return null;
        }

        RouteChoices known = Query(FootFieldPolicy, maxRoutes: 3);
        RoutePreview? bestKnown = PickBestFieldBearing(known);
        if (bestKnown is null && preferDirectField)
        {
            // Built roads beat muddy open country in rain/storm; query direct open-country policy (same prepared grid!)
            // so the across-country alternative still appears alongside the road with its muddy ETA and effort cost.
            RouteChoices direct = Query(FootDirectFieldPolicy, maxRoutes: 1);
            bestKnown = PickBestFieldBearing(direct);
            if (bestKnown is not null) known = direct;
        }
        if (bestKnown is not null)
        {
            string? playerRefusal = FirstPlayerFieldRefusal(known.Refusals);
            string? note = playerRefusal is not null
                ? $"Detouring around known block: {playerRefusal}"
                : null;
            option = BuildFieldRouteOption(bestKnown, startTime, hasKnownBlocker: false, knownBlockNotice: note);
            StoreFieldRouteCache(key, option, null);
            return;
        }

        // Only query nominal policy when the player actually remembers a bridge/gate block (avoids extra work on clear misses).
        if (NeedsNominalFieldGrid)
        {
            if (!allowSyncFieldPrepare && !fieldNet.IsPrepared(NominalFootFieldPolicy))
            {
                fieldPreparing = true;
                return;
            }
            RouteChoices nominal = Query(NominalFootFieldPolicy, maxRoutes: 3);
            RoutePreview? bestNom = PickBestFieldBearing(nominal);
            if (bestNom is null && preferDirectField)
                bestNom = PickBestFieldBearing(Query(NominalFootDirectFieldPolicy, maxRoutes: 1));
            if (bestNom is not null)
            {
                string? whyKnown = FirstPlayerFieldRefusal(known.Refusals) ?? known.WhyNot;
                option = BuildFieldRouteOption(bestNom, startTime, hasKnownBlocker: true, knownBlockNotice: whyKnown);
                StoreFieldRouteCache(key, option, null);
                return;
            }
        }

        refusal = FormatFieldRefusal(destLabel, known.WhyNot, known.Refusals);
        StoreFieldRouteCache(key, null, refusal);
    }

    private void StoreFieldRouteCache(FieldRouteCacheKey key, RoadRouteOption? option, string? refusal)
    {
        fieldRouteCache[fieldRouteCacheNext] = new FieldRouteCacheEntry(key, option, refusal);
        fieldRouteCacheNext = (fieldRouteCacheNext + 1) % FieldRouteCacheCapacity;
        if (fieldRouteCacheCount < FieldRouteCacheCapacity) fieldRouteCacheCount++;
    }

    private static string? FirstPlayerFieldRefusal(IReadOnlyList<RouteRefusal> refusals)
    {
        string? fallback = null;
        for (int i = 0; i < refusals.Count; i++)
        {
            string? why = refusals[i].Why;
            if (string.IsNullOrWhiteSpace(why)) continue;
            if (string.Equals(why, "field leg is directed forward", StringComparison.Ordinal)) continue;
            if (string.Equals(why, "direct across-country walk requested", StringComparison.Ordinal)) continue;
            if (why.Contains("Bridge #", StringComparison.Ordinal)
                || why.Contains("West Gate", StringComparison.OrdinalIgnoreCase)
                || why.Contains("shut", StringComparison.OrdinalIgnoreCase)
                || why.Contains("broken", StringComparison.OrdinalIgnoreCase))
                return why;
            fallback ??= why;
        }
        return fallback;
    }

    private static List<TravelPoint>? BuildRedgateGateWaypoints(ChaosOpenGround og, Vector3 fromWorld, Vector3 toWorld)
    {
        bool fromIn = og.IsInsideRedgateWalls(fromWorld);
        bool toIn = og.IsInsideRedgateWalls(toWorld);
        if (fromIn == toIn) return null;

        List<TravelPoint> wps = new(2);
        Vector3 first = fromIn ? og.RedgateWestGateInside : og.RedgateWestGateOutside;
        Vector3 second = fromIn ? og.RedgateWestGateOutside : og.RedgateWestGateInside;
        if (double.Hypot(fromWorld.X - first.X, fromWorld.Z - first.Z) > 2.5
            && double.Hypot(toWorld.X - first.X, toWorld.Z - first.Z) > 2.5)
            wps.Add(TravelPoint.Field(new Spot(ChaosMap.Valley, first, 0), layer: 0));
        if (double.Hypot(fromWorld.X - second.X, fromWorld.Z - second.Z) > 2.5
            && double.Hypot(toWorld.X - second.X, toWorld.Z - second.Z) > 2.5)
            wps.Add(TravelPoint.Field(new Spot(ChaosMap.Valley, second, 0), layer: 0));
        return wps;
    }

    private RoadRouteOption BuildFieldRouteOption(RoutePreview preview, double startTime, bool hasKnownBlocker, string? knownBlockNotice)
    {
        IReadOnlyList<RouteLeg> legs = preview.RouteLegs;
        bool hasBuiltRoad = legs.Any(l => !FieldRoad.IsFieldRoad(l.Road));
        string summary = hasBuiltRoad ? "Road & fields" : "Across country";
        string weatherNote = DescribeRouteWeather(legs, startTime, hasFieldLeg: true, ChaosTravelMode.Foot);
        string costSummary = FormatCosts(preview.Costs);
        return new RoadRouteOption(
            Index: 0,
            Label: $"{summary} · on foot",
            Summary: summary,
            DistanceMetres: preview.Distance,
            ExpectedWorldSeconds: preview.Duration,
            HasKnownBlocker: hasKnownBlocker,
            KnownBlockNotice: knownBlockNotice,
            Legs: legs,
            StartPassed: 0,
            Waypoints: SampleRouteWaypoints(legs),
            IsFieldRoute: true,
            WeatherNote: weatherNote,
            CostSummary: costSummary,
            Costs: preview.Costs);
    }

    private static bool IsFieldOptionWorthShowingBesideRoad(RoadRouteOption fieldOpt, RoadRouteOption bestRoad)
    {
        if (fieldOpt.DistanceMetres < 40.0) return false;
        if (Math.Abs(fieldOpt.DistanceMetres - bestRoad.DistanceMetres) >= 80.0) return true;
        if (Math.Abs(fieldOpt.ExpectedWorldSeconds - bestRoad.ExpectedWorldSeconds) >= 60.0) return true;
        // Also keep if the across-country path meaningfully diverges laterally (> 25 m) from the road route.
        Vector3[] fPts = fieldOpt.Waypoints;
        Vector3[] rPts = bestRoad.Waypoints;
        if (fPts.Length < 2 || rPts.Length < 2) return true;
        int divergentCount = 0;
        for (int i = 0; i < fPts.Length; i++)
        {
            double bestSq = double.PositiveInfinity;
            for (int j = 0; j < rPts.Length; j++)
            {
                double dx = fPts[i].X - rPts[j].X, dz = fPts[i].Z - rPts[j].Z;
                double dSq = dx * dx + dz * dz;
                if (dSq < bestSq) bestSq = dSq;
            }
            if (bestSq > 25.0 * 25.0) divergentCount++;
        }
        return divergentCount >= 3;
    }

    private static string FormatSignedDeltaMetres(double delta)
    {
        double abs = Math.Abs(delta);
        string sign = delta < -0.5 ? "-" : "+";
        return abs >= 1000.0
            ? string.Create(CultureInfo.InvariantCulture, $"{sign}{abs / 1000.0:0.0} km")
            : string.Create(CultureInfo.InvariantCulture, $"{sign}{abs:0} m");
    }

    private static string FormatFieldRefusal(string destLabel, string? whyNot, IReadOnlyList<RouteRefusal> refusals)
    {
        if (FirstPlayerFieldRefusal(refusals) is string firstWhy)
        {
            string reason = firstWhy.TrimEnd('.');
            return $"Cannot walk to {destLabel}: {reason}.";
        }
        if (!string.IsNullOrWhiteSpace(whyNot))
        {
            string clean = whyNot.Trim();
            if (clean.StartsWith("Destination is not on legal ground:", StringComparison.OrdinalIgnoreCase))
            {
                string tail = clean["Destination is not on legal ground:".Length..].Trim().TrimEnd('.');
                return $"Cannot walk to {destLabel}: {tail}.";
            }
            if (clean.StartsWith("No permitted route:", StringComparison.OrdinalIgnoreCase))
            {
                string tail = clean["No permitted route:".Length..].Trim().TrimEnd('.');
                return $"Cannot walk to {destLabel}: {tail}.";
            }
            return clean.EndsWith('.') ? clean : $"{clean}.";
        }
        return $"Cannot walk across country to {destLabel}.";
    }

    /// <summary>
    /// Searches <paramref name="network"/> for up to 3 distinct road route options from <paramref name="searchFrom"/>
    /// to <paramref name="targetOnRoad"/> using belief-only <see cref="ChaosRoutePolicy"/>, falling back to nominal
    /// routes with a known-blocker warning when every connecting road passes a remembered closure, or returning a
    /// plain gap refusal when no built road connects the two points.
    /// </summary>
    internal GrainRoadPreview BuildRoutePreviewFromNetwork(
        RoadNetwork network,
        OnRoad searchFrom,
        OnRoad targetOnRoad,
        string originLabel,
        string destLabel,
        RouteLeg? approachLeg,
        int? firstStartPassed,
        double startTime,
        RoadDirection? directionOverride = null,
        int selectedOption = 0)
    {
        double approachDist = approachLeg?.Distance ?? 0;

        // Trivial approach-only move onto the target spot itself.
        if (searchFrom.Road == targetOnRoad.Road && Math.Abs(targetOnRoad.Metres - searchFrom.Metres) < 0.5 && approachLeg is RouteLeg onlyApp)
        {
            List<RouteLeg> singleLegs = [onlyApp];
            ChaosRoutePolicy appPolicy = new(world, this, RoadDirection.Forward, ignoreKnownBlocks: true);
            network.TryPrice(singleLegs, startTime, appPolicy, out RoutePreview? appPriced, out _, 0);
            double dist = appPriced?.Distance ?? onlyApp.Distance;
            double secs = appPriced?.Duration ?? Math.Round(dist / world.Layout.TravelSpeedAt(world.Clock.Pace), RoadCourse.TimeDigits);
            RoadRouteOption opt = new(0, "Step onto road", $"Step onto {world.Layout.RoadDisplayName(searchFrom.Road.Name)}",
                dist, secs, false, null, singleLegs, 0, SampleRouteWaypoints(singleLegs));
            return new GrainRoadPreview(
                OnGrainRoad: true, CanSetOut: true, HasKnownBlocker: false, Refusal: null, KnownBlockNotice: null,
                OriginLabel: originLabel, DestinationLabel: destLabel, Direction: directionOverride ?? RoadDirection.Forward,
                FromMetres: searchFrom.Metres, ToMetres: targetOnRoad.Metres, ApproachMetres: approachDist,
                StretchMetres: dist, ExpectedWorldSeconds: secs, Legs: singleLegs, StartPassed: 0,
                Options: [opt], SelectedOptionIndex: 0, RouteSummary: opt.Summary);
        }

        ChaosRoutePolicy knownPolicy = new(world, this, directionOverride ?? RoadDirection.Forward, ignoreKnownBlocks: false);
        RouteChoices knownChoices = network.Routes(searchFrom, targetOnRoad, startTime, knownPolicy, maxRoutes: 8);

        bool allBlockedByKnown = false;
        string? knownBlockReason = null;
        IReadOnlyList<RoutePreview> rawPreviews;

        if (knownChoices.HasRoute)
        {
            rawPreviews = knownChoices.Options;
            if (knownChoices.Refusals.Count > 0)
                knownBlockReason = knownChoices.Refusals[0].Why;
        }
        else
        {
            ChaosRoutePolicy nominalPolicy = new(world, this, directionOverride ?? RoadDirection.Forward, ignoreKnownBlocks: true);
            RouteChoices nominalChoices = network.Routes(searchFrom, targetOnRoad, startTime, nominalPolicy, maxRoutes: 8);
            if (!nominalChoices.HasRoute)
            {
                return new GrainRoadPreview(
                    OnGrainRoad: true,
                    CanSetOut: false,
                    HasKnownBlocker: false,
                    Refusal: $"No road connects {originLabel} to {destLabel}.",
                    KnownBlockNotice: null,
                    OriginLabel: originLabel,
                    DestinationLabel: destLabel,
                    Direction: RoadDirection.Forward,
                    FromMetres: searchFrom.Metres,
                    ToMetres: targetOnRoad.Metres,
                    ApproachMetres: approachDist,
                    StretchMetres: 0,
                    ExpectedWorldSeconds: 0,
                    Legs: null,
                    StartPassed: null);
            }
            allBlockedByKnown = true;
            knownBlockReason = knownChoices.Refusals.Count > 0
                ? knownChoices.Refusals[0].Why
                : knownChoices.WhyNot;
            rawPreviews = nominalChoices.Options;
        }

        IReadOnlyList<RoutePreview> chosenPreviews = FilterDistinctAlternatives(rawPreviews, maxShown: 3);
        string[] distinctDescriptions = chosenPreviews.Count > 1
            ? DescribeCompetingRouteOptions(network, chosenPreviews, originLabel, destLabel)
            : [DescribeRouteLegs(chosenPreviews[0].RouteLegs)];

        ChaosRoutePolicy pricePolicy = new(world, this, directionOverride ?? RoadDirection.Forward, ignoreKnownBlocks: allBlockedByKnown);
        List<RoadRouteOption> options = new(chosenPreviews.Count);
        double bestDist = 0;

        for (int i = 0; i < chosenPreviews.Count; i++)
        {
            RoutePreview rp = chosenPreviews[i];
            List<RouteLeg> legs = [];
            if (approachLeg is RouteLeg app)
                legs.Add(app);
            foreach (RouteLeg leg in rp.RouteLegs)
            {
                if (leg.Distance < 0.001 && legs.Count > 0) continue;
                if (legs.Count > 0
                    && ReferenceEquals(legs[^1].Road, leg.Road)
                    && legs[^1].Direction == leg.Direction
                    && Math.Abs(legs[^1].ToMetres - leg.FromMetres) <= 1e-4)
                {
                    RouteLeg prev = legs[^1];
                    legs[^1] = new RouteLeg(prev.Road, prev.FromMetres, leg.ToMetres, prev.Direction, leg.ViaJunction);
                }
                else
                {
                    legs.Add(leg);
                }
            }
            if (legs.Count == 0) continue;

            // Price the coalesced leg sequence through RoadNetwork.TryPrice so multi-junction single-road
            // stretches match RoadTravel and signposts identically to the last millisecond.
            network.TryPrice(legs, startTime, pricePolicy, out RoutePreview? combined, out _, firstStartPassed);
            double totalDist = combined?.Distance ?? (approachDist + rp.Distance);
            double expectedSec = combined?.Duration ?? Math.Round(totalDist / world.Layout.TravelSpeedAt(world.Clock.Pace), RoadCourse.TimeDigits);
            IReadOnlyList<TravelCost>? costs = combined?.Costs ?? rp.Costs;
            string weatherNote = DescribeRouteWeather(legs, startTime, hasFieldLeg: false, travelMode);
            string costSummary = FormatCosts(costs);

            if (options.Count == 0) bestDist = totalDist;
            string routeDesc = distinctDescriptions[i];
            string modeTag = travelMode == ChaosTravelMode.Wagon ? " · wagon" : "";
            string optLabel = chosenPreviews.Count == 1
                ? $"{routeDesc}{modeTag}"
                : i == 0
                    ? $"Way 1 · {routeDesc}{modeTag}"
                    : string.Create(CultureInfo.InvariantCulture,
                        $"Way {i + 1} (+{Math.Max(0, totalDist - bestDist):0} m) · {routeDesc}{modeTag}");
            string? optNote = allBlockedByKnown
                ? knownBlockReason
                : (i == 0 && knownBlockReason is not null ? $"Detouring around known block: {knownBlockReason}" : null);

            options.Add(new RoadRouteOption(
                Index: options.Count,
                Label: optLabel,
                Summary: routeDesc,
                DistanceMetres: totalDist,
                ExpectedWorldSeconds: expectedSec,
                HasKnownBlocker: allBlockedByKnown,
                KnownBlockNotice: optNote,
                Legs: legs,
                StartPassed: firstStartPassed,
                Waypoints: SampleRouteWaypoints(legs),
                WeatherNote: weatherNote,
                CostSummary: costSummary,
                Costs: costs));
        }

        if (options.Count == 0)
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
                FromMetres: searchFrom.Metres,
                ToMetres: targetOnRoad.Metres,
                ApproachMetres: approachDist,
                StretchMetres: 0,
                ExpectedWorldSeconds: 0,
                Legs: null,
                StartPassed: null);
        }

        int sel = ((selectedOption % options.Count) + options.Count) % options.Count;
        RoadRouteOption picked = options[sel];
        RouteLeg firstRoadLeg = approachLeg is not null && picked.Legs.Count > 1 ? picked.Legs[1] : picked.Legs[0];

        return new GrainRoadPreview(
            OnGrainRoad: true,
            CanSetOut: true,
            HasKnownBlocker: picked.HasKnownBlocker,
            Refusal: null,
            KnownBlockNotice: picked.KnownBlockNotice,
            OriginLabel: originLabel,
            DestinationLabel: destLabel,
            Direction: firstRoadLeg.Direction,
            FromMetres: searchFrom.Metres,
            ToMetres: targetOnRoad.Metres,
            ApproachMetres: approachDist,
            StretchMetres: picked.DistanceMetres,
            ExpectedWorldSeconds: picked.ExpectedWorldSeconds,
            Legs: picked.Legs,
            StartPassed: picked.StartPassed,
            Options: options,
            SelectedOptionIndex: sel,
            RouteSummary: picked.Summary);
    }

    internal static Vector3[] SampleActiveRemainingWaypoints(RoadTravel travel)
    {
        if (!travel.IsActive || travel.Course is not RoadCourse course) return [];
        IReadOnlyList<RouteLeg> rem = travel.RemainingLegs;
        if (rem.Count == 0) return [];
        List<RouteLeg> adjusted = new(rem.Count)
        {
            new RouteLeg(course.Road, travel.Metres!.Value, course.Destination, course.Direction, rem[0].ViaJunction),
        };
        for (int i = 1; i < rem.Count; i++)
            adjusted.Add(rem[i]);
        return SampleRouteWaypoints(adjusted);
    }

    /// <summary>Minimum distinct road distance (m) for an alternate route to be offered.</summary>
    internal const double MinDistinctRouteMetres = 100.0;
    /// <summary>Minimum share of an alternate route's length that must run on different roads (one-fifth).</summary>
    internal const double MinDistinctRouteShare = 0.20;
    /// <summary>For long cross-valley trips, a distinct corridor of at least this length also qualifies when length or time differs meaningfully.</summary>
    internal const double MinLongRouteDistinctMetres = 600.0;
    internal const double MinMeaningfulLengthDiffMetres = 400.0;
    internal const double MinMeaningfulTimeDiffSeconds = 300.0;

    /// <summary>
    /// Filters raw <see cref="RoadNetwork.Routes"/> output down to genuinely different ways: each offered alternate
    /// must travel on different road stretches for at least a fifth of its length, or run along a distinct &gt;= 600 m
    /// corridor that changes distance by &gt;= 400 m or travel time by &gt;= 5 minutes.
    /// </summary>
    internal static IReadOnlyList<RoutePreview> FilterDistinctAlternatives(IReadOnlyList<RoutePreview> raw, int maxShown = 3)
    {
        if (raw.Count <= 1) return raw;
        List<RoutePreview> kept = [raw[0]];
        for (int i = 1; i < raw.Count && kept.Count < maxShown; i++)
        {
            RoutePreview cand = raw[i];
            bool distinctFromAll = true;
            for (int k = 0; k < kept.Count; k++)
            {
                if (!IsDistinctAlternative(cand, kept[k]))
                {
                    distinctFromAll = false;
                    break;
                }
            }
            if (distinctFromAll) kept.Add(cand);
        }
        return kept;
    }

    internal static bool IsDistinctAlternative(RoutePreview candidate, RoutePreview existing)
    {
        double diffMetres = UncoveredRouteMetres(candidate, existing);
        if (diffMetres < MinDistinctRouteMetres) return false;
        double share = candidate.Distance > 1e-3 ? diffMetres / candidate.Distance : 0.0;
        if (share >= MinDistinctRouteShare) return true;
        double deltaDist = Math.Abs(candidate.Distance - existing.Distance);
        double deltaSec = Math.Abs(candidate.Duration - existing.Duration);
        return diffMetres >= MinLongRouteDistinctMetres
            && (deltaDist >= MinMeaningfulLengthDiffMetres || deltaSec >= MinMeaningfulTimeDiffSeconds);
    }

    /// <summary>Total metres along <paramref name="candidate"/>'s built roads not covered by <paramref name="reference"/>.</summary>
    internal static double UncoveredRouteMetres(RoutePreview candidate, RoutePreview reference)
    {
        double uncovered = 0.0;
        List<(double Lo, double Hi)> overlaps = [];
        for (int i = 0; i < candidate.RouteLegs.Count; i++)
        {
            RouteLeg leg = candidate.RouteLegs[i];
            if (ChaosValleyLayout.IsJunctionLinkRoad(leg.Road.Name)) continue;
            double lo = Math.Min(leg.FromMetres, leg.ToMetres);
            double hi = Math.Max(leg.FromMetres, leg.ToMetres);
            if (hi - lo <= 1e-4) continue;

            overlaps.Clear();
            for (int j = 0; j < reference.RouteLegs.Count; j++)
            {
                RouteLeg other = reference.RouteLegs[j];
                if (!ReferenceEquals(other.Road, leg.Road)) continue;
                double oLo = Math.Max(lo, Math.Min(other.FromMetres, other.ToMetres));
                double oHi = Math.Min(hi, Math.Max(other.FromMetres, other.ToMetres));
                if (oHi > oLo) overlaps.Add((oLo, oHi));
            }
            if (overlaps.Count == 0)
            {
                uncovered += hi - lo;
                continue;
            }
            overlaps.Sort((a, b) => a.Lo.CompareTo(b.Lo));
            double covered = 0.0;
            double curLo = overlaps[0].Lo, curHi = overlaps[0].Hi;
            for (int k = 1; k < overlaps.Count; k++)
            {
                if (overlaps[k].Lo <= curHi)
                    curHi = Math.Max(curHi, overlaps[k].Hi);
                else
                {
                    covered += curHi - curLo;
                    (curLo, curHi) = overlaps[k];
                }
            }
            covered += curHi - curLo;
            uncovered += Math.Max(0.0, (hi - lo) - covered);
        }
        return uncovered;
    }

    /// <summary>
    /// Names each competing route by the first differing named stretch or landmark after their shared stretch
    /// (e.g. "via Grain–Painted Heights byway", "past Northbank", "over Painted Heights") so two ways never read alike.
    /// </summary>
    private string[] DescribeCompetingRouteOptions(
        RoadNetwork network,
        IReadOnlyList<RoutePreview> routes,
        string originLabel,
        string destLabel)
    {
        int n = routes.Count;
        var orderedRoads = new List<(string RoadId, string DisplayName)>[n];
        var passedPlaces = new List<string>[n];

        for (int i = 0; i < n; i++)
        {
            orderedRoads[i] = [];
            passedPlaces[i] = [];
            IReadOnlyList<RouteLeg> legs = routes[i].RouteLegs;

            for (int l = 0; l < legs.Count; l++)
            {
                RouteLeg leg = legs[l];
                if (ChaosValleyLayout.IsJunctionLinkRoad(leg.Road.Name)) continue;
                string disp = world.Layout.RoadDisplayName(leg.Road.Name);
                if (orderedRoads[i].Count == 0 || !string.Equals(orderedRoads[i][^1].RoadId, leg.Road.Name, StringComparison.Ordinal))
                    orderedRoads[i].Add((leg.Road.Name, disp));
            }

            // Collect intermediate settlements/places passed close along any leg (excluding origin & destination).
            foreach (RoadPlace place in network.Places)
            {
                string label = world.Layout.PlaceDisplayName(place.Name);
                if (string.Equals(label, originLabel, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(label, destLabel, StringComparison.OrdinalIgnoreCase))
                    continue;
                Vector3 pFeet = place.Position.At().Feet;
                bool touches = false;
                for (int l = 0; l < legs.Count; l++)
                {
                    RouteLeg leg = legs[l];
                    if (ChaosValleyLayout.IsJunctionLinkRoad(leg.Road.Name)) continue;
                    double lo = Math.Min(leg.FromMetres, leg.ToMetres);
                    double hi = Math.Max(leg.FromMetres, leg.ToMetres);
                    if (ReferenceEquals(leg.Road, place.Position.Road)
                        && place.Position.Metres >= lo - 250.0 && place.Position.Metres <= hi + 250.0)
                    {
                        touches = true;
                        break;
                    }
                    Vector3 a = leg.Road.At(lo).Feet;
                    Vector3 b = leg.Road.At(hi).Feet;
                    if (double.Hypot(a.X - pFeet.X, a.Z - pFeet.Z) <= 320.0
                        || double.Hypot(b.X - pFeet.X, b.Z - pFeet.Z) <= 320.0)
                    {
                        touches = true;
                        break;
                    }
                }
                if (touches && !passedPlaces[i].Contains(label, StringComparer.OrdinalIgnoreCase))
                    passedPlaces[i].Add(label);
            }

            for (int l = 0; l < legs.Count; l++)
            {
                RouteLeg leg = legs[l];
                if (!leg.Road.Name.StartsWith(ChaosMap.DistrictRoadPrefix, StringComparison.Ordinal)) continue;
                string setId = leg.Road.Name[ChaosMap.DistrictRoadPrefix.Length..];
                string label = world.Layout.PlaceDisplayName(setId);
                if (string.Equals(label, originLabel, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(label, destLabel, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!passedPlaces[i].Contains(label, StringComparer.OrdinalIgnoreCase))
                    passedPlaces[i].Add(label);
            }
        }

        // Common prefix length of named roads shared by all offered ways.
        int sharedPrefix = 0;
        int minRoadCount = orderedRoads.Min(r => r.Count);
        while (sharedPrefix < minRoadCount
            && Enumerable.Range(1, n - 1).All(i => string.Equals(orderedRoads[i][sharedPrefix].RoadId, orderedRoads[0][sharedPrefix].RoadId, StringComparison.Ordinal)))
        {
            sharedPrefix++;
        }

        string[] labels = new string[n];
        HashSet<string> usedLabels = new(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < n; i++)
        {
            // 1. First differing named road/byway right after the shared prefix (not shared identically at the same fork by all others).
            string? firstDiffRoad = null;
            for (int r = sharedPrefix; r < orderedRoads[i].Count; r++)
            {
                string rId = orderedRoads[i][r].RoadId;
                bool uniqueHere = Enumerable.Range(0, n).Any(j => j != i && !orderedRoads[j].Any(x => string.Equals(x.RoadId, rId, StringComparison.Ordinal)));
                if (uniqueHere)
                {
                    firstDiffRoad = orderedRoads[i][r].DisplayName;
                    break;
                }
            }
            if (firstDiffRoad is not null)
            {
                string cand = $"via {firstDiffRoad}";
                if (usedLabels.Add(cand)) { labels[i] = cand; continue; }
            }

            // 2. Intermediate place passed by this route and not passed by all other offered routes (e.g. "past Northbank").
            string? uniquePlace = passedPlaces[i].FirstOrDefault(p =>
                Enumerable.Range(0, n).All(j => j == i || !passedPlaces[j].Contains(p, StringComparer.OrdinalIgnoreCase)))
                ?? passedPlaces[i].FirstOrDefault(p =>
                Enumerable.Range(0, n).Any(j => j != i && !passedPlaces[j].Contains(p, StringComparer.OrdinalIgnoreCase)));
            if (uniquePlace is not null)
            {
                string cand = $"past {uniquePlace}";
                if (usedLabels.Add(cand)) { labels[i] = cand; continue; }
            }

            // 3. First differing leg at the fork even if the road itself is rejoined later (e.g. "via Painted Heights road").
            if (sharedPrefix < orderedRoads[i].Count)
            {
                string forkRoad = orderedRoads[i][sharedPrefix].DisplayName;
                string cand = $"via {forkRoad}";
                if (usedLabels.Add(cand)) { labels[i] = cand; continue; }
            }

            // 4. Primary divergent road by uncovered metres (e.g. "along Grain road").
            string? diffRoad = FindPrimaryDivergentRoadLabel(routes, i);
            if (diffRoad is not null)
            {
                string cand = $"along {diffRoad}";
                if (usedLabels.Add(cand)) { labels[i] = cand; continue; }
            }

            string fallback = i == 0 ? "direct" : $"alternate way {i + 1}";
            if (!usedLabels.Add(fallback))
                fallback = i == 0 ? "direct way" : $"way {i + 1}";
            usedLabels.Add(fallback);
            labels[i] = fallback;
        }
        return labels;
    }

    private string? FindPrimaryDivergentRoadLabel(IReadOnlyList<RoutePreview> routes, int index)
    {
        RoutePreview mine = routes[index];
        Dictionary<string, double> uncoveredByRoad = new(StringComparer.OrdinalIgnoreCase);
        for (int j = 0; j < routes.Count; j++)
        {
            if (j == index) continue;
            RoutePreview other = routes[j];
            for (int l = 0; l < mine.RouteLegs.Count; l++)
            {
                RouteLeg leg = mine.RouteLegs[l];
                if (ChaosValleyLayout.IsJunctionLinkRoad(leg.Road.Name)) continue;
                double lo = Math.Min(leg.FromMetres, leg.ToMetres);
                double hi = Math.Max(leg.FromMetres, leg.ToMetres);
                double covered = 0;
                for (int k = 0; k < other.RouteLegs.Count; k++)
                {
                    RouteLeg ol = other.RouteLegs[k];
                    if (!ReferenceEquals(ol.Road, leg.Road)) continue;
                    double oLo = Math.Max(lo, Math.Min(ol.FromMetres, ol.ToMetres));
                    double oHi = Math.Min(hi, Math.Max(ol.FromMetres, ol.ToMetres));
                    if (oHi > oLo) covered += oHi - oLo;
                }
                double diff = Math.Max(0, (hi - lo) - covered);
                if (diff > 50.0)
                {
                    string disp = world.Layout.RoadDisplayName(leg.Road.Name);
                    uncoveredByRoad[disp] = uncoveredByRoad.GetValueOrDefault(disp) + diff;
                }
            }
        }
        return uncoveredByRoad.Count > 0
            ? uncoveredByRoad.OrderByDescending(kv => kv.Value).First().Key
            : null;
    }

    private string DescribeRouteLegs(IReadOnlyList<RouteLeg> legs)
    {
        List<string> names = [];
        for (int i = 0; i < legs.Count; i++)
        {
            if (ChaosValleyLayout.IsJunctionLinkRoad(legs[i].Road.Name)) continue;
            string name = world.Layout.RoadDisplayName(legs[i].Road.Name);
            if (names.Count == 0 || !string.Equals(names[^1], name, StringComparison.Ordinal))
                names.Add(name);
        }
        if (names.Count == 0 && legs.Count > 0)
            names.Add(world.Layout.RoadDisplayName(legs[0].Road.Name));
        return names.Count switch
        {
            0 => "Road",
            1 => names[0],
            2 => $"{names[0]} → {names[1]}",
            _ => $"{names[0]} → … → {names[^1]} ({names.Count} roads)",
        };
    }

    private static Vector3[] SampleRouteWaypoints(IReadOnlyList<RouteLeg> legs)
    {
        const double sampleStep = 24.0;
        List<Vector3> pts = [];
        for (int i = 0; i < legs.Count; i++)
        {
            RouteLeg leg = legs[i];
            double dist = leg.Distance;
            int steps = Math.Max(1, (int)Math.Ceiling(dist / sampleStep));
            for (int s = 0; s <= steps; s++)
            {
                if (i > 0 && s == 0) continue;
                double frac = (double)s / steps;
                double along = leg.FromMetres + (leg.ToMetres - leg.FromMetres) * frac;
                Vector3 p = leg.Road.At(Math.Clamp(along, 0, leg.Road.Length)).Feet;
                if (pts.Count == 0 || Vector3.DistanceSquared(pts[^1], p) > 0.25f)
                    pts.Add(p);
            }
        }
        return [.. pts];
    }

    private bool TryResolveTargetOnNetwork(
        string? targetQuery,
        double? targetWorldX,
        double? targetWorldZ,
        string? targetLabel,
        RoadDirection? directionOverride,
        out OnRoad targetOnRoad,
        out string destLabel,
        out string? refusal,
        out Vector3? targetWorldPoint)
    {
        RoadNetwork network = world.Layout.TravelNetwork;
        Road grainRoad = world.Layout.TravelGrainRoad;
        targetOnRoad = default;
        destLabel = "";
        refusal = null;
        targetWorldPoint = null;

        if (!string.IsNullOrWhiteSpace(targetQuery))
        {
            string norm = targetQuery.Trim().ToLowerInvariant();
            if (norm is "northbank" or "nb" or "backward" or "back")
            {
                targetOnRoad = network.PlaceNamed("northbank");
                targetWorldPoint = targetOnRoad.At().Feet;
                destLabel = "Northbank";
                return true;
            }
            if (norm is "redgate" or "rg" or "forward")
            {
                targetOnRoad = network.PlaceNamed("redgate");
                targetWorldPoint = targetOnRoad.At().Feet;
                destLabel = "Redgate";
                return true;
            }
            if (norm is "winter-porte" or "winter porte" or "winter_porte" or "porte")
            {
                Vector3 porteGate = world.Land.WinterPorte.GateWorld;
                targetWorldPoint = new Vector3(porteGate.X, (float)world.Land.Ground.HeightAt(porteGate.X, porteGate.Z), porteGate.Z);
                if (network.TryGetPlace(ChaosPorteSite.SiteId, out OnRoad portePos))
                {
                    targetOnRoad = portePos;
                    targetWorldPoint = portePos.At().Feet;
                    destLabel = ChaosPorteSite.SiteName;
                    return true;
                }
                destLabel = ChaosPorteSite.SiteName;
                refusal = $"No built road reaches {ChaosPorteSite.SiteName}.";
                return false;
            }
            if (norm is "bend" or "grain-bend" or "road-bend" or "grain bend"
                && world.ValleyMapBook.PrimaryGrainBend is { } bend)
            {
                targetOnRoad = new OnRoad(grainRoad, Math.Clamp(bend.AlongMetres, 0, grainRoad.Length));
                targetWorldPoint = targetOnRoad.At().Feet;
                destLabel = "Grain road bend";
                return true;
            }
            if (network.TryGetPlace(norm, out OnRoad directPlace))
            {
                targetOnRoad = directPlace;
                targetWorldPoint = directPlace.At().Feet;
                destLabel = world.Layout.PlaceDisplayName(norm);
                return true;
            }
            if (world.ValleyMapBook.TryResolveNamedPoint(targetQuery, out string id, out string name, out string kind, out double nwx, out double nwz))
            {
                targetWorldPoint = new Vector3((float)nwx, (float)world.Land.Ground.HeightAt(nwx, nwz), (float)nwz);
                if (network.TryGetPlace(id, out OnRoad namedPos))
                {
                    targetOnRoad = namedPos;
                    targetWorldPoint = namedPos.At().Feet;
                    destLabel = name;
                    return true;
                }
                if (world.Layout.ProjectNetworkRoad(nwx, nwz, out _, out double dist, skipDestroyedBridges: false) is OnRoad proj
                    && dist <= MaxRoadPickMetres)
                {
                    targetOnRoad = proj;
                    destLabel = name;
                    return true;
                }
                destLabel = name;
                refusal = kind == ChaosMapBook.KindOutpost
                    ? $"No built road reaches {name} — off-road travel comes later."
                    : $"No built road reaches {name} — pick a connected settlement or a stop along a built road.";
                return false;
            }
        }

        if (targetWorldX is double wx && targetWorldZ is double wz)
        {
            targetWorldPoint = new Vector3((float)wx, (float)world.Land.Ground.HeightAt(wx, wz), (float)wz);
            if (world.Layout.ProjectNetworkRoad(wx, wz, out _, out double dist, skipDestroyedBridges: false) is OnRoad proj
                && dist <= MaxRoadPickMetres)
            {
                targetOnRoad = proj;
                destLabel = !string.IsNullOrWhiteSpace(targetLabel)
                    ? targetLabel!
                    : string.Create(CultureInfo.InvariantCulture,
                        $"{world.Layout.RoadDisplayName(proj.Road.Name)} ({proj.Metres:0} m)");
                return true;
            }
            destLabel = !string.IsNullOrWhiteSpace(targetLabel)
                ? targetLabel!
                : world.Layout.DescribeOpenGroundAt(targetWorldPoint.Value);
            return false;
        }

        if (directionOverride is RoadDirection dir)
        {
            targetOnRoad = dir == RoadDirection.Forward
                ? new OnRoad(grainRoad, grainRoad.Length)
                : new OnRoad(grainRoad, 0);
            targetWorldPoint = targetOnRoad.At().Feet;
            destLabel = DestinationName(dir);
            return true;
        }

        return false;
    }

    private bool TryResolveOrigin(
        OnRoad targetOnRoad,
        out OnRoad fromOnRoad,
        out string originLabel,
        out RouteLeg? approachLeg,
        out string? refusal)
    {
        RoadNetwork network = world.Layout.TravelNetwork;
        Road grainRoad = world.Layout.TravelGrainRoad;
        fromOnRoad = default;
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
            if (network.TryGetRoad(current.Road.Name, out _))
            {
                fromOnRoad = current;
                originLabel = world.Layout.DescribeBankAt(current, world.Travel.Held?.By);
                return true;
            }
            if (world.Layout.TryParseApproachRoad(current.Road.Name, out _, out OnRoad join))
            {
                fromOnRoad = join;
                double remainingApproach = current.Road.Length - current.Metres;
                if (remainingApproach > ApproachLegMinMetres)
                    approachLeg = new RouteLeg(current.Road, current.Metres, current.Road.Length, RoadDirection.Forward);
                originLabel = world.Layout.DescribeBankAt(join);
                return true;
            }
            if (!FieldRoad.IsFieldRoad(current.Road))
            {
                refusal = "Not on a built road.";
                return false;
            }
            // Active across-country field leg: fall through to check whether the traveller is currently
            // within clear joining reach of a built road (e.g. just set out from Redgate or passing a road)
            // so built-road route options stay available to switch to on the card!
        }
        else if (!world.IsOnValley)
        {
            refusal = "Leave the Watchhouse and walk to the grain road first.";
            return false;
        }

        Vector3 playerValley = world.Travel.IsActive
            ? world.Atlas.In(ChaosMap.Valley, world.Travel.Where()).Feet
            : world.PlayerValleyWorldFeet();
        OnRoad? rawJoinOpt = world.Layout.ProjectNetworkRoad(playerValley.X, playerValley.Z, out Vector3 rawJoinValley, out double rawDist, skipDestroyedBridges: true);

        if (rawJoinOpt is not OnRoad rawJoin || rawDist > MaxRoadJoinMetres)
        {
            // Keep signpost-side departures working when standing at a town signpost that sits outside the 6 m road band (e.g. Redgate's NorthbankPost).
            string place = world.PlayerSpot.Place;
            if ((place == ChaosMap.Redgate || world.Travel.IsActive) && IsNearSignpost(playerValley, world.Layout.NorthbankPost.At))
            {
                fromOnRoad = new OnRoad(grainRoad, grainRoad.Length);
                originLabel = "Redgate";
                return true;
            }
            if ((place == ChaosMap.Northbank || world.Travel.IsActive) && IsNearSignpost(playerValley, world.Layout.RedgatePost.At))
            {
                fromOnRoad = new OnRoad(grainRoad, 0);
                originLabel = "Northbank";
                return true;
            }
            if (rawJoinOpt is OnRoad nearest)
            {
                fromOnRoad = nearest;
                originLabel = world.Layout.DescribeBankAt(nearest);
            }
            refusal = rawJoinOpt is { Road.Name: ChaosMap.TravelGrainRoadName }
                ? "Walk to the grain road first."
                : "Walk to a built road first.";
            return false;
        }

        // Determine initial direction on rawJoin.Road (strictly from static geometry via nominal route) so obstacle approach sides stay preserved across multi-leg trips too.
        double directionTargetAlong = targetOnRoad.Road == rawJoin.Road
            ? targetOnRoad.Metres
            : DetermineInitialAlongTarget(network, rawJoin, targetOnRoad);

        double effectiveMetres = world.Layout.PreserveObstacleApproachSide(rawJoin, directionTargetAlong);
        OnRoad effectiveJoin = new(rawJoin.Road, effectiveMetres);
        Vector3 effectiveJoinValley = Math.Abs(effectiveMetres - rawJoin.Metres) < 1e-6
            ? rawJoinValley
            : rawJoin.Road.At(effectiveMetres).Feet;
        double approachDist = double.Hypot(playerValley.X - effectiveJoinValley.X, playerValley.Z - effectiveJoinValley.Z);
        fromOnRoad = effectiveJoin;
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

    private double DetermineInitialAlongTarget(RoadNetwork network, OnRoad from, OnRoad to)
    {
        ChaosRoutePolicy blind = new(world, this, RoadDirection.Forward, ignoreKnownBlocks: true);
        RoutePreview? preview = network.BestRoute(from, to, world.Clock.Now, blind);
        if (preview is { Legs.Count: > 0 })
        {
            RouteLeg first = preview.Legs[0].Leg;
            if (first.Road == from.Road)
                return first.Direction == RoadDirection.Forward ? from.Road.Length : 0;
        }
        return from.Metres;
    }

    private bool IsNearSignpost(Vector3 playerValley, in Spot signpostSpot)
    {
        Vector3 postValley = world.Atlas.In(ChaosMap.Valley, signpostSpot).Feet;
        return double.Hypot(playerValley.X - postValley.X, playerValley.Z - postValley.Z) <= 3.0;
    }

    /// <summary>
    /// Verifies that no water, crater, sheer drop, solid wall, rock, building, or shut gate lies between
    /// the player's standing spot and the road join point.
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
                return "Water stands between you and the road — walk to a dry stretch first.";
            if (world.Land.IsRoadCratered(sx, sz, col.SurfaceY))
                return "A crater stands between you and the road — walk to a clear stretch first.";
            if (i > 0 && Math.Abs(col.SurfaceY - prevY) > 1.6)
                return "Steep ground stands between you and the road — walk onto the road first.";
            prevY = col.SurfaceY;
        }

        if (dist > 0.05 && world.Land.Structures.StaticObstacleBlocksSegment(playerValley, joinValley))
            return "Something solid stands between you and the road — walk around to the road first.";

        if (dist > 0.05 && world.Roster.PresenceOf(world.Player) == Presence.Awake)
        {
            Vector3 playerScene = world.PlayerSceneFeet;
            Vector3 joinScene = world.Roster.InScene(ChaosMap.Valley, joinValley);
            if (world.Walk.Walled(ChaosPeople.PersonSize, playerScene, joinScene))
                return "Something solid stands between you and the road — walk around to the road first.";
        }
        return null;
    }

    /// <summary>Next world clock moment at which a moving road or across-country trip reaches a blasted crater in its direction of travel.</summary>
    internal double? NextCraterHitAt
    {
        get
        {
            if (!world.Land.HasVoxelEdits || world.Clock.StoppedBy is not null) return null;
            RoadTravel travel = world.Travel;
            if (!travel.IsActive || travel.Phase != TravelPhase.Moving || travel.Course is not RoadCourse course) return null;
            if (!world.Layout.TravelNetwork.TryGetRoad(course.Road.Name, out _) && !FieldRoad.IsFieldRoad(course.Road)) return null;
            if (!(course.Speed > 0)) return null;
            if (FindNextCraterStop(course, course.At(world.Clock.Now)) is not double stopAt) return null;

            double delta = course.Direction == RoadDirection.Forward
                ? stopAt - course.Metres
                : course.Metres - stopAt;
            if (delta <= 0) return Math.Max(course.Since, world.Clock.Now);
            return Math.Max(course.Since, Math.Round(course.Since + delta / course.Speed, RoadCourse.TimeDigits));
        }
    }

    /// <summary>Interrupts a moving road or across-country trip cleanly at the exact crater edge discovered on approach.</summary>
    internal void HandleCraterAt(double moment)
    {
        if (!world.Land.HasVoxelEdits) return;
        RoadTravel travel = world.Travel;
        if (!travel.IsActive || travel.Phase != TravelPhase.Moving || travel.Course is not RoadCourse course) return;
        if (!world.Layout.TravelNetwork.TryGetRoad(course.Road.Name, out _) && !FieldRoad.IsFieldRoad(course.Road)) return;

        double cur = course.At(moment);
        double probe = course.Direction == RoadDirection.Forward
            ? Math.Max(0, cur - 0.05)
            : Math.Min(course.Road.Length, cur + 0.05);
        if (FindNextCraterStop(course, probe) is not double stopAt) return;
        if (Math.Abs(stopAt - cur) > 0.05) return;

        bool isField = FieldRoad.IsFieldRoad(course.Road);
        string why = isField
            ? "The ground ahead is broken by a crater."
            : "The road ahead is broken by a crater.";
        LastEvent = isField
            ? "Stopped before a crater ahead. Stand here, wait, or turn back."
            : "Stopped before a road crater. Stand here, wait, or turn back.";
        world.LastNotice = LastEvent;
        world.Clock.Interrupt("crater", why);
    }

    internal static string OriginName(RoadDirection direction) =>
        direction == RoadDirection.Forward ? "Northbank" : "Redgate";

    internal static string DestinationName(RoadDirection direction) =>
        direction == RoadDirection.Forward ? "Redgate" : "Northbank";

    internal string DestinationLabelFor(Road road, RoadDirection direction)
    {
        if (FieldRoad.IsFieldRoad(road))
            return world.Layout.DescribeOpenGroundAt(road.At(direction == RoadDirection.Forward ? road.Length : 0).Feet);
        if (world.Layout.RoadMetaByName.TryGetValue(road.Name, out ChaosRoadMeta? meta))
            return direction == RoadDirection.Forward ? meta.EndLabel : meta.StartLabel;
        return DestinationName(direction);
    }

    private string TripOriginFallback(IReadOnlyList<RouteLeg> allLegs, OnRoad displayOnRoad)
    {
        if (allLegs.Count > 0)
        {
            RouteLeg first = allLegs[0];
            if (world.Layout.TravelNetwork.TryGetRoad(first.Road.Name, out _))
                return world.Layout.DescribeBankAt(new OnRoad(first.Road, first.FromMetres));
            if (world.Layout.TryParseApproachRoad(first.Road.Name, out _, out OnRoad join))
                return world.Layout.DescribeBankAt(join);
            if (FieldRoad.IsFieldRoad(first.Road))
                return world.Layout.DescribeOpenGroundAt(first.Road.At(first.FromMetres).Feet);
        }
        return world.Layout.DescribeBankAt(displayOnRoad);
    }

    internal string DescribeGateBlock(string gateName)
    {
        if (gateName == ChaosMap.WestGateOutsideId)
            return "Stopped outside Redgate's shut West Gate. Wait for it to open, stand here, or turn back.";
        if (gateName == ChaosMap.WestGateInsideId)
            return "Stopped inside Redgate's shut West Gate. Wait for it to open, stand here, or turn back.";
        if (FieldRoad.TryParseAreaGate(gateName, out ulong areaId) && areaId == ChaosOpenGround.WestGateAreaId)
            return "Stopped at Redgate's shut West Gate. Wait for it to open, stand here, or turn back.";
        if (ChaosOpenGround.TryParseBridgeCrossing(gateName, out int fieldBridgeIndex))
            return $"Stopped on the dry bank before broken Bridge #{fieldBridgeIndex}. Wait, stand here, detour, or turn back.";
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gateName, out int bridgeIndex, out bool isNorthApproach))
        {
            string side = world.Layout.DescribeBridgeSide(bridgeIndex, isNorthApproach);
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

        IReadOnlyList<RouteLeg> allLegs = travel.Legs;
        int legCount = Math.Max(1, allLegs.Count);
        int legIndex = Math.Clamp(travel.LegIndex, 0, legCount - 1);

        bool grainRoadOnly = allLegs.Count > 0 && allLegs.All(l =>
            l.Road.Name == ChaosMap.TravelGrainRoadName
            || l.Road.Name.StartsWith(ChaosValleyLayout.ApproachRoadPrefix, StringComparison.Ordinal));

        OnRoad displayOnRoad;
        double roadMetres;
        double targetMetres;
        double length;
        RoadDirection displayDir;
        string roadDisplayName;

        if (world.Layout.TravelNetwork.TryGetRoad(course.Road.Name, out _))
        {
            roadMetres = travel.Metres!.Value;
            targetMetres = course.Destination;
            length = course.Road.Length;
            displayDir = course.Direction;
            displayOnRoad = new OnRoad(course.Road, roadMetres);
            roadDisplayName = world.Layout.RoadDisplayName(course.Road.Name);
        }
        else if (world.Layout.TryParseApproachRoad(course.Road.Name, out _, out OnRoad join))
        {
            roadMetres = join.Metres;
            length = join.Road.Length;
            displayOnRoad = join;
            roadDisplayName = world.Layout.RoadDisplayName(join.Road.Name);
            IReadOnlyList<RouteLeg> remLegs = travel.RemainingLegs;
            if (remLegs.Count > 1 && remLegs[1].Road == join.Road)
            {
                targetMetres = remLegs[1].ToMetres;
                displayDir = remLegs[1].Direction;
            }
            else
            {
                targetMetres = join.Metres;
                displayDir = RoadDirection.Forward;
            }
        }
        else
        {
            roadMetres = travel.Metres!.Value;
            targetMetres = course.Destination;
            length = course.Road.Length;
            displayDir = course.Direction;
            displayOnRoad = new OnRoad(course.Road, roadMetres);
            roadDisplayName = world.Layout.RoadDisplayName(course.Road.Name);
        }

        double remaining = RemainingTripMetres(travel);
        double speed = FieldRoad.IsFieldRoad(course.Road)
            ? FootSpeedOnGround("field", world.Clock.Pace, weatherName)
            : RoadConditionAt(course.Road, course.Direction, travel.Metres!.Value, world.Clock.Now, travelMode).Speed;
        double expectedRemaining = speed > 0 ? Math.Round(remaining / speed, RoadCourse.TimeDigits) : 0;
        string liveCostText = FormatCosts(travel.IncurredCosts);
        double elapsedSeconds = travel.Elapsed;
        double elapsedDistance = travel.Distance;

        double fraction;
        double targetFraction;
        if (grainRoadOnly)
        {
            double gLen = world.Layout.TravelGrainRoad.Length;
            fraction = gLen > 0 ? Math.Clamp(roadMetres / gLen, 0, 1) : 0;
            targetFraction = gLen > 0 ? Math.Clamp(targetMetres / gLen, 0, 1) : 0;
            length = gLen;
        }
        else
        {
            double totalTrip = elapsedDistance + remaining;
            fraction = totalTrip > 1e-3 ? Math.Clamp(elapsedDistance / totalTrip, 0, 1) : 1.0;
            targetFraction = 1.0;
        }

        string origin = grainRoadOnly
            ? OriginName(displayDir)
            : tripOriginLabel ?? TripOriginFallback(allLegs, displayOnRoad);
        string dest = travel.Destination ?? DestinationLabelFor(course.Road, displayDir);
        string bankName = world.Layout.DescribeBankAt(displayOnRoad, travel.Held?.By);

        MeetingOffer? offer = world.Meetings.Offer;
        bool hasOffer = offer is not null;

        string phaseLabel = travel.IsSteppingDown ? "Stepping down…"
            : hasOffer ? (string.Equals(offer!.Journey, ChaosMap.RoadBandId, StringComparison.Ordinal) ? "Outriders ahead" : "Convoy ahead")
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
                                ? (travel.HasArrived
                                    ? (FieldRoad.IsFieldRoad(course.Road)
                                        ? $"Arrived at {dest} across country. Stand here to enter, or turn back."
                                        : $"Arrived at {dest} on {roadDisplayName}. Stand here to enter, or turn back.")
                                    : pending.Why)
                                : noticeText;

        string distanceText = grainRoadOnly
            ? string.Create(CultureInfo.InvariantCulture,
                $"{elapsedDistance:0} m travelled · {remaining:0} m to {dest} (metre {roadMetres:0} / {length:0} m)")
            : string.Create(CultureInfo.InvariantCulture,
                $"{elapsedDistance:0} m travelled · {remaining:0} m to {dest} ({roadDisplayName}, leg {legIndex + 1}/{legCount})");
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
            RoadName: roadDisplayName,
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
            StatusText: stopText,
            IsGrainRoadOnly: grainRoadOnly,
            LegIndex: legIndex,
            LegCount: legCount,
            ModeLabel: TravelModeLabel,
            CostText: liveCostText);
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
        string dest = travel.Destination ?? DestinationLabelFor(course.Road, course.Direction);
        OnRoad onRoad = world.Layout.TravelNetwork.TryGetRoad(course.Road.Name, out _)
            ? new OnRoad(course.Road, metres)
            : world.Layout.TryParseApproachRoad(course.Road.Name, out _, out OnRoad join)
                ? join
                : new OnRoad(course.Road, metres);
        string bank = world.Layout.DescribeBankAt(onRoad, travel.Held?.By);
        string origin = course.Road.Name == ChaosMap.TravelGrainRoadName
            ? OriginName(course.Direction)
            : tripOriginLabel ?? TripOriginFallback(travel.Legs, onRoad);

        return FormattableString.Invariant(
            $"active=true phase={travel.Phase} road=\"{onRoad.Road.Name}\" leg={travel.LegIndex + 1}/{Math.Max(1, travel.Legs.Count)} dir={course.Direction} route=\"{origin}->{dest}\" ")
            + FormattableString.Invariant(
            $"metres={onRoad.Metres:0.###}/{onRoad.Road.Length:0.###} target={course.Destination:0.###} remaining={remaining:0.###} elapsed={travel.Elapsed:0.###} dist={travel.Distance:0.###} ")
            + FormattableString.Invariant(
            $"clock={world.Clock.Now:0.###} pace={world.Clock.Pace:0.###} playback={travel.Playback:0.###} ")
            + FormattableString.Invariant(
            $"held={heldBy} pending={pendingBy} meeting={world.Meetings.Phase.ToString().ToLowerInvariant()} arrived={travel.HasArrived} steppingDown={travel.IsSteppingDown} lastLanding={lastLand} ")
            + FormattableString.Invariant(
            $"place=\"{where.Place}\" bank=\"{bank}\" pos=({valley.X:0.0},{valley.Y:0.0},{valley.Z:0.0}) yaw={world.PlayerYawDegrees:0.0} packGrain={world.PlayerGrain} wagon=\"{world.Convoy.StatusSummary}\"");
    }

    private double? FindNextCraterStop(in RoadCourse course, double fromAlong)
    {
        List<(double Start, double End)> intervals = EnsureCraterIntervals(course.Road);
        if (intervals.Count == 0) return null;

        double nextStop = course.NextStop;
        if (course.Direction == RoadDirection.Forward)
        {
            for (int i = 0; i < intervals.Count; i++)
            {
                (double start, double end) = intervals[i];
                if (fromAlong > start && fromAlong < end && IsCraterAt(course.Road, fromAlong))
                    return fromAlong;
                if (start >= fromAlong - EdgeTolerance && start <= nextStop)
                    return Math.Max(fromAlong, start);
            }
            return null;
        }

        for (int i = intervals.Count - 1; i >= 0; i--)
        {
            (double start, double end) = intervals[i];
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
        return IsCraterAtSpot(road, spot);
    }

    private bool IsCraterAtSpot(Road road, in Spot spot)
    {
        double surfaceY = spot.Feet.Y;
        if (FieldRoad.IsFieldRoad(road))
        {
            double groundY = world.Land.Ground.HeightAt(spot.Feet.X, spot.Feet.Z);
            // Keep elevated bridge-deck spans at deck Y; otherwise sample the charted ground surface at (x, z).
            if (surfaceY <= groundY + 0.75)
                surfaceY = groundY;
        }
        return world.Land.IsRoadCratered(spot.Feet.X, spot.Feet.Z, surfaceY);
    }

    private List<(double Start, double End)> EnsureCraterIntervals(Road road)
    {
        long version = world.Land.EditVersion;
        if (craterCacheVersion != version)
        {
            craterCacheVersion = version;
            craterIntervalsByRoad.Clear();
        }
        if (craterIntervalsByRoad.TryGetValue(road, out List<(double Start, double End)>? cached))
            return cached;

        if (craterIntervalsByRoad.Count >= 64)
            craterIntervalsByRoad.Clear();

        List<(double Start, double End)> intervals = [];
        craterIntervalsByRoad[road] = intervals;
        if (!world.Land.HasVoxelEdits) return intervals;

        bool inside = false;
        double startEdge = 0;
        double len = road.Length;
        for (double d = 0; d <= len; d += CoarseCraterStep)
        {
            Spot s = road.At(d);
            bool hit = world.Land.HasEditsInArea(s.Feet.X - 1.0, s.Feet.X + 1.0, s.Feet.Z - 1.0, s.Feet.Z + 1.0)
                && IsCraterAtSpot(road, s);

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
                intervals.Add((startEdge, clear));
                inside = false;
            }
        }
        if (inside)
            intervals.Add((startEdge, len));
        return intervals;
    }
}

/// <summary>Projects <see cref="TravelViewSummary"/> facts into the unified relief map travel bar.</summary>
internal static class ChaosTravelUi
{
    internal static uint WriteSummary(UiValueBuilder values, TravelViewSummary s, string controlsLine) =>
        values.Object(
            ("route", values.String(s.Route)),
            ("roadName", values.String(s.RoadName)),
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
            ("isGrainRoadOnly", values.Boolean(s.IsGrainRoadOnly)),
            ("legIndex", values.Number(s.LegIndex)),
            ("legCount", values.Number(s.LegCount)),
            ("modeLabel", values.String(s.ModeLabel)),
            ("costText", values.String(s.CostText)),
            ("controls", values.String(controlsLine)));
}
