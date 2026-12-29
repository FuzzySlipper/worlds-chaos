using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class CottageRulesTests
{
    private static CottageRules Rules() => CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);

    [Fact]
    public void Both_pitches_preserve_every_townhouse_envelope_and_the_tall_roof()
    {
        var lib = ChaosBuildingLibrary.Default;
        var house = lib.Get("townhouse_0625");
        foreach (var spec in house.Meta.Parametric!.Variants)
        {
            var large = lib.GetOrBuildVariant("townhouse_125", spec.Id);
            var fine = lib.GetOrBuildVariant(house.Id, spec.Id);
            Assert.Equal((large.WidthMetres, large.DepthMetres, large.HeightMetres),
                (fine.WidthMetres, fine.DepthMetres, fine.HeightMetres));
            Assert.Empty(ChaosBuildingValidator.Check(fine, lib.Palettes));
            if (spec.Id == "tall")
            {
                Assert.Equal(10.375f, fine.HeightMetres);
                Assert.Equal("roof", fine.RoleAt(fine.SizeX / 2, 9 * 16 + 6, fine.SizeZ / 2));
            }
            if (spec.Id == "wide_merchant") Assert.Equal(8.75f, fine.WidthMetres);
        }
    }

    [Fact]
    public void A_full_256_cell_plot_fits_and_an_extra_cell_is_reported_instead_of_lost()
    {
        var building = ChaosBuildingVariants.BuildHouse("long", "Long", .0625f, 14.75f, 14.5f, 2, "gable", "three_bay");
        Assert.Equal(256, building.SizeX);
        Assert.Equal(256, building.SizeZ);
        Assert.Throws<InvalidDataException>(() => ChaosBuildingVariants.BuildHouse(
            "long", "Long", .0625f, 14.8125f, 14.5f, 2, "gable", "three_bay"));
    }

    [Fact]
    public void Reference_and_related_homes_have_supported_shells_and_reachable_work_and_rest_spots()
    {
        var rules = Rules();
        var reference = rules.Pick(7);
        Assert.Equal("mapmaker", reference.Id);
        Assert.True(reference.Household.Rug && reference.Household.Curtains);
        Assert.True(reference.Form.Turret && reference.Form.Dormer && reference.Form.Porch);
        Assert.True(rules.Homes.Count >= 6);
        HashSet<(int, int)> footprints = [];
        foreach (string id in rules.Homes.Keys)
        {
            var plan = rules.Plan(id);
            var proof = ChaosCottage.Prove(plan);
            Assert.Empty(proof.Problems);
            var model = proof.Model;
            footprints.Add((model.SizeX, model.SizeZ));
            Assert.Equal(.0625f, model.CubeSize);
            var household = model.Meta.Spots.Where(s => s.ForWhom == plan.Household.Trade);
            Assert.Equal(plan.DeadLabour ? 3 : 4, household.Count());
            Assert.Equal(plan.DeadLabour ? 3 + plan.MachineBays * 2 : 4, model.Meta.Spots.Count);
            if (plan.RoomLayout == null)
            {
                Assert.Equal(2 + plan.DeskX, model.Meta.Spots.Single(s => s.Id == "desk").X - proof.ZeroX);
                Assert.Equal(20 + plan.Rear, model.Meta.Spots.Single(s => s.Id == "settle").Z - proof.ZeroZ);
            }
            if (plan.Form.Turret)
            {
                Assert.Equal(158, model.SizeY);
                Assert.NotEqual(0, model.At(proof.ZeroX + 54 + plan.East, 157, proof.ZeroZ - 32));
            }
            var room = ChaosCottage.LayOutRoom(plan);
            // Check that the table setting travels with the extra bays.
            // The round hall carries a glazed pot in place of the candle.
            if (plan.Caravan && plan.RoomLayout != null)
                Assert.Contains(room.Pieces, p => p.Corner.Y == 14 && p.Cells.Contains(ChaosRoomSlot.Glaze)
                    && p.Corner.X + p.Side / 8f == -38 && p.Corner.Z + p.Side / 8f == -9);
            else if (plan.Caravan)
                Assert.Contains(room.Pieces, p => p.Corner.Y == 14 && p.Cells.Contains(ChaosRoomSlot.Glaze)
                    && p.Corner.X + p.Side / 8f == plan.DeskX - 4
                    && p.Corner.Z + p.Side / 8f == plan.DeskZ + 17);
            else
                Assert.Contains(room.Pieces, p => p.Cells.Contains(ChaosRoomSlot.Wax)
                    && p.Corner.Y == plan.Candlestick.Y + 3.5f
                    && p.Corner.X + p.Side / 8f == plan.Candlestick.X
                    && p.Corner.Z + p.Side / 8f == plan.Candlestick.Z);
            Assert.Equal(room.Positions.Length, room.Uv.Length);
        }
        Assert.True(footprints.Count >= 5);
    }

    [Fact]
    public void Railway_cut_uses_the_authored_order_with_clear_gaps_and_four_distinct_profiles()
    {
        var rules = Rules();
        var styles = BuildingStyles.Read(Path.Combine(ChaosBuildingLibrary.Default.RootDirectory, BuildingStyles.FileName));
        var cut = CottageComparison.Frontage(styles, rules, "railway_cut", out var active);
        Assert.NotNull(cut);
        Assert.NotNull(active);
        var row = cut.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(p => p.X).ToArray();
        Assert.Equal(styles.Blocks["railway_cut"].Frontage, row.Select(p => "home/" + p.Home.Id));
        var profiles = new HashSet<int>();
        int last = int.MaxValue;
        foreach (var house in row)
        {
            var proof = ChaosCottage.Prove(house.Home);
            int left = house.X - proof.ZeroX;
            Assert.True(left + proof.Model.SizeX < last);
            last = left;
            Assert.True(house.Home.IsUrban);
            Assert.Empty(proof.Problems);
            Assert.Equal("north", proof.Model.Meta.Front);
            Assert.Equal(-11, proof.Model.Meta.Doors.Single().X - proof.ZeroX);
            profiles.Add(proof.Model.SizeY);
        }
        Assert.Equal(4, profiles.Count);
        Assert.Null(CottageComparison.Frontage(styles, rules, "mill_lane", out _));
    }

    [Fact]
    public void Veranda_studies_share_the_entry_but_keep_their_profile_and_open_galleries()
    {
        var rules = Rules();
        foreach (string id in new[] { "bungalow", "gallery", "portico" })
        {
            var plan = rules.Plan(id);
            Assert.True(plan.HasVeranda);
            var p = ChaosCottage.Prove(plan);
            var b = p.Model;
            byte At(int x, int y, int z) => b.At(x+p.ZeroX, y, z+p.ZeroZ);
            Assert.Empty(p.Problems);
            Assert.Equal(ChaosCottage.VoxelSize, b.CubeSize);
            Assert.InRange(b.SizeX, 180, 256);
            Assert.InRange(b.SizeZ, 128, 256);
            Assert.Equal(id == "gallery", b.HeightMetres > 8);
            Assert.Equal(id == "portico", At(-2, 58, -92) != 0 || At(-2, 58, -88) != 0);
            Assert.NotEqual(0, At(-17, 24, -76)); // post
            Assert.Equal(0, At(-34, 24, -76)); // open air between posts
            for (int z = ChaosCottage.VerandaFront; z < -42; z++)
            {
                Assert.NotEqual(0, At(2, 2, z));
                Assert.NotEqual(0, At(2, 47, z));
                for (int y = 3; y < 31; y++) Assert.Equal(0, At(2,y,z));
            }
        }
        Assert.Equal("mapmaker", rules.Pick(7,133).Id);
        Assert.Equal("fieldoffice", rules.Pick(7,134).Id);
        Assert.Equal("kiln", rules.Pick(7,135).Id);
    }

    [Fact]
    public void A_clear_spot_behind_a_barrier_fails_the_aisle_check()
    {
        var p = ChaosCottage.Prove(Rules().Pick(7));
        var b = p.Model;
        byte[] grid = b.Grid.ToArray();
        int z = p.ZeroZ - 14;
        for (int y = 2; y < 30; y++)
            Array.Fill(grid, (byte)1, (y * b.SizeZ + z) * b.SizeX, b.SizeX);
        var blocked = new ChaosBuilding(b.Id, b.Name, b.CubeSize, b.SizeX, b.SizeY, b.SizeZ,
            [.. b.Roles], [.. b.Marks], grid, b.Meta);
        List<ChaosBuildingProblem> problems = [];
        ChaosCottage.CheckAisles(blocked, p.ZeroX-2, p.ZeroZ-32, problems);
        Assert.Contains(problems, entry => entry.Where == "spots.desk");
    }

    [Fact]
    public void Plot_selection_survives_reordering_and_shared_households_move_with_the_footprint()
    {
        var rules = Rules();
        var reordered = rules with { Homes = rules.Homes.Reverse().ToDictionary() };
        string[] samples = [.. Enumerable.Range(0, 80).Select(i => rules.Pick(91, i).Id)];
        Assert.Equal(samples, Enumerable.Range(0, 80).Select(i => reordered.Pick(91, i).Id));
        Assert.Equal(rules.Homes.Keys.Where(id => !rules.Homes[id].IsStudy).Order(), samples.Distinct().Order());
        var first = rules.Plan("mapmaker");
        var second = rules.Plan("fieldoffice");
        Assert.Same(first.Household, second.Household);
        Assert.NotEqual(first.Desk, second.Desk);
        Assert.Equal(ChaosCottage.LayOutRoom(first).Pieces[0].Corner + second.Desk,
            ChaosCottage.LayOutRoom(second).Pieces[0].Corner);
    }
}
