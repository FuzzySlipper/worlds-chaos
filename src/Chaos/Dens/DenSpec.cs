using Chaos.Land;

namespace Chaos.Dens;

/// <summary>Data-driven definition of one wild den archetype loaded from <c>content/dens/*.json</c>.</summary>
internal sealed record DenKindSpec(
    string Id,
    string Name,
    string FactionKind,
    bool Joinable,
    string Summary,
    DenPlacementSpec Placement,
    DenGeometrySpec Geometry,
    DenClearanceSpec Clearance,
    DenMaterialSpec Materials,
    DenHouseholdSpec Household);

internal sealed record DenPlacementSpec(
    int MinCount,
    int MaxCount,
    double MinElevationAboveSea,
    double MinSlope,
    double MaxSlope,
    double PreferredSlope,
    double MinRock,
    double MinDistanceFromTowns,
    double MinDistanceFromRoads,
    double MaxDistanceFromRoads,
    double MinSpacingBetweenDens,
    double WaterClearance,
    double EdgeMargin,
    bool AllowFallbackSlope,
    double FallbackMinSlope,
    double FallbackMinElevationAboveSea);

internal sealed record DenGeometrySpec(
    float Pitch,
    double MinRoofThickness,
    double BrowHeight,
    double BrowOverhang,
    double ShellMargin,
    double ApproachLength,
    double ApproachWidth,
    DenMouthSpec Mouth,
    DenThroatSpec Throat,
    DenChamberSpec Chamber,
    DenAirVentSpec AirVents,
    DenPerchSpec[] Perches);

internal sealed record DenMouthSpec(
    double Width,
    double Height,
    double JambFlare);

internal sealed record DenThroatSpec(
    double Length,
    double Bend,
    double MinWidth,
    double MinHeight);

internal sealed record DenChamberSpec(
    double Length,
    double Width,
    double Height,
    double CisternRadius,
    double CisternDepth);

internal sealed record DenAirVentSpec(
    int Count,
    double Width,
    double Depth,
    double LateralOffset,
    double ForwardBias,
    double RimHeight);

internal sealed record DenPerchSpec(
    string Role,
    double Across,
    double Depth,
    float YawOffset);

internal sealed record DenBodyEnvelope(
    float Radius,
    float Height);

internal sealed record DenClearanceSpec(
    DenBodyEnvelope PlayerStanding,
    DenBodyEnvelope DefenderWorking,
    DenBodyEnvelope WatcherFolded,
    DenBodyEnvelope WatcherUnfolded,
    double AirCreviceMaxHumanWidth);

internal sealed record DenMaterialSpec(
    string OuterRock,
    string SeamRock,
    string HardRock,
    string InteriorRock,
    string FloorRock,
    string CisternFill);

/// <summary>Tentative faction/household parameters stored alongside den geometry so tuning stays data-driven across milestones.</summary>
internal sealed record DenHouseholdSpec(
    bool Tentative,
    string[] Watchers,
    string[] Defenders,
    double WarningDwellSeconds,
    double SignalRelayDelaySeconds,
    double AirCheckIntervalSeconds,
    double SmokeThreshold,
    bool RelocateWhenVentsBlocked);

/// <summary>Resolved Chaos voxel palette slots for one <see cref="DenMaterialSpec"/>.</summary>
internal readonly record struct ResolvedDenMaterials(
    uint OuterRock,
    uint SeamRock,
    uint HardRock,
    uint InteriorRock,
    uint FloorRock,
    uint CisternFill)
{
    internal static ResolvedDenMaterials Resolve(DenMaterialSpec spec) => new(
        SlotOf(spec.OuterRock, (uint)ChaosTerrainMaterial.Sandstone),
        SlotOf(spec.SeamRock, (uint)ChaosTerrainMaterial.Shale),
        SlotOf(spec.HardRock, (uint)ChaosTerrainMaterial.Granite),
        SlotOf(spec.InteriorRock, ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Sandstone)),
        SlotOf(spec.FloorRock, ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Shale)),
        SlotOf(spec.CisternFill, (uint)ChaosTerrainMaterial.Water));

    internal static uint SlotOf(string? name, uint fallback) => (name?.Trim().ToLowerInvariant()) switch
    {
        "air" => (uint)ChaosTerrainMaterial.Air,
        "water" => (uint)ChaosTerrainMaterial.Water,
        "sandstone" => (uint)ChaosTerrainMaterial.Sandstone,
        "shale" => (uint)ChaosTerrainMaterial.Shale,
        "limestone" => (uint)ChaosTerrainMaterial.Limestone,
        "granite" => (uint)ChaosTerrainMaterial.Granite,
        "gravel" => (uint)ChaosTerrainMaterial.Gravel,
        "road_dirt" => (uint)ChaosTerrainMaterial.RoadDirt,
        "road_cobble" => (uint)ChaosTerrainMaterial.RoadCobble,
        "dark_sandstone" => ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Sandstone),
        "dark_shale" => ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Shale),
        "dark_limestone" => ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Limestone),
        "dark_granite" => ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Granite),
        "moss" => ChaosRockSlot.Moss,
        _ => fallback,
    };
}
