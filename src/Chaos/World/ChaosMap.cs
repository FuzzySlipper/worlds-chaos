using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Land;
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

/// <summary>One bridge crossing indexed on any built road in <see cref="ChaosValleyLayout.TravelNetwork"/>.</summary>
internal sealed record ChaosRoadBridge(
    int Index,
    string RoadName,
    double StartAlong,
    double EndAlong,
    double X,
    double Z,
    double DeckY,
    double WidthMetres);

/// <summary>Metadata for one built road in <see cref="ChaosValleyLayout.TravelNetwork"/>.</summary>
internal sealed record ChaosRoadMeta(
    Road Road,
    string DisplayName,
    string StartLabel,
    string EndLabel,
    IReadOnlyList<ChaosRoadBridge> Bridges);

/// <summary>
/// Land-backed valley layout placing quarter-turn-aligned Redgate, Northbank, Winter Porte, built districts,
/// and the multi-road <see cref="TravelNetwork"/> derived strictly from built <see cref="ChaosLand"/> roads
/// with dry-bank river bridge gates and real dry level junctions.
/// </summary>
internal sealed class ChaosValleyLayout
{
    internal const double JunctionMaxHorizMetres = 4.6;
    internal const double JunctionTravelToleranceMetres = 0.022;
    internal const double JunctionMaxVerticalMetres = 0.75;
    internal const double OutpostJoinMaxMetres = 24.0;
    internal const string JunctionLinkRoadPrefix = "junction-link-";

    internal static bool IsJunctionLinkRoad(string roadName) =>
        roadName.StartsWith(JunctionLinkRoadPrefix, StringComparison.Ordinal);

    private readonly Dictionary<string, ChaosRoadMeta> roadMetaByName = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ChaosRoadBridge> bridgesByIndex = [];
    private readonly Dictionary<string, string> placeLabels = new(StringComparer.OrdinalIgnoreCase);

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
        List<ChaosRoadBridge> grainBridges = [];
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
            ChaosRoadBridge rb = new(bridge.Index, ChaosMap.TravelGrainRoadName, bridge.StartAlongRoad, bridge.EndAlongRoad, bridge.X, bridge.Z, bridge.DeckY, bridge.WidthMetres);
            grainBridges.Add(rb);
            bridgesByIndex[rb.Index] = rb;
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
        roadMetaByName[TravelGrainRoad.Name] = new ChaosRoadMeta(
            TravelGrainRoad, "Grain road", "Northbank", "Redgate", grainBridges);

        // Ridge Outriders patrol the open Grain Road stopping 320 m short of Redgate's Crown West Gate
        // so armed bandits stay outside the garrison's Fine sightline and battlements.
        double bandSouthLimit = Math.Clamp(westGateOut - 320.0, 200.0, Math.Max(200.0, totalLength - 320.0));
        List<Vector3> bandPts = [];
        const double bandSampleStep = 12.0;
        for (double d = 0.0; d < bandSouthLimit; d += bandSampleStep)
            bandPts.Add(raw.At(d).Feet);
        bandPts.Add(raw.At(bandSouthLimit).Feet);
        List<Gate> bandOutGates = [];
        List<Gate> bandBackGates = [];
        foreach (Gate g in outGates)
        {
            if (g.Name == ChaosMap.WestGateId || g.Metres >= bandSouthLimit - 8.0) continue;
            bandOutGates.Add(g);
        }
        foreach (Gate g in backGates)
        {
            if (g.Name == ChaosMap.WestGateId) continue;
            double outEquiv = totalLength - g.Metres;
            if (outEquiv >= bandSouthLimit - 8.0) continue;
            bandBackGates.Add(new Gate(g.Name, Math.Clamp(bandSouthLimit - outEquiv, 1.0, bandSouthLimit - 1.0)));
        }
        bandOutGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        bandBackGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        BandGrainRoad = new Road(ChaosMap.BandGrainRoadName, ChaosMap.Valley, bandPts, bandOutGates);
        BandGrainRoadReturn = new Road(ChaosMap.BandGrainRoadReturnName, ChaosMap.Valley, [.. bandPts.AsEnumerable().Reverse()], bandBackGates);

        PorteOrigin = land.WinterPorte.Origin;
        PorteRoad = land.WinterPorte.BuildIncomingRoad(ChaosMap.PorteRoadName, ChaosMap.Valley);
        BandPorteRoad = land.WinterPorte.RoadPoints.Length >= 2
            ? land.WinterPorte.BuildIncomingRoad(ChaosMap.BandPorteRoadName, ChaosMap.Valley, reverse: true)
            : null;

        List<Road> networkRoads = [TravelGrainRoad];
        List<RoadPlace> networkPlaces =
        [
            new RoadPlace("northbank", new OnRoad(TravelGrainRoad, 0)),
            new RoadPlace("redgate", new OnRoad(TravelGrainRoad, TravelGrainRoad.Length)),
        ];
        placeLabels["northbank"] = "Northbank";
        placeLabels["redgate"] = "Redgate";

        // Add Winter Porte road if built (with dry-bank bridge gates for every river crossing).
        if (land.WinterPorte.RoadPoints.Length >= 2)
        {
            double porteLen = PorteRoad.Length;
            List<Gate> porteGates = [];
            List<ChaosRoadBridge> porteBridges = [];
            foreach (ChaosBridgeCrossing b in land.WinterPorte.RoadBridges)
            {
                double dStart = Math.Clamp(b.StartAlongRoad - 2.0, 0.5, Math.Max(0.5, porteLen - 0.5));
                double dEnd = Math.Clamp(b.EndAlongRoad + 2.0, 0.5, Math.Max(0.5, porteLen - 0.5));
                porteGates.Add(new Gate(BridgeNorthGateName(b.Index), dStart));
                porteGates.Add(new Gate(BridgeSouthGateName(b.Index), dEnd));
                ChaosRoadBridge rb = new(b.Index, ChaosMap.TravelPorteRoadName, b.StartAlongRoad, b.EndAlongRoad, b.X, b.Z, b.DeckY, b.WidthMetres);
                porteBridges.Add(rb);
                bridgesByIndex[rb.Index] = rb;
            }
            porteGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
            TravelPorteRoad = land.WinterPorte.BuildIncomingRoad(ChaosMap.TravelPorteRoadName, ChaosMap.Valley, reverse: false, porteGates);
            networkRoads.Add(TravelPorteRoad);
            roadMetaByName[TravelPorteRoad.Name] = new ChaosRoadMeta(
                TravelPorteRoad, "Winter Porte road", land.WinterPorte.NearestSiteName, ChaosPorteSite.SiteName, porteBridges);

            Vector3 porteEnd = TravelPorteRoad.Points[^1];
            double gateDist = double.Hypot(porteEnd.X - land.WinterPorte.GateWorld.X, porteEnd.Z - land.WinterPorte.GateWorld.Z);
            if (gateDist <= 15.0 && !land.ColumnAt(porteEnd.X, porteEnd.Z).IsUnderWater)
            {
                networkPlaces.Add(new RoadPlace(ChaosPorteSite.SiteId, new OnRoad(TravelPorteRoad, TravelPorteRoad.Length)));
                placeLabels[ChaosPorteSite.SiteId] = ChaosPorteSite.SiteName;
            }
        }

        // Add every built district approach road with real dry-bank bridge gates.
        (Road Road, string Label)? ridgeCandidate = null;
        int ridgePriority = int.MaxValue;
        foreach (ChaosTownSite dist in land.TownSites)
        {
            if (dist.Approach is not { Line.Count: >= 2 } approach) continue;
            string roadName = ChaosMap.DistrictRoadPrefix + dist.Set;
            Road distRoad = BuildDistrictTravelRoad(land, roadName, approach, out List<ChaosRoadBridge> distBridges);
            networkRoads.Add(distRoad);
            foreach (ChaosRoadBridge rb in distBridges)
                bridgesByIndex[rb.Index] = rb;
            string distRoadLabel = dist.Name.EndsWith(" road", StringComparison.OrdinalIgnoreCase)
                ? dist.Name
                : $"{dist.Name} road";
            roadMetaByName[roadName] = new ChaosRoadMeta(
                distRoad, distRoadLabel, dist.Name, "Valley junction", distBridges);
            networkPlaces.Add(new RoadPlace(dist.Set, new OnRoad(distRoad, 0)));
            placeLabels[dist.Set] = dist.Name;

            int prio = dist.Set switch
            {
                "celestial" => 0,
                "rural" => 1,
                "long_caravan" => 2,
                "heights" => 3,
                _ => int.MaxValue,
            };
            if (prio < ridgePriority && distRoad.Length >= 360.0)
            {
                ridgePriority = prio;
                ridgeCandidate = (distRoad, distRoadLabel);
            }
        }
        if (ridgeCandidate is { } chosenRidge)
        {
            Road distRoad = chosenRidge.Road;
            double startM = Math.Clamp(160.0, 20.0, distRoad.Length * 0.25);
            double endM = Math.Clamp(distRoad.Length - 280.0, startM + 80.0, distRoad.Length - 20.0);
            List<Vector3> ridgePts = [];
            for (double d = startM; d < endM; d += 12.0)
                ridgePts.Add(distRoad.At(d).Feet);
            ridgePts.Add(distRoad.At(endM).Feet);
            List<Gate> ridgeOutGates = [];
            List<Gate> ridgeBackGates = [];
            double ridgeLen = endM - startM;
            foreach (Gate g in distRoad.Gates)
            {
                if (g.Metres <= startM + 6.0 || g.Metres >= endM - 6.0) continue;
                ridgeOutGates.Add(new Gate(g.Name, g.Metres - startM));
                ridgeBackGates.Add(new Gate(g.Name, Math.Clamp(ridgeLen - (g.Metres - startM), 1.0, ridgeLen - 1.0)));
            }
            ridgeOutGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
            ridgeBackGates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
            BandRidgeRoad = new Road(ChaosMap.BandRidgeRoadName, ChaosMap.Valley, ridgePts, ridgeOutGates);
            BandRidgeRoadReturn = new Road(ChaosMap.BandRidgeRoadReturnName, ChaosMap.Valley, [.. ridgePts.AsEnumerable().Reverse()], ridgeBackGates);
            BandRidgeRoadLabel = chosenRidge.Label;
        }

        // Add earned secondary valley roads (reachable outpost spurs & valley cross-link byways) with real dry-bank bridge gates.
        foreach (ChaosSecondaryRoad sec in land.SecondaryRoads)
        {
            if (sec.Road.Line.Count < 2) continue;
            Road secRoad = BuildDistrictTravelRoad(land, sec.Id, sec.Road, out List<ChaosRoadBridge> secBridges);
            networkRoads.Add(secRoad);
            foreach (ChaosRoadBridge rb in secBridges)
                bridgesByIndex[rb.Index] = rb;
            roadMetaByName[sec.Id] = new ChaosRoadMeta(
                secRoad, sec.DisplayName, sec.StartLabel, sec.EndLabel, secBridges);
        }

        // Connect any outpost whose dry site already lies right on a built road (never bridging genuine gaps).
        HashSet<string> existingPlaceIds = new(networkPlaces.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        foreach (ChaosSite site in land.Sites)
        {
            if (site.Kind != ChaosSiteKind.Outpost || existingPlaceIds.Contains(site.Id)) continue;
            if (TryFindDirectSiteRoadJoin(land, networkRoads, site, out OnRoad outpostJoin))
            {
                networkPlaces.Add(new RoadPlace(site.Id, outpostJoin));
                placeLabels[site.Id] = site.Name;
                existingPlaceIds.Add(site.Id);
            }
        }

        BuiltRoadCount = networkRoads.Count;
        (IReadOnlyList<Road> linkRoads, IReadOnlyList<RoadJunction> junctions) = DeriveConnectedNetwork(
            networkRoads,
            isWet: (x, z) => land.ColumnAt(x, z).IsUnderWater,
            isOnBridgeSpan: IsInsideAnyBridgeSpan);
        for (int i = 0; i < linkRoads.Count; i++)
        {
            Road link = linkRoads[i];
            networkRoads.Add(link);
            roadMetaByName[link.Name] = new ChaosRoadMeta(link, "Road junction", "Junction", "Junction", []);
        }

        TravelNetwork = new RoadNetwork(networkRoads, junctions, networkPlaces);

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
    internal Road BandGrainRoad { get; }
    internal Road BandGrainRoadReturn { get; }
    internal Road? BandRidgeRoad { get; }
    internal Road? BandRidgeRoadReturn { get; }
    internal string BandRidgeRoadLabel { get; } = "Court of Hours road";
    internal Road? BandPorteRoad { get; }
    internal Road? TravelPorteRoad { get; }
    internal int BuiltRoadCount { get; }
    internal RoadNetwork TravelNetwork { get; }
    internal Road PorteRoad { get; }
    internal IReadOnlyDictionary<string, ChaosRoadMeta> RoadMetaByName => roadMetaByName;
    internal IReadOnlyDictionary<string, string> PlaceLabels => placeLabels;
    internal IReadOnlyCollection<ChaosRoadBridge> AllRoadBridges => bridgesByIndex.Values;
    internal double WestGateOutsideMetres { get; }
    internal double WestGateInsideMetres { get; }
    internal double SignpostTravelSeconds => Math.Round(GrainRoad.Length / SignpostWalkSpeed, 3);
    internal double SignpostTravelSecondsAt(double pace) => Math.Round(TravelGrainRoad.Length / (SignpostWalkSpeed / pace), RoadCourse.TimeDigits);
    internal double TravelSpeedAt(double pace) => SignpostWalkSpeed / pace;
    internal DoorSide WatchhouseDoor { get; }
    internal DoorSide NorthbankPost { get; }
    internal DoorSide RedgatePost { get; }
    internal (DoorSide Side, DoorSide Other)[] Links { get; }

    internal ChaosRoadBridge? FindBridge(int bridgeIndex) =>
        bridgesByIndex.TryGetValue(bridgeIndex, out ChaosRoadBridge? bridge) ? bridge : null;

    internal string RoadDisplayName(string roadName) =>
        roadName.StartsWith(FieldRoad.Prefix, StringComparison.Ordinal)
            ? "Across country"
            : roadMetaByName.TryGetValue(roadName, out ChaosRoadMeta? meta) ? meta.DisplayName : roadName;

    internal string PlaceDisplayName(string placeId) =>
        placeLabels.TryGetValue(placeId, out string? label) ? label : placeId;

    internal string DescribeBridgeSide(int bridgeIndex, bool isNorthApproach)
    {
        if (bridgesByIndex.TryGetValue(bridgeIndex, out ChaosRoadBridge? br)
            && roadMetaByName.TryGetValue(br.RoadName, out ChaosRoadMeta? meta))
        {
            return isNorthApproach ? meta.StartLabel : meta.EndLabel;
        }
        return isNorthApproach ? "Northbank" : "Redgate";
    }

    internal bool IsInsideAnyBridgeSpan(Road road, double along)
    {
        if (!roadMetaByName.TryGetValue(road.Name, out ChaosRoadMeta? meta)) return false;
        for (int i = 0; i < meta.Bridges.Count; i++)
        {
            ChaosRoadBridge b = meta.Bridges[i];
            if (along >= b.StartAlong - 0.5 && along <= b.EndAlong + 0.5)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Derives direct bidirectional <see cref="RoadJunction"/>s purely from geometric dry, same-elevation contacts
    /// between distinct built roads whose transfer points genuinely meet within <see cref="RoadTravel"/>'s
    /// <c>0.05 m</c> leg-connection tolerance (<see cref="JunctionTravelToleranceMetres"/>). Never emits a junction
    /// that would throw on <see cref="RoadTravel.SetOut"/>, and never links across water, bridge river spans, or overpasses.
    /// </summary>
    internal static IReadOnlyList<RoadJunction> DeriveJunctions(
        IReadOnlyList<Road> roads,
        Func<double, double, bool> isWet,
        Func<Road, double, bool> isOnBridgeSpan,
        double maxHoriz = JunctionTravelToleranceMetres,
        double maxVertical = JunctionMaxVerticalMetres) =>
        DeriveConnectedNetwork(
            roads,
            isWet,
            isOnBridgeSpan,
            maxHoriz: Math.Min(maxHoriz, JunctionTravelToleranceMetres),
            maxVertical: maxVertical,
            allowLinkRoads: false).Junctions;

    /// <summary>
    /// Derives an executable <see cref="RoadNetwork"/> link set from built roads:
    /// contacts meeting within <see cref="JunctionTravelToleranceMetres"/> (<c>0.022 m</c>) become direct
    /// <see cref="RoadJunction"/>s (merging multi-way crossroads only when EVERY pair of links stays within
    /// <c>0.045 m &lt; 0.05 m</c>), while dry same-elevation near-contacts (<c>0.022 m &lt; dist &lt;= maxHoriz</c>,
    /// such as a paved shoulder apron) are modeled as real traversable connecting <see cref="Road"/> stretches joined
    /// at both ends within <c>0.045 m</c> so every advertised route executes cleanly in both directions through <see cref="RoadTravel"/>.
    /// </summary>
    internal static (IReadOnlyList<Road> LinkRoads, IReadOnlyList<RoadJunction> Junctions) DeriveConnectedNetwork(
        IReadOnlyList<Road> roads,
        Func<double, double, bool> isWet,
        Func<Road, double, bool> isOnBridgeSpan,
        double maxHoriz = JunctionMaxHorizMetres,
        double maxVertical = JunctionMaxVerticalMetres,
        bool allowLinkRoads = true)
    {
        Road[] sorted = [.. roads.OrderBy(r => r.Name, StringComparer.Ordinal)];
        double[][] cumulative = new double[sorted.Length][];
        for (int r = 0; r < sorted.Length; r++)
            cumulative[r] = CumulativeDistances(sorted[r].Points);

        List<(int RoadA, double AlongA, Vector3 PointA, int RoadB, double AlongB, Vector3 PointB, double Horiz)> contacts = [];
        for (int a = 0; a < sorted.Length; a++)
        {
            IReadOnlyList<Vector3> ptsA = sorted[a].Points;
            double[] alongA = cumulative[a];
            for (int b = a + 1; b < sorted.Length; b++)
            {
                if (!string.Equals(sorted[a].Place, sorted[b].Place, StringComparison.Ordinal)) continue;
                IReadOnlyList<Vector3> ptsB = sorted[b].Points;
                double[] alongB = cumulative[b];
                List<(double AlongA, Vector3 PointA, double AlongB, Vector3 PointB, double Horiz)> pairRaw = [];

                for (int i = 0; i + 1 < ptsA.Count; i++)
                {
                    Vector3 a0 = ptsA[i], a1 = ptsA[i + 1];
                    float aMinX = MathF.Min(a0.X, a1.X) - (float)maxHoriz;
                    float aMaxX = MathF.Max(a0.X, a1.X) + (float)maxHoriz;
                    float aMinZ = MathF.Min(a0.Z, a1.Z) - (float)maxHoriz;
                    float aMaxZ = MathF.Max(a0.Z, a1.Z) + (float)maxHoriz;

                    for (int j = 0; j + 1 < ptsB.Count; j++)
                    {
                        Vector3 b0 = ptsB[j], b1 = ptsB[j + 1];
                        if (MathF.Max(b0.X, b1.X) < aMinX || MathF.Min(b0.X, b1.X) > aMaxX) continue;
                        if (MathF.Max(b0.Z, b1.Z) < aMinZ || MathF.Min(b0.Z, b1.Z) > aMaxZ) continue;

                        (double ta, double tb, double dist) = ClosestSegments2D(a0, a1, b0, b1);
                        if (dist > maxHoriz) continue;

                        Vector3 pa = Vector3.Lerp(a0, a1, (float)ta);
                        Vector3 pb = Vector3.Lerp(b0, b1, (float)tb);
                        if (Math.Abs(pa.Y - pb.Y) > maxVertical) continue;

                        double ma = Math.Clamp(alongA[i] + (alongA[i + 1] - alongA[i]) * ta, 0, sorted[a].Length);
                        double mb = Math.Clamp(alongB[j] + (alongB[j + 1] - alongB[j]) * tb, 0, sorted[b].Length);
                        if (isOnBridgeSpan(sorted[a], ma) || isOnBridgeSpan(sorted[b], mb)) continue;

                        Vector3 mid = 0.5f * (pa + pb);
                        if (isWet(pa.X, pa.Z) || isWet(pb.X, pb.Z) || isWet(mid.X, mid.Z)) continue;
                        if (dist > 0.5 && (isWet(0.75 * pa.X + 0.25 * pb.X, 0.75 * pa.Z + 0.25 * pb.Z)
                            || isWet(0.25 * pa.X + 0.75 * pb.X, 0.25 * pa.Z + 0.75 * pb.Z)))
                            continue;

                        pairRaw.Add((ma, pa, mb, pb, dist));
                    }
                }

                if (pairRaw.Count == 0) continue;
                pairRaw.Sort((x, y) =>
                {
                    int cmp = x.Horiz.CompareTo(y.Horiz);
                    if (cmp != 0) return cmp;
                    cmp = x.AlongA.CompareTo(y.AlongA);
                    return cmp != 0 ? cmp : x.AlongB.CompareTo(y.AlongB);
                });

                List<(double AlongA, double AlongB)> pairKept = [];
                foreach (var cand in pairRaw)
                {
                    if (pairKept.Any(k => Math.Abs(k.AlongA - cand.AlongA) < 25.0 && Math.Abs(k.AlongB - cand.AlongB) < 25.0))
                        continue;
                    pairKept.Add((cand.AlongA, cand.AlongB));
                    contacts.Add((a, cand.AlongA, cand.PointA, b, cand.AlongB, cand.PointB, cand.Horiz));
                }
            }
        }

        if (contacts.Count == 0) return ([], []);

        contacts.Sort((x, y) =>
        {
            int cmp = x.Horiz.CompareTo(y.Horiz);
            if (cmp != 0) return cmp;
            cmp = x.RoadA.CompareTo(y.RoadA);
            if (cmp != 0) return cmp;
            cmp = x.RoadB.CompareTo(y.RoadB);
            if (cmp != 0) return cmp;
            cmp = x.AlongA.CompareTo(y.AlongA);
            return cmp != 0 ? cmp : x.AlongB.CompareTo(y.AlongB);
        });

        List<Road> linkRoads = [];
        List<List<(Road Road, double Metres, Vector3 Point)>> groups = [];

        // Pass 1: exact direct contacts (within 0.022 m — half of RoadTravel's 0.05 m tolerance so multi-way merges
        // stay strictly <= 0.045 m pairwise by the triangle inequality without ever colliding on the same road).
        const double groupPairTolerance = 0.045;
        foreach (var c in contacts)
        {
            Road roadA = sorted[c.RoadA], roadB = sorted[c.RoadB];
            Vector3 actualA = roadA.At(c.AlongA).Feet;
            Vector3 actualB = roadB.At(c.AlongB).Feet;
            double actualHoriz = double.Hypot((double)actualA.X - actualB.X, (double)actualA.Z - actualB.Z);
            if (actualHoriz <= JunctionTravelToleranceMetres)
                AddDirectLink(groups, (roadA, c.AlongA, actualA), (roadB, c.AlongB, actualB), groupPairTolerance, maxVertical);
        }

        // Pass 2: dry same-elevation near-contacts (JunctionTravelToleranceMetres < dist <= maxHoriz) become real traversable
        // connecting stretches — unless both roads already directly join a common built road right there.
        if (allowLinkRoads)
        {
            foreach (var c in contacts)
            {
                Road roadA = sorted[c.RoadA], roadB = sorted[c.RoadB];
                Vector3 actualA = roadA.At(c.AlongA).Feet;
                Vector3 actualB = roadB.At(c.AlongB).Feet;
                double actualHoriz = double.Hypot((double)actualA.X - actualB.X, (double)actualA.Z - actualB.Z);
                if (actualHoriz <= JunctionTravelToleranceMetres || actualHoriz > maxHoriz) continue;
                if (AlreadyLinkedViaCommonRoad(groups, roadA, c.AlongA, roadB, c.AlongB, maxHoriz * 2.0))
                    continue;

                string linkName = string.Create(CultureInfo.InvariantCulture,
                    $"{JunctionLinkRoadPrefix}{roadA.Name}-{roadB.Name}-{linkRoads.Count + 1}");
                Road linkRoad = new(linkName, roadA.Place, [actualA, actualB]);
                linkRoads.Add(linkRoad);
                AddDirectLink(groups, (roadA, c.AlongA, actualA), (linkRoad, 0.0, linkRoad.At(0.0).Feet), groupPairTolerance, maxVertical);
                AddDirectLink(groups, (linkRoad, linkRoad.Length, linkRoad.At(linkRoad.Length).Feet), (roadB, c.AlongB, actualB), groupPairTolerance, maxVertical);
            }
        }

        List<RoadJunction> result = [];
        for (int g = 0; g < groups.Count; g++)
        {
            List<(Road Road, double Metres, Vector3 Point)> group = groups[g];
            if (group.Count < 2) continue;
            group.Sort((x, y) => string.CompareOrdinal(x.Road.Name, y.Road.Name));
            List<OnRoad> links = [.. group.Select(entry => new OnRoad(entry.Road, Math.Clamp(entry.Metres, 0, entry.Road.Length)))];
            string jName = string.Create(CultureInfo.InvariantCulture,
                $"junction-{group[0].Road.Name}-{group[1].Road.Name}-{g + 1}");
            result.Add(new RoadJunction(jName, links));
        }
        return (linkRoads, result);

        static bool AlreadyLinkedViaCommonRoad(
            List<List<(Road Road, double Metres, Vector3 Point)>> groups,
            Road roadA, double alongA, Road roadB, double alongB, double maxSpan)
        {
            for (int ga = 0; ga < groups.Count; ga++)
            {
                if (!GroupHasRoadNear(groups[ga], roadA, alongA, 0.1)) continue;
                for (int gb = 0; gb < groups.Count; gb++)
                {
                    if (!GroupHasRoadNear(groups[gb], roadB, alongB, 0.1)) continue;
                    if (ga == gb) return true;
                    foreach (var ea in groups[ga])
                    foreach (var eb in groups[gb])
                        if (ReferenceEquals(ea.Road, eb.Road) && Math.Abs(ea.Metres - eb.Metres) <= maxSpan)
                            return true;
                }
            }
            return false;
        }

        static bool GroupHasRoadNear(List<(Road Road, double Metres, Vector3 Point)> group, Road road, double along, double tol)
        {
            for (int i = 0; i < group.Count; i++)
                if (ReferenceEquals(group[i].Road, road) && Math.Abs(group[i].Metres - along) <= tol)
                    return true;
            return false;
        }

        static void AddDirectLink(
            List<List<(Road Road, double Metres, Vector3 Point)>> groups,
            (Road Road, double Metres, Vector3 Point) left,
            (Road Road, double Metres, Vector3 Point) right,
            double pairTol,
            double maxVertical)
        {
            int matchL = FindCompatibleGroup(groups, left, pairTol, maxVertical);
            int matchR = FindCompatibleGroup(groups, right, pairTol, maxVertical);

            if (matchL >= 0 && matchL == matchR)
            {
                AddMemberIfMissing(groups[matchL], left);
                AddMemberIfMissing(groups[matchL], right);
                return;
            }
            if (matchL >= 0 && matchR < 0 && CanAddToGroup(groups[matchL], right, pairTol, maxVertical))
            {
                AddMemberIfMissing(groups[matchL], left);
                AddMemberIfMissing(groups[matchL], right);
                return;
            }
            if (matchR >= 0 && matchL < 0 && CanAddToGroup(groups[matchR], left, pairTol, maxVertical))
            {
                AddMemberIfMissing(groups[matchR], right);
                AddMemberIfMissing(groups[matchR], left);
                return;
            }
            if (matchL >= 0 && matchR >= 0 && CanMergeGroups(groups[matchL], groups[matchR], pairTol, maxVertical))
            {
                int keep = Math.Min(matchL, matchR);
                int drop = Math.Max(matchL, matchR);
                foreach (var entry in groups[drop]) AddMemberIfMissing(groups[keep], entry);
                AddMemberIfMissing(groups[keep], left);
                AddMemberIfMissing(groups[keep], right);
                groups.RemoveAt(drop);
                return;
            }

            // Cannot safely merge without shifting an existing transfer point past pairTol -> keep as a distinct exact junction.
            groups.Add([left, right]);
        }

        static int FindCompatibleGroup(
            List<List<(Road Road, double Metres, Vector3 Point)>> groups,
            (Road Road, double Metres, Vector3 Point) cand,
            double pairTol,
            double maxVertical)
        {
            for (int i = 0; i < groups.Count; i++)
            {
                List<(Road Road, double Metres, Vector3 Point)> group = groups[i];
                bool sharesRoadHere = false;
                for (int j = 0; j < group.Count; j++)
                {
                    if (ReferenceEquals(group[j].Road, cand.Road)
                        && Math.Abs(group[j].Metres - cand.Metres) <= pairTol)
                    {
                        sharesRoadHere = true;
                        break;
                    }
                }
                if (sharesRoadHere && CanAddToGroup(group, cand, pairTol, maxVertical))
                    return i;
            }
            return -1;
        }

        static bool CanAddToGroup(
            List<(Road Road, double Metres, Vector3 Point)> group,
            (Road Road, double Metres, Vector3 Point) cand,
            double pairTol,
            double maxVertical)
        {
            for (int i = 0; i < group.Count; i++)
            {
                var ex = group[i];
                if (ReferenceEquals(ex.Road, cand.Road)
                    && Math.Abs(ex.Metres - cand.Metres) > pairTol)
                    return false;
                if (double.Hypot((double)ex.Point.X - cand.Point.X, (double)ex.Point.Z - cand.Point.Z) > pairTol)
                    return false;
                if (Math.Abs(ex.Point.Y - cand.Point.Y) > maxVertical)
                    return false;
            }
            return true;
        }

        static bool CanMergeGroups(
            List<(Road Road, double Metres, Vector3 Point)> a,
            List<(Road Road, double Metres, Vector3 Point)> b,
            double pairTol,
            double maxVertical)
        {
            for (int i = 0; i < b.Count; i++)
                if (!CanAddToGroup(a, b[i], pairTol, maxVertical))
                    return false;
            return true;
        }

        static void AddMemberIfMissing(
            List<(Road Road, double Metres, Vector3 Point)> group,
            (Road Road, double Metres, Vector3 Point) cand)
        {
            for (int i = 0; i < group.Count; i++)
                if (ReferenceEquals(group[i].Road, cand.Road))
                    return;
            group.Add(cand);
        }
    }

    private static Road BuildDistrictTravelRoad(ChaosLand land, string roadName, LevelRoad approach, out List<ChaosRoadBridge> roadBridges)
    {
        roadBridges = [];
        IReadOnlyList<RoadPoint> line = approach.Line;
        List<Vector3> pts = new(line.Count);
        List<double> rawAlongs = new(line.Count);
        for (int i = 0; i < line.Count; i++)
        {
            RoadPoint p = line[i];
            Vector3 v = new((float)p.X, (float)ChaosVoxelPitch.Snap(p.Height, ChaosVoxelPitch.Medium), (float)p.Z);
            if (pts.Count > 0 && double.Hypot((double)pts[^1].X - v.X, (double)pts[^1].Z - v.Z) < 1e-4) continue;
            pts.Add(v);
            rawAlongs.Add(p.Along);
        }
        if (pts.Count < 2)
        {
            RoadPoint first = line[0], last = line[^1];
            pts =
            [
                new((float)first.X, (float)ChaosVoxelPitch.Snap(first.Height, ChaosVoxelPitch.Medium), (float)first.Z),
                new((float)last.X, (float)ChaosVoxelPitch.Snap(last.Height, ChaosVoxelPitch.Medium), (float)last.Z),
            ];
            rawAlongs = [first.Along, last.Along];
        }

        double[] polyAlongs = CumulativeDistances(pts);
        double polyLen = polyAlongs[^1];
        List<Gate> gates = [];
        foreach (RoadCrossing crossing in approach.Crossings)
        {
            if (crossing.Ford || double.IsNegativeInfinity(crossing.WaterSurface)) continue;
            if (!land.TryGetBridgeIndex(crossing, out int bIdx)) continue;

            double startAlong = MapAlongToPolyline(rawAlongs, polyAlongs, crossing.From.Along);
            double endAlong = MapAlongToPolyline(rawAlongs, polyAlongs, crossing.To.Along);
            if (endAlong < startAlong) (startAlong, endAlong) = (endAlong, startAlong);
            double dNorth = Math.Clamp(startAlong - 2.0, 0.5, Math.Max(0.5, polyLen - 0.5));
            double dSouth = Math.Clamp(endAlong + 2.0, 0.5, Math.Max(0.5, polyLen - 0.5));
            gates.Add(new Gate(BridgeNorthGateName(bIdx), dNorth));
            gates.Add(new Gate(BridgeSouthGateName(bIdx), dSouth));

            double mx = 0.5 * (crossing.From.X + crossing.To.X);
            double mz = 0.5 * (crossing.From.Z + crossing.To.Z);
            double deckY = ChaosVoxelPitch.Snap(Math.Max(crossing.From.Height, crossing.To.Height), ChaosVoxelPitch.Medium);
            roadBridges.Add(new ChaosRoadBridge(
                bIdx, roadName, startAlong, endAlong, mx, mz, deckY, Math.Max(0.5, endAlong - startAlong)));
        }
        gates.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        return new Road(roadName, ChaosMap.Valley, pts, gates);
    }

    private static bool TryFindDirectSiteRoadJoin(ChaosLand land, IReadOnlyList<Road> roads, ChaosSite site, out OnRoad bestJoin)
    {
        bestJoin = default;
        double bestDist = double.PositiveInfinity;
        Vector3 bestFeet = default;
        for (int r = 0; r < roads.Count; r++)
        {
            Road road = roads[r];
            double along = ProjectSingleRoad(road, site.X, site.Z, out Vector3 feet, out double dist);
            if (dist > OutpostJoinMaxMetres || dist >= bestDist) continue;
            if (Math.Abs(feet.Y - site.Elevation) > 2.5) continue;
            // Ensure dry ground between site and road point (no joining across water).
            if (land.ColumnAt(feet.X, feet.Z).IsUnderWater || land.ColumnAt(0.5 * (site.X + feet.X), 0.5 * (site.Z + feet.Z)).IsUnderWater)
                continue;
            bestDist = dist;
            bestFeet = feet;
            bestJoin = new OnRoad(road, along);
        }
        return double.IsFinite(bestDist) && !land.ColumnAt(bestFeet.X, bestFeet.Z).IsUnderWater;
    }

    private static double MapAlongToPolyline(List<double> rawAlongs, double[] polyAlongs, double targetRawAlong)
    {
        if (polyAlongs.Length == 0) return 0;
        if (targetRawAlong <= rawAlongs[0]) return polyAlongs[0];
        if (targetRawAlong >= rawAlongs[^1]) return polyAlongs[^1];
        for (int i = 0; i + 1 < rawAlongs.Count; i++)
        {
            double a = rawAlongs[i], b = rawAlongs[i + 1];
            if (targetRawAlong >= a && targetRawAlong <= b)
            {
                double frac = b > a + 1e-9 ? (targetRawAlong - a) / (b - a) : 0;
                return polyAlongs[i] + (polyAlongs[i + 1] - polyAlongs[i]) * frac;
            }
        }
        return polyAlongs[^1];
    }

    private static double[] CumulativeDistances(IReadOnlyList<Vector3> pts)
    {
        double[] c = new double[pts.Count];
        for (int i = 1; i < pts.Count; i++)
            c[i] = c[i - 1] + double.Hypot((double)pts[i].X - pts[i - 1].X, (double)pts[i].Z - pts[i - 1].Z);
        return c;
    }

    private static (double Ta, double Tb, double Dist) ClosestSegments2D(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
    {
        double ux = (double)a1.X - a0.X, uz = (double)a1.Z - a0.Z;
        double vx = (double)b1.X - b0.X, vz = (double)b1.Z - b0.Z;
        double wx = (double)a0.X - b0.X, wz = (double)a0.Z - b0.Z;
        double a = ux * ux + uz * uz;
        double b = ux * vx + uz * vz;
        double c = vx * vx + vz * vz;
        double d = ux * wx + uz * wz;
        double e = vx * wx + vz * wz;
        double denom = a * c - b * b;
        double sN, sD = denom;
        double tN, tD = denom;

        if (denom < 1e-9)
        {
            sN = 0; sD = 1;
            tN = e; tD = c;
        }
        else
        {
            sN = b * e - c * d;
            tN = a * e - b * d;
            if (sN < 0) { sN = 0; tN = e; tD = c; }
            else if (sN > sD) { sN = sD; tN = e + b; tD = c; }
        }

        if (tN < 0)
        {
            tN = 0;
            if (-d < 0) sN = 0;
            else if (-d > a) sN = sD;
            else { sN = -d; sD = a; }
        }
        else if (tN > tD)
        {
            tN = tD;
            if ((-d + b) < 0) sN = 0;
            else if ((-d + b) > a) sN = sD;
            else { sN = -d + b; sD = a; }
        }

        double sc = Math.Abs(sN) < 1e-9 ? 0 : sN / sD;
        double tc = Math.Abs(tN) < 1e-9 ? 0 : tN / tD;
        double dx = wx + sc * ux - tc * vx;
        double dz = wz + sc * uz - tc * vz;
        return (sc, tc, Math.Sqrt(dx * dx + dz * dz));
    }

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
    internal const string NetworkApproachRoadPrefix = "road-approach:";

    /// <summary>
    /// Projects a world (X, Z) point onto <see cref="TravelGrainRoad"/> across the entire polyline.
    /// When <paramref name="skipDestroyedBridges"/> is false, uses strictly static charted geometry (never reading live voxel edits or bridge breaks).
    /// When true, avoids snapping onto destroyed bridge spans or water, falling back to the nearest dry bank approach.
    /// </summary>
    internal double ProjectGrainRoad(double worldX, double worldZ, out Vector3 roadFeet, out double horizontalDistance, bool skipDestroyedBridges = false) =>
        ProjectRoad(TravelGrainRoad, worldX, worldZ, out roadFeet, out horizontalDistance, skipDestroyedBridges);

    /// <summary>
    /// Projects a world (X, Z) point onto the nearest built road in <see cref="TravelNetwork"/>.
    /// When <paramref name="skipDestroyedBridges"/> is false, uses strictly static charted geometry.
    /// </summary>
    internal OnRoad? ProjectNetworkRoad(double worldX, double worldZ, out Vector3 roadFeet, out double horizontalDistance, bool skipDestroyedBridges = false)
    {
        OnRoad? best = null;
        Vector3 bestFeet = Vector3.Zero;
        double bestDist = double.PositiveInfinity;

        IReadOnlyList<Road> roads = TravelNetwork.Roads;
        for (int i = 0; i < roads.Count; i++)
        {
            Road road = roads[i];
            if (IsJunctionLinkRoad(road.Name)) continue;
            double bestDistSqBound = double.IsFinite(bestDist) ? bestDist * bestDist : double.PositiveInfinity;
            double along = ProjectRoad(road, worldX, worldZ, out Vector3 feet, out double dist, skipDestroyedBridges, bestDistSqBound);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestFeet = feet;
                best = new OnRoad(road, along);
            }
        }
        roadFeet = bestFeet;
        horizontalDistance = bestDist;
        return best;
    }

    private double ProjectRoad(Road road, double worldX, double worldZ, out Vector3 roadFeet, out double horizontalDistance, bool skipDestroyedBridges, double maxDistSq = double.PositiveInfinity)
    {
        IReadOnlyList<Vector3> pts = road.Points;
        double bestAlong = 0;
        double bestDistSq = maxDistSq;
        Vector3 bestFeet = pts.Count > 0 ? pts[0] : Vector3.Zero;
        double segStart = 0;
        IReadOnlyList<ChaosRoadBridge>? roadBridges = roadMetaByName.TryGetValue(road.Name, out ChaosRoadMeta? meta)
            ? meta.Bridges
            : null;

        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            double dx = b.X - a.X, dz = b.Z - a.Z;
            double lenSq = dx * dx + dz * dz;
            double segLen = Math.Sqrt(lenSq);
            double t = lenSq > 1e-9 ? Math.Clamp(((worldX - a.X) * dx + (worldZ - a.Z) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double px = a.X + dx * t;
            double pz = a.Z + dz * t;
            double ex = worldX - px, ez = worldZ - pz;
            double dSq = ex * ex + ez * ez;

            if (dSq < bestDistSq)
            {
                double along = segStart + segLen * t;
                if (!skipDestroyedBridges || !IsDestroyedBridgeOrWaterSpan(roadBridges, along, px, pz))
                {
                    double py = a.Y + (b.Y - a.Y) * t;
                    bestDistSq = dSq;
                    bestAlong = along;
                    bestFeet = new Vector3((float)px, (float)py, (float)pz);
                }
            }
            segStart += segLen;
        }

        if (skipDestroyedBridges && roadBridges is not null)
        {
            for (int i = 0; i < roadBridges.Count; i++)
            {
                ChaosRoadBridge br = roadBridges[i];
                if (!Land.IsBridgeDestroyed(br.Index)) continue;
                ConsiderDryCandidate(Math.Clamp(br.StartAlong - 2.0, 0, road.Length));
                ConsiderDryCandidate(Math.Clamp(br.EndAlong + 2.0, 0, road.Length));
            }
        }

        roadFeet = bestFeet;
        horizontalDistance = bestDistSq < maxDistSq ? Math.Sqrt(bestDistSq) : double.PositiveInfinity;
        return Math.Clamp(bestAlong, 0, road.Length);

        void ConsiderDryCandidate(double candAlong)
        {
            Spot s = road.At(candAlong);
            double ex = worldX - s.Feet.X, ez = worldZ - s.Feet.Z;
            double dSq = ex * ex + ez * ez;
            if (dSq >= bestDistSq) return;
            if (Land.ColumnAt(s.Feet.X, s.Feet.Z).IsUnderWater) return;
            bestDistSq = dSq;
            bestAlong = candAlong;
            bestFeet = s.Feet;
        }
    }

    private static double ProjectSingleRoad(Road road, double worldX, double worldZ, out Vector3 roadFeet, out double horizontalDistance)
    {
        IReadOnlyList<Vector3> pts = road.Points;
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
            double px = a.X + dx * t, py = a.Y + (b.Y - a.Y) * t, pz = a.Z + dz * t;
            double ex = worldX - px, ez = worldZ - pz;
            double dSq = ex * ex + ez * ez;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestAlong = segStart + segLen * t;
                bestFeet = new Vector3((float)px, (float)py, (float)pz);
            }
            segStart += segLen;
        }
        roadFeet = bestFeet;
        horizontalDistance = double.IsFinite(bestDistSq) ? Math.Sqrt(bestDistSq) : double.PositiveInfinity;
        return Math.Clamp(bestAlong, 0, road.Length);
    }

    private bool IsDestroyedBridgeOrWaterSpan(IReadOnlyList<ChaosRoadBridge>? roadBridges, double along, double wx, double wz)
    {
        if (roadBridges is not null)
        {
            for (int i = 0; i < roadBridges.Count; i++)
            {
                ChaosRoadBridge br = roadBridges[i];
                if (along >= br.StartAlong && along <= br.EndAlong && Land.IsBridgeDestroyed(br.Index))
                    return true;
            }
        }
        return Land.ColumnAt(wx, wz).IsUnderWater;
    }

    /// <summary>
    /// Preserves the physical approach side when an on-foot player joins between a bank/gate checkpoint and
    /// its obstacle (bridge abutment on any road or Redgate West Gate leaf). Uses strictly static charted geometry so
    /// unseen breaks never leak into previews while travel toward an obstacle always passes through its
    /// approaching checkpoint and retreat away from the obstacle remains unobstructed.
    /// </summary>
    internal double PreserveObstacleApproachSide(double joinAlong, double targetMetres) =>
        PreserveObstacleApproachSide(new OnRoad(TravelGrainRoad, joinAlong), targetMetres);

    internal double PreserveObstacleApproachSide(OnRoad join, double targetMetres)
    {
        Road road = join.Road;
        double joinAlong = join.Metres;
        double len = road.Length;
        if (roadMetaByName.TryGetValue(road.Name, out ChaosRoadMeta? meta))
        {
            for (int i = 0; i < meta.Bridges.Count; i++)
            {
                ChaosRoadBridge br = meta.Bridges[i];
                double dNorth = Math.Clamp(br.StartAlong - 2.0, 0.5, Math.Max(0.5, len - 0.5));
                double dSouth = Math.Clamp(br.EndAlong + 2.0, 0.5, Math.Max(0.5, len - 0.5));
                if (joinAlong > dNorth && joinAlong <= br.StartAlong + 0.5)
                    return targetMetres > joinAlong ? dNorth : joinAlong;
                if (joinAlong >= br.EndAlong - 0.5 && joinAlong < dSouth)
                    return targetMetres < joinAlong ? dSouth : joinAlong;
            }
        }

        if (road.Name == ChaosMap.TravelGrainRoadName)
        {
            double wgOut = WestGateOutsideMetres;
            double wgIn = WestGateInsideMetres;
            if (wgOut < wgIn && joinAlong > wgOut && joinAlong < wgIn)
            {
                double wgLeaf = 0.5 * (wgOut + wgIn);
                if (joinAlong <= wgLeaf)
                    return targetMetres > joinAlong ? wgOut : joinAlong;
                return targetMetres < joinAlong ? wgIn : joinAlong;
            }
        }
        return joinAlong;
    }

    /// <summary>Builds a deterministic 2-point off-road approach leg onto <paramref name="join"/> so stepping onto any road counts as part of the trip.</summary>
    internal Road BuildApproachRoad(Vector3 fromValleyFeet, double joinMetres) =>
        BuildApproachRoad(fromValleyFeet, new OnRoad(TravelGrainRoad, Math.Clamp(joinMetres, 0, TravelGrainRoad.Length)));

    internal Road BuildApproachRoad(Vector3 fromValleyFeet, OnRoad join)
    {
        double clamped = Math.Clamp(join.Metres, 0, join.Road.Length);
        Spot target = join.Road.At(clamped);
        string name = join.Road.Name == ChaosMap.TravelGrainRoadName
            ? string.Create(CultureInfo.InvariantCulture,
                $"{ApproachRoadPrefix}{fromValleyFeet.X:R}|{fromValleyFeet.Y:R}|{fromValleyFeet.Z:R}|{clamped:R}")
            : string.Create(CultureInfo.InvariantCulture,
                $"{NetworkApproachRoadPrefix}{fromValleyFeet.X:R}|{fromValleyFeet.Y:R}|{fromValleyFeet.Z:R}|{join.Road.Name}|{clamped:R}");
        return new Road(name, ChaosMap.Valley, [fromValleyFeet, target.Feet]);
    }

    /// <summary>Reconstructs a saved off-road approach leg by name for <see cref="RoadTravel.Restore"/>.</summary>
    internal bool TryParseApproachRoad(string name, out Road? road, out OnRoad join)
    {
        road = null;
        join = default;
        if (name.StartsWith(ApproachRoadPrefix, StringComparison.Ordinal))
        {
            string[] parts = name[ApproachRoadPrefix.Length..].Split('|');
            if (parts.Length != 4) return false;
            if (!TryParseCoords(parts[0], parts[1], parts[2], out Vector3 from)
                || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double jm)
                || !double.IsFinite(jm))
                return false;
            double clamped = Math.Clamp(jm, 0, TravelGrainRoad.Length);
            join = new OnRoad(TravelGrainRoad, clamped);
            road = new Road(name, ChaosMap.Valley, [from, join.At().Feet]);
            return true;
        }
        if (name.StartsWith(NetworkApproachRoadPrefix, StringComparison.Ordinal))
        {
            string[] parts = name[NetworkApproachRoadPrefix.Length..].Split('|');
            if (parts.Length != 5) return false;
            if (!TryParseCoords(parts[0], parts[1], parts[2], out Vector3 from)
                || !TravelNetwork.TryGetRoad(parts[3], out Road? targetRoad) || targetRoad is null
                || !double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double jm)
                || !double.IsFinite(jm))
                return false;
            double clamped = Math.Clamp(jm, 0, targetRoad.Length);
            join = new OnRoad(targetRoad, clamped);
            road = new Road(name, ChaosMap.Valley, [from, join.At().Feet]);
            return true;
        }
        return false;

        static bool TryParseCoords(string sx, string sy, string sz, out Vector3 pt)
        {
            pt = Vector3.Zero;
            if (!float.TryParse(sx, NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(sy, NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(sz, NumberStyles.Float, CultureInfo.InvariantCulture, out float z)
                || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
                return false;
            pt = new Vector3(x, y, z);
            return true;
        }
    }

    internal bool TryParseApproachRoad(string name, out Road? road, out double joinMetres)
    {
        if (TryParseApproachRoad(name, out road, out OnRoad join))
        {
            joinMetres = join.Metres;
            return true;
        }
        joinMetres = 0;
        return false;
    }

    /// <summary>Describes which town, dry river bank, gate side, or road stretch a road position corresponds to.</summary>
    internal string DescribeBankAt(double alongMetres, string? heldGateName = null) =>
        DescribeBankAt(new OnRoad(TravelGrainRoad, Math.Clamp(alongMetres, 0, TravelGrainRoad.Length)), heldGateName);

    internal string DescribeBankAt(OnRoad position, string? heldGateName = null)
    {
        if (!string.IsNullOrEmpty(heldGateName))
        {
            if (heldGateName == ChaosMap.WestGateOutsideId) return "Outside Redgate West Gate";
            if (heldGateName == ChaosMap.WestGateInsideId) return "Inside Redgate West Gate";
            if (TryParseTravelBridgeGate(heldGateName, out int bIdx, out bool isNorth))
                return $"{DescribeBridgeSide(bIdx, isNorth)} dry bank of Bridge #{bIdx}";
            if (ChaosOpenGround.TryParseBridgeCrossing(heldGateName, out int fbIdx))
                return $"Dry approach to Bridge #{fbIdx}";
            if (FieldRoad.TryParseAreaGate(heldGateName, out ulong areaId) && areaId == ChaosOpenGround.WestGateAreaId)
                return "Redgate West Gate";
        }

        Road road = position.Road;
        if (FieldRoad.IsFieldRoad(road))
            return DescribeOpenGroundAt(position.At().Feet);
        double alongMetres = position.Metres;
        if (roadMetaByName.TryGetValue(road.Name, out ChaosRoadMeta? meta))
        {
            if (alongMetres <= 30.0) return meta.StartLabel;
            if (alongMetres >= road.Length - 22.0) return meta.EndLabel;
            for (int i = 0; i < meta.Bridges.Count; i++)
            {
                ChaosRoadBridge br = meta.Bridges[i];
                if (alongMetres >= br.StartAlong - 18.0 && alongMetres <= br.StartAlong + 0.5)
                    return $"{meta.StartLabel} bank of Bridge #{br.Index}";
                if (alongMetres >= br.EndAlong - 0.5 && alongMetres <= br.EndAlong + 18.0)
                    return $"{meta.EndLabel} bank of Bridge #{br.Index}";
            }
            if (road.Name == ChaosMap.TravelGrainRoadName)
            {
                double westOut = Math.Clamp(Land.WestGateOutboundMetres, 1.0, TravelGrainRoad.Length - 1.0);
                if (Math.Abs(alongMetres - westOut) <= 12.0)
                    return alongMetres <= westOut + 0.5 ? "Outside Redgate West Gate" : "Inside Redgate West Gate";
            }
            return meta.DisplayName;
        }
        return "Valley road";
    }

    internal string DescribeOpenGroundAt(Vector3 worldFeet)
    {
        if (double.Hypot(worldFeet.X - RedgateOrigin.X, worldFeet.Z - RedgateOrigin.Z) <= 32.0) return "Redgate";
        if (double.Hypot(worldFeet.X - NorthbankOrigin.X, worldFeet.Z - NorthbankOrigin.Z) <= 32.0) return "Northbank";
        if (double.Hypot(worldFeet.X - Land.WinterPorte.GateWorld.X, worldFeet.Z - Land.WinterPorte.GateWorld.Z) <= 45.0)
            return ChaosPorteSite.SiteName;
        foreach (ChaosSite site in Land.Sites)
        {
            if (double.Hypot(worldFeet.X - site.X, worldFeet.Z - site.Z) <= 35.0)
                return site.Name;
        }
        return "Open country";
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
    internal const string GrainWagonId = "grain-wagon", RoadBandId = "road-band", WestGateId = "west-gate", WestGateLeverId = "west-gate-lever", GranaryBinId = "granary-bin",
        RedgateChestId = "redgate-chest", RangeChestId = "range-chest";
    internal const string WestGateOutsideId = "west-gate-outside", WestGateInsideId = "west-gate-inside";
    internal const string GrainRoadName = "northbank-to-redgate";
    internal const string GrainRoadReturnName = "redgate-to-northbank";
    internal const string BandPorteRoadName = "band-porte-inbound";
    internal const string BandRidgeRoadName = "band-ridge-out";
    internal const string BandRidgeRoadReturnName = "band-ridge-back";
    internal const string BandGrainRoadName = "band-grain-south";
    internal const string BandGrainRoadReturnName = "band-grain-north";
    internal const string TravelGrainRoadName = "grain-road";
    internal const string TravelPorteRoadName = "porte-road";
    internal const string DistrictRoadPrefix = "way-";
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
