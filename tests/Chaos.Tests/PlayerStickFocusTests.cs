using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Chaos.Field;
using Chaos.Map;
using Chaos.Player;
using Chaos.Range;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using static Chaos.World.ChaosSpells;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

/// <summary>
/// Headless real-Engine proofs for Chaos's shared controller-stick steering, focus ownership, relief-map
/// stick handoff, optional aiming slowdown/help, and "View &amp; controls" developer page (#13176 part 2).
/// </summary>
public sealed class PlayerStickFocusTests
{
    private const double Step60 = 1.0 / 60.0;

    private sealed class Play(ChaosProduct game)
    {
        private ulong tick;

        internal void Update(int steps, double? hostSeconds = null, params ProductInputEvent[] input)
        {
            double host = hostSeconds ?? Math.Max(steps, 1) * Step60;
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick, 60, (uint)steps, 0, Step60, true, 1.0, 0, host);
            tick += (uint)steps;
            game.Update(new ProductUpdate(facts, input));
        }

        internal void Frames(int count)
        {
            for (int i = 0; i < count; i++) Update(1);
        }

        internal void Tap(KeyboardControl key, int steps = 1) =>
            Update(steps, input: [Key(key), Key(key, InputEdge.Released)]);

        internal static ProductInputEvent Key(KeyboardControl key, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };

        internal static ProductInputEvent Pad(ControllerButton button, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };

        internal static ProductInputEvent Axis(ControllerAxis axis, float value) =>
            new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = axis, X = value };

        internal static ProductInputEvent MouseButton(PointerButton button, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.PointerButton, PointerButton = button, Edge = edge };

        internal static ProductInputEvent MouseDelta(float x, float y) =>
            new() { Kind = InputEventKind.PointerDelta, X = x, Y = y };

        internal static ProductInputEvent ConsolePayload(bool active) => new()
        {
            Kind = InputEventKind.DirectProductPayload,
            ValueKind = InputValueKind.ProductPayload,
            Intent = Encoding.UTF8.GetBytes(ChaosStickFocus.ConsoleIntentName),
            PayloadContract = Encoding.UTF8.GetBytes(ChaosStickFocus.ConsoleContractName),
            PayloadData = JsonSerializer.SerializeToUtf8Bytes(new ConsoleFocusRequest(active), ChaosConsoleFocusJson.Default.ConsoleFocusRequest),
        };
    }

    private static void SetEngineOption(IEngineContext engine, string name, string value)
    {
        ReadOnlySpan<PlayerOptionEntry> entries = engine.PlayerOptions.ReadEntries().Span;
        foreach (PlayerOptionEntry entry in entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                engine.PlayerOptions.Change(new PlayerOptionChangeRequest(entry.Name, value));
                return;
            }
        }
        string available = string.Join(", ", entries.ToArray().Select(e => $"{e.Name} ({e.Label})"));
        throw new InvalidOperationException($"Engine player option '{name}' not found. Available: {available}");
    }

    [Fact]
    public void Default_tuning_controller_options_fine_aim_mouse_separation_and_split_host_updates()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;
            Play play = new(game);
            play.Frames(3);

            // 1. Defaults change nothing: StickTuning is at neutral values and developer page starts both options Off.
            StickTuning defaults = game.Stick.Tuning;
            Assert.Equal(1f, defaults.MoveCurveExponent);
            Assert.Equal(1f, defaults.FineAimTurnScale);
            Assert.Equal(1f, defaults.FineAimMoveScale);
            Assert.Equal(1f, defaults.FineLookScale);
            Assert.False(defaults.AssistEnabled);
            Assert.Equal(ControlFocus.World, game.Stick.Focus);

            JsonNode? read = JsonNode.Parse(game.ViewDebug.Read().Message);
            Assert.NotNull(read);
            Assert.Equal("World", read!["focus"]!.GetValue<string>());
            Assert.Equal(1.0, read["fineAimTurnScale"]!.GetValue<double>(), 3);
            Assert.False(read["stickAssistEnabled"]!.GetValue<bool>());

            DeveloperPage page = game.ViewDebug.BuildPage();
            Assert.Equal("view", page.Name);
            Assert.Equal("View & controls", page.Title);
            string pageJson = new MenuDebugModule(() => [page]).Data("view").Message;
            Assert.Contains("Slower turning while aiming", pageJson);
            Assert.Contains("Off (100%)", pageJson);
            Assert.Contains("Stick aiming help", pageJson);
            Assert.Contains("view.stick-help on", pageJson);
            Assert.Contains("\"isOn\":false", pageJson);
            Assert.Contains("Yaw: 180.0", pageJson);
            Assert.Contains("Pitch: 0.0", pageJson);

            // 2. Controller sensitivity and vertical inversion via Engine PlayerOptions scale & flip right-stick look.
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0.8f), Play.Axis(ControllerAxis.Axis3, -0.6f));
            float baseYaw = player.YawDegrees;
            float basePitch = player.PitchDegrees;
            Assert.True(baseYaw > 0.5f, $"Expected positive controller yaw turn, got {baseYaw}");
            Assert.True(MathF.Abs(basePitch) > 0.3f, $"Expected controller pitch turn, got {basePitch}");
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0f), Play.Axis(ControllerAxis.Axis3, 0f));

            SetEngineOption(engine, "stickSpeed", "200");
            SetEngineOption(engine, "stickInverted", "on");
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0.8f), Play.Axis(ControllerAxis.Axis3, -0.6f));
            Assert.Equal(baseYaw * 2f, player.YawDegrees, 0.15f);
            Assert.Equal(-basePitch * 2f, player.PitchDegrees, 0.15f);
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0f), Play.Axis(ControllerAxis.Axis3, 0f));

            // Restore default controller speed/inversion before testing fine aim.
            SetEngineOption(engine, "stickSpeed", "100");
            SetEngineOption(engine, "stickInverted", "off");

            // 3. Opting into Fine (45%) slows stick turning while aiming (RMB, controller LT, or readied spell)
            //    without ever modifying mouse PointerDelta — even when stick and mouse arrive in the same update.
            Assert.True(game.ViewDebug.SetFineAim("fine").Succeeded);
            Assert.Equal(0.45f, game.Stick.Tuning.FineAimTurnScale, 3);
            Assert.False(game.Stick.Tuning.AssistEnabled);

            ProductInputEvent mouseOnly = Play.MouseDelta(80f, -30f);
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, mouseOnly);
            float pureMouseYaw = player.YawDegrees;
            float pureMousePitch = player.PitchDegrees;

            // Unaimed combined stick + mouse.
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 1f), mouseOnly);
            float unaimedStickYaw = player.YawDegrees - pureMouseYaw;
            float unaimedPitch = player.PitchDegrees;
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0f));

            // Aimed with controller LT (Button6) + combined stick + mouse.
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, Play.Pad(ControllerButton.Button6, InputEdge.Pressed), Play.Axis(ControllerAxis.Axis2, 1f), mouseOnly);
            float ltAimedStickYaw = player.YawDegrees - pureMouseYaw;
            float ltAimedPitch = player.PitchDegrees;
            play.Update(0, Step60, Play.Pad(ControllerButton.Button6, InputEdge.Released), Play.Axis(ControllerAxis.Axis2, 0f));

            Assert.True(unaimedStickYaw > 1f);
            Assert.Equal(unaimedStickYaw * 0.45f, ltAimedStickYaw, 0.12f);
            Assert.Equal(pureMousePitch, unaimedPitch, 0.01f);
            Assert.Equal(pureMousePitch, ltAimedPitch, 0.01f);

            // Aimed with RMB (PointerButton.Secondary) also slows stick while leaving mouse untouched.
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, Play.MouseButton(PointerButton.Secondary, InputEdge.Pressed), Play.Axis(ControllerAxis.Axis2, 1f), mouseOnly);
            float rmbAimedStickYaw = player.YawDegrees - pureMouseYaw;
            play.Update(0, Step60, Play.MouseButton(PointerButton.Secondary, InputEdge.Released), Play.Axis(ControllerAxis.Axis2, 0f));
            Assert.Equal(unaimedStickYaw * 0.45f, rmbAimedStickYaw, 0.12f);

            // Aimed by readying a spell (Bolt ready) slows stick turning too.
            play.Tap(KeyV, steps: 25);
            play.Tap(KeyQ, steps: 45);
            Assert.Equal(Bolt, world.DoingOf(world.Player).Ready?.Name);
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 1f));
            float readySpellStickYaw = player.YawDegrees;
            play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0f));
            Assert.Equal(unaimedStickYaw * 0.45f, readySpellStickYaw, 0.12f);
            world.Casting.Cancel();
            Assert.True(game.ViewDebug.SetFineAim("off").Succeeded);

            // 4. Split host updates: 20 Hz vs 144 Hz produce equivalent controller turning on host time
            //    (including zero-step updates), and split Consume slices within one BeginUpdate consume dt at most once.
            float RunRate(int hz)
            {
                player.Place(player.Feet, 0f, onFloor: true);
                double dt = 1.0 / hz;
                play.Update(0, dt, Play.Axis(ControllerAxis.Axis2, 0.65f));
                for (int i = 1; i < hz; i++)
                    play.Update(0, dt);
                float yaw = player.YawDegrees;
                play.Update(0, Step60, Play.Axis(ControllerAxis.Axis2, 0f));
                return yaw;
            }
            float yaw20 = RunRate(20);
            float yaw144 = RunRate(144);
            Assert.True(yaw20 > 15f);
            Assert.Equal(yaw20, yaw144, 0.35f);

            game.StickFocus.BeginUpdate((float)Step60);
            StickFrame slice1 = game.StickFocus.Consume(player.Input, [Play.Axis(ControllerAxis.Axis2, 0.65f)], consumeInterval: false, fineAim: false, worldHeld: false);
            StickFrame slice2 = game.StickFocus.Consume(player.Input, [], consumeInterval: true, fineAim: false, worldHeld: false);
            StickFrame slice3 = game.StickFocus.Consume(player.Input, [], consumeInterval: true, fineAim: false, worldHeld: false);
            Assert.Equal(0f, slice1.IntervalConsumed);
            Assert.Equal((float)Step60, slice2.IntervalConsumed, 5);
            Assert.Equal(0f, slice3.IntervalConsumed);
            Assert.Equal(Vector2.Zero, slice3.StickLookRadians);
            game.StickFocus.BeginUpdate((float)Step60);
            game.StickFocus.Consume(player.Input, [Play.Axis(ControllerAxis.Axis2, 0f)], consumeInterval: true, fineAim: false, worldHeld: false);
        });
    }

    [Fact]
    public void Stick_aiming_help_starts_off_assists_controller_only_and_ignores_targets_behind_shut_west_gate()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;
            Play play = new(game);
            play.Frames(3);

            // Switch input to controller mode so OnController is true when measuring stick sweeps.
            play.Update(1, Step60, Play.Pad(ControllerButton.Button15, InputEdge.Pressed), Play.Pad(ControllerButton.Button15, InputEdge.Released));
            Assert.True(player.Input.Controls.OnController);

            // 1. Visible usable (Redgate Quartermaster Chest): assist starts off; turning it on slows stick sweep
            //    while leaving mouse sweep completely untouched.
            Assert.True(world.Things.TryGet(ChaosMap.RedgateChestId, out Usable chest));
            Vector3 chestMid = chest.Placed.Bounds.Middle;
            Vector3 chestStand = chest.Placed.At + new Vector3(0f, 0f, 1.5f);

            (float StickYaw, float MouseYaw) SweepAt(Vector3 standFeet, Vector3 targetPoint, bool assistOn)
            {
                Assert.True(game.ViewDebug.SetStickHelp(assistOn ? "on" : "off").Succeeded);

                // Controller sweep starting 3° left of target and sweeping right across it.
                player.Place(standFeet, 0f, onFloor: true);
                play.Update(1, Step60, Play.Pad(ControllerButton.Button15, InputEdge.Pressed), Play.Pad(ControllerButton.Button15, InputEdge.Released));
                player.LookAt(targetPoint);
                player.LookBy(-3.0, 0.0);
                play.Update(1, Step60); // populate Pointing.At at starting gaze
                float startStickYaw = player.YawDegrees;
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0.45f));
                for (int i = 0; i < 6; i++) play.Update(1, Step60);
                float stickDelta = WrapDegrees(player.YawDegrees - startStickYaw);
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0f));

                // Mouse sweep across the exact same target (must be identical whether stick assist is on or off).
                player.Place(standFeet, 0f, onFloor: true);
                player.LookAt(targetPoint);
                player.LookBy(-3.0, 0.0);
                play.Update(1, Step60);
                float startMouseYaw = player.YawDegrees;
                for (int i = 0; i < 6; i++) play.Update(1, Step60, Play.MouseDelta(12f, 0f));
                float mouseDelta = WrapDegrees(player.YawDegrees - startMouseYaw);

                return (stickDelta, mouseDelta);
            }

            var chestOff = SweepAt(chestStand, chestMid, assistOn: false);
            var chestOn = SweepAt(chestStand, chestMid, assistOn: true);
            Assert.True(chestOn.StickYaw < chestOff.StickYaw - 0.5f,
                $"Expected stick aiming help to slow controller sweep over chest: off={chestOff.StickYaw:0.00}°, on={chestOn.StickYaw:0.00}°");
            Assert.Equal(chestOff.MouseYaw, chestOn.MouseYaw, 0.001f);

            // 2. Occlusion behind a real shut door (Redgate West Gate leaf with ClosesWay in doorways):
            //    stand 4.2 m outside West Gate looking straight through the gate leaf at Captain Mercer 1.4 m inside.
            Vector3 gateWestWorld = world.Layout.RedgateOrigin + world.Layout.RotateRedgateLocal(new Vector3(ChaosMap.WestGateX - 4.2f, 0f, 0f));
            Vector3 gateEastWorld = world.Layout.RedgateOrigin + world.Layout.RotateRedgateLocal(new Vector3(ChaosMap.WestGateX + 1.4f, 0f, 0f));
            Vector3 playerGateFeet = world.Roster.InScene(ChaosMap.Valley, gateWestWorld);
            Vector3 mercerGateFeet = world.Roster.InScene(ChaosMap.Valley, gateEastWorld);
            Vector3 mercerAimPoint = mercerGateFeet + Vector3.UnitY * 1.25f;

            world.Armory.Select("carbine");
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
            world.Roster.Walk(world.People.Mercer, mercerGateFeet, 0f);

            // Shut West Gate -> zero pull behind shut gate!
            world.Convoy.SetGate(shut: true);
            play.Frames(40);
            Assert.True(world.Convoy.GateOpenFraction < 0.05f, $"Expected West Gate shut, got openFraction={world.Convoy.GateOpenFraction}");

            var shutOff = SweepAt(playerGateFeet, mercerAimPoint, assistOn: false);
            var shutOn = SweepAt(playerGateFeet, mercerAimPoint, assistOn: true);
            Assert.Equal(shutOff.StickYaw, shutOn.StickYaw, 0.001f);
            Assert.Equal(shutOff.MouseYaw, shutOn.MouseYaw, 0.001f);

            // Open West Gate -> line of sight clears, ViewHelp assists controller stick over Mercer (never mouse)!
            world.Convoy.SetGate(shut: false);
            play.Frames(40);
            Assert.True(world.Convoy.GateOpenFraction > 0.95f, $"Expected West Gate open, got openFraction={world.Convoy.GateOpenFraction}");

            var openOff = SweepAt(playerGateFeet, mercerAimPoint, assistOn: false);
            var openOn = SweepAt(playerGateFeet, mercerAimPoint, assistOn: true);
            Assert.True(openOn.StickYaw < openOff.StickYaw - 0.5f,
                $"Expected stick aiming help to slow controller sweep once West Gate opened: off={openOff.StickYaw:0.00}°, on={openOn.StickYaw:0.00}°");
            Assert.Equal(openOff.MouseYaw, openOn.MouseYaw, 0.001f);
        });
    }

    [Fact]
    public void Pack_spellbook_and_quick_wheel_own_focus_latch_sticks_independently_and_drop_triggers()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            SetEngineOption(engine, "stickDeadZone", "20");
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;
            Play play = new(game);
            play.Frames(3);

            // 1. Pack: walk forward with left stick, start readying a spell, then open Pack (KeyI).
            play.Tap(KeyV, steps: 25);
            play.Tap(KeyQ, steps: 45);
            Assert.Equal(Bolt, world.DoingOf(world.Player).Ready?.Name);

            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.95f));
            Assert.True(player.Walking);

            // Open pack while left stick is held forward -> focus moves to Screen ("the pack"), ready spell drops cleanly.
            play.Update(1, Step60, Play.Key(KeyI), Play.Key(KeyI, InputEdge.Released));
            Assert.True(world.IsPackOrHotbarOpen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the pack", game.StickFocus.OwnerName);
            Assert.Null(world.DoingOf(world.Player).Ready);
            Assert.Empty(world.Strikes.Shots.ToArray());

            // While pack is open, let pre-open momentum finish braking to rest, then holding sticks + pressing attack does nothing.
            play.Frames(12);
            Assert.False(player.Walking);
            Vector3 feetWhilePackOpen = player.Feet;
            float yawWhilePackOpen = player.YawDegrees;
            play.Update(1, Step60,
                Play.Axis(ControllerAxis.Axis1, -0.92f),
                Play.Axis(ControllerAxis.Axis2, 0.8f),
                Play.Pad(ControllerButton.Button7, InputEdge.Pressed));
            play.Update(1, Step60,
                Play.Axis(ControllerAxis.Axis1, -0.90f),
                Play.Axis(ControllerAxis.Axis2, 0f),
                Play.Pad(ControllerButton.Button7, InputEdge.Released));
            Assert.Equal(feetWhilePackOpen, player.Feet);
            Assert.Equal(yawWhilePackOpen, player.YawDegrees, 0.001f);
            Assert.Empty(world.Strikes.Shots.ToArray());

            // Close pack while LEFT stick is STILL held forward and RIGHT stick is at rest:
            // left stick latches (no ghost walk even with spring-back jitter), right stick turns IMMEDIATELY!
            play.Update(1, Step60, Play.Key(KeyI), Play.Key(KeyI, InputEdge.Released));
            Assert.False(world.IsPackOrHotbarOpen);
            Assert.Equal(ControlFocus.World, game.Stick.Focus);
            Assert.True(game.Stick.MoveStickLatched);
            Assert.False(game.Stick.LookStickLatched);

            Vector3 feetAtClose = player.Feet;
            float yawAtClose = player.YawDegrees;
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.88f), Play.Axis(ControllerAxis.Axis2, 0.75f));
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.25f), Play.Axis(ControllerAxis.Axis2, 0.75f)); // spring-back jitter
            Assert.True(Vector3.Distance(feetAtClose, player.Feet) < 0.02f, "Latched left stick must not ghost-walk after closing pack.");
            Assert.True(MathF.Abs(WrapDegrees(player.YawDegrees - yawAtClose)) > 1.5f, "Free right stick must turn immediately after closing pack.");
            Assert.Empty(world.Strikes.Shots.ToArray());

            // Worn left stick returning to a lean inside 20% dead zone unlocks cleanly, and next push walks again!
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.14f), Play.Axis(ControllerAxis.Axis2, 0f));
            Assert.False(game.Stick.MoveStickLatched);
            Vector3 feetBeforeWalk = player.Feet;
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.95f));
            for (int i = 0; i < 6; i++) play.Update(1, Step60);
            Assert.True(Vector3.Distance(feetBeforeWalk, player.Feet) > 0.25f, "Expected walking to resume after left stick returned to rest.");
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, 0f));
            play.Frames(4);

            // 2. Quick Wheel (Button13): pick a spell with right stick and release Button13 while STILL holding right stick!
            //    Right stick latches on close (zero ghost turn), while free left stick walks IMMEDIATELY!
            play.Update(1, Step60, Play.Pad(ControllerButton.Button13, InputEdge.Pressed));
            Assert.Equal(SpellScreen.Wheel, world.Casting.Folio.Screen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the spell wheel", game.StickFocus.OwnerName);

            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0.9f), Play.Axis(ControllerAxis.Axis3, 0f));
            Assert.Equal(Fireball, world.Casting.Folio.Candidate);
            play.Update(1, Step60, Play.Pad(ControllerButton.Button13, InputEdge.Released));
            Assert.False(world.Casting.Folio.Open);
            Assert.Equal(Fireball, world.Casting.Name);
            Assert.Equal(ControlFocus.World, game.Stick.Focus);
            Assert.False(game.Stick.MoveStickLatched);
            Assert.True(game.Stick.LookStickLatched);

            float yawAfterWheel = player.YawDegrees;
            Vector3 feetAfterWheel = player.Feet;
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0.85f), Play.Axis(ControllerAxis.Axis1, -0.95f));
            for (int i = 0; i < 5; i++) play.Update(1, Step60);
            Assert.Equal(yawAfterWheel, player.YawDegrees, 0.01f);
            Assert.True(Vector3.Distance(feetAfterWheel, player.Feet) > 0.15f, "Free left stick must walk immediately after closing spell wheel.");

            // Release right stick to rest -> look unlocks!
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0f), Play.Axis(ControllerAxis.Axis1, 0f));
            Assert.False(game.Stick.LookStickLatched);
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0.85f));
            Assert.True(MathF.Abs(WrapDegrees(player.YawDegrees - yawAfterWheel)) > 0.5f);
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0f));

            // 3. Spellbook (KeyB): takes Screen ("the spellbook") focus and returns cleanly to World.
            play.Tap(KeyB);
            Assert.Equal(SpellScreen.Book, world.Casting.Folio.Screen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the spellbook", game.StickFocus.OwnerName);
            play.Tap(KeyB);
            Assert.False(world.Casting.Folio.Open);
            Assert.Equal(ControlFocus.World, game.Stick.Focus);
        });
    }

    [Fact]
    public void Relief_map_handoff_latches_both_ways_cancels_channelling_and_restores_watchhouse_interior()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct? game = null;
        try
        {
            Play? play = null;
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: false);
                game.Start();
                SetEngineOption(engine, "stickDeadZone", "20");
                play = new Play(game);
                play.Frames(3);

                ChaosWorld world = game.World;
                PlayerBody player = game.Player;

                // 1. Walk forward with left stick and begin channelling Beam, then open Relief Map (Button8).
                play.Tap(KeyV, steps: 25);
                world.Casting.Choose(Beam, CastHands.Both);
                play.Update(1, Step60, Play.MouseButton(PointerButton.Primary, InputEdge.Pressed), Play.Axis(ControllerAxis.Axis1, -0.95f));
                for (int i = 0; i < 40 && world.DoingOf(world.Player).Is != DoingIs.Keeping; i++)
                    play.Update(1, Step60);
                Assert.Equal(DoingIs.Keeping, world.DoingOf(world.Player).Is);

                Vector3 valleyFeetBeforeMap = player.Feet;
                Vector3 valleyEyesBeforeMap = player.Eyes;
                float valleyYawBeforeMap = player.YawDegrees;

                // Open map while left stick is held forward and primary channel trigger is held:
                // channelling cancels cleanly (focus stops draining); map owns focus; left stick latches ON THE WAY IN!
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Pressed));
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Released), Play.MouseButton(PointerButton.Primary, InputEdge.Released));
                Assert.True(game.IsReliefMapOpen);
                Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
                Assert.Equal("the map", game.StickFocus.OwnerName);
                double focusWhenMapOpened = world.FocusOf(world.Player);
                Assert.True(game.StickFocus.MapMoveLatched);
                Assert.False(game.StickFocus.MapLookLatched);

                ChaosReliefMap map = game.ReliefMap;
                double mapStartX = map.Camera.FocusWorldX;
                double mapStartZ = map.Camera.FocusWorldZ;
                float mapStartYaw = map.Camera.YawDegrees;

                // Still holding left stick (with jitter) produces ZERO map pan, while free right stick orbits map IMMEDIATELY!
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.90f), Play.Axis(ControllerAxis.Axis2, 0.8f));
                for (int i = 0; i < 8; i++) play.Update(1, Step60);
                Assert.Equal(mapStartX, map.Camera.FocusWorldX, 2);
                Assert.Equal(mapStartZ, map.Camera.FocusWorldZ, 2);
                Assert.NotEqual(mapStartYaw, map.Camera.YawDegrees);

                // Release left stick to worn rest inside 20% deadzone -> map pan unlocks!
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis1, -0.14f), Play.Axis(ControllerAxis.Axis2, 0f));
                Assert.False(game.StickFocus.MapMoveLatched);
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis0, 0.9f));
                for (int i = 0; i < 10; i++) play.Update(1, Step60);
                Assert.True(Math.Abs(map.Camera.FocusWorldX - mapStartX) > 5.0 || Math.Abs(map.Camera.FocusWorldZ - mapStartZ) > 5.0,
                    "Expected left stick to pan relief map after returning to rest.");

                // Close map while LEFT stick is STILL held east (and RIGHT stick is at rest):
                // restores valley camera/facing/eyes with Cut = 1, channelling stays cancelled, left stick latches ON THE WAY OUT,
                // and free right stick turns immediately!
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Pressed));
                Assert.False(game.IsReliefMapOpen);
                Assert.Equal(ControlFocus.World, game.Stick.Focus);
                Assert.True(game.Stick.MoveStickLatched);
                Assert.False(game.Stick.LookStickLatched);
                Assert.Equal(focusWhenMapOpened, world.FocusOf(world.Player));
                Assert.Equal((byte)1, player.LastSample.Cut);
                Assert.Equal(valleyEyesBeforeMap.Y - valleyFeetBeforeMap.Y, player.Eyes.Y - player.Feet.Y, 0.01f);
                Assert.Equal(valleyYawBeforeMap, player.YawDegrees, 0.05f);

                Vector3 feetOnReturn = player.Feet;
                float yawOnReturn = player.YawDegrees;
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Released), Play.Axis(ControllerAxis.Axis0, 0.88f), Play.Axis(ControllerAxis.Axis2, 0.75f));
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis0, 0.22f), Play.Axis(ControllerAxis.Axis2, 0.75f));
                Assert.True(Vector3.Distance(feetOnReturn, player.Feet) < 0.02f, "Latched left stick must not ghost-walk on returning from relief map.");
                Assert.True(MathF.Abs(WrapDegrees(player.YawDegrees - yawOnReturn)) > 1.5f, "Free right stick must turn immediately on returning from relief map.");
                Assert.Empty(world.Strikes.KeptUp.ToArray());
                Assert.False(world.Casting.Busy);

                // Reset sticks to rest and let cancelled Beam recovery finish before opening Watchhouse door.
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis0, 0f), Play.Axis(ControllerAxis.Axis2, 0f));
                Assert.False(game.Stick.MoveStickLatched);
                play.Frames(35);

                // 2. Cross into the Watchhouse apart interior and repeat a stick-held relief-map round-trip.
                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                float lookDoorYaw = Facing.Yaw(-Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw)) * (180f / MathF.PI);
                player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), lookDoorYaw, onFloor: true);
                play.Frames(2);
                world.Look(player.Gaze);
                Assert.Null(world.UsePointed());
                Assert.True(world.Crossings.HoldsWorld);
            });

            TestCrossings.WaitForCrossing(host, game!);

            host.Call(_ =>
            {
                ChaosWorld world = game!.World;
                PlayerBody player = game.Player;
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.False(world.IsOnValley);

                player.LookBy(-27.5, 6.0);
                play!.Frames(3);
                Vector3 watchFeet = player.Feet;
                Vector3 watchEyes = player.Eyes;
                float watchYaw = player.YawDegrees;
                float watchPitch = player.PitchDegrees;

                // Open map inside Watchhouse, orbit with right stick, close map while right stick STILL held.
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Pressed));
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Released));
                Assert.True(game.IsReliefMapOpen);
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0.85f));
                for (int i = 0; i < 6; i++) play.Update(1, Step60);

                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Pressed));
                Assert.False(game.IsReliefMapOpen);
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.Equal((byte)1, player.LastSample.Cut);
                Assert.Equal(watchFeet, player.Feet);
                Assert.Equal(watchEyes, player.Eyes);
                Assert.Equal(watchYaw, player.YawDegrees, 0.01f);
                Assert.Equal(watchPitch, player.PitchDegrees, 0.01f);
                Assert.Equal(75d, player.LastSample.Descriptor.Projection.FovYDegrees, 3);
                Assert.Equal(FieldKit.VerticalFieldOfView, player.LastSample.Descriptor.ViewmodelFovYDegrees, 3);
                Assert.True(game.Stick.LookStickLatched);
                Assert.False(game.Stick.MoveStickLatched);

                // Still holding right stick produces ZERO ghost turn inside Watchhouse.
                play.Update(1, Step60, Play.Pad(ControllerButton.Button8, InputEdge.Released), Play.Axis(ControllerAxis.Axis2, 0.82f));
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0.80f));
                Assert.Equal(watchYaw, player.YawDegrees, 0.01f);
                Assert.Equal(watchPitch, player.PitchDegrees, 0.01f);
                play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 0f));
                Assert.False(game.Stick.LookStickLatched);
            });
        }
        finally
        {
            host.Call(_ => game?.Dispose());
        }
    }

    [Fact]
    public void Console_pause_and_window_clear_suspend_world_controls_without_leaking_actions()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;
            Play play = new(game);
            play.Frames(3);

            // 1. Developer console focus handoff via the UI shell's chaos.console payload (without manual view.console):
            //    from World play -> Suspended ("the console"), dropping ready spell and suppressing controls, then restores World.
            play.Tap(KeyV, steps: 25);
            play.Tap(KeyQ, steps: 45);
            Assert.Equal(Bolt, world.DoingOf(world.Player).Ready?.Name);

            play.Update(1, Step60, Play.ConsolePayload(true), new ProductInputEvent { Kind = InputEventKind.Clear });
            Assert.Equal(ControlFocus.Suspended, game.Stick.Focus);
            Assert.Equal("the console", game.StickFocus.OwnerName);
            Assert.Null(world.DoingOf(world.Player).Ready);
            JsonNode? suspendedRead = JsonNode.Parse(game.ViewDebug.Read().Message);
            Assert.Equal("Suspended", suspendedRead!["focus"]!.GetValue<string>());
            Assert.Equal("the console", suspendedRead["owner"]!.GetValue<string>());

            Vector3 feetBeforeConsole = player.Feet;
            float yawBeforeConsole = player.YawDegrees;
            play.Update(1, Step60,
                Play.Axis(ControllerAxis.Axis1, -1f),
                Play.Axis(ControllerAxis.Axis2, 1f),
                Play.MouseDelta(60f, -20f),
                Play.MouseButton(PointerButton.Primary, InputEdge.Pressed));
            Assert.Equal(feetBeforeConsole, player.Feet);
            Assert.Equal(yawBeforeConsole, player.YawDegrees, 0.001f);
            Assert.Empty(world.Strikes.Shots.ToArray());

            play.Update(1, Step60, Play.ConsolePayload(false));
            Assert.Equal(ControlFocus.World, game.Stick.Focus);
            Assert.Null(game.StickFocus.OwnerName);

            // 1b. Opening console over an open screen (Pack and Relief Map) selects Suspended ("the console"),
            //     shields the underlying screen from input, and restores the exact previous screen on return.
            play.Tap(KeyI);
            Assert.True(world.IsPackOrHotbarOpen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the pack", game.StickFocus.OwnerName);

            play.Update(1, Step60, Play.ConsolePayload(true));
            Assert.Equal(ControlFocus.Suspended, game.Stick.Focus);
            Assert.Equal("the console", game.StickFocus.OwnerName);
            play.Update(1, Step60, Play.Key(KeyI), Play.Key(KeyI, InputEdge.Released));
            Assert.True(world.IsPackOrHotbarOpen);

            play.Update(1, Step60, Play.ConsolePayload(false));
            Assert.True(world.IsPackOrHotbarOpen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the pack", game.StickFocus.OwnerName);
            play.Tap(KeyI);
            Assert.Equal(ControlFocus.World, game.Stick.Focus);

            play.Tap(KeyM);
            Assert.True(game.IsReliefMapOpen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the map", game.StickFocus.OwnerName);
            double mapFocusX = game.ReliefMap.Camera.FocusWorldX;

            play.Update(1, Step60, Play.ConsolePayload(true));
            Assert.Equal(ControlFocus.Suspended, game.Stick.Focus);
            Assert.Equal("the console", game.StickFocus.OwnerName);
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis0, 0.9f), Play.Key(KeyD));
            Assert.Equal(mapFocusX, game.ReliefMap.Camera.FocusWorldX, 3);

            play.Update(1, Step60, Play.ConsolePayload(false));
            Assert.True(game.IsReliefMapOpen);
            Assert.Equal(ControlFocus.Screen, game.Stick.Focus);
            Assert.Equal("the map", game.StickFocus.OwnerName);
            play.Tap(KeyM);
            Assert.False(game.IsReliefMapOpen);
            Assert.Equal(ControlFocus.World, game.Stick.Focus);
            play.Frames(35);

            // 2. Pause suspends world focus and drops active triggers/casting; Resume restores cleanly.
            play.Tap(KeyQ, steps: 45);
            Assert.Equal(Bolt, world.DoingOf(world.Player).Ready?.Name);
            game.Pause();
            Assert.Equal(ControlFocus.Suspended, game.Stick.Focus);
            Assert.Equal("the pause", game.StickFocus.OwnerName);
            Assert.Null(world.DoingOf(world.Player).Ready);
            play.Update(1, Step60, Play.Axis(ControllerAxis.Axis2, 1f), Play.MouseDelta(50f, 0f));
            Assert.Equal(yawBeforeConsole, player.YawDegrees, 0.001f);
            game.Resume();
            Assert.Equal(ControlFocus.World, game.Stick.Focus);
            play.Frames(35);

            // 3. InputEventKind.Clear (window blur) cancels readied spell and suppresses look/movement on that frame.
            play.Tap(KeyQ, steps: 45);
            Assert.Equal(Bolt, world.DoingOf(world.Player).Ready?.Name);
            float yawBeforeClear = player.YawDegrees;
            play.Update(1, Step60,
                new ProductInputEvent { Kind = InputEventKind.Clear },
                Play.MouseDelta(50f, 0f),
                Play.Axis(ControllerAxis.Axis2, 1f));
            Assert.Null(world.DoingOf(world.Player).Ready);
            Assert.Equal(yawBeforeClear, player.YawDegrees, 0.001f);
            Assert.Empty(world.Strikes.Shots.ToArray());
        });
    }

    private static float WrapDegrees(float deg)
    {
        float r = deg % 360f;
        if (r > 180f) r -= 360f;
        if (r < -180f) r += 360f;
        return r;
    }
}
