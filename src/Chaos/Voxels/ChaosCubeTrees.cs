using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Chaos.Voxels;

/// <summary>Selectable tree rendering methods for head-to-head visual and performance comparison.</summary>
internal enum ChaosTreeMode
{
    /// <summary>Full 12.5 cm small-cube trunks, limbs, and foliage clusters (4 cube-mesh LOD levels).</summary>
    Cubes,

    /// <summary>12.5 cm small-cube trunks &amp; branches paired with VGA pixel-art alpha-cutout sprite leaf cards.</summary>
    HybridSprites,

    /// <summary>Tiered sprays above forked oaks and straight pines with painted bark.</summary>
    Painted,
}

/// <summary>
/// Deterministic oak and pine forests planted across the 8.192 km <see cref="ChaosLand"/> via <c>engine.Vegetation</c>.
/// Compare cubes and both leaf card treatments on the same placements and crown anchors.
/// </summary>
internal sealed class ChaosCubeTrees : IDisposable
{
    private const float Cube = ChaosVoxelPitch.Medium; // 0.125 m, matching Ring 0
    private const float TileMetres = 64f;
    private const float ReachMetres = 480f;
    private const float LodBandMetres = 8f;
    private const int OakKinds = 4;
    private const int PineKinds = 4;
    private const int TotalKinds = OakKinds + PineKinds;
    private const int BuriedCubes = 10; // 1.25 m root anchor so steep slopes & Ring 2 never expose floating trunks
    private const int MaxTileCommitsPerUpdate = 16;

    private static readonly (uint Step, float FromMetres)[] CoarserLods = [(2, 42f), (4, 110f), (8, 220f)];

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly Func<double, double, bool>? excludeTree;
    private readonly Action? prepareGroundCheck;
    private readonly Func<double, double, bool>? hasDrawnGroundAt;
    private readonly Func<long>? readTerrainLossStamp;
    private readonly List<IDisposable> owned = [];
    private readonly VegetationField field;
    private readonly float[] flatSamples = new float[4 * 4];
    private readonly Dictionary<(long X, long Z), PendingTile> pendingTiles = [];
    private readonly Dictionary<(long X, long Z), VegetationRecord[]> drawnTiles = [];
    private readonly Dictionary<(long X, long Z), VegetationRecord[]> scratchUnsupported = [];
    private readonly Dictionary<(long X, long Z), VegetationRecord[]> scratchReinvalidated = [];
    private readonly List<(long X, long Z)> scratchTileKeys = [];

    private readonly record struct PendingTile(uint Revision, VegetationRecord[] Records);

    // Pre-built appearances so changing foliage never has to replant a tile.
    private readonly (Appearance Near, VegetationLod[] Coarser)[] cubeLayers = new (Appearance, VegetationLod[])[TotalKinds];
    private readonly (Appearance Near, VegetationLod[] Coarser)[] hybridLayers = new (Appearance, VegetationLod[])[TotalKinds];
    private readonly (Appearance Near, VegetationLod[] Coarser)[] paintedLayers = new (Appearance, VegetationLod[])[TotalKinds];

    private ChaosTreeMode mode = ChaosTreeMode.Cubes;
    private bool visible = true;
    private bool requestsDirty;
    private long lastTerrainLossStamp;
    private bool disposed;

    internal ChaosCubeTrees(
        IEngineContext engine,
        SpatialSession session,
        ChaosLand land,
        ChaosVoxelPalette palette,
        Camera? followCamera,
        double focusX,
        double focusZ,
        ChaosTreeMode initialMode = ChaosTreeMode.Cubes,
        Func<double, double, bool>? excludeTree = null,
        Action? prepareGroundCheck = null,
        Func<double, double, bool>? hasDrawnGroundAt = null,
        Func<long>? readTerrainLossStamp = null)
    {
        this.engine = engine;
        this.land = land;
        this.excludeTree = excludeTree;
        this.prepareGroundCheck = prepareGroundCheck;
        this.hasDrawnGroundAt = hasDrawnGroundAt;
        this.readTerrainLossStamp = readTerrainLossStamp;
        lastTerrainLossStamp = readTerrainLossStamp?.Invoke() ?? 0;

        long t0 = Stopwatch.GetTimestamp();
        TreeBlueprint[] blueprints = new TreeBlueprint[TotalKinds];
        Parallel.For(0, TotalKinds, i =>
        {
            blueprints[i] = i < OakKinds
                ? TreeBlueprint.GrowOak((uint)(100 + i * 997))
                : TreeBlueprint.GrowPine((uint)(500 + (i - OakKinds) * 1013));
        });
        GrowMilliseconds = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

        long t1 = Stopwatch.GetTimestamp();
        VegetationFocus focus = followCamera is not null
            ? VegetationFocus.Following(followCamera)
            : VegetationFocus.At(focusX, 0, focusZ);
        field = engine.Vegetation.Create(new VegetationFieldCreateRequest(session, TileMetres, 1, focus));

        // Build full tiny-cube meshes (mode: Cubes).
        VoxelSceneMaterialBinding[] swaying = palette.CreateSwayingTreeBindings(engine, owned);
        for (int i = 0; i < TotalKinds; i++)
        {
            TreeBlueprint bp = blueprints[i];
            CubeMeshRequest req = new CubeMeshRequest(bp.Size, Cube, bp.Foot, bp.FullSlots, swaying) with
            {
                CornerOcclusion = ChaosVoxelPalette.CornerShade,
                Deferred = true,
            };
            Appearance MakeCubeLod(uint step) =>
                Keep(engine.Graphics.CreateMeshAppearance(Keep(engine.Graphics.CreateCubeMesh(req with { Step = step }))));

            cubeLayers[i] = (
                MakeCubeLod(1),
                CoarserLods.Select(l => VegetationLod.Mesh(MakeCubeLod(l.Step), l.FromMetres)).ToArray());
        }
        CubeMeshMilliseconds = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;

        // Build hybrid meshes: exact same cube trunks & branches + VGA pixel-art sprite leaf cards (mode: HybridSprites).
        long t2 = Stopwatch.GetTimestamp();
        Material oakBarkMat = palette.CreateSwayingWoodMaterial(engine, ChaosTreeSlot.OakBark, owned);
        Material pineBarkMat = palette.CreateSwayingWoodMaterial(engine, ChaosTreeSlot.PineBark, owned);
        Material shadedOak = palette.CreateSwayingWoodMaterial(engine, ChaosTreeSlot.OakBark, owned, painted: true);
        Material shadedPine = palette.CreateSwayingWoodMaterial(engine, ChaosTreeSlot.PineBark, owned, painted: true);
        Material oakLeafSpriteMat = CreateLeafSpriteMaterial(engine, "textures/foliage/oak-leaves.png", ChaosVoxelPalette.Opaque(0x528030));
        Material pineLeafSpriteMat = CreateLeafSpriteMaterial(engine, "textures/foliage/pine-bough.png", ChaosVoxelPalette.Opaque(0x2E582C));
        Material sprays = CreateLeafSpriteMaterial(engine, "textures/foliage/oak-sprays.png", ChaosVoxelPalette.Opaque(0x375932), paintedColumns: 4);
        Material needles = CreateLeafSpriteMaterial(engine, "textures/foliage/pine-bough.png", ChaosVoxelPalette.Opaque(0x294B36), paintedColumns: 1);

        int totalHybridTris = 0, totalPaintedTris = 0;
        for (int i = 0; i < TotalKinds; i++)
        {
            TreeBlueprint bp = blueprints[i];
            bool isPine = i >= OakKinds;
            hybridLayers[i] = BuildLayer(bp, isPine ? pineBarkMat : oakBarkMat, isPine ? pineLeafSpriteMat : oakLeafSpriteMat, painted: false);
            paintedLayers[i] = BuildLayer(isPine ? bp : bp.WithForkedOak(), isPine ? shadedPine : shadedOak, isPine ? needles : sprays, painted: true);

            (Appearance, VegetationLod[]) BuildLayer(TreeBlueprint tree, Material woodMat, Material leaves, bool painted)
            {
                Appearance Mesh(bool simplified)
                {
                    var mesh = BuildHybridTreeMesh(tree, woodMat, leaves, isPine, simplified, painted);
                    if (!simplified)
                    {
                        if (painted) totalPaintedTris += mesh.Indices.Length / 3;
                        else totalHybridTris += mesh.Indices.Length / 3;
                    }
                    return Keep(engine.Graphics.CreateMeshAppearance(Keep(engine.Graphics.CreateMeshResource(mesh))));
                }
                return (Mesh(false), [VegetationLod.Mesh(Mesh(true), 90f)]);
            }
        }
        hybridTriangles = totalHybridTris / TotalKinds;
        paintedTriangles = totalPaintedTris / TotalKinds;
        HybridMeshMilliseconds = Stopwatch.GetElapsedTime(t2).TotalMilliseconds;

        ApplyLayers(initialMode);
    }

    internal ChaosTreeMode Mode => mode;
    internal double GrowMilliseconds { get; }
    internal double CubeMeshMilliseconds { get; }
    internal double HybridMeshMilliseconds { get; }
    private readonly int hybridTriangles, paintedTriangles;
    internal int HybridAvgTriangles => mode == ChaosTreeMode.Painted ? paintedTriangles : hybridTriangles;
    internal int TilesCommitted { get; private set; }
    internal long TreesCommitted { get; private set; }
    internal bool Visible => visible;
    internal int PendingGroundTiles => pendingTiles.Count;
    internal int DrawnTileCount => drawnTiles.Count;
    internal long DrawnTreeCount
    {
        get
        {
            long total = 0;
            foreach (VegetationRecord[] records in drawnTiles.Values) total += records.Length;
            return total;
        }
    }
    internal Action<long, long, VegetationRecord[]>? OnTileCommitted { get; set; }

    internal int CountUnsupportedDrawnTiles()
    {
        if (disposed || hasDrawnGroundAt is null || drawnTiles.Count == 0) return 0;
        prepareGroundCheck?.Invoke();
        int count = 0;
        foreach (KeyValuePair<(long X, long Z), VegetationRecord[]> entry in drawnTiles)
            if (!AllTreesHaveDrawnGround(entry.Key.X, entry.Key.Z, entry.Value)) count++;
        return count;
    }

    internal int CountDrawnTilesIntersecting(double minX, double minZ, double maxX, double maxZ)
    {
        double loX = Math.Min(minX, maxX), hiX = Math.Max(minX, maxX);
        double loZ = Math.Min(minZ, maxZ), hiZ = Math.Max(minZ, maxZ);
        long tx0 = (long)Math.Floor(loX / TileMetres);
        long tx1 = (long)Math.Floor(hiX / TileMetres);
        long tz0 = (long)Math.Floor(loZ / TileMetres);
        long tz1 = (long)Math.Floor(hiZ / TileMetres);
        int count = 0;
        foreach ((long tx, long tz) in drawnTiles.Keys)
            if (tx >= tx0 && tx <= tx1 && tz >= tz0 && tz <= tz1) count++;
        return count;
    }

    /// <summary>Hides or restores forest rendering without discarding valley tree tiles (used inside apart rooms and on the relief map).</summary>
    internal void SetVisible(bool next)
    {
        if (disposed || visible == next) return;
        visible = next;
        engine.Vegetation.SetVisible(new VegetationVisibilityRequest(field, next));
    }

    /// <summary>Switches between full small-cube trees and hybrid cube-trunk + sprite-leaf trees in place.</summary>
    internal void SetMode(ChaosTreeMode next)
    {
        if (disposed || mode == next) return;
        ApplyLayers(next);
    }

    /// <summary>
    /// Clears any already-drawn tree tile whose supporting terrain was evicted or opened into an unmeshed hole,
    /// replacing its Engine tile content with empty records immediately so stale copies stop drawing on the very next
    /// settle, then re-invalidating it into <see cref="pendingTiles"/> to re-commit once meshed terrain returns.
    /// </summary>
    internal void SuppressUnsupportedDrawnTiles()
    {
        if (disposed || hasDrawnGroundAt is null) return;
        if (readTerrainLossStamp is not null)
            lastTerrainLossStamp = readTerrainLossStamp();
        if (drawnTiles.Count == 0) return;

        prepareGroundCheck?.Invoke();
        scratchUnsupported.Clear();
        foreach (KeyValuePair<(long X, long Z), VegetationRecord[]> entry in drawnTiles)
        {
            if (!AllTreesHaveDrawnGround(entry.Key.X, entry.Key.Z, entry.Value))
                scratchUnsupported[entry.Key] = entry.Value;
        }
        if (scratchUnsupported.Count == 0) return;

        foreach ((long tx, long tz) in scratchUnsupported.Keys)
            InvalidateTile(tx, tz);

        scratchReinvalidated.Clear();
        ReadOnlySpan<VegetationTileRequest> requests = engine.Vegetation.ReadRequests(new(field, 0)).Span;
        requestsDirty = false;
        foreach (VegetationTileRequest req in requests)
        {
            (long X, long Z) key = (req.X, req.Z);
            if (scratchUnsupported.TryGetValue(key, out _))
            {
                VegetationCommitReceipt cleared = engine.Vegetation.CommitTile(
                    new VegetationTileCommit(field, req.X, req.Z, req.Revision, flatSamples, default, default, ReadOnlyMemory<VegetationRecord>.Empty));
                drawnTiles.Remove(key);
                pendingTiles.Remove(key);
                if (cleared.Accepted)
                {
                    VegetationRecord[] freshRecords = PopulateTile(req.X, req.Z);
                    if (freshRecords.Length > 0)
                    {
                        scratchReinvalidated[key] = freshRecords;
                        InvalidateTile(req.X, req.Z);
                    }
                }
                continue;
            }

            QueueRequest(req);
        }

        // Unsupported tiles absent from ReadRequests were already evicted out of reach by the Engine.
        foreach ((long X, long Z) key in scratchUnsupported.Keys)
        {
            if (!scratchReinvalidated.ContainsKey(key))
            {
                drawnTiles.Remove(key);
                pendingTiles.Remove(key);
            }
        }

        if (scratchReinvalidated.Count == 0) return;

        ReadOnlySpan<VegetationTileRequest> reissued = engine.Vegetation.ReadRequests(new(field, 0)).Span;
        requestsDirty = false;
        foreach (VegetationTileRequest req in reissued)
        {
            (long X, long Z) key = (req.X, req.Z);
            if (scratchReinvalidated.TryGetValue(key, out VegetationRecord[]? records))
            {
                pendingTiles[key] = new PendingTile(req.Revision, records);
                continue;
            }

            QueueRequest(req);
        }
    }

    /// <summary>
    /// Answers pending 64 m tile requests from the Engine with deterministic tree placements once every tree in the tile
    /// has resident, meshed voxel ground beneath it so distant trees are never drawn floating over unstreamed hills.
    /// </summary>
    internal void Step(double viewerWorldX, double viewerWorldZ)
    {
        if (disposed) return;

        if (readTerrainLossStamp is not null && readTerrainLossStamp() != lastTerrainLossStamp)
            SuppressUnsupportedDrawnTiles();

        if (!visible) return;

        if (requestsDirty || engine.Vegetation.Read(field).PendingTiles > 0)
        {
            ReadOnlySpan<VegetationTileRequest> requests = engine.Vegetation.ReadRequests(new(field, 0)).Span;
            requestsDirty = false;
            foreach (VegetationTileRequest req in requests)
                QueueRequest(req);
        }

        if (pendingTiles.Count == 0) return;

        prepareGroundCheck?.Invoke();

        double pruneReach = ReachMetres + TileMetres * 2.5;
        double pruneReachSq = pruneReach * pruneReach;
        int committed = 0;
        scratchTileKeys.Clear();

        foreach (KeyValuePair<(long X, long Z), PendingTile> entry in pendingTiles)
        {
            (long tx, long tz) = entry.Key;
            double centreX = (tx + 0.5) * TileMetres;
            double centreZ = (tz + 0.5) * TileMetres;
            double dx = centreX - viewerWorldX;
            double dz = centreZ - viewerWorldZ;
            if (dx * dx + dz * dz > pruneReachSq)
            {
                scratchTileKeys.Add(entry.Key);
                continue;
            }

            if (committed >= MaxTileCommitsPerUpdate) continue;
            if (!AllTreesHaveDrawnGround(tx, tz, entry.Value.Records)) continue;

            VegetationCommitReceipt receipt = engine.Vegetation.CommitTile(
                new VegetationTileCommit(field, tx, tz, entry.Value.Revision, flatSamples, default, default, entry.Value.Records));
            scratchTileKeys.Add(entry.Key);
            if (receipt.Accepted)
            {
                drawnTiles[entry.Key] = entry.Value.Records;
                TilesCommitted++;
                TreesCommitted += entry.Value.Records.Length;
                OnTileCommitted?.Invoke(tx, tz, entry.Value.Records);
                committed++;
            }
        }

        foreach ((long X, long Z) key in scratchTileKeys)
            pendingTiles.Remove(key);
    }

    private void QueueRequest(in VegetationTileRequest req)
    {
        (long X, long Z) key = (req.X, req.Z);
        if (pendingTiles.TryGetValue(key, out PendingTile existing) && existing.Revision == req.Revision)
            return;

        VegetationRecord[] records = PopulateTile(req.X, req.Z);
        if (records.Length == 0)
        {
            // Empty tiles (sea, site pads, bare rock) have no trees that could float; commit immediately.
            pendingTiles.Remove(key);
            VegetationCommitReceipt receipt = engine.Vegetation.CommitTile(
                new VegetationTileCommit(field, req.X, req.Z, req.Revision, flatSamples, default, default, records));
            if (receipt.Accepted)
            {
                drawnTiles.Remove(key);
                TilesCommitted++;
            }
            return;
        }

        pendingTiles[key] = new PendingTile(req.Revision, records);
    }

    private void InvalidateTile(long tx, long tz)
    {
        double margin = TileMetres * 0.25;
        double loX = tx * (double)TileMetres + margin;
        double loZ = tz * (double)TileMetres + margin;
        double hiX = (tx + 1) * (double)TileMetres - margin;
        double hiZ = (tz + 1) * (double)TileMetres - margin;
        requestsDirty = true;
        engine.Vegetation.Invalidate(new(field, loX, loZ, hiX, hiZ));
    }

    private bool AllTreesHaveDrawnGround(long tileX, long tileZ, VegetationRecord[] records)
    {
        if (hasDrawnGroundAt is null) return true;
        double baseX = tileX * (double)TileMetres;
        double baseZ = tileZ * (double)TileMetres;
        for (int i = 0; i < records.Length; i++)
        {
            Vector3 local = records[i].Position;
            if (!hasDrawnGroundAt(baseX + local.X, baseZ + local.Z))
                return false;
        }
        return true;
    }

    internal VegetationReadout ReadStatus() => engine.Vegetation.Read(field);

    // A planted street oak uses the same wood, leaf cards and wind as
    // the trees on the approach. The forest field owns these appearances.
    internal Appearance StreetOak(int kind) => paintedLayers[kind % OakKinds].Near;

    internal void RefreshTown(Vector3 from, Vector3 to) =>
        InvalidateRegion(from.X, from.Z, to.X, to.Z);

    internal void RefreshWideClearing(double x, double z) =>
        InvalidateRegion(x - 36, z - 54, x + 36, z + 36);

    internal void RefreshStreet(double x, double z) =>
        InvalidateRegion(
            x - ChaosCottage.StreetHalfWidth, z + ChaosCottage.StreetFront,
            x + ChaosCottage.StreetHalfWidth, z + ChaosCottage.StreetBack);

    internal void InvalidateRegion(double minX, double minZ, double maxX, double maxZ)
    {
        if (disposed) return;
        double loX = Math.Min(minX, maxX), hiX = Math.Max(minX, maxX);
        double loZ = Math.Min(minZ, maxZ), hiZ = Math.Max(minZ, maxZ);
        long tx0 = (long)Math.Floor(loX / TileMetres);
        long tx1 = (long)Math.Floor(hiX / TileMetres);
        long tz0 = (long)Math.Floor(loZ / TileMetres);
        long tz1 = (long)Math.Floor(hiZ / TileMetres);
        if (pendingTiles.Count > 0)
        {
            scratchTileKeys.Clear();
            foreach ((long tx, long tz) key in pendingTiles.Keys)
            {
                if (key.tx >= tx0 && key.tx <= tx1 && key.tz >= tz0 && key.tz <= tz1)
                    scratchTileKeys.Add(key);
            }
            foreach ((long X, long Z) key in scratchTileKeys)
                pendingTiles.Remove(key);
        }
        requestsDirty = true;
        engine.Vegetation.Invalidate(new(field, loX, loZ, hiX, hiZ));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        // Both near and far appearances are retained by the active layers.
        field.Dispose();
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private void ApplyLayers(ChaosTreeMode next)
    {
        mode = next;
        var active = next switch
        {
            ChaosTreeMode.Cubes => cubeLayers,
            ChaosTreeMode.Painted => paintedLayers,
            _ => hybridLayers,
        };
        for (uint i = 0; i < TotalKinds; i++)
        {
            engine.Vegetation.SetLayer(new VegetationLayerRequest(field, i, active[i].Near, default(OptionalMaterial), 0, ReachMetres) with
            {
                Fade = 1f,
                CastsShadows = true,
            });
            engine.Vegetation.SetLayerDetail(new VegetationLayerDetailRequest(field, i, active[i].Coarser, LodBandMetres));
        }
    }

    private Material CreateLeafSpriteMaterial(IEngineContext eng, string path, Color fallbackColor, int paintedColumns = 0)
    {
        bool painted = paintedColumns > 0;
        RenderResource? tex = null;
        try
        {
            using ContentReference source = eng.Content.OpenReference(new(path));
            tex = Keep(eng.Graphics.OpenResourceFromContent(
                new RenderResourceContentRequest(source, TextureFilter.NearestMipmapped, TextureWrap.Clamp) { Deferred = true }).Handle);
        }
        catch
        {
            tex = null;
        }

        RenderResource? cardShader = null;
        try
        {
            cardShader = Keep(eng.Graphics.OpenResource(new RenderResourceRequest("shaders/foliage-cards.wgsl")).Handle);
        }
        catch
        {
            cardShader = null;
        }

        MaterialRequest req = tex is not null
            ? new MaterialRequest(new Color(1, 1, 1, 1), new RenderResourceReference(tex), 0.84f, new Color(1, 1, 1, 1), Vector3.Zero, 0, true) with
            {
                AlphaMode = MaterialAlphaMode.Mask,
                AlphaCutoff = 0.50f,
                WindBend = 0.011f,
                WindFlutter = painted ? .052f : .16f,
                Foliage = painted ? new(true, new(.13f, .16f, .075f)) : default,
                WindBow = 1.6f,
            }
            : new MaterialRequest(fallbackColor, default, 0.86f, new Color(1, 1, 1, 1), Vector3.Zero, 0, true) with
            {
                WindBend = 0.011f,
                WindFlutter = 0.12f,
                WindBow = 1.6f,
            };

        if (cardShader is not null && tex is not null)
        {
            req = req with
            {
                Shader = new MaterialShader(cardShader, painted
                    ? new Vector4(.19f, .34f, 64f, paintedColumns)
                    : new Vector4(.24f, .50f, 64f, 0f)),
            };
        }

        return Keep(eng.Graphics.CreateMaterial(req));
    }

    private VegetationRecord[] PopulateTile(long tileX, long tileZ)
    {
        const int cellsPerSide = 8; // 8 m spacing candidate grid -> up to 64 trees per 64x64 m tile
        const double cellMetres = TileMetres / cellsPerSide;
        double baseX = tileX * (double)TileMetres;
        double baseZ = tileZ * (double)TileMetres;
        List<VegetationRecord> list = [];

        for (int gz = 0; gz < cellsPerSide; gz++)
        for (int gx = 0; gx < cellsPerSide; gx++)
        {
            uint h = Hash(tileX * cellsPerSide + gx, tileZ * cellsPerSide + gz, land.Seed);
            double jx = ((h & 0xFF) / 255.0) * 0.72 + 0.14;
            double jz = (((h >> 8) & 0xFF) / 255.0) * 0.72 + 0.14;
            double wx = baseX + (gx + jx) * cellMetres;
            double wz = baseZ + (gz + jz) * cellMetres;

            if (Math.Abs(wx) > 3950 || Math.Abs(wz) > 3950) continue;
            if (excludeTree?.Invoke(wx, wz) == true) continue;

            ChaosColumn col = land.ColumnAt(wx, wz);
            if (!col.IsDryLand || col.IsOnSitePad || col.IsOnRoad || col.Slope > 0.50) continue;
            if (col.TopMaterial is ChaosTerrainMaterial.Sand or ChaosTerrainMaterial.Snow or ChaosTerrainMaterial.Ice
                or ChaosTerrainMaterial.RoadCobble or ChaosTerrainMaterial.RoadDirt) continue;
            if (col.TopMaterial == col.BedrockMaterial) continue;

            (double chance, bool preferPine) = col.Biome switch
            {
                Biome.Rainforest => (0.68, false),
                Biome.TemperateForest => (0.58, false),
                Biome.BorealForest => (0.62, true),
                Biome.Grassland => (0.11, false),
                Biome.Shrubland => (0.14, false),
                Biome.ColdSteppe => (0.12, true),
                _ => (0.0, false),
            };
            if (chance <= 0) continue;

            double roll = ((h >> 16) & 0xFFFF) / 65535.0;
            if (roll >= chance) continue;

            double snappedX = Math.Floor(wx / Cube) * Cube;
            double snappedZ = Math.Floor(wz / Cube) * Cube;
            double snappedY = ChaosVoxelPitch.Snap(col.SurfaceY, Cube);

            float localX = (float)(snappedX - baseX);
            float localZ = (float)(snappedZ - baseZ);
            if (localX < 0 || localX >= TileMetres || localZ < 0 || localZ >= TileMetres) continue;

            uint variant = ((h >> 24) & 3u);
            bool usePine = preferPine
                ? ((h & 0x10000000u) != 0 || variant < 3)
                : (((h >> 22) & 3u) == 0 && col.SurfaceY > 18);
            uint layer = usePine ? (uint)OakKinds + variant : variant;
            float yaw = ((h >> 26) & 3u) * (MathF.PI * 0.5f);
            float scale = 0.85f + (((h >> 28) & 15u) / 15f) * 0.38f;

            list.Add(new VegetationRecord(layer, new Vector3(localX, (float)snappedY, localZ), yaw, scale));
        }

        return list.Count == 0 ? [] : [.. list];
    }

    /// <summary>
    /// Exposed faces of 12.5 cm wood cubes with UVs in cells, plus leaf cards at limb tips or pine whorls.
    /// </summary>
    private static MeshResourceCreateRequest BuildHybridTreeMesh(TreeBlueprint bp, Material woodMat, Material leafMat, bool isPine, bool simplified, bool painted)
    {
        List<Vector3> pos = [], norm = [];
        List<Vector2> uv = [];
        List<Color> col = [];
        List<uint> idx = [];

        // Group 0: Small-cube wood trunk & branches (greedy-free exposed face emission over the compact wood grid).
        uint woodStart = 0;
        EmitCubeWoodFaces(bp, simplified ? 2 : 1, painted, pos, norm, uv, col, idx);
        uint woodCount = (uint)idx.Count - woodStart;

        // Group 1: Pixel-art sprite leaf cards anchored directly onto the wood branches.
        uint leafStart = (uint)idx.Count;
        if (isPine)
            EmitPineSpriteCards(bp, simplified, painted, pos, norm, uv, col, idx);
        else
            EmitOakSpriteCards(bp, simplified, painted, pos, norm, uv, col, idx);
        uint leafCount = (uint)idx.Count - leafStart;

        List<MeshGroup> groups = [];
        List<MeshMaterialBinding> bindings = [];
        if (woodCount > 0)
        {
            groups.Add(new MeshGroup(0, woodStart, woodCount));
            bindings.Add(new MeshMaterialBinding(0, woodMat));
        }
        if (leafCount > 0)
        {
            uint slot = (uint)bindings.Count;
            groups.Add(new MeshGroup(slot, leafStart, leafCount));
            bindings.Add(new MeshMaterialBinding(slot, leafMat));
        }

        return new MeshResourceCreateRequest(
            pos.ToArray(), norm.ToArray(), uv.ToArray(), col.ToArray(), idx.ToArray(),
            groups.ToArray(), bindings.ToArray());
    }

    private static void EmitCubeWoodFaces(
        TreeBlueprint bp, int step, bool painted,
        List<Vector3> pos, List<Vector3> norm, List<Vector2> uv, List<Color> col, List<uint> idx)
    {
        int sx = (int)bp.Size.X, sy = (int)bp.Size.Y, sz = (int)bp.Size.Z;
        int fx = (int)bp.Foot.X, fy = (int)bp.Foot.Y, fz = (int)bp.Foot.Z;
        float s = Cube * step;

        bool WoodAt(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= sx || y >= sy || z >= sz) return false;
            return bp.WoodSlots[x + sx * (y + sy * z)] != 0;
        }

        // Subsampled occupancy helper when step == 2 for distant LOD.
        bool BlockWood(int bx, int by, int bz)
        {
            if (step == 1) return WoodAt(bx, by, bz);
            for (int dz = 0; dz < step; dz++)
            for (int dy = 0; dy < step; dy++)
            for (int dx = 0; dx < step; dx++)
                if (WoodAt(bx + dx, by + dy, bz + dz)) return true;
            return false;
        }

        // A little of the local curve in the lighting lets an inclined limb
        // read continuously across its steps. The actual faces stay square.
        Vector3 Outward(int x, int y, int z)
        {
            Vector3 sum = default;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (BlockWood(x + dx * step, y + dy * step, z + dz * step))
                    sum -= new Vector3(dx, dy, dz);
            return sum / MathF.Max(1, sum.Length());
        }

        Vector3 outward = default;
        void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3, float shade)
        {
            uint f = (uint)pos.Count;
            Color c = new(shade, shade, shade, 1f);
            if (painted)
            {
                n = Vector3.Normalize(n + outward * .8f);
                float heel = 1 - Math.Clamp(p0.Y / 1.05f, 0, 1);
                c = new(shade * (1 - heel * .32f), shade * (1 - heel * .08f), shade * (1 - heel * .22f), 1);
            }
            pos.AddRange([p0, p1, p2, p3]);
            norm.AddRange([n, n, n, n]);
            uv.AddRange([uv0, uv1, uv2, uv3]);
            col.AddRange([c, c, c, c]);
            idx.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
        }

        for (int z = 0; z < sz; z += step)
        for (int y = 0; y < sy; y += step)
        for (int x = 0; x < sx; x += step)
        {
            if (!BlockWood(x, y, z)) continue;
            if (painted) outward = Outward(x, y, z);
            float x0 = (x - fx) * Cube, y0 = (y - fy) * Cube, z0 = (z - fz) * Cube;
            float x1 = x0 + s, y1 = y0 + s, z1 = z0 + s;
            // Subtle darker shade under canopy limbs so trunk depth reads crisp.
            float vShade = y < fy + 16 ? 0.96f : 0.86f;
            if (painted) vShade *= float.Lerp(.91f, .44f, Math.Clamp(y0 / bp.CrownCenterMetres.Y, 0, 1));

            if (!BlockWood(x - step, y, z))
                Face(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), -Vector3.UnitX,
                    new(z, y), new(z + step, y), new(z + step, y + step), new(z, y + step), vShade);
            if (!BlockWood(x + step, y, z))
                Face(new(x1, y0, z1), new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), Vector3.UnitX,
                    new(z + step, y), new(z, y), new(z, y + step), new(z + step, y + step), vShade);
            if (!BlockWood(x, y - step, z))
                Face(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), -Vector3.UnitY,
                    new(x, z), new(x + step, z), new(x + step, z + step), new(x, z + step), vShade * 0.85f);
            if (!BlockWood(x, y + step, z))
                Face(new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), new(x0, y1, z0), Vector3.UnitY,
                    new(x, z + step), new(x + step, z + step), new(x + step, z), new(x, z), vShade);
            if (!BlockWood(x, y, z - step))
                Face(new(x1, y0, z0), new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), -Vector3.UnitZ,
                    new(x + step, y), new(x, y), new(x, y + step), new(x + step, y + step), vShade);
            if (!BlockWood(x, y, z + step))
                Face(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), Vector3.UnitZ,
                    new(x, y), new(x + step, y), new(x + step, y + step), new(x, y + step), vShade);
        }
    }

    private static void EmitOakSpriteCards(
        TreeBlueprint bp, bool simplified, bool painted,
        List<Vector3> pos, List<Vector3> norm, List<Vector2> uv, List<Color> col, List<uint> idx)
    {
        Random rng = new((int)bp.Seed + 4109);
        Vector3 crownCenter = bp.CrownCenterMetres;

        // Domed outward-facing tangential leaf facets around each branch clump (like overlapping bush shingles)
        // paired with grazing-angle Bayer dissolve in foliage-cards.wgsl so paper-thin edge slices never show.
        Vector3[] domeDirs = simplified
            ? [Vector3.Normalize(new(1, 0.55f, 0)), Vector3.Normalize(new(-0.5f, 0.55f, 0.866f)), Vector3.Normalize(new(-0.5f, 0.55f, -0.866f))]
            : [
                Vector3.Normalize(new(1.0f, 0.35f, 0.1f)),
                Vector3.Normalize(new(-0.5f, 0.35f, 0.866f)),
                Vector3.Normalize(new(-0.5f, 0.35f, -0.866f)),
                Vector3.Normalize(new(0.25f, 0.85f, 0.45f)),
                Vector3.Normalize(new(-0.35f, 0.85f, -0.35f)),
                Vector3.Normalize(new(0.1f, -0.65f, 0.75f)),
            ];

        Random sprays = new((int)bp.Seed + 8039);
        foreach (CanopyClump clump in bp.Clumps)
        {
            Vector3 c = clump.CenterMetres;
            float r = clump.RadiusMetres * 1.12f;
            float spin = (float)(rng.NextDouble() * Math.Tau);
            Quaternion spinQ = Quaternion.CreateFromAxisAngle(Vector3.UnitY, spin);
            // Follow the branch, leaving occasional openings between its two lobes.
            float fullness = painted ? .87f + .32f * sprays.NextSingle() : 1;
            float height = painted ? .68f + .25f * sprays.NextSingle() : .92f;

            foreach (Vector3 rawDir in domeDirs)
            {
                Vector3 dir = Vector3.Normalize(Vector3.Transform(rawDir, spinQ));
                Vector3 facetCenter = c + dir * (r * 0.36f);
                Vector3 fromCrown = facetCenter - crownCenter;
                Vector3 sphereNormal = fromCrown.LengthSquared() > 1e-4f
                    ? Vector3.Normalize(fromCrown + Vector3.UnitY * 0.60f)
                    : Vector3.UnitY;

                // Build a tangent frame perpendicular to `dir` (facing outward from the leafy clump).
                Vector3 refUp = MathF.Abs(dir.Y) > 0.92f ? Vector3.UnitX : Vector3.UnitY;
                Vector3 right = Vector3.Normalize(Vector3.Cross(refUp, dir));
                Vector3 up = Vector3.Cross(dir, right);
                float cardScale = r * (0.86f + (float)rng.NextDouble() * 0.24f);
                Vector3 rVec = right * (cardScale * fullness);
                Vector3 uVec = up * (cardScale * height);

                float sunFactor = Math.Clamp(0.50f + 0.50f * Vector3.Dot(sphereNormal, Vector3.UnitY), 0.30f, 1.0f);
                Color botC = new(0.62f + 0.28f * sunFactor, 0.66f + 0.26f * sunFactor, 0.60f + 0.20f * sunFactor, 0.65f);
                Color topC = new(0.82f + 0.30f * sunFactor, 0.86f + 0.28f * sunFactor, 0.74f + 0.22f * sunFactor, 1.0f);
                if (painted)
                {
                    // Start in the cool shade of the fork. Let the shared crown normal
                    // and the actual sunlight decide which upper sprays catch the light.
                    float open = Math.Clamp(.52f + fromCrown.Y * .26f, 0, 1);
                    botC = new(.27f + .19f * open, .39f + .18f * open, .64f + .13f * open, .12f);
                    topC = new(.63f + .53f * open, .75f + .36f * open, .89f + .19f * open, .92f);
                    sphereNormal = Vector3.Normalize(sphereNormal + dir * .24f);
                }

                // Bow the centre out slightly so a spray wraps around the branch.
                Vector3 peak = facetCenter + dir * (cardScale * (painted ? .12f : .24f));
                uint f = (uint)pos.Count;
                pos.AddRange([
                    facetCenter - rVec - uVec,
                    facetCenter + rVec - uVec,
                    facetCenter + rVec + uVec,
                    facetCenter - rVec + uVec,
                    peak,
                ]);
                norm.AddRange([sphereNormal, sphereNormal, sphereNormal, sphereNormal, sphereNormal]);
                float left = painted ? sprays.Next(4) * .25f : 0f;
                float rightU = left + (painted ? .25f : 1f);
                uv.AddRange([new(left, 1), new(rightU, 1), new(rightU, 0), new(left, 0), new((left + rightU) * .5f, .5f)]);
                col.AddRange([botC, botC, topC, topC, topC]);
                idx.AddRange([
                    f + 0, f + 1, f + 4,
                    f + 1, f + 2, f + 4,
                    f + 2, f + 3, f + 4,
                    f + 3, f + 0, f + 4,
                ]);

                // Short outlying sprays split the long rim of the central mass. Drop
                // them with the fine branches on the far mesh.
                if (painted && !simplified)
                {
                    float side = sprays.Next(2) == 0 ? -1 : 1;
                    Vector3 tip = facetCenter + rVec * (side * .67f) + uVec * (sprays.NextSingle() - .52f);
                    Vector3 across = (rVec + dir * (side * r * .46f)) * .43f;
                    Vector3 rise = (uVec - rVec * (.23f * side)) * .48f;
                    uint start = (uint)pos.Count;
                    pos.AddRange([tip - across - rise, tip + across - rise, tip + across + rise, tip - across + rise]);
                    norm.AddRange([sphereNormal, sphereNormal, sphereNormal, sphereNormal]);
                    uv.AddRange([new(rightU, 1), new(left, 1), new(left, 0), new(rightU, 0)]);
                    col.AddRange([botC, botC, topC, topC]);
                    idx.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
                }
            }
        }
    }

    private static void EmitPineSpriteCards(
        TreeBlueprint bp, bool simplified, bool painted,
        List<Vector3> pos, List<Vector3> norm, List<Vector2> uv, List<Color> col, List<uint> idx)
    {
        Random rng = new((int)bp.Seed + 5201);
        int armsPerWhorl = simplified ? 3 : 6;
        int stride = simplified ? 2 : 1;

        for (int i = 0; i < bp.Clumps.Count; i += stride)
        {
            CanopyClump whorl = bp.Clumps[i];
            float y = whorl.CenterMetres.Y;
            float reach = whorl.RadiusMetres;
            float frac = i / (float)Math.Max(1, bp.Clumps.Count - 1);
            float cardLen = MathF.Max(0.85f, reach * 1.32f);
            float cardWide = MathF.Max(0.70f, reach * 1.08f);

            for (int a = 0; a < armsPerWhorl; a++)
            {
                float yaw = a * (MathF.Tau / armsPerWhorl) + i * 0.65f + (float)(rng.NextDouble() * 0.35);
                Vector3 outDir = new(MathF.Cos(yaw), 0, MathF.Sin(yaw));
                Vector3 side = new(-outDir.Z, 0, outDir.X);

                // Drooping conifer bough plane angling down & outward from the cube trunk (classic Shot 4 spruce profile!).
                Vector3 anchor = new(whorl.CenterMetres.X, y + 0.12f, whorl.CenterMetres.Z);
                float length = painted ? cardLen * (.74f + .41f * rng.NextSingle()) : cardLen;
                float droop = .34f - .12f * frac;
                if (painted) droop += rng.NextSingle() * .26f - .13f;
                Vector3 tip = anchor + outDir * length - Vector3.UnitY * (length * droop);
                Vector3 halfW = side * (cardWide * 0.5f);
                Vector3 n = Vector3.Normalize(outDir * 0.55f + Vector3.UnitY * 0.84f);

                float shade = 0.72f + 0.35f * frac;
                Color innerC = new(shade * 0.68f, shade * 0.74f, shade * 0.72f, 0.25f);
                Color outerC = new(shade * 1.04f, shade * 1.06f, shade * 0.96f, 1.0f);
                if (painted)
                {
                    innerC = new(.33f * shade, .44f * shade, .69f * shade, .12f);
                    outerC = new(.84f * shade, .95f * shade, 1.11f * shade, .92f);
                }

                uint f = (uint)pos.Count;
                pos.AddRange([anchor - halfW * 0.7f, anchor + halfW * 0.7f, tip + halfW, tip - halfW]);
                norm.AddRange([n, n, n, n]);
                uv.AddRange([new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0)]);
                col.AddRange([innerC, innerC, outerC, outerC]);
                idx.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);

                if (painted)
                {
                    // The flat sprays hang in two skirts along the central rib.
                    // Turn the atlas along the bough and start the forks partway out.
                    int lastSide = simplified ? -1 : 1;
                    for (int hand = -1; hand <= lastSide; hand += 2)
                    {
                        Vector3 fork = Vector3.Lerp(anchor, tip, hand == 1 ? .22f : .08f);
                        Vector3 end = Vector3.Lerp(fork, tip, .90f) + hand * halfW * .49f;
                        Vector3 across = (halfW * .39f) - hand * Vector3.UnitY * (.24f * cardWide);
                        Vector3 tilted = Vector3.Normalize(n + side * (hand * .48f));
                        uint start = (uint)pos.Count;
                        pos.AddRange([fork - across, fork + across, end + across, end - across]);
                        norm.AddRange([tilted, tilted, tilted, tilted]);
                        uv.AddRange([new(0, 1), new(1, 1), new(1, 0), new(0, 0)]);
                        col.AddRange([innerC, innerC, outerC, outerC]);
                        idx.AddRange([start, start + 1, start + 2, start, start + 2, start + 3]);
                    }
                }
                else if (!simplified)
                {
                    Vector3 upFin = Vector3.UnitY * (cardWide * 0.44f);
                    uint f2 = (uint)pos.Count;
                    pos.AddRange([anchor - upFin * 0.35f, tip - upFin * 0.35f, tip + upFin * 0.65f, anchor + upFin * 0.65f]);
                    norm.AddRange([n, n, n, n]);
                    uv.AddRange([new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0)]);
                    col.AddRange([innerC, outerC, outerC, innerC]);
                    idx.AddRange([f2, f2 + 1, f2 + 2, f2, f2 + 2, f2 + 3]);
                }
            }
        }

        // Crossed spire tuft anchored seamlessly into the top whorl (no floating gap).
        if (bp.Clumps.Count > 0)
        {
            Vector3 top = bp.Clumps[^1].CenterMetres - Vector3.UnitY * 0.15f;
            float w = 0.78f, h = 1.55f;
            Color tipC = new(0.96f, 1.02f, 0.90f, 1f);
            for (int c = 0; c < 2; c++)
            {
                Vector3 across = c == 0 ? Vector3.UnitX * w : Vector3.UnitZ * w;
                uint f = (uint)pos.Count;
                pos.AddRange([top - across - Vector3.UnitY * 0.35f, top + across - Vector3.UnitY * 0.35f, top + across + Vector3.UnitY * h, top - across + Vector3.UnitY * h]);
                norm.AddRange([Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY]);
                uv.AddRange([new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0)]);
                col.AddRange([tipC, tipC, tipC, tipC]);
                idx.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
            }
        }
    }

    private static uint Hash(long x, long z, ulong seed)
    {
        ulong v = (ulong)x * 0x9E3779B185EBCA87UL ^ (ulong)z * 0xC2B2AE3D27D4EB4FUL ^ seed * 0x165667B19E3779F9UL;
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return (uint)(v ^ (v >> 31));
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }

    private readonly record struct CanopyClump(Vector3 CenterMetres, float RadiusMetres);

    /// <summary>
    /// Shared small-cube blueprint for one tree variant: holds both the complete cube grid (wood + leaves) for
    /// <see cref="ChaosTreeMode.Cubes"/> AND the wood-only cube grid + canopy clump anchors for
    /// <see cref="ChaosTreeMode.HybridSprites"/>.
    /// </summary>
    private sealed record TreeBlueprint(
        uint Seed,
        VoxelBodyCell Size,
        VoxelBodyCell Foot,
        uint[] FullSlots,
        uint[] WoodSlots,
        List<CanopyClump> Clumps,
        Vector3 CrownCenterMetres)
    {
        // The painted oak grows back to the same crown. GrowOak records the
        // summit, then a primary and an inset leaf clump for each branch tip.
        internal TreeBlueprint WithForkedOak()
        {
            Random rng = new((int)Seed + 9307);
            float Between(float lo, float hi) => float.Lerp(lo, hi, rng.NextSingle());
            static Vector3 Direction(float angle) => new(MathF.Cos(angle), 0, MathF.Sin(angle));

            Dictionary<(int X, int Y, int Z), uint> wood = [];
            Vector3 up = Vector3.UnitY;
            Vector3 summit = Clumps[0].CenterMetres / Cube;
            float radius = summit.Y * Between(.071f, .089f);
            Vector3 bend = Direction(Between(0, MathF.Tau)) * Between(2.1f, 4.8f);
            Vector3 Axis(float t) => summit * t + bend * (MathF.Sin(t * 3.14f) * .96f + MathF.Sin(t * 6.28f) * .25f);
            float Width(float t) => radius * (1 - .34f * t - .43f * t * t);

            Taper(-up * BuriedCubes, Vector3.Zero, radius * .92f, radius * 1.24f);
            for (int k = 0; k < 8; k++)
                Taper(Axis(k / 8f), Axis((k + 1) / 8f), Width(k / 8f), Width((k + 1) / 8f));

            // Stagger the buttresses where they join the trunk and run into the soil.
            float phase = Between(0, MathF.Tau);
            for (int i = 0; i < 5; i++)
            {
                Vector3 dir = Direction(phase + i * MathF.Tau / 5 + Between(-.33f, .33f));
                Vector3 start = Axis(Between(.14f, .29f)) + dir * radius * .51f;
                Vector3 knuckle = dir * radius * Between(.94f, 1.31f) + up * Between(1.4f, 3.2f);
                Vector3 end = dir * radius * Between(1.95f, 2.83f) + Vector3.Cross(dir, up) * Between(-2, 2) - up * 1.25f;
                Taper(start, knuckle, radius * .37f, radius * .55f);
                Taper(knuckle, end, radius * .55f, .85f);
            }

            // Neighbouring tips share a heavy limb. An odd last tip gets a smaller limb of its own.
            Vector3[] tips = Clumps.Where((_, index) => index % 2 == 1)
                .Select(c => c.CenterMetres / Cube)
                .OrderBy(p => MathF.Atan2(p.Z - summit.Z, p.X - summit.X)).ToArray();
            int offset = rng.Next(tips.Length);
            for (int i = 0; 2 * i < tips.Length; i++)
            {
                bool split = 2 * i + 1 < tips.Length;
                Vector3 a = tips[(offset + 2 * i) % tips.Length];
                Vector3 b = split ? tips[(offset + 2 * i + 1) % tips.Length] : a;
                Vector3 fork = Axis(.335f + i * .108f + Between(-.06f, .075f));
                Vector3 target = Vector3.Lerp(a, b, Between(.25f, .68f));
                Vector3 side = Vector3.Cross(Vector3.Normalize((target - fork) with { Y = 0 }), up);
                Vector3 elbow = Vector3.Lerp(fork, target, Between(.39f, .58f))
                    + up * Between(-3, 3) + side * Between(-3.2f, 3.2f);
                float r = radius * (split ? .72f : .50f) * (1 - .065f * i);
                Vector3 shoulder = Vector3.Lerp(fork, elbow, .33f) + up * Between(.3f, 2.6f);
                Taper(fork - up * r, shoulder, r * 1.18f, r * .98f);
                Taper(shoulder, elbow, r * 1.03f, r * .81f);
                Reach(a, MathF.Max(1.33f, r * .70f));
                if (split) Reach(b, MathF.Max(1.13f, r * .58f));

                void Reach(Vector3 tip, float size)
                {
                    Vector3 wrist = Vector3.Lerp(elbow, tip, .60f) - up * Between(1.2f, 4.2f) + side * Between(-3.1f, 3.1f);
                    Taper(elbow, wrist, size, 1.16f);
                    Taper(wrist, tip, 1.16f, .83f);
                }
            }

            return Pack(Seed, wood, wood, Clumps.Select(c => (c.CenterMetres / Cube, c.RadiusMetres / Cube)).ToList());

            // Fill cells by distance to the continuous limb, so the diagonal
            // faces taper without a regular string of bulges along the turn.
            void Taper(Vector3 start, Vector3 end, float baseRadius, float tipRadius)
            {
                Vector3 axis = end - start;
                float inverse = 1 / Math.Max(.01f, axis.LengthSquared());
                Vector3 extent = new(Math.Max(baseRadius, tipRadius));
                Vector3 lo = Vector3.Min(start, end) - extent;
                Vector3 hi = Vector3.Max(start, end) + extent;
                for (int z = (int)MathF.Ceiling(lo.Z); z <= hi.Z; z++)
                for (int y = (int)MathF.Ceiling(lo.Y); y <= hi.Y; y++)
                for (int x = (int)MathF.Ceiling(lo.X); x <= hi.X; x++)
                {
                    Vector3 delta = new Vector3(x, y, z) - start;
                    float t = Math.Clamp(Vector3.Dot(delta, axis) * inverse, 0, 1);
                    float width = float.Lerp(baseRadius, tipRadius, t);
                    if ((delta - t * axis).LengthSquared() <= width * width) wood[(x, y, z)] = ChaosTreeSlot.OakBark;
                }
            }
        }

        internal static TreeBlueprint GrowOak(uint seed)
        {
            // Modeled after csharp-cube-look's Growth.Tree: flared knotted roots, leaning trunk, curving spreading limbs,
            // and layered multi-lobe leaf bunches (dark core -> mid leaf -> sunlit tips).
            Random rng = new((int)seed);
            float high = rng.Next(66, 92); // 8.25..11.5 m tall
            float spread = high * 0.48f;
            float thick = high * 0.056f;

            Dictionary<(int X, int Y, int Z), uint> full = [];
            Dictionary<(int X, int Y, int Z), uint> wood = [];
            List<(Vector3 Pos, float Radius)> rawClumps = [];

            void SetWood(int x, int y, int z)
            {
                full[(x, y, z)] = ChaosTreeSlot.OakBark;
                wood[(x, y, z)] = ChaosTreeSlot.OakBark;
            }

            void Disc(Vector3 at, float radius, float knotted)
            {
                int reach = (int)(radius * (1f + knotted)) + 1;
                int cx = (int)MathF.Round(at.X), cy = (int)MathF.Round(at.Y), cz = (int)MathF.Round(at.Z);
                for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    float turn = MathF.Atan2(dz, dx);
                    float edge = radius * (1f + knotted * MathF.Sin(turn * 5f + seed));
                    if (MathF.Sqrt(dx * dx + dz * dz) <= edge) SetWood(cx + dx, cy, cz + dz);
                }
            }

            void BallWood(Vector3 at, float radius)
            {
                int reach = (int)radius + 1;
                int cx = (int)MathF.Round(at.X), cy = (int)MathF.Round(at.Y), cz = (int)MathF.Round(at.Z);
                float rSq = radius * radius + 0.4f;
                for (int dz = -reach; dz <= reach; dz++)
                for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                    if (dx * dx + dy * dy + dz * dz <= rSq) SetWood(cx + dx, cy + dy, cz + dz);
            }

            void Bunch(Vector3 at, float radius, float flat, float faces, bool darkOnly)
            {
                float h = radius * flat;
                for (int y = (int)MathF.Floor(at.Y - h); y <= at.Y + h; y++)
                {
                    float up = (y + 0.5f - at.Y) / h;
                    float reachSq = radius * radius * (1f - up * up);
                    if (reachSq <= 0) continue;
                    float light = up + 0.55f * faces;
                    uint slot = darkOnly
                        ? ChaosTreeSlot.OakLeafDark
                        : light > 0.42f ? ChaosTreeSlot.OakLeafLight
                        : light < -0.38f ? ChaosTreeSlot.OakLeafDark
                        : ChaosTreeSlot.OakLeaf;
                    for (int z = (int)MathF.Floor(at.Z - radius); z <= at.Z + radius; z++)
                    for (int x = (int)MathF.Floor(at.X - radius); x <= at.X + radius; x++)
                    {
                        float dx = x + 0.5f - at.X, dz = z + 0.5f - at.Z;
                        if (dx * dx + dz * dz <= reachSq && !full.ContainsKey((x, y, z)))
                            full[(x, y, z)] = slot;
                    }
                }
            }

            void AddClump(Vector3 at, float radius, uint clumpSeed)
            {
                rawClumps.Add((at, radius));
                const float flat = 0.76f, golden = 2.39996f;
                float bunchR = Math.Clamp(radius * 0.34f, 1.8f, 5.2f);
                Bunch(at, radius * 0.78f, flat, 0f, darkOnly: true);
                int count = Math.Clamp((int)(2.8f * radius * radius / (bunchR * bunchR)), 6, 22);
                Random cRng = new((int)clumpSeed);
                for (int i = 0; i < count; i++)
                {
                    float up = 1f - 2f * (i + 0.5f) / count;
                    float ring = MathF.Sqrt(Math.Max(0f, 1f - up * up));
                    float turn = i * golden + (float)cRng.NextDouble() * 1.1f;
                    Vector3 dir = new(ring * MathF.Cos(turn), up * flat, ring * MathF.Sin(turn));
                    Bunch(at + dir * radius * (0.74f + 0.24f * (float)cRng.NextDouble()),
                        bunchR * (0.74f + 0.56f * (float)cRng.NextDouble()), 0.82f, up, darkOnly: false);
                }
            }

            // Trunk with flared roots extending BuriedCubes below y = 0.
            Vector3 lean = new((float)(rng.NextDouble() - 0.5) * 0.26f, 1f, (float)(rng.NextDouble() - 0.5) * 0.26f);
            Vector3 at = new(0, -BuriedCubes, 0);
            int trunkSteps = (int)(high * 0.58f) + BuriedCubes;
            for (int s = 0; s < trunkSteps; s++, at += lean)
            {
                float share = s / (float)trunkSteps;
                float flare = 1.25f * MathF.Exp(-Math.Max(0, s - BuriedCubes) / (high * 0.06f));
                float radius = thick * (1.02f - 0.48f * share + flare);
                Disc(at, radius, share < 0.22f ? 0.32f : 0.12f);
            }

            // Crown summit clump + 6–8 gnarled spreading limbs.
            AddClump(at + new Vector3(0, high * 0.10f, 0), spread * 0.42f, seed + 50);
            int limbs = rng.Next(6, 9);
            for (int l = 0; l < limbs; l++)
            {
                float turn = l * 2.39996f + (float)rng.NextDouble() * 0.65f;
                float from = 0.34f + 0.24f * l / limbs;
                Vector3 limbAt = new(lean.X * (from * high + BuriedCubes), from * high, lean.Z * (from * high + BuriedCubes));
                Vector3 outDir = new(MathF.Cos(turn), 0, MathF.Sin(turn));
                Vector3 side = new(-outDir.Z, 0, outDir.X);
                float len = spread * (0.58f + 0.38f * (float)rng.NextDouble());
                float rise = 0.32f + 0.54f * (float)rng.NextDouble();
                float leafR = spread * (0.28f + 0.11f * (float)rng.NextDouble());
                int steps = Math.Max(4, (int)(len * 1.1f));
                for (int s = 0; s < steps; s++)
                {
                    float share = s / (float)steps;
                    limbAt += (outDir + Vector3.UnitY * rise * (0.4f + share) + side * 0.45f * MathF.Sin(share * 5f + seed + l)) * (len / steps);
                    BallWood(limbAt, Math.Max(0.8f, thick * 0.55f * (1f - 0.72f * share)));
                }
                AddClump(limbAt, leafR, seed + 70 + (uint)l * 17);
                AddClump(limbAt - outDir * leafR * 0.75f + side * leafR * 0.5f + new Vector3(0, leafR * 0.38f, 0), leafR * 0.78f, seed + 190 + (uint)l * 17);
            }

            return Pack(seed, full, wood, rawClumps);
        }

        internal static TreeBlueprint GrowPine(uint seed)
        {
            // Towering serrated mountain conifer inspired by Shot 4 & csharp-cube-look Growth.Pine.
            Random rng = new((int)seed);
            int high = rng.Next(78, 112); // 9.75..14.0 m tall alpine spruce/pine
            int trunkRadius = Math.Max(2, high / 38);

            Dictionary<(int X, int Y, int Z), uint> full = [];
            Dictionary<(int X, int Y, int Z), uint> wood = [];
            List<(Vector3 Pos, float Radius)> whorls = [];

            void SetWood(int x, int y, int z)
            {
                full[(x, y, z)] = ChaosTreeSlot.PineBark;
                wood[(x, y, z)] = ChaosTreeSlot.PineBark;
            }

            // Straight tapering trunk extending BuriedCubes below ground.
            for (int y = -BuriedCubes; y < high - 3; y++)
            {
                float t = Math.Max(0f, y / (float)high);
                float r = y < 4 ? trunkRadius * 1.25f : trunkRadius * (1f - 0.65f * t);
                int ir = (int)MathF.Ceiling(r);
                for (int dz = -ir; dz <= ir; dz++)
                for (int dx = -ir; dx <= ir; dx++)
                    if (dx * dx + dz * dz <= r * r + 0.25f) SetWood(dx, y, dz);
            }

            int startY = high / 6;
            int tierSpacing = Math.Max(6, high / 12);
            for (int up = startY; up < high + 2; up++)
            {
                float share = (up - startY) / (float)(high + 2 - startY);
                float within = ((up - startY) % tierSpacing) / (float)tierSpacing;
                float reach = (1f - share) * high * 0.26f * (1.18f - 0.62f * within) + 0.8f;
                int ir = (int)MathF.Ceiling(reach) + 1;

                // Record whorl anchor once per tier for hybrid pine-bough sprite cards + add subtle cube stub branches.
                if ((up - startY) % tierSpacing == 0)
                {
                    whorls.Add((new Vector3(0, up + 1.5f, 0), reach));
                    int stubLen = Math.Max(1, (int)(reach * 0.42f));
                    for (int arm = 0; arm < 4; arm++)
                    {
                        float a = arm * (MathF.PI * 0.5f) + up * 0.4f;
                        for (int s = 1; s <= stubLen; s++)
                            SetWood((int)MathF.Round(MathF.Cos(a) * s), up, (int)MathF.Round(MathF.Sin(a) * s));
                    }
                }

                for (int dz = -ir; dz <= ir; dz++)
                for (int dx = -ir; dx <= ir; dx++)
                {
                    float off = MathF.Sqrt(dx * dx + dz * dz);
                    float ragged = 1.9f * (float)rng.NextDouble();
                    if (off > reach - ragged) continue;
                    if (full.ContainsKey((dx, up, dz))) continue;
                    uint slot = (within < 0.28f || off < reach * 0.45f)
                        ? ChaosTreeSlot.PineNeedleDark
                        : (within > 0.72f && off > reach * 0.55f) ? ChaosTreeSlot.PineNeedleLight
                        : ChaosTreeSlot.PineNeedle;
                    full[(dx, up, dz)] = slot;
                }
            }

            for (int dy = 0; dy < 5; dy++) full[(0, high + 1 + dy, 0)] = ChaosTreeSlot.PineNeedleLight;

            return Pack(seed, full, wood, whorls);
        }

        private static TreeBlueprint Pack(
            uint seed,
            Dictionary<(int X, int Y, int Z), uint> full,
            Dictionary<(int X, int Y, int Z), uint> wood,
            List<(Vector3 Pos, float Radius)> rawClumps)
        {
            int x0 = 0, x1 = 0, y0 = -BuriedCubes, y1 = 0, z0 = 0, z1 = 0;
            foreach ((int x, int y, int z) in full.Keys)
            {
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
                if (z < z0) z0 = z;
                if (z > z1) z1 = z;
            }

            int sx = x1 - x0 + 1, sy = y1 - y0 + 1, sz = z1 - z0 + 1;
            uint[] fullArr = new uint[sx * sy * sz];
            foreach (((int x, int y, int z), uint slot) in full)
                fullArr[(x - x0) + sx * ((y - y0) + sy * (z - z0))] = slot;
            uint[] woodArr = fullArr;
            if (!ReferenceEquals(full, wood))
            {
                woodArr = new uint[fullArr.Length];
                foreach (((int x, int y, int z), uint slot) in wood)
                    woodArr[(x - x0) + sx * ((y - y0) + sy * (z - z0))] = slot;
            }

            List<CanopyClump> clumps = new(rawClumps.Count);
            Vector3 avg = Vector3.Zero;
            foreach ((Vector3 pos, float rad) in rawClumps)
            {
                Vector3 mPos = pos * Cube;
                clumps.Add(new CanopyClump(mPos, rad * Cube));
                avg += mPos;
            }
            if (clumps.Count > 0) avg /= clumps.Count;

            return new TreeBlueprint(
                seed,
                new VoxelBodyCell((uint)sx, (uint)sy, (uint)sz),
                new VoxelBodyCell((uint)(-x0), (uint)(-y0), (uint)(-z0)),
                fullArr,
                woodArr,
                clumps,
                avg);
        }
    }
}
