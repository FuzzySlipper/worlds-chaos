using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>How the broken places of a rock face look. All lengths are whole cubes.</summary>
internal sealed record BreakSettings
{
    /// <summary>How far apart broken places lie: about the width of one with the calm face beside it.</summary>
    internal double Patch { get; init; } = 46;

    /// <summary>Where the breaking starts and where it is at its strongest, as a level of the noise (-1 to 1). Higher is calmer.</summary>
    internal double From { get; init; } = .02;
    internal double Full { get; init; } = .55;

    /// <summary>What the foot of a wall and the edges of a block add to that level, and how high the foot reaches.</summary>
    internal double AtFoot { get; init; } = .30;
    internal double AtEdge { get; init; } = .20;
    internal int Foot { get; init; } = 12;

    /// <summary>Walls lower than the first stay calm, and from the second on they break as they like: steps are walked on.</summary>
    internal int WallFrom { get; init; } = 6;
    internal int WallFull { get; init; } = 14;

    /// <summary>How high a course and how wide a block is on average, and how far each strays.</summary>
    internal int High { get; init; } = 7;
    internal int HighStray { get; init; } = 3;
    internal int Wide { get; init; } = 12;
    internal int WideStray { get; init; } = 5;

    /// <summary>The share of blocks that are two on top of each other, that have fallen out, that are dark, and of single dark cubes.</summary>
    internal double Split { get; init; } = .35;
    internal double Fallen { get; init; } = .08;
    internal double Dark { get; init; } = .16;
    internal double DarkCubes { get; init; } = .03;

    /// <summary>The share of the ledges in a broken place that moss grows on.</summary>
    internal double Moss { get; init; } = .22;
}

/// <summary>Where in its wall a cube is: how high above the foot, how high the wall is, and whether it is near an upright edge or joint.</summary>
internal readonly record struct WallSpot(int AboveFoot, int Wall, bool AtEdge);

/// <summary>What breaking did at one place of a face: how many cubes it stands out (or lies back, below 0) and whether it is dark.</summary>
internal readonly record struct RockBreak(int Out, bool Dark, double Strength);

/// <summary>
/// Broken places in rock faces: courses of uneven blocks that stand out and lie back, with a dark bed set back between two
/// courses. Strong in some places, running out to the calm face around them. Seed and place in, so it is the same rock
/// whichever piece of land is made first, and whatever it is then made of: cubes, set-on pieces or relief.
/// </summary>
internal static class RockBreaks
{
    /// <summary>The farthest a block stands out of its face or lies back in it.</summary>
    internal const int Most = 3;

    /// <summary>How broken the rock is at a cube, 0 (calm) to 1.</summary>
    internal static double Strength(ulong seed, double x, double y, double z, in WallSpot spot, BreakSettings rock)
    {
        double tall = LandNoise.Ease(rock.WallFrom, rock.WallFull, spot.Wall);
        if (tall <= 0) return 0;
        double level = 1.25 * LandNoise.Fbm(seed ^ 0xB4EACUL, (x + .55 * y) / rock.Patch, (z - .55 * y) / rock.Patch, octaves: 2, persistence: .5);
        if (spot.AboveFoot < rock.Foot) level += rock.AtFoot * (1 - Math.Max(0, spot.AboveFoot) / (double)rock.Foot);
        if (spot.AtEdge) level += rock.AtEdge;
        return tall * LandNoise.Ease(rock.From, rock.Full, level);
    }

    internal static RockBreak At(ulong seed, int x, int y, int z, in WallSpot spot, BreakSettings rock)
    {
        // Courses run level for some metres and then meet others at a joint.
        int lift = (int)(Hash(seed, x >> 6, z >> 6) % 7);
        (int course, int into, int high) = Cut(seed ^ 0xC0UL, y + lift, rock.High, rock.HighStray, 0);
        (int bx, int inX, int wideX) = Cut(seed ^ 0xC1UL, x, rock.Wide, rock.WideStray, course);
        (int bz, int inZ, int wideZ) = Cut(seed ^ 0xC2UL, z, rock.Wide, rock.WideStray, course);
        ulong id = Hash(Hash(seed, course, lift), bx, bz);

        double strength = Strength(seed, x - inX + wideX * .5, y - into + high * .5, z - inZ + wideZ * .5, spot, rock);
        if (strength <= 0) return default;
        bool loose = Share(id, 1) < strength * 1.15;
        // The nearer to the calm face, the less a block may move.
        int most = strength < .3 ? 1 : strength < .6 ? 2 : Most;
        int stands = loose ? Between(-most, most, Share(id, 2)) : 0;
        if (loose && high > 5 && Share(id, 3) < rock.Split && into < 2 + (int)(Share(id, 4) * (high - 4)))
            stands = Between(-most, most - 1, Share(id, 5));
        if (loose && Share(id, 6) < rock.Fallen) stands = -most;
        bool dark = loose && Share(id, 7) < rock.Dark;

        // The bed between two courses lies back in the shade.
        if (into == high - 1 && (loose || strength > .5)) return new(Math.Max(Math.Min(stands, 0) - 1, -Most), true, strength);
        if (!dark && Share(Hash(seed ^ 0xDA4CUL, x * 73856093L ^ z, y), 8) < rock.DarkCubes * strength) dark = true;
        return new(stands, dark, strength);
    }

    /// <summary>Whether moss grows on the ledge at a cube.</summary>
    internal static bool IsMossy(ulong seed, int x, int y, int z, double strength, BreakSettings rock) =>
        strength > .15 && Share(Hash(seed ^ 0x3055UL, x >> 2, z >> 2), y >> 1) < rock.Moss && Share(Hash(seed ^ 0x3056UL, x, z), y) < .7;

    /// <summary>Which stretch of uneven length a cube is in, how far in, and how long the stretch is.</summary>
    private static (int Index, int Into, int Length) Cut(ulong seed, int at, int mean, int stray, int lane)
    {
        int index = Floor(at, mean);
        int from = index * mean + Jitter(seed, index, lane, stray);
        if (at < from) from = --index * mean + Jitter(seed, index, lane, stray);
        int to = (index + 1) * mean + Jitter(seed, index + 1, lane, stray);
        return (index, at - from, to - from);
    }

    private static int Jitter(ulong seed, int index, int lane, int stray) => (int)(Hash(seed, index, lane) % (ulong)(stray + 1));
    private static int Floor(int value, int by) => value >= 0 ? value / by : (value - by + 1) / by;
    private static int Between(int low, int high, double share) => low + (int)(share * (high - low + 1) * .9999);
    private static double Share(ulong id, int what) => (Hash(id, what, 0) >> 11) / (double)((1UL << 53) - 1UL);

    private static ulong Hash(ulong seed, long a, long b)
    {
        ulong v = seed ^ (unchecked((ulong)a) * 0x9E3779B185EBCA87UL) ^ (unchecked((ulong)b) * 0xC2B2AE3D27D4EB4FUL);
        v += 0x9E3779B97F4A7C15UL;
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return v ^ (v >> 31);
    }
}
