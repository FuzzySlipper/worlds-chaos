using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Player;
using Chaos.Saving;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Testing;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>Checks and measurements of the trial with bare rock (rusty-worlds #13021).</summary>
public sealed class RockTrialTests(ITestOutputHelper output)
{
    private const int Edge = 32;
    private const double Metres = Edge * ChaosVoxelPitch.Medium;

    private static ChaosLand Make(ChaosRockWay way, ulong seed)
    {
        ChaosRock.Here.Value = way;
        try { return ChaosLand.Generate(seed); }
        finally { ChaosRock.Here.Value = null; }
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

    /// <summary>The land under a saved game can change. Whoever would then be inside rock stands on top of it, and can walk on.</summary>
    [Theory]
    [InlineData(nameof(ChaosRockWay.Slabs))]
    [InlineData(nameof(ChaosRockWay.Cubes))]
    public void Whoever_was_saved_where_there_is_rock_now_stands_on_top_of_it(string name)
    {
        ChaosRockWay way = Enum.Parse<ChaosRockWay>(name);
        ChaosLand before = Make(ChaosRockWay.Today, ChaosVoxelCountry.DefaultSeed), after = Make(way, ChaosVoxelCountry.DefaultSeed);
        List<(double X, double Z)> places = [];
        foreach ((int px, int pz) in RockyPieces(before, 400))
        {
            (double x, double z) = ((px + .5) * Metres, (pz + .5) * Metres);
            double deep = after.HeightAt(x, z) - before.HeightAt(x, z);
            if (deep is > .8 and < 6 && before.ColumnAt(x, z).Slope < .7) places.Add((x, z));
            if (places.Count == 4) break;
        }
        Assert.Equal(4, places.Count);

        string shader = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>> { ["shaders/cubes.wgsl"] = File.ReadAllBytes(shader) },
        });
        host.Call(engine =>
        {
            foreach ((double x, double z) in places)
            {
                using InMemorySaveStore store = new();
                ChaosRock.Here.Value = ChaosRockWay.Today;
                using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
                {
                    game.SetView(x, z, 0, 0, 0);
                    for (int i = 0; i < 30; i++) game.Step(default, 1f / 60);
                    game.Shutdown();
                }
                ChaosRock.Here.Value = way;
                using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
                for (int i = 0; i < 90; i++) resumed.Step(default, 1f / 60);
                (double wx, double feet, double wz) = resumed.Country.WorldFromLocal(resumed.Player.Feet);
                double ground = resumed.Country.Land.HeightAt(wx, wz);
                output.WriteLine($"{x:0} {z:0}: saved on {before.HeightAt(x, z):0.00}, rock there now {after.HeightAt(x, z):0.00}, stands at {feet:0.00}, grounded {resumed.Player.Grounded}");
                Assert.True(double.Hypot(wx - x, wz - z) < 1.5);
                Assert.True(feet > ground - .1, $"feet {feet} below the ground {ground}");
                Assert.True(resumed.Player.Grounded);
            }
            ChaosRock.Here.Value = null;
        });
    }

    [Fact]
    public void Relief_changes_only_the_look_of_what_stands()
    {
        foreach ((ChaosRockWay without, ChaosRockWay with) in new[] { (ChaosRockWay.Slabs, ChaosRockWay.Relief), (ChaosRockWay.Cubes, ChaosRockWay.CubesRelief) })
        {
            ChaosVoxelRing.ChaosChunkSampler plain = Sampler(Make(without, 7)), marked = Sampler(Make(with, 7));
            int other = 0, relief = 0;
            foreach ((int x, int z) in RockyPieces(Make(ChaosRockWay.Today, 7), 60))
            {
                (int low, int high) = Reach(plain, x, z, 1);
                Assert.Equal((low, high), Reach(marked, x, z, 1));
                uint[] a = Cells(plain, x, z, 1, low, high), b = Cells(marked, x, z, 1, low, high);
                for (int i = 0; i < a.Length; i++)
                {
                    if ((a[i] == 0) != (b[i] == 0)) other++;
                    if (b[i] is >= ChaosRockSlot.Relief and < ChaosRockSlot.Moss) relief++;
                }
            }
            output.WriteLine($"{with}: relief on {relief} cubes, shape changed at {other}");
            Assert.True(relief > 0);
            Assert.Equal(0, other);
        }
    }

    /// <summary>What has to be kept and drawn grows with the open sides of the cubes, and with where one run of the same cube ends.</summary>
    [Fact]
    public void How_many_open_sides_a_piece_of_rock_has()
    {
        List<(int X, int Z)> pieces = RockyPieces(Make(ChaosRockWay.Today, 7), 60, 2);
        foreach (ChaosRockWay way in new[] { ChaosRockWay.Today, ChaosRockWay.Slabs, ChaosRockWay.Cubes, ChaosRockWay.Relief, ChaosRockWay.CubesRelief })
        {
            ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(Make(way, 7));
            long sides = 0, runs = 0;
            foreach ((int px, int pz) in pieces)
            {
                (int low, int high) = Reach(sampler, px, pz, 2);
                uint[] cells = Cells(sampler, px, pz, 2, low, high);
                int side = 2 * Edge, tall = (high - low + 1) * Edge;
                for (int z = 1; z < side - 1; z++)
                for (int y = 1; y < tall - 1; y++)
                for (int x = 1; x < side - 1; x++)
                {
                    int i = (z * tall + y) * side + x;
                    if (cells[i] == 0) continue;
                    foreach ((int over, int along) in new[] { (1, side), (-1, side), (side, 1), (-side, 1), (side * tall, 1), (-side * tall, 1) })
                    {
                        if (cells[i + over] != 0) continue;
                        sides++;
                        if (cells[i - along] != cells[i] || cells[i - along + over] != 0) runs++;
                    }
                }
            }
            double each = pieces.Count * 4;
            output.WriteLine($"{way}: {sides / each:0} open sides and {runs / each:0} runs of them in a 4 m piece");
        }
    }

    [Fact]
    public void How_long_a_piece_of_rock_takes()
    {
        foreach (ChaosRockWay way in new[] { ChaosRockWay.Today, ChaosRockWay.Slabs, ChaosRockWay.Cubes, ChaosRockWay.Relief, ChaosRockWay.CubesRelief })
        {
            ChaosLand land = Make(way, 7);
            List<(int X, int Z)> pieces = RockyPieces(Make(ChaosRockWay.Today, 7), 150);
            ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(land);
            // The quickest of many rounds, piece by piece, so that a busy machine doesn't count.
            double[] quickest = new double[pieces.Count];
            Array.Fill(quickest, double.PositiveInfinity);
            int filled = 0;
            for (int round = 0; round < 25; round++)
            {
                filled = 0;
                for (int i = 0; i < pieces.Count; i++)
                {
                    (int x, int z) = pieces[i];
                    long from = Stopwatch.GetTimestamp();
                    var extent = sampler.Extent(x, z);
                    for (long y = extent.Lowest; y <= extent.Highest; y++, filled++) sampler.SampleRawChunk(x, y, z);
                    quickest[i] = Math.Min(quickest[i], Stopwatch.GetElapsedTime(from).TotalMilliseconds);
                }
            }
            double best = quickest.Average();
            output.WriteLine($"{way}: {best:0.00} ms for a 4 m piece, {filled / (double)pieces.Count:0.0} chunks each");
        }
    }

    /// <summary>
    /// Every column of every road, building plot and bridge end on 25 lands, as cubes from a little below the ground up: the same with
    /// slabs, and with their broken faces, as today. Beside them the rock may differ, but no block may stand over them.
    /// </summary>
    [Fact]
    public void Roads_plots_and_bridge_ends_are_the_same_as_today()
    {
        string[] what = ["roads", "building plots", "bridge ends (6 m round, on the way)", "beside them, up to 1 m"];
        long[] looked = new long[what.Length];
        long[,] other = new long[what.Length, 2];
        int[] things = new int[3];
        long[] raised = new long[2];
        List<string> found = [];
        object gate = new();
        ChaosLand[] today = new ChaosLand[25], slabs = new ChaosLand[25], cubes = new ChaosLand[25];
        for (int i = 0; i < 25; i++) (today[i], slabs[i], cubes[i]) = (Make(ChaosRockWay.Today, (ulong)i + 1), Make(ChaosRockWay.Slabs, (ulong)i + 1), Make(ChaosRockWay.Cubes, (ulong)i + 1));
        Parallel.For(0, 25, new ParallelOptions { MaxDegreeOfParallelism = 8 }, n =>
        {
            ChaosLand land = today[n];
            HashSet<(int X, int Z)> pieces = [];
            foreach (ChaosRoadSegment road in land.RoadSegments)
            {
                double length = double.Hypot(road.X1 - road.X0, road.Z1 - road.Z0), reach = road.HalfWidth + 1.5;
                for (double at = 0; at <= length; at += 2)
                for (double aside = -reach; aside <= reach; aside += reach / 2)
                {
                    double t = length > 0 ? at / length : 0, ux = length > 0 ? (road.X1 - road.X0) / length : 0, uz = length > 0 ? (road.Z1 - road.Z0) / length : 0;
                    pieces.Add(((int)Math.Floor((road.X0 + (road.X1 - road.X0) * t - uz * aside) / Metres), (int)Math.Floor((road.Z0 + (road.Z1 - road.Z0) * t + ux * aside) / Metres)));
                }
            }
            foreach (ChaosSitePad pad in land.SitePads)
                for (int z = (int)Math.Floor((pad.Z - pad.Radius) / Metres); z <= (int)Math.Floor((pad.Z + pad.Radius) / Metres); z++)
                for (int x = (int)Math.Floor((pad.X - pad.Radius) / Metres); x <= (int)Math.Floor((pad.X + pad.Radius) / Metres); x++)
                    pieces.Add((x, z));
            // Where each bridge begins and ends, along the road.
            List<(double X, double Z)> ends = [];
            foreach (ChaosBridgeCrossing bridge in land.Bridges)
            {
                double gone = 0;
                IReadOnlyList<Vector3> road = land.PrimaryRoadPoints;
                for (int k = 0; k + 1 < road.Count; k++)
                {
                    double length = double.Hypot(road[k + 1].X - road[k].X, road[k + 1].Z - road[k].Z);
                    foreach (double end in new[] { bridge.StartAlongRoad, bridge.EndAlongRoad })
                        if (end >= gone && end < gone + length)
                            ends.Add((road[k].X + (road[k + 1].X - road[k].X) * (end - gone) / length, road[k].Z + (road[k + 1].Z - road[k].Z) * (end - gone) / length));
                    gone += length;
                }
            }
            foreach ((double x, double z) in ends)
                for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                    pieces.Add(((int)Math.Floor(x / Metres) + dx, (int)Math.Floor(z / Metres) + dz));

            ChaosVoxelRing.ChaosChunkSampler was = Sampler(land);
            ChaosVoxelRing.ChaosChunkSampler[] now = [Sampler(slabs[n]), Sampler(cubes[n])];
            ChaosColumn[] columns = new ChaosColumn[Edge * Edge];
            long[] ownLooked = new long[what.Length];
            long[,] ownOther = new long[what.Length, 2];
            long[] filled = new long[2];
            List<string> own = [];
            foreach ((int px, int pz) in pieces)
            {
                land.SampleChunkColumns((px * Edge + .5) * .125, (pz * Edge + .5) * .125, .125, Edge, columns, out _);
                (int low, int high) = Reach(was, px, pz, 1);
                foreach (var sampler in now) { (int l, int h) = Reach(sampler, px, pz, 1); (low, high) = (Math.Min(low, l), Math.Max(high, h)); }
                int tall = (high - low + 1) * Edge;
                uint[] a = Cells(was, px, pz, 1, low, high);
                uint[][] b = [Cells(now[0], px, pz, 1, low, high), Cells(now[1], px, pz, 1, low, high)];
                for (int z = 0; z < Edge; z++)
                for (int x = 0; x < Edge; x++)
                {
                    ref ChaosColumn column = ref columns[z * Edge + x];
                    double wx = (px * Edge + x + .5) * .125, wz = (pz * Edge + z + .5) * .125;
                    bool onWay = column.IsOnRoad || column.IsOnBridge || column.IsOnSitePad;
                    bool atEnd = onWay && ends.Exists(e => double.Hypot(e.X - wx, e.Z - wz) < 6);
                    int kind = atEnd ? 2 : column.IsOnSitePad ? 1 : onWay ? 0 : 3;
                    if (kind == 3)
                    {
                        bool beside = false;
                        for (int dz = Math.Max(0, z - 8); dz <= Math.Min(Edge - 1, z + 8) && !beside; dz += 4)
                        for (int dx = Math.Max(0, x - 8); dx <= Math.Min(Edge - 1, x + 8) && !beside; dx += 4)
                            beside = columns[dz * Edge + dx].IsOnRoad || columns[dz * Edge + dx].IsOnSitePad;
                        if (!beside) continue;
                    }
                    ownLooked[kind]++;
                    int from = Math.Max(0, (int)Math.Floor(column.SurfaceY / .125) - low * Edge - 4);
                    for (int w = 0; w < 2; w++)
                        for (int y = from; y < tall; y++)
                        {
                            int i = (z * tall + y) * Edge + x;
                            if ((a[i] == 0) == (b[w][i] == 0)) continue;
                            // Today's cubes come from heights averaged between every second one, and can end below the ground they stand for.
                            // Rock is worked out cube by cube, so beside it they reach it.
                            if (a[i] == 0 && (y + low * Edge + 1) * .125 <= column.SurfaceY + .0626) { filled[w]++; continue; }
                            ownOther[kind, w]++;
                            if (kind < 3 && own.Count < 4) own.Add(FormattableString.Invariant($"land {n + 1}, {what[kind]}, {(w == 0 ? "slabs" : "cubes")}: {wx:0.0} {wz:0.0}, {(y + low * Edge) * .125 - column.SurfaceY:0.00} m over the ground, {a[i]} is now {b[w][i]}"));
                            break;
                        }
                }
            }
            lock (gate)
            {
                raised[0] += filled[0]; raised[1] += filled[1];
                things[0] += land.RoadSegments.Count; things[1] += land.SitePads.Count; things[2] += ends.Count;
                found.AddRange(own);
                for (int k = 0; k < what.Length; k++) { looked[k] += ownLooked[k]; other[k, 0] += ownOther[k, 0]; other[k, 1] += ownOther[k, 1]; }
            }
        });
        output.WriteLine($"{things[0]} pieces of road, {things[1]} building plots, {things[2]} bridge ends on 25 lands");
        for (int k = 0; k < what.Length; k++) output.WriteLine($"{what[k]}: {looked[k]} columns, different with slabs {other[k, 0]}, with broken faces {other[k, 1]}");
        output.WriteLine($"cubes filled in up to the ground's own height: slabs {raised[0]}, broken faces {raised[1]}");
        foreach (string line in found.Take(20)) output.WriteLine(line);
        for (int k = 0; k < 3; k++)
        {
            Assert.True(looked[k] > 0);
            Assert.Equal((0L, 0L), (other[k, 0], other[k, 1]));
        }
    }

    /// <summary>
    /// How much of the land one can walk, on the cubes themselves: floors with room for a body over them, joined where the step is low
    /// enough. The same places in every way, on 25 lands: twelve anywhere on dry land, six in bare rock, each of 32 m.
    /// </summary>
    [Fact]
    public void How_much_of_the_land_can_be_walked()
    {
        const int wide = 8, rocky = 6;
        int around = Environment.GetEnvironmentVariable("ROCK_ONLY") is null ? 12 : 0;
        float step = 0;
        using (EngineTestHost host = EngineTestHost.Create())
            step = host.Call(engine => engine.Spatial.DefaultCharacterControllerConfig().Surface.MaximumStepHeight);
        PlayerTuning body = new();
        int walk = (int)MathF.Floor(step / .125f + .01f), tall = (int)MathF.Ceiling(body.Height / .125f), jump = (int)(body.JumpSpeed * body.JumpSpeed / 2 / Math.Abs(body.Gravity) / .125f);
        output.WriteLine($"step {step} m = {walk} cubes, jump {jump} cubes, body {tall} cubes high and {body.Radius} m to each side");
        List<(int X, int Z)> disc = [];
        int r = (int)MathF.Ceiling(body.Radius / .125f);
        for (int z = -r; z <= r; z++)
        for (int x = -r; x <= r; x++)
            if (x * x + z * z <= body.Radius * body.Radius * 64) disc.Add((x, z));

        ChaosRockWay[] ways = [ChaosRockWay.Today, ChaosRockWay.Slabs, ChaosRockWay.Cubes];
        ChaosLand[,] lands = new ChaosLand[ways.Length, 25];
        for (int w = 0; w < ways.Length; w++)
        for (int seed = 0; seed < 25; seed++) lands[w, seed] = Make(ways[w], (ulong)seed + 1);

        double[,,] sums = new double[ways.Length, 2, 7];
        int roadPoints = 0, roadMoved = 0;
        object gate = new();
        Parallel.For(0, 25, new ParallelOptions { MaxDegreeOfParallelism = 8 }, seed =>
        {
            ChaosLand today = lands[0, seed];
            double cx = .5 * (today.Redgate.X + today.Northbank.X), cz = .5 * (today.Redgate.Z + today.Northbank.Z);
            Random random = new(seed);
            List<(int X, int Z, int Kind)> places = [];
            int[] left = [around, rocky];
            for (int tries = 0; tries < 200_000 && left[0] + left[1] > 0; tries++)
            {
                double x = cx + (random.NextDouble() - .5) * 2048, z = cz + (random.NextDouble() - .5) * 2048;
                ChaosColumn column = today.ColumnAt(x, z);
                if (!column.IsDryLand || column.IsOnBridge) continue;
                bool rock = column.TopMaterial is >= ChaosTerrainMaterial.Shale and <= ChaosTerrainMaterial.Granite;
                int kind = left[0] > 0 ? 0 : 1;
                if (kind == 1 && !rock) continue;
                left[kind]--;
                places.Add(((int)Math.Floor(x / Metres) - wide / 2, (int)Math.Floor(z / Metres) - wide / 2, kind));
            }
            for (int w = 0; w < ways.Length; w++)
            {
                ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(lands[w, seed]);
                foreach ((int px, int pz, int kind) in places)
                {
                    double[] got = Walk(lands[w, seed], sampler, px, pz, wide, walk, jump, tall, disc);
                    lock (gate) for (int i = 0; i < got.Length; i++) sums[w, kind, i] += got[i];
                }
            }
            // Nothing may have moved on the roads.
            int points = 0, moved = 0;
            IReadOnlyList<Vector3> road = today.PrimaryRoadPoints;
            for (int i = 0; i + 1 < road.Count; i++)
            {
                double length = Vector3.Distance(road[i], road[i + 1]);
                for (double at = 0; at < length; at += .5, points++)
                {
                    Vector3 p = Vector3.Lerp(road[i], road[i + 1], (float)(at / length));
                    if (today.StandHeightAt(p.X, p.Z) != lands[1, seed].StandHeightAt(p.X, p.Z) || today.StandHeightAt(p.X, p.Z) != lands[2, seed].StandHeightAt(p.X, p.Z)) moved++;
                }
            }
            lock (gate) { roadPoints += points; roadMoved += moved; }
        });
        for (int kind = 0; kind < 2; kind++)
        for (int w = 0; w < ways.Length; w++)
        {
            double cells = sums[w, kind, 0], n = 25.0 * (kind == 0 ? around : rocky);
            output.WriteLine(FormattableString.Invariant($"{(kind == 0 ? "anywhere" : "in rock "),-9} {ways[w],-6} room to stand {100 * sums[w, kind, 1] / cells:0.0}%  in one piece on foot {100 * sums[w, kind, 2] / cells:0.0}%, with jumps {100 * sums[w, kind, 3] / cells:0.0}%  crossings of 32 m on foot {100 * sums[w, kind, 4] / n / 2:0.0}%, with jumps {100 * sums[w, kind, 5] / n / 2:0.0}%  places without any way over on foot {sums[w, kind, 6]:0}/{n:0}"));
        }
        output.WriteLine($"road points {roadPoints}, moved {roadMoved}");
        Assert.Equal(0, roadMoved);
    }

    /// <summary>Dry columns, those with room to stand, the largest joined part on foot and with jumps, crossings of the two (0 to 2 each), and whether there is none on foot.</summary>
    private static double[] Walk(ChaosLand land, ChaosVoxelRing.ChaosChunkSampler sampler, int px, int pz, int wide, int walk, int jump, int bodyTall, List<(int X, int Z)> disc)
    {
        (int low, int high) = Reach(sampler, px, pz, wide);
        uint[] cells = Cells(sampler, px, pz, wide, low, high);
        int side = wide * Edge, tall = (high - low + 1) * Edge;
        bool[] dry = new bool[side * side];
        int dryColumns = 0;
        for (int z = 0; z < side; z += 4)
        for (int x = 0; x < side; x += 4)
        {
            bool isDry = land.ColumnAt((px * Edge + x + 2) * .125, (pz * Edge + z + 2) * .125).CanStandDry;
            for (int i = 0; i < 16; i++) dry[(z + i / 4) * side + x + i % 4] = isDry;
            if (isDry) dryColumns += 16;
        }
        // The floors of every column with room for a body, from below. Somebody who jumps is over what is no higher than the jump.
        List<int>[] floors = new List<int>[side * side];
        List<(int X, int Z, int Y)> all = [];
        int stood = Find(walk);
        (double foot, int footOver) = Join(walk);
        Find(jump);
        (double jumped, int jumpOver) = Join(jump);
        return [dryColumns, stood, foot, jumped, footOver, jumpOver, footOver == 0 ? 1 : 0];

        int Find(int over)
        {
            all.Clear();
            int columns = 0;
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                List<int> own = floors[z * side + x] = [];
                if (!dry[z * side + x]) continue;
                for (int y = 0; y < tall; y++)
                {
                    if (cells[(z * tall + y) * side + x] == 0 || y + 1 < tall && cells[(z * tall + y + 1) * side + x] != 0) continue;
                    if (Fits(x, y + 1, z, over)) { own.Add(all.Count); all.Add((x, z, y + 1)); }
                }
                if (own.Count > 0) columns++;
            }
            return columns;
        }

        bool Fits(int x, int y, int z, int over)
        {
            foreach ((int dx, int dz) in disc)
            {
                int ox = x + dx, oz = z + dz;
                if (ox < 0 || oz < 0 || ox >= side || oz >= side) continue;
                // What is no higher than that is stepped or jumped onto.
                for (int h = dx == 0 && dz == 0 ? 0 : over; h < bodyTall; h++)
                    if (y + h < tall && cells[(oz * tall + y + h) * side + ox] != 0) return false;
            }
            return true;
        }

        (double Largest, int Over) Join(int most)
        {
            int[] part = new int[all.Count];
            Queue<int> next = new();
            int parts = 0, over = 0;
            double largest = 0;
            bool eastWest = false, northSouth = false;
            for (int first = 0; first < all.Count; first++)
            {
                if (part[first] != 0) continue;
                part[first] = ++parts;
                next.Enqueue(first);
                int edges = 0;
                HashSet<int> columns = [];
                while (next.TryDequeue(out int i))
                {
                    (int x, int z, int y) = all[i];
                    columns.Add(z * side + x);
                    edges |= (x == 0 ? 1 : 0) | (x == side - 1 ? 2 : 0) | (z == 0 ? 4 : 0) | (z == side - 1 ? 8 : 0);
                    To(x - 1, z, y); To(x + 1, z, y); To(x, z - 1, y); To(x, z + 1, y);
                }
                largest = Math.Max(largest, columns.Count);
                eastWest |= (edges & 3) == 3;
                northSouth |= (edges & 12) == 12;
            }
            over = (eastWest ? 1 : 0) + (northSouth ? 1 : 0);
            return (largest, over);

            void To(int x, int z, int y)
            {
                if (x < 0 || z < 0 || x >= side || z >= side) return;
                foreach (int j in floors[z * side + x])
                    if (part[j] == 0 && Math.Abs(all[j].Y - y) <= most) { part[j] = parts; next.Enqueue(j); }
            }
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
