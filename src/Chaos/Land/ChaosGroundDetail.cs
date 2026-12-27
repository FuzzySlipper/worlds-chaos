using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>Ground micro-relief trial presets built purely on <see cref="WalkedSettings"/> and <see cref="ReliefLayer"/>.</summary>
internal enum ChaosGroundDetail : byte
{
    /// <summary>Current shipped WalkedGround settings on main (two Uneven-weighted fBm layers).</summary>
    Base,

    /// <summary>Plainly visible 1–2 m slope ledges, crouch-deep (~1.8 m) hollows, and rocky risers while flat land stays calm.</summary>
    Clear,

    /// <summary>Bolder 1.8–3.2 m stepped ledges, deeper (~2.7 m) hollows, and sharper crags on steep slopes while keeping roads and most hills walkable.</summary>
    Strong,
}

/// <summary>
/// Relief layer recipes for <see cref="ChaosGroundDetail"/> trials.
/// Every layer is deterministic, thread-safe, allocation-free, and zero on flat plains.
/// </summary>
internal static class ChaosGroundDetailRecipes
{
    internal const double BaseHummockWave = 28, BaseHummockAmp = 1.1;
    internal const double BaseLumpWave = 9, BaseLumpAmp = 0.28;
    internal const ulong HummockSalt = 0xA24BAED4963EE407UL;
    internal const ulong LumpSalt = 0x9FB21C651E98DF25UL;
    private const ulong LedgeSalt = 0xD1B54A32D192ED03UL;
    private const ulong LedgePatchSalt = 0x7A4D9B2E5C81F361UL;
    private const ulong HollowSalt = 0x94D049BB133111EBUL;
    private const ulong OutcropSalt = 0xBF58476D1CE4E5B9UL;

    private static readonly WalkedSettings BaseSettings = new()
    {
        Layers =
        [
            new(BaseHummockWave, BaseHummockAmp) { Salt = HummockSalt },
            new(BaseLumpWave, BaseLumpAmp) { Salt = LumpSalt },
        ],
    };

    private static readonly WalkedSettings ClearSettings = BuildTrialSettings(
        hummockAmp: 1.35,
        lumpAmp: 0.40,
        ledgePeriod: 2.8,
        ledgeStrength: 0.88,
        ledgeWarpAmp: 2.8,
        ledgeSlopeFrom: 0.06,
        ledgeSlopeFull: 0.17,
        hollowCell: 30.0,
        hollowDepth: 2.1,
        hollowChance: 0.58,
        hollowMinRadius: 7.5,
        hollowMaxRadius: 12.0,
        hollowSlopeFrom: 0.04,
        hollowSlopeFull: 0.10,
        outcropWave: 22.0,
        outcropHeight: 1.2,
        outcropSlopeFrom: 0.13,
        outcropSlopeFull: 0.32);

    private static readonly WalkedSettings StrongSettings = BuildTrialSettings(
        hummockAmp: 1.65,
        lumpAmp: 0.55,
        ledgePeriod: 3.6,
        ledgeStrength: 0.98,
        ledgeWarpAmp: 3.2,
        ledgeSlopeFrom: 0.05,
        ledgeSlopeFull: 0.15,
        hollowCell: 28.0,
        hollowDepth: 3.0,
        hollowChance: 0.66,
        hollowMinRadius: 7.5,
        hollowMaxRadius: 12.5,
        hollowSlopeFrom: 0.035,
        hollowSlopeFull: 0.09,
        outcropWave: 20.0,
        outcropHeight: 1.8,
        outcropSlopeFrom: 0.11,
        outcropSlopeFull: 0.30);

    internal static WalkedSettings For(ChaosGroundDetail detail) => detail switch
    {
        ChaosGroundDetail.Clear => ClearSettings,
        ChaosGroundDetail.Strong => StrongSettings,
        _ => BaseSettings,
    };

    internal static bool TryParse(string text, out ChaosGroundDetail detail)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "base" or "default" or "now":
                detail = ChaosGroundDetail.Base;
                return true;
            case "clear":
                detail = ChaosGroundDetail.Clear;
                return true;
            case "strong":
                detail = ChaosGroundDetail.Strong;
                return true;
            default:
                detail = ChaosGroundDetail.Base;
                return false;
        }
    }

    /// <summary>Human-readable summary of each layer's parameters for reports and picture captions.</summary>
    internal static string Describe(ChaosGroundDetail detail) => detail switch
    {
        ChaosGroundDetail.Base =>
            "Base (main): Hummock 28m/1.10m (Uneven) + Lump 9m/0.28m (Uneven)",
        ChaosGroundDetail.Clear =>
            "Clear: Hummock 28m/1.35m + Lump 9m/0.40m + Ledges step=2.8m str=0.88 (slope 0.06..0.17, warp 64m/2.8m, patch 54m) + Hollows cell=30m depth=2.1m r=7.5..12m (slope 0.04..0.10..0.72) + Outcrops 22m/1.20m (slope 0.13..0.32)",
        ChaosGroundDetail.Strong =>
            "Strong: Hummock 28m/1.65m + Lump 9m/0.55m + Ledges step=3.6m str=0.98 (slope 0.05..0.15, warp 64m/3.2m, patch 54m) + Hollows cell=28m depth=3.0m r=7.5..12.5m (slope 0.035..0.09..0.72) + Outcrops 20m/1.80m (slope 0.11..0.30)",
        _ => detail.ToString(),
    };

    private static WalkedSettings BuildTrialSettings(
        double hummockAmp,
        double lumpAmp,
        double ledgePeriod,
        double ledgeStrength,
        double ledgeWarpAmp,
        double ledgeSlopeFrom,
        double ledgeSlopeFull,
        double hollowCell,
        double hollowDepth,
        double hollowChance,
        double hollowMinRadius,
        double hollowMaxRadius,
        double hollowSlopeFrom,
        double hollowSlopeFull,
        double outcropWave,
        double outcropHeight,
        double outcropSlopeFrom,
        double outcropSlopeFull)
    {
        const double riserStart = 0.68;
        const double benchSlope = 0.14;
        // Exact analytical mean of (stair(u) - u) over [0, 1] so ledges stay zero-mean around the base hillside.
        const double stairMean = 0.5 * benchSlope * riserStart * riserStart
            + (1.0 - riserStart) * (benchSlope * riserStart + 0.5 * (1.0 - benchSlope * riserStart))
            - 0.5;

        double ledgeHeight = ledgePeriod * ledgeStrength;

        return new WalkedSettings
        {
            Layers =
            [
                new(BaseHummockWave, hummockAmp) { Salt = HummockSalt },
                new(BaseLumpWave, lumpAmp) { Salt = LumpSalt },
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
                        double slopeW = LandNoise.Ease(ledgeSlopeFrom, ledgeSlopeFull, at.Slope);
                        return slopeW * waterFade;
                    },
                    Shape = (seed, at) =>
                    {
                        double warp = LandNoise.Fbm(seed, at.X / 64.0, at.Z / 64.0, octaves: 2, persistence: 0.5);
                        double patchN = LandNoise.Fbm(seed ^ LedgePatchSalt, at.X / 54.0, at.Z / 54.0, octaves: 2, persistence: 0.5);
                        // Pinch ledges out into walkable turf ramps between rocky outcrops so uphill travel stays open.
                        double patch = 0.22 + 0.78 * LandNoise.Ease(-0.18, 0.42, patchN);
                        double bed = at.Ground.Elevation + ledgeWarpAmp * warp;
                        double phase = bed / ledgePeriod;
                        double u = phase - Math.Floor(phase);
                        double stair = u < riserStart
                            ? benchSlope * u
                            : benchSlope * riserStart + (1.0 - benchSlope * riserStart) * LandNoise.Ease(riserStart, 1.0, u);
                        return (stair - u - stairMean) * patch;
                    },
                },
                new(hollowCell, hollowDepth)
                {
                    Salt = HollowSalt,
                    ReadsSlope = true,
                    Weight = at =>
                    {
                        if (at.Ground.InLake) return 0;
                        double waterSurface = Math.Max(ChaosLandRecipe.Heights.WaterLevel, Math.Max(at.Ground.LakeSurface, at.Ground.RiverSurface));
                        double waterFade = LandNoise.Ease(2.5, 7.5, at.Ground.Elevation - waterSurface);
                        if (waterFade <= 0) return 0;
                        double slopeW = LandNoise.Ease(hollowSlopeFrom, hollowSlopeFull, at.Slope);
                        if (slopeW <= 0) return 0;
                        // Fade hollows off on very sheer cliffs so rock ledges dominate there.
                        double cliffFade = 1.0 - LandNoise.Ease(0.45, 0.72, at.Slope);
                        return slopeW * cliffFade * waterFade;
                    },
                    Shape = (seed, at) => SampleHollowBowl(seed, at.X, at.Z, hollowCell, hollowChance, hollowMinRadius, hollowMaxRadius),
                },
                new(outcropWave, outcropHeight)
                {
                    Salt = OutcropSalt,
                    ReadsSlope = true,
                    Weight = at =>
                    {
                        if (at.Ground.InLake) return 0;
                        return LandNoise.Ease(outcropSlopeFrom, outcropSlopeFull, at.Slope);
                    },
                    Shape = (seed, at) =>
                    {
                        double n = LandNoise.Fbm(seed, at.X / outcropWave, at.Z / outcropWave, octaves: 2, persistence: 0.5);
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
