using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;
using RustyWorlds.Weather;

namespace Chaos.World;

/// <summary>
/// Patch's map-travel sightings &amp; escort defaults kept as Chaos tuning settings
/// (last-known party markers with age, auto-stop only for danger/obstacles, fast time while escorting).
/// </summary>
internal sealed record ChaosMapTravelSettings(
    bool ShowLastKnownPartyMarkers = true,
    bool AutoStopOnlyForDangerOrObstacle = true,
    bool FastTimeWhileEscorting = true);

/// <summary>
/// Serializable state for following/escorting a live wagon and remembering when the player checked a stale
/// sighting/report spot and found the wagon gone with no fresh tracks.
/// </summary>
internal sealed record WagonTrailState(
    bool EscortingWagon = false,
    double? TrailLostAt = null,
    double? TrailLostWorldX = null,
    double? TrailLostWorldZ = null,
    string? TrailLostPlace = null,
    long TrailLostForAccount = 0,
    string? EscortingPartyId = null,
    double? BandLostAt = null,
    double? BandLostWorldX = null,
    double? BandLostWorldZ = null,
    string? BandLostPlace = null,
    long BandLostForAccount = 0)
{
    internal string? ActiveFollowPartyId =>
        !string.IsNullOrWhiteSpace(EscortingPartyId)
            ? EscortingPartyId
            : (EscortingWagon ? ChaosMap.GrainWagonId : null);
}

/// <summary>
/// Chaos implementation of <see cref="ISightingRules"/> for terrain- and weather-dependent sightings,
/// directional wheel tracks, dated secondhand reports, and developer-only truth diagnostics.
/// Never leaks unseen simulation state into player knowledge or map markers.
/// </summary>
internal sealed class ChaosSightings : ISightingRules
{
    /// <summary>Geometric range watch opening/closing the player-to-grain-wagon sighting window.</summary>
    internal const string WagonSightingRangeWatchId = "player:grain-wagon:sight";

    /// <summary>Directed sighting watch for the player spotting the grain wagon.</summary>
    internal const string PlayerWatchesWagonId = "player->grain-wagon";

    /// <summary>Geometric range watch opening/closing the sighting window between player and Ridge Outriders.</summary>
    internal const string BandSightingRangeWatchId = "player:road-band:sight";

    /// <summary>Directed sighting watches for player spotting Ridge Outriders and Ridge Outriders spotting player.</summary>
    internal const string PlayerWatchesBandId = "player->road-band";
    internal const string BandWatchesPlayerId = "road-band->player";

    /// <summary>Outer geometric range for the wagon sighting watch (slightly above Fine sightline cap so weather/terrain decides).</summary>
    internal const double WagonSightingOuterRangeMetres = 260.0;
    internal const double WagonSightingExitRangeMetres = 280.0;

    /// <summary>Outer geometric range for the asymmetric Ridge Outriders sighting watches (above keen Fine 290 m + ridge bonus).</summary>
    internal const double BandSightingOuterRangeMetres = 330.0;
    internal const double BandSightingExitRangeMetres = 350.0;

    /// <summary>Asymmetric Ridge Outriders (scout Tamsin) sightline caps on open road before elevation/cover modifiers.</summary>
    internal const double BandFineSightRangeMetres = 290.0;
    internal const double BandRainSightRangeMetres = 175.0;
    internal const double BandMistSightRangeMetres = 95.0;
    internal const double BandStormSightRangeMetres = 60.0;
    internal const double BandElevationBonusMetres = 25.0;
    internal const double BandOffRoadCoverMultiplier = 0.35;

    /// <summary>
    /// Anchored world-clock look interval inside the geometric sighting window.
    /// Small enough (4 s ≈ 5.6 m of wagon travel) that a marker never visibly runs on behind a ridge even at 60×.
    /// </summary>
    internal const double WagonCheckEverySeconds = 4.0;

    /// <summary>Close-range radius within which the player inspects wheel tracks on the road.</summary>
    internal const double TraceInspectRangeMetres = 35.0;
    internal const double TraceInspectExitRangeMetres = 45.0;

    /// <summary>Clear-weather and adverse-weather sightline caps in metres.</summary>
    internal const double FineSightRangeMetres = 240.0;
    internal const double RainSightRangeMetres = 140.0;
    internal const double MistSightRangeMetres = 110.0;
    internal const double StormSightRangeMetres = 85.0;

    private const double ObserverEyeHeightMetres = 1.75;
    private const double WagonTopHeightMetres = 2.35;
    private const double TerrainOcclusionMarginMetres = 0.35;
    private const double TerrainSampleStepMetres = 16.0;

    private readonly ChaosWorld world;

    internal ChaosSightings(ChaosWorld world) => this.world = world;

    /// <summary>Last sighting warning raised for the player (if any).</summary>
    internal string? LastWarning { get; private set; }

    /// <summary>Maximum clear sightline distance for the local weather kind at <paramref name="worldX"/>, <paramref name="worldZ"/>.</summary>
    internal double SightRangeMetresAt(double worldX, double worldZ, double moment, out string weatherKind)
    {
        weatherKind = world.WeatherKindAt(worldX, worldZ, moment);
        return weatherKind switch
        {
            "Storm" => StormSightRangeMetres,
            "Mist" => MistSightRangeMetres,
            "Rain" => RainSightRangeMetres,
            _ => FineSightRangeMetres,
        };
    }

    /// <summary>
    /// Evaluates whether <paramref name="observer"/> has an unobstructed weather- and terrain-legal sightline to
    /// <paramref name="target"/> at <paramref name="moment"/>. Purely geometric + weather + static <see cref="ChaosLand"/>.
    /// </summary>
    internal bool HasSightline(
        in Spot observer,
        in Spot target,
        double moment,
        out double distanceMetres,
        out double maxRangeMetres,
        out string reason)
    {
        if (!world.Atlas.Together(observer.Place, target.Place) || !world.Atlas.Together(observer.Place, ChaosMap.Valley))
        {
            distanceMetres = double.PositiveInfinity;
            maxRangeMetres = 0;
            reason = "different place (indoors)";
            return false;
        }

        Vector3 a = world.Atlas.In(ChaosMap.Valley, observer).Feet;
        Vector3 b = world.Atlas.In(ChaosMap.Valley, target).Feet;
        distanceMetres = double.Hypot(b.X - a.X, b.Z - a.Z);

        double midX = 0.5 * (a.X + b.X);
        double midZ = 0.5 * (a.Z + b.Z);
        maxRangeMetres = SightRangeMetresAt(midX, midZ, moment, out string weatherKind);
        if (distanceMetres > maxRangeMetres)
        {
            reason = FormattableString.Invariant($"beyond {weatherKind} sight range ({distanceMetres:0} m > {maxRangeMetres:0} m)");
            return false;
        }

        if (distanceMetres > 12.0)
        {
            double eyeY = Math.Max(a.Y, world.Land.ColumnAt(a.X, a.Z).StandY) + ObserverEyeHeightMetres;
            double targetTopY = Math.Max(b.Y, world.Land.ColumnAt(b.X, b.Z).StandY) + WagonTopHeightMetres;
            int steps = Math.Clamp((int)Math.Ceiling(distanceMetres / TerrainSampleStepMetres), 2, 24);
            for (int i = 1; i < steps; i++)
            {
                double t = (double)i / steps;
                double sx = a.X + (b.X - a.X) * t;
                double sz = a.Z + (b.Z - a.Z) * t;
                double lineY = eyeY + (targetTopY - eyeY) * t;
                double groundY = world.Land.ColumnAt(sx, sz).StandY;
                if (groundY > lineY + TerrainOcclusionMarginMetres)
                {
                    reason = FormattableString.Invariant($"blocked by ridge/terrain at {t * distanceMetres:0} m (ground {groundY:0.1} m > ray {lineY:0.1} m)");
                    return false;
                }
            }
        }

        reason = FormattableString.Invariant($"clear sightline ({distanceMetres:0} m / {maxRangeMetres:0} m in {weatherKind})");
        return true;
    }

    /// <summary>
    /// Evaluates the Ridge Outriders' asymmetric sightline onto the player: keen scout Tamsin spots open-road
    /// travellers farther than the player sees in Fine/Rain (+elevation bonus), while off-road detours, crouching,
    /// Mist/Storm, and terrain ridges cut detection so the player can either get a timely warning or slip past unseen.
    /// </summary>
    internal bool HasBandSightline(
        in Spot bandSpot,
        in Spot playerSpot,
        double moment,
        out double distanceMetres,
        out double maxRangeMetres,
        out string reason)
    {
        if (!world.Atlas.Together(bandSpot.Place, playerSpot.Place) || !world.Atlas.Together(bandSpot.Place, ChaosMap.Valley))
        {
            distanceMetres = double.PositiveInfinity;
            maxRangeMetres = 0;
            reason = "different place (indoors)";
            return false;
        }

        Vector3 a = world.Atlas.In(ChaosMap.Valley, bandSpot).Feet;
        Vector3 b = world.Atlas.In(ChaosMap.Valley, playerSpot).Feet;
        distanceMetres = double.Hypot(b.X - a.X, b.Z - a.Z);

        double midX = 0.5 * (a.X + b.X);
        double midZ = 0.5 * (a.Z + b.Z);
        string weatherKind = world.WeatherKindAt(midX, midZ, moment);
        double baseRange = weatherKind switch
        {
            "Storm" => BandStormSightRangeMetres,
            "Mist" => BandMistSightRangeMetres,
            "Rain" => BandRainSightRangeMetres,
            _ => BandFineSightRangeMetres,
        };

        double bandY = Math.Max(a.Y, world.Land.ColumnAt(a.X, a.Z).StandY);
        double playerY = Math.Max(b.Y, world.Land.ColumnAt(b.X, b.Z).StandY);
        if (bandY - playerY >= 4.0)
            baseRange += BandElevationBonusMetres;

        bool playerUsingCover = world.PlayerCrouches || IsPlayerOffBuiltRoad(b);
        if (playerUsingCover)
            baseRange *= BandOffRoadCoverMultiplier;

        maxRangeMetres = baseRange;
        string coverNote = playerUsingCover ? " with off-road/crouch cover" : " on open road";
        if (distanceMetres > maxRangeMetres)
        {
            reason = FormattableString.Invariant($"beyond outrider {weatherKind} lookout ({distanceMetres:0} m > {maxRangeMetres:0} m{coverNote})");
            return false;
        }

        if (distanceMetres > 12.0)
        {
            double eyeY = bandY + ObserverEyeHeightMetres;
            double targetTopY = playerY + (world.PlayerCrouches ? 1.15 : 1.75);
            int steps = Math.Clamp((int)Math.Ceiling(distanceMetres / TerrainSampleStepMetres), 2, 24);
            for (int i = 1; i < steps; i++)
            {
                double t = (double)i / steps;
                double sx = a.X + (b.X - a.X) * t;
                double sz = a.Z + (b.Z - a.Z) * t;
                double lineY = eyeY + (targetTopY - eyeY) * t;
                double groundY = world.Land.ColumnAt(sx, sz).StandY;
                if (groundY > lineY + TerrainOcclusionMarginMetres)
                {
                    reason = FormattableString.Invariant($"blocked by ridge/terrain at {t * distanceMetres:0} m (ground {groundY:0.1} m > ray {lineY:0.1} m)");
                    return false;
                }
            }
        }

        reason = FormattableString.Invariant($"outrider scout sightline ({distanceMetres:0} m / {maxRangeMetres:0} m in {weatherKind}{coverNote})");
        return true;
    }

    private bool IsPlayerOffBuiltRoad(in Vector3 playerValleyFeet)
    {
        if (world.Travel.IsActive && world.Travel.Course is { Road: Road activeRoad })
            return FieldRoad.IsFieldRoad(activeRoad);
        Road patrolled = world.RoadBand.Way?.Road ?? world.Layout.TravelGrainRoad;
        double minDistSq = double.PositiveInfinity;
        IReadOnlyList<Vector3> pts = patrolled.Points;
        for (int i = 0; i < pts.Count; i++)
        {
            double dx = playerValleyFeet.X - pts[i].X;
            double dz = playerValleyFeet.Z - pts[i].Z;
            double dSq = dx * dx + dz * dz;
            if (dSq < minDistSq) minDistSq = dSq;
        }
        return minDistSq > 25.0 * 25.0;
    }

    public SightingCheck Check(SightingWatch watch, double moment, in Spot observer, in Spot target)
    {
        if (string.Equals(watch.Id, BandWatchesPlayerId, StringComparison.Ordinal))
        {
            if (!world.RoadBand.HasActiveFighters) return SightingCheck.None;
            if (!HasBandSightline(observer, target, moment, out _, out _, out _))
                return SightingCheck.None;
            return SightingCheck.Clear(
                observedAt: target,
                how: How.Saw,
                sure: Sure.Certain,
                what: "Spotted lone traveller",
                within: 0f);
        }

        if (string.Equals(watch.Id, PlayerWatchesBandId, StringComparison.Ordinal))
        {
            if (!world.RoadBand.HasActiveFighters) return SightingCheck.None;
            if (!HasSightline(observer, target, moment, out _, out _, out _))
                return SightingCheck.None;
            return SightingCheck.Clear(
                observedAt: target,
                how: How.Saw,
                sure: Sure.Certain,
                what: world.RoadBand.DescribeMovement(moment),
                within: 0f);
        }

        if (!HasSightline(observer, target, moment, out _, out _, out _))
            return SightingCheck.None;

        string what = DescribeVisibleWagon(moment, target);
        return SightingCheck.Clear(
            observedAt: target,
            how: How.Saw,
            sure: Sure.Certain,
            what: what,
            within: 0f);
    }

    public Account? OnTrace(string observer, Trace trace, float left, double moment)
    {
        if (left < ChaosWeather.TrackVisibleThreshold) return null;
        bool isWagon = trace.What.StartsWith(ChaosMap.GrainWagonId, StringComparison.OrdinalIgnoreCase);
        bool isBand = !isWagon && trace.What.StartsWith(ChaosMap.RoadBandId, StringComparison.OrdinalIgnoreCase);
        if (!isWagon && !isBand) return null;

        string matter = isWagon ? ChaosMap.GrainWagonId : ChaosMap.RoadBandId;
        // Never overwrite a live direct sighting with same-moment tracks right under the party's feet.
        if (moment - trace.At <= WagonCheckEverySeconds && world.Sightings.SeesNow(observer, matter))
            return null;

        string heading = DescribeTrackHeading(trace, world.Layout.BandRidgeRoadLabel);
        string clarity = left >= 0.65f ? "fresh" : left >= 0.35f ? "fading" : "faint";
        string what = isWagon
            ? $"Wheel tracks ({clarity}), {heading}"
            : $"Boot & hoof tracks ({clarity}), {heading}";
        return new Account(matter, what)
        {
            At = trace.At,
            Where = trace.Where,
            Within = 12f,
            // Tracks are indirect evidence (Fairly), so a direct sighting (Certain) always outranks them at the same moment.
            Sure = Sure.Fairly,
        };
    }

    public SightingReaction React(SightingEvent happened)
    {
        if (!string.Equals(happened.Observer, "player", StringComparison.Ordinal))
            return SightingReaction.Note;

        if (string.Equals(happened.Matter, ChaosMap.GrainWagonId, StringComparison.Ordinal)
            || string.Equals(happened.Matter, ChaosMap.RoadBandId, StringComparison.Ordinal))
        {
            if (happened.Kind == SightingEventKind.LostSight)
                world.OnPartySightLost(happened.Matter, happened);
            else if (happened.Kind is SightingEventKind.Spotted or SightingEventKind.FoundTrace or SightingEventKind.ReceivedReport)
                world.OnNewPartyKnowledge(happened.Matter, happened);
        }

        if (happened.Kind == SightingEventKind.Spotted)
        {
            if (string.Equals(happened.Matter, ChaosMap.RoadBandId, StringComparison.Ordinal))
            {
                // Hostile armed outriders are danger: warn & interrupt once per distinct encounter (resetting on
                // range exit, patrol turnaround, or fresh trip), so later encounters always warn without spamming mid-encounter.
                if (!world.RoadBand.TryConsumeEncounterWarning())
                    return SightingReaction.Note;
                const string warning = "Spotted the Ridge outriders ahead — turn back, slip off-road, or press on.";
                return world.Travel.IsActive ? SightingReaction.Interrupt(warning) : SightingReaction.Warn(warning);
            }
            if (!happened.Reacquired)
            {
                if (world.Travel.IsActive && !world.MapSettings.AutoStopOnlyForDangerOrObstacle)
                    return SightingReaction.Interrupt("Spotted the grain wagon on the road.");
                return SightingReaction.Warn("Spotted the grain wagon.");
            }
        }

        if (happened.Kind == SightingEventKind.FoundTrace)
            return SightingReaction.Warn(happened.Record?.What ?? "Found fresh tracks on the road.");

        return SightingReaction.Note;
    }

    public void Warned(SightingEvent happened, string why)
    {
        LastWarning = why;
        world.LastNotice = why;
    }

    private string DescribeVisibleWagon(double moment, in Spot target)
    {
        // Describe only visible movement and heading — never unseen cargo sacks from a distance.
        if (world.Convoy.Journeys.TryGet(ChaosMap.GrainWagonId, out Journey? way))
        {
            if (way.Held is not null || way.Speed <= 0)
                return "Grain wagon halted on the grain road";
            string dir = way.Road.Name == ChaosMap.GrainRoadReturnName
                ? "moving north toward Northbank"
                : "moving south toward Redgate";
            return $"Grain wagon {dir}";
        }
        string compass = FormatCompass(target.Yaw);
        return $"Grain wagon headed {compass}";
    }

    internal static string DescribeTrackHeading(Trace trace, string ridgeRoadLabel = "the ridge road")
    {
        if (trace.What.Contains("(ridge-down)", StringComparison.OrdinalIgnoreCase))
            return $"headed {FormatCompass(trace.Where.Yaw)} down {ridgeRoadLabel}";
        if (trace.What.Contains("(ridge-up)", StringComparison.OrdinalIgnoreCase))
            return $"headed {FormatCompass(trace.Where.Yaw)} up {ridgeRoadLabel}";
        if (trace.What.Contains("(porte-south)", StringComparison.OrdinalIgnoreCase))
            return $"headed {FormatCompass(trace.Where.Yaw)} from Winter Porte";
        if (trace.What.Contains("(return)", StringComparison.OrdinalIgnoreCase))
            return "headed north toward Northbank";
        if (trace.What.Contains("(outbound)", StringComparison.OrdinalIgnoreCase))
            return "headed south toward Redgate";
        return $"headed {FormatCompass(trace.Where.Yaw)}";
    }

    internal static string FormatCompass(float yawRadians)
    {
        Vector3 fwd = Facing.Forward(yawRadians);
        double deg = Math.Atan2(fwd.X, -fwd.Z) * (180.0 / Math.PI);
        if (deg < 0) deg += 360.0;
        return deg switch
        {
            < 22.5 or >= 337.5 => "north",
            < 67.5 => "northeast",
            < 112.5 => "east",
            < 157.5 => "southeast",
            < 202.5 => "south",
            < 247.5 => "southwest",
            < 292.5 => "west",
            _ => "northwest",
        };
    }

    /// <summary>
    /// Developer-only truth readout comparing what the player's map knows (<see cref="RoadSightings.Best"/>)
    /// against the real hidden wagon position, LOS/weather reason, watch state, and surviving wheel tracks.
    /// Never shown on the ordinary player map.
    /// </summary>
    internal string DescribeTruthDebug(double now)
    {
        Spot playerSpot = world.PlayerSpot;
        SightingRecord? known = ChaosWorld.BestSpatialWagonRecord(world.Sightings.Best("player", ChaosMap.GrainWagonId, now));
        string knownStr = known is null
            ? "none"
            : FormattableString.Invariant(
                $"{known.Kind}({known.How},ev={ChaosKnowingRules.FormatClock(known.EventAt)},heard={ChaosKnowingRules.FormatClock(known.LearnedAt)},at=({known.Where?.Feet.X:0.0},{known.Where?.Feet.Z:0.0}),what=\"{known.What}\")");

        string lostStr = world.IsWagonTrailLost(now) && world.WagonTrail.TrailLostAt is double lostAt
            ? FormattableString.Invariant($" lostAt={ChaosKnowingRules.FormatClock(lostAt)}@({world.WagonTrail.TrailLostWorldX:0.0},{world.WagonTrail.TrailLostWorldZ:0.0})")
            : "";

        string truthStr;
        string losStr;
        if (world.Convoy.Way is { } way)
        {
            double along = way.At(now);
            Spot realSpot = way.SpotAt(along);
            bool visible = HasSightline(playerSpot, realSpot, now, out double dist, out double maxR, out string reason);
            truthStr = FormattableString.Invariant(
                $"road={way.Road.Name} along={along:0.0}m pos=({realSpot.Feet.X:0.0},{realSpot.Feet.Y:0.0},{realSpot.Feet.Z:0.0}) inPlay={way.InPlay} held={way.Held?.By ?? "none"} sacks={world.Convoy.OnWagon}");
            losStr = FormattableString.Invariant($"visible={visible} dist={dist:0.0}m cap={maxR:0}m reason=\"{reason}\"");
        }
        else
        {
            truthStr = world.Convoy.IsWagonHome ? "parked-at-northbank" : "none";
            losStr = "no-active-journey";
        }

        bool inSight = world.Sightings.SeesNow("player", ChaosMap.GrainWagonId);
        List<(Trace Trace, float Left)> surviving = [];
        world.RoadTraces.Find(now, surviving);
        int visibleTraces = 0;
        for (int i = 0; i < surviving.Count; i++)
            if (surviving[i].Left >= ChaosWeather.TrackVisibleThreshold) visibleTraces++;

        string bandBlock = DescribeBandTruthDebug(playerSpot, now);
        return FormattableString.Invariant(
            $"clock={ChaosKnowingRules.FormatClock(now)} inSight={inSight} escorting={world.WagonTrail.EscortingWagon} follow={world.WagonTrail.ActiveFollowPartyId ?? "none"} settings=(markers={world.MapSettings.ShowLastKnownPartyMarkers},stopDangerOnly={world.MapSettings.AutoStopOnlyForDangerOrObstacle},fastEscort={world.MapSettings.FastTimeWhileEscorting}) playerKnows=[{knownStr}{lostStr}] truth=[{truthStr}] los=[{losStr}] traces={visibleTraces} | band=[{bandBlock}]");
    }

    private string DescribeBandTruthDebug(in Spot playerSpot, double now)
    {
        SightingRecord? bandKnown = ChaosWorld.BestSpatialPartyRecord(world.Sightings.Best("player", ChaosMap.RoadBandId, now));
        string knownStr = bandKnown is null
            ? "none"
            : FormattableString.Invariant(
                $"{bandKnown.Kind}({bandKnown.How},ev={ChaosKnowingRules.FormatClock(bandKnown.EventAt)},at=({bandKnown.Where?.Feet.X:0.0},{bandKnown.Where?.Feet.Z:0.0}))");
        bool playerSeesBand = world.Sightings.SeesNow("player", ChaosMap.RoadBandId);
        bool bandSeesPlayer = world.Sightings.SeesNow(ChaosMap.RoadBandId, "player");
        bool ambush = world.RoadBand.HasActiveAmbushOnPlayer();
        if (world.RoadBand.Way is not { } bWay || world.RoadBand.CurrentSpot(now) is not Spot realBand)
            return FormattableString.Invariant($"alive={world.RoadBand.HasActiveFighters} playerSees={playerSeesBand} bandSees={bandSeesPlayer} ambush={ambush} knows={knownStr} truth=off-road");

        double along = bWay.At(now);
        bool pVis = HasSightline(playerSpot, realBand, now, out double pDist, out double pCap, out string pReason);
        bool bVis = HasBandSightline(realBand, playerSpot, now, out double bDist, out double bCap, out string bReason);
        return FormattableString.Invariant(
            $"alive={world.RoadBand.HasActiveFighters} playerSees={playerSeesBand} bandSees={bandSeesPlayer} ambush={ambush} knows={knownStr} road={bWay.Road.Name} along={along:0.0}m pos=({realBand.Feet.X:0.0},{realBand.Feet.Z:0.0}) pLos=({pVis},{pDist:0.0}/{pCap:0}m:\"{pReason}\") bLos=({bVis},{bDist:0.0}/{bCap:0}m:\"{bReason}\")");
    }
}
