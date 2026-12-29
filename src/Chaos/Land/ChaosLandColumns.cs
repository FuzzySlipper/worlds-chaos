using RustyWorlds.Land;

namespace Chaos.Land;

/// <summary>Standard small-cube voxel pitches in metres (matching Rusty Engine small-cubes).</summary>
internal static class ChaosVoxelPitch
{
    /// <summary>6.25 cm cubes (fine architectural/prop detail with CubeRelief).</summary>
    internal const float Fine = 0.0625f;

    /// <summary>12.5 cm cubes (standard destructible terrain and building pitch).</summary>
    internal const float Medium = 0.125f;

    /// <summary>50 cm cubes (coarse background terrain pitch).</summary>
    internal const float Coarse = 0.5f;

    /// <summary>Quantizes a continuous elevation in metres to the nearest whole voxel step.</summary>
    internal static int ToVoxelY(double metres, float pitch) => (int)Math.Round(metres / pitch, MidpointRounding.AwayFromZero);

    /// <summary>Snaps a continuous elevation in metres to the exact height of a voxel boundary.</summary>
    internal static double Snap(double metres, float pitch) => ToVoxelY(metres, pitch) * (double)pitch;
}

/// <summary>Material IDs for stratified small-cube terrain columns.</summary>
internal enum ChaosTerrainMaterial : byte
{
    Air,
    Water,
    Grass,
    Meadow,
    ForestFloor,
    Sand,
    Riverbed,
    Snow,
    Ice,
    Soil,
    Clay,
    Gravel,
    RoadDirt,
    RoadCobble,
    Shale,
    Sandstone,
    Limestone,
    Granite,
}

/// <summary>What kind of water covers a column, if any.</summary>
internal enum ChaosWaterKind : byte
{
    None,
    River,
    Lake,
    Sea,
}

/// <summary>
/// A flat, voxel-aligned plateau pad for a settlement or fort so small-cube meshing merges its
/// ground into minimal faces while blending smoothly into surrounding hills.
/// </summary>
internal sealed record ChaosSitePad(
    string Id,
    double X,
    double Z,
    double Radius,
    double BlendWidth,
    double Elevation,
    ChaosTerrainMaterial Surface = ChaosTerrainMaterial.RoadCobble,
    bool SuppressesRoad = true)
{
    /// <summary>Returns blend weight in [0, 1]: 1 across the flat plateau, smoothly falling to 0 outside Radius + BlendWidth.</summary>
    internal double WeightAt(double x, double z)
    {
        double dx = x - X, dz = z - Z;
        double dist = Math.Sqrt(dx * dx + dz * dz);
        if (dist <= Radius) return 1;
        if (dist >= Radius + BlendWidth || BlendWidth <= 0) return 0;
        return 1 - LandNoise.Ease(Radius, Radius + BlendWidth, dist);
    }
}

/// <summary>A graded road segment between two world coordinates, with a smooth blend skirt.</summary>
internal sealed record ChaosRoadSegment(
    double X0,
    double Z0,
    double Y0,
    double X1,
    double Z1,
    double Y1,
    double HalfWidth,
    double BlendWidth,
    ChaosTerrainMaterial Surface = ChaosTerrainMaterial.RoadDirt,
    bool IsBridge = false,
    int BridgeIndex = 0)
{
    /// <summary>Returns blend weight in [0, 1], interpolated road deck elevation, and horizontal distance to centerline at (x, z).</summary>
    internal (double Weight, double Elevation, double Distance) SampleWithDist(double x, double z)
    {
        double vx = X1 - X0, vz = Z1 - Z0;
        double lenSq = vx * vx + vz * vz;
        double rawT = lenSq < 1e-9 ? 0 : ((x - X0) * vx + (z - Z0) * vz) / lenSq;
        // Bridge segments never extend past their start/end onto the dry approach ramp (prevents ledges before decks).
        if (IsBridge && (rawT < 0 || rawT > 1)) return (0, rawT < 0 ? Y0 : Y1, double.PositiveInfinity);
        double t = Math.Clamp(rawT, 0, 1);
        double px = X0 + vx * t, pz = Z0 + vz * t;
        double dist = Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz));
        double y = Y0 + (Y1 - Y0) * t;
        if (dist <= HalfWidth) return (1, y, dist);
        if (dist >= HalfWidth + BlendWidth || BlendWidth <= 0) return (0, y, dist);
        return (1 - LandNoise.Ease(HalfWidth, HalfWidth + BlendWidth, dist), y, dist);
    }

    /// <summary>Returns blend weight in [0, 1] and interpolated road deck elevation at (x, z).</summary>
    internal (double Weight, double Elevation) Sample(double x, double z)
    {
        (double w, double y, _) = SampleWithDist(x, z);
        return (w, y);
    }
}

/// <summary>Voxel material slots for town buildings and river bridges (30..52, above terrain 0..17 and trees/grass 18..29).</summary>
internal static class ChaosStructureSlot
{
    internal const uint StoneMasonry = 30;
    internal const uint PlasterWall = 31;
    internal const uint TimberBeam = 32;
    internal const uint BrickWall = 33;
    internal const uint SlateRoof = 34;
    internal const uint WoodCrate = 35;
    internal const uint BridgeStone = 36;
    internal const uint StonePlinth = 37;
    internal const uint StoneQuoin = 38;
    internal const uint PlasterCream = 39;
    internal const uint PlasterWeathered = 40;
    internal const uint TimberDark = 41;
    internal const uint PlankFloor = 42;
    internal const uint DoorOak = 43;
    internal const uint ShutterSage = 44;
    internal const uint ShutterOchre = 45;
    internal const uint ShutterBurgundy = 46;
    internal const uint ClayTileRoof = 47;
    internal const uint ThatchRoof = 48;
    internal const uint WindowLead = 49;
    internal const uint WindowGlass = 50;
    internal const uint IronTrim = 51;
    internal const uint ChimneyBrick = 52;
    internal const uint CharredTimber = 55;
    internal const uint OilPool = 56;

    internal static bool TryParse(string name, out uint slot)
    {
        slot = name switch
        {
            nameof(StoneMasonry) => StoneMasonry,
            nameof(PlasterWall) => PlasterWall,
            nameof(TimberBeam) => TimberBeam,
            nameof(BrickWall) => BrickWall,
            nameof(SlateRoof) => SlateRoof,
            nameof(WoodCrate) => WoodCrate,
            nameof(BridgeStone) => BridgeStone,
            nameof(StonePlinth) => StonePlinth,
            nameof(StoneQuoin) => StoneQuoin,
            nameof(PlasterCream) => PlasterCream,
            nameof(PlasterWeathered) => PlasterWeathered,
            nameof(TimberDark) => TimberDark,
            nameof(PlankFloor) => PlankFloor,
            nameof(DoorOak) => DoorOak,
            nameof(ShutterSage) => ShutterSage,
            nameof(ShutterOchre) => ShutterOchre,
            nameof(ShutterBurgundy) => ShutterBurgundy,
            nameof(ClayTileRoof) => ClayTileRoof,
            nameof(ThatchRoof) => ThatchRoof,
            nameof(WindowLead) => WindowLead,
            nameof(WindowGlass) => WindowGlass,
            nameof(IronTrim) => IronTrim,
            nameof(ChimneyBrick) => ChimneyBrick,
            nameof(CharredTimber) => CharredTimber,
            nameof(OilPool) => OilPool,
            _ => 0,
        };
        return slot != 0;
    }
}

/// <summary>One river bridge along the primary routed road.</summary>
internal sealed record ChaosBridgeCrossing(
    int Index,
    double X,
    double Z,
    double DeckY,
    double RiverSurfaceY,
    double WidthMetres,
    double DistanceAlongRoad,
    double StartAlongRoad,
    double EndAlongRoad);

/// <summary>
/// Stratified vertical column sampled from <see cref="ChaosLand"/> at one (x, z) point.
/// Designed to feed small-cube voxel chunk realization directly without heightfield assumptions.
/// </summary>
internal readonly record struct ChaosColumn(
    double SurfaceY,
    double WaterY,
    ChaosWaterKind WaterKind,
    Biome Biome,
    RockKind RockKind,
    double Slope,
    ChaosTerrainMaterial TopMaterial,
    ChaosTerrainMaterial SubsurfaceMaterial,
    ChaosTerrainMaterial BedrockMaterial,
    double SoilDepth,
    bool IsOnSitePad,
    bool IsOnRoad,
    bool IsOnBridge = false,
    double? BridgeDeckY = null,
    double BridgeThickness = 0,
    int BridgeIndex = 0)
{
    /// <summary>What elevation someone standing at this column stands on (bridge deck if intact, otherwise ground surface).</summary>
    internal double StandY => BridgeDeckY ?? SurfaceY;

    internal bool IsUnderWater => WaterKind != ChaosWaterKind.None && WaterY > SurfaceY;
    internal bool IsDryLand => !IsUnderWater;

    /// <summary>Whether someone can stand dry here (either on dry land or on an intact bridge deck above water).</summary>
    internal bool CanStandDry => BridgeDeckY is not null || IsDryLand;

    internal int SurfaceVoxelY(float pitch) => ChaosVoxelPitch.ToVoxelY(SurfaceY, pitch);
    internal int StandVoxelY(float pitch) => ChaosVoxelPitch.ToVoxelY(StandY, pitch);
    internal int WaterVoxelY(float pitch) => ChaosVoxelPitch.ToVoxelY(WaterY, pitch);

    /// <summary>
    /// Returns the voxel material for a cell centred at elevation <paramref name="y"/>,
    /// exposing an elevated bridge deck over open air and river water, and Top -> Subsurface -> Bedrock strata underneath.
    /// </summary>
    internal ChaosTerrainMaterial MaterialAtY(double y, float pitch = ChaosVoxelPitch.Medium)
    {
        if (BridgeDeckY is double deckY)
        {
            double deckTop = ChaosVoxelPitch.Snap(deckY, pitch);
            double deckBottom = ChaosVoxelPitch.Snap(deckY - Math.Max(pitch, BridgeThickness), pitch);
            if (y <= deckTop && y > deckBottom) return ChaosTerrainMaterial.RoadCobble;
            if (y > deckTop) return ChaosTerrainMaterial.Air;
        }

        double topY = ChaosVoxelPitch.Snap(SurfaceY, pitch);
        if (y > topY)
        {
            if (IsUnderWater && y <= ChaosVoxelPitch.Snap(WaterY, pitch)) return ChaosTerrainMaterial.Water;
            return ChaosTerrainMaterial.Air;
        }
        double depth = topY - y;
        double crustThickness = Math.Max(pitch, 0.25);
        if (depth <= crustThickness) return BridgeDeckY is not null && IsUnderWater ? ChaosTerrainMaterial.Riverbed : TopMaterial;
        if (depth <= SoilDepth) return SubsurfaceMaterial;
        return BedrockMaterial;
    }
}
