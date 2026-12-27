using System.Buffers.Binary;
using System.Numerics;
using Chaos.Saving;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.Land;

/// <summary>Kind of settlement site placed on a generated Chaos country.</summary>
internal enum ChaosSiteKind : byte
{
    Stronghold,
    TradeTown,
    Outpost,
}

/// <summary>A chosen settlement location on the generated country.</summary>
internal sealed record ChaosSite(string Id, string Name, ChaosSiteKind Kind, int Node, double X, double Z, double Elevation, double Suitability);

/// <summary>
/// Engine-free seeded country for Chaos and Opportunity built on <c>RustyWorlds.Land</c>.
/// Owns deterministic geography, settlement site placement, flat voxel-aligned site pads,
/// graded road corridors, and stratified small-cube column queries. Safe to query concurrently.
/// </summary>
internal sealed class ChaosLand
{
    /// <summary>Beach band height above sea level, in metres.</summary>
    internal const double SandBand = 1.4;

    private const double HummockWave = 28, HummockAmp = 1.1, LumpWave = 9, LumpAmp = .28;
    private const ulong HummockSalt = 0xA24BAED4963EE407UL, LumpSalt = 0x9FB21C651E98DF25UL;
    private const double RoadGridCell = 64.0;
    private const double RouteSpacingMetres = 16.0;
    private const double BridgeClearanceMetres = 1.0;
    internal const double BridgeDeckThicknessMetres = 0.5;

    private const int MaxCachedSeeds = 4;
    private const double WagonMinPassableStripMetres = 1.25; // 10 × 12.5 cm cubes (wagon width is 1.2 m)

    private sealed record CachedSeedData(
        LandFields Fields,
        LandMap Map,
        ChaosSite[] Sites,
        ChaosSitePad[] Pads,
        Vector3[] PrimaryRoadPoints,
        ChaosRoadSegment[] Roads,
        ChaosBridgeCrossing[] Bridges,
        Dictionary<(int X, int Z), int[]> RoadGrid,
        double PrimaryRoadLength,
        double PrimaryRoadMaxGrade,
        int RedgateQuarterTurns,
        int NorthbankQuarterTurns,
        double WestGateOutboundMetres,
        double WestGateReturnMetres,
        ChaosStructures Structures);

    private static readonly object SeedCacheLock = new();
    private static readonly Dictionary<ulong, CachedSeedData> SeedCache = [];
    private static readonly Queue<ulong> SeedCacheOrder = [];

    private readonly ChaosSite[] sites;
    private readonly ChaosSitePad[] pads;
    private readonly Vector3[] primaryRoadPoints;
    private readonly ChaosRoadSegment[] roads;
    private readonly ChaosBridgeCrossing[] bridges;
    private readonly Dictionary<(int X, int Z), int[]> roadGrid;
    private readonly ChaosStructures structures;

    // Single source of truth for 12.5 cm voxel edits (craters, wall breaches, blasted/destroyed bridge decks).
    private readonly object editLock = new();
    private readonly Dictionary<(int X, int Y, int Z), ushort> voxelEdits = [];
    private readonly Dictionary<(int Cx, int Cy, int Cz), Dictionary<(int Lx, int Ly, int Lz), ushort>> chunkEdits = [];
    private readonly Dictionary<(int Cx, int Cy, int Cz), byte[]> packedChunkCache = [];
    private readonly Dictionary<(int Cx, int Cz), (int MinY, int MaxY)> columnEditYBounds = [];
    private readonly Dictionary<(int Cx, int Cz), int> editColumnCounts = [];
    private readonly Dictionary<int, bool> bridgePassableCache = [];
    private volatile bool hasVoxelEdits;
    private long editVersion;

    private ChaosLand(ulong seed, LandFields fields)
    {
        Seed = seed;
        Fields = fields;
        Map = ChaosLandRecipe.MakeMap(fields, seed);
        sites = ChooseSites(Map, seed);
        pads = BuildSitePads(sites);
        (primaryRoadPoints, roads, bridges, PrimaryRoadLength, PrimaryRoadMaxGrade, RedgateQuarterTurns, NorthbankQuarterTurns, WestGateOutboundMetres, WestGateReturnMetres) =
            BuildRoutedPrimaryRoad(Map, sites, pads, seed);
        roadGrid = IndexRoadSegments(roads);
        structures = BuildStructures(Map, sites, RedgateQuarterTurns, NorthbankQuarterTurns, roads);
    }

    private ChaosLand(ulong seed, CachedSeedData cached)
    {
        Seed = seed;
        Fields = cached.Fields;
        Map = cached.Map;
        sites = cached.Sites;
        pads = cached.Pads;
        primaryRoadPoints = cached.PrimaryRoadPoints;
        roads = cached.Roads;
        bridges = cached.Bridges;
        roadGrid = cached.RoadGrid;
        PrimaryRoadLength = cached.PrimaryRoadLength;
        PrimaryRoadMaxGrade = cached.PrimaryRoadMaxGrade;
        RedgateQuarterTurns = cached.RedgateQuarterTurns;
        NorthbankQuarterTurns = cached.NorthbankQuarterTurns;
        WestGateOutboundMetres = cached.WestGateOutboundMetres;
        WestGateReturnMetres = cached.WestGateReturnMetres;
        structures = cached.Structures.CloneForInstance();
    }

    /// <summary>Generates a fresh country from <paramref name="seed"/> (reusing bounded cached fields/routing/structures per seed; mutable cube edits are per instance).</summary>
    internal static ChaosLand Generate(ulong seed)
    {
        lock (SeedCacheLock)
        {
            if (SeedCache.TryGetValue(seed, out CachedSeedData? hit))
                return new ChaosLand(seed, hit);
        }

        LandFields f = ChaosLandRecipe.MakeFields(seed);
        LandMap m = ChaosLandRecipe.MakeMap(f, seed);
        ChaosSite[] st = ChooseSites(m, seed);
        ChaosSitePad[] pd = BuildSitePads(st);
        (Vector3[] pts, ChaosRoadSegment[] rds, ChaosBridgeCrossing[] br, double len, double grade, int redQ, int northQ, double wgOut, double wgBack) =
            BuildRoutedPrimaryRoad(m, st, pd, seed);
        ChaosStructures str = BuildStructures(m, st, redQ, northQ, rds);
        CachedSeedData built = new(f, m, st, pd, pts, rds, br, IndexRoadSegments(rds), len, grade, redQ, northQ, wgOut, wgBack, str);

        lock (SeedCacheLock)
        {
            if (SeedCache.TryGetValue(seed, out CachedSeedData? existing))
                return new ChaosLand(seed, existing);
            while (SeedCache.Count >= MaxCachedSeeds && SeedCacheOrder.TryDequeue(out ulong oldest))
                SeedCache.Remove(oldest);
            SeedCache[seed] = built;
            SeedCacheOrder.Enqueue(seed);
        }
        return new ChaosLand(seed, built);
    }

    /// <summary>Restores the exact same country from saved <see cref="LandFields"/>.</summary>
    internal static ChaosLand FromFields(ulong seed, LandFields fields) => new(seed, fields);

    internal ulong Seed { get; }
    internal LandFields Fields { get; }
    internal LandMap Map { get; }
    internal LandGrid Grid => Fields.Grid;
    internal double SeaLevel => Map.Heights.WaterLevel;

    internal IReadOnlyList<ChaosSite> Sites => sites;
    internal IReadOnlyList<ChaosSitePad> SitePads => pads;
    internal IReadOnlyList<Vector3> PrimaryRoadPoints => primaryRoadPoints;
    internal IReadOnlyList<ChaosRoadSegment> RoadSegments => roads;
    internal IReadOnlyList<ChaosBridgeCrossing> Bridges => bridges;
    internal ChaosStructures Structures => structures;
    internal double PrimaryRoadLength { get; }
    internal double PrimaryRoadMaxGrade { get; }
    internal int RedgateQuarterTurns { get; }
    internal int NorthbankQuarterTurns { get; }
    internal double WestGateOutboundMetres { get; }
    internal double WestGateReturnMetres { get; }

    internal ChaosSite Redgate => sites[0];
    internal ChaosSite Northbank => sites[1];
    internal bool HasVoxelEdits => hasVoxelEdits;
    internal long EditVersion => Volatile.Read(ref editVersion);

    internal int RecordedEditCount
    {
        get
        {
            if (!hasVoxelEdits) return 0;
            lock (editLock) return voxelEdits.Count;
        }
    }

    internal IReadOnlyList<int> DestroyedBridges
    {
        get
        {
            List<int> broken = [];
            foreach (ChaosBridgeCrossing b in bridges)
                if (!IsBridgePassable(b.Index)) broken.Add(b.Index);
            return broken;
        }
    }

    /// <summary>Records 12.5 cm voxel edits (from blasts or bridge destruction) and invalidates bridge passability cache.</summary>
    internal void SetVoxelEdits(ReadOnlySpan<(int X, int Y, int Z, ushort Slot)> edits)
    {
        if (edits.IsEmpty) return;
        lock (editLock)
        {
            foreach ((int vx, int vy, int vz, ushort slot) in edits)
            {
                int cx = FloorDiv(vx, 32), cy = FloorDiv(vy, 32), cz = FloorDiv(vz, 32);
                if (!voxelEdits.ContainsKey((vx, vy, vz)))
                    editColumnCounts[(cx, cz)] = editColumnCounts.TryGetValue((cx, cz), out int c) ? c + 1 : 1;
                voxelEdits[(vx, vy, vz)] = slot;

                (int Cx, int Cy, int Cz) ck = (cx, cy, cz);
                if (!chunkEdits.TryGetValue(ck, out Dictionary<(int, int, int), ushort>? cells))
                    chunkEdits[ck] = cells = [];
                cells[(vx - cx * 32, vy - cy * 32, vz - cz * 32)] = slot;
                packedChunkCache.Remove(ck);

                if (columnEditYBounds.TryGetValue((cx, cz), out (int MinY, int MaxY) bounds))
                    columnEditYBounds[(cx, cz)] = (Math.Min(bounds.MinY, cy), Math.Max(bounds.MaxY, cy));
                else
                    columnEditYBounds[(cx, cz)] = (cy, cy);
            }
            hasVoxelEdits = voxelEdits.Count > 0;
            bridgePassableCache.Clear();
            Interlocked.Increment(ref editVersion);
        }
    }

    /// <summary>Removes 12.5 cm voxel edits (restoring original authored ground/structure cubes) and invalidates bridge passability cache.</summary>
    internal void ClearVoxelEdits(ReadOnlySpan<(int X, int Y, int Z)> coords)
    {
        if (coords.IsEmpty) return;
        lock (editLock)
        {
            foreach ((int vx, int vy, int vz) in coords)
            {
                if (!voxelEdits.Remove((vx, vy, vz))) continue;
                int cx = FloorDiv(vx, 32), cy = FloorDiv(vy, 32), cz = FloorDiv(vz, 32);
                if (editColumnCounts.TryGetValue((cx, cz), out int c))
                {
                    if (c <= 1)
                    {
                        editColumnCounts.Remove((cx, cz));
                        columnEditYBounds.Remove((cx, cz));
                    }
                    else
                    {
                        editColumnCounts[(cx, cz)] = c - 1;
                    }
                }

                (int Cx, int Cy, int Cz) ck = (cx, cy, cz);
                if (chunkEdits.TryGetValue(ck, out Dictionary<(int, int, int), ushort>? cells))
                {
                    cells.Remove((vx - cx * 32, vy - cy * 32, vz - cz * 32));
                    packedChunkCache.Remove(ck);
                    if (cells.Count == 0) chunkEdits.Remove(ck);
                }
            }
            hasVoxelEdits = voxelEdits.Count > 0;
            bridgePassableCache.Clear();
            Interlocked.Increment(ref editVersion);
        }
    }

    /// <summary>Expands a 12.5 cm chunk column's vertical chunk range if persistent edits exist in it.</summary>
    internal void ExpandColumnEditYBounds(int colX, int colZ, ref int lowChunkY, ref int highChunkY)
    {
        if (!hasVoxelEdits) return;
        lock (editLock)
        {
            if (columnEditYBounds.TryGetValue((colX, colZ), out (int minY, int maxY) bounds))
            {
                lowChunkY = Math.Min(lowChunkY, bounds.minY);
                highChunkY = Math.Max(highChunkY, bounds.maxY);
            }
        }
    }

    /// <summary>Replays all persistent 12.5 cm voxel edits into a prepared NearRing chunk column buffer.</summary>
    internal void ApplyChunkEditsToColumn(int colX, int colZ, int lowChunkY, int highChunkY, int chunkEdge, uint[] materials)
    {
        if (!hasVoxelEdits) return;
        int chunkVolume = chunkEdge * chunkEdge * chunkEdge;
        lock (editLock)
        {
            for (int cy = lowChunkY; cy <= highChunkY; cy++)
            {
                if (!chunkEdits.TryGetValue((colX, cy, colZ), out Dictionary<(int Lx, int Ly, int Lz), ushort>? edits)) continue;
                int chunkOffset = (cy - lowChunkY) * chunkVolume;
                foreach (((int ex, int ey, int ez), ushort slot) in edits)
                    materials[chunkOffset + (ez * chunkEdge + ey) * chunkEdge + ex] = slot;
            }
        }
    }

    /// <summary>Exports all recorded 12.5 cm voxel edits as packed 4-byte records, repacking only dirty chunks.</summary>
    internal ChunkEditsSave[] ExportChunkEdits()
    {
        if (!hasVoxelEdits) return [];
        lock (editLock)
        {
            if (chunkEdits.Count == 0) return [];
            ChunkEditsSave[] result = new ChunkEditsSave[chunkEdits.Count];
            int idx = 0;
            foreach (((int cx, int cy, int cz) key, Dictionary<(int Lx, int Ly, int Lz), ushort> cells) in chunkEdits)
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

    /// <summary>Restores packed per-chunk 12.5 cm voxel edits once into this land.</summary>
    internal void ImportChunkEdits(IReadOnlyList<ChunkEditsSave>? chunks)
    {
        if (chunks is null || chunks.Count == 0) return;
        lock (editLock)
        {
            foreach (ChunkEditsSave chunk in chunks)
            {
                byte[] packed = chunk.Packed;
                int count = packed.Length / 4;
                if (count == 0) continue;

                (int Cx, int Cy, int Cz) ck = (chunk.X, chunk.Y, chunk.Z);
                if (!chunkEdits.TryGetValue(ck, out Dictionary<(int Lx, int Ly, int Lz), ushort>? cells))
                    chunkEdits[ck] = cells = new Dictionary<(int, int, int), ushort>(count);

                int added = 0;
                for (int i = 0; i < count; i++)
                {
                    int o = i * 4;
                    ushort local = BinaryPrimitives.ReadUInt16LittleEndian(packed.AsSpan(o, 2));
                    ushort slot = BinaryPrimitives.ReadUInt16LittleEndian(packed.AsSpan(o + 2, 2));
                    int lx = local & 31;
                    int ly = (local >> 5) & 31;
                    int lz = (local >> 10) & 31;
                    cells[(lx, ly, lz)] = slot;
                    (int vx, int vy, int vz) = (chunk.X * 32 + lx, chunk.Y * 32 + ly, chunk.Z * 32 + lz);
                    if (!voxelEdits.ContainsKey((vx, vy, vz))) added++;
                    voxelEdits[(vx, vy, vz)] = slot;
                }

                if (added > 0)
                    editColumnCounts[(chunk.X, chunk.Z)] = editColumnCounts.TryGetValue((chunk.X, chunk.Z), out int c) ? c + added : added;

                packedChunkCache[ck] = [.. packed];
                if (columnEditYBounds.TryGetValue((chunk.X, chunk.Z), out (int MinY, int MaxY) bounds))
                    columnEditYBounds[(chunk.X, chunk.Z)] = (Math.Min(bounds.MinY, chunk.Y), Math.Max(bounds.MaxY, chunk.Y));
                else
                    columnEditYBounds[(chunk.X, chunk.Z)] = (chunk.Y, chunk.Y);
            }
            hasVoxelEdits = voxelEdits.Count > 0;
            bridgePassableCache.Clear();
            Interlocked.Increment(ref editVersion);
        }
    }

    /// <summary>Whether the 12.5 cm road surface around (wx, wz) has been blasted down into a crater deep enough to stop a wagon (&gt;= 0.5 m).</summary>
    internal bool IsRoadCratered(double wx, double wz, double roadY)
    {
        if (!hasVoxelEdits) return false;
        const double pitch = ChaosVoxelPitch.Medium;
        int cx = (int)Math.Floor(wx / pitch);
        int cz = (int)Math.Floor(wz / pitch);
        int topVy = ChaosVoxelPitch.ToVoxelY(roadY, (float)pitch) - 1;
        lock (editLock)
        {
            for (int dz = -3; dz <= 3; dz += 3)
            for (int dx = -3; dx <= 3; dx += 3)
            {
                int clearedDepth = 0;
                for (int d = 0; d < 4; d++)
                {
                    if (voxelEdits.TryGetValue((cx + dx, topVy - d, cz + dz), out ushort slot) && slot == 0)
                        clearedDepth++;
                    else
                        break;
                }
                if (clearedDepth >= 4) return true; // >= 0.5 m sheer drop right in the wheel path
            }
            return false;
        }
    }

    /// <summary>Whether 12.5 cm world voxel (vx, vy, vz) has been cleared to air by a blast or bridge collapse.</summary>
    internal bool IsVoxelCleared(int vx, int vy, int vz)
    {
        if (!hasVoxelEdits) return false;
        lock (editLock)
            return voxelEdits.TryGetValue((vx, vy, vz), out ushort slot) && slot == 0;
    }

    /// <summary>Whether any recorded 12.5 cm voxel edits overlap the horizontal world box [minX..maxX] × [minZ..maxZ].</summary>
    internal bool HasEditsInArea(double minX, double maxX, double minZ, double maxZ)
    {
        if (!hasVoxelEdits) return false;
        int cMinX = FloorDiv((int)Math.Floor(minX / ChaosVoxelPitch.Medium), 32);
        int cMaxX = FloorDiv((int)Math.Floor(maxX / ChaosVoxelPitch.Medium), 32);
        int cMinZ = FloorDiv((int)Math.Floor(minZ / ChaosVoxelPitch.Medium), 32);
        int cMaxZ = FloorDiv((int)Math.Floor(maxZ / ChaosVoxelPitch.Medium), 32);
        lock (editLock)
        {
            for (int cz = cMinZ; cz <= cMaxZ; cz++)
            for (int cx = cMinX; cx <= cMaxX; cx++)
                if (editColumnCounts.ContainsKey((cx, cz))) return true;
            return false;
        }
    }

    /// <summary>Whether a coarser mid/far voxel cell centred at (wx, wy, wz) has been carved open in 12.5 cm edits.</summary>
    internal bool IsCoarseCellCleared(double wx, double wy, double wz)
    {
        if (!hasVoxelEdits) return false;
        int vx = (int)Math.Floor(wx / ChaosVoxelPitch.Medium);
        int vy = (int)Math.Floor(wy / ChaosVoxelPitch.Medium);
        int vz = (int)Math.Floor(wz / ChaosVoxelPitch.Medium);
        lock (editLock)
            return voxelEdits.TryGetValue((vx, vy, vz), out ushort slot) && slot == 0;
    }

    /// <summary>Returns a snapshot of all recorded 12.5 cm voxel edits (used to sync NearRing on country startup).</summary>
    internal (int X, int Y, int Z, ushort Slot)[] SnapshotEdits()
    {
        if (!hasVoxelEdits) return [];
        lock (editLock)
        {
            var result = new (int X, int Y, int Z, ushort Slot)[voxelEdits.Count];
            int i = 0;
            foreach (((int vx, int vy, int vz), ushort slot) in voxelEdits)
                result[i++] = (vx, vy, vz, slot);
            return result;
        }
    }

    /// <summary>
    /// One truth for bridge integrity: a bridge is passable while a contiguous intact deck strip at least
    /// <see cref="WagonMinPassableStripMetres"/> (1.25 m = 10 small cubes) wide runs across the entire river span.
    /// </summary>
    internal bool IsBridgePassable(int bridgeIndex)
    {
        if (bridgeIndex <= 0) return true;
        if (!hasVoxelEdits) return true;
        lock (editLock)
        {
            if (bridgePassableCache.TryGetValue(bridgeIndex, out bool cached))
                return cached;
            bool passable = ComputeBridgePassableLocked(bridgeIndex);
            bridgePassableCache[bridgeIndex] = passable;
            return passable;
        }
    }

    /// <summary>Clears actual 12.5 cm bridge deck &amp; parapet cubes across the middle of bridge <paramref name="bridgeIndex"/> and returns the cleared edits.</summary>
    internal (int X, int Y, int Z, ushort Slot)[] DestroyBridge(int bridgeIndex)
    {
        List<ChaosBridgeSpan> spans = [.. structures.BridgeSpans.Where(s => s.BridgeIndex == bridgeIndex)];
        if (spans.Count == 0) return [];

        // Target a 4 m cut around the span midpoint over the deepest river water (or middle span).
        ChaosBridgeSpan target = spans[spans.Count / 2];
        double bestDepth = double.NegativeInfinity;
        foreach (ChaosBridgeSpan sp in spans)
        {
            double mx = 0.5 * (sp.X0 + sp.X1), mz = 0.5 * (sp.Z0 + sp.Z1);
            Ground g = Map.At(mx, mz);
            double depth = g.InRiver ? g.RiverSurface - g.Elevation : double.NegativeInfinity;
            if (depth > bestDepth)
            {
                bestDepth = depth;
                target = sp;
            }
        }

        double cx = 0.5 * (target.X0 + target.X1);
        double cz = 0.5 * (target.Z0 + target.Z1);
        double cy = 0.5 * (target.Y0 + target.Y1);
        double pitch = ChaosVoxelPitch.Medium;
        double cutHalfAlong = 2.0;
        double cutReach = Math.Max(cutHalfAlong, target.HalfWidth) + 0.5;

        int vx0 = (int)Math.Floor((cx - cutReach) / pitch);
        int vx1 = (int)Math.Ceiling((cx + cutReach) / pitch);
        int vz0 = (int)Math.Floor((cz - cutReach) / pitch);
        int vz1 = (int)Math.Ceiling((cz + cutReach) / pitch);
        int vy0 = (int)Math.Floor((cy - target.DeckThickness - 0.25) / pitch);
        int vy1 = (int)Math.Ceiling((cy + target.ParapetHeight + 0.25) / pitch);

        double dx = target.X1 - target.X0, dz = target.Z1 - target.Z0;
        double len = Math.Sqrt(dx * dx + dz * dz);
        double ux = len > 1e-6 ? dx / len : 1, uz = len > 1e-6 ? dz / len : 0;

        List<(int X, int Y, int Z, ushort Slot)> cleared = [];
        for (int vz = vz0; vz <= vz1; vz++)
        {
            double wz = (vz + 0.5) * pitch;
            for (int vx = vx0; vx <= vx1; vx++)
            {
                double wx = (vx + 0.5) * pitch;
                double along = Math.Abs((wx - cx) * ux + (wz - cz) * uz);
                double across = Math.Abs(-(wx - cx) * uz + (wz - cz) * ux);
                if (along > cutHalfAlong || across > target.HalfWidth + 0.25) continue;
                for (int vy = vy0; vy <= vy1; vy++)
                {
                    double wy = (vy + 0.5) * pitch;
                    if (structures.SampleAt(wx, wy, wz) != 0)
                        cleared.Add((vx, vy, vz, 0));
                }
            }
        }

        var array = cleared.ToArray();
        SetVoxelEdits(array);
        return array;
    }

    /// <summary>Restores any cleared 12.5 cm deck cubes along bridge <paramref name="bridgeIndex"/> and returns the restored voxel coordinates.</summary>
    internal (int X, int Y, int Z)[] RestoreBridge(int bridgeIndex)
    {
        List<ChaosBridgeSpan> spans = [.. structures.BridgeSpans.Where(s => s.BridgeIndex == bridgeIndex)];
        if (spans.Count == 0 || !hasVoxelEdits) return [];

        double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
        double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        foreach (ChaosBridgeSpan sp in spans)
        {
            double r = sp.HalfWidth + 0.5;
            minX = Math.Min(minX, Math.Min(sp.X0, sp.X1) - r);
            maxX = Math.Max(maxX, Math.Max(sp.X0, sp.X1) + r);
            minZ = Math.Min(minZ, Math.Min(sp.Z0, sp.Z1) - r);
            maxZ = Math.Max(maxZ, Math.Max(sp.Z0, sp.Z1) + r);
            minY = Math.Min(minY, Math.Min(sp.Y0, sp.Y1) - sp.DeckThickness - 0.5);
            maxY = Math.Max(maxY, Math.Max(sp.Y0, sp.Y1) + sp.ParapetHeight + 0.5);
        }

        double pitch = ChaosVoxelPitch.Medium;
        int vx0 = (int)Math.Floor(minX / pitch), vx1 = (int)Math.Ceiling(maxX / pitch);
        int vy0 = (int)Math.Floor(minY / pitch), vy1 = (int)Math.Ceiling(maxY / pitch);
        int vz0 = (int)Math.Floor(minZ / pitch), vz1 = (int)Math.Ceiling(maxZ / pitch);

        List<(int X, int Y, int Z)> toRestore = [];
        lock (editLock)
        {
            foreach ((int vx, int vy, int vz) coord in voxelEdits.Keys)
            {
                if (coord.vx >= vx0 && coord.vx <= vx1 && coord.vy >= vy0 && coord.vy <= vy1 && coord.vz >= vz0 && coord.vz <= vz1)
                    toRestore.Add(coord);
            }
        }
        var array = toRestore.ToArray();
        ClearVoxelEdits(array);
        return array;
    }

    /// <summary>Whether bridge <paramref name="bridgeIndex"/> has no intact wagon-width deck strip across its span.</summary>
    internal bool IsBridgeDestroyed(int bridgeIndex) => bridgeIndex > 0 && !IsBridgePassable(bridgeIndex);

    private bool ComputeBridgePassableLocked(int bridgeIndex)
    {
        const double pitch = ChaosVoxelPitch.Medium;
        const int requiredContiguous = 10; // 10 × 0.125 m = 1.25 m (>= 1.2 m wagon width)

        foreach (ChaosBridgeSpan span in structures.BridgeSpans)
        {
            if (span.BridgeIndex != bridgeIndex) continue;
            double dx = span.X1 - span.X0, dz = span.Z1 - span.Z0;
            double len = Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-3) continue;
            double ux = dx / len, uz = dz / len;
            double px = -uz, pz = ux;

            double halfUsable = Math.Max(0.75, span.HalfWidth - span.ParapetWidth - 0.125);
            int halfSteps = (int)Math.Floor(halfUsable / pitch);
            double margin = Math.Min(0.25, len * 0.25);
            double scanLen = Math.Max(0, len - 2.0 * margin);
            int slices = Math.Max(1, (int)Math.Ceiling(scanLen / 0.25));

            for (int s = 0; s <= slices; s++)
            {
                double along = scanLen > 0 ? margin + scanLen * s / slices : len * 0.5;
                double t = along / len;
                double sx = span.X0 + dx * t;
                double sz = span.Z0 + dz * t;
                double deckY = span.Y0 + (span.Y1 - span.Y0) * t;
                int vyTop = (int)Math.Floor((deckY - 0.01) / pitch);
                int vyBot = (int)Math.Floor((deckY - span.DeckThickness + 0.01) / pitch);

                int bestRun = 0, run = 0;
                for (int u = -halfSteps; u <= halfSteps; u++)
                {
                    double wx = sx + px * (u * pitch);
                    double wz = sz + pz * (u * pitch);
                    int vx = (int)Math.Floor(wx / pitch);
                    int vz = (int)Math.Floor(wz / pitch);

                    bool cellSolid = false;
                    for (int vy = vyBot; vy <= vyTop; vy++)
                    {
                        if (voxelEdits.TryGetValue((vx, vy, vz), out ushort edited))
                        {
                            if (edited != 0) { cellSolid = true; break; }
                        }
                        else if (structures.SampleAt((vx + 0.5) * pitch, (vy + 0.5) * pitch, (vz + 0.5) * pitch) != 0)
                        {
                            cellSolid = true;
                            break;
                        }
                    }

                    if (cellSolid)
                    {
                        run++;
                        if (run > bestRun) bestRun = run;
                    }
                    else
                    {
                        run = 0;
                    }
                }

                if (bestRun < requiredContiguous)
                    return false;
            }
        }
        return true;
    }

    private static ChaosStructures BuildStructures(LandMap map, ChaosSite[] sites, int redgateQ, int northbankQ, ChaosRoadSegment[] roads)
    {
        if (sites.Length < 2)
            return new ChaosStructures(Vector3.Zero, 0, Vector3.Zero, 0, roads, (x, z) => map.At(x, z).Elevation);
        Vector3 redOrigin = new((float)sites[0].X, (float)sites[0].Elevation, (float)sites[0].Z);
        Vector3 northOrigin = new((float)sites[1].X, (float)sites[1].Elevation, (float)sites[1].Z);
        return new ChaosStructures(redOrigin, redgateQ, northOrigin, northbankQ, roads, (x, z) => map.At(x, z).Elevation);
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (value - divisor + 1) / divisor;

    /// <summary>Returns the elevation somebody stands on at (x, z): intact bridge deck if present, otherwise ground surface.</summary>
    internal double StandHeightAt(double x, double z) => ColumnAt(x, z).StandY;

    /// <summary>Returns the walkable ground elevation (including site pads, graded roads, and intact bridge decks) at (x, z).</summary>
    internal double HeightAt(double x, double z) => StandHeightAt(x, z);

    /// <summary>
    /// Fast chunk-grid sampler for small-cube voxel realization: pre-filters site pads and road segments by the chunk
    /// bounds and computes local slope from adjacent sampled cells instead of extra map lookups.
    /// <paramref name="columns"/> must have length <c>size * size</c> (indexed <c>z * size + x</c>).
    /// </summary>
    internal void SampleChunkColumns(double originX, double originZ, double step, int size, Span<ChaosColumn> columns, out double minHaloY)
    {
        int gridSize = size + 2;
        double[] rawY = new double[gridSize * gridSize];
        Ground[] grounds = new Ground[size * size];

        // Sample natural height over a 1-cell halo so slope and cliff skirts need zero extra map calls.
        for (int gz = 0; gz < gridSize; gz++)
        {
            double wz = originZ + (gz - 1) * step;
            int row = gz * gridSize;
            for (int gx = 0; gx < gridSize; gx++)
            {
                double wx = originX + (gx - 1) * step;
                Ground g = Map.At(wx, wz);
                rawY[row + gx] = NaturalHeight(g, wx, wz);
                if (gx >= 1 && gx <= size && gz >= 1 && gz <= size)
                    grounds[(gz - 1) * size + (gx - 1)] = g;
            }
        }

        double minX = originX - step, maxX = originX + size * step;
        double minZ = originZ - step, maxZ = originZ + size * step;

        List<ChaosSitePad>? activePads = null;
        foreach (ChaosSitePad pad in pads)
        {
            double reach = pad.Radius + pad.BlendWidth;
            if (pad.X + reach < minX || pad.X - reach > maxX || pad.Z + reach < minZ || pad.Z - reach > maxZ) continue;
            (activePads ??= []).Add(pad);
        }

        List<ChaosRoadSegment>? activeRoads = CollectRoadSegments(minX, maxX, minZ, maxZ);

        double haloMin = double.PositiveInfinity;
        for (int i = 0; i < gridSize; i++)
        {
            haloMin = Math.Min(haloMin, rawY[i]);
            haloMin = Math.Min(haloMin, rawY[(gridSize - 1) * gridSize + i]);
            haloMin = Math.Min(haloMin, rawY[i * gridSize]);
            haloMin = Math.Min(haloMin, rawY[i * gridSize + (gridSize - 1)]);
        }
        minHaloY = haloMin;

        double invSpan = 1.0 / (2.0 * step);
        for (int z = 0; z < size; z++)
        {
            double wz = originZ + z * step;
            int gRow = (z + 1) * gridSize;
            int outRow = z * size;
            for (int x = 0; x < size; x++)
            {
                double wx = originX + x * step;
                Ground g = grounds[outRow + x];
                int center = gRow + x + 1;
                double surface = rawY[center];
                double dxH = (rawY[center + 1] - rawY[center - 1]) * invSpan;
                double dzH = (rawY[center + gridSize] - rawY[center - gridSize]) * invSpan;
                double slope = Math.Sqrt(dxH * dxH + dzH * dzH);
                double waterY = Math.Max(SeaLevel, Math.Max(g.RiverSurface, g.LakeSurface));

                bool onPad = false;
                bool suppressesRoad = false;
                ChaosTerrainMaterial? overrideTop = null;
                if (activePads is not null)
                {
                    foreach (ChaosSitePad pad in activePads)
                    {
                        double w = pad.WeightAt(wx, wz);
                        if (w <= 0) continue;
                        if (w < .999 && g.InRiver && waterY > surface) continue;
                        surface += (pad.Elevation - surface) * w;
                        slope *= 1 - w;
                        if (w >= .999)
                        {
                            onPad = true;
                            if (pad.SuppressesRoad) suppressesRoad = true;
                            overrideTop = pad.Surface;
                        }
                    }
                }

                bool onRoad = false;
                bool onBridge = false;
                double? bridgeDeckY = null;
                int bridgeIndex = 0;
                if (!suppressesRoad && activeRoads is not null)
                {
                    if (SampleBestRoad(activeRoads, wx, wz, out double bestW, out double bestY, out ChaosRoadSegment? bestSeg))
                    {
                        bool intactBridge = bestSeg!.IsBridge && !IsBridgeDestroyed(bestSeg.BridgeIndex);
                        if (bestSeg.IsBridge)
                        {
                            if (intactBridge && bestW >= .95)
                            {
                                // Keep the river's own bed and water underneath; expose the deck separately so bridges are not dams.
                                onRoad = true;
                                onBridge = true;
                                bridgeDeckY = ChaosVoxelPitch.Snap(bestY, ChaosVoxelPitch.Medium);
                                bridgeIndex = bestSeg.BridgeIndex;
                                if (waterY <= surface)
                                {
                                    surface += (bestY - surface) * bestW;
                                    overrideTop = bestSeg.Surface;
                                }
                                slope *= 1 - .7 * bestW;
                            }
                            else if (intactBridge && waterY <= surface)
                            {
                                surface += (bestY - surface) * bestW;
                                slope *= 1 - .7 * bestW;
                            }
                        }
                        else
                        {
                            surface += (bestY - surface) * bestW;
                            slope *= 1 - .7 * bestW;
                            if (bestW >= .95)
                            {
                                onRoad = true;
                                overrideTop = bestSeg.Surface;
                            }
                        }
                    }
                }

                ChaosWaterKind waterKind = waterY > surface
                    ? (g.InLake ? ChaosWaterKind.Lake : g.InRiver ? ChaosWaterKind.River : ChaosWaterKind.Sea)
                    : ChaosWaterKind.None;

                Biome biome = Biomes.Of(g.Temperature, g.Moisture, g.Rock, new());
                double hardness = Rock.Hardness(Seed, wx, wz, ChaosLandRecipe.RockRules);
                double solubility = Rock.Solubility(Seed, wx, wz, ChaosLandRecipe.RockRules);
                RockKind rockKind = Rock.Kind(hardness, solubility, ChaosLandRecipe.RockRules);
                ChaosTerrainMaterial bedrock = BedrockFor(rockKind);

                ChaosTerrainMaterial top;
                ChaosTerrainMaterial subsurface;
                double soilDepth;

                if (overrideTop is ChaosTerrainMaterial authored)
                {
                    top = authored;
                    subsurface = ChaosTerrainMaterial.Gravel;
                    soilDepth = 1.0;
                }
                else if (waterKind == ChaosWaterKind.River)
                {
                    top = ChaosTerrainMaterial.Riverbed;
                    subsurface = ChaosTerrainMaterial.Gravel;
                    soilDepth = .6;
                }
                else if (waterKind != ChaosWaterKind.None)
                {
                    top = ChaosTerrainMaterial.Sand;
                    subsurface = ChaosTerrainMaterial.Clay;
                    soilDepth = .8;
                }
                else if (g.Rock >= .55 || slope >= .65)
                {
                    top = bedrock;
                    subsurface = bedrock;
                    soilDepth = 0;
                }
                else if (surface <= SeaLevel + SandBand && !g.InRiver)
                {
                    top = ChaosTerrainMaterial.Sand;
                    subsurface = ChaosTerrainMaterial.Sand;
                    soilDepth = 1.4;
                }
                else
                {
                    (top, subsurface, soilDepth) = BiomeStrata(biome, g.Rock, slope);
                }

                columns[outRow + x] = new ChaosColumn(
                    SurfaceY: surface,
                    WaterY: waterY,
                    WaterKind: waterKind,
                    Biome: biome,
                    RockKind: rockKind,
                    Slope: slope,
                    TopMaterial: top,
                    SubsurfaceMaterial: subsurface,
                    BedrockMaterial: bedrock,
                    SoilDepth: soilDepth,
                    IsOnSitePad: onPad,
                    IsOnRoad: onRoad,
                    IsOnBridge: onBridge,
                    BridgeDeckY: bridgeDeckY,
                    BridgeThickness: bridgeDeckY is not null ? BridgeDeckThicknessMetres : 0,
                    BridgeIndex: bridgeIndex);
            }
        }
    }

    /// <summary>
    /// Samples the full stratified terrain column at (x, z) for small-cube voxel realization,
    /// road draping, and gameplay queries. Thread-safe and allocation-free.
    /// </summary>
    internal ChaosColumn ColumnAt(double x, double z)
    {
        Ground g = Map.At(x, z);
        double surface = NaturalHeight(g, x, z);
        double waterY = Math.Max(SeaLevel, Math.Max(g.RiverSurface, g.LakeSurface));

        // Estimate local slope from finite differences on the natural terrain.
        double hx = NaturalHeight(Map.WithoutRivers(x + 2, z), x + 2, z);
        double hz = NaturalHeight(Map.WithoutRivers(x, z + 2), x, z + 2);
        double slope = Math.Sqrt(((hx - surface) * (hx - surface) + (hz - surface) * (hz - surface)) / 4.0);

        bool onPad = false;
        bool suppressesRoad = false;
        ChaosTerrainMaterial? overrideTop = null;
        foreach (ChaosSitePad pad in pads)
        {
            double w = pad.WeightAt(x, z);
            if (w <= 0) continue;
            if (w < .999 && g.InRiver && waterY > surface) continue;
            surface += (pad.Elevation - surface) * w;
            slope *= 1 - w;
            if (w >= .999)
            {
                onPad = true;
                if (pad.SuppressesRoad) suppressesRoad = true;
                overrideTop = pad.Surface;
            }
        }

        bool onRoad = false;
        bool onBridge = false;
        double? bridgeDeckY = null;
        int bridgeIndex = 0;
        if (!suppressesRoad && roadGrid.TryGetValue((RoadCell(x), RoadCell(z)), out int[]? cellSegments))
        {
            if (SampleBestRoad(cellSegments, x, z, out double bestW, out double bestY, out ChaosRoadSegment? bestSeg))
            {
                bool intactBridge = bestSeg!.IsBridge && !IsBridgeDestroyed(bestSeg.BridgeIndex);
                if (bestSeg.IsBridge)
                {
                    if (intactBridge && bestW >= .95)
                    {
                        onRoad = true;
                        onBridge = true;
                        bridgeDeckY = ChaosVoxelPitch.Snap(bestY, ChaosVoxelPitch.Medium);
                        bridgeIndex = bestSeg.BridgeIndex;
                        if (waterY <= surface)
                        {
                            surface += (bestY - surface) * bestW;
                            overrideTop = bestSeg.Surface;
                        }
                        slope *= 1 - .7 * bestW;
                    }
                    else if (intactBridge && waterY <= surface)
                    {
                        surface += (bestY - surface) * bestW;
                        slope *= 1 - .7 * bestW;
                    }
                }
                else
                {
                    surface += (bestY - surface) * bestW;
                    slope *= 1 - .7 * bestW;
                    if (bestW >= .95)
                    {
                        onRoad = true;
                        overrideTop = bestSeg.Surface;
                    }
                }
            }
        }

        ChaosWaterKind waterKind = waterY > surface
            ? (g.InLake ? ChaosWaterKind.Lake : g.InRiver ? ChaosWaterKind.River : ChaosWaterKind.Sea)
            : ChaosWaterKind.None;

        Biome biome = Biomes.Of(g.Temperature, g.Moisture, g.Rock, new());
        double hardness = Rock.Hardness(Seed, x, z, ChaosLandRecipe.RockRules);
        double solubility = Rock.Solubility(Seed, x, z, ChaosLandRecipe.RockRules);
        RockKind rockKind = Rock.Kind(hardness, solubility, ChaosLandRecipe.RockRules);
        ChaosTerrainMaterial bedrock = BedrockFor(rockKind);

        ChaosTerrainMaterial top;
        ChaosTerrainMaterial subsurface;
        double soilDepth;

        if (overrideTop is ChaosTerrainMaterial authored)
        {
            top = authored;
            subsurface = ChaosTerrainMaterial.Gravel;
            soilDepth = 1.0;
        }
        else if (waterKind == ChaosWaterKind.River)
        {
            top = ChaosTerrainMaterial.Riverbed;
            subsurface = ChaosTerrainMaterial.Gravel;
            soilDepth = .6;
        }
        else if (waterKind != ChaosWaterKind.None)
        {
            top = ChaosTerrainMaterial.Sand;
            subsurface = ChaosTerrainMaterial.Clay;
            soilDepth = .8;
        }
        else if (g.Rock >= .55 || slope >= .65)
        {
            top = bedrock;
            subsurface = bedrock;
            soilDepth = 0;
        }
        else if (surface <= SeaLevel + SandBand && !g.InRiver)
        {
            top = ChaosTerrainMaterial.Sand;
            subsurface = ChaosTerrainMaterial.Sand;
            soilDepth = 1.4;
        }
        else
        {
            (top, subsurface, soilDepth) = BiomeStrata(biome, g.Rock, slope);
        }

        return new ChaosColumn(
            SurfaceY: surface,
            WaterY: waterY,
            WaterKind: waterKind,
            Biome: biome,
            RockKind: rockKind,
            Slope: slope,
            TopMaterial: top,
            SubsurfaceMaterial: subsurface,
            BedrockMaterial: bedrock,
            SoilDepth: soilDepth,
            IsOnSitePad: onPad,
            IsOnRoad: onRoad,
            IsOnBridge: onBridge,
            BridgeDeckY: bridgeDeckY,
            BridgeThickness: bridgeDeckY is not null ? BridgeDeckThicknessMetres : 0,
            BridgeIndex: bridgeIndex);
    }

    /// <summary>Human-readable country description at (x, z).</summary>
    internal string CountryAt(double x, double z)
    {
        ChaosColumn col = ColumnAt(x, z);
        if (col.IsOnSitePad) return "in a settlement";
        if (col.IsOnBridge) return "on a bridge";
        if (col.IsOnRoad) return "on a road";
        if (col.IsUnderWater)
            return col.WaterKind switch
            {
                ChaosWaterKind.Lake => "in a lake",
                ChaosWaterKind.River => "in a river",
                _ => "in the sea",
            };
        if (col.TopMaterial == ChaosTerrainMaterial.Sand) return "on the shore";
        if (col.TopMaterial == col.BedrockMaterial) return "on bare rock";
        return col.Biome switch
        {
            Biome.IceField => "on ice",
            Biome.Tundra => "on the tundra",
            Biome.BorealForest => "in northern woods",
            Biome.ColdSteppe => "on highland steppe",
            Biome.TemperateForest => "in woodland",
            Biome.Grassland => "on grassland",
            Biome.Shrubland => "in scrubland",
            Biome.Desert => "in dry country",
            Biome.Rainforest => "in dense woodland",
            _ => "on rocky slopes",
        };
    }

    /// <summary>
    /// Returns the <see cref="Road"/> between Northbank and Redgate built from the exact same routed polyline
    /// (<see cref="PrimaryRoadPoints"/>) that grades <see cref="RoadSegments"/>, so convoys never drive beside their road.
    /// </summary>
    internal Road BuildPrimaryRoad(string name, string place, bool reverse = false, params IEnumerable<Gate> gates)
    {
        Vector3[] pts = reverse ? [.. primaryRoadPoints.Reverse()] : primaryRoadPoints;
        return new Road(name, place, pts, gates);
    }

    /// <summary>
    /// Builds a <see cref="Road"/> polyline between two sites for <c>RustyWorlds.Roads</c>.
    /// For Northbank &lt;-&gt; Redgate this returns the routed <see cref="BuildPrimaryRoad"/> directly.
    /// </summary>
    internal Road BuildRoad(string name, string place, ChaosSite from, ChaosSite to, double stepMetres = 64, params IEnumerable<Gate> gates)
    {
        if (sites.Length >= 2)
        {
            if (from.Id == Northbank.Id && to.Id == Redgate.Id)
                return BuildPrimaryRoad(name, place, reverse: false, gates);
            if (from.Id == Redgate.Id && to.Id == Northbank.Id)
                return BuildPrimaryRoad(name, place, reverse: true, gates);
        }

        double dx = to.X - from.X, dz = to.Z - from.Z;
        double dist = Math.Sqrt(dx * dx + dz * dz);
        int steps = Math.Max(2, (int)Math.Ceiling(dist / Math.Max(8, stepMetres)));
        List<Vector3> pts = new(steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            double x = from.X + dx * t, z = from.Z + dz * t;
            double y = HeightAt(x, z);
            pts.Add(new Vector3((float)x, (float)y, (float)z));
        }
        return new Road(name, place, pts, gates);
    }

    private double NaturalHeight(in Ground land, double x, double z)
    {
        if (land.InRiver) return land.Elevation;
        double rough = land.Uneven * LandNoise.Ease(SeaLevel, SeaLevel + 5, land.Elevation);
        if (rough <= 0) return land.Elevation;
        double bumps = HummockAmp * LandNoise.Gradient(Seed ^ HummockSalt, x / HummockWave, z / HummockWave)
            + LumpAmp * LandNoise.Gradient(Seed ^ LumpSalt, x / LumpWave, z / LumpWave);
        return land.Elevation + rough * bumps;
    }

    private static ChaosTerrainMaterial BedrockFor(RockKind kind) => kind switch
    {
        RockKind.Shale => ChaosTerrainMaterial.Shale,
        RockKind.Sandstone => ChaosTerrainMaterial.Sandstone,
        RockKind.Limestone => ChaosTerrainMaterial.Limestone,
        _ => ChaosTerrainMaterial.Granite,
    };

    private static (ChaosTerrainMaterial Top, ChaosTerrainMaterial Subsurface, double Depth) BiomeStrata(Biome biome, double rock, double slope)
    {
        double depthScale = Math.Clamp(1.0 - rock * .7 - slope * .6, .25, 1.0);
        return biome switch
        {
            Biome.IceField => (ChaosTerrainMaterial.Ice, ChaosTerrainMaterial.Ice, 2.0 * depthScale),
            Biome.Tundra => (ChaosTerrainMaterial.Snow, ChaosTerrainMaterial.Gravel, 1.0 * depthScale),
            Biome.BorealForest => (ChaosTerrainMaterial.ForestFloor, ChaosTerrainMaterial.Soil, 1.4 * depthScale),
            Biome.TemperateForest or Biome.Rainforest => (ChaosTerrainMaterial.ForestFloor, ChaosTerrainMaterial.Soil, 1.8 * depthScale),
            Biome.Grassland => (ChaosTerrainMaterial.Grass, ChaosTerrainMaterial.Soil, 1.8 * depthScale),
            Biome.ColdSteppe or Biome.Shrubland => (ChaosTerrainMaterial.Meadow, ChaosTerrainMaterial.Clay, 1.3 * depthScale),
            Biome.Desert => (ChaosTerrainMaterial.Sand, ChaosTerrainMaterial.Sandstone, 1.1 * depthScale),
            _ => (ChaosTerrainMaterial.Grass, ChaosTerrainMaterial.Soil, 1.2 * depthScale),
        };
    }

    private static ChaosSite[] ChooseSites(LandMap map, ulong seed)
    {
        LandGrid grid = map.Fields.Grid;
        double sea = map.Heights.WaterLevel;
        PlaceFinder<ChaosSite> finder = new(grid, seed, site => (site.X, site.Z));

        // Build candidate list from all habitable dry lowland/midland nodes.
        double[] suitability = new double[grid.Count];
        List<PlaceCandidate> candidates = [];
        for (int i = 0; i < grid.Count; i++)
        {
            Ground node = map.AtNode(i);
            if (node.Elevation <= sea + 2.0 || node.InLake) continue;
            // Prefer gentle, fertile, accessible terrain well below peak mountain ridges.
            double elevScore = 1.0 - LandNoise.Ease(sea + 55, sea + 140, node.Elevation);
            double rockPenalty = 1.0 - node.Rock;
            double roughPenalty = 1.0 - .6 * node.Uneven;
            double tempScore = LandNoise.Ease(.15, .45, node.Temperature) * (1.0 - .5 * LandNoise.Ease(.85, 1.0, node.Temperature));
            double moistureScore = .4 + .6 * LandNoise.Ease(.1, .5, node.Moisture);
            double score = elevScore * rockPenalty * roughPenalty * tempScore * moistureScore;
            suitability[i] = score;
            if (score >= .20) candidates.Add(new PlaceCandidate(i, Weight: 1, Within: 2));
        }

        bool IsDryAtPoint(int i)
        {
            Ground exact = map.At(grid.X(i), grid.Z(i));
            return exact.Elevation > sea + 1.5 && !exact.InLake && !exact.InRiver;
        }

        // 1. Redgate: central/southern stronghold (snapped to exact whole metres so 12.5 cm walls align with Atlas).
        finder.Choose(new PlaceRules<ChaosSite>
        {
            Most = 1,
            Good = i => suitability[i],
            LeastGood = .25,
            Fits = IsDryAtPoint,
            Chance = .08,
            Draw = 1,
        }, candidates, found =>
        {
            double sx = Math.Round(found.X, MidpointRounding.AwayFromZero);
            double sz = Math.Round(found.Z, MidpointRounding.AwayFromZero);
            return new ChaosSite("redgate", "Redgate", ChaosSiteKind.Stronghold, found.Node, sx, sz, SnapHeight(map, sx, sz), found.Good);
        });

        // 2. Northbank: major trade town separated by at least 1,000 m from Redgate.
        finder.Choose(new PlaceRules<ChaosSite>
        {
            Most = 1,
            Good = i => suitability[i],
            LeastGood = .22,
            Fits = IsDryAtPoint,
            Apart = _ => 1000,
            Chance = .08,
            Draw = 2,
        }, candidates, found =>
        {
            double sx = Math.Round(found.X, MidpointRounding.AwayFromZero);
            double sz = Math.Round(found.Z, MidpointRounding.AwayFromZero);
            return new ChaosSite("northbank", "Northbank", ChaosSiteKind.TradeTown, found.Node, sx, sz, SnapHeight(map, sx, sz), found.Good);
        });

        // 3. Outposts / villages spaced at least 750 m from existing settlements.
        string[] outpostNames = ["Millford", "Stonebridge", "Ashvale", "Highwatch"];
        int outpostIndex = 0;
        finder.Choose(new PlaceRules<ChaosSite>
        {
            Most = outpostNames.Length,
            Good = i => suitability[i],
            LeastGood = .20,
            Fits = IsDryAtPoint,
            Apart = _ => 750,
            Chance = .12,
            Draw = 3,
        }, candidates, found =>
        {
            string name = outpostNames[outpostIndex++];
            double sx = Math.Round(found.X, MidpointRounding.AwayFromZero);
            double sz = Math.Round(found.Z, MidpointRounding.AwayFromZero);
            return new ChaosSite(name.ToLowerInvariant(), name, ChaosSiteKind.Outpost, found.Node, sx, sz, SnapHeight(map, sx, sz), found.Good);
        });

        return [.. finder.Places];
    }

    private static double SnapHeight(LandMap map, double x, double z) =>
        Math.Round(map.At(x, z).Elevation, MidpointRounding.AwayFromZero);

    private static ChaosSitePad[] BuildSitePads(ChaosSite[] sites)
    {
        ChaosSitePad[] result = new ChaosSitePad[sites.Length];
        for (int i = 0; i < sites.Length; i++)
        {
            ChaosSite site = sites[i];
            double radius = site.Kind switch
            {
                ChaosSiteKind.Stronghold => 42,
                ChaosSiteKind.TradeTown => 30,
                _ => 16,
            };
            result[i] = new ChaosSitePad(
                site.Id, site.X, site.Z, radius, BlendWidth: 16, site.Elevation,
                SuppressesRoad: site.Kind != ChaosSiteKind.Outpost);
        }
        return result;
    }

    private static (
        Vector3[] Points,
        ChaosRoadSegment[] Segments,
        ChaosBridgeCrossing[] Bridges,
        double Length,
        double MaxGrade,
        int RedgateQuarterTurns,
        int NorthbankQuarterTurns,
        double WestGateOutboundMetres,
        double WestGateReturnMetres) BuildRoutedPrimaryRoad(LandMap map, ChaosSite[] sites, ChaosSitePad[] pads, ulong seed)
    {
        if (sites.Length < 2) return ([], [], [], 0, 0, 0, 0, 0, 0);
        ChaosSite redgate = sites[0], northbank = sites[1];
        double sea = map.Heights.WaterLevel;

        // 1. Route along a 16 m TrailGround grid avoiding seas, lakes, and steep cliffs while bridging rivers.
        LandGrid grid = LandGrid.For(ChaosLandRecipe.Size, RouteSpacingMetres, most: int.MaxValue);
        float[] heights = new float[grid.Count];
        TrailGround ground = new(grid, heights);
        Parallel.For(0, grid.Count, i =>
        {
            Ground g = map.At(grid.X(i), grid.Z(i));
            if (g.InLake || g.Elevation <= sea + 0.5)
            {
                ground.Closed[i] = true;
                heights[i] = (float)g.Elevation;
                return;
            }
            if (g.InRiver)
            {
                ground.Crossing[i] = TrailCrossing.Bridge;
                ground.CrossingCost[i] = 200f;
                heights[i] = (float)(Math.Max(g.RiverSurface, g.Elevation) + BridgeClearanceMetres);
                return;
            }
            heights[i] = (float)g.Elevation;
        });

        TrailPlace from = new("Northbank", northbank.X, northbank.Z);
        TrailPlace to = new("Redgate", redgate.X, redgate.Z);
        TrailRouter router = new(ground, new TrailSettings { Trodden = 1 });
        TrailRoute? route = router.Link(from, to);

        int northQ = 0, redQ = 0;
        List<(double X, double Z)> plan = [];
        if (route is not null)
        {
            (double X, double Z)[] smoothed = new TrailPaths(router.Network, seed, new TrailPathSettings { Strays = 3 }).Along(route.Nodes);
            ChaosSitePad redgatePad = pads[0], northbankPad = pads[1];

            // Find the initial corridor direction leaving Northbank and arriving at Redgate to pick quarter-turn orientations.
            int firstOut = 0;
            while (firstOut < smoothed.Length && Dist(smoothed[firstOut].X, smoothed[firstOut].Z, northbank.X, northbank.Z) <= northbankPad.Radius + 16.0)
                firstOut++;
            int lastOut = smoothed.Length - 1;
            while (lastOut >= firstOut && Dist(smoothed[lastOut].X, smoothed[lastOut].Z, redgate.X, redgate.Z) <= redgatePad.Radius + 16.0)
                lastOut--;

            (double nDirX, double nDirZ) = firstOut <= lastOut
                ? (smoothed[firstOut].X - northbank.X, smoothed[firstOut].Z - northbank.Z)
                : (redgate.X - northbank.X, redgate.Z - northbank.Z);
            (double rDirX, double rDirZ) = firstOut <= lastOut
                ? (smoothed[lastOut].X - redgate.X, smoothed[lastOut].Z - redgate.Z)
                : (northbank.X - redgate.X, northbank.Z - redgate.Z);

            // Northbank's South Arch opens along local +Z (0, 0, 1); Redgate's West Gate opens along local -X (-1, 0, 0).
            northQ = BestQuarterTurn(new(0, 0, 1), nDirX, nDirZ);
            redQ = BestQuarterTurn(new(-1, 0, 0), rDirX, rDirZ);

            (double nxExit, double nzExit) = TransformLocal(northbank, northQ, 0, 30);
            Vector3 nFwd = ChaosStructures.RotateQuarter(new(0, 0, 1), northQ);
            while (firstOut <= lastOut)
            {
                double vx = smoothed[firstOut].X - nxExit, vz = smoothed[firstOut].Z - nzExit;
                double d = Math.Sqrt(vx * vx + vz * vz);
                if (d < 8.0 || (vx * nFwd.X + vz * nFwd.Z) < 0.35 * d) firstOut++;
                else break;
            }

            (double rxApp, double rzApp) = TransformLocal(redgate, redQ, -42, 0);
            Vector3 rOut = ChaosStructures.RotateQuarter(new(-1, 0, 0), redQ);
            while (lastOut >= firstOut)
            {
                double vx = smoothed[lastOut].X - rxApp, vz = smoothed[lastOut].Z - rzApp;
                double d = Math.Sqrt(vx * vx + vz * vz);
                if (d < 8.0 || (vx * rOut.X + vz * rOut.Z) < 0.35 * d) lastOut--;
                else break;
            }

            // Leave Northbank from its depot loading yard cleanly through its 6 m South Arch to the pad edge.
            AppendPoint(plan, TransformLocal(northbank, northQ, 0, -6));
            AppendPoint(plan, TransformLocal(northbank, northQ, 0, 14));
            AppendPoint(plan, (nxExit, nzExit));
            for (int i = firstOut; i <= lastOut; i++)
                AppendDistinct(plan, smoothed[i].X, smoothed[i].Z);
            // Approach Redgate straight through its 6 m West Gate at local (-20, 0) to Redgate Granary's doorway at (4.5, -4).
            AppendPoint(plan, (rxApp, rzApp));
            AppendPoint(plan, TransformLocal(redgate, redQ, 1.5f, 0));
            AppendPoint(plan, TransformLocal(redgate, redQ, 4.5f, -4));
        }
        else
        {
            northQ = BestQuarterTurn(new(0, 0, 1), redgate.X - northbank.X, redgate.Z - northbank.Z);
            redQ = BestQuarterTurn(new(-1, 0, 0), northbank.X - redgate.X, northbank.Z - redgate.Z);
            AppendPoint(plan, TransformLocal(northbank, northQ, 0, -6));
            AppendPoint(plan, TransformLocal(northbank, northQ, 0, 14));
            (double nxExit, double nzExit) = TransformLocal(northbank, northQ, 0, 30);
            (double rxApp, double rzApp) = TransformLocal(redgate, redQ, -42, 0);
            double dx = rxApp - nxExit, dz = rzApp - nzExit;
            int steps = Math.Max(4, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / 32.0));
            for (int i = 0; i <= steps; i++)
                plan.Add((nxExit + dx * i / steps, nzExit + dz * i / steps));
            AppendPoint(plan, TransformLocal(redgate, redQ, 1.5f, 0));
            AppendPoint(plan, TransformLocal(redgate, redQ, 4.5f, -4));
        }

        // 2. Assign smooth, voxel-snapped deck heights and detect river bridge spans along the single polyline.
        int n = plan.Count;
        double[] rawY = new double[n];
        double[] minY = new double[n];
        double[] riverSurface = new double[n];
        bool[] inRiver = new bool[n];
        bool[] pinnedPad = new bool[n];
        for (int i = 0; i < n; i++)
        {
            double px = plan[i].X, pz = plan[i].Z;
            Ground g = map.At(px, pz);
            ChaosSitePad? insidePad = null;
            foreach (ChaosSitePad pad in pads)
                if (pad.SuppressesRoad && pad.WeightAt(px, pz) >= 0.999) { insidePad = pad; break; }

            if (insidePad is not null)
            {
                rawY[i] = insidePad.Elevation;
                minY[i] = insidePad.Elevation;
                pinnedPad[i] = true;
            }
            else if (i == 0)
            {
                rawY[i] = northbank.Elevation;
                minY[i] = northbank.Elevation;
                pinnedPad[i] = true;
            }
            else if (i == n - 1)
            {
                rawY[i] = redgate.Elevation;
                minY[i] = redgate.Elevation;
                pinnedPad[i] = true;
            }
            else if (g.InRiver && g.RiverSurface > g.Elevation)
            {
                inRiver[i] = true;
                riverSurface[i] = g.RiverSurface;
                double deck = Math.Max(g.RiverSurface + BridgeClearanceMetres, g.Elevation + 0.5);
                rawY[i] = deck;
                minY[i] = deck;
            }
            else
            {
                double h = Math.Max(sea + 0.5, g.Elevation);
                foreach (ChaosSitePad pad in pads)
                {
                    double w = pad.WeightAt(px, pz);
                    if (w <= 0) continue;
                    h += (pad.Elevation - h) * w;
                    if (w >= 0.999 && pad.SuppressesRoad)
                    {
                        h = pad.Elevation;
                        pinnedPad[i] = true;
                        break;
                    }
                }
                rawY[i] = h;
                minY[i] = pinnedPad[i] ? h : sea + 0.5;
            }
        }

        // Detect every segment that crosses flowing river water (sampling every ~2 m so narrow streams are never missed)
        // and lock its deck clearance BEFORE ramping.
        bool[] segIsBridge = new bool[n - 1];
        double[] segRiverY = new double[n - 1];
        double[] segHoriz = new double[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            double dx = plan[i + 1].X - plan[i].X, dz = plan[i + 1].Z - plan[i].Z;
            segHoriz[i] = Math.Sqrt(dx * dx + dz * dz);
            double waterY = Math.Max(
                inRiver[i] ? riverSurface[i] : double.NegativeInfinity,
                inRiver[i + 1] ? riverSurface[i + 1] : double.NegativeInfinity);
            bool crossesRiver = inRiver[i] || inRiver[i + 1];
            int samples = Math.Max(2, (int)Math.Ceiling(segHoriz[i] / 2.0));
            for (int s = 1; s < samples; s++)
            {
                double t = (double)s / samples;
                double sx = plan[i].X + dx * t, sz = plan[i].Z + dz * t;
                if (IsInsideAnyPad(pads, sx, sz)) continue;
                Ground sg = map.At(sx, sz);
                if (sg.InRiver && sg.RiverSurface > sg.Elevation)
                {
                    crossesRiver = true;
                    waterY = Math.Max(waterY, sg.RiverSurface);
                }
            }
            if (!crossesRiver) continue;

            double deckMin = waterY + BridgeClearanceMetres;
            if (i > 0 && !pinnedPad[i])
            {
                rawY[i] = Math.Max(rawY[i], deckMin);
                minY[i] = Math.Max(minY[i], deckMin);
            }
            if (i + 1 < n - 1 && !pinnedPad[i + 1])
            {
                rawY[i + 1] = Math.Max(rawY[i + 1], deckMin);
                minY[i + 1] = Math.Max(minY[i + 1], deckMin);
            }
            segIsBridge[i] = true;
            segRiverY[i] = waterY;
        }

        // Ramp bridge approaches and gentle vertical smoothing so no step becomes a cliff while decks stay >= river + 1 m.
        const double maxRampGrade = 0.09;
        double[] smoothedY = [.. rawY];
        for (int pass = 0; pass < 4; pass++)
        {
            // Lift approaches smoothly toward raised bridge decks from both banks (capped at 9% grade).
            for (int i = 1; i < n - 1; i++)
                if (!pinnedPad[i])
                    smoothedY[i] = Math.Max(smoothedY[i], smoothedY[i - 1] - segHoriz[i - 1] * maxRampGrade);
            for (int i = n - 2; i >= 1; i--)
                if (!pinnedPad[i])
                    smoothedY[i] = Math.Max(smoothedY[i], smoothedY[i + 1] - segHoriz[i] * maxRampGrade);

            // Smooth dry interior vertices while preserving minimum bridge deck clearances and flat settlement pads.
            double[] next = [.. smoothedY];
            for (int i = 1; i < n - 1; i++)
            {
                if (pinnedPad[i]) continue;
                double avg = 0.25 * smoothedY[i - 1] + 0.50 * smoothedY[i] + 0.25 * smoothedY[i + 1];
                next[i] = Math.Max(minY[i], avg);
            }
            smoothedY = next;
        }
        // Final bidirectional ramp clamp so every segment meets grade limits both uphill and downhill into pinned pads.
        const double maxDownGrade = 0.16;
        for (int i = 1; i < n - 1; i++)
            if (!pinnedPad[i])
                smoothedY[i] = Math.Max(minY[i], Math.Clamp(smoothedY[i], smoothedY[i - 1] - segHoriz[i - 1] * maxRampGrade, smoothedY[i - 1] + segHoriz[i - 1] * maxDownGrade));
        for (int i = n - 2; i >= 1; i--)
            if (!pinnedPad[i])
                smoothedY[i] = Math.Max(minY[i], Math.Clamp(smoothedY[i], smoothedY[i + 1] - segHoriz[i] * maxRampGrade, smoothedY[i + 1] + segHoriz[i] * maxDownGrade));

        Vector3[] points = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            double y = i == 0 ? northbank.Elevation
                : i == n - 1 ? redgate.Elevation
                : ChaosVoxelPitch.Snap(smoothedY[i], ChaosVoxelPitch.Medium);
            points[i] = new Vector3((float)plan[i].X, (float)y, (float)plan[i].Z);
        }

        // 3. Emit ChaosRoadSegments and coalesce river bridge spans from the exact same polyline points.
        ChaosRoadSegment[] segments = new ChaosRoadSegment[n - 1];
        List<ChaosBridgeCrossing> bridgeList = [];
        double totalLength = 0;
        double maxGrade = 0;
        int bridgeStart = -1;
        double bridgeStartDist = 0;
        double bridgeRiverMax = double.NegativeInfinity;
        double bridgeDeckMax = double.NegativeInfinity;
        int currentBridgeId = 0;

        for (int i = 0; i < n - 1; i++)
        {
            Vector3 a = points[i], b = points[i + 1];
            double horiz = Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Z - a.Z) * (b.Z - a.Z));
            double grade = horiz > 1e-3 ? Math.Abs(b.Y - a.Y) / horiz : 0;
            if (grade > maxGrade) maxGrade = grade;

            bool isBridge = segIsBridge[i];
            if (isBridge && bridgeStart < 0)
            {
                currentBridgeId = bridgeList.Count + 1;
                bridgeStart = i;
                bridgeStartDist = totalLength;
                bridgeRiverMax = segRiverY[i];
                bridgeDeckMax = Math.Max(a.Y, b.Y);
            }
            else if (isBridge)
            {
                bridgeRiverMax = Math.Max(bridgeRiverMax, segRiverY[i]);
                bridgeDeckMax = Math.Max(bridgeDeckMax, Math.Max(a.Y, b.Y));
            }
            else if (bridgeStart >= 0)
            {
                CloseBridge(i);
            }

            segments[i] = new ChaosRoadSegment(
                a.X, a.Z, a.Y,
                b.X, b.Z, b.Y,
                HalfWidth: isBridge ? 2.6 : 2.5,
                BlendWidth: isBridge ? 1.5 : 4.0,
                Surface: isBridge ? ChaosTerrainMaterial.RoadCobble : ChaosTerrainMaterial.RoadDirt,
                IsBridge: isBridge,
                BridgeIndex: isBridge ? currentBridgeId : 0);

            totalLength += horiz;
        }
        if (bridgeStart >= 0) CloseBridge(n - 1);

        // Redgate's local (-40, 0) -> (1.5, 0) -> (4.5, -4) places West Gate leaf (-20, 0) at 26.5 m from Granary doorway:
        // outbound halt 1 m outside leaf at (-21, 0) = totalLength - 27.5 m; return halt 1 m inside leaf at (-19, 0) = 25.5 m.
        double westGateOut = Math.Clamp(totalLength - 27.5, 1.0, Math.Max(1.0, totalLength - 1.0));
        double westGateBack = Math.Clamp(25.5, 1.0, Math.Max(1.0, totalLength - 1.0));

        return (points, segments, [.. bridgeList], totalLength, maxGrade, redQ, northQ, westGateOut, westGateBack);

        void CloseBridge(int endVertex)
        {
            Vector3 first = points[bridgeStart], last = points[endVertex];
            double span = totalLength - bridgeStartDist;
            bridgeList.Add(new ChaosBridgeCrossing(
                Index: currentBridgeId,
                X: 0.5 * (first.X + last.X),
                Z: 0.5 * (first.Z + last.Z),
                DeckY: bridgeDeckMax,
                RiverSurfaceY: bridgeRiverMax,
                WidthMetres: span,
                DistanceAlongRoad: bridgeStartDist + span * 0.5,
                StartAlongRoad: bridgeStartDist,
                EndAlongRoad: totalLength));
            bridgeStart = -1;
        }

        static int BestQuarterTurn(Vector3 localOutward, double targetDx, double targetDz)
        {
            int bestQ = 0;
            double bestDot = double.NegativeInfinity;
            for (int q = 0; q < 4; q++)
            {
                Vector3 dir = ChaosStructures.RotateQuarter(localOutward, q);
                double dot = dir.X * targetDx + dir.Z * targetDz;
                if (dot > bestDot)
                {
                    bestDot = dot;
                    bestQ = q;
                }
            }
            return bestQ;
        }

        static (double X, double Z) TransformLocal(ChaosSite site, int q, float lx, float lz)
        {
            Vector3 w = ChaosStructures.RotateQuarter(new(lx, 0, lz), q);
            return (site.X + w.X, site.Z + w.Z);
        }

        static double Dist(double ax, double az, double bx, double bz) =>
            Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        static bool IsInsideAnyPad(ChaosSitePad[] sitePads, double x, double z)
        {
            foreach (ChaosSitePad p in sitePads)
                if (p.WeightAt(x, z) >= 0.999) return true;
            return false;
        }

        static void AppendPoint(List<(double X, double Z)> list, (double X, double Z) pt)
        {
            if (list.Count > 0)
            {
                (double px, double pz) = list[^1];
                if ((pt.X - px) * (pt.X - px) + (pt.Z - pz) * (pt.Z - pz) < 0.25) return;
            }
            list.Add(pt);
        }

        static void AppendDistinct(List<(double X, double Z)> list, double x, double z)
        {
            if (list.Count > 0)
            {
                (double px, double pz) = list[^1];
                if ((x - px) * (x - px) + (z - pz) * (z - pz) < 4.0) return;
            }
            list.Add((x, z));
        }
    }

    private static Dictionary<(int X, int Z), int[]> IndexRoadSegments(ChaosRoadSegment[] segments)
    {
        Dictionary<(int X, int Z), List<int>> cells = [];
        for (int i = 0; i < segments.Length; i++)
        {
            ChaosRoadSegment seg = segments[i];
            double reach = seg.HalfWidth + seg.BlendWidth;
            int minCx = RoadCell(Math.Min(seg.X0, seg.X1) - reach);
            int maxCx = RoadCell(Math.Max(seg.X0, seg.X1) + reach);
            int minCz = RoadCell(Math.Min(seg.Z0, seg.Z1) - reach);
            int maxCz = RoadCell(Math.Max(seg.Z0, seg.Z1) + reach);
            for (int cz = minCz; cz <= maxCz; cz++)
            for (int cx = minCx; cx <= maxCx; cx++)
                (cells.TryGetValue((cx, cz), out List<int>? list) ? list : cells[(cx, cz)] = []).Add(i);
        }
        Dictionary<(int X, int Z), int[]> result = new(cells.Count);
        foreach (((int X, int Z) key, List<int> list) in cells)
            result[key] = [.. list];
        return result;
    }

    private List<ChaosRoadSegment>? CollectRoadSegments(double minX, double maxX, double minZ, double maxZ)
    {
        if (roads.Length == 0) return null;
        int minCx = RoadCell(minX), maxCx = RoadCell(maxX);
        int minCz = RoadCell(minZ), maxCz = RoadCell(maxZ);
        HashSet<int>? seen = null;
        List<ChaosRoadSegment>? active = null;
        for (int cz = minCz; cz <= maxCz; cz++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            if (!roadGrid.TryGetValue((cx, cz), out int[]? indices)) continue;
            foreach (int i in indices)
            {
                if (!(seen ??= []).Add(i)) continue;
                ChaosRoadSegment seg = roads[i];
                double reach = seg.HalfWidth + seg.BlendWidth;
                if (Math.Max(seg.X0, seg.X1) + reach < minX || Math.Min(seg.X0, seg.X1) - reach > maxX
                    || Math.Max(seg.Z0, seg.Z1) + reach < minZ || Math.Min(seg.Z0, seg.Z1) - reach > maxZ)
                    continue;
                (active ??= []).Add(seg);
            }
        }
        return active;
    }

    private bool SampleBestRoad(int[] indices, double x, double z, out double bestWeight, out double bestElevation, out ChaosRoadSegment? bestSegment)
    {
        bestWeight = 0;
        bestElevation = 0;
        bestSegment = null;
        double bestDist = double.PositiveInfinity;
        foreach (int idx in indices)
        {
            ChaosRoadSegment seg = roads[idx];
            (double w, double y, double d) = seg.SampleWithDist(x, z);
            if (w <= 0) continue;
            bool better = w > bestWeight
                || (w == bestWeight && d < bestDist - 1e-6)
                || (w == bestWeight && Math.Abs(d - bestDist) <= 1e-6 && seg.IsBridge && bestSegment is { IsBridge: false });
            if (better)
            {
                bestWeight = w;
                bestElevation = y;
                bestSegment = seg;
                bestDist = d;
            }
        }
        return bestSegment is not null;
    }

    private static bool SampleBestRoad(List<ChaosRoadSegment> segments, double x, double z, out double bestWeight, out double bestElevation, out ChaosRoadSegment? bestSegment)
    {
        bestWeight = 0;
        bestElevation = 0;
        bestSegment = null;
        double bestDist = double.PositiveInfinity;
        foreach (ChaosRoadSegment seg in segments)
        {
            (double w, double y, double d) = seg.SampleWithDist(x, z);
            if (w <= 0) continue;
            bool better = w > bestWeight
                || (w == bestWeight && d < bestDist - 1e-6)
                || (w == bestWeight && Math.Abs(d - bestDist) <= 1e-6 && seg.IsBridge && bestSegment is { IsBridge: false });
            if (better)
            {
                bestWeight = w;
                bestElevation = y;
                bestSegment = seg;
                bestDist = d;
            }
        }
        return bestSegment is not null;
    }

    private static int RoadCell(double metres) => (int)Math.Floor(metres / RoadGridCell);
}
