using System.Numerics;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;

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
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            CrossToNorthbank(game);
            double start = game.Clock.Now;
            double[] chunks = [6 * 3600, 18 * 3600, 11 * 3600, 13 * 3600, 36 * 3600, 24 * 3600, 60 * 3600];
            foreach (double chunk in chunks) game.World.Rest(chunk);
            double remaining = (12 * 3600 + OneWeek) - game.Clock.Now;
            if (remaining > 0) game.World.Rest(remaining);
            awayChunked = ReadWeek(game);
            Assert.Equal(slept, awayChunked);
            Assert.Empty(game.World.Warned);
            Assert.True(start >= 12 * 3600);
        });

        // Run C: watch Day 0's convoy arrive frame-by-frame in Redgate, save & resume mid-week (Day 3), then finish the week.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double targetEnd = 12 * 3600 + OneWeek;

            using (ChaosProduct game = new(engine, saveStore: store))
            {
                ChaosWorld world = game.World;
                world.Rest(860);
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

            CrossToNorthbank(game);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));

            // Advance to 12:24:00 (after Bram's 12:22:00 order): the empty wagon is still driving back from Redgate
            // (arrives home ~12:30:09), so Bram's replacement waits instead of teleporting the wagon!
            world.Rest(24 * 60);
            Assert.True(world.Convoy.Returning);
            Assert.False(world.Convoy.IsWagonHome);
            Assert.Equal(6ul, world.Grain.PendingReplacementSacks);
            Assert.Equal(0, world.Grain.ReplacementsDispatched);
            Assert.Equal(28ul, world.Grain.NorthbankStock);

            // Advance to 12:32:00 (past return at ~12:30:09 + 60 s loading delay -> replacement rolls out ~12:31:09).
            world.Rest(8 * 60);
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

            CrossToNorthbank(game);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon1));
            game.Player.Place(wagon1.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));

            // Advance to 12:31:15 (after empty wagon returned ~12:30:09 + 60 s delay, replacement wagon rolls out with Northbank's last 4 sacks),
            // then rob 2 sacks from it too!
            world.Rest(31 * 60 + 15);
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
            Vector3 leverFeet = world.Roster.InScene(ChaosMap.Valley, ChaosMap.WestGateLeverBox.Centre with { Y = 0 });
            game.Player.Place(leverFeet + new Vector3(1.2f, 0, 0), yawDegrees: -90, onFloor: true);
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
            game.Player.Place(leverFeet + new Vector3(1.2f, 0, 0), yawDegrees: -90, onFloor: true);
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

    private static void CrossToNorthbank(ChaosProduct game)
    {
        ChaosWorld world = game.World;
        Vector3 postFeet = world.Roster.InScene(ChaosMap.Redgate, ChaosMap.NorthbankPost.At.Feet);
        game.Player.Place(postFeet + new Vector3(0, 0, 1.2f), yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60);
        Assert.Null(world.UseThing(ChaosMap.NorthbankPost.Id));
        for (int i = 0; i < 10 && world.Crossings.HoldsWorld; i++) game.Step(Still, 1f / 60);
        game.Step(Still, 1f / 60);
        Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
    }
}
