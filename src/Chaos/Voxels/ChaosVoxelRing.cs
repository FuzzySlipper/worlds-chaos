using Rusty.Engine;
using Chaos.Land;

namespace Chaos.Voxels;

/// <summary>Static configuration for one concentric small-cube terrain streaming ring.</summary>
internal sealed record ChaosVoxelRingSpec(
    string Name,
    float VoxelSize,
    int RadiusChunks,
    float InnerSkipMetres,
    float YBiasMetres,
    bool Collides,
    float PadUnderMetres,
    int OperationsPerUpdate,
    int JobsAtOnce,
    int ColumnsPerJob,
    int SampleStride = 1);

/// <summary>Snapshot of one streaming ring's residency and voxel stats.</summary>
internal readonly record struct ChaosVoxelRingStats(
    string Name,
    float VoxelSize,
    int ResidentColumns,
    int ResidentChunks,
    ulong EngineChunks,
    ulong SolidVoxels,
    long AdmittedChunks,
    long EvictedChunks,
    bool Settled);

/// <summary>
/// Streams a concentric small-cube <see cref="SpatialSession"/> around the viewer from <see cref="ChaosLand"/>.
/// Workers sample pure C# terrain columns concurrently via <see cref="PreparationJobs"/>; the update thread applies
/// bounded deferred residency transactions and refreshes the <see cref="VoxelScenePresentation"/>.
/// Optionally records persistent voxel edits (craters, trenches) so player changes survive chunk eviction and return.
/// </summary>
internal sealed class ChaosVoxelRing : IDisposable
{
    internal const int ChunkEdge = 32;
    internal const int ChunkVolume = ChunkEdge * ChunkEdge * ChunkEdge;
    private const int SlackChunks = 1;

    private readonly record struct ColumnKey(int X, int Z);
    private sealed record PreparedColumn(ColumnKey At, int LowChunkY, int HighChunkY, uint[] Materials);

    private readonly IEngineContext engine;
    private readonly PreparationJobs? jobs;
    private readonly ChaosLand land;
    private readonly ChaosVoxelRingSpec spec;
    private readonly SpatialSession session;
    private readonly VoxelScenePresentation presentation;
    private readonly List<ColumnKey> spiralOrder;
    private readonly double chunkMetres;

    private readonly Dictionary<ColumnKey, (int Low, int High)> resident = [];
    private readonly HashSet<ColumnKey> asked = [];
    private readonly List<PreparationJob<PreparedColumn[]>> running = [];
    private readonly List<PreparedColumn> ready = [];

    // Persistent cell overrides for Ring 0 (world voxel coords -> slot, 0 = air).
    // Guarded by editLock so background workers can read safely while the main thread records blasts.
    private readonly object editLock = new();
    private readonly Dictionary<(int X, int Y, int Z), Dictionary<(int X, int Y, int Z), ushort>> chunkEdits = [];
    private readonly Dictionary<ColumnKey, (int MinY, int MaxY)> columnEditYBounds = [];

    private ColumnKey centre;
    private bool disposed;

    internal ChaosVoxelRing(IEngineContext engine, PreparationJobs? jobs, ChaosLand land, ChaosVoxelPalette palette, ChaosVoxelRingSpec spec)
    {
        this.engine = engine;
        this.jobs = jobs;
        this.land = land;
        this.spec = spec;
        chunkMetres = ChunkEdge * (double)spec.VoxelSize;

        session = engine.Spatial.CreateSession(new SpatialSessionConfig(spec.VoxelSize, ChunkEdge, VoxelSurfaceMode.GreedyCubes));
        ChaosVoxelPalette.ConfigureSession(engine, session, spec.Collides);
        presentation = engine.VoxelScenePresentation.ProjectScene(new(session, palette.Bindings));
        spiralOrder = BuildSpiralOrder(spec.RadiusChunks);
    }

    internal SpatialSession Session => session;
    internal VoxelScenePresentation Presentation => presentation;
    internal ChaosVoxelRingSpec Spec => spec;
    internal long AdmittedChunks { get; private set; }
    internal long EvictedChunks { get; private set; }
    internal int ResidentColumns => resident.Count;
    internal int ResidentChunks => resident.Values.Sum(range => range.High - range.Low + 1);

    internal bool Settled
    {
        get
        {
            foreach (ColumnKey offset in spiralOrder)
            {
                ColumnKey key = new(centre.X + offset.X, centre.Z + offset.Z);
                if (IsInsideInnerSkip(key, centre)) continue;
                if (!resident.ContainsKey(key)) return false;
            }
            return true;
        }
    }

    /// <summary>Synchronously fills every column in the ring around global world (x, z) and evicts anything out of range.</summary>
    internal void Fill(double worldX, double worldZ)
    {
        centre = ColumnAt(worldX, worldZ);
        DropPending();

        List<ColumnKey> missing = [];
        foreach (ColumnKey offset in spiralOrder)
        {
            ColumnKey key = new(centre.X + offset.X, centre.Z + offset.Z);
            if (IsInsideInnerSkip(key, centre) || resident.ContainsKey(key)) continue;
            missing.Add(key);
        }

        PreparedColumn[] prepared = new PreparedColumn[missing.Count];
        Parallel.For(0, missing.Count, i => prepared[i] = PrepareColumn(missing[i]));

        List<ColumnKey> evict = [];
        foreach (ColumnKey existing in resident.Keys)
        {
            if (!WithinRadius(existing, spec.RadiusChunks + SlackChunks) || IsInsideInnerSkip(existing, centre))
                evict.Add(existing);
        }

        ApplyBatched(prepared, evict, deferred: false);
        engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Streams one frame's bounded share of columns around global world (x, z).</summary>
    internal void Follow(double worldX, double worldZ)
    {
        centre = ColumnAt(worldX, worldZ);

        // Harvest completed worker batches.
        for (int i = running.Count - 1; i >= 0; i--)
        {
            if (!running[i].TryTake(out PreparedColumn[]? done)) continue;
            ready.AddRange(done);
            running[i].Dispose();
            running.RemoveAt(i);
        }

        ScheduleWorkers();

        // Drop stale prepared columns that fell outside the ring or into the inner skip hole while in flight.
        for (int i = ready.Count - 1; i >= 0; i--)
        {
            ColumnKey key = ready[i].At;
            if (!WithinRadius(key, spec.RadiusChunks) || IsInsideInnerSkip(key, centre))
            {
                asked.Remove(key);
                ready.RemoveAt(i);
            }
        }

        ready.Sort((a, b) => DistanceSq(a.At).CompareTo(DistanceSq(b.At)));

        int budget = spec.OperationsPerUpdate;
        int take = 0;
        while (take < ready.Count && budget > 0)
        {
            budget -= ready[take].HighChunkY - ready[take].LowChunkY + 1;
            take++;
        }

        List<ColumnKey> evict = [];
        foreach ((ColumnKey key, (int low, int high)) in resident)
        {
            if (budget <= 0) break;
            if (WithinRadius(key, spec.RadiusChunks + SlackChunks) && !IsInsideInnerSkip(key, centre)) continue;
            evict.Add(key);
            budget -= high - low + 1;
        }

        if (take > 0 || evict.Count > 0)
        {
            List<PreparedColumn> arriving = ready.GetRange(0, take);
            ready.RemoveRange(0, take);
            Apply(arriving, evict, deferred: true);
        }

        engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Rebases this ring's <see cref="SpatialSession"/> to whole-metre world origin (originX, 0, originZ).</summary>
    internal void RebaseOrigin(long originX, long originZ)
    {
        using WorldOriginPrepared prepared = engine.WorldOrigin.Prepare(
            new WorldOriginPrepareRequest(session, originX, 0, originZ, ReadOnlyMemory<WorldOriginEntityRow>.Empty));
        engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prepared));
        engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Records persistent edits (global voxel coordinates) so evicted chunks restore them upon return.</summary>
    internal void RecordEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (edits.IsEmpty) return;
        lock (editLock)
        {
            foreach ((int vx, int vy, int vz, ushort slot) in edits)
            {
                int cx = FloorDiv(vx, ChunkEdge);
                int cy = FloorDiv(vy, ChunkEdge);
                int cz = FloorDiv(vz, ChunkEdge);
                (int X, int Y, int Z) chunkKey = (cx, cy, cz);
                if (!chunkEdits.TryGetValue(chunkKey, out Dictionary<(int, int, int), ushort>? cells))
                    chunkEdits[chunkKey] = cells = [];
                cells[(vx - cx * ChunkEdge, vy - cy * ChunkEdge, vz - cz * ChunkEdge)] = slot;

                ColumnKey col = new(cx, cz);
                if (columnEditYBounds.TryGetValue(col, out (int MinY, int MaxY) bounds))
                    columnEditYBounds[col] = (Math.Min(bounds.MinY, cy), Math.Max(bounds.MaxY, cy));
                else
                    columnEditYBounds[col] = (cy, cy);
            }
        }
    }

    internal int RecordedEditCount
    {
        get
        {
            lock (editLock)
            {
                int total = 0;
                foreach (Dictionary<(int, int, int), ushort> dict in chunkEdits.Values) total += dict.Count;
                return total;
            }
        }
    }

    internal ChaosVoxelRingStats ReadStats()
    {
        VoxelSceneReadout scene = engine.Voxel.ReadScene(new VoxelSceneReadRequest(session));
        return new ChaosVoxelRingStats(
            spec.Name,
            spec.VoxelSize,
            ResidentColumns,
            ResidentChunks,
            scene.ResidentChunkCount,
            scene.SolidVoxelCount,
            AdmittedChunks,
            EvictedChunks,
            Settled);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        DropPending();
        presentation.Dispose();
        session.Dispose();
    }

    private void ScheduleWorkers()
    {
        if (jobs is null)
        {
            // Headless / synchronous fallback when no PreparationJobs runner is supplied.
            int added = 0;
            foreach (ColumnKey offset in spiralOrder)
            {
                if (added >= spec.ColumnsPerJob) break;
                ColumnKey key = new(centre.X + offset.X, centre.Z + offset.Z);
                if (IsInsideInnerSkip(key, centre) || resident.ContainsKey(key) || !asked.Add(key)) continue;
                ready.Add(PrepareColumn(key));
                added++;
            }
            return;
        }

        List<ColumnKey> batch = [];
        foreach (ColumnKey offset in spiralOrder)
        {
            if (running.Count >= spec.JobsAtOnce) return;
            ColumnKey key = new(centre.X + offset.X, centre.Z + offset.Z);
            if (IsInsideInnerSkip(key, centre) || resident.ContainsKey(key) || !asked.Add(key)) continue;
            batch.Add(key);
            if (batch.Count == spec.ColumnsPerJob) Send();
        }
        if (batch.Count > 0) Send();

        void Send()
        {
            ColumnKey[] slice = [.. batch];
            running.Add(jobs.Run(_ => Array.ConvertAll(slice, PrepareColumn)));
            batch.Clear();
        }
    }

    private void DropPending()
    {
        foreach (PreparationJob<PreparedColumn[]> job in running) job.Dispose();
        running.Clear();
        ready.Clear();
        asked.Clear();
    }

    private void ApplyBatched(PreparedColumn[] arriving, List<ColumnKey> evict, bool deferred)
    {
        const int maxChunksPerTx = 192;
        if (evict.Count > 0) Apply([], evict, deferred);

        List<PreparedColumn> batch = [];
        int chunksInBatch = 0;
        foreach (PreparedColumn col in arriving)
        {
            int count = col.HighChunkY - col.LowChunkY + 1;
            if (batch.Count > 0 && chunksInBatch + count > maxChunksPerTx)
            {
                Apply(batch, [], deferred);
                batch.Clear();
                chunksInBatch = 0;
            }
            batch.Add(col);
            chunksInBatch += count;
        }
        if (batch.Count > 0) Apply(batch, [], deferred);
    }

    private void Apply(List<PreparedColumn> arriving, List<ColumnKey> evict, bool deferred)
    {
        int totalMaterials = 0;
        foreach (PreparedColumn col in arriving) totalMaterials += col.Materials.Length;

        uint[] materials = totalMaterials > 0 ? new uint[totalMaterials] : [];
        List<VoxelResidencyOperation> ops = new(arriving.Count * 2 + evict.Count * 2);

        int next = 0;
        foreach (PreparedColumn col in arriving)
        {
            col.Materials.CopyTo(materials, next);
            for (int cy = col.LowChunkY; cy <= col.HighChunkY; cy++, next += ChunkVolume)
            {
                ops.Add(new VoxelResidencyOperation(
                    VoxelResidencyOperationKind.Admit,
                    new VoxelChunkIdentity(col.At.X, cy, col.At.Z),
                    (uint)next,
                    ChunkVolume));
            }
            resident[col.At] = (col.LowChunkY, col.HighChunkY);
            asked.Remove(col.At);
            AdmittedChunks += col.HighChunkY - col.LowChunkY + 1;
        }

        foreach (ColumnKey col in evict)
        {
            if (!resident.Remove(col, out (int low, int high) range)) continue;
            for (int cy = range.low; cy <= range.high; cy++)
            {
                ops.Add(new VoxelResidencyOperation(
                    VoxelResidencyOperationKind.Evict,
                    new VoxelChunkIdentity(col.X, cy, col.Z),
                    0,
                    0));
            }
            EvictedChunks += range.high - range.low + 1;
        }

        if (ops.Count == 0) return;

        engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(
            ReadOnlyMemory<uint>.Empty,
            session,
            ops.ToArray(),
            materials,
            ReadOnlyMemory<float>.Empty,
            deferred));
    }

    private PreparedColumn PrepareColumn(ColumnKey col)
    {
        float voxelSize = spec.VoxelSize;
        int stride = Math.Max(1, spec.SampleStride);
        int sampleCount = ChunkEdge / stride;
        double sampleStep = voxelSize * stride;
        double originX = (col.X * ChunkEdge + stride * 0.5) * voxelSize;
        double originZ = (col.Z * ChunkEdge + stride * 0.5) * voxelSize;

        ChaosColumn[] sampled = new ChaosColumn[sampleCount * sampleCount];
        land.SampleChunkColumns(originX, originZ, sampleStep, sampleCount, sampled, out double minHaloY);

        int[] topVoxels = new int[ChunkEdge * ChunkEdge];
        int[] waterVoxels = new int[ChunkEdge * ChunkEdge];
        byte[] topMat = new byte[ChunkEdge * ChunkEdge];
        byte[] subMat = new byte[ChunkEdge * ChunkEdge];
        byte[] bedMat = new byte[ChunkEdge * ChunkEdge];
        int[] crustVoxels = new int[ChunkEdge * ChunkEdge];
        int[] soilVoxels = new int[ChunkEdge * ChunkEdge];

        int minSurfaceVoxel = int.MaxValue;
        int maxTopVoxel = int.MinValue;
        int minHaloVoxel = TopVoxelIndex(minHaloY + spec.YBiasMetres, voxelSize);

        for (int lz = 0; lz < ChunkEdge; lz++)
        {
            int sz = Math.Min(sampleCount - 1, lz / stride);
            int sz1 = Math.Min(sampleCount - 1, sz + 1);
            double fz = stride > 1 ? (lz - sz * stride) / (double)stride : 0;

            int row = lz * ChunkEdge;
            for (int lx = 0; lx < ChunkEdge; lx++)
            {
                int sx = Math.Min(sampleCount - 1, lx / stride);
                int sx1 = Math.Min(sampleCount - 1, sx + 1);
                double fx = stride > 1 ? (lx - sx * stride) / (double)stride : 0;

                ref readonly ChaosColumn c00 = ref sampled[sz * sampleCount + sx];
                double surfaceY;
                if (stride == 1 || (c00.IsOnSitePad && !c00.IsOnRoad))
                {
                    surfaceY = c00.SurfaceY;
                }
                else
                {
                    double h00 = c00.SurfaceY;
                    double h10 = sampled[sz * sampleCount + sx1].SurfaceY;
                    double h01 = sampled[sz1 * sampleCount + sx].SurfaceY;
                    double h11 = sampled[sz1 * sampleCount + sx1].SurfaceY;
                    double hx0 = h00 + (h10 - h00) * fx;
                    double hx1 = h01 + (h11 - h01) * fx;
                    surfaceY = hx0 + (hx1 - hx0) * fz;
                }

                int topY = TopVoxelIndex(surfaceY + spec.YBiasMetres, voxelSize);
                int waterY = c00.IsUnderWater ? TopVoxelIndex(c00.WaterY + spec.YBiasMetres, voxelSize) : int.MinValue;

                int idx = row + lx;
                topVoxels[idx] = topY;
                waterVoxels[idx] = waterY;
                topMat[idx] = (byte)c00.TopMaterial;
                subMat[idx] = (byte)c00.SubsurfaceMaterial;
                bedMat[idx] = (byte)c00.BedrockMaterial;
                crustVoxels[idx] = Math.Max(1, (int)Math.Ceiling(Math.Max(voxelSize, 0.25) / voxelSize));
                soilVoxels[idx] = Math.Max(crustVoxels[idx], (int)Math.Ceiling(c00.SoilDepth / voxelSize));

                if (topY < minSurfaceVoxel) minSurfaceVoxel = topY;
                int highest = waterY > topY ? waterY : topY;
                if (highest > maxTopVoxel) maxTopVoxel = highest;
            }
        }

        int padUnder = Math.Max(2, (int)Math.Ceiling(spec.PadUnderMetres / voxelSize));
        int floorVoxel = Math.Min(minSurfaceVoxel - padUnder, minHaloVoxel - 2);
        int lowChunkY = FloorDiv(floorVoxel, ChunkEdge);
        int highChunkY = FloorDiv(maxTopVoxel, ChunkEdge);

        // Expand vertical range if any persistent edits exist in this column.
        lock (editLock)
        {
            if (columnEditYBounds.TryGetValue(col, out (int minY, int maxY) bounds))
            {
                lowChunkY = Math.Min(lowChunkY, bounds.minY);
                highChunkY = Math.Max(highChunkY, bounds.maxY);
            }
        }

        int chunkCount = highChunkY - lowChunkY + 1;
        uint[] materials = new uint[chunkCount * ChunkVolume];

        for (int cy = lowChunkY; cy <= highChunkY; cy++)
        {
            int chunkOffset = (cy - lowChunkY) * ChunkVolume;
            int chunkBaseY = cy * ChunkEdge;
            int chunkTopY = chunkBaseY + ChunkEdge - 1;

            for (int lz = 0; lz < ChunkEdge; lz++)
            {
                int row = lz * ChunkEdge;
                int zBase = chunkOffset + lz * ChunkEdge * ChunkEdge;
                for (int lx = 0; lx < ChunkEdge; lx++)
                {
                    int idx = row + lx;
                    int topY = topVoxels[idx];
                    int waterY = waterVoxels[idx];
                    int highest = waterY > topY ? waterY : topY;
                    if (highest < chunkBaseY) continue;

                    int yMin = Math.Max(chunkBaseY, floorVoxel);
                    int yMax = Math.Min(chunkTopY, highest);
                    int crust = crustVoxels[idx];
                    int soil = soilVoxels[idx];
                    uint tMat = topMat[idx];
                    uint sMat = subMat[idx];
                    uint bMat = bedMat[idx];

                    for (int vy = yMin; vy <= yMax; vy++)
                    {
                        uint mat;
                        if (vy > topY)
                        {
                            mat = (uint)ChaosTerrainMaterial.Water;
                        }
                        else
                        {
                            int depth = topY - vy;
                            mat = depth < crust ? tMat : depth < soil ? sMat : bMat;
                        }
                        int ly = vy - chunkBaseY;
                        materials[zBase + ly * ChunkEdge + lx] = mat;
                    }
                }
            }

            // Replay any persistent player edits in this chunk.
            lock (editLock)
            {
                if (chunkEdits.TryGetValue((col.X, cy, col.Z), out Dictionary<(int X, int Y, int Z), ushort>? edits))
                {
                    foreach (((int ex, int ey, int ez), ushort slot) in edits)
                        materials[chunkOffset + (ez * ChunkEdge + ey) * ChunkEdge + ex] = slot;
                }
            }
        }

        return new PreparedColumn(col, lowChunkY, highChunkY, materials);
    }

    /// <summary>
    /// Returns the highest solid voxel index <c>vy</c> such that the top face <c>(vy + 1) * voxelSize</c>
    /// equals <see cref="ChaosVoxelPitch.Snap(double, float)"/> of <paramref name="elevationMetres"/>.
    /// </summary>
    internal static int TopVoxelIndex(double elevationMetres, float voxelSize) =>
        ChaosVoxelPitch.ToVoxelY(elevationMetres, voxelSize) - 1;

    internal static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (value - divisor + 1) / divisor;

    private ColumnKey ColumnAt(double worldX, double worldZ) =>
        new((int)Math.Floor(worldX / chunkMetres), (int)Math.Floor(worldZ / chunkMetres));

    private int DistanceSq(ColumnKey col)
    {
        int dx = col.X - centre.X, dz = col.Z - centre.Z;
        return dx * dx + dz * dz;
    }

    private bool WithinRadius(ColumnKey col, int radius) => DistanceSq(col) <= radius * radius;

    private bool IsInsideInnerSkip(ColumnKey col, ColumnKey around)
    {
        if (spec.InnerSkipMetres <= 0) return false;
        // Skip only if the entire chunk (all 4 corners) lies inside InnerSkipMetres of the viewer's centre chunk.
        double centreX = (around.X + 0.5) * chunkMetres;
        double centreZ = (around.Z + 0.5) * chunkMetres;
        double minX = col.X * chunkMetres, maxX = minX + chunkMetres;
        double minZ = col.Z * chunkMetres, maxZ = minZ + chunkMetres;
        double farX = Math.Max(Math.Abs(minX - centreX), Math.Abs(maxX - centreX));
        double farZ = Math.Max(Math.Abs(minZ - centreZ), Math.Abs(maxZ - centreZ));
        return farX * farX + farZ * farZ < (double)spec.InnerSkipMetres * spec.InnerSkipMetres;
    }

    private static List<ColumnKey> BuildSpiralOrder(int radius)
    {
        List<ColumnKey> list = [];
        int rSq = radius * radius;
        for (int z = -radius; z <= radius; z++)
        for (int x = -radius; x <= radius; x++)
            if (x * x + z * z <= rSq) list.Add(new ColumnKey(x, z));
        list.Sort((a, b) => (a.X * a.X + a.Z * a.Z).CompareTo(b.X * b.X + b.Z * b.Z));
        return list;
    }
}
