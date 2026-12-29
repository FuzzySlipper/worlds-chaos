using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class CaravanTests
{
    private static readonly string Root = ChaosBuildingLibrary.Default.RootDirectory;
    private static readonly CottageRules Rules = CottageRules.Load(Root);

    [Theory]
    [InlineData("council", 0)]
    [InlineData("silkyard", 1)]
    [InlineData("wheelwright", 2)]
    [InlineData("sailmill", 3)]
    public void Each_trade_has_its_own_hanging_and_supported_fittings(string id, int dye)
    {
        var plan = Rules.Plan(id);
        var proof = ChaosCottage.Prove(plan);
        Assert.Empty(proof.Problems);
        var house = new PorteHouse(id, plan, proof, Vector3.Zero, Quaternion.Identity, 1, null);
        var site = new PorteMotionSite(new ShiftMotion(plan), Vector3.Zero, Quaternion.Identity, house);
        var motion = site.Motion.Pose(0).Where(p => p.Support != null).ToArray();
        Assert.Equal(id is "wheelwright" or "sailmill" ? 3 : 2, motion.Length);
        Assert.All(motion, part => Assert.True(site.Supported(part.Support!.Value)));
        Assert.False(motion.SequenceEqual(site.Motion.Pose(.53).Where(p => p.Support != null)));

        var room = ChaosCottage.LayOutRoom(plan);
        Assert.All(room.Uv, p =>
        {
            Assert.InRange(p.X, 0, 1);
            Assert.InRange(p.Y, 0, 1);
        });
        Assert.Contains(room.Uv, p => p.X == (512 + 128 * dye + .5f) / 1024 && p.Y == .5f / 1024);
        // Painted fire stays in the first of the eight original frames.
        Assert.All(room.Uv.TakeLast(4), p => Assert.True(p.X < 64f / 1024 && p.Y is > .4f and < .5f));
        foreach (var piece in room.Pieces)
        {
            var foot = piece.Corner + new Vector3(piece.Side / 8f, -1, piece.Side / 8f);
            Assert.True(site.Supported(foot), $"{id} has a floating vessel at {foot}");
        }
        var small = plan with { Form = plan.Form with { RearBays = 0 } };
        Assert.Null(small.RoomLayout);
        Assert.Empty(ChaosCottage.Prove(small).Problems);
        Assert.All(ChaosCottage.LayOutRoom(small).Uv, p => Assert.True(p.X < .5f));
    }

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
