using RustyWorlds.Land;

namespace Chaos.Land;

// Grow out from the two existing roads. The next town joins a dry point
// on an actual graded line, including branches laid down earlier in this pass.
internal static class DistrictRoads
{
    internal static List<ChaosRoadSegment> Connect(ChaosTownSite[] sites, WalkedGround ground,
        TrailGround trails, ulong seed, ChaosSite[] oldSites, ChaosPorteSite harbour,
        IReadOnlyList<ChaosRoadSegment> existing, Dictionary<RoadCrossing, int> bridges)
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
                foreach (var p in road.Line)
                    if (p.Along > 40 && road.Crossings.All(c => p.Along < c.From.Along - 15 || p.Along > c.To.Along + 15))
                        Junction(p.X, p.Z);
                break;
            }
        }
        return spans;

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
}
