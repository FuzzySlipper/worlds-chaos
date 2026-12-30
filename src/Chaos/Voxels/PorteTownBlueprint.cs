using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using RustyWorlds.Towns.Blocks;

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
    bool ShowInCoarse = true,
    string? PartKey = null);

/// <summary>One animated <see cref="ShiftMotion"/> site relative to <see cref="PorteTownBlueprint.Origin"/> (e.g. customs silk, packet signal, ferry).</summary>
internal readonly record struct PorteMotionSite(
    ShiftMotion Motion,
    Vector3 PositionFromOrigin,
    Quaternion Turn,
    PorteHouse? House = null)
{
    internal bool Supported(Vector3 cell)
    {
        if (House == null) return true;
        var local = cell + House.RoomZero;
        var grid = House.Hall.Grid;
        return grid.Cells[(int)local.X + grid.SizeX * ((int)local.Y + grid.SizeY * (int)local.Z)] != 0;
    }
}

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
    ChaosTownSite Site,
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
    int BlockCount)
{
    internal IReadOnlyList<PorteHouse> Houses { get; init; } = [];
    internal IReadOnlyList<PortePart> Facades { get; init; } = [];
}

internal static class PorteTownFactory
{
    internal static PorteTownBlueprint Build(ChaosTownSite site, ChaosPorteSite port, ulong seed, ChaosBuildingLibrary library,
        CottageRules cottages, BuildingStyles styles, IReadOnlyDictionary<string, PorteHouseState> saved,
        ulong houseInstanceBase = 48_600_000UL)
    {
        // Build each unique shell only once on the preparation worker. Its
        // measured eaves constrain the plot, and its voxels supply the mesh.
        var set = site.Set;
        var quarter = set == "winter_porte" ? "ferry" : set;
        var inv = new StyleInventory();
        Dictionary<string, CottageProof> proofs = [];
        // An edited plot may borrow from another style. Only materialise
        // candidates for this district on the streaming worker.
        var drawings = styles.Town?.Quarters?.GetValueOrDefault(quarter)?.Choices;
        var ids = drawings?.Values.SelectMany(group => group).Distinct() ?? [];
        HashSet<string> keys = [];
        bool unrestricted = false;
        foreach (string id in ids)
        {
            if (!styles.Town!.Blocks.TryGetValue(id, out var block)) continue;
            foreach (var plot in block.Plots)
            {
                if (!string.IsNullOrEmpty(plot.Building)) keys.Add(plot.Building);
                else if (plot.Choices is { Length: > 0 }) keys.UnionWith(plot.Choices);
                else if (!string.IsNullOrEmpty(plot.Set)) keys.UnionWith(styles.Sets[plot.Set].Buildings);
                else unrestricted = true;
            }
        }
        foreach (string id in cottages.Homes.Keys)
        {
            string key = "home/" + id;
            if (!unrestricted && !keys.Contains(key)) continue;
            var plan = cottages.Plan(id);
            var proof = ChaosCottage.Prove(plan);
            proofs.Add(key, proof);
            inv.AddHome(plan, proof.Model);
        }
        if (unrestricted || keys.Any(k => k.StartsWith("model/", StringComparison.Ordinal)))
            inv.AddLibrary(library);
        var heights = site.RowFloors.Select(h => h - site.Origin.Y).ToArray();
        var sketch = TownSketch.Make(styles, inv, set, unchecked((int)seed), site.Rows, true, out var why,
            quarter: quarter, rowOffsets: heights);
        if (sketch == null || sketch.Columns != site.Columns || sketch.Side != site.Side)
        {
            Console.Error.WriteLine($"{site.Name} did not fit its site. {why}");
            // Leave the valley playable if the drawing was removed
            // while editing. Never substitute a different street or gate.
            return new(site, site.Origin, null, [], [], [], [], [], [], [], Vector3.Zero,
                new(site.Columns * site.Side, 0, site.Rows * site.Side), 0, 0);
        }
        var waterfront = new PorteTownArt(site, sketch);
        waterfront.Streets();
        waterfront.Buildings(cottages, proofs, library, styles, saved, houseInstanceBase);
        if (set == "winter_porte")
        {
            waterfront.Landing(cottages, port);
            waterfront.Enclosure(port);
        }
        if (set == "heights") waterfront.Batteries();
        return waterfront.Blueprint(cottages);
    }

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
}
