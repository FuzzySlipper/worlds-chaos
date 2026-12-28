using System.Numerics;
using System.Text.Json;
using Chaos.Field;
using Chaos.Range;
using Chaos.Saving;
using Rusty.Engine;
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
        a.OnAttackBegan(a.MeleeDeed(), table.Get(a.MeleeDeed()));
        Assert.False(a.IsReloading);
        table.SetField(WeaponIds.Carbine, "reload", 1);
        Assert.Null(a.BeginReload(table));
        a.Step(1);
        Assert.Equal(saved, a.CurrentReload);
        a.Step(5);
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
        a.OnAttackBegan(gun, table.Get(gun));
        Assert.Null(a.ReloadFor(gun));
        Assert.Equal(2, a.RevolverRounds);
        Assert.Equal(3, a.Cases);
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
        Assert.Equal("pistol", a.Handling.Showing);
    }

    [Fact]
    public void Shove_lag_is_step_independent_and_does_not_displace_aimed_sights()
    {
        HandResponse single = new(), split = new();
        foreach (var hands in new[] { single, split })
            hands.Impulse(4, new(.2f, 0, 0), -Vector3.UnitZ);
        single.Step(.05f);
        for (int i = 0; i < 3; i++) split.Step(1f / 60);
        Assert.True(Vector3.Distance(single.Offset, split.Offset) < 1e-6f);
        Assert.True(single.Offset.X < 0 && single.Offset.Y < 0);
        Transform ready = new(new(.1f, -.1f, -.3f), Quaternion.Identity, Vector3.One);
        Assert.Equal(ready, single.Apply(ready, 1));
        single.Step(.6f);
        Assert.True(single.Offset.Length() < .0001f);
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
            Assert.InRange(hands.Response.Offset.Y, -.032f, -.0001f);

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
