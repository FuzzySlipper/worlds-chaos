using System.Numerics;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class PostsSuccessionTests
{
    private static readonly FpsInputFrame Still = default;

    private sealed record SuccessionOutcome(
        int Days,
        ulong NorthbankStock,
        ulong RedgateGranary,
        ulong TotalConsumed,
        ulong TotalShortageSacks,
        int ConvoysDispatched,
        string? FactorHolder,
        string? StorekeeperHolder,
        string? CarterHolder,
        string? EscortHolder,
        string? WatchHolder);

    [Fact]
    public void Week_with_bram_dead_on_day_2_is_identical_slept_away_and_saved_while_post_vacant()
    {
        using EngineTestHost host = EngineTestHost.Create();
        const double OneWeek = 7 * ChaosGrainEconomy.DaySeconds;
        double killAt = 12 * 3600 + 2 * ChaosGrainEconomy.DaySeconds - 3600; // Day 2, 11:00 (1 h before noon; 2 h handover -> 13:00)
        double endAt = 12 * 3600 + OneWeek;

        SuccessionOutcome slept = null!;
        SuccessionOutcome away = null!;
        SuccessionOutcome savedWhileVacant = null!;

        // Run A: Kill Bram at Day 2 11:00 in Northbank, then sleep through the rest of the week in one jump.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            CrossToNorthbank(game);
            world.Rest(killAt - world.Clock.Now);

            world.Harm.Hurt(world.People.Bram, Blow.Everything("assassination"));
            // Immediately after death, the post is vacant during the 2-hour handover gap.
            Assert.Null(world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
            Assert.NotNull(world.People.NextReviewAt);
            Assert.Equal(killAt + world.People.PostTuning.HandoverDelaySeconds, world.People.NextReviewAt!.Value, 1e-6);

            // Rest 1.25 h (past Day 2 noon while still vacant): noon dispatch waited rather than firing under a dead factor.
            int convoysBeforeNoon = world.Grain.ConvoysDispatched;
            world.Rest(4500);
            Assert.Null(world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
            Assert.Equal(convoysBeforeNoon, world.Grain.ConvoysDispatched);
            Assert.True(world.Grain.PendingDailyDispatch);

            // Rest past handover (13:00) + loading delay (13:01): Osric takes the desk and sends the delayed Day 2 convoy!
            world.Rest(3600);
            Assert.Equal("osric", world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
            Assert.Equal(convoysBeforeNoon + 1, world.Grain.ConvoysDispatched);
            Assert.Contains("Osric", game.InspectGrain());

            // Finish the week.
            world.Rest(endAt - world.Clock.Now);
            slept = ReadOutcome(world);
            Assert.Equal("osric", slept.FactorHolder);
            Assert.Equal(0ul, slept.TotalShortageSacks);
            Assert.Equal(8, slept.ConvoysDispatched);
            Assert.Empty(world.Warned);
        });

        // Run B: Kill Bram at Day 2 11:00, leave immediately for Redgate (away from Northbank), pass time in chunks.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            CrossToNorthbank(game);
            world.Rest(killAt - world.Clock.Now);
            world.Harm.Hurt(world.People.Bram, Blow.Everything("assassination"));
            CrossToRedgate(game);

            double[] chunks = [5400, 12 * 3600, 36 * 3600, 48 * 3600];
            foreach (double c in chunks)
                if (world.Clock.Now + c < endAt) world.Rest(c);
            if (world.Clock.Now < endAt) world.Rest(endAt - world.Clock.Now);

            away = ReadOutcome(world);
            Assert.Equal(slept, away);
            Assert.Empty(world.Warned);
        });

        // Run C: Kill Bram at Day 2 11:00, save & quit at Day 2 11:30 WHILE the post is vacant, resume, and finish week.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using (ChaosProduct game = new(engine, saveStore: store))
            {
                ChaosWorld world = game.World;
                CrossToNorthbank(game);
                world.Rest(killAt - world.Clock.Now);
                world.Harm.Hurt(world.People.Bram, Blow.Everything("assassination"));
                world.Rest(1800); // Day 2 11:30 — still vacant!
                Assert.Null(world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
                Assert.Contains("vacant", game.InspectGrain());
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store);
            Assert.Null(resumed.World.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
            Assert.NotNull(resumed.World.People.NextReviewAt);
            resumed.World.Rest(endAt - resumed.Clock.Now);
            savedWhileVacant = ReadOutcome(resumed.World);
            Assert.Equal(slept, savedWhileVacant);
            Assert.Empty(resumed.World.Warned);
        });
    }

    [Fact]
    public void Driver_killed_on_road_hands_over_with_escort_and_strands_when_both_killed()
    {
        using EngineTestHost host = EngineTestHost.Create();
        const double FourDays = 4 * ChaosGrainEconomy.DaySeconds;
        double endAt = 12 * 3600 + FourDays;

        // Case A: Driver dies on Day 0 outbound while Escort is alive -> Escort takes reins mid-road (TakesOver),
        // then Osric takes the valley.carter post after handover delay and drives subsequent days; same slept vs saved-while-vacant!
        SuccessionOutcome sleptWithEscort = null!;
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            world.Rest(200);
            world.Harm.Hurt(world.Convoy.Carter, Blow.Everything("ambush"));
            Assert.Null(world.People.HolderOriginName(ChaosPeople.ValleyCarterPost));

            world.Rest(endAt - world.Clock.Now);
            sleptWithEscort = ReadOutcome(world);
            Assert.Equal("osric", sleptWithEscort.CarterHolder);
            Assert.Equal("escort-1", sleptWithEscort.EscortHolder);
            Assert.Equal(0ul, sleptWithEscort.TotalShortageSacks);
            Assert.Equal(5, sleptWithEscort.ConvoysDispatched);
            Assert.Contains("Osric", game.InspectGrain());
            Assert.Empty(world.Warned);
        });

        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using (ChaosProduct game = new(engine, saveStore: store))
            {
                ChaosWorld world = game.World;
                world.Rest(200);
                world.Harm.Hurt(world.Convoy.Carter, Blow.Everything("ambush"));
                world.Rest(world.Convoy.OutboundTravelSeconds + 60); // Wagon delivered by Escort & returning, valley.carter post still in 2 h handover gap!
                Assert.True(world.Convoy.Delivered);
                Assert.Null(world.People.HolderOriginName(ChaosPeople.ValleyCarterPost));
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store);
            Assert.Null(resumed.World.People.HolderOriginName(ChaosPeople.ValleyCarterPost));
            resumed.World.Rest(endAt - resumed.Clock.Now);
            Assert.Equal(sleptWithEscort, ReadOutcome(resumed.World));
            Assert.Empty(resumed.World.Warned);
        });

        // Case B: Both driver and escort die on the road -> journey ends, wagon stands stranded on the road,
        // and even after Osric takes the valley.carter seat in town, the stranded wagon NEVER teleports home!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            world.Rest(world.Convoy.OutboundTravelSeconds - 10);
            game.Step(Still, 1f / 60);
            Assert.True(world.Convoy.Way is { InPlay: true });

            world.Harm.Hurt(world.Convoy.Carter, Blow.Everything("ambush"));
            world.Harm.Hurt(world.Convoy.Escort, Blow.Everything("ambush"));
            game.Step(Still, 1f / 60);

            Assert.Null(world.Convoy.Way);
            Assert.False(world.Convoy.IsWagonHome);
            Assert.Equal(1, world.Grain.ConvoysDispatched);

            // Advance 2 full days: Osric takes the driver seat, but the wagon is still stranded on the road -> no teleporting!
            world.Rest(2 * ChaosGrainEconomy.DaySeconds);
            Assert.Equal("osric", world.People.HolderOriginName(ChaosPeople.ValleyCarterPost));
            Assert.False(world.Convoy.IsWagonHome);
            Assert.Equal(1, world.Grain.ConvoysDispatched);
            Assert.Equal(RedgateRationStatus.Starving, world.Grain.Status);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Double_hatting_keeps_redgate_running_and_depot_book_transfers_written_records_not_private_memory()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Part 1: Kill both Maren and Hale -> Mercer double-hats BOTH redgate.watch and redgate.storekeeper so Redgate still sends signed receipts!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            world.Harm.Hurt(world.People.Maren, Blow.Everything("raid"));
            // Hale lives in the Watchhouse; visit Watchhouse to kill him too.
            Vector3 doorFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f);
            game.Player.Place(doorFeet, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing(world.Layout.WatchhouseDoor.Id));
            for (int i = 0; i < 10 && world.Crossings.HoldsWorld; i++) game.Step(Still, 1f / 60);
            game.Step(Still, 1f / 60);
            world.Harm.Hurt(world.People.Hale, Blow.Everything("raid"));

            // Advance past handover delay (2 h): Captain Mercer holds BOTH watch and storekeeper!
            world.Rest(3 * 3600);
            Assert.Equal("mercer", world.People.HolderOriginName(ChaosPeople.RedgateWatchPost));
            Assert.Equal("mercer", world.People.HolderOriginName(ChaosPeople.RedgateStorekeeperPost));
            Assert.Contains("double-hatting", game.InspectGrain());

            // Advance through Day 1's convoy delivery and receipt arrival: Mercer witnesses delivery and Bram reads Mercer's receipt!
            world.Rest(ChaosGrainEconomy.DaySeconds);
            IReadOnlyList<Learned> mercerKnows = world.Reports.Knowledge.Of("mercer", world.Clock.Now);
            Assert.Contains(mercerKnows, l => l.Account.What == ChaosReports.Delivered);
            Assert.Empty(world.Warned);
        });

        // Part 2: Personal memory does NOT transfer on handover, while Northbank's depot ledger DOES — unless the book is destroyed!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            // Bram learns a private verbal rumor not written in the depot ledger.
            world.Reports.Knowledge.Learns("bram", new Account("private-rumor", "heard-in-tavern") { At = world.Clock.Now }, How.Heard, world.Clock.Now);

            CrossToNorthbank(game);
            world.Harm.Hurt(world.People.Bram, Blow.Everything("assassination"));
            world.Rest(3 * 3600); // Osric takes over and reads the intact depot ledger.

            Assert.Equal("osric", world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
            IReadOnlyList<Learned> osricKnows = world.Reports.Knowledge.Of("osric", world.Clock.Now);
            Assert.Contains(osricKnows, l => l.Account.What == ChaosReports.Dispatched && l.From == ChaosReports.DepotBookHolder);
            Assert.DoesNotContain(osricKnows, l => l.Account.Matter == "private-rumor");
        });

        // Part 3: Destroy the depot book before Bram dies -> Osric takes the desk with no dispatch record!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            world.Reports.DestroyDepotBook();

            CrossToNorthbank(game);
            world.Harm.Hurt(world.People.Bram, Blow.Everything("assassination"));
            world.Rest(3 * 3600);

            Assert.Equal("osric", world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
            IReadOnlyList<Learned> osricKnows = world.Reports.Knowledge.Of("osric", world.Clock.Now);
            Assert.DoesNotContain(osricKnows, l => l.Account.What == ChaosReports.Dispatched);
        });
    }

    private static SuccessionOutcome ReadOutcome(ChaosWorld world) => new(
        world.Days,
        world.Grain.NorthbankStock,
        world.Convoy.InGranary,
        world.Grain.TotalConsumed,
        world.Grain.TotalShortageSacks,
        world.Grain.ConvoysDispatched,
        world.People.HolderOriginName(ChaosPeople.NorthbankFactorPost),
        world.People.HolderOriginName(ChaosPeople.RedgateStorekeeperPost),
        world.People.HolderOriginName(ChaosPeople.ValleyCarterPost),
        world.People.HolderOriginName(ChaosPeople.ValleyEscortPost),
        world.People.HolderOriginName(ChaosPeople.RedgateWatchPost));

    private static void CrossToNorthbank(ChaosProduct game)
    {
        ChaosWorld world = game.World;
        Vector3 postFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.2f);
        game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60);
        Assert.Null(world.UseThing(world.Layout.NorthbankPost.Id));
        for (int i = 0; i < 10 && world.Crossings.HoldsWorld; i++) game.Step(Still, 1f / 60);
        game.Step(Still, 1f / 60);
        Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
    }

    private static void CrossToRedgate(ChaosProduct game)
    {
        ChaosWorld world = game.World;
        Vector3 postFeet = world.Roster.InScene(ChaosMap.Northbank, world.Layout.RedgatePost.At.Feet + Facing.Forward(world.Layout.RedgatePost.At.Yaw) * 1.2f);
        game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60);
        Assert.Null(world.UseThing(world.Layout.RedgatePost.Id));
        for (int i = 0; i < 10 && world.Crossings.HoldsWorld; i++) game.Step(Still, 1f / 60);
        game.Step(Still, 1f / 60);
        Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
    }
}
