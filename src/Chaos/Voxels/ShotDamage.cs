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
        ChaosStructureSlot.TimberBeam or ChaosStructureSlot.TimberDark or ChaosStructureSlot.DoorOak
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
        var session = country.CollisionSession;
        VoxelAddress cell = new(wall.VoxelX, wall.VoxelY, wall.VoxelZ);
        var first = voxels.Read(new(session, cell));
        if (!first.Present) return default;
        var material = Material(first.MaterialSlot);
        int before = edits.Count;
        float distance = 0;
        float left = power;
        int face = Axis(wall.Normal.LengthSquared() > .5f ? wall.Normal : way);
        bool through = false;
        var last = cell;
        // Work in the small local frame at the entry point. World coordinates
        // are only used for addressing cells, including at an origin rebase.
        Vector3 entry = wall.Point - country.LocalFromWorld(cell.X * Pitch, cell.Y * Pitch, cell.Z * Pitch);
        Vector3 next = new(Boundary(entry.X, way.X), Boundary(entry.Y, way.Y), Boundary(entry.Z, way.Z));
        Vector3 interval = new(Interval(way.X), Interval(way.Y), Interval(way.Z));

        // A ray can skim a corner. Advance all tied axes at once so a cell
        // touched only at an edge never absorbs an entire layer of force.
        for (int layer = 0; layer < 64; layer++)
        {
            var voxel = layer == 0 ? first : voxels.Read(new(session, cell));
            if (!voxel.Present || voxel.MaterialSlot == 0)
            {
                through = distance + PastFace < reach;
                break;
            }
            var kind = Material(voxel.MaterialSlot);
            if (kind != material)
            {
                // Let the next material make its own impact decision.
                through = distance + PastFace < reach;
                break;
            }
            float exit = MathF.Min(next.X, MathF.Min(next.Y, next.Z));
            if (kind == ShotMaterial.Water) break;
            if (kind is ShotMaterial.Masonry or ShotMaterial.Iron)
            {
                // An ordinary ball takes a chip, but cannot drive through
                // masonry, even if it knocked out the final stone.
                if (left >= .5f) Clear(cell);
                break;
            }

            last = cell;
            Clear(cell);
            if (layer == 0 || kind == ShotMaterial.Glass)
                Spall(session, cell, face, kind, left);
            if (kind == ShotMaterial.Earth || exit + PastFace >= reach) break;
            float resistance = kind == ShotMaterial.Glass ? .38f : ChaosVoxelPalette.Strength(voxel.MaterialSlot);
            left -= Math.Max(.12f, (exit - distance) / Pitch) * resistance;
            if (left <= .01f) break;
            distance = exit;
            if (next.X <= exit + .00001f) { cell = cell with { X = cell.X + Math.Sign(way.X) }; next.X += interval.X; }
            if (next.Y <= exit + .00001f) { cell = cell with { Y = cell.Y + Math.Sign(way.Y) }; next.Y += interval.Y; }
            if (next.Z <= exit + .00001f) { cell = cell with { Z = cell.Z + Math.Sign(way.Z) }; next.Z += interval.Z; }
        }
        if (through && last != first.Address && material is ShotMaterial.Wood or ShotMaterial.Plaster)
            Spall(session, last, face, material, left);
        return new(first.MaterialSlot, material, edits.Count - before, through ? distance + PastFace : 0, through ? left : 0);
    }

    private static float Boundary(float at, float velocity) => MathF.Abs(velocity) < 1e-7f
        ? float.PositiveInfinity : MathF.Max(0, ((velocity > 0 ? Pitch : 0) - at) / velocity);
    private static float Interval(float velocity) => MathF.Abs(velocity) < 1e-7f
        ? float.PositiveInfinity : Pitch / MathF.Abs(velocity);

    private static int Axis(Vector3 direction)
    {
        Vector3 v = Vector3.Abs(direction);
        return v.X >= v.Y && v.X >= v.Z ? 0 : v.Y > v.Z ? 1 : 2;
    }

    private void Spall(SpatialSession session, VoxelAddress centre, int axis, ShotMaterial kind, float power)
    {
        // A fist-sized entry, a jagged ring of missing boards or plaster,
        // and a narrow bore through the remaining thickness.
        int radius = kind == ShotMaterial.Glass ? 2 : 1;
        int squared = kind == ShotMaterial.Glass ? 5 : power >= 5 && kind != ShotMaterial.Earth ? 2 : 1;
        for (int u = -radius; u <= radius; u++)
        for (int v = -radius; v <= radius; v++)
        {
            int r = u * u + v * v;
            if (r == 0 || r > squared) continue;
            var neighbour = new VoxelAddress(centre.X + (axis == 0 ? 0 : u),
                centre.Y + (axis == 0 ? u : axis == 1 ? 0 : v), centre.Z + (axis == 2 ? 0 : v));
            var side = voxels.Read(new(session, neighbour));
            if (side.Present && Material(side.MaterialSlot) == kind && power >= ChaosVoxelPalette.Strength(side.MaterialSlot))
                Clear(neighbour);
        }
    }

    private void Clear(VoxelAddress cell)
    {
        if (cleared.Add(cell)) edits.Add(((int)cell.X, (int)cell.Y, (int)cell.Z, 0));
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
