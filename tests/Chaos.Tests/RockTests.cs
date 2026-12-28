using System.Numerics;
using Chaos.Land;
using Chaos.Player;
using Chaos.Saving;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Testing;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Bare rock: blocks with broken faces and gullies through them (rusty-worlds #13021). Some checks take a few lands of the 25 that
/// count; <c>ROCK_ALL_LANDS=1</c> takes them all, for some minutes.
/// </summary>
public sealed class RockTests(ITestOutputHelper output)
{
    private const int Edge = 32;
    private static readonly int Lands = Environment.GetEnvironmentVariable("ROCK_ALL_LANDS") is null ? 2 : 25;
    private const double Metres = Edge * ChaosVoxelPitch.Medium;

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
        long hanging = 0, rock = 0, dark = 0, moss = 0;
        for (int seed = 0; seed < Lands; seed += 3)
        foreach ((int px, int pz) in RockyPieces(ChaosLand.Generate((ulong)seed + 7), 45))
        {
            ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(ChaosLand.Generate((ulong)seed + 7));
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
                if (cells[i] is >= ChaosRockSlot.Dark and < ChaosRockSlot.Moss) dark++;
                if (cells[i] == ChaosRockSlot.Moss) moss++;
                if (cells[i] != 0) rock++;
                int x = i % side, z = i / side / tall;
                // At the rim of the block what holds a cube may lie beyond it.
                if (cells[i] != 0 && !held[i] && x is > 8 && x < side - 9 && z is > 8 && z < side - 9)
                {
                    if (hanging++ < 12) output.WriteLine($"hangs: land {seed + 7}, cube {px * Edge + x} {low * Edge + i / side % tall} {pz * Edge + z}, slot {cells[i]}, in its piece {x % Edge} {z % Edge}");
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
    [Fact]
    public void Whoever_is_loaded_inside_rock_stands_on_top_of_it()
    {
        using EngineTestHost host = Host();
        host.Call(engine =>
        {
            foreach ((double x, double z) in FlatRock(2))
            {
                using InMemorySaveStore store = new();
                using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
                {
                    game.SetView(x, z, 0, 0, 0);
                    for (int i = 0; i < 30; i++) game.Step(default, 1f / 60);
                    // As if the ground had been a metre lower when it was saved.
                    game.World.Roster.Walk(game.World.Player, game.Player.Feet - new Vector3(0, 1, 0), 0);
                    game.Shutdown();
                }
                using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
                for (int i = 0; i < 90; i++) resumed.Step(default, 1f / 60);
                (double wx, double feet, double wz) = resumed.Country.WorldFromLocal(resumed.Player.Feet);
                double ground = resumed.Country.Land.HeightAt(wx, wz);
                output.WriteLine($"{x:0} {z:0}: stands at {feet:0.00}, the rock is {ground:0.00} high, grounded {resumed.Player.Grounded}");
                Assert.True(double.Hypot(wx - x, wz - z) < 1.5);
                Assert.True(feet > ground - .2, $"feet {feet} below the ground {ground}");
                Assert.True(resumed.Player.Grounded);
            }
        });
    }

    [Fact]
    public void A_blast_leaves_no_rock_hanging_in_the_air()
    {
        using EngineTestHost host = Host();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store);
            int removed = 0;
            foreach ((double x, double z) in FlatRock(3))
                for (int yaw = 0; yaw < 360; yaw += 90)
                {
                    game.SetView(x, z, 0, yaw, 0);
                    game.Step(default, 1f / 60);
                    // Stronger than the game's own charge, which hardly breaks the hardest rock.
                    ChaosBlastResult blast = game.Country.BlastCrater(game.Player.Eyes, game.Player.Forward, 1.4f, 8);
                    if (!blast.Hit) continue;
                    removed += blast.RemovedVoxels;
                    Vector3 at = blast.GlobalHitPoint / ChaosVoxelPitch.Medium;
                    Assert.Equal(0, Loose(game.Country.NearRing.CubesOf, (int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z), 24));
                }
            output.WriteLine($"{removed} cubes blasted away");
            Assert.True(removed > 500);
        });
    }

    /// <summary>
    /// The land is a few metres thick, with nothing below it. Charge after charge straight down, on soil and on rock, and across the edges
    /// of pieces, then the pick and shots into what is left: something always stays under one's feet.
    /// </summary>
    [Fact]
    public void Digging_down_never_goes_through_the_floor_of_the_land()
    {
        using EngineTestHost host = Host();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store);
            ChaosLand land = game.Country.Land;
            Random random = new(4);
            List<(double X, double Z)> places = [.. FlatRock(3)];
            while (places.Count < 9)
            {
                // Every other one beside a corner where four pieces meet.
                double x = Math.Floor((random.NextDouble() - .5) * 1250) * 4 + (places.Count % 2 == 0 ? .06 : 2.06), z = Math.Floor((random.NextDouble() - .5) * 1250) * 4 + .06;
                ChaosColumn column = land.ColumnAt(x, z);
                if (column.IsDryLand && !column.IsOnRoad && !column.IsOnSitePad && column.Slope < .2) places.Add((x, z));
            }
            int dug = 0;
            foreach ((double x, double z) in places)
            {
                game.SetView(x, z, 0, 0, 0);
                double top = Top(x, z), first = top;
                for (int shot = 0; shot < 9; shot++)
                {
                    game.Country.BlastCrater(game.Country.LocalFromWorld(x, top + 1.6, z), -Vector3.UnitY, 1.6f, 8);
                    top = Top(x, z);
                }
                dug += (int)((first - top) / .125);
                ShotDamage shots = new(engine.Voxel);
                for (int stroke = 0; stroke < 200; stroke++)
                {
                    double sx = x + random.NextDouble() * .6 - .3, sz = z + random.NextDouble() * .6 - .3;
                    SpatialHit hit = engine.Spatial.PickVoxel(new SpatialPickRequest(game.Country.CollisionSession, game.Country.LocalFromWorld(sx, top + 1.6, sz), -Vector3.UnitY, 6));
                    if (!hit.Present) continue;
                    if (stroke % 2 == 0) game.Country.Cut(hit, -Vector3.UnitY * 60, 3.5f, out _);
                    else
                    {
                        shots.Drill(game.Country, hit, -Vector3.UnitY, 5, 2);
                        shots.Apply(game.Country);
                    }
                }
                int open = 0;
                for (int dz = -20; dz <= 20; dz += 2)
                for (int dx = -20; dx <= 20; dx += 2)
                    if (double.IsNaN(Top(x + dx * .125, z + dz * .125))) open++;
                output.WriteLine($"{x:0} {z:0} {land.ColumnAt(x, z).TopMaterial}: {first - top:0.0} m deep, {open} columns open");
                Assert.Equal(0, open);
            }
            Assert.True(dug > 60);

            double Top(double x, double z)
            {
                SpatialHit hit = engine.Spatial.PickVoxel(new SpatialPickRequest(game.Country.CollisionSession, game.Country.LocalFromWorld(x, land.HeightAt(x, z) + 6, z), -Vector3.UnitY, 80));
                return hit.Present ? hit.Point.Y : double.NaN;
            }
        });
    }

    /// <summary>Strokes with a pick and shots all over broken rock, which take a few cubes each: what they held up goes with them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Strokes_and_shots_leave_no_rock_hanging_in_the_air(bool shoots)
    {
        using EngineTestHost host = Host();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store);
            ShotDamage shots = new(engine.Voxel);
            Random random = new(2);
            int hits = 0;
            List<double> took = [];
            foreach ((int px, int pz) in RockyPieces(game.Country.Land, 8))
            {
                double x = px * Metres + 2, z = pz * Metres + 2;
                game.SetView(x, z, 0, 0, 0);
                double top = game.Country.Land.HeightAt(x, z);
                for (int i = 0; i < 150; i++)
                {
                    double yaw = random.NextDouble() * 2 * Math.PI;
                    Vector3 way = Vector3.Normalize(new((float)Math.Cos(yaw), (float)(random.NextDouble() * .8 - .6), (float)Math.Sin(yaw)));
                    Vector3 from = game.Country.LocalFromWorld(x + random.NextDouble() * 4 - 2, top + 1 + random.NextDouble() * 2, z + random.NextDouble() * 4 - 2);
                    SpatialHit hit = engine.Spatial.PickVoxel(new SpatialPickRequest(game.Country.CollisionSession, from, way, 6));
                    if (!hit.Present) continue;
                    int taken;
                    long since = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (shoots)
                    {
                        taken = shots.Drill(game.Country, hit, way, 5, 2).Removed;
                        shots.Apply(game.Country);
                    }
                    else taken = game.Country.Cut(hit, way * 60, 3.5f, out _);
                    if (taken == 0) continue;
                    hits++;
                    took.Add(System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds);
                }
                Assert.Equal(0, Loose(game.Country.NearRing.CubesOf, (int)(x * 8), (int)(top * 8), (int)(z * 8), 44));
            }
            took.Sort();
            output.WriteLine($"{hits} hits, half of them within {took[hits / 2]:0.00} ms, 99 of 100 within {took[hits * 99 / 100]:0.0} ms, the slowest {took[^1]:0.0} ms");
            Assert.True(hits > 200);
        });
    }

    /// <summary>
    /// Where the loaded land ends, rock may lean out of a piece that isn't there yet. A stroke or a shot there must not take it for loose:
    /// it would stay gone.
    /// </summary>
    [Fact]
    public void What_a_piece_not_loaded_yet_holds_stays()
    {
        using EngineTestHost host = Host();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store);
            ChaosVoxelRing near = game.Country.NearRing;
            Dictionary<(int, int), bool> isLoaded = [];
            int asked = 0, held = 0;
            // A high block with much of its rock leaning over the edges of its pieces.
            const int px = 521, pz = 163;
            game.Country.JumpToWorld(px * Metres, pz * Metres, null);
            int ground = (int)Math.Floor(game.Country.Land.HeightAt(px * Metres, pz * Metres) / Metres);
            // Search through the last chunk touching the requested radius.
            int edge = near.Spec.RadiusChunks + 1;
            for (int cz = 0; cz <= edge; cz++)
            for (int cx = -edge; cx <= 0; cx++)
            for (int cy = ground - 4; cy <= ground + 4; cy++)
                foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    if (!IsLoaded(px + cx, pz + cz) || IsLoaded(px + cx + dx, pz + cz + dz)) continue;
                    uint[] cubes = near.CubesOf(px + cx, cy, pz + cz);
                    for (int i = 0; i < cubes.Length; i++)
                    {
                        (int x, int y, int z) = (i & 31, i >> 5 & 31, i >> 10);
                        // An overhang at the edge of what is loaded.
                        if ((dx > 0 ? 31 - x : dx < 0 ? x : dz > 0 ? 31 - z : z) > 4 || y == 0 || cubes[i] == 0 || cubes[i - 32] != 0) continue;
                        (int X, int Y, int Z) at = ((px + cx) * 32 + x - dx, cy * 32 + y, (pz + cz) * 32 + z - dz);
                        ChaosRockCrater loaded = near.NewCut(), whole = near.NewCrater();
                        loaded.Clear(at.X, at.Y, at.Z);
                        whole.Clear(at.X, at.Y, at.Z);
                        HashSet<(int, int, int)> loose = [.. whole.Hanging()];
                        Assert.Subset(loose, loaded.Hanging().ToHashSet());
                        asked++;
                        // As if there were nothing where the land isn't loaded.
                        ChaosRockCrater alone = new((bx, by, bz) => IsLoaded(bx >> 5, bz >> 5) ? whole.At(bx, by, bz) : 0, (bx, bz) => near.LowestToTakeAt(bx, bz) - 4);
                        alone.Clear(at.X, at.Y, at.Z);
                        if (alone.Hanging().Count > loose.Count) held++;
                    }
                }
            output.WriteLine($"{asked} overhangs at the edge, {held} of them held only by land that isn't loaded");
            Assert.True(held > 0);

            bool IsLoaded(int cx, int cz)
            {
                if (isLoaded.TryGetValue((cx, cz), out bool known)) return known;
                SpatialHit hit = engine.Spatial.PickVoxel(new SpatialPickRequest(game.Country.CollisionSession, game.Country.LocalFromWorld(cx * Metres + 2.06, 200, cz * Metres + 2.06), -Vector3.UnitY, 400));
                return isLoaded[(cx, cz)] = hit.Present;
            }
        });
    }

    /// <summary>
    /// A game saved before the rock had its shape: its craters were cut out of the plain ground. In the rock as it is now they leave cubes in
    /// the air until <see cref="ChaosRockCrater.SettleOld"/> has been there.
    /// </summary>
    [Fact]
    public void Craters_from_before_the_rock_had_its_shape_leave_nothing_hanging()
    {
        ChaosLand before = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed, shapesRock: false), land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
        List<(int X, int Y, int Z)> craters = [];
        List<(int X, int Y, int Z, ushort Slot)> cleared = [];
        foreach ((int px, int pz) in RockyPieces(before, 12))
        {
            (int cx, int cz) = (px * Edge + 3, pz * Edge + 20);
            int cy = ChaosVoxelRing.TopVoxelIndex(before.HeightAt((cx + .5) * .125, (cz + .5) * .125), .125f) - 3;
            craters.Add((cx, cy, cz));
            for (int z = -13; z <= 13; z++)
            for (int y = -13; y <= 13; y++)
            for (int x = -13; x <= 13; x++)
                if (x * x + y * y + z * z < 169 && cy + y <= ChaosVoxelRing.TopVoxelIndex(before.HeightAt((cx + x + .5) * .125, (cz + z + .5) * .125), .125f)) cleared.Add((cx + x, cy + y, cz + z, 0));
        }
        land.SetVoxelEdits([.. cleared]);
        int loose = Count(), edits = land.RecordedEditCount;
        ChaosRockCrater.SettleOld(land);
        output.WriteLine($"{craters.Count} old craters of {edits} cubes: {loose} cubes in the air, then {Count()}, {land.RecordedEditCount - edits} taken away");
        Assert.True(loose > 0);
        Assert.Equal(0, Count());

        int Count()
        {
            ChaosVoxelRing.ChaosChunkSampler sampler = Sampler(land);
            return craters.Sum(at => Loose((x, y, z) => sampler.SampleRawChunk(x, y, z), at.X, at.Y, at.Z, 24));
        }
    }

    /// <summary>Cubes of the ground within a block that hang together neither with its sides nor with anything that does.</summary>
    private static int Loose(Func<int, int, int, uint[]> cubesOf, int x, int y, int z, int reach)
    {
        int side = 2 * reach + 1;
        (int west, int low, int north) = (x - reach, y - reach, z - reach);
        Dictionary<(int, int, int), uint[]> pieces = [];
        bool[] solid = new bool[side * side * side], held = new bool[side * side * side];
        Queue<int> next = new();
        for (int i = 0; i < solid.Length; i++)
        {
            int cx = west + i % side, cy = low + i / side % side, cz = north + i / side / side;
            if (!pieces.TryGetValue((cx >> 5, cy >> 5, cz >> 5), out uint[]? cubes)) pieces[(cx >> 5, cy >> 5, cz >> 5)] = cubes = cubesOf(cx >> 5, cy >> 5, cz >> 5);
            solid[i] = cubes[((cz & 31) * 32 + (cy & 31)) * 32 + (cx & 31)] is not 0 and not (uint)ChaosTerrainMaterial.Water;
        }
        for (int i = 0; i < solid.Length; i++)
            if (i % side is 0 || i % side == side - 1 || i / side % side is 0 || i / side % side == side - 1 || i / side / side is 0 || i / side / side == side - 1) Hold(i);
        while (next.TryDequeue(out int i))
        {
            if (i % side > 0) Hold(i - 1);
            if (i % side < side - 1) Hold(i + 1);
            if (i / side % side > 0) Hold(i - side);
            if (i / side % side < side - 1) Hold(i + side);
            if (i / side / side > 0) Hold(i - side * side);
            if (i / side / side < side - 1) Hold(i + side * side);
        }
        int loose = 0;
        for (int i = 0; i < solid.Length; i++)
            if (solid[i] && !held[i]) loose++;
        return loose;

        void Hold(int i)
        {
            if (!solid[i] || held[i]) return;
            held[i] = true;
            next.Enqueue(i);
        }
    }

    private static EngineTestHost Host()
    {
        string shader = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        return EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>> { ["shaders/cubes.wgsl"] = File.ReadAllBytes(shader) },
        });
    }

    /// <summary>Places in rock where one can stand, in the country a new game begins with.</summary>
    private static IEnumerable<(double X, double Z)> FlatRock(int most)
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
        return RockyPieces(land, 400).Select(piece => ((piece.X + .5) * Metres, (piece.Z + .5) * Metres)).Where(at =>
        {
            double height = land.HeightAt(at.Item1, at.Item2);
            for (int i = 0; i < 8; i++)
                if (Math.Abs(land.HeightAt(at.Item1 + .5 * Math.Cos(i * Math.PI / 4), at.Item2 + .5 * Math.Sin(i * Math.PI / 4)) - height) > .1) return false;
            return true;
        }).Take(most);
    }

    /// <summary>
    /// Every column of every road, building plot and bridge end, as cubes from a little below the ground up: the same as on the ground
    /// without shaped rock, and so is what lies close beside them.
    /// </summary>
    [Fact]
    public void Rock_leaves_roads_plots_and_bridge_ends_as_they_are()
    {
        string[] what = ["roads", "building plots", "bridge ends (6 m round, on the way)", "beside them, up to 1 m"];
        long[] looked = new long[what.Length];
        long[] other = new long[what.Length];
        int[] things = new int[3];
        long raised = 0;
        List<string> found = [];
        object gate = new();
        ChaosLand[] plain = new ChaosLand[Lands], shaped = new ChaosLand[Lands];
        for (int i = 0; i < Lands; i++) (plain[i], shaped[i]) = (ChaosLand.Generate((ulong)i + 1, shapesRock: false), ChaosLand.Generate((ulong)i + 1));
        Parallel.For(0, Lands, new ParallelOptions { MaxDegreeOfParallelism = 8 }, n =>
        {
            ChaosLand land = plain[n];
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

            ChaosVoxelRing.ChaosChunkSampler was = Sampler(land), now = Sampler(shaped[n]);
            ChaosColumn[] columns = new ChaosColumn[Edge * Edge];
            long[] ownLooked = new long[what.Length];
            long[] ownOther = new long[what.Length];
            long filled = 0;
            List<string> own = [];
            foreach ((int px, int pz) in pieces)
            {
                land.SampleChunkColumns((px * Edge + .5) * .125, (pz * Edge + .5) * .125, .125, Edge, columns, out _);
                (int low, int high) = Reach(was, px, pz, 1);
                (int lowNow, int highNow) = Reach(now, px, pz, 1);
                (low, high) = (Math.Min(low, lowNow), Math.Max(high, highNow));
                int tall = (high - low + 1) * Edge;
                uint[] a = Cells(was, px, pz, 1, low, high), b = Cells(now, px, pz, 1, low, high);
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
                    for (int y = from; y < tall; y++)
                    {
                        int i = (z * tall + y) * Edge + x;
                        if ((a[i] == 0) == (b[i] == 0)) continue;
                        // The plain ground's cubes come from heights averaged between every second one, and can end below the ground they
                        // stand for. Rock is worked out cube by cube, so beside it they reach it.
                        if (a[i] == 0 && (y + low * Edge + 1) * .125 <= column.SurfaceY + .0626) { filled++; continue; }
                        ownOther[kind]++;
                        if (kind < 3 && own.Count < 4) own.Add(FormattableString.Invariant($"land {n + 1}, {what[kind]}: {wx:0.0} {wz:0.0}, {(y + low * Edge) * .125 - column.SurfaceY:0.00} m over the ground, {a[i]} is now {b[i]}"));
                        break;
                    }
                }
            }
            lock (gate)
            {
                raised += filled;
                things[0] += land.RoadSegments.Count; things[1] += land.SitePads.Count; things[2] += ends.Count;
                found.AddRange(own);
                for (int k = 0; k < what.Length; k++) { looked[k] += ownLooked[k]; other[k] += ownOther[k]; }
            }
        });
        output.WriteLine($"{things[0]} pieces of road, {things[1]} building plots, {things[2]} bridge ends on {Lands} lands");
        for (int k = 0; k < what.Length; k++) output.WriteLine($"{what[k]}: {looked[k]} columns, different {other[k]}");
        output.WriteLine($"cubes filled in up to the ground's own height: {raised}");
        foreach (string line in found.Take(20)) output.WriteLine(line);
        for (int k = 0; k < 3; k++)
        {
            Assert.True(looked[k] > 0);
            Assert.Equal(0L, other[k]);
        }
    }

    /// <summary>
    /// How much of the land one can walk, on the cubes themselves: floors with room for a body over them, joined where the step is low
    /// enough. The same places with and without shaped rock: twelve anywhere on dry land, six in bare rock, each of 32 m. On all 25 lands,
    /// 1 of 150 rocky places has no way across on the plain ground; with shaped rock it may be 3.
    /// </summary>
    [Fact]
    public void Rock_can_be_crossed_on_foot()
    {
        const int wide = 8, rocky = 6;
        int around = Lands < 25 ? 0 : 12;
        float step = 0;
        using (EngineTestHost host = EngineTestHost.Create())
            step = host.Call(engine => engine.Spatial.DefaultCharacterControllerConfig().Surface.MaximumStepHeight);
        PlayerTuning body = new();
        int walk = (int)MathF.Floor(step / .125f + .01f), tall = (int)MathF.Ceiling(body.Height / .125f), jump = (int)(body.JumpSpeed * body.JumpSpeed / 2 / Math.Abs(body.Gravity) / .125f);
        output.WriteLine($"step {step} m = {walk} cubes, jump {jump} cubes, body {tall} cubes high and {body.Radius} m to each side");
        // Every cube the body can rest on when it stands in the middle of one, and those it touches with its skin as well.
        List<(int X, int Z)> under = [], beside = [];
        int r = (int)MathF.Ceiling(body.Radius / .125f) + 1;
        for (int z = -r; z <= r; z++)
        for (int x = -r; x <= r; x++)
        {
            double off = double.Hypot(Math.Max(0, Math.Abs(x) - .5), Math.Max(0, Math.Abs(z) - .5)) * .125;
            if (off < body.Radius - .005) under.Add((x, z));
            else if (off < body.Radius + .02) beside.Add((x, z));
        }

        string[] ways = ["plain", "shaped"];
        ChaosLand[,] lands = new ChaosLand[ways.Length, Lands];
        for (int w = 0; w < ways.Length; w++)
        for (int seed = 0; seed < Lands; seed++) lands[w, seed] = ChaosLand.Generate((ulong)seed + 1, shapesRock: w == 1);

        double[,,] sums = new double[ways.Length, 2, 7];
        object gate = new();
        Parallel.For(0, Lands, new ParallelOptions { MaxDegreeOfParallelism = 8 }, seed =>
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
                    double[] got = Walk(lands[w, seed], sampler, px, pz, wide, walk, jump, tall, under, beside);
                    lock (gate) for (int i = 0; i < got.Length; i++) sums[w, kind, i] += got[i];
                }
            }
        });
        for (int kind = around > 0 ? 0 : 1; kind < 2; kind++)
        for (int w = 0; w < ways.Length; w++)
        {
            double cells = sums[w, kind, 0], n = (double)Lands * (kind == 0 ? around : rocky);
            output.WriteLine(FormattableString.Invariant($"{(kind == 0 ? "anywhere" : "in rock "),-9} {ways[w],-6} room to stand {100 * sums[w, kind, 1] / cells:0.0}%  in one piece on foot {100 * sums[w, kind, 2] / cells:0.0}%, with jumps {100 * sums[w, kind, 3] / cells:0.0}%  crossings of 32 m on foot {100 * sums[w, kind, 4] / n / 2:0.0}%, with jumps {100 * sums[w, kind, 5] / n / 2:0.0}%  places without any way over on foot {sums[w, kind, 6]:0}/{n:0}"));
        }
        Assert.InRange(sums[1, 1, 6], 0, Lands < 25 ? 1 : 3);
        Assert.True(sums[1, 1, 4] >= .85 * sums[0, 1, 4]);
    }

    /// <summary>Dry columns, those with room to stand, the largest joined part on foot and with jumps, crossings of the two (0 to 2 each), and whether there is none on foot.</summary>
    private static double[] Walk(ChaosLand land, ChaosVoxelRing.ChaosChunkSampler sampler, int px, int pz, int wide, int walk, int jump, int bodyTall, List<(int X, int Z)> under, List<(int X, int Z)> beside)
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
        // The floors of every column with room for a body, from below, each with the highest cube the body rests on there, and the highest
        // it has to get onto to be there. From one column to the next it gets as much higher as a step, or as a jump.
        List<int>[] floors = new List<int>[side * side];
        List<(int X, int Z, int Rests, int Needs)> all = [];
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
                    int rests = Highest(under, x, y + 1, z, 2 * over);
                    if (rests < 0) continue;
                    int needs = Highest(beside, x, y + 1, z, 2 * over);
                    own.Add(all.Count);
                    all.Add((x, z, rests, needs < 0 ? int.MaxValue / 2 : Math.Max(rests, needs)));
                }
                if (own.Count > 0) columns++;
            }
            return columns;
        }

        // The top of the highest cube around a body over a floor, or -1 if one of them is too high to stand beside.
        int Highest(List<(int X, int Z)> around, int x, int y, int z, int most)
        {
            int highest = y;
            foreach ((int dx, int dz) in around)
            {
                int ox = x + dx, oz = z + dz;
                if (ox < 0 || oz < 0 || ox >= side || oz >= side) continue;
                for (int h = bodyTall - 1; h >= 0; h--)
                {
                    if (y + h >= tall || cells[(oz * tall + y + h) * side + ox] == 0) continue;
                    if (h >= most) return -1;
                    highest = Math.Max(highest, y + h + 1);
                    break;
                }
            }
            return highest;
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
                    (int x, int z, int rests, int needs) = all[i];
                    columns.Add(z * side + x);
                    edges |= (x == 0 ? 1 : 0) | (x == side - 1 ? 2 : 0) | (z == 0 ? 4 : 0) | (z == side - 1 ? 8 : 0);
                    To(x - 1, z, rests, needs); To(x + 1, z, rests, needs); To(x, z - 1, rests, needs); To(x, z + 1, rests, needs);
                }
                largest = Math.Max(largest, columns.Count);
                eastWest |= (edges & 3) == 3;
                northSouth |= (edges & 12) == 12;
            }
            over = (eastWest ? 1 : 0) + (northSouth ? 1 : 0);
            return (largest, over);

            void To(int x, int z, int rests, int needs)
            {
                if (x < 0 || z < 0 || x >= side || z >= side) return;
                foreach (int j in floors[z * side + x])
                    if (part[j] == 0 && all[j].Needs - rests <= most && needs - all[j].Rests <= most) { part[j] = parts; next.Enqueue(j); }
            }
        }
    }
}
