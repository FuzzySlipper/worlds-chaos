using System.Numerics;
using Chaos.Land;
using Chaos.Map;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Land;
using RustyWorlds.Roads;
using Xunit;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Proofs for #13142 Landing 1 (Roads that join):
/// - Real bidirectional RoadNetwork links derived strictly from built ChaosLand roads across seeds 7, 11, and 23
/// - Genuine gaps (disconnected components, off-road outposts, overpasses, water) never bridged falsely
/// - Multi-option route previews and automatic detours around known broken bridges (via synthetic 2-way network)
/// - Multi-leg trips across junctions to Winter Porte &amp; districts, mid-trip reroutes, save/reload, and non-grain bridge breaks
/// - Chased refusal ("They're still after you.") preserved for every road destination.
/// </summary>
public sealed class RoadNetworkTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(7UL)]
    [InlineData(11UL)]
    [InlineData(23UL)]
    public void Built_road_network_links_both_ways_and_leaves_real_gaps_across_seeds_7_11_and_23(ulong seed)
    {
        ChaosLand land = LandTests.ReadOnlySeed(seed);
        ChaosValleyLayout layout = new(land);
        RoadNetwork net = layout.TravelNetwork;

        Assert.True(layout.BuiltRoadCount >= 11, $"Seed {seed}: expected >= 11 built roads (10 core + earned secondary), got {layout.BuiltRoadCount}.");
        Assert.True(net.Junctions.Count >= 10, $"Seed {seed}: expected >= 10 real junctions, got {net.Junctions.Count}.");

        // Every derived junction must connect distinct roads on dry, level ground outside bridge river spans,
        // and EVERY pair of links inside a junction must meet within RoadTravel's 0.05 m leg-connection tolerance!
        foreach (RoadJunction j in net.Junctions)
        {
            Assert.True(j.Links.Count >= 2);
            for (int i = 0; i < j.Links.Count; i++)
            {
                OnRoad link = j.Links[i];
                Assert.False(layout.IsInsideAnyBridgeSpan(link.Road, link.Metres),
                    $"Seed {seed} {j.Name} on {link.Road.Name} lies inside a bridge river span.");
                Vector3 pi = link.At().Feet;
                Assert.False(land.ColumnAt(pi.X, pi.Z).IsUnderWater, $"Seed {seed} {j.Name} on {link.Road.Name} lies in water.");
                for (int k = i + 1; k < j.Links.Count; k++)
                {
                    Vector3 pk = j.Links[k].At().Feet;
                    double gap = double.Hypot((double)pi.X - pk.X, (double)pi.Z - pk.Z);
                    Assert.True(gap <= 0.05,
                        $"Seed {seed} {j.Name} link pair ({link.Road.Name}, {j.Links[k].Road.Name}) gap {gap:F4} m exceeds RoadTravel 0.05 m tolerance.");
                    Assert.True(Math.Abs(pi.Y - pk.Y) <= ChaosValleyLayout.JunctionMaxVerticalMetres + 0.01,
                        $"Seed {seed} {j.Name} vertical mismatch {Math.Abs(pi.Y - pk.Y):F2} m exceeds limit.");
                }
            }
        }

        // Verify symmetric reachability (A -> B iff B -> A with identical distance) AND executable leg transitions (<= 0.05 m) across all RoadPlaces.
        SimplePolicy policy = new(1.4);
        List<string> placeNames = [.. net.Places.Select(p => p.Name)];
        foreach (string a in placeNames)
        foreach (string b in placeNames)
        {
            if (a == b) continue;
            RouteChoices fwd = net.Routes(net.PlaceNamed(a), b, 0, policy, maxRoutes: 2);
            RouteChoices rev = net.Routes(net.PlaceNamed(b), a, 0, policy, maxRoutes: 2);
            Assert.Equal(fwd.HasRoute, rev.HasRoute);
            if (fwd.HasRoute)
            {
                Assert.Equal(fwd.Best!.Distance, rev.Best!.Distance, 1);
                AssertLegsMeetWithinTravelTolerance(fwd.Best.Legs, $"Seed {seed} {a}->{b}");
                AssertLegsMeetWithinTravelTolerance(rev.Best!.Legs, $"Seed {seed} {b}->{a}");
            }
        }

        if (seed == 7)
        {
            // Seed 7: 10 core roads + Ashvale & Stonebridge lanes + 2 earned valley cross-links; Millford & Highwatch stay cut off!
            Assert.Equal(13, net.Places.Count);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "porte", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("porte"), "redgate", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "utilitarian", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "colonial", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "ashvale", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "stonebridge", 0, policy).HasRoute);
            Assert.False(net.TryGetPlace("millford", out _));
            Assert.False(net.TryGetPlace("highwatch", out _));
        }
        else if (seed == 11)
        {
            // Seed 11: Winter Porte anchors at Millford (separate component from Redgate/Northbank — real gap!), Highwatch lane joins, Stonebridge & Ashvale stay cut off!
            Assert.Equal(13, net.Places.Count);
            Assert.True(net.TryGetPlace("millford", out _));
            Assert.True(net.TryGetPlace("highwatch", out _));
            Assert.False(net.TryGetPlace("stonebridge", out _));
            Assert.False(net.TryGetPlace("ashvale", out _));
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "northbank", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "utilitarian", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("highwatch"), "porte", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("millford"), "porte", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("porte"), "necromancers", 0, policy).HasRoute);
            Assert.False(net.Routes(net.PlaceNamed("redgate"), "porte", 0, policy).HasRoute);
            Assert.False(net.Routes(net.PlaceNamed("redgate"), "highwatch", 0, policy).HasRoute);
            Assert.False(net.Routes(net.PlaceNamed("northbank"), "millford", 0, policy).HasRoute);
        }
        else if (seed == 23)
        {
            // Seed 23: Winter Porte anchors at Highwatch (separate component from Redgate/Northbank — real gap!), Ashvale & Stonebridge lanes join, Millford stays cut off!
            Assert.Equal(14, net.Places.Count);
            Assert.True(net.TryGetPlace("highwatch", out _));
            Assert.True(net.TryGetPlace("ashvale", out _));
            Assert.True(net.TryGetPlace("stonebridge", out _));
            Assert.False(net.TryGetPlace("millford", out _));
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "colonial", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("redgate"), "ashvale", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("highwatch"), "porte", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("stonebridge"), "porte", 0, policy).HasRoute);
            Assert.True(net.Routes(net.PlaceNamed("porte"), "still_current", 0, policy).HasRoute);
            Assert.False(net.Routes(net.PlaceNamed("redgate"), "porte", 0, policy).HasRoute);
            Assert.False(net.Routes(net.PlaceNamed("redgate"), "highwatch", 0, policy).HasRoute);
        }

        output.WriteLine($"Seed {seed}: roads={net.Roads.Count} junctions={net.Junctions.Count} places=[{string.Join(", ", placeNames)}]");
    }

    [Fact]
    public void Junction_derivation_rejects_overpasses_water_bridge_spans_and_gaps_and_merges_three_way_crossroads()
    {
        // 1. Overpass / underpass crossing at (50, 0) with 3.5 m height difference -> must NOT join.
        Road underpass = new("underpass", ChaosMap.Valley, [new Vector3(0, 0, 0), new Vector3(100, 0, 0)]);
        Road overpass = new("overpass", ChaosMap.Valley, [new Vector3(50, 3.5f, -50), new Vector3(50, 3.5f, 50)]);
        IReadOnlyList<RoadJunction> vertical = ChaosValleyLayout.DeriveJunctions(
            [underpass, overpass],
            isWet: (_, _) => false,
            isOnBridgeSpan: (_, _) => false);
        Assert.Empty(vertical);

        // 2. Two roads crossing over water -> must NOT join.
        Road levelA = new("level-a", ChaosMap.Valley, [new Vector3(0, 2, 0), new Vector3(100, 2, 0)]);
        Road levelB = new("level-b", ChaosMap.Valley, [new Vector3(50, 2, -50), new Vector3(50, 2, 50)]);
        IReadOnlyList<RoadJunction> wetCross = ChaosValleyLayout.DeriveJunctions(
            [levelA, levelB],
            isWet: (x, z) => Math.Abs(x - 50) < 5 && Math.Abs(z) < 5,
            isOnBridgeSpan: (_, _) => false);
        Assert.Empty(wetCross);

        // 3. Two roads touching inside a bridge river span -> must NOT join.
        IReadOnlyList<RoadJunction> bridgeCross = ChaosValleyLayout.DeriveJunctions(
            [levelA, levelB],
            isWet: (_, _) => false,
            isOnBridgeSpan: (road, along) => road == levelA && along is >= 45 and <= 55);
        Assert.Empty(bridgeCross);

        // 4. Two roads separated by a 10 m gap -> must NOT join.
        Road eastRoad = new("east", ChaosMap.Valley, [new Vector3(0, 2, 0), new Vector3(45, 2, 0)]);
        Road westRoad = new("west", ChaosMap.Valley, [new Vector3(55, 2, 0), new Vector3(100, 2, 0)]);
        IReadOnlyList<RoadJunction> gapped = ChaosValleyLayout.DeriveJunctions(
            [eastRoad, westRoad],
            isWet: (_, _) => false,
            isOnBridgeSpan: (_, _) => false);
        Assert.Empty(gapped);

        // 5. Three dry level roads meeting at (50, 2, 0) -> merged into ONE 3-way RoadJunction!
        Road branchC = new("branch-c", ChaosMap.Valley, [new Vector3(50, 2.2f, 0), new Vector3(90, 2.2f, 40)]);
        IReadOnlyList<RoadJunction> threeWay = ChaosValleyLayout.DeriveJunctions(
            [levelA, levelB, branchC],
            isWet: (_, _) => false,
            isOnBridgeSpan: (_, _) => false);
        RoadJunction crossroad = Assert.Single(threeWay);
        Assert.Equal(3, crossroad.Links.Count);
        RoadNetwork net = new([levelA, levelB, branchC], threeWay);
        SimplePolicy policy = new(1.4);
        Assert.True(net.Routes(new OnRoad(levelA, 0), new OnRoad(branchC, branchC.Length), 0, policy).HasRoute);
    }

    [Fact]
    public void Offset_dry_near_contact_and_nearby_distinct_contacts_execute_both_ways_through_RoadTravel_SetOut()
    {
        using EngineTestHost host = EngineTestHost.Create();
        SimplePolicy policy = new(1.4);

        // 1. Two level dry roads along X from 0..50 and 51..100 at the same Z (1 m separation, no bridge):
        //    - Direct DeriveJunctions must NOT emit an unexecutable > 0.05 m junction.
        //    - DeriveConnectedNetwork models a real 1 m traversable connecting stretch joined within 0.045 m at both ends,
        //      and RoadTravel.SetOut executes the resulting route cleanly in BOTH directions!
        Road west = new("west-road", ChaosMap.Valley, [new Vector3(0, 5, 0), new Vector3(50, 5, 0)]);
        Road east = new("east-road", ChaosMap.Valley, [new Vector3(51, 5, 0), new Vector3(100, 5, 0)]);

        Assert.Empty(ChaosValleyLayout.DeriveJunctions(
            [west, east],
            isWet: (_, _) => false,
            isOnBridgeSpan: (_, _) => false));

        (IReadOnlyList<Road> links, IReadOnlyList<RoadJunction> junctions) = ChaosValleyLayout.DeriveConnectedNetwork(
            [west, east],
            isWet: (_, _) => false,
            isOnBridgeSpan: (_, _) => false);
        Road linkRoad = Assert.Single(links);
        Assert.Equal(1.0, linkRoad.Length, 3);
        Assert.Equal(2, junctions.Count);

        RoadNetwork offsetNet = new([west, east, linkRoad], junctions);
        RoutePreview fwd = offsetNet.Routes(new OnRoad(west, 0), new OnRoad(east, 49), 0, policy).Best!;
        RoutePreview rev = offsetNet.Routes(new OnRoad(east, 49), new OnRoad(west, 0), 0, policy).Best!;
        Assert.Equal(100.0, fwd.Distance, 2);
        Assert.Equal(100.0, rev.Distance, 2);
        AssertLegsMeetWithinTravelTolerance(fwd.Legs, "offset 0->100");
        AssertLegsMeetWithinTravelTolerance(rev.Legs, "offset 100->0");

        List<RouteLeg> fwdLegs = [.. fwd.Legs.Select(l => l.Leg)];
        List<RouteLeg> revLegs = [.. rev.Legs.Select(l => l.Leg)];

        // 2. Two distinct branches meeting a spine 2 m apart (at X=50 and X=52):
        //    Must NOT merge into a single shifted junction that breaks 0.05 m tolerance; must produce
        //    two exact junctions so B -> C and C -> B both execute cleanly through RoadTravel.SetOut!
        Road spine = new("spine", ChaosMap.Valley, [new Vector3(0, 5, 0), new Vector3(100, 5, 0)]);
        Road branchB = new("branch-b", ChaosMap.Valley, [new Vector3(50, 5, 0), new Vector3(50, 5, 40)]);
        Road branchC = new("branch-c", ChaosMap.Valley, [new Vector3(52, 5, 0), new Vector3(52, 5, -40)]);

        (IReadOnlyList<Road> closeLinks, IReadOnlyList<RoadJunction> closeJunctions) = ChaosValleyLayout.DeriveConnectedNetwork(
            [spine, branchB, branchC],
            isWet: (_, _) => false,
            isOnBridgeSpan: (_, _) => false);
        Assert.Empty(closeLinks);
        Assert.Equal(2, closeJunctions.Count);

        RoadNetwork closeNet = new([spine, branchB, branchC], closeJunctions);
        RoutePreview bToC = closeNet.Routes(new OnRoad(branchB, 40), new OnRoad(branchC, 40), 0, policy).Best!;
        RoutePreview cToB = closeNet.Routes(new OnRoad(branchC, 40), new OnRoad(branchB, 40), 0, policy).Best!;
        Assert.Equal(82.0, bToC.Distance, 2);
        Assert.Equal(82.0, cToB.Distance, 2);
        AssertLegsMeetWithinTravelTolerance(bToC.Legs, "B->C");
        AssertLegsMeetWithinTravelTolerance(cToB.Legs, "C->B");

        host.Call(engine =>
        {
            // Forward 0 -> 100 via SetOut, then Reroute 100 -> 0 back across the 1 m connecting stretch.
            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                game.Start();
                Assert.Null(game.World.Travel.SetOut(fwdLegs, passed: 0, destination: "East end", playback: 60));
                game.World.Travel.Advance(200);
                Assert.Equal(TravelPhase.Arrived, game.World.Travel.Phase);
                Assert.Equal(100.0, game.World.Travel.Distance, 1);

                Assert.Null(game.World.Travel.Reroute(revLegs, destination: "West start", resume: true));
                game.World.Travel.Advance(200);
                Assert.Equal(TravelPhase.Arrived, game.World.Travel.Phase);
                Assert.Equal(200.0, game.World.Travel.Distance, 1);
            }

            // Fresh reverse 100 -> 0 directly via SetOut.
            using (ChaosProduct revGame = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                revGame.Start();
                Assert.Null(revGame.World.Travel.SetOut(revLegs, passed: 0, destination: "West start", playback: 60));
                revGame.World.Travel.Advance(200);
                Assert.Equal(TravelPhase.Arrived, revGame.World.Travel.Phase);
                Assert.Equal(100.0, revGame.World.Travel.Distance, 1);
            }

            // Nearby distinct junctions B -> C (SetOut) and C -> B (Reroute & fresh SetOut).
            using (ChaosProduct closeGame = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                closeGame.Start();
                Assert.Null(closeGame.World.Travel.SetOut([.. bToC.Legs.Select(l => l.Leg)], passed: 0, destination: "Branch C", playback: 60));
                closeGame.World.Travel.Advance(200);
                Assert.Equal(TravelPhase.Arrived, closeGame.World.Travel.Phase);
                Assert.Equal(82.0, closeGame.World.Travel.Distance, 1);

                Assert.Null(closeGame.World.Travel.Reroute([.. cToB.Legs.Select(l => l.Leg)], destination: "Branch B", resume: true));
                closeGame.World.Travel.Advance(200);
                Assert.Equal(TravelPhase.Arrived, closeGame.World.Travel.Phase);
                Assert.Equal(164.0, closeGame.World.Travel.Distance, 1);
            }
        });
    }

    private static void AssertLegsMeetWithinTravelTolerance(IReadOnlyList<RouteLegPreview> legs, string label)
    {
        for (int i = 0; i + 1 < legs.Count; i++)
        {
            Spot end = legs[i].Leg.Road.At(legs[i].Leg.ToMetres, legs[i].Leg.Direction);
            Spot next = legs[i + 1].Leg.Road.At(legs[i + 1].Leg.FromMetres, legs[i + 1].Leg.Direction);
            Assert.Equal(end.Place, next.Place);
            double gap = double.Hypot((double)end.Feet.X - next.Feet.X, (double)end.Feet.Z - next.Feet.Z);
            Assert.True(gap <= 0.05, $"{label} leg {i}->{i + 1} gap {gap:F4} m exceeds RoadTravel 0.05 m tolerance.");
        }
    }

    [Fact]
    public void Two_ways_to_same_place_offers_both_options_and_detours_around_known_broken_bridge()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            // Build a synthetic two-way network: direct road (100 m, Bridge #99 at 48/52 m) + longer dry ridge lane (160 m) joining both ends.
            Road direct = new("direct-road", ChaosMap.Valley,
                [new Vector3(0, 5, 0), new Vector3(100, 5, 0)],
                [new Gate(ChaosValleyLayout.BridgeNorthGateName(99), 48), new Gate(ChaosValleyLayout.BridgeSouthGateName(99), 52)]);
            Road ridgeLane = new("ridge-lane", ChaosMap.Valley,
                [new Vector3(0, 5, 0), new Vector3(50, 5, 62.45f), new Vector3(100, 5, 0)]);
            IReadOnlyList<RoadJunction> junctions = ChaosValleyLayout.DeriveJunctions(
                [direct, ridgeLane],
                isWet: (_, _) => false,
                isOnBridgeSpan: (_, _) => false);
            Assert.Equal(2, junctions.Count);

            RoadNetwork twoWay = new(
                [direct, ridgeLane],
                junctions,
                [
                    new RoadPlace("start", new OnRoad(direct, 0)),
                    new RoadPlace("goal", new OnRoad(direct, 100)),
                ]);

            // 1. Before any break is known: player sees BOTH road ways ordered shortest-first, and can pick Way 2!
            GrainRoadPreview both = w.TravelRules.BuildRoutePreviewFromNetwork(
                twoWay, twoWay.PlaceNamed("start"), twoWay.PlaceNamed("goal"),
                "Start", "Goal", approachLeg: null, firstStartPassed: null, startTime: w.Clock.Now);
            Assert.True(both.CanSetOut);
            Assert.Equal(2, both.OptionCount);
            Assert.Equal(100.0, both.Options![0].DistanceMetres, 1);
            Assert.Equal(ridgeLane.Length, both.Options[1].DistanceMetres, 1);
            Assert.Contains("Way 1", both.Options[0].Label);
            Assert.Contains("Way 2", both.Options[1].Label);

            GrainRoadPreview pickedSecond = both.WithSelectedOption(1);
            Assert.Equal(1, pickedSecond.SelectedOptionIndex);
            Assert.Equal(ridgeLane.Length, pickedSecond.StretchMetres, 1);
            Assert.Equal("ridge-lane", pickedSecond.Legs![0].Road.Name);

            // 2. After Bridge #99 is remembered as broken: planner automatically detours via ridge-lane and explains why!
            w.TravelRules.RestoreKnownBlocks(new KnownRoadBlocksSave([new KnownBridgeBlock(99, w.Clock.Now)]));
            GrainRoadPreview detour = w.TravelRules.BuildRoutePreviewFromNetwork(
                twoWay, twoWay.PlaceNamed("start"), twoWay.PlaceNamed("goal"),
                "Start", "Goal", approachLeg: null, firstStartPassed: null, startTime: w.Clock.Now);
            Assert.True(detour.CanSetOut);
            Assert.False(detour.HasKnownBlocker);
            Assert.Equal(1, detour.OptionCount);
            Assert.Equal("ridge-lane", detour.Legs![0].Road.Name);
            Assert.Contains("Bridge #99", detour.KnownBlockNotice);
        });
    }

    [Fact]
    public void Seed7_multi_leg_trip_to_winter_porte_saves_reroutes_to_district_and_steps_down_grounded()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false));
        try
        {
            host.Call(_ => game.Start());

            // 1. Preview Winter Porte from Redgate on the relief map: 2-leg route (grain-road -> porte-road), zero time elapsed.
            (double porteEta, double savedClock, double savedMetres, double savedElapsed, double savedDistance) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                double clock0 = w.Clock.Now;
                Assert.True(game.OpenReliefMap());
                Assert.True(game.ReliefMap.TryPickNamed("porte", focusCamera: false, out SurveyedPlace? picked));
                Assert.Equal(ChaosPorteSite.SiteId, picked?.PlaceId);

                GrainRoadPreview? toPorte = ChaosReliefMapUi.PreviewForPicked(w, game.ReliefMap);
                Assert.NotNull(toPorte);
                Assert.True(toPorte!.CanSetOut, $"Refused: {toPorte.Refusal}");
                Assert.True(toPorte.Legs is { Count: >= 2 }, "Expected multi-leg route from Redgate to Winter Porte.");
                Assert.Contains(toPorte.Legs!, l => l.Road.Name == ChaosMap.TravelGrainRoadName);
                Assert.Contains(toPorte.Legs!, l => l.Road.Name == ChaosMap.TravelPorteRoadName);
                Assert.Equal(clock0, w.Clock.Now, 3);

                // Set out and travel past the Northbank fork onto porte-road (passing any grain convoy meeting along the way).
                Assert.Null(w.StartOrRerouteMapTravel(toPorte, playback: 16));
                double pastForkSec = (w.Layout.TravelGrainRoad.Length + 300.0) / w.Layout.TravelSpeedAt(w.Clock.Pace);
                TestCrossings.AdvancePassingMeetings(w, pastForkSec);
                w.Travel.Halt("paused on Winter Porte road");

                Assert.Equal(ChaosMap.TravelPorteRoadName, w.Travel.Course!.Value.Road.Name);
                TravelViewSummary sum = w.TravelRules.ReadSummary("now", "Fine", "")!;
                Assert.False(sum.IsGrainRoadOnly);
                Assert.Equal("Winter Porte road", sum.RoadName);
                Assert.Equal("Winter Porte", sum.Destination);

                return (toPorte.ExpectedWorldSeconds, w.Clock.Now, w.Travel.Metres!.Value, w.Travel.Elapsed, w.Travel.Distance);
            });

            // 2. Save & reload mid-trip on porte-road: preserves road, metres, elapsed, distance, and remaining legs!
            string savedJson = host.Call(_ => game.World.SaveJson());
            host.Call(_ => game.Dispose());
            game = host.Call(engine => new ChaosProduct(engine, ChaosWorld.LoadJson(savedJson), loadsIn: 2));

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.Travel.IsActive);
                Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                Assert.Equal(ChaosMap.TravelPorteRoadName, w.Travel.Course!.Value.Road.Name);
                Assert.Equal(savedClock, w.Clock.Now, 3);
                Assert.Equal(savedMetres, w.Travel.Metres!.Value, 3);
                Assert.Equal(savedElapsed, w.Travel.Elapsed, 3);
                Assert.Equal(savedDistance, w.Travel.Distance, 2);
                TravelViewSummary reloadedSum = w.TravelRules.ReadSummary("now", "Fine", "")!;
                Assert.Equal("Redgate", reloadedSum.Origin);
                Assert.Equal("Winter Porte", reloadedSum.Destination);

                // Reversing on porte-road updates the fallback destination label to porte-road's 0-end (Northbank), not stale Winter Porte.
                w.Travel.Reverse(resume: false);
                TravelViewSummary revSum = w.TravelRules.ReadSummary("now", "Fine", "")!;
                Assert.Equal("Northbank", revSum.Destination);

                // 3. Mid-trip reroute from porte-road to Railway Cut (utilitarian district: porte-road -> grain-road -> way-utilitarian)!
                GrainRoadPreview toDistrict = w.TravelRules.PlanGrainRoadTrip(targetQuery: "utilitarian");
                Assert.True(toDistrict.CanSetOut, $"District reroute refused: {toDistrict.Refusal}");
                Assert.Equal(3, toDistrict.Legs!.Count);
                Assert.Equal(ChaosMap.TravelPorteRoadName, toDistrict.Legs[0].Road.Name);
                Assert.Equal(ChaosMap.TravelGrainRoadName, toDistrict.Legs[1].Road.Name);
                Assert.Equal(ChaosMap.DistrictRoadPrefix + "utilitarian", toDistrict.Legs[2].Road.Name);

                Assert.Null(w.StartOrRerouteMapTravel(toDistrict, playback: 16));
                TestCrossings.AdvancePassingMeetings(w, toDistrict.ExpectedWorldSeconds + 60);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Equal(ChaosMap.DistrictRoadPrefix + "utilitarian", w.Travel.Course!.Value.Road.Name);
                Assert.Equal(savedDistance + toDistrict.StretchMetres, w.Travel.Distance, 1.5);
                Assert.Equal(savedElapsed + toDistrict.ExpectedWorldSeconds, w.Travel.Elapsed, 1.5);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            // 4. Verify grounded at Railway Cut and able to depart from the district road back to Redgate!
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Vector3 feet = w.PlayerValleyWorldFeet();
                ChaosSite util = Assert.Single(w.Land.Sites, s => s.Id == "utilitarian");
                Assert.True(double.Hypot(feet.X - util.X, feet.Z - util.Z) < 12.0,
                    $"Expected to land near Railway Cut ({util.X:0},{util.Z:0}), landed at ({feet.X:0},{feet.Z:0}).");

                GrainRoadPreview backToRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(backToRedgate.CanSetOut, $"Departure from Railway Cut refused: {backToRedgate.Refusal}");
                Assert.Contains(backToRedgate.Legs!, l => l.Road.Name == ChaosMap.DistrictRoadPrefix + "utilitarian");
                Assert.Contains(backToRedgate.Legs!, l => l.Road.Name == ChaosMap.TravelGrainRoadName);
            });
            output.WriteLine($"Seed 7 multi-leg porteEta={porteEta:0.0}s saved on porte-road, rerouted to Railway Cut, stepped down cleanly.");
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Seed11_genuine_gap_refuses_cleanly_and_porte_road_bridge_break_stops_live_without_leaking()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Seed 11: Winter Porte sits on a separate road component from Redgate -> plain refusal, zero clock change!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 11, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            double clock0 = w.Clock.Now;

            GrainRoadPreview gap = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte", allowField: false);
            Assert.False(gap.CanSetOut);
            Assert.Contains("No road connects", gap.Refusal!, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(clock0, w.Clock.Now, 3);

            // Jumping to Millford (on seed 11's porte-road component) connects cleanly to Winter Porte!
            ChaosSite millford = Assert.Single(w.Land.Sites, s => s.Id == "millford");
            Vector3 mfLocal = game.Country.JumpToWorld(millford.X, millford.Z);
            game.Player.Place(mfLocal, yawDegrees: 0, onFloor: true);
            w.SyncCubeGroundAfterJump(game.Country, mfLocal, 0f);

            GrainRoadPreview mfToPorte = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte");
            Assert.True(mfToPorte.CanSetOut, $"Millford -> Winter Porte on seed 11 refused: {mfToPorte.Refusal}");
            Assert.Contains(mfToPorte.Legs!, l => l.Road.Name == ChaosMap.TravelPorteRoadName);

            GrainRoadPreview mfToRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate", allowField: false);
            Assert.False(mfToRedgate.CanSetOut);
            Assert.Contains("No road connects", mfToRedgate.Refusal!, StringComparison.OrdinalIgnoreCase);
        });

        // 2. Seed 7: Blasting the Winter Porte road bridge unseen never leaks into preview, stops on dry bank, and marks map!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Assert.NotEmpty(w.Land.WinterPorte.RoadBridges);
            int porteBridgeId = w.Land.WinterPorte.RoadBridges[0].Index;

            // Stand at Northbank roadhead and blast porte-road's bridge unseen.
            Spot nbSpot = w.Layout.TravelGrainRoad.At(10.0);
            Vector3 nbLocal = game.Country.JumpToWorld(nbSpot.Feet.X, nbSpot.Feet.Z);
            game.Player.Place(nbLocal, yawDegrees: 0, onFloor: true);
            w.SyncCubeGroundAfterJump(game.Country, nbLocal, 0f);

            w.DestroyBridge(porteBridgeId);
            Assert.True(w.Land.IsBridgeDestroyed(porteBridgeId));

            GrainRoadPreview blind = w.TravelRules.PlanGrainRoadTrip(targetQuery: "porte");
            Assert.True(blind.CanSetOut);
            Assert.False(blind.HasKnownBlocker, "Unseen broken Winter Porte bridge must never leak into preview.");

            Assert.Null(w.StartOrRerouteMapTravel(blind, playback: 16));
            TestCrossings.AdvancePassingMeetings(w, blind.ExpectedWorldSeconds + 60);
            Assert.Equal(TravelPhase.Blocked, w.Travel.Phase);
            Assert.Equal(ChaosValleyLayout.BridgeNorthGateName(porteBridgeId), w.Travel.Held?.By);
            Assert.True(w.TravelRules.KnownBlockedBridges.ContainsKey(porteBridgeId));

            ReliefMapIntel intel = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
            Assert.Contains(intel.DatedReports, r =>
                r.Summary.Contains($"Bridge #{porteBridgeId} found broken", StringComparison.Ordinal)
                && r.WorldX is not null && r.WorldZ is not null);
        });
    }

    [Fact]
    public void Chased_refusal_holds_for_winter_porte_and_district_destinations()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;

            // Mark Mercer (awake in Redgate square) as a hostile pursuer who actively knows where the player is.
            string watcher = ChaosPeople.MercerOrigin.Name;
            w.NoticingRules.MarkHostile(watcher);
            w.Notices.Touches(watcher, ChaosNoticing.PlayerSubjectId, w.Clock.Now);

            foreach (string dest in (string[])["northbank", "porte", "utilitarian"])
            {
                GrainRoadPreview prev = w.TravelRules.PlanGrainRoadTrip(targetQuery: dest);
                Assert.False(prev.CanSetOut, $"Chased player must not be allowed to set out to '{dest}'.");
                Assert.Equal(ChaosNoticing.ChasedRefusal, prev.Refusal);
            }
        });
    }

    [Fact]
    public void Option_a_secondary_roads_preserve_existing_cubes_and_leave_places_cut_off_across_seeds_7_11_and_23()
    {
        SimplePolicy policy = new(1.4);
        int seedsWithCutOffPlace = 0;
        int seedsWithMeaningfulTwoWay = 0;

        foreach (ulong seed in (ulong[])[7UL, 11UL, 23UL])
        {
            ChaosLand seeded = ChaosLand.Generate(seed);
            LandFields fields = seeded.Fields;

            long tBefore = System.Diagnostics.Stopwatch.GetTimestamp();
            ChaosLand before = ChaosLand.FromFields(seed, fields, includeSecondaryRoads: false);
            double beforeMs = System.Diagnostics.Stopwatch.GetElapsedTime(tBefore).TotalMilliseconds;

            long tAfter = System.Diagnostics.Stopwatch.GetTimestamp();
            ChaosLand after = ChaosLand.FromFields(seed, fields, includeSecondaryRoads: true);
            double afterMs = System.Diagnostics.Stopwatch.GetElapsedTime(tAfter).TotalMilliseconds;

            // Verify existing 10 roads (full cobble width) + all 8 town footprints + all site pads stayed identical to the last 12.5 cm cube!
            int checkedCubes = 0;
            void AssertSameCube(double x, double z, string where)
            {
                ChaosColumn c0 = before.ColumnAt(x, z);
                ChaosColumn c1 = after.ColumnAt(x, z);
                double y0 = ChaosVoxelPitch.Snap(c0.StandY, ChaosVoxelPitch.Medium);
                double y1 = ChaosVoxelPitch.Snap(c1.StandY, ChaosVoxelPitch.Medium);
                Assert.True(Math.Abs(y0 - y1) < 1e-4 && c0.TopMaterial == c1.TopMaterial,
                    $"Seed {seed} cube shifted at {where} ({x:F1},{z:F1}): before=({y0:F3},{c0.TopMaterial}) after=({y1:F3},{c1.TopMaterial})");
                checkedCubes++;
            }

            void CheckRoadCubes(IReadOnlyList<(double X, double Z)> pts, string label, double halfWidth)
            {
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double dx = pts[i + 1].X - pts[i].X, dz = pts[i + 1].Z - pts[i].Z;
                    double len = double.Hypot(dx, dz);
                    if (len < 1e-4) continue;
                    double rx = -dz / len, rz = dx / len;
                    int steps = Math.Max(1, (int)Math.Ceiling(len / 2.0));
                    for (int s = 0; s <= steps; s++)
                    {
                        double f = (double)s / steps;
                        double mx = pts[i].X + dx * f, mz = pts[i].Z + dz * f;
                        AssertSameCube(mx, mz, label);
                        AssertSameCube(mx + rx * 1.5, mz + rz * 1.5, label);
                        AssertSameCube(mx - rx * 1.5, mz - rz * 1.5, label);
                        AssertSameCube(mx + rx * halfWidth, mz + rz * halfWidth, label);
                        AssertSameCube(mx - rx * halfWidth, mz - rz * halfWidth, label);
                    }
                }
            }

            CheckRoadCubes([.. before.PrimaryRoadPoints.Select(p => ((double)p.X, (double)p.Z))], "grain-road", 2.5);
            if (before.WinterPorte.RoadPoints.Length >= 2)
                CheckRoadCubes([.. before.WinterPorte.RoadPoints.Select(p => ((double)p.X, (double)p.Z))], "porte-road", 2.0);
            foreach (ChaosTownSite dist in before.TownSites)
            {
                if (dist.Approach is { Line.Count: >= 2 } app)
                    CheckRoadCubes([.. app.Line.Select(p => (p.X, p.Z))], $"way-{dist.Set}", 2.0);
                for (double z = dist.Origin.Z; z <= dist.Origin.Z + dist.Depth; z += 4.0)
                    for (double x = dist.Origin.X; x <= dist.Origin.X + dist.Width; x += 4.0)
                        AssertSameCube(x, z, $"town-{dist.Set}");
            }
            foreach (ChaosSitePad pad in before.SitePads)
                for (double dz = -pad.Radius; dz <= pad.Radius; dz += 4.0)
                    for (double dx = -pad.Radius; dx <= pad.Radius; dx += 4.0)
                        if (dx * dx + dz * dz <= pad.Radius * pad.Radius)
                            AssertSameCube(pad.X + dx, pad.Z + dz, $"pad-{pad.Id}");
            for (double dz = -20; dz <= 20; dz += 4.0)
                for (double dx = -20; dx <= 20; dx += 4.0)
                    AssertSameCube(before.PorteSite.X + dx, before.PorteSite.Z + dz, "site-porte");

            ChaosValleyLayout layout = new(after);
            RoadNetwork net = layout.TravelNetwork;
            Assert.NotEmpty(after.SecondaryRoads);
            output.WriteLine($"SEED {seed}: before={beforeMs:F0}ms after={afterMs:F0}ms (+{afterMs - beforeMs:F0}ms) checkedCubes={checkedCubes} builtRoads={layout.BuiltRoadCount} secondary={after.SecondaryRoads.Count} junctions={net.Junctions.Count} places={net.Places.Count}");
            foreach (ChaosSecondaryRoad sec in after.SecondaryRoads)
            {
                int jCount = net.TryGetRoad(sec.Id, out Road? r) ? net.JunctionsOn(r!).Count : 0;
                Assert.True(jCount >= (sec.IsCrossLink ? 2 : 1),
                    $"Seed {seed} secondary road {sec.Id} expected >= {(sec.IsCrossLink ? 2 : 1)} junctions, got {jCount}.");
                output.WriteLine($"  + {(sec.IsCrossLink ? "BYWAY" : "SPUR "),5} {sec.Id,-14} \"{sec.DisplayName}\" ({sec.StartLabel} <-> {sec.EndLabel}) len={sec.Road.Length:F0}m junc={jCount} cut={sec.Road.MostCut:F1}m fill={sec.Road.MostFilled:F1}m grade={sec.Road.Steepest:F2} bridges={sec.Road.Crossings.Count(c => !c.Ford && !double.IsNegativeInfinity(c.WaterSurface))}");
            }

            int cutOffCount = 0;
            foreach (ChaosSite s in after.Sites.Where(x => x.Kind == ChaosSiteKind.Outpost))
            {
                bool onNet = net.TryGetPlace(s.Id, out _);
                if (!onNet) cutOffCount++;
                layout.ProjectNetworkRoad(s.X, s.Z, out _, out double dist);
                output.WriteLine($"  outpost {s.Id,-12} onNet={onNet} nearestRoadDist={dist:F0}m");
            }
            if (cutOffCount > 0) seedsWithCutOffPlace++;

            bool redgateToPorte = net.Routes(net.PlaceNamed("redgate"), "porte", 0, policy, maxRoutes: 2).HasRoute;
            int rawTwoWayPairs = 0;
            int meaningfulTwoWayPairs = 0;
            List<string> pNames = [.. net.Places.Select(p => p.Name)];
            for (int i = 0; i < pNames.Count; i++)
                for (int j = i + 1; j < pNames.Count; j++)
                {
                    RouteChoices choices = net.Routes(net.PlaceNamed(pNames[i]), pNames[j], 0, policy, maxRoutes: 8);
                    if (choices.Options.Count >= 2) rawTwoWayPairs++;
                    if (ChaosTravelRules.FilterDistinctAlternatives(choices.Options, maxShown: 3).Count >= 2)
                        meaningfulTwoWayPairs++;
                }
            if (meaningfulTwoWayPairs > 0) seedsWithMeaningfulTwoWay++;
            output.WriteLine($"  redgate->porte={redgateToPorte} rawTwoWayPairs={rawTwoWayPairs} meaningfulTwoWayPairs={meaningfulTwoWayPairs} cutOffOutposts={cutOffCount}");
        }
        Assert.True(seedsWithCutOffPlace >= 1, "At least one seed must leave a place genuinely cut off from the road network.");
        Assert.True(seedsWithMeaningfulTwoWay >= 2, "Expected meaningful distinct 2-way road pairs across at least 2 of seeds 7, 11, 23.");
    }

    [Fact]
    public void Seed7_real_two_way_valley_route_and_outpost_lane_travel_step_down_and_return()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false));
        try
        {
            host.Call(_ =>
            {
                game.Start();
                ChaosWorld w = game.World;
                Assert.True(game.OpenReliefMap());

                // 1. Real two-way road choice on seeded valley 7: Redgate -> Survey Strand must drop the trivial +45 m
                //    corner-clip, keep 2 distinct road ways named by where they differ, and offer Across country beside them!
                GrainRoadPreview toSurvey = w.TravelRules.PlanGrainRoadTrip(targetQuery: "colonial");
                Assert.True(toSurvey.CanSetOut, $"Redgate -> Survey Strand refused: {toSurvey.Refusal}");
                RoadRouteOption[] roadOpts = [.. toSurvey.Options!.Where(o => !o.IsFieldRoute)];
                Assert.Equal(2, roadOpts.Length);
                Assert.NotEqual(roadOpts[0].Summary, roadOpts[1].Summary);
                Assert.True(roadOpts[1].DistanceMetres - roadOpts[0].DistanceMetres >= 400.0,
                    $"Expected meaningful distance difference between competing ways, got {roadOpts[1].DistanceMetres - roadOpts[0].DistanceMetres:F0} m.");
                GrainRoadPreview way2 = toSurvey.WithSelectedOption(1);
                Assert.Equal(1, way2.SelectedOptionIndex);
                Assert.NotEqual(
                    string.Join(",", toSurvey.Legs!.Select(l => l.Road.Name)),
                    string.Join(",", way2.Legs!.Select(l => l.Road.Name)));
                output.WriteLine($"Seed 7 Redgate -> Survey Strand ({toSurvey.OptionCount} ways):");
                foreach (RoadRouteOption opt in toSurvey.Options!)
                    output.WriteLine($"  - {opt.Label} ({opt.DistanceMetres:F0} m)");

                // 2. Travel along a newly connected outpost lane (Stonebridge) and step down onto live 12.5 cm cube ground!
                GrainRoadPreview toStonebridge = w.TravelRules.PlanGrainRoadTrip(targetQuery: "stonebridge");
                Assert.True(toStonebridge.CanSetOut, $"Redgate -> Stonebridge refused: {toStonebridge.Refusal}");
                Assert.Contains(toStonebridge.Legs!, l => l.Road.Name == "byway-stonebridge");
                Assert.Null(w.StartOrRerouteMapTravel(toStonebridge, playback: 16));
                TestCrossings.AdvancePassingMeetings(w, toStonebridge.ExpectedWorldSeconds + 60);
                Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                Assert.Null(w.Travel.StepDown());
            });
            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.False(w.Travel.IsActive);
                Vector3 feet = w.PlayerValleyWorldFeet();
                Assert.False(w.Land.ColumnAt(feet.X, feet.Z).IsUnderWater, "Outpost step-down must land on dry ground.");
                ChaosSite stonebridge = Assert.Single(w.Land.Sites, s => s.Id == "stonebridge");
                Assert.True(double.Hypot(feet.X - stonebridge.X, feet.Z - stonebridge.Z) < 28.0,
                    $"Expected to land beside Stonebridge ({stonebridge.X:0},{stonebridge.Z:0}), landed at ({feet.X:0},{feet.Z:0}).");

                // Can set out cleanly from Stonebridge back to Redgate!
                GrainRoadPreview back = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate");
                Assert.True(back.CanSetOut, $"Return from Stonebridge to Redgate refused: {back.Refusal}");
                Assert.Contains(back.Legs!, l => l.Road.Name == "byway-stonebridge");
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    private sealed class SimplePolicy(double speed) : IRoutePolicy
    {
        public bool MayUse(RouteLeg leg, out string? whyNot) { whyNot = null; return true; }
        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot) { whyNot = null; return true; }
        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) => new(speed);
    }
}
