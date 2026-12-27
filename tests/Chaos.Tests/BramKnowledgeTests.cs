using System.Numerics;
using System.Text;
using Chaos.Land;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class BramKnowledgeTests
{
    private static readonly FpsInputFrame Still = default;

    [Fact]
    public void Bram_does_not_know_about_missing_grain_until_marens_receipt_arrives_and_orders_replacement()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Jump to Northbank at 12:00 while the convoy is leaving, steal 6 sacks (leaving 8).
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));
            Assert.Equal(8ul, world.Convoy.OnWagon);

            // Player now knows more than Bram: player saw 8 left on the wagon, while Bram still thinks he sent 14.
            string playerKnows = game.InspectKnowledge("player");
            Assert.Contains("8 sacks", playerKnows);

            SpeakTo(game, world.People.Bram, "bram");
            Assert.Contains("14 sacks", world.LastNotice);
            Assert.Contains("heard nothing from Redgate", world.LastNotice);
            Assert.DoesNotContain("8 sacks", world.LastNotice);

            // Advance until after the convoy unloads 8 sacks at Redgate, while the 300 s receipt is still on the road.
            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(oneWay + 45);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(8ul, world.Convoy.InGranary);
            Assert.NotNull(world.Reports.PendingReceipt);
            Assert.Equal(8ul, world.Reports.PendingReceipt!.Sacks);

            // Because the player is still in Northbank, neither the play HUD nor Bram leaks Redgate's unloading yet.
            Assert.DoesNotContain("unloaded", world.PlayConvoyLine);
            SpeakTo(game, world.People.Bram, "bram");
            Assert.Contains("14 sacks", world.LastNotice);
            Assert.Contains("heard nothing from Redgate", world.LastNotice);
            Assert.Empty(world.Reports.Orders);

            // Advance past receipt arrival and Bram's decision deadline.
            world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 60);
            Assert.Null(world.Reports.PendingReceipt);
            Assert.Single(world.Reports.Orders);

            BramOrder order = world.Reports.FirstOrder!;
            Assert.Equal(BramAction.SendReplacement, order.Action);
            Assert.Equal(6ul, order.ReplacementSacks);
            Assert.False(order.IsFollowUp);
            Assert.Contains("shortfall of 6 sacks", order.Why);
            Assert.Contains("no culprit", order.Why);
            Assert.Contains("Maren's signed receipt", order.Why);

            // Bram preserves the observation time (arrivedAt) distinct from when he read the receipt.
            IReadOnlyList<Learned> bramKnows = world.Reports.Knowledge.Of("bram", world.Clock.Now);
            Learned delivered = Assert.Single(bramKnows, l => l.Account.What == ChaosReports.Delivered);
            Assert.Equal(world.Convoy.ArrivedAt!.Value, delivered.Account.At, 1e-6);
            Assert.Equal(world.Convoy.ArrivedAt!.Value + ChaosReports.DefaultReceiptTravelSeconds, delivered.Since, 1e-6);
            Assert.Equal(ChaosReports.ReceiptHolder, delivered.From);
            Assert.Equal("maren", delivered.Account.Began);

            // Speaking to Bram explains his order and hands his accounts to the player; Follow traces the chain.
            SpeakTo(game, world.People.Bram, "bram");
            Assert.Contains("order 6 sacks replacement grain", world.LastNotice);
            string trace = game.FollowNews();
            Assert.Contains("Maren", trace);
            Assert.Contains("Maren's signed receipt", trace);
            Assert.Contains("Factor Bram", trace);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Delayed_receipt_causes_inquiry_at_deadline_then_late_follow_up_keeping_first_order()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            // First verify that leaving DecisionDeadlineOffsetSeconds=0 incorporates custom ReceiptTravelSeconds (Step 2 mend).
            double seed7RoadLen = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).PrimaryRoadLength;
            double normalDeadline = ChaosReports.DefaultDeadlineOffsetFor(seed7RoadLen, ChaosReports.DefaultReceiptTravelSeconds);
            double slowDeadline = ChaosReports.DefaultDeadlineOffsetFor(seed7RoadLen, 600);
            Assert.True(slowDeadline >= normalDeadline + 299);

            // Delay receipt travel to 600 s while keeping Bram's normal decision deadline so the receipt arrives AFTER deadline.
            BramSchedule delayed = new(ReceiptTravelSeconds: 600, DecisionDeadlineOffsetSeconds: normalDeadline);
            using ChaosProduct game = new(engine, bramSchedule: delayed);
            ChaosWorld world = game.World;

            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));

            // Advance past deadline, before the delayed 600 s receipt arrives.
            world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 30);
            Assert.Equal(8ul, world.Convoy.InGranary);
            Assert.NotNull(world.Reports.PendingReceipt);
            Assert.Single(world.Reports.Orders);

            BramOrder first = world.Reports.Orders[0];
            Assert.Equal(BramAction.SendInquiry, first.Action);
            Assert.Equal(0ul, first.ReplacementSacks);
            Assert.False(first.IsFollowUp);
            Assert.Contains("heard nothing from Redgate", first.Why);

            // Advance past the late receipt arrival: first order stays in record, follow-up amends it.
            world.Rest(world.Reports.PendingReceipt!.ArrivesAt - world.Clock.Now + 30);
            Assert.Null(world.Reports.PendingReceipt);
            Assert.Equal(2, world.Reports.Orders.Count);
            Assert.Equal(first, world.Reports.Orders[0]);

            BramOrder followUp = world.Reports.Orders[1];
            Assert.True(followUp.IsFollowUp);
            Assert.Equal(BramAction.SendReplacement, followUp.Action);
            Assert.Equal(6ul, followUp.ReplacementSacks);
            Assert.Contains("amending my earlier inquiry", followUp.Why);
            Assert.Equal(world.Convoy.ArrivedAt!.Value + 600, followUp.At, 1e-6);

            SpeakTo(game, world.People.Bram, "bram");
            Assert.Contains("Earlier at", world.LastNotice);
            Assert.Contains("order 6 sacks replacement grain", world.LastNotice);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Saving_between_unloading_and_receipt_while_bram_is_away_produces_exact_same_order_and_times()
    {
        using EngineTestHost host = EngineTestHost.Create();

        BramOrder baselineOrder = null!;
        double baselineReceiptSince = 0;

        // Baseline run: steal 6 sacks in Northbank, return to Redgate (so Bram is Away), let receipt & deadline run uninterrupted.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));
            game.JumpToSite(world.Land.Redgate);
            game.Step(Still, 1f / 60);

            Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));
            world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 60);
            Assert.Single(world.Reports.Orders);
            baselineOrder = world.Reports.FirstOrder!;
            baselineReceiptSince = Assert.Single(world.Reports.Knowledge.Of("bram", world.Clock.Now), l => l.Account.What == ChaosReports.Delivered).Since;
        });

        // Saved run: quit & resume in Redgate (Bram is Away) BETWEEN unloading and receipt arrival, then save/reload again after the order.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double expectedReceiptAt;

            using (ChaosProduct game = new(engine, saveStore: store))
            {
                ChaosWorld world = game.World;
                game.JumpToSite(world.Land.Northbank);
                game.Step(Still, 1f / 60);
                Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
                game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Equal(6ul, world.Convoy.TakeFromWagon(world.Player, 6));
                game.JumpToSite(world.Land.Redgate);
                game.Step(Still, 1f / 60);

                // Advance to just after Redgate unloading while the receipt is in transit and Bram is Away.
                world.Rest(world.Convoy.OutboundTravelSeconds + 45);
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));
                Assert.NotNull(world.Reports.PendingReceipt);
                expectedReceiptAt = world.Reports.PendingReceipt!.ArrivesAt;

                // Player speaks to Maren at Redgate and hears 8 sacks unloaded — player knows before Bram!
                SpeakTo(game, world.People.Maren, "maren");
                Assert.Contains("8 sacks unloaded", world.LastNotice);

                game.Shutdown();
            }

            using (ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store))
            {
                ChaosWorld world = resumed.World;
                Assert.Equal(ChaosMap.Granary, world.PlayerSpot.Place);
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));
                Assert.NotNull(world.Reports.PendingReceipt);
                Assert.Equal(expectedReceiptAt, world.Reports.PendingReceipt!.ArrivesAt, 1e-6);
                Assert.Empty(world.Reports.Orders);

                // Finish passing time past receipt arrival and deadline while Bram stays Away.
                world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 60);
                Assert.Null(world.Reports.PendingReceipt);
                Assert.Single(world.Reports.Orders);
                BramOrder order = world.Reports.FirstOrder!;
                Assert.Equal(baselineOrder, order);
                double receiptSince = Assert.Single(world.Reports.Knowledge.Of("bram", world.Clock.Now), l => l.Account.What == ChaosReports.Delivered).Since;
                Assert.Equal(baselineReceiptSince, receiptSince, 1e-6);

                // Save after the order and reload once more, then walk to Northbank and ask Bram why he decided as he did.
                Assert.Contains("mine", resumed.SaveByHand());
                Assert.Contains("Loaded", resumed.LoadSlot(ChaosSaves.ByHand));

                CrossToNorthbank(resumed);
                SpeakTo(resumed, resumed.World.People.Bram, "bram");
                Assert.Contains("shortfall of 6 sacks", resumed.World.LastNotice);
                Assert.Contains("Maren's signed receipt", resumed.World.LastNotice);
                Assert.Empty(resumed.World.Warned);
            }
        });
    }

    [Fact]
    public void Older_save_version_shows_notice_instead_of_silently_vanishing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            store.Write("auto-1", Encoding.UTF8.GetBytes("{\"Version\":1,\"Slot\":\"auto-1\",\"Mode\":0}"));

            using ChaosProduct game = ChaosProduct.ResumeFromStore(engine, store);
            Assert.NotNull(game.Saves.OlderVersionNotice);
            Assert.Contains("older version", game.Saves.OlderVersionNotice);
            Assert.Contains("older version", game.ListSaves());
        });
    }

    [Fact]
    public void Dead_bram_does_not_issue_orders_and_dead_maren_sends_no_receipt()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // If Bram dies before his deadline (still inside the 2 h handover gap), no dead factor gives orders.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            CrossToNorthbank(game);
            world.Harm.Hurt(world.People.Bram, Blow.Everything("ambush"));
            world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 60);
            Assert.True(world.Convoy.Delivered);
            Assert.Empty(world.Reports.Orders);
            Assert.Empty(world.Warned);
        });

        // If Maren dies before the convoy arrives (still inside the 2 h handover gap), no receipt is sent and Bram sends an inquiry at deadline.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            world.Harm.Hurt(world.People.Maren, Blow.Everything("ambush"));
            world.Rest(world.Reports.DecidesAt!.Value - world.Clock.Now + 60);
            Assert.True(world.Convoy.Delivered);
            Assert.Null(world.Reports.PendingReceipt);
            Assert.Single(world.Reports.Orders);
            Assert.Equal(BramAction.SendInquiry, world.Reports.FirstOrder!.Action);
            Assert.Empty(world.Warned);
        });
    }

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

    private static void SpeakTo(ChaosProduct game, ActorId who, string thingId)
    {
        ChaosWorld world = game.World;
        Vector3 feet = world.Roster.StandingOf(who).Feet;
        game.Player.Place(feet + new Vector3(0, 0, 1.3f), yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60);
        Assert.Null(world.UseThing(thingId));
    }
}
