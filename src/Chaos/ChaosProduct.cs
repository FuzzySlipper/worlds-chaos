using System.Numerics;
using Chaos.Field;
using Chaos.Land;
using Chaos.Player;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;
using RustyWorlds.Saving;
using RustyWorlds.Time;

namespace Chaos;

/// <summary>Active play mode for <see cref="ChaosProduct"/>.</summary>
internal enum ChaosMode
{
    Town,
    Country,
}

/// <summary>
/// Chaos and Opportunity game product: supports both the 8.192 km streaming small-cube voxel country
/// (default when launched via <c>rusty dev</c>) and the Redgate/Northbank town + grain convoy simulation
/// (toggleable with F2 or <c>chaos.mode</c>).
/// </summary>
public sealed class ChaosProduct : IEngineProduct, IDebugCommandModuleSource, IDebugCommandModule
{
    private const float FlySpeed = 32f;
    private const float FlyFastSpeed = 96f;
    private const double CountryHudIntervalSeconds = 0.25;

    private readonly IEngineContext engine;
    private readonly PreparationJobs? jobs;
    private readonly PlayerTuning tuning = new();
    private readonly FpsInput input;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher page;
    private readonly UiValueBuilder values = new();
    private readonly ChaosSaves saves;
    private readonly bool countryIncludeTrees;

    private ChaosMode mode;
    private ChaosWorld? world;
    private ChaosVoxelCountry? country;
    private ChaosSave? cachedTown;
    private CountrySave? cachedCountry;
    private CottageParty? party;
    private PlayerBody player = null!;
    private bool flying;
    private Vector3 flyEyes;
    private double played;
    private int townLoadsIn = 1;
    private double townPace = ChaosWorld.ClockPace;
    private BramSchedule townBramSchedule;
    private ChaosGrainTuning? townGrainTuning;
    private string countryNotice = "Redgate plateau — 12.5 cm / 50 cm / 2 m concentric small cubes.";
    private double countryHudElapsed;
    private bool countryHudDirty = true;
    private (string Header, string Rings, string WorldLine, string Notice, string Saving) lastCountryHud;
    private bool running, broken, disposed;

    /// <summary>Entry point used by Rusty Engine host (<c>rusty dev</c>): resumes the newest persisted save if present, otherwise starts in the small-cube voxel country.</summary>
    public ChaosProduct(ProductCreateContext context)
    {
        engine = context.Engine;
        jobs = context.Jobs;
        countryIncludeTrees = true;
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []));
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
        IChaosSaveStore store = (IChaosSaveStore?)EngineSaveStore.Open(engine) ?? new InMemorySaveStore();
        saves = new ChaosSaves(store, new ChaosSaveTuning(), TakeSnapshot, ConfigureBadMoments);
        if (saves.Lasts && saves.Newest is { } latest)
        {
            LoadSavedGame(latest, warmSerializer: true);
        }
        else
        {
            EnterCountry(ChaosVoxelCountry.DefaultSeed, includeTrees: true);
            saves.Begin(warmSerializer: true);
        }
    }

    /// <summary>Headless / test constructor for the town + grain convoy simulation (preserves existing test defaults).</summary>
    internal ChaosProduct(
        IEngineContext engine,
        ChaosSave? saved = null,
        int loadsIn = 1,
        double pace = ChaosWorld.ClockPace,
        GateTimes gateTimes = default,
        IChaosSaveStore? saveStore = null,
        ChaosSaveTuning? saveTuning = null,
        BramSchedule bramSchedule = default,
        ChaosGrainTuning? grainTuning = null)
    {
        this.engine = engine;
        countryIncludeTrees = false;
        townLoadsIn = loadsIn;
        townPace = pace;
        townBramSchedule = bramSchedule;
        townGrainTuning = grainTuning;
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []));
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
        saves = new ChaosSaves(saveStore ?? new InMemorySaveStore(), saveTuning ?? new ChaosSaveTuning(), TakeSnapshot, ConfigureBadMoments);
        EnterTown(saved, loadsIn, pace, gateTimes, bramSchedule, grainTuning);
        saves.Begin(warmSerializer: false);
    }

    private ChaosProduct(
        IEngineContext engine,
        PreparationJobs? jobs,
        ulong seed,
        bool includeTrees,
        CountrySave? saved,
        IChaosSaveStore? saveStore,
        ChaosSaveTuning? saveTuning,
        bool resumeLatest)
    {
        this.engine = engine;
        this.jobs = jobs;
        countryIncludeTrees = includeTrees;
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []));
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
        saves = new ChaosSaves(saveStore ?? new InMemorySaveStore(), saveTuning ?? new ChaosSaveTuning(), TakeSnapshot, ConfigureBadMoments);
        if (resumeLatest && saves.Newest is { } latest)
        {
            LoadSavedGame(latest, warmSerializer: false);
        }
        else
        {
            EnterCountry(seed, includeTrees, saved);
            saves.Begin(warmSerializer: false);
        }
    }

    internal static ChaosProduct CreateCountry(
        IEngineContext engine,
        PreparationJobs? jobs = null,
        ulong seed = ChaosVoxelCountry.DefaultSeed,
        bool includeTrees = true,
        CountrySave? saved = null,
        IChaosSaveStore? saveStore = null,
        ChaosSaveTuning? saveTuning = null) =>
        new(engine, jobs, seed, includeTrees, saved, saveStore, saveTuning, resumeLatest: false);

    /// <summary>Creates a fresh <see cref="ChaosProduct"/> that resumes the newest save from <paramref name="saveStore"/> (for headless leave-and-return tests).</summary>
    internal static ChaosProduct ResumeFromStore(
        IEngineContext engine,
        IChaosSaveStore saveStore,
        PreparationJobs? jobs = null,
        ChaosSaveTuning? saveTuning = null,
        bool includeTrees = false) =>
        new(engine, jobs, ChaosVoxelCountry.DefaultSeed, includeTrees, saved: null, saveStore, saveTuning, resumeLatest: true);

    internal ChaosMode Mode => mode;
    internal ChaosWorld World => world ?? throw new InvalidOperationException("World not initialized.");
    internal ChaosVoxelCountry Country => country ?? throw new InvalidOperationException("Not in country mode.");
    internal Clock Clock => World.Clock;
    internal PlayerBody Player => player;
    internal int Days => World.Days;
    internal double Played => played;
    internal ChaosSaves Saves => saves;
    internal bool Flying => flying;
    internal CottageLatch? Latch => party?.Door;
    internal RevolverReload? Reload => party?.Reload;
    internal FlintlockShot? Flint => party?.Flint;
    internal RevolverShot? PistolShot => party?.PistolShot;
    internal ShotEffects? Effects => party?.Effects;
    internal CarbineShot? Shot => party?.Shot;
    internal CarbineBayonet? Bayonet => party?.Bayonet;
    internal CarbineMelee? Melee => party?.Melee;
    internal Sabre? Sabre => party?.Sabre;
    internal PickaxeSwing? Pick => party?.Pick;

    public void Start()
    {
        running = true;
        countryHudDirty = true;
        lastCountryHud = default;
        engine.GameplayTime.SetRate(mode == ChaosMode.Town ? world!.Play.Rate : 1.0);
        PublishUi();
    }

    public void Pause() { running = false; player.ReleaseInput(); }
    public void Resume() { running = true; player.ReleaseInput(); }

    public void Restart()
    {
        if (mode == ChaosMode.Town)
            player.Place(world!.PlayerSceneFeet, world.PlayerYawDegrees, onFloor: true);
        else
            JumpToSite(country!.Land.Redgate);
        Start();
    }

    public ProductUpdateResult Update(ProductUpdate update)
    {
        if (disposed) return ProductUpdateResult.None;
        try
        {
            ProductUpdateFacts facts = update.Facts;
            string priorSign = saves.Sign;
            saves.Shown(facts.HostElapsedSeconds);

            if (!running)
            {
                saves.Look();
                if (saves.Sign != priorSign) PublishUi();
                return ProductUpdateResult.None;
            }

            FpsInputFrame frame = player.ReadInput(update.Input, (float)facts.HostElapsedSeconds);
            PhysicalInputState keys = input.Physical;

            if (keys.Pressed(KeyboardControl.F2))
            {
                SwitchMode(mode == ChaosMode.Country ? ChaosMode.Town : ChaosMode.Country);
                saves.Look();
                PublishUi();
                return ProductUpdateResult.None;
            }

            if (keys.Pressed(KeyboardControl.F5))
            {
                saves.SaveManual(ChaosSaves.Quick, "quicksave");
                countryHudDirty = true;
                PublishUi();
                return ProductUpdateResult.None;
            }

            if (keys.Pressed(KeyboardControl.F9))
            {
                string target = saves.In(ChaosSaves.Quick) is not null ? ChaosSaves.Quick : "latest";
                LoadSlot(target);
                PublishUi();
                return ProductUpdateResult.None;
            }

            if (mode == ChaosMode.Country)
            {
                UpdateCountry(frame, keys, facts);
                saves.Look();
                if (saves.Sign != priorSign) countryHudDirty = true;
                countryHudElapsed += facts.HostElapsedSeconds;
                if (countryHudDirty || countryHudElapsed >= CountryHudIntervalSeconds)
                {
                    countryHudElapsed = 0;
                    countryHudDirty = false;
                    PublishUi();
                }
            }
            else
            {
                UpdateTown(frame, facts);
                saves.Look();
                PublishUi();
            }

            return ProductUpdateResult.None;
        }
        catch
        {
            broken = true;
            throw;
        }
    }

    /// <summary>Polls autosave triggers and async write completion (used by headless tests driving <see cref="Step"/>).</summary>
    internal string? PollSaves() => saves.Look();

    internal void Step(FpsInputFrame frame, float seconds)
    {
        if (mode == ChaosMode.Country)
        {
            StepCountry(frame, seconds);
            played += seconds;
            saves.Autosave.Passed(seconds);
            return;
        }

        bool held = world!.Play.HeldBy is not null;
        if (!held)
        {
            player.Step(frame, seconds, world.Obstacles);
            if (player.Crouched != world.PlayerCrouches) world.ReshapePlayer(player.Size);
        }
        world.Step(seconds, player.Feet, player.Looks.YawRadians);
        if (!held && world.Play.HeldBy is null)
        {
            played += seconds;
            saves.Autosave.Passed(seconds);
        }
    }

    internal void SwitchMode(ChaosMode next)
    {
        if (next == mode) return;
        CaptureCurrentMode();
        if (next == ChaosMode.Country) EnterCountry(world?.Land.Seed ?? cachedTown?.Seed ?? ChaosVoxelCountry.DefaultSeed, countryIncludeTrees, cachedCountry);
        else EnterTown(cachedTown, townLoadsIn, townPace, bramSchedule: townBramSchedule, grainTuning: townGrainTuning);
        saves.Autosave.Ask(ChaosSaves.Arriving);
        if (running) engine.GameplayTime.SetRate(mode == ChaosMode.Town ? world!.Play.Rate : 1.0);
    }

    internal ChaosBlastResult BlastAhead(float radiusMetres = 1.6f)
    {
        if (mode != ChaosMode.Country || country is null) return default;
        Vector3 eye = flying ? flyEyes : player.Eyes;
        ChaosBlastResult result = country.BlastCrater(eye, player.Forward, radiusMetres);
        if (result.RemovedVoxels > 0)
        {
            party?.Place();
            saves.Autosave.Ask(ChaosSaves.Crater);
        }
        countryNotice = result.Hit
            ? (result.RemovedVoxels > 0
                ? $"Blasted {result.RemovedVoxels} cubes (exposed {result.DeepestExposed})."
                : "Hit hard bedrock — blast had no effect.")
            : "No terrain within 80 m of crosshair.";
        return result;
    }

    internal void JumpToSite(ChaosSite site, float yawDegrees = 0f)
    {
        if (mode != ChaosMode.Country || country is null) return;
        LeaveParty();
        Vector3 feet = country.JumpTo(site, ShiftLocalViewer);
        flying = false;
        player.Place(feet, yawDegrees, onFloor: true);
        flyEyes = player.Eyes;
        world!.SyncCubeGroundAfterJump(country, feet, player.Looks.YawRadians);
        saves.Autosave.Ask(ChaosSaves.Arriving);
        countryNotice = $"Jumped to {site.Name} ({site.X:0} m, {site.Z:0} m, elev {site.Elevation:0.0} m).";
    }

    private void LeaveParty()
    {
        if (party is null) return;
        player.PortraitFov = null;
        party.Dispose();
        party = null;
        country!.Cottage.ShowClosedDoor(country.OriginX, country.OriginZ);
        lastCountryHud = default;
    }

    private void VisitParty()
    {
        JumpToSite(country!.CottageSite, country.CottageYawDegrees);
        party = new CottageParty(engine, country);
        player.LookAt(party.Centre);
        saves.Autosave.Ask(ChaosSaves.InOrOut);
    }

    private void VisitStudy(FieldStudy study)
    {
        if (party is null) VisitParty();
        flying = false;
        party!.AtStudy(player, study);
        flyEyes = player.Eyes;
        countryHudDirty = true;
    }

    internal void SetFlying(bool enabled)
    {
        if (mode != ChaosMode.Country || country is null || flying == enabled) return;
        if (enabled)
        {
            flying = true;
            flyEyes = player.Eyes;
            countryNotice = "Flight enabled (WASD + look, Space up, C down, Shift fast).";
        }
        else
        {
            flying = false;
            (double wx, _, double wz) = country.WorldFromLocal(flyEyes);
            double groundY = ChaosVoxelPitch.Snap(country.Land.HeightAt(wx, wz), ChaosVoxelPitch.Medium);
            float feetY = MathF.Max((float)groundY, flyEyes.Y - (tuning.Height - tuning.EyeBelowTop));
            player.Place(new Vector3(flyEyes.X, feetY, flyEyes.Z), player.YawDegrees, onFloor: feetY <= groundY + 0.05f);
            countryNotice = "Flight disabled — walking on 12.5 cm cubes.";
        }
    }

    public void RegisterDebugCommands(IDebugCommandModuleRegistrar registrar) => registrar.Register(this);

    [DebugCommand("chaos.inspect", Description = "Read-only snapshot of active mode, position, rings, origin, and streaming.")]
    public string Inspect()
    {
        if (mode == ChaosMode.Town && world is not null)
            return FormattableString.Invariant($"mode=town place=\"{world.CurrentPlaceSummary}\" convoy=\"{world.ConvoyLine}\"");

        ChaosCountryReadout r = country!.Readout(flying ? flyEyes : player.Feet);
        return FormattableString.Invariant(
            $"mode=country seed={r.Seed} pos=({r.WorldX:0.0},{r.WorldY:0.0},{r.WorldZ:0.0}) origin=({r.OriginX},{r.OriginZ}) rebases={r.OriginRebases} ")
            + FormattableString.Invariant(
            $"near={r.Near.EngineChunks}ch/{r.Near.SolidVoxels}v mid={r.Mid.EngineChunks}ch/{r.Mid.SolidVoxels}v far={r.Far.EngineChunks}ch/{r.Far.SolidVoxels}v ")
            + FormattableString.Invariant(
            $"edits={r.RecordedEdits} grass={r.GrassMode} trees={r.TreeMode}:{r.TreesCommitted}({r.TreesTilesCommitted}t) weather={r.Weather} gfx={(r.MaxGraphics ? "max" : "classic")} post={r.PostEnabled} flying={flying} streamMs={r.LastStreamMs:0.0} fillMs={r.InitialFillMs:0.0}");
    }

    [DebugCommand("chaos.weather", Description = "Sets land weather at once: fine, mist, rain, or storm (aliases: golden, noon, misty, clear).")]
    public string SetWeather(string name)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        RustyWorlds.Weather.WeatherKind? parsed = ChaosWeather.ParseKind(name);
        if (parsed is null) return $"Unknown weather '{name}'. Use: fine, mist, rain, storm.";
        country.SetWeather(parsed, flying ? flyEyes : player.Feet);
        countryNotice = $"Weather: {parsed.Name}";
        countryHudDirty = true;
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.forecast", Description = "Reports current land weather and upcoming weather fronts over your position.")]
    public string ForecastWeather()
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        (double wx, _, double wz) = country.WorldFromLocal(flying ? flyEyes : player.Feet);
        return country.WeatherSystem.DescribeForecast(wx, wz, country.Clock.Now);
    }

    [DebugCommand("chaos.storm", Description = "Calls a storm front upwind over the horizon aimed at your position (arrives in arrivesInSeconds).")]
    public string CallStorm(double arrivesInSeconds = 1800)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        (double wx, _, double wz) = country.WorldFromLocal(flying ? flyEyes : player.Feet);
        RustyWorlds.Weather.Front front = country.WeatherSystem.CallApproachingStorm(wx, wz, country.Clock.Now, arrivesInSeconds);
        country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country.Clock.Now, country.Clock.Pace, 0, forceRefresh: true);
        countryNotice = $"Storm {front.Id} building on the horizon (arrives in ~{arrivesInSeconds / 60:0} min).";
        countryHudDirty = true;
        PublishUi();
        return country.WeatherSystem.DescribeForecast(wx, wz, country.Clock.Now);
    }

    [DebugCommand("chaos.push", Description = "Starts or stops pushing the nearest incoming rain/storm front north away from the valley.")]
    public string PushStorm()
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        (double wx, _, double wz) = country.WorldFromLocal(flying ? flyEyes : player.Feet);
        string msg = country.WeatherSystem.TogglePush(wx, wz, country.Clock.Now, new Vector2(0, -14_000));
        country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country.Clock.Now, country.Clock.Pace, 0, forceRefresh: true);
        countryNotice = msg;
        countryHudDirty = true;
        PublishUi();
        return msg;
    }

    [DebugCommand("chaos.tracks", Description = "Inspects surviving wheel tracks on the ground (showing rain-washed visibility).")]
    public string InspectTracks()
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        IReadOnlyList<TrackReading> tracks = country.WeatherSystem.InspectTracks(country.Clock.Now);
        if (tracks.Count == 0) return "No wheel tracks remain.";
        return string.Join("; ", tracks.Select(t => FormattableString.Invariant(
            $"{t.Trace.What} ({t.Remaining * 100:0}% visible, rain since {(t.RainSinceMm ?? 0):0.1} mm)")));
    }

    [DebugCommand("chaos.graphics", Description = "Toggles graphics preset: max (RT, volumetrics, GI, ocean, reflections) or classic.")]
    public string SetGraphics(string preset)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        bool max;
        if (preset.Equals("max", StringComparison.OrdinalIgnoreCase) || preset.Equals("11", StringComparison.OrdinalIgnoreCase)) max = true;
        else if (preset.Equals("classic", StringComparison.OrdinalIgnoreCase) || preset.Equals("crisp", StringComparison.OrdinalIgnoreCase)) max = false;
        else return $"Unknown graphics preset '{preset}'. Use: max or classic.";
        country.SetMaxGraphics(max, flying ? flyEyes : player.Feet);
        countryNotice = max ? "Graphics: MAX (RT, Volumetrics, GI, Ocean, Reflections)" : "Graphics: Classic crisp";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.post", Description = "Toggles custom filmic atmosphere post-process image effect (true/false).")]
    public string SetPost(bool on)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        country.SetPostEnabled(on);
        countryNotice = $"Post-process grade: {(on ? "ON" : "OFF")}";
        countryHudDirty = true;
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.probes", Description = "Toggles CPU-baked indirect light probe volume (off by default to avoid draw hitches over dense small-cube geometry; prefer RT GI under DLSS).")]
    public string SetProbes(bool on)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        country.SetProbesEnabled(on, flying ? flyEyes : player.Feet);
        countryNotice = $"Baked indirect light probes: {(on ? "ON" : "OFF")}";
        countryHudDirty = true;
        PublishUi();
        return $"probes={country.ProbesEnabled}";
    }

    [DebugCommand("chaos.grass", Description = "Switches grass mode: none, voxels (real 12.5 cm cubes), cube-flora (6.25 cm fake cube scatter), or dagger-flora (perturbed voxel blades + dagger tufts).")]
    public string SetGrass(string name)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        ChaosGrassMode? parsed = name.ToLowerInvariant() switch
        {
            "none" or "off" => ChaosGrassMode.None,
            "voxels" or "voxel" or "cubes" => ChaosGrassMode.Voxels,
            "cube-flora" or "cubeflora" or "fake-cubes" => ChaosGrassMode.CubeFlora,
            "dagger-flora" or "daggerflora" or "dagger" => ChaosGrassMode.DaggerFlora,
            _ => null,
        };
        if (parsed is null) return $"Unknown grass mode '{name}'. Use: none, voxels, cube-flora, dagger-flora.";
        country.SetGrassMode(parsed.Value, flying ? flyEyes : player.Feet);
        countryNotice = $"Grass mode: {parsed.Value}";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.trees", Description = "Switches tree mode: cubes (full tiny-cube trees) or hybrid (cube trunks & branches + VGA pixel-art sprite leaves).")]
    public string SetTrees(string name)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        ChaosTreeMode? parsed = name.ToLowerInvariant() switch
        {
            "cubes" or "cube" or "voxels" => ChaosTreeMode.Cubes,
            "hybrid" or "sprites" or "hybrid-sprites" => ChaosTreeMode.HybridSprites,
            _ => null,
        };
        if (parsed is null) return $"Unknown tree mode '{name}'. Use: cubes or hybrid.";
        country.SetTreeMode(parsed.Value);
        countryNotice = $"Tree mode: {parsed.Value} (cube mesh {country.TreeCubeMeshMs:0} ms, hybrid mesh {country.TreeHybridMeshMs:0} ms, avg {country.TreeHybridAvgTris} tris)";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.view", Description = "Places the viewer at world (x, z), heightAboveGround metres up, looking at (yaw, pitch) degrees.")]
    public string SetView(double worldX, double worldZ, float heightAboveGround, float yawDegrees, float pitchDegrees)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        Vector3 feet = country.JumpToWorld(worldX, worldZ, ShiftLocalViewer);
        flying = heightAboveGround > 2.0f;
        player.Place(feet, yawDegrees, onFloor: !flying);
        if (MathF.Abs(pitchDegrees) > 0.01f) player.LookBy(0, pitchDegrees);
        flyEyes = new Vector3(feet.X, feet.Y + heightAboveGround, feet.Z);
        world!.SyncCubeGroundAfterJump(country, flying ? flyEyes : feet, player.Looks.YawRadians);
        if (flying) player.PublishAt(flyEyes, 0);
        else player.Publish(0);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.mode", Description = "Switches between 'country' (small-cube voxel terrain) and 'town' (Redgate & grain convoy).")]
    public string SetMode(string name)
    {
        if (name.Equals("country", StringComparison.OrdinalIgnoreCase)) SwitchMode(ChaosMode.Country);
        else if (name.Equals("town", StringComparison.OrdinalIgnoreCase)) SwitchMode(ChaosMode.Town);
        else return $"Unknown mode '{name}'. Use 'country' or 'town'.";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.goto", Description = "Jumps to a named country site (redgate, northbank, millford, stonebridge, ashvale, highwatch, coast, cottage, party, latch, reload, carbine, sword, pickaxe, flint-pistol, flint-rifle).")]
    public string GoTo(string siteName)
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        FieldStudy? study = siteName.ToLowerInvariant() switch
        {
            "reload" => FieldStudy.Reload,
            "latch" => FieldStudy.Latch,
            "carbine" => FieldStudy.Carbine,
            "sword" => FieldStudy.Sword,
            "pickaxe" => FieldStudy.Pickaxe,
            "flint-pistol" => FieldStudy.FlintPistol,
            "flint-rifle" => FieldStudy.FlintRifle,
            _ => null,
        };
        if (study is not null)
        {
            VisitStudy(study.Value);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("party", StringComparison.OrdinalIgnoreCase))
        {
            VisitParty();
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("coast", StringComparison.OrdinalIgnoreCase))
        {
            JumpToSite(country.CoastSite, country.CoastYawDegrees);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("cottage", StringComparison.OrdinalIgnoreCase))
        {
            JumpToSite(country.CottageSite, country.CottageYawDegrees);
            PublishUi();
            return Inspect();
        }
        foreach (ChaosSite site in country.Land.Sites)
        {
            if (site.Id.Equals(siteName, StringComparison.OrdinalIgnoreCase) || site.Name.Equals(siteName, StringComparison.OrdinalIgnoreCase))
            {
                JumpToSite(site);
                PublishUi();
                return Inspect();
            }
        }
        return $"Unknown site '{siteName}'. Sites: {string.Join(", ", country.Land.Sites.Select(s => s.Name))}, Coast, Cottage, Party, Latch, Reload, Carbine, Sword, Pickaxe, Flint-pistol, Flint-rifle.";
    }

    [DebugCommand("chaos.cottage", Description = "Reports the wilderness cottage world position, chunk count, voxels, and half-cube relief materials.")]
    public string InspectCottage()
    {
        if (mode != ChaosMode.Country || country is null) return "Switch to 'country' mode first.";
        ChaosCottageReadout c = country.Cottage.Readout();
        return FormattableString.Invariant(
            $"cottage=({c.WorldX:0.0},{c.FloorY:0.00},{c.WorldZ:0.0}) approach=({country.CottageSite.X:0.0},{country.CottageSite.Z:0.0}) yaw={country.CottageYawDegrees:0} chunks={c.Chunks} voxels={c.SolidVoxels} reliefs={c.ReliefMaterials} buildMs={c.BuildMs:0.0}");
    }

    [DebugCommand("chaos.fly", Description = "Toggles flight in country mode (true/false).")]
    public string ToggleFly(bool on)
    {
        if (mode != ChaosMode.Country) return "Switch to 'country' mode first.";
        SetFlying(on);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.blast", Description = "Blasts a stratified crater into 12.5 cm terrain cubes ahead of the crosshair.")]
    public string Blast(float radiusMetres = 1.6f)
    {
        if (mode != ChaosMode.Country) return "Switch to 'country' mode first.";
        ChaosBlastResult result = BlastAhead(Math.Clamp(radiusMetres, 0.4f, 6.0f));
        PublishUi();
        return FormattableString.Invariant($"hit={result.Hit} removed={result.RemovedVoxels} exposed={result.DeepestExposed}");
    }

    [DebugCommand("chaos.save", Description = "Saves the game by hand to slot 'mine' (never overwritten by autosaves).")]
    public string SaveByHand()
    {
        bool ok = saves.SaveManual(ChaosSaves.ByHand, "by hand");
        countryHudDirty = true;
        PublishUi();
        return ok
            ? $"Saved: {saves.In(ChaosSaves.ByHand)!.InWords}."
            : "The game couldn't be saved. What was saved before is still there.";
    }

    [DebugCommand("chaos.saves", Description = "Lists every saved game, newest first, with what each was made for.")]
    public string ListSaves()
    {
        string prefix = saves.OlderVersionNotice is not null ? $"{saves.OlderVersionNotice} "
            : saves.Lost is not null ? $"{saves.Lost} "
            : "";
        return saves.Kept.Count == 0
            ? $"{prefix}There are no saved games."
            : $"{prefix}{string.Join("; ", saves.Kept.Reverse().Select(game => game.InWords))}.";
    }

    [DebugCommand("chaos.load", Description = "Loads a saved game slot (mine, quick, auto-1, auto-2, auto-3, or latest).")]
    public string LoadSlot(string slot)
    {
        ChaosSavedGame? target = slot.Equals("latest", StringComparison.OrdinalIgnoreCase)
            ? saves.Newest
            : saves.In(slot);
        if (target is null)
            return saves.Kept.Count == 0
                ? "There are no saved games to load."
                : $"No save in slot '{slot}'. Available: {string.Join(", ", saves.Kept.Reverse().Select(g => g.Slot))}.";

        LoadSavedGame(target, warmSerializer: false);
        countryNotice = $"Loaded {target.InWords}.";
        countryHudDirty = true;
        PublishUi();
        return $"Loaded {target.InWords}.";
    }

    [DebugCommand("chaos.reload", Description = "Snapshots and reloads the current game in memory as if you had left and come back.")]
    public string ReloadInPlace()
    {
        ChaosSavedGame snapshot = TakeSnapshot("reload", ["reload"], saves.Newest?.Number ?? 0);
        ChaosSavedGame roundTripped = ChaosSavedGame.FromBytes(snapshot.ToBytes())
            ?? throw new InvalidOperationException("Failed to deserialize reload snapshot.");
        LoadSavedGame(roundTripped, warmSerializer: false);
        countryNotice = "Reloaded from snapshot.";
        countryHudDirty = true;
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.autosave", Description = "Controls autosaving: on, off, fails (simulate full disk), works, or status.")]
    public string ControlAutosave(string action = "status")
    {
        switch (action.ToLowerInvariant())
        {
            case "on": saves.IsOn = true; break;
            case "off": saves.IsOn = false; break;
            case "fails": saves.Fails = true; break;
            case "works": saves.Fails = false; break;
            case "status": break;
            default: return $"Unknown autosave option '{action}'. Use: on, off, fails, works, status.";
        }
        return $"Autosave is {(saves.IsOn ? "on" : "off")}{(saves.Fails ? " (writing forced to fail)" : "")}; slots={saves.Tuning.AutosaveSlotCount}, every={saves.Tuning.AutosaveEverySeconds:0}s, leastApart={saves.Tuning.LeastApartSeconds:0}s, quitSaves={saves.Tuning.SaveOnQuitWithoutAsking}.";
    }

    [DebugCommand("chaos.new", Description = "Starts a fresh game in 'country' or 'town' without deleting existing saves.")]
    public string StartNew(string modeName = "country")
    {
        ChaosMode next;
        if (modeName.Equals("country", StringComparison.OrdinalIgnoreCase)) next = ChaosMode.Country;
        else if (modeName.Equals("town", StringComparison.OrdinalIgnoreCase)) next = ChaosMode.Town;
        else return $"Unknown mode '{modeName}'. Use 'country' or 'town'.";

        cachedTown = null;
        cachedCountry = null;
        played = 0;
        DisposeAll();
        if (next == ChaosMode.Country) EnterCountry(ChaosVoxelCountry.DefaultSeed, countryIncludeTrees);
        else EnterTown(null, townLoadsIn, townPace, bramSchedule: townBramSchedule, grainTuning: townGrainTuning);
        saves.Begin(warmSerializer: false);
        if (running) engine.GameplayTime.SetRate(mode == ChaosMode.Town ? world!.Play.Rate : 1.0);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.rest", Description = "Passes world seconds on the single world clock (autosaves before resting when due).")]
    public string RestFor(double worldSeconds)
    {
        if (!(worldSeconds > 0) || double.IsInfinity(worldSeconds)) return "Specify positive world seconds to rest.";
        world!.Rest(worldSeconds);
        if (mode == ChaosMode.Country && country is not null)
            country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, world.Clock.Now, world.Clock.Pace, 0, forceRefresh: true);
        saves.Look();
        countryHudDirty = true;
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.knows", Description = "Shows what a holder (bram, osric, maren, carter, player, redgate-receipt, northbank-book) currently knows, from whom, and orders.")]
    public string InspectKnowledge(string who = "bram") =>
        world!.Reports.DescribeHolder(who.Trim().ToLowerInvariant(), world.Clock.Now);

    [DebugCommand("chaos.follow", Description = "Traces every grain convoy happening forward across everyone who learned of it.")]
    public string FollowNews() =>
        world!.Reports.DescribeTrace(world.Clock.Now);

    [DebugCommand("chaos.grain", Description = "Reports Northbank depot stock, Redgate Granary stock, road capacity, active post holders, ration status, and convoy counts.")]
    public string InspectGrain() =>
        world!.Grain.Summary(world.Convoy.InGranary);

    public void Shutdown()
    {
        if (!disposed && !broken) saves.Quit();
        Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        DisposeAll();
        saves.Dispose();
        input.Dispose();
        stream.Dispose();
    }

    private void ConfigureBadMoments(Autosave autosave)
    {
        autosave.NotWhile("a jump or a fall", () => player is not null && player.InTheAir && !flying);
        autosave.NotWhile("ground that is loading", () => mode == ChaosMode.Town && world?.Crossings.HoldsWorld == true);
        autosave.NotWhile("a cottage action", () => party?.Busy == true);
    }

    private void CaptureCurrentMode()
    {
        if (world is not null)
        {
            if (player is not null && (mode == ChaosMode.Town || !world.IsOnValley))
                world.SyncPlayer(player.Feet, player.Looks.YawRadians, player.PitchDegrees, player.Crouched);
            cachedTown = world.Save();
        }
        if (mode == ChaosMode.Country && country is not null && player is not null)
        {
            if (world!.IsOnValley)
                cachedCountry = country.Save(flying ? flyEyes : player.Feet, player.YawDegrees, player.PitchDegrees, player.Crouched, flying, party is not null);
            else
            {
                Spot apartSpot = world.PlayerSpot;
                cachedCountry = country.SaveInPlace(apartSpot.Place, apartSpot.Feet, player.YawDegrees, player.PitchDegrees, player.Crouched);
            }
        }
    }

    private ChaosSavedGame TakeSnapshot(string slot, IReadOnlyList<string> reasons, long saveNumber)
    {
        CaptureCurrentMode();
        string where = (mode == ChaosMode.Town || (world is not null && !world.IsOnValley)) && world is not null
            ? world.CurrentPlaceName
            : country!.Readout(flying ? flyEyes : player.Feet).NearestSiteName;
        return new ChaosSavedGame(
            Version: ChaosSavedGame.CurrentVersion,
            Slot: slot,
            Mode: mode,
            Where: where,
            Reasons: reasons,
            Played: played,
            Number: saveNumber,
            At: saves.Lasts ? DateTime.UtcNow : null,
            Town: cachedTown,
            Country: cachedCountry);
    }

    private void LoadSavedGame(ChaosSavedGame game, bool warmSerializer)
    {
        Autosave before = saves.Autosave;
        try
        {
            DisposeAll();
            cachedTown = game.Town;
            cachedCountry = game.Country;
            played = game.Played;
            if (game.Mode == ChaosMode.Town)
                EnterTown(game.Town, townLoadsIn, townPace, bramSchedule: townBramSchedule, grainTuning: townGrainTuning);
            else
                EnterCountry(game.Town?.Seed ?? ChaosVoxelCountry.DefaultSeed, countryIncludeTrees, game.Country, game.Town);
            saves.Begin(warmSerializer);
            if (running) engine.GameplayTime.SetRate(mode == ChaosMode.Town ? world!.Play.Rate : 1.0);
        }
        catch
        {
            saves.GoBack(before);
            throw;
        }
    }

    private void EnterCountry(ulong seed, bool includeTrees, CountrySave? saved = null, ChaosSave? savedTown = null)
    {
        DisposeCountryView();
        mode = ChaosMode.Country;
        flying = false;
        countryHudDirty = true;
        lastCountryHud = default;

        if (world is null)
        {
            world = new ChaosWorld(engine, tuning, savedTown, townLoadsIn, townPace, bramSchedule: townBramSchedule, grainTuning: townGrainTuning, seed: seed, drawTownVisuals: false)
            {
                OnAutosaveReason = reason => saves.Autosave.Ask(reason),
                OnBeforeTimePass = reason => saves.Before(reason),
            };
        }
        else
        {
            world.SetTownVisuals(false);
            engine.Graphics.PublishSnapshot([]);
        }
        world.SetOriginMovedListener(null);
        world.SetBridgeCubeListeners(null, null);
        world.BindPlayer(null, null);
        world.BeginCubeStretch();

        country = new ChaosVoxelCountry(
            engine,
            jobs,
            world.Land,
            world.Clock,
            () => world.Days,
            world.FollowOriginWorld,
            (x, z) => world.PrepareOriginWorld(x, z, countAsRebase: country is not null),
            () => world.CurrentOrigin,
            includeTrees,
            saved,
            onVoxelsEdited: world.NotifyVoxelsEdited,
            sharedSession: world.Session);
        world.SetBridgeCubeListeners(
            edits => country?.ApplyExternalEdits(edits),
            coords => country?.ClearExternalEdits(coords));
        player = new PlayerBody(engine, country.CollisionSession, tuning, input, ChaosVoxelCountry.DrawDistanceMetres);
        world.SetOriginMovedListener(r => country.OnOriginMoved(r));

        Spot? savedLedgerSpot = savedTown is not null ? world.Ledger.WhereaboutsOf(world.Player)?.Spot : null;
        bool savedInApart = (saved?.Place is string savedPlace && !world.Atlas.Together(savedPlace, ChaosMap.Valley))
            || (savedLedgerSpot is Spot ls && !world.Atlas.Together(ls.Place, ChaosMap.Valley));

        if (savedInApart)
        {
            Spot apartSpot = savedLedgerSpot is Spot ledgerSpot && !world.Atlas.Together(ledgerSpot.Place, ChaosMap.Valley)
                ? ledgerSpot
                : new Spot(saved!.Place!, new Vector3((float)saved.WorldX, (float)saved.WorldY, (float)saved.WorldZ), saved.YawDegrees * MathF.PI / 180f);
            world.EnterCubeGroundInApart(country, apartSpot);
            player.Place(world.PlayerSceneFeet, saved?.YawDegrees ?? world.PlayerYawDegrees, onFloor: true, crouched: saved?.Crouched ?? world.PlayerCrouches);
            if (saved is not null && MathF.Abs(saved.PitchDegrees) > 0.001f) player.LookBy(0, saved.PitchDegrees);
            flyEyes = player.Eyes;
            country.AttachCamera(player.Camera, country.Land.Redgate.X, country.Land.Redgate.Z);
            countryNotice = $"Resumed in {world.CurrentPlaceName}.";
        }
        else if (saved is not null)
        {
            Vector3 localPos = country.LocalFromWorld(saved.WorldX, saved.WorldY, saved.WorldZ);
            if (saved.Flying)
            {
                double groundY = ChaosVoxelPitch.Snap(country.Land.HeightAt(saved.WorldX, saved.WorldZ), ChaosVoxelPitch.Medium);
                float feetY = MathF.Max((float)groundY, localPos.Y - (tuning.Height - tuning.EyeBelowTop));
                player.Place(new Vector3(localPos.X, feetY, localPos.Z), saved.YawDegrees, onFloor: feetY <= groundY + 0.05f, crouched: saved.Crouched);
                if (MathF.Abs(saved.PitchDegrees) > 0.001f) player.LookBy(0, saved.PitchDegrees);
                flying = true;
                flyEyes = localPos;
            }
            else
            {
                player.Place(localPos, saved.YawDegrees, onFloor: true, crouched: saved.Crouched);
                if (MathF.Abs(saved.PitchDegrees) > 0.001f) player.LookBy(0, saved.PitchDegrees);
                flyEyes = player.Eyes;
            }
            country.AttachCamera(player.Camera, saved.WorldX, saved.WorldZ);
            if (saved.InParty)
                party = new CottageParty(engine, country);
            else
                country.Cottage.ShowClosedDoor(country.OriginX, country.OriginZ);
            ChaosCountryReadout r = country.Readout(flying ? flyEyes : player.Feet);
            countryNotice = $"Resumed near {r.NearestSiteName} ({r.WorldX:0} m, {r.WorldZ:0} m) — {r.RecordedEdits} crater cubes.";
            world.EnterCubeGround(country, flying ? flyEyes : player.Feet, player.Looks.YawRadians);
        }
        else
        {
            player.Place(country.SpawnFeetAt(country.Land.Redgate), yawDegrees: 0, onFloor: true);
            flyEyes = player.Eyes;
            country.AttachCamera(player.Camera, country.Land.Redgate.X, country.Land.Redgate.Z);
            country.Cottage.ShowClosedDoor(country.OriginX, country.OriginZ);
            countryNotice = $"Redgate ({country.Land.Redgate.X:0} m, {country.Land.Redgate.Z:0} m) — filled in {country.InitialFillMs:0} ms.";
            world.EnterCubeGround(country, flying ? flyEyes : player.Feet, player.Looks.YawRadians);
        }

        world.BindPlayer(ShiftLocalViewer, (feet, yawRadians) =>
        {
            flying = false;
            player.Place(feet, yawRadians * 180 / MathF.PI, onFloor: true);
            flyEyes = player.Eyes;
        });
    }

    private void EnterTown(ChaosSave? saved = null, int loadsIn = 1, double pace = ChaosWorld.ClockPace, GateTimes gateTimes = default, BramSchedule bramSchedule = default, ChaosGrainTuning? grainTuning = null)
    {
        DisposeCountryView();
        mode = ChaosMode.Town;
        flying = false;

        if (world is null)
        {
            world = new ChaosWorld(engine, tuning, saved, loadsIn, pace, gateTimes, bramSchedule, grainTuning, drawTownVisuals: true)
            {
                OnAutosaveReason = reason => saves.Autosave.Ask(reason),
                OnBeforeTimePass = reason => saves.Before(reason),
            };
        }
        else
        {
            world.SetOriginMovedListener(null);
            world.BindPlayer(null, null);
            world.LeaveCubeGround();
            world.SetTownVisuals(true);
            world.PrepareOrigin(world.PlayerSpot, countAsRebase: false);
        }

        player = new PlayerBody(engine, world.Session, tuning, input);
        player.Place(world.PlayerSceneFeet, world.PlayerYawDegrees, onFloor: true, crouched: world.PlayerCrouches);
        if (MathF.Abs(world.PlayerPitchDegrees) > 0.001f) player.LookBy(0, world.PlayerPitchDegrees);
        world.BindPlayer(player.MoveOrigin, (feet, yawRadians) => player.Place(feet, yawRadians * 180 / MathF.PI, onFloor: true));
    }

    private void DisposeCountryView()
    {
        world?.SetBridgeCubeListeners(null, null);
        LeaveParty();
        player?.Dispose();
        player = null!;
        if (country is not null) engine.Graphics.PublishSnapshot([]);
        country?.Dispose();
        country = null;
    }

    private void DisposeAll()
    {
        DisposeCountryView();
        world?.Dispose();
        world = null;
    }

    private void UpdateTown(FpsInputFrame frame, ProductUpdateFacts facts)
    {
        bool held = world!.Play.HeldBy is not null;
        if (!held)
        {
            if (frame.JumpPressed) player.Jump();
            player.Crouch(frame.CrouchHeld);
            if (frame.UsePressed) world.UsePointed();
        }
        for (uint i = 0; i < facts.AdmittedStepCount; i++) Step(frame, (float)facts.FixedDeltaSeconds);
        if (facts.AdmittedStepCount == 0) world.StepCrossings();
        double rate = world.Play.Rate;
        if (rate != facts.GameplayRate) engine.GameplayTime.SetRate(rate);
        world.Look(player.Gaze);
        player.Publish((facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds);
        world.Publish();
    }

    private void UpdateCountry(FpsInputFrame frame, PhysicalInputState keys, ProductUpdateFacts facts)
    {
        if (keys.Pressed(KeyboardControl.KeyF)) { SetFlying(!flying); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.KeyB)) { BlastAhead(); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.KeyG))
        {
            ChaosGrassMode next = country!.GrassMode switch
            {
                ChaosGrassMode.None => ChaosGrassMode.Voxels,
                ChaosGrassMode.Voxels => ChaosGrassMode.CubeFlora,
                ChaosGrassMode.CubeFlora => ChaosGrassMode.DaggerFlora,
                _ => ChaosGrassMode.None,
            };
            country.SetGrassMode(next, flying ? flyEyes : player.Feet);
            countryNotice = $"Grass mode: {next}";
            countryHudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyT))
        {
            ChaosTreeMode next = country!.TreeMode == ChaosTreeMode.Cubes ? ChaosTreeMode.HybridSprites : ChaosTreeMode.Cubes;
            country.SetTreeMode(next);
            countryNotice = $"Tree mode: {next}";
            countryHudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyV))
        {
            RustyWorlds.Weather.WeatherKind next = country!.Weather switch
            {
                "Fine" => ChaosWeather.Mist,
                "Mist" => ChaosWeather.Rain,
                "Rain" => ChaosWeather.Storm,
                _ => ChaosWeather.Fine,
            };
            country.SetWeather(next, flying ? flyEyes : player.Feet);
            countryNotice = $"Weather: {next.Name}";
            countryHudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyP))
        {
            bool next = !country!.PostEnabled;
            country.SetPostEnabled(next);
            countryNotice = $"Post-process grade: {(next ? "ON" : "OFF")}";
            countryHudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyM))
        {
            bool next = !country!.MaxGraphics;
            country.SetMaxGraphics(next, flying ? flyEyes : player.Feet);
            countryNotice = next ? "Graphics: MAX (11/11)" : "Graphics: Classic crisp";
            countryHudDirty = true;
        }

        IReadOnlyList<ChaosSite> sites = country!.Land.Sites;
        if (keys.Pressed(KeyboardControl.Digit1) && sites.Count > 0) { JumpToSite(sites[0]); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit2) && sites.Count > 1) { JumpToSite(sites[1]); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit3) && sites.Count > 2) { JumpToSite(sites[2]); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit4) && sites.Count > 3) { JumpToSite(sites[3]); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit5) && sites.Count > 4) { JumpToSite(sites[4]); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit6) && sites.Count > 5) { JumpToSite(sites[5]); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit7)) { JumpToSite(country.CoastSite, country.CoastYawDegrees); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit8)) { JumpToSite(country.CottageSite, country.CottageYawDegrees); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.Digit9)) { VisitParty(); countryHudDirty = true; }
        if (keys.Pressed(KeyboardControl.KeyL)) VisitStudy(FieldStudy.Latch);
        bool shift = keys.Held(KeyboardControl.ShiftLeft) || keys.Held(KeyboardControl.ShiftRight);
        if (keys.Pressed(KeyboardControl.KeyY)) VisitStudy(shift ? FieldStudy.FlintRifle : FieldStudy.Carbine);
        if (keys.Pressed(KeyboardControl.KeyK) && (shift || party?.Selected != FieldItem.Pistol))
            VisitStudy(shift ? FieldStudy.FlintPistol : FieldStudy.Reload);
        if (party is not null && (keys.Pressed(KeyboardControl.KeyH) || keys.Pressed(KeyboardControl.KeyX) || keys.Pressed(KeyboardControl.KeyZ)))
            countryHudDirty = true;

        if (!flying)
        {
            if (frame.JumpPressed) player.Jump();
            player.Crouch(frame.CrouchHeld);
            if (frame.UsePressed && party is null) world!.UsePointed();
        }

        for (uint i = 0; i < facts.AdmittedStepCount; i++) Step(frame, (float)facts.FixedDeltaSeconds);

        Vector3 viewer = flying ? flyEyes : player.Feet;
        if (world!.IsOnValley)
            country.Step(viewer, ShiftLocalViewer, (float)(facts.AdmittedStepCount * facts.FixedDeltaSeconds));

        double sampleTime = (facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds;
        if (party is not null)
        {
            party.Present(keys, player, flying ? flyEyes : player.Eyes, sampleTime, (float)facts.HostElapsedSeconds);
        }
        else
        {
            world.Look(player.Gaze);
            world.Publish(world.IsOnValley ? country.Cottage.ClosedDoorFact(country.OriginX, country.OriginZ) : null);
        }
        if (flying)
            player.PublishAt(flyEyes, sampleTime);
        else
            player.Publish(sampleTime);
    }

    private void StepCountry(FpsInputFrame frame, float seconds)
    {
        if (party is not null)
        {
            world!.StepBackground(seconds);
            party.Step(seconds, player.Feet);
            if (flying)
            {
                StepFlyCamera(frame, seconds);
                return;
            }
            player.Step(frame, seconds, party.Obstacles);
            return;
        }

        if (flying)
        {
            StepFlyCamera(frame, seconds);
            world!.StepCubeGround(seconds, flyEyes, player.Looks.YawRadians, flying: true);
            return;
        }

        if (world!.Play.HeldBy is null && (world.CubeGroundReady || !world.IsOnValley))
        {
            player.Step(frame, seconds, world.Obstacles);
            if (player.Crouched != world.PlayerCrouches) world.ReshapePlayer(player.Size);
        }
        world.StepCubeGround(seconds, player.Feet, player.Looks.YawRadians, flying: false);
    }

    private void StepFlyCamera(FpsInputFrame frame, float seconds)
    {
        PhysicalInputState keys = input.Physical;
        float speed = keys.Held(KeyboardControl.ShiftLeft) || keys.Held(KeyboardControl.ShiftRight) ? FlyFastSpeed : FlySpeed;
        Vector3 forward = player.Forward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 move = forward * frame.Movement.Y + right * frame.Movement.X;
        if (frame.JumpHeld) move += Vector3.UnitY;
        if (frame.CrouchHeld) move -= Vector3.UnitY;
        if (move.LengthSquared() > 1e-6f)
            flyEyes += Vector3.Normalize(move) * (speed * seconds);
    }

    private void ShiftLocalViewer(Vector3 delta)
    {
        player.MoveOrigin(delta);
        party?.Effects.Shift(delta);
        if (party is null) country!.Cottage.ShowClosedDoor(country.OriginX, country.OriginZ);
        else party.Place();
        flyEyes += delta;
    }

    private void PublishUi()
    {
        values.Clear();
        if (mode == ChaosMode.Town && world is not null)
        {
            TimeSpan now = TimeSpan.FromSeconds(world.Clock.Now);
            page.Publish(values, values.Object(
                ("worlds", SampleNotice.Write(values)),
                ("mode", values.String("town")),
                ("time", values.String($"Day {now.Days}, {now:hh\\:mm\\:ss}")),
                ("place", values.String(world.CurrentPlaceSummary)),
                ("convoy", values.String(world.PlayConvoyLine)),
                ("notice", values.String(world.LastNotice)),
                ("prompt", values.String(world.Prompt)),
                ("saving", values.String(saves.Sign)),
                ("controls", values.String("WASD walk · E use · C crouch · F5 quicksave · F9 quickload · ` console · F2 small-cube country"))));
            return;
        }

        if (party is not null)
        {
            bool porch = party.Door.Active || Vector3.Distance(player.Feet, party.Door.Approach) < 2;
            string blade = party.Bayonet.Mounted ? "MMB / Enter thrust   ·   O remove bayonet" : "MMB / Enter bash   ·   O fix bayonet";
            string help = !party.Help ? "" : (party.Selected == FieldItem.Pistol || party.Reload.Active)
                ? $"Revolver   {party.Reload.Drum.Rounds} / 6   ·   LMB / U fire   ·   RMB / Q aim   ·   K reload / cancel   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected is FieldItem.FlintPistol or FieldItem.FlintRifle
                ? $"Flintlock {(party.Selected == FieldItem.FlintPistol ? "pistol" : "rifle")}   ·   LMB / U fire   ·   RMB / Q aim   ·   Shift+K pistol   ·   Shift+Y rifle   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Pickaxe
                ? $"Pickaxe   ·   LMB / U swing or hold to repeat   ·   RMB / Q brace   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Sword
                ? $"Sabre   ·   LMB / U cut   ·   MMB / Enter thrust   ·   RMB / Q guard   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : porch
                ? $"{party.Selected}   ·   {(party.CarryingCarbine ? $"E latch / cancel   ·   {blade}   ·   L reset" : "L equip carbine and reset")}   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   H tips   ·   9 path"
                : party.Selected == FieldItem.Carbine
                ? $"Carbine   ·   LMB / U fire   ·   RMB / Q aim   ·   {blade}   ·   Y reset   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   0 portraits   ·   E greet   ·   L porch   ·   H tips"
                : $"{party.Selected}   ·   Z / X cycle   ·   I inspect   ·   RMB ready   ·   R stow   ·   0 portraits   ·   E greet   ·   K revolver   ·   L porch   ·   V weather   ·   H tips   ·   8 leave";
            if (lastCountryHud.Header == "party" && lastCountryHud.Notice == help && lastCountryHud.Saving == saves.Sign) return;
            lastCountryHud = ("party", "", "", help, saves.Sign);
            page.Publish(values, values.Object(("worlds", SampleNotice.Write(values)), ("mode", values.String("party")),
                ("time", values.String("")), ("place", values.String("")), ("convoy", values.String("")),
                ("notice", values.String("")), ("prompt", values.String("")), ("saving", values.String(saves.Sign)), ("controls", values.String(help))));
            return;
        }

        ChaosCountryReadout r = country!.Readout(flying ? flyEyes : player.Feet);
        TimeSpan countryNow = TimeSpan.FromSeconds(country.Clock.Now);
        string travel = flying ? "FLYING" : (player.Grounded ? "Walking" : "Airborne");
        string header = FormattableString.Invariant(
            $"Day {countryNow.Days}, {countryNow:hh\\:mm\\:ss} · {r.NearestSiteName} ({r.NearestSiteDistance:0} m) · {r.CountryDescription} · {r.Column.Biome} / {r.Column.RockKind} · elev {r.WorldY:0.1} m · {travel}");
        string rings = FormattableString.Invariant(
            $"Cubes: 12.5cm {r.Near.EngineChunks}ch ({r.Near.SolidVoxels:N0}) · 50cm {r.Mid.EngineChunks}ch ({r.Mid.SolidVoxels:N0}) · 2m {r.Far.EngineChunks}ch ({r.Far.SolidVoxels:N0})");
        string worldLine = FormattableString.Invariant(
            $"World ({r.WorldX:0}, {r.WorldZ:0}) m · Weather: {r.Weather} · Gfx: {(r.MaxGraphics ? "MAX" : "Classic")} · Grass: {r.GrassMode} · Trees: {r.TreeMode} ({r.TreesCommitted})");

        (string, string, string, string, string) nextHud = (header, rings, worldLine, countryNotice, saves.Sign);
        if (nextHud == lastCountryHud) return;
        lastCountryHud = nextHud;

        page.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("mode", values.String("country")),
            ("time", values.String(header)),
            ("place", values.String(rings)),
            ("convoy", values.String(worldLine)),
            ("notice", values.String(string.IsNullOrEmpty(world?.LastNotice) ? countryNotice : world.LastNotice)),
            ("prompt", values.String(world?.Prompt ?? "")),
            ("saving", values.String(saves.Sign)),
            ("controls", values.String("WASD move · E use · F fly · V weather · M max/classic gfx · P post-FX · G grass · T trees · B blast · 1-8 sites/coast/cottage · 9 party · F5 save · F9 load · ` console · F2 town"))));
    }
}
