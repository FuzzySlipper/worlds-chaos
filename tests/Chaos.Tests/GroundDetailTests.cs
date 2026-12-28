using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Chaos.Tests;

/// <summary>
/// Verifies the shipped Clear ground micro-relief across 25 seeds (steps, dry roads, level town pads,
/// intact bridge ends, flat firing range, open-land walkability, calm plains, townsfolk/soldier routing,
/// grain wagon delivery, and crater blasting).
/// </summary>
public sealed class GroundDetailTests
{
    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact]
    public void Shipped_ground_preserves_roads_towns_bridges_range_and_walkability_across_25_seeds()
    {
        double walkableSlopeLimit;
        using (EngineTestHost host = EngineTestHost.Create())
        {
            walkableSlopeLimit = host.Call(engine =>
            {
                CharacterControllerConfig cfg = engine.Spatial.DefaultCharacterControllerConfig();
                return Math.Tan(cfg.Surface.MaximumSlopeRadians);
            });
        }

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
            ChaosLand land = LandTests.ReadOnlySeed(seed);

            // 1. Grain road every 25 cm: clear, dry, steps & grade within bounds.
            IReadOnlyList<Vector3> pts = land.PrimaryRoadPoints;
            Assert.True(pts.Count >= 4, $"Seed {seed}: missing road points.");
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

            // 3. Bridges intact and dry above river surface.
            foreach (ChaosBridgeCrossing b in land.Bridges)
            {
                totalBridges++;
                if (land.IsBridgePassable(b.Index) && b.DeckY > b.RiverSurfaceY + 0.5)
                    intactBridges++;
            }

            // 4. Firing range flatness on seeds 1..7.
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

            // 5. Open-land walkability & flat-land calm survey.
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

                if (land.Map.At(wx, wz).Uneven <= 0.20)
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

        double pctTooSteep = 100.0 * openTooSteepSamples / Math.Max(1, openDrySamples);
        double pctBareRock = 100.0 * openBareRockSamples / Math.Max(1, openDrySamples);
        double pctFlatDisturbed = 100.0 * flatDisturbedSamples / Math.Max(1, flatCalmSamples);

        Assert.True(totalRoadSamples > 100_000);
        Assert.Equal(0, wetRoadSamples);
        Assert.True(worstRoadStep <= 0.12, $"Grain road 25 cm step reached {worstRoadStep:0.000} m.");
        Assert.True(worstRoadGrade <= 0.22, $"Grain road grade reached {worstRoadGrade:0.000}.");
        Assert.True(worstPadDeviation < 0.02, $"Town pad deviated by {worstPadDeviation:0.000} m.");
        Assert.Equal(totalBridges, intactBridges);
        Assert.True(worstRangeDiff <= 0.50, $"Firing range height diff reached {worstRangeDiff:0.00} m.");
        Assert.True(pctTooSteep < 2.0, $"Too much open land unwalkable ({pctTooSteep:0.00}%).");
        Assert.True(pctBareRock >= 1.0, $"Expected Clear ledges to expose rocky risers (bare rock={pctBareRock:0.00}%).");
        Assert.True(pctFlatDisturbed < 1.0, $"Flat land disturbed ({pctFlatDisturbed:0.00}%).");
    }

    [Fact]
    public void Townsfolk_soldiers_wagon_and_craters_work_on_shipped_ground()
    {
        string shaderPath = Path.Combine(RepoRoot, "content", "shaders", "cubes.wgsl");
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

            // 1. Redgate townsfolk awake and routable on the WalkGrid.
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
            Vector3 mercerFeet = world.Roster.StandingOf(world.People.Mercer).Feet;
            Vector3 marenFeet = world.Roster.StandingOf(world.People.Maren).Feet;
            Assert.NotNull(world.LoadedGround.CubeWayfinder);
            Assert.True(CanWalkBetween(world.LoadedGround.CubeWayfinder!, world.LoadedGround.CubeGridIds, mercerFeet, marenFeet),
                "Expected Mercer -> Maren route on Redgate WalkGrid.");

            // 2. Firing range soldiers stand on solid dry ground and can route.
            game.GoTo("range");
            for (int i = 0; i < 15; i++) game.Step(default, 1f / 60f);
            foreach (ActorId soldier in new[] { world.Range.EastSoldier, world.Range.DiagonalSoldier, world.Range.CloseSoldier })
            {
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(soldier));
                Vector3 sFeet = world.Roster.StandingOf(soldier).Feet;
                (double sx, double sy, double sz) = country.WorldFromLocal(sFeet);
                double standY = land.StandHeightAt(sx, sz);
                Assert.True(land.ColumnAt(sx, sz).CanStandDry, "Soldier not on dry ground.");
                Assert.True(sy >= standY - 0.35 && sy <= standY + 1.25, $"Soldier feet Y={sy:F2} drifted off ground {standY:F2}.");
            }
            Vector3 eastFeet = world.Roster.StandingOf(world.Range.EastSoldier).Feet;
            Vector3 closeFeet = world.Roster.StandingOf(world.Range.CloseSoldier).Feet;
            Vector3 midRangeGoal = Vector3.Lerp(closeFeet, eastFeet, 0.55f);
            Assert.True(CanWalkBetween(world.LoadedGround.CubeWayfinder!, world.LoadedGround.CubeGridIds, closeFeet, midRangeGoal),
                "Expected Close -> mid-range soldier route on Range WalkGrid.");

            // 3. Blasting a crater on a Clear hillside removes voxels and records edits cleanly.
            country.JumpToWorld(618.0, -426.0);
            Vector3 hillFeet = country.SpawnFeetAt(new ChaosSite("hill", "Hill", ChaosSiteKind.Outpost, 0, 618.0, -426.0, land.HeightAt(618.0, -426.0), 1.0));
            ChaosBlastResult blast = country.BlastCrater(hillFeet + new Vector3(0, 1.6f, 0), Vector3.Normalize(new Vector3(0.4f, -0.8f, -0.4f)));
            Assert.True(blast.Hit && blast.RemovedVoxels > 0, "Expected crater blast on Clear hillside to remove voxels.");

            // 4. Grain wagon completes its full journey from Northbank to Redgate Granary.
            world.Rest(world.Convoy.OutboundTravelSeconds + 180);
            Assert.True(world.Convoy.Delivered, "Grain wagon did not arrive at Redgate Granary.");
            Assert.Empty(world.Warned);
        });
    }
}
