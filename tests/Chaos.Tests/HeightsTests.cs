using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class HeightsTests
{
    private static readonly CottageRules Rules = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);

    [Fact]
    public void Heights_plan_has_three_levels_one_gate_and_a_stair_to_the_signal_house()
    {
        var row = HeightsPlan.Make(Rules, 7, out string message);
        Assert.True(row != null, message);
        Assert.Equal(6, row.Neighbours.Length);
        var town = row.Fort!;
        Assert.Single(town.Plan.WaysIn);
        Assert.Equal(2, town.Steps.Count);
        Assert.All(town.Steps, step =>
        {
            Assert.Equal(3, step.Rise);
            Assert.Equal(6, step.Run);
            Assert.Equal(5, step.Width);
        });
        Assert.Equal([-96, -48, 0], row.Neighbours.Select(n => n.Y).Distinct().Order());
        Assert.Equal(row.Neighbours, HeightsPlan.Make(Rules, 7, out _)!.Neighbours);
    }

    [Fact]
    public void High_market_shows_each_trade_in_the_flat_comparison_with_the_signal_above_its_own_roof()
    {
        var root = ChaosBuildingLibrary.Default.RootDirectory;
        var styles = BuildingStyles.Read(Path.Combine(root, BuildingStyles.FileName));
        var frontage = CottageComparison.Frontage(styles, Rules, "high_market", out var active);
        Assert.NotNull(active);
        Assert.NotNull(frontage);
        Assert.Null(frontage.Fort);
        var row = frontage.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(n => n.X).ToArray();
        Assert.Equal(styles.Sets["heights"].Buildings, row.Select(h => "home/" + h.Home.Id));
        Assert.Equal(styles.Sets["heights"].Interiors, row.Select(h => "household/" + h.Home.Form.Household));
        Assert.All(row, n => Assert.True(n.Home.Form.IsStudy && n.Home.Heights && n.Home.Household.HeightsTrade));

        var signal = row.Single(n => n.Home.Id == "signal");
        var motion = new ShiftMotion(active, frontage);
        var first = motion.Pose(0).ToArray();
        Assert.NotEmpty(first);
        Assert.All(first, arm => Assert.InRange(arm.Corner.X, signal.X - 55, signal.X + 55 + signal.Home.East));
        Assert.False(first.SequenceEqual(motion.Pose(3)));
        Assert.Equal(first, motion.Pose(12));
    }

    [Fact]
    public void Four_batteries_share_one_gun_and_the_freight_car_climbs_beside_the_stair()
    {
        var town = HeightsPlan.Make(Rules, 7, out _);
        Assert.NotNull(town);
        var signal = Rules.Plan("signal");
        var motion = new ShiftMotion(signal, town);
        var rest = motion.Pose(0).ToArray();
        var guns = rest.GroupBy(p => p.Mesh).Single(g => g.Count() == 16);
        Assert.Equal(.5f, guns.Key.PitchCells);
        Assert.Equal(8, guns.Count(p => p.Corner.Y == -96));
        Assert.Equal(8, guns.Count(p => p.Corner.Y == 0));

        var top = motion.Pose(7).ToArray();
        var rises = rest.Zip(top, (a, b) => b.Corner - a.Corner);
        Assert.Contains(rises, d => d.Z > 130 && d.Y > 45 && Math.Abs(d.X) < .01f);
        Assert.Equal(rest, motion.Pose(84)); // Both the 12 s and 14 s cycles have returned.
    }
}
