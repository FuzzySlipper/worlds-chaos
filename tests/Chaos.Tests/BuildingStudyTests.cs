using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Tests;

public sealed class BuildingStudyTests
{
    [Fact]
    public void Test_buildings_are_opt_in_replace_each_other_and_stay_off_after_a_reload()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            void Off()
            {
                Assert.Equal("Test buildings: Off", game.BuildingStudies("status"));
                Assert.Null(game.Country.Cottage);
                Assert.False(game.Country.BuildingShowcase.HasFineSession);
                Assert.Null(game.BlockWalk);
                Assert.Equal("cottage=off", game.InspectCottage());
            }
            Off();
            game.GoTo("latch");
            Assert.Equal(BuildingStudy.Cottage, game.Country.Study);
            Assert.NotNull(game.Latch);
            game.GoTo("barn");
            Assert.Equal(BuildingStudy.SupplyBarn, game.Country.Study);
            Assert.Null(game.Country.Cottage);
            Assert.Null(game.Latch);
            var barn = game.Country.RangeBarnWorld;
            game.CompareBuildingCubeSizes("redgate");
            Assert.Equal(BuildingStudy.Showcase, game.Country.Study);
            Assert.True(game.Country.BuildingShowcase.HasFineSession);
            game.BuildingStudies("off");
            Off();
            game.GoTo("range");
            Off();
            var shot = engine.Spatial.PickVoxel(new(game.World.Session, game.Country.LocalFromWorld(barn.X, barn.Y + 6, barn.Z),
                -System.Numerics.Vector3.UnitY, 5));
            Assert.False(shot.Present);
            game.ReloadInPlace();
            Off();
            game.GoTo("cottage");
            Assert.NotNull(game.Country.Cottage);
            game.GoTo("porte-quay");
            Off();
            var town = game.Country.ValleyTown;
            town.FillNow(game.Country.OriginX, game.Country.OriginZ);
            Assert.NotEmpty(town.Blueprint!.Houses);
            Assert.False(town.Suppressed);
            Assert.True(town.IsSolidsInstalled);
        });
    }
}
