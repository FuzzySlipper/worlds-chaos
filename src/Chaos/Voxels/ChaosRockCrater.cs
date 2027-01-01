using System.Buffers;
using Chaos.Land;
using Chaos.Saving;

namespace Chaos.Voxels;

/// <summary>
/// What is taken out of the ground, and what no longer has a hold once it is gone, so that nothing is left hanging in the air.
/// <paramref name="slotOf"/> gives the material of a cube as it is now, <paramref name="floorOf"/> the lowest cube of a column.
/// </summary>
internal sealed class ChaosRockCrater(Func<int, int, int, uint> slotOf, Func<int, int, int> floorOf)
{
    // Only a stop for what never comes to a floor: some 200 cubic metres are taken for the ground itself.
    private const int Most = 100_000;

    private readonly HashSet<(int X, int Y, int Z)> cleared = [];

    internal uint At(int x, int y, int z) => cleared.Contains((x, y, z)) ? 0 : slotOf(x, y, z);

    internal void Clear(int x, int y, int z) => cleared.Add((x, y, z));

    /// <summary>The ground beside the cleared cubes that no way of cubes joins to the floor of the land any more.</summary>
    internal List<(int X, int Y, int Z)> Hanging() => Unsupported(cleared,
        (x, y, z) => At(x, y, z) is not (0 or (uint)ChaosTerrainMaterial.Water),
        (x, y, z) => y <= floorOf(x, z), (x, y, z) => IsGround(At(x, y, z)));

    // Search only components touching this cut. A house is held at the
    // foundation and a door at its hinge. Ground has its own floor and
    // only the natural surfaces are allowed to fall away.
    internal static List<(int X, int Y, int Z)> Unsupported(
        IEnumerable<(int X, int Y, int Z)> removed, Func<int, int, int, bool> solid,
        Func<int, int, int, bool> anchored, Func<int, int, int, bool>? canFall = null)
    {
        List<(int X, int Y, int Z)> hanging = [], lump = [];
        HashSet<(int X, int Y, int Z)> seen = [], held = [];
        Stack<(int X, int Y, int Z)> next = new();
        foreach ((int x, int y, int z) in removed)
        {
            From(x - 1, y, z);
            From(x + 1, y, z);
            From(x, y - 1, z);
            From(x, y + 1, z);
            From(x, y, z - 1);
            From(x, y, z + 1);
        }
        return hanging;

        void From(int x, int y, int z)
        {
            next.Clear();
            lump.Clear();
            bool isHeld = false;
            Join(x, y, z);
            while (!isHeld && next.TryPop(out (int X, int Y, int Z) cube))
            {
                (int cx, int cy, int cz) = cube;
                if (anchored(cx, cy, cz) || lump.Count > Most)
                {
                    isHeld = true;
                    break;
                }
                Join(cx, cy + 1, cz);
                Join(cx - 1, cy, cz);
                Join(cx + 1, cy, cz);
                Join(cx, cy, cz - 1);
                Join(cx, cy, cz + 1);
                // Last, so that it is looked at first: straight down is the shortest way to the floor.
                Join(cx, cy - 1, cz);
            }
            if (isHeld) held.UnionWith(lump);
            else
                foreach ((int X, int Y, int Z) cube in lump)
                    if (canFall == null || canFall(cube.X, cube.Y, cube.Z)) hanging.Add(cube);

            void Join(int x, int y, int z)
            {
                if (!seen.Add((x, y, z)))
                {
                    isHeld |= held.Contains((x, y, z));
                    return;
                }
                if (!solid(x, y, z)) return;
                lump.Add((x, y, z));
                next.Push((x, y, z));
            }
        }
    }

    /// <summary>
    /// Flat-array equivalent of <see cref="Unsupported"/> for a bounded part grid (<paramref name="cells"/> indexed by
    /// <c>x + sx * (y + sy * z)</c>): avoids per-cube <see cref="HashSet{T}"/> hashing, tuple allocations, and delegate calls.
    /// Writes packed <c>x | (y &lt;&lt; 8) | (z &lt;&lt; 16)</c> addresses of unsupported cubes into <paramref name="into"/>.
    /// </summary>
    internal static void UnsupportedInGrid(
        uint[] cells,
        int sx,
        int sy,
        int sz,
        ReadOnlySpan<int> removedPacked,
        bool anchorAtZeroX,
        List<int> into)
    {
        int total = sx * sy * sz;
        if (total <= 0 || removedPacked.IsEmpty) return;

        int syz = sx * sy;
        // 0 = unseen, 1 = seen (not yet known held), 2 = held.
        byte[] state = ArrayPool<byte>.Shared.Rent(total);
        Array.Clear(state, 0, total);
        List<int> lump = [];
        List<int> stack = [];
        try
        {
            for (int r = 0; r < removedPacked.Length; r++)
            {
                int addr = removedPacked[r];
                int rx = addr & 255;
                int ry = (addr >> 8) & 255;
                int rz = addr >> 16;
                if (rx > 0) From(rx - 1, ry, rz);
                if (rx + 1 < sx) From(rx + 1, ry, rz);
                if (ry > 0) From(rx, ry - 1, rz);
                if (ry + 1 < sy) From(rx, ry + 1, rz);
                if (rz > 0) From(rx, ry, rz - 1);
                if (rz + 1 < sz) From(rx, ry, rz + 1);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(state);
        }

        void From(int startX, int startY, int startZ)
        {
            int startIdx = startX + sx * startY + syz * startZ;
            if (state[startIdx] != 0 || cells[startIdx] == 0)
            {
                if (state[startIdx] == 0) state[startIdx] = 1;
                return;
            }

            stack.Clear();
            lump.Clear();
            bool isHeld = false;
            state[startIdx] = 1;
            lump.Add(startIdx);
            stack.Add(startIdx);

            while (!isHeld && stack.Count > 0)
            {
                int last = stack.Count - 1;
                int idx = stack[last];
                stack.RemoveAt(last);

                int cz = idx / syz;
                int rem = idx - cz * syz;
                int cy = rem / sx;
                int cx = rem - cy * sx;

                if ((anchorAtZeroX ? cx == 0 : cy == 0) || lump.Count > Most)
                {
                    isHeld = true;
                    break;
                }

                // Push order matches Unsupported (+y, -x, +x, -z, +z, -y) so -y pops first toward the foundation.
                if (cy + 1 < sy) Join(idx + sx);
                if (cx > 0) Join(idx - 1);
                if (cx + 1 < sx) Join(idx + 1);
                if (cz > 0) Join(idx - syz);
                if (cz + 1 < sz) Join(idx + syz);
                if (cy > 0) Join(idx - sx);
            }

            if (isHeld)
            {
                for (int i = 0; i < lump.Count; i++)
                    state[lump[i]] = 2;
            }
            else
            {
                for (int i = 0; i < lump.Count; i++)
                {
                    int idx = lump[i];
                    int cz = idx / syz;
                    int rem = idx - cz * syz;
                    int cy = rem / sx;
                    int cx = rem - cy * sx;
                    into.Add(cx | (cy << 8) | (cz << 16));
                }
            }

            void Join(int nIdx)
            {
                byte st = state[nIdx];
                if (st != 0)
                {
                    if (st == 2) isHeld = true;
                    return;
                }
                state[nIdx] = 1;
                if (cells[nIdx] == 0) return;
                lump.Add(nIdx);
                stack.Add(nIdx);
            }
        }
    }

    private static bool IsGround(uint slot) =>
        slot is >= (uint)ChaosTerrainMaterial.Grass and <= (uint)ChaosTerrainMaterial.Granite or >= ChaosRockSlot.Dark and <= ChaosRockSlot.Moss;

    /// <summary>
    /// Craters from before the rock had its shape were cut out of other ground, and may have left some of the new rock in the air. Takes that away too.
    /// </summary>
    internal static void SettleOld(ChaosLand land)
    {
        ChaosVoxelRing.ChaosChunkSampler sampler = new(land, ChaosVoxelCountry.NearSpec, 32 * ChaosVoxelPitch.Medium);
        ChaosRockCrater crater = new(sampler.SlotsAsMade(), sampler.FloorAt);
        foreach (ChunkEditsSave piece in land.ExportChunkEdits())
            for (int i = 0; i < piece.Packed.Length; i += 4)
            {
                int cube = piece.Packed[i] | piece.Packed[i + 1] << 8;
                if (piece.Packed[i + 2] == 0 && piece.Packed[i + 3] == 0) crater.Clear(piece.X * 32 + (cube & 31), piece.Y * 32 + (cube >> 5 & 31), piece.Z * 32 + (cube >> 10 & 31));
            }
        land.SetVoxelEdits([.. crater.Hanging().Select(cube => (cube.X, cube.Y, cube.Z, (ushort)0))]);
    }
}
