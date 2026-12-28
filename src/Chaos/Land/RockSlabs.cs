using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>How a kind of rock breaks. All lengths are whole cubes.</summary>
internal sealed record SlabSettings
{
    /// <summary>The least and the greatest side of a block, seen from above.</summary>
    internal int Least { get; init; } = 7;
    internal int Most { get; init; } = 16;

    /// <summary>The share of rock that stayed massive, and the greatest side of a block there.</summary>
    internal double Massive { get; init; } = .4;
    internal int MassiveMost { get; init; } = 36;

    /// <summary>The share of the massive rock that has hardly any joints, and the greatest side of a block there.</summary>
    internal double Solid { get; init; } = .4;
    internal int SolidMost { get; init; } = 72;

    /// <summary>How often a block that is small enough is left whole rather than cut again.</summary>
    internal double Whole { get; init; } = .35;

    /// <summary>How thick a bed is. A block's top lies on one, so steps are this high or a multiple of it.</summary>
    internal double Bed { get; init; } = 4;

    /// <summary>How far a bed's own level strays from an even spacing, as a share of it.</summary>
    internal double BedStray { get; init; } = .6;

    /// <summary>From this slope on, blocks keep to every second bed: fewer and higher steps, with wider tops between them.</summary>
    internal double SteepFrom { get; init; } = .5;

    /// <summary>On steep rock, benches with cliffs between them: how high from one bench to the next, and how much of it is so (0 to 1).</summary>
    internal double Bench { get; init; } = 44;
    internal double BenchShare { get; init; } = .92;

    /// <summary>The share of blocks that lost layers off their top, how thick a layer is and how many go at the most.</summary>
    internal double Lost { get; init; } = .4;
    internal int Layer { get; init; } = 1;
    internal int LostMost { get; init; } = 3;

    /// <summary>How long a joint runs before it steps aside by a cube. 0 keeps every joint straight.</summary>
    internal int Straight { get; init; } = 9;

    /// <summary>The share of joints that stand open, and how deep they are.</summary>
    internal double Open { get; init; } = .55;
    internal int CrackDepth { get; init; } = 3;

    /// <summary>The share of corners that are broken off, and how far in at the most.</summary>
    internal double Broken { get; init; } = .35;
    internal int BrokenMost { get; init; } = 3;

    /// <summary>How far in from its edges a block's top is rounded off.</summary>
    internal int Round { get; init; }
}

/// <summary>One block, seen from above, in cubes. <see cref="Id"/> is its own number for whatever is decided by chance.</summary>
internal readonly record struct Slab(int West, int North, int Width, int Depth, ulong Id)
{
    internal bool Has(int x, int z) => x >= West && z >= North && x < West + Width && z < North + Depth;
    internal double MiddleX => West + Width * .5;
    internal double MiddleZ => North + Depth * .5;
}

/// <summary>
/// Rock that broke along its joints and beds: blocks of uneven size with level tops, upright faces and open cracks.
/// Seed and place in, height out. It keeps nothing, so every piece of land gets the same rock whichever is made first.
/// </summary>
internal static class RockSlabs
{
    /// <summary>The side of the square that is cut into blocks at a time.</summary>
    internal const int Tile = 128;

    internal static int TileOf(int cube) => cube >> 7;

    /// <summary>The block that cube (x, z) belongs to.</summary>
    internal static Slab Find(ulong seed, int x, int z, SlabSettings rock)
    {
        int west = TileOf(x) * Tile, north = TileOf(z) * Tile, width = Tile, depth = Tile;
        ulong id = Hash(seed, TileOf(x), TileOf(z));
        int most = 0;
        while (true)
        {
            id = Hash(id, west, north);
            bool across = width >= 2 * rock.Least, along = depth >= 2 * rock.Least;
            if (!across && !along) break;
            // Rock is broken up in places and solid in others: that is settled for some metres at a time.
            if (most == 0 && width <= 72 && depth <= 72) most = Share(id, 24) >= rock.Massive ? rock.Most : Share(id, 25) < rock.Solid ? rock.SolidMost : rock.MassiveMost;
            bool small = width <= most && depth <= most;
            if (small && Share(id, 1) < rock.Whole) break;
            // The longer side is cut more often, so that few blocks are splinters.
            bool cutWidth = across && (!along || Share(id, 2) * (width + depth) < width + (width - depth) * .8);
            int side = cutWidth ? width : depth;
            int cut = Math.Clamp((int)Math.Round(side * (.28 + .44 * Share(id, 3))), rock.Least, side - rock.Least);
            if (cutWidth)
            {
                if (x < west + cut) width = cut;
                else { west += cut; width -= cut; }
            }
            else if (z < north + cut) depth = cut;
            else { north += cut; depth -= cut; }
        }
        return new(west, north, width, depth, id);
    }

    /// <summary>Where to look (x, z) up, so that joints aren't ruled lines: they step aside by a cube here and there.</summary>
    internal static (int X, int Z) Bend(ulong seed, int x, int z, SlabSettings rock)
    {
        if (rock.Straight <= 0) return (x, z);
        return (x + Aside(seed ^ 0xA11UL, z, x >> 5, rock.Straight), z + Aside(seed ^ 0xB22UL, x, z >> 5, rock.Straight));
    }

    /// <summary>The level of a block's top in cubes, for ground that is <paramref name="ground"/> cubes high in its middle.</summary>
    internal static int Top(ulong seed, in Slab slab, double ground, double slope, SlabSettings rock)
    {
        ground = OnBenches(seed, slab.MiddleX, slab.MiddleZ, ground, slope, rock);
        int every = slope >= rock.SteepFrom ? 2 : 1;
        long bed = (long)Math.Floor(ground / (rock.Bed * every)) * every;
        double best = double.NegativeInfinity;
        // The nearest of the beds around it.
        for (long i = bed - every; i <= bed + 2 * every; i += every)
        {
            double level = (i + rock.BedStray * (LandNoise.Unit(seed ^ 0x51AB5ED5UL, i, 0) - .5)) * rock.Bed;
            if (Math.Abs(level - ground) < Math.Abs(best - ground)) best = level;
        }
        int top = (int)Math.Round(best);
        if (Share(slab.Id, 4) < rock.Lost) top -= rock.Layer * (1 + (int)(rock.LostMost * Share(slab.Id, 23) * .999));
        return top;
    }

    /// <summary>How many cubes are missing from the block's top at cube (x, z): cracks, broken corners and rounding.</summary>
    internal static int Missing(in Slab slab, int x, int z, SlabSettings rock)
    {
        int fromWest = x - slab.West, fromNorth = z - slab.North;
        int fromEast = slab.Width - 1 - fromWest, fromSouth = slab.Depth - 1 - fromNorth;
        if ((fromWest == 0 && Share(slab.Id, 5) < rock.Open) || (fromNorth == 0 && Share(slab.Id, 6) < rock.Open)) return rock.CrackDepth;

        int missing = 0;
        int acrossX = Math.Min(fromWest, fromEast), acrossZ = Math.Min(fromNorth, fromSouth);
        int corner = (fromWest < fromEast ? 0 : 1) + (fromNorth < fromSouth ? 0 : 2);
        if (Share(slab.Id, 7 + corner) < rock.Broken)
        {
            int inX = 1 + (int)(rock.BrokenMost * Share(slab.Id, 11 + corner)), inZ = 1 + (int)(rock.BrokenMost * Share(slab.Id, 15 + corner));
            if (acrossX < inX && acrossZ < inZ) missing = 1 + (int)(2 * Share(slab.Id, 19 + corner));
        }
        if (rock.Round > 0)
        {
            double overX = Math.Max(0, rock.Round - acrossX - .5), overZ = Math.Max(0, rock.Round - acrossZ - .5);
            double over = Math.Min(rock.Round, Math.Sqrt(overX * overX + overZ * overZ));
            missing = Math.Max(missing, (int)Math.Round(rock.Round - Math.Sqrt(rock.Round * rock.Round - over * over)));
        }
        return missing;
    }

    private static double OnBenches(ulong seed, double x, double z, double ground, double slope, SlabSettings rock)
    {
        double share = rock.BenchShare * LandNoise.Ease(rock.SteepFrom - .15, rock.SteepFrom + .2, slope);
        if (share <= 0) return ground;
        // The benches rise and fall along the face and run out into each other.
        double phase = ground / rock.Bench + .7 * LandNoise.Fbm(seed ^ 0xBE7CUL, x / 420, z / 420, octaves: 2, persistence: .5);
        double into = phase - Math.Floor(phase);
        const double bench = .66, rise = .10;
        double stair = into < bench ? into / bench * rise : rise + (1 - rise) * LandNoise.Smooth((into - bench) / (1 - bench));
        return ground + share * rock.Bench * (stair - into + .27);
    }

    private static int Aside(ulong seed, int along, int lane, int straight)
    {
        // Stretches of uneven length: each border between two is moved by its own chance.
        int stretch = along >= 0 ? along / straight : (along - straight + 1) / straight;
        int into = along - stretch * straight;
        if (into < (int)(straight * .8 * LandNoise.Unit(seed, stretch, lane))) stretch--;
        double turn = LandNoise.Unit(seed ^ 0xC33UL, stretch, lane);
        return turn < .27 ? -1 : turn > .73 ? 1 : 0;
    }

    internal static double Share(ulong id, int what) => (Hash(id, what, 0) >> 11) / (double)((1UL << 53) - 1UL);

    internal static ulong Hash(ulong seed, long a, long b)
    {
        ulong v = seed ^ (unchecked((ulong)a) * 0x9E3779B185EBCA87UL) ^ (unchecked((ulong)b) * 0xC2B2AE3D27D4EB4FUL);
        v += 0x9E3779B97F4A7C15UL;
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return v ^ (v >> 31);
    }
}
