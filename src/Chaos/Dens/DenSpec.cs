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

/// <summary>Data-driven territory radii, dwell times, threat memory, and stand-down rules.</summary>
internal sealed record DenTerritorySpec(
    double PassRadius = 56.0,
    double ApproachHalfWidth = 3.5,
    double ApproachFrontMetres = 16.0,
    double ApproachBehindMetres = 3.0,
    double RetreatRadius = 22.0,
    double WarningDwellSeconds = 1.6,
    double RepeatThreatDwellScale = 0.6,
    double StandDownSeconds = 8.0,
    double ThreatMemorySeconds = 1800.0);

/// <summary>Data-driven amber-lining signal relay and physical messenger timings.</summary>
internal sealed record DenSignalSpec(
    double RelayDelaySeconds = 1.38,
    double FanOpenSeconds = 0.55,
    double FanHoldSeconds = 1.84,
    double FanCloseSeconds = 0.91,
    double WarningEscalationSeconds = 3.6,
    double MessengerSpeedMetresPerSecond = 3.4,
    double InterDenMessengerSpeedMetresPerSecond = 4.2,
    double MaxRelaySightMetres = 48.0);

/// <summary>Data-driven paired air-mouth draught, smoke sensing, cistern tending, and relocation rules.</summary>
internal sealed record DenVentilationSpec(
    double DraughtFlipHours = 12.0,
    double SmokeSenseRadius = 36.0,
    double SmokeThreshold = 0.35,
    double SmokeClearSeconds = 10.0,
    double CisternDrainPerHour = 0.04,
    double CisternRainRefillPerHour = 0.12,
    double CisternTendThreshold = 0.45,
    double CisternTargetLevel = 0.90,
    double CisternTendRefillPerHour = 0.55,
    double VentClearWorkSeconds = 45.0,
    bool RelocateWhenVentsBlocked = true,
    double RelocationGraceSeconds = 120.0);

/// <summary>Data-driven combat parameters for one lower-party defender role (Tongs, Crook, Smother).</summary>
internal sealed record DenDefenderRoleSpec(
    double MaxHealth = 8.0,
    double MoveSpeed = 3.0,
    double RetreatSpeed = 2.8,
    double ReachMetres = 2.25,
    double ContactRadiusMetres = 0.95,
    double TellSeconds = 0.9,
    double StrikeSeconds = 0.6,
    double HoldSeconds = 0.0,
    double RecoverSeconds = 0.9,
    double Damage = 2.0,
    double PullMetres = 0.0,
    double PushMetres = 0.0,
    double BreathDrain = 15.0,
    double QuenchRadiusMetres = 1.5,
    float BakedClipStride = 1.54f,
    string[]? TargetPriorities = null)
{
    internal string[] ResolvedPriorities => TargetPriorities ?? ["Fire", "Intruder", "FactionActor", "Convoy", "Smoke"];
}

/// <summary>Data-driven lower-party sortie, pursuit, stagger, retreat, and per-role combat config.</summary>
internal sealed record DenCombatSpec(
    double MaxPursuitRadius = 42.0,
    double LeashReturnDistance = 48.0,
    double MaxSlopeGrade = 0.72,
    double StaggerThreshold = 1.5,
    double StaggerSeconds = 0.9,
    double RetreatHealthRatio = 0.30,
    double BreakOffAfterQuenchSeconds = 2.5,
    double ConvoySenseRadius = 44.0,
    Dictionary<string, DenDefenderRoleSpec>? Roles = null)
{
    private static readonly DenDefenderRoleSpec DefaultTongs = new(8.0, 3.3, 3.0, 2.15, 0.95, 0.85, 0.55, 1.40, 0.85, 2.5, 0.0, 0.0, 18.0, 1.2, 1.78f, ["Intruder", "FactionActor", "Fire", "Convoy", "Smoke"]);
    private static readonly DenDefenderRoleSpec DefaultCrook = new(7.0, 3.0, 2.9, 2.85, 0.85, 0.95, 0.65, 0.0, 0.90, 2.0, 2.40, 0.0, 12.0, 1.5, 1.54f, ["Fire", "Convoy", "Intruder", "FactionActor", "Smoke"]);
    private static readonly DenDefenderRoleSpec DefaultSmother = new(10.0, 2.4, 2.2, 2.35, 1.45, 1.05, 0.75, 0.0, 1.00, 1.5, 0.0, 1.80, 28.0, 2.8, 1.22f, ["Fire", "Smoke", "Intruder", "FactionActor", "Convoy"]);

    internal DenDefenderRoleSpec RoleFor(string role)
    {
        if (Roles is not null && Roles.TryGetValue(role, out DenDefenderRoleSpec? found))
            return found;
        return role.ToLowerInvariant() switch
        {
            "tongs" => DefaultTongs,
            "crook" => DefaultCrook,
            "smother" => DefaultSmother,
            _ => DefaultTongs,
        };
    }
}

/// <summary>Tentative faction/household parameters stored alongside den geometry so tuning stays data-driven across milestones.</summary>
internal sealed record DenHouseholdSpec(
    bool Tentative,
    string[] Watchers,
    string[] Defenders,
    DenTerritorySpec? Territory = null,
    DenSignalSpec? Signals = null,
    DenVentilationSpec? Ventilation = null,
    DenCombatSpec? Combat = null)
{
    internal DenTerritorySpec ResolvedTerritory => Territory ?? new DenTerritorySpec();
    internal DenSignalSpec ResolvedSignals => Signals ?? new DenSignalSpec();
    internal DenVentilationSpec ResolvedVentilation => Ventilation ?? new DenVentilationSpec();
    internal DenCombatSpec ResolvedCombat => Combat ?? new DenCombatSpec();
}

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
