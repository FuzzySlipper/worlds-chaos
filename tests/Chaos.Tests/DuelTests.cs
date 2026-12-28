using System.Numerics;
using System.Text.Json;
using Chaos.Land;
using Chaos.Range;
using Chaos.World;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

/// <summary>
/// Headless tests for Chaos's sabre duel on Rusty Worlds' shared fighting stack (<see cref="Strikes"/>,
/// <see cref="Lunge"/>, <see cref="Guard"/>, <see cref="Doing"/>, <see cref="HitSteps{TOf}"/>, <see cref="Pressure"/>)
/// plus the figure-agnostic move-timing contract against Motion Builder animations (#12981).
/// </summary>
public sealed class DuelTests
{
    private const float StepSeconds = 1f / 60f;
    private static readonly FpsInputFrame Still = default;

    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static EngineTestHost CreateHostWithDuelContent()
    {
        string shaderPath = Path.Combine(RepoRoot, "content", "shaders", "cubes.wgsl");
        string blowsPath = Path.Combine(RepoRoot, "content", "tuning", "soldier-blows.json");
        string movesPath = Path.Combine(RepoRoot, "content", "tuning", "soldier-moves.json");
        Assert.True(File.Exists(shaderPath), $"Expected {shaderPath}");
        Assert.True(File.Exists(blowsPath), $"Expected {blowsPath}");
        Assert.True(File.Exists(movesPath), $"Expected {movesPath}");

        return EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                ["shaders/cubes.wgsl"] = File.ReadAllBytes(shaderPath),
                ["tuning/soldier-blows.json"] = File.ReadAllBytes(blowsPath),
                ["tuning/soldier-moves.json"] = File.ReadAllBytes(movesPath),
            },
        });
    }

    private static void StepFor(ChaosProduct game, float seconds)
    {
        int count = (int)MathF.Round(seconds / StepSeconds);
        for (int i = 0; i < count; i++)
            game.Step(Still, StepSeconds);
    }

    private static void PlaceSoldierAt(ChaosProduct game, ActorId who, Vector3 offsetFromPlayer, float? yaw = null)
    {
        ChaosWorld world = game.World;
        Vector3 feet = game.Player.Feet + offsetFromPlayer;
        (double wx, _, double wz) = game.Country.WorldFromLocal(feet);
        feet.Y = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(wx, wz), ChaosVoxelPitch.Medium);
        Vector3 toPlayer = game.Player.Feet - feet;
        toPlayer.Y = 0f;
        float facing = yaw ?? (toPlayer.LengthSquared() > 1e-4f ? Facing.Yaw(toPlayer) : MathF.PI);
        world.Roster.Walk(who, feet, facing);
    }

    [Fact]
    public void Soldier_blow_loads_from_json_and_meets_player_through_shared_strikes()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            SoldierBlowSpec blow = world.SoldierBlows.Get(SoldierBlowIds.SabreFromRight);
            Assert.Equal(0.6f, blow.OutAt, 0.001f);
            Assert.Equal(0.35f, blow.GrowsFrom, 0.001f);
            Assert.Equal(1.0f, blow.HitTime, 0.001f);

            ActorId he = world.Range.CloseSoldier;
            Vector3 playerStartFeet = game.Player.Feet;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.4f));
            float startDist = Vector3.Distance(world.Roster.StandingOf(he).Feet, playerStartFeet);

            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromRight, Vector3.UnitZ, at: world.Player));
            StepFor(game, 0.90f);
            Assert.Equal(DoingIs.Strike, world.DoingOf(he).Is);
            Assert.Equal(20.0, world.PlayerHealth, 0.01);

            StepFor(game, 0.20f);
            Assert.Equal(DoingIs.Recovery, world.DoingOf(he).Is);
            Assert.Equal(19.0, world.PlayerHealth, 0.01);
            Assert.Equal(DoingIs.Flinch, world.DoingOf(world.Player).Is);

            // He lunged in through IStrikeRules.Comes toward ComesTo (1.8 m) from where the player stood,
            // and the hit's Push (0.4 m) drove the player back.
            float soldierToStartDist = Vector3.Distance(world.Roster.StandingOf(he).Feet, playerStartFeet);
            Assert.True(soldierToStartDist < startDist - 0.3f, $"Expected soldier to lunge in from {startDist:F2} m, ended at {soldierToStartDist:F2} m.");
            Assert.InRange(soldierToStartDist, 1.55f, 2.05f);
            float playerPushedDist = Vector3.Distance(game.Player.Feet, playerStartFeet);
            Assert.True(playerPushedDist > 0.10f, $"Expected hit push to move player back, only moved {playerPushedDist:F2} m.");
            Assert.Empty(world.Warned);
        });
    }

    [Theory]
    [InlineData(0.75f, 0f, 20.0, true, false)]
    [InlineData(0.10f, 0f, 20.0, false, true)]
    [InlineData(0.75f, 180f, 19.0, false, false)]
    public void Player_guard_stops_soldier_blow_and_fresh_guard_parries_leaving_soldier_open(
        float pressedAt, float playerYawDegrees, double expectedHealth, bool expectOpen, bool expectBreathSpent)
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: playerYawDegrees, onFloor: true);
            StepFor(game, 0.05f);

            ActorId he = world.Range.CloseSoldier;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.4f));
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromRight, Vector3.UnitZ, at: world.Player));

            StepFor(game, pressedAt);
            world.SetPlayerGuard(true);
            StepFor(game, 1.30f - pressedAt);

            Assert.Equal(expectedHealth, world.PlayerHealth, 0.01);
            Assert.Equal(expectOpen, world.DoingOf(he).IsOpen);
            Assert.Equal(expectBreathSpent, world.PlayerBreath < 99.5f);
            if (expectOpen)
                Assert.Contains("parried", world.Blows.Last?.Summary ?? "");
            Assert.Empty(world.Warned);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Soldier_guards_player_sabre_using_same_guard_and_pays_breath(bool soldierGuards)
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            ActorId he = world.Range.CloseSoldier;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -1.3f), yaw: MathF.PI);
            if (soldierGuards) world.DoingOf(he).Guard!.Press();

            // Hold guard long enough that it is no longer fresh, so stopping costs breath.
            StepFor(game, 1.2f);
            game.Player.LookAt(world.Roster.StandingOf(he).Middle);
            game.Step(Still, StepSeconds);
            Assert.True(world.BeginPlayerAttack(WeaponIds.SabreForehand, game.Player.Forward, game.Player.Eyes));
            StepFor(game, 0.40f);

            Assert.Equal(soldierGuards ? 2.0 : 1.0, world.HealthOf(he), 0.01);
            Assert.Equal(soldierGuards, world.BreathOf(he) < 99.5f);
            Assert.Equal(soldierGuards ? DoingIs.Guard : DoingIs.Flinch, world.DoingOf(he).Is);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Three_soldiers_on_range_take_turns_under_shared_pressure()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            ActorId[] soldiers = [world.Range.CloseSoldier, world.Range.EastSoldier, world.Range.DiagonalSoldier];
            PlaceSoldierAt(game, soldiers[0], new Vector3(-1.0f, 0f, -2.2f));
            PlaceSoldierAt(game, soldiers[1], new Vector3(1.0f, 0f, -2.2f));
            PlaceSoldierAt(game, soldiers[2], new Vector3(0.0f, 0f, -2.4f));

            List<float> hitTimes = [];
            double healthBefore = world.PlayerHealth;
            for (float now = 0f; now < 6f; now += StepSeconds)
            {
                foreach (ActorId who in soldiers)
                {
                    if (world.DoingOf(who).Is == DoingIs.Free)
                    {
                        Vector3 toPlayer = game.Player.Feet - world.Roster.StandingOf(who).Feet;
                        toPlayer.Y = 0f;
                        world.Strikes.Begin(who, SoldierBlowIds.SabreFromRight, Vector3.Normalize(toPlayer), at: world.Player);
                    }
                }
                int active = soldiers.Count(who => world.DoingOf(who).Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike);
                Assert.InRange(active, 0, 2);

                game.Step(Still, StepSeconds);
                if (world.PlayerHealth < healthBefore) hitTimes.Add(now);
                healthBefore = world.PlayerHealth;
            }

            Assert.InRange(hitTimes.Count, 5, 12);
            for (int i = 1; i < hitTimes.Count; i++)
                Assert.True(hitTimes[i] - hitTimes[i - 1] > 0.30f - 3 * StepSeconds,
                    $"Hits #{i - 1} ({hitTimes[i - 1]:F2}s) and #{i} ({hitTimes[i]:F2}s) landed closer than Pressure allows.");
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Duel_mode_moves_soldier_into_reach_strikes_back_and_exposes_dev_controls()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            Assert.True(game.RangeDebug.StartDuel().Succeeded);
            Assert.True(world.Range.DuelActive);
            Assert.Equal("sword", world.Armory.Selected);

            // Stand still facing east (GoTo("range") default yaw 90 deg): CloseSoldier starts 3.2 m due east facing west, walks into reach, and lands sabre-from-right.
            double startHp = world.PlayerHealth;
            StepFor(game, 3.5f);

            Assert.True(world.PlayerHealth < startHp, $"Expected active duel soldier to close in and strike player (hp stayed {world.PlayerHealth}).");

            // "That was wrong" records a snapshot and Range developer page renders duel switches, sliders, and note.
            Assert.True(game.RangeDebug.RecordWrong("felt late").Succeeded);
            Assert.Single(world.Range.WrongNotes);
            MenuDebugModule menu = new(() => [game.RangeDebug.BuildRangePage()]);
            DebugCommandResult pageData = menu.Data("range");
            Assert.True(pageData.Succeeded);
            Assert.Contains("range.duel true", pageData.Message);
            Assert.Contains("range.blow.set sabre-from-right back {value}", pageData.Message);
            Assert.Contains("range.wrong", pageData.Message);
            Assert.Contains("felt late", pageData.Message);

            // Soldier blow table writes and reloads cleanly without losing defaults.
            string tempFile = Path.Combine(Path.GetTempPath(), $"chaos-soldier-blows-{Guid.NewGuid():N}.json");
            try
            {
                world.SoldierBlows.SetField(SoldierBlowIds.SabreFromRight, "back", 0.44);
                world.SoldierBlows.WriteToFile(tempFile);
                ChaosSoldierBlowTable reloaded = new();
                reloaded.LoadJson(File.ReadAllText(tempFile));
                SoldierBlowSpec loaded = reloaded.Get(SoldierBlowIds.SabreFromRight);
                Assert.Equal(0.44f, loaded.Back, 0.001f);
                Assert.Equal(0.6f, loaded.OutAt, 0.001f);
                Assert.Equal(0.35f, loaded.GrowsFrom, 0.001f);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }

            Assert.True(game.RangeDebug.SetDuel(false).Succeeded);
            Assert.False(world.Range.DuelActive);
            Assert.Empty(world.Warned);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Hitting_soldier_in_windup_flinches_and_breaks_blow_according_to_flinch_stops(bool flinchStops)
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 90f, onFloor: true);
            StepFor(game, 0.05f);

            world.SoldierBlows.SetField(SoldierBlowIds.SabreFromRight, "flinchstops", flinchStops ? 1.0 : 0.0);
            ActorId he = world.Range.CloseSoldier;
            PlaceSoldierAt(game, he, new Vector3(1.5f, 0f, 0f), yaw: -MathF.PI / 2f);
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromRight, -Vector3.UnitX, at: world.Player));

            // Advance into his wind-up (before CommitsAt = 0.24s), then cut him before his strike begins at 0.88s.
            StepFor(game, 0.18f);
            Assert.Equal(DoingIs.Warning, world.DoingOf(he).Is);
            game.Player.LookAt(world.Roster.StandingOf(he).Middle);
            game.Step(Still, StepSeconds);
            Assert.True(world.BeginPlayerAttack(WeaponIds.SabreForehand, game.Player.Forward, game.Player.Eyes));
            StepFor(game, 0.35f);

            Assert.Equal(1.0, world.HealthOf(he), 0.01);
            if (flinchStops)
            {
                Assert.Equal(DoingIs.Flinch, world.DoingOf(he).Is);
                StepFor(game, 0.80f);
                Assert.Equal(20.0, world.PlayerHealth, 0.01);
            }
            else
            {
                Assert.True(world.DoingOf(he).IsUnderWay, $"Expected FlinchStops=false to keep his blow under way (got {world.DoingOf(he).Is}).");
                StepFor(game, 0.70f);
                Assert.Equal(19.0, world.PlayerHealth, 0.01);
            }
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Duel_soldier_pauses_between_blows_and_follows_when_player_steps_aside()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            Assert.True(game.RangeDebug.StartDuel().Succeeded);

            // 1. Measure the gap between the first two blows: Waits >= 1.2s plus total blow time 1.6s => >= 2.8s between hits.
            List<float> hitTimes = [];
            double prevHp = world.PlayerHealth;
            for (float now = 0f; now < 7.5f; now += StepSeconds)
            {
                game.Step(Still, StepSeconds);
                if (world.PlayerHealth < prevHp) hitTimes.Add(now);
                prevHp = world.PlayerHealth;
            }
            Assert.True(hitTimes.Count >= 2, $"Expected at least 2 hits in 7.5s, got {hitTimes.Count}.");
            float gap = hitTimes[1] - hitTimes[0];
            Assert.True(gap >= 2.6f, $"Expected Waits pause between blows (gap >= 2.6s), got {gap:F2}s.");

            // 2. Sidestep 3.5 m south of the soldier while keeping him alive: he must turn toward us and walk after us into reach.
            world.Harm.Heal(world.Player, 100, "test-reset");
            Vector3 startSoldier = world.Roster.StandingOf(world.Range.CloseSoldier).Feet;
            Vector3 movedPlayer = new(game.Player.Feet.X, game.Player.Feet.Y, startSoldier.Z + 3.5f);
            game.Player.Place(movedPlayer, yawDegrees: 90f, onFloor: true);

            StepFor(game, 3.0f);
            Standing after = world.Roster.StandingOf(world.Range.CloseSoldier);
            Assert.True(after.Feet.Z > startSoldier.Z + 1.0f,
                $"Expected soldier to follow south after sidestep (start Z={startSoldier.Z:F2}, after Z={after.Feet.Z:F2}).");
            float distAfter = Vector3.Distance(after.Feet, game.Player.Feet);
            Assert.True(distAfter <= 3.0f, $"Expected soldier to close back within 3.0 m, ended at {distAfter:F2} m.");
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Sabre_from_left_sweeps_from_left_and_pushes_opposite_to_sabre_from_right()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            SoldierBlowSpec left = world.SoldierBlows.Get(SoldierBlowIds.SabreFromLeft);
            Assert.Equal("Left", left.From);
            Assert.Equal(1.0f, left.HitTime, 0.001f);

            ActorId he = world.Range.CloseSoldier;
            Vector3 playerStart = game.Player.Feet;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.4f), yaw: MathF.PI);

            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromLeft, Vector3.UnitZ, at: world.Player));
            StepFor(game, 1.10f);

            Assert.Equal(19.0, world.PlayerHealth, 0.01);
            Assert.Equal(DoingIs.Flinch, world.DoingOf(world.Player).Is);
            // Soldier faces +Z (south), so his left-to-right cut (+X in his space) pushes the player west (-X in world space).
            Vector3 moved = game.Player.Feet - playerStart;
            Assert.True(moved.X < -0.10f, $"Expected sabre-from-left push toward soldier's right (-X), got delta {moved}.");

            // Fresh player guard parries sabre-from-left too, leaving him open.
            world.Harm.Heal(world.Player, 100, "reset");
            game.Player.Place(playerStart, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.80f);
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.4f), yaw: MathF.PI);
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromLeft, Vector3.UnitZ, at: world.Player));
            StepFor(game, 0.75f);
            world.SetPlayerGuard(true);
            StepFor(game, 0.50f);
            Assert.Equal(20.0, world.PlayerHealth, 0.01);
            Assert.True(world.DoingOf(he).IsOpen);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Sabre_from_above_is_heavy_staggers_unguarded_and_costs_more_guard_breath()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            SoldierBlowSpec above = world.SoldierBlows.Get(SoldierBlowIds.SabreFromAbove);
            Assert.True(above.Heavy);
            Assert.Equal(1.08f, above.HitTime, 0.001f);
            Assert.Equal(30f, above.Costs, 0.01f);

            ActorId he = world.Range.CloseSoldier;
            Vector3 playerStart = game.Player.Feet;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.4f), yaw: MathF.PI);

            // 1. Unguarded heavy overhead cleave deals 1.5 hp and inflicts Stagger (not light Flinch).
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromAbove, Vector3.UnitZ, at: world.Player));
            StepFor(game, 1.15f);
            Assert.Equal(18.5, world.PlayerHealth, 0.01);
            Assert.Equal(DoingIs.Stagger, world.DoingOf(world.Player).Is);

            // 2. Tired guard stops the overhead cleave cleanly and spends breath (> light blow cost).
            world.Harm.Heal(world.Player, 100, "reset");
            world.ResetDuelState(world.Player);
            game.Player.Place(playerStart, yawDegrees: 0f, onFloor: true);
            StepFor(game, 1.20f);
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.4f), yaw: MathF.PI);
            world.SetPlayerGuard(true);
            StepFor(game, 1.60f); // let guard become tired before the heavy blow lands
            float breathBefore = world.PlayerBreath;
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreFromAbove, Vector3.UnitZ, at: world.Player));
            StepFor(game, 1.20f);
            Assert.Equal(20.0, world.PlayerHealth, 0.01);
            Assert.True(breathBefore - world.PlayerBreath > 20f,
                $"Expected tired guard vs heavy sabre-from-above to spend > 20 breath, spent {breathBefore - world.PlayerBreath:F1}.");
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Sabre_thrust_hits_faster_with_longer_reach_and_duel_uses_all_four_blows()
    {
        using EngineTestHost host = CreateHostWithDuelContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            SoldierBlowSpec thrust = world.SoldierBlows.Get(SoldierBlowIds.SabreThrust);
            Assert.Equal(0.88f, thrust.HitTime, 0.001f);
            Assert.Equal(2.4f, thrust.Climax, 0.001f);
            Assert.Equal(15f, thrust.Costs, 0.01f);

            // 1. Direct thrust hits at 0.88 s and pushes straight back along +Z.
            ActorId he = world.Range.CloseSoldier;
            Vector3 playerStart = game.Player.Feet;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.5f), yaw: MathF.PI);
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreThrust, Vector3.UnitZ, at: world.Player));
            StepFor(game, 0.95f);
            Assert.Equal(19.0, world.PlayerHealth, 0.01);
            Assert.Equal(DoingIs.Flinch, world.DoingOf(world.Player).Is);
            Assert.True(game.Player.Feet.Z - playerStart.Z > 0.15f,
                $"Expected sabre-thrust push straight south (+Z), got delta {game.Player.Feet - playerStart}.");

            // 2. Active duel in "all" mode naturally cycles across all four sabre blows without back-to-back repeats.
            Assert.True(game.RangeDebug.SetDuelBlow("all").Succeeded);
            Assert.True(game.RangeDebug.StartDuel().Succeeded);
            world.SoldierBlows.SetField(SoldierBlowIds.SabreFromRight, "waits", 0.3);
            world.SoldierBlows.SetField(SoldierBlowIds.SabreFromLeft, "waits", 0.3);
            world.SoldierBlows.SetField(SoldierBlowIds.SabreFromAbove, "waits", 0.3);
            world.SoldierBlows.SetField(SoldierBlowIds.SabreThrust, "waits", 0.3);

            HashSet<string> seen = new(StringComparer.Ordinal);
            string? prevBlow = null;
            for (int i = 0; i < 60 * 30; i++)
            {
                if (world.PlayerHealth < 10.0) world.Harm.Heal(world.Player, 100, "test-heal");
                game.Step(Still, StepSeconds);
                if (world.DoingOf(he).Is == DoingIs.Warning && world.DoingOf(he).Attack?.Name is string cur && cur != prevBlow)
                {
                    seen.Add(cur);
                    prevBlow = cur;
                    if (seen.Count == 4) break;
                }
            }

            Assert.Contains(SoldierBlowIds.SabreFromRight, seen);
            Assert.Contains(SoldierBlowIds.SabreFromLeft, seen);
            Assert.Contains(SoldierBlowIds.SabreFromAbove, seen);
            Assert.Contains(SoldierBlowIds.SabreThrust, seen);

            // 3. Locking duel to one blow works via range.duel.blow.
            Assert.True(game.RangeDebug.SetDuelBlow(SoldierBlowIds.SabreThrust).Succeeded);
            Assert.Equal(SoldierBlowIds.SabreThrust, world.Range.DuelOnlyBlowId);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Soldier_move_table_matches_blow_file_and_any_attached_motions_within_30ms()
    {
        const float TimingToleranceSeconds = 0.03f;

        string blowsPath = Path.Combine(RepoRoot, "content", "tuning", "soldier-blows.json");
        string movesPath = Path.Combine(RepoRoot, "content", "tuning", "soldier-moves.json");
        Assert.True(File.Exists(blowsPath));
        Assert.True(File.Exists(movesPath));

        ChaosSoldierBlowTable blows = new();
        blows.LoadJson(File.ReadAllText(blowsPath));
        ChaosSoldierMoveTable moves = new();
        moves.LoadJson(File.ReadAllText(movesPath));

        // 1. All 10 required duel moves from #12981 are listed with valid positive durations.
        string[] requiredMoves =
        [
            "walk", "step-back",
            SoldierBlowIds.SabreFromRight, "sabre-from-left", "sabre-from-above", "sabre-thrust",
            "guard", "flinch", "stagger", "fall",
        ];
        foreach (string moveName in requiredMoves)
        {
            Assert.True(moves.TryGet(moveName, out SoldierMoveTiming timing), $"Missing move '{moveName}' in soldier-moves.json.");
            Assert.True(timing.Length > 0f, $"Move '{moveName}' must have positive length.");
        }

        // 2. Every soldier blow row matches its move-table entry to within 1 ms.
        foreach (SoldierBlowSpec blow in blows.All)
        {
            Assert.True(moves.TryGet(blow.Id, out SoldierMoveTiming move), $"Blow '{blow.Id}' missing from soldier-moves.json.");
            Assert.Equal(blow.Back, move.Back, 0.001f);
            Assert.Equal(blow.Holds, move.Holds, 0.001f);
            Assert.Equal(blow.Strike, move.Strike, 0.001f);
            Assert.Equal(blow.HitTime, move.Hit, 0.001f);
            Assert.Equal(blow.Recovery, move.Recovery, 0.001f);
            Assert.Equal(blow.TotalTime, move.Length, 0.001f);
        }

        // 3. Guard, flinch, and stagger match Worlds' GuardValues and Chaos's ReelValues.
        GuardValues guardValues = new();
        Assert.True(MathF.Abs(moves.All.Single(m => m.Move == "guard").Back - guardValues.Rises) <= 0.001f);
        Assert.True(MathF.Abs(moves.All.Single(m => m.Move == "flinch").Length - 0.30f) <= 0.001f);
        Assert.True(MathF.Abs(moves.All.Single(m => m.Move == "stagger").Length - 0.90f) <= 0.001f);

        // 4. For any move that has a converted Motion Builder clip attached, verify its timing file agrees within 0.03 s.
        foreach (SoldierMoveTiming move in moves.All)
        {
            if (string.IsNullOrWhiteSpace(move.Motion)) continue;
            string clipPath = Path.Combine(RepoRoot, "content", move.Motion);
            Assert.True(File.Exists(clipPath), $"Move '{move.Move}' references missing Motion Builder clip '{move.Motion}'.");

            string metaPath = Path.ChangeExtension(clipPath, ".timing.json");
            if (!File.Exists(metaPath)) continue;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(metaPath));
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("length", out JsonElement lenEl))
                Assert.True(MathF.Abs(lenEl.GetSingle() - move.Length) <= TimingToleranceSeconds,
                    $"Move '{move.Move}' clip length {lenEl.GetSingle():0.###}s differs from table {move.Length:0.###}s by > {TimingToleranceSeconds}s.");
            if (move.Kind == "blow")
            {
                if (root.TryGetProperty("back", out JsonElement backEl))
                    Assert.True(MathF.Abs(backEl.GetSingle() - move.Back) <= TimingToleranceSeconds,
                        $"Move '{move.Move}' clip back {backEl.GetSingle():0.###}s differs from table {move.Back:0.###}s by > {TimingToleranceSeconds}s.");
                if (root.TryGetProperty("hit", out JsonElement hitEl))
                    Assert.True(MathF.Abs(hitEl.GetSingle() - move.Hit) <= TimingToleranceSeconds,
                        $"Move '{move.Move}' clip hit {hitEl.GetSingle():0.###}s differs from table {move.Hit:0.###}s by > {TimingToleranceSeconds}s.");
            }
        }
    }
}
