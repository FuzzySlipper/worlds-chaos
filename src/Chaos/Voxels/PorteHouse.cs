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
        Hall = new(id, instance, walls, corner, turn, state?.Removed, charred: state?.Charred);
        Door = new(id + "/door", instance + 1, leaf, Hinge, turn, state?.LeafRemoved, hinged: true, charred: state?.LeafCharred);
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

    internal PorteHouseState Capture() => new(Id, Open, [.. Hall.Removed], [.. Door.Removed],
        Hall.SavedChar, Door.SavedChar);
}

internal sealed class PortePart
{
    private readonly bool hinged;
    private bool copied;
    private bool sharesShell;

    internal string Key { get; }
    internal ulong Instance { get; }
    internal Vector3 Corner { get; set; }
    internal Quaternion Turn { get; set; }
    internal PorteVoxelGrid Grid { get; private set; }
    internal List<int> Removed { get; }
    private readonly HashSet<int> scorched = [];
    internal bool HasChar => scorched.Count != 0;
    internal int[]? SavedChar => HasChar ? [.. scorched.Order()] : null;
    internal PorteShell Shell { get; private set; }
    internal string? SharedMesh { get; }
    internal bool Dirty { get; set; }
    internal bool Gone => Shell.Triangles.Length == 0;

    internal PortePart(string key, ulong instance, PorteVoxelGrid grid, Vector3 corner,
        Quaternion turn, int[]? removed, bool hinged = false, string? sharedMesh = null, PorteShell? sharedShell = null,
        int[]? charred = null)
    {
        Key = key;
        Instance = instance;
        Corner = corner;
        Turn = turn;
        Grid = grid;
        this.hinged = hinged;
        Removed = removed == null ? [] : [.. removed];
        SharedMesh = sharedMesh;
        if (Removed.Count > 0)
        {
            EnsureCopy();
            foreach (int addr in Removed)
            {
                var (x, y, z) = Decode(addr);
                if (Contains(x, y, z)) Grid.Cells[Index(x, y, z)] = 0;
            }
        }
        if (charred != null)
            foreach (int addr in charred)
            {
                var (x, y, z) = Decode(addr);
                Char(x, y, z);
            }
        sharesShell = sharedShell is not null && Removed.Count == 0;
        Shell = sharesShell ? sharedShell! : new(Grid);
    }

    private bool Contains(int x, int y, int z) =>
        (uint)x < Grid.SizeX && (uint)y < Grid.SizeY && (uint)z < Grid.SizeZ;
    private int Index(int x, int y, int z) => x + Grid.SizeX * (y + Grid.SizeY * z);
    internal static (int X, int Y, int Z) Decode(int addr) => (addr & 255, (addr >> 8) & 255, addr >> 16);

    private void EnsureCopy()
    {
        // The original can still be in use by a neighbouring plot or a
        // preparation worker making the first distant silhouette.
        if (copied) return;
        Grid = Grid with { Cells = [.. Grid.Cells] };
        copied = true;
    }

    internal uint SlotAt(int x, int y, int z)
    {
        if (!Contains(x, y, z)) return 0;
        uint raw = Grid.Cells[Index(x, y, z)];
        return raw == 0 || Grid.Palette == PortePaletteKind.Terrain ? raw : Material(raw);
    }

    internal bool Char(int x, int y, int z)
    {
        uint slot = SlotAt(x, y, z);
        if (slot == ChaosStructureSlot.CharredTimber || ShotDamage.Material(slot) != ShotMaterial.Wood) return false;
        EnsureCopy();
        Grid.Cells[Index(x, y, z)] = Grid.Palette == PortePaletteKind.Terrain ? ChaosStructureSlot.CharredTimber : Charred;
        scorched.Add(x | y << 8 | z << 16);
        return true;
    }

    internal void Clear(int x, int y, int z)
    {
        if (!Contains(x, y, z) || Grid.Cells[Index(x, y, z)] == 0) return;
        EnsureCopy();
        Grid.Cells[Index(x, y, z)] = 0;
        scorched.Remove(x | y << 8 | z << 16);
        Removed.Add(x | y << 8 | z << 16);
    }

    internal int FinishCut(int before)
    {
        if (Removed.Count == before) return 0;
        bool Solid(int x, int y, int z) => Contains(x, y, z) && Grid.Cells[Index(x, y, z)] != 0;
        var cut = Removed.Skip(before).Select(Decode);
        foreach (var (x, y, z) in ChaosRockCrater.Unsupported(cut, Solid, (x, y, _) => hinged ? x == 0 : y == 0))
            Clear(x, y, z);
        if (sharesShell)
        {
            Shell = new(Grid);
            sharesShell = false;
        }
        else
        {
            Vector3 first = new(Grid.SizeX, Grid.SizeY, Grid.SizeZ), last = Vector3.Zero;
            foreach (var (x, y, z) in cut)
            {
                first = Vector3.Min(first, new(x, y, z));
                last = Vector3.Max(last, new(x, y, z));
            }
            Shell.Recut(Grid, first, last);
        }
        return Removed.Count - before;
    }

    internal Transform Pose(Vector3 anchor) => new(anchor + Corner, Turn, Vector3.One);

    // The country weapons already know the strength and chip colours of these materials.
    internal static uint Material(uint slot) => slot switch
    {
        Charred => ChaosStructureSlot.CharredTimber,
        StoneMoss or ChimneyBrick or ChimneyCap or SlateFlag or ArchBrick or RedStock or PurpleStock or BuffStock
            or Freestone or RoofSlate or RidgeSlate or Porcelain or OchreTile or RiverBrick or TilePan or TileRoll
            or ChaosRoomSlot.Paving or Limestone or Basalt or Footing or TerraceStone or RedEarth or Oxblood or BlueGreen
            or BakedClay or Alabaster or Cobalt or Lapis or Peacock or Garnet
            or Clinker or Tile or Bluestone or WharfStone or Salt or StoneQuoin or Flagstone or StoneDark or Stone or Cinder or StoveTile
            or ChaosRoomSlot.Brick or ChaosRoomSlot.Fieldstone or ChaosRoomSlot.Slate => ChaosStructureSlot.StoneMasonry,
        ClearGlass or SeaGlass or LanternPane or WindowGlow or UpperGlass or SkyGlass or SmokedGlass or LamplitGlass
            or HoneyGlass or ChaosRoomSlot.Bottle => ChaosStructureSlot.WindowGlass,
        WindowLead or Zinc or Seam or Boiler or BrassEdge or Buckle or Stove or ChaosRoomSlot.Pewter or ChaosRoomSlot.Brass
            or Gilt or Patina or CastIron or Copper or Bronze or Iron or Locket or Bilge or CopperSeam or BottleTin => ChaosStructureSlot.IronTrim,
        Plaster or PlasterWarm or Limewash or OchreWash or ShellLime or ChaosRoomSlot.Lime or Butter => ChaosStructureSlot.PlasterWall,
        _ => ChaosStructureSlot.TimberBeam
    };

    internal int Carve(Vector3 centre, float radius, float power, out uint material)
    {
        var g = Grid;
        var at = Vector3.Transform(centre - Corner, Quaternion.Conjugate(Turn)) / g.Pitch - new Vector3(.5f);
        float r = radius / g.Pitch;
        float reach = r > 3 ? r * 1.12f : r;
        material = 0;
        int before = Removed.Count;
        float closest = float.MaxValue;
        for (int z = Math.Max(0, (int)(at.Z - reach)); z <= Math.Min(g.SizeZ - 1, at.Z + reach); z++)
        for (int y = Math.Max(0, (int)(at.Y - reach)); y <= Math.Min(g.SizeY - 1, at.Y + reach); y++)
        for (int x = Math.Max(0, (int)(at.X - reach)); x <= Math.Min(g.SizeX - 1, at.X + reach); x++)
        {
            uint kind = SlotAt(x, y, z);
            if (kind == 0) continue;
            float d = Vector3.Distance(at, new(x, y, z)) / r;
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
            Clear(x, y, z);
        }
        return FinishCut(before);
    }
}
