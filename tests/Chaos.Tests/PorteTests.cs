using Chaos.Land;
using Chaos.Buildings;
using Chaos.Voxels;

namespace Chaos.Tests;

public sealed class PorteTests
{
    private static readonly string Root = ChaosBuildingLibrary.Default.RootDirectory;
    private static readonly CottageRules Rules = CottageRules.Load(Root);

    [Fact]
    public void Porte_landing_has_an_open_shipping_lane_and_land_behind_the_houses()
    {
        var land = ChaosLand.Generate(7);
        var port = PorteLanding.Find(land, false);
        Assert.NotNull(port);
        Assert.Equal(port with { Frozen = true }, PorteLanding.Find(land, true));
        Assert.Equal(land.SeaLevel, port.Floor + PorteLanding.Sea * ChaosCottage.VoxelSize, 4);
        foreach (int x in (int[])[-26, 0, 26])
            Assert.Equal(ChaosWaterKind.Sea, land.ColumnAt(port.X + x, port.Z - 22).WaterKind);
        Assert.True(land.ColumnAt(port.X, port.Z + 26).IsDryLand);
    }

    [Fact]
    public void Porte_catalogue_keeps_the_four_households_in_their_own_buildings()
    {
        var styles = BuildingStyles.Read(Path.Combine(Root, BuildingStyles.FileName));
        var row = CottageComparison.Frontage(styles, Rules, "winter_quay", out var active);
        Assert.NotNull(row);
        Assert.NotNull(active);
        Assert.Null(row.Harbour);
        var homes = row.Neighbours.Append(new CottageNeighbour(active, 0)).OrderByDescending(n => n.X).ToArray();
        Assert.Equal(styles.Sets["winter_porte"].Buildings, homes.Select(n => "home/" + n.Home.Id));
        Assert.Equal(styles.Sets["winter_porte"].Interiors, homes.Select(n => "household/" + n.Home.Form.Household));
        Assert.All(homes, n => Assert.True(n.Home.Porte && n.Home.Household.PorteTrade && n.Home.Form.IsStudy));
        Assert.All(homes, n => Assert.Empty(ChaosCottage.Prove(n.Home).Problems));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Porte_uses_one_transport_per_season_and_reuses_the_meshes(bool frozen)
    {
        var port = new PorteLanding(0, 0, 2.25, frozen);
        var row = port.Row(Rules);
        Assert.NotNull(row);
        var motion = new ShiftMotion(Rules.Plan("customs"), row);
        var start = motion.Pose(0).ToArray();
        Assert.Equal(!frozen, motion.Funnel.HasValue);
        Assert.NotEmpty(start);
        var cargo = start.Where(p => p.Mesh.Width > 100).ToArray();
        Assert.Equal(frozen ? 3 : 1, cargo.Length);
        for (int j = 1; j <= 60; j++)
        {
            var frame = motion.Pose(j * .5);
            Assert.Equal(start.Length, frame.Count);
            for (int k = 0; k < frame.Count; k++)
            {
                Assert.Same(start[k].Mesh, frame[k].Mesh);
                Assert.Equal(1, frame[k].Turn.LengthSquared(), .001f);
            }
            if (j == 12) Assert.NotEqual(start[0].Corner, frame[0].Corner);
        }
        Assert.Equal(start, motion.Pose(120));
    }
}
