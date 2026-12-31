using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Roads;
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
    long TrailLostForAccount = 0);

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

    /// <summary>Outer geometric range for the sighting watch (slightly above Fine sightline cap so weather/terrain decides).</summary>
    internal const double WagonSightingOuterRangeMetres = 260.0;
    internal const double WagonSightingExitRangeMetres = 280.0;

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

    public SightingCheck Check(SightingWatch watch, double moment, in Spot observer, in Spot target)
    {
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
        if (!trace.What.StartsWith(ChaosMap.GrainWagonId, StringComparison.OrdinalIgnoreCase))
            return null;
        // Never overwrite a live direct sighting with same-moment tracks right under the wagon's wheels.
        if (moment - trace.At <= WagonCheckEverySeconds && world.Sightings.SeesNow(observer, ChaosMap.GrainWagonId))
            return null;

        string heading = DescribeTrackHeading(trace);
        string clarity = left >= 0.65f ? "fresh" : left >= 0.35f ? "fading" : "faint";
        string what = $"Wheel tracks ({clarity}), {heading}";
        return new Account(ChaosMap.GrainWagonId, what)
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

        if (string.Equals(happened.Matter, ChaosMap.GrainWagonId, StringComparison.Ordinal))
        {
            if (happened.Kind == SightingEventKind.LostSight)
                world.OnWagonSightLost(happened);
            else if (happened.Kind is SightingEventKind.Spotted or SightingEventKind.FoundTrace or SightingEventKind.ReceivedReport)
                world.OnNewWagonKnowledge(happened);
        }

        if (happened.Kind == SightingEventKind.Spotted && !happened.Reacquired)
        {
            if (!world.MapSettings.AutoStopOnlyForDangerOrObstacle)
                return SightingReaction.Interrupt("Spotted the grain wagon on the road.");
            return SightingReaction.Warn("Spotted the grain wagon.");
        }

        if (happened.Kind == SightingEventKind.FoundTrace)
            return SightingReaction.Warn(happened.Record?.What ?? "Found wheel tracks on the road.");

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

    internal static string DescribeTrackHeading(Trace trace)
    {
        if (trace.What.Contains("(return)", StringComparison.OrdinalIgnoreCase))
            return "headed north toward Northbank";
        if (trace.What.Contains("(outbound)", StringComparison.OrdinalIgnoreCase))
            return "headed south toward Redgate";
        return $"headed {FormatCompass(trace.Where.Yaw)}";
    }

    internal static string FormatCompass(float yawRadians)
    {
        // Match ChaosMapBook / Road yaw convention: +X = east, +Z = south, -Z = north.
        float dx = MathF.Sin(yawRadians);
        float dz = MathF.Cos(yawRadians);
        double deg = Math.Atan2(dx, -dz) * (180.0 / Math.PI);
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
        SightingRecord? known = world.Sightings.Best("player", ChaosMap.GrainWagonId, now).Goes;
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
                $"road={way.Road.Name} along={along:0.1}m pos=({realSpot.Feet.X:0.1},{realSpot.Feet.Y:0.1},{realSpot.Feet.Z:0.1}) inPlay={way.InPlay} held={way.Held?.By ?? "none"} sacks={world.Convoy.OnWagon}");
            losStr = FormattableString.Invariant($"visible={visible} dist={dist:0.1}m cap={maxR:0}m reason=\"{reason}\"");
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

        return FormattableString.Invariant(
            $"clock={ChaosKnowingRules.FormatClock(now)} inSight={inSight} escorting={world.WagonTrail.EscortingWagon} settings=(markers={world.MapSettings.ShowLastKnownPartyMarkers},stopDangerOnly={world.MapSettings.AutoStopOnlyForDangerOrObstacle},fastEscort={world.MapSettings.FastTimeWhileEscorting}) playerKnows=[{knownStr}{lostStr}] truth=[{truthStr}] los=[{losStr}] traces={visibleTraces}");
    }
}
