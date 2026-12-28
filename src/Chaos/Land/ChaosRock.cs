using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>How bare rock is made: a trial for Patch (rusty-worlds #13021).</summary>
internal enum ChaosRockWay : byte
{
    /// <summary>As it was: the ground's height, rounded to a cube.</summary>
    Today,

    /// <summary>Slabs with calm faces.</summary>
    Slabs,

    /// <summary>A: broken places in the ground's own cubes.</summary>
    Cubes,

    /// <summary>B: broken places as fine pieces set onto the slabs.</summary>
    Pieces,

    /// <summary>C: broken places in the Engine's relief of half cubes.</summary>
    Relief,

    /// <summary>A with B on top, and A with C on top.</summary>
    Both,
    CubesRelief,
}

/// <summary>Gives the bare rock of one country the shape of <see cref="RockSlabs"/>. Everything that asks for a column gets the same.</summary>
internal sealed class ChaosRock(ChaosRockWay way, ulong seed, WalkedGround walked)
{
    private const double Cube = ChaosVoxelPitch.Medium;
    private const double SoilOnRock = .4;

    /// <summary>What the next country is made with. Only the trial's command sets it.</summary>
    internal static ChaosRockWay Next { get; set; }

    /// <summary>How far a block may lie below the ground it was cut from, in metres. A piece of land reaches so much deeper, or its side would show a hole.</summary>
    internal double Reach => way == ChaosRockWay.Today ? 0 : 8;

    private static readonly SlabSettings Settings = new();

    private readonly ulong slabSeed = seed ^ 0x5AB5_0F40_C713_021DUL;

    /// <summary>A block with what the ground is like in its middle.</summary>
    private struct Known
    {
        internal ChaosRock? Owner;
        internal Slab Slab;
        internal double Top;
        internal bool Bare;
        internal RockKind Kind;
    }

    // The blocks met last on this thread. A piece of land meets some tens of them, each for many columns.
    private const int Kept = 256;
    [ThreadStatic] private static Known[]? kept;
    [ThreadStatic] private static int last;

    internal static bool IsBare(in Ground land, double slope) => land.Rock >= .55 || slope >= .65;

    /// <summary>Whether any of the places may be rock or lie beside some.</summary>
    internal static bool IsNear(ReadOnlySpan<WalkedSpot> spots)
    {
        foreach (ref readonly WalkedSpot spot in spots)
            if (!IsSoil(spot.Land, spot.Slope)) return true;
        return false;
    }

    // Soil only needs asking near rock: a block may stand out of it.
    private static bool IsSoil(in Ground land, double slope) => land.Rock < .42 && slope < .5;

    /// <summary>Whether the column is rock and of which kind, and how high it is, rock or soil. Cubes too coarse for a crack are given the whole block.</summary>
    internal bool TryShape(in WalkedSpot spot, double x, double z, double slope, double waterY, bool fine, out double height, out RockKind kind)
    {
        height = spot.Height;
        kind = default;
        if (way == ChaosRockWay.Today) return false;
        if (IsSoil(spot.Land, slope)) return false;
        if (spot.RoadShare > 0 || spot.PlaceShare > 0 || spot.Water != WaterKind.None || spot.Height < waterY + .75) return false;

        int cx = (int)Math.Floor(x / Cube), cz = (int)Math.Floor(z / Cube);
        ref readonly Known known = ref Find(ref cx, ref cz);
        bool bare = IsBare(spot.Land, slope);
        if (!bare && !known.Bare) return false;

        double top = (known.Top - (fine ? RockSlabs.Missing(known.Slab, cx, cz, Settings) : 0)) * Cube;
        top = Math.Max(top, waterY + .5);
        if (!bare && top <= spot.Height + Cube * .5)
        {
            // Soil that lies higher than its block covers it, and breaks off with it.
            height = Math.Min(height, top + SoilOnRock);
            return false;
        }
        height = top;
        kind = known.Kind;
        return true;
    }

    private ref readonly Known Find(ref int cx, ref int cz)
    {
        Known[] all = kept ??= new Known[Kept];
        (cx, cz) = RockSlabs.Bend(slabSeed, cx, cz, Settings);
        ref Known same = ref all[last];
        if (ReferenceEquals(same.Owner, this) && same.Slab.Has(cx, cz)) return ref same;

        Slab slab = RockSlabs.Find(slabSeed, cx, cz, Settings);
        last = (int)(slab.Id % Kept);
        ref Known known = ref all[last];
        if (ReferenceEquals(known.Owner, this) && known.Slab == slab) return ref known;

        double x = slab.MiddleX * Cube, z = slab.MiddleZ * Cube;
        WalkedSpot middle = walked.At(x, z);
        known = new()
        {
            Owner = this,
            Slab = slab,
            Top = RockSlabs.Top(slabSeed, slab, middle.Height / Cube, middle.Slope, Settings),
            Bare = IsBare(middle.Land, middle.Slope),
            Kind = KindAt(x, z),
        };
        return ref known;
    }

    private RockKind KindAt(double x, double z) =>
        Rock.Kind(Rock.Hardness(seed, x, z, ChaosLandRecipe.RockRules), Rock.Solubility(seed, x, z, ChaosLandRecipe.RockRules), ChaosLandRecipe.RockRules);
}
