using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>Gullies of uneven stones, by which one gets through rock whose steps are too high. All lengths are whole cubes.</summary>
internal sealed record WaySettings
{
    /// <summary>How far one gully is from the next, how far it strays from a straight line, and over what length.</summary>
    internal double Apart { get; init; } = 150;
    internal double Stray { get; init; } = 44;
    internal double Over { get; init; } = 380;

    /// <summary>Half the width of the floor, how far a stone at its side reaches in or out, and how steeply the floor goes down to the sides where it stands out.</summary>
    internal double Half { get; init; } = 12;
    internal double HalfStray { get; init; } = 3;
    internal double Scree { get; init; } = .9;

    /// <summary>The greatest side of a stone, and the least it is cut to where the ground is steep.</summary>
    internal int Most { get; init; } = 15;
    internal int Least { get; init; } = 2;

    /// <summary>How much the ground may rise from one side of a stone to the other before it is cut: a body has to get from one to the next.</summary>
    internal double Rise { get; init; } = 2.4;

    /// <summary>Half the width of the path in the middle where that holds. Beside it stones may rise so much more, and a share of them stays large
    /// however steep it is, up to a greatest side.</summary>
    internal double Path { get; init; } = 7;
    internal double RiseAside { get; init; } = 5;
    internal double Bold { get; init; } = .6;
    internal int BoldMost { get; init; } = 14;

    /// <summary>How far a stone lies higher or lower than the ground under it.</summary>
    internal double Uneven { get; init; } = .8;

    /// <summary>Rubble: how large its pieces are, and the share of the ground they cover on the way, along its sides and at its foot.</summary>
    internal int Rubble { get; init; } = 4;
    internal double RubbleOn { get; init; } = .05;
    internal double RubbleAside { get; init; } = .3;
    internal double RubbleBelow { get; init; } = .55;

    /// <summary>How the two families of gullies lie, in radians.</summary>
    internal double Turned { get; init; } = .45;
}

/// <summary>One stone of a gully: how far it lies beyond the floor (below 0 on it), how high the ground is in its middle, and its own top there.</summary>
internal readonly record struct WayStone(Slab Slab, double Beyond, double Level, double Tread);

/// <summary>One square of a gully: how high the ground is in it and around it, in cubes, taken every few cubes, and the stones found in it so far.</summary>
internal sealed class WayGround
{
    /// <summary>The side of a square, how far apart its heights are taken, and how many lie before its edge.</summary>
    internal const int Tile = 64, Every = 8, Before = 2, Side = Tile / Every + 1 + 2 * Before;

    internal readonly double[] Heights = new double[Side * Side];
    internal int West, North;

    internal static int TileOf(int cube) => cube >> 6;

    private readonly ushort[] stoneAt = new ushort[Tile * Tile];
    private readonly List<WayStone> stones = [];

    /// <summary>Begins another square. Its heights are for the caller to fill in.</summary>
    internal void Begin(int west, int north)
    {
        (West, North) = (west, north);
        Array.Clear(stoneAt);
        stones.Clear();
    }

    /// <summary>The stone that cube (x, z) of this square belongs to. Each is worked out once.</summary>
    internal WayStone StoneAt(ulong seed, int x, int z, WaySettings ways)
    {
        int known = stoneAt[(z - North) * Tile + x - West];
        if (known > 0) return stones[known - 1];
        WayStone stone = RockWays.Find(seed, x, z, this, ways);
        stones.Add(stone);
        for (int row = stone.Slab.North; row < stone.Slab.North + stone.Slab.Depth; row++)
            stoneAt.AsSpan((row - North) * Tile + stone.Slab.West - West, stone.Slab.Width).Fill((ushort)stones.Count);
        return stone;
    }

    internal double At(double x, double z)
    {
        double u = Math.Clamp((x - West) / Every + Before, 0, Side - 1.001), v = Math.Clamp((z - North) / Every + Before, 0, Side - 1.001);
        int i = (int)u, k = (int)v, at = k * Side + i;
        double north = Heights[at] + (Heights[at + 1] - Heights[at]) * (u - i), south = Heights[at + Side] + (Heights[at + Side + 1] - Heights[at + Side]) * (u - i);
        return north + (south - north) * (v - k);
    }

    /// <summary>How far the ground lies below the middle of what is around it: more than 0 at the foot of a slope.</summary>
    internal double Hollow(double x, double z) => (At(x - 14, z) + At(x + 14, z) + At(x, z - 14) + At(x, z + 14)) / 4 - At(x, z);
}

/// <summary>
/// Two families of gullies that wander and cross. In them the rock lies about as high as the ground it was cut from, in stones of
/// uneven size: wide and shallow across the slope where it is steep, large where it isn't. Seed and place in, height out, like
/// <see cref="RockSlabs"/>.
/// </summary>
internal static class RockWays
{
    /// <summary>How far (x, z) is from the middle of the nearest gully, in cubes.</summary>
    internal static double From(ulong seed, double x, double z, WaySettings ways)
    {
        (double sin, double cos) = Math.SinCos(ways.Turned);
        double u = x * cos + z * sin, v = z * cos - x * sin;
        return Math.Min(Along(seed ^ 0x3A11UL, u, x, z, ways), Along(seed ^ 0x3B22UL, v, x, z, ways));
    }

    /// <summary>Whether a gully may have any say at (x, z), where a block's top is <paramref name="top"/> and the ground <paramref name="ground"/> cubes high.</summary>
    internal static bool Reaches(ulong seed, int x, int z, double top, double ground, WaySettings ways)
    {
        double beyond = From(seed, x, z, ways) - ways.Half - ways.HalfStray - ways.Most;
        return beyond <= 0 || top < ground - beyond * ways.Scree + ways.Most;
    }

    /// <summary>The stone that cube (x, z) belongs to, if a gully runs there.</summary>
    internal static WayStone Find(ulong seed, int x, int z, WayGround ground, WaySettings ways)
    {
        int west = ground.West, north = ground.North, width = WayGround.Tile, depth = WayGround.Tile;
        ulong id = RockSlabs.Hash(seed ^ 0x57EBUL, west, north);
        while (true)
        {
            id = RockSlabs.Hash(id, west, north);
            double middleX = west + width * .5, middleZ = north + depth * .5;
            double riseX = Math.Abs(ground.At(west + width, middleZ) - ground.At(west, middleZ)), riseZ = Math.Abs(ground.At(middleX, north + depth) - ground.At(middleX, north));
            int most = Math.Max(width, depth);
            bool onPath = most > ways.Most || From(seed, middleX, middleZ, ways) < ways.Path + most * .25;
            if (most <= ways.Most && riseX + riseZ <= (onPath ? ways.Rise : ways.RiseAside) * (.6 + .8 * RockSlabs.Share(id, 1))) break;
            if (!onPath && most <= ways.BoldMost && Math.Min(width, depth) * 2 >= most && RockSlabs.Share(id, 2) < ways.Bold) break;
            bool across = width >= 2 * ways.Least, along = depth >= 2 * ways.Least;
            if (!across && !along) break;
            // Cut where it rises, so that a tread lies across the slope. What gets too long for its depth breaks as well.
            double wantX = riseX + (width > ways.Most ? 99 + width : width > 5 * depth ? 50 : 0), wantZ = riseZ + (depth > ways.Most ? 99 + depth : depth > 5 * width ? 50 : 0);
            bool cutWidth = across && (!along || wantX * (.7 + .6 * RockSlabs.Share(id, 3)) > wantZ);
            int side = cutWidth ? width : depth;
            int cut = Math.Clamp((int)Math.Round(side * (.26 + .48 * RockSlabs.Share(id, 4))), ways.Least, side - ways.Least);
            if (cutWidth)
            {
                if (x < west + cut) width = cut;
                else { west += cut; width -= cut; }
            }
            else if (z < north + cut) depth = cut;
            else { north += cut; depth -= cut; }
        }
        Slab slab = new(west, north, width, depth, id);
        double beyond = From(seed, slab.MiddleX, slab.MiddleZ, ways) - ways.Half - ways.HalfStray * (2 * RockSlabs.Share(id, 30) - 1);
        double level = ground.At(slab.MiddleX, slab.MiddleZ);
        return new(slab, beyond, level, Math.Round(level - Math.Max(0, beyond) * ways.Scree + ways.Uneven * (2 * RockSlabs.Share(id, 31) - 1)));
    }

    /// <summary>What a block's top at (x, z) comes to beside or in a gully, where <paramref name="stone"/> lies.</summary>
    internal static double Top(ulong seed, int x, int z, double top, in WayStone stone, WayGround ground, WaySettings ways)
    {
        // Whole stones only, or a side that runs slantwise would be all ribs.
        (Slab slab, double beyond, double level, double tread) = stone;
        // Its sides are the upright faces of the blocks it was cut through.
        if (beyond > 0 && top >= level - beyond * ways.Scree) return top;
        // Small stones have no corners to lose, or they would be crumbs.
        if (Math.Min(slab.Width, slab.Depth) >= 4) tread -= Math.Min(2, RockSlabs.Missing(slab, x, z, Stones));
        tread += RubbleAt(seed, x, z, beyond, top - level, ground, ways);
        return beyond > 0 ? Math.Max(top, tread) : tread;
    }

    private static readonly SlabSettings Stones = new() { Open = .3, CrackDepth = 1, Broken = .5, BrokenMost = 3 };

    /// <summary>How high loose pieces lie at (x, z): some on the way, more under its walls, most where it comes out at the foot of a slope.</summary>
    private static int RubbleAt(ulong seed, int x, int z, double beyond, double wall, WayGround ground, WaySettings ways)
    {
        // Pieces of uneven size: each square of the grid has one, somewhere in it, or none.
        int row = Floor(z, ways.Rubble), shift = (int)(RockSlabs.Hash(seed ^ 0x3D44UL, row, 0) % (ulong)ways.Rubble), column = Floor(x + shift, ways.Rubble);
        ulong id = RockSlabs.Hash(seed ^ 0x3E55UL, column, row);
        if (RockSlabs.Share(id, 1) >= Math.Max(ways.RubbleAside, ways.RubbleBelow)) return 0;
        double share = ways.RubbleOn;
        if (beyond > -4 && wall > 5) share = ways.RubbleAside;
        double hollow = ground.Hollow(x, z);
        if (hollow > .5) share = Math.Max(share, ways.RubbleBelow * Math.Min(1, hollow / 2.5));
        if (RockSlabs.Share(id, 1) >= share) return 0;
        int inX = x + shift - column * ways.Rubble, inZ = z - row * ways.Rubble;
        int wide = 2 + (int)(RockSlabs.Share(id, 2) * (ways.Rubble - 1.001)), deep = 2 + (int)(RockSlabs.Share(id, 3) * (ways.Rubble - 1.001));
        int fromX = (int)(RockSlabs.Share(id, 4) * (ways.Rubble - wide + .99)), fromZ = (int)(RockSlabs.Share(id, 5) * (ways.Rubble - deep + .99));
        if (inX < fromX || inX >= fromX + wide || inZ < fromZ || inZ >= fromZ + deep) return 0;
        return RockSlabs.Share(id, 6) < .6 ? 1 : 2;
    }

    private static int Floor(int value, int by) => value >= 0 ? value / by : (value - by + 1) / by;

    private static double Along(ulong seed, double across, double x, double z, WaySettings ways)
    {
        double at = across + ways.Stray * 2 * LandNoise.Fbm(seed, x / ways.Over, z / ways.Over, octaves: 2, persistence: .4);
        return Math.Abs(at - Math.Round(at / ways.Apart) * ways.Apart);
    }
}
