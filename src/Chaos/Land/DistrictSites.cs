using System.Numerics;
using RustyWorlds.Land;

namespace Chaos.Land;

// Measure the original valley before adding any pads. The rare sites have
// first choice. Distance and seed break ties between comparably good fits.
internal static class DistrictSites
{
    private const int Side = 28, Half = 42;
    private sealed record District(string Set, string Name, int Rows, float Rise, float MinRise, float MaxRise,
        bool Waterside = false);
    private static readonly District[] Districts =
    [
        new("heights", "Painted Heights", 3, 2.25f, 1.5f, 3),
        new("still_current", "Reedbank", 2, 0, 0, 0, true),
        new("colonial", "Survey Strand", 1, 0, 0, 0, true),
        new("necromancers", "The Green Register", 2, 0, 0, 0, true),
        new("utilitarian", "Railway Cut", 2, 0, 0, 0),
        new("celestial", "Court of Hours", 2, 1.5f, .75f, 2.25f),
        new("long_caravan", "Wind Road", 1, 0, 0, 0),
        new("rural", "Orchard Cross", 2, .5f, 0, .75f),
    ];

    private readonly record struct Candidate(int Node, int X, int Z, Ground Soil, double Grade, double Cross,
        double Water, double Fresh, double Road);

    internal static ChaosTownSite[] Choose(LandMap map, WalkedGround ground, ulong seed, ChaosSite[] existing,
        IReadOnlyList<ChaosRoadSegment> roads, Dictionary<string, ChaosSitePad> pads)
    {
        LandGrid grid = map.Fields.Grid;
        double sea = map.Heights.WaterLevel;
        var finder = new PlaceFinder<ChaosSite>(grid, seed, s => (s.X, s.Z));
        finder.Places.AddRange(existing);
        var sites = new List<ChaosTownSite>();
        var candidates = new List<Candidate>();
        var waters = new WaterKind[grid.Count];
        for (int i = 0; i < grid.Count; i++)
        {
            var point = map.At(grid.X(i), grid.Z(i));
            waters[i] = point.InRiver ? WaterKind.River : point.InLake ? WaterKind.Lake :
                point.Elevation < sea ? WaterKind.Sea : WaterKind.None;
        }
        for (int i = 0; i < grid.Count; i++)
        {
            int x = (int)Math.Round(grid.X(i)), z = (int)Math.Round(grid.Z(i));
            if (Math.Abs(x) > grid.Radius - 160 || Math.Abs(z) > grid.Radius - 160) continue;
            var soil = map.AtNode(i);
            if (soil.Elevation < sea + 1 || soil.InRiver || soil.InLake || soil.Rock > .35) continue;
            double grade = (map.AtNode(i + grid.Side).Elevation - map.AtNode(i - grid.Side).Elevation) / (2 * grid.Spacing);
            double cross = Math.Abs(map.AtNode(i + 1).Elevation - map.AtNode(i - 1).Elevation) / (2 * grid.Spacing);
            if (cross > .13 || Math.Abs(grade) > .20) continue;
            double water = 300, fresh = 300;
            for (int v = -3; v <= 3; v++)
            for (int u = -3; u <= 3; u++)
            {
                var kind = waters[i + u + v * grid.Side];
                if (kind == WaterKind.None) continue;
                double distance = grid.Spacing * Math.Sqrt(u * u + v * v);
                if (kind != WaterKind.Sea) fresh = Math.Min(fresh, distance);
                water = Math.Min(water, distance);
            }
            double road = 8000;
            foreach (var segment in roads)
            {
                if (x < Math.Min(segment.X0, segment.X1) - road || x > Math.Max(segment.X0, segment.X1) + road ||
                    z < Math.Min(segment.Z0, segment.Z1) - road || z > Math.Max(segment.Z0, segment.Z1) + road) continue;
                road = Math.Min(road, segment.SampleWithDist(x, z).Distance);
            }
            if (road >= 88) candidates.Add(new(i, x, z, soil, grade, cross, water, fresh, road));
        }

        foreach (var district in Districts)
        {
            var fits = new Dictionary<int, (ChaosTownSite Site, double Good)>();
            var shortlist = candidates
                .Where(c => (!district.Waterside || c.Water < 190) && (district.MinRise == 0 || c.Grade > 0)
                    && district.Set switch
                    {
                        "utilitarian" => c.Road < 480,
                        "heights" => c.Soil.Elevation > sea + 25,
                        "long_caravan" => c.Soil.Elevation > sea + 40,
                        "rural" => c.Soil.Elevation > sea + 7,
                        _ => true
                    })
                .OrderByDescending(c => Score(district, c));
            foreach (var c in shortlist)
            {
                if (finder.Nearest(_ => true, c.X, c.Z).Metres < 810) continue;
                var site = Measure(district, c, ground, out double error);
                if (site == null) continue;
                fits[c.Node] = (site, Score(district, c) / (1 + .09 * error));
                if (fits.Count == 72) break;
            }
            foreach (int gap in (int[])[1440, 1100, 810])
            {
                var chosen = finder.Choose(new()
                {
                    Most = 1, Chance = .05, Draw = 40 + Array.IndexOf(Districts, district),
                    Good = i => fits[i].Good, Apart = _ => gap,
                }, fits.Keys.Select(i => new PlaceCandidate(i, 1, 0)), found =>
                {
                    var site = fits[found.Node].Site;
                    sites.Add(site);
                    return new ChaosSite(district.Set, district.Name, ChaosSiteKind.TradeTown,
                        found.Node, found.X, found.Z, site.Origin.Y, found.Good);
                });
                if (chosen.Count > 0) break;
            }
        }
        foreach (var site in sites) Grade(ground, site, pads);
        return [.. sites];
    }

    private static double Score(District d, Candidate c)
    {
        double high = Math.Min(1, c.Soil.Elevation / 100);
        double bank = Math.Exp(-Math.Abs(c.Water - 70) / 70);
        double fresh = c.Fresh < 160 ? 1 : 0;
        double aspect = d.Set switch
        {
            "heights" => high + .6 * c.Soil.Temperature,
            "celestial" => high + .6 * (1 - c.Soil.Moisture),
            "long_caravan" => high + .85 * (1 - c.Soil.Moisture),
            "colonial" => bank + .6 * c.Soil.Temperature + .7 * (1 - high),
            "still_current" => bank + 2 * fresh + .7 * c.Soil.Moisture,
            "necromancers" => bank + 2 * fresh + .65 * (1 - c.Soil.Temperature),
            "utilitarian" => 2.5 * Math.Exp(-c.Road / 300),
            _ => c.Soil.Moisture + .65 * (1 - high)
        };
        return (1 + aspect) / (1 + 4 * c.Cross + 4 * Math.Abs(c.Grade - d.Rise / Side));
    }

    private static ChaosTownSite? Measure(District d, Candidate c, WalkedGround ground, out double error)
    {
        error = 0;
        int depth = d.Rows * Side, north = c.Z - depth / 2;
        // The approach and both edges of the plot must stand on dry land.
        float[] floors = new float[d.Rows];
        for (int row = 0; row < d.Rows; row++)
        {
            double sum = 0, lo = double.MaxValue, hi = double.MinValue;
            int count = 0;
            for (int z = 0; z <= Side; z += 7)
            for (int x = -Half; x <= Half; x += 7)
            {
                var at = ground.At(c.X + x, north + row * Side + z, slope: false);
                if (at.Water != WaterKind.None || at.Place != null || at.Road != null) return null;
                sum += at.Height;
                lo = Math.Min(lo, at.Height);
                hi = Math.Max(hi, at.Height);
                count++;
            }
            double mean = sum / count;
            if (row == 0) floors[0] = (float)ChaosVoxelPitch.Snap(mean, ChaosVoxelPitch.Medium);
            else
            {
                double rise = mean - floors[row - 1];
                if (d.MinRise > 0 && rise < d.MinRise * .45) return null;
                floors[row] = floors[row - 1] + Math.Clamp(.75f * (float)Math.Round(rise / .75), d.MinRise, d.MaxRise);
            }
            double cut = Math.Max(hi - floors[row], floors[row] - lo);
            if (cut > 4) return null;
            error += cut;
        }
        for (int z = 0; z <= 36; z += 4)
        {
            var at = ground.At(c.X, north - z, slope: false);
            if (at.Water != WaterKind.None || Math.Abs(at.Height - floors[0]) > 5) return null;
        }
        if (d.Waterside && !HasBank()) return null;
        return new(d.Set, d.Name, new(c.X - Half, floors[0], north), 3, d.Rows, Side, floors);

        bool HasBank()
        {
            // Keep water in sight. Check the actual bank, not only a river node.
            for (int offset = 8; offset <= 80; offset += 8)
            for (int along = -40; along <= 40; along += 8)
            {
                int z = c.Z + along * depth / 84;
                if (Wet(c.X - Half - offset, z) || Wet(c.X + Half + offset, z) ||
                    Wet(c.X + along, north + depth + offset) || Wet(c.X + along, north - offset)) return true;
            }
            return false;
        }
        bool Wet(int x, int z) => ground.At(x, z, slope: false).Water != WaterKind.None;
    }

    private static void Grade(WalkedGround ground, ChaosTownSite site, Dictionary<string, ChaosSitePad> pads)
    {
        double x = site.Origin.X + Half, north = site.Origin.Z;
        for (int row = site.Rows - 1; row >= 0; row--)
        {
            var place = LevelPlace.Rectangle($"{site.Set}-row-{row}", x, north + (row + .5) * Side,
                site.Width, Side, 0, site.RowFloors[row] - ChaosPorteSite.PavingUnderMetres, 10);
            Add(place, ChaosTerrainMaterial.RoadDirt);
        }
        Add(LevelPlace.Rectangle(site.Set + "-gate", x, north - 3, 7, 6, 0, site.Origin.Y, 2),
            ChaosTerrainMaterial.RoadCobble);

        void Add(LevelPlace place, ChaosTerrainMaterial surface)
        {
            ground.Add(place);
            pads[place.Name] = new(place.Name, place.X, place.Z, Math.Max(place.HalfLength, place.HalfWidth),
                place.Skirt, place.Height, surface, true);
        }
    }
}
