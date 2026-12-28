using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>Stepped gullies, by which one gets through rock whose steps are too high. All lengths are whole cubes.</summary>
internal sealed record WaySettings
{
    /// <summary>How far one gully is from the next, how far it strays from a straight line, and over what length.</summary>
    internal double Apart { get; init; } = 150;
    internal double Stray { get; init; } = 44;
    internal double Over { get; init; } = 380;

    /// <summary>Half the width of the floor.</summary>
    internal double Half { get; init; } = 7;

    /// <summary>How high a step is, which has to be one a body can take, and how steeply the steps go down to the sides where the gully stands out.</summary>
    internal int Step { get; init; } = 3;
    internal double Scree { get; init; } = .9;

    /// <summary>How wide the stones are that the steps' edges are made of.</summary>
    internal int Stone { get; init; } = 7;

    /// <summary>How far one stone's step is out of line with the next one's, in cubes. Too little looks built, too much blocks the way.</summary>
    internal double Uneven { get; init; } = 3.2;

    /// <summary>How the two families of gullies lie, in radians.</summary>
    internal double Turned { get; init; } = .45;
}

/// <summary>
/// Two families of gullies that wander and cross. In them the rock lies about as high as the ground it was cut from, in level
/// steps that a body can take. Seed and place in, height out, like <see cref="RockSlabs"/>.
/// </summary>
internal static class RockWays
{
    /// <summary>How far (x, z) is from the middle of the nearest gully, in cubes.</summary>
    internal static double From(ulong seed, int x, int z, WaySettings ways)
    {
        (double sin, double cos) = Math.SinCos(ways.Turned);
        double u = x * cos + z * sin, v = z * cos - x * sin;
        return Math.Min(Along(seed ^ 0x3A11UL, u, v, x, z, ways), Along(seed ^ 0x3B22UL, v, u, x, z, ways));
    }

    /// <summary>What a block's top at (x, z) comes to beside or in a gully, for ground that is <paramref name="ground"/> cubes high there.</summary>
    internal static double Top(ulong seed, int x, int z, double top, double ground, WaySettings ways)
    {
        // Cut stone by stone, or a side that runs slantwise would be all ribs.
        int stoneZ = Floor(z, ways.Stone), shift = (stoneZ & 1) * ways.Stone / 2, stoneX = Floor(x + shift, ways.Stone);
        double beyond = From(seed, stoneX * ways.Stone - shift + ways.Stone / 2, stoneZ * ways.Stone + ways.Stone / 2, ways) - ways.Half;
        // Its sides are the upright faces of the blocks it was cut through.
        if (beyond > 0 && top >= ground - beyond * ways.Scree) return top;
        double at = ground - Math.Max(0, beyond) * ways.Scree + ways.Uneven * (LandNoise.Unit(seed ^ 0x3C33UL, stoneX, stoneZ) - .5);
        double step = Math.Floor(at / ways.Step + .5) * ways.Step;
        return beyond > 0 ? Math.Max(top, step) : step;
    }

    private static double Along(ulong seed, double across, double along, int x, int z, WaySettings ways)
    {
        double at = across + ways.Stray * 2 * LandNoise.Fbm(seed, x / ways.Over, z / ways.Over, octaves: 2, persistence: .4);
        return Math.Abs(at - Math.Round(at / ways.Apart) * ways.Apart);
    }

    private static int Floor(int value, int by) => value >= 0 ? value / by : (value - by + 1) / by;
}
