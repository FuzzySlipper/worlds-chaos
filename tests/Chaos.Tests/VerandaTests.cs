using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class VerandaTests
{
    private static readonly CottageRules Rules = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);

    [Theory]
    [InlineData("gallery")]
    [InlineData("bungalow")]
    [InlineData("portico")]
    public void Strand_fittings_have_physical_support_and_the_right_floor(string id)
    {
        var plan = Rules.Plan(id);
        Assert.Equal(id, plan.RoomLayout);
        var proof = ChaosCottage.Prove(plan);
        Assert.Empty(proof.Problems);
        var house = new PorteHouse(id, plan, proof, Vector3.Zero, Quaternion.Identity, 1, null);
        var site = new PorteMotionSite(new ShiftMotion(plan), Vector3.Zero, Quaternion.Identity, house);
        var room = ChaosCottage.LayOutRoom(plan);
        Assert.Contains(room.Uv, p => p.Y > .5f);
        Assert.All(room.Uv.TakeLast(8), p => Assert.True(p.X > .45f && p.Y < .4f));
        foreach (var piece in room.Pieces)
        {
            // The candle stands in a turned stick, above the solid desk.
            if (piece.Cells.Contains(ChaosRoomSlot.Wax)) continue;
            var foot = piece.Corner + new Vector3(piece.Side / 8f, -1, piece.Side / 8f);
            Assert.True(site.Supported(foot), $"{id} has a floating vessel at {foot}");
        }
        Assert.Equal(id == "gallery", room.Pieces.Any(piece => piece.Corner.Y >= ChaosCottage.GalleryFloor));
        if (id != "bungalow")
        {
            var fitting = Assert.Single(site.Motion.Pose(0));
            Assert.True(site.Supported(fitting.Support!.Value));
            Assert.NotEqual(fitting, Assert.Single(site.Motion.Pose(.4)));
        }
        var small = plan with { Form = plan.Form with { RearBays = 0 } };
        Assert.Null(small.RoomLayout);
        Assert.False(small.HasMotion);
        Assert.Empty(ChaosCottage.Prove(small).Problems);
    }
}
