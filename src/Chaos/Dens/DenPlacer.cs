using System.Numerics;
using Chaos.Land;
using RustyWorlds.Land;

namespace Chaos.Dens;

internal enum DenPlacementOutcome : byte
{
    PlacedPreferred = 0,
    PlacedWithFallback = 1,
    NoFittingGround = 2,
}

/// <summary>Structured placement outcome per den kind so tests and studio tooling can observe fallback and no-fit cases.</summary>
internal sealed record DenKindPlacementReport(
    string KindId,
    int RequestedMin,
    int RequestedMax,
    int PlacedCount,
    int PreferredCount,
    int FallbackCount,
    DenPlacementOutcome Outcome,
    string Note);

/// <summary>
/// Immutable spatial collection of all placed living dens in a <see cref="ChaosLand"/> country.
/// Thread-safe and O(1) rejected for chunk columns away from dens.
/// </summary>
internal sealed class ChaosDens
{
    internal static readonly ChaosDens Empty = new([], []);

    private readonly ChaosDen[] dens;
    private readonly DenKindPlacementReport[] reports;

    internal ChaosDens(ChaosDen[] dens, DenKindPlacementReport[] reports)
    {
        this.dens = dens;
        this.reports = reports;
    }

    internal IReadOnlyList<ChaosDen> All => dens;
    internal IReadOnlyList<DenKindPlacementReport> Reports => reports;
    internal int Count => dens.Length;

    internal ChaosDen? FindById(string id)
    {
        for (int i = 0; i < dens.Length; i++)
            if (string.Equals(dens[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return dens[i];
        return null;
    }

    internal bool Intersects(double minX, double maxX, double minZ, double maxZ)
    {
        for (int i = 0; i < dens.Length; i++)
            if (dens[i].OverlapsXZ(minX, maxX, minZ, maxZ))
                return true;
        return false;
    }

    internal bool ExcludesTree(double wx, double wz)
    {
        for (int i = 0; i < dens.Length; i++)
            if (dens[i].ExcludesTree(wx, wz))
                return true;
        return false;
    }

    internal bool CollectForColumn(
        double chunkMinX,
        double chunkMaxX,
        double chunkMinZ,
        double chunkMaxZ,
        out List<ChaosDen>? overlapping,
        out double minY,
        out double maxY)
    {
        overlapping = null;
        minY = double.PositiveInfinity;
        maxY = double.NegativeInfinity;
        for (int i = 0; i < dens.Length; i++)
        {
            ChaosDen den = dens[i];
            if (!den.OverlapsXZ(chunkMinX, chunkMaxX, chunkMinZ, chunkMaxZ)) continue;
            (overlapping ??= []).Add(den);
            minY = Math.Min(minY, den.WorldBoundsMin.Y);
            maxY = Math.Max(maxY, den.WorldBoundsMax.Y);
        }
        return overlapping is not null;
    }

    internal static void StampColumn(
        List<ChaosDen> overlapping,
        int colX,
        int colZ,
        int cy,
        int chunkEdge,
        float voxelSize,
        float yBiasMetres,
        uint[] materials)
    {
        for (int i = 0; i < overlapping.Count; i++)
            overlapping[i].StampChunk(colX, colZ, cy, chunkEdge, voxelSize, yBiasMetres, materials);
    }

    internal DenInspectionSnapshot[] InspectAll(ChaosLand land)
    {
        DenInspectionSnapshot[] snapshots = new DenInspectionSnapshot[dens.Length];
        for (int i = 0; i < dens.Length; i++)
            snapshots[i] = dens[i].InspectRuntime(land);
        return snapshots;
    }
}

/// <summary>
/// Generalized, deterministic wild-den placer using an isolated RNG stream derived from the world seed.
/// Evaluates real hillside gradients from <see cref="WalkedGround"/>, keeps dens clear of towns, roads,
/// and water, supports a Tier-2 fallback slope with reinforced rock brow, and cleanly reports
/// <see cref="DenPlacementOutcome.NoFittingGround"/> on seeds without valid terrain.
/// </summary>
internal static class DenPlacer
{
    private const ulong Salt = 0x4445_4E53_9E37_79B1UL;

    private readonly record struct Candidate(
        int Node,
        double X,
        double Z,
        double Elevation,
        double Slope,
        double Rock,
        double ForwardX,
        double ForwardZ,
        double RoadDistance,
        double Score);

    internal static ChaosDens PlaceAll(
        LandMap map,
        WalkedGround ground,
        ulong seed,
        IReadOnlyList<ChaosSite> existingSites,
        IReadOnlyList<ChaosRoadSegment> roads,
        IReadOnlyList<DenKindSpec> specs)
    {
        if (specs.Count == 0) return ChaosDens.Empty;

        LandGrid grid = map.Fields.Grid;
        double sea = map.Heights.WaterLevel;

        // Precompute water mask once per seed using O(1) node lookups (no bilinear interpolation).
        bool[] wet = new bool[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            Ground pt = map.AtNode(i);
            wet[i] = pt.InRiver || pt.InLake || pt.Elevation < sea + 0.5;
        }

        List<ChaosDen> placed = [];
        List<DenKindPlacementReport> reports = [];

        for (int k = 0; k < specs.Count; k++)
        {
            DenKindSpec spec = specs[k];
            if (spec.Placement.MaxCount <= 0)
            {
                reports.Add(new(spec.Id, spec.Placement.MinCount, spec.Placement.MaxCount, 0, 0, 0, DenPlacementOutcome.NoFittingGround, "MaxCount is 0"));
                continue;
            }

            int preferredCount = 0;
            int fallbackCount = 0;
            ulong kindSeed = seed ^ Salt ^ (ulong)(k + 1) * 0x9E37_79B9_7F4A_7C15UL;

            // Tier 1: strict preferred ridge/pass slopes overlooking roads.
            PlaceTier(spec, DenPlacementTier.Preferred, kindSeed, map, ground, grid, sea, wet, existingSites, roads, placed, ref preferredCount);

            // Tier 2: if below MinCount and fallback is permitted, relax rock/road/slope criteria while keeping dry & town/road clearance.
            if (preferredCount < spec.Placement.MinCount && spec.Placement.AllowFallbackSlope)
                PlaceTier(spec, DenPlacementTier.Fallback, kindSeed ^ 0xF00D_CAFEUL, map, ground, grid, sea, wet, existingSites, roads, placed, ref fallbackCount);

            int total = preferredCount + fallbackCount;
            DenPlacementOutcome outcome = total == 0
                ? DenPlacementOutcome.NoFittingGround
                : fallbackCount > 0 ? DenPlacementOutcome.PlacedWithFallback : DenPlacementOutcome.PlacedPreferred;
            string note = outcome switch
            {
                DenPlacementOutcome.PlacedPreferred => $"Placed {total} preferred {spec.Name} den(s).",
                DenPlacementOutcome.PlacedWithFallback => $"Placed {total} {spec.Name} den(s) ({preferredCount} preferred, {fallbackCount} fallback).",
                _ => $"No fitting ground found for {spec.Name} on seed {seed}.",
            };
            reports.Add(new(spec.Id, spec.Placement.MinCount, spec.Placement.MaxCount, total, preferredCount, fallbackCount, outcome, note));
        }

        return new ChaosDens([.. placed], [.. reports]);
    }

    private static void PlaceTier(
        DenKindSpec spec,
        DenPlacementTier tier,
        ulong streamSeed,
        LandMap map,
        WalkedGround ground,
        LandGrid grid,
        double sea,
        bool[] wet,
        IReadOnlyList<ChaosSite> existingSites,
        IReadOnlyList<ChaosRoadSegment> roads,
        List<ChaosDen> placed,
        ref int tierCount)
    {
        DenPlacementSpec p = spec.Placement;
        int limit = tier == DenPlacementTier.Preferred ? p.MaxCount : Math.Max(p.MinCount, 1);
        int alreadyOfKind = CountOfKind(placed, spec.Id);
        if (alreadyOfKind >= limit) return;

        double minElev = sea + (tier == DenPlacementTier.Preferred ? p.MinElevationAboveSea : p.FallbackMinElevationAboveSea);
        double minSlope = tier == DenPlacementTier.Preferred ? p.MinSlope : p.FallbackMinSlope;
        double maxSlope = p.MaxSlope;
        double minRock = tier == DenPlacementTier.Preferred ? p.MinRock : 0.0;
        double maxRoad = tier == DenPlacementTier.Preferred ? p.MaxDistanceFromRoads : double.PositiveInfinity;
        int waterCells = Math.Max(1, (int)Math.Ceiling(p.WaterClearance / grid.Spacing));

        List<Candidate> candidates = [];
        int side = grid.Side;

        for (int gz = 2; gz < side - 2; gz++)
        for (int gx = 2; gx < side - 2; gx++)
        {
            int idx = gz * side + gx;
            if (wet[idx]) continue;

            double x = grid.X(idx);
            double z = grid.Z(idx);
            if (Math.Abs(x) > grid.Radius - p.EdgeMargin || Math.Abs(z) > grid.Radius - p.EdgeMargin) continue;

            Ground soil = map.AtNode(idx);
            if (soil.Elevation < minElev || soil.InRiver || soil.InLake || soil.Rock < minRock) continue;

            // Compute terrain gradient (points UPHILL = inward into the ridge).
            double dhx = (map.AtNode(idx + 1).Elevation - map.AtNode(idx - 1).Elevation) / (2.0 * grid.Spacing);
            double dhz = (map.AtNode(idx + side).Elevation - map.AtNode(idx - side).Elevation) / (2.0 * grid.Spacing);
            double slope = Math.Sqrt(dhx * dhx + dhz * dhz);
            if (slope < minSlope || slope > maxSlope) continue;

            // Water clearance check.
            bool nearWater = false;
            for (int dz = -waterCells; dz <= waterCells && !nearWater; dz++)
            {
                int nz = gz + dz;
                if (nz < 0 || nz >= side) continue;
                for (int dx = -waterCells; dx <= waterCells; dx++)
                {
                    int nx = gx + dx;
                    if (nx < 0 || nx >= side) continue;
                    if (wet[nz * side + nx]) { nearWater = true; break; }
                }
            }
            if (nearWater) continue;

            // Town separation check.
            bool nearTown = false;
            for (int s = 0; s < existingSites.Count; s++)
            {
                double tdx = existingSites[s].X - x;
                double tdz = existingSites[s].Z - z;
                if (tdx * tdx + tdz * tdz < p.MinDistanceFromTowns * p.MinDistanceFromTowns)
                {
                    nearTown = true;
                    break;
                }
            }
            if (nearTown) continue;

            // Road distance check (close enough to overlook a road/pass, never on top of the road).
            double roadDist = MeasureRoadDistance(x, z, roads);
            if (roadDist < p.MinDistanceFromRoads || roadDist > maxRoad) continue;

            double invSlope = 1.0 / slope;
            double fwdX = dhx * invSlope;
            double fwdZ = dhz * invSlope;

            // Score favors ideal slope, rocky highland, and clear road overlook with tiny deterministic tie-break.
            double slopeFit = Math.Exp(-Math.Pow((slope - p.PreferredSlope) / 0.22, 2));
            double roadFit = roads.Count > 0 ? Math.Exp(-Math.Abs(roadDist - 120.0) / 180.0) : 0.5;
            double elevFit = Math.Clamp((soil.Elevation - sea) / 80.0, 0, 1.2);
            double jitter = 0.03 * Hash01(streamSeed, idx);
            double score = 1.8 * slopeFit + 1.2 * roadFit + 0.9 * soil.Rock + 0.6 * elevFit + jitter;

            candidates.Add(new Candidate(idx, x, z, soil.Elevation, slope, soil.Rock, fwdX, fwdZ, roadDist, score));
        }

        if (candidates.Count == 0) return;
        candidates.Sort(static (a, b) => b.Score.CompareTo(a.Score));

        // Verify top shortlist against real WalkedGround footprint before committing.
        int checkedCount = 0;
        for (int i = 0; i < candidates.Count && alreadyOfKind < limit && checkedCount < 96; i++)
        {
            Candidate c = candidates[i];

            // Spacing from already placed dens.
            bool tooClose = false;
            for (int d = 0; d < placed.Count; d++)
            {
                double ddx = placed[d].AnchorX - c.X;
                double ddz = placed[d].AnchorZ - c.Z;
                if (ddx * ddx + ddz * ddz < p.MinSpacingBetweenDens * p.MinSpacingBetweenDens)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;

            checkedCount++;
            ChaosDen? built = TryBuildAtCandidate(spec, tier, c, ground, alreadyOfKind + 1);
            if (built is null) continue;

            placed.Add(built);
            alreadyOfKind++;
            tierCount++;
        }
    }

    private static ChaosDen? TryBuildAtCandidate(
        DenKindSpec spec,
        DenPlacementTier tier,
        Candidate c,
        WalkedGround ground,
        int ordinal)
    {
        DenGeometrySpec g = spec.Geometry;
        double rightX = -c.ForwardZ;
        double rightZ = c.ForwardX;

        // Refine local uphill direction on the actual WalkedGround 16 m patch.
        double hAhead = ground.At(c.X + c.ForwardX * 8.0, c.Z + c.ForwardZ * 8.0, slope: false).Height;
        double hBack = ground.At(c.X - c.ForwardX * 8.0, c.Z - c.ForwardZ * 8.0, slope: false).Height;
        double hRight = ground.At(c.X + rightX * 8.0, c.Z + rightZ * 8.0, slope: false).Height;
        double hLeft = ground.At(c.X - rightX * 8.0, c.Z - rightZ * 8.0, slope: false).Height;
        double gFwd = (hAhead - hBack) / 16.0;
        double gRight = (hRight - hLeft) / 16.0;
        double gLen = Math.Sqrt(gFwd * gFwd + gRight * gRight);
        double fwdX = c.ForwardX, fwdZ = c.ForwardZ;
        if (gLen > 0.08)
        {
            double ux = (c.ForwardX * gFwd + rightX * gRight) / gLen;
            double uz = (c.ForwardZ * gFwd + rightZ * gRight) / gLen;
            double norm = Math.Sqrt(ux * ux + uz * uz);
            if (norm > 1e-6)
            {
                fwdX = ux / norm;
                fwdZ = uz / norm;
                rightX = -fwdZ;
                rightZ = fwdX;
            }
        }

        // Quick-check mouth, approach, and chamber centre before scanning the full footprint.
        double totalDepth = g.Throat.Length + g.Chamber.Length + g.ShellMargin;
        double halfSpan = Math.Max(g.ApproachWidth * 0.5, Math.Abs(g.Throat.Bend) + g.Chamber.Width * 0.5) + g.ShellMargin;
        double chW = g.Throat.Length + g.Chamber.Length * 0.5;
        double chU = g.Throat.Bend;
        WalkedSpot mouthSpot = ground.At(c.X, c.Z, slope: false);
        double approachX = c.X - fwdX * (g.ApproachLength - 0.75);
        double approachZ = c.Z - fwdZ * (g.ApproachLength - 0.75);
        WalkedSpot approachSpot = ground.At(approachX, approachZ, slope: false);
        WalkedSpot chamberSpot = ground.At(c.X + rightX * chU + fwdX * chW, c.Z + rightZ * chU + fwdZ * chW, slope: false);
        if (mouthSpot.Water != WaterKind.None || mouthSpot.Place is not null || mouthSpot.Road is not null
            || approachSpot.Water != WaterKind.None || approachSpot.Place is not null || approachSpot.Road is not null
            || chamberSpot.Water != WaterKind.None || chamberSpot.Place is not null || chamberSpot.Road is not null)
            return null;

        double approachY = ChaosVoxelPitch.Snap(approachSpot.Height, g.Pitch);
        double floorY = ChaosVoxelPitch.Snap(mouthSpot.Height, g.Pitch);
        double approachDelta = Math.Abs(floorY - approachY);
        if (approachDelta > g.ApproachLength * 0.48)
        {
            double clampedDelta = Math.Sign(floorY - approachY) * (g.ApproachLength * 0.42);
            floorY = ChaosVoxelPitch.Snap(approachY + clampedDelta, g.Pitch);
        }

        double chamberSurfaceY = chamberSpot.Height;
        double minRise = tier == DenPlacementTier.Preferred ? 1.5 : -0.5;
        if (chamberSurfaceY < floorY + minRise) return null;

        // Verify the entire den footprint (approach apron, mouth, throat, chamber, vents, perches) is dry and free of roads/places.
        for (double w = -g.ApproachLength - 1.0; w <= totalDepth; w += 4.0)
        for (double u = -halfSpan; u <= halfSpan; u += 4.0)
        {
            double wx = c.X + rightX * u + fwdX * w;
            double wz = c.Z + rightZ * u + fwdZ * w;
            WalkedSpot spot = ground.At(wx, wz, slope: false);
            if (spot.Water != WaterKind.None || spot.Place is not null || spot.Road is not null)
                return null;
        }

        string id = $"{spec.Id}-{ordinal}";
        string displayName = ordinal == 1 ? $"{spec.Name} Den" : $"{spec.Name} Den {ordinal}";

        return new ChaosDen(
            id: id,
            displayName: displayName,
            spec: spec,
            tier: tier,
            anchorX: ChaosVoxelPitch.Snap(c.X, g.Pitch),
            floorY: floorY,
            anchorZ: ChaosVoxelPitch.Snap(c.Z, g.Pitch),
            forwardX: fwdX,
            forwardZ: fwdZ,
            exteriorApproachY: approachY,
            chamberTopSurfaceY: chamberSurfaceY,
            nearestRoadDistance: c.RoadDistance,
            terrainHeightAt: (wx, wz) => ground.At(wx, wz, slope: false).Height);
    }

    private static int CountOfKind(List<ChaosDen> placed, string kindId)
    {
        int n = 0;
        for (int i = 0; i < placed.Count; i++)
            if (string.Equals(placed[i].Spec.Id, kindId, StringComparison.OrdinalIgnoreCase))
                n++;
        return n;
    }

    private static double MeasureRoadDistance(double x, double z, IReadOnlyList<ChaosRoadSegment> roads)
    {
        if (roads.Count == 0) return double.PositiveInfinity;
        double best = double.PositiveInfinity;
        for (int i = 0; i < roads.Count; i++)
        {
            ChaosRoadSegment seg = roads[i];
            if (x < Math.Min(seg.X0, seg.X1) - best || x > Math.Max(seg.X0, seg.X1) + best
                || z < Math.Min(seg.Z0, seg.Z1) - best || z > Math.Max(seg.Z0, seg.Z1) + best)
                continue;
            double d = seg.SampleWithDist(x, z).Distance;
            if (d < best) best = d;
        }
        return best;
    }

    private static double Hash01(ulong seed, int index)
    {
        ulong h = seed ^ ((ulong)(uint)index * 0xBF58_476D_1CE4_E5B9UL);
        h = (h ^ (h >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D0_49BB_1331_11EBUL;
        h ^= h >> 31;
        return (h & 0xFFFFFFUL) / 16777216.0;
    }
}
