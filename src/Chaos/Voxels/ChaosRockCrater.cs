using Chaos.Land;
using Chaos.Saving;

namespace Chaos.Voxels;

/// <summary>
/// The cubes around what is taken out of the ground, so that a blast takes what is really there and nothing is left hanging in the air.
/// <paramref name="cubesOf"/> gives the cubes of one piece as they are now, as an array that may be written to.
/// </summary>
internal sealed class ChaosRockCrater(Func<int, int, int, uint[]> cubesOf)
{
    // What hangs together with so many cubes, some 60 cubic metres, is taken for the ground itself.
    private const int Most = 30_000;

    private readonly Dictionary<(int X, int Y, int Z), uint[]> pieces = [];
    private readonly List<(int X, int Y, int Z)> cleared = [];

    internal uint At(int x, int y, int z) => PieceOf(x, y, z)[Within(x, y, z)];

    internal void Clear(int x, int y, int z)
    {
        PieceOf(x, y, z)[Within(x, y, z)] = 0;
        cleared.Add((x, y, z));
    }

    /// <summary>The ground beside the cleared cubes that no longer hangs together with the rest of it.</summary>
    internal List<(int X, int Y, int Z)> Hanging()
    {
        List<(int X, int Y, int Z)> hanging = [], lump = [];
        HashSet<(int X, int Y, int Z)> seen = [], held = [];
        bool touchesHeld = false;
        foreach ((int x, int y, int z) in cleared)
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
            lump.Clear();
            if (!Joins(x, y, z)) return;
            touchesHeld = false;
            for (int at = 0; at < lump.Count && !touchesHeld; at++)
            {
                (int lx, int ly, int lz) = lump[at];
                Joins(lx - 1, ly, lz);
                Joins(lx + 1, ly, lz);
                Joins(lx, ly - 1, lz);
                Joins(lx, ly + 1, lz);
                Joins(lx, ly, lz - 1);
                Joins(lx, ly, lz + 1);
                touchesHeld |= lump.Count > Most;
            }
            if (touchesHeld)
            {
                held.UnionWith(lump);
                return;
            }
            foreach ((int X, int Y, int Z) cube in lump)
                if (IsGround(At(cube.X, cube.Y, cube.Z))) hanging.Add(cube);
        }

        bool Joins(int x, int y, int z)
        {
            if (At(x, y, z) is 0 or (uint)ChaosTerrainMaterial.Water) return false;
            if (seen.Add((x, y, z)))
            {
                lump.Add((x, y, z));
                return true;
            }
            touchesHeld |= held.Contains((x, y, z));
            return false;
        }
    }

    private static bool IsGround(uint slot) =>
        slot is >= (uint)ChaosTerrainMaterial.Grass and <= (uint)ChaosTerrainMaterial.Granite or >= ChaosRockSlot.Dark and <= ChaosRockSlot.Moss;

    private uint[] PieceOf(int x, int y, int z)
    {
        (int, int, int) key = (x >> 5, y >> 5, z >> 5);
        if (!pieces.TryGetValue(key, out uint[]? cubes)) pieces[key] = cubes = cubesOf(key.Item1, key.Item2, key.Item3);
        return cubes;
    }

    private static int Within(int x, int y, int z) => ((z & 31) << 5 | y & 31) << 5 | x & 31;

    /// <summary>
    /// Craters from before the rock had its shape were cut out of other ground, and may have left some of the new rock in the air. Takes that away too.
    /// </summary>
    internal static void SettleOld(ChaosLand land)
    {
        ChaosVoxelRing.ChaosChunkSampler sampler = new(land, ChaosVoxelCountry.NearSpec, 32 * ChaosVoxelPitch.Medium);
        ChaosRockCrater crater = new((x, y, z) => sampler.SampleRawChunk(x, y, z));
        foreach (ChunkEditsSave piece in land.ExportChunkEdits())
            for (int i = 0; i < piece.Packed.Length; i += 4)
            {
                int cube = piece.Packed[i] | piece.Packed[i + 1] << 8;
                if (piece.Packed[i + 2] == 0 && piece.Packed[i + 3] == 0) crater.Clear(piece.X * 32 + (cube & 31), piece.Y * 32 + (cube >> 5 & 31), piece.Z * 32 + (cube >> 10 & 31));
            }
        land.SetVoxelEdits([.. crater.Hanging().Select(cube => (cube.X, cube.Y, cube.Z, (ushort)0))]);
    }
}
