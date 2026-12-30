using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using RustyWorlds.Towns.Blocks;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// All local distances below are metres east and south of the north-west
// corner, measured up from quay level. No terrain sampling at render time.
internal sealed partial class PorteTownArt(ChaosTownSite site, TownSketch sketch)
{
    private const float Cube = ChaosCottage.VoxelSize;
    private readonly BlockTown town = sketch.Town;
    private readonly Dictionary<string, PorteMeshSource> meshes = [];
    private readonly List<PorteInstance> instances = [];
    private readonly List<PorteHouse> houses = [];
    private readonly List<PortePart> facades = [];
    private readonly List<PorteMotionSite> motions = [];
    private readonly List<PorteStreetTree> trees = [];
    private readonly List<PorteSolid> solids = [];
    private readonly float width = site.Side * site.Columns;
    private readonly float depth = site.Side * site.Rows;

    internal PorteTownBlueprint Blueprint(CottageRules cottages)
    {
        var palette = town.Houses.Select(h => h.House.Name).Where(k => k.StartsWith("home/")).Distinct()
            .Select(k => new CottageNeighbour(cottages.Plan(k[5..]), 0)).ToArray();
        Vector3 low = new(-4, -12, site.Set == "winter_porte" ? -35 : -4), high = new(width + 4, 30, depth + 6);
        return new(site, site.Origin, town, palette, [.. meshes.Values], instances, motions, trees, solids,
            [(site.Origin + low, site.Origin + high)], low, high, town.Houses.Count, town.Shape.Cells.Count) { Houses = houses, Facades = facades };
    }

    private static Quaternion Rotation(int facing) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, -facing * MathF.PI / 2);
    private static PorteVoxelGrid Grid(ShiftMesh m) => new(m.Width, m.Height, m.Depth, m.PitchCells * Cube, m.Cells);

    private void Place(string key, Vector3 at, int facing = 0, bool distant = true) =>
        instances.Add(new(key, at, Rotation(facing), Vector3.One, distant));

    private void Box(uint slot, Vector3 low, Vector3 extent)
    {
        string key = "box/" + slot;
        meshes.TryAdd(key, new(key, () => new(1, 1, 1, 1, [slot]), GenerateCoarseLod: false, Priority: 12));
        instances.Add(new(key, low, Quaternion.Identity, extent));
    }

    internal void Buildings(CottageRules cottages, Dictionary<string, CottageProof> proofs,
        ChaosBuildingLibrary library, BuildingStyles styles, IReadOnlyDictionary<string, PorteHouseState> saved,
        ulong houseInstanceBase = 48_600_000UL)
    {
        Dictionary<string, (PorteVoxelGrid Grid, PorteShell Shell)> templates = [];
        foreach (var h in town.Houses)
        {
            var key = h.House.Name;
            var proof = proofs.GetValueOrDefault(key);
            int front = 0;
            var model = proof?.Model;
            if (model == null)
            {
                string[] parts = key.Split('/');
                model = library.GetOrBuildVariant(parts[1], parts.Length == 3 ? parts[2] : null);
                front = model.Meta.Front switch { "east" => 1, "south" => 2, "west" => 3, _ => 0 };
            }
            int facing = (TownSketch.Facing(h.Yaw) - front + 4) % 4;
            var turn = Rotation(facing);
            var extent = new Vector3(model.WidthMetres, 0, model.DepthMetres);
            var corner = h.Foot - Vector3.Transform(extent / 2, turn);
            var drawing = sketch.Catalogue.Blocks[h.Plot.Block.Block.Name];
            var lot = drawing.Plots.Single(p => p.Name == h.Plot.Plot.Name);
            // Preserve the waterfront save addresses. Every plot has an
            // identity even when many plots use the same painted template.
            string prefix = site.Set == "winter_porte" ? "quay" : site.Set;
            string id = $"{prefix}/{h.Plot.Cell.Column}/{h.Plot.Cell.Row}/{h.Plot.Plot.Name}/{key}";
            PorteHouse? house = null;
            if (proof != null && lot.Enterable)
            {
                house = new PorteHouse(id, cottages.Plan(key[5..]), proof, corner, turn, houseInstanceBase + 2 * (ulong)houses.Count,
                    saved.GetValueOrDefault(id));
                houses.Add(house);
                foreach (var part in new[] { house.Hall, house.Door })
                {
                    if (part.Gone) continue;
                    var original = part.Grid;
                    meshes.Add(part.Key, new(part.Key, () => original, GenerateCoarseLod: part == house.Hall,
                        Priority: key == "home/customs" ? 18 : 10));
                    instances.Add(new(part.Key, part.Corner, part.Turn, Vector3.One));
                }
            }
            else
            {
                // Scenery buildings keep their closed leaf in the wall.
                // Their old full-plot box would also block every new hole.
                if (!templates.TryGetValue(key, out var template))
                {
                    var colours = proof?.Paint ?? library.Palettes.GetOrDefault(styles.Sets[sketch.Set].Palette);
                    var material = proof == null ? PortePaletteKind.Terrain : PortePaletteKind.Cottage;
                    var grid = new PorteVoxelGrid(model.SizeX, model.SizeY, model.SizeZ, model.CubeSize,
                        TownPieces.HouseCells(model, colours, proof), material);
                    template = (grid, new PorteShell(grid));
                    templates.Add(key, template);
                }
                string address = id + "/facade";
                var state = saved.GetValueOrDefault(address);
                string mesh = state is { Removed.Length: > 0 } or { Charred.Length: > 0 } ? address : key;
                var part = new PortePart(address, houseInstanceBase + 50_000UL + (ulong)facades.Count,
                    template.Grid, corner, turn, state?.Removed, sharedMesh: mesh == key ? key : null,
                    sharedShell: template.Shell, charred: state?.Charred);
                facades.Add(part);
                if (!part.Gone)
                {
                    var original = part.Grid;
                    meshes.TryAdd(mesh, new(mesh, () => original, Priority: 10));
                    instances.Add(new(mesh, corner, turn, Vector3.One, PartKey: address));
                }
            }
            if (proof == null) continue;
            var plan = cottages.Plan(key[5..]);
            if (plan.HasMotion)
            {
                var pivot = new Vector3(proof.ZeroX, 0, proof.ZeroZ) * Cube;
                motions.Add(new(new ShiftMotion(plan), corner + Vector3.Transform(pivot, turn), turn, house));
            }
        }
    }

    internal void Streets()
    {
        const float skin = ChaosPorteSite.PavingUnderMetres;
        int side = sketch.Side;
        int n = side * 8;
        foreach (var g in town.Shape.Cells)
        {
            var cell = g.Cell;
            var block = town[cell];
            var source = sketch.Catalogue.Blocks[block.Block.Name];
            var at = town.MiddleOf(cell) - new Vector3(side * .5f, 0, side * .5f);
            string key = $"base/{cell.Column}/{cell.Row}";
            meshes.Add(key, new(key, () => new(n, 1, n, skin, TownPieces.Paving(block, n, 8, sketch.Set),
                PortePaletteKind.Terrain), GenerateCoarseLod: false, Priority: 15));
            Place(key, at - Vector3.UnitY * skin);
            solids.Add(new(at - Vector3.UnitY * 4, at + new Vector3(side, 0, side)));
            // Fill behind the seaward stone facing. Inland faces meet the
            // actual graded land immediately under the paved surface.
            if (site.Set == "winter_porte" && cell.Row == 0)
                Box(StoneDark, at - Vector3.UnitY * 5, new(side, 5 - skin, side));
            foreach (var item in source.Props)
            {
                var placed = town.Stands(cell, new(item.X, 0, item.Z), item.Facing * MathF.PI / 2);
                Prop(item.Kind, placed.At, TownSketch.Facing(placed.Yaw), source.Square && site.Set == "winter_porte");
            }
        }

        // All three terraces stand level across the east-west axis.
        foreach (var wall in town.Plan.Walls)
        {
            for (int i = 1; i < wall.Line.Count; i++)
            {
                Vector3 a = wall.Line[i - 1], b = wall.Line[i];
                Facing(Vector3.Min(a, b) + Vector3.UnitY * wall.Height, 0,
                    (int)MathF.Round(Vector3.Distance(a, b)), wall.Height);
                solids.Add(new(Vector3.Min(a, b) - Vector3.UnitZ * .2f,
                    Vector3.Max(a, b) + Vector3.UnitY * wall.Height));
            }
        }
        foreach (var stair in town.Steps)
        {
            int count = (int)MathF.Round(stair.Rise / (3 * Cube));
            float run = stair.Run / count;
            var size = new Vector3(stair.Width, 0, run);
            for (int i = 0; i < count; i++)
            {
                var low = stair.Foot + new Vector3(-stair.Width / 2, 0, i * run);
                var tread = size + Vector3.UnitY * (stair.Rise * (i + 1) / count);
                Box(site.Set == "heights" ? Footing : WharfStone, low, tread - Vector3.UnitY * Cube);
                Box(site.Set == "heights" ? ShellLime : Salt, low + Vector3.UnitY * (tread.Y - Cube) - Vector3.UnitZ * .03f,
                    size + new Vector3(0, Cube, .03f));
                solids.Add(new(low, low + tread));
            }
            int h = (int)MathF.Round(stair.Rise / Cube);
            string key = "step_light/" + h;
            meshes.TryAdd(key, new(key, () => Grid(TownPieces.StepLamp(h)), GenerateCoarseLod: false));
            var half = new Vector3(5, 0, 5) * Cube;
            foreach (int sign in (int[])[-1, 1])
            {
                var at = stair.Foot + new Vector3(sign * (stair.Width / 2 + .4375f), 0, stair.Run);
                Place(key, at - half, distant: false);
                solids.Add(new(at - half, at + half + Vector3.UnitY * (stair.Rise + 2)));
            }
        }
    }

    private void Prop(string kind, Vector3 at, int facing, bool market)
    {
        if (kind == "tree")
        {
            trees.Add(new((int)(at.X * 3 + at.Z), at, Rotation((int)at.Z % 4), .62f + ((int)at.X % 4) * .045f));
            solids.Add(new(at - new Vector3(.32f, 0, .32f), at + new Vector3(.32f, 3, .32f)));
            return;
        }
        bool pavilion = market && kind == "well";
        bool bolts = market && kind == "stall" && facing < 2;
        string key = pavilion ? "prop/pavilion" : bolts ? "prop/bolts" : "prop/" + kind;
        meshes.TryAdd(key, new(key, () => Grid(TownPieces.Prop(kind, pavilion, bolts)), GenerateCoarseLod: false));
        var size = TownCatalogue.Sizes[kind];
        var half = new Vector3(size.Width, 0, size.Depth) / 2;
        Place(key, at - Vector3.Transform(half, Rotation(facing)), facing, distant: pavilion);
        if (facing % 2 == 1) half = new(half.Z, 0, half.X);
        solids.Add(new(at - half, at + half + Vector3.UnitY * (pavilion ? 5.125f : kind is "bench" or "fence" ? 1 : 3)));
    }

    internal void Landing(CottageRules cottages, ChaosPorteSite harbour)
    {
        Vector3 pier = new(width / 2, 0, (float)(harbour.AnchorZ - harbour.OriginZ));
        List<(Vector3 Min, Vector3 Max)> bounds = [];
        int index = 0;
        foreach (var piece in ChaosCottage.LandingPieces(cottages.Plan("customs"), bounds))
        {
            string key = "pier/" + index++;
            meshes.Add(key, new(key, () => Grid(piece.Mesh), Priority: 9));
            Place(key, pier + piece.Corner * Cube);
        }
        foreach (var b in bounds) solids.Add(new(pier + b.Min * Cube, pier + b.Max * Cube));
        var port = new PorteLanding(harbour.AnchorX, harbour.AnchorZ, harbour.QuayFloor, false);
        motions.Add(new(new ShiftMotion(port), pier, Quaternion.Identity));
        Facing(Vector3.Zero, 0, (int)width, 5);
        Facing(new(width, 0, 0), 1, site.Side, 5);
        Facing(new(0, 0, site.Side), 3, site.Side, 5);
    }

    private void Facing(Vector3 lip, int facing, int length, float height)
    {
        int h = (int)MathF.Round(height / Cube);
        var turn = Rotation(facing);
        for (int i = 0; i < length; i += 4)
        {
            int w = Math.Min(4, length - i) * 16;
            bool ivy = ((int)lip.X + (int)lip.Z + i / 4 + facing) % 3 == 1;
            string key = $"revetment/{w}/{h}/{ivy}";
            meshes.TryAdd(key, new(key, () => Grid(TownPieces.Revetment(w, h, ivy)), GenerateCoarseLod: false));
            Place(key, lip + Vector3.Transform(new(i, -height, -6 * Cube), turn), facing);
        }
    }

    internal void Enclosure(ChaosPorteSite harbour)
    {
        Vector3 gate = harbour.GateWorld - site.Origin;
        meshes.Add("gate", new("gate", () => Grid(PorteGate.Arch()), Priority: 20));
        Place("gate", gate - new Vector3(PorteGate.HalfWidth * Cube, 1, 0));
        float half = PorteGate.Opening * Cube;
        solids.Add(new(gate + new Vector3(-6, -1, 0), gate + new Vector3(-half, 8, 3.75f)));
        solids.Add(new(gate + new Vector3(half, -1, 0), gate + new Vector3(6, 8, 3.75f)));
        solids.Add(new(gate + new Vector3(-half, 4.25f, .25f), gate + new Vector3(half, 9, 3)));
        Curtain(new(0, gate.Y, depth), 0, (int)gate.X - 6);
        Curtain(gate + Vector3.UnitX * 6, 0, (int)(width - gate.X) - 6);
        // Leave the seaward terrace open around the crane and packet shed.
        for (int row = 1; row < site.Rows; row++)
        {
            float y = site.RowOffset(row);
            Curtain(new(width, y, (row + 1) * site.Side), 3, site.Side);
            Curtain(new(0, y, row * site.Side), 1, site.Side);
        }
    }

    private void Curtain(Vector3 at, int facing, int length)
    {
        var turn = Rotation(facing);
        for (int i = 0; i < length; i += 6)
        {
            int metres = Math.Min(6, length - i);
            string key = "wall/" + metres;
            meshes.TryAdd(key, new(key, () => Grid(PorteGate.Curtain(metres)), Priority: 11));
            Place(key, at + Vector3.Transform(new(i, -3, 0), turn), facing);
        }
        var end = at + Vector3.Transform(new Vector3(length, 0, 1.5f), turn);
        solids.Add(new(Vector3.Min(at, end) - Vector3.UnitY * 3, Vector3.Max(at, end) + Vector3.UnitY * 3.75f));
    }
}
