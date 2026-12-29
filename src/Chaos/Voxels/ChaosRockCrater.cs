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
