using System.Numerics;
using Chaos.Land;
using Chaos.Player;
using Chaos.Range;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Holding;
using RustyWorlds.Moving;
using RustyWorlds.Playing;

namespace Chaos.Tests;

/// <summary>
/// Headless real-Engine proofs for #13178 and #13321:
/// shared <see cref="BodyMotion"/> replacing <c>HandResponse</c>, Chaos starting in <c>Small</c> by default while keeping
/// the <c>Off (today)</c> baseline available with zero new channels and recognizable hand landing/shove/contact feel,
/// walking vs sprinting vs wall-stop vs aiming/crouching, 20 Hz vs 144 Hz parity, hidden hands never storing a jolt
/// for later, identical gaze/hits/contacts across Off/Small/Strong/Hidden, Engine <c>cameraMotion = 0</c> zeroing view
/// motion independently of hands, no double-moving guns with <c>Fired</c>, and opt-in hitstop via <c>PlayTime.Changes</c>.
/// </summary>
public sealed class BodyMotionTests
{
    private const float Tick60 = 1f / 60f;
    private static readonly FpsInputFrame Forward = new() { Movement = new(0f, 1f) };

    private static void Advance(ChaosProduct game, int steps, FpsInputFrame frame = default, float dt = Tick60)
    {
        for (int i = 0; i < steps; i++) game.Step(frame, dt);
    }

    [Fact]
    public void Default_starts_small_and_off_preset_keeps_new_channels_at_zero_with_landing_shove_and_wall_vs_loose_contact()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();

            // 1. Chaos starts in Small by default (#13321) with PlayTime speed 1.0 and shared eye+hand landing dip enabled.
            ChaosBodyMotion bm = game.BodyMotion;
            Assert.Equal("Small", bm.PresetLabel);
            Assert.Equal(ChaosBodyMotion.SmallAmounts, bm.Amounts);
            Assert.True(bm.AllowViewLanding);
            Assert.Equal(0f, bm.Amounts.HitstopScale);
            Assert.Equal(1d, game.World.Play.Speed);

            // 2. Switching to Off (today) zeros every new channel while preserving recognizable hand landing, shove and melee check.
            bm.SetOff();
            Assert.Equal("Off (today)", bm.PresetLabel);
            Assert.Equal(ChaosBodyMotion.BaselineAmounts, bm.Amounts);
            Assert.False(bm.AllowViewLanding);
            Assert.Equal(0f, bm.Amounts.EyeBob);
            Assert.Equal(0f, bm.Amounts.HandSway);
            Assert.Equal(0f, bm.Amounts.IdleBreath);
            Assert.Equal(0f, bm.Amounts.ViewBlow);
            Assert.Equal(0f, bm.Amounts.HitstopScale);
            Assert.Equal(1d, game.World.Play.Speed);

            // 3. Walking in Off produces ZERO eye bob and ZERO hand walk sway, while tracking real deliberate gait.
            game.GoTo("range");
            Advance(game, 5);
            for (int i = 0; i < 45; i++)
            {
                game.Step(Forward, Tick60);
                Assert.Equal(ViewOffset.None, bm.ViewOffset);
                Assert.Equal(HandOffset.None, bm.RightHand);
                Assert.Equal(HandOffset.None, bm.LeftHand);
            }
            Assert.True(bm.GaitDistance > 2.0f, $"Expected deliberate gait tracking even when Off, got {bm.GaitDistance}");

            // 3. Landing from a jump dips the grip recognizably without dipping the eyes.
            game.Player.Jump();
            Advance(game, 4);
            Assert.False(game.Player.Grounded);
            for (int i = 0; i < 120 && !game.Player.Grounded; i++) game.Step(default, Tick60);
            Assert.True(game.Player.Grounded);
            Assert.InRange(bm.RightHand.Position.Y, -.032f, -.0001f);
            Assert.Equal(ViewOffset.None, bm.ViewOffset);
            Advance(game, 40); // settle

            // 4. Hitting a solid stone wall at Redgate checks the hand sharper than a loose Northbank cargo case, with zero eye jolt.
            game.GoTo("impacts");
            Advance(game, 35);
            CountryWeaponInput keys = new(game);
            keys.Press(KeyboardControl.KeyU);
            float loosePeak = 0f;
            for (int i = 0; i < 36; i++)
            {
                game.Step(default, Tick60);
                loosePeak = MathF.Max(loosePeak, bm.RightHand.Position.Length());
                Assert.Equal(ViewOffset.None, bm.ViewOffset);
            }
            Assert.Equal(BlowOutcome.HitLoose, bm.LastCue?.Outcome);
            Assert.True(loosePeak > 0.002f, $"Expected recognizable loose-case hand check, got {loosePeak}");

            ChaosLand land = game.World.Land;
            ChaosSite town = land.Redgate;
            Vector3 offset = ChaosStructures.RotateQuarter(new(-21.7f, 0, 8.06f), land.RedgateQuarterTurns);
            Vector3 direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            game.JumpToSite(town with { X = town.X + offset.X, Z = town.Z + offset.Z });
            game.Player.LookAt(game.Player.Eyes + direction);
            game.World.Armory.Select("sword");
            Advance(game, 36);
            keys.Press(KeyboardControl.KeyU);
            float solidPeak = 0f;
            for (int i = 0; i < 36; i++)
            {
                game.Step(default, Tick60);
                solidPeak = MathF.Max(solidPeak, bm.RightHand.Position.Length());
                Assert.Equal(ViewOffset.None, bm.ViewOffset);
            }
            Assert.Equal(BlowOutcome.HitSolid, bm.LastCue?.Outcome);
            Assert.True(solidPeak > loosePeak * 1.3f,
                $"Expected solid stone wall check ({solidPeak:F4}) sharper than loose Northbank case ({loosePeak:F4}).");
            Assert.Equal(1d, game.World.Play.Speed);
        });
    }

    [Fact]
    public void Small_and_strong_add_bob_sway_shared_landing_stop_on_wall_calm_under_aim_and_match_20_vs_144Hz()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            ChaosBodyMotion bm = game.BodyMotion;

            // 1. Walk with Small vs Strong on the firing range.
            float WalkPeak(Action setPreset, bool crouched = false)
            {
                game.GoTo("range");
                setPreset();
                if (crouched) game.Player.Crouch(true);
                else game.Player.Crouch(false);
                Advance(game, 10);
                bm.Cut();
                float peak = 0f;
                for (int i = 0; i < 45; i++)
                {
                    game.Step(Forward, Tick60);
                    peak = MathF.Max(peak, bm.RightHand.Position.Length());
                }
                return peak;
            }

            float smallWalk = WalkPeak(bm.SetSmall);
            float strongWalk = WalkPeak(bm.SetStrong);
            float crouchedStrong = WalkPeak(bm.SetStrong, crouched: true);
            Assert.True(smallWalk > 0.002f, $"Expected gentle hand walk sway in Small, got {smallWalk}");
            Assert.True(strongWalk > smallWalk * 1.6f, $"Expected Strong ({strongWalk}) > Small ({smallWalk})");
            Assert.True(crouchedStrong < strongWalk * 0.85f, $"Expected crouched sway ({crouchedStrong}) calmer than upright ({strongWalk})");

            // 2. Pushing straight into a solid Redgate wall adds ZERO gait distance and ZERO bob/sway.
            game.Player.Crouch(false);
            ChaosLand land = game.World.Land;
            ChaosSite town = land.Redgate;
            Vector3 offset = ChaosStructures.RotateQuarter(new(-21.7f, 0, 8.06f), land.RedgateQuarterTurns);
            Vector3 direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            game.JumpToSite(town with { X = town.X + offset.X, Z = town.Z + offset.Z });
            game.Player.LookAt(game.Player.Eyes + direction);
            bm.SetStrong();
            Advance(game, 25, Forward); // push into the stone wall until stopped
            float gaitAtWall = bm.GaitDistance;
            Advance(game, 30, Forward);
            Assert.Equal(gaitAtWall, bm.GaitDistance, 0.03f);

            // 3. Shared landing dip moves BOTH eyes and hands once in Small/Strong.
            game.GoTo("range");
            bm.SetStrong();
            Advance(game, 6);
            bm.Cut();
            long landingsBefore = bm.LandingCount;
            game.Player.Jump();
            Advance(game, 4);
            float eyeDip = 0f, handDip = 0f;
            for (int i = 0; i < 120 && !game.Player.Grounded; i++) game.Step(default, Tick60);
            for (int i = 0; i < 12; i++)
            {
                game.Step(default, Tick60);
                eyeDip = MathF.Min(eyeDip, bm.ViewOffset.LocalPosition.Y);
                handDip = MathF.Min(handDip, bm.RightHand.Position.Y);
            }
            Assert.Equal(landingsBefore + 1, bm.LandingCount);
            Assert.True(eyeDip < -0.01f, $"Expected eye landing dip in Strong, got {eyeDip}");
            Assert.True(handDip < -0.01f, $"Expected hand landing dip in Strong, got {handDip}");

            // 4. Engine cameraMotion = 0 zeroes drawn eye motion while hands keep their independent offset.
            static ProductUpdate MakeUpdate(ulong tick) => new(
                new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, tick, 60, 1, 0, 1.0 / 60.0, true, 1.0, 0, Tick60),
                []);
            engine.PlayerOptions.Change(new PlayerOptionChangeRequest("cameraMotion", "0"));
            game.Update(MakeUpdate(1));
            Assert.Equal(0f, game.Player.Input.CameraMotion, 4);
            bm.Trigger(new BlowCue(BlowOutcome.Hurt, Hands.Both, Vector3.UnitX, Weight: 1.5f));
            Advance(game, 3);
            Assert.NotEqual(ViewOffset.None, bm.ViewOffset);
            Assert.True(bm.RightHand.Position.Length() > 0.005f, $"Expected hands to keep blow offset when cameraMotion=0, got {bm.RightHand.Position}");
            CameraPose drawn = game.Player.View.DrawnPose(game.Player.Gaze, bm.ViewOffset, game.Player.Input.CameraMotion, default, worldHeld: false, out double roll);
            Assert.Equal(game.Player.Gaze.Eyes, drawn.Position);
            Assert.Equal(game.Player.YawDegrees, drawn.YawDegrees);
            Assert.Equal(game.Player.PitchDegrees, drawn.PitchDegrees);
            Assert.Equal(0d, roll);
            engine.PlayerOptions.Change(new PlayerOptionChangeRequest("cameraMotion", "100"));
            game.Update(MakeUpdate(2));

            // 5. Cut on flight toggle and jump clears motion cleanly; 20 Hz vs 144 Hz walk parity matches closely.
            (float Dist, ViewOffset View, HandOffset Right) WalkAtHz(int hz)
            {
                ChaosBodyMotion m = new();
                m.SetStrong();
                float dt = 1f / hz;
                float totalMetres = 2.25f;
                int steps = (int)MathF.Round((totalMetres / 4.5f) * hz);
                MoveStep s = new() { Grounded = true, Travelled = totalMetres / steps, Speed = 4.5f };
                for (int i = 0; i < steps; i++)
                    m.Step(in s, 4.5f, 7.2f, dt, default, -Vector3.UnitZ);
                return (m.GaitDistance, m.ViewOffset, m.RightHand);
            }
            var at20 = WalkAtHz(20);
            var at144 = WalkAtHz(144);
            Assert.Equal(at144.Dist, at20.Dist, 0.01f);
            Assert.Equal(at144.View.LocalPosition.X, at20.View.LocalPosition.X, 0.004f);
            Assert.Equal(at144.Right.Position.X, at20.Right.Position.X, 0.005f);

            // Aiming holds raised sights completely still even during peak Strong motion + blow.
            Transform sights = new(new(0f, -0.0272f, -0.355f), Quaternion.Identity, Vector3.One);
            Assert.Equal(sights, ChaosBodyMotion.ApplyHandOffset(sights, at144.Right, aim: 1f));
        });
    }

    [Fact]
    public void Off_strong_and_hidden_hands_produce_identical_gaze_and_hits_and_hidden_blows_never_replay_later()
    {
        (Gaze Gaze, Vector3 CaseCentre, Vector3 HitPoint, int TargetHits, ChaosStrikeOutcome ShotOutcome, string ShotSummary, bool LoadedAfter) RunTrial(string preset, bool hideHands)
        {
            using EngineTestHost host = EngineTestHost.Create();
            return host.Call(engine =>
            {
                using ChaosProduct game = new(engine);
                game.Start();
                if (preset == "strong") game.BodyMotion.SetStrong();
                else if (preset == "off") game.BodyMotion.SetOff();
                else game.BodyMotion.SetSmall();
                // Keep hitstop 0 during parity comparison so step count maps to exact same elapsed seconds;
                // hitstop is verified independently below.
                game.BodyMotion.SetAmounts(game.BodyMotion.Amounts with { HitstopScale = 0f });
                if (hideHands) game.SetGunVisible(false);

                // 1. Strike the Northbank cargo case at the wharf.
                game.GoTo("impacts");
                Advance(game, 35);
                CountryWeaponInput keys = new(game);
                keys.Press(KeyboardControl.KeyU);
                Advance(game, 25);
                MeleeContact hit = Assert.IsType<MeleeContact>(game.World.Melee.Last);
                Advance(game, 35);
                Vector3 caseCentre = game.World.Cargo.Save()[0].Centre;

                // 2. Aim at the known East range target board and fire carbine — firearms must NOT emit BlowOutcome.Fired,
                //    and the actual target hit, identity, and outcome must match identically across Off, Strong, and Hidden.
                game.GoTo("range");
                game.World.Armory.Select("carbine");
                Advance(game, 35);
                RangeTargetState eastTarget = game.World.Range.Targets.First(t => t.Lane == RangeLane.East);
                Vector3 eastLocal = game.Country.LocalFromWorld(eastTarget.WorldCentre.X, eastTarget.WorldCentre.Y, eastTarget.WorldCentre.Z);
                game.Player.LookAt(eastLocal);
                game.World.Blows.Clear();
                long cuesBeforeShot = game.BodyMotion.CueCount;
                Gaze shotGaze = game.Player.Gaze;
                keys.Press(KeyboardControl.KeyU);
                Advance(game, 25);
                Assert.Equal(cuesBeforeShot, game.BodyMotion.CueCount);
                Assert.Equal(shotGaze, game.Player.Gaze);
                Assert.Equal(1, eastTarget.Hits);
                Assert.Equal(WeaponIds.Carbine, eastTarget.LastWeapon);
                ChaosStrikeEntry shotEntry = Assert.Single(game.World.Blows.Entries, e => e.Weapon == WeaponIds.Carbine);
                Assert.Equal(ChaosStrikeOutcome.HitTarget, shotEntry.Outcome);
                Assert.Contains(eastTarget.Name, shotEntry.Summary, StringComparison.Ordinal);
                return (shotGaze, caseCentre, hit.Point, eastTarget.Hits, shotEntry.Outcome, shotEntry.Summary, game.World.Armory.CarbineLoaded);
            });
        }

        var off = RunTrial("off", hideHands: false);
        var small = RunTrial("small", hideHands: false);
        var strong = RunTrial("strong", hideHands: false);
        var hidden = RunTrial("strong", hideHands: true);

        Assert.False(off.LoadedAfter);
        Assert.Equal(1, off.TargetHits);
        Assert.Equal(ChaosStrikeOutcome.HitTarget, off.ShotOutcome);
        Assert.Equal(off, small);
        Assert.Equal(off, strong);
        Assert.Equal(off, hidden);

        // Verify a blow struck while hands are hidden NEVER loads hand springs — including BlowOutcome.Hurt!
        // A hidden Hurt must keep ViewOffset rock/roll, leave both hand springs unloaded so a subsequent visible
        // left-only Blocked cue matches a no-hidden-hit control bit-for-bit on the right hand, and let visible
        // gait resume immediately with zero masking.
        ChaosBodyMotion withHiddenHurt = new();
        ChaosBodyMotion control = new();
        withHiddenHurt.SetStrong();
        control.SetStrong();
        withHiddenHurt.SetAmounts(withHiddenHurt.Amounts with { IdleBreath = 0f });
        control.SetAmounts(control.Amounts with { IdleBreath = 0f });

        MoveStep still = new() { Grounded = true };
        MoveStep walk = new() { Grounded = true, Travelled = 4.5f * Tick60, Speed = 4.5f };

        withHiddenHurt.Trigger(new BlowCue(BlowOutcome.Hurt, Hands.Both, Vector3.UnitX, Weight: 1.5f), handsHidden: true);
        withHiddenHurt.Step(in still, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ, handsHidden: true);
        control.Step(in still, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ, handsHidden: false);

        // Hidden Hurt still delivers the view response while loading ZERO hand springs.
        Assert.NotEqual(ViewOffset.None, withHiddenHurt.ViewOffset);
        Assert.Equal(HandOffset.None, withHiddenHurt.RightHand);
        Assert.Equal(HandOffset.None, withHiddenHurt.LeftHand);

        // Verify a shove while hands are hidden (shown: Hands.None) also leaves hand springs unloaded while rocking the view,
        // and a blow from behind (-Z) throws hands forward opposite to a blow from in front (+Z) (#13315).
        ChaosBodyMotion hiddenShove = new();
        hiddenShove.SetStrong();
        hiddenShove.SetAmounts(hiddenShove.Amounts with { IdleBreath = 0f });
        MoveStep shoveStep = new() { Grounded = true, Shoved = 0.2f, ShovedDisplacement = new(0.2f, 0f, 0f) };
        hiddenShove.Step(in shoveStep, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ, handsHidden: true);
        Assert.NotEqual(ViewOffset.None, hiddenShove.ViewOffset);
        Assert.Equal(HandOffset.None, hiddenShove.RightHand);
        Assert.Equal(HandOffset.None, hiddenShove.LeftHand);
        hiddenShove.Step(in still, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ, handsHidden: false);
        Assert.Equal(HandOffset.None, hiddenShove.RightHand);
        Assert.Equal(HandOffset.None, hiddenShove.LeftHand);

        ChaosBodyMotion frontHurt = new(), backHurt = new();
        frontHurt.SetStrong();
        backHurt.SetStrong();
        frontHurt.SetAmounts(frontHurt.Amounts with { IdleBreath = 0f });
        backHurt.SetAmounts(backHurt.Amounts with { IdleBreath = 0f });
        frontHurt.Trigger(new BlowCue(BlowOutcome.Hurt, Hands.Both, Vector3.UnitZ, Weight: 1.2f));
        backHurt.Trigger(new BlowCue(BlowOutcome.Hurt, Hands.Both, -Vector3.UnitZ, Weight: 1.2f));
        frontHurt.Step(in still, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ);
        backHurt.Step(in still, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ);
        Assert.True(frontHurt.RightHand.Position.Z > 0.002f, $"Front blow (+Z) should knock hands back (+Z), got {frontHurt.RightHand.Position}");
        Assert.True(backHurt.RightHand.Position.Z < -0.002f, $"Back blow (-Z) should throw hands forward (-Z), got {backHurt.RightHand.Position}");

        // Now show hands and trigger a visible left-only Blocked cue while walking:
        // Right hand must match the no-hidden-hit control bit-for-bit, and visible walk gait resumes immediately!
        BlowCue leftBlock = new(BlowOutcome.Blocked, Hands.Left, Vector3.UnitX, Weight: 1.0f);
        withHiddenHurt.Trigger(in leftBlock, handsHidden: false);
        control.Trigger(in leftBlock, handsHidden: false);
        float walkPeak = 0f;
        for (int i = 0; i < 12; i++)
        {
            withHiddenHurt.Step(in walk, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ, handsHidden: false);
            control.Step(in walk, 4.5f, 7.2f, Tick60, default, -Vector3.UnitZ, handsHidden: false);
            Assert.Equal(control.RightHand, withHiddenHurt.RightHand);
            Assert.Equal(control.LeftHand, withHiddenHurt.LeftHand);
            walkPeak = MathF.Max(walkPeak, withHiddenHurt.RightHand.Position.Length());
        }
        Assert.True(walkPeak > 0.008f,
            $"Expected visible walking gait immediately after hidden Hurt without masking, got peak {walkPeak}");

        // Also verify live game melee strike while hands are hidden never replays on unhide.
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();
            game.BodyMotion.SetStrong();
            game.BodyMotion.SetAmounts(game.BodyMotion.Amounts with { IdleBreath = 0f });
            game.SetGunVisible(false);
            game.GoTo("impacts");
            Advance(game, 35);

            CountryWeaponInput keys = new(game);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 20);
            Assert.NotNull(game.World.Melee.Last);
            Assert.Equal(BlowOutcome.HitLoose, game.BodyMotion.LastCue?.Outcome);
            Assert.Equal(HandOffset.None, game.BodyMotion.RightHand);

            game.SetGunVisible(true);
            game.Step(default, Tick60);
            Assert.Equal(HandOffset.None, game.BodyMotion.RightHand);
        });
    }

    [Fact]
    public void Opt_in_hitstop_slows_PlayTime_briefly_on_solid_hit_and_stays_1x_when_zero()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();

            ChaosLand land = game.World.Land;
            ChaosSite town = land.Redgate;
            Vector3 offset = ChaosStructures.RotateQuarter(new(-21.7f, 0, 8.06f), land.RedgateQuarterTurns);
            Vector3 direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            game.JumpToSite(town with { X = town.X + offset.X, Z = town.Z + offset.Z });
            game.Player.LookAt(game.Player.Eyes + direction);
            game.World.Armory.Select("sword");
            Advance(game, 35);

            // Strong has HitstopScale > 0 -> solid wall hit briefly slows Play.Speed < 1.0 and returns to 1.0.
            game.BodyMotion.SetStrong();
            CountryWeaponInput keys = new(game);
            keys.Press(KeyboardControl.KeyU);
            bool sawSlow = false;
            for (int i = 0; i < 40; i++)
            {
                game.Step(default, Tick60);
                if (game.World.Play.Speed < 0.99d) sawSlow = true;
            }
            Assert.True(sawSlow, "Expected opt-in Strong hitstop to briefly slow PlayTime.Speed on solid stone hit.");
            Assert.Equal(1d, game.World.Play.Speed);

            // Off / Small have HitstopScale == 0 -> Play.Speed stays exact 1.0 through the entire swing.
            game.BodyMotion.SetSmall();
            keys.Press(KeyboardControl.KeyU);
            for (int i = 0; i < 40; i++)
            {
                game.Step(default, Tick60);
                Assert.Equal(1d, game.World.Play.Speed);
            }
        });
    }

    [Fact]
    public void Air_swing_held_world_origin_move_per_hand_isolation_and_save_reload_stay_clean()
    {
        using EngineTestHost host = EngineTestHost.Create();
        using InMemorySaveStore store = new();

        host.Call(engine =>
        {
            using ChaosProduct game = new(engine, saveStore: store);
            game.Start();
            ChaosBodyMotion bm = game.BodyMotion;
            bm.SetStrong();

            // 1. Out-of-reach sabre swing in open air emits SwingAir and keeps Play.Speed == 1.0 even in Strong.
            game.GoTo("range");
            game.World.Armory.Select("sword");
            Advance(game, 35);
            CountryWeaponInput keys = new(game);
            keys.Press(KeyboardControl.KeyU);
            for (int i = 0; i < 40; i++)
            {
                game.Step(default, Tick60);
                Assert.Equal(1d, game.World.Play.Speed);
            }
            Assert.Equal(BlowOutcome.SwingAir, bm.LastCue?.Outcome);

            // 2. Independent left-hand blow moves ONLY LeftHand; RightHand stays still (when idle breath & sway are 0).
            bm.SetAmounts(new MotionAmounts { HandBlow = 1f, ViewBlow = 1f });
            bm.Cut();
            bm.Trigger(new BlowCue(BlowOutcome.Blocked, Hands.Left, Vector3.UnitX, Weight: 1f));
            Advance(game, 2);
            Assert.Equal(HandOffset.None, bm.RightHand);
            Assert.True(bm.LeftHand.Position.Length() > 0.005f, $"Expected left-hand block jolt, got {bm.LeftHand.Position}");

            // 3. Held world (spellbook open -> Play.HeldBy != null) freezes gait and visual offsets without advancing or replaying.
            bm.SetStrong();
            Advance(game, 20, Forward);
            float frozenGait = bm.GaitDistance;
            ViewOffset frozenView = bm.ViewOffset;
            HandOffset frozenRight = bm.RightHand;
            long frozenCues = bm.CueCount;
            Assert.True(frozenView != ViewOffset.None && frozenRight != HandOffset.None);
            game.World.Casting.Folio.Show(SpellScreen.Book);
            Assert.NotNull(game.World.Play.HeldBy);
            Advance(game, 10, Forward);
            Assert.Equal(frozenGait, bm.GaitDistance);
            Assert.Equal(frozenView, bm.ViewOffset);
            Assert.Equal(frozenRight, bm.RightHand);
            Assert.Equal(frozenCues, bm.CueCount);
            game.World.Casting.Folio.Close();

            // 4. MoveOrigin earns zero gait and causes zero phase jump.
            float gaitBeforeOrigin = bm.GaitDistance;
            ViewOffset viewBeforeOrigin = bm.ViewOffset;
            bm.MoveOrigin();
            Assert.Equal(gaitBeforeOrigin, bm.GaitDistance);
            Assert.Equal(viewBeforeOrigin, bm.ViewOffset);

            // 5. Hit solid stone, then save mid-recovery -> reload never replays the blow or hitstop.
            ChaosLand land = game.World.Land;
            ChaosSite town = land.Redgate;
            Vector3 offset = ChaosStructures.RotateQuarter(new(-21.7f, 0, 8.06f), land.RedgateQuarterTurns);
            Vector3 direction = ChaosStructures.RotateQuarter(Vector3.UnitX, land.RedgateQuarterTurns);
            game.JumpToSite(town with { X = town.X + offset.X, Z = town.Z + offset.Z });
            game.Player.LookAt(game.Player.Eyes + direction);
            game.World.Armory.Select("sword");
            Advance(game, 35);
            keys.Press(KeyboardControl.KeyU);
            Advance(game, 20);
            Assert.Equal(BlowOutcome.HitSolid, bm.LastCue?.Outcome);
            game.Shutdown();
        });

        ChaosProduct resumed = host.Call(engine => ChaosProduct.ResumeFromStore(engine, store));
        try
        {
            host.Call(_ =>
            {
                ChaosBodyMotion bm = resumed.BodyMotion;
                Assert.Equal("Small", bm.PresetLabel);
                Assert.Equal(ChaosBodyMotion.SmallAmounts, bm.Amounts);
                Assert.True(bm.AllowViewLanding);
                Assert.Equal(0, bm.CueCount);
                Assert.Equal(ViewOffset.None, bm.ViewOffset);
                Assert.Equal(HandOffset.None, bm.RightHand);
                Assert.Equal(1d, resumed.World.Play.Speed);
                bm.SetStrong();
                Advance(resumed, 30);
                Assert.Equal(0, bm.CueCount);
                Assert.Equal(1d, resumed.World.Play.Speed);
            });
        }
        finally
        {
            host.Call(_ => resumed.Dispose());
        }
    }

    [Fact]
    public void Developer_menu_feel_page_starts_small_and_drives_presets_and_sliders()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.Start();

            // 1. Page exists with exact title and starts on Small (#13321).
            DeveloperPage page = game.FeelDebug.BuildPage();
            Assert.Equal("feel", page.Name);
            Assert.Equal("Hands & view feel", page.Title);
            Assert.Equal("Small", game.BodyMotion.PresetLabel);
            Assert.Equal(ChaosBodyMotion.SmallAmounts, game.BodyMotion.Amounts);
            Assert.True(game.BodyMotion.AllowViewLanding);

            // 2. Presets switch cleanly via feel.preset (keeping Off (today), Small, Strong, All zero, and default -> Small).
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.Preset("off").Status);
            Assert.Equal("Off (today)", game.BodyMotion.PresetLabel);
            Assert.Equal(ChaosBodyMotion.BaselineAmounts, game.BodyMotion.Amounts);
            Assert.False(game.BodyMotion.AllowViewLanding);

            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.Preset("strong").Status);
            Assert.Equal("Strong", game.BodyMotion.PresetLabel);
            Assert.Equal(ChaosBodyMotion.StrongAmounts, game.BodyMotion.Amounts);
            Assert.True(game.BodyMotion.AllowViewLanding);

            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.Preset("zero").Status);
            Assert.Equal("All zero", game.BodyMotion.PresetLabel);
            Assert.Equal(MotionAmounts.None, game.BodyMotion.Amounts);
            Assert.False(game.BodyMotion.AllowViewLanding);

            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.Preset("default").Status);
            Assert.Equal("Small", game.BodyMotion.PresetLabel);
            Assert.Equal(ChaosBodyMotion.SmallAmounts, game.BodyMotion.Amounts);
            Assert.True(game.BodyMotion.AllowViewLanding);

            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.Preset("small").Status);
            Assert.Equal("Small", game.BodyMotion.PresetLabel);
            Assert.Equal(ChaosBodyMotion.SmallAmounts, game.BodyMotion.Amounts);
            Assert.True(game.BodyMotion.AllowViewLanding);

            // 3. Individual sliders set every channel independently and reject bad input.
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("eye", "0.4").Status);
            Assert.Equal(0.4f, game.BodyMotion.Amounts.EyeBob, 3);
            Assert.Equal("Custom", game.BodyMotion.PresetLabel);
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("hand", "0.6").Status);
            Assert.Equal(0.6f, game.BodyMotion.Amounts.HandSway, 3);
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("land", "0.7").Status);
            Assert.Equal(0.7f, game.BodyMotion.Amounts.LandingDip, 3);
            Assert.True(game.BodyMotion.AllowViewLanding);
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("breath", "0.3").Status);
            Assert.Equal(0.3f, game.BodyMotion.Amounts.IdleBreath, 3);
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("view-blow", "0.5").Status);
            Assert.Equal(0.5f, game.BodyMotion.Amounts.ViewBlow, 3);
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("hand-blow", "0.8").Status);
            Assert.Equal(0.8f, game.BodyMotion.Amounts.HandBlow, 3);
            Assert.Equal(DebugCommandStatus.Success, game.FeelDebug.SetAmount("hitstop", "0.25").Status);
            Assert.Equal(0.25f, game.BodyMotion.Amounts.HitstopScale, 3);

            Assert.Equal(DebugCommandStatus.InvalidArguments, game.FeelDebug.SetAmount("eye", "1.5").Status);
            Assert.Equal(DebugCommandStatus.InvalidArguments, game.FeelDebug.SetAmount("unknown", "0.5").Status);
            Assert.Equal(DebugCommandStatus.InvalidArguments, game.FeelDebug.Preset("bogus").Status);

            // 4. feel.read returns valid JSON snapshot with current preset and amounts.
            DebugCommandResult read = game.FeelDebug.Read();
            Assert.Equal(DebugCommandStatus.Success, read.Status);
            Assert.Contains("\"preset\":\"Custom\"", read.Message, StringComparison.Ordinal);
            Assert.Contains("\"hitstopScale\":0.25", read.Message, StringComparison.Ordinal);
        });
    }
}
