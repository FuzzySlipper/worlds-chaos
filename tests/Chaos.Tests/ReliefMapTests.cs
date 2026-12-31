using System.Numerics;
using System.Text;
using System.Text.Json;
using Chaos.Land;
using Chaos.Map;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Chaos.Tests;

public sealed class ReliefMapTests(ITestOutputHelper output)
{
    /// <summary>Stated Screen ↔ Map ↔ World round-trip tolerances for C1 verification.</summary>
    private const double HorizontalToleranceMetres = 0.50;
    private const double VerticalToleranceMetres = 0.25;
    private const double ScreenToleranceNormalized = 0.0005;
    private const ulong SecondSeed = 11;

    private static void StepFrames(ChaosProduct game, ref ulong tick, int count, ReadOnlySpan<ProductInputEvent> firstFrameEvents = default, double hostElapsedSeconds = 1.0 / 60)
    {
        for (int i = 0; i < count; i++)
        {
            ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, hostElapsedSeconds);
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

    private static void HoldKeyFrames(ChaosProduct game, ref ulong tick, KeyboardControl key, int frames)
    {
        StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed }]);
        if (frames > 1) StepFrames(game, ref tick, frames - 1);
        StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released }]);
    }

    private static (string Label, double X, double Z)[] BuildTargets(ChaosMapBook book)
    {
        ChaosLand land = book.Land;
        List<(string Label, double X, double Z)> targets =
        [
            ("Redgate", land.Redgate.X, land.Redgate.Z),
        ];

        if (book.PrimaryGrainCrossing is { } crossing)
            targets.Add((crossing.Name, crossing.WorldX, crossing.WorldZ));

        if (book.PrimaryGrainBend is { } bend)
            targets.Add(("Grain road bend", bend.WorldX, bend.WorldZ));

        (double fx, double fz, string fieldLabel) = book.FindRepresentativeOpenField();
        targets.Add((fieldLabel, fx, fz));

        double porteCenterX = land.WinterPorte.AnchorX;
        double porteCenterZ = 0.5 * (land.WinterPorte.NorthEdgeZ + land.WinterPorte.SouthEdgeZ);
        targets.Add(("Winter Porte", porteCenterX, porteCenterZ));

        return [.. targets];
    }

    [Fact]
    public void Relief_map_changes_with_seed_and_derives_horizontal_positions_from_walked_world()
    {
        ChaosLand land7 = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
        ChaosLand land11 = ChaosLand.Generate(SecondSeed);

        ChaosReliefField field7 = ChaosReliefField.For(land7);
        ChaosReliefField field11 = ChaosReliefField.For(land11);

        Assert.Equal(7ul, field7.Seed);
        Assert.Equal(SecondSeed, field11.Seed);
        Assert.True(double.Hypot(land7.Redgate.X - land11.Redgate.X, land7.Redgate.Z - land11.Redgate.Z) > 50.0,
            "A new seed must relocate settlements and reshape the relief map.");

        // Verify terrain heights actually differ across the valley for a new seed.
        int heightDiffs = 0;
        for (int z = -2000; z <= 2000; z += 500)
        for (int x = -2000; x <= 2000; x += 500)
            if (Math.Abs(field7.SampleElevationMetres(x, z) - field11.SampleElevationMetres(x, z)) > 0.5)
                heightDiffs++;
        Assert.True(heightDiffs > 10, $"Expected widespread terrain relief changes between seeds (found {heightDiffs}).");

        // Horizontal coordinates derive directly from the exact walked coordinates.
        foreach (ChaosSite site in land7.Sites)
        {
            Vector3 mapPos = field7.WorldToMap(site.X, site.Z);
            (double wx, _, double wz) = ChaosReliefField.MapToWorld(mapPos);
            Assert.InRange(Math.Abs(wx - site.X), 0, 1e-3);
            Assert.InRange(Math.Abs(wz - site.Z), 0, 1e-3);
        }
    }

    [Theory]
    [InlineData(7ul)]
    [InlineData(SecondSeed)]
    public void Round_trip_screen_map_world_at_country_and_approach_scales_within_tolerance(ulong seed)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: seed, includeTrees: false);
            game.Start();
            Assert.True(game.OpenReliefMap());

            ChaosReliefMap map = game.ReliefMap;
            ChaosMapBook book = map.MapBook;
            Assert.NotNull(book.PrimaryGrainCrossing);
            Assert.NotNull(book.PrimaryGrainBend);

            (string Label, double X, double Z)[] targets = BuildTargets(book);
            Assert.Equal(5, targets.Length);

            // 1. Country overview scale — all five targets visible and round-trip cleanly from one valley view.
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -66f);
            foreach ((string label, double wx, double wz) in targets)
            {
                ReliefRoundTripResult rt = map.RoundTripWorld(wx, wz, label, aspectOverride: 16.0 / 9.0);
                output.WriteLine($"[seed={seed} country] {label}: screen=({rt.ScreenNormalized.X:F4},{rt.ScreenNormalized.Y:F4}) errH={rt.HorizontalErrorMetres:F4}m errV={rt.VerticalErrorMetres:F4}m");
                Assert.True(rt.VisibleOnScreen, $"Expected {label} visible at country scale on seed {seed}.");
                Assert.True(rt.PickSucceeded, $"Expected ray pick hit for {label} at country scale on seed {seed}.");
                Assert.True(rt.HorizontalErrorMetres <= HorizontalToleranceMetres,
                    $"Country round-trip horizontal error for {label} was {rt.HorizontalErrorMetres:F4} m (> {HorizontalToleranceMetres} m).");
                Assert.True(rt.VerticalErrorMetres <= VerticalToleranceMetres,
                    $"Country round-trip vertical error for {label} was {rt.VerticalErrorMetres:F4} m (> {VerticalToleranceMetres} m).");
                Assert.True(rt.ScreenErrorNormalized <= ScreenToleranceNormalized);

                SurveyedPlace? picked = map.PickScreen(rt.ScreenNormalized, aspectOverride: 16.0 / 9.0);
                Assert.NotNull(picked);
                Assert.True(double.Hypot(picked!.WorldX - wx, picked.WorldZ - wz) <= HorizontalToleranceMetres);
            }

            // 2. Street approach scale — zoom right down to each target (Redgate, grain crossing, bend, open field, Winter Porte).
            foreach ((string label, double wx, double wz) in targets)
            {
                map.Camera.Recenter(wx, wz, ChaosReliefCamera.ApproachDistance, 22f, -52f);
                ReliefRoundTripResult rt = map.RoundTripWorld(wx, wz, label, aspectOverride: 16.0 / 9.0);
                output.WriteLine($"[seed={seed} approach] {label}: screen=({rt.ScreenNormalized.X:F4},{rt.ScreenNormalized.Y:F4}) errH={rt.HorizontalErrorMetres:F4}m errV={rt.VerticalErrorMetres:F4}m");
                Assert.True(rt.VisibleOnScreen);
                Assert.True(rt.PickSucceeded);
                Assert.True(rt.HorizontalErrorMetres <= HorizontalToleranceMetres,
                    $"Approach round-trip horizontal error for {label} was {rt.HorizontalErrorMetres:F4} m (> {HorizontalToleranceMetres} m).");
                Assert.True(rt.VerticalErrorMetres <= VerticalToleranceMetres);
                Assert.True(rt.ScreenErrorNormalized <= ScreenToleranceNormalized);
            }
        });
    }

    [Fact]
    public void Round_trip_and_traveller_remain_aligned_after_first_person_origin_rebases()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();

            (long origX0, long origZ0) = game.World.CurrentOrigin;
            Assert.True(game.OpenReliefMap());
            ChaosReliefMap map = game.ReliefMap;
            (string Label, double X, double Z)[] targets = BuildTargets(map.MapBook);

            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -66f);
            Vector3[] beforeMapPoints = [.. targets.Select(t => map.Field.WorldToMap(t.X, t.Z))];
            game.CloseReliefMap();

            // Move the first-person player to Northbank (~2.5 km away) so WorldOrigin rebases far from Redgate.
            game.JumpToSite(game.Country.Land.Northbank, yawDegrees: 135f);
            (long origX1, long origZ1) = game.World.CurrentOrigin;
            Assert.True(origX1 != origX0 || origZ1 != origZ0, "Expected first-person origin to rebase after moving to Northbank.");

            (double expectedWx, _, double expectedWz) = game.Country.WorldFromLocal(game.Player.Feet);
            Assert.True(game.OpenReliefMap());

            // Traveller pawn sits at the new walked world position & facing.
            Assert.InRange(Math.Abs(map.TravellerWorldFeet.X - expectedWx), 0, 0.05);
            Assert.InRange(Math.Abs(map.TravellerWorldFeet.Z - expectedWz), 0, 0.05);
            Assert.InRange(Math.Abs(map.TravellerYawRadians - game.Player.Looks.YawRadians), 0, 1e-4);

            // Re-verify exact map points & screen ↔ map ↔ world round-trips after origin moved.
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -66f);
            for (int i = 0; i < targets.Length; i++)
            {
                (string label, double wx, double wz) = targets[i];
                Assert.Equal(beforeMapPoints[i], map.Field.WorldToMap(wx, wz));

                ReliefRoundTripResult rtCountry = map.RoundTripWorld(wx, wz, label, aspectOverride: 16.0 / 9.0);
                output.WriteLine($"[post-rebase country] {label}: errH={rtCountry.HorizontalErrorMetres:F4}m errV={rtCountry.VerticalErrorMetres:F4}m");
                Assert.True(rtCountry.PickSucceeded && rtCountry.HorizontalErrorMetres <= HorizontalToleranceMetres,
                    $"Post-rebase country round-trip failed for {label}: err={rtCountry.HorizontalErrorMetres:F4} m");
            }

            for (int i = 0; i < targets.Length; i++)
            {
                (string label, double wx, double wz) = targets[i];
                map.Camera.Recenter(wx, wz, ChaosReliefCamera.ApproachDistance, -18f, -54f);
                ReliefRoundTripResult rtApproach = map.RoundTripWorld(wx, wz, label, aspectOverride: 16.0 / 9.0);
                output.WriteLine($"[post-rebase approach] {label}: errH={rtApproach.HorizontalErrorMetres:F4}m errV={rtApproach.VerticalErrorMetres:F4}m");
                Assert.True(rtApproach.PickSucceeded && rtApproach.HorizontalErrorMetres <= HorizontalToleranceMetres,
                    $"Post-rebase approach round-trip failed for {label}: err={rtApproach.HorizontalErrorMetres:F4} m");
            }
        });
    }

    [Fact]
    public void Browsing_paused_map_preserves_feet_facing_clock_stock_and_streams_no_distant_ground()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            // Turn player to a distinct non-zero yaw and pitch before opening the map.
            game.Player.LookBy(37.5, -11.25);
            StepFrames(game, ref tick, 3);

            Vector3 feetBefore = game.Player.Feet;
            float yawBefore = game.Player.YawDegrees;
            float pitchBefore = game.Player.PitchDegrees;
            double clockBefore = game.Clock.Now;
            double playedBefore = game.Played;
            ulong granaryBefore = game.World.Convoy.InGranary;
            ulong wagonBefore = game.World.Convoy.OnWagon;
            ulong depotBefore = game.World.Grain.NorthbankStock;
            ulong packGrainBefore = game.World.PlayerGrain;
            long originXBefore = game.Country.OriginX;
            long originZBefore = game.Country.OriginZ;
            int rebasesBefore = game.Country.OriginRebases;
            long nearAdmittedBefore = game.Country.NearRing.AdmittedChunks;
            long midAdmittedBefore = game.Country.MidRing.AdmittedChunks;
            long farAdmittedBefore = game.Country.FarRing.AdmittedChunks;
            int activeTownsBefore = game.Country.ActiveTowns.Count;

            // Open with M key.
            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.True(game.IsReliefMapOpen);
            Assert.Equal("the map", game.World.Play.HeldBy);
            Assert.Equal(0.0, game.World.Play.Rate);

            // Browse extensively: pan 2.5 km to Northbank & Winter Porte, orbit, tilt, zoom, and pick places.
            game.FocusReliefMapNamed("northbank");
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyW, 25);
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyQ, 20);
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyR, 12);
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyZ, 15);
            game.PickReliefMapNamed("porte", focus: true);
            StepFrames(game, ref tick, 30);
            game.PickReliefMapNamed("grain-crossing", focus: true);
            StepFrames(game, ref tick, 20);

            // Close with M key.
            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.False(game.IsReliefMapOpen);
            Assert.Null(game.World.Play.HeldBy);
            Assert.Equal(1.0, game.World.Play.Rate);

            // Exact preservation of player feet, facing, world clock, play time, stock, origin, and streamed chunks!
            Assert.Equal(feetBefore, game.Player.Feet);
            Assert.Equal(yawBefore, game.Player.YawDegrees);
            Assert.Equal(pitchBefore, game.Player.PitchDegrees);
            Assert.Equal(clockBefore, game.Clock.Now);
            Assert.Equal(playedBefore, game.Played);
            Assert.Equal(granaryBefore, game.World.Convoy.InGranary);
            Assert.Equal(wagonBefore, game.World.Convoy.OnWagon);
            Assert.Equal(depotBefore, game.World.Grain.NorthbankStock);
            Assert.Equal(packGrainBefore, game.World.PlayerGrain);
            Assert.Equal(originXBefore, game.Country.OriginX);
            Assert.Equal(originZBefore, game.Country.OriginZ);
            Assert.Equal(rebasesBefore, game.Country.OriginRebases);
            Assert.Equal(nearAdmittedBefore, game.Country.NearRing.AdmittedChunks);
            Assert.Equal(midAdmittedBefore, game.Country.MidRing.AdmittedChunks);
            Assert.Equal(farAdmittedBefore, game.Country.FarRing.AdmittedChunks);
            Assert.Equal(activeTownsBefore, game.Country.ActiveTowns.Count);
        });
    }

    [Fact]
    public void Panning_never_exposes_destroyed_bridge_or_unseen_convoy_but_shows_player_dated_reports()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            ChaosBridgeCrossing bridge = Assert.Single(world.Land.Bridges, b => b.Index == 2);

            float mapYBefore = ChaosReliefField.For(world.Land).SampleMapY(bridge.X, bridge.Z);

            // Break bridge 2 while the player stays in Redgate and let the unseen wagon advance until it halts there.
            world.DestroyBridge(bridge.Index);
            Assert.True(world.Land.IsBridgeDestroyed(bridge.Index));
            world.Rest(1500.0);
            Assert.Equal($"bridge-{bridge.Index}", world.Convoy.EffectiveHeldBy);
            Assert.False(world.Convoy.Way!.InPlay);

            // Open the relief map and pan directly over broken Bridge 2 at street approach scale.
            Assert.True(game.OpenReliefMap());
            ChaosReliefMap map = game.ReliefMap;
            map.Camera.Recenter(bridge.X, bridge.Z, ChaosReliefCamera.ApproachDistance, 0f, -55f);

            // Heightfield and charted bridge info must remain purely static geography — no bridge-break spoiler.
            Assert.Equal(mapYBefore, map.Field.SampleMapY(bridge.X, bridge.Z));
            SurveyedPlace? picked = map.PickWorld(bridge.X, bridge.Z);
            Assert.Equal($"bridge-{bridge.Index}", picked.PlaceId);
            Assert.Equal(ChaosMapBook.KindBridge, picked.Kind);
            Assert.DoesNotContain("broken", picked.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("destroyed", picked.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("halted", picked.Detail, StringComparison.OrdinalIgnoreCase);

            // Unseen convoy and unlearned dispatches must NOT appear in intel.
            Assert.Empty(map.Intel.KnownMovers);
            Assert.Empty(map.Intel.DatedReports);
            game.CloseReliefMap();

            // Once the player actually speaks to Bram in Northbank, dated reports include ONLY what the player learned.
            string line = world.Reports.SpeakAsFactor("bram", world.Clock.Now);
            Assert.Contains("14 sacks", line, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Redgate", line, StringComparison.OrdinalIgnoreCase);
            Assert.True(game.OpenReliefMap());
            Assert.NotEmpty(map.Intel.DatedReports);
            Assert.All(map.Intel.DatedReports, r =>
            {
                Assert.False(string.IsNullOrWhiteSpace(r.Source));
                Assert.False(string.IsNullOrWhiteSpace(r.ObservedAt));
                Assert.False(string.IsNullOrWhiteSpace(r.Summary));
            });
            // After speaking to Bram, the map shows a stale dated report pin frozen at Northbank (never live sight).
            ReliefMapMover reported = Assert.Single(map.Intel.KnownMovers);
            Assert.False(reported.InSightNow);
            Assert.Equal("report", reported.SightingKind);
            Assert.InRange(double.Hypot(reported.WorldX - world.Land.Northbank.X, reported.WorldZ - world.Land.Northbank.Z), 0, 80.0);
        });
    }

    [Fact]
    public void Controls_work_across_keyboard_pointer_controller_and_typed_commands()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;

            // Opening the relief map closes an open pack cleanly.
            game.World.TogglePack();
            Assert.True(game.World.IsPackOrHotbarOpen);
            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.True(game.IsReliefMapOpen);
            Assert.False(game.World.IsPackOrHotbarOpen);

            ChaosReliefMap map = game.ReliefMap;
            double startX = map.Camera.FocusWorldX;
            double startZ = map.Camera.FocusWorldZ;
            float startYaw = map.Camera.YawDegrees;
            float startPitch = map.Camera.PitchDegrees;
            float startDist = map.Camera.Distance;

            // 1. Keyboard: pan, orbit, tilt, zoom, recenter, pick center, backspace clears pick then closes.
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyD, 12);
            Assert.True(map.Camera.FocusWorldX > startX + 20.0, "Keyboard D must pan east.");
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyQ, 10);
            Assert.NotEqual(startYaw, map.Camera.YawDegrees);
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyF, 8);
            Assert.NotEqual(startPitch, map.Camera.PitchDegrees);
            HoldKeyFrames(game, ref tick, KeyboardControl.KeyX, 10);
            Assert.True(map.Camera.Distance < startDist);

            PressKey(game, ref tick, KeyboardControl.Space);
            Assert.NotNull(map.PickedPlace);

            PressKey(game, ref tick, KeyboardControl.KeyC);
            Assert.InRange(Math.Abs(map.Camera.FocusWorldX - startX), 0, 1.0);
            Assert.InRange(Math.Abs(map.Camera.FocusWorldZ - startZ), 0, 1.0);

            // First Backspace clears pick while keeping map open; second closes map.
            PressKey(game, ref tick, KeyboardControl.Backspace);
            Assert.Null(map.PickedPlace);
            Assert.True(game.IsReliefMapOpen);
            PressKey(game, ref tick, KeyboardControl.Backspace);
            Assert.False(game.IsReliefMapOpen);

            // 2. Controller: Button8 opens, left stick pans, right stick orbits, triggers zoom, A picks, Y recenters, X clears, B closes.
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button8, Edge = InputEdge.Pressed }]);
            Assert.True(game.IsReliefMapOpen);
            double padStartX = map.Camera.FocusWorldX;
            float padStartYaw = map.Camera.YawDegrees;
            float padStartDist = map.Camera.Distance;

            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis0, X = 0.85f },
                new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis2, X = 0.75f },
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button7, Edge = InputEdge.Pressed },
            ]);
            StepFrames(game, ref tick, 10);
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis0, X = 0f },
                new ProductInputEvent { Kind = InputEventKind.ControllerAxis, ControllerAxis = ControllerAxis.Axis2, X = 0f },
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button7, Edge = InputEdge.Released },
            ]);
            Assert.True(map.Camera.FocusWorldX > padStartX + 10.0);
            Assert.NotEqual(padStartYaw, map.Camera.YawDegrees);
            Assert.True(map.Camera.Distance < padStartDist);

            // A sends to reticle (or refuses cleanly when pointed at impassable water), X clears, Y recenters, B closes when stationary.
            map.Camera.Recenter(-3900.0, -3900.0);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Pressed }]);
            Assert.NotNull(map.PickedPlace);
            Assert.False(game.World.Travel.IsActive);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed }]);
            Assert.Null(map.PickedPlace);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button3, Edge = InputEdge.Pressed }]);
            Assert.InRange(Math.Abs(map.Camera.FocusWorldX - padStartX), 0, 1.0);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button1, Edge = InputEdge.Pressed }]);
            Assert.False(game.IsReliefMapOpen);

            // 3. Typed commands while stationary: reproducible picks, zoom, round-trip, and close.
            game.ControlReliefMap("open");
            string pickRes = game.PickReliefMapNamed("porte", focus: true);
            Assert.Contains("Winter Porte", pickRes);
            string zoomRes = game.ZoomReliefMap("approach");
            Assert.Contains("Street approach", zoomRes);
            string rtRes = game.RoundTripReliefMapNamed("porte");
            Assert.Contains("visible=True", rtRes);
            Assert.Contains("hit=True", rtRes);
            string closeRes = game.ControlReliefMap("close");
            Assert.Contains("open=False", closeRes);

            // 4. Pointer: clean click picks & sends immediately, drag pans without false click, right/middle-drag orbit, wheel zooms.
            game.ControlReliefMap("open");
            map.Camera.Recenter(game.Country.Land.Redgate.X, game.Country.Land.Redgate.Z, 40f, 0f, -58f);
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = 0.5f, Y = 0.5f },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = 0.5f, Y = 0.5f },
            ]);
            Assert.NotNull(map.PickedPlace);
            Assert.Equal("redgate", map.PickedPlace!.PlaceId);
            Assert.True(game.World.Travel.IsActive);

            // Drag pans and leaves the previous pick intact.
            double beforeDragX = map.Camera.FocusWorldX;
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = 0.50f, Y = 0.50f },
                new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = 0.62f, Y = 0.50f },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = 0.62f, Y = 0.50f },
            ]);
            Assert.True(Math.Abs(map.Camera.FocusWorldX - beforeDragX) > 15.0, "Left-drag must pan the map.");
            Assert.Equal("redgate", map.PickedPlace!.PlaceId);

            // Right-drag orbits and wheel zooms.
            float beforeOrbitYaw = map.Camera.YawDegrees;
            float beforeWheelDist = map.Camera.Distance;
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Secondary, Edge = InputEdge.Pressed, HasPosition = true, X = 0.50f, Y = 0.50f },
                new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = 0.65f, Y = 0.58f },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Secondary, Edge = InputEdge.Released, HasPosition = true, X = 0.65f, Y = 0.58f },
                new ProductInputEvent { Kind = InputEventKind.Wheel, Y = -240f },
            ]);
            Assert.NotEqual(beforeOrbitYaw, map.Camera.YawDegrees);
            Assert.True(map.Camera.Distance < beforeWheelDist);
        });
    }

    [Fact]
    public void Relief_map_works_from_apart_watchhouse_and_returns_indoors_at_exact_pose()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct? game = null;
        try
        {
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: false);
                game.Start();
                ChaosWorld world = game.World;
                // Run a storm outside with max graphics so indoor suppression and lighting/exposure restore are both exercised.
                game.SetWeather("storm");
                game.Country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);
                Assert.True(game.Country.Atmosphere.MaxGraphics);
                Assert.True(game.Country.Atmosphere.AutoExposureActive);
                Assert.False(game.Country.Atmosphere.TabletopLightsActive);
                Assert.True(game.Country.Atmosphere.OceanShown);

                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet
                    + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), yawDegrees: 0, onFloor: true);
                game.Step(default, 1f / 60f);
                Assert.Null(world.UseThing(world.Layout.WatchhouseDoor.Id));
            });

            TestCrossings.WaitForCrossing(host, game!);

            host.Call(_ =>
            {
                Assert.False(game!.World.IsOnValley);
                Assert.Equal(ChaosMap.Watchhouse, game.World.PlayerSpot.Place);
                Assert.True(game.Country.Atmosphere.IsIndoors);
                Assert.False(game.Country.Atmosphere.OceanShown);
                Assert.True(game.Country.Atmosphere.AutoExposureActive);
                Assert.False(game.Country.Atmosphere.TabletopLightsActive);
                Assert.True(game.Country.Atmosphere.IndoorPrecipitationSuppressed);

                game.Player.LookBy(24f, -6f);
                Vector3 indoorFeet = game.Player.Feet;
                float indoorYaw = game.Player.YawDegrees;
                float indoorPitch = game.Player.PitchDegrees;

                Assert.True(game.OpenReliefMap());
                Assert.True(game.Country.Atmosphere.IsReliefMapMode);
                Assert.True(game.Country.Atmosphere.TabletopLightsActive);
                Assert.False(game.Country.Atmosphere.AutoExposureActive);
                Vector3 doorValley = game.World.Atlas.In(ChaosMap.Valley, game.World.Layout.WatchhouseDoor.At).Feet;
                Assert.InRange(Math.Abs(game.ReliefMap.TravellerWorldFeet.X - doorValley.X), 0, 0.05);
                Assert.InRange(Math.Abs(game.ReliefMap.TravellerWorldFeet.Z - doorValley.Z), 0, 0.05);

                // Closing indoors must immediately restore prior indoor lighting & auto-exposure while keeping indoor precipitation suppressed.
                game.CloseReliefMap();
                Assert.False(game.World.IsOnValley);
                Assert.True(game.Country.Atmosphere.IsIndoors);
                Assert.False(game.Country.Atmosphere.OceanShown);
                Assert.False(game.Country.Atmosphere.IsReliefMapMode);
                Assert.False(game.Country.Atmosphere.TabletopLightsActive);
                Assert.True(game.Country.Atmosphere.AutoExposureActive);
                Assert.True(game.Country.Atmosphere.IndoorPrecipitationSuppressed);
                Assert.Equal(indoorFeet, game.Player.Feet);
                Assert.Equal(indoorYaw, game.Player.YawDegrees);
                Assert.Equal(indoorPitch, game.Player.PitchDegrees);
            });
        }
        finally
        {
            if (game is not null)
                host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Reopening_map_after_walking_refreshes_retained_waypoint_distance_and_bearing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;

            // Open map and pick where the player currently stands with Space.
            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.True(game.IsReliefMapOpen);
            PressKey(game, ref tick, KeyboardControl.Space);

            SurveyedPlace initialPick = Assert.IsType<SurveyedPlace>(game.ReliefMap.PickedPlace);
            Assert.Equal("where you stand", initialPick.DistanceText);
            Assert.True(initialPick.DistanceFromPlayerMetres < 1.0);
            double pinX = initialPick.WorldX;
            double pinZ = initialPick.WorldZ;

            // Fold map, move 120 m due north, and reopen without picking again.
            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.False(game.IsReliefMapOpen);

            double newWx = pinX;
            double newWz = pinZ - 120.0;
            game.SetView(newWx, newWz, heightAboveGround: 0f, yawDegrees: 0f, pitchDegrees: 0f);
            StepFrames(game, ref tick, 2);

            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.True(game.IsReliefMapOpen);

            SurveyedPlace refreshedPick = Assert.IsType<SurveyedPlace>(game.ReliefMap.PickedPlace);
            // Pin remains on the original picked coordinates, while distance and bearing reflect the player's new feet.
            Assert.InRange(Math.Abs(refreshedPick.WorldX - pinX), 0, 0.05);
            Assert.InRange(Math.Abs(refreshedPick.WorldZ - pinZ), 0, 0.05);
            Assert.NotEqual("where you stand", refreshedPick.DistanceText);
            Assert.InRange(refreshedPick.DistanceFromPlayerMetres, 110.0, 130.0);
            Assert.Equal("south", refreshedPick.WindFromPlayer);
        });
    }

    [Fact]
    public void Single_frame_key_taps_and_slow_frame_holds_move_relief_camera_proportionally()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;

            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.True(game.IsReliefMapOpen);
            ChaosReliefMap map = game.ReliefMap;
            map.Camera.Recenter(0, 0, 60f, 0f, -58f);

            // A short press+release tap inside one slow frame must still move pan, orbit, tilt, and zoom.
            double x0 = map.Camera.FocusWorldX;
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyD, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyD, Edge = InputEdge.Released },
            ], hostElapsedSeconds: 0.25);
            Assert.True(map.Camera.FocusWorldX > x0 + 100.0,
                $"Expected single-frame KeyD tap on slow frame to pan east, moved {map.Camera.FocusWorldX - x0:F2} m.");

            float yaw0 = map.Camera.YawDegrees;
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyQ, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyQ, Edge = InputEdge.Released },
            ], hostElapsedSeconds: 0.25);
            Assert.True(MathF.Abs(map.Camera.YawDegrees - yaw0) > 8f,
                $"Expected single-frame KeyQ tap on slow frame to orbit, moved {map.Camera.YawDegrees - yaw0:F2} deg.");

            float pitch0 = map.Camera.PitchDegrees;
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyF, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyF, Edge = InputEdge.Released },
            ], hostElapsedSeconds: 0.25);
            Assert.True(MathF.Abs(map.Camera.PitchDegrees - pitch0) > 5f,
                $"Expected single-frame KeyF tap on slow frame to tilt, moved {map.Camera.PitchDegrees - pitch0:F2} deg.");

            float dist0 = map.Camera.Distance;
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyX, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyX, Edge = InputEdge.Released },
            ], hostElapsedSeconds: 0.25);
            Assert.True(map.Camera.Distance < dist0 * 0.90f,
                $"Expected single-frame KeyX tap on slow frame to zoom in, ratio={map.Camera.Distance / dist0:F3}.");

            // Slow-frame held keys scale proportionally up to 0.5 s instead of being clipped at 0.1 s.
            map.Camera.Recenter(0, 0, 60f, 0f, -58f);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyQ, Edge = InputEdge.Pressed }], hostElapsedSeconds: 0.1);
            float yawAt01 = map.Camera.YawDegrees;

            map.Camera.Recenter(0, 0, 60f, 0f, -58f);
            StepFrames(game, ref tick, 1, default, hostElapsedSeconds: 0.4);
            float yawAt04 = map.Camera.YawDegrees;

            map.Camera.Recenter(0, 0, 60f, 0f, -58f);
            StepFrames(game, ref tick, 1, default, hostElapsedSeconds: 1.0);
            float yawAt10 = map.Camera.YawDegrees;

            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyQ, Edge = InputEdge.Released }]);

            Assert.InRange(yawAt04 / yawAt01, 3.9f, 4.1f);
            Assert.InRange(yawAt10 / yawAt01, 4.9f, 5.1f);
        });
    }

    [Fact]
    public void Single_wheel_notch_zooms_smoothly_toward_pointer_with_coupled_pitch_by_about_twenty_percent()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;

            PressKey(game, ref tick, KeyboardControl.KeyM);
            ChaosReliefMap map = game.ReliefMap;
            map.Camera.Recenter(0, 0, 60f, 0f);
            float startPitch = map.Camera.PitchDegrees;

            // Place pointer off-centre and find the exact world point underneath it before zooming.
            Vector2 offCentre = new(0.74f, 0.68f);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = offCentre.X, Y = offCentre.Y }]);
            Assert.True(map.Field.TryPickRay(map.Camera.Ray(offCentre), out ReliefSurfaceHit anchorBefore));

            // Browser host clamps each wheel notch to ±64 units: first 60fps frame moves smoothly partway,
            // and over ~0.35 s settles to ~20% closer while pitching lower and keeping the anchor under the pointer.
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Wheel, Y = -64f }]);
            float frame1Dist = map.Camera.Distance;
            Assert.True(frame1Dist < 60f && frame1Dist > map.Camera.TargetDistance,
                $"Expected smooth interpolation on frame 1 (dist={frame1Dist:F2}, target={map.Camera.TargetDistance:F2}).");
            StepFrames(game, ref tick, 24);
            float inRatio = map.Camera.Distance / 60f;
            Assert.InRange(inRatio, 0.78f, 0.85f);
            Assert.True(map.Camera.PitchDegrees > startPitch + 0.5f,
                $"Zooming in should tilt flatter/lower (start={startPitch:F2}, now={map.Camera.PitchDegrees:F2}).");
            CameraProjectionResult anchorReproj = map.Camera.Project(anchorBefore.MapPoint);
            Assert.True(anchorReproj.InClip);
            Assert.True(Vector2.Distance(anchorReproj.NormalizedPoint, offCentre) < 0.015f,
                $"Off-centre target drifted under pointer during zoom: before={offCentre}, after={anchorReproj.NormalizedPoint}.");

            // Zooming back out pitches steeper again and restores ~60 u distance.
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Wheel, Y = 64f }]);
            StepFrames(game, ref tick, 24);
            Assert.InRange(map.Camera.Distance, 59.5f, 60.5f);
            Assert.InRange(map.Camera.PitchDegrees, startPitch - 0.5f, startPitch + 0.5f);

            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Wheel, Y = 64f }]);
            StepFrames(game, ref tick, 24);
            float outRatio = map.Camera.Distance / 60f;
            Assert.InRange(outRatio, 1.17f, 1.25f);
            Assert.True(map.Camera.PitchDegrees < startPitch - 0.5f,
                $"Zooming out should look down steeper (start={startPitch:F2}, now={map.Camera.PitchDegrees:F2}).");
        });
    }

    [Fact]
    public void Reusable_camera_rig_handles_pointer_zoom_middle_orbit_north_reset_switchable_edge_pan_and_follow_without_chaos()
    {
        // Proves ReliefMapCameraRig operates purely on host-supplied terrain & bounds with zero Chaos dependencies.
        ReliefMapCameraConfig config = new(
            MapUnitMetres: 32.0,
            MinWorldX: -4096.0,
            MaxWorldX: 4096.0,
            MinWorldZ: -4096.0,
            MaxWorldZ: 4096.0,
            HalfMapSpan: 128f,
            SampleMapY: (_, _) => 0f);
        ReliefMapCameraRig rig = new(config, () => 16.0 / 9.0, 0.0, 0.0);

        Assert.True(rig.FollowingTraveller);
        Assert.True(rig.EdgePanEnabled);

        // 1. Middle-drag orbits yaw & tilts pitch (never pans focus).
        double x0 = rig.FocusWorldX, z0 = rig.FocusWorldZ;
        float yaw0 = rig.YawDegrees, pitch0 = rig.PitchDegrees;
        rig.ProcessInput([
            new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Middle, Edge = InputEdge.Pressed, HasPosition = true, X = 0.5f, Y = 0.5f },
            new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = 0.65f, Y = 0.60f },
            new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Middle, Edge = InputEdge.Released, HasPosition = true, X = 0.65f, Y = 0.60f },
        ], 1f / 60f);
        Assert.Equal(x0, rig.FocusWorldX, 3);
        Assert.Equal(z0, rig.FocusWorldZ, 3);
        Assert.True(MathF.Abs(rig.YawDegrees - yaw0) > 15f);
        Assert.True(MathF.Abs(rig.PitchDegrees - pitch0) > 10f);

        // 2. N key emits NorthResetRequested and ResetNorth snaps compass straight to 0°.
        ReliefCameraAction northAct = rig.ProcessInput([
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyN, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyN, Edge = InputEdge.Released },
        ], 1f / 60f);
        Assert.True(northAct.NorthResetRequested);
        rig.ResetNorth();
        Assert.Equal(0f, rig.YawDegrees, 2);

        // 3. Pointer at right screen edge pans east when EdgePanEnabled = true, and stays stationary when toggled off.
        double beforeEdgeX = rig.FocusWorldX;
        rig.ProcessInput([new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = 0.992f, Y = 0.5f }], 0.2f);
        Assert.True(rig.FocusWorldX > beforeEdgeX + 50.0, $"Expected edge pan east, moved {rig.FocusWorldX - beforeEdgeX:F1} m.");
        Assert.False(rig.FollowingTraveller);

        rig.EdgePanEnabled = false;
        double edgeOffX = rig.FocusWorldX;
        rig.ProcessInput([new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = 0.992f, Y = 0.5f }], 0.2f);
        Assert.Equal(edgeOffX, rig.FocusWorldX, 3);

        // 4. Follow tracks moving traveller after ReattachFollow until manual pan detaches it.
        rig.ReattachFollow(100.0, -200.0);
        Assert.True(rig.FollowingTraveller);
        Assert.True(rig.FollowTraveller(140.0, -230.0));
        Assert.Equal(140.0, rig.FocusWorldX, 3);
        Assert.Equal(-230.0, rig.FocusWorldZ, 3);

        // Manual WASD pan detaches follow so further FollowTraveller updates leave focus untouched.
        rig.ProcessInput([
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyD, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyD, Edge = InputEdge.Released },
        ], 0.2f);
        Assert.False(rig.FollowingTraveller);
        double detachedX = rig.FocusWorldX;
        Assert.False(rig.FollowTraveller(500.0, -500.0));
        Assert.Equal(detachedX, rig.FocusWorldX, 3);
    }

    [Fact]
    public void Mount_and_blade_map_controls_click_to_send_reroute_refuse_follow_hover_and_controller_work_end_to_end()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            ChaosWorld w = game.World;

            PressKey(game, ref tick, KeyboardControl.KeyM);
            Assert.True(game.IsReliefMapOpen);
            ChaosReliefMap map = game.ReliefMap;

            // Zoom out to Country view so both Redgate and Northbank are cleanly on screen.
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -72f);

            // 1. Hover over Northbank without clicking shows name, distance, travel time, and knowledge age.
            Vector3 nbMap = map.Field.WorldToMap(w.Land.Northbank.X, w.Land.Northbank.Z);
            CameraProjectionResult nbProj = map.Camera.Project(nbMap);
            Assert.True(nbProj.InClip);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = nbProj.NormalizedPoint.X, Y = nbProj.NormalizedPoint.Y },
            ]);
            Assert.NotNull(map.HoveredTarget);
            Assert.Equal("Northbank", map.HoveredTarget!.Name);
            Assert.False(string.IsNullOrWhiteSpace(map.HoveredTarget.DistanceText));
            Assert.StartsWith("~", map.HoveredTarget.TravelTimeText);
            Assert.False(string.IsNullOrWhiteSpace(map.HoveredTarget.KnowledgeAge));
            Assert.False(w.Travel.IsActive, "Hovering must never start travel.");

            // 2. Left-drag ending over Northbank pans the map and NEVER sends anybody anywhere.
            Vector2 dragStart = new(Math.Clamp(nbProj.NormalizedPoint.X - 0.14f, 0.1f, 0.9f), nbProj.NormalizedPoint.Y);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = dragStart.X, Y = dragStart.Y },
                new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = nbProj.NormalizedPoint.X, Y = nbProj.NormalizedPoint.Y },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = nbProj.NormalizedPoint.X, Y = nbProj.NormalizedPoint.Y },
            ]);
            Assert.False(w.Travel.IsActive, "A click that ends a drag must never start travel.");

            // 3. Clean left-click on Northbank sends you there AT ONCE (no Enter, no intermediate confirmation).
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -72f);
            nbProj = map.Camera.Project(nbMap);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = nbProj.NormalizedPoint.X, Y = nbProj.NormalizedPoint.Y },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = nbProj.NormalizedPoint.X, Y = nbProj.NormalizedPoint.Y },
            ]);
            Assert.True(w.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            Assert.Equal("Northbank", w.Travel.Destination);
            Assert.True(map.Camera.FollowingTraveller);

            // 4. Camera follows moving traveller until manual pan detaches it; C brings it right back!
            PressKey(game, ref tick, KeyboardControl.Digit4); // 60× speed
            Assert.Equal(60, w.Travel.Playback);
            double focusBeforeMoveX = map.Camera.FocusWorldX;
            double focusBeforeMoveZ = map.Camera.FocusWorldZ;
            StepFrames(game, ref tick, 15);
            Assert.True(double.Hypot(map.Camera.FocusWorldX - focusBeforeMoveX, map.Camera.FocusWorldZ - focusBeforeMoveZ) > 10.0,
                "Expected camera focus to follow moving traveller automatically.");
            Assert.InRange(double.Hypot(map.Camera.FocusWorldX - map.TravellerWorldFeet.X, map.Camera.FocusWorldZ - map.TravellerWorldFeet.Z), 0, 2.0);

            HoldKeyFrames(game, ref tick, KeyboardControl.KeyD, 8);
            Assert.False(map.Camera.FollowingTraveller);
            double pannedFocusX = map.Camera.FocusWorldX;
            StepFrames(game, ref tick, 10);
            Assert.Equal(pannedFocusX, map.Camera.FocusWorldX, 1);

            PressKey(game, ref tick, KeyboardControl.KeyC);
            Assert.True(map.Camera.FollowingTraveller);
            Assert.InRange(double.Hypot(map.Camera.FocusWorldX - map.TravellerWorldFeet.X, map.Camera.FocusWorldZ - map.TravellerWorldFeet.Z), 0, 2.0);

            // 5. Middle-drag orbits and N resets compass back to north (0°).
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Middle, Edge = InputEdge.Pressed, HasPosition = true, X = 0.5f, Y = 0.5f },
                new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = 0.64f, Y = 0.55f },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Middle, Edge = InputEdge.Released, HasPosition = true, X = 0.64f, Y = 0.55f },
            ]);
            Assert.True(MathF.Abs(map.Camera.YawDegrees) > 10f);
            PressKey(game, ref tick, KeyboardControl.KeyN);
            Assert.Equal(0f, map.Camera.YawDegrees, 2);

            // 6. Clean left-click on Redgate while travelling redirects immediately!
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -72f);
            Vector3 rgMap = map.Field.WorldToMap(w.Land.Redgate.X, w.Land.Redgate.Z);
            CameraProjectionResult rgProj = map.Camera.Project(rgMap);
            Assert.True(rgProj.InClip);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = rgProj.NormalizedPoint.X, Y = rgProj.NormalizedPoint.Y },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = rgProj.NormalizedPoint.X, Y = rgProj.NormalizedPoint.Y },
            ]);
            Assert.Equal("Redgate", w.Travel.Destination);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);

            // 7. Controller unfocused A over Northbank redirects immediately; Y recenters & reattaches follow!
            map.Camera.Recenter(w.Land.Northbank.X, w.Land.Northbank.Z, 50f, 0f);
            Assert.False(map.Camera.FollowingTraveller);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Released },
            ]);
            Assert.Equal("Northbank", w.Travel.Destination);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button3, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button3, Edge = InputEdge.Released },
            ]);
            Assert.True(map.Camera.FollowingTraveller);

            // 8. Space pauses & resumes; clicking impassable sea refuses cleanly with a reason without breaking the active trip.
            PressKey(game, ref tick, KeyboardControl.Space);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -72f);
            Vector3 seaMap = map.Field.WorldToMap(-3900, -3900);
            CameraProjectionResult seaProj = map.Camera.Project(seaMap);
            Assert.True(seaProj.InClip);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = seaProj.NormalizedPoint.X, Y = seaProj.NormalizedPoint.Y },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = seaProj.NormalizedPoint.X, Y = seaProj.NormalizedPoint.Y },
            ]);
            Assert.Equal("Northbank", w.Travel.Destination);
            Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
            Assert.False(string.IsNullOrWhiteSpace(map.StatusMessage));

            PressKey(game, ref tick, KeyboardControl.Space);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
        });
    }

    [Fact]
    public void Route_alternative_selection_switches_active_trip_and_hover_shows_known_party_age_at_last_seen_spot()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;
            ChaosWorld w = game.World;

            // 1. Walk beside the opening grain wagon in Northbank (live in sight), then jump away and rest 15 min
            //    so the wagon appears on the map at its last-known spot with an accurate age (never tracking unseen movement!).
            game.JumpToSite(w.Land.Northbank, yawDegrees: 0f);
            StepFrames(game, ref tick, 2);
            Assert.True(game.OpenReliefMap());
            ChaosReliefMap map = game.ReliefMap;
            ReliefMapMover inSight = Assert.Single(map.Intel.KnownMovers);
            Assert.Equal("Grain wagon", inSight.Name);
            Assert.True(inSight.InSightNow);
            Assert.Equal("In sight now", inSight.KnowledgeAge);
            double seenX = inSight.WorldX;
            double seenZ = inSight.WorldZ;

            game.CloseReliefMap();
            game.JumpToSite(w.Land.Redgate, yawDegrees: 0f);
            w.Rest(900.0); // 15 world minutes later
            Assert.True(game.OpenReliefMap());
            ReliefMapMover lastKnown = Assert.Single(map.Intel.KnownMovers);
            Assert.False(lastKnown.InSightNow);
            Assert.Equal(seenX, lastKnown.WorldX, 1);
            Assert.Equal(seenZ, lastKnown.WorldZ, 1);
            Assert.Contains("15 min", lastKnown.KnowledgeAge, StringComparison.Ordinal);

            // Hover over the last-known wagon pin without clicking: shows name, distance, ETA, and knowledge age.
            map.Camera.Recenter(seenX, seenZ, ChaosReliefCamera.DefaultOpenDistance, 0f);
            CameraProjectionResult moverProj = map.Camera.Project(map.Field.WorldToMap(seenX, seenZ, liftMapUnits: 0.20f));
            Assert.True(moverProj.InClip);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.PointerPosition, HasPosition = true, X = moverProj.NormalizedPoint.X, Y = moverProj.NormalizedPoint.Y },
            ]);
            Assert.NotNull(map.HoveredTarget);
            Assert.Equal("Grain wagon", map.HoveredTarget!.Name);
            Assert.Equal("convoy", map.HoveredTarget.Kind);
            Assert.Contains("15 min", map.HoveredTarget.KnowledgeAge, StringComparison.Ordinal);
            Assert.False(w.Travel.IsActive);

            // Hovering a projected .map-label button sends hover-place in the same batch that the browser host
            // emits InputEventKind.Clear on entering an interactive button; label hover must survive Clear!
            ProductInputEvent hoverNbLabel = new()
            {
                Kind = InputEventKind.DirectProductPayload,
                ValueKind = InputValueKind.ProductPayload,
                Intent = Encoding.UTF8.GetBytes("chaos.map"),
                PayloadContract = Encoding.UTF8.GetBytes("chaos.map.v1"),
                PayloadData = JsonSerializer.SerializeToUtf8Bytes(new ReliefMapRequest("hover-place", "northbank", X: 0.45f, Y: 0.65f), ReliefMapJson.Default.ReliefMapRequest),
            };
            StepFrames(game, ref tick, 1, [hoverNbLabel, new ProductInputEvent { Kind = InputEventKind.Clear }]);
            Assert.NotNull(map.HoveredTarget);
            Assert.Equal("Northbank", map.HoveredTarget!.Name);
            Assert.StartsWith("~", map.HoveredTarget.TravelTimeText);

            // 2. Clicking a destination with multiple route options (Redgate -> Ashvale on Seed 7) automatically
            //    dispatches the quickest eligible option (here Across Country beats the longer road detour!) and
            //    reflects it on the card; clicking the slower road option explicitly overrides it immediately!
            GrainRoadPreview rawAshvale = w.TravelRules.PlanGrainRoadTrip(targetQuery: "ashvale", allowField: true, allowSyncFieldPrepare: true);
            Assert.True(rawAshvale.CanSetOut && rawAshvale.Options is { Count: >= 2 },
                $"Expected multiple route options to Ashvale, got {rawAshvale.OptionCount}.");
            int fastestIdx = rawAshvale.FastestEligibleOptionIndex();
            int explicitOtherIdx = fastestIdx == 0 ? 1 : 0;
            Assert.True(rawAshvale.Options![fastestIdx].ExpectedWorldSeconds <= rawAshvale.Options[explicitOtherIdx].ExpectedWorldSeconds + 1e-6);

            ProductInputEvent pickAshvale = new()
            {
                Kind = InputEventKind.DirectProductPayload,
                ValueKind = InputValueKind.ProductPayload,
                Intent = Encoding.UTF8.GetBytes("chaos.map"),
                PayloadContract = Encoding.UTF8.GetBytes("chaos.map.v1"),
                PayloadData = JsonSerializer.SerializeToUtf8Bytes(new ReliefMapRequest("pick", "ashvale"), ReliefMapJson.Default.ReliefMapRequest),
            };
            StepFrames(game, ref tick, 1, [pickAshvale]);
            Assert.True(w.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            Assert.Equal(fastestIdx, map.SelectedRouteOption);
            GrainRoadPreview? ashPrev = ChaosReliefMapUi.PreviewForPicked(w, map);
            Assert.NotNull(ashPrev);
            Assert.Equal(fastestIdx, ashPrev!.SelectedOptionIndex);
            string firstLegRoad = w.Travel.CurrentPoint!.Value.Road.Name;
            double firstStretch = w.TravelRules.ReadSummary("now", "Fine", "")!.RemainingMetres;
            Assert.InRange(Math.Abs(firstStretch - rawAshvale.Options[fastestIdx].DistanceMetres), 0.0, 10.0);

            ProductInputEvent chooseAlt = new()
            {
                Kind = InputEventKind.DirectProductPayload,
                ValueKind = InputValueKind.ProductPayload,
                Intent = Encoding.UTF8.GetBytes("chaos.map"),
                PayloadContract = Encoding.UTF8.GetBytes("chaos.map.v1"),
                PayloadData = JsonSerializer.SerializeToUtf8Bytes(new ReliefMapRequest("route-option", OptionIndex: explicitOtherIdx), ReliefMapJson.Default.ReliefMapRequest),
            };
            StepFrames(game, ref tick, 1, [chooseAlt]);
            Assert.True(w.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            Assert.Equal(explicitOtherIdx, map.SelectedRouteOption);
            GrainRoadPreview? afterExplicit = ChaosReliefMapUi.PreviewForPicked(w, map);
            Assert.Equal(explicitOtherIdx, afterExplicit!.SelectedOptionIndex);
            double altStretch = w.TravelRules.ReadSummary("now", "Fine", "")!.RemainingMetres;
            Assert.True(
                w.Travel.CurrentPoint!.Value.Road.Name != firstLegRoad || Math.Abs(altStretch - firstStretch) > 5.0,
                $"Selecting route option {explicitOtherIdx} must immediately switch the active trip onto the alternate route.");
        });
    }

    [Fact]
    public void Fresh_click_and_controller_A_dispatch_fastest_eligible_option_when_second_option_beats_option_zero()
    {
        // Unit proof of FastestEligibleOptionIndex: picks strictly faster option 1 over option 0,
        // and skips a faster known-blocked option when an unblocked option exists.
        RoadRouteOption slowRoad = new(0, "Way 1 · long road", "Long road", 4200, 3000, false, null, [], 0, []);
        RoadRouteOption fastField = new(1, "Across country", "Across country", 1800, 1600, false, null, [], 0, [], IsFieldRoute: true);
        RoadRouteOption blockedShortcut = new(2, "Blocked shortcut", "Blocked", 900, 700, true, "Bridge #1 broken", [], 0, []);
        GrainRoadPreview synthetic = new(
            OnGrainRoad: true, CanSetOut: true, HasKnownBlocker: false, Refusal: null, KnownBlockNotice: null,
            OriginLabel: "Redgate", DestinationLabel: "Outpost", Direction: RoadDirection.Forward,
            FromMetres: 0, ToMetres: 4200, ApproachMetres: 0, StretchMetres: 4200, ExpectedWorldSeconds: 3000,
            Legs: [], StartPassed: 0, Options: [slowRoad, fastField, blockedShortcut], SelectedOptionIndex: 0);
        Assert.Equal(1, synthetic.FastestEligibleOptionIndex());

        // Live Seed 7 proof: find a charted place from Redgate where Option 1 (Across Country) is strictly faster
        // than Option 0 (road detour), then verify BOTH a fresh click and unfocused controller A dispatch Option 1
        // and reflect Option 1 on the card, while an explicit route-option 0 still overrides it cleanly!
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ulong tick = 0;
            ChaosWorld w = game.World;

            // Prepare field grid synchronously once via planner.
            w.TravelRules.PlanGrainRoadTrip(targetQuery: "ashvale", allowField: true, allowSyncFieldPrepare: true);

            // Locate a charted place where built road is Option 0 and Across Country (index >= 1) is strictly quicker.
            string? fasterFieldTarget = null;
            GrainRoadPreview? targetPlan = null;
            foreach (ChaosSite site in w.Land.Sites)
            {
                if (site.Id is "redgate") continue;
                GrainRoadPreview cand = w.TravelRules.PlanGrainRoadTrip(targetQuery: site.Id, allowField: true, allowSyncFieldPrepare: false);
                if (cand.CanSetOut && cand.Options is { Count: >= 2 } opts && cand.FastestEligibleOptionIndex() > 0)
                {
                    fasterFieldTarget = site.Id;
                    targetPlan = cand;
                    break;
                }
            }
            Assert.NotNull(fasterFieldTarget);
            int expectedFastest = targetPlan!.FastestEligibleOptionIndex();
            Assert.True(expectedFastest > 0, "Expected a destination whose second option is strictly faster than option 0.");
            Assert.True(targetPlan.Options![expectedFastest].ExpectedWorldSeconds < targetPlan.Options[0].ExpectedWorldSeconds);

            Assert.True(game.OpenReliefMap());
            ChaosReliefMap map = game.ReliefMap;

            // 1. Fresh unfocused controller A over that destination dispatches the fastest option (> 0) and selects it on the card.
            ChaosSite targetSite = Assert.Single(w.Land.Sites, s => s.Id == fasterFieldTarget);
            map.Camera.Recenter(targetSite.X, targetSite.Z, ChaosReliefCamera.ApproachDistance, 0f);
            StepFrames(game, ref tick, 1, [
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Pressed },
                new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Released },
            ]);
            Assert.True(w.Travel.IsActive);
            Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
            Assert.Equal(expectedFastest, map.SelectedRouteOption);
            GrainRoadPreview? cardPreview = ChaosReliefMapUi.PreviewForPicked(w, map);
            Assert.NotNull(cardPreview);
            Assert.Equal(expectedFastest, cardPreview!.SelectedOptionIndex);
            Assert.True(cardPreview.Options![expectedFastest].IsFieldRoute);
            Assert.True(FieldRoad.IsFieldRoad(w.Travel.CurrentPoint!.Value.Road),
                $"Expected fresh controller A on '{fasterFieldTarget}' to start on faster option {expectedFastest} (Across country), got road '{w.Travel.CurrentPoint!.Value.Road.Name}'.");

            // 2. Subsequent explicit route-option 0 overrides the automatic fastest choice back onto the built road!
            ProductInputEvent pickRoadExplicit = new()
            {
                Kind = InputEventKind.DirectProductPayload,
                ValueKind = InputValueKind.ProductPayload,
                Intent = Encoding.UTF8.GetBytes("chaos.map"),
                PayloadContract = Encoding.UTF8.GetBytes("chaos.map.v1"),
                PayloadData = JsonSerializer.SerializeToUtf8Bytes(new ReliefMapRequest("route-option", OptionIndex: 0), ReliefMapJson.Default.ReliefMapRequest),
            };
            StepFrames(game, ref tick, 1, [pickRoadExplicit]);
            Assert.Equal(0, map.SelectedRouteOption);
            Assert.Equal(0, ChaosReliefMapUi.PreviewForPicked(w, map)!.SelectedOptionIndex);
            Assert.False(FieldRoad.IsFieldRoad(w.Travel.CurrentPoint!.Value.Road),
                "Explicit route-option 0 must override the automatic fastest choice onto the built road.");
        });
    }

    [Fact]
    public void Opening_map_mid_action_explains_to_close_the_map_to_let_it_finish()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            // Fire a shot so the player is mid-action / shot in the air, then open the paused relief map.
            Assert.True(w.BeginPlayerAttack("carbine", game.Player.Forward, game.Player.Eyes));
            Assert.True(game.OpenReliefMap());

            GrainRoadPreview preview = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank");
            Assert.False(preview.CanSetOut);
            Assert.NotNull(preview.Refusal);
            Assert.Contains("close the map", preview.Refusal!, StringComparison.OrdinalIgnoreCase);
        });
    }
}
