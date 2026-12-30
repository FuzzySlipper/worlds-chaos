using System.Numerics;
using System.Runtime.InteropServices;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

internal enum ShotMaterial { Wood, Plaster, Glass, Masonry, Iron, Earth, Water }

internal readonly record struct Breach(uint Slot, ShotMaterial Material, int Removed, float ExitDistance, float Remaining);

/// <summary>Read the actual cells in the colliding ring. Each wall costs
/// the length of the path in its material. The width of the hole is a
/// separate art decision and never buys extra penetration.</summary>
internal sealed class ShotDamage(IVoxelService voxels)
{
    private const float Pitch = ChaosVoxelPitch.Medium;
    private const float PastFace = .0005f;
    private readonly List<(int X, int Y, int Z, ushort Slot)> edits = [];
    private readonly HashSet<VoxelAddress> cleared = [];

    internal static ShotMaterial Material(uint slot) => slot switch
    {
        ChaosStructureSlot.TimberBeam or ChaosStructureSlot.TimberDark or ChaosStructureSlot.CharredTimber or ChaosStructureSlot.DoorOak
            or ChaosStructureSlot.PlankFloor or ChaosStructureSlot.WoodCrate or ChaosStructureSlot.ShutterSage
            or ChaosStructureSlot.ShutterBurgundy or ChaosStructureSlot.ShutterOchre or ChaosStructureSlot.ThatchRoof
            or >= ChaosTreeSlot.OakBark and <= ChaosTreeSlot.PineNeedleLight => ShotMaterial.Wood,
        ChaosStructureSlot.PlasterWall or ChaosStructureSlot.PlasterCream or ChaosStructureSlot.PlasterWeathered => ShotMaterial.Plaster,
        ChaosStructureSlot.WindowGlass or (uint)ChaosTerrainMaterial.Ice => ShotMaterial.Glass,
        ChaosStructureSlot.IronTrim or ChaosStructureSlot.WindowLead => ShotMaterial.Iron,
        (uint)ChaosTerrainMaterial.Water => ShotMaterial.Water,
        >= (uint)ChaosTerrainMaterial.Grass and <= (uint)ChaosTerrainMaterial.RoadDirt => ShotMaterial.Earth,
        _ => ShotMaterial.Masonry
    };

    internal Breach Drill(ChaosVoxelCountry country, in SpatialHit wall, Vector3 way, float power, float reach)
    {
        VoxelAddress cell = new(wall.VoxelX, wall.VoxelY, wall.VoxelZ);
        Vector3 entry = wall.Point - country.LocalFromWorld(cell.X * Pitch, cell.Y * Pitch, cell.Z * Pitch);
        return Drill(country.CollisionSession, null, cell, entry, way, wall.Normal, power, reach);
    }

    internal Breach Drill(SpatialSession session, PortePart part, Vector3 anchor, in SpatialHit wall,
        Vector3 way, float power, float reach)
    {
        // A door's saved cell addresses stay in the leaf even when it swings.
        Quaternion inverse = Quaternion.Conjugate(part.Turn);
        Vector3 point = Vector3.Transform(wall.Point - anchor - part.Corner, inverse);
        Vector3 direction = Vector3.Normalize(Vector3.Transform(way, inverse));
        Vector3 normal = Vector3.Transform(wall.Normal, inverse);
        float pitch = part.Grid.Pitch;
        Vector3 inside = (point + direction * PastFace) / pitch;
        VoxelAddress cell = new((int)MathF.Floor(inside.X), (int)MathF.Floor(inside.Y), (int)MathF.Floor(inside.Z));
        Vector3 entry = point - new Vector3(cell.X, cell.Y, cell.Z) * pitch;
        return Drill(session, part, cell, entry, direction, normal, power, reach);
    }

    // Walk from an Engine contact to the next air cell. Costs are measured
    // per 12.5 cm even on a building cut from finer cubes.
    private Breach Drill(SpatialSession session, PortePart? part, VoxelAddress cell, Vector3 entry, Vector3 way,
        Vector3 normal, float power, float reach)
    {
        float pitch = part?.Grid.Pitch ?? Pitch;
        uint first = Read(session, part, cell);
        if (first == 0) return default;
        var material = Material(first);
        int before = part?.Removed.Count ?? edits.Count;
        float distance = 0;
        float left = power;
        int face = Axis(normal.LengthSquared() > .5f ? normal : way);
        bool through = false;
        var last = cell;
        var start = cell;
        Vector3 next = new(Boundary(entry.X, way.X), Boundary(entry.Y, way.Y), Boundary(entry.Z, way.Z));
        Vector3 interval = new(Interval(way.X), Interval(way.Y), Interval(way.Z));

        // Spall after measuring. An oblique bore can run through one of
        // the neighbouring cells that will splinter away.
        for (int layer = 0; layer < 64; layer++)
        {
            uint slot = layer == 0 ? first : Read(session, part, cell);
            // The terrain reports material boundaries. A town shell has
            // no internal faces, so keep testing every layer until air.
            if (slot == 0 || part is null && Material(slot) != material)
            {
                through = distance + PastFace < reach;
                break;
            }
            var kind = Material(slot);
            float exit = MathF.Min(next.X, MathF.Min(next.Y, next.Z));
            if (kind == ShotMaterial.Water) break;
            if (kind is ShotMaterial.Masonry or ShotMaterial.Iron)
            {
                if (left >= .5f) Clear(part, cell);
                break;
            }

            last = cell;
            Clear(part, cell);
            if (kind == ShotMaterial.Earth || exit + PastFace >= reach) break;
            float resistance = kind == ShotMaterial.Glass ? .38f : ChaosVoxelPalette.Strength(slot);
            left -= Math.Max(.12f * pitch, exit - distance) / Pitch * resistance;
            if (left <= .01f) break;
            distance = exit;
            // A corner crossing advances every tied axis.
            if (next.X <= exit + .00001f) { cell = cell with { X = cell.X + Math.Sign(way.X) }; next.X += interval.X; }
            if (next.Y <= exit + .00001f) { cell = cell with { Y = cell.Y + Math.Sign(way.Y) }; next.Y += interval.Y; }
            if (next.Z <= exit + .00001f) { cell = cell with { Z = cell.Z + Math.Sign(way.Z) }; next.Z += interval.Z; }
        }
        if (material is ShotMaterial.Wood or ShotMaterial.Plaster or ShotMaterial.Glass or ShotMaterial.Earth)
        {
            Spall(session, part, start, face, material, power);
            if (through && last != start) Spall(session, part, last, face, material, left);
        }
        int removed = part?.FinishCut(before) ?? edits.Count - before;
        return new(first, material, removed, through ? distance + PastFace : 0, through ? left : 0);

        float Boundary(float at, float velocity) => MathF.Abs(velocity) < 1e-7f
            ? float.PositiveInfinity : MathF.Max(0, ((velocity > 0 ? pitch : 0) - at) / velocity);
        float Interval(float velocity) => MathF.Abs(velocity) < 1e-7f
            ? float.PositiveInfinity : pitch / MathF.Abs(velocity);
    }

    private uint Read(SpatialSession session, PortePart? part, VoxelAddress cell)
    {
        if (part != null) return part.SlotAt((int)cell.X, (int)cell.Y, (int)cell.Z);
        var voxel = voxels.Read(new(session, cell));
        return voxel.Present ? voxel.MaterialSlot : 0;
    }

    private static int Axis(Vector3 direction)
    {
        Vector3 v = Vector3.Abs(direction);
        return v.X >= v.Y && v.X >= v.Z ? 0 : v.Y > v.Z ? 1 : 2;
    }

    private void Spall(SpatialSession session, PortePart? part, VoxelAddress centre, int axis, ShotMaterial kind, float power)
    {
        // A fist-sized entry, a jagged ring of missing boards or plaster,
        // and a narrow bore through the remaining thickness.
        float scale = Pitch / (part?.Grid.Pitch ?? Pitch);
        float squared = scale * scale * (kind == ShotMaterial.Glass ? 5 : power >= 5 && kind != ShotMaterial.Earth ? 2 : 1);
        int radius = (int)MathF.Sqrt(squared);
        for (int u = -radius; u <= radius; u++)
        for (int v = -radius; v <= radius; v++)
        {
            int r = u * u + v * v;
            if (r == 0 || r > squared) continue;
            var neighbour = new VoxelAddress(centre.X + (axis == 0 ? 0 : u),
                centre.Y + (axis == 0 ? u : axis == 1 ? 0 : v), centre.Z + (axis == 2 ? 0 : v));
            uint side = Read(session, part, neighbour);
            if (side != 0 && Material(side) == kind && power >= ChaosVoxelPalette.Strength(side))
                Clear(part, neighbour);
        }
    }

    private void Clear(PortePart? part, VoxelAddress cell)
    {
        if (part != null) part.Clear((int)cell.X, (int)cell.Y, (int)cell.Z);
        else if (cleared.Add(cell)) edits.Add(((int)cell.X, (int)cell.Y, (int)cell.Z, 0));
    }

    // Commit all contacts from this step together, outside the Worlds queries.
    internal bool Apply(ChaosVoxelCountry country)
    {
        if (edits.Count == 0) return false;
        bool hasTaken = country.TakeOut(CollectionsMarshal.AsSpan(edits)) > 0;
        edits.Clear();
        cleared.Clear();
        return hasTaken;
    }
}
