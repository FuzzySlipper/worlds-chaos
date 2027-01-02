using System.Collections.Concurrent;
using Chaos.Land;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.Tests;

public sealed class LandTests
{
    private static readonly ConcurrentDictionary<ulong, ChaosLand> ReadOnlyLands = new();

    internal static ChaosLand ReadOnlySeed(ulong seed) =>
        ReadOnlyLands.GetOrAdd(seed, static s => ChaosLand.Generate(s));

    private static ChaosLand Seed7 => ReadOnlySeed(7);

    [Fact]
    public void Same_seed_and_saved_fields_reproduce_identical_land_while_another_seed_differs()
    {
        ChaosLand first = Seed7;
        ChaosLand restored = ChaosLand.FromFields(first.Seed, first.Fields);
        ChaosLand other = ChaosLand.Generate(seed: 42);

        Assert.Equal(first.Sites.Count, restored.Sites.Count);
        for (int i = 0; i < first.Sites.Count; i++) Assert.Equal(first.Sites[i], restored.Sites[i]);

        int differences = 0;
        for (int x = -2400; x <= 2400; x += 600)
            for (int z = -2400; z <= 2400; z += 600)
            {
                ChaosColumn a = first.ColumnAt(x, z);
                ChaosColumn b = restored.ColumnAt(x, z);
                Assert.Equal(a, b);
                if (Math.Abs(a.SurfaceY - other.ColumnAt(x, z).SurfaceY) > 1.0) differences++;
            }

        Assert.True(differences > 20, $"Expected different seeds to differ across the country, got {differences} differing samples.");
    }

    [Fact]
    public void Country_has_sea_valleys_highlands_rivers_lakes_and_varied_biomes()
    {
        ChaosLand land = Seed7;
        Assert.True(land.Map.Lakes.Count > 0, "Expected at least one lake in the Chaos country.");
        Assert.True(land.Map.Rivers.Reaches.Count > 0, "Expected rivers carved across the Chaos country.");

        bool sawSea = false, sawDry = false, sawHigh = false;
        HashSet<Biome> biomes = [];
        HashSet<RockKind> rocks = [];

        for (int i = 0; i < land.Grid.Count; i += 4)
        {
            double x = land.Grid.X(i), z = land.Grid.Z(i);
            ChaosColumn col = land.ColumnAt(x, z);
            if (col.WaterKind == ChaosWaterKind.Sea) sawSea = true;
            if (col.IsDryLand)
            {
                sawDry = true;
                if (col.SurfaceY > 80) sawHigh = true;
                biomes.Add(col.Biome);
                rocks.Add(col.RockKind);
            }
        }

        Assert.True(sawSea, "Expected coastal sea water.");
        Assert.True(sawDry, "Expected dry inland valleys.");
        Assert.True(sawHigh, "Expected highlands above 80 m.");
        Assert.True(biomes.Count >= 2, $"Expected multiple biomes, saw {biomes.Count}.");
        Assert.True(rocks.Count >= 2, $"Expected multiple bedrock types, saw {rocks.Count}.");
    }

    [Fact]
    public void Settlements_are_dry_separated_and_flattened_to_small_cube_voxel_pitch()
    {
        ChaosLand land = Seed7;
        Assert.True(land.Sites.Count >= 3, $"Expected Redgate, Northbank, and outposts, got {land.Sites.Count}.");
        Assert.Equal("redgate", land.Redgate.Id);
        Assert.Equal("northbank", land.Northbank.Id);

        double dx = land.Redgate.X - land.Northbank.X, dz = land.Redgate.Z - land.Northbank.Z;
        double separation = Math.Sqrt(dx * dx + dz * dz);
        Assert.True(separation >= 1000, $"Expected Redgate and Northbank >= 1000 m apart, got {separation:0.0} m.");

        foreach (ChaosSitePad pad in land.SitePads)
        {
            // Pad elevation must sit cleanly on a 12.5 cm small-cube boundary.
            Assert.Equal(ChaosVoxelPitch.Snap(pad.Elevation, ChaosVoxelPitch.Medium), pad.Elevation, 1e-6);

            ChaosColumn centre = land.ColumnAt(pad.X, pad.Z);
            Assert.True(centre.IsDryLand, $"Pad {pad.Id} should be dry.");
            Assert.True(centre.IsOnSitePad);
            Assert.Equal(ChaosTerrainMaterial.RoadCobble, centre.TopMaterial);
            int expectedVoxelY = centre.SurfaceVoxelY(ChaosVoxelPitch.Medium);

            // Every point inside the plateau must share the exact same voxel Y for merged flat small-cube faces.
            double r = pad.Radius * .65;
            foreach ((double ox, double oz) in new[] { (r, 0d), (-r, 0d), (0d, r), (0d, -r), (r * .5, r * .5) })
            {
                ChaosColumn sample = land.ColumnAt(pad.X + ox, pad.Z + oz);
                Assert.True(sample.IsOnSitePad);
                Assert.Equal(expectedVoxelY, sample.SurfaceVoxelY(ChaosVoxelPitch.Medium));
                Assert.Equal(ChaosTerrainMaterial.RoadCobble, sample.TopMaterial);
            }
        }
    }

    [Fact]
    public void Stratified_columns_expose_air_top_subsurface_and_bedrock_for_small_cubes()
    {
        ChaosLand land = Seed7;

        // Pick a dry site pad (known soil depth 1.0 m -> RoadCobble crust, Gravel subsurface, bedrock underneath).
        ChaosSitePad pad = land.SitePads[0];
        ChaosColumn col = land.ColumnAt(pad.X, pad.Z);
        double topY = ChaosVoxelPitch.Snap(col.SurfaceY, ChaosVoxelPitch.Medium);

        Assert.Equal(ChaosTerrainMaterial.Air, col.MaterialAtY(topY + 1.0));
        Assert.Equal(col.TopMaterial, col.MaterialAtY(topY));
        Assert.Equal(col.SubsurfaceMaterial, col.MaterialAtY(topY - .5));
        Assert.Equal(col.BedrockMaterial, col.MaterialAtY(topY - 3.0));

        // Sample the midpoint of a dry graded road segment outside the pads.
        ChaosRoadSegment midSeg = land.RoadSegments.First(s => !s.IsBridge);
        ChaosColumn roadCol = land.ColumnAt((midSeg.X0 + midSeg.X1) / 2, (midSeg.Z0 + midSeg.Z1) / 2);
        Assert.True(roadCol.IsOnRoad || roadCol.IsOnSitePad);
        Assert.True(roadCol.TopMaterial is ChaosTerrainMaterial.RoadDirt or ChaosTerrainMaterial.RoadCobble);

        // Verify underwater column returns Water between SurfaceY and WaterY.
        ChaosColumn seaCol = land.ColumnAt(-3800, 3800);
        Assert.True(seaCol.IsUnderWater);
        Assert.Equal(ChaosWaterKind.Sea, seaCol.WaterKind);
        double midWaterY = (ChaosVoxelPitch.Snap(seaCol.SurfaceY, ChaosVoxelPitch.Medium) + ChaosVoxelPitch.Snap(seaCol.WaterY, ChaosVoxelPitch.Medium)) / 2;
        if (midWaterY > ChaosVoxelPitch.Snap(seaCol.SurfaceY, ChaosVoxelPitch.Medium))
            Assert.Equal(ChaosTerrainMaterial.Water, seaCol.MaterialAtY(midWaterY));
    }

    [Fact]
    public void BuildRoad_drapes_northbank_to_redgate_route_on_land_for_RustyWorlds_Roads()
    {
        ChaosLand land = Seed7;
        Road road = land.BuildRoad("country-grain-road", "valley", land.Northbank, land.Redgate, stepMetres: 64);

        Assert.True(road.Length >= 2000, $"Expected routed seed-7 road >= 2000 m, got {road.Length:0.0} m.");
        Assert.Equal(land.PrimaryRoadPoints.Count, road.Points.Count);

        // Spot-check that endpoints and midpoint sit right on ChaosLand.HeightAt.
        foreach (int idx in new[] { 0, road.Points.Count / 2, road.Points.Count - 1 })
        {
            var p = road.Points[idx];
            Assert.Equal(land.HeightAt(p.X, p.Z), p.Y, .20);
        }
    }

    [Fact]
    public void Routed_primary_road_keeps_gentle_grades_bridges_rivers_and_shares_one_line_with_levelled_terrain()
    {
        foreach (ulong seed in new ulong[] { 7, 11, 23 })
        {
            ChaosLand land = ReadOnlySeed(seed);
            Road outbound = land.BuildPrimaryRoad("northbank-to-redgate", "valley");
            Road back = land.BuildPrimaryRoad("redgate-to-northbank", "valley", reverse: true);

            Assert.True(land.PrimaryRoadLength > 1000, $"Seed {seed}: expected routed road > 1000 m, got {land.PrimaryRoadLength:0.0} m.");
            Assert.Equal(outbound.Length, back.Length, 1e-3);
            Assert.Equal(outbound.Points[0], back.Points[^1]);
            Assert.Equal(outbound.Points[^1], back.Points[0]);
            Assert.True(land.PrimaryRoadMaxGrade <= 0.25, $"Seed {seed}: expected gentle routed grade <= 25%, got {land.PrimaryRoadMaxGrade:P1}.");
            if (seed is 7 or 11)
                Assert.True(land.Bridges.Count >= 1, $"Seed {seed}: expected at least one river bridge crossing.");

            // No sharp double-back inside town or along the route (< 95° everywhere).
            double sharpestTurnDeg = 0;
            for (int i = 1; i < outbound.Points.Count - 1; i++)
            {
                var p0 = outbound.Points[i - 1];
                var p1 = outbound.Points[i];
                var p2 = outbound.Points[i + 1];
                double ax = p1.X - p0.X, az = p1.Z - p0.Z;
                double bx = p2.X - p1.X, bz = p2.Z - p1.Z;
                double la = Math.Sqrt(ax * ax + az * az), lb = Math.Sqrt(bx * bx + bz * bz);
                if (la < 1e-3 || lb < 1e-3) continue;
                double cos = Math.Clamp((ax * bx + az * bz) / (la * lb), -1, 1);
                double deg = Math.Acos(cos) * (180.0 / Math.PI);
                if (deg > sharpestTurnDeg) sharpestTurnDeg = deg;
            }
            Assert.True(sharpestTurnDeg < 95.0, $"Seed {seed}: expected no town double-back (< 95°), sharpest turn was {sharpestTurnDeg:F1}°.");

            // Walk every 4 m along the Roads.Road polyline: every point must sit on the levelled road strip (or site pad),
            // stay completely dry to stand on, and match ChaosLand.StandHeightAt so the wagon never drives beside its road.
            for (double along = 0; along <= outbound.Length; along += 4.0)
            {
                var spot = outbound.At(along);
                ChaosColumn col = land.ColumnAt(spot.Feet.X, spot.Feet.Z);
                Assert.True(col.CanStandDry, $"Seed {seed} at {along:F1} m ({spot.Feet.X:F1}, {spot.Feet.Z:F1}): road dipped under {col.WaterKind} (stand={col.StandY:F2}, water={col.WaterY:F2}).");
                Assert.True(col.IsOnRoad || col.IsOnSitePad, $"Seed {seed} at {along:F1} m: journey line strayed off levelled road strip.");
                double heightDiff = Math.Abs(col.StandY - spot.Feet.Y);
                Assert.True(heightDiff <= 0.35, $"Seed {seed} at {along:F1} m: road Y {spot.Feet.Y:F2} differs from stand Y {col.StandY:F2} by {heightDiff:F2} m.");
            }

            // Every bridge crossing has an intact elevated cobble deck OVER real river water underneath (not a solid rock dam!).
            foreach (ChaosBridgeCrossing bridge in land.Bridges)
            {
                Assert.True(bridge.DeckY >= bridge.RiverSurfaceY + 0.85,
                    $"Seed {seed} bridge #{bridge.Index}: deck {bridge.DeckY:F2} too close to river {bridge.RiverSurfaceY:F2}.");

                // Find the deepest river channel point under this bridge span and verify water flows under the deck.
                ChaosColumn? deepest = null;
                double deepestAtX = 0, deepestAtZ = 0;
                for (double d = Math.Max(0, bridge.DistanceAlongRoad - bridge.WidthMetres * 0.6);
                    d <= Math.Min(outbound.Length, bridge.DistanceAlongRoad + bridge.WidthMetres * 0.6);
                    d += 0.5)
                {
                    var s = outbound.At(d);
                    ChaosColumn bCol = land.ColumnAt(s.Feet.X, s.Feet.Z);
                    if (bCol.BridgeDeckY is not null && bCol.WaterKind == ChaosWaterKind.River && bCol.WaterY > bCol.SurfaceY)
                    {
                        if (deepest is null || (bCol.WaterY - bCol.SurfaceY) > (deepest.Value.WaterY - deepest.Value.SurfaceY))
                        {
                            deepest = bCol;
                            deepestAtX = s.Feet.X;
                            deepestAtZ = s.Feet.Z;
                        }
                    }
                }
                ChaosColumn midCol = land.ColumnAt(bridge.X, bridge.Z);
                Assert.True(deepest is not null,
                    $"Seed {seed} bridge #{bridge.Index} at ({bridge.X:F1},{bridge.Z:F1}) d={bridge.DistanceAlongRoad:F1} w={bridge.WidthMetres:F1}: " +
                    $"mid=(surf={midCol.SurfaceY:F2}, water={midCol.WaterY:F2}, kind={midCol.WaterKind}, deck={midCol.BridgeDeckY}, pad={midCol.IsOnSitePad}, road={midCol.IsOnRoad}).");
                ChaosColumn under = deepest!.Value;
                Assert.True(under.WaterY - under.SurfaceY >= 0.25, $"Seed {seed} bridge #{bridge.Index}: expected real water depth under deck.");
                Assert.Equal(ChaosTerrainMaterial.RoadCobble, under.MaterialAtY(under.BridgeDeckY!.Value));
                Assert.Equal(ChaosTerrainMaterial.Water, under.MaterialAtY(0.5 * (under.SurfaceY + under.WaterY)));
                Assert.Equal("on a bridge", land.CountryAt(deepestAtX, deepestAtZ));
            }
        }

        // Destroying a bridge exposes the open river gap beneath it.
        ChaosLand fresh = Seed7.WithFreshEdits();
        ChaosBridgeCrossing firstBridge = fresh.Bridges[0];
        Road seed7Road = fresh.BuildPrimaryRoad("check", "valley");
        double? riverPointAlong = null;
        for (double d = Math.Max(0, firstBridge.DistanceAlongRoad - firstBridge.WidthMetres * 0.6);
            d <= Math.Min(seed7Road.Length, firstBridge.DistanceAlongRoad + firstBridge.WidthMetres * 0.6);
            d += 1.0)
        {
            var s = seed7Road.At(d);
            ChaosColumn c = fresh.ColumnAt(s.Feet.X, s.Feet.Z);
            if (c.BridgeDeckY is not null && c.WaterKind == ChaosWaterKind.River) { riverPointAlong = d; break; }
        }
        Assert.NotNull(riverPointAlong);
        var riverSpot = seed7Road.At(riverPointAlong!.Value);
        Assert.True(fresh.ColumnAt(riverSpot.Feet.X, riverSpot.Feet.Z).CanStandDry);
        fresh.DestroyBridge(firstBridge.Index);
        ChaosColumn afterDestroy = fresh.ColumnAt(riverSpot.Feet.X, riverSpot.Feet.Z);
        Assert.Null(afterDestroy.BridgeDeckY);
        Assert.False(afterDestroy.CanStandDry);
        Assert.Equal(ChaosWaterKind.River, afterDestroy.WaterKind);
        Assert.False(fresh.IsBridgePassable(firstBridge.Index));

        // Road enters Redgate cleanly through its rotated West Gate archway and ends at Granary doorway without passing through any wall box.
        foreach (ulong seed in new ulong[] { 7, 11, 23 })
        {
            ChaosLand land = ReadOnlySeed(seed);
            Road road = land.BuildPrimaryRoad("check", "valley");
            for (double along = 0; along <= road.Length; along += 1.0)
            {
                var p = road.At(along).Feet;
                // Chest height (1.2 m above road Y) must never intersect a town wall/building box!
                uint wallSlot = land.Structures.SampleAt(p.X, p.Y + 1.2, p.Z);
                Assert.True(wallSlot == 0 || wallSlot == ChaosStructureSlot.BridgeStone,
                    $"Seed {seed} road at {along:F1} m ({p.X:F1},{p.Y:F1},{p.Z:F1}) hit solid structure slot {wallSlot}!");
            }
            // Outbound West Gate stop sits 1 m outside rotated Redgate local (-21, 0).
            var wgSpot = road.At(land.WestGateOutboundMetres);
            var expectedWg = ChaosStructures.RotateQuarter(new(-21, 0, 0), land.RedgateQuarterTurns);
            Assert.Equal(land.Redgate.X + expectedWg.X, wgSpot.Feet.X, 0.35);
            Assert.Equal(land.Redgate.Z + expectedWg.Z, wgSpot.Feet.Z, 0.35);
        }
    }

    [Fact]
    public void Road_is_clear_at_wagon_width_and_bridges_have_no_approach_ledge_across_25_seeds()
    {
        ulong[] seeds = [Chaos.Voxels.ChaosVoxelCountry.DefaultSeed, .. Enumerable.Range(1, 24).Select(i => (ulong)i)];
        foreach (ulong seed in seeds)
        {
            ChaosLand land = ReadOnlySeed(seed);
            Road road = land.BuildPrimaryRoad("check", "valley");

            // 1. Walk the entire road at wagon width (-0.75..+0.75 m) and check 0.45..2.15 m above the road:
            // no parapet, wall, or stray structure cube may block the wagon or a walker on any seed.
            ChaosColumn prevCenterCol = land.ColumnAt(road.At(0).Feet.X, road.At(0).Feet.Z);
            for (double along = 0; along <= road.Length; along += 0.5)
            {
                var spot = road.At(along);
                var nextSpot = road.At(Math.Min(road.Length, along + 0.5));
                double dx = nextSpot.Feet.X - spot.Feet.X, dz = nextSpot.Feet.Z - spot.Feet.Z;
                double len = Math.Sqrt(dx * dx + dz * dz);
                double px = len > 1e-6 ? -dz / len : 0, pz = len > 1e-6 ? dx / len : 1;
                ChaosColumn centerCol = land.ColumnAt(spot.Feet.X, spot.Feet.Z);
                double baseY = centerCol.StandY;
                if (along > 0)
                {
                    double step = Math.Abs(baseY - prevCenterCol.StandY);
                    Assert.True(step <= 0.45,
                        $"Seed {seed} road cliff at {along:F1} m ({spot.Feet.X:F1},{spot.Feet.Z:F1}): StandY jumped {prevCenterCol.StandY:F2} -> {baseY:F2} (delta={step:F2}, prevBridge={prevCenterCol.IsOnBridge}, curBridge={centerCol.IsOnBridge}, water={centerCol.WaterKind}).");
                }
                prevCenterCol = centerCol;

                foreach (double lat in new[] { -0.75, -0.375, 0.0, 0.375, 0.75 })
                {
                    double wx = spot.Feet.X + px * lat;
                    double wz = spot.Feet.Z + pz * lat;
                    foreach (double h in new[] { 0.45, 1.0, 1.6, 2.15 })
                    {
                        uint slot = land.Structures.SampleAt(wx, baseY + h, wz);
                        Assert.True(slot == 0,
                            $"Seed {seed} at {along:F1} m (lat={lat:F2}, h={h:F2}, world={wx:F1},{baseY + h:F2},{wz:F1}): road blocked by structure slot {slot}.");
                    }
                }
            }

            // 2. No sudden ledge (> 0.16 m in a 0.5 m step) entering or leaving any bridge deck (outside a town pad edge).
            foreach (ChaosBridgeCrossing bridge in land.Bridges)
            {
                foreach (double edge in new[] { bridge.StartAlongRoad, bridge.EndAlongRoad })
                {
                    double start = Math.Max(0, edge - 4.0);
                    double end = Math.Min(road.Length, edge + 4.0);
                    var prevSpot = road.At(start);
                    ChaosColumn prevCol = land.ColumnAt(prevSpot.Feet.X, prevSpot.Feet.Z);
                    for (double d = start + 0.5; d <= end; d += 0.5)
                    {
                        var curSpot = road.At(d);
                        ChaosColumn curCol = land.ColumnAt(curSpot.Feet.X, curSpot.Feet.Z);
                        double jump = Math.Abs(curCol.StandY - prevCol.StandY);
                        double limit = prevCol.IsOnSitePad || curCol.IsOnSitePad ? 0.30 : 0.16;
                        Assert.True(jump <= limit,
                            $"Seed {seed} bridge #{bridge.Index} transition at {d:F1} m (edge {edge:F1} m): sudden ledge of {jump:F2} m ({prevCol.StandY:F2} -> {curCol.StandY:F2}).");
                        prevCol = curCol;
                    }
                }
            }
            // 3. With unrelated voxel edits active, every untouched bridge must still evaluate passable from its cubes!
            ChaosLand editProbe = land.WithFreshEdits();
            editProbe.SetVoxelEdits([(0, 0, 0, 0)]);
            foreach (ChaosBridgeCrossing bridge in editProbe.Bridges)
                Assert.True(editProbe.IsBridgePassable(bridge.Index), $"Seed {seed} untouched bridge #{bridge.Index} falsely failed cube passability check!");
        }
    }

    [Fact]
    public void ColumnAt_and_SampleChunkColumns_agree_to_the_last_digit_across_pads_roads_bridges_and_hills()
    {
        ChaosLand land = Seed7;
        ChaosBridgeCrossing bridge = land.Bridges[0];
        (string Label, double OriginX, double OriginZ, double Step)[] patches =
        [
            ("redgate-pad-near", land.Redgate.X - 4.0, land.Redgate.Z - 4.0, 0.25),
            ("bridge-river-near", bridge.X - 4.0, bridge.Z - 4.0, 0.25),
            ("northbank-mid", land.Northbank.X - 8.0, land.Northbank.Z - 8.0, 0.5),
            ("open-hills-far", 400.0, -300.0, 2.0),
        ];

        const int Size = 16;
        ChaosColumn[] batch = new ChaosColumn[Size * Size];
        foreach ((string label, double ox, double oz, double step) in patches)
        {
            land.SampleChunkColumns(ox, oz, step, Size, batch, out double minHaloY);
            Assert.False(double.IsNaN(minHaloY));
            for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
            {
                double wx = ox + x * step;
                double wz = oz + z * step;
                ChaosColumn fromPatch = batch[z * Size + x];
                ChaosColumn fromPoint = land.ColumnAt(wx, wz);

                Assert.True(BitConverter.DoubleToInt64Bits(fromPatch.SurfaceY) == BitConverter.DoubleToInt64Bits(fromPoint.SurfaceY),
                    $"{label} ({wx},{wz}): SurfaceY patch={fromPatch.SurfaceY:R} != point={fromPoint.SurfaceY:R}");
                Assert.True(BitConverter.DoubleToInt64Bits(fromPatch.WaterY) == BitConverter.DoubleToInt64Bits(fromPoint.WaterY),
                    $"{label} ({wx},{wz}): WaterY patch={fromPatch.WaterY:R} != point={fromPoint.WaterY:R}");
                Assert.Equal(fromPoint.WaterKind, fromPatch.WaterKind);
                Assert.Equal(fromPoint.TopMaterial, fromPatch.TopMaterial);
                Assert.Equal(fromPoint.IsOnSitePad, fromPatch.IsOnSitePad);
                Assert.Equal(fromPoint.IsOnRoad, fromPatch.IsOnRoad);
                Assert.Equal(fromPoint.IsOnBridge, fromPatch.IsOnBridge);
                Assert.Equal(fromPoint.BridgeDeckY, fromPatch.BridgeDeckY);
            }
        }
    }

    [Fact]
    public void Real_voxel_floor_along_grain_road_has_no_drop_or_hole_in_25cm_steps_across_25_seeds()
    {
        Parallel.For(1, 26, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount) }, seedInt =>
        {
            ulong seed = (ulong)seedInt;
            ChaosLand land = ReadOnlySeed(seed);
            Road road = land.BuildPrimaryRoad("check", "valley");
            double? prevFloor = null;
            double? prevStand = null;
            double prevAlong = 0;

            for (double along = 0; along <= road.Length; along += 0.25)
            {
                var spot = road.At(along);
                double wx = spot.Feet.X, wz = spot.Feet.Z;
                ChaosColumn col = land.ColumnAt(wx, wz);
                // Real walkable voxel floor at (wx, wz): highest solid voxel at or below waist height (ignoring overhead gatehouse lintels).
                double groundY = ChaosVoxelPitch.Snap(col.SurfaceY, ChaosVoxelPitch.Medium);
                double floorY = groundY;
                double scanTop = ChaosVoxelPitch.Snap(spot.Feet.Y + 1.0, ChaosVoxelPitch.Medium);
                for (double y = scanTop; y > groundY; y -= ChaosVoxelPitch.Medium)
                {
                    if (land.Structures.SampleAt(wx, y - 0.5 * ChaosVoxelPitch.Medium, wz) != 0)
                    {
                        floorY = ChaosVoxelPitch.Snap(y, ChaosVoxelPitch.Medium);
                        break;
                    }
                }

                // Floor must stay dry everywhere along the road.
                if (col.IsUnderWater)
                {
                    Assert.True(floorY >= col.WaterY,
                        $"Seed {seed} at along={along:F2}m ({wx:F2},{wz:F2}): real floor {floorY:F2}m is under {col.WaterKind} water {col.WaterY:F2}m (ground={groundY:F2}, onBridge={col.IsOnBridge}, pad={col.IsOnSitePad}).");
                }

                if (prevFloor is double pf)
                {
                    double step = Math.Abs(floorY - pf);
                    Assert.True(step <= 0.38,
                        $"Seed {seed} at along={along:F2}m (prev={prevAlong:F2}m, {wx:F2},{wz:F2}): real voxel floor jumped {pf:F2}m -> {floorY:F2}m (delta={step:F2}m, ground={groundY:F2}, deck={col.BridgeDeckY}, onBridge={col.IsOnBridge}, pad={col.IsOnSitePad}).");
                }
                if (prevStand is double ps)
                {
                    double standStep = Math.Abs(col.StandY - ps);
                    Assert.True(standStep <= 0.38,
                        $"Seed {seed} at along={along:F2}m (prev={prevAlong:F2}m, {wx:F2},{wz:F2}): StandY jumped {ps:F2}m -> {col.StandY:F2}m (delta={standStep:F2}m, ground={groundY:F2}, deck={col.BridgeDeckY}, onBridge={col.IsOnBridge}, pad={col.IsOnSitePad}, floorY={floorY:F2}).");
                }
                Assert.True(Math.Abs(floorY - col.StandY) <= 0.26,
                    $"Seed {seed} at along={along:F2}m ({wx:F2},{wz:F2}): stamped voxel floor {floorY:F2}m disagrees with StandY {col.StandY:F2}m (ground={groundY:F2}, deck={col.BridgeDeckY}, onBridge={col.IsOnBridge}, pad={col.IsOnSitePad}).");
                prevFloor = floorY;
                prevStand = col.StandY;
                prevAlong = along;
            }
        });
    }
}
