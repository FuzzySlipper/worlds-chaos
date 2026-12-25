using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>
/// Seeded country recipe for Chaos and Opportunity built on <c>RustyWorlds.Land</c>.
/// Produces an 8.192 km country with a southern bay, a fertile central valley basin for
/// rival towns and grain roads, a northern highland range, rivers, and drowned valley lakes.
/// Pure C# with no Engine dependency.
/// </summary>
internal static class ChaosLandRecipe
{
    /// <summary>Side length of the country in metres (8.192 km across, centred at 0, 0).</summary>
    internal const double Size = 8192;

    /// <summary>Grid spacing in metres.</summary>
    internal const double Spacing = 48;

    internal static readonly HeightSettings Heights = new() { Peak = 220, WaterLevel = 2 };
    internal static readonly WaterSettings Water = new()
    {
        RiverFrom = .7,
        LeastLakeDepth = 5,
        LeastHalfWidth = 3,
        LeastDepth = .9,
        BankHeight = .25,
    };
    internal static readonly GroundSettings Ground = new() { BareFrom = .36, Bare = .72 };
    internal static readonly RockSettings RockRules = new();
    internal static readonly ClimateSettings ClimateRules = new() { WarmSide = .80, ColdSide = .45 };

    /// <summary>Generates deterministic <see cref="LandFields"/> for a seed (what a campaign save stores).</summary>
    internal static LandFields MakeFields(ulong seed)
    {
        LandGrid grid = LandGrid.For(Size, Spacing);
        Climate climate = new(seed, ClimateRules);

        double[] land = new double[grid.Count];
        double[] uplift = new double[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            (double wx, double wz) = SeededLand.Warp(seed, grid.X(i), grid.Z(i), wavelength: 1900, distance: 1050);
            double fromMiddle = Math.Sqrt(wx * wx + wz * wz);
            // Open a sheltered bay in the south-west while keeping a broad inland valley and northern highlands.
            double fromBay = Math.Sqrt((wx + 1350) * (wx + 1350) + (wz - 1750) * (wz - 1750));
            land[i] = Math.Clamp(Math.Min(3400 - fromMiddle, fromBay - 1250) / 520, -1, 1);

            // Northern mountain spine (z around -1900) and gentle eastern ridge, leaving the central valley open.
            double northSpine = Math.Exp(-Math.Pow((wz + 1900) / 780, 2));
            double eastRidge = .65 * Math.Exp(-Math.Pow((wx - 2100) / 720, 2));
            uplift[i] = .35 + 1.25 * Math.Max(northSpine, eastRidge);
        }

        Relief relief = Relief.Start(grid, seed, new(land, uplift, SeaSides: [true, true, true, true]), Rock.Hardness(grid, seed, RockRules), new());
        Erosion.Evolve(relief, h => climate.Rainfall(grid, h, relief.Sea), steps: 90, rainEvery: 30, new());
        double[] height = RustyWorlds.Land.Heights.InMetres(relief, Heights);
        Erosion.Slide(grid, height, relief.Sea, steepest: .72, passes: 40);

        double[] rain = climate.Rainfall(grid, height, relief.Sea, metres: true);
        LakeBeds lakes = new(relief, height, rain, Heights, seed);
        lakes.SinkAt(1500, -900, radius: 240, depth: 18);
        lakes.DrownValleys(new() { Valleys = 3, ValleyCatchment = .7, Apart = 1200 });
        return LandFields.Finish(relief, height, rain, climate, Heights, Water);
    }

    /// <summary>Builds a queryable <see cref="LandMap"/> from fresh or saved <see cref="LandFields"/>.</summary>
    internal static LandMap MakeMap(LandFields fields, ulong seed) =>
        new(fields, seed, Heights, Water, Ground);
}
