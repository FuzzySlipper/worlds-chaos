using System.Numerics;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Chaos.Land;

/// <summary>Kind of settlement site placed on a generated Chaos country.</summary>
internal enum ChaosSiteKind : byte
{
    Stronghold,
    TradeTown,
    Outpost,
}

/// <summary>A chosen settlement location on the generated country.</summary>
internal sealed record ChaosSite(string Id, string Name, ChaosSiteKind Kind, int Node, double X, double Z, double Elevation, double Suitability);

/// <summary>
/// Engine-free seeded country for Chaos and Opportunity built on <c>RustyWorlds.Land</c>.
/// Owns deterministic geography, settlement site placement, flat voxel-aligned site pads,
/// graded road corridors, and stratified small-cube column queries. Safe to query concurrently.
/// </summary>
internal sealed class ChaosLand
{
    /// <summary>Beach band height above sea level, in metres.</summary>
    internal const double SandBand = 1.4;

    private const double HummockWave = 28, HummockAmp = 1.1, LumpWave = 9, LumpAmp = .28;
    private const ulong HummockSalt = 0xA24BAED4963EE407UL, LumpSalt = 0x9FB21C651E98DF25UL;

    private readonly ChaosSite[] sites;
    private readonly ChaosSitePad[] pads;
    private readonly ChaosRoadSegment[] roads;

    private ChaosLand(ulong seed, LandFields fields)
    {
        Seed = seed;
        Fields = fields;
        Map = ChaosLandRecipe.MakeMap(fields, seed);
        sites = ChooseSites(Map, seed);
        pads = BuildSitePads(sites);
        roads = BuildPrimaryRoadSegments(Map, sites, seed);
    }

    /// <summary>Generates a fresh country from <paramref name="seed"/>.</summary>
    internal static ChaosLand Generate(ulong seed) => new(seed, ChaosLandRecipe.MakeFields(seed));

    /// <summary>Restores the exact same country from saved <see cref="LandFields"/>.</summary>
    internal static ChaosLand FromFields(ulong seed, LandFields fields) => new(seed, fields);

    internal ulong Seed { get; }
    internal LandFields Fields { get; }
    internal LandMap Map { get; }
    internal LandGrid Grid => Fields.Grid;
    internal double SeaLevel => Map.Heights.WaterLevel;

    internal IReadOnlyList<ChaosSite> Sites => sites;
    internal IReadOnlyList<ChaosSitePad> SitePads => pads;
    internal IReadOnlyList<ChaosRoadSegment> RoadSegments => roads;

    internal ChaosSite Redgate => sites[0];
    internal ChaosSite Northbank => sites[1];

    /// <summary>Returns the final ground elevation (including micro-relief, site pads, and graded roads) at (x, z).</summary>
    internal double HeightAt(double x, double z) => ColumnAt(x, z).SurfaceY;

    /// <summary>
    /// Samples the full stratified terrain column at (x, z) for small-cube voxel realization,
    /// road draping, and gameplay queries. Thread-safe and allocation-free.
    /// </summary>
    internal ChaosColumn ColumnAt(double x, double z)
    {
        Ground g = Map.At(x, z);
        double surface = NaturalHeight(g, x, z);
        double waterY = Math.Max(SeaLevel, Math.Max(g.RiverSurface, g.LakeSurface));

        // Estimate local slope from finite differences on the natural terrain.
        double hx = NaturalHeight(Map.WithoutRivers(x + 2, z), x + 2, z);
        double hz = NaturalHeight(Map.WithoutRivers(x, z + 2), x, z + 2);
        double slope = Math.Sqrt(((hx - surface) * (hx - surface) + (hz - surface) * (hz - surface)) / 4.0);

        bool onPad = false;
        ChaosTerrainMaterial? overrideTop = null;
        foreach (ChaosSitePad pad in pads)
        {
            double w = pad.WeightAt(x, z);
            if (w <= 0) continue;
            surface += (pad.Elevation - surface) * w;
            slope *= 1 - w;
            if (w >= .999)
            {
                onPad = true;
                overrideTop = pad.Surface;
            }
        }

        bool onRoad = false;
        if (!onPad)
        {
            foreach (ChaosRoadSegment seg in roads)
            {
                (double w, double roadY) = seg.Sample(x, z);
                if (w <= 0) continue;
                surface += (roadY - surface) * w;
                slope *= 1 - .7 * w;
                if (w >= .95)
                {
                    onRoad = true;
                    overrideTop = seg.Surface;
                }
            }
        }

        ChaosWaterKind waterKind = waterY > surface
            ? (g.InLake ? ChaosWaterKind.Lake : g.InRiver ? ChaosWaterKind.River : ChaosWaterKind.Sea)
            : ChaosWaterKind.None;

        Biome biome = Biomes.Of(g.Temperature, g.Moisture, g.Rock, new());
        double hardness = Rock.Hardness(Seed, x, z, ChaosLandRecipe.RockRules);
        double solubility = Rock.Solubility(Seed, x, z, ChaosLandRecipe.RockRules);
        RockKind rockKind = Rock.Kind(hardness, solubility, ChaosLandRecipe.RockRules);
        ChaosTerrainMaterial bedrock = BedrockFor(rockKind);

        ChaosTerrainMaterial top;
        ChaosTerrainMaterial subsurface;
        double soilDepth;

        if (overrideTop is ChaosTerrainMaterial authored)
        {
            top = authored;
            subsurface = ChaosTerrainMaterial.Gravel;
            soilDepth = 1.0;
        }
        else if (waterKind == ChaosWaterKind.River)
        {
            top = ChaosTerrainMaterial.Riverbed;
            subsurface = ChaosTerrainMaterial.Gravel;
            soilDepth = .6;
        }
        else if (waterKind != ChaosWaterKind.None)
        {
            top = ChaosTerrainMaterial.Sand;
            subsurface = ChaosTerrainMaterial.Clay;
            soilDepth = .8;
        }
        else if (g.Rock >= .55 || slope >= .65)
        {
            top = bedrock;
            subsurface = bedrock;
            soilDepth = 0;
        }
        else if (surface <= SeaLevel + SandBand && !g.InRiver)
        {
            top = ChaosTerrainMaterial.Sand;
            subsurface = ChaosTerrainMaterial.Sand;
            soilDepth = 1.4;
        }
        else
        {
            (top, subsurface, soilDepth) = BiomeStrata(biome, g.Rock, slope);
        }

        return new ChaosColumn(
            SurfaceY: surface,
            WaterY: waterY,
            WaterKind: waterKind,
            Biome: biome,
            RockKind: rockKind,
            Slope: slope,
            TopMaterial: top,
            SubsurfaceMaterial: subsurface,
            BedrockMaterial: bedrock,
            SoilDepth: soilDepth,
            IsOnSitePad: onPad,
            IsOnRoad: onRoad);
    }

    /// <summary>Human-readable country description at (x, z).</summary>
    internal string CountryAt(double x, double z)
    {
        ChaosColumn col = ColumnAt(x, z);
        if (col.IsOnSitePad) return "in a settlement";
        if (col.IsOnRoad) return "on a road";
        if (col.IsUnderWater)
            return col.WaterKind switch
            {
                ChaosWaterKind.Lake => "in a lake",
                ChaosWaterKind.River => "in a river",
                _ => "in the sea",
            };
        if (col.TopMaterial == ChaosTerrainMaterial.Sand) return "on the shore";
        if (col.TopMaterial == col.BedrockMaterial) return "on bare rock";
        return col.Biome switch
        {
            Biome.IceField => "on ice",
            Biome.Tundra => "on the tundra",
            Biome.BorealForest => "in northern woods",
            Biome.ColdSteppe => "on highland steppe",
            Biome.TemperateForest => "in woodland",
            Biome.Grassland => "on grassland",
            Biome.Shrubland => "in scrubland",
            Biome.Desert => "in dry country",
            Biome.Rainforest => "in dense woodland",
            _ => "on rocky slopes",
        };
    }

    /// <summary>
    /// Builds a <see cref="Road"/> polyline draped at land elevation between two sites
    /// so <c>RustyWorlds.Roads</c> convoys can travel directly over generated country.
    /// </summary>
    internal Road BuildRoad(string name, string place, ChaosSite from, ChaosSite to, double stepMetres = 64, params IEnumerable<Gate> gates)
    {
        double dx = to.X - from.X, dz = to.Z - from.Z;
        double dist = Math.Sqrt(dx * dx + dz * dz);
        int steps = Math.Max(2, (int)Math.Ceiling(dist / Math.Max(8, stepMetres)));
        List<Vector3> pts = new(steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps;
            double x = from.X + dx * t, z = from.Z + dz * t;
            double y = HeightAt(x, z);
            pts.Add(new Vector3((float)x, (float)y, (float)z));
        }
        return new Road(name, place, pts, gates);
    }

    private double NaturalHeight(in Ground land, double x, double z)
    {
        double rough = land.Uneven * LandNoise.Ease(SeaLevel, SeaLevel + 5, land.Elevation);
        if (rough <= 0) return land.Elevation;
        double bumps = HummockAmp * LandNoise.Gradient(Seed ^ HummockSalt, x / HummockWave, z / HummockWave)
            + LumpAmp * LandNoise.Gradient(Seed ^ LumpSalt, x / LumpWave, z / LumpWave);
        return land.Elevation + rough * bumps;
    }

    private static ChaosTerrainMaterial BedrockFor(RockKind kind) => kind switch
    {
        RockKind.Shale => ChaosTerrainMaterial.Shale,
        RockKind.Sandstone => ChaosTerrainMaterial.Sandstone,
        RockKind.Limestone => ChaosTerrainMaterial.Limestone,
        _ => ChaosTerrainMaterial.Granite,
    };

    private static (ChaosTerrainMaterial Top, ChaosTerrainMaterial Subsurface, double Depth) BiomeStrata(Biome biome, double rock, double slope)
    {
        double depthScale = Math.Clamp(1.0 - rock * .7 - slope * .6, .25, 1.0);
        return biome switch
        {
            Biome.IceField => (ChaosTerrainMaterial.Ice, ChaosTerrainMaterial.Ice, 2.0 * depthScale),
            Biome.Tundra => (ChaosTerrainMaterial.Snow, ChaosTerrainMaterial.Gravel, 1.0 * depthScale),
            Biome.BorealForest => (ChaosTerrainMaterial.ForestFloor, ChaosTerrainMaterial.Soil, 1.4 * depthScale),
            Biome.TemperateForest or Biome.Rainforest => (ChaosTerrainMaterial.ForestFloor, ChaosTerrainMaterial.Soil, 1.8 * depthScale),
            Biome.Grassland => (ChaosTerrainMaterial.Grass, ChaosTerrainMaterial.Soil, 1.8 * depthScale),
            Biome.ColdSteppe or Biome.Shrubland => (ChaosTerrainMaterial.Meadow, ChaosTerrainMaterial.Clay, 1.3 * depthScale),
            Biome.Desert => (ChaosTerrainMaterial.Sand, ChaosTerrainMaterial.Sandstone, 1.1 * depthScale),
            _ => (ChaosTerrainMaterial.Grass, ChaosTerrainMaterial.Soil, 1.2 * depthScale),
        };
    }

    private static ChaosSite[] ChooseSites(LandMap map, ulong seed)
    {
        LandGrid grid = map.Fields.Grid;
        double sea = map.Heights.WaterLevel;
        PlaceFinder<ChaosSite> finder = new(grid, seed, site => (site.X, site.Z));

        // Build candidate list from all habitable dry lowland/midland nodes.
        double[] suitability = new double[grid.Count];
        List<PlaceCandidate> candidates = [];
        for (int i = 0; i < grid.Count; i++)
        {
            Ground node = map.AtNode(i);
            if (node.Elevation <= sea + 2.0 || node.InLake) continue;
            // Prefer gentle, fertile, accessible terrain well below peak mountain ridges.
            double elevScore = 1.0 - LandNoise.Ease(sea + 55, sea + 140, node.Elevation);
            double rockPenalty = 1.0 - node.Rock;
            double roughPenalty = 1.0 - .6 * node.Uneven;
            double tempScore = LandNoise.Ease(.15, .45, node.Temperature) * (1.0 - .5 * LandNoise.Ease(.85, 1.0, node.Temperature));
            double moistureScore = .4 + .6 * LandNoise.Ease(.1, .5, node.Moisture);
            double score = elevScore * rockPenalty * roughPenalty * tempScore * moistureScore;
            suitability[i] = score;
            if (score >= .20) candidates.Add(new PlaceCandidate(i, Weight: 1, Within: 2));
        }

        bool IsDryAtPoint(int i)
        {
            Ground exact = map.At(grid.X(i), grid.Z(i));
            return exact.Elevation > sea + 1.5 && !exact.InLake && !exact.InRiver;
        }

        // 1. Redgate: central/southern stronghold.
        finder.Choose(new PlaceRules<ChaosSite>
        {
            Most = 1,
            Good = i => suitability[i],
            LeastGood = .25,
            Fits = IsDryAtPoint,
            Chance = .08,
            Draw = 1,
        }, candidates, found => new ChaosSite("redgate", "Redgate", ChaosSiteKind.Stronghold, found.Node, found.X, found.Z, SnapHeight(map, found.X, found.Z), found.Good));

        // 2. Northbank: major trade town separated by at least 1,000 m from Redgate.
        finder.Choose(new PlaceRules<ChaosSite>
        {
            Most = 1,
            Good = i => suitability[i],
            LeastGood = .22,
            Fits = IsDryAtPoint,
            Apart = _ => 1000,
            Chance = .08,
            Draw = 2,
        }, candidates, found => new ChaosSite("northbank", "Northbank", ChaosSiteKind.TradeTown, found.Node, found.X, found.Z, SnapHeight(map, found.X, found.Z), found.Good));

        // 3. Outposts / villages spaced at least 750 m from existing settlements.
        string[] outpostNames = ["Millford", "Stonebridge", "Ashvale", "Highwatch"];
        int outpostIndex = 0;
        finder.Choose(new PlaceRules<ChaosSite>
        {
            Most = outpostNames.Length,
            Good = i => suitability[i],
            LeastGood = .20,
            Fits = IsDryAtPoint,
            Apart = _ => 750,
            Chance = .12,
            Draw = 3,
        }, candidates, found =>
        {
            string name = outpostNames[outpostIndex++];
            return new ChaosSite(name.ToLowerInvariant(), name, ChaosSiteKind.Outpost, found.Node, found.X, found.Z, SnapHeight(map, found.X, found.Z), found.Good);
        });

        return [.. finder.Places];
    }

    private static double SnapHeight(LandMap map, double x, double z) =>
        ChaosVoxelPitch.Snap(map.At(x, z).Elevation, ChaosVoxelPitch.Medium);

    private static ChaosSitePad[] BuildSitePads(ChaosSite[] sites)
    {
        ChaosSitePad[] result = new ChaosSitePad[sites.Length];
        for (int i = 0; i < sites.Length; i++)
        {
            ChaosSite site = sites[i];
            double radius = site.Kind switch
            {
                ChaosSiteKind.Stronghold => 28,
                ChaosSiteKind.TradeTown => 24,
                _ => 14,
            };
            result[i] = new ChaosSitePad(site.Id, site.X, site.Z, radius, BlendWidth: 16, site.Elevation);
        }
        return result;
    }

    private static ChaosRoadSegment[] BuildPrimaryRoadSegments(LandMap map, ChaosSite[] sites, ulong seed)
    {
        if (sites.Length < 2) return [];
        ChaosSite from = sites[1], to = sites[0];
        double dx = to.X - from.X, dz = to.Z - from.Z;
        double dist = Math.Sqrt(dx * dx + dz * dz);
        int count = Math.Max(4, (int)Math.Ceiling(dist / 64));
        ChaosRoadSegment[] segments = new ChaosRoadSegment[count];

        double prevX = from.X, prevZ = from.Z, prevY = from.Elevation;
        for (int i = 1; i <= count; i++)
        {
            double t = (double)i / count;
            double x = from.X + dx * t, z = from.Z + dz * t;
            double y = i == count
                ? to.Elevation
                : ChaosVoxelPitch.Snap(Math.Max(map.Heights.WaterLevel + .5, map.At(x, z).Elevation), ChaosVoxelPitch.Medium);
            segments[i - 1] = new ChaosRoadSegment(prevX, prevZ, prevY, x, z, y, HalfWidth: 2.5, BlendWidth: 4.0);
            (prevX, prevZ, prevY) = (x, z, y);
        }
        _ = seed;
        return segments;
    }
}
