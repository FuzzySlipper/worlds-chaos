using System.Diagnostics;
using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>
/// Coastal bathymetry, harbour shelter, and sea-share grid for <c>engine.Ocean.SetCoast</c> (#13322).
/// Gives the Engine's ocean the valley's true shore so storm swells die out in shallows and never flood
/// low dry coastal flats (such as Seed 7 Bridge #2 and the Firing Range), while keeping full open-sea
/// swell offshore, calm water in Winter Porte's harbour, and clean handoffs at river mouths.
/// Pure C# with no Engine dependency; built once per seed and cached on <see cref="ChaosLand"/>.
/// </summary>
internal sealed class ChaosCoast
{
    /// <summary>Grid cell spacing in metres (513 × 513 across the 8.192 km country).</summary>
    internal const float Spacing = 16f;

    /// <summary>Full open-ocean depth in metres passed to <c>OceanCreateRequest</c>.</summary>
    internal const float SeaDepth = 40f;

    /// <summary>Ocean anchor height above <see cref="ChaosLand.SeaLevel"/> so flat 2.0 m cubes never Z-fight the water.</summary>
    internal const double OceanAnchorOffset = 0.06;

    // LandMap seabed bottoms out at ~4 m below SeaLevel; smoothly deepen past FallsFrom to SeaDepth
    // offshore so open-sea storm swells stay full height while coastal shallows remain accurately shallow.
    private const double MapSeaDepth = 4.0;
    private const double FallsFrom = 1.0;

    // Waves may run up only the wet beach edge within RunsUp metres above sea and Beach cells of open sea.
    private const float RunsUp = 3f;
    private const int Beach = 2;

    // River-mouth handoff thresholds matching Crossroads' IslandCoast.
    private const double AllSea = 0.3;
    private const double RiverMouthLevel = 0.1;

    // Minimum positive bed height above the ocean anchor for dry valley ground (WaterKind.None).
    private const double DryFloorAboveOcean = 0.05;

    // Winter Porte harbour wave shelter radii (metres from the quay anchor).
    private const double HarbourShelterInner = 180.0;
    private const double HarbourShelterOuter = 340.0;
    private const double HarbourShelterMax = 0.96;

    private readonly float[] bed;
    private readonly float[] shelter;
    private readonly float[] share;

    private ChaosCoast(double radius, double oceanLevel, int side, float[] bed, float[] shelter, float[] share, double buildMs)
    {
        Radius = radius;
        OceanLevel = oceanLevel;
        Side = side;
        this.bed = bed;
        this.shelter = shelter;
        this.share = share;
        BuildMilliseconds = buildMs;
    }

    internal double Radius { get; }
    internal double OriginX => -Radius;
    internal double OriginZ => -Radius;
    internal double OceanLevel { get; }
    internal int Side { get; }
    internal double BuildMilliseconds { get; }

    /// <summary>Ground height above the ocean anchor (metres), row-major from the north-west corner.</summary>
    internal ReadOnlyMemory<float> Bed => bed;

    /// <summary>Harbour wave shelter from 0 (open sea) to 1 (fully sheltered), row-major from north-west.</summary>
    internal ReadOnlyMemory<float> Shelter => shelter;

    /// <summary>Ocean share of the water surface from 0 (inland/river/lake) to 1 (open sea and wet beach), row-major from north-west.</summary>
    internal ReadOnlyMemory<float> Share => share;

    /// <summary>Builds the coastal bathymetry, shelter, and sea-share grid from <paramref name="land"/>.</summary>
    internal static ChaosCoast Build(ChaosLand land)
    {
        long started = Stopwatch.GetTimestamp();
        double radius = ChaosLandRecipe.Size * 0.5;
        double seaLevel = land.SeaLevel;
        double oceanLevel = seaLevel + OceanAnchorOffset;
        int side = (int)Math.Round(2.0 * radius / Spacing) + 1;
        int count = side * side;

        float[] bed = new float[count];
        float[] shelter = new float[count];
        float[] share = new float[count];
        bool[] inland = new bool[count];
        bool[] isLake = new bool[count];
        float[] mouth = new float[count];

        LandMap map = land.Map;
        WalkedGround ground = land.Ground;
        double porteX = land.WinterPorte.AnchorX;
        double porteZ = land.WinterPorte.AnchorZ;

        Parallel.For(
            0,
            side,
            () => new WalkedSpot[side],
            (j, _, rowSpots) =>
            {
                double z = j * Spacing - radius;
                ground.Fill(new GroundPatch(-radius, z, Spacing, side, 1), rowSpots, slopes: false);
                int rowOffset = j * side;

                for (int i = 0; i < side; i++)
                {
                    double x = i * Spacing - radius;
                    int at = rowOffset + i;
                    ref readonly WalkedSpot spot = ref rowSpots[i];

                    bool isInlandWater = spot.Water is WaterKind.Lake or WaterKind.River;
                    inland[at] = isInlandWater;
                    isLake[at] = spot.Water == WaterKind.Lake;

                    double height = spot.Height;
                    NearRiver? river = height > seaLevel + RunsUp ? null : map.RiverAt(x, z);

                    // A narrow river bed can alias against the coast grid; follow Crossroads' IslandCoast
                    // by using the pre-river beach surface for river/mouth cells while never lowering dry banks,
                    // site pads, or graded roads below their actual walked elevation.
                    double rawBed;
                    if (river is not null)
                    {
                        double noRiver = map.WithoutRivers(x, z).Elevation;
                        rawBed = spot.Water == WaterKind.None ? Math.Max(height, noRiver) : noRiver;
                    }
                    else
                    {
                        rawBed = height;
                    }

                    // Deepen open seabed smoothly past FallsFrom to full SeaDepth so storm swells roll offshore.
                    double under = seaLevel - rawBed;
                    if (under > FallsFrom && spot.Water != WaterKind.Lake)
                    {
                        double t = Math.Min(1.0, (under - FallsFrom) / (MapSeaDepth - FallsFrom));
                        double t2 = t * t;
                        rawBed -= (SeaDepth - MapSeaDepth) * (t2 * t2 * t);
                    }

                    double relBed = rawBed - oceanLevel;
                    if (spot.Water == WaterKind.None && relBed < DryFloorAboveOcean)
                        relBed = DryFloorAboveOcean;
                    bed[at] = (float)relBed;

                    if (river is not NearRiver near)
                    {
                        mouth[at] = 1f;
                    }
                    else
                    {
                        mouth[at] = (float)Math.Max(
                            LandNoise.Ease(0.0, AllSea, -relBed),
                            near.WaterSurface > seaLevel + RiverMouthLevel
                                ? 0.0
                                : LandNoise.Ease(near.HalfWidth, near.HalfWidth + Spacing, near.Distance));
                    }

                    double dxPorte = x - porteX;
                    double dzPorte = z - porteZ;
                    double distPorte = Math.Sqrt(dxPorte * dxPorte + dzPorte * dzPorte);
                    shelter[at] = distPorte < HarbourShelterOuter
                        ? (float)(HarbourShelterMax * (1.0 - LandNoise.Ease(HarbourShelterInner, HarbourShelterOuter, distPorte)))
                        : 0f;
                }

                return rowSpots;
            },
            static _ => { });

        FindSea(side, bed, inland, isLake, share);
        for (int at = 0; at < count; at++)
            share[at] *= mouth[at];

        double elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return new ChaosCoast(radius, oceanLevel, side, bed, shelter, share, elapsedMs);
    }

    internal float BedAt(double x, double z) => Sample(bed, x, z);
    internal float ShelterAt(double x, double z) => Sample(shelter, x, z);
    internal float ShareAt(double x, double z) => Sample(share, x, z);

    private float Sample(float[] grid, double x, double z)
    {
        double gx = Math.Clamp((x + Radius) / Spacing, 0.0, Side - 1);
        double gz = Math.Clamp((z + Radius) / Spacing, 0.0, Side - 1);
        int i = Math.Min((int)gx, Side - 2);
        int j = Math.Min((int)gz, Side - 2);
        int at = j * Side + i;
        float u = (float)(gx - i);
        float v = (float)(gz - j);
        return float.Lerp(float.Lerp(grid[at], grid[at + 1], u), float.Lerp(grid[at + Side], grid[at + Side + 1], u), v);
    }

    /// <summary>Flood-fills open sea inward from all four borders across submerged non-lake cells, then steps <see cref="Beach"/> cells onto wet shoreline.</summary>
    private static void FindSea(int side, float[] bed, bool[] inland, bool[] isLake, float[] share)
    {
        int[] reached = new int[share.Length];
        int count = 0;

        for (int k = 0; k < side; k++)
        {
            ReachDeep(k);
            ReachDeep((side - 1) * side + k);
            ReachDeep(k * side);
            ReachDeep(k * side + side - 1);
        }

        int begins = 0;
        while (begins < count)
        {
            int at = reached[begins++];
            int i = at % side;
            int j = at / side;
            if (i > 0) ReachDeep(at - 1);
            if (i < side - 1) ReachDeep(at + 1);
            if (j > 0) ReachDeep(at - side);
            if (j < side - 1) ReachDeep(at + side);
        }

        begins = 0;
        for (int step = 0; step < Beach; step++)
        {
            for (int end = count; begins < end; begins++)
            {
                int at = reached[begins];
                int i = at % side;
                int j = at / side;
                if (i > 0) ReachBeach(at - 1);
                if (i < side - 1) ReachBeach(at + 1);
                if (j > 0) ReachBeach(at - side);
                if (j < side - 1) ReachBeach(at + side);
            }
        }

        void ReachDeep(int at)
        {
            if (share[at] > 0f || bed[at] >= 0f || isLake[at]) return;
            share[at] = 1f;
            reached[count++] = at;
        }

        void ReachBeach(int at)
        {
            if (share[at] > 0f || bed[at] < 0f || bed[at] >= RunsUp || inland[at]) return;
            share[at] = 1f;
            reached[count++] = at;
        }
    }
}
