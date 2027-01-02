using System.Collections;
using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Chaos.Residents;
using RustyWorlds.Residents;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Developing;
using RustyWorlds.Places;
using RustyWorlds.Towns;
using RustyWorlds.Walking;
using AllTowns = RustyWorlds.Towns.Towns;
using TimingPart = RustyWorlds.Developing.Part;

namespace Chaos.Towns;

/// <summary>Saved physical stance of one Winter Porte resident when saving while near the town.</summary>
internal readonly record struct PorteResidentSave(string OriginName, Vector3 FeetInPlace, float Yaw, double TalksUntil);

/// <summary>Serializable snapshot of Winter Porte's <see cref="AllTowns"/> changes, in-town resident positions, and drawn looks.</summary>
internal sealed record PorteLifeSave(
    IReadOnlyList<TownState> Towns,
    bool WasNear,
    double SavedAtClock,
    IReadOnlyList<PorteResidentSave> Stands,
    double? ShareSince = null,
    IReadOnlyList<DrawnPerson>? Drawn = null);

/// <summary>
/// Brings Winter Porte to life with 20 named parahuman residents on the shared <see cref="Ledger"/>,
/// <see cref="Roster"/>, <see cref="AllTowns"/>, <see cref="Reasons"/>, and <see cref="WalkCrowd"/>:
/// - Dormant/asleep whenever the player is far away (zero walking/grid/crowd cost).
/// - Deterministic schedules on the single world clock whether asleep, awake, or reloaded from save.
/// - Shared <see cref="WalkCrowd"/> with staggered departures (never all 20 at 08:00 on one frame).
/// - Residents keep their spot facing (never into a wall/corner) and turn toward the player only while talked to.
/// - Reports <see cref="PorteHouse"/> damage to <see cref="Town.Say"/> so displaced residents seek guest beds.
/// </summary>
internal sealed class ChaosPorteLife : ITownRules, IDisposable
{
    private static readonly TimingPart TimedStep = new("winter porte residents");
    private static readonly TimingPart TimedPreload = new("winter porte body preload");
    private static readonly TimingPart TimedGrid = new("winter porte walk grid");
    private static readonly TimingPart TimedSpots = new("winter porte spot check");
    private static readonly TimingPart TimedCome = new("winter porte come");
    private static readonly TimingPart TimedCrowd = new("winter porte crowd");
    private static readonly TimingPart TimedDraw = new("winter porte draw");

    private const ulong TownGridId = 200;
    private const float GridCell = 0.25f;
    private const uint GridSupportsPerColumn = 10;
    private const double WakeDistanceMetres = 140.0;
    private const double PreloadBodiesDistanceMetres = 260.0;
    private const double SleepDistanceMetres = 165.0;
    private const float WalkSpeed = 1.4f;
    private const float TurnToPlayerSpeed = 9.0f;
    private const float TurnBackSpeed = 1.8f;
    private const float TalkHearMetres = 3.6f;
    private const double TalkDurationSeconds = 9.0;
    private const float FinalStepMetres = 0.45f;
    private const uint MostVisitedCells = 1 << 18;
    private const int MaxGoalUpdatesPerStep = 3;
    private const double DepartureStaggerSeconds = 0.22;
    private const double WeatherPollIntervalClockSeconds = 10.0;

    private sealed class Resident(ActorId who, PorteResidentSpec spec, DrawnPerson person, int index)
    {
        internal ActorId Who => who;
        internal PorteResidentSpec Spec { get; set; } = spec;
        internal DrawnPerson Person { get; set; } = person;
        internal int Index => index;
        internal Being? Being { get; set; }
        internal Spot? Goal { get; set; }
        internal Spot? WalkTarget { get; set; }
        internal bool RetiresBehindDoor { get; set; }
        internal bool EntersHall { get; set; }
        internal bool IsThere { get; set; }
        internal Rest? Rest { get; set; }
        internal double TalksUntil { get; set; }
        internal double NextMoveAt { get; set; }
        internal bool NeedsGoalRefresh { get; set; }
        internal WalkRoute? Route { get; set; }
    }

    private sealed class CrowdActors(ChaosPorteLife life) : IReadOnlyList<Walker>
    {
        public int Count => life.crowdBuffer.Count;
        public Walker this[int index] => life.crowdBuffer[index];
        public IEnumerator<Walker> GetEnumerator() => life.crowdBuffer.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private readonly IEngineContext engine;
    private readonly ChaosPorteSite port;
    private readonly BoxWorld boxes;
    private readonly Atlas atlas;
    private readonly Ledger ledger;
    private readonly Roster roster;
    private readonly WalkGround walk;
    private readonly ChaosLiving living;
    private readonly ActorId player;
    private readonly Func<double> readClock;
    private readonly Func<double> readPlayed;
    private readonly Func<bool> readRaining;
    private readonly ChaosPorteTownSource source;
    private readonly AllTowns towns;
    private readonly ChaosPorteDay day;
    private readonly Reasons reasons;
    private readonly ChaosPeopleCatalog peopleCatalog;
    private readonly Func<ChaosPersonRenderer> ensureRenderer;
    private readonly List<Resident> residents = [];
    private readonly List<ActorId> residentIds = [];
    private readonly Dictionary<string, Resident> residentByOrigin = new(StringComparer.Ordinal);
    private readonly List<Walker> crowdBuffer = [];
    private readonly ClearSpots clearSpots;
    private readonly ulong[] gridIds = [TownGridId];

    private WalkGrid? townGrid;
    private WalkCrowd? crowd;
    private Wayfinder? ways;
    private double? nextPartAt;
    private double lastShareSince;
    private double lastWeatherCheckClock = double.NegativeInfinity;
    private int lastWeatherRevision = -1;
    private bool isHere;
    private bool wasNear;
    private bool lastRaining;
    private bool goalsDirty;
    private bool preloadQueued;
    private int bodyPreloadCooldown;
    private double savedStandsAt = double.NaN;
    private IReadOnlyList<PorteResidentSave>? savedStands;
    private bool disposed;

    internal ChaosPorteLife(
        IEngineContext engine,
        ChaosLand land,
        BoxWorld boxes,
        Atlas atlas,
        Ledger ledger,
        Roster roster,
        WalkGround walk,
        ChaosLiving living,
        ActorId player,
        ChaosPeopleCatalog peopleCatalog,
        Func<ChaosPersonRenderer> ensureRenderer,
        Func<double> readClock,
        Func<double> readPlayed,
        Func<bool> readRaining,
        PorteLifeSave? saved = null,
        PlacePeopleSpec? placeOverride = null)
    {
        this.engine = engine;
        port = land.WinterPorte;
        this.boxes = boxes;
        this.atlas = atlas;
        this.ledger = ledger;
        this.roster = roster;
        this.walk = walk;
        this.living = living;
        this.player = player;
        this.peopleCatalog = peopleCatalog;
        this.ensureRenderer = ensureRenderer;
        this.readClock = readClock;
        this.readPlayed = readPlayed;
        this.readRaining = readRaining;

        source = new ChaosPorteTownSource(port, land.Seed);
        if (saved?.Towns is { Count: > 0 } savedTowns)
            source.SyncFromSaved(savedTowns);

        clearSpots = new ClearSpots(atlas, roster, walk)
        {
            Accepts = (_, at) => IsSpotWalkable(at),
        };
        towns = new AllTowns(source, this, new SpotCheck(roster, clearSpots, walk)) { OnFoot = ChaosPeople.PersonSize };
        if (saved?.Towns is { Count: > 0 } restored)
            towns.Restore(restored);

        day = new ChaosPorteDay(() => Town, () => lastRaining);
        reasons = new Reasons(towns, day.Lines(ledger));

        PlacePeopleSpec placeSpec = placeOverride ?? ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
        IReadOnlyList<DrawnPerson> generated = PlacePeopleGenerator.Generate(peopleCatalog.Catalog, placeSpec);
        Dictionary<string, DrawnPerson>? savedById = saved?.Drawn is { Count: > 0 } keptDrawn
            ? keptDrawn.ToDictionary(p => p.Id, StringComparer.Ordinal)
            : null;

        List<ValidationIssue> fitIssues = [];
        List<(ActorId Who, PorteResidentSpec Spec)> pairList = [];
        for (int i = 0; i < generated.Count; i++)
        {
            DrawnPerson fresh = generated[i];
            // Keep what was drawn in a saved game under way so recipe edits never re-dress anybody by themselves.
            DrawnPerson active = fresh;
            if (savedById is not null && savedById.TryGetValue(fresh.Id, out DrawnPerson? rawKept))
            {
                DrawnPerson kept = ChaosTraits.NormalizeSaved(rawKept);
                fitIssues.Clear();
                WardrobeValidator.ValidatePersonFit(
                    peopleCatalog.Catalog, kept, ChaosPeopleCatalog.AssetLayout, static _ => true, kept.Id, fitIssues);
                if (fitIssues.Count == 0)
                    active = kept;
            }
            PorteResidentSpec spec = ChaosPorteDay.SpecFromDrawn(active, peopleCatalog.Catalog);
            ActorId who = ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, spec.OriginName));
            Resident resident = new(who, spec, active, i);
            residents.Add(resident);
            residentIds.Add(who);
            residentByOrigin[spec.OriginName] = resident;
            pairList.Add((who, spec));
        }

        day.MoveIn(pairList, source.Model.Buildings);

        double startClock = readClock();
        lastRaining = readRaining();
        long dayNum = (long)Math.Floor(startClock / ChaosPorteDay.DaySeconds);
        double partBegan = ChaosPorteDay.Began(startClock);

        if (saved is not null)
        {
            lastShareSince = saved.ShareSince ?? partBegan;
            reasons.Resume(ChaosMap.WinterPorte, residentIds, lastShareSince, dayNum);
            wasNear = saved.WasNear;
            savedStandsAt = saved.SavedAtClock;
            savedStands = saved.Stands;
            foreach (PorteResidentSave st in saved.Stands)
                if (FindByOrigin(st.OriginName) is Resident r) r.TalksUntil = st.TalksUntil;
        }
        else
        {
            lastShareSince = partBegan;
            reasons.Begin(ChaosMap.WinterPorte, residentIds, lastShareSince, dayNum);
        }

        nextPartAt = ChaosPorteDay.At(startClock).Until;
    }

    internal Town Town => towns[ChaosMap.WinterPorte];
    internal AllTowns AllTowns => towns;
    internal ChaosPorteTownSource Source => source;
    internal Reasons Reasons => reasons;
    internal WalkCrowd? Crowd => crowd;
    internal WalkGrid? Grid => townGrid;
    internal bool IsAwake => isHere;
    internal int AwakeCount => residents.Count(r => roster.PresenceOf(r.Who) != Presence.Away);
    internal IReadOnlyList<ActorId> ResidentIds => residentIds;
    internal IReadOnlyList<DrawnPerson> DrawnResidents => residents.Select(r => r.Person).ToArray();
    internal double? NextPartAt => nextPartAt;
    internal int TimesStuck => crowd?.TimesStuck ?? 0;

    internal bool HasResident(string originName) => residentByOrigin.ContainsKey(originName);

    internal string? DisplayNameOf(string originName) =>
        residentByOrigin.TryGetValue(originName, out Resident? r) ? r.Spec.DisplayName : null;

    internal DrawnPerson? DrawnOf(string originName) =>
        residentByOrigin.TryGetValue(originName, out Resident? r) ? r.Person : null;

    /// <summary>
    /// Explicitly redraws Winter Porte's existing residents from <paramref name="placeOverride"/> (or the current
    /// <c>content/places/winter-porte.json</c> file) without restarting, updating their looks and schedule metadata.
    /// </summary>
    internal int RedrawFromPlace(PlacePeopleSpec? placeOverride = null)
    {
        PlacePeopleSpec spec = placeOverride ?? ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
        IReadOnlyList<DrawnPerson> fresh = PlacePeopleGenerator.Generate(peopleCatalog.Catalog, spec);
        Dictionary<string, DrawnPerson> byId = fresh.ToDictionary(p => p.Id, StringComparer.Ordinal);
        int updated = 0;
        for (int i = 0; i < residents.Count; i++)
        {
            Resident r = residents[i];
            if (!byId.TryGetValue(r.Spec.OriginName, out DrawnPerson? next)) continue;
            r.Person = next;
            r.Spec = ChaosPorteDay.SpecFromDrawn(next, peopleCatalog.Catalog);
            updated++;
        }
        preloadQueued = false;
        return updated;
    }

    // While the ground is unloaded Town.SpotOf cannot check the floor. The
    // current seat still identifies an authored spot in the town plan. Read
    // it before the death frees that bed or stall for another resident.
    internal Spot LastPlaceOf(ActorId who)
    {
        if (Town.SpotOf(who) is Spot known) return known;
        if (Town.Of(who) is Seat seat && source.Spots(ChaosMap.WinterPorte, seat.Building) is { } spots)
        {
            int index = 0;
            foreach (TownSpot spot in spots)
                if (spot.For == seat.For && index++ == seat.Index) return spot.At;
        }
        if (day.HomeOf(who) is int home && source.HouseOf(home) is { } house)
            return new Spot(ChaosMap.WinterPorte, house.DoorstepInPlace, house.DoorYaw);
        return new Spot(ChaosMap.WinterPorte, source.Model.GateInPlace);
    }

    internal void ShiftOrigin(Vector3 delta)
    {
        townGrid?.MoveOrigin(delta);
        ways?.MoveOrigin(delta);
    }

    /// <summary>Called on the single world clock whenever a Winter Porte day part begins (works asleep or awake).</summary>
    internal void OnDayPart(double at)
    {
        lastRaining = readRaining();
        long dayNum = (long)Math.Floor(at / ChaosPorteDay.DaySeconds);
        double began = ChaosPorteDay.Began(at);
        lastShareSince = began > lastShareSince ? began : Math.Max(at, lastShareSince + 1e-3);
        reasons.Begin(ChaosMap.WinterPorte, residentIds, lastShareSince, dayNum);
        nextPartAt = ChaosPorteDay.At(at).Until;
        savedStands = null;
        QueueStaggeredRefresh();
    }

    /// <summary>Called when <see cref="ChaosValleyTown"/> records roof/wall loss or collapse on an enterable building.</summary>
    internal void NotifyHouseDamaged(string houseId, bool roofLost, bool gone)
    {
        if (source.BuildingNumberForHouseId(houseId) is not int number) return;
        BuildingChange change = source.RecordDamage(number, roofLost, gone);
        Town.Say(change);
        reasons.SettleAll(readClock());
        QueueStaggeredRefresh();
        if (townGrid is not null) DeriveTownGrid(deferred: true);
    }

    /// <summary>Called when a town resident's fate changes (e.g., knocked down by a bomb or helped back up).</summary>
    internal void OnActorFateChanged(ActorId who, double at)
    {
        if (FindByActor(who) is not Resident r) return;
        reasons.Settle(at, who);
        r.NeedsGoalRefresh = true;
        r.NextMoveAt = readPlayed();
        if (ledger.FateOf(who) != Fate.Alive)
        {
            r.TalksUntil = 0;
            r.Route = null;
            r.Goal = r.WalkTarget = null;
            r.Rest = null;
            r.IsThere = false;
        }
    }

    /// <summary>Called after a fast-forward <see cref="Clock.Pass"/> / rest so residents snap cleanly to their new hour.</summary>
    internal void AfterTimePassed()
    {
        double now = readClock();
        bool raining = readRaining();
        bool weatherChanged = raining != lastRaining;
        lastRaining = raining;
        if (nextPartAt is null || now >= nextPartAt.Value - 1e-6 || weatherChanged)
        {
            long dayNum = (long)Math.Floor(now / ChaosPorteDay.DaySeconds);
            double began = ChaosPorteDay.Began(now);
            lastShareSince = began > lastShareSince ? began : Math.Max(now, lastShareSince + 1e-3);
            reasons.Begin(ChaosMap.WinterPorte, residentIds, lastShareSince, dayNum);
            nextPartAt = ChaosPorteDay.At(now).Until;
        }
        savedStands = null;
        if (isHere)
        {
            towns.Step(most: 64);
            Come(useSavedStands: false);
        }
    }

    /// <summary>Invalidates Winter Porte's WalkGrid (e.g., after blasting a wall or toggling a door) when awake.</summary>
    internal void InvalidateGrid(bool deferred = true)
    {
        if (townGrid is not null) DeriveTownGrid(deferred);
    }

    /// <summary>
    /// Advances Winter Porte residency, weather transitions, deferred WalkGrid derivation, staggered departures,
    /// and shared <see cref="WalkCrowd"/> stepping. Costs near-zero when the player is away from Winter Porte.
    /// </summary>
    internal void Step(float seconds, Vector3 playerSceneFeet, ChaosVoxelCountry? country, ulong step, bool allowDeferredGrid = true)
    {
        if (disposed || country is null) return;
        using Timing timed = TimedStep.Time();

        double now = readClock();
        int weatherRev = country.WeatherSystem.Revision;
        if (weatherRev != lastWeatherRevision || Math.Abs(now - lastWeatherCheckClock) >= WeatherPollIntervalClockSeconds)
        {
            lastWeatherRevision = weatherRev;
            lastWeatherCheckClock = now;
            bool raining = readRaining();
            if (raining != lastRaining)
            {
                lastRaining = raining;
                long dayNum = (long)Math.Floor(now / ChaosPorteDay.DaySeconds);
                lastShareSince = Math.Max(now, lastShareSince + 1e-3);
                reasons.Begin(ChaosMap.WinterPorte, residentIds, lastShareSince, dayNum);
                towns.Step(most: 64);
                QueueStaggeredRefresh();
            }
        }

        (double wx, _, double wz) = country.WorldFromLocal(playerSceneFeet);
        double dist = ChaosValleyTown.DistanceTo(ChaosTownSite.Harbour(port), wx, wz);
        ChaosValleyTown? porteTown = country.FindTown("winter_porte");
        bool solidsReady = porteTown is { Suppressed: false, IsPrepared: true, IsSolidsInstalled: true };

        // Trickle-preload far-visible recipe pieces during the road approach (260 m -> 140 m)
        // so crossing WakeDistanceMetres streams Winter Porte smoothly without opening every piece on one frame.
        if (allowDeferredGrid && dist <= PreloadBodiesDistanceMetres)
        {
            ChaosPersonRenderer renderer = ensureRenderer();
            if (!preloadQueued)
            {
                renderer.QueuePreload(residents.Select(r => r.Person));
                preloadQueued = true;
            }
            if (renderer.HasPreloadWork)
            {
                if (bodyPreloadCooldown > 0) bodyPreloadCooldown--;
                else
                {
                    using (TimedPreload.Time()) renderer.PreloadOne();
                    bodyPreloadCooldown = 4;
                }
            }
        }

        if (!isHere && townGrid is null)
        {
            if (dist <= WakeDistanceMetres && solidsReady)
                StartWaking(deferred: allowDeferredGrid);
            else
                return;
        }
        else if (dist > SleepDistanceMetres || !solidsReady)
        {
            GoToSleep();
            return;
        }

        if (townGrid is null) return;

        bool gridUpdated;
        using (TimedGrid.Time()) gridUpdated = townGrid.Update();
        if (gridUpdated)
        {
            Town.LookAgain(static _ => true);
            foreach (Resident r in residents) r.Route = null;
            QueueStaggeredRefresh();
        }

        using (TimedSpots.Time()) towns.Step(most: 3);

        if (!isHere)
        {
            if (!townGrid.Usable) return;
            using (TimedCome.Time()) Come(useSavedStands: savedStands is not null && Math.Abs(now - savedStandsAt) < 1.0);
        }

        if (seconds <= 0f || !townGrid.Usable) return;

        StepAwakeResidents(seconds, playerSceneFeet, step);
    }

    /// <summary>Synchronously wakes Winter Porte's WalkGrid and places residents immediately (used by headless tests and direct load-in-town).</summary>
    internal void WakeNow(ChaosVoxelCountry country, Vector3 playerSceneFeet)
    {
        if (disposed) return;
        ChaosValleyTown? porteTown = country.FindTown("winter_porte");
        if (porteTown is not { Suppressed: false, IsPrepared: true, IsSolidsInstalled: true }) return;
        if (townGrid is null) StartWaking(deferred: false);
        else if (!townGrid.Usable) DeriveTownGrid(deferred: false);
        while (townGrid is not null && !townGrid.Usable)
            townGrid.Update();
        towns.Step(most: 64);
        if (!isHere && townGrid is { Usable: true })
            Come(useSavedStands: savedStands is not null && Math.Abs(readClock() - savedStandsAt) < 1.0);
    }

    /// <summary>Draws all awake Winter Porte residents via the shared recipe-driven <see cref="ChaosPersonRenderer"/> (falls back to clean box figures if assets missing).</summary>
    internal void Draw(Vector3 cameraScenePos, ref ulong boxId)
    {
        if (!isHere) return;
        using Timing timed = TimedDraw.Time();
        ChaosPersonRenderer renderer = ensureRenderer();
        double played = readPlayed();

        for (int i = 0; i < residents.Count; i++)
        {
            Resident r = residents[i];
            if (roster.PresenceOf(r.Who) == Presence.Away) continue;
            Standing st = roster.StandingOf(r.Who);
            ulong bodyId = 20_000UL + (ulong)r.Index;

            bool down = st.Fate != Fate.Alive;
            Rest? rest = !down && r.IsThere && r.TalksUntil <= played ? r.Rest : null;
            PersonMove move = down
                ? PersonMove.Lie
                : rest is { How: Posture.Lies }
                    ? PersonMove.Lie
                    : rest is { How: Posture.Sits }
                        ? PersonMove.Sit
                        : PersonMove.Stand;

            // Motions (#13332) will add sitting clips for Chaos frames; until then, bench-resting residents
            // stand cleanly at st.Feet on the flagstones facing outward rather than standing on top of the bench planks.
            Vector3 drawAt = down || move == PersonMove.Sit
                ? st.Feet
                : rest is Rest on ? roster.InScene(ChaosMap.WinterPorte, on.At) : st.Feet;
            float drawYaw = down
                ? st.Yaw + MathF.PI
                : rest is Rest on2 ? on2.Yaw : st.Yaw;
            float? lookYaw = !down && r.TalksUntil > played
                ? Facing.Yaw(cameraScenePos - st.Feet, st.Yaw)
                : null;

            if (renderer.Show(bodyId, r.Person, move, drawAt, drawYaw, played, lookYaw))
                continue;

            // Headless / asset-missing fallback box figure.
            Color coat = r.Spec.Role is PorteRole.DayWatch or PorteRole.NightWatch
                ? new Color(.22f, .29f, .42f, 1)
                : new Color(.48f, .38f, .28f, 1);
            if (down)
            {
                boxes.Draw(boxId++, new Box(st.Feet + Vector3.UnitY * .15f, new(.48f, .28f, 1.5f), coat), st.Yaw);
            }
            else
            {
                boxes.Draw(boxId++, new Box(st.Feet + Vector3.UnitY * .72f, new(.46f, 1.44f, .32f), coat), st.Yaw);
                boxes.Draw(boxId++, new Box(st.Feet + Vector3.UnitY * 1.58f, new(.26f, .28f, .26f), new(.84f, .67f, .52f, 1)), st.Yaw);
            }
        }
    }

    /// <summary>Dialogue response when the player uses [E] Speak with a Winter Porte resident (turns them toward the player).</summary>
    internal string SpeakWith(string originName)
    {
        Resident? r = FindByOrigin(originName);
        if (r is null) return "They nod politely.";
        if (ledger.FateOf(r.Who) is Fate.Dead or Fate.Removed) return "They cannot answer.";

        double now = readClock();
        r.TalksUntil = readPlayed() + TalkDurationSeconds;
        Being? being = reasons.Now(r.Who, now);
        (PorteDayPart part, _) = ChaosPorteDay.At(now);

        if (ledger.FateOf(r.Who) == Fate.Down)
            return $"{r.Spec.DisplayName} groans on the flagstones and needs help up.";

        bool displaced = r.Spec.Role != PorteRole.Traveller
            && day.HomeOf(r.Who) is int homeNum
            && Town.BuildingOf(homeNum)?.RoomFor(ChaosTownGood.Bed) == 0;
        if (displaced)
            return $"{r.Spec.DisplayName}: \"My house took a bad hit — I'm making do with shelter where I can find a spare bed.\"";

        if (lastRaining && r.Spec.Role is not (PorteRole.DayWatch or PorteRole.NightWatch))
            return $"{r.Spec.DisplayName}: \"Keeping out of this downpour under the eaves until the weather breaks.\"";

        string activity = being?.Stay.Does ?? "going about the day";
        string placeNote = being?.Seat is Seat seat && Town.BuildingOf(seat.Building) is Building b
            ? (b.Number == Building.OpenAir ? "out in Winter Porte" : $"by {b.Name}")
            : "";

        bool working = part is PorteDayPart.MorningWork or PorteDayPart.AfternoonWork
            || (r.Spec.Role == PorteRole.DayWatch && part is PorteDayPart.Morning or PorteDayPart.Noon)
            || (r.Spec.Role == PorteRole.NightWatch && part is PorteDayPart.Evening or PorteDayPart.Night);
        string core = working ? r.Spec.WorkLine : r.Spec.RestLine;
        return $"{r.Spec.DisplayName} ({activity}{(placeNote.Length > 0 ? ", " + placeNote : "")}): \"{core}\"";
    }

    /// <summary>Helps all downed Winter Porte residents back onto their feet.</summary>
    internal int ReviveDowned(Harm harm)
    {
        int count = 0;
        double now = readClock();
        foreach (Resident r in residents)
        {
            if (ledger.FateOf(r.Who) != Fate.Down) continue;
            harm.Heal(r.Who, 100, "revived");
            OnActorFateChanged(r.Who, now);
            count++;
        }
        return count;
    }

    /// <summary>Builds a live SVG town map via <see cref="TownDrawing"/> including every awake resident and the player.</summary>
    internal string BuildDrawingSvg(Vector3? playerSceneFeet)
    {
        List<TownMark> marks = [];
        if (isHere)
        {
            foreach (Resident r in residents)
            {
                if (roster.PresenceOf(r.Who) == Presence.Away || ledger.FateOf(r.Who) != Fate.Alive) continue;
                Standing st = roster.StandingOf(r.Who);
                Vector3 inPlace = st.Feet - roster.InScene(ChaosMap.WinterPorte, Vector3.Zero);
                string color = r.Spec.Role is PorteRole.DayWatch or PorteRole.NightWatch ? "#1f4e8c" : "#5a2d82";
                marks.Add(new TownMark(r.Spec.DisplayName.Split(' ')[0], inPlace, color));
            }
        }
        if (playerSceneFeet is Vector3 pf)
        {
            Vector3 pInPlace = pf - roster.InScene(ChaosMap.WinterPorte, Vector3.Zero);
            if (pInPlace.X >= -10 && pInPlace.X <= port.Columns * port.Side + 10
                && pInPlace.Z >= -45 && pInPlace.Z <= port.Rows * port.Side + 15)
                marks.Add(new TownMark("You", pInPlace, "#c4161c"));
        }
        return new TownDrawing
        {
            ColorOf = ChaosTownGood.ColorOf,
            NameOf = _ => ChaosPorteSite.SiteName,
        }.Of(Town, marks);
    }

    /// <summary>Concise human-readable status summary of all 20 residents for debug commands and tests.</summary>
    internal string DescribeResidents()
    {
        double now = readClock();
        (PorteDayPart part, _) = ChaosPorteDay.At(now);
        List<string> lines =
        [
            FormattableString.Invariant(
                $"Winter Porte · {part} · {(lastRaining ? "Rain" : "Dry")} · {(isHere ? $"Awake ({AwakeCount}/{residents.Count} visible, stuck={TimesStuck})" : "Asleep (0 walking)")}"),
        ];
        foreach (Resident r in residents)
        {
            if (ledger.FateOf(r.Who) == Fate.Dead)
            {
                lines.Add($"  {r.Spec.DisplayName,-24} [{r.Spec.Role,-10}] Dead · position vacant");
                continue;
            }
            Being? b = reasons.Now(r.Who, now);
            string where = b?.Seat is Seat s && Town.BuildingOf(s.Building) is Building bldg
                ? bldg.Name
                : "none";
            string presence = roster.PresenceOf(r.Who).ToString();
            string fate = ledger.FateOf(r.Who).ToString();
            lines.Add($"  {r.Spec.DisplayName,-24} [{r.Spec.Role,-10}] {presence,-5} {fate,-5} -> {b?.Stay.Does ?? "idle"} @ {where}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    internal string DescribeTown()
    {
        IReadOnlyList<TownFault> faults = TownFaults.Of(Town);
        int damagedCount = Town.Buildings.Count(b => b.Kind == ChaosTownGood.RuinKind);
        int beds = Town.Buildings.Sum(b => b.RoomFor(ChaosTownGood.Bed));
        int guestBeds = Town.Buildings.Sum(b => b.RoomFor(ChaosTownGood.GuestBed));
        return FormattableString.Invariant(
            $"Winter Porte: {Town.Buildings.Count - 1} buildings ({damagedCount} damaged), {beds} beds, {guestBeds} guest beds, {faults.Count} faults, ")
            + FormattableString.Invariant(
            $"state={(isHere ? "Awake" : townGrid is not null ? "DerivingGrid" : "Asleep")}, visible={AwakeCount}/{residents.Count}, stuck={TimesStuck}");
    }

    internal PorteLifeSave Save()
    {
        List<PorteResidentSave> stands = [];
        double now = readClock();
        if (isHere)
        {
            Vector3 placeSceneOrigin = roster.InScene(ChaosMap.WinterPorte, Vector3.Zero);
            foreach (Resident r in residents)
            {
                if (roster.PresenceOf(r.Who) == Presence.Away) continue;
                Standing st = roster.StandingOf(r.Who);
                stands.Add(new PorteResidentSave(r.Spec.OriginName, st.Feet - placeSceneOrigin, st.Yaw, r.TalksUntil));
            }
        }
        else if (savedStands is not null && Math.Abs(now - savedStandsAt) < 1.0)
        {
            stands.AddRange(savedStands);
        }

        DrawnPerson[] drawn = new DrawnPerson[residents.Count];
        for (int i = 0; i < residents.Count; i++)
            drawn[i] = residents[i].Person;

        return new PorteLifeSave(towns.Read(), isHere || wasNear, now, stands, lastShareSince, drawn);
    }

    // Internal wake/sleep/walk mechanics

    private void StartWaking(bool deferred)
    {
        wasNear = false;
        townGrid = boxes.WaysOf(TownGridId, GridCell, GridSupportsPerColumn, living.CostsFor(ChaosMap.WinterPorte));
        crowd = new WalkCrowd(engine.Crowd, boxes.Session, new CrowdActors(this),
            new WalkCrowdTuning(Room: 0.15f, Acceleration: 6f, Narrows: 0.6f, Restless: 2f));
        ways = new Wayfinder(walk, new WalkRules
        {
            Crowd = crowd,
            MayStep = living.Zones.MayStep,
            Footing = new Footing(walk, [townGrid], new(6, 1), within: 1, againAfter: 600),
            Backoff = new(8, 64),
        });
        DeriveTownGrid(deferred);
    }

    private void DeriveTownGrid(bool deferred)
    {
        if (townGrid is null) return;
        Vector3 placeSceneOrigin = roster.InScene(ChaosMap.WinterPorte, Vector3.Zero);
        Vector3 shift = source.Model.OriginShift;
        Vector3 min = placeSceneOrigin + shift + new Vector3(-2f, -3f, -2f);
        Vector3 max = placeSceneOrigin + shift + new Vector3(port.Columns * port.Side + 2f, 12f, port.Rows * port.Side + 4f);
        townGrid.Derive(min, max, deferred);
    }

    private void GoToSleep()
    {
        isHere = false;
        wasNear = false;
        foreach (Resident r in residents)
        {
            if (roster.PresenceOf(r.Who) != Presence.Away)
                roster.Leave(r.Who);
            r.Route = null;
            r.Goal = null;
            r.WalkTarget = null;
            r.IsThere = false;
            r.Rest = null;
        }
        roster.Step(readClock());
        crowd?.Dispose();
        crowd = null;
        ways = null;
        townGrid?.Clear();
        townGrid = null;
    }

    private void Come(bool useSavedStands)
    {
        isHere = true;
        roster.Belong(ChaosMap.WinterPorte, []);
        IReadOnlyList<PorteResidentSave> prior = useSavedStands && savedStands is not null ? savedStands : [];
        savedStands = null;

        for (int i = 0; i < residents.Count; i++)
        {
            Resident r = residents[i];
            // The roster owns any remaining body. Saved poses and new shifts
            // must never send it back to a bed, counter or market stall.
            if (ledger.FateOf(r.Who) is Fate.Dead or Fate.Removed) continue;
            RefreshGoal(r);
            r.NeedsGoalRefresh = false;

            if (ledger.FateOf(r.Who) == Fate.Down)
            {
                // Keep downed townsfolk right where they fell.
                Spot downAt = roster.Where(r.Who) ?? r.Goal ?? new Spot(ChaosMap.WinterPorte, source.Model.GateInPlace);
                roster.Send(r.Who, Whereabouts.At(downAt));
                continue;
            }

            PorteResidentSave? savedOne = null;
            for (int k = 0; k < prior.Count; k++)
                if (prior[k].OriginName == r.Spec.OriginName) { savedOne = prior[k]; break; }

            if (savedOne is PorteResidentSave restored)
            {
                roster.Send(r.Who, Whereabouts.At(new Spot(ChaosMap.WinterPorte, restored.FeetInPlace, restored.Yaw)));
                continue;
            }

            // Residents sleeping behind a non-enterable house door stay indoors (Away) when arriving at night.
            if (r.RetiresBehindDoor)
            {
                if (roster.PresenceOf(r.Who) != Presence.Away) roster.Leave(r.Who);
                r.IsThere = true;
                continue;
            }

            Spot initial = r.Goal ?? new Spot(ChaosMap.WinterPorte, source.Model.GateInPlace, 0f);
            roster.Send(r.Who, Whereabouts.At(initial));
            r.IsThere = true;
            r.Rest = r.Being?.Seat is null ? null : Town.RestOf(r.Who);
        }
        roster.Step(readClock());
    }

    private void QueueStaggeredRefresh()
    {
        goalsDirty = true;
        double baseTime = readPlayed();
        for (int i = 0; i < residents.Count; i++)
        {
            residents[i].NeedsGoalRefresh = true;
            residents[i].NextMoveAt = baseTime + (i % 10) * DepartureStaggerSeconds;
        }
    }

    private void RefreshGoal(Resident r)
    {
        if (ledger.FateOf(r.Who) != Fate.Alive) return;
        double now = readClock();
        r.Being = reasons.Now(r.Who, now);
        r.RetiresBehindDoor = false;
        r.EntersHall = false;

        Spot? spot = r.Being?.Seat is null ? null : Town.SpotOf(r.Who);
        Spot? walkTarget = spot;

        if (r.Being?.Seat is Seat seat && source.HouseOf(seat.Building) is ChaosPorteTownSource.HouseEntry house)
        {
            if (seat.For == ChaosTownGood.Bed || seat.For == ChaosTownGood.GuestBed)
            {
                if (house.Enterable)
                {
                    r.EntersHall = true;
                    walkTarget = new Spot(ChaosMap.WinterPorte, house.DoorstepInPlace, house.DoorYaw);
                }
                else
                {
                    r.RetiresBehindDoor = true;
                    walkTarget = new Spot(ChaosMap.WinterPorte, house.DoorstepInPlace, house.DoorYaw);
                }
            }
        }

        if (spot == r.Goal && walkTarget == r.WalkTarget) return;
        r.Goal = spot;
        r.WalkTarget = walkTarget;
        r.IsThere = false;
        r.Rest = null;
        r.Route = null;

        // If waking up from behind a non-enterable door, step back out onto their doorstep cleanly!
        if (isHere && !r.RetiresBehindDoor && ledger.FateOf(r.Who) == Fate.Alive && roster.PresenceOf(r.Who) == Presence.Away)
        {
            Spot emerge = r.WalkTarget ?? r.Goal ?? new Spot(ChaosMap.WinterPorte, source.Model.GateInPlace);
            if (day.HomeOf(r.Who) is int homeNum && source.HouseOf(homeNum) is ChaosPorteTownSource.HouseEntry homeHouse)
                emerge = new Spot(ChaosMap.WinterPorte, homeHouse.DoorstepInPlace, homeHouse.DoorYaw);
            roster.Send(r.Who, Whereabouts.At(emerge));
            roster.Step(now);
        }
    }

    private void StepAwakeResidents(float seconds, Vector3 playerSceneFeet, ulong step)
    {
        double played = readPlayed();

        // Staggered departures: refresh at most MaxGoalUpdatesPerStep residents whose stagger delay has elapsed.
        if (goalsDirty || Town.Waits)
        {
            int updated = 0;
            bool anyLeft = false;
            for (int i = 0; i < residents.Count; i++)
            {
                Resident r = residents[i];
                if (!r.NeedsGoalRefresh) continue;
                if (played < r.NextMoveAt || updated >= MaxGoalUpdatesPerStep)
                {
                    anyLeft = true;
                    continue;
                }
                r.NeedsGoalRefresh = false;
                RefreshGoal(r);
                updated++;
            }
            if (!anyLeft) goalsDirty = false;
        }

        // Snapshot everyone awake in the crowd (player + awake residents) without allocating.
        crowdBuffer.Clear();
        if (roster.PresenceOf(player) == Presence.Awake && ledger.FateOf(player) == Fate.Alive)
            crowdBuffer.Add(roster.WalkerOf(player));
        for (int i = 0; i < residents.Count; i++)
        {
            if (roster.PresenceOf(residents[i].Who) == Presence.Awake && ledger.FateOf(residents[i].Who) == Fate.Alive)
                crowdBuffer.Add(roster.WalkerOf(residents[i].Who));
        }

        for (int i = 0; i < residents.Count; i++)
        {
            Resident r = residents[i];
            if (roster.PresenceOf(r.Who) != Presence.Awake) continue;
            if (ledger.FateOf(r.Who) != Fate.Alive) continue;

            Walker walker = roster.WalkerOf(r.Who);

            // Turn toward the player ONLY while being talked to; turn back slowly afterwards.
            if (r.TalksUntil > played)
            {
                if (Vector3.Distance(playerSceneFeet, walker.Feet) <= TalkHearMetres)
                {
                    TurnTowards(r.Who, walker, Facing.Yaw(playerSceneFeet - walker.Feet, walker.Yaw), TurnToPlayerSpeed * seconds);
                    ways!.Rest(walker, playerSceneFeet, seconds);
                    continue;
                }
                r.TalksUntil = 0;
            }

            if (r.WalkTarget is not Spot target || r.Goal is not Spot finalGoal)
            {
                ways!.Rest(walker, walker.Feet + Facing.Forward(walker.Yaw), seconds);
                continue;
            }

            Vector3 finalScene = roster.InScene(finalGoal.Place, finalGoal.Feet);
            Vector3 targetScene = roster.InScene(target.Place, target.Feet);

            // Already inside their enterable hall or settled at their final spot?
            float distFinal = FlatDistance(finalScene, walker.Feet);
            if (r.IsThere && distFinal < 0.25f)
            {
                TurnTowards(r.Who, walker, finalGoal.Yaw, TurnBackSpeed * seconds);
                ways!.Rest(walker, walker.Feet + Facing.Forward(finalGoal.Yaw), seconds);
                continue;
            }

            float distTarget = FlatDistance(targetScene, walker.Feet);

            // Arrived at doorstep of a non-enterable house at night: retire cleanly through the door.
            if (r.RetiresBehindDoor && distTarget < 0.55f)
            {
                r.IsThere = true;
                r.Route = null;
                roster.Leave(r.Who);
                continue;
            }

            // Arrived at doorstep of an enterable hall at night: step cleanly inside to their bed spot.
            if (r.EntersHall && distTarget < 0.65f)
            {
                roster.Walk(r.Who, finalScene, finalGoal.Yaw);
                r.IsThere = true;
                r.Rest = r.Being?.Seat is null ? null : Town.RestOf(r.Who);
                r.Route = null;
                continue;
            }

            // Arrived at outdoor spot (gate watch, market stall, bench, work apron, standing spot).
            if (!r.RetiresBehindDoor && !r.EntersHall && distTarget < 0.08f)
            {
                if (!r.IsThere)
                {
                    r.IsThere = true;
                    r.Rest = r.Being?.Seat is null ? null : Town.RestOf(r.Who);
                }
                TurnTowards(r.Who, walker, finalGoal.Yaw, TurnBackSpeed * seconds);
                ways!.Rest(walker, walker.Feet + Facing.Forward(finalGoal.Yaw), seconds);
                continue;
            }

            // If currently inside an enterable hall leaving for the street, step cleanly out onto the doorstep first.
            if (!r.EntersHall && r.IsThere == false && day.HomeOf(r.Who) is int homeId
                && source.HouseOf(homeId) is { Enterable: true } homeEntry)
            {
                Vector3 homeMid = roster.InScene(ChaosMap.WinterPorte, homeEntry.FootInPlace);
                if (FlatDistance(homeMid, walker.Feet) < 3.0f && walk.Barriers.Stops(RustyWorlds.Between.Reaching.Body, walker.Feet + Vector3.UnitY * 0.9f, targetScene + Vector3.UnitY * 0.9f))
                {
                    Vector3 stepOut = roster.InScene(ChaosMap.WinterPorte, homeEntry.DoorstepInPlace);
                    if (living.Zones.MayStep(walker, stepOut)) roster.Walk(r.Who, stepOut, homeEntry.DoorYaw);
                    continue;
                }
            }

            r.IsThere = false;
            r.Rest = null;

            if (distTarget <= FinalStepMetres && living.Zones.MayStep(walker, targetScene)
                && !walk.Walled(ChaosPeople.PersonSize, walker.Feet, targetScene))
            {
                Vector3 nextFeet = Vector3.Lerp(walker.Feet, targetScene, MathF.Min(1f, WalkSpeed * seconds / MathF.Max(0.01f, distTarget)));
                roster.Walk(r.Who, nextFeet, Facing.Yaw(targetScene - walker.Feet, walker.Yaw));
                continue;
            }

            WalkStep next = ways!.Step(walker, new WalkRequest(targetScene, WalkSpeed * seconds, seconds, gridIds, MostVisitedCells, step)
            {
                Route = r.Route ??= new WalkRoute(townGrid!, GridCell),
                ToSpot = true,
            });
            if (next.Kind != WalkKind.Straight)
                roster.Walk(r.Who, next.Feet, next.Yaw);
        }

        using (TimedCrowd.Time())
            crowd!.Step(seconds);
    }

    private void TurnTowards(ActorId who, in Walker walker, float targetYaw, float maxStep)
    {
        float diff = MathF.IEEERemainder(targetYaw - walker.Yaw, MathF.Tau);
        if (MathF.Abs(diff) < 1e-4f) return;
        float nextYaw = MathF.Abs(diff) <= maxStep ? targetYaw : MathF.IEEERemainder(walker.Yaw + MathF.Sign(diff) * maxStep, MathF.Tau);
        roster.Walk(who, walker.Feet, nextYaw);
    }

    private bool IsSpotWalkable(in Spot at)
    {
        if (at.Place != ChaosMap.WinterPorte) return true;
        if (townGrid is not { Usable: true }) return true;
        Vector3 sceneAt = roster.InScene(at.Place, at.Feet);
        // Enterable hall interior spots sit behind a closed hinged door until opened; verify physical clearance directly.
        foreach (ChaosPorteTownSource.HouseEntry h in source.Model.HousesByNumber.Values)
        {
            if (!h.Enterable) continue;
            Vector2 p2 = new(at.Feet.X, at.Feet.Z);
            if (PointInOutline(p2, h.Site.Outline)) return true;
        }
        Vector3 gateScene = roster.InScene(ChaosMap.WinterPorte, source.Model.GateInPlace + new Vector3(0, 0, -2.5f));
        return townGrid.Joined(sceneAt, gateScene, MostVisitedCells);
    }

    private static bool PointInOutline(Vector2 pt, IReadOnlyList<Vector2> outline)
    {
        bool inside = false;
        for (int i = 0, last = outline.Count - 1; i < outline.Count; last = i++)
        {
            Vector2 a = outline[i], b = outline[last];
            if ((a.Y > pt.Y) != (b.Y > pt.Y) && pt.X < (b.X - a.X) * (pt.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    private static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    private Resident? FindByOrigin(string originName) =>
        residentByOrigin.TryGetValue(originName, out Resident? r) ? r : null;

    private Resident? FindByActor(ActorId who)
    {
        for (int i = 0; i < residents.Count; i++)
            if (residents[i].Who == who) return residents[i];
        return null;
    }

    // ITownRules

    void ITownRules.Moved(ActorId who, Town town, Seat? was, Seat? now)
    {
        if (FindByActor(who) is Resident r)
        {
            r.NeedsGoalRefresh = true;
            r.NextMoveAt = readPlayed();
            goalsDirty = true;
        }
    }

    void ITownRules.Shared(Town town) => QueueStaggeredRefresh();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        GoToSleep();
    }
}
