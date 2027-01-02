using System.Buffers.Binary;
using System.Numerics;
using Chaos.Dens;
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
    Port,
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

    private const double RouteSpacingMetres = 16.0;
    private const double BridgeClearanceMetres = 1.0;
    internal const double BridgeDeckThicknessMetres = 0.5;

    private static readonly WalkedSettings GroundSettings = ChaosGroundDetail.Settings;

    private static readonly RoadRules PrimaryRoadRules = new()
    {
        Steepest = 0.09,
        HalfWidth = 2.5,
        Skirt = 4.0,
        Clearance = BridgeClearanceMetres,
        FordTo = 0.0,
    };

    private const int MaxCachedSeeds = 4;
    private const double WagonMinPassableStripMetres = 1.25; // 10 × 12.5 cm cubes (wagon width is 1.2 m)

    private sealed record CachedSeedData(
        LandFields Fields,
        LandMap Map,
        WalkedGround Walked,
        Dictionary<string, ChaosSitePad> PadsByName,
        Dictionary<RoadCrossing, int> BridgesByCrossing,
        ChaosSite[] Sites,
        ChaosSitePad[] Pads,
        Vector3[] PrimaryRoadPoints,
        ChaosRoadSegment[] Roads,
        ChaosBridgeCrossing[] Bridges,
        double PrimaryRoadLength,
        double PrimaryRoadMaxGrade,
        int RedgateQuarterTurns,
        int NorthbankQuarterTurns,
        double WestGateOutboundMetres,
        double WestGateReturnMetres,
        ChaosPorteSite WinterPorte,
        ChaosTownSite[] Districts,
        ChaosSecondaryRoad[] SecondaryRoads,
        ChaosStructures Structures,
        ChaosDens Dens)
    {
        internal ChaosCoast? CachedCoast;
    }

    private static readonly object SeedCacheLock = new();
    private static readonly Dictionary<ulong, CachedSeedData> SeedCache = [];
    private static readonly Queue<ulong> SeedCacheOrder = [];

    private readonly CachedSeedData seedData;
    private readonly bool shapesRock;
    private readonly WalkedGround walked;
    private readonly ChaosRock rock;
    private readonly Dictionary<string, ChaosSitePad> padsByName;
    private readonly Dictionary<RoadCrossing, int> bridgesByCrossing;
    private readonly ChaosSite[] sites;
    private readonly ChaosSitePad[] pads;
    private readonly Vector3[] primaryRoadPoints;
    private readonly ChaosRoadSegment[] roads;
    private readonly ChaosBridgeCrossing[] bridges;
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

    private ChaosLand(ulong seed, LandFields fields, bool shapesRock, bool includeSecondaryRoads = true)
    {
        Seed = seed;
        Fields = fields;
        this.shapesRock = shapesRock;
        CachedSeedData built = BuildSeedData(seed, fields, includeSecondaryRoads);
        seedData = built;
        Map = built.Map;
        walked = built.Walked;
        rock = new(seed, walked, shapesRock);
        padsByName = built.PadsByName;
        bridgesByCrossing = built.BridgesByCrossing;
        sites = built.Sites;
        pads = built.Pads;
        primaryRoadPoints = built.PrimaryRoadPoints;
        roads = built.Roads;
        bridges = built.Bridges;
        PrimaryRoadLength = built.PrimaryRoadLength;
        PrimaryRoadMaxGrade = built.PrimaryRoadMaxGrade;
        RedgateQuarterTurns = built.RedgateQuarterTurns;
        NorthbankQuarterTurns = built.NorthbankQuarterTurns;
        WestGateOutboundMetres = built.WestGateOutboundMetres;
        WestGateReturnMetres = built.WestGateReturnMetres;
        WinterPorte = built.WinterPorte;
        TownSites = built.Districts;
        SecondaryRoads = built.SecondaryRoads;
        structures = built.Structures;
        Dens = built.Dens;
    }

    private ChaosLand(ulong seed, CachedSeedData cached, bool shapesRock)
    {
        Seed = seed;
        Fields = cached.Fields;
        this.shapesRock = shapesRock;
        seedData = cached;
        Map = cached.Map;
        walked = cached.Walked;
        rock = new(seed, walked, shapesRock);
        padsByName = cached.PadsByName;
        bridgesByCrossing = cached.BridgesByCrossing;
        sites = cached.Sites;
        pads = cached.Pads;
        primaryRoadPoints = cached.PrimaryRoadPoints;
        roads = cached.Roads;
        bridges = cached.Bridges;
        PrimaryRoadLength = cached.PrimaryRoadLength;
        PrimaryRoadMaxGrade = cached.PrimaryRoadMaxGrade;
        RedgateQuarterTurns = cached.RedgateQuarterTurns;
        NorthbankQuarterTurns = cached.NorthbankQuarterTurns;
        WestGateOutboundMetres = cached.WestGateOutboundMetres;
        WestGateReturnMetres = cached.WestGateReturnMetres;
        WinterPorte = cached.WinterPorte;
        TownSites = cached.Districts;
        SecondaryRoads = cached.SecondaryRoads;
        structures = cached.Structures.CloneForInstance();
        Dens = cached.Dens;
    }

    /// <summary>Creates a fresh <see cref="ChaosLand"/> sharing this seed's immutable terrain/routing data with empty voxel edits and cloned structures.</summary>
    internal ChaosLand WithFreshEdits() => new(Seed, seedData, shapesRock);

    private static CachedSeedData BuildSeedData(ulong seed, LandFields f, bool includeSecondaryRoads = true)
    {
        LandMap m = ChaosLandRecipe.MakeMap(f, seed);
        ChaosSite[] st = ChooseSites(m, seed);
        ChaosSitePad[] pd = BuildSitePads(st);
        Dictionary<string, ChaosSitePad> padMap = new(pd.Length, StringComparer.Ordinal);
        LevelPlace[] places = new LevelPlace[pd.Length];
        for (int i = 0; i < pd.Length; i++)
        {
            padMap[pd[i].Id] = pd[i];
            places[i] = LevelPlace.Round(pd[i].Id, pd[i].X, pd[i].Z, pd[i].Radius, pd[i].Elevation, pd[i].BlendWidth);
        }

        WalkedGround wg = new(m, seed, GroundSettings, places);
        TrailGround trailGround = BuildTrailGround(m);
        TrailRouter router = new(trailGround, new TrailSettings { Trodden = 1 });
        (Vector3[] pts, ChaosRoadSegment[] rds, ChaosBridgeCrossing[] br, Dictionary<RoadCrossing, int> crossMap, double len, double grade, int redQ, int northQ, double wgOut, double wgBack) =
            BuildRoutedPrimaryRoad(m, wg, router, st, pd, seed);

        ChaosPorteSite porte = BuildWinterPorte(m, wg, router, st, pd, redQ, northQ, crossMap, br.Length, padMap, seed);
        ChaosSite porteSite = new(
            ChaosPorteSite.SiteId,
            ChaosPorteSite.SiteName,
            ChaosSiteKind.Port,
            Node: 0,
            X: porte.AnchorX,
            Z: porte.SouthEdgeZ + 4.0,
            Elevation: porte.RowFloors[2],
            Suitability: 1.0);
        ChaosRoadSegment[] allRoadsForBridges = porte.RoadSegments.Length > 0 ? [.. rds, .. porte.RoadSegments] : rds;
        var districts = DistrictSites.Choose(m, wg, seed, [.. st, porteSite], allRoadsForBridges, padMap);
        ChaosSite[] allSites = [.. st, .. districts.Select(s => new ChaosSite(s.Set, s.Name, ChaosSiteKind.TradeTown,
            m.Fields.Grid.Nearest(s.Origin.X + s.Width / 2, s.Origin.Z + s.Depth / 2),
            s.Origin.X + s.Width / 2, s.Origin.Z - 3, s.Origin.Y, 1)), porteSite];
        DistrictRoadResult districtResult = DistrictRoads.Connect(
            districts, wg, trailGround, seed, st, porte, allRoadsForBridges, crossMap,
            primaryRoadPoints: pts, padMap: padMap, includeSecondary: includeSecondaryRoads);
        ChaosStructures str = BuildStructures(wg, st, redQ, northQ, [.. allRoadsForBridges, .. districtResult.BridgeSpans]);
        ChaosDens dens = DenPlacer.PlaceAll(m, wg, seed, allSites, allRoadsForBridges, DenCatalog.Default.Kinds);
        return new CachedSeedData(f, m, wg, padMap, crossMap, allSites, pd, pts, rds, br, len, grade, redQ, northQ, wgOut, wgBack, porte, districts, [.. districtResult.SecondaryRoads], str, dens);
    }

    /// <summary>Generates a fresh country from <paramref name="seed"/> (reusing bounded cached fields/ground/routing/structures per seed; mutable cube edits are per instance).</summary>
    internal static ChaosLand Generate(ulong seed, bool shapesRock = true)
    {
        lock (SeedCacheLock)
        {
            if (SeedCache.TryGetValue(seed, out CachedSeedData? hit))
                return new ChaosLand(seed, hit, shapesRock);
        }

        LandFields f = ChaosLandRecipe.MakeFields(seed);
        CachedSeedData built = BuildSeedData(seed, f);

        lock (SeedCacheLock)
        {
            if (SeedCache.TryGetValue(seed, out CachedSeedData? existing))
                return new ChaosLand(seed, existing, shapesRock);
            while (SeedCache.Count >= MaxCachedSeeds && SeedCacheOrder.TryDequeue(out ulong oldest))
                SeedCache.Remove(oldest);
            SeedCache[seed] = built;
            SeedCacheOrder.Enqueue(seed);
        }
        return new ChaosLand(seed, built, shapesRock);
    }

    /// <summary>Restores the exact same country from saved <see cref="LandFields"/>.</summary>
    internal static ChaosLand FromFields(ulong seed, LandFields fields, bool includeSecondaryRoads = true) =>
        new(seed, fields, shapesRock: true, includeSecondaryRoads: includeSecondaryRoads);

    internal ulong Seed { get; }
    internal LandFields Fields { get; }
    internal LandMap Map { get; }
    internal WalkedGround Ground => walked;
    internal LandGrid Grid => Fields.Grid;
    internal double SeaLevel => Map.Heights.WaterLevel;
    internal ChaosCoast Coast => seedData.CachedCoast ?? BuildAndCacheCoast();

    private ChaosCoast BuildAndCacheCoast()
    {
        ChaosCoast built = ChaosCoast.Build(this);
        return Interlocked.CompareExchange(ref seedData.CachedCoast, built, null) ?? built;
    }

    internal IReadOnlyList<ChaosSite> Sites => sites;
    internal IReadOnlyList<ChaosSitePad> SitePads => pads;
    internal IReadOnlyList<Vector3> PrimaryRoadPoints => primaryRoadPoints;
    internal IReadOnlyList<ChaosRoadSegment> RoadSegments => roads;
    internal IReadOnlyList<ChaosBridgeCrossing> Bridges => bridges;
    internal ChaosStructures Structures => structures;
    internal ChaosDens Dens { get; }
    internal double PrimaryRoadLength { get; }
    internal double PrimaryRoadMaxGrade { get; }
    internal int RedgateQuarterTurns { get; }
    internal int NorthbankQuarterTurns { get; }
    internal double WestGateOutboundMetres { get; }
    internal double WestGateReturnMetres { get; }

    internal ChaosSite Redgate => sites[0];
    internal ChaosSite Northbank => sites[1];
    internal ChaosPorteSite WinterPorte { get; }
    internal IReadOnlyList<ChaosTownSite> TownSites { get; }
    internal IReadOnlyList<ChaosSecondaryRoad> SecondaryRoads { get; }
    internal ChaosSite PorteSite => sites[^1];
    internal bool HasVoxelEdits => hasVoxelEdits;
    internal long EditVersion => Volatile.Read(ref editVersion);

    /// <summary>Looks up the hollow voxel bridge index assigned to a wet <see cref="RoadCrossing"/> on any built valley road.</summary>
    internal bool TryGetBridgeIndex(RoadCrossing crossing, out int bridgeIndex) =>
        bridgesByCrossing.TryGetValue(crossing, out bridgeIndex);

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

    internal bool TryGetVoxelEdit(int vx, int vy, int vz, out ushort slot)
    {
        if (!hasVoxelEdits) { slot = 0; return false; }
        lock (editLock) return voxelEdits.TryGetValue((vx, vy, vz), out slot);
    }

    internal int CountVoxelEditsInBounds(double minX, double maxX, double minY, double maxY, double minZ, double maxZ)
    {
        if (!hasVoxelEdits) return 0;
        const double pitch = ChaosVoxelPitch.Medium;
        int vx0 = (int)Math.Floor(minX / pitch), vx1 = (int)Math.Ceiling(maxX / pitch);
        int vy0 = (int)Math.Floor(minY / pitch), vy1 = (int)Math.Ceiling(maxY / pitch);
        int vz0 = (int)Math.Floor(minZ / pitch), vz1 = (int)Math.Ceiling(maxZ / pitch);
        int count = 0;
        lock (editLock)
        {
            foreach ((int vx, int vy, int vz) in voxelEdits.Keys)
                if (vx >= vx0 && vx <= vx1 && vy >= vy0 && vy <= vy1 && vz >= vz0 && vz <= vz1)
                    count++;
        }
        return count;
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

    internal bool HasVoxelEdit(int x, int y, int z)
    {
        if (!hasVoxelEdits) return false;
        lock (editLock) return voxelEdits.ContainsKey((x, y, z));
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

    private static ChaosStructures BuildStructures(WalkedGround walked, ChaosSite[] sites, int redgateQ, int northbankQ, ChaosRoadSegment[] roads)
    {
        if (sites.Length < 2)
            return new ChaosStructures(Vector3.Zero, 0, Vector3.Zero, 0, roads, walked.HeightAt);
        Vector3 redOrigin = new((float)sites[0].X, (float)sites[0].Elevation, (float)sites[0].Z);
        Vector3 northOrigin = new((float)sites[1].X, (float)sites[1].Elevation, (float)sites[1].Z);
        return new ChaosStructures(redOrigin, redgateQ, northOrigin, northbankQ, roads, walked.HeightAt);
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (value - divisor + 1) / divisor;

    /// <summary>Returns the elevation somebody stands on at (x, z): intact bridge deck if present, otherwise ground surface.</summary>
    internal double StandHeightAt(double x, double z) => ColumnAt(x, z).StandY;

    /// <summary>Returns the walkable ground elevation (including site pads, graded roads, and intact bridge decks) at (x, z).</summary>
    internal double HeightAt(double x, double z) => StandHeightAt(x, z);

    [ThreadStatic]
    private static WalkedSpot[]? threadSpotScratch;

    internal ChaosRock BareRock => rock;
    [ThreadStatic] private static bool isRockNear;
    [ThreadStatic] private static WalkedSpot[]? wideSpots;

    /// <summary>
    /// The rock of one 4 m piece, cube by cube, right after <see cref="SampleChunkColumns"/> has taken every second cube of it on this
    /// thread. Those spots are used again: only a rim around them is new. False where no rock is near.
    /// </summary>
    internal bool TryShapeRock(int colX, int colZ, ChaosRockPatch into)
    {
        if (!rock.IsShaped || !isRockNear) return false;
        const double step = 2 * ChaosVoxelPitch.Medium;
        const int inner = ChaosRockPatch.Edge / 2, rim = ChaosRockPatch.Pad / 2, side = inner + 2 * rim + 1;
        WalkedSpot[] wide = wideSpots ??= new WalkedSpot[side * side];
        double west = (colX * ChaosRockPatch.Edge + 1) * (double)ChaosVoxelPitch.Medium, north = (colZ * ChaosRockPatch.Edge + 1) * (double)ChaosVoxelPitch.Medium;
        for (int z = 0; z < inner; z++) threadSpotScratch.AsSpan(z * inner, inner).CopyTo(wide.AsSpan((z + rim) * side + rim));
        WalkedSpot[] rest = restSpots ??= new WalkedSpot[side * (rim + 1)];
        Take(0, 0, side, rim);
        Take(0, rim + inner, side, rim + 1);
        Take(0, rim, rim, inner);
        Take(rim + inner, rim, rim + 1, inner);
        rock.Shape(colX, colZ, wide, side, SeaLevel, into);
        return into.HasRock;

        void Take(int x, int z, int width, int depth)
        {
            walked.Fill(new GroundPatch(west + (x - rim) * step, north + (z - rim) * step, step, width, depth), rest.AsSpan(0, width * depth), slopes: true);
            for (int row = 0; row < depth; row++) rest.AsSpan(row * width, width).CopyTo(wide.AsSpan((z + row) * side + x));
        }
    }

    [ThreadStatic] private static WalkedSpot[]? restSpots;
    /// <summary>
    /// Fast chunk-grid sampler backed by <see cref="WalkedGround.Fill"/>: every cell matches <see cref="ColumnAt"/>
    /// to the last digit away from rock. In and beside rock the pieces of land differ from it: they take the rock's shape for a whole piece at
    /// once and break its edges. Whatever has to stand on the cubes there asks for the cubes.
    /// <paramref name="columns"/> must have length <c>size * size</c> (indexed <c>z * size + x</c>).
    /// </summary>
    internal void SampleChunkColumns(double originX, double originZ, double step, int size, Span<ChaosColumn> columns, out double minHaloY)
    {
        int count = size * size;
        WalkedSpot[]? spots = threadSpotScratch;
        if (spots is null || spots.Length < count)
            threadSpotScratch = spots = new WalkedSpot[count];
        walked.Fill(new GroundPatch(originX, originZ, step, size, size), spots.AsSpan(0, count), slopes: true);

        double haloMin = double.PositiveInfinity;
        for (int z = 0; z < size; z++)
        {
            double wz = originZ + z * step;
            int row = z * size;
            for (int x = 0; x < size; x++)
            {
                double wx = originX + x * step;
                ref readonly WalkedSpot spot = ref spots[row + x];
                if (z == 0 || z == size - 1 || x == 0 || x == size - 1)
                    haloMin = Math.Min(haloMin, spot.Height);
                columns[row + x] = ColumnFromSpot(spot, wx, wz, fine: false);
            }
        }
        // Sample the 4 corners one step outside the patch so cliff skirts never crack at chunk borders.
        double farX = originX + size * step, farZ = originZ + size * step;
        haloMin = Math.Min(haloMin, walked.HeightAt(originX - step, originZ - step));
        haloMin = Math.Min(haloMin, walked.HeightAt(farX, originZ - step));
        haloMin = Math.Min(haloMin, walked.HeightAt(originX - step, farZ));
        haloMin = Math.Min(haloMin, walked.HeightAt(farX, farZ));
        isRockNear = ChaosRock.IsNear(spots.AsSpan(0, count));
        minHaloY = haloMin - (isRockNear ? rock.Reach : 0);
    }

    /// <summary>
    /// Samples the full stratified terrain column at (x, z) from the single <see cref="WalkedGround"/>.
    /// Thread-safe, and the same as <see cref="SampleChunkColumns"/> except in and beside rock, as told there.
    /// </summary>
    internal ChaosColumn ColumnAt(double x, double z)
    {
        WalkedSpot spot = walked.At(x, z);
        return ColumnFromSpot(spot, x, z);
    }

    /// <summary>Batch-samples what <see cref="ColumnAt"/> gives over a square grid, x-first.</summary>
    internal ChaosColumn[] ColumnsOver(double originX, double originZ, double step, int side)
    {
        WalkedSpot[] spots = new WalkedSpot[side * side];
        walked.Fill(new GroundPatch(originX, originZ, step, side, side), spots, slopes: true);
        ChaosColumn[] columns = new ChaosColumn[spots.Length];
        for (int i = 0; i < spots.Length; i++)
            columns[i] = ColumnFromSpot(spots[i], originX + i % side * step, originZ + i / side * step);
        return columns;
    }

    private ChaosColumn ColumnFromSpot(in WalkedSpot spot, double wx, double wz, bool fine = true)
    {
        Ground g = spot.Land;
        double surface = spot.Height;
        double slope = double.IsNaN(spot.Slope) ? 0.0 : spot.Slope;
        double waterY = spot.Water != WaterKind.None ? spot.WaterSurface : Math.Max(SeaLevel, Math.Max(g.RiverSurface, g.LakeSurface));

        bool onPad = false;
        bool suppressesRoad = false;
        ChaosTerrainMaterial? overrideTop = null;
        if (spot.Place is LevelPlace place && spot.PlaceShare >= .999 && padsByName.TryGetValue(place.Name, out ChaosSitePad? pad))
        {
            onPad = true;
            suppressesRoad = pad.SuppressesRoad;
            overrideTop = pad.Surface;
        }

        bool onRoad = false;
        bool onBridge = false;
        double? bridgeDeckY = null;
        int bridgeIndex = 0;
        if (spot.Road is not null && spot.RoadShare >= .95)
        {
            if (spot.Crossing is RoadCrossing crossing && bridgesByCrossing.TryGetValue(crossing, out int bIdx))
            {
                if (!IsBridgeDestroyed(bIdx))
                {
                    onRoad = true;
                    onBridge = true;
                    bridgeIndex = bIdx;
                    bridgeDeckY = ChaosVoxelPitch.Snap(BridgeDeckElevation(crossing, wx, wz), ChaosVoxelPitch.Medium);
                    if (!suppressesRoad && spot.Water == WaterKind.None)
                        overrideTop = ChaosTerrainMaterial.RoadCobble;
                }
            }
            else if (!suppressesRoad)
            {
                onRoad = true;
                overrideTop = ChaosTerrainMaterial.RoadDirt;
            }
        }

        ChaosWaterKind waterKind = spot.Water switch
        {
            WaterKind.Lake => ChaosWaterKind.Lake,
            WaterKind.River => ChaosWaterKind.River,
            WaterKind.Sea => ChaosWaterKind.Sea,
            _ => ChaosWaterKind.None,
        };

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
            (top, subsurface, soilDepth) = BiomeStrata(biome, g.Rock, slope, bedrock);
        }

        if (overrideTop is null && rock.TryShape(spot, wx, wz, slope, waterY, fine, out surface, out RockKind brokenKind))
        {
            rockKind = brokenKind;
            top = subsurface = bedrock = BedrockFor(brokenKind);
            soilDepth = 0;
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

    internal static double BridgeDeckElevation(RoadCrossing crossing, double x, double z)
    {
        double dx = crossing.To.X - crossing.From.X, dz = crossing.To.Z - crossing.From.Z;
        double lenSq = dx * dx + dz * dz;
        double t = lenSq > 1e-6 ? Math.Clamp(((x - crossing.From.X) * dx + (z - crossing.From.Z) * dz) / lenSq, 0.0, 1.0) : 0.5;
        return crossing.From.Height + (crossing.To.Height - crossing.From.Height) * t;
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

    internal static ChaosTerrainMaterial BedrockFor(RockKind kind) => kind switch
    {
        RockKind.Shale => ChaosTerrainMaterial.Shale,
        RockKind.Sandstone => ChaosTerrainMaterial.Sandstone,
        RockKind.Limestone => ChaosTerrainMaterial.Limestone,
        _ => ChaosTerrainMaterial.Granite,
    };

    private static (ChaosTerrainMaterial Top, ChaosTerrainMaterial Subsurface, double Depth) BiomeStrata(
        Biome biome, double rock, double slope, ChaosTerrainMaterial bedrock)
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
            // Dry rocky hills carry weathered scree/gravel in the hillside's stone family rather than bright yellow beach sand.
            Biome.Desert => rock >= 0.20
                ? (ChaosTerrainMaterial.Gravel, bedrock, 0.8 * depthScale)
                : (ChaosTerrainMaterial.Sand, ChaosTerrainMaterial.Sandstone, 1.1 * depthScale),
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

    private static TrailGround BuildTrailGround(LandMap map)
    {
        double sea = map.Heights.WaterLevel;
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
        return ground;
    }

    private static (
        Vector3[] Points,
        ChaosRoadSegment[] Segments,
        ChaosBridgeCrossing[] Bridges,
        Dictionary<RoadCrossing, int> BridgesByCrossing,
        double Length,
        double MaxGrade,
        int RedgateQuarterTurns,
        int NorthbankQuarterTurns,
        double WestGateOutboundMetres,
        double WestGateReturnMetres) BuildRoutedPrimaryRoad(LandMap map, WalkedGround walked, TrailRouter router, ChaosSite[] sites, ChaosSitePad[] pads, ulong seed)
    {
        if (sites.Length < 2) return ([], [], [], [], 0, 0, 0, 0, 0, 0);
        ChaosSite redgate = sites[0], northbank = sites[1];

        // 1. Route along the shared 16 m TrailGround grid avoiding seas, lakes, and steep cliffs while bridging rivers.
        TrailPlace from = new("Northbank", northbank.X, northbank.Z);
        TrailPlace to = new("Redgate", redgate.X, redgate.Z);
        TrailRoute? route = router.Link(from, to);

        int northQ = 0, redQ = 0;
        List<(double X, double Z)> plan = [];
        if (route is not null)
        {
            (double X, double Z)[] smoothed = new TrailPaths(router.Network, seed, new TrailPathSettings { Strays = 3 }).Along(route.Nodes);
            ChaosSitePad redgatePad = pads[0], northbankPad = pads[1];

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

            AppendPoint(plan, TransformLocal(northbank, northQ, 0, -6));
            AppendPoint(plan, TransformLocal(northbank, northQ, 0, 14));
            AppendPoint(plan, (nxExit, nzExit));
            for (int i = firstOut; i <= lastOut; i++)
                AppendDistinct(plan, smoothed[i].X, smoothed[i].Z);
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

        // 2. Plan & add the cut-and-filled road directly on WalkedGround so terrain, decks, and road line share one source of truth.
        LevelRoad planned = walked.Plan("grain-road", plan, PrimaryRoadRules);
        walked.Add(planned);

        // 3. Index wet river crossings from WalkedGround into hollow voxel bridge records.
        Dictionary<RoadCrossing, int> crossingToBridge = [];
        List<ChaosBridgeCrossing> bridgeList = [];
        foreach (RoadCrossing crossing in planned.Crossings)
        {
            if (crossing.Ford || double.IsNegativeInfinity(crossing.WaterSurface)) continue;
            int id = bridgeList.Count + 1;
            crossingToBridge[crossing] = id;
            double span = Math.Max(0.5, crossing.To.Along - crossing.From.Along);
            double deckY = ChaosVoxelPitch.Snap(Math.Max(crossing.From.Height, crossing.To.Height), ChaosVoxelPitch.Medium);
            bridgeList.Add(new ChaosBridgeCrossing(
                Index: id,
                X: 0.5 * (crossing.From.X + crossing.To.X),
                Z: 0.5 * (crossing.From.Z + crossing.To.Z),
                DeckY: deckY,
                RiverSurfaceY: crossing.WaterSurface,
                WidthMetres: span,
                DistanceAlongRoad: crossing.From.Along + span * 0.5,
                StartAlongRoad: crossing.From.Along,
                EndAlongRoad: crossing.To.Along));
        }

        // 4. Emit the Roads.Road polyline and ChaosRoadSegments directly from planned.Line (preserving crossing boundaries).
        IReadOnlyList<RoadPoint> line = planned.Line;
        List<RoadPoint> kept = new(line.Count);
        for (int i = 0; i < line.Count; i++)
        {
            RoadPoint pt = line[i];
            bool mustKeep = i == 0 || i == line.Count - 1;
            if (!mustKeep)
            {
                // Preserve exact bridge start/end bank vertices and sharp bends or grade transitions.
                foreach (RoadCrossing c in crossingToBridge.Keys)
                {
                    if (Math.Abs(pt.Along - c.From.Along) < 0.75 || Math.Abs(pt.Along - c.To.Along) < 0.75)
                    {
                        mustKeep = true;
                        break;
                    }
                }
            }
            if (!mustKeep && kept.Count > 0)
            {
                RoadPoint prev = kept[^1];
                RoadPoint next = line[i + 1];
                double dPrev = pt.Along - prev.Along;
                if (dPrev >= 6.0)
                {
                    mustKeep = true;
                }
                else
                {
                    double ax = pt.X - prev.X, az = pt.Z - prev.Z;
                    double bx = next.X - pt.X, bz = next.Z - pt.Z;
                    double la = Math.Sqrt(ax * ax + az * az), lb = Math.Sqrt(bx * bx + bz * bz);
                    if (la > 1e-4 && lb > 1e-4)
                    {
                        double dot = (ax * bx + az * bz) / (la * lb);
                        double gA = (pt.Height - prev.Height) / la, gB = (next.Height - pt.Height) / lb;
                        if (dot < 0.999 || Math.Abs(gA - gB) > 0.015) mustKeep = true;
                    }
                }
            }
            if (mustKeep) kept.Add(pt);
        }

        Vector3[] points = new Vector3[kept.Count];
        for (int i = 0; i < kept.Count; i++)
        {
            RoadPoint p = kept[i];
            double y = i == 0 ? northbank.Elevation
                : i == kept.Count - 1 ? redgate.Elevation
                : ChaosVoxelPitch.Snap(p.Height, ChaosVoxelPitch.Medium);
            points[i] = new Vector3((float)p.X, (float)y, (float)p.Z);
        }

        ChaosRoadSegment[] segments = new ChaosRoadSegment[kept.Count - 1];
        double totalLength = 0;
        double maxGrade = 0;
        for (int i = 0; i < kept.Count - 1; i++)
        {
            Vector3 a = points[i], b = points[i + 1];
            double horiz = Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Z - a.Z) * (b.Z - a.Z));
            double grade = horiz > 1e-3 ? Math.Abs(b.Y - a.Y) / horiz : 0;
            if (grade > maxGrade) maxGrade = grade;

            double midAlong = 0.5 * (kept[i].Along + kept[i + 1].Along);
            int bridgeId = 0;
            foreach ((RoadCrossing c, int id) in crossingToBridge)
            {
                if (midAlong >= c.From.Along - 0.1 && midAlong <= c.To.Along + 0.1)
                {
                    bridgeId = id;
                    break;
                }
            }
            bool isBridge = bridgeId > 0;
            segments[i] = new ChaosRoadSegment(
                a.X, a.Z, a.Y,
                b.X, b.Z, b.Y,
                HalfWidth: isBridge ? 2.6 : 2.5,
                BlendWidth: isBridge ? 1.5 : 4.0,
                Surface: isBridge ? ChaosTerrainMaterial.RoadCobble : ChaosTerrainMaterial.RoadDirt,
                IsBridge: isBridge,
                BridgeIndex: bridgeId);
            totalLength += horiz;
        }

        double westGateOut = Math.Clamp(totalLength - 27.5, 1.0, Math.Max(1.0, totalLength - 1.0));
        double westGateBack = Math.Clamp(25.5, 1.0, Math.Max(1.0, totalLength - 1.0));

        return (points, segments, [.. bridgeList], crossingToBridge, totalLength, maxGrade, redQ, northQ, westGateOut, westGateBack);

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

    private static ChaosPorteSite BuildWinterPorte(
        LandMap map,
        WalkedGround walked,
        TrailRouter router,
        ChaosSite[] baseSites,
        ChaosSitePad[] basePads,
        int redQ,
        int northQ,
        Dictionary<RoadCrossing, int> crossingToBridge,
        int existingBridgeCount,
        Dictionary<string, ChaosSitePad> padMap,
        ulong seed)
    {
        (double anchorX, double anchorZ, double quayFloor, float[] rowFloors, bool fallback) =
            ChaosPorteSite.FindShore(map, walked, baseSites);

        ChaosPorteSite bare = new(
            AnchorX: anchorX,
            AnchorZ: anchorZ,
            QuayFloor: quayFloor,
            Columns: ChaosPorteSite.DefaultColumns,
            Rows: ChaosPorteSite.DefaultRows,
            Side: ChaosPorteSite.DefaultSide,
            RowFloors: rowFloors,
            GateWorld: new((float)anchorX, rowFloors[2], (float)(anchorZ + ChaosPorteSite.Row0LocalNorth + ChaosPorteSite.DefaultRows * ChaosPorteSite.DefaultSide)),
            GateWidth: ChaosPorteSite.DefaultGateWidth,
            NearestSiteId: baseSites.Length > 0 ? baseSites[0].Id : "redgate",
            NearestSiteName: baseSites.Length > 0 ? baseSites[0].Name : "Redgate",
            UsedFallback: fallback,
            RoadPoints: [],
            RoadSegments: [],
            RoadBridges: [],
            RoadLength: 0,
            RoadMaxGrade: 0);

        // Register terraced LevelPlaces (highest-to-lowest) + flush South Gate apron on WalkedGround.
        LevelPlace[] terracePlaces = bare.BuildTerracePlaces();
        foreach (LevelPlace place in terracePlaces)
        {
            walked.Add(place);
            bool isGateApron = place.Name == ChaosPorteSite.GateApronPlaceName;
            padMap[place.Name] = new ChaosSitePad(
                place.Name,
                place.X,
                place.Z,
                Math.Max(place.HalfLength, place.HalfWidth),
                place.Skirt,
                place.Height,
                Surface: isGateApron ? ChaosTerrainMaterial.RoadCobble : ChaosTerrainMaterial.RoadDirt,
                SuppressesRoad: !isGateApron);
        }

        if (baseSites.Length == 0) return bare;

        // Pick the nearest reachable settlement to Winter Porte's South Gate.
        double gateX = bare.AnchorX;
        double gateZ = bare.SouthEdgeZ;
        double approachZ = gateZ + 18.0;

        int[] siteOrder = [.. Enumerable.Range(0, baseSites.Length)
            .OrderBy(i =>
            {
                double dx = baseSites[i].X - gateX, dz = baseSites[i].Z - gateZ;
                return dx * dx + dz * dz;
            })];

        ChaosSite chosen = baseSites[siteOrder[0]];
        ChaosSitePad chosenPad = basePads[siteOrder[0]];
        (double startX, double startZ) = DeparturePointFor(chosen, redQ, northQ);
        TrailRoute? chosenRoute = null;

        foreach (int idx in siteOrder)
        {
            ChaosSite cand = baseSites[idx];
            (double sx, double sz) = DeparturePointFor(cand, redQ, northQ);
            TrailRoute? r = router.Link(new(cand.Name, sx, sz), new("WinterPorteApproach", gateX, approachZ));
            if (r is not null)
            {
                chosen = cand;
                chosenPad = basePads[idx];
                startX = sx;
                startZ = sz;
                chosenRoute = r;
                break;
            }
        }

        List<(double X, double Z)> plan = [(startX, startZ)];
        if (chosenRoute is not null)
        {
            (double X, double Z)[] smoothed = new TrailPaths(router.Network, seed ^ 0x504F_5254_4552UL, new TrailPathSettings { Strays = 3 }).Along(chosenRoute.Nodes);
            int firstOut = 0;
            double startClear = chosen.Kind == ChaosSiteKind.Outpost ? chosenPad.Radius + 8.0 : 12.0;
            while (firstOut < smoothed.Length && FlatDist(smoothed[firstOut].X, smoothed[firstOut].Z, startX, startZ) <= startClear)
                firstOut++;

            // Trim any trailing points that venture inside the town wall envelope or closer than 12 m to the approach point.
            int lastOut = smoothed.Length - 1;
            while (lastOut >= firstOut && (InsideTownEnvelope(smoothed[lastOut].X, smoothed[lastOut].Z, bare)
                || FlatDist(smoothed[lastOut].X, smoothed[lastOut].Z, gateX, approachZ) < 12.0))
            {
                lastOut--;
            }

            // Also ensure no intermediate point clips the east/west town perimeter before swinging south of the gate.
            for (int i = firstOut; i <= lastOut; i++)
            {
                (double px, double pz) = smoothed[i];
                if (InsideTownEnvelope(px, pz, bare)) continue;
                AppendPointDistinct(plan, px, pz, 4.0);
            }

            // If approaching from east/west north of gateZ + 12, add a smooth corner south of the town wall so the road enters straight north.
            if (plan.Count > 0)
            {
                (double lx, double lz) = plan[^1];
                if (lz < gateZ + 12.0 && Math.Abs(lx - gateX) > 20.0)
                {
                    double cornerX = lx < gateX ? bare.WestEdgeX - 18.0 : bare.EastEdgeX + 18.0;
                    AppendPointDistinct(plan, cornerX, gateZ + 22.0, 4.0);
                }
            }
        }
        else
        {
            double dx = gateX - startX, dz = approachZ - startZ;
            int steps = Math.Max(4, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / 32.0));
            for (int i = 1; i < steps; i++)
                plan.Add((startX + dx * i / steps, startZ + dz * i / steps));
        }

        // Straight north approach into the South Gate on level RowFloors[2].
        AppendPointDistinct(plan, gateX, approachZ, 1.0);
        AppendPointDistinct(plan, gateX, gateZ + 6.0, 1.0);
        AppendPointDistinct(plan, gateX, gateZ + 1.5, 0.25);
        AppendPointDistinct(plan, gateX, gateZ, 0.25);

        LevelRoad planned = walked.Plan(ChaosPorteSite.RoadName, plan, PrimaryRoadRules);
        walked.Add(planned);

        // Index wet river crossings on the ferry road into hollow voxel bridges (continuing bridge indices after primary bridges).
        Dictionary<RoadCrossing, int> porteCrossings = [];
        List<ChaosBridgeCrossing> bridgeList = [];
        foreach (RoadCrossing crossing in planned.Crossings)
        {
            if (crossing.Ford || double.IsNegativeInfinity(crossing.WaterSurface)) continue;
            int id = existingBridgeCount + bridgeList.Count + 1;
            crossingToBridge[crossing] = id;
            porteCrossings[crossing] = id;
            double span = Math.Max(0.5, crossing.To.Along - crossing.From.Along);
            double deckY = ChaosVoxelPitch.Snap(Math.Max(crossing.From.Height, crossing.To.Height), ChaosVoxelPitch.Medium);
            bridgeList.Add(new ChaosBridgeCrossing(
                Index: id,
                X: 0.5 * (crossing.From.X + crossing.To.X),
                Z: 0.5 * (crossing.From.Z + crossing.To.Z),
                DeckY: deckY,
                RiverSurfaceY: crossing.WaterSurface,
                WidthMetres: span,
                DistanceAlongRoad: crossing.From.Along + span * 0.5,
                StartAlongRoad: crossing.From.Along,
                EndAlongRoad: crossing.To.Along));
        }

        IReadOnlyList<RoadPoint> line = planned.Line;
        List<RoadPoint> kept = new(line.Count);
        for (int i = 0; i < line.Count; i++)
        {
            RoadPoint pt = line[i];
            bool mustKeep = i == 0 || i == line.Count - 1;
            if (!mustKeep)
            {
                foreach (RoadCrossing c in porteCrossings.Keys)
                {
                    if (Math.Abs(pt.Along - c.From.Along) < 0.75 || Math.Abs(pt.Along - c.To.Along) < 0.75)
                    {
                        mustKeep = true;
                        break;
                    }
                }
            }
            if (!mustKeep && kept.Count > 0)
            {
                RoadPoint prev = kept[^1];
                RoadPoint next = line[i + 1];
                double dPrev = pt.Along - prev.Along;
                if (dPrev >= 6.0)
                {
                    mustKeep = true;
                }
                else
                {
                    double ax = pt.X - prev.X, az = pt.Z - prev.Z;
                    double bx = next.X - pt.X, bz = next.Z - pt.Z;
                    double la = Math.Sqrt(ax * ax + az * az), lb = Math.Sqrt(bx * bx + bz * bz);
                    if (la > 1e-4 && lb > 1e-4)
                    {
                        double dot = (ax * bx + az * bz) / (la * lb);
                        double gA = (pt.Height - prev.Height) / la, gB = (next.Height - pt.Height) / lb;
                        if (dot < 0.999 || Math.Abs(gA - gB) > 0.015) mustKeep = true;
                    }
                }
            }
            if (mustKeep) kept.Add(pt);
        }

        Vector3[] points = new Vector3[kept.Count];
        for (int i = 0; i < kept.Count; i++)
        {
            RoadPoint p = kept[i];
            double y = i == kept.Count - 1
                ? rowFloors[2]
                : ChaosVoxelPitch.Snap(p.Height, ChaosVoxelPitch.Medium);
            points[i] = new Vector3((float)p.X, (float)y, (float)p.Z);
        }

        ChaosRoadSegment[] segments = new ChaosRoadSegment[Math.Max(0, kept.Count - 1)];
        double totalLength = 0;
        double maxGrade = 0;
        for (int i = 0; i < kept.Count - 1; i++)
        {
            Vector3 a = points[i], b = points[i + 1];
            double horiz = Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Z - a.Z) * (b.Z - a.Z));
            double grade = horiz > 1e-3 ? Math.Abs(b.Y - a.Y) / horiz : 0;
            if (grade > maxGrade) maxGrade = grade;

            double midAlong = 0.5 * (kept[i].Along + kept[i + 1].Along);
            int bridgeId = 0;
            foreach ((RoadCrossing c, int id) in porteCrossings)
            {
                if (midAlong >= c.From.Along - 0.1 && midAlong <= c.To.Along + 0.1)
                {
                    bridgeId = id;
                    break;
                }
            }
            bool isBridge = bridgeId > 0;
            segments[i] = new ChaosRoadSegment(
                a.X, a.Z, a.Y,
                b.X, b.Z, b.Y,
                HalfWidth: isBridge ? 2.6 : 2.5,
                BlendWidth: isBridge ? 1.5 : 4.0,
                Surface: isBridge ? ChaosTerrainMaterial.RoadCobble : ChaosTerrainMaterial.RoadDirt,
                IsBridge: isBridge,
                BridgeIndex: bridgeId);
            totalLength += horiz;
        }

        return bare with
        {
            NearestSiteId = chosen.Id,
            NearestSiteName = chosen.Name,
            RoadPoints = points,
            RoadSegments = segments,
            RoadBridges = [.. bridgeList],
            RoadLength = totalLength,
            RoadMaxGrade = maxGrade,
        };

        static (double X, double Z) DeparturePointFor(ChaosSite site, int redQ, int northQ)
        {
            if (site.Kind == ChaosSiteKind.TradeTown)
            {
                Vector3 w = ChaosStructures.RotateQuarter(new(0, 0, 30), northQ);
                return (site.X + w.X, site.Z + w.Z);
            }
            if (site.Kind == ChaosSiteKind.Stronghold)
            {
                Vector3 w = ChaosStructures.RotateQuarter(new(-42, 0, 0), redQ);
                return (site.X + w.X, site.Z + w.Z);
            }
            return (site.X, site.Z);
        }

        static bool InsideTownEnvelope(double x, double z, ChaosPorteSite site) =>
            x >= site.WestEdgeX - 14.0 && x <= site.EastEdgeX + 14.0
            && z >= site.NorthEdgeZ - 14.0 && z <= site.SouthEdgeZ + 10.0;

        static double FlatDist(double ax, double az, double bx, double bz) =>
            Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        static void AppendPointDistinct(List<(double X, double Z)> list, double x, double z, double minDistSq)
        {
            if (list.Count > 0)
            {
                (double px, double pz) = list[^1];
                if ((x - px) * (x - px) + (z - pz) * (z - pz) < minDistSq) return;
            }
            list.Add((x, z));
        }
    }
}
