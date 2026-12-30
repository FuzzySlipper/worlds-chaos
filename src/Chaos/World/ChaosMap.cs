using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>A piece of ground that loads and unloads together.</summary>
internal sealed record Part(ulong Id, string Name, Spot Zero, Vector3 Middle, float Reach, Box[] Boxes, Vector3 Least, Vector3 Most)
{
    /// <summary>Whether a point lies inside any solid box of this piece.</summary>
    internal bool InABox(Vector3 point) =>
        Array.Exists(Boxes, box => Vector3.Abs(point - box.Centre) is Vector3 off && off.X < box.Size.X / 2 && off.Y < box.Size.Y / 2 && off.Z < box.Size.Z / 2);
}

/// <summary>One side of a door or road signpost leading between places.</summary>
internal sealed record DoorSide(string Id, Spot At, string Verb, string Words, bool IsSignpost = false);

/// <summary>
/// Land-backed valley layout placing quarter-turn-aligned Redgate, Northbank, and the routed grain road
/// (with dry-bank river bridge gates and Redgate's West Gate) onto the generated <see cref="ChaosLand"/> coordinate system.
/// </summary>
internal sealed class ChaosValleyLayout
{
    internal ChaosValleyLayout(ChaosLand land)
    {
        Land = land;
        RedgateOrigin = WholeMetres(land.Redgate);
        NorthbankOrigin = WholeMetres(land.Northbank);
        RedgateQuarterTurns = land.RedgateQuarterTurns;
        NorthbankQuarterTurns = land.NorthbankQuarterTurns;

        PlayerStart = new(ChaosMap.Redgate, RotateRedgateLocal(ChaosMap.PlayerStart.Feet), RotateRedgateYaw(ChaosMap.PlayerStart.Yaw));
        WestGateLeaf = RotateRedgateBox(ChaosMap.WestGateLeaf);
        WestGateHinge = RotateRedgateLocal(ChaosMap.WestGateHinge);
        WestGateLeverBox = RotateRedgateBox(ChaosMap.WestGateLeverBox);
        GranaryBinBox = RotateRedgateBox(ChaosMap.GranaryBinBox);
        RedgateChestBox = RotateRedgateBox(ChaosMap.RedgateChestBox);
        WatchhousePart = ChaosMap.WatchhousePart;

        Road raw = land.BuildPrimaryRoad(ChaosMap.GrainRoadName, ChaosMap.Valley);
        double totalLength = raw.Length;
        double westGateOut = Math.Clamp(land.WestGateOutboundMetres, 1.0, totalLength - 1.0);
        double westGateBack = Math.Clamp(land.WestGateReturnMetres, 1.0, totalLength - 1.0);
        double westGateIn = Math.Clamp(totalLength - westGateBack, 1.0, totalLength - 1.0);
        WestGateOutsideMetres = westGateOut;
        WestGateInsideMetres = westGateIn;

        List<Gate> outGates = [new Gate(ChaosMap.WestGateId, westGateOut)];
        List<Gate> backGates = [new Gate(ChaosMap.WestGateId, westGateBack)];
        List<Gate> travelGates =
        [
            new Gate(ChaosMap.WestGateOutsideId, westGateOut),
            new Gate(ChaosMap.WestGateInsideId, westGateIn),
        ];
        foreach (ChaosBridgeCrossing bridge in land.Bridges)
        {
            string gateName = BridgeGateName(bridge.Index);
            // Place each bridge gate 2 m before the bridge deck starts on the approaching dry bank (never in the river).
            double dOut = Math.Clamp(bridge.StartAlongRoad - 2.0, 1.0, totalLength - 1.0);
            double dBack = Math.Clamp(totalLength - bridge.EndAlongRoad - 2.0, 1.0, totalLength - 1.0);
            double dSouth = Math.Clamp(bridge.EndAlongRoad + 2.0, 1.0, totalLength - 1.0);
            outGates.Add(new Gate(gateName, dOut));
            backGates.Add(new Gate(gateName, dBack));
            travelGates.Add(new Gate(BridgeNorthGateName(bridge.Index), dOut));
            travelGates.Add(new Gate(BridgeSouthGateName(bridge.Index), dSouth));
        }

        // Add pass-through fork landmarks where the grain road passes nearest intermediate outposts (or mid-valley),
        // so wagons leave wheel tracks at forks, gates, and bridges — never every metre.
        int forksAdded = 0;
        foreach (ChaosSite site in land.Sites)
        {
            if (site.Kind != ChaosSiteKind.Outpost) continue;
            double bestD = -1, bestDistSq = double.PositiveInfinity;
            for (double d = 80.0; d <= totalLength - 80.0; d += 8.0)
            {
                Vector3 p = raw.At(d).Feet;
                double dx = p.X - site.X, dz = p.Z - site.Z;
                double dSq = dx * dx + dz * dz;
                if (dSq < bestDistSq) { bestDistSq = dSq; bestD = d; }
            }
            if (bestD > 0 && bestDistSq <= 350.0 * 350.0 && FarFromExistingGates(outGates, bestD, 24.0))
            {
                string forkName = ForkGateName(site.Id);
                outGates.Add(new Gate(forkName, bestD));
                backGates.Add(new Gate(forkName, Math.Clamp(totalLength - bestD, 1.0, totalLength - 1.0)));
                if (FarFromExistingGates(travelGates, bestD, 12.0))
                    travelGates.Add(new Gate(forkName, bestD));
                forksAdded++;
            }
        }
        if (forksAdded == 0 && totalLength > 200.0)
        {
            double mid = totalLength * 0.5;
            for (double shift = 0; shift <= 120.0; shift += 24.0)
            {
                double cand = Math.Clamp(mid + shift, 80.0, totalLength - 80.0);
                if (!FarFromExistingGates(outGates, cand, 24.0)) continue;
                outGates.Add(new Gate(ForkGateName("valley"), cand));
                backGates.Add(new Gate(ForkGateName("valley"), Math.Clamp(totalLength - cand, 1.0, totalLength - 1.0)));
                if (FarFromExistingGates(travelGates, cand, 12.0))
                    travelGates.Add(new Gate(ForkGateName("valley"), cand));
                break;
            }
        }
        outGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        backGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        travelGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));

        GrainRoad = land.BuildPrimaryRoad(ChaosMap.GrainRoadName, ChaosMap.Valley, reverse: false, outGates);
        GrainRoadReturn = land.BuildPrimaryRoad(ChaosMap.GrainRoadReturnName, ChaosMap.Valley, reverse: true, backGates);
        TravelGrainRoad = land.BuildPrimaryRoad(ChaosMap.TravelGrainRoadName, ChaosMap.Valley, reverse: false, travelGates);
        TravelNetwork = new RoadNetwork(
            [TravelGrainRoad],
            [],
            [
                new RoadPlace("northbank", new OnRoad(TravelGrainRoad, 0)),
                new RoadPlace("redgate", new OnRoad(TravelGrainRoad, TravelGrainRoad.Length)),
            ]);
        PorteOrigin = land.WinterPorte.Origin;
        PorteRoad = land.WinterPorte.BuildIncomingRoad(ChaosMap.PorteRoadName, ChaosMap.Valley);

        string kmLabel = string.Format(CultureInfo.InvariantCulture, "{0:0.0} km", GrainRoad.Length / 1000.0);
        WatchhouseDoor = ChaosMap.WatchhouseDoor with
        {
            At = new(ChaosMap.Redgate, RotateRedgateLocal(ChaosMap.WatchhouseDoor.At.Feet), RotateRedgateYaw(ChaosMap.WatchhouseDoor.At.Yaw)),
        };
        NorthbankPost = ChaosMap.NorthbankPost with
        {
            At = new(ChaosMap.Redgate, RotateRedgateLocal(ChaosMap.NorthbankPost.At.Feet), RotateRedgateYaw(ChaosMap.NorthbankPost.At.Yaw)),
            Words = $"Travel to Northbank ({kmLabel})",
        };
        RedgatePost = ChaosMap.RedgatePost with
        {
            At = new(ChaosMap.Northbank, RotateNorthbankLocal(ChaosMap.RedgatePost.At.Feet), RotateNorthbankYaw(ChaosMap.RedgatePost.At.Yaw)),
            Words = $"Travel to Redgate ({kmLabel})",
        };
        Links =
        [
            (WatchhouseDoor, ChaosMap.WatchhouseExit),
            (ChaosMap.WatchhouseExit, WatchhouseDoor),
            (NorthbankPost, RedgatePost),
            (RedgatePost, NorthbankPost),
        ];
    }

    internal const double SignpostWalkSpeed = 1.4;

    internal ChaosLand Land { get; }
    internal Vector3 RedgateOrigin { get; }
    internal Vector3 NorthbankOrigin { get; }
    internal Vector3 PorteOrigin { get; }
    internal int RedgateQuarterTurns { get; }
    internal int NorthbankQuarterTurns { get; }
    internal Spot PlayerStart { get; }
    internal Box WestGateLeaf { get; }
    internal Vector3 WestGateHinge { get; }
    internal Box WestGateLeverBox { get; }
    internal Box GranaryBinBox { get; }
    internal Box RedgateChestBox { get; }
    internal Part WatchhousePart { get; }
    internal Road GrainRoad { get; }
    internal Road GrainRoadReturn { get; }
    internal Road TravelGrainRoad { get; }
    internal RoadNetwork TravelNetwork { get; }
    internal Road PorteRoad { get; }
    internal double WestGateOutsideMetres { get; }
    internal double WestGateInsideMetres { get; }
    internal double SignpostTravelSeconds => Math.Round(GrainRoad.Length / SignpostWalkSpeed, 3);
    internal double SignpostTravelSecondsAt(double pace) => Math.Round(TravelGrainRoad.Length / (SignpostWalkSpeed / pace), RoadCourse.TimeDigits);
    internal double TravelSpeedAt(double pace) => SignpostWalkSpeed / pace;
    internal DoorSide WatchhouseDoor { get; }
    internal DoorSide NorthbankPost { get; }
    internal DoorSide RedgatePost { get; }
    internal (DoorSide Side, DoorSide Other)[] Links { get; }

    internal Vector3 RotateRedgateLocal(Vector3 local) => ChaosStructures.RotateQuarter(local, RedgateQuarterTurns);
    internal float RotateRedgateYaw(float localYaw) => RotateYaw(localYaw, RedgateQuarterTurns);
    internal Box RotateRedgateBox(Box local) => ChaosMap.RotateBox(local, RedgateQuarterTurns);

    internal Vector3 RotateNorthbankLocal(Vector3 local) => ChaosStructures.RotateQuarter(local, NorthbankQuarterTurns);
    internal float RotateNorthbankYaw(float localYaw) => RotateYaw(localYaw, NorthbankQuarterTurns);
    internal Box RotateNorthbankBox(Box local) => ChaosMap.RotateBox(local, NorthbankQuarterTurns);

    internal (Box Box, float Yaw) WestGateLeafAt(float openFraction)
    {
        (Box localLeaf, float localYaw) = ChaosMap.WestGateLeafAt(openFraction);
        Vector3 centre = RotateRedgateLocal(localLeaf.Centre);
        float yaw = localYaw + RedgateQuarterTurns * (MathF.PI / 2f);
        return (new Box(centre, ChaosMap.WestGateLeaf.Size, localLeaf.Color), yaw);
    }

    internal Box WestGateHandleAt(bool shut) => RotateRedgateBox(ChaosMap.WestGateHandleAt(shut));

    internal static float RotateYaw(float yaw, int quarterTurns) =>
        Facing.Yaw(ChaosStructures.RotateQuarter(Facing.Forward(yaw), quarterTurns));

    internal static string BridgeGateName(int bridgeIndex) => $"bridge-{bridgeIndex}";
    internal static string BridgeNorthGateName(int bridgeIndex) => $"bridge-{bridgeIndex}-north";
    internal static string BridgeSouthGateName(int bridgeIndex) => $"bridge-{bridgeIndex}-south";
    internal static string ForkGateName(string id) => $"fork-{id}";
    internal static bool IsForkGate(string gateName) => gateName.StartsWith("fork-", StringComparison.Ordinal);

    internal static bool TryParseBridgeGate(string gateName, out int bridgeIndex)
    {
        if (gateName.StartsWith("bridge-", StringComparison.Ordinal)
            && int.TryParse(gateName.AsSpan(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out bridgeIndex)
            && bridgeIndex > 0)
            return true;
        bridgeIndex = 0;
        return false;
    }

    internal static bool TryParseTravelBridgeGate(string gateName, out int bridgeIndex, out bool isNorthApproach)
    {
        bridgeIndex = 0;
        isNorthApproach = false;
        if (!gateName.StartsWith("bridge-", StringComparison.Ordinal)) return false;
        ReadOnlySpan<char> rest = gateName.AsSpan(7);
        if (rest.EndsWith("-north", StringComparison.Ordinal))
        {
            isNorthApproach = true;
            rest = rest[..^6];
        }
        else if (rest.EndsWith("-south", StringComparison.Ordinal))
        {
            isNorthApproach = false;
            rest = rest[..^6];
        }
        else
        {
            return false;
        }
        return int.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out bridgeIndex) && bridgeIndex > 0;
    }

    internal const string ApproachRoadPrefix = "grain-approach:";

    /// <summary>
    /// Projects a world (X, Z) point onto <see cref="TravelGrainRoad"/> across the entire polyline.
    /// When <paramref name="skipDestroyedBridges"/> is false, uses strictly static charted geometry (never reading live voxel edits or bridge breaks).
    /// When true, avoids snapping onto destroyed bridge spans or water, falling back to the nearest dry bank approach.
    /// </summary>
    internal double ProjectGrainRoad(double worldX, double worldZ, out Vector3 roadFeet, out double horizontalDistance, bool skipDestroyedBridges = false)
    {
        IReadOnlyList<Vector3> pts = TravelGrainRoad.Points;
        double bestAlong = 0;
        double bestDistSq = double.PositiveInfinity;
        Vector3 bestFeet = pts.Count > 0 ? pts[0] : Vector3.Zero;
        double segStart = 0;

        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            double dx = b.X - a.X, dz = b.Z - a.Z;
            double lenSq = dx * dx + dz * dz;
            double segLen = Math.Sqrt(lenSq);
            double t = lenSq > 1e-9 ? Math.Clamp(((worldX - a.X) * dx + (worldZ - a.Z) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double along = segStart + segLen * t;
            double px = a.X + dx * t;
            double py = a.Y + (b.Y - a.Y) * t;
            double pz = a.Z + dz * t;

            if (!skipDestroyedBridges || !IsDestroyedBridgeOrWaterSpan(along, px, pz))
            {
                double ex = worldX - px, ez = worldZ - pz;
                double dSq = ex * ex + ez * ez;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestAlong = along;
                    bestFeet = new Vector3((float)px, (float)py, (float)pz);
                }
            }
            segStart += segLen;
        }

        if (skipDestroyedBridges)
        {
            // Also consider dry bank approaches of any destroyed bridge so standing near a broken abutment snaps to the player's own dry bank.
            for (int i = 0; i < Land.Bridges.Count; i++)
            {
                ChaosBridgeCrossing br = Land.Bridges[i];
                if (!Land.IsBridgeDestroyed(br.Index)) continue;
                ConsiderDryCandidate(Math.Clamp(br.StartAlongRoad - 2.0, 0, TravelGrainRoad.Length));
                ConsiderDryCandidate(Math.Clamp(br.EndAlongRoad + 2.0, 0, TravelGrainRoad.Length));
            }
        }

        roadFeet = bestFeet;
        horizontalDistance = double.IsFinite(bestDistSq) ? Math.Sqrt(bestDistSq) : double.PositiveInfinity;
        return Math.Clamp(bestAlong, 0, TravelGrainRoad.Length);

        void ConsiderDryCandidate(double candAlong)
        {
            Spot s = TravelGrainRoad.At(candAlong);
            if (Land.ColumnAt(s.Feet.X, s.Feet.Z).IsUnderWater) return;
            double ex = worldX - s.Feet.X, ez = worldZ - s.Feet.Z;
            double dSq = ex * ex + ez * ez;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestAlong = candAlong;
                bestFeet = s.Feet;
            }
        }
    }

    private bool IsDestroyedBridgeOrWaterSpan(double along, double wx, double wz)
    {
        for (int i = 0; i < Land.Bridges.Count; i++)
        {
            ChaosBridgeCrossing br = Land.Bridges[i];
            if (along >= br.StartAlongRoad && along <= br.EndAlongRoad && Land.IsBridgeDestroyed(br.Index))
                return true;
        }
        return Land.ColumnAt(wx, wz).IsUnderWater;
    }

    /// <summary>
    /// Preserves the physical approach side when an on-foot player joins between a bank/gate checkpoint and
    /// its obstacle (bridge abutment or Redgate West Gate leaf). Uses strictly static charted geometry so
    /// unseen breaks never leak into previews while travel toward an obstacle always passes through its
    /// approaching checkpoint and retreat away from the obstacle remains unobstructed.
    /// </summary>
    internal double PreserveObstacleApproachSide(double joinAlong, double targetMetres)
    {
        double len = TravelGrainRoad.Length;
        for (int i = 0; i < Land.Bridges.Count; i++)
        {
            ChaosBridgeCrossing br = Land.Bridges[i];
            double dNorth = Math.Clamp(br.StartAlongRoad - 2.0, 1.0, len - 1.0);
            double dSouth = Math.Clamp(br.EndAlongRoad + 2.0, 1.0, len - 1.0);
            if (joinAlong > dNorth && joinAlong <= br.StartAlongRoad + 0.5)
                return targetMetres > joinAlong ? dNorth : joinAlong;
            if (joinAlong >= br.EndAlongRoad - 0.5 && joinAlong < dSouth)
                return targetMetres < joinAlong ? dSouth : joinAlong;
        }

        double wgOut = WestGateOutsideMetres;
        double wgIn = WestGateInsideMetres;
        if (wgOut < wgIn && joinAlong > wgOut && joinAlong < wgIn)
        {
            double wgLeaf = 0.5 * (wgOut + wgIn);
            if (joinAlong <= wgLeaf)
                return targetMetres > joinAlong ? wgOut : joinAlong;
            return targetMetres < joinAlong ? wgIn : joinAlong;
        }
        return joinAlong;
    }

    /// <summary>Builds a deterministic 2-point off-road approach leg onto <see cref="TravelGrainRoad"/> so stepping onto the road counts as part of the trip.</summary>
    internal Road BuildApproachRoad(Vector3 fromValleyFeet, double joinMetres)
    {
        double clamped = Math.Clamp(joinMetres, 0, TravelGrainRoad.Length);
        Spot join = TravelGrainRoad.At(clamped);
        string name = string.Create(CultureInfo.InvariantCulture,
            $"{ApproachRoadPrefix}{fromValleyFeet.X:R}|{fromValleyFeet.Y:R}|{fromValleyFeet.Z:R}|{clamped:R}");
        return new Road(name, ChaosMap.Valley, [fromValleyFeet, join.Feet]);
    }

    /// <summary>Reconstructs a saved off-road approach leg by name for <see cref="RoadTravel.Restore"/>.</summary>
    internal bool TryParseApproachRoad(string name, out Road? road, out double joinMetres)
    {
        road = null;
        joinMetres = 0;
        if (!name.StartsWith(ApproachRoadPrefix, StringComparison.Ordinal)) return false;
        string[] parts = name[ApproachRoadPrefix.Length..].Split('|');
        if (parts.Length != 4) return false;
        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
            || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)
            || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double jm)
            || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)
            || !double.IsFinite(jm))
            return false;
        joinMetres = Math.Clamp(jm, 0, TravelGrainRoad.Length);
        Spot join = TravelGrainRoad.At(joinMetres);
        road = new Road(name, ChaosMap.Valley, [new Vector3(x, y, z), join.Feet]);
        return true;
    }

    /// <summary>Describes which town, dry river bank, gate side, or road stretch a grain-road metre corresponds to.</summary>
    internal string DescribeBankAt(double alongMetres, string? heldGateName = null)
    {
        if (!string.IsNullOrEmpty(heldGateName))
        {
            if (heldGateName == ChaosMap.WestGateOutsideId) return "Outside Redgate West Gate";
            if (heldGateName == ChaosMap.WestGateInsideId) return "Inside Redgate West Gate";
            if (TryParseTravelBridgeGate(heldGateName, out int bIdx, out bool isNorth))
                return isNorth ? $"Northbank dry bank of Bridge #{bIdx}" : $"Redgate dry bank of Bridge #{bIdx}";
        }
        if (alongMetres <= 30.0) return "Northbank";
        if (alongMetres >= TravelGrainRoad.Length - 22.0) return "Redgate";
        for (int i = 0; i < Land.Bridges.Count; i++)
        {
            ChaosBridgeCrossing br = Land.Bridges[i];
            if (alongMetres >= br.StartAlongRoad - 18.0 && alongMetres <= br.StartAlongRoad + 0.5)
                return $"Northbank bank of Bridge #{br.Index}";
            if (alongMetres >= br.EndAlongRoad - 0.5 && alongMetres <= br.EndAlongRoad + 18.0)
                return $"Redgate bank of Bridge #{br.Index}";
        }
        double westOut = Math.Clamp(Land.WestGateOutboundMetres, 1.0, TravelGrainRoad.Length - 1.0);
        if (Math.Abs(alongMetres - westOut) <= 12.0)
            return alongMetres <= westOut + 0.5 ? "Outside Redgate West Gate" : "Inside Redgate West Gate";
        return "Grain road";
    }

    private static bool FarFromExistingGates(List<Gate> gates, double metres, double minGap)
    {
        foreach (Gate g in gates)
            if (Math.Abs(g.Metres - metres) < minGap) return false;
        return true;
    }

    /// <summary>Returns the interior box <see cref="Part"/> for an <c>Apart</c> room (Watchhouse).</summary>
    internal Part ApartPartOf(Atlas atlas, in Spot spot)
    {
        if (atlas.Together(spot.Place, ChaosMap.Valley))
            throw new InvalidOperationException($"Place '{spot.Place}' lies on the cube valley and has no flat box Part.");
        return WatchhousePart;
    }

    /// <summary>Builds the Atlas with quarter-turn-aligned Redgate, Northbank, and Winter Porte joined at their real <see cref="ChaosLand"/> coordinates.</summary>
    internal Atlas BuildAtlas() => ChaosMap.BuildAtlas(RedgateOrigin, RedgateQuarterTurns, NorthbankOrigin, NorthbankQuarterTurns, WatchhouseDoor.At.Feet, Land.WinterPorte, Land.TownSites);

    private static Vector3 WholeMetres(ChaosSite site) =>
        new((float)Math.Round(site.X, MidpointRounding.AwayFromZero),
            (float)Math.Round(site.Elevation, MidpointRounding.AwayFromZero),
            (float)Math.Round(site.Z, MidpointRounding.AwayFromZero));
}

/// <summary>
/// Static geography and town building templates of the valley slice:
/// - Redgate (Crown garrison town, joined on the valley at <see cref="ChaosLand.Redgate"/>) with a joined Granary,
///   an apart Watchhouse behind a door, a controllable West Gate, and a grain bin inside the Granary.
/// - Northbank (Guild river town, joined on the valley at <see cref="ChaosLand.Northbank"/>), linked to Redgate
///   by road signposts and the routed <see cref="ChaosValleyLayout.GrainRoad"/>.
/// </summary>
internal static class ChaosMap
{
    internal const string Valley = "valley", Redgate = "redgate", Granary = "granary", Watchhouse = "watchhouse", Northbank = "northbank", WinterPorte = "winter-porte";
    internal const string GrainWagonId = "grain-wagon", WestGateId = "west-gate", WestGateLeverId = "west-gate-lever", GranaryBinId = "granary-bin",
        RedgateChestId = "redgate-chest", RangeChestId = "range-chest";
    internal const string WestGateOutsideId = "west-gate-outside", WestGateInsideId = "west-gate-inside";
    internal const string GrainRoadName = "northbank-to-redgate";
    internal const string GrainRoadReturnName = "redgate-to-northbank";
    internal const string TravelGrainRoadName = "grain-road";
    internal const string PorteRoadName = "porte-approach";

    /// <summary>Side length of one valley memory square, in metres.</summary>
    internal const int SquareSide = 32;

    /// <summary>Apart coordinate base for the Watchhouse so it never overlaps Redgate in the shared physics scene.</summary>
    internal static readonly Vector3 WatchhouseOffset = new(0, 0, -400);

    /// <summary>Where the player begins, in Redgate's market square facing north.</summary>
    internal static readonly Spot PlayerStart = new(Redgate, new(-2, 0, 2), 0);

    internal static readonly Question<string> Called = new("what it is called", "");
    internal static readonly Question<string?> Law = new("whose law holds", null);
    internal static readonly Question<bool> Roof = new("a roof", false);
    internal static readonly Question<float> Dark = new("how dark it is", 0);
    internal static readonly Question<bool> Camp = new("whether you may camp", true);
    internal static readonly Question<bool> Open = new("open ground", false);

    private const float Wall = .35f, TownWall = 3.2f, GranaryHigh = 3.2f, WatchHigh = 3.0f;
    internal const float WestGateX = -20;

    internal static readonly Color
        Grass = new(.29f, .38f, .22f, 1),
        RoadDirt = new(.44f, .38f, .29f, 1),
        Cobble = new(.47f, .45f, .41f, 1),
        Stone = new(.40f, .39f, .38f, 1),
        Plaster = new(.66f, .60f, .49f, 1),
        Timber = new(.40f, .28f, .17f, 1),
        PaleTimber = new(.58f, .45f, .29f, 1),
        Slate = new(.30f, .33f, .37f, 1),
        Iron = new(.22f, .23f, .26f, 1),
        GrainGold = new(.82f, .70f, .36f, 1),
        Crate = new(.64f, .52f, .30f, 1),
        Water = new(.20f, .34f, .44f, 1),
        Brick = new(.52f, .32f, .26f, 1);

    /// <summary>Redgate-local West Gate leaf across x = -20, z in [-2.8, 2.8], swinging inward (east) around its south hinge.</summary>
    internal static readonly Box WestGateLeaf = Solid(new(WestGateX - .08f, 0, -2.8f), new(WestGateX + .08f, 2.4f, 2.8f), Timber);
    internal static readonly Vector3 WestGateHinge = new(WestGateX, 0, 2.8f);
    internal static readonly Box WestGateLeverBox = Solid(new(-19.55f, .9f, 3.15f), new(-19.15f, 1.55f, 3.45f), Iron);
    internal static readonly Box GranaryBinBox = Solid(new(11.6f, 0, -7.8f), new(13.8f, 1.0f, -5.8f), Plaster);
    internal static readonly Box RedgateChestBox = Solid(new(-1.8f, 0, -1.8f), new(-0.7f, 0.72f, -1.05f), Crate);

    internal static (Box Box, float Yaw) WestGateLeafAt(float openFraction)
    {
        float yaw = -openFraction * MathF.PI / 2;
        (float sin, float cos) = MathF.SinCos(yaw);
        Vector3 off = WestGateLeaf.Centre - WestGateHinge;
        return (WestGateLeaf with { Centre = WestGateHinge + new Vector3(off.X * cos - off.Z * sin, off.Y, off.X * sin + off.Z * cos) }, yaw);
    }

    internal static Box WestGateHandleAt(bool shut) =>
        Solid(new(-19.40f + (shut ? .12f : -.12f), 1.35f, 3.22f), new(-19.30f + (shut ? .12f : -.12f), 1.75f, 3.38f), PaleTimber);

    private static readonly Box[] WatchhouseBoxes =
    [
        Solid(new(-.4f, -1, -.4f), new(8.4f, 0, 7.4f), Stone),
        Solid(new(-.4f, 0, -.4f), new(0, WatchHigh, 7.4f), Stone),
        Solid(new(8, 0, -.4f), new(8.4f, WatchHigh, 7.4f), Stone),
        Solid(new(0, 0, -.4f), new(8, WatchHigh, 0), Stone),
        Solid(new(0, 0, 7), new(8, WatchHigh, 7.4f), Stone),
        Solid(new(-.4f, WatchHigh, -.4f), new(8.4f, WatchHigh + .25f, 7.4f), Timber),
        Solid(new(5.4f, 0, 4.4f), new(7.3f, .9f, 6.2f), Timber),
        Solid(new(.6f, 0, 5.2f), new(1.8f, .7f, 6.4f), Crate),
    ];

    internal static Box RotateBox(Box box, int quarterTurns)
    {
        if (((quarterTurns % 4) + 4) % 4 == 0) return box;
        Vector3 half = box.Size / 2;
        (Vector3 min, Vector3 max) = ChaosStructures.TransformBox(box.Centre - half, box.Centre + half, Vector3.Zero, quarterTurns);
        return new Box((min + max) / 2, max - min, box.Color);
    }

    internal static readonly Part WatchhousePart = new(
        Id: 2,
        Name: Watchhouse,
        Zero: new(Watchhouse, WatchhouseOffset),
        Middle: new(4, 0, 3.5f),
        Reach: 16,
        Boxes: WatchhouseBoxes,
        Least: new(0, -1, 0),
        Most: new(8, 3.5f, 7));

    /// <summary>Door leading between Redgate's square and the apart Watchhouse interior.</summary>
    internal static readonly DoorSide WatchhouseDoor = new(
        "watchhouse-door",
        new(Redgate, new(-10, 0, 10), 0),
        "enter-watchhouse",
        "Enter the Watchhouse");

    internal static readonly DoorSide WatchhouseExit = new(
        "watchhouse-exit",
        new(Watchhouse, WatchhouseOffset + new Vector3(4, 0, 0), MathF.PI),
        "leave-watchhouse",
        "Leave the Watchhouse");

    /// <summary>Road signposts connecting Redgate and Northbank across the routed valley road.</summary>
    internal static readonly DoorSide NorthbankPost = new(
        "northbank-post",
        new(Redgate, new(0, 0, -19.8f), MathF.PI),
        "travel-northbank",
        "Travel to Northbank",
        IsSignpost: true);

    internal static readonly DoorSide RedgatePost = new(
        "redgate-post",
        new(Northbank, new(4.2f, 0, 13.8f), 0),
        "travel-redgate",
        "Travel to Redgate",
        IsSignpost: true);

    /// <summary>Builds the Atlas with quarter-turn-aligned joined and apart places positioned on the generated valley land.</summary>
    internal static Atlas BuildAtlas(Vector3 redgateOrigin, int redgateQuarterTurns, Vector3 northbankOrigin, int northbankQuarterTurns, Vector3 watchhouseDoorFeet, ChaosPorteSite? porte = null, IReadOnlyList<ChaosTownSite>? districts = null)
    {
        Atlas atlas = new();
        Place valley = atlas.Outermost(Valley, SquareSide)
            .Says(Called, "the valley")
            .Says(Law, null)
            .Says(Open, true)
            .Says(Camp, true);

        (Vector3 redMin, Vector3 redMax) = ChaosStructures.TransformBox(new(-20, -1, -20), new(20, 12, 20), Vector3.Zero, redgateQuarterTurns);
        Place redgate = atlas.Joined(Redgate, valley, new Bounds(redMin, redMax), redgateOrigin)
            .Says(Called, "Redgate")
            .Says(Law, "the Crown")
            .Says(Camp, false);

        (Vector3 granMin, Vector3 granMax) = ChaosStructures.TransformBox(new(6 + Wall / 2, -1, -9), new(15, GranaryHigh + .3f, 1), Vector3.Zero, redgateQuarterTurns);
        atlas.Joined(Granary, redgate, new Bounds(granMin, granMax))
            .Says(Called, "Redgate Granary")
            .Says(Open, false)
            .Says(Roof, true)
            .Varies(Dark, (_, outside) => MathF.Max(outside, .25f));

        atlas.Apart(Watchhouse, redgate, watchhouseDoorFeet)
            .Says(Called, "Redgate Watchhouse")
            .Says(Open, false)
            .Says(Roof, true)
            .Says(Dark, .55f);

        (Vector3 northMin, Vector3 northMax) = ChaosStructures.TransformBox(new(-16, -1, -14), new(16, 12, 14), Vector3.Zero, northbankQuarterTurns);
        atlas.Joined(Northbank, valley, new Bounds(northMin, northMax), northbankOrigin)
            .Says(Called, "Northbank")
            .Says(Law, "the Guild")
            .Says(Camp, false);

        if (porte is not null)
        {
            float width = porte.Columns * porte.Side;
            float depth = porte.Rows * porte.Side;
            Vector3 porteAt = new(
                MathF.Round(porte.Origin.X, MidpointRounding.AwayFromZero),
                MathF.Round(porte.Origin.Y, MidpointRounding.AwayFromZero),
                MathF.Round(porte.Origin.Z, MidpointRounding.AwayFromZero));
            // Extend 42 m north of OriginZ (= AnchorZ - 52 m) so the 42.25 m seaward ferry pier lies inside Winter Porte.
            atlas.Joined(WinterPorte, valley, new Bounds(new(-4, -8, -42), new(width + 4, 28, depth + 6)), porteAt)
                .Says(Called, ChaosPorteSite.SiteName)
                .Says(Law, null)
                .Says(Camp, false);
        }

        foreach (var site in districts ?? [])
            atlas.Joined("district-" + site.Set, valley,
                    new Bounds(new(-4, -8, -5), new(site.Width + 4, 35, site.Depth + 4)), Vector3.Round(site.Origin))
                .Says(Called, site.Name)
                .Says(Law, null)
                .Says(Camp, false);
        return atlas;
    }

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}
