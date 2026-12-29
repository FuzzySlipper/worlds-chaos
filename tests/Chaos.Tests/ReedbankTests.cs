using System.Numerics;
using Chaos.Buildings;
using Chaos.Voxels;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Tests;

public sealed class ReedbankTests
{
    private static readonly string Root = ChaosBuildingLibrary.Default.RootDirectory;
    private static readonly CottageRules Rules = CottageRules.Load(Root);

    [Fact]
    public void Reedbank_uses_its_four_trades_in_order_and_keeps_the_moving_details_with_their_own_lots()
    {
        var styles = BuildingStyles.Read(Path.Combine(Root, BuildingStyles.FileName));
        var frontage = CottageComparison.Frontage(styles, Rules, "reedbank", out var active);
        Assert.NotNull(active);
        Assert.NotNull(frontage);
        Assert.Equal("post", active.Id);
        var row = frontage.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(n => n.X).ToArray();
        Assert.Equal(styles.Sets["still_current"].Buildings, row.Select(h => "home/" + h.Home.Id));
        Assert.Equal(styles.Sets["still_current"].Interiors, row.Select(h => "household/" + h.Home.Form.Household));
        var joined = new ShiftMotion(active, frontage).Pose(2.75);
        int end = int.MaxValue;
        foreach (var (home, x) in row)
        {
            Assert.True(home.Form.IsStudy && home.Canal && home.Household.CanalTrade);
            var lot = ChaosCottage.Prove(home);
            int min = x - lot.ZeroX, max = min + lot.Model.SizeX;
            Assert.True(max < end);
            end = min;
            var poses = new ShiftMotion(home).Pose(2.75);
            Assert.Equal(poses.Select(p => p.Corner + new Vector3(x, 0, 0)),
                joined.Where(p => p.Corner.X >= min && p.Corner.X < max).Select(p => p.Corner));
        }
    }

    [Theory]
    [InlineData("teahouse")]
    [InlineData("post")]
    [InlineData("silk")]
    [InlineData("cistern")]
    public void Both_rooms_have_reachable_uses_and_a_real_wall_between_them(string id)
    {
        var plan = Rules.Plan(id);
        var proof = ChaosCottage.Prove(plan);
        Assert.Empty(proof.Problems);
        var model = proof.Model;
        var rooms = model.Meta.Rooms;
        Assert.Equal(["hall", "inner"], rooms.Select(r => r.Id));
        foreach (var room in rooms)
            Assert.Contains(model.Meta.Spots, s => s.X >= room.MinX && s.X < room.MaxX
                && s.Z >= room.MinZ && s.Z < room.MaxZ);

        var wall = plan.Partition!.Value;
        int filled = 0;
        int start = wall.Spine ? rooms[0].MinZ : rooms[0].MinX;
        int end = wall.Spine ? rooms[0].MaxZ : rooms[0].MaxX;
        for (int i = start; i < end; i++)
        {
            int x = wall.Spine ? proof.ZeroX + wall.At + 1 : i;
            int z = wall.Spine ? i : proof.ZeroZ + wall.At + 1;
            if (model.At(x, 8, z) != 0) filled++;
        }
        Assert.True(filled > (end - start) / 2);
        foreach (var piece in ChaosCottage.LayOutRoom(plan).Pieces)
        {
            if (piece.Cells.Contains(ChaosRoomSlot.Wax)) continue;
            int x = proof.ZeroX + (int)MathF.Floor(piece.Corner.X + piece.Side / 8f);
            int z = proof.ZeroZ + (int)MathF.Floor(piece.Corner.Z + piece.Side / 8f);
            Assert.NotEqual(0, model.At(x, (int)piece.Corner.Y - 1, z));
        }
    }

    [Theory]
    [InlineData("silk", 3)]
    [InlineData("post", 8)]
    [InlineData("cistern", 5)]
    [InlineData("teahouse", 9)]
    public void Shop_mechanisms_repeat_without_swapping_meshes_or_going_out_of_bounds(string id, int period)
    {
        var plan = Rules.Plan(id);
        var motion = new ShiftMotion(plan);
        var start = motion.Pose(0).ToArray();
        Assert.NotEmpty(start);
        Assert.False(start.SequenceEqual(motion.Pose(period * .42)));
        for (int step = 1; step <= 80; step++)
        {
            var current = motion.Pose(step * period / 80d);
            Assert.Equal(start.Length, current.Count);
            for (int i = 0; i < current.Count; i++)
            {
                var part = current[i];
                Assert.Same(start[i].Mesh, part.Mesh);
                Assert.Equal(1, part.Turn.LengthSquared(), .0001f);
                Assert.True(part.Scale.X > 0 && part.Scale.Y > 0 && part.Scale.Z > 0);
                Assert.InRange(part.Corner.X, -60, 59 + plan.East);
                Assert.InRange(part.Corner.Y, 0, 140);
            }
        }
        Assert.Equal(start, motion.Pose(period));
    }

    [Fact]
    public void Studio_can_move_a_tea_merchant_and_still_fit_the_small_shop()
    {
        var shop = Rules.Plan("silk") with { Household = Rules.Plan("teahouse").Household };
        Assert.Equal("teahouse", shop.RoomLayout);
        var full = ChaosCottage.Prove(shop);
        Assert.Empty(full.Problems);
        Assert.Equal("Willow room", full.Model.Meta.Rooms[1].Name);

        var small = shop with { Form = shop.Form with { EastBays = 0, RearBays = 0 } };
        Assert.Null(small.RoomLayout);
        var compact = ChaosCottage.Prove(small);
        Assert.Empty(compact.Problems);
        Assert.Single(compact.Model.Meta.Rooms);
        Assert.Contains(ChaosCottage.LayOutRoom(small).Pieces, p => p.Cells.Contains(ChaosRoomSlot.Glaze));
    }

    [Fact]
    public void Tea_pours_from_the_tilted_spout_into_the_near_bowl_and_then_stops()
    {
        var motion = new ShiftMotion(Rules.Plan("teahouse"));
        var rest = motion.Pose(0).ToArray();
        var pour = motion.Pose(4.25);
        var pot = pour.Single(p => p.Mesh.Cells.Contains(Boiler));
        var stream = pour.Single(p => p.Mesh.Cells.All(s => s == Reed));
        Vector3 Point(ShiftPart p, Vector3 cell) =>
            p.Corner + Vector3.Transform(cell * p.Scale * p.Mesh.PitchCells, p.Turn);
        var spout = Point(pot, pot.Mesh.Foot + new Vector3(31, 23, 0));
        var first = Point(stream, new(1, 2, 1));
        var last = Point(stream, new(1, 0, 1));
        Assert.True(Vector3.Distance(first, spout) < .4f);
        var cup = pour.Single(p => p.Mesh.Cells.Contains(Biscuit) && p.Corner.X < -30);
        Assert.True(Vector3.Distance(last, Point(cup, cup.Mesh.Foot + new Vector3(0, 10, 0))) < .4f);
        Assert.True(rest.Single(p => p.Mesh == stream.Mesh).Scale.Y < .2f);
    }
}
