using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Chaos.Land;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Noticing;
using RustyWorlds.Time;
using RustyWorlds.Weather;

namespace Chaos.Voxels;

/// <summary>Result of blasting a stratified crater into Ring 0's 12.5 cm small-cube terrain.</summary>
internal readonly record struct ChaosBlastResult(
    bool Hit,
    int RemovedVoxels,
    Vector3 GlobalHitPoint,
    ChaosTerrainMaterial DeepestExposed);

/// <summary>Snapshot of the live small-cube voxel country for HUD and debug inspection.</summary>
internal readonly record struct ChaosCountryReadout(
    ulong Seed,
    double WorldX,
    double WorldY,
    double WorldZ,
    long OriginX,
    long OriginZ,
    int OriginRebases,
    string NearestSiteName,
    double NearestSiteDistance,
    string CountryDescription,
    ChaosColumn Column,
    ChaosVoxelRingStats Near,
    ChaosVoxelRingStats Mid,
    ChaosVoxelRingStats Far,
    int RecordedEdits,
    ChaosGrassMode GrassMode,
    ChaosTreeMode TreeMode,
    string Weather,
    float RainMmPerHour,
    bool MaxGraphics,
    bool PostEnabled,
    int TreesTilesCommitted,
    long TreesCommitted,
    double LastStreamMs,
    double InitialFillMs);

/// <summary>
/// Large-scale (8.192 km) streaming small-cube voxel country powered by <see cref="ChaosLand"/>.
/// Composes three concentric <c>GreedyCubes</c> <see cref="ChaosVoxelRing"/> sessions
/// (12.5 cm playable / 50 cm mid / 2 m horizon), deterministic small-cube forests via <see cref="ChaosCubeTrees"/>,
/// 64 m-quantized <c>WorldOrigin</c> rebasing, sunlit valley atmosphere, and persistent crater destruction.
/// </summary>
internal sealed partial class ChaosVoxelCountry : IDisposable
{
    internal const ulong DefaultSeed = 7;
    internal const float DrawDistanceMetres = 1400f;

    /// <summary>Origin rebase step aligned to Ring 2's 64 m chunk width (also exact multiples of Ring 1's 16 m and Ring 0's 4 m).</summary>
    internal const long RebaseQuantum = 64;
    internal const double RebaseThresholdMetres = 192;

    private const int NearRadiusChunks = 20;
    internal const float NearChunkMetres = ChaosVoxelRing.ChunkEdge * ChaosVoxelPitch.Medium;
    internal const float NearRadiusMetres = NearRadiusChunks * NearChunkMetres;

    internal static readonly ChaosVoxelRingSpec NearSpec = new(
        Name: "near",
        VoxelSize: ChaosVoxelPitch.Medium, // 0.125 m (12.5 cm) -> 4 m chunks
        RadiusChunks: NearRadiusChunks,    // 80 m of collidable terrain around the player
        InnerSkipMetres: 0f,
        YBiasMetres: 0f,
        Collides: true,
        PadUnderMetres: 3.0f,
        OperationsPerUpdate: 24,
        JobsAtOnce: 4,
        ColumnsPerJob: 4,
        SampleStride: 2);

    internal static readonly ChaosVoxelRingSpec MidSpec = new(
        Name: "mid",
        VoxelSize: ChaosVoxelPitch.Coarse, // 0.5 m (50 cm) -> 16 m chunks
        RadiusChunks: 11,                  // 176 m radius (352 m x 352 m)
        InnerSkipMetres: NearRadiusMetres - 2 * NearChunkMetres, // 72 m, leaving 8 m of overlap
        YBiasMetres: -0.18f,
        Collides: false,
        PadUnderMetres: 2.5f,
        OperationsPerUpdate: 16,
        JobsAtOnce: 3,
        ColumnsPerJob: 4,
        SampleStride: 1);

    internal static readonly ChaosVoxelRingSpec FarSpec = new(
        Name: "far",
        VoxelSize: 2.0f,                   // 2.0 m cubes -> 64 m chunks
        RadiusChunks: 11,                  // 704 m radius (~1.4 km wide horizon)
        InnerSkipMetres: 148f,             // 28 m overlap tucked below Ring 1; cleared only once Mid.AreaIsIn
        YBiasMetres: -0.65f,
        Collides: false,
        PadUnderMetres: 6.0f,
        OperationsPerUpdate: 12,
        JobsAtOnce: 2,
        ColumnsPerJob: 4,
        SampleStride: 1);

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly ChaosVoxelPalette palette;
    private readonly ChaosVoxelRing near;
    private readonly ChaosVoxelRing mid;
    private readonly ChaosVoxelRing far;
    private readonly ChaosGrassSystem grass;
    private readonly ChaosInlandWater water;
    private readonly ChaosWeather weather;
    private readonly ChaosAtmosphere atmosphere;
    private readonly ChaosFire fire;
    private readonly Dictionary<string, PorteHouseState> sharedHouseStates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChaosValleyTown> activeTowns = new(StringComparer.Ordinal);
    private readonly List<ChaosValleyTown> orderedActiveTowns = [];
    private readonly List<string> staleTownKeys = [];
    private readonly Dictionary<string, int> districtIndices = new(StringComparer.Ordinal);
    private ChaosValleyTown valleyTown;
    private CharacterObstacle[] combinedTownObstacles = [];
    private bool townsSuppressed;
    private readonly ChaosTownSite[] districts;
    private readonly (Vector3 Min, Vector3 Max)[] townClearings;
    private (Vector3 Min, Vector3 Max)[] townPlots = [];
    private readonly ChaosBuildingShowcase buildingShowcase;
    private readonly ChaosSite coastSite;
    private readonly float coastYawDegrees;
    private readonly bool includeTrees;
    private readonly Clock clock;
    private readonly Func<int> getDays;
    private readonly Func<double, double, bool> followOrigin;
    private readonly Action<double, double> prepareOrigin;
    private readonly Action? onVoxelsEdited;
    private readonly Action<string, bool, bool>? onPorteHouseDamaged;

    private ChaosCubeTrees? trees;
    private ChaosGrassMode grassMode = ChaosGrassMode.None;
    private ChaosTreeMode treeMode = ChaosTreeMode.Painted;
    private ulong cachedNearMeshRev, cachedMidMeshRev, cachedFarMeshRev;
    private long originX;
    private long originZ;
    private int originRebases;
    private double lastStreamMs;
    private double peakNearMs, peakMidMs, peakFarMs, peakRefreshMs, peakWeatherMs;
    private bool disposed;

    internal string StepPeakSummary => FormattableString.Invariant(
        $"near={peakNearMs:F2}ms mid={peakMidMs:F2}ms far={peakFarMs:F2}ms refresh={peakRefreshMs:F2}ms weather={peakWeatherMs:F2}ms");

    internal ChaosVoxelCountry(
        IEngineContext engine,
        PreparationJobs? jobs,
        ChaosLand land,
        Clock sharedClock,
        Func<int> getDays,
        Func<double, double, bool> followOrigin,
        Action<double, double> prepareOrigin,
        Func<(long X, long Z)> readOrigin,
        Vector3 initialValleyWorld,
        bool includeTrees = true,
        ChaosViewSave? savedView = null,
        Action? onVoxelsEdited = null,
        SpatialSession? sharedSession = null,
        PorteHouseState[]? savedPorteHouses = null,
        Action<string, bool, bool>? onPorteHouseDamaged = null,
        Func<FireCreateRequest, Fire>? createFire = null,
        Traces? sharedTraces = null)
    {
        this.engine = engine;
        this.land = land;
        this.includeTrees = includeTrees;
        clock = sharedClock;
        this.getDays = getDays;
        this.followOrigin = followOrigin;
        this.prepareOrigin = prepareOrigin;
        this.onVoxelsEdited = onVoxelsEdited;
        this.onPorteHouseDamaged = onPorteHouseDamaged;

        (coastSite, coastYawDegrees) = FindScenicCoast(land);
        palette = new ChaosVoxelPalette(engine, land, jobs);

        near = new ChaosVoxelRing(engine, jobs, land, palette, NearSpec, sharedSession);
        mid = new ChaosVoxelRing(engine, jobs, land, palette, MidSpec);
        far = new ChaosVoxelRing(engine, jobs, land, palette, FarSpec);
        water = new ChaosInlandWater(engine, land);
        grass = new ChaosGrassSystem(engine, near.Presentation, mid.Presentation);
        weather = new ChaosWeather(engine, land, land.Seed, savedView?.Weather, sharedTraces);
        atmosphere = new ChaosAtmosphere(engine, near.Session, land)
        {
            Harbour = PorteLanding.Find(land, frozen: false),
        };
        fire = new ChaosFire(engine, near.Session, land.Seed, this, createFire);
        districts = [ChaosTownSite.Harbour(land.WinterPorte), .. land.TownSites];
        for (int i = 0; i < districts.Length; i++)
            districtIndices[districts[i].Set] = i;
        if (savedPorteHouses is not null)
            foreach (var state in savedPorteHouses)
                sharedHouseStates[state.Id] = state;
        townClearings = [.. districts.Select(s => (s.Origin - new Vector3(4, 20, 4),
            s.Origin + new Vector3(s.Width + 4, 80, s.Depth + 6)))];
        ChaosTownSite initialDistrict = NearestDistrict(initialValleyWorld.X, initialValleyWorld.Z) ?? districts[0];
        valleyTown = CreateDistrictTown(initialDistrict);
        activeTowns[initialDistrict.Set] = valleyTown;
        RebuildOrderedTowns();

        long started = Stopwatch.GetTimestamp();
        double startX = initialValleyWorld.X;
        double startZ = initialValleyWorld.Z;
        double startY = initialValleyWorld.Y;
        prepareOrigin(startX, startZ);
        (long startOriginX, long startOriginZ) = readOrigin();
        buildingShowcase = new ChaosBuildingShowcase(engine, land, palette);
        ApplyOrigin(startOriginX, startOriginZ, countAsRebase: false);
        if (savedView?.InParty == true) StartCottage();
        FillAll(startX, startZ);

        Vector3 startLocal = LocalFromWorld(startX, startY, startZ);
        if (savedView is not null)
        {
            treeMode = savedView.TreeMode;
            atmosphere.SetMaxGraphics(savedView.MaxGraphics);
            atmosphere.SetPostEnabled(savedView.PostEnabled);
            atmosphere.SetProbesEnabled(savedView.ProbesEnabled);
            SetGrassMode(savedView.GrassMode, startLocal);
        }
        else
        {
            SetGrassMode(ChaosGrassMode.Painted, startLocal);
        }
        atmosphere.SyncWeather(weather, startLocal, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
        fire.SyncWeather(atmosphere.LastAir.Wind, atmosphere.LastAir.Rain, 0f, force: true);
        InitialFillMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    internal Clock Clock => clock;
    internal int Days => getDays();

    /// <summary>Called from the single <see cref="RustyWorlds.Places.SceneOrigin"/> <c>AlsoMoves</c> list whenever the 64 m origin moves.</summary>
    internal void OnOriginMoved(in WorldOriginCommitReceipt receipt)
    {
        if (disposed) return;
        long targetX = receipt.OriginAfterCellX;
        long targetZ = receipt.OriginAfterCellZ;
        if (targetX == originX && targetZ == originZ) return;
        ApplyOrigin(targetX, targetZ, countAsRebase: true);
    }

    internal ChaosViewSave SaveView(bool flying, Vector3 flyLocalEyes, bool inParty)
    {
        (double fx, double fy, double fz) = flying ? WorldFromLocal(flyLocalEyes) : (0, 0, 0);
        return new ChaosViewSave(
            Flying: flying,
            FlyWorldX: fx,
            FlyWorldY: fy,
            FlyWorldZ: fz,
            GrassMode: grassMode,
            TreeMode: treeMode,
            Weather: weather.Save(clock.Now),
            MaxGraphics: atmosphere.MaxGraphics,
            PostEnabled: atmosphere.PostEnabled,
            ProbesEnabled: atmosphere.ProbesEnabled,
            InParty: inParty);
    }

    internal ChaosLand Land => land;
    internal ChaosSite CoastSite => coastSite;
    internal float CoastYawDegrees => coastYawDegrees;
    internal ChaosValleyTown ValleyTown => valleyTown;
    internal IReadOnlyList<ChaosValleyTown> ActiveTowns => orderedActiveTowns;
    internal ChaosValleyTown? FindTown(string set) => activeTowns.TryGetValue(set, out ChaosValleyTown? town) ? town : null;
    internal PorteHouseState[] CaptureAllHouses() => [.. sharedHouseStates.Values.OrderBy(s => s.Id, StringComparer.Ordinal)];

    internal ChaosValleyTown? OwnsTown(in SpatialHit hit)
    {
        for (int i = 0; i < orderedActiveTowns.Count; i++)
            if (orderedActiveTowns[i].Owns(hit)) return orderedActiveTowns[i];
        return null;
    }

    internal (ChaosValleyTown Town, PorteHouse House)? DoorAt(in RustyWorlds.Playing.Gaze gaze)
    {
        for (int i = 0; i < orderedActiveTowns.Count; i++)
        {
            ChaosValleyTown town = orderedActiveTowns[i];
            if (town.DoorAt(gaze) is { } house) return (town, house);
        }
        return null;
    }

    internal ReadOnlySpan<CharacterObstacle> ActiveTownObstacles(double worldX, double worldZ)
    {
        if (disposed || townsSuppressed) return [];
        int count = 0;
        for (int i = 0; i < orderedActiveTowns.Count; i++)
        {
            ReadOnlySpan<CharacterObstacle> span = orderedActiveTowns[i].ActiveObstacles(worldX, worldZ, originX, originZ);
            if (span.IsEmpty) continue;
            if (count == 0 && orderedActiveTowns.Count == 1) return span;
            if (combinedTownObstacles.Length < count + span.Length)
                Array.Resize(ref combinedTownObstacles, Math.Max(count + span.Length, combinedTownObstacles.Length * 2 + 16));
            span.CopyTo(combinedTownObstacles.AsSpan(count));
            count += span.Length;
        }
        return count == 0 ? [] : combinedTownObstacles.AsSpan(0, count);
    }

    private ChaosValleyTown CreateDistrictTown(ChaosTownSite site) =>
        new(engine, land, palette, StreetOak, near.Session, site, districtIndices[site.Set], sharedHouseStates)
        {
            OnHouseDamaged = onPorteHouseDamaged,
            Suppressed = townsSuppressed,
        };

    private void RebuildOrderedTowns()
    {
        orderedActiveTowns.Clear();
        orderedActiveTowns.AddRange(activeTowns.Values);
        orderedActiveTowns.Sort(static (a, b) => a.DistrictIndex.CompareTo(b.DistrictIndex));
    }

    private void SetTownsSuppressed(bool suppressed)
    {
        townsSuppressed = suppressed;
        for (int i = 0; i < orderedActiveTowns.Count; i++)
            orderedActiveTowns[i].Suppressed = suppressed;
    }

    // Nearest district within coarse visibility, used for initial focus and HUD context.
    private ChaosTownSite? NearestDistrict(double x, double z)
    {
        double best = ChaosValleyTown.CoarseShowRadiusMetres;
        ChaosTownSite? nearest = null;
        foreach (var site in districts)
        {
            double distance = ChaosValleyTown.DistanceTo(site, x, z);
            if (distance > best) continue;
            nearest = site;
            best = distance;
        }
        return nearest;
    }

    /// <summary>
    /// Keeps every district within <see cref="ChaosValleyTown.CoarseShowRadiusMetres"/> simultaneously active
    /// with disjoint Engine ID bands, unloading non-primary skylines beyond <see cref="ChaosValleyTown.UnloadRadiusMetres"/>.
    /// </summary>
    private void StepTowns(double worldX, double worldZ)
    {
        bool changed = false;
        if (!townsSuppressed)
        {
            for (int i = 0; i < districts.Length; i++)
            {
                ChaosTownSite site = districts[i];
                double dist = ChaosValleyTown.DistanceTo(site, worldX, worldZ);
                if (dist <= ChaosValleyTown.CoarseShowRadiusMetres && !activeTowns.ContainsKey(site.Set))
                {
                    activeTowns[site.Set] = CreateDistrictTown(site);
                    changed = true;
                }
            }
        }

        // Update primary (nearest) town reference for HUD, tests, and default fallback.
        ChaosValleyTown nearest = valleyTown;
        double bestDist = double.PositiveInfinity;
        foreach (ChaosValleyTown town in activeTowns.Values)
        {
            double d = town.DistanceToTown(worldX, worldZ);
            if (d < bestDist)
            {
                bestDist = d;
                nearest = town;
            }
        }
        valleyTown = nearest;

        // Hysteresis unload any non-primary skyline that has receded past UnloadRadiusMetres.
        staleTownKeys.Clear();
        foreach ((string key, ChaosValleyTown town) in activeTowns)
        {
            if (ReferenceEquals(town, valleyTown)) continue;
            if (town.DistanceToTown(worldX, worldZ) > ChaosValleyTown.UnloadRadiusMetres)
                staleTownKeys.Add(key);
        }
        for (int i = 0; i < staleTownKeys.Count; i++)
        {
            string key = staleTownKeys[i];
            activeTowns[key].Dispose();
            activeTowns.Remove(key);
            changed = true;
        }
        if (changed) RebuildOrderedTowns();

        for (int i = 0; i < orderedActiveTowns.Count; i++)
            orderedActiveTowns[i].Step(worldX, worldZ, originX, originZ);
    }

    internal ChaosSite CottageSite => Cottage!.Site;
    internal float CottageYawDegrees => Cottage!.ApproachYawDegrees;
    internal SpatialSession CollisionSession => near.Session;
    internal ChaosVoxelPalette Palette => palette;
    internal ChaosVoxelRing NearRing => near;
    internal ChaosVoxelRing MidRing => mid;
    internal ChaosVoxelRing FarRing => far;
    internal ChaosWeather WeatherSystem => weather;
    internal ChaosAtmosphere Atmosphere => atmosphere;
    internal ChaosFire FireSystem => fire;

    internal ReadOnlySpan<AppearanceFact> WithScenery(ReadOnlySpan<AppearanceFact> facts, double time)
    {
        water.SetWeather(atmosphere.LastAir);
        ReadOnlySpan<AppearanceFact> current = water.WithWater(Cottage is { } home ? home.WithShift(facts, time, originX, originZ) : facts, originX, originZ);
        for (int i = 0; i < orderedActiveTowns.Count; i++)
            current = orderedActiveTowns[i].WithFacts(current, time, originX, originZ);
        return current;
    }

    internal long OriginX => originX;
    internal long OriginZ => originZ;
    internal int OriginRebases => originRebases;
    internal double InitialFillMs { get; }
    internal double LastStreamMs => lastStreamMs;
    internal bool AllSettled => near.Settled && mid.Settled && far.Settled;
    internal ChaosGrassMode GrassMode => grassMode;
    internal ChaosTreeMode TreeMode => treeMode;
    internal string Weather => atmosphere.WeatherName;
    internal bool MaxGraphics => atmosphere.MaxGraphics;
    internal bool PostEnabled => atmosphere.PostEnabled;
    internal bool ProbesEnabled => atmosphere.ProbesEnabled;
    internal double TreeGrowMs => trees?.GrowMilliseconds ?? 0;
    internal double TreeCubeMeshMs => trees?.CubeMeshMilliseconds ?? 0;
    internal double TreeHybridMeshMs => trees?.HybridMeshMilliseconds ?? 0;
    internal int TreeHybridAvgTris => trees?.HybridAvgTriangles ?? 0;
    internal bool TreesVisible => trees?.Visible ?? false;
    internal int PendingGroundTreeTiles => trees?.PendingGroundTiles ?? 0;
    internal int DrawnTreeTiles => trees?.DrawnTileCount ?? 0;
    internal long DrawnTreeCount => trees?.DrawnTreeCount ?? 0;
    internal int CommittedTreeTiles => trees?.TilesCommitted ?? 0;
    internal long CommittedTrees => trees?.TreesCommitted ?? 0;
    internal int CountUnsupportedDrawnTreeTiles() => trees?.CountUnsupportedDrawnTiles() ?? 0;
    internal int CountDrawnTreeTilesIntersecting(double minX, double minZ, double maxX, double maxZ) =>
        trees?.CountDrawnTilesIntersecting(minX, minZ, maxX, maxZ) ?? 0;
    internal Action<long, long, VegetationRecord[]>? OnTreeTileCommitted
    {
        get => trees?.OnTileCommitted;
        set { if (trees is not null) trees.OnTileCommitted = value; }
    }
    internal VegetationReadout? ReadTreeStatus() => trees?.ReadStatus();

    private long ReadTerrainLossStamp() =>
        near.EvictedChunks + mid.EvictedChunks + far.EvictedChunks
        + near.HoleVersion + mid.HoleVersion + far.HoleVersion;

    internal void SetIndoors(bool inside)
    {
        if (disposed) return;
        atmosphere.SetIndoors(inside);
        SyncTreesVisibility();
    }

    internal void SetReliefMapMode(bool active)
    {
        if (disposed) return;
        atmosphere.SetReliefMapMode(active);
        SyncTreesVisibility();
    }

    private void SyncTreesVisibility() =>
        trees?.SetVisible(!atmosphere.IsIndoors && !atmosphere.IsReliefMapMode);

    private void RefreshTerrainMeshRevisions()
    {
        cachedNearMeshRev = near.ReadMeshRevision();
        cachedMidMeshRev = mid.ReadMeshRevision();
        cachedFarMeshRev = far.ReadMeshRevision();
    }

    /// <summary>True when at least one terrain ring currently holds a resident, meshed surface at global (<paramref name="worldX"/>, <paramref name="worldZ"/>).</summary>
    internal bool HasDrawnGroundAt(double worldX, double worldZ)
    {
        RefreshTerrainMeshRevisions();
        return HasDrawnGroundAtCached(worldX, worldZ);
    }

    private bool HasDrawnGroundAtCached(double worldX, double worldZ) =>
        near.HasDrawnGroundAt(worldX, worldZ, cachedNearMeshRev)
        || mid.HasDrawnGroundAt(worldX, worldZ, cachedMidMeshRev)
        || far.HasDrawnGroundAt(worldX, worldZ, cachedFarMeshRev);

    internal void SetWeather(RustyWorlds.Weather.WeatherKind kind, Vector3 localViewer)
    {
        (double wx, _, double wz) = WorldFromLocal(localViewer);
        weather.Have(kind, wx, wz, clock.Now);
        atmosphere.SyncWeather(weather, localViewer, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
        fire.SyncWeather(atmosphere.LastAir.Wind, atmosphere.LastAir.Rain, 0f, force: true);
    }

    internal void SetMaxGraphics(bool enabled, Vector3 localViewer)
    {
        atmosphere.SetMaxGraphics(enabled);
        atmosphere.SyncWeather(weather, localViewer, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
    }

    internal void SetPostEnabled(bool enabled) => atmosphere.SetPostEnabled(enabled);

    internal void SetProbesEnabled(bool enabled, Vector3 localViewer)
    {
        atmosphere.SetProbesEnabled(enabled);
        atmosphere.SyncWeather(weather, localViewer, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
    }

    // Voxel presentations copy the material descriptors when bound.
    private void BindTerrain(bool painted)
    {
        var bindings = painted ? palette.PaintedBindings : palette.Bindings;
        void Bind(ChaosVoxelRing ring) => engine.VoxelScenePresentation.UpdateSceneDirectional(
            new(ring.Presentation, bindings, ReadOnlyMemory<VoxelSceneFaceMaterialBinding>.Empty));
        Bind(near);
        Bind(mid);
        Bind(far);
    }

    /// <summary>Switches between bare terrain, voxel grass and the scatter treatments live.</summary>
    internal void SetGrassMode(ChaosGrassMode next, Vector3 localViewer)
    {
        if (disposed || grassMode == next) return;
        bool wasVoxels = grassMode == ChaosGrassMode.Voxels;
        bool wantVoxels = next == ChaosGrassMode.Voxels;
        bool paint = next == ChaosGrassMode.Painted;
        if ((grassMode == ChaosGrassMode.Painted) != paint) BindTerrain(paint);
        grassMode = next;

        grass.ApplyMode(next);
        if (wasVoxels != wantVoxels)
        {
            (double wx, _, double wz) = WorldFromLocal(localViewer);
            near.SetVoxelGrass(wantVoxels, wx, wz);
        }
        engine.VoxelScenePresentation.RefreshScene(near.Presentation);
        engine.VoxelScenePresentation.RefreshScene(mid.Presentation);
    }

    /// <summary>Switches between full tiny-cube trees and hybrid cube-trunk + sprite-leaf trees in place.</summary>
    internal void SetTreeMode(ChaosTreeMode next)
    {
        if (disposed || treeMode == next) return;
        treeMode = next;
        trees?.SetMode(next);
    }

    /// <summary>Binds small-cube forests to the active camera so 64 m tiles stream around the viewer across rebases.</summary>
    internal void AttachCamera(Camera? camera, double viewerX, double viewerZ)
    {
        if (!includeTrees || trees is not null || disposed) return;
        trees = new ChaosCubeTrees(engine, near.Session, land, palette, camera, viewerX, viewerZ, treeMode,
            excludeTree: (x, z) => Cottage?.ExcludesTree(x, z) == true || InTown(x, z) || land.Dens.ExcludesTree(x, z),
            prepareGroundCheck: RefreshTerrainMeshRevisions,
            hasDrawnGroundAt: HasDrawnGroundAtCached,
            readTerrainLossStamp: ReadTerrainLossStamp);
        SyncTreesVisibility();
    }

    private bool InTown(double x, double z)
    {
        foreach (var a in townClearings)
            if (x >= a.Min.X && x <= a.Max.X && z >= a.Min.Z && z <= a.Max.Z) return true;
        foreach (var a in townPlots)
            if (x >= a.Min.X && x <= a.Max.X && z >= a.Min.Z && z <= a.Max.Z) return true;
        return false;
    }

    internal Appearance? StreetOak(int kind) => trees?.StreetOak(kind);

    private void ClearForTown(TownWalk? study)
    {
        // Leave trees and grass in the unbuilt parts of the outline.
        var prior = townPlots;
        townPlots = study == null ? [] : study.ClearingStrips();
        SetTownsSuppressed(Cottage?.Harbour != null || study != null);
        foreach (var strip in prior) trees?.RefreshTown(strip.Min, strip.Max);
        foreach (var strip in townPlots) trees?.RefreshTown(strip.Min, strip.Max);
        RefreshGrassExclusions(originX, originZ);
    }

    internal void AttachCamera(Camera? camera) => AttachCamera(camera, land.Redgate.X, land.Redgate.Z);

    internal Vector3 LocalFromWorld(double worldX, double worldY, double worldZ) =>
        new((float)(worldX - originX), (float)worldY, (float)(worldZ - originZ));

    internal (double X, double Y, double Z) WorldFromLocal(Vector3 local) =>
        (local.X + originX, local.Y, local.Z + originZ);

    internal Vector3 SpawnFeetAt(ChaosSite site)
    {
        double surface = ChaosVoxelPitch.Snap(land.HeightAt(site.X, site.Z), ChaosVoxelPitch.Medium);
        return LocalFromWorld(site.X, surface, site.Z);
    }

    /// <summary>
    /// Advances streaming around <paramref name="localViewer"/>, asking the single <see cref="RustyWorlds.Places.SceneOrigin"/>
    /// to rebase by 64 m multiples when the viewer walks beyond 192 m from the current origin.
    /// </summary>
    internal bool Step(Vector3 localViewer, Action<Vector3>? onRebase = null, float playSeconds = 0f, bool underRoof = false)
    {
        if (disposed) return false;
        long started = Stopwatch.GetTimestamp();
        double worldX = localViewer.X + originX;
        double worldZ = localViewer.Z + originZ;

        bool rebased = followOrigin(worldX, worldZ);
        Vector3 shiftedViewer = rebased ? LocalFromWorld(worldX, localViewer.Y, worldZ) : localViewer;
        long tNear = Stopwatch.GetTimestamp();
        bool nearChanged = near.Follow(worldX, worldZ);
        long tMid = Stopwatch.GetTimestamp();
        mid.UpdateInnerHole(worldX, worldZ, snapMetres: NearChunkMetres, NearCoversMiddle);
        bool midChanged = mid.Follow(worldX, worldZ);
        long tFar = Stopwatch.GetTimestamp();
        far.UpdateInnerHole(worldX, worldZ, snapMetres: 16.0,
            (hx, hz) => NearCoversMiddle(worldX, worldZ) && mid.AreaIsIn(hx, hz, 150.0));
        bool farChanged = far.Follow(worldX, worldZ);
        long tRef = Stopwatch.GetTimestamp();
        if (palette.Rock?.Follow(new((float)worldX, localViewer.Y, (float)worldZ)) == true)
            BindTerrain(grassMode == ChaosGrassMode.Painted);
        else
        {
            if (nearChanged) engine.VoxelScenePresentation.RefreshScene(near.Presentation);
            if (midChanged) engine.VoxelScenePresentation.RefreshScene(mid.Presentation);
            if (farChanged) engine.VoxelScenePresentation.RefreshScene(far.Presentation);
        }
        long tW = Stopwatch.GetTimestamp();

        if (includeTrees && trees is null) AttachCamera(null, worldX, worldZ);
        water.Follow(worldX, worldZ);
        StepTowns(worldX, worldZ);
        Cottage?.PlaceDetails();
        trees?.Step(worldX, worldZ);
        atmosphere.SyncWeather(weather, shiftedViewer, originX, originZ, clock.Now, clock.Pace, playSeconds, forceRefresh: rebased, underRoofNow: underRoof);
        fire.SyncWeather(atmosphere.LastAir.Wind, atmosphere.LastAir.Rain, playSeconds, force: rebased);
        long tEnd = Stopwatch.GetTimestamp();

        peakNearMs = Math.Max(peakNearMs, Stopwatch.GetElapsedTime(tNear, tMid).TotalMilliseconds);
        peakMidMs = Math.Max(peakMidMs, Stopwatch.GetElapsedTime(tMid, tFar).TotalMilliseconds);
        peakFarMs = Math.Max(peakFarMs, Stopwatch.GetElapsedTime(tFar, tRef).TotalMilliseconds);
        peakRefreshMs = Math.Max(peakRefreshMs, Stopwatch.GetElapsedTime(tRef, tW).TotalMilliseconds);
        peakWeatherMs = Math.Max(peakWeatherMs, Stopwatch.GetElapsedTime(tW, tEnd).TotalMilliseconds);
        lastStreamMs = Stopwatch.GetElapsedTime(started, tEnd).TotalMilliseconds;
        return rebased;
    }

    // Keep the coarser surface until the entire new hole and a metre beyond it are covered.
    private bool NearCoversMiddle(double x, double z) => near.AreaIsIn(x, z, MidSpec.InnerSkipMetres + 1);

    /// <summary>
    /// Immediate synchronous collider radius built on a teleport (covers player footing, the full 28 m
    /// following WalkGrid including its 39.6 m corners, the 32 m firing range, and approach-walk studies
    /// such as <c>chaos.camp</c>); outer near, mid, far, and water stream progressively.
    /// </summary>
    internal const double TeleportNearRadius = 44.0;

    /// <summary>Teleports immediately to a named settlement site, rebasing via the single SceneOrigin and streaming outer rings progressively.</summary>
    internal Vector3 JumpTo(ChaosSite site, Action<Vector3>? onRebase = null) =>
        JumpToWorld(site.X, site.Z, onRebase);

    /// <summary>Teleports immediately to global (worldX, worldZ), rebasing via the single SceneOrigin, filling immediate colliders synchronously, and streaming outer rings progressively.</summary>
    internal Vector3 JumpToWorld(double worldX, double worldZ, Action<Vector3>? onRebase = null)
    {
        prepareOrigin(worldX, worldZ);
        PrepareTeleport(worldX, worldZ);
        StepTowns(worldX, worldZ);
        trees?.Step(worldX, worldZ);
        double surface = ChaosVoxelPitch.Snap(land.HeightAt(worldX, worldZ), ChaosVoxelPitch.Medium);
        Vector3 local = LocalFromWorld(worldX, surface, worldZ);
        atmosphere.SyncWeather(weather, local, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
        return local;
    }

    /// <summary>
    /// Prepares 12.5 cm cube ground (and mid-ring visual ground) for a crossing arriving at (<paramref name="worldX"/>, <paramref name="worldZ"/>).
    /// Rebases the shared origin once if needed, streams progressively while <paramref name="fillNow"/> is false
    /// (or fills synchronously when <paramref name="fillNow"/> is true), and reports ready once colliders—and when
    /// <paramref name="requireDrawn"/> is true, near and mid-ring visual meshes—are in place.
    /// </summary>
    internal bool PrepareArrival(double worldX, double worldZ, double carryRadius, bool fillNow, bool allowRebase = true, bool requireDrawn = true)
    {
        if (disposed) return false;
        if (allowRebase && (Math.Abs(worldX - originX) > RebaseThresholdMetres || Math.Abs(worldZ - originZ) > RebaseThresholdMetres))
            prepareOrigin(worldX, worldZ);

        if (allowRebase)
        {
            _ = near.EvictIfDisjoint(worldX, worldZ);
            bool midEvicted = mid.EvictIfDisjoint(worldX, worldZ);
            bool farEvicted = far.EvictIfDisjoint(worldX, worldZ);
            if (!midEvicted)
                _ = mid.ClearInnerHoleIfStale(worldX, worldZ, snapMetres: NearChunkMetres,
                    (hx, hz) => NearCoversMiddle(worldX, worldZ)
                        && mid.ActiveHole is ChaosVoxelRing.InnerHole cur
                        && Math.Abs(cur.X - hx) <= NearChunkMetres
                        && Math.Abs(cur.Z - hz) <= NearChunkMetres);
            if (!farEvicted)
                _ = far.ClearInnerHoleIfStale(worldX, worldZ, snapMetres: 16.0,
                    (hx, hz) => NearCoversMiddle(worldX, worldZ) && mid.AreaIsIn(hx, hz, 150.0));
        }

        bool collidersReady = near.CollidersReadyAround(worldX, worldZ, carryRadius);
        if (!collidersReady)
        {
            if (fillNow)
            {
                // Make only the immediate collider ring solid now; remaining near/mid/far chunks stream smoothly in the background.
                near.MakeNow(worldX, worldZ, carryRadius);
            }
            else
            {
                // Keep EngineWorker threads focused on Ring 0 arrival colliders first; once colliders are in,
                // Ring 0 and Ring 1 (mid) stream visual meshes together while the map still covers the viewport.
                if (near.Follow(worldX, worldZ))
                    engine.VoxelScenePresentation.RefreshScene(near.Presentation);
            }
            collidersReady = near.CollidersReadyAround(worldX, worldZ, carryRadius);
        }

        bool nearDrawnReady = !requireDrawn || (collidersReady && near.DrawnGroundReadyAround(worldX, worldZ, carryRadius));
        bool midDrawnReady = !requireDrawn || (collidersReady && MidArrivalDrawnReady(worldX, worldZ));
        if (collidersReady && (!nearDrawnReady || !midDrawnReady))
        {
            // Keep driving streaming & presentation refresh until near (24 m) and mid-ring (152 m) meshes
            // catch up to committed arrival chunks so low coastal banks never expose the sea past 24 m.
            if (!nearDrawnReady || mid.ActiveHole is not null)
            {
                _ = near.Follow(worldX, worldZ);
                engine.VoxelScenePresentation.RefreshScene(near.Presentation);
                if (!nearDrawnReady)
                    nearDrawnReady = near.DrawnGroundReadyAround(worldX, worldZ, carryRadius);
            }
            if (!midDrawnReady)
            {
                _ = mid.Follow(worldX, worldZ);
                engine.VoxelScenePresentation.RefreshScene(mid.Presentation);
                midDrawnReady = MidArrivalDrawnReady(worldX, worldZ);
            }
        }

        if (collidersReady)
        {
            water.Follow(worldX, worldZ);
            StepTowns(worldX, worldZ);
        }
        trees?.SuppressUnsupportedDrawnTiles();
        trees?.Step(worldX, worldZ);
        return collidersReady && nearDrawnReady && midDrawnReady;
    }

    private bool MidArrivalDrawnReady(double worldX, double worldZ)
    {
        if (!mid.DrawnAreaReadyAround(worldX, worldZ, ChaosGround.ArrivalMidDrawRadius))
            return false;
        return mid.ActiveHole is not ChaosVoxelRing.InnerHole hole
            || near.DrawnAreaReadyAround(hole.X, hole.Z, hole.Radius);
    }

    /// <summary>Applies external 12.5 cm cube clears (e.g. from <see cref="ChaosWorld.DestroyBridge"/>) across all loaded rings.</summary>
    internal void ApplyExternalEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (disposed || edits.IsEmpty) return;
        near.ApplyLiveEdits(edits);
        ComputeBounds(edits, out double minX, out double maxX, out double minZ, out double maxZ);
        mid.RebuildResidentInArea(minX, maxX, minZ, maxZ);
        far.RebuildResidentInArea(minX, maxX, minZ, maxZ);
    }

    /// <summary>Applies Engine <see cref="ChaosFire"/> charring and burn-out voxel edits across all rings and persistent save state.</summary>
    internal void ApplyFireEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> recorded, VoxelEdit[] edits)
    {
        if (disposed || recorded.IsEmpty || edits.Length == 0) return;
        near.ApplyAndRecordEdits(recorded, edits);
        ComputeBounds(recorded, out double minX, out double maxX, out double minZ, out double maxZ);
        mid.RebuildResidentInArea(minX, maxX, minZ, maxZ);
        far.RebuildResidentInArea(minX, maxX, minZ, maxZ);
        onVoxelsEdited?.Invoke();
    }

    /// <summary>
    /// Takes a few cubes out of what is loaded, as a stroke or a shot does, and whatever ground no longer has a hold without them. The lowest
    /// cubes of the land stay, as they do in a blast. Gives how many went.
    /// </summary>
    internal int TakeOut(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> cubes)
    {
        ChaosRockCrater crater = near.NewCut();
        List<(int X, int Y, int Z, ushort Slot)> taken = [];
        foreach ((int x, int y, int z, _) in cubes)
        {
            if (y < near.LowestToTakeAt(x, z)) continue;
            taken.Add((x, y, z, 0));
            crater.Clear(x, y, z);
        }
        if (taken.Count == 0) return 0;
        foreach ((int x, int y, int z) in crater.Hanging()) taken.Add((x, y, z, 0));
        ApplyExternalEdits(CollectionsMarshal.AsSpan(taken));
        return taken.Count;
    }

    /// <summary>Removes external 12.5 cm cube edits (e.g. from <see cref="ChaosWorld.RestoreBridge"/>) across all loaded rings.</summary>
    internal void ClearExternalEdits(ReadOnlySpan<(int X, int Y, int Z)> coords)
    {
        if (disposed || coords.IsEmpty) return;
        near.ClearRecordedEdits(coords);
        ComputeBounds(coords, out double minX, out double maxX, out double minZ, out double maxZ);
        mid.RebuildResidentInArea(minX, maxX, minZ, maxZ);
        far.RebuildResidentInArea(minX, maxX, minZ, maxZ);
    }

    /// <summary>A shallow cut in the contacted face. Follow the incoming
    /// stroke along the surface. Only a pick can dig into the layer behind it.</summary>
    internal int Cut(SpatialHit hit, Vector3 impulse, float power, out uint material)
    {
        int x = (int)hit.VoxelX, y = (int)hit.VoxelY, z = (int)hit.VoxelZ;
        VoxelReadout first = engine.Voxel.Read(new(near.Session, new(x, y, z)));
        material = first.MaterialSlot;
        if (!first.Present || ChaosVoxelPalette.Strength(material) > power) return 0;

        Span<(int X, int Y, int Z, ushort Slot)> cut = stackalloc (int, int, int, ushort)[4];
        cut[0] = (x, y, z, 0);
        int count = 1;
        Vector3 normal = hit.Normal;
        Vector3 tangent = impulse - normal * Vector3.Dot(impulse, normal);
        if (tangent.LengthSquared() > 16)
        {
            Vector3 size = Vector3.Abs(tangent);
            int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y > size.Z ? 1 : 2;
            Vector3 along = Vector3.Zero;
            along[axis] = MathF.Sign(tangent[axis]);
            if (CanCut(along, power * .87f, out var next)) cut[count++] = next;
            if (CanCut(-along, power * .70f, out var previous)) cut[count++] = previous;
        }
        if (power > 3 && normal.LengthSquared() > .5f && CanCut(-normal, power * .76f, out var behind))
            cut[count++] = behind;

        count = TakeOut(cut[..count]);
        if (count > 0) onVoxelsEdited?.Invoke();
        return count;

        bool CanCut(Vector3 offset, float force, out (int, int, int, ushort) cell)
        {
            int cx = x + (int)offset.X, cy = y + (int)offset.Y, cz = z + (int)offset.Z;
            cell = (cx, cy, cz, 0);
            VoxelReadout voxel = engine.Voxel.Read(new(near.Session, new(cx, cy, cz)));
            return voxel.Present && ChaosVoxelPalette.Strength(voxel.MaterialSlot) <= force;
        }
    }

    /// <summary>
    /// Heavy demolition smash (e.g. 2H sledgehammer) that fractures a ragged cluster of 12.5 cm cubes
    /// across masonry, timber, plaster, and earth, biased into the face and along the swing direction.
    /// </summary>
    internal int Smash(SpatialHit hit, Vector3 impulse, float power, float radiusMetres, out uint material)
    {
        int x = (int)hit.VoxelX, y = (int)hit.VoxelY, z = (int)hit.VoxelZ;
        VoxelReadout first = engine.Voxel.Read(new(near.Session, new(x, y, z)));
        material = first.MaterialSlot;
        if (!first.Present || ChaosVoxelPalette.Strength(material) > power) return 0;

        const float pitch = ChaosVoxelPitch.Medium;
        Vector3 normal = hit.Normal.LengthSquared() > .5f ? Vector3.Normalize(hit.Normal) : Vector3.UnitY;
        Vector3 tangent = impulse - normal * Vector3.Dot(impulse, normal);
        Vector3 along = tangent.LengthSquared() > 1e-4f ? Vector3.Normalize(tangent) : Vector3.Zero;

        // Shift the smash centre half a cell into the struck surface so walls fracture cleanly behind the face.
        Vector3 center = new Vector3(x, y, z) - normal * 0.55f;
        float radiusCells = Math.Max(1.4f, radiusMetres / pitch);
        int reach = (int)MathF.Ceiling(radiusCells) + 1;
        List<(int X, int Y, int Z, ushort Slot)> smashed = [];

        for (int dz = -reach; dz <= reach; dz++)
        for (int dy = -reach; dy <= reach; dy++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            int cx = x + dx, cy = y + dy, cz = z + dz;
            Vector3 off = new Vector3(cx, cy, cz) - center;
            // Slightly stretch the smash footprint along the swing tangent for wide breaching sweeps.
            float alongComp = along != Vector3.Zero ? Vector3.Dot(off, along) : 0f;
            Vector3 scaled = off - along * (alongComp * 0.22f);
            float dist = scaled.Length() / radiusCells;
            if (dist > 1.0f + 0.18f * CellNoise(cx, cy, cz)) continue;

            VoxelReadout voxel = dx == 0 && dy == 0 && dz == 0 ? first : engine.Voxel.Read(new(near.Session, new(cx, cy, cz)));
            if (!voxel.Present || voxel.MaterialSlot is 0 or (uint)ChaosTerrainMaterial.Water) continue;
            float falloff = Math.Clamp(1.18f - 0.52f * dist, 0.50f, 1.15f);
            if (ChaosVoxelPalette.Strength(voxel.MaterialSlot) > power * falloff) continue;
            smashed.Add((cx, cy, cz, 0));
        }

        if (smashed.Count == 0) return 0;
        int removed = TakeOut(CollectionsMarshal.AsSpan(smashed));
        if (removed > 0) onVoxelsEdited?.Invoke();
        return removed;
    }

    /// <summary>
    /// Casts a ray into Ring 0's 12.5 cm cubes and carves a ragged, strength-weighted crater or breach
    /// through terrain, town walls, buildings, and river bridge decks. Cleared cubes persist across chunk evictions.
    /// </summary>
    internal ChaosBlastResult BlastCrater(Vector3 localEye, Vector3 forward, float radiusMetres = 1.6f, float power = 3.2f)
    {
        if (disposed) return default;
        Vector3 dir = Vector3.Normalize(forward);
        SpatialHit hit = engine.Spatial.PickVoxel(new SpatialPickRequest(near.Session, localEye, dir, 80.0));
        SpatialHit wall = engine.Spatial.CastRay(new(near.Session, localEye, dir, 80,
            new(uint.MaxValue, uint.MaxValue), default, default, default));
        if (OwnsTown(wall) is not null && (!hit.Present || wall.Distance < hit.Distance)) hit = wall;
        if (!hit.Present) return default;

        Vector3 localImpact = hit.Point + dir * (radiusMetres * 0.25f);
        return BlastAt(localImpact, radiusMetres, power, out _);
    }

    /// <summary>
    /// Carves a ragged, strength-weighted blast crater at an explicit local position (used by thrown iron bombs and <see cref="BlastCrater"/>).
    /// Updates Ring 0 collision, rock overhangs, mid/far LOD rings, saves, bridges, and walk grids.
    /// </summary>
    internal ChaosBlastResult BlastAt(Vector3 localImpact, float radiusMetres, float power, out uint dominantSlot,
        List<(int X, int Y, int Z)>? practiceCuts = null)
    {
        dominantSlot = (uint)ChaosTerrainMaterial.Soil;
        if (disposed) return default;

        double gx = localImpact.X + originX;
        double gy = localImpact.Y;
        double gz = localImpact.Z + originZ;

        float pitch = ChaosVoxelPitch.Medium;
        float radiusCubes = radiusMetres / pitch;
        int reach = (int)MathF.Ceiling(radiusCubes) + 1;
        int cx = (int)Math.Floor(gx / pitch);
        int cy = (int)Math.Floor(gy / pitch);
        int cz = (int)Math.Floor(gz / pitch);

        Vector3 center = new((float)(gx / pitch), (float)(gy / pitch), (float)(gz / pitch));
        List<VoxelEdit> edits = [];
        List<(int X, int Y, int Z, ushort Slot)> recorded = [];
        ChaosTerrainMaterial deepest = ChaosTerrainMaterial.Air;
        int lowestClearedY = int.MaxValue;
        uint firstRemovedSlot = 0;
        bool touchesDen = land.Dens.Intersects(gx - radiusMetres - 1, gx + radiusMetres + 1, gz - radiusMetres - 1, gz + radiusMetres + 1);
        ChaosRockCrater? broken = (land.BareRock.IsShaped || touchesDen) ? near.NewCrater() : null;
        int west = cx - reach, low = cy - reach, north = cz - reach, side = 2 * reach + 1;
        uint[]? built = land.Structures.SampleBlock(west, low, north, side, pitch);
        ChaosColumn[] columns = land.ColumnsOver((west + 0.5) * pitch, (north + 0.5) * pitch, pitch, side);
        float invRadiusCubes = 1f / radiusCubes;
        float radiusCubesSq = radiusCubes * radiusCubes;

        for (int vz = cz - reach; vz <= cz + reach; vz++)
        {
            float dz = vz + 0.5f - center.Z;
            float dzSq = dz * dz;
            if (dzSq > radiusCubesSq) continue;
            int zOff = vz - north;
            int zColBase = zOff * side;
            int zBuiltBase = zColBase * side;

            for (int vx = cx - reach; vx <= cx + reach; vx++)
            {
                float dx = vx + 0.5f - center.X;
                float dxzSq = dzSq + dx * dx;
                if (dxzSq > radiusCubesSq) continue;

                ChaosColumn col = columns[zColBase + vx - west];
                int topY = ChaosVoxelRing.TopVoxelIndex(col.SurfaceY, pitch);
                int minSafeY = topY - (int)Math.Ceiling((NearSpec.PadUnderMetres - 0.5f) / pitch);
                // The side of a high block is rock down to where its piece of land ends, far below its top.
                if (broken is not null) minSafeY = Math.Min(minSafeY, near.LowestToTakeAt(vx, vz));
                int yStart = Math.Max(cy - reach, minSafeY);
                int yEnd = cy + reach;
                if (yStart > yEnd) continue;

                int xBuilt = vx - west;
                for (int vy = yStart; vy <= yEnd; vy++)
                {
                    float dy = vy + 0.5f - center.Y;
                    float distSq = dxzSq + dy * dy;
                    if (distSq > radiusCubesSq) continue;

                    float dist = MathF.Sqrt(distSq) * invRadiusCubes;
                    float jitter = 0.28f * CellNoise(vx, vy, vz);
                    if (dist + jitter > 1.0f) continue;

                    if (practiceCuts is null ? land.IsVoxelCleared(vx, vy, vz) : land.HasVoxelEdit(vx, vy, vz)) continue;

                    uint structSlot = built is not null ? built[zBuiltBase + (vy - low) * side + xBuilt] : 0;
                    if (structSlot != 0)
                    {
                        if (ChaosVoxelPalette.Strength(structSlot) > power * (1.28f - dist)) continue;
                        broken?.Clear(vx, vy, vz);
                        edits.Add(new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(vx, vy, vz), 0));
                        recorded.Add((vx, vy, vz, 0));
                        if (firstRemovedSlot == 0) firstRemovedSlot = structSlot;
                        if (vy < lowestClearedY)
                        {
                            lowestClearedY = vy;
                            deepest = ChaosTerrainMaterial.RoadCobble;
                        }
                        continue;
                    }

                    if (broken is not null)
                    {
                        // Broken rock isn't one height for each column: what stands there is what goes.
                        uint slot = broken.At(vx, vy, vz);
                        if (slot is 0 or (uint)ChaosTerrainMaterial.Water || ChaosVoxelPalette.Strength(slot) > power * (1.28f - dist)) continue;
                        broken.Clear(vx, vy, vz);
                        edits.Add(new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(vx, vy, vz), 0));
                        recorded.Add((vx, vy, vz, 0));
                        if (firstRemovedSlot == 0) firstRemovedSlot = slot;
                        if (vy < lowestClearedY) (lowestClearedY, deepest) = (vy, col.MaterialAtY((vy - 0.5) * pitch, pitch));
                        continue;
                    }
                    if (vy > topY) continue;
                    double wy = (vy + 0.5) * pitch;
                    ChaosTerrainMaterial mat = col.MaterialAtY(wy, pitch);
                    if (mat == ChaosTerrainMaterial.Air || mat == ChaosTerrainMaterial.Water) continue;
                    if (ChaosVoxelPalette.Strength(mat) > power * (1.28f - dist)) continue;

                    edits.Add(new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(vx, vy, vz), 0));
                    recorded.Add((vx, vy, vz, 0));
                    if (firstRemovedSlot == 0) firstRemovedSlot = (uint)mat;
                    if (vy < lowestClearedY)
                    {
                        lowestClearedY = vy;
                        deepest = col.MaterialAtY((vy - 0.5) * pitch, pitch);
                    }
                }
            }
        }

        if (firstRemovedSlot != 0) dominantSlot = firstRemovedSlot;
        if (broken is not null && edits.Count > 0)
            foreach ((int hx, int hy, int hz) in broken.Hanging())
            {
                edits.Add(new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(hx, hy, hz), 0));
                recorded.Add((hx, hy, hz, 0));
            }

        int houseCubes = 0;
        uint houseSlot = 0;
        for (int i = 0; practiceCuts is null && i < orderedActiveTowns.Count; i++)
        {
            int c = orderedActiveTowns[i].Damage(localImpact, radiusMetres, power, 0, out uint s);
            if (c != 0)
            {
                houseCubes += c;
                if (houseSlot == 0) houseSlot = s;
            }
        }
        if (houseCubes != 0) dominantSlot = houseSlot;
        if (edits.Count == 0)
        {
            if (houseCubes != 0) onVoxelsEdited?.Invoke();
            return new ChaosBlastResult(true, houseCubes, new Vector3((float)gx, (float)gy, (float)gz), ChaosTerrainMaterial.Air);
        }

        var recordedArray = recorded.ToArray();
        // Record just the new holes. Existing player edits survive a range reset.
        if (practiceCuts is not null)
            foreach (var (x, y, z, _) in recordedArray)
                if (!land.IsVoxelCleared(x, y, z)) practiceCuts.Add((x, y, z));
        near.ApplyAndRecordEdits(recordedArray, edits.ToArray());
        ComputeBounds(recordedArray, out double minX, out double maxX, out double minZ, out double maxZ);
        mid.RebuildResidentInArea(minX, maxX, minZ, maxZ);
        far.RebuildResidentInArea(minX, maxX, minZ, maxZ);
        onVoxelsEdited?.Invoke();

        return new ChaosBlastResult(true, edits.Count + houseCubes, new Vector3((float)gx, (float)gy, (float)gz), deepest);
    }

    private static void ComputeBounds(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits, out double minX, out double maxX, out double minZ, out double maxZ)
    {
        int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
        foreach ((int x, _, int z, _) in edits)
        {
            if (x < x0) x0 = x;
            if (x > x1) x1 = x;
            if (z < z0) z0 = z;
            if (z > z1) z1 = z;
        }
        double p = ChaosVoxelPitch.Medium;
        minX = x0 * p;
        maxX = (x1 + 1) * p;
        minZ = z0 * p;
        maxZ = (z1 + 1) * p;
    }

    private static void ComputeBounds(ReadOnlySpan<(int X, int Y, int Z)> coords, out double minX, out double maxX, out double minZ, out double maxZ)
    {
        int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
        foreach ((int x, _, int z) in coords)
        {
            if (x < x0) x0 = x;
            if (x > x1) x1 = x;
            if (z < z0) z0 = z;
            if (z > z1) z1 = z;
        }
        double p = ChaosVoxelPitch.Medium;
        minX = x0 * p;
        maxX = (x1 + 1) * p;
        minZ = z0 * p;
        maxZ = (z1 + 1) * p;
    }

    internal ChaosCountryReadout Readout(Vector3 localViewer)
    {
        (double wx, double wy, double wz) = WorldFromLocal(localViewer);
        ChaosColumn col = land.ColumnAt(wx, wz);

        ChaosSite nearest = land.Redgate;
        double bestDist = double.PositiveInfinity;
        foreach (ChaosSite site in land.Sites)
        {
            double dx = site.X - wx, dz = site.Z - wz;
            double d = Math.Sqrt(dx * dx + dz * dz);
            if (d < bestDist)
            {
                bestDist = d;
                nearest = site;
            }
        }

        return new ChaosCountryReadout(
            Seed: land.Seed,
            WorldX: wx,
            WorldY: wy,
            WorldZ: wz,
            OriginX: originX,
            OriginZ: originZ,
            OriginRebases: originRebases,
            NearestSiteName: nearest.Name,
            NearestSiteDistance: bestDist,
            CountryDescription: land.CountryAt(wx, wz),
            Column: col,
            Near: near.ReadStats(),
            Mid: mid.ReadStats(),
            Far: far.ReadStats(),
            RecordedEdits: near.RecordedEditCount,
            GrassMode: grassMode,
            TreeMode: treeMode,
            Weather: weather.KindNameAt(wx, wz, clock.Now),
            RainMmPerHour: atmosphere.LastAir.Rain,
            MaxGraphics: atmosphere.MaxGraphics,
            PostEnabled: atmosphere.PostEnabled,
            TreesTilesCommitted: trees?.TilesCommitted ?? 0,
            TreesCommitted: trees?.TreesCommitted ?? 0,
            LastStreamMs: lastStreamMs,
            InitialFillMs: InitialFillMs);
    }

    internal ChaosBuildingShowcase BuildingShowcase => buildingShowcase;

    internal void RebuildRingsAround(double worldX, double worldZ)
    {
        near.RebuildAll(worldX, worldZ);
        mid.RebuildAll(worldX, worldZ);
        far.RebuildAll(worldX, worldZ);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        trees?.Dispose();
        for (int i = 0; i < orderedActiveTowns.Count; i++) orderedActiveTowns[i].Dispose();
        orderedActiveTowns.Clear();
        activeTowns.Clear();
        water.Dispose();
        grass.Dispose();
        buildingShowcase.Dispose();
        Cottage?.Dispose();
        atmosphere.Dispose();
        fire.Dispose();
        far.Dispose();
        mid.Dispose();
        near.Dispose();
        palette.Dispose();
    }

    /// <summary>Scans the generated country for an open sandy/cliff shoreline right next to open sea water, facing out to sea.</summary>
    private static (ChaosSite Site, float YawDegrees) FindScenicCoast(ChaosLand land)
    {
        double bestX = land.Redgate.X, bestZ = land.Redgate.Z, bestElev = land.Redgate.Elevation;
        float bestYaw = 0f;
        double bestScore = double.NegativeInfinity;
        for (int z = -3400; z <= 3400; z += 48)
        for (int x = -3400; x <= 3400; x += 48)
        {
            ChaosColumn c = land.ColumnAt(x, z);
            if (!c.IsDryLand || c.SurfaceY < land.SeaLevel + 1.0 || c.SurfaceY > land.SeaLevel + 9.0) continue;
            // Prefer open beach/headland where the immediate shoreline drops straight into open sea.
            Vector2 seaDir = Vector2.Zero;
            int seaHits = 0;
            ReadOnlySpan<(int dx, int dz)> probes = [(32, 0), (-32, 0), (0, 32), (0, -32), (64, 64), (-64, 64), (64, -64), (-64, -64)];
            foreach ((int dx, int dz) in probes)
            {
                if (land.ColumnAt(x + dx, z + dz).WaterKind == ChaosWaterKind.Sea)
                {
                    seaDir += Vector2.Normalize(new Vector2(dx, dz));
                    seaHits++;
                }
            }
            if (seaHits < 3 || seaDir.LengthSquared() < 0.25f) continue;
            double openBonus = c.TopMaterial == ChaosTerrainMaterial.Sand ? 12.0 : 0.0;
            double score = seaHits * 8.0 + openBonus - Math.Abs(c.SurfaceY - (land.SeaLevel + 3.2));
            if (score > bestScore)
            {
                bestScore = score;
                bestX = x;
                bestZ = z;
                bestElev = ChaosVoxelPitch.Snap(c.SurfaceY, ChaosVoxelPitch.Medium);
                // Yaw 0 looks along -Z, yaw +90 looks along +X.
                bestYaw = MathF.Atan2(seaDir.X, -seaDir.Y) * (180f / MathF.PI);
            }
        }
        return (new ChaosSite("coast", "Coast Headland", ChaosSiteKind.Outpost, 0, bestX, bestZ, bestElev, 1.0), bestYaw);
    }

    private void ApplyOrigin(long targetX, long targetZ, bool countAsRebase)
    {
        if (near.OwnsSession) near.RebaseOrigin(targetX, targetZ, refresh: false);
        mid.RebaseOrigin(targetX, targetZ, refresh: false);
        far.RebaseOrigin(targetX, targetZ, refresh: false);
        Cottage?.RebaseOrigin(targetX, targetZ, refresh: false);
        for (int i = 0; i < orderedActiveTowns.Count; i++) orderedActiveTowns[i].Rebase(targetX, targetZ);
        buildingShowcase.RebaseOrigin(targetX, targetZ, refresh: false);
        RefreshGrassExclusions(targetX, targetZ);
        if (palette.Rock is { } rock)
        {
            rock.Rebase(targetX, targetZ);
            BindTerrain(grassMode == ChaosGrassMode.Painted);
        }
        else engine.VoxelScenePresentation.RefreshScene(near.Presentation);
        originX = targetX;
        originZ = targetZ;
        if (countAsRebase)
        {
            originRebases++;
            fire.OnOriginMoved();
        }
    }

    private void RefreshGrassExclusions(long x, long z)
    {
        var origin = new Vector3(x, 0, z);
        var exclusions = Cottage?.LocalScatterExclusions(x, z) ?? [];
        var porteStrips = townClearings;
        exclusions = [.. exclusions, .. porteStrips.Select(a => new VoxelSceneScatterExclusion(a.Min - origin, a.Max - origin))];
        if (townPlots.Length != 0)
            exclusions = [.. exclusions, .. townPlots.Select(a => new VoxelSceneScatterExclusion(a.Min - origin, a.Max - origin))];
        if (land.Dens.Count > 0)
            exclusions = [.. exclusions, .. land.Dens.All.Select(d => new VoxelSceneScatterExclusion(d.TreeExclusionMin - origin, d.TreeExclusionMax - origin))];
        engine.VoxelScenePresentation.SetScatterExclusions(new(near.Presentation, exclusions));
        engine.VoxelScenePresentation.SetScatterExclusions(new(mid.Presentation, exclusions));
    }

    private void FillAll(double worldX, double worldZ)
    {
        near.Fill(worldX, worldZ);
        mid.SetInnerHoleImmediate(worldX, worldZ, snapMetres: NearChunkMetres);
        mid.Fill(worldX, worldZ);
        far.SetInnerHoleImmediate(worldX, worldZ, snapMetres: 16.0);
        far.Fill(worldX, worldZ);
        water.Follow(worldX, worldZ, fillNow: true);
    }

    private void PrepareTeleport(double worldX, double worldZ)
    {
        _ = near.EvictIfDisjoint(worldX, worldZ);
        bool midEvicted = mid.EvictIfDisjoint(worldX, worldZ);
        bool farEvicted = far.EvictIfDisjoint(worldX, worldZ);

        // Make only the immediate collider circle solid synchronously; outer Ring 0, Mid, Far,
        // and inland water stream progressively on worker threads across subsequent updates.
        near.MakeNow(worldX, worldZ, TeleportNearRadius);
        bool nearChanged = near.Follow(worldX, worldZ);

        if (!midEvicted)
            _ = mid.ClearInnerHoleIfStale(worldX, worldZ, snapMetres: NearChunkMetres, NearCoversMiddle);
        mid.UpdateInnerHole(worldX, worldZ, snapMetres: NearChunkMetres, NearCoversMiddle);
        bool midChanged = mid.Follow(worldX, worldZ);

        if (!farEvicted)
            _ = far.ClearInnerHoleIfStale(worldX, worldZ, snapMetres: 16.0, FarCanClearMiddle);
        far.UpdateInnerHole(worldX, worldZ, snapMetres: 16.0, FarCanClearMiddle);
        bool farChanged = far.Follow(worldX, worldZ);

        if (nearChanged) engine.VoxelScenePresentation.RefreshScene(near.Presentation);
        if (midChanged) engine.VoxelScenePresentation.RefreshScene(mid.Presentation);
        if (farChanged) engine.VoxelScenePresentation.RefreshScene(far.Presentation);
        trees?.SuppressUnsupportedDrawnTiles();
        water.Follow(worldX, worldZ, fillNow: false);

        bool FarCanClearMiddle(double hx, double hz) => NearCoversMiddle(worldX, worldZ) && mid.AreaIsIn(hx, hz, 150.0);
    }

    internal static long QuantizeOrigin(double metres) =>
        (long)Math.Floor(metres / RebaseQuantum) * RebaseQuantum;

    internal static float CellNoise(int x, int y, int z)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u ^ (uint)z * 0xC2B2AE3Du;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return ((h ^ (h >> 15)) & 0xFFFFFFu) / 16777216f;
    }
}
