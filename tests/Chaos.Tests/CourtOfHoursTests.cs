using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Tests;

public sealed class CourtOfHoursTests
{
    private static readonly string Root = ChaosBuildingLibrary.Default.RootDirectory;
    private static readonly CottageRules Rules = CottageRules.Load(Root);

    [Fact]
    public void Court_of_hours_uses_the_three_profiles_in_order_and_keeps_the_tall_tower_in_the_middle()
    {
        var styles = BuildingStyles.Read(Path.Combine(Root, BuildingStyles.FileName));
        var block = CottageComparison.Frontage(styles, Rules, "court_of_hours", out var active);
        Assert.NotNull(block);
        Assert.NotNull(active);
        Assert.Equal("astrolabe", active.Id);
        var street = block.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(p => p.X).ToArray();
        Assert.Equal(styles.Sets["celestial"].Buildings, street.Select(p => "home/" + p.Home.Id));
        Assert.Equal(styles.Sets["celestial"].Interiors, street.Select(p => "household/" + p.Home.Form.Household));
        var parts = new ShiftMotion(active, block).Pose(2.75);
        foreach (var (home, x) in street)
        {
            Assert.True(home.Form.IsStudy && home.Celestial && home.Household.Mosaic);
            var proof = ChaosCottage.Prove(home);
            Assert.Empty(proof.Problems);
            Assert.Equal(ChaosCottage.VoxelSize, proof.Model.CubeSize);
            var solo = new ShiftMotion(home).Pose(2.75);
            Assert.Equal(solo.Select(p => p.Corner + new Vector3(x, 0, 0)),
                parts.Where(p => Math.Abs(p.Corner.X - x) < 85).Select(p => p.Corner));
        }
        Assert.DoesNotContain(parts, p => p.Mesh.Cells.Contains(Bone));
    }

    [Theory]
    [InlineData("astrolabe", 16)]
    [InlineData("lodge", 6)]
    [InlineData("ember", 4)]
    public void Court_ornaments_return_to_their_rest_pose_and_follow_terrace_extensions(string id, int period)
    {
        var home = Rules.Plan(id);
        var motion = new ShiftMotion(home);
        var start = motion.Pose(0).ToArray();
        Assert.NotEmpty(start);
        Assert.False(start.SequenceEqual(motion.Pose(period * .25)));
        var bare = home with { Form = home.Form with { EastBays = 0, RearBays = 0 } };
        var smaller = new ShiftMotion(bare).Pose(0);
        for (int i = 0; i < start.Length; i++)
            Assert.True(Vector3.Distance(smaller[i].Corner + home.Desk, start[i].Corner) < .0001f);
        for (int step = 1; step <= 40; step++)
        {
            var frame = motion.Pose(period * step / 40d);
            Assert.Equal(start.Length, frame.Count);
            for (int i = 0; i < frame.Count; i++)
            {
                var p = frame[i];
                Assert.Same(start[i].Mesh, p.Mesh);
                Assert.Equal(1, p.Turn.LengthSquared(), .0001f);
                Assert.True(p.Scale.X > 0 && p.Scale.Y > 0 && p.Scale.Z > 0);
                Assert.InRange(p.Corner.Y, 0, 256);
            }
        }
        Assert.Equal(start, motion.Pose(period));
    }
}
