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
    [InlineData("lodge")]
    [InlineData("astrolabe")]
    [InlineData("ember")]
    public void Both_rooms_have_a_use_and_the_compact_design_keeps_the_trades(string id)
    {
        var plan = Rules.Plan(id);
        var model = ChaosCottage.Prove(plan).Model;
        Assert.Equal(["hall", "inner"], model.Meta.Rooms.Select(r => r.Id));
        foreach (var room in model.Meta.Rooms)
            Assert.Contains(model.Meta.Spots, spot => spot.X >= room.MinX && spot.X < room.MaxX
                && spot.Z >= room.MinZ && spot.Z < room.MaxZ);
        var small = plan with { Form = plan.Form with { EastBays = 0, RearBays = 0 } };
        Assert.Null(small.RoomLayout);
        var compact = ChaosCottage.Prove(small);
        Assert.Empty(compact.Problems);
        Assert.Single(compact.Model.Meta.Rooms);
        Assert.All(compact.Model.Meta.Spots, spot => Assert.Equal(plan.Household.Trade, spot.ForWhom));
    }

    [Fact]
    public void Breaking_an_instrument_removes_its_magic_after_reload_and_spares_the_other_lamps()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("celestial");
            var country = game.Country;
            country.ValleyTown.FillNow(country.OriginX, country.OriginZ);
            var district = country.ValleyTown.Blueprint!;
            Assert.Equal(3, district.Houses.Count);
            var broken = new Dictionary<string, Vector3>();
            foreach (var house in district.Houses)
            {
                var site = Assert.Single(district.Motions, m => m.House == house);
                var parts = site.Motion.Pose(0);
                var mounts = parts.Where(p => p.Support.HasValue).Select(p => p.Support!.Value).Distinct().ToArray();
                Assert.Equal(house.Plan.Id == "ember" ? 4 : 1, mounts.Length);
                Assert.All(mounts, cell => Assert.True(site.Supported(cell)));
                var hit = mounts[0];
                var centre = house.RoomOrigin + Vector3.Transform(
                    (hit + new Vector3(.5f)) * ChaosCottage.VoxelSize, house.Hall.Turn);
                var local = centre + district.Origin - new Vector3(country.OriginX, 0, country.OriginZ);
                Assert.True(country.ValleyTown.Damage(local, .12f, 20, house.Hall.Instance, out _) > 0);
                Assert.False(site.Supported(hit));
                broken.Add(house.Id, hit);
            }
            game.ReloadInPlace();
            var restored = game.Country;
            restored.ValleyTown.FillNow(restored.OriginX, restored.OriginZ);
            var reloaded = restored.ValleyTown.Blueprint!;
            foreach (var (id, hit) in broken)
            {
                var site = Assert.Single(reloaded.Motions, m => m.House?.Id == id);
                Assert.False(site.Supported(hit));
                var parts = site.Motion.Pose(1.5);
                Assert.Contains(parts, p => p.Support == null && p.Corner.Y > 55);
                Assert.All(parts.Where(p => p.Support is { } other && other != hit),
                    p => Assert.True(site.Supported(p.Support!.Value)));
            }
        });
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
        Assert.Null(bare.Partition);
        Assert.NotNull(home.Partition);
        var roof = start.Where(p => p.Corner.Y >= 55).ToArray();
        Assert.Equal(smaller.Count, roof.Length);
        for (int i = 0; i < roof.Length; i++)
            Assert.True(Vector3.Distance(smaller[i].Corner + home.Desk, roof[i].Corner) < .0001f);
        var inner = start.Where(p => p.Corner.Y < 55).ToArray();
        Assert.NotEmpty(inner);
        Assert.False(inner.SequenceEqual(motion.Pose(period * .25).Where(p => p.Corner.Y < 55)));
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
