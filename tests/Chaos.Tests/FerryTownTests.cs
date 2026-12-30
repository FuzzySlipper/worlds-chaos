using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine.Input;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.Tests;

// The streaming walk measures a real-time deadline. Avoid competing with
// other full valleys for the same workers while measuring it.
[CollectionDefinition("Winter Porte streaming", DisableParallelization = true)]
public sealed class FerryStreamingCollection { }

[Collection("Winter Porte streaming")]
public sealed class FerryTownTests
{
    [Fact]
    public void Seed7_places_Winter_Porte_on_harbour_with_terraced_ground_and_routed_road_from_Northbank()
    {
        ChaosLand land = LandTests.ReadOnlySeed(7);
        ChaosPorteSite porte = land.WinterPorte;

        Assert.False(porte.UsedFallback);
        Assert.Equal(1468.0, porte.AnchorX);
        Assert.Equal(-2724.0, porte.AnchorZ);
        Assert.Equal(4.25, porte.QuayFloor, 4);
        Assert.Equal([4.25f, 5.75f, 7.25f], porte.RowFloors);
        Assert.Equal("northbank", porte.NearestSiteId);
        Assert.True(porte.GateWidth >= 1.25f);
        Assert.Contains(land.Sites, s => s.Id == ChaosPorteSite.SiteId && s.Kind == ChaosSiteKind.Port);

        // Open sea stays untouched in front of the quay, while inland rows step up in terraces (not one flat pad).
        foreach (int dx in (int[])[-26, 0, 26])
            Assert.Equal(ChaosWaterKind.Sea, land.ColumnAt(porte.AnchorX + dx, porte.AnchorZ - 22).WaterKind);

        double yRow0Rear = land.HeightAt(porte.AnchorX, porte.AnchorZ + 13.0);
        double yRow1 = land.HeightAt(porte.AnchorX, porte.OriginZ + 28.0 + 14.0);
        double yRow2 = land.HeightAt(porte.AnchorX, porte.OriginZ + 56.0 + 14.0);
        double yGateOut = land.HeightAt(porte.GateWorld.X, porte.GateWorld.Z + 2.0);

        Assert.Equal(porte.RowFloors[0] - ChaosPorteSite.PavingUnderMetres, yRow0Rear, 0.01);
        Assert.Equal(porte.RowFloors[1] - ChaosPorteSite.PavingUnderMetres, yRow1, 0.01);
        Assert.Equal(porte.RowFloors[2] - ChaosPorteSite.PavingUnderMetres, yRow2, 0.01);
        Assert.True(yRow0Rear < yRow1 && yRow1 < yRow2, $"Expected rising terraces, got {yRow0Rear:F2}, {yRow1:F2}, {yRow2:F2}.");
        Assert.Equal(porte.RowFloors[2], yGateOut, 0.01);

        // Incoming routed road runs dry from Northbank to the South Gate with intact river bridges and gentle grade.
        Assert.True(porte.RoadLength > 1000.0);
        Assert.True(porte.RoadMaxGrade <= 0.25, $"Expected road grade <= 25%, got {porte.RoadMaxGrade:P1}.");
        Road road = porte.BuildIncomingRoad(ChaosMap.PorteRoadName, ChaosMap.Valley);
        Assert.Equal(porte.GateWorld.X, road.Points[^1].X, 0.25f);
        Assert.Equal(porte.GateWorld.Z, road.Points[^1].Z, 0.25f);
        Assert.Equal(porte.GateWorld.Y, road.Points[^1].Y, 0.25f);

        for (double along = 0; along <= road.Length; along += 6.0)
        {
            Vector3 p = road.At(along).Feet;
            ChaosColumn col = land.ColumnAt(p.X, p.Z);
            Assert.True(col.CanStandDry, $"Ferry road wet at {along:F1} m ({p.X:F1},{p.Z:F1}): {col.WaterKind}.");
            Assert.True(col.IsOnRoad || col.IsOnSitePad, $"Ferry road left graded corridor at {along:F1} m.");
            // Chest height must never hit Redgate/Northbank walls.
            uint slot = land.Structures.SampleAt(p.X, p.Y + 1.2, p.Z);
            Assert.True(slot == 0 || slot == ChaosStructureSlot.BridgeStone,
                $"Ferry road hit structure slot {slot} at {along:F1} m ({p.X:F1},{p.Y:F1},{p.Z:F1}).");
        }
    }

    [Fact]
    public void Multi_seed_placement_always_finds_terraced_site_with_routed_road()
    {
        foreach (ulong seed in new ulong[] { 1, 2, 7, 11, 19, 30 })
        {
            ChaosLand land = LandTests.ReadOnlySeed(seed);
            ChaosPorteSite porte = land.WinterPorte;
            Assert.Equal(3, porte.RowFloors.Length);
            Assert.True(porte.RowFloors[0] < porte.RowFloors[1] && porte.RowFloors[1] < porte.RowFloors[2],
                $"Seed {seed}: expected rising terraces, got [{string.Join(", ", porte.RowFloors)}].");
            Assert.True(porte.RowFloors[1] - porte.RowFloors[0] is >= 0.74f and <= 2.26f);
            Assert.True(porte.RowFloors[2] - porte.RowFloors[1] is >= 0.74f and <= 2.26f);
            Assert.True(porte.RoadPoints.Length >= 4, $"Seed {seed}: expected routed road to Winter Porte.");
            Assert.True(porte.RoadLength > 100.0);
            Assert.Equal(porte.RowFloors[2], land.HeightAt(porte.GateWorld.X, porte.GateWorld.Z + 2.0), 0.05);
        }
    }

    [Fact]
    public void Valley_town_stays_dormant_far_away_streams_without_blocking_and_is_walkable_from_road_to_quay()
    {
        using var host = CountryWeaponInput.CreateHost();
        ChaosProduct? game = null;
        try
        {
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
                game.Start();

                // 1. Spawning at Redgate (~4.6 km away) leaves Winter Porte completely dormant.
                ChaosValleyTownStats initial = game.Country.ValleyTown.ReadStats();
                Assert.Equal("Dormant", initial.State);
                Assert.Equal(0, initial.TotalMeshes);

                // 2. Jump onto the incoming road ~180 m from the gate: triggers non-blocking background preparation.
                game.GoTo("porte-road");
            });

            // Step across separate host calls so Engine-deferred CubeMeshRequest batches advance CompletedBatch
            // just as they do across live presentation frames.
            bool sawBlueprint = false;
            bool sawFineReady = false;
            var idle = new FpsInputFrame();
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
            while (DateTime.UtcNow < deadline)
            {
                ChaosValleyTownStats st = default;
                host.Call(_ =>
                {
                    game!.Step(idle, 1f / 60f);
                    game.Country.Step(game.Player.Feet);
                    st = game.Country.ValleyTown.ReadStats();
                });
                if (st.TotalMeshes > 0) sawBlueprint = true;
                if (st.State is "FineReady" or "CoarseHold" && st.FineMeshesReady == st.TotalMeshes && st.TotalMeshes > 0)
                {
                    sawFineReady = true;
                    break;
                }
                Thread.Sleep(15);
            }

            host.Call(_ =>
            {
                Assert.True(sawBlueprint, $"Expected Winter Porte blueprint to prepare on background worker; status: {game!.InspectPorte()}");
                Assert.True(sawFineReady, $"Expected deferred fine upload to complete; status: {game!.InspectPorte()}");

                ChaosValleyTownStats ready = game!.Country.ValleyTown.ReadStats();
                Assert.True(ready.BlockCount == 9, $"Expected 9 blocks, got {ready.BlockCount}.");
                Assert.Equal(20, ready.BuildingCount);
                Assert.True(ready.CoarseMeshesReady > 0);
                Assert.Equal(ready.TotalMeshes, ready.FineMeshesReady);
                Assert.Equal(0, ready.PendingDeferredMeshes);

                // 3. Jump right outside the South Gate facing north and walk straight through the 4 m wagon gate into Winter Porte.
                game.GoTo("porte");
                Vector3 startFeet = game.Player.Feet;
                var walkNorth = new FpsInputFrame { Movement = new(0, 1) };
                for (int i = 0; i < 180; i++)
                    game.Step(walkNorth, 1f / 60f);

                // Player walked north across the South Gate threshold into Winter Porte and remains grounded.
                Assert.True(startFeet.Z - game.Player.Feet.Z >= 8.0f,
                    $"Expected walking north through the South Gate (>= 8 m), moved {startFeet.Z - game.Player.Feet.Z:F2} m.");
                Assert.True(game.Player.Grounded);
                Assert.Equal(ChaosPorteSite.SiteName, game.World.CurrentPlaceName);

                // 4. Jump down to the waterfront quay and verify solid footing over the water + study suppression round-trip.
                game.GoTo("porte-quay");
                game.Step(idle, 1f / 60f);
                Assert.True(game.Player.Grounded);
                Assert.InRange(game.Player.Feet.Y, (float)game.Country.Land.WinterPorte.QuayFloor - 0.35f, (float)game.Country.Land.WinterPorte.QuayFloor + 0.35f);

                // Opening a Winter Porte study suppresses the live valley town; restoring the cottage brings it back.
                game.VisitPorte("summer");
                Assert.True(game.Country.ValleyTown.Suppressed);
                game.PreviewHome("seeded");
                Assert.False(game.Country.ValleyTown.Suppressed);
            });
        }
        finally
        {
            if (game is not null)
                host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Districts_keep_dry_terraces_clear_of_the_old_towns_and_join_the_road_network()
    {
        foreach (ulong seed in (ulong[])[7, 19, 30])
        {
            var land = LandTests.ReadOnlySeed(seed);
            Assert.Equal(8, land.TownSites.Select(s => s.Set).Distinct().Count());
            foreach (var site in land.TownSites)
            {
                var arrival = Assert.Single(land.Sites, s => s.Id == site.Set);
                Assert.Equal(site.Origin.X + site.Width / 2, arrival.X);
                Assert.Equal(site.Origin.Z - 3, arrival.Z);
                Assert.True(land.ColumnAt(arrival.X, arrival.Z).IsOnSitePad);
                foreach (var other in land.Sites.Where(s => s.Id != site.Set))
                    Assert.True(Math.Pow(arrival.X - other.X, 2) + Math.Pow(arrival.Z - other.Z, 2) > 700 * 700);
                for (int row = 0; row < site.Rows; row++)
                {
                    if (row > 0)
                    {
                        float rise = site.RowFloors[row] - site.RowFloors[row - 1];
                        if (site.Set == "heights") Assert.InRange(rise, 1.5f, 3f);
                        else if (site.Set == "celestial") Assert.InRange(rise, .75f, 2.25f);
                        else if (site.Set != "rural") Assert.Equal(0, rise);
                    }
                    for (int x = 1; x < site.Width; x += 6)
                    for (int z = 1; z < site.Side; z += 5)
                    {
                        var col = land.ColumnAt(site.Origin.X + x, site.Origin.Z + row * site.Side + z);
                        Assert.True(col.IsOnSitePad && col.CanStandDry, $"{seed} {site.Set} row {row} at {x},{z}");
                        Assert.Equal(site.RowFloors[row] - ChaosPorteSite.PavingUnderMetres, col.StandY, .01);
                    }
                }
                var road = site.Approach;
                Assert.NotNull(road);
                Assert.Equal(arrival.X, road.Line[0].X);
                Assert.Equal(arrival.Z, road.Line[0].Z);
                Assert.InRange(road.Steepest, 0, .20);
                Assert.All(road.Line, p => Assert.True(land.ColumnAt(p.X, p.Z).CanStandDry,
                    $"{seed} {site.Set} wet approach at {p.X},{p.Z}"));
            }
        }
    }
}
