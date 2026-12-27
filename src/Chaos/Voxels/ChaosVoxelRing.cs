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
/// Streams a concentric small-cube <see cref="SpatialSession"/> around the viewer from <see cref="ChaosLand"/>
/// using the Engine's shared <see cref="VoxelStreamer"/> and an <see cref="IVoxelChunkSampler"/>.
/// Preserves persistent voxel edits (craters, trenches, bridge cuts) across chunk evictions and reloads.
/// </summary>
internal sealed class ChaosVoxelRing : IDisposable
{
    internal const int ChunkEdge = 32;
    internal const int ChunkVolume = ChunkEdge * ChunkEdge * ChunkEdge;

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly ChaosVoxelRingSpec spec;
    private readonly SpatialSession session;
    private readonly VoxelScenePresentation presentation;
    private readonly ChaosChunkSampler sampler;
    private readonly VoxelStreamer streamer;
    private readonly double chunkMetres;
    private readonly double reachMetres;
    private readonly bool ownsSession;

    private long evictedChunks;
    private bool disposed;

    internal ChaosVoxelRing(
        IEngineContext engine,
        PreparationJobs? jobs,
        ChaosLand land,
        ChaosVoxelPalette palette,
        ChaosVoxelRingSpec spec,
        SpatialSession? sharedSession = null)
    {
        _ = jobs; // VoxelStreamer owns its own EngineWorker pool across both live and headless hosts.
        this.engine = engine;
        this.land = land;
        this.spec = spec;
        chunkMetres = ChunkEdge * (double)spec.VoxelSize;
        reachMetres = spec.RadiusChunks * chunkMetres;

        ownsSession = sharedSession is null;
        session = sharedSession ?? engine.Spatial.CreateSession(new SpatialSessionConfig(spec.VoxelSize, ChunkEdge, VoxelSurfaceMode.GreedyCubes));
        ChaosVoxelPalette.ConfigureSession(engine, session, spec.Collides);
        presentation = engine.VoxelScenePresentation.ProjectScene(new(session, palette.Bindings));
        sampler = new ChaosChunkSampler(land, spec, chunkMetres);
        streamer = new VoxelStreamer(engine.Voxel, session, sampler, chunksPerUpdate: spec.OperationsPerUpdate);
    }

    internal bool OwnsSession => ownsSession;
    internal SpatialSession Session => session;
    internal VoxelScenePresentation Presentation => presentation;
    internal ChaosVoxelRingSpec Spec => spec;
    internal bool VoxelGrassEnabled => sampler.VoxelGrassEnabled;
    internal long AdmittedChunks => streamer.Committed;
    internal long EvictedChunks => evictedChunks;
    internal int ResidentChunks => streamer.Resident;
    internal int ResidentColumns => ResidentChunks;
    internal bool Settled => streamer.AllIsIn;
    internal double SampleMilliseconds => streamer.SampleMilliseconds;

    /// <summary>Toggles real small-cube grass blades in this ring and synchronously rebuilds all resident chunks.</summary>
    internal void SetVoxelGrass(bool enabled, double worldX, double worldZ)
    {
        if (sampler.VoxelGrassEnabled == enabled) return;
        sampler.SetVoxelGrass(enabled);
        RebuildAll(worldX, worldZ);
    }

    /// <summary>Evicts all resident chunks and synchronously refills around (worldX, worldZ).</summary>
    internal void RebuildAll(double worldX, double worldZ)
    {
        streamer.SetCentres([]);
        streamer.FillNow();
        evictedChunks += streamer.Went.Count;
        Fill(worldX, worldZ);
    }

    /// <summary>
    /// True only once every chunk within <paramref name="radiusMetres"/> of global (worldX, worldZ) is resident
    /// AND <see cref="VoxelSceneReadout.CollisionRevision"/> has caught up to their accepted residency and edit revisions.
    /// Note: <see cref="VoxelStreamer.GroundIsIn"/> is true over a pit too, so callers always check solid ground separately.
    /// </summary>
    internal bool CollidersReadyAround(double worldX, double worldZ, double radiusMetres) =>
        streamer.GroundIsIn(worldX, land.HeightAt(worldX, worldZ), worldZ, radiusMetres);

    /// <summary>Synchronously fills every column in the ring around global world (x, z) and evicts anything out of range.</summary>
    internal void Fill(double worldX, double worldZ)
    {
        double wy = land.HeightAt(worldX, worldZ);
        streamer.SetCentres([new VoxelStreamCentre(worldX, wy, worldZ, reachMetres)]);
        streamer.FillNow();
        evictedChunks += streamer.Went.Count;
        engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Makes what is missing within <paramref name="radiusMetres"/> of (worldX, worldZ) synchronously, drawn and solid when it returns.</summary>
    internal bool MakeNow(double worldX, double worldZ, double radiusMetres)
    {
        double wy = land.HeightAt(worldX, worldZ);
        streamer.SetCentres([new VoxelStreamCentre(worldX, wy, worldZ, reachMetres)]);
        bool reached = streamer.MakeNow(worldX, worldZ, radiusMetres);
        evictedChunks += streamer.Went.Count;
        engine.VoxelScenePresentation.RefreshScene(presentation);
        return reached;
    }

    /// <summary>
    /// Advances one frame's bounded share of deferred chunk admission/eviction around global (worldX, worldZ).
    /// Returns <see langword="true"/> when meshes or colliders changed since the previous call.
    /// </summary>
    internal bool Follow(double worldX, double worldZ)
    {
        double wy = land.HeightAt(worldX, worldZ);
        streamer.SetCentres([new VoxelStreamCentre(worldX, wy, worldZ, reachMetres)]);
        bool changed = streamer.Update();
        evictedChunks += streamer.Went.Count;
        return changed;
    }

    /// <summary>Rebases this ring's <see cref="SpatialSession"/> to whole-metre world origin (originX, 0, originZ).</summary>
    internal void RebaseOrigin(long originX, long originZ, bool refresh = true)
    {
        using WorldOriginPrepared prepared = engine.WorldOrigin.Prepare(
            new WorldOriginPrepareRequest(session, originX, 0, originZ, ReadOnlyMemory<WorldOriginEntityRow>.Empty));
        engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prepared));
        if (refresh)
            engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Records persistent edits (global 12.5 cm voxel coordinates) in the single <see cref="ChaosLand"/> store.</summary>
    internal void RecordEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (spec.VoxelSize <= 0.13f && !edits.IsEmpty)
            land.SetVoxelEdits(edits);
    }

    /// <summary>Records persistent edits (global 12.5 cm voxel coordinates) in <see cref="ChaosLand"/> and applies them to resident chunks via <see cref="VoxelStreamer.Edit"/>.</summary>
    internal VoxelStreamEdit ApplyAndRecordEdits(
        ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> recorded,
        ReadOnlyMemory<VoxelEdit> edits)
    {
        if (spec.VoxelSize <= 0.13f && !recorded.IsEmpty)
            land.SetVoxelEdits(recorded);
        VoxelStreamEdit result = streamer.Edit(edits);
        if (result.Applied > 0)
            engine.VoxelScenePresentation.RefreshScene(presentation);
        return result;
    }

    /// <summary>Records external 12.5 cm edits (e.g. bridge destruction) and immediately updates any resident chunks.</summary>
    internal void ApplyLiveEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (edits.IsEmpty) return;
        VoxelEdit[] voxelEdits = new VoxelEdit[edits.Length];
        for (int i = 0; i < edits.Length; i++)
        {
            (int vx, int vy, int vz, ushort slot) = edits[i];
            voxelEdits[i] = slot == 0
                ? new VoxelEdit(VoxelEditKind.Clear, new VoxelAddress(vx, vy, vz), 0)
                : new VoxelEdit(VoxelEditKind.Set, new VoxelAddress(vx, vy, vz), slot);
        }
        ApplyAndRecordEdits(edits, voxelEdits);
    }

    /// <summary>Removes recorded edits (e.g. restoring a bridge) and synchronously re-samples affected resident chunks.</summary>
    internal void ClearRecordedEdits(ReadOnlySpan<(int X, int Y, int Z)> coords)
    {
        if (coords.IsEmpty) return;
        if (spec.VoxelSize <= 0.13f) land.ClearVoxelEdits(coords);

        int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue;
        int maxX = int.MinValue, maxY = int.MinValue, maxZ = int.MinValue;
        foreach ((int vx, int vy, int vz) in coords)
        {
            if (vx < minX) minX = vx;
            if (vx > maxX) maxX = vx;
            if (vy < minY) minY = vy;
            if (vy > maxY) maxY = vy;
            if (vz < minZ) minZ = vz;
            if (vz > maxZ) maxZ = vz;
        }
        VoxelBodySceneRegion region = new(new VoxelAddress(minX, minY, minZ), new VoxelAddress(maxX, maxY, maxZ));
        streamer.AskAgain(region);
        double midX = ((minX + maxX) * 0.5) * spec.VoxelSize;
        double midZ = ((minZ + maxZ) * 0.5) * spec.VoxelSize;
        double half = Math.Max(maxX - minX, maxZ - minZ) * 0.5 * spec.VoxelSize + chunkMetres;
        streamer.MakeNow(midX, midZ, half);
        evictedChunks += streamer.Went.Count;
        engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Requests re-sampling for any resident coarse chunks overlapping [minX..maxX] × [minZ..maxZ] after craters or bridge changes.</summary>
    internal void RebuildResidentInArea(double minX, double maxX, double minZ, double maxZ)
    {
        int vx0 = (int)Math.Floor(minX / spec.VoxelSize);
        int vx1 = (int)Math.Ceiling(maxX / spec.VoxelSize);
        int vz0 = (int)Math.Floor(minZ / spec.VoxelSize);
        int vz1 = (int)Math.Ceiling(maxZ / spec.VoxelSize);
        // Span a generous vertical band covering terrain and bridges.
        int vy0 = (int)Math.Floor(-32.0 / spec.VoxelSize);
        int vy1 = (int)Math.Ceiling(128.0 / spec.VoxelSize);
        streamer.AskAgain(new VoxelBodySceneRegion(new VoxelAddress(vx0, vy0, vz0), new VoxelAddress(vx1, vy1, vz1)));
    }

    internal int RecordedEditCount => land.RecordedEditCount;

    internal ChunkEditsSave[] ExportChunkEdits() => land.ExportChunkEdits();

    internal void ImportChunkEdits(IReadOnlyList<ChunkEditsSave>? chunks) => land.ImportChunkEdits(chunks);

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
        if (!ownsSession)
        {
            streamer.SetCentres([]);
            streamer.FillNow();
        }
        streamer.Dispose();
        presentation.Dispose();
        if (ownsSession) session.Dispose();
    }

    /// <summary>
    /// Returns the highest solid voxel index <c>vy</c> such that the top face <c>(vy + 1) * voxelSize</c>
    /// equals <see cref="ChaosVoxelPitch.Snap(double, float)"/> of <paramref name="elevationMetres"/>.
    /// </summary>
    internal static int TopVoxelIndex(double elevationMetres, float voxelSize) =>
        ChaosVoxelPitch.ToVoxelY(elevationMetres, voxelSize) - 1;

    internal static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (value - divisor + 1) / divisor;

    /// <summary>
    /// Thread-safe <see cref="IVoxelChunkSampler"/> implementing Chaos's terrain, water, voxel grass, town structures,
    /// hollow bridges, and persistent craters/breaches. Uses a per-thread 1-column cache so <see cref="Extent"/> and
    /// consecutive <see cref="Fill"/> calls for the same column sample <see cref="ChaosLand"/> only once.
    /// </summary>
    private sealed class ChaosChunkSampler(ChaosLand land, ChaosVoxelRingSpec spec, double chunkMetres) : IVoxelChunkSampler
    {
        [ThreadStatic]
        private static ColumnCache? threadCache;

        private volatile bool voxelGrassEnabled;
        private int recipeVersion;

        internal bool VoxelGrassEnabled => voxelGrassEnabled;

        internal void SetVoxelGrass(bool enabled)
        {
            voxelGrassEnabled = enabled;
            Interlocked.Increment(ref recipeVersion);
        }

        public VoxelColumnExtent Extent(long x, long z)
        {
            ColumnCache cache = GetOrPrepareColumn((int)x, (int)z);
            return new VoxelColumnExtent(cache.LowChunkY, cache.HighChunkY);
        }

        public void Fill(VoxelChunkSamples chunk)
        {
            int colX = (int)chunk.Chunk.X;
            int cy = (int)chunk.Chunk.Y;
            int colZ = (int)chunk.Chunk.Z;
            ColumnCache cache = GetOrPrepareColumn(colX, colZ);
            if (cy < cache.LowChunkY || cy > cache.HighChunkY) return;

            uint[] materials = chunk.Materials;
            int chunkBaseY = cy * ChunkEdge;
            int chunkTopY = chunkBaseY + ChunkEdge - 1;
            int floorVoxel = cache.FloorVoxel;
            float voxelSize = spec.VoxelSize;

            for (int lz = 0; lz < ChunkEdge; lz++)
            {
                int row = lz * ChunkEdge;
                int zBase = lz * ChunkEdge * ChunkEdge;
                for (int lx = 0; lx < ChunkEdge; lx++)
                {
                    int idx = row + lx;
                    int topY = cache.TopVoxels[idx];
                    int waterY = cache.WaterVoxels[idx];
                    byte bladeH = cache.GrassHeights[idx];
                    byte flower = cache.FlowerSlots[idx];
                    int grassTop = bladeH > 0 ? topY + bladeH + (flower != 0 ? 1 : 0) : topY;
                    int highest = Math.Max(waterY > topY ? waterY : topY, grassTop);
                    if (highest < chunkBaseY) continue;

                    int yMin = Math.Max(chunkBaseY, floorVoxel);
                    int yMax = Math.Min(chunkTopY, highest);
                    int crust = cache.CrustVoxels[idx];
                    int soil = cache.SoilVoxels[idx];
                    uint tMat = cache.TopMat[idx];
                    uint sMat = cache.SubMat[idx];
                    uint bMat = cache.BedMat[idx];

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

            // Stamp town walls, buildings, and hollow bridges AFTER ground/water and BEFORE blasted craters/breaches.
            if (cache.HasStructures)
            {
                ChaosStructures.StampColumn(
                    cache.ColBoxes, cache.ColSpans,
                    colX, colZ, cy, cy,
                    ChunkEdge, voxelSize, spec.YBiasMetres, materials);
            }

            // Replay persistent craters, wall breaches, and bridge cuts.
            if (voxelSize <= 0.13f)
            {
                land.ApplyChunkEditsToColumn(colX, colZ, cy, cy, ChunkEdge, materials);
            }
            else if (land.HasEditsInArea(cache.ChunkMinX, cache.ChunkMaxX, cache.ChunkMinZ, cache.ChunkMaxZ))
            {
                for (int lz = 0; lz < ChunkEdge; lz++)
                {
                    double wz = cache.ChunkMinZ + (lz + 0.5) * voxelSize;
                    int zBase = lz * ChunkEdge * ChunkEdge;
                    for (int ly = 0; ly < ChunkEdge; ly++)
                    {
                        double wy = (chunkBaseY + ly + 0.5) * voxelSize - spec.YBiasMetres;
                        int yBase = zBase + ly * ChunkEdge;
                        for (int lx = 0; lx < ChunkEdge; lx++)
                        {
                            if (materials[yBase + lx] == 0) continue;
                            double wx = cache.ChunkMinX + (lx + 0.5) * voxelSize;
                            if (land.IsCoarseCellCleared(wx, wy, wz))
                                materials[yBase + lx] = 0;
                        }
                    }
                }
            }
        }

        private ColumnCache GetOrPrepareColumn(int colX, int colZ)
        {
            int curRecipe = Volatile.Read(ref recipeVersion);
            long curEdits = land.EditVersion;
            ColumnCache? c = threadCache;
            if (c is not null && ReferenceEquals(c.Owner, this) && c.ColX == colX && c.ColZ == colZ
                && c.RecipeVersion == curRecipe && c.EditVersion == curEdits)
            {
                return c;
            }

            c ??= new ColumnCache();
            threadCache = c;
            c.Owner = this;
            c.ColX = colX;
            c.ColZ = colZ;
            c.RecipeVersion = curRecipe;
            c.EditVersion = curEdits;

            float voxelSize = spec.VoxelSize;
            int stride = Math.Max(1, spec.SampleStride);
            int sampleCount = ChunkEdge / stride;
            double sampleStep = voxelSize * stride;
            double originX = (colX * ChunkEdge + stride * 0.5) * voxelSize;
            double originZ = (colZ * ChunkEdge + stride * 0.5) * voxelSize;

            if (c.Sampled.Length < sampleCount * sampleCount)
                c.Sampled = new ChaosColumn[sampleCount * sampleCount];
            land.SampleChunkColumns(originX, originZ, sampleStep, sampleCount, c.Sampled, out double minHaloY);

            bool growGrass = voxelGrassEnabled && voxelSize <= 0.13f;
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

                    ref readonly ChaosColumn c00 = ref c.Sampled[sz * sampleCount + sx];
                    double surfaceY;
                    if (stride == 1 || (c00.IsOnSitePad && !c00.IsOnRoad))
                    {
                        surfaceY = c00.SurfaceY;
                    }
                    else
                    {
                        double h00 = c00.SurfaceY;
                        double h10 = c.Sampled[sz * sampleCount + sx1].SurfaceY;
                        double h01 = c.Sampled[sz1 * sampleCount + sx].SurfaceY;
                        double h11 = c.Sampled[sz1 * sampleCount + sx1].SurfaceY;
                        double hx0 = h00 + (h10 - h00) * fx;
                        double hx1 = h01 + (h11 - h01) * fx;
                        surfaceY = hx0 + (hx1 - hx0) * fz;
                    }

                    int topY = TopVoxelIndex(surfaceY + spec.YBiasMetres, voxelSize);
                    int waterY = (c00.IsUnderWater && c00.WaterKind != ChaosWaterKind.Sea)
                        ? TopVoxelIndex(c00.WaterY + spec.YBiasMetres, voxelSize)
                        : int.MinValue;

                    int idx = row + lx;
                    c.TopVoxels[idx] = topY;
                    c.WaterVoxels[idx] = waterY;
                    c.TopMat[idx] = (byte)c00.TopMaterial;
                    c.SubMat[idx] = (byte)c00.SubsurfaceMaterial;
                    c.BedMat[idx] = (byte)c00.BedrockMaterial;
                    c.CrustVoxels[idx] = Math.Max(1, (int)Math.Ceiling(Math.Max(voxelSize, 0.25) / voxelSize));
                    c.SoilVoxels[idx] = Math.Max(c.CrustVoxels[idx], (int)Math.Ceiling(c00.SoilDepth / voxelSize));

                    int highest = waterY > topY ? waterY : topY;
                    if (growGrass && !c00.IsUnderWater && !c00.IsOnSitePad && !c00.IsOnRoad && c00.Slope < 0.58
                        && c00.TopMaterial is ChaosTerrainMaterial.Grass or ChaosTerrainMaterial.Meadow or ChaosTerrainMaterial.ForestFloor)
                    {
                        int wxCell = colX * ChunkEdge + lx;
                        int wzCell = colZ * ChunkEdge + lz;
                        (byte bladeH, byte flower) = SampleVoxelGrassBlade(wxCell, wzCell, c00.TopMaterial);
                        c.GrassHeights[idx] = bladeH;
                        c.FlowerSlots[idx] = flower;
                        int grassTop = topY + bladeH + (flower != 0 ? 1 : 0);
                        if (grassTop > highest) highest = grassTop;
                    }
                    else
                    {
                        c.GrassHeights[idx] = 0;
                        c.FlowerSlots[idx] = 0;
                    }

                    if (topY < minSurfaceVoxel) minSurfaceVoxel = topY;
                    if (highest > maxTopVoxel) maxTopVoxel = highest;
                }
            }

            int padUnder = Math.Max(2, (int)Math.Ceiling(spec.PadUnderMetres / voxelSize));
            int floorVoxel = Math.Min(minSurfaceVoxel - padUnder, minHaloVoxel - 2);
            int lowChunkY = FloorDiv(floorVoxel, ChunkEdge);
            int highChunkY = FloorDiv(maxTopVoxel, ChunkEdge);

            double chunkMinX = colX * chunkMetres;
            double chunkMaxX = chunkMinX + chunkMetres;
            double chunkMinZ = colZ * chunkMetres;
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

            if (voxelSize <= 0.13f)
                land.ExpandColumnEditYBounds(colX, colZ, ref lowChunkY, ref highChunkY);

            c.FloorVoxel = floorVoxel;
            c.LowChunkY = lowChunkY;
            c.HighChunkY = highChunkY;
            c.ChunkMinX = chunkMinX;
            c.ChunkMaxX = chunkMaxX;
            c.ChunkMinZ = chunkMinZ;
            c.ChunkMaxZ = chunkMaxZ;
            c.HasStructures = hasStructures;
            c.ColBoxes = colBoxes;
            c.ColSpans = colSpans;
            return c;
        }

        private sealed class ColumnCache
        {
            internal ChaosChunkSampler? Owner;
            internal int ColX, ColZ, RecipeVersion;
            internal long EditVersion;
            internal int FloorVoxel, LowChunkY, HighChunkY;
            internal double ChunkMinX, ChunkMaxX, ChunkMinZ, ChunkMaxZ;
            internal bool HasStructures;
            internal List<ChaosStructureBox>? ColBoxes;
            internal List<ChaosBridgeSpan>? ColSpans;
            internal ChaosColumn[] Sampled = [];
            internal readonly int[] TopVoxels = new int[ChunkEdge * ChunkEdge];
            internal readonly int[] WaterVoxels = new int[ChunkEdge * ChunkEdge];
            internal readonly byte[] TopMat = new byte[ChunkEdge * ChunkEdge];
            internal readonly byte[] SubMat = new byte[ChunkEdge * ChunkEdge];
            internal readonly byte[] BedMat = new byte[ChunkEdge * ChunkEdge];
            internal readonly int[] CrustVoxels = new int[ChunkEdge * ChunkEdge];
            internal readonly int[] SoilVoxels = new int[ChunkEdge * ChunkEdge];
            internal readonly byte[] GrassHeights = new byte[ChunkEdge * ChunkEdge];
            internal readonly byte[] FlowerSlots = new byte[ChunkEdge * ChunkEdge];
        }
    }

    private static (byte BladeHeight, byte FlowerSlot) SampleVoxelGrassBlade(int wx, int wz, ChaosTerrainMaterial mat)
    {
        uint clump = Hash2D(FloorDiv(wx, 14), FloorDiv(wz, 14));
        if ((clump & 7u) == 0u) return (0, 0);

        uint h = Hash2D(wx, wz);
        uint roll = h & 255u;
        uint threshold = mat == ChaosTerrainMaterial.Meadow ? 155u : mat == ChaosTerrainMaterial.Grass ? 130u : 75u;
        if (roll >= threshold) return (0, 0);

        byte height = (byte)(1 + ((h >> 8) % 4u));
        byte flower = 0;
        if (mat == ChaosTerrainMaterial.Meadow && ((h >> 16) & 63u) == 0u)
            flower = ((h >> 22) & 1u) == 0u ? (byte)ChaosTreeSlot.WildflowerGold : (byte)ChaosTreeSlot.WildflowerBlue;
        else if (mat == ChaosTerrainMaterial.Grass && ((h >> 16) & 127u) == 0u)
            flower = (byte)ChaosTreeSlot.WildflowerGold;
        return (height, flower);
    }

    private static uint Hash2D(int x, int z)
    {
        uint h = (uint)x * 0x9E3779B1u ^ (uint)z * 0x85EBCA77u;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return h ^ (h >> 15);
    }
}
