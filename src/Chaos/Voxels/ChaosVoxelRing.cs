using System.Buffers.Binary;
using Chaos.Land;
using Chaos.Saving;
using Rusty.Engine;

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
    private readonly Dictionary<(int X, int Y, int Z), byte[]> packedChunkCache = [];
    private readonly Dictionary<ColumnKey, (int MinY, int MaxY)> columnEditYBounds = [];

    private ColumnKey centre;
    private ulong lastPresentedMeshRevision;
    private int deferredWatchUpdates;
    private volatile bool voxelGrassEnabled;
    private bool disposed;

    internal bool VoxelGrassEnabled => voxelGrassEnabled;

    /// <summary>Toggles real small-cube grass blades in this ring and synchronously rebuilds all resident chunks.</summary>
    internal void SetVoxelGrass(bool enabled, double worldX, double worldZ)
    {
        if (voxelGrassEnabled == enabled) return;
        voxelGrassEnabled = enabled;
        RebuildAll(worldX, worldZ);
    }

    /// <summary>Evicts all resident chunks and synchronously refills around (worldX, worldZ).</summary>
    internal void RebuildAll(double worldX, double worldZ)
    {
        DropPending();
        List<ColumnKey> existing = [.. resident.Keys];
        if (existing.Count > 0) Apply([], existing, deferred: false);
        Fill(worldX, worldZ);
    }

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
        MarkPresented();
    }

    /// <summary>
    /// Streams one frame's bounded share of columns around global world (x, z).
    /// Returns <see langword="true"/> only when chunks were admitted/evicted or an asynchronous
    /// deferred mesh batch finished installing (so the caller can issue a single shared <c>RefreshScene</c>).
    /// </summary>
    internal bool Follow(double worldX, double worldZ)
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
            deferredWatchUpdates = 45;
            return true;
        }

        if (deferredWatchUpdates > 0)
        {
            ulong meshRev = engine.Voxel.ReadScene(new VoxelSceneReadRequest(session)).MeshRevision;
            if (meshRev != lastPresentedMeshRevision)
            {
                lastPresentedMeshRevision = meshRev;
                deferredWatchUpdates = 20;
                return true;
            }
            deferredWatchUpdates--;
        }

        return false;
    }

    /// <summary>Records that the current scene mesh revision has been projected to the renderer.</summary>
    internal void MarkPresented()
    {
        lastPresentedMeshRevision = engine.Voxel.ReadScene(new VoxelSceneReadRequest(session)).MeshRevision;
    }

    /// <summary>Rebases this ring's <see cref="SpatialSession"/> to whole-metre world origin (originX, 0, originZ).</summary>
    internal void RebaseOrigin(long originX, long originZ, bool refresh = true)
    {
        using WorldOriginPrepared prepared = engine.WorldOrigin.Prepare(
            new WorldOriginPrepareRequest(session, originX, 0, originZ, ReadOnlyMemory<WorldOriginEntityRow>.Empty));
        engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prepared));
        if (refresh)
        {
            engine.VoxelScenePresentation.RefreshScene(presentation);
            MarkPresented();
        }
    }

    /// <summary>Records persistent edits (global voxel coordinates) so evicted chunks restore them upon return.</summary>
    internal void RecordEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (edits.IsEmpty) return;
        if (spec.VoxelSize <= 0.13f) land.SetVoxelEdits(edits);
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
                packedChunkCache.Remove(chunkKey);

                ColumnKey col = new(cx, cz);
                if (columnEditYBounds.TryGetValue(col, out (int MinY, int MaxY) bounds))
                    columnEditYBounds[col] = (Math.Min(bounds.MinY, cy), Math.Max(bounds.MaxY, cy));
                else
                    columnEditYBounds[col] = (cy, cy);
            }
        }
    }

    /// <summary>Records external 12.5 cm edits (e.g. bridge destruction) and immediately updates any resident chunks.</summary>
    internal void ApplyLiveEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (edits.IsEmpty) return;
        RecordEdits(edits);
        List<VoxelEdit> live = [];
        foreach ((int vx, int vy, int vz, ushort slot) in edits)
        {
            ColumnKey col = new(FloorDiv(vx, ChunkEdge), FloorDiv(vz, ChunkEdge));
            int cy = FloorDiv(vy, ChunkEdge);
            if (!resident.TryGetValue(col, out (int low, int high) range) || cy < range.low || cy > range.high) continue;
            live.Add(slot == 0
                ? new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(vx, vy, vz), 0)
                : new VoxelEdit(VoxelEditKind.Set, new VoxelAddress(vx, vy, vz), slot));
        }
        if (live.Count > 0)
        {
            engine.Voxel.ApplyEdits(new VoxelEditTransaction(session, live.ToArray()));
            engine.VoxelScenePresentation.RefreshScene(presentation);
            MarkPresented();
        }
    }

    /// <summary>Removes recorded edits (e.g. restoring a bridge) and synchronously rebuilds any resident affected columns.</summary>
    internal void ClearRecordedEdits(ReadOnlySpan<(int X, int Y, int Z)> coords)
    {
        if (coords.IsEmpty) return;
        if (spec.VoxelSize <= 0.13f) land.ClearVoxelEdits(coords);
        HashSet<ColumnKey> dirtyCols = [];
        lock (editLock)
        {
            foreach ((int vx, int vy, int vz) in coords)
            {
                int cx = FloorDiv(vx, ChunkEdge);
                int cy = FloorDiv(vy, ChunkEdge);
                int cz = FloorDiv(vz, ChunkEdge);
                (int X, int Y, int Z) chunkKey = (cx, cy, cz);
                if (chunkEdits.TryGetValue(chunkKey, out Dictionary<(int, int, int), ushort>? cells))
                {
                    cells.Remove((vx - cx * ChunkEdge, vy - cy * ChunkEdge, vz - cz * ChunkEdge));
                    packedChunkCache.Remove(chunkKey);
                    if (cells.Count == 0) chunkEdits.Remove(chunkKey);
                }
                dirtyCols.Add(new ColumnKey(cx, cz));
            }
        }
        RebuildResidentColumns(dirtyCols);
    }

    /// <summary>Rebuilds any currently resident columns overlapping the world area [minX..maxX] × [minZ..maxZ] (used for mid/far sync after bridge changes).</summary>
    internal void RebuildResidentInArea(double minX, double maxX, double minZ, double maxZ)
    {
        int cMinX = (int)Math.Floor(minX / chunkMetres);
        int cMaxX = (int)Math.Floor(maxX / chunkMetres);
        int cMinZ = (int)Math.Floor(minZ / chunkMetres);
        int cMaxZ = (int)Math.Floor(maxZ / chunkMetres);
        HashSet<ColumnKey> dirty = [];
        for (int cz = cMinZ; cz <= cMaxZ; cz++)
        for (int cx = cMinX; cx <= cMaxX; cx++)
        {
            ColumnKey k = new(cx, cz);
            if (resident.ContainsKey(k)) dirty.Add(k);
        }
        RebuildResidentColumns(dirty);
    }

    private void RebuildResidentColumns(HashSet<ColumnKey> cols)
    {
        List<ColumnKey> toRebuild = [];
        foreach (ColumnKey col in cols)
            if (resident.ContainsKey(col)) toRebuild.Add(col);
        if (toRebuild.Count == 0) return;

        PreparedColumn[] prepared = new PreparedColumn[toRebuild.Count];
        Parallel.For(0, toRebuild.Count, i => prepared[i] = PrepareColumn(toRebuild[i]));
        Apply([], toRebuild, deferred: false);
        ApplyBatched(prepared, [], deferred: false);
        engine.VoxelScenePresentation.RefreshScene(presentation);
        MarkPresented();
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

    /// <summary>
    /// Exports all recorded voxel edits as per-chunk packed 4-byte records, repacking only chunks modified since the last save.
    /// </summary>
    internal ChunkEditsSave[] ExportChunkEdits()
    {
        lock (editLock)
        {
            if (chunkEdits.Count == 0) return [];
            ChunkEditsSave[] result = new ChunkEditsSave[chunkEdits.Count];
            int idx = 0;
            foreach (((int cx, int cy, int cz) key, Dictionary<(int X, int Y, int Z), ushort> cells) in chunkEdits)
            {
                if (!packedChunkCache.TryGetValue(key, out byte[]? packed))
                {
                    packed = new byte[cells.Count * 4];
                    int o = 0;
                    foreach (((int lx, int ly, int lz), ushort slot) in cells)
                    {
                        ushort local = (ushort)((lz << 10) | (ly << 5) | lx);
                        BinaryPrimitives.WriteUInt16LittleEndian(packed.AsSpan(o, 2), local);
                        BinaryPrimitives.WriteUInt16LittleEndian(packed.AsSpan(o + 2, 2), slot);
                        o += 4;
                    }
                    packedChunkCache[key] = packed;
                }
                result[idx++] = new ChunkEditsSave(key.cx, key.cy, key.cz, packed);
            }
            return result;
        }
    }

    /// <summary>Restores packed per-chunk voxel edits before chunks are generated so craters survive reloads.</summary>
    internal void ImportChunkEdits(IReadOnlyList<ChunkEditsSave>? chunks)
    {
        if (chunks is null || chunks.Count == 0) return;
        List<(int X, int Y, int Z, ushort Slot)>? landSync = spec.VoxelSize <= 0.13f ? [] : null;
        lock (editLock)
        {
            foreach (ChunkEditsSave chunk in chunks)
            {
                byte[] packed = chunk.Packed;
                int count = packed.Length / 4;
                if (count == 0) continue;

                (int X, int Y, int Z) key = (chunk.X, chunk.Y, chunk.Z);
                if (!chunkEdits.TryGetValue(key, out Dictionary<(int, int, int), ushort>? cells))
                    chunkEdits[key] = cells = new Dictionary<(int, int, int), ushort>(count);

                for (int i = 0; i < count; i++)
                {
                    int o = i * 4;
                    ushort local = BinaryPrimitives.ReadUInt16LittleEndian(packed.AsSpan(o, 2));
                    ushort slot = BinaryPrimitives.ReadUInt16LittleEndian(packed.AsSpan(o + 2, 2));
                    int lx = local & 31;
                    int ly = (local >> 5) & 31;
                    int lz = (local >> 10) & 31;
                    cells[(lx, ly, lz)] = slot;
                    landSync?.Add((chunk.X * ChunkEdge + lx, chunk.Y * ChunkEdge + ly, chunk.Z * ChunkEdge + lz, slot));
                }

                packedChunkCache[key] = [.. packed];
                ColumnKey col = new(chunk.X, chunk.Z);
                if (columnEditYBounds.TryGetValue(col, out (int MinY, int MaxY) bounds))
                    columnEditYBounds[col] = (Math.Min(bounds.MinY, chunk.Y), Math.Max(bounds.MaxY, chunk.Y));
                else
                    columnEditYBounds[col] = (chunk.Y, chunk.Y);
            }
        }
        if (landSync is { Count: > 0 }) land.SetVoxelEdits(landSync.ToArray());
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
        byte[] grassHeights = new byte[ChunkEdge * ChunkEdge];
        byte[] flowerSlots = new byte[ChunkEdge * ChunkEdge];
        bool growGrass = voxelGrassEnabled && spec.VoxelSize <= 0.13f;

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
                // Real 3D engine.Ocean renders open sea waves at SeaLevel; keep voxel water for all inland rivers & lakes (including underneath hollow bridges).
                int waterY = (c00.IsUnderWater && c00.WaterKind != ChaosWaterKind.Sea)
                    ? TopVoxelIndex(c00.WaterY + spec.YBiasMetres, voxelSize)
                    : int.MinValue;

                int idx = row + lx;
                topVoxels[idx] = topY;
                waterVoxels[idx] = waterY;
                topMat[idx] = (byte)c00.TopMaterial;
                subMat[idx] = (byte)c00.SubsurfaceMaterial;
                bedMat[idx] = (byte)c00.BedrockMaterial;
                crustVoxels[idx] = Math.Max(1, (int)Math.Ceiling(Math.Max(voxelSize, 0.25) / voxelSize));
                soilVoxels[idx] = Math.Max(crustVoxels[idx], (int)Math.Ceiling(c00.SoilDepth / voxelSize));

                int highest = waterY > topY ? waterY : topY;
                if (growGrass && !c00.IsUnderWater && !c00.IsOnSitePad && !c00.IsOnRoad && c00.Slope < 0.58
                    && c00.TopMaterial is ChaosTerrainMaterial.Grass or ChaosTerrainMaterial.Meadow or ChaosTerrainMaterial.ForestFloor)
                {
                    int wxCell = col.X * ChunkEdge + lx;
                    int wzCell = col.Z * ChunkEdge + lz;
                    (byte bladeH, byte flower) = SampleVoxelGrassBlade(wxCell, wzCell, c00.TopMaterial);
                    grassHeights[idx] = bladeH;
                    flowerSlots[idx] = flower;
                    int grassTop = topY + bladeH + (flower != 0 ? 1 : 0);
                    if (grassTop > highest) highest = grassTop;
                }

                if (topY < minSurfaceVoxel) minSurfaceVoxel = topY;
                if (highest > maxTopVoxel) maxTopVoxel = highest;
            }
        }

        int padUnder = Math.Max(2, (int)Math.Ceiling(spec.PadUnderMetres / voxelSize));
        int floorVoxel = Math.Min(minSurfaceVoxel - padUnder, minHaloVoxel - 2);
        int lowChunkY = FloorDiv(floorVoxel, ChunkEdge);
        int highChunkY = FloorDiv(maxTopVoxel, ChunkEdge);

        // Collect overlapping town buildings and hollow bridges for ALL THREE rings (12.5 cm, 50 cm, 2 m).
        double chunkMinX = col.X * chunkMetres;
        double chunkMaxX = chunkMinX + chunkMetres;
        double chunkMinZ = col.Z * chunkMetres;
        double chunkMaxZ = chunkMinZ + chunkMetres;
        bool hasStructures = land.Structures.CollectForColumn(
            chunkMinX, chunkMaxX, chunkMinZ, chunkMaxZ,
            out List<ChaosStructureBox>? colBoxes,
            out List<ChaosBridgeSpan>? colSpans,
            out double structMinY,
            out double structMaxY);
        if (hasStructures)
        {
            int sMinVy = ChaosVoxelPitch.ToVoxelY(structMinY + spec.YBiasMetres, voxelSize) - 1;
            int sMaxVy = ChaosVoxelPitch.ToVoxelY(structMaxY + spec.YBiasMetres, voxelSize) + 1;
            lowChunkY = Math.Min(lowChunkY, FloorDiv(sMinVy, ChunkEdge));
            highChunkY = Math.Max(highChunkY, FloorDiv(sMaxVy, ChunkEdge));
        }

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
                    byte bladeH = grassHeights[idx];
                    byte flower = flowerSlots[idx];
                    int grassTop = bladeH > 0 ? topY + bladeH + (flower != 0 ? 1 : 0) : topY;
                    int highest = Math.Max(waterY > topY ? waterY : topY, grassTop);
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
                            if (waterY >= vy)
                            {
                                mat = (uint)ChaosTerrainMaterial.Water;
                            }
                            else if (bladeH > 0)
                            {
                                int above = vy - topY;
                                if (flower != 0 && above == bladeH + 1) mat = flower;
                                else mat = above >= bladeH ? ChaosTreeSlot.GrassTip : ChaosTreeSlot.GrassBlade;
                            }
                            else
                            {
                                continue;
                            }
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
        }

        // Stamp town walls, buildings, and hollow bridges AFTER ground/water and BEFORE blasted craters/breaches.
        if (hasStructures)
        {
            ChaosStructures.StampColumn(
                colBoxes, colSpans,
                col.X, col.Z, lowChunkY, highChunkY,
                ChunkEdge, voxelSize, spec.YBiasMetres, materials);
        }

        // Replay persistent craters, wall breaches, and bridge cuts.
        if (spec.VoxelSize <= 0.13f)
        {
            lock (editLock)
            {
                for (int cy = lowChunkY; cy <= highChunkY; cy++)
                {
                    if (!chunkEdits.TryGetValue((col.X, cy, col.Z), out Dictionary<(int X, int Y, int Z), ushort>? edits)) continue;
                    int chunkOffset = (cy - lowChunkY) * ChunkVolume;
                    foreach (((int ex, int ey, int ez), ushort slot) in edits)
                        materials[chunkOffset + (ez * ChunkEdge + ey) * ChunkEdge + ex] = slot;
                }
            }
        }
        else if (hasStructures && land.HasEditsInArea(chunkMinX, chunkMaxX, chunkMinZ, chunkMaxZ))
        {
            // Keep coarser mid/far rings in sync with breached walls and collapsed bridge spans.
            for (int cy = lowChunkY; cy <= highChunkY; cy++)
            {
                int chunkOffset = (cy - lowChunkY) * ChunkVolume;
                int chunkBaseY = cy * ChunkEdge;
                for (int lz = 0; lz < ChunkEdge; lz++)
                {
                    double wz = chunkMinZ + (lz + 0.5) * voxelSize;
                    int zBase = chunkOffset + lz * ChunkEdge * ChunkEdge;
                    for (int ly = 0; ly < ChunkEdge; ly++)
                    {
                        double wy = (chunkBaseY + ly + 0.5) * voxelSize - spec.YBiasMetres;
                        int yBase = zBase + ly * ChunkEdge;
                        for (int lx = 0; lx < ChunkEdge; lx++)
                        {
                            if (materials[yBase + lx] == 0) continue;
                            double wx = chunkMinX + (lx + 0.5) * voxelSize;
                            if (land.IsCoarseCellCleared(wx, wy, wz))
                                materials[yBase + lx] = 0;
                        }
                    }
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

    private static (byte BladeHeight, byte FlowerSlot) SampleVoxelGrassBlade(int wx, int wz, ChaosTerrainMaterial mat)
    {
        // Clump field over ~2 m patches so meadows have dense knee-high tufts separated by short turf paths (Cottage Shot 1 style).
        float clump = SmoothCellNoise(wx / 14f, wz / 14f, 371u);
        float density = mat switch
        {
            ChaosTerrainMaterial.Meadow => 0.44f,
            ChaosTerrainMaterial.Grass => 0.36f,
            _ => 0.24f,
        };
        float threshold = density * (0.45f + 1.10f * clump);
        float roll = CellHash01(wx, wz, 113u);
        if (roll >= threshold) return (0, 0);

        float tallRoll = CellHash01(wx, wz, 229u);
        int maxH = clump > 0.65f ? 4 : clump > 0.40f ? 3 : 2;
        byte h = (byte)Math.Clamp(1 + (int)(tallRoll * maxH), 1, 4);

        byte flower = 0;
        if (h >= 2 && mat != ChaosTerrainMaterial.ForestFloor && CellHash01(wx, wz, 375u) < 0.055f && SmoothCellNoise(wx / 22f, wz / 22f, 377u) > 0.52f)
            flower = (byte)(SmoothCellNoise(wx / 44f, wz / 44f, 379u) > 0.5f ? ChaosTreeSlot.WildflowerGold : ChaosTreeSlot.WildflowerBlue);
        return (h, flower);
    }

    private static float CellHash01(int x, int z, uint salt)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)z * 0x85EBCA77u ^ salt * 0xC2B2AE3Du;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return ((h ^ (h >> 15)) & 0xFFFFFFu) / 16777216f;
    }

    private static float SmoothCellNoise(float x, float z, uint salt)
    {
        int x0 = (int)MathF.Floor(x), z0 = (int)MathF.Floor(z);
        float fx = x - x0, fz = z - z0;
        float ux = fx * fx * (3f - 2f * fx), uz = fz * fz * (3f - 2f * fz);
        float a = CellHash01(x0, z0, salt), b = CellHash01(x0 + 1, z0, salt);
        float c = CellHash01(x0, z0 + 1, salt), d = CellHash01(x0 + 1, z0 + 1, salt);
        return (a + (b - a) * ux) * (1f - uz) + (c + (d - c) * ux) * uz;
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
