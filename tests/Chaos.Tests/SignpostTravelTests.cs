using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Chaos.Tests;

/// <summary>
/// Seed 7 proofs for C2a (#13139): real signpost road travel on <see cref="RoadTravel"/> along the grain road:
/// sound crossings both ways, broken middle deck (Bridge 2) stopping both player and wagon on their own dry banks,
/// repair/continue and turn-back recovery, wagon destruction rebuilding <see cref="Journeys"/> without losing the
/// player's trip, equivalence across steady/accelerated/saved/cold-landing runs at fixed <see cref="Clock.Pace"/>,
/// blocked-landing retry, abandoned-body isolation and living handover, road craters &amp; West Gate both ways,
/// and Watchhouse/developer-jump separation.
/// </summary>
public sealed class SignpostTravelTests
{
    private static readonly FpsInputFrame Still = TestCrossings.Still;

    [Fact]
    public void Seed_7_sound_crossing_control_both_ways_matches_derived_road_time_and_lands_grounded()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            double expectedSeconds = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Equal(ChaosVoxelCountry.DefaultSeed, w.Land.Seed);
                Assert.Equal(w.Layout.GrainRoad.Length, w.Layout.TravelGrainRoad.Length, 6);
                return w.Layout.SignpostTravelSecondsAt(w.Clock.Pace);
            });

            // 1. Redgate -> Northbank via northbank-post.
            double startToNb = host.Call(_ => game.Clock.Now);
            TestCrossings.CrossToNorthbank(host, game);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Equal(ChaosMap.Northbank, w.PlayerSpot.Place);
                Assert.Equal(startToNb + expectedSeconds, w.Clock.Now, 0.05);
                Assert.Equal(1, w.TravelRules.ArrivalsCount);
                Assert.Equal(1, w.TravelRules.SteppedDownCount);
                Assert.True(w.CubeGroundReady);
                for (int i = 0; i < 15; i++) game.Step(Still, 1f / 60f);
                Assert.True(game.Player.Grounded);
                Assert.Empty(w.Warned);
            });

            // 2. Northbank -> Redgate via redgate-post.
            double startToRg = host.Call(_ => game.Clock.Now);
            TestCrossings.CrossToRedgate(host, game);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Equal(ChaosMap.Redgate, w.PlayerSpot.Place);
                Assert.Equal(startToRg + expectedSeconds, w.Clock.Now, 0.05);
                Assert.Equal(2, w.TravelRules.ArrivalsCount);
                Assert.Equal(2, w.TravelRules.SteppedDownCount);
                for (int i = 0; i < 15; i++) game.Step(Still, 1f / 60f);
                Assert.True(game.Player.Grounded);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Seed_7_broken_middle_deck_stops_player_and_wagon_on_their_own_dry_banks_then_repair_continues_and_turn_back_returns()
    {
        // Branch A: depart at noon in opposite directions with the real 14-sack wagon, break Bridge 2 before either reaches it ->
        // both stop on their own dry banks, neither arrives, wagon holds 14 sacks and Granary has 0 -> repair and finish both!
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        int middleBridgeIndex = 0;
        try
        {
            middleBridgeIndex = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.Land.Bridges.Count >= 2, $"Expected Seed 7 to have at least 2 bridges, got {w.Land.Bridges.Count}.");
                ChaosBridgeCrossing middle = w.Land.Bridges.FirstOrDefault(b => b.Index == 2) ?? w.Land.Bridges[w.Land.Bridges.Count / 2];

                // Start at noon (12:00): real 14-sack wagon is heading Forward (Northbank -> Redgate).
                Assert.Equal(12 * 3600, w.Clock.Now, 0.01);
                Assert.Equal(ChaosGoods.WagonLoad, w.Convoy.OnWagon);
                Assert.Equal(0ul, w.Convoy.InGranary);

                // Player departs Redgate via northbank-post (Backward: Redgate -> Northbank).
                Vector3 postFeet = w.Roster.InScene(ChaosMap.Redgate, w.Layout.NorthbankPost.At.Feet + Facing.Forward(w.Layout.NorthbankPost.At.Yaw) * 1.2f);
                game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);
                Assert.Null(w.UseThing(w.Layout.NorthbankPost.Id));
                Assert.True(w.Travel.IsActive);
                Assert.Equal(RoadDirection.Backward, w.Travel.Course!.Value.Direction);

                // Break the middle deck before either traveller reaches it; departure did not leak the break in advance.
                w.Travel.Advance(5);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                Assert.DoesNotContain("broken", w.LastNotice, StringComparison.OrdinalIgnoreCase);
                w.DestroyBridge(middle.Index);

                // Advance well past normal crossing time (no alternative allowed on this trip).
                double expectedOneWay = w.Layout.SignpostTravelSecondsAt(w.Clock.Pace);
                w.Travel.Advance(expectedOneWay + 200);

                // Player MUST stop on Redgate's dry approach before Bridge 2 (never cross the gap).
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.False(w.Travel.HasArrived);
                Assert.Equal(new Held(Halt.Gate, ChaosValleyLayout.BridgeSouthGateName(middle.Index)), w.Travel.Held);
                double playerMetres = w.Travel.Metres!.Value;
                Assert.True(playerMetres > middle.EndAlongRoad, $"Player must stop on Redgate side (> {middle.EndAlongRoad:F1} m), got {playerMetres:F1} m.");
                Vector3 playerWorld = w.PlayerValleyWorldFeet();
                ChaosColumn playerCol = w.Land.ColumnAt(playerWorld.X, playerWorld.Z);
                Assert.True(playerCol.IsDryLand, $"Player must stand on dry approach, got {playerCol.WaterKind}.");
                Assert.False(playerCol.IsOnBridge, "Player must stand on dry approach, not on bridge span.");

                // Wait in place briefly so the wagon definitely reaches its own side too.
                w.Travel.Wait(expectedOneWay);
                w.Travel.Advance(expectedOneWay);

                // Wagon MUST stop on Northbank's dry approach before Bridge 2, still holding all 14 sacks; Granary received 0.
                Assert.False(w.Convoy.Delivered);
                Assert.Equal(ChaosGoods.WagonLoad, w.Convoy.OnWagon);
                Assert.Equal(0ul, w.Convoy.InGranary);
                Assert.NotNull(w.Convoy.Way);
                Assert.Equal(new Held(Halt.Gate, ChaosValleyLayout.BridgeGateName(middle.Index)), w.Convoy.Way!.Held);
                double wagonAlong = w.Convoy.Way.At(w.Clock.Now);
                Assert.True(wagonAlong < middle.StartAlongRoad, $"Wagon must stop on Northbank side (< {middle.StartAlongRoad:F1} m), got {wagonAlong:F1} m.");
                Spot wagonSpot = w.Convoy.Way.SpotAt(wagonAlong);
                ChaosColumn wagonCol = w.Land.ColumnAt(wagonSpot.Feet.X, wagonSpot.Feet.Z);
                Assert.True(wagonCol.IsDryLand, $"Wagon must stand on dry approach, got {wagonCol.WaterKind}.");
                Assert.False(wagonCol.IsOnBridge, "Wagon must stand on dry approach, not on bridge span.");

                // Repair the middle deck: both holds clear, player resumes and arrives at Northbank, wagon delivers 14 sacks to Granary!
                w.RestoreBridge(middle.Index);
                Assert.Null(w.Travel.Held);
                Assert.Null(w.Convoy.Way.Held);
                Assert.True(w.Travel.Resume());
                w.Travel.Advance(expectedOneWay + 200);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(0d, w.Travel.Metres!.Value, 6);
                if (!w.Convoy.Delivered)
                {
                    w.Travel.Wait(expectedOneWay + 120);
                    w.Travel.Advance(expectedOneWay + 120);
                }
                Assert.True(w.Convoy.Delivered);
                Assert.Equal(ChaosGoods.WagonLoad, w.Convoy.InGranary);

                Assert.Null(w.Travel.StepDown());
                return middle.Index;
            });

            TestCrossings.WaitForCrossing(host, game);
            host.Call(_ =>
            {
                Assert.False(game.World.Travel.IsActive);
                Assert.Equal(ChaosMap.Northbank, game.World.PlayerSpot.Place);
                Assert.Equal(ChaosGoods.WagonLoad, game.World.Convoy.InGranary);
                Assert.Empty(game.World.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }

        // Branch B: turn back from the broken middle bridge back to Redgate.
        ChaosProduct turnBackGame = host.Call(engine => new ChaosProduct(engine, loadsIn: 1));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld w = turnBackGame.World;
                w.DestroyBridge(middleBridgeIndex);
                Assert.Null(w.StartSignpostTravel(toNorthbank: true));
                double oneWay = w.Layout.SignpostTravelSecondsAt(w.Clock.Pace);
                w.Travel.Advance(oneWay + 200);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.Equal(ChaosValleyLayout.BridgeSouthGateName(middleBridgeIndex), w.Travel.Held?.By);

                // Turn back toward Redgate without repairing the bridge.
                w.Travel.Reverse(resume: true);
                Assert.Equal(RoadDirection.Forward, w.Travel.Course!.Value.Direction);
                w.Travel.Advance(oneWay + 200);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(w.Layout.TravelGrainRoad.Length, w.Travel.Metres!.Value, 6);

                // Wagon is still blocked on Northbank's bank with 14 sacks and 0 delivered.
                Assert.False(w.Convoy.Delivered);
                Assert.Equal(ChaosGoods.WagonLoad, w.Convoy.OnWagon);
                Assert.Equal(0ul, w.Convoy.InGranary);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, turnBackGame);
            host.Call(_ =>
            {
                Assert.False(turnBackGame.World.Travel.IsActive);
                Assert.Equal(ChaosMap.Redgate, turnBackGame.World.PlayerSpot.Place);
                Assert.Equal(0ul, turnBackGame.World.Convoy.InGranary);
                Assert.Empty(turnBackGame.World.Warned);
            });
        }
        finally
        {
            host.Call(_ => turnBackGame.Dispose());
        }
    }

    [Fact]
    public void Breaking_bridge_under_wagon_rebuilds_journeys_without_losing_player_trip()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 1));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                ChaosBridgeCrossing bridge1 = w.Land.Bridges[0];
                Assert.Null(w.StartSignpostTravel(toNorthbank: true));

                // Advance until the wagon is directly between the two banks of Bridge 1 while the player is independently en route.
                double midTime = bridge1.DistanceAlongRoad / (ChaosConvoy.Speed / w.Clock.Pace);
                w.Travel.Advance(midTime);
                Assert.True(w.Travel.IsActive);
                Assert.NotNull(w.Convoy.Way);
                double wagonAlong = w.Convoy.Way!.At(w.Clock.Now);
                Assert.InRange(wagonAlong, bridge1.StartAlongRoad, bridge1.EndAlongRoad);
                double playerMetresBefore = w.Travel.Metres!.Value;
                RoadDirection dirBefore = w.Travel.Course!.Value.Direction;
                Journeys journeysBefore = w.Convoy.Journeys;

                // Collapse Bridge 1 underneath the wagon: HandleBridgeBroken ends the journey in place via Journeys.End
                // so RoadRanges and RoadMeetings keep observing the same Journeys instance with no ghost offer!
                w.DestroyBridge(bridge1.Index);
                Assert.Same(journeysBefore, w.Convoy.Journeys);
                Assert.Null(w.Convoy.Way);
                Assert.Equal(0ul, w.Convoy.OnWagon);
                Assert.Null(w.Meetings.Offer);

                // Player's independent trip record survives completely intact!
                Assert.True(w.Travel.IsActive);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                Assert.Equal(dirBefore, w.Travel.Course!.Value.Direction);
                Assert.Equal(playerMetresBefore, w.Travel.Metres!.Value, 6);

                // Player can turn back cleanly to Redgate and step down with zero ghost meeting offers.
                w.Travel.Reverse(resume: true);
                w.Travel.Advance(w.Layout.SignpostTravelSecondsAt(w.Clock.Pace) + 200);
                Assert.Null(w.Meetings.Offer);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);
            host.Call(_ =>
            {
                Assert.False(game.World.Travel.IsActive);
                Assert.Equal(ChaosMap.Redgate, game.World.PlayerSpot.Place);
                Assert.Empty(game.World.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Steady_accelerated_and_saved_reloaded_runs_agree_on_clock_position_cargo_and_single_arrival_including_cold_landing()
    {
        const double pace = 30;
        string baseline = RunMode("steady", pace);
        Assert.Equal(baseline, RunMode("pieces", pace));
        Assert.Equal(baseline, RunMode("playback-16", pace));
        Assert.Equal(baseline, RunMode("saved-cold", pace));

        static string RunMode(string mode, double pace)
        {
            using EngineTestHost host = EngineTestHost.Create();
            // Schedule Redgate's West Gate to shut shortly after departure from Redgate and reopen 60 play-seconds later
            // so every mode exercises moving, blocking at a gate, waiting, resuming, arriving, and cold landing.
            double gateShutAt = 12 * 3600 + 10 * pace;
            double gateOpenAt = 12 * 3600 + 70 * pace;
            GateTimes gate = new(Shut: false, Shuts: gateShutAt, Opens: gateOpenAt);

            ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: mode == "saved-cold" ? 3 : 1, pace: pace, gateTimes: gate));
            try
            {
                bool savedMotion = false, savedBlocked = false, savedWaiting = false;
                double arrivedClock = 0;

                host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    Assert.Null(w.StartSignpostTravel(toNorthbank: true));
                    if (mode == "playback-16") w.Travel.Playback = 16;
                });

                int guard = 0;
                while (true)
                {
                    Assert.True(++guard < 60_000, $"Did not finish travel in mode {mode}.");
                    bool done = host.Call(_ => game.World.Travel.Phase == TravelPhase.Arrived);
                    if (done) break;

                    bool needReload = false;
                    host.Call(_ =>
                    {
                        ChaosWorld w = game.World;
                        if (w.Travel.Phase == TravelPhase.Blocked)
                        {
                            if (mode == "saved-cold" && !savedBlocked)
                            {
                                savedBlocked = true;
                                needReload = true;
                                return;
                            }
                            Assert.Equal(ChaosMap.WestGateInsideId, w.Travel.Held?.By);
                            double waitFor = Math.Max(1, gateOpenAt - w.Clock.Now);
                            w.Travel.Wait(waitFor);
                            if (mode == "saved-cold" && !savedWaiting)
                            {
                                savedWaiting = true;
                                w.Travel.Advance(waitFor * 0.5);
                                needReload = true;
                                return;
                            }
                        }
                        else if (w.Travel.Phase == TravelPhase.Paused)
                        {
                            Assert.True(w.Travel.Resume());
                        }

                        switch (mode)
                        {
                            case "steady":
                                w.Travel.Advance(1_000_000);
                                break;
                            case "pieces":
                                w.Travel.Advance(25 * pace);
                                break;
                            case "playback-16":
                                w.Travel.Step(0.25);
                                break;
                            case "saved-cold":
                                w.Travel.Advance(40 * pace);
                                if (!savedMotion && w.Travel.Phase == TravelPhase.Moving && w.Clock.Now >= gateOpenAt + 40 * pace)
                                {
                                    savedMotion = true;
                                    needReload = true;
                                }
                                break;
                        }
                    });

                    if (needReload)
                    {
                        string json = host.Call(_ => game.World.SaveJson());
                        host.Call(_ => game.Dispose());
                        game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(json), loadsIn: 3, pace: pace));
                        host.Call(_ =>
                        {
                            Assert.True(game.World.Travel.IsActive);
                            Assert.Single(game.World.Roster.Here);
                            Assert.False(game.World.Convoy.Way?.InPlay == true);
                        });
                    }
                }

                // Request cold landing and (in saved-cold mode) reload mid-landing before colliders finish loading!
                arrivedClock = host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    Assert.Equal(pace, w.Clock.Pace);
                    Assert.Equal(1, w.TravelRules.ArrivalsCount);
                    double at = w.Clock.Now;
                    Assert.Null(w.Travel.StepDown());
                    Assert.True(w.Travel.IsSteppingDown);
                    Assert.True(w.Travel.HoldsLoading);
                    Assert.Equal(Passing.Held, w.Travel.Advance(10 * pace).Outcome);
                    return at;
                });

                if (mode == "saved-cold")
                {
                    // Take one loading tick, then save & reload mid-landing!
                    host.Call(_ => game.Step(Still, 1f / 60f));
                    string midLandingJson = host.Call(_ => game.World.SaveJson());
                    host.Call(_ => game.Dispose());
                    game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(midLandingJson), loadsIn: 3, pace: pace));
                    host.Call(_ =>
                    {
                        Assert.True(game.World.Travel.IsActive);
                        Assert.True(game.World.Travel.IsSteppingDown);
                        Assert.True(game.World.Travel.HoldsLoading);
                        Assert.Equal(arrivedClock, game.World.Clock.Now, 0.001);
                    });
                }

                TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(arrivedClock, game.World.Clock.Now, 0.001));

                return host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    Assert.False(w.Travel.IsActive);
                    Assert.Equal(pace, w.Clock.Pace);
                    Assert.Equal(arrivedClock, w.Clock.Now, 0.001);
                    Assert.Equal(ChaosMap.Northbank, w.PlayerSpot.Place);
                    Assert.Equal(1, w.TravelRules.SteppedDownCount);
                    Vector3 landed = w.PlayerValleyWorldFeet();
                    Assert.Empty(w.Warned);
                    return string.Create(CultureInfo.InvariantCulture,
                        $"{Math.Round(w.Clock.Now, 3):R}|{Math.Round(landed.X, 1):R},{Math.Round(landed.Z, 1):R}|{w.Convoy.InGranary}|{w.Convoy.OnWagon}|{w.PlayerGrain}");
                });
            }
            finally
            {
                host.Call(_ => game.Dispose());
            }
        }
    }

    [Fact]
    public void Blocked_landing_for_lack_of_room_preserves_trip_and_retries_without_charging_time_or_repeating_arrival()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 2));
        try
        {
            // Travel midway along the road (40 s from Redgate), then block the entire 4 m ClearSpots ring with a solid collider.
            (double stoppedClock, Spot targetSpot) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Null(w.StartSignpostTravel(toNorthbank: true));
                w.Travel.Advance(40);
                w.Travel.Halt("scouting");
                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                return (w.Clock.Now, w.Travel.Where());
            });

            // Place a 12 m × 1.4 m × 12 m solid stone rockslide right across the step-down spot in the shared spatial session.
            // Because it is wider than ClearSpots.Within (4 m) and 1.4 m tall (above StepUp = 0.45 m and cutting through
            // Person.Height = 1.75 m), Walk.Fits rejects every candidate spot in the search ring.
            IDisposable barrier = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Vector3 valley = w.Atlas.In(ChaosMap.Valley, targetSpot).Feet;
                w.PrepareOrigin(targetSpot, countAsRebase: false);
                (long ox, long oz) = w.CurrentOrigin;
                Vector3 localCenter = new(valley.X - ox, valley.Y + 0.7f, valley.Z - oz);
                IDisposable block = w.Boxes.Add([new Box(localCenter, new Vector3(12, 1.4f, 12), ChaosMap.Stone)]);
                Assert.Null(w.Travel.StepDown());
                Assert.True(w.Travel.IsSteppingDown);
                Assert.True(w.Travel.HoldsLoading);
                return block;
            });

            // Wait for the landing attempt to finish loading and report NoRoom.
            TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(stoppedClock, game.World.Clock.Now, 0.001));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.Travel.IsActive, "Failed landing must keep the player on the trip record.");
                Assert.False(w.Travel.IsSteppingDown);
                Assert.Equal(TripOutcome.NoRoom, w.Travel.LastLanding?.How);
                Assert.Equal(stoppedClock, w.Clock.Now, 0.001);
                Assert.Equal(targetSpot, w.Travel.Where());
                barrier.Dispose();
            });

            // Save & reload into the clear world: LastLanding = NoRoom and exact spot/facing/clock survive!
            string savedJson = host.Call(_ => game.World.SaveJson());
            host.Call(_ => game.Dispose());
            game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(savedJson), loadsIn: 2));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.Travel.IsActive);
                Assert.Equal(TripOutcome.NoRoom, w.Travel.LastLanding?.How);
                Assert.Equal(stoppedClock, w.Clock.Now, 0.001);
                Assert.Equal(targetSpot, w.Travel.Where());
                Assert.Single(w.Roster.Here);

                // Retry StepDown now that the barrier is gone!
                Assert.Null(w.Travel.StepDown());
            });

            TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(stoppedClock, game.World.Clock.Now, 0.001));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Assert.Equal(stoppedClock, w.Clock.Now, 0.001);
                Assert.Equal(1, w.TravelRules.SteppedDownCount);
                Vector3 landed = w.PlayerValleyWorldFeet();
                Vector3 expected = w.Atlas.In(ChaosMap.Valley, targetSpot).Feet;
                Assert.True(Vector2.Distance(new(landed.X, landed.Z), new(expected.X, expected.Z)) < 1.5f,
                    $"Expected landing near ({expected.X:F1},{expected.Z:F1}), got ({landed.X:F1},{landed.Z:F1}).");
                Assert.Equal(targetSpot.Yaw, w.PlayerSpot.Yaw, 0.05f);
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Abandoned_body_is_silent_for_wagon_zones_and_inspector_while_travel_where_is_authoritative()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine));
        string? reloadJson = null;
        try
        {
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                // Jump to Northbank at 12:00 right beside the opening wagon, steal 6 sacks, lay a Scorch zone at the signpost, and give Bleeding.
                game.JumpToSite(w.Land.Northbank);
                game.Step(Still, 1f / 60f);
                Assert.True(w.Convoy.Way!.InPlay);
                Assert.Equal(6ul, w.Convoy.TakeFromWagon(w.Player, 6));
                Assert.Equal(6ul, w.PlayerGrain);
                Assert.Equal(8ul, w.Convoy.OnWagon);

                Spot post = w.Layout.RedgatePost.At;
                w.Zones.Lay(w.Living.Scorch, post.Place, post.Feet, 120);
                w.Bodies.Give(w.Player, w.Living.Bleeding, 0.25, lasts: 4);

                // Start paused at the Redgate end (Backward) leaving the abandoned body in Northbank right beside the wagon!
                w.Convoy.Journeys.BackToTheRoad();
                w.Travel.SetOut(w.Layout.TravelGrainRoad, RoadDirection.Backward, ChaosValleyLayout.SignpostWalkSpeed / w.Clock.Pace, paused: true);
                Assert.False(w.Convoy.Way.InPlay);
                Assert.Single(w.Roster.Here);
                Assert.Equal(w.Player, Assert.Single(w.Roster.Here));
                Assert.False(w.Things.TryGet(ChaosMap.GrainWagonId, out Usable _));

                // Wait at Redgate end while the wagon rolls straight past the abandoned body in Northbank!
                w.Travel.Wait(20);
                for (int i = 0; i < 20; i++)
                {
                    w.Travel.Advance(1);
                    Assert.False(w.Convoy.Way!.InPlay, $"Wagon came into play at t={w.Clock.Now} beside the abandoned body.");
                    Assert.Single(w.Roster.Here);
                    Assert.False(w.IsWagonInSight(), $"Wagon was sighted at t={w.Clock.Now} while passing the abandoned body.");
                    if (i == 3) reloadJson = w.SaveJson();
                }

                // Scorch was spared on departure (ChaosLiving.Spares), while Bleeding dealt exactly 4 * 0.25 = 1 damage (20 -> 19).
                Assert.Equal(19.0, w.PlayerHealth, 3);

                // Inspector, PlayerSpot, and MapBook all read Travel.Where(), never the abandoned Northbank body.
                Spot expected = w.Atlas.Innermost(w.Travel.Where());
                Assert.Equal(expected, w.PlayerSpot);
                Vector3 mapWhere = w.ValleyMapBook.Here.Feet;
                Assert.Equal(w.Atlas.In(ChaosMap.Valley, expected).Feet, mapWhere);
                JsonObject inspected = w.Inspector.Data(w.Player);
                Assert.Equal(expected.Place, (string?)inspected["place"]);
                JsonArray inPlace = inspected["inPlace"]!.AsArray();
                Assert.Equal(expected.Feet.X, (float)inPlace[0]!, 2);
                Assert.Equal(expected.Feet.Z, (float)inPlace[2]!, 2);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }

        // Reload mid-wait when the wagon was right beside the abandoned body in Northbank: still silent!
        Assert.NotNull(reloadJson);
        ChaosProduct reloaded = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(reloadJson!)));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld w = reloaded.World;
                Assert.True(w.Travel.IsActive);
                Assert.False(w.Convoy.Way!.InPlay);
                Assert.Single(w.Roster.Here);
                Assert.Equal(w.Player, Assert.Single(w.Roster.Here));
                Assert.False(w.IsWagonInSight());
                Assert.Equal(6ul, w.PlayerGrain);

                // At 400 m out (beyond 240 m sightline), the wagon must NOT leak early through IsWagonInSight while travelling.
                double beyondSightTime = (w.Layout.GrainRoad.Length - 400.0) / (ChaosConvoy.Speed / w.Clock.Pace);
                double beyondRemaining = Math.Max(1, 12 * 3600 + beyondSightTime - w.Clock.Now);
                w.Travel.Wait(beyondRemaining);
                w.Travel.Advance(beyondRemaining);
                Assert.False(w.IsWagonInSight(), "Travelling HUD must not leak live wagon position beyond sight range.");
                Assert.Null(w.Meetings.Offer);

                // At 12 m out (inside clear sightline, before physical 6 m contact), RoadSightings sees the wagon
                // without offering physical contact or stopping travel.
                double farApproachTime = (w.Layout.GrainRoad.Length - 12.0) / (ChaosConvoy.Speed / w.Clock.Pace);
                double farRemaining = Math.Max(1, 12 * 3600 + farApproachTime - w.Clock.Now);
                w.Travel.Wait(farRemaining);
                w.Travel.Advance(farRemaining);
                Assert.True(w.IsWagonInSight(), "Clear sightline at 12 m should spot the approaching wagon via RoadSightings.");
                Assert.Null(w.Meetings.Offer);

                // Wait until the wagon actually reaches contact range (6 m) at Travel.Where():
                // RoadMeetings offers contact so IsWagonInSight becomes true, while InPlay stays false until step-down!
                double contactTime = (w.Layout.GrainRoad.Length - 2.0) / (ChaosConvoy.Speed / w.Clock.Pace);
                double contactRemaining = Math.Max(1, 12 * 3600 + contactTime - w.Clock.Now);
                w.Travel.Wait(contactRemaining);
                w.Travel.Advance(contactRemaining);
                Assert.NotNull(w.Meetings.Offer);
                Assert.True(w.IsWagonInSight(), "Contact offer should mark the wagon in sight at Travel.Where().");
                Assert.False(w.Convoy.Way!.InPlay, "Wagon must stay off live ground until step-down.");
                Assert.Single(w.Roster.Here);
            });
        }
        finally
        {
            host.Call(_ => reloaded.Dispose());
        }
    }

    [Fact]
    public void Road_craters_and_west_gate_stop_travel_both_ways_and_discover_on_approach()
    {
        using EngineTestHost host = EngineTestHost.Create();
        // 1. West Gate opening/shutting at exact due moment (both directions).
        host.Call(engine =>
        {
            using ChaosProduct shutAtDue = new(engine);
            ChaosWorld w = shutAtDue.World;
            w.Convoy.SetGate(shut: true);
            Assert.Null(w.StartSignpostTravel(toNorthbank: true));
            w.Travel.Advance(200);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
            Assert.Equal(ChaosMap.WestGateInsideId, w.Travel.Held?.By);

            // Open the gate -> hold clears, Resume passes cleanly.
            w.Convoy.SetGate(shut: false);
            Assert.Null(w.Travel.Held);
            Assert.True(w.Travel.Resume());
            TestCrossings.AdvancePassingMeetings(w, w.Layout.SignpostTravelSecondsAt(w.Clock.Pace) + 60);
            Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
            Assert.Equal(0d, w.Travel.Metres!.Value, 6);

            // Reverse back toward Redgate with gate shut -> stops outside Redgate's West Gate!
            w.Convoy.SetGate(shut: true);
            w.Travel.Reverse(resume: true);
            TestCrossings.AdvancePassingMeetings(w, w.Layout.SignpostTravelSecondsAt(w.Clock.Pace) + 60);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
            Assert.Equal(ChaosMap.WestGateOutsideId, w.Travel.Held?.By);
        });

        // 2. Blasted road crater discovered on approach both ways (no sneaking through on Resume, clean Reverse away).
        host.Call(engine =>
        {
            using ChaosProduct craterGame = new(engine);
            ChaosWorld w = craterGame.World;
            double targetMetres = Math.Clamp(w.Layout.TravelGrainRoad.Length * 0.35, 60, w.Layout.TravelGrainRoad.Length - 60);
            // Keep target clear of bridges.
            foreach (ChaosBridgeCrossing b in w.Land.Bridges)
                if (targetMetres >= b.StartAlongRoad - 12 && targetMetres <= b.EndAlongRoad + 12)
                    targetMetres = b.EndAlongRoad + 25;

            Spot craterSpot = w.Layout.TravelGrainRoad.At(targetMetres);
            // Blast a 2.5 m crater directly into the 12.5 cm road surface.
            Vector3 localCrater = craterGame.Country.LocalFromWorld(craterSpot.Feet.X, craterSpot.Feet.Y, craterSpot.Feet.Z);
            craterGame.Country.BlastAt(localCrater, radiusMetres: 2.5f, power: 5f, out _);
            Assert.True(w.Land.IsRoadCratered(craterSpot.Feet.X, craterSpot.Feet.Z, craterSpot.Feet.Y));

            // Approach Backward (from Redgate): stops on the Redgate side of the crater!
            Assert.Null(w.StartSignpostTravel(toNorthbank: true));
            TestCrossings.AdvancePassingMeetings(w, w.Layout.SignpostTravelSecondsAt(w.Clock.Pace));
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            Assert.Equal("crater", w.Travel.Pending?.By);
            double backStop = w.Travel.Metres!.Value;
            Assert.InRange(backStop, targetMetres - 1.0, targetMetres + 5.0);

            // Resuming without repairing stays stopped at the crater edge.
            Assert.True(w.Travel.Resume());
            TravelStep retry = w.Travel.Advance(60);
            Assert.Equal(Passing.Stopped, retry.Outcome);
            Assert.Equal(backStop, w.Travel.Metres!.Value, 3);

            // Reversing heads cleanly back to Redgate without snagging on the crater behind us!
            w.Travel.Reverse(resume: true);
            TestCrossings.AdvancePassingMeetings(w, w.Layout.SignpostTravelSecondsAt(w.Clock.Pace));
            Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
            Assert.Equal(w.Layout.TravelGrainRoad.Length, w.Travel.Metres!.Value, 6);
        });

        // 3. Forward approach to the same road crater stops on the Northbank side and reverses cleanly back to Northbank.
        host.Call(engine =>
        {
            using ChaosProduct craterGame = new(engine);
            ChaosWorld w = craterGame.World;
            double targetMetres = Math.Clamp(w.Layout.TravelGrainRoad.Length * 0.35, 60, w.Layout.TravelGrainRoad.Length - 60);
            foreach (ChaosBridgeCrossing b in w.Land.Bridges)
                if (targetMetres >= b.StartAlongRoad - 12 && targetMetres <= b.EndAlongRoad + 12)
                    targetMetres = b.EndAlongRoad + 25;

            Spot craterSpot = w.Layout.TravelGrainRoad.At(targetMetres);
            Vector3 localCrater = craterGame.Country.LocalFromWorld(craterSpot.Feet.X, craterSpot.Feet.Y, craterSpot.Feet.Z);
            craterGame.Country.BlastAt(localCrater, radiusMetres: 2.5f, power: 5f, out _);
            Assert.True(w.Land.IsRoadCratered(craterSpot.Feet.X, craterSpot.Feet.Z, craterSpot.Feet.Y));

            Assert.Null(w.StartSignpostTravel(toNorthbank: false));
            TestCrossings.AdvancePassingMeetings(w, w.Layout.SignpostTravelSecondsAt(w.Clock.Pace));
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            Assert.Equal("crater", w.Travel.Pending?.By);
            double fwdStop = w.Travel.Metres!.Value;
            Assert.InRange(fwdStop, targetMetres - 5.0, targetMetres + 1.0);

            Assert.True(w.Travel.Resume());
            TravelStep retry = w.Travel.Advance(60);
            Assert.Equal(Passing.Stopped, retry.Outcome);
            Assert.Equal(fwdStop, w.Travel.Metres!.Value, 3);

            w.Travel.Reverse(resume: true);
            w.Travel.Advance(w.Layout.SignpostTravelSecondsAt(w.Clock.Pace));
            Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
            Assert.Equal(0d, w.Travel.Metres!.Value, 6);
        });
    }

    [Fact]
    public void Watchhouse_door_and_developer_jumps_stay_separate_from_road_travel()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine));
        try
        {
            // Watchhouse door uses Crossings directly (Travel.IsActive stays false, no road travel time charged).
            double beforeDoor = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                double now = w.Clock.Now;
                Vector3 doorFront = w.Roster.InScene(ChaosMap.Redgate, w.Layout.WatchhouseDoor.At.Feet + Facing.Forward(w.Layout.WatchhouseDoor.At.Yaw) * 1.2f);
                game.Player.Place(doorFront, yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);
                Assert.Null(w.UseThing(w.Layout.WatchhouseDoor.Id));
                Assert.False(w.Travel.IsActive);
                return now;
            });
            TestCrossings.WaitForCrossing(host, game);
            host.Call(_ =>
            {
                Assert.False(game.World.Travel.IsActive);
                Assert.Equal(ChaosMap.Watchhouse, game.World.PlayerSpot.Place);
                Assert.True(game.Clock.Now - beforeDoor < 2.0);

                // Exit Watchhouse back to Redgate.
                Vector3 exitFront = game.World.Roster.InScene(ChaosMap.Watchhouse, ChaosMap.WatchhouseExit.At.Feet + Facing.Forward(ChaosMap.WatchhouseExit.At.Yaw) * 1.2f);
                game.Player.Place(exitFront, yawDegrees: 180, onFloor: true);
                game.Step(Still, 1f / 60f);
                Assert.Null(game.World.UseThing(ChaosMap.WatchhouseExit.Id));
                Assert.False(game.World.Travel.IsActive);
            });
            TestCrossings.WaitForCrossing(host, game);

            // Developer jump while on foot stays separate; while travelling it refuses cleanly instead of corrupting the trip.
            host.Call(_ =>
            {
                Assert.Equal(ChaosMap.Redgate, game.World.PlayerSpot.Place);
                game.GoTo("northbank");
                Assert.False(game.World.Travel.IsActive);
                Assert.Equal(ChaosMap.Northbank, game.World.PlayerSpot.Place);

                Assert.Null(game.World.StartSignpostTravel(toNorthbank: false, paused: true));
                Assert.True(game.World.Travel.IsActive);
                Assert.Contains("Step down", game.GoTo("redgate"));
                Assert.Contains("Step down", game.SetView(0, 0, 2, 0, 0));
                Assert.True(game.World.Travel.IsActive);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }
}
