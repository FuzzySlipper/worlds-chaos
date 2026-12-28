using Chaos.Buildings;
using Rusty.Engine.Input;
using RustyWorlds.Towns.Blocks;
using System.Numerics;
using System.Text.Json;

namespace Chaos.Tests;

public sealed class TownBlockTests
{
    private static readonly ChaosBuildingLibrary Lib = ChaosBuildingLibrary.Default;
    private static readonly BuildingStyles Styles = BuildingStyles.Read(Path.Combine(Lib.RootDirectory, BuildingStyles.FileName));
    private static readonly StyleInventory Inv = StyleInventory.Collect(Lib, CottageRules.Load(Lib.RootDirectory));

    [Fact]
    public void Authored_choices_survive_mirroring_and_there_is_one_customs_house()
    {
        Assert.Empty(Styles.Check(Inv, Lib.Palettes));
        var library = Styles.Town!;
        Assert.Equal(28, library.Side);
        Assert.Contains("winter_quay", Styles.Blocks.Keys);
        Assert.True(library.Blocks.Count >= 8);
        var set = library.Library(library.Blocks.Keys);
        Assert.Null(set.Find("bath_turn", new Turning(1, true)));
        foreach (var turn in Turning.All)
        {
            var block = set["bay_lane", turn];
            var source = library.Blocks["bay_lane"];
            var pos = source.Spots.Single();
            Assert.Equal(turn.Of(new Vector2(pos.X, pos.Z), 28), new Vector2(block.Spots[0].At.X, block.Spots[0].At.Z));
            Assert.Equal('g', block.GroundAt(turn.Of(new Vector2(14.5f, 21.5f), 28)));
        }
        HashSet<string> plans = [];
        foreach (int seed in (int[])[7, 19, 30])
        {
            var a = TownSketch.Make(Styles, Inv, "winter_porte", seed, 3, false, out string why);
            Assert.True(a != null, why);
            var b = TownSketch.Make(Styles, Inv, "winter_porte", seed, 3, false, out _)!.Describe();
            Assert.Equal(JsonSerializer.Serialize(a.Describe()), JsonSerializer.Serialize(b));
            Assert.Single(a.Town.Houses, h => h.House.Name == "home/customs");
            Assert.Single(a.Town.Shape.Cells, g => a.Town[g.Cell].Block.Name == "market_square");
            Assert.Equal(a.Town.Shape.Cells.Sum(c => a.Town[c.Cell].Plots.Count), a.Town.Houses.Count);
            Assert.All(a.Town.Houses, h =>
            {
                var lot = library.Blocks[h.Plot.Block.Block.Name].Plots.Single(p => p.Name == h.Plot.Plot.Name);
                Assert.Contains(h.House.Name, lot.Candidates(Styles, Inv));
            });
            plans.Add(string.Join("/", a.Town.Shape.Cells.Select(g => a.Town[g.Cell].ToString())));
        }
        Assert.Equal(3, plans.Count);
    }

    [Fact]
    public void Pin_and_climbs_are_honoured_by_the_town_preview()
    {
        var a = TownSketch.Make(Styles, Inv, "winter_porte", 7, 3, true, out string why, "market_square", 5);
        Assert.True(a != null, why);
        var centre = a.Town[new(1, 1)];
        Assert.Equal("market_square", centre.Block.Name);
        Assert.Equal(Turning.All[5], centre.Turning);
        Assert.NotEmpty(a.Town.Steps);
        Assert.NotEmpty(a.Town.Plan.Walls);
        var small = TownSketch.Make(Styles, Inv, "winter_porte", 7, 2, false, out why);
        Assert.True(small != null, why);
        Assert.Equal(6, small.Town.Shape.Cells.Count);
    }

    [Fact]
    public void Block_preview_handles_both_sizes_and_heights_across_seeds()
    {
        foreach (int seed in Enumerable.Range(1, 12))
            foreach (bool tiers in (bool[])[false, true])
                foreach (int rows in (int[])[2, 3])
                {
                    var trial = TownSketch.Make(Styles, Inv, "winter_porte", seed, rows, tiers, out var problem);
                    Assert.True(trial != null, $"Seed {seed}, rows {rows}, tiers {tiers}: {problem}");
                    Assert.Contains(trial.Town.Plan.WaysIn, w => w.At.Feet.Z == 0);
                }
    }

    [Fact]
    public void Block_errors_name_the_specific_lot_street_or_obstruction()
    {
        var catalogue = Styles.Town!;
        var b = catalogue.Blocks["bay_lane"];
        List<ChaosBuildingProblem> Issues(BlockDrawing changed)
        {
            var trial = Styles with { Town = catalogue with { Blocks = new(catalogue.Blocks) { ["bay_lane"] = changed } } };
            return trial.Check(Inv, Lib.Palettes);
        }
        Assert.Contains(Issues(b with { Plots = [b.Plots[0] with { Width = 7 }] }), issue => issue.Where.EndsWith(".corner"));
        Assert.Contains(Issues(b with { Props = [new("cart", "cart", 4, 14, 0)] }), issue => issue.Where.EndsWith(".cart") && issue.Message.Contains("1.25"));
        Assert.Contains(Issues(b with { Props = [new("fence", "fence", 6, 10.875f, 0)] }), issue => issue.Message.Contains("0.75"));
        Assert.Contains(Issues(b with { Spots = [new("visitor", "wait", "any", 6, 5, 0)] }), issue => issue.Where.EndsWith(".visitor"));
        Assert.Contains(Issues(b with { Ground = ["x"] }), issue => issue.Where.EndsWith(".ground"));
        Assert.Contains(Issues(b with { Turns = [] }), issue => issue.Where.EndsWith(".turns"));
    }

    [Fact]
    public void Walk_the_preview_from_the_north_entry_and_restore_the_cottage()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            foreach (int seed in (int[])[7, 19, 30])
            {
                var desc = game.VisitBlocks(seed, tiers: seed == 30);
                Assert.Contains("blocks=9", desc);
                var walk = game.BlockWalk!;
                var begin = game.Player.Feet;
                var forward = new FpsInputFrame { Movement = new(0, 1) };
                for (int frame = 0; frame < 126; frame++) game.Step(forward, 1f / 60);
                Assert.True(game.Player.Feet.Z - begin.Z > 7, $"{seed} {begin} -> {game.Player.Feet}");
                Assert.True(game.Player.Grounded);
                Assert.Equal(seed, walk.Sketch.Seed);
                if (seed == 30)
                {
                    for (int frame = 0; frame < 300; frame++) game.Step(forward, 1f / 60);
                    Assert.True(game.Player.Feet.Z - begin.Z > 28);
                    Assert.InRange(game.Player.Feet.Y - begin.Y, 1.35f, 1.65f);
                    Assert.True(game.Player.Grounded);
                }
            }
            game.PreviewHome("seeded");
            Assert.Null(game.BlockWalk);
        });
    }
}
