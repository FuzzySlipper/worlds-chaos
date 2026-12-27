using System.Numerics;

namespace Chaos.Buildings;

/// <summary>Result of shooting a blast hole into a building: what was removed, what loses support, and what the building is still good for.</summary>
internal sealed record ChaosBlastSimulationResult(
    Vector3 CenterMetres,
    float RadiusMetres,
    int OriginalSolidCubes,
    int RemovedByBlast,
    int SupportedRemainingCubes,
    int UnsupportedCollapseCubes,
    double RoofShelterFraction,
    IReadOnlyList<string> SurvivingSpotIds,
    IReadOnlyList<string> LostSpotIds,
    byte[] PostBlastSupportedGrid,
    byte[] UnsupportedMask);

/// <summary>
/// Structural support &amp; blast hole simulator for Chaos buildings ("Built to be shot at").
/// Carves a blast cavity and runs a 6-neighbor flood-fill from foundation cubes (<c>y == 0</c>)
/// to show which cubes stay held up and which detach to fall as voxel bodies.
/// </summary>
internal static class ChaosBuildingDestruction
{
    /// <summary>Counts solid cubes that have no 6-connected path to the foundation (<c>y == 0</c>).</summary>
    internal static int CountUnsupportedCubes(ReadOnlySpan<byte> grid, int sx, int sy, int sz)
    {
        bool[] supported = FindSupportedMask(grid, sx, sy, sz, out int totalSolid, out int supportedCount);
        _ = supported;
        return totalSolid - supportedCount;
    }

    /// <summary>Simulates shooting a spherical blast hole at local metres <paramref name="centerMetres"/> with <paramref name="radiusMetres"/>.</summary>
    internal static ChaosBlastSimulationResult SimulateBlast(ChaosBuilding building, Vector3 centerMetres, float radiusMetres)
    {
        int sx = building.SizeX, sy = building.SizeY, sz = building.SizeZ;
        float cube = building.CubeSize;
        byte[] remaining = building.Grid.ToArray();

        int originalSolid = 0;
        int removed = 0;
        float rSq = radiusMetres * radiusMetres;
        int sliceStride = sx * sz;

        for (int y = 0; y < sy; y++)
        {
            float wy = (y + 0.5f) * cube;
            float dy = wy - centerMetres.Y;
            float dySq = dy * dy;
            int yOff = y * sliceStride;
            for (int z = 0; z < sz; z++)
            {
                float wz = (z + 0.5f) * cube;
                float dz = wz - centerMetres.Z;
                float dyzSq = dySq + dz * dz;
                int zOff = yOff + z * sx;
                for (int x = 0; x < sx; x++)
                {
                    int idx = zOff + x;
                    if (remaining[idx] == 0) continue;
                    originalSolid++;
                    float wx = (x + 0.5f) * cube;
                    float dx = wx - centerMetres.X;
                    if (dx * dx + dyzSq <= rSq)
                    {
                        remaining[idx] = 0;
                        removed++;
                    }
                }
            }
        }

        bool[] supported = FindSupportedMask(remaining, sx, sy, sz, out int afterBlastSolid, out int supportedCount);
        byte[] supportedGrid = new byte[remaining.Length];
        byte[] unsupportedMask = new byte[remaining.Length];
        for (int i = 0; i < remaining.Length; i++)
        {
            if (remaining[i] == 0) continue;
            if (supported[i]) supportedGrid[i] = remaining[i];
            else unsupportedMask[i] = remaining[i];
        }

        // Measure remaining roof shelter over interior rooms
        int totalRoomColumns = 0, shelteredColumns = 0;
        foreach (ChaosRoomSpec room in building.Meta.Rooms)
        {
            for (int z = Math.Max(0, room.MinZ); z < Math.Min(sz, room.MaxZ); z++)
            for (int x = Math.Max(0, room.MinX); x < Math.Min(sx, room.MaxX); x++)
            {
                totalRoomColumns++;
                bool hasRoof = false;
                for (int y = Math.Max(0, room.MaxY - 1); y < sy; y++)
                {
                    if (supportedGrid[(y * sz + z) * sx + x] != 0)
                    {
                        hasRoof = true;
                        break;
                    }
                }
                if (hasRoof) shelteredColumns++;
            }
        }
        double shelter = totalRoomColumns > 0 ? (double)shelteredColumns / totalRoomColumns : 1.0;

        // Re-evaluate spots: does each spot still have floor support (and overhead shelter for sleep)?
        List<string> survivingSpots = [];
        List<string> lostSpots = [];
        foreach (ChaosSpotSpec spot in building.Meta.Spots)
        {
            bool intact = true;
            if (spot.Indoor)
            {
                if (spot.Y > 0 && (!building.InBounds(spot.X, spot.Y - 1, spot.Z)
                    || supportedGrid[((spot.Y - 1) * sz + spot.Z) * sx + spot.X] == 0))
                {
                    intact = false;
                }
                if (intact && string.Equals(spot.GoodFor, "sleep", StringComparison.OrdinalIgnoreCase))
                {
                    // Sleeping spots require an intact roof overhead (per docs/towns.md!)
                    bool covered = false;
                    for (int y = spot.Y + 2; y < sy; y++)
                    {
                        if (supportedGrid[(y * sz + spot.Z) * sx + spot.X] != 0)
                        {
                            covered = true;
                            break;
                        }
                    }
                    if (!covered) intact = false;
                }
            }
            if (intact) survivingSpots.Add(spot.Id);
            else lostSpots.Add(spot.Id);
        }

        return new ChaosBlastSimulationResult(
            centerMetres,
            radiusMetres,
            originalSolid,
            removed,
            supportedCount,
            afterBlastSolid - supportedCount,
            shelter,
            survivingSpots,
            lostSpots,
            supportedGrid,
            unsupportedMask);
    }

    private static bool[] FindSupportedMask(ReadOnlySpan<byte> grid, int sx, int sy, int sz, out int totalSolid, out int supportedCount)
    {
        int total = sx * sy * sz;
        int sliceStride = sx * sz;
        bool[] supported = new bool[total];
        int[] queue = new int[total];
        int head = 0, tail = 0;

        totalSolid = 0;
        for (int i = 0; i < total; i++)
            if (grid[i] != 0) totalSolid++;

        // Seed all solid cubes at foundation layer y == 0
        for (int z = 0; z < sz; z++)
        {
            int zOff = z * sx;
            for (int x = 0; x < sx; x++)
            {
                int idx = zOff + x;
                if (grid[idx] != 0)
                {
                    supported[idx] = true;
                    queue[tail++] = idx;
                }
            }
        }

        while (head < tail)
        {
            int idx = queue[head++];
            int y = idx / sliceStride;
            int rem = idx - y * sliceStride;
            int z = rem / sx;
            int x = rem - z * sx;

            if (x > 0) TryVisit(grid, supported, queue, ref tail, idx - 1);
            if (x + 1 < sx) TryVisit(grid, supported, queue, ref tail, idx + 1);
            if (z > 0) TryVisit(grid, supported, queue, ref tail, idx - sx);
            if (z + 1 < sz) TryVisit(grid, supported, queue, ref tail, idx + sx);
            if (y > 0) TryVisit(grid, supported, queue, ref tail, idx - sliceStride);
            if (y + 1 < sy) TryVisit(grid, supported, queue, ref tail, idx + sliceStride);
        }

        supportedCount = tail;
        return supported;

        static void TryVisit(ReadOnlySpan<byte> g, bool[] sup, int[] q, ref int t, int nIdx)
        {
            if (sup[nIdx] || g[nIdx] == 0) return;
            sup[nIdx] = true;
            q[t++] = nIdx;
        }
    }
}
