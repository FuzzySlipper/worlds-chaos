using System.Numerics;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class GrainEconomyTests
{
    private static readonly FpsInputFrame Still = default;

    private sealed record WeekOutcome(
        int Days,
        ulong NorthbankStock,
        ulong RedgateGranary,
        ulong TotalProduced,
        ulong TotalConsumed,
        ulong TotalShortageSacks,
        int ShortageDays,
        RedgateRationStatus Status,
        int ConvoysDispatched,
        int ReplacementsDispatched,
        int OrdersCount);

    [Fact]
    public void Same_week_comes_out_identical_whether_slept_through_away_watched_or_saved_midweek()
    {
        using EngineTestHost host = EngineTestHost.Create();
        const double OneWeek = 7 * ChaosGrainEconomy.DaySeconds;

        WeekOutcome slept = null!;
        WeekOutcome awayChunked = null!;
        WeekOutcome watchedAndSaved = null!;

        // Run A: slept through an entire 7-day week in one jump.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.World.Rest(OneWeek);
            slept = ReadWeek(game);
            Assert.Equal(7, slept.Days);
            Assert.Equal(RedgateRationStatus.Fed, slept.Status);
            Assert.Equal(0ul, slept.TotalShortageSacks);
            Assert.Equal(7 * 12ul, slept.TotalConsumed);
            Assert.Equal(7 * 14ul, slept.TotalProduced);
            // Day 0..Day 7 inclusive has 8 noon dispatches (7 already delivered, Convoy #8 rolling out at Day 7 12:00).
            Assert.Equal(8, slept.ConvoysDispatched);
            Assert.Equal(0, slept.ReplacementsDispatched);
            // 7 delivered convoys * 14 = 98 delivered, 7 * 12 = 84 eaten -> 14 left in Redgate Granary.
            Assert.Equal(14ul, slept.RedgateGranary);
            // 42 start + 7*14 produced - 8*14 dispatched = 28 in Northbank depot (14 on Convoy #8).
            Assert.Equal(28ul, slept.NorthbankStock);
            Assert.Empty(game.World.Warned);
        });

        // Run B: player crosses to Northbank (away from Redgate) and passes the same week in irregular pieces.
        ChaosProduct runB = host.Call(engine => new ChaosProduct(engine));
        try
        {
            CrossToNorthbank(host, runB);
            host.Call(_ =>
            {
                double targetEnd = 12 * 3600 + OneWeek;
                double start = runB.Clock.Now;
                double[] chunks = [6 * 3600, 18 * 3600, 11 * 3600, 13 * 3600, 36 * 3600, 24 * 3600, 60 * 3600];
                foreach (double chunk in chunks)
                {
                    double step = Math.Min(chunk, targetEnd - runB.Clock.Now);
                    if (step > 0) runB.World.Rest(step);
                }
                double remaining = targetEnd - runB.Clock.Now;
                if (remaining > 0) runB.World.Rest(remaining);
                awayChunked = ReadWeek(runB);
                Assert.Equal(slept, awayChunked);
                Assert.Empty(runB.World.Warned);
                Assert.True(start >= 12 * 3600);
            });
        }
        finally
        {
            host.Call(_ => runB.Dispose());
        }

        // Run C: watch Day 0's convoy arrive frame-by-frame in Redgate, save & resume mid-week (Day 3), then finish the week.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double targetEnd = 12 * 3600 + OneWeek;

            using (ChaosProduct game = new(engine, saveStore: store))
            {
                ChaosWorld world = game.World;
                world.Rest(world.Convoy.OutboundTravelSeconds - 20);
                bool sawInPlay = false;
                for (int i = 0; i < 60 * 60 && !world.Convoy.Delivered; i++)
                {
                    game.Step(Still, 1f / 60);
                    if (world.Convoy.Way is { InPlay: true }) sawInPlay = true;
                }
                Assert.True(sawInPlay);
                Assert.True(world.Convoy.Delivered);

                // Advance to Day 3 afternoon and quit/save.
                double day3 = 12 * 3600 + 3 * ChaosGrainEconomy.DaySeconds + 3600;
                world.Rest(day3 - world.Clock.Now);
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store);
            resumed.World.Rest(targetEnd - resumed.Clock.Now);
            watchedAndSaved = ReadWeek(resumed);
            Assert.Equal(slept, watchedAndSaved);
            Assert.Contains("Northbank:", resumed.InspectGrain());
            Assert.Empty(resumed.World.Warned);
        });
    }

    [Fact]
    public void Robbed_convoy_triggers_real_replacement_wagon_and_double_robbery_causes_shortage()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Case 1: Rob Convoy #1 of 6 sacks -> Bram's order sends a real 6-sack replacement wagon -> Northbank loses 6 more sacks, Redgate still gets fed.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            Assert.Equal(28ul, world.Grain.NorthbankStock); // 42 start - 14 on Day 0 convoy

            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));

            // Advance past Bram's deadline: the empty wagon is still driving back from Redgate,
            // so Bram's replacement waits instead of teleporting the wagon!
            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 60);
            Assert.True(world.Convoy.Returning);
            Assert.False(world.Convoy.IsWagonHome);
            Assert.Equal(6ul, world.Grain.PendingReplacementSacks);
            Assert.Equal(0, world.Grain.ReplacementsDispatched);
            Assert.Equal(28ul, world.Grain.NorthbankStock);

            // Advance past return home (2 * oneWay) + 60 s loading delay -> replacement rolls out!
            world.Rest((12 * 3600 + 2 * oneWay + 90) - world.Clock.Now);
            Assert.Equal(1, world.Grain.ReplacementsDispatched);
            Assert.Equal(2, world.Grain.ConvoysDispatched);
            Assert.Equal(22ul, world.Grain.NorthbankStock); // 28 - 6 replacement sacks!
            Assert.NotNull(world.Convoy.Way);
            Assert.False(world.Convoy.Returning);
            Assert.Equal(6ul, world.Convoy.OnWagon);

            // Advance past evening rations (18:00): replacement delivered 6 -> 8 + 6 = 14 -> 12 eaten -> 2 left, Fed.
            world.Rest(6 * 3600);
            Assert.True(world.Convoy.Delivered);
            Assert.True(world.Convoy.IsWagonHome);
            Assert.Equal(2ul, world.Convoy.InGranary);
            Assert.Equal(RedgateRationStatus.Fed, world.Grain.Status);
            Assert.Equal(0ul, world.Grain.TotalShortageSacks);
            Assert.Empty(world.Warned);
        });

        // Case 2: Northbank has tight stock (18 total: 14 on Convoy #1, 4 left in depot).
        // Rob Convoy #1 of 6 sacks -> Bram orders 6 replacement sacks -> Northbank empties its last 4 sacks onto the replacement wagon ->
        // rob 2 sacks off the replacement wagon too -> Redgate gets 8 + 2 = 10 (< 12 daily consumption) -> Short at 18:00!
        host.Call(engine =>
        {
            ChaosGrainTuning tight = new(NorthbankStartingStock: 18);
            using ChaosProduct game = new(engine, grainTuning: tight);
            ChaosWorld world = game.World;
            Assert.Equal(4ul, world.Grain.NorthbankStock);

            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon1));
            Vector3 ahead1 = Facing.Forward(wagon1.Placed.Turn);
            Vector3 beside1 = new(-ahead1.Z, 0, ahead1.X);
            game.Player.Place(wagon1.Placed.At + beside1 * 1.8f, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));

            // Advance past empty wagon return (2 * oneWay) + 60 s loading delay + 5 s so replacement rolls out of Northbank yard in play,
            // then rob 2 sacks from it too!
            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest((12 * 3600 + 2 * oneWay + 65) - world.Clock.Now);
            Assert.Equal(1, world.Grain.ReplacementsDispatched);
            Assert.Equal(0ul, world.Grain.NorthbankStock);
            Assert.True(world.Convoy.Way is { InPlay: true });
            Assert.False(world.Convoy.Returning);
            Assert.Equal(4ul, world.Convoy.OnWagon);
            Assert.Equal(2ul, world.Convoy.TakeFromWagon(world.Player, 2));
            Assert.Equal(2ul, world.Convoy.OnWagon);

            // Advance past evening rations (18:00): Redgate only received 8 + 2 = 10 sacks (< 12 needed) -> Short by 2!
            world.Rest(6 * 3600);
            Assert.Equal(0ul, world.Convoy.InGranary);
            Assert.Equal(10ul, world.Grain.TotalConsumed);
            Assert.Equal(2ul, world.Grain.TotalShortageSacks);
            Assert.Equal(1, world.Grain.ShortageDays);
            Assert.Equal(RedgateRationStatus.Short, world.Grain.Status);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Shut_west_gate_delays_convoys_causing_shortage_then_starvation_and_recovers_when_opened()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Shut Redgate's West Gate before Day 0's convoy arrives.
            Vector3 leverFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0)));
            game.Player.Place(leverFeet, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.True(world.Convoy.GateShut);

            // Day 0 evening rations (18:00): 0 in granary -> 12 sacks missed, Short.
            world.Rest(7 * 3600);
            Assert.Equal(0ul, world.Convoy.InGranary);
            Assert.Equal(1, world.Grain.ShortageDays);
            Assert.Equal(12ul, world.Grain.TotalShortageSacks);
            Assert.Equal(RedgateRationStatus.Short, world.Grain.Status);
            Assert.Contains(world.Reports.Orders, o => o.Action == BramAction.SendInquiry);

            // Day 1 evening rations (24 h later, gate still shut): 2 consecutive shortage days -> Starving!
            world.Rest(ChaosGrainEconomy.DaySeconds);
            Assert.Equal(2, world.Grain.ShortageDays);
            Assert.Equal(2, world.Grain.ConsecutiveShortageDays);
            Assert.Equal(24ul, world.Grain.TotalShortageSacks);
            Assert.Equal(RedgateRationStatus.Starving, world.Grain.Status);

            // Speaking to Maren reflects Redgate's starving status.
            Vector3 marenFeet = world.Roster.StandingOf(world.People.Maren).Feet;
            game.Player.Place(marenFeet + new Vector3(0, 0, 1.3f), yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing("maren"));
            Assert.Contains("starving", world.LastNotice);

            // Open the West Gate -> stalled convoy delivers 14 sacks -> next evening rations eat 12 -> recovers to Fed!
            game.Player.Place(leverFeet, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            world.Rest(ChaosGrainEconomy.DaySeconds);
            Assert.Equal(RedgateRationStatus.Fed, world.Grain.Status);
            Assert.Equal(0, world.Grain.ConsecutiveShortageDays);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Custom_grain_tuning_changes_yields_and_consumption_from_one_place()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            ChaosGrainTuning custom = new(
                NorthbankStartingStock: 50,
                NorthbankDailyYield: 20,
                NorthbankCapacity: 100,
                RedgateDailyConsumption: 15,
                ScheduledWagonLoad: 16);

            using ChaosProduct game = new(engine, grainTuning: custom);
            ChaosWorld world = game.World;

            Assert.Equal(16ul, world.Convoy.OnWagon);
            Assert.Equal(34ul, world.Grain.NorthbankStock); // 50 - 16

            world.Rest(3 * ChaosGrainEconomy.DaySeconds);
            Assert.Equal(3 * 20ul, world.Grain.TotalProduced);
            Assert.Equal(3 * 15ul, world.Grain.TotalConsumed);
            Assert.Equal(3 * 16ul - 3 * 15ul, world.Convoy.InGranary); // 48 - 45 = 3
            Assert.Equal(RedgateRationStatus.Fed, world.Grain.Status);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Road_capacity_readout_warns_when_clock_pace_makes_one_wagon_short_without_auto_curing()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Pace 1 on Seed 7 (~3 km road -> ~72 min round trip): one wagon brings 14 sacks/day >= 12 eaten -> sufficient.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine, pace: 1);
            string readout = game.InspectGrain();
            Assert.Contains("One wagon brings 14 sacks a day", readout);
            Assert.Contains("Redgate eats 12", readout);
            Assert.DoesNotContain("SHORT", readout);
        });

        // Pace 30 on Seed 7 (~36 h round trip > 24 h): one wagon brings ~9.3 sacks/day < 12 -> SHORT, with NO auto-cure!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine, pace: 30);
            string readout = game.InspectGrain();
            Assert.Contains("SHORT", readout);
            Assert.Equal(14ul, game.World.Grain.Tuning.ScheduledWagonLoad);
            Assert.Equal(14ul, game.World.Convoy.OnWagon);
        });
    }

    [Fact]
    public void Same_week_matches_on_foot_by_signpost_and_saving_on_return_in_origin_rebase_step()
    {
        string shaderPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                ["shaders/cubes.wgsl"] = File.ReadAllBytes(shaderPath),
            },
        });

        const double OneWeek = 7 * ChaosGrainEconomy.DaySeconds;
        double endAt = 12 * 3600 + OneWeek;

        (WeekOutcome Outcome, BramOrder? FirstOrder) onFoot = default;
        (WeekOutcome Outcome, BramOrder? FirstOrder) bySignpost = default;
        (WeekOutcome Outcome, BramOrder? FirstOrder) savedOnRebaseStep = default;

        // Run 1: On foot in Country mode — walk past 192 m along the routed road so SceneOrigin rebases by 64 m while the single world clock ticks.
        ChaosProduct walkGame = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            int rebasesBefore = 0;
            double along = 32;
            host.Call(_ =>
            {
                rebasesBefore = walkGame.World.OriginRebases;
                var road = walkGame.World.Convoy.ReturnRoad;
                var startSpot = road.At(along);
                var heading = road.At(along + 4).Feet - startSpot.Feet;
                float yawDeg = MathF.Atan2(heading.X, -heading.Z) * (180f / MathF.PI);
                Vector3 startLocal = walkGame.Country.LocalFromWorld(startSpot.Feet.X, startSpot.Feet.Y, startSpot.Feet.Z);
                walkGame.Player.Place(startLocal, yawDeg, onFloor: true);
                walkGame.World.SyncCubeGroundAfterJump(walkGame.Country, startLocal, yawDeg * MathF.PI / 180f);
            });

            FpsInputFrame sprint = new(new Vector2(0, 1), true, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            int walkSteps = 0;
            while (walkSteps < 6000)
            {
                (bool done, bool ready) = host.Call(e =>
                {
                    _ = e;
                    for (int batch = 0; batch < 30 && walkSteps < 6000; batch++, walkSteps++)
                    {
                        if (walkGame.World.OriginRebases > rebasesBefore) return (true, true);
                        var road = walkGame.World.Convoy.ReturnRoad;
                        (double wx, _, double wz) = walkGame.Country.WorldFromLocal(walkGame.Player.Feet);
                        double curDist = Vector2.Distance(new((float)wx, (float)wz), new(road.At(along).Feet.X, road.At(along).Feet.Z));
                        while (along + 0.5 <= road.Length)
                        {
                            var wp = road.At(along + 0.5).Feet;
                            double nextDist = Vector2.Distance(new((float)wx, (float)wz), new(wp.X, wp.Z));
                            if (nextDist <= curDist + 0.05) { along += 0.5; curDist = nextDist; }
                            else break;
                        }
                        var target = road.At(Math.Min(road.Length, along + 2.5)).Feet;
                        float wantYaw = MathF.Atan2(target.X - (float)wx, -(target.Z - (float)wz)) * (180f / MathF.PI);
                        float yawDelta = wantYaw - walkGame.Player.YawDegrees;
                        while (yawDelta > 180f) yawDelta -= 360f;
                        while (yawDelta < -180f) yawDelta += 360f;
                        if (MathF.Abs(yawDelta) > 0.1f) walkGame.Player.LookBy(yawDelta, 0f);
                        walkGame.Step(sprint, 1f / 60f);
                        walkGame.Country.Step(walkGame.Player.Feet, playSeconds: 1f / 60f);
                        if (walkGame.World.OriginRebases > rebasesBefore) return (true, true);
                        if (!walkGame.World.CubeGroundReady) return (false, false);
                    }
                    return (walkGame.World.OriginRebases > rebasesBefore, walkGame.World.CubeGroundReady);
                });
                if (done) break;
                if (!ready) Thread.Sleep(4);
            }
            host.Call(_ =>
            {
                Assert.True(walkGame.World.OriginRebases > rebasesBefore, "Expected 64 m SceneOrigin rebase while walking on foot.");
                (long ox, long oz) = walkGame.World.CurrentOrigin;
                Assert.Equal(0, ox % ChaosWorld.OriginQuantum);
                Assert.Equal(0, oz % ChaosWorld.OriginQuantum);

                walkGame.RestFor(endAt - walkGame.Clock.Now);
                onFoot = (ReadWeek(walkGame), walkGame.World.Reports.FirstOrder);
                Assert.Empty(walkGame.World.Warned);
            });
        }
        finally
        {
            host.Call(_ => walkGame.Dispose());
        }

        // Run 2: By signpost between Redgate and Northbank.
        ChaosProduct signpostGame = host.Call(engine => new ChaosProduct(engine));
        try
        {
            CrossToNorthbank(host, signpostGame);
            host.Call(_ =>
            {
                signpostGame.World.Rest(endAt - signpostGame.Clock.Now);
                bySignpost = (ReadWeek(signpostGame), signpostGame.World.Reports.FirstOrder);
                Assert.Equal(onFoot.Outcome, bySignpost.Outcome);
                Assert.Equal(onFoot.FirstOrder, bySignpost.FirstOrder);
                Assert.Empty(signpostGame.World.Warned);
            });
        }
        finally
        {
            host.Call(_ => signpostGame.Dispose());
        }

        // Run 3: Save on the wagon's RETURN journey in the exact step in which the 64 m SceneOrigin moves, reload, and finish week!
        using InMemorySaveStore store = new();
        ChaosProduct rebaseSaveGame = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store));
        try
        {
            int rebasesBefore = 0;
            double along = 32;
            host.Call(_ =>
            {
                // Rest until Day 0's convoy has delivered and is on its empty return journey.
                double oneWay = rebaseSaveGame.World.Convoy.OutboundTravelSeconds;
                rebaseSaveGame.RestFor(oneWay + 60);
                Assert.True(rebaseSaveGame.World.Convoy.Returning);

                // Walk on foot along the routed road outside Redgate until the exact step that triggers a 64 m SceneOrigin rebase while returning.
                rebasesBefore = rebaseSaveGame.World.OriginRebases;
                var road = rebaseSaveGame.World.Convoy.ReturnRoad;
                var startSpot = road.At(along);
                var heading = road.At(along + 4).Feet - startSpot.Feet;
                float yawDeg = MathF.Atan2(heading.X, -heading.Z) * (180f / MathF.PI);
                Vector3 startLocal = rebaseSaveGame.Country.LocalFromWorld(startSpot.Feet.X, startSpot.Feet.Y, startSpot.Feet.Z);
                rebaseSaveGame.Player.Place(startLocal, yawDeg, onFloor: true);
                rebaseSaveGame.World.SyncCubeGroundAfterJump(rebaseSaveGame.Country, startLocal, yawDeg * MathF.PI / 180f);
            });

            FpsInputFrame sprint = new(new Vector2(0, 1), true, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            bool rebasedThisStep = false;
            int returnSteps = 0;
            while (returnSteps < 6000)
            {
                (bool rebased, bool ready) = host.Call(e =>
                {
                    _ = e;
                    for (int batch = 0; batch < 30 && returnSteps < 6000; batch++, returnSteps++)
                    {
                        var road = rebaseSaveGame.World.Convoy.ReturnRoad;
                        (double wx, _, double wz) = rebaseSaveGame.Country.WorldFromLocal(rebaseSaveGame.Player.Feet);
                        double curDist = Vector2.Distance(new((float)wx, (float)wz), new(road.At(along).Feet.X, road.At(along).Feet.Z));
                        while (along + 0.5 <= road.Length)
                        {
                            var wp = road.At(along + 0.5).Feet;
                            double nextDist = Vector2.Distance(new((float)wx, (float)wz), new(wp.X, wp.Z));
                            if (nextDist <= curDist + 0.05) { along += 0.5; curDist = nextDist; }
                            else break;
                        }
                        var target = road.At(Math.Min(road.Length, along + 2.5)).Feet;
                        float wantYaw = MathF.Atan2(target.X - (float)wx, -(target.Z - (float)wz)) * (180f / MathF.PI);
                        float yawDelta = wantYaw - rebaseSaveGame.Player.YawDegrees;
                        while (yawDelta > 180f) yawDelta -= 360f;
                        while (yawDelta < -180f) yawDelta += 360f;
                        if (MathF.Abs(yawDelta) > 0.1f) rebaseSaveGame.Player.LookBy(yawDelta, 0f);
                        rebaseSaveGame.Step(sprint, 1f / 60f);
                        if (rebaseSaveGame.Country.Step(rebaseSaveGame.Player.Feet, playSeconds: 1f / 60f))
                            return (true, true);
                        if (!rebaseSaveGame.World.CubeGroundReady) return (false, false);
                    }
                    return (false, rebaseSaveGame.World.CubeGroundReady);
                });
                if (rebased)
                {
                    rebasedThisStep = true;
                    break;
                }
                if (!ready) Thread.Sleep(4);
            }
            host.Call(_ =>
            {
                Assert.True(rebasedThisStep && rebaseSaveGame.World.OriginRebases > rebasesBefore, "Expected 64 m SceneOrigin rebase while returning on foot.");
                Assert.True(rebaseSaveGame.World.Convoy.Returning);

                // Save in that exact rebase step!
                rebaseSaveGame.Shutdown();
            });
        }
        finally
        {
            host.Call(_ => rebaseSaveGame.Dispose());
        }

        host.Call(engine =>
        {
            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            Assert.True(resumed.World.Convoy.Returning);
            resumed.RestFor(endAt - resumed.Clock.Now);
            savedOnRebaseStep = (ReadWeek(resumed), resumed.World.Reports.FirstOrder);
            Assert.Equal(onFoot.Outcome, savedOnRebaseStep.Outcome);
            Assert.Equal(onFoot.FirstOrder, savedOnRebaseStep.FirstOrder);
            Assert.Empty(resumed.World.Warned);
        });
    }

    private static WeekOutcome ReadWeek(ChaosProduct game) => new(
        game.Days,
        game.World.Grain.NorthbankStock,
        game.World.Convoy.InGranary,
        game.World.Grain.TotalProduced,
        game.World.Grain.TotalConsumed,
        game.World.Grain.TotalShortageSacks,
        game.World.Grain.ShortageDays,
        game.World.Grain.Status,
        game.World.Grain.ConvoysDispatched,
        game.World.Grain.ReplacementsDispatched,
        game.World.Reports.Orders.Count);

    private static void CrossToNorthbank(EngineTestHost host, ChaosProduct game) => TestCrossings.CrossToNorthbank(host, game);
}
