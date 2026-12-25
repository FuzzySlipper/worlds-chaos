using Chaos.Land;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.Tests;

public sealed class LandTests
{
    private static readonly Lazy<ChaosLand> Seed7 = new(() => ChaosLand.Generate(seed: 7));

    [Fact]
    public void Same_seed_and_saved_fields_reproduce_identical_land_while_another_seed_differs()
    {
        ChaosLand first = Seed7.Value;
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
        ChaosLand land = Seed7.Value;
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
        ChaosLand land = Seed7.Value;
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
        ChaosLand land = Seed7.Value;

        // Pick a dry site pad (known soil depth 1.0 m -> RoadCobble crust, Gravel subsurface, bedrock underneath).
        ChaosSitePad pad = land.SitePads[0];
        ChaosColumn col = land.ColumnAt(pad.X, pad.Z);
        double topY = ChaosVoxelPitch.Snap(col.SurfaceY, ChaosVoxelPitch.Medium);

        Assert.Equal(ChaosTerrainMaterial.Air, col.MaterialAtY(topY + 1.0));
        Assert.Equal(col.TopMaterial, col.MaterialAtY(topY));
        Assert.Equal(col.SubsurfaceMaterial, col.MaterialAtY(topY - .5));
        Assert.Equal(col.BedrockMaterial, col.MaterialAtY(topY - 3.0));

        // Sample the midpoint of a graded road segment outside the pads.
        ChaosRoadSegment midSeg = land.RoadSegments[land.RoadSegments.Count / 2];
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
        ChaosLand land = Seed7.Value;
        Road road = land.BuildRoad("country-grain-road", "valley", land.Northbank, land.Redgate, stepMetres: 64);

        Assert.True(road.Length >= 1000, $"Expected country road >= 1000 m, got {road.Length:0.0} m.");
        Assert.True(road.Points.Count >= 16);

        // Spot-check that endpoints and midpoint sit right on ChaosLand.HeightAt.
        foreach (int idx in new[] { 0, road.Points.Count / 2, road.Points.Count - 1 })
        {
            var p = road.Points[idx];
            Assert.Equal(land.HeightAt(p.X, p.Z), p.Y, .05);
        }
    }
}
