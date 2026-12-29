using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class OrchardTests
{
    private static readonly CottageRules Rules = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);

    [Theory]
    [InlineData("stillroom")]
    [InlineData("fieldoffice")]
    [InlineData("kiln")]
    [InlineData("bindery")]
    [InlineData("tollhouse")]
    public void Trade_fittings_survive_extra_bays_and_follow_their_mounts(string id)
    {
        var plan = Rules.Plan(id);
        Assert.Equal(id, plan.RoomLayout);
        var extended = plan with { Id = "draft", Form = plan.Form with { EastBays = 3, RearBays = 3 } };
        foreach (var home in new[] { plan, extended })
        {
            var proof = ChaosCottage.Prove(home);
            Assert.Empty(proof.Problems);
            Assert.Equal(id == "kiln" ? 1 : 2, proof.Model.Meta.Rooms.Count);
            var motion = new ShiftMotion(home);
            PorteMotionSite Place(int[] removed) => new(motion, Vector3.Zero, Quaternion.Identity,
                new PorteHouse(id, home, proof, Vector3.Zero, Quaternion.Identity, 1, new(id, false, removed, [])));
            var site = Place([]);
            var pose = motion.Pose(0).ToArray();
            Assert.NotEmpty(pose);
            Assert.False(pose.SequenceEqual(motion.Pose(.28)));
            var mount = pose[0].Support!.Value;
            Assert.All(pose, part => Assert.Equal(mount, part.Support));
            Assert.True(site.Supported(mount));
            Vector3 cell = mount + site.House!.RoomZero;
            var cut = Place([(int)cell.X | (int)cell.Y << 8 | (int)cell.Z << 16]);
            Assert.False(cut.Supported(mount));
            Assert.True(site.Supported(mount));

            var room = ChaosCottage.LayOutRoom(home);
            foreach (var piece in room.Pieces)
            {
                if (piece.Cells.Contains(ChaosRoomSlot.Wax)) continue;
                var foot = piece.Corner + new Vector3(piece.Side/8f, -1, piece.Side/8f);
                Assert.True(site.Supported(foot), $"{id} has a floating vessel at {foot}");
            }
            Assert.Contains(room.Uv, p => p.Y is > .42f and < .5f && p.X < .0625f);
        }
        var compact = plan with { Form = plan.Form with { EastBays = 0, RearBays = 0 } };
        Assert.Null(compact.RoomLayout);
        Assert.False(compact.HasMotion);
        Assert.Empty(ChaosCottage.Prove(compact).Problems);
    }
}
