using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Weather;

namespace Chaos.Voxels;

/// <summary>What remains of a wheel track on the road when somebody inspects it.</summary>
internal readonly record struct TrackReading(Trace Trace, float Remaining, double? RainSinceMm);

/// <summary>Serializable weather state: only what was pushed/called and any ground traces (natural fronts follow from seed + clock).</summary>
internal sealed record WeatherSave(PushedState Pushed, TracesState? Traces = null);

/// <summary>
/// Land-driven weather for Chaos and Opportunity built on <see cref="FrontsByLand{TGround}"/>,
/// <see cref="PushedFronts"/>, <see cref="Skies"/>, <see cref="Lightning"/>, <see cref="Thunder"/>,
/// and <see cref="Traces"/> (wheel marks washed away by rain since they were made).
/// </summary>
internal sealed class ChaosWeather
{
    internal const double HourSeconds = 3600;
    internal const double RuleStepSeconds = 10;
    internal const double MeasureStepSeconds = 60;

    /// <summary>Millimetres of rain that completely wash away a wheel track, and max track lifetime in dry weather.</summary>
    internal const double TrackWashoutMm = 2.0;
    internal const double TrackDryLifetimeSeconds = 36 * HourSeconds;
    internal const float TrackVisibleThreshold = 0.15f;

    internal static readonly WeatherKind Fine = new("Fine", new(
        Cover: .30f, Kind: 1.0f, Base: 1300, Top: 2200, Darkness: .08f, High: .10f,
        Rain: 0, Fog: 0, FogHeight: 0, Gust: 0, Warmth: 0));

    internal static readonly WeatherKind Mist = new("Mist", new(
        Cover: .52f, Kind: .30f, Base: 950, Top: 2200, Darkness: .22f, High: .25f,
        Rain: 0, Fog: .0060f, FogHeight: 65, Gust: .5f, Warmth: -1));

    internal static readonly WeatherKind Rain = new("Rain", new(
        Cover: .95f, Kind: .20f, Base: 720, Top: 3600, Darkness: .62f, High: .75f,
        Rain: 6.0f, Fog: .0008f, FogHeight: 50, Gust: 3.0f, Warmth: -3));

    internal static readonly WeatherKind Storm = new("Storm", new(
        Cover: 1.0f, Kind: 1.60f, Base: 650, Top: 9000, Darkness: .90f, High: .50f,
        Rain: 12.0f, Fog: .0016f, FogHeight: 75, Gust: 9.0f, Warmth: -5))
    {
        StrikesAnHour = 120,
    };

    internal static readonly WeatherKind[] AllKinds = [Fine, Mist, Rain, Storm];

    /// <summary>Fair weather between fronts: light warm breeze from the west-southwest.</summary>
    internal static readonly WeatherFair Fair = WeatherFair.Mild with
    {
        Wind = new(4.2f, 1.8f),
        ValleyFog = 0.0004f,
    };

    /// <summary>Shared visibility and sound-drowning rules for rain, snow, and fog.</summary>
    internal static readonly WeatherHides Hides = new(SeesInRain: 600, SeesInSnow: 150, Drowns: 4);

    private static readonly LandWeather<ChaosColumn>[] LandKinds =
    [
        new(Mist,
            Born: c => c.IsUnderWater || c.TopMaterial is ChaosTerrainMaterial.Riverbed or ChaosTerrainMaterial.Meadow ? 0.85 : 0.25,
            Holds: c => c.SurfaceY < 70 ? 0.90 : 0.35)
        {
            Radius = 6_000, MetresAnHour = 900, Lasts = 14, Square = 22_000, Slot = 16, Chance = 0.45,
        },
        new(Rain,
            Born: c => c.WaterKind == ChaosWaterKind.Sea ? 0.95 : c.TopMaterial is ChaosTerrainMaterial.ForestFloor or ChaosTerrainMaterial.Meadow ? 0.70 : 0.35,
            Holds: c => c.SurfaceY > 140 ? 0.45 : 0.92)
        {
            Radius = 11_000, MetresAnHour = 1_800, Lasts = 28, Square = 28_000, Slot = 20, Chance = 0.55,
        },
        new(Storm,
            Born: c => c.WaterKind == ChaosWaterKind.Sea ? 0.90 : c.Slope > 0.20 ? 0.65 : 0.30,
            Holds: c => c.SurfaceY > 160 ? 0.50 : 0.90)
        {
            Radius = 8_000, MetresAnHour = 2_400, Lasts = 18, Square = 32_000, Slot = 24, Chance = 0.35,
        },
    ];

    private readonly IWeatherService weatherService;
    private readonly PushedFronts fronts;
    private readonly bool ownsTraces;
    private Dictionary<long, double?>? inspectedRainMm;

    internal ChaosWeather(IEngineContext engine, ChaosLand land, ulong seed, WeatherSave? saved = null, Traces? sharedTraces = null)
    {
        weatherService = engine.Weather;
        ConfigureLand(weatherService, land);
        weatherService.SetFair(Fair);

        WeatherScale scale = WeatherScale.For(ChaosLandRecipe.Size);
        FrontsByLand<ChaosColumn> byLand = new(seed ^ 0x43A0_5123UL, (x, z) => land.ColumnAt(x, z), PrevailingWind, LandKinds, scale);
        fronts = new PushedFronts(byLand, AllKinds);
        if (saved?.Pushed is { } pushed) fronts.Restore(pushed);

        Skies = new Skies(weatherService, fronts, HourSeconds, RuleStepSeconds) { Measured = MeasureStepSeconds };
        Lightning = new Lightning(fronts, seed ^ 0x51A7_1E55UL, HourSeconds);
        Thunder = new Thunder(Lightning, skips: 10) { Heard = ChaosAtmosphere.ThunderHeardMetres };
        if (sharedTraces is not null)
        {
            Traces = sharedTraces;
            ownsTraces = false;
        }
        else
        {
            Traces = new Traces(EvaluateTrackSurvival);
            ownsTraces = true;
            if (saved?.Traces is { } traces) Traces.Restore(traces);
        }
    }

    internal Skies Skies { get; }
    internal Lightning Lightning { get; }
    internal Thunder Thunder { get; }
    internal Traces Traces { get; }
    internal PushedFronts Fronts => fronts;
    internal int Revision => fronts.Revision;
    internal bool IsPushing => fronts.Pushes.Any(p => p.Until is null);

    /// <summary>Weather conditions at global world (x, z) at clock time <paramref name="clockNow"/>.</summary>
    internal Outside At(double worldX, double worldZ, double clockNow) => Skies.At(worldX, worldZ, clockNow);

    /// <summary>Name of the strongest active weather kind at (x, z), or "Fine" between fronts.</summary>
    internal string KindNameAt(double worldX, double worldZ, double clockNow) =>
        At(worldX, worldZ, clockNow).Kind?.Name ?? Fine.Name;

    /// <summary>Returns upcoming fronts expected over (x, z) over the next <paramref name="horizonSeconds"/>.</summary>
    internal IReadOnlyList<Stay> Forecast(double worldX, double worldZ, double clockNow, double horizonSeconds = 6 * HourSeconds, double covers = 0.2) =>
        Skies.Coming(worldX, worldZ, clockNow, clockNow + horizonSeconds, covers);

    /// <summary>Sets a weather kind at once over (x, z) via <see cref="PushedFronts.Have"/> (draws immediately).</summary>
    internal void Have(WeatherKind kind, double worldX, double worldZ, double clockNow, double lastsHours = 12, double radiusMetres = 24_000, string by = "developer") =>
        fronts.Have(kind == Fine ? null : kind, worldX, worldZ, clockNow / HourSeconds, lastsHours, radiusMetres, by);

    /// <summary>Parses a weather name or legacy preset alias into a <see cref="WeatherKind"/>.</summary>
    internal static WeatherKind? ParseKind(string name) => name.Trim().ToLowerInvariant() switch
    {
        "fine" or "clear" or "golden" or "noon" or "day" or "sunset" => Fine,
        "mist" or "misty" or "fog" or "morning" => Mist,
        "rain" or "shower" => Rain,
        "storm" or "squall" or "thunder" or "cloudburst" => Storm,
        _ => null,
    };

    /// <summary>
    /// Calls a storm front upwind so it travels across the horizon and reaches (targetX, targetZ) in <paramref name="arrivesInSeconds"/>.
    /// </summary>
    internal Front CallApproachingStorm(
        double targetX,
        double targetZ,
        double clockNow,
        double arrivesInSeconds = 1800,
        double radiusMetres = 2200,
        double speedMetresPerHour = 6000,
        double lastsHours = 3.0,
        string by = "storm-call")
    {
        Vector2 wind = PrevailingWind(targetX, targetZ);
        Vector2 velocity = wind * (float)speedMetresPerHour;
        double leadHours = Math.Max(0.15, arrivesInSeconds / HourSeconds);
        // Place the storm centre upwind so its leading core crosses the target right around clockNow + arrivesInSeconds.
        double startDist = speedMetresPerHour * leadHours + radiusMetres * 0.5;
        double startX = targetX - wind.X * startDist;
        double startZ = targetZ - wind.Y * startDist;
        double bornHours = (clockNow / HourSeconds) - 0.10;
        return fronts.Call(Storm, startX, startZ, velocity, bornHours, lastsHours, radiusMetres, by);
    }

    /// <summary>
    /// Starts pushing the nearest active or upcoming rain/storm front away (or stops an active push if <paramref name="by"/> is already pushing).
    /// </summary>
    internal string TogglePush(double worldX, double worldZ, double clockNow, Vector2 pushMetresPerHour, double strengthPerHour = 0, string by = "mast")
    {
        double hours = clockNow / HourSeconds;
        if (fronts.Stop(by, hours))
            return "Stopped pushing the storm — it continues from where it is now.";

        Stay? target = Skies.Coming(worldX, worldZ, clockNow, clockNow + 12 * HourSeconds, covers: 0.05)
            .FirstOrDefault(s => s.Front.Kind.Brings.Rain > 0);
        if (target is null)
            return "No incoming rain or storm front within 12 hours to push.";

        fronts.Push(target.Value.Front.Id, hours, pushMetresPerHour, strengthPerHour, by);
        return $"Pushing {target.Value.Front.Kind.Name} ({target.Value.Front.Id}) away from the valley.";
    }

    /// <summary>Leaves a wheel track at global (worldX, worldZ) stamped with the exact clock moment and travel heading.</summary>
    internal Trace LeaveWheelTrack(string label, double worldX, double worldZ, double at, float yaw = 0f) =>
        Traces.Leaves(label, at, new Spot(Chaos.World.ChaosMap.Valley, new((float)worldX, 0, (float)worldZ), yaw));

    /// <summary>Evaluates all surviving wheel tracks at <paramref name="at"/>, returning those still visible above threshold.</summary>
    internal IReadOnlyList<TrackReading> InspectTracks(double at)
    {
        List<(Trace Trace, float Left)> found = [];
        Dictionary<long, double?>? previous = inspectedRainMm;
        Dictionary<long, double?> rainByTrace = [];
        inspectedRainMm = rainByTrace;
        try
        {
            Traces.Find(at, found);
        }
        finally
        {
            inspectedRainMm = previous;
        }

        List<TrackReading> visible = [];
        foreach ((Trace trace, float left) in found)
        {
            if (left < TrackVisibleThreshold) continue;
            double? rainMm = rainByTrace.TryGetValue(trace.Number, out double? recorded)
                ? recorded
                : Skies.Fell(trace.Where.Feet.X, trace.Where.Feet.Z, trace.At, at, enough: TrackWashoutMm);
            visible.Add(new TrackReading(trace, left, rainMm));
        }
        return visible;
    }

    /// <summary>Human-readable weather and forecast summary for HUD and <c>chaos.forecast</c>.</summary>
    internal string DescribeForecast(double worldX, double worldZ, double clockNow)
    {
        Outside now = At(worldX, worldZ, clockNow);
        IReadOnlyList<Stay> coming = Forecast(worldX, worldZ, clockNow, 12 * HourSeconds, covers: 0.15);
        string current = FormattableString.Invariant(
            $"Now: {now.Kind?.Name ?? Fine.Name} (rain {now.Air.Rain:0.0} mm/h, cover {now.Air.Cover:0.00}, wetness {now.Air.Wet:0.00}, wind {now.Air.Wind.Length():0.0} m/s)");
        if (coming.Count == 0) return $"{current}; clear for the next 12 hours.";
        string upcoming = string.Join("; ", coming.Take(3).Select(s =>
            $"{s.Front.Kind.Name} {FormatClock(s.From)}–{FormatClock(s.Until)} (peak {s.Most:0.00})"));
        return $"{current}; coming: {upcoming}.";
    }

    internal WeatherSave Save(double now)
    {
        // Prune dry-expired traces by age without asking Skies.Fell (Worlds #13123).
        Traces.Forget(now - TrackDryLifetimeSeconds);
        // When sharing ChaosWorld.RoadTraces, ChaosSave owns the single persisted TracesState.
        return new WeatherSave(fronts.Read(), ownsTraces ? Traces.Read() : null);
    }

    internal float EvaluateTrackSurvival(Trace trace, double at)
    {
        double age = Math.Max(0, at - trace.At);
        if (age >= TrackDryLifetimeSeconds) return 0f;
        double? fell = Skies.Fell(trace.Where.Feet.X, trace.Where.Feet.Z, trace.At, at, enough: TrackWashoutMm);
        if (inspectedRainMm is not null) inspectedRainMm[trace.Number] = fell;
        double afterRain = Math.Max(0, 1.0 - (fell ?? TrackWashoutMm) / TrackWashoutMm);
        double afterAge = Math.Max(0, 1.0 - age / TrackDryLifetimeSeconds);
        return (float)(afterRain * afterAge);
    }

    private static Vector2 PrevailingWind(double x, double z)
    {
        // Gentle west-south-westerly prevailing wind with slight large-scale bend across the country.
        float angle = 0.36f + 0.12f * MathF.Sin((float)(x * 0.00025 + z * 0.00018));
        return Vector2.Normalize(new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
    }

    private static void ConfigureLand(IWeatherService weather, ChaosLand land)
    {
        const int cells = 65;
        const float cellMetres = 128f;
        const double corner = -4096.0;
        float[] heights = new float[cells * cells];
        for (int gz = 0; gz < cells; gz++)
        {
            double wz = corner + gz * cellMetres;
            int row = gz * cells;
            for (int gx = 0; gx < cells; gx++)
                heights[row + gx] = (float)land.HeightAt(corner + gx * cellMetres, wz);
        }
        weather.SetLand(new WeatherLandRequest(corner, corner, cellMetres, cells, cells, heights));
    }

    private static string FormatClock(double seconds)
    {
        TimeSpan t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.Days > 0
            ? string.Format(CultureInfo.InvariantCulture, "D{0} {1:00}:{2:00}", t.Days, t.Hours, t.Minutes)
            : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", t.Hours, t.Minutes);
    }
}
