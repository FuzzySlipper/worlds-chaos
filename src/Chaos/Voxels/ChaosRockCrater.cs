using Chaos.Land;

namespace Chaos.Voxels;

/// <summary>The cubes around a blast into broken rock, so that it takes what is really there and leaves nothing hanging in the air.</summary>
internal sealed class ChaosRockCrater
{
    private const int Rim = 6;
    private readonly int west, low, north, side;
    private readonly uint[] cells;

    internal ChaosRockCrater(ChaosVoxelRing near, int x, int y, int z, int reach)
    {
        side = 2 * (reach + Rim) + 1;
        (west, low, north) = (x - reach - Rim, y - reach - Rim, z - reach - Rim);
        cells = new uint[side * side * side];
        for (int cz = north >> 5; cz <= north + side - 1 >> 5; cz++)
        for (int cx = west >> 5; cx <= west + side - 1 >> 5; cx++)
        for (int cy = low >> 5; cy <= low + side - 1 >> 5; cy++)
        {
            uint[] chunk = near.CubesOf(cx, cy, cz);
            for (int i = 0; i < chunk.Length; i++)
            {
                int ix = (cx << 5) + (i & 31) - west, iy = (cy << 5) + (i >> 5 & 31) - low, iz = (cz << 5) + (i >> 10) - north;
                if ((uint)ix < side && (uint)iy < side && (uint)iz < side) cells[(iz * side + iy) * side + ix] = chunk[i];
            }
        }
    }

    internal static bool IsRock(uint slot) =>
        slot is >= (uint)ChaosTerrainMaterial.Shale and <= (uint)ChaosTerrainMaterial.Granite or >= ChaosRockSlot.Dark and <= ChaosRockSlot.Moss;

    internal uint At(int x, int y, int z) => cells[((z - north) * side + y - low) * side + x - west];
    internal void Clear(int x, int y, int z) => cells[((z - north) * side + y - low) * side + x - west] = 0;

    /// <summary>What no longer hangs together with the rock around the crater.</summary>
    internal List<(int X, int Y, int Z)> Hanging()
    {
        bool[] held = new bool[cells.Length];
        Queue<int> next = new();
        for (int i = 0; i < cells.Length; i++)
        {
            int x = i % side, y = i / side % side, z = i / side / side;
            if (x == 0 || y == 0 || z == 0 || x == side - 1 || y == side - 1 || z == side - 1) Hold(i);
        }
        while (next.TryDequeue(out int i))
        {
            int x = i % side, y = i / side % side, z = i / side / side;
            if (x > 0) Hold(i - 1);
            if (x < side - 1) Hold(i + 1);
            if (y > 0) Hold(i - side);
            if (y < side - 1) Hold(i + side);
            if (z > 0) Hold(i - side * side);
            if (z < side - 1) Hold(i + side * side);
        }
        List<(int, int, int)> hanging = [];
        for (int i = 0; i < cells.Length; i++)
            if (IsRock(cells[i]) && !held[i]) hanging.Add((west + i % side, low + i / side % side, north + i / side / side));
        return hanging;

        void Hold(int i)
        {
            if (cells[i] == 0 || held[i]) return;
            held[i] = true;
            next.Enqueue(i);
        }
    }
}
