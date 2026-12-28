using System.Numerics;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.Land;

/// <summary>
/// Deterministic valley site, terraced footprint, land-side wagon gate, and incoming routed road for
/// Winter Porte — the coastal port town by the ferry (<c>#13019</c>). Pure C# with no Engine dependency.
/// </summary>
internal sealed record ChaosPorteSite(
    double AnchorX,
    double AnchorZ,
    double QuayFloor,
    int Columns,
    int Rows,
    int Side,
    float[] RowFloors,
    Vector3 GateWorld,
    float GateWidth,
    string NearestSiteId,
    string NearestSiteName,
    bool UsedFallback,
    Vector3[] RoadPoints,
    ChaosRoadSegment[] RoadSegments,
    ChaosBridgeCrossing[] RoadBridges,
    double RoadLength,
    double RoadMaxGrade)
{
    internal const string SiteId = "porte";
    internal const string SiteName = "Winter Porte";
    internal const string RoadName = "porte-road";

    internal const int DefaultColumns = 3;
    internal const int DefaultRows = 3;
    internal const int DefaultSide = 28;
    internal const int QuaySeaCells = -36; // Matches PorteLanding.Sea
    internal const float QuayVoxelSize = 0.0625f;
    internal const float DefaultGateWidth = 4.0f;
    internal const float PavingUnderMetres = 0.125f;
    internal const float WallFootMarginMetres = 2.0f;
    internal const float TerraceSkirtMetres = 12.0f;
    internal const double Row0LocalNorth = -10.0;
    internal const double Row0RearStart = 8.0;

    internal const string Terrace0PlaceName = "porte-terrace-0";
    internal const string Terrace1PlaceName = "porte-terrace-1";
    internal const string Terrace2PlaceName = "porte-terrace-2";
    internal const string GateApronPlaceName = "porte-gate-apron";

    /// <summary>North-west corner of cell (0, 0) in global world coordinates (metres).</summary>
    internal double OriginX => AnchorX - Columns * Side * 0.5;
    internal double OriginZ => AnchorZ + Row0LocalNorth;
    internal Vector3 Origin => new((float)OriginX, (float)QuayFloor, (float)OriginZ);
    internal double WestEdgeX => OriginX;
    internal double EastEdgeX => OriginX + Columns * Side;
    internal double NorthEdgeZ => OriginZ;
    internal double SouthEdgeZ => OriginZ + Rows * Side; // AnchorZ + 74

    /// <summary>Elevation of row <paramref name="row"/> relative to <see cref="QuayFloor"/> (e.g. 0, 1.5, 3.0 on seed 7).</summary>
    internal float RowOffset(int row) => RowFloors[row] - (float)QuayFloor;

    /// <summary>Builds a <see cref="Road"/> polyline along the incoming ferry road for <c>RustyWorlds.Roads</c>.</summary>
    internal Road BuildIncomingRoad(string name, string place, bool reverse = false, params IEnumerable<Gate> gates)
    {
        Vector3[] pts = reverse ? [.. RoadPoints.Reverse()] : RoadPoints;
        return new Road(name, place, pts, gates);
    }

    /// <summary>
    /// Builds the terraced <see cref="LevelPlace"/> rectangles ordered highest-to-lowest so that
    /// in <see cref="WalkedGround"/> the lower terrace holds on any overlap and natural terrain never
    /// pokes up through <c>0.125 m</c> town paving or stair runs. The sea-facing front of Row 0
    /// (<c>dz &lt; +8 m</c>) is left unlevelled so the ocean laps naturally against quay pilings and pier.
    /// </summary>
    internal LevelPlace[] BuildTerracePlaces()
    {
        double totalWidth = Columns * (double)Side + 2.0 * WallFootMarginMetres;
        double row2Start = OriginZ + 2 * Side; // AnchorZ + 46
        double row2End = SouthEdgeZ + WallFootMarginMetres; // AnchorZ + 76
        double row1Start = OriginZ + Side; // AnchorZ + 18
        double row1End = row2Start;        // AnchorZ + 46
        double row0RearStart = AnchorZ + Row0RearStart; // AnchorZ + 8
        double row0RearEnd = row1Start;    // AnchorZ + 18

        // LevelPlace.Rectangle: Turn=0 puts Length along X (east-west) and Width along Z (north-south).
        LevelPlace row2 = LevelPlace.Rectangle(
            Terrace2PlaceName,
            AnchorX,
            0.5 * (row2Start + row2End),
            length: totalWidth,
            width: row2End - row2Start,
            turn: 0,
            height: RowFloors[2] - PavingUnderMetres,
            skirt: TerraceSkirtMetres);

        LevelPlace row1 = LevelPlace.Rectangle(
            Terrace1PlaceName,
            AnchorX,
            0.5 * (row1Start + row1End),
            length: totalWidth,
            width: row1End - row1Start,
            turn: 0,
            height: RowFloors[1] - PavingUnderMetres,
            skirt: TerraceSkirtMetres);

        LevelPlace row0Rear = LevelPlace.Rectangle(
            Terrace0PlaceName,
            AnchorX,
            0.5 * (row0RearStart + row0RearEnd),
            length: totalWidth,
            width: row0RearEnd - row0RearStart,
            turn: 0,
            height: RowFloors[0] - PavingUnderMetres,
            skirt: 10.0);

        // Flush gate threshold apron outside the south gate so the incoming road arrives dead-level at RowFloors[2]
        // without bleeding a raised skirt deep into Row 2's 0.125 m paving recess.
        LevelPlace gateApron = LevelPlace.Rectangle(
            GateApronPlaceName,
            AnchorX,
            SouthEdgeZ + 3.0,
            length: 7.0,
            width: 5.0,
            turn: 0,
            height: RowFloors[2],
            skirt: 2.0);

        // Added highest-to-lowest for terraces so lower holds at terrace joins; gate apron last so road meets South Gate flush.
        return [row2, row1, row0Rear, gateApron];
    }

    internal static (double AnchorX, double AnchorZ, double QuayFloor, float[] RowFloors, bool UsedFallback) FindShore(
        LandMap map,
        WalkedGround walked,
        IReadOnlyList<ChaosSite> existingSites)
    {
        double sea = map.Heights.WaterLevel;
        double quayFloor = sea - QuaySeaCells * QuayVoxelSize; // SeaLevel + 2.25 m

        // Tier 1: North-facing sea coast with open sailing lane AND gentle dry 84x84 m rising slope behind it.
        if (TryScanSeaCoast(walked, sea, quayFloor, existingSites, requireTownSlope: true, minSiteDist: 260.0,
            out double ax, out double az, out float[] floors))
        {
            return (ax, az, quayFloor, floors, false);
        }

        // Tier 2: Relax inland slope and settlement separation (still north-facing ocean harbour with dry back).
        if (TryScanSeaCoast(walked, sea, quayFloor, existingSites, requireTownSlope: false, minSiteDist: 140.0,
            out ax, out az, out floors))
        {
            return (ax, az, quayFloor, floors, false);
        }

        // Tier 3: Fallback for seeds without any north-facing ocean bay — north-facing lake shore, then best gentle lowland.
        return FindFallbackSite(walked, sea, existingSites);
    }

    private static bool TryScanSeaCoast(
        WalkedGround walked,
        double sea,
        double quayFloor,
        IReadOnlyList<ChaosSite> existingSites,
        bool requireTownSlope,
        double minSiteDist,
        out double bestX,
        out double bestZ,
        out float[] bestFloors)
    {
        double best = double.MaxValue;
        bestX = 0;
        bestZ = 0;
        bestFloors = [(float)quayFloor, (float)(quayFloor + 1.5), (float)(quayFloor + 3.0)];
        bool found = false;
        double minDistSq = minSiteDist * minSiteDist;

        for (int x = -3300; x <= 3300; x += 32)
        for (int z = -3300; z <= 3300; z += 32)
        {
            double h0 = walked.HeightAt(x, z) - sea;
            if (h0 is < -7 or > 2) continue;
            if (walked.At(x, z - 26, slope: false).Water != WaterKind.Sea) continue;
            if (walked.At(x, z + 26, slope: false).Water != WaterKind.None) continue;
            if (requireTownSlope && walked.At(x, z + 60, slope: false).Water != WaterKind.None) continue;

            bool tooClose = false;
            for (int i = 0; i < existingSites.Count; i++)
            {
                ChaosSite s = existingSites[i];
                double dx = s.X - x, dz = s.Z - (z + 32);
                if (dx * dx + dz * dz < minDistSq) { tooClose = true; break; }
            }
            if (tooClose) continue;

            // Core harbour shoreline and open shipping lane score (matches PorteLanding.Find).
            double score = 0;
            for (int dx = -30; dx <= 30; dx += 10)
            {
                double surface = walked.HeightAt(x + dx, z) - sea;
                score += Math.Abs(surface + .65) + Math.Max(0, surface - 1.5) * 20;
                score += .6 * Math.Abs(walked.HeightAt(x + dx, z + 12) - sea - 1.55);
                score += .22 * Math.Abs(walked.HeightAt(x + dx, z + 32) - sea - 5);
                foreach (int dz in (ReadOnlySpan<int>)[-12, -22, -42, -60])
                {
                    WalkedSpot c = walked.At(x + dx, z + dz, slope: false);
                    if (c.Water != WaterKind.Sea) score += 50;
                    score += 10 * Math.Max(0, c.Height - sea + 1.25);
                }
                if (score >= best) break;
            }
            if (score >= best) continue;

            double meanR1 = 0, meanR2 = 0, gateNat = 0;
            if (requireTownSlope)
            {
                bool badInland = false;
                for (int dx = -42; dx <= 42; dx += 21)
                {
                    WalkedSpot c1 = walked.At(x + dx, z + 32, slope: false);
                    WalkedSpot c2 = walked.At(x + dx, z + 60, slope: false);
                    WalkedSpot cg = walked.At(x + dx, z + 76, slope: false);
                    if (c1.Water != WaterKind.None || c2.Water != WaterKind.None || cg.Water != WaterKind.None)
                    {
                        badInland = true;
                        break;
                    }
                    meanR1 += c1.Height;
                    meanR2 += c2.Height;
                }
                if (badInland) continue;
                meanR1 /= 5.0;
                meanR2 /= 5.0;

                // Measure the South Gate approach corridor (dx in [-14, 0, +14], dz = +76).
                gateNat = (walked.HeightAt(x - 14, z + 76) + walked.HeightAt(x, z + 76) + walked.HeightAt(x + 14, z + 76)) / 3.0;

                // Gentle east-west levelness + ideal High Steps terrace rise (Row 2 natural near quay+1.5, South Gate near quay+3.0).
                double crossSlope =
                    Math.Abs(walked.HeightAt(x - 42, z + 32) - walked.HeightAt(x + 42, z + 32)) +
                    Math.Abs(walked.HeightAt(x - 42, z + 60) - walked.HeightAt(x + 42, z + 60));
                double idealGate = quayFloor + 3.0;
                double gateErr = Math.Abs(gateNat - idealGate);
                double r2Err = Math.Abs(meanR2 - (quayFloor + 1.5));
                double townScore = gateErr * 6.0 + r2Err * 2.5 + crossSlope * 1.5;
                if (gateNat > quayFloor + 5.5) townScore += (gateNat - (quayFloor + 5.5)) * 25.0;
                if (gateNat < quayFloor + 0.5) townScore += (quayFloor + 0.5 - gateNat) * 15.0;
                score += townScore;
                if (score >= best) continue;
            }
            else
            {
                gateNat = walked.HeightAt(x, z + 76);
            }

            best = score;
            bestX = x;
            bestZ = z;
            bestFloors = ChooseRowFloors(quayFloor, gateNat);
            found = true;
        }

        return found;
    }

    private static (double AnchorX, double AnchorZ, double QuayFloor, float[] RowFloors, bool UsedFallback) FindFallbackSite(
        WalkedGround walked,
        double sea,
        IReadOnlyList<ChaosSite> existingSites)
    {
        double best = double.MaxValue;
        double bestX = 0, bestZ = 0, bestFloor = sea + 2.25;
        float[] bestFloors = [(float)bestFloor, (float)(bestFloor + 1.5), (float)(bestFloor + 3.0)];
        bool foundLake = false;

        // First try a north-facing lake shore.
        for (int x = -3000; x <= 3000; x += 64)
        for (int z = -3000; z <= 3000; z += 64)
        {
            WalkedSpot north = walked.At(x, z - 26, slope: false);
            WalkedSpot south = walked.At(x, z + 26, slope: false);
            WalkedSpot farSouth = walked.At(x, z + 68, slope: false);
            if (north.Water != WaterKind.Lake || south.Water != WaterKind.None || farSouth.Water != WaterKind.None) continue;
            double floor = ChaosVoxelPitch.Snap(north.WaterSurface + 2.25, 0.25f);
            double score = Math.Abs(farSouth.Height - (floor + 3.0));
            if (score >= best) continue;
            best = score;
            bestX = x;
            bestZ = z;
            bestFloor = floor;
            bestFloors = ChooseRowFloors(floor, farSouth.Height);
            foundLake = true;
        }
        if (foundLake) return (bestX, bestZ, bestFloor, bestFloors, true);

        // Final fallback: gentle dry slope anywhere clear of existing settlements.
        best = double.MaxValue;
        for (int x = -2800; x <= 2800; x += 96)
        for (int z = -2800; z <= 2800; z += 96)
        {
            WalkedSpot c0 = walked.At(x, z, slope: false);
            WalkedSpot c2 = walked.At(x, z + 76, slope: false);
            if (c0.Water != WaterKind.None || c2.Water != WaterKind.None) continue;
            bool tooClose = false;
            for (int i = 0; i < existingSites.Count; i++)
            {
                double dx = existingSites[i].X - x, dz = existingSites[i].Z - (z + 32);
                if (dx * dx + dz * dz < 260 * 260) { tooClose = true; break; }
            }
            if (tooClose) continue;
            double floor = ChaosVoxelPitch.Snap(c0.Height + 0.5, 0.25f);
            double score = Math.Abs((c2.Height - floor) - 3.0) + Math.Max(0, c0.Height - sea - 30) * 0.2;
            if (score >= best) continue;
            best = score;
            bestX = x;
            bestZ = z;
            bestFloor = floor;
            bestFloors = ChooseRowFloors(floor, c2.Height);
        }
        return (bestX, bestZ, bestFloor, bestFloors, true);
    }

    /// <summary>
    /// Computes exact 0.75 m-stepped terrace floors for the 3 rows (<c>RowFloors[0] == quayFloor</c>),
    /// matching the natural rise to the South Gate while keeping each climb in <c>[0.75, 2.25]</c> m
    /// (yielding exact <c>[quay, quay+1.5, quay+3.0]</c> whenever the slope rises ~2.7–3.4 m, as on seed 7).
    /// </summary>
    internal static float[] ChooseRowFloors(double quayFloor, double gateNaturalY)
    {
        double rise = Math.Clamp(gateNaturalY - quayFloor, 1.5, 4.5);
        int quarters = Math.Clamp((int)Math.Round(rise / 0.75), 2, 6);
        int step1 = quarters / 2;
        int step2 = quarters - step1;
        float f0 = (float)quayFloor;
        float f1 = f0 + step1 * 0.75f;
        float f2 = f1 + step2 * 0.75f;
        return [f0, f1, f2];
    }
}
