using System.Numerics;
using System.Text;
using System.Text.Json;
using Chaos.Land;
using Chaos.Map;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using Xunit;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Proofs for #13142 Landing 2 (Across country on foot):
/// - <see cref="ChaosOpenGround"/> answered from <see cref="ChaosLand"/> at 64 m cells / 2 m local check step
/// - Bridges exposed as their own surface layer (<c>Layer = 1</c>) + dry-bank <see cref="FieldCrossing"/>s (never leaking live breaks)
/// - Town curtain walls blocked analytically via <see cref="IOpenGround.AllowsLocalStep"/>
/// - Incremental <see cref="ChaosWorld.StepFieldPreparation"/> without stalling hover previews
/// - Direct across-country walking offered alongside road ways and to off-road outposts / open country
/// - Belief vs reality for unseen broken bridges and unseen shut Redgate West Gate (<c>area:1</c>)
/// - Mid-field save/reload via <see cref="FieldRoadState"/> matching uninterrupted time, distance, and feet
/// - Landing on legal dry open ground + preserving chased refusal ("They're still after you.") and zero paused map time.
/// </summary>
public sealed class FieldTravelTests(ITestOutputHelper output)
{
    [Fact]
    public void Open_ground_exposes_bridges_as_layer_1_blocks_town_walls_and_prepares_incrementally()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false));
        try
        {
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                ChaosOpenGround og = w.OpenGround;

                Assert.Equal(ChaosOpenGround.DefaultCellSize, og.CellSize);
                Assert.Equal(ChaosOpenGround.DefaultLocalCheckStep, og.LocalCheckStep);
                Assert.NotEmpty(og.Crossings);

                // 1. Bridge decks appear on Layer = 1 over the channel even if the bridge is destroyed live (no leak into static IOpenGround).
                ChaosRoadBridge br1 = w.Layout.AllRoadBridges.OrderBy(b => b.Index).First();
                GroundSurface[] buf = new GroundSurface[4];
                int intactCount = og.SurfacesAt(br1.X, br1.Z, buf);
                Assert.True(intactCount >= 2, $"Expected Layer 0 channel + Layer 1 bridge deck at Bridge #{br1.Index}, got {intactCount} surfaces.");
                Assert.Equal(0, buf[0].Layer);
                Assert.Equal(1, buf[1].Layer);
                Assert.Equal("bridge", buf[1].Kind);
                Assert.True(buf[1].Passable);

                w.DestroyBridge(br1.Index);
                Assert.True(w.Land.IsBridgeDestroyed(br1.Index));
                int destroyedCount = og.SurfacesAt(br1.X, br1.Z, buf);
                Assert.Equal(intactCount, destroyedCount);
                Assert.Equal(1, buf[1].Layer);
                Assert.True(buf[1].Passable, "Live bridge destruction must never leak into static IOpenGround.SurfacesAt.");
                w.RestoreBridge(br1.Index);

                // 2. Analytic segment check blocks Redgate's 0.75 m east stone curtain wall even across a single 4 m step.
                Vector3 insideEast = ChaosStructures.RotateQuarter(new Vector3(18f, 0f, 0f), w.Layout.RedgateQuarterTurns) + w.Layout.RedgateOrigin;
                Vector3 outsideEast = ChaosStructures.RotateQuarter(new Vector3(22f, 0f, 0f), w.Layout.RedgateQuarterTurns) + w.Layout.RedgateOrigin;
                insideEast.Y = (float)w.Land.Ground.HeightAt(insideEast.X, insideEast.Z);
                outsideEast.Y = (float)w.Land.Ground.HeightAt(outsideEast.X, outsideEast.Z);
                Assert.False(og.AllowsLocalStep(new GroundPoint(insideEast, 0, "settlement"), new GroundPoint(outsideEast, 0, "field"), out string? wallWhy));
                Assert.Contains("wall", wallWhy!, StringComparison.OrdinalIgnoreCase);

                // 3. Incremental StepFieldPreparation(64) completes cleanly in bounded slices and marks FieldNetwork prepared.
                Assert.False(w.FieldNetwork.IsPrepared(w.TravelRules.FootFieldPolicy));
                int steps = 0;
                while (!w.StepFieldPreparation(maxCells: 64) && steps < 1000) steps++;
                Assert.True(w.FieldNetwork.IsPrepared(w.TravelRules.FootFieldPolicy));
                Assert.True(steps > 10, $"Expected incremental stepped preparation across frames, got {steps} steps.");
                output.WriteLine($"Incremental 64 m / 2 m grid prepared in {steps} steps of 64 cells.");
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Walk_across_country_to_cutoff_outpost_step_down_onto_legal_open_ground_and_return_from_open_field()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false));
        try
        {
            // 1. From Redgate, preview Millford (cut-off outpost on seed 7) with zero clock advance, verify chased refusal, then walk across country!
            (double expectedSecs, double expectedDist) = host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                double clock0 = w.Clock.Now;

                // Chased refusal ("They're still after you.") must hold for across-country travel too.
                string watcher = w.Ledger.OriginOf(w.People.Mercer).Name;
                w.NoticingRules.MarkHostile(watcher);
                w.Notices.Touches(watcher, ChaosNoticing.PlayerSubjectId, w.Clock.Now);
                GrainRoadPreview chased = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
                Assert.False(chased.CanSetOut);
                Assert.Equal(ChaosNoticing.ChasedRefusal, chased.Refusal);
                Assert.Equal(clock0, w.Clock.Now, 3);
                w.Notices.Forget(watcher);
                w.NoticingRules.RestoreHostiles(null);

                // Open map & preview Millford: zero time passes, across-country walk ready!
                Assert.True(game.OpenReliefMap());
                GrainRoadPreview toMillford = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
                Assert.True(toMillford.CanSetOut, $"Redgate -> Millford across country refused: {toMillford.Refusal}");
                Assert.True(toMillford.IsFieldRoute);
                Assert.False(toMillford.OnGrainRoad);
                Assert.Null(toMillford.KnownBlockNotice);
                Assert.All(toMillford.Legs!, l => Assert.True(FieldRoad.IsFieldRoad(l.Road)));
                Assert.Equal(clock0, w.Clock.Now, 3);

                // Set out across country and check travel summary shows clean "Across country" wording (no raw "field:" id).
                Assert.Null(w.StartOrRerouteMapTravel(toMillford, playback: 32));
                TravelViewSummary? midSummary = w.TravelRules.ReadSummary("Day 0, 12:00:00", "Clear", "");
                Assert.NotNull(midSummary);
                Assert.Equal("Across country", midSummary!.RoadName);
                Assert.DoesNotContain("field:", midSummary.StatusText, StringComparison.OrdinalIgnoreCase);

                TestCrossings.AdvancePassingMeetings(w, toMillford.ExpectedWorldSeconds + 60);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(toMillford.StretchMetres, w.Travel.Distance, 1);
                Assert.Equal(toMillford.ExpectedWorldSeconds, w.Travel.Elapsed, 1);

                TravelViewSummary? arrivedSummary = w.TravelRules.ReadSummary("Day 0, 12:30:00", "Clear", "");
                Assert.NotNull(arrivedSummary);
                Assert.Contains("Arrived at Millford across country", arrivedSummary!.StatusText);
                Assert.DoesNotContain("field:", arrivedSummary.StatusText, StringComparison.OrdinalIgnoreCase);

                Assert.Null(w.Travel.StepDown());
                return (toMillford.ExpectedWorldSeconds, toMillford.StretchMetres);
            });
            TestCrossings.WaitForCrossing(host, game);

            // 2. Verify player landed grounded on dry open ground beside Millford, then start a NEW across-country walk from open ground!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Vector3 feet = w.PlayerValleyWorldFeet();
                ChaosColumn col = w.Land.ColumnAt(feet.X, feet.Z);
                Assert.True(col.CanStandDry, "Open-ground step-down must land on dry ground.");
                Assert.False(w.Land.Structures.HasStaticObstacleAt(feet.X, feet.Y, feet.Z));
                ChaosSite millford = Assert.Single(w.Land.Sites, s => s.Id == "millford");
                Assert.True(double.Hypot(feet.X - millford.X, feet.Z - millford.Z) < 25.0,
                    $"Expected landing at Millford ({millford.X:0},{millford.Z:0}), landed at ({feet.X:0},{feet.Z:0}).");

                // Standing far from any built road (> 1,500 m from nearest road on seed 7!), walk across country to Redgate,
                // pause halfway across the field, and reroute to Highwatch preserving elapsed time and distance!
                GrainRoadPreview backToRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(backToRedgate.CanSetOut, $"Return across country from Millford refused: {backToRedgate.Refusal}");
                Assert.True(backToRedgate.IsFieldRoute);
                Assert.Null(w.StartOrRerouteMapTravel(backToRedgate, playback: 32));
                TestCrossings.AdvancePassingMeetings(w, backToRedgate.ExpectedWorldSeconds * 0.4);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                w.Travel.Halt("mid-field reroute");
                double elapsedBeforeReroute = w.Travel.Elapsed;
                double distBeforeReroute = w.Travel.Distance;

                GrainRoadPreview rerouteHighwatch = w.TravelRules.PlanGrainRoadTrip(targetQuery: "highwatch");
                Assert.True(rerouteHighwatch.CanSetOut && rerouteHighwatch.IsFieldRoute, $"Mid-field reroute to Highwatch refused: {rerouteHighwatch.Refusal}");
                Assert.Null(w.StartOrRerouteMapTravel(rerouteHighwatch, playback: 32));
                TestCrossings.AdvancePassingMeetings(w, rerouteHighwatch.ExpectedWorldSeconds + 60);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.True(w.Travel.Elapsed >= elapsedBeforeReroute + rerouteHighwatch.ExpectedWorldSeconds - 1.0);
                Assert.True(w.Travel.Distance >= distBeforeReroute + rerouteHighwatch.StretchMetres - 1.0);
                output.WriteLine($"Millford outbound: {expectedDist:F0} m in {expectedSecs:F0} s; mid-field reroute to Highwatch: +{rerouteHighwatch.StretchMetres:F0} m.");
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Across_country_offered_beside_roads_bridges_seed11_gap_and_refuses_sea_and_sheer_bluff_cleanly()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Seed 7: Survey Strand offers 2 road ways PLUS shorter Across country; open sea refuses; Winter Porte coastal bluff refuses field but keeps road.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            foreach (string probe in (string[])["northbank", "ashvale", "stonebridge", "colonial", "utilitarian", "necromancers", "railroad", "industrial", "porte"])
            {
                GrainRoadPreview p = w.TravelRules.PlanGrainRoadTrip(targetQuery: probe);
                string optDesc = p.Options is null ? "none" : string.Join(" | ", p.Options.Select(o => $"{o.Label} ({o.DistanceMetres:F0}m, field={o.IsFieldRoute})"));
                output.WriteLine($"Seed 7 Redgate -> {probe}: canSetOut={p.CanSetOut} opts=[{optDesc}] ref={p.Refusal}");
            }

            // Ashvale & Stonebridge & Northbank offer both road AND Across country!
            GrainRoadPreview toAshvale = w.TravelRules.PlanGrainRoadTrip(targetQuery: "ashvale");
            Assert.True(toAshvale.CanSetOut);
            Assert.True(toAshvale.OptionCount >= 2, $"Expected road + Across country to Ashvale, got {toAshvale.OptionCount}.");
            Assert.False(toAshvale.IsFieldRoute, "Default Option 0 must remain the fastest road way.");
            RoadRouteOption fieldOpt = Assert.Single(toAshvale.Options!, o => o.IsFieldRoute);
            GrainRoadPreview pickedField = toAshvale.WithSelectedOption(fieldOpt.Index);
            Assert.True(pickedField.IsFieldRoute);
            Assert.False(pickedField.OnGrainRoad);

            // Open sea refuses cleanly with plain reason.
            (double seaX, double seaZ) = FindSeaPoint(w.Land);
            GrainRoadPreview toSea = w.TravelRules.PlanGrainRoadTrip(targetWorldX: seaX, targetWorldZ: seaZ, targetLabel: "Open sea");
            Assert.False(toSea.CanSetOut);
            Assert.Contains("sea", toSea.Refusal!, StringComparison.OrdinalIgnoreCase);

            // Seed 7 Winter Porte sits behind a steep coastal bluff (caught by 2 m local step), while built Winter Porte road still reaches it!
            GrainRoadPreview toPorte = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte");
            Assert.True(toPorte.CanSetOut);
            Assert.False(toPorte.IsFieldRoute);
        });

        // 2. Seed 11: Redgate -> Winter Porte has a genuine road gap (refused road-only), yet is walkable across country on foot!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 11, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            GrainRoadPreview roadOnly = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte", allowField: false);
            Assert.False(roadOnly.CanSetOut);
            Assert.Contains("No road connects", roadOnly.Refusal!, StringComparison.OrdinalIgnoreCase);

            GrainRoadPreview onFoot = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte", allowField: true);
            Assert.True(onFoot.CanSetOut, $"Seed 11 Redgate -> Winter Porte across country refused: {onFoot.Refusal}");
            Assert.True(onFoot.IsFieldRoute);
            output.WriteLine($"Seed 11 Redgate -> Winter Porte across country: {onFoot.StretchMetres:F0} m (~{ChaosTravelRules.FormatDuration(onFoot.ExpectedWorldSeconds)}).");
        });
    }

    [Fact]
    public void Unknown_broken_bridge_and_shut_west_gate_do_not_leak_into_field_previews_and_stop_live_on_approach()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Unknown shut West Gate never leaks into Redgate -> Millford across-country preview,
        //    stops live travel at Redgate's West Gate (area:1), records KnownShutWestGateAt, and warns/refuses on replan!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            w.Convoy.SetGate(shut: true);
            Assert.True(w.Convoy.GateShut);
            Assert.Null(w.TravelRules.KnownShutWestGateAt);

            GrainRoadPreview blindGate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
            Assert.True(blindGate.CanSetOut, $"Unseen shut gate leaked into preview: {blindGate.Refusal}");
            Assert.False(blindGate.HasKnownBlocker, "Unseen shut West Gate must not show as known blocker before stopping there.");

            Assert.Null(w.StartOrRerouteMapTravel(blindGate, playback: 16));
            w.Travel.Advance(120);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
            Assert.Equal(FieldRoad.AreaGateName(ChaosOpenGround.WestGateAreaId), w.Travel.Held?.By);
            Assert.NotNull(w.TravelRules.KnownShutWestGateAt);

            GrainRoadPreview afterGate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
            Assert.True(afterGate.HasKnownBlocker || !afterGate.CanSetOut);
            string gateMsg = afterGate.KnownBlockNotice ?? afterGate.Refusal ?? "";
            Assert.Contains("West Gate", gateMsg, StringComparison.OrdinalIgnoreCase);
        });

        // 2. Unseen broken Bridge #1 never leaks into an across-country river crossing preview,
        //    stops live travel on the dry approach bank (field-bridge-1), records KnownBlockedBridges[1], and detours/refuses on replan!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            ChaosRoadBridge br1 = w.Layout.AllRoadBridges.OrderBy(b => b.Index).First();
            Road br1Road = w.Layout.TravelNetwork.TryGetRoad(br1.RoadName, out Road? r) ? r! : w.Layout.TravelGrainRoad;
            Vector3 northBank = br1Road.At(Math.Clamp(br1.StartAlong - 35.0, 0, br1Road.Length)).Feet;
            Vector3 southBank = br1Road.At(Math.Clamp(br1.EndAlong + 35.0, 0, br1Road.Length)).Feet;

            // Place the player on foot on the dry north bank and blast Bridge #1 unseen.
            Vector3 northLocal = game.Country.JumpToWorld(northBank.X, northBank.Z);
            game.Player.Place(northLocal, yawDegrees: 0, onFloor: true);
            w.SyncCubeGroundAfterJump(game.Country, northLocal, 0f);

            w.DestroyBridge(br1.Index);
            Assert.True(w.Land.IsBridgeDestroyed(br1.Index));
            Assert.DoesNotContain(br1.Index, w.TravelRules.KnownBlockedBridges.Keys);

            RouteChoices blindBridge = w.FieldNetwork.Routes(
                TravelPoint.Field(new Spot(ChaosMap.Valley, northBank, 0), layer: 0),
                TravelPoint.Field(new Spot(ChaosMap.Valley, southBank, 0), layer: 0),
                w.Clock.Now,
                w.TravelRules.FootFieldPolicy,
                maxRoutes: 1);
            Assert.True(blindBridge.HasRoute, $"Blind field bridge crossing failed: {blindBridge.WhyNot}");
            string expectedGate = ChaosOpenGround.BridgeCrossingName(br1.Index);
            Assert.Contains(blindBridge.Best!.RouteLegs.SelectMany(l => l.Road.Gates), g => g.Name == expectedGate);

            Assert.Null(w.Travel.SetOut(blindBridge.Best.RouteLegs, destination: "South bank"));
            w.Travel.Advance(120);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
            Assert.Equal(expectedGate, w.Travel.Held?.By);
            Assert.Contains(br1.Index, w.TravelRules.KnownBlockedBridges.Keys);

            // Replan after discovering the broken bridge: KnownMayCross refuses field-bridge-1!
            RouteChoices knownBridge = w.FieldNetwork.Routes(
                TravelPoint.Field(new Spot(ChaosMap.Valley, northBank, 0), layer: 0),
                TravelPoint.Field(new Spot(ChaosMap.Valley, southBank, 0), layer: 0),
                w.Clock.Now,
                w.TravelRules.FootFieldPolicy,
                maxRoutes: 1);
            if (knownBridge.HasRoute)
                Assert.DoesNotContain(knownBridge.Best!.RouteLegs.SelectMany(l => l.Road.Gates), g => g.Name == expectedGate);
            else
                Assert.Contains($"Bridge #{br1.Index}", knownBridge.WhyNot ?? string.Join(" ", knownBridge.Refusals.Select(x => x.Why)));
        });
    }

    [Fact]
    public void Mid_field_save_and_reload_via_FieldRoadState_matches_uninterrupted_run()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Run A: uninterrupted across country from Redgate -> Millford.
        (double uninterruptedClock, double uninterruptedElapsed, double uninterruptedDist, Vector3 uninterruptedFeet) = host.Call(engine =>
        {
            using ChaosProduct a = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            a.Start();
            ChaosWorld w = a.World;
            GrainRoadPreview plan = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
            Assert.True(plan.CanSetOut && plan.IsFieldRoute);
            Assert.Null(w.StartOrRerouteMapTravel(plan, playback: 16));
            TestCrossings.AdvancePassingMeetings(w, plan.ExpectedWorldSeconds + 60);
            Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
            return (w.Clock.Now, w.Travel.Elapsed, w.Travel.Distance, w.PlayerValleyWorldFeet());
        });

        // Run B: save halfway across the open field via real InMemorySaveStore JSON round-trip, reload, and finish arrival!
        (double reloadedClock, double reloadedElapsed, double reloadedDist, Vector3 reloadedFeet) = host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double totalExpected;
            using (ChaosProduct b1 = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false, saveStore: store))
            {
                b1.Start();
                ChaosWorld w1 = b1.World;
                GrainRoadPreview plan = w1.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
                Assert.True(plan.CanSetOut && plan.IsFieldRoute);
                totalExpected = plan.ExpectedWorldSeconds;
                Assert.Null(w1.StartOrRerouteMapTravel(plan, playback: 16));
                TestCrossings.AdvancePassingMeetings(w1, totalExpected * 0.5);
                Assert.Equal(TravelPhase.Moving, w1.Travel.Phase);
                Assert.True(FieldRoad.IsFieldRoad(w1.Travel.Course!.Value.Road));
                ChaosSave snap = w1.Save();
                Assert.NotNull(snap.FieldRoads);
                Assert.NotEmpty(snap.FieldRoads!);
                b1.Shutdown();
            }

            using ChaosProduct b2 = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            b2.Start();
            ChaosWorld w2 = b2.World;
            Assert.Null(b2.Saves.Lost);
            Assert.True(w2.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, w2.Travel.Phase);
            Assert.True(FieldRoad.IsFieldRoad(w2.Travel.Course!.Value.Road));
            TestCrossings.AdvancePassingMeetings(w2, totalExpected + 60);
            Assert.Equal(TravelPhase.Arrived, w2.Travel.Phase);
            return (w2.Clock.Now, w2.Travel.Elapsed, w2.Travel.Distance, w2.PlayerValleyWorldFeet());
        });

        Assert.Equal(uninterruptedClock, reloadedClock, 2);
        Assert.Equal(uninterruptedElapsed, reloadedElapsed, 2);
        Assert.Equal(uninterruptedDist, reloadedDist, 1);
        Assert.True(Vector3.Distance(uninterruptedFeet, reloadedFeet) < 0.05f,
            $"Final feet diverged across mid-field save: uninterrupted={uninterruptedFeet} reloaded={reloadedFeet}");
    }

    [Fact]
    public void Early_map_pick_defers_unprepared_field_grid_and_refreshes_without_another_click()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false));
        try
        {
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                ulong tick = 0;

                // Open the map immediately and run one time-budgeted frame: partial survey shows % progress without stalling.
                long desktopStart = System.Diagnostics.Stopwatch.GetTimestamp();
                Assert.True(game.OpenReliefMap());
                double openMs = System.Diagnostics.Stopwatch.GetElapsedTime(desktopStart).TotalMilliseconds;
                long frame1Start = System.Diagnostics.Stopwatch.GetTimestamp();
                game.Update(new Rusty.Engine.ProductUpdate(
                    new Rusty.Engine.ProductUpdateFacts(Rusty.Engine.ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60),
                    default));
                double frame1Ms = System.Diagnostics.Stopwatch.GetElapsedTime(frame1Start).TotalMilliseconds;
                Assert.False(w.FieldNetwork.IsPrepared(w.TravelRules.FootFieldPolicy),
                    "After a single time-budgeted frame the coarse field grid should still be incrementally preparing.");
                int pctAfter1 = w.FieldPreparationPercent;
                Assert.InRange(pctAfter1, 1, 99);

                // 1. Early pick on Ashvale (has built roads): road choices stay immediately available without draining FieldNetwork.
                game.PickReliefMapNamed("ashvale", focus: false);
                GrainRoadPreview? earlyAshvale = ChaosReliefMapUi.PreviewForPicked(w, game.ReliefMap);
                Assert.NotNull(earlyAshvale);
                Assert.True(earlyAshvale!.CanSetOut, "Built road choices must stay immediately usable while open ground prepares.");
                Assert.False(earlyAshvale.IsFieldRoute);
                Assert.True(earlyAshvale.IsFieldPreparing);
                Assert.False(w.FieldNetwork.IsPrepared(w.TravelRules.FootFieldPolicy),
                    "Interactive PreviewForPicked must not synchronously drain the unprepared field grid.");

                // 2. Early pick on Millford (off-road outpost): deferred with live % progress, then auto-refreshes without another click.
                game.PickReliefMapNamed("millford", focus: false);
                GrainRoadPreview? earlyMillford = ChaosReliefMapUi.PreviewForPicked(w, game.ReliefMap);
                Assert.NotNull(earlyMillford);
                Assert.False(earlyMillford!.CanSetOut);
                Assert.True(earlyMillford.IsFieldPreparing);
                Assert.Contains("Surveying open country", earlyMillford.Refusal, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("%", earlyMillford.Refusal, StringComparison.Ordinal);
                Assert.False(w.FieldNetwork.IsPrepared(w.TravelRules.FootFieldPolicy),
                    "Early Millford pick must leave the field grid partially prepared instead of stalling synchronously.");

                int frames = 1;
                int lastPct = pctAfter1;
                double maxFrameMs = frame1Ms;
                long loopStart = System.Diagnostics.Stopwatch.GetTimestamp();
                while (!w.IsFieldPreparationReady && frames < 1000)
                {
                    long f0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    game.Update(new Rusty.Engine.ProductUpdate(
                        new Rusty.Engine.ProductUpdateFacts(Rusty.Engine.ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60),
                        default));
                    double fMs = System.Diagnostics.Stopwatch.GetElapsedTime(f0).TotalMilliseconds;
                    if (fMs > maxFrameMs) maxFrameMs = fMs;
                    frames++;
                    Assert.True(w.FieldPreparationPercent >= lastPct,
                        $"Survey progress must advance monotonically ({lastPct}% -> {w.FieldPreparationPercent}%).");
                    lastPct = w.FieldPreparationPercent;
                }
                double loopMs = System.Diagnostics.Stopwatch.GetElapsedTime(loopStart).TotalMilliseconds;
                double desktopMs = System.Diagnostics.Stopwatch.GetElapsedTime(desktopStart).TotalMilliseconds;
                output.WriteLine($"Desktop map-open-at-start field survey: total={desktopMs:F1} ms (open={openMs:F1} ms, frame1={frame1Ms:F1} ms, loop={loopMs:F1} ms, maxFrame={maxFrameMs:F1} ms) over {frames} frames (pct1={pctAfter1}%).");
                Assert.True(w.IsFieldPreparationReady, "Field preparation must finish incrementally over Update frames.");
                Assert.Equal(100, w.FieldPreparationPercent);
                Assert.True(frames >= 2, $"Expected incremental preparation across multiple frames, got {frames}.");

                // Without another pick/click, the retained Millford pick now resolves cleanly across country.
                Assert.Equal("millford", game.ReliefMap.PickedPlace?.PlaceId);
                GrainRoadPreview? readyMillford = ChaosReliefMapUi.PreviewForPicked(w, game.ReliefMap);
                Assert.NotNull(readyMillford);
                Assert.True(readyMillford!.CanSetOut);
                Assert.True(readyMillford.IsFieldRoute);
                Assert.False(readyMillford.IsFieldPreparing);

                // 3. When a shut West Gate becomes known, NominalFootFieldPolicy is also stepped incrementally without stalling.
                w.Convoy.SetGate(shut: true);
                Assert.Null(w.StartOrRerouteMapTravel(readyMillford, playback: 16));
                TestCrossings.AdvancePassingMeetings(w, 600);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.NotNull(w.TravelRules.KnownShutWestGateAt);
                Assert.True(w.TravelRules.NeedsNominalFieldGrid);
                Assert.False(w.FieldNetwork.IsPrepared(w.TravelRules.NominalFootFieldPolicy));

                GrainRoadPreview? earlyKnownGate = ChaosReliefMapUi.PreviewForPicked(w, game.ReliefMap);
                Assert.NotNull(earlyKnownGate);
                Assert.False(w.FieldNetwork.IsPrepared(w.TravelRules.NominalFootFieldPolicy),
                    "Known-gate interactive preview must not synchronously build the nominal policy grid.");

                int nominalFrames = 0;
                while (!w.IsFieldPreparationReady && nominalFrames < 1000)
                {
                    game.Update(new Rusty.Engine.ProductUpdate(
                        new Rusty.Engine.ProductUpdateFacts(Rusty.Engine.ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60),
                        default));
                    nominalFrames++;
                }
                Assert.True(w.FieldNetwork.IsPrepared(w.TravelRules.NominalFootFieldPolicy));
                Assert.True(nominalFrames > 10);
                output.WriteLine($"Early pick deferred cleanly: foot grid {frames} frames, nominal grid {nominalFrames} frames.");
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }

        // 4. Activating "To Northbank" early (after a single 64-cell step) starts the road trip immediately without draining the foot grid.
        host.Call(engine =>
        {
            using ChaosProduct quickGame = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            quickGame.Start();
            ChaosWorld qw = quickGame.World;
            ulong qTick = 0;

            Assert.True(quickGame.OpenReliefMap());
            quickGame.Update(new ProductUpdate(
                new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, qTick++, 60, 1, 0, 1.0 / 60),
                default));
            Assert.False(qw.FieldNetwork.IsPrepared(qw.TravelRules.FootFieldPolicy));

            ProductInputEvent goNorthbank = new()
            {
                Kind = InputEventKind.DirectProductPayload,
                ValueKind = InputValueKind.ProductPayload,
                Intent = Encoding.UTF8.GetBytes("chaos.map"),
                PayloadContract = Encoding.UTF8.GetBytes("chaos.map.v1"),
                PayloadData = JsonSerializer.SerializeToUtf8Bytes(
                    new ReliefMapRequest("go-northbank", null, 0, false, null),
                    ReliefMapJson.Default.ReliefMapRequest),
            };
            quickGame.Update(new ProductUpdate(
                new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, qTick++, 60, 1, 0, 1.0 / 60),
                [goNorthbank]));

            Assert.True(qw.Travel.IsActive, "Expected early 'To Northbank' click to start the road trip immediately.");
            Assert.Equal(TravelPhase.Moving, qw.Travel.Phase);
            Assert.False(FieldRoad.IsFieldRoad(qw.Travel.Course!.Value.Road));
            Assert.False(qw.FieldNetwork.IsPrepared(qw.TravelRules.FootFieldPolicy),
                "Activating 'To Northbank' on a clear road must not synchronously drain the unprepared field grid.");
        });
    }

    [Fact]
    public void Live_crater_on_field_leg_does_not_leak_into_preview_and_stops_walk_on_safe_side()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false));
        try
        {
            (double craterAlong, double craterX, double craterZ) = host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;

                // Plan baseline Millford across-country leg before blasting (pick the main open-country leg outside Redgate).
                GrainRoadPreview beforeBlast = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
                Assert.True(beforeBlast.CanSetOut && beforeBlast.IsFieldRoute);
                RouteLeg fieldLeg = beforeBlast.Legs!.OrderByDescending(l => l.Distance).First();
                Assert.True(FieldRoad.IsFieldRoad(fieldLeg.Road));

                // Blast a deep 2.5 m crater on the interior of the planned Millford field leg (away from start/end).
                double targetAlong = fieldLeg.Road.Length * 0.45;
                Spot craterSpot = fieldLeg.Road.At(targetAlong);
                double groundY = w.Land.Ground.HeightAt(craterSpot.Feet.X, craterSpot.Feet.Z);
                Vector3 localCrater = game.Country.LocalFromWorld(craterSpot.Feet.X, groundY, craterSpot.Feet.Z);
                game.Country.BlastAt(localCrater, radiusMetres: 2.5f, power: 5f, out uint _);
                Assert.True(w.Land.IsRoadCratered(craterSpot.Feet.X, craterSpot.Feet.Z, groundY),
                    "Expected blast to carve a live crater >= 0.5 m deep along the field leg.");

                // 1. Preview MUST NOT leak the unseen crater: same route, distance, duration, no known block.
                GrainRoadPreview afterBlast = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
                Assert.True(afterBlast.CanSetOut && afterBlast.IsFieldRoute);
                Assert.False(afterBlast.HasKnownBlocker);
                Assert.Null(afterBlast.KnownBlockNotice);
                Assert.Equal(beforeBlast.StretchMetres, afterBlast.StretchMetres, 1);
                Assert.Equal(beforeBlast.ExpectedWorldSeconds, afterBlast.ExpectedWorldSeconds, 1);

                // 2. Live execution MUST interrupt on the safe approach side before the crater with a clear reason.
                Assert.Null(w.StartOrRerouteMapTravel(afterBlast, playback: 32));
                TestCrossings.AdvancePassingMeetings(w, afterBlast.ExpectedWorldSeconds + 60);

                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                Assert.Equal("crater", w.Travel.Pending?.By);
                Assert.Contains("crater", w.TravelRules.LastEvent, StringComparison.OrdinalIgnoreCase);
                double stoppedAt = w.Travel.Metres!.Value;
                Assert.True(stoppedAt < targetAlong,
                    $"Expected field walk to stop on the approach side before crater ({targetAlong:F1} m), stopped at {stoppedAt:F1} m.");
                Assert.InRange(stoppedAt, targetAlong - 6.0, targetAlong);

                Vector3 stopFeet = w.PlayerValleyWorldFeet();
                double stopGroundY = w.Land.Ground.HeightAt(stopFeet.X, stopFeet.Z);
                Assert.False(w.Land.IsRoadCratered(stopFeet.X, stopFeet.Z, stopGroundY),
                    "Traveller must stop on intact ground on the safe side of the crater.");

                // 3. Verify replanning away (turning back) works cleanly from the crater stop, then return to crater edge and StepDown.
                w.Travel.Reverse(resume: true);
                TestCrossings.AdvancePassingMeetings(w, 25);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                Assert.True(w.Travel.Metres!.Value < stoppedAt - 10.0, "Expected reversing away from field crater to move safely.");

                // Step down onto safe dry non-cratered open ground.
                Assert.Null(w.Travel.StepDown());
                return (targetAlong, craterSpot.Feet.X, craterSpot.Feet.Z);
            });
            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Vector3 landed = w.PlayerValleyWorldFeet();
                double landedGroundY = w.Land.Ground.HeightAt(landed.X, landed.Z);
                Assert.True(w.Land.ColumnAt(landed.X, landed.Z).CanStandDry);
                Assert.False(w.Land.IsRoadCratered(landed.X, landed.Z, landedGroundY),
                    "Step-down after crater interruption must land on non-cratered ground.");
                Assert.True(double.Hypot(landed.X - craterX, landed.Z - craterZ) > 3.0);
                output.WriteLine($"Field crater at {craterAlong:F1} m interrupted safely; landed dry at ({landed.X:F1}, {landed.Z:F1}).");
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Foot_vs_wagon_and_weather_change_flip_the_best_route_and_wagon_cannot_use_field_detour()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Foot vs Wagon on built road + off-road refusal + weather flip (Fine dry fields vs Storm/Rain mud) on Seed 7!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();

            // Set Fine weather over the valley so dry open-country footing runs at 0.90x road pace.
            game.Country.WeatherSystem.Have(Chaos.Voxels.ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // Prepare coarse field grid once.
            GrainRoadPreview fineNbFoot = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.True(fineNbFoot.CanSetOut);
            Assert.Equal(ChaosTravelMode.Foot, fineNbFoot.TravelMode);
            Assert.Contains("Effort", fineNbFoot.CostSummary ?? "", StringComparison.Ordinal);

            // Switch to By wagon: graded road is ~31% faster than walking on foot and uses less personal effort (+ wagon wear).
            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out string? modeErr));
            Assert.Null(modeErr);
            GrainRoadPreview fineNbWagon = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.True(fineNbWagon.CanSetOut);
            Assert.Equal(ChaosTravelMode.Wagon, fineNbWagon.TravelMode);
            Assert.True(fineNbWagon.ExpectedWorldSeconds < fineNbFoot.ExpectedWorldSeconds * 0.75,
                $"Expected wagon to beat foot on dry graded road (wagon={fineNbWagon.ExpectedWorldSeconds:F1}s, foot={fineNbFoot.ExpectedWorldSeconds:F1}s).");
            Assert.Contains("Wagon wear", fineNbWagon.CostSummary ?? "", StringComparison.Ordinal);

            // Wagon MUST refuse off-road outpost Millford cleanly; On foot reaches it across country!
            GrainRoadPreview wagonMillford = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
            Assert.False(wagonMillford.CanSetOut);
            Assert.Contains("wagon", wagonMillford.Refusal ?? "", StringComparison.OrdinalIgnoreCase);

            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Foot, out _));
            GrainRoadPreview footMillford = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
            Assert.True(footMillford.CanSetOut && footMillford.IsFieldRoute);

            // Weather flip on the exact same destination (Redgate -> a multi-option charted town where dry field beats road):
            string? flipTarget = null;
            GrainRoadPreview? finePlan = null;
            foreach (ChaosSite site in w.Land.Sites)
            {
                if (site.Id == "redgate") continue;
                GrainRoadPreview p = w.TravelRules.PlanGrainRoadTrip(targetQuery: site.Id, allowField: true, allowSyncFieldPrepare: true);
                if (!p.CanSetOut || p.Options is not { Count: >= 2 } opts) continue;
                int roadIdx = opts.ToList().FindIndex(o => !o.IsFieldRoute && !o.HasKnownBlocker);
                int fieldIdx = opts.ToList().FindIndex(o => o.IsFieldRoute && !o.HasKnownBlocker);
                if (roadIdx >= 0 && fieldIdx >= 0 && opts[fieldIdx].ExpectedWorldSeconds < opts[roadIdx].ExpectedWorldSeconds)
                {
                    flipTarget = site.Id;
                    finePlan = p;
                    break;
                }
            }
            Assert.NotNull(flipTarget);
            RoadRouteOption fineRoadOpt = finePlan!.Options!.First(o => !o.IsFieldRoute);
            RoadRouteOption fineFieldOpt = finePlan.Options!.First(o => o.IsFieldRoute);
            Assert.True(fineFieldOpt.ExpectedWorldSeconds < fineRoadOpt.ExpectedWorldSeconds,
                $"Expected dry open country to beat road to {flipTarget} in Fine weather.");
            Assert.True(finePlan.Options![finePlan.FastestEligibleOptionIndex()].IsFieldRoute,
                $"Expected FastestEligibleOptionIndex() to pick across-country cut in Fine weather for {flipTarget}.");
            Assert.True(
                (fineFieldOpt.WeatherNote ?? "").Contains("dry", StringComparison.OrdinalIgnoreCase)
                || (fineFieldOpt.WeatherNote ?? "").Contains("firm", StringComparison.OrdinalIgnoreCase),
                $"Expected dry/firm weather note in Fine/Mist, got '{fineFieldOpt.WeatherNote}'.");

            // Now bring Storm weather over the valley: open fields turn to sodden mud while the graded road holds firm,
            // flipping the fastest choice from Across Country -> Built Road on the exact same trip!
            game.Country.WeatherSystem.Have(Chaos.Voxels.ChaosWeather.Storm, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            GrainRoadPreview stormPlan = w.TravelRules.PlanGrainRoadTrip(targetQuery: flipTarget, allowField: true, allowSyncFieldPrepare: false);
            Assert.True(stormPlan.CanSetOut && stormPlan.Options is { Count: >= 2 });
            RoadRouteOption stormRoadOpt = stormPlan.Options!.First(o => !o.IsFieldRoute);
            RoadRouteOption stormFieldOpt = stormPlan.Options!.First(o => o.IsFieldRoute);
            Assert.True(stormRoadOpt.ExpectedWorldSeconds < stormFieldOpt.ExpectedWorldSeconds,
                $"Expected graded road ({stormRoadOpt.ExpectedWorldSeconds:F0}s) to beat storm-mud fields ({stormFieldOpt.ExpectedWorldSeconds:F0}s) to {flipTarget}.");
            Assert.False(stormPlan.Options![stormPlan.FastestEligibleOptionIndex()].IsFieldRoute,
                $"Expected FastestEligibleOptionIndex() to flip to the built road in Storm weather for {flipTarget}.");
            Assert.Contains("mud", stormFieldOpt.WeatherNote ?? "", StringComparison.OrdinalIgnoreCase);

            double fineFieldEffort = fineFieldOpt.Costs!.First(c => c.Kind == "effort").Amount;
            double stormFieldEffort = stormFieldOpt.Costs!.First(c => c.Kind == "effort").Amount;
            Assert.True(stormFieldEffort > fineFieldEffort * 1.5,
                $"Expected storm mud effort ({stormFieldEffort:F2}) to far exceed dry field effort ({fineFieldEffort:F2}).");

            // Execute the wagon road trip in Fine weather and verify live RoadTravel.Elapsed & IncurredCosts match preview!
            game.Country.WeatherSystem.Have(Chaos.Voxels.ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out _));
            GrainRoadPreview wagonRunPlan = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(wagonRunPlan, playback: 60));
            TestCrossings.AdvancePassingMeetings(w, wagonRunPlan.ExpectedWorldSeconds + 120);
            Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
            Assert.Equal(wagonRunPlan.ExpectedWorldSeconds, w.Travel.Elapsed, 1);
            double expectedWear = wagonRunPlan.Costs!.First(c => c.Kind == "wear").Amount;
            Assert.Equal(expectedWear, w.Travel.CostOf("wear"), 2);
            output.WriteLine($"Mode & weather proof on '{flipTarget}': Fine field {fineFieldOpt.ExpectedWorldSeconds:F0}s < road {fineRoadOpt.ExpectedWorldSeconds:F0}s; Storm road {stormRoadOpt.ExpectedWorldSeconds:F0}s < field {stormFieldOpt.ExpectedWorldSeconds:F0}s; Wagon Northbank {wagonRunPlan.ExpectedWorldSeconds:F0}s (wear={expectedWear:F2}) vs Foot {fineNbFoot.ExpectedWorldSeconds:F0}s.");
        });

        // 2. Broken Bridge #2 detour proof: unknown break does not leak; after discovery, Wagon is blocked while Foot
        //    takes the clear mixed road+field detour; mid-detour save/reload matches uninterrupted elapsed, cost & feet!
        (double fullElapsed, double fullEffort, double fullDist, Vector3 fullFeet) = host.Call(engine =>
        {
            using ChaosProduct a = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            a.Start();
            ChaosWorld w = a.World;
            double intactEta = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false).ExpectedWorldSeconds;

            w.DestroyBridge(2);
            GrainRoadPreview blind = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.False(blind.HasKnownBlocker);
            Assert.Equal(intactEta, blind.ExpectedWorldSeconds, 2);

            Assert.Null(w.StartOrRerouteMapTravel(blind, playback: 32));
            TestCrossings.AdvancePassingMeetings(w, intactEta + 60);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
            Assert.Contains(2, w.TravelRules.KnownBlockedBridges.Keys);

            // Wagon cannot bypass broken Bridge #2!
            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out _));
            GrainRoadPreview wagonBlocked = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
            Assert.True(wagonBlocked.HasKnownBlocker || !wagonBlocked.CanSetOut,
                "Wagon must not use the off-road foot detour around broken Bridge #2.");

            // On foot: finds clear mixed road+field detour avoiding Bridge #2!
            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Foot, out _));
            GrainRoadPreview footDetour = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
            Assert.True(footDetour.CanSetOut && !footDetour.HasKnownBlocker && footDetour.IsFieldRoute,
                $"Expected clear foot detour around Bridge #2, got canSetOut={footDetour.CanSetOut}, blocked={footDetour.HasKnownBlocker}, refusal={footDetour.Refusal}.");
            Assert.Null(w.StartOrRerouteMapTravel(footDetour, playback: 60));
            TestCrossings.AdvancePassingMeetings(w, footDetour.ExpectedWorldSeconds + 300);
            Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
            return (w.Travel.Elapsed, w.Travel.CostOf("effort"), w.Travel.Distance, w.PlayerValleyWorldFeet());
        });

        (double reloadElapsed, double reloadEffort, double reloadDist, Vector3 reloadFeet) = host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double detourExpected;
            using (ChaosProduct b1 = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false, saveStore: store))
            {
                b1.Start();
                ChaosWorld w1 = b1.World;
                double intactEta = w1.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false).ExpectedWorldSeconds;
                w1.DestroyBridge(2);
                GrainRoadPreview blind = w1.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
                Assert.Null(w1.StartOrRerouteMapTravel(blind, playback: 32));
                TestCrossings.AdvancePassingMeetings(w1, intactEta + 60);
                Assert.Equal(TravelPhase.Blocked, w1.Travel.Phase);

                GrainRoadPreview footDetour = w1.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(footDetour.CanSetOut && !footDetour.HasKnownBlocker && footDetour.IsFieldRoute);
                detourExpected = footDetour.ExpectedWorldSeconds;
                Assert.Null(w1.StartOrRerouteMapTravel(footDetour, playback: 60));
                TestCrossings.AdvancePassingMeetings(w1, detourExpected * 0.5);
                Assert.Equal(TravelPhase.Moving, w1.Travel.Phase);
                b1.Shutdown();
            }

            using ChaosProduct b2 = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            b2.Start();
            ChaosWorld w2 = b2.World;
            Assert.Null(b2.Saves.Lost);
            Assert.True(w2.Travel.IsActive);
            TestCrossings.AdvancePassingMeetings(w2, detourExpected + 300);
            Assert.Equal(TravelPhase.Arrived, w2.Travel.Phase);
            return (w2.Travel.Elapsed, w2.Travel.CostOf("effort"), w2.Travel.Distance, w2.PlayerValleyWorldFeet());
        });

        Assert.Equal(fullElapsed, reloadElapsed, 1);
        Assert.Equal(fullEffort, reloadEffort, 2);
        Assert.Equal(fullDist, reloadDist, 1);
        Assert.True(Vector3.Distance(fullFeet, reloadFeet) < 0.1f,
            $"Detour final feet diverged across mid-detour save: full={fullFeet} reload={reloadFeet}");
    }

    [Theory]
    [InlineData(7UL)]
    [InlineData(11UL)]
    [InlineData(23UL)]
    public void Seeds_7_11_and_23_cover_junctions_wagon_vs_foot_offroad_refusal_and_unreachable_sea(ulong seed)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: seed, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Assert.NotEmpty(w.Layout.TravelNetwork.Junctions);

            // Road destination (Northbank): both Foot and Wagon can plan a built-road trip; Wagon is faster in Fine weather.
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(Chaos.Voxels.ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 12, radiusMetres: 24_000);

            GrainRoadPreview footNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.True(footNb.CanSetOut);

            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out _));
            GrainRoadPreview wagonNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.True(wagonNb.CanSetOut);
            Assert.True(wagonNb.ExpectedWorldSeconds < footNb.ExpectedWorldSeconds * 0.75);

            // Unreachable open sea refuses cleanly in both Wagon and Foot modes with a clear reason.
            (double seaX, double seaZ) = FindSeaPoint(w.Land);
            GrainRoadPreview wagonSea = w.TravelRules.PlanGrainRoadTrip(targetWorldX: seaX, targetWorldZ: seaZ, targetLabel: "Open sea");
            Assert.False(wagonSea.CanSetOut);
            Assert.False(string.IsNullOrWhiteSpace(wagonSea.Refusal));

            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Foot, out _));
            GrainRoadPreview footSea = w.TravelRules.PlanGrainRoadTrip(targetWorldX: seaX, targetWorldZ: seaZ, targetLabel: "Open sea");
            Assert.False(footSea.CanSetOut);
            Assert.Contains("sea", footSea.Refusal ?? "", StringComparison.OrdinalIgnoreCase);

            // Pick a dry open-country point > 200 m from Redgate: Wagon refuses (roads-only), Foot can reach or gives terrain reason.
            Vector3 dryField = FindDryFieldAwayFromRoads(w.Land, w.Layout, feet);
            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out _));
            GrainRoadPreview wagonField = w.TravelRules.PlanGrainRoadTrip(targetWorldX: dryField.X, targetWorldZ: dryField.Z, targetLabel: "Open meadow");
            Assert.False(wagonField.CanSetOut);
            Assert.Contains("wagon", wagonField.Refusal ?? "", StringComparison.OrdinalIgnoreCase);

            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Foot, out _));
            GrainRoadPreview footField = w.TravelRules.PlanGrainRoadTrip(targetWorldX: dryField.X, targetWorldZ: dryField.Z, targetLabel: "Open meadow");
            Assert.True(footField.CanSetOut && footField.IsFieldRoute,
                $"Seed {seed}: expected foot route to dry open meadow ({dryField.X:0},{dryField.Z:0}), got refusal={footField.Refusal}");
            output.WriteLine($"Seed {seed}: junctions={w.Layout.TravelNetwork.Junctions.Count}, footNb={footNb.ExpectedWorldSeconds:F0}s, wagonNb={wagonNb.ExpectedWorldSeconds:F0}s, footField={footField.StretchMetres:F0}m.");
        });
    }

    [Fact]
    public void Switching_to_wagon_refuses_mixed_trip_with_upcoming_field_legs_and_allows_all_road_itineraries()
    {
        using EngineTestHost host = EngineTestHost.Create();

        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(Chaos.Voxels.ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // Find a mixed Road & fields route that contains a built road leg followed later by an open-country leg
            // (after any short initial approach leg from Redgate's spawn onto the road).
            string? mixedTargetId = null;
            GrainRoadPreview? mixedPlan = null;
            foreach (ChaosSite site in w.Land.Sites)
            {
                if (site.Id == "redgate") continue;
                GrainRoadPreview p = w.TravelRules.PlanGrainRoadTrip(targetQuery: site.Id, allowField: true, allowSyncFieldPrepare: true);
                if (!p.CanSetOut || p.Options is not { Count: >= 2 } opts) continue;
                int mixedIdx = -1;
                int roadIdx = -1;
                for (int i = 0; i < opts.Count; i++)
                {
                    IReadOnlyList<RouteLeg> legs = opts[i].Legs;
                    if (mixedIdx < 0 && legs.Count >= 2)
                    {
                        for (int k = 0; k < legs.Count - 1; k++)
                        {
                            if (!FieldRoad.IsFieldRoad(legs[k].Road)
                                && legs.Skip(k + 1).Any(l => FieldRoad.IsFieldRoad(l.Road)))
                            {
                                mixedIdx = i;
                                break;
                            }
                        }
                    }
                    if (roadIdx < 0 && !opts[i].IsFieldRoute && legs.All(l => !FieldRoad.IsFieldRoad(l.Road)))
                        roadIdx = i;
                }
                if (mixedIdx >= 0 && roadIdx >= 0)
                {
                    mixedTargetId = site.Id;
                    mixedPlan = p.WithSelectedOption(mixedIdx);
                    break;
                }
            }

            Assert.NotNull(mixedTargetId);
            Assert.NotNull(mixedPlan);
            Assert.Null(w.StartOrRerouteMapTravel(mixedPlan!, paused: false, playback: 60));

            // Advance past any leading field join leg onto the built-road leg of the mixed itinerary.
            for (int step = 0; step < 600 && w.Travel.IsActive && FieldRoad.IsFieldRoad(w.Travel.Course!.Value.Road); step++)
            {
                if (w.Meetings.Offer is not null)
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                w.Travel.Step(0.5);
            }
            w.Travel.Halt();

            // Now standing on a built road leg of the mixed itinerary, with an open-country leg ahead in RemainingLegs.
            Assert.True(w.Travel.IsActive);
            Assert.False(FieldRoad.IsFieldRoad(w.Travel.Course!.Value.Road));
            Assert.Contains(w.Travel.RemainingLegs, l => FieldRoad.IsFieldRoad(l.Road));

            // Both the UI button eligibility check and setter must refuse switching to Wagon while any field leg remains.
            Assert.False(w.TravelRules.CanSwitchTravelMode);
            Assert.False(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out string? setRefusal));
            Assert.Contains("all-road", setRefusal ?? "", StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ChaosTravelMode.Foot, w.TravelRules.TravelMode);

            Assert.False(w.TravelRules.ToggleTravelMode(out string? toggleRefusal));
            Assert.Equal(setRefusal, toggleRefusal);
            Assert.Equal(ChaosTravelMode.Foot, w.TravelRules.TravelMode);

            string cmdOut = game.SetReliefMapTravelMode("wagon");
            Assert.Contains("all-road", cmdOut, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ChaosTravelMode.Foot, w.TravelRules.TravelMode);

            // Replan from this built road spot onto an all-road itinerary: switching to Wagon and back to Foot must now be allowed.
            GrainRoadPreview allRoadFromHere = w.TravelRules.PlanGrainRoadTrip(targetQuery: mixedTargetId, allowField: false);
            Assert.True(allRoadFromHere.CanSetOut);
            Assert.Null(w.StartOrRerouteMapTravel(allRoadFromHere, paused: true, playback: 16));
            Assert.DoesNotContain(w.Travel.RemainingLegs, l => FieldRoad.IsFieldRoad(l.Road));
            Assert.True(w.TravelRules.CanSwitchTravelMode);

            Assert.True(w.TravelRules.SetTravelMode(ChaosTravelMode.Wagon, out string? wagonErr));
            Assert.Null(wagonErr);
            Assert.Equal(ChaosTravelMode.Wagon, w.TravelRules.TravelMode);

            // While in Wagon mode, dispatching a stale mixed/field preview must also be refused.
            string? staleFieldDispatch = w.StartOrRerouteMapTravel(mixedPlan!, paused: true, playback: 16);
            Assert.NotNull(staleFieldDispatch);
            Assert.Contains("wagon", staleFieldDispatch, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(w.Travel.RemainingLegs, l => FieldRoad.IsFieldRoad(l.Road));

            // Switching back to On foot remains available on all-road itineraries.
            Assert.True(w.TravelRules.CanSwitchTravelMode);
            Assert.True(w.TravelRules.ToggleTravelMode(out string? footErr));
            Assert.Null(footErr);
            Assert.Equal(ChaosTravelMode.Foot, w.TravelRules.TravelMode);
        });
    }

    private static Vector3 FindDryFieldAwayFromRoads(ChaosLand land, ChaosValleyLayout layout, Vector3 near)
    {
        for (double dist = 120; dist <= 600; dist += 60)
        {
            for (int a = 0; a < 16; a++)
            {
                double ang = a * (Math.PI * 2.0 / 16.0);
                double x = near.X + Math.Cos(ang) * dist;
                double z = near.Z + Math.Sin(ang) * dist;
                ChaosColumn col = land.ColumnAt(x, z);
                if (!col.CanStandDry || col.Slope > 0.25) continue;
                if (land.Structures.HasStaticObstacleAt(x, col.StandY, z)) continue;
                if (layout.ProjectNetworkRoad(x, z, out _, out double roadDist, skipDestroyedBridges: false) is not null && roadDist < 40.0)
                    continue;
                return new Vector3((float)x, (float)col.StandY, (float)z);
            }
        }
        throw new InvalidOperationException("Could not find a dry open-country meadow near start.");
    }

    private static (double X, double Z) FindSeaPoint(ChaosLand land)
    {
        for (double z = -3900; z <= 3900; z += 400)
            for (double x = -3900; x <= 3900; x += 400)
            {
                ChaosColumn col = land.ColumnAt(x, z);
                if (col.IsUnderWater && col.WaterKind == ChaosWaterKind.Sea)
                    return (x, z);
            }
        throw new InvalidOperationException("No sea point found on valley.");
    }
}
