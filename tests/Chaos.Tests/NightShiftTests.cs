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
        Assert.Equal(styles.Sets["necromancers"].Buildings, row.Select(h => "home/" + h.Home.Id).Append("home/pumphall"));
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
    [InlineData("pump", 2)]
    [InlineData("pumphall", 4)]
    [InlineData("lift", 2)]
    [InlineData("exchange", 2)]
    public void Glazed_bays_face_the_street_with_reachable_operator_positions_inside(string id, int bays)
    {
        var plan = Rules.Plan(id);
        var proof = ChaosCottage.Prove(plan);
        Assert.Empty(proof.Problems);
        var model = proof.Model;
        var slots = model.ResolveSlotTable(proof.Paint);
        uint At(int x, int y, int z) => slots[model.At(x + proof.ZeroX, y, z + proof.ZeroZ)];
        Assert.Equal(2, model.Meta.Rooms.Count);
        Assert.DoesNotContain(slots, slot => slot is ChaosCottageSlot.Bone or ChaosCottageSlot.BoneShade);
        var stations = model.Meta.Spots.Where(s => s.ForWhom == "operator").ToArray();
        Assert.Equal(2 * bays, stations.Length);
        for (int bay = 0; bay < bays; bay++)
        {
            int x = ShiftMotion.BayX(plan, bay);
            // Cutting the window reveal must not remove the fixed bearing
            // that carries the rotating shaft. The cage bay has no axle.
            if (id == "exchange")
            {
                Assert.NotEqual(0u, At(x - 8, 24, -38));
                Assert.NotEqual(0u, At(x + 8, 24, -38));
            }
            else if (id != "lift" || bay == 0)
                Assert.NotEqual(0u, At(x, 25, -38));
            for (int side = -1; side <= 1; side += 2)
            {
                int at = x + 7 * side;
                var station = Assert.Single(stations, s => s.X == proof.ZeroX + at);
                Assert.True(station.Indoor && station.Facing == "north");
                Assert.Equal(ChaosCottageSlot.ClearGlass, At(at, 30, -67));
                // Above the drive axle, a street sightline must reach the
                // operator without running into the old backboard.
                for (int z = -66; z < station.Z - proof.ZeroZ; z++)
                    Assert.Equal(0u, At(at, 30, z));
            }
        }
    }

    [Theory]
    [InlineData("pump", 4)]
    [InlineData("pumphall", 4)]
    [InlineData("lift", 10)]
    [InlineData("exchange", 5)]
    public void Each_mechanism_completes_its_cycle_with_stable_meshes_and_finite_transforms(string home, int duration)
    {
        var motion = new ShiftMotion(Rules.Plan(home));
        var start = motion.Pose(0).ToArray();
        Assert.Contains(start, p => p.Mesh.PitchCells == .5f && p.Mesh.Width > 40);
        Assert.All(start, p => Assert.DoesNotContain(p.Mesh.Cells, slot => slot is ChaosCottageSlot.Bone or ChaosCottageSlot.BoneShade));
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
    public void The_crate_rides_the_full_hoist_travel_against_the_counterweight()
    {
        var motion = new ShiftMotion(Rules.Plan("lift"));
        var lower = motion.Pose(0).ToArray();
        var upper = motion.Pose(5);
        float Travel(Func<ShiftPart, bool> find) => upper.Single(find).Corner.Y - lower.Single(find).Corner.Y;
        Assert.Equal(46, Travel(p => p.Mesh.Cells.Contains(ChaosCottageSlot.Planks)));
        Assert.Equal(-46, Travel(p => p.Scale == new Vector3(29, 7, 9)));
    }
}
