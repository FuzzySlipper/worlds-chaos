using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Time;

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
internal sealed class ChaosVoxelCountry : ITimeRules, IDisposable
{
    internal const ulong DefaultSeed = 7;
    internal const float DrawDistanceMetres = 1400f;

    /// <summary>Origin rebase step aligned to Ring 2's 64 m chunk width (also exact multiples of Ring 1's 16 m and Ring 0's 4 m).</summary>
    internal const long RebaseQuantum = 64;
    internal const double RebaseThresholdMetres = 192;

    internal static readonly ChaosVoxelRingSpec NearSpec = new(
        Name: "near",
        VoxelSize: ChaosVoxelPitch.Medium, // 0.125 m (12.5 cm) -> 4 m chunks
        RadiusChunks: 10,                  // 40 m radius (80 m x 80 m playable)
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
        InnerSkipMetres: 30f,              // 10 m overlap tucked below Ring 0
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
        InnerSkipMetres: 148f,             // 28 m overlap tucked below Ring 1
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
    private readonly ChaosWeather weather;
    private readonly ChaosAtmosphere atmosphere;
    private readonly ChaosCottage cottage;
    private readonly ChaosSite coastSite;
    private readonly float coastYawDegrees;
    private readonly bool includeTrees;
    private readonly Clock clock;
    private int days;

    private ChaosCubeTrees? trees;
    private ChaosGrassMode grassMode = ChaosGrassMode.None;
    private ChaosTreeMode treeMode = ChaosTreeMode.HybridSprites;
    private long originX;
    private long originZ;
    private int originRebases;
    private double lastStreamMs;
    private bool disposed;

    internal ChaosVoxelCountry(IEngineContext engine, PreparationJobs? jobs, ulong seed = DefaultSeed, bool includeTrees = true, CountrySave? saved = null)
    {
        this.engine = engine;
        this.includeTrees = includeTrees;

        ulong activeSeed = saved?.Seed ?? seed;
        days = saved?.Days ?? 0;
        clock = new Clock(this, [new Every("noon", 24 * 3600, _ => days++, 12 * 3600)], saved?.Clock ?? new ClockState(12 * 3600))
        {
            Pace = ChaosWorld.ClockPace,
        };

        land = ChaosLand.Generate(activeSeed);
        (coastSite, coastYawDegrees) = FindScenicCoast(land);
        palette = new ChaosVoxelPalette(engine);

        near = new ChaosVoxelRing(engine, jobs, land, palette, NearSpec);
        mid = new ChaosVoxelRing(engine, jobs, land, palette, MidSpec);
        far = new ChaosVoxelRing(engine, jobs, land, palette, FarSpec);
        grass = new ChaosGrassSystem(engine, near.Presentation, mid.Presentation);
        weather = new ChaosWeather(engine, land, activeSeed, saved?.Weather);
        atmosphere = new ChaosAtmosphere(engine, near.Session, activeSeed, land.SeaLevel);

        if (saved?.Craters is { Count: > 0 } craters)
            near.ImportChunkEdits(craters);

        long started = Stopwatch.GetTimestamp();
        double startX = saved?.WorldX ?? land.Redgate.X;
        double startZ = saved?.WorldZ ?? land.Redgate.Z;
        double startY = saved?.WorldY ?? land.Redgate.Elevation;
        long startOriginX = QuantizeOrigin(startX);
        long startOriginZ = QuantizeOrigin(startZ);
        cottage = new ChaosCottage(engine, land, startOriginX, startOriginZ);
        ApplyOrigin(startOriginX, startOriginZ, countAsRebase: false);
        FillAll(startX, startZ);

        Vector3 startLocal = LocalFromWorld(startX, startY, startZ);
        if (saved is not null)
        {
            treeMode = saved.TreeMode;
            atmosphere.SetMaxGraphics(saved.MaxGraphics);
            atmosphere.SetPostEnabled(saved.PostEnabled);
            atmosphere.SetProbesEnabled(saved.ProbesEnabled);
            SetGrassMode(saved.GrassMode, startLocal);
        }
        else
        {
            SetGrassMode(ChaosGrassMode.DaggerFlora, startLocal);
        }
        atmosphere.SyncWeather(weather, startLocal, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
        InitialFillMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }

    internal Clock Clock => clock;
    internal int Days => days;

    internal void StepClock(float seconds) => clock.Step(seconds);

    internal void Rest(double worldSeconds)
    {
        clock.Begin("resting", worldSeconds);
        clock.Pass();
    }

    internal CountrySave Save(Vector3 localViewer, float yawDegrees, float pitchDegrees, bool crouched, bool flying, bool inParty)
    {
        (double wx, double wy, double wz) = WorldFromLocal(localViewer);
        return new CountrySave(
            Seed: land.Seed,
            WorldX: wx,
            WorldY: wy,
            WorldZ: wz,
            YawDegrees: yawDegrees,
            PitchDegrees: pitchDegrees,
            Crouched: crouched,
            Flying: flying,
            Clock: clock.Read(),
            Days: days,
            GrassMode: grassMode,
            TreeMode: treeMode,
            Weather: weather.Save(clock.Now),
            MaxGraphics: atmosphere.MaxGraphics,
            PostEnabled: atmosphere.PostEnabled,
            ProbesEnabled: atmosphere.ProbesEnabled,
            InParty: inParty,
            Craters: near.ExportChunkEdits());
    }

    internal ChaosLand Land => land;
    internal ChaosSite CoastSite => coastSite;
    internal float CoastYawDegrees => coastYawDegrees;
    internal ChaosCottage Cottage => cottage;
    internal ChaosSite CottageSite => cottage.Site;
    internal float CottageYawDegrees => cottage.ApproachYawDegrees;
    internal SpatialSession CollisionSession => near.Session;
    internal ChaosVoxelPalette Palette => palette;
    internal ChaosVoxelRing NearRing => near;
    internal ChaosVoxelRing MidRing => mid;
    internal ChaosVoxelRing FarRing => far;
    internal ChaosWeather WeatherSystem => weather;
    internal ChaosAtmosphere Atmosphere => atmosphere;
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

    internal void SetWeather(RustyWorlds.Weather.WeatherKind kind, Vector3 localViewer)
    {
        (double wx, _, double wz) = WorldFromLocal(localViewer);
        weather.Have(kind, wx, wz, clock.Now);
        atmosphere.SyncWeather(weather, localViewer, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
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

    /// <summary>Switches between None, real small-cube Voxels, CubeFlora scatter, and DaggerFlora scatter live.</summary>
    internal void SetGrassMode(ChaosGrassMode next, Vector3 localViewer)
    {
        if (disposed || grassMode == next) return;
        bool wasVoxels = grassMode == ChaosGrassMode.Voxels;
        bool wantVoxels = next == ChaosGrassMode.Voxels;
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
        trees = new ChaosCubeTrees(engine, near.Session, land, palette, camera, viewerX, viewerZ, treeMode, cottage.ExcludesTree);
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
    /// Advances streaming around <paramref name="localViewer"/>, rebasing all three rings if the viewer has walked or
    /// flown beyond <see cref="RebaseThresholdMetres"/> from the current 64 m world origin.
    /// </summary>
    internal bool Step(Vector3 localViewer, Action<Vector3>? onRebase = null, float playSeconds = 0f)
    {
        if (disposed) return false;
        long started = Stopwatch.GetTimestamp();
        double worldX = localViewer.X + originX;
        double worldZ = localViewer.Z + originZ;

        bool rebased = MaybeRebase(worldX, worldZ, onRebase);
        bool needsRefresh = near.Follow(worldX, worldZ);
        needsRefresh |= mid.Follow(worldX, worldZ);
        needsRefresh |= far.Follow(worldX, worldZ);
        if (needsRefresh)
        {
            // A single RefreshScene projects all 4 voxel presentations together in the Engine.
            engine.VoxelScenePresentation.RefreshScene(near.Presentation);
            near.MarkPresented();
            mid.MarkPresented();
            far.MarkPresented();
        }

        if (includeTrees && trees is null) AttachCamera(null, worldX, worldZ);
        trees?.Step();
        atmosphere.SyncWeather(weather, localViewer, originX, originZ, clock.Now, clock.Pace, playSeconds, forceRefresh: rebased);

        lastStreamMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return rebased;
    }

    /// <summary>Teleports immediately to a named settlement site, rebasing origin and synchronously filling all rings.</summary>
    internal Vector3 JumpTo(ChaosSite site, Action<Vector3>? onRebase = null) =>
        JumpToWorld(site.X, site.Z, onRebase);

    /// <summary>Teleports immediately to global (worldX, worldZ), rebasing origin and synchronously filling all rings.</summary>
    internal Vector3 JumpToWorld(double worldX, double worldZ, Action<Vector3>? onRebase = null)
    {
        long targetX = QuantizeOrigin(worldX);
        long targetZ = QuantizeOrigin(worldZ);
        if (targetX != originX || targetZ != originZ)
        {
            long prevX = originX, prevZ = originZ;
            ApplyOrigin(targetX, targetZ, countAsRebase: true);
            onRebase?.Invoke(new Vector3(prevX - targetX, 0f, prevZ - targetZ));
        }

        FillAll(worldX, worldZ);
        trees?.Step();
        double surface = ChaosVoxelPitch.Snap(land.HeightAt(worldX, worldZ), ChaosVoxelPitch.Medium);
        Vector3 local = LocalFromWorld(worldX, surface, worldZ);
        atmosphere.SyncWeather(weather, local, originX, originZ, clock.Now, clock.Pace, 0, forceRefresh: true);
        return local;
    }

    /// <summary>
    /// Casts a ray into Ring 0's 12.5 cm cubes and carves a ragged, strength-weighted crater that exposes
    /// subsurface soil and bedrock strata. Cleared cubes are recorded persistently across chunk evictions.
    /// </summary>
    internal ChaosBlastResult BlastCrater(Vector3 localEye, Vector3 forward, float radiusMetres = 1.6f, float power = 3.2f)
    {
        if (disposed) return default;
        Vector3 dir = Vector3.Normalize(forward);
        SpatialHit hit = engine.Spatial.PickVoxel(new SpatialPickRequest(near.Session, localEye, dir, 80.0));
        if (!hit.Present) return default;

        Vector3 localImpact = hit.Point + dir * (radiusMetres * 0.25f);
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

        for (int vz = cz - reach; vz <= cz + reach; vz++)
        for (int vx = cx - reach; vx <= cx + reach; vx++)
        {
            double wx = (vx + 0.5) * pitch;
            double wz = (vz + 0.5) * pitch;
            ChaosColumn col = land.ColumnAt(wx, wz);
            int topY = ChaosVoxelRing.TopVoxelIndex(col.SurfaceY, pitch);
            int minSafeY = topY - (int)Math.Ceiling((NearSpec.PadUnderMetres - 0.5f) / pitch);
            int yStart = Math.Max(cy - reach, minSafeY);
            int yEnd = Math.Min(cy + reach, topY + 2);
            if (yStart > yEnd) continue;

            for (int vy = yStart; vy <= yEnd; vy++)
            {
                float dist = Vector3.Distance(new Vector3(vx + 0.5f, vy + 0.5f, vz + 0.5f), center) / radiusCubes;
                float jitter = 0.28f * CellNoise(vx, vy, vz);
                if (dist + jitter > 1.0f) continue;

                ChaosTerrainMaterial mat = col.MaterialAtY((vy + 0.5) * pitch, pitch);
                if (mat == ChaosTerrainMaterial.Air || mat == ChaosTerrainMaterial.Water) continue;
                if (ChaosVoxelPalette.Strength(mat) > power * (1.28f - dist)) continue;

                edits.Add(new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(vx, vy, vz), 0));
                recorded.Add((vx, vy, vz, 0));
                if (vy < lowestClearedY)
                {
                    lowestClearedY = vy;
                    deepest = col.MaterialAtY((vy - 0.5) * pitch, pitch);
                }
            }
        }

        if (edits.Count == 0) return new ChaosBlastResult(true, 0, new Vector3((float)gx, (float)gy, (float)gz), ChaosTerrainMaterial.Air);

        engine.Voxel.ApplyEdits(new VoxelEditTransaction(near.Session, edits.ToArray()));
        near.RecordEdits(recorded.ToArray());
        engine.VoxelScenePresentation.RefreshScene(near.Presentation);

        return new ChaosBlastResult(true, edits.Count, new Vector3((float)gx, (float)gy, (float)gz), deepest);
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

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        trees?.Dispose();
        grass.Dispose();
        cottage.Dispose();
        atmosphere.Dispose();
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

    private bool MaybeRebase(double worldX, double worldZ, Action<Vector3>? onRebase)
    {
        if (Math.Abs(worldX - originX) < RebaseThresholdMetres && Math.Abs(worldZ - originZ) < RebaseThresholdMetres)
            return false;

        long targetX = QuantizeOrigin(worldX);
        long targetZ = QuantizeOrigin(worldZ);
        if (targetX == originX && targetZ == originZ) return false;

        long prevX = originX, prevZ = originZ;
        ApplyOrigin(targetX, targetZ, countAsRebase: true);
        onRebase?.Invoke(new Vector3(prevX - targetX, 0f, prevZ - targetZ));
        return true;
    }

    private void ApplyOrigin(long targetX, long targetZ, bool countAsRebase)
    {
        near.RebaseOrigin(targetX, targetZ, refresh: false);
        mid.RebaseOrigin(targetX, targetZ, refresh: false);
        far.RebaseOrigin(targetX, targetZ, refresh: false);
        cottage.RebaseOrigin(targetX, targetZ, refresh: false);
        VoxelSceneScatterExclusion[] exclusions = cottage.LocalScatterExclusions(targetX, targetZ);
        engine.VoxelScenePresentation.SetScatterExclusions(new VoxelSceneScatterExclusionRequest(near.Presentation, exclusions));
        engine.VoxelScenePresentation.SetScatterExclusions(new VoxelSceneScatterExclusionRequest(mid.Presentation, exclusions));
        engine.VoxelScenePresentation.RefreshScene(near.Presentation);
        near.MarkPresented();
        mid.MarkPresented();
        far.MarkPresented();
        originX = targetX;
        originZ = targetZ;
        if (countAsRebase) originRebases++;
    }

    private void FillAll(double worldX, double worldZ)
    {
        near.Fill(worldX, worldZ);
        mid.Fill(worldX, worldZ);
        far.Fill(worldX, worldZ);
    }

    internal static long QuantizeOrigin(double metres) =>
        (long)Math.Floor(metres / RebaseQuantum) * RebaseQuantum;

    private static float CellNoise(int x, int y, int z)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)y * 0x85EBCA77u ^ (uint)z * 0xC2B2AE3Du;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return ((h ^ (h >> 15)) & 0xFFFFFFu) / 16777216f;
    }
}
