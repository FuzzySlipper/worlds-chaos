using System.Numerics;
using System.Text.Json;
using Chaos.Dens;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class DenHostFixture : IDisposable
{
    internal EngineTestHost Host { get; } = CountryWeaponInput.CreateHost();
    public void Dispose() => Host.Dispose();
}

public sealed class DenTests(DenHostFixture fixture) : IClassFixture<DenHostFixture>
{
    [Fact]
    public void Den_catalog_loads_valid_data_driven_high_mantles_spec()
    {
        DenCatalog catalog = DenCatalog.Default;
        Assert.True(catalog.TryGet("high-mantles", out DenKindSpec? spec));
        Assert.NotNull(spec);
        Assert.Equal("wild", spec!.FactionKind);
        Assert.False(spec.Joinable);
        Assert.Empty(DenCatalog.Validate(spec));
        Assert.Equal(3, spec.Geometry.Perches.Length);
        Assert.Equal(2, spec.Geometry.AirVents.Count);

        // Embedded resource fallback loads the exact same archetype even when no disk directory is given.
        DenCatalog embedded = DenCatalog.Load(contentDensDirectory: null);
        Assert.True(embedded.TryGet("high-mantles", out DenKindSpec? embSpec));
        Assert.Equal(spec.Name, embSpec!.Name);

        // Validation catches clearance regressions (e.g. throat too low for folded watcher).
        DenKindSpec cramped = spec with
        {
            Geometry = spec.Geometry with
            {
                Throat = spec.Geometry.Throat with { MinHeight = 1.5 },
            },
        };
        Assert.NotEmpty(DenCatalog.Validate(cramped));
    }

    [Fact]
    public void Seed_7_places_reproducible_high_mantles_den_on_dry_hillside_away_from_towns_and_roads()
    {
        ChaosLand first = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
        ChaosLand second = ChaosLand.FromFields(ChaosVoxelCountry.DefaultSeed, first.Fields);

        Assert.True(first.Dens.Count >= 1, "Seed 7 must place at least one High Mantles den.");
        Assert.Equal(first.Dens.Count, second.Dens.Count);

        for (int i = 0; i < first.Dens.Count; i++)
        {
            ChaosDen a = first.Dens.All[i];
            ChaosDen b = second.Dens.All[i];
            Assert.Equal(a.Id, b.Id);
            Assert.Equal(a.AnchorX, b.AnchorX);
            Assert.Equal(a.FloorY, b.FloorY);
            Assert.Equal(a.AnchorZ, b.AnchorZ);
            Assert.Equal(a.ForwardX, b.ForwardX);
            Assert.Equal(a.ForwardZ, b.ForwardZ);

            // Must be on dry ground, clear of towns and not sitting directly on a road.
            ChaosColumn col = first.ColumnAt(a.AnchorX, a.AnchorZ);
            Assert.True(col.IsDryLand);
            Assert.False(col.IsOnSitePad);
            Assert.False(col.IsOnRoad);
            Assert.True(a.NearestRoadDistance >= a.Spec.Placement.MinDistanceFromRoads - 1e-3);
            Assert.Equal(2, a.AirVents.Length);
            Assert.Equal(3, a.Perches.Length);
            Assert.True(a.ReturnPath.Length >= 4);

            foreach (ChaosSite site in first.Sites)
            {
                double dist = Math.Sqrt(Math.Pow(site.X - a.AnchorX, 2) + Math.Pow(site.Z - a.AnchorZ, 2));
                Assert.True(dist >= a.Spec.Placement.MinDistanceFromTowns - 1.0,
                    $"Den {a.Id} too close ({dist:F1} m) to site {site.Name}.");
            }
        }
    }

    [Fact]
    public void Placement_generalises_across_multiple_seeds_and_handles_no_fitting_ground_gracefully()
    {
        foreach (ulong seed in new ulong[] { 7, 11, 19, 42 })
        {
            ChaosLand land = ChaosLand.Generate(seed);
            Assert.True(land.Dens.Count >= 1, $"Seed {seed} should place at least one den.");
            DenKindPlacementReport report = Assert.Single(land.Dens.Reports);
            Assert.NotEqual(DenPlacementOutcome.NoFittingGround, report.Outcome);
        }

        // Verify graceful handling when no ground matches (e.g. impossible elevation with fallback disabled).
        ChaosLand baseLand = ChaosLand.Generate(7);
        Assert.True(DenCatalog.Default.TryGet("high-mantles", out DenKindSpec? hm));
        DenKindSpec impossible = hm! with
        {
            Id = "impossible-ridge",
            Placement = hm.Placement with
            {
                MinElevationAboveSea = 5000.0,
                AllowFallbackSlope = false,
            },
        };
        ChaosDens none = DenPlacer.PlaceAll(baseLand.Map, baseLand.Ground, 7, baseLand.Sites, baseLand.RoadSegments, [impossible]);
        Assert.Equal(0, none.Count);
        DenKindPlacementReport noneReport = Assert.Single(none.Reports);
        Assert.Equal(DenPlacementOutcome.NoFittingGround, noneReport.Outcome);

        // Verify Tier-2 fallback kicks in when Tier-1 preferred criteria cannot be satisfied.
        DenKindSpec fallbackOnly = hm with
        {
            Id = "fallback-mantles",
            Placement = hm.Placement with
            {
                MinElevationAboveSea = 5000.0,
                AllowFallbackSlope = true,
                FallbackMinSlope = 0.08,
                FallbackMinElevationAboveSea = 5.0,
            },
        };
        ChaosDens fb = DenPlacer.PlaceAll(baseLand.Map, baseLand.Ground, 7, baseLand.Sites, baseLand.RoadSegments, [fallbackOnly]);
        Assert.True(fb.Count >= 1, "Fallback tier should place a den when preferred elevation is unreachable.");
        Assert.Equal(DenPlacementTier.Fallback, fb.All[0].Tier);
        Assert.Equal(DenPlacementOutcome.PlacedWithFallback, Assert.Single(fb.Reports).Outcome);
    }

    [Fact]
    public void Carved_den_geometry_clearances_navigation_and_debug_commands_work_end_to_end()
    {
        fixture.Host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosVoxelCountry country = game.Country!;
            Assert.NotEmpty(country.Land.Dens.All);
            ChaosDen den = country.Land.Dens.All[0];

            // 1. Debug commands (summary, studio JSON, landmark jumps).
            string summary = game.ListDens();
            Assert.Contains("high-mantles-1", summary);
            string json = game.ListDens("json");
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
                Assert.True(doc.RootElement.GetArrayLength() >= 1);
                Assert.Equal("high-mantles-1", doc.RootElement[0].GetProperty("Den").GetProperty("Id").GetString());
                Assert.Equal("high-mantles-1", doc.RootElement[0].GetProperty("Household").GetProperty("DenId").GetString());
            }
            foreach (string spot in new[] { "chamber", "ridge", "vent", "mouth" })
            {
                string visited = game.VisitDen("1", spot);
                Assert.Contains("high-mantles-1", visited);
                Assert.Contains(spot, visited);
            }

            // 2. Real Ring-0 12.5 cm voxel cave structure: solid floor, open mouth/throat/chamber, solid roof, cistern, paired air vents.
            ChaosVoxelRing ring = country.NearRing;
            const float pitch = ChaosVoxelPitch.Medium;
            uint SampleAt(double wx, double wy, double wz)
            {
                int vx = (int)Math.Floor(wx / pitch);
                int vy = (int)Math.Floor(wy / pitch);
                int vz = (int)Math.Floor(wz / pitch);
                int cx = ChaosVoxelRing.FloorDiv(vx, ChaosVoxelRing.ChunkEdge);
                int cy = ChaosVoxelRing.FloorDiv(vy, ChaosVoxelRing.ChunkEdge);
                int cz = ChaosVoxelRing.FloorDiv(vz, ChaosVoxelRing.ChunkEdge);
                uint[] cubes = ring.CubesOf(cx, cy, cz);
                int lx = vx - cx * ChaosVoxelRing.ChunkEdge;
                int ly = vy - cy * ChaosVoxelRing.ChunkEdge;
                int lz = vz - cz * ChaosVoxelRing.ChunkEdge;
                return cubes[(lz * ChaosVoxelRing.ChunkEdge + ly) * ChaosVoxelRing.ChunkEdge + lx];
            }

            foreach (Vector3 pt in new[] { den.MouthPoint, den.ThroatMidPoint, den.ChamberPoint })
            {
                uint floorMat = SampleAt(pt.X, den.FloorY - pitch * 0.5, pt.Z);
                Assert.NotEqual(0u, floorMat);
                Assert.NotEqual((uint)ChaosTerrainMaterial.Water, floorMat);
                Assert.Equal(0u, SampleAt(pt.X, den.FloorY + 1.0, pt.Z));
            }

            double chamberCeil = den.FloorY + den.Spec.Geometry.Chamber.Height;
            int solidRoofCubes = 0;
            for (double h = 0.25; h <= den.Spec.Geometry.MinRoofThickness + 0.5; h += pitch)
            {
                uint slot = SampleAt(den.ChamberPoint.X, chamberCeil + h, den.ChamberPoint.Z);
                if (slot != 0 && slot != (uint)ChaosTerrainMaterial.Water)
                    solidRoofCubes++;
            }
            Assert.True(solidRoofCubes >= 10, $"Expected solid rock roof over chamber, found {solidRoofCubes} solid cubes.");

            uint cisternSlot = SampleAt(den.CisternPoint.X, den.FloorY - den.Spec.Geometry.Chamber.CisternDepth + pitch * 0.5, den.CisternPoint.Z);
            Assert.Equal((uint)ChaosTerrainMaterial.Water, cisternSlot);

            foreach (DenAirVent vent in den.AirVents)
            {
                for (double wy = vent.ChamberCeilingWorld.Y; wy <= vent.SurfaceMouthWorld.Y + 0.5; wy += pitch)
                    Assert.Equal(0u, SampleAt(vent.ChamberCeilingWorld.X, wy, vent.ChamberCeilingWorld.Z));
            }

            // 3. Clearance: players, working defenders (Tongs/Crook/Smother), and folded High Mantles stay on the cave floor via RoomFrom.
            DenClearanceSpec clr = den.Spec.Clearance;
            Vector3[] spine = den.InteriorSpineWaypoints();
            foreach (DenBodyEnvelope body in new[] { clr.PlayerStanding, clr.DefenderWorking, clr.WatcherFolded })
            {
                for (int i = 0; i < spine.Length; i++)
                {
                    Vector3 wp = spine[i];
                    double settled = ring.RoomFrom(wp.X, wp.Y, wp.Z, body.Radius, body.Height);
                    Assert.True(settled <= wp.Y + 0.30,
                        $"Body (r={body.Radius}, h={body.Height}) bumped from Y={wp.Y:F2} to {settled:F2} at spine[{i}] ({wp.X:F1},{wp.Z:F1}).");
                }
            }
            double unfoldedY = ring.RoomFrom(
                den.ChamberPoint.X, den.ChamberPoint.Y, den.ChamberPoint.Z,
                clr.WatcherUnfolded.Radius, clr.WatcherUnfolded.Height);
            Assert.True(unfoldedY <= den.FloorY + 0.15,
                $"Unfolded watcher bumped from FloorY={den.FloorY:F2} to {unfoldedY:F2} inside chamber.");

            // 4. Multi-layer WalkGrid discovers BOTH the interior cave floor AND the exterior ridge roof simultaneously.
            for (ulong step = 0; step < 8; step++)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, step, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, []));
            }
            Wayfinder? ways = game.World!.LoadedGround.CubeWayfinder;
            ulong[] grids = game.World!.LoadedGround.CubeGridIds;
            Assert.NotNull(ways);

            static (bool Arrived, float MaxY, Vector3 FinalFeet) WalkThrough(Wayfinder wf, ulong[] gridIds, ulong walkerId, Vector3 start, Vector3 goal)
            {
                Walker w = new(walkerId, start, 0, ChaosPeople.PersonSize);
                float maxY = start.Y;
                for (ulong s = 1; s <= 1500; s++)
                {
                    WalkStep ws = wf.Step(w, new WalkRequest(goal, 3.0f / 60f, 1f / 60f, gridIds, 8192, s));
                    w = new Walker(walkerId, ws.Feet, ws.Yaw, ChaosPeople.PersonSize);
                    maxY = MathF.Max(maxY, w.Feet.Y);
                    if (Vector2.Distance(new(w.Feet.X, w.Feet.Z), new(goal.X, goal.Z)) < 1.5f
                        && MathF.Abs(w.Feet.Y - goal.Y) < 1.25f)
                        return (true, maxY, w.Feet);
                }
                return (false, maxY, w.Feet);
            }

            Vector3 startScene = country.LocalFromWorld(den.ApproachPoint.X, den.ApproachPoint.Y, den.ApproachPoint.Z);
            Vector3 goalScene = country.LocalFromWorld(den.ChamberPoint.X, den.ChamberPoint.Y, den.ChamberPoint.Z);
            (bool arrivedChamber, float maxPathY, Vector3 finalChamber) = WalkThrough(ways!, grids, 9101UL, startScene, goalScene);
            Assert.True(arrivedChamber, $"Walker should walk from approach {startScene} into chamber {goalScene} (ended at {finalChamber}, maxY={maxPathY:F2}).");
            float expectedCeiling = (float)(den.FloorY + den.Spec.Geometry.Mouth.Height + 0.5);
            Assert.True(maxPathY < expectedCeiling,
                $"Walker climbed to Y={maxPathY:F2} (above mouth ceiling {expectedCeiling:F2}) instead of walking through the cave.");

            Vector3 perch0 = den.Perches[0].WorldFoot;
            Vector3 perch1 = den.Perches[1].WorldFoot;
            (bool arrivedRidge, _, Vector3 finalRidge) = WalkThrough(
                ways!, grids, 9102UL,
                country.LocalFromWorld(perch0.X, perch0.Y, perch0.Z),
                country.LocalFromWorld(perch1.X, perch1.Y, perch1.Z));
            Assert.True(arrivedRidge, $"Multi-layer WalkGrid should also walk between ridge perches (ended at {finalRidge}).");
        });
    }

    [Fact]
    public void Den_rock_takes_blast_damage_and_preserves_edits_across_eviction_and_save_reload()
    {
        fixture.Host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosVoxelCountry country = game.Country!;
            ChaosDen den = country.Land.Dens.All[0];

            country.JumpToWorld(den.MouthPoint.X, den.MouthPoint.Z);

            // Target solid rock jamb right beside the lower mouth.
            Vector3 jambWorld = den.WorldFromLocal(den.Spec.Geometry.Mouth.Width * 0.5 + 0.75, 1.25, 0.5);
            Vector3 jambLocal = country.LocalFromWorld(jambWorld.X, jambWorld.Y, jambWorld.Z);

            DenInspectionSnapshot before = den.InspectRuntime(country.Land);
            Assert.Equal(0, before.RecordedVoxelEditsInBounds);

            ChaosBlastResult blast = country.BlastAt(jambLocal, radiusMetres: 1.4f, power: 4.5f, out _);
            Assert.True(blast.Hit);
            Assert.True(blast.RemovedVoxels > 0, "Blasting the den rock jamb must remove real voxels.");

            DenInspectionSnapshot after = den.InspectRuntime(country.Land);
            Assert.True(after.RecordedVoxelEditsInBounds > 0);

            // Evict and rebuild all Ring 0 chunks around the den: player edits must survive intact.
            country.NearRing.RebuildAll(den.MouthPoint.X, den.MouthPoint.Z);
            const float pitch = ChaosVoxelPitch.Medium;
            int vx = (int)Math.Floor(jambWorld.X / pitch);
            int vy = (int)Math.Floor(jambWorld.Y / pitch);
            int vz = (int)Math.Floor(jambWorld.Z / pitch);
            VoxelReadout reloaded = engine.Voxel.Read(new(country.NearRing.Session, new(vx, vy, vz)));
            Assert.False(reloaded.Present && reloaded.MaterialSlot != 0,
                "Blasted den jamb voxel must remain cleared after chunk eviction and reload.");

            // Export and import edits into a fresh ChaosLand instance (save/reload round-trip).
            var savedEdits = country.NearRing.ExportChunkEdits();
            ChaosLand freshLand = country.Land.WithFreshEdits();
            freshLand.ImportChunkEdits(savedEdits);
            Assert.Equal(after.RecordedVoxelEditsInBounds, freshLand.Dens.All[0].InspectRuntime(freshLand).RecordedVoxelEditsInBounds);
        });
    }
}
