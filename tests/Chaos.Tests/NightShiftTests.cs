using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class NightShiftTests
{
    private static readonly string DirectoryRoot = ChaosBuildingLibrary.Default.RootDirectory;
    private static readonly CottageRules Rules = CottageRules.Load(DirectoryRoot);

    [Fact]
    public void The_whole_shift_runs_in_authored_order_without_joining_the_seeded_homes()
    {
        var styles = BuildingStyles.Read(Path.Combine(DirectoryRoot, BuildingStyles.FileName));
        var street = CottageComparison.Frontage(styles, Rules, "night_shift", out var active);
        Assert.NotNull(street);
        Assert.NotNull(active);
        Assert.Equal("lift", active.Id);
        var row = street.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(n => n.X).ToArray();
        Assert.Equal(styles.Sets["necromancers"].Buildings, row.Select(h => "home/" + h.Home.Id));
        Assert.All(row, h => Assert.True(h.Home.DeadLabour && h.Home.Form.IsStudy));
        var combined = new ShiftMotion(active, street).Pose(1.75);
        foreach (var site in row)
        {
            var solo = new ShiftMotion(site.Home).Pose(1.75);
            var offset = new Vector3(site.X, 0, 0);
            Assert.Equal(solo.Select(p => p.Corner + offset),
                combined.Where(p => Math.Abs(p.Corner.X - site.X) < 90).Select(p => p.Corner));
        }
        Assert.Empty(new ShiftMotion(Rules.Pick(7)).Pose(1.75));
    }

    [Theory]
    [InlineData("pump", 4)]
    [InlineData("lift", 10)]
    [InlineData("exchange", 5)]
    public void Each_mechanism_completes_its_cycle_with_stable_meshes_and_finite_joints(string home, int duration)
    {
        var motion = new ShiftMotion(Rules.Plan(home));
        var start = motion.Pose(0).ToArray();
        Assert.Contains(start, p => p.Mesh.PitchCells == .25f);
        Assert.Contains(start, p => p.Mesh.Cells.Contains(ChaosCottageSlot.Bone));
        Assert.False(start.SequenceEqual(motion.Pose(duration * .25)));
        for (int step = 1; step < duration * 8; step++)
        {
            var now = motion.Pose(step / 8d);
            Assert.Equal(start.Length, now.Count);
            for (int i = 0; i < now.Count; i++)
            {
                var p = now[i];
                Assert.Same(start[i].Mesh, p.Mesh);
                Assert.True(float.IsFinite(p.Corner.LengthSquared()));
                Assert.True(p.Scale.X > 0 && p.Scale.Y > 0 && p.Scale.Z > 0);
                Assert.Equal(1, p.Turn.LengthSquared(), .0001f);
            }
        }
        Assert.Equal(start, motion.Pose(duration));
    }

    [Fact]
    public void The_crate_and_porter_ride_the_full_hoist_travel_against_the_counterweight()
    {
        var motion = new ShiftMotion(Rules.Plan("lift"));
        var lower = motion.Pose(0).ToArray();
        var upper = motion.Pose(5);
        float Travel(Func<ShiftPart, bool> find) => upper.Single(find).Corner.Y - lower.Single(find).Corner.Y;
        Assert.Equal(46, Travel(p => p.Mesh.Cells.Contains(ChaosCottageSlot.Planks)));
        Assert.Equal(46, Travel(p => p.Mesh.Cells.Contains(ChaosCottageSlot.Bone) &&
            p.Mesh.Cells.Contains(ChaosCottageSlot.Phosphor) && p.Corner.X > 0), .001f);
        Assert.Equal(-46, Travel(p => p.Scale == new Vector3(29, 7, 9)));
    }
}
