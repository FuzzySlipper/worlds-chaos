using System.Diagnostics;
using Chaos.Land;
using Chaos.Voxels;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>Checks and measurements of the trial with bare rock (rusty-worlds #13021).</summary>
public sealed class RockTrialTests(ITestOutputHelper output)
{
    private const int Edge = 32;
    private const double Metres = Edge * ChaosVoxelPitch.Medium;

    private static ChaosLand Make(ChaosRockWay way, ulong seed)
    {
        ChaosRock.Next = way;
        try { return ChaosLand.Generate(seed); }
        finally { ChaosRock.Next = ChaosRockWay.Today; }
    }

    private static ChaosVoxelRing.ChaosChunkSampler Sampler(ChaosLand land) => new(land, ChaosVoxelCountry.NearSpec, Metres);

    /// <summary>Pieces of land with rock in them, spread over the whole country.</summary>
    private static List<(int X, int Z)> RockyPieces(ChaosLand land, int most, int edge = 1)
    {
        List<(int, int)> found = [];
        Random random = new(5);
        for (int tries = 0; tries < 400_000 && found.Count < most; tries++)
        {
            double x = (random.NextDouble() - .5) * 7000, z = (random.NextDouble() - .5) * 7000;
            ChaosColumn column = land.ColumnAt(x, z);
            if (column.IsDryLand && !column.IsOnRoad && column.TopMaterial is >= ChaosTerrainMaterial.Shale and <= ChaosTerrainMaterial.Granite)
                found.Add(((int)Math.Floor(x / Metres / edge) * edge, (int)Math.Floor(z / Metres / edge) * edge));
        }
        return found;
    }

    /// <summary>A block of pieces as it comes out of the sampler, with x fastest, then y, then z.</summary>
    private static uint[] Cells(ChaosVoxelRing.ChaosChunkSampler sampler, int colX, int colZ, int wide, int lowY, int highY)
    {
        int side = wide * Edge, tall = (highY - lowY + 1) * Edge;
        uint[] cells = new uint[side * side * tall];
        for (int cz = 0; cz < wide; cz++)
        for (int cx = 0; cx < wide; cx++)
        for (int cy = lowY; cy <= highY; cy++)
        {
            uint[] chunk = sampler.SampleRawChunk(colX + cx, cy, colZ + cz);
            for (int z = 0; z < Edge; z++)
            for (int y = 0; y < Edge; y++)
                chunk.AsSpan((z * Edge + y) * Edge, Edge).CopyTo(cells.AsSpan(((cz * Edge + z) * tall + (cy - lowY) * Edge + y) * side + cx * Edge));
        }
        return cells;
    }

    private static (int Low, int High) Reach(ChaosVoxelRing.ChaosChunkSampler sampler, int colX, int colZ, int wide)
    {
        int low = int.MaxValue, high = int.MinValue;
        for (int z = 0; z < wide; z++)
        for (int x = 0; x < wide; x++)
        {
            var extent = sampler.Extent(colX + x, colZ + z);
            low = Math.Min(low, (int)extent.Lowest);
            high = Math.Max(high, (int)extent.Highest);
        }
        return (low, high);
    }

    [Fact]
    public void Broken_rock_has_nothing_hanging_in_the_air_and_no_gap_between_two_pieces()
    {
        ChaosLand land = Make(ChaosRockWay.Cubes, 7);
        ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(land);
        long hanging = 0, rock = 0, dark = 0, moss = 0;
        foreach ((int px, int pz) in RockyPieces(land, 90, 3))
        {
            (int low, int high) = Reach(sampler, px, pz, 3);
            uint[] cells = Cells(sampler, px, pz, 3, low, high);
            int side = 3 * Edge, tall = (high - low + 1) * Edge;
            bool[] held = new bool[cells.Length];
            Queue<int> next = new();
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                // Whatever is connected to the lowest solid cube of any column is held by the ground.
                for (int y = 0; y < tall; y++)
                {
                    int i = (z * tall + y) * side + x;
                    if (cells[i] == 0) continue;
                    if (!held[i]) { held[i] = true; next.Enqueue(i); }
                    break;
                }
            }
            while (next.TryDequeue(out int i))
            {
                int x = i % side, y = i / side % tall, z = i / side / tall;
                if (x > 0) Hold(i - 1);
                if (x < side - 1) Hold(i + 1);
                if (y > 0) Hold(i - side);
                if (y < tall - 1) Hold(i + side);
                if (z > 0) Hold(i - side * tall);
                if (z < side - 1) Hold(i + side * tall);
            }
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] is >= ChaosRockSlot.Dark and < ChaosRockSlot.Relief) dark++;
                if (cells[i] == ChaosRockSlot.Moss) moss++;
                if (cells[i] != 0) rock++;
                int x = i % side, z = i / side / tall;
                // At the rim of the block what holds a cube may lie beyond it.
                if (cells[i] != 0 && !held[i] && x is > 3 && x < side - 4 && z is > 3 && z < side - 4)
                {
                    if (hanging++ < 12) output.WriteLine($"hangs: cube {px * Edge + x} {low * Edge + i / side % tall} {pz * Edge + z}, slot {cells[i]}, in its piece {x % Edge} {z % Edge}");
                }
            }

            void Hold(int i)
            {
                if (cells[i] == 0 || held[i]) return;
                held[i] = true;
                next.Enqueue(i);
            }
        }
        output.WriteLine($"cubes {rock}, dark {dark}, moss {moss}, hanging {hanging}");
        Assert.True(dark > 0);
        Assert.Equal(0, hanging);
    }

    [Fact]
    public void How_long_a_piece_of_rock_takes()
    {
        foreach (ChaosRockWay way in new[] { ChaosRockWay.Today, ChaosRockWay.Slabs, ChaosRockWay.Cubes, ChaosRockWay.Relief })
        {
            ChaosLand land = Make(way, 7);
            List<(int X, int Z)> pieces = RockyPieces(Make(ChaosRockWay.Today, 7), 150);
            ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(land);
            double best = double.PositiveInfinity;
            int filled = 0;
            for (int round = 0; round < 5; round++)
            {
                filled = 0;
                long from = Stopwatch.GetTimestamp();
                foreach ((int x, int z) in pieces)
                {
                    var extent = sampler.Extent(x, z);
                    for (long y = extent.Lowest; y <= extent.Highest; y++, filled++) sampler.SampleRawChunk(x, y, z);
                }
                best = Math.Min(best, Stopwatch.GetElapsedTime(from).TotalMilliseconds / pieces.Count);
            }
            output.WriteLine($"{way}: {best:0.00} ms for a 4 m piece, {filled / (double)pieces.Count:0.0} chunks each");
        }
    }

    /// <summary>Finds places to stand before a broken wall, for the pictures.</summary>
    [Fact]
    public void Where_to_look()
    {
        ChaosLand land = Make(ChaosRockWay.Cubes, 7);
        ChaosRockPatch patch = new();
        List<(double Score, string Line)> found = [];
        const int pad = ChaosRockPatch.Pad, side = ChaosRockPatch.Side;
        for (int pz = 570 / 4; pz < 760 / 4; pz++)
        for (int px = 1960 / 4; px < 2260 / 4; px++)
        {
            if (!land.TryShapeRockAt(px, pz, patch)) continue;
            foreach ((int dx, int dz, int yaw) in new[] { (0, 1, 0), (0, -1, 180), (1, 0, 270), (-1, 0, 90) })
            {
                double sum = 0, mx = 0, mz = 0, my = 0;
                int faces = 0, high = 0;
                for (int z = 0; z < Edge; z++)
                for (int x = 0; x < Edge; x++)
                {
                    int i = (z + pad) * side + x + pad, low = patch.Tops[i + dz * side + dx];
                    if (patch.Rocks[i] == ChaosTerrainMaterial.Air || patch.Tops[i] - low < 14) continue;
                    for (int y = low + 1; y <= patch.Tops[i]; y += 2)
                    {
                        double strength = patch.StrengthAt(land.BareRock.BreakSeed, x, y, z);
                        sum += strength;
                        (mx, my, mz) = (mx + strength * (patch.West + x), my + strength * y, mz + strength * (patch.North + z));
                    }
                    faces++;
                    high = Math.Max(high, patch.Tops[i] - low);
                }
                if (sum < 90) continue;
                (mx, my, mz) = (mx / sum / 8, my / sum / 8, mz / sum / 8);
                (double sx, double sz) = (mx + dx * 3, mz + dz * 3);
                double stand = land.ColumnAt(sx, sz).SurfaceY;
                bool free = true;
                for (int s = 1; s < 5; s++) free &= land.ColumnAt(mx + dx * (s * .6 + .6), mz + dz * (s * .6 + .6)).SurfaceY < stand + 1.2;
                if (free && Math.Abs(my - stand - 1.4) < 2) found.Add((sum, FormattableString.Invariant($"{sum:0} faces {faces} high {high}: wall {mx:0.0} {my:0.0} {mz:0.0} stand {sx:0.0} {sz:0.0} at {stand:0.0} yaw {yaw}")));
            }
        }
        foreach (var spot in found.OrderByDescending(f => f.Score).Take(24)) output.WriteLine(spot.Line);
    }
}
