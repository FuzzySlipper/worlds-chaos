using Chaos.Field;
using Chaos.Player;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using static Chaos.World.ChaosSpells;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class SpellFolioTests
{
    private sealed class Input(ChaosProduct game)
    {
        private ulong tick;
        internal void Frame(params ProductInputEvent[] events)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
            game.Update(new ProductUpdate(facts, events));
        }

        internal static ProductInputEvent Key(KeyboardControl key, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };
        internal static ProductInputEvent Pad(ControllerButton button, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };
        internal void Tap(KeyboardControl key) => Frame(Key(key), Key(key, InputEdge.Released));
    }

    [Fact]
    public void Book_pauses_and_edits_only_spell_shortcuts_and_saves_the_choice_without_the_screen()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var keys = new Input(game);
            var book = w.Casting.Folio;
            w.Armory.Select("pistol");
            var items = w.Hotbar.Save();
            double before = w.Clock.Now;
            keys.Tap(KeyB);
            Assert.Equal(SpellScreen.Book, book.Screen);
            Assert.Equal(0, w.Play.Rate);
            Assert.Equal(HandChoice.One, book.Grip);
            Assert.Equal(Bolt, book.Inspected);
            keys.Tap(ArrowDown);
            Assert.Equal(Fireball, book.Inspected);
            keys.Tap(Digit5);
            Assert.Equal(Fireball, book.At(5));
            Assert.Equal(Beam, book.At(3));
            keys.Tap(Delete);
            Assert.Null(book.At(5));
            keys.Tap(Digit8);
            Assert.Equal(Fireball, book.At(8));
            keys.Tap(KeyO);
            Assert.Equal(CastHands.Left, book.Hand(Fireball));
            Assert.Equal(Bolt, w.Casting.Name);
            keys.Tap(Enter);
            Assert.False(book.Open);
            Assert.Equal(before, w.Clock.Now);
            Assert.Equal(1, w.Play.Rate);
            Assert.Equal(items.Places, w.Hotbar.Save().Places);
            Assert.Equal(items.Chosen, w.Hotbar.Chosen);
            Assert.Equal("pistol", w.Armory.Selected);
            Assert.False(w.Casting.Selected);
            Assert.Equal(Fireball, w.Casting.Name);
            keys.Tap(KeyB);
            keys.Tap(ArrowDown);
            game.ReloadInPlace();
            var saved = game.World.Casting;
            Assert.False(saved.Folio.Open);
            Assert.False(saved.Busy);
            Assert.Equal(Fireball, saved.Name);
            Assert.Equal(CastHands.Left, saved.Preferred(Fireball));
            Assert.Equal(book.Slots(), saved.Folio.Slots());
            Assert.Equal(1, game.World.Play.Rate);
        });
    }

    [Fact]
    public void Wheel_takes_mouse_motion_without_turning_or_shooting_and_selects_on_release()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var keys = new Input(game);
            var wheel = w.Casting.Folio;
            var look = game.Player.Forward;
            keys.Frame(Input.Key(KeyF));
            Assert.Equal(SpellScreen.Wheel, wheel.Screen);
            Assert.Equal(SpellFolio.WheelSpeed, w.Play.Rate, 5);
            keys.Frame(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 85, Y = 0 });
            Assert.Equal(3, wheel.Highlight);
            Assert.Equal(Fireball, wheel.Candidate);
            Assert.Equal(Bolt, w.Casting.Name);
            keys.Tap(KeyO);
            Assert.Equal(CastHands.Left, wheel.Hand(Fireball));
            keys.Tap(KeyU);
            keys.Frame(Input.Key(KeyF, InputEdge.Released));
            Assert.False(wheel.Open);
            Assert.Equal(1, w.Play.Rate);
            Assert.Equal(look, game.Player.Forward);
            Assert.True(w.Armory.CarbineLoaded);
            Assert.False(w.Casting.Selected);
            Assert.Equal(Fireball, w.Casting.Name);
            Assert.Equal(CastHands.Left, w.Casting.Hands);
            Assert.Equal(CastHands.Both, w.Casting.Preferred(Fireball));
            keys.Tap(KeyF);
            keys.Frame(Input.Key(KeyF));
            keys.Tap(Digit2);
            keys.Frame(Input.Key(KeyF, InputEdge.Released));
            Assert.False(wheel.Open);
            Assert.Equal(Fireball, w.Casting.Name);
            Assert.Equal(100, w.FocusOf(w.Player));
            Assert.Empty(w.Strikes.Shots.ToArray());
            keys.Tap(KeyV);
            Assert.True(w.Casting.Selected);
            Assert.Equal(Fireball, w.Casting.Name);
            Assert.Equal(CastHands.Left, w.Casting.Hands);
        });
    }

    [Fact]
    public void Controller_preview_can_be_cancelled_and_two_empty_hands_force_both()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var keys = new Input(game);
            var wheel = w.Casting.Folio;
            w.Armory.Select("sword");
            keys.Frame(Input.Pad(ControllerButton.Button13));
            keys.Frame(new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis2, X = -0.9f });
            Assert.Equal(Shield, wheel.Candidate);
            keys.Frame(Input.Pad(ControllerButton.Button11));
            keys.Frame(Input.Pad(ControllerButton.Button1));
            Assert.False(wheel.Open);
            Assert.Equal(Bolt, w.Casting.Name);
            Assert.Equal(CastHands.Left, w.Casting.Preferred(Shield));
            keys.Frame(Input.Pad(ControllerButton.Button13, InputEdge.Released),
                Input.Pad(ControllerButton.Button11, InputEdge.Released), Input.Pad(ControllerButton.Button1, InputEdge.Released),
                new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis2, X = 0 });
            w.Armory.Select("fists");
            keys.Frame(Input.Pad(ControllerButton.Button13));
            keys.Frame(new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis3, X = -1 });
            Assert.Equal(Bolt, wheel.Candidate);
            keys.Frame(Input.Pad(ControllerButton.Button13, InputEdge.Released));
            Assert.False(wheel.Open);
            Assert.Equal(CastHands.Both, w.Casting.Hands);
            Assert.Equal(CastHands.Right, w.Casting.Preferred(Bolt));
        });
    }

    [Fact]
    public void Opening_the_wheel_puts_away_a_ready_bolt_and_other_screens_keep_their_keys()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.Start();
            var w = game.World;
            var keys = new CountryWeaponInput(game);
            keys.Press(KeyV, 25);
            keys.Press(KeyQ, 45);
            Assert.Equal(Bolt, w.DoingOf(w.Player).Ready?.Name);
            keys.Press(KeyF);
            Assert.False(w.Casting.Folio.Open);
            Assert.Null(w.DoingOf(w.Player).Ready);
            keys.Press(KeyB);
            Assert.Equal(HandChoice.Free, w.Casting.Folio.Grip);
            keys.Press(KeyM);
            Assert.False(w.IsReliefMapOpen);
            keys.Press(KeyB);
            keys.Press(KeyV, 30);
            Assert.Empty(w.Strikes.Shots.ToArray());
            Assert.Equal(100, w.FocusOf(w.Player));
            Assert.True(game.OpenReliefMap());
            keys.Press(KeyF);
            keys.Press(KeyB);
            Assert.False(w.Casting.Folio.Open);
            game.CloseReliefMap();
            keys.Press(KeyI);
            Assert.True(w.IsPackOrHotbarOpen);
            keys.Press(KeyF);
            Assert.False(w.Casting.Folio.Open);
            w.ClosePackAndHotbar();
            Assert.Null(w.StartSignpostTravel(toNorthbank: true, paused: true));
            keys.Press(KeyB);
            Assert.False(w.Casting.Folio.Open);
        });
    }
}
