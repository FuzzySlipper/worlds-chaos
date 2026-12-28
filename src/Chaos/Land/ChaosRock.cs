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

    /// <summary>B once more with cubes half as wide (3 cm), to see whether that is worth anything.</summary>
    FinerPieces,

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
    internal static ChaosRockWay Next
    {
        get => Here.Value ?? next;
        set => next = value;
    }

    /// <summary>The same for one test alone, because tests run side by side.</summary>
    internal static AsyncLocal<ChaosRockWay?> Here { get; } = new();
    private static ChaosRockWay next;

    /// <summary>How far a block may lie below the ground it was cut from, in metres. A piece of land reaches so much deeper, or its side would show a hole.</summary>
    internal double Reach => way == ChaosRockWay.Today ? 0 : 8;

    private static readonly SlabSettings Settings = new();
    private static readonly WaySettings Ways = new();

    /// <summary>Whether gullies lead through the rock. Off only to compare.</summary>
    internal static bool HasWays { get; set; } = true;

    private readonly ulong slabSeed = seed ^ 0x5AB5_0F40_C713_021DUL;

    internal ulong BreakSeed => slabSeed;
    internal bool IsShaped => way != ChaosRockWay.Today;
    internal bool BreaksCubes => way is ChaosRockWay.Cubes or ChaosRockWay.Both or ChaosRockWay.CubesRelief;
    internal bool HasRelief => way is ChaosRockWay.Relief or ChaosRockWay.CubesRelief;
    internal bool HasPieces => way is ChaosRockWay.Pieces or ChaosRockWay.FinerPieces or ChaosRockWay.Both;
    internal int PieceCubes => way == ChaosRockWay.FinerPieces ? 4 : 2;

    /// <summary>A block with what the ground is like in its middle.</summary>
    private struct Known
    {
        internal ChaosRock? Owner;
        internal Slab Slab;
        internal double Top;
        internal bool Bare;
        internal RockKind Kind;
        internal double Foot;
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

        double cubes = known.Top - (fine ? RockSlabs.Missing(known.Slab, cx, cz, Settings) : 0);
        if (HasWays) cubes = RockWays.Top(slabSeed, (int)Math.Floor(x / Cube), (int)Math.Floor(z / Cube), cubes, spot.Height / Cube, Ways);
        double top = cubes * Cube;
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
        return ref Know(slab);
    }

    private ref Known Know(Slab slab)
    {
        ref Known known = ref kept![(int)(slab.Id % Kept)];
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
            Foot = double.NaN,
        };
        return ref known;
    }

    /// <summary>The lowest of the blocks around this one: what its walls stand on.</summary>
    private double FootOf(Slab slab)
    {
        double foot = Know(slab).Foot;
        if (!double.IsNaN(foot)) return foot;
        foot = Know(slab).Top;
        foot = Math.Min(foot, Know(RockSlabs.Find(slabSeed, slab.West - 1, slab.North + slab.Depth / 2, Settings)).Top);
        foot = Math.Min(foot, Know(RockSlabs.Find(slabSeed, slab.West + slab.Width, slab.North + slab.Depth / 2, Settings)).Top);
        foot = Math.Min(foot, Know(RockSlabs.Find(slabSeed, slab.West + slab.Width / 2, slab.North - 1, Settings)).Top);
        foot = Math.Min(foot, Know(RockSlabs.Find(slabSeed, slab.West + slab.Width / 2, slab.North + slab.Depth, Settings)).Top);
        Know(slab).Foot = foot;
        return foot;
    }

    /// <summary>Works out one 4 m piece cube by cube, with its border. <paramref name="spots"/> are taken every second cube, from two before the border on.</summary>
    internal void Shape(int colX, int colZ, ReadOnlySpan<WalkedSpot> spots, int spotSide, double seaLevel, ChaosRockPatch into)
    {
        const int side = ChaosRockPatch.Side, pad = ChaosRockPatch.Pad;
        into.West = colX * ChaosRockPatch.Edge;
        into.North = colZ * ChaosRockPatch.Edge;
        into.HasRock = false;
        for (int z = 0; z < side; z++)
        for (int x = 0; x < side; x++)
        {
            int i = z * side + x, at = z / 2 * spotSide + x / 2;
            WalkedSpot spot = spots[at];
            double alongX = (x & 1) * .5, alongZ = (z & 1) * .5;
            double north = spot.Height + (spots[at + 1].Height - spot.Height) * alongX;
            double south = spots[at + spotSide].Height + (spots[at + spotSide + 1].Height - spots[at + spotSide].Height) * alongX;
            spot = spot with { Height = north + (south - north) * alongZ };
            double slope = double.IsNaN(spot.Slope) ? 0 : spot.Slope;
            double water = spot.Water != WaterKind.None ? spot.WaterSurface : Math.Max(seaLevel, Math.Max(spot.Land.RiverSurface, spot.Land.LakeSurface));
            int cx = into.West - pad + x, cz = into.North - pad + z;
            bool isRock = TryShape(spot, (cx + .5) * Cube, (cz + .5) * Cube, slope, water, true, out double height, out RockKind kind);
            into.Tops[i] = ChaosVoxelPitch.ToVoxelY(height, ChaosVoxelPitch.Medium) - 1;
            into.Rocks[i] = isRock ? ChaosLand.BedrockFor(kind) : ChaosTerrainMaterial.Air;
            into.Open[i] = spot.RoadShare <= 0 && spot.PlaceShare <= 0 && spot.Water == WaterKind.None;
            into.Foots[i] = into.Tops[i];
            into.AtEdge[i] = false;
            if (!isRock) continue;
            into.HasRock = true;
            Slab slab = Find(ref cx, ref cz).Slab;
            into.Foots[i] = (int)Math.Min(FootOf(slab), into.Tops[i]);
            into.AtEdge[i] = Math.Min(cx - slab.West, slab.West + slab.Width - 1 - cx) < 7 && Math.Min(cz - slab.North, slab.North + slab.Depth - 1 - cz) < 7;
        }
    }

    private RockKind KindAt(double x, double z) =>
        Rock.Kind(Rock.Hardness(seed, x, z, ChaosLandRecipe.RockRules), Rock.Solubility(seed, x, z, ChaosLandRecipe.RockRules), ChaosLandRecipe.RockRules);
}
