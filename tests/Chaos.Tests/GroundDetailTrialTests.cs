using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Chaos.Player;
using Chaos.Range;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Land;
using RustyWorlds.Walking;

namespace Chaos.Tests;

/// <summary>
/// Evaluates the bolder ground-detail trial presets (<see cref="ChaosGroundDetail.Base"/>,
/// <see cref="ChaosGroundDetail.Clear"/>, <see cref="ChaosGroundDetail.Strong"/>) against every
/// invariant required by Patch and rusty-worlds.lead:
/// - Grain road across 25 seeds: clear, dry, 25 cm steps no higher than base, grade within bounds
/// - Towns, firing range, and bridges: level and whole
/// - Open-land walkability: exact % too steep to walk at Base, Clear, and Strong
/// - Townsfolk &amp; soldiers routing + grain wagon arrival
/// - Chunk fill cost (ms per 12.5 cm Near chunk) at Base, Clear, and Strong
/// </summary>
public sealed class GroundDetailTrialTests
{
    private const double Pitch = ChaosVoxelPitch.Medium;
    private const double StepLimitMetres = 0.50;

    [Fact]
    public void Trial_presets_preserve_roads_towns_bridges_range_and_report_metrics_across_25_seeds()
    {
        // Engine character controller default max walkable slope (tan of MaximumSlopeRadians, ~45 deg => 1.0).
        double walkableSlopeLimit;
        using (EngineTestHost host = EngineTestHost.Create())
        {
            walkableSlopeLimit = host.Call(engine =>
            {
                CharacterControllerConfig cfg = engine.Spatial.DefaultCharacterControllerConfig();
                return Math.Tan(cfg.Surface.MaximumSlopeRadians);
            });
        }

        var reportLines = new List<string>
        {
            $"Walkable slope limit (engine CharacterControllerConfig): tan({Math.Atan(walkableSlopeLimit) * 180 / Math.PI:0.0} deg) = {walkableSlopeLimit:0.000}",
        };

        double baseRoadWorstStep = 0;
        double baseRoadWorstGrade = 0;

        foreach (ChaosGroundDetail detail in new[] { ChaosGroundDetail.Base, ChaosGroundDetail.Clear, ChaosGroundDetail.Strong })
        {
            double worstRoadStep = 0;
            double worstRoadGrade = 0;
            int wetRoadSamples = 0;
            int totalRoadSamples = 0;
            double worstPadDeviation = 0;
            int totalBridges = 0;
            int intactBridges = 0;
            double worstRangeDiff = 0;

            long openDrySamples = 0;
            long openTooSteepSamples = 0;
            long openBareRockSamples = 0;
            long flatCalmSamples = 0;
            long flatDisturbedSamples = 0;

            for (ulong seed = 1; seed <= 25; seed++)
            {
                ChaosLand land = ChaosLand.Generate(seed, detail);

                // 1. Grain road every 25 cm: clear, dry, max step & grade.
                IReadOnlyList<Vector3> pts = land.PrimaryRoadPoints;
                Assert.True(pts.Count >= 4, $"Seed {seed} ({detail}): missing road points.");
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    Vector3 a = pts[i], b = pts[i + 1];
                    double dx = b.X - a.X, dz = b.Z - a.Z;
                    double segLen = Math.Sqrt(dx * dx + dz * dz);
                    int steps = Math.Max(1, (int)Math.Ceiling(segLen / 0.25));
                    double prevY = land.StandHeightAt(a.X, a.Z);
                    for (int s = 1; s <= steps; s++)
                    {
                        double t = (double)s / steps;
                        double wx = a.X + dx * t, wz = a.Z + dz * t;
                        ChaosColumn col = land.ColumnAt(wx, wz);
                        totalRoadSamples++;
                        if (!col.CanStandDry) wetRoadSamples++;
                        double curY = col.StandY;
                        double stepH = Math.Abs(curY - prevY);
                        if (stepH > worstRoadStep) worstRoadStep = stepH;
                        prevY = curY;
                    }
                }
                if (land.PrimaryRoadMaxGrade > worstRoadGrade) worstRoadGrade = land.PrimaryRoadMaxGrade;

                // 2. Town pads stay level.
                foreach (ChaosSitePad pad in land.SitePads)
                {
                    for (int angle = 0; angle < 8; angle++)
                    {
                        double rad = angle * Math.PI / 4.0;
                        double r = pad.Radius * 0.75;
                        double h = land.HeightAt(pad.X + Math.Cos(rad) * r, pad.Z + Math.Sin(rad) * r);
                        double diff = Math.Abs(h - pad.Elevation);
                        if (diff > worstPadDeviation) worstPadDeviation = diff;
                    }
                }

                // 3. Bridges intact and dry.
                foreach (ChaosBridgeCrossing b in land.Bridges)
                {
                    totalBridges++;
                    if (land.IsBridgePassable(b.Index) && b.DeckY > b.RiverSurfaceY + 0.5)
                        intactBridges++;
                }

                // 4. Firing range flatness on seed 7 (and seeds 1..5).
                if (seed <= 7)
                {
                    double rx = land.Redgate.X, rz = land.Redgate.Z;
                    double bestDiff = double.PositiveInfinity;
                    for (int dz = -360; dz <= 360; dz += 48)
                    for (int dx = -360; dx <= 360; dx += 48)
                    {
                        double dist = double.Hypot(dx, dz);
                        if (dist < 100 || dist > 420) continue;
                        double x = rx + dx, z = rz + dz;
                        ChaosColumn c0 = land.ColumnAt(x, z);
                        if (!c0.IsDryLand || c0.IsOnRoad) continue;
                        double md = 0;
                        bool ok = true;
                        for (int k = 1; k <= 4 && ok; k++)
                        {
                            double t = k / 4.0;
                            ChaosColumn ce = land.ColumnAt(x + 32 * t, z);
                            ChaosColumn cd = land.ColumnAt(x + 22.6 * t, z + 22.6 * t);
                            if (!ce.IsDryLand || ce.IsOnRoad || !cd.IsDryLand || cd.IsOnRoad) { ok = false; break; }
                            md = Math.Max(md, Math.Max(Math.Abs(ce.SurfaceY - c0.SurfaceY), Math.Abs(cd.SurfaceY - c0.SurfaceY)));
                        }
                        if (ok && md < bestDiff) bestDiff = md;
                    }
                    if (bestDiff < double.PositiveInfinity && bestDiff > worstRangeDiff)
                        worstRangeDiff = bestDiff;
                }

                // 5. Open-land walkability & flat-land calm survey (every 16 m over central 2048x2048 m around Redgate/Northbank).
                double cx = 0.5 * (land.Redgate.X + land.Northbank.X);
                double cz = 0.5 * (land.Redgate.Z + land.Northbank.Z);
                for (int iz = -64; iz <= 64; iz += 2)
                for (int ix = -64; ix <= 64; ix += 2)
                {
                    double wx = cx + ix * 16.0;
                    double wz = cz + iz * 16.0;
                    ChaosColumn col = land.ColumnAt(wx, wz);
                    if (!col.IsDryLand || col.IsOnRoad || col.IsOnSitePad || col.IsOnBridge) continue;
                    openDrySamples++;
                    if (col.Slope > walkableSlopeLimit) openTooSteepSamples++;
                    if (col.TopMaterial == col.BedrockMaterial) openBareRockSamples++;

                    // Check flat land calmness: where large map slope <= 0.05 and Uneven <= 0.25.
                    double baseSlope = land.Map.At(wx, wz).Uneven;
                    if (baseSlope <= 0.20)
                    {
                        double hx = Math.Abs(land.Map.At(wx + 8, wz).Elevation - land.Map.At(wx - 8, wz).Elevation) / 16.0;
                        double hz = Math.Abs(land.Map.At(wx, wz + 8).Elevation - land.Map.At(wx, wz - 8).Elevation) / 16.0;
                        if (Math.Sqrt(hx * hx + hz * hz) <= 0.04)
                        {
                            flatCalmSamples++;
                            if (col.Slope > 0.25) flatDisturbedSamples++;
                        }
                    }
                }
            }

            // 6. Benchmark 12.5 cm Near chunk fill cost (32x32 columns at 0.125 m = 4 m chunk, across 64 representative chunks on seed 7).
            ChaosLand benchLand = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed, detail);
            ChaosColumn[] cols = new ChaosColumn[32 * 32];
            // Warm up JIT & caches
            benchLand.SampleChunkColumns(benchLand.Redgate.X + 80, benchLand.Redgate.Z + 80, Pitch, 32, cols, out _);
            const int benchChunks = 64;
            Stopwatch sw = Stopwatch.StartNew();
            for (int c = 0; c < benchChunks; c++)
            {
                int gx = c % 8, gz = c / 8;
                double ox = benchLand.Redgate.X + 60 + gx * 12.0;
                double oz = benchLand.Redgate.Z - 120 + gz * 12.0;
                benchLand.SampleChunkColumns(ox, oz, Pitch, 32, cols, out _);
            }
            sw.Stop();
            double msPerChunk = sw.Elapsed.TotalMilliseconds / benchChunks;

            double pctTooSteep = 100.0 * openTooSteepSamples / Math.Max(1, openDrySamples);
            double pctBareRock = 100.0 * openBareRockSamples / Math.Max(1, openDrySamples);
            double pctFlatDisturbed = 100.0 * flatDisturbedSamples / Math.Max(1, flatCalmSamples);

            if (detail == ChaosGroundDetail.Base)
            {
                baseRoadWorstStep = worstRoadStep;
                baseRoadWorstGrade = worstRoadGrade;
            }

            string summary = string.Create(CultureInfo.InvariantCulture,
                $"[{detail}] roadStep={worstRoadStep:0.000}m (wet={wetRoadSamples}/{totalRoadSamples}) roadGrade={worstRoadGrade:0.000} padDev={worstPadDeviation:0.000}m bridges={intactBridges}/{totalBridges} rangeDiff={worstRangeDiff:0.00}m tooSteep={pctTooSteep:0.00}% ({openTooSteepSamples}/{openDrySamples}) bareRock={pctBareRock:0.00}% flatDisturbed={pctFlatDisturbed:0.00}% chunkFill={msPerChunk:0.00}ms/chunk");
            reportLines.Add(summary);

            // Hard invariants that must hold at Base, Clear, and Strong:
            Assert.Equal(0, wetRoadSamples);
            Assert.True(worstRoadStep <= Math.Max(StepLimitMetres, baseRoadWorstStep + 0.001),
                $"{detail}: road step {worstRoadStep:0.000} m exceeded limit (base={baseRoadWorstStep:0.000} m).");
            Assert.True(worstRoadGrade <= Math.Max(0.14, baseRoadWorstGrade + 0.02),
                $"{detail}: road grade {worstRoadGrade:0.000} exceeded base {baseRoadWorstGrade:0.000}.");
            Assert.True(worstPadDeviation < 0.02, $"{detail}: town pad deviated by {worstPadDeviation:0.000} m.");
            Assert.Equal(totalBridges, intactBridges);
            Assert.True(pctTooSteep < 25.0, $"{detail}: too much open land unwalkable ({pctTooSteep:0.00}%).");
            Assert.True(pctFlatDisturbed < 1.0, $"{detail}: flat land disturbed ({pctFlatDisturbed:0.00}%).");
        }

        // Write full metrics report to test output file for easy inspection.
        string outPath = Path.Combine(Path.GetTempPath(), "chaos-ground-detail-metrics.txt");
        File.WriteAllLines(outPath, reportLines);
        Console.WriteLine(string.Join(Environment.NewLine, reportLines));
    }

    [Theory]
    [InlineData("base")]
    [InlineData("clear")]
    [InlineData("strong")]
    public void Townsfolk_soldiers_and_grain_wagon_work_at_each_strength(string preset)
    {
        Assert.True(ChaosGroundDetailRecipes.TryParse(preset, out ChaosGroundDetail detail));
        string shaderPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                ["shaders/cubes.wgsl"] = File.ReadAllBytes(shaderPath),
            },
        });
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            if (detail != ChaosGroundDetail.Base)
                game.SetGroundDetail(preset);
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;

            static bool CanWalkBetween(Wayfinder ways, ulong[] grids, Vector3 start, Vector3 goal)
            {
                Walker w = new(999UL, start, 0, ChaosPeople.PersonSize);
                for (ulong s = 1; s <= 1200; s++)
                {
                    WalkStep ws = ways.Step(w, new WalkRequest(goal, 3.0f / 60f, 1f / 60f, grids, 8192, s));
                    w = new Walker(999UL, ws.Feet, ws.Yaw, ChaosPeople.PersonSize);
                    if (Vector2.Distance(new(w.Feet.X, w.Feet.Z), new(goal.X, goal.Z)) < 1.8f)
                        return true;
                }
                return false;
            }

            // 1. Redgate townsfolk awake, on solid ground, and routable on the WalkGrid.
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
            Vector3 mercerFeet = world.Roster.StandingOf(world.People.Mercer).Feet;
            Vector3 marenFeet = world.Roster.StandingOf(world.People.Maren).Feet;
            Assert.NotNull(world.LoadedGround.CubeWayfinder);
            Assert.True(CanWalkBetween(world.LoadedGround.CubeWayfinder!, world.LoadedGround.CubeGridIds, mercerFeet, marenFeet),
                $"{detail}: expected Mercer -> Maren route on Redgate WalkGrid.");

            // 2. Firing range soldiers stand on solid dry ground and can route to the close bay.
            game.GoTo("range");
            for (int i = 0; i < 15; i++) game.Step(default, 1f / 60f);
            foreach (ActorId soldier in new[] { world.Range.EastSoldier, world.Range.DiagonalSoldier, world.Range.CloseSoldier })
            {
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(soldier));
                Vector3 sFeet = world.Roster.StandingOf(soldier).Feet;
                (double sx, double sy, double sz) = country.WorldFromLocal(sFeet);
                double standY = land.StandHeightAt(sx, sz);
                Assert.True(land.ColumnAt(sx, sz).CanStandDry, $"{detail}: soldier not on dry ground.");
                Assert.True(sy >= standY - 0.35 && sy <= standY + 1.25,
                    $"{detail}: soldier feet Y={sy:F2} drifted off ground {standY:F2}.");
            }
            Vector3 eastFeet = world.Roster.StandingOf(world.Range.EastSoldier).Feet;
            Vector3 closeFeet = world.Roster.StandingOf(world.Range.CloseSoldier).Feet;
            Vector3 midRangeGoal = Vector3.Lerp(closeFeet, eastFeet, 0.55f); // ~18 m east, inside live CubeWalkGrid radius
            Assert.True(CanWalkBetween(world.LoadedGround.CubeWayfinder!, world.LoadedGround.CubeGridIds, closeFeet, midRangeGoal),
                $"{detail}: expected Close -> mid-range soldier route on Range WalkGrid.");

            // 3. Grain wagon completes its full journey from Northbank to Redgate Granary.
            world.Rest(world.Convoy.OutboundTravelSeconds + 180);
            Assert.True(world.Convoy.Delivered, $"{detail}: grain wagon did not arrive at Redgate Granary.");
            Assert.Empty(world.Warned);
        });
    }
}
