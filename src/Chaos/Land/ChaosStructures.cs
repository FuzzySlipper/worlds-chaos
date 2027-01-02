using System.Numerics;
using Chaos.Buildings;

namespace Chaos.Land;

/// <summary>An axis-aligned global-space structural solid (wall, roof, parapet, pier, crate) quantized to 12.5 cm cubes.</summary>
internal readonly record struct ChaosStructureBox(
    Vector3 Min,
    Vector3 Max,
    uint MaterialSlot);

/// <summary>An oriented bridge deck span over a river, with deck slab, low side parapets, and stone piers down to the riverbed.</summary>
internal readonly record struct ChaosBridgeSpan(
    int BridgeIndex,
    double X0,
    double Z0,
    double Y0,
    double X1,
    double Z1,
    double Y1,
    double HalfWidth,
    double DeckThickness,
    double ParapetWidth,
    double ParapetHeight,
    double RiverbedMinY,
    bool PierAtStart,
    bool PierAtEnd,
    bool HasPrevSpan = false,
    bool HasNextSpan = false);

/// <summary>
/// Unified structural voxel source for ALL three rings (12.5 cm near, 50 cm mid, 2 m far):
/// holds Redgate's and Northbank's quarter-turn-aligned walls, gates, Granary, Watchhouse exterior,
/// Northbank depot, and every hollow river bridge (deck slab + parapets + stone piers over open water).
/// Asked after natural ground/water and before blasted craters/breaches. Thread-safe.
/// </summary>
internal sealed class ChaosStructures
{
    private const double CellMetres = 32.0;
    private const double ParapetWidth = 0.375;
    private const double ParapetHeight = 0.625;
    private const double PierHalfLength = 0.625;

    private sealed record BoxSnapshot(ChaosStructureBox[] Boxes, Dictionary<(int X, int Z), int[]> Grid);

    private readonly ChaosStructureBox[] baseBoxes;
    private readonly BoxSnapshot baseSnapshot;
    private readonly ChaosBridgeSpan[] bridgeSpans;
    private readonly Dictionary<(int X, int Z), int[]> spanGrid;
    private ChaosStructureBox[] rangeBoxes = [];
    private ChaosStructureBox[] showcaseBoxes = [];
    private volatile BoxSnapshot boxSnapshot;

    private ChaosStructures(
        ChaosStructureBox[] baseBoxes,
        BoxSnapshot baseSnapshot,
        ChaosBridgeSpan[] bridgeSpans,
        Dictionary<(int X, int Z), int[]> spanGrid)
    {
        this.baseBoxes = baseBoxes;
        this.baseSnapshot = baseSnapshot;
        this.bridgeSpans = bridgeSpans;
        this.spanGrid = spanGrid;
        boxSnapshot = baseSnapshot;
    }

    internal ChaosStructures(
        Vector3 redgateOrigin,
        int redgateQuarterTurns,
        Vector3 northbankOrigin,
        int northbankQuarterTurns,
        IReadOnlyList<ChaosRoadSegment> roadSegments,
        Func<double, double, double> riverbedHeightAt)
    {
        List<ChaosStructureBox> builtBoxes = [];
        AppendRedgate(builtBoxes, redgateOrigin, redgateQuarterTurns);
        AppendNorthbank(builtBoxes, northbankOrigin, northbankQuarterTurns);
        baseBoxes = [.. builtBoxes];
        baseSnapshot = new BoxSnapshot(baseBoxes, IndexBoxes(baseBoxes));
        boxSnapshot = baseSnapshot;

        List<ChaosBridgeSpan> builtSpans = [];
        double distInBridge = 0;
        int prevBridge = 0;
        for (int i = 0; i < roadSegments.Count; i++)
        {
            ChaosRoadSegment seg = roadSegments[i];
            if (!seg.IsBridge || seg.BridgeIndex <= 0)
            {
                prevBridge = 0;
                distInBridge = 0;
                continue;
            }
            bool startsBridge = seg.BridgeIndex != prevBridge;
            bool endsBridge = i + 1 >= roadSegments.Count || !roadSegments[i + 1].IsBridge || roadSegments[i + 1].BridgeIndex != seg.BridgeIndex;
            double segLen = Math.Sqrt((seg.X1 - seg.X0) * (seg.X1 - seg.X0) + (seg.Z1 - seg.Z0) * (seg.Z1 - seg.Z0));
            double bed0 = riverbedHeightAt(seg.X0, seg.Z0);
            double bed1 = riverbedHeightAt(seg.X1, seg.Z1);
            double bedMid = riverbedHeightAt(0.5 * (seg.X0 + seg.X1), 0.5 * (seg.Z0 + seg.Z1));
            double minBed = Math.Min(bed0, Math.Min(bed1, bedMid)) - 1.5;

            bool pierStart = startsBridge || (distInBridge > 0 && Math.Floor((distInBridge - segLen) / 8.0) < Math.Floor(distInBridge / 8.0));
            bool pierEnd = endsBridge;
            builtSpans.Add(new ChaosBridgeSpan(
                seg.BridgeIndex,
                seg.X0, seg.Z0, seg.Y0,
                seg.X1, seg.Z1, seg.Y1,
                seg.HalfWidth,
                ChaosLand.BridgeDeckThicknessMetres,
                ParapetWidth,
                ParapetHeight,
                minBed,
                pierStart,
                pierEnd,
                HasPrevSpan: !startsBridge,
                HasNextSpan: !endsBridge));
            prevBridge = seg.BridgeIndex;
            distInBridge += segLen;
        }
        bridgeSpans = [.. builtSpans];

        spanGrid = IndexSpans(bridgeSpans);
    }

    internal IReadOnlyList<ChaosStructureBox> Boxes => boxSnapshot.Boxes;
    internal IReadOnlyList<ChaosBridgeSpan> BridgeSpans => bridgeSpans;

    /// <summary>Creates an isolated per-<see cref="ChaosLand"/> instance sharing immutable base geometry and bridge spans.</summary>
    internal ChaosStructures CloneForInstance() =>
        new(baseBoxes, baseSnapshot, bridgeSpans, spanGrid);

    /// <summary>Installs Firing Range structural boxes (such as the flammable timber-and-thatch supply barn) atomically.</summary>
    internal void SetRangeBoxes(IReadOnlyList<ChaosStructureBox> boxes)
    {
        rangeBoxes = boxes.Count == 0 ? [] : [.. boxes];
        RebuildBoxSnapshot();
    }

    /// <summary>Replaces dynamic showcase boxes (used by <c>chaos.building</c> / <c>chaos.street</c> / <c>chaos.compare</c>) atomically.</summary>
    internal void SetShowcaseBoxes(IReadOnlyList<ChaosStructureBox> extraBoxes)
    {
        showcaseBoxes = extraBoxes.Count == 0 ? [] : [.. extraBoxes];
        RebuildBoxSnapshot();
    }

    private void RebuildBoxSnapshot()
    {
        if (rangeBoxes.Length == 0 && showcaseBoxes.Length == 0)
        {
            boxSnapshot = baseSnapshot;
            return;
        }
        ChaosStructureBox[] combined = new ChaosStructureBox[baseBoxes.Length + rangeBoxes.Length + showcaseBoxes.Length];
        Array.Copy(baseBoxes, 0, combined, 0, baseBoxes.Length);
        if (rangeBoxes.Length > 0)
            Array.Copy(rangeBoxes, 0, combined, baseBoxes.Length, rangeBoxes.Length);
        if (showcaseBoxes.Length > 0)
            Array.Copy(showcaseBoxes, 0, combined, baseBoxes.Length + rangeBoxes.Length, showcaseBoxes.Length);
        boxSnapshot = new BoxSnapshot(combined, IndexBoxes(combined));
    }

    /// <summary>
    /// Builds a flammable 12.5 cm timber-and-thatch supply barn beside the Firing Range artillery lane
    /// and powder-keg domino chain so explosions and torches ignite real wind-driven Engine voxel fire
    /// (charring timber beams, cracking window glass, and burning down the thatch gable).
    /// </summary>
    internal static (ChaosStructureBox[] Boxes, Vector3 BarnCenterWorld) BuildRangeSupplyBarn(ChaosLand land, Vector3 firingWorld)
    {
        double cx = firingWorld.X + 24.5;
        double cz = firingWorld.Z - 15.5;
        float floorY = (float)ChaosVoxelPitch.Snap(land.StandHeightAt(cx, cz), ChaosVoxelPitch.Medium);
        Vector3 origin = new((float)cx, floorY, (float)cz);

        List<ChaosStructureBox> boxes = [];
        void Add(float x0, float y0, float z0, float x1, float y1, float z1, uint slot) =>
            boxes.Add(new ChaosStructureBox(origin + new Vector3(x0, y0, z0), origin + new Vector3(x1, y1, z1), slot));

        // Solid stone foundation skirt (extends 1.5 m below floor so gentle slopes never leave gaps) + plank floor.
        Add(-2.50f, -1.50f, -2.25f, 2.50f, 0.25f, 2.25f, ChaosStructureSlot.StonePlinth);
        Add(-2.25f, 0.25f, -2.00f, 2.25f, 0.375f, 2.00f, ChaosStructureSlot.PlankFloor);

        // Timber wall courses (0.25 m thick) around all four sides, with a wide west doorway facing the keg chain
        // and a glazed south window facing the Firing Range.
        // North wall (solid timber).
        Add(-2.50f, 0.375f, -2.25f, 2.50f, 2.50f, -2.00f, ChaosStructureSlot.TimberBeam);
        // East wall (solid timber).
        Add(2.25f, 0.375f, -2.00f, 2.50f, 2.50f, 2.00f, ChaosStructureSlot.TimberBeam);
        // South wall with glazed WindowGlass opening (x in [-0.625..0.625], y in [1.125..2.00]).
        Add(-2.50f, 0.375f, 2.00f, 2.50f, 1.125f, 2.25f, ChaosStructureSlot.TimberBeam);
        Add(-2.50f, 2.00f, 2.00f, 2.50f, 2.50f, 2.25f, ChaosStructureSlot.TimberBeam);
        Add(-2.50f, 1.125f, 2.00f, -0.625f, 2.00f, 2.25f, ChaosStructureSlot.TimberBeam);
        Add(0.625f, 1.125f, 2.00f, 2.50f, 2.00f, 2.25f, ChaosStructureSlot.TimberBeam);
        Add(-0.625f, 1.125f, 2.00f, 0.625f, 2.00f, 2.125f, ChaosStructureSlot.WindowGlass);
        // West wall with wide open doorway (z in [-0.875..0.875], y in [0.375..2.125]).
        Add(-2.50f, 0.375f, -2.00f, -2.25f, 2.50f, -0.875f, ChaosStructureSlot.TimberBeam);
        Add(-2.50f, 0.375f, 0.875f, -2.25f, 2.50f, 2.00f, ChaosStructureSlot.TimberBeam);
        Add(-2.50f, 2.125f, -0.875f, -2.25f, 2.50f, 0.875f, ChaosStructureSlot.TimberDark);

        // Heavy TimberDark corner posts, wall plates, and doorway jambs.
        Add(-2.625f, 0.25f, -2.375f, -2.25f, 2.625f, -2.00f, ChaosStructureSlot.TimberDark);
        Add(2.25f, 0.25f, -2.375f, 2.625f, 2.625f, -2.00f, ChaosStructureSlot.TimberDark);
        Add(-2.625f, 0.25f, 2.00f, -2.25f, 2.625f, 2.375f, ChaosStructureSlot.TimberDark);
        Add(2.25f, 0.25f, 2.00f, 2.625f, 2.625f, 2.375f, ChaosStructureSlot.TimberDark);
        Add(-2.50f, 0.375f, -1.00f, -2.25f, 2.25f, -0.875f, ChaosStructureSlot.TimberDark);
        Add(-2.50f, 0.375f, 0.875f, -2.25f, 2.25f, 1.00f, ChaosStructureSlot.TimberDark);

        // Timber gable triangles (west and east ends) under the pitched thatch roof.
        for (int step = 0; step < 6; step++)
        {
            float y0 = 2.50f + step * 0.25f;
            float halfZ = 2.00f - step * 0.375f;
            if (halfZ <= 0.125f) break;
            Add(-2.50f, y0, -halfZ, -2.25f, y0 + 0.25f, halfZ, ChaosStructureSlot.TimberBeam);
            Add(2.25f, y0, -halfZ, 2.50f, y0 + 0.25f, halfZ, ChaosStructureSlot.TimberBeam);
        }

        // Pitched stepped ThatchRoof gable with overhanging eaves (runs along X, ridges along Z = 0).
        for (int step = 0; step < 7; step++)
        {
            float y0 = 2.375f + step * 0.25f;
            float outerZ = 2.625f - step * 0.375f;
            float innerZ = MathF.Max(0f, outerZ - 0.50f);
            if (outerZ <= 0.375f)
            {
                Add(-2.875f, y0, -outerZ, 2.875f, y0 + 0.375f, outerZ, ChaosStructureSlot.ThatchRoof);
                break;
            }
            Add(-2.875f, y0, -outerZ, 2.875f, y0 + 0.25f, -innerZ, ChaosStructureSlot.ThatchRoof);
            Add(-2.875f, y0, innerZ, 2.875f, y0 + 0.25f, outerZ, ChaosStructureSlot.ThatchRoof);
        }

        // Dry wooden supply crates outside the doorway (right next to domino keg #5) and stacked up inside
        // toward the roof eaves so a blast at the doorway ignites a clean chain from crates -> walls -> thatch.
        Add(-3.125f, 0.0f, -0.75f, -2.50f, 0.875f, 0.0f, ChaosStructureSlot.WoodCrate);
        Add(-3.00f, 0.0f, 0.625f, -2.50f, 0.75f, 1.375f, ChaosStructureSlot.WoodCrate);
        Add(-2.125f, 0.375f, -1.875f, -0.75f, 1.375f, -0.75f, ChaosStructureSlot.WoodCrate);
        Add(-1.875f, 1.375f, -1.875f, -1.00f, 2.25f, -1.00f, ChaosStructureSlot.WoodCrate);
        Add(0.50f, 0.375f, -1.875f, 2.00f, 1.50f, -0.625f, ChaosStructureSlot.WoodCrate);
        Add(0.75f, 0.375f, 0.50f, 2.00f, 1.375f, 1.75f, ChaosStructureSlot.WoodCrate);

        return ([.. boxes], origin + new Vector3(0f, 1.25f, 0f));
    }

    /// <summary>Exact integer-preserving 90-degree rotation around +Y (yaw increases by +quarterTurns * PI/2).</summary>
    internal static Vector3 RotateQuarter(Vector3 local, int quarterTurns) => (((quarterTurns % 4) + 4) % 4) switch
    {
        1 => new(-local.Z, local.Y, local.X),
        2 => new(-local.X, local.Y, -local.Z),
        3 => new(local.Z, local.Y, -local.X),
        _ => local,
    };

    /// <summary>Rotates a local (min, max) box by quarter turns and translates it to global world space.</summary>
    internal static (Vector3 Min, Vector3 Max) TransformBox(Vector3 localMin, Vector3 localMax, Vector3 origin, int quarterTurns)
    {
        Vector3 a = RotateQuarter(localMin, quarterTurns) + origin;
        Vector3 b = RotateQuarter(localMax, quarterTurns) + origin;
        return (Vector3.Min(a, b), Vector3.Max(a, b));
    }

    /// <summary>
    /// Batch-samples what <see cref="SampleAt"/> gives at the middle of each cube in a <paramref name="side"/>³ block
    /// (x first, then y, then z). Uses the spatial cell grid so empty areas (such as Winter Porte's quay) allocate
    /// nothing and return <see langword="null"/>, and dense streets iterate each overlapping box once instead of once per cube.
    /// </summary>
    internal uint[]? SampleBlock(int x0, int y0, int z0, int side, double pitch)
    {
        if (side <= 0) return null;
        double minX = (x0 + 0.5) * pitch;
        double maxX = (x0 + side - 0.5) * pitch;
        double minY = (y0 + 0.5) * pitch;
        double maxY = (y0 + side - 0.5) * pitch;
        double minZ = (z0 + 0.5) * pitch;
        double maxZ = (z0 + side - 0.5) * pitch;

        int minCx = Cell(minX), maxCx = Cell(maxX);
        int minCz = Cell(minZ), maxCz = Cell(maxZ);

        BoxSnapshot snap = boxSnapshot;
        List<int>? candidates = null;
        HashSet<int>? seen = null;
        bool multiCell = minCx != maxCx || minCz != maxCz;

        for (int cz = minCz; cz <= maxCz; cz++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            if (!snap.Grid.TryGetValue((cx, cz), out int[]? indices)) continue;
            for (int k = 0; k < indices.Length; k++)
            {
                int idx = indices[k];
                if (multiCell)
                {
                    seen ??= [];
                    if (!seen.Add(idx)) continue;
                }
                ref readonly ChaosStructureBox b = ref snap.Boxes[idx];
                if (b.Max.X < minX || b.Min.X > maxX || b.Max.Y < minY || b.Min.Y > maxY || b.Max.Z < minZ || b.Min.Z > maxZ)
                    continue;
                (candidates ??= []).Add(idx);
            }
        }

        bool hasSpans = false;
        if (spanGrid.Count > 0)
        {
            for (int cz = minCz; cz <= maxCz && !hasSpans; cz++)
            for (int cx = minCx; cx <= maxCx; cx++)
                if (spanGrid.ContainsKey((cx, cz))) { hasSpans = true; break; }
        }

        if (candidates is null && !hasSpans)
            return null;

        uint[] slots = new uint[side * side * side];
        if (candidates is not null)
        {
            if (multiCell && candidates.Count > 1)
                candidates.Sort();
            // The lowest-index box that holds a cube wins (matching SampleAt), so write highest index first.
            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                ref readonly ChaosStructureBox b = ref snap.Boxes[candidates[i]];
                (int ax, int bx) = Over(b.Min.X, b.Max.X, x0);
                if (ax > bx) continue;
                (int az, int bz) = Over(b.Min.Z, b.Max.Z, z0);
                if (az > bz) continue;
                (int ay, int by) = Over(b.Min.Y, b.Max.Y, y0);
                if (ay > by) continue;
                int spanLen = bx - ax + 1;
                for (int z = az; z <= bz; z++)
                {
                    int zBase = z * side;
                    for (int y = ay; y <= by; y++)
                        slots.AsSpan((zBase + y) * side + ax, spanLen).Fill(b.MaterialSlot);
                }
            }
        }

        if (hasSpans)
        {
            for (int z = 0; z < side; z++)
            {
                double wz = (z0 + z + 0.5) * pitch;
                int scz = Cell(wz);
                int zBase = z * side;
                for (int x = 0; x < side; x++)
                {
                    double wx = (x0 + x + 0.5) * pitch;
                    if (!spanGrid.TryGetValue((Cell(wx), scz), out int[]? over)) continue;
                    for (int y = 0; y < side; y++)
                    {
                        ref uint slot = ref slots[(zBase + y) * side + x];
                        if (slot != 0) continue;
                        double wy = (y0 + y + 0.5) * pitch;
                        for (int k = 0; k < over.Length; k++)
                        {
                            uint m = SampleSpan(bridgeSpans[over[k]], wx, wy, wz);
                            if (m != 0) { slot = m; break; }
                        }
                    }
                }
            }
        }

        return slots;

        (int, int) Over(double min, double max, int from) =>
            ((int)Math.Max(0, Math.Ceiling(min / pitch - 0.5) - from), (int)Math.Min(side - 1, Math.Floor(max / pitch - 0.5) - from));
    }

    /// <summary>Returns the structure material slot at global point (wx, wy, wz), or 0 if empty air.</summary>
    internal uint SampleAt(double wx, double wy, double wz)
    {
        (int cx, int cz) = (Cell(wx), Cell(wz));
        BoxSnapshot snap = boxSnapshot;
        if (snap.Grid.TryGetValue((cx, cz), out int[]? bIndices))
        {
            foreach (int i in bIndices)
            {
                ChaosStructureBox b = snap.Boxes[i];
                if (wx >= b.Min.X && wx <= b.Max.X && wy >= b.Min.Y && wy <= b.Max.Y && wz >= b.Min.Z && wz <= b.Max.Z)
                    return b.MaterialSlot;
            }
        }
        if (spanGrid.TryGetValue((cx, cz), out int[]? sIndices))
        {
            foreach (int i in sIndices)
            {
                uint m = SampleSpan(bridgeSpans[i], wx, wy, wz);
                if (m != 0) return m;
            }
        }
        return 0;
    }

    /// <summary>
    /// Whether any static charted town wall or building blocks a standing person at <c>(wx, footY, wz)</c>.
    /// Uses immutable <see cref="baseSnapshot"/> (never live dynamic boxes or bridge spans) so previews stay purely static.
    /// Overhead archway lintels starting above <paramref name="clearanceHeight"/> remain passable.
    /// </summary>
    internal bool HasStaticObstacleAt(double wx, double footY, double wz, double bodyRadius = 0.25, double clearanceHeight = 1.8)
    {
        BoxSnapshot snap = baseSnapshot;
        int minCx = Cell(wx - bodyRadius), maxCx = Cell(wx + bodyRadius);
        int minCz = Cell(wz - bodyRadius), maxCz = Cell(wz + bodyRadius);
        double bodyMinY = footY + 0.35;
        double bodyMaxY = footY + clearanceHeight;

        for (int cz = minCz; cz <= maxCz; cz++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            if (!snap.Grid.TryGetValue((cx, cz), out int[]? indices)) continue;
            for (int k = 0; k < indices.Length; k++)
            {
                ChaosStructureBox b = snap.Boxes[indices[k]];
                if (b.Max.Y <= bodyMinY || b.Min.Y >= bodyMaxY) continue;
                if (wx >= b.Min.X - bodyRadius && wx <= b.Max.X + bodyRadius
                    && wz >= b.Min.Z - bodyRadius && wz <= b.Max.Z + bodyRadius)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Exact horizontal segment-vs-AABB check against static charted town walls and buildings (<see cref="baseSnapshot"/>)
    /// so coarse probes (e.g. 4 m steps) can never step over thin 0.75 m curtain walls or timber backstops.
    /// </summary>
    internal bool StaticObstacleBlocksSegment(Vector3 from, Vector3 to, double bodyRadius = 0.25, double clearanceHeight = 1.8)
    {
        BoxSnapshot snap = baseSnapshot;
        double segMinX = Math.Min(from.X, to.X) - bodyRadius;
        double segMaxX = Math.Max(from.X, to.X) + bodyRadius;
        double segMinZ = Math.Min(from.Z, to.Z) - bodyRadius;
        double segMaxZ = Math.Max(from.Z, to.Z) + bodyRadius;
        int minCx = Cell(segMinX), maxCx = Cell(segMaxX);
        int minCz = Cell(segMinZ), maxCz = Cell(segMaxZ);

        double bodyMinY = Math.Min(from.Y, to.Y) + 0.35;
        double bodyMaxY = Math.Max(from.Y, to.Y) + clearanceHeight;
        double dx = (double)to.X - from.X;
        double dz = (double)to.Z - from.Z;

        for (int cz = minCz; cz <= maxCz; cz++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            if (!snap.Grid.TryGetValue((cx, cz), out int[]? indices)) continue;
            for (int k = 0; k < indices.Length; k++)
            {
                ChaosStructureBox b = snap.Boxes[indices[k]];
                if (b.Max.Y <= bodyMinY || b.Min.Y >= bodyMaxY) continue;
                if (SegmentIntersectsBoxXZ(
                    from.X, from.Z, dx, dz,
                    b.Min.X - bodyRadius, b.Max.X + bodyRadius,
                    b.Min.Z - bodyRadius, b.Max.Z + bodyRadius))
                    return true;
            }
        }
        return false;
    }

    private static bool SegmentIntersectsBoxXZ(
        double x0, double z0, double dx, double dz,
        double minX, double maxX, double minZ, double maxZ)
    {
        double tMin = 0.0, tMax = 1.0;

        if (Math.Abs(dx) < 1e-9)
        {
            if (x0 < minX || x0 > maxX) return false;
        }
        else
        {
            double inv = 1.0 / dx;
            double t1 = (minX - x0) * inv;
            double t2 = (maxX - x0) * inv;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = Math.Max(tMin, t1);
            tMax = Math.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        if (Math.Abs(dz) < 1e-9)
        {
            if (z0 < minZ || z0 > maxZ) return false;
        }
        else
        {
            double inv = 1.0 / dz;
            double t1 = (minZ - z0) * inv;
            double t2 = (maxZ - z0) * inv;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tMin = Math.Max(tMin, t1);
            tMax = Math.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        return true;
    }

    /// <summary>Collects all boxes and bridge spans overlapping a chunk's horizontal world bounds, plus their vertical extents.</summary>
    internal bool CollectForColumn(
        double minX, double maxX, double minZ, double maxZ,
        out List<ChaosStructureBox>? outBoxes,
        out List<ChaosBridgeSpan>? outSpans,
        out double minY,
        out double maxY)
    {
        outBoxes = null;
        outSpans = null;
        minY = double.PositiveInfinity;
        maxY = double.NegativeInfinity;

        int minCx = Cell(minX), maxCx = Cell(maxX);
        int minCz = Cell(minZ), maxCz = Cell(maxZ);
        HashSet<int>? seenBoxes = null;
        HashSet<int>? seenSpans = null;

        BoxSnapshot snap = boxSnapshot;
        for (int cz = minCz; cz <= maxCz; cz++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            if (snap.Grid.TryGetValue((cx, cz), out int[]? bList))
            {
                foreach (int idx in bList)
                {
                    if (!(seenBoxes ??= []).Add(idx)) continue;
                    ChaosStructureBox b = snap.Boxes[idx];
                    if (b.Max.X < minX || b.Min.X > maxX || b.Max.Z < minZ || b.Min.Z > maxZ) continue;
                    (outBoxes ??= []).Add(b);
                    if (b.Min.Y < minY) minY = b.Min.Y;
                    if (b.Max.Y > maxY) maxY = b.Max.Y;
                }
            }
            if (spanGrid.TryGetValue((cx, cz), out int[]? sList))
            {
                foreach (int idx in sList)
                {
                    if (!(seenSpans ??= []).Add(idx)) continue;
                    ChaosBridgeSpan s = bridgeSpans[idx];
                    double r = s.HalfWidth + 0.5;
                    if (Math.Max(s.X0, s.X1) + r < minX || Math.Min(s.X0, s.X1) - r > maxX
                        || Math.Max(s.Z0, s.Z1) + r < minZ || Math.Min(s.Z0, s.Z1) - r > maxZ)
                        continue;
                    (outSpans ??= []).Add(s);
                    double top = Math.Max(s.Y0, s.Y1) + s.ParapetHeight;
                    if (s.RiverbedMinY < minY) minY = s.RiverbedMinY;
                    if (top > maxY) maxY = top;
                }
            }
        }
        return outBoxes is not null || outSpans is not null;
    }

    /// <summary>Stamps overlapping town structures and hollow river bridges into a chunk column buffer (works for any ring cube size).</summary>
    internal static void StampColumn(
        List<ChaosStructureBox>? colBoxes,
        List<ChaosBridgeSpan>? colSpans,
        int colX,
        int colZ,
        int lowChunkY,
        int highChunkY,
        int chunkEdge,
        float voxelSize,
        float yBiasMetres,
        uint[] materials)
    {
        int chunkVolume = chunkEdge * chunkEdge * chunkEdge;
        double baseX = colX * (double)chunkEdge * voxelSize;
        double baseZ = colZ * (double)chunkEdge * voxelSize;
        int minVy = lowChunkY * chunkEdge;
        int maxVy = (highChunkY + 1) * chunkEdge - 1;

        if (colBoxes is not null)
        {
            foreach (ChaosStructureBox b in colBoxes)
            {
                int lx0 = Math.Max(0, (int)Math.Floor((b.Min.X - baseX) / voxelSize));
                int lx1 = Math.Min(chunkEdge - 1, (int)Math.Ceiling((b.Max.X - baseX) / voxelSize) - 1);
                int lz0 = Math.Max(0, (int)Math.Floor((b.Min.Z - baseZ) / voxelSize));
                int lz1 = Math.Min(chunkEdge - 1, (int)Math.Ceiling((b.Max.Z - baseZ) / voxelSize) - 1);
                int vy0 = Math.Max(minVy, (int)Math.Floor((b.Min.Y + yBiasMetres) / voxelSize));
                int vy1 = Math.Min(maxVy, (int)Math.Ceiling((b.Max.Y + yBiasMetres) / voxelSize) - 1);
                if (lx0 > lx1 || lz0 > lz1 || vy0 > vy1) continue;

                for (int vy = vy0; vy <= vy1; vy++)
                {
                    int cy = FloorDiv(vy, chunkEdge);
                    int ly = vy - cy * chunkEdge;
                    int cOff = (cy - lowChunkY) * chunkVolume;
                    for (int lz = lz0; lz <= lz1; lz++)
                    {
                        int zOff = cOff + lz * chunkEdge * chunkEdge + ly * chunkEdge;
                        for (int lx = lx0; lx <= lx1; lx++)
                            materials[zOff + lx] = b.MaterialSlot;
                    }
                }
            }
        }

        if (colSpans is not null)
        {
            foreach (ChaosBridgeSpan span in colSpans)
            {
                double r = span.HalfWidth + voxelSize * 0.5;
                int lx0 = Math.Max(0, (int)Math.Floor((Math.Min(span.X0, span.X1) - r - baseX) / voxelSize));
                int lx1 = Math.Min(chunkEdge - 1, (int)Math.Ceiling((Math.Max(span.X0, span.X1) + r - baseX) / voxelSize));
                int lz0 = Math.Max(0, (int)Math.Floor((Math.Min(span.Z0, span.Z1) - r - baseZ) / voxelSize));
                int lz1 = Math.Min(chunkEdge - 1, (int)Math.Ceiling((Math.Max(span.Z0, span.Z1) + r - baseZ) / voxelSize));
                int vy0 = Math.Max(minVy, (int)Math.Floor((span.RiverbedMinY + yBiasMetres) / voxelSize));
                int vy1 = Math.Min(maxVy, (int)Math.Ceiling((Math.Max(span.Y0, span.Y1) + span.ParapetHeight + yBiasMetres) / voxelSize));
                if (lx0 > lx1 || lz0 > lz1 || vy0 > vy1) continue;

                for (int lz = lz0; lz <= lz1; lz++)
                {
                    double wz = baseZ + (lz + 0.5) * voxelSize;
                    for (int lx = lx0; lx <= lx1; lx++)
                    {
                        double wx = baseX + (lx + 0.5) * voxelSize;
                        if (!TryProjectSpan(span, wx, wz, out double t, out double perp, out double segLen, out double deckY))
                            continue;

                        double thick = Math.Max(span.DeckThickness, voxelSize);
                        double deckBottom = deckY - thick;
                        bool onParapet = perp >= span.HalfWidth - Math.Max(span.ParapetWidth, voxelSize * 0.6);
                        bool onPier = (span.PierAtStart && t * segLen <= PierHalfLength)
                            || (span.PierAtEnd && (1.0 - t) * segLen <= PierHalfLength);

                        int localMinVy = Math.Max(vy0, (int)Math.Floor(((onPier ? span.RiverbedMinY : deckBottom) + yBiasMetres) / voxelSize));
                        int localMaxVy = Math.Min(vy1, (int)Math.Ceiling(((onParapet ? deckY + span.ParapetHeight : deckY) + yBiasMetres) / voxelSize) - 1);
                        for (int vy = localMinVy; vy <= localMaxVy; vy++)
                        {
                            double wy = (vy + 0.5) * voxelSize - yBiasMetres;
                            uint mat = 0;
                            if (wy <= deckY && wy >= deckBottom)
                                mat = (uint)ChaosTerrainMaterial.RoadCobble;
                            else if (onParapet && wy > deckY && wy <= deckY + span.ParapetHeight)
                                mat = ChaosStructureSlot.BridgeStone;
                            else if (onPier && wy < deckBottom && wy >= span.RiverbedMinY)
                                mat = ChaosStructureSlot.BridgeStone;

                            if (mat == 0) continue;
                            int cy = FloorDiv(vy, chunkEdge);
                            int ly = vy - cy * chunkEdge;
                            materials[(cy - lowChunkY) * chunkVolume + lz * chunkEdge * chunkEdge + ly * chunkEdge + lx] = mat;
                        }
                    }
                }
            }
        }
    }

    private static uint SampleSpan(in ChaosBridgeSpan span, double wx, double wy, double wz)
    {
        if (!TryProjectSpan(span, wx, wz, out double t, out double perp, out double segLen, out double deckY))
            return 0;
        double deckBottom = deckY - span.DeckThickness;
        if (wy <= deckY && wy >= deckBottom)
            return (uint)ChaosTerrainMaterial.RoadCobble;
        if (perp >= span.HalfWidth - span.ParapetWidth && wy > deckY && wy <= deckY + span.ParapetHeight)
            return ChaosStructureSlot.BridgeStone;
        bool onPier = (span.PierAtStart && t * segLen <= PierHalfLength)
            || (span.PierAtEnd && (1.0 - t) * segLen <= PierHalfLength);
        if (onPier && wy < deckBottom && wy >= span.RiverbedMinY)
            return ChaosStructureSlot.BridgeStone;
        return 0;
    }

    private static bool TryProjectSpan(in ChaosBridgeSpan span, double wx, double wz, out double t, out double perp, out double segLen, out double deckY)
    {
        double vx = span.X1 - span.X0, vz = span.Z1 - span.Z0;
        double lenSq = vx * vx + vz * vz;
        segLen = Math.Sqrt(lenSq);
        if (lenSq < 1e-9)
        {
            t = 0;
            perp = double.PositiveInfinity;
            deckY = span.Y0;
            return false;
        }
        double ux = vx / segLen, uz = vz / segLen;
        double rx = wx - span.X0, rz = wz - span.Z0;
        double along = rx * ux + rz * uz;
        // Only extend a small fixed miter past ends where another span of the SAME bridge meets; never project past outer bridge ends onto the road!
        double minAlong = span.HasPrevSpan ? -0.35 : 0.0;
        double maxAlong = span.HasNextSpan ? segLen + 0.35 : segLen;
        if (along < minAlong || along > maxAlong)
        {
            t = 0;
            perp = double.PositiveInfinity;
            deckY = span.Y0;
            return false;
        }
        // Measure perpendicular distance strictly sideways (never distance from endpoint), so parapets stay along sides only.
        perp = Math.Abs(-rx * uz + rz * ux);
        t = Math.Clamp(along / segLen, 0, 1);
        deckY = span.Y0 + (span.Y1 - span.Y0) * t;
        return perp <= span.HalfWidth;
    }

    private static void AppendRedgate(List<ChaosStructureBox> into, Vector3 origin, int q)
    {
        const float townWall = 3.25f;

        void Add(Vector3 min, Vector3 max, uint mat)
        {
            (Vector3 wMin, Vector3 wMax) = TransformBox(min, max, origin, q);
            into.Add(new ChaosStructureBox(wMin, wMax, mat));
        }

        // West curtain wall with 6 m wide West Gate archway at z in [-3, 3] (gate leaf itself stays a Thing!).
        Add(new(-20.375f, 0, -20.375f), new(-19.625f, townWall, -3), ChaosStructureSlot.StoneMasonry);
        Add(new(-20.375f, 0, 3), new(-19.625f, townWall, 20.375f), ChaosStructureSlot.StoneMasonry);
        Add(new(-20.375f, 2.75f, -3), new(-19.625f, townWall + 0.5f, 3), ChaosStructureSlot.StoneMasonry);
        // Gatehouse flanking buttresses for silhouette readability from the valley road.
        Add(new(-20.75f, 0, -4.0f), new(-19.25f, townWall + 0.75f, -3.0f), ChaosStructureSlot.StoneMasonry);
        Add(new(-20.75f, 0, 3.0f), new(-19.25f, townWall + 0.75f, 4.0f), ChaosStructureSlot.StoneMasonry);

        // North curtain wall with 6 m North Road arch at x in [-3, 3] and timber backstop.
        Add(new(-20, 0, -20.375f), new(-3, townWall, -19.625f), ChaosStructureSlot.StoneMasonry);
        Add(new(3, 0, -20.375f), new(20, townWall, -19.625f), ChaosStructureSlot.StoneMasonry);
        Add(new(-3, 2.75f, -20.375f), new(3, townWall + 0.375f, -19.625f), ChaosStructureSlot.StoneMasonry);
        Add(new(-3.25f, 0, -20.625f), new(3.25f, 2.75f, -20.25f), ChaosStructureSlot.TimberBeam);

        // East and south curtain walls.
        Add(new(19.625f, 0, -20.375f), new(20.375f, townWall, 20.375f), ChaosStructureSlot.StoneMasonry);
        Add(new(-20, 0, 19.625f), new(20, townWall, 20.375f), ChaosStructureSlot.StoneMasonry);

        // Battlement merlons around the curtain wall crest (every 2 m).
        for (float p = -19; p <= 19; p += 2f)
        {
            if (p < -4 || p > 4)
                Add(new(-20.375f, townWall, p - 0.5f), new(-19.625f, townWall + 0.5f, p + 0.5f), ChaosStructureSlot.StoneMasonry);
            Add(new(19.625f, townWall, p - 0.5f), new(20.375f, townWall + 0.5f, p + 0.5f), ChaosStructureSlot.StoneMasonry);
            if (p < -3.5f || p > 3.5f)
                Add(new(p - 0.5f, townWall, -20.375f), new(p + 0.5f, townWall + 0.5f, -19.625f), ChaosStructureSlot.StoneMasonry);
            Add(new(p - 0.5f, townWall, 19.625f), new(p + 0.5f, townWall + 0.5f, 20.375f), ChaosStructureSlot.StoneMasonry);
        }

        // Redgate Granary loaded from content/buildings/redgate_granary.json (exact 12.5 cm cube parity, bin stays a Thing).
        ChaosBuilding granary = ChaosBuildingLibrary.Default.Get("redgate_granary");
        ChaosBuildingPalette redgatePalette = ChaosBuildingLibrary.Default.Palettes.GetOrDefault(granary.Meta.DefaultPalette);
        into.AddRange(granary.ToBoxes(new Vector3(5.75f, 0f, -9.25f), origin, q, redgatePalette));

        // Watchhouse exterior block on the south side of the square (interior stays Apart behind watchhouse-door).
        Add(new(-14, 0, 10), new(-6, 3.625f, 17), ChaosStructureSlot.BrickWall);
        Add(new(-14.25f, 3.625f, 9.75f), new(-5.75f, 4.0f, 17.25f), ChaosStructureSlot.SlateRoof);
        Add(new(-13.25f, 4.0f, 10.75f), new(-6.75f, 4.5f, 16.25f), ChaosStructureSlot.SlateRoof);

        // Market well / stone plinth in the middle of the square.
        Add(new(-4.875f, 0, -4.875f), new(-3.125f, 1.0f, -3.125f), ChaosStructureSlot.StoneMasonry);
    }

    internal static IEnumerable<ChaosStructureBox> LoadingDoor(Vector3 origin, int turns)
    {
        ChaosStructureBox Part(Vector3 min, Vector3 max, uint slot)
        {
            var box = TransformBox(min, max, origin, turns);
            return new(box.Min, box.Max, slot);
        }

        yield return Part(new(6, 0, -3), new(6.25f, 2.375f, -1.25f), ChaosStructureSlot.DoorOak);
        foreach (float height in new[] { .25f, 1.875f })
            yield return Part(new(5.875f, height, -3), new(6, height + .125f, -1.25f), ChaosStructureSlot.TimberBeam);
        yield return Part(new(5.875f, 1.125f, -1.5f), new(6, 1.25f, -1.375f), ChaosStructureSlot.IronTrim);
    }

    private static void AppendNorthbank(List<ChaosStructureBox> into, Vector3 origin, int q)
    {
        const float wall = 0.375f;

        void Add(Vector3 min, Vector3 max, uint mat)
        {
            (Vector3 wMin, Vector3 wMax) = TransformBox(min, max, origin, q);
            into.Add(new ChaosStructureBox(wMin, wMax, mat));
        }

        // Low stone quay parapet along the north waterfront.
        Add(new(-16, 0, -14.5f), new(16, 1.0f, -14), ChaosStructureSlot.StoneMasonry);
        // West, east, and south yard walls with a 6 m open road arch at x in [-3, 3] facing the routed road.
        Add(new(-16.5f, 0, -14), new(-16, 2.875f, 14), ChaosStructureSlot.StoneMasonry);
        Add(new(16, 0, -14), new(16.5f, 2.875f, 14), ChaosStructureSlot.StoneMasonry);
        Add(new(-16, 0, 14), new(-3, 2.875f, 14.5f), ChaosStructureSlot.StoneMasonry);
        Add(new(3, 0, 14), new(16, 2.875f, 14.5f), ChaosStructureSlot.StoneMasonry);
        Add(new(-3, 2.75f, 14), new(3, 3.25f, 14.5f), ChaosStructureSlot.TimberBeam);

        // The north leaf of the loading door is shut. Keep the other side
        // of the four-metre opening clear for passage.
        into.AddRange(LoadingDoor(origin, q));
        // Guild depot warehouse on the east side.
        Add(new(6, 0, -8), new(6 + wall, 3.25f, -3), ChaosStructureSlot.TimberBeam);
        Add(new(6, 0, 1), new(6 + wall, 3.25f, 6), ChaosStructureSlot.TimberBeam);
        Add(new(6, 2.375f, -3), new(6 + wall, 3.25f, 1), ChaosStructureSlot.TimberBeam);
        Add(new(6 + wall, 0, -8), new(14, 3.25f, -8 + wall), ChaosStructureSlot.TimberBeam);
        Add(new(6 + wall, 0, 6 - wall), new(14, 3.25f, 6), ChaosStructureSlot.TimberBeam);
        Add(new(14 - wall, 0, -8 + wall), new(14, 3.25f, 6 - wall), ChaosStructureSlot.TimberBeam);
        Add(new(5.75f, 3.25f, -8.25f), new(14.25f, 3.625f, 6.25f), ChaosStructureSlot.SlateRoof);

        // Stacked trade crates by the wharf.
        Add(new(-11, 0, -11), new(-8.5f, 1.25f, -9.125f), ChaosStructureSlot.WoodCrate);
        Add(new(-7.875f, 0, -11.375f), new(-6.125f, 0.875f, -9.75f), ChaosStructureSlot.WoodCrate);
    }

    private static Dictionary<(int X, int Z), int[]> IndexBoxes(ChaosStructureBox[] items)
    {
        Dictionary<(int X, int Z), List<int>> cells = [];
        for (int i = 0; i < items.Length; i++)
        {
            ChaosStructureBox b = items[i];
            for (int cz = Cell(b.Min.Z); cz <= Cell(b.Max.Z); cz++)
            for (int cx = Cell(b.Min.X); cx <= Cell(b.Max.X); cx++)
                (cells.TryGetValue((cx, cz), out List<int>? list) ? list : cells[(cx, cz)] = []).Add(i);
        }
        return cells.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());
    }

    private static Dictionary<(int X, int Z), int[]> IndexSpans(ChaosBridgeSpan[] items)
    {
        Dictionary<(int X, int Z), List<int>> cells = [];
        for (int i = 0; i < items.Length; i++)
        {
            ChaosBridgeSpan s = items[i];
            double r = s.HalfWidth + 1.0;
            for (int cz = Cell(Math.Min(s.Z0, s.Z1) - r); cz <= Cell(Math.Max(s.Z0, s.Z1) + r); cz++)
            for (int cx = Cell(Math.Min(s.X0, s.X1) - r); cx <= Cell(Math.Max(s.X0, s.X1) + r); cx++)
                (cells.TryGetValue((cx, cz), out List<int>? list) ? list : cells[(cx, cz)] = []).Add(i);
        }
        return cells.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());
    }

    private static int Cell(double metres) => (int)Math.Floor(metres / CellMetres);

    private static int FloorDiv(int value, int divisor)
    {
        int q = value / divisor;
        int r = value % divisor;
        return r < 0 ? q - 1 : q;
    }
}
