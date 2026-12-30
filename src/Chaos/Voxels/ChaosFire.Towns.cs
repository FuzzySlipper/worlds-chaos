using System.Numerics;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

internal sealed partial class ChaosValleyTown
{
    internal bool IsResident(PortePart part) => resident.Contains(part.Instance);

    internal void ExposeToFire(ChaosFire fire, Vector3 centre, float reach)
    {
        if (resident.Count == 0) return;
        foreach (var part in parts.Values)
            if (IsResident(part)) fire.Expose(this, part, centre, reach);
    }
}

internal sealed partial class ChaosFire
{
    // Only give the Engine the blocks within reach of heat. An entire district
    // at 6.25 cm would be millions of mostly empty cells per building.
    // No Dynamics or second collider: the town still owns support and holes.
    private const int Side = 32;
    // Fire-only slot after the terrain's oil. Painted boards catch faster
    // than a structural timber. The original colours stay on the mesh.
    private const uint DryBoards = 57;
    private readonly record struct Block(PortePart Part, int X, int Y, int Z)
    {
        internal Transform Pose(ChaosValleyTown town) => new(town.Anchor + Part.Corner +
            Vector3.Transform(new Vector3(X, Y, Z) * Part.Grid.Pitch, Part.Turn), Part.Turn, Vector3.One);
    }

    private sealed class Fuel(ChaosValleyTown town, Block block, VoxelBody body, Transform pose)
    {
        internal readonly ChaosValleyTown Town = town;
        internal readonly Block Block = block;
        internal readonly VoxelBody Body = body;
        internal Transform Pose = pose;
        internal int Removed = block.Part.Removed.Count;
        internal readonly List<VoxelBodyCellEdit> Changes = [];
    }

    private readonly Dictionary<VoxelBodyReference, Fuel> fuels = [];
    private readonly HashSet<Block> blocks = [];
    private readonly Dictionary<PortePart, (ChaosValleyTown Town, int Before)> changed = [];
    private readonly HashSet<Vector3> fronts = [];
    private float untilFront;
    internal IReadOnlyCollection<VoxelBodyReference> HouseBodies => fuels.Keys;

    private void NearbyBuildings(Vector3 centre, float reach)
    {
        var towns = country.ActiveTowns;
        for (int i = 0; i < towns.Count; i++) towns[i].ExposeToFire(this, centre, reach);
    }

    private void FollowFlames(float seconds)
    {
        untilFront -= seconds;
        if (untilFront > 0) return;
        untilFront = .5f;
        fronts.Clear();
        foreach (ref readonly FireSpot spot in Burning)
        {
            Vector3 p = spot.Position;
            Vector3 centre = new(Middle(p.X), Middle(p.Y), Middle(p.Z));
            if (fronts.Add(centre)) NearbyBuildings(centre, 3f);
        }
        static float Middle(float x) => 2 * MathF.Floor(x / 2) + 1;
    }

    internal void Expose(ChaosValleyTown town, PortePart part, Vector3 centre, float reach)
    {
        if (fire is not { } active || disposed) return;
        var grid = part.Grid;
        var at = Vector3.Transform(centre - town.Anchor - part.Corner, Quaternion.Conjugate(part.Turn)) / grid.Pitch;
        float r = reach / grid.Pitch;
        int First(float c) => Math.Max(0, (int)MathF.Floor((c - r) / Side) * Side);
        for (int z = First(at.Z); z < grid.SizeZ && z <= at.Z + r; z += Side)
        for (int y = First(at.Y); y < grid.SizeY && y <= at.Y + r; y += Side)
        for (int x = First(at.X); x < grid.SizeX && x <= at.X + r; x += Side)
        {
            Block key = new(part, x, y, z);
            if (!blocks.Add(key)) continue;
            int sx = Math.Min(grid.SizeX - x, Side), sy = Math.Min(grid.SizeY - y, Side), sz = Math.Min(grid.SizeZ - z, Side);
            uint[]? cells = null;
            for (int k = 0; k < sz; k++)
            for (int j = 0; j < sy; j++)
            for (int i = 0; i < sx; i++)
            {
                uint slot = part.SlotAt(x + i, y + j, z + k);
                if (slot == 0) continue;
                cells ??= new uint[sx * sy * sz];
                int index = i + sx * (j + sy * k);
                if (slot == ChaosStructureSlot.TimberBeam && grid.Palette == PortePaletteKind.Cottage)
                {
                    uint painted = grid.Cells[x + i + grid.SizeX * (y + j + grid.SizeY * (z + k))];
                    if (painted is not (ChaosCottageSlot.Timber or ChaosCottageSlot.TimberDark
                        or ChaosRoomSlot.Joist or ChaosCottageSlot.Ironwood)) slot = DryBoards;
                }
                cells[index] = slot;
            }
            if (cells == null) continue;
            Transform pose = key.Pose(town);
            var size = new VoxelBodyCell((uint)sx, (uint)sy, (uint)sz);
            var body = engine.VoxelBodies.Create(new VoxelBodyCreateRequest(size, grid.Pitch, pose.Translation, cells)
                { Transform = pose });
            engine.Fire.SetBodies(active, body);
            var fuel = new Fuel(town, key, body, pose);
            fuels.Add(body, fuel);
        }
    }

    // The Engine reports individual cells even when it burns several fine
    // cells together. Apply the whole batch before checking what's hanging.
    internal bool BurnBuildings(ReadOnlySpan<FireChange> changes)
    {
        foreach (ref readonly var c in changes)
        {
            if (c.Body.Value == 0 || !fuels.TryGetValue(c.Body, out var fuel)) continue;
            var b = fuel.Block;
            var part = b.Part;
            if (!fuel.Town.IsResident(part)) continue;
            int x = b.X + (int)c.BodyCell.X, y = b.Y + (int)c.BodyCell.Y, z = b.Z + (int)c.BodyCell.Z;
            int before = part.Removed.Count;
            if (c.Event == FireEvent.Charred)
            {
                if (!part.Char(x, y, z)) continue;
                fuel.Changes.Add(new(c.BodyCell, ChaosStructureSlot.CharredTimber, 0));
                TotalCharred++;
            }
            else if (c.Event is FireEvent.Burnt or FireEvent.Broke)
            {
                if (part.SlotAt(x, y, z) == 0) continue;
                part.Clear(x, y, z);
                if (c.Event == FireEvent.Broke) TotalGlassBroken++;
                else TotalBurnt++;
            }
            else continue;
            changed.TryAdd(part, (fuel.Town, before));
        }

        bool opened = false;
        foreach (var (part, cut) in changed)
        {
            cut.Town.CommitFire(part, cut.Before);
            opened |= cut.Before != part.Removed.Count;
        }
        changed.Clear();
        return opened;
    }

    // A shot, an explosion or falling masonry can remove fuel at any time.
    // Follow the same local addresses when a door swings or the origin moves.
    private void SyncBuildings(bool finished)
    {
        if (fire is not { } active) return;
        foreach (var (id, fuel) in fuels)
        {
            var b = fuel.Block;
            if (finished || !fuel.Town.IsResident(b.Part))
            {
                engine.Fire.SetBodies(new(active, default, new[] { id }));
                fuel.Body.Dispose();
                fuels.Remove(id);
                blocks.Remove(b);
                continue;
            }
            var pose = b.Pose(fuel.Town);
            if (pose != fuel.Pose)
            {
                engine.VoxelBodies.SetPose(new(fuel.Body, pose));
                fuel.Pose = pose;
            }
            var removed = b.Part.Removed;
            for (; fuel.Removed < removed.Count; fuel.Removed++)
            {
                var (x, y, z) = PortePart.Decode(removed[fuel.Removed]);
                uint i = (uint)(x - b.X), j = (uint)(y - b.Y), k = (uint)(z - b.Z);
                if (i < Side && j < Side && k < Side) fuel.Changes.Add(new(new(i, j, k), 0, 0));
            }
            if (fuel.Changes.Count == 0) continue;
            engine.VoxelBodies.Edit(new VoxelBodyEditRequest(fuel.Body, fuel.Changes.ToArray()) { Split = false });
            fuel.Changes.Clear();
        }
        if (finished) blocks.Clear();
    }
}
