using System.Diagnostics;
using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>Result of placing a building, side-by-side cube-size comparison, or street showcase in the live voxel world.</summary>
internal sealed record ChaosShowcasePlacement(
    string Summary,
    Vector3 ViewerWorldFeet,
    float ViewerYawDegrees,
    int PlacedBuildings,
    long SolidVoxels125,
    long SolidVoxels0625,
    long GreedyFaces,
    int FineChunks,
    double BuildMilliseconds);

/// <summary>
/// Places Chaos buildings onto an open showcase plot beside Redgate in the running game (Guidelines 4 &amp; 10):
/// - 12.5 cm buildings stamp directly into <see cref="ChaosStructures"/> (land's own Ring 0/1/2 cubes + 6.25 cm half-cube relief).
/// - 6.25 cm buildings admit into a lockstep-rebased 6.25 cm <see cref="SpatialSession"/> (+ 3.125 cm half-cube relief).
/// Supports single-building inspection, 12.5 cm vs 6.25 cm side-by-side comparison, and 5-variant × 2-palette streets (up to 20 houses).
/// </summary>
internal sealed class ChaosBuildingShowcase : IDisposable
{
    private const float FineVoxelSize = 0.0625f;
    private const int FinePerMetre = 16;
    private const int ChunkEdge = 32;
    private const int ChunkVolume = ChunkEdge * ChunkEdge * ChunkEdge;

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly ChaosVoxelPalette palette;
    private SpatialSession? fineSession;
    private VoxelScenePresentation? finePresentation;
    private bool disposed;

    internal ChaosBuildingShowcase(IEngineContext engine, ChaosLand land, ChaosVoxelPalette palette)
    {
        this.engine = engine;
        this.land = land;
        this.palette = palette;
    }

    internal bool HasFineSession => fineSession is not null;

    /// <summary>Places one building (optionally a named parametric variant &amp; palette) on a flat showcase pad east of Redgate.</summary>
    internal ChaosShowcasePlacement PlaceSingle(
        string buildingId,
        string? paletteId,
        string? variantId,
        long originX,
        long originZ,
        Action<double, double> rebuildWorldAround)
    {
        long started = Stopwatch.GetTimestamp();
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding building = lib.GetOrBuildVariant(buildingId, variantId);
        ChaosBuildingPalette pal = lib.Palettes.GetOrDefault(paletteId ?? building.Meta.DefaultPalette);
        ChaosBuildingMetrics metrics = building.Measure(pal);

        (double padX, double padY, double padZ) = ShowcaseAnchor();
        List<ChaosStructureBox> ringBoxes = BuildShowcasePad(padX - 10, padZ - 10, padX + 18, padZ + 18, padY);

        DisposeFineSession();
        long solid125 = 0;
        long solid0625 = 0;
        int fineChunks = 0;

        Vector3 anchor = new((float)padX, (float)padY, (float)padZ);
        if (MathF.Abs(building.CubeSize - 0.125f) < 1e-4f)
        {
            ringBoxes.AddRange(building.ToBoxes(Vector3.Zero, anchor, 0, pal));
            solid125 = metrics.SolidCubes;
        }
        else
        {
            fineChunks = AdmitFineBuildings([(building, anchor, 0, pal)], originX, originZ, out ulong fineSolid);
            solid0625 = (long)fineSolid;
        }

        land.Structures.SetShowcaseBoxes(ringBoxes);
        rebuildWorldAround(padX + building.WidthMetres * 0.5, padZ + building.DepthMetres + 5.0);

        double buildMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Vector3 viewer = new((float)(padX + building.WidthMetres * 0.5), (float)padY, (float)(padZ + building.DepthMetres + 5.5));
        string summary = FormattableString.Invariant(
            $"Placed '{building.Id}' ({building.CubeSize * 100:0.##} cm, palette={pal.Id}): {metrics.SolidCubes:N0} cubes, {metrics.GreedyFaces:N0} greedy faces, build={buildMs:F1} ms (street of 20 est: {metrics.StreetOf20SolidCubes:N0} cubes, {metrics.StreetOf20GreedyFaces:N0} faces).");
        return new ChaosShowcasePlacement(summary, viewer, 0f, 1, solid125, solid0625, metrics.GreedyFaces, fineChunks, buildMs);
    }

    /// <summary>
    /// Guideline 4 &amp; Order 2: places <c>townhouse_125</c> (left, 12.5 cm in Ring 0 + 6.25 cm relief) and
    /// <c>townhouse_0625</c> (right, 6.25 cm session + 3.125 cm relief) side by side on the same street!
    /// </summary>
    internal ChaosShowcasePlacement PlaceCubeSizeComparison(
        string? paletteId,
        long originX,
        long originZ,
        Action<double, double> rebuildWorldAround)
    {
        long started = Stopwatch.GetTimestamp();
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding house125 = lib.Get("townhouse_125");
        ChaosBuilding house0625 = lib.Get("townhouse_0625");
        ChaosBuildingPalette pal = lib.Palettes.GetOrDefault(paletteId ?? "redgate");

        ChaosBuildingMetrics m125 = house125.Measure(pal);
        ChaosBuildingMetrics m0625 = house0625.Measure(pal);

        (double padX, double padY, double padZ) = ShowcaseAnchor();
        List<ChaosStructureBox> ringBoxes = BuildShowcasePad(padX - 6, padZ - 6, padX + 24, padZ + 18, padY);

        // Left house: 12.5 cm in Ring 0 (land's own cubes + 6.25 cm half-cube relief)
        Vector3 leftAnchor = new((float)padX, (float)padY, (float)padZ);
        ringBoxes.AddRange(house125.ToBoxes(Vector3.Zero, leftAnchor, 0, pal));

        // Right house: 6.25 cm in dedicated SpatialSession (+ 3.125 cm half-cube relief), 10 m east
        Vector3 rightAnchor = new((float)(padX + 10.0), (float)padY, (float)padZ);
        DisposeFineSession();
        int fineChunks = AdmitFineBuildings([(house0625, rightAnchor, 0, pal)], originX, originZ, out ulong fineSolid);

        land.Structures.SetShowcaseBoxes(ringBoxes);
        rebuildWorldAround(padX + 8.75, padZ + 12.5);

        double buildMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Vector3 viewer = new((float)(padX + 8.75), (float)padY, (float)(padZ + 13.5));
        string summary = FormattableString.Invariant(
            $"Cube-size comparison (palette={pal.Id}, left=12.5 cm in land, right=6.25 cm session): 12.5 cm: {m125.SolidCubes:N0} cubes / {m125.GreedyFaces:N0} faces (x20: {m125.StreetOf20SolidCubes:N0} cubes, {m125.StreetOf20GreedyFaces:N0} faces) | 6.25 cm: {m0625.SolidCubes:N0} cubes / {m0625.GreedyFaces:N0} faces / {fineChunks} chunks (x20: {m0625.StreetOf20SolidCubes:N0} cubes, {m0625.StreetOf20GreedyFaces:N0} faces) | live build={buildMs:F1} ms.");
        return new ChaosShowcasePlacement(
            summary, viewer, 0f, 2,
            m125.SolidCubes, (long)fineSolid,
            m125.GreedyFaces + m0625.GreedyFaces, fineChunks, buildMs);
    }

    /// <summary>
    /// Order 3 &amp; Guideline 4: builds a full town street of parametric house variants across two palettes
    /// (default 10 houses = 5 variants × 2 palettes; pass <paramref name="count"/> = 20 for a Street of 20 benchmark)
    /// at either 12.5 cm (<paramref name="useFineScale"/> = false) or 6.25 cm (<paramref name="useFineScale"/> = true).
    /// </summary>
    internal ChaosShowcasePlacement PlaceStreet(
        bool useFineScale,
        string? paletteAId,
        string? paletteBId,
        int count,
        long originX,
        long originZ,
        Action<double, double> rebuildWorldAround)
    {
        long started = Stopwatch.GetTimestamp();
        count = Math.Clamp(count, 2, 20);
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding baseHouse = lib.Get(useFineScale ? "townhouse_0625" : "townhouse_125");
        ChaosBuildingPalette palA = lib.Palettes.GetOrDefault(paletteAId ?? "poor_quarter");
        ChaosBuildingPalette palB = lib.Palettes.GetOrDefault(paletteBId ?? "rich_quarter");

        string[] variantOrder = ["narrow", "standard", "cottage_one", "tall", "wide_merchant"];
        ChaosBuilding[] variants = [.. variantOrder.Select(v => lib.GetOrBuildVariant(baseHouse.Id, v))];

        int perSide = (count + 1) / 2;
        double spacing = 9.5;
        double streetLen = perSide * spacing + 8.0;
        (double padX, double padY, double padZ) = ShowcaseAnchor();

        List<ChaosStructureBox> ringBoxes = BuildShowcasePad(padX - 12, padZ - 6, padX + 20, padZ + streetLen, padY);
        List<(ChaosBuilding Building, Vector3 Origin, int QuarterTurns, ChaosBuildingPalette Palette)> finePlacements = [];

        long totalCubes = 0;
        long totalFaces = 0;
        int placed = 0;

        for (int i = 0; i < count; i++)
        {
            bool eastSide = (i % 2) == 1;
            int row = i / 2;
            ChaosBuilding b = variants[(row + (eastSide ? 2 : 0)) % variants.Length];
            ChaosBuildingPalette pal = eastSide ? palB : palA;
            ChaosBuildingMetrics m = b.Measure(pal);
            totalCubes += m.SolidCubes;
            totalFaces += m.GreedyFaces;

            // West row faces east (+X, quarterTurns=3), East row faces west (-X, quarterTurns=1) across a 9 m street!
            double zPos = padZ + row * spacing;
            if (!eastSide)
            {
                Vector3 anchor = new((float)(padX - 9.0), (float)padY, (float)(zPos + b.WidthMetres));
                if (!useFineScale) ringBoxes.AddRange(b.ToBoxes(Vector3.Zero, anchor, 3, pal));
                else finePlacements.Add((b, anchor, 3, pal));
            }
            else
            {
                Vector3 anchor = new((float)(padX + 14.0), (float)padY, (float)zPos);
                if (!useFineScale) ringBoxes.AddRange(b.ToBoxes(Vector3.Zero, anchor, 1, pal));
                else finePlacements.Add((b, anchor, 1, pal));
            }
            placed++;
        }

        DisposeFineSession();
        int fineChunks = 0;
        long fineSolidOut = 0;
        if (useFineScale)
        {
            fineChunks = AdmitFineBuildings(finePlacements, originX, originZ, out ulong fineSolid);
            fineSolidOut = (long)fineSolid;
        }

        land.Structures.SetShowcaseBoxes(ringBoxes);
        rebuildWorldAround(padX + 2.5, padZ + 4.0);

        double buildMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Vector3 viewer = new((float)(padX + 2.5), (float)padY, (float)(padZ - 3.0));
        string fineText = useFineScale ? $"{fineChunks} fine chunks, " : "";
        string summary = FormattableString.Invariant(
            $"Placed street of {placed} houses ({(useFineScale ? "6.25 cm" : "12.5 cm")}, palettes={palA.Id}/{palB.Id}, 5 variants): {totalCubes:N0} solid cubes, {totalFaces:N0} greedy faces, {fineText}build={buildMs:F1} ms.");
        return new ChaosShowcasePlacement(
            summary, viewer, 180f, placed,
            useFineScale ? 0 : totalCubes,
            fineSolidOut,
            totalFaces,
            fineChunks,
            buildMs);
    }

    internal void Clear(Action<double, double> rebuildWorldAround)
    {
        DisposeFineSession();
        land.Structures.SetShowcaseBoxes([]);
        (double padX, _, double padZ) = ShowcaseAnchor();
        rebuildWorldAround(padX, padZ);
    }

    internal void RebaseOrigin(long originX, long originZ, bool refresh = true)
    {
        if (disposed || fineSession is null || finePresentation is null) return;
        using WorldOriginPrepared prepared = engine.WorldOrigin.Prepare(
            new WorldOriginPrepareRequest(fineSession, originX, 0, originZ, ReadOnlyMemory<WorldOriginEntityRow>.Empty));
        engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prepared));
        if (refresh) engine.VoxelScenePresentation.RefreshScene(finePresentation);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        DisposeFineSession();
    }

    private (double X, double Y, double Z) ShowcaseAnchor()
    {
        // Levelled open showcase plot just east of Redgate's east wall (well clear of the town square & road).
        double x = Math.Round((land.Redgate.X + 42.0) * 8.0) / 8.0;
        double z = Math.Round((land.Redgate.Z - 4.0) * 8.0) / 8.0;
        double y = ChaosVoxelPitch.Snap(Math.Max(land.Redgate.Elevation, land.HeightAt(x, z)) + 0.5, ChaosVoxelPitch.Medium);
        return (x, y, z);
    }

    private static List<ChaosStructureBox> BuildShowcasePad(double minX, double minZ, double maxX, double maxZ, double topY)
    {
        // Solid stone foundation pad down 4 m below topY so sloping ground never pokes through the showcase street.
        return
        [
            new ChaosStructureBox(
                new Vector3((float)minX, (float)(topY - 4.0), (float)minZ),
                new Vector3((float)maxX, (float)topY, (float)maxZ),
                (uint)ChaosTerrainMaterial.RoadCobble),
        ];
    }

    private int AdmitFineBuildings(
        IReadOnlyList<(ChaosBuilding Building, Vector3 Origin, int QuarterTurns, ChaosBuildingPalette Palette)> placements,
        long originX,
        long originZ,
        out ulong solidVoxels)
    {
        fineSession = engine.Spatial.CreateSession(new SpatialSessionConfig(FineVoxelSize, ChunkEdge, VoxelSurfaceMode.GreedyCubes));
        ChaosVoxelPalette.ConfigureSession(engine, fineSession, collides: true);
        finePresentation = engine.VoxelScenePresentation.ProjectScene(new(fineSession, palette.Bindings));

        using (WorldOriginPrepared prepared = engine.WorldOrigin.Prepare(
            new WorldOriginPrepareRequest(fineSession, originX, 0, originZ, ReadOnlyMemory<WorldOriginEntityRow>.Empty)))
        {
            engine.WorldOrigin.Commit(new WorldOriginCommitRequest(prepared));
        }

        Dictionary<(int X, int Y, int Z), uint[]> chunks = [];
        foreach ((ChaosBuilding b, Vector3 origin, int q, ChaosBuildingPalette pal) in placements)
        {
            uint[] slotTable = b.ResolveSlotTable(pal);
            int baseVx = (int)Math.Round(origin.X * FinePerMetre);
            int baseVy = (int)Math.Round(origin.Y * FinePerMetre);
            int baseVz = (int)Math.Round(origin.Z * FinePerMetre);
            int qNorm = ((q % 4) + 4) % 4;

            for (int y = 0; y < b.SizeY; y++)
            for (int z = 0; z < b.SizeZ; z++)
            for (int x = 0; x < b.SizeX; x++)
            {
                byte role = b.At(x, y, z);
                if (role == 0) continue;
                uint slot = slotTable[role];
                (int rx, int rz) = qNorm switch
                {
                    1 => (-z, x),
                    2 => (-x, -z),
                    3 => (z, -x),
                    _ => (x, z),
                };
                int gx = baseVx + rx;
                int gy = baseVy + y;
                int gz = baseVz + rz;
                int cx = FloorDiv(gx, ChunkEdge);
                int cy = FloorDiv(gy, ChunkEdge);
                int cz = FloorDiv(gz, ChunkEdge);
                (int, int, int) key = (cx, cy, cz);
                if (!chunks.TryGetValue(key, out uint[]? cells))
                {
                    cells = new uint[ChunkVolume];
                    chunks[key] = cells;
                }
                int ix = gx - cx * ChunkEdge;
                int iy = gy - cy * ChunkEdge;
                int iz = gz - cz * ChunkEdge;
                cells[ix + ChunkEdge * (iy + ChunkEdge * iz)] = slot;
            }
        }

        List<((int X, int Y, int Z) Key, uint[] Cells)> all = [.. chunks.Select(kv => (kv.Key, kv.Value))];
        const int batchSize = 64;
        for (int i = 0; i < all.Count; i += batchSize)
        {
            int count = Math.Min(batchSize, all.Count - i);
            VoxelResidencyOperation[] ops = new VoxelResidencyOperation[count];
            uint[] materials = new uint[count * ChunkVolume];
            for (int j = 0; j < count; j++)
            {
                ((int cx, int cy, int cz), uint[] cells) = all[i + j];
                uint offset = (uint)(j * ChunkVolume);
                cells.CopyTo(materials, (int)offset);
                ops[j] = new VoxelResidencyOperation(
                    VoxelResidencyOperationKind.Admit,
                    new VoxelChunkIdentity(cx, cy, cz),
                    offset,
                    ChunkVolume);
            }
            engine.Voxel.ApplyResidency(new VoxelResidencyTransaction(
                ReadOnlyMemory<uint>.Empty,
                fineSession,
                ops,
                materials,
                ReadOnlyMemory<float>.Empty,
                false));
        }

        engine.VoxelScenePresentation.RefreshScene(finePresentation);
        solidVoxels = engine.Voxel.ReadScene(new VoxelSceneReadRequest(fineSession)).SolidVoxelCount;
        return all.Count;
    }

    private void DisposeFineSession()
    {
        finePresentation?.Dispose();
        finePresentation = null;
        fineSession?.Dispose();
        fineSession = null;
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (value - divisor + 1) / divisor;
}
