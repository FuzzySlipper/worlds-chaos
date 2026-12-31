using System.Numerics;
using Chaos.Field;
using Chaos.Land;
using Chaos.Player;
using Chaos.Range;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

/// <summary>
/// Headless real-Engine proofs for Chaos's first-person camera on Rusty Worlds' <see cref="FirstPersonView"/>
/// and <see cref="ViewTuning"/> (#13176 part 1): baseline 75° world / 55.1° hand lenses, eye heights at rest,
/// crouched, on stairs, in water, and across a 64 m origin rebase while walking, consistent single <see cref="Gaze"/>
/// across use prompts, shots and iron sights at narrow vs wide FOV, mouse sensitivity/inversion and zero-step
/// redraws, portrait FOV override, free flight cuts, and relief-map return in valley and Watchhouse.
/// </summary>
public sealed class PlayerViewTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private sealed class Play(ChaosProduct game)
    {
        private ulong tick;

        internal void Update(int steps, double? hostSeconds = null, params ProductInputEvent[] input)
        {
            double host = hostSeconds ?? Math.Max(steps, 1) / 60.0;
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick, 60, (uint)steps, 0, 1.0 / 60.0, true, 1.0, 0, host);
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
    }

    [Fact]
    public void View_defaults_keep_baseline_lenses_and_align_sights_prompt_and_shots_at_two_field_widths()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                game.Start();
                ChaosWorld world = game.World;
                PlayerBody player = game.Player;
                Play play = new(game);

                // Baseline tuning and camera sample match pre-#13176 Chaos exactly.
                Assert.Equal(75f, player.View.Tuning.WorldFovDegrees);
                Assert.Equal(FieldKit.VerticalFieldOfView, player.View.Tuning.HandFovDegrees);
                Assert.Equal(1f, player.View.Tuning.AimWorldScale);
                Assert.Equal(1f, player.View.Tuning.AimTurnScale);
                Assert.Equal(0.15f, player.View.Tuning.StandingEyeBelowTop);
                Assert.Equal(0.15f, player.View.Tuning.CrouchedEyeBelowTop);

                play.Frames(3);
                CameraSampleRequest baseline = player.LastSample;
                Assert.Equal(75d, baseline.Descriptor.Projection.FovYDegrees, 4);
                Assert.Equal(FieldKit.VerticalFieldOfView, baseline.Descriptor.ViewmodelFovYDegrees, 4);
                Assert.Equal(1d / 60d, baseline.DelaySeconds, 6);
                Assert.Equal(CameraInterpolation.Position, baseline.Interpolation);
                Assert.Equal(1.65f, player.Eyes.Y - player.Feet.Y, 0.01f);

                // Aim directly at Redgate's Quartermaster Chest at two field widths (55° vs 100°):
                // Gaze, use prompt and fixed 55.1° hand lens must agree identically.
                Assert.True(world.Things.TryGet(ChaosMap.RedgateChestId, out Usable chest));
                player.Place(chest.Placed.At + new Vector3(0f, 0f, 1.4f), 0f, onFloor: true);
                play.Frames(10);
                player.LookAt(chest.Placed.Bounds.Middle);

                (Gaze Gaze, string Prompt, double WorldFov, double HandFov) MeasurePrompt(string fovOption)
                {
                    engine.PlayerOptions.Change(new PlayerOptionChangeRequest("fieldOfView", fovOption));
                    play.Update(1);
                    CameraSampleRequest sample = player.LastSample;
                    return (
                        player.Gaze,
                        world.Prompt,
                        sample.Descriptor.Projection.FovYDegrees,
                        sample.Descriptor.ViewmodelFovYDegrees);
                }

                var narrowPrompt = MeasurePrompt("55");
                var widePrompt = MeasurePrompt("100");
                Assert.Equal(55d, narrowPrompt.WorldFov, 3);
                Assert.Equal(100d, widePrompt.WorldFov, 3);
                Assert.Equal(FieldKit.VerticalFieldOfView, narrowPrompt.HandFov, 3);
                Assert.Equal(FieldKit.VerticalFieldOfView, widePrompt.HandFov, 3);
                Assert.Equal(narrowPrompt.Gaze.Eyes, widePrompt.Gaze.Eyes);
                Assert.Equal(narrowPrompt.Gaze.Forward, widePrompt.Gaze.Forward);
                Assert.NotEmpty(narrowPrompt.Prompt);
                Assert.Equal(narrowPrompt.Prompt, widePrompt.Prompt);
            }

            // Compare carbine shot impact and iron-sight alignment on the firing range at 55° vs 100°
            // on an identical intact range parapet (a first shot craters earth cubes).
            Vector3 ShootAtFov(string fovOption, out double recordedWorldFov, out double recordedHandFov, out Gaze shotGaze)
            {
                engine.PlayerOptions.Change(new PlayerOptionChangeRequest("fieldOfView", fovOption));
                using ChaosProduct rangeGame = ChaosProduct.CreateCountry(engine, includeTrees: false);
                rangeGame.Start();
                ChaosWorld rangeWorld = rangeGame.World;
                PlayerBody rangePlayer = rangeGame.Player;
                Play rangePlay = new(rangeGame);

                rangeGame.JumpToSite(rangeWorld.Range.FiringPoint, yawDegrees: 90f);
                rangeWorld.Armory.Select("carbine");
                rangeWorld.Armory.SetLoadedAndReserve(WeaponIds.Carbine, 1, 10);
                // Aim slightly down onto the range earth parapet for a deterministic hit point.
                rangePlayer.LookBy(0, -4);
                rangePlay.Update(2, input: [new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Secondary, Edge = InputEdge.Pressed }]);
                // Hold aim long enough for carbine iron sights to finish raising (0.27 s).
                for (int i = 0; i < 20; i++) rangePlay.Update(1);
                shotGaze = rangePlayer.Gaze;
                recordedWorldFov = rangePlayer.LastSample.Descriptor.Projection.FovYDegrees;
                recordedHandFov = rangePlayer.LastSample.Descriptor.ViewmodelFovYDegrees;

                Vector3? hitPoint = null;
                Action<BallHit>? prev = rangeWorld.Powder.OnHit;
                rangeWorld.Powder.OnHit = hit =>
                {
                    hitPoint ??= hit.At;
                    prev?.Invoke(hit);
                };
                try
                {
                    rangePlay.Update(1, input: [new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed }]);
                    rangePlay.Update(1, input: [new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released }]);
                    for (int i = 0; i < 30 && hitPoint is null; i++) rangePlay.Update(1);
                }
                finally
                {
                    rangeWorld.Powder.OnHit = prev;
                    rangePlay.Update(1, input: [new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Secondary, Edge = InputEdge.Released }]);
                }
                Assert.True(hitPoint.HasValue, $"Expected carbine shot impact at {fovOption}° FOV.");
                return hitPoint!.Value;
            }

            Vector3 hit55 = ShootAtFov("55", out double fov55, out double hand55, out Gaze gaze55);
            Vector3 hit100 = ShootAtFov("100", out double fov100, out double hand100, out Gaze gaze100);
            Assert.Equal(55d, fov55, 3);
            Assert.Equal(100d, fov100, 3);
            Assert.Equal(FieldKit.VerticalFieldOfView, hand55, 3);
            Assert.Equal(FieldKit.VerticalFieldOfView, hand100, 3);
            Assert.Equal(gaze55.Eyes, gaze100.Eyes);
            Assert.Equal(gaze55.Forward, gaze100.Forward);
            Assert.True(Vector3.Distance(hit55, hit100) < 0.02f, $"Shot impact differed across FOVs: 55°={hit55}, 100°={hit100}");
        });
    }

    [Fact]
    public void Mouse_turning_sensitivity_inversion_and_zero_step_redraw_match_engine_rules()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            PlayerBody player = game.Player;
            Play play = new(game);
            play.Update(2);

            ProductInputEvent[] mouseMove =
            [
                new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 100f, Y = -50f },
            ];

            // Default mouse speed (100%) and normal vertical axis, on a zero-step redraw (host-time look).
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(steps: 0, hostSeconds: 1.0 / 60.0, input: mouseMove);
            float baseYaw = player.YawDegrees;
            float basePitch = player.PitchDegrees;
            Assert.InRange(baseYaw, 11.4f, 11.55f);   // 100 * 0.002 rad = 11.459°
            Assert.InRange(basePitch, 5.7f, 5.8f);    // -(-50) * 0.002 rad = +5.730°

            // Zero delta on another zero-step redraw causes zero rounding drift.
            LookState exact = player.Looks;
            play.Update(steps: 0, hostSeconds: 1.0 / 60.0);
            Assert.Equal(exact, player.Looks);

            // Double mouse speed (200%) + vertical inversion via Engine PlayerOptions.
            engine.PlayerOptions.Change(new PlayerOptionChangeRequest("mouseSpeed", "200"));
            engine.PlayerOptions.Change(new PlayerOptionChangeRequest("mouseInverted", "on"));
            player.Place(player.Feet, 0f, onFloor: true);
            play.Update(steps: 0, hostSeconds: 1.0 / 60.0, input: mouseMove);
            Assert.Equal(baseYaw * 2f, player.YawDegrees, 0.1f);
            Assert.Equal(-basePitch * 2f, player.PitchDegrees, 0.1f);
        });
    }

    [Fact]
    public void Crouch_stairs_water_and_64m_origin_rebase_emit_cuts_only_on_discontinuities()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            PlayerBody player = game.Player;
            Play play = new(game);

            // 1. Resting & crouching: no cut on crouch/stand, exact eye heights.
            play.Frames(3);
            Assert.Equal((byte)0, player.LastSample.Cut);
            float standEye = player.Eyes.Y - player.Feet.Y;
            Assert.Equal(1.65f, standEye, 0.01f);

            play.Tap(KeyC, steps: 2);
            Assert.True(player.Crouched);
            Assert.Equal((byte)0, player.LastSample.Cut);
            Assert.Equal(0.95f, player.Eyes.Y - player.Feet.Y, 0.01f);

            play.Tap(KeyC, steps: 2);
            Assert.False(player.Crouched);
            Assert.Equal((byte)0, player.LastSample.Cut);
            Assert.Equal(1.65f, player.Eyes.Y - player.Feet.Y, 0.01f);

            // 2. Real stairs (two 12.5 cm voxel steps built ahead of the player in Redgate square):
            //    climbing smooths with CameraInterpolation.Position and emits Cut = 0 throughout.
            Vector3 stairStartLocal = world.Layout.RotateRedgateLocal(new Vector3(1.5f, 0f, 1.0f));
            float walkYaw = world.Layout.RotateRedgateYaw(MathF.PI) * (180f / MathF.PI);
            (Vector3 s1Min, Vector3 s1Max) = ChaosStructures.TransformBox(
                new Vector3(0.0f, 0.0f, 2.5f), new Vector3(3.0f, 0.125f, 4.5f),
                world.Layout.RedgateOrigin, world.Layout.RedgateQuarterTurns);
            (Vector3 s2Min, Vector3 s2Max) = ChaosStructures.TransformBox(
                new Vector3(0.0f, 0.125f, 3.5f), new Vector3(3.0f, 0.250f, 4.5f),
                world.Layout.RedgateOrigin, world.Layout.RedgateQuarterTurns);
            PlaceVoxelBox(country, s1Min, s1Max, ChaosStructureSlot.StoneMasonry);
            PlaceVoxelBox(country, s2Min, s2Max, ChaosStructureSlot.StoneMasonry);

            player.Place(world.Roster.InScene(ChaosMap.Redgate, stairStartLocal), walkYaw, onFloor: true);
            play.Frames(3);
            Assert.Equal((byte)0, player.LastSample.Cut);
            float feetBeforeStairs = player.Feet.Y;

            play.Update(1, input: [Play.Key(KeyW)]);
            for (int i = 0; i < 42; i++)
            {
                play.Update(1);
                Assert.Equal((byte)0, player.LastSample.Cut);
                Assert.Equal(CameraInterpolation.Position, player.LastSample.Interpolation);
            }
            play.Update(1, input: [Play.Key(KeyW, InputEdge.Released)]);
            Assert.True(player.Feet.Y > feetBeforeStairs + 0.18f, $"Expected stair climb > 0.18 m, got {player.Feet.Y - feetBeforeStairs:0.000} m");
            Assert.Equal(1.65f, player.Eyes.Y - player.Feet.Y, 0.01f);

            // 3. Water: find a real shallow inland water column where water surface sits above the player's feet,
            //    verify baseline eye alignment (standing & crouched) and zero spurious cuts while wading.
            (double waterX, double waterZ, ChaosColumn waterCol) = FindShallowWaterColumn(country.Land);
            output.WriteLine($"Shallow water spot: ({waterX:0.0}, {waterZ:0.0}) kind={waterCol.WaterKind} waterY={waterCol.WaterY:0.00} bedY={country.Land.HeightAt(waterX, waterZ):0.00}");
            game.SetView(waterX, waterZ, 0f, 0f, -8f);
            play.Frames(4);
            (double wfX, double wfY, double wfZ) = country.WorldFromLocal(player.Feet);
            ChaosColumn standingWater = country.Land.ColumnAt(wfX, wfZ);
            Assert.NotEqual(ChaosWaterKind.None, standingWater.WaterKind);
            Assert.True(standingWater.WaterY - wfY >= 0.20,
                $"Expected water surface above feet in shallow water, got waterY={standingWater.WaterY:0.00}, feetY={wfY:0.00}");
            Assert.Equal((byte)0, player.LastSample.Cut);
            Vector3 baselineWaterEye = player.Position + Vector3.UnitY * (player.Size.Height * 0.5f - 0.15f);
            Assert.Equal(baselineWaterEye, player.Eyes);
            CameraPose waterStandingDrawn = player.View.DrawnPose(player.Gaze, game.BodyMotion.ViewOffset, player.Input.CameraMotion, default, worldHeld: false, out _);
            Assert.Equal(waterStandingDrawn.Position, player.LastSample.Descriptor.Pose.Position);
            Assert.Equal(75d, player.LastSample.Descriptor.Projection.FovYDegrees, 4);
            Assert.Equal(FieldKit.VerticalFieldOfView, player.LastSample.Descriptor.ViewmodelFovYDegrees, 4);

            // Crouch in shallow water: eye height drops to 0.95 m above feet with Cut = 0.
            play.Tap(KeyC, steps: 2);
            Assert.True(player.Crouched);
            Assert.Equal((byte)0, player.LastSample.Cut);
            Assert.Equal(player.Position + Vector3.UnitY * (player.Size.Height * 0.5f - 0.15f), player.Eyes);
            CameraPose waterCrouchedDrawn = player.View.DrawnPose(player.Gaze, game.BodyMotion.ViewOffset, player.Input.CameraMotion, default, worldHeld: false, out _);
            Assert.Equal(waterCrouchedDrawn.Position, player.LastSample.Descriptor.Pose.Position);
            play.Tap(KeyC, steps: 2);
            Assert.False(player.Crouched);
            Assert.Equal((byte)0, player.LastSample.Cut);

            // Wade forward through the shallow water with zero cuts and continuous Position interpolation.
            play.Update(1, input: [Play.Key(KeyW)]);
            bool stayedInWater = false;
            for (int i = 0; i < 12; i++)
            {
                play.Update(1);
                Assert.Equal((byte)0, player.LastSample.Cut);
                Assert.Equal(CameraInterpolation.Position, player.LastSample.Interpolation);
                CameraPose wadeDrawn = player.View.DrawnPose(player.Gaze, game.BodyMotion.ViewOffset, player.Input.CameraMotion, default, worldHeld: false, out _);
                Assert.Equal(wadeDrawn.Position, player.LastSample.Descriptor.Pose.Position);
                Assert.True(Vector3.Distance(player.Eyes, player.LastSample.Descriptor.Pose.Position) < 0.03f);
                Assert.Equal(1.65f, player.Eyes.Y - player.Feet.Y, 0.02f);
                (double wxNow, double wyNow, double wzNow) = country.WorldFromLocal(player.Feet);
                ChaosColumn nowCol = country.Land.ColumnAt(wxNow, wzNow);
                if (nowCol.WaterKind != ChaosWaterKind.None && nowCol.WaterY > wyNow + 0.15)
                    stayedInWater = true;
            }
            play.Update(1, input: [Play.Key(KeyW, InputEdge.Released)]);
            Assert.True(stayedInWater, "Expected player to remain wading with water above feet.");

            // 4. Walking continuously across a 64 m WorldOrigin rebase:
            //    exact step where origin rebases emits Cut = 1 while preserving facing and world eye continuity,
            //    then immediately returns to Cut = 0 on the next walking step.
            game.JumpToSite(country.Land.Redgate, yawDegrees: 90f);
            player.LookBy(0, -6.5);
            play.Frames(3);
            int rebasesBefore = country.OriginRebases;
            float yawBeforeRebase = player.YawDegrees;
            float pitchBeforeRebase = player.PitchDegrees;

            // Start ~1.2 m shy of the +X 64 m rebase threshold so normal walking crosses it quickly.
            (double startWx, _, double startWz) = country.WorldFromLocal(player.Feet);
            double targetWx = country.OriginX + ChaosVoxelCountry.RebaseThresholdMetres - 1.2;
            double groundY = ChaosVoxelPitch.Snap(country.Land.HeightAt(targetWx, startWz), ChaosVoxelPitch.Medium);
            player.Place(country.LocalFromWorld(targetWx, groundY, startWz), yawBeforeRebase, onFloor: true);
            player.LookBy(0, pitchBeforeRebase);
            play.Frames(3);
            Assert.Equal(rebasesBefore, country.OriginRebases);
            Assert.Equal((byte)0, player.LastSample.Cut);
            double prevWorldX = country.WorldFromLocal(player.Eyes).X;

            int cutsDuringWalk = 0;
            bool verifiedPostRebaseSmooth = false;
            play.Update(1, input: [Play.Key(KeyW)]);
            for (int i = 0; i < 60; i++)
            {
                int rebasesStepBefore = country.OriginRebases;
                play.Update(1);
                double curWorldX = country.WorldFromLocal(player.Eyes).X;
                // World-space eye continuity must never jump by 64 m across a rebase.
                Assert.True(Math.Abs(curWorldX - prevWorldX) < 0.5, $"World eye X jumped from {prevWorldX:0.00} to {curWorldX:0.00}");
                prevWorldX = curWorldX;

                if (country.OriginRebases > rebasesStepBefore)
                {
                    cutsDuringWalk++;
                    Assert.Equal((byte)1, player.LastSample.Cut);
                    Assert.Equal(yawBeforeRebase, player.YawDegrees, 0.01f);
                    Assert.Equal(pitchBeforeRebase, player.PitchDegrees, 0.01f);
                    Assert.Equal(1.65f, player.Eyes.Y - player.Feet.Y, 0.02f);
                    // Next walking frame must return to Cut = 0 cleanly.
                    play.Update(1);
                    Assert.Equal((byte)0, player.LastSample.Cut);
                    verifiedPostRebaseSmooth = true;
                    break;
                }
                Assert.Equal((byte)0, player.LastSample.Cut);
            }
            play.Update(1, input: [Play.Key(KeyW, InputEdge.Released)]);

            Assert.Equal(1, cutsDuringWalk);
            Assert.True(verifiedPostRebaseSmooth, "Expected walking step to cross the 64 m origin rebase threshold.");
        });
    }

    [Fact]
    public void Portrait_lens_flight_and_relief_map_return_in_valley_and_watchhouse_preserve_facing_and_cuts()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        ChaosProduct game = null!;
        Play play = null!;
        try
        {
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: false);
                game.Start();
                play = new(game);
                PlayerBody player = game.Player;

                // 1. Free flight enter/leave cuts and facing preservation.
                player.LookBy(42.5, -9.25);
                play.Frames(3);
                Assert.Equal((byte)0, player.LastSample.Cut);
                float savedYaw = player.YawDegrees;
                float savedPitch = player.PitchDegrees;

                game.SetFlying(true);
                play.Update(1);
                Assert.Equal((byte)1, player.LastSample.Cut);
                Assert.Equal(CameraInterpolation.Latest, player.LastSample.Interpolation);
                Assert.Equal(0d, player.LastSample.DelaySeconds);
                Assert.Equal(savedYaw, player.YawDegrees, 0.01f);
                Assert.Equal(savedPitch, player.PitchDegrees, 0.01f);

                play.Update(1);
                Assert.Equal((byte)0, player.LastSample.Cut);

                game.SetFlying(false);
                play.Update(1);
                Assert.Equal((byte)1, player.LastSample.Cut);
                Assert.Equal(CameraInterpolation.Position, player.LastSample.Interpolation);
                Assert.Equal(1d / 60d, player.LastSample.DelaySeconds, 6);
                Assert.Equal(savedYaw, player.YawDegrees, 0.01f);

                // 2. Portrait lens override in CottageParty uses FirstPersonView.WorldFovOverride and restores 75° on exit.
                game.GoTo("party");
                play.Update(2);
                Assert.Null(player.PortraitFov);
                Assert.Equal(75f, player.ViewFov, 0.01f);
                play.Tap(KeyP, steps: 2);
                Assert.NotNull(player.PortraitFov);
                Assert.InRange(player.ViewFov, 10f, 30f);
                Assert.Equal(player.PortraitFov!.Value, player.LastSample.Descriptor.Projection.FovYDegrees, 0.05);
                Assert.Equal(FieldKit.VerticalFieldOfView, player.LastSample.Descriptor.ViewmodelFovYDegrees, 0.05);
                game.JumpToSite(game.Country.Land.Redgate, yawDegrees: 25f);
                play.Update(2);
                Assert.Null(player.PortraitFov);
                Assert.Equal(75f, player.ViewFov, 0.01f);

                // 3. Cross into the Watchhouse apart interior.
                ChaosWorld world = game.World;
                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                float lookDoorYaw = Facing.Yaw(-Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw)) * (180f / MathF.PI);
                player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), lookDoorYaw, onFloor: true);
                play.Update(2);
                world.Look(player.Gaze);
                Assert.Null(world.UsePointed());
                Assert.True(world.Crossings.HoldsWorld);
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                PlayerBody player = game.Player;
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.False(world.IsOnValley);

                player.LookBy(-33.5, 7.5);
                play.Frames(3);
                Vector3 watchFeet = player.Feet;
                Vector3 watchEyes = player.Eyes;
                float watchYaw = player.YawDegrees;
                float watchPitch = player.PitchDegrees;

                // Open and close Relief Map inside the Watchhouse:
                // facing, eye height, active player camera and Cut = 1 are restored cleanly.
                Assert.True(game.OpenReliefMap());
                play.Update(4);
                game.CloseReliefMap();
                Assert.Equal((byte)1, player.LastSample.Cut);
                Assert.Equal(watchFeet, player.Feet);
                Assert.Equal(watchEyes, player.Eyes);
                Assert.Equal(watchYaw, player.YawDegrees, 0.01f);
                Assert.Equal(watchPitch, player.PitchDegrees, 0.01f);
                Assert.Equal(75d, player.LastSample.Descriptor.Projection.FovYDegrees, 3);
                Assert.Equal(FieldKit.VerticalFieldOfView, player.LastSample.Descriptor.ViewmodelFovYDegrees, 3);
            });
        }
        finally
        {
            host.Call(_ => game?.Dispose());
        }
    }

    private static void PlaceVoxelBox(ChaosVoxelCountry country, Vector3 worldMin, Vector3 worldMax, uint materialSlot)
    {
        const float pitch = ChaosVoxelPitch.Medium;
        int vx0 = (int)MathF.Floor(worldMin.X / pitch);
        int vx1 = (int)MathF.Ceiling(worldMax.X / pitch) - 1;
        int vy0 = (int)MathF.Floor(worldMin.Y / pitch);
        int vy1 = (int)MathF.Ceiling(worldMax.Y / pitch) - 1;
        int vz0 = (int)MathF.Floor(worldMin.Z / pitch);
        int vz1 = (int)MathF.Ceiling(worldMax.Z / pitch) - 1;

        List<(int X, int Y, int Z, ushort Slot)> edits = [];
        for (int vz = vz0; vz <= vz1; vz++)
        for (int vy = vy0; vy <= vy1; vy++)
        for (int vx = vx0; vx <= vx1; vx++)
            edits.Add((vx, vy, vz, (ushort)materialSlot));
        country.ApplyExternalEdits(edits.ToArray());
    }

    private static (double X, double Z, ChaosColumn Column) FindShallowWaterColumn(ChaosLand land)
    {
        // Search outward from the known seed-7 lake shore near (2240, 640) and river bridges for a shallow walkable column.
        foreach (var bridge in land.Bridges)
        {
            for (int dz = -24; dz <= 24; dz += 2)
            for (int dx = -24; dx <= 24; dx += 2)
            {
                double x = Math.Round(bridge.X) + dx;
                double z = Math.Round(bridge.Z) + dz;
                ChaosColumn col = land.ColumnAt(x, z);
                if (col.WaterKind == ChaosWaterKind.None || col.IsOnBridge) continue;
                double bedY = ChaosVoxelPitch.Snap(land.HeightAt(x, z), ChaosVoxelPitch.Medium);
                double depth = col.WaterY - bedY;
                if (depth is >= 0.35 and <= 0.95)
                    return (x, z, col);
            }
        }
        for (int r = 2; r <= 120; r += 2)
        {
            for (int i = 0; i < 36; i++)
            {
                double a = i * (Math.PI * 2 / 36);
                double x = Math.Round(2240 + Math.Cos(a) * r);
                double z = Math.Round(640 + Math.Sin(a) * r);
                ChaosColumn col = land.ColumnAt(x, z);
                if (col.WaterKind == ChaosWaterKind.None || col.IsOnBridge) continue;
                double bedY = ChaosVoxelPitch.Snap(land.HeightAt(x, z), ChaosVoxelPitch.Medium);
                double depth = col.WaterY - bedY;
                if (depth is >= 0.35 and <= 0.95)
                    return (x, z, col);
            }
        }
        throw new InvalidOperationException("Could not find a shallow water column in ChaosLand.");
    }
}
