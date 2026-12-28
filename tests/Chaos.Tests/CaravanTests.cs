using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class CaravanTests
{
    private static readonly string Root = ChaosBuildingLibrary.Default.RootDirectory;
    private static readonly CottageRules Rules = CottageRules.Load(Root);

    [Fact]
    public void Wind_road_keeps_the_trades_with_their_tents_in_the_flat_comparison()
    {
        var styles = BuildingStyles.Read(Path.Combine(Root, BuildingStyles.FileName));
        var frontage = CottageComparison.Frontage(styles, Rules, "wind_road", out var active);
        Assert.NotNull(frontage);
        Assert.NotNull(active);
        Assert.False(frontage.Camp);
        var row = frontage.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(n => n.X).ToArray();
        Assert.Equal(styles.Sets["long_caravan"].Buildings, row.Select(n => "home/" + n.Home.Id));
        Assert.Equal(styles.Sets["long_caravan"].Interiors, row.Select(n => "household/" + n.Home.Form.Household));
        Assert.All(row, n => Assert.True(n.Home.Form.IsStudy && n.Home.Caravan && n.Home.Household.CaravanTrade));
    }

    [Fact]
    public void Camp_fittings_stay_on_their_own_masts_and_the_sails_hold_together()
    {
        var camp = ChaosCottage.CaravanCourt(Rules, out var hall);
        Assert.NotNull(camp);
        Assert.NotNull(hall);
        Assert.True(camp.Camp);
        Assert.Equal("council", hall.Id);
        var sites = camp.Neighbours.Select((site, i) => site with { Y = 8 * (i - 1) }).ToArray();
        var motion = new ShiftMotion(hall, camp with { Neighbours = sites });
        var start = motion.Pose(0).ToArray();
        Assert.NotEmpty(start);
        Assert.False(start.SequenceEqual(motion.Pose(.75)));
        foreach (double t in (double[])[2.75, 6.25, 12.5])
        {
            var joined = motion.Pose(t);
            Assert.Equal(start.Length, joined.Count);
            int index = 0;
            foreach (var n in sites.Prepend(new CottageNeighbour(hall, 0)))
            {
                var parts = new ShiftMotion(n.Home).Pose(t);
                Assert.NotEmpty(parts);
                foreach (var part in parts)
                {
                    var placed = joined[index];
                    Assert.Same(start[index].Mesh, placed.Mesh);
                    Assert.Equal(part.Corner + new Vector3(n.X, n.Y, n.Z), placed.Corner);
                    Assert.Equal(1f, placed.Turn.LengthSquared(), .0001f);
                    index++;
                }
            }
            Assert.Equal(joined.Count, index);
        }
        Assert.Equal(start, motion.Pose(18));
    }
}
