using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Land;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Proofs for Den #13322: the ocean receives the valley's true shore, harbour shelter, and sea-share grid
/// via <c>engine.Ocean.SetCoast</c> so storm swells damp out in shallows and never flood low dry coastal flats
/// (Bridge #2, Firing Range), while keeping full open-sea swell offshore, calm water in Winter Porte's harbour,
/// and intact water at river mouths.
/// </summary>
public sealed class OceanCoastTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(7UL)]
    [InlineData(11UL)]
    [InlineData(23UL)]
    public void Coast_grid_lies_above_water_wherever_valley_ground_is_dry_and_shelters_porte_harbour(ulong seed)
    {
        ChaosLand land = ChaosLand.Generate(seed, shapesRock: false);
        ChaosCoast coast = ChaosCoast.Build(land);
        ReadOnlySpan<float> bed = coast.Bed.Span;
        ReadOnlySpan<float> shelter = coast.Shelter.Span;
        ReadOnlySpan<float> share = coast.Share.Span;

        int side = coast.Side;
        Assert.Equal(side * side, bed.Length);
        Assert.Equal(bed.Length, shelter.Length);
        Assert.Equal(bed.Length, share.Length);

        WalkedSpot[] row = new WalkedSpot[side];
        int dryChecked = 0, dryViolations = 0;
        int deepSeaCells = 0, lakeCells = 0, lakeOceanLeaks = 0;
        int wetBeachCells = 0;

        for (int j = 0; j < side; j++)
        {
            double z = j * ChaosCoast.Spacing + coast.OriginZ;
            land.Ground.Fill(new GroundPatch(coast.OriginX, z, ChaosCoast.Spacing, side, 1), row, slopes: false);
            int rowOffset = j * side;

            for (int i = 0; i < side; i++)
            {
                int at = rowOffset + i;
                Assert.True(float.IsFinite(bed[at]));
                Assert.InRange(shelter[at], 0f, 1f);
                Assert.InRange(share[at], 0f, 1f);

                ref readonly WalkedSpot spot = ref row[i];
                if (spot.Water == WaterKind.None)
                {
                    dryChecked++;
                    if (bed[at] <= 0f) dryViolations++;
                }
                else if (spot.Water == WaterKind.Lake)
                {
                    lakeCells++;
                    if (share[at] > 0f) lakeOceanLeaks++;
                }
                else if (spot.Water == WaterKind.Sea)
                {
                    if (bed[at] <= -30f && share[at] >= 0.99f && shelter[at] == 0f)
                        deepSeaCells++;
                    if (bed[at] is >= -1.2f and <= -0.15f && share[at] >= 0.99f && shelter[at] == 0f)
                        wetBeachCells++;
                }
            }
        }

        Assert.True(dryChecked > 50_000, $"Expected > 50,000 dry cells on seed {seed}, saw {dryChecked}.");
        Assert.Equal(0, dryViolations);
        Assert.Equal(0, lakeOceanLeaks);
        Assert.True(deepSeaCells > 10_000, $"Expected deep open-sea cells offshore on seed {seed}, saw {deepSeaCells}.");
        Assert.True(wetBeachCells > 50, $"Expected shallow wet beach-edge cells on seed {seed}, saw {wetBeachCells}.");

        // Winter Porte harbour is sheltered while far offshore stays open.
        float porteShelter = coast.ShelterAt(land.WinterPorte.AnchorX, land.WinterPorte.AnchorZ);
        float borderShelter = coast.ShelterAt(coast.OriginX + 32, coast.OriginZ + 32);
        Assert.True(porteShelter >= 0.85f, $"Expected Winter Porte harbour shelter >= 0.85 on seed {seed}, got {porteShelter:F2}.");
        Assert.Equal(0f, borderShelter);

        output.WriteLine($"Seed {seed}: coast {side}x{side} built in {coast.BuildMilliseconds:F1} ms (dry={dryChecked}, deepSea={deepSeaCells}, wetBeach={wetBeachCells}, lakes={lakeCells}, porteShelter={porteShelter:F2})");
    }

    [Fact]
    public void Storm_waves_keep_open_sea_swell_calm_harbour_dry_bridge2_and_range_and_intact_river_mouth()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.SetWeather("storm");

            ChaosAtmosphere atmosphere = game.Country.Atmosphere;
            ChaosLand land = game.Country.Land;
            ChaosCoast coast = land.Coast;
            Assert.True(atmosphere.HasOcean);
            Assert.True(atmosphere.CoastApplied);
            Ocean ocean = Assert.IsType<Ocean>(atmosphere.OceanHandle);

            // Force immediate RoughSea storm conditions (0 s transition) so Engine samples reflect peak storm waves right away.
            OceanConditions stormSea = engine.Ocean.PresetConditions(OceanPreset.RoughSea);
            engine.Ocean.SetConditions(ocean, stormSea, 0f);

            output.WriteLine($"Seed 7 coast build={atmosphere.CoastBuildMs:F1} ms, SetCoast={atmosphere.CoastApplyMs:F1} ms");

            // Helper: sample world (wx, wz) at height wy across a full 16 s storm wave cycle.
            (bool EverWet, bool EverSubmerged, float MaxShare, float MinSurface, float MaxSurface) SampleWaveCycle(double wx, double wy, double wz)
            {
                Vector3 local = game.Country.LocalFromWorld(wx, wy, wz);
                Vector3[] pts = [local];
                bool everWet = false, everSubmerged = false;
                float maxShare = 0f, minSurf = float.PositiveInfinity, maxSurf = float.NegativeInfinity;
                for (int k = 0; k <= 32; k++)
                {
                    OceanSample s = engine.Ocean.Sample(new OceanSampleRequest(ocean, pts, k * 0.5f)).Span[0];
                    if (s.Wet) everWet = true;
                    if (s.Submerged) everSubmerged = true;
                    if (s.Share > maxShare) maxShare = s.Share;
                    if (s.Surface < minSurf) minSurf = s.Surface;
                    if (s.Surface > maxSurf) maxSurf = s.Surface;
                }
                return (everWet, everSubmerged, maxShare, minSurf, maxSurf);
            }

            // 1. Seed 7 Bridge #2 dry sand banks & road (previously flooded every ~10 s in Rain/Storm) stay completely dry.
            (string Name, double X, double Z)[] drySpots =
            [
                ("Bridge #2 road", 2959.5, 511.7),
                ("Bridge #2 right sand d=30m", 2981.0, 490.0),
                ("Bridge #2 left sand d=30m", 2942.0, 487.0),
                ("Bridge #2 right sand d=100m", 3030.0, 441.0),
                ("Firing range firing point", game.World.Range.FiringPoint.X, game.World.Range.FiringPoint.Z),
                ("Firing range mid-lane", game.World.Range.FiringPoint.X + 16.0, game.World.Range.FiringPoint.Z),
            ];
            foreach ((string name, double dx, double dz) in drySpots)
            {
                double h = land.HeightAt(dx, dz);
                Assert.True(land.ColumnAt(dx, dz).IsDryLand, $"{name} should be dry land.");
                Assert.True(coast.BedAt(dx, dz) > 0f, $"{name} coast bed should lie above water.");
                var res = SampleWaveCycle(dx, h, dz);
                Assert.False(res.EverWet, $"Storm waves should never wet {name} (elev={h:F2}m, maxSurf={res.MaxSurface:F2}m, maxShare={res.MaxShare:F2}).");
                Assert.False(res.EverSubmerged, $"Storm waves should never submerge {name}.");
            }

            // 2. River under Bridge #2 keeps its own inland water surface without the ocean overriding it.
            ChaosColumn riverCol = land.ColumnAt(2960.0, 502.0);
            Assert.Equal(ChaosWaterKind.River, riverCol.WaterKind);
            Assert.True(riverCol.WaterY > land.SeaLevel);
            var bridgeRiverOcean = SampleWaveCycle(2960.0, riverCol.WaterY, 502.0);
            Assert.Equal(0f, bridgeRiverOcean.MaxShare);
            int riverTileX = (int)Math.Floor(2960.0 / ChaosInlandWater.Tile) * ChaosInlandWater.Tile;
            int riverTileZ = (int)Math.Floor(502.0 / ChaosInlandWater.Tile) * ChaosInlandWater.Tile;
            (_, uint[] riverIndices) = ChaosInlandWater.Surface(land.Ground, riverTileX, riverTileZ);
            Assert.True(riverIndices.Length > 0, "Expected ChaosInlandWater to draw the Bridge #2 river channel.");

            // 3. Find a deep open-sea point, a wet beach-edge shallow point, and a Winter Porte harbour water point.
            (double X, double Z) FindPoint(Func<int, int, double, double, float, float, float, bool> match)
            {
                ReadOnlySpan<float> bed = coast.Bed.Span;
                ReadOnlySpan<float> sh = coast.Shelter.Span;
                ReadOnlySpan<float> shr = coast.Share.Span;
                for (int j = 4; j < coast.Side - 4; j++)
                for (int i = 4; i < coast.Side - 4; i++)
                {
                    int at = j * coast.Side + i;
                    double x = i * ChaosCoast.Spacing + coast.OriginX;
                    double z = j * ChaosCoast.Spacing + coast.OriginZ;
                    if (match(i, j, x, z, bed[at], sh[at], shr[at]))
                        return (x, z);
                }
                throw new InvalidOperationException("No matching coast sample found on Seed 7.");
            }

            (double openX, double openZ) = FindPoint((_, _, _, _, b, sh, shr) => b <= -30f && sh == 0f && shr >= 0.99f);
            (double shallowX, double shallowZ) = FindPoint((_, _, _, _, b, sh, shr) => b is >= -0.9f and <= -0.35f && sh == 0f && shr >= 0.99f);
            (double porteX, double porteZ) = FindPoint((_, _, _, _, b, sh, shr) => b <= -0.8f && sh >= 0.85f && shr >= 0.99f);

            var openRes = SampleWaveCycle(openX, coast.OceanLevel, openZ);
            var shallowRes = SampleWaveCycle(shallowX, coast.OceanLevel, shallowZ);
            var porteRes = SampleWaveCycle(porteX, coast.OceanLevel, porteZ);

            float openRange = openRes.MaxSurface - openRes.MinSurface;
            float shallowRange = shallowRes.MaxSurface - shallowRes.MinSurface;
            float porteRange = porteRes.MaxSurface - porteRes.MinSurface;
            output.WriteLine($"Storm wave range (16 s): openSea={openRange:F2} m, wetShallow={shallowRange:F2} m, porteHarbour={porteRange:F2} m");

            Assert.True(openRes.EverWet && openRes.MaxShare >= 0.99f);
            Assert.True(openRange > 0.50f, $"Expected open sea to keep full storm swell (> 0.50 m), got {openRange:F2} m.");
            Assert.True(shallowRes.EverWet && shallowRes.MaxShare >= 0.99f);
            Assert.True(shallowRange > 0.01f && shallowRange < openRange * 0.65f,
                $"Expected damped small waves on wet beach edge (0.01 < {shallowRange:F2} < {openRange * 0.65f:F2}).");
            Assert.True(porteRes.EverWet && porteRes.MaxShare >= 0.99f);
            Assert.True(porteRange < openRange * 0.35f,
                $"Expected Winter Porte harbour water to stay calm ({porteRange:F2} m vs open sea {openRange:F2} m).");
        });
    }
}
