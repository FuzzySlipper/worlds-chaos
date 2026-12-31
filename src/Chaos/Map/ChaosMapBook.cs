using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Chaos.World;
using RustyWorlds.Land;
using RustyWorlds.Maps;
using RustyWorlds.Playing;

namespace Chaos.Map;

/// <summary>A mover explicitly known/visible to the player from <see cref="RustyWorlds.Roads.SightingRecord"/> (never unseen simulation state).</summary>
internal readonly record struct ReliefMapMover(
    string Id,
    string Name,
    string Kind,
    double WorldX,
    double WorldZ,
    float YawRadians,
    string Summary,
    double ObservedAtClock = 0,
    string KnowledgeAge = "In sight now",
    bool InSightNow = true,
    string SightingKind = "live",
    string Source = "Seen yourself",
    string ObservedAt = "",
    string LearnedAt = "",
    float UncertaintyMetres = 0f,
    bool Escorting = false);

/// <summary>Explicitly recorded lost trail when the player saw a reported or last-seen spot empty with no surviving tracks.</summary>
internal readonly record struct ReliefMapLostTrail(
    string Id,
    string Name,
    string Place,
    string CheckedAt,
    string Summary,
    double WorldX,
    double WorldZ);

/// <summary>A player-visible weather note (local weather at the player's feet or explicitly reported weather).</summary>
internal readonly record struct ReliefMapWeatherNote(
    string Id,
    string Kind,
    string Summary,
    double WorldX,
    double WorldZ);

/// <summary>A dated report from the player's own knowledge ledger (never reveals live unlearned state).</summary>
internal readonly record struct ReliefMapReport(
    string Source,
    string ObservedAt,
    string LearnedAt,
    string Summary,
    double? WorldX = null,
    double? WorldZ = null,
    double ObservedAtClock = 0,
    string KnowledgeAge = "",
    string? RelatedPlaceId = null);

/// <summary>Hover readout produced when pointing at a place, road, or known party without clicking.</summary>
internal sealed record ReliefMapHover(
    string Name,
    string Kind,
    string DistanceText,
    string TravelTimeText,
    string KnowledgeAge,
    bool CanReach,
    float ScreenX,
    float ScreenY,
    double WorldX,
    double WorldZ,
    string? PlaceId = null);

/// <summary>
/// Read-only snapshot of player-visible information overlaid on the relief map.
/// Leaves room for known movers, weather, and dated reports without ever exposing unseen enemies or bridge damage.
/// </summary>
internal sealed record ReliefMapIntel(
    string LocalWeather,
    IReadOnlyList<ReliefMapMover> KnownMovers,
    IReadOnlyList<ReliefMapWeatherNote> WeatherNotes,
    IReadOnlyList<ReliefMapReport> DatedReports,
    ReliefMapLostTrail? LostTrail = null);

/// <summary>One charted river crossing (bridge) derived strictly from static <see cref="ChaosLand"/> geography.</summary>
internal sealed record ChartedBridge(
    string Id,
    string Name,
    string RoadName,
    int BridgeIndex,
    double WorldX,
    double WorldZ,
    double DeckY,
    double SpanMetres,
    float DirectionYawRadians,
    bool IsPrimaryGrainCrossing);

/// <summary>Static charted road bend along the grain road (for classification and reproducible picks).</summary>
internal readonly record struct ChartedBend(
    double WorldX,
    double WorldZ,
    double Elevation,
    double AlongMetres,
    double TurnDegrees);

/// <summary>Describes what lies at any surveyed point on the relief map from static geography alone.</summary>
internal sealed record SurveyedPlace(
    string? PlaceId,
    string Name,
    string Kind,
    string Detail,
    double WorldX,
    double WorldY,
    double WorldZ,
    double ElevationMetres,
    double DistanceFromPlayerMetres,
    string DistanceText,
    string WindFromPlayer,
    string RelativeWayFromPlayer);

/// <summary>
/// Chaos implementation of <see cref="IMapRules"/> backed by <see cref="ChaosLand"/>,
/// <see cref="ChaosValleyLayout"/>, Winter Porte, and valley districts.
/// Reads strictly static charted geography and the player's own valley position — never live voxel edits,
/// unseen bridge destruction, or unseen convoys/enemies.
/// </summary>
internal sealed class ChaosMapBook : IMapRules
{
    internal const string ValleyMapId = "valley";
    internal const string ValleyMapTitle = "The Valley";

    internal const string KindStronghold = "stronghold";
    internal const string KindTown = "town";
    internal const string KindPort = "port";
    internal const string KindDistrict = "district";
    internal const string KindOutpost = "outpost";
    internal const string KindBridge = "bridge";
    internal const string KindRoadBend = "road-bend";
    internal const string KindRoad = "road";
    internal const string KindField = "field";
    internal const string KindWater = "water";

    private readonly ChaosLand land;
    private readonly ChaosValleyLayout layout;
    private readonly Func<MapPlace> readHere;
    private readonly MapSheet[] sheets;
    private readonly MapPoint[] chartedPoints;
    private readonly ChartedBridge[] chartedBridges;
    private readonly ChartedBend[] grainBends;
    private readonly (string Name, Vector3[] Points)[] roadLines;

    internal ChaosMapBook(ChaosLand land, ChaosValleyLayout layout, Func<MapPlace> readHere, MapBookState? saved = null)
    {
        this.land = land;
        this.layout = layout;
        this.readHere = readHere;

        float half = (float)(ChaosLandRecipe.Size * 0.5);
        sheets = [new MapSheet(ValleyMapId, ValleyMapTitle, new Vector2(-half, -half), new Vector2(half, half))];
        chartedBridges = BuildChartedBridges(land);
        chartedPoints = BuildChartedPoints(land, chartedBridges);
        grainBends = FindGrainRoadBends(land);
        roadLines = BuildRoadLines(land);
        Book = new MapBook(this, saved);
    }

    internal MapBook Book { get; }
    internal ChaosLand Land => land;
    internal ChaosValleyLayout Layout => layout;
    internal IReadOnlyList<ChartedBridge> Bridges => chartedBridges;
    internal IReadOnlyList<MapPoint> ChartedPoints => chartedPoints;
    internal IReadOnlyList<ChartedBend> GrainBends => grainBends;

    /// <summary>Formats an age in world seconds into human-readable knowledge age text.</summary>
    internal static string FormatAge(double ageSeconds)
    {
        if (!double.IsFinite(ageSeconds) || ageSeconds < 30.0) return "just now";
        long totalMins = (long)Math.Round(ageSeconds / 60.0);
        if (totalMins < 60) return FormattableString.Invariant($"{totalMins} min");
        long hours = totalMins / 60;
        long mins = totalMins % 60;
        if (hours < 24)
            return mins > 0
                ? FormattableString.Invariant($"{hours} h {mins} m")
                : FormattableString.Invariant($"{hours} h");
        long days = hours / 24;
        long remHours = hours % 24;
        return remHours > 0
            ? FormattableString.Invariant($"{days} d {remHours} h")
            : FormattableString.Invariant($"{days} d");
    }

    /// <summary>The primary grain crossing bridge on the Northbank–Redgate road, if this seed has one.</summary>
    internal ChartedBridge? PrimaryGrainCrossing =>
        chartedBridges.FirstOrDefault(b => b.IsPrimaryGrainCrossing && b.BridgeIndex == 2)
        ?? chartedBridges.FirstOrDefault(b => b.IsPrimaryGrainCrossing)
        ?? chartedBridges.FirstOrDefault();

    /// <summary>Most prominent bend on the grain road away from settlements and bridges.</summary>
    internal ChartedBend? PrimaryGrainBend => grainBends.Length > 0 ? grainBends[0] : null;

    // IMapRules
    public MapPlace Here => readHere();
    public IReadOnlyList<MapSheet> Maps => sheets;
    public string WhyNone => "You have no survey map of this place.";
    public IReadOnlyList<string> Words => ["Waypoint", "Crossing", "Ridge", "Camp", "Watch"];

    public void PointTo(string map, List<MapPoint> into)
    {
        if (!string.Equals(map, ValleyMapId, StringComparison.Ordinal)) return;
        for (int i = 0; i < chartedPoints.Length; i++)
            into.Add(chartedPoints[i]);
    }

    /// <summary>Resolves a named destination/landmark (e.g. redgate, northbank, porte, bridge-2, grain-crossing, bend, field, district or outpost id).</summary>
    internal bool TryResolveNamedPoint(string query, out string id, out string name, out string kind, out double worldX, out double worldZ)
    {
        id = "";
        name = "";
        kind = "";
        worldX = 0;
        worldZ = 0;
        if (string.IsNullOrWhiteSpace(query)) return false;

        string key = query.Trim().ToLowerInvariant();
        if (key is "grain-crossing" or "crossing" or "grain-bridge" or "grain crossing")
        {
            if (PrimaryGrainCrossing is { } crossing)
            {
                id = crossing.Id;
                name = crossing.Name;
                kind = KindBridge;
                worldX = crossing.WorldX;
                worldZ = crossing.WorldZ;
                return true;
            }
            return false;
        }
        if (key is "bend" or "grain-bend" or "road-bend" or "grain bend")
        {
            if (PrimaryGrainBend is { } bend)
            {
                id = "grain-bend";
                name = "Grain road bend";
                kind = KindRoadBend;
                worldX = bend.WorldX;
                worldZ = bend.WorldZ;
                return true;
            }
            return false;
        }
        if (key is "field" or "open-field" or "open field")
        {
            (double fx, double fz, string desc) = FindRepresentativeOpenField();
            id = "open-field";
            name = desc;
            kind = KindField;
            worldX = fx;
            worldZ = fz;
            return true;
        }
        if (key is "winter-porte" or "winter porte" or "winter_porte")
            key = ChaosPorteSite.SiteId;

        List<MapPoint> all = [];
        Book.All(ValleyMapId, all);
        foreach (MapPoint pt in all)
        {
            if (pt.Id.Equals(key, StringComparison.OrdinalIgnoreCase)
                || pt.Name.Equals(query.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                id = pt.Id;
                name = pt.Name;
                kind = pt.Kind;
                worldX = pt.At.X;
                worldZ = pt.At.Z;
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds a deterministic dry open field near the valley centre, clear of roads, bridges, water, and settlement pads.</summary>
    internal (double WorldX, double WorldZ, string Label) FindRepresentativeOpenField()
    {
        // Search outward from the midpoint between Redgate and Northbank for clean dry grassland/meadow/open ground.
        double midX = 0.5 * (land.Redgate.X + land.Northbank.X);
        double midZ = 0.5 * (land.Redgate.Z + land.Northbank.Z);
        double bestX = midX, bestZ = midZ;
        double bestScore = double.NegativeInfinity;
        string bestLabel = "Open field";

        for (double radius = 120; radius <= 1200; radius += 80)
        {
            for (int step = 0; step < 16; step++)
            {
                double ang = step * (Math.PI * 2.0 / 16.0);
                double wx = Math.Clamp(midX + Math.Cos(ang) * radius, -3600, 3600);
                double wz = Math.Clamp(midZ + Math.Sin(ang) * radius, -3600, 3600);
                WalkedSpot spot = land.Ground.At(wx, wz, slope: true);
                if (spot.Water != WaterKind.None || spot.Place is not null || spot.Road is not null) continue;
                if (spot.Height < land.SeaLevel + 3.0 || spot.Slope > 0.25) continue;
                if (NearestSiteDistance(wx, wz) < 120.0) continue;
                if (NearestRoadDistance(wx, wz, out _, out _) < 55.0) continue;

                Biome biome = Biomes.Of(spot.Land.Temperature, spot.Land.Moisture, spot.Land.Rock, new());
                double pref = biome is Biome.Grassland or Biome.ColdSteppe or Biome.Shrubland ? 20.0
                    : biome is Biome.TemperateForest or Biome.BorealForest ? 8.0 : 0.0;
                double score = pref - spot.Slope * 30.0 - radius * 0.005;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestX = Math.Round(wx);
                    bestZ = Math.Round(wz);
                    bestLabel = OpenFieldLabel(biome);
                }
            }
            if (bestScore > 10.0) break;
        }
        return (bestX, bestZ, bestLabel);
    }

    /// <summary>
    /// Classifies any world coordinate (wx, wz) from static charted geography alone, computing distance and bearing
    /// from the player via <see cref="Distance.Say"/> and <see cref="Bearing.Of"/>.
    /// Never reads live voxel edits, bridge destruction, or unseen movers.
    /// </summary>
    internal SurveyedPlace Survey(double worldX, double worldZ, double surfaceElevationMetres, string? explicitPlaceId = null, MapPlace? hereOverride = null)
    {
        MapPlace here = hereOverride ?? Here;
        Vector3 targetWorld = new((float)worldX, (float)surfaceElevationMetres, (float)worldZ);
        Bearing bearing = Bearing.Of(targetWorld - here.Feet, here.Yaw);
        string distText = bearing.Far < 1.0 ? "where you stand" : Distance.Say(bearing.Far);

        if (!string.IsNullOrWhiteSpace(explicitPlaceId))
        {
            List<MapPoint> all = [];
            Book.All(ValleyMapId, all);
            foreach (MapPoint pt in all)
            {
                if (!pt.Id.Equals(explicitPlaceId, StringComparison.OrdinalIgnoreCase)) continue;
                return new SurveyedPlace(
                    pt.Id,
                    pt.Name,
                    pt.Kind,
                    DescribeChartedFeature(pt),
                    worldX,
                    surfaceElevationMetres,
                    worldZ,
                    surfaceElevationMetres,
                    bearing.Far,
                    distText,
                    bearing.Wind,
                    bearing.Way);
            }
        }

        // 1. Check charted bridges first (tight hit radius around deck).
        ChartedBridge? nearestBridge = null;
        double bestBridgeDist = double.PositiveInfinity;
        for (int i = 0; i < chartedBridges.Length; i++)
        {
            ChartedBridge b = chartedBridges[i];
            double d = double.Hypot(worldX - b.WorldX, worldZ - b.WorldZ);
            double hitRadius = Math.Max(22.0, b.SpanMetres * 0.65);
            if (d <= hitRadius && d < bestBridgeDist)
            {
                bestBridgeDist = d;
                nearestBridge = b;
            }
        }
        if (nearestBridge is { } bridge)
        {
            return new SurveyedPlace(
                bridge.Id,
                bridge.Name,
                KindBridge,
                FormattableString.Invariant($"Charted river crossing on {bridge.RoadName} ({bridge.SpanMetres:0} m span)"),
                worldX,
                surfaceElevationMetres,
                worldZ,
                surfaceElevationMetres,
                bearing.Far,
                distText,
                bearing.Wind,
                bearing.Way);
        }

        // 2. Check settlements, ports, districts, outposts, and player marks.
        List<MapPoint> points = [];
        Book.All(ValleyMapId, points);
        MapPoint? bestPoint = null;
        double bestPointDist = double.PositiveInfinity;
        foreach (MapPoint pt in points)
        {
            if (pt.Kind == KindBridge) continue;
            double d = double.Hypot(worldX - pt.At.X, worldZ - pt.At.Z);
            double radius = pt.Kind switch
            {
                KindStronghold => 56.0,
                KindPort or KindDistrict => 64.0,
                KindTown => 46.0,
                KindOutpost => 34.0,
                _ => 24.0,
            };
            if (d <= radius && d < bestPointDist)
            {
                bestPointDist = d;
                bestPoint = pt;
            }
        }
        if (bestPoint is MapPoint hit)
        {
            return new SurveyedPlace(
                hit.Id,
                hit.Name,
                hit.Kind,
                DescribeChartedFeature(hit),
                worldX,
                surfaceElevationMetres,
                worldZ,
                surfaceElevationMetres,
                bearing.Far,
                distText,
                bearing.Wind,
                bearing.Way);
        }

        // 3. Check proximity to charted grain road bends and road corridors.
        for (int i = 0; i < grainBends.Length; i++)
        {
            ChartedBend bend = grainBends[i];
            if (double.Hypot(worldX - bend.WorldX, worldZ - bend.WorldZ) <= 28.0)
            {
                return new SurveyedPlace(
                    null,
                    "Grain road bend",
                    KindRoadBend,
                    FormattableString.Invariant($"Northbank–Redgate grain road, {bend.AlongMetres:0} m from Northbank"),
                    worldX,
                    surfaceElevationMetres,
                    worldZ,
                    surfaceElevationMetres,
                    bearing.Far,
                    distText,
                    bearing.Wind,
                    bearing.Way);
            }
        }

        double roadDist = NearestRoadDistance(worldX, worldZ, out string roadLabel, out double alongRoad);
        if (roadDist <= 22.0)
        {
            return new SurveyedPlace(
                null,
                roadLabel,
                KindRoad,
                FormattableString.Invariant($"Charted road corridor ({alongRoad:0} m along line)"),
                worldX,
                surfaceElevationMetres,
                worldZ,
                surfaceElevationMetres,
                bearing.Far,
                distText,
                bearing.Wind,
                bearing.Way);
        }

        // 4. Static terrain / water description from WalkedGround + LandMap alone (no voxelEdits!).
        WalkedSpot spot = land.Ground.At(worldX, worldZ, slope: true);
        if (spot.Water != WaterKind.None)
        {
            string waterName = spot.Water switch
            {
                WaterKind.River => "River channel",
                WaterKind.Lake => "Inland lake",
                _ => "Coastal sea",
            };
            return new SurveyedPlace(
                null,
                waterName,
                KindWater,
                FormattableString.Invariant($"Charted water surface at {spot.WaterSurface:0.0} m"),
                worldX,
                surfaceElevationMetres,
                worldZ,
                surfaceElevationMetres,
                bearing.Far,
                distText,
                bearing.Wind,
                bearing.Way);
        }

        Biome biome = Biomes.Of(spot.Land.Temperature, spot.Land.Moisture, spot.Land.Rock, new());
        string fieldName = spot.Land.Rock >= 0.55 || spot.Slope >= 0.65
            ? "Rocky hillside"
            : spot.Height <= land.SeaLevel + ChaosLand.SandBand
                ? "Coastal shore"
                : OpenFieldLabel(biome);

        return new SurveyedPlace(
            null,
            fieldName,
            KindField,
            FormattableString.Invariant($"Open country · {biome} · elev {surfaceElevationMetres:0.0} m"),
            worldX,
            surfaceElevationMetres,
            worldZ,
            surfaceElevationMetres,
            bearing.Far,
            distText,
            bearing.Wind,
            bearing.Way);
    }

    private string DescribeChartedFeature(in MapPoint pt) => pt.Kind switch
    {
        KindStronghold => "Walled Crown garrison town on the south end of the grain road",
        KindTown => "Guild river town and grain depot at the north end of the grain road",
        KindPort => "Terraced coastal harbour and ferry pier",
        KindDistrict => "Charted valley district",
        KindOutpost => "Charted valley outpost",
        KindBridge => "Charted river crossing",
        MapBook.MarkKind => "Your own survey mark",
        _ => "Charted landmark",
    };

    private double NearestSiteDistance(double wx, double wz)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < land.Sites.Count; i++)
        {
            double d = double.Hypot(wx - land.Sites[i].X, wz - land.Sites[i].Z);
            if (d < best) best = d;
        }
        return best;
    }

    private double NearestRoadDistance(double wx, double wz, out string roadName, out double alongBest)
    {
        double bestDist = double.PositiveInfinity;
        roadName = "Valley road";
        alongBest = 0;
        for (int r = 0; r < roadLines.Length; r++)
        {
            (string name, Vector3[] pts) = roadLines[r];
            double along = 0;
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                double dx = b.X - a.X, dz = b.Z - a.Z;
                double lenSq = dx * dx + dz * dz;
                double len = Math.Sqrt(lenSq);
                double t = lenSq > 1e-6 ? Math.Clamp(((wx - a.X) * dx + (wz - a.Z) * dz) / lenSq, 0.0, 1.0) : 0.0;
                double px = a.X + dx * t, pz = a.Z + dz * t;
                double d = double.Hypot(wx - px, wz - pz);
                if (d < bestDist)
                {
                    bestDist = d;
                    roadName = name;
                    alongBest = along + len * t;
                }
                along += len;
            }
        }
        return bestDist;
    }

    private static string OpenFieldLabel(Biome biome) => biome switch
    {
        Biome.Grassland => "Open grassland",
        Biome.ColdSteppe or Biome.Shrubland => "Open upland field",
        Biome.TemperateForest or Biome.Rainforest => "Woodland clearing",
        Biome.BorealForest => "Northern woods",
        Biome.Tundra or Biome.IceField => "Highland heath",
        Biome.Desert => "Dry open country",
        _ => "Open field",
    };

    private static MapPoint[] BuildChartedPoints(ChaosLand land, ChartedBridge[] bridges)
    {
        List<MapPoint> list = [];
        HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);

        foreach (ChaosSite site in land.Sites)
        {
            if (!ids.Add(site.Id)) continue;
            string kind = site.Id == ChaosPorteSite.SiteId ? KindPort
                : site.Kind == ChaosSiteKind.Stronghold ? KindStronghold
                : site.Id == "northbank" ? KindTown
                : site.Kind == ChaosSiteKind.Outpost ? KindOutpost
                : KindDistrict;
            // Place Winter Porte & districts at their visual centre so pins/labels sit cleanly over the town blocks.
            double x = site.X, y = site.Elevation, z = site.Z;
            if (site.Id == ChaosPorteSite.SiteId)
            {
                x = land.WinterPorte.AnchorX;
                z = 0.5 * (land.WinterPorte.NorthEdgeZ + land.WinterPorte.SouthEdgeZ);
                y = land.WinterPorte.RowFloors[1];
            }
            else if (kind == KindDistrict)
            {
                ChaosTownSite? dist = land.TownSites.FirstOrDefault(t => t.Set == site.Id);
                if (dist is not null)
                {
                    x = dist.Origin.X + dist.Width * 0.5;
                    z = dist.Origin.Z + dist.Depth * 0.5;
                    y = dist.RowFloors[dist.Rows / 2];
                }
            }
            bool first = kind is KindStronghold or KindTown or KindPort;
            list.Add(new MapPoint(site.Id, site.Name, kind, new Vector3((float)x, (float)y, (float)z))
            {
                ShowsFrom = first ? 8000f : 3500f,
                First = first,
            });
        }

        foreach (ChartedBridge bridge in bridges)
        {
            if (!ids.Add(bridge.Id)) continue;
            list.Add(new MapPoint(bridge.Id, bridge.Name, KindBridge, new Vector3((float)bridge.WorldX, (float)bridge.DeckY, (float)bridge.WorldZ))
            {
                ShowsFrom = 2500f,
                First = false,
            });
        }

        return [.. list];
    }

    private static ChartedBridge[] BuildChartedBridges(ChaosLand land)
    {
        List<ChartedBridge> result = [];
        for (int i = 0; i < land.Bridges.Count; i++)
        {
            ChaosBridgeCrossing b = land.Bridges[i];
            float yaw = RoadDirectionAt(land.PrimaryRoadPoints, b.X, b.Z);
            result.Add(new ChartedBridge(
                Id: ChaosValleyLayout.BridgeGateName(b.Index),
                Name: string.Format(CultureInfo.InvariantCulture, "Grain crossing {0}", b.Index),
                RoadName: "the grain road",
                BridgeIndex: b.Index,
                WorldX: b.X,
                WorldZ: b.Z,
                DeckY: b.DeckY,
                SpanMetres: b.WidthMetres,
                DirectionYawRadians: yaw,
                IsPrimaryGrainCrossing: true));
        }

        for (int i = 0; i < land.WinterPorte.RoadBridges.Length; i++)
        {
            ChaosBridgeCrossing b = land.WinterPorte.RoadBridges[i];
            float yaw = RoadDirectionAt(land.WinterPorte.RoadPoints, b.X, b.Z);
            result.Add(new ChartedBridge(
                Id: ChaosValleyLayout.BridgeGateName(b.Index),
                Name: string.Format(CultureInfo.InvariantCulture, "Porte crossing {0}", i + 1),
                RoadName: "the Winter Porte road",
                BridgeIndex: b.Index,
                WorldX: b.X,
                WorldZ: b.Z,
                DeckY: b.DeckY,
                SpanMetres: b.WidthMetres,
                DirectionYawRadians: yaw,
                IsPrimaryGrainCrossing: false));
        }

        int districtBridgeOrdinal = 0;
        foreach (ChaosTownSite dist in land.TownSites)
        {
            if (dist.Approach is not { } road) continue;
            foreach (RoadCrossing c in road.Crossings)
            {
                if (c.Ford || double.IsNegativeInfinity(c.WaterSurface)) continue;
                districtBridgeOrdinal++;
                double mx = 0.5 * (c.From.X + c.To.X), mz = 0.5 * (c.From.Z + c.To.Z);
                double span = Math.Max(4.0, c.To.Along - c.From.Along);
                double deckY = Math.Max(c.From.Height, c.To.Height);
                float yaw = MathF.Atan2((float)(c.To.X - c.From.X), -(float)(c.To.Z - c.From.Z));
                land.TryGetBridgeIndex(c, out int bridgeIdx);
                result.Add(new ChartedBridge(
                    Id: bridgeIdx > 0
                        ? ChaosValleyLayout.BridgeGateName(bridgeIdx)
                        : FormattableString.Invariant($"district-bridge-{dist.Set}-{districtBridgeOrdinal}"),
                    Name: $"{dist.Name} crossing",
                    RoadName: $"the {dist.Name} road",
                    BridgeIndex: bridgeIdx,
                    WorldX: mx,
                    WorldZ: mz,
                    DeckY: deckY,
                    SpanMetres: span,
                    DirectionYawRadians: yaw,
                    IsPrimaryGrainCrossing: false));
            }
        }

        int secondaryBridgeOrdinal = 0;
        foreach (ChaosSecondaryRoad sec in land.SecondaryRoads)
        {
            foreach (RoadCrossing c in sec.Road.Crossings)
            {
                if (c.Ford || double.IsNegativeInfinity(c.WaterSurface)) continue;
                secondaryBridgeOrdinal++;
                double mx = 0.5 * (c.From.X + c.To.X), mz = 0.5 * (c.From.Z + c.To.Z);
                double span = Math.Max(4.0, c.To.Along - c.From.Along);
                double deckY = Math.Max(c.From.Height, c.To.Height);
                float yaw = MathF.Atan2((float)(c.To.X - c.From.X), -(float)(c.To.Z - c.From.Z));
                land.TryGetBridgeIndex(c, out int bridgeIdx);
                result.Add(new ChartedBridge(
                    Id: bridgeIdx > 0
                        ? ChaosValleyLayout.BridgeGateName(bridgeIdx)
                        : FormattableString.Invariant($"byway-bridge-{sec.Id}-{secondaryBridgeOrdinal}"),
                    Name: $"{sec.DisplayName} crossing",
                    RoadName: sec.DisplayName,
                    BridgeIndex: bridgeIdx,
                    WorldX: mx,
                    WorldZ: mz,
                    DeckY: deckY,
                    SpanMetres: span,
                    DirectionYawRadians: yaw,
                    IsPrimaryGrainCrossing: false));
            }
        }
        return [.. result];
    }

    private static float RoadDirectionAt(IReadOnlyList<Vector3> pts, double x, double z)
    {
        double bestSq = double.PositiveInfinity;
        float bestYaw = 0f;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Vector3 a = pts[i], b = pts[i + 1];
            double dx = b.X - a.X, dz = b.Z - a.Z;
            double lenSq = dx * dx + dz * dz;
            if (lenSq < 1e-4) continue;
            double t = Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / lenSq, 0.0, 1.0);
            double px = a.X + dx * t, pz = a.Z + dz * t;
            double dSq = (x - px) * (x - px) + (z - pz) * (z - pz);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                bestYaw = MathF.Atan2((float)dx, -(float)dz);
            }
        }
        return bestYaw;
    }

    private static ChartedBend[] FindGrainRoadBends(ChaosLand land)
    {
        IReadOnlyList<Vector3> pts = land.PrimaryRoadPoints;
        if (pts.Count < 5) return [];

        double[] along = new double[pts.Count];
        for (int i = 1; i < pts.Count; i++)
            along[i] = along[i - 1] + double.Hypot(pts[i].X - pts[i - 1].X, pts[i].Z - pts[i - 1].Z);
        double total = along[^1];

        List<ChartedBend> bends = [];
        for (int i = 2; i < pts.Count - 2; i++)
        {
            // Keep clear of settlement pads at both ends and of river bridges.
            if (along[i] < 120.0 || along[i] > total - 120.0) continue;
            bool nearBridge = false;
            for (int b = 0; b < land.Bridges.Count; b++)
            {
                if (Math.Abs(along[i] - land.Bridges[b].DistanceAlongRoad) < 48.0)
                {
                    nearBridge = true;
                    break;
                }
            }
            if (nearBridge) continue;

            // Measure direction change over ~30 m window so fine 6 m polyline noise doesn't dominate.
            Vector2 back = new(pts[i].X - pts[i - 2].X, pts[i].Z - pts[i - 2].Z);
            Vector2 fwd = new(pts[i + 2].X - pts[i].X, pts[i + 2].Z - pts[i].Z);
            float bl = back.Length(), fl = fwd.Length();
            if (bl < 1f || fl < 1f) continue;
            float dot = Math.Clamp(Vector2.Dot(back, fwd) / (bl * fl), -1f, 1f);
            double turnDeg = Math.Acos(dot) * (180.0 / Math.PI);
            if (turnDeg < 14.0) continue;

            bends.Add(new ChartedBend(pts[i].X, pts[i].Z, pts[i].Y, along[i], turnDeg));
        }

        // Greedy non-max suppression (120 m apart), sharpest bends first.
        bends.Sort((a, b) => b.TurnDegrees.CompareTo(a.TurnDegrees));
        List<ChartedBend> kept = [];
        foreach (ChartedBend cand in bends)
        {
            if (kept.All(k => Math.Abs(k.AlongMetres - cand.AlongMetres) >= 120.0))
                kept.Add(cand);
            if (kept.Count >= 6) break;
        }
        if (kept.Count == 0 && pts.Count >= 3)
        {
            int mid = pts.Count / 2;
            kept.Add(new ChartedBend(pts[mid].X, pts[mid].Z, pts[mid].Y, along[mid], 0.0));
        }
        return [.. kept];
    }

    private static (string Name, Vector3[] Points)[] BuildRoadLines(ChaosLand land)
    {
        List<(string, Vector3[])> list = [];
        if (land.PrimaryRoadPoints.Count >= 2)
            list.Add(("Grain road", [.. land.PrimaryRoadPoints]));
        if (land.WinterPorte.RoadPoints.Length >= 2)
            list.Add(("Winter Porte road", land.WinterPorte.RoadPoints));
        foreach (ChaosTownSite dist in land.TownSites)
        {
            if (dist.Approach is not { Line.Count: >= 2 } road) continue;
            Vector3[] pts = new Vector3[road.Line.Count];
            for (int i = 0; i < road.Line.Count; i++)
                pts[i] = new Vector3((float)road.Line[i].X, (float)road.Line[i].Height, (float)road.Line[i].Z);
            list.Add(($"{dist.Name} road", pts));
        }
        foreach (ChaosSecondaryRoad sec in land.SecondaryRoads)
        {
            if (sec.Road.Line.Count < 2) continue;
            Vector3[] pts = new Vector3[sec.Road.Line.Count];
            for (int i = 0; i < sec.Road.Line.Count; i++)
                pts[i] = new Vector3((float)sec.Road.Line[i].X, (float)sec.Road.Line[i].Height, (float)sec.Road.Line[i].Z);
            list.Add((sec.DisplayName, pts));
        }
        return [.. list];
    }
}
