using System.Numerics;
using Chaos.Land;
using Chaos.Map;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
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
            Assert.Empty(map.Intel.KnownMovers);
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

            // A picks center, X clears, Y recenters, B closes.
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button0, Edge = InputEdge.Pressed }]);
            Assert.NotNull(map.PickedPlace);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed }]);
            Assert.Null(map.PickedPlace);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button3, Edge = InputEdge.Pressed }]);
            Assert.InRange(Math.Abs(map.Camera.FocusWorldX - padStartX), 0, 1.0);
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button1, Edge = InputEdge.Pressed }]);
            Assert.False(game.IsReliefMapOpen);

            // 3. Pointer: click picks, drag pans without false pick, right-drag orbits, wheel zooms.
            game.ControlReliefMap("open");
            map.Camera.Recenter(game.Country.Land.Redgate.X, game.Country.Land.Redgate.Z, 40f, 0f, -58f);
            StepFrames(game, ref tick, 1,
            [
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Pressed, HasPosition = true, X = 0.5f, Y = 0.5f },
                new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Primary, Edge = InputEdge.Released, HasPosition = true, X = 0.5f, Y = 0.5f },
            ]);
            Assert.NotNull(map.PickedPlace);
            Assert.Equal("redgate", map.PickedPlace!.PlaceId);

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

            // 4. Typed commands: reproducible picks & round-trip.
            string pickRes = game.PickReliefMapNamed("porte", focus: true);
            Assert.Contains("Winter Porte", pickRes);
            string zoomRes = game.ZoomReliefMap("approach");
            Assert.Contains("Street approach", zoomRes);
            string rtRes = game.RoundTripReliefMapNamed("porte");
            Assert.Contains("visible=True", rtRes);
            Assert.Contains("hit=True", rtRes);
            string closeRes = game.ControlReliefMap("close");
            Assert.Contains("open=False", closeRes);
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
    public void Single_wheel_notch_zooms_about_twenty_percent()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong tick = 0;

            PressKey(game, ref tick, KeyboardControl.KeyM);
            ChaosReliefMap map = game.ReliefMap;
            map.Camera.Recenter(0, 0, 60f, 0f, -58f);

            // Browser host clamps each wheel notch to ±64 units.
            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Wheel, Y = -64f }]);
            float inRatio = map.Camera.Distance / 60f;
            Assert.InRange(inRatio, 0.78f, 0.85f);

            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Wheel, Y = 64f }]);
            Assert.InRange(map.Camera.Distance, 59.5f, 60.5f);

            StepFrames(game, ref tick, 1, [new ProductInputEvent { Kind = InputEventKind.Wheel, Y = 64f }]);
            float outRatio = map.Camera.Distance / 60f;
            Assert.InRange(outRatio, 1.17f, 1.25f);
        });
    }
}
