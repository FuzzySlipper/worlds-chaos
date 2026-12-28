using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;
using Rusty.Engine.Input;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Tests;

public sealed class FerryLayoutTests
{
    [Fact]
    public void South_road_and_pier_line_up_through_the_market_on_each_terrace_pitch()
    {
        var lib = ChaosBuildingLibrary.Default;
        var styles = BuildingStyles.Read(Path.Combine(lib.RootDirectory, BuildingStyles.FileName));
        var cottages = CottageRules.Load(lib.RootDirectory);
        var inventory = StyleInventory.Collect(lib, cottages);
        Assert.Empty(styles.Check(inventory, lib.Palettes));
        var patterns = new HashSet<string>();
        foreach (float pitch in (float[])[.75f, 1.5f, 2.25f])
        foreach (int seed in (int[])[1, 2, 7, 19, 30, 42])
        {
            var sketch = TownSketch.Make(styles, inventory, "winter_porte", seed, 3, true, out var why,
                quarter: "ferry", rowOffsets: [0, pitch, 2 * pitch]);
            Assert.True(sketch != null, why);
            var town = sketch.Town;
            Assert.Equal(9, town.Shape.Cells.Count);
            Assert.Equal(2, town.Plan.WaysIn.Count);
            Assert.Contains(town.Plan.WaysIn, w => w.At.Feet == new Vector3(42, 0, 0));
            Assert.Contains(town.Plan.WaysIn, w => w.At.Feet == new Vector3(42, 2 * pitch, 84));
            Assert.Equal("silk_market", town[new(1, 1)].Block.Name);
            Assert.Equal(2, town.Steps.Count);
            Assert.All(town.Steps, s =>
            {
                Assert.Equal(42, s.Foot.X);
                Assert.Equal(4, s.Width);
                Assert.Equal(pitch, s.Rise);
            });
            Assert.Equal(20, town.Houses.Count);
            Assert.Single(town.Houses, h => h.House.Name == "home/customs");
            var harbour = town.Houses.Where(h => h.Plot.Cell.Row == 0).OrderBy(h => h.Foot.X).ToArray();
            Assert.Equal(["home/yali", "home/customs", "home/packet", "home/baths"], harbour.Select(h => h.House.Name));
            Assert.All(harbour, h =>
            {
                Assert.Equal(0, TownSketch.Facing(h.Yaw));
                Assert.True(Math.Abs(h.Foot.X - 42) - h.House.Size.X / 2 >= 3);
            });
            patterns.Add(string.Join("/", town.Houses.Select(h => h.House.Name)));
        }
        Assert.True(patterns.Count > 1);
    }

    [Fact]
    public void Valley_walk_descends_both_flights_and_returns_from_the_pier()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var country = game.Country;
            var town = country.ValleyTown;
            game.GoTo("porte");
            town.FillNow(country.OriginX, country.OriginZ);
            var plan = town.Blueprint!;
            Assert.Equal(9, plan.BlockCount);
            Assert.Equal(20, plan.BuildingCount);
            Assert.Equal(2, plan.Town!.Steps.Count);
            Assert.Contains(plan.Meshes, m => m.Key == "gate");
            Assert.Contains(plan.Instances, i => i.MeshKey.StartsWith("pier/"));
            Assert.Single(plan.Meshes, m => m.Key == "home/mercer");
            Assert.True(plan.Instances.Count(i => i.MeshKey == "home/mercer") >= 2);
            Assert.NotEmpty(plan.StreetTrees);
            Assert.Contains(plan.Motions, m =>
            {
                m.Motion.Pose(0);
                return m.Motion.Funnel.HasValue;
            });

            // Local coordinates are relative to the artwork, independent
            // of the last 64 m rebase. Go around the fountain on its east.
            Vector3 At() => game.Player.Feet + new Vector3(country.OriginX, 0, country.OriginZ) - plan.Origin;
            void Walk(float x, float z, float elevation)
            {
                for (int i = 0; i < 800; i++)
                {
                    var p = At();
                    Vector2 to = new(x - p.X, p.Z - z);
                    if (to.Length() < .14f) break;
                    game.Step(new FpsInputFrame { Movement = Vector2.Normalize(to) }, 1f / 60);
                    if (i % 40 == 0) country.Step(game.Player.Feet);
                }
                var end = At();
                Assert.True(Vector3.Distance(end, new(x, elevation, z)) < .26f,
                    $"Wanted ({x}, {elevation}, {z}), reached {end}");
                Assert.True(game.Player.Grounded);
            }
            Walk(42, 68, 3);
            Walk(42, 47, 1.5f);
            Walk(46, 47, 1.5f);
            Walk(46, 37, 1.5f);
            Walk(42, 37, 1.5f);
            Walk(42, 18, 0);
            Walk(42, 3, 0);
            Walk(42, -10, PorteLanding.Ice * ChaosCottage.VoxelSize);
            Walk(42, 5, 0);
            Walk(42, 32, 1.5f);
        });
    }

    [Fact]
    public void A_wagon_fits_under_the_arch_and_the_pier_reaches_the_boat()
    {
        var arch = PorteGate.Arch();
        for (int z = 0; z < arch.Depth; z++)
        for (int y = 0; y < 48; y++)
        for (int x = -32; x < 32; x++)
        {
            int i = x + (int)arch.Foot.X + arch.Width * (y + (int)arch.Foot.Y + arch.Height * z);
            Assert.Equal(0u, arch.Cells[i]);
        }
        var bounds = new List<(Vector3 Min, Vector3 Max)>();
        var plan = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory).Plan("customs");
        var landing = ChaosCottage.LandingPieces(plan, bounds).ToList();
        Assert.NotEmpty(landing);
        Assert.All(landing, piece =>
        {
            Assert.InRange(piece.Mesh.Width, 1, 256);
            Assert.InRange(piece.Mesh.Height, 1, 256);
            Assert.InRange(piece.Mesh.Depth, 1, 256);
            Assert.True(piece.Corner.Z + piece.Mesh.Depth < 0);
        });
        Assert.Contains(bounds, b => b.Min.Z == -676 && b.Max.Y == PorteLanding.Ice);
        Assert.DoesNotContain(bounds, b => b.Min.X < 0 && b.Max.X > 0 && b.Max.Y > 0);
    }
}
