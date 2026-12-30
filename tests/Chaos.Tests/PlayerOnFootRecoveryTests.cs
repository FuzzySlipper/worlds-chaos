using System.Numerics;
using Chaos.Land;
using Chaos.Player;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Walking;
using static Chaos.World.ChaosSpells;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

/// <summary>
/// Headless real-Engine proofs for Chaos's live player on Rusty Worlds' <see cref="OnFoot"/> (#13165)
/// and <see cref="BodyRecovery"/> (#13168): low-roof crouch + save/reload, wall blocking + swept shoves
/// without residual slide or extra travel cost, ground-edit penetration recovery across rebases, stale
/// remembered spots, pending colliders, shut gates, closed doors and broken bridges, plus Beam 35% speed
/// and casting jump suppression across standing and crouched stances (#13175).
/// </summary>
public sealed class PlayerOnFootRecoveryTests
{
    private const float Step = 1f / 60f;
    private static readonly FpsInputFrame Still = default;
    private static readonly FpsInputFrame Forward = new(new Vector2(0f, 1f), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    private sealed class Play(ChaosProduct game)
    {
        private ulong tick;

        internal void Update(int steps, params ProductInputEvent[] input)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick, 60, (uint)steps, 0, 1.0 / 60);
            tick += (uint)steps;
            game.Update(new ProductUpdate(facts, input));
        }

        internal void Tap(KeyboardControl key, int steps = 1) => Update(steps, Key(key), Key(key, InputEdge.Released));

        internal static ProductInputEvent Key(KeyboardControl key, InputEdge edge = InputEdge.Pressed) =>
            new() { Kind = InputEventKind.Key, Keyboard = key, Edge = edge };
    }

    [Fact]
    public void Crouch_under_low_beam_survives_save_reload_stays_blocked_and_stands_when_clear()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            float floorY;
            Vector3 underBeamWorld;
            float walkYawDegrees;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                game.Start();
                ChaosWorld world = game.World;
                ChaosVoxelCountry country = game.Country;
                Play play = new(game);

                // Place a real 12.5 cm low stone beam (1.375 m clearance) across open cobbles in Redgate's south-east square.
                Vector3 approachLocal = world.Layout.RotateRedgateLocal(new Vector3(1.5f, 0f, 2.0f));
                Vector3 beamMinLocal = new(-1.0f, 1.375f, 3.75f);
                Vector3 beamMaxLocal = new(4.0f, 2.25f, 6.25f);
                (Vector3 beamMinW, Vector3 beamMaxW) = ChaosStructures.TransformBox(beamMinLocal, beamMaxLocal, world.Layout.RedgateOrigin, world.Layout.RedgateQuarterTurns);
                floorY = world.Layout.RedgateOrigin.Y;
                PlaceVoxelBox(country, beamMinW, beamMaxW, ChaosStructureSlot.StoneMasonry);

                // Stand facing south (+Z in Redgate local) toward the low beam.
                walkYawDegrees = world.Layout.RotateRedgateYaw(MathF.PI) * (180f / MathF.PI);
                Vector3 startScene = world.Roster.InScene(ChaosMap.Redgate, approachLocal);
                game.Player.Place(startScene, walkYawDegrees, onFloor: true);
                play.Update(4);

                // Switch crouch on via real KeyC press and walk underneath the low beam.
                play.Tap(KeyC, steps: 2);
                Assert.True(game.Player.Crouched);
                Assert.True(world.PlayerCrouches);
                Assert.Equal(1.1f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);

                play.Update(1, Play.Key(KeyW));
                for (int i = 0; i < 45; i++) play.Update(1);
                play.Update(1, Play.Key(KeyW, InputEdge.Released));

                (double ux, double uy, double uz) = country.WorldFromLocal(game.Player.Feet);
                underBeamWorld = new((float)ux, (float)uy, (float)uz);
                Vector3 underLocal = ChaosStructures.RotateQuarter(underBeamWorld - world.Layout.RedgateOrigin, -world.Layout.RedgateQuarterTurns);
                Assert.InRange(underLocal.Z, 4.1f, 5.9f);
                Assert.True(game.Player.Crouched);
                Assert.Equal(1.1f - 0.15f, game.Player.Eyes.Y - game.Player.Feet.Y, 0.01f);

                // Quit-save while crouched beneath the beam.
                game.Shutdown();
            }

            // Reload from persisted save and confirm crouched pose, roster body, and floor position survived.
            using (ChaosProduct reloaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false))
            {
                reloaded.Start();
                ChaosWorld world = reloaded.World;
                Play play = new(reloaded);

                Assert.True(reloaded.Player.Crouched);
                Assert.True(world.PlayerCrouches);
                Assert.Equal(1.1f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);
                (double rx, double ry, double rz) = reloaded.Country.WorldFromLocal(reloaded.Player.Feet);
                Assert.InRange(Vector2.Distance(new((float)rx, (float)rz), new(underBeamWorld.X, underBeamWorld.Z)), 0f, 0.1f);
                Assert.InRange((float)ry, floorY - 0.05f, floorY + 0.08f);

                // Stepping without pressing KeyC keeps the player crouched (no spurious stand-up on reload).
                play.Update(5);
                Assert.True(reloaded.Player.Crouched);
                Assert.False(reloaded.Player.StandWaits);

                // Try standing via KeyC while still blocked under the beam: stays crouched and waits for headroom.
                play.Tap(KeyC, steps: 2);
                Assert.True(reloaded.Player.Crouched);
                Assert.True(reloaded.Player.LastStep.StandBlocked);
                Assert.True(reloaded.Player.StandWaits);
                Assert.False(reloaded.Player.AboutTo);
                Assert.True(world.PlayerCrouches);
                Assert.Equal(1.1f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);
                Assert.Equal(1.1f - 0.15f, reloaded.Player.Eyes.Y - reloaded.Player.Feet.Y, 0.01f);

                // Save and reload a second time while StandWaits is active to prove OnFootState survives serialization.
                reloaded.Shutdown();
            }

            using (ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false))
            {
                resumed.Start();
                ChaosWorld world = resumed.World;
                Play play = new(resumed);

                Assert.True(resumed.Player.Crouched);
                Assert.True(resumed.Player.StandWaits);
                Assert.False(resumed.Player.AboutTo);

                // Walk clear out the far side of the low beam: stands automatically on the exact step headroom clears.
                int transitions = 0;
                play.Update(1, Play.Key(KeyW));
                for (int i = 0; i < 90; i++)
                {
                    float feetYBefore = resumed.Player.Feet.Y;
                    play.Update(1);
                    if (resumed.Player.LastStep.StanceChanged)
                    {
                        transitions++;
                        Assert.False(resumed.Player.Crouched);
                        Assert.False(resumed.Player.StandWaits);
                        Assert.False(world.PlayerCrouches);
                        Assert.Equal(1.8f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);
                        Assert.Equal(1.8f - 0.15f, resumed.Player.Eyes.Y - resumed.Player.Feet.Y, 0.01f);
                        Assert.InRange(resumed.Player.Feet.Y - feetYBefore, -0.03f, 0.03f);
                    }
                }
                play.Update(1, Play.Key(KeyW, InputEdge.Released));

                Assert.Equal(1, transitions);
                Assert.False(resumed.Player.Crouched);
                Assert.False(resumed.Player.StandWaits);
                Assert.False(world.PlayerCrouches);
                Assert.Null(resumed.Player.LastRecovery);
                Assert.Empty(world.Warned);
            }
        });
    }

    [Fact]
    public void Wall_push_earns_no_travel_or_breath_cost_and_swept_shove_has_no_residual_slide()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;

            // Sprint stays off in baseline even if requested.
            player.Sprint(true);
            Assert.False(player.OnFoot.SprintOn);

            // Walk right up against Redgate's solid west curtain wall (south of the West Gate archway).
            Vector3 nearWall = world.Layout.RotateRedgateLocal(new Vector3(-18.8f, 0f, 8.0f));
            float intoWallYaw = world.Layout.RotateRedgateYaw(-MathF.PI / 2f) * (180f / MathF.PI);
            player.Place(world.Roster.InScene(ChaosMap.Redgate, nearWall), intoWallYaw, onFloor: true);
            for (int i = 0; i < 60; i++) game.Step(Forward, Step);

            // Drain some breath so we can confirm wall-pushing does not impede Living breath recovery or earn steps.
            world.Bodies.Change(world.Player, world.Living.Breath, -30);
            float breathBefore = world.PlayerBreath;
            long stepsAtWall = player.OnFoot.TotalSteps;
            Vector3 wallFeet = player.Feet;

            for (int i = 0; i < 60; i++)
            {
                game.Step(Forward, Step);
                Assert.Null(player.LastRecovery);
                Assert.Equal(0f, player.LastStep.Travelled);
                Assert.Equal(0, player.LastStep.StepsEarned);
                Assert.True(player.LastStep.Blocked);
                Assert.False(player.LastStep.Sprinting);
                Assert.False(player.Walking);
            }

            Assert.Equal(stepsAtWall, player.OnFoot.TotalSteps);
            Assert.InRange(Vector2.Distance(new(wallFeet.X, wallFeet.Z), new(player.Feet.X, player.Feet.Z)), 0f, 0.02f);
            Assert.True(world.PlayerBreath > breathBefore + 18f,
                $"Pushing against a wall should not pause breath recovery (before={breathBefore:F1}, after={world.PlayerBreath:F1}).");

            // Stand in open Redgate square and deliver a real Worlds swept shove (Doing.Takes -> Doing.Goes() -> OnFoot shove).
            Vector3 openSpot = world.Layout.RotateRedgateLocal(new Vector3(0f, 0f, 4.0f));
            player.Place(world.Roster.InScene(ChaosMap.Redgate, openSpot), yawDegrees: 0f, onFloor: true);
            for (int i = 0; i < 10; i++) game.Step(Still, Step);

            long stepsBeforeShove = player.OnFoot.TotalSteps;
            Vector3 beforeShoveFeet = player.Feet;
            Vector3 shoveDir = Vector3.UnitX;
            world.DoingOf(world.Player).Takes(HitDoes.Flinch, shoveDir * 0.45f, new ReelValues { Flinches = 0.25f });

            float totalShoved = 0f;
            for (int i = 0; i < 20; i++)
            {
                game.Step(Still, Step);
                Assert.Null(player.LastRecovery);
                Assert.Equal(0f, player.LastStep.Travelled);
                Assert.Equal(0, player.LastStep.StepsEarned);
                totalShoved += player.LastStep.Shoved;
            }

            Assert.True(totalShoved > 0.20f, $"Expected swept shove to move player > 0.20 m, moved {totalShoved:F3} m.");
            Assert.True(player.Feet.X - beforeShoveFeet.X > 0.20f);
            Assert.Equal(stepsBeforeShove, player.OnFoot.TotalSteps);

            // Once the shove ticks end, there must be ZERO residual slide on subsequent steps (preserving 180379d).
            Vector3 settledAfterShove = player.Feet;
            for (int i = 0; i < 20; i++)
            {
                game.Step(Still, Step);
                Assert.Null(player.LastRecovery);
                Assert.InRange(Vector2.Distance(new(settledAfterShove.X, settledAfterShove.Z), new(player.Feet.X, player.Feet.Z)), 0f, 0.002f);
            }

            // A huge blast-scale single-step shove is safely clamped by OnFoot without throwing UnresolvedPenetration or coasting.
            Vector3 beforeBlastShove = player.Feet;
            string place = world.RecoveryPlace;
            Vector3 offset = world.SceneOffset(place);
            player.Step(Still, Step, world.Obstacles, shove: new Vector3(4.0f, 0f, 0f),
                ground: world.Walk, place: place, placeOffset: offset, groundRevision: world.RecoveryGroundRevision);
            Assert.Null(player.LastRecovery);
            Assert.True(player.LastStep.Shoved > 0.05f);
            Assert.Equal(0f, player.LastStep.Travelled);
            Vector3 afterBlastShove = player.Feet;
            Assert.True(afterBlastShove.X > beforeBlastShove.X + 0.05f);

            player.Step(Still, Step, world.Obstacles, ground: world.Walk, place: place, placeOffset: offset, groundRevision: world.RecoveryGroundRevision);
            Assert.Null(player.LastRecovery);
            Assert.InRange(Vector2.Distance(new(afterBlastShove.X, afterBlastShove.Z), new(player.Feet.X, player.Feet.Z)), 0f, 0.002f);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Ground_edit_recovery_agrees_across_player_roster_camera_and_handles_origin_stale_spot_and_pending_colliders()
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

            // 1. Walk in open Redgate square so BodyRecovery records a grounded LastSound in Valley place coordinates.
            Vector3 openStart = world.Layout.RotateRedgateLocal(new Vector3(0f, 0f, 4.0f));
            player.Place(world.Roster.InScene(ChaosMap.Redgate, openStart), yawDegrees: 0f, onFloor: true);
            for (int i = 0; i < 20; i++) game.Step(Forward, Step);
            Assert.NotNull(player.Recovery.LastSound);
            Assert.Equal(ChaosMap.Valley, player.Recovery.LastSound!.Value.Place);

            // Place a real 12.5 cm 3x3 stone column engulfing the player's current capsule on all four sides.
            (double sx, double sy, double sz) = country.WorldFromLocal(player.Feet);
            Vector3 stuckWorld = new((float)sx, (float)sy, (float)sz);
            var engulf1 = PlaceEngulfingColumn(country, stuckWorld, height: 2.0f, ChaosStructureSlot.StoneMasonry);

            // Run a full product update (StepWorld + StepCubeGround + Publish) so player, roster, and camera update together.
            play.Update(1);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            Assert.True(player.LastRecovery.Value.Moved);

            // Player, roster, place spot, and camera eye height all agree after recovery.
            Vector3 recoveredFeet = player.Feet;
            Assert.True(Vector3.Distance(country.LocalFromWorld(stuckWorld.X, stuckWorld.Y, stuckWorld.Z), recoveredFeet) > 0.3f);
            Assert.InRange(Vector3.Distance(recoveredFeet, world.PlayerSceneFeet), 0f, 0.001f);
            Assert.InRange(Vector3.Distance(recoveredFeet, world.Roster.StandingOf(world.Player).Feet), 0f, 0.001f);
            Vector3 spotInScene = country.LocalFromWorld(
                world.Atlas.In(ChaosMap.Valley, world.PlayerSpot).Feet.X,
                world.Atlas.In(ChaosMap.Valley, world.PlayerSpot).Feet.Y,
                world.Atlas.In(ChaosMap.Valley, world.PlayerSpot).Feet.Z);
            Assert.InRange(Vector3.Distance(recoveredFeet, spotInScene), 0f, 0.01f);
            Assert.Equal(player.Size, world.Roster.StandingOf(world.Player).Body);
            Assert.Equal(1.8f - 0.15f, player.Eyes.Y - player.Feet.Y, 0.01f);

            // Follow-up step succeeds cleanly without triggering recovery again.
            play.Update(2);
            Assert.Null(player.LastRecovery);
            Assert.True(player.Grounded);

            // Clear the test pillar before the next check.
            country.ClearExternalEdits(engulf1);
            world.NotifyVoxelsEdited();

            // 2. Origin rebase (64 m shift) keeps place-coordinate LastSound exact.
            Vector3 rebaseBase = world.Layout.RotateRedgateLocal(new Vector3(2.0f, 0f, 5.0f));
            Vector3 rebaseScene = world.Roster.InScene(ChaosMap.Redgate, rebaseBase);
            player.Place(rebaseScene, yawDegrees: 0f, onFloor: true);
            game.Step(Still, Step);
            (double bx, double by, double bz) = country.WorldFromLocal(player.Feet);
            Spot rememberedBeforeRebase = new(ChaosMap.Valley, new Vector3((float)bx, (float)by, (float)bz + 0.625f), 0f);
            player.Recovery.NoteHealthy(rememberedBeforeRebase, player.Size, CharacterStance.Standing, grounded: true);

            (long oxBefore, long ozBefore) = world.CurrentOrigin;
            world.PrepareOriginWorld(oxBefore + ChaosWorld.OriginQuantum, ozBefore);
            (long oxAfter, long ozAfter) = world.CurrentOrigin;
            Assert.Equal(oxBefore + ChaosWorld.OriginQuantum, oxAfter);
            Assert.Equal(ozBefore, ozAfter);

            // Engulf the player after the 64 m origin move: Remembered spot in Valley place coords still wins!
            var engulf2 = PlaceEngulfingColumn(country, new((float)bx, (float)by, (float)bz), height: 2.0f, ChaosStructureSlot.StoneMasonry);

            play.Update(1);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            Assert.Equal(RecoverySource.Remembered, player.LastRecovery.Value.Report.Source);
            (double afterRx, double afterRy, double afterRz) = country.WorldFromLocal(player.Feet);
            Assert.InRange(Vector2.Distance(new((float)afterRx, (float)afterRz), new(rememberedBeforeRebase.Feet.X, rememberedBeforeRebase.Feet.Z)), 0f, 0.06f);
            Assert.InRange(Vector3.Distance(player.Feet, world.Roster.StandingOf(world.Player).Feet), 0f, 0.001f);
            country.ClearExternalEdits(engulf2);
            world.NotifyVoxelsEdited();

            // 3. Stale remembered spot (remembered spot is now blocked by masonry): rejects stale spot and recovers Nearby.
            player.Place(world.Roster.InScene(ChaosMap.Redgate, rebaseBase), yawDegrees: 0f, onFloor: true);
            game.Step(Still, Step);
            (bx, by, bz) = country.WorldFromLocal(player.Feet);
            Spot staleRemembered = new(ChaosMap.Valley, new Vector3((float)bx, (float)by, (float)bz + 0.75f), 0f);
            player.Recovery.NoteHealthy(staleRemembered, player.Size, CharacterStance.Standing, grounded: true);

            var engulfCurrent = PlaceEngulfingColumn(country, new((float)bx, (float)by, (float)bz), height: 2.0f, ChaosStructureSlot.StoneMasonry);
            var blockRemembered = PlaceVoxelBox(country,
                new(staleRemembered.Feet.X - 0.375f, staleRemembered.Feet.Y, staleRemembered.Feet.Z - 0.375f),
                new(staleRemembered.Feet.X + 0.375f, staleRemembered.Feet.Y + 2.125f, staleRemembered.Feet.Z + 0.375f),
                ChaosStructureSlot.StoneMasonry);

            play.Update(1);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            Assert.NotEqual(RecoverySource.Remembered, player.LastRecovery.Value.Report.Source);
            (double nrX, _, double nrZ) = country.WorldFromLocal(player.Feet);
            Assert.True(Vector2.Distance(new((float)nrX, (float)nrZ), new(staleRemembered.Feet.X, staleRemembered.Feet.Z)) > 0.45f);
            country.ClearExternalEdits(engulfCurrent);
            country.ClearExternalEdits(blockRemembered);
            world.NotifyVoxelsEdited();

            // 4. Delayed / pending colliders: NEVER move the player while colliders are pending.
            player.Place(world.Roster.InScene(ChaosMap.Redgate, rebaseBase), yawDegrees: 0f, onFloor: true);
            game.Step(Still, Step);
            (bx, by, bz) = country.WorldFromLocal(player.Feet);
            Vector3 feetBeforePending = player.Feet;
            var engulfPending = PlaceEngulfingColumn(country, new((float)bx, (float)by, (float)bz), height: 2.0f, ChaosStructureSlot.StoneMasonry);

            // (a) Direct pending-collider step returns WaitingForColliders without moving.
            string place = world.RecoveryPlace;
            Vector3 placeOffset = world.SceneOffset(place);
            player.Step(Still, Step, world.Obstacles, ground: world.Walk, place: place, placeOffset: placeOffset,
                collidersPending: true, groundRevision: world.RecoveryGroundRevision);
            Assert.NotNull(player.LastRecovery);
            Assert.Equal(RecoveryOutcome.WaitingForColliders, player.LastRecovery!.Value.Outcome);
            Assert.False(player.LastRecovery.Value.Moved);
            Assert.Equal(feetBeforePending, player.Feet);

            // (b) When CubeGroundReady is false in StepWorld, player is held untouched.
            world.LoadedGround.SuspendCubeGround();
            Assert.False(world.CubeGroundReady);
            game.Step(Still, Step);
            Assert.Equal(feetBeforePending, player.Feet);

            // Once colliders are ready again, normal step recovers cleanly.
            Assert.True(world.LoadedGround.UpdateCubeGround(player.Feet, allowDeferredGrid: false));
            Assert.True(world.CubeGroundReady);
            play.Update(1);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            Assert.True(player.LastRecovery.Value.Moved);
            country.ClearExternalEdits(engulfPending);
            world.NotifyVoxelsEdited();
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Recovery_never_crosses_shut_gate_closed_door_or_broken_bridge()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            PlayerBody player = game.Player;

            // 1. Shut West Gate: engulfed inside Redgate just east of the shut gate with LastSound just outside on the west side.
            Vector3 leverFeet = world.Roster.InScene(ChaosMap.Redgate,
                world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0f }) + new Vector3(1.2f, 0f, 0f)));
            player.Place(leverFeet, yawDegrees: 0f, onFloor: true);
            game.Step(Still, Step);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.True(world.Convoy.GateShut);
            // Let the gate leaf finish swinging shut.
            for (int i = 0; i < 90 && world.Convoy.GateOpenFraction > 0.01f; i++) game.Step(Still, Step);
            Assert.InRange(world.Convoy.GateOpenFraction, 0f, 0.01f);

            Vector3 insideGateLocal = new(ChaosMap.WestGateX + 0.55f, 0f, 0f);
            Vector3 outsideGateLocal = new(ChaosMap.WestGateX - 0.65f, 0f, 0f);
            Vector3 insideGateHint = world.Layout.RotateRedgateLocal(insideGateLocal) + world.Layout.RedgateOrigin;
            float gateFloorY = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(insideGateHint.X, insideGateHint.Z), ChaosVoxelPitch.Medium);
            Vector3 outsideGateWorld = world.Layout.RotateRedgateLocal(outsideGateLocal) + world.Layout.RedgateOrigin;
            outsideGateWorld.Y = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(outsideGateWorld.X, outsideGateWorld.Z), ChaosVoxelPitch.Medium);

            player.Place(country.LocalFromWorld(insideGateHint.X, gateFloorY, insideGateHint.Z), yawDegrees: 0f, onFloor: true);
            game.Step(Still, Step);
            (double igx, double igy, double igz) = country.WorldFromLocal(player.Feet);
            Vector3 insideGateWorld = new((float)igx, (float)igy, (float)igz);
            // Remember the spot on the locked/shut outside side (only 1.2 m away, closer than open room further inside).
            player.Recovery.NoteHealthy(new Spot(ChaosMap.Valley, outsideGateWorld, 0f), player.Size, CharacterStance.Standing, grounded: true);

            // Engulf the player inside the gate archway while the remembered spot sits just outside the shut gate.
            var gateEngulf = PlaceEngulfingColumn(country, insideGateWorld, height: 2.0f, ChaosStructureSlot.StoneMasonry);

            game.Step(Still, Step);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            (double gx, _, double gz) = country.WorldFromLocal(player.Feet);
            Vector3 recoveredGateLocal = ChaosStructures.RotateQuarter(
                new Vector3((float)gx, insideGateWorld.Y, (float)gz) - world.Layout.RedgateOrigin,
                -world.Layout.RedgateQuarterTurns);
            Assert.True(recoveredGateLocal.X > ChaosMap.WestGateX + 0.25f,
                $"Recovery crossed the shut West Gate! local={recoveredGateLocal}, report={player.LastRecovery.Value.Report.Reason}");
            Assert.True(player.LastRecovery.Value.Report.RejectedBarrier > 0 || player.LastRecovery.Value.Report.RejectedByGame > 0,
                $"Expected shut gate to reject crossing candidates: {player.LastRecovery.Value.Report.Reason}");
            country.ClearExternalEdits(gateEngulf);
            world.NotifyVoxelsEdited();

            // 2. Closed Northbank oak loading door: engulfed on outside with LastSound inside the depot behind the closed door.
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, Step);
            Vector3 outsideDoorLocal = new(5.375f, 0f, -2.125f);
            Vector3 insideDoorLocal = new(6.75f, 0f, -2.125f);
            Vector3 outsideDoorHint = world.Layout.RotateNorthbankLocal(outsideDoorLocal) + world.Layout.NorthbankOrigin;
            float doorFloorY = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(outsideDoorHint.X, outsideDoorHint.Z), ChaosVoxelPitch.Medium);
            Vector3 insideDoorWorld = world.Layout.RotateNorthbankLocal(insideDoorLocal) + world.Layout.NorthbankOrigin;
            insideDoorWorld.Y = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(insideDoorWorld.X, insideDoorWorld.Z), ChaosVoxelPitch.Medium);

            player.Place(country.LocalFromWorld(outsideDoorHint.X, doorFloorY, outsideDoorHint.Z), yawDegrees: 0f, onFloor: true);
            game.Step(Still, Step);
            (double odx, double ody, double odz) = country.WorldFromLocal(player.Feet);
            Vector3 outsideDoorWorld = new((float)odx, (float)ody, (float)odz);
            player.Recovery.NoteHealthy(new Spot(ChaosMap.Valley, insideDoorWorld, 0f), player.Size, CharacterStance.Standing, grounded: true);

            var doorEngulf = PlaceEngulfingColumn(country, outsideDoorWorld, height: 2.0f, ChaosStructureSlot.StoneMasonry);

            game.Step(Still, Step);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            (double dx, _, double dz) = country.WorldFromLocal(player.Feet);
            Vector3 recoveredDoorLocal = ChaosStructures.RotateQuarter(
                new Vector3((float)dx, outsideDoorWorld.Y, (float)dz) - world.Layout.NorthbankOrigin,
                -world.Layout.NorthbankQuarterTurns);
            Assert.True(recoveredDoorLocal.X < 6.0f,
                $"Recovery crossed Northbank's closed loading door! local={recoveredDoorLocal}, report={player.LastRecovery.Value.Report.Reason}");
            Assert.True(player.LastRecovery.Value.Report.RejectedBarrier > 0,
                $"Expected closed loading door to reject crossing candidates: {player.LastRecovery.Value.Report.Reason}");
            country.ClearExternalEdits(doorEngulf);
            world.NotifyVoxelsEdited();

            // 3. Broken bridge: remember a spot on side A of the cut, stand on side B, destroy the bridge, engulf side B.
            Assert.NotEmpty(world.Land.Bridges);
            ChaosBridgeCrossing bridge = world.Land.Bridges[0];
            List<ChaosBridgeSpan> spans = [.. world.Land.Structures.BridgeSpans.Where(s => s.BridgeIndex == bridge.Index)];
            Assert.NotEmpty(spans);

            // Pick the exact deepest span midpoint that DestroyBridge cuts (±2.0 m along the span).
            ChaosBridgeSpan cutSpan = spans[spans.Count / 2];
            double bestDepth = double.NegativeInfinity;
            foreach (ChaosBridgeSpan sp in spans)
            {
                double mx = 0.5 * (sp.X0 + sp.X1), mz = 0.5 * (sp.Z0 + sp.Z1);
                var g = world.Land.Map.At(mx, mz);
                double depth = g.InRiver ? g.RiverSurface - g.Elevation : double.NegativeInfinity;
                if (depth > bestDepth) { bestDepth = depth; cutSpan = sp; }
            }
            double cutCx = 0.5 * (cutSpan.X0 + cutSpan.X1);
            double cutCz = 0.5 * (cutSpan.Z0 + cutSpan.Z1);
            // Find cutAlong on the GrainRoad closest to (cutCx, cutCz) so Side A and Side B sit dead-centre on the intact deck/approaches.
            double cutAlong = bridge.DistanceAlongRoad;
            double bestDistSq = double.PositiveInfinity;
            for (double d = Math.Max(0, bridge.StartAlongRoad - 4); d <= Math.Min(world.Layout.GrainRoad.Length, bridge.EndAlongRoad + 4); d += 0.25)
            {
                Vector3 rp = world.Layout.GrainRoad.At(d).Feet;
                double dsq = (rp.X - cutCx) * (rp.X - cutCx) + (rp.Z - cutCz) * (rp.Z - cutCz);
                if (dsq < bestDistSq) { bestDistSq = dsq; cutAlong = d; }
            }

            // Jump to the bridge so 12.5 cm chunks & colliders around the bridge are loaded.
            Vector3 bridgeJumpLocal = country.JumpToWorld(cutCx, cutCz);
            player.Place(bridgeJumpLocal, yawDegrees: 0f, onFloor: true);
            world.SyncCubeGroundAfterJump(country, player.Feet, player.Looks.YawRadians);

            // Side A (-2.6 m along road) and Side B (+2.6 m along road) are ~5.2 m apart (< 6 m MaxRememberedDistance)
            // on opposite sides of the 4 m destroyed bridge gap!
            Vector3 sideAWorld = world.Layout.GrainRoad.At(Math.Max(0, cutAlong - 2.6)).Feet;
            Vector3 sideBWorld = world.Layout.GrainRoad.At(Math.Min(world.Layout.GrainRoad.Length, cutAlong + 2.6)).Feet;
            sideAWorld.Y = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(sideAWorld.X, sideAWorld.Z), ChaosVoxelPitch.Medium);
            sideBWorld.Y = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(sideBWorld.X, sideBWorld.Z), ChaosVoxelPitch.Medium);
            Vector2 roadAxis = Vector2.Normalize(new Vector2(sideBWorld.X - sideAWorld.X, sideBWorld.Z - sideAWorld.Z));

            // Destroy the bridge now: Side A and Side B remain intact decks separated by a 4 m chasm over the river.
            world.DestroyBridge(bridge.Index);
            Assert.True(world.Land.IsBridgeDestroyed(bridge.Index));

            // Stand on Side B, settle on the intact deck, and set LastSound on Side A across the broken span!
            player.Place(country.LocalFromWorld(sideBWorld.X, sideBWorld.Y, sideBWorld.Z), yawDegrees: 0f, onFloor: true);
            for (int i = 0; i < 4; i++) game.Step(Still, Step);
            Assert.True(player.Grounded, $"Expected player grounded on Side B intact deck, feet={player.Feet}");
            (double sbx, double sby, double sbz) = country.WorldFromLocal(player.Feet);
            Vector3 settledSideB = new((float)sbx, (float)sby, (float)sbz);
            player.Recovery.NoteHealthy(new Spot(ChaosMap.Valley, sideAWorld, 0f), player.Size, CharacterStance.Standing, grounded: true);

            // Engulf Side B right at the player's settled feet; room remains further out on Side B (+roadAxis).
            var bridgeEngulf = PlaceEngulfingColumn(country, settledSideB, height: 2.0f, ChaosStructureSlot.StoneMasonry);

            game.Step(Still, Step);
            Assert.NotNull(player.LastRecovery);
            Assert.True(player.LastRecovery!.Value.Outcome == RecoveryOutcome.Recovered, player.LastRecovery.Value.Report.Reason);
            Assert.NotEqual(RecoverySource.Remembered, player.LastRecovery.Value.Report.Source);
            Assert.True(player.LastRecovery.Value.Report.RejectedByGame > 0,
                $"Expected broken-bridge rule to actively reject remembered Side A across the breach: {player.LastRecovery.Value.Report.Reason}");

            (double brX, double brY, double brZ) = country.WorldFromLocal(player.Feet);
            float recoveredAlong = (float)((brX - cutCx) * roadAxis.X + (brZ - cutCz) * roadAxis.Y);
            Assert.True(recoveredAlong > 1.8f,
                $"Recovery crossed the broken bridge! along={recoveredAlong:F2}m (expected > +1.8m on Side B), report={player.LastRecovery.Value.Report.Reason}");
            ChaosColumn recCol = world.Land.ColumnAt(brX, brZ);
            Assert.False(recCol.WaterKind != ChaosWaterKind.None && brY < recCol.WaterY - 0.15,
                $"Recovery put player underwater at y={brY:F2} (waterY={recCol.WaterY:F2}).");

            // Even if Side B is boxed in with no local room at all, recovery holds on Side B rather than crossing the broken bridge to Side A.
            var sideBBox = PlaceVoxelBox(country,
                new(settledSideB.X - 1.5f, settledSideB.Y, settledSideB.Z - 1.5f),
                new(settledSideB.X + 1.5f, settledSideB.Y + 3.25f, settledSideB.Z + 1.5f),
                ChaosStructureSlot.StoneMasonry);
            player.Place(country.LocalFromWorld(settledSideB.X, settledSideB.Y, settledSideB.Z), yawDegrees: 0f, onFloor: true);
            player.Recovery.NoteHealthy(new Spot(ChaosMap.Valley, sideAWorld, 0f), player.Size, CharacterStance.Standing, grounded: true);
            game.Step(Still, Step);
            Assert.NotNull(player.LastRecovery);
            Assert.Equal(RecoveryOutcome.HeldNoCandidate, player.LastRecovery!.Value.Outcome);
            Assert.True(player.LastRecovery.Value.FirstNotice);

            country.ClearExternalEdits(sideBBox);
            country.ClearExternalEdits(bridgeEngulf);
            world.RestoreBridge(bridge.Index);
            Assert.Empty(world.Warned);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Beam_reduces_speed_to_35_percent_and_casting_suppresses_jumping_in_both_stances(bool crouched)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("range");
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;
            Play play = new(game);

            // Start on open flat firing-range ground facing due east (+X, yaw 90 deg) with plenty of runway.
            Vector3 laneStart = player.Feet;
            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: crouched);
            play.Update(6);
            Assert.Equal(crouched, player.Crouched);
            Assert.Equal(crouched, world.PlayerCrouches);
            Assert.Equal(crouched ? 1.1f : 1.8f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);

            // 1. Measure baseline walking speed in this stance.
            float normalSpeed = MeasureSteadyWalkSpeed(game, steps: 50);
            Assert.True(normalSpeed > 1.2f, $"Expected meaningful baseline walk speed, got {normalSpeed:F3} m/s.");
            Assert.Equal(crouched, player.Crouched);

            // 2. Verify jumping works normally when NOT casting (in both standing and crouched stance).
            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: crouched);
            play.Update(6);
            float baseFeetY = player.Feet.Y;
            play.Update(1, Play.Key(Space));
            float normalMaxLift = 0f;
            for (int i = 0; i < 30; i++)
            {
                play.Update(1);
                normalMaxLift = MathF.Max(normalMaxLift, player.Feet.Y - baseFeetY);
            }
            play.Update(1, Play.Key(Space, InputEdge.Released));
            for (int i = 0; i < 45 && !player.Grounded; i++) play.Update(1);
            Assert.True(normalMaxLift > 0.35f, $"Expected normal jump lift > 0.35 m (crouched={crouched}), got {normalMaxLift:F3} m.");

            // 3. Draw spell hands, choose Beam (slot 3), channel Beam, and verify 35% movement speed & jump suppression.
            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: crouched);
            play.Update(6);
            play.Tap(KeyV, steps: 30);
            play.Tap(Digit3, steps: 2);
            Assert.Equal(Beam, world.Casting.Name);

            // Hold KeyU to begin and sustain Beam channelling.
            play.Update(35, Play.Key(KeyU));
            Assert.True(world.Casting.Busy);
            Assert.Equal(Beam, world.Casting.Casting?.Name);
            Assert.Equal(crouched, player.Crouched);

            // Walk forward while channelling Beam: PlayerCasting.Movement applied ONCE -> ~35% of normal speed!
            float beamSpeed = MeasureSteadyWalkSpeed(game, steps: 50);
            float ratio = beamSpeed / normalSpeed;
            Assert.InRange(ratio, 0.30f, 0.40f);
            Assert.Equal(crouched, player.Crouched);
            Assert.Equal(crouched, world.PlayerCrouches);

            // Attempt to jump while channelling Beam (via Space key AND direct player.Jump()): suppressed!
            float beamFeetY = player.Feet.Y;
            play.Update(1, Play.Key(Space));
            player.Jump();
            float castMaxLift = 0f;
            for (int i = 0; i < 20; i++)
            {
                Assert.True(world.Casting.Busy);
                play.Update(1);
                castMaxLift = MathF.Max(castMaxLift, player.Feet.Y - beamFeetY);
                Assert.True(player.Grounded);
                Assert.False(player.InTheAir);
            }
            Assert.InRange(castMaxLift, -0.05f, 0.05f);

            // Release Beam and Space, wait for recovery, then confirm a non-Beam readied cast (Fireball)
            // still suppresses jumping while keeping full (100%) movement speed.
            play.Update(1, Play.Key(KeyU, InputEdge.Released), Play.Key(Space, InputEdge.Released));
            play.Update(45);
            Assert.False(world.Casting.Busy);

            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: crouched);
            play.Update(6);
            play.Tap(Digit2, steps: 2);
            play.Tap(KeyQ, steps: 105);
            Assert.True(world.Casting.Busy);
            Assert.Equal(Fireball, world.Casting.Casting?.Name);

            float fireballSpeed = MeasureSteadyWalkSpeed(game, steps: 45);
            Assert.InRange(fireballSpeed / normalSpeed, 0.92f, 1.08f);

            float readyFeetY = player.Feet.Y;
            play.Update(1, Play.Key(Space));
            player.Jump();
            for (int i = 0; i < 15; i++)
            {
                play.Update(1);
                Assert.True(player.Grounded);
                Assert.InRange(player.Feet.Y - readyFeetY, -0.05f, 0.05f);
            }
            play.Update(1, Play.Key(Space, InputEdge.Released));
            Assert.Empty(world.Warned);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Beam_keeps_35_percent_speed_and_jump_suppression_across_stance_change_during_continuous_cast(bool startCrouched)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("range");
            ChaosWorld world = game.World;
            PlayerBody player = game.Player;
            Play play = new(game);
            bool targetCrouched = !startCrouched;

            Vector3 laneStart = player.Feet;

            // Measure baseline walking speeds in both stances via gameplay input (KeyW).
            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: startCrouched);
            play.Update(6);
            play.Update(1, Play.Key(KeyW));
            play.Update(49);
            float startBaseline = player.LastStep.Speed;
            play.Update(1, Play.Key(KeyW, InputEdge.Released));
            Assert.True(startBaseline > 1.2f, $"Expected meaningful starting-stance speed, got {startBaseline:F3} m/s.");

            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: targetCrouched);
            play.Update(6);
            play.Update(1, Play.Key(KeyW));
            play.Update(49);
            float targetBaseline = player.LastStep.Speed;
            play.Update(1, Play.Key(KeyW, InputEdge.Released));
            Assert.True(targetBaseline > 1.2f, $"Expected meaningful target-stance speed, got {targetBaseline:F3} m/s.");

            // Reset to starting stance, draw spell hands, select Beam, and begin one continuous channel.
            player.Place(laneStart, yawDegrees: 90f, onFloor: true, crouched: startCrouched);
            play.Update(6);
            play.Tap(KeyV, steps: 30);
            play.Tap(Digit3, steps: 2);
            Assert.Equal(Beam, world.Casting.Name);

            // Beam has Warning=0.6s (36 steps) and Longest=3.0s (180 active channel steps).
            play.Update(38, Play.Key(KeyU));
            Assert.True(world.Casting.Busy);
            Assert.Equal(Beam, world.Casting.Casting?.Name);
            ulong beamDeed = world.Casting.Casting!.Deed;
            Assert.Equal(beamDeed, Assert.Single(world.Strikes.KeptUp.ToArray()).With.Deed);
            Assert.Equal(startCrouched, player.Crouched);

            // Walk while channelling in the initial stance (~35% of initial baseline).
            play.Update(1, Play.Key(KeyW));
            play.Update(34);
            float initialRatio = player.LastStep.Speed / startBaseline;
            Assert.InRange(initialRatio, 0.30f, 0.40f);
            Assert.Equal(beamDeed, Assert.Single(world.Strikes.KeptUp.ToArray()).With.Deed);

            // Switch stance with gameplay input (KeyC) and attempt to jump (Space) on the exact switch tick while keeping KeyU & KeyW held.
            float feetYBeforeSwitch = player.Feet.Y;
            play.Update(1, Play.Key(KeyC), Play.Key(Space));
            Assert.Equal(targetCrouched, player.Crouched);
            Assert.True(world.Casting.Busy);
            Assert.Equal(beamDeed, Assert.Single(world.Strikes.KeptUp.ToArray()).With.Deed);
            Assert.True(player.Grounded);
            Assert.False(player.InTheAir);
            Assert.InRange(player.Feet.Y - feetYBeforeSwitch, -0.05f, 0.05f);
            play.Update(1, Play.Key(KeyC, InputEdge.Released));

            for (int i = 0; i < 15; i++)
            {
                play.Update(1);
                Assert.True(world.Casting.Busy);
                Assert.Equal(beamDeed, Assert.Single(world.Strikes.KeptUp.ToArray()).With.Deed);
                Assert.True(player.Grounded);
                Assert.False(player.InTheAir);
                Assert.InRange(player.Feet.Y - feetYBeforeSwitch, -0.05f, 0.05f);
            }

            // Confirm stance changed, actor body height updated, and Beam remained the exact same active channel.
            Assert.Equal(targetCrouched, player.Crouched);
            Assert.Equal(targetCrouched, world.PlayerCrouches);
            Assert.Equal(targetCrouched ? 1.1f : 1.8f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);

            // Settle walking speed in the new stance while still channelling: ~35% of the new stance's baseline.
            play.Update(45);
            float switchedRatio = player.LastStep.Speed / targetBaseline;
            Assert.InRange(switchedRatio, 0.30f, 0.40f);
            Assert.True(world.Casting.Busy);
            Assert.Equal(beamDeed, Assert.Single(world.Strikes.KeptUp.ToArray()).With.Deed);
            Assert.True(player.Grounded);
            Assert.False(player.InTheAir);

            // Release Beam, movement, and jump cleanly.
            play.Update(1, Play.Key(KeyU, InputEdge.Released), Play.Key(KeyW, InputEdge.Released), Play.Key(Space, InputEdge.Released));
            play.Update(30);
            Assert.Empty(world.Strikes.KeptUp.ToArray());
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Watchhouse_crossing_and_interrupted_signpost_travel_own_placement_and_keep_recovery_legal()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                PlayerBody player = game.Player;

                // Walk a little in Redgate so Valley LastSound is recorded, then crouch before crossing into the Watchhouse.
                for (int i = 0; i < 10; i++) game.Step(Forward, Step);
                Assert.Equal(ChaosMap.Valley, player.Recovery.LastSound!.Value.Place);

                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                float lookDoorYaw = Facing.Yaw(-Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw)) * (180f / MathF.PI);
                player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), lookDoorYaw, onFloor: true, crouched: true);
                game.Step(Still, Step);
                Assert.True(player.Crouched);
                Assert.True(world.PlayerCrouches);

                world.Look(player.Gaze);
                Assert.Null(world.UsePointed());
                Assert.True(world.Crossings.HoldsWorld);
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                PlayerBody player = game.Player;

                // Watchhouse arrival owned placement, preserved crouch, and cleared Valley remembered spot.
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.True(player.Crouched);
                Assert.True(world.PlayerCrouches);
                Assert.Null(player.Recovery.LastSound);

                game.Step(Still, Step);
                Assert.Equal(ChaosMap.Watchhouse, player.Recovery.LastSound!.Value.Place);
                Assert.Equal(1.1f, world.Roster.StandingOf(world.Player).Body.Height, 0.001f);

                // Exit back to Redgate through the Watchhouse door.
                Vector3 exitFeet = world.Roster.InScene(ChaosMap.Watchhouse, ChaosMap.WatchhouseExit.At.Feet);
                player.Place(exitFeet + new Vector3(0f, 0f, 1.0f), yawDegrees: 0f, onFloor: true);
                game.Step(Still, Step);
                Assert.Null(world.UseThing(ChaosMap.WatchhouseExit.Id));
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                PlayerBody player = game.Player;
                game.Step(Still, Step);
                Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
                Assert.Equal(ChaosMap.Valley, player.Recovery.LastSound!.Value.Place);

                // Start signpost travel and halt mid-road (simulating an interrupted travel / map landing state):
                // BodyRecovery must refuse recovery while travel holds play and never move the player.
                Assert.Null(world.StartSignpostTravel(toNorthbank: true, paused: true));
                Assert.True(world.Travel.IsActive);
                Vector3 parkedFeet = player.Feet;
                game.Step(Still, Step);
                Assert.Equal(parkedFeet, player.Feet);
                Assert.Null(player.LastRecovery);
                Assert.Empty(world.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    private static float MeasureSteadyWalkSpeed(ChaosProduct game, int steps)
    {
        for (int i = 0; i < steps; i++)
            game.Step(Forward, Step);
        return game.Player.LastStep.Speed;
    }

    /// <summary>Places a 4x4 (0.50 m) column of 12.5 cm cubes centered on <paramref name="worldFeet"/> so all 4 sides cut deeply into the capsule (~0.20..0.30 m) to trigger unresolved penetration while staying inside BodyRecovery's 0.31 m exit sweep.</summary>
    private static (int X, int Y, int Z)[] PlaceEngulfingColumn(ChaosVoxelCountry country, Vector3 worldFeet, float height, uint materialSlot)
    {
        const float pitch = ChaosVoxelPitch.Medium;
        int rx = (int)MathF.Round(worldFeet.X / pitch);
        int rz = (int)MathF.Round(worldFeet.Z / pitch);
        int vy0 = (int)MathF.Floor(worldFeet.Y / pitch);
        int vy1 = (int)MathF.Ceiling((worldFeet.Y + height) / pitch) - 1;

        List<(int X, int Y, int Z, ushort Slot)> edits = [];
        List<(int X, int Y, int Z)> coords = [];
        for (int vz = rz - 2; vz <= rz + 1; vz++)
        for (int vy = vy0; vy <= vy1; vy++)
        for (int vx = rx - 2; vx <= rx + 1; vx++)
        {
            edits.Add((vx, vy, vz, (ushort)materialSlot));
            coords.Add((vx, vy, vz));
        }
        country.ApplyExternalEdits(edits.ToArray());
        return coords.ToArray();
    }

    private static (int X, int Y, int Z)[] PlaceVoxelBox(ChaosVoxelCountry country, Vector3 worldMin, Vector3 worldMax, uint materialSlot)
    {
        const float pitch = ChaosVoxelPitch.Medium;
        int vx0 = (int)MathF.Floor(worldMin.X / pitch);
        int vx1 = (int)MathF.Ceiling(worldMax.X / pitch) - 1;
        int vy0 = (int)MathF.Floor(worldMin.Y / pitch);
        int vy1 = (int)MathF.Ceiling(worldMax.Y / pitch) - 1;
        int vz0 = (int)MathF.Floor(worldMin.Z / pitch);
        int vz1 = (int)MathF.Ceiling(worldMax.Z / pitch) - 1;

        List<(int X, int Y, int Z, ushort Slot)> edits = [];
        List<(int X, int Y, int Z)> coords = [];
        for (int vz = vz0; vz <= vz1; vz++)
        for (int vy = vy0; vy <= vy1; vy++)
        for (int vx = vx0; vx <= vx1; vx++)
        {
            edits.Add((vx, vy, vz, (ushort)materialSlot));
            coords.Add((vx, vy, vz));
        }
        country.ApplyExternalEdits(edits.ToArray());
        return coords.ToArray();
    }
}
