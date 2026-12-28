using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Chaos.Land;

namespace Chaos.Buildings;

/// <summary>One floor / storey band declared on a building (cube Y coordinates).</summary>
internal sealed record ChaosStoreySpec(string Id, string Name, int Y, int Height);

/// <summary>One doorway or wagon gate declared on a building, with its doorstep coordinate in local cubes.</summary>
internal sealed record ChaosDoorSpec(
    string Id,
    string Name,
    string Kind,
    string Side,
    int X,
    int Y,
    int Z,
    int Width,
    int Height,
    int DoorstepX,
    int DoorstepY,
    int DoorstepZ);

/// <summary>One named interior room box in local cubes [Min, Max).</summary>
internal sealed record ChaosRoomSpec(
    string Id,
    string Name,
    string Storey,
    int MinX,
    int MinY,
    int MinZ,
    int MaxX,
    int MaxY,
    int MaxZ);

/// <summary>One person-sized or wagon spot inside or beside a building, with a fixed stable ID.</summary>
internal sealed record ChaosSpotSpec(
    string Id,
    string Name,
    string GoodFor,
    string ForWhom,
    string Storey,
    int X,
    int Y,
    int Z,
    string Facing,
    bool Indoor);

/// <summary>One parametric variant parameter set for generating building variations from numbers.</summary>
internal sealed record ChaosBuildingVariantSpec(
    string Id,
    string Label,
    float WidthMetres,
    float DepthMetres,
    int Storeys,
    string Roof,
    string WindowPattern);

/// <summary>Optional parametric generation template attached to a building.</summary>
internal sealed record ChaosParametricSpec(
    float WidthMetres,
    float DepthMetres,
    int Storeys,
    string Roof,
    string WindowPattern,
    IReadOnlyList<ChaosBuildingVariantSpec> Variants);

/// <summary>Chaos-specific architectural metadata stored in the <c>chaos</c> block of a building JSON.</summary>
internal sealed record ChaosBuildingMeta(
    string Kind,
    string Description,
    float PlotWidthMetres,
    float PlotDepthMetres,
    string Front,
    string DefaultPalette,
    float BlockMetres,
    bool Hollow,
    IReadOnlyList<ChaosStoreySpec> Storeys,
    IReadOnlyList<ChaosDoorSpec> Doors,
    IReadOnlyList<ChaosRoomSpec> Rooms,
    IReadOnlyList<ChaosSpotSpec> Spots,
    ChaosParametricSpec? Parametric);

/// <summary>Measured cost of realizing one building (and a projected street of 20).</summary>
internal readonly record struct ChaosBuildingMetrics(
    string Id,
    float CubeSize,
    int SizeX,
    int SizeY,
    int SizeZ,
    float WidthMetres,
    float HeightMetres,
    float DepthMetres,
    int SolidCubes,
    int GreedyFaces,
    int GreedyBoxes,
    double BuildMilliseconds,
    long StreetOf20SolidCubes,
    long StreetOf20GreedyFaces,
    double StreetOf20BuildMilliseconds);

/// <summary>
/// A single authored Chaos building loaded from one truth file (<c>content/buildings/*.json</c>,
/// standard Asset Studio Voxel Lab <c>voxel_model</c> with Chaos architectural metadata).
/// Grid axes: X = east [0..SizeX), Y = up [0..SizeY), Z = south [0..SizeZ).
/// Cell 0 is air; cells 1..Roles.Count index into <see cref="Roles"/> (role names, not colours).
/// </summary>
internal sealed class ChaosBuilding
{
    private readonly byte[] grid;
    private readonly string[] roles;
    private readonly char[] marks;

    internal ChaosBuilding(
        string id,
        string name,
        float cubeSize,
        int sizeX,
        int sizeY,
        int sizeZ,
        string[] roles,
        char[] marks,
        byte[] grid,
        ChaosBuildingMeta meta,
        string? sourcePath = null)
    {
        Id = id;
        Name = name;
        CubeSize = cubeSize;
        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;
        this.roles = roles;
        this.marks = marks;
        this.grid = grid;
        Meta = meta;
        SourcePath = sourcePath;
    }

    internal string Id { get; }
    internal string Name { get; }
    internal float CubeSize { get; }
    internal int SizeX { get; }
    internal int SizeY { get; }
    internal int SizeZ { get; }
    internal IReadOnlyList<string> Roles => roles;
    internal IReadOnlyList<char> Marks => marks;
    internal ReadOnlySpan<byte> Grid => grid;
    internal ChaosBuildingMeta Meta { get; }
    internal string? SourcePath { get; }

    internal float WidthMetres => SizeX * CubeSize;
    internal float HeightMetres => SizeY * CubeSize;
    internal float DepthMetres => SizeZ * CubeSize;

    internal bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ;

    internal byte At(int x, int y, int z) =>
        InBounds(x, y, z) ? grid[(y * SizeZ + z) * SizeX + x] : (byte)0;

    internal string? RoleAt(int x, int y, int z)
    {
        byte r = At(x, y, z);
        return r > 0 && r <= roles.Length ? roles[r - 1] : null;
    }

    internal int CountSolid()
    {
        int n = 0;
        for (int i = 0; i < grid.Length; i++)
            if (grid[i] != 0) n++;
        return n;
    }

    /// <summary>Resolves each role index (1..Roles.Count) to its concrete <see cref="ChaosStructureSlot"/> for <paramref name="palette"/>.</summary>
    internal uint[] ResolveSlotTable(ChaosBuildingPalette palette)
    {
        uint[] table = new uint[roles.Length + 1];
        for (int i = 0; i < roles.Length; i++)
            table[i + 1] = palette.ResolveSlot(roles[i]);
        return table;
    }

    /// <summary>
    /// Exact lossless 3D greedy box decomposition of this building's solid cubes into minimal
    /// axis-aligned <see cref="ChaosStructureBox"/>es transformed to world space.
    /// Guarantees 100% cube-for-cube identity when stamped into Ring 0, Ring 1, and Ring 2.
    /// </summary>
    internal List<ChaosStructureBox> ToBoxes(
        Vector3 localAnchor,
        Vector3 worldOrigin,
        int quarterTurns,
        ChaosBuildingPalette palette,
        bool mirrorX = false)
    {
        uint[] slotTable = ResolveSlotTable(palette);
        bool[] visited = new bool[grid.Length];
        List<ChaosStructureBox> boxes = [];

        int sliceStride = SizeX * SizeZ;
        for (int y = 0; y < SizeY; y++)
        {
            int yOff = y * sliceStride;
            for (int z = 0; z < SizeZ; z++)
            {
                int zOff = yOff + z * SizeX;
                for (int x = 0; x < SizeX; x++)
                {
                    int idx = zOff + x;
                    if (visited[idx]) continue;
                    byte role = grid[idx];
                    if (role == 0) continue;
                    uint slot = slotTable[role];

                    // Expand along +X while same resolved material slot
                    int xEnd = x + 1;
                    while (xEnd < SizeX)
                    {
                        int nIdx = zOff + xEnd;
                        if (visited[nIdx] || grid[nIdx] == 0 || slotTable[grid[nIdx]] != slot) break;
                        xEnd++;
                    }

                    // Expand along +Z while full X-span matches
                    int zEnd = z + 1;
                    while (zEnd < SizeZ)
                    {
                        bool ok = true;
                        int rowOff = yOff + zEnd * SizeX;
                        for (int ix = x; ix < xEnd; ix++)
                        {
                            int nIdx = rowOff + ix;
                            if (visited[nIdx] || grid[nIdx] == 0 || slotTable[grid[nIdx]] != slot)
                            {
                                ok = false;
                                break;
                            }
                        }
                        if (!ok) break;
                        zEnd++;
                    }

                    // Expand along +Y while full X*Z rect matches
                    int yEnd = y + 1;
                    while (yEnd < SizeY)
                    {
                        bool ok = true;
                        int planeOff = yEnd * sliceStride;
                        for (int iz = z; iz < zEnd && ok; iz++)
                        {
                            int rowOff = planeOff + iz * SizeX;
                            for (int ix = x; ix < xEnd; ix++)
                            {
                                int nIdx = rowOff + ix;
                                if (visited[nIdx] || grid[nIdx] == 0 || slotTable[grid[nIdx]] != slot)
                                {
                                    ok = false;
                                    break;
                                }
                            }
                        }
                        if (!ok) break;
                        yEnd++;
                    }

                    // Mark visited
                    for (int iy = y; iy < yEnd; iy++)
                    {
                        int planeOff = iy * sliceStride;
                        for (int iz = z; iz < zEnd; iz++)
                        {
                            int rowOff = planeOff + iz * SizeX;
                            for (int ix = x; ix < xEnd; ix++)
                                visited[rowOff + ix] = true;
                        }
                    }

                    int bx0 = mirrorX ? SizeX - xEnd : x;
                    int bx1 = mirrorX ? SizeX - x : xEnd;
                    Vector3 lMin = new(localAnchor.X + bx0 * CubeSize, localAnchor.Y + y * CubeSize, localAnchor.Z + z * CubeSize);
                    Vector3 lMax = new(localAnchor.X + bx1 * CubeSize, localAnchor.Y + yEnd * CubeSize, localAnchor.Z + zEnd * CubeSize);
                    (Vector3 wMin, Vector3 wMax) = ChaosStructures.TransformBox(lMin, lMax, worldOrigin, quarterTurns);
                    boxes.Add(new ChaosStructureBox(wMin, wMax, slot));
                }
            }
        }
        return boxes;
    }

    /// <summary>
    /// Counts the exact number of 2D greedy-meshed exposed quads across all 6 face orientations
    /// (matching Rusty Engine's <c>GreedyCubes</c> meshing cost).
    /// </summary>
    internal int CountGreedyFaces(ChaosBuildingPalette palette)
    {
        uint[] slotTable = ResolveSlotTable(palette);
        int total = 0;

        // Sweep each of the 3 axes in both -dir and +dir
        total += CountAxisFaces(SizeX, SizeY, SizeZ, (a, u, v) => At(a, u, v), slotTable);
        total += CountAxisFaces(SizeY, SizeX, SizeZ, (a, u, v) => At(u, a, v), slotTable);
        total += CountAxisFaces(SizeZ, SizeX, SizeY, (a, u, v) => At(u, v, a), slotTable);
        return total;
    }

    private static int CountAxisFaces(int lenA, int lenU, int lenV, Func<int, int, int, byte> sample, uint[] slotTable)
    {
        uint[] mask = new uint[lenU * lenV];
        int quads = 0;
        for (int dir = -1; dir <= 1; dir += 2)
        {
            for (int a = 0; a < lenA; a++)
            {
                bool any = false;
                for (int v = 0; v < lenV; v++)
                {
                    int row = v * lenU;
                    for (int u = 0; u < lenU; u++)
                    {
                        byte cur = sample(a, u, v);
                        if (cur == 0)
                        {
                            mask[row + u] = 0;
                            continue;
                        }
                        int na = a + dir;
                        byte neighbor = (uint)na < (uint)lenA ? sample(na, u, v) : (byte)0;
                        if (neighbor == 0)
                        {
                            mask[row + u] = slotTable[cur];
                            any = true;
                        }
                        else
                        {
                            mask[row + u] = 0;
                        }
                    }
                }
                if (!any) continue;

                // 2D greedy merge over mask
                for (int v = 0; v < lenV; v++)
                {
                    int row = v * lenU;
                    for (int u = 0; u < lenU; u++)
                    {
                        uint m = mask[row + u];
                        if (m == 0) continue;
                        int w = 1;
                        while (u + w < lenU && mask[row + u + w] == m) w++;
                        int h = 1;
                        while (v + h < lenV)
                        {
                            int nextRow = (v + h) * lenU;
                            bool match = true;
                            for (int k = 0; k < w; k++)
                            {
                                if (mask[nextRow + u + k] != m) { match = false; break; }
                            }
                            if (!match) break;
                            h++;
                        }
                        for (int dy = 0; dy < h; dy++)
                        {
                            int clearRow = (v + dy) * lenU;
                            for (int dx = 0; dx < w; dx++)
                                mask[clearRow + u + dx] = 0;
                        }
                        quads++;
                    }
                }
            }
        }
        return quads;
    }

    /// <summary>Measures solid cubes, greedy faces, greedy boxes, and build timing (plus street-of-20 projection).</summary>
    internal ChaosBuildingMetrics Measure(ChaosBuildingPalette palette)
    {
        long start = Stopwatch.GetTimestamp();
        int solid = CountSolid();
        List<ChaosStructureBox> boxes = ToBoxes(Vector3.Zero, Vector3.Zero, 0, palette);
        int faces = CountGreedyFaces(palette);
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return new ChaosBuildingMetrics(
            Id,
            CubeSize,
            SizeX,
            SizeY,
            SizeZ,
            WidthMetres,
            HeightMetres,
            DepthMetres,
            solid,
            faces,
            boxes.Count,
            ms,
            solid * 20L,
            faces * 20L,
            ms * 20.0);
    }

    /// <summary>Encodes the voxel grid back to compact RLE layers for JSON export or Studio previews.</summary>
    internal List<(int Times, string[] Rows)> EncodeRleLayers()
    {
        List<(int Times, string[] Rows)> layers = [];
        char[] line = new char[SizeX];
        int sliceStride = SizeX * SizeZ;
        for (int y = 0; y < SizeY; y++)
        {
            string[] rows = new string[SizeZ];
            int yOff = y * sliceStride;
            for (int z = 0; z < SizeZ; z++)
            {
                int zOff = yOff + z * SizeX;
                for (int x = 0; x < SizeX; x++)
                {
                    byte r = grid[zOff + x];
                    line[x] = r > 0 && r <= marks.Length ? marks[r - 1] : '.';
                }
                rows[z] = new string(line);
            }

            if (layers.Count > 0 && RowsEqual(layers[^1].Rows, rows))
                layers[^1] = (layers[^1].Times + 1, layers[^1].Rows);
            else
                layers.Add((1, rows));
        }
        return layers;
    }

    private static bool RowsEqual(string[] a, string[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>Parses a <c>voxel_model</c> JSON (with optional <c>chaos</c> metadata block) from text.</summary>
    internal static ChaosBuilding LoadJson(string json, string? sourcePath = null)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
            root = root[0];
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{sourcePath ?? "building"}: root must be a JSON object.");

        string id = ReadRequiredString(root, "id", sourcePath);
        string name = root.TryGetProperty("name", out JsonElement nEl) && nEl.ValueKind == JsonValueKind.String ? nEl.GetString()! : id;
        float cube = root.TryGetProperty("cube", out JsonElement cEl) && cEl.ValueKind == JsonValueKind.Number ? cEl.GetSingle() : 0.125f;

        if (!root.TryGetProperty("size", out JsonElement sizeEl) || sizeEl.ValueKind != JsonValueKind.Array || sizeEl.GetArrayLength() != 3)
            throw new InvalidDataException($"{id}: 'size' must be a 3-element array [east, south, up].");
        int sizeX = sizeEl[0].GetInt32();
        int sizeZ = sizeEl[1].GetInt32();
        int sizeY = sizeEl[2].GetInt32();
        const int limit = ChaosBuildingValidator.MaxModelEdge;
        if (sizeX is < 1 or > limit || sizeY is < 1 or > limit || sizeZ is < 1 or > limit)
            throw new InvalidDataException($"{id}: 'size' dimensions must be 1 to {limit} cells.");

        if (!root.TryGetProperty("legend", out JsonElement legendEl) || legendEl.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{id}: missing 'legend' object.");

        List<string> roleList = [];
        List<char> markList = [];
        Dictionary<char, byte> markToRole = [];
        foreach (JsonProperty lp in legendEl.EnumerateObject())
        {
            if (lp.Name.Length != 1)
                throw new InvalidDataException($"{id}: legend key '{lp.Name}' must be a single character.");
            char ch = lp.Name[0];
            string roleName = lp.Value.ValueKind switch
            {
                JsonValueKind.String => lp.Value.GetString()!,
                JsonValueKind.Object when lp.Value.TryGetProperty("surface", out JsonElement s) && s.ValueKind == JsonValueKind.String => s.GetString()!,
                _ => throw new InvalidDataException($"{id}: legend entry '{ch}' must name a surface role."),
            };
            roleList.Add(roleName);
            markList.Add(ch);
            markToRole[ch] = (byte)roleList.Count;
        }

        byte[] grid = new byte[sizeX * sizeY * sizeZ];
        if (!root.TryGetProperty("layers", out JsonElement layersEl) || layersEl.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"{id}: missing 'layers' array.");

        int y = 0;
        int sliceStride = sizeX * sizeZ;
        foreach (JsonElement layer in layersEl.EnumerateArray())
        {
            int times = layer.TryGetProperty("times", out JsonElement tEl) && tEl.ValueKind == JsonValueKind.Number ? tEl.GetInt32() : 1;
            if (times < 1) throw new InvalidDataException($"{id}: layer 'times' must be >= 1.");
            if (!layer.TryGetProperty("rows", out JsonElement rowsEl) || rowsEl.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"{id}: layer missing 'rows'.");

            int rowCount = Math.Min(sizeZ, rowsEl.GetArrayLength());
            for (int rep = 0; rep < times && y < sizeY; rep++, y++)
            {
                int yOff = y * sliceStride;
                for (int z = 0; z < rowCount; z++)
                {
                    string rowStr = rowsEl[z].GetString() ?? "";
                    int cols = Math.Min(sizeX, rowStr.Length);
                    int zOff = yOff + z * sizeX;
                    for (int x = 0; x < cols; x++)
                    {
                        char ch = rowStr[x];
                        if (ch is '.' or ' ') continue;
                        if (markToRole.TryGetValue(ch, out byte roleIdx))
                            grid[zOff + x] = roleIdx;
                        else
                            throw new InvalidDataException($"{id}: layer y={y}, z={z}, x={x} uses unknown mark '{ch}'.");
                    }
                }
            }
        }

        ChaosBuildingMeta meta = ParseMeta(root, sizeX * cube, sizeZ * cube);
        return new ChaosBuilding(id, name, cube, sizeX, sizeY, sizeZ, [.. roleList], [.. markList], grid, meta, sourcePath);
    }

    internal static ChaosBuilding LoadFile(string path) =>
        LoadJson(File.ReadAllText(path), path);

    private static ChaosBuildingMeta ParseMeta(JsonElement root, float defaultW, float defaultD)
    {
        if (!root.TryGetProperty("chaos", out JsonElement c) || c.ValueKind != JsonValueKind.Object)
        {
            return new ChaosBuildingMeta(
                Kind: "structure",
                Description: "",
                PlotWidthMetres: defaultW,
                PlotDepthMetres: defaultD,
                Front: "south",
                DefaultPalette: "redgate",
                BlockMetres: 16f,
                Hollow: true,
                Storeys: [],
                Doors: [],
                Rooms: [],
                Spots: [],
                Parametric: null);
        }

        string kind = ReadOptString(c, "kind", "structure");
        string desc = ReadOptString(c, "description", "");
        float plotW = defaultW, plotD = defaultD;
        if (c.TryGetProperty("plot", out JsonElement plotEl) && plotEl.ValueKind == JsonValueKind.Array && plotEl.GetArrayLength() == 2)
        {
            plotW = plotEl[0].GetSingle();
            plotD = plotEl[1].GetSingle();
        }
        string front = ReadOptString(c, "front", "south");
        string palette = ReadOptString(c, "palette", "redgate");
        float blockMetres = c.TryGetProperty("blockMetres", out JsonElement bm) && bm.ValueKind == JsonValueKind.Number ? bm.GetSingle() : 16f;
        bool hollow = !c.TryGetProperty("hollow", out JsonElement hEl) || hEl.ValueKind != JsonValueKind.False;

        List<ChaosStoreySpec> storeys = [];
        if (c.TryGetProperty("storeys", out JsonElement stEl) && stEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement s in stEl.EnumerateArray())
            {
                storeys.Add(new ChaosStoreySpec(
                    ReadOptString(s, "id", ""),
                    ReadOptString(s, "name", ""),
                    s.TryGetProperty("y", out JsonElement sy) ? sy.GetInt32() : 0,
                    s.TryGetProperty("height", out JsonElement sh) ? sh.GetInt32() : 0));
            }
        }

        List<ChaosDoorSpec> doors = [];
        if (c.TryGetProperty("doors", out JsonElement dEl) && dEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement d in dEl.EnumerateArray())
            {
                (int ax, int ay, int az) = ReadInt3(d, "at");
                (int dx, int dy, int dz) = ReadInt3(d, "doorstep");
                doors.Add(new ChaosDoorSpec(
                    ReadOptString(d, "id", ""),
                    ReadOptString(d, "name", ""),
                    ReadOptString(d, "kind", "door"),
                    ReadOptString(d, "side", front),
                    ax, ay, az,
                    d.TryGetProperty("width", out JsonElement dw) ? dw.GetInt32() : 0,
                    d.TryGetProperty("height", out JsonElement dh) ? dh.GetInt32() : 0,
                    dx, dy, dz));
            }
        }

        List<ChaosRoomSpec> rooms = [];
        if (c.TryGetProperty("rooms", out JsonElement rEl) && rEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement r in rEl.EnumerateArray())
            {
                (int x0, int y0, int z0) = ReadInt3(r, "min");
                (int x1, int y1, int z1) = ReadInt3(r, "max");
                rooms.Add(new ChaosRoomSpec(
                    ReadOptString(r, "id", ""),
                    ReadOptString(r, "name", ""),
                    ReadOptString(r, "storey", "ground"),
                    x0, y0, z0, x1, y1, z1));
            }
        }

        List<ChaosSpotSpec> spots = [];
        if (c.TryGetProperty("spots", out JsonElement spEl) && spEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement sp in spEl.EnumerateArray())
            {
                (int sx, int sy, int sz) = ReadInt3(sp, "at");
                spots.Add(new ChaosSpotSpec(
                    ReadOptString(sp, "id", ""),
                    ReadOptString(sp, "name", ""),
                    ReadOptString(sp, "goodFor", ""),
                    ReadOptString(sp, "forWhom", ""),
                    ReadOptString(sp, "storey", "ground"),
                    sx, sy, sz,
                    ReadOptString(sp, "facing", front),
                    !sp.TryGetProperty("indoor", out JsonElement ind) || ind.ValueKind != JsonValueKind.False));
            }
        }

        ChaosParametricSpec? parametric = null;
        if (c.TryGetProperty("parametric", out JsonElement pEl) && pEl.ValueKind == JsonValueKind.Object)
        {
            List<ChaosBuildingVariantSpec> variants = [];
            if (pEl.TryGetProperty("variants", out JsonElement vObj) && vObj.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty vp in vObj.EnumerateObject())
                {
                    JsonElement v = vp.Value;
                    variants.Add(new ChaosBuildingVariantSpec(
                        vp.Name,
                        ReadOptString(v, "label", vp.Name),
                        v.TryGetProperty("widthMetres", out JsonElement vw) ? vw.GetSingle() : 6.0f,
                        v.TryGetProperty("depthMetres", out JsonElement vd) ? vd.GetSingle() : 5.25f,
                        v.TryGetProperty("storeys", out JsonElement vs) ? vs.GetInt32() : 2,
                        ReadOptString(v, "roof", "gable"),
                        ReadOptString(v, "windowPattern", "three_bay")));
                }
            }
            parametric = new ChaosParametricSpec(
                pEl.TryGetProperty("widthMetres", out JsonElement pw) ? pw.GetSingle() : 6.0f,
                pEl.TryGetProperty("depthMetres", out JsonElement pd) ? pd.GetSingle() : 5.25f,
                pEl.TryGetProperty("storeys", out JsonElement ps) ? ps.GetInt32() : 2,
                ReadOptString(pEl, "roof", "gable"),
                ReadOptString(pEl, "windowPattern", "three_bay"),
                variants);
        }

        return new ChaosBuildingMeta(kind, desc, plotW, plotD, front, palette, blockMetres, hollow, storeys, doors, rooms, spots, parametric);
    }

    private static string ReadRequiredString(JsonElement obj, string prop, string? ctx) =>
        obj.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(el.GetString())
            ? el.GetString()!
            : throw new InvalidDataException($"{ctx ?? "building"}: missing '{prop}'.");

    private static string ReadOptString(JsonElement obj, string prop, string fallback) =>
        obj.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.String ? el.GetString()! : fallback;

    private static (int X, int Y, int Z) ReadInt3(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out JsonElement el) || el.ValueKind != JsonValueKind.Array || el.GetArrayLength() != 3)
            return (0, 0, 0);
        return (el[0].GetInt32(), el[1].GetInt32(), el[2].GetInt32());
    }
}
