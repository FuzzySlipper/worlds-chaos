using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace Chaos.Tests;

public sealed class PowderTests
{
    private static void Advance(ChaosProduct game, int count)
    {
        for (int i = 0; i < count; i++) game.Step(default, 1f / 60);
    }

    [Fact]
    public void All_four_guns_chip_voxels_in_the_last_metre_of_their_default_reach()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("range");
            var world = game.World;
            // Fill the full 80 m Ring 0 footprint synchronously so 76 m shots test the last metre of default reach inside one host call.
            game.Country.NearRing.Fill(world.Range.FiringPoint.X, world.Range.FiringPoint.Z);
            var input = new CountryWeaponInput(game);
            var defaults = new ChaosWeaponTable();
            input.Advance(12);

            // Place separate stones west of the firing line, clear of the 32 m practice lanes.
            const float pitch = ChaosVoxelPitch.Medium;
            var (x, y, z) = game.Country.WorldFromLocal(game.Player.Eyes);
            foreach (var (item, deed, reach, across) in new[]
            {
                ("carbine", WeaponIds.Carbine, 76, 6),
                ("flint-rifle", WeaponIds.FlintRifle, 76, -6),
                ("pistol", WeaponIds.Revolver, 72, 3),
                ("flint-pistol", WeaponIds.FlintPistol, 72, -3)
            })
            {
                Assert.Equal(reach, defaults.Get(deed).Reach);
                Assert.Equal(reach, world.Weapons.Get(deed).Reach);
                int vx = (int)Math.Floor((x - reach + .625) / pitch);
                int vy = (int)Math.Floor(y / pitch);
                int vz = (int)Math.Floor((z + across) / pitch);
                game.Country.ApplyExternalEdits([(vx, vy, vz, (ushort)ChaosStructureSlot.StoneMasonry)]);
                game.Player.LookAt(game.Country.LocalFromWorld((vx + .5) * pitch, (vy + .5) * pitch, (vz + .5) * pitch));
                world.Armory.Select(item);
                input.Advance(36);
                input.Press(KeyboardControl.KeyU);
                input.Advance(32);

                Assert.NotNull(world.Powder.LastEnd);
                var end = world.Powder.LastEnd.Value;
                Assert.Equal(deed, end.Shot.Attack.Name);
                Assert.Equal(EndedOn.Wall, end.On);
                Assert.InRange(end.Shot.Gone, reach - 1, reach);
                Assert.True(world.Land.IsVoxelCleared(vx, vy, vz));
            }
        });
    }

    [Fact]
    public void A_single_carbine_shot_breaks_oak_and_kicks_the_case_behind_it()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            SpatialHit door;
            SpatialHit ground;
            using (var game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                game.Start();
                game.GoTo("penetration");
                Advance(game, 20);
                var world = game.World;
                var powder = world.Powder;
                var player = game.Player;
                var aim = player.Forward;
                door = engine.Spatial.PickVoxel(new(world.Session, player.Eyes, aim, 16));
                Assert.True(door.Present);
                Assert.InRange(door.Distance, 1.5, 2);
                List<BallHit> hits = [];
                powder.OnHit += hits.Add;
                var input = new CountryWeaponInput(game);
                input.Press(KeyboardControl.KeyU);
                Advance(game, 3);
                Assert.Empty(hits);
                Assert.Empty(world.Strikes.Shots.ToArray());
                // The shot crosses the door and case before this frame draws
                // the gun. The glint must still start at the visible muzzle.
                input.Press(steps: 9);
                Assert.False(world.Armory.CarbineLoaded);
                Assert.Equal(24, world.Armory.ReserveCarbine);
                Assert.Empty(world.Strikes.Shots.ToArray());
                Assert.True(hits.Count >= 2);
                var smoke = engine.PowderSmoke.Read().ToArray();
                Assert.NotEmpty(smoke);
                Assert.Equal(smoke[0].At, game.CountryArms!.Ball!.TrailStart);
                Assert.Equal(hits.Count, game.CountryArms.Ball.Impacts);
                Assert.Equal(ShotMaterial.Wood, hits[0].Material);
                Assert.InRange(hits[0].ExitDistance, .24f, .3f);
                Assert.True(hits[0].Removed >= 6);
                Assert.True(Vector3.Distance(door.Point, hits[0].At) < .002f);
                Assert.Equal(1f, hits[0].Force);
                Assert.InRange(hits[1].Force, .1f, .95f);
                Assert.True(Vector3.Dot(world.Cargo.Save()[3].Velocity, aim) > .3f);
                Assert.True(world.Land.IsVoxelCleared((int)door.VoxelX, (int)door.VoxelY, (int)door.VoxelZ));
                Assert.Single(world.Blows.Entries, e => e.Outcome == ChaosStrikeOutcome.HitBody);
                Assert.NotNull(powder.LastEnd);
                Assert.Equal(EndedOn.Wall, powder.LastEnd.Value.On);
                Assert.True(powder.LastEnd.Value.Shot.Attack.Force < hits[1].Force);
                Assert.NotNull(powder.LastEnd.Value.Wall);
                ground = powder.LastEnd.Value.Wall.Value;
                Assert.Equal(ShotMaterial.Masonry, hits[^1].Material);
                Assert.Equal(1, hits[^1].Removed);
                Advance(game, 40);
                game.Shutdown();
            }
            using var resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            Assert.True(resumed.World.Land.IsVoxelCleared((int)door.VoxelX, (int)door.VoxelY, (int)door.VoxelZ));
            Assert.True(resumed.World.Cargo.Save()[3].Damage > 0);
            Assert.True(resumed.RangeDebug.RepairDoor().Succeeded);
            Assert.False(resumed.World.Land.IsVoxelCleared((int)door.VoxelX, (int)door.VoxelY, (int)door.VoxelZ));
            Assert.True(resumed.World.Land.IsVoxelCleared((int)ground.VoxelX, (int)ground.VoxelY, (int)ground.VoxelZ));
            var repaired = engine.Spatial.PickVoxel(new(resumed.World.Session, resumed.Player.Eyes, resumed.Player.Forward, 16));
            Assert.Equal(door.VoxelZ, repaired.VoxelZ);
            Assert.Equal(door.Distance, repaired.Distance, .02);
        });
    }

    [Fact]
    public void Through_two_walls_flight_takes_time_and_the_one_wound_has_less_force()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.GoTo("range");
            game.Start();
            var world = game.World;
            var player = game.Player;
            var soldier = world.Range.EastSoldier;
            Advance(game, 6);
            player.LookAt(world.Roster.StandingOf(soldier).Middle);
            Advance(game, 1);
            double health = world.HealthOf(soldier);
            // Real boards in the voxel field, separated by open air.
            var wall = new List<(int, int, int, ushort)>();
            var origin = world.CurrentOrigin;
            foreach (float along in new[] { 6f, 20f })
            {
                Vector3 point = player.Eyes + player.Forward * along;
                int x = (int)Math.Floor((point.X + origin.X) * 8);
                int y = (int)Math.Floor(point.Y * 8);
                int z = (int)Math.Floor((point.Z + origin.Z) * 8);
                for (int row = -2; row <= 2; row++)
                for (int col = -2; col <= 2; col++)
                    wall.Add((x, y + row, z + col, (ushort)ChaosStructureSlot.TimberBeam));
            }
            game.Country.ApplyExternalEdits(wall.ToArray());
            Advance(game, 5);
            // Separate the two impacts and the wound across three ticks.
            world.Weapons.SetField(WeaponIds.Carbine, "speed", 720);
            world.Armory.Select("carbine");
            world.Blows.Clear();
            var input = new CountryWeaponInput(game);
            input.Press(KeyboardControl.KeyU);
            Advance(game, 5);
            Assert.Equal(health, world.HealthOf(soldier));
            Assert.True(world.Strikes.Shots.Length > 0);
            Advance(game, 1);
            Assert.Equal(1, world.Powder.Hits);
            Assert.Equal(health, world.HealthOf(soldier));
            Advance(game, 1);
            Assert.Equal(2, world.Powder.Hits);
            Assert.Equal(health, world.HealthOf(soldier));
            Advance(game, 4);
            var ended = world.Powder.LastEnd;
            Assert.NotNull(ended);
            Assert.Equal(EndedOn.Somebody, ended.Value.On);
            Assert.Equal(soldier, ended.Value.Who);
            float force = ended.Value.Shot.Attack.Force;
            Assert.InRange(force, .5f, .8f);
            Assert.Equal(health - world.Weapons.Get(WeaponIds.Carbine).Damage * force, world.HealthOf(soldier), 4);
            Assert.Single(world.Blows.Entries, e => e.Outcome == ChaosStrikeOutcome.HitActor);
            Assert.Empty(world.Strikes.Shots.ToArray());
            Assert.False(world.Armory.CarbineLoaded);
        });
    }

    [Fact]
    public void Slow_weak_shot_stops_in_wood_without_kicking_the_case()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("penetration");
            var world = game.World;
            Advance(game, 36);
            world.Weapons.SetField(WeaponIds.Carbine, "speed", 20);
            world.Weapons.SetField(WeaponIds.Carbine, "penetration", .5);
            var input = new CountryWeaponInput(game);
            input.Press(KeyboardControl.KeyU);
            Advance(game, 9);
            Assert.Null(world.Powder.LastHit);
            Assert.NotEmpty(world.Strikes.Shots.ToArray());
            Advance(game, 28);
            Assert.Equal(1, world.Powder.Hits);
            Assert.Equal(0f, world.Powder.LastHit?.ExitDistance);
            Assert.Equal(0, world.Cargo.Save()[3].Damage);
            Assert.Equal(EndedOn.Wall, world.Powder.LastEnd?.On);
            Assert.Empty(world.Strikes.Shots.ToArray());
            Assert.DoesNotContain(world.Blows.Entries, e => e.Outcome == ChaosStrikeOutcome.HitBody);
        });
    }

    [Fact]
    public void Range_menu_runs_case_impacts_the_old_hotkeys_do_nothing_and_split_cargo_stays_gone()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var store = new InMemorySaveStore();
            using (var game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                game.Start();
                var world = game.World;
                var input = new CountryWeaponInput(game);
                Advance(game, 8);
                var menu = new MenuDebugModule(() => [game.RangeDebug.BuildRangePage(), game.WorldPage(), ChaosProduct.StudiesPage()]);
                string travel = menu.Data("world").Message;
                foreach (string command in new[] { "chaos.fly", "chaos.weather", "chaos.trees", "chaos.grass", "chaos.goto" })
                    Assert.Contains(command, travel);
                Assert.Contains("chaos.goto latch", menu.Data("studies").Message);
                string json = menu.Data("range").Message;
                foreach (string command in new[] { "chaos.goto powder", "chaos.goto penetration", "chaos.goto impacts",
                    "chaos.blast", "range.repair", "range.smoke", "range.streak true", "range.set carbine penetration", "range.set carbine impulse" })
                    Assert.Contains(command, json);
                game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, 1, 60, 1, 0, 1.0 / 60), [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.ShiftLeft, Edge = InputEdge.Pressed },
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyB, Edge = InputEdge.Pressed }
                ]));
                Assert.False(world.Land.HasVoxelEdits);
                Assert.Equal("carbine", world.Armory.Selected);
                game.GoTo("powder");
                Advance(game, 40);
                game.RangeDebug.SetStreak(false);
                game.RangeDebug.SetSmoke(0);
                game.RangeDebug.SetWeaponField(WeaponIds.Carbine, "impulse", 0);
                input.Press(KeyboardControl.KeyU);
                input.Advance(52);
                Assert.Empty(engine.PowderSmoke.Read().ToArray());
                Assert.Null(game.CountryArms!.Ball!.TrailStart);
                Assert.True(world.Cargo.Save()[0].Damage > 0);
                Assert.DoesNotContain(world.Blows.Entries, e => e.Summary.Contains("split"));
                Assert.True(game.RangeDebug.Restock().Succeeded);
                game.RangeDebug.SetStreak(true);
                game.RangeDebug.SetSmoke(100);
                input.Press(KeyboardControl.KeyU);
                input.Advance(11);
                Assert.NotEmpty(engine.PowderSmoke.Read().ToArray());
                Assert.NotNull(game.CountryArms.Ball.TrailStart);
                Assert.Contains(world.Blows.Entries, e => e.Outcome == ChaosStrikeOutcome.HitBody && e.Summary.Contains("split"));
                Advance(game, 280);
                Assert.False(world.Cargo.Cast(game.Player.Eyes, game.Player.Forward, 8).Hit);
                game.Shutdown();
            }
            using var resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            Advance(resumed, 3);
            Assert.False(resumed.World.Cargo.Cast(resumed.Player.Eyes, resumed.Player.Forward, 8).Hit);
            resumed.GoTo("powder");
            Advance(resumed, 3);
            Assert.True(resumed.World.Cargo.Cast(resumed.Player.Eyes, resumed.Player.Forward, 8).Hit);
        });
    }

    [Fact]
    public void All_four_guns_stop_on_masonry_with_one_chip_and_no_damage_behind_the_wall()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            var world = game.World;
            var land = world.Land;
            var town = land.Redgate;
            Vector3 offset = ChaosStructures.RotateQuarter(new(-24, 0, 8.06f), land.RedgateQuarterTurns);
            Vector3 aim = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            game.JumpToSite(town with { X = town.X + offset.X, Z = town.Z + offset.Z });
            game.Player.LookAt(game.Player.Eyes + aim);
            var input = new CountryWeaponInput(game);
            foreach (string item in new[] { "carbine", "pistol", "flint-pistol", "flint-rifle" })
            {
                world.Armory.Select(item);
                if (item == "flint-rifle")
                {
                    game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, 120, 60, 1, 0, 1.0 / 60), [
                        new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyC, Edge = InputEdge.Pressed }
                    ]));
                    Assert.True(game.Player.Crouched);
                }
                Advance(game, 36);
                var before = engine.Spatial.PickVoxel(new(world.Session, game.Player.Eyes, aim, 8));
                Assert.True(before.Present);
                input.Press(KeyboardControl.KeyU);
                Advance(game, 32);
                Assert.Equal(1, world.Powder.Hits);
                Assert.Equal(1, world.Powder.Removed);
                Assert.NotNull(world.Powder.LastHit);
                Assert.Equal(ShotMaterial.Masonry, world.Powder.LastHit.Value.Material);
                Assert.True(Vector3.Distance(world.Powder.LastHit.Value.At, before.Point) < .002f);
                Assert.Equal(EndedOn.Wall, world.Powder.LastEnd?.On);
                var after = engine.Spatial.PickVoxel(new(world.Session, game.Player.Eyes, aim, 8));
                Assert.True(after.Present);
                Assert.Equal(ChaosVoxelPitch.Medium, after.Distance - before.Distance, .001);
            }
        });
    }
}
