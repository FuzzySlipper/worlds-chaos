using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class RailwayTests
{
    private static readonly CottageRules Rules = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);

    [Theory]
    [InlineData("station")]
    [InlineData("works")]
    [InlineData("warehouse")]
    [InlineData("lodgings")]
    public void Each_mechanism_has_a_mount_and_stops_at_a_saved_break(string id)
    {
        var plan = Rules.Plan(id);
        Assert.Equal(id, plan.RoomLayout);
        var proof = ChaosCottage.Prove(plan);
        Assert.Empty(proof.Problems);
        Assert.Equal(2, proof.Model.Meta.Rooms.Count);
        var room = ChaosCottage.LayOutRoom(plan);
        Assert.Contains(room.Uv, p => p.X > .5f && p.Y > .5f);
        var motion = new ShiftMotion(plan);
        PorteMotionSite Seat(int[] removed) => new(motion, Vector3.Zero, Quaternion.Identity,
            new PorteHouse(id, plan, proof, Vector3.Zero, Quaternion.Identity, 1, new(id, false, removed, [])));
        var site = Seat([]);
        var parts = motion.Pose(0).ToArray();
        Assert.NotEmpty(parts);
        var mount = parts[0].Support!.Value;
        Assert.True(site.Supported(mount));
        Assert.All(parts, part => Assert.Equal(mount, part.Support));
        Assert.False(parts.SequenceEqual(motion.Pose(.49)));
        var cell = site.House!.RoomZero + mount;
        var broken = Seat([(int)cell.X | (int)cell.Y << 8 | (int)cell.Z << 16]);
        Assert.False(broken.Supported(mount));
        Assert.True(site.Supported(mount));
        var shortPlan = plan with { Form = plan.Form with { RearBays = 0 } };
        Assert.Null(shortPlan.RoomLayout);
        Assert.False(shortPlan.HasMotion);
        Assert.Empty(ChaosCottage.Prove(shortPlan).Problems);
    }

    [Fact]
    public void The_receiver_clicks_on_both_stops_only_once_per_change_and_only_nearby()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("utilitarian");
            var country = game.Country;
            var town = country.ValleyTown;
            town.FillNow(country.OriginX, country.OriginZ);
            var bp = town.Blueprint!;
            var site = Assert.Single(bp.Motions, m => m.House?.Plan.RoomLayout == "station");
            Vector3 source = bp.Origin + site.PositionFromOrigin +
                Vector3.Transform(StationWire.Pivot * ChaosCottage.VoxelSize, site.Turn);
            void Listen(int step, int distance = 0)
            {
                town.Step(source.X + distance, source.Z, country.OriginX, country.OriginZ);
                town.WithFacts([], step / 60d, country.OriginX, country.OriginZ);
            }
            Listen(0);
            int before = town.StationClicks;
            Listen(23);
            Assert.Equal(before, town.StationClicks);
            Listen(24);
            Listen(24);
            Assert.Equal(before + 1, town.StationClicks);
            Listen(32);
            Assert.Equal(before + 2, town.StationClicks);
            Listen(40, 18);
            Listen(41);
            Assert.Equal(before + 2, town.StationClicks);
        });
    }
}
