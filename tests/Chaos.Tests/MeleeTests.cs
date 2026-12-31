using System.Numerics;
using Chaos.Land;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine;
using Chaos.Range;

namespace Chaos.Tests;

public sealed class MeleeTests
{
    [Fact]
    public void Authored_motion_drives_the_blow_even_without_a_viewmodel()
    {
        foreach (var spec in new ChaosWeaponTable().All.Where(s => !s.IsShot && !WeaponIds.IsBomb(s.Id)))
        {
            var stroke = MeleeStroke.For(spec.Id);
            Assert.Equal(1, stroke.Way.Length(), .001);
            Assert.True(stroke.Impulse > 0);
            Assert.Equal(stroke.Way, spec.ToAttack().Way);
        }
        var fore = MeleeStroke.For(WeaponIds.SabreForehand);
        var back = MeleeStroke.For(WeaponIds.SabreBackhand);
        var pick = MeleeStroke.For(WeaponIds.Pickaxe);
        Assert.True(fore.Way.X < -.6f && back.Way.X > .6f);
        Assert.True(fore.InScene(Vector3.UnitX).Z < -.6f);
        Assert.True(MeleeStroke.For(WeaponIds.SabreThrust).Way.Z > .75f);
        Assert.True(pick.Way.Y < -.55f && pick.Impulse > fore.Impulse);
    }

    private static void Advance(ChaosProduct game, int steps)
    {
        for (int i = 0; i < steps; i++) game.Step(default, 1f / 60);
    }

    [Fact]
    public void Opposite_swings_strike_the_same_case_at_the_reticle_and_tumble_it_opposite_ways()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            var world = game.World;
            var player = game.Player;
            game.GoTo("impacts");
            CountryWeaponInput keys = new(game);
            Advance(game, 40);
            Vector3 right = Vector3.Normalize(Vector3.Cross(player.Forward, Vector3.UnitY));
            Vector3 Blow(float side)
            {
                var initial = world.Cargo.Save()[0];
                var ray = world.Cargo.Cast(player.Eyes, player.Forward, 2);
                Assert.True(ray.Hit);
                world.Blows.Clear();
                keys.Press(KeyboardControl.KeyU);
                Advance(game, 15);
                Assert.Null(world.Melee.Last);
                Advance(game, 4);
                var hit = world.Melee.Last;
                Assert.NotNull(hit);
                Assert.True(hit.Value.Loose);
                Assert.True(Vector3.Distance(hit.Value.Point, ray.Point) < .015f);
                Assert.True(Vector3.Dot(hit.Value.Impulse, right) * side > 5);
                Assert.Equal(0, hit.Value.Removed);
                var moving = world.Cargo.Save()[0];
                Assert.True(Vector3.Dot(moving.Velocity, right) * side > .3f);
                Assert.True(moving.Spin.Length() > 1);
                Assert.True(game.BodyMotion.RightHand.Position.LengthSquared() > 0);
                Advance(game, 44);
                Assert.Equal(ChaosStrikeOutcome.HitBody, Assert.Single(world.Blows.Entries).Outcome);
                Assert.True(Vector3.Dot(world.Cargo.Save()[0].Centre - initial.Centre, right) * side > .12f);
                return hit.Value.Point;
            }
            var point = Blow(-1);
            world.Cargo.ResetWharf();
            Advance(game, 40);
            Assert.True(Vector3.Distance(point, Blow(1)) < .015f);

            world.Cargo.ResetWharf();
            Advance(game, 28);
            keys.Press(KeyboardControl.Enter);
            Advance(game, 19);
            var thrust = world.Melee.Last;
            Assert.NotNull(thrust);
            Assert.True(thrust.Value.Loose);
            Assert.Equal(WeaponIds.SabreThrust, thrust.Value.Deed);
            Assert.True(Vector3.Dot(thrust.Value.Impulse, player.Forward) > 12f);
            Assert.True(Vector3.Distance(point, thrust.Value.Point) < .015f);
        });
    }

    [Fact]
    public void Pick_opens_the_aimed_wall_cell_once_and_the_breach_outlives_the_chunk()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            var world = game.World;
            var player = game.Player;
            var land = world.Land;
            var town = land.Redgate;
            var offset = ChaosStructures.RotateQuarter(new(-21.7f, 0, 8.06f), land.RedgateQuarterTurns);
            var direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            var near = town with { X = town.X + offset.X, Z = town.Z + offset.Z };
            game.JumpToSite(near);
            player.LookAt(player.Eyes + direction);
            world.Armory.Select("pickaxe");
            Advance(game, 34);
            SpatialHit Pick() => engine.Spatial.PickVoxel(new(world.Session, player.Eyes, direction, 4));
            var wall = Pick();
            Assert.True(wall.Present);
            Assert.InRange(wall.Distance, .6, 1.8);
            var keys = new CountryWeaponInput(game);
            world.Blows.Clear();
            // Start facing away. The view at contact, not at wind-up, selects the cell.
            player.LookAt(player.Eyes - direction);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 32);
            player.LookAt(player.Eyes + direction);
            Assert.Null(world.Melee.Last);
            Assert.False(land.HasVoxelEdits);
            Advance(game, 6);
            var hit = world.Melee.Last;
            Assert.NotNull(hit);
            Assert.InRange(hit.Value.Removed, 1, 4);
            Assert.InRange(world.Cargo.Count, 1, 6);
            Assert.True(hit.Value.Impulse.Y < -12f);
            Assert.True(Vector3.Distance(wall.Point, hit.Value.Point) < .02f);
            Assert.True(Pick().Distance > wall.Distance + .1);
            Advance(game, 52);
            Assert.Equal(ChaosStrikeOutcome.CutVoxels, Assert.Single(world.Blows.Entries).Outcome);
            game.JumpToSite(land.Northbank);
            Advance(game, 2);
            game.JumpToSite(near);
            Advance(game, 2);
            Assert.True(Pick().Distance > wall.Distance + .1);
        });
    }

    [Fact]
    public void Loose_cargo_blocks_the_cut_and_the_actual_wood_under_it_can_be_carved_and_saved()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var store = new InMemorySaveStore();
            CaseState[] cargo;
            SpatialHit wood;
            using (var game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                game.Start();
                game.GoTo("impacts");
                Advance(game, 40);
                var world = game.World;
                var player = game.Player;
                var target = world.Cargo.Target;
                Vector3 centre = game.Country.LocalFromWorld(target.X, target.Y, target.Z);
                player.LookAt(centre - .18f * Vector3.UnitY);
                Assert.True(world.Cargo.Cast(player.Eyes, player.Forward, 2).Hit);
                Assert.True(engine.Spatial.PickVoxel(new(world.Session, player.Eyes, player.Forward, 2)).Present);

                // The sabre must stop on the case, even when the player
                // holds the crosshair on the wood behind it through recovery.
                var keys = new CountryWeaponInput(game);
                keys.Press(KeyboardControl.KeyU);
                Advance(game, 17);
                Assert.True(world.Melee.Last?.Loose);
                Assert.True(world.Cargo.Save()[0].Velocity.Length() > .1f);
                Advance(game, 54);
                Assert.False(world.Land.HasVoxelEdits);

                player.LookAt(centre - .72f * Vector3.UnitY);
                wood = engine.Spatial.PickVoxel(new(world.Session, player.Eyes, player.Forward, 2));
                Assert.True(wood.Present);
                keys.Press(KeyboardControl.KeyU);
                Advance(game, 20);
                var contact = world.Melee.Last;
                Assert.NotNull(contact);
                Assert.True(Vector3.Distance(contact.Value.Point, wood.Point) < .02f);
                Assert.InRange(contact.Value.Removed, 1, 3);
                Assert.True(world.Land.IsVoxelCleared((int)wood.VoxelX, (int)wood.VoxelY, (int)wood.VoxelZ));
                Advance(game, 40);
                cargo = world.Cargo.Save();
                game.Shutdown();
            }
            using var loaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            Assert.Equal(cargo, loaded.World.Cargo.Save());
            Assert.True(loaded.World.Land.IsVoxelCleared((int)wood.VoxelX, (int)wood.VoxelY, (int)wood.VoxelZ));
        });
    }

    [Fact]
    public void Stone_checks_the_sabre_but_an_out_of_reach_swing_does_nothing()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            var world = game.World;
            var player = game.Player;
            var land = world.Land;
            var town = land.Redgate;
            var direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            void Stand(float x)
            {
                var offset = ChaosStructures.RotateQuarter(new(x, 0, 8.06f), land.RedgateQuarterTurns);
                game.JumpToSite(town with { X = town.X + offset.X, Z = town.Z + offset.Z });
                player.LookAt(player.Eyes + direction);
                Advance(game, 32);
            }
            var keys = new CountryWeaponInput(game);
            world.Armory.Select("sword");
            Stand(-24);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 55);
            Assert.Null(world.Melee.Last);
            Assert.Equal(0, world.Cargo.Count);
            Stand(-21.7f);
            world.Blows.Clear();
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 23);
            Assert.Equal(ChaosStrikeOutcome.Wall, Assert.Single(world.Blows.Entries).Outcome);
            Assert.Equal(0, world.Melee.Last?.Removed);
            Assert.False(land.HasVoxelEdits);
            Assert.True(game.BodyMotion.RightHand.Position.LengthSquared() > 0);
        });
    }
}
