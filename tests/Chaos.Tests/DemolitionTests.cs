using System.Numerics;
using Chaos.Field;
using Chaos.Land;
using Chaos.Range;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using Xunit;

namespace Chaos.Tests;

public sealed class DemolitionTests
{
    private static void Advance(ChaosProduct game, int steps)
    {
        for (int i = 0; i < steps; i++) game.Step(default, 1f / 60f);
    }

    [Fact]
    public void Sledgehammer_crush_and_sweep_demolish_far_more_voxels_than_pickaxe_and_persist()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            var player = game.Player;
            ChaosLand land = world.Land;
            ChaosSite town = land.Redgate;

            Assert.True(game.CountryArms!.HasVisuals);

            Vector3 offset = ChaosStructures.RotateQuarter(new(-21.7f, 0, 8.06f), land.RedgateQuarterTurns);
            Vector3 direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            Vector3 along = ChaosStructures.RotateQuarter(Vector3.UnitZ, land.RedgateQuarterTurns);
            ChaosSite near = town with { X = town.X + offset.X, Z = town.Z + offset.Z };
            game.JumpToSite(near);
            player.LookAt(player.Eyes + direction);

            SpatialHit PickWall() => engine.Spatial.PickVoxel(new(world.Session, player.Eyes, direction, 4));
            SpatialHit wallBefore = PickWall();
            Assert.True(wallBefore.Present);

            CountryWeaponInput keys = new(game);

            // Baseline: 1 pickaxe strike on the masonry wall.
            keys.Press(KeyboardControl.Digit6);
            Advance(game, 34);
            Assert.Equal("pickaxe", world.Armory.Selected);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 42);
            MeleeContact? pickHit = world.Melee.Last;
            Assert.NotNull(pickHit);
            int pickRemoved = pickHit.Value.Removed;
            Assert.InRange(pickRemoved, 1, 5);

            // Step 2 m along the wall to fresh masonry, switch to 2H Sledgehammer via hotbar slot 7.
            ChaosSite fresh = near with { X = near.X + along.X * 2.0f, Z = near.Z + along.Z * 2.0f };
            game.JumpToSite(fresh);
            player.LookAt(player.Eyes + direction);
            SpatialHit freshWall = PickWall();
            Assert.True(freshWall.Present);

            keys.Press(KeyboardControl.Digit7);
            Advance(game, 34);
            Assert.Equal("sledgehammer", world.Armory.Selected);
            Assert.Equal(FieldItem.Sledgehammer, game.CountryArms.Showing);

            // Overhead crush (KeyU): contact at 0.72 s (~44 steps).
            world.Blows.Clear();
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 10);
            Assert.True(game.CountryArms.SledgeActive);
            Assert.Null(world.Melee.Last);
            Advance(game, 38);
            MeleeContact? crushHit = world.Melee.Last;
            Assert.NotNull(crushHit);
            Assert.Equal(WeaponIds.Sledgehammer, crushHit.Value.Deed);
            Assert.True(crushHit.Value.Removed >= pickRemoved * 3 && crushHit.Value.Removed >= 8,
                $"Expected sledgehammer crush to break far more cubes than pickaxe ({pickRemoved}), got {crushHit.Value.Removed}.");
            Assert.True(PickWall().Distance > freshWall.Distance + 0.25f);

            // Wait through recovery, then wide demolish sweep (Enter) at a slightly shifted angle.
            Advance(game, 45);
            Vector3 sweepDir = Vector3.Normalize(direction + along * 0.22f);
            player.LookAt(player.Eyes + sweepDir);
            keys.Press(KeyboardControl.Enter);
            Advance(game, 40);
            MeleeContact? sweepHit = world.Melee.Last;
            Assert.NotNull(sweepHit);
            Assert.Equal(WeaponIds.SledgehammerSweep, sweepHit.Value.Deed);
            Assert.True(sweepHit.Value.Removed >= 6, $"Expected sweep to demolish >= 6 cubes, got {sweepHit.Value.Removed}.");

            // Reload in place and verify the smashed wall hole persists.
            game.ReloadInPlace();
            SpatialHit afterReload = engine.Spatial.PickVoxel(new(game.World.Session, game.Player.Eyes, direction, 4));
            Assert.True(!afterReload.Present || afterReload.Distance > freshWall.Distance + 0.25f);
        });
    }

    [Fact]
    public void Sledgehammer_shatters_loose_wharf_crate_in_one_blow()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("impacts");
            ChaosWorld world = game.World;
            CountryWeaponInput keys = new(game);

            keys.Press(KeyboardControl.Digit7);
            Advance(game, 36);
            Assert.Equal("sledgehammer", world.Armory.Selected);

            int unbrokenBefore = world.Cargo.Save().Count(c => c.Damage < 2f);
            Assert.True(unbrokenBefore >= 3);

            keys.Press(KeyboardControl.KeyU);
            Advance(game, 50);

            MeleeContact? hit = world.Melee.Last;
            Assert.NotNull(hit);
            Assert.True(hit.Value.Loose);
            int unbrokenAfter = world.Cargo.Save().Count(c => c.Damage < 2f);
            Assert.Equal(unbrokenBefore - 1, unbrokenAfter);
        });
    }

    [Fact]
    public void Iron_bomb_consumes_at_release_blasts_persistent_crater_damages_crates_and_drops_to_fists_when_empty()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            CountryWeaponInput keys = new(game);

            Assert.True(game.CountryArms!.HasVisuals);
            Assert.Equal(ChaosGoods.StartingBombs, world.PlayerItemCount(ChaosGoods.Bomb.Id));

            // Select iron bomb via hotbar slot 8.
            keys.Press(KeyboardControl.Digit8);
            Advance(game, 34);
            Assert.Equal("bomb", world.Armory.Selected);
            Assert.Equal(FieldItem.Bomb, game.CountryArms.Showing);

            // Cancel throw mid-windup by switching to carbine: bomb must NOT be spent.
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 10);
            Assert.True(world.Bombs.WindingUp);
            keys.Press(KeyboardControl.Digit1);
            Advance(game, 30);
            Assert.False(world.Bombs.WindingUp);
            Assert.Equal(0, world.Bombs.ActiveCount);
            Assert.Equal(ChaosGoods.StartingBombs, world.PlayerItemCount(ChaosGoods.Bomb.Id));

            // Go to Northbank wharf so the short lob blasts both the dock voxels and loose wooden crates.
            game.GoTo("impacts");
            keys.Press(KeyboardControl.Digit8);
            Advance(game, 34);
            Assert.Equal("bomb", world.Armory.Selected);

            int unbrokenBefore = world.Cargo.Save().Count(c => c.Damage < 2f);
            world.Blows.Clear();

            // Short lob (Enter): releases at 19/30 s (~38 frames), 1.5 s fuse (~90 frames).
            keys.Press(KeyboardControl.Enter);
            Advance(game, 20);
            Assert.True(world.Bombs.WindingUp);
            Assert.True(game.CountryArms.BombThrowActive);
            Assert.Equal(ChaosGoods.StartingBombs, world.PlayerItemCount(ChaosGoods.Bomb.Id));

            Advance(game, 24); // past 0.633 s release
            Assert.False(world.Bombs.WindingUp);
            Assert.Equal(1, world.Bombs.ActiveCount);
            Assert.Equal(ChaosGoods.StartingBombs - 1, world.PlayerItemCount(ChaosGoods.Bomb.Id));

            // Step through the 1.5 s fuse until detonation.
            Advance(game, 110);
            Assert.Equal(0, world.Bombs.ActiveCount);
            BombDetonation? blast = world.Bombs.LastDetonation;
            Assert.NotNull(blast);
            Assert.True(blast.Value.RemovedVoxels >= 80, $"Expected large voxel blast (>= 80 cubes), got {blast.Value.RemovedVoxels}.");
            Assert.True(world.Land.HasVoxelEdits);
            int unbrokenAfter = world.Cargo.Save().Count(c => c.Damage < 2f);
            Assert.True(unbrokenAfter < unbrokenBefore, "Expected bomb blast to shatter nearby wharf crates.");
            Assert.Contains(world.Blows.Entries, e => e.Weapon == WeaponIds.BombThrow && e.Outcome == ChaosStrikeOutcome.CutVoxels);

            // Spend down to 1 bomb, throw the final one -> armory must auto-drop to fists and slot 8 refuses.
            Assert.True(world.ConsumePlayerItem(ChaosGoods.Bomb, world.PlayerItemCount(ChaosGoods.Bomb.Id) - 1));
            Assert.Equal(1ul, world.PlayerItemCount(ChaosGoods.Bomb.Id));
            Advance(game, 30);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 44);
            Assert.Equal(0ul, world.PlayerItemCount(ChaosGoods.Bomb.Id));
            Assert.Equal("fists", world.Armory.Selected);
            Assert.NotNull(world.PressHotbarSlot(8));
        });
    }

    [Fact]
    public void In_flight_iron_bomb_survives_save_and_reload_then_detonates()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            CountryWeaponInput keys = new(game);

            keys.Press(KeyboardControl.Digit8);
            Advance(game, 34);
            // Aim slightly down at open ground ahead in Redgate so the bomb bounces nearby.
            game.Player.LookBy(0, -18f);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 44); // released and mid-flight (~0.1 s into 2.0 s fuse)
            Assert.Equal(1, game.World.Bombs.ActiveCount);
            Assert.Null(game.World.Bombs.LastDetonation);

            game.ReloadInPlace();
            Assert.Equal(1, game.World.Bombs.ActiveCount);
            Assert.Equal(1, game.World.Blasts.Lit.Length);
            Assert.True(game.World.Blasts.Lit[0].Number > 0);

            // Step through remaining fuse after reload.
            Advance(game, 130);
            Assert.Equal(0, game.World.Bombs.ActiveCount);
            Assert.Equal(1, game.World.Blasts.Count);
            BombDetonation? blast = game.World.Bombs.LastDetonation;
            Assert.NotNull(blast);
            Assert.True(blast.Value.RemovedVoxels >= 80, $"Expected restored bomb to carve crater >= 80 cubes, got {blast.Value.RemovedVoxels}.");
        });
    }

    [Fact]
    public void Sledgehammer_and_bomb_load_cleanly_in_cottage_studies()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();

            game.GoTo("sledgehammer");
            Assert.NotNull(game.Sledge);
            Advance(game, 5);

            game.GoTo("bomb");
            Assert.NotNull(game.HandAction);
            Advance(game, 5);
        });
    }
}
