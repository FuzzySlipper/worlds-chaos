using System.Diagnostics;
using System.Numerics;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class GroundGateTests
{
    private sealed class UpdateDriver(ChaosProduct game)
    {
        private ulong tick;
        private ulong frameIndex = 1;

        internal void Frame(uint steps, params ProductInputEvent[] events)
        {
            double rate = game.World.Play.Rate;
            ProductUpdateFacts facts = new ProductUpdateFacts(ProductLifecycleState.Running, frameIndex++, 1, 0, tick, 60, steps, 0, 1.0 / 60) with { GameplayRate = rate };
            tick += steps;
            game.Update(new ProductUpdate(facts, events));
        }

        internal void Tap(KeyboardControl key, uint steps = 1) =>
            Frame(steps, Key(key, InputEdge.Pressed), Key(key, InputEdge.Released));

        internal static ProductInputEvent Key(KeyboardControl key, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };

        internal static ProductInputEvent Pad(ControllerButton button, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };
    }

    private static bool PumpUntilReady(EngineTestHost host, ChaosProduct game, UpdateDriver driver, double maxSeconds = 12.0)
    {
        long start = Stopwatch.GetTimestamp();
        bool ready = false;
        while (!ready && Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds)
        {
            ready = host.Call(_ =>
            {
                // Match the real Engine: GameplayTime admits 0 fixed steps while Play.Rate == 0.
                uint steps = game.World.Play.Rate > 0 ? 1u : 0u;
                driver.Frame(steps);
                return game.World.CubeGroundReady && game.World.Play.HeldBy is null;
            });
            if (!ready) Thread.Sleep(4);
        }
        return ready;
    }

    [Fact]
    public void Attack_cast_and_use_do_nothing_while_ground_is_not_ready_then_kept_use_runs_once()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            UpdateDriver driver = new(game);
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;

            host.Call(_ =>
            {
                game.Start();

                // Stand in front of Redgate's West Gate lever looking directly at it.
                Vector3 leverStand = w.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0));
                Vector3 leverWorld = w.Layout.RedgateOrigin + leverStand;
                Vector3 leverScene = country.LocalFromWorld(leverWorld.X, leverWorld.Y, leverWorld.Z);
                game.Player.Place(leverScene, yawDegrees: 0, onFloor: true);
                Vector3 leverCenter = country.LocalFromWorld(
                    w.Layout.RedgateOrigin.X + w.Layout.WestGateLeverBox.Centre.X,
                    w.Layout.RedgateOrigin.Y + w.Layout.WestGateLeverBox.Centre.Y,
                    w.Layout.RedgateOrigin.Z + w.Layout.WestGateLeverBox.Centre.Z);
                game.Player.LookAt(leverCenter);
                driver.Frame(1);
                w.Look(game.Player.Gaze);
                Assert.Contains("Shut the West Gate", w.Prompt);
                Assert.False(w.Convoy.GateShut);

                // Streaming continues during held frames. Evict any returning chunks
                // before each input so every press in this sequence exercises the
                // NotReadyYet wait deterministically regardless of worker speed.
                void KeepUnloaded()
                {
                    country.NearRing.Fill(leverWorld.X + 400.0, leverWorld.Z);
                    Assert.False(w.RefreshCubeGround(game.Player.Feet, game.Player.Looks.YawRadians));
                    Assert.False(w.CubeGroundReady);
                    Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);
                }

                KeepUnloaded();
                Assert.Equal(0.0, w.Play.Rate);

                double clockBefore = w.Clock.Now;
                double playedBefore = game.Played;
                double focusBefore = w.FocusOf(w.Player);
                float breathBefore = w.PlayerBreath;
                Vector3 feetBefore = game.Player.Feet;

                // Press attack, cast, reload, jump, crouch, guard, and finally use while waiting for ground.
                driver.Tap(KeyU, steps: 1);
                Assert.Equal("attack", game.Presses.Kept?.Do);

                KeepUnloaded();
                driver.Tap(KeyG, steps: 1);
                Assert.Equal("cast", game.Presses.Kept?.Do);

                KeepUnloaded();
                driver.Tap(KeyR, steps: 0);
                Assert.Equal("reload", game.Presses.Kept?.Do);

                KeepUnloaded();
                driver.Frame(1, UpdateDriver.Key(Space), UpdateDriver.Key(KeyC), UpdateDriver.Key(KeyQ));
                KeepUnloaded();
                driver.Frame(0, UpdateDriver.Key(Space, InputEdge.Released), UpdateDriver.Key(KeyC, InputEdge.Released), UpdateDriver.Key(KeyQ, InputEdge.Released));

                KeepUnloaded();
                driver.Tap(KeyE, steps: 1);
                Assert.Equal("use", game.Presses.Kept?.Do);

                // Nothing began, nothing moved, and nothing was paid while waiting for ground.
                Assert.False(w.CubeGroundReady);
                Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);
                Assert.Equal(0.0, w.Play.Rate);
                Assert.Equal(clockBefore, w.Clock.Now);
                Assert.Equal(playedBefore, game.Played);
                Assert.Equal(feetBefore, game.Player.Feet);
                Assert.True(w.Armory.CarbineLoaded);
                Assert.False(w.Armory.IsReloading);
                Assert.Equal(focusBefore, w.FocusOf(w.Player));
                Assert.Equal(breathBefore, w.PlayerBreath);
                Assert.False(w.Casting.Occupied);
                Assert.False(w.Casting.Busy);
                Assert.True(w.DoingOf(w.Player).IsFree(Hands.Both));
                Assert.Empty(w.Strikes.Shots.ToArray());
                Assert.False(w.Convoy.GateShut);
                Assert.False(game.Player.Crouched);
                Assert.False(game.Player.InTheAir);
            });

            // Now pump frames across host.Call boundaries so real deferred streaming settles.
            Assert.True(PumpUntilReady(host, game, driver), $"Ground did not settle ({host.Call(_ => country.NearRing.DebugSettledState())}).");

            host.Call(_ =>
            {
                Assert.True(w.CubeGroundReady);
                Assert.Null(w.Play.HeldBy);
                Assert.Equal(1.0, w.Play.Rate);
                Assert.Null(game.Presses.Kept);

                // Only the kept final press ("use") ran, and it ran once.
                Assert.True(w.Convoy.GateShut);
                Assert.True(w.Armory.CarbineLoaded);
                Assert.False(w.Armory.IsReloading);
                Assert.False(w.Casting.Occupied);
                Assert.Equal(100.0, w.FocusOf(w.Player));
                Assert.Empty(w.Strikes.Shots.ToArray());

                // Stepping further must not double-fire the buffered use.
                for (int i = 0; i < 15; i++) driver.Frame(1);
                Assert.True(w.Convoy.GateShut);
                Assert.True(w.Armory.CarbineLoaded);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Buffered_attack_and_buffered_cast_each_begin_once_when_unstreamed_ground_settles()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            UpdateDriver driver = new(game);
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;

            // Part A: place player onto unstreamed ground 120 m down the road, press attack, then let ground settle.
            host.Call(_ =>
            {
                game.Start();
                var spot = w.Convoy.ReturnRoad.At(120.0);
                Vector3 local = country.LocalFromWorld(spot.Feet.X, spot.Feet.Y, spot.Feet.Z);
                game.Player.Place(local, yawDegrees: 0, onFloor: true);
                w.SyncCubeGroundAfterJump(country, local, 0);

                Assert.False(w.CubeGroundReady);
                Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);

                driver.Tap(KeyU, steps: 0);
                Assert.Equal("attack", game.Presses.Kept?.Do);
                Assert.True(w.Armory.CarbineLoaded);
                Assert.Equal(24, w.Armory.ReserveCarbine);
                Assert.Empty(w.Strikes.Shots.ToArray());
            });

            Assert.True(PumpUntilReady(host, game, driver), "Unstreamed road spot for attack did not settle.");

            host.Call(_ =>
            {
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(w.Player));
                Assert.Null(w.Play.HeldBy);
                Assert.Null(game.Presses.Kept);
                // Carbine fired once when ground settled.
                Assert.False(w.Armory.CarbineLoaded);
                Assert.Equal(24, w.Armory.ReserveCarbine);

                for (int i = 0; i < 30; i++) driver.Frame(1);
                Assert.False(w.Armory.CarbineLoaded);
                Assert.Equal(24, w.Armory.ReserveCarbine);
            });

            // Part B: move another 120 m onto fresh unstreamed ground, press weave cast (Bolt), then let ground settle.
            host.Call(_ =>
            {
                var spot = w.Convoy.ReturnRoad.At(260.0);
                Vector3 local = country.LocalFromWorld(spot.Feet.X, spot.Feet.Y, spot.Feet.Z);
                game.Player.Place(local, yawDegrees: 0, onFloor: true);
                game.Player.LookBy(0, 25); // aim slightly upward so Bolt flies unobstructed
                w.SyncCubeGroundAfterJump(country, local, 0);

                Assert.False(w.CubeGroundReady);
                Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);

                driver.Tap(KeyG, steps: 0);
                Assert.Equal("cast", game.Presses.Kept?.Do);
                Assert.False(w.Casting.Occupied);
                Assert.Equal(100.0, w.FocusOf(w.Player));
                Assert.Empty(w.Strikes.Shots.ToArray());
            });

            Assert.True(PumpUntilReady(host, game, driver), "Unstreamed road spot for cast did not settle.");

            host.Call(_ =>
            {
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(w.Player));
                Assert.Null(w.Play.HeldBy);
                Assert.Null(game.Presses.Kept);
                Assert.True(w.Casting.Occupied);

                // Step through Bolt wind-up and verify it pays once (cost = 4) and does not double-cast.
                int sawShot = 0;
                for (int i = 0; i < 45; i++)
                {
                    driver.Frame(1);
                    if (!w.Strikes.Shots.IsEmpty && sawShot == 0) sawShot = w.Strikes.Shots.Length;
                }
                Assert.Equal(1, sawShot);
                Assert.InRange(w.FocusOf(w.Player), 95.5, 98.5);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Screens_and_hotbar_consumables_do_nothing_while_waiting_for_ground()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            UpdateDriver driver = new(game);
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;

            // Injure player so bandage (slot 9) and hardtack (slot 0) would otherwise consume items.
            w.Harm.Hurt(w.Player, new Blow(6, "test-bruise", null));
            w.Bodies.Change(w.Player, w.Living.Breath, -30);
            double healthBefore = w.PlayerHealth;
            float breathBefore = w.PlayerBreath;
            ulong bandagesBefore = w.PlayerItemCount(ChaosGoods.Bandage.Id);
            ulong hardtackBefore = w.PlayerItemCount(ChaosGoods.Hardtack.Id);
            Assert.True(bandagesBefore > 0 && hardtackBefore > 0);

            (double px, _, double pz) = country.WorldFromLocal(game.Player.Feet);
            // A zero-step frame still runs streaming. The previous key can
            // finish bringing the player's ground back before the next key.
            foreach (KeyboardControl key in new[] { KeyM, KeyI, KeyB, KeyF, Digit9, Digit0 })
            {
                if (w.RefreshCubeGround(game.Player.Feet, game.Player.Looks.YawRadians))
                    country.NearRing.Fill(px + 400.0, pz);
                Assert.False(w.RefreshCubeGround(game.Player.Feet, game.Player.Looks.YawRadians));
                Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);
                driver.Tap(key, steps: 0);
            }

            Assert.False(game.IsReliefMapOpen);
            Assert.False(w.IsPackOrHotbarOpen);
            Assert.False(w.Casting.Folio.Open);
            Assert.Equal(healthBefore, w.PlayerHealth);
            Assert.Equal(breathBefore, w.PlayerBreath);
            Assert.Equal(bandagesBefore, w.PlayerItemCount(ChaosGoods.Bandage.Id));
            Assert.Equal(hardtackBefore, w.PlayerItemCount(ChaosGoods.Hardtack.Id));
            Assert.Null(game.Presses.Kept);
        });
    }

    [Fact]
    public void Releasing_active_channel_while_waiting_for_ground_clears_kept_up_without_draining_focus()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            UpdateDriver driver = new(game);
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;
            double focusAtWait = 0;

            host.Call(_ =>
            {
                game.Start();
                game.GoTo("range");
                // Draw spell hands (Button3) and cycle twice to Beam (Button5 x 2), matching PlayerCastingTests.
                driver.Frame(30, UpdateDriver.Pad(ControllerButton.Button3), UpdateDriver.Pad(ControllerButton.Button3, InputEdge.Released));
                driver.Frame(1, UpdateDriver.Pad(ControllerButton.Button5), UpdateDriver.Pad(ControllerButton.Button5, InputEdge.Released));
                driver.Frame(1, UpdateDriver.Pad(ControllerButton.Button5), UpdateDriver.Pad(ControllerButton.Button5, InputEdge.Released));
                Assert.Equal(ChaosSpells.Beam, w.Casting.Name);

                // Hold Button7 until Beam is actively channelling in KeptUp.
                driver.Frame(40, UpdateDriver.Pad(ControllerButton.Button7));
                Assert.Equal(ChaosSpells.Beam, Assert.Single(w.Strikes.KeptUp.ToArray()).With.Name);
                focusAtWait = w.FocusOf(w.Player);

                // Evict the near ring and refresh so the player waits on unstreamed ground.
                (double px, double _, double pz) = country.WorldFromLocal(game.Player.Feet);
                country.NearRing.Fill(px + 400.0, pz);
                Assert.False(w.RefreshCubeGround(game.Player.Feet, game.Player.Looks.YawRadians));
                Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);

                // Release Button7 on a zero-step waiting frame while ground is not ready.
                driver.Frame(0, UpdateDriver.Pad(ControllerButton.Button7, InputEdge.Released));
                Assert.Equal(ChaosWorld.NotReadyYet, w.Play.HeldBy);
                Assert.Equal(focusAtWait, w.FocusOf(w.Player));
            });

            // Let terrain settle across host.Call boundaries.
            Assert.True(PumpUntilReady(host, game, driver), $"Ground did not settle ({host.Call(_ => country.NearRing.DebugSettledState())}).");

            host.Call(_ =>
            {
                Assert.True(w.CubeGroundReady);
                Assert.Null(w.Play.HeldBy);

                // First resumed step must immediately clear KeptUp; subsequent steps must not drain focus.
                driver.Frame(1);
                Assert.Empty(w.Strikes.KeptUp.ToArray());
                Assert.Equal(focusAtWait, w.FocusOf(w.Player));

                for (int i = 0; i < 20; i++) driver.Frame(1);
                Assert.Empty(w.Strikes.KeptUp.ToArray());
                Assert.Equal(focusAtWait, w.FocusOf(w.Player));
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }
}
