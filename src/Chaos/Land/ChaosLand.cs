using System.Collections.Concurrent;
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
    private const double RoadGridCell = 64.0;
    private const double RouteSpacingMetres = 16.0;
    private const double BridgeClearanceMetres = 1.0;
    internal const double BridgeDeckThicknessMetres = 0.5;

    private sealed record CachedSeedData(
        LandFields Fields,
        LandMap Map,
        ChaosSite[] Sites,
        ChaosSitePad[] Pads,
        Vector3[] PrimaryRoadPoints,
        ChaosRoadSegment[] Roads,
        ChaosBridgeCrossing[] Bridges,
        Dictionary<(int X, int Z), int[]> RoadGrid,
        double PrimaryRoadLength,
        double PrimaryRoadMaxGrade);

    private static readonly ConcurrentDictionary<ulong, CachedSeedData> SeedCache = new();

    private readonly ChaosSite[] sites;
    private readonly ChaosSitePad[] pads;
    private readonly Vector3[] primaryRoadPoints;
    private readonly ChaosRoadSegment[] roads;
    private readonly ChaosBridgeCrossing[] bridges;
    private readonly Dictionary<(int X, int Z), int[]> roadGrid;
    private readonly HashSet<int> destroyedBridges = [];

    private ChaosLand(ulong seed, LandFields fields)
    {
        Seed = seed;
        Fields = fields;
        Map = ChaosLandRecipe.MakeMap(fields, seed);
        sites = ChooseSites(Map, seed);
        pads = BuildSitePads(sites);
        (primaryRoadPoints, roads, bridges, PrimaryRoadLength, PrimaryRoadMaxGrade) = BuildRoutedPrimaryRoad(Map, sites, pads, seed);
        roadGrid = IndexRoadSegments(roads);
    }

    private ChaosLand(ulong seed, CachedSeedData cached)
    {
        Seed = seed;
        Fields = cached.Fields;
        Map = cached.Map;
        sites = cached.Sites;
        pads = cached.Pads;
        primaryRoadPoints = cached.PrimaryRoadPoints;
        roads = cached.Roads;
        bridges = cached.Bridges;
        roadGrid = cached.RoadGrid;
        PrimaryRoadLength = cached.PrimaryRoadLength;
        PrimaryRoadMaxGrade = cached.PrimaryRoadMaxGrade;
    }

    /// <summary>Generates a fresh country from <paramref name="seed"/> (reusing immutable cached fields/routing per seed; mutable bridge state is per instance).</summary>
    internal static ChaosLand Generate(ulong seed)
    {
        CachedSeedData cached = SeedCache.GetOrAdd(seed, s =>
        {
            LandFields f = ChaosLandRecipe.MakeFields(s);
            LandMap m = ChaosLandRecipe.MakeMap(f, s);
            ChaosSite[] st = ChooseSites(m, s);
            ChaosSitePad[] pd = BuildSitePads(st);
            (Vector3[] pts, ChaosRoadSegment[] rds, ChaosBridgeCrossing[] br, double len, double grade) = BuildRoutedPrimaryRoad(m, st, pd, s);
            return new CachedSeedData(f, m, st, pd, pts, rds, br, IndexRoadSegments(rds), len, grade);
        });
        return new ChaosLand(seed, cached);
    }

    /// <summary>Restores the exact same country from saved <see cref="LandFields"/>.</summary>
    internal static ChaosLand FromFields(ulong seed, LandFields fields) => new(seed, fields);

    internal ulong Seed { get; }
    internal LandFields Fields { get; }
    internal LandMap Map { get; }
    internal LandGrid Grid => Fields.Grid;
    internal double SeaLevel => Map.Heights.WaterLevel;

    internal IReadOnlyList<ChaosSite> Sites => sites;
    internal IReadOnlyList<ChaosSitePad> SitePads => pads;
    internal IReadOnlyList<Vector3> PrimaryRoadPoints => primaryRoadPoints;
    internal IReadOnlyList<ChaosRoadSegment> RoadSegments => roads;
    internal IReadOnlyList<ChaosBridgeCrossing> Bridges => bridges;
    internal double PrimaryRoadLength { get; }
    internal double PrimaryRoadMaxGrade { get; }

    internal ChaosSite Redgate => sites[0];
    internal ChaosSite Northbank => sites[1];
    internal IReadOnlyCollection<int> DestroyedBridges => destroyedBridges;

    /// <summary>Marks a bridge deck collapsed so water is exposed beneath it and wagons stop before the gap.</summary>
    internal void DestroyBridge(int bridgeIndex) => destroyedBridges.Add(bridgeIndex);

    /// <summary>Restores a collapsed bridge deck.</summary>
    internal void RestoreBridge(int bridgeIndex) => destroyedBridges.Remove(bridgeIndex);

    /// <summary>Whether bridge <paramref name="bridgeIndex"/> has been destroyed.</summary>
    internal bool IsBridgeDestroyed(int bridgeIndex) => bridgeIndex > 0 && destroyedBridges.Contains(bridgeIndex);

    /// <summary>Returns the elevation somebody stands on at (x, z): intact bridge deck if present, otherwise ground surface.</summary>
    internal double StandHeightAt(double x, double z) => ColumnAt(x, z).StandY;

    /// <summary>Returns the walkable ground elevation (including site pads, graded roads, and intact bridge decks) at (x, z).</summary>
    internal double HeightAt(double x, double z) => StandHeightAt(x, z);

    /// <summary>
    /// Fast chunk-grid sampler for small-cube voxel realization: pre-filters site pads and road segments by the chunk
    /// bounds and computes local slope from adjacent sampled cells instead of extra map lookups.
    /// <paramref name="columns"/> must have length <c>size * size</c> (indexed <c>z * size + x</c>).
    /// </summary>
    internal void SampleChunkColumns(double originX, double originZ, double step, int size, Span<ChaosColumn> columns, out double minHaloY)
    {
        int gridSize = size + 2;
        double[] rawY = new double[gridSize * gridSize];
        Ground[] grounds = new Ground[size * size];

        // Sample natural height over a 1-cell halo so slope and cliff skirts need zero extra map calls.
        for (int gz = 0; gz < gridSize; gz++)
        {
            double wz = originZ + (gz - 1) * step;
            int row = gz * gridSize;
            for (int gx = 0; gx < gridSize; gx++)
            {
                double wx = originX + (gx - 1) * step;
                Ground g = Map.At(wx, wz);
                rawY[row + gx] = NaturalHeight(g, wx, wz);
                if (gx >= 1 && gx <= size && gz >= 1 && gz <= size)
                    grounds[(gz - 1) * size + (gx - 1)] = g;
            }
        }

        double minX = originX - step, maxX = originX + size * step;
        double minZ = originZ - step, maxZ = originZ + size * step;

        List<ChaosSitePad>? activePads = null;
        foreach (ChaosSitePad pad in pads)
        {
            double reach = pad.Radius + pad.BlendWidth;
            if (pad.X + reach < minX || pad.X - reach > maxX || pad.Z + reach < minZ || pad.Z - reach > maxZ) continue;
            (activePads ??= []).Add(pad);
        }

        List<ChaosRoadSegment>? activeRoads = CollectRoadSegments(minX, maxX, minZ, maxZ);

        double haloMin = double.PositiveInfinity;
        for (int i = 0; i < gridSize; i++)
        {
            haloMin = Math.Min(haloMin, rawY[i]);
            haloMin = Math.Min(haloMin, rawY[(gridSize - 1) * gridSize + i]);
            haloMin = Math.Min(haloMin, rawY[i * gridSize]);
            haloMin = Math.Min(haloMin, rawY[i * gridSize + (gridSize - 1)]);
        }
        minHaloY = haloMin;

        double invSpan = 1.0 / (2.0 * step);
        for (int z = 0; z < size; z++)
        {
            double wz = originZ + z * step;
            int gRow = (z + 1) * gridSize;
            int outRow = z * size;
            for (int x = 0; x < size; x++)
            {
                double wx = originX + x * step;
                Ground g = grounds[outRow + x];
                int center = gRow + x + 1;
                double surface = rawY[center];
                double dxH = (rawY[center + 1] - rawY[center - 1]) * invSpan;
                double dzH = (rawY[center + gridSize] - rawY[center - gridSize]) * invSpan;
                double slope = Math.Sqrt(dxH * dxH + dzH * dzH);
                double waterY = Math.Max(SeaLevel, Math.Max(g.RiverSurface, g.LakeSurface));

                bool onPad = false;
                ChaosTerrainMaterial? overrideTop = null;
                if (activePads is not null)
                {
                    foreach (ChaosSitePad pad in activePads)
                    {
                        double w = pad.WeightAt(wx, wz);
                        if (w <= 0) continue;
                        if (w < .999 && g.InRiver && waterY > surface) continue;
                        surface += (pad.Elevation - surface) * w;
                        slope *= 1 - w;
                        if (w >= .999)
                        {
                            onPad = true;
                            overrideTop = pad.Surface;
                        }
                    }
                }

                bool onRoad = false;
                bool onBridge = false;
                double? bridgeDeckY = null;
                int bridgeIndex = 0;
                if (!onPad && activeRoads is not null)
                {
                    if (SampleBestRoad(activeRoads, wx, wz, out double bestW, out double bestY, out ChaosRoadSegment? bestSeg))
                    {
                        bool intactBridge = bestSeg!.IsBridge && !IsBridgeDestroyed(bestSeg.BridgeIndex);
                        if (bestSeg.IsBridge)
                        {
                            if (intactBridge && bestW >= .95)
                            {
                                // Keep the river's own bed and water underneath; expose the deck separately so bridges are not dams.
                                onRoad = true;
                                onBridge = true;
                                bridgeDeckY = ChaosVoxelPitch.Snap(bestY, ChaosVoxelPitch.Medium);
                                bridgeIndex = bestSeg.BridgeIndex;
                                if (waterY <= surface)
                                {
                                    surface += (bestY - surface) * bestW;
                                    overrideTop = bestSeg.Surface;
                                }
                                slope *= 1 - .7 * bestW;
                            }
                            else if (intactBridge && waterY <= surface)
                            {
                                surface += (bestY - surface) * bestW;
                                slope *= 1 - .7 * bestW;
                            }
                        }
                        else
                        {
                            surface += (bestY - surface) * bestW;
                            slope *= 1 - .7 * bestW;
                            if (bestW >= .95)
                            {
                                onRoad = true;
                                overrideTop = bestSeg.Surface;
                            }
                        }
                    }
                }

                ChaosWaterKind waterKind = waterY > surface
                    ? (g.InLake ? ChaosWaterKind.Lake : g.InRiver ? ChaosWaterKind.River : ChaosWaterKind.Sea)
                    : ChaosWaterKind.None;

                Biome biome = Biomes.Of(g.Temperature, g.Moisture, g.Rock, new());
                double hardness = Rock.Hardness(Seed, wx, wz, ChaosLandRecipe.RockRules);
                double solubility = Rock.Solubility(Seed, wx, wz, ChaosLandRecipe.RockRules);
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

                columns[outRow + x] = new ChaosColumn(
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
                    IsOnRoad: onRoad,
                    IsOnBridge: onBridge,
                    BridgeDeckY: bridgeDeckY,
                    BridgeThickness: bridgeDeckY is not null ? BridgeDeckThicknessMetres : 0,
                    BridgeIndex: bridgeIndex);
            }
        }
    }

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
            if (w < .999 && g.InRiver && waterY > surface) continue;
            surface += (pad.Elevation - surface) * w;
            slope *= 1 - w;
            if (w >= .999)
            {
                onPad = true;
                overrideTop = pad.Surface;
            }
        }

        bool onRoad = false;
        bool onBridge = false;
        double? bridgeDeckY = null;
        int bridgeIndex = 0;
        if (!onPad && roadGrid.TryGetValue((RoadCell(x), RoadCell(z)), out int[]? cellSegments))
        {
            if (SampleBestRoad(cellSegments, x, z, out double bestW, out double bestY, out ChaosRoadSegment? bestSeg))
            {
                bool intactBridge = bestSeg!.IsBridge && !IsBridgeDestroyed(bestSeg.BridgeIndex);
                if (bestSeg.IsBridge)
                {
                    if (intactBridge && bestW >= .95)
                    {
                        onRoad = true;
                        onBridge = true;
                        bridgeDeckY = ChaosVoxelPitch.Snap(bestY, ChaosVoxelPitch.Medium);
                        bridgeIndex = bestSeg.BridgeIndex;
                        if (waterY <= surface)
                        {
                            surface += (bestY - surface) * bestW;
                            overrideTop = bestSeg.Surface;
                        }
                        slope *= 1 - .7 * bestW;
                    }
                    else if (intactBridge && waterY <= surface)
                    {
                        surface += (bestY - surface) * bestW;
                        slope *= 1 - .7 * bestW;
                    }
                }
                else
                {
                    surface += (bestY - surface) * bestW;
                    slope *= 1 - .7 * bestW;
                    if (bestW >= .95)
                    {
                        onRoad = true;
                        overrideTop = bestSeg.Surface;
                    }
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
            IsOnRoad: onRoad,
            IsOnBridge: onBridge,
            BridgeDeckY: bridgeDeckY,
            BridgeThickness: bridgeDeckY is not null ? BridgeDeckThicknessMetres : 0,
            BridgeIndex: bridgeIndex);
    }

    /// <summary>Human-readable country description at (x, z).</summary>
    internal string CountryAt(double x, double z)
    {
        ChaosColumn col = ColumnAt(x, z);
        if (col.IsOnSitePad) return "in a settlement";
        if (col.IsOnBridge) return "on a bridge";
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
    /// Returns the <see cref="Road"/> between Northbank and Redgate built from the exact same routed polyline
    /// (<see cref="PrimaryRoadPoints"/>) that grades <see cref="RoadSegments"/>, so convoys never drive beside their road.
    /// </summary>
    internal Road BuildPrimaryRoad(string name, string place, bool reverse = false, params IEnumerable<Gate> gates)
    {
        Vector3[] pts = reverse ? [.. primaryRoadPoints.Reverse()] : primaryRoadPoints;
        return new Road(name, place, pts, gates);
    }

    /// <summary>
    /// Builds a <see cref="Road"/> polyline between two sites for <c>RustyWorlds.Roads</c>.
    /// For Northbank &lt;-&gt; Redgate this returns the routed <see cref="BuildPrimaryRoad"/> directly.
    /// </summary>
    internal Road BuildRoad(string name, string place, ChaosSite from, ChaosSite to, double stepMetres = 64, params IEnumerable<Gate> gates)
    {
        if (sites.Length >= 2)
        {
            if (from.Id == Northbank.Id && to.Id == Redgate.Id)
                return BuildPrimaryRoad(name, place, reverse: false, gates);
            if (from.Id == Redgate.Id && to.Id == Northbank.Id)
                return BuildPrimaryRoad(name, place, reverse: true, gates);
        }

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
        if (land.InRiver) return land.Elevation;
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
        Math.Round(map.At(x, z).Elevation, MidpointRounding.AwayFromZero);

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

    private static (Vector3[] Points, ChaosRoadSegment[] Segments, ChaosBridgeCrossing[] Bridges, double Length, double MaxGrade) BuildRoutedPrimaryRoad(LandMap map, ChaosSite[] sites, ChaosSitePad[] pads, ulong seed)
    {
        if (sites.Length < 2) return ([], [], [], 0, 0);
        ChaosSite redgate = sites[0], northbank = sites[1];
        double sea = map.Heights.WaterLevel;

        // 1. Route along a 16 m TrailGround grid avoiding seas, lakes, and steep cliffs while bridging rivers.
        LandGrid grid = LandGrid.For(ChaosLandRecipe.Size, RouteSpacingMetres, most: int.MaxValue);
        float[] heights = new float[grid.Count];
        TrailGround ground = new(grid, heights);
        Parallel.For(0, grid.Count, i =>
        {
            Ground g = map.At(grid.X(i), grid.Z(i));
            if (g.InLake || g.Elevation <= sea + 0.5)
            {
                ground.Closed[i] = true;
                heights[i] = (float)g.Elevation;
                return;
            }
            if (g.InRiver)
            {
                ground.Crossing[i] = TrailCrossing.Bridge;
                ground.CrossingCost[i] = 200f;
                heights[i] = (float)(Math.Max(g.RiverSurface, g.Elevation) + BridgeClearanceMetres);
                return;
            }
            heights[i] = (float)g.Elevation;
        });

        TrailPlace from = new("Northbank", northbank.X, northbank.Z);
        TrailPlace to = new("Redgate", redgate.X, redgate.Z);
        TrailRouter router = new(ground, new TrailSettings { Trodden = 1 });
        TrailRoute? route = router.Link(from, to);

        List<(double X, double Z)> plan = [];
        if (route is not null)
        {
            (double X, double Z)[] smoothed = new TrailPaths(router.Network, seed, new TrailPathSettings { Strays = 3 }).Along(route.Nodes);
            ChaosSitePad redgatePad = pads[0], northbankPad = pads[1];
            double northSkip = northbankPad.Radius + 2.0, redSkip = redgatePad.Radius + 2.0;

            // Leave out interior pad points so the road never doubles back inside either town.
            int firstOut = 0;
            while (firstOut < smoothed.Length && Dist(smoothed[firstOut].X, smoothed[firstOut].Z, northbank.X, northbank.Z) <= northSkip)
                firstOut++;
            int lastOut = smoothed.Length - 1;
            while (lastOut >= firstOut && Dist(smoothed[lastOut].X, smoothed[lastOut].Z, redgate.X, redgate.Z) <= redSkip)
                lastOut--;

            AppendDistinct(plan, northbank.X, northbank.Z);
            if (firstOut <= lastOut)
            {
                // Straight exit across Northbank's pad edge toward the first outside road point.
                (double nx, double nz) = PadEdgePoint(northbank.X, northbank.Z, smoothed[firstOut].X, smoothed[firstOut].Z, northbankPad.Radius);
                AppendDistinct(plan, nx, nz);
                for (int i = firstOut; i <= lastOut; i++)
                    AppendDistinct(plan, smoothed[i].X, smoothed[i].Z);
                // Straight approach across Redgate's pad edge from the last outside road point.
                (double rx, double rz) = PadEdgePoint(redgate.X, redgate.Z, smoothed[lastOut].X, smoothed[lastOut].Z, redgatePad.Radius);
                AppendDistinct(plan, rx, rz);
            }
            AppendDistinct(plan, redgate.X, redgate.Z);
        }
        else
        {
            // Defensive fallback if an extreme seed ever fails to route on default slope limits.
            double dx = redgate.X - northbank.X, dz = redgate.Z - northbank.Z;
            int steps = Math.Max(4, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / 32.0));
            for (int i = 0; i <= steps; i++)
                plan.Add((northbank.X + dx * i / steps, northbank.Z + dz * i / steps));
        }

        // 2. Assign smooth, voxel-snapped deck heights and detect river bridge spans along the single polyline.
        int n = plan.Count;
        double[] rawY = new double[n];
        double[] minY = new double[n];
        double[] riverSurface = new double[n];
        bool[] inRiver = new bool[n];
        bool[] pinnedPad = new bool[n];
        for (int i = 0; i < n; i++)
        {
            double px = plan[i].X, pz = plan[i].Z;
            Ground g = map.At(px, pz);
            if (i == 0)
            {
                rawY[i] = northbank.Elevation;
                minY[i] = northbank.Elevation;
                pinnedPad[i] = true;
            }
            else if (i == n - 1)
            {
                rawY[i] = redgate.Elevation;
                minY[i] = redgate.Elevation;
                pinnedPad[i] = true;
            }
            else if (g.InRiver && g.RiverSurface > g.Elevation)
            {
                inRiver[i] = true;
                riverSurface[i] = g.RiverSurface;
                double deck = Math.Max(g.RiverSurface + BridgeClearanceMetres, g.Elevation + 0.5);
                rawY[i] = deck;
                minY[i] = deck;
            }
            else
            {
                double h = Math.Max(sea + 0.5, g.Elevation);
                foreach (ChaosSitePad pad in pads)
                {
                    double w = pad.WeightAt(px, pz);
                    if (w <= 0) continue;
                    h += (pad.Elevation - h) * w;
                    if (w >= 0.999) pinnedPad[i] = true;
                }
                rawY[i] = h;
                minY[i] = sea + 0.5;
            }
        }

        // Detect every segment that crosses flowing river water (sampling every ~2 m so narrow streams are never missed)
        // and lock its deck clearance BEFORE ramping.
        bool[] segIsBridge = new bool[n - 1];
        double[] segRiverY = new double[n - 1];
        double[] segHoriz = new double[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            double dx = plan[i + 1].X - plan[i].X, dz = plan[i + 1].Z - plan[i].Z;
            segHoriz[i] = Math.Sqrt(dx * dx + dz * dz);
            double waterY = Math.Max(
                inRiver[i] ? riverSurface[i] : double.NegativeInfinity,
                inRiver[i + 1] ? riverSurface[i + 1] : double.NegativeInfinity);
            bool crossesRiver = inRiver[i] || inRiver[i + 1];
            int samples = Math.Max(2, (int)Math.Ceiling(segHoriz[i] / 2.0));
            for (int s = 1; s < samples; s++)
            {
                double t = (double)s / samples;
                double sx = plan[i].X + dx * t, sz = plan[i].Z + dz * t;
                if (IsInsideAnyPad(pads, sx, sz)) continue;
                Ground sg = map.At(sx, sz);
                if (sg.InRiver && sg.RiverSurface > sg.Elevation)
                {
                    crossesRiver = true;
                    waterY = Math.Max(waterY, sg.RiverSurface);
                }
            }
            if (!crossesRiver) continue;

            double deckMin = waterY + BridgeClearanceMetres;
            if (i > 0)
            {
                rawY[i] = Math.Max(rawY[i], deckMin);
                minY[i] = Math.Max(minY[i], deckMin);
            }
            if (i + 1 < n - 1)
            {
                rawY[i + 1] = Math.Max(rawY[i + 1], deckMin);
                minY[i + 1] = Math.Max(minY[i + 1], deckMin);
            }
            segIsBridge[i] = true;
            segRiverY[i] = waterY;
        }

        // Ramp bridge approaches and gentle vertical smoothing so no step becomes a cliff while decks stay >= river + 1 m.
        const double maxRampGrade = 0.09;
        double[] smoothedY = [.. rawY];
        for (int pass = 0; pass < 4; pass++)
        {
            // Lift approaches smoothly toward raised bridge decks from both banks (capped at 9% grade).
            for (int i = 1; i < n - 1; i++)
                if (!pinnedPad[i])
                    smoothedY[i] = Math.Max(smoothedY[i], smoothedY[i - 1] - segHoriz[i - 1] * maxRampGrade);
            for (int i = n - 2; i >= 1; i--)
                if (!pinnedPad[i])
                    smoothedY[i] = Math.Max(smoothedY[i], smoothedY[i + 1] - segHoriz[i] * maxRampGrade);

            // Smooth dry interior vertices while preserving minimum bridge deck clearances and flat settlement pads.
            double[] next = [.. smoothedY];
            for (int i = 1; i < n - 1; i++)
            {
                if (pinnedPad[i]) continue;
                double avg = 0.25 * smoothedY[i - 1] + 0.50 * smoothedY[i] + 0.25 * smoothedY[i + 1];
                next[i] = Math.Max(minY[i], avg);
            }
            smoothedY = next;
        }
        // Final bidirectional ramp clamp so every segment meets maxRampGrade even next to steep banks.
        for (int i = 1; i < n - 1; i++)
            if (!pinnedPad[i])
                smoothedY[i] = Math.Max(minY[i], Math.Max(smoothedY[i], smoothedY[i - 1] - segHoriz[i - 1] * maxRampGrade));
        for (int i = n - 2; i >= 1; i--)
            if (!pinnedPad[i])
                smoothedY[i] = Math.Max(minY[i], Math.Max(smoothedY[i], smoothedY[i + 1] - segHoriz[i] * maxRampGrade));

        Vector3[] points = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            double y = i == 0 ? northbank.Elevation
                : i == n - 1 ? redgate.Elevation
                : ChaosVoxelPitch.Snap(smoothedY[i], ChaosVoxelPitch.Medium);
            points[i] = new Vector3((float)plan[i].X, (float)y, (float)plan[i].Z);
        }

        // 3. Emit ChaosRoadSegments and coalesce river bridge spans from the exact same polyline points.
        ChaosRoadSegment[] segments = new ChaosRoadSegment[n - 1];
        List<ChaosBridgeCrossing> bridgeList = [];
        double totalLength = 0;
        double maxGrade = 0;
        int bridgeStart = -1;
        double bridgeStartDist = 0;
        double bridgeRiverMax = double.NegativeInfinity;
        double bridgeDeckMax = double.NegativeInfinity;
        int currentBridgeId = 0;

        for (int i = 0; i < n - 1; i++)
        {
            Vector3 a = points[i], b = points[i + 1];
            double horiz = Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Z - a.Z) * (b.Z - a.Z));
            double grade = horiz > 1e-3 ? Math.Abs(b.Y - a.Y) / horiz : 0;
            if (grade > maxGrade) maxGrade = grade;

            bool isBridge = segIsBridge[i];
            if (isBridge && bridgeStart < 0)
            {
                currentBridgeId = bridgeList.Count + 1;
                bridgeStart = i;
                bridgeStartDist = totalLength;
                bridgeRiverMax = segRiverY[i];
                bridgeDeckMax = Math.Max(a.Y, b.Y);
            }
            else if (isBridge)
            {
                bridgeRiverMax = Math.Max(bridgeRiverMax, segRiverY[i]);
                bridgeDeckMax = Math.Max(bridgeDeckMax, Math.Max(a.Y, b.Y));
            }
            else if (bridgeStart >= 0)
            {
                CloseBridge(i);
            }

            segments[i] = new ChaosRoadSegment(
                a.X, a.Z, a.Y,
                b.X, b.Z, b.Y,
                HalfWidth: isBridge ? 2.6 : 2.5,
                BlendWidth: isBridge ? 1.5 : 4.0,
                Surface: isBridge ? ChaosTerrainMaterial.RoadCobble : ChaosTerrainMaterial.RoadDirt,
                IsBridge: isBridge,
                BridgeIndex: isBridge ? currentBridgeId : 0);

            totalLength += horiz;
        }
        if (bridgeStart >= 0) CloseBridge(n - 1);

        return (points, segments, [.. bridgeList], totalLength, maxGrade);

        void CloseBridge(int endVertex)
        {
            Vector3 first = points[bridgeStart], last = points[endVertex];
            double span = totalLength - bridgeStartDist;
            bridgeList.Add(new ChaosBridgeCrossing(
                Index: currentBridgeId,
                X: 0.5 * (first.X + last.X),
                Z: 0.5 * (first.Z + last.Z),
                DeckY: bridgeDeckMax,
                RiverSurfaceY: bridgeRiverMax,
                WidthMetres: span,
                DistanceAlongRoad: bridgeStartDist + span * 0.5));
            bridgeStart = -1;
        }

        static double Dist(double ax, double az, double bx, double bz) =>
            Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        static (double X, double Z) PadEdgePoint(double cx, double cz, double tx, double tz, double radius)
        {
            double dx = tx - cx, dz = tz - cz, len = Math.Sqrt(dx * dx + dz * dz);
            return len < 1e-6 ? (cx, cz) : (cx + dx / len * radius, cz + dz / len * radius);
        }

        static bool IsInsideAnyPad(ChaosSitePad[] sitePads, double x, double z)
        {
            foreach (ChaosSitePad p in sitePads)
                if (p.WeightAt(x, z) >= 0.999) return true;
            return false;
        }

        static void AppendDistinct(List<(double X, double Z)> list, double x, double z)
        {
            if (list.Count > 0)
            {
                (double px, double pz) = list[^1];
                if ((x - px) * (x - px) + (z - pz) * (z - pz) < 4.0) return;
            }
            list.Add((x, z));
        }
    }

    private static Dictionary<(int X, int Z), int[]> IndexRoadSegments(ChaosRoadSegment[] segments)
    {
        Dictionary<(int X, int Z), List<int>> cells = [];
        for (int i = 0; i < segments.Length; i++)
        {
            ChaosRoadSegment seg = segments[i];
            double reach = seg.HalfWidth + seg.BlendWidth;
            int minCx = RoadCell(Math.Min(seg.X0, seg.X1) - reach);
            int maxCx = RoadCell(Math.Max(seg.X0, seg.X1) + reach);
            int minCz = RoadCell(Math.Min(seg.Z0, seg.Z1) - reach);
            int maxCz = RoadCell(Math.Max(seg.Z0, seg.Z1) + reach);
            for (int cz = minCz; cz <= maxCz; cz++)
            for (int cx = minCx; cx <= maxCx; cx++)
                (cells.TryGetValue((cx, cz), out List<int>? list) ? list : cells[(cx, cz)] = []).Add(i);
        }
        Dictionary<(int X, int Z), int[]> result = new(cells.Count);
        foreach (((int X, int Z) key, List<int> list) in cells)
            result[key] = [.. list];
        return result;
    }

    private List<ChaosRoadSegment>? CollectRoadSegments(double minX, double maxX, double minZ, double maxZ)
    {
        if (roads.Length == 0) return null;
        int minCx = RoadCell(minX), maxCx = RoadCell(maxX);
        int minCz = RoadCell(minZ), maxCz = RoadCell(maxZ);
        HashSet<int>? seen = null;
        List<ChaosRoadSegment>? active = null;
        for (int cz = minCz; cz <= maxCz; cz++)
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            if (!roadGrid.TryGetValue((cx, cz), out int[]? indices)) continue;
            foreach (int i in indices)
            {
                if (!(seen ??= []).Add(i)) continue;
                ChaosRoadSegment seg = roads[i];
                double reach = seg.HalfWidth + seg.BlendWidth;
                if (Math.Max(seg.X0, seg.X1) + reach < minX || Math.Min(seg.X0, seg.X1) - reach > maxX
                    || Math.Max(seg.Z0, seg.Z1) + reach < minZ || Math.Min(seg.Z0, seg.Z1) - reach > maxZ)
                    continue;
                (active ??= []).Add(seg);
            }
        }
        return active;
    }

    private bool SampleBestRoad(int[] indices, double x, double z, out double bestWeight, out double bestElevation, out ChaosRoadSegment? bestSegment)
    {
        bestWeight = 0;
        bestElevation = 0;
        bestSegment = null;
        foreach (int idx in indices)
        {
            ChaosRoadSegment seg = roads[idx];
            (double w, double y) = seg.Sample(x, z);
            if (w <= 0) continue;
            if (w > bestWeight || (w == bestWeight && seg.IsBridge && bestSegment is { IsBridge: false }))
            {
                bestWeight = w;
                bestElevation = y;
                bestSegment = seg;
            }
        }
        return bestSegment is not null;
    }

    private static bool SampleBestRoad(List<ChaosRoadSegment> segments, double x, double z, out double bestWeight, out double bestElevation, out ChaosRoadSegment? bestSegment)
    {
        bestWeight = 0;
        bestElevation = 0;
        bestSegment = null;
        foreach (ChaosRoadSegment seg in segments)
        {
            (double w, double y) = seg.Sample(x, z);
            if (w <= 0) continue;
            if (w > bestWeight || (w == bestWeight && seg.IsBridge && bestSegment is { IsBridge: false }))
            {
                bestWeight = w;
                bestElevation = y;
                bestSegment = seg;
            }
        }
        return bestSegment is not null;
    }

    private static int RoadCell(double metres) => (int)Math.Floor(metres / RoadGridCell);
}
