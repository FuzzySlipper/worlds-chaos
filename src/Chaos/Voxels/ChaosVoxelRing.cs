using System.Collections.Concurrent;
using System.Diagnostics;
using Chaos.Dens;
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
    private readonly Dictionary<(long Cx, long Cz), (int Chunks, ulong SourceRev)> residentColumns = [];
    private readonly HashSet<VoxelChunkIdentity> residentChunkIds = [];
    private readonly HashSet<(long Cx, long Cz)> reaskedColumns = [];
    private readonly List<(long Cx, long Cz)> scratchReaskedDone = [];

    private InnerHole? activeHole;
    private long holeVersion;
    private (double X, double Z)? lastCentre;
    private long evictedChunks;
    private long lastProgressCommitted;
    private long lastProgressEvicted;
    private long lastProgressSamplerDone;
    private long lastProgressTicks = Stopwatch.GetTimestamp();
    private long inFlightStartedTicks;
    private int lastInFlight;
    private int progressChanges;
    private bool disposed;

    internal readonly record struct InnerHole(double X, double Z, double Radius);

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
    internal long HoleVersion => holeVersion;
    internal int ResidentChunks => streamer.Resident;
    internal int ResidentColumns => ResidentChunks;
    internal bool Settled => streamer.AllIsIn;
    internal int InFlight => streamer.InFlight;
    internal InnerHole? ActiveHole => activeHole;

    private void RecordFlightProgress()
    {
        long now = Stopwatch.GetTimestamp();
        int inFlight = streamer.InFlight;
        long committed = streamer.Committed;
        long samplerDone = sampler.CompletedCalls;

        if (inFlight > 0 && lastInFlight == 0)
            inFlightStartedTicks = now;
        else if (inFlight == 0)
            inFlightStartedTicks = 0;

        if (committed != lastProgressCommitted || evictedChunks != lastProgressEvicted || samplerDone != lastProgressSamplerDone)
        {
            lastProgressCommitted = committed;
            lastProgressEvicted = evictedChunks;
            lastProgressSamplerDone = samplerDone;
            lastProgressTicks = now;
            progressChanges++;
        }
        lastInFlight = inFlight;
    }

    internal string DebugSettledState()
    {
        RecordFlightProgress();
        VoxelSceneReadout s = engine.Voxel.ReadScene(new VoxelSceneReadRequest(session));
        double noProgressMs = Stopwatch.GetElapsedTime(lastProgressTicks).TotalMilliseconds;
        double flightAgeMs = inFlightStartedTicks > 0 ? Stopwatch.GetElapsedTime(inFlightStartedTicks).TotalMilliseconds : 0;
        (int activeSamplers, double oldestSamplerMs, long extStarted, long extDone, long fillStarted, long fillDone) = sampler.ReadDiagnostics();
        ThreadPool.GetAvailableThreads(out int availW, out _);
        ThreadPool.GetMinThreads(out int minW, out _);
        return FormattableString.Invariant(
            $"{spec.Name}:settled={streamer.AllIsIn},inFlight={streamer.InFlight},flightAgeMs={flightAgeMs:F0},noProgressMs={noProgressMs:F0},progChanges={progressChanges},activeSamplers={activeSamplers},oldestSamplerMs={oldestSamplerMs:F0},ext={extStarted}/{extDone},fill={fillStarted}/{fillDone},res={streamer.Resident},comm={streamer.Committed},evict={evictedChunks},src={s.SourceRevision},mesh={s.MeshRevision},col={s.CollisionRevision},tp=(cnt={ThreadPool.ThreadCount},pend={ThreadPool.PendingWorkItemCount},avail={availW},min={minW})");
    }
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
        TrackChunkDelta();
        lastCentre = null;
        Fill(worldX, worldZ);
    }

    /// <summary>
    /// Evicts all resident chunks immediately when jumping to a completely non-overlapping region
    /// (distance exceeding twice the ring reach), clearing any stale inner hole. Preserves resident
    /// chunks when old and new rings overlap.
    /// </summary>
    internal bool EvictIfDisjoint(double worldX, double worldZ)
    {
        if (lastCentre is not (double lx, double lz)) return false;
        double dx = worldX - lx, dz = worldZ - lz;
        double disjoint = 2.0 * reachMetres + chunkMetres;
        if (dx * dx + dz * dz <= disjoint * disjoint) return false;

        streamer.SetCentres([]);
        streamer.FillNow();
        TrackChunkDelta();
        activeHole = null;
        holeVersion++;
        sampler.SetInnerHole(null);
        lastCentre = null;
        engine.VoxelScenePresentation.RefreshScene(presentation);
        return true;
    }

    /// <summary>Reads the current mesh revision of this ring's voxel scene once per update.</summary>
    internal ulong ReadMeshRevision() => engine.Voxel.ReadScene(new VoxelSceneReadRequest(session)).MeshRevision;

    /// <summary>
    /// True only when global (<paramref name="worldX"/>, <paramref name="worldZ"/>) is outside any active inner hole,
    /// its column has at least one resident non-air chunk in this ring, the session's mesh revision has caught up to that
    /// column's commit, and <see cref="VoxelStreamer.AreaIsIn"/> confirms the column is not waiting to be re-sampled.
    /// </summary>
    internal bool HasDrawnGroundAt(double worldX, double worldZ, ulong meshRevision)
    {
        if (IsInsideActiveInnerHole(worldX, worldZ)) return false;
        long cx = (long)Math.Floor(worldX / chunkMetres);
        long cz = (long)Math.Floor(worldZ / chunkMetres);
        if (reaskedColumns.Contains((cx, cz))) return false;
        if (!residentColumns.TryGetValue((cx, cz), out (int Chunks, ulong SourceRev) entry)
            || entry.Chunks <= 0
            || meshRevision < entry.SourceRev)
            return false;

        double checkX = Math.Clamp(worldX, cx * chunkMetres + 0.02, (cx + 1) * chunkMetres - 0.02);
        double checkZ = Math.Clamp(worldZ, cz * chunkMetres + 0.02, (cz + 1) * chunkMetres - 0.02);
        return streamer.AreaIsIn(checkX, checkZ, 0.01);
    }

    private void TrackChunkDelta()
    {
        IReadOnlyList<VoxelChunkIdentity> came = streamer.Came;
        IReadOnlyList<VoxelChunkIdentity> went = streamer.Went;
        ulong srcRev = 0;
        bool hasSrcRev = false;
        ulong ReadSourceRevision()
        {
            if (!hasSrcRev)
            {
                srcRev = engine.Voxel.ReadScene(new VoxelSceneReadRequest(session)).SourceRevision;
                hasSrcRev = true;
            }
            return srcRev;
        }

        if (came.Count > 0)
        {
            ulong rev = ReadSourceRevision();
            for (int i = 0; i < came.Count; i++)
            {
                VoxelChunkIdentity id = came[i];
                bool added = residentChunkIds.Add(id);
                (long X, long Z) key = (id.X, id.Z);
                residentColumns.TryGetValue(key, out (int Chunks, ulong SourceRev) entry);
                residentColumns[key] = (added ? entry.Chunks + 1 : entry.Chunks, Math.Max(entry.SourceRev, rev));
            }
        }
        if (went.Count > 0)
        {
            evictedChunks += went.Count;
            for (int i = 0; i < went.Count; i++)
            {
                VoxelChunkIdentity id = went[i];
                if (!residentChunkIds.Remove(id)) continue;
                (long X, long Z) key = (id.X, id.Z);
                if (!residentColumns.TryGetValue(key, out (int Chunks, ulong SourceRev) entry)) continue;
                if (entry.Chunks <= 1) residentColumns.Remove(key);
                else residentColumns[key] = (entry.Chunks - 1, entry.SourceRev);
            }
        }
        if (streamer.Resident == 0)
        {
            residentChunkIds.Clear();
            residentColumns.Clear();
            reaskedColumns.Clear();
            return;
        }
        if (reaskedColumns.Count > 0)
        {
            scratchReaskedDone.Clear();
            bool allIn = streamer.AllIsIn;
            foreach ((long cx, long cz) key in reaskedColumns)
            {
                if (streamer.AreaIsIn((key.cx + 0.5) * chunkMetres, (key.cz + 0.5) * chunkMetres, 0.01))
                {
                    if (residentColumns.TryGetValue(key, out (int Chunks, ulong SourceRev) entry))
                        residentColumns[key] = (entry.Chunks, Math.Max(entry.SourceRev, ReadSourceRevision()));
                    scratchReaskedDone.Add(key);
                }
                else if (allIn)
                {
                    scratchReaskedDone.Add(key);
                }
            }
            for (int i = 0; i < scratchReaskedDone.Count; i++)
                reaskedColumns.Remove(scratchReaskedDone[i]);
        }
    }

    /// <summary>
    /// True only once every chunk within <paramref name="radiusMetres"/> of global (worldX, worldZ) is resident
    /// AND <see cref="VoxelSceneReadout.CollisionRevision"/> has caught up to their accepted residency and edit revisions.
    /// Note: <see cref="VoxelStreamer.GroundIsIn"/> is true over a pit too, so callers always check solid ground separately.
    /// </summary>
    internal bool CollidersReadyAround(double worldX, double worldZ, double radiusMetres) =>
        streamer.GroundIsIn(worldX, land.HeightAt(worldX, worldZ), worldZ, radiusMetres);

    /// <summary>
    /// True once every chunk within <paramref name="radiusMetres"/> of global (worldX, worldZ) has both
    /// colliders ready AND its visual mesh revision caught up to every resident column's accepted source revision.
    /// </summary>
    internal bool DrawnGroundReadyAround(double worldX, double worldZ, double radiusMetres)
    {
        if (!CollidersReadyAround(worldX, worldZ, radiusMetres)) return false;
        long cMinX = (long)Math.Floor((worldX - radiusMetres) / chunkMetres);
        long cMaxX = (long)Math.Floor((worldX + radiusMetres) / chunkMetres);
        long cMinZ = (long)Math.Floor((worldZ - radiusMetres) / chunkMetres);
        long cMaxZ = (long)Math.Floor((worldZ + radiusMetres) / chunkMetres);
        if (reaskedColumns.Count > 0)
        {
            foreach ((long rx, long rz) in reaskedColumns)
                if (rx >= cMinX && rx <= cMaxX && rz >= cMinZ && rz <= cMaxZ)
                    return false;
        }
        ulong meshRevision = ReadMeshRevision();
        double limitSq = (radiusMetres + chunkMetres * 0.5) * (radiusMetres + chunkMetres * 0.5);
        int foundSolid = 0;
        for (long cz = cMinZ; cz <= cMaxZ; cz++)
            for (long cx = cMinX; cx <= cMaxX; cx++)
            {
                double dx = (cx + 0.5) * chunkMetres - worldX;
                double dz = (cz + 0.5) * chunkMetres - worldZ;
                if (dx * dx + dz * dz > limitSq) continue;
                if (!residentColumns.TryGetValue((cx, cz), out (int Chunks, ulong SourceRev) entry) || entry.Chunks <= 0)
                    continue;
                foundSolid++;
                if (meshRevision < entry.SourceRev)
                    return false;
            }
        return foundSolid > 0;
    }

    /// <summary>
    /// True once every column of this ring within <paramref name="radiusMetres"/> of global (<paramref name="worldX"/>, <paramref name="worldZ"/>)
    /// that is outside any active inner hole has finished streaming, holds at least one resident non-air chunk,
    /// and has its visual mesh revision caught up to that column's accepted source revision.
    /// </summary>
    internal bool DrawnAreaReadyAround(double worldX, double worldZ, double radiusMetres)
    {
        InnerHole? hole = activeHole;
        if (hole is null && !streamer.AreaIsIn(worldX, worldZ, radiusMetres))
            return false;

        long cMinX = (long)Math.Floor((worldX - radiusMetres) / chunkMetres);
        long cMaxX = (long)Math.Floor((worldX + radiusMetres) / chunkMetres);
        long cMinZ = (long)Math.Floor((worldZ - radiusMetres) / chunkMetres);
        long cMaxZ = (long)Math.Floor((worldZ + radiusMetres) / chunkMetres);
        if (reaskedColumns.Count > 0)
        {
            foreach ((long rx, long rz) in reaskedColumns)
                if (rx >= cMinX && rx <= cMaxX && rz >= cMinZ && rz <= cMaxZ)
                    return false;
        }
        ulong meshRevision = ReadMeshRevision();
        double rSq = radiusMetres * radiusMetres;
        int checkedCols = 0;
        for (long cz = cMinZ; cz <= cMaxZ; cz++)
            for (long cx = cMinX; cx <= cMaxX; cx++)
            {
                double minX = cx * chunkMetres, maxX = minX + chunkMetres;
                double minZ = cz * chunkMetres, maxZ = minZ + chunkMetres;
                double offX = worldX - Math.Clamp(worldX, minX, maxX);
                double offZ = worldZ - Math.Clamp(worldZ, minZ, maxZ);
                if (offX * offX + offZ * offZ > rSq) continue;
                if (hole is InnerHole h && IsWhollyInside(cx, cz, h, chunkMetres)) continue;

                checkedCols++;
                bool straddlesHole = hole is InnerHole h2 && IntersectsHole(cx, cz, h2, chunkMetres);
                if (residentColumns.TryGetValue((cx, cz), out (int Chunks, ulong SourceRev) entry) && entry.Chunks > 0)
                {
                    if (meshRevision < entry.SourceRev)
                        return false;
                }
                else if (!straddlesHole)
                {
                    return false;
                }

                if (hole is not null && !streamer.AreaIsIn(minX + chunkMetres * 0.5, minZ + chunkMetres * 0.5, 0.01))
                    return false;
            }
        return checkedCols > 0;
    }

    /// <summary>True once every wanted column within <paramref name="radiusMetres"/> of global (worldX, worldZ) is resident and colliding.</summary>
    internal bool AreaIsIn(double worldX, double worldZ, double radiusMetres) =>
        streamer.AreaIsIn(worldX, worldZ, radiusMetres);

    /// <summary>Sets this coarse ring's inner skip hole immediately (used before synchronous <see cref="Fill"/> once the finer ring is already filled).</summary>
    internal void SetInnerHoleImmediate(double worldX, double worldZ, double snapMetres)
    {
        if (spec.InnerSkipMetres <= 0f) return;
        double hx = (Math.Floor(worldX / snapMetres) + 0.5) * snapMetres;
        double hz = (Math.Floor(worldZ / snapMetres) + 0.5) * snapMetres;
        InnerHole next = new(hx, hz, spec.InnerSkipMetres);
        activeHole = next;
        holeVersion++;
        sampler.SetInnerHole(next);
    }

    /// <summary>
    /// Updates this coarse ring's inner hole only when the viewer enters a new snapped cell AND
    /// <paramref name="canClearHole"/> confirms finer ring(s) already cover the new middle, asking <see cref="VoxelStreamer"/>
    /// to re-sample only the columns whose inside/straddling mask changed so no gap ever opens.
    /// </summary>
    internal void UpdateInnerHole(double worldX, double worldZ, double snapMetres, Func<double, double, bool> canClearHole)
    {
        if (spec.InnerSkipMetres <= 0f) return;
        double hx = (Math.Floor(worldX / snapMetres) + 0.5) * snapMetres;
        double hz = (Math.Floor(worldZ / snapMetres) + 0.5) * snapMetres;
        if (activeHole is InnerHole cur && cur.X == hx && cur.Z == hz) return;
        if (!canClearHole(hx, hz)) return;

        InnerHole? previous = activeHole;
        InnerHole next = new(hx, hz, spec.InnerSkipMetres);
        activeHole = next;
        holeVersion++;
        sampler.SetInnerHole(next);

        long vyMin = (long)Math.Floor(-32.0 / spec.VoxelSize);
        long vyMax = (long)Math.Ceiling(192.0 / spec.VoxelSize);
        AskHoleBoundary(previous, next, vyMin, vyMax);
    }

    /// <summary>
    /// On a partial-overlap teleport, clears a stale inner hole if the viewer jumped to another
    /// snapped cell whose finer ring is not yet complete, so the coarser ring refills behind the viewer.
    /// Returns the cleared hole if one was cleared.
    /// </summary>
    internal InnerHole? ClearInnerHoleIfStale(double worldX, double worldZ, double snapMetres, Func<double, double, bool> canClearHole)
    {
        if (spec.InnerSkipMetres <= 0f || activeHole is not InnerHole cur) return null;
        double hx = (Math.Floor(worldX / snapMetres) + 0.5) * snapMetres;
        double hz = (Math.Floor(worldZ / snapMetres) + 0.5) * snapMetres;
        if (cur.X == hx && cur.Z == hz) return null;
        if (canClearHole(hx, hz)) return null;

        activeHole = null;
        holeVersion++;
        sampler.SetInnerHole(null);
        long vyMin = (long)Math.Floor(-32.0 / spec.VoxelSize);
        long vyMax = (long)Math.Ceiling(192.0 / spec.VoxelSize);
        AskHoleBoundary(cur, null, vyMin, vyMax);
        return cur;
    }

    private void AskHoleBoundary(InnerHole? oldHole, InnerHole? newHole, long vyMin, long vyMax)
    {
        HashSet<(long X, long Z)> checkedCols = [];
        ScanHole(oldHole);
        ScanHole(newHole);

        void ScanHole(InnerHole? hole)
        {
            if (hole is not InnerHole h) return;
            long minCx = (long)Math.Floor((h.X - h.Radius) / chunkMetres) - 1;
            long maxCx = (long)Math.Floor((h.X + h.Radius) / chunkMetres) + 1;
            long minCz = (long)Math.Floor((h.Z - h.Radius) / chunkMetres) - 1;
            long maxCz = (long)Math.Floor((h.Z + h.Radius) / chunkMetres) + 1;
            for (long cz = minCz; cz <= maxCz; cz++)
            for (long cx = minCx; cx <= maxCx; cx++)
            {
                if (!checkedCols.Add((cx, cz))) continue;
                bool wasFullOut = oldHole is not InnerHole o1 || !IntersectsHole(cx, cz, o1, chunkMetres);
                bool nowFullOut = newHole is not InnerHole n1 || !IntersectsHole(cx, cz, n1, chunkMetres);
                if (wasFullOut && nowFullOut) continue;

                bool wasFullIn = oldHole is InnerHole o2 && IsWhollyInside(cx, cz, o2, chunkMetres);
                bool nowFullIn = newHole is InnerHole n2 && IsWhollyInside(cx, cz, n2, chunkMetres);
                if (wasFullIn && nowFullIn) continue;

                reaskedColumns.Add((cx, cz));
                streamer.AskAgain(new VoxelBodySceneRegion(
                    new VoxelAddress(cx * ChunkEdge, vyMin, cz * ChunkEdge),
                    new VoxelAddress(cx * ChunkEdge + ChunkEdge - 1, vyMax, cz * ChunkEdge + ChunkEdge - 1)));
            }
        }
    }

    internal static bool IsWhollyInside(long colX, long colZ, in InnerHole hole, double chunkMetres)
    {
        double minX = colX * chunkMetres, maxX = minX + chunkMetres;
        double minZ = colZ * chunkMetres, maxZ = minZ + chunkMetres;
        double farX = Math.Max(Math.Abs(minX - hole.X), Math.Abs(maxX - hole.X));
        double farZ = Math.Max(Math.Abs(minZ - hole.Z), Math.Abs(maxZ - hole.Z));
        return farX * farX + farZ * farZ < hole.Radius * hole.Radius;
    }

    internal static bool IntersectsHole(long colX, long colZ, in InnerHole hole, double chunkMetres)
    {
        double minX = colX * chunkMetres, maxX = minX + chunkMetres;
        double minZ = colZ * chunkMetres, maxZ = minZ + chunkMetres;
        double nearX = Math.Clamp(hole.X, minX, maxX) - hole.X;
        double nearZ = Math.Clamp(hole.Z, minZ, maxZ) - hole.Z;
        return nearX * nearX + nearZ * nearZ < hole.Radius * hole.Radius;
    }

    /// <summary>Synchronously fills every column in the ring around global world (x, z) and evicts anything out of range.</summary>
    internal void Fill(double worldX, double worldZ)
    {
        double wy = land.HeightAt(worldX, worldZ);
        lastCentre = (worldX, worldZ);
        streamer.SetCentres([new VoxelStreamCentre(worldX, wy, worldZ, reachMetres)]);
        // Fill in concentric chunk-width bands so VoxelStreamer reuses its sample buffers and shrinks
        // its staging batch between bands rather than holding every chunk in the ring alive at once
        // (essential within 32-bit browser WASM memory and reduces desktop startup peak too).
        for (double r = chunkMetres; r < reachMetres; r += chunkMetres)
        {
            streamer.MakeNow(worldX, worldZ, r);
            TrackChunkDelta();
        }
        streamer.FillNow();
        TrackChunkDelta();
        engine.VoxelScenePresentation.RefreshScene(presentation);
    }

    /// <summary>Makes what is missing within <paramref name="radiusMetres"/> of (worldX, worldZ) synchronously, drawn and solid when it returns.</summary>
    internal bool MakeNow(double worldX, double worldZ, double radiusMetres)
    {
        double wy = land.HeightAt(worldX, worldZ);
        lastCentre = (worldX, worldZ);
        streamer.SetCentres([new VoxelStreamCentre(worldX, wy, worldZ, reachMetres)]);
        bool reached = true;
        double bandLimit = Math.Min(radiusMetres, reachMetres);
        for (double r = chunkMetres; r < bandLimit; r += chunkMetres)
        {
            reached &= streamer.MakeNow(worldX, worldZ, r);
            TrackChunkDelta();
        }
        reached &= streamer.MakeNow(worldX, worldZ, radiusMetres);
        TrackChunkDelta();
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
        lastCentre = (worldX, worldZ);
        streamer.SetCentres([new VoxelStreamCentre(worldX, wy, worldZ, reachMetres)]);
        bool changed = streamer.Update();
        TrackChunkDelta();
        RecordFlightProgress();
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

    /// <summary>The cubes of one chunk as the land has them now, with what was blasted out of it.</summary>
    internal uint[] CubesOf(int chunkX, int chunkY, int chunkZ) => sampler.SampleRawChunk(chunkX, chunkY, chunkZ);

    /// <summary>
    /// The height at or above <paramref name="worldY"/> where a body has room: its own if it is stuck in nothing, otherwise as high as it
    /// has to be lifted. The land may have changed since the place was written down. A body is round below, so it stands close beside a
    /// low cube without touching it.
    /// </summary>
    internal double RoomFrom(double worldX, double worldY, double worldZ, float radius, float height)
    {
        const double touch = .02;
        double pitch = spec.VoxelSize, feet = worldY;
        int west = (int)Math.Floor((worldX - radius) / pitch), east = (int)Math.Floor((worldX + radius) / pitch);
        int north = (int)Math.Floor((worldZ - radius) / pitch), south = (int)Math.Floor((worldZ + radius) / pitch);
        Dictionary<(int, int, int), uint[]> chunks = [];
        for (int guard = 0; guard < 4096; guard++)
        {
            double needed = feet;
            for (int z = north; z <= south; z++)
            for (int x = west; x <= east; x++)
            {
                double dx = Math.Clamp(worldX, x * pitch, (x + 1) * pitch) - worldX, dz = Math.Clamp(worldZ, z * pitch, (z + 1) * pitch) - worldZ;
                double within = radius * radius - dx * dx - dz * dz;
                if (within <= touch * radius) continue;
                double foot = radius - Math.Sqrt(within);
                for (int y = (int)Math.Floor((feet + foot + touch) / pitch); y * pitch < feet + height; y++)
                    if (IsSolid(x, y, z)) needed = Math.Max(needed, (y + 1) * pitch - foot);
            }
            if (needed <= feet) break;
            feet = needed;
        }
        return feet;

        bool IsSolid(int x, int y, int z)
        {
            (int, int, int) key = (x >> 5, y >> 5, z >> 5);
            if (!chunks.TryGetValue(key, out uint[]? cubes)) chunks[key] = cubes = sampler.SampleRawChunk(key.Item1, key.Item2, key.Item3);
            uint slot = cubes[((z & 31) * ChunkEdge + (y & 31)) * ChunkEdge + (x & 31)];
            return slot is not 0 and not (uint)ChaosTerrainMaterial.Water && !ChaosVoxelPalette.IsPassable(slot);
        }
    }

    /// <summary>
    /// The lowest cube this column may lose. The pieces of land end at different depths, and under each is nothing: where another one begins
    /// beside the column, that one counts as well.
    /// </summary>
    internal int LowestToTakeAt(int x, int z) =>
        4 + Math.Max(Math.Max(sampler.FloorAt(x - 1, z), sampler.FloorAt(x + 1, z)), Math.Max(sampler.FloorAt(x, z - 1), sampler.FloorAt(x, z + 1)));

    /// <summary>For taking many cubes out at once: the land as it is made, with every change so far.</summary>
    internal ChaosRockCrater NewCrater() => new(sampler.SlotsAsMade(), sampler.FloorAt);

    /// <summary>
    /// For taking out a few: the cubes that are loaded. Land that isn't loaded reads as air, so it counts as solid and holds whatever touches it.
    /// </summary>
    internal ChaosRockCrater NewCut()
    {
        Dictionary<(int X, int Z), bool> loaded = [];
        return new(
            (x, y, z) => SlotNow(x, y, z) is not 0 and uint slot ? slot : IsLoaded(x, z) ? 0 : (uint)ChaosTerrainMaterial.Granite,
            (x, z) => IsLoaded(x, z) ? sampler.FloorAt(x, z) : int.MaxValue);

        uint SlotNow(int x, int y, int z) => engine.Voxel.Read(new(session, new(x, y, z))) is { Present: true } cube ? cube.MaterialSlot : 0;

        // Nothing takes the lowest cube of a column away, so where it is missing the column isn't there yet.
        bool IsLoaded(int x, int z)
        {
            if (!loaded.TryGetValue((x, z), out bool isLoaded)) loaded[(x, z)] = isLoaded = SlotNow(x, sampler.FloorAt(x, z), z) != 0;
            return isLoaded;
        }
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
        TrackChunkDelta();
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

    /// <summary>Returns whether this ring's sampler currently skips the voxel column containing (worldX, worldZ) inside its inner hole.</summary>
    internal bool IsInsideActiveInnerHole(double worldX, double worldZ)
    {
        if (activeHole is not InnerHole hole) return false;
        double dx = worldX - hole.X, dz = worldZ - hole.Z;
        return dx * dx + dz * dz < hole.Radius * hole.Radius;
    }

    /// <summary>
    /// Samples the highest solid voxel top Y in this ring at global (worldX, worldZ) using the exact same
    /// <see cref="IVoxelChunkSampler"/> that feeds <see cref="VoxelStreamer"/>, or null if the column is empty/skipped.
    /// </summary>
    internal double? SampleTopSolidY(double worldX, double worldZ)
    {
        long vx = (long)Math.Floor(worldX / spec.VoxelSize);
        long vz = (long)Math.Floor(worldZ / spec.VoxelSize);
        long cx = FloorDiv((int)vx, ChunkEdge);
        long cz = FloorDiv((int)vz, ChunkEdge);
        VoxelColumnExtent ext = sampler.Extent(cx, cz);
        if (ext.Lowest > ext.Highest) return null;

        int lx = (int)(vx - cx * ChunkEdge);
        int lz = (int)(vz - cz * ChunkEdge);
        double? top = null;
        for (long cy = ext.Highest; cy >= ext.Lowest; cy--)
        {
            uint[] mats = sampler.SampleRawChunk(cx, cy, cz);
            int zBase = lz * ChunkEdge * ChunkEdge;
            for (int ly = ChunkEdge - 1; ly >= 0; ly--)
            {
                if (mats[zBase + ly * ChunkEdge + lx] != 0)
                {
                    top = (cy * ChunkEdge + ly + 1) * spec.VoxelSize;
                    return top;
                }
            }
        }
        return top;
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
    /// Thread-safe <see cref="IVoxelChunkSampler"/> implementing Chaos's terrain, voxel grass, town structures,
    /// hollow bridges, and persistent craters/breaches. Uses a per-thread 1-column cache so <see cref="Extent"/> and
    /// consecutive <see cref="Fill"/> calls for the same column sample <see cref="ChaosLand"/> only once.
    /// </summary>
    internal sealed class ChaosChunkSampler(ChaosLand land, ChaosVoxelRingSpec spec, double chunkMetres) : IVoxelChunkSampler
    {
        [ThreadStatic]
        private static ColumnCache? threadCache;

        private sealed class HoleBox(InnerHole value) { internal readonly InnerHole Value = value; }

        private volatile bool voxelGrassEnabled;
        private volatile HoleBox? innerHole;
        private int recipeVersion;
        private long nextCallToken;
        private long extStarted, extDone, fillStarted, fillDone;
        private readonly ConcurrentDictionary<long, long> activeCalls = new();

        internal bool VoxelGrassEnabled => voxelGrassEnabled;
        internal long CompletedCalls => Volatile.Read(ref extDone) + Volatile.Read(ref fillDone);

        internal (int Active, double OldestMs, long ExtStarted, long ExtDone, long FillStarted, long FillDone) ReadDiagnostics()
        {
            long oldest = long.MaxValue;
            int active = 0;
            foreach (long ts in activeCalls.Values)
            {
                active++;
                if (ts < oldest) oldest = ts;
            }
            double oldestMs = active > 0 ? Stopwatch.GetElapsedTime(oldest).TotalMilliseconds : 0;
            return (active, oldestMs, Volatile.Read(ref extStarted), Volatile.Read(ref extDone), Volatile.Read(ref fillStarted), Volatile.Read(ref fillDone));
        }

        internal void SetVoxelGrass(bool enabled)
        {
            voxelGrassEnabled = enabled;
            Interlocked.Increment(ref recipeVersion);
        }

        internal void SetInnerHole(InnerHole? hole)
        {
            innerHole = hole is InnerHole h ? new HoleBox(h) : null;
            Interlocked.Increment(ref recipeVersion);
        }

        public VoxelColumnExtent Extent(long x, long z)
        {
            long token = Interlocked.Increment(ref nextCallToken);
            activeCalls[token] = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref extStarted);
            try
            {
                HoleBox? hole = innerHole;
                if (hole is not null && IsWhollyInside(x, z, hole.Value, chunkMetres))
                    return VoxelColumnExtent.Empty;
                ColumnCache cache = GetOrPrepareColumn((int)x, (int)z);
                return new VoxelColumnExtent(cache.LowChunkY, cache.HighChunkY);
            }
            finally
            {
                activeCalls.TryRemove(token, out _);
                Interlocked.Increment(ref extDone);
            }
        }

        private readonly ConcurrentDictionary<(int X, int Z), int> floors = new();

        /// <summary>The lowest cube of a column. It is the same for a whole piece of land and never changes.</summary>
        internal int FloorAt(int x, int z)
        {
            (int X, int Z) piece = (x >> 5, z >> 5);
            if (floors.TryGetValue(piece, out int floor)) return floor;
            return floors[piece] = GetOrPrepareColumn(piece.X, piece.Z).FloorVoxel;
        }

        /// <summary>Gives cube after cube of the land as it is made, and keeps the pieces it has been in.</summary>
        internal Func<int, int, int, uint> SlotsAsMade()
        {
            Dictionary<(int, int, int), uint[]> pieces = [];
            return (x, y, z) =>
            {
                (int, int, int) key = (x >> 5, y >> 5, z >> 5);
                if (!pieces.TryGetValue(key, out uint[]? cubes)) pieces[key] = cubes = SampleRawChunk(key.Item1, key.Item2, key.Item3);
                return cubes[((z & 31) * ChunkEdge + (y & 31)) * ChunkEdge + (x & 31)];
            };
        }

        internal uint[] SampleRawChunk(long cx, long cy, long cz, uint[]? reuse = null)
        {
            uint[] mats = reuse ?? new uint[ChunkVolume];
            if (reuse != null) Array.Clear(mats);
            FillRaw((int)cx, (int)cy, (int)cz, mats);
            return mats;
        }

        public void Fill(VoxelChunkSamples chunk)
        {
            long token = Interlocked.Increment(ref nextCallToken);
            activeCalls[token] = Stopwatch.GetTimestamp();
            Interlocked.Increment(ref fillStarted);
            try
            {
                FillRaw((int)chunk.Chunk.X, (int)chunk.Chunk.Y, (int)chunk.Chunk.Z, chunk.Materials);
            }
            finally
            {
                activeCalls.TryRemove(token, out _);
                Interlocked.Increment(ref fillDone);
            }
        }

        private void FillRaw(int colX, int cy, int colZ, uint[] materials)
        {
            HoleBox? hole = innerHole;
            bool straddlesHole = false;
            double holeX = 0, holeZ = 0, holeRadiusSq = 0;
            if (hole is not null)
            {
                if (IsWhollyInside(colX, colZ, hole.Value, chunkMetres))
                    return;
                straddlesHole = IntersectsHole(colX, colZ, hole.Value, chunkMetres);
                if (straddlesHole)
                {
                    holeX = hole.Value.X;
                    holeZ = hole.Value.Z;
                    holeRadiusSq = hole.Value.Radius * hole.Value.Radius;
                }
            }
            ColumnCache cache = GetOrPrepareColumn(colX, colZ);
            if (cy < cache.LowChunkY || cy > cache.HighChunkY) return;

            int chunkBaseY = cy * ChunkEdge;
            int chunkTopY = chunkBaseY + ChunkEdge - 1;
            int floorVoxel = cache.FloorVoxel;
            float voxelSize = spec.VoxelSize;

            for (int lz = 0; lz < ChunkEdge; lz++)
            {
                int row = lz * ChunkEdge;
                int zBase = lz * ChunkEdge * ChunkEdge;
                double dzHole = straddlesHole ? (cache.ChunkMinZ + (lz + 0.5) * voxelSize) - holeZ : 0;
                double dzHoleSq = dzHole * dzHole;
                for (int lx = 0; lx < ChunkEdge; lx++)
                {
                    if (straddlesHole)
                    {
                        double dxHole = (cache.ChunkMinX + (lx + 0.5) * voxelSize) - holeX;
                        if (dxHole * dxHole + dzHoleSq < holeRadiusSq) continue;
                    }
                    int idx = row + lx;
                    int topY = cache.TopVoxels[idx];
                    byte bladeH = cache.GrassHeights[idx];
                    byte flower = cache.FlowerSlots[idx];
                    int highest = topY + bladeH + (flower != 0 ? 1 : 0);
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
                            int above = vy - topY;
                            if (flower != 0 && above == bladeH + 1) mat = flower;
                            else mat = above >= bladeH ? ChaosTreeSlot.GrassTip : ChaosTreeSlot.GrassBlade;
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

            if (cache.HasRock && !straddlesHole) cache.Rock.Break(land.BareRock.BreakSeed, chunkBaseY, materials);

            // Stamp town walls, buildings, and hollow bridges AFTER ground and BEFORE blasted craters/breaches.
            if (cache.HasStructures)
            {
                ChaosStructures.StampColumn(
                    cache.ColBoxes, cache.ColSpans,
                    colX, colZ, cy, cy,
                    ChunkEdge, voxelSize, spec.YBiasMetres, materials);
            }

            // Stamp living wild dens (rock brow/walls/floor and carved cave voids/air vents) BEFORE player edits.
            if (cache.HasDens && cache.ColDens is not null)
            {
                ChaosDens.StampColumn(
                    cache.ColDens,
                    colX, colZ, cy,
                    ChunkEdge, voxelSize, spec.YBiasMetres, materials);
            }

            if ((cache.HasStructures || cache.HasDens) && straddlesHole)
            {
                for (int lz = 0; lz < ChunkEdge; lz++)
                {
                    double dzHole = (cache.ChunkMinZ + (lz + 0.5) * voxelSize) - holeZ;
                    double dzHoleSq = dzHole * dzHole;
                    int zBase = lz * ChunkEdge * ChunkEdge;
                    for (int lx = 0; lx < ChunkEdge; lx++)
                    {
                        double dxHole = (cache.ChunkMinX + (lx + 0.5) * voxelSize) - holeX;
                        if (dxHole * dxHole + dzHoleSq >= holeRadiusSq) continue;
                        for (int ly = 0; ly < ChunkEdge; ly++)
                            materials[zBase + ly * ChunkEdge + lx] = 0;
                    }
                }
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

            c.HasRock = voxelSize <= 0.13f && stride == 2 && land.TryShapeRock(colX, colZ, c.Rock);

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

                    // Water has its own unsnapped surface across all three rings. Keep the bed exposed.
                    int topY = TopVoxelIndex(surfaceY + spec.YBiasMetres, voxelSize);
                    int idx = row + lx;
                    ChaosTerrainMaterial rockMat = ChaosTerrainMaterial.Air;
                    if (c.HasRock)
                    {
                        int at = (lz + ChaosRockPatch.Pad) * ChaosRockPatch.Side + lx + ChaosRockPatch.Pad;
                        rockMat = c.Rock.Rocks[at];
                        // Roads, places and water keep the height they have without rock.
                        if (c.Rock.Open[at]) topY = c.Rock.Tops[at];
                    }
                    c.TopVoxels[idx] = topY;
                    c.TopMat[idx] = (byte)c00.TopMaterial;
                    c.SubMat[idx] = (byte)c00.SubsurfaceMaterial;
                    c.BedMat[idx] = (byte)c00.BedrockMaterial;
                    c.CrustVoxels[idx] = Math.Max(1, (int)Math.Ceiling(Math.Max(voxelSize, 0.25) / voxelSize));
                    c.SoilVoxels[idx] = Math.Max(c.CrustVoxels[idx], (int)Math.Ceiling(c00.SoilDepth / voxelSize));

                    if (rockMat != ChaosTerrainMaterial.Air)
                    {
                        c.TopMat[idx] = c.SubMat[idx] = c.BedMat[idx] = (byte)rockMat;
                    }

                    int highest = topY;
                    if (growGrass && rockMat == ChaosTerrainMaterial.Air && !c00.IsUnderWater && !c00.IsOnSitePad && !c00.IsOnRoad && c00.Slope < 0.58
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

            if (c.HasRock)
                foreach (int top in c.Rock.Tops)
                {
                    // The border counts too: its walls reach down to the lowest, and its blocks stand out as high as the highest.
                    minHaloVoxel = Math.Min(minHaloVoxel, top);
                    maxTopVoxel = Math.Max(maxTopVoxel, top);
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

            bool hasDens = land.Dens.CollectForColumn(
                chunkMinX, chunkMaxX, chunkMinZ, chunkMaxZ,
                out List<ChaosDen>? colDens,
                out double denMinY,
                out double denMaxY);
            if (hasDens)
            {
                int dMinVy = ChaosVoxelPitch.ToVoxelY(denMinY + spec.YBiasMetres, voxelSize) - padUnder;
                int dMaxVy = ChaosVoxelPitch.ToVoxelY(denMaxY + spec.YBiasMetres, voxelSize) + 2;
                floorVoxel = Math.Min(floorVoxel, dMinVy);
                lowChunkY = Math.Min(lowChunkY, FloorDiv(dMinVy, ChunkEdge));
                highChunkY = Math.Max(highChunkY, FloorDiv(dMaxVy, ChunkEdge));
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
            c.HasDens = hasDens;
            c.ColDens = colDens;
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
            internal bool HasDens;
            internal List<ChaosDen>? ColDens;
            internal ChaosColumn[] Sampled = [];
            internal bool HasRock;
            internal readonly ChaosRockPatch Rock = new();
            internal readonly int[] TopVoxels = new int[ChunkEdge * ChunkEdge];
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
