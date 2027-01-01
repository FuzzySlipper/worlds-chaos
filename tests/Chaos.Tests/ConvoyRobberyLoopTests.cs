using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Chaos.Land;
using Chaos.Map;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Chaos.Tests;

/// <summary>
/// End-to-end proof for #13145 (Map travel C5 — rob the convoy and follow the consequences back to Redgate):
/// Redgate Granary dispatch -> relief-map intercept -> explicit Meet/Pass choice -> live 12.5 cm encounter ->
/// stealing 6 of 14 sacks -> escaping on foot through the fields -> same wagon delivering 8 with 1 signed receipt ->
/// Bram's delayed-receipt inquiry + follow-up -> 3-day return comparing intact delivery, tight-reserve shortage,
/// and identical relief arriving just before vs just after evening rations — across short/long advances and saves.
/// </summary>
public sealed class ConvoyRobberyLoopTests
{
    private static readonly FpsInputFrame Still = default;

    private sealed record RobberyOutcome(
        double ContactClock,
        double ContactMetres,
        ActorId DriverId,
        ActorId EscortId,
        double DeliveredAt,
        ulong GranaryAfterDelivery,
        ulong PlayerPackGrain,
        int ReceiptCount,
        BramOrder FirstOrder,
        ulong NorthbankAfterReplacement,
        ulong GranaryAfterEvening);

    [Fact]
    public void Full_robbery_loop_from_redgate_granary_matches_across_short_long_advances_and_saves()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Run A: single long advance to contact, meet, rob 6, escape through the fields, uninterrupted.
        RobberyOutcome longRun = RunRobberyLoop(host, chunkedWithSaves: false);

        // Run B: short chunked advances + real saves before contact, at offer, right after taking 6 sacks,
        // and after escaping through the fields (verifying the save slot increments before every reload),
        // plus mid-load landing snapshot restore and verifying a real quit during HoldsLoading keeps the prior slot.
        RobberyOutcome savedRun = RunRobberyLoop(host, chunkedWithSaves: true);

        Assert.Equal(longRun.ContactClock, savedRun.ContactClock, 0.001);
        Assert.Equal(longRun.ContactMetres, savedRun.ContactMetres, 0.01);
        Assert.Equal(longRun.DriverId, savedRun.DriverId);
        Assert.Equal(longRun.EscortId, savedRun.EscortId);
        Assert.Equal(longRun.DeliveredAt, savedRun.DeliveredAt, 0.001);
        Assert.Equal(8ul, longRun.GranaryAfterDelivery);
        Assert.Equal(8ul, savedRun.GranaryAfterDelivery);
        Assert.Equal(6ul, longRun.PlayerPackGrain);
        Assert.Equal(6ul, savedRun.PlayerPackGrain);
        Assert.Equal(1, longRun.ReceiptCount);
        Assert.Equal(1, savedRun.ReceiptCount);
        Assert.Equal(longRun.FirstOrder, savedRun.FirstOrder);
        Assert.Equal(BramAction.SendReplacement, savedRun.FirstOrder.Action);
        Assert.Equal(6ul, savedRun.FirstOrder.ReplacementSacks);
        Assert.Equal(longRun.NorthbankAfterReplacement, savedRun.NorthbankAfterReplacement);
        Assert.Equal(longRun.GranaryAfterEvening, savedRun.GranaryAfterEvening);
    }

    [Fact]
    public void Delayed_receipt_issues_inquiry_at_deadline_and_late_correction_preserves_first_order()
    {
        using EngineTestHost host = EngineTestHost.Create();
        double seed7RoadLen = LandTests.ReadOnlySeed(ChaosVoxelCountry.DefaultSeed).PrimaryRoadLength;
        double normalDeadline = ChaosReports.DefaultDeadlineOffsetFor(seed7RoadLen, ChaosReports.DefaultReceiptTravelSeconds);
        BramSchedule delayed = new(ReceiptTravelSeconds: 600, DecisionDeadlineOffsetSeconds: normalDeadline);

        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, bramSchedule: delayed));
        try
        {
            // Leave Redgate on the map, meet Convoy #1, steal 6 of 14 sacks, and escape through the fields.
            InterceptRobAndEscape(host, game, sacksToTake: 6);

            // Advance past Bram's normal decision deadline BEFORE the 600 s delayed receipt reaches Northbank.
            double lateReceiptArrivesAt = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                double due = w.Reports.DecidesAt!.Value;
                w.Rest(due - w.Clock.Now + 30);
                Assert.True(w.Convoy.Delivered);
                Assert.Equal(8ul, w.Convoy.InGranary);
                Assert.Equal(6ul, w.PlayerGrain);
                Assert.NotNull(w.Reports.PendingReceipt);
                Assert.Single(w.Reports.Orders);

                BramOrder first = w.Reports.Orders[0];
                Assert.Equal(BramAction.SendInquiry, first.Action);
                Assert.Equal(0ul, first.ReplacementSacks);
                Assert.False(first.IsFollowUp);
                Assert.Contains("heard nothing from Redgate", first.Why);
                return w.Reports.PendingReceipt!.ArrivesAt;
            });

            // Advance past the late receipt arrival: inquiry order stays intact, follow-up orders 6 replacement sacks.
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                BramOrder firstBefore = w.Reports.Orders[0];
                w.Rest(lateReceiptArrivesAt - w.Clock.Now + 30);
                Assert.Null(w.Reports.PendingReceipt);
                Assert.Equal(2, w.Reports.Orders.Count);
                Assert.Equal(firstBefore, w.Reports.Orders[0]);

                BramOrder followUp = w.Reports.Orders[1];
                Assert.True(followUp.IsFollowUp);
                Assert.Equal(BramAction.SendReplacement, followUp.Action);
                Assert.Equal(6ul, followUp.ReplacementSacks);
                Assert.Contains("amending my earlier inquiry", followUp.Why);
            });

            // Advance until the 6-sack replacement rolls out and unloads at Redgate, while ITS receipt is still on the road!
            double repReceiptAt = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                double oneWay = w.Convoy.OutboundTravelSeconds;
                // Wait past wagon return + loading delay + outbound delivery, stopping inside the 600 s receipt window.
                double target = 12 * 3600 + 3 * oneWay + 150;
                if (target > w.Clock.Now) w.Rest(target - w.Clock.Now);
                Assert.Equal(1, w.Grain.ReplacementsDispatched);
                Assert.Equal(14ul, w.Convoy.InGranary);
                Assert.NotNull(w.Reports.PendingReceipt);
                Assert.Equal(2, w.Reports.PendingReceipt!.ConvoyId);

                // Bram knows he dispatched relief convoy #2, and MUST NOT confirm receipt before Maren's receipt reaches Northbank!
                string bramBefore = w.Reports.SpeakAsFactor("bram", w.Clock.Now);
                Assert.Contains("still awaiting Redgate's signed receipt", bramBefore);
                Assert.Contains("order 6 sacks replacement grain", bramBefore);
                Assert.Contains("Earlier at", bramBefore);
                return w.Reports.PendingReceipt!.ArrivesAt;
            });

            // Once Maren's signed receipt for relief convoy #2 arrives, Bram confirms receipt cleanly!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                w.Rest(repReceiptAt - w.Clock.Now + 15);
                Assert.Null(w.Reports.PendingReceipt);
                string bramAfter = w.Reports.SpeakAsFactor("bram", w.Clock.Now);
                Assert.Contains("Relief convoy #2", bramAfter);
                Assert.Contains("confirmed by Maren's signed receipt", bramAfter);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Three_day_return_compares_intact_delivery_against_shortage_late_relief_and_timely_relief()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Compute exact delay from Bram's decision deadline so identical 6-sack relief arrives ~15 min BEFORE 18:00 vs ~15 min AFTER 18:00.
        double roadLen = LandTests.ReadOnlySeed(ChaosVoxelCountry.DefaultSeed).PrimaryRoadLength;
        double oneWay = roadLen / ChaosConvoy.Speed;
        double orderedAt = 12 * 3600 + ChaosReports.DefaultDeadlineOffsetFor(roadLen);
        double justBeforeDelay = Math.Max(60, (17 * 3600 + 45 * 60) - orderedAt - oneWay);
        double justAfterDelay = Math.Max(60, (18 * 3600 + 15 * 60) - orderedAt - oneWay);

        // 1. Intact delivery with tight reserves (NorthbankStartingStock = 14): 0 shortages, Maren reports intact & fed.
        (int intactShortDays, ulong intactMissed, string intactMaren, string intactBram, ulong intactPack) =
            RunThreeDayComparison(host, new ChaosGrainTuning(NorthbankStartingStock: 14), robSacks: 0);
        Assert.Equal(0, intactShortDays);
        Assert.Equal(0ul, intactMissed);
        Assert.Equal(0ul, intactPack);
        Assert.Contains("Deliveries arrived intact", intactMaren);
        Assert.Contains("no shortage", intactMaren);
        Assert.Contains("hold steady", intactBram);

        // 2. Theft with tight reserves (NorthbankStartingStock = 14): Day 0 18:00 falls short by 4 sacks; relief waits for Day 1 06:00.
        (int tightShortDays, ulong tightMissed, string tightMaren, string tightBram, ulong tightPack) =
            RunThreeDayComparison(host, new ChaosGrainTuning(NorthbankStartingStock: 14), robSacks: 6);
        Assert.Equal(1, tightShortDays);
        Assert.Equal(4ul, tightMissed);
        Assert.Equal(6ul, tightPack);
        Assert.Contains("Convoy #1 arrived short (8 sacks", tightMaren);
        Assert.Contains("short by 4 sacks", tightMaren);
        Assert.Contains("after that evening's rations", tightMaren);
        Assert.Contains("order 6 sacks replacement grain", tightBram);
        Assert.Contains("confirmed by Maren's signed receipt", tightBram);

        // 3. Theft + timely relief arriving JUST BEFORE 18:00 rations (~17:45): relief beats rations, 0 shortages!
        (int timelyShortDays, ulong timelyMissed, string timelyMaren, string timelyBram, ulong timelyPack) =
            RunThreeDayAccountingComparison(host, new ChaosGrainTuning(NorthbankStartingStock: 42, ReplacementDelaySeconds: justBeforeDelay), robSacks: 6);
        Assert.Equal(0, timelyShortDays);
        Assert.Equal(0ul, timelyMissed);
        Assert.Equal(6ul, timelyPack);
        Assert.Contains("Convoy #1 arrived short (8 sacks", timelyMaren);
        Assert.Contains("before 18:00:00 rations and kept Redgate fed with no shortage", timelyMaren);
        Assert.Contains("order 6 sacks replacement grain", timelyBram);
        Assert.Contains("confirmed by Maren's signed receipt", timelyBram);

        // 4. Theft + identical 6-sack relief arriving JUST AFTER 18:00 rations (~18:15): Day 0 falls short by 4 sacks despite same total!
        (int lateShortDays, ulong lateMissed, string lateMaren, _, ulong latePack) =
            RunThreeDayAccountingComparison(host, new ChaosGrainTuning(NorthbankStartingStock: 42, ReplacementDelaySeconds: justAfterDelay), robSacks: 6);
        Assert.Equal(1, lateShortDays);
        Assert.Equal(4ul, lateMissed);
        Assert.Equal(6ul, latePack);
        Assert.Contains("Convoy #1 arrived short (8 sacks", lateMaren);
        Assert.Contains("short by 4 sacks at 18:00:00 rations", lateMaren);
        Assert.Contains("after that evening's rations", lateMaren);

        // 5. Partial relief arriving IN TIME before 18:00 (NorthbankStartingStock = 16, robSacks = 6 -> 2-sack early relief leaves deficit of 2):
        //    Maren must report the 2 sacks arrived in time before 18:00 rations and still left a 2-sack deficit (never calling them late).
        (int partialShortDays, ulong partialMissed, string partialMaren, _, ulong partialPack) =
            RunThreeDayAccountingComparison(host, new ChaosGrainTuning(NorthbankStartingStock: 16), robSacks: 6);
        Assert.Equal(1, partialShortDays);
        Assert.Equal(2ul, partialMissed);
        Assert.Equal(6ul, partialPack);
        Assert.Contains("Convoy #1 arrived short (8 sacks", partialMaren);
        Assert.Contains("relief convoy #2 (2 sacks) arrived in time", partialMaren);
        Assert.Contains("before 18:00:00 rations, but still left Redgate short by 2 sacks", partialMaren);
        Assert.DoesNotContain("after that evening's rations", partialMaren);

        // 6. Short load covered by Redgate stock with no shortage (NorthbankStartingStock = 14, robSacks = 1 -> 13 delivered vs 12 eaten):
        //    Maren must report Convoy #1 arrived short and stock covered rations, never falsely claiming "Deliveries arrived intact".
        (int coveredShortDays, ulong coveredMissed, string coveredMaren, _, ulong coveredPack) =
            RunThreeDayAccountingComparison(host, new ChaosGrainTuning(NorthbankStartingStock: 14), robSacks: 1);
        Assert.Equal(0, coveredShortDays);
        Assert.Equal(0ul, coveredMissed);
        Assert.Equal(1ul, coveredPack);
        Assert.Contains("Convoy #1 arrived short (13 sacks", coveredMaren);
        Assert.Contains("covered 18:00:00 rations with no shortage", coveredMaren);
        Assert.DoesNotContain("Deliveries arrived intact", coveredMaren);
    }

    [Fact]
    public void Pass_save_reapproach_bridge_collapse_fight_refusal_controls_and_no_room_meeting_landing()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Pass at contact -> save inside 8 m exit boundary -> reload -> resume -> reverse across same wagon: ZERO second offer!
        //    Then step down and start a fresh trip: new trip can meet a convoy again.
        using (InMemorySaveStore store = new())
        {
            long slotBefore = 0;
            ChaosProduct game = host.Call(engine => new ChaosProduct(engine, saveStore: store));
            try
            {
                host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    game.Start();
                    Assert.True(game.OpenReliefMap());
                    GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                    Assert.Null(w.StartOrRerouteMapTravel(toNb));

                    // Advance to contact offer: doing nothing freezes clock and metres.
                    w.Travel.Advance(2000);
                    Assert.NotNull(w.Meetings.Offer);
                    Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                    double frozenClock = w.Clock.Now;
                    double frozenMetres = w.Travel.Metres!.Value;
                    ulong tick = 10;
                    StepFrames(game, ref tick, 20);
                    Assert.Equal(frozenClock, w.Clock.Now, 3);
                    Assert.Equal(frozenMetres, w.Travel.Metres!.Value, 3);

                    // Verify UI summary & D-pad focus expose Meet and Pass cleanly.
                    TravelViewSummary summary = w.TravelRules.ReadSummary("12:18", "Fine", "")!;
                    Assert.True(summary.HasMeetingOffer);
                    Assert.True(summary.CanMeet);
                    Assert.True(summary.CanPass);
                    PressPad(game, ref tick, ControllerButton.Button15);
                    Assert.Equal("meet", game.ReliefMapFocusedAction);
                    PressPad(game, ref tick, ControllerButton.Button15);
                    Assert.Equal("pass", game.ReliefMapFocusedAction);

                    // Pass without resuming yet (staying inside the 8 m exit boundary!) and save cleanly.
                    string passText = game.PassRoadContact(resume: false);
                    Assert.Contains("meeting=none", passText);
                    Assert.Null(w.Meetings.Offer);
                    Assert.Equal(w.Grain.ActiveConvoyId, w.TravelRules.PassedConvoyId);

                    slotBefore = game.Saves.Newest?.Number ?? 0;
                    Assert.True(game.Saves.SaveManual(ChaosSaves.ByHand, "passed inside 8m"));
                    Assert.True(game.Saves.Newest!.Number > slotBefore, "Save slot number must increment.");
                });
            }
            finally
            {
                host.Call(_ => game.Dispose());
            }

            // Reload inside the 8 m exit boundary: resuming AND reversing back across the SAME wagon produces ZERO second offer!
            ChaosProduct reloaded = host.Call(engine => ChaosProduct.ResumeFromStore(engine, store));
            try
            {
                host.Call(_ =>
                {
                    ChaosWorld w = reloaded.World;
                    Assert.True(w.Travel.IsActive);
                    Assert.Null(w.Meetings.Offer);
                    Assert.Equal(w.Grain.ActiveConvoyId, w.TravelRules.PassedConvoyId);

                    Assert.True(w.Travel.Resume());
                    w.Travel.Advance(30);
                    Assert.Null(w.Meetings.Offer);

                    // Reverse and chase back across the same wagon on the same trip: still no second offer!
                    w.Travel.Reverse(resume: true);
                    w.Travel.Advance(60);
                    Assert.Null(w.Meetings.Offer);

                    // Step down clears PassedConvoyId cleanly.
                    Assert.Null(w.Travel.StepDown());
                });
                TestCrossings.WaitForCrossing(host, reloaded);
                host.Call(_ =>
                {
                    Assert.False(reloaded.World.Travel.IsActive);
                    Assert.Null(reloaded.World.TravelRules.PassedConvoyId);
                });
            }
            finally
            {
                host.Call(_ => reloaded.Dispose());
            }
        }

        // 2. Bridge collapse under wagon keeps the SAME Journeys instance (Journeys.End), avoids "nobody left to drive it", and emits ZERO ghost offer!
        host.Call(engine =>
        {
            using ChaosProduct bridgeGame = new(engine);
            ChaosWorld w = bridgeGame.World;
            ChaosBridgeCrossing bridge1 = w.Land.Bridges[0];
            Journeys initialJourneys = w.Convoy.Journeys;

            Assert.Null(w.StartSignpostTravel(toNorthbank: true));
            double midTime = bridge1.DistanceAlongRoad / (ChaosConvoy.Speed / w.Clock.Pace);
            w.Travel.Advance(midTime);
            Assert.NotNull(w.Convoy.Way);

            w.DestroyBridge(bridge1.Index);
            Assert.Same(initialJourneys, w.Convoy.Journeys);
            Assert.Null(w.Convoy.Way);
            Assert.Contains("collapsed", w.LastNotice, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("nobody left to drive it", w.LastNotice, StringComparison.OrdinalIgnoreCase);
            Assert.Null(w.Meetings.Offer);

            // Travel all the way up to the broken bridge bank: zero ghost offers!
            w.Travel.Advance(3000);
            Assert.Null(w.Meetings.Offer);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
        });

        // 3. Switchable fight refusal (RefuseTravelInFight) + blocked meeting landing (AlsoFits -> NoRoom) + pack-screen take observation!
        ChaosProduct fightGame = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            // 3a. Active shot/attack refuses BOTH signpost and relief-map departure when RefuseTravelInFight == true, allows when false.
            host.Call(_ =>
            {
                ChaosWorld w = fightGame.World;
                fightGame.Start();
                w.Armory.Select("carbine");
                Vector3 eyes = fightGame.Player.Eyes;
                Vector3 aim = Vector3.Normalize(new Vector3(0, 0, -1));
                Assert.True(w.BeginPlayerAttack("carbine", aim, eyes));

                double clockBefore = w.Clock.Now;
                string? signpostWhy = w.StartSignpostTravel(toNorthbank: true);
                Assert.NotNull(signpostWhy);
                Assert.False(w.Travel.IsActive);
                GrainRoadPreview preview = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.False(preview.CanSetOut);
                Assert.NotNull(preview.Refusal);
                Assert.Equal(clockBefore, w.Clock.Now, 6);

                // Flipping the single switchable rule allows setting out cleanly; restore it afterward.
                w.RefuseTravelInFight = false;
                Assert.True(w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank").CanSetOut);
                w.RefuseTravelInFight = true;

                // Let the shot/action finish cleanly.
                for (int i = 0; i < 180 && w.ThreatUnderWay() is not null; i++)
                    fightGame.Step(Still, 1f / 60f);
                Assert.Null(w.ThreatUnderWay());
            });

            // 3b. Meet convoy with driver blocked -> AlsoFits / Journeys.CouldCome fails with NoRoom, nobody moves, retry succeeds!
            IDisposable driverBlock = host.Call(_ =>
            {
                ChaosWorld w = fightGame.World;
                Assert.Null(w.StartSignpostTravel(toNorthbank: true));
                w.Travel.Advance(2000);
                Assert.NotNull(w.Meetings.Offer);

                // Block the wagon's driver road spot with a solid rockslide so Journeys.CouldCome fails while the player spot stays clear.
                Spot otherAt = w.Meetings.Offer!.OtherAt;
                Vector3 otherValley = w.Atlas.In(ChaosMap.Valley, otherAt).Feet;
                w.PrepareOrigin(otherAt, countAsRebase: false);
                (long ox, long oz) = w.CurrentOrigin;
                Vector3 blockCenter = new(otherValley.X - ox, otherValley.Y + 0.8f, otherValley.Z - oz);
                return w.Boxes.Add([new Box(blockCenter, new Vector3(2.4f, 1.8f, 2.4f), ChaosMap.Stone)]);
            });

            double clockBeforeNoRoom = host.Call(_ =>
            {
                ChaosWorld w = fightGame.World;
                double c = w.Clock.Now;
                // Trigger Meet via compact road-strip Enter key!
                ulong tick = 100;
                PressKey(fightGame, ref tick, KeyboardControl.Enter);
                Assert.True(w.Meetings.IsLanding);
                Assert.True(w.Travel.IsSteppingDown);
                return c;
            });

            TestCrossings.WaitForCrossing(host, fightGame, onHeldTick: () =>
                Assert.Equal(clockBeforeNoRoom, fightGame.World.Clock.Now, 0.001));

            host.Call(_ =>
            {
                ChaosWorld w = fightGame.World;
                Assert.True(w.Travel.IsActive, "Failed meeting landing must keep trip active.");
                Assert.NotNull(w.Meetings.Offer);
                Assert.Equal(TripOutcome.NoRoom, w.Meetings.LastFailure?.How);
                Assert.Equal(clockBeforeNoRoom, w.Clock.Now, 0.001);
                Assert.False(w.Convoy.Way!.InPlay);

                // Clear the rockslide and retry via typed command!
                driverBlock.Dispose();
                string meetResult = fightGame.MeetRoadContact();
                Assert.Contains("meeting=landing", meetResult);
            });

            TestCrossings.WaitForCrossing(host, fightGame);

            host.Call(_ =>
            {
                ChaosWorld w = fightGame.World;
                Assert.False(w.Travel.IsActive);
                Assert.Equal(clockBeforeNoRoom, w.Clock.Now, 0.001);
                Assert.True(w.Convoy.Way!.InPlay);

                // Take 1 sack via the wagon's container/Search pack screen and verify Reports.PlayerObservedWagon recorded it!
                Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
                Vector3 ahead = Facing.Forward(wagon.Placed.Turn);
                Vector3 beside = new(-ahead.Z, 0, ahead.X);
                fightGame.Player.Place(wagon.Placed.At + beside * 1.5f, yawDegrees: 0, onFloor: true);
                fightGame.Step(Still, 1f / 60f);

                Assert.Null(w.OpenContainer(ChaosMap.GrainWagonId));
                Assert.True(w.Search.IsOpen);
                Assert.Null(w.UseThing(ChaosMap.GrainWagonId)); // take-grain via Uses.Begin triggers Told with GrainWagonId
                Assert.Equal(1ul, w.PlayerGrain);
                Assert.Contains("13 sacks", fightGame.InspectKnowledge("player"));
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => fightGame.Dispose());
        }
    }

    [Fact]
    public void Chased_by_hostile_escort_refuses_map_travel_until_noticing_loses_sight_and_hostile_unaware_never_locks_map()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine));
        try
        {
            // 1. A hostile actor far off in the valley (Osric at Northbank, unaware of player) must NEVER lock map travel at Redgate!
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                w.NoticingRules.MarkHostile("osric");
                Assert.Equal(Awareness.Unaware, w.Notices.HowMuch("osric", ChaosNoticing.PlayerSubjectId));
                GrainRoadPreview fromRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(fromRedgate.CanSetOut, $"Distant unaware hostile must never lock map: {fromRedgate.Refusal}");

                // Set out to meet Convoy #1 on the grain road.
                Assert.Null(w.StartOrRerouteMapTravel(fromRedgate));
                w.Travel.Advance(2500);
                Assert.NotNull(w.Meetings.Offer);
                Assert.Null(w.Meetings.Meet());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 2. Rob the wagon right in front of the escort, run while seen -> escort pursues and map travel is refused ("They're still after you.")!
            Vector3 escortStart = default;
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.Convoy.Way is { InPlay: true });
                Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(w.Convoy.Escort));

                // Place player clearly visible to the escort beside the wagon and steal 6 sacks.
                Standing escortStanding = w.Roster.StandingOf(w.Convoy.Escort);
                escortStart = escortStanding.Feet;
                Vector3 aheadEscort = Facing.Forward(escortStanding.Yaw);
                Vector3 stealSpot = wagon.Placed.At + new Vector3(-aheadEscort.Z, 0, aheadEscort.X) * 1.4f;
                game.Player.Place(stealSpot, yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);

                for (int i = 0; i < 6; i++)
                    Assert.Null(w.UseThing(ChaosMap.GrainWagonId));

                // Step ~1 s in view so Noticing locks onto the fleeing thief and the escort begins moving toward them.
                for (int i = 0; i < 60; i++)
                    game.Step(Still, 1f / 60f);

                Awareness escortAware = w.Notices.HowMuch("escort-1", ChaosNoticing.PlayerSubjectId);
                Assert.True(escortAware is Awareness.Knows or Awareness.Uneasy,
                    $"Expected escort to spot or search for thief via Noticing, got {escortAware}.");

                // While seen/chased, BOTH relief map and signpost travel refuse with "They're still after you."!
                GrainRoadPreview refusedPreview = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.False(refusedPreview.CanSetOut);
                Assert.Equal(ChaosNoticing.ChasedRefusal, refusedPreview.Refusal);
                Assert.Equal(ChaosNoticing.ChasedRefusal, w.StartSignpostTravel(toNorthbank: true));
                Assert.False(w.Travel.IsActive);

                // The rule is switchable independently via RefuseTravelWhileChased!
                w.RefuseTravelWhileChased = false;
                Assert.True(w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate").CanSetOut);
                w.RefuseTravelWhileChased = true;
                Assert.Equal(ChaosNoticing.ChasedRefusal, w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate").Refusal);

                // Escort moved toward the player (pursuit active) while the wagon itself keeps moving on!
                float escortMoved = Vector3.Distance(escortStart, w.Roster.StandingOf(w.Convoy.Escort).Feet);
                Assert.True(escortMoved > 0.2f, $"Expected hostile escort to pursue thief, moved only {escortMoved:0.00} m.");
            });

            // 3. Save & reload mid-chase: active Noticing state and refusal survive cleanly!
            string chasedJson = host.Call(_ => game.World.SaveJson());
            host.Call(_ => game.Dispose());
            game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(chasedJson)));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.NoticingRules.IsHostile("escort-1"));
                Awareness afterLoad = w.Notices.HowMuch("escort-1", ChaosNoticing.PlayerSubjectId);
                Assert.True(afterLoad is Awareness.Knows or Awareness.Uneasy);
                Assert.Equal(ChaosNoticing.ChasedRefusal, w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate").Refusal);
            });

            // 4. Slip ~22 m down the grain road onto dry ground behind an opaque stone barricade (breaking line of sight
            //    while the escort stays awake in scene) and step real time until Noticing fades Knows -> Uneasy -> Unaware:
            //    - still refused while Uneasy (looking for player)
            //    - opens cleanly the moment escort stops looking (Awareness.Unaware), even while escort is still hostile and nearby!
            IDisposable wall = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Vector3 escortFeet = w.Roster.StandingOf(w.Convoy.Escort).Feet;
                Vector3 escortWorld = w.Atlas.In(ChaosMap.Valley, w.Roster.Where(w.Convoy.Escort)!.Value).Feet;
                double escortAlong = w.Layout.ProjectGrainRoad(escortWorld.X, escortWorld.Z, out Vector3 _, out double _, skipDestroyedBridges: true);

                // Pick a dry stretch of the grain road ~22 m away from the escort (never over a bridge/river) so road departure is clear once pursuit ends.
                double hideAlong = Math.Clamp(escortAlong + 22.0, 20.0, w.Layout.TravelGrainRoad.Length - 20.0);
                Spot candidate = w.Layout.TravelGrainRoad.At(hideAlong);
                if (w.Land.ColumnAt(candidate.Feet.X, candidate.Feet.Z).IsUnderWater)
                {
                    hideAlong = Math.Clamp(escortAlong - 22.0, 20.0, w.Layout.TravelGrainRoad.Length - 20.0);
                    candidate = w.Layout.TravelGrainRoad.At(hideAlong);
                }
                Vector3 hideSpot = w.Roster.InScene(candidate.Place, candidate.Feet);

                // Place a tall cross-shaped opaque stone barricade halfway between escort and hiding spot (~11 m from each)
                // so sight is blocked regardless of the road angle without touching either actor or blocking the player's road edge.
                Vector3 mid = Vector3.Lerp(escortFeet, hideSpot, 0.5f) + Vector3.UnitY * 2.0f;
                IDisposable cover = w.Boxes.Add([
                    new Box(mid, new Vector3(18.0f, 4.0f, 1.4f), ChaosMap.Stone),
                    new Box(mid, new Vector3(1.4f, 4.0f, 18.0f), ChaosMap.Stone),
                ]);
                game.Player.Place(hideSpot, yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);

                Vector3 escortEyes = w.Roster.StandingOf(w.Convoy.Escort).Feet + Vector3.UnitY * 1.5f;
                Vector3 playerEyes = game.Player.Feet + Vector3.UnitY * 1.5f;
                Assert.True(w.Walk.Barriers.Stops(Reaching.Look, escortEyes, playerEyes),
                    "Expected stone cover barricade to break line of sight between escort and hiding thief.");
                return cover;
            });

            try
            {
                host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    bool sawUneasyRefusal = false;
                    // Advance live steps (~30 s max) so Noticing fades naturally via Taking.Follows + Taking.Fades (no magic timer!).
                    for (int s = 0; s < 35; s++)
                    {
                        for (int f = 0; f < 60; f++)
                            game.Step(Still, 1f / 60f);

                        Awareness cur = w.Notices.HowMuch("escort-1", ChaosNoticing.PlayerSubjectId);
                        if (cur == Awareness.Uneasy)
                        {
                            sawUneasyRefusal = true;
                            Assert.Equal(ChaosNoticing.ChasedRefusal, w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate").Refusal);
                        }
                        if (cur == Awareness.Unaware)
                            break;
                    }

                    Assert.True(sawUneasyRefusal, "Expected escort to spend time Uneasy (still looking) before giving up.");
                    Assert.Equal(Awareness.Unaware, w.Notices.HowMuch("escort-1", ChaosNoticing.PlayerSubjectId));
                    Assert.True(w.NoticingRules.IsHostile("escort-1"));

                    // The moment they stop looking, map travel opens again cleanly!
                    GrainRoadPreview reopened = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                    Assert.True(reopened.CanSetOut, $"Map travel must open once pursuer loses sight and stops looking: {reopened.Refusal}");
                    Assert.Null(w.StartOrRerouteMapTravel(reopened));
                    Assert.True(w.Travel.IsActive);
                    Assert.Empty(w.Warned);
                });
            }
            finally
            {
                host.Call(_ => wall.Dispose());
            }
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Roadside_meeting_step_down_drawn_ground_single_reach_prompt_and_escort_call()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            ulong tick = 1;
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.Null(w.StartOrRerouteMapTravel(toNb));
                w.Travel.Advance(2500);
                Assert.NotNull(w.Meetings.Offer);
                Assert.Null(w.Meetings.Meet());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 1 & 3. Step-down landed beside the road 4-6 m ahead of the wagon, on dry ground, facing the wagon,
            //        AND near visual ground meshes are ALREADY drawn on the very first frame live play resumes!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Assert.True(w.Convoy.Way is { InPlay: true } way);
                Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

                Vector3 playerWorld = w.PlayerValleyWorldFeet();
                Assert.False(w.Land.ColumnAt(playerWorld.X, playerWorld.Z).IsUnderWater, "Meeting step-down must land on dry ground.");
                Assert.True(game.Country.NearRing.DrawnGroundReadyAround(playerWorld.X, playerWorld.Z, ChaosGround.ArrivalCarryRadius),
                    "Near ground meshes must be visibly ready before the map/road strip lets go.");
                Assert.True(game.Country.MidRing.ResidentChunks > 0,
                    "Mid-ring (50 cm) ground must be streamed before the map/road strip lets go.");
                AssertDrawnGroundRings(game.Country, playerWorld.X, playerWorld.Z, "convoy meeting step-down");

                Vector3 wagonWorld = w.Convoy.WagonWorldFeet(w.Clock.Now)!.Value;
                Vector3 driverWorld = w.Atlas.In(ChaosMap.Valley, w.Roster.Where(w.Convoy.Carter)!.Value).Feet;
                Vector3 roadFwd = Vector3.Normalize((driverWorld - wagonWorld) with { Y = 0 });
                Vector3 delta = (playerWorld - wagonWorld) with { Y = 0 };
                float aheadOfWagon = Vector3.Dot(delta, roadFwd);
                float lateralOffset = MathF.Abs(Vector3.Dot(delta, new Vector3(-roadFwd.Z, 0f, roadFwd.X)));

                Assert.InRange(aheadOfWagon, 3.5f, 6.5f);
                Assert.True(lateralOffset >= 1.4f, $"Expected roadside clearance beside lane, got {lateralOffset:0.00} m.");

                Vector3 lookDir = Facing.Forward(game.Player.Looks.YawRadians);
                Vector3 toWagon = Vector3.Normalize((wagonWorld - playerWorld) with { Y = 0 });
                Assert.True(Vector3.Dot(lookDir, toWagon) > 0.80f,
                    $"Expected player facing the approaching wagon (dot={Vector3.Dot(lookDir, toWagon):0.00}).");

                // 2. Without touching Player.Place (standing right where we stepped down), let the convoy roll past!
                //    Tomas must NOT halt for the player; the wagon rolls smoothly alongside within 2.4 m arm's reach,
                //    and on every single frame the prompt agrees 100% with Uses.WouldRefuse!
                bool sawMoveCloser = false;
                bool stoleFirstSackViaPrompt = false;
                string firstSackNotice = "";
                string secondSackNotice = "";
                for (int frame = 0; frame < 360; frame++)
                {
                    // Keep gaze aimed at the passing wagon as it rolls by, using real look updates (no Player.Place!).
                    Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable liveWagon));
                    Vector3 aim = Vector3.Normalize((liveWagon.Placed.At + Vector3.UnitY * 0.8f) - game.Player.Eyes);
                    float wantYawDeg = Facing.Yaw(aim) * (180f / MathF.PI);
                    float deltaYaw = wantYawDeg - game.Player.YawDegrees;
                    while (deltaYaw > 180f) deltaYaw -= 360f;
                    while (deltaYaw < -180f) deltaYaw += 360f;
                    float wantPitchDeg = MathF.Asin(Math.Clamp(aim.Y, -0.95f, 0.95f)) * (180f / MathF.PI);
                    game.Player.LookBy(deltaYaw, wantPitchDeg - game.Player.PitchDegrees);

                    StepFrames(game, ref tick, 1);

                    // Driver must keep rolling past without halting on the player.
                    Assert.Null(w.Convoy.EffectiveHeldBy);

                    if (w.Pointing.At?.Id == ChaosMap.GrainWagonId)
                    {
                        Refusal? wouldRefuse = w.Uses.WouldRefuse(w.Player, w.Pointing.Named(0));
                        string prompt = w.Prompt;
                        // Published HUD prompt must update immediately on the very same 1/60 s frame (never waiting 250 ms!).
                        Assert.Equal(prompt, game.PublishedPrompt);
                        if (prompt.StartsWith("[E] Steal 1 grain sack", StringComparison.Ordinal))
                        {
                            Assert.Null(wouldRefuse);
                            if (!stoleFirstSackViaPrompt)
                            {
                                // 4. Press E on the first sack: must succeed and immediately raise one clear call from the escort!
                                PressKey(game, ref tick, KeyboardControl.KeyE);
                                Assert.Equal(1ul, w.PlayerGrain);
                                firstSackNotice = w.LastNotice;
                                Assert.Equal(firstSackNotice, game.PublishedNotice);
                                stoleFirstSackViaPrompt = true;

                                // Second sack right away: succeeds without repeating the escort's call!
                                PressKey(game, ref tick, KeyboardControl.KeyE);
                                Assert.Equal(2ul, w.PlayerGrain);
                                secondSackNotice = w.LastNotice;
                                Assert.Equal(secondSackNotice, game.PublishedNotice);
                            }
                        }
                        else if (prompt.Contains("(move closer)", StringComparison.Ordinal))
                        {
                            sawMoveCloser = true;
                            Assert.NotNull(wouldRefuse);
                            Assert.Equal(RefusalKind.TooFar, wouldRefuse!.Kind);
                        }
                    }
                }

                Assert.True(sawMoveCloser, "Expected to see '(move closer)' while the approaching or departing wagon was outside 2.4 m reach.");
                Assert.True(stoleFirstSackViaPrompt, "Expected the passing wagon to come within 2.4 m reach from the roadside step-down spot.");
                Assert.Contains("Guild Escort:", firstSackNotice);
                Assert.DoesNotContain("Guild Escort:", secondSackNotice);
                Assert.Contains("12 left", secondSackNotice);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Spell_hands_selected_surfaces_first_theft_escort_call_without_repeating_or_rebuilding_hud_every_frame()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            ulong tick = 1;
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.Null(w.StartOrRerouteMapTravel(toNb));
                w.Travel.Advance(2500);
                Assert.NotNull(w.Meetings.Offer);
                Assert.Null(w.Meetings.Meet());
            });
            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.Convoy.Way is { InPlay: true });
                Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

                // Draw spell hands with the real toggle key (V), verify the casting hint is shown,
                // and verify idle frames (< HudIntervalSeconds = 0.25 s) do NOT rebuild PublishUi every frame.
                PressKey(game, ref tick, KeyboardControl.KeyV);
                Assert.True(w.Casting.Selected);
                Assert.Contains("focus", game.PublishedNotice, StringComparison.OrdinalIgnoreCase);

                StepFrames(game, ref tick, 2);
                int publishBeforeIdle = game.HudPublishCount;
                StepFrames(game, ref tick, 10); // 10/60 s = 0.167 s < 0.25 s HUD interval
                Assert.Equal(publishBeforeIdle, game.HudPublishCount);

                // Stand beside the passing wagon aimed straight at it with spell hands still selected.
                Vector3 ahead = Facing.Forward(wagon.Placed.Turn);
                Vector3 beside = new(-ahead.Z, 0f, ahead.X);
                game.Player.Place(wagon.Placed.At + beside * 1.6f, yawDegrees: 0, onFloor: true);
                Vector3 aim = Vector3.Normalize((wagon.Placed.At + Vector3.UnitY * 0.8f) - game.Player.Eyes);
                float wantYawDeg = Facing.Yaw(aim) * (180f / MathF.PI);
                float wantPitchDeg = MathF.Asin(Math.Clamp(aim.Y, -0.95f, 0.95f)) * (180f / MathF.PI);
                game.Player.Place(game.Player.Feet, wantYawDeg, onFloor: true);
                game.Player.LookBy(0f, wantPitchDeg - game.Player.PitchDegrees);
                StepFrames(game, ref tick, 1);

                Assert.True(w.Casting.Selected);
                Assert.StartsWith("[E] Steal 1 grain sack", game.PublishedPrompt, StringComparison.Ordinal);

                // First E with spell hands selected: immediately publishes the escort's one-time shout (not hidden by Casting.Hint!).
                PressKey(game, ref tick, KeyboardControl.KeyE);
                Assert.True(w.Casting.Selected);
                Assert.Equal(1ul, w.PlayerGrain);
                Assert.Contains("Guild Escort:", game.PublishedNotice);
                Assert.Equal(w.LastNotice, game.PublishedNotice);

                // Idle frames after the shout while spell hands stay selected must NOT re-trigger PublishUi every frame.
                int publishAfterCall = game.HudPublishCount;
                StepFrames(game, ref tick, 10);
                Assert.Equal(publishAfterCall, game.HudPublishCount);
                Assert.Contains("Guild Escort:", game.PublishedNotice);

                // Re-aim slightly at the rolling wagon and press E a second time: succeeds immediately, NO repeat shout.
                Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable movedWagon));
                Vector3 aim2 = Vector3.Normalize((movedWagon.Placed.At + Vector3.UnitY * 0.8f) - game.Player.Eyes);
                float deltaYaw2 = Facing.Yaw(aim2) * (180f / MathF.PI) - game.Player.YawDegrees;
                while (deltaYaw2 > 180f) deltaYaw2 -= 360f;
                while (deltaYaw2 < -180f) deltaYaw2 += 360f;
                float wantPitch2 = MathF.Asin(Math.Clamp(aim2.Y, -0.95f, 0.95f)) * (180f / MathF.PI);
                game.Player.LookBy(deltaYaw2, wantPitch2 - game.Player.PitchDegrees);
                StepFrames(game, ref tick, 1);

                PressKey(game, ref tick, KeyboardControl.KeyE);
                Assert.True(w.Casting.Selected);
                Assert.Equal(2ul, w.PlayerGrain);
                Assert.DoesNotContain("Guild Escort:", game.PublishedNotice);
                Assert.Contains("12 left", game.PublishedNotice);
                Assert.Equal(w.LastNotice, game.PublishedNotice);

                // Next spell key (X) returns the notice cleanly to the casting hint, again without per-frame rebuilds.
                PressKey(game, ref tick, KeyboardControl.KeyX);
                Assert.Contains("focus", game.PublishedNotice, StringComparison.OrdinalIgnoreCase);
                int publishAfterSwitch = game.HudPublishCount;
                StepFrames(game, ref tick, 10);
                Assert.Equal(publishAfterSwitch, game.HudPublishCount);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    private static RobberyOutcome RunRobberyLoop(EngineTestHost host, bool chunkedWithSaves)
    {
        using InMemorySaveStore store = new();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, saveStore: store, loadsIn: 2));
        try
        {
            ulong tick = 1;
            long lastSlotNumber = 0;

            // 1. Start at Redgate Granary on foot: speak to Maren to learn daily 12:00 dispatch (no live wagon position!),
            //    then step out of the granary onto the grain road before opening the relief map.
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                game.Start();
                Assert.Equal(ChaosMap.Redgate, w.PlayerSpot.Place);
                SpeakTo(game, w.People.Maren, "maren");
                Assert.Contains("12:00:00", w.LastNotice);
                Assert.Contains("14 sacks", w.LastNotice);

                // Leave Redgate Granary on foot onto the grain roadhead.
                Spot roadHead = w.Layout.TravelGrainRoad.At(w.Layout.TravelGrainRoad.Length - 2.0);
                Vector3 roadLocal = game.Country.LocalFromWorld(roadHead.Feet.X, roadHead.Feet.Y, roadHead.Feet.Z);
                game.Player.Place(roadLocal, yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);

                Assert.True(game.OpenReliefMap());
                // Speaking to Maren places a stale dated report pin frozen at Northbank (never live sight).
                ReliefMapMover marenReport = Assert.Single(game.ReliefMap.Intel.KnownMovers);
                Assert.Equal("report", marenReport.SightingKind);
                Assert.False(marenReport.InSightNow);
                Assert.InRange(double.Hypot(marenReport.WorldX - w.Land.Northbank.X, marenReport.WorldZ - w.Land.Northbank.Z), 0, 80.0);
                Assert.DoesNotContain("in sight", w.PlayConvoyLine, StringComparison.OrdinalIgnoreCase);

                // Plan and set out along the grain road toward Northbank via the relief map.
                GrainRoadPreview preview = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(preview.CanSetOut, $"Expected legal grain-road departure after leaving granary: {preview.Refusal}");
                Assert.Null(w.StartOrRerouteMapTravel(preview, playback: 16));
            });

            if (chunkedWithSaves)
            {
                // Short chunk before contact + real save & reload verifying slot number actually incremented.
                host.Call(_ =>
                {
                    game.World.Travel.Advance(240);
                    Assert.Null(game.World.Meetings.Offer);
                    Assert.False(game.World.IsWagonInSight());
                    lastSlotNumber = game.Saves.Newest?.Number ?? 0;
                    Assert.True(game.Saves.SaveManual(ChaosSaves.ByHand, "before contact"));
                    Assert.True(game.Saves.Newest!.Number > lastSlotNumber, "Before-contact save must create a new slot number.");
                    lastSlotNumber = game.Saves.Newest.Number;
                });
                game = ReloadFromStore(host, game, store, loadsIn: 2);

                // Short chunks until contact offer opens.
                host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    for (int i = 0; i < 40 && w.Meetings.Offer is null; i++)
                        w.Travel.Advance(60);
                });
            }
            else
            {
                // Single long advance straight to contact offer.
                host.Call(_ => game.World.Travel.Advance(2500));
            }

            (double contactClock, double contactMetres, ActorId driverId, ActorId escortId) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.NotNull(w.Meetings.Offer);
                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                Assert.True(w.IsWagonInSight());

                // Doing nothing at the offer holds time completely still!
                double c0 = w.Clock.Now;
                double m0 = w.Travel.Metres!.Value;
                StepFrames(game, ref tick, 15);
                Assert.Equal(c0, w.Clock.Now, 3);
                Assert.Equal(m0, w.Travel.Metres!.Value, 3);

                return (w.Clock.Now, w.Travel.Metres!.Value, w.Convoy.Way!.People[0], w.Convoy.Way!.People[1]);
            });

            if (chunkedWithSaves)
            {
                // Real save at the open offer + verify slot incremented + reload from store!
                host.Call(_ =>
                {
                    Assert.True(game.Saves.SaveManual(ChaosSaves.ByHand, "at meeting offer"));
                    Assert.True(game.Saves.Newest!.Number > lastSlotNumber, "Offer save must create a new slot number.");
                    lastSlotNumber = game.Saves.Newest.Number;
                });
                game = ReloadFromStore(host, game, store, loadsIn: 2);

                host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    Assert.True(w.Travel.IsActive);
                    Assert.NotNull(w.Meetings.Offer);
                    Assert.Equal(contactClock, w.Clock.Now, 0.001);
                    Assert.Equal(contactMetres, w.Travel.Metres!.Value, 0.01);

                    // Begin meeting landing: while HoldsLoading is true, real quit MUST preserve previous good slot!
                    Assert.True(game.OpenReliefMap());
                    PressKey(game, ref tick, KeyboardControl.Enter);
                    Assert.True(w.Meetings.IsLanding);
                    Assert.True(w.Travel.HoldsLoading);
                    Assert.Equal("ground that is loading", game.Saves.Autosave.NotNow);
                });

                // Exercise real quit while loading -> verify previous good slot is untouched; AND exercise snapshot restore mid-load!
                string midLoadSnapshotJson = host.Call(_ =>
                {
                    string snap = game.World.SaveJson();
                    game.Shutdown();
                    Assert.Equal(lastSlotNumber, game.Saves.Newest!.Number);
                    return snap;
                });
                host.Call(_ => game.Dispose());
                game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(midLoadSnapshotJson), saveStore: store, loadsIn: 2));
                host.Call(_ =>
                {
                    Assert.True(game.World.Travel.IsSteppingDown);
                    Assert.True(game.World.Travel.HoldsLoading);
                    Assert.NotNull(game.World.Meetings.Offer);
                });
            }
            else
            {
                host.Call(_ =>
                {
                    Assert.True(game.OpenReliefMap());
                    PressKey(game, ref tick, KeyboardControl.Enter);
                    Assert.True(game.World.Meetings.IsLanding);
                    Assert.True(game.World.Travel.HoldsLoading);
                });
            }

            // Finish stepping down onto the live 12.5 cm grain road: world clock held at exact contact moment!
            TestCrossings.WaitForCrossing(host, game, onHeldTick: () =>
                Assert.Equal(contactClock, game.World.Clock.Now, 0.001));

            // 2. Live encounter: verify wagon (14 sacks) + crew came into play, take 6 sacks!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Assert.False(game.IsReliefMapOpen);
                Assert.Equal(contactClock, w.Clock.Now, 0.001);
                Assert.True(w.Convoy.Way is { InPlay: true });
                Assert.Equal(14ul, w.Convoy.OnWagon);
                Assert.Equal(driverId, w.Convoy.Way!.People[0]);
                Assert.Equal(escortId, w.Convoy.Way!.People[1]);

                Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
                Vector3 ahead = Facing.Forward(wagon.Placed.Turn);
                Vector3 beside = new(-ahead.Z, 0, ahead.X);
                game.Player.Place(wagon.Placed.At + beside * 1.5f, yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);

                for (int s = 0; s < 6; s++)
                    Assert.Null(w.UseThing(ChaosMap.GrainWagonId));

                Assert.Equal(6ul, w.PlayerGrain);
                Assert.Equal(8ul, w.Convoy.OnWagon);
                Assert.Contains("8 sacks", game.InspectKnowledge("player"));

                if (chunkedWithSaves)
                {
                    Assert.True(game.Saves.SaveManual(ChaosSaves.ByHand, "after taking 6 sacks"));
                    Assert.True(game.Saves.Newest!.Number > lastSlotNumber, "Post-theft save must create a new slot number.");
                    lastSlotNumber = game.Saves.Newest.Number;
                }
            });

            if (chunkedWithSaves)
                game = ReloadFromStore(host, game, store, loadsIn: 2);

            // 3. Break contact & escape on foot through the fields (past loaded cube radius so wagon returns to road off-screen).
            EscapeThroughFields(host, game);

            if (chunkedWithSaves)
            {
                host.Call(_ =>
                {
                    Assert.True(game.Saves.SaveManual(ChaosSaves.ByHand, "after escaping through fields"));
                    Assert.True(game.Saves.Newest!.Number > lastSlotNumber, "Post-escape save must create a new slot number.");
                    lastSlotNumber = game.Saves.Newest.Number;
                });
                game = ReloadFromStore(host, game, store, loadsIn: 2);
            }

            // 4. Let the SAME wagon finish its trip to Redgate while the player is elsewhere in the fields!
            return host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Convoy.Way!.InPlay, "Escaped player in the fields should leave the wagon rolling off-screen.");
                Assert.Equal(driverId, w.Convoy.Way!.People[0]);

                // Advance until just after unloading (receipt still in transit -> Bram still knows only 14 dispatched!).
                double oneWay = w.Convoy.OutboundTravelSeconds;
                double afterUnload = 12 * 3600 + oneWay + 45;
                if (chunkedWithSaves)
                {
                    while (w.Clock.Now < afterUnload)
                        w.Rest(Math.Min(120, afterUnload - w.Clock.Now));
                }
                else
                {
                    w.Rest(afterUnload - w.Clock.Now);
                }

                Assert.True(w.Convoy.Delivered);
                double deliveredAt = w.Convoy.ArrivedAt!.Value;
                ulong granaryAfterDelivery = w.Convoy.InGranary;
                int receiptCount = w.Reports.PendingReceipts.Count;
                Assert.Equal(8ul, granaryAfterDelivery);
                Assert.Equal(6ul, w.PlayerGrain);
                Assert.Equal(1, receiptCount);
                Assert.Equal(8ul, w.Reports.PendingReceipt!.Sacks);

                // Bram still knows only 14 dispatched until Maren's signed receipt arrives!
                string bramBeforeReceipt = w.Reports.SpeakAsFactor("bram", w.Clock.Now);
                Assert.Contains("14 sacks", bramBeforeReceipt);
                Assert.Contains("heard nothing from Redgate", bramBeforeReceipt);
                Assert.Empty(w.Reports.Orders);

                // Advance past receipt arrival, Bram's deadline, empty return, replacement dispatch, and evening rations (18:00).
                double eveningDone = 18 * 3600 + 120;
                if (chunkedWithSaves)
                {
                    while (w.Clock.Now < eveningDone)
                        w.Rest(Math.Min(600, eveningDone - w.Clock.Now));
                }
                else
                {
                    w.Rest(eveningDone - w.Clock.Now);
                }

                Assert.True(w.Reports.Orders.Count >= 1);
                BramOrder firstOrder = w.Reports.Orders[0];
                Assert.Equal(1, w.Grain.ReplacementsDispatched);
                Assert.Empty(w.Warned);

                return new RobberyOutcome(
                    ContactClock: contactClock,
                    ContactMetres: contactMetres,
                    DriverId: driverId,
                    EscortId: escortId,
                    DeliveredAt: deliveredAt,
                    GranaryAfterDelivery: granaryAfterDelivery,
                    PlayerPackGrain: w.PlayerGrain,
                    ReceiptCount: receiptCount,
                    FirstOrder: firstOrder,
                    NorthbankAfterReplacement: w.Grain.NorthbankStock,
                    GranaryAfterEvening: w.Convoy.InGranary);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    private static (int ShortageDays, ulong MissedSacks, string MarenLine, string BramLine, ulong PackGrain)
        RunThreeDayComparison(EngineTestHost host, ChaosGrainTuning tuning, ulong robSacks)
    {
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, grainTuning: tuning));
        try
        {
            if (robSacks > 0)
            {
                InterceptRobAndEscape(host, game, robSacks);
            }
            else
            {
                // Intact delivery: step out into the valley away from Redgate without disturbing the convoy.
                host.Call(_ =>
                {
                    game.Start();
                    ChaosWorld w = game.World;
                    Vector3 start = w.Layout.TravelGrainRoad.At(w.Layout.TravelGrainRoad.Length * 0.5).Feet;
                    Vector3 field = start + new Vector3(110f, 0f, 0f);
                    field.Y = (float)w.Land.StandHeightAt(field.X, field.Z);
                    game.Country.JumpToWorld(field.X, field.Z);
                    Vector3 local = game.Country.LocalFromWorld(field.X, field.Y, field.Z);
                    game.Player.Place(local, yawDegrees: 0, onFloor: true);
                    w.SyncCubeGroundAfterJump(game.Country, local, 0f);
                });
            }

            // Advance 3 days while away, then walk back onto the grain road and return to Redgate via map travel!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                w.Rest(3 * ChaosGrainEconomy.DaySeconds + 3600);

                // Step onto the mid-valley grain road and take map travel back to Redgate.
                Spot midRoad = w.Layout.TravelGrainRoad.At(w.Layout.TravelGrainRoad.Length * 0.5);
                game.Country.JumpToWorld(midRoad.Feet.X, midRoad.Feet.Z);
                Vector3 local = game.Country.LocalFromWorld(midRoad.Feet.X, midRoad.Feet.Y, midRoad.Feet.Z);
                game.Player.Place(local, yawDegrees: 0, onFloor: true);
                w.SyncCubeGroundAfterJump(game.Country, local, 0f);

                GrainRoadPreview toRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(toRedgate.CanSetOut, $"Expected legal return trip to Redgate: {toRedgate.Refusal}");
                Assert.Null(w.StartOrRerouteMapTravel(toRedgate));
            });

            TestCrossings.FinishSignpostTravel(host, game);

            // Speak to Maren in Redgate on Day 3!
            (int shortageDays, ulong missed, string marenLine, ulong packGrain) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Equal(ChaosMap.Redgate, w.PlayerSpot.Place);
                SpeakTo(game, w.People.Maren, "maren");
                string maren = w.LastNotice;
                Assert.Empty(w.Warned);
                return (w.Grain.ShortageDays, w.Grain.TotalShortageSacks, maren, w.PlayerGrain);
            });

            // Cross to Northbank and speak to Bram too!
            TestCrossings.CrossToNorthbank(host, game);
            string bramLine = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                SpeakTo(game, w.People.Bram, "bram");
                Assert.Equal(robSacks, w.PlayerGrain);
                Assert.Empty(w.Warned);
                return w.LastNotice;
            });

            return (shortageDays, missed, marenLine, bramLine, packGrain);
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    // Policy/accounting/dialogue comparison over the same real ChaosWorld, grain clock, wagon theft, and factor reports
    // without rebuilding three voxel rings and two signpost crossings for every tuning permutation (Cases 1–2 cover the full live loop).
    private static (int ShortageDays, ulong MissedSacks, string MarenLine, string BramLine, ulong PackGrain)
        RunThreeDayAccountingComparison(EngineTestHost host, ChaosGrainTuning tuning, ulong robSacks)
    {
        return host.Call(engine =>
        {
            ChaosLand land = LandTests.ReadOnlySeed(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
            using ChaosWorld w = new(engine, new(), grainTuning: tuning, land: land);
            w.Convoy.RegisterRedgateThings();
            using (var visit = w.Roster.Visit(w.Player))
            {
                HoldsThings pack = Contents.PackOf(visit.Actor)!;
                if (robSacks > 0)
                {
                    Assert.Equal(robSacks, w.Convoy.TakeFromWagon(w.Player, pack, robSacks));
                    Assert.Equal(robSacks, w.Goods.Count(pack.Container, ChaosGoods.Grain));
                    Assert.Equal(ChaosGoods.WagonLoad - robSacks, w.Convoy.OnWagon);
                }
            }

            w.Rest(3 * ChaosGrainEconomy.DaySeconds + 3600);
            string marenLine = w.Reports.SpeakAsStorekeeper("maren", w.Clock.Now, w.Grain.Status, w.Convoy.InGranary, w.Grain);
            string bramLine = w.Reports.SpeakAsFactor("bram", w.Clock.Now);
            ulong packGrain;
            using (var visit = w.Roster.Visit(w.Player))
                packGrain = w.Goods.Count(Contents.PackOf(visit.Actor)!.Container, ChaosGoods.Grain);
            Assert.Empty(w.Warned);
            return (w.Grain.ShortageDays, w.Grain.TotalShortageSacks, marenLine, bramLine, packGrain);
        });
    }

    private static void InterceptRobAndEscape(EngineTestHost host, ChaosProduct game, ulong sacksToTake)
    {
        host.Call(_ =>
        {
            game.Start();
            ChaosWorld w = game.World;
            GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
            Assert.Null(w.StartOrRerouteMapTravel(toNb));
            w.Travel.Advance(2500);
            Assert.NotNull(w.Meetings.Offer);
            Assert.Null(w.Meetings.Meet());
        });
        TestCrossings.WaitForCrossing(host, game);

        host.Call(_ =>
        {
            ChaosWorld w = game.World;
            Assert.True(w.Convoy.Way is { InPlay: true });
            Assert.Equal(14ul, w.Convoy.OnWagon);
            Assert.True(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            Vector3 ahead = Facing.Forward(wagon.Placed.Turn);
            Vector3 beside = new(-ahead.Z, 0, ahead.X);
            game.Player.Place(wagon.Placed.At + beside * 1.5f, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60f);

            for (ulong i = 0; i < sacksToTake; i++)
                Assert.Null(w.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(sacksToTake, w.PlayerGrain);
            Assert.Equal(14ul - sacksToTake, w.Convoy.OnWagon);
        });

        EscapeThroughFields(host, game);
    }

    /// <summary>
    /// Walks off the grain road across open valley fields perpendicular to the road until clear of the wagon's
    /// live carry circle so the wagon returns smoothly to off-screen road travel and continues on its own.
    /// </summary>
    private static void EscapeThroughFields(EngineTestHost host, ChaosProduct game)
    {
        host.Call(_ =>
        {
            ChaosWorld w = game.World;
            Vector3 start = w.PlayerValleyWorldFeet();
            Spot roadSpot = w.Layout.TravelGrainRoad.At(w.Layout.ProjectGrainRoad(start.X, start.Z, out Vector3 _, out double _, skipDestroyedBridges: false));
            Vector3 roadAhead = Facing.Forward(roadSpot.Yaw);
            Vector3 fieldDir = Vector3.Normalize(new Vector3(-roadAhead.Z, 0f, roadAhead.X));
            // Pick a dry side into the fields (~110 m off the grain road, well outside CubeCarryRadius).
            Vector3 escape = start + fieldDir * 110f;
            if (w.Land.ColumnAt(escape.X, escape.Z).IsUnderWater)
                escape = start - fieldDir * 110f;
            escape.Y = (float)w.Land.StandHeightAt(escape.X, escape.Z);

            // Walk a short burst off the road first so InTheWay clears on foot, then cross the fields to escape contact.
            float escapeYaw = Facing.Yaw(escape - start) * 180f / MathF.PI;
            game.Player.Place(game.Player.Feet, escapeYaw, onFloor: true);
            FpsInputFrame run = new(new Vector2(0, 1), true, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 60; i++)
            {
                game.Step(run, 1f / 60f);
                game.Country.Step(game.Player.Feet, playSeconds: 1f / 60f);
            }

            game.Country.JumpToWorld(escape.X, escape.Z);
            Vector3 local = game.Country.LocalFromWorld(escape.X, escape.Y, escape.Z);
            game.Player.Place(local, escapeYaw, onFloor: true);
            w.SyncCubeGroundAfterJump(game.Country, local, escapeYaw * MathF.PI / 180f);
        });
    }

    [Fact]
    public void Step_down_by_seed7_grain_crossing_2_draws_mid_ring_ground_at_60m_and_150m()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                GrainRoadPreview toCrossing = w.TravelRules.PlanGrainRoadTrip(targetQuery: "grain-crossing");
                Assert.True(toCrossing.CanSetOut, $"Expected route to Seed 7 grain crossing 2: {toCrossing.Refusal}");
                Assert.Null(w.StartOrRerouteMapTravel(toCrossing));
                // Stop on the low coastal bank just short of Seed 7's grain crossing 2 bridge, then step down.
                double bankApproach = Math.Max(0, toCrossing.ExpectedWorldSeconds - 25.0 * w.Clock.Pace);
                TestCrossings.AdvancePassingMeetings(w, bankApproach);
                Assert.Null(w.Travel.StepDown());
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Vector3 playerWorld = w.PlayerValleyWorldFeet();
                Assert.False(w.Land.ColumnAt(playerWorld.X, playerWorld.Z).IsUnderWater,
                    $"Step-down on the low coastal bank by Seed 7 grain crossing 2 must stand on dry ground (y={playerWorld.Y:F2}, sea={w.Land.SeaLevel:F2}).");
                Assert.True(game.Country.NearRing.DrawnGroundReadyAround(playerWorld.X, playerWorld.Z, ChaosGround.ArrivalCarryRadius),
                    "Near ring (24 m) must be visibly meshed on arrival at grain crossing 2.");
                Assert.True(game.Country.MidRing.ResidentChunks > 0,
                    "Mid ring (50 cm) must not be empty (0ch) on arrival at the low coastal bank by grain crossing 2.");
                AssertDrawnGroundRings(game.Country, playerWorld.X, playerWorld.Z, "Seed 7 grain crossing 2 step-down");
                Assert.Empty(w.Warned);
            });

            // Let all three rings settle so MidRing opens its 72 m inner hole around the player, then make a
            // short nearby step-down along the road to verify the active-inner-hole branch also completes cleanly
            // with drawn Near/Mid ground across 24 m, 60 m, and 150 m.
            TestCrossings.WaitForAllRingsSettled(host, game, "grain-crossing-2-settle");
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Vector3 here = w.PlayerValleyWorldFeet();
                Assert.True(game.Country.MidRing.IsInsideActiveInnerHole(here.X, here.Z),
                    "Expected MidRing's inner hole to open once NearRing settled at grain crossing 2.");
                GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(toNb.CanSetOut, $"Expected onward route from grain crossing 2: {toNb.Refusal}");
                Assert.Null(w.StartOrRerouteMapTravel(toNb));
                TestCrossings.AdvancePassingMeetings(w, 8.0 * w.Clock.Pace);
                Assert.Null(w.Travel.StepDown());
            });

            long nearbyStart = System.Diagnostics.Stopwatch.GetTimestamp();
            TestCrossings.WaitForCrossing(host, game);
            double nearbySeconds = System.Diagnostics.Stopwatch.GetElapsedTime(nearbyStart).TotalSeconds;
            Assert.True(nearbySeconds < 10.0,
                $"Nearby step-down with active MidRing inner hole must finish without hitting the 12 s visual timeout (took {nearbySeconds:F2} s).");

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Vector3 playerWorld = w.PlayerValleyWorldFeet();
                Assert.True(game.Country.NearRing.DrawnGroundReadyAround(playerWorld.X, playerWorld.Z, ChaosGround.ArrivalCarryRadius),
                    "Near ring (24 m) must stay meshed after a short nearby step-down.");
                AssertDrawnGroundRings(game.Country, playerWorld.X, playerWorld.Z, "Seed 7 nearby step-down after settle");
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    private static void AssertDrawnGroundRings(ChaosVoxelCountry country, double worldX, double worldZ, string label)
    {
        ulong nearRev = country.NearRing.ReadMeshRevision();
        ulong midRev = country.MidRing.ReadMeshRevision();
        foreach (double radius in new[] { 24.0, 60.0, 150.0 })
        {
            for (int dir = 0; dir < 8; dir++)
            {
                double angle = dir * (Math.PI / 4.0);
                double px = worldX + Math.Cos(angle) * radius;
                double pz = worldZ + Math.Sin(angle) * radius;
                Assert.True(country.HasDrawnGroundAt(px, pz),
                    $"{label}: expected drawn terrain at r={radius:0} m bearing={dir * 45} deg ({px:F1}, {pz:F1}).");
                bool nearOrMid = country.NearRing.HasDrawnGroundAt(px, pz, nearRev)
                    || country.MidRing.HasDrawnGroundAt(px, pz, midRev);
                Assert.True(nearOrMid,
                    $"{label}: expected Near or Mid (50 cm) drawn ground (not bare Far/sea) at r={radius:0} m bearing={dir * 45} deg ({px:F1}, {pz:F1}).");
            }
        }
    }

    private static ChaosProduct ReloadFromStore(EngineTestHost host, ChaosProduct current, InMemorySaveStore store, int loadsIn = 1)
    {
        host.Call(_ => current.Dispose());
        ChaosProduct reloaded = host.Call(engine =>
        {
            ChaosProduct next = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false, loadsIn: loadsIn);
            next.Start();
            return next;
        });
        return reloaded;
    }

    private static void SpeakTo(ChaosProduct game, ActorId who, string thingId)
    {
        ChaosWorld w = game.World;
        Vector3 feet = w.Roster.StandingOf(who).Feet;
        game.Player.Place(feet + new Vector3(0, 0, 1.3f), yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60f);
        Assert.Null(w.UseThing(thingId));
    }

    private static void PressKey(ChaosProduct game, ref ulong tick, KeyboardControl key)
    {
        ProductInputEvent[] events =
        [
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released },
        ];
        StepFrames(game, ref tick, 1, events);
    }

    private static void PressPad(ChaosProduct game, ref ulong tick, ControllerButton button)
    {
        ProductInputEvent[] events =
        [
            new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = InputEdge.Released },
        ];
        StepFrames(game, ref tick, 1, events);
    }

    private static void StepFrames(ChaosProduct game, ref ulong tick, int count, ReadOnlySpan<ProductInputEvent> firstFrameEvents = default)
    {
        for (int i = 0; i < count; i++)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
            game.Update(new ProductUpdate(facts, i == 0 ? firstFrameEvents : default));
        }
    }
}
