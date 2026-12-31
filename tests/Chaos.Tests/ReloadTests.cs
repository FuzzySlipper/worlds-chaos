using System.Numerics;
using System.Text.Json;
using Chaos.Field;
using Chaos.Player;
using Chaos.Range;
using Chaos.Saving;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using RustyWorlds.Moving;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class ReloadTests
{
    private static ChaosArmory RoundTrip(ChaosArmory armory)
    {
        var options = ChaosSavedGame.JsonOptions;
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(armory.Save(), options);
        return new(JsonSerializer.Deserialize<ArmorySave>(bytes, options));
    }

    [Theory]
    [InlineData("carbine")]
    [InlineData("flint-pistol")]
    [InlineData("flint-rifle")]
    [InlineData("pistol")]
    public void Each_stage_survives_holstering_and_saving_and_spends_once(string item)
    {
        ChaosWeaponTable table = new();
        ChaosArmory armory = new(new(Selected: item));
        string gun = armory.PrimaryDeed();
        armory.SetLoadedAndReserve(gun, 0, 8);
        ChaosArmory uninterrupted = new(armory.Save());
        Assert.Null(uninterrupted.BeginReload(table));
        uninterrupted.Step(20);

        Assert.Null(armory.BeginReload(table));
        HashSet<ReloadStage> seen = [];
        for (int i = 0; i < 1000 && armory.IsReloading; i++)
        {
            armory.Step(1f / 60);
            if (armory.CurrentReload is not { } work || !seen.Add(work.Stage)) continue;

            armory.Select("sword");
            armory.Step(3);
            Assert.False(armory.IsReloading);
            if (work.Stage == ReloadStage.Close) work = work with { Latched = true };
            armory = RoundTrip(armory);
            Assert.Equal(work, armory.ReloadFor(gun));
            armory.Select(item);
            Assert.Contains("resume", armory.ResumeHint);
            Assert.Null(armory.BeginReload(table));
            armory.Step(.4f); // draw is over but the support hand is still returning
            Assert.Equal(work, armory.CurrentReload);
            armory.Step(.1f);
            armory = RoundTrip(armory);
            Assert.True(armory.IsReloading);
            Assert.Equal(work.Elapsed, armory.CurrentReload!.Value.Elapsed, 5);
        }
        Assert.Equal(item switch { "pistol" => 3, "carbine" => 6, _ => 7 }, seen.Count);
        Assert.Equal(uninterrupted.Save(), armory.Save());
    }

    [Fact]
    public void The_last_flint_cartridge_belongs_to_the_barrel_it_entered()
    {
        ChaosArmory a = new(new(Selected: "flint-rifle", FlintRifleLoaded: false, FlintPistolLoaded: false, ReserveFlint: 1));
        ChaosWeaponTable table = new();
        Assert.Null(a.BeginReload(table));
        a.Step(1);
        a.Select("flint-pistol");
        Assert.Null(a.BeginReload(table));
        a.Step(4);
        Assert.Equal(ReloadStage.Ram, a.CurrentReload?.Stage);
        Assert.Equal(0, a.ReserveFlint);
        a.Select("flint-rifle");
        a = RoundTrip(a);
        Assert.Contains("no reserve", a.ResumeHint);
        Assert.NotNull(a.BeginReload(table));
        a.Select("flint-pistol");
        Assert.False(a.CanBegin(WeaponIds.FlintPistol, out var reason));
        Assert.Contains("resume", reason);
        Assert.Null(a.BeginReload(table));
        a.Step(12);
        Assert.True(a.FlintPistolLoaded);
        Assert.False(a.FlintRifleLoaded);
        Assert.Equal(0, a.ReserveFlint);
        a.Restock();
        Assert.Null(a.ReloadFor(WeaponIds.FlintRifle));
    }

    [Fact]
    public void A_paused_charge_survives_a_bash_and_a_change_to_reload_tuning()
    {
        ChaosArmory a = new(new(CarbineLoaded: false));
        ChaosWeaponTable table = new();
        Assert.Null(a.BeginReload(table));
        a.Step(3);
        var saved = a.CurrentReload;
        var bash = table.Get(a.MeleeDeed());
        var doing = new Doing();
        doing.Begin(new BlowTimes(bash.WindUp, bash.Lasts, bash.Recovery));
        a.OnAttackBegan(bash.Id, 0);
        Assert.False(a.IsReloading);
        table.SetField(WeaponIds.Carbine, "reload", 1);
        Assert.Null(a.BeginReload(table));
        void Advance(int count)
        {
            for (int i = 0; i < count; i++)
            {
                a.Step(1f / 60, doing);
                for (float left = 1f / 60; left > 0;) left = doing.Step(left).Left;
            }
        }
        Advance(60);
        Assert.Equal(saved, a.CurrentReload);
        Advance(18); // The bash takes 1.10 s, followed by the .14 s regrip.
        Assert.Equal(3.06, a.ReloadElapsed, 4);
        Advance(300);
        Assert.True(a.CarbineLoaded);
        Assert.Equal(23, a.ReserveCarbine);
    }

    [Fact]
    public void Regrip_finishes_before_the_seating_cue_and_early_fire_uses_only_present_rounds()
    {
        ChaosArmory a = new(new(Selected: "pistol", RevolverRounds: 1, ReserveRevolver: 2));
        ChaosWeaponTable table = new();
        const string gun = WeaponIds.Revolver;
        Assert.Null(a.BeginReload(table));
        a.Step(table.Get(gun).ReloadSeconds * GunReload.Seat / GunReload.CylinderDuration - .005f);
        a.CancelReload();
        Assert.False(a.CanBegin(gun, out _));
        Assert.Null(a.BeginReload(table));
        a.Step(.13f);
        Assert.Equal(0, a.RevolverRounds);
        a.Step(.02f);
        a.CancelReload();
        Assert.Equal(3, a.RevolverRounds);
        Assert.Equal(0, a.ReserveRevolver);
        Assert.True(a.CanBegin(gun, out _));
        a.OnAttackBegan(gun, 0);
        Assert.Null(a.ReloadFor(gun));
        Assert.Equal(2, a.RevolverRounds);
        Assert.Equal(3, a.Cases);
    }

    [Fact]
    public void Loading_partway_through_a_regrip_preserves_the_seating_boundary()
    {
        ChaosArmory gun = new(new(Selected: "pistol", RevolverRounds: 1, ReserveRevolver: 2));
        var table = new ChaosWeaponTable();
        float seat = table.Get(WeaponIds.Revolver).ReloadSeconds * GunReload.Seat / GunReload.CylinderDuration;
        Assert.Null(gun.BeginReload(table));
        gun.Step(seat - .005f);
        gun.CancelReload();
        Assert.Null(gun.BeginReload(table));
        gun.Step(.09f);
        Assert.Equal(HeldPhase.Regripping, gun.Grips.Sample(Hands.Right).Phase);
        var loaded = RoundTrip(gun);
        Assert.Equal(gun.Grips.State, loaded.Grips.State);
        loaded.Step(.054f);
        Assert.Equal(0, loaded.RevolverRounds);
        loaded.Step(.002f);
        Assert.Equal(3, loaded.RevolverRounds);
        Assert.Equal(0, loaded.ReserveRevolver);
        gun.Step(.056f);
        Assert.Equal(gun.ReloadElapsed, loaded.ReloadElapsed, 5);
        Assert.Equal(gun.Chamber, loaded.Chamber);
        loaded = RoundTrip(loaded);
        loaded.Step(5);
        Assert.Equal(3, loaded.RevolverRounds);
        Assert.Equal(gun.Chamber, loaded.Chamber);
    }

    [Theory]
    [InlineData(KeyZ, false, WeaponIds.CarbineBayonet)]
    [InlineData(KeyZ, true, WeaponIds.CarbineStock)]
    [InlineData(Digit4, false, WeaponIds.FlintRifleBayonet)]
    [InlineData(Digit4, true, WeaponIds.FlintRifleStock)]
    public void Buffered_melee_uses_the_bayonet_at_the_end_of_the_draw(
        KeyboardControl draw, bool initiallyMounted, string expected)
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new CountryWeaponInput(game);
            var world = game.World;
            var armory = world.Armory;
            input.Press(steps: 10);
            input.Press(Digit2, 30);
            Assert.Equal("pistol", armory.Selected);
            input.Press(draw, 3);
            if (initiallyMounted) input.Press(KeyO);
            input.Press(Enter);
            input.Press(KeyO);
            Assert.False(armory.Grips.Sample(Hands.Right).IsDrawn);
            Assert.False(world.DoingOf(world.Player).IsActing);

            input.Press(steps: 19);
            Assert.Equal(expected, world.DoingOf(world.Player).Of(Hands.Right).Attack?.Name);
            input.Press(steps: 90);
            Assert.Equal(expected, Assert.Single(world.Blows.Entries).Weapon);
        });
    }

    [Fact]
    public void Changing_selection_discards_early_pulls_and_a_paused_draw_survives_loading()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new CountryWeaponInput(game);
            input.Press(steps: 10);
            var armory = game.World.Armory;
            input.Press(KeyX, 4);
            var first = armory.Grips.State;
            input.Press(KeyU, 0);
            input.Press(KeyZ, 0);
            Assert.Equal(first.Right.Lowered, armory.Grips.State.Right.Lowered);
            Assert.Equal(HeldPhase.Raising, armory.Grips.State.Right.Phase);
            input.Press(KeyU, 1);
            input.Press(KeyX, 10);
            Assert.Equal("pistol", armory.Grips.ShownOf(Hands.Right));
            Assert.Equal(HeldPhase.Raising, armory.Grips.State.Right.Phase);
            input.Press(steps: 40);
            Assert.True(armory.CarbineLoaded);
            Assert.Equal(6, armory.RevolverRounds);
            input.Press(Digit1, 12);
            var midway = armory.Grips.State;
            var bar = game.World.Hotbar.Save();
            input.Press(KeyU, 0);
            input.Press(steps: 0);
            Assert.Equal(midway, armory.Grips.State);
            game.ReloadInPlace();
            armory = game.World.Armory;
            Assert.Equal(midway, armory.Grips.State);
            Assert.Equal(bar.Places, game.World.Hotbar.Save().Places);
            Assert.Equal(bar.Chosen, game.World.Hotbar.Chosen);
            input.Press(steps: 50);
            Assert.True(armory.CarbineLoaded);
            Assert.Equal(6, armory.RevolverRounds);
            Assert.True(armory.Grips.Sample(Hands.Right).IsReady);

            input.Press(KeyX);
            input.Press(KeyU);
            game.Pause();
            var paused = armory.Grips.State;
            input.Press(steps: 50);
            Assert.Equal(paused, armory.Grips.State);
            game.Resume();
            input.Press(steps: 60);
            Assert.True(armory.CarbineLoaded);
            Assert.Equal(6, armory.RevolverRounds);
        });
    }

    [Fact]
    public void Reload_waits_out_the_shot_even_after_a_save_and_stagger_pauses_the_work()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new CountryWeaponInput(game);
            input.Press(steps: 8);
            input.Press(KeyU);
            input.Press(KeyR, 33);
            var a = game.World.Armory;
            Assert.True(a.Grips.IsWorking);
            Assert.True(a.Grips.State.Right.WorkDelay > 0);
            Assert.Equal(0, a.ReloadElapsed);
            game.ReloadInPlace();
            var w = game.World;
            a = w.Armory;
            input.Press(steps: 13);
            Assert.Equal(0, a.ReloadElapsed);
            input.Press(steps: 1);
            Assert.InRange(a.ReloadElapsed, .0149f, .0151f);
            input.Press(steps: 126);
            var ram = a.CurrentReload;
            Assert.Equal(ReloadStage.Ram, ram?.Stage);
            w.DoingOf(w.Player).Takes(HitDoes.Stagger, default, new ReelValues { Staggers = .4f });
            input.Press(steps: 45);
            Assert.False(a.IsReloading);
            Assert.False(a.Grips.IsWorking);
            Assert.Equal(ram, a.ReloadFor(WeaponIds.Carbine));
            input.Press(KeyR, 320);
            Assert.True(a.CarbineLoaded);
            Assert.Equal(23, a.ReserveCarbine);
        });
    }

    [Fact]
    public void A_save_from_before_staged_reloads_keeps_ammunition_and_brass()
    {
        var old = JsonSerializer.Deserialize<ArmorySave>("""{"Selected":"pistol","RevolverRounds":2,"RevolverHasCases":true}""",
            ChaosSavedGame.JsonOptions);
        ChaosArmory a = new(old);
        Assert.Equal(2, a.RevolverRounds);
        Assert.Equal(6, a.Cases);
        Assert.False(a.IsReloading);
        Assert.Equal("pistol", a.Grips.ShownOf(Hands.Right));
    }

    [Fact]
    public void Shove_lag_is_step_independent_and_does_not_displace_aimed_sights()
    {
        ChaosBodyMotion single = new(), split = new();
        MoveStep landAndShoveSingle = new()
        {
            Grounded = true,
            Landed = true,
            LandingSpeed = 4f,
            Shoved = .2f,
            ShovedDisplacement = new(.2f, 0, 0),
        };
        MoveStep landAndShoveSplitFirst = landAndShoveSingle with { Shoved = .2f / 3f, ShovedDisplacement = new(.2f / 3f, 0, 0) };
        MoveStep shoveSplitRest = new() { Grounded = true, Shoved = .2f / 3f, ShovedDisplacement = new(.2f / 3f, 0, 0) };
        MoveStep still = new() { Grounded = true };

        single.Step(in landAndShoveSingle, 4.5f, 7.2f, .05f, default, -Vector3.UnitZ);
        split.Step(in landAndShoveSplitFirst, 4.5f, 7.2f, 1f / 60f, default, -Vector3.UnitZ);
        for (int i = 0; i < 2; i++)
            split.Step(in shoveSplitRest, 4.5f, 7.2f, 1f / 60f, default, -Vector3.UnitZ);

        Assert.True(Vector3.Distance(single.RightHand.Position, split.RightHand.Position) < 1e-5f,
            $"Single {single.RightHand.Position} vs split {split.RightHand.Position}");
        Assert.True(single.RightHand.Position.X < 0 && single.RightHand.Position.Y < 0,
            $"Expected inertial shove lag (-X, -Y), got {single.RightHand.Position}");
        // Worlds' HeadBob landing curve starts cleanly at 0 on the touchdown frame (zero snap) and dips on subsequent ticks.
        Assert.True(split.ViewOffset.LocalPosition.Y < -.001f,
            $"Expected shared eye landing dip in default Small after landing, got {split.ViewOffset.LocalPosition}");

        // Forward (-Z) and backward (+Z) shoves with forward = -UnitZ must strictly oppose the push direction.
        ChaosBodyMotion pushedBack = new(), pushedForward = new();
        pushedBack.SetAmounts(pushedBack.Amounts with { IdleBreath = 0f });
        pushedForward.SetAmounts(pushedForward.Amounts with { IdleBreath = 0f });
        MoveStep backStep = new() { Grounded = true, Shoved = .2f, ShovedDisplacement = new(0, 0, .2f) };
        MoveStep fwdStep = new() { Grounded = true, Shoved = .2f, ShovedDisplacement = new(0, 0, -.2f) };
        pushedBack.Step(in backStep, 4.5f, 7.2f, .05f, default, -Vector3.UnitZ);
        pushedForward.Step(in fwdStep, 4.5f, 7.2f, .05f, default, -Vector3.UnitZ);
        Assert.True(pushedBack.RightHand.Position.Z < -.005f,
            $"Backward shove (+Z) must lag hands forward (-Z), got {pushedBack.RightHand.Position}");
        Assert.True(pushedForward.RightHand.Position.Z > .005f,
            $"Forward shove (-Z) must lag hands backward (+Z), got {pushedForward.RightHand.Position}");
        Assert.Equal(-pushedBack.RightHand.Position.Z, pushedForward.RightHand.Position.Z, 5);

        Transform ready = new(new(.1f, -.1f, -.3f), Quaternion.Identity, Vector3.One);
        Assert.Equal(ready, ChaosBodyMotion.ApplyHandOffset(ready, single.RightHand, aim: 1f));
        Assert.Equal(ready, ChaosBodyMotion.ApplyHandOffset(ready, pushedBack.RightHand, aim: 1f));

        single.SetAmounts(single.Amounts with { IdleBreath = 0f });
        single.Step(in still, 4.5f, 7.2f, .6f, default, -Vector3.UnitZ);
        Assert.True(single.RightHand.Position.Length() < .0001f);
    }

    [Fact]
    public void Country_draw_and_revolver_use_the_same_cylinder_at_eject_seat_and_interruptions()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            CountryWeaponInput input = new(game);
            var a = game.World.Armory;
            var hands = game.CountryArms!;
            Assert.True(hands.HasVisuals, hands.LoadWarning);
            var rig = hands.Revolver!;
            void CheckCylinder(int live, int brass, int reserve)
            {
                Assert.Equal(live, a.RevolverRounds);
                Assert.Equal(live, rig.Drum.Rounds);
                Assert.Equal(brass, a.Cases);
                Assert.Equal(brass, rig.Drum.Cases);
                Assert.Equal(reserve, a.ReserveRevolver);
            }
            input.Advance(6);
            input.Press(KeyX);
            input.Press(KeyU);
            CheckCylinder(6, 6, 36);
            input.Advance(55);
            CheckCylinder(5, 6, 36);

            input.Press(KeyR);
            input.Advance(50); // 0.85 seconds
            CheckCylinder(0, 0, 41);
            Assert.True(hands.LoaderVisible);
            Assert.Equal(a.CurrentReload!.Value.CurveTime, rig.Time);
            var empty = a.CurrentReload;
            input.Press(None, steps: 0);
            Assert.Equal(empty, a.CurrentReload);
            Assert.Equal(empty.Value.CurveTime, rig.Time);
            input.Press(KeyR);
            input.Advance(16);
            CheckCylinder(0, 0, 41);
            Assert.False(hands.Busy);
            input.Press(KeyZ);
            input.Advance(24);
            input.Press(KeyX);
            input.Press(KeyR);
            Assert.Equal(empty, a.CurrentReload);
            Assert.Equal(FieldItem.Carbine, hands.Showing);
            Assert.False(hands.LoaderVisible || hands.RevolverReloading);
            input.Advance(31);
            Assert.Equal(FieldItem.Pistol, hands.Showing);
            Assert.True(hands.LoaderVisible);
            Assert.Equal(a.CurrentReload!.Value.CurveTime, rig.Time);
            input.Advance(48); // about 1.70 seconds of actual work
            CheckCylinder(6, 6, 35);
            Assert.True(hands.LoaderVisible);
            Assert.All(rig.Left.Span[^6..].ToArray(), j => Assert.Equal(0, j.Scale));
            Assert.All(rig.Gun.Span[6..].ToArray(), j => Assert.Equal(1, j.Scale));
            input.Press(KeyR);
            input.Advance(18);
            CheckCylinder(6, 6, 35);
            input.Press(KeyR);
            input.Advance(12);
            Assert.True(a.CurrentReload?.Latched);
            Assert.False(hands.LoaderVisible);
            Assert.Equal(Quaternion.Identity, rig.Gun.Span[0].Rotation);
            input.Advance(58);
            Assert.False(a.IsReloading || hands.Busy);
            CheckCylinder(6, 6, 35);

            // A partial loader must have exactly the same holes filled at handoff.
            a.SetLoadedAndReserve(WeaponIds.Revolver, 0, 2);
            input.Press(KeyR);
            input.Advance(80);
            Assert.Equal(2, rig.Left.Span[^6..].ToArray().Count(j => j.Scale == 1));
            input.Advance(10);
            CheckCylinder(2, 2, 0);
            Assert.Equal(2, rig.Gun.Span[6..].ToArray().Count(j => j.Scale == 1));
            Assert.True(rig.Drum.HasCase((a.Chamber + 1) % 6));
            input.Press(KeyZ);
            input.Advance(24);
            Assert.False(hands.LoaderVisible || hands.Busy);
            Assert.Equal(ReloadStage.Close, a.ReloadFor(WeaponIds.Revolver)?.Stage);
            Assert.Equal(FieldItem.Carbine, hands.Showing);

            // Fire, swap during ignition and pull the new trigger before the
            // pistol rises. Each weapon should fire once, with no stale tool.
            input.Press(KeyU);
            input.Press(KeyX);
            input.Press(KeyU);
            input.Advance(58);
            Assert.False(a.CarbineLoaded);
            Assert.Equal(FieldItem.Pistol, hands.Showing);
            CheckCylinder(1, 2, 0);
            Assert.False(hands.LoaderVisible);
            Assert.Null(a.ReloadFor(WeaponIds.Revolver));
        });
    }

    [Fact]
    public void Country_hidden_steps_landing_and_resumed_carbine_reach_the_actual_hands()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store);
            game.Start();
            CountryWeaponInput input = new(game);
            var a = game.World.Armory;
            var hands = game.CountryArms!;
            Assert.True(hands.HasVisuals, hands.LoadWarning);
            input.Advance(6);
            game.Player.Jump();
            input.Advance(4);
            Assert.False(game.Player.Grounded);
            for (int i = 0; i < 120 && !game.Player.Grounded; i++) input.Press(None);
            Assert.True(game.Player.Grounded);
            Assert.InRange(game.BodyMotion.RightHand.Position.Y, -.032f, -.0001f);
            input.Advance(3);
            Assert.InRange(game.BodyMotion.ViewOffset.LocalPosition.Y, -.042f, -.0001f);

            input.Press(KeyU);
            input.Press(KeyR); // during recoil
            Assert.True(hands.CarbineFiring);
            Assert.False(hands.CarbineReloading);
            input.Advance(106);
            Assert.Equal(a.ReloadElapsed, hands.CarbineTime);
            game.ToggleFly(true);
            input.Advance(390);
            Assert.True(a.CarbineLoaded);
            Assert.False(hands.CarbineReloading || hands.CarbineSpent);
            game.ToggleFly(false);
            input.Advance(3);
            input.Press(KeyU);
            Assert.True(hands.CarbineFiring);
            Assert.False(a.CarbineLoaded);
            input.Advance(54);
            input.Press(KeyO);
            input.Advance(154);
            Assert.True(hands.BladeVisible);
            input.Press(KeyR);
            input.Advance(146);
            var work = a.CurrentReload;
            Assert.Equal(ReloadStage.Ram, work?.Stage);
            Assert.Equal(22, a.ReserveCarbine);
            game.Shutdown();

            using var resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            resumed.Start();
            CountryWeaponInput after = new(resumed);
            a = resumed.World.Armory;
            hands = resumed.CountryArms!;
            Assert.Equal(work, a.CurrentReload);
            after.Advance(3);
            Assert.True(hands.BladeVisible);
            Assert.True(hands.CarbineReloading);
            Assert.Equal(a.ReloadElapsed, hands.CarbineTime);
            after.Advance(275);
            Assert.False(hands.Busy);
            Assert.True(a.CarbineLoaded);
            Assert.Equal(22, a.ReserveCarbine);
        });
    }
}
