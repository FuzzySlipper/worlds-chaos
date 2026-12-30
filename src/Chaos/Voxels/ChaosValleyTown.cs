using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>Snapshot of <see cref="ChaosValleyTown"/> streaming progress and upload timing.</summary>
internal readonly record struct ChaosValleyTownStats(
    string State,
    double DistanceMetres,
    int TotalMeshes,
    int CoarseMeshesReady,
    int FineMeshesReady,
    int PendingDeferredMeshes,
    int ActiveInstances,
    int BuildingCount,
    int BlockCount,
    double LastUploadMs,
    double PeakUploadMs,
    string PeakUploadKey,
    double BackgroundPrepMs);

/// <summary>
/// Non-blocking, distance-tiered runtime loader for a district in the live valley:
/// - Dormant beyond <see cref="CoarseShowRadiusMetres"/> (zero startup cost when spawning far away).
/// - Runs <see cref="PorteTownFactory.Build"/>, fine 6.25 cm voxel grid construction, tight empty-air
///   cropping, and coarse 50 cm LOD downsampling on a background worker thread so approaching along
///   the road never stalls the main thread.
/// - Submits cube meshes via <see cref="CubeMeshRequest.Deferred"/> (throttled against
///   <see cref="IGraphicsService.ReadResourcePreparation"/>) so greedy meshing and GPU upload run
///   on Engine workers rather than blocking gameplay frames. Each building stays on its coarse
///   silhouette until its deferred fine batch completes (<see cref="ResourcePreparationReadout.CompletedBatch"/>),
///   then swaps cleanly without popping invisible.
/// - Supplies rebased <see cref="CharacterObstacle"/> colliders (including the ferry pier at Winter Porte)
///   and automatically suppresses itself whenever a Winter Porte or market study is active.
/// </summary>
internal sealed partial class ChaosValleyTown : IDisposable
{
    private const ulong BaseFactIdBlock = 48_000_000UL;
    private const ulong DistrictFactIdStride = 1_000_000UL;
    private const ulong BaseObstacleIdBlock = 940_000UL;
    private const ulong DistrictObstacleIdStride = 10_000UL;

    /// <summary>Distance from the town bounding box where background prep starts and coarse silhouettes show.</summary>
    internal const double CoarseShowRadiusMetres = 640.0;

    /// <summary>Hysteresis distance beyond which a non-primary skyline releases its GPU meshes and static solids.</summary>
    internal const double UnloadRadiusMetres = 720.0;

    /// <summary>Distance from the town bounding box where fine 6.25 cm deferred mesh submissions begin.</summary>
    internal const double FineUploadRadiusMetres = 280.0;

    /// <summary>Distance from the town bounding box where rendered instances switch from coarse LOD to fine 6.25 cm.</summary>
    internal const double FineDisplayEnterMetres = 175.0;
    internal const double FineDisplayLeaveMetres = 205.0;

    /// <summary>Distance from the town bounding box where live <see cref="CharacterObstacle"/> colliders activate.</summary>
    internal const double ColliderRadiusMetres = 160.0;

    private const double MaxUploadMsPerFrame = 2.5;
    private const int MaxCoarseSubmissionsPerFrame = 2;
    private const int MaxFineSubmissionsPerFrame = 1;
    private const int MaxInFlightDeferredMeshes = 3;

    private sealed record PreparedBlueprint(PorteTownBlueprint Blueprint, CottagePlan ReferenceHome);
    private readonly record struct PreparedMesh(string Key, Vector3 LocalOffset, PorteVoxelGrid Grid, bool SameAsFine);
    private readonly record struct UploadedMesh(Appearance Look, Vector3 LocalOffset, MeshResource Resource);
    private readonly record struct PendingMesh(string Key, UploadedMesh Mesh, ulong Batch, bool SameAsFine);

    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly ChaosLand land;
    private readonly ChaosVoxelPalette terrainPalette;
    private readonly Func<int, Appearance?> resolveStreetOak;
    private readonly ulong staticFactIdBase;
    private readonly ulong treeFactIdBase;
    private readonly ulong motionFactIdBase;
    private readonly ulong houseInstanceBase;
    private readonly ulong fittingFactIdBase;
    private readonly ulong solidAssetIdBase;
    private readonly ulong obstacleIdBase;
    private readonly CancellationTokenSource cancel = new();

    private readonly List<IDisposable> owned = [];
    private readonly Dictionary<string, UploadedMesh> coarseLooks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UploadedMesh> fineLooks = new(StringComparer.Ordinal);
    private readonly HashSet<string> coarseReadyKeys = new(StringComparer.Ordinal);
    private readonly List<PendingMesh> pendingCoarse = [];
    private readonly List<PendingMesh> pendingFine = [];
    private readonly Dictionary<ShiftMesh, Appearance> motionLooks = [];
    private readonly ConcurrentQueue<PreparedMesh> readyCoarse = new();
    private readonly ConcurrentQueue<PreparedMesh> readyFine = new();

    private volatile PreparedBlueprint? readyBlueprint;
    private volatile Exception? prepError;
    private PorteTownBlueprint? blueprint;
    private ChaosCottagePalette? cottagePalette;
    private Task? prepTask;
    private bool prepStarted;
    private CharacterObstacle[] obstacles = [];
    private readonly CharacterObstacle[] landing = new CharacterObstacle[1];
    private AppearanceFact[] combinedFacts = [];
    private long obstacleOriginX = long.MinValue;
    private long obstacleOriginZ = long.MinValue;
    private bool inFineDisplayBand;
    private bool suppressed;
    private double lastDistance = double.PositiveInfinity;
    private double lastUploadMs;
    private double peakUploadMs;
    private string peakUploadKey = "";
    private double backgroundPrepMs;
    private int lastActiveInstances;
    private bool disposed;

    internal ChaosValleyTown(
        IEngineContext engine,
        ChaosLand land,
        ChaosVoxelPalette terrainPalette,
        Func<int, Appearance?> resolveStreetOak,
        SpatialSession session,
        ChaosTownSite site,
        int districtIndex = 0,
        Dictionary<string, PorteHouseState>? sharedHouseStates = null)
    {
        Site = site;
        DistrictIndex = districtIndex;
        this.engine = engine;
        this.session = session;
        this.land = land;
        this.terrainPalette = terrainPalette;
        this.resolveStreetOak = resolveStreetOak;
        houseStates = sharedHouseStates ?? new Dictionary<string, PorteHouseState>(StringComparer.Ordinal);
        ulong block = BaseFactIdBlock + (ulong)Math.Max(0, districtIndex) * DistrictFactIdStride;
        staticFactIdBase = block;
        treeFactIdBase = block + 400_000UL;
        motionFactIdBase = block + 500_000UL;
        houseInstanceBase = block + 600_000UL;
        fittingFactIdBase = block + 700_000UL;
        solidAssetIdBase = block + 900_000UL;
        obstacleIdBase = BaseObstacleIdBlock + (ulong)Math.Max(0, districtIndex) * DistrictObstacleIdStride;
    }

    internal ChaosTownSite Site { get; }
    internal int DistrictIndex { get; }
    internal PorteTownBlueprint? Blueprint => blueprint;
    internal bool IsStarted => prepStarted;
    internal bool IsPrepared => blueprint is not null;
    internal bool IsFineComplete => blueprint is not null && fineLooks.Count >= blueprint.Meshes.Count;
    internal bool IsCoarseReady => blueprint is not null && coarseReadyKeys.Count > 0;
    internal bool Suppressed
    {
        get => suppressed;
        set
        {
            suppressed = value;
            if (value) RemoveHouses();
        }
    }

    /// <summary>When true, omits static scenic <c>heights/gun</c> instances so live working cannons own those mounts.</summary>
    internal bool SuppressStaticGunMeshes { get; set; }

    internal double DistanceToTown(double worldX, double worldZ) => DistanceTo(Site, worldX, worldZ);

    internal static double DistanceTo(ChaosTownSite site, double worldX, double worldZ)
    {
        double x = worldX - site.Origin.X, z = worldZ - site.Origin.Z;
        double dx = x - Math.Clamp(x, -4, site.Width + 4);
        double dz = z - Math.Clamp(z, site.Set == "winter_porte" ? -35 : -4, site.Depth + 6);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>
    /// Advances non-blocking preparation and Engine-deferred GPU uploads around global (<paramref name="worldX"/>, <paramref name="worldZ"/>).
    /// Safe to call every frame with near-zero cost when far away or already settled.
    /// </summary>
    internal void Step(double worldX, double worldZ, long originX, long originZ)
    {
        if (disposed) return;
        double dist = DistanceToTown(worldX, worldZ);
        lastDistance = dist;
        viewer = new((float)worldX, (float)worldZ);

        if (suppressed) return;

        if (dist <= CoarseShowRadiusMetres && !prepStarted)
            StartPreparation();

        AdoptReadyBlueprint(originX, originZ, dist);
        if (blueprint is null) return;

        if (inFineDisplayBand)
        {
            if (dist > FineDisplayLeaveMetres) inFineDisplayBand = false;
        }
        else if (dist <= FineDisplayEnterMetres)
        {
            inFineDisplayBand = true;
        }

        // First promote any Engine-deferred meshes whose preparation batch has now been taken in.
        ResourcePreparationReadout prep = engine.Graphics.ReadResourcePreparation();
        PromoteReadyDeferred(prep.CompletedBatch);

        // Submit new deferred meshes within a tight main-thread budget, throttling against BOTH Engine's
        // renderer-side PendingResources and our own in-flight deferred mesh count so we never spawn
        // dozens of simultaneous rusty-mesh-made worker threads on a single approach frame.
        long uploadStart = Stopwatch.GetTimestamp();
        int submitted = 0;
        string lastKey = "";
        int inFlight = Math.Max((int)prep.PendingResources, pendingCoarse.Count + pendingFine.Count);

        // Use the same upload budget for fresh damage as for an arrival.
        if (inFlight < MaxInFlightDeferredMeshes && RefreshHouse() is { } key)
        {
            submitted++;
            inFlight++;
            lastKey = key;
        }

        while (submitted < MaxCoarseSubmissionsPerFrame
            && (submitted == 0 || Stopwatch.GetElapsedTime(uploadStart).TotalMilliseconds < MaxUploadMsPerFrame)
            && inFlight < MaxInFlightDeferredMeshes
            && readyCoarse.TryDequeue(out PreparedMesh coarse))
        {
            SubmitCoarse(coarse, deferred: true);
            submitted++;
            inFlight++;
            lastKey = coarse.SameAsFine ? coarse.Key : "coarse:" + coarse.Key;
        }

        if (submitted == 0 && dist <= FineUploadRadiusMetres)
        {
            int submittedFine = 0;
            while (submittedFine < MaxFineSubmissionsPerFrame
                && inFlight < MaxInFlightDeferredMeshes
                && readyFine.TryDequeue(out PreparedMesh fine))
            {
                SubmitFine(fine, deferred: true);
                submittedFine++;
                submitted++;
                inFlight++;
                lastKey = fine.Key;
                if (Stopwatch.GetElapsedTime(uploadStart).TotalMilliseconds >= MaxUploadMsPerFrame) break;
            }
        }

        double elapsedMs = Stopwatch.GetElapsedTime(uploadStart).TotalMilliseconds;
        lastUploadMs = elapsedMs;
        if (submitted > 0 && elapsedMs > peakUploadMs)
        {
            peakUploadMs = elapsedMs;
            peakUploadKey = lastKey;
        }

        if (dist <= ColliderRadiusMetres)
            EnsureObstaclesRebased(originX, originZ);
        UpdateHouses(dist);
    }

    /// <summary>
    /// Synchronously finishes background preparation and uploads all remaining meshes (used by headless tests
    /// that need immediate full collision/visual state without waiting for real-time frames).
    /// </summary>
    internal void FillNow(long originX, long originZ)
    {
        if (disposed) return;
        if (!prepStarted) StartPreparation();
        prepTask?.GetAwaiter().GetResult();
        AdoptReadyBlueprint(originX, originZ, dist: 0);
        if (blueprint is null) return;

        // Promote any already-submitted deferred entries and synchronously create the rest.
        PromoteReadyDeferred(ulong.MaxValue);
        while (readyCoarse.TryDequeue(out PreparedMesh coarse)) SubmitCoarse(coarse, deferred: false);
        while (readyFine.TryDequeue(out PreparedMesh fine)) SubmitFine(fine, deferred: false);
        inFineDisplayBand = true;
        EnsureObstaclesRebased(originX, originZ);
        UpdateHouses(0);
    }

    /// <summary>Rebases cached obstacles whenever the shared 64 m world origin moves.</summary>
    internal void Rebase(long originX, long originZ)
    {
        if (disposed || blueprint is null) return;
        if (lastDistance <= ColliderRadiusMetres)
            EnsureObstaclesRebased(originX, originZ);
    }

    /// <summary>Returns active town collision obstacles when the viewer is near this district (otherwise empty).</summary>
    internal ReadOnlySpan<CharacterObstacle> ActiveObstacles(double worldX, double worldZ, long originX, long originZ)
    {
        if (disposed || suppressed) return [];
        double dist = DistanceToTown(worldX, worldZ);
        if (dist > ColliderRadiusMetres) return [];
        AdoptReadyBlueprint(originX, originZ, dist);
        if (blueprint is null)
        {
            // Travel can arrive before the worker. The quay projects over
            // the sea, so there is no terrain to carry a walker here.
            var anchor = Site.Origin - new Vector3(originX, 0, originZ);
            landing[0] = new(obstacleIdBase, new(anchor, Quaternion.Identity, Vector3.One),
                new(0, -4, 0), new(Site.Side * Site.Columns, 0, Site.Side), true, Vector3.Zero, Vector3.Zero);
            return landing;
        }
        EnsureObstaclesRebased(originX, originZ);
        InstallSolidsIfNeeded();
        // Once static solid meshes are resident in the Engine spatial session, they collide directly with
        // the player, WalkGrid, WalkCrowd, shots, and blasts without needing duplicate CharacterObstacles.
        return solidsResident.Count > 0 ? [] : obstacles;
    }

    /// <summary>Appends active district scene appearances (coarse or fine, trees, and animated fittings) onto <paramref name="facts"/>.</summary>
    internal ReadOnlySpan<AppearanceFact> WithFacts(ReadOnlySpan<AppearanceFact> facts, double timeSeconds, long originX, long originZ)
    {
        if (disposed || suppressed || blueprint is null || lastDistance > CoarseShowRadiusMetres)
        {
            SilenceWire();
            wireClosed = null;
            lastActiveInstances = 0;
            return facts;
        }

        PorteTownBlueprint bp = blueprint;
        Vector3 anchor = bp.Origin - new Vector3(originX, 0, originZ);
        if (Site.Set == "utilitarian") Telegraph(bp, timeSeconds, originX, originZ);
        bool preferFine = inFineDisplayBand;

        int maxMotionParts = 0;
        bool showMotions = lastDistance <= 360.0 && bp.Motions.Count > 0;
        if (showMotions) maxMotionParts = bp.Motions.Count * 64;
        int capacity = facts.Length + bp.Instances.Count + bp.StreetTrees.Count + maxMotionParts;
        if (combinedFacts.Length < capacity)
            combinedFacts = new AppearanceFact[Math.Max(capacity, combinedFacts.Length * 2)];

        facts.CopyTo(combinedFacts);
        int count = facts.Length;
        int townShown = 0;

        for (int i = 0; i < bp.Instances.Count; i++)
        {
            PorteInstance inst = bp.Instances[i];
            if (SuppressStaticGunMeshes && inst.MeshKey == "heights/gun") continue;
            if (parts.TryGetValue(inst.PartKey ?? inst.MeshKey, out var part))
            {
                if (part.Gone) continue;
                inst = inst with { PositionFromOrigin = part.Corner, Turn = part.Turn };
            }
            UploadedMesh chosen;
            if (inst.PartKey is string key && facadeLooks.TryGetValue(key, out var edited))
                chosen = edited;
            else if (preferFine && fineLooks.TryGetValue(inst.MeshKey, out UploadedMesh fine))
                chosen = fine;
            else if (inst.ShowInCoarse && coarseLooks.TryGetValue(inst.MeshKey, out UploadedMesh coarse))
                chosen = coarse;
            else if (fineLooks.TryGetValue(inst.MeshKey, out UploadedMesh fallbackFine))
                chosen = fallbackFine;
            else
                continue;

            Vector3 pos = anchor + inst.PositionFromOrigin + Vector3.Transform(chosen.LocalOffset * inst.Scale, inst.Turn);
            EnsureCapacity(count + 1);
            combinedFacts[count++] = new AppearanceFact(
                staticFactIdBase + (ulong)i,
                false,
                0,
                new Transform(pos, inst.Turn, inst.Scale),
                chosen.Look,
                true,
                RenderLayer.Scene);
            townShown++;
        }

        if (lastDistance <= 360.0)
        {
            for (int i = 0; i < bp.StreetTrees.Count; i++)
            {
                PorteStreetTree tree = bp.StreetTrees[i];
                if (resolveStreetOak(tree.Kind) is not { } oak) continue;
                EnsureCapacity(count + 1);
                combinedFacts[count++] = new AppearanceFact(
                    treeFactIdBase + (ulong)i,
                    false,
                    0,
                    new Transform(anchor + tree.PositionFromOrigin, tree.Turn, new Vector3(tree.Scale)),
                    oak,
                    true,
                    RenderLayer.Scene);
                townShown++;
            }
        }

        if (showMotions && cottagePalette is not null)
        {
            ulong motionId = motionFactIdBase;
            for (int i = 0; i < bp.Motions.Count; i++)
            {
                PorteMotionSite site = bp.Motions[i];
                IReadOnlyList<ShiftPart> parts = site.Motion.Pose(timeSeconds);
                for (int j = 0; j < parts.Count; j++)
                {
                    ShiftPart part = parts[j];
                    ulong id = motionId++;
                    if (part.Support is { } cell && !site.Supported(cell)) continue;
                    if (!motionLooks.TryGetValue(part.Mesh, out Appearance? look))
                    {
                        MeshResource mesh = Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
                            new((uint)part.Mesh.Width, (uint)part.Mesh.Height, (uint)part.Mesh.Depth),
                            part.Mesh.PitchCells * ChaosCottage.VoxelSize,
                            default,
                            part.Mesh.Cells,
                            cottagePalette.Bindings)
                        {
                            CornerOcclusion = ChaosCottagePalette.CornerShade,
                            SeeThroughSlots = ChaosCottagePalette.SeeThroughSlots,
                            Relief = true,
                            Deferred = true,
                        }));
                        look = Keep(engine.Graphics.CreateMeshAppearance(mesh));
                        motionLooks[part.Mesh] = look;
                    }
                    Vector3 at = anchor + site.PositionFromOrigin + Vector3.Transform(part.Corner * ChaosCottage.VoxelSize, site.Turn);
                    EnsureCapacity(count + 1);
                    combinedFacts[count++] = new AppearanceFact(
                        id,
                        false,
                        0,
                        new Transform(at, site.Turn * part.Turn, part.Scale),
                        look,
                        true,
                        RenderLayer.Scene);
                    townShown++;
                }
            }
        }

        if (preferFine)
        {
            ulong id = fittingFactIdBase;
            foreach (var house in bp.Houses)
            {
                id += 128;
                if (house.Hall.Gone || !fineLooks.ContainsKey(house.Id)) continue;
                var centre = bp.Origin + house.RoomOrigin;
                if (Vector2.DistanceSquared(viewer, new(centre.X, centre.Z)) > 26 * 26) continue;
                var trim = Fittings(house);
                EnsureCapacity(count + trim.Count);
                for (int i = 0; i < trim.Count; i++)
                {
                    var piece = trim[i];
                    if (piece.Lost(house.Hall.Removed)) continue;
                    var at = anchor + house.RoomOrigin + Vector3.Transform(piece.Offset, house.Hall.Turn);
                    combinedFacts[count++] = new(id + (ulong)i, false, 0, new(at, house.Hall.Turn, Vector3.One),
                        piece.Look, true, RenderLayer.Scene);
                    townShown++;
                }
            }
        }
        lastActiveInstances = townShown;
        return combinedFacts.AsSpan(0, count);

        void EnsureCapacity(int needed)
        {
            if (combinedFacts.Length < needed)
                Array.Resize(ref combinedFacts, Math.Max(needed, combinedFacts.Length * 2));
        }
    }

    internal ChaosValleyTownStats ReadStats()
    {
        int pending = pendingCoarse.Count + pendingFine.Count;
        string state = !prepStarted ? "Dormant"
            : suppressed ? "Suppressed"
            : blueprint is null ? "BuildingBlueprint"
            : IsFineComplete ? (inFineDisplayBand ? "FineReady" : "CoarseHold")
            : fineLooks.Count > 0 || pendingFine.Count > 0 ? "StreamingFine"
            : coarseReadyKeys.Count > 0 ? "Coarse"
            : "Preparing";

        return new ChaosValleyTownStats(
            State: state,
            DistanceMetres: double.IsInfinity(lastDistance) ? -1 : lastDistance,
            TotalMeshes: blueprint?.Meshes.Count ?? 0,
            CoarseMeshesReady: coarseReadyKeys.Count,
            FineMeshesReady: fineLooks.Count,
            PendingDeferredMeshes: pending,
            ActiveInstances: lastActiveInstances,
            BuildingCount: blueprint?.BuildingCount ?? 0,
            BlockCount: blueprint?.BlockCount ?? 0,
            LastUploadMs: lastUploadMs,
            PeakUploadMs: peakUploadMs,
            PeakUploadKey: peakUploadKey,
            BackgroundPrepMs: backgroundPrepMs);
    }

    public void Dispose()
    {
        if (disposed) return;
        SilenceWire();
        RemoveHouses();
        disposed = true;
        cancel.Cancel();
        try { prepTask?.Wait(TimeSpan.FromSeconds(2)); }
        catch { /* cancellation on shutdown */ }
        cancel.Dispose();
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
        owned.Clear();
    }

    private void StartPreparation()
    {
        prepStarted = true;
        ChaosTownSite site = Site;
        ulong seed = land.Seed;
        Dictionary<string, PorteHouseState> savedSnapshot = new(houseStates, StringComparer.Ordinal);
        CancellationToken token = cancel.Token;
        prepTask = Task.Run(() => PrepareOnWorker(site, seed, savedSnapshot, token), token);
    }

    private void AdoptReadyBlueprint(long originX, long originZ, double dist)
    {
        if (prepError is { } err) throw new InvalidOperationException("Town background preparation failed.", err);
        if (blueprint is not null || readyBlueprint is not { } prepared) return;
        PorteTownBlueprint bp = prepared.Blueprint;
        blueprint = bp;
        foreach (var facade in bp.Facades) parts.Add(facade.Key, facade);
        foreach (var house in bp.Houses)
        {
            parts.Add(house.Hall.Key, house.Hall);
            parts.Add(house.Door.Key, house.Door);
            NotifyHouseDamageIfCrossed(house);
        }

        cottagePalette = Keep(new ChaosCottagePalette(
            engine,
            (int)Math.Round(bp.Origin.X * ChaosCottage.PerMetre),
            (int)Math.Round(bp.Origin.Y * ChaosCottage.PerMetre),
            (int)Math.Round(bp.Origin.Z * ChaosCottage.PerMetre),
            prepared.ReferenceHome,
            new CottageComparison(0, 0, bp.PaletteNeighbours), townFittings: true));

        foreach (var house in bp.Houses)
            roomPaint.Add(house.Id, cottagePalette.ForRoom(engine, bp.Origin + house.RoomOrigin, house.Plan, house.Hall.Turn));

        obstacles = new CharacterObstacle[bp.Solids.Count];
        obstacleOriginX = long.MinValue;
        obstacleOriginZ = long.MinValue;
        if (dist <= ColliderRadiusMetres)
            EnsureObstaclesRebased(originX, originZ);
    }

    private void PrepareOnWorker(ChaosTownSite site, ulong seed, IReadOnlyDictionary<string, PorteHouseState> savedSnapshot, CancellationToken token)
    {
        long started = Stopwatch.GetTimestamp();
        try
        {
            if (token.IsCancellationRequested) return;

            ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
            CottageRules cottages = CottageRules.Load(lib.RootDirectory);
            BuildingStyles styles = BuildingStyles.Read(Path.Combine(lib.RootDirectory, BuildingStyles.FileName));
            if (token.IsCancellationRequested) return;

            PorteTownBlueprint bp = PorteTownFactory.Build(site, land.WinterPorte, seed, lib, cottages, styles, savedSnapshot, houseInstanceBase);
            if (token.IsCancellationRequested) return;

            readyBlueprint = new PreparedBlueprint(bp, cottages.Plan(cottages.Reference));

            PorteMeshSource[] ordered = [.. bp.Meshes.OrderByDescending(m => m.Priority)];
            foreach (PorteMeshSource source in ordered)
            {
                if (token.IsCancellationRequested) return;
                PorteVoxelGrid fineRaw = source.BuildFine();
                if (token.IsCancellationRequested) return;
                (PorteVoxelGrid fine, Vector3 fineOff) = TrimGrid(fineRaw);

                bool hasSeparateCoarse = source.BuildCoarse is not null
                    || (source.GenerateCoarseLod && (int)MathF.Round(source.CoarseTargetPitch / fine.Pitch) > 1);

                if (!hasSeparateCoarse)
                {
                    // Single mesh serves both coarse and fine — avoid building/uploading it twice.
                    readyCoarse.Enqueue(new PreparedMesh(source.Key, fineOff, fine, SameAsFine: true));
                    continue;
                }

                PorteVoxelGrid coarseRaw = source.BuildCoarse is { } customCoarse
                    ? customCoarse()
                    : PorteTownFactory.DownsampleGrid(fineRaw, source.CoarseTargetPitch);
                (PorteVoxelGrid coarse, Vector3 coarseOff) = TrimGrid(coarseRaw);
                readyCoarse.Enqueue(new PreparedMesh(source.Key, coarseOff, coarse, SameAsFine: false));
                readyFine.Enqueue(new PreparedMesh(source.Key, fineOff, fine, SameAsFine: false));
            }
            backgroundPrepMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            prepError = ex;
        }
    }

    private static (PorteVoxelGrid Grid, Vector3 Offset) TrimGrid(PorteVoxelGrid g)
    {
        if (g.SizeX <= 1 && g.SizeY <= 1 && g.SizeZ <= 1) return (g, Vector3.Zero);
        int minX = g.SizeX, minY = g.SizeY, minZ = g.SizeZ;
        int maxX = -1, maxY = -1, maxZ = -1;
        uint[] cells = g.Cells;
        int sx = g.SizeX, sy = g.SizeY, sz = g.SizeZ;
        for (int z = 0; z < sz; z++)
        {
            int zOff = z * sy;
            for (int y = 0; y < sy; y++)
            {
                int rowOff = (zOff + y) * sx;
                for (int x = 0; x < sx; x++)
                {
                    if (cells[rowOff + x] == 0) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    if (z < minZ) minZ = z;
                    if (z > maxZ) maxZ = z;
                }
            }
        }
        if (maxX < minX) return (new PorteVoxelGrid(1, 1, 1, g.Pitch, [0], g.Palette, g.Relief), Vector3.Zero);
        if (minX == 0 && minY == 0 && minZ == 0 && maxX == sx - 1 && maxY == sy - 1 && maxZ == sz - 1)
            return (g, Vector3.Zero);

        int nx = maxX - minX + 1;
        int ny = maxY - minY + 1;
        int nz = maxZ - minZ + 1;
        uint[] dst = new uint[nx * ny * nz];
        for (int z = 0; z < nz; z++)
        {
            int srcZ = (minZ + z) * sy;
            int dstZ = z * ny;
            for (int y = 0; y < ny; y++)
            {
                int srcRow = (srcZ + minY + y) * sx + minX;
                int dstRow = (dstZ + y) * nx;
                Array.Copy(cells, srcRow, dst, dstRow, nx);
            }
        }
        return (new PorteVoxelGrid(nx, ny, nz, g.Pitch, dst, g.Palette, g.Relief),
            new Vector3(minX * g.Pitch, minY * g.Pitch, minZ * g.Pitch));
    }

    private void PromoteReadyDeferred(ulong completedBatch)
    {
        for (int i = pendingCoarse.Count - 1; i >= 0; i--)
        {
            PendingMesh item = pendingCoarse[i];
            if (item.Batch > completedBatch) continue;
            coarseReadyKeys.Add(item.Key);
            if (item.SameAsFine) fineLooks[item.Key] = item.Mesh;
            pendingCoarse.RemoveAt(i);
        }

        for (int i = pendingFine.Count - 1; i >= 0; i--)
        {
            PendingMesh item = pendingFine[i];
            if (item.Batch > completedBatch) continue;
            AcceptFine(item);
            pendingFine.RemoveAt(i);
        }
    }

    private void SubmitCoarse(in PreparedMesh item, bool deferred)
    {
        if (coarseLooks.ContainsKey(item.Key) || cottagePalette is null) return;
        UploadedMesh uploaded = Upload(item.Key, item.Grid, item.LocalOffset, deferred);
        coarseLooks[item.Key] = uploaded;
        if (!deferred)
        {
            coarseReadyKeys.Add(item.Key);
            if (item.SameAsFine) fineLooks[item.Key] = uploaded;
            return;
        }
        ResourcePreparationReadout prep = engine.Graphics.ReadResourcePreparation();
        if (prep.LastBatch == 0 || prep.CompletedBatch >= prep.LastBatch)
        {
            coarseReadyKeys.Add(item.Key);
            if (item.SameAsFine) fineLooks[item.Key] = uploaded;
        }
        else
        {
            pendingCoarse.Add(new PendingMesh(item.Key, uploaded, prep.LastBatch, item.SameAsFine));
        }
    }

    private void SubmitFine(in PreparedMesh item, bool deferred)
    {
        if (fineLooks.ContainsKey(item.Key) || cottagePalette is null) return;
        UploadedMesh uploaded = Upload(item.Key, item.Grid, item.LocalOffset, deferred);
        if (!deferred)
        {
            fineLooks[item.Key] = uploaded;
            return;
        }
        ResourcePreparationReadout prep = engine.Graphics.ReadResourcePreparation();
        if (prep.LastBatch == 0 || prep.CompletedBatch >= prep.LastBatch)
            fineLooks[item.Key] = uploaded;
        else
            pendingFine.Add(new PendingMesh(item.Key, uploaded, prep.LastBatch, SameAsFine: false));
    }

    private UploadedMesh Upload(string key, PorteVoxelGrid grid, Vector3 offset, bool deferred)
    {
        VoxelSceneMaterialBinding[] bindings = grid.Palette == PortePaletteKind.Terrain
            ? terrainPalette.Bindings
            : roomPaint.GetValueOrDefault(key) ?? cottagePalette!.Bindings;
        MeshResource mesh = Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
            new((uint)grid.SizeX, (uint)grid.SizeY, (uint)grid.SizeZ),
            grid.Pitch,
            default,
            grid.Cells,
            bindings)
        {
            CornerOcclusion = ChaosCottagePalette.CornerShade,
            SeeThroughSlots = grid.Palette == PortePaletteKind.Cottage ? ChaosCottagePalette.SeeThroughSlots : default,
            Relief = grid.Relief,
            Deferred = deferred,
        }));
        return new(Keep(engine.Graphics.CreateMeshAppearance(mesh)), offset, mesh);
    }

    private void EnsureObstaclesRebased(long originX, long originZ)
    {
        if (blueprint is null || (obstacleOriginX == originX && obstacleOriginZ == originZ)) return;
        obstacleOriginX = originX;
        obstacleOriginZ = originZ;
        Vector3 anchor = blueprint.Origin - new Vector3(originX, 0, originZ);
        for (int i = 0; i < blueprint.Solids.Count; i++)
        {
            PorteSolid s = blueprint.Solids[i];
            obstacles[i] = new CharacterObstacle(
                obstacleIdBase + (ulong)i,
                new Transform(anchor, Quaternion.Identity, Vector3.One),
                s.Low,
                s.High,
                true,
                Vector3.Zero,
                Vector3.Zero);
        }
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        owned.Add(item);
        return item;
    }
}
