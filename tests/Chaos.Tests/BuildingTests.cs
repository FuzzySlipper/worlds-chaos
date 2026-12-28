using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using Xunit.Abstractions;

namespace Chaos.Tests;

public sealed class BuildingTests(ITestOutputHelper output)
{
    [Fact]
    public void Redgate_granary_file_matches_original_hardcoded_cubes_voxel_for_voxel()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding granary = lib.Get("redgate_granary");
        ChaosBuildingPalette palette = lib.Palettes.GetOrDefault(granary.Meta.DefaultPalette);

        // Original 9 hardcoded boxes from ChaosStructures.AppendRedgate
        const float wall = 0.375f;
        const float granaryH = 3.25f;
        ChaosStructureBox[] expectedBoxes =
        [
            new(new(6, 0, -9), new(6 + wall, granaryH, -5.5f), ChaosStructureSlot.PlasterWall),
            new(new(6, 0, -2.5f), new(6 + wall, granaryH, 1), ChaosStructureSlot.PlasterWall),
            new(new(6, 2.375f, -5.5f), new(6 + wall, granaryH, -2.5f), ChaosStructureSlot.PlasterWall),
            new(new(6 + wall, 0, -9), new(15, granaryH, -9 + wall), ChaosStructureSlot.PlasterWall),
            new(new(6 + wall, 0, 1 - wall), new(15, granaryH, 1), ChaosStructureSlot.PlasterWall),
            new(new(15 - wall, 0, -9 + wall), new(15, granaryH, 1 - wall), ChaosStructureSlot.PlasterWall),
            new(new(5.75f, granaryH, -9.25f), new(15.25f, granaryH + 0.375f, 1.25f), ChaosStructureSlot.TimberBeam),
            new(new(6.75f, granaryH + 0.375f, -8.5f), new(14.25f, granaryH + 0.875f, 0.5f), ChaosStructureSlot.SlateRoof),
            new(new(13.0f, 0, -2.25f), new(14.375f, 1.125f, -0.375f), ChaosStructureSlot.WoodCrate),
        ];

        List<ChaosStructureBox> actualBoxes = granary.ToBoxes(new Vector3(5.75f, 0f, -9.25f), Vector3.Zero, 0, palette);

        static uint SampleBoxes(IReadOnlyList<ChaosStructureBox> boxes, float wx, float wy, float wz)
        {
            foreach (ChaosStructureBox b in boxes)
                if (wx >= b.Min.X && wx <= b.Max.X && wy >= b.Min.Y && wy <= b.Max.Y && wz >= b.Min.Z && wz <= b.Max.Z)
                    return b.MaterialSlot;
            return 0;
        }

        // Verify EVERY 12.5 cm cube center across the full bounding envelope (+1 cube halo on all sides)
        const float step = 0.125f;
        int checkedCubes = 0;
        int solidMatches = 0;
        for (int iy = -1; iy <= 34; iy++)
        {
            float wy = (iy + 0.5f) * step;
            for (int iz = -1; iz <= 85; iz++)
            {
                float wz = -9.25f + (iz + 0.5f) * step;
                for (int ix = -1; ix <= 77; ix++)
                {
                    float wx = 5.75f + (ix + 0.5f) * step;
                    uint expected = SampleBoxes(expectedBoxes, wx, wy, wz);
                    uint actual = SampleBoxes(actualBoxes, wx, wy, wz);
                    Assert.Equal(expected, actual);
                    checkedCubes++;
                    if (actual != 0) solidMatches++;
                }
            }
        }

        Assert.True(checkedCubes > 200_000);
        Assert.Equal(granary.CountSolid(), solidMatches);
        Assert.True(actualBoxes.Count <= 16, $"Expected compact greedy box decomposition, got {actualBoxes.Count} boxes.");
    }

    [Fact]
    public void All_authored_buildings_pass_game_validator()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        Assert.Contains("redgate_granary", lib.Buildings.Keys);
        Assert.Contains("townhouse_125", lib.Buildings.Keys);
        Assert.Contains("townhouse_0625", lib.Buildings.Keys);

        foreach (ChaosBuilding building in lib.Buildings.Values)
        {
            List<ChaosBuildingProblem> problems = ChaosBuildingValidator.Check(building, lib.Palettes);
            List<ChaosBuildingProblem> errors = [.. problems.Where(p => p.Severity == "error")];
            Assert.True(errors.Count == 0,
                $"Building '{building.Id}' failed validation: {string.Join("; ", errors.Select(e => $"{e.Where}: {e.Message}"))}");
        }
    }

    [Fact]
    public void Townhouse_variants_and_palettes_all_validate_and_stay_within_grid()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding house125 = lib.Get("townhouse_125");
        Assert.NotNull(house125.Meta.Parametric);
        Assert.Equal(5, house125.Meta.Parametric!.Variants.Count);

        foreach (ChaosBuildingVariantSpec spec in house125.Meta.Parametric.Variants)
        {
            ChaosBuilding variant = ChaosBuildingVariants.BuildVariant(house125, spec.Id, spec);
            List<ChaosBuildingProblem> problems = ChaosBuildingValidator.Check(variant, lib.Palettes);
            List<ChaosBuildingProblem> errors = [.. problems.Where(p => p.Severity == "error")];
            Assert.True(errors.Count == 0,
                $"Variant '{spec.Id}' failed validation: {string.Join("; ", errors.Select(e => $"{e.Where}: {e.Message}"))}");

            // Confirm two distinct town palettes produce distinct resolved material slots for the same house
            List<ChaosStructureBox> poorBoxes = variant.ToBoxes(Vector3.Zero, Vector3.Zero, 0, lib.Palettes.GetOrDefault("poor_quarter"));
            List<ChaosStructureBox> richBoxes = variant.ToBoxes(Vector3.Zero, Vector3.Zero, 0, lib.Palettes.GetOrDefault("rich_quarter"));
            HashSet<uint> poorSlots = [.. poorBoxes.Select(b => b.MaterialSlot)];
            HashSet<uint> richSlots = [.. richBoxes.Select(b => b.MaterialSlot)];
            Assert.NotEqual(poorSlots, richSlots);
        }
    }

    [Fact]
    public void Cube_size_comparison_measures_both_scales_and_street_of_20()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuildingPalette palette = lib.Palettes.GetOrDefault("redgate");

        ChaosBuildingMetrics m125 = lib.Get("townhouse_125").Measure(palette);
        ChaosBuildingMetrics m0625 = lib.Get("townhouse_0625").Measure(palette);

        Assert.Equal(0.125f, m125.CubeSize);
        Assert.Equal(0.0625f, m0625.CubeSize);
        Assert.Equal(m125.WidthMetres, m0625.WidthMetres, precision: 3);
        Assert.Equal(m125.DepthMetres, m0625.DepthMetres, precision: 3);
        Assert.Equal(m125.HeightMetres, m0625.HeightMetres, precision: 3);

        // 6.25 cm has ~8x as many cubes as 12.5 cm for the exact same building
        double ratio = (double)m0625.SolidCubes / m125.SolidCubes;
        Assert.InRange(ratio, 6.0, 10.0);
        Assert.Equal(m125.SolidCubes * 20L, m125.StreetOf20SolidCubes);
        Assert.Equal(m0625.SolidCubes * 20L, m0625.StreetOf20SolidCubes);
    }

    [Fact]
    public void Validator_rejects_narrow_door_blocked_spot_and_missing_stairs()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding house = lib.Get("townhouse_125");

        // Create a broken copy with a too-narrow door (4 cubes = 0.5 m < 0.75 m) and a spot stuck inside a wall
        ChaosDoorSpec narrowDoor = house.Meta.Doors[0] with { Id = "tiny_door", Width = 4 };
        ChaosSpotSpec wallSpot = house.Meta.Spots[0] with { Id = "in_wall", X = 6, Y = 5, Z = 6 };
        ChaosBuildingMeta badMeta = house.Meta with
        {
            Doors = [narrowDoor],
            Spots = [wallSpot],
        };
        ChaosBuilding broken = new(
            "broken_house", "Broken", house.CubeSize, house.SizeX, house.SizeY, house.SizeZ,
            [.. house.Roles], [.. house.Marks], house.Grid.ToArray(), badMeta);

        List<ChaosBuildingProblem> problems = ChaosBuildingValidator.Check(broken, lib.Palettes);
        Assert.Contains(problems, p => p.Severity == "error" && p.Where == "chaos.doors.tiny_door");
        Assert.Contains(problems, p => p.Severity == "error" && p.Where == "chaos.spots.in_wall");
    }

    [Fact]
    public void Blast_simulator_removes_cavity_and_detects_unsupported_and_lost_spots()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding house = lib.Get("townhouse_125");

        // Blast a 2.2 m shell right through the upper front wall & roof
        ChaosBlastSimulationResult blast = ChaosBuildingDestruction.SimulateBlast(house, new Vector3(3.75f, 4.5f, 5.75f), 2.2f);

        Assert.True(blast.RemovedByBlast > 500, "Expected significant cubes carved by 2.2 m shell.");
        Assert.Equal(blast.OriginalSolidCubes - blast.RemovedByBlast, blast.SupportedRemainingCubes + blast.UnsupportedCollapseCubes);
        Assert.True(blast.RoofShelterFraction < 1.0, "Roof shelter should drop after shelling upper facade/roof.");
        Assert.True(blast.SurvivingSpotIds.Count > 0, "House should still retain some usable spots after a partial hit.");
    }

    [Fact]
    public void Lod_downsampling_preserves_silhouette_across_50cm_and_2m_rings()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        ChaosBuilding house = lib.Get("townhouse_125");
        ChaosBuildingLodLevel[] rings = ChaosBuildingLod.BuildAllRings(house);

        Assert.Equal(3, rings.Length);
        Assert.Equal("Near", rings[0].RingName);
        Assert.Equal(0.5f, rings[1].TargetCubeMetres);
        Assert.Equal(2.0f, rings[2].TargetCubeMetres);
        Assert.True(rings[1].SilhouetteRetention > 0.85, $"50 cm LOD retention too low: {rings[1].SilhouetteRetention:P1}");
        Assert.True(rings[2].SilhouetteRetention > 0.70, $"2 m LOD retention too low: {rings[2].SilhouetteRetention:P1}");
    }

    [Fact]
    public void Showcase_places_comparison_and_street_in_real_engine()
    {
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions());
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);

            string compare = game.CompareBuildingCubeSizes("redgate");
            output.WriteLine(compare);
            Assert.Contains("12.5 cm:", compare);
            Assert.Contains("6.25 cm:", compare);
            Assert.True(game.Country.BuildingShowcase.HasFineSession);

            string street125 = game.PlaceBuildingStreet("125", "poor_quarter", "rich_quarter", 20);
            output.WriteLine(street125);
            Assert.Contains("street of 20 houses (12.5 cm", street125);
            Assert.False(game.Country.BuildingShowcase.HasFineSession);

            // The roster and the controller must arrive together, even when
            // the old location is still inside the new live area.
            Vector3 start = game.Player.Feet;
            Assert.True(Vector3.Distance(start, game.World.PlayerSceneFeet) < .05f);
            var walk = default(FpsInputFrame) with { Movement = Vector2.UnitY };
            for (int i = 0; i < 12; i++) game.Step(walk, 1f / 60);
            Assert.Null(game.World.Play.HeldBy);
            Assert.True(game.Player.Feet.Z > start.Z + .5f);

            string street0625 = game.PlaceBuildingStreet("0625", "poor_quarter", "rich_quarter", 20);
            output.WriteLine(street0625);
            Assert.Contains("street of 20 houses (6.25 cm", street0625);
            Assert.True(game.Country.BuildingShowcase.HasFineSession);

            string cleared = game.ClearBuildingShowcase();
            Assert.Contains("Cleared", cleared);
            Assert.False(game.Country.BuildingShowcase.HasFineSession);
        });
    }
}
