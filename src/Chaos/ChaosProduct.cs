using System.Globalization;
using System.Numerics;
using Chaos.Buildings;
using Chaos.Field;
using Chaos.Land;
using Chaos.Map;
using Chaos.Player;
using Chaos.Range;
using Chaos.Residents;
using RustyWorlds.Residents;
using Chaos.Saving;
using Chaos.Towns;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Holding;
using RustyWorlds.Hotbars;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Pressing;
using RustyWorlds.Roads;
using RustyWorlds.Saving;
using RustyWorlds.Time;
using TimingPart = RustyWorlds.Developing.Part;

namespace Chaos;

/// <summary>
/// Chaos and Opportunity game product: one unified 8.192 km streaming small-cube voxel world
/// containing Redgate, Northbank, the Granary, the grain convoy road, the Watchhouse interior,
/// the wilderness cottage, and shared weather and saving.
/// </summary>
public sealed class ChaosProduct : IEngineProduct, IDebugCommandModuleSource, IDebugCommandModule
{
    private const float FlySpeed = 32f;
    private const float FlyFastSpeed = 96f;
    private const double HudIntervalSeconds = 0.25;

    private static readonly TimingPart TimedSteps = new("simulation steps");
    private static readonly TimingPart TimedStreaming = new("terrain and town streaming");
    private static readonly TimingPart TimedPublish = new("scene publish");
    private static readonly TimingPart TimedUi = new("ui publish");

    private readonly IEngineContext engine;
    private readonly PreparationJobs? jobs;
    private readonly PlayerTuning tuning = new();
    private readonly FpsInput input;
    private readonly Presses earlyPresses;
    private readonly ChaosStickFocus stickFocus = new();
    private readonly UiStream stream;
    private readonly UiProjectionPublisher page;
    private readonly UiValueBuilder values = new();
    private readonly ChaosSaves saves;
    private readonly Timings timings;
    private readonly bool countryIncludeTrees;
    private readonly Func<FireCreateRequest, Fire>? createFireOverride;

    private ChaosWorld? world;
    private ChaosVoxelCountry? country;
    private ChaosCountryArms? countryArms;
    private readonly List<OrchardSitter> orchard = [];
    private HighMantles? mantles;
    private Chaos.Dens.LivingDenRenderer? livingDens;
    private AppearanceFact[] orchardFacts = [];
    private ResidentWardrobe? wardrobe;
    private OrchardLibrary? fittingLibrary;
    private ChaosRangeDebugModule? rangeDebug;
    private ChaosLivingDebug? livingDebug;
    private ChaosViewDebug? viewDebug;
    private ChaosFeelDebug? feelDebug;
    private CottageParty? party;
    internal TownWalk? BlockWalk { get; private set; }
    private CharacterObstacle[] combinedObstacles = [];
    private List<Vector3>? porteWalkPath;
    private int porteWalkIndex = -1;
    private PackPage? packPage;
    private HotbarPage? hotbarPage;
    private ChaosReliefMap? reliefMap;
    private readonly ChaosReliefMapUi reliefMapUi = new();
    private ChaosBodyMotion bodyMotion = new();
    private PlayerBody player = null!;
    private bool flying;
    private bool hideViewmodel;
    private bool packWasOpen;
    private Vector3 flyEyes;
    private double played;
    private int defaultLoadsIn = 1;
    private double defaultPace = ChaosWorld.ClockPace;
    private BramSchedule defaultBramSchedule;
    private ChaosGrainTuning? defaultGrainTuning;
    private string notice = "Redgate plateau — 12.5 cm / 50 cm / 2 m concentric small cubes.";
    private double hudElapsed;
    private bool hudDirty = true;
    private int hudPublishCount;
    private int castingHintNoticeVersion;
    private bool wasCastingSelected;
    private bool wasCastingOccupied;
    private string lastCastingSpell = "";
    private CastHands lastCastingHands;
    private double lastSampleTime;
    private int ignoreLookFrames;
    private (string Header, string Rings, string WorldLine, string Notice, string Prompt, string Saving, string Hotbar) lastHud;
    private bool running, broken, disposed;

    /// <summary>Entry point used by Rusty Engine host (<c>rusty dev</c>): resumes the newest persisted save if present, otherwise starts fresh at Redgate.</summary>
    public ChaosProduct(ProductCreateContext context)
    {
        engine = context.Engine;
        jobs = context.Jobs;
        ChaosBuildingLibrary.TryPrimeFromContent(engine);
        countryIncludeTrees = true;
        timings = new Timings(TimingWhere);
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []), PlayerCasting.Actions);
        earlyPresses = new Presses(AskGroundDeed, WouldRefuseGroundDeed);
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
            EnterWorld(ChaosVoxelCountry.DefaultSeed, includeTrees: true);
            saves.Begin(warmSerializer: true);
        }
    }

    /// <summary>Headless / test constructor for the unified world simulation (trees off by default for fast tests).</summary>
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
        ChaosBuildingLibrary.TryPrimeFromContent(engine);
        countryIncludeTrees = false;
        timings = new Timings(TimingWhere);
        defaultLoadsIn = loadsIn;
        defaultPace = pace;
        defaultBramSchedule = bramSchedule;
        defaultGrainTuning = grainTuning;
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []), PlayerCasting.Actions);
        earlyPresses = new Presses(AskGroundDeed, WouldRefuseGroundDeed);
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
        saves = new ChaosSaves(saveStore ?? new InMemorySaveStore(), saveTuning ?? new ChaosSaveTuning(), TakeSnapshot, ConfigureBadMoments);
        EnterWorld(saved?.Seed ?? ChaosVoxelCountry.DefaultSeed, includeTrees: false, savedWorld: saved, loadsIn: loadsIn, pace: pace, gateTimes: gateTimes, bramSchedule: bramSchedule, grainTuning: grainTuning);
        saves.Begin(warmSerializer: false);
    }

    private ChaosProduct(
        IEngineContext engine,
        PreparationJobs? jobs,
        ulong seed,
        bool includeTrees,
        ChaosViewSave? savedView,
        ChaosSave? savedWorld,
        IChaosSaveStore? saveStore,
        ChaosSaveTuning? saveTuning,
        int loadsIn,
        bool resumeLatest,
        Func<FireCreateRequest, Fire>? createFire = null)
    {
        this.engine = engine;
        this.jobs = jobs;
        ChaosBuildingLibrary.TryPrimeFromContent(engine);
        countryIncludeTrees = includeTrees;
        createFireOverride = createFire;
        timings = new Timings(TimingWhere);
        defaultLoadsIn = loadsIn;
        input = new FpsInput(engine, PlayerBody.Reads(tuning, []), PlayerCasting.Actions);
        earlyPresses = new Presses(AskGroundDeed, WouldRefuseGroundDeed);
        stream = engine.Ui.OpenStream(new UiStreamRequest("chaos", "chaos.page.v1"));
        page = new UiProjectionPublisher(engine.Ui, stream);
        saves = new ChaosSaves(saveStore ?? new InMemorySaveStore(), saveTuning ?? new ChaosSaveTuning(), TakeSnapshot, ConfigureBadMoments);
        if (resumeLatest && saves.Newest is { } latest)
        {
            LoadSavedGame(latest, warmSerializer: false);
        }
        else
        {
            EnterWorld(seed, includeTrees, savedView, savedWorld, loadsIn);
            saves.Begin(warmSerializer: false);
        }
    }

    internal static ChaosProduct CreateCountry(
        IEngineContext engine,
        PreparationJobs? jobs = null,
        ulong seed = ChaosVoxelCountry.DefaultSeed,
        bool includeTrees = true,
        ChaosViewSave? savedView = null,
        IChaosSaveStore? saveStore = null,
        ChaosSaveTuning? saveTuning = null,
        int loadsIn = 1,
        Func<FireCreateRequest, Fire>? createFire = null) =>
        new(engine, jobs, seed, includeTrees, savedView, savedWorld: null, saveStore, saveTuning, loadsIn, resumeLatest: false, createFire: createFire);

    /// <summary>Creates a fresh <see cref="ChaosProduct"/> that resumes the newest save from <paramref name="saveStore"/> (for headless leave-and-return tests).</summary>
    internal static ChaosProduct ResumeFromStore(
        IEngineContext engine,
        IChaosSaveStore saveStore,
        PreparationJobs? jobs = null,
        ChaosSaveTuning? saveTuning = null,
        bool includeTrees = false,
        int loadsIn = 1,
        Func<FireCreateRequest, Fire>? createFire = null) =>
        new(engine, jobs, ChaosVoxelCountry.DefaultSeed, includeTrees, savedView: null, savedWorld: null, saveStore, saveTuning, loadsIn: loadsIn, resumeLatest: true, createFire: createFire);

    internal ChaosWorld World => world ?? throw new InvalidOperationException("World not initialized.");
    internal ChaosVoxelCountry Country => country ?? throw new InvalidOperationException("World not initialized.");
    internal Clock Clock => World.Clock;
    internal PlayerBody Player => player;
    internal Presses Presses => earlyPresses;
    internal StickControl Stick => stickFocus.Stick;
    internal ChaosStickFocus StickFocus => stickFocus;
    internal ChaosBodyMotion BodyMotion => bodyMotion;
    internal ChaosViewDebug ViewDebug => viewDebug ??= new ChaosViewDebug(this);
    internal ChaosFeelDebug FeelDebug => feelDebug ??= new ChaosFeelDebug(this);
    internal int Days => World.Days;
    internal double Played => played;
    internal ChaosSaves Saves => saves;
    internal bool Flying => flying;
    internal bool IsReliefMapOpen => world?.IsReliefMapOpen == true;
    internal ChaosReliefMap ReliefMap => EnsureReliefMap();
    internal string? ReliefMapFocusedAction => reliefMapUi.FocusedActionId;
    internal ChaosCountryArms? CountryArms => countryArms;
    internal CottageLatch? Latch => party?.Door;
    internal RevolverReload? Reload => party?.Reload;
    internal FlintlockShot? Flint => party?.Flint;
    internal RevolverShot? PistolShot => party?.PistolShot;
    internal ShotEffects? Effects => party?.Effects;
    internal CarbineShot? Shot => party?.Shot;
    internal RifleBayonet? Bayonet => party?.Bayonet;
    internal RifleMelee? Melee => party?.Melee;
    internal PistolWhip? Whip => party?.Whip;
    internal Fists? Fists => party?.Fists;
    internal SpellCast? Spell => party?.Spell ?? countryArms?.Casting;
    internal HandAction? HandAction => party?.Action;
    internal PracticeBall? PracticeBall => party?.Ball;
    internal float Guard => party?.Guard ?? 0;
    internal Sabre? Sabre => party?.Sabre;
    internal PickaxeSwing? Pick => party?.Pick;
    internal SledgehammerSwing? Sledge => party?.Sledge;

    public void Start()
    {
        running = true;
        hudDirty = true;
        lastHud = default;
        ResetCastingNoticeTracking();
        engine.GameplayTime.SetRate(world!.Play.Rate);
        PublishUi();
    }

    public void Pause()
    {
        running = false;
        LeaveWorldActions();
        world?.Casting.Folio.Close();
        SyncFocus();
        player.ReleaseInput();
    }

    public void Resume()
    {
        running = true;
        player.ReleaseInput();
        SyncFocus();
    }

    internal void SetConsoleFocus(bool active)
    {
        stickFocus.ConsoleSuspended = active;
        if (active) LeaveWorldActions();
        SyncFocus();
    }

    public void Restart()
    {
        JumpToSite(country!.Land.Redgate);
        Start();
    }

    public ProductUpdateResult Update(ProductUpdate update)
    {
        if (disposed) return ProductUpdateResult.None;
        using Timings.Update timed = timings.Begin(update.Facts);
        try
        {
            ProductUpdateFacts facts = update.Facts;
            string priorSign = saves.Sign;
            saves.Shown(facts.HostElapsedSeconds);

            if (world is not null && ChaosStickFocus.TryReadConsoleFocus(update.Input, out bool consoleActive))
                SetConsoleFocus(consoleActive);

            if (!running)
            {
                SyncFocus();
                saves.Look();
                if (saves.Sign != priorSign) PublishUi();
                return ProductUpdateResult.None;
            }

            float elapsed = (float)facts.HostElapsedSeconds;
            stickFocus.BeginUpdate(elapsed);

            if (world is not null && country is not null && (world.IsReliefMapOpen || country.AllSettled))
            {
                bool wasFieldReady = world.IsFieldPreparationReady;
                int prevFieldPct = world.FieldPreparationPercent;
                double budgetMs = !world.IsReliefMapOpen
                    ? 1.5
                    : (world.Travel.IsActive && world.Travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                        ? 8.0
                        : 28.0;
                bool nowFieldReady = world.StepFieldPreparationForBudget(budgetMilliseconds: budgetMs);
                if (world.IsReliefMapOpen && ((!wasFieldReady && nowFieldReady) || world.FieldPreparationPercent != prevFieldPct))
                    hudDirty = true;
            }

            if (stickFocus.ConsoleSuspended)
            {
                SyncFocus();
                StickFrame suspendedSf = stickFocus.Consume(input, update.Input, consumeInterval: true, fineAim: false, worldHeld: true);
                if (suspendedSf.FocusCleared) OnFocusCleared();
                saves.Look();
                if (saves.Sign != priorSign) PublishUi();
                return ProductUpdateResult.None;
            }

            if (world is { Travel.IsActive: true, IsReliefMapOpen: false })
                OpenReliefMap(allowDuringLoading: true);

            bool mapUiClose = false;
            bool mapUiTouched = HandleReliefMapPayloads(update.Input, out mapUiClose);
            if (world is { IsReliefMapOpen: true })
            {
                SyncFocus();
                StickFrame mapSf = stickFocus.ConsumeForMap(input, update.Input, out ReadOnlySpan<ProductInputEvent> mapEvents);
                if (mapSf.FocusCleared) OnFocusCleared();
                PhysicalInputState mapKeys = input.Physical;
                if (mapKeys.Pressed(KeyboardControl.F5))
                {
                    saves.SaveManual(ChaosSaves.Quick, "quicksave");
                    hudDirty = true;
                    using (TimedUi.Time()) PublishUi();
                    return ProductUpdateResult.None;
                }
                if (mapKeys.Pressed(KeyboardControl.F9))
                {
                    string target = saves.In(ChaosSaves.Quick) is not null ? ChaosSaves.Quick : "latest";
                    LoadSlot(target);
                    using (TimedUi.Time()) PublishUi();
                    return ProductUpdateResult.None;
                }

                if (mapUiClose)
                {
                    if (!world.Travel.IsActive && !world.Travel.IsSteppingDown) CloseReliefMap();
                }
                else
                {
                    ChaosReliefMap map = EnsureReliefMap();
                    bool mapDirty = map.StepInput(mapEvents, elapsed, out ReliefCameraAction action, handleStandardPicks: false);
                    bool hoverDirty = map.UpdateHoverScreen(action.HoverScreenNormalized, world);
                    bool actionDirty = HandleReliefMapCameraAction(map, action);
                    if (mapDirty || hoverDirty || actionDirty || mapUiTouched)
                        hudDirty = true;
                }

                if (world.Travel.IsActive)
                {
                    if (world.Travel.IsSteppingDown)
                        world.StepCrossings();
                    else if (world.Travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                        world.Travel.Step(facts.HostElapsedSeconds);

                    if (!world.Travel.IsActive)
                    {
                        double postSample = AdvanceSampleTime(facts);
                        if (world.IsOnValley && country is not null)
                        {
                            using (TimedStreaming.Time())
                                country.Step(flying ? flyEyes : player.Feet, ShiftLocalViewer, 0f, underRoof: world.IsUnderRoof);
                        }
                        CloseReliefMap();
                        bodyMotion.Cut();
                        player.VisualOffset = ViewOffset.None;
                        player.SnapCut();
                        PublishWorldScene(postSample, 0f, mapKeys);
                        double postRate = world.Play.Rate;
                        if (postRate != facts.GameplayRate) engine.GameplayTime.SetRate(postRate);
                        saves.Look();
                        using (TimedUi.Time()) PublishUi();
                        return ProductUpdateResult.None;
                    }

                    if (world.IsReliefMapOpen)
                    {
                        SyncOpenReliefMap();
                        hudDirty = true;
                    }
                }

                if (!world.IsReliefMapOpen)
                {
                    double closeSample = AdvanceSampleTime(facts);
                    bodyMotion.Cut();
                    player.VisualOffset = ViewOffset.None;
                    player.SnapCut();
                    PublishWorldScene(closeSample, 0f, mapKeys);
                }

                double mapRate = world.Play.Rate;
                if (mapRate != facts.GameplayRate) engine.GameplayTime.SetRate(mapRate);
                saves.Look();
                if (saves.Sign != priorSign || hudDirty || hudElapsed >= 0.1)
                {
                    hudElapsed = 0;
                    hudDirty = false;
                    using (TimedUi.Time()) PublishUi();
                }
                else
                {
                    hudElapsed += facts.HostElapsedSeconds;
                }
                return ProductUpdateResult.None;
            }

            bool pageTouched = HandlePackAndHotbarPayloads(update.Input);
            bool openBefore = party is null && world!.IsPackOrHotbarOpen;
            if (openBefore != packWasOpen)
            {
                player.DropPendingActions();
                packWasOpen = openBefore;
                hudDirty = true;
            }
            SyncFocus();

            bool canAim = !openBefore && !flying && party is null && BlockWalk is null && world is { Casting.Folio.Open: false };
            bool fineAim = ChaosStickFocus.WillBeAiming(input.Physical, update.Input, world, canAim);
            bool worldHeld = world!.Play.HeldBy is not null;
            StickFrame sf = stickFocus.Consume(input, update.Input, consumeInterval: !openBefore, fineAim: fineAim, worldHeld: worldHeld);
            PhysicalInputState keys = input.Physical;
            if (sf.FocusCleared) OnFocusCleared();
            if (party is null && BlockWalk is null && world is { WaitsForCubeGround: true }
                && world.RefreshCubeGround(flying ? flyEyes : player.Feet, flying ? null : player.Looks.YawRadians))
                world.Casting.ReconcileHold(input.Controls);
            if (HandleSpellScreens(update.Input, facts, openBefore)) return ProductUpdateResult.None;

            if (!sf.FocusCleared && party is null && BlockWalk is null && world is not null && world.Play.HeldBy is null
                && (keys.Pressed(KeyboardControl.KeyM) || WasControllerButtonPressed(update.Input, ControllerButton.Button8)))
            {
                OpenReliefMap();
                if (world.Play.Rate != facts.GameplayRate) engine.GameplayTime.SetRate(world.Play.Rate);
                hudDirty = false;
                hudElapsed = 0;
                using (TimedUi.Time()) PublishUi();
                return ProductUpdateResult.None;
            }

            if (keys.Pressed(KeyboardControl.F5))
            {
                saves.SaveManual(ChaosSaves.Quick, "quicksave");
                hudDirty = true;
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

            if (party is null && world is not null)
            {
                if (world.IsPackOrHotbarOpen)
                {
                    if (HandleOpenPackOrHotbarKeys(keys)) hudDirty = true;
                    if (!world.IsPackOrHotbarOpen && packWasOpen)
                    {
                        player.DropPendingActions();
                        packWasOpen = false;
                        SyncFocus();
                        hudDirty = true;
                    }
                }
                else if (!flying && !sf.FocusCleared && world.Play.HeldBy is null && (keys.Pressed(KeyboardControl.KeyI) || keys.Pressed(KeyboardControl.Tab)))
                {
                    world.TogglePack();
                    packWasOpen = world.IsPackOrHotbarOpen;
                    SyncFocus();
                    hudDirty = true;
                }
            }

            bool packOpenNow = party is null && world!.IsPackOrHotbarOpen;
            FpsInputFrame frame = default;
            if (!openBefore && !packOpenNow && !sf.FocusCleared)
            {
                if (sf.Focus == ControlFocus.ExternalView)
                {
                    FpsInputFrame flyFrame = sf.ExternalFrame;
                    if (ignoreLookFrames > 0)
                    {
                        ignoreLookFrames--;
                        flyFrame = flyFrame with { PointerDelta = Vector2.Zero };
                    }
                    player.ApplyLook(flyFrame, sf.IntervalConsumed);
                    frame = flyFrame;
                }
                else if (sf.Focus == ControlFocus.World)
                {
                    stickFocus.SyncTuning(world, input);
                    StickFrame lookSf = sf;
                    if (ignoreLookFrames > 0)
                    {
                        ignoreLookFrames--;
                        lookSf = lookSf with { PointerDelta = Vector2.Zero };
                    }
                    player.ApplyLook(in lookSf, lookSf.IntervalConsumed);
                    frame = sf.WorldFrame;
                }
            }

            UpdateWorld(frame, keys, facts, suppressWorldActions: openBefore || sf.FocusCleared);
            if (party is null && world is not null)
            {
                world.UpdateOpenScreens();
                if (world.IsPackOrHotbarOpen != packWasOpen)
                {
                    player.DropPendingActions();
                    packWasOpen = world.IsPackOrHotbarOpen;
                    SyncFocus();
                    hudDirty = true;
                }
            }
            saves.Look();
            if (saves.Sign != priorSign || pageTouched || (party is null && world!.IsPackOrHotbarOpen)) hudDirty = true;
            if (party is null && BlockWalk is null && world is not null && !world.IsPackOrHotbarOpen)
            {
                SyncCastingNoticeTracking();
                if (!hudDirty && (ComputeWorldPrompt() != lastHud.Prompt || ComputeWorldNotice() != lastHud.Notice))
                    hudDirty = true;
            }
            hudElapsed += facts.HostElapsedSeconds;
            if (hudDirty || hudElapsed >= HudIntervalSeconds)
            {
                hudElapsed = 0;
                hudDirty = false;
                using (TimedUi.Time()) PublishUi();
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
        bool held = world!.Play.HeldBy is not null;
        StepWorld(frame, seconds);
        if (!held && world.Play.HeldBy is null)
        {
            played += seconds;
            saves.Autosave.Passed(seconds);
        }
    }

    internal ChaosBlastResult BlastAhead(float radiusMetres = 1.6f)
    {
        if (country is null || world is null || !world.IsOnValley) return default;
        Gaze gaze = flying ? new Gaze(flyEyes, player.Forward) : player.Gaze;
        Vector3 eye = gaze.Eyes;
        Vector3 dir = Vector3.Normalize(gaze.Forward);
        SpatialHit cannonHit = engine.Spatial.CastRay(new(country.CollisionSession, eye, dir, 80,
            new(uint.MaxValue, uint.MaxValue), default, default, default));
        ChaosBlastResult result;
        if (cannonHit.Present && world.Cannons.Owns(cannonHit))
        {
            int cannonRemoved = world.Cannons.Blast(cannonHit.Point, radiusMetres, power: 4.6f, impulse: 32f);
            ChaosBlastResult terrain = country.BlastAt(cannonHit.Point, radiusMetres, power: 3.2f, out _);
            result = terrain with { Hit = true, RemovedVoxels = terrain.RemovedVoxels + cannonRemoved };
        }
        else
        {
            result = country.BlastCrater(eye, gaze.Forward, radiusMetres);
            if (result.Hit)
            {
                Vector3 localHit = country.LocalFromWorld(result.GlobalHitPoint.X, result.GlobalHitPoint.Y, result.GlobalHitPoint.Z);
                int cannonRemoved = world.Cannons.Blast(localHit, radiusMetres, power: 4.6f, impulse: 32f);
                if (cannonRemoved > 0) result = result with { RemovedVoxels = result.RemovedVoxels + cannonRemoved };
            }
        }
        if (result.RemovedVoxels > 0)
        {
            party?.Place();
            saves.Autosave.Ask(ChaosSaves.Crater);
        }
        notice = result.Hit
            ? (result.RemovedVoxels > 0
                ? $"Blasted {result.RemovedVoxels} cubes (exposed {result.DeepestExposed})."
                : "Hit hard bedrock — blast had no effect.")
            : "No terrain within 80 m of crosshair.";
        return result;
    }

    internal void JumpToSite(ChaosSite site, float yawDegrees = 0f, bool visitingStudy = false)
    {
        if (country is null || world is null) return;
        earlyPresses.Forget();
        CloseReliefMap();
        world.Triggers.Clear();
        world.Casting.Folio.Close();
        world.Casting.Cancel();
        world.ClosePackAndHotbar();
        packWasOpen = false;
        ClearOrchardStudy();
        LeaveParty();
        if (!visitingStudy) country.StopStudy();
        porteWalkPath = null;
        porteWalkIndex = -1;
        if (!world.IsOnValley)
        {
            world.LoadedGround.LeaveApart(world.Roster);
            world.LoadedGround.SetIndoors(false);
        }
        Vector3 feet = country.JumpTo(site, ShiftLocalViewer);
        flying = false;
        player.Place(feet, yawDegrees, onFloor: true);
        bodyMotion.Cut();
        player.VisualOffset = ViewOffset.None;
        world.Living.ClearPlayerStep();
        flyEyes = player.Eyes;
        world.SyncCubeGroundAfterJump(country, feet, player.Looks.YawRadians);
        saves.Autosave.Ask(ChaosSaves.Arriving);
        notice = $"Jumped to {site.Name} ({site.X:0} m, {site.Z:0} m, elev {site.Elevation:0.0} m).";
    }

    private void LeaveParty(bool restoreArms = true)
    {
        earlyPresses.Forget();
        if (BlockWalk is { } study)
        {
            BlockWalk = null;
            engine.Graphics.PublishSnapshot([]);
            if (country!.Study == BuildingStudy.TownBlock) country.StopStudy();
            study.Dispose();
        }
        if (party is null) return;
        player.PortraitFov = null;
        party.Dispose();
        party = null;
        country!.Cottage?.ShowClosedDoor(country.OriginX, country.OriginZ);
        if (restoreArms && !disposed && country is not null)
            countryArms ??= CreateCountryArms();
        lastHud = default;
    }

    private ChaosCountryArms CreateCountryArms() =>
        new(engine, warnWhenMissing: countryIncludeTrees, onWarning: msg => { notice = msg; hudDirty = true; });

    private void VisitParty()
    {
        JumpToSite(country!.StartCottage().Site, country.CottageYawDegrees, visitingStudy: true);
        earlyPresses.Forget();
        world!.ClosePackAndHotbar();
        packWasOpen = false;
        countryArms?.Dispose();
        countryArms = null;
        party = new CottageParty(engine, country);
        player.LookAt(party.Centre);
        saves.Autosave.Ask(ChaosSaves.InOrOut);
    }

    private void VisitStudy(FieldStudy study)
    {
        if (orchard.Count > 0 || mantles != null) ClearOrchardStudy();
        if (party is null) VisitParty();
        flying = false;
        party!.AtStudy(player, study);
        flyEyes = player.Eyes;
        hudDirty = true;
    }

    internal void SetFlying(bool enabled)
    {
        if (country is null || world is null || !world.IsOnValley || flying == enabled) return;
        if (enabled)
        {
            earlyPresses.Forget();
            world.Triggers.Clear();
            world.Living.ClearPlayerStep();
            bodyMotion.Cut();
            player.VisualOffset = ViewOffset.None;
            flying = true;
            flyEyes = player.Eyes;
            SyncFocus();
            notice = "Flight enabled (WASD + look, Space up, C down, Shift fast).";
        }
        else
        {
            flying = false;
            (double wx, _, double wz) = country.WorldFromLocal(flyEyes);
            double groundY = ChaosVoxelPitch.Snap(country.Land.HeightAt(wx, wz), ChaosVoxelPitch.Medium);
            float feetY = MathF.Max((float)groundY, flyEyes.Y - (tuning.Height - tuning.EyeBelowTop));
            feetY = (float)country.NearRing.RoomFrom(wx, feetY, wz, tuning.Radius, tuning.Height);
            player.Place(new Vector3(flyEyes.X, feetY, flyEyes.Z), player.YawDegrees, onFloor: feetY <= groundY + 0.05f);
            bodyMotion.Cut();
            player.VisualOffset = ViewOffset.None;
            SyncFocus();
            world.Living.ClearPlayerStep();
            notice = "Flight disabled — walking on 12.5 cm cubes.";
        }
    }

    internal ChaosLivingDebug LivingDebug => livingDebug ??= new ChaosLivingDebug(() => World);

    internal ChaosRangeDebugModule RangeDebug => rangeDebug ??= new ChaosRangeDebugModule(
        () => World,
        () => JumpToSite(World.Range.FiringPoint, yawDegrees: 90f),
        msg => { notice = msg; hudDirty = true; PublishUi(); },
        () => countryArms);

    private string TimingWhere()
    {
        if (BlockWalk is not null) return "town study";
        if (party is not null) return "cottage study";
        if (world is null) return "starting";
        if (!world.IsOnValley) return world.CurrentPlaceName;
        return country is not null ? country.ValleyTown.Site.Name : world.CurrentPlaceName;
    }

    public void RegisterDebugCommands(IDebugCommandModuleRegistrar registrar)
    {
        registrar.Register(this);
        registrar.Register(RangeDebug);
        registrar.Register(LivingDebug);
        registrar.Register(ViewDebug);
        registrar.Register(FeelDebug);
        registrar.Register(new StuckDebugModule(() => world?.Porte.Crowd));
        registrar.Register(new SlowDebugModule(timings));
        registrar.Register(new MenuDebugModule(() =>
        [
            RangeDebug.BuildRangePage(),
            LivingDebug.Page(),
            WorldPage(),
            ViewDebug.BuildPage(),
            FeelDebug.BuildPage(),
            TownPage(),
            EveryGamesPages.Stuck(() => world?.Porte.Crowd),
            EveryGamesPages.Slow(timings),
            StudiesPage(),
        ]));
    }

    internal DeveloperPage TownPage() => new("town", "Winter Porte", page =>
    {
        ChaosPorteLife porte = world!.Porte;
        page.Says(porte.DescribeTown());
        page.Under("Travel");
        page.Button("South Gate", "chaos.goto porte");
        page.Button("Waterfront quay", "chaos.goto porte-quay");
        page.Button("Road approach", "chaos.goto porte-road");
        page.Under("Time of day");
        page.Button("08:00 (Morning work)", "chaos.porte.hour 8");
        page.Button("13:00 (Noon / Market)", "chaos.porte.hour 13");
        page.Button("18:00 (Evening watch change)", "chaos.porte.hour 18");
        page.Button("23:00 (Night / Sleep)", "chaos.porte.hour 23");
        page.Under("Residents");
        page.Button("List all 20 residents", "chaos.porte.people");
        page.Button("Revive downed townsfolk", "chaos.revive");
        page.Picture("Winter Porte plan", porte.BuildDrawingSvg(world.IsOnValley ? (flying ? flyEyes : player.Feet) : null));
    });

    internal DeveloperPage WorldPage() => new("world", "World", page =>
    {
        var land = country!;
        page.Under("Travel");
        page.Button("Open relief map [M]", "chaos.map open");
        page.Switch("Free flight", flying, "chaos.fly true", "chaos.fly false", "Space rises, C descends and Shift flies faster.");
        foreach (var site in land.Land.Sites) page.Button(site.Name, PageLines.Command("chaos.goto", site.Id));
        page.Button("Winter Porte road", "chaos.goto porte-road");
        page.Button("Winter Porte quay", "chaos.goto porte-quay");
        page.Button("Coast", "chaos.goto coast");
        page.Button("Cottage path", "chaos.goto cottage");
        page.Under("Atmosphere");
        if (!land.FireSystem.Available)
            page.Says("Fire does not spread here (Engine fire service unavailable in this host).");
        page.Choice("Weather", land.Weather, new[] { "Fine", "Mist", "Rain", "Storm" }
            .Select(name => (name, PageLines.Command("chaos.weather", name))));
        page.Switch("Maximum graphics", land.MaxGraphics, "chaos.graphics max", "chaos.graphics classic");
        page.Switch("Post processing", land.PostEnabled, "chaos.post true", "chaos.post false");
        page.Switch("Indirect light probes", land.ProbesEnabled, "chaos.probes true", "chaos.probes false");
        page.Switch("Show weapon", !hideViewmodel, "chaos.gun true", "chaos.gun false");
        page.Under("Vegetation");
        page.Choice("Grass", land.GrassMode.ToString(), Enum.GetNames<ChaosGrassMode>()
            .Select(name => (name, PageLines.Command("chaos.grass", name))));
        page.Choice("Trees", land.TreeMode.ToString(), Enum.GetNames<ChaosTreeMode>()
            .Select(name => (name, PageLines.Command("chaos.trees", name))));
        page.Button("Painted grass and trees", "chaos.foliage true");
        page.Button("Dagger grass and hybrid trees", "chaos.foliage false");
    });

    internal static DeveloperPage StudiesPage() => new("studies", "Studies", page =>
    {
        page.Says("Animation previews use separate equipment. Return to the path to resume country combat.");
        page.Button("Test buildings · status", "chaos.studies status");
        page.Button("Clear test buildings · return to Redgate", "chaos.studies off");
        page.Button("Supply barn and kegs", "chaos.goto kegs");
        page.Button("Compare building scales", "chaos.compare redgate");
        page.Button("Return to the path", "chaos.goto cottage");
        page.Button("Cottage party", "chaos.goto party");
        page.Button("Door latch", "chaos.goto latch");
        page.Under("Handling");
        page.Button("Carbine", "chaos.goto carbine");
        page.Button("Revolver", "chaos.goto reload");
        page.Button("Flintlock pistol", "chaos.goto flint-pistol");
        page.Button("Flintlock rifle", "chaos.goto flint-rifle");
        page.Button("Sabre", "chaos.goto sword");
        page.Button("Pickaxe", "chaos.goto pickaxe");
        page.Button("Sledgehammer", "chaos.goto sledgehammer");
        page.Button("Iron bomb", "chaos.goto bomb");
        page.Button("Fists", "chaos.goto fists");
        page.Button("Casting", "chaos.goto spell");
        page.Button("Use and throw", "chaos.goto hands");
        page.Under("Survey Strand residents");
        page.Button("At customs · Orchard Cross", "chaos.dress rural saved strand");
        page.Button("At customs · Railway Cut", "chaos.dress utilitarian saved strand");
        page.Button("At customs · Survey Strand", "chaos.dress colonial saved strand");
        page.Button("Survey Strand · All twelve", "chaos.dress colonial saved green");
        page.Button("Residence, soundings and engine", "chaos.dress colonial saved second");
        page.Button("Collector, nursery and steamer", "chaos.dress colonial saved third");
        page.Button("Field botanist · Bungalow", "chaos.dress colonial saved lida-home");
        page.Button("Illustrator · On the street", "chaos.dress colonial saved anja-walk");
        page.Button("Illustrator · In the shade", "chaos.dress colonial saved anja-home");
        page.Button("Porcelain painter · Hand fan", "chaos.dress colonial saved rosa-home");
        page.Button("Survey Corps · White station", "chaos.dress white-station saved green");
        page.Button("Survey Corps · Ochre bank", "chaos.dress ochre-bank saved green");
        page.Button("Survey Corps · Blue water", "chaos.dress blue-water saved green");
        page.Under("High Mantles");
        page.Button("A single watcher", "chaos.mantles lone");
        page.Button("Watch the ridge", "chaos.mantles ridge");
        page.Button("Over the dunes", "chaos.mantles dune");
        page.Button("At the tree line", "chaos.mantles steppe");
        page.Button("Approach the hollow", "chaos.mantles close");
        page.Button("Call and reply", "chaos.mantles relay");
        page.Button("Compare three cloaks", "chaos.mantles line");
        page.Button("Den defenders · all three", "chaos.mantles crew");
        page.Button("Tongs · seize", "chaos.mantles tongs");
        page.Button("Crook · pull", "chaos.mantles crook");
        page.Button("Smother · press", "chaos.mantles smother");
        page.Button("The den mouth", "chaos.mantles den");
        page.Button("Answer from below", "chaos.mantles below");
        page.Button("The lower road", "chaos.mantles approach");
        page.Button("Clear watchers", "chaos.mantles off");
        page.Under("Living Dens");
        page.Button("List dens", "chaos.dens");
        page.Button("Den 1 · State", "chaos.den.state 1");
        page.Button("Den 1 · Approach", "chaos.den 1 mouth");
        page.Button("Den 1 · Chamber", "chaos.den 1 chamber");
        page.Button("Den 1 · Ridge perch", "chaos.den 1 ridge");
        page.Button("Den 1 · Air vent", "chaos.den 1 vent");
        page.Button("Den 1 · Draw smoke in", "chaos.den.smoke 1 0.8");
        page.Button("Den 1 · Clear smoke", "chaos.den.smoke 1 off");
        page.Button("Den 1 · Hit Tongs (interrupt)", "chaos.den.hit 1 tongs 2.0");
        page.Under("Horned travellers");
        page.Button("Silk merchant · Swift", "chaos.horns long_caravan swift 18 lida");
        page.Button("Silk merchant · Bow", "chaos.horns long_caravan bow 18 lida");
        page.Button("Silk merchant · Plume", "chaos.horns long_caravan plume 18 lida");
        page.Button("Listening · Standard neck", "chaos.horns long_caravan swift 18 oskar-listen-short");
        page.Button("Listening · Longer neck", "chaos.horns long_caravan swift 18 oskar-listen-tall");
        page.Button("Camp · Recipes", "chaos.circuit first");
        page.Button("Fingers · Horn nails", "chaos.cobbler caravan horn oskar-hand");
        page.Button("Fingers · Filed", "chaos.cobbler caravan filed oskar-hand");
        page.Button("Fingers · Hook", "chaos.cobbler caravan hook oskar-hand");
        page.Button("Walking boots", "chaos.cobbler caravan horn oskar-boots");
        page.Button("Festival shoes", "chaos.cobbler festival horn oskar-boots");
        page.Button("Walk past the cobbler", "chaos.cobbler festival horn oskar-stride");
        page.Button("Riding boots", "chaos.cobbler lancer horn oskar-boots");
        page.Button("Four households", "chaos.horns long_caravan mixed 18 first");
        page.Button("Wind reader · Walk", "chaos.horns long_caravan mixed 18 mara-walk");
        page.Button("Escort · Storm Blue", "chaos.horns storm-blue mixed 18 green");
        page.Under("The Long Caravan");
        page.Button("Wind Road · All twelve", "chaos.dress long_caravan saved green");
        page.Button("Silk, maps, wheels and sails", "chaos.dress long_caravan saved first");
        page.Button("Mill, relay, wind and harness", "chaos.dress long_caravan saved second");
        page.Button("Speaker, dyer, drover and weaver", "chaos.dress long_caravan saved third");
        page.Button("Silk yard · Paired swifts", "chaos.dress long_caravan saved lida-home");
        page.Button("Wind reader · Sail gauge", "chaos.dress long_caravan saved mara-home");
        page.Button("Wind Lancers · Storm blue", "chaos.dress storm-blue saved green");
        page.Button("Wind Lancers · Red pass", "chaos.dress red-pass saved green");
        page.Button("Wind Lancers · White felt", "chaos.dress white-felt saved green");
        page.Button("Standard bearer · On the road", "chaos.dress wind_lancers saved mara-walk");
        page.Under("Still Current residents");
        page.Button("Water Board · All twelve", "chaos.dress still_current saved green");
        page.Button("Tea, letters, locks and cloth", "chaos.dress still_current saved first");
        page.Button("Sorting, delivery and repairs", "chaos.dress still_current saved second");
        page.Button("Broker, server, pilot and weaver", "chaos.dress still_current saved third");
        page.Button("At the moon gate", "chaos.dress still_current saved lida-home");
        page.Button("Carrier · Letter lift", "chaos.dress still_current saved silas-home");
        page.Button("Water engineer · Gauge room", "chaos.dress still_current saved mara-home");
        page.Button("Loom tender · Walk", "chaos.dress still_current saved anja-walk");
        page.Button("Canal Rifles · Sluice grey", "chaos.dress sluicegrey saved green");
        page.Button("Canal Rifles · Field drab", "chaos.dress field-drab saved green");
        page.Button("Canal Rifles · Soundings", "chaos.dress soundings saved green");
        page.Under("Painted Heights residents");
        page.Button("Dye court · All twelve", "chaos.dress heights saved green");
        page.Button("Dye, accounts and stone", "chaos.dress heights saved first");
        page.Button("Scales, dispatch and water", "chaos.dress heights saved second");
        page.Button("Exchange, signals and loom", "chaos.dress heights saved third");
        page.Button("Master dyer · At the samples", "chaos.dress heights saved lida-home");
        page.Button("Cacao accountant · Cord ledger", "chaos.dress heights saved oskar-home");
        page.Button("Keeper of rain · In the gallery", "chaos.dress heights saved mara-home");
        page.Button("Terrace Guard · Rampart", "chaos.dress rampart saved green");
        page.Button("Terrace Guard · Snowline", "chaos.dress snowline saved green");
        page.Button("Terrace Guard · Night watch", "chaos.dress nightwatch saved green");
        page.Under("Sixth Regiment");
        page.Button("Enlisted · Mains", "chaos.reserve mains enlisted");
        page.Button("Officers · Mains", "chaos.reserve mains officers");
        page.Button("All ranks · Saved colours", "chaos.reserve saved all");
        page.Button("Enlisted · On the march", "chaos.reserve mains enlisted-march");
        page.Button("Officers · Salute", "chaos.reserve blackout officers-salute");
        page.Button("Rifle private · In the hall", "chaos.reserve mains private");
        page.Button("Survey major · In the hall", "chaos.reserve limewash major");
        page.Button("Colonel · In the yard", "chaos.reserve blackout colonel-path");
        page.Under("Second shift");
        page.Button("Pipe fitter · In the aisle", "chaos.shift fitter portrait");
        page.Button("Before and after", "chaos.shift pair green");
        page.Button("Boiler tender · At the gate", "chaos.shift stoker path");
        page.Button("Inspector · Bareheaded", "chaos.shift inspector portrait");
        page.Button("Conduit sapper · Across the yard", "chaos.shift sapper walk");
        page.Button("Second shift · All four", "chaos.shift all green");
        page.Button("Second shift · Along the aisle", "chaos.shift all floor");
        page.Button("Second shift · Through the glass", "chaos.shift all glass");
        page.Under("Green Register staff");
        page.Button("Engine hall · All twelve", "chaos.dress necromancers saved green");
        page.Button("Register, drives and relay", "chaos.dress necromancers saved first");
        page.Button("Washhouse, lift and ward", "chaos.dress necromancers saved second");
        page.Button("Commission and night relief", "chaos.dress necromancers saved third");
        page.Button("Stroke inspector", "chaos.dress necromancers saved oskar");
        page.Button("Physician on the floor", "chaos.dress necromancers saved mara-home");
        page.Button("Works Reserve · Mains", "chaos.dress mains saved green");
        page.Button("Works Reserve · Limewash", "chaos.dress limewash saved green");
        page.Button("Works Reserve · Blackout", "chaos.dress blackout saved green");
        page.Under("Court of Hours · Traces");
        page.Button("Lady of the Meridian · Unmarked", "chaos.trace celestial plain 18 mara");
        page.Button("Lady of the Meridian · Stars", "chaos.trace celestial stars 18 mara");
        page.Button("Lady of the Meridian · Eclipse", "chaos.trace celestial eclipse 18 mara");
        page.Button("Lady of the Meridian · Wanderer", "chaos.trace celestial wanderer 18 mara");
        page.Button("Reading the stars · Mirror polisher", "chaos.trace celestial stars 18 ida-read");
        page.Button("Mirror polisher · Stars", "chaos.trace celestial stars 18 ida");
        page.Button("Mirror polisher · Hand", "chaos.trace celestial stars 18 ida-hand");
        page.Button("Astronomer · Wanderer", "chaos.trace celestial wanderer 18 oskar");
        page.Button("On the steps · All twelve", "chaos.trace celestial mixed 18 green");
        page.Under("Court of Hours residents");
        page.Button("Observatory court · All twelve", "chaos.dress celestial saved green");
        page.Button("Folio, sky and brass", "chaos.dress celestial saved first");
        page.Button("Mirror, herald and flame", "chaos.dress celestial saved second");
        page.Button("Calendar and poetry", "chaos.dress celestial saved third");
        page.Button("The astronomer’s dial", "chaos.dress celestial saved oskar-home");
        page.Button("Lady of the Meridian", "chaos.dress celestial saved mara-home");
        page.Button("Meridian Guard · Solar", "chaos.dress solar saved green");
        page.Button("Meridian Guard · Alabaster", "chaos.dress alabaster saved green");
        page.Button("Meridian Guard · Vesper", "chaos.dress vesper saved green");
        page.Under("Porte watch and wharf");
        page.Button("Sera and Corin · Gate watch", "chaos.dress south_gate 18 green");
        page.Button("Sera · Day watch coat", "chaos.dress south_gate 18 lida");
        page.Button("Porters, purser and ferry", "chaos.dress bale_wharf 18 green");
        page.Button("Chandlery, cooperage and sail loft", "chaos.dress sail_court 18 green");
        page.Button("Hawkers · Silk Market", "chaos.dress silk_market 18 green");
        page.Under("Fire brigades");
        page.Button("Winter Porte · Quay", "chaos.dress winter_porte_fire 18 green");
        page.Button("Iron Counties · Station", "chaos.dress utilitarian_fire 18 green");
        page.Button("Orchard Cross · Volunteers", "chaos.dress rural_fire 18 green");
        page.Button("Soundings Company · River", "chaos.dress colonial_fire 18 green");
        page.Button("Court of Hours · Star", "chaos.dress celestial_fire 18 green");
        page.Button("Green Register · Mains", "chaos.dress necromancers_fire 18 green");
        page.Button("Stair Cities · Rain court", "chaos.dress heights_fire 18 green");
        page.Button("Still Current · Sluice", "chaos.dress still_current_fire 18 green");
        page.Button("Long Caravan · Wind Road", "chaos.dress long_caravan_fire 18 green");
        page.Under("Winter Porte residents");
        page.Button("Customs quay · All twelve", "chaos.dress winter_porte saved green");
        page.Button("Harbour office and packet", "chaos.dress winter_porte saved first");
        page.Button("Baths and silk market", "chaos.dress winter_porte saved second");
        page.Button("Coffee house and shipping", "chaos.dress winter_porte saved third");
        page.Button("Straits Guard · Deep water", "chaos.dress deep-water saved green");
        page.Button("Straits Guard · Ice road", "chaos.dress ice-road saved green");
        page.Button("Straits Guard · Imperial wine", "chaos.dress imperial-wine saved green");
        page.Button("Straits Guard · Frozen crossing", "chaos.dress ice-road saved ice");
        page.Button("Leave the harbour study", "chaos.home seeded");
        page.Under("Soundings · River folk");
        page.Button("Pilots and visitors · Recipes", "chaos.landing first");
        page.Button("Customs shift · Recipes", "chaos.landing second");
        page.Button("Botanist · Mist", "chaos.tide colonial mist 18 lida");
        page.Button("Botanist · Lagoon", "chaos.tide colonial lagoon 18 lida");
        page.Button("Botanist · Dusk", "chaos.tide colonial dusk 18 lida");
        page.Button("Customs steps · River folk", "chaos.tide colonial mixed 18 first");
        page.Button("Walking the quay", "chaos.tide colonial lagoon 18 anja-walk");
        page.Button("River Survey Corps", "chaos.tide survey_corps mixed 18 green");
        page.Under("Porcelain Folk");
        page.Button("Station and visitors · Recipes", "chaos.platform first");
        page.Button("Railway shift · Recipes", "chaos.platform second");
        page.Button("Lida’s first face · Ticket window", "chaos.caller");
        page.Button("At the station · Human", "chaos.dress utilitarian 18 lida");
        page.Button("Station mistress · Ivory", "chaos.porcelain utilitarian ivory 18 lida");
        page.Button("Station mistress · Celadon", "chaos.porcelain utilitarian celadon 18 lida");
        page.Button("Station mistress · Ink", "chaos.porcelain utilitarian ink 18 lida");
        page.Button("Station mistress · Honey", "chaos.porcelain utilitarian honey 18 lida");
        page.Button("Railway Cut · Four glazes", "chaos.porcelain utilitarian mixed 18 first");
        page.Button("All twelve · Porcelain", "chaos.porcelain utilitarian mixed 18 green");
        page.Button("Telegrapher · Walk", "chaos.porcelain utilitarian mixed 18 anja-walk");
        page.Button("Railway Garrison · Midnight", "chaos.porcelain midnight mixed 18 green");
        page.Under("Railway Cut residents");
        page.Button("Station yard · All twelve", "chaos.dress utilitarian saved green");
        page.Button("Station and engineering", "chaos.dress utilitarian saved first");
        page.Button("Lodgings and train crew", "chaos.dress utilitarian saved second");
        page.Button("Directors and freight", "chaos.dress utilitarian saved third");
        page.Button("Garrison · Midnight", "chaos.dress midnight saved green");
        page.Button("Garrison · Madder", "chaos.dress madder saved green");
        page.Button("Garrison · Fir", "chaos.dress fir saved green");
        page.Under("Orchard Cross residents");
        page.Button("Wardrobe · All twelve", "chaos.cast saved green");
        page.Button("Wardrobe · Post and survey", "chaos.cast saved first");
        page.Button("Wardrobe · School and ink", "chaos.cast saved second");
        page.Button("Wardrobe · Market and trade", "chaos.cast saved third");
        page.Button("Wardrobe · Another cast", "chaos.cast 31 green");
        page.Button("Marta · Herbalist’s stillroom", "chaos.orchard marta home");
        page.Button("Marta · Portrait", "chaos.orchard marta portrait");
        page.Button("Marta · Daylight", "chaos.orchard marta path");
        page.Button("Marta · Walk", "chaos.orchard marta walk");
        page.Button("Pavel · Potter’s croft", "chaos.orchard pavel home");
        page.Button("Pavel · Portrait", "chaos.orchard pavel portrait");
        page.Button("Pavel · Daylight", "chaos.orchard pavel path");
        page.Button("Pavel · Walk", "chaos.orchard pavel walk");
        page.Button("All three on the green", "chaos.orchard all green");
        page.Button("Next eye paint", "chaos.eyes next");
        page.Button("Recipe eyes", "chaos.eyes recipe");
        page.Button("End resident study", "chaos.ivar off");
        page.Under("Mapmaker study");
        page.Button("By the hearth", "chaos.ivar cottage");
        page.Button("Conversation distance", "chaos.ivar portrait");
        page.Button("Survey table", "chaos.ivar survey");
        page.Button("Daylight", "chaos.ivar path");
        page.Button("Brush paint", "chaos.ivar paint");
        page.Button("Room light", "chaos.ivar room");
        page.Button("Full crunch", "chaos.ivar crunch");
        page.Button("End resident study", "chaos.ivar off");
        page.Under("The Winter Porte");
        page.Button("Ferry season", "chaos.porte summer");
        page.Button("Ice road", "chaos.porte winter");
        page.Button("Return to the seeded cottage", "chaos.home seeded");
        page.Under("Town blocks");
        page.Button("Market · Wharf Street", "chaos.market 7 winter_porte wharf false");
        page.Button("Market · Elbow", "chaos.market 19 winter_porte elbow false");
        page.Button("Market · High Steps", "chaos.market 30 winter_porte steps true");
        page.Button("Winter Porte · seed 7", "chaos.town 7");
        page.Button("Winter Porte · seed 19", "chaos.town 19");
        page.Button("Terraces · seed 30", "chaos.town.plan 30 winter_porte 3 true auto 0");
    });

    [DebugCommand("chaos.foliage", Description = "Compare the painted pair with Dagger grass and hybrid trees.")]
    public string CompareFoliage(bool painted)
    {
        country!.SetGrassMode(painted ? ChaosGrassMode.Painted : ChaosGrassMode.DaggerFlora, flying ? flyEyes : player.Feet);
        country.SetTreeMode(painted ? ChaosTreeMode.Painted : ChaosTreeMode.HybridSprites);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.inspect", Description = "Read-only snapshot of place, convoy, position, rings, origin, and streaming.")]
    public string Inspect()
    {
        if (world!.Travel.IsActive)
        {
            Vector3 at = world.PlayerValleyWorldFeet();
            string weatherAt = country!.WeatherSystem.KindNameAt(at.X, at.Z, world.Clock.Now);
            return FormattableString.Invariant(
                $"place=\"{world.CurrentPlaceSummary}\" travel={world.Travel.Phase} metres={world.Travel.Metres!.Value:0.#}/{world.Travel.Course!.Value.Road.Length:0.#} ")
                + FormattableString.Invariant(
                $"convoy=\"{world.ConvoyLine}\" seed={country.Land.Seed} pos=({at.X:0.0},{at.Y:0.0},{at.Z:0.0}) clock={world.Clock.Now:0.###} weather={weatherAt}");
        }
        ChaosCountryReadout r = country!.Readout(flying ? flyEyes : player.Feet);
        return FormattableString.Invariant(
            $"place=\"{world!.CurrentPlaceSummary}\" convoy=\"{world.ConvoyLine}\" seed={r.Seed} pos=({r.WorldX:0.0},{r.WorldY:0.0},{r.WorldZ:0.0}) origin=({r.OriginX},{r.OriginZ}) rebases={r.OriginRebases} ")
            + FormattableString.Invariant(
            $"near={r.Near.EngineChunks}ch/{r.Near.SolidVoxels}v mid={r.Mid.EngineChunks}ch/{r.Mid.SolidVoxels}v far={r.Far.EngineChunks}ch/{r.Far.SolidVoxels}v ")
            + FormattableString.Invariant(
            $"edits={r.RecordedEdits} grass={r.GrassMode} trees={r.TreeMode}:{r.TreesCommitted}({r.TreesTilesCommitted}t) weather={r.Weather} gfx={(r.MaxGraphics ? "max" : "classic")} post={r.PostEnabled} flying={flying} grounded={player.Grounded} groundReady={!world.WaitsForCubeGround} streamMs={r.LastStreamMs:0.0} fillMs={r.InitialFillMs:0.0}");
    }

    [DebugCommand("chaos.weather", Description = "Sets land weather at once: fine, mist, rain, or storm (aliases: golden, noon, misty, clear).")]
    public string SetWeather(string name)
    {
        RustyWorlds.Weather.WeatherKind? parsed = ChaosWeather.ParseKind(name);
        if (parsed is null) return $"Unknown weather '{name}'. Use: fine, mist, rain, storm.";
        country!.SetWeather(parsed, flying ? flyEyes : player.Feet);
        notice = $"Weather: {parsed.Name}";
        hudDirty = true;
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.forecast", Description = "Reports current land weather and upcoming weather fronts over your position.")]
    public string ForecastWeather()
    {
        Vector3 at = CurrentPlayerValleyWorldFeet();
        return country!.WeatherSystem.DescribeForecast(at.X, at.Z, country.Clock.Now);
    }

    [DebugCommand("chaos.storm", Description = "Calls a storm front upwind over the horizon aimed at your position (arrives in arrivesInSeconds).")]
    public string CallStorm(double arrivesInSeconds = 1800)
    {
        Vector3 at = CurrentPlayerValleyWorldFeet();
        RustyWorlds.Weather.Front front = country!.WeatherSystem.CallApproachingStorm(at.X, at.Z, country.Clock.Now, arrivesInSeconds);
        if (!world!.Travel.IsActive)
            country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country.Clock.Now, country.Clock.Pace, 0, forceRefresh: true, underRoofNow: world.IsUnderRoof);
        notice = $"Storm {front.Id} building on the horizon (arrives in ~{arrivesInSeconds / 60:0} min).";
        hudDirty = true;
        PublishUi();
        return country.WeatherSystem.DescribeForecast(at.X, at.Z, country.Clock.Now);
    }

    [DebugCommand("chaos.push", Description = "Starts or stops pushing the nearest incoming rain/storm front north away from the valley.")]
    public string PushStorm()
    {
        Vector3 at = CurrentPlayerValleyWorldFeet();
        string msg = country!.WeatherSystem.TogglePush(at.X, at.Z, country.Clock.Now, new Vector2(0, -14_000));
        if (!world!.Travel.IsActive)
            country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country.Clock.Now, country.Clock.Pace, 0, forceRefresh: true, underRoofNow: world.IsUnderRoof);
        notice = msg;
        hudDirty = true;
        PublishUi();
        return msg;
    }

    [DebugCommand("chaos.tracks", Description = "Inspects surviving wheel tracks on the ground (showing rain-washed visibility).")]
    public string InspectTracks()
    {
        IReadOnlyList<TrackReading> tracks = country!.WeatherSystem.InspectTracks(country.Clock.Now);
        if (tracks.Count == 0) return "No wheel tracks remain.";
        return string.Join("; ", tracks.Select(t => FormattableString.Invariant(
            $"{t.Trace.What} ({t.Remaining * 100:0}% visible, rain since {(t.RainSinceMm ?? 0):0.1} mm)")));
    }

    [DebugCommand("chaos.graphics", Description = "Toggles graphics preset: max (RT, volumetrics, GI, ocean, reflections) or classic.")]
    public string SetGraphics(string preset)
    {
        bool max;
        if (preset.Equals("max", StringComparison.OrdinalIgnoreCase) || preset.Equals("11", StringComparison.OrdinalIgnoreCase)) max = true;
        else if (preset.Equals("classic", StringComparison.OrdinalIgnoreCase) || preset.Equals("crisp", StringComparison.OrdinalIgnoreCase)) max = false;
        else return $"Unknown graphics preset '{preset}'. Use: max or classic.";
        country!.SetMaxGraphics(max, flying ? flyEyes : player.Feet);
        notice = max ? "Graphics: MAX (RT, Volumetrics, GI, Ocean, Reflections)" : "Graphics: Classic crisp";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.post", Description = "Toggles custom filmic atmosphere post-process image effect (true/false).")]
    public string SetPost(bool on)
    {
        country!.SetPostEnabled(on);
        notice = $"Post-process grade: {(on ? "ON" : "OFF")}";
        hudDirty = true;
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.probes", Description = "Toggles CPU-baked indirect light probe volume (off by default to avoid draw hitches over dense small-cube geometry; prefer RT GI under DLSS).")]
    public string SetProbes(bool on)
    {
        country!.SetProbesEnabled(on, flying ? flyEyes : player.Feet);
        notice = $"Baked indirect light probes: {(on ? "ON" : "OFF")}";
        hudDirty = true;
        PublishUi();
        return $"probes={country.ProbesEnabled}";
    }

    [DebugCommand("chaos.grass", Description = "Switches grass mode: none, voxels, cube-flora, dagger-flora or painted.")]
    public string SetGrass(string name)
    {
        ChaosGrassMode? parsed = name.ToLowerInvariant() switch
        {
            "none" or "off" => ChaosGrassMode.None,
            "voxels" or "voxel" or "cubes" => ChaosGrassMode.Voxels,
            "cube-flora" or "cubeflora" or "fake-cubes" => ChaosGrassMode.CubeFlora,
            "dagger-flora" or "daggerflora" or "dagger" => ChaosGrassMode.DaggerFlora,
            "painted" => ChaosGrassMode.Painted,
            _ => null,
        };
        if (parsed is null) return $"Unknown grass mode '{name}'. Use: none, voxels, cube-flora, dagger-flora, painted.";
        country!.SetGrassMode(parsed.Value, flying ? flyEyes : player.Feet);
        notice = $"Grass mode: {parsed.Value}";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.trees", Description = "Switches tree mode: cubes, hybrid or painted.")]
    public string SetTrees(string name)
    {
        ChaosTreeMode? parsed = name.ToLowerInvariant() switch
        {
            "cubes" or "cube" or "voxels" => ChaosTreeMode.Cubes,
            "hybrid" or "sprites" or "hybrid-sprites" or "hybridsprites" => ChaosTreeMode.HybridSprites,
            "painted" => ChaosTreeMode.Painted,
            _ => null,
        };
        if (parsed is null) return $"Unknown tree mode '{name}'. Use: cubes, hybrid or painted.";
        country!.SetTreeMode(parsed.Value);
        notice = $"Tree mode: {parsed.Value} (cube mesh {country.TreeCubeMeshMs:0} ms, hybrid mesh {country.TreeHybridMeshMs:0} ms, avg {country.TreeHybridAvgTris} tris)";
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.sun", Description = "Overrides sun direction (azimuthDeg 0=N/90=E/180=S/270=W, elevationDeg; negative resets default).")]
    public string SetSun(float azimuthDegrees, float elevationDegrees)
    {
        if (elevationDegrees < 0f)
        {
            country!.Atmosphere.SetSunDirectionOverride(null);
            return "Sun reset to default.";
        }
        float az = azimuthDegrees * MathF.PI / 180f;
        float el = Math.Clamp(elevationDegrees, 2f, 88f) * MathF.PI / 180f;
        float cosEl = MathF.Cos(el);
        Vector3 dir = Vector3.Normalize(new Vector3(MathF.Sin(az) * cosEl, MathF.Sin(el), -MathF.Cos(az) * cosEl));
        country!.Atmosphere.SetSunDirectionOverride(dir);
        return FormattableString.Invariant($"Sun set to az={azimuthDegrees:0.#} deg, el={elevationDegrees:0.#} deg ({dir.X:0.00},{dir.Y:0.00},{dir.Z:0.00})");
    }

    [DebugCommand("chaos.relief", Description = "Compare near surface relief off/on without rebuilding or editing any cubes.")]
    public string ShowSurfaceRelief(bool on)
    {
        var settings = engine.RendererSettings.Read().Requested;
        engine.RendererSettings.Set(settings with { SurfaceRelief = on });
        return $"surfaceRelief={on} {InspectCottage()}";
    }

    [DebugCommand("chaos.gun", Description = "Shows or hides the first-person weapon viewmodel (true/false).")]
    public string SetGunVisible(bool visible)
    {
        hideViewmodel = !visible;
        return $"gunVisible={!hideViewmodel}";
    }

    [DebugCommand("chaos.ivar", Description = "Mapmaker study. Choose cottage, portrait, survey, path, paint, room, crunch or off.")]
    public string StudyMapmaker(string choice) => StudyOrchard("ivar", choice);

    [DebugCommand("chaos.mantles", Description = "Watch the pass on seed 7. Choose lone, ridge, grass, dune, steppe, close, relay, line, sill, reed, fold, crew, tongs, crook, smother, den, below, fern, approach or off.")]
    public string StudyMantles(string view)
    {
        if (view == "off")
        {
            mantles?.Dispose();
            mantles = null;
            return "High Mantles off";
        }
        if (view is not ("lone" or "ridge" or "grass" or "dune" or "steppe" or "close" or "relay" or "line" or "sill" or "reed" or "fold"
            or "crew" or "tongs" or "crook" or "smother" or "den" or "below" or "approach" or "fern"))
            return "Choose lone, ridge, grass, dune, steppe, close, relay, line, sill, reed, fold, crew, tongs, crook, smother, den, below, fern, approach or off";
        if (world is null || country is null) return "Enter the valley first.";
        if (world.Travel.IsActive) return "Step down from road travel before visiting the pass.";
        ClearOrchardStudy();
        LeaveParty();
        var (x, z, distance, pitch) = HighMantles.Setting(view);
        SetView(x, z - distance, 1.67f, 180, pitch);
        mantles = new(engine, country, view);
        string company = view switch
        {
            "tongs" or "smother" or "crook" => "1 defender",
            "crew" => "3 defenders",
            "below" or "approach" or "fern" or "den" => "2 watchers and 1 defender",
            _ => mantles.Count == 1 ? "1 watcher" : "3 watchers"
        };
        return $"High Mantles · {view} · {company} · lead {mantles.Lead}";
    }

    [DebugCommand("chaos.dens", Description = "List placed living dens on this seed with live household state. Pass 'json' for structured studio-tooling output.")]
    public string ListDens(string format = "")
    {
        if (country is null || world is null) return "Enter the valley first.";
        Chaos.Dens.DenInspectionSnapshot[] snapshots = country.Land.Dens.InspectAll(country.Land);
        Chaos.Dens.DenHouseholdSnapshot[] households = world.Dens.SnapshotAll(world.Clock.Now);
        if (string.Equals(format.Trim(), "json", StringComparison.OrdinalIgnoreCase))
        {
            var combined = snapshots.Select((d, i) => new { Den = d, Household = i < households.Length ? households[i] : null }).ToArray();
            return System.Text.Json.JsonSerializer.Serialize(combined, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, IncludeFields = true });
        }
        if (snapshots.Length == 0)
        {
            string reports = string.Join("; ", country.Land.Dens.Reports.Select(r => $"{r.KindId}: {r.Outcome} ({r.Note})"));
            return string.IsNullOrEmpty(reports) ? "No dens placed on this seed." : $"No dens placed · {reports}";
        }
        return string.Join("\n", snapshots.Select((d, i) =>
        {
            string hh = i < households.Length
                ? $" · state={households[i].State} · draught={households[i].Draught} · watch={households[i].WatchingCount}/{households[i].Posts.Length} · cistern={households[i].CisternLevel:P0} · smoke={households[i].SmokeLevel:F2} · lowerInformed={households[i].LowerPartyInformed}"
                : "";
            return $"[{i + 1}] {d.Id} ({d.Name}, {d.PlacementTier}) · mouth=({d.MouthWorld.X:F1},{d.MouthWorld.Y:F1},{d.MouthWorld.Z:F1}) · road={d.NearestRoadDistance:F0}m · vents={d.OpenAirVents}/{d.AirVentCount} · edits={d.RecordedVoxelEditsInBounds}{hh}";
        }));
    }

    [DebugCommand("chaos.den.state", Description = "Inspect full household, posts, air draught, cistern, messengers, and threat memory of one den.")]
    public string DenState(string which = "1")
    {
        if (world is null) return "Enter the valley first.";
        Chaos.Dens.DenHouseholdState? hh = world.Dens.FindByIndexOrId(which);
        if (hh is null) return $"Unknown den '{which}'.";
        Chaos.Dens.DenHouseholdSnapshot snap = hh.Snapshot(world.Clock.Now);
        string posts = string.Join(", ", snap.Posts.Select(p => $"#{p.Index}:{p.Role}={(p.OccupiedBy is null ? "empty" : "watch")}{(p.Obstructed ? "(obstructed)" : "")}[fan={p.SignalOpening:F2}]"));
        string defs = string.Join(", ", snap.Members.Where(m => !m.IsWatcher).Select(m => $"{m.Role}:{m.Combat?.Phase.ToString() ?? m.Assignment.ToString()}({m.Combat?.Health:F1}/{m.Combat?.MaxHealth:F1})"));
        return $"{snap.DenId} · state={snap.State} · draught={snap.Draught} · smoke={snap.SmokeLevel:F2} · cistern={snap.CisternLevel:P0} · lowerInformed={snap.LowerPartyInformed} · alive={snap.AliveMembers} · posts=[{posts}] · defenders=[{defs}] · messengers={snap.ActiveMessengers.Length} · threats={snap.Threats.Length} · passed={snap.Counters.PassagesAllowed} warned={snap.Counters.WarningsIssued} heeded={snap.Counters.WarningsHeeded} broken={snap.Counters.RelayBrokenCount} msgSent={snap.Counters.MessengersDispatched} sorties={snap.Counters.SortiesQueued} landed={snap.Counters.StrikesLanded} interrupted={snap.Counters.StrikesInterrupted} quenched={snap.Counters.FiresQuenched} lost={snap.Counters.DefendersLost}";
    }

    [DebugCommand("chaos.den.hit", Description = "Deal damage to a living den member to test stagger/interruption/retreat: chaos.den.hit [1|id] [tongs|crook|smother|memberId] [damage].")]
    public string DenHit(string which = "1", string member = "tongs", double damage = 2.0)
    {
        if (world is null) return "Enter the valley first.";
        Chaos.Dens.DenHouseholdState? hh = world.Dens.FindByIndexOrId(which);
        if (hh is null) return $"Unknown den '{which}'.";
        return hh.TryDamageByRoleOrId(member, damage, world.Clock.Now)
            ? $"{hh.Den.Id} hit {member} for {damage:F1} -> {DenState(which)}"
            : $"No active member matching '{member}' in {hh.Den.Id}.";
    }

    [DebugCommand("chaos.den.smoke", Description = "Inject or clear smoke at a living den: chaos.den.smoke [1|id] [0.8|off].")]
    public string DenSmoke(string which = "1", string level = "0.8")
    {
        if (world is null) return "Enter the valley first.";
        Chaos.Dens.DenHouseholdState? hh = world.Dens.FindByIndexOrId(which);
        if (hh is null) return $"Unknown den '{which}'.";
        if (string.Equals(level.Trim(), "off", StringComparison.OrdinalIgnoreCase))
        {
            hh.SetSmokeOverride(null);
            return $"{hh.Den.Id} smoke override cleared";
        }
        if (!double.TryParse(level, System.Globalization.CultureInfo.InvariantCulture, out double val))
            return "Specify a numeric smoke level (e.g. 0.8) or 'off'.";
        hh.SetSmokeOverride(val);
        hh.SetDraughtOverride(Chaos.Dens.DenDraughtDirection.Inward);
        return $"{hh.Den.Id} smoke={val:F2} (draught forced Inward)";
    }

    [DebugCommand("chaos.den.draught", Description = "Force or reset paired air-mouth draught: chaos.den.draught [1|id] [inward|outward|auto].")]
    public string DenDraught(string which = "1", string mode = "inward")
    {
        if (world is null) return "Enter the valley first.";
        Chaos.Dens.DenHouseholdState? hh = world.Dens.FindByIndexOrId(which);
        if (hh is null) return $"Unknown den '{which}'.";
        string m = mode.Trim().ToLowerInvariant();
        if (m == "auto") { hh.SetDraughtOverride(null); return $"{hh.Den.Id} draught=auto"; }
        if (m == "inward") { hh.SetDraughtOverride(Chaos.Dens.DenDraughtDirection.Inward); return $"{hh.Den.Id} draught=Inward"; }
        if (m == "outward") { hh.SetDraughtOverride(Chaos.Dens.DenDraughtDirection.Outward); return $"{hh.Den.Id} draught=Outward"; }
        return "Choose inward, outward, or auto.";
    }

    [DebugCommand("chaos.den.obstruct", Description = "Toggle sight obstruction on a den watch post: chaos.den.obstruct [1|id] [postIndex] [on|off].")]
    public string DenObstruct(string which = "1", int postIndex = 1, string onOff = "on")
    {
        if (world is null) return "Enter the valley first.";
        Chaos.Dens.DenHouseholdState? hh = world.Dens.FindByIndexOrId(which);
        if (hh is null) return $"Unknown den '{which}'.";
        bool obstructed = !string.Equals(onOff.Trim(), "off", StringComparison.OrdinalIgnoreCase);
        return hh.SetPostObstructed(postIndex, obstructed)
            ? $"{hh.Den.Id} post #{postIndex} obstructed={obstructed}"
            : $"Post index {postIndex} out of range.";
    }

    [DebugCommand("chaos.den.divert", Description = "Reassign a watch post member: chaos.den.divert [1|id] [postIndex] [cistern|clear|watch|lost].")]
    public string DenDivert(string which = "1", int postIndex = 1, string duty = "cistern")
    {
        if (world is null) return "Enter the valley first.";
        Chaos.Dens.DenHouseholdState? hh = world.Dens.FindByIndexOrId(which);
        if (hh is null) return $"Unknown den '{which}'.";
        Chaos.Dens.DenMemberAssignment? assign = duty.Trim().ToLowerInvariant() switch
        {
            "cistern" => Chaos.Dens.DenMemberAssignment.TendingCistern,
            "clear" => Chaos.Dens.DenMemberAssignment.ClearingOpening,
            "watch" => Chaos.Dens.DenMemberAssignment.WatchingPerch,
            "lost" => Chaos.Dens.DenMemberAssignment.Lost,
            _ => null,
        };
        if (assign is not Chaos.Dens.DenMemberAssignment a) return "Choose cistern, clear, watch, or lost.";
        return hh.SetPostMemberAssignment(postIndex, a)
            ? $"{hh.Den.Id} post #{postIndex} -> {a}"
            : $"No member owns post #{postIndex}.";
    }

    [DebugCommand("chaos.den", Description = "Jump to a living den landmark: chaos.den [1|id] [mouth|chamber|ridge|vent].")]
    public string VisitDen(string which = "1", string spot = "mouth")
    {
        if (world is null || country is null) return "Enter the valley first.";
        if (world.Travel.IsActive) return "Step down from road travel before visiting a den.";
        var all = country.Land.Dens.All;
        if (all.Count == 0) return "No living dens placed on this seed.";

        Chaos.Dens.ChaosDen? den = int.TryParse(which, out int ordinal) && ordinal >= 1 && ordinal <= all.Count
            ? all[ordinal - 1]
            : country.Land.Dens.FindById(which);
        if (den is null) return $"Unknown den '{which}'. Choose 1..{all.Count} or {string.Join(", ", all.Select(d => d.Id))}.";

        ClearOrchardStudy();
        LeaveParty();

        string where = string.IsNullOrWhiteSpace(spot) ? "mouth" : spot.Trim().ToLowerInvariant();
        Vector3 dest;
        float yawDeg;
        float pitchDeg;
        switch (where)
        {
            case "chamber":
                // Stand just inside the chamber throat entry looking into the vaulted nursery, cistern, and defenders.
                dest = den.ChamberPoint - new Vector3((float)den.ForwardX, 0f, (float)den.ForwardZ) * 2.2f;
                yawDeg = MathF.Atan2((float)den.ForwardX, (float)den.ForwardZ) * (180f / MathF.PI);
                pitchDeg = -4f;
                break;
            case "ridge":
                // Stand just behind Perch 0 along the rocky brow looking out past the ridge watchers over the approach.
                dest = (den.Perches.Length > 0 ? den.Perches[0].WorldFoot : den.MouthPoint + new Vector3(0, 4.5f, 0))
                    + new Vector3((float)den.ForwardX, 0f, (float)den.ForwardZ) * 2.6f;
                yawDeg = den.FacingOutwardYaw * (180f / MathF.PI);
                pitchDeg = -8f;
                break;
            case "vent":
                dest = den.AirVents.Length > 0 ? den.AirVents[0].SurfaceMouthWorld + new Vector3(1.2f, 0, 0) : den.ChamberPoint + new Vector3(0, 6f, 0);
                yawDeg = den.FacingOutwardYaw * (180f / MathF.PI);
                pitchDeg = -25f;
                break;
            default:
                where = "mouth";
                dest = den.ApproachPoint;
                yawDeg = MathF.Atan2((float)den.ForwardX, (float)den.ForwardZ) * (180f / MathF.PI);
                pitchDeg = 4f;
                break;
        }

        // Convert world direction yaw (atan2(x, z)) to SetView yaw convention (0 looks along -Z, +90 looks along +X).
        float viewYaw = MathF.Atan2(MathF.Sin(yawDeg * (MathF.PI / 180f)), -MathF.Cos(yawDeg * (MathF.PI / 180f))) * (180f / MathF.PI);
        if (where is "chamber" or "ridge")
        {
            // Place feet near the requested elevation (cave floor for chamber; upper brow rock for ridge instead of snapping down into the cave below).
            if (!world.IsOnValley)
            {
                world.LoadedGround.LeaveApart(world.Roster);
                world.LoadedGround.SetIndoors(false);
            }
            country.JumpToWorld(dest.X, dest.Z, ShiftLocalViewer);
            double floorY = country.NearRing.RoomFrom(dest.X, dest.Y - 0.5, dest.Z, tuning.Radius, tuning.Height);
            Vector3 feet = country.LocalFromWorld(dest.X, floorY, dest.Z);
            flying = false;
            player.Place(feet, viewYaw, onFloor: true);
            if (MathF.Abs(pitchDeg) > 0.01f) player.LookBy(0, pitchDeg);
            world.SyncCubeGroundAfterJump(country, feet, player.Looks.YawRadians);
            player.Publish(0);
            PublishUi();
        }
        else
        {
            SetView(dest.X, dest.Z, 1.67f, viewYaw, pitchDeg);
        }
        return $"Den · {den.Id} ({den.Tier}) · {where} · ({dest.X:F1}, {dest.Y:F1}, {dest.Z:F1})";
    }

    private void ClearOrchardStudy()
    {
        mantles?.Dispose();
        mantles = null;
        foreach (var sitter in orchard) sitter.Dispose();
        orchard.Clear();
        orchardFacts = [];
        fittingLibrary?.Dispose();
        fittingLibrary = null;
        wardrobe = null;
    }

    [DebugCommand("chaos.eyes", Description = "Compare eye paint on the current Orchard Cross fit. Choose next, recipe, a swatch name or a cast seed.")]
    public string StudyEyes(string choice)
    {
        if (wardrobe == null || orchard.Count == 0) return "Start with chaos.orchard marta portrait";
        if (orchard.All(s => s.Skeletal)) return "The second shift has no eyes to paint.";
        var swatches = wardrobe.Eyes.Keys.Order(StringComparer.Ordinal).ToArray();
        bool cast = ulong.TryParse(choice, out ulong seed);
        if (!cast && choice is not ("next" or "recipe") && !wardrobe.Eyes.ContainsKey(choice))
            return $"Choose next, recipe, a seed or {string.Join(", ", swatches)}";
        foreach (var sitter in orchard)
        {
            if (sitter.Skeletal) continue;
            string paint = choice switch
            {
                "recipe" => sitter.RecipeEyes,
                "next" => swatches[(Array.IndexOf(swatches, sitter.EyePaint) + 1) % swatches.Length],
                _ => cast ? wardrobe.PickEyes(seed, sitter.Id) : choice
            };
            sitter.Select(sitter.FinishName, paint);
        }
        return string.Join(" · ", orchard.Select(s => $"{s.Name} {s.EyePaint}"));
    }

    [DebugCommand("chaos.cast", Description = "Wardrobe. Seed or saved, then green, first, second, third or a name (lida, lida-home, lida-walk, lida-path).")]
    public string StudyCast(string seed, string view) => StudyDress("rural", seed, view);

    [DebugCommand("chaos.shift", Description = "Second shift. Try fitter portrait, stoker home, sapper walk, inspector path, pair green or all green/floor/glass.")]
    public string StudyShift(string job, string view)
    {
        var roster = OrchardCast.Load(engine);
        var town = roster.Sets["necromancers"] with { Label = "Second shift" };
        var crew = roster.SecondShift(engine);
        if (job == "pair" && view == "green")
        {
            var living = roster.Dress(18, wardrobe ?? ResidentWardrobe.Load(engine), town);
            crew = [living.Single(p => p.Name == "nels"), crew.Single(p => p.Name == "fitter")];
        }
        else if (job != "all")
        {
            var person = crew.FirstOrDefault(p => p.Name == job);
            if (person == null || view is not ("portrait" or "home" or "walk" or "path"))
                return "Use fitter, stoker, inspector or sapper with portrait, home, walk or path.";
            crew = [person];
        }
        else if (view is not ("green" or "floor" or "glass")) return "Use all green, all floor or all glass.";
        return VisitOrchard(crew[0].Name, view, roster, crew, town);
    }

    [DebugCommand("chaos.reserve", Description = "Sixth Regiment. Try mains enlisted, limewash officers, blackout officers-salute, saved enlisted-march, mains private or mains captain-walk.")]
    public string StudyReserve(string issue, string view)
    {
        var roster = OrchardCast.Load(engine);
        var town = roster.Sets["works_reserve"] with { Label = "Sixth Regiment" };
        if (issue == "saved") issue = town.Livery!;
        if (!town.Liveries!.Contains(issue)) return "Choose saved or " + string.Join(", ", town.Liveries!);
        var request = view.Split('-', 2);
        string name = request[0];
        var soldiers = roster.Reserve(engine, issue);
        var row = soldiers.Where(p => name == "all" || p.Rank == name || p.Name == name).ToArray();
        if (row.Length == 0) return "Choose enlisted, officers, all or " + string.Join(", ", soldiers.Select(p => p.Name));
        string pose = request.Length > 1 ? request[1] : row.Length > 1 ? "green" : "portrait";
        if (row.Length > 1 && pose is not ("green" or "salute" or "march")) return "Use a lineup, -salute or -march";
        if (row.Length == 1 && pose is not ("home" or "portrait" or "walk" or "path" or "salute"))
            return "Choose a single uniform with -home, -portrait, -walk, -path or -salute";
        return VisitOrchard(row[0].Name, pose, roster, row, town);
    }

    [DebugCommand("chaos.dress", Description = "Wardrobe set or livery, cast seed or saved, then a cast view. Try chaos.dress winter_porte 18 first or chaos.dress ice-road 18 ice.")]
    public string StudyDress(string set, string seed, string view)
        => FitCast(set, seed, view, null);

    [DebugCommand("chaos.caller", Description = "Lida and her first face at the Railway Cut ticket window. Clear with chaos.ivar off.")]
    public string StudyCaller()
    {
        // The earlier plate was taken from Lida on cast 18. Ignore pinned
        // swaps in this vignette without writing to the saved cast.
        var roster = OrchardCast.Load(engine) with { Edits = [] };
        var town = roster.Sets["utilitarian"] with { Edits = [] };
        var lida = roster.Dress(18, wardrobe ?? ResidentWardrobe.Load(engine), town, "ivory").Single(p => p.Name == "lida");
        return VisitOrchard(lida.Name, "caller", roster, [lida], town);
    }

    [DebugCommand("chaos.platform", Description = "Railway Cut population recipes. Try first, second or green.")]
    public string StudyPlatform(string view) => StudyResidents("railway-cut", view);

    [DebugCommand("chaos.landing", Description = "Survey Strand population recipes. Try first, second or green.")]
    public string StudyLanding(string view) => StudyResidents("survey-strand", view);

    [DebugCommand("chaos.circuit", Description = "Wind Road population recipes. Try first, second or green.")]
    public string StudyCircuit(string view) => StudyResidents("wind-road", view);

    private string StudyResidents(string placeId, string view)
    {
        if (view is not ("first" or "second" or "green")) return "Choose first, second or green";
        var roster = OrchardCast.Load(engine);
        var place = ChaosPeopleCatalog.LoadPlace(engine, placeId);
        var residents = PlacePeopleGenerator.Generate(ChaosPeopleCatalog.Load(engine, roster).Catalog, place);
        var cast = residents.Skip(view == "second" ? 4 : 0).Take(view == "green" ? 8 : 4)
            .Select(ChaosPeopleCatalog.Fit).ToArray();
        if (cast.Length == 0) return "No residents on this part of the platform";
        string result = VisitOrchard(cast[0].Name, "green", roster, cast, roster.Sets[place.People]);
        return result + "\n" + string.Join("\n", cast.Select(p => p.Description));
    }

    [DebugCommand("chaos.porcelain", Description = "Wardrobe, glaze, seed and view. Try chaos.porcelain utilitarian mixed 18 first or chaos.porcelain midnight ivory 18 green.")]
    public string StudyPorcelain(string set, string glaze, string seed, string view)
        => FitCast(set, seed, view, glaze);

    [DebugCommand("chaos.tide", Description = "River fitting. Try chaos.tide colonial mist 18 lida, lagoon, dusk or mixed.")]
    public string StudyTide(string set, string tide, string seed, string view)
        => FitCast(set, seed, view, null, tide);

    [DebugCommand("chaos.horns", Description = "Wind Road fitting. Try chaos.horns long_caravan mixed 18 first, swift, bow or plume.")]
    public string StudyHorns(string set, string horns, string seed, string view)
        => FitCast(set, seed, view, null, horns: horns);

    [DebugCommand("chaos.cobbler", Description = "Shoes, nails and fitting. Try chaos.cobbler festival horn oskar-boots or caravan hook mara-hand.")]
    public string StudyCobbler(string shoes, string nails, string view)
    {
        if (shoes is not ("festival" or "caravan" or "lancer")) return "Choose festival, caravan or lancer";
        if (nails is not ("horn" or "hook" or "filed")) return "Choose horn, hook or filed";
        return FitCast("long_caravan", "18", view, null, horns: "mixed", shoes: shoes, nails: nails);
    }

    [DebugCommand("chaos.trace", Description = "A trace of a working. Try chaos.trace celestial stars 18 ida, eclipse, wanderer, mixed or plain.")]
    public string StudyTrace(string set, string working, string seed, string view)
        => FitCast(set, seed, view, null, working: working);

    private string FitCast(string set, string seed, string view, string? glaze, string? tide = null,
        string? horns = null, string? shoes = null, string nails = "horn", string? working = null)
    {
        var roster = OrchardCast.Load(engine);
        if (glaze is not (null or "mixed") && !roster.Porcelain.ContainsKey(glaze))
            return "Choose mixed or " + string.Join(", ", roster.Porcelain.Keys);
        var town = roster.Fitting(set);
        if (town == null && set != "rural")
        {
            var unit = roster.Sets.Values.FirstOrDefault(s => s.Liveries?.Contains(set) == true);
            if (unit == null)
                return "Choose rural or " + string.Join(", ", roster.Fittings.Keys.Concat(roster.Sets.Keys).Concat(roster.Sets.Values.SelectMany(s => s.Liveries ?? [])));
            town = unit with { Livery = set };
        }
        uint number = roster.Seed;
        if (seed != "saved" && !uint.TryParse(seed, out number)) return "Choose saved or a cast seed";
        var cast = roster.Dress(number, wardrobe ?? ResidentWardrobe.Load(engine), town, glaze);
        if (working != null)
        {
            if (working is not ("mixed" or "plain") && !roster.Workings.ContainsKey(working))
                return "Choose plain, mixed, stars, eclipse or wanderer";
            for (int i = 0; i < cast.Length; i++)
            {
                var look = cast[i];
                string? trace = working switch
                {
                    "plain" => null,
                    "mixed" => roster.Workings.FirstOrDefault(w => w.Value.Contains(look.Name)).Key,
                    _ => working
                };
                cast[i] = look with { Working = trace };
            }
        }
        if (tide != null)
        {
            if (tide != "mixed" && !roster.Soundings.ContainsKey(tide)) return "Choose mixed, mist, lagoon or dusk";
            for (int i = 0; i < cast.Length; i++)
            {
                var look = cast[i];
                string? paint = tide == "mixed"
                    ? roster.Soundings.FirstOrDefault(k => k.Value.Faces.Contains(look.Face)).Key : tide;
                cast[i] = look with { Tide = paint };
            }
        }
        if (horns != null)
        {
            bool tall = !view.EndsWith("-short", StringComparison.Ordinal);
            if (!tall) view = view[..^6];
            else if (view.EndsWith("-tall", StringComparison.Ordinal)) view = view[..^5];
            if (horns != "mixed" && !roster.Horns.ContainsKey(horns)) return "Choose mixed, swift, bow or plume";
            for (int i = 0; i < cast.Length; i++)
            {
                var look = cast[i];
                var coat = roster.Fleeces.FirstOrDefault(k => k.Value.Faces.Contains(look.Face)).Key;
                var crest = horns == "mixed" ? roster.Horns.FirstOrDefault(k => k.Value.Contains(look.Face)).Key : horns;
                // Keep the human whisker pins for the ordinary cast. The long muzzle carries its own fleece.
                if (coat != null && crest != null)
                    cast[i] = look with { Fleece = coat, Horns = crest, Beard = "none", TallNeck = tall,
                        Shoes = shoes ?? roster.Cuts[look.Cut].Shoes, Nails = nails };
            }
        }
        if (view == "ice" && town?.District == "winter_porte")
        {
            if (world!.Travel.IsActive) return "Step down from road travel before visiting the crossing.";
            if (country!.Cottage?.Harbour is not { Frozen: true })
            {
                string visit = VisitPorte("winter");
                if (country.Cottage?.Harbour is not { Frozen: true }) return visit;
            }
            view = "green";
        }
        // Keep the light, camera and four marks fixed for a change of dress.
        int start = view switch { "first" or "strand" => 0, "second" => 4, "third" => 8, _ => -1 };
        string choice = "green";
        if (start >= cast.Length) return "Use green to see the whole group";
        if (start >= 0) cast = cast.Skip(start).Take(4).ToArray();
        else if (view != "green")
        {
            string[] request = view.Split('-', 2);
            choice = request.Length == 1 ? "portrait" : request[1];
            var person = cast.FirstOrDefault(p => p.Name == request[0]);
            if (person != null && working != null && choice == "read" && person.Kit is "f" or "m")
            {
                person = person with { Reading = true };
                choice = "portrait";
            }
            if (person?.Horns != null && choice == "listen")
            {
                person = person with { Listening = true };
                choice = "portrait";
            }
            bool detail = (person?.Horns != null && choice is "boots" or "hand" or "side" or "stride")
                || (working != null && choice == "hand");
            if (person == null || !detail && choice is not ("home" or "portrait" or "walk" or "path"))
                return "Choose green or " + string.Join(", ", cast.Select(p => p.Name));
            cast = [person];
        }
        string result = VisitOrchard(cast[0].Name, choice, roster, cast, town, view == "strand" ? "colonial" : null);
        return $"Cast {number} · {result}\n" + string.Join("\n", cast.Select(person => person.Description));
    }

    [DebugCommand("chaos.fit", Description = "Inspect a saved resident with a build and beard. Use keep for either. Example: chaos.fit oskar m-broad swept portrait")]
    public string FitResident(string name, string build, string beard, string view)
    {
        var roster = OrchardCast.Load(engine);
        var look = roster.Dress(roster.Seed, wardrobe ?? ResidentWardrobe.Load(engine)).FirstOrDefault(p => p.Name == name);
        if (look == null || view is not ("portrait" or "home" or "path" or "walk"))
            return "Choose a resident, build, beard and portrait, home, path or walk";
        var options = roster.Frames[look.Female ? "f" : "m"].Builds;
        if (build != "keep" && !options.Any(b => b.Key == build))
            return "Choose keep or " + string.Join(", ", options.Select(b => b.Key));
        if (beard != "keep" && (look.Female ? beard != "none" : !roster.Grooming.ContainsKey(beard)))
            return look.Female ? "Choose keep or none" : "Choose keep or " + string.Join(", ", roster.Grooming.Keys);
        var trial = look with { Build = build == "keep" ? look.Build : build, Beard = beard == "keep" ? look.Beard : beard };
        return VisitOrchard(name, view, roster, [trial]) + "\n" + trial.Description;
    }

    [DebugCommand("chaos.hat", Description = "Try a hat on a saved wearer, or none. Example: chaos.hat mara poke portrait")]
    public string FitHat(string name, string hat, string view)
    {
        var roster = OrchardCast.Load(engine);
        var look = roster.Dress(roster.Seed, wardrobe ?? ResidentWardrobe.Load(engine)).FirstOrDefault(p => p.Name == name);
        if (look == null || view is not ("portrait" or "home" or "path" or "walk"))
            return "Choose a resident, hat and portrait, home, path or walk";
        var frame = roster.Faces[look.Face].Frame;
        if (hat != "none" && roster.Hats.GetValueOrDefault(hat)?.Frame != frame)
            return "Choose none or " + string.Join(", ", roster.Hats.Where(x => x.Value.Frame == frame).Select(x => x.Key));
        var trial = look with { Hat = hat };
        return VisitOrchard(name, view, roster, [trial]) + "\n" + trial.Description;
    }

    [DebugCommand("chaos.orchard", Description = "Orchard Cross fitting. Choose marta, pavel or ivar and home, portrait, path or walk. Use all green for the group.")]
    public string StudyOrchard(string resident, string choice) => VisitOrchard(resident, choice);

    private string VisitOrchard(string resident, string choice, OrchardCast? roster = null, OrchardLook[]? cast = null,
        TownDress? dress = null, string? backdrop = null)
    {
        if (choice == "off")
        {
            ClearOrchardStudy();
            return "Orchard study off";
        }
        if (choice is "paint" or "room" or "crunch")
        {
            if (orchard.Count == 0) return "Start with chaos.ivar cottage or chaos.orchard marta home";
            foreach (var sitter in orchard) sitter.Select(choice);
            return $"{StudyName()} · {choice}";
        }
        bool group = resident == "all" && choice == "green";
        bool single = resident is "ivar" or "marta" or "pavel" && choice is "home" or "portrait" or "path" or "walk";
        bool mapmaker = resident == "ivar" && choice is "cottage" or "survey";
        if (cast == null && !(group || single || mapmaker))
            return "Choose marta, pavel or ivar and home, portrait, path or walk. Use all green for the group.";
        string district = backdrop ?? dress?.District ?? "rural";
        bool railway = district == "utilitarian", port = district == "winter_porte", court = district == "celestial";
        bool works = district == "necromancers", heights = district == "heights", canal = district == "still_current";
        bool caravan = district == "long_caravan", strand = district == "colonial";
        string place = district switch
        {
            "colonial" => "Survey Strand", "long_caravan" => "Wind Road", "still_current" => "Still Current", "heights" => "Painted Heights",
            "necromancers" => "Green Register", "celestial" => "Court of Hours",
            "winter_porte" => "Winter Porte", "utilitarian" => "Railway Cut", _ => "Orchard Cross"
        };
        // The ferry quarter has its own coastal site, separate from the inland list.
        if (country == null || (!port && !country.Land.TownSites.Any(s => s.Set == district))) return $"No {place} on this seed";
        if (world!.Travel.IsActive) return $"Step down from road travel before visiting {place}.";
        // A seasonal harbour preview occupies the same site as the valley
        // town. Use its own customs house and its own ground while it is up.
        var harbour = port ? country.Cottage?.Harbour : null;
        if (!port && country.Cottage?.Harbour != null)
        {
            // The seasonal harbour replaces the cottage and hides the other
            // towns. Restore the usual clearing before visiting an inland set.
            LeaveParty();
            country.StopStudy();
        }
        if (harbour == null && (country.ValleyTown.Site.Set != district || party != null || !world.IsOnValley))
            GoTo(port ? "porte-quay" : district);
        var town = country.ValleyTown;
        if (harbour == null) town.FillNow(country.OriginX, country.OriginZ);
        bool outside = choice is "boots" or "hand" or "side" or "stride" or "walk" or "path" or "green" or "march" or "salute";
        bool regiment = cast?[0].Rank != null;
        string house = district switch
        {
            "colonial" when outside => "portico",
            "colonial" when dress?.Livery != null => "gallery",
            "colonial" => resident switch
            {
                "lida" or "anja" or "petra" => "bungalow",
                "oskar" or "silas" or "nels" or "linus" => "gallery",
                _ => "portico"
            },
            "long_caravan" when outside || dress?.Livery != null => "council",
            "long_caravan" => resident switch
            {
                "lida" or "petra" or "rosa" => "silkyard",
                "anja" or "ida" or "mara" => "sailmill",
                "nels" or "finn" or "linus" => "wheelwright",
                _ => "council"
            },
            "still_current" when outside || dress?.Livery != null => "cistern",
            "still_current" => resident switch
            {
                "oskar" or "ida" or "silas" => "post",
                "nels" or "mara" or "linus" => "cistern",
                "anja" or "rosa" => "silk",
                _ => "teahouse"
            },
            "heights" when outside => "dyeworks",
            "heights" when dress?.Livery != null => "signal",
            "heights" => resident switch
            {
                "oskar" or "ida" or "bela" => "cacao",
                "nels" or "mara" => "raincourt",
                "silas" or "petra" or "linus" => "signal",
                _ => "dyeworks"
            },
            "necromancers" => "pumphall", "celestial" => "astrolabe",
            "winter_porte" => "customs", "utilitarian" => "station",
            _ when outside => "mapmaker",
            _ when resident == "marta" => "stillroom",
            _ when resident == "pavel" => "kiln",
            _ => choice == "survey" ? "fieldoffice" : "mapmaker"
        };
        var home = harbour == null ? town.Blueprint?.Houses.FirstOrDefault(h => h.Plan.Id == house) : null;
        if (home == null && harbour == null) return $"No matching house in {place}";
        var room = home != null ? town.Site.Origin + home.RoomOrigin :
            new Vector3((float)country.Cottage!.WorldX, (float)country.Cottage.FloorY, (float)country.Cottage.WorldZ);
        Vector3 Point(int x, int z) => room +
            Vector3.Transform(new Vector3(x, 2, z) * ChaosCottage.VoxelSize, home?.Hall.Turn ?? Quaternion.Identity);
        var ferry = country.Land.WinterPorte;
        Vector3 Quay(float x, float z) => new((float)ferry.AnchorX + x, (float)ferry.QuayFloor, (float)ferry.AnchorZ + z);
        bool frozen = harbour is { Frozen: true } && choice == "green";
        // Keep the line beyond both the flags and the freight sledge's turn.
        Vector3 Ice(float x, float z) => Quay(x, z) + Vector3.UnitY * (PorteLanding.Ice * ChaosCottage.VoxelSize);
        var (feet, camera) = choice switch
        {
            // Clear the steps and the shadow of the deep veranda.
            "green" when strand && cast?.Length > 4 => (Point(-2, -128), Point(-2, -234)),
            "green" when strand => (Point(-2, -128), Point(-2, -175)),
            "path" when strand => (Point(-2, -128), Point(8, -169)),
            "walk" when strand => (Point(-2, -128), Point(-2, -176)),
            "home" when strand && house == "gallery" => (Point(-10, 4), Point(7, -25)),
            "portrait" when strand && house == "gallery" => (Point(-10, 4), Point(-4, -8)),
            "home" when strand => (Point(-5, -1), Point(5, -31)),
            "portrait" when strand => (Point(-5, -1), Point(1, -14)),
            // Keep behind the two road lamps, with the full standard
            // above the right shoulder. Leave the route table clear.
            "boots" or "hand" or "side" => (Point(-2, -90), Point(-2, -135)),
            "green" when caravan && cast?.Length > 4 => (Point(-2, -90), Point(-2, -199)),
            "green" when caravan => (Point(-2, -90), Point(-2, -135)),
            "home" when caravan && house == "council" => (Point(2, -8), Point(-25, -30)),
            "portrait" when caravan && house == "council" => (Point(2, -8), Point(-3, -22)),
            "home" when caravan => (Point(1, 4), Point(-16, -25)),
            "portrait" when caravan => (Point(1, 4), Point(-7, -10)),
            // Keep the letter visible above the sorting hatch. At the
            // tea house, frame the jacket in the open round doorway.
            "home" when canal && house == "post" => (Point(-8, -7), Point(15, -28)),
            "portrait" when canal && house == "post" => (Point(-8, -7), Point(1, -16)),
            "home" when canal && house == "teahouse" => (Point(4, -3), Point(-2, -32)),
            "portrait" when canal && house == "teahouse" => (Point(4, -3), Point(1, -16)),
            "home" when canal => (Point(-11, 9), Point(1, -21)),
            "portrait" when canal => (Point(-11, 9), Point(-6, -3)),
            // Face the open sample hall. Inside each trade use the aisle
            // beside its counter so the hands and the sash stay in view.
            "home" when heights && house == "dyeworks" => (Point(7, -7), Point(-16, -27)),
            "portrait" when heights && house == "dyeworks" => (Point(7, -7), Point(-3, -15)),
            "home" when heights && house == "raincourt" => (Point(-11, 4), Point(-2, -26)),
            "portrait" when heights && house == "raincourt" => (Point(-11, 4), Point(-7, -8)),
            "home" when heights => (Point(-12, 9), Point(1, -20)),
            "portrait" when heights => (Point(-12, 9), Point(-7, -3)),
            "march" when regiment => (Point(30, -95), Point(67, -157)),
            "green" or "salute" when regiment && cast!.Length > 4 => (Point(37, -91), Point(37, -160)),
            "salute" when regiment && cast!.Length == 1 => (Point(37, -100), Point(41, -124)),
            "green" or "salute" when regiment => (Point(37, -104), Point(37, -148)),
            "floor" when works => (Point(30, -23), Point(43, -27)),
            "glass" when works => (Point(110, -20), Point(145, -21)),
            // Stay on the service side of the porcelain line, clear of
            // the crank handles and the two operator places at each bay.
            "home" when works => (Point(33, -11), Point(-3, -6)),
            "portrait" when works => (Point(33, -11), Point(19, -8)),
            "green" when works && cast?.Length > 4 => (Point(37, -88), Point(37, -170)),
            "green" when works => (Point(37, -104), Point(37, -147)),
            "walk" when works => (Point(37, -99), Point(37, -143)),
            "path" when works => (Point(37, -100), Point(47, -137)),
            // Stand in the aisle between the chart table and the divan.
            // Outside, keep the whole line in front of the first pair of lamps.
            "home" when court => (Point(-6, 6), Point(5, -27)),
            "portrait" when court => (Point(-6, 6), Point(1, -6)),
            "green" when court && cast?.Length > 4 => (Point(-2, -111), Point(-2, -217)),
            "green" when court => (Point(-2, -111), Point(-2, -154)),
            // The full cast needs more distance than the space between two wayposts.
            "green" when frozen && cast?.Length > 4 => (Ice(-9, -35.5f), Ice(-10.6f, -41.93f)),
            "green" when frozen => (Ice(-.125f, -35.5f), Ice(-.125f, -38.1875f)),
            // Keep the observer on the level apron before the boarding stairs.
            "green" when port && cast?.Length > 4 => (Quay(0, -4.75f), Quay(0, -9.1875f)),
            "green" when harbour != null => (Quay(0, -5.75f), Quay(0, -8.4375f)),
            "green" when port => (Quay(-7, -5.75f), Quay(-7, -8.4375f)),
            "walk" when port => (Quay(-7, -5.75f), Quay(-7, -8.5f)),
            "path" when port => (Quay(-7, -5.75f), Quay(-6.375f, -8.0625f)),
            "home" when port => (Point(-14, 4), Point(-10, -25)),
            "portrait" when port => (Point(-9, 0), Point(-4, -13)),
            // Face down the platform with the works behind the line.
            // Looking squarely west puts the evening glare across the eyes.
            "green" when railway && cast?.Length > 4 => (Point(25, -130), Point(-50, -205)),
            "green" when railway => (Point(25, -103), Point(-5, -133)),
            "green" when cast?.Length > 4 => (Point(-2, -82), Point(-2, -188)),
            "green" when cast != null => (Point(-2, -82), Point(-2, -125)),
            "caller" => (Point(11, -2), Point(16, -15)),
            "portrait" when railway => (Point(-6, -6), Point(3, -16)),
            "home" when railway => (Point(-8, -2), Point(7, -28)),
            "portrait" when cast != null => (Point(-21, 9), Point(-12, -1)),
            "survey" => (Point(-20, 46), Point(-1, 5)),
            "path" => (Point(-2, -82), Point(8, -119)),
            "green" or "walk" => (Point(-2, -82), Point(-2, -126)),
            _ when resident == "marta" => (Point(-22, 1), choice == "portrait" ? Point(-10, 6) : Point(6, 20)),
            _ when resident == "pavel" => (Point(25, -3), choice == "portrait" ? Point(14, -7) : Point(-6, -20)),
            "portrait" => (Point(-21, 9), Point(-15, 0)),
            _ => (Point(-21, 9), Point(-2, -23))
        };
        // Look between the two faces at the ticket counter.
        Vector3 target = choice == "caller" ? Point(16, 2) : feet;
        float yaw = MathF.Atan2(target.X - camera.X, camera.Z - target.Z) * 180 / MathF.PI;
        float pitch = choice switch
        {
            "march" => -8,
            "caller" => -16,
            "salute" when cast!.Length == 1 => -10,
            "green" or "salute" when regiment && cast!.Length > 4 => -8,
            "salute" => -13,
            "glass" => -17, "floor" => -13,
            "green" when cast?.Length > 4 => works ? 1 : -6,
            // The viewer still stands on the floor. Aim at the fitted eyes
            // so the shortest and tallest portraits share a framing.
            "portrait" when cast != null => -6 + .66f * (cast[0].Height - 171),
            "portrait" => resident switch { "marta" => -18, "pavel" => -10, _ => -5 },
            "survey" => -8, "walk" or "green" => -14, "path" => -19,
            _ => resident == "ivar" ? -10 : -18
        };
        if (harbour != null)
        {
            // CottageParty owns the seasonal pier, ice and floor obstacles.
            if (party == null) VisitParty();
            PlaceAtLanding(camera.X, camera.Y, camera.Z, yaw, pitch);
        }
        // Look over the crossbar at the east window.
        else SetView(camera.X, camera.Z, choice == "glass" ? 2.14f : 1.67f, yaw, pitch);
        if (cast != null || orchard.Count != (group ? 3 : 1) || (!group && orchard[0].Name != resident)) ClearOrchardStudy();
        int Bay(int i) => works && choice is "glass" or "floor" ? (i == 0 ? 1 : i == 1 ? 0 : i) : -1;
        if (orchard.Count == 0)
        {
            wardrobe ??= ResidentWardrobe.Load(engine);
            fittingLibrary = new OrchardLibrary(engine);
            void Seat(string name) => orchard.Add(new OrchardSitter(engine, fittingLibrary, name, wardrobe.Fits[name]));
            if (cast != null && roster != null)
            {
                for (int i = 0; i < cast.Length; i++)
                {
                    int seat = cast[i].Skeletal ? -1 : Array.FindIndex(roster.People, p => p.Id == cast[i].Name);
                    orchard.Add(new OrchardSitter(engine, fittingLibrary, roster, cast[i],
                        seat < 0 ? roster.People.Length + i : seat, Bay(i)));
                }
            }
            else if (group)
            {
                Seat("marta");
                Seat("ivar");
                Seat("pavel");
            }
            else Seat(resident);
        }
        for (int i = 0; i < orchard.Count; i++)
        {
            Vector3 at = group ? Point(-2 + (i - 1) * 16, i == 1 ? -81 : -84) : feet;
            Vector3 facing = camera;
            if (Bay(i) >= 0)
            {
                int x = ShiftMotion.BayX(home!.Plan, Bay(i)) - 3;
                at = Point(x, -20);
                facing = Point(x, -50);
            }
            else if (cast?.Length > 1)
            {
                var toward = Vector3.Normalize(camera - feet);
                var across = Vector3.Cross(toward, Vector3.UnitY);
                at += ((cast.Length - 1 - 2 * i) * 7 * across - (i % 3 - 1) * 3 * toward) * ChaosCottage.VoxelSize;
            }
            Vector3 walk = default;
            if (choice == "march")
            {
                int file = i % 4;
                int z = -95 - (i / 4) * 17;
                at = Point(24 - file * 19, z);
                walk = Point(96 - file * 19, z) - at;
            }
            else if (choice is "walk" or "stride")
            {
                int pathZ = strand ? -128 : -82;
                at = port ? Quay(-9.25f, -5.75f) : works ? Point(1, -99) : Point(-38, pathZ);
                walk = (port ? Quay(-4.75f, -5.75f) : works ? Point(73, -99) : Point(34, pathZ)) - at;
            }
            if (outside && harbour == null)
            {
                // The walking surface is the top of the town paving. RoomFrom
                // alone finds the voxel ground a course below it.
                var site = town.Site;
                at.Y = site.RowFloors[(int)((at.Z - site.Origin.Z) / site.Side)];
            }
            orchard[i].Place(choice, at, facing, Point(-40, 8) + Vector3.UnitY * .58f,
                Point(-24, 36 + (home?.Plan ?? country.Cottage!.Plan).Rear) + Vector3.UnitY * 1.5f, walk);
            if (choice is "boots" or "hand" or "side" or "stride")
            {
                // Compare at the same low angle without turning the wearer
                // to face the lens or moving the camera underground.
                var look = cast![0];
                var aim = choice switch
                {
                    "hand" => new Vector3(look.Female ? -.35f : -.33f, look.Female ? .73f : .775f, -.045f),
                    "stride" => walk * .50f / look.Scale + Vector3.UnitY * .25f,
                    _ => new Vector3(0, .13f, -.07f)
                };
                var delta = choice switch
                {
                    "hand" => new Vector3(-.27f, .03f, -.08f),
                    "side" => new Vector3(-.49f, .11f, -.19f),
                    "stride" => new Vector3(.08f, .07f, -1.04f),
                    _ => new Vector3(-.15f, .18f, -.47f)
                };
                camera = at + (aim + delta) * look.Scale;
                yaw = MathF.Atan2(-delta.X, delta.Z) * 180 / MathF.PI;
                SetView(camera.X, camera.Z, 2.1f, yaw, -MathF.Asin(delta.Y / delta.Length()) * 180 / MathF.PI);
                flyEyes = country.LocalFromWorld(camera.X, camera.Y, camera.Z);
                player.PublishAt(flyEyes, 0);
            }
            if (choice == "caller")
            {
                // The counter is 16 courses above the floor, between the bell and the fare card.
                orchard[i].PlaceCaller(Point(21, 5) + Vector3.UnitY, Point(21, -8) + Vector3.UnitY);
            }
        }
        return $"{StudyName()} · {choice} · {orchard[0].FinishName} · feet {feet} · camera {camera} · yaw {yaw}";

        string StudyName() => orchard.Count > 1 ? dress?.Label ?? "Orchard Cross" : orchard[0].Name switch
        {
            "marta" => "Marta", "pavel" => "Pavel", "ivar" => "Ivar", _ => orchard[0].Name
        };
    }

    [DebugCommand("chaos.view", Description = "Places the viewer at world (x, z), heightAboveGround metres up, looking at (yaw, pitch) degrees.")]
    public string SetView(double worldX, double worldZ, float heightAboveGround, float yawDegrees, float pitchDegrees)
    {
        if (world!.Travel.IsActive) return "Step down from road travel before using chaos.view.";
        if (BlockWalk == null) LeaveParty();
        if (!world!.IsOnValley)
        {
            world.LoadedGround.LeaveApart(world.Roster);
            world.LoadedGround.SetIndoors(false);
        }
        Vector3 feet = country!.JumpToWorld(worldX, worldZ, ShiftLocalViewer);
        flying = heightAboveGround > 2.0f;
        if (!flying)
        {
            var site = country.ValleyTown.Site;
            double x = worldX - site.Origin.X, z = worldZ - site.Origin.Z;
            if (!country.ValleyTown.Suppressed && x >= 0 && x < site.Width && z >= 0 && z < site.Depth)
                feet.Y = site.RowFloors[(int)(z / site.Side)];
            feet.Y = (float)country.NearRing.RoomFrom(worldX, feet.Y, worldZ, tuning.Radius, tuning.Height);
        }
        player.Place(feet, yawDegrees, onFloor: !flying);
        if (MathF.Abs(pitchDegrees) > 0.01f) player.LookBy(0, pitchDegrees);
        flyEyes = new Vector3(feet.X, feet.Y + heightAboveGround, feet.Z);
        world.SyncCubeGroundAfterJump(country, flying ? flyEyes : feet, player.Looks.YawRadians);
        if (flying) player.PublishAt(flyEyes, 0);
        else player.Publish(0);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.goto", Description = "Jumps to a named country site (see chaos.districts, redgate, northbank, millford, stonebridge, ashvale, highwatch, porte, porte-road, porte-quay, range, impacts, powder, penetration, customs-door, coast, cottage, party, latch, reload, carbine, sword, pickaxe, sledgehammer, bomb, flint-pistol, flint-rifle, fists, spell, hands).")]
    public string GoTo(string siteName)
    {
        if (world!.Travel.IsActive) return "Step down from road travel before using chaos.goto.";
        if (siteName.Equals("porte-road", StringComparison.OrdinalIgnoreCase))
        {
            var road = world!.Layout.PorteRoad;
            double atMetres = Math.Max(0, road.Length - 240.0);
            var spot = road.At(atMetres);
            var ahead = road.At(Math.Min(road.Length, atMetres + 16.0));
            float yaw = MathF.Atan2(ahead.Feet.X - spot.Feet.X, -(ahead.Feet.Z - spot.Feet.Z)) * (180f / MathF.PI);
            JumpToSite(country!.Land.PorteSite with { Name = "Winter Porte road", X = spot.Feet.X, Z = spot.Feet.Z, Elevation = spot.Feet.Y }, yaw);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("customs-door", StringComparison.OrdinalIgnoreCase))
        {
            // Use the actual district, including its current door and damage.
            GoTo("porte-quay");
            var town = country!.ValleyTown;
            town.FillNow(country.OriginX, country.OriginZ);
            var house = town.Blueprint?.Houses.FirstOrDefault(h => h.Plan.Id == "customs");
            if (house == null) return "The customs house is missing from this quay.";
            Vector3 hinge = town.Site.Origin - new Vector3(country.OriginX, 0, country.OriginZ) + house.Hinge;
            Vector3 At(float x, float y, float z) => hinge + Vector3.Transform(new Vector3(x, y, z), house.Hall.Turn);
            player.Place(At(.6f, -3 * ChaosCottage.VoxelSize, -2.35f), 180, onFloor: true);
            player.LookAt(At(.6f, 1.29f, -.05f));
            world.SyncCubeGroundAfterJump(country, player.Feet, player.Looks.YawRadians);
            flyEyes = player.Eyes;
            player.Publish(0);
            notice = "Winter Porte customs house · Live fire damages this building";
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("porte-quay", StringComparison.OrdinalIgnoreCase))
        {
            ChaosPorteSite p = country!.Land.WinterPorte;
            JumpToSite(country.Land.PorteSite with { Name = "Winter Porte quay", X = p.AnchorX, Z = p.AnchorZ - 2.0, Elevation = p.QuayFloor }, 180f);
            Vector3 quayFeet = country.LocalFromWorld(p.AnchorX, p.QuayFloor, p.AnchorZ - 2.0);
            player.Place(quayFeet, 180f, onFloor: true);
            flyEyes = player.Eyes;
            world!.SyncCubeGroundAfterJump(country, quayFeet, player.Looks.YawRadians);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("porte", StringComparison.OrdinalIgnoreCase)
            || siteName.Equals("winter-porte", StringComparison.OrdinalIgnoreCase)
            || siteName.Equals("winter porte", StringComparison.OrdinalIgnoreCase))
        {
            JumpToSite(country!.Land.PorteSite, yawDegrees: 0f);
            PublishUi();
            return Inspect();
        }
        if (siteName.ToLowerInvariant() is "impacts" or "powder" or "penetration")
        {
            bool melee = siteName.Equals("impacts", StringComparison.OrdinalIgnoreCase);
            bool door = siteName.Equals("penetration", StringComparison.OrdinalIgnoreCase);
            var cargo = world!.Cargo;
            Vector3 target = door ? cargo.DepotTarget : cargo.Target;
            Vector3 at = door ? cargo.DepotStand : melee ? cargo.StandingPoint : cargo.ShootingPoint;
            JumpToSite(world.Land.Northbank with { X = at.X, Z = at.Z });
            world.ResetWharf(melee, door);
            player.LookAt(country!.LocalFromWorld(target.X, target.Y, target.Z));
            hudDirty = true;
            return Inspect();
        }
        if (siteName.Equals("range", StringComparison.OrdinalIgnoreCase))
        {
            JumpToSite(world!.Range.FiringPoint, yawDegrees: 90f);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("cannon", StringComparison.OrdinalIgnoreCase)
            || siteName.Equals("cannons", StringComparison.OrdinalIgnoreCase)
            || siteName.Equals("battery", StringComparison.OrdinalIgnoreCase))
        {
            Vector3 bat = world!.Cannons.RangeBatteryWorld;
            ChaosSite spot = world.Range.FiringPoint with { Id = "cannon", Name = "Range Artillery Battery", X = bat.X - 3.2, Z = bat.Z, Elevation = bat.Y };
            JumpToSite(spot, yawDegrees: 90f);
            world.Cannons.Step(0f, player.Feet, country!.OriginX, country.OriginZ, country);
            world.Kegs.Step(0f, player.Feet, country.OriginX, country.OriginZ, country);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("kegs", StringComparison.OrdinalIgnoreCase)
            || siteName.Equals("barn", StringComparison.OrdinalIgnoreCase)
            || siteName.Equals("fire", StringComparison.OrdinalIgnoreCase))
        {
            Vector3 start = world!.Kegs.RangeChainStartWorld;
            LeaveParty();
            country!.StartSupplyBarn(world.Range.FiringWorld);
            Vector3 barn = country.RangeBarnWorld;
            double sx = start.X - 5.5;
            double sz = start.Z + 1.8;
            double sy = ChaosVoxelPitch.Snap(country!.Land.StandHeightAt(sx, sz), ChaosVoxelPitch.Medium);
            float yaw = MathF.Atan2(barn.X - (float)sx, -(barn.Z - (float)sz)) * (180f / MathF.PI);
            ChaosSite spot = world.Range.FiringPoint with { Id = "kegs", Name = "Range Keg Chain & Supply Barn", X = sx, Z = sz, Elevation = sy };
            JumpToSite(spot, yawDegrees: yaw, visitingStudy: true);
            world.Cannons.Step(0f, player.Feet, country.OriginX, country.OriginZ, country);
            world.Kegs.Step(0f, player.Feet, country.OriginX, country.OriginZ, country);
            PublishUi();
            return Inspect();
        }
        FieldStudy? study = siteName.ToLowerInvariant() switch
        {
            "reload" => FieldStudy.Reload,
            "latch" => FieldStudy.Latch,
            "carbine" => FieldStudy.Carbine,
            "sword" => FieldStudy.Sword,
            "fists" or "unarmed" => FieldStudy.Fists,
            "spell" => FieldStudy.Spell,
            "hands" => FieldStudy.Hands,
            "pickaxe" => FieldStudy.Pickaxe,
            "sledgehammer" or "sledge" => FieldStudy.Sledgehammer,
            "bomb" or "grenade" => FieldStudy.Bomb,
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
            JumpToSite(country!.CoastSite, country.CoastYawDegrees);
            PublishUi();
            return Inspect();
        }
        if (siteName.Equals("cottage", StringComparison.OrdinalIgnoreCase))
        {
            JumpToSite(country!.StartCottage().Site, country.CottageYawDegrees, visitingStudy: true);
            PublishUi();
            return Inspect();
        }
        foreach (ChaosSite site in country!.Land.Sites)
        {
            if (site.Id.Equals(siteName, StringComparison.OrdinalIgnoreCase) || site.Name.Equals(siteName, StringComparison.OrdinalIgnoreCase))
            {
                JumpToSite(site, country.Land.TownSites.Any(s => s.Set == site.Id) ? 180 : 0);
                PublishUi();
                return Inspect();
            }
        }
        return $"Unknown site '{siteName}'. Sites: {string.Join(", ", country.Land.Sites.Select(s => s.Name))}, Range, Impacts, Powder, Penetration, Coast, Cottage, Party, Latch, Reload, Carbine, Sword, Pickaxe, Flint-pistol, Flint-rifle, Fists, Spell, Hands.";
    }

    [DebugCommand("chaos.pair", Description = "Place a veranda study beside the reference cottage in the clearing.")]
    public string CompareVeranda(string id)
    {
        var rules = ChaosBuildingLibrary.Default.LoadCottages();
        if (!rules.Homes.ContainsKey(id) || !rules.Plan(id).HasVeranda)
            return "Studies: " + string.Join(", ", rules.Homes.Keys.Where(key => rules.Plan(key).HasVeranda));
        LeaveParty();
        country!.PreviewCottage(rules.Plan(id), CottageComparison.Pair(rules.Plan(rules.Reference)));
        GoTo("cottage");
        return $"comparison={rules.Reference}/{id} {InspectCottage()}";
    }

    [DebugCommand("chaos.town", Description = "Walk the Winter Porte town assembled from saved blocks for this seed.")]
    public string VisitWinterTown(int seed) => VisitBlocks(seed);

    [DebugCommand("chaos.town.plan", Description = "Walk a Studio plan. Seed, set, rows (2 or 3), tiers, centre block (or auto) and turn (0 to 7).")]
    public string VisitBlocks(int seed = 7, string set = "winter_porte", int rows = 3, bool tiers = false, string pin = "", int turn = 0)
        => OpenBlocks(seed, set, rows, tiers, pin, turn, null);

    [DebugCommand("chaos.market", Description = "Walk a market quarter. Seed, style set, outline and terraces.")]
    public string VisitMarket(int seed, string set, string outline, bool tiers)
        => OpenBlocks(seed, set, 3, tiers, "", 0, outline);

    private string OpenBlocks(int seed, string set, int rows, bool tiers, string pin, int turn, string? quarter)
    {
        var lib = ChaosBuildingLibrary.Default;
        var homes = lib.LoadCottages();
        var styles = lib.LoadStyles();
        var inv = StyleInventory.Collect(lib, homes);
        var errors = styles.Check(inv, lib.Palettes);
        if (errors.Count > 0) return $"{errors[0].Where} · {errors[0].Message}";
        var plan = TownSketch.Make(styles, inv, set, seed, rows, tiers, out string problem, pin == "auto" ? null : pin, turn, quarter);
        if (plan == null) return problem;
        var shore = PorteLanding.Find(country!.Land, false);
        LeaveParty();
        var where = shore == null ? country.StartCottage().Site :
            new ChaosSite("block", "Town block", ChaosSiteKind.Outpost, 0, shore.X, shore.Z, shore.Floor, 1);
        // Keep the model quay low by straddling the beach. The old
        // rectangular comparisons keep their original viewpoints.
        float offset = shore == null ? 70 : quarter == null ? -6 : -.55f * plan.Rows * plan.Side;
        var origin = new Vector3((float)where.X - plan.Side * plan.Columns / 2f, (float)where.Elevation,
            (float)where.Z + offset);
        var study = new TownWalk(engine, country, plan, lib, homes, styles, origin);
        var start = study.Entry;
        JumpToSite(where with { X = start.X, Z = start.Z, Elevation = start.Y }, 180);
        BlockWalk = study;
        country.StartTownBlock(study);
        var feet = country.LocalFromWorld(start.X, start.Y, start.Z);
        player.Place(feet, 180, onFloor: true);
        world!.SyncCubeGroundAfterJump(country, feet, player.Looks.YawRadians);
        flyEyes = player.Eyes;
        player.Publish(0);
        study.Present();
        PublishUi();
        return $"town={set} seed={seed} blocks={plan.Town.Shape.Cells.Count} houses={plan.Town.Houses.Count} stairs={plan.Town.Steps.Count} base={study.Base} start={start}";
    }

    [DebugCommand("chaos.districts", Description = "Lists valley town entrances, terrace heights and approach lengths for this world seed.")]
    public string InspectDistricts()
    {
        var land = country!.Land;
        var port = land.WinterPorte;
        var places = new List<string> { $"Seed {land.Seed}" };
        foreach (var site in land.TownSites.Prepend(ChaosTownSite.Harbour(port)))
        {
            bool harbour = site.Set == "winter_porte";
            string id = harbour ? "porte" : site.Set;
            var entry = land.Sites.Single(s => s.Id == id);
            var floors = string.Join(" / ", site.RowFloors.Select(y => FormattableString.Invariant($"{y:0.###}")));
            double metres = harbour ? port.RoadLength : site.Approach?.Length ?? 0;
            var road = metres > 0 ? FormattableString.Invariant($"{metres:0} m approach") : "no road";
            places.Add(FormattableString.Invariant($"chaos.goto {id} · {site.Name} · X {entry.X:0} Z {entry.Z:0} · floors {floors} m · {road}"));
        }
        return string.Join(Environment.NewLine, places);
    }

    [DebugCommand("chaos.porte.town", Description = "Reports Winter Porte's Towns summary, beds, faults, and awake resident count.")]
    public string InspectPorteTown() => world!.Porte.DescribeTown();

    [DebugCommand("chaos.porte.people", Description = "Lists all 20 Winter Porte residents, their role, presence, fate, and current schedule spot.")]
    public string InspectPortePeople() => world!.Porte.DescribeResidents();

    [DebugCommand("chaos.porte.hour", Description = "Advances the single world clock to the given hour (0..24) in due order.")]
    public string AdvanceToHour(double hour)
    {
        if (double.IsNaN(hour) || double.IsInfinity(hour)) return "Specify an hour from 0 to 24.";
        double target = ((hour % 24.0) + 24.0) % 24.0;
        double curHour = (world!.Clock.Now % ChaosPorteDay.DaySeconds) / 3600.0;
        double deltaHours = ((target - curHour) % 24.0 + 24.0) % 24.0;
        if (deltaHours > 1e-4) world.Rest(deltaHours * 3600.0);
        if (world.IsOnValley && country is not null)
            country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, world.Clock.Now, world.Clock.Pace, 0, forceRefresh: true, underRoofNow: world.IsUnderRoof);
        hudDirty = true;
        PublishUi();
        return world.Porte.DescribeTown();
    }

    [DebugCommand("chaos.porte.status", Description = "Reports the nearest valley district, any additional simultaneously active skylines, and coarse/fine streaming status.")]
    public string InspectPorte()
    {
        ChaosPorteSite s = country!.Land.WinterPorte;
        ChaosValleyTownStats st = country.ValleyTown.ReadStats();
        var site = country.ValleyTown.Site;
        string extras = country.ActiveTowns.Count > 1
            ? " active=" + country.ActiveTowns.Count + "[" + string.Join(",", country.ActiveTowns.Select(t => $"{t.Site.Set}:{t.ReadStats().State}")) + "]"
            : "";
        if (site.Set != "winter_porte")
            return FormattableString.Invariant($"state={st.State} set={site.Set} origin={site.Origin} rows={site.Rows} buildings={st.BuildingCount} meshes={st.FineMeshesReady}/{st.TotalMeshes} rooms={country.ValleyTown.Blueprint?.Houses.Count}{extras}");
        return FormattableString.Invariant(
            $"state={st.State} dist={st.DistanceMetres:F1}m meshes={st.CoarseMeshesReady}c/{st.FineMeshesReady}f/{st.TotalMeshes}(pend={st.PendingDeferredMeshes}) inst={st.ActiveInstances} ")
            + FormattableString.Invariant(
            $"blocks={st.BlockCount} buildings={st.BuildingCount} uploadMs={st.LastUploadMs:F2}(peak={st.PeakUploadMs:F2}@{st.PeakUploadKey}) prepMs={st.BackgroundPrepMs:F1} walking={porteWalkIndex >= 0} ")
            + FormattableString.Invariant(
            $"anchor=({s.AnchorX:F0},{s.AnchorZ:F0}) floors=[{s.RowFloors[0]:F2},{s.RowFloors[1]:F2},{s.RowFloors[2]:F2}] road={s.NearestSiteName}({s.RoadLength:F0}m,{s.RoadBridges.Length}br){extras}");
    }

    [DebugCommand("chaos.people.bench", Description = "Spawns 20, 50, or 100 recipe-drawn people along the street ahead (or 'off'/'0'). Usage: chaos.people.bench <count|off> [street|near|far]")]
    public string PeopleBenchCommand(string countArg = "20", string mode = "street")
    {
        if (world is null) return "World not ready.";
        if (countArg.Equals("off", StringComparison.OrdinalIgnoreCase)
            || countArg.Equals("false", StringComparison.OrdinalIgnoreCase)
            || countArg.Equals("clear", StringComparison.OrdinalIgnoreCase)
            || countArg == "0")
        {
            world.ClearPeopleBench();
            return "People street benchmark cleared (0 wearers).";
        }
        if (!int.TryParse(countArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count < 0 || count > 200)
            return "Usage: chaos.people.bench <0..200|off> [street|near|far]";

        string lodMode = mode.Trim().ToLowerInvariant();
        if (lodMode is not ("street" or "near" or "far"))
            return "Mode must be 'street', 'near', or 'far'.";

        ChaosPeopleCatalog catalog = world.EnsurePeopleCatalog();
        ChaosPersonRenderer renderer = world.EnsurePersonRenderer();
        PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
        return world.PeopleBench.Spawn(catalog, porte, renderer, PeopleAnchor(), player.Forward, count, lodMode);
    }

    private Vector3 PeopleAnchor()
    {
        Vector3 local = flying ? flyEyes : player.Feet;
        if (country == null) return local;
        (double wx, double wy, double wz) = country.WorldFromLocal(local);
        return new Vector3((float)wx, (float)wy, (float)wz);
    }

    [DebugCommand("chaos.people.place", Description = "Inspect an actual place recipe here. Try chaos.people.place court-of-hours all drawn or chaos.people.place wind-road road-guest eclipse. Clear with chaos.people.place off all drawn.")]
    public string PeoplePlaceCommand(string place, string id, string working)
    {
        if (world is null) return "World not ready.";
        if (place == "off") return PeopleBenchCommand("off");
        var places = ChaosPeopleCatalog.LoadAllPlaces(engine);
        var spec = places.FirstOrDefault(p => p.Place == place);
        if (spec == null) return "Choose " + string.Join(", ", places.Select(p => p.Place));
        var catalog = world.EnsurePeopleCatalog().Catalog;
        if (working is not ("plain" or "drawn")
            && (catalog.TraitGroups is null || !catalog.TraitGroups.TryGetValue(ChaosTraits.WorkingKey, out TraitGroupSpec? wg) || !wg.Values.Contains(working)))
            return "Choose drawn, plain, stars, eclipse or wanderer";
        var cast = PlacePeopleGenerator.Generate(catalog, spec);
        var shown = cast.Where(p => id == "all" || p.Id == id)
            .Select(p => working == "drawn" ? p : p.WithWorking(working == "plain" ? null : working)).ToArray();
        if (shown.Length == 0) return "Choose all or " + string.Join(", ", cast.Select(p => p.Id));
        world.PeopleBench.Preview(world.EnsurePersonRenderer(), shown, PeopleAnchor(), player.Forward);
        return string.Join("\n", shown.Select(p => $"{p.Id} · {p.Name} · {p.Ancestry} · {p.Working() ?? "plain"} · {p.HeightCm} cm"));
    }

    [DebugCommand("chaos.people.stats", Description = "Reports piece-based person renderer metrics: wearers, near/far split, parts, distinct meshes/textures/materials/appearances, loaded MiB, and first-appear latency.")]
    public string PeopleStatsCommand()
    {
        if (world is null) return "World not ready.";
        return world.PeopleBench.FormatStats(world.EnsurePersonRenderer());
    }

    [DebugCommand("chaos.walk", Description = "Walks along a district's approach road into the town: chaos.walk <porte|heights|celestial|still_current|necromancers|long_caravan|colonial|utilitarian|rural> [startBackMetres] (0 stops).")]
    public string WalkDistrictApproach(string district = "porte", double startBackMetres = 260.0)
    {
        if (startBackMetres <= 0)
        {
            porteWalkPath = null;
            porteWalkIndex = -1;
            return "Stopped district approach walk.";
        }
        string key = district.Trim().ToLowerInvariant();
        if (key is "porte" or "winter_porte" or "winter-porte")
            return WalkPorteApproach(startBackMetres);

        ChaosTownSite? site = country!.Land.TownSites.FirstOrDefault(s =>
            s.Set.Equals(key, StringComparison.OrdinalIgnoreCase)
            || s.Name.Equals(district.Trim(), StringComparison.OrdinalIgnoreCase));
        if (site is null)
            return $"Unknown district '{district}'. Use: porte, {string.Join(", ", country.Land.TownSites.Select(s => s.Set))}.";

        List<Vector3> path = [];
        Vector3 startFeet;
        float yaw;
        if (site.Approach is { Line.Count: >= 2 } road)
        {
            // site.Approach.Line runs from the north entrance (Along=0) outward to the valley road junction.
            double clamped = Math.Min(startBackMetres, road.Length);
            List<RustyWorlds.Land.RoadPoint> inward = [];
            for (int i = road.Line.Count - 1; i >= 0; i--)
                if (road.Line[i].Along <= clamped + 8.0) inward.Add(road.Line[i]);
            if (inward.Count < 2) inward = [road.Line[^1], road.Line[0]];

            startFeet = new Vector3((float)inward[0].X, (float)inward[0].Height, (float)inward[0].Z);
            Vector3 nextFeet = new Vector3((float)inward[1].X, (float)inward[1].Height, (float)inward[1].Z);
            yaw = MathF.Atan2(nextFeet.X - startFeet.X, -(nextFeet.Z - startFeet.Z)) * (180f / MathF.PI);
            for (int i = 1; i < inward.Count; i++)
                path.Add(new Vector3((float)inward[i].X, (float)inward[i].Height, (float)inward[i].Z));
        }
        else
        {
            float entryX = site.Origin.X + site.Width * 0.5f;
            float entryZ = site.Origin.Z - 4f;
            float startZ = entryZ - (float)Math.Min(startBackMetres, 160.0);
            float startY = (float)country.Land.HeightAt(entryX, startZ);
            startFeet = new Vector3(entryX, startY, startZ);
            yaw = 180f;
            for (float z = startZ + 8f; z <= entryZ; z += 8f)
                path.Add(new Vector3(entryX, (float)country.Land.HeightAt(entryX, z), z));
        }

        // Continue into the district's central avenue across its rows.
        float midX = site.Origin.X + site.Width * 0.5f;
        for (int r = 0; r < site.Rows; r++)
            path.Add(new Vector3(midX, site.RowFloors[r], site.Origin.Z + r * site.Side + site.Side * 0.5f));

        JumpToSite(new ChaosSite(site.Set, $"{site.Name} road", ChaosSiteKind.TradeTown, 0, startFeet.X, startFeet.Z, startFeet.Y, 1.0), yaw);
        porteWalkPath = path;
        porteWalkIndex = 0;
        notice = $"Walking {startBackMetres:F0} m into {site.Name}...";
        PublishUi();
        return $"walking district={site.Set} waypoints={path.Count} start=({startFeet.X:F1},{startFeet.Z:F1}) {InspectPorte()}";
    }

    [DebugCommand("chaos.walk.porte", Description = "Walks along the routed ferry road from startBackMetres before the South Gate, through the gate, and down the High Steps to the quay (0 stops).")]
    public string WalkPorteApproach(double startBackMetres = 260.0)
    {
        if (startBackMetres <= 0)
        {
            porteWalkPath = null;
            porteWalkIndex = -1;
            return "Stopped Winter Porte approach walk.";
        }
        var road = world!.Layout.PorteRoad;
        double startAlong = Math.Max(0, road.Length - startBackMetres);
        var startSpot = road.At(startAlong);
        var nextSpot = road.At(Math.Min(road.Length, startAlong + 12.0));
        float yaw = MathF.Atan2(nextSpot.Feet.X - startSpot.Feet.X, -(nextSpot.Feet.Z - startSpot.Feet.Z)) * (180f / MathF.PI);
        JumpToSite(country!.Land.PorteSite with { Name = "Winter Porte road", X = startSpot.Feet.X, Z = startSpot.Feet.Z, Elevation = startSpot.Feet.Y }, yaw);

        List<Vector3> path = [];
        for (double along = startAlong + 8.0; along < road.Length; along += 8.0)
            path.Add(road.At(along).Feet);
        ChaosPorteSite p = country.Land.WinterPorte;
        // Enter through the South Gate, descend upper High Steps, skirt east of the Silk Market pavilion,
        // descend lower High Steps to the waterfront quay, and walk out onto the ferry pier.
        path.Add(p.GateWorld);
        path.Add(new Vector3((float)(p.OriginX + 42.0), p.RowFloors[2], (float)(p.OriginZ + 68.0)));
        path.Add(new Vector3((float)(p.OriginX + 42.0), p.RowFloors[1], (float)(p.OriginZ + 47.0)));
        path.Add(new Vector3((float)(p.OriginX + 46.0), p.RowFloors[1], (float)(p.OriginZ + 47.0)));
        path.Add(new Vector3((float)(p.OriginX + 46.0), p.RowFloors[1], (float)(p.OriginZ + 37.0)));
        path.Add(new Vector3((float)(p.OriginX + 42.0), p.RowFloors[1], (float)(p.OriginZ + 37.0)));
        path.Add(new Vector3((float)(p.OriginX + 42.0), p.RowFloors[0], (float)(p.OriginZ + 18.0)));
        path.Add(new Vector3((float)(p.OriginX + 42.0), p.RowFloors[0], (float)(p.OriginZ + 3.0)));
        path.Add(new Vector3((float)(p.OriginX + 42.0), p.RowFloors[0], (float)(p.OriginZ - 10.0)));
        porteWalkPath = path;
        porteWalkIndex = 0;
        notice = $"Walking {startBackMetres:F0} m along the ferry road into Winter Porte...";
        PublishUi();
        return $"walking waypoints={path.Count} start=({startSpot.Feet.X:F1},{startSpot.Feet.Z:F1}) {InspectPorte()}";
    }

    [DebugCommand("chaos.porte", Description = "Visit the Winter Porte in ferry season (summer) or on the ice road (winter).")]
    public string VisitPorte(string season = "summer")
    {
        if (season is not ("summer" or "winter")) return "Use chaos.porte summer or chaos.porte winter.";
        var rules = ChaosBuildingLibrary.Default.LoadCottages();
        var port = PorteLanding.Find(country!.Land, season == "winter");
        if (port == null) return "No north-facing harbour found in this valley.";
        if (port.Row(rules) is not { } row) return "Restore the four Winter Porte homes in Cottage rules.";
        LeaveParty();
        country.PreviewCottage(rules.Plan("customs"), row);
        VisitStudy(FieldStudy.Latch);
        // The party stands on dry land behind the wharf. Centre the
        // streamed water, terrain and walking grid on the outer landing.
        PlaceAtLanding(port.X - .125, port.Floor + PorteLanding.Ice * ChaosCottage.VoxelSize, port.Z - 37, 180, 6);
        return $"porte={season} entrance=customs {InspectCottage()}";
    }

    private void PlaceAtLanding(double x, double y, double z, float yaw, float pitch)
    {
        country!.JumpToWorld(x, z, ShiftLocalViewer);
        flying = false;
        player.Place(country.LocalFromWorld(x, y, z), yaw, onFloor: true);
        world!.SyncCubeGroundAfterJump(country, player.Feet, player.Looks.YawRadians);
        player.LookBy(0, pitch);
        flyEyes = player.Eyes;
        player.Publish(0);
        PublishUi();
    }

    [DebugCommand("chaos.camp", Description = "Walk in from the wagons to the meeting hall of the Long Caravan.")]
    public string VisitCaravan()
    {
        var rules = ChaosBuildingLibrary.Default.LoadCottages();
        if (ChaosCottage.CaravanCourt(rules, out var hall) is not { } camp || hall == null)
            return "Restore the four Long Caravan homes in Cottage rules to visit Wind Road.";
        LeaveParty();
        country!.PreviewCottage(hall, camp);
        VisitStudy(FieldStudy.Latch);
        // Keep the party portrait group down the road, behind this walk.
        var site = country.CottageSite with { X=country.Cottage!.WorldX-.125, Z=country.Cottage.WorldZ-32 };
        player.Place(country.SpawnFeetAt(site),180,onFloor:true);
        player.LookBy(0, 5);
        flyEyes = player.Eyes;
        player.Publish(0);
        PublishUi();
        return $"camp=wind_road entrance={hall.Id} {InspectCottage()}";
    }

    [DebugCommand("chaos.fort", Description = "Enter the Painted Heights at the foot of the gate stairs. Optional town seed.")]
    public string VisitFort(int seed = 7)
    {
        var rules = ChaosBuildingLibrary.Default.LoadCottages();
        var town = HeightsPlan.Make(rules, seed, out string note);
        if (town is null) return note;
        LeaveParty();
        country!.PreviewCottage(rules.Plan("signal"), town);
        VisitStudy(FieldStudy.Latch);
        var fort = country.Cottage!;
        var start = fort.FortStart - new Vector3(country.OriginX, 0, country.OriginZ);
        player.Place(start, 180, onFloor: true);
        player.LookBy(0, 9);
        flyEyes = player.Eyes;
        player.Publish(0);
        PublishUi();
        return $"{note} start={start} {InspectCottage()}";
    }

    [DebugCommand("chaos.row", Description = "Compare an urban house with the cottage and gallery, or visit a saved street such as high_market or reedbank.")]
    public string CompareQuayHouse(string id)
    {
        var lib = ChaosBuildingLibrary.Default;
        var rules = lib.LoadCottages();
        CottagePlan? study;
        CottageComparison? comparison;
        if (rules.Homes.ContainsKey(id) && rules.Plan(id).IsUrban)
        {
            if (!rules.Homes.ContainsKey("gallery")) return "The double gallery is missing from this catalogue.";
            study = rules.Plan(id);
            comparison = CottageComparison.Row(rules.Plan(rules.Reference), rules.Plan("gallery"), study.EngineWing);
        }
        else
        {
            var styles = lib.LoadStyles();
            comparison = CottageComparison.Frontage(styles, rules, id, out study);
            if (comparison == null || study == null)
                return "Use an urban block ID or one of " + string.Join(", ", rules.Homes.Keys.Where(k => rules.Plan(k).IsUrban));
        }
        LeaveParty();
        country!.PreviewCottage(study, comparison);
        GoTo("cottage");
        return $"row={id} entrance={study.Id} houses={comparison.Neighbours.Length+1} {InspectCottage()}";
    }

    [DebugCommand("chaos.home", Description = "Try a furnished cottage at the clearing. Use list, seeded or a home id.")]
    public string PreviewHome(string id)
    {
        var rules = ChaosBuildingLibrary.Default.LoadCottages();
        if (id != "seeded" && !rules.Homes.ContainsKey(id))
            return $"Homes: {string.Join(", ", rules.Homes.Keys)} or seeded";
        CottagePlan plan = id == "seeded" ? rules.Pick(country!.Land.Seed) : rules.Plan(id);
        LeaveParty();
        country!.PreviewCottage(plan);
        GoTo("cottage");
        return $"home={plan.Id} trade={plan.Household.Trade} {InspectCottage()}";
    }

    [DebugCommand("chaos.studies", Description = "Show the current temporary building or remove it and return to Redgate (status/off).")]
    public string BuildingStudies(string action)
    {
        if (action == "off" && country!.Study != BuildingStudy.Off)
        {
            if (world!.Travel.IsActive) return "Step down from travel before leaving a study.";
            JumpToSite(country.Land.Redgate);
            PublishUi();
        }
        return $"Test buildings: {country!.Study}";
    }

    [DebugCommand("chaos.cottage", Description = "Reports the wilderness cottage world position, chunk count, voxels, and half-cube relief materials.")]
    public string InspectCottage()
    {
        if (country?.Cottage is not { } study) return "cottage=off";
        ChaosCottageReadout c = study.Readout();
        return FormattableString.Invariant(
            $"cottage=({c.WorldX:0.0},{c.FloorY:0.00},{c.WorldZ:0.0}) approach=({country.CottageSite.X:0.0},{country.CottageSite.Z:0.0}) yaw={country.CottageYawDegrees:0} chunks={c.Chunks} voxels={c.SolidVoxels} reliefs={c.ReliefMaterials} buildMs={c.BuildMs:0.0}");
    }

    [DebugCommand("chaos.fly", Description = "Toggles flight (true/false).")]
    public string ToggleFly(bool on)
    {
        SetFlying(on);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.blast", Description = "Blasts the terrain or a playable waterfront building at the crosshair.")]
    public string Blast(float radiusMetres = 1.6f)
    {
        ChaosBlastResult result = BlastAhead(Math.Clamp(radiusMetres, 0.4f, 6.0f));
        PublishUi();
        return FormattableString.Invariant($"hit={result.Hit} removed={result.RemovedVoxels} exposed={result.DeepestExposed}");
    }

    [DebugCommand("chaos.cannon", Description = "Lists all live working voxel cannons and the range target parapet integrity.")]
    public string InspectCannons()
    {
        if (world is null || country is null) return "World not loaded.";
        world.Cannons.SyncDistrictBatteries(country);
        return world.Cannons.DescribeAll();
    }

    [DebugCommand("chaos.cannon.fire", Description = "Lights the fuse on the manned or nearest live voxel cannon.")]
    public string FireNearestCannon()
    {
        if (world is null || country is null) return "World not loaded.";
        world.Cannons.SyncDistrictBatteries(country);
        ChaosCannons.CannonUnit? c = world.Cannons.MannedCannon
            ?? world.Cannons.NearestTo(flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ);
        if (c is null) return "No cannon found.";
        bool lit = world.Cannons.LightFuse(c, world.Player);
        hudDirty = true;
        PublishUi();
        return lit
            ? $"Lit fuse on {c.Id} ({ChaosCannons.AmmoLabel(c.Ammo)})."
            : $"Cannot fire {c.Id} (state={c.State}, dismounted={c.Dismounted}, destroyed={c.Destroyed}).";
    }

    [DebugCommand("chaos.cannon.ammo", Description = "Loads ammo (round, shell, or grape) on the manned or nearest live voxel cannon.")]
    public string SetNearestCannonAmmo(string ammo)
    {
        if (world is null || country is null) return "World not loaded.";
        if (!ChaosCannons.TryParseAmmo(ammo, out CannonAmmoKind parsed))
            return "Specify ammo: round, shell, or grape.";
        world.Cannons.SyncDistrictBatteries(country);
        ChaosCannons.CannonUnit? c = world.Cannons.MannedCannon
            ?? world.Cannons.NearestTo(flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ);
        if (c is null) return "No cannon found.";
        world.Cannons.SetAmmo(c, parsed);
        hudDirty = true;
        PublishUi();
        return $"{c.Id} ammo={parsed}";
    }

    [DebugCommand("chaos.cannon.aim", Description = "Aims the manned or nearest live voxel cannon (yawOffsetDeg, pitchDeg).")]
    public string AimNearestCannon(float yawOffsetDeg, float pitchDeg)
    {
        if (world is null || country is null) return "World not loaded.";
        world.Cannons.SyncDistrictBatteries(country);
        ChaosCannons.CannonUnit? c = world.Cannons.MannedCannon
            ?? world.Cannons.NearestTo(flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ);
        if (c is null) return "No cannon found.";
        world.Cannons.SetAimDegrees(c, yawOffsetDeg, pitchDeg);
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant($"{c.Id} yaw={c.YawOffsetDegrees:0.0} pitch={c.PitchDegrees:0.0}");
    }

    [DebugCommand("chaos.cannon.repair", Description = "Repairs all voxel cannons (carriages and barrels) and the Firing Range test parapet.")]
    public string RepairCannons()
    {
        if (world is null || country is null) return "World not loaded.";
        world.Cannons.RepairAll();
        hudDirty = true;
        PublishUi();
        return world.Cannons.DescribeAll();
    }

    [DebugCommand("chaos.keg", Description = "Places a destructible black-powder keg 2.5 m ahead of you.")]
    public string PlacePowderKeg()
    {
        if (world is null || country is null || !world.IsOnValley) return "Requires valley ground.";
        Vector3 flatFwd = player.Forward with { Y = 0f };
        flatFwd = flatFwd.LengthSquared() > 1e-4f ? Vector3.Normalize(flatFwd) : Vector3.UnitX;
        (double wx, _, double wz) = country.WorldFromLocal((flying ? flyEyes : player.Feet) + flatFwd * 2.5f);
        float wy = (float)ChaosVoxelPitch.Snap(country.Land.StandHeightAt(wx, wz), ChaosVoxelPitch.Medium);
        ChaosPowderKegs.KegUnit keg = world.Kegs.PlaceAt(new Vector3((float)wx, wy, (float)wz), player.Looks.YawRadians);
        world.Kegs.Step(0f, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country);
        hudDirty = true;
        PublishUi();
        return $"{keg.Id} placed at ({wx:0.1}, {wy:0.1}, {wz:0.1}) · {world.Kegs.DescribeAll()}";
    }

    [DebugCommand("chaos.keg.chain", Description = "Places a 5-keg black-powder domino chain ahead of you (2.7 m spacing).")]
    public string PlacePowderKegChain()
    {
        if (world is null || country is null || !world.IsOnValley) return "Requires valley ground.";
        Vector3 flatFwd = player.Forward with { Y = 0f };
        flatFwd = flatFwd.LengthSquared() > 1e-4f ? Vector3.Normalize(flatFwd) : Vector3.UnitX;
        (double wx, _, double wz) = country.WorldFromLocal((flying ? flyEyes : player.Feet) + flatFwd * 2.8f);
        float wy = (float)ChaosVoxelPitch.Snap(country.Land.StandHeightAt(wx, wz), ChaosVoxelPitch.Medium);
        int placed = world.Kegs.PlaceChainAhead(new Vector3((float)wx, wy, (float)wz), flatFwd, count: 5, spacing: 2.7f);
        world.Kegs.Step(0f, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country);
        hudDirty = true;
        PublishUi();
        return $"Placed {placed}-keg chain · {world.Kegs.DescribeAll()}";
    }

    [DebugCommand("chaos.keg.reset", Description = "Restores all Firing Range powder kegs and repairs the range battery.")]
    public string ResetPowderKegs()
    {
        if (world is null || country is null) return "World not loaded.";
        world.Kegs.ResetRangeKegs();
        world.Cannons.RepairAll();
        world.Kegs.Step(0f, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, country);
        hudDirty = true;
        PublishUi();
        return world.Kegs.DescribeAll();
    }

    [DebugCommand("chaos.keg.status", Description = "Reports intact and detonated powder keg counts.")]
    public string InspectPowderKegs()
    {
        if (world is null || country is null) return "World not loaded.";
        world.Kegs.SyncDistrictKegs(country);
        return world.Kegs.DescribeAll();
    }

    [DebugCommand("chaos.keg.light", Description = "Lights the fuse on the nearest intact powder keg (2.5 s).")]
    public string LightNearestPowderKeg()
    {
        if (world is null || country is null) return "World not loaded.";
        ChaosPowderKegs.KegUnit? keg = NearestIntactKeg();
        if (keg is null) return "No intact powder keg found.";
        bool lit = world.Kegs.LightFuse(keg.Key, world.Player, ChaosPowderKegs.DefaultFuseSeconds);
        hudDirty = true;
        PublishUi();
        return lit ? $"Lit fuse on {keg.Id} ({ChaosPowderKegs.DefaultFuseSeconds:0.0} s)." : $"{keg.Id} is already lit.";
    }

    [DebugCommand("chaos.keg.boom", Description = "Immediately detonates the nearest intact powder keg (triggers Worlds SetsOff chains).")]
    public string DetonateNearestPowderKeg()
    {
        if (world is null || country is null) return "World not loaded.";
        ChaosPowderKegs.KegUnit? keg = NearestIntactKeg();
        if (keg is null) return "No intact powder keg found.";
        world.Kegs.DetonateNow(keg.Key, world.Player);
        hudDirty = true;
        PublishUi();
        return $"Detonated {keg.Id} · {world.Kegs.DescribeAll()}";
    }

    private ChaosPowderKegs.KegUnit? NearestIntactKeg()
    {
        Vector3 viewerWorld = (flying ? flyEyes : player.Feet) + new Vector3(country!.OriginX, 0, country.OriginZ);
        ChaosPowderKegs.KegUnit? best = null;
        float bestSq = float.PositiveInfinity;
        for (int i = 0; i < world!.Kegs.All.Count; i++)
        {
            ChaosPowderKegs.KegUnit k = world.Kegs.All[i];
            if (k.Detonated) continue;
            float d2 = Vector3.DistanceSquared(k.WorldCenter, viewerWorld);
            if (d2 < bestSq)
            {
                bestSq = d2;
                best = k;
            }
        }
        return best;
    }

    [DebugCommand("chaos.fire", Description = "Reports live Engine voxel fire stats (burning cells, watts, charred/gone cubes, wind, rain).")]
    public string InspectFire() => country is null ? "World not loaded." : country.FireSystem.Describe();

    [DebugCommand("chaos.fire.light", Description = "Ignites spreading Engine voxel fire at the crosshair (or 3 m ahead).")]
    public string LightFireAhead()
    {
        if (world is null || country is null || !world.IsOnValley) return "Requires valley ground.";
        if (!country.FireSystem.Available) return country.FireSystem.Describe();
        Vector3 at = AimLocalPoint(fallbackDistance: 3.0f);
        country.FireSystem.Ignite(at, radiusMetres: 1.6f, joules: 2_200_000f, emberSeconds: 4.0f);
        notice = "Ignited spreading voxel fire.";
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant($"Ignited at local ({at.X:0.1}, {at.Y:0.1}, {at.Z:0.1}) · {country.FireSystem.Describe()}");
    }

    [DebugCommand("chaos.fire.oil", Description = "Splashes a flammable oil pool at the crosshair (or 3 m ahead).")]
    public string SplashOilAhead()
    {
        if (world is null || country is null || !world.IsOnValley) return "Requires valley ground.";
        if (!country.FireSystem.Available) return country.FireSystem.Describe();
        Vector3 at = AimLocalPoint(fallbackDistance: 3.0f);
        country.FireSystem.SplashOil(at, radiusMetres: 2.0f);
        notice = "Splashed flammable oil.";
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant($"Splashed oil at local ({at.X:0.1}, {at.Y:0.1}, {at.Z:0.1}) · {country.FireSystem.Describe()}");
    }

    [DebugCommand("chaos.fire.wet", Description = "Drenches the crosshair area with water, quenching flames and raising steam.")]
    public string WetFireAhead()
    {
        if (world is null || country is null || !world.IsOnValley) return "Requires valley ground.";
        if (!country.FireSystem.Available) return country.FireSystem.Describe();
        Vector3 at = AimLocalPoint(fallbackDistance: 3.0f);
        country.FireSystem.SplashWater(at, radiusMetres: 3.2f, waterMm: 10f);
        notice = "Doused flames with water.";
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant($"Wetted at local ({at.X:0.1}, {at.Y:0.1}, {at.Z:0.1}) · {country.FireSystem.Describe()}");
    }

    private Vector3 AimLocalPoint(float fallbackDistance)
    {
        Gaze gaze = flying ? new Gaze(flyEyes, player.Forward) : player.Gaze;
        Vector3 eye = gaze.Eyes;
        Vector3 dir = Vector3.Normalize(gaze.Forward);
        SpatialHit hit = engine.Spatial.CastRay(new(country!.CollisionSession, eye, dir, 60,
            new(uint.MaxValue, uint.MaxValue), default, default, default));
        return hit.Present ? hit.Point + hit.Normal * 0.12f : eye + dir * fallbackDistance;
    }

    [DebugCommand("chaos.save", Description = "Saves the game by hand to slot 'mine' (never overwritten by autosaves).")]
    public string SaveByHand()
    {
        bool ok = saves.SaveManual(ChaosSaves.ByHand, "by hand");
        hudDirty = true;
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
        notice = $"Loaded {target.InWords}.";
        hudDirty = true;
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
        notice = "Reloaded from snapshot.";
        hudDirty = true;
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

    [DebugCommand("chaos.new", Description = "Starts a fresh game without deleting existing saves. Optional seed selects a different valley layout.")]
    public string StartNew(ulong seed = ChaosVoxelCountry.DefaultSeed)
    {
        played = 0;
        DisposeAll();
        EnterWorld(seed, countryIncludeTrees, loadsIn: defaultLoadsIn, pace: defaultPace, bramSchedule: defaultBramSchedule, grainTuning: defaultGrainTuning);
        saves.Begin(warmSerializer: false);
        if (running) engine.GameplayTime.SetRate(world!.Play.Rate);
        PublishUi();
        return Inspect();
    }

    [DebugCommand("chaos.travel", Description = "Reports or controls signpost road travel: chaos.travel [status|northbank|redgate|halt|wait|resume|reverse|meet|pass|stepdown].")]
    public string ControlTravel(string action = "status")
    {
        if (world is null) return "World not ready.";
        switch (action.Trim().ToLowerInvariant())
        {
            case "status":
                return world.TravelRules.DescribeTravelStatus();
            case "northbank":
                return StartTravel("northbank");
            case "redgate":
                return StartTravel("redgate");
            case "halt":
                return HaltTravel();
            case "wait":
                return WaitOnRoad();
            case "resume":
                return ResumeTravel();
            case "reverse":
                return ReverseTravel();
            case "meet":
                return MeetRoadContact();
            case "pass":
                return PassRoadContact();
            case "stepdown" or "step-down":
                return StepDownTravel();
            default:
                return $"Unknown travel action '{action}'. Use: status, northbank, redgate, halt, wait, resume, reverse, meet, pass, stepdown.";
        }
    }

    [DebugCommand("chaos.travel.status", Description = "Read-only snapshot of active signpost road travel state, metres, clock, playback, and wagon status.")]
    public string InspectTravel() => world is null ? "World not ready." : world.TravelRules.DescribeTravelStatus();

    [DebugCommand("chaos.travel.start", Description = "Starts signpost travel along the grain road toward northbank or redgate: chaos.travel.start <northbank|redgate> [paused] [playback].")]
    public string StartTravel(string destination = "northbank", bool paused = false, double playback = 1)
    {
        if (world is null) return "World not ready.";
        bool toNorthbank;
        string norm = destination.Trim().ToLowerInvariant();
        if (norm is "northbank" or "nb" or "backward" or "back") toNorthbank = true;
        else if (norm is "redgate" or "rg" or "forward") toNorthbank = false;
        else return $"Unknown destination '{destination}'. Use: northbank or redgate.";

        string? refusal = world.StartSignpostTravel(toNorthbank, paused: paused, playback: playback);
        if (refusal is not null) return $"Refused: {refusal}";
        OpenReliefMap(allowDuringLoading: true);
        if (running) engine.GameplayTime.SetRate(world.Play.Rate);
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.advance", Description = "Advances active road travel by bounded world seconds.")]
    public string AdvanceTravel(double worldSeconds)
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (!double.IsFinite(worldSeconds) || worldSeconds < 0) return "Specify non-negative finite world seconds.";
        TravelStep result = world.Travel.Advance(worldSeconds);
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant($"outcome={result.Outcome} elapsed={result.Elapsed:0.###} {world.TravelRules.DescribeTravelStatus()}");
    }

    [DebugCommand("chaos.travel.halt", Description = "Halts an active road trip at the current spot.")]
    public string HaltTravel(string why = "")
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (world.Travel.IsSteppingDown) return "Cannot halt while stepping down.";
        world.Travel.Halt(string.IsNullOrWhiteSpace(why) ? "Halted on the road." : why);
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.wait", Description = "Waits in place on the road (worldSeconds > 0 for bounded wait, 0 for open-ended).")]
    public string WaitOnRoad(double worldSeconds = 0)
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (world.Travel.IsSteppingDown) return "Cannot wait while stepping down.";
        world.Travel.Wait(worldSeconds > 0 ? worldSeconds : null);
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.resume", Description = "Resumes moving along the road in the current direction.")]
    public string ResumeTravel()
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (world.Travel.IsSteppingDown) return "Cannot resume while stepping down.";
        bool ok = world.Travel.Resume();
        hudDirty = true;
        PublishUi();
        return (ok ? "resumed=true " : "resumed=false ") + world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.reverse", Description = "Turns back to travel the opposite way along the road.")]
    public string ReverseTravel(bool resume = true)
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (world.Travel.IsSteppingDown) return "Cannot turn back while stepping down.";
        world.Travel.Reverse(resume: resume);
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.speed", Description = "Sets road travel playback speed multiplier without changing Clock.Pace.")]
    public string SetTravelPlayback(double playback)
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (!double.IsFinite(playback) || playback < 0) return "Playback speed must be finite and non-negative.";
        world.Travel.Playback = Math.Clamp(playback, 0, 240);
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.meet", Description = "Accepts an open road-meeting offer and steps down onto live ground to meet the convoy.")]
    public string MeetRoadContact()
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (world.Meetings.Offer is null) return "No convoy meeting offer is open.";
        string? refused = world.Meetings.Meet();
        if (running) engine.GameplayTime.SetRate(world.Play.Rate);
        hudDirty = true;
        PublishUi();
        return refused is null ? world.TravelRules.DescribeTravelStatus() : $"Refused: {refused}";
    }

    [DebugCommand("chaos.travel.pass", Description = "Declines an open road-meeting offer without stepping down (pass resume=true to continue moving immediately).")]
    public string PassRoadContact(bool resume = false)
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        if (world.Travel.IsSteppingDown) return "Cannot pass while stepping down.";
        if (!world.Meetings.Pass()) return "No optional convoy meeting offer is open.";
        if (resume && !world.Travel.HasArrived) world.Travel.Resume();
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.travel.stepdown", Description = "Steps down from active road travel onto live 12.5 cm ground at the current road spot.")]
    public string StepDownTravel()
    {
        if (world is null || !world.Travel.IsActive) return "No road trip is active.";
        string? refused = world.Travel.StepDown();
        if (running) engine.GameplayTime.SetRate(world.Play.Rate);
        hudDirty = true;
        PublishUi();
        return refused is null ? world.TravelRules.DescribeTravelStatus() : $"Refused: {refused}";
    }

    [DebugCommand("chaos.bridge", Description = "Inspects, breaks, or repairs grain-road river bridges: chaos.bridge [status|break|repair] [index].")]
    public string ControlBridge(string action = "status", int index = 2)
    {
        if (world is null) return "World not ready.";
        switch (action.Trim().ToLowerInvariant())
        {
            case "break" or "destroy":
                world.DestroyBridge(index);
                hudDirty = true;
                PublishUi();
                break;
            case "repair" or "restore":
                world.RestoreBridge(index);
                hudDirty = true;
                PublishUi();
                break;
            case "status":
                break;
            default:
                return $"Unknown bridge action '{action}'. Use: status, break, repair.";
        }
        return string.Join(" | ", world.Land.Bridges.Select(b => FormattableString.Invariant(
            $"bridge-{b.Index}({b.StartAlongRoad:0.0}..{b.EndAlongRoad:0.0}m,pos=({b.X:0.0},{b.Z:0.0}),destroyed={world.Land.IsBridgeDestroyed(b.Index)})")));
    }

    [DebugCommand("chaos.gate", Description = "Inspects, shuts, or opens Redgate's West Gate: chaos.gate [status|shut|open].")]
    public string ControlWestGate(string action = "status")
    {
        if (world is null) return "World not ready.";
        switch (action.Trim().ToLowerInvariant())
        {
            case "shut" or "close":
                world.Convoy.SetGate(shut: true, byHand: true);
                hudDirty = true;
                PublishUi();
                break;
            case "open":
                world.Convoy.SetGate(shut: false, byHand: true);
                hudDirty = true;
                PublishUi();
                break;
            case "status":
                break;
            default:
                return $"Unknown gate action '{action}'. Use: status, shut, open.";
        }
        return $"west-gate shut={world.Convoy.GateShut}";
    }

    [DebugCommand("chaos.map", Description = "Opens, closes, toggles, or inspects the 19th-century relief map: chaos.map [open|close|toggle|status].")]
    public string ControlReliefMap(string action = "toggle")
    {
        if (world is null || country is null) return "World not ready.";
        switch (action.Trim().ToLowerInvariant())
        {
            case "open":
                if (!OpenReliefMap()) return "Relief map cannot open right now.";
                break;
            case "close":
                if (world.Travel.IsActive) return "Cannot close the relief map while travelling — step down first.";
                CloseReliefMap();
                break;
            case "toggle":
                if (world.IsReliefMapOpen)
                {
                    if (world.Travel.IsActive) return "Cannot close the relief map while travelling — step down first.";
                    CloseReliefMap();
                }
                else if (!OpenReliefMap()) return "Relief map cannot open right now.";
                break;
            case "status":
                break;
            default:
                return $"Unknown map action '{action}'. Use: open, close, toggle, status.";
        }
        if (running) engine.GameplayTime.SetRate(world.Play.Rate);
        hudDirty = true;
        PublishUi();
        return InspectReliefMap();
    }

    [DebugCommand("chaos.map.inspect", Description = "Read-only snapshot of relief map state, seed, camera, traveller, picked place, active trip, physical origin, clock, and streaming counts.")]
    public string InspectReliefMap()
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        if (world.IsReliefMapOpen && world.Travel.IsActive) SyncOpenReliefMap();
        ChaosCountryReadout r = country.Readout(flying ? flyEyes : player.Feet);
        string travelTail = world.Travel.IsActive ? $" {world.TravelRules.DescribeTravelStatus()}" : "";
        return FormattableString.Invariant(
            $"{map.DescribeState()} origin=({r.OriginX},{r.OriginZ}) rebases={r.OriginRebases} ")
            + FormattableString.Invariant(
            $"streamed=(near:{r.Near.AdmittedChunks},mid:{r.Mid.AdmittedChunks},far:{r.Far.AdmittedChunks}) clock={world.Clock.Now:0.###} granary={world.Convoy.InGranary} packGrain={world.PlayerGrain}{travelTail}");
    }

    [DebugCommand("chaos.map.preview", Description = "Read-only preview of road routes from the player's current road spot to a target (or current map pick): chaos.map.preview [northbank|redgate|porte|utilitarian|bend|bridge-2|...].")]
    public string PreviewMapTravel(string target = "")
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        GrainRoadPreview preview = ResolveMapPreview(map, target);
        return FormattableString.Invariant(
            $"onRoad={preview.OnGrainRoad} field={preview.IsFieldRoute} canSetOut={preview.CanSetOut} options={preview.OptionCount} selected={preview.SelectedOptionIndex} knownBlocker={preview.HasKnownBlocker} ")
            + FormattableString.Invariant(
            $"route=\"{preview.OriginLabel}->{preview.DestinationLabel}\" via=\"{preview.RouteSummary ?? ""}\" dir={preview.Direction} from={preview.FromMetres:0.###} to={preview.ToMetres:0.###} approach={preview.ApproachMetres:0.###} stretch={preview.StretchMetres:0.###} eta={preview.ExpectedWorldSeconds:0.###} ")
            + FormattableString.Invariant(
            $"clock={world.Clock.Now:0.###} pace={world.Clock.Pace:0.###} refusal=\"{preview.Refusal ?? ""}\" knownNote=\"{preview.KnownBlockNotice ?? ""}\"");
    }

    [DebugCommand("chaos.map.route", Description = "Selects a road route option index (0-based) for the currently picked relief-map destination.")]
    public string SelectMapRouteOption(int index = 0)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.SelectRouteOption(index);
        hudDirty = true;
        PublishUi();
        return PreviewMapTravel();
    }

    [DebugCommand("chaos.map.travel", Description = "Starts or reroutes road travel from the relief map to a named stop or current map pick: chaos.map.travel [target] [paused] [playback].")]
    public string StartMapTravel(string target = "", bool paused = false, double playback = 1)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        GrainRoadPreview preview = ResolveMapPreview(map, target);
        string? refusal = world.StartOrRerouteMapTravel(preview, paused: paused, playback: playback);
        if (refusal is not null)
        {
            map.SetStatus(refusal);
            hudDirty = true;
            PublishUi();
            return $"Refused: {refusal}";
        }
        if (world.IsReliefMapOpen)
        {
            map.SetDepartureStatus(preview.DestinationLabel);
            SyncOpenReliefMap();
        }
        if (running) engine.GameplayTime.SetRate(world.Play.Rate);
        hudDirty = true;
        PublishUi();
        return world.TravelRules.DescribeTravelStatus();
    }

    [DebugCommand("chaos.map.stepdown", Description = "Stands on the road at the current map-travel spot using the shared C2a placement path.")]
    public string StepDownFromMap() => StepDownTravel();

    [DebugCommand("chaos.map.focus", Description = "Centers the relief map camera on a named place (redgate, northbank, porte, grain-crossing, bridge-1, bridge-2, bend, open-field, or any district/outpost).")]
    public string FocusReliefMapNamed(string target)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        if (!map.MapBook.TryResolveNamedPoint(target, out _, out string name, out _, out double wx, out double wz))
            return $"Unknown map place '{target}'.";
        map.Camera.Recenter(wx, wz);
        if (map.IsOpen) map.PublishScene();
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant($"Focused {name} at ({wx:F1}, {wz:F1}) · {map.DescribeState()}");
    }

    [DebugCommand("chaos.map.focus.world", Description = "Centers the relief map camera on explicit world coordinates (worldX, worldZ).")]
    public string FocusReliefMapWorld(double worldX, double worldZ)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.Camera.Recenter(worldX, worldZ);
        if (map.IsOpen) map.PublishScene();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.pan", Description = "Pans the relief map camera focus by (dxMetres, dzMetres) without moving the player.")]
    public string PanReliefMap(double dxMetres, double dzMetres)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.Camera.PanByWorldMetres(dxMetres, dzMetres);
        if (map.IsOpen) map.PublishScene();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.camera", Description = "Sets relief map camera (distanceUnits, yawDegrees, pitchDegrees).")]
    public string SetReliefMapCamera(float distanceUnits, float yawDegrees, float pitchDegrees)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.Camera.SetCamera(distanceUnits, yawDegrees, pitchDegrees);
        if (map.IsOpen) map.PublishScene();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.orbit", Description = "Orbits the relief map camera by (deltaYawDegrees, deltaPitchDegrees).")]
    public string OrbitReliefMap(float deltaYawDegrees, float deltaPitchDegrees)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.Camera.OrbitByDegrees(deltaYawDegrees, deltaPitchDegrees);
        if (map.IsOpen) map.PublishScene();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.zoom", Description = "Sets relief map zoom preset (country, valley, approach) or explicit distance in map units.")]
    public string ZoomReliefMap(string target)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        string norm = target.Trim().ToLowerInvariant();
        if (norm == "country")
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -62f);
        else if (norm == "approach")
            map.Camera.ZoomToDistance(ChaosReliefCamera.ApproachDistance);
        else if (norm == "valley")
            map.Camera.ZoomToDistance(ChaosReliefCamera.DefaultOpenDistance);
        else if (float.TryParse(norm, NumberStyles.Float, CultureInfo.InvariantCulture, out float dist))
            map.Camera.ZoomToDistance(dist);
        else
            return $"Unknown zoom '{target}'. Use: country, valley, approach, or a distance in map units.";
        if (map.IsOpen) map.PublishScene();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.recenter", Description = "Recenters the relief map camera on the traveller's current feet and re-enables follow.")]
    public string RecenterReliefMap()
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.RecenterOnTraveller();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.north", Description = "Resets the relief map camera compass orientation to due north.")]
    public string ResetReliefMapNorth()
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.ResetNorth();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.edgepan", Description = "Turns screen-edge panning on or off on the relief map: chaos.map.edgepan [on|off|toggle].")]
    public string SetReliefMapEdgePan(string mode = "toggle")
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        switch (mode.Trim().ToLowerInvariant())
        {
            case "on" or "true" or "1": map.SetEdgePan(true); break;
            case "off" or "false" or "0": map.SetEdgePan(false); break;
            case "toggle" or "": map.ToggleEdgePan(); break;
            default: return $"Unknown edgepan mode '{mode}'. Use: on, off, toggle.";
        }
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    [DebugCommand("chaos.map.truth", Description = "Developer-only truth view comparing player sighting knowledge against real wagon position, LOS, and surviving wheel tracks.")]
    public string DescribeReliefMapTruth()
    {
        if (world is null) return "World not ready.";
        return world.SightingRules.DescribeTruthDebug(world.Clock.Now);
    }

    [DebugCommand("chaos.map.report", Description = "Delivers a dated secondhand wagon report into player Knowledge: chaos.map.report [northbank|bridge-1|bridge-2|bridge-3|mid] [ageMinutes] [source].")]
    public string DeliverReliefMapWagonReport(string place = "northbank", double ageMinutes = 15, string source = "bram")
    {
        if (world is null) return "World not ready.";
        double along = place.Trim().ToLowerInvariant() switch
        {
            "northbank" or "depot" => 0.0,
            "mid" or "middle" => world.Layout.GrainRoad.Length * 0.5,
            "bridge-1" => world.Layout.FindBridge(1)?.StartAlong ?? 0.0,
            "bridge-2" => world.Layout.FindBridge(2)?.StartAlong ?? world.Layout.GrainRoad.Length * 0.5,
            "bridge-3" => world.Layout.FindBridge(3)?.StartAlong ?? world.Layout.GrainRoad.Length - 100.0,
            _ => 0.0,
        };
        Spot spot = world.Layout.GrainRoad.At(Math.Clamp(along, 0.0, world.Layout.GrainRoad.Length));
        double now = world.Clock.Now;
        double observedAt = Math.Max(0.0, now - Math.Max(0.0, ageMinutes) * 60.0);
        string summary = string.Equals(place.Trim(), "northbank", StringComparison.OrdinalIgnoreCase)
            ? $"{ChaosKnowingRules.Sacks(world.Grain.Tuning.ScheduledWagonLoad)} sent from Northbank for Redgate"
            : $"Grain wagon spotted passing {place.Trim()} headed south toward Redgate";
        world.DeliverWagonReport(source, spot, observedAt, summary, RustyWorlds.Noticing.How.Told, RustyWorlds.Noticing.Sure.Fairly, withinMetres: 35f, learnedAt: now);
        SyncOpenReliefMap();
        hudDirty = true;
        PublishUi();
        return $"Delivered dated report from {source} (observed {ChaosKnowingRules.FormatClock(observedAt)}, heard {ChaosKnowingRules.FormatClock(now)}): {summary}";
    }

    [DebugCommand("chaos.map.escort", Description = "Starts, stops, or toggles following a live-sighted grain wagon: chaos.map.escort [on|off|toggle].")]
    public string ControlReliefMapEscort(string mode = "toggle")
    {
        if (world is null) return "World not ready.";
        string norm = mode.Trim().ToLowerInvariant();
        if (norm is "off" or "stop" || (norm == "toggle" && world.WagonTrail.ActiveFollowPartyId is not null))
        {
            world.StopEscortingWagon();
            SyncOpenReliefMap();
            hudDirty = true;
            PublishUi();
            return "escorting=False";
        }
        string? err = world.StartEscortingWagon();
        SyncOpenReliefMap();
        hudDirty = true;
        PublishUi();
        return err is null ? "escorting=True" : $"Refused: {err}";
    }

    [DebugCommand("chaos.map.settings", Description = "Inspects or sets Patch's map sightings settings: chaos.map.settings [markers|stop-danger-only|fast-escort] [on|off].")]
    public string ControlReliefMapSettings(string setting = "", string value = "")
    {
        if (world is null) return "World not ready.";
        string key = setting.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(key))
        {
            bool on = value.Trim().ToLowerInvariant() is "on" or "true" or "1" or "yes";
            world.MapSettings = key switch
            {
                "markers" => world.MapSettings with { ShowLastKnownPartyMarkers = on },
                "stop-danger-only" => world.MapSettings with { AutoStopOnlyForDangerOrObstacle = on },
                "fast-escort" => world.MapSettings with { FastTimeWhileEscorting = on },
                _ => world.MapSettings,
            };
            SyncOpenReliefMap();
            hudDirty = true;
            PublishUi();
        }
        ChaosMapTravelSettings s = world.MapSettings;
        return $"markers={s.ShowLastKnownPartyMarkers} stopDangerOnly={s.AutoStopOnlyForDangerOrObstacle} fastEscort={s.FastTimeWhileEscorting}";
    }

    [DebugCommand("chaos.patrol", Description = "Developer-only Ridge Outriders helper: chaos.patrol [status|grain-road|report] [alongMetres|ageMinutes].")]
    public string ControlRoadBand(string action = "status", double arg = 1800)
    {
        if (world is null) return "World not ready.";
        string norm = action.Trim().ToLowerInvariant();
        if (norm is "grain-road" or "grain" or "road")
        {
            world.RoadBand.PlaceOnGrainRoad(alongMetres: arg, returning: false, now: world.Clock.Now);
            SyncOpenReliefMap();
            hudDirty = true;
            PublishUi();
        }
        else if (norm == "return")
        {
            world.RoadBand.PlaceOnGrainRoad(alongMetres: arg, returning: true, now: world.Clock.Now);
            SyncOpenReliefMap();
            hudDirty = true;
            PublishUi();
        }
        else if (norm == "report")
        {
            double ageMin = arg is > 0 and < 600 ? arg : 12;
            double now = world.Clock.Now;
            double obs = Math.Max(0.0, now - ageMin * 60.0);
            bool onRidge = world.RoadBand.Way?.Road.Name is ChaosMap.BandRidgeRoadName or ChaosMap.BandRidgeRoadReturnName
                && world.Layout.BandRidgeRoad is not null;
            Spot spot = onRidge
                ? world.Layout.BandRidgeRoad!.At(world.Layout.BandRidgeRoad.Length * 0.3)
                : world.Layout.BandGrainRoad.At(Math.Min(400.0, world.Layout.BandGrainRoad.Length * 0.25));
            string reportSummary = onRidge
                ? $"Ridge outriders spotted patrolling {world.Layout.BandRidgeRoadLabel}"
                : "Ridge outriders spotted prowling the grain road south of Northbank";
            world.DeliverPartyReport(
                ChaosMap.RoadBandId,
                "mercer",
                spot,
                obs,
                reportSummary,
                RustyWorlds.Noticing.How.Told,
                RustyWorlds.Noticing.Sure.Fairly,
                withinMetres: 45f,
                learnedAt: now);
            SyncOpenReliefMap();
            hudDirty = true;
            PublishUi();
        }
        return world.SightingRules.DescribeTruthDebug(world.Clock.Now);
    }

    [DebugCommand("chaos.map.mode", Description = "Gets or sets relief-map travel mode (foot | wagon | toggle).")]
    public string SetReliefMapTravelMode(string mode = "")
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        string norm = mode.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(norm))
            return $"mode={world.TravelRules.TravelMode.ToString().ToLowerInvariant()} ({world.TravelRules.TravelModeLabel})";
        bool ok;
        string? refusal;
        switch (norm)
        {
            case "foot" or "walk": ok = world.TravelRules.SetTravelMode(ChaosTravelMode.Foot, out refusal); break;
            case "wagon" or "cart": ok = world.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out refusal); break;
            case "toggle": ok = world.TravelRules.ToggleTravelMode(out refusal); break;
            default: return $"Unknown travel mode '{mode}'. Use: foot, wagon, toggle.";
        }
        if (!ok)
        {
            map.SetStatus(refusal ?? "Cannot switch travel mode right now.");
            hudDirty = true;
            PublishUi();
            return refusal ?? "Cannot switch travel mode right now.";
        }
        map.ClearHover();
        map.SetStatus($"Travel mode: {world.TravelRules.TravelModeLabel}.");
        hudDirty = true;
        PublishUi();
        return $"mode={world.TravelRules.TravelMode.ToString().ToLowerInvariant()} ({world.TravelRules.TravelModeLabel})";
    }

    [DebugCommand("chaos.map.pick", Description = "Reproducibly picks a named place on the relief map (redgate, northbank, porte, grain-crossing, bridge-1, bridge-2, bend, open-field, district or outpost) without setting out.")]
    public string PickReliefMapNamed(string target, bool focus = false)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        if (!map.TryPickNamed(target, focusCamera: focus, out SurveyedPlace? picked) || picked is null)
            return $"Unknown map place '{target}'.";
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant(
            $"picked=\"{picked.Name}\" kind={picked.Kind} world=({picked.WorldX:F1},{picked.WorldY:F1},{picked.WorldZ:F1}) dist={picked.DistanceText} {picked.WindFromPlayer} detail=\"{picked.Detail}\"");
    }

    [DebugCommand("chaos.map.pick.world", Description = "Reproducibly picks exact world coordinates (worldX, worldZ) on the relief map without setting out.")]
    public string PickReliefMapWorld(double worldX, double worldZ)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        SurveyedPlace picked = map.PickWorld(worldX, worldZ);
        hudDirty = true;
        PublishUi();
        return FormattableString.Invariant(
            $"picked=\"{picked.Name}\" kind={picked.Kind} world=({picked.WorldX:F1},{picked.WorldY:F1},{picked.WorldZ:F1}) dist={picked.DistanceText} {picked.WindFromPlayer}");
    }

    [DebugCommand("chaos.map.pick.screen", Description = "Picks normalized viewport coordinates (normX, normY in 0..1, bottom-left origin) through the relief map camera ray.")]
    public string PickReliefMapScreen(float normX, float normY)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        SurveyedPlace? picked = map.PickScreen(new Vector2(normX, normY));
        hudDirty = true;
        PublishUi();
        if (picked is null) return "miss";
        return FormattableString.Invariant(
            $"picked=\"{picked.Name}\" kind={picked.Kind} screen=({normX:F4},{normY:F4}) world=({picked.WorldX:F1},{picked.WorldY:F1},{picked.WorldZ:F1}) dist={picked.DistanceText} {picked.WindFromPlayer}");
    }

    [DebugCommand("chaos.map.roundtrip", Description = "Round-trips a named place through World -> Map -> Screen -> Map -> World and reports exact coordinates and error in metres.")]
    public string RoundTripReliefMapNamed(string target)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        if (!map.MapBook.TryResolveNamedPoint(target, out _, out string name, out _, out double wx, out double wz))
            return $"Unknown map place '{target}'.";
        ReliefRoundTripResult r = map.RoundTripWorld(wx, wz, name);
        return FormatRoundTrip(r);
    }

    [DebugCommand("chaos.map.roundtrip.world", Description = "Round-trips explicit world (worldX, worldZ) through World -> Map -> Screen -> Map -> World.")]
    public string RoundTripReliefMapWorld(double worldX, double worldZ)
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        ReliefRoundTripResult r = map.RoundTripWorld(worldX, worldZ, "world");
        return FormatRoundTrip(r);
    }

    [DebugCommand("chaos.map.clear", Description = "Clears the picked destination/waypoint pin on the relief map.")]
    public string ClearReliefMapPick()
    {
        if (world is null || country is null) return "World not ready.";
        ChaosReliefMap map = EnsureReliefMap();
        map.ClearPick();
        hudDirty = true;
        PublishUi();
        return map.DescribeState();
    }

    private static string FormatRoundTrip(in ReliefRoundTripResult r) => FormattableString.Invariant(
        $"label=\"{r.Label}\" visible={r.VisibleOnScreen} hit={r.PickSucceeded} ")
        + FormattableString.Invariant(
        $"srcWorld=({r.SourceWorldX:F2},{r.SourceWorldY:F2},{r.SourceWorldZ:F2}) map=({r.SourceMapPoint.X:F3},{r.SourceMapPoint.Y:F3},{r.SourceMapPoint.Z:F3}) ")
        + FormattableString.Invariant(
        $"screen=({r.ScreenNormalized.X:F4},{r.ScreenNormalized.Y:F4}) ")
        + FormattableString.Invariant(
        $"pickedWorld=({r.PickedWorldX:F2},{r.PickedWorldY:F2},{r.PickedWorldZ:F2}) horizErr={r.HorizontalErrorMetres:F4}m vertErr={r.VerticalErrorMetres:F4}m screenErr={r.ScreenErrorNormalized:F5}");

    [DebugCommand("chaos.rest", Description = "Passes world seconds on the single world clock (autosaves before resting when due).")]
    public string RestFor(double worldSeconds)
    {
        if (!(worldSeconds > 0) || double.IsInfinity(worldSeconds)) return "Specify positive world seconds to rest.";
        world!.Rest(worldSeconds);
        if (world.IsOnValley && country is not null)
            country.Atmosphere.SyncWeather(country.WeatherSystem, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ, world.Clock.Now, world.Clock.Pace, 0, forceRefresh: true, underRoofNow: world.IsUnderRoof);
        saves.Look();
        hudDirty = true;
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

    [DebugCommand("chaos.pack", Description = "Inspects the player's real inventory pack, weight, and 10-slot hotbar.")]
    public string InspectPack()
    {
        if (world is null || !world.TryGetPlayerPack(out HoldsThings? pack)) return "Player pack is not loaded.";
        string items = string.Join(", ", pack!.Lots.Select(lot => lot.Unique is null ? $"{lot.Item.Value}x{lot.Count}" : lot.Item.Value));
        string bar = string.Join(", ", world.OnHotbarHud().Where(s => !s.Empty).Select(s => $"{s.KeyLabel}:{s.Text}{(s.Chosen ? "*" : "")}"));
        return $"pack=[{(items.Length == 0 ? "empty" : items)}] weight={world.Goods.TotalWeight(pack.Container)}/{ChaosGoods.PlayerCapacity} hotbar=[{bar}]";
    }

    [DebugCommand("chaos.open", Description = "Opens your pack (pack) or a nearby container (redgate-chest, range-chest, granary-bin, grain-wagon), or closes it (close).")]
    public string OpenPackOrContainer(string target = "pack")
    {
        if (world is null) return "World not ready.";
        string norm = target.Trim().ToLowerInvariant();
        if (norm is "close" or "none")
        {
            world.ClosePackAndHotbar();
            hudDirty = true;
            PublishUi();
            return "Closed pack.";
        }
        if (norm is "" or "pack")
        {
            if (!world.Search.IsOpen) world.TogglePack();
            hudDirty = true;
            PublishUi();
            return InspectPack();
        }
        Refusal? refusal = world.OpenContainer(norm);
        hudDirty = true;
        PublishUi();
        return refusal is null ? $"Opened {norm}." : $"Refused: {refusal.Why}";
    }

    [DebugCommand("chaos.give", Description = "Adds real items to the player's pack: chaos.give <item-id> [count].")]
    public string GiveItem(string itemId, int count = 1)
    {
        if (world is null) return "World not ready.";
        if (count <= 0) return "Count must be positive.";
        if (!ChaosGoods.TryGet(itemId.Trim(), out Rusty.Engine.Mechanics.ItemDefinition def))
            return $"Unknown item '{itemId}'.";
        ulong added = world.GivePlayerItem(def, (ulong)count);
        world.SyncArmoryWithPack();
        hudDirty = true;
        PublishUi();
        return $"Added {added} {ChaosGoods.Label(def.Id)} ({def.Id.Value}).";
    }

    [DebugCommand("chaos.revive", Description = "Helps any downed named townsfolk and convoy crew back onto their feet.")]
    public string ReviveTownsfolk()
    {
        int count = world!.ReviveDownedTownsfolk();
        notice = count > 0 ? $"Helped {count} downed townsfolk back up." : "No townsfolk are down.";
        hudDirty = true;
        PublishUi();
        return notice;
    }

    [DebugCommand("chaos.building", Description = "Places an authored building on the showcase plot east of Redgate: chaos.building <id> [palette] [variant].")]
    public string PlaceBuilding(string id = "townhouse_0625", string palette = "", string variant = "")
    {
        LeaveParty();
        ChaosShowcasePlacement result = country!.StartShowcase().PlaceSingle(
            id.Trim(),
            string.IsNullOrWhiteSpace(palette) ? null : palette.Trim(),
            string.IsNullOrWhiteSpace(variant) ? null : variant.Trim(),
            country.OriginX,
            country.OriginZ,
            (wx, wz) => country.RebuildRingsAround(wx, wz));
        MovePlayerToShowcase(result);
        return result.Summary;
    }

    [DebugCommand("chaos.compare", Description = "Places townhouse_125 (12.5 cm) and townhouse_0625 (6.25 cm) side by side for cube-size comparison.")]
    public string CompareBuildingCubeSizes(string palette = "redgate")
    {
        LeaveParty();
        ChaosShowcasePlacement result = country!.StartShowcase().PlaceCubeSizeComparison(
            string.IsNullOrWhiteSpace(palette) ? null : palette.Trim(),
            country.OriginX,
            country.OriginZ,
            (wx, wz) => country.RebuildRingsAround(wx, wz));
        MovePlayerToShowcase(result);
        return result.Summary;
    }

    [DebugCommand("chaos.street", Description = "Places a street of 5 house variants across 2 palettes: chaos.street [125|0625] [paletteA] [paletteB] [count].")]
    public string PlaceBuildingStreet(string scale = "0625", string paletteA = "poor_quarter", string paletteB = "rich_quarter", int count = 10)
    {
        bool useFine = scale.Trim() is "0625" or "6.25" or "fine";
        LeaveParty();
        ChaosShowcasePlacement result = country!.StartShowcase().PlaceStreet(
            useFine,
            string.IsNullOrWhiteSpace(paletteA) ? null : paletteA.Trim(),
            string.IsNullOrWhiteSpace(paletteB) ? null : paletteB.Trim(),
            count,
            country.OriginX,
            country.OriginZ,
            (wx, wz) => country.RebuildRingsAround(wx, wz));
        MovePlayerToShowcase(result);
        return result.Summary;
    }

    [DebugCommand("chaos.building.clear", Description = "Clears any showcase buildings placed east of Redgate.")]
    public string ClearBuildingShowcase()
    {
        if (country!.Study == BuildingStudy.Showcase) country.StopStudy();
        notice = "Cleared building showcase plot.";
        hudDirty = true;
        PublishUi();
        return notice;
    }

    private void MovePlayerToShowcase(ChaosShowcasePlacement placement)
    {
        LeaveParty(restoreArms: true);
        flying = false;
        Vector3 localFeet = country!.LocalFromWorld(placement.ViewerWorldFeet.X, placement.ViewerWorldFeet.Y, placement.ViewerWorldFeet.Z);
        player.Place(localFeet, placement.ViewerYawDegrees, onFloor: true);
        world!.SyncCubeGroundAfterJump(country, player.Feet, player.Looks.YawRadians);
        flyEyes = player.Eyes;
        notice = placement.Summary;
        hudDirty = true;
        PublishUi();
    }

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
        autosave.NotWhile("a jump or a fall", () => world?.Travel.IsActive != true && player is not null && player.InTheAir && !flying);
        autosave.NotWhile("ground that is loading", () => world?.Travel.HoldsLoading == true || (world?.IsOnValley == true && !world.Travel.IsActive && !world.CubeGroundReady));
        autosave.NotWhile("a cottage action", () => party?.Busy == true);
        // The study platform is temporary. Those saved feet could otherwise
        // reload in the sea, or in mid-air above the original terrain.
        autosave.NotWhile("a town block preview", () => BlockWalk != null);
    }

    private ChaosSavedGame TakeSnapshot(string slot, IReadOnlyList<string> reasons, long saveNumber)
    {
        if (world is not null && player is not null)
            world.SyncPlayer(player.Feet, player.Looks.YawRadians, player.PitchDegrees, player.ReadOnFoot(), player.ReadRecovery());

        ChaosSave savedWorld = world!.Save();
        ChaosViewSave savedView = country!.SaveView(flying, flyEyes, party is not null);
        string where = world.Travel.IsActive
            ? world.CurrentPlaceName
            : world.IsOnValley
                ? country.Readout(flying ? flyEyes : player!.Feet).NearestSiteName
                : world.CurrentPlaceName;

        return new ChaosSavedGame(
            Version: ChaosSavedGame.CurrentVersion,
            Slot: slot,
            Where: where,
            Reasons: reasons,
            Played: played,
            Number: saveNumber,
            At: saves.Lasts ? DateTime.UtcNow : null,
            World: savedWorld,
            View: savedView);
    }

    private void LoadSavedGame(ChaosSavedGame game, bool warmSerializer)
    {
        Autosave before = saves.Autosave;
        try
        {
            DisposeAll();
            played = game.Played;
            EnterWorld(
                game.World.Seed,
                countryIncludeTrees,
                savedView: game.View,
                savedWorld: game.World,
                loadsIn: defaultLoadsIn,
                pace: defaultPace,
                bramSchedule: defaultBramSchedule,
                grainTuning: defaultGrainTuning);
            saves.Begin(warmSerializer);
            if (running) engine.GameplayTime.SetRate(world!.Play.Rate);
        }
        catch
        {
            saves.GoBack(before);
            throw;
        }
    }

    private void EnterWorld(
        ulong seed,
        bool includeTrees,
        ChaosViewSave? savedView = null,
        ChaosSave? savedWorld = null,
        int loadsIn = 1,
        double pace = ChaosWorld.ClockPace,
        GateTimes gateTimes = default,
        BramSchedule bramSchedule = default,
        ChaosGrainTuning? grainTuning = null)
    {
        DisposeWorldView();
        earlyPresses.Forget();
        bodyMotion = new ChaosBodyMotion();
        flying = false;
        hudDirty = true;
        lastHud = default;

        world = new ChaosWorld(engine, tuning, savedWorld, loadsIn, pace, gateTimes, bramSchedule, grainTuning, seed: seed)
        {
            OnAutosaveReason = reason => saves.Autosave.Ask(reason),
            OnBeforeTimePass = reason => saves.Before(reason),
            OnPlayerAttackBegan = deed =>
            {
                if (world is not null) countryArms?.TriggerAttack(deed, world.Armory, world.Powder.SmokeScale);
                hudDirty = true;
            },
            OnEquipmentChanged = () =>
            {
                if (world is not null) countryArms?.SyncFromArmory(world.Armory);
                hudDirty = true;
            },
        };
        packPage = new PackPage(world.PackWords);
        hotbarPage = new HotbarPage();
        packWasOpen = false;
        ResetCastingNoticeTracking();
        world.Powder.OnHit = hit => countryArms?.Ball?.Impact(hit);
        world.Powder.OnFlight = (point, way, gone) => countryArms?.Ball?.Fly(point, way, gone);
        world.Melee.OnContact = hit =>
        {
            if (hit.Removed > 0) saves.Autosave.Ask(ChaosSaves.Impact);
            Hands hand = world.Weapons.TryGet(hit.Deed, out WeaponSpec spec) ? spec.Needs : Hands.Right;
            bodyMotion.TriggerContact(hit.Impulse, player.Forward, hit.Loose, hand, IsArmsHiddenNow());
        };
        world.OnPlayerBlowCue = cue => bodyMotion.Trigger(in cue, IsArmsHiddenNow());
        world.Play.Changes("impact catch", () => bodyMotion.HitstopRate);
        world.Bombs.OnDetonated = blast =>
        {
            countryArms?.Detonate(blast);
            hudDirty = true;
        };
        world.Bombs.OnFuseSpark = (at, dir) => countryArms?.FuseSpark(at, dir);
        world.Cannons.OnFuseSpark = (at, dir) => countryArms?.FuseSpark(at, dir);
        world.Cannons.OnVentFlash = vent => countryArms?.CannonVent(vent);
        world.Cannons.OnCannonFired = fire =>
        {
            countryArms?.CannonFire(fire);
            hudDirty = true;
        };
        world.Cannons.OnProjectileTrail = (at, backDir, isShell) => countryArms?.CannonTrail(at, backDir, isShell);
        world.Cannons.OnProjectileImpact = impact => countryArms?.CannonImpact(impact);
        world.Cannons.OnDeckThump = (at, scale) => countryArms?.CannonDeckThump(at, scale);
        world.Cannons.OnGrapeHit = hit => countryArms?.Ball?.Impact(hit);
        world.Cannons.OnGrapeStreak = (from, to) => countryArms?.Ball?.PelletStreak(from, to);
        world.SetOriginMovedListener(null);
        world.SetBridgeCubeListeners(null, null);
        world.SetPorteHouseCapture(null);
        world.BindPlayer(null, null);
        world.RestoreLegacyWeatherTracesIfEmpty(savedView?.Weather?.Traces);

        Spot initialSpot = world.PlayerSpot;
        float initialYawDegrees = initialSpot.Yaw * 180f / MathF.PI;
        bool onValley = world.Atlas.Together(initialSpot.Place, ChaosMap.Valley);
        Vector3 initialValleyWorld = !onValley
            ? new Vector3((float)world.Land.Redgate.X, (float)world.Land.Redgate.Elevation, (float)world.Land.Redgate.Z)
            : (savedView is { Flying: true }
                ? new Vector3((float)savedView.FlyWorldX, (float)savedView.FlyWorldY, (float)savedView.FlyWorldZ)
                : world.Atlas.In(ChaosMap.Valley, initialSpot).Feet);

        country = new ChaosVoxelCountry(
            engine,
            jobs,
            world.Land,
            world.Clock,
            () => world.Days,
            world.FollowOriginWorld,
            (x, z) => world.PrepareOriginWorld(x, z, countAsRebase: country is not null),
            () => world.CurrentOrigin,
            initialValleyWorld,
            includeTrees,
            savedView,
            onVoxelsEdited: world.NotifyVoxelsEdited,
            sharedSession: world.Session,
            savedPorteHouses: savedWorld?.PorteHouses,
            onPorteHouseDamaged: world.NotifyPorteHouseDamaged,
            createFire: createFireOverride,
            sharedTraces: world.RoadTraces);

        world.SetBridgeCubeListeners(
            edits => country?.ApplyExternalEdits(edits),
            coords => country?.ClearExternalEdits(coords));
        world.SetPorteHouseCapture(() => country?.CaptureAllHouses());

        player = new PlayerBody(engine, country.CollisionSession, tuning with { RecoveryRules = world.CreateRecoveryRules() }, input, ChaosVoxelCountry.DrawDistanceMetres);
        stickFocus.Reset(input);
        stickFocus.BindWorld(world, player, () => party is null && BlockWalk is null && !flying);
        world.SetOriginMovedListener(r => country.OnOriginMoved(r));

        if (world.Travel.IsActive)
        {
            Vector3 localPos = country.LocalFromWorld(initialValleyWorld.X, initialValleyWorld.Y, initialValleyWorld.Z);
            player.Place(localPos, initialYawDegrees, onFloor: true, crouched: world.PlayerCrouches, standWaits: world.PlayerOnFoot.StandWaits);
            if (MathF.Abs(world.PlayerPitchDegrees) > 0.001f) player.LookBy(0, world.PlayerPitchDegrees);
            flyEyes = player.Eyes;
            country.AttachCamera(player.Camera, initialValleyWorld.X, initialValleyWorld.Z);
            country.Cottage?.ShowClosedDoor(country.OriginX, country.OriginZ);
            world.EnterCubeGroundForTravel(country);
            notice = $"Resumed travel along the grain road ({world.Travel.Phase.ToString().ToLowerInvariant()}).";
        }
        else if (!onValley)
        {
            world.EnterCubeGroundInApart(country, initialSpot);
            player.Place(world.PlayerSceneFeet, initialYawDegrees, onFloor: true, crouched: world.PlayerCrouches, standWaits: world.PlayerOnFoot.StandWaits);
            if (world.PlayerRecovery is { } savedRecovery) player.RestoreRecovery(savedRecovery);
            if (MathF.Abs(world.PlayerPitchDegrees) > 0.001f) player.LookBy(0, world.PlayerPitchDegrees);
            flyEyes = player.Eyes;
            country.AttachCamera(player.Camera, initialValleyWorld.X, initialValleyWorld.Z);
            notice = $"Resumed in {world.CurrentPlaceName}.";
        }
        else if (savedView is { Flying: true })
        {
            Vector3 localFly = country.LocalFromWorld(savedView.FlyWorldX, savedView.FlyWorldY, savedView.FlyWorldZ);
            double groundY = ChaosVoxelPitch.Snap(country.Land.HeightAt(savedView.FlyWorldX, savedView.FlyWorldZ), ChaosVoxelPitch.Medium);
            float feetY = MathF.Max((float)groundY, localFly.Y - (tuning.Height - tuning.EyeBelowTop));
            player.Place(new Vector3(localFly.X, feetY, localFly.Z), initialYawDegrees, onFloor: feetY <= groundY + 0.05f, crouched: world.PlayerCrouches, standWaits: world.PlayerOnFoot.StandWaits);
            if (MathF.Abs(world.PlayerPitchDegrees) > 0.001f) player.LookBy(0, world.PlayerPitchDegrees);
            flying = true;
            flyEyes = localFly;
            country.AttachCamera(player.Camera, savedView.FlyWorldX, savedView.FlyWorldZ);
            if (savedView.InParty)
                party = new CottageParty(engine, country);
            else
                country.Cottage?.ShowClosedDoor(country.OriginX, country.OriginZ);
            ChaosCountryReadout r = country.Readout(flyEyes);
            notice = $"Resumed near {r.NearestSiteName} ({r.WorldX:0} m, {r.WorldZ:0} m) — {r.RecordedEdits} crater cubes.";
            world.EnterCubeGround(country, flyEyes, player.Looks.YawRadians);
        }
        else
        {
            Vector3 valleyFeet = world.Atlas.In(ChaosMap.Valley, initialSpot).Feet;
            bool insideDistrict = savedWorld is not null && country.ValleyTown.DistanceToTown(valleyFeet.X, valleyFeet.Z) <= 4.0;
            if (savedWorld is null)
            {
                valleyFeet.Y = (float)ChaosVoxelPitch.Snap(country.Land.HeightAt(valleyFeet.X, valleyFeet.Z), ChaosVoxelPitch.Medium);
            }
            else if (insideDistrict)
            {
                // Restore town floors, quay, pier, and edited buildings before placing the player so they stand on their saved floor.
                country.ValleyTown.FillNow(country.OriginX, country.OriginZ);
                country.ValleyTown.Step(valleyFeet.X, valleyFeet.Z, country.OriginX, country.OriginZ);
            }
            else if (world.PlayerRecovery is not { Held: true })
            {
                valleyFeet.Y = (float)country.NearRing.RoomFrom(valleyFeet.X, valleyFeet.Y, valleyFeet.Z, tuning.Radius, world.PlayerCrouches ? tuning.CrouchedHeight : tuning.Height);
            }
            Vector3 localFeet = country.LocalFromWorld(valleyFeet.X, valleyFeet.Y, valleyFeet.Z);
            player.Place(localFeet, initialYawDegrees, onFloor: true, crouched: world.PlayerCrouches, standWaits: world.PlayerOnFoot.StandWaits);
            if (world.PlayerRecovery is { } savedRecovery) player.RestoreRecovery(savedRecovery);
            if (MathF.Abs(world.PlayerPitchDegrees) > 0.001f) player.LookBy(0, world.PlayerPitchDegrees);
            flyEyes = player.Eyes;
            country.AttachCamera(player.Camera, valleyFeet.X, valleyFeet.Z);
            if (savedView is { InParty: true })
                party = new CottageParty(engine, country);
            else
                country.Cottage?.ShowClosedDoor(country.OriginX, country.OriginZ);
            if (savedWorld is not null)
            {
                ChaosCountryReadout r = country.Readout(player.Feet);
                notice = $"Resumed near {r.NearestSiteName} ({r.WorldX:0} m, {r.WorldZ:0} m) — {r.RecordedEdits} crater cubes.";
            }
            else
            {
                notice = $"Redgate ({country.Land.Redgate.X:0} m, {country.Land.Redgate.Z:0} m) — filled in {country.InitialFillMs:0} ms.";
            }
            world.EnterCubeGround(country, player.Feet, player.Looks.YawRadians);
            if (insideDistrict && country.ValleyTown.Site.Set == "winter_porte")
                world.Porte.WakeNow(country, player.Feet);
            if (world.IsUnderRoof)
                country.Atmosphere.SyncWeather(country.WeatherSystem, player.Feet, country.OriginX, country.OriginZ, world.Clock.Now, world.Clock.Pace, 0, forceRefresh: true, underRoofNow: true);
        }

        Gaze initialGaze = player.Gaze;
        world.RestoreSavedFight(initialGaze.Eyes, initialGaze.Forward);

        if (party is null)
            countryArms = CreateCountryArms();

        world.BindPlayer(ShiftLocalViewer, (feet, yawRadians) =>
        {
            flying = false;
            player.Place(feet, yawRadians * 180 / MathF.PI, onFloor: true);
            bodyMotion.Cut();
            player.VisualOffset = ViewOffset.None;
            world.Living.ClearPlayerStep();
            flyEyes = player.Eyes;
            SyncFocus();
        });
        SyncFocus();
    }

    private void SyncFocus()
    {
        if (world is null) return;
        (ControlFocus next, string? owner) = !running
            ? (ControlFocus.Suspended, "the pause")
            : stickFocus.ConsoleSuspended
                ? (ControlFocus.Suspended, "the console")
                : world.IsReliefMapOpen
                    ? (ControlFocus.Screen, "the map")
                    : world.Travel.IsActive
                        ? (ControlFocus.Screen, "travel")
                        : world.Casting.Folio.Open
                            ? (ControlFocus.Screen, world.Casting.Folio.Screen == SpellScreen.Book ? "the spellbook" : "the spell wheel")
                            : party is null && world.IsPackOrHotbarOpen
                                ? (ControlFocus.Screen, world.Arranging.IsOpen ? "the hotbar" : "the pack")
                                : flying
                                    ? (ControlFocus.ExternalView, "the flying view")
                                    : (ControlFocus.World, (string?)null);

        stickFocus.SyncFocus(next, owner, input, earlyPresses, LeaveWorldActions, () => player?.DropPendingActions());
    }

    private void LeaveWorldActions()
    {
        earlyPresses.Forget();
        world?.Triggers.Clear();
        world?.Casting.Cancel();
        player?.DropPendingActions();
    }

    private void OnFocusCleared()
    {
        LeaveWorldActions();
    }

    private void DisposeWorldView()
    {
        stickFocus.UnbindWorld();
        stickFocus.Reset();
        if (country is not null || reliefMap is not null) engine.Graphics.PublishSnapshot([]);
        if (world is not null) world.IsReliefMapOpen = false;
        if (reliefMap is not null || player is not null)
            engine.CameraView.ClearActiveCamera(new ClearActiveCameraRequest(0));
        reliefMap?.Dispose();
        reliefMap = null;
        reliefMapUi.ClearFocus();
        world?.SetBridgeCubeListeners(null, null);
        world?.SetWheelTrackListener(null);
        world?.SetPorteHouseCapture(null);
        ClearOrchardStudy();
        livingDens?.Dispose();
        livingDens = null;
        LeaveParty(restoreArms: false);
        countryArms?.Dispose();
        countryArms = null;
        player?.Dispose();
        player = null!;
        country?.Dispose();
        country = null;
    }

    private void DisposeAll()
    {
        DisposeWorldView();
        world?.Dispose();
        world = null;
    }

    private bool HandleSpellScreens(ReadOnlySpan<ProductInputEvent> events, ProductUpdateFacts facts, bool packOpen)
    {
        if (world is null) return false;
        SpellFolio folio = world.Casting.Folio;
        PlayerControls controls = input.Controls;
        bool opening = !folio.Open;
        if (opening)
        {
            if (party is not null || BlockWalk is not null || flying || packOpen || world.Crossings.HoldsWorld || world.Play.HeldBy is not null ||
                world.Cannons.MannedCannon is not null || world.Ledger.FateOf(world.Player) != Fate.Alive) return false;
            if (controls.Pressed(SpellFolio.BookKey)) folio.Show(SpellScreen.Book);
            else if (controls.Pressed(SpellFolio.WheelKey)) folio.Show(SpellScreen.Wheel);
            else return false;
            SyncFocus();
        }
        else
        {
            foreach (ref readonly ProductInputEvent ev in events)
                if (ev.Kind is InputEventKind.DirectProductPayload or InputEventKind.MappedProductPayload)
                    folio.Read(ev);
        }
        int previousSlot = folio.Highlight;
        folio.Input(controls, input.Physical, opening);
        // Only the book pauses. The wheel lets the normal simulation advance
        // at the rate admitted by Worlds, without feeding aim or attack inputs.
        if (folio.Screen == SpellScreen.Wheel)
        {
            UpdateWorld(default, input.Physical, facts, wheel: true);
            if (world.Ledger.FateOf(world.Player) != Fate.Alive) folio.Close();
        }
        if (!folio.Open)
        {
            player.DropPendingActions();
            SyncFocus();
        }
        if (folio.Screen != SpellScreen.Wheel && facts.GameplayRate != world.Play.Rate)
            engine.GameplayTime.SetRate(world.Play.Rate);
        saves.Look();
        hudElapsed += facts.HostElapsedSeconds;
        // A stationary cursor needn't rebuild the book. The wheel stays live
        // for focus regeneration, and follows the pointer without a HUD delay.
        if (opening || !folio.Open || folio.Highlight != previousSlot || hudDirty ||
            (folio.Screen == SpellScreen.Book ? !events.IsEmpty : !controls.Happened.IsEmpty || hudElapsed >= HudIntervalSeconds))
        {
            hudElapsed = 0;
            hudDirty = false;
            using (TimedUi.Time()) PublishUi();
        }
        return true;
    }

    private void UpdateWorld(FpsInputFrame frame, PhysicalInputState keys, ProductUpdateFacts facts, bool wheel = false, bool suppressWorldActions = false)
    {
        if (party is not null && (keys.Pressed(KeyboardControl.KeyH) || keys.Pressed(KeyboardControl.KeyX) || keys.Pressed(KeyboardControl.KeyZ)))
            hudDirty = true;

        Vector3 viewer = flying ? flyEyes : player.Feet;
        bool waitedForGround = world!.WaitsForCubeGround;
        if (party is null && BlockWalk is null && waitedForGround)
            world.RefreshCubeGround(viewer, flying ? null : player.Looks.YawRadians);

        if (world.Play.HeldBy is null)
        {
            if (waitedForGround)
                world.Casting.ReconcileHold(input.Controls);
            earlyPresses.Stepped(0);
        }
        else if (world.Play.HeldBy != ChaosWorld.NotReadyYet)
            earlyPresses.Forget();

        bool held = world.Play.HeldBy is not null;
        bool packOpen = party is null && world.IsPackOrHotbarOpen;
        if (!wheel && !held && !flying && !packOpen && !suppressWorldActions)
        {
            if (frame.JumpPressed && !world.Casting.Busy)
            {
                if (world.Cannons.MannedCannon is not null)
                {
                    world.Cannons.LeaveManned();
                    hudDirty = true;
                }
                else
                {
                    player.Jump();
                }
            }
            if (input.Crouch is { } crouchAction)
            {
                if (input.Controls.IsSwitched(crouchAction))
                {
                    if (input.Controls.Pressed(crouchAction)) player.ToggleCrouch(waitIfBlocked: true);
                }
                else
                {
                    if (input.Controls.Pressed(crouchAction)) player.Crouch(true, fromHold: true);
                    else if (input.Controls.Released(crouchAction)) player.Crouch(false, fromHold: true);
                }
            }
            if (frame.UsePressed && party is null && BlockWalk == null)
            {
                world.Look(player.Gaze);
                world.Casting.Cancel();
                world.UsePointed();
                if (world.IsPackOrHotbarOpen)
                {
                    player.DropPendingActions();
                    packWasOpen = true;
                    SyncFocus();
                    hudDirty = true;
                }
                else
                {
                    hudDirty = true;
                }
            }
            if (party is null && BlockWalk == null && !world.IsPackOrHotbarOpen &&
                !world.Travel.IsActive && !world.Crossings.HoldsWorld)
            {
                bool explicitCastInput = input.Controls.Pressed(PlayerCasting.Toggle)
                    || world.Casting.PressedCast(input.Controls)
                    || world.Casting.PressedReady(input.Controls);
                if (world.Cannons.MannedCannon is { } manned) HandleMannedCannonInput(keys, manned);
                else if (!world.Casting.Input(input.Controls, player.Gaze.Forward)) HandleCountryWeaponInput(keys);
                else if (!input.Controls.Happened.IsEmpty) hudDirty = true;
                if (explicitCastInput && world.Cannons.MannedCannon is null)
                {
                    castingHintNoticeVersion = world.NoticeVersion;
                    hudDirty = true;
                }
            }
        }
        else if (!wheel && world.WaitsForCubeGround && !flying && !packOpen && party is null && BlockWalk is null)
        {
            BufferWhileWaitingForGround(frame, keys);
        }

        if (held || flying || packOpen || party is not null || BlockWalk is not null ||
            world.Cannons.MannedCannon is not null || world.Crossings.HoldsWorld)
        {
            world.Triggers.Clear();
            world.Casting.Cancel();
        }
        using (TimedSteps.Time())
        {
            for (uint i = 0; i < facts.AdmittedStepCount; i++) Step(frame, (float)facts.FixedDeltaSeconds);
            if (facts.AdmittedStepCount == 0)
            {
                if (party is null && BlockWalk is null && world.WaitsForCubeGround)
                    world.RefreshCubeGround(viewer, flying ? null : player.Looks.YawRadians);
                world.StepCrossings();
            }
        }

        viewer = flying ? flyEyes : player.Feet;
        bool waitingBeforeStream = world.WaitsForCubeGround;
        if (world.IsOnValley && !world.Travel.IsActive && world.Crossings.UnderWay is not { HoldsWorld: true })
        {
            using (TimedStreaming.Time())
                country!.Step(viewer, ShiftLocalViewer, (float)(facts.AdmittedStepCount * facts.FixedDeltaSeconds), underRoof: world.IsUnderRoof);
            if (party is null && BlockWalk is null && world.WaitsForCubeGround)
                world.RefreshCubeGround(viewer, flying ? null : player.Looks.YawRadians);
        }
        if (world.Play.HeldBy is null)
        {
            if (waitingBeforeStream)
                world.Casting.ReconcileHold(input.Controls);
            earlyPresses.Stepped(0);
        }
        else if (world.Play.HeldBy != ChaosWorld.NotReadyYet)
            earlyPresses.Forget();
        double rate = world.Play.Rate;
        if (rate != facts.GameplayRate) engine.GameplayTime.SetRate(rate);

        double sampleTime = AdvanceSampleTime(facts);
        PublishWorldScene(sampleTime, (float)facts.HostElapsedSeconds, keys);
    }

    private double AdvanceSampleTime(in ProductUpdateFacts facts)
    {
        double t = (facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds;
        if (t > lastSampleTime) lastSampleTime = t;
        else lastSampleTime += facts.FixedDeltaSeconds;
        return lastSampleTime;
    }

    private void PublishWorldScene(double sampleTime, float hostSeconds, PhysicalInputState keys)
    {
        Vector3 viewer = flying ? flyEyes : player.Feet;
        using (TimedPublish.Time())
        {
            if (BlockWalk is { } town) town.Present(sampleTime);
            else if (party is not null)
            {
                party.Present(keys, player, flying ? flyEyes : player.Eyes, sampleTime, hostSeconds,
                    WithResidents([], viewer, sampleTime));
            }
            else
            {
                Gaze gaze = player.Gaze;
                Vector3 viewEyes = flying ? flyEyes : gaze.Eyes;
                stickFocus.SyncTuning(world, input);
                world!.Look(gaze);
                bool hideArms = IsArmsHiddenNow();
                ReadOnlySpan<AppearanceFact> armFacts = countryArms is not null
                    ? countryArms.BuildFacts(world.Armory, keys, player, viewEyes, sampleTime, hostSeconds, flying, world.PlayerGuardHeight, hideArms, world.Bombs, bodyMotion.RightHand, bodyMotion.LeftHand)
                    : [];
                countryArms?.Ball?.Present();
                if (world.IsOnValley)
                {
                    armFacts = country!.WithScenery(armFacts, sampleTime);
                    armFacts = WithResidents(armFacts, viewer, sampleTime);
                    armFacts = world.Cannons.WithFacts(armFacts, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ);
                    armFacts = world.Kegs.WithFacts(armFacts, flying ? flyEyes : player.Feet, country.OriginX, country.OriginZ);
                }
                world.Publish(world.IsOnValley ? country!.Cottage?.ClosedDoorFact(country.OriginX, country.OriginZ) : null, armFacts, viewEyes, countryArms?.ChannelPoint);
            }
            if (world!.IsOnValley)
            {
                foreach (var sitter in orchard) sitter.Animate(sampleTime);
                if (party == null && BlockWalk == null)
                {
                    if (mantles is not null) mantles.Animate(sampleTime);
                    else livingDens?.Animate(sampleTime);
                }
            }
            player.VisualOffset = flying || party is not null || BlockWalk is not null ? ViewOffset.None : bodyMotion.ViewOffset;
            if (flying)
                player.PublishAt(flyEyes, sampleTime);
            else
                player.Publish(sampleTime, worldHeld: world.Play.HeldBy is not null);
        }
    }

    private bool IsArmsHiddenNow() =>
        hideViewmodel
        || flying
        || party is not null
        || BlockWalk is not null
        || world?.Cannons.MannedCannon is not null
        || (world is { IsOnValley: true } && orchard.Count != 0 && country is not null && orchard[0].InRange(country, player.Feet));

    private ReadOnlySpan<AppearanceFact> WithResidents(ReadOnlySpan<AppearanceFact> scene, Vector3 viewer, double seconds)
    {
        bool drawLivingDens = mantles == null && party == null && world is { Dens.Households.Count: > 0 };
        if (orchard.Count == 0 && mantles == null && !drawLivingDens) return scene;
        int count = scene.Length;
        int denCap = drawLivingDens ? Chaos.Dens.LivingDenRenderer.MaxFactCount(world!.Dens) : 0;
        int capacity = count + OrchardSitter.MaxParts * orchard.Count + (mantles?.FactCount ?? 0) + denCap + 1; // one optional station caller
        if (orchardFacts.Length < capacity) orchardFacts = new AppearanceFact[capacity];
        scene.CopyTo(orchardFacts);
        foreach (var sitter in orchard)
            count += sitter.Write(orchardFacts.AsSpan(count), country!, viewer, seconds);
        if (mantles != null && party == null)
            count += mantles.Write(orchardFacts.AsSpan(count), country!, flying ? flyEyes : player.Eyes);
        else if (drawLivingDens)
        {
            livingDens ??= new Chaos.Dens.LivingDenRenderer(engine);
            count += livingDens.Write(orchardFacts.AsSpan(count), country!, world!.Dens, flying ? flyEyes : player.Eyes, world.Clock.Now);
        }
        return orchardFacts.AsSpan(0, count);
    }

    private void StepWorld(FpsInputFrame frame, float seconds)
    {
        if (BlockWalk is { } town)
        {
            world!.StepBackground(seconds);
            town.Rebase();
            if (flying) StepFlyCamera(frame, seconds);
            else player.Step(frame, seconds, town.Obstacles);
            return;
        }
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

        if (world!.Travel.IsActive)
        {
            if (world.Travel.IsSteppingDown)
                world.StepCrossings();
            else if (world.Travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                world.Travel.Step(seconds);
            if (!world.Travel.IsActive)
                CloseReliefMap();
            else if (world.IsReliefMapOpen)
                SyncOpenReliefMap();
            return;
        }

        if (flying)
        {
            world!.ConsumePlayerPush();
            world.Living.ClearPlayerStep();
            StepFlyCamera(frame, seconds);
            if (world.StepCubeGround(seconds, flyEyes, player.Looks.YawRadians, flying: true))
            {
                MoveStep aside = new() { SteppedAside = true };
                bodyMotion.Step(in aside, tuning.Speed, tuning.SprintSpeed ?? (tuning.Speed * 1.6f), seconds, default, player.Forward, handsHidden: true);
                countryArms?.Step(seconds, world.Armory, hidden: true);
            }
            return;
        }

        MoveStep bodyStep = new() { Grounded = player.Grounded };
        bool bodyMoved = false;
        if (world!.Play.HeldBy is null && (world.CubeGroundReady || !world.IsOnValley))
        {
            if (porteWalkIndex >= 0 && porteWalkPath is not null && world.IsOnValley && country is not null)
            {
                if (frame.Movement.LengthSquared() > 0.01f)
                {
                    porteWalkPath = null;
                    porteWalkIndex = -1;
                }
                else
                {
                    (double wx, _, double wz) = country.WorldFromLocal(player.Feet);
                    while (porteWalkIndex < porteWalkPath.Count)
                    {
                        Vector3 wp = porteWalkPath[porteWalkIndex];
                        double dx = wp.X - wx, dz = wp.Z - wz;
                        if (dx * dx + dz * dz <= 1.25 * 1.25) porteWalkIndex++;
                        else break;
                    }
                    if (porteWalkIndex >= porteWalkPath.Count)
                    {
                        porteWalkPath = null;
                        porteWalkIndex = -1;
                    }
                    else
                    {
                        Vector3 wp = porteWalkPath[porteWalkIndex];
                        float targetYaw = MathF.Atan2(wp.X - (float)wx, -(wp.Z - (float)wz)) * (180f / MathF.PI);
                        float delta = targetYaw - player.YawDegrees;
                        while (delta > 180f) delta -= 360f;
                        while (delta < -180f) delta += 360f;
                        float maxTurn = 140f * seconds;
                        player.LookBy(Math.Clamp(delta, -maxTurn, maxTurn), 0f);
                        frame = frame with { Movement = new(0, 1) };
                    }
                }
            }
            ReadOnlyMemory<CharacterObstacle> activeObstacles = world.Obstacles;
            double playerWorldX = 0, playerWorldZ = 0;
            bool onValley = world.IsOnValley;
            if (onValley && country is not null)
            {
                (playerWorldX, _, playerWorldZ) = country.WorldFromLocal(player.Feet);
                ReadOnlySpan<CharacterObstacle> townObstacles = country.ActiveTownObstacles(playerWorldX, playerWorldZ);
                if (!townObstacles.IsEmpty)
                {
                    int worldCount = world.Obstacles.Length;
                    int total = worldCount + townObstacles.Length;
                    if (combinedObstacles.Length < total) combinedObstacles = new CharacterObstacle[total];
                    world.Obstacles.Span.CopyTo(combinedObstacles);
                    townObstacles.CopyTo(combinedObstacles.AsSpan(worldCount));
                    activeObstacles = combinedObstacles.AsMemory(0, total);
                }
            }
            if (world.Cannons.MannedCannon is { } manned)
            {
                if (frame.Movement.LengthSquared() > 1e-4f)
                {
                    world.Cannons.AimBy(manned,
                        -frame.Movement.X * ChaosCannons.TraverseSpeedRad * seconds,
                        frame.Movement.Y * ChaosCannons.ElevateSpeedRad * seconds);
                    hudDirty = true;
                }
                frame = frame with { Movement = Vector2.Zero };
            }
            FpsInputFrame moveFrame = world.Casting.Movement(frame);
            if (world.Casting.Busy) player.CancelJump();
            Vector3 push = world.ConsumePlayerPush();
            push.Y = 0f;
            string recoveryPlace = world.RecoveryPlace;
            Vector3 placeOffset = world.SceneOffset(recoveryPlace);
            bool collidersPending = onValley
                ? !world.CubeGroundReady || (country is not null && !country.NearRing.CollidersReadyAround(playerWorldX, playerWorldZ, ChaosGround.CubeCarryRadius))
                : world.LoadedGround.Here is not { Stretch.Ready: true };
            player.Step(moveFrame, seconds, activeObstacles, shove: push,
                ground: world.Walk, place: recoveryPlace, placeOffset: placeOffset,
                collidersPending: collidersPending, groundRevision: world.RecoveryGroundRevision);
            if (player.LastRecovery is { } recovery)
            {
                world.Living.ClearPlayerStep();
                if (recovery.Moved)
                {
                    bodyMotion.Cut();
                    player.VisualOffset = ViewOffset.None;
                    world.LastNotice = "Freed from obstacle.";
                    hudDirty = true;
                }
                else if (recovery.FirstNotice)
                {
                    world.LastNotice = recovery.Outcome == RecoveryOutcome.Forbidden
                        ? "You cannot recover here."
                        : "You are stuck with no clear room nearby.";
                    hudDirty = true;
                }
            }
            else
            {
                bodyStep = player.LastStep;
                bodyMoved = true;
                world.Living.NotePlayerStep(in bodyStep);
            }
            if (player.Crouched != world.PlayerCrouches) world.ReshapePlayer(player.Size);
            Gaze aimGaze = player.Gaze;
            world.AimPlayerAttack(aimGaze.Forward, aimGaze.Eyes);
        }
        // Step BodyMotion from this tick's accepted MoveStep BEFORE world combat/contact resolution
        // (matching Crossroads' HoldingScene order) so settled blows and opt-in hitstop are never
        // decayed on the very same tick they fire, while held or unready frames stay completely frozen.
        if (bodyMoved)
        {
            Gaze stepGaze = player.Gaze;
            Doing? preDoing = world.TryDoingOf(world.Player);
            bool firearmSelected = world.Armory.Selected is "carbine" or "pistol" or "flint-pistol" or "flint-rifle";
            bool aimingNow = firearmSelected && !world.Casting.Occupied && input.Physical.Held(PointerButton.Secondary);
            float aimShare = aimingNow ? 1f : (countryArms?.AimShare ?? 0f);
            ActionCalm calm = ActionCalm.From(
                world.Armory.Grips,
                preDoing,
                aiming: aimShare,
                usingThing: world.Uses.Busy(world.Player),
                crouched: player.Crouched);
            bodyMotion.Step(
                in bodyStep,
                tuning.Speed,
                tuning.SprintSpeed ?? (tuning.Speed * 1.6f),
                seconds,
                in calm,
                stepGaze.Forward,
                IsArmsHiddenNow());
        }
        if (!world.StepCubeGround(seconds, player.Feet, player.Looks.YawRadians, flying: false)) return;
        Gaze postGaze = player.Gaze;
        world.Casting.Step(seconds, postGaze.Forward);
        countryArms?.Step(seconds, world.Armory, hideViewmodel, world.Casting, world.TryDoingOf(world.Player));
        world.Triggers.Step(seconds, postGaze);
        earlyPresses.Stepped(seconds);
    }

    private Refusal? WouldRefuseGroundDeed(Asked asked)
    {
        if (world is null || party is not null || BlockWalk is not null || flying || world.IsPackOrHotbarOpen)
            return new(RefusalKind.AgainstTheRules, "Not right now.");
        if (world.Play.HeldBy is string by)
            return by == ChaosWorld.NotReadyYet
                ? new(RefusalKind.NotReady, by)
                : new(RefusalKind.QuestionWaiting, $"The world is held by {by}.");
        if (world.Travel.IsActive || world.Crossings.HoldsWorld)
            return new(RefusalKind.QuestionWaiting, "Travelling.");
        return null;
    }

    private Refusal? AskGroundDeed(Asked asked)
    {
        if (WouldRefuseGroundDeed(asked) is Refusal no) return no;
        Gaze gaze = player.Gaze;
        switch (asked.Do)
        {
            case "use":
                world!.Look(gaze);
                world.Casting.Cancel();
                world.UsePointed();
                if (world.IsPackOrHotbarOpen)
                {
                    player.DropPendingActions();
                    packWasOpen = true;
                    SyncFocus();
                }
                hudDirty = true;
                return null;
            case "attack":
                if (world!.Casting.Selected)
                    world.Casting.BeginBuffered(ready: false, input.Controls, gaze.Forward);
                else world.Triggers.Press(primary: true, gaze);
                hudDirty = true;
                return null;
            case "melee":
                if (!world!.Casting.Selected) world.Triggers.Press(primary: false, gaze);
                hudDirty = true;
                return null;
            case "cast":
                world!.Casting.BeginBuffered(ready: false, input.Controls, gaze.Forward);
                hudDirty = true;
                return null;
            case "ready-cast":
                world!.Casting.BeginBuffered(ready: true, input.Controls, gaze.Forward);
                hudDirty = true;
                return null;
            case "reload":
                if (world!.Casting.Occupied)
                    notice = "Finish casting before reloading.";
                else if (world.Armory.IsReloading)
                {
                    world.Armory.CancelReload();
                    notice = "";
                }
                else
                    notice = world.Armory.BeginReload(world.Weapons) ?? "";
                countryArms?.SyncFromArmory(world.Armory);
                hudDirty = true;
                return null;
            case "jump":
                if (!world!.Casting.Busy)
                {
                    if (world.Cannons.MannedCannon is not null)
                    {
                        world.Cannons.LeaveManned();
                        hudDirty = true;
                    }
                    else
                    {
                        player.Jump();
                    }
                }
                return null;
            case "cannon-fire":
                if (world!.Cannons.MannedCannon is { } manned)
                {
                    world.Cannons.LightFuse(manned, world.Player);
                    hudDirty = true;
                }
                return null;
            default:
                return null;
        }
    }

    private void BufferWhileWaitingForGround(FpsInputFrame frame, PhysicalInputState keys)
    {
        world!.Casting.ReconcileHold(input.Controls);
        if (frame.JumpPressed)
            earlyPresses.Press(new Asked("jump"));
        if (frame.UsePressed)
            earlyPresses.Press(new Asked("use"));
        if (world!.Cannons.MannedCannon is not null)
        {
            if (keys.Pressed(PointerButton.Primary) || keys.Pressed(KeyboardControl.KeyU))
                earlyPresses.Press(new Asked("cannon-fire"));
            return;
        }
        if (world.Casting.PressedReady(input.Controls))
            earlyPresses.Press(new Asked("ready-cast"));
        else if (world.Casting.PressedCast(input.Controls))
            earlyPresses.Press(new Asked("cast"));
        if (!world.Casting.Selected)
        {
            if (keys.Pressed(PointerButton.Primary) || keys.Pressed(KeyboardControl.KeyU) || keys.Pressed(ControllerButton.Button7))
                earlyPresses.Press(new Asked("attack"));
            else if (keys.Pressed(PointerButton.Middle) || keys.Pressed(KeyboardControl.Enter))
                earlyPresses.Press(new Asked("melee"));
            else if (keys.Pressed(KeyboardControl.KeyR))
                earlyPresses.Press(new Asked("reload"));
        }
    }

    private ChaosReliefMap EnsureReliefMap() =>
        reliefMap ??= new ChaosReliefMap(engine, country!.Land, world!.ValleyMapBook);

    internal bool OpenReliefMap(bool allowDuringLoading = false)
    {
        if (world is null || country is null || party is not null || BlockWalk is not null)
            return false;
        if (!allowDuringLoading && world.Travel.HoldsLoading)
            return false;
        if (world.IsReliefMapOpen) return true;

        earlyPresses.Forget();
        world.Triggers.Clear();
        world.Casting.Folio.Close();
        world.Casting.Cancel();
        world.ClosePackAndHotbar();
        packWasOpen = false;
        player.DropPendingActions();
        reliefMapUi.ClearFocus();

        Vector3 playerWorldFeet = CurrentPlayerValleyWorldFeet();
        float yawRad = world.Travel.IsActive
            ? world.PlayerYawDegrees * MathF.PI / 180f
            : player.Looks.YawRadians;
        string localWeather = (world.IsOnValley || world.Travel.IsActive)
            ? country.WeatherSystem.KindNameAt(playerWorldFeet.X, playerWorldFeet.Z, world.Clock.Now)
            : country.Weather;
        ReliefMapIntel intel = world.BuildReliefMapIntel(playerWorldFeet, localWeather);

        world.IsReliefMapOpen = true;
        country.SetReliefMapMode(true);
        SyncFocus();
        EnsureReliefMap().Open(playerWorldFeet, yawRad, intel);
        hudDirty = true;
        lastHud = default;
        return true;
    }

    internal void CloseReliefMap()
    {
        if (world is null || !world.IsReliefMapOpen) return;
        reliefMap?.Close();
        reliefMapUi.ClearFocus();
        world.IsReliefMapOpen = false;
        country?.SetReliefMapMode(false);
        if (!world.Travel.IsActive && world.IsOnValley && country is not null)
        {
            country.Atmosphere.SyncWeather(
                country.WeatherSystem,
                flying ? flyEyes : player.Feet,
                country.OriginX,
                country.OriginZ,
                world.Clock.Now,
                world.Clock.Pace,
                0f,
                forceRefresh: true,
                underRoofNow: world.IsUnderRoof);
        }
        engine.CameraView.SetActiveCamera(player.Camera);
        player.DropPendingActions();
        SyncFocus();
        bodyMotion.Cut();
        player.VisualOffset = ViewOffset.None;
        player.SnapCut();
        ignoreLookFrames = 8;
        if (!world.Travel.IsActive)
        {
            double t = lastSampleTime > 0 ? lastSampleTime : 0;
            if (flying) player.PublishAt(flyEyes, t);
            else player.Publish(t, worldHeld: world.Play.HeldBy is not null);
        }
        hudDirty = true;
        lastHud = default;
    }

    private void SyncOpenReliefMap()
    {
        if (world is null || country is null || reliefMap is not { IsOpen: true } map) return;
        if (world.Travel.HasArrived || !world.Travel.IsActive)
            map.ClearDepartureStatus();
        Vector3 feet = CurrentPlayerValleyWorldFeet();
        float yawRad = world.Travel.IsActive
            ? world.PlayerYawDegrees * MathF.PI / 180f
            : player.Looks.YawRadians;
        string localWeather = (world.IsOnValley || world.Travel.IsActive)
            ? country.WeatherSystem.KindNameAt(feet.X, feet.Z, world.Clock.Now)
            : country.Weather;
        ReliefMapIntel intel = world.BuildReliefMapIntel(feet, localWeather);
        map.SyncTraveller(feet, yawRad, intel);
    }

    private GrainRoadPreview ResolveMapPreview(ChaosReliefMap map, string target, int option = 0)
    {
        if (!string.IsNullOrWhiteSpace(target))
            return world!.TravelRules.PlanGrainRoadTrip(targetQuery: target, selectedOption: option);
        if (ChaosReliefMapUi.PreviewForPicked(world!, map) is { } picked)
            return option != 0 ? picked.WithSelectedOption(option) : picked;
        return world!.TravelRules.PlanGrainRoadTrip(targetQuery: null, selectedOption: option);
    }

    private void DispatchMapDestination(ChaosReliefMap map, SurveyedPlace? picked, bool preserveExplicitSelection = false)
    {
        if (world is null || picked is null) return;
        GrainRoadPreview? preview = ChaosReliefMapUi.PreviewForPicked(world, map);
        if (preview is null || !preview.CanSetOut)
        {
            map.MarkPickAsSurveyOnly();
            map.SetStatus(preview?.Refusal ?? "Cannot travel there.");
            return;
        }

        if (!preserveExplicitSelection)
        {
            int fastest = preview.FastestEligibleOptionIndex();
            if (fastest != preview.SelectedOptionIndex)
                preview = preview.WithSelectedOption(fastest);
            map.SelectRouteOption(fastest, isExplicit: false);
        }

        bool wasActive = world.Travel.IsActive;
        string? why = world.StartOrRerouteMapTravel(preview, paused: false);
        if (why is not null)
        {
            map.MarkPickAsSurveyOnly();
            map.SetStatus(why);
            return;
        }

        map.MarkPickAsActiveDestination();
        map.SetDepartureStatus(preview.DestinationLabel);
        reliefMapUi.ClearFocus();
        if (!wasActive)
        {
            Vector3 feet = CurrentPlayerValleyWorldFeet();
            map.Camera.ReattachFollow(feet.X, feet.Z);
        }
        SyncOpenReliefMap();
    }

    private bool HandleReliefMapCameraAction(ChaosReliefMap map, in ReliefCameraAction action)
    {
        if (world is null) return false;
        bool dirty = false;

        if (action.ClearPickRequested && map.PickedPlace is not null)
        {
            map.ClearPick();
            dirty = true;
        }

        if (action.RecenterRequested)
        {
            map.RecenterOnTraveller();
            dirty = true;
        }

        if (action.PickAtScreenNormalized is Vector2 norm)
        {
            SurveyedPlace? clicked = map.PickScreen(norm);
            if (clicked is not null)
                DispatchMapDestination(map, clicked);
            dirty = true;
        }

        if (action.CloseRequested)
        {
            if (!world.Travel.IsActive && !world.Travel.IsSteppingDown)
            {
                CloseReliefMap();
                return true;
            }
            return dirty;
        }

        if (action.BackRequested)
        {
            if (reliefMapUi.FocusedActionId is not null)
            {
                reliefMapUi.ClearFocus();
                return true;
            }
            if (map.PickedPlace is not null)
            {
                map.ClearPick();
                return true;
            }
            if (!world.Travel.IsActive && !world.Travel.IsSteppingDown)
            {
                CloseReliefMap();
                return true;
            }
            return dirty;
        }

        if (action.ClearFocusRequested && reliefMapUi.FocusedActionId is not null)
        {
            reliefMapUi.ClearFocus();
            dirty = true;
        }

        GrainRoadPreview? pickedPreview = ChaosReliefMapUi.PreviewForPicked(world, map);
        if (action.FocusStep != 0 && reliefMapUi.MoveFocus(world, map, pickedPreview, action.FocusStep))
            dirty = true;

        if (action.PadPrimaryPressed)
        {
            if (reliefMapUi.FocusedActionId is string focused)
            {
                if (ExecuteReliefMapAction(map, focused, out bool wantClose))
                {
                    if (wantClose && !world.Travel.IsActive && !world.Travel.IsSteppingDown) CloseReliefMap();
                    return true;
                }
            }
            else
            {
                SurveyedPlace reticlePicked = map.PickWorld(map.Camera.FocusWorldX, map.Camera.FocusWorldZ);
                DispatchMapDestination(map, reticlePicked);
                dirty = true;
            }
        }

        if (action.PickAtCenterRequested)
        {
            map.PickWorld(map.Camera.FocusWorldX, map.Camera.FocusWorldZ);
            dirty = true;
        }

        if (action.SpacePressed)
        {
            if (world.Travel.IsActive)
            {
                if (world.Meetings.Offer is { Forced: false })
                {
                    if (ExecuteReliefMapAction(map, "pass", out _)) dirty = true;
                }
                else if (ToggleTravelPauseFromMap())
                {
                    dirty = true;
                }
            }
            else
            {
                map.PickWorld(map.Camera.FocusWorldX, map.Camera.FocusWorldZ);
                dirty = true;
            }
        }

        if (action.EnterPressed)
        {
            if (world.Meetings.Offer is not null && !world.Travel.IsSteppingDown)
            {
                if (ExecuteReliefMapAction(map, "meet", out _))
                    dirty = true;
            }
            else if (map.PickedPlace is null)
            {
                map.PickWorld(map.Camera.FocusWorldX, map.Camera.FocusWorldZ);
                dirty = true;
            }
            else if (pickedPreview is { CanSetOut: true })
            {
                if (ExecuteReliefMapAction(map, "set-out", out _))
                    dirty = true;
            }
        }

        if (world.Travel.IsActive && !world.Travel.IsSteppingDown)
        {
            if (action.WaitRequested && ExecuteReliefMapAction(map, "wait", out _)) dirty = true;
            if (action.ReverseRequested && ExecuteReliefMapAction(map, "reverse", out _)) dirty = true;
            if (action.StepDownRequested && ExecuteReliefMapAction(map, "step-down", out _)) dirty = true;
            if (action.SpeedPreset is double pb)
            {
                world.SetTravelPlayback(pb);
                dirty = true;
            }
        }

        return dirty;
    }

    private bool ToggleTravelPauseFromMap()
    {
        if (world is not { Travel.IsActive: true } || world.Travel.IsSteppingDown) return false;
        RoadTravel travel = world.Travel;
        if (travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
        {
            travel.Halt("Paused on the map.");
            return true;
        }
        if (!travel.HasArrived)
        {
            travel.Resume();
            return true;
        }
        return false;
    }

    private bool ExecuteReliefMapAction(ChaosReliefMap map, string actionId, out bool closeRequested, double? playbackOverride = null, string? partyIdOverride = null)
    {
        closeRequested = false;
        if (world is null) return false;

        if (actionId.StartsWith("speed:", StringComparison.Ordinal)
            && double.TryParse(actionId.AsSpan(6), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedSpeed))
        {
            if (world.Travel.IsActive && !world.Travel.IsSteppingDown)
            {
                world.SetTravelPlayback(parsedSpeed);
                return true;
            }
            return false;
        }

        switch (actionId)
        {
            case "close":
                if (!world.Travel.IsActive && !world.Travel.IsSteppingDown) closeRequested = true;
                return true;
            case "back":
                if (reliefMapUi.FocusedActionId is not null) reliefMapUi.ClearFocus();
                else if (map.PickedPlace is not null) map.ClearPick();
                else if (!world.Travel.IsActive && !world.Travel.IsSteppingDown) closeRequested = true;
                return true;
            case "recenter":
                map.RecenterOnTraveller();
                return true;
            case "north":
                map.ResetNorth();
                return true;
            case "edge-pan":
                map.ToggleEdgePan();
                return true;
            case "travel-mode":
                if (world.TravelRules.ToggleTravelMode(out string? modeRefusal))
                {
                    map.ClearHover();
                    map.SetStatus($"Travel mode: {world.TravelRules.TravelModeLabel}.");
                }
                else if (modeRefusal is not null)
                {
                    map.SetStatus(modeRefusal);
                }
                return true;
            case "pick-center":
                map.PickWorld(map.Camera.FocusWorldX, map.Camera.FocusWorldZ);
                return true;
            case "clear":
                map.ClearPick();
                return true;
            case "route-next":
            {
                GrainRoadPreview? preview = ChaosReliefMapUi.PreviewForPicked(world, map);
                if (preview is null || preview.OptionCount <= 1) return false;
                if (!map.HasExplicitRouteOption)
                    map.SelectRouteOption(preview.SelectedOptionIndex, isExplicit: false);
                map.CycleRouteOption(preview.OptionCount, 1);
                if (world.Travel.IsActive || map.PickIsActiveDestination)
                    DispatchMapDestination(map, map.PickedPlace, preserveExplicitSelection: true);
                return true;
            }
            case "set-out":
            {
                DispatchMapDestination(map, map.PickedPlace, preserveExplicitSelection: map.HasExplicitRouteOption);
                return true;
            }
            case "go-northbank" or "go-redgate":
            {
                string dest = actionId == "go-northbank" ? "northbank" : "redgate";
                bool wasActive = world.Travel.IsActive;
                GrainRoadPreview preview = ChaosReliefMapUi.PlanQuickEndpoint(world, dest);
                string? why = world.StartOrRerouteMapTravel(preview, paused: false);
                if (why is not null) map.SetStatus(why);
                else
                {
                    map.SetDepartureStatus(preview.DestinationLabel);
                    reliefMapUi.ClearFocus();
                    if (!wasActive)
                    {
                        Vector3 feet = CurrentPlayerValleyWorldFeet();
                        map.Camera.ReattachFollow(feet.X, feet.Z);
                    }
                    SyncOpenReliefMap();
                }
                return true;
            }
            case "halt":
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown) return false;
                if (world.Travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                    world.Travel.Halt("Paused on the map.");
                return true;
            case "resume":
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown || world.Travel.HasArrived) return false;
                world.Travel.Resume();
                return true;
            case "wait":
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown) return false;
                if (world.Travel.Phase == TravelPhase.Waiting) world.Travel.Halt("Stopped waiting.");
                else world.Travel.Wait();
                return true;
            case "reverse":
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown) return false;
                world.StopEscortingWagon();
                bool autoResume = world.Travel.Phase is TravelPhase.Moving or TravelPhase.Blocked or TravelPhase.Arrived;
                world.Travel.Reverse(resume: autoResume);
                map.ClearDepartureStatus();
                SyncOpenReliefMap();
                return true;
            case "escort-wagon":
            case "escort-party":
            {
                string partyId = actionId == "escort-party" && !string.IsNullOrWhiteSpace(partyIdOverride)
                    ? partyIdOverride
                    : ChaosMap.GrainWagonId;
                string partyLabel = partyId == ChaosMap.RoadBandId ? "the Ridge outriders" : "the grain wagon";
                if (string.Equals(world.WagonTrail.ActiveFollowPartyId, partyId, StringComparison.Ordinal))
                {
                    world.StopEscortingWagon();
                    map.SetStatus($"Stopped following {partyLabel}.");
                }
                else
                {
                    string? escortErr = world.StartFollowingParty(partyId);
                    if (escortErr is not null) map.SetStatus(escortErr);
                    else
                    {
                        map.SetStatus($"Following {partyLabel} while they stay in sight.");
                        Vector3 feet = CurrentPlayerValleyWorldFeet();
                        map.Camera.ReattachFollow(feet.X, feet.Z);
                        SyncOpenReliefMap();
                    }
                }
                return true;
            }
            case "speed":
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown) return false;
                if (playbackOverride is double pb && double.IsFinite(pb) && pb >= 0)
                    world.SetTravelPlayback(pb);
                return true;
            case "meet":
            {
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown || world.Meetings.Offer is null) return false;
                string? meetRefused = world.Meetings.Meet();
                if (meetRefused is not null) map.SetStatus(meetRefused);
                else
                {
                    map.SetStatus("Stepping down to meet the grain convoy — world time held.");
                    reliefMapUi.ClearFocus();
                }
                return true;
            }
            case "pass":
            {
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown || !world.Meetings.Pass()) return false;
                if (!world.Travel.HasArrived && world.Travel.Phase == TravelPhase.Paused)
                    world.Travel.Resume();
                map.SetStatus("Passed the grain wagon on the road.");
                reliefMapUi.ClearFocus();
                return true;
            }
            case "step-down":
                if (!world.Travel.IsActive || world.Travel.IsSteppingDown) return false;
                string? refused = world.Travel.StepDown();
                if (refused is not null) map.SetStatus(refused);
                else map.SetStatus("Loading ground — world time held.");
                return true;
            default:
                return false;
        }
    }

    private Vector3 CurrentPlayerValleyWorldFeet()
    {
        if (world is null || country is null) return Vector3.Zero;
        if (world.Travel.IsActive) return world.PlayerValleyWorldFeet();
        if (world.IsOnValley)
        {
            (double wx, double wy, double wz) = country.WorldFromLocal(flying ? flyEyes : player.Feet);
            return new Vector3((float)wx, (float)wy, (float)wz);
        }
        return world.Atlas.In(ChaosMap.Valley, world.Layout.WatchhouseDoor.At).Feet;
    }

    private bool HandleReliefMapPayloads(ReadOnlySpan<ProductInputEvent> events, out bool closeRequested)
    {
        closeRequested = false;
        if (world is null || reliefMap is not { IsOpen: true } map) return false;
        bool touched = false;
        foreach (ref readonly ProductInputEvent ev in events)
        {
            if (ev.Kind is not (InputEventKind.DirectProductPayload or InputEventKind.MappedProductPayload)) continue;
            if (!reliefMapUi.TryReadRequest(ev, out ReliefMapRequest? req) || req is null) continue;
            touched = true;
            switch (req.Act)
            {
                case "zoom":
                    map.Camera.ZoomBySteps(Math.Clamp(req.Steps, -6, 6));
                    map.PublishScene();
                    break;
                case "preset":
                    if (req.Id == "country")
                    {
                        map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -74f);
                        map.PublishScene();
                    }
                    else if (req.Id == "approach")
                    {
                        map.Camera.ZoomToDistance(ChaosReliefCamera.ApproachDistance);
                        map.PublishScene();
                    }
                    break;
                case "pick":
                    if (!string.IsNullOrWhiteSpace(req.Id)
                        && map.TryPickNamed(req.Id, focusCamera: req.Focus, out SurveyedPlace? picked)
                        && picked is not null)
                    {
                        DispatchMapDestination(map, picked);
                    }
                    break;
                case "route-option":
                    if (req.OptionIndex is int optIdx)
                    {
                        map.SelectRouteOption(optIdx, isExplicit: true);
                        if (map.PickedPlace is not null)
                            DispatchMapDestination(map, map.PickedPlace, preserveExplicitSelection: true);
                    }
                    break;
                case "hover-place":
                    if (!string.IsNullOrWhiteSpace(req.Id))
                        map.UpdateHoverNamed(req.Id, req.X ?? 0.5f, req.Y ?? 0.5f, world);
                    break;
                case "hover-clear":
                    map.ClearHover();
                    break;
                case "pointer-leave":
                    map.Camera.NotifyPointerLeave();
                    map.ClearHover();
                    break;
                default:
                    if (ExecuteReliefMapAction(map, req.Act, out bool wantClose, req.Playback, req.Id) && wantClose)
                        closeRequested = true;
                    break;
            }
        }
        return touched;
    }

    private static bool WasControllerButtonPressed(ReadOnlySpan<ProductInputEvent> events, ControllerButton button)
    {
        foreach (ref readonly ProductInputEvent ev in events)
            if (ev.Kind == InputEventKind.ControllerButton && ev.ControllerButton == button && ev.Edge == InputEdge.Pressed)
                return true;
        return false;
    }

    private bool HandlePackAndHotbarPayloads(ReadOnlySpan<ProductInputEvent> events)
    {
        if (party is not null || world is null || packPage is null || hotbarPage is null) return false;
        bool touched = false;
        foreach (ref readonly ProductInputEvent ev in events)
        {
            if (ev.Kind is not (InputEventKind.DirectProductPayload or InputEventKind.MappedProductPayload)) continue;
            if (packPage.Do(world.Search, ev, out Refusal? packRefused))
            {
                world.LastPackRefusal = packRefused;
                if (packRefused is not null) notice = packRefused.Why;
                world.SyncArmoryWithPack();
                touched = true;
            }
            else if (hotbarPage.Do(world.Arranging, ev, out Refusal? barRefused))
            {
                world.LastPackRefusal = barRefused;
                if (barRefused is not null) notice = barRefused.Why;
                world.SyncArmoryWithPack();
                touched = true;
            }
        }
        return touched;
    }

    private bool HandleOpenPackOrHotbarKeys(PhysicalInputState keys)
    {
        if (world is null) return false;
        if (world.Arranging.IsOpen)
        {
            Arranging bar = world.Arranging;
            if (keys.Pressed(KeyboardControl.KeyI) || keys.Pressed(KeyboardControl.Tab)) { world.ClosePackAndHotbar(); return true; }
            if (keys.Pressed(KeyboardControl.Backspace)) { bar.Back(); return true; }
            if (keys.Pressed(KeyboardControl.ArrowLeft)) { bar.Go(-1, 0); return true; }
            if (keys.Pressed(KeyboardControl.ArrowRight)) { bar.Go(1, 0); return true; }
            if (keys.Pressed(KeyboardControl.ArrowUp)) { bar.Go(0, -1); return true; }
            if (keys.Pressed(KeyboardControl.ArrowDown) || keys.Pressed(KeyboardControl.KeyX)) { bar.Go(0, 1); return true; }
            if (keys.Pressed(KeyboardControl.Space)) { world.LastPackRefusal = bar.PickUp(); return true; }
            if (keys.Pressed(KeyboardControl.Delete)) { world.LastPackRefusal = bar.Empty(); return true; }
            return false;
        }
        if (!world.Search.IsOpen) return false;
        Search search = world.Search;
        if (keys.Pressed(KeyboardControl.KeyI) || keys.Pressed(KeyboardControl.Tab)) { world.ClosePackAndHotbar(); return true; }
        if (keys.Pressed(KeyboardControl.Backspace)) { search.Back(); return true; }
        if (keys.Pressed(KeyboardControl.ArrowLeft)) { search.Go(-1, 0); world.LastPackRefusal = null; return true; }
        if (keys.Pressed(KeyboardControl.ArrowRight)) { search.Go(1, 0); world.LastPackRefusal = null; return true; }
        if (keys.Pressed(KeyboardControl.ArrowUp)) { search.Go(0, -1); world.LastPackRefusal = null; return true; }
        if (keys.Pressed(KeyboardControl.ArrowDown)) { search.Go(0, 1); world.LastPackRefusal = null; return true; }
        if (keys.Pressed(KeyboardControl.Space)) { world.LastPackRefusal = search.PickUp(); world.SyncArmoryWithPack(); return true; }
        if (keys.Pressed(KeyboardControl.KeyH)) { world.LastPackRefusal = search.PickUp(half: true); return true; }
        if (keys.Pressed(KeyboardControl.Minus)) { search.More(-1); return true; }
        if (keys.Pressed(KeyboardControl.Equal)) { search.More(1); return true; }
        if (keys.Pressed(KeyboardControl.KeyX)) { search.Turn(); world.LastPackRefusal = null; return true; }
        if (keys.Pressed(KeyboardControl.KeyZ)) { world.LastPackRefusal = search.Sort(); return true; }
        if (keys.Pressed(KeyboardControl.KeyG)) { search.NextFilter(1); return true; }
        if (keys.Pressed(KeyboardControl.KeyQ)) { search.NextFilter(-1); return true; }
        if (keys.Pressed(KeyboardControl.KeyF)) { search.Another(); return true; }
        if (keys.Pressed(KeyboardControl.KeyE)) { world.LastPackRefusal = search.Do(); world.SyncArmoryWithPack(); return true; }
        if (keys.Pressed(KeyboardControl.KeyB)) { world.LastPackRefusal = world.Arranging.Take(); return true; }
        return false;
    }

    private void HandleMannedCannonInput(PhysicalInputState keys, ChaosCannons.CannonUnit manned)
    {
        if (keys.Pressed(PointerButton.Primary) || keys.Pressed(KeyboardControl.KeyU))
        {
            world!.Cannons.LightFuse(manned, world.Player);
            hudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyR) || keys.Pressed(KeyboardControl.KeyX) || keys.Pressed(KeyboardControl.KeyZ) || keys.Pressed(PointerButton.Secondary))
        {
            world!.Cannons.CycleAmmo(manned);
            hudDirty = true;
        }
    }

    private void HandleCountryWeaponInput(PhysicalInputState keys)
    {
        for (int i = 0; i < 9; i++)
        {
            if (keys.Pressed(KeyboardControl.Digit1 + (uint)i))
            {
                world!.PressHotbarSlot(i + 1);
                countryArms?.SyncFromArmory(world.Armory);
                hudDirty = true;
            }
        }
        if (keys.Pressed(KeyboardControl.Digit0))
        {
            world!.PressHotbarSlot(10);
            countryArms?.SyncFromArmory(world.Armory);
            hudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyX)) { world!.Armory.Cycle(1); countryArms?.SyncFromArmory(world.Armory); hudDirty = true; }
        if (keys.Pressed(KeyboardControl.KeyZ)) { world!.Armory.Cycle(-1); countryArms?.SyncFromArmory(world.Armory); hudDirty = true; }
        if (keys.Pressed(KeyboardControl.KeyO) && !world!.Casting.Occupied)
        {
            (bool changed, _, string msg) = world!.Armory.ToggleBayonet();
            if (changed) countryArms?.TriggerBayonet();
            notice = msg;
            hudDirty = true;
        }
        if (keys.Pressed(KeyboardControl.KeyR))
        {
            if (world!.Casting.Occupied)
            {
                notice = "Finish casting before reloading.";
                hudDirty = true;
            }
            else if (world.Armory.IsReloading)
            {
                world.Armory.CancelReload();
                notice = "";
            }
            else
            {
                notice = world.Armory.BeginReload(world.Weapons) ?? "";
            }
            countryArms?.SyncFromArmory(world.Armory);
            hudDirty = true;
        }

        // Aim down sights with secondary. The separate guard key can
        // raise a pistol's free arm while the trigger hand is in use.
        bool firearm = world!.Armory.Selected is "pistol" or "flint-pistol" or "carbine" or "flint-rifle";
        bool guardHeld = countryArms?.Posed == "guard" || keys.Held(KeyboardControl.KeyQ) || keys.Held(ControllerButton.Button6)
            || (!firearm && keys.Held(PointerButton.Secondary));
        world.SetPlayerGuard(guardHeld && world.Armory.Grips.Sample(Hands.Right).IsDrawn);

        bool primary = keys.Pressed(PointerButton.Primary) || keys.Pressed(KeyboardControl.KeyU) || keys.Pressed(ControllerButton.Button7);
        bool melee = keys.Pressed(PointerButton.Middle) || keys.Pressed(KeyboardControl.Enter);
        if (primary || melee) world.Triggers.Press(primary, player.Gaze);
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
        bodyMotion.MoveOrigin();
        party?.Effects.Shift(delta);
        party?.Ball.Shift(delta);
        countryArms?.ShiftOrigin(delta);
        if (party is null) country!.Cottage?.ShowClosedDoor(country.OriginX, country.OriginZ);
        else party.Place();
        flyEyes += delta;
    }

    private void PublishUi()
    {
        values.Clear();

        if (party is not null)
        {
            bool porch = party.Door.Active || Vector3.Distance(player.Feet, party.Door.Approach) < 2;
            string blade = party.Bayonet.Mounted ? "MMB / Enter thrust   ·   O remove bayonet" : "MMB / Enter bash   ·   O fix bayonet";
            string help = !party.Help ? "" : party.Selected == FieldItem.Hands
                ? $"{(party.Action.Left ? "Left" : "Right")} hand   ·   O switch   ·   LMB / E / U use   ·   MMB / Enter throw   ·   Hold RMB / Q to aim, release to throw   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   H tips"
                : party.Selected == FieldItem.Spell
                ? $"Spell · {party.Spell.Hands}   ·   O change hands   ·   LMB / U quick   ·   MMB / Enter long   ·   Hold RMB / Q channel   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Fists
                ? $"Fists   ·   LMB / U jab and cross   ·   MMB / Enter hook   ·   RMB / Q / G guard   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : (party.Selected == FieldItem.Pistol || party.Reload.Active)
                ? $"Revolver   {party.Reload.Drum.Rounds} / 6   ·   LMB / U fire   ·   RMB / Q aim   ·   G guard   ·   MMB / Enter whip   ·   K reload / cancel   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected is FieldItem.FlintPistol or FieldItem.FlintRifle
                ? $"Flintlock {(party.Selected == FieldItem.FlintPistol ? "pistol" : "rifle")}   ·   LMB / U fire   ·   RMB / Q aim   ·   G guard   ·   {(party.Selected == FieldItem.FlintPistol ? "MMB / Enter whip" : blade)}   ·   K reload / cancel   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Pickaxe
                ? $"Pickaxe   ·   LMB / U swing or hold to repeat   ·   RMB / Q brace   ·   G guard   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Sledgehammer
                ? $"Sledgehammer   ·   LMB / U overhead crush   ·   MMB / Enter demolish sweep   ·   G guard   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Bomb
                ? $"Iron Bomb   ·   LMB / U throw   ·   Hold RMB / Q aim, release to throw   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   Z / X cycle   ·   H tips"
                : party.Selected == FieldItem.Sword
                ? $"Sabre   ·   LMB / U cut   ·   MMB / Enter thrust   ·   RMB / Q / G guard   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : porch
                ? $"{party.Selected}   ·   {(party.CarryingCarbine ? $"E latch / cancel   ·   {blade}" : "~ Studies for carbine")}   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   H tips   ·   ~ Studies"
                : party.Selected == FieldItem.Carbine
                ? $"Carbine   ·   LMB / U fire   ·   RMB / Q aim   ·   G guard   ·   {blade}   ·   K reload / cancel   ·   J {(party.Paused ? "resume" : "pause")}   ·   N step   ·   I inspect   ·   R stow   ·   Z / X cycle   ·   H tips"
                : $"{party.Selected}   ·   Z / X cycle   ·   I inspect   ·   RMB ready   ·   R stow   ·   P portraits   ·   E greet   ·   H tips   ·   ~ Studies";
            if (lastHud.Header == "party" && lastHud.Notice == help && lastHud.Saving == saves.Sign) return;
            lastHud = ("party", "", "", help, "", saves.Sign, "");
            page.Publish(values, values.Object(("worlds", SampleNotice.Write(values)), ("mode", values.String("party")),
                ("time", values.String("")), ("place", values.String("")), ("convoy", values.String("")),
                ("notice", values.String("")), ("prompt", values.String("")), ("saving", values.String(saves.Sign)),
                ("controls", values.String(help)), ("open", values.Boolean(false)),
                ("pack", values.Null()), ("filling", values.Null()), ("reliefMap", values.Null()), ("travel", values.Null()), ("hotbar", values.Array([]))));
            return;
        }

        if (world!.Casting.Folio.Open)
        {
            lastHud = default;
            page.Publish(values, values.Object(
                ("worlds", SampleNotice.Write(values)), ("mode", values.String("spells")),
                ("open", values.Boolean(true)), ("spells", world.Casting.Folio.Write(values, input.Controls))));
            return;
        }

        if (world.Travel.IsActive && !world.IsReliefMapOpen && country is not null)
            OpenReliefMap(allowDuringLoading: true);

        if (world.IsReliefMapOpen && reliefMap is { IsOpen: true } openMap)
        {
            TimeSpan mapNow = TimeSpan.FromSeconds(world.Clock.Now);
            bool liveClock = world.Travel.IsActive && world.Travel.Phase is TravelPhase.Moving or TravelPhase.Waiting;
            string clockText = liveClock
                ? FormattableString.Invariant($"Day {mapNow.Days}, {mapNow:hh\\:mm\\:ss}")
                : FormattableString.Invariant($"Day {mapNow.Days}, {mapNow:hh\\:mm\\:ss} · Paused");
            Vector3 mapAt = CurrentPlayerValleyWorldFeet();
            string weatherAt = (world.IsOnValley || world.Travel.IsActive)
                ? country!.WeatherSystem.KindNameAt(mapAt.X, mapAt.Z, world.Clock.Now)
                : country!.Weather;
            string mapNotice = string.IsNullOrEmpty(world.LastNotice) ? notice : world.LastNotice;
            page.Publish(values, values.Object(
                ("worlds", SampleNotice.Write(values)),
                ("mode", values.String("map")),
                ("time", values.String(clockText)),
                ("place", values.String(world.CurrentPlaceName)),
                ("convoy", values.String(world.PlayConvoyLine)),
                ("notice", values.String(mapNotice)),
                ("prompt", values.String("")),
                ("saving", values.String(saves.Sign)),
                ("controls", values.String("")),
                ("open", values.Boolean(true)),
                ("pack", values.Null()),
                ("filling", values.Null()),
                ("reliefMap", reliefMapUi.Write(values, openMap, world, clockText, weatherAt, mapNotice)),
                ("hotbar", values.Array([]))));
            return;
        }

        TimeSpan now = TimeSpan.FromSeconds(world!.Clock.Now);
        string travel = flying ? "FLYING" : (player.Grounded ? "Walking" : "Airborne");
        string header;
        string placeLine;
        string convoyLine;
        if (!world.IsOnValley)
        {
            header = FormattableString.Invariant($"Day {now.Days}, {now:hh\\:mm\\:ss} · {world.CurrentPlaceName} · {travel}");
            placeLine = world.CurrentPlaceSummary;
            convoyLine = world.PlayConvoyLine;
        }
        else
        {
            ChaosCountryReadout r = country!.Readout(flying ? flyEyes : player.Feet);
            header = FormattableString.Invariant(
                $"Day {now.Days}, {now:hh\\:mm\\:ss} · {world.CurrentPlaceName} ({r.NearestSiteName} {r.NearestSiteDistance:0} m) · {r.Column.Biome} / {r.Column.RockKind} · elev {r.WorldY:0.0} m · {travel}");
            placeLine = FormattableString.Invariant(
                $"{world.CurrentPlaceSummary} · 12.5cm {r.Near.EngineChunks}ch · 50cm {r.Mid.EngineChunks}ch · 2m {r.Far.EngineChunks}ch");
            convoyLine = FormattableString.Invariant(
                $"{world.PlayConvoyLine} · Weather: {r.Weather} · Gfx: {(r.MaxGraphics ? "MAX" : "Classic")} · Grass: {r.GrassMode} · Trees: {r.TreeMode}");
        }

        hudPublishCount++;
        SyncCastingNoticeTracking();
        string activeNotice = ComputeWorldNotice();
        bool magic = world.Casting.Selected && !world.IsPackOrHotbarOpen && world.Cannons.MannedCannon is null;
        string prompt = ComputeWorldPrompt();
        bool needsStow = world.Casting.RequiresStow;
        string spellKey = input.Controls.Label(needsStow ? PlayerCasting.Toggle : PlayerCasting.Weave);
        string spellHint = needsStow ? $"{spellKey} draw both hands for Beam"
            : $"{spellKey} cast · {input.Controls.Label(PlayerCasting.Prepare)} ready · {PlayerCasting.ToggleKey(input.Controls)} spell hands";
        HotbarHudSlot[] barSlots = magic ? world.Casting.Hud(input.Controls) : world.OnHotbarHud();
        string hotbarSig = string.Join('|', barSlots.Select(s => $"{s.KeyLabel}:{s.Text}:{s.Badge}:{s.Picture}:{s.WhyNot}:{(s.Chosen ? 1 : 0)}"));
        hotbarSig += $"|{world.Casting.Name}:{spellKey}";
        (string, string, string, string, string, string, string) nextHud = (header, placeLine, convoyLine, activeNotice, prompt, saves.Sign, hotbarSig);
        if (!world.IsPackOrHotbarOpen && nextHud == lastHud) return;
        lastHud = nextHud;

        Search? openSearch = world.Search.IsOpen ? world.Search : null;
        bool fillsOpen = world.Arranging.IsOpen;
        string packSaid = fillsOpen ? "" : world.LastPackRefusal?.Why ?? openSearch?.Stayed ?? "";
        string packKeys = openSearch is null ? ""
            : "Drag to move or drop onto hotbar · Right-click or Shift-drag to split · E use/equip · B send to hotbar · G / Q filter · Z sort · I / Tab close";
        string barSaid = fillsOpen ? world.LastPackRefusal?.Why ?? "" : "";
        string barKeys = fillsOpen ? "Drag or arrows to move · Space pick/place · Delete clear slot · Backspace / I done" : "";

        uint[] hotbarNodes = new uint[barSlots.Length];
        for (int i = 0; i < barSlots.Length; i++)
        {
            HotbarHudSlot slot = barSlots[i];
            hotbarNodes[i] = values.Object(
                ("place", values.Number(slot.Place)),
                ("key", values.String(slot.KeyLabel)),
                ("text", values.String(slot.Text)),
                ("badge", values.String(slot.Badge)),
                ("picture", values.String(slot.Picture)),
                ("whyNot", values.String(slot.WhyNot)),
                ("chosen", values.Boolean(slot.Chosen)),
                ("empty", values.Boolean(slot.Empty)));
        }

        page.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("mode", values.String("world")),
            ("time", values.String(header)),
            ("place", values.String(placeLine)),
            ("convoy", values.String(convoyLine)),
            ("notice", values.String(activeNotice)),
            ("prompt", values.String(prompt)),
            ("saving", values.String(saves.Sign)),
            ("controls", values.String($"{input.Controls.Label(SpellFolio.BookKey)} spellbook · Hold {input.Controls.Label(SpellFolio.WheelKey)} wheel · " +
                (magic ? PlayerCasting.Controls(input.Controls)
                : $"{spellHint} · LMB attack · RMB aim · Q guard · R reload · E use · M map · I pack · ~ menu"))),
            ("open", values.Boolean(world.IsPackOrHotbarOpen)),
            ("pack", packPage!.Write(values, openSearch, packSaid, packKeys)),
            ("filling", hotbarPage!.Write(values, world.Arranging, openSearch is not null, (_, place) => ChaosInventory.KeyLabelOf(place), barSaid, barKeys)),
            ("reliefMap", values.Null()),
            ("travel", values.Null()),
            ("spellShortcut", magic || world.Cannons.MannedCannon is not null || flying ? values.Null() :
                values.Object(("id", values.String(world.Casting.Name)), ("key", values.String(spellKey)))),
            ("hotbar", values.Array(hotbarNodes))));
    }

    internal string PublishedPrompt => lastHud.Prompt;
    internal string PublishedNotice => lastHud.Notice;
    internal int HudPublishCount => hudPublishCount;

    private void ResetCastingNoticeTracking()
    {
        castingHintNoticeVersion = world?.NoticeVersion ?? 0;
        wasCastingSelected = world is not null && world.Casting.Selected && !world.IsPackOrHotbarOpen && world.Cannons.MannedCannon is null;
        wasCastingOccupied = world?.Casting.Occupied ?? false;
        lastCastingSpell = world?.Casting.Name ?? "";
        lastCastingHands = world?.Casting.Hands ?? default;
    }

    private void SyncCastingNoticeTracking()
    {
        if (world is null) return;
        bool castingSelected = world.Casting.Selected && !world.IsPackOrHotbarOpen && world.Cannons.MannedCannon is null;
        bool castingOccupied = world.Casting.Occupied;
        string castingSpell = world.Casting.Name;
        CastHands castingHands = world.Casting.Hands;
        if ((castingSelected && !wasCastingSelected)
            || (castingOccupied && !wasCastingOccupied)
            || (castingSelected && (castingSpell != lastCastingSpell || castingHands != lastCastingHands)))
        {
            castingHintNoticeVersion = world.NoticeVersion;
        }
        wasCastingSelected = castingSelected;
        wasCastingOccupied = castingOccupied;
        lastCastingSpell = castingSpell;
        lastCastingHands = castingHands;
    }

    private string ComputeWorldNotice()
    {
        if (world is null) return notice;
        string worldNotice = string.IsNullOrEmpty(world.LastNotice) ? notice : world.LastNotice;
        bool magic = world.Casting.Selected && !world.IsPackOrHotbarOpen && world.Cannons.MannedCannon is null;
        if (!magic && !world.Casting.Occupied) return worldNotice;
        if (!string.IsNullOrEmpty(world.LastNotice) && world.NoticeVersion > castingHintNoticeVersion)
            return world.LastNotice;
        return world.Casting.Hint(input.Controls);
    }

    private string ComputeWorldPrompt()
    {
        if (world is null || world.IsPackOrHotbarOpen) return "";
        bool magic = world.Casting.Selected && world.Cannons.MannedCannon is null;
        if (magic || world.Casting.Occupied) return world.Prompt;
        string reloadStatus = world.Armory.ReloadStatus(world.Weapons);
        string prompt = reloadStatus.Length > 0 ? reloadStatus : world.Prompt;
        return prompt.Length > 0 ? prompt : world.Armory.ResumeHint;
    }
}
