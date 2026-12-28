using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>
/// Shipped ground micro-relief recipe built purely on <see cref="WalkedSettings"/> and <see cref="ReliefLayer"/>:
/// plainly visible 1–2 m slope ledges, crouch-deep (~1.8 m) walkable hollows, and ridged rocky outcrops on
/// sloped hills while flat plains, roads, bridges, and town pads stay calm and level.
/// Every layer is deterministic, thread-safe, allocation-free, and zero on flat plains.
/// </summary>
internal static class ChaosGroundDetail
{
    private const double HummockWave = 28.0, HummockAmp = 1.35;
    private const double LumpWave = 9.0, LumpAmp = 0.40;
    private const double LedgePeriod = 2.8, LedgeStrength = 0.88, LedgeWarpAmp = 2.8;
    private const double LedgeSlopeFrom = 0.06, LedgeSlopeFull = 0.17;
    private const double HollowCell = 30.0, HollowDepth = 2.1, HollowChance = 0.58;
    private const double HollowMinRadius = 7.5, HollowMaxRadius = 12.0;
    private const double HollowSlopeFrom = 0.04, HollowSlopeFull = 0.10;
    private const double OutcropWave = 22.0, OutcropHeight = 1.2;
    private const double OutcropSlopeFrom = 0.13, OutcropSlopeFull = 0.32;

    private const ulong HummockSalt = 0xA24BAED4963EE407UL;
    private const ulong LumpSalt = 0x9FB21C651E98DF25UL;
    private const ulong LedgeSalt = 0xD1B54A32D192ED03UL;
    private const ulong LedgePatchSalt = 0x7A4D9B2E5C81F361UL;
    private const ulong HollowSalt = 0x94D049BB133111EBUL;
    private const ulong OutcropSalt = 0xBF58476D1CE4E5B9UL;

    internal static readonly WalkedSettings Settings = BuildSettings();

    private static WalkedSettings BuildSettings()
    {
        const double riserStart = 0.68;
        const double benchSlope = 0.14;
        // Exact analytical mean of (stair(u) - u) over [0, 1] so ledges stay zero-mean around the base hillside.
        const double stairMean = 0.5 * benchSlope * riserStart * riserStart
            + (1.0 - riserStart) * (benchSlope * riserStart + 0.5 * (1.0 - benchSlope * riserStart))
            - 0.5;

        double ledgeHeight = LedgePeriod * LedgeStrength;

        return new WalkedSettings
        {
            Layers =
            [
                new(HummockWave, HummockAmp) { Salt = HummockSalt },
                new(LumpWave, LumpAmp) { Salt = LumpSalt },
                new(64.0, ledgeHeight)
                {
                    Salt = LedgeSalt,
                    ReadsSlope = true,
                    Weight = at =>
                    {
                        if (at.Ground.InLake) return 0;
                        double waterSurface = Math.Max(ChaosLandRecipe.Heights.WaterLevel, Math.Max(at.Ground.LakeSurface, at.Ground.RiverSurface));
                        double waterFade = LandNoise.Ease(1.5, 6.0, at.Ground.Elevation - waterSurface);
                        if (waterFade <= 0) return 0;
                        double slopeW = LandNoise.Ease(LedgeSlopeFrom, LedgeSlopeFull, at.Slope);
                        return slopeW * waterFade;
                    },
                    Shape = (seed, at) =>
                    {
                        double warp = LandNoise.Fbm(seed, at.X / 64.0, at.Z / 64.0, octaves: 2, persistence: 0.5);
                        double patchN = LandNoise.Fbm(seed ^ LedgePatchSalt, at.X / 54.0, at.Z / 54.0, octaves: 2, persistence: 0.5);
                        // Pinch ledges out into walkable turf ramps between rocky outcrops so uphill travel stays open.
                        double patch = 0.22 + 0.78 * LandNoise.Ease(-0.18, 0.42, patchN);
                        double bed = at.Ground.Elevation + LedgeWarpAmp * warp;
                        double phase = bed / LedgePeriod;
                        double u = phase - Math.Floor(phase);
                        double stair = u < riserStart
                            ? benchSlope * u
                            : benchSlope * riserStart + (1.0 - benchSlope * riserStart) * LandNoise.Ease(riserStart, 1.0, u);
                        return (stair - u - stairMean) * patch;
                    },
                },
                new(HollowCell, HollowDepth)
                {
                    Salt = HollowSalt,
                    ReadsSlope = true,
                    Weight = at =>
                    {
                        if (at.Ground.InLake) return 0;
                        double waterSurface = Math.Max(ChaosLandRecipe.Heights.WaterLevel, Math.Max(at.Ground.LakeSurface, at.Ground.RiverSurface));
                        double waterFade = LandNoise.Ease(2.5, 7.5, at.Ground.Elevation - waterSurface);
                        if (waterFade <= 0) return 0;
                        double slopeW = LandNoise.Ease(HollowSlopeFrom, HollowSlopeFull, at.Slope);
                        if (slopeW <= 0) return 0;
                        // Fade hollows off on very sheer cliffs so rock ledges dominate there.
                        double cliffFade = 1.0 - LandNoise.Ease(0.45, 0.72, at.Slope);
                        return slopeW * cliffFade * waterFade;
                    },
                    Shape = (seed, at) => SampleHollowBowl(seed, at.X, at.Z, HollowCell, HollowChance, HollowMinRadius, HollowMaxRadius),
                },
                new(OutcropWave, OutcropHeight)
                {
                    Salt = OutcropSalt,
                    ReadsSlope = true,
                    Weight = at =>
                    {
                        if (at.Ground.InLake) return 0;
                        return LandNoise.Ease(OutcropSlopeFrom, OutcropSlopeFull, at.Slope);
                    },
                    Shape = (seed, at) =>
                    {
                        double n = LandNoise.Fbm(seed, at.X / OutcropWave, at.Z / OutcropWave, octaves: 2, persistence: 0.5);
                        // Ridged shoulder/crag shape centred near zero.
                        return 0.45 - 1.65 * Math.Abs(n);
                    },
                },
            ],
        };
    }

    private static double SampleHollowBowl(ulong seed, double x, double z, double cell, double chance, double minRadius, double maxRadius)
    {
        int gx = (int)Math.Floor(x / cell);
        int gz = (int)Math.Floor(z / cell);
        double deepest = 0.0;

        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int cx = gx + dx;
            int cz = gz + dz;
            ulong h0 = HashCell(seed, cx, cz);
            if (UnitDouble(h0) > chance) continue;

            ulong h1 = SplitMix(h0 ^ 0x9E3779B97F4A7C15UL);
            ulong h2 = SplitMix(h1 ^ 0xBF58476D1CE4E5B9UL);
            ulong h3 = SplitMix(h2 ^ 0x94D049BB133111EBUL);

            double ox = (cx + 0.18 + 0.64 * UnitDouble(h1)) * cell;
            double oz = (cz + 0.18 + 0.64 * UnitDouble(h1 >> 32 | (h1 << 32))) * cell;

            double rx = minRadius + (maxRadius - minRadius) * UnitDouble(h2);
            double aspect = 0.65 + 0.55 * UnitDouble(h2 >> 32 | (h2 << 32));
            double rz = rx * aspect;
            double angle = UnitDouble(h3) * Math.PI;
            double depthScale = 0.78 + 0.22 * UnitDouble(h3 >> 32 | (h3 << 32));

            double ddx = x - ox;
            double ddz = z - oz;
            double maxR = Math.Max(rx, rz);
            if (ddx * ddx + ddz * ddz >= maxR * maxR) continue;

            double c = Math.Cos(angle), s = Math.Sin(angle);
            double lx = (ddx * c + ddz * s) / rx;
            double lz = (-ddx * s + ddz * c) / rz;
            double r = Math.Sqrt(lx * lx + lz * lz);
            if (r >= 1.0) continue;

            // Flat-bottomed walkable bowl (inner 22% is a level crouch/stand floor, smooth ~20-32 deg walls).
            double bowl = (1.0 - LandNoise.Ease(0.22, 1.0, r)) * depthScale;
            if (bowl > deepest) deepest = bowl;
        }

        return -deepest;
    }

    private static ulong HashCell(ulong seed, int x, int z)
    {
        ulong k = seed ^ (unchecked((ulong)(uint)x) * 0x9E3779B185EBCA87UL) ^ (unchecked((ulong)(uint)z) * 0xC2B2AE3D27D4EB4FUL);
        return SplitMix(k);
    }

    private static ulong SplitMix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static double UnitDouble(ulong h) => (h >> 11) * (1.0 / (1UL << 53));
}
