using System.Globalization;
using System.Numerics;
using Chaos.Land;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.World;

/// <summary>
/// Read-only coarse <see cref="IOpenGround"/> view over a <see cref="ChaosLand"/> valley for <see cref="FieldNetwork"/>.
/// Uses strictly static charted terrain, town walls/buildings, and bridge geometry (never reading live voxel edits,
/// bridge destruction, or unseen gate closures so previews never leak hidden state).
/// Bridges are exposed both as surface <c>Layer = 1</c> over the channel/banks and as dry-bank <see cref="FieldCrossing"/>
/// entries checked by <see cref="IFieldRoutePolicy.KnownMayCross"/> in previews and <see cref="ITravelRules.MayPass"/>
/// during live travel. Redgate's West Gate archway is represented as a numbered <see cref="FieldArea"/> (<see cref="WestGateAreaId"/>)
/// so unknown shut gates never leak into previews yet stop live travel right at the gate.
/// </summary>
internal sealed class ChaosOpenGround : IOpenGround
{
    internal const string BridgeCrossingPrefix = "field-bridge-";
    internal const ulong WestGateAreaId = 1UL;
    internal const float ValleyHalfExtent = 4096f;
    internal const double DefaultCellSize = 64.0;
    internal const double DefaultLocalCheckStep = 2.0;

    private readonly ChaosLand land;
    private readonly WalkedGround walked;
    private readonly ChaosStructures structures;
    private readonly IReadOnlyList<FieldCrossing> crossings;
    private readonly IReadOnlyList<FieldArea> areas;
    private readonly Vector3 redgateOrigin;
    private readonly int redgateQuarterTurns;
    private readonly Vector3 redgateWestGateInside;
    private readonly Vector3 redgateWestGateOutside;
    private readonly double cellSize;
    private readonly double localCheckStep;

    // 1D strip cache filled via WalkedGround.Fill (reusing WalkedGround's internal Reader.ForPatch)
    // so axis-aligned CoarseEngineGrid spokes & cardinal edges produce bit-for-bit identical results
    // much faster than unbatched single-point WalkedGround.At calls.
    private const int MaxStripBatchLength = 30;
    private const int SpokeStripBatchLength = 11;
    private readonly object stripLock = new();
    private double lastSampleX = double.NaN;
    private double lastSampleZ = double.NaN;
    private bool stripActive;
    private bool stripHorizontal;
    private double stripFixed;
    private double stripOrigin;
    private double stripStep;
    private int stripCount;
    private readonly WalkedSpot[] stripSpots = new WalkedSpot[MaxStripBatchLength];

    internal ChaosOpenGround(
        ChaosLand land,
        ChaosValleyLayout layout,
        Vector2? min = null,
        Vector2? max = null,
        double cellSize = DefaultCellSize,
        double? localCheckStep = null)
    {
        ArgumentNullException.ThrowIfNull(land);
        ArgumentNullException.ThrowIfNull(layout);
        this.land = land;
        walked = land.Ground;
        structures = land.Structures;
        redgateOrigin = layout.RedgateOrigin;
        redgateQuarterTurns = layout.RedgateQuarterTurns;
        Min = min ?? new Vector2(-ValleyHalfExtent, -ValleyHalfExtent);
        Max = max ?? new Vector2(ValleyHalfExtent, ValleyHalfExtent);
        this.cellSize = cellSize;
        this.localCheckStep = localCheckStep ?? DefaultLocalCheckStep;
        crossings = BuildBridgeCrossings(layout, Min, Max);
        areas = BuildGateAreas(layout, Min, Max, out redgateWestGateInside, out redgateWestGateOutside);
    }

    public string Place => ChaosMap.Valley;
    public Vector2 Min { get; }
    public Vector2 Max { get; }
    public double CellSize => cellSize;
    public double LocalCheckStep => localCheckStep;
    public ulong Revision => 0;
    public IReadOnlyList<FieldCrossing> Crossings => crossings;
    public IReadOnlyList<FieldArea> Areas => areas;

    /// <summary>Clear point inside Redgate just east of the West Gate arch, for routing out of the walled square via <see cref="FieldNetwork.RoutesVia"/>.</summary>
    internal Vector3 RedgateWestGateInside => redgateWestGateInside;

    /// <summary>Clear point outside Redgate just west of the West Gate arch, for routing in/out of the walled square via <see cref="FieldNetwork.RoutesVia"/>.</summary>
    internal Vector3 RedgateWestGateOutside => redgateWestGateOutside;

    /// <summary>Whether <paramref name="worldPoint"/> lies inside Redgate's 40 m × 40 m curtain-wall enclosure.</summary>
    internal bool IsInsideRedgateWalls(Vector3 worldPoint)
    {
        Vector3 rel = worldPoint - redgateOrigin;
        Vector3 local = ChaosStructures.RotateQuarter(rel, (4 - (redgateQuarterTurns & 3)) & 3);
        return local.X > -19.5f && local.X < 19.5f && local.Z > -19.5f && local.Z < 19.5f;
    }

    internal static string BridgeCrossingName(int bridgeIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"{BridgeCrossingPrefix}{bridgeIndex}");

    internal static bool TryParseBridgeCrossing(string name, out int bridgeIndex)
    {
        if (!string.IsNullOrEmpty(name)
            && name.StartsWith(BridgeCrossingPrefix, StringComparison.Ordinal)
            && int.TryParse(name.AsSpan(BridgeCrossingPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out bridgeIndex)
            && bridgeIndex > 0)
            return true;
        bridgeIndex = 0;
        return false;
    }

    public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
    {
        if (buffer.Length == 0) return 0;

        WalkedSpot spot = SampleWalkedSpot(x, z);
        bool wet = spot.Water != WaterKind.None;
        bool walled = !wet && structures.HasStaticObstacleAt(x, spot.Height, z);
        string groundKind;
        double groundCost = 1.0;
        string? whyNot = null;

        if (wet)
        {
            (groundKind, whyNot) = spot.Water switch
            {
                WaterKind.Sea => ("sea", "open sea"),
                WaterKind.Lake => ("lake", "deep lake water"),
                _ => ("river", "river water"),
            };
        }
        else if (walled)
        {
            groundKind = "wall";
            whyNot = "solid wall or building";
        }
        else if (spot.Road is not null && spot.RoadShare >= 0.5 && spot.Crossing is null)
        {
            groundKind = "road";
            groundCost = 1.0;
        }
        else if (spot.Place is not null && spot.PlaceShare >= 0.95)
        {
            groundKind = "settlement";
            groundCost = 1.0;
        }
        else
        {
            groundKind = "field";
            groundCost = 1.25;
        }

        int count = 0;
        buffer[count++] = new GroundSurface(
            Layer: 0,
            Elevation: (float)spot.Height,
            Kind: groundKind,
            Passable: !wet && !walled,
            CostFactor: groundCost,
            WhyNot: whyNot);

        // Emit bridge deck as its own elevated surface layer (Layer = 1) using static charted geometry only.
        if (count < buffer.Length
            && spot.Road is not null
            && spot.RoadShare >= 0.5
            && spot.Crossing is RoadCrossing crossing
            && land.TryGetBridgeIndex(crossing, out _))
        {
            float deckY = (float)ChaosVoxelPitch.Snap(
                ChaosLand.BridgeDeckElevation(crossing, x, z),
                ChaosVoxelPitch.Medium);
            buffer[count++] = new GroundSurface(
                Layer: 1,
                Elevation: deckY,
                Kind: "bridge",
                Passable: true,
                CostFactor: 1.0);
        }

        return count;
    }

    public bool AllowsLocalStep(in GroundPoint from, in GroundPoint to, out string? whyNot)
    {
        if (from.Layer == 0 && to.Layer == 0 && structures.StaticObstacleBlocksSegment(from.Feet, to.Feet))
        {
            whyNot = "blocked by town wall or building";
            return false;
        }
        whyNot = null;
        return true;
    }

    private static List<FieldCrossing> BuildBridgeCrossings(ChaosValleyLayout layout, Vector2 min, Vector2 max)
    {
        List<FieldCrossing> list = [];
        foreach (ChaosRoadBridge br in layout.AllRoadBridges.OrderBy(b => b.Index))
        {
            if (!layout.TravelNetwork.TryGetRoad(br.RoadName, out Road? road) || road is null)
                continue;
            double aAlong = Math.Clamp(br.StartAlong - 2.0, 0.0, road.Length);
            double bAlong = Math.Clamp(br.EndAlong + 2.0, 0.0, road.Length);
            Vector3 a = road.At(aAlong).Feet;
            Vector3 b = road.At(bAlong).Feet;
            Vector3 mid = new((float)br.X, (float)br.DeckY, (float)br.Z);

            if (!Inside(a, min, max) || !Inside(b, min, max))
                continue;

            list.Add(new FieldCrossing(
                name: BridgeCrossingName(br.Index),
                approachA: a,
                approachB: b,
                width: Math.Max(1.0, br.WidthMetres),
                layerA: 0,
                layerB: 0,
                midpoint: mid,
                crossingLayer: 1,
                kind: "bridge",
                costFactor: 1.0));
        }
        return list;
    }

    private static List<FieldArea> BuildGateAreas(
        ChaosValleyLayout layout,
        Vector2 min,
        Vector2 max,
        out Vector3 insideApproach,
        out Vector3 outsideApproach)
    {
        // Redgate West Gate arch sits at local x = -20, z in [-3, 3]; span 2.4 m (> 2 m local check step) so entry gates always catch it.
        (Vector3 gateMin, Vector3 gateMax) = ChaosStructures.TransformBox(
            new Vector3(-21.2f, -1.0f, -3.2f),
            new Vector3(-18.8f, 3.5f, 3.2f),
            layout.RedgateOrigin,
            layout.RedgateQuarterTurns);

        Vector3 inLocal = new(-15.5f, 0f, 0f);
        Vector3 outLocal = new(-25.5f, 0f, 0f);
        insideApproach = ChaosStructures.RotateQuarter(inLocal, layout.RedgateQuarterTurns) + layout.RedgateOrigin;
        outsideApproach = ChaosStructures.RotateQuarter(outLocal, layout.RedgateQuarterTurns) + layout.RedgateOrigin;
        insideApproach.Y = (float)layout.Land.Ground.HeightAt(insideApproach.X, insideApproach.Z);
        outsideApproach.Y = (float)layout.Land.Ground.HeightAt(outsideApproach.X, outsideApproach.Z);

        if (!Inside(insideApproach, min, max) || !Inside(outsideApproach, min, max))
            return [];

        return
        [
            new FieldArea(
                id: WestGateAreaId,
                min: gateMin,
                max: gateMax,
                closed: true,
                costFactor: 1.0,
                reason: "Redgate's West Gate was shut when you last saw it.",
                layer: 0),
        ];
    }

    private WalkedSpot SampleWalkedSpot(double x, double z)
    {
        lock (stripLock)
        {
            if (stripActive)
            {
                if (stripHorizontal && Math.Abs(z - stripFixed) < 1e-6)
                {
                    double fk = (x - stripOrigin) / stripStep;
                    int k = (int)Math.Round(fk);
                    if ((uint)k < (uint)stripCount && Math.Abs(fk - k) < 1e-4)
                    {
                        lastSampleX = x;
                        lastSampleZ = z;
                        return stripSpots[k];
                    }
                }
                else if (!stripHorizontal && Math.Abs(x - stripFixed) < 1e-6)
                {
                    double fk = (z - stripOrigin) / stripStep;
                    int k = (int)Math.Round(fk);
                    if ((uint)k < (uint)stripCount && Math.Abs(fk - k) < 1e-4)
                    {
                        lastSampleX = x;
                        lastSampleZ = z;
                        return stripSpots[k];
                    }
                }
            }

            if (double.IsFinite(lastSampleX))
            {
                double dx = Math.Abs(x - lastSampleX);
                double dz = Math.Abs(z - lastSampleZ);
                if (dz < 1e-6 && dx >= 0.25 && dx <= 8.0)
                {
                    bool forward = x > lastSampleX;
                    int count = dx < localCheckStep - 0.02 ? SpokeStripBatchLength : MaxStripBatchLength;
                    double origin = forward ? x : x - (count - 1) * dx;
                    walked.Fill(new GroundPatch(origin, z, dx, count, 1), stripSpots.AsSpan(0, count), slopes: false);
                    stripActive = true;
                    stripHorizontal = true;
                    stripFixed = z;
                    stripOrigin = origin;
                    stripStep = dx;
                    stripCount = count;
                    lastSampleX = x;
                    lastSampleZ = z;
                    return stripSpots[forward ? 0 : count - 1];
                }
                if (dx < 1e-6 && dz >= 0.25 && dz <= 8.0)
                {
                    bool forward = z > lastSampleZ;
                    int count = dz < localCheckStep - 0.02 ? SpokeStripBatchLength : MaxStripBatchLength;
                    double origin = forward ? z : z - (count - 1) * dz;
                    walked.Fill(new GroundPatch(x, origin, dz, 1, count), stripSpots.AsSpan(0, count), slopes: false);
                    stripActive = true;
                    stripHorizontal = false;
                    stripFixed = x;
                    stripOrigin = origin;
                    stripStep = dz;
                    stripCount = count;
                    lastSampleX = x;
                    lastSampleZ = z;
                    return stripSpots[forward ? 0 : count - 1];
                }
            }

            lastSampleX = x;
            lastSampleZ = z;
        }
        return walked.At(x, z, slope: false);
    }

    private static bool Inside(Vector3 p, Vector2 min, Vector2 max) =>
        p.X >= min.X && p.X <= max.X && p.Z >= min.Y && p.Z <= max.Y;
}
