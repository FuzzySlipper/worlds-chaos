using System.Numerics;
using Chaos.Land;

namespace Chaos.Dens;

internal enum DenPlacementTier : byte
{
    Preferred = 0,
    Fallback = 1,
}

/// <summary>One carved upper air crevice connecting a den's chamber ceiling to the hillside above.</summary>
internal readonly record struct DenAirVent(
    int Index,
    double LocalU,
    double LocalW,
    Vector3 ChamberCeilingWorld,
    Vector3 SurfaceMouthWorld,
    double Width,
    double Depth);

/// <summary>One watcher perch on the rocky brow or flank overlooking the den's approach.</summary>
internal readonly record struct DenPerch(
    string Role,
    double LocalU,
    double LocalW,
    Vector3 WorldFoot,
    float FacingYaw,
    float YawOffset);

/// <summary>Live runtime snapshot of a den's openings, edits, and geometry for debug commands and studio tooling.</summary>
internal sealed record DenInspectionSnapshot(
    string Id,
    string KindId,
    string Name,
    string FactionKind,
    bool Joinable,
    string PlacementTier,
    double AnchorX,
    double FloorY,
    double AnchorZ,
    float FacingOutwardYawDegrees,
    double NearestRoadDistance,
    Vector3 ApproachWorld,
    Vector3 MouthWorld,
    Vector3 ThroatMidWorld,
    Vector3 ChamberWorld,
    Vector3 CisternWorld,
    int PerchCount,
    int AirVentCount,
    bool MouthPassable,
    int OpenAirVents,
    int RecordedVoxelEditsInBounds,
    DenClearanceSpec Clearance,
    DenHouseholdSpec Household);

/// <summary>
/// One placed, reproducible, real-voxel living den in a <see cref="ChaosLand"/> country.
/// Evaluates its stratified rock brow/shell and subtractive cave carving (approach apron,
/// lower traffic mouth, curved fissure throat, vaulted nursery chamber, cistern, and paired
/// upper air crevices) directly into all three voxel rings before player edits are replayed.
/// </summary>
internal sealed class ChaosDen
{
    private readonly DenKindSpec spec;
    private readonly ResolvedDenMaterials mats;
    private readonly double exteriorApproachY;
    private readonly double chamberTopSurfaceY;
    private readonly double minWorldY;
    private readonly double maxWorldY;
    private readonly double cisternLocalU;
    private readonly double cisternLocalW;

    internal ChaosDen(
        string id,
        string displayName,
        DenKindSpec spec,
        DenPlacementTier tier,
        double anchorX,
        double floorY,
        double anchorZ,
        double forwardX,
        double forwardZ,
        double exteriorApproachY,
        double chamberTopSurfaceY,
        double nearestRoadDistance,
        Func<double, double, double> terrainHeightAt)
    {
        Id = id;
        DisplayName = displayName;
        this.spec = spec;
        mats = ResolvedDenMaterials.Resolve(spec.Materials);
        Tier = tier;
        AnchorX = anchorX;
        FloorY = floorY;
        AnchorZ = anchorZ;
        ForwardX = forwardX;
        ForwardZ = forwardZ;
        // Right vector = Forward rotated +90 deg around +Y: (-ForwardZ, ForwardX)
        RightX = -forwardZ;
        RightZ = forwardX;
        this.exteriorApproachY = exteriorApproachY;
        this.chamberTopSurfaceY = chamberTopSurfaceY;
        NearestRoadDistance = nearestRoadDistance;

        DenGeometrySpec g = spec.Geometry;
        double throatEnd = g.Throat.Length;
        double chamberCenterW = throatEnd + g.Chamber.Length * 0.5;
        double chamberCenterU = g.Throat.Bend;
        cisternLocalU = chamberCenterU + g.Chamber.Width * 0.24;
        cisternLocalW = chamberCenterW + g.Chamber.Length * 0.22;

        ApproachPoint = WorldFromLocal(0, exteriorApproachY - floorY, -g.ApproachLength + 0.75);
        MouthPoint = WorldFromLocal(0, 0, 0.25);
        double midW = throatEnd * 0.5;
        ThroatMidPoint = WorldFromLocal(ThroatCenterU(midW), 0, midW);
        ChamberPoint = WorldFromLocal(chamberCenterU, 0, chamberCenterW);
        CisternPoint = WorldFromLocal(cisternLocalU, 0, cisternLocalW);

        // Compute world bounding box over the full local footprint (approach + brow + throat + chamber + shell margin).
        double minU = Math.Min(-g.ApproachWidth * 0.5, chamberCenterU - g.Chamber.Width * 0.5) - g.ShellMargin - 1.5;
        double maxU = Math.Max(g.ApproachWidth * 0.5, chamberCenterU + g.Chamber.Width * 0.5) + g.ShellMargin + 1.5;
        foreach (DenPerchSpec p in g.Perches)
        {
            minU = Math.Min(minU, p.Across - 2.0);
            maxU = Math.Max(maxU, p.Across + 2.0);
        }
        double minW = -g.ApproachLength - 1.0;
        double maxW = throatEnd + g.Chamber.Length + g.ShellMargin + 1.5;

        double wxMin = double.PositiveInfinity, wxMax = double.NegativeInfinity;
        double wzMin = double.PositiveInfinity, wzMax = double.NegativeInfinity;
        ReadOnlySpan<(double u, double w)> corners =
        [
            (minU, minW), (maxU, minW), (minU, maxW), (maxU, maxW)
        ];
        foreach ((double u, double w) in corners)
        {
            Vector3 p = WorldFromLocal(u, 0, w);
            wxMin = Math.Min(wxMin, p.X);
            wxMax = Math.Max(wxMax, p.X);
            wzMin = Math.Min(wzMin, p.Z);
            wzMax = Math.Max(wzMax, p.Z);
        }

        // Compute upper air vents (paired crevices piercing the hillside above the nursery).
        List<DenAirVent> vents = [];
        double highestSurface = chamberTopSurfaceY;
        int ventCount = Math.Max(0, g.AirVents.Count);
        for (int i = 0; i < ventCount; i++)
        {
            double side = ventCount == 1 ? 0 : (i % 2 == 0 ? -1.0 : 1.0) * (1.0 + (i / 2) * 0.6);
            double vu = chamberCenterU + side * g.AirVents.LateralOffset;
            double vw = chamberCenterW + g.AirVents.ForwardBias;
            Vector3 ceilPos = WorldFromLocal(vu, g.Chamber.Height - 0.5, vw);
            double hillY = terrainHeightAt(ceilPos.X, ceilPos.Z);
            double shellTop = FloorY + g.Chamber.Height + g.MinRoofThickness + 0.75;
            double mouthY = ChaosVoxelPitch.Snap(Math.Max(hillY, shellTop), g.Pitch);
            highestSurface = Math.Max(highestSurface, mouthY + g.AirVents.RimHeight + 0.5);
            vents.Add(new DenAirVent(
                i,
                vu,
                vw,
                ceilPos,
                new Vector3(ceilPos.X, (float)mouthY, ceilPos.Z),
                g.AirVents.Width,
                g.AirVents.Depth));
        }
        AirVents = [.. vents];

        // Compute exterior brow/flank watcher perches (snapped to the stamped brow/terrain surface).
        float outwardYaw = MathF.Atan2((float)(-ForwardX), (float)(-ForwardZ));
        FacingOutwardYaw = outwardYaw;
        List<DenPerch> builtPerches = [];
        foreach (DenPerchSpec p in g.Perches)
        {
            Vector3 approx = WorldFromLocal(p.Across, 0, p.Depth);
            double hillY = terrainHeightAt(approx.X, approx.Z);
            double topY = TopShellElevationAt(p.Across, p.Depth, hillY);
            double footY = ChaosVoxelPitch.Snap(Math.Max(hillY, topY), g.Pitch);
            highestSurface = Math.Max(highestSurface, footY + 0.5);
            builtPerches.Add(new DenPerch(
                p.Role,
                p.Across,
                p.Depth,
                new Vector3(approx.X, (float)footY, approx.Z),
                outwardYaw + p.YawOffset,
                p.YawOffset));
        }
        Perches = [.. builtPerches];

        // Compute a smooth exterior return-path polyline from the rocky brow flank down to the approach apron.
        List<Vector3> ret = [];
        double sideSign = chamberCenterU >= 0 ? -1.0 : 1.0;
        double flankU = sideSign * (g.Mouth.Width * 0.5 + g.Mouth.JambFlare + 2.0);
        for (int s = 0; s <= 4; s++)
        {
            double t = s / 4.0;
            double rw = 2.0 * (1.0 - t) + (-g.ApproachLength + 0.75) * t;
            double ru = flankU * (1.0 - t);
            Vector3 wp = WorldFromLocal(ru, 0, rw);
            double hy = terrainHeightAt(wp.X, wp.Z);
            double topY = TopShellElevationAt(ru, rw, hy);
            ret.Add(new Vector3(wp.X, (float)ChaosVoxelPitch.Snap(Math.Max(hy, topY), g.Pitch), wp.Z));
        }
        ReturnPath = [.. ret];

        minWorldY = FloorY - Math.Max(2.0, g.Chamber.CisternDepth + 1.5);
        maxWorldY = Math.Max(highestSurface, FloorY + Math.Max(g.BrowHeight, g.Chamber.Height + g.MinRoofThickness)) + 1.5;

        WorldBoundsMin = new Vector3((float)wxMin, (float)minWorldY, (float)wzMin);
        WorldBoundsMax = new Vector3((float)wxMax, (float)maxWorldY, (float)wzMax);

        // Tree/grass clearing box covers the approach apron, lower mouth, rocky brow, and upper air vent mouths.
        double clearMinU = Math.Min(-g.ApproachWidth * 0.6, minU + 1.0);
        double clearMaxU = Math.Max(g.ApproachWidth * 0.6, maxU - 1.0);
        double clearMinW = -g.ApproachLength - 1.5;
        double clearMaxW = throatEnd + g.Chamber.Length + 2.0;
        double txMin = double.PositiveInfinity, txMax = double.NegativeInfinity;
        double tzMin = double.PositiveInfinity, tzMax = double.NegativeInfinity;
        ReadOnlySpan<(double u, double w)> clearCorners =
        [
            (clearMinU, clearMinW), (clearMaxU, clearMinW), (clearMinU, clearMaxW), (clearMaxU, clearMaxW)
        ];
        foreach ((double u, double w) in clearCorners)
        {
            Vector3 p = WorldFromLocal(u, 0, w);
            txMin = Math.Min(txMin, p.X);
            txMax = Math.Max(txMax, p.X);
            tzMin = Math.Min(tzMin, p.Z);
            tzMax = Math.Max(tzMax, p.Z);
        }
        TreeExclusionMin = new Vector3((float)txMin, (float)minWorldY, (float)tzMin);
        TreeExclusionMax = new Vector3((float)txMax, (float)maxWorldY, (float)tzMax);
    }

    internal string Id { get; }
    internal string DisplayName { get; }
    internal DenKindSpec Spec => spec;
    internal DenPlacementTier Tier { get; }
    internal double AnchorX { get; }
    internal double FloorY { get; }
    internal double AnchorZ { get; }
    internal double ForwardX { get; }
    internal double ForwardZ { get; }
    internal double RightX { get; }
    internal double RightZ { get; }
    internal float FacingOutwardYaw { get; }
    internal double NearestRoadDistance { get; }

    internal Vector3 ApproachPoint { get; }
    internal Vector3 MouthPoint { get; }
    internal Vector3 ThroatMidPoint { get; }
    internal Vector3 ChamberPoint { get; }
    internal Vector3 CisternPoint { get; }
    internal DenAirVent[] AirVents { get; }
    internal DenPerch[] Perches { get; }
    internal Vector3[] ReturnPath { get; }

    internal Vector3 WorldBoundsMin { get; }
    internal Vector3 WorldBoundsMax { get; }
    internal Vector3 TreeExclusionMin { get; }
    internal Vector3 TreeExclusionMax { get; }

    internal Vector3 WorldFromLocal(double u, double v, double w) => new(
        (float)(AnchorX + RightX * u + ForwardX * w),
        (float)(FloorY + v),
        (float)(AnchorZ + RightZ * u + ForwardZ * w));

    internal void LocalFromWorld(double wx, double wz, out double u, out double w)
    {
        double dx = wx - AnchorX;
        double dz = wz - AnchorZ;
        u = dx * RightX + dz * RightZ;
        w = dx * ForwardX + dz * ForwardZ;
    }

    internal bool OverlapsXZ(double minX, double maxX, double minZ, double maxZ) =>
        WorldBoundsMax.X >= minX && WorldBoundsMin.X <= maxX
        && WorldBoundsMax.Z >= minZ && WorldBoundsMin.Z <= maxZ;

    internal bool ExcludesTree(double wx, double wz) =>
        wx >= TreeExclusionMin.X && wx <= TreeExclusionMax.X
        && wz >= TreeExclusionMin.Z && wz <= TreeExclusionMax.Z;

    /// <summary>Ordered walk waypoints from exterior approach -> mouth -> curved throat -> deep chamber (at <c>FloorY</c> / approach ramp).</summary>
    internal Vector3[] InteriorSpineWaypoints()
    {
        DenGeometrySpec g = spec.Geometry;
        double tLen = g.Throat.Length;
        return
        [
            ApproachPoint,
            WorldFromLocal(0, (exteriorApproachY - FloorY) * 0.45, -g.ApproachLength * 0.45),
            MouthPoint,
            WorldFromLocal(ThroatCenterU(tLen * 0.35), 0, tLen * 0.35),
            WorldFromLocal(ThroatCenterU(tLen * 0.72), 0, tLen * 0.72),
            WorldFromLocal(g.Throat.Bend, 0, tLen + 1.0),
            ChamberPoint,
        ];
    }

    /// <summary>Evaluates the live passability of the lower mouth, each upper air crevice, and persistent voxel edits inside this den.</summary>
    internal DenInspectionSnapshot InspectRuntime(ChaosLand land)
    {
        float pitch = spec.Geometry.Pitch;
        // Check lower mouth passability across central 1.25 m × 2.5 m doorway band against player/land edits.
        bool mouthPassable = IsPassableBox(land, 0, 0.25, 0.25, 1.25, 2.5, 0.5);
        int openVents = 0;
        foreach (DenAirVent vent in AirVents)
        {
            if (IsVentClear(land, vent)) openVents++;
        }
        int edits = land.CountVoxelEditsInBounds(
            WorldBoundsMin.X, WorldBoundsMax.X,
            WorldBoundsMin.Y, WorldBoundsMax.Y,
            WorldBoundsMin.Z, WorldBoundsMax.Z);

        return new DenInspectionSnapshot(
            Id: Id,
            KindId: spec.Id,
            Name: DisplayName,
            FactionKind: spec.FactionKind,
            Joinable: spec.Joinable,
            PlacementTier: Tier.ToString(),
            AnchorX: AnchorX,
            FloorY: FloorY,
            AnchorZ: AnchorZ,
            FacingOutwardYawDegrees: FacingOutwardYaw * (180f / MathF.PI),
            NearestRoadDistance: NearestRoadDistance,
            ApproachWorld: ApproachPoint,
            MouthWorld: MouthPoint,
            ThroatMidWorld: ThroatMidPoint,
            ChamberWorld: ChamberPoint,
            CisternWorld: CisternPoint,
            PerchCount: Perches.Length,
            AirVentCount: AirVents.Length,
            MouthPassable: mouthPassable,
            OpenAirVents: openVents,
            RecordedVoxelEditsInBounds: edits,
            Clearance: spec.Clearance,
            Household: spec.Household);

        bool IsPassableBox(ChaosLand l, double uCenter, double vBottom, double wCenter, double width, double height, double depth)
        {
            int stepsU = Math.Max(1, (int)Math.Ceiling(width / 0.25));
            int stepsV = Math.Max(1, (int)Math.Ceiling(height / 0.25));
            for (int iv = 0; iv <= stepsV; iv++)
            for (int iu = 0; iu <= stepsU; iu++)
            {
                double u = uCenter + ((double)iu / stepsU - 0.5) * width;
                double v = vBottom + ((double)iv / stepsV) * height;
                Vector3 wp = WorldFromLocal(u, v, wCenter);
                int vx = (int)Math.Floor(wp.X / pitch);
                int vy = (int)Math.Floor(wp.Y / pitch);
                int vz = (int)Math.Floor(wp.Z / pitch);
                if (l.TryGetVoxelEdit(vx, vy, vz, out ushort edited))
                {
                    if (edited != 0) return false;
                }
            }
            return true;
        }

        bool IsVentClear(ChaosLand l, DenAirVent vent)
        {
            double y0 = vent.ChamberCeilingWorld.Y;
            double y1 = vent.SurfaceMouthWorld.Y;
            for (double wy = y0; wy <= y1; wy += pitch * 2)
            {
                int vx = (int)Math.Floor(vent.ChamberCeilingWorld.X / pitch);
                int vy = (int)Math.Floor(wy / pitch);
                int vz = (int)Math.Floor(vent.ChamberCeilingWorld.Z / pitch);
                if (l.TryGetVoxelEdit(vx, vy, vz, out ushort edited) && edited != 0)
                    return false;
            }
            return true;
        }
    }

    /// <summary>Stamps this den's stratified rock brow/walls/floor and carves its hollow cave interior into one chunk column.</summary>
    internal void StampChunk(
        int colX,
        int colZ,
        int cy,
        int chunkEdge,
        float voxelSize,
        float yBiasMetres,
        uint[] materials)
    {
        double baseX = colX * (double)chunkEdge * voxelSize;
        double baseZ = colZ * (double)chunkEdge * voxelSize;
        int chunkBaseY = cy * chunkEdge;

        // Quick horizontal AABB reject against this chunk.
        double chunkMaxX = baseX + chunkEdge * voxelSize;
        double chunkMaxZ = baseZ + chunkEdge * voxelSize;
        if (!OverlapsXZ(baseX, chunkMaxX, baseZ, chunkMaxZ)) return;

        int lx0 = Math.Max(0, (int)Math.Floor((WorldBoundsMin.X - baseX) / voxelSize));
        int lx1 = Math.Min(chunkEdge - 1, (int)Math.Ceiling((WorldBoundsMax.X - baseX) / voxelSize));
        int lz0 = Math.Max(0, (int)Math.Floor((WorldBoundsMin.Z - baseZ) / voxelSize));
        int lz1 = Math.Min(chunkEdge - 1, (int)Math.Ceiling((WorldBoundsMax.Z - baseZ) / voxelSize));
        if (lx0 > lx1 || lz0 > lz1) return;

        for (int lz = lz0; lz <= lz1; lz++)
        {
            double wz = baseZ + (lz + 0.5) * voxelSize;
            int zBase = lz * chunkEdge * chunkEdge;
            for (int lx = lx0; lx <= lx1; lx++)
            {
                double wx = baseX + (lx + 0.5) * voxelSize;
                LocalFromWorld(wx, wz, out double u, out double w);
                ColumnProfile prof = EvaluateColumn(u, w);
                if (!prof.AffectsColumn) continue;

                for (int ly = 0; ly < chunkEdge; ly++)
                {
                    double wy = (chunkBaseY + ly + 0.5) * voxelSize - yBiasMetres;
                    double v = wy - FloorY;
                    int cellIdx = zBase + ly * chunkEdge + lx;

                    // 1. Subtractive cave voids (approach cut, lower mouth, curved throat, vaulted chamber, air crevices).
                    if (prof.HasVoid && v >= prof.VoidBottomV && v <= prof.VoidTopV)
                    {
                        materials[cellIdx] = 0;
                        continue;
                    }
                    if (prof.HasVent && v >= prof.VentBottomV && v <= prof.VentTopV)
                    {
                        materials[cellIdx] = 0;
                        continue;
                    }

                    // 2. Cistern recessed water / basin inside the chamber floor.
                    if (prof.HasCistern)
                    {
                        if (v >= prof.CisternWaterTopV && v < 0)
                        {
                            materials[cellIdx] = 0;
                            continue;
                        }
                        if (v >= prof.CisternFloorV && v < prof.CisternWaterTopV)
                        {
                            materials[cellIdx] = mats.CisternFill;
                            continue;
                        }
                    }

                    // 3. Solid standable floor slab beneath approach ramp, mouth, throat, and chamber.
                    if (prof.HasFloorFill && v <= prof.FloorFillTopV && v >= prof.FloorFillBottomV)
                    {
                        materials[cellIdx] = v >= prof.FloorFillTopV - 0.35 ? mats.FloorRock : mats.InteriorRock;
                        continue;
                    }

                    // 4. Additive stratified rock brow / cave shell / air vent rim collar.
                    if (prof.HasShell && v >= prof.ShellBottomV && v <= prof.ShellTopV)
                    {
                        materials[cellIdx] = SelectRockSlot(u, v, w, prof.IsInteriorWall);
                    }
                }
            }
        }
    }

    internal double ThroatCenterU(double w)
    {
        double t = SmoothStep(0, spec.Geometry.Throat.Length, w);
        return spec.Geometry.Throat.Bend * t;
    }

    private double TopShellElevationAt(double u, double w, double terrainY)
    {
        ColumnProfile prof = EvaluateColumn(u, w);
        if (!prof.HasShell) return terrainY;
        return Math.Max(terrainY, FloorY + prof.ShellTopV);
    }

    private uint SelectRockSlot(double u, double v, double w, bool interior)
    {
        if (interior) return mats.InteriorRock;
        double bed = 0.28 * Math.Sin(u * 0.72 + w * 0.45) + 0.16 * Math.Sin(u * 1.9 - w * 0.9);
        int layer = (int)Math.Floor((v + 0.11 * u + bed) / 0.55);
        int mod = ((layer % 7) + 7) % 7;
        return mod switch
        {
            2 => mats.SeamRock,
            5 => mats.HardRock,
            _ => mats.OuterRock,
        };
    }

    private struct ColumnProfile
    {
        internal bool AffectsColumn;
        internal bool HasShell;
        internal bool IsInteriorWall;
        internal double ShellBottomV;
        internal double ShellTopV;
        internal bool HasFloorFill;
        internal double FloorFillBottomV;
        internal double FloorFillTopV;
        internal bool HasVoid;
        internal double VoidBottomV;
        internal double VoidTopV;
        internal bool HasVent;
        internal double VentBottomV;
        internal double VentTopV;
        internal bool HasCistern;
        internal double CisternFloorV;
        internal double CisternWaterTopV;
    }

    private ColumnProfile EvaluateColumn(double u, double w)
    {
        DenGeometrySpec g = spec.Geometry;
        double throatLen = g.Throat.Length;
        double chamberStartW = throatLen;
        double chamberEndW = throatLen + g.Chamber.Length;
        double chamberCenterW = chamberStartW + g.Chamber.Length * 0.5;
        double chamberCenterU = g.Throat.Bend;
        double bed = 0.18 * Math.Sin(u * 0.85 + w * 0.55) + 0.10 * Math.Cos(u * 1.7 - w * 0.8);

        ColumnProfile prof = default;

        // A. Approach apron & smoothly graded entry ramp in front of the mouth: w in [-approachLength .. 0].
        if (w >= -g.ApproachLength && w <= 0.125)
        {
            double t = Math.Clamp((w + g.ApproachLength) / g.ApproachLength, 0, 1); // 0 at outer edge -> 1 at mouth
            double rampV = (exteriorApproachY - FloorY) * (1.0 - t);
            double apronHalfW = g.ApproachWidth * 0.5 * (1.0 - t * 0.15);
            double mouthHalfW = g.Mouth.Width * 0.5 + g.Mouth.JambFlare * (1.0 - Math.Clamp(w + 1.5, 0, 1.5) / 1.5) * 0.5;
            double cutHalfW = Math.Max(apronHalfW, mouthHalfW);
            double absU = Math.Abs(u);

            if (absU <= cutHalfW)
            {
                prof.AffectsColumn = true;
                prof.HasFloorFill = true;
                prof.FloorFillBottomV = -1.75;
                prof.FloorFillTopV = rampV;

                // Clear overhanging terrain above the approach floor up to the brow overhang.
                double clearTopV = w < -g.BrowOverhang
                    ? Math.Max(rampV + g.Mouth.Height + 6.0, 12.0)
                    : Math.Max(rampV + g.Mouth.Height, g.Mouth.Height);
                // Under the brow overhang (w in [-browOverhang .. 0]), taper ceiling cleanly at the jamb sides.
                if (w >= -g.BrowOverhang && absU > g.Mouth.Width * 0.5 - 0.25)
                {
                    double edgeT = Math.Clamp((absU - (g.Mouth.Width * 0.5 - 0.25)) / Math.Max(0.25, cutHalfW - (g.Mouth.Width * 0.5 - 0.25)), 0, 1);
                    clearTopV = rampV + g.Mouth.Height * (1.0 - 0.35 * edgeT * edgeT);
                }
                prof.HasVoid = true;
                prof.VoidBottomV = rampV;
                prof.VoidTopV = clearTopV;
            }
        }

        // B. Curved leaning throat: w in [0 .. throatLen + 0.5].
        if (w >= -0.25 && w <= chamberStartW + 0.5)
        {
            double t = Math.Clamp(w / throatLen, 0, 1);
            double centerU = ThroatCenterU(w);
            double halfW = 0.5 * (g.Mouth.Width * (1.0 - t) + g.Throat.MinWidth * t);
            // Add subtle outward bedding texture only (never narrowing below MinWidth!).
            double organicExtra = Math.Max(0, 0.14 * Math.Sin(w * 1.1 + bed));
            double effHalfW = halfW + organicExtra;
            double du = Math.Abs(u - centerU);

            // Solid rock brow & wall shell wrapping the mouth and throat.
            double shellHalfW = effHalfW + g.ShellMargin + (w < 2.0 ? g.Mouth.JambFlare * (1.0 - Math.Max(0, w) / 2.0) : 0);
            if (du <= shellHalfW)
            {
                prof.AffectsColumn = true;
                double lateralFalloff = Math.Max(0, du - effHalfW) / Math.Max(0.5, g.ShellMargin + g.Mouth.JambFlare);
                double browCrown = Math.Max(g.BrowHeight, g.Mouth.Height + g.MinRoofThickness);
                double shellTop = browCrown + bed - lateralFalloff * lateralFalloff * 2.2;
                prof.HasShell = true;
                prof.IsInteriorWall = du <= effHalfW + 0.75 && w > 1.0;
                prof.ShellBottomV = -1.75;
                prof.ShellTopV = Math.Max(prof.ShellTopV, shellTop);
            }

            // Carve open passage inside the throat.
            if (du <= effHalfW)
            {
                prof.AffectsColumn = true;
                prof.HasFloorFill = true;
                prof.FloorFillBottomV = -1.75;
                prof.FloorFillTopV = 0.0;

                double baseH = g.Mouth.Height * (1.0 - t) + g.Throat.MinHeight * t;
                // Flat central headroom across >= 70% of passage width so tall folded shapes never clip shoulder corners.
                double archRatio = Math.Clamp((du - effHalfW * 0.68) / Math.Max(0.15, effHalfW * 0.32), 0, 1);
                double ceilV = baseH - 0.32 * archRatio * archRatio;
                prof.HasVoid = true;
                prof.VoidBottomV = 0.0;
                prof.VoidTopV = Math.Max(prof.VoidTopV, ceilV);
            }
        }

        // C. Flared rocky brow overhang directly above the lower mouth: w in [-browOverhang .. 0.5].
        if (w >= -g.BrowOverhang && w <= 0.75)
        {
            double browHalfW = g.Mouth.Width * 0.5 + g.Mouth.JambFlare + g.ShellMargin;
            double absU = Math.Abs(u);
            if (absU <= browHalfW)
            {
                double overhangT = Math.Clamp((-w) / Math.Max(0.25, g.BrowOverhang), 0, 1);
                double sideT = absU / browHalfW;
                double lipBottomV = absU > g.Mouth.Width * 0.5 ? -1.5 : g.Mouth.Height + 0.125 * overhangT;
                double lipTopV = g.BrowHeight + bed - 1.6 * sideT * sideT - 0.65 * overhangT;
                if (lipTopV > lipBottomV + 0.25)
                {
                    bool hadShell = prof.HasShell;
                    prof.AffectsColumn = true;
                    prof.HasShell = true;
                    prof.ShellBottomV = hadShell ? Math.Min(prof.ShellBottomV, lipBottomV) : lipBottomV;
                    prof.ShellTopV = hadShell ? Math.Max(prof.ShellTopV, lipTopV) : lipTopV;
                }
            }
        }

        // D. Deep vaulted nursery chamber & recessed cistern: rounded ellipse around (chamberCenterU, chamberCenterW).
        double chHalfU = g.Chamber.Width * 0.5;
        double chHalfW = g.Chamber.Length * 0.5;
        double shellChHalfU = chHalfU + g.ShellMargin;
        double shellChHalfW = chHalfW + g.ShellMargin;
        double cdu = (u - chamberCenterU) / chHalfU;
        double cdw = (w - chamberCenterW) / chHalfW;
        double chamberR2 = cdu * cdu + cdw * cdw;

        double sdu = (u - chamberCenterU) / shellChHalfU;
        double sdw = (w - chamberCenterW) / shellChHalfW;
        double shellR2 = sdu * sdu + sdw * sdw;

        if (shellR2 <= 1.0)
        {
            bool hadShell = prof.HasShell;
            prof.AffectsColumn = true;
            double domeDrop = shellR2 * 2.0;
            double roofTop = g.Chamber.Height + g.MinRoofThickness + 0.5 + bed - domeDrop;
            double chBot = -Math.Max(2.0, g.Chamber.CisternDepth + 1.25);
            prof.HasShell = true;
            prof.IsInteriorWall |= chamberR2 <= 1.25;
            prof.ShellBottomV = hadShell ? Math.Min(prof.ShellBottomV, chBot) : chBot;
            prof.ShellTopV = hadShell ? Math.Max(prof.ShellTopV, roofTop) : roofTop;
        }

        if (chamberR2 <= 1.0)
        {
            prof.AffectsColumn = true;
            // Flat headroom across central 70% radius so unfolded watchers (4.15 m) stand freely, gently doming at walls.
            double r = Math.Sqrt(chamberR2);
            double domeT = Math.Clamp((r - 0.65) / 0.35, 0, 1);
            double ceilV = g.Chamber.Height - 0.75 * domeT * domeT;

            prof.HasVoid = true;
            prof.VoidBottomV = 0.0;
            prof.VoidTopV = Math.Max(prof.VoidTopV, ceilV);

            // Recessed cistern basin on the chamber floor.
            double duCis = u - cisternLocalU;
            double dwCis = w - cisternLocalW;
            double cisR = g.Chamber.CisternRadius;
            if (cisR > 0 && duCis * duCis + dwCis * dwCis <= cisR * cisR)
            {
                prof.HasCistern = true;
                prof.CisternFloorV = -g.Chamber.CisternDepth;
                prof.CisternWaterTopV = -Math.Min(0.125, g.Chamber.CisternDepth * 0.35);
                prof.HasFloorFill = true;
                prof.FloorFillBottomV = -g.Chamber.CisternDepth - 1.25;
                prof.FloorFillTopV = -g.Chamber.CisternDepth;
            }
            else
            {
                prof.HasFloorFill = true;
                prof.FloorFillBottomV = -1.75;
                prof.FloorFillTopV = 0.0;
            }
        }

        // E. Paired upper air crevices piercing from chamber ceiling to the upper ridge surface.
        for (int i = 0; i < AirVents.Length; i++)
        {
            DenAirVent vent = AirVents[i];
            double du = Math.Abs(u - vent.LocalU);
            double dw = Math.Abs(w - vent.LocalW);
            double halfW = vent.Width * 0.5;
            double halfD = vent.Depth * 0.5;
            double mouthTopV = vent.SurfaceMouthWorld.Y - FloorY;
            if (du <= halfW && dw <= halfD)
            {
                prof.AffectsColumn = true;
                prof.HasVent = true;
                prof.VentBottomV = g.Chamber.Height - 1.25;
                prof.VentTopV = mouthTopV + g.AirVents.RimHeight + 2.0;
            }
            else if (du <= halfW + 0.5 && dw <= halfD + 0.5)
            {
                // Low dark rock collar around each upper crevice mouth on the hillside.
                bool hadShell = prof.HasShell;
                double rimBot = g.Chamber.Height - 0.5;
                double rimTop = mouthTopV + g.AirVents.RimHeight;
                prof.AffectsColumn = true;
                prof.HasShell = true;
                prof.IsInteriorWall = true;
                prof.ShellBottomV = hadShell ? Math.Min(prof.ShellBottomV, rimBot) : rimBot;
                prof.ShellTopV = hadShell ? Math.Max(prof.ShellTopV, rimTop) : rimTop;
            }
        }

        return prof;
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / Math.Max(1e-6, edge1 - edge0), 0, 1);
        return t * t * (3.0 - 2.0 * t);
    }
}
