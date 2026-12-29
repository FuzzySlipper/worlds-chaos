using System.Numerics;
using Chaos.Field;
using Chaos.Range;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using static Chaos.World.ChaosSpells;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class PlayerCastingTests
{
    private sealed class Play(ChaosProduct game)
    {
        private ulong tick;
        internal void Step(int count, params ProductInputEvent[] input)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick, 60, (uint)count, 0, 1.0 / 60);
            tick += (uint)count;
            game.Update(new ProductUpdate(facts, input));
        }
        internal void Tap(KeyboardControl key, int count = 1) => Step(count, Key(key), Key(key, InputEdge.Released));
        internal void Button(ControllerButton button, int count = 1) => Step(count, Pad(button), Pad(button, InputEdge.Released));
        internal static ProductInputEvent Key(KeyboardControl key, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };
        internal static ProductInputEvent Pad(ControllerButton button, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };
    }

    [Fact]
    public void Bolt_buffers_during_draw_then_the_procedural_hand_and_projectile_release_together()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            game.GoTo("range");
            var w = game.World;
            var play = new Play(game);
            play.Tap(KeyV);
            Assert.True(w.Casting.Selected);
            play.Tap(KeyU);
            play.Step(22);
            Assert.True(w.Armory.CarbineLoaded);
            Assert.Equal(FieldItem.Spell, game.CountryArms!.Showing);
            var hands = game.Spell!;
            Assert.Equal(CastHands.Right, hands.Hands);
            Assert.True(hands.Active);
            Assert.Equal(CastMotion.Quick, hands.Motion);
            Assert.Equal(Bolt, w.DoingOf(w.Player).Attack?.Name);
            play.Step(20);
            Assert.InRange(hands.Time, .1f, hands.Release);
            Assert.Empty(w.Strikes.Shots.ToArray());
            Assert.Equal(100, w.FocusOf(w.Player));
            for (int i = 0; i < 15 && w.Strikes.Shots.IsEmpty; i++) play.Step(1);
            var shot = Assert.Single(w.Strikes.Shots.ToArray());
            Assert.Equal(Bolt, shot.Attack.Name);
            Assert.Equal(w.Player, shot.By);
            Assert.InRange(hands.Time, hands.Release, hands.Release + .03f);
            Assert.Equal(96, w.FocusOf(w.Player));
            play.Step(40);
            Assert.False(hands.Active);
            play.Tap(KeyO);
            Assert.Equal(CastHands.Both, hands.Hands);
            play.Tap(KeyO);
            Assert.Equal(CastHands.Left, hands.Hands);
            play.Tap(KeyV, 30);
            Assert.Equal(FieldItem.Carbine, game.CountryArms.Showing);
            Assert.True(w.Armory.CarbineLoaded);
        });
    }

    [Fact]
    public void Hold_a_fireball_cancel_or_release_at_the_latest_aim_and_save_without_firing()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            game.GoTo("range");
            var w = game.World;
            var play = new Play(game);
            play.Tap(KeyV, 30);
            play.Tap(Digit2);
            play.Tap(KeyQ, 110);
            Assert.Equal(Fireball, w.DoingOf(w.Player).Ready?.Name);
            Assert.Equal(CastMotion.Long, game.Spell!.Motion);
            Assert.Equal(CastHands.Both, game.Spell.Hands);
            Assert.InRange(game.Spell.Time, .96f, .99f);
            Assert.Equal(100, w.FocusOf(w.Player));
            Assert.Empty(w.Strikes.Shots.ToArray());
            play.Tap(KeyQ);
            Assert.Null(w.DoingOf(w.Player).Ready);
            Assert.Equal(100, w.FocusOf(w.Player));
            play.Tap(KeyQ, 100);
            game.Player.LookAt(game.Player.Eyes + Vector3.Normalize(new Vector3(1, 1, 0)) * 6);
            play.Tap(KeyU);
            for (int i = 0; i < 12 && w.Strikes.Shots.IsEmpty; i++) play.Step(1);
            var shot = Assert.Single(w.Strikes.Shots.ToArray());
            Assert.Equal(Fireball, shot.Attack.Name);
            Assert.True(Vector3.Dot(game.Player.Forward, shot.Way) > .999f);
            Assert.Equal(88, w.FocusOf(w.Player));
            Assert.InRange(game.Spell.Time, game.Spell.Release, game.Spell.Release + .04f);
            play.Step(65);
            play.Tap(KeyQ, 108);
            Assert.NotNull(w.DoingOf(w.Player).Ready);
            game.ReloadInPlace();
            play.Step(45);
            Assert.False(game.World.Casting.Selected);
            Assert.Null(game.World.DoingOf(game.World.Player).Ready);
            Assert.Empty(game.World.Strikes.Shots.ToArray());
        });
    }

    [Fact]
    public void Controller_channels_turn_with_the_aim_and_drop_on_release_or_map()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            game.GoTo("range");
            var w = game.World;
            var play = new Play(game);
            play.Button(ControllerButton.Button3, 30);
            play.Button(ControllerButton.Button5);
            play.Button(ControllerButton.Button5);
            Assert.Equal(Beam, w.Casting.Name);
            play.Step(40, Play.Pad(ControllerButton.Button7));
            Assert.Equal(Beam, Assert.Single(w.Strikes.KeptUp.ToArray()).With.Name);
            Assert.Equal(CastMotion.Channel, game.Spell!.Motion);
            Assert.Equal(96, w.FocusOf(w.Player));
            game.Player.LookAt(game.Player.Eyes - Vector3.UnitZ * 5);
            play.Step(16);
            var beam = Assert.Single(w.Strikes.KeptUp.ToArray());
            Assert.InRange(Vector3.Dot(beam.Way, -Vector3.UnitZ), .1f, .3f);
            Assert.Equal(92, w.FocusOf(w.Player));
            play.Step(1, Play.Pad(ControllerButton.Button7, InputEdge.Released));
            Assert.Empty(w.Strikes.KeptUp.ToArray());
            play.Step(45);
            play.Button(ControllerButton.Button5);
            Assert.Equal(Shield, w.Casting.Name);
            play.Step(24, Play.Key(KeyU));
            Assert.Equal(CastHands.Left, game.Spell.Hands);
            Assert.Equal(Shield, Assert.Single(w.Strikes.KeptUp.ToArray()).With.Name);
            Assert.True(game.OpenReliefMap());
            double focus = w.FocusOf(w.Player);
            play.Tap(KeyU);
            Assert.Equal(focus, w.FocusOf(w.Player));
            game.CloseReliefMap();
            play.Step(10);
            Assert.Empty(w.Strikes.KeptUp.ToArray());
            Assert.Equal(focus, w.FocusOf(w.Player));
        });
    }

    [Fact]
    public void Spell_hands_pause_a_reload_and_switching_or_staggering_never_looses_an_unpaid_spell()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var play = new Play(game);
            w.Armory.SetLoadedAndReserve(WeaponIds.Carbine, 0, 10);
            play.Tap(KeyR, 110);
            double elapsed = w.Armory.CurrentReload!.Value.Elapsed;
            play.Tap(KeyV, 30);
            Assert.False(w.Armory.IsReloading);
            play.Tap(Digit2);
            play.Tap(KeyU, 40);
            Assert.True(w.Casting.Busy);
            w.DoingOf(w.Player).Takes(HitDoes.Stagger, default, new ReelValues { Staggers = .4f });
            play.Step(60);
            Assert.Equal(100, w.FocusOf(w.Player));
            Assert.Empty(w.Strikes.Shots.ToArray());
            play.Tap(KeyU, 25);
            play.Tap(KeyV, 95);
            Assert.Equal(elapsed, w.Armory.ReloadFor(WeaponIds.Carbine)!.Value.Elapsed);
            Assert.Equal(100, w.FocusOf(w.Player));
            Assert.Empty(w.Strikes.Shots.ToArray());
            play.Tap(KeyR, 30);
            Assert.True(w.Armory.CurrentReload!.Value.Elapsed > elapsed);
        });
    }

    [Fact]
    public void Player_ward_blocks_the_range_mage_until_release_and_the_pack_cancels_a_held_spell()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var play = new Play(game);
            var selected = w.Hotbar.Chosen;
            play.Tap(KeyV, 30);
            play.Tap(Digit4);
            game.RangeDebug.MageOnly(Beam);
            game.RangeDebug.StartMage();
            play.Step(108, Play.Key(KeyU));
            Assert.Equal(2, w.Strikes.KeptUp.Length);
            Assert.Equal(20, w.PlayerHealth);
            play.Step(28, Play.Key(KeyU, InputEdge.Released));
            Assert.True(w.PlayerHealth < 20);
            Assert.Equal(Beam, Assert.Single(w.Strikes.KeptUp.ToArray()).With.Name);
            game.RangeDebug.ResetRange();
            play.Step(45);
            play.Tap(Digit2);
            play.Tap(KeyQ, 99);
            Assert.Equal(Fireball, w.DoingOf(w.Player).Ready?.Name);
            play.Tap(KeyI);
            Assert.True(w.IsPackOrHotbarOpen);
            Assert.Null(w.DoingOf(w.Player).Ready);
            play.Tap(KeyU);
            play.Tap(KeyI);
            play.Step(120);
            Assert.Empty(w.Strikes.Shots.ToArray());
            Assert.Equal(selected, w.Hotbar.Chosen);
            Assert.True(w.Armory.CarbineLoaded);
        });
    }

    [Fact]
    public void Signpost_travel_puts_away_magic_and_owns_the_spell_keys_until_landing()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var play = new Play(game);
            play.Tap(KeyV, 25);
            play.Tap(KeyQ, 40);
            Assert.Equal(Bolt, w.DoingOf(w.Player).Ready?.Name);
            Assert.Null(w.StartSignpostTravel(toNorthbank: true, paused: true));
            Assert.True(w.Travel.IsActive);
            Assert.False(w.Casting.Selected);
            Assert.Null(w.DoingOf(w.Player).Ready);
            play.Tap(KeyV);
            play.Tap(Digit2);
            play.Tap(KeyU, 35);
            Assert.False(w.Casting.Selected);
            Assert.Equal(100, w.FocusOf(w.Player));
            Assert.Empty(w.Strikes.Shots.ToArray());
        });
    }
}
