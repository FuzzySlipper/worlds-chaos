using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>What shape bare rock has: a trial for Patch (rusty-worlds #13021).</summary>
internal enum ChaosRockShape : byte
{
    /// <summary>As it was: the ground's height, rounded to a cube.</summary>
    Today,

    /// <summary>Slabs, the same in every rock.</summary>
    Slabs,

    /// <summary>Slabs that differ by kind of rock.</summary>
    Kinds,
}

/// <summary>Gives the bare rock of one country the shape of <see cref="RockSlabs"/>. Everything that asks for a column gets the same.</summary>
internal sealed class ChaosRock(ChaosRockShape shape, ulong seed, WalkedGround walked)
{
    private const double Cube = ChaosVoxelPitch.Medium;
    private const double SoilOnRock = .4;

    /// <summary>What the next country is made with. Only the trial's command sets it.</summary>
    internal static ChaosRockShape Next { get; set; }

    /// <summary>How far a block may lie below the ground it was cut from, in metres. A piece of land reaches so much deeper, or its side would show a hole.</summary>
    internal double Reach => shape == ChaosRockShape.Today ? 0 : 5;

    private static readonly SlabSettings Any = new();
    private static readonly SlabSettings Shale = new() { Least = 8, Most = 20, Massive = .45, MassiveMost = 44, Bed = 3, Bench = 26, BedStray = .4, Lost = .6, LostMost = 3, Open = .3, CrackDepth = 2, Broken = .5, BrokenMost = 4 };
    private static readonly SlabSettings Sandstone = new() { Least = 10, Most = 22, Massive = .55, MassiveMost = 52, Bed = 6, Bench = 46, BenchShare = .9, BedStray = .5, Lost = .25, LostMost = 3, Open = .4, CrackDepth = 3, Broken = .3, BrokenMost = 3 };
    private static readonly SlabSettings Limestone = new() { Least = 6, Most = 13, Massive = .3, MassiveMost = 26, Bed = 4, BedStray = .5, Lost = .35, LostMost = 3, Open = .8, CrackDepth = 4, Broken = .4, BrokenMost = 2 };
    private static readonly SlabSettings Granite = new() { Least = 14, Most = 34, Massive = .6, MassiveMost = 64, Whole = .5, Bed = 5, Bench = 56, BenchShare = .55, BedStray = .8, Lost = .2, LostMost = 2, Open = .5, CrackDepth = 3, Broken = 0, Round = 6 };

    private readonly ulong slabSeed = seed ^ 0x5AB5_0F40_C713_021DUL;

    /// <summary>A block with what the ground is like in its middle.</summary>
    private struct Known
    {
        internal ChaosRock? Owner;
        internal Slab Slab;
        internal double Top;
        internal bool Bare;
        internal RockKind Kind;
        internal SlabSettings Settings;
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
        if (shape == ChaosRockShape.Today) return false;
        if (IsSoil(spot.Land, slope)) return false;
        if (spot.RoadShare > 0 || spot.PlaceShare > 0 || spot.Water != WaterKind.None || spot.Height < waterY + .75) return false;

        int cx = (int)Math.Floor(x / Cube), cz = (int)Math.Floor(z / Cube);
        ref readonly Known known = ref Find(ref cx, ref cz);
        bool bare = IsBare(spot.Land, slope);
        if (!bare && !known.Bare) return false;

        double top = (known.Top - (fine ? RockSlabs.Missing(known.Slab, cx, cz, known.Settings) : 0)) * Cube;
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
        (cx, cz) = RockSlabs.Bend(slabSeed, cx, cz, Any);
        ref Known same = ref all[last];
        if (ReferenceEquals(same.Owner, this) && same.Slab.Has(cx, cz)) return ref same;

        const int tile = RockSlabs.Tile;
        double tileX = (RockSlabs.TileOf(cx) + .5) * tile * Cube, tileZ = (RockSlabs.TileOf(cz) + .5) * tile * Cube;
        SlabSettings settings = shape == ChaosRockShape.Slabs ? Any : For(KindAt(tileX, tileZ));
        Slab slab = RockSlabs.Find(slabSeed, cx, cz, settings);
        last = (int)(slab.Id % Kept);
        ref Known known = ref all[last];
        if (ReferenceEquals(known.Owner, this) && known.Slab == slab) return ref known;

        double x = slab.MiddleX * Cube, z = slab.MiddleZ * Cube;
        WalkedSpot middle = walked.At(x, z);
        known = new()
        {
            Owner = this,
            Slab = slab,
            Top = RockSlabs.Top(slabSeed, slab, middle.Height / Cube, middle.Slope, settings),
            Bare = IsBare(middle.Land, middle.Slope),
            Kind = KindAt(x, z),
            Settings = settings,
        };
        return ref known;
    }

    private RockKind KindAt(double x, double z) =>
        Rock.Kind(Rock.Hardness(seed, x, z, ChaosLandRecipe.RockRules), Rock.Solubility(seed, x, z, ChaosLandRecipe.RockRules), ChaosLandRecipe.RockRules);

    private static SlabSettings For(RockKind kind) => kind switch
    {
        RockKind.Shale => Shale,
        RockKind.Sandstone => Sandstone,
        RockKind.Limestone => Limestone,
        _ => Granite,
    };
}
