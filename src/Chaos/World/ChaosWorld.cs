using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using Chaos.Dens;
using Chaos.Land;
using Chaos.Map;
using Chaos.Player;
using Chaos.Range;
using Chaos.Residents;
using RustyWorlds.Residents;
using Chaos.Saving;
using Chaos.Towns;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Interaction;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Holding;
using RustyWorlds.Hotbars;
using RustyWorlds.Living;
using RustyWorlds.Moving;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using RustyWorlds.Weather;

namespace Chaos.World;

/// <summary>Changes from an actor's base numbers and starting gear. Fate belongs to the ledger.</summary>
internal sealed record ActorKept(string? Pack = null, string? Laid = null,
    double? Health = null, ConditionState? Condition = null,
    double? MaxHealth = null, double? MaxBreath = null, double? MaxFocus = null);

/// <summary>Serializable combat posture (<see cref="Doing.State"/>, <see cref="Guard.State"/>, and exact spot) for one awake actor.</summary>
internal sealed record ActorFightState(ActorId Who, DoingState Doing, GuardState Guard, Spot? At = null);

/// <summary>Serializable beam-channel target lock so a restored channel still staggers on completion.</summary>
internal sealed record BeamedTargetSave(ActorId By, ActorId Met);

/// <summary>Serializable snapshot of fights under way: actor posture, active blows/casts/shots, player pressure, active beam locks, and pending player push.</summary>
internal sealed record FightSave(
    StrikesState Strikes,
    IReadOnlyList<ActorFightState>? Actors = null,
    PressureState? PlayerPressure = null,
    IReadOnlyList<BeamedTargetSave>? Beamed = null,
    Vector3 PendingPlayerPush = default);

/// <summary>Serializable snapshot of Chaos world state (saved as one consistent part).</summary>
internal sealed record ChaosSave(
    LedgerState<ActorKept, string> People,
    ThingsState Things,
    ClockState Clock,
    IReadOnlyList<JourneyState> Journeys,
    IReadOnlyList<PostEntry> Posts,
    GateTimes Gate,
    bool ConvoyDelivered,
    double? ConvoyArrivedAt,
    int Days,
    bool Crouched,
    IReadOnlyList<PatrolState>? Patrols = null,
    float PlayerPitchDegrees = 0,
    ulong Step = 0,
    ReportsSave? Reports = null,
    GrainEconomySave? Grain = null,
    bool ConvoyReturning = false,
    bool WagonAtNorthbank = false,
    PostsSave? PostsState = null,
    ulong Seed = ChaosVoxelCountry.DefaultSeed,
    IReadOnlyList<ChunkEditsSave>? VoxelEdits = null,
    ArmorySave? Armory = null,
    CaseState[]? LooseCases = null,
    bool RockHasShape = false,
    HotbarState? Hotbar = null,
    LitState[]? LitBombs = null,
    PorteHouseState[]? PorteHouses = null,
    PorteLifeSave? PorteLife = null,
    CannonSaveState[]? Cannons = null,
    PowderKegSaveState[]? PowderKegs = null,
    ZonesState? Zones = null,
    (int X, int Y, int Z)[]? PracticeCuts = null,
    TravelState? Travel = null,
    SpellSelections? Spells = null,
    FightSave? Fight = null,
    KnownRoadBlocksSave? KnownRoadBlocks = null,
    OnFootState? OnFoot = null,
    RecoveryState? Recovery = null,
    IReadOnlyList<RangePairState>? Ranges = null,
    MeetingOffer? Meeting = null,
    int? PassedConvoyId = null,
    IReadOnlyList<ChasedNoticeSave>? ChasedNotices = null,
    IReadOnlyList<string>? HostileWatchers = null,
    IReadOnlyList<FieldRoadState>? FieldRoads = null,
    ChaosTravelMode TravelMode = ChaosTravelMode.Foot,
    IReadOnlyList<SightingWatchState>? Sightings = null,
    TracesState? RoadTraces = null,
    WagonTrailState? WagonTrail = null,
    RoadBandSave? RoadBand = null,
    int? PassedBandRun = null,
    IReadOnlyList<DrawnPerson>? ValleyDrawn = null,
    DenSimulationSave? Dens = null);

/// <summary>
/// Owns the Chaos world simulation: single world clock, places, loaded ground pieces, residents,
/// Northbank-to-Redgate grain convoy, doors/signposts, inventory containers, interactions, combat/range, and save/load state.
/// </summary>
internal sealed class ChaosWorld : IActorMaker<ActorKept, string>, IRosterRules, ICrossingRules, ITimeRules, IUseRules, IHarmRules, IStrikeRules, IDisposable
{
    /// <summary>World seconds per play second. Kept as one constant until Patch chooses the final pace.</summary>
    internal const double ClockPace = 1;

    /// <summary>Origin rebase quantum matching the 64 m outer voxel ring (also multiples of 16 m mid and 4 m near chunks).</summary>
    internal const long OriginQuantum = 64;

    /// <summary>Rebase threshold in metres (191 triggers at 192 m = 3 × 64 m).</summary>
    internal const float OriginWithin = 191;

    /// <summary>Pairwise contact watch between the travelling player and the grain convoy.</summary>
    internal const string ConvoyContactWatchId = "player:grain-wagon:contact";

    /// <summary>Pairwise contact watch between the travelling player and the Ridge Outriders.</summary>
    internal const string BandContactWatchId = "player:road-band:contact";
    internal const double ConvoyContactRangeMetres = 6.0;
    internal const double ConvoyExitRangeMetres = 8.0;

    private static readonly Vector3 DoorSize = new(1.2f, 2.1f, .12f);
    private static readonly Vector3 SignSize = new(1.4f, 2.1f, .14f);
    private static readonly Vector3 BagSize = new(.42f, .28f, .34f);
    private static readonly Shape DoorShape = new(new Extent(-DoorSize / 2, DoorSize / 2)) { Facing = -Vector3.UnitZ };
    private static readonly Shape SignShape = new(new Extent(-SignSize / 2, SignSize / 2)) { Facing = -Vector3.UnitZ };
    private static readonly Shape BagShape = new(new Extent(new(-BagSize.X / 2, 0, -BagSize.Z / 2), new(BagSize.X / 2, BagSize.Y, BagSize.Z / 2)));
    private static readonly Color Oak = new(.36f, .24f, .14f, 1), SignTimber = new(.52f, .40f, .22f, 1), ChestTrim = new(.76f, .60f, .26f, 1), SatchelLeather = new(.46f, .30f, .16f, 1);

    private readonly IEngineContext engine;
    private readonly BoxWorld boxes;
    private readonly EntityStore store = new();
    private readonly ClosedWays closedWays = new();
    private readonly ShutDoors shutDoors;
    private readonly Grounds grounds;
    private readonly ChaosGround ground;
    private readonly Edges edges;
    private readonly SceneOrigin origin;
    private readonly ClearSpots spots;
    private readonly People usablePeople;
    private readonly Doorways doorways;
    private readonly ChaosGoods goods;
    private readonly List<Thing> drawnThings = [];
    private readonly List<CharacterObstacle> obstaclesBuffer = [];
    private readonly List<ActorId> leavingActors = [];
    private readonly List<ActorId> awakeBuffer = [];
    private readonly List<InteractionCandidate> strikeReachBuffer = [];
    private readonly HitSteps<BlowAt> strikeSteps = new();
    private readonly GuardValues guardValues = new();
    private readonly ReelValues personReels = new() { Flinches = 0.3f, Staggers = 0.9f };
    private readonly PressureValues duelPressure = new() { Pause = 2f, AtOnce = 2, Knows = 5f, UnknownLast = true, FirstMisses = true };
    private Gaze lastPlayerGaze = new(Vector3.UnitY, -Vector3.UnitZ);
    private string? lastPlayerMeleeName;
    private Hands lastPlayerMeleeHands;
    private bool lastPlayerMeleeContacted;
    private bool playerGuardHeld;
    private Vector3 pendingPlayerPush;
    private bool deferDueDensToLiveStep;
    private readonly List<string> warned = [];
    private readonly BodySize crouchedSize;
    private readonly float eyeBelowTop;
    private readonly double pace;
    private readonly List<Placing> activeValleyPlacings = [];
    private double lastWindowSyncX = double.NaN;
    private double lastWindowSyncZ = double.NaN;
    private CharacterObstacle[] obstacles = [];
    private Action<WorldOriginCommitReceipt>? onOriginMoved;
    private Action<(int X, int Y, int Z, ushort Slot)[]>? onBridgeCubesCleared;
    private Action<(int X, int Y, int Z)[]>? onBridgeCubesRestored;
    private Action<Vector3>? movePlayerOrigin;
    private Action<Vector3, float>? placePlayer;
    private readonly PorteHouseState[]? initialPorteHouses;
    private Func<PorteHouseState[]?>? capturePorteHouses;
    private FightSave? pendingFightRestore;
    private LitState[]? pendingLitBombsRestore;
    private Spot? landingPlayerSpot;
    private bool crossing;
    private bool wakingPlayerForTravel;
    private ulong step;
    private ulong recoveryGroundBump;
    private int originRebases;
    private ChaosPeopleCatalog? peopleCatalog;
    private ChaosPersonRenderer? personRenderer;
    private DenSmokeSource[] denSmokeScratch = new DenSmokeSource[32];
    private DenCombatTarget[] denTargetScratch = new DenCombatTarget[48];
    private double playerSeizedUntil;

    internal DenSimulation Dens { get; }
    internal bool IsPlayerSeizedByDen => Clock.Now < playerSeizedUntil;

    internal ChaosPeopleBench PeopleBench { get; } = new();

    internal void ClearPeopleBench()
    {
        PeopleBench.Clear();
        if (personRenderer is not null) personRenderer.ForcedLod = null;
    }

    internal ChaosPeopleCatalog EnsurePeopleCatalog() =>
        peopleCatalog ??= ChaosPeopleCatalog.Load(engine);

    internal ChaosPersonRenderer EnsurePersonRenderer() =>
        personRenderer ??= new ChaosPersonRenderer(engine, boxes, EnsurePeopleCatalog());

    internal string DisplayName(string originName) =>
        Porte?.DisplayNameOf(originName)
        ?? ValleyCast?.DisplayNameOf(originName)
        ?? ChaosPeople.DisplayName(originName);

    internal string SideOf(ActorOrigin origin) =>
        origin.Place == ChaosMap.WinterPorte ? "porte" : SideOf(origin.Name);

    internal string SideOf(string originName) =>
        Porte?.HasResident(originName) == true ? "porte"
        : ValleyCast?.AllegianceOf(originName)
        ?? ChaosPeople.SideOf(originName);

    internal ChaosWorld(
        IEngineContext engine,
        PlayerTuning tuning,
        ChaosSave? saved = null,
        int loadsIn = 1,
        double pace = ClockPace,
        GateTimes gateTimes = default,
        BramSchedule bramSchedule = default,
        ChaosGrainTuning? grainTuning = null,
        ChaosPostTuning? postTuning = null,
        ChaosLand? land = null,
        ulong seed = ChaosVoxelCountry.DefaultSeed)
    {
        this.engine = engine;
        this.pace = pace;
        initialPorteHouses = saved?.PorteHouses;
        crouchedSize = new(tuning.Radius, tuning.CrouchedHeight);
        eyeBelowTop = tuning.EyeBelowTop;
        Land = land ?? ChaosLand.Generate(saved?.Seed ?? seed);
        if (saved?.VoxelEdits is { Count: > 0 } savedEdits)
        {
            Land.ImportChunkEdits(savedEdits);
            if (!saved.RockHasShape) ChaosRockCrater.SettleOld(Land);
        }
        Layout = new ChaosValleyLayout(Land);
        OpenGround = new ChaosOpenGround(Land, Layout);
        FieldNetwork = new FieldNetwork(engine.Spatial, OpenGround, roads: Layout.TravelNetwork);

        boxes = new BoxWorld(engine, [], createDefaultLights: false);
        shutDoors = new ShutDoors(closedWays);
        Walk = new WalkGround(new Barriers(engine.Spatial, Session, shutDoors));
        Atlas = Layout.BuildAtlas();
        Play = new PlayTime();

        store.Register(EngineComponentTypes.Transform);
        goods = new ChaosGoods(store, warned.Add);
        Ledger = new Ledger<ActorKept, string>(this);
        if (saved is not null) Ledger.Restore(saved.People);

        PlayerOnFoot = saved?.OnFoot ?? new OnFootState(saved?.Crouched == true ? CharacterStance.Crouched : CharacterStance.Standing, StandWaits: false);
        PlayerCrouches = PlayerOnFoot.Stance == CharacterStance.Crouched;
        PlayerRecovery = saved?.Recovery;
        PlayerPitchDegrees = saved?.PlayerPitchDegrees ?? 0;
        Days = saved?.Days ?? 0;
        step = saved?.Step ?? 0;
        double startClock = saved?.Clock.Now ?? 12 * 3600;
        Dens = new DenSimulation(Land, startClock, saved?.Dens);
        Roster = new Roster(store, Ledger, this, startClock);
        Harm = new Harm(Ledger, Roster, this);
        Player = Ledger.Know(ActorOrigin.Named("player"));
        Living = new ChaosLiving(this, pace);
        if (saved?.Zones is { } zones) Living.Restore(zones);
        Weapons = new ChaosWeaponTable(engine);
        SoldierBlows = new ChaosSoldierBlowTable(engine);
        SoldierMoves = new ChaosSoldierMoveTable(engine);
        Armory = new ChaosArmory(saved?.Armory, new PlayerArmoryPack(this));
        Range = new ChaosRange(Land, boxes, Ledger, Roster);
        Spells = new(this);
        Casting = new(this, saved?.Spells);
        Armory.OnStowMagic = Casting.Cancel;
        Triggers = new(this);
        Mage = new(this, saved?.PracticeCuts);
        SpellView = new(engine, boxes, this);
        Cargo = new LooseCargo(engine, Session, Land, saved?.LooseCases);
        Melee = new MeleeContacts(this);
        Bombs = new ThrownBombs(this);
        Powder = new PowderShots(this, engine.Voxel);
        Blows = new ChaosStrikeLog();
        Strikes = new Strikes(Ledger, Roster, Harm, Walk.Barriers, this);
        Blasts = new Blasts(Strikes, Bombs);
        Bombs.Bind(Blasts);
        pendingFightRestore = saved?.Fight;
        pendingLitBombsRestore = saved?.LitBombs;
        Cannons = new ChaosCannons(engine, this, saved?.Cannons);
        Kegs = new ChaosPowderKegs(engine, this, saved?.PowderKegs);

        Things = new Things(store, this, warned.Add) { Floor = Walk, Makes = MakeDroppedBag };
        Ownership = new Ownership(Things, Ledger, goods.Marks, new ChaosOwnerRules(this));
        goods.Ownership = Ownership;
        if (saved is not null) Things.Restore(saved.Things);
        Contents = new Contents(Things, Ledger, Roster, goods.Containers, goods)
        {
            Ownership = Ownership,
            InARow = ChaosGoods.PackColumns,
            AtLeast = 12,
            JoinsWithin = 0.8f,
        };

        grounds = new Grounds(Atlas, engine.WorldOrigin);
        ground = new ChaosGround(Layout, boxes, grounds, Atlas, Walk, shutDoors, Living, OnPartLoaded, () => Things) { LoadsIn = 1 };

        // Whenever ground is loaded, ask the physical cubes/ceilings overhead so blasting a roof lets the rain in.
        Atlas.SpotFirst(ChaosMap.Roof, (in Spot at, out bool roof) =>
        {
            roof = false;
            if (grounds.GroundAt(at) != Ground.Ready) return false;
            Vector3 head = Roster.InScene(at.Place, at.Feet) + Vector3.UnitY * ChaosPeople.PersonSize.Height;
            roof = Walk.Barriers.Stops(Reaching.Look, head, head + Vector3.UnitY * 12);
            return true;
        });

        ValleyCast = new ChaosValleyCast(engine, EnsurePeopleCatalog(), Layout, Ledger, saved?.ValleyDrawn);

        People = new ChaosPeople(
            Layout, Ledger, Roster, ground, Player, pace,
            isOnRoad: who => Convoy is not null && Convoy.IsOnConvoy(who),
            onPostChanged: (post, _, nowHolder, at) =>
            {
                if (nowHolder is not ActorId holder) return;
                if (post == ChaosPeople.NorthbankFactorPost)
                {
                    Reports?.OnFactorChanged(Ledger.OriginOf(holder).Name, at);
                    Grain?.NotifyDispatchReady(at);
                }
                else if (post == ChaosPeople.ValleyCarterPost)
                {
                    Grain?.NotifyDispatchReady(at);
                }
            },
            postTuning: postTuning,
            resolveName: DisplayName);
        if (saved is not null)
        {
            People.RestorePostsState(saved.Posts, saved.PostsState);
            People.RestorePatrols(Ledger, saved.Patrols);
        }

        Porte = new ChaosPorteLife(
            engine,
            Land,
            boxes,
            Atlas,
            Ledger,
            Roster,
            Walk,
            Living,
            Player,
            EnsurePeopleCatalog(),
            EnsurePersonRenderer,
            readClock: () => Clock?.Now ?? startClock,
            readPlayed: () => Clock?.Played ?? 0,
            readRaining: IsRainingAtPorte,
            saved: saved?.PorteLife);

        usablePeople = new People(Roster, new BodySize(.3f, .3f), who => Ledger.OriginOf(who).Name);
        doorways = new Doorways(closedWays, Things, usablePeople, Walk.Barriers, ChaosMap.Valley);
        Uses = new Uses(Ledger, Roster, Walk.Barriers, this, Things, usablePeople) { Ownership = Ownership, Play = Play };
        Pointing = new Pointing(Uses, Player);
        Sight = new Sight(new ChaosSightRules(this), Walk);
        Actions = new Actions(Sight, _ => { }, () => Sight.Look(lastPlayerGaze, Clock?.Now ?? startClock)) { Time = Play };
        Search = new Search(Uses, Contents, Player, Actions.Ask)
        {
            Filters =
            [
                new("Weapons", static lot => ChaosGoods.IsWeapon(lot.Item)),
                new("Ammo", static lot => ChaosGoods.IsAmmo(lot.Item)),
                new("Supplies", static lot => lot.Item == ChaosGoods.Bandage.Id || lot.Item == ChaosGoods.Hardtack.Id),
                new("Cargo", static lot => lot.Item == ChaosGoods.Grain.Id),
            ],
        };
        UseKey = new UseKey(Uses, Pointing, Player, Actions.Ask) { Search = Search };
        UseActions = new UseActions(Actions, Sight, Uses, UseKey, Player, Search);
        PackPlaces = new PackPlaces(Actions, UseActions, Uses, Player);
        _ = new PackOrder(Actions, UseActions, Contents, Search);
        Hotbar = new Hotbar(ChaosGoods.HotbarSlots, asked => LastPackRefusal = Actions.Ask(asked), Actions.WouldRefuse, saved?.Hotbar ?? ChaosInventory.DefaultHotbar())
        {
            Pack = PackPlaces,
            GoesInHand = ChaosInventory.GoesInHand,
        };
        Arranging = new Arranging(new ArrangedRow("the hotbar", Hotbar))
        {
            Search = Search,
            Call = ChaosInventory.CallHotbar,
            Picture = ChaosInventory.PictureOf,
        };
        PackWords = new ChaosPackWords(this);
        ValleyMapBook = new ChaosMapBook(Land, Layout, ReadPlayerValleyMapPlace);
        Play.Screen("your pack", () => IsPackOrHotbarOpen, () => Behind.GoesOn);
        Play.Screen("spellbook", () => Casting.Folio.Screen == SpellScreen.Book, Behind.Held);
        Play.Changes("spell wheel", () => Casting.Folio.Screen == SpellScreen.Wheel ? SpellFolio.WheelSpeed : 1);
        Play.Screen("the map", () => IsReliefMapOpen, () => Behind.Held);

        RoadTraces = new Traces(EvaluateRoadTrackSurvival);
        if (saved?.RoadTraces is { } savedRoadTraces)
            RoadTraces.Restore(savedRoadTraces);

        Reports = new ChaosReports(
            saved?.Reports,
            startClock,
            pace,
            Layout.GrainRoad.Length,
            bramSchedule,
            post => People.HolderOriginName(post),
            (sacks, orderedAt) => Grain!.QueueReplacement(sacks, orderedAt),
            resolveName: DisplayName)
        {
            NorthbankDepotSpot = Layout.GrainRoad.At(0),
        };
        Uniforms = new Uniforms(Reports.Knowledge, new ChaosUniformRules(this));
        Witnesses = new TakingWitnesses(
            Roster,
            Walk.Barriers,
            Uniforms,
            who => Ledger.Knows(who) ? Ledger.OriginOf(who).Name : null,
            owner => owner.Group ?? (owner.Person is ActorId p && Ledger.Knows(p) ? Ledger.OriginOf(p).Name : null),
            () => Clock?.Now ?? startClock,
            ownership: Ownership,
            personOf: ResolvePersonByOrigin,
            canWitness: (watcher, _) => !Ledger.OriginOf(watcher).Name.StartsWith("range-soldier-", StringComparison.Ordinal));
        Convoy = new ChaosConvoy(
            Layout, Ledger, Roster, Atlas, ground, Walk, Things, Contents, Uses, Ownership, goods, doorways, pace,
            saved?.Gate ?? gateTimes,
            note => LastNotice = note,
            () => Player,
            at => GroundAt(at) == Ground.Ready,
            getDispatchCrew: () => People.DispatchCrew(),
            onUnloaded: (went, at, driverOrigin) =>
            {
                int convoyId = Grain!.ActiveConvoyId;
                Grain.RecordDelivery(convoyId, went, at);
                Reports.OnUnloaded(convoyId, went, at, driverOrigin);
            },
            onReturnedHome: (at, returningCrew) =>
            {
                if (People.Posts.Holder(ChaosPeople.NorthbankFactorPost) is ActorId factor && Ledger.FateOf(factor) == Fate.Alive)
                {
                    foreach (ActorId member in returningCrew)
                        if (Ledger.FateOf(member) == Fate.Alive)
                            Witnesses.TellOn(member, factor, Player);
                }
                Grain!.NotifyWagonHome(at);
            },
            onPlayerObservedWagon: (remaining, at) => Reports.PlayerObservedWagon(remaining, at),
            getPursuitGoal: who => NoticingRules!.PursuitGoalFor(who),
            isPlayerTravelling: () => Travel?.IsActive == true,
            onGateOpened: () =>
            {
                Travel?.TryAgain(ChaosMap.WestGateOutsideId);
                Travel?.TryAgain(ChaosMap.WestGateInsideId);
            },
            onGateChanged: () => Ranges?.Refresh(),
            onConvoyEnded: () => Ranges?.Refresh(ChaosMap.GrainWagonId),
            getLandingPlayerSpot: () => landingPlayerSpot,
            resolveName: DisplayName);

        Grain = new ChaosGrainEconomy(
            saved?.Grain,
            grainTuning,
            startClock,
            pace,
            Layout.GrainRoad.Length,
            () => People.Posts.Holder(ChaosPeople.NorthbankFactorPost) is not null,
            () => Convoy.IsWagonHome,
            want => Convoy.ConsumeFromGranary(want),
            (convoyId, load, at, isReplacement) =>
            {
                if (!Convoy.DispatchNext(load, at)) return false;
                Reports.OnDispatched(convoyId, load, at, Convoy.ActiveDriverOrigin, isReplacement);
                return true;
            },
            note =>
            {
                if (Atlas.Within(PlayerSpot.Place, ChaosMap.Redgate) || PlayerSpot.Place == ChaosMap.Granary)
                    LastNotice = note;
            },
            describePosts: () => People.DescribePosts());

        edges = new Edges(Atlas, Roster,
            new AsTheyEnter("announce arrival", edge =>
            {
                if (edge.Who != Player || edge.From is null) return;
                string called = Atlas.Ask(ChaosMap.Called, new Spot(edge.Place.Name, default));
                string around = edge.Place.Around is Place outer ? Atlas.Ask(ChaosMap.Called, new Spot(outer.Name, default)) : "";
                if (called != around)
                {
                    LastNotice = $"You enter {called}.";
                    bool fromRoof = Atlas.Ask(ChaosMap.Roof, new Spot(edge.From.Name, default));
                    bool toRoof = Atlas.Ask(ChaosMap.Roof, new Spot(edge.Place.Name, default));
                    OnAutosaveReason?.Invoke(fromRoof != toRoof ? ChaosSaves.InOrOut : ChaosSaves.Arriving);
                }
            }),
            new AsTheyLeave("announce departure", edge =>
            {
                if (edge.Who != Player || edge.From is null) return;
                string called = Atlas.Ask(ChaosMap.Called, new Spot(edge.Place.Name, default));
                string around = edge.Place.Around is Place outer ? Atlas.Ask(ChaosMap.Called, new Spot(outer.Name, default)) : "";
                if (called != around && edge.To == edge.Place.Around)
                {
                    LastNotice = $"You leave {called}.";
                    bool fromRoof = Atlas.Ask(ChaosMap.Roof, new Spot(edge.Place.Name, default));
                    bool toRoof = Atlas.Ask(ChaosMap.Roof, new Spot(edge.To.Name, default));
                    if (fromRoof != toRoof) OnAutosaveReason?.Invoke(ChaosSaves.InOrOut);
                }
            }));

        origin = new SceneOrigin(grounds, Session, Roster,
            new AlsoMoves("world boxes", moved => boxes.Follow(moved.LocalDelta)),
            new AlsoMoves("navigation grids", moved => ground.MoveOrigin(moved.LocalDelta)),
            new AlsoMoves("things and uses", moved =>
            {
                Things.OriginMoved();
                Uses.MoveOrigin(moved.LocalDelta);
                Notices?.MoveOrigin(moved.LocalDelta);
                NoticingRules?.MoveOrigin(moved.LocalDelta);
            }),
            new AlsoMoves("voxel country rings", moved =>
            {
                Cargo.Rebase(moved);
                Melee.Rebase(moved.LocalDelta);
                Porte.ShiftOrigin(moved.LocalDelta);
                personRenderer?.ShiftOrigin(moved.LocalDelta);
                originRebases++;
                onOriginMoved?.Invoke(moved);
            }),
            new AlsoMoves("player body", moved => movePlayerOrigin?.Invoke(moved.LocalDelta)));

        spots = new ClearSpots(Atlas, Roster, Walk)
        {
            OpenGround = at => Atlas.Ask(ChaosMap.Open, at) ? 0 : null,
            Accepts = (who, at) => !ground.InABox(at)
                && (who != Player || Travel?.IsSteppingDown != true
                    || !Atlas.Together(at.Place, ChaosMap.Valley)
                    || (Atlas.In(ChaosMap.Valley, at) is Spot stepValleyAt
                        && Land.ColumnAt(stepValleyAt.Feet.X, stepValleyAt.Feet.Z).CanStandDry
                        && !Land.Structures.HasStaticObstacleAt(stepValleyAt.Feet.X, stepValleyAt.Feet.Y, stepValleyAt.Feet.Z)
                        && !Land.IsRoadCratered(stepValleyAt.Feet.X, stepValleyAt.Feet.Z, stepValleyAt.Feet.Y)))
                && (who != Player || Meetings?.IsLanding != true
                    || (Atlas.Together(at.Place, ChaosMap.Valley)
                        && Atlas.In(ChaosMap.Valley, at) is Spot valleyAt
                        && !Land.ColumnAt(valleyAt.Feet.X, valleyAt.Feet.Z).IsUnderWater
                        && Meetings!.IsOnApproachSide(valleyAt, minClearance: 1.5f)
                        && Convoy.ClearOfComingWagon(at, ChaosPeople.PersonSize.Radius, Clock!.Now))),
        };

        // Do not pass SceneOrigin into Crossings so origin only ever stands on 64 m multiples (prepared explicitly on arrival/load).
        Crossings = new Crossings(Player, Atlas, Roster, edges, this) { OriginWithin = OriginWithin };
        Play.Holds(NotReadyYet, () => WaitsForCubeGround);
        Play.Holds("the way there", () => Travel?.HoldsLoading ?? Crossings.HoldsWorld);
        Play.Holds("travelling", () => Travel?.HoldsPlay == true);

        // Gates settle before road travel and journeys on the exact same moment, matching travel.md and journeys.md.
        Clock = new Clock(this,
        [
            new Steady("people", Living.Live),
            new Due("effects", () => Bodies.Next, Bodies.Happen),
            new Due("zones", () => Zones.Next, Zones.Happen),
            new Due("absent-crew", Living.NextVisit, Living.VisitCrew),
            new Due("west-gate-shut", () => Convoy.Gate.Shuts, _ => Convoy.ApplyScheduledShut()),
            new Due("west-gate-open", () => Convoy.Gate.Opens, _ => Convoy.ApplyScheduledOpen()),
            new Due("travel", () => Travel?.NextAt, at => Travel!.SettleAt(at)),
            new Due("travel-crater", () => TravelRules?.NextCraterHitAt, at => TravelRules!.HandleCraterAt(at)),
            new Due("road-crater", () => Convoy.NextCraterHitAt, Convoy.ApplyCraterHalt),
            new Due("journeys", () => Convoy.Journeys.NextAt, Convoy.Journeys.SettleAt),
            new Due("ranges", () => Ranges?.NextAt, at => Ranges!.SettleAt(at)),
            new Due("sightings", () => Sightings?.NextAt, at =>
            {
                Sightings!.SettleAt(at);
                StepWagonEscort(at);
                CheckEmptyWagonSpotIfVisible(at);
            }),
            new Due("posts-review", () => People.NextReviewAt, People.ReviewAt),
            new Due("winter-porte-day-part", () => Porte.NextPartAt, Porte.OnDayPart),
            new Due("dens", () => deferDueDensToLiveStep ? null : Dens.NextDueAt, at => Dens.Step(at)),
            Reports.ReceiptLine,
            Reports.DecisionLine,
            Grain.Line,
            new Every("noon", 24 * 3600, at =>
            {
                Days++;
                People.ReviewAt(at);
            }, 12 * 3600),
            new AtAStop("everyone", _ =>
            {
                if (Travel?.IsActive == true) return;
                Roster.Place();
                Convoy.OnClockStop();
            }),
        ], saved?.Clock ?? new ClockState(12 * 3600)) { Pace = pace };

        NoticingRules = new ChaosNoticing(this);
        Notices = new Noticing(NoticingRules, Walk.Barriers, Reports.Knowledge);
        TravelRules = new ChaosTravelRules(this);
        Travel = new RoadTravel(Player, Roster, Clock, Crossings, TravelRules, Convoy.Journeys);
        Ranges = new RoadRanges(Clock, TravelRules);
        Meetings = new RoadMeetings(Travel, Clock, TravelRules, Convoy.Journeys) { MinimumStandOff = 3.0f };
        SightingRules = new ChaosSightings(this);
        Sightings = new RoadSightings(Clock, Reports.Knowledge, SightingRules, Travel, RoadTraces);
        RoadBand = new ChaosRoadBand(this, pace, saved?.RoadBand);
        Convoy.BandDelegate = RoadBand;
        Reports.OnWagonReportLearned = (from, account, sourceHolder, heardHow, at) =>
        {
            if (sourceHolder is null)
            {
                Learned originLearned = Reports.Knowledge.Learns(from, account, How.Saw, account.At);
                Sightings.ReceiveReport("player", from, originLearned.Account, heardHow, at);
            }
            else
            {
                // Speaker read a posted schedule or ledger rather than witnessing the wagon firsthand:
                // keep the document/schedule holder as origin and record speaker's reading via How.Read (never How.Saw).
                Learned sourceLearned = Reports.Knowledge.Learns(sourceHolder, account, How.Saw, account.At);
                Learned? speakerRead = Reports.Knowledge.Hears(from, sourceHolder, sourceLearned.Account, How.Read, at);
                Account relay = speakerRead?.Account ?? sourceLearned.Account;
                Sightings.ReceiveReport("player", from, relay, heardHow, at);
            }
        };
        Convoy.SetLandmarkTrackListener((what, spot, at) => RoadTraces.Leaves(what, at, spot));

        RoadSubject playerSubject = RoadSubject.From("player", _ =>
        {
            if (!Travel.IsActive)
            {
                Spot here = Travel.Where();
                return Atlas.Together(here.Place, ChaosMap.Valley)
                    ? RoadMotion.Standing(Atlas.In(ChaosMap.Valley, here))
                    : RoadMotion.Standing(here);
            }
            if (Travel.Phase == TravelPhase.Moving && Travel.Course is RoadCourse course)
                return RoadMotion.Moving(course, Travel.NextAt);
            Spot stopped = Travel.Where();
            Spot normStopped = Atlas.Together(stopped.Place, ChaosMap.Valley)
                ? Atlas.In(ChaosMap.Valley, stopped)
                : stopped;
            return RoadMotion.Standing(normStopped, Travel.Phase == TravelPhase.Waiting ? Travel.WaitUntil : null);
        }, Player);
        RoadSubject wagonSubject = RoadSubject.Of(ChaosMap.GrainWagonId, Convoy.Journeys, ChaosMap.GrainWagonId);
        Ranges.Watch(new RangeWatch(
            ConvoyContactWatchId,
            playerSubject,
            wagonSubject,
            range: ConvoyContactRangeMetres,
            kind: "contact",
            exitRange: ConvoyExitRangeMetres));
        Ranges.Watch(new RangeWatch(
            ChaosSightings.WagonSightingRangeWatchId,
            playerSubject,
            wagonSubject,
            range: ChaosSightings.WagonSightingOuterRangeMetres,
            kind: "sighting",
            exitRange: ChaosSightings.WagonSightingExitRangeMetres));
        Sightings.Watch(new SightingWatch(
            ChaosSightings.PlayerWatchesWagonId,
            ChaosSightings.WagonSightingRangeWatchId,
            playerSubject,
            wagonSubject,
            checkEvery: ChaosSightings.WagonCheckEverySeconds,
            matter: ChaosMap.GrainWagonId,
            observerHolder: "player"));

        // Asymmetric Ridge Outriders watches: player->band AND band->player on the same Clock & RoadSightings.
        // Uses RoadBand.MotionAt so live combat/rejoining tracks the leader's real spot instead of a phantom journey.
        RoadSubject bandSubject = RoadSubject.From(ChaosMap.RoadBandId, moment => RoadBand.MotionAt(moment));
        Ranges.Watch(new RangeWatch(
            BandContactWatchId,
            playerSubject,
            bandSubject,
            range: 22.0,
            kind: "contact",
            exitRange: 34.0));
        Ranges.Watch(new RangeWatch(
            ChaosSightings.BandSightingRangeWatchId,
            playerSubject,
            bandSubject,
            range: ChaosSightings.BandSightingOuterRangeMetres,
            kind: "sighting",
            exitRange: ChaosSightings.BandSightingExitRangeMetres));
        Sightings.Watch(new SightingWatch(
            ChaosSightings.PlayerWatchesBandId,
            ChaosSightings.BandSightingRangeWatchId,
            playerSubject,
            bandSubject,
            checkEvery: ChaosSightings.WagonCheckEverySeconds,
            matter: ChaosMap.RoadBandId,
            observerHolder: "player"));
        Sightings.Watch(new SightingWatch(
            ChaosSightings.BandWatchesPlayerId,
            ChaosSightings.BandSightingRangeWatchId,
            bandSubject,
            playerSubject,
            checkEvery: ChaosSightings.WagonCheckEverySeconds,
            matter: "player",
            observerHolder: ChaosMap.RoadBandId));
        RegisterGrainRoadTraceWatches(playerSubject);

        Inspector = new Inspector(
            Roster,
            Ledger,
            who => who == Player ? "player" : DisplayName(Ledger.OriginOf(who).Name),
            ChaosKnowingRules.FormatClock,
            () => Player,
            Travel,
            Meetings,
            Convoy.Journeys,
            Sightings)
        {
            Where = who => who == Player && Travel.IsActive ? PlayerSpot : null,
        };

        ground.BeginCubeStretch(Roster);
        ground.LoadsIn = Math.Max(1, loadsIn);

        if (saved is not null)
        {
            TravelRules.RestoreKnownBlocks(saved.KnownRoadBlocks);
            TravelRules.RestorePassedConvoy(saved.PassedConvoyId);
            TravelRules.RestorePassedBandRun(saved.PassedBandRun);
            TravelRules.RestoreTravelMode(saved.TravelMode);
            bool hasSavedTravel = saved.Travel is not null;
            Convoy.Restore(saved.Journeys, saved.ConvoyDelivered, saved.ConvoyArrivedAt, saved.ConvoyReturning, saved.WagonAtNorthbank, skipLiveActivation: hasSavedTravel);
            if (RoadBand.Way is null && RoadBand.HasActiveFighters && saved.RoadBand is null)
                RoadBand.Start();
            if (hasSavedTravel)
            {
                // Put the player awake in the roster first (same identity and belongings) before activating the restored trip record.
                Spot parked = Ledger.WhereaboutsOf(Player)?.Spot ?? Layout.PlayerStart;
                wakingPlayerForTravel = true;
                try
                {
                    Roster.Send(Player, Whereabouts.At(parked));
                    Roster.Step(Roster.Now);
                }
                finally
                {
                    wakingPlayerForTravel = false;
                }
                Func<string, Road> restoreLookup = saved.FieldRoads is { Count: > 0 } savedFields
                    ? BuildRestoredRoadLookup(savedFields)
                    : ResolveTravelRoad;
                Travel.Restore(saved.Travel, restoreLookup);
                ground.SuspendCubeGround();
            }
            if (saved.Ranges is not null) Ranges.Restore(saved.Ranges);
            if (saved.Sightings is not null) Sightings.Restore(saved.Sightings);
            if (saved.WagonTrail is not null) WagonTrail = saved.WagonTrail;
            if (hasSavedTravel && saved.Meeting is not null) Meetings.Restore(saved.Meeting);
            NoticingRules.RestoreHostiles(saved.HostileWatchers);
            NoticingRules.QueueRestore(saved.ChasedNotices);
            // Rebuild the visit schedule from conditions, even for a post holder whose ground never loads.
            foreach (var entry in saved.People.Entries)
                if (entry.Kept?.Condition is { Effects.Count: > 0 } && ChaosPeople.CanHoldPost(entry.Origin))
                    Roster.Visit(entry.Id).Dispose();
        }
        else
        {
            Roster.Send(Player, Whereabouts.At(Layout.PlayerStart));
            ulong openingLoad = Grain.Tuning.ScheduledWagonLoad;
            int openingId = Grain.BeginOpeningConvoy(openingLoad);
            Convoy.StartFresh(openingLoad, Clock.Now);
            Reports.OnDispatched(openingId, openingLoad, Clock.Now, Convoy.ActiveDriverOrigin);
            RoadBand.Start();
        }

        LastNotice = Travel.IsActive
            ? (Travel.Course is RoadCourse resumedCourse && FieldRoad.IsFieldRoad(resumedCourse.Road)
                ? $"Resumed walking across country ({Travel.Phase.ToString().ToLowerInvariant()})."
                : $"Resumed travel along {Layout.RoadDisplayName(Travel.Course?.Road.Name ?? ChaosMap.TravelGrainRoadName)} ({Travel.Phase.ToString().ToLowerInvariant()}).")
            : $"Arrived in {CurrentPlaceName}.";
    }

    internal const string NotReadyYet = "not ready yet";

    internal ChaosLand Land { get; }
    internal ChaosValleyLayout Layout { get; }
    internal ChaosGround LoadedGround => ground;
    internal bool IsCubeGroundActive => ground.IsCubeGroundActive;
    internal bool CubeGroundReady => ground.CubeGroundReady;
    internal bool IsOnValley => Atlas.Together(PlayerSpot.Place, ChaosMap.Valley);
    internal bool WaitsForCubeGround =>
        IsOnValley && Travel?.IsActive != true && Crossings.UnderWay is not { HoldsWorld: true } && !CubeGroundReady;
    internal bool IsUnderRoof => Atlas.Ask(ChaosMap.Roof, PlayerSpot);
    internal SpatialSession Session => boxes.Session;
    internal BoxWorld Boxes => boxes;
    internal SceneOrigin Origin => origin;
    internal int OriginRebases => originRebases;
    internal (long X, long Z) CurrentOrigin
    {
        get
        {
            WorldOriginReadout r = engine.WorldOrigin.Read(new WorldOriginReadRequest(Session));
            return (r.CellX, r.CellZ);
        }
    }
    internal WalkGround Walk { get; }
    internal Atlas Atlas { get; }
    internal PlayTime Play { get; }
    internal Clock Clock { get; }
    internal Ledger<ActorKept, string> Ledger { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal ChaosLiving Living { get; }
    internal Bodies Bodies => Living.Bodies;
    internal Zones Zones => Living.Zones;
    internal ChaosWeaponTable Weapons { get; }
    internal ChaosSoldierBlowTable SoldierBlows { get; }
    internal ChaosSoldierMoveTable SoldierMoves { get; }
    internal ChaosArmory Armory { get; }
    internal ChaosRange Range { get; }
    internal RangeMage Mage { get; }
    internal ChaosSpells Spells { get; }
    internal PlayerCasting Casting { get; }
    internal PlayerWeapons Triggers { get; }
    internal SpellView SpellView { get; }
    internal LooseCargo Cargo { get; }
    internal MeleeContacts Melee { get; }
    internal ThrownBombs Bombs { get; }
    internal Blasts Blasts { get; }
    internal ChaosCannons Cannons { get; }
    internal ChaosPowderKegs Kegs { get; }
    internal PowderShots Powder { get; }
    internal ChaosStrikeLog Blows { get; }
    internal Strikes Strikes { get; }
    internal GuardValues Guarding => guardValues;
    internal float PlayerGuardHeight => TryDoingOf(Player)?.Guard?.Height ?? 0f;
    internal float PlayerBreath => BreathOf(Player);
    internal double PlayerHealth => HealthOf(Player);
    internal double PlayerMaxHealth => Living.Amount(Player, Health, maximum: true);
    internal Action<BlowCue>? OnPlayerBlowCue { get; set; }
    internal ChaosPeople People { get; }
    internal ChaosValleyCast ValleyCast { get; }
    internal ChaosPorteLife Porte { get; }
    internal ChaosReports Reports { get; }

    private bool IsRainingAtPorte()
    {
        string kind = WeatherKindAt(Land.WinterPorte.AnchorX, Land.WinterPorte.AnchorZ, Clock?.Now ?? 12 * 3600);
        return kind is "Rain" or "Storm";
    }

    /// <summary>Deterministic weather kind ("Fine", "Mist", "Rain", "Storm") at global valley position (x, z) and clock moment.</summary>
    internal string WeatherKindAt(double worldX, double worldZ, double moment) =>
        ground.Country is { } country
            ? country.WeatherSystem.KindNameAt(worldX, worldZ, moment)
            : "Fine";

    /// <summary>Monotonic revision bumped whenever pushed/called weather fronts change.</summary>
    internal int WeatherRevision => ground.Country?.WeatherSystem.Revision ?? 0;

    internal void NotifyPorteHouseDamaged(string houseId, bool roofLost, bool gone) =>
        Porte.NotifyHouseDamaged(houseId, roofLost, gone);
    internal ChaosGrainEconomy Grain { get; }
    internal ChaosConvoy Convoy { get; }
    internal ChaosRoadBand RoadBand { get; }
    internal ChaosNoticing NoticingRules { get; }
    internal Noticing Notices { get; }
    internal ChaosTravelRules TravelRules { get; }
    internal ChaosOpenGround OpenGround { get; }
    internal FieldNetwork FieldNetwork { get; }

    private ulong trackedFootPrepRev = ulong.MaxValue;
    private int footPrepUnits;
    private ulong trackedNominalPrepRev = ulong.MaxValue;
    private int nominalPrepUnits;

    /// <summary>Whether every coarse open-ground policy grid currently needed for interactive previews is ready.</summary>
    internal bool IsFieldPreparationReady =>
        FieldNetwork.IsPrepared(TravelRules.FootFieldPolicy)
        && (!TravelRules.NeedsNominalFieldGrid || FieldNetwork.IsPrepared(TravelRules.NominalFootFieldPolicy));

    /// <summary>Estimated 0–100 completion percentage of coarse open-ground survey preparation.</summary>
    internal int FieldPreparationPercent
    {
        get
        {
            if (IsFieldPreparationReady) return 100;
            int perGrid = ExpectedFieldPrepUnitsPerGrid();
            bool needNominal = TravelRules.NeedsNominalFieldGrid;
            int total = needNominal ? perGrid * 2 : perGrid;
            int done = FieldNetwork.IsPrepared(TravelRules.FootFieldPolicy)
                ? perGrid
                : trackedFootPrepRev == TravelRules.FootFieldPolicy.PolicyRevision
                    ? Math.Min(footPrepUnits, perGrid - 1)
                    : 0;
            if (needNominal)
            {
                done += FieldNetwork.IsPrepared(TravelRules.NominalFootFieldPolicy)
                    ? perGrid
                    : trackedNominalPrepRev == TravelRules.NominalFootFieldPolicy.PolicyRevision
                        ? Math.Min(nominalPrepUnits, perGrid - 1)
                        : 0;
            }
            if (done <= 0) return 0;
            return Math.Clamp((int)Math.Floor(done * 100.0 / total), 1, 99);
        }
    }

    private int ExpectedFieldPrepUnitsPerGrid()
    {
        int w = Math.Max(1, (int)Math.Ceiling((OpenGround.Max.X - OpenGround.Min.X) / OpenGround.CellSize));
        int h = Math.Max(1, (int)Math.Ceiling((OpenGround.Max.Y - OpenGround.Min.Y) / OpenGround.CellSize));
        // SamplingCells visits w*h cells; LinkingEdges visits ~65% dry-land nodes.
        return Math.Max(1, (int)Math.Round(w * h * 1.65));
    }

    /// <summary>Advances coarse open-ground preparation by one bounded cell batch without stalling previews.</summary>
    internal bool StepFieldPreparation(int maxCells = 64)
    {
        if (!FieldNetwork.IsPrepared(TravelRules.FootFieldPolicy))
        {
            ulong rev = TravelRules.FootFieldPolicy.PolicyRevision;
            if (trackedFootPrepRev != rev) { trackedFootPrepRev = rev; footPrepUnits = 0; }
            if (!FieldNetwork.PrepareStep(TravelRules.FootFieldPolicy, Clock.Now, maxCells))
                footPrepUnits += maxCells;
            return IsFieldPreparationReady;
        }
        if (TravelRules.NeedsNominalFieldGrid && !FieldNetwork.IsPrepared(TravelRules.NominalFootFieldPolicy))
        {
            ulong rev = TravelRules.NominalFootFieldPolicy.PolicyRevision;
            if (trackedNominalPrepRev != rev) { trackedNominalPrepRev = rev; nominalPrepUnits = 0; }
            if (!FieldNetwork.PrepareStep(TravelRules.NominalFootFieldPolicy, Clock.Now, maxCells))
                nominalPrepUnits += maxCells;
            return IsFieldPreparationReady;
        }
        return true;
    }

    /// <summary>
    /// Advances coarse open-ground preparation for up to <paramref name="budgetMilliseconds"/> of wall-clock time
    /// so slow frame rates do not multiply survey wait time while keeping gameplay frames hitch-free.
    /// </summary>
    internal bool StepFieldPreparationForBudget(double budgetMilliseconds = 4.0, int batchCells = 32)
    {
        if (IsFieldPreparationReady) return true;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        int batch = Math.Max(16, batchCells);
        do
        {
            if (StepFieldPreparation(batch)) return true;
        }
        while (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds < budgetMilliseconds);
        return IsFieldPreparationReady;
    }
    internal RoadTravel Travel { get; }
    internal RoadRanges Ranges { get; }
    internal RoadMeetings Meetings { get; }
    internal bool RefuseTravelInFight { get; set; } = true;
    internal bool RefuseTravelWhileChased { get; set; } = true;
    internal Inspector Inspector { get; }
    internal ChaosGoods Goods => goods;
    internal Things Things { get; }
    internal Ownership Ownership { get; }
    internal Uniforms Uniforms { get; }
    internal TakingWitnesses Witnesses { get; }
    internal float WagonTakeDuration { get; set; }
    internal Contents Contents { get; }
    internal Uses Uses { get; }
    internal Pointing Pointing { get; }
    internal Sight Sight { get; }
    internal Actions Actions { get; }
    internal Search Search { get; }
    internal UseKey UseKey { get; }
    internal UseActions UseActions { get; }
    internal PackPlaces PackPlaces { get; }
    internal Hotbar Hotbar { get; }
    internal Arranging Arranging { get; }
    internal IPackWords PackWords { get; }
    internal ChaosMapBook ValleyMapBook { get; }
    internal bool IsReliefMapOpen { get; set; }
    internal Traces RoadTraces { get; }
    internal ChaosSightings SightingRules { get; }
    internal RoadSightings Sightings { get; }
    internal ChaosMapTravelSettings MapSettings { get; set; } = new();
    internal WagonTrailState WagonTrail { get; private set; } = new();
    private Vector3? lastRangeRefreshFeet;
    private bool retargetingEscort;

    private float EvaluateRoadTrackSurvival(Trace trace, double at)
    {
        if (ground.Country is { } country)
            return country.WeatherSystem.EvaluateTrackSurvival(trace, at);
        double age = Math.Max(0, at - trace.At);
        if (age >= ChaosWeather.TrackDryLifetimeSeconds) return 0f;
        return (float)(1.0 - age / ChaosWeather.TrackDryLifetimeSeconds);
    }

    internal void RestoreLegacyWeatherTracesIfEmpty(TracesState? legacy)
    {
        if (legacy is null || legacy.Each.Count == 0) return;
        if (RoadTraces.Read().Each.Count > 0) return;
        RoadTraces.Restore(legacy);
    }

    private void RegisterGrainRoadTraceWatches(RoadSubject playerSubject)
    {
        List<Vector3> watchedSpots = [];
        void AddSpotWatch(string suffix, Spot spot)
        {
            Vector3 feet = Atlas.In(ChaosMap.Valley, spot).Feet;
            for (int i = 0; i < watchedSpots.Count; i++)
            {
                Vector3 prior = watchedSpots[i];
                if (double.Hypot(feet.X - prior.X, feet.Z - prior.Z) < 8.0)
                    return;
            }
            watchedSpots.Add(feet);
            string rangeId = $"player:trace:{suffix}";
            string traceId = $"trace:{suffix}";
            Ranges.Watch(new RangeWatch(
                rangeId,
                playerSubject,
                RoadSubject.Standing($"landmark:{suffix}", spot),
                range: ChaosSightings.TraceInspectRangeMetres,
                kind: "trace",
                exitRange: ChaosSightings.TraceInspectExitRangeMetres));
            Sightings.WatchTraces(new TraceWatch(
                traceId,
                rangeId,
                playerSubject,
                withinMetres: ChaosSightings.TraceInspectRangeMetres,
                observerHolder: "player"));
        }

        // Cover every outbound AND return-trip track stamp location (depots, both banks of each bridge, gates, forks).
        AddSpotWatch("northbank-depot", Layout.GrainRoad.At(0));
        foreach (Gate g in Layout.GrainRoad.Gates)
            AddSpotWatch($"out:{g.Name}", Layout.GrainRoad.At(g.Metres));
        AddSpotWatch("redgate-depot", Layout.GrainRoadReturn.At(0));
        foreach (Gate g in Layout.GrainRoadReturn.Gates)
            AddSpotWatch($"ret:{g.Name}", Layout.GrainRoadReturn.At(g.Metres));
        if (Layout.BandRidgeRoad is { } ridgeRoad)
        {
            AddSpotWatch("ridge-head", ridgeRoad.At(0));
            AddSpotWatch("ridge-foot", ridgeRoad.At(ridgeRoad.Length));
            foreach (Gate g in ridgeRoad.Gates)
                AddSpotWatch($"ridge:{g.Name}", ridgeRoad.At(g.Metres));
        }
    }

    internal Road ResolveJourneyRoad(string name) => name switch
    {
        ChaosMap.GrainRoadName => Layout.GrainRoad,
        ChaosMap.GrainRoadReturnName => Layout.GrainRoadReturn,
        ChaosMap.BandPorteRoadName => Layout.BandPorteRoad ?? Layout.BandGrainRoad,
        ChaosMap.BandRidgeRoadName => Layout.BandRidgeRoad ?? Layout.BandGrainRoad,
        ChaosMap.BandRidgeRoadReturnName => Layout.BandRidgeRoadReturn ?? Layout.BandGrainRoadReturn,
        ChaosMap.BandGrainRoadName => Layout.BandGrainRoad,
        ChaosMap.BandGrainRoadReturnName => Layout.BandGrainRoadReturn,
        _ => throw new InvalidOperationException($"Unknown journey road '{name}'."),
    };

    internal SightingEvent? DeliverWagonReport(
        string from,
        in Spot where,
        double observedAt,
        string summary,
        How how = How.Told,
        Sure sure = Sure.Fairly,
        float withinMetres = 35f,
        double? learnedAt = null) =>
        DeliverPartyReport(ChaosMap.GrainWagonId, from, where, observedAt, summary, how, sure, withinMetres, learnedAt);

    internal SightingEvent? DeliverPartyReport(
        string partyId,
        string from,
        in Spot where,
        double observedAt,
        string summary,
        How how = How.Told,
        Sure sure = Sure.Fairly,
        float withinMetres = 35f,
        double? learnedAt = null)
    {
        Account account = new(partyId, summary)
        {
            At = observedAt,
            Where = where,
            Within = withinMetres,
            Sure = sure,
        };
        Learned originLearned = Reports.Knowledge.Learns(from, account, How.Saw, observedAt);
        return Sightings.ReceiveReport("player", from, originLearned.Account, how, learnedAt ?? Clock.Now);
    }

    internal void RefreshPlayerSightings()
    {
        Ranges.Refresh("player");
        Ranges.SettleAt(Clock.Now);
        Sightings.SettleAt(Clock.Now);
        CheckEmptyWagonSpotIfVisible(Clock.Now);
    }

    internal void OnPartySightLost(string partyId, SightingEvent happened)
    {
        if (string.Equals(WagonTrail.ActiveFollowPartyId, partyId, StringComparison.Ordinal))
            WagonTrail = WagonTrail with { EscortingWagon = false, EscortingPartyId = null };
    }

    internal void OnNewPartyKnowledge(string partyId, SightingEvent happened)
    {
        if (happened.Record is not { } rec) return;
        if (string.Equals(partyId, ChaosMap.GrainWagonId, StringComparison.Ordinal)
            && WagonTrail.TrailLostAt is not null && rec.AccountNumber != WagonTrail.TrailLostForAccount)
        {
            WagonTrail = WagonTrail with
            {
                TrailLostAt = null,
                TrailLostWorldX = null,
                TrailLostWorldZ = null,
                TrailLostPlace = null,
                TrailLostForAccount = 0,
            };
        }
        else if (string.Equals(partyId, ChaosMap.RoadBandId, StringComparison.Ordinal)
            && WagonTrail.BandLostAt is not null && rec.AccountNumber != WagonTrail.BandLostForAccount)
        {
            WagonTrail = WagonTrail with
            {
                BandLostAt = null,
                BandLostWorldX = null,
                BandLostWorldZ = null,
                BandLostPlace = null,
                BandLostForAccount = 0,
            };
        }
    }

    /// <summary>
    /// Selects the authoritative spatial sighting record from <paramref name="summary"/>, skipping any non-spatial
    /// account (<see cref="SightingRecord.Where"/> is null, e.g. from legacy saves) so live/known markers never vanish.
    /// </summary>
    internal static SightingRecord? BestSpatialWagonRecord(in SightingSummary summary) => BestSpatialPartyRecord(summary);

    internal static SightingRecord? BestSpatialPartyRecord(in SightingSummary summary)
    {
        if (summary.Goes is { Where: not null } primary) return primary;
        SightingRecord? best = null;
        for (int i = 0; i < summary.Others.Count; i++)
        {
            SightingRecord other = summary.Others[i];
            if (other.Where is null) continue;
            if (other.Kind == SightingKind.Live) return other;
            if (best is null || other.EventAt > best.EventAt)
                best = other;
        }
        return best;
    }

    internal bool IsWagonTrailLost(double now) => IsPartyTrailLost(ChaosMap.GrainWagonId, now);

    internal bool IsPartyTrailLost(string partyId, double now)
    {
        (double? lostAt, long lostAcc) = string.Equals(partyId, ChaosMap.RoadBandId, StringComparison.Ordinal)
            ? (WagonTrail.BandLostAt, WagonTrail.BandLostForAccount)
            : (WagonTrail.TrailLostAt, WagonTrail.TrailLostForAccount);
        if (lostAt is null) return false;
        SightingSummary summary = Sightings.Best("player", partyId, now);
        SightingRecord? best = BestSpatialPartyRecord(summary);
        if (best is null || best.Kind == SightingKind.Live) return false;
        if (best.AccountNumber != lostAcc) return false;
        return FindSupersedingTrail(summary, lostAt.Value) is null;
    }

    private static SightingRecord? FindSupersedingTrail(in SightingSummary summary, double lostAt)
    {
        SightingRecord? bestTrail = null;
        for (int i = 0; i < summary.Others.Count; i++)
        {
            SightingRecord other = summary.Others[i];
            if (other.Kind == SightingKind.Trail && other.LearnedAt >= lostAt - 1e-3
                && (bestTrail is null || other.EventAt >= bestTrail.EventAt))
            {
                bestTrail = other;
            }
        }
        return bestTrail;
    }

    private bool HasFoundTrailNear(string partyId, in Spot staleSpot, double now)
    {
        Vector3 sFeet = Atlas.In(ChaosMap.Valley, staleSpot).Feet;
        IReadOnlyList<SightingRecord> known = Sightings.KnownBy("player", now);
        for (int i = 0; i < known.Count; i++)
        {
            SightingRecord r = known[i];
            if (r.Kind != SightingKind.Trail || !string.Equals(r.Matter, partyId, StringComparison.Ordinal))
                continue;
            if (r.Where is Spot tSpot)
            {
                Vector3 tFeet = Atlas.In(ChaosMap.Valley, tSpot).Feet;
                if (double.Hypot(tFeet.X - sFeet.X, tFeet.Z - sFeet.Z) <= ChaosSightings.TraceInspectRangeMetres + 5.0)
                    return true;
            }
        }
        return false;
    }

    internal void CheckEmptyWagonSpotIfVisible(double now)
    {
        CheckEmptyPartySpotIfVisible(ChaosMap.GrainWagonId, now);
        CheckEmptyPartySpotIfVisible(ChaosMap.RoadBandId, now);
    }

    private void CheckEmptyPartySpotIfVisible(string partyId, double now)
    {
        if (Sightings.SeesNow("player", partyId)) return;
        Spot playerSpot = PlayerSpot;
        if (!Atlas.Together(playerSpot.Place, ChaosMap.Valley)) return;
        Spot valleyPlayerSpot = Atlas.In(ChaosMap.Valley, playerSpot);
        bool isBand = string.Equals(partyId, ChaosMap.RoadBandId, StringComparison.Ordinal);

        double? existingLostAt = isBand ? WagonTrail.BandLostAt : WagonTrail.TrailLostAt;
        double? existingLostX = isBand ? WagonTrail.BandLostWorldX : WagonTrail.TrailLostWorldX;
        double? existingLostZ = isBand ? WagonTrail.BandLostWorldZ : WagonTrail.TrailLostWorldZ;
        long existingLostAcc = isBand ? WagonTrail.BandLostForAccount : WagonTrail.TrailLostForAccount;

        // If already marked lost at a spot and the player walks right up to it, still inspect tracks so
        // fresh tracks cleanly supersede Lost -> Tracks.
        if (existingLostAt is not null && existingLostX is double lx && existingLostZ is double lz)
        {
            Vector3 pFeet = valleyPlayerSpot.Feet;
            if (double.Hypot(pFeet.X - lx, pFeet.Z - lz) <= ChaosSightings.TraceInspectRangeMetres)
                Sightings.CheckTraces("player", valleyPlayerSpot, ChaosSightings.TraceInspectRangeMetres, RoadTraces, now);
        }

        SightingRecord? best = BestSpatialPartyRecord(Sightings.Best("player", partyId, now));
        if (best is null || best.Kind is not (SightingKind.Report or SightingKind.LastSeen)) return;
        if (best.Where is not Spot staleSpot) return;
        if (best.AccountNumber == existingLostAcc && existingLostAt is not null) return;
        if (now <= best.EventAt + ChaosSightings.WagonCheckEverySeconds) return;

        if (!SightingRules.HasSightline(valleyPlayerSpot, staleSpot, now, out double dist, out double maxRange, out _))
            return;

        if (best.Kind == SightingKind.LastSeen)
        {
            double confirmRange = Math.Max(ChaosSightings.TraceInspectRangeMetres, Math.Min(maxRange * 0.75, maxRange - 25.0));
            if (now - best.EventAt < 15.0 || dist > confirmRange)
                return;
        }

        if (dist <= ChaosSightings.TraceInspectRangeMetres)
        {
            IReadOnlyList<SightingEvent> found = Sightings.CheckTraces("player", valleyPlayerSpot, ChaosSightings.TraceInspectRangeMetres, RoadTraces, now);
            if (found.Count > 0 || HasFoundTrailNear(partyId, staleSpot, now)) return;
        }

        Vector3 staleWorld = Atlas.In(ChaosMap.Valley, staleSpot).Feet;
        string placeName = ValleyMapBook.Survey(
            staleWorld.X, staleWorld.Z, Land.ColumnAt(staleWorld.X, staleWorld.Z).StandY, null, ReadPlayerValleyMapPlace()).Name;
        bool wasFollowingThis = string.Equals(WagonTrail.ActiveFollowPartyId, partyId, StringComparison.Ordinal);
        WagonTrail = isBand
            ? WagonTrail with
            {
                EscortingWagon = wasFollowingThis ? false : WagonTrail.EscortingWagon,
                EscortingPartyId = wasFollowingThis ? null : WagonTrail.EscortingPartyId,
                BandLostAt = now,
                BandLostWorldX = staleWorld.X,
                BandLostWorldZ = staleWorld.Z,
                BandLostPlace = placeName,
                BandLostForAccount = best.AccountNumber,
            }
            : WagonTrail with
            {
                EscortingWagon = wasFollowingThis ? false : WagonTrail.EscortingWagon,
                EscortingPartyId = wasFollowingThis ? null : WagonTrail.EscortingPartyId,
                TrailLostAt = now,
                TrailLostWorldX = staleWorld.X,
                TrailLostWorldZ = staleWorld.Z,
                TrailLostPlace = placeName,
                TrailLostForAccount = best.AccountNumber,
            };
    }

    internal void SetTravelPlayback(double playback)
    {
        if (!Travel.IsActive || Travel.IsSteppingDown || !double.IsFinite(playback) || playback < 0) return;
        double clamped = Math.Clamp(playback, 0, 240);
        if (WagonTrail.ActiveFollowPartyId is not null && !MapSettings.FastTimeWhileEscorting)
            clamped = Math.Min(clamped, 1.0);
        Travel.Playback = clamped;
    }

    private GrainRoadPreview PlanObservedEscortLeg(string partyId, in Spot observed, out bool withinCloseFollowRange)
    {
        string targetLabel = partyId == ChaosMap.RoadBandId ? "Ridge outriders" : "Grain wagon";
        Vector3 targetWorld = Atlas.In(ChaosMap.Valley, observed).Feet;
        Vector3 playerWorld = PlayerValleyWorldFeet();
        double distToObserved = double.Hypot(targetWorld.X - playerWorld.X, targetWorld.Z - playerWorld.Z);
        withinCloseFollowRange = distToObserved < 25.0;

        if (withinCloseFollowRange)
        {
            Vector3 fwd = Facing.Forward(observed.Yaw);
            if (fwd.LengthSquared() > 1e-4f)
            {
                Vector3 lead = targetWorld + Vector3.Normalize(fwd) * 45f;
                GrainRoadPreview leadPlan = TravelRules.PlanGrainRoadTrip(
                    targetWorldX: lead.X,
                    targetWorldZ: lead.Z,
                    targetLabel: targetLabel,
                    allowField: TravelRules.TravelMode == ChaosTravelMode.Foot,
                    allowSyncFieldPrepare: false);
                if (leadPlan.CanSetOut) return leadPlan;
            }
        }

        GrainRoadPreview directPlan = TravelRules.PlanGrainRoadTrip(
            targetWorldX: targetWorld.X,
            targetWorldZ: targetWorld.Z,
            targetLabel: targetLabel,
            allowField: TravelRules.TravelMode == ChaosTravelMode.Foot,
            allowSyncFieldPrepare: false);
        if (directPlan.CanSetOut) return directPlan;

        if (!withinCloseFollowRange && directPlan.Refusal is not null
            && directPlan.Refusal.StartsWith("Already at ", StringComparison.Ordinal))
        {
            withinCloseFollowRange = true;
            Vector3 fwd = Facing.Forward(observed.Yaw);
            if (fwd.LengthSquared() > 1e-4f)
            {
                Vector3 lead = targetWorld + Vector3.Normalize(fwd) * 45f;
                GrainRoadPreview leadPlan = TravelRules.PlanGrainRoadTrip(
                    targetWorldX: lead.X,
                    targetWorldZ: lead.Z,
                    targetLabel: targetLabel,
                    allowField: TravelRules.TravelMode == ChaosTravelMode.Foot,
                    allowSyncFieldPrepare: false);
                if (leadPlan.CanSetOut) return leadPlan;
            }
        }

        return directPlan;
    }

    internal string? StartEscortingWagon(double? playback = null) => StartFollowingParty(ChaosMap.GrainWagonId, playback);

    internal string? StartFollowingParty(string partyId, double? playback = null)
    {
        string label = partyId == ChaosMap.RoadBandId ? "the Ridge outriders" : "the grain wagon";
        SightingRecord? best = BestSpatialPartyRecord(Sightings.Best("player", partyId, Clock.Now));
        if (best is null || best.Kind != SightingKind.Live || best.Where is not Spot observed)
            return $"You can only follow {label} while in sight.";

        GrainRoadPreview plan = PlanObservedEscortLeg(partyId, observed, out bool alreadyClose);
        if (!plan.CanSetOut)
        {
            if (alreadyClose && Travel.IsActive && !Travel.IsSteppingDown)
            {
                WagonTrail = WagonTrail with { EscortingWagon = true, EscortingPartyId = partyId };
                if (playback is double pb && double.IsFinite(pb) && pb >= 0)
                    SetTravelPlayback(pb);
                else if (!MapSettings.FastTimeWhileEscorting && Travel.Playback > 1.0)
                    Travel.Playback = 1.0;
                Travel.Wait();
                return null;
            }
            return plan.Refusal ?? $"Cannot route to {label} from here.";
        }

        double? effectivePlayback = playback;
        if (!MapSettings.FastTimeWhileEscorting)
            effectivePlayback = Math.Min(effectivePlayback ?? (Travel.IsActive ? Travel.Playback : 1.0), 1.0);

        retargetingEscort = true;
        try
        {
            string? err = StartOrRerouteMapTravel(plan, paused: false, playback: effectivePlayback);
            if (err is not null) return err;
            WagonTrail = WagonTrail with { EscortingWagon = true, EscortingPartyId = partyId };
            if (!MapSettings.FastTimeWhileEscorting && Travel.Playback > 1.0)
                Travel.Playback = 1.0;
            return null;
        }
        finally
        {
            retargetingEscort = false;
        }
    }

    internal void StopEscortingWagon()
    {
        if (WagonTrail.EscortingWagon || WagonTrail.EscortingPartyId is not null)
            WagonTrail = WagonTrail with { EscortingWagon = false, EscortingPartyId = null };
    }

    /// <summary>
    /// Called by <see cref="ChaosTravelRules.Arrived"/> when a follow leg reaches its waypoint while following a party:
    /// if the followed party is still live in sight, immediately retargets or switches to <see cref="TravelPhase.Waiting"/>
    /// so <see cref="RoadTravel.Advance"/> keeps ticking to the next sighting look instead of freezing in Arrived.
    /// </summary>
    internal bool ContinueEscortOnLegArrival(double now)
    {
        string? partyId = WagonTrail.ActiveFollowPartyId;
        if (partyId is null || !Travel.IsActive || Travel.IsSteppingDown) return false;
        SightingRecord? best = BestSpatialPartyRecord(Sightings.Best("player", partyId, now));
        if (best is null || best.Kind != SightingKind.Live || best.Where is not Spot observed)
        {
            WagonTrail = WagonTrail with { EscortingWagon = false, EscortingPartyId = null };
            return false;
        }

        GrainRoadPreview plan = PlanObservedEscortLeg(partyId, observed, out _);
        if (plan.CanSetOut)
        {
            retargetingEscort = true;
            try
            {
                if (StartOrRerouteMapTravel(plan, paused: false) is null)
                    return true;
            }
            finally
            {
                retargetingEscort = false;
            }
        }

        Travel.Wait();
        return true;
    }

    internal void StepWagonEscort(double now)
    {
        string? partyId = WagonTrail.ActiveFollowPartyId;
        if (partyId is null) return;
        if (!Travel.IsActive || Travel.IsSteppingDown)
        {
            WagonTrail = WagonTrail with { EscortingWagon = false, EscortingPartyId = null };
            return;
        }
        if (!MapSettings.FastTimeWhileEscorting && Travel.Playback > 1.0)
            Travel.Playback = 1.0;

        // Strictly read Sightings.Best — never Convoy.Way / RoadBand.Way! Once Live ends, OnPartySightLost clears
        // follow state so the trip finishes at the frozen LastSeen spot without ever following a hidden turn or halt.
        SightingRecord? best = BestSpatialPartyRecord(Sightings.Best("player", partyId, now));
        if (best is null || best.Kind != SightingKind.Live || best.Where is not Spot observed)
        {
            WagonTrail = WagonTrail with { EscortingWagon = false, EscortingPartyId = null };
            return;
        }

        bool stalledAtWaypoint = Travel.Phase is TravelPhase.Arrived or TravelPhase.Waiting;
        Vector3 obsFeet = Atlas.In(ChaosMap.Valley, observed).Feet;
        IReadOnlyList<RouteLeg> rem = Travel.RemainingLegs;
        if (!stalledAtWaypoint && rem.Count > 0)
        {
            RouteLeg last = rem[^1];
            Vector3 curDest = Atlas.In(ChaosMap.Valley, last.Road.At(last.ToMetres)).Feet;
            if (double.Hypot(obsFeet.X - curDest.X, obsFeet.Z - curDest.Z) < 20.0)
                return;
        }

        GrainRoadPreview plan = PlanObservedEscortLeg(partyId, observed, out _);
        if (!plan.CanSetOut)
        {
            if (Travel.Phase == TravelPhase.Arrived)
                Travel.Wait();
            return;
        }

        retargetingEscort = true;
        try
        {
            bool keepMoving = Travel.Phase is TravelPhase.Moving or TravelPhase.Arrived or TravelPhase.Waiting;
            StartOrRerouteMapTravel(plan, paused: !keepMoving);
        }
        finally
        {
            retargetingEscort = false;
        }
    }
    internal bool IsPackOrHotbarOpen => Search.IsOpen || Arranging.IsOpen;
    internal Refusal? LastPackRefusal { get; set; }
    internal Crossings Crossings { get; }
    internal ActorId Player { get; }
    internal int Days { get; private set; }
    internal bool PlayerCrouches { get; private set; }
    internal OnFootState PlayerOnFoot { get; private set; }
    internal RecoveryState? PlayerRecovery { get; private set; }
    internal float PlayerPitchDegrees { get; private set; }
    internal string RecoveryPlace => IsOnValley ? ChaosMap.Valley : ChaosMap.Watchhouse;
    internal ulong RecoveryGroundRevision
    {
        get
        {
            ulong rev = (ulong)Land.EditVersion;
            if (ground.Country is { } country)
                rev = unchecked(rev * 31UL + (ulong)country.NearRing.AdmittedChunks * 17UL + (ulong)country.NearRing.EvictedChunks);
            return unchecked(rev * 31UL + recoveryGroundBump);
        }
    }
    private string lastNotice = "";
    internal int NoticeVersion { get; private set; }
    internal string LastNotice
    {
        get => lastNotice;
        set
        {
            lastNotice = value ?? "";
            if (lastNotice.Length > 0) NoticeVersion++;
        }
    }

    internal void SetNotice(string message) => LastNotice = message;

    internal bool ConsumePlayerItem(ItemDefinition item, ulong count)
    {
        if (count == 0) return true;
        if (!TryGetPlayerPack(out HoldsThings? pack)) return false;
        if (goods.Count(pack.Container, item) < count) return false;
        using (ContainerEdit edit = goods.Containers.Edit())
        {
            edit.Use(pack.Container, item.Id, count);
            edit.Publish();
        }
        return true;
    }

    internal void ResetWharf(bool melee, bool door)
    {
        Cargo.ResetWharf(door);
        Armory.Select(melee ? "sword" : "carbine");
        LastNotice = melee ? "Northbank wharf · U cut · Enter thrust · ~ Range to reset cases"
            : door ? "Northbank depot · Fire through the oak at the crate · ~ Range"
            : "Northbank wharf · U fire · R reload · ~ Range to reset cases";
    }

    internal IReadOnlyList<string> Warned => warned;

    internal int RepairLoadingDoor()
    {
        if (ground.Country is not { } country) return 0;
        const float pitch = ChaosVoxelPitch.Medium;
        List<(int X, int Y, int Z)> restore = [];
        foreach (var box in ChaosStructures.LoadingDoor(Layout.NorthbankOrigin, Land.NorthbankQuarterTurns))
        {
            for (int x = (int)MathF.Floor(box.Min.X / pitch); x < box.Max.X / pitch; x++)
            for (int y = (int)MathF.Floor(box.Min.Y / pitch); y < box.Max.Y / pitch; y++)
            for (int z = (int)MathF.Floor(box.Min.Z / pitch); z < box.Max.Z / pitch; z++)
                if (Land.IsVoxelCleared(x, y, z)) restore.Add((x, y, z));
        }
        if (restore.Count == 0) return 0;
        country.ClearExternalEdits(restore.ToArray());
        NotifyVoxelsEdited();
        OnAutosaveReason?.Invoke(ChaosSaves.Impact);
        return restore.Count;
    }

    internal Action<string>? OnAutosaveReason { get; set; }
    internal Action<string>? OnBeforeTimePass { get; set; }
    internal Action<string>? OnPlayerAttackBegan { get; set; }
    internal Action? OnEquipmentChanged { get; set; }

    internal Vector3 PlayerSceneFeet => Roster.StandingOf(Player).Feet;
    internal float PlayerYawDegrees =>
        (Travel is { IsActive: true }
            ? Travel.Where().Yaw
            : Roster.PresenceOf(Player) == Presence.Awake ? Roster.StandingOf(Player).Yaw : PlayerSpot.Yaw) * 180 / MathF.PI;
    internal Spot PlayerSpot => Travel is { IsActive: true } ? Atlas.Innermost(Travel.Where()) : Roster.Where(Player)!.Value;
    internal string CurrentPlaceName => Atlas.Ask(ChaosMap.Called, PlayerSpot);

    internal bool IsWagonInSight()
    {
        if (Sightings.SeesNow("player", ChaosMap.GrainWagonId)) return true;
        if (Travel.IsActive) return Meetings.Offer is { Journey: ChaosMap.GrainWagonId };
        return false;
    }

    /// <summary>Switchable fight and pursuit refusal rule: committed threats under way or an active hostile pursuer prevent setting out onto the map or signposts.</summary>
    internal string? ThreatUnderWay()
    {
        if (RefuseTravelInFight)
        {
            string finishHint = IsReliefMapOpen ? " — close the map to let it finish." : ".";
            if (Strikes.Shots.Length > 0) return $"A shot is in the air{finishHint}";
            if (Bombs.ActiveCount > 0 || Bombs.WindingUp) return $"A lit bomb is still in play{finishHint}";
            foreach (ActorId who in Roster.Awake)
            {
                if (!Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
                if (who == Player && doing.IsActing) return $"You are still in the middle of an action{finishHint}";
                if (who != Player && (IsThreatHand(doing.Of(Hands.Right)) || IsThreatHand(doing.Of(Hands.Left)) || IsThreatHand(doing.Of(Hands.None))))
                    return IsReliefMapOpen ? "A blow is under way — close the map to face it." : "A blow is under way.";
            }
        }
        return NoticingRules.PursuedBy();

        bool IsThreatHand(in HandState hand) =>
            hand.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike
            && (hand.At is null || hand.At == Player);
    }

    internal string? SignpostTravelRefusal()
    {
        if (Travel.IsActive) return "already travelling";
        if (WaitsForCubeGround) return NotReadyYet;
        if (Crossings.HoldsWorld) return "already crossing";
        if (Ledger.FateOf(Player) != Fate.Alive) return "cannot travel right now";
        if (Clock.Passage is not null) return "busy";
        if (ThreatUnderWay() is string threat) return threat;
        return null;
    }

    internal string? StartSignpostTravel(bool toNorthbank, bool paused = false, double playback = 1)
    {
        if (SignpostTravelRefusal() is string why)
        {
            LastNotice = why;
            return why;
        }
        OnBeforeTimePass?.Invoke(ChaosSaves.Arriving);
        Convoy.Journeys.BackToTheRoad();
        RoadDirection direction = toNorthbank ? RoadDirection.Backward : RoadDirection.Forward;
        double start = toNorthbank ? Layout.TravelGrainRoad.Length : 0;
        double end = toNorthbank ? 0 : Layout.TravelGrainRoad.Length;
        string origin = toNorthbank ? "Redgate" : "Northbank";
        string destination = toNorthbank ? "Northbank" : "Redgate";
        RouteLeg leg = new(Layout.TravelGrainRoad, start, end, direction);
        TravelRules.SetTripOrigin(origin);
        if (Travel.SetOut([leg], paused: paused, playback: playback, destination: destination) is string refused)
        {
            LastNotice = refused;
            return refused;
        }
        return null;
    }

    /// <summary>
    /// Starts or reroutes a road-network trip from a <see cref="GrainRoadPreview"/> produced by <see cref="ChaosTravelRules.PlanGrainRoadTrip"/>.
    /// Uses the same refusals as signposts when starting on foot, preserves elapsed time and distance when rerouting,
    /// and never mutates world state when refused.
    /// </summary>
    internal string? StartOrRerouteMapTravel(GrainRoadPreview preview, bool paused = false, double? playback = null)
    {
        if (!preview.CanSetOut || preview.Legs is null || preview.Legs.Count == 0)
        {
            string why = preview.Refusal ?? "Cannot set out along a road from here.";
            LastNotice = why;
            return why;
        }

        if (TravelRules.TravelMode == ChaosTravelMode.Wagon)
        {
            for (int i = 0; i < preview.Legs.Count; i++)
            {
                if (FieldRoad.IsFieldRoad(preview.Legs[i].Road))
                {
                    const string wagonOffRoad = "A wagon must keep to built roads and cannot cross open country — switch to On foot to leave the road.";
                    LastNotice = wagonOffRoad;
                    return wagonOffRoad;
                }
            }
        }

        if (!retargetingEscort && WagonTrail.ActiveFollowPartyId is not null)
            StopEscortingWagon();

        if (!Sightings.SeesNow("player", ChaosMap.RoadBandId))
            RoadBand.ResetEncounterWarning();

        if (!Travel.IsActive)
        {
            if (SignpostTravelRefusal() is string why)
            {
                LastNotice = why;
                return why;
            }
            OnBeforeTimePass?.Invoke(ChaosSaves.Arriving);
            Convoy.Journeys.BackToTheRoad();
            TravelRules.SetTripOrigin(preview.OriginLabel);
            double startPb = playback ?? 1;
            if (WagonTrail.ActiveFollowPartyId is not null && !MapSettings.FastTimeWhileEscorting)
                startPb = Math.Min(startPb, 1.0);
            if (Travel.SetOut(
                preview.Legs,
                paused: paused,
                playback: startPb,
                passed: preview.StartPassed,
                destination: preview.DestinationLabel) is string refused)
            {
                LastNotice = refused;
                return refused;
            }
            return null;
        }

        if (Travel.IsSteppingDown)
            return "Wait for landing to finish.";

        if (playback is double pb && double.IsFinite(pb) && pb >= 0)
        {
            double clamped = Math.Clamp(pb, 0, 240);
            if (WagonTrail.ActiveFollowPartyId is not null && !MapSettings.FastTimeWhileEscorting)
                clamped = Math.Min(clamped, 1.0);
            Travel.Playback = clamped;
        }
        if (Travel.Reroute(preview.Legs, resume: !paused, destination: preview.DestinationLabel) is string rerouteRefused)
        {
            LastNotice = rerouteRefused;
            return rerouteRefused;
        }
        return null;
    }

    internal Road ResolveTravelRoad(string name)
    {
        if (Layout.TravelNetwork.TryGetRoad(name, out Road? road) && road is not null) return road;
        if (Layout.TryParseApproachRoad(name, out Road? approach, out OnRoad _) && approach is not null) return approach;
        throw new InvalidOperationException($"Unknown travel road '{name}'.");
    }

    private Func<string, Road> BuildRestoredRoadLookup(IReadOnlyList<FieldRoadState> savedFieldRoads)
    {
        Func<string, Road> fieldLookup = FieldRoadState.Lookup(Layout.TravelNetwork, savedFieldRoads);
        return name =>
        {
            if (Layout.TravelNetwork.TryGetRoad(name, out Road? road) && road is not null) return road;
            if (name.StartsWith(FieldRoad.Prefix, StringComparison.Ordinal)) return fieldLookup(name);
            if (Layout.TryParseApproachRoad(name, out Road? approach, out OnRoad _) && approach is not null) return approach;
            return fieldLookup(name);
        };
    }

    internal void OnTravelLeftScene(RoadCourse course, string noticeText)
    {
        Triggers.Clear();
        Casting.Folio.Close();
        Casting.Stow();
        ground.Country?.StopStudy();
        Mage.Stop();
        ClosePackAndHotbar();
        Pointing.Forget();
        NoticingRules.ResetPlayerMotion();
        Notices.Passes(Clock.Now);
        ground.SuspendCubeGround();
        RetireValleyActors();
        Convoy.SeeToTheWagon(stands: false);
        Roster.Step(Clock.Now);
        Zones.Step();
        LastNotice = noticeText;
    }

    internal void OnTravelSteppedDown(in Spot landed)
    {
        Pointing.Forget();
        PrepareOrigin(landed, countAsRebase: true);
        if (Atlas.Together(landed.Place, ChaosMap.Valley))
        {
            Vector3 valleyFeet = Atlas.In(ChaosMap.Valley, landed).Feet;
            SyncValleyWindow(valleyFeet.X, valleyFeet.Z, force: true);
            Roster.Step(Clock.Now);
            Vector3 local = PlayerSceneFeet;
            ground.InvalidateCubeWalkGrid(synchronous: true);
            ground.UpdateCubeGround(local, allowDeferredGrid: false);
            ground.SyncAtmosphere(local, forceRefresh: true, underRoof: IsUnderRoof);
            Roster.Step(Clock.Now);
        }
        else
        {
            Roster.Step(Clock.Now);
        }
        Things.ComeAll();
        Convoy.OnClockStop(allowDuringLanding: true);
        Zones.Step();
        StopEscortingWagon();
        RefreshPlayerSightings();
        OnAutosaveReason?.Invoke(ChaosSaves.Arriving);
        LastNotice = $"Arrived in {CurrentPlaceName}.";
    }

    internal void OnTravelLandingFailed(in TripEnd end, string noticeText)
    {
        ground.SuspendCubeGround();
        LastNotice = noticeText;
    }

    internal Vector3 PlayerValleyWorldFeet()
    {
        Spot at = PlayerSpot;
        if (Atlas.Together(at.Place, ChaosMap.Valley))
            return Atlas.In(ChaosMap.Valley, at).Feet;
        return Atlas.In(ChaosMap.Valley, Layout.WatchhouseDoor.At).Feet;
    }

    private RustyWorlds.Maps.MapPlace ReadPlayerValleyMapPlace() =>
        new(ChaosMapBook.ValleyMapId, PlayerValleyWorldFeet(), PlayerYawDegrees * MathF.PI / 180f);

    /// <summary>
    /// Builds the player-only intel snapshot for the relief map: local weather at the player's own feet,
    /// dated reports the player actually knows in <see cref="Reports"/>, and any mover currently in live sight nearby.
    /// Never leaks unseen convoys, distant enemies, or unlearned bridge damage.
    /// </summary>
    internal ReliefMapIntel BuildReliefMapIntel(Vector3 playerWorldFeet, string localWeather)
    {
        double now = Clock.Now;
        List<ReliefMapReport> reports = [];
        IReadOnlyList<RustyWorlds.Noticing.Learned> known = Reports.Knowledge.Of("player", now);
        for (int i = known.Count - 1; i >= 0; i--)
        {
            RustyWorlds.Noticing.Learned one = known[i];
            string source = one.From is null ? "Seen yourself" : Reports.Knowledge.Rules.Name(one.From);
            string observedAt = ChaosKnowingRules.FormatClock(one.Account.At);
            string learnedAt = ChaosKnowingRules.FormatClock(one.Since);
            string summary = Reports.Knowledge.Rules.Say(one.Account);
            double ageSec = Math.Max(0.0, now - one.Account.At);
            string ageLabel = ageSec < 30.0 ? "just now" : $"{ChaosMapBook.FormatAge(ageSec)} old";
            string? relatedPlace = summary.Contains("Redgate", StringComparison.OrdinalIgnoreCase)
                ? "redgate"
                : summary.Contains("Northbank", StringComparison.OrdinalIgnoreCase)
                    ? "northbank"
                    : null;
            reports.Add(new ReliefMapReport(source, observedAt, learnedAt, summary,
                ObservedAtClock: one.Account.At, KnowledgeAge: ageLabel, RelatedPlaceId: relatedPlace));
        }

        // Only bridges and gates the player has personally stopped at are marked on the map (staying marked until revisited).
        foreach ((int bridgeIndex, double seenAt) in TravelRules.KnownBlockedBridges.OrderBy(kv => kv.Key))
        {
            ChaosRoadBridge? br = Layout.FindBridge(bridgeIndex);
            string when = ChaosKnowingRules.FormatClock(seenAt);
            double ageSec = Math.Max(0.0, now - seenAt);
            string ageLabel = ageSec < 30.0 ? "Seen broken just now" : $"Seen broken {ChaosMapBook.FormatAge(ageSec)} ago";
            reports.Add(new ReliefMapReport(
                Source: "Seen yourself",
                ObservedAt: when,
                LearnedAt: when,
                Summary: $"Bridge #{bridgeIndex} found broken (last seen)",
                WorldX: br?.X,
                WorldZ: br?.Z,
                ObservedAtClock: seenAt,
                KnowledgeAge: ageLabel,
                RelatedPlaceId: ChaosValleyLayout.BridgeGateName(bridgeIndex)));
        }
        if (TravelRules.KnownShutWestGateAt is double gateSeenAt)
        {
            double westOut = Math.Clamp(Land.WestGateOutboundMetres, 1.0, Layout.TravelGrainRoad.Length - 1.0);
            Vector3 wg = Layout.TravelGrainRoad.At(westOut).Feet;
            string when = ChaosKnowingRules.FormatClock(gateSeenAt);
            double ageSec = Math.Max(0.0, now - gateSeenAt);
            string ageLabel = ageSec < 30.0 ? "Gate seen shut just now" : $"Gate seen shut {ChaosMapBook.FormatAge(ageSec)} ago";
            reports.Add(new ReliefMapReport(
                Source: "Seen yourself",
                ObservedAt: when,
                LearnedAt: when,
                Summary: "Redgate West Gate found shut (last seen)",
                WorldX: wg.X,
                WorldZ: wg.Z,
                ObservedAtClock: gateSeenAt,
                KnowledgeAge: ageLabel,
                RelatedPlaceId: "redgate"));
        }

        List<ReliefMapMover> movers = [];
        CheckEmptyWagonSpotIfVisible(now);
        ReliefMapLostTrail? lostTrail = null;

        // Strictly read both parties from Sightings.Best / Knowledge — never from Convoy.Way or RoadBand.Way.
        AddPartyIntel(ChaosMap.GrainWagonId, "Grain wagon", "convoy", "Wheel tracks", "wagon", now, movers, ref lostTrail);
        AddPartyIntel(ChaosMap.RoadBandId, "Ridge outriders", "band", "Road tracks", "outriders", now, movers, ref lostTrail);

        ReliefMapWeatherNote[] weatherNotes =
        [
            new ReliefMapWeatherNote("local-weather", localWeather, $"{localWeather} where you stand", playerWorldFeet.X, playerWorldFeet.Z),
        ];

        return new ReliefMapIntel(localWeather, movers, weatherNotes, reports, lostTrail);
    }

    private void AddPartyIntel(
        string partyId,
        string displayName,
        string kindTag,
        string trackSourceLabel,
        string lostNoun,
        double now,
        List<ReliefMapMover> movers,
        ref ReliefMapLostTrail? lostTrail)
    {
        bool isBand = string.Equals(partyId, ChaosMap.RoadBandId, StringComparison.Ordinal);
        double? priorLostAt = isBand ? WagonTrail.BandLostAt : WagonTrail.TrailLostAt;
        double? lostX = isBand ? WagonTrail.BandLostWorldX : WagonTrail.TrailLostWorldX;
        double? lostZ = isBand ? WagonTrail.BandLostWorldZ : WagonTrail.TrailLostWorldZ;
        string? lostPlace = isBand ? WagonTrail.BandLostPlace : WagonTrail.TrailLostPlace;
        long lostAcc = isBand ? WagonTrail.BandLostForAccount : WagonTrail.TrailLostForAccount;

        SightingSummary partySummary = Sightings.Best("player", partyId, now);
        SightingRecord? partyRec = BestSpatialPartyRecord(partySummary);
        if (partyRec is { Kind: SightingKind.Report })
        {
            SightingRecord? verifiedTrail = null;
            for (int i = 0; i < partySummary.Others.Count; i++)
            {
                SightingRecord other = partySummary.Others[i];
                if (other.Kind == SightingKind.Trail
                    && other.EventAt >= partyRec.EventAt - 1e-3
                    && (verifiedTrail is null || other.EventAt >= verifiedTrail.EventAt))
                {
                    verifiedTrail = other;
                }
            }
            if (verifiedTrail is not null) partyRec = verifiedTrail;
        }
        if (partyRec is not null && partyRec.Kind != SightingKind.Live
            && priorLostAt is double pLost
            && partyRec.AccountNumber == lostAcc
            && FindSupersedingTrail(partySummary, pLost) is { } supersedingTrail)
        {
            partyRec = supersedingTrail;
        }

        if (IsPartyTrailLost(partyId, now) && priorLostAt is double lostAt && lostX is double lx && lostZ is double lz)
        {
            if (lostTrail is null)
            {
                string checkedAt = ChaosKnowingRules.FormatClock(lostAt);
                string whereLabel = string.IsNullOrWhiteSpace(lostPlace) ? "the road" : lostPlace;
                lostTrail = new ReliefMapLostTrail(
                    partyId,
                    displayName,
                    whereLabel,
                    checkedAt,
                    $"Trail lost at {whereLabel} (checked {checkedAt}) — {lostNoun} gone, no fresh tracks.",
                    lx,
                    lz);
            }
            return;
        }

        if (partyRec is not { Where: Spot knownSpot } rec) return;
        bool showMarker = rec.IsLive || MapSettings.ShowLastKnownPartyMarkers;
        if (!showMarker) return;

        bool followingThis = string.Equals(WagonTrail.ActiveFollowPartyId, partyId, StringComparison.Ordinal);
        Vector3 knownWorld = Atlas.In(ChaosMap.Valley, knownSpot).Feet;
        double ageSec = Math.Max(0.0, now - rec.EventAt);
        string evClock = ChaosKnowingRules.FormatClock(rec.EventAt);
        string heardClock = ChaosKnowingRules.FormatClock(rec.LearnedAt);
        string source = rec.Kind switch
        {
            SightingKind.Live or SightingKind.LastSeen => "Seen yourself",
            SightingKind.Trail => trackSourceLabel,
            SightingKind.Report => rec.From is string f ? Reports.Knowledge.Rules.Name(f) : "Dated dispatch",
            _ => "Unknown",
        };
        string followSuffix = isBand ? " · Trailing" : " · Escorting";
        (string kindKey, string ageLabel, string summary, float uncertainty) = rec.Kind switch
        {
            SightingKind.Live => (
                "live",
                "In sight now",
                followingThis ? $"{rec.What}{followSuffix}" : rec.What,
                0f),
            SightingKind.LastSeen => (
                "last_seen",
                ageSec < 30.0 ? "Last seen just now" : $"Last seen {ChaosMapBook.FormatAge(ageSec)} ago",
                $"{rec.What} · last seen {evClock}",
                rec.Within + (float)Math.Min(600.0, ageSec * 0.4)),
            SightingKind.Trail => (
                "trail",
                ageSec < 30.0 ? "Fresh tracks just now" : $"Tracks {ChaosMapBook.FormatAge(ageSec)} old",
                $"{rec.What} · passed {evClock}",
                MathF.Max(12f, rec.Within)),
            SightingKind.Report => (
                "report",
                ageSec < 30.0 ? $"Reported by {source} just now" : $"Reported by {source} · {ChaosMapBook.FormatAge(ageSec)} old",
                $"{rec.What} · observed {evClock}, heard {heardClock}",
                MathF.Max(25f, rec.Within + (float)Math.Min(800.0, ageSec * 0.3))),
            _ => ("last_seen", $"{ChaosMapBook.FormatAge(ageSec)} old", rec.What, rec.Within),
        };
        movers.Add(new ReliefMapMover(
            partyId,
            displayName,
            kindTag,
            knownWorld.X,
            knownWorld.Z,
            knownSpot.Yaw,
            summary,
            ObservedAtClock: rec.EventAt,
            KnowledgeAge: ageLabel,
            InSightNow: rec.IsLive,
            SightingKind: kindKey,
            Source: source,
            ObservedAt: evClock,
            LearnedAt: heardClock,
            UncertaintyMetres: uncertainty,
            Escorting: rec.IsLive && followingThis));
    }

    internal bool TryGetPlayerPack([NotNullWhen(true)] out HoldsThings? pack)
    {
        if (Roster.TryGet(Player, out Actor? you) && Contents.PackOf(you) is HoldsThings found)
        {
            pack = found;
            return true;
        }
        pack = null;
        return false;
    }

    internal ulong PlayerItemCount(ItemDefinitionId item) =>
        TryGetPlayerPack(out HoldsThings? pack) ? goods.Count(pack!.Container, ChaosGoods.Of(item)) : 0;

    internal ulong PlayerGrain => PlayerItemCount(ChaosGoods.Grain.Id);

    internal string? EquipFromPack(ItemDefinitionId item)
    {
        if (ChaosGoods.ArmoryItemOf(item) is not string armoryItem)
            return "You can't equip that.";
        if (!Armory.TrySelect(armoryItem, out string? error))
            return error ?? "You don't carry that.";
        if (armoryItem != "bomb") Bombs.CancelWindUp();
        LastNotice = $"Equipped {ChaosGoods.Label(item)}.";
        OnEquipmentChanged?.Invoke();
        return null;
    }

    internal string? ApplyBandage(ActorId who, ulong many)
    {
        if (!Living.NeedsBandage(who)) return "You are already at full health.";
        Bodies.EndAll(who, effect => effect.Kind == Living.Bleeding, Ending.Cured);
        Harm.Heal(who, Living.Tuning.BandageHealth * many, "bandage");
        double full = Living.Amount(who, Health, maximum: true);
        LastNotice = FormattableString.Invariant($"Applied bandage (health {HealthOf(who):0.#}/{full:0.#}).");
        return null;
    }

    internal string? EatHardtack(ActorId who, ulong many)
    {
        if (!Living.NeedsHardtack(who)) return "You are already rested.";
        Bodies.Change(who, Living.Breath, Living.Tuning.HardtackBreath * many);
        Harm.Heal(who, Living.Tuning.HardtackHealth * many, "hardtack");
        double full = Living.Amount(who, Health, maximum: true);
        LastNotice = FormattableString.Invariant($"Ate hardtack (breath {BreathOf(who):0}%, health {HealthOf(who):0.#}/{full:0.#}).");
        return null;
    }

    /// <summary>Ensures the active weapon is still in the player's pack; drops to bare hands if it was stashed or dropped.</summary>
    internal bool SyncArmoryWithPack()
    {
        if (!Armory.EnsureSelectedCarried()) return false;
        OnEquipmentChanged?.Invoke();
        return true;
    }

    /// <summary>Opens the player's pack if closed, or closes any open pack/hotbar arrangement overlay.</summary>
    internal void TogglePack()
    {
        if (IsPackOrHotbarOpen)
        {
            ClosePackAndHotbar();
            return;
        }
        Casting.Cancel();
        LastPackRefusal = Search.ShowPack();
        if (LastPackRefusal is not null) LastNotice = LastPackRefusal.Why;
    }

    internal void ClosePackAndHotbar()
    {
        Arranging.Close();
        Search.Close();
        LastPackRefusal = null;
    }

    /// <summary>Triggers hotbar slot <paramref name="place"/> (1..10). Empty slots unequip to bare hands.</summary>
    internal Refusal? PressHotbarSlot(int place)
    {
        if (place < 1 || place > Hotbar.Count) return null;
        LastPackRefusal = null;
        if (Hotbar.IsEmpty(place))
        {
            _ = Hotbar.Press(place);
            Bombs.CancelWindUp();
            if (Armory.Selected != "fists")
            {
                Armory.Select("fists");
                OnEquipmentChanged?.Invoke();
            }
            LastNotice = "Bare hands.";
            return null;
        }
        Asked? before = Hotbar[place];
        Lot? beforeLot = before is { Do: PackPlaces.Name, Much: double p } ? PackPlaces.At((int)p) : null;
        bool goesInHand = before is Asked beforeAsked && ChaosInventory.GoesInHand(beforeAsked, beforeLot);
        Refusal? direct = Hotbar.Press(place);
        if (goesInHand)
        {
            if (ChaosInventory.TryResolveItemId(before, beforeLot, out ItemDefinitionId itemId))
            {
                string? err = EquipFromPack(itemId);
                if (err is not null)
                {
                    if (Armory.Selected != "fists" && !Armory.HasCarried(Armory.Selected))
                    {
                        Armory.Select("fists");
                        OnEquipmentChanged?.Invoke();
                    }
                    LastNotice = err;
                    return new Refusal(RefusalKind.AgainstTheRules, err);
                }
                return null;
            }
        }
        Refusal? refusal = direct ?? LastPackRefusal;
        if (refusal is not null)
            LastNotice = refusal.Why;
        return refusal;
    }

    /// <summary>Adds an item stack or unique item directly into the player's pack (for tests and debug commands).</summary>
    internal ulong GivePlayerItem(ItemDefinition item, ulong count = 1)
    {
        if (count == 0 || !TryGetPlayerPack(out HoldsThings? pack)) return 0;
        ulong before = goods.Count(pack.Container, item);
        using (ContainerEdit edit = goods.Containers.Edit())
        {
            goods.Put(edit, pack.Container, item, count);
            edit.Publish();
        }
        return goods.Count(pack.Container, item) - before;
    }

    /// <summary>Builds the current 10-slot HUD hotbar readout in one batched look pass.</summary>
    internal HotbarHudSlot[] OnHotbarHud()
    {
        HotbarPlace[] places = Actions.AtOneLook(() => Enumerable.Range(1, Hotbar.Count).Select(Hotbar.Look).ToArray());
        HotbarHudSlot[] result = new HotbarHudSlot[places.Length];
        for (int i = 0; i < places.Length; i++)
        {
            int slot = i + 1;
            HotbarPlace place = places[i];
            bool empty = Hotbar.IsEmpty(slot);
            bool activeWeapon = !empty
                && ChaosInventory.TryResolveItemId(place.Asks, place.Lot, out ItemDefinitionId hudItemId)
                && ChaosGoods.ArmoryItemOf(hudItemId) == Armory.Selected;
            bool chosen = activeWeapon || (empty && place.Chosen && Armory.Selected == "fists");
            result[i] = new HotbarHudSlot(
                slot,
                ChaosInventory.KeyLabelOf(slot),
                empty ? "" : ChaosInventory.ShortHotbarLabel(place.Asks, place.Lot),
                empty ? "" : ChaosInventory.BadgeFor(this, place.Asks, place.Lot),
                empty ? "" : Pictures.AddressOf(ChaosInventory.PictureOf(place.Asks, place.Lot)),
                empty ? "" : place.WhyNot?.Why ?? "",
                chosen,
                empty);
        }
        return result;
    }

    /// <summary>Opens a nearby container thing by ID (ensuring sight knows it so take/put verbs are available).</summary>
    internal Refusal? OpenContainer(string thingId)
    {
        if (Things.TryGet(thingId, out Usable usable))
        {
            Vector3 toThing = usable.Placed.At - (PlayerSceneFeet + Vector3.UnitY * 1.4f);
            Vector3 dir = toThing.LengthSquared() > 1e-6f ? Vector3.Normalize(toThing) : -Vector3.UnitZ;
            Sight.Look(new Gaze(PlayerSceneFeet + Vector3.UnitY * 1.4f, dir), Clock.Now);
        }
        Refusal? refusal = Uses.Begin(Player, thingId, ChaosInventory.SearchVerb.Name);
        if (refusal is not null) LastNotice = refusal.Why;
        return refusal;
    }

    internal string CurrentPlaceSummary
    {
        get
        {
            Spot at = PlayerSpot;
            string name = Atlas.Ask(ChaosMap.Called, at);
            string? law = Atlas.Ask(ChaosMap.Law, at);
            bool roof = Atlas.Ask(ChaosMap.Roof, at);
            float dark = Atlas.Ask(ChaosMap.Dark, at);
            string light = dark switch { < .1f => "daylight", < .45f => "shaded", _ => "dim" };
            return $"{name} · {(law is null ? "no law" : $"{law}'s law")} · {(roof ? "under a roof" : "open sky")} · {light}";
        }
    }

    /// <summary>Developer truth summary of the convoy (used by <c>chaos.inspect</c>).</summary>
    internal string ConvoyLine => $"{Convoy.StatusSummary} · Pack: {PlayerGrain} grain";

    /// <summary>Player-facing HUD line reflecting only what the player has directly seen or been told.</summary>
    internal string PlayConvoyLine => $"{Reports.PlayerKnowledgeSummary(Clock.Now, IsWagonInSight())} · Pack: {PlayerGrain} grain";

    internal string Prompt
    {
        get
        {
            if (WaitsForCubeGround) return "";
            if (Travel.IsActive || Crossings.HoldsWorld) return "Travelling...";
            if (IsOnValley)
            {
                (long ox, long oz) = CurrentOrigin;
                string cannonPrompt = Cannons.PromptFor(lastPlayerGaze, ox, oz);
                if (cannonPrompt.Length > 0) return cannonPrompt;
                string kegPrompt = Kegs.PromptFor(lastPlayerGaze, ox, oz);
                if (kegPrompt.Length > 0) return kegPrompt;
            }
            if (IsOnValley && ground.Country?.DoorAt(lastPlayerGaze) is { } foundDoor)
                return $"[E] {(foundDoor.House.Open ? "Close" : "Open")} · {foundDoor.House.Name}";
            if (Pointing.At is null || Pointing.Offered.Count == 0) return "";
            Use first = Pointing.Offered[0];
            if (first.WhyNot is string why) return $"{first.Words} ({why})";
            return Pointing.InHand switch
            {
                InHand.Yes => $"[E] {first.Words}",
                InHand.InTheWay => $"{first.Words} (blocked)",
                InHand.WrongSide => $"{first.Words} (from the other side)",
                _ => $"{first.Words} (move closer)",
            };
        }
    }

    /// <summary>Dynamic physical obstacles for the player body: shut West Gate leaf and the grain wagon.</summary>
    internal ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            obstaclesBuffer.Clear();
            foreach (SpatialEntityCollider door in shutDoors.Colliders.Span)
                obstaclesBuffer.Add(new CharacterObstacle(door.Entity, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), door.Min, door.Max, true, Vector3.Zero, Vector3.Zero));
            Convoy.AppendWagonObstacles(obstaclesBuffer);
            int count = obstaclesBuffer.Count;
            if (count == 0) return ReadOnlyMemory<CharacterObstacle>.Empty;
            if (obstacles.Length < count) obstacles = new CharacterObstacle[count];
            obstaclesBuffer.CopyTo(obstacles);
            return obstacles.AsMemory(0, count);
        }
    }

    internal void BindPlayer(Action<Vector3>? moveOrigin, Action<Vector3, float>? place) =>
        (movePlayerOrigin, placePlayer) = (moveOrigin, place);

    internal void SetOriginMovedListener(Action<WorldOriginCommitReceipt>? listener) =>
        onOriginMoved = listener;

    internal void SetBridgeCubeListeners(
        Action<(int X, int Y, int Z, ushort Slot)[]>? onCleared,
        Action<(int X, int Y, int Z)[]>? onRestored) =>
        (onBridgeCubesCleared, onBridgeCubesRestored) = (onCleared, onRestored);

    internal void SetWheelTrackListener(Action<string, Spot, double>? listener) =>
        Convoy.SetLandmarkTrackListener(listener ?? ((what, spot, at) => RoadTraces.Leaves(what, at, spot)));

    internal void SetPorteHouseCapture(Func<PorteHouseState[]?>? capture) =>
        capturePorteHouses = capture;

    /// <summary>Opens the moving cube Stretch on Valley before 12.5 cm voxel chunks are admitted.</summary>
    internal void BeginCubeStretch()
    {
        Convoy.Journeys.BackToTheRoad();
        ground.BeginCubeStretch(Roster);
    }

    /// <summary>Attaches live 12.5 cm cube ground, residents, doors, gate, lever, Granary bin, and following WalkGrid.</summary>
    internal void EnterCubeGround(ChaosVoxelCountry country, Vector3 playerSceneFeet, float playerYawRadians)
    {
        if (!ground.IsCubeGroundActive) BeginCubeStretch();
        ground.AttachCubeCountry(country);
        ground.SetIndoors(false);
        RegisterValleyDoorsAndSignposts();
        Convoy.RegisterRedgateThings();
        (double wx, double wy, double wz) = country.WorldFromLocal(playerSceneFeet);
        ground.UpdateCubeGround(playerSceneFeet, allowDeferredGrid: false, requireRangeColliders: Range.IsNearRange(wx, wz));
        (long ox, long oz) = CurrentOrigin;
        Range.SyncOrigin(ox, oz);
        Spot playerAt = Atlas.Innermost(new Spot(ChaosMap.Valley, new Vector3((float)wx, (float)wy, (float)wz), playerYawRadians));
        Roster.Send(Player, Whereabouts.At(playerAt));
        SyncValleyWindow(wx, wz, force: true);
        Roster.Step(Clock.Now);
        People.ApplyRestoredPatrolSpots();
        if (Roster.PresenceOf(Player) == Presence.Awake)
            Roster.Walk(Player, playerSceneFeet, playerYawRadians);
        SetOnTop(country);
        Things.ComeAll();
        Convoy.OnClockStop();
        SyncArmoryWithPack();
        Zones.Step();
        NoticingRules.ApplyPendingRestoredNotices();
    }

    /// <summary>
    /// Attaches the voxel country when restoring directly into an active <see cref="RoadTravel"/> trip without waking the
    /// abandoned departure scene, residents, or convoy.
    /// </summary>
    internal void EnterCubeGroundForTravel(ChaosVoxelCountry country)
    {
        if (!ground.IsCubeGroundActive) BeginCubeStretch();
        ground.AttachCubeCountry(country);
        ground.SuspendCubeGround();
        ground.SetIndoors(false);
        RegisterValleyDoorsAndSignposts();
        Convoy.RegisterRedgateThings();
        (long ox, long oz) = CurrentOrigin;
        Range.SyncOrigin(ox, oz);
        Convoy.SeeToTheWagon(stands: false);
        SyncArmoryWithPack();
        Zones.Step();
    }

    /// <summary>Resolve actors embedded by changed ground on load or when a practice crater is filled.</summary>
    internal void SetOnTop(ChaosVoxelCountry country, bool includePlayer = false)
    {
        foreach (ActorId who in Roster.Awake.ToArray())
        {
            if ((who == Player && !includePlayer) || Roster.Where(who) is not Spot spot || !Atlas.Together(spot.Place, ChaosMap.Valley)) continue;
            Standing at = Roster.StandingOf(who);
            (double x, double y, double z) = country.WorldFromLocal(at.Feet);
            double room = country.NearRing.RoomFrom(x, y, z, at.Body.Radius, at.Body.Height);
            if (room <= y + .01) continue;
            Vector3 feet = at.Feet + new Vector3(0, (float)(room - y), 0);
            Roster.Walk(who, feet, at.Yaw);
            if (who == Player) placePlayer?.Invoke(feet, at.Yaw);
        }
    }

    /// <summary>
    /// Resumes directly into an <c>Apart</c> interior (such as the Watchhouse) while keeping live 12.5 cm cube ground
    /// attached and suspended on Valley, so stepping back outside returns cleanly to the cubes with no flat town boxes.
    /// </summary>
    internal void EnterCubeGroundInApart(ChaosVoxelCountry country, Spot apartSpot)
    {
        if (!ground.IsCubeGroundActive) BeginCubeStretch();
        ground.AttachCubeCountry(country);
        ground.SuspendCubeGround();
        ground.SetIndoors(true);
        RegisterValleyDoorsAndSignposts();
        Convoy.RegisterRedgateThings();

        Part apartPart = Layout.ApartPartOf(Atlas, apartSpot);
        ChaosGround.Piece piece = ground.Need(apartPart);
        while (!ground.GoOn(piece)) { }
        ground.Stand(piece, Roster);
        PrepareOrigin(apartSpot, countAsRebase: false);
        Roster.Send(Player, Whereabouts.At(apartSpot));
        Roster.Belong(apartPart.Zero.Place, ChaosPeople.LivingForApart(apartPart));
        Roster.Step(Clock.Now);
        People.ApplyRestoredPatrolSpots();
        Things.ComeAll();
        Convoy.OnClockStop();
        SyncArmoryWithPack();
        Zones.Step();
        NoticingRules.ApplyPendingRestoredNotices();
    }

    /// <summary>Synchronizes live cube stretch, WalkGrid, residents, things, and convoy immediately after a teleport/jump.</summary>
    internal void SyncCubeGroundAfterJump(ChaosVoxelCountry country, Vector3 playerSceneFeet, float playerYawRadians)
    {
        if (!ground.IsCubeGroundActive) return;
        Convoy.Journeys.BackToTheRoad();
        ground.InvalidateCubeWalkGrid(synchronous: true);
        (double wx, double wy, double wz) = country.WorldFromLocal(playerSceneFeet);
        ground.UpdateCubeGround(playerSceneFeet, allowDeferredGrid: false, requireRangeColliders: Range.IsNearRange(wx, wz));
        (long ox, long oz) = CurrentOrigin;
        Range.SyncOrigin(ox, oz);
        Spot playerAt = Atlas.Innermost(new Spot(ChaosMap.Valley, new Vector3((float)wx, (float)wy, (float)wz), playerYawRadians));
        Roster.Send(Player, Whereabouts.At(playerAt));
        SyncValleyWindow(wx, wz, force: true);
        Roster.Step(Clock.Now);
        People.ApplyRestoredPatrolSpots();
        if (Roster.PresenceOf(Player) == Presence.Awake)
            Roster.Walk(Player, playerSceneFeet, playerYawRadians);
        Things.ComeAll();
        Convoy.OnClockStop(allowDuringLanding: true);
        Zones.Step();
        Mage.CheckPlace();
        lastRangeRefreshFeet = PlayerValleyWorldFeet();
        RefreshPlayerSightings();
        LastNotice = $"Arrived in {CurrentPlaceName}.";
    }

    /// <summary>Updates live cube ground readiness and wakes any player/things waiting on the newly ready ground.</summary>
    internal bool RefreshCubeGround(Vector3 playerSceneFeet, float? playerYawRadians = null, bool allowDeferredGrid = true)
    {
        if (!IsOnValley || Travel.IsActive || Crossings.UnderWay is { HoldsWorld: true })
            return !IsOnValley && ground.Here is { Stretch.Ready: true };
        bool wasReady = CubeGroundReady;
        (long curOx, long curOz) = CurrentOrigin;
        bool nearRange = Range.IsNearRange(playerSceneFeet.X + curOx, playerSceneFeet.Z + curOz);
        bool ready = ground.UpdateCubeGround(playerSceneFeet, allowDeferredGrid, requireRangeColliders: nearRange);
        if (ready && !wasReady)
        {
            // If a jump onto unstreamed ground put the player asleep in Roster, wake them at zero elapsed clock time
            // once the cubes settle so Play.HeldBy clears cleanly on this frame.
            if (Ledger.FateOf(Player) == Fate.Alive && Roster.PresenceOf(Player) == Presence.Asleep)
                Roster.Step(Clock.Now);
            if (playerYawRadians is float yaw && Roster.PresenceOf(Player) == Presence.Awake)
                Roster.Walk(Player, playerSceneFeet, yaw);
            Things.ComeAll();
            RefreshPlayerSightings();
        }
        return ready;
    }

    /// <summary>Advances live simulation (people, gate, wagon, clock, uses, following WalkGrid) directly on the 12.5 cm cube ground or active Apart interior.</summary>
    internal bool StepCubeGround(float seconds, Vector3 playerSceneFeet, float playerYawRadians, bool flying, bool allowDeferredGrid = true)
    {
        bool onValley = IsOnValley;
        // Update cube readiness only while on Valley; inside an Apart interior (Watchhouse), readiness comes from ground.Here.
        bool ready = onValley
            ? RefreshCubeGround(playerSceneFeet, flying ? null : playerYawRadians, allowDeferredGrid)
            : ground.Here is { Stretch.Ready: true };
        bool wasHeld = Play.HeldBy is not null;
        StepCrossings();
        if (wasHeld || Play.HeldBy is not null) return false;
        if (!ready && !flying) return false;
        (long curOx, long curOz) = CurrentOrigin;

        step++;
        if (Roster.PresenceOf(Player) == Presence.Awake)
        {
            Roster.Walk(Player, playerSceneFeet, playerYawRadians);
            NoticingRules.RecordPlayerMotion(playerSceneFeet, seconds);
        }
        Convoy.Journeys.Step(seconds, Clock.Pace);
        deferDueDensToLiveStep = onValley && ready;
        try { Clock.Step(seconds); }
        finally { deferDueDensToLiveStep = false; }
        if (onValley && ready)
        {
            (long ox, long oz) = CurrentOrigin;
            Range.SyncOrigin(ox, oz);
            SyncValleyWindow(playerSceneFeet.X + ox, playerSceneFeet.Z + oz, force: false);
        }
        else if (!onValley)
        {
            ground.Step();
        }
        Roster.Step(Clock.Now);
        Notices.Step(Clock.Now);
        // A reload needs both hands. A cast that borrows one interrupts
        // the work at its current stage, even when the view is hidden.
        if (Armory.IsReloading && Casting.Occupied) Armory.CancelReload();
        Armory.Step(seconds, TryDoingOf(Player), Clock.Played - seconds);
        StepGuards(seconds);
        Vector3 sceneOrigin = new(curOx, 0, curOz);
        Cargo.Step(seconds, playerSceneFeet, sceneOrigin, onValley && ready ? ground.Country : null);
        Melee.Prepare(seconds, sceneOrigin);
        Mage.CheckPlace();
        Strikes.Step(seconds);
        Bombs.StepSparks(seconds);
        ChaosVoxelCountry? activeCountry = onValley && ready ? ground.Country : null;
        Cannons.Step(seconds, playerSceneFeet, curOx, curOz, activeCountry);
        Kegs.Step(seconds, playerSceneFeet, curOx, curOz, activeCountry);
        if (activeCountry?.FireSystem.Step(seconds) == true)
        {
            ground.InvalidateCubeWalkGrid(synchronous: false);
            Porte.InvalidateGrid(deferred: true);
            OnAutosaveReason?.Invoke(ChaosSaves.Impact);
        }
        Powder.Finish();
        Melee.Finish();
        ApplyNonLungingPushes();
        if (onValley && ready && Range.DuelActive)
            Range.StepDuel(seconds, this);
        if (onValley && ready && Mage.Active) Mage.Step(seconds);
        Convoy.StepAfterClock(seconds, step);
        People.Step(seconds, playerSceneFeet, step);
        Porte.Step(seconds, playerSceneFeet, onValley && ready ? ground.Country : null, step, allowDeferredGrid);
        StepDens(activeCountry, playerSceneFeet, curOx, curOz);
        Living.UpdateFire(activeCountry, seconds);
        Zones.Step();
        Things.Step(seconds);
        if (ready) Things.ComeAll();
        Uses.Step(seconds);
        Contents.Step();
        SyncArmoryWithPack();
        UpdateOpenScreens();
        edges.Step();
        return true;
    }

    internal void UpdateOpenScreens()
    {
        if (Arranging.Update() is Refusal gone)
        {
            LastPackRefusal = gone;
            LastNotice = gone.Why;
        }
        if (Search.Update() is Refusal closed)
        {
            LastPackRefusal = closed;
            LastNotice = closed.Why;
        }
    }

    internal Doing? TryDoingOf(ActorId who) =>
        Roster.TryGet(who, out Actor? actor) && actor.TryGet(out Doing? doing) ? doing : null;

    internal Doing DoingOf(ActorId who) =>
        TryDoingOf(who) ?? throw new InvalidOperationException($"Actor {who} has no Doing component.");

    internal float BreathOf(ActorId who) => (float)Living.Amount(who, Living.Breath.Track);
    internal double FocusOf(ActorId who) => Living.Amount(who, Living.Focus.Track);
    internal double HealthOf(ActorId who) => Living.Amount(who, Health);

    internal void ResetDuelState(ActorId who)
    {
        Bodies.Change(who, Living.Breath, Living.Amount(who, Living.Breath.Track, maximum: true));
        if (TryDoingOf(who) is Doing d && d.Guard is Guard g)
        {
            g.Release();
            g.Drops();
        }
    }

    internal Hands PlayerGuardHands => Armory.SpellHands || Armory.IsReloading ? Hands.None
        : Weapons.Get(Armory.PrimaryDeed()).GuardWith;

    internal void SetPlayerGuard(bool held)
    {
        if (TryDoingOf(Player) is not { Guard: Guard guard } doing) return;
        Hands need = PlayerGuardHands;
        doing.GuardTakes = need;
        bool allowed = held && need != Hands.None
            && (doing.BusyHands & need) == 0;
        if (allowed == playerGuardHeld) return;
        playerGuardHeld = allowed;
        if (allowed) guard.Press();
        else guard.Release();
    }

    internal Vector3 ConsumePlayerPush()
    {
        Vector3 p = pendingPlayerPush;
        pendingPlayerPush = Vector3.Zero;
        return p;
    }

    internal Vector3 MoveActorStoppingAtWalls(ActorId who, Vector3 feet, Vector3 delta)
    {
        delta.Y = 0f;
        float dist = delta.Length();
        if (dist <= 1e-6f) return feet;

        Vector3 next = feet + delta;
        Vector3 waistFrom = feet + Vector3.UnitY * 0.6f;
        Vector3 waistTo = next + Vector3.UnitY * 0.6f;
        if (Walk.Barriers.Stops(Reaching.Body, waistFrom, waistTo))
            return feet;

        const float minBodySpacing = 0.62f;
        float minSpacingSq = minBodySpacing * minBodySpacing;
        foreach (ActorId other in Roster.Awake)
        {
            if (other == who || Ledger.FateOf(other) != Fate.Alive) continue;
            Vector3 otherFeet = Roster.StandingOf(other).Feet;
            Vector2 sep = new(next.X - otherFeet.X, next.Z - otherFeet.Z);
            if (sep.LengthSquared() < minSpacingSq)
            {
                Vector2 curSep = new(feet.X - otherFeet.X, feet.Z - otherFeet.Z);
                if (sep.LengthSquared() < curSep.LengthSquared())
                    return feet;
            }
        }

        if (IsOnValley)
        {
            // Broken rock and craters differ from the height the land gives, so the cubes come first, where they are loaded.
            if (Walk.FloorUnder(next, .5f, 1) is float floor)
                return next with { Y = floor };
            (long ox, long oz) = CurrentOrigin;
            double standY = Land.StandHeightAt(next.X + ox, next.Z + oz);
            next.Y = (float)Chaos.Land.ChaosVoxelPitch.Snap(standY, Chaos.Land.ChaosVoxelPitch.Medium);
        }
        return next;
    }

    private void StepGuards(float seconds)
    {
        if (seconds <= 0f) return;
        awakeBuffer.Clear();
        foreach (ActorId who in Roster.Awake) awakeBuffer.Add(who);
        foreach (ActorId who in awakeBuffer)
        {
            if (!Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
            GuardNow now = GuardNowOf(who, actor);
            GuardStep gs = doing.Guards(seconds, now);
            if (gs.Spends > 0f) Bodies.Change(who, Living.Breath, -gs.Spends);
        }
    }

    private void ApplyNonLungingPushes()
    {
        awakeBuffer.Clear();
        foreach (ActorId who in Roster.Awake) awakeBuffer.Add(who);
        foreach (ActorId who in awakeBuffer)
        {
            if (!Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
            if (doing.IsComing) continue;
            Vector3 push = doing.Goes();
            if (push.LengthSquared() <= 1e-8f) continue;
            if (who == Player)
            {
                pendingPlayerPush += push;
                continue;
            }
            Standing cur = Roster.StandingOf(who);
            Vector3 next = MoveActorStoppingAtWalls(who, cur.Feet, push);
            if (Vector3.DistanceSquared(next, cur.Feet) > 1e-8f)
                Roster.Walk(who, next, cur.Yaw);
        }
    }

    private GuardNow GuardNowOf(ActorId who, Actor actor)
    {
        Doing? doing = actor.TryGet(out Doing? d) ? d : null;
        Hands need = who == Player ? PlayerGuardHands : Hands.Right;
        if (doing is not null) doing.GuardTakes = need;
        bool forbidden = need == Hands.None;
        return new GuardNow
        {
            Values = guardValues,
            Breath = actor.Get<StatsComponent>().GetTrack(Living.Breath.Track).ValueFloat,
            Hands = doing is not null && (doing.BusyHands & need) != 0 ? GuardHands.Taken : GuardHands.Free,
            Forbidden = forbidden,
        };
    }

    /// <summary>
    /// Keeps residents in sync with the moving cube Stretch: retires non-player actors who fell outside
    /// the loaded window and asks nearby settlement residents (plus ledger actors inside the window) to wake.
    /// </summary>
    private void SyncValleyWindow(double wx, double wz, bool force)
    {
        if (!force && !double.IsNaN(lastWindowSyncX))
        {
            double dx = wx - lastWindowSyncX, dz = wz - lastWindowSyncZ;
            if (dx * dx + dz * dz < 16.0) return; // re-check every 4 m of travel
        }
        lastWindowSyncX = wx;
        lastWindowSyncZ = wz;

        leavingActors.Clear();
        foreach (ActorId who in Roster.Awake)
        {
            if (who == Player) continue;
            if (Porte.HasResident(Ledger.OriginOf(who).Name)) continue;
            if (Roster.Where(who) is Spot at && GroundAt(at) == Ground.Elsewhere)
                leavingActors.Add(who);
        }
        foreach (ActorId who in leavingActors) Roster.Leave(who);
        leavingActors.Clear();

        Placing[]? singleMatch = null;
        activeValleyPlacings.Clear();
        IReadOnlyList<SitePopulation> sites = ValleyCast.SitePopulations;
        for (int i = 0; i < sites.Count; i++)
        {
            SitePopulation pop = sites[i];
            if (double.Hypot(wx - pop.X, wz - pop.Z) > 72.0) continue;
            if (singleMatch is null && activeValleyPlacings.Count == 0)
                singleMatch = pop.Placings;
            else
            {
                if (singleMatch is not null)
                {
                    activeValleyPlacings.AddRange(singleMatch);
                    singleMatch = null;
                }
                activeValleyPlacings.AddRange(pop.Placings);
            }
        }
        if (Range.IsNearRange(wx, wz))
        {
            if (singleMatch is null && activeValleyPlacings.Count == 0)
                singleMatch = Range.SoldierPlacings;
            else
            {
                if (singleMatch is not null)
                {
                    activeValleyPlacings.AddRange(singleMatch);
                    singleMatch = null;
                }
                activeValleyPlacings.AddRange(Range.SoldierPlacings);
            }
        }
        Roster.Belong(ChaosMap.Valley, singleMatch ?? (activeValleyPlacings.Count > 0 ? [.. activeValleyPlacings] : []));
    }

    /// <summary>Rounds any spot to an exact 64 m multiple in Valley (or its apart place) so SceneOrigin always lands on voxel ring boundaries.</summary>
    internal static Spot QuantizeSpot64(Atlas atlas, in Spot spot)
    {
        if (atlas.Together(spot.Place, ChaosMap.Valley))
        {
            Vector3 v = atlas.In(ChaosMap.Valley, spot).Feet;
            return new Spot(ChaosMap.Valley, new Vector3(
                MathF.Floor(v.X / OriginQuantum) * OriginQuantum,
                0f,
                MathF.Floor(v.Z / OriginQuantum) * OriginQuantum));
        }
        return new Spot(spot.Place, new Vector3(
            MathF.Floor(spot.Feet.X / OriginQuantum) * OriginQuantum,
            0f,
            MathF.Floor(spot.Feet.Z / OriginQuantum) * OriginQuantum));
    }

    internal bool FollowOrigin(in Spot spot) => origin.Follow(QuantizeSpot64(Atlas, spot), OriginWithin);

    internal bool FollowOriginWorld(double worldX, double worldZ) =>
        origin.Follow(new Spot(ChaosMap.Valley, new Vector3(
            MathF.Floor((float)worldX / OriginQuantum) * OriginQuantum,
            0f,
            MathF.Floor((float)worldZ / OriginQuantum) * OriginQuantum)), OriginWithin);

    internal void PrepareOrigin(in Spot spot, bool countAsRebase = true)
    {
        Spot target = QuantizeSpot64(Atlas, spot);
        bool together = (ground.Here is null && ground.IsCubeGroundActive && Atlas.Together(target.Place, ChaosMap.Valley))
            || (ground.Here is not null && Atlas.Together(target.Place, ground.Here.Part.Zero.Place));
        if (!together)
            throw new InvalidOperationException($"Cannot rebase SceneOrigin to '{target.Place}' while loaded ground is in '{ground.Here?.Part.Zero.Place ?? "<none>"}'.");
        WorldOriginGlobalPosition want = grounds.InWorld(target);
        (long curX, long curZ) = CurrentOrigin;
        if (want.CellX == curX && want.CellZ == curZ) return;
        int before = originRebases;
        using OriginMove move = origin.Prepare(target);
        move.Commit();
        if (!countAsRebase) originRebases = before;
    }

    internal void PrepareOriginWorld(double worldX, double worldZ, bool countAsRebase = true) =>
        PrepareOrigin(new Spot(ChaosMap.Valley, new Vector3((float)worldX, 0f, (float)worldZ)), countAsRebase);

    /// <summary>Clears actual 12.5 cm deck cubes on a river bridge, refreshes loaded voxel rings, and drops any wagon currently on the span.</summary>
    internal void DestroyBridge(int bridgeIndex)
    {
        (int X, int Y, int Z, ushort Slot)[] cleared = Land.DestroyBridge(bridgeIndex);
        if (cleared.Length > 0) onBridgeCubesCleared?.Invoke(cleared);
        Convoy.HandleBridgeBroken(bridgeIndex, Clock.Now);
        Ranges.Refresh();
    }

    /// <summary>Restores cleared deck cubes on a river bridge, refreshes loaded voxel rings, and notifies any halted convoy or player road trip.</summary>
    internal void RestoreBridge(int bridgeIndex)
    {
        (int X, int Y, int Z)[] restored = Land.RestoreBridge(bridgeIndex);
        if (restored.Length > 0) onBridgeCubesRestored?.Invoke(restored);
        Convoy.NotifyBridgeRestored(bridgeIndex);
        Travel.TryAgain(ChaosValleyLayout.BridgeNorthGateName(bridgeIndex));
        Travel.TryAgain(ChaosValleyLayout.BridgeSouthGateName(bridgeIndex));
        Ranges.Refresh();
    }

    /// <summary>Called after player blasts edit 12.5 cm cubes so any broken bridge drops an active wagon and the WalkGrid re-derives over breaches.</summary>
    internal void NotifyVoxelsEdited()
    {
        foreach (ChaosBridgeCrossing b in Land.Bridges)
            if (Land.IsBridgeDestroyed(b.Index))
                Convoy.HandleBridgeBroken(b.Index, Clock.Now);
        Convoy.RefreshRoadCraters(Clock.Now);
        ground.InvalidateCubeWalkGrid(synchronous: true);
        Porte.InvalidateGrid(deferred: true);
        recoveryGroundBump++;
    }

    /// <summary>Advances the single world clock and off-screen simulation while the player is exploring the voxel country.</summary>
    internal void StepBackground(float seconds)
    {
        if (seconds <= 0f) return;
        if (Convoy.Way is { InPlay: true }) Convoy.Journeys.BackToTheRoad();
        step++;
        Clock.Step(seconds);
        Roster.Step(Clock.Now);
        Zones.Step();
        Dens.Step(Clock.Now);
        Convoy.StepAfterClock(seconds, step);
    }

    private void StepDens(ChaosVoxelCountry? activeCountry, Vector3 playerSceneFeet, long ox, long oz)
    {
        if (Dens.Households.Count == 0) return;
        Vector3? travellerWorld = activeCountry is not null
            ? new Vector3(playerSceneFeet.X + ox, playerSceneFeet.Y, playerSceneFeet.Z + oz)
            : null;

        int smokeCount = 0;
        int targetCount = 0;
        float rain = 0f;
        Func<Vector3, Vector3, bool>? los = null;
        Func<Vector3, Vector3, float, Vector3>? stepOnGround = null;

        if (travellerWorld is Vector3 pWorld && targetCount < denTargetScratch.Length)
            denTargetScratch[targetCount++] = new DenCombatTarget("player", DenTargetKind.Intruder, pWorld, Player.Value);

        // Live grain convoy wagon as a targetable world entity (left untouched in clear air unless smoky or remembered).
        if (Convoy.WagonWorldFeet(Clock.Now) is Vector3 wagonWorld && targetCount < denTargetScratch.Length)
            denTargetScratch[targetCount++] = new DenCombatTarget("grain-convoy", DenTargetKind.Convoy, wagonWorld, 0, IsSmoky: false);

        if (activeCountry is not null)
        {
            rain = activeCountry.Atmosphere.LastAir.Rain;
            if (activeCountry.FireSystem.HasHeat)
            {
                ReadOnlySpan<FireSpot> burning = activeCountry.FireSystem.Burning;
                int cap = Math.Min(burning.Length, denSmokeScratch.Length);
                for (int i = 0; i < cap; i++)
                {
                    Vector3 wp = new(burning[i].Position.X + ox, burning[i].Position.Y, burning[i].Position.Z + oz);
                    denSmokeScratch[smokeCount++] = new DenSmokeSource(wp, 0.85f, IsFire: true, SourceId: "world-fire");
                    if (targetCount < denTargetScratch.Length)
                        denTargetScratch[targetCount++] = new DenCombatTarget($"fire:{i}", DenTargetKind.Fire, wp);
                }
            }

            // Awake nearby non-player actors (other factions, guards, road-band) on the Valley.
            foreach (ActorId who in Roster.Awake)
            {
                if (who == Player || targetCount >= denTargetScratch.Length) continue;
                if (Ledger.FateOf(who) != Fate.Alive) continue;
                if (Roster.Where(who) is not Spot sp || !Atlas.Together(sp.Place, ChaosMap.Valley)) continue;
                Vector3 actorWorld = Atlas.In(ChaosMap.Valley, sp).Feet;
                denTargetScratch[targetCount++] = new DenCombatTarget(Ledger.OriginOf(who).Name, DenTargetKind.FactionActor, actorWorld, who.Value);
            }

            los = (a, b) =>
            {
                // Only cast real Engine voxel rays when both endpoints lie inside the loaded Ring-0 collision reach.
                double midX = 0.5 * (a.X + b.X), midZ = 0.5 * (a.Z + b.Z);
                double dx = midX - (playerSceneFeet.X + ox), dz = midZ - (playerSceneFeet.Z + oz);
                if (dx * dx + dz * dz > (ChaosGround.CubeStretchRadius - 4f) * (ChaosGround.CubeStretchRadius - 4f))
                    return true;
                Vector3 la = activeCountry.LocalFromWorld(a.X, a.Y, a.Z);
                Vector3 lb = activeCountry.LocalFromWorld(b.X, b.Y, b.Z);
                return !Walk.Barriers.Stops(Reaching.Look, la, lb);
            };

            stepOnGround = (fromWorld, goalWorld, maxStep) =>
            {
                Vector3 diff = goalWorld - fromWorld;
                float horiz = MathF.Sqrt(diff.X * diff.X + diff.Z * diff.Z);
                float nx, nz;
                if (horiz <= maxStep) { nx = goalWorld.X; nz = goalWorld.Z; }
                else { float frac = maxStep / horiz; nx = fromWorld.X + diff.X * frac; nz = fromWorld.Z + diff.Z * frac; }

                double distToViewerSq = Math.Pow(nx - (playerSceneFeet.X + ox), 2) + Math.Pow(nz - (playerSceneFeet.Z + oz), 2);
                double ny;
                if (distToViewerSq <= (ChaosGround.CubeStretchRadius - 2f) * (ChaosGround.CubeStretchRadius - 2f))
                {
                    // Sample real 12.5 cm voxel floor (supporting cave interiors AND exterior slopes!).
                    ny = activeCountry.NearRing.RoomFrom(nx, fromWorld.Y - 0.55, nz, 0.45f, 2.40f);
                }
                else
                {
                    ny = Land.StandHeightAt(nx, nz);
                }
                return new Vector3(nx, (float)ny, nz);
            };
        }

        Dens.Step(Clock.Now, travellerWorld, "player", denSmokeScratch.AsSpan(0, smokeCount), rain, los, denTargetScratch.AsSpan(0, targetCount), stepOnGround);
        ApplyDenCombatEffects(activeCountry, ox, oz);
    }

    private void ApplyDenCombatEffects(ChaosVoxelCountry? activeCountry, long ox, long oz)
    {
        IReadOnlyList<DenCombatEffect> effects = Dens.LastStepEffects;
        for (int i = 0; i < effects.Count; i++)
        {
            DenCombatEffect fx = effects[i];
            switch (fx.Kind)
            {
                case DenCombatEffectKind.DamageAndMoveActor:
                    if (fx.TargetActorId != 0)
                    {
                        ActorId victim = new(fx.TargetActorId);
                        if (Ledger.FateOf(victim) == Fate.Alive)
                        {
                            if (fx.Damage > 0)
                                Harm.Hurt(victim, new Blow((float)fx.Damage, $"mantle.{fx.Role}", Player));
                            if (fx.BreathDrain > 0)
                                Bodies.Change(victim, Living.Breath, -(float)fx.BreathDrain);
                            if (fx.Displacement.LengthSquared() > 1e-4f)
                            {
                                if (victim == Player)
                                    pendingPlayerPush += fx.Displacement;
                                else if (Roster.PresenceOf(victim) == Presence.Awake)
                                {
                                    Standing cur = Roster.StandingOf(victim);
                                    Vector3 next = MoveActorStoppingAtWalls(victim, cur.Feet, fx.Displacement);
                                    if (Vector3.DistanceSquared(next, cur.Feet) > 1e-8f)
                                        Roster.Walk(victim, next, cur.Yaw);
                                }
                            }
                        }
                    }
                    break;

                case DenCombatEffectKind.SeizeActor:
                    if (fx.TargetActorId == Player.Value)
                        playerSeizedUntil = Math.Max(playerSeizedUntil, Clock.Now + fx.HoldSeconds);
                    break;

                case DenCombatEffectKind.QuenchFire:
                    if (activeCountry is not null)
                    {
                        Vector3 local = new(fx.WorldPosition.X - ox, fx.WorldPosition.Y, fx.WorldPosition.Z - oz);
                        activeCountry.FireSystem.SplashWater(local, MathF.Max(1.2f, fx.QuenchRadius), 10f);
                    }
                    break;
            }
        }
    }

    internal void ReshapePlayer(BodySize size)
    {
        PlayerCrouches = size.Height < ChaosPeople.PersonSize.Height;
        PlayerOnFoot = PlayerOnFoot with { Stance = PlayerCrouches ? CharacterStance.Crouched : CharacterStance.Standing };
        Roster.Reshape(Player, new Body(size));
    }

    internal RecoveryRules CreateRecoveryRules() => new()
    {
        RefusesRecovery = RefusesRecovery,
        RefusesCandidate = RefusesRecoveryCandidate,
    };

    private string? RefusesRecovery(Spot current)
    {
        if (Play.HeldBy is not null || Travel.IsActive || Crossings.HoldsWorld)
            return "world is held";
        if (Ledger.FateOf(Player) != Fate.Alive)
            return "player cannot move";
        if (Atlas.Together(current.Place, ChaosMap.Valley) != IsOnValley)
            return "place changed";
        return null;
    }

    private string? RefusesRecoveryCandidate(Spot current, Spot candidate, RecoverySource source, BodySize body)
    {
        if (!Atlas.Together(current.Place, candidate.Place))
            return "different ground";
        if (GroundAt(candidate) != Ground.Ready)
            return "ground is not ready";
        if (ground.InABox(candidate))
            return "inside solid structure";
        if (!Atlas.Together(candidate.Place, ChaosMap.Valley))
            return null;

        Vector3 fromWorld = Atlas.In(ChaosMap.Valley, current).Feet;
        Vector3 toWorld = Atlas.In(ChaosMap.Valley, candidate).Feet;

        ChaosColumn toCol = Land.ColumnAt(toWorld.X, toWorld.Z);
        if (toCol.WaterKind != ChaosWaterKind.None && toWorld.Y < toCol.WaterY - 0.15)
            return "underwater";

        if (Convoy.GateShut && CrossesShutWestGate(fromWorld, toWorld))
            return "shut West Gate";

        if (Land.HasVoxelEdits && CrossesBrokenBridge(fromWorld, toWorld))
            return "broken bridge";

        return null;
    }

    private bool CrossesShutWestGate(Vector3 fromWorld, Vector3 toWorld)
    {
        Vector3 a = ChaosStructures.RotateQuarter(fromWorld - Layout.RedgateOrigin, -Layout.RedgateQuarterTurns);
        Vector3 b = ChaosStructures.RotateQuarter(toWorld - Layout.RedgateOrigin, -Layout.RedgateQuarterTurns);
        const float gateX = ChaosMap.WestGateX;
        if (MathF.Abs(a.X - gateX) > 10f && MathF.Abs(b.X - gateX) > 10f) return false;
        if (MathF.Abs(a.Z) > 10f && MathF.Abs(b.Z) > 10f) return false;
        if (MathF.Abs(b.X - gateX) < 0.45f && MathF.Abs(b.Z) <= 3.1f) return true;
        float da = a.X - gateX, db = b.X - gateX;
        if (da * db > 0f) return false;
        float t = MathF.Abs(b.X - a.X) > 1e-5f ? (gateX - a.X) / (b.X - a.X) : 0.5f;
        float crossZ = a.Z + (b.Z - a.Z) * Math.Clamp(t, 0f, 1f);
        return MathF.Abs(crossZ) <= 3.4f;
    }

    private bool CrossesBrokenBridge(Vector3 fromWorld, Vector3 toWorld)
    {
        bool nearDestroyed = false;
        foreach (ChaosBridgeCrossing bridge in Land.Bridges)
        {
            if (!Land.IsBridgeDestroyed(bridge.Index)) continue;
            double reach = bridge.WidthMetres + 24.0;
            double reachSq = reach * reach;
            double dFromSq = (fromWorld.X - bridge.X) * (fromWorld.X - bridge.X) + (fromWorld.Z - bridge.Z) * (fromWorld.Z - bridge.Z);
            double dToSq = (toWorld.X - bridge.X) * (toWorld.X - bridge.X) + (toWorld.Z - bridge.Z) * (toWorld.Z - bridge.Z);
            if (dFromSq <= reachSq || dToSq <= reachSq)
            {
                nearDestroyed = true;
                break;
            }
        }
        if (!nearDestroyed) return false;

        float horiz = Vector2.Distance(new(fromWorld.X, fromWorld.Z), new(toWorld.X, toWorld.Z));
        if (horiz <= 0.05f) return false;

        Vector3 offset = SceneOffset(ChaosMap.Valley);
        int steps = Math.Clamp((int)MathF.Ceiling(horiz / 0.20f), 2, 48);
        SpatialQueryFilter anything = new(uint.MaxValue, uint.MaxValue);
        for (int i = 1; i < steps; i++)
        {
            Vector3 p = Vector3.Lerp(fromWorld, toWorld, i / (float)steps);
            ChaosColumn col = Land.ColumnAt(p.X, p.Z);
            if (col.WaterKind == ChaosWaterKind.None && !col.IsOnBridge) continue;

            Vector3 sceneOrigin = new(p.X + offset.X, p.Y + 0.6f, p.Z + offset.Z);
            SpatialHit hit = engine.Spatial.CastRay(new SpatialRaycastRequest(
                Session, sceneOrigin, -Vector3.UnitY, 1.6f, anything, default, default, default));
            if (hit.Present && hit.StartSolid) continue;
            if (!hit.Present) return true;
            if (col.WaterKind != ChaosWaterKind.None && hit.Point.Y < col.WaterY - 0.1f) return true;
        }
        return false;
    }

    /// <summary>Updates what the player is pointing at from their current gaze.</summary>
    internal void Look(in Gaze gaze)
    {
        lastPlayerGaze = gaze;
        if (Travel.IsActive || Crossings.HoldsWorld || WaitsForCubeGround)
        {
            Pointing.Forget();
            return;
        }
        Pointing.Look(gaze);
    }

    /// <summary>Uses the first offered action on whatever the player is pointing at.</summary>
    internal Refusal? UsePointed()
    {
        if (WaitsForCubeGround) return new(RefusalKind.NotReady, NotReadyYet);
        if (Travel.IsActive || Crossings.HoldsWorld) return null;
        if (IsOnValley)
        {
            (long ox, long oz) = CurrentOrigin;
            if (Cannons.TryToggleMan(lastPlayerGaze, ox, oz)) return null;
            if (Kegs.TryLightPointed(lastPlayerGaze, ox, oz)) return null;
        }
        if (IsOnValley && ground.Country?.DoorAt(lastPlayerGaze) is { } hitDoor)
        {
            ChaosValleyTown town = hitDoor.Town;
            PorteHouse house = hitDoor.House;
            if (house.InSwing(PlayerSpot.Feet - town.Site.Origin))
            {
                LastNotice = "Step clear of the swing.";
                return null;
            }
            town.Toggle(house);
            ground.InvalidateCubeWalkGrid(synchronous: false);
            Porte.InvalidateGrid(deferred: true);
            recoveryGroundBump++;
            OnAutosaveReason?.Invoke(ChaosSaves.Impact);
            return null;
        }
        if (Pointing.At is not Usable at || Pointing.Offered.Count == 0) return null;
        Refusal? refusal = Uses.Begin(Player, Pointing.Named(0));
        if (refusal is not null) LastNotice = refusal.Why;
        return refusal;
    }

    /// <summary>Uses a specific thing or person by ID (for tests and scripted actions).</summary>
    internal Refusal? UseThing(string id)
    {
        if (WaitsForCubeGround) return new(RefusalKind.NotReady, NotReadyYet);
        Refusal? refusal = Uses.Begin(Player, id);
        if (refusal is not null) LastNotice = refusal.Why;
        return refusal;
    }

    /// <summary>Synchronizes the player's latest pose, on-foot stance, and recovery state into the roster before taking a save snapshot.</summary>
    internal void SyncPlayer(Vector3 playerFeet, float playerYawRadians, float playerPitchDegrees, bool crouched) =>
        SyncPlayer(playerFeet, playerYawRadians, playerPitchDegrees,
            new OnFootState(crouched ? CharacterStance.Crouched : CharacterStance.Standing, StandWaits: false),
            PlayerRecovery);

    internal void SyncPlayer(Vector3 playerFeet, float playerYawRadians, float playerPitchDegrees, OnFootState onFoot, RecoveryState? recovery = null)
    {
        PlayerPitchDegrees = playerPitchDegrees;
        PlayerOnFoot = onFoot;
        PlayerRecovery = recovery;
        bool crouched = onFoot.Stance == CharacterStance.Crouched;
        if (crouched != PlayerCrouches)
            ReshapePlayer(crouched ? crouchedSize : ChaosPeople.PersonSize);
        if (!Travel.IsActive && !Crossings.HoldsWorld && Roster.PresenceOf(Player) == Presence.Awake)
        {
            Roster.Walk(Player, playerFeet, playerYawRadians);
            if (IsOnValley)
            {
                Vector3 valleyFeet = PlayerValleyWorldFeet();
                if (lastRangeRefreshFeet is not Vector3 prev || Vector3.DistanceSquared(valleyFeet, prev) >= 16f)
                {
                    lastRangeRefreshFeet = valleyFeet;
                    RefreshPlayerSightings();
                }
            }
        }
    }

    /// <summary>Passes <paramref name="worldSeconds"/> on the single world clock in due order.</summary>
    internal void Rest(double worldSeconds)
    {
        if (Travel.IsActive)
        {
            if (worldSeconds > 0)
            {
                Travel.Wait(worldSeconds);
                Travel.Advance(worldSeconds);
            }
            return;
        }
        if (worldSeconds > 0) OnBeforeTimePass?.Invoke(ChaosSaves.Resting);
        Convoy.Journeys.BackToTheRoad();
        Clock.Begin("resting", worldSeconds);
        Clock.Pass();
        Roster.Step(Clock.Now);
        Notices.Passes(Clock.Now);
        People.ReviewAt(Clock.Now);
        Porte.AfterTimePassed();
        Dens.Step(Clock.Now);
        Zones.Step();
        Convoy.OnClockStop();
    }

    /// <summary>Advances active place crossings (and re-issues any restored travel landing) even while the world is held for loading.</summary>
    internal void StepCrossings()
    {
        crossing = true;
        try
        {
            Travel.ContinueLanding();
            Crossings.Step();
        }
        finally
        {
            crossing = false;
        }
    }

    private bool HasAwakeRecipeActor()
    {
        if (IsOnValley && (Porte.IsAwake || PeopleBench.Count > 0 || (Mage.Active && Roster.PresenceOf(Mage.Who) == Presence.Awake)))
            return true;
        foreach (ActorId who in Roster.Awake)
        {
            if (who == Player) continue;
            if (ValleyCast.Contains(Ledger.OriginOf(who).Name))
                return true;
        }
        return false;
    }

    /// <summary>Publishes all dynamic visuals (residents, convoy, gate, doors, signposts) to the Engine.</summary>
    internal void Publish(AppearanceFact? extra = null, ReadOnlySpan<AppearanceFact> more = default, Vector3? viewerScenePos = null, Vector3? channelPoint = null)
    {
        ulong id = 1;
        Vector3 viewPos = viewerScenePos ?? (PlayerSceneFeet + Vector3.UnitY * 1.6f);
        ChaosPersonRenderer? renderer = null;
        if (personRenderer is not null || HasAwakeRecipeActor())
        {
            renderer = EnsurePersonRenderer();
            renderer.SeenFrom = viewPos;
            renderer.BeginFrame(step);
        }
        People.Draw(boxes, ref id, renderer, ValleyCast, Clock.Played);
        if (IsOnValley)
        {
            Porte.Draw(viewPos, ref id);
            if (PeopleBench.Count > 0)
                PeopleBench.Draw(EnsurePersonRenderer(), ground.Country, Clock.Played, PlayerSceneFeet.Y);
        }
        Convoy.Draw(boxes, ref id, renderer, ValleyCast, Clock.Played);
        ChaosLivingDebug.Draw(this, boxes, ref id);
        SpellView.Draw(ref id, channelPoint, lastPlayerGaze);
        if (IsOnValley)
        {
            Range.Draw(boxes, ref id, this);
            if (Roster.PresenceOf(Player) == Presence.Awake)
            {
                (long ox, long oz) = CurrentOrigin;
                Cargo.Draw(boxes, ref id, new(ox, 0, oz), PlayerSceneFeet);
            }
        }
        drawnThings.Clear();
        if (!Travel.IsActive && Roster.Where(Player) is Spot at) Things.About(drawnThings, at.Place);
        foreach (Thing thing in drawnThings)
        {
            if (thing.Stands is not Placed placed) continue;
            if (thing.Id is ChaosMap.GrainWagonId or ChaosMap.WestGateId or ChaosMap.WestGateLeverId or ChaosMap.GranaryBinId) continue;
            if (thing.Id is ChaosMap.RedgateChestId or ChaosMap.RangeChestId)
            {
                Vector3 sz = placed.Shape.Boxes[0].Max - placed.Shape.Boxes[0].Min;
                boxes.Draw(id++, new Box(placed.Bounds.Middle, sz, ChaosMap.Crate), placed.Turn);
                boxes.Draw(id++, new Box(placed.Bounds.Middle + Vector3.UnitY * (sz.Y * 0.28f), new(sz.X + .03f, .07f, sz.Z + .03f), ChestTrim), placed.Turn);
                continue;
            }
            if (thing.Id.StartsWith(ChaosGoods.BagKind, StringComparison.Ordinal))
            {
                Vector3 sz = placed.Shape.Boxes[0].Max - placed.Shape.Boxes[0].Min;
                boxes.Draw(id++, new Box(placed.Bounds.Middle, sz, SatchelLeather), placed.Turn);
                continue;
            }
            bool isSign = thing.Id is "northbank-post" or "redgate-post";
            Vector3 size = placed.Shape.Boxes[0].Max - placed.Shape.Boxes[0].Min;
            boxes.Draw(id++, new Box(placed.Bounds.Middle, size, isSign ? SignTimber : Oak), placed.Turn);
        }
        if (more.IsEmpty) boxes.Publish(extra);
        else boxes.Publish(extra, more);
    }

    internal ChaosSave Save()
    {
        PorteHouseState[]? porteHouses = capturePorteHouses is not null ? capturePorteHouses() : initialPorteHouses;
        if (porteHouses is { Length: 0 }) porteHouses = null;
        RecoveryState? savedRecovery = PlayerRecovery is { LastSound: not null } or { Held: true } or { Last: not null }
            ? PlayerRecovery
            : null;
        IReadOnlyList<RangePairState> savedRanges = Ranges.Read();
        IReadOnlyList<SightingWatchState> savedSightings = Sightings.Read();
        RoadTraces.Forget(Clock.Now - ChaosWeather.TrackDryLifetimeSeconds);
        TracesState savedTraces = RoadTraces.Read();
        IReadOnlyList<ChasedNoticeSave>? savedChased = NoticingRules.SaveActive();
        IReadOnlyList<FieldRoadState> savedFieldRoads = FieldRoadState.Capture(Travel, Layout.TravelNetwork);
        WagonTrailState? savedTrail = WagonTrail == new WagonTrailState() ? null : WagonTrail;
        return new(Ledger.Read(), Things.Read(), Clock.Read(), Convoy.Journeys.Read(), People.Posts.Read(), Convoy.Gate, Convoy.Delivered, Convoy.ArrivedAt, Days, PlayerCrouches, People.ReadPatrols(Ledger), PlayerPitchDegrees, step, Reports.Save(Clock.Now), Grain.Save(), Convoy.Returning, Convoy.WagonAtNorthbank, People.SavePostsState(), Land.Seed, Land.HasVoxelEdits ? Land.ExportChunkEdits() : null, Armory.Save(), Cargo.Save(), RockHasShape: true, Hotbar: Hotbar.Save(), LitBombs: Bombs.Save(), PorteHouses: porteHouses, PorteLife: Porte.Save(), Cannons: Cannons.Save(), PowderKegs: Kegs.Save(), Zones: Zones.Save(), PracticeCuts: Mage.SaveCuts(), Travel: Travel.Read(), Spells: Casting.Save(), Fight: SaveFight(), KnownRoadBlocks: TravelRules.SaveKnownBlocks(), OnFoot: PlayerOnFoot, Recovery: savedRecovery, Ranges: savedRanges.Count > 0 ? savedRanges : null, Meeting: Meetings.Read(), PassedConvoyId: Travel.IsActive ? TravelRules.PassedConvoyId : null, ChasedNotices: savedChased, HostileWatchers: NoticingRules.SaveHostiles(), FieldRoads: savedFieldRoads.Count > 0 ? savedFieldRoads : null, TravelMode: TravelRules.TravelMode, Sightings: savedSightings.Count > 0 ? savedSightings : null, RoadTraces: savedTraces.Each.Count > 0 ? savedTraces : null, WagonTrail: savedTrail, RoadBand: RoadBand.Save(), PassedBandRun: Travel.IsActive ? TravelRules.PassedBandRun : null, ValleyDrawn: ValleyCast.Save(), Dens: Dens.Save());
    }

    private FightSave? SaveFight()
    {
        StrikesState strikesState = Strikes.Save();
        HashSet<ActorId>? activeStrikers = null;
        if (strikesState.UnderWay.Count > 0)
        {
            activeStrikers = [];
            foreach (UnderWayState uw in strikesState.UnderWay) activeStrikers.Add(uw.Who);
        }
        List<ActorFightState>? actors = null;
        DoingState defaultDoing = new();
        GuardState defaultGuard = new Guard().State;
        foreach (ActorId who in Roster.Awake)
        {
            if (!Roster.TryGet(who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
            DoingState ds = doing.State;
            GuardState gs = doing.Guard?.State ?? defaultGuard;
            bool inUnderWay = activeStrikers is not null && activeStrikers.Contains(who);
            if (inUnderWay || ds != defaultDoing || gs != defaultGuard)
            {
                Spot? spot = who != Player ? Roster.Where(who) : null;
                (actors ??= []).Add(new ActorFightState(who, ds, gs, spot));
            }
        }
        actors?.Sort(static (a, b) => a.Who.Value.CompareTo(b.Who.Value));
        PressureState? pressure = Strikes.KeepsPressure(Player);
        IReadOnlyList<BeamedTargetSave>? beamed = Spells.SaveBeamed();
        if (strikesState.NextDeed <= 1
            && strikesState.UnderWay.Count == 0
            && strikesState.Shots.Count == 0
            && actors is null
            && pressure is null
            && beamed is null
            && pendingPlayerPush == Vector3.Zero)
            return null;
        return new FightSave(strikesState, actors, pressure, beamed, pendingPlayerPush);
    }

    /// <summary>
    /// Restores fights under way after the ledger, roster, and awake actors are in place:
    /// actor <see cref="Doing.State"/> &amp; <see cref="Guard.State"/>, <see cref="Strikes"/> blows/casts/shots,
    /// player pressure, active beam locks, and lit <see cref="Blasts"/> charges, followed by player key-release hygiene.
    /// </summary>
    internal void RestoreSavedFight(Vector3 playerEyes, Vector3 playerForward)
    {
        FightSave? fight = pendingFightRestore;
        LitState[]? litBombs = pendingLitBombsRestore;
        pendingFightRestore = null;
        pendingLitBombsRestore = null;

        if (fight is not null)
        {
            if (fight.Actors is { Count: > 0 } actors)
            {
                foreach (ActorFightState one in actors)
                {
                    if (!Roster.TryGet(one.Who, out Actor? actor) || !actor.TryGet(out Doing? doing)) continue;
                    if (one.At is Spot savedSpot && one.Who != Player && Roster.PresenceOf(one.Who) == Presence.Awake
                        && Atlas.Together(savedSpot.Place, Roster.StandingOf(one.Who).Place))
                    {
                        Roster.Walk(one.Who, Roster.InScene(savedSpot.Place, savedSpot.Feet), savedSpot.Yaw);
                    }
                    doing.State = one.Doing;
                    if (doing.Guard is Guard guard) guard.State = one.Guard;
                }
            }

            IReadOnlyList<string> dropped = Strikes.Restore(fight.Strikes,
                (who, name) => ResolveSavedAttack(who, name, fight.Strikes));
            Spells.RestoreFlights();
            if (dropped.Count > 0)
            {
                // RangeMage is intentionally sent Away on load (practice drill), so its dropped in-progress cast is expected.
                int expectedDrops = 0;
                foreach (UnderWayState uw in fight.Strikes.UnderWay)
                {
                    if (uw.Who != Mage.Who) continue;
                    if (uw.Attack is not null) expectedDrops++;
                    if (uw.Ready is not null) expectedDrops++;
                }
                if (dropped.Count > expectedDrops)
                    Warn($"Dropped {dropped.Count - expectedDrops} unknown or absent combat attack(s) on load: {string.Join(", ", dropped)}.");
            }

            if (fight.PlayerPressure is { } pressure)
                Strikes.Restores(Player, pressure);

            Spells.RestoreBeamed(fight.Beamed);
            pendingPlayerPush = fight.PendingPlayerPush;

            // Commands already committed keep running. Only actions
            // depending on a physically held key are released on load.
            foreach (UnderWayState action in fight.Strikes.UnderWay)
            {
                if (action.Who != Player) continue;
                if (action.Ready is { } held) Strikes.PutsAway(Player, deed: held.Deed);
                if (action.Making is { } making) Strikes.PutsAway(Player, deed: making.Deed);
                if (action.Is == DoingIs.Keeping) Strikes.LetsGo(Player, deed: action.Deed);
                else if (action.Attack is string name && Spells.Book.Spells.TryGetValue(name, out var spell) && spell.Every > 0)
                    Strikes.PutsAway(Player, deed: action.Deed);
            }
            if (TryDoingOf(Player) is Doing playerDoing)
            {
                playerDoing.GuardTakes = PlayerGuardHands;
                playerDoing.Guard?.Release();
                if (playerDoing.Of(Hands.Right) is { Is: DoingIs.Warning or DoingIs.Committed,
                    Attack: { Speed: 0, Cast: null } atk } && !WeaponIds.IsBomb(atk.Name))
                {
                    Melee.Begin(atk);
                    Melee.Aim(playerEyes, playerForward);
                }
            }
        }

        Bombs.Restore(litBombs);
    }

    private Attack? ResolveSavedAttack(ActorId who, string name, StrikesState state)
    {
        if (Spells.Book.Spells.ContainsKey(name))
        {
            // In-flight shots carry their own force. A cast still winding up
            // needs the hand at the start of the deed, not today's equipment.
            string? lane = state.UnderWay.FirstOrDefault(a => a.Who == who && a.Attack == name)?.Hand;
            return Spells.For(who, name, lane switch
            {
                "left" => Hands.Left, "right" => Hands.Right, _ => Hands.Both
            });
        }
        if (who == Player && Weapons.TryGet(name, out WeaponSpec spec))
            return spec.ToAttack();
        if (who != Player && SoldierBlows.TryGet(name, out SoldierBlowSpec? soldierBlow))
            return soldierBlow.ToAttack();
        if (Weapons.TryGet(name, out WeaponSpec fallback))
            return fallback.ToAttack();
        return null;
    }

    internal string SaveJson() => JsonSerializer.Serialize(Save(), ChaosSaveJson.Default.ChaosSave);

    internal static ChaosSave LoadJson(string json) =>
        JsonSerializer.Deserialize(json, ChaosSaveJson.Default.ChaosSave) ?? throw new InvalidOperationException("Invalid Chaos save JSON.");

    private void RegisterValleyDoorsAndSignposts()
    {
        foreach ((DoorSide side, DoorSide other) in Layout.Links)
        {
            if (!Atlas.Together(side.At.Place, ChaosMap.Valley)) continue;
            Vector3 size = side.IsSignpost ? SignSize : DoorSize;
            Shape shape = side.IsSignpost ? SignShape : DoorShape;
            Spot placedAt = side.At with { Feet = side.At.Feet + Facing.Forward(side.At.Yaw) * (size.Z / 2) + Vector3.UnitY * (size.Y / 2) };
            Things.Add(side.Id, placedAt, shape, thing =>
            {
                Use use = new(new(side.Verb, side.Words), side.Words);
                if (side.IsSignpost)
                {
                    bool toNorthbank = side.Id == ChaosMap.NorthbankPost.Id;
                    thing.Give(new OneUse(use, _ => StartSignpostTravel(toNorthbank)) { WhyNot = SignpostTravelRefusal })
                        .Give(new Called(side.Id, Kind: ThingKind.Place));
                }
                else
                {
                    thing.Give(new LeadsTo(Crossings, use, side.At, other.At) { Then = OnCrossingEnd })
                        .Give(new Called(side.Id, Kind: ThingKind.Place));
                }
            });
        }
        RegisterSupplyChests();
    }

    private void RegisterSupplyChests()
    {
        Things.Add(ChaosMap.RedgateChestId, new Spot(ChaosMap.Valley, Layout.RedgateOrigin + Layout.RedgateChestBox.Centre), Layout.RedgateChestBox.Shape(), chest => chest
            .Give(new HoldsThings(Contents)
            {
                Look = ChaosInventory.LookInChest,
                LookEmpty = ChaosInventory.LookInChestEmpty,
                Fills = filling =>
                {
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.CarbineAmmo, 24);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.RevolverAmmo, 36);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.FlintAmmo, 24);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Bomb, 6);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Bandage, 4);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Hardtack, 4);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Grain, 2);
                },
            })
            .Give(new Called(ChaosMap.RedgateChestId)));

        Vector3 rangeChestFoot = new(Range.FiringWorld.X + 1.2f, (float)ChaosVoxelPitch.Snap(Land.StandHeightAt(Range.FiringWorld.X + 1.2f, Range.FiringWorld.Z + 2.0f), ChaosVoxelPitch.Medium), Range.FiringWorld.Z + 2.0f);
        Box rangeChestBox = new(Vector3.UnitY * 0.36f, new(1.1f, 0.72f, 0.75f), ChaosMap.Crate);
        Things.Add(ChaosMap.RangeChestId, new Spot(ChaosMap.Valley, rangeChestFoot + Vector3.UnitY * 0.36f), rangeChestBox.Shape(), chest => chest
            .Give(new HoldsThings(Contents)
            {
                Look = ChaosInventory.LookInChest,
                LookEmpty = ChaosInventory.LookInChestEmpty,
                Fills = filling =>
                {
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.CarbineAmmo, 40);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.RevolverAmmo, 48);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.FlintAmmo, 40);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Bomb, 8);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Bandage, 3);
                    goods.Put(filling.Edit, filling.Container, ChaosGoods.Hardtack, 3);
                },
            })
            .Give(new Called(ChaosMap.RangeChestId)));
    }

    private Shape MakeDroppedBag(string kind, Actor thing)
    {
        thing.Give(new Loose())
            .Give(new HoldsThings(Contents)
            {
                Look = ChaosInventory.LookInBag,
                LookEmpty = ChaosInventory.LookInBag,
                GoesWhenEmpty = true,
            })
            .Give(new Called(Sort: ChaosGoods.BagKind));
        return BagShape;
    }

    private void OnPartLoaded(Part part)
    {
        foreach ((DoorSide side, DoorSide other) in Layout.Links)
        {
            if (Atlas.Together(side.At.Place, ChaosMap.Valley)) continue;
            if (Layout.ApartPartOf(Atlas, side.At) != part) continue;
            Vector3 size = side.IsSignpost ? SignSize : DoorSize;
            Shape shape = side.IsSignpost ? SignShape : DoorShape;
            Spot placedAt = side.At with { Feet = side.At.Feet + Facing.Forward(side.At.Yaw) * (size.Z / 2) + Vector3.UnitY * (size.Y / 2) };
            Things.Add(side.Id, placedAt, shape, thing =>
            {
                Use use = new(new(side.Verb, side.Words), side.Words);
                thing.Give(new LeadsTo(Crossings, use, side.At, other.At) { Then = OnCrossingEnd })
                    .Give(new Called(side.Id, Kind: ThingKind.Place));
            });
        }
        Convoy?.OnPartLoaded(part);
        Things.ComeAll();
        recoveryGroundBump++;
    }

    private void OnCrossingEnd(TripEnd end)
    {
        Pointing.Forget();
        if (end.Arrived)
        {
            PrepareOrigin(PlayerSpot);
            if (IsOnValley)
            {
                Vector3 local = PlayerSceneFeet;
                ground.UpdateCubeGround(local, allowDeferredGrid: false);
                ground.SyncAtmosphere(local, forceRefresh: true, underRoof: IsUnderRoof);
            }
            Convoy.Journeys.Step(0, pace);
            Zones.Step();
            Mage.CheckPlace();
            LastNotice = $"Arrived in {CurrentPlaceName}.";
        }
        else if (end.Why is string why) LastNotice = why;
    }

    // IActorMaker

    public void Make(ActorId who, Actor actor, ActorOrigin origin, ActorKept? kept, string? notes)
    {
        actor.Add(new Body(origin.Name == "player" && PlayerCrouches ? crouchedSize : ChaosPeople.PersonSize));
        actor.Add(new Side(SideOf(origin)));
        actor.Add(new Doing { Guard = new Guard() });
        Living.Make(who, actor, kept);

        bool isBandMember = RoadBand?.IsMember(who) == true;
        if (who == Player || isBandMember || kept?.Pack is not null)
        {
            // Retain what a fallen person actually carried. HoldsThings opens the
            // pack to another actor only once the ledger records the death.
            Container packContainer = isBandMember && kept?.Pack is null
                ? RoadBand!.CreateBandPack(who, actor.Entity, goods)
                : goods.Pack(actor.Entity, kept?.Pack, populateDefault: who == Player && kept is null);
            HoldsThings pack = new(Contents, packContainer, who)
            {
                Layout = new PackLayout(ChaosGoods.PackColumns),
            };
            pack.Layout?.Restore(pack, kept?.Laid);
            actor.Give(pack);
        }
        if (who == Player)
        {
            actor.Give(new PackUses(Contents, new ChaosPackUses(this)));
            actor.Add<IMind>(new PlayerStrikeObserver(this));
            return;
        }
        if (origin.Name.StartsWith("range-soldier-", StringComparison.Ordinal))
            return;

        actor.Give(new TownsfolkUse(this, who, origin.Name));
    }

    public ActorKept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        if (Contents.PackOf(actor) is HoldsThings its)
            return Living.Read(who, actor, goods.Write(its.Container), its.Layout?.Write(its));
        return Living.Read(who, actor, null, null);
    }

    public void Unmake(ActorId who, Actor actor)
    {
        Living.CheckWhileAway(who, actor);
        if (Contents.PackOf(actor) is HoldsThings pack) goods.Gone(goods.Containers.Retire(pack.Container));
    }

    // IRosterRules

    public Ground GroundAt(in Spot spot)
    {
        if (wakingPlayerForTravel) return Ground.Ready;
        if (Atlas.Together(spot.Place, ChaosMap.Valley))
        {
            if (!ground.IsCubeGroundActive) return Ground.Elsewhere;
            if (Travel is { IsActive: true, IsSteppingDown: false }) return Ground.Elsewhere;
            if (spot.Place == ChaosMap.WinterPorte && Porte.Grid is { Usable: true })
                return Ground.Ready;
            Ground valleyState = grounds.GroundAt(spot);
            if (valleyState != Ground.Ready) return valleyState;
            Vector3 inValley = Atlas.In(ChaosMap.Valley, spot).Feet;
            if (!ground.IsWithinCubeReadyCircle(inValley)) return Ground.Elsewhere;
            return ground.Country is { } country && !country.NearRing.CollidersReadyAround(inValley.X, inValley.Z, 1.0)
                ? Ground.Loading
                : Ground.Ready;
        }
        Ground state = grounds.GroundAt(spot);
        if (state != Ground.Ready) return state;
        Part part = Layout.ApartPartOf(Atlas, spot);
        Vector3 local = Atlas.In(part.Zero.Place, spot).Feet - part.Zero.Feet;
        return local.X >= part.Least.X && local.X <= part.Most.X && local.Z >= part.Least.Z && local.Z <= part.Most.Z
            ? Ground.Ready
            : Ground.Elsewhere;
    }

    public Spot? Directed(ActorId who, string director, double moment) => Convoy.Journeys.Where(who, moment);

    public Spot? Room(ActorId who, in Spot near, BodySize body) =>
        wakingPlayerForTravel && who == Player
            ? near
            : Convoy.IsOnConvoy(who)
                ? Convoy.RoomForConvoyMember(who, near, body, (w, n, b) => spots.Near(w, n, b))
                : RoadBand.IsMember(who)
                    ? RoadBand.RoomForMember(who, near, body, (w, n, b) => spots.Near(w, n, b))
                    : spots.Near(who, near, body);

    public void NoRoom(ActorId who) => Crossings.NoRoom(who);

    public void Placed(ActorId who, Actor actor, in Spot at)
    {
        if (crossing && who == Player)
        {
            placePlayer?.Invoke(Roster.InScene(at.Place, at.Feet), at.Yaw);
            Pointing.Forget();
        }
    }

    public void Going(ActorId who, Actor actor, Parting parting)
    {
        if (parting == Parting.Asleep) Living.CheckWhileAway(who, actor);
    }

    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) => Bodies.CatchUp(who, actor, lapse);
    public bool Together(string place, string other) => Atlas.Together(place, other);
    public bool Within(string place, string around) => Atlas.Within(place, around);
    public Spot Innermost(in Spot at) => Atlas.Innermost(at);
    public Vector3 SceneOffset(string place) => grounds.SceneOffset(place);

    // ICrossingRules

    public string? Refuses(Trip trip) =>
        Ledger.FateOf(Player) != Fate.Alive ? "You cannot move right now." : null;

    public IGetsReady MakeReady(Trip trip)
    {
        Spot to = trip.To!.Value;
        // Valley is always live 12.5 cm cube ground; travel time belongs to RoadTravel, never to ground loading.
        if (Atlas.Together(to.Place, ChaosMap.Valley))
        {
            bool isArrival = trip.Why == TravelRules.StepDownWhy || Meetings.IsMeetingTrip(trip);
            int minUpdates = isArrival ? Math.Max(1, ground.LoadsIn) : 1;
            return new CubeValleyMaking(this, to, isArrival, minUpdates);
        }
        return new Making(this, ground.Need(Layout.ApartPartOf(Atlas, to)));
    }
    public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => spots.Near(who.Who, near, who.Body, taken);
    public ActorId? AlsoFits(Trip trip, IReadOnlyList<Arrival> taken)
    {
        if (taken.Count == 0) return null;
        landingPlayerSpot = taken[0].At;
        try { return Meetings.AlsoFits(trip); }
        finally { landingPlayerSpot = null; }
    }
    public Spot Settles(in Traveller who, in Spot found) => spots.OnFloor(found);

    // IUseRules

    public float Reach(ActorId who, Actor actor) => 2.4f;
    public void Arrange(in Asking asking, List<Use> uses)
    {
        if (asking.Of.Id == ChaosMap.GrainWagonId)
        {
            for (int i = 1; i < uses.Count; i++)
                if (uses[i].Verb.Name == Contents.Take.Verb.Name) (uses[0], uses[i]) = (uses[i], uses[0]);
            if (WagonTakeDuration > 0f)
            {
                for (int i = 0; i < uses.Count; i++)
                    if (uses[i].Verb.Name == Contents.Take.Verb.Name && uses[i].Minded)
                        uses[i] = uses[i] with { Takes = WagonTakeDuration };
            }
        }
    }
    public void Notice(in Asking asking, in Use use, List<ActorId> by) => Witnesses.FindWitnesses(asking, use, by);
    public string? StopMinded(in Asking asking, in Use use, ReadOnlySpan<ActorId> noticed) =>
        TakingWitnesses.StopIfNoticed(DiscoveryPolicy.Witnessed, use, noticed);
    public void Told(in Used used)
    {
        Search.Told(used);
        if (Roster.Where(used.Who) is Spot where)
            Witnesses.Record(used, where, Reports.AllocateHappening());
        if (used.Thing == ChaosMap.GrainWagonId)
            Convoy.SyncCargoCount();
        if (used.Who == Player)
        {
            if (used.How == UsedHow.Done && used.Thing == ChaosMap.GrainWagonId)
            {
                Reports.PlayerObservedWagon(Convoy.OnWagon, Clock.Now);
                if (used.Verb.Name == Contents.Take.Verb.Name
                    && NoticingRules.ReactToUsed(used, Clock.Now) is string escortCall)
                    LastNotice = $"{escortCall} ({Convoy.OnWagon} grain left)";
            }
            if (SyncArmoryWithPack())
                LastNotice = "Stowed your weapon — bare hands.";
        }
    }
    public void Warn(string what) => warned.Add(what);

    private ActorId? ResolvePersonByOrigin(string originName)
    {
        foreach (ActorId who in Roster.Awake)
            if (string.Equals(Ledger.OriginOf(who).Name, originName, StringComparison.Ordinal))
                return who;
        return null;
    }

    // IHarmRules

    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) =>
        who == Player || origin.Name.StartsWith("range-soldier-", StringComparison.Ordinal);
    // Worlds applies Protects and any per-actor override to every source of harm.
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Dead;

    /// <summary>Helps all downed townsfolk and convoy crew back onto their feet and reviews posts.</summary>
    internal int ReviveDownedTownsfolk()
    {
        int revived = 0;
        ActorId[] townsfolk = [People.Mercer, People.Maren, People.Hale, People.Bram, People.Osric, People.Carter, People.Escort];
        foreach (ActorId who in townsfolk)
        {
            if (Ledger.FateOf(who) != Fate.Down) continue;
            Harm.Heal(who, 100, "revived");
            revived++;
        }
        if (revived > 0) People.ReviewAt(Clock.Now);
        revived += Porte.ReviveDowned(Harm);
        return revived;
    }
    public void Renewed(ActorId who, Actor actor, StatsComponent before, in Renewal how) =>
        Bodies.Renewed(who, actor, before, how);

    public void Hurt(ActorId who, Actor actor, in Blow blow, double lost)
    {
        if (blow.By == Player && Weapons.TryGet(blow.Cause, out WeaponSpec spec))
        {
            Blows.RecordHitActor(Clock.Now, spec.Id, spec.IsShot, DisplayName(Ledger.OriginOf(who).Name), lost, Ledger.FateOf(who));
            if (!spec.IsShot && !WeaponIds.IsBomb(spec.Id))
            {
                lastPlayerMeleeContacted = true;
                OnPlayerBlowCue?.Invoke(new BlowCue(
                    BlowOutcome.HitFlesh,
                    spec.Needs == Hands.None ? Hands.Right : spec.Needs,
                    StrokeLocalDirection(spec.Id),
                    MeleeWeightFor(spec.Id),
                    Killing: Ledger.FateOf(who) != Fate.Alive));
            }
        }
        else if (who == Player && lost > 0)
        {
            if (SoldierBlows.TryGet(blow.Cause, out SoldierBlowSpec? soldierBlow))
                Blows.RecordHitActor(Clock.Now, soldierBlow.Id, isShot: false, "you", lost, Ledger.FateOf(who));
            OnPlayerBlowCue?.Invoke(new BlowCue(
                BlowOutcome.Hurt,
                Hands.Both,
                IncomingLocalDirection(blow.By),
                Math.Clamp((float)(lost / 1.5), 0.7f, 1.8f)));
        }
    }
    public void FateChanged(in FateChange change, Actor actor)
    {
        Bodies.FateChanged(change, actor);
        Zones.FateChanged(change);
        double at = Ledger.FateSince(change.Who);
        if (change.Who == Player && change.Is is Fate.Down or Fate.Dead && Travel?.IsActive == true && Clock.Passage is not null)
            Clock.Interrupt("fate", change.Is == Fate.Dead ? "You died on the road." : "You fell on the road.");
        if (change.Is is Fate.Down or Fate.Dead)
        {
            Convoy?.OnCrewLost(change.Who, at);
            RoadBand?.OnCrewLost(change.Who, at);
            Notices?.Forget(Ledger.OriginOf(change.Who).Name);
        }
        if (change.Is == Fate.Dead)
        {
            Reports.WitnessDeath(this, change.Who, at, lastPlayerGaze);
            // Away at home can have no explicit ledger spot. Resolve their usual place
            // before the post or town releases it. Journeys has already put crew down.
            if (Roster.Where(change.Who) is null && WhereAtHome(change.Who) is Spot home)
                Roster.Send(change.Who, Whereabouts.At(home));
            if (Roster.Where(change.Who) is Spot fallen)
            {
                string ground = Atlas.Together(fallen.Place, ChaosMap.Valley) ? ChaosMap.Valley : fallen.Place;
                Roster.ClearOldest(ground, Living.Tuning.BodiesToKeep);
            }
        }
        People.OnActorFateChanged(change.Who, at);
        Porte.OnActorFateChanged(change.Who, at);
    }

    private Spot? WhereAtHome(ActorId who)
    {
        ActorOrigin origin = Ledger.OriginOf(who);
        if (Porte.HasResident(origin.Name)) return Porte.LastPlaceOf(who);
        if (ValleyCast.HomeSpotOf(origin) is Spot valleyHome) return valleyHome;
        foreach (Placing person in ChaosPeople.WatchhouseLiving)
            if (person.Who == origin) return person.At;
        return null;
    }

    // IStrikeRules

    /// <summary>Starts a player shot or melee stroke through <see cref="Strikes"/>, resolving crosshair target via <see cref="Strikes.InReach"/>.</summary>
    internal bool BeginPlayerAttack(string deed, Vector3 aim, Vector3 eyes)
    {
        if (!Weapons.TryGet(deed, out WeaponSpec spec)) return false;
        Blows.NoteAttempt(spec.Id, spec.IsShot, spec.Reach);
        Attack attack = spec.ToAttack();
        ActorId? target = null;
        if (WeaponIds.IsBomb(deed))
        {
            target = null;
        }
        else if (!spec.IsShot)
        {
            strikeReachBuffer.Clear();
            Strikes.InReach(Player, attack, eyes, aim, MathF.Max(attack.HalfArc, 0.25f), who => !Spares(Player, who), strikeReachBuffer);
            if (strikeReachBuffer.Count > 0)
            {
                (ulong targetVal, _) = strikeReachBuffer[0].Target;
                target = new ActorId(targetVal);
            }
        }
        else
        {
            target = Strikes.Ahead(Player, attack, aim);
        }
        Melee.Aim(eyes, aim);
        return Strikes.Begin(Player, deed, aim, target);
    }

    /// <summary>Updates live aim for an in-progress wind-up (e.g. flintlock pan-to-bore delay or bomb throw release).</summary>
    internal void AimPlayerAttack(Vector3 aim, Vector3 eyes)
    {
        Melee.Aim(eyes, aim);
        if (TryDoingOf(Player) is not Doing doing) return;
        HandState right = doing.Of(Hands.Right);
        Strikes.Aim(Player, aim, Hands.Right);
        if (right.Attack?.Hands != Hands.Both && right.Ready?.Hands != Hands.Both)
            Strikes.Aim(Player, aim, Hands.Left);
    }

    public HitSteps<BlowAt>? Steps => strikeSteps;

    public ReelValues ReelsOf(ActorId who, Actor actor)
    {
        if (who == Player) return personReels;
        if (who == Mage.Who) return personReels with { Weight = Mage.Tuning.Weight, FlinchStops = false };
        string? activeId = actor.TryGet(out Doing? d) ? d.Attack?.Name : null;
        SoldierBlowSpec spec = activeId is not null && SoldierBlows.TryGet(activeId, out SoldierBlowSpec? active)
            ? active
            : SoldierBlows.Get(SoldierBlowIds.SabreFromRight);
        return personReels with { FlinchStops = spec.FlinchStops };
    }

    public StruckAt HowStruck(ActorId who, Actor actor) =>
        who == Player ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;

    public PressureValues? PressureOn(ActorId who, Actor actor) =>
        who == Player ? duelPressure : null;

    public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds)
    {
        Vector3 push = actor.TryGet(out Doing? doing) ? doing.Goes() : Vector3.Zero;
        Standing cur = Roster.StandingOf(who);
        Vector3 nextFeet = MoveActorStoppingAtWalls(who, cur.Feet, step.By + push);
        Roster.Walk(who, nextFeet, step.Yaw);
    }

    public float? GuardsIn(ActorId who, Actor actor, ActorId by) =>
        actor.TryGet(out Doing? doing) && doing.Guard is Guard guard && !guard.Counts(guardValues)
            ? (guardValues.CountsFrom - guard.Height) * guardValues.Rises
            : null;

    public void Guards(ref Impact<BlowAt> hit, Actor actor, Doing struck)
    {
        if (hit.Of.With.As == Reaching.Spell || struck.Guard is not Guard guard) return;
        Standing met = Roster.StandingOf(hit.Of.Met), by = Roster.StandingOf(hit.Of.By);
        GuardNow now = GuardNowOf(hit.Of.Met, actor);
        float costs = hit.Of.By != Player && SoldierBlows.TryGet(hit.Of.With.Name, out SoldierBlowSpec? soldierBlow)
            ? soldierBlow.Costs
            : 20f;
        GuardedBlow blow = guard.Meets(now, Guard.Off(met.Feet, Facing.Forward(met.Yaw), by.Feet), costs: costs);
        bool parried = blow.Stops > 0f && blow.Fresh && blow.Up <= 0.25f;
        if (parried && Roster.TryGet(hit.Of.By, out Actor? striker) && striker.TryGet(out Doing? strikerDoing))
            strikerDoing.Opens(1.2f);
        guard.Takes(now, ref blow);
        Bodies.Change(hit.Of.Met, Living.Breath, -blow.Spends);
        hit.Stops = blow.Stops;
        if (blow.Stops > 0f)
        {
            hit.Why = parried ? "parried" : "guarded";
            string targetName = hit.Of.Met == Player ? "you" : DisplayName(Ledger.OriginOf(hit.Of.Met).Name);
            Blows.RecordGuarded(Clock.Now, hit.Of.With.Name, targetName, parried);
            if (hit.Of.Met == Player)
            {
                Hands guardHand = PlayerGuardHands == Hands.None ? Hands.Right : PlayerGuardHands;
                OnPlayerBlowCue?.Invoke(new BlowCue(
                    BlowOutcome.Blocked,
                    guardHand,
                    IncomingLocalDirection(hit.Of.By),
                    parried ? 1.15f : 0.95f));
            }
            else if (hit.Of.By == Player && hit.Of.With.Speed == 0f && hit.Of.With.Cast is null && !WeaponIds.IsBomb(hit.Of.With.Name))
            {
                lastPlayerMeleeContacted = true;
                OnPlayerBlowCue?.Invoke(new BlowCue(
                    BlowOutcome.Parried,
                    hit.Of.With.Hands == Hands.None ? Hands.Right : hit.Of.With.Hands,
                    StrokeLocalDirection(hit.Of.With.Name),
                    1.0f));
            }
        }
    }

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        if (Spells.Book.Spells.TryGetValue(deed, out Spell? spell))
        {
            if (FocusOf(who) < spell.Cost) refusal = "not enough focus";
            Attack cast = Spells.For(who, deed, who == Player ? Casting.Need(deed) : spell.Needs);
            return who == Player && cast.As == Reaching.Spell && deed != ChaosSpells.Shield
                ? cast with { Starts = 1 - eyeBelowTop / Roster.StandingOf(who).Body.Height } : cast;
        }
        if (who == Player && Weapons.TryGet(deed, out WeaponSpec spec))
        {
            if (actor.TryGet(out Doing? doing)) doing.GuardTakes = PlayerGuardHands;
            if (!Armory.CanBegin(deed, out refusal)) return null;
            // The camera is a fixed distance below the crown. Using the same
            // percentage of standing and crouched height can miss by half a cell.
            var attack = spec.ToAttack();
            return spec.IsShot || attack.Throws is not null
                ? attack with { Starts = 1 - eyeBelowTop / Roster.StandingOf(who).Body.Height }
                : attack;
        }
        if (who != Player && SoldierBlows.TryGet(deed, out SoldierBlowSpec? soldierBlow))
            return soldierBlow.ToAttack();
        if (Weapons.TryGet(deed, out WeaponSpec fallback))
            return fallback.ToAttack();
        return null;
    }

    public void Began(ActorId who, Actor actor, Attack attack)
    {
        if (who == Player && Weapons.TryGet(attack.Name, out WeaponSpec spec))
        {
            Armory.OnAttackBegan(attack.Name, Clock.Played);
            if (attack.Throws is not null)
                Bombs.NoteThrowBegan();
            else
            {
                Melee.Begin(attack);
                if (!spec.IsShot)
                {
                    lastPlayerMeleeName = attack.Name;
                    lastPlayerMeleeHands = attack.Hands == Hands.None ? Hands.Right : attack.Hands;
                    lastPlayerMeleeContacted = false;
                }
            }
            if (spec.IsShot) Powder.Begin();
            OnPlayerAttackBegan?.Invoke(attack.Name);
        }
    }

    public bool LetsGo(ActorId who, Actor actor, Attack attack) =>
        attack.Cast is not null ? Spells.Pay(who, attack) : attack.Throws is null || Bombs.ReleaseFromPack(who, attack);

    public bool Pays(ActorId who, Actor actor, Attack attack, int beat) => Spells.Pay(who, attack);
    public void Kept(in KeptUp cast, string? why) => Spells.Kept(cast, why);

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        if (WeaponIds.IsBomb(attack.Name))
        {
            why = "thrown";
            return null;
        }
        if (attack.Cast is not null)
        {
            if (Spells.Stopped(attack) || Ledger.FateOf(met) != Fate.Alive)
            {
                why = "over";
                return null;
            }
            return Spells.Hit(who, attack.Name, met, attack.Force, out why);
        }
        if (who == Player && Melee.Stops(attack))
        {
            why = "blocked";
            return null;
        }
        if (Ledger.FateOf(met) != Fate.Alive)
        {
            why = "already down";
            return null;
        }
        why = null;
        double dmg = who == Player && Weapons.TryGet(attack.Name, out WeaponSpec spec)
            ? spec.Damage
            : SoldierBlows.TryGet(attack.Name, out SoldierBlowSpec? sb)
                ? sb.Damage
                : Weapons.TryGet(attack.Name, out WeaponSpec fallback) ? fallback.Damage : 1.0;
        return new Blow(dmg * attack.Force, attack.Name, who);
    }

    public GoesOn? Through(in ShotEnd met) => met.Shot.Attack.Cast is null ? Powder.Through(met) : null;

    public void Ended(in ShotEnd end)
    {
        if (end.Shot.Attack.Cast is not null)
        {
            Spells.Ended(end);
            return;
        }
        if (end.Shot.By != Player) return;
        Powder.End(end);
        Blows.RecordShotEnd(Clock.Now, end);
    }

    public bool Spares(ActorId who, ActorId met) =>
        who == met || SideOf(Ledger.OriginOf(who)) == SideOf(Ledger.OriginOf(met));

    public void Breakables(string place, Vector3 at, float reach, List<Breakable> into)
    {
        if (!Atlas.Together(place, ChaosMap.Valley)) return;
        Range.CollectBreakables(at, reach, into);
        Cargo.CollectBreakables(at, reach, into);
        Kegs.CollectBreakables(at, reach, into);
    }

    public void Struck(ActorId who, Attack attack, Breakable met)
    {
        if (attack.Cast is not null)
        {
            if (!Spells.Stopped(attack)) Range.RecordBreakableHit(met.Key, attack.Name);
            return;
        }
        if (WeaponIds.IsBomb(attack.Name)) return;
        if (who == Player && Melee.Stops(attack)) return;
        if (ChaosPowderKegs.IsKeg(met.Key))
        {
            Kegs.DetonateNow(met.Key, who);
            return;
        }
        if (Range.RecordBreakableHit(met.Key, attack.Name))
        {
            string name = Range.Targets.FirstOrDefault(t => t.Key == met.Key)?.Name ?? "target";
            if (who == Player)
            {
                Blows.RecordHitTarget(Clock.Now, attack.Name, attack.Speed > 0f, name);
                if (attack.Speed == 0f)
                {
                    lastPlayerMeleeContacted = true;
                    OnPlayerBlowCue?.Invoke(new BlowCue(
                        BlowOutcome.HitLoose,
                        attack.Hands == Hands.None ? Hands.Right : attack.Hands,
                        StrokeLocalDirection(attack.Name),
                        MeleeWeightFor(attack.Name)));
                }
            }
            LastNotice = $"Hit {name} with {attack.Name}.";
        }
    }

    private sealed class TownsfolkUse(ChaosWorld world, ActorId who, string originName) : IOffersUses
    {
        private static readonly Verb[] OfferedVerbs = [ChaosPeople.SpeakVerb, ChaosPeople.HelpUpVerb];
        private string DisplayName => world.DisplayName(originName);

        public IReadOnlyList<Verb> Verbs => OfferedVerbs;

        public void Offer(in Asking asking, List<Use> uses)
        {
            Fate fate = world.Ledger.FateOf(who);
            if (fate == Fate.Down)
                uses.Add(new Use(ChaosPeople.HelpUpVerb, $"Help {DisplayName} up"));
            else if (fate == Fate.Alive)
                uses.Add(new Use(ChaosPeople.SpeakVerb, $"Speak with {DisplayName}"));
        }

        private string Speak(double now)
        {
            if (world.Porte.HasResident(originName))
                return world.Porte.SpeakWith(originName);
            if (world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost) == originName)
                return world.Reports.SpeakAsFactor(originName, now);
            if (world.People.HolderOriginName(ChaosPeople.RedgateStorekeeperPost) == originName)
                return world.Reports.SpeakAsStorekeeper(originName, now, world.Grain.Status, world.Convoy.InGranary, world.Grain);
            return world.People.SpeakLine(originName, world.Days, now % (24 * 3600), world.Convoy.OnWagon);
        }

        public string? Do(in Asking asking, Verb verb)
        {
            if (world.Ledger.FateOf(who) is Fate.Dead or Fate.Removed) return "They cannot answer.";
            if (verb == ChaosPeople.HelpUpVerb)
            {
                if (world.Ledger.FateOf(who) != Fate.Down) return $"{DisplayName} is already up.";
                world.Harm.Heal(who, 100, "helped-up");
                world.People.ReviewAt(world.Clock.Now);
                world.Porte.OnActorFateChanged(who, world.Clock.Now);
                world.LastNotice = $"Helped {DisplayName} back up.";
                return null;
            }
            if (verb == ChaosPeople.SpeakVerb)
            {
                if (world.Ledger.FateOf(who) != Fate.Alive) return "They cannot answer.";
                double now = world.Clock.Now;
                if (world.Convoy.ActiveDriverOrigin == originName)
                    world.Reports.PlayerObservedWagon(world.Convoy.OnWagon, now);
                world.LastNotice = world.Reports.TellPlayer(originName, now, Speak(now));
                return null;
            }
            return "Nothing to do.";
        }
    }

    private void NotifyMissedMelee(in News news)
    {
        if (news.Kind != NewsKind.Missed || lastPlayerMeleeContacted || lastPlayerMeleeName is null) return;
        lastPlayerMeleeContacted = true;
        OnPlayerBlowCue?.Invoke(new BlowCue(
            BlowOutcome.SwingAir,
            lastPlayerMeleeHands,
            StrokeLocalDirection(lastPlayerMeleeName),
            0.75f));
    }

    private Vector3 IncomingLocalDirection(ActorId? by)
    {
        if (by is ActorId attacker && Roster.PresenceOf(attacker) == Presence.Awake && Roster.PresenceOf(Player) == Presence.Awake)
        {
            Vector3 diff = Roster.StandingOf(Player).Middle - Roster.StandingOf(attacker).Middle;
            if (diff.LengthSquared() > 1e-6f)
                return ChaosBodyMotion.ToCameraLocal(Vector3.Normalize(diff), lastPlayerGaze.Forward);
        }
        return Vector3.Zero;
    }

    private static Vector3 StrokeLocalDirection(string deed)
    {
        Vector3 way = MeleeStroke.For(deed).Way;
        if (way.LengthSquared() <= 1e-6f) return Vector3.Zero;
        // MeleeStroke.Way uses +Z forward; BlowCue.LocalDirection uses camera space (-Z forward).
        return Vector3.Normalize(new Vector3(way.X, way.Y, -way.Z));
    }

    private static float MeleeWeightFor(string deed) => deed switch
    {
        WeaponIds.Sledgehammer or WeaponIds.SledgehammerSweep => 1.45f,
        WeaponIds.Pickaxe => 1.15f,
        WeaponIds.CarbineStock or WeaponIds.FlintRifleStock or WeaponIds.CarbineBayonet or WeaponIds.FlintRifleBayonet => 1.05f,
        WeaponIds.FistJab or WeaponIds.FistCross => 0.65f,
        _ => 0.90f,
    };

    private sealed class PlayerStrikeObserver(ChaosWorld world) : IMind
    {
        public Wish Choose(Knowing knowing) => default;

        public void Told(in News news)
        {
            if (!world.Melee.MetSurface(news))
            {
                world.Blows.RecordNews(world.Clock.Now, news);
                world.NotifyMissedMelee(in news);
            }
        }

        public Spot? WhereBy(in Spot at, double from, double to) => null;
    }

    public void Dispose()
    {
        FieldNetwork.Dispose();
        Kegs.Dispose();
        Cannons.Dispose();
        Porte.Dispose();
        personRenderer?.Dispose();
        Cargo.Dispose();
        SpellView.Dispose();
        Range.Dispose();
        boxes.Dispose();
    }

    private void RetireValleyActors()
    {
        leavingActors.Clear();
        foreach (ActorId who in Roster.Awake)
        {
            if (who == Player) continue;
            if (Roster.Where(who) is Spot at && Atlas.Together(at.Place, ChaosMap.Valley))
                leavingActors.Add(who);
        }
        foreach (ActorId who in leavingActors) Roster.Leave(who);
        leavingActors.Clear();
        Roster.Belong(ChaosMap.Valley, []);
    }

    private sealed class Making(ChaosWorld world, ChaosGround.Piece piece) : IGetsReady
    {
        public Readiness Look() => world.ground.GoOn(piece) ? Readiness.Ready : Readiness.NotYet;

        public void Arrived()
        {
            world.Convoy.Journeys.BackToTheRoad();
            world.ground.SuspendCubeGround();
            world.ground.SetIndoors(true);
            world.ground.Stand(piece, world.Roster);
            world.RetireValleyActors();
            world.Roster.Belong(piece.Part.Zero.Place, ChaosPeople.LivingForApart(piece.Part));
            world.Convoy.SeeToTheWagon(world.Convoy.Way?.InPlay != false);
        }

        public void LetGo() => world.ground.LetGo(piece, world.Roster);
    }

    private sealed class CubeValleyMaking(ChaosWorld world, Spot to, bool isArrival, int minUpdates) : IGetsReady
    {
        private const double VisualArrivalTimeoutSeconds = 12.0;
        private const double ArrivalTimeoutSeconds = 18.0;
        private readonly Vector3 valleyFeet = world.Atlas.In(ChaosMap.Valley, to).Feet;
        private readonly double carryRadius = isArrival ? ChaosGround.ArrivalCarryRadius : ChaosGround.CubeCarryRadius;
        private int remaining = Math.Max(1, minUpdates);
        private long startedAt;

        public Readiness Look()
        {
            if (startedAt == 0) startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            if (remaining > 0) remaining--;
            bool ready = world.ground.PrepareCubeArrival(valleyFeet, fillNow: false, carryRadius: carryRadius, requireDrawn: isArrival);
            if (!ready && remaining == 0)
            {
                double elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(startedAt).TotalSeconds;
                if (isArrival && elapsed >= VisualArrivalTimeoutSeconds
                    && world.ground.PrepareCubeArrival(valleyFeet, fillNow: false, carryRadius: carryRadius, requireDrawn: false))
                {
                    Console.WriteLine(FormattableString.Invariant(
                        $"chaos: arrival at {to.Place} waited {elapsed:0.1} s for arrival ground meshes ({world.ground.CubeRingsDebugState()}); stepping down anyway."));
                    ready = true;
                }
                else if (elapsed >= ArrivalTimeoutSeconds)
                {
                    string message = FormattableString.Invariant(
                        $"Crossing to {to.Place} waited over {ArrivalTimeoutSeconds:0} s for cube colliders ({world.ground.CubeRingsDebugState()}); forcing immediate MakeNow.");
                    Console.WriteLine($"chaos: {message}");
                    world.Warn(message);
                    ready = world.ground.PrepareCubeArrival(valleyFeet, fillNow: true, carryRadius: carryRadius, requireDrawn: false);
                }
            }
            return ready && remaining == 0 ? Readiness.Ready : Readiness.NotYet;
        }

        public void Arrived()
        {
            world.Convoy.Journeys.BackToTheRoad();
            world.ground.LeaveApart(world.Roster);
            world.ground.SetIndoors(false);
            world.PrepareOrigin(to, countAsRebase: isArrival);
            world.SyncValleyWindow(valleyFeet.X, valleyFeet.Z, force: true);
            world.Roster.Step(world.Clock.Now);
            world.ground.InvalidateCubeWalkGrid(synchronous: true);
            (long ox, long oz) = world.CurrentOrigin;
            Vector3 localDest = new(valleyFeet.X - ox, valleyFeet.Y, valleyFeet.Z - oz);
            world.ground.UpdateCubeGround(localDest, allowDeferredGrid: false);
            world.ground.SyncAtmosphere(localDest, forceRefresh: true, underRoof: world.Atlas.Ask(ChaosMap.Roof, to));
            if (!world.Travel.IsActive)
                world.Convoy.SeeToTheWagon(world.Convoy.Way?.InPlay != false);
        }

        public void LetGo()
        {
            if (world.Travel.IsActive)
                world.ground.SuspendCubeGround();
        }
    }
}
