using System.Numerics;
using Chaos.Land;
using Chaos.Buildings;
using Rusty.Engine;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Private copies only for the plots the player can change. The proof and the
// street catalogue remain pristine, even if a neighbour uses the same drawing.
internal sealed class PorteHouse
{
    private const float Cell = ChaosCottage.VoxelSize;
    private static readonly Vector3 Pivot = new(0, 0, ChaosCottage.DoorDepth * Cell);
    private static readonly Quaternion Swing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2);

    internal CottagePlan Plan { get; }
    internal Vector3 RoomZero { get; }
    internal Vector3 RoomOrigin => Hall.Corner + Vector3.Transform(RoomZero * Cell, Hall.Turn);
    internal string Id { get; }
    internal string Name { get; }
    internal PortePart Hall { get; }
    internal PortePart Door { get; }
    internal bool Open { get; private set; }
    internal Vector3 Hinge { get; }

    internal PorteHouse(string id, CottagePlan plan, CottageProof proof, Vector3 corner, Quaternion turn, ulong instance,
        PorteHouseState? state)
    {
        Plan = plan;
        RoomZero = new(proof.ZeroX, 0, proof.ZeroZ);
        Id = id;
        Name = proof.Model.Name;
        var b = proof.Model;
        var walls = new PorteVoxelGrid(b.SizeX, b.SizeY, b.SizeZ, Cell, TownPieces.HouseCells(b, proof.Paint, null));
        var leaf = new PorteVoxelGrid(ChaosCottage.DoorWidth, ChaosCottage.DoorHeight, ChaosCottage.DoorDepth,
            Cell, [.. proof.Leaf]);
        Hinge = corner + Vector3.Transform(new Vector3(proof.ZeroX - 11, 3, proof.ZeroZ - 37) * Cell, turn);
        Hall = new(id, instance, walls, corner, turn, state?.Removed);
        Door = new(id + "/door", instance + 1, leaf, Hinge, turn, state?.LeafRemoved, hinged: true);
        SetOpen(state?.Open == true);
    }

    internal void SetOpen(bool open)
    {
        Open = open;
        Door.Turn = open ? Hall.Turn * Swing : Hall.Turn;
        Door.Corner = Hinge - Vector3.Transform(Pivot, Door.Turn);
    }

    internal bool InSwing(Vector3 feet)
    {
        var p = Vector3.Transform(feet - Hinge, Quaternion.Conjugate(Hall.Turn));
        return p.X > -.35f && p.Z > (Open ? -.52f : -.32f) && p.X * p.X + p.Z * p.Z < 1.55f * 1.55f;
    }

    internal PorteHouseState Capture() => new(Id, Open, [.. Hall.Removed], [.. Door.Removed]);
}

internal sealed class PortePart
{
    private readonly bool hinged;
    private bool copied;

    internal string Key { get; }
    internal ulong Instance { get; }
    internal Vector3 Corner { get; set; }
    internal Quaternion Turn { get; set; }
    internal PorteVoxelGrid Grid { get; private set; }
    internal List<int> Removed { get; }
    internal PorteShell Shell { get; }
    internal bool Dirty { get; set; }
    internal bool Gone => Shell.Triangles.Length == 0;

    internal PortePart(string key, ulong instance, PorteVoxelGrid grid, Vector3 corner,
        Quaternion turn, int[]? removed, bool hinged = false)
    {
        Key = key;
        Instance = instance;
        Corner = corner;
        Turn = turn;
        Grid = grid;
        this.hinged = hinged;
        Removed = removed == null ? [] : [.. removed];
        foreach (int addr in Removed)
        {
            int x = addr & 255, y = (addr >> 8) & 255, z = addr >> 16;
            if (x < grid.SizeX && y < grid.SizeY && (uint)z < grid.SizeZ)
                grid.Cells[x + grid.SizeX * (y + grid.SizeY * z)] = 0;
        }
        Shell = new(grid);
    }

    internal Transform Pose(Vector3 anchor) => new(anchor + Corner, Turn, Vector3.One);

    // The country weapons already know the strength and chip colours of these materials.
    internal static uint Material(uint slot) => slot switch
    {
        ChaosRoomSlot.Paving or Limestone or Basalt or Footing or TerraceStone or RedEarth or Oxblood or BlueGreen
            or BakedClay or Alabaster or Cobalt or Lapis or Peacock or Garnet
            or Clinker or Tile or Bluestone or WharfStone or Salt or StoneQuoin or Flagstone or StoneDark or Stone or Cinder or StoveTile
            or ChaosRoomSlot.Brick or ChaosRoomSlot.Fieldstone or ChaosRoomSlot.Slate => ChaosStructureSlot.StoneMasonry,
        ClearGlass or SeaGlass or LanternPane or WindowGlow => ChaosStructureSlot.WindowGlass,
        Gilt or Patina or CastIron or Copper or Bronze or Iron or Locket or Bilge or CopperSeam or BottleTin => ChaosStructureSlot.IronTrim,
        ShellLime or ChaosRoomSlot.Lime or Butter => ChaosStructureSlot.PlasterWall,
        _ => ChaosStructureSlot.TimberBeam
    };

    internal int Carve(Vector3 centre, float radius, float power, out uint material)
    {
        var g = Grid;
        var at = Vector3.Transform(centre - Corner, Quaternion.Conjugate(Turn)) / g.Pitch - new Vector3(.5f);
        float r = radius / g.Pitch;
        float reach = r > 3 ? r * 1.12f : r;
        Vector3 first = new(g.SizeX, g.SizeY, g.SizeZ), last = Vector3.Zero;
        material = 0;
        int before = Removed.Count;
        float closest = float.MaxValue;
        for (int z = Math.Max(0, (int)(at.Z - reach)); z <= Math.Min(g.SizeZ - 1, at.Z + reach); z++)
        for (int y = Math.Max(0, (int)(at.Y - reach)); y <= Math.Min(g.SizeY - 1, at.Y + reach); y++)
        for (int x = Math.Max(0, (int)(at.X - reach)); x <= Math.Min(g.SizeX - 1, at.X + reach); x++)
        {
            int index = x + g.SizeX * (y + g.SizeY * z);
            uint slot = g.Cells[index];
            if (slot == 0) continue;
            float d = Vector3.Distance(at, new(x, y, z)) / r;
            uint kind = Material(slot);
            // Bricks break in short staggered courses. Wood splinters in longer
            // strips. Keep the core clear enough to walk through.
            if (r > 3 && d > .78f)
            {
                bool wood = kind == ChaosStructureSlot.TimberBeam;
                int course = y / (wood ? 2 : 4), run = wood ? 9 : 5;
                int shift = course % 2 * (run / 2);
                float chip = ChaosVoxelCountry.CellNoise((x + shift) / run, course, (z + shift) / run);
                if (d > .80f + .32f * chip) continue;
            }
            else if (d > 1) continue;
            if (d < closest) (closest, material) = (d, kind);
            if (power * (1.2f - .52f * d) < ChaosVoxelPalette.Strength(kind)) continue;
            // On a fast arrival the preparation worker can still be
            // reading the original cells for the first distant silhouette.
            if (!copied)
            {
                Grid = g = g with { Cells = [.. g.Cells] };
                copied = true;
            }
            Clear(x, y, z);
        }
        if (Removed.Count == before) return 0;
        var cut = Removed.Skip(before).Select(addr => (addr & 255, (addr >> 8) & 255, addr >> 16));
        foreach (var (x, y, z) in ChaosRockCrater.Unsupported(cut, Solid, (x, y, _) => hinged ? x == 0 : y == 0))
            Clear(x, y, z);
        Shell.Recut(Grid, first, last);
        return Removed.Count - before;

        bool Solid(int x, int y, int z) => (uint)x < g.SizeX && (uint)y < g.SizeY && (uint)z < g.SizeZ
            && g.Cells[x + g.SizeX * (y + g.SizeY * z)] != 0;

        void Clear(int x, int y, int z)
        {
            g.Cells[x + g.SizeX * (y + g.SizeY * z)] = 0;
            Removed.Add(x | y << 8 | z << 16);
            first = Vector3.Min(first, new(x, y, z));
            last = Vector3.Max(last, new(x, y, z));
        }
    }
}
