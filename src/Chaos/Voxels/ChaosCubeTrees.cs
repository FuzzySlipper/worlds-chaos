using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Chaos.Voxels;

/// <summary>
/// Small-cube oak and pine forests planted deterministically over <see cref="ChaosLand"/> via <c>engine.Vegetation</c>.
/// Attached to Ring 0's <see cref="SpatialSession"/> so trees automatically track <c>WorldOrigin</c> rebases and
/// stream lazily in 64 m tiles across the entire 8.192 km country with 3 coarse cube-mesh LOD levels.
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
    private readonly List<IDisposable> owned = [];
    private readonly VegetationField field;
    private readonly float[] flatSamples = new float[4 * 4];
    private bool disposed;

    internal ChaosCubeTrees(IEngineContext engine, SpatialSession session, ChaosLand land, ChaosVoxelPalette palette, Camera? followCamera, double focusX, double focusZ)
    {
        this.engine = engine;
        this.land = land;

        long t0 = Stopwatch.GetTimestamp();
        TreeTemplate[] templates = new TreeTemplate[TotalKinds];
        Parallel.For(0, TotalKinds, i =>
        {
            templates[i] = i < OakKinds
                ? TreeTemplate.GrowOak((uint)(100 + i * 997))
                : TreeTemplate.GrowPine((uint)(500 + (i - OakKinds) * 1013));
        });
        GrowMilliseconds = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

        long t1 = Stopwatch.GetTimestamp();
        VegetationFocus focus = followCamera is not null
            ? VegetationFocus.Following(followCamera)
            : VegetationFocus.At(focusX, 0, focusZ);
        field = Keep(engine.Vegetation.Create(new VegetationFieldCreateRequest(session, TileMetres, 1, focus)));
        VoxelSceneMaterialBinding[] swaying = palette.CreateSwayingTreeBindings(engine, owned);

        for (uint i = 0; i < TotalKinds; i++)
        {
            TreeTemplate tpl = templates[i];
            CubeMeshRequest req = new CubeMeshRequest(tpl.Size, Cube, tpl.Foot, tpl.Slots, swaying) with
            {
                CornerOcclusion = ChaosVoxelPalette.CornerShade,
                Deferred = true,
            };
            Appearance MakeLod(uint step) =>
                Keep(engine.Graphics.CreateMeshAppearance(Keep(engine.Graphics.CreateCubeMesh(req with { Step = step }))));

            engine.Vegetation.SetLayer(new VegetationLayerRequest(field, i, MakeLod(1), default(OptionalMaterial), 0, ReachMetres) with
            {
                Fade = 1f,
                CastsShadows = true,
            });
            engine.Vegetation.SetLayerDetail(new VegetationLayerDetailRequest(
                field,
                i,
                CoarserLods.Select(l => VegetationLod.Mesh(MakeLod(l.Step), l.FromMetres)).ToArray(),
                LodBandMetres));
        }
        MeshMilliseconds = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
    }

    internal double GrowMilliseconds { get; }
    internal double MeshMilliseconds { get; }
    internal int TilesCommitted { get; private set; }
    internal long TreesCommitted { get; private set; }

    /// <summary>Answers pending 64 m tile requests from the Engine with deterministic small-cube tree placements.</summary>
    internal void Step()
    {
        if (disposed) return;
        VegetationReadout readout = engine.Vegetation.Read(field);
        if (readout.PendingTiles == 0) return;

        VegetationTileRequest[] requests = engine.Vegetation.ReadRequests(new(field, MaxTileCommitsPerUpdate)).ToArray();
        foreach (VegetationTileRequest req in requests)
        {
            VegetationRecord[] records = PopulateTile(req.X, req.Z);
            engine.Vegetation.CommitTile(new VegetationTileCommit(field, req.X, req.Z, req.Revision, flatSamples, default, default, records));
            TilesCommitted++;
            TreesCommitted += records.Length;
        }
    }

    internal VegetationReadout ReadStatus() => engine.Vegetation.Read(field);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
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

            // Keep inside generated country bounds with margin.
            if (Math.Abs(wx) > 3950 || Math.Abs(wz) > 3950) continue;

            ChaosColumn col = land.ColumnAt(wx, wz);
            if (!col.IsDryLand || col.IsOnSitePad || col.IsOnRoad || col.Slope > 0.50) continue;
            if (col.TopMaterial is ChaosTerrainMaterial.Sand or ChaosTerrainMaterial.Snow or ChaosTerrainMaterial.Ice
                or ChaosTerrainMaterial.RoadCobble or ChaosTerrainMaterial.RoadDirt) continue;
            if (col.TopMaterial == col.BedrockMaterial) continue;

            (double chance, bool preferPine) = col.Biome switch
            {
                Biome.Rainforest => (0.68, false),
                Biome.TemperateForest => (0.56, false),
                Biome.BorealForest => (0.60, true),
                Biome.Grassland => (0.09, false),
                Biome.Shrubland => (0.12, false),
                Biome.ColdSteppe => (0.10, true),
                _ => (0.0, false),
            };
            if (chance <= 0) continue;

            double roll = ((h >> 16) & 0xFFFF) / 65535.0;
            if (roll >= chance) continue;

            // Snap to 0.125 m cube grid and quarter turns so tree voxels align cleanly with terrain cubes.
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
            float scale = 0.85f + (((h >> 28) & 15u) / 15f) * 0.35f;

            list.Add(new VegetationRecord(layer, new Vector3(localX, (float)snappedY, localZ), yaw, scale));
        }

        return list.Count == 0 ? [] : [.. list];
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

    private sealed record TreeTemplate(VoxelBodyCell Size, VoxelBodyCell Foot, uint[] Slots)
    {
        internal static TreeTemplate GrowOak(uint seed)
        {
            Random rng = new((int)seed);
            int trunkHeight = rng.Next(26, 38); // 3.25..4.75 m trunk
            int crownRadius = rng.Next(18, 25); // 2.25..3.1 m canopy reach
            int totalHeight = trunkHeight + (int)(crownRadius * 2.1f) + 14 + BuriedCubes;
            int width = (int)(crownRadius * 3.1f) + 10;
            int cx = width / 2, cz = width / 2;
            uint[] grid = new uint[width * totalHeight * width];

            void Set(int x, int y, int z, uint slot)
            {
                if (x < 0 || y < 0 || z < 0 || x >= width || y >= totalHeight || z >= width) return;
                grid[x + width * (y + totalHeight * z)] = slot;
            }

            // Flared trunk extending BuriedCubes below ground so hillsides never expose floating roots.
            for (int y = 0; y < BuriedCubes + trunkHeight; y++)
            {
                float t = Math.Max(0f, (y - BuriedCubes) / (float)trunkHeight);
                float r = y < BuriedCubes + 5 ? 2.7f : 2.1f - t * 0.75f;
                int ir = (int)MathF.Ceiling(r);
                for (int dz = -ir; dz <= ir; dz++)
                for (int dx = -ir; dx <= ir; dx++)
                    if (dx * dx + dz * dz <= r * r)
                        Set(cx + dx, y, cz + dz, ChaosTreeSlot.OakBark);
            }

            // 5–7 spreading asymmetric boughs ending in rounded, unclipped leafy clusters.
            int boughs = rng.Next(5, 8);
            int crownBaseY = BuriedCubes + trunkHeight - 5;
            for (int b = 0; b < boughs; b++)
            {
                float angle = b * (MathF.Tau / boughs) + (float)(rng.NextDouble() * 0.55 - 0.275);
                float reach = crownRadius * (0.48f + (float)rng.NextDouble() * 0.36f);
                float rise = crownRadius * (0.36f + (float)rng.NextDouble() * 0.48f);
                int steps = (int)reach + 4;
                for (int s = 0; s <= steps; s++)
                {
                    float u = s / (float)steps;
                    int bx = cx + (int)MathF.Round(MathF.Cos(angle) * reach * u);
                    int by = crownBaseY + (int)MathF.Round(rise * u);
                    int bz = cz + (int)MathF.Round(MathF.Sin(angle) * reach * u);
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (dx * dx + dy * dy + dz * dz <= (u < 0.45f ? 2 : 1))
                            Set(bx + dx, by + dy, bz + dz, ChaosTreeSlot.OakBark);
                }

                int tipX = cx + (int)MathF.Round(MathF.Cos(angle) * reach);
                int tipY = crownBaseY + (int)MathF.Round(rise);
                int tipZ = cz + (int)MathF.Round(MathF.Sin(angle) * reach);
                float lobeR = crownRadius * (0.46f + (float)rng.NextDouble() * 0.16f);
                AddLeafCluster(tipX, tipY, tipZ, lobeR, rng, Set);
            }

            // Two-tier central crown dome so oaks have a tall organic silhouette rather than a flat slab.
            AddLeafCluster(cx, BuriedCubes + trunkHeight + (int)(crownRadius * 0.48f), cz, crownRadius * 0.68f, rng, Set);
            AddLeafCluster(
                cx + rng.Next(-3, 4),
                BuriedCubes + trunkHeight + (int)(crownRadius * 0.92f),
                cz + rng.Next(-3, 4),
                crownRadius * 0.46f,
                rng,
                Set);

            return new TreeTemplate(
                new VoxelBodyCell((uint)width, (uint)totalHeight, (uint)width),
                new VoxelBodyCell((uint)cx, BuriedCubes, (uint)cz),
                grid);
        }

        private static void AddLeafCluster(int ox, int oy, int oz, float radius, Random rng, Action<int, int, int, uint> set)
        {
            int ir = (int)MathF.Ceiling(radius);
            int ry = (int)MathF.Ceiling(radius * 0.78f);
            for (int dz = -ir; dz <= ir; dz++)
            for (int dy = -ry; dy <= ry; dy++)
            for (int dx = -ir; dx <= ir; dx++)
            {
                float d = MathF.Sqrt((dx * dx + dz * dz) / (radius * radius) + (dy * dy) / (ry * ry));
                if (d > 1.0f) continue;
                // Ragged outer foliage edge so crowns read as natural small-cube leaves, not smooth spheres.
                if (d > 0.72f && rng.NextDouble() > (1.05f - d) * 2.6f) continue;
                uint slot = dy > ry * 0.25f && rng.NextDouble() < 0.45 ? ChaosTreeSlot.OakLeafLight : ChaosTreeSlot.OakLeaf;
                set(ox + dx, oy + dy, oz + dz, slot);
            }
        }

        internal static TreeTemplate GrowPine(uint seed)
        {
            Random rng = new((int)seed);
            int height = rng.Next(62, 86); // 7.75..10.75 m tall
            int baseRadius = rng.Next(15, 21);
            int totalHeight = height + BuriedCubes + 4;
            int width = baseRadius * 2 + 5;
            int cx = width / 2, cz = width / 2;
            uint[] grid = new uint[width * totalHeight * width];

            void Set(int x, int y, int z, uint slot)
            {
                if (x < 0 || y < 0 || z < 0 || x >= width || y >= totalHeight || z >= width) return;
                grid[x + width * (y + totalHeight * z)] = slot;
            }

            // Straight tapering trunk.
            for (int y = 0; y < BuriedCubes + height - 4; y++)
            {
                float t = Math.Max(0f, (y - BuriedCubes) / (float)height);
                float r = 1.9f * (1f - t * 0.65f);
                int ir = (int)MathF.Ceiling(r);
                for (int dz = -ir; dz <= ir; dz++)
                for (int dx = -ir; dx <= ir; dx++)
                    if (dx * dx + dz * dz <= r * r)
                        Set(cx + dx, y, cz + dz, ChaosTreeSlot.PineBark);
            }

            // Tiered conical pine boughs.
            int startY = BuriedCubes + rng.Next(12, 18);
            int tiers = (height - 14) / 7;
            for (int tier = 0; tier <= tiers; tier++)
            {
                float frac = tier / (float)Math.Max(1, tiers);
                int ty = startY + tier * 7;
                float rMax = baseRadius * (1f - frac * 0.80f);
                for (int dy = 0; dy < 8; dy++)
                {
                    float localR = rMax * (1f - dy / 9.5f);
                    int ir = (int)MathF.Ceiling(localR);
                    for (int dz = -ir; dz <= ir; dz++)
                    for (int dx = -ir; dx <= ir; dx++)
                    {
                        float dist = MathF.Sqrt(dx * dx + dz * dz);
                        if (dist > localR) continue;
                        if (dist > localR * 0.72f && rng.NextDouble() > 0.65) continue;
                        uint slot = (dy < 2 || dist < localR * 0.45f) ? ChaosTreeSlot.PineNeedleDark : ChaosTreeSlot.PineNeedle;
                        Set(cx + dx, ty + dy, cz + dz, slot);
                    }
                }
            }

            // Pointed spire tip.
            for (int dy = 0; dy < 5; dy++) Set(cx, BuriedCubes + height - 2 + dy, cz, ChaosTreeSlot.PineNeedle);

            return new TreeTemplate(
                new VoxelBodyCell((uint)width, (uint)totalHeight, (uint)width),
                new VoxelBodyCell((uint)cx, BuriedCubes, (uint)cz),
                grid);
        }
    }
}
