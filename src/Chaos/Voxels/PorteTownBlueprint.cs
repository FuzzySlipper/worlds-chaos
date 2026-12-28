using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using RustyWorlds.Towns.Blocks;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

/// <summary>Which voxel material binding table a <see cref="PorteVoxelGrid"/> indexes.</summary>
internal enum PortePaletteKind : byte
{
    Cottage,
    Terrain,
}

/// <summary>
/// Pure CPU cube-mesh grid in Engine <c>CubeMeshRequest</c> indexing:
/// <c>Cells[x + SizeX * (y + SizeY * z)]</c>. Safe to construct on a background worker thread.
/// </summary>
internal sealed record PorteVoxelGrid(
    int SizeX,
    int SizeY,
    int SizeZ,
    float Pitch,
    uint[] Cells,
    PortePaletteKind Palette = PortePaletteKind.Cottage,
    bool Relief = true);

/// <summary>
/// One reusable visual mesh asset in Winter Porte, paired with a pure-CPU background builder.
/// Runtime calls <see cref="BuildFine"/> off the main thread once, optionally derives or builds a
/// coarse LOD mesh for distant approach silhouettes, and uploads GPU meshes within a per-frame budget.
/// </summary>
internal sealed record PorteMeshSource(
    string Key,
    Func<PorteVoxelGrid> BuildFine,
    bool GenerateCoarseLod = true,
    float CoarseTargetPitch = 0.5f,
    int Priority = 0,
    Func<PorteVoxelGrid>? BuildCoarse = null);

/// <summary>One placed static mesh instance relative to <see cref="PorteTownBlueprint.Origin"/>.</summary>
internal readonly record struct PorteInstance(
    string MeshKey,
    Vector3 PositionFromOrigin,
    Quaternion Turn,
    Vector3 Scale,
    bool ShowInCoarse = true);

/// <summary>One animated <see cref="ShiftMotion"/> site relative to <see cref="PorteTownBlueprint.Origin"/> (e.g. customs silk, packet signal, ferry).</summary>
internal readonly record struct PorteMotionSite(
    ShiftMotion Motion,
    Vector3 PositionFromOrigin,
    Quaternion Turn);

/// <summary>One painted street tree placed from <see cref="ChaosVoxelCountry.StreetOak(int)"/>.</summary>
internal readonly record struct PorteStreetTree(
    int Kind,
    Vector3 PositionFromOrigin,
    Quaternion Turn,
    float Scale);

/// <summary>One axis-aligned collision solid relative to <see cref="PorteTownBlueprint.Origin"/>.</summary>
internal readonly record struct PorteSolid(Vector3 Low, Vector3 High);

/// <summary>
/// Pure-data Winter Porte town blueprint bridging authored layout/visuals (<c>PorteTownArt</c>)
/// and the non-blocking valley runtime (<see cref="ChaosValleyTown"/>). Contains no GPU handles.
/// </summary>
internal sealed record PorteTownBlueprint(
    ChaosPorteSite Site,
    Vector3 Origin,
    BlockTown? Town,
    CottageNeighbour[] PaletteNeighbours,
    IReadOnlyList<PorteMeshSource> Meshes,
    IReadOnlyList<PorteInstance> Instances,
    IReadOnlyList<PorteMotionSite> Motions,
    IReadOnlyList<PorteStreetTree> StreetTrees,
    IReadOnlyList<PorteSolid> Solids,
    IReadOnlyList<(Vector3 WorldMin, Vector3 WorldMax)> ClearingStrips,
    Vector3 BoundsMinFromOrigin,
    Vector3 BoundsMaxFromOrigin,
    int BuildingCount,
    int BlockCount);

/// <summary>
/// Entry point for building a pure-CPU <see cref="PorteTownBlueprint"/> from a <see cref="ChaosPorteSite"/>.
/// <c>worlds-chaos.art</c> implements <see cref="TryBuildArt"/> in <c>PorteTownArt.cs</c>; until then,
/// <see cref="BuildFallback"/> provides a playable terraced Winter Porte town with quay, pier, and south wagon gate.
/// </summary>
internal static partial class PorteTownFactory
{
    internal static PorteTownBlueprint Build(
        ChaosPorteSite site,
        ulong seed,
        ChaosBuildingLibrary library,
        CottageRules cottages,
        BuildingStyles styles)
    {
        PorteTownBlueprint? authored = null;
        TryBuildArt(site, seed, library, cottages, styles, ref authored);
        return authored ?? BuildFallback(site, seed, library, cottages, styles);
    }

    static partial void TryBuildArt(
        ChaosPorteSite site,
        ulong seed,
        ChaosBuildingLibrary library,
        CottageRules cottages,
        BuildingStyles styles,
        ref PorteTownBlueprint? result);

    /// <summary>
    /// Downsamples a fine <see cref="PorteVoxelGrid"/> (Engine <c>x + sx * (y + sy * z)</c> layout)
    /// into a coarse LOD grid with silhouette-preserving majority slot voting.
    /// </summary>
    internal static PorteVoxelGrid DownsampleGrid(PorteVoxelGrid fine, float targetPitch)
    {
        int factor = Math.Max(1, (int)MathF.Round(targetPitch / fine.Pitch));
        if (factor <= 1) return fine;

        int nx = (fine.SizeX + factor - 1) / factor;
        int ny = (fine.SizeY + factor - 1) / factor;
        int nz = (fine.SizeZ + factor - 1) / factor;
        uint[] dst = new uint[nx * ny * nz];
        int cellVolume = factor * factor * factor;
        int minSolid = Math.Max(1, (int)Math.Ceiling(cellVolume * (targetPitch >= 1.0f ? 0.06 : 0.10)));

        Dictionary<uint, int> counts = new(8);
        for (int cz = 0; cz < nz; cz++)
        {
            int z0 = cz * factor, z1 = Math.Min(fine.SizeZ, z0 + factor);
            for (int cy = 0; cy < ny; cy++)
            {
                int y0 = cy * factor, y1 = Math.Min(fine.SizeY, y0 + factor);
                for (int cx = 0; cx < nx; cx++)
                {
                    int x0 = cx * factor, x1 = Math.Min(fine.SizeX, x0 + factor);
                    counts.Clear();
                    int filled = 0;
                    for (int z = z0; z < z1; z++)
                    {
                        int zOff = z * fine.SizeY;
                        for (int y = y0; y < y1; y++)
                        {
                            int rowOff = (zOff + y) * fine.SizeX;
                            for (int x = x0; x < x1; x++)
                            {
                                uint slot = fine.Cells[rowOff + x];
                                if (slot == 0) continue;
                                filled++;
                                counts[slot] = counts.TryGetValue(slot, out int c) ? c + 1 : 1;
                            }
                        }
                    }

                    if (filled < minSolid) continue;
                    uint bestSlot = 0;
                    int bestCount = -1;
                    foreach ((uint slot, int c) in counts)
                    {
                        if (c > bestCount)
                        {
                            bestCount = c;
                            bestSlot = slot;
                        }
                    }
                    dst[cx + nx * (cy + ny * cz)] = bestSlot;
                }
            }
        }

        return new PorteVoxelGrid(nx, ny, nz, fine.Pitch * factor, dst, fine.Palette, Relief: false);
    }

    private static PorteTownBlueprint BuildFallback(
        ChaosPorteSite site,
        ulong seed,
        ChaosBuildingLibrary library,
        CottageRules cottages,
        BuildingStyles styles)
    {
        float side = site.Side;
        float width = site.Columns * side;
        float depth = site.Rows * side;
        Vector3 origin = site.Origin;
        var cat = styles.Town!;

        List<CellGround> cells = [];
        for (int r = 0; r < site.Rows; r++)
            for (int c = 0; c < site.Columns; c++)
                cells.Add(new(new(c, r), site.RowOffset(r)));

        BlockTown? town = TryMakeFallbackTown(site, seed, cottages, styles, cells);

        Dictionary<string, PorteMeshSource> meshMap = new(StringComparer.Ordinal);
        List<PorteInstance> instances = [];
        List<PorteMotionSite> motions = [];
        List<PorteStreetTree> streetTrees = [];
        List<PorteSolid> solids = [];

        void AddMesh(PorteMeshSource source) => meshMap.TryAdd(source.Key, source);
        void AddBox(uint slot, Vector3 low, Vector3 size, bool coarse = true)
        {
            string key = "box/" + slot;
            AddMesh(new PorteMeshSource(
                key,
                () => new PorteVoxelGrid(1, 1, 1, 1f, [slot], PortePaletteKind.Cottage, Relief: true),
                GenerateCoarseLod: false,
                Priority: 8));
            instances.Add(new PorteInstance(key, low, Quaternion.Identity, size, ShowInCoarse: coarse));
        }

        // 1. Terrace ground slabs (0.125 m cobble/paving skin + stone skirt reaching beneath sloped ground).
        if (town is not null)
        {
            foreach (CellGround g in town.Shape.Cells)
            {
                Cell cell = g.Cell;
                Vector3 centre = town.MiddleOf(cell);
                TurnedBlock block = town[cell];
                Vector3 foot = centre - new Vector3(side * 0.5f, 0, side * 0.5f);
                string key = $"base/{block.Block.Name}/{block.Turning}";
                TurnedBlock capturedBlock = block;
                int capturedSide = site.Side;
                AddMesh(new PorteMeshSource(
                    key,
                    () => BuildBlockGround(capturedBlock, capturedSide),
                    GenerateCoarseLod: true,
                    CoarseTargetPitch: 1.0f,
                    Priority: 20));
                instances.Add(new PorteInstance(key, foot - new Vector3(0, 0.125f, 0), Quaternion.Identity, Vector3.One, ShowInCoarse: true));
                AddBox(WharfStone, foot - new Vector3(0, 6f, 0), new Vector3(side, 6f - 0.125f, side), coarse: true);
                solids.Add(new PorteSolid(foot - new Vector3(0, 6f, 0), foot + new Vector3(side, 0, side)));
            }

            // High Steps stair flights connecting terraced rows.
            foreach (var step in town.Steps)
            {
                int count = (int)MathF.Ceiling(step.Rise / 0.1875f);
                Vector3 forward = new(MathF.Sin(step.Yaw), 0, -MathF.Cos(step.Yaw));
                int facing = TownSketch.Facing(step.Yaw);
                Vector3 size = facing % 2 == 0
                    ? new Vector3(step.Width, 0, step.Run / count)
                    : new Vector3(step.Run / count, 0, step.Width);
                for (int i = 0; i < count; i++)
                {
                    Vector3 low = step.Foot + forward * ((i + 0.5f) * step.Run / count) - size * 0.5f;
                    Vector3 end = low + size + Vector3.UnitY * (step.Rise * (i + 1) / count);
                    float tread = end.Y - low.Y;
                    AddBox(WharfStone, low, end - low - Vector3.UnitY * 0.05f, coarse: false);
                    AddBox(Salt, low + Vector3.UnitY * (tread - 0.05f), size + Vector3.UnitY * 0.05f, coarse: false);
                    solids.Add(new PorteSolid(low, end));
                }
            }

            // Retaining ledges between rows.
            foreach (var wall in town.Plan.Walls)
            {
                for (int j = 1; j < wall.Line.Count; j++)
                {
                    Vector3 a = wall.Line[j - 1], b = wall.Line[j];
                    Vector3 thick = Vector3.Abs(a - b).X < 0.01f ? Vector3.UnitX : Vector3.UnitZ;
                    Vector3 low = Vector3.Min(a, b) - thick * 0.15f;
                    Vector3 size = Vector3.Abs(a - b) + thick * 0.30f + Vector3.UnitY * wall.Height;
                    AddBox(WharfStone, low, size, coarse: true);
                    solids.Add(new PorteSolid(low, low + size));
                }
            }
        }
        else
        {
            for (int r = 0; r < site.Rows; r++)
            {
                float y = site.RowOffset(r);
                AddBox(Salt, new Vector3(0, y - 0.125f, r * side), new Vector3(width, 0.125f, side));
                AddBox(WharfStone, new Vector3(0, y - 6f, r * side), new Vector3(width, 6f - 0.125f, side));
                solids.Add(new PorteSolid(new Vector3(0, y - 6f, r * side), new Vector3(width, y, (r + 1) * side)));
            }
        }

        // 2. Seaward ferry pier extending 42.25 m north of AnchorZ (OriginZ = AnchorZ - 10 -> pier reaches z = -32.25 from OriginZ).
        float midX = width * 0.5f;
        float pierY = PorteLanding.Ice * ChaosCottage.VoxelSize; // -1.6875 m below QuayFloor
        AddBox(Jetty, new Vector3(midX - 2.0f, pierY - 0.375f, -32.25f), new Vector3(4.0f, 0.375f, 29.0f), coarse: true);
        solids.Add(new PorteSolid(new Vector3(midX - 2.0f, pierY - 0.5f, -32.25f), new Vector3(midX + 2.0f, pierY, -3.25f)));
        // Steps from quay (z=0, y=0) down to pier (z=-3.25, y=pierY).
        const int quaySteps = 9;
        for (int i = 0; i < quaySteps; i++)
        {
            float z0 = -3.25f + i * (3.25f / quaySteps);
            float z1 = -3.25f + (i + 1) * (3.25f / quaySteps);
            float topY = pierY + (0f - pierY) * (i + 1) / quaySteps;
            AddBox(WharfStone, new Vector3(midX - 2.25f, pierY - 1.0f, z0), new Vector3(4.5f, topY - (pierY - 1.0f), z1 - z0), coarse: false);
            solids.Add(new PorteSolid(new Vector3(midX - 2.25f, pierY - 1.0f, z0), new Vector3(midX + 2.25f, topY, z1)));
        }

        // 3. Land-side defensive wall along West (x=0), East (x=width), and South (z=depth) with a 4 m South Wagon Gate; open to the sea (z=0).
        const float wallHeight = 3.5f;
        const float wallThick = 1.25f;
        float gateHalf = MathF.Max(2.0f, site.GateWidth * 0.5f);
        for (int r = 0; r < site.Rows; r++)
        {
            float y = site.RowOffset(r);
            float z0 = r * side;
            // West wall segment for row r
            AddBox(WharfStone, new Vector3(-wallThick, y - 3f, z0), new Vector3(wallThick, wallHeight + 3f, side), coarse: true);
            AddBox(Salt, new Vector3(-wallThick - 0.125f, y + wallHeight, z0), new Vector3(wallThick + 0.25f, 0.25f, side), coarse: false);
            solids.Add(new PorteSolid(new Vector3(-wallThick, y - 3f, z0), new Vector3(0, y + wallHeight + 0.25f, z0 + side)));
            // East wall segment for row r
            AddBox(WharfStone, new Vector3(width, y - 3f, z0), new Vector3(wallThick, wallHeight + 3f, side), coarse: true);
            AddBox(Salt, new Vector3(width - 0.125f, y + wallHeight, z0), new Vector3(wallThick + 0.25f, 0.25f, side), coarse: false);
            solids.Add(new PorteSolid(new Vector3(width, y - 3f, z0), new Vector3(width + wallThick, y + wallHeight + 0.25f, z0 + side)));
        }
        // South curtain wall with open 4 m wagon gate archway at x in [midX - gateHalf, midX + gateHalf], clear height 3.25 m.
        float southY = site.RowOffset(site.Rows - 1);
        AddBox(WharfStone, new Vector3(-wallThick, southY - 3f, depth), new Vector3(midX - gateHalf + wallThick, wallHeight + 3f, wallThick), coarse: true);
        solids.Add(new PorteSolid(new Vector3(-wallThick, southY - 3f, depth), new Vector3(midX - gateHalf, southY + wallHeight, depth + wallThick)));
        AddBox(WharfStone, new Vector3(midX + gateHalf, southY - 3f, depth), new Vector3(width - (midX + gateHalf) + wallThick, wallHeight + 3f, wallThick), coarse: true);
        solids.Add(new PorteSolid(new Vector3(midX + gateHalf, southY - 3f, depth), new Vector3(width + wallThick, southY + wallHeight, depth + wallThick)));
        // Gatehouse lintel + flanking piers above 3.25 m clearance (wagon & player pass cleanly underneath).
        AddBox(WharfStone, new Vector3(midX - gateHalf - 1.0f, southY - 3f, depth - 0.375f), new Vector3(1.0f, wallHeight + 4.5f, wallThick + 0.75f), coarse: true);
        AddBox(WharfStone, new Vector3(midX + gateHalf, southY - 3f, depth - 0.375f), new Vector3(1.0f, wallHeight + 4.5f, wallThick + 0.75f), coarse: true);
        AddBox(WharfStone, new Vector3(midX - gateHalf - 1.0f, southY + 3.25f, depth - 0.25f), new Vector3(gateHalf * 2f + 2.0f, 1.25f, wallThick + 0.5f), coarse: true);
        AddBox(BottleTin, new Vector3(midX - gateHalf - 1.25f, southY + 4.5f, depth - 0.5f), new Vector3(gateHalf * 2f + 2.5f, 0.5f, wallThick + 1.0f), coarse: true);
        solids.Add(new PorteSolid(new Vector3(midX - gateHalf - 1.0f, southY - 3f, depth - 0.375f), new Vector3(midX - gateHalf, southY + wallHeight + 1.5f, depth + wallThick + 0.375f)));
        solids.Add(new PorteSolid(new Vector3(midX + gateHalf, southY - 3f, depth - 0.375f), new Vector3(midX + gateHalf + 1.0f, southY + wallHeight + 1.5f, depth + wallThick + 0.375f)));

        // 4. Houses (capped at 20, sharing unique mesh keys and background-built on worker thread).
        List<CottageNeighbour> paletteNeighbours = [];
        HashSet<string> addedPaletteHomes = new(StringComparer.Ordinal);
        int houseCount = 0;

        if (town is not null)
        {
            Dictionary<string, (float ZeroX, float ZeroZ, CottagePlan? Home)> houseMeta = new(StringComparer.Ordinal);
            foreach (var h in town.Houses)
            {
                if (houseCount >= 20) break;
                string key = h.House.Name;
                if (!meshMap.ContainsKey(key))
                {
                    string[] parts = key.Split('/');
                    if (parts[0] == "home")
                    {
                        CottagePlan home = cottages.Plan(parts[1]);
                        if (addedPaletteHomes.Add(parts[1])) paletteNeighbours.Add(new CottageNeighbour(home, 0));
                        houseMeta[key] = (0, 0, home);
                        AddMesh(new PorteMeshSource(
                            key,
                            () => BuildHomeGrid(home),
                            GenerateCoarseLod: true,
                            CoarseTargetPitch: 0.5f,
                            Priority: parts[1] == "customs" ? 100 : 60));
                    }
                    else
                    {
                        string modelId = parts[1];
                        string? variant = parts.Length == 3 ? parts[2] : null;
                        string paletteId = styles.Sets["winter_porte"].Palette;
                        houseMeta[key] = (0, 0, null);
                        AddMesh(new PorteMeshSource(
                            key,
                            () => BuildModelGrid(library, modelId, variant, paletteId),
                            GenerateCoarseLod: true,
                            CoarseTargetPitch: 0.5f,
                            Priority: 55));
                    }
                }

                int facing = TownSketch.Facing(h.Yaw);
                float w = h.House.Size.X, d = h.House.Size.Y;
                Vector3 half = (facing % 2 == 0 ? new Vector3(w, 0, d) : new Vector3(d, 0, w)) * 0.5f;
                int front = 0;
                if (key.StartsWith("model/", StringComparison.Ordinal))
                {
                    string[] k = key.Split('/');
                    front = library.Get(k[1]).Meta.Front switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 };
                }
                int turn = (facing - front + 4) % 4;
                Vector3 from = front % 2 == 0 ? new Vector3(w, 0, d) : new Vector3(d, 0, w);
                Quaternion rotation = Rotation(turn);
                Vector3 corner = h.Foot - Vector3.Transform(from * 0.5f, rotation);
                instances.Add(new PorteInstance(key, corner, rotation, Vector3.One, ShowInCoarse: true));
                solids.Add(new PorteSolid(h.Foot - half, h.Foot + half + Vector3.UnitY * h.House.Height));
                houseCount++;
            }
        }

        if (paletteNeighbours.Count == 0 && cottages.Homes.ContainsKey("customs"))
            paletteNeighbours.Add(new CottageNeighbour(cottages.Plan("customs"), 0));

        (Vector3 WorldMin, Vector3 WorldMax)[] clearing =
        [
            (new Vector3((float)(site.WestEdgeX - 4), -20, (float)(site.NorthEdgeZ - 4)),
             new Vector3((float)(site.EastEdgeX + 4), 80, (float)(site.SouthEdgeZ + 6))),
        ];

        return new PorteTownBlueprint(
            Site: site,
            Origin: origin,
            Town: town,
            PaletteNeighbours: [.. paletteNeighbours],
            Meshes: [.. meshMap.Values],
            Instances: instances,
            Motions: motions,
            StreetTrees: streetTrees,
            Solids: solids,
            ClearingStrips: clearing,
            BoundsMinFromOrigin: new Vector3(-4f, -8f, -36f),
            BoundsMaxFromOrigin: new Vector3(width + 4f, 26f, depth + 6f),
            BuildingCount: houseCount,
            BlockCount: town?.Shape.Cells.Count ?? site.Columns * site.Rows);
    }

    private static BlockTown? TryMakeFallbackTown(
        ChaosPorteSite site,
        ulong seed,
        CottageRules cottages,
        BuildingStyles styles,
        List<CellGround> cells)
    {
        var cat = styles.Town;
        if (cat is null || !styles.Sets.ContainsKey("winter_porte")) return null;
        var inv = StyleInventory.Collect(ChaosBuildingLibrary.Default, cottages);
        string[] ids = cat.Blocks
            .Where(b => b.Value.Sets.Contains("winter_porte") && b.Value.Zone is "" or "edge")
            .Select(b => b.Key)
            .ToArray();
        if (ids.Length == 0) return null;

        try
        {
            BlockSet blockSet = cat.Library(ids);
            Dictionary<(string, string), HousePlan[]> pools = [];
            foreach (string id in ids)
                foreach (var p in cat.Blocks[id].Plots)
                    pools.Add((id, p.Name), p.Candidates(styles, inv).Select(key =>
                    {
                        var b = inv.Buildings[key];
                        return new HousePlan(key, b.Kind, new(b.Width, b.Depth), b.Height)
                        {
                            Doors = [new("front", new(b.Door, 0, p.Depth * 0.5f + 0.5f))],
                        };
                    }).ToArray());

            List<TownRule> rules =
            [
                new WaysOut(2, 6),
                new Where("South wagon gate entry", "winter_porte", (_, cell, block) =>
                    cell != new Cell(1, 2) || block[BlockSide.South] == "street"),
                new Where("North quay entry", "winter_porte", (_, cell, block) =>
                    cell != new Cell(1, 0) || block[BlockSide.North] == "street"),
            ];
            foreach (string id in ids)
            {
                var b = cat.Blocks[id];
                if (b.Minimum > 0 || b.Maximum != null)
                    rules.Add(new HowMany("@" + id, b.Minimum, b.Maximum ?? int.MaxValue));
            }

            TownWish wish = new($"Winter Porte {seed}", blockSet, cells)
            {
                Draws = new TownDraws($"chaos-porte-valley-{seed}"),
                Arrivals = [BlockSide.South],
                Rules = rules,
                Middle = new(site.Columns * cat.Side * 0.5f, 0, site.Rows * cat.Side * 0.5f),
                Houses = at => pools[(at.Block.Block.Name, at.Plot.Name)],
                Apart = cat.Side * 1.1f,
                Climbs = 2.5f,
                Tries = 8000,
            };
            return TownMaker.TryMake(wish, out BlockTown? town, out _) ? town : null;
        }
        catch
        {
            return null;
        }
    }

    private static PorteVoxelGrid BuildBlockGround(TurnedBlock block, int side)
    {
        int per = side <= 32 ? 8 : 4;
        int n = side * per;
        uint[] top = new uint[n * n];
        for (int x = 0; x < n; x++)
        for (int z = 0; z < n; z++)
        {
            Vector2 point = new((x + 0.5f) / per, (z + 0.5f) / per);
            char? mark = block.GroundAt(point);
            var material = mark switch
            {
                'r' => ChaosTerrainMaterial.RoadCobble,
                'p' => ChaosTerrainMaterial.Limestone,
                'f' => x % per < per / 3 ? ChaosTerrainMaterial.Grass : ChaosTerrainMaterial.Soil,
                'g' => ChaosTerrainMaterial.Grass,
                'w' => ChaosTerrainMaterial.Water,
                _ => ChaosTerrainMaterial.RoadDirt,
            };
            if (mark == 'r')
            {
                int row = z / 3, sett = (x + row % 2 * 3) / 6;
                if ((sett + row * 3) % 5 == 0) material = ChaosTerrainMaterial.Limestone;
                if ((row % 7 == 0 && z % 3 == 0) || Edge(1, 0) || Edge(-1, 0) || Edge(0, 1) || Edge(0, -1))
                    material = ChaosTerrainMaterial.Granite;
            }
            if (mark == 'p' && (z % per == 0 || (x + (z / per % 2) * (per / 2)) % (per * 2) == 0))
                material = ChaosTerrainMaterial.RoadCobble;
            top[z * n + x] = (uint)material;

            bool Edge(int u, int v) =>
                x + u >= 0 && x + u < n && z + v >= 0 && z + v < n &&
                block.GroundAt(point + new Vector2(u, v) / per) != 'r';
        }
        return new PorteVoxelGrid(n, 1, n, 1f / per, top, PortePaletteKind.Terrain, Relief: true);
    }

    private static PorteVoxelGrid BuildHomeGrid(CottagePlan home)
    {
        CottageProof proof = ChaosCottage.Prove(home);
        ChaosBuilding b = proof.Model;
        uint[] slots = b.ResolveSlotTable(proof.Paint);
        uint[] cells = new uint[b.Grid.Length];
        for (int z = 0; z < b.SizeZ; z++)
            for (int y = 0; y < b.SizeY; y++)
                for (int x = 0; x < b.SizeX; x++)
                    cells[x + b.SizeX * (y + b.SizeY * z)] = slots[b.At(x, y, z)];

        for (int z = 0; z < ChaosCottage.DoorDepth; z++)
            for (int y = 0; y < ChaosCottage.DoorHeight; y++)
                for (int x = 0; x < ChaosCottage.DoorWidth; x++)
                {
                    uint slot = proof.Leaf[x + ChaosCottage.DoorWidth * (y + ChaosCottage.DoorHeight * z)];
                    if (slot != 0)
                        cells[proof.ZeroX - 11 + x + b.SizeX * (y + 3 + b.SizeY * (proof.ZeroZ - 40 + z))] = slot;
                }
        return new PorteVoxelGrid(b.SizeX, b.SizeY, b.SizeZ, b.CubeSize, cells, PortePaletteKind.Cottage, Relief: true);
    }

    private static PorteVoxelGrid BuildModelGrid(ChaosBuildingLibrary library, string id, string? variant, string paletteId)
    {
        ChaosBuilding b = library.GetOrBuildVariant(id, variant);
        ChaosBuildingPalette palette = library.Palettes.GetOrDefault(paletteId);
        uint[] slots = b.ResolveSlotTable(palette);
        uint[] cells = new uint[b.Grid.Length];
        for (int z = 0; z < b.SizeZ; z++)
            for (int y = 0; y < b.SizeY; y++)
                for (int x = 0; x < b.SizeX; x++)
                    cells[x + b.SizeX * (y + b.SizeY * z)] = slots[b.At(x, y, z)];
        return new PorteVoxelGrid(b.SizeX, b.SizeY, b.SizeZ, b.CubeSize, cells, PortePaletteKind.Terrain, Relief: true);
    }

    private static Quaternion Rotation(int facing) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, -facing * MathF.PI / 2f);
}
