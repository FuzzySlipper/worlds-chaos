using System.Globalization;
using System.Numerics;
using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>One earned secondary country road (outpost spur or cross-link byway) graded after the primary and district roads.</summary>
internal sealed record ChaosSecondaryRoad(
    string Id,
    string DisplayName,
    string StartLabel,
    string EndLabel,
    LevelRoad Road,
    bool IsCrossLink);

/// <summary>Combined output of <see cref="DistrictRoads.Connect"/>: bridge spans plus any earned secondary country roads.</summary>
internal readonly record struct DistrictRoadResult(
    List<ChaosRoadSegment> BridgeSpans,
    List<ChaosSecondaryRoad> SecondaryRoads);

// Grow out from the two existing roads. The next town joins a dry point
// on an actual graded line, including branches laid down earlier in this pass.
internal static class DistrictRoads
{
    private const double SecondaryMaxCut = 10.0;
    private const double SecondaryMaxFill = 10.0;
    private const double SecondaryMaxSteepest = 0.20;
    private const double SecondaryMaxBridgeLength = 70.0;
    private const int SecondaryMaxBridgesPerRoad = 2;
    private const double OutpostMaxStraightDistance = 1550.0;
    private const double OutpostMaxRoadLength = 2200.0;
    private const double CrossLinkMinStraightDistance = 420.0;
    private const double CrossLinkMaxStraightDistance = 2400.0;
    private const double CrossLinkDisconnectedMaxStraight = 1800.0;
    private const double CrossLinkMaxRoadLength = 3400.0;
    private const double CrossLinkMinShortenRatio = 1.50;
    private const double CrossLinkMinSavedMetres = 700.0;
    private const int MaxOutpostSpurs = 2;
    private const int MaxCrossLinks = 2;
    private const double SecondaryHalfWidth = 1.30;
    private const double SecondarySkirt = 0.65;
    private const double SecondaryReach = SecondaryHalfWidth + SecondarySkirt;
    private const double SecondaryJoinVerticalLimit = 0.60;

    internal static DistrictRoadResult Connect(
        ChaosTownSite[] sites,
        WalkedGround ground,
        TrailGround trails,
        ulong seed,
        ChaosSite[] oldSites,
        ChaosPorteSite harbour,
        IReadOnlyList<ChaosRoadSegment> existing,
        Dictionary<RoadCrossing, int> bridges,
        IReadOnlyList<Vector3>? primaryRoadPoints = null,
        IReadOnlyDictionary<string, ChaosSitePad>? padMap = null,
        bool includeSecondary = true)
    {
        var spans = new List<ChaosRoadSegment>();
        var junctions = new List<TrailPlace>();
        var grid = trails.Grid;
        // Reserve space for yards and turning at the gate. A route passing
        // a town should not run through the back of one of its houses.
        foreach (var s in sites.Append(ChaosTownSite.Harbour(harbour)))
            Close(s.Origin.X - 10, s.Origin.Z - 10, s.Origin.X + s.Width + 10, s.Origin.Z + s.Depth + 10);
        foreach (var s in oldSites) Close(s.X - 50, s.Z - 50, s.X + 50, s.Z + 50);
        var router = new TrailRouter(trails, new TrailSettings { Trodden = 1 });
        var paths = new TrailPaths(router.Network, seed ^ 0x56414C4C4559UL, new TrailPathSettings { Strays = 2 });
        foreach (var segment in existing)
            if (!segment.IsBridge) Junction(segment.X0, segment.Z0);

        var waiting = sites.ToList();
        while (waiting.Count != 0 && junctions.Count > 0)
        {
            var site = waiting.MinBy(s => junctions.Min(j => Distance(s, j)))!;
            waiting.Remove(site);
            double x = site.Origin.X + site.Width * .5, north = site.Origin.Z;
            var start = new TrailPlace(site.Set, x, north - 28);
            foreach (var end in junctions.OrderBy(j => Distance(site, j)).Take(16))
            {
                var route = router.Link(start, end);
                if (route == null) continue;
                var line = new List<(double X, double Z)> { (x, north - 3), (x, north - 14) };
                foreach (var p in paths.Along(route.Nodes))
                {
                    var last = line[^1];
                    if (Math.Abs(last.X - p.X) + Math.Abs(last.Z - p.Z) >= 5) line.Add(p);
                }
                if (line[^1] != (end.X, end.Z)) line.Add((end.X, end.Z));
                var road = ground.Plan("way-" + site.Set, line, new RoadRules
                    { HalfWidth = 2, Skirt = 3, Steepest = .11, FordTo = 0, Clearance = 1 });
                // A close junction across a ridge can require cutting through the hill.
                if (road.MostCut > 10 || road.MostFilled > 10 || road.Steepest > .20) continue;
                if (road.Crossings.Any(c => c.Water == WaterKind.Sea || c.Length > 70)) continue;
                ground.Add(road);
                site.Approach = road;
                AddBridgeSpans(road, bridges, spans);
                foreach (var p in road.Line)
                    if (p.Along > 40 && road.Crossings.All(c => p.Along < c.From.Along - 15 || p.Along > c.To.Along + 15))
                        Junction(p.X, p.Z);
                break;
            }
        }

        var secondaryRoads = includeSecondary
            ? ConnectSecondary(sites, ground, trails, router, seed, oldSites, harbour, primaryRoadPoints, padMap, junctions, bridges, spans)
            : [];
        return new DistrictRoadResult(spans, secondaryRoads);

        void Close(double west, double north, double east, double south)
        {
            int first = grid.Nearest(west, north), last = grid.Nearest(east, south);
            for (int row = first / grid.Side; row <= last / grid.Side; row++)
                for (int col = first % grid.Side; col <= last % grid.Side; col++)
                    trails.Closed[row * grid.Side + col] = true;
        }

        void Junction(double x, double z)
        {
            if (trails.Closed[grid.Nearest(x, z)]) return;
            if (junctions.Count > 0 && Math.Abs(x - junctions[^1].X) + Math.Abs(z - junctions[^1].Z) < 45) return;
            junctions.Add(new("junction-" + junctions.Count, x, z));
        }

        static double Distance(ChaosTownSite s, TrailPlace j)
        {
            double x = s.Origin.X + s.Width * .5 - j.X, z = s.Origin.Z - 28 - j.Z;
            return x * x + z * z;
        }
    }

    private static List<ChaosSecondaryRoad> ConnectSecondary(
        ChaosTownSite[] sites,
        WalkedGround ground,
        TrailGround trails,
        TrailRouter router,
        ulong seed,
        ChaosSite[] oldSites,
        ChaosPorteSite harbour,
        IReadOnlyList<Vector3>? primaryRoadPoints,
        IReadOnlyDictionary<string, ChaosSitePad>? padMap,
        List<TrailPlace> baseJunctions,
        Dictionary<RoadCrossing, int> bridges,
        List<ChaosRoadSegment> spans)
    {
        if (baseJunctions.Count == 0) return [];

        var secondaryPaths = new TrailPaths(router.Network, seed ^ 0x4259574159535F31UL, new TrailPathSettings { Strays = 2 });
        // Narrow rustic country lane (2.6 m deck + 0.65 m verge = 1.95 m reach): stops just outside the existing
        // road's cobble (existingHalfWidth + SecondaryReach + 0.02 m <= 4.47 m < JunctionMaxHorizMetres 4.6 m),
        // guaranteeing exact bitwise zero perturbation on every existing road cube while joining cleanly via a dry apron.
        var rules = new RoadRules { HalfWidth = SecondaryHalfWidth, Skirt = SecondarySkirt, Steepest = .11, FordTo = 0, Clearance = 1 };

        // Immutable snapshot of all 10 existing built roads (with exact half-width and elevation) and town/site footprints.
        var existingPolylines = CollectExistingPolylines(primaryRoadPoints, harbour, sites);
        var townRects = CollectTownRects(sites, harbour);
        var sitePads = padMap is null ? [] : padMap.Values.ToArray();
        var addedPolylines = new List<(double X, double Z)[]>();
        var result = new List<ChaosSecondaryRoad>();

        // Indexed junction nodes for the road graph (pre-filtering steep cuts/causeways where neither roadside sits flush).
        var graphNodes = BuildRoadGraphNodes(ground, existingPolylines, baseJunctions);

        // Pass A: Reachable outposts (at most MaxOutpostSpurs, always leaving >= 1 off-road outpost cut off on every seed).
        var offRoadOutposts = new List<(ChaosSite Site, double NearestDist)>();
        foreach (ChaosSite site in oldSites)
        {
            if (site.Kind != ChaosSiteKind.Outpost) continue;
            double d = DistanceToPolylines(site.X, site.Z, existingPolylines);
            if (d > 24.0) offRoadOutposts.Add((site, d));
        }
        offRoadOutposts.Sort((a, b) => a.NearestDist.CompareTo(b.NearestDist));
        int outpostBudget = Math.Min(MaxOutpostSpurs, Math.Max(0, offRoadOutposts.Count - 1));

        int outpostsConnected = 0;
        foreach ((ChaosSite outpost, double nearestDist) in offRoadOutposts)
        {
            if (outpostsConnected >= outpostBudget) break;
            if (nearestDist > OutpostMaxStraightDistance) continue;

            double padRadius = padMap is not null && padMap.TryGetValue(outpost.Id, out ChaosSitePad? pad)
                ? pad.Radius
                : 16.0;
            var candidates = graphNodes
                .Select(n => (Node: n, Dist: double.Hypot(n.Place.X - outpost.X, n.Place.Z - outpost.Z)))
                .Where(c => c.Dist <= OutpostMaxStraightDistance)
                .OrderBy(c => c.Dist + (c.Node.RoadGrade > 0.045 ? 180.0 : 0.0))
                .Take(6);

            foreach (var cand in candidates)
            {
                if (!TryFindOutpostTrailEntry(trails, outpost, cand.Node.Place, out double entryX, out double entryZ, out double dirX, out double dirZ))
                    continue;
                var start = new TrailPlace("outpost-" + outpost.Id, entryX, entryZ);
                var route = router.Link(start, cand.Node.Place);
                if (route is null) continue;

                var rawPts = secondaryPaths.Along(route.Nodes).ToList();
                if (rawPts.Count < 2) continue;

                // Start just outside the outpost pad's footprint (padRadius + 3.0 m = 19 m <= 24 m OutpostJoinMaxMetres,
                // clearing SecondaryReach = 1.95 m so zero pad cubes change) and stop just outside the existing road's
                // cobble edge (existingHalfWidth + SecondaryReach + 0.02 m) so zero existing road cubes ever shift.
                var line = new List<(double X, double Z)>();
                double edgeDist = Math.Min(21.5, Math.Max(14.0, padRadius + 3.0));
                line.Add((outpost.X + dirX * edgeDist, outpost.Z + dirZ * edgeDist));
                if (edgeDist + 14.0 < double.Hypot(entryX - outpost.X, entryZ - outpost.Z))
                    line.Add((outpost.X + dirX * (edgeDist + 14.0), outpost.Z + dirZ * (edgeDist + 14.0)));
                if (!TryAppendRoadsideJoinWaypoints(
                    ground,
                    line,
                    rawPts,
                    startRoad: null,
                    endRoad: existingPolylines[cand.Node.RoadIndex],
                    cand.Node.Place.X,
                    cand.Node.Place.Z,
                    out _,
                    out double endJoinY))
                    continue;
                if (line.Count < 3) continue;

                var road = ground.Plan("byway-" + outpost.Id, line, rules);
                if (Math.Abs(road.Line[^1].Height - endJoinY) > SecondaryJoinVerticalLimit) continue;
                int rj = CheckSecondaryCandidate(road, OutpostMaxRoadLength, existingPolylines, addedPolylines, townRects, sitePads, ignoreSiteId: outpost.Id);
                if (rj != 0) continue;
                if (!TryCommitPreservingExistingCubes(ground, road, existingPolylines, townRects, sitePads))
                    continue;

                AddBridgeSpans(road, bridges, spans);
                result.Add(new ChaosSecondaryRoad(
                    Id: road.Name,
                    DisplayName: $"{outpost.Name} lane",
                    StartLabel: outpost.Name,
                    EndLabel: cand.Node.RoadLabel,
                    Road: road,
                    IsCrossLink: false));
                addedPolylines.Add(ToPolyline2D(road));
                outpostsConnected++;
                break;
            }
        }

        // Pass B: 1-2 earned cross-links that genuinely shorten a way or connect a clean valley gap, creating real 2-way road choices.
        var graphAdj = BuildRoadGraphAdjacency(existingPolylines, graphNodes);
        int crossLinksAdded = 0;
        var usedCrossLinkCoords = new List<(double X, double Z)>();

        for (int attemptRound = 0; attemptRound < MaxCrossLinks; attemptRound++)
        {
            double[][] distMatrix = ComputeAllPairsShortestPaths(graphNodes.Count, graphAdj);
            bool anyLoopsYet = HasAnyCycle(graphNodes.Count, graphAdj);

            var pairCandidates = new List<(int A, int B, double Straight, double GraphDist, double Score)>();
            for (int a = 0; a < graphNodes.Count; a++)
            {
                for (int b = a + 1; b < graphNodes.Count; b++)
                {
                    if (graphNodes[a].RoadIndex == graphNodes[b].RoadIndex) continue;
                    double straight = double.Hypot(
                        graphNodes[a].Place.X - graphNodes[b].Place.X,
                        graphNodes[a].Place.Z - graphNodes[b].Place.Z);
                    if (straight < CrossLinkMinStraightDistance || straight > CrossLinkMaxStraightDistance) continue;

                    double gDist = distMatrix[a][b];
                    bool bridgesDisconnected = double.IsPositiveInfinity(gDist);
                    if (bridgesDisconnected && straight > CrossLinkDisconnectedMaxStraight) continue;
                    if (!bridgesDisconnected && (gDist < straight * 1.80 || gDist - straight < CrossLinkMinSavedMetres))
                        continue;

                    // Keep cross-links well separated from previously placed cross-links.
                    if (usedCrossLinkCoords.Any(p =>
                        double.Hypot(p.X - graphNodes[a].Place.X, p.Z - graphNodes[a].Place.Z) < 220.0
                        && double.Hypot(p.X - graphNodes[b].Place.X, p.Z - graphNodes[b].Place.Z) < 220.0))
                        continue;

                    // Rank: prioritize gentle-grade loop junctions (flush aprons) and strong shortening ratio.
                    double ratio = bridgesDisconnected ? 2.6 : Math.Min(6.0, gDist / straight);
                    double loopBonus = !anyLoopsYet && !bridgesDisconnected ? 1.6 : 1.0;
                    double gradeFactor = (graphNodes[a].RoadGrade <= 0.035 ? 1.35 : graphNodes[a].RoadGrade <= 0.055 ? 1.0 : 0.6)
                        * (graphNodes[b].RoadGrade <= 0.035 ? 1.35 : graphNodes[b].RoadGrade <= 0.055 ? 1.0 : 0.6);
                    double score = (ratio * loopBonus * gradeFactor) / (straight / 650.0 + 0.5);
                    pairCandidates.Add((a, b, straight, gDist, score));
                }
            }

            pairCandidates.Sort((x, y) => y.Score.CompareTo(x.Score));

            // Thin spatially so we explore genuinely different corridors instead of neighbouring vertices on the same hill.
            var diversePairs = new List<(int A, int B, double Straight, double GraphDist)>();
            foreach (var c in pairCandidates)
            {
                if (diversePairs.Count >= 10) break;
                var pa = graphNodes[c.A].Place;
                var pb = graphNodes[c.B].Place;
                if (diversePairs.Any(k =>
                    (double.Hypot(graphNodes[k.A].Place.X - pa.X, graphNodes[k.A].Place.Z - pa.Z) < 220.0
                     && double.Hypot(graphNodes[k.B].Place.X - pb.X, graphNodes[k.B].Place.Z - pb.Z) < 220.0)
                    || (double.Hypot(graphNodes[k.A].Place.X - pb.X, graphNodes[k.A].Place.Z - pb.Z) < 220.0
                     && double.Hypot(graphNodes[k.B].Place.X - pa.X, graphNodes[k.B].Place.Z - pa.Z) < 220.0)))
                    continue;
                diversePairs.Add((c.A, c.B, c.Straight, c.GraphDist));
            }

            bool addedThisRound = false;
            foreach (var pair in diversePairs)
            {
                var nodeA = graphNodes[pair.A];
                var nodeB = graphNodes[pair.B];
                var route = router.Link(nodeA.Place, nodeB.Place);
                if (route is null) continue;

                var rawPts = secondaryPaths.Along(route.Nodes).ToList();
                if (rawPts.Count < 4) continue;

                var line = new List<(double X, double Z)>();
                if (!TryAppendRoadsideJoinWaypoints(
                    ground,
                    line,
                    rawPts,
                    startRoad: (existingPolylines[nodeA.RoadIndex], nodeA.Place.X, nodeA.Place.Z),
                    endRoad: existingPolylines[nodeB.RoadIndex],
                    nodeB.Place.X,
                    nodeB.Place.Z,
                    out double startJoinY,
                    out double endJoinY))
                    continue;
                if (line.Count < 4) continue;

                string id = string.Create(CultureInfo.InvariantCulture, $"byway-link-{crossLinksAdded + 1}");
                var road = ground.Plan(id, line, rules);
                if (Math.Abs(road.Line[0].Height - startJoinY) > SecondaryJoinVerticalLimit
                    || Math.Abs(road.Line[^1].Height - endJoinY) > SecondaryJoinVerticalLimit)
                    continue;
                int rj = CheckSecondaryCandidate(road, CrossLinkMaxRoadLength, existingPolylines, addedPolylines, townRects, sitePads, ignoreSiteId: null);
                if (rj != 0) continue;
                if (!double.IsPositiveInfinity(pair.GraphDist) && pair.GraphDist / road.Length < CrossLinkMinShortenRatio)
                    continue;
                if (!TryCommitPreservingExistingCubes(ground, road, existingPolylines, townRects, sitePads))
                    continue;

                AddBridgeSpans(road, bridges, spans);
                string displayName = nodeA.RoadLabel == nodeB.RoadLabel
                    ? $"Valley byway {crossLinksAdded + 1}"
                    : $"{ShortRoadWord(nodeA.RoadLabel)}–{ShortRoadWord(nodeB.RoadLabel)} byway";
                result.Add(new ChaosSecondaryRoad(
                    Id: id,
                    DisplayName: displayName,
                    StartLabel: nodeA.RoadLabel,
                    EndLabel: nodeB.RoadLabel,
                    Road: road,
                    IsCrossLink: true));
                addedPolylines.Add(ToPolyline2D(road));
                graphAdj[pair.A].Add((pair.B, road.Length));
                graphAdj[pair.B].Add((pair.A, road.Length));
                usedCrossLinkCoords.Add((nodeA.Place.X, nodeA.Place.Z));
                usedCrossLinkCoords.Add((nodeB.Place.X, nodeB.Place.Z));
                crossLinksAdded++;
                addedThisRound = true;
                break;
            }

            if (!addedThisRound) break;
        }

        return result;
    }

    private static void AddBridgeSpans(LevelRoad road, Dictionary<RoadCrossing, int> bridges, List<ChaosRoadSegment> spans)
    {
        foreach (var crossing in road.Crossings)
        {
            if (crossing.Ford || double.IsNegativeInfinity(crossing.WaterSurface)) continue;
            int id = bridges.Count + 1;
            bridges.Add(crossing, id);
            var previous = crossing.From;
            foreach (var p in road.Line.Where(p => p.Along > crossing.From.Along && p.Along < crossing.To.Along)
                .Append(crossing.To))
            {
                spans.Add(new(previous.X, previous.Z, previous.Height, p.X, p.Z, p.Height,
                    2.25, 1, ChaosTerrainMaterial.RoadCobble, true, id));
                previous = p;
            }
        }
    }

    private static bool TryFindOutpostTrailEntry(
        TrailGround trails,
        ChaosSite outpost,
        TrailPlace target,
        out double entryX,
        out double entryZ,
        out double dirX,
        out double dirZ)
    {
        var grid = trails.Grid;
        double dx = target.X - outpost.X, dz = target.Z - outpost.Z;
        double len = double.Hypot(dx, dz);
        if (len < 60.0)
        {
            (entryX, entryZ, dirX, dirZ) = (0, 0, 0, 0);
            return false;
        }
        double baseAngle = Math.Atan2(dz, dx);
        ReadOnlySpan<double> angleOffsets = [0.0, 0.35, -0.35, 0.70, -0.70];
        ReadOnlySpan<double> radii = [54.0, 62.0, 72.0];
        foreach (double r in radii)
        {
            foreach (double aOff in angleOffsets)
            {
                double ux = Math.Cos(baseAngle + aOff), uz = Math.Sin(baseAngle + aOff);
                double ex = outpost.X + ux * r, ez = outpost.Z + uz * r;
                int cell = grid.Nearest(ex, ez);
                if (cell >= 0 && cell < trails.Closed.Length && !trails.Closed[cell])
                {
                    (entryX, entryZ, dirX, dirZ) = (ex, ez, ux, uz);
                    return true;
                }
            }
        }
        (entryX, entryZ, dirX, dirZ) = (0, 0, 0, 0);
        return false;
    }

    /// <summary>
    /// Trims trail waypoints cleanly outside each joined existing road and places each joined end at
    /// <c>existingRoad.HalfWidth + SecondaryReach + 0.02 m</c> (<c>3.97 m</c> for district/porte roads,
    /// <c>4.47 m</c> for Grain road) from the existing road's centerline on dry, non-bridge ground:
    /// exact bitwise zero perturbation on every existing road cube while connecting cleanly through
    /// <c>DeriveConnectedNetwork</c> within <c>JunctionMaxHorizMetres</c> (<c>4.6 m</c>).
    /// </summary>
    private static bool TryAppendRoadsideJoinWaypoints(
        WalkedGround ground,
        List<(double X, double Z)> line,
        IReadOnlyList<(double X, double Z)> rawPts,
        (ExistingRoadPolyline Road, double CenterX, double CenterZ)? startRoad,
        ExistingRoadPolyline endRoad,
        double endCenterX,
        double endCenterZ,
        out double startRoadY,
        out double endRoadY)
    {
        startRoadY = 0;
        endRoadY = 0;

        int firstIdx = 0;
        if (startRoad is { } sr)
        {
            double startOffset = sr.Road.HalfWidth + SecondaryReach + 0.02;
            int lastClose = -1;
            for (int i = 0; i < rawPts.Count; i++)
            {
                if (DistanceToPolyline(rawPts[i].X, rawPts[i].Z, sr.Road.Points) < startOffset + 0.5)
                    lastClose = i;
                else if (lastClose >= 0 && double.Hypot(rawPts[i].X - sr.CenterX, rawPts[i].Z - sr.CenterZ) > 45.0)
                    break;
            }
            firstIdx = lastClose + 1;
            if (firstIdx >= rawPts.Count - 1) return false;

            (double px, double pz) = ProjectPointOnPolyline(rawPts[firstIdx].X, rawPts[firstIdx].Z, sr.Road.Points);
            double dx = rawPts[firstIdx].X - px, dz = rawPts[firstIdx].Z - pz;
            double d = double.Hypot(dx, dz);
            if (d < 0.1) return false;
            double jx = px + dx / d * startOffset, jz = pz + dz / d * startOffset;
            WalkedSpot spRoad = ground.At(px, pz, slope: false);
            WalkedSpot spJoin = ground.At(jx, jz, slope: false);
            WalkedSpot spMid = ground.At(0.5 * (px + jx), 0.5 * (pz + jz), slope: false);
            if (spRoad.Water != WaterKind.None || spRoad.Crossing is not null
                || spJoin.Water != WaterKind.None || spMid.Water != WaterKind.None
                || Math.Abs(spJoin.Height - spRoad.Height) > SecondaryJoinVerticalLimit + 0.15)
                return false;
            startRoadY = spRoad.Height;
            line.Add((jx, jz));
        }

        double endOffset = endRoad.HalfWidth + SecondaryReach + 0.02;
        int lastIdx = rawPts.Count - 1;
        for (int i = rawPts.Count - 1; i >= firstIdx; i--)
        {
            if (DistanceToPolyline(rawPts[i].X, rawPts[i].Z, endRoad.Points) < endOffset + 0.5)
                lastIdx = i - 1;
            else if (double.Hypot(rawPts[i].X - endCenterX, rawPts[i].Z - endCenterZ) > 45.0)
                break;
        }
        if (lastIdx <= firstIdx) return false;

        for (int i = firstIdx; i <= lastIdx; i++)
        {
            var p = rawPts[i];
            if (line.Count == 0 || i == firstIdx || Math.Abs(line[^1].X - p.X) + Math.Abs(line[^1].Z - p.Z) >= 5.0)
                line.Add(p);
        }

        var tail = line[^1];
        (double ex, double ez) = ProjectPointOnPolyline(tail.X, tail.Z, endRoad.Points);
        double edx = tail.X - ex, edz = tail.Z - ez;
        double ed = double.Hypot(edx, edz);
        if (ed < 0.1) return false;
        double ejx = ex + edx / ed * endOffset, ejz = ez + edz / ed * endOffset;
        WalkedSpot epRoad = ground.At(ex, ez, slope: false);
        WalkedSpot epJoin = ground.At(ejx, ejz, slope: false);
        WalkedSpot epMid = ground.At(0.5 * (ex + ejx), 0.5 * (ez + ejz), slope: false);
        if (epRoad.Water != WaterKind.None || epRoad.Crossing is not null
            || epJoin.Water != WaterKind.None || epMid.Water != WaterKind.None
            || Math.Abs(epJoin.Height - epRoad.Height) > SecondaryJoinVerticalLimit + 0.15)
            return false;
        endRoadY = epRoad.Height;
        if (double.Hypot(ejx - tail.X, ejz - tail.Z) >= 1.5)
            line.Add((ejx, ejz));
        else
            line[^1] = (ejx, ejz);
        return true;
    }

    private static (double X, double Z) ProjectPointOnPolyline(double x, double z, (double X, double Z)[] pts)
    {
        double bestSq = double.PositiveInfinity;
        double bx = pts[0].X, bz = pts[0].Z;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            double ax = pts[i].X, az = pts[i].Z, cx = pts[i + 1].X, cz = pts[i + 1].Z;
            double dx = cx - ax, dz = cz - az, lenSq = dx * dx + dz * dz;
            double t = lenSq > 1e-9 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double qx = ax + dx * t, qz = az + dz * t;
            double dSq = (qx - x) * (qx - x) + (qz - z) * (qz - z);
            if (dSq < bestSq) { bestSq = dSq; bx = qx; bz = qz; }
        }
        return (bx, bz);
    }

    private static int CheckSecondaryCandidate(
        LevelRoad road,
        double maxLength,
        IReadOnlyList<ExistingRoadPolyline> existingPolylines,
        IReadOnlyList<(double X, double Z)[]> addedPolylines,
        IReadOnlyList<(double MinX, double MinZ, double MaxX, double MaxZ)> townRects,
        IReadOnlyList<ChaosSitePad> sitePads,
        string? ignoreSiteId)
    {
        if (road.Length < 80.0 || road.Length > maxLength) return 1;
        if (road.MostCut > SecondaryMaxCut || road.MostFilled > SecondaryMaxFill) return 2;
        if (road.Steepest > SecondaryMaxSteepest) return 3;

        int bridgeCount = 0;
        foreach (var c in road.Crossings)
        {
            if (c.Water == WaterKind.Sea || c.Length > SecondaryMaxBridgeLength) return 4;
            if (!c.Ford && !double.IsNegativeInfinity(c.WaterSurface)) bridgeCount++;
        }
        if (bridgeCount > SecondaryMaxBridgesPerRoad) return 4;

        // Interior points (beyond 11 m from the two clean perpendicular joins) must stay clear of all town footprints,
        // other site pads, and existing/already-added roads so no existing road is grazed or re-graded.
        var pStart = road.Line[0];
        var pEnd = road.Line[^1];
        for (int i = 0; i < road.Line.Count; i++)
        {
            var p = road.Line[i];
            foreach (var r in townRects)
                if (p.X >= r.MinX && p.X <= r.MaxX && p.Z >= r.MinZ && p.Z <= r.MaxZ)
                    return 5;
            foreach (var pad in sitePads)
            {
                if (ignoreSiteId is not null && string.Equals(pad.Id, ignoreSiteId, StringComparison.OrdinalIgnoreCase))
                    continue;
                double limit = pad.Radius + 8.0;
                double dx = p.X - pad.X, dz = p.Z - pad.Z;
                if (dx * dx + dz * dz < limit * limit) return 5;
            }
            if (double.Hypot(p.X - pStart.X, p.Z - pStart.Z) > 8.0 && double.Hypot(p.X - pEnd.X, p.Z - pEnd.Z) > 8.0)
            {
                if (DistanceToPolylines(p.X, p.Z, existingPolylines) < 4.8) return 6;
                for (int k = 0; k < addedPolylines.Count; k++)
                    if (DistanceToPolyline(p.X, p.Z, addedPolylines[k]) < 8.0) return 6;
            }
        }
        return 0;
    }

    /// <summary>
    /// Adds <paramref name="candidate"/> to <paramref name="ground"/> ONLY if every overlapping 12.5 cm voxel column
    /// along all 10 existing roads (across their full cobble half-width) and all existing town/site footprints stays
    /// identical to the last cube; otherwise removes it.
    /// </summary>
    private static bool TryCommitPreservingExistingCubes(
        WalkedGround ground,
        LevelRoad candidate,
        IReadOnlyList<ExistingRoadPolyline> existingPolylines,
        IReadOnlyList<(double MinX, double MinZ, double MaxX, double MaxZ)> townRects,
        IReadOnlyList<ChaosSitePad> sitePads)
    {
        double cMinX = double.PositiveInfinity, cMaxX = double.NegativeInfinity;
        double cMinZ = double.PositiveInfinity, cMaxZ = double.NegativeInfinity;
        for (int i = 0; i < candidate.Line.Count; i++)
        {
            var p = candidate.Line[i];
            if (p.X < cMinX) cMinX = p.X;
            if (p.X > cMaxX) cMaxX = p.X;
            if (p.Z < cMinZ) cMinZ = p.Z;
            if (p.Z > cMaxZ) cMaxZ = p.Z;
        }
        const double padM = 8.0;
        cMinX -= padM; cMaxX += padM; cMinZ -= padM; cMaxZ += padM;

        // Interior stays >= 4.8 m clear of all existing roads (beyond primary HalfWidth 2.5 + secondary Reach 1.95 = 4.45 m),
        // so only existing road points within 14 m of the candidate's two ends (and within SecondaryReach of candidate) can be affected.
        var pStart = candidate.Line[0];
        var pEnd = candidate.Line[^1];
        const double endCheckRadius = 14.0;
        double endCheckSq = endCheckRadius * endCheckRadius;
        double touchRadiusSq = (SecondaryReach + 0.05) * (SecondaryReach + 0.05);
        var candidatePts = ToPolyline2D(candidate);

        var samples = new List<(double X, double Z, double SnapY, bool OnRoad)>();
        ReadOnlySpan<double> acrossWide = [-2.5, -2.0, -1.5, -1.0, -0.5, 0.0, 0.5, 1.0, 1.5, 2.0, 2.5];
        ReadOnlySpan<double> acrossNarrow = [-2.0, -1.5, -1.0, -0.5, 0.0, 0.5, 1.0, 1.5, 2.0];

        foreach (var existing in existingPolylines)
        {
            if (existing.MaxX + endCheckRadius < cMinX || existing.MinX - endCheckRadius > cMaxX
                || existing.MaxZ + endCheckRadius < cMinZ || existing.MinZ - endCheckRadius > cMaxZ)
                continue;
            var pts = existing.Points;
            ReadOnlySpan<double> across = existing.HalfWidth > 2.25 ? acrossWide : acrossNarrow;
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                var (x0, z0) = pts[i];
                var (x1, z1) = pts[i + 1];
                double midX = 0.5 * (x0 + x1), midZ = 0.5 * (z0 + z1);
                double segHalf = 0.5 * double.Hypot(x1 - x0, z1 - z0) + endCheckRadius;
                double dStartSq = (midX - pStart.X) * (midX - pStart.X) + (midZ - pStart.Z) * (midZ - pStart.Z);
                double dEndSq = (midX - pEnd.X) * (midX - pEnd.X) + (midZ - pEnd.Z) * (midZ - pEnd.Z);
                if (dStartSq > segHalf * segHalf && dEndSq > segHalf * segHalf)
                    continue;
                double segLen = double.Hypot(x1 - x0, z1 - z0);
                if (segLen < 1e-4) continue;
                double ux = (x1 - x0) / segLen, uz = (z1 - z0) / segLen;
                double rx = -uz, rz = ux;
                int steps = Math.Max(1, (int)Math.Ceiling(segLen / 0.5));
                for (int s = 0; s <= steps; s++)
                {
                    double frac = (double)s / steps;
                    double mx = x0 + (x1 - x0) * frac, mz = z0 + (z1 - z0) * frac;
                    double ds0 = (mx - pStart.X) * (mx - pStart.X) + (mz - pStart.Z) * (mz - pStart.Z);
                    double ds1 = (mx - pEnd.X) * (mx - pEnd.X) + (mz - pEnd.Z) * (mz - pEnd.Z);
                    if (ds0 > endCheckSq && ds1 > endCheckSq) continue;
                    for (int a = 0; a < across.Length; a++)
                    {
                        double sx = mx + rx * across[a], sz = mz + rz * across[a];
                        if (DistanceToPolylineSq(sx, sz, candidatePts) >= touchRadiusSq) continue;
                        WalkedSpot spot = ground.At(sx, sz, slope: false);
                        samples.Add((sx, sz, ChaosVoxelPitch.Snap(spot.Height, ChaosVoxelPitch.Medium), spot.RoadShare >= 0.5));
                    }
                }
            }
        }

        foreach (var rect in townRects)
        {
            double ovMinX = Math.Max(rect.MinX, cMinX), ovMaxX = Math.Min(rect.MaxX, cMaxX);
            double ovMinZ = Math.Max(rect.MinZ, cMinZ), ovMaxZ = Math.Min(rect.MaxZ, cMaxZ);
            if (ovMinX > ovMaxX || ovMinZ > ovMaxZ) continue;
            for (double sz = ovMinZ; sz <= ovMaxZ; sz += 1.0)
                for (double sx = ovMinX; sx <= ovMaxX; sx += 1.0)
                {
                    if (DistanceToPolylineSq(sx, sz, candidatePts) >= touchRadiusSq) continue;
                    WalkedSpot spot = ground.At(sx, sz, slope: false);
                    samples.Add((sx, sz, ChaosVoxelPitch.Snap(spot.Height, ChaosVoxelPitch.Medium), spot.RoadShare >= 0.5));
                }
        }

        foreach (var sitePad in sitePads)
        {
            if (sitePad.X + sitePad.Radius < cMinX || sitePad.X - sitePad.Radius > cMaxX
                || sitePad.Z + sitePad.Radius < cMinZ || sitePad.Z - sitePad.Radius > cMaxZ)
                continue;
            double rSq = sitePad.Radius * sitePad.Radius;
            double ovMinX = Math.Max(sitePad.X - sitePad.Radius, cMinX), ovMaxX = Math.Min(sitePad.X + sitePad.Radius, cMaxX);
            double ovMinZ = Math.Max(sitePad.Z - sitePad.Radius, cMinZ), ovMaxZ = Math.Min(sitePad.Z + sitePad.Radius, cMaxZ);
            for (double sz = ovMinZ; sz <= ovMaxZ; sz += 1.0)
                for (double sx = ovMinX; sx <= ovMaxX; sx += 1.0)
                {
                    double dx = sx - sitePad.X, dz = sz - sitePad.Z;
                    if (dx * dx + dz * dz > rSq) continue;
                    if (DistanceToPolylineSq(sx, sz, candidatePts) >= touchRadiusSq) continue;
                    WalkedSpot spot = ground.At(sx, sz, slope: false);
                    samples.Add((sx, sz, ChaosVoxelPitch.Snap(spot.Height, ChaosVoxelPitch.Medium), spot.RoadShare >= 0.5));
                }
        }

        ground.Add(candidate);
        for (int i = 0; i < samples.Count; i++)
        {
            var (sx, sz, snapY, onRoad) = samples[i];
            WalkedSpot after = ground.At(sx, sz, slope: false);
            double afterY = ChaosVoxelPitch.Snap(after.Height, ChaosVoxelPitch.Medium);
            if (Math.Abs(afterY - snapY) > 1e-4 || (after.RoadShare >= 0.5) != onRoad)
            {
                ground.Remove(candidate);
                return false;
            }
        }
        return true;
    }

    private sealed class ExistingRoadPolyline
    {
        public string Label { get; }
        public double HalfWidth { get; }
        public (double X, double Z)[] Points { get; }
        public double[] Heights { get; }
        public double[] CumAlong { get; }
        public double MinX { get; }
        public double MinZ { get; }
        public double MaxX { get; }
        public double MaxZ { get; }

        public ExistingRoadPolyline(string label, double halfWidth, (double X, double Z)[] points, double[] heights)
        {
            Label = label;
            HalfWidth = halfWidth;
            Points = points;
            Heights = heights;
            CumAlong = new double[points.Length];
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
            double acc = 0;
            for (int i = 0; i < points.Length; i++)
            {
                var (x, z) = points[i];
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (z < minZ) minZ = z;
                if (z > maxZ) maxZ = z;
                if (i > 0) acc += double.Hypot(x - points[i - 1].X, z - points[i - 1].Z);
                CumAlong[i] = acc;
            }
            MinX = minX; MinZ = minZ; MaxX = maxX; MaxZ = maxZ;
        }
    }

    private sealed record GraphNode(TrailPlace Place, int RoadIndex, double AlongOnRoad, string RoadLabel, double RoadGrade);

    private static List<ExistingRoadPolyline> CollectExistingPolylines(
        IReadOnlyList<Vector3>? primaryRoadPoints,
        ChaosPorteSite harbour,
        ChaosTownSite[] sites)
    {
        var list = new List<ExistingRoadPolyline>();
        if (primaryRoadPoints is { Count: >= 2 })
            list.Add(new("Grain road", 2.5,
                [.. primaryRoadPoints.Select(p => ((double)p.X, (double)p.Z))],
                [.. primaryRoadPoints.Select(p => (double)p.Y)]));
        if (harbour.RoadPoints.Length >= 2)
            list.Add(new("Winter Porte road", 2.0,
                [.. harbour.RoadPoints.Select(p => ((double)p.X, (double)p.Z))],
                [.. harbour.RoadPoints.Select(p => (double)p.Y)]));
        foreach (var dist in sites)
            if (dist.Approach is { Line.Count: >= 2 } app)
            {
                string label = dist.Name.EndsWith(" road", StringComparison.OrdinalIgnoreCase)
                    ? dist.Name
                    : $"{dist.Name} road";
                list.Add(new(label, 2.0,
                    ToPolyline2D(app),
                    [.. app.Line.Select(p => p.Height)]));
            }
        return list;
    }

    private static (double X, double Z)[] ToPolyline2D(LevelRoad road)
    {
        var pts = new (double X, double Z)[road.Line.Count];
        for (int i = 0; i < road.Line.Count; i++)
            pts[i] = (road.Line[i].X, road.Line[i].Z);
        return pts;
    }

    private static List<(double MinX, double MinZ, double MaxX, double MaxZ)> CollectTownRects(ChaosTownSite[] sites, ChaosPorteSite harbour)
    {
        var rects = new List<(double, double, double, double)>(sites.Length + 1);
        foreach (var s in sites.Append(ChaosTownSite.Harbour(harbour)))
            rects.Add((s.Origin.X - 6, s.Origin.Z - 6, s.Origin.X + s.Width + 6, s.Origin.Z + s.Depth + 6));
        return rects;
    }

    private static List<GraphNode> BuildRoadGraphNodes(
        WalkedGround ground,
        IReadOnlyList<ExistingRoadPolyline> polylines,
        IReadOnlyList<TrailPlace> junctions)
    {
        var nodes = new List<GraphNode>(junctions.Count);
        for (int i = 0; i < junctions.Count; i++)
        {
            TrailPlace j = junctions[i];
            int bestRoad = -1;
            double bestDist = double.PositiveInfinity, bestAlong = 0, bestGrade = 0;
            int bestSeg = 0;
            for (int r = 0; r < polylines.Count; r++)
            {
                var poly = polylines[r];
                if (BoxDistanceSq(j.X, j.Z, poly.MinX, poly.MinZ, poly.MaxX, poly.MaxZ) >= bestDist * bestDist)
                    continue;
                double dist = ProjectPolyline(j.X, j.Z, poly, out double along, out int segIdx);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestRoad = r;
                    bestAlong = along;
                    bestSeg = segIdx;
                    var pts = poly.Points;
                    var hs = poly.Heights;
                    double segLen = double.Hypot(pts[segIdx + 1].X - pts[segIdx].X, pts[segIdx + 1].Z - pts[segIdx].Z);
                    bestGrade = segLen > 1e-4 ? Math.Abs(hs[segIdx + 1] - hs[segIdx]) / segLen : 0;
                }
            }
            if (bestRoad < 0 || bestDist > 8.0) continue;

            // Pre-filter road spots on deep cuts or high causeways where neither roadside apron sits within vertical join limit.
            var roadPoly = polylines[bestRoad];
            var p0 = roadPoly.Points[bestSeg];
            var p1 = roadPoly.Points[bestSeg + 1];
            double sLen = double.Hypot(p1.X - p0.X, p1.Z - p0.Z);
            if (sLen > 1e-4)
            {
                double rx = -(p1.Z - p0.Z) / sLen, rz = (p1.X - p0.X) / sLen;
                double offset = roadPoly.HalfWidth + SecondaryReach + 0.02;
                WalkedSpot center = ground.At(j.X, j.Z, slope: false);
                if (center.Water != WaterKind.None || center.Crossing is not null) continue;
                WalkedSpot left = ground.At(j.X + rx * offset, j.Z + rz * offset, slope: false);
                WalkedSpot right = ground.At(j.X - rx * offset, j.Z - rz * offset, slope: false);
                bool leftOk = left.Water == WaterKind.None && Math.Abs(left.Height - center.Height) <= SecondaryJoinVerticalLimit + 0.15;
                bool rightOk = right.Water == WaterKind.None && Math.Abs(right.Height - center.Height) <= SecondaryJoinVerticalLimit + 0.15;
                if (!leftOk && !rightOk) continue;
            }

            nodes.Add(new GraphNode(j, bestRoad, bestAlong, roadPoly.Label, bestGrade));
        }
        return nodes;
    }

    private static List<(int To, double Cost)>[] BuildRoadGraphAdjacency(
        IReadOnlyList<ExistingRoadPolyline> polylines,
        IReadOnlyList<GraphNode> nodes)
    {
        int n = nodes.Count;
        var adj = new List<(int To, double Cost)>[n];
        for (int i = 0; i < n; i++) adj[i] = [];

        // Connect consecutive junctions along each built road.
        for (int r = 0; r < polylines.Count; r++)
        {
            var onRoad = nodes
                .Select((node, idx) => (node, idx))
                .Where(t => t.node.RoadIndex == r)
                .OrderBy(t => t.node.AlongOnRoad)
                .ToList();
            for (int i = 0; i + 1 < onRoad.Count; i++)
            {
                int u = onRoad[i].idx, v = onRoad[i + 1].idx;
                double d = Math.Max(1.0, onRoad[i + 1].node.AlongOnRoad - onRoad[i].node.AlongOnRoad);
                adj[u].Add((v, d));
                adj[v].Add((u, d));
            }
        }

        // Connect junctions across distinct built roads that actually meet (road endpoint/interior within 4 m of another road).
        for (int a = 0; a < polylines.Count; a++)
        {
            var polyA = polylines[a];
            for (int b = a + 1; b < polylines.Count; b++)
            {
                var polyB = polylines[b];
                if (!TryFindPolylineContact(polyA, polyB, 4.0, out double alongA, out double alongB)) continue;
                int nearA = NearestNodeOnRoad(nodes, a, alongA);
                int nearB = NearestNodeOnRoad(nodes, b, alongB);
                if (nearA < 0 || nearB < 0) continue;
                double linkCost = Math.Abs(nodes[nearA].AlongOnRoad - alongA) + Math.Abs(nodes[nearB].AlongOnRoad - alongB) + 1.0;
                adj[nearA].Add((nearB, linkCost));
                adj[nearB].Add((nearA, linkCost));
            }
        }
        return adj;
    }

    private static int NearestNodeOnRoad(IReadOnlyList<GraphNode> nodes, int roadIndex, double along)
    {
        int best = -1;
        double bestDiff = double.PositiveInfinity;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].RoadIndex != roadIndex) continue;
            double diff = Math.Abs(nodes[i].AlongOnRoad - along);
            if (diff < bestDiff) { bestDiff = diff; best = i; }
        }
        return best;
    }

    private static bool TryFindPolylineContact(ExistingRoadPolyline a, ExistingRoadPolyline b, double maxDist, out double alongA, out double alongB)
    {
        alongA = 0; alongB = 0;
        if (a.MaxX + maxDist < b.MinX || a.MinX - maxDist > b.MaxX
            || a.MaxZ + maxDist < b.MinZ || a.MinZ - maxDist > b.MaxZ)
            return false;

        double best = maxDist;
        double bestSq = best * best;
        bool found = false;
        var ptsA = a.Points;
        var ptsB = b.Points;
        for (int i = 0; i < ptsA.Length; i++)
        {
            double ax = ptsA[i].X, az = ptsA[i].Z;
            if (ax < b.MinX - best || ax > b.MaxX + best || az < b.MinZ - best || az > b.MaxZ + best)
                continue;
            if (TryProjectWithinSq(ax, az, b, bestSq, out double dSq, out double ab))
            {
                bestSq = dSq; best = Math.Sqrt(dSq); alongA = a.CumAlong[i]; alongB = ab; found = true;
            }
        }
        for (int j = 0; j < ptsB.Length; j++)
        {
            double bx = ptsB[j].X, bz = ptsB[j].Z;
            if (bx < a.MinX - best || bx > a.MaxX + best || bz < a.MinZ - best || bz > a.MaxZ + best)
                continue;
            if (TryProjectWithinSq(bx, bz, a, bestSq, out double dSq, out double aa))
            {
                bestSq = dSq; best = Math.Sqrt(dSq); alongA = aa; alongB = b.CumAlong[j]; found = true;
            }
        }
        return found;
    }

    private static bool TryProjectWithinSq(double x, double z, ExistingRoadPolyline poly, double maxSq, out double bestSq, out double along)
    {
        bestSq = maxSq;
        along = 0;
        var pts = poly.Points;
        double margin = Math.Sqrt(maxSq);
        int bestSeg = -1;
        double bestT = 0;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            double ax = pts[i].X, az = pts[i].Z, bx = pts[i + 1].X, bz = pts[i + 1].Z;
            double minX = ax < bx ? ax : bx, maxX = ax > bx ? ax : bx;
            if (x < minX - margin || x > maxX + margin) continue;
            double minZ = az < bz ? az : bz, maxZ = az > bz ? az : bz;
            if (z < minZ - margin || z > maxZ + margin) continue;
            double dx = bx - ax, dz = bz - az, lenSq = dx * dx + dz * dz;
            double t = lenSq > 1e-9 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double px = ax + dx * t - x, pz = az + dz * t - z;
            double dSq = px * px + pz * pz;
            if (dSq <= bestSq)
            {
                bestSq = dSq;
                margin = Math.Sqrt(dSq);
                bestSeg = i;
                bestT = t;
            }
        }
        if (bestSeg < 0) return false;
        along = poly.CumAlong[bestSeg] + (poly.CumAlong[bestSeg + 1] - poly.CumAlong[bestSeg]) * bestT;
        return true;
    }

    private static double[][] ComputeAllPairsShortestPaths(int n, List<(int To, double Cost)>[] adj)
    {
        var matrix = new double[n][];
        var pq = new PriorityQueue<int, double>();
        for (int s = 0; s < n; s++)
        {
            double[] dist = new double[n];
            Array.Fill(dist, double.PositiveInfinity);
            dist[s] = 0;
            pq.Clear();
            pq.Enqueue(s, 0);
            while (pq.TryDequeue(out int u, out double du))
            {
                if (du > dist[u]) continue;
                var edges = adj[u];
                for (int i = 0; i < edges.Count; i++)
                {
                    int v = edges[i].To;
                    double nd = du + edges[i].Cost;
                    if (nd < dist[v]) { dist[v] = nd; pq.Enqueue(v, nd); }
                }
            }
            matrix[s] = dist;
        }
        return matrix;
    }

    private static bool HasAnyCycle(int n, List<(int To, double Cost)>[] adj)
    {
        int components = 0, edgeSum = 0;
        bool[] seen = new bool[n];
        var stack = new Stack<int>();
        for (int i = 0; i < n; i++)
        {
            edgeSum += adj[i].Count;
            if (seen[i]) continue;
            components++;
            seen[i] = true;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int u = stack.Pop();
                foreach (var (v, _) in adj[u])
                    if (!seen[v]) { seen[v] = true; stack.Push(v); }
            }
        }
        return (edgeSum / 2) > n - components;
    }

    private static double BoxDistanceSq(double x, double z, double minX, double minZ, double maxX, double maxZ)
    {
        double dx = x < minX ? minX - x : x > maxX ? x - maxX : 0.0;
        double dz = z < minZ ? minZ - z : z > maxZ ? z - maxZ : 0.0;
        return dx * dx + dz * dz;
    }

    private static double DistanceToPolylines(double x, double z, IReadOnlyList<ExistingRoadPolyline> polylines)
    {
        double bestSq = double.PositiveInfinity;
        for (int i = 0; i < polylines.Count; i++)
        {
            var poly = polylines[i];
            if (BoxDistanceSq(x, z, poly.MinX, poly.MinZ, poly.MaxX, poly.MaxZ) >= bestSq) continue;
            double dSq = DistanceToPolylineSq(x, z, poly.Points);
            if (dSq < bestSq) bestSq = dSq;
        }
        return Math.Sqrt(bestSq);
    }

    private static double DistanceToPolyline(double x, double z, (double X, double Z)[] pts) =>
        Math.Sqrt(DistanceToPolylineSq(x, z, pts));

    private static double DistanceToPolylineSq(double x, double z, (double X, double Z)[] pts)
    {
        double bestSq = double.PositiveInfinity;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            double ax = pts[i].X, az = pts[i].Z, bx = pts[i + 1].X, bz = pts[i + 1].Z;
            double dx = bx - ax, dz = bz - az, lenSq = dx * dx + dz * dz;
            double t = lenSq > 1e-9 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double px = ax + dx * t - x, pz = az + dz * t - z;
            double dSq = px * px + pz * pz;
            if (dSq < bestSq) bestSq = dSq;
        }
        return bestSq;
    }

    private static double ProjectPolyline(double x, double z, ExistingRoadPolyline poly, out double along, out int bestSeg)
    {
        var pts = poly.Points;
        double bestSq = double.PositiveInfinity;
        bestSeg = 0;
        double bestT = 0;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            double ax = pts[i].X, az = pts[i].Z, bx = pts[i + 1].X, bz = pts[i + 1].Z;
            double dx = bx - ax, dz = bz - az, lenSq = dx * dx + dz * dz;
            double t = lenSq > 1e-9 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double px = ax + dx * t - x, pz = az + dz * t - z;
            double dSq = px * px + pz * pz;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                bestSeg = i;
                bestT = t;
            }
        }
        along = poly.CumAlong[bestSeg] + (poly.CumAlong[bestSeg + 1] - poly.CumAlong[bestSeg]) * bestT;
        return Math.Sqrt(bestSq);
    }

    private static string ShortRoadWord(string label)
    {
        const string suffix = " road";
        return label.EndsWith(suffix, StringComparison.Ordinal)
            ? label[..^suffix.Length]
            : label;
    }
}
