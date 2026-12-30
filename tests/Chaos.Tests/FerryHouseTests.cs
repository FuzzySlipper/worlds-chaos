using System.Numerics;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;

namespace Chaos.Tests;

public sealed class FerryHouseTests
{
    [Fact]
    public void Each_quay_door_blocks_then_admits_a_walker_into_a_furnished_room()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("porte-quay");
            var country = game.Country;
            var town = country.ValleyTown;
            // Hold on the projecting waterfront before the drawing is ready.
            for (int i = 0; i < 45; i++) game.Step(default, 1f / 60);
            Assert.InRange(game.Player.Feet.Y - town.Site.Origin.Y, -.04, .08);
            town.FillNow(country.OriginX, country.OriginZ);
            var plan = town.Blueprint!;
            var keys = new CountryWeaponInput(game);
            var player = game.Player;
            Assert.Equal(4, plan.Houses.Count(h => h.Hinge.Z < 28));
            foreach (var house in plan.Houses.Where(h => h.Hinge.Z < 28))
            {
                var hinge = plan.Origin + house.Hinge - new Vector3(country.OriginX, 0, country.OriginZ);
                var threshold = hinge + Vector3.UnitX * .62f;
                player.Place(threshold - Vector3.UnitZ * 3.1f, 180);
                keys.Advance(4);

                for (int i = 0; i < 58; i++) game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                keys.Press();
                Assert.InRange(player.Feet.Z - hinge.Z, -.65f, -.30f);
                Assert.Contains("[E] Open", game.World.Prompt);
                keys.Press(KeyboardControl.KeyE);
                Assert.True(house.Open, $"{house.Name} {game.World.Prompt} {game.World.LastNotice} {player.Feet - hinge}");
                for (int i = 0; i < 33; i++) game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                Assert.True(player.Feet.Z > hinge.Z + 1.25f, $"{house.Name} {player.Feet - hinge}");
                Assert.True(player.Grounded);
                Assert.True(game.World.Walk.Barriers.Stops(Reaching.Look, player.Eyes, player.Eyes + Vector3.UnitY * 3));
                player.LookAt(hinge + new Vector3(.09f, 1, .63f));
                keys.Press();
                Assert.Contains("[E] Close", game.World.Prompt);
                keys.Press(KeyboardControl.KeyE);
                Assert.False(house.Open);
            }
            Assert.Empty(town.CaptureHouses());

            // A ball goes out through the shut door. The last impact
            // can now be well beyond this building.
            List<BallHit> impacts = [];
            game.World.Powder.OnHit += impacts.Add;
            var last = plan.Houses.Last(h => h.Hinge.Z < 28);
            player.LookAt(plan.Origin + last.Hinge - new Vector3(country.OriginX, 0, country.OriginZ)
                + new Vector3(.6f, .95f, -.05f));
            game.World.Armory.Select("carbine");
            keys.Advance(36);
            keys.Press(KeyboardControl.KeyU);
            keys.Advance(32);
            Assert.NotEmpty(impacts);
            Assert.True(impacts[0].Removed > 0 && impacts[0].ExitDistance > 0,
                $"{string.Join(", ", impacts)} / {game.World.Powder.LastEnd}");
            var hit = Assert.Single(town.CaptureHouses());
            Assert.Equal(last.Id, hit.Id);
            Assert.NotEmpty(hit.LeafRemoved);
            Assert.Empty(hit.Removed);
        });
    }

    [Fact]
    public void Breach_the_customs_wall_and_keep_the_hole_and_damaged_open_door_after_reload()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("porte-quay");
            var country = game.Country;
            var town = country.ValleyTown;
            town.FillNow(country.OriginX, country.OriginZ);
            var plan = town.Blueprint!;
            var house = Assert.Single(plan.Houses, h => h.Id.EndsWith("/customs"));
            var keys = new CountryWeaponInput(game);
            var player = game.Player;
            var hinge = plan.Origin + house.Hinge - new Vector3(country.OriginX, 0, country.OriginZ);
            player.Place(hinge + new Vector3(.6f, 0, -1.05f), 180);
            keys.Press(KeyboardControl.Digit7);
            for (int i = 0; i < 35; i++) game.Step(default, 1f / 60);
            player.LookAt(hinge + new Vector3(.6f, .59f, 0));
            keys.Press(KeyboardControl.KeyU);
            for (int i = 0; i < 55; i++) game.Step(default, 1f / 60);
            Assert.True(game.World.Melee.Last?.Removed > 0);
            Assert.NotEmpty(house.Door.Removed);
            player.LookAt(hinge + new Vector3(.6f, 1.5f, 0));
            keys.Press();
            keys.Press(KeyboardControl.KeyE);
            Assert.True(house.Open);

            // Face the inland counter from the square. Enter through the rear wall.
            var back = hinge + new Vector3(-.95f, -.1875f, 7.75f);
            player.Place(back, 0, true);
            player.LookAt(back + new Vector3(0, 1.05f, -1.7f));
            Assert.True(game.BlastAhead(1.8f).RemovedVoxels > 0);
            var damage = Assert.Single(town.CaptureHouses());
            Assert.NotEmpty(damage.Removed);
            for (int i = 0; i < 53; i++) game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
            Assert.True(player.Feet.Z < hinge.Z + 4.3f, $"{player.Feet - hinge}");
            Assert.True(player.Grounded);
            var before = player.Feet;
            game.ReloadInPlace();
            var restored = game.Country.ValleyTown;
            var reopened = Assert.Single(restored.Blueprint!.Houses, h => h.Id == house.Id);
            Assert.True(reopened.Open);
            Assert.Equal(damage.LeafRemoved, reopened.Door.Removed);
            Assert.Equal(damage.Removed, reopened.Hall.Removed);
            Assert.Equal(house.Hall.Shell.Vertices, reopened.Hall.Shell.Vertices);
            Assert.Equal(house.Door.Grid.Cells, reopened.Door.Grid.Cells);
            Assert.InRange(Vector3.Distance(before, game.Player.Feet), 0, .1f);
            for (int i = 0; i < 65; i++) game.Step(new FpsInputFrame { Movement = -Vector2.UnitY }, 1f / 60);
            Assert.True(game.Player.Feet.Z > hinge.Z + 6.5f);
        });
    }
}
