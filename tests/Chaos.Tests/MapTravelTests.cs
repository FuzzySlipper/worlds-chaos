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
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Headless real-Engine proofs for #13147 (Map travel C2b): choosing and following the grain road on the
/// 3D relief map using Rusty Worlds 0.1.109's shared RoadNetwork / RouteLeg / IRoutePolicy / RoadTravel API,
/// matching signposts identically across views, enforcing a 6 m clear approach, marking broken bridges only
/// after stopping there, preserving slow-ground and blocked landings with zero extra time, and unifying
/// pointer, keyboard, controller, and typed controls.
/// </summary>
public sealed class MapTravelTests(ITestOutputHelper output)
{
    private static readonly FpsInputFrame Still = TestCrossings.Still;

    private static void StepFrames(ChaosProduct game, ref ulong tick, int count, ReadOnlySpan<ProductInputEvent> firstFrameEvents = default)
    {
        for (int i = 0; i < count; i++)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
            game.Update(new ProductUpdate(facts, i == 0 ? firstFrameEvents : default));
        }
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

    private static void SendMapIntent(ChaosProduct game, ref ulong tick, string act, string? id = null, double? playback = null)
    {
        ProductInputEvent ev = new()
        {
            Kind = InputEventKind.DirectProductPayload,
            ValueKind = InputValueKind.ProductPayload,
            Intent = Encoding.UTF8.GetBytes("chaos.map"),
            PayloadContract = Encoding.UTF8.GetBytes("chaos.map.v1"),
            PayloadData = JsonSerializer.SerializeToUtf8Bytes(new ReliefMapRequest(act, id, 0, false, playback), ReliefMapJson.Default.ReliefMapRequest),
        };
        StepFrames(game, ref tick, 1, [ev]);
    }

    private static void SendTravelIntent(ChaosProduct game, ref ulong tick, string act, double? playback = null)
    {
        ProductInputEvent ev = new()
        {
            Kind = InputEventKind.DirectProductPayload,
            ValueKind = InputValueKind.ProductPayload,
            Intent = Encoding.UTF8.GetBytes("chaos.travel"),
            PayloadContract = Encoding.UTF8.GetBytes("chaos.travel.v1"),
            PayloadData = JsonSerializer.SerializeToUtf8Bytes(new TravelUiRequest(act, null, playback), TravelUiJson.Default.TravelUiRequest),
        };
        StepFrames(game, ref tick, 1, [ev]);
    }

    /// <summary>
    /// Compares the exact same trip started from the relief map vs from the signpost, verifies both views agree
    /// identically at the same moment (clock, metres, elapsed, distance, facing, bank, inventory), and proves
    /// a map trip ending at the primary bend matches a signpost trip manually halted at that exact metre
    /// on clock, stock, and wagon state.
    /// </summary>
    [Fact]
    public void Map_and_signpost_trips_match_across_views_and_bend_stop_matches_manual_halt()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            ulong tick = 0;

            // 1a. Start Northbank trip via relief map, advance 240 s, compare map view vs road strip view at the exact same moment.
            TravelViewSummary mapView;
            TravelViewSummary stripView;
            ulong mapGranary;
            double expectedSignpostEta;
            using (ChaosProduct mapGame = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                mapGame.Start();
                // Stand right beside Redgate's Northbank signpost so map and signpost start from the exact same roadhead.
                Vector3 postLocal = mapGame.World.Roster.InScene(ChaosMap.Redgate, mapGame.World.Layout.NorthbankPost.At.Feet);
                mapGame.Player.Place(postLocal, yawDegrees: 0, onFloor: true);
                mapGame.World.SyncPlayer(postLocal, 0, 0, false);

                expectedSignpostEta = mapGame.World.Layout.SignpostTravelSecondsAt(mapGame.World.Clock.Pace);
                Assert.True(mapGame.OpenReliefMap());
                GrainRoadPreview nbPreview = mapGame.World.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(nbPreview.OnGrainRoad);
                Assert.True(nbPreview.CanSetOut);
                Assert.Equal(0, nbPreview.ApproachMetres, 3);
                Assert.Equal(expectedSignpostEta, nbPreview.ExpectedWorldSeconds, 3);

                Assert.Null(mapGame.World.StartOrRerouteMapTravel(nbPreview));
                TravelStep mapStep = mapGame.World.Travel.Advance(240);
                Assert.Equal(Passing.GoesOn, mapStep.Outcome);
                Assert.Equal(240, mapStep.Elapsed, 3);

                Assert.True(mapGame.IsReliefMapOpen);
                mapView = mapGame.World.TravelRules.ReadSummary("now", "Fine", "")!;
                // Freeze at this exact moment and switch map <-> road strip via M: both views must read the exact same state.
                mapGame.World.Travel.Halt("compare views");
                TravelViewSummary mapPaused = mapGame.World.TravelRules.ReadSummary("now", "Fine", "")!;
                PressKey(mapGame, ref tick, KeyboardControl.KeyM);
                Assert.False(mapGame.IsReliefMapOpen);
                Assert.True(mapGame.World.Travel.IsActive);
                stripView = mapGame.World.TravelRules.ReadSummary("now", "Fine", "")!;
                PressKey(mapGame, ref tick, KeyboardControl.KeyM);
                Assert.True(mapGame.IsReliefMapOpen);
                TravelViewSummary mapReopened = mapGame.World.TravelRules.ReadSummary("now", "Fine", "")!;
                Assert.Equal(mapPaused.ClockNow, mapReopened.ClockNow, 3);
                Assert.Equal(mapPaused.Metres, mapReopened.Metres, 3);
                Assert.Equal(mapPaused.ElapsedSeconds, mapReopened.ElapsedSeconds, 3);
                mapGranary = mapGame.World.Convoy.InGranary;
            }

            // 1b. Same Northbank trip from the Redgate signpost: compare at the exact same 240 s moment.
            TravelViewSummary signView;
            ulong signGranary;
            using (ChaosProduct signGame = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                signGame.Start();
                Assert.Null(signGame.World.StartSignpostTravel(toNorthbank: true));
                TravelStep signStep = signGame.World.Travel.Advance(240);
                Assert.Equal(Passing.GoesOn, signStep.Outcome);
                Assert.Equal(240, signStep.Elapsed, 3);
                signView = signGame.World.TravelRules.ReadSummary("now", "Fine", "")!;
                signGranary = signGame.World.Convoy.InGranary;
            }

            Assert.Equal(mapView.ClockNow, stripView.ClockNow, 3);
            Assert.Equal(mapView.Metres, stripView.Metres, 3);
            Assert.Equal(mapView.FacingYawDegrees, stripView.FacingYawDegrees, 2);
            Assert.Equal(mapView.BankName, stripView.BankName);
            Assert.Equal(mapView.PackGrain, stripView.PackGrain);
            Assert.Equal(mapView.ElapsedSeconds, stripView.ElapsedSeconds, 3);
            Assert.Equal(mapView.ElapsedDistanceMetres, stripView.ElapsedDistanceMetres, 2);

            Assert.Equal(signView.ClockNow, mapView.ClockNow, 3);
            Assert.Equal(signView.Metres, mapView.Metres, 3);
            Assert.Equal(signView.FacingYawDegrees, mapView.FacingYawDegrees, 2);
            Assert.Equal(signView.BankName, mapView.BankName);
            Assert.Equal(signView.PackGrain, mapView.PackGrain);
            Assert.Equal(signGranary, mapGranary);

            // 2. Trip chosen on the map to the primary bend vs signpost trip halted by hand at that exact metre.
            double bendEta, bendMapClock, bendMapMetres;
            ulong bendMapPack, bendMapGranary, bendMapWagon;
            string bendMapConvoy;
            using (ChaosProduct bendMapGame = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                bendMapGame.Start();
                Vector3 postLocal = bendMapGame.World.Roster.InScene(ChaosMap.Redgate, bendMapGame.World.Layout.NorthbankPost.At.Feet);
                bendMapGame.Player.Place(postLocal, yawDegrees: 0, onFloor: true);
                bendMapGame.World.SyncPlayer(postLocal, 0, 0, false);

                ChartedBend bend = bendMapGame.World.ValleyMapBook.PrimaryGrainBend!.Value;
                GrainRoadPreview bendPreview = bendMapGame.World.TravelRules.PlanGrainRoadTrip(targetQuery: "bend");
                Assert.True(bendPreview.OnGrainRoad);
                Assert.True(bendPreview.CanSetOut);
                Assert.Equal(bend.AlongMetres, bendPreview.ToMetres, 2);
                bendEta = bendPreview.ExpectedWorldSeconds;

                Assert.Null(bendMapGame.World.StartOrRerouteMapTravel(bendPreview));
                bendMapGame.World.Travel.Advance(bendEta + 30);
                Assert.Equal(TravelPhase.Arrived, bendMapGame.World.Travel.Phase);
                bendMapClock = bendMapGame.World.Clock.Now;
                bendMapMetres = bendMapGame.World.Travel.Metres!.Value;
                bendMapPack = bendMapGame.World.PlayerGrain;
                bendMapGranary = bendMapGame.World.Convoy.InGranary;
                bendMapWagon = bendMapGame.World.Convoy.OnWagon;
                bendMapConvoy = bendMapGame.World.Convoy.StatusSummary;
            }

            using (ChaosProduct bendSignGame = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                bendSignGame.Start();
                Assert.Null(bendSignGame.World.StartSignpostTravel(toNorthbank: true));
                bendSignGame.World.Travel.Advance(bendEta);
                bendSignGame.World.Travel.Halt("manual halt at bend");
                Assert.Equal(TravelPhase.Paused, bendSignGame.World.Travel.Phase);

                Assert.Equal(bendSignGame.World.Clock.Now, bendMapClock, 3);
                Assert.Equal(bendSignGame.World.Travel.Metres!.Value, bendMapMetres, 2);
                Assert.Equal(bendSignGame.World.PlayerGrain, bendMapPack);
                Assert.Equal(bendSignGame.World.Convoy.InGranary, bendMapGranary);
                Assert.Equal(bendSignGame.World.Convoy.OnWagon, bendMapWagon);
                Assert.Equal(bendSignGame.World.Convoy.StatusSummary, bendMapConvoy);
            }

            output.WriteLine($"Bend stop vs manual halt matched at clock={bendMapClock:0.###}, metres={bendMapMetres:0.###}, wagon=\"{bendMapConvoy}\".");
        });
    }

    /// <summary>
    /// Verifies starting from the actual road underfoot halfway along the line: accepts up to 6 m clear approach
    /// (counting that distance in preview and actual trip), refuses farther than 6 m, refuses indoors or behind
    /// Redgate's stone wall, refuses off-road destinations (waiting for C3), and uses real direction & bank data
    /// both forward and back toward the signpost behind you.
    /// </summary>
    [Fact]
    public void Halfway_start_enforces_six_metre_clear_approach_refuses_walls_and_offroad_and_heads_both_ways()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            host.Call(_ => game.Start());

            // 1. Travel midway along the grain road (clear of towns and bridges) and step down onto real ground.
            double midMetres = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                double target = Math.Round(w.Layout.TravelGrainRoad.Length * 0.55);
                GrainRoadPreview toMid = w.TravelRules.PlanGrainRoadTrip(
                    targetWorldX: w.Layout.TravelGrainRoad.At(target).Feet.X,
                    targetWorldZ: w.Layout.TravelGrainRoad.At(target).Feet.Z,
                    targetLabel: "Mid-road");
                Assert.True(toMid.CanSetOut);
                Assert.Null(w.StartOrRerouteMapTravel(toMid));
                w.Travel.Advance(toMid.ExpectedWorldSeconds + 30);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                double m = w.Travel.Metres!.Value;
                Assert.Null(w.Travel.StepDown());
                return m;
            });
            TestCrossings.WaitForCrossing(host, game);

            // 2. Step 3 m sideways off the centerline (<= 6 m on clear dry ground): approach is counted in preview and trip!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Spot roadSpot = w.Layout.TravelGrainRoad.At(midMetres, RoadDirection.Forward);
                Vector3 fwd = Facing.Forward(roadSpot.Yaw);
                Vector3 side = new(-fwd.Z, 0, fwd.X);
                Vector3 off3 = roadSpot.Feet + side * 3.0f;
                off3.Y = (float)w.Land.ColumnAt(off3.X, off3.Z).SurfaceY;
                Vector3 off3Local = w.Roster.InScene(ChaosMap.Valley, off3);
                game.Player.Place(off3Local, yawDegrees: 0, onFloor: true);
                w.SyncPlayer(off3Local, 0, 0, false);

                // Preview back to Redgate (the signpost behind us) AND forward/backward to Northbank.
                GrainRoadPreview toRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                GrainRoadPreview toNorthbank = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(toRedgate.CanSetOut, $"Expected <= 6 m dry offset to allow heading back to Redgate, got: {toRedgate.Refusal}");
                Assert.True(toNorthbank.CanSetOut, $"Expected <= 6 m dry offset to allow heading to Northbank, got: {toNorthbank.Refusal}");
                Assert.InRange(toRedgate.ApproachMetres, 2.2, 3.6);
                Assert.True(toRedgate.StretchMetres > (w.Layout.TravelGrainRoad.Length - toRedgate.FromMetres) + 2.0,
                    "Approach distance must be counted as part of the trip rather than a free jump.");
                Assert.Equal(RoadDirection.Forward, toRedgate.Direction);
                Assert.Equal(RoadDirection.Backward, toNorthbank.Direction);

                // Road-only previewing of an open field or an off-road outpost (Millford on seed 7) refuses cleanly,
                // while foot mode (allowField: true) offers an across-country walk, and Winter Porte plans a road route!
                GrainRoadPreview fieldRoadOnly = w.TravelRules.PlanGrainRoadTrip(targetQuery: "field", allowField: false);
                Assert.False(fieldRoadOnly.OnGrainRoad);
                Assert.False(fieldRoadOnly.CanSetOut);
                GrainRoadPreview millfordRoadOnly = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford", allowField: false);
                Assert.False(millfordRoadOnly.OnGrainRoad);
                Assert.False(millfordRoadOnly.CanSetOut);
                GrainRoadPreview millfordFoot = w.TravelRules.PlanGrainRoadTrip(targetQuery: "millford");
                Assert.True(millfordFoot.CanSetOut, $"Millford across country refused: {millfordFoot.Refusal}");
                Assert.True(millfordFoot.IsFieldRoute);
                GrainRoadPreview portePrev = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte");
                Assert.True(portePrev.OnGrainRoad);
                Assert.True(portePrev.CanSetOut);
                Assert.True(portePrev.Legs is { Count: >= 2 });

                // Move 10 m sideways (> 6 m): road-only refuses with "Walk to the grain road first." and zero clock/pose change.
                double clockBefore = w.Clock.Now;
                Vector3 off10 = roadSpot.Feet + side * 10.0f;
                off10.Y = (float)w.Land.ColumnAt(off10.X, off10.Z).SurfaceY;
                Vector3 off10Local = w.Roster.InScene(ChaosMap.Valley, off10);
                game.Player.Place(off10Local, yawDegrees: 0, onFloor: true);
                w.SyncPlayer(off10Local, 0, 0, false);

                GrainRoadPreview tooFar = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate", allowField: false);
                Assert.False(tooFar.CanSetOut);
                Assert.Contains("Walk to the grain road", tooFar.Refusal);
                Assert.Equal(clockBefore, w.Clock.Now, 3);

                // Move 3 m off-road with a solid wall between player and the road: Walk.Walled refuses jumping through a wall onto the road!
                game.Player.Place(off3Local, yawDegrees: 0, onFloor: true);
                w.SyncPlayer(off3Local, 0, 0, false);
                Vector3 roadLocal = w.Roster.InScene(ChaosMap.Valley, roadSpot.Feet);
                Vector3 wallMid = 0.5f * (off3Local + roadLocal) + Vector3.UnitY * 1.1f;
                using (w.Boxes.Add([new Box(wallMid, new Vector3(1.0f, 2.2f, 1.0f), ChaosMap.Stone)]))
                {
                    GrainRoadPreview walled = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate", allowField: false);
                    Assert.False(walled.CanSetOut);
                    Assert.Contains("solid", walled.Refusal!, StringComparison.OrdinalIgnoreCase);
                }

                // Clear the wall and actually travel back to Redgate (the signpost behind us!), checking approach distance is recorded.
                GrainRoadPreview backPlan = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(backPlan.CanSetOut);
                Assert.Null(w.StartOrRerouteMapTravel(backPlan));
                w.Travel.Advance(backPlan.ExpectedWorldSeconds + 30);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(backPlan.StretchMetres, w.Travel.Distance, 1);
                Assert.Equal(backPlan.ExpectedWorldSeconds, w.Travel.Elapsed, 2);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 3. Inside the Watchhouse interior: refused cleanly.
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Spot watchhouseSpot = ChaosMap.WatchhouseExit.At;
                w.Roster.Send(w.Player, Whereabouts.At(watchhouseSpot));
                w.Roster.Step(w.Clock.Now);
                GrainRoadPreview indoors = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.False(indoors.CanSetOut);
                Assert.Contains("Watchhouse", indoors.Refusal);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    /// <summary>
    /// Full journey proof from #13147: select trip on relief map, accelerate playback without changing Clock.Pace,
    /// stop midway before a bend, browse the paused map (0 movement / 0 time), save &amp; reload, wait in place,
    /// turn back, step down with slow ground, and walk in first person with restored control focus and facing while
    /// the same grain wagon continues.
    /// </summary>
    [Fact]
    public void Stop_before_bend_save_reload_turn_wait_step_down_and_walk_keeps_focus_and_facing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        using InMemorySaveStore store = new();
        ChaosProduct game = host.Call(engine =>
        {
            ChaosProduct created = new(engine, loadsIn: 2, saveStore: store);
            created.Start();
            return created;
        });
        try
        {
            ulong tick = 0;
            double paceBefore = host.Call(_ => game.World.Clock.Pace);
            ChartedBend bend = host.Call(_ => game.World.ValleyMapBook.PrimaryGrainBend!.Value);

            // 1. Open relief map at Redgate, pick Northbank, set out with Enter, accelerate to 16× (Clock.Pace stays fixed!).
            (double savedClock, double savedMetres, double savedElapsed, double savedDistance) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(game.OpenReliefMap());
                Assert.True(game.ReliefMap.TryPickNamed("northbank", focusCamera: false, out SurveyedPlace? pickedNb));
                Assert.NotNull(pickedNb);
                PressKey(game, ref tick, KeyboardControl.Enter);
                Assert.True(w.Travel.IsActive);
                Assert.True(game.IsReliefMapOpen);

                PressKey(game, ref tick, KeyboardControl.Digit3); // 16× playback
                Assert.Equal(16, w.Travel.Playback);
                Assert.Equal(paceBefore, w.Clock.Pace);

                // Travel partway toward the bend, stopping cleanly BEFORE reaching the bend.
                double beforeBend = Math.Max(40.0, (w.Layout.TravelGrainRoad.Length - bend.AlongMetres - 120.0) / w.Layout.TravelSpeedAt(w.Clock.Pace));
                w.Travel.Advance(beforeBend);
                PressKey(game, ref tick, KeyboardControl.Space); // Pause on map
                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                Assert.True(w.Travel.Metres!.Value > bend.AlongMetres, "Must be stopped before the bend.");

                // Browse paused map (pan + zoom + pick): clock and traveller metres MUST NOT move!
                double clockFrozen = w.Clock.Now;
                double metresFrozen = w.Travel.Metres!.Value;
                game.ReliefMap.Camera.PanByWorldMetres(180, -140);
                StepFrames(game, ref tick, 20);
                Assert.Equal(clockFrozen, w.Clock.Now, 3);
                Assert.Equal(metresFrozen, w.Travel.Metres!.Value, 3);

                // Road travel + relief map is a safe saveable moment (quit-save works cleanly without data loss).
                Assert.Null(game.Saves.Autosave.NotNow);

                return (w.Clock.Now, w.Travel.Metres!.Value, w.Travel.Elapsed, w.Travel.Distance);
            });

            // 2. Quit cleanly while paused on the relief map (writes real quit save) and resume from store.
            host.Call(_ => game.Shutdown());
            game = host.Call(engine =>
            {
                ChaosProduct reloaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false, loadsIn: 2);
                reloaded.Start();
                return reloaded;
            });

            (double stepDownClock, float roadYawDeg, Vector3 expectedValley) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Null(game.Saves.Lost);
                Assert.True(w.Travel.IsActive);
                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                Assert.Equal(savedClock, w.Clock.Now, 3);
                Assert.Equal(savedMetres, w.Travel.Metres!.Value, 3);
                Assert.Equal(savedElapsed, w.Travel.Elapsed, 3);
                Assert.Equal(savedDistance, w.Travel.Distance, 2);
                Assert.Equal(paceBefore, w.Clock.Pace);

                Assert.True(game.OpenReliefMap());

                // 3. Intentionally Wait (T) for 30 s: clock advances, metres stay pinned!
                PressKey(game, ref tick, KeyboardControl.KeyT);
                Assert.Equal(TravelPhase.Waiting, w.Travel.Phase);
                double waitStartClock = w.Clock.Now;
                Assert.True(waitStartClock >= savedClock);
                Assert.Equal(savedMetres, w.Travel.Metres!.Value, 3);
                w.Travel.Advance(30);
                Assert.Equal(waitStartClock + 30, w.Clock.Now, 3);
                Assert.Equal(savedMetres, w.Travel.Metres!.Value, 3);

                // 4. Turn back (U) toward Redgate and travel 25 s, then Stand here (L)!
                PressKey(game, ref tick, KeyboardControl.KeyU);
                Assert.Equal(RoadDirection.Forward, w.Travel.Course!.Value.Direction);
                w.Travel.Resume();
                w.Travel.Advance(25);
                Assert.True(w.Travel.Metres!.Value > savedMetres + 20.0);
                PressKey(game, ref tick, KeyboardControl.Space); // Pause
                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);

                double clockAtStop = w.Clock.Now;
                float expectedYaw = w.PlayerYawDegrees;
                Vector3 valleyAtStop = w.PlayerValleyWorldFeet();

                PressKey(game, ref tick, KeyboardControl.KeyL); // Stand here
                Assert.True(w.Travel.IsSteppingDown);
                Assert.True(w.Travel.HoldsLoading);
                Assert.Equal("ground that is loading", game.Saves.Autosave.NotNow);
                return (clockAtStop, expectedYaw, valleyAtStop);
            });

            // Wait for slow-ground step-down: world clock MUST NOT tick during loading!
            TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(stepDownClock, game.World.Clock.Now, 0.001));

            // 5. Verify relief map closed, player stands at exact stop with matching facing, and walking forward works!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(game.IsReliefMapOpen);
                Assert.False(w.Travel.IsActive);
                Assert.Equal(stepDownClock, w.Clock.Now, 0.001);

                Vector3 landed = w.PlayerValleyWorldFeet();
                Assert.True(Vector2.Distance(new(landed.X, landed.Z), new(expectedValley.X, expectedValley.Z)) < 1.5f,
                    $"Landed at {landed}, expected near {expectedValley}.");

                float yawDiff = MathF.Abs(((w.PlayerYawDegrees - roadYawDeg + 540f) % 360f) - 180f);
                Assert.True(yawDiff < 5f, $"Expected road facing {roadYawDeg:0.0}°, got {w.PlayerYawDegrees:0.0}°.");

                // Walk forward in first person: verifies control focus is restored cleanly after closing map!
                Vector3 startFeet = game.Player.Feet;
                FpsInputFrame walkForward = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
                for (int i = 0; i < 30; i++) game.Step(walkForward, 1f / 60f);
                float walked = Vector2.Distance(new(startFeet.X, startFeet.Z), new(game.Player.Feet.X, game.Player.Feet.Z));
                Assert.True(walked > 0.5f, $"Player should walk freely after stepping down from map (moved {walked:0.00} m).");

                // The same grain wagon journey still exists on the clock (never duplicated or reset).
                Assert.True(w.Convoy.Delivered || w.Convoy.Way is not null);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    /// <summary>
    /// Broken bridge proof: before discovery, the relief map preview and dispatches MUST NOT reveal the broken
    /// crossing; after stopping on the dry bank, the bridge is marked as last seen (persisting across an
    /// out-of-sight repair and reload until physically revisited), retreating to Redgate stays clear, and the
    /// same grain wagon stops on its own Northbank dry bank and continues after repair.
    /// </summary>
    [Fact]
    public void Broken_crossing_never_leaks_before_discovery_marks_after_stop_and_persists_across_unseen_repair()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            double intactEta = host.Call(_ =>
            {
                game.Start();
                return game.World.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank").ExpectedWorldSeconds;
            });

            // Break Bridge #2 unseen from Redgate!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                w.DestroyBridge(2);
                Assert.True(w.Land.IsBridgeDestroyed(2));

                // Open relief map BEFORE encountering Bridge #2: zero leak in preview or dispatches!
                Assert.True(game.OpenReliefMap());
                GrainRoadPreview blindPreview = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(blindPreview.CanSetOut);
                Assert.False(blindPreview.HasKnownBlocker, "Unseen broken bridge must never leak into map preview.");
                Assert.Null(blindPreview.KnownBlockNotice);
                Assert.Equal(intactEta, blindPreview.ExpectedWorldSeconds, 3);
                Assert.Empty(w.TravelRules.KnownBlockedBridges);
                Assert.DoesNotContain(game.ReliefMap.Intel.DatedReports, r => r.Summary.Contains("broken", StringComparison.OrdinalIgnoreCase));

                // Set out from the relief map toward Northbank: stops on the Redgate dry bank of Bridge #2!
                Assert.Null(w.StartOrRerouteMapTravel(blindPreview));
                w.Travel.Advance(intactEta + 60);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.Equal(ChaosValleyLayout.BridgeSouthGateName(2), w.Travel.Held?.By);

                // After stopping: Bridge #2 is now recorded and marked on the map, and new preview toward Northbank knows!
                Assert.True(w.TravelRules.KnownBlockedBridges.ContainsKey(2));
                string inspect = game.InspectReliefMap();
                Assert.Contains("Redgate dry bank of Bridge #2", inspect);
                Assert.Contains(game.ReliefMap.Intel.DatedReports, r => r.Summary.Contains("Bridge #2 found broken", StringComparison.Ordinal));

                GrainRoadPreview awareNorth = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(awareNorth.HasKnownBlocker);
                Assert.Contains("Bridge #2", awareNorth.KnownBlockNotice);

                // Retreating to Redgate (the signpost behind us) has NO known blocker!
                GrainRoadPreview retreatRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(retreatRedgate.CanSetOut);
                Assert.False(retreatRedgate.HasKnownBlocker);

                // The grain wagon stopped on its own Northbank dry bank of Bridge #2.
                Assert.NotNull(w.Convoy.Way);
                Assert.Equal(ChaosValleyLayout.BridgeGateName(2), w.Convoy.Way!.Held?.By);

                // Move back 100 m toward Redgate and have Bridge #2 repaired OUT OF SIGHT: mark stays as last seen!
                w.Travel.Reverse(resume: true);
                w.Travel.Advance(80);
                w.Travel.Halt("camp");
                w.RestoreBridge(2);
                Assert.False(w.Land.IsBridgeDestroyed(2));
                Assert.True(w.TravelRules.KnownBlockedBridges.ContainsKey(2),
                    "Out-of-sight repair must not clear the player's last-seen broken-bridge mark.");
            });

            // Save & reload: last-seen Bridge #2 mark survives reload, and crossing the repaired bridge clears it!
            string savedJson = host.Call(_ => game.World.SaveJson());
            host.Call(_ => game.Dispose());
            game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(savedJson), loadsIn: 2));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.TravelRules.KnownBlockedBridges.ContainsKey(2));
                GrainRoadPreview stillRemembers = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(stillRemembers.HasKnownBlocker);

                // Player chooses to test Northbank anyway: physical reality crosses repaired Bridge #2 and clears the stale mark!
                Assert.Null(w.StartOrRerouteMapTravel(stillRemembers));
                TestCrossings.AdvancePassingMeetings(w, stillRemembers.ExpectedWorldSeconds + 60);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.False(w.TravelRules.KnownBlockedBridges.ContainsKey(2),
                    "Crossing the repaired bridge must clear the stale last-seen mark.");
                // And the same wagon resumed and delivered to Redgate!
                Assert.True(w.Convoy.Delivered || w.Convoy.Returning);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    /// <summary>
    /// Proves that a blocked landing from the relief map (with slow ground loadsIn: 3) holds world time,
    /// keeps the relief map open at the exact stopped metre without snapping back to a signpost, and succeeds
    /// on retry with zero extra time charged.
    /// </summary>
    [Fact]
    public void Blocked_landing_from_relief_map_keeps_spot_and_retries_with_zero_extra_time()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 3));
        try
        {
            (double stoppedClock, double stoppedMetres, Spot targetSpot) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(game.OpenReliefMap());
                GrainRoadPreview plan = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.Null(w.StartOrRerouteMapTravel(plan));
                w.Travel.Advance(45);
                w.Travel.Halt("paused before landing");
                return (w.Clock.Now, w.Travel.Metres!.Value, w.Travel.Where());
            });

            IDisposable barrier = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Vector3 valley = w.Atlas.In(ChaosMap.Valley, targetSpot).Feet;
                w.PrepareOrigin(targetSpot, countAsRebase: false);
                (long ox, long oz) = w.CurrentOrigin;
                Vector3 localCenter = new(valley.X - ox, valley.Y + 0.7f, valley.Z - oz);
                IDisposable block = w.Boxes.Add([new Box(localCenter, new Vector3(12, 1.4f, 12), ChaosMap.Stone)]);
                game.StepDownFromMap();
                Assert.True(w.Travel.IsSteppingDown);
                Assert.True(game.IsReliefMapOpen);
                return block;
            });

            TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(stoppedClock, game.World.Clock.Now, 0.001));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(game.IsReliefMapOpen, "Failed landing must keep the relief map open so the player can retry, wait, or turn back.");
                Assert.True(w.Travel.IsActive);
                Assert.Equal(TripOutcome.NoRoom, w.Travel.LastLanding?.How);
                Assert.Equal(stoppedClock, w.Clock.Now, 0.001);
                Assert.Equal(stoppedMetres, w.Travel.Metres!.Value, 3);
                barrier.Dispose();

                // Retry standing here from the relief map: 0 extra time charged!
                game.StepDownFromMap();
                Assert.True(w.Travel.IsSteppingDown);
            });

            TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(stoppedClock, game.World.Clock.Now, 0.001));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(game.IsReliefMapOpen);
                Assert.False(w.Travel.IsActive);
                Assert.Equal(stoppedClock, w.Clock.Now, 0.001);
                Assert.Equal(1, w.TravelRules.SteppedDownCount);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    /// <summary>
    /// Verifies pointer/UI payloads, keyboard, controller D-pad focus + A/B/View, and typed commands all drive
    /// the same relief map travel state, that Esc never ends or resumes a trip, that M toggles cleanly between
    /// map and road strip, and that playback presets never alter Clock.Pace.
    /// </summary>
    [Fact]
    public void Pointer_keyboard_controller_and_typed_controls_share_state_and_esc_never_ends_or_resumes()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            ChaosWorld w = game.World;
            double initialPace = w.Clock.Pace;

            // 1. Typed preview leaves clock and player untouched.
            double clock0 = w.Clock.Now;
            string previewText = game.PreviewMapTravel("northbank");
            Assert.Contains("onRoad=True", previewText);
            Assert.Contains("canSetOut=True", previewText);
            Assert.Equal(clock0, w.Clock.Now, 3);
            Assert.False(w.Travel.IsActive);

            // 2. Pointer/UI intent opens and starts trip via picked label + "set-out".
            Assert.True(game.OpenReliefMap());
            SendMapIntent(game, ref tick, "pick", id: "northbank");
            Assert.Equal("northbank", game.ReliefMap.PickedPlace?.PlaceId);
            SendMapIntent(game, ref tick, "set-out");
            Assert.True(w.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);

            // 3. Keyboard Space pauses, Esc clears pin first then switches to road strip WITHOUT resuming or ending trip!
            PressKey(game, ref tick, KeyboardControl.Space);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            PressKey(game, ref tick, KeyboardControl.Escape); // clears northbank pick
            Assert.Null(game.ReliefMap.PickedPlace);
            Assert.True(game.IsReliefMapOpen);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);

            PressKey(game, ref tick, KeyboardControl.Escape); // switches to road strip without resuming or ending!
            Assert.False(game.IsReliefMapOpen);
            Assert.True(w.Travel.IsActive);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);

            // 4. Road strip UI intent "map" reopens relief map; M toggles back and forth cleanly.
            SendTravelIntent(game, ref tick, "map");
            Assert.True(game.IsReliefMapOpen);
            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.False(game.IsReliefMapOpen);
            PressPad(game, ref tick, ControllerButton.Button8); // Controller View opens relief map
            Assert.True(game.IsReliefMapOpen);

            // 5. Controller A toggles Resume/Pause when no HUD button focused; D-pad navigates buttons cleanly.
            PressPad(game, ref tick, ControllerButton.Button0); // A -> Resume
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            PressPad(game, ref tick, ControllerButton.Button0); // A -> Pause
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);

            // D-pad Right focuses first button ("resume"), D-pad Right again focuses "wait", A activates Wait!
            PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("resume", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("wait", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button0); // A -> Wait
            Assert.Equal(TravelPhase.Waiting, w.Travel.Phase);

            // D-pad Right -> "reverse", D-pad Right -> "speed:1", ... -> "speed:60", A sets playback 60× (Clock.Pace unchanged!).
            PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("reverse", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button15); // speed:1
            PressPad(game, ref tick, ControllerButton.Button15); // speed:4
            PressPad(game, ref tick, ControllerButton.Button15); // speed:16
            PressPad(game, ref tick, ControllerButton.Button15); // speed:60
            Assert.Equal("speed:60", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button0);
            Assert.Equal(60, w.Travel.Playback);
            Assert.Equal(initialPace, w.Clock.Pace);

            // D-pad Right -> "step-down" then "pick-center" are reachable via controller focus (never Start!).
            PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("step-down", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("pick-center", game.ReliefMapFocusedAction);

            // 6. R13147-1: Paused active trip can pick & reroute via BOTH keyboard (P / Enter) and controller ("pick-center" + "set-out") without advancing during selection!
            PressPad(game, ref tick, ControllerButton.Button13); // clear focus
            Assert.Null(game.ReliefMapFocusedAction);
            PressKey(game, ref tick, KeyboardControl.Space); // pause Waiting
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            game.ReliefMap.ClearPick();
            Assert.Null(game.ReliefMap.PickedPlace);

            ChartedBend bend = w.ValleyMapBook.PrimaryGrainBend!.Value;
            Spot bendSpot = w.Layout.TravelGrainRoad.At(bend.AlongMetres);
            double frozenClock = w.Clock.Now;
            double frozenMetres = w.Travel.Metres!.Value;
            game.ReliefMap.Camera.Recenter(bendSpot.Feet.X, bendSpot.Feet.Z);

            // Keyboard P picks the bend under the camera reticle while paused without advancing clock or metres.
            PressKey(game, ref tick, KeyboardControl.KeyP);
            Assert.NotNull(game.ReliefMap.PickedPlace);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            Assert.Equal(frozenClock, w.Clock.Now, 3);
            Assert.Equal(frozenMetres, w.Travel.Metres!.Value, 3);
            GrainRoadPreview? bendPreview = ChaosReliefMapUi.PreviewForPicked(w, game.ReliefMap);
            Assert.NotNull(bendPreview);
            Assert.True(bendPreview!.OnGrainRoad);
            Assert.True(bendPreview.CanSetOut);

            // Clearing pin and pressing Enter with no pin also picks under the reticle without advancing; pressing Enter again reroutes!
            PressKey(game, ref tick, KeyboardControl.Escape);
            Assert.Null(game.ReliefMap.PickedPlace);
            PressKey(game, ref tick, KeyboardControl.Enter);
            Assert.NotNull(game.ReliefMap.PickedPlace);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            Assert.Equal(frozenClock, w.Clock.Now, 3);
            Assert.Equal(frozenMetres, w.Travel.Metres!.Value, 3);
            PressKey(game, ref tick, KeyboardControl.Enter);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            TravelViewSummary bendSummary = w.TravelRules.ReadSummary("now", "Fine", "")!;
            Assert.True(Math.Abs(bendSummary.TargetMetres - bend.AlongMetres) <= 25.0,
                $"Expected reroute destination near bend {bend.AlongMetres:0.##}, got {bendSummary.TargetMetres:0.##}.");

            // Controller path: pause, clear pin, pan to Northbank, focus "pick-center" with D-pad & press A (0 advance), then focus "set-out" & press A to reroute!
            PressKey(game, ref tick, KeyboardControl.Space);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            PressPad(game, ref tick, ControllerButton.Button2); // X clears pin
            Assert.Null(game.ReliefMap.PickedPlace);
            double padFrozenClock = w.Clock.Now;
            double padFrozenMetres = w.Travel.Metres!.Value;
            game.ReliefMap.Camera.Recenter(w.Land.Northbank.X, w.Land.Northbank.Z);

            for (int i = 0; i < 16 && game.ReliefMapFocusedAction != "pick-center"; i++)
                PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("pick-center", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button0); // A activates pick-center
            Assert.NotNull(game.ReliefMap.PickedPlace);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            Assert.Equal(padFrozenClock, w.Clock.Now, 3);
            Assert.Equal(padFrozenMetres, w.Travel.Metres!.Value, 3);

            for (int i = 0; i < 16 && game.ReliefMapFocusedAction != "set-out"; i++)
                PressPad(game, ref tick, ControllerButton.Button15);
            Assert.Equal("set-out", game.ReliefMapFocusedAction);
            PressPad(game, ref tick, ControllerButton.Button0); // A activates set-out
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            TravelViewSummary nbSummary = w.TravelRules.ReadSummary("now", "Fine", "")!;
            Assert.True(nbSummary.TargetMetres <= 15.0,
                $"Expected controller reroute destination near Northbank (0 m), got {nbSummary.TargetMetres:0.##}.");

            // D-pad Down clears focus back to map reticle; typed command reverses and halts cleanly.
            PressPad(game, ref tick, ControllerButton.Button13);
            Assert.Null(game.ReliefMapFocusedAction);
            string rev = game.ReverseTravel(resume: false);
            Assert.Contains("dir=Forward", rev);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
        });
    }

    /// <summary>
    /// R13147-2 proof: standing on an in-town stretch of the grain road (such as Northbank local (0, 0, 10),
    /// 16 m down the road from z = -6, after stepping down there) uses actual road projection instead of resetting
    /// to metre 0, allowing travel in BOTH directions without falsely refusing Northbank or double-charging metres.
    /// </summary>
    [Fact]
    public void In_town_road_start_uses_actual_projection_in_both_directions_after_stepping_down()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            // 1. Default Redgate spawn (local 0,0,0) lies ~6.5 m west of the Redgate roadhead: uses actual projection!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                game.Start();
                Assert.Equal(ChaosMap.Redgate, w.PlayerSpot.Place);
                GrainRoadPreview fromSpawn = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(fromSpawn.CanSetOut);
                Assert.True(fromSpawn.FromMetres < w.Layout.TravelGrainRoad.Length - 2.0,
                    $"Redgate spawn should project to its actual in-town road metre, got {fromSpawn.FromMetres:0.##} vs {w.Layout.TravelGrainRoad.Length:0.##}.");

                // Travel to 16 m inside Northbank (Northbank local (0, 0, 10)) and step down there!
                Assert.Null(w.StartSignpostTravel(toNorthbank: true));
                double toInTownMetre = (w.Layout.TravelGrainRoad.Length - 16.0) / w.Layout.TravelSpeedAt(w.Clock.Pace);
                TestCrossings.AdvancePassingMeetings(w, toInTownMetre);
                w.Travel.Halt("stop in-town Northbank");
                Assert.Equal(16.0, w.Travel.Metres!.Value, 0.5);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 2. Standing on foot at 16 m inside Northbank bounds: BOTH directions use actual projection (~16 m)!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Assert.Equal(ChaosMap.Northbank, w.PlayerSpot.Place);
                double roadLen = w.Layout.TravelGrainRoad.Length;

                GrainRoadPreview toNorthbank = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(toNorthbank.CanSetOut, $"Northbank must not be refused as already reached from 16 m: {toNorthbank.Refusal}");
                Assert.Equal(RoadDirection.Backward, toNorthbank.Direction);
                Assert.InRange(toNorthbank.FromMetres, 14.0, 18.0);
                Assert.Equal(0.0, toNorthbank.ToMetres, 2);
                Assert.InRange(toNorthbank.StretchMetres, 14.0, 18.5);

                GrainRoadPreview toRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(toRedgate.CanSetOut);
                Assert.Equal(RoadDirection.Forward, toRedgate.Direction);
                Assert.InRange(toRedgate.FromMetres, 14.0, 18.0);
                Assert.Equal(roadLen, toRedgate.ToMetres, 2);
                Assert.InRange(toRedgate.StretchMetres, roadLen - 18.5, roadLen - 13.5);

                // Actually set out toward Redgate from 16 m: starts from ~16 m and advances forward without jumping back to 0!
                Assert.Null(w.StartOrRerouteMapTravel(toRedgate));
                Assert.InRange(w.Travel.Metres!.Value, 14.0, 18.0);
                w.Travel.Advance(10);
                Assert.True(w.Travel.Metres!.Value > 24.0, $"Expected forward progress from ~16 m, got {w.Travel.Metres!.Value:0.##}.");
                w.Travel.Halt("done forward");
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 3. Place at Northbank's in-town road at 16 m (rotated local (0, 0, 10)), verify heading BACK to Northbank arrives at 0 m!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Spot nb16Spot = w.Layout.TravelGrainRoad.At(16.0);
                Vector3 nb16Local = game.Country.JumpToWorld(nb16Spot.Feet.X, nb16Spot.Feet.Z);
                game.Player.Place(nb16Local, yawDegrees: 0, onFloor: true);
                w.SyncCubeGroundAfterJump(game.Country, nb16Local, 0f);
                Assert.Equal(ChaosMap.Northbank, w.PlayerSpot.Place);

                GrainRoadPreview backToNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(backToNb.CanSetOut, $"Refusal: {backToNb.Refusal}");
                Assert.Equal(16.0, backToNb.FromMetres, 1.0);
                Assert.Equal(RoadDirection.Backward, backToNb.Direction);
                Assert.Null(w.StartOrRerouteMapTravel(backToNb));
                w.Travel.Advance(backToNb.ExpectedWorldSeconds + 5);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(0.0, w.Travel.Metres!.Value, 2);
                Assert.Equal(backToNb.StretchMetres, w.Travel.Distance, 1.0);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    /// <summary>
    /// R13147-3 proof: starting on foot between a dry-bank bridge checkpoint (StartAlongRoad - 2 m / EndAlongRoad + 2 m)
    /// and a broken bridge deck — or between Redgate's West Gate checkpoint and the shut gate leaf — preserves the physical
    /// approach side so travel toward the obstacle stops cleanly at its checkpoint (never bypassing it), retreat away
    /// remains unobstructed, and unseen distant breaks are never leaked into previews.
    /// </summary>
    [Fact]
    public void On_foot_restart_between_checkpoint_and_broken_bridge_or_shut_gate_stops_toward_obstacle_and_retreats_cleanly()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            // 1. Destroy Bridge #2 (and Bridge #1 as a distant unseen break) without the player having seen either.
            ChaosBridgeCrossing br2 = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                game.Start();
                w.DestroyBridge(2);
                if (w.Land.Bridges.Count >= 1 && w.Land.Bridges[0].Index != 2)
                    w.DestroyBridge(w.Land.Bridges[0].Index);
                return w.Land.Bridges.First(b => b.Index == 2);
            });

            // Helper to place the player on foot at an exact grain-road metre with live ground resident.
            void PlaceOnFootAt(double along)
            {
                host.Call(_ =>
                {
                    ChaosWorld w = game.World;
                    Spot s = w.Layout.TravelGrainRoad.At(along);
                    Vector3 feet = game.Country.JumpToWorld(s.Feet.X, s.Feet.Z);
                    game.Player.Place(feet, yawDegrees: 0, onFloor: true);
                    w.SyncCubeGroundAfterJump(game.Country, feet, 0f);
                });
            }

            // 1a. North dry buffer of broken Bridge #2: StartAlongRoad - 1.75 m (0.25 m past bridge-2-north!).
            PlaceOnFootAt(br2.StartAlongRoad - 1.75);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview intoBroken = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(intoBroken.CanSetOut, $"North buffer refusal: {intoBroken.Refusal}");
                Assert.False(intoBroken.HasKnownBlocker, "Preview must not leak undiscovered Bridge #2 or distant breaks.");
                Assert.Null(w.StartOrRerouteMapTravel(intoBroken));
                w.Travel.Advance(60);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.Equal(ChaosValleyLayout.BridgeNorthGateName(2), w.Travel.Held?.By);
                Assert.True(w.Travel.Metres!.Value <= br2.StartAlongRoad - 1.99,
                    $"Must stop on north dry bank before broken Bridge #2, got metre {w.Travel.Metres!.Value:0.##}.");
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // Retreat away from Bridge #2 toward Northbank from StartAlongRoad - 1.75 m stays unobstructed!
            PlaceOnFootAt(br2.StartAlongRoad - 1.75);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview retreatNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(retreatNb.CanSetOut);
                Assert.False(retreatNb.HasKnownBlocker);
                Assert.Null(w.StartOrRerouteMapTravel(retreatNb));
                w.Travel.Advance(30);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                Assert.True(w.Travel.Metres!.Value < br2.StartAlongRoad - 25.0);
                w.Travel.Halt("retreated");
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 1b. South dry buffer of broken Bridge #2: EndAlongRoad + 1.75 m (0.25 m past bridge-2-south!).
            PlaceOnFootAt(br2.EndAlongRoad + 1.75);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview intoBrokenBack = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(intoBrokenBack.CanSetOut);
                Assert.Null(w.StartOrRerouteMapTravel(intoBrokenBack));
                w.Travel.Advance(60);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.Equal(ChaosValleyLayout.BridgeSouthGateName(2), w.Travel.Held?.By);
                Assert.True(w.Travel.Metres!.Value >= br2.EndAlongRoad + 1.99,
                    $"Must stop on south dry bank before broken Bridge #2, got metre {w.Travel.Metres!.Value:0.##}.");
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // Retreat away from Bridge #2 toward Redgate from EndAlongRoad + 1.75 m stays unobstructed!
            PlaceOnFootAt(br2.EndAlongRoad + 1.75);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview retreatRg = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(retreatRg.CanSetOut);
                Assert.False(retreatRg.HasKnownBlocker);
                Assert.Null(w.StartOrRerouteMapTravel(retreatRg));
                w.Travel.Advance(30);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                Assert.True(w.Travel.Metres!.Value > br2.EndAlongRoad + 25.0);
                w.Travel.Halt("retreated");
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 2. Shut Redgate's West Gate: stand between outside checkpoint and shut leaf (and inside leaf vs inside checkpoint).
            (double wgOut, double wgIn) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                w.Convoy.SetGate(shut: true);
                return (w.Layout.WestGateOutsideMetres, w.Layout.WestGateInsideMetres);
            });

            // 2a. Outside shut West Gate leaf (wgOut + 0.4 m): heading into Redgate stops at WestGateOutsideId; retreating Northbank goes freely!
            PlaceOnFootAt(wgOut + 0.4);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview intoShutGate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(intoShutGate.CanSetOut);
                Assert.False(intoShutGate.HasKnownBlocker, "Undiscovered shut West Gate must not leak into preview.");
                Assert.Null(w.StartOrRerouteMapTravel(intoShutGate));
                w.Travel.Advance(60);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.Equal(ChaosMap.WestGateOutsideId, w.Travel.Held?.By);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            PlaceOnFootAt(wgOut + 0.4);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview retreatOutside = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(retreatOutside.CanSetOut);
                Assert.Null(w.StartOrRerouteMapTravel(retreatOutside));
                w.Travel.Advance(20);
                Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                Assert.True(w.Travel.Metres!.Value < wgOut - 15.0);
                w.Travel.Halt("retreated");
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 2b. Inside shut West Gate leaf (wgIn - 0.4 m): heading toward Northbank stops at WestGateInsideId; retreating into Redgate arrives cleanly!
            PlaceOnFootAt(wgIn - 0.4);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview outThroughShutGate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
                Assert.True(outThroughShutGate.CanSetOut);
                Assert.Null(w.StartOrRerouteMapTravel(outThroughShutGate));
                w.Travel.Advance(60);
                Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
                Assert.Equal(ChaosMap.WestGateInsideId, w.Travel.Held?.By);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            PlaceOnFootAt(wgIn - 0.4);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                GrainRoadPreview retreatInside = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(retreatInside.CanSetOut);
                Assert.False(retreatInside.HasKnownBlocker);
                Assert.Null(w.StartOrRerouteMapTravel(retreatInside));
                w.Travel.Advance(60);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(w.Layout.TravelGrainRoad.Length, w.Travel.Metres!.Value, 2);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Relief_map_clears_stale_departure_status_on_arrival_without_clobbering_newer_picks()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                game.Start();
                game.OpenReliefMap();
                Assert.True(w.IsReliefMapOpen);

                void StepUntilArrived()
                {
                    for (int i = 0; i < 1200 && !w.Travel.HasArrived; i++)
                    {
                        if (w.Meetings.Pass() && !w.Travel.HasArrived && w.Travel.Phase == TravelPhase.Paused)
                            w.Travel.Resume();
                        game.Step(default, 0.25f);
                    }
                }

                // 1. Setting out toward Ashvale sets "Bound for Ashvale." on the Survey & Dispatches slate.
                game.StartMapTravel("ashvale", paused: false, playback: 120);
                Assert.Equal("Bound for Ashvale.", game.ReliefMap!.StatusMessage);

                // 2. Arriving while "Bound for Ashvale." is still the active status clears it.
                StepUntilArrived();
                Assert.True(w.Travel.HasArrived);
                Assert.Equal("", game.ReliefMap!.StatusMessage);

                // 3. Starting another trip and picking a different place before arrival leaves the pick status intact.
                game.StartMapTravel("redgate", paused: false, playback: 120);
                Assert.Equal("Bound for Redgate.", game.ReliefMap!.StatusMessage);
                Assert.True(game.ReliefMap!.TryPickNamed("northbank", focusCamera: false, out SurveyedPlace? picked));
                Assert.NotNull(picked);
                string pickedStatus = game.ReliefMap!.StatusMessage;
                Assert.StartsWith("Picked Northbank", pickedStatus);

                StepUntilArrived();
                Assert.True(w.Travel.HasArrived);
                Assert.Equal(pickedStatus, game.ReliefMap!.StatusMessage);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }
}
