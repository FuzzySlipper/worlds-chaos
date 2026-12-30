using System.Numerics;
using Chaos.Field;
using Chaos.Range;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using static Chaos.World.ChaosSpells;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class IndependentHandsTests
{
    private sealed class Play(ChaosProduct game)
    {
        private ulong tick;
        internal static ProductInputEvent Key(KeyboardControl key, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };

        internal void Step(int steps, params ProductInputEvent[] input)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick, 60, (uint)steps, 0, 1.0 / 60);
            tick += (uint)steps;
            game.Update(new ProductUpdate(facts, input));
        }

        internal void Tap(KeyboardControl key, int steps = 1) => Step(steps, Key(key), Key(key, InputEdge.Released));
        internal void Equip(string item, string name, CastHands hand)
        {
            game.World.Armory.Select(item);
            game.World.Casting.Prefer(name, hand);
            game.World.Casting.Choose(name, hand);
            Step(35);
        }
    }

    [Fact]
    public void Trigger_and_bolt_begin_together_and_finish_once_across_a_save()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new Play(game);
            game.GoTo("range");
            input.Equip("pistol", Bolt, CastHands.Left);
            game.Player.LookAt(game.Player.Eyes + new Vector3(0, 10, -1));
            input.Step(3, Play.Key(KeyG), Play.Key(KeyU));
            var w = game.World;
            var doing = w.DoingOf(w.Player);
            var spell = doing.Of(Hands.Left).Attack!;
            var shot = doing.Of(Hands.Right).Attack!;
            Assert.Equal(Bolt, spell.Name);
            Assert.Equal("revolver", shot.Name);
            Assert.NotEqual(spell.Deed, shot.Deed);
            Assert.Equal(5, w.Armory.RevolverRounds);
            Assert.Equal(100, w.FocusOf(w.Player));
            game.ReloadInPlace();
            w = game.World;
            doing = w.DoingOf(w.Player);
            Assert.Equal(spell.Deed, doing.Of(Hands.Left).Attack?.Deed);
            Assert.Equal(shot.Deed, doing.Of(Hands.Right).Attack?.Deed);
            Assert.Equal(5, w.Armory.RevolverRounds);
            input.Step(1);
            Assert.Equal(spell.Deed, doing.Of(Hands.Left).Attack?.Deed);
            input.Step(29);
            var bolt = Assert.Single(w.Strikes.Shots.ToArray());
            Assert.Equal(spell.Deed, bolt.Attack.Deed);
            Assert.Equal(w.Spells.Book.LeftPower, bolt.Attack.Force);
            Assert.Equal(96, w.FocusOf(w.Player));
            Assert.Equal(5, w.Armory.RevolverRounds);
        });
    }

    [Fact]
    public void Ward_survives_a_trigger_press_and_load_releases_only_the_ward()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new Play(game);
            input.Equip("pistol", Shield, CastHands.Left);
            input.Step(21, Play.Key(KeyG));
            input.Tap(KeyU);
            var w = game.World;
            var d = w.DoingOf(w.Player);
            Assert.Equal(DoingIs.Keeping, d.Of(Hands.Left).Is);
            Assert.Equal("revolver", d.Of(Hands.Right).Attack?.Name);
            Assert.Equal(96, w.FocusOf(w.Player));
            Assert.True(game.Spell!.Active);
            Assert.Equal(CastHands.Left, game.Spell.Hands);
            Assert.Equal(FieldItem.Pistol, game.CountryArms!.Showing);
            input.Tap(KeyR);
            Assert.False(w.Armory.IsReloading);
            game.ReloadInPlace();
            w = game.World;
            input.Step(2);
            d = w.DoingOf(w.Player);
            Assert.NotEqual(DoingIs.Keeping, d.Of(Hands.Left).Is);
            Assert.Equal("revolver", d.Of(Hands.Right).Attack?.Name);
            Assert.Equal(5, w.Armory.RevolverRounds);
            input.Step(40);
            Assert.True(d.IsFree(Hands.Both));
            Assert.InRange(w.FocusOf(w.Player), 96, 96.5);
        });
    }

    [Fact]
    public void The_trigger_waits_for_right_cast_recovery_but_a_left_guard_keeps_working()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new Play(game);
            input.Equip("pistol", Bolt, CastHands.Right);
            var w = game.World;
            var d = w.DoingOf(w.Player);
            input.Step(31, Play.Key(KeyQ), Play.Key(KeyG));
            Assert.Equal(DoingIs.Recovery, d.Of(Hands.Right).Is);
            Assert.True(d.Guard!.IsUp);
            input.Tap(KeyU);
            Assert.Equal(6, w.Armory.RevolverRounds);
            input.Step(27);
            input.Tap(KeyU);
            Assert.Equal(5, w.Armory.RevolverRounds);
            Assert.True(d.Guard.IsUp);
        });
    }

    [Fact]
    public void Long_gun_lends_support_but_cannot_fire_or_reload_until_the_hand_returns()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new Play(game);
            input.Equip("carbine", Bolt, CastHands.Right);
            var w = game.World;
            input.Tap(KeyT, 48);
            var d = w.DoingOf(w.Player);
            Assert.Equal(Bolt, d.Of(Hands.Left).Ready?.Name);
            Assert.Equal(SupportState.Away, w.Armory.Grips.Sample(Hands.Right, d).Support);
            input.Tap(KeyU);
            Assert.True(w.Armory.CarbineLoaded);
            input.Tap(KeyT);
            Assert.True(d.IsFree(Hands.Both));
            input.Tap(KeyU, 60);
            Assert.False(w.Armory.CarbineLoaded);
            input.Tap(KeyR, 95);
            double elapsed = w.Armory.ReloadElapsed;
            Assert.True(elapsed > 0);
            input.Tap(KeyG, 6);
            Assert.False(w.Armory.IsReloading);
            Assert.Equal(elapsed, w.Armory.ReloadFor("carbine")!.Value.Elapsed, 5);
            input.Tap(KeyR);
            Assert.False(w.Armory.IsReloading);
            input.Step(35);
            HeldSample grip = w.Armory.Grips.Sample(Hands.Right, d);
            Assert.Equal(SupportState.Returning, grip.Support);
            Assert.Equal(d.Of(Hands.Left).Over, grip.SupportShare);
            Assert.InRange(grip.SupportShare, .1f, .9f);
            input.Step(25);
            Assert.Equal(SupportState.OnItem, w.Armory.Grips.Sample(Hands.Right, d).Support);
            input.Tap(KeyR, 20);
            Assert.True(w.Armory.ReloadElapsed > elapsed);
        });
    }

    [Fact]
    public void Each_hand_can_queue_one_press_for_the_new_grip_and_neither_spends_before_it_rises()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new Play(game);
            var w = game.World;
            input.Step(6);
            w.Casting.Prefer(Bolt, CastHands.Left);
            input.Tap(Digit2);
            input.Tap(KeyG);
            input.Tap(KeyU, 19);
            var d = w.DoingOf(w.Player);
            Assert.Equal(HeldPhase.Raising, w.Armory.Grips.Sample(Hands.Right, d).Phase);
            Assert.False(d.IsActing);
            Assert.Equal(6, w.Armory.RevolverRounds);
            Assert.Equal(100, w.FocusOf(w.Player));
            input.Step(1);
            Assert.Equal(WeaponIds.Revolver, d.Of(Hands.Right).Attack?.Name);
            Assert.Equal(Bolt, d.Of(Hands.Left).Attack?.Name);
            Assert.Equal(5, w.Armory.RevolverRounds);
            input.Step(60);
            Assert.Equal(5, w.Armory.RevolverRounds);
            Assert.Equal(96, w.FocusOf(w.Player));
        });
    }

    [Fact]
    public void A_soldier_can_ward_and_strike_and_stagger_breaks_both()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            game.GoTo("range");
            var w = game.World;
            var input = new Play(game);
            input.Step(5);
            var soldier = w.Range.CloseSoldier;
            var d = w.DoingOf(soldier);
            Assert.True(w.Spells.Begin(soldier, Shield));
            input.Step(21);
            Assert.True(w.Strikes.Begin(soldier, SoldierBlowIds.SabreThrust, Vector3.UnitZ, at: w.Player));
            input.Step(3);
            Assert.Equal(DoingIs.Keeping, d.Of(Hands.Left).Is);
            Assert.Equal(SoldierBlowIds.SabreThrust, d.Of(Hands.Right).Attack?.Name);
            game.ReloadInPlace();
            w = game.World;
            d = w.DoingOf(soldier);
            Assert.Equal(DoingIs.Keeping, d.Of(Hands.Left).Is);
            Assert.Equal(SoldierBlowIds.SabreThrust, d.Of(Hands.Right).Attack?.Name);
            d.Takes(HitDoes.Stagger, default, new ReelValues { Staggers = .4f });
            input.Step(3);
            Assert.Equal(DoingIs.Stagger, d.Of(Hands.Left).Is);
            Assert.Equal(DoingIs.Stagger, d.Of(Hands.Right).Is);
            Assert.Empty(w.Strikes.KeptUp.ToArray());
        });
    }

    [Fact]
    public void Beam_requires_two_hands_and_a_fireball_keeps_its_strength_in_flight()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            game.GoTo("range");
            var input = new Play(game);
            input.Equip("pistol", Beam, CastHands.Left);
            var w = game.World;
            input.Tap(KeyG);
            Assert.False(w.Casting.Busy);
            Assert.True(w.Casting.RequiresStow);
            input.Equip("fists", Beam, CastHands.Left);
            input.Step(38, Play.Key(KeyG));
            var beam = w.DoingOf(w.Player).Of(Hands.Left).Attack!;
            Assert.Equal(Hands.Both, beam.Hands);
            Assert.Equal(w.Spells.Book.PairPower, beam.Force);
            Assert.Equal(beam.Deed, w.DoingOf(w.Player).Of(Hands.Right).Attack?.Deed);
            input.Step(46, Play.Key(KeyG, InputEdge.Released));
            input.Equip("pistol", Fireball, CastHands.Left);
            game.Player.LookAt(game.Player.Eyes + new Vector3(0, 10, -1));
            input.Tap(KeyG, 94);
            var ball = Assert.Single(w.Strikes.Shots.ToArray());
            var force = w.Spells.Book.LeftPower;
            Assert.Equal(force, ball.Attack.Force);
            w.Armory.Select("fists");
            game.ReloadInPlace();
            w = game.World;
            var flight = Assert.Single(w.Strikes.Shots.ToArray());
            var burst = new Burst(flight.Attack.Cast!.Bursts!, flight.Place, flight.At, flight.By) { Deed = flight.Attack.Deed };
            Assert.Equal(force, w.Spells.Power(burst));
            var keg = burst with { Of = w.Weapons.Get(WeaponIds.PowderKeg).ToCharge() };
            Assert.Equal(1, w.Spells.Power(keg));
            Assert.Equal(w.Spells.Book.PairPower, w.Spells.Power(w.Casting.Need(Fireball)));
        });
    }

    [Fact]
    public void Controller_bumpers_cast_alongside_the_trigger_or_cycle_in_dedicated_mode()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var input = new Play(game);
            input.Equip("pistol", Bolt, CastHands.Left);
            var w = game.World;
            var d = w.DoingOf(w.Player);
            static ProductInputEvent Pad(ControllerButton button, InputEdge edge = InputEdge.Pressed) =>
                new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };
            void Tap(ControllerButton button, int steps) => input.Step(steps, Pad(button), Pad(button, InputEdge.Released));
            Tap(ControllerButton.Button2, 1);
            Assert.False(w.Casting.Occupied);
            Tap(ControllerButton.Button5, 40);
            Assert.Equal(Bolt, d.Of(Hands.Left).Ready?.Name);
            Tap(ControllerButton.Button7, 1);
            Assert.Equal(WeaponIds.Revolver, d.Of(Hands.Right).Attack?.Name);
            Assert.Equal(Bolt, d.Of(Hands.Left).Ready?.Name);
            Tap(ControllerButton.Button4, 40);
            Assert.Equal(96, w.FocusOf(w.Player));
            Assert.Equal(5, w.Armory.RevolverRounds);
            Tap(ControllerButton.Button3, 30);
            Assert.True(w.Casting.Selected);
            Tap(ControllerButton.Button5, 1);
            Assert.Equal(Fireball, w.Casting.Name);
            Tap(ControllerButton.Button4, 1);
            Assert.Equal(Bolt, w.Casting.Name);
            Assert.False(w.Casting.Occupied);
        });
    }
}
