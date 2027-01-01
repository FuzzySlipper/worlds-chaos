using System.Globalization;
using System.Numerics;
using Chaos.Land;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Land;
using RustyWorlds.Maps;
using RustyWorlds.Playing;

namespace Chaos.Map;

/// <summary>Projected on-screen label for one charted valley landmark, settlement, bridge, or picked pin.</summary>
internal readonly record struct ProjectedMapLabel(
    string Id,
    string Name,
    string Kind,
    float ScreenX,
    float ScreenY,
    bool Priority,
    bool IsPicked);

/// <summary>Full screen ↔ map ↔ world round-trip proof record for one point on the relief map.</summary>
internal readonly record struct ReliefRoundTripResult(
    string Label,
    bool VisibleOnScreen,
    bool PickSucceeded,
    double SourceWorldX,
    double SourceWorldY,
    double SourceWorldZ,
    Vector3 SourceMapPoint,
    Vector2 ScreenNormalized,
    double PickedWorldX,
    double PickedWorldY,
    double PickedWorldZ,
    Vector3 PickedMapPoint,
    double HorizontalErrorMetres,
    double VerticalErrorMetres,
    double ScreenErrorNormalized);

/// <summary>
/// Chaos and Opportunity tactile 19th-century 3D relief map diorama.
/// Renders the seeded 8.192 km valley from static <see cref="ChaosLand"/>, <see cref="ChaosValleyLayout"/>,
/// Winter Porte, and district layouts at <see cref="ChaosReliefField.MapOriginY"/> (isolated from the physical
/// voxel world, origin rebases, streaming centres, and unseen simulation state).
/// </summary>
internal sealed class ChaosReliefMap : IDisposable
{
    private const ulong TerrainTileIdBase = 600_000;
    private const ulong FrameObjectId = 601_000;
    private const ulong TableObjectId = 601_001;
    private const ulong CompassRoseId = 601_002;
    private const ulong RiversObjectId = 601_010;
    private const ulong PrimaryRoadId = 601_011;
    private const ulong PorteRoadId = 601_012;
    private const ulong DistrictRoadsId = 601_013;
    private const ulong SecondaryRoadsId = 601_014;
    private const ulong BridgesObjectId = 601_020;
    private const ulong TownsObjectId = 601_021;
    private const ulong TravellerId = 601_050;
    private const ulong ReticleId = 601_051;
    private const ulong PickedPinId = 601_052;
    private const ulong PickedRingId = 601_053;
    private const ulong RouteSelectedId = 601_060;
    private const ulong RouteAltIdBase = 601_061;
    private const ulong KnownMoverIdBase = 601_100;
    private const ulong ReportPinIdBase = 601_200;

    private const float RiverLift = 0.145f;
    private const float RiverSkirtDepth = 0.45f;
    private const float PrimaryRoadLift = 0.21f;
    private const float SecondaryRoadLift = 0.175f;
    private const float RouteSelectedLift = 0.285f;
    private const float RouteAltLift = 0.255f;
    private const float RoadSkirtDepth = 0.45f;
    private const float BridgeLift = 0.25f;

    private static readonly Transform IdentityTransform = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly ChaosMapBook mapBook;
    private readonly ChaosReliefField reliefField;
    private readonly ChaosReliefCamera camera;
    private readonly List<IDisposable> owned = [];
    private readonly List<IDisposable> routeOverlayOwned = [];
    private readonly List<AppearanceFact> staticFacts = [];
    private readonly List<AppearanceFact> routeOverlayFacts = [];
    private readonly List<AppearanceFact> snapshotBuffer = [];

    private Material routeOverlayMaterial = null!;
    private ulong routeOverlayHash;
    private int selectedRouteOption;
    private bool hasExplicitRouteOption;

    private Appearance travellerLook = null!;
    private Appearance reticleLook = null!;
    private Appearance pickedPinLook = null!;
    private Appearance pickedRingLook = null!;
    private Appearance knownMoverLook = null!;
    private Appearance staleMoverLook = null!;
    private Appearance reportPinLook = null!;

    private bool built;
    private bool isOpen;
    private bool sceneDirty = true;
    private Vector3 travellerWorldFeet;
    private float travellerYawRadians;
    private SurveyedPlace? pickedPlace;
    private Vector3? pickedMapPoint;
    private Vector2? pickedScreenNormalized;
    private bool pickIsActiveDestination;
    private ReliefMapHover? hoveredTarget;
    private HoverCacheKey? lastHoverKey;
    private bool hoverFromLabel;
    private ReliefMapIntel currentIntel = new("Fine", [], [], []);
    private string statusMessage = "";
    private bool statusIsDeparture;
    private bool disposed;

    private readonly record struct HoverCacheKey(
        int ScreenX,
        int ScreenY,
        int FocusX,
        int FocusZ,
        int DistanceQ,
        int YawQ,
        int PitchQ,
        long ClockBucket,
        bool TravelActive,
        int MoversCount,
        int ReportsCount,
        ChaosTravelMode TravelMode,
        int WeatherRevision);

    internal ChaosReliefMap(IEngineContext engine, ChaosLand land, ChaosMapBook mapBook)
    {
        this.engine = engine;
        this.land = land;
        this.mapBook = mapBook;
        reliefField = ChaosReliefField.For(land);
        camera = new ChaosReliefCamera(engine, reliefField, land.Redgate.X, land.Redgate.Z);
    }

    internal bool IsOpen => isOpen;
    internal ulong Seed => land.Seed;
    internal ChaosReliefField Field => reliefField;
    internal ChaosReliefCamera Camera => camera;
    internal ChaosMapBook MapBook => mapBook;
    internal SurveyedPlace? PickedPlace => pickedPlace;
    internal Vector3? PickedMapPoint => pickedMapPoint;
    internal Vector2? PickedScreenNormalized => pickedScreenNormalized;
    internal bool PickIsActiveDestination => pickIsActiveDestination;
    internal ReliefMapHover? HoveredTarget => hoveredTarget;
    internal ReliefMapIntel Intel => currentIntel;
    internal string StatusMessage => statusMessage;
    internal Vector3 TravellerWorldFeet => travellerWorldFeet;
    internal float TravellerYawRadians => travellerYawRadians;
    internal int SelectedRouteOption => selectedRouteOption;
    internal bool HasExplicitRouteOption => hasExplicitRouteOption;

    internal void MarkPickAsActiveDestination() => pickIsActiveDestination = true;
    internal void MarkPickAsSurveyOnly() => pickIsActiveDestination = false;

    internal void SelectRouteOption(int index, bool isExplicit = true)
    {
        selectedRouteOption = Math.Max(0, index);
        hasExplicitRouteOption = isExplicit;
        sceneDirty = true;
    }

    internal void CycleRouteOption(int optionCount, int delta = 1)
    {
        if (optionCount <= 1) { selectedRouteOption = 0; hasExplicitRouteOption = true; return; }
        selectedRouteOption = ((selectedRouteOption + delta) % optionCount + optionCount) % optionCount;
        hasExplicitRouteOption = true;
        sceneDirty = true;
    }

    /// <summary>
    /// Updates the dynamic 3D route preview/active ribbons on the relief map (selected route in gold-crimson,
    /// alternates in muted steel-blue). Cheap no-op when waypoints are unchanged.
    /// </summary>
    internal bool SetRouteOverlay(IReadOnlyList<Vector3>? primary, IReadOnlyList<Vector3[]>? alternates = null)
    {
        if (!built || disposed) return false;
        ulong hash = ComputeRouteHash(primary, alternates);
        if (hash == routeOverlayHash) return false;
        routeOverlayHash = hash;
        ClearRouteOverlayResources();

        if (alternates is not null)
        {
            int altIdx = 0;
            // Warm muted gold-ochre dashed stroke drawn ONLY on stretches that diverge from the selected route,
            // keeping rivers uniquely solid blue and avoiding clutter on shared road segments.
            Color altCenter = ChaosReliefField.Srgb(0xE2C27A);
            Color altBorder = ChaosReliefField.Srgb(0x3A281A);
            for (int i = 0; i < alternates.Count && altIdx < 4; i++)
            {
                Vector3[] pts = alternates[i];
                if (pts.Length < 2) continue;
                MeshBuilder mb = new();
                AddDashedDivergentRoadRibbon(
                    mb, pts, primary,
                    halfWidthMetres: 10.0, borderExtraMetres: 5.0, RouteAltLift,
                    altCenter, altBorder,
                    divergeThresholdMetres: 28.0, dashMetres: 65.0, gapMetres: 55.0);
                if (mb.IndexCount == 0) continue;
                Appearance look = CreateDynamicRouteAppearance(mb, routeOverlayMaterial);
                routeOverlayFacts.Add(new AppearanceFact(RouteAltIdBase + (ulong)altIdx++, false, 0, IdentityTransform, look, true, RenderLayer.Scene));
            }
        }

        if (primary is { Count: >= 2 })
        {
            MeshBuilder mb = new();
            AddRoadRibbon(mb, primary, halfWidthMetres: 15.5, borderExtraMetres: 7.5, RouteSelectedLift,
                ChaosReliefField.Srgb(0xF8D774), ChaosReliefField.Srgb(0xB82B1E));
            if (mb.IndexCount > 0)
            {
                Appearance look = CreateDynamicRouteAppearance(mb, routeOverlayMaterial);
                routeOverlayFacts.Add(new AppearanceFact(RouteSelectedId, false, 0, IdentityTransform, look, true, RenderLayer.Scene));
            }
        }

        sceneDirty = true;
        return true;
    }

    private void ClearRouteOverlayResources()
    {
        routeOverlayFacts.Clear();
        for (int i = routeOverlayOwned.Count - 1; i >= 0; i--)
            routeOverlayOwned[i].Dispose();
        routeOverlayOwned.Clear();
    }

    private Appearance CreateDynamicRouteAppearance(MeshBuilder mb, Material mat)
    {
        MeshResource mesh = engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
            mb.Positions.ToArray(), mb.Normals.ToArray(), mb.Uvs.ToArray(), mb.Colors.ToArray(), mb.Indices.ToArray(),
            new MeshGroup[] { new(0, 0, (uint)mb.Indices.Count) },
            new MeshMaterialBinding[] { new(0, mat) }));
        routeOverlayOwned.Add(mesh);
        Appearance look = engine.Graphics.CreateMeshAppearance(mesh);
        routeOverlayOwned.Add(look);
        return look;
    }

    private static ulong ComputeRouteHash(IReadOnlyList<Vector3>? primary, IReadOnlyList<Vector3[]>? alternates)
    {
        ulong h = 14695981039346656037UL;
        MixPoints(ref h, primary);
        MixInt(ref h, alternates?.Count ?? 0);
        if (alternates is not null)
            for (int i = 0; i < alternates.Count; i++)
                MixPoints(ref h, alternates[i]);
        return h;

        static void MixPoints(ref ulong acc, IReadOnlyList<Vector3>? pts)
        {
            if (pts is null) { MixInt(ref acc, -1); return; }
            MixInt(ref acc, pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                MixInt(ref acc, (int)Math.Round(pts[i].X * 2f));
                MixInt(ref acc, (int)Math.Round(pts[i].Z * 2f));
            }
        }

        static void MixInt(ref ulong acc, int v)
        {
            acc ^= (uint)v;
            acc *= 1099511628211UL;
        }
    }

    /// <summary>Opens the relief map centred on the player's current valley position without advancing time or streaming ground.</summary>
    internal void Open(Vector3 playerWorldFeet, float playerYawRadians, ReliefMapIntel intel)
    {
        if (disposed) return;
        EnsureBuilt();
        travellerWorldFeet = playerWorldFeet;
        travellerYawRadians = playerYawRadians;
        currentIntel = intel;
        statusMessage = "";
        statusIsDeparture = false;
        hoveredTarget = null;
        lastHoverKey = null;
        hoverFromLabel = false;
        isOpen = true;
        camera.ClearInput();
        camera.ReattachFollow(playerWorldFeet.X, playerWorldFeet.Z, setDistance: ChaosReliefCamera.DefaultOpenDistance, setYawDegrees: 0f);
        camera.Activate();
        // Refresh any retained waypoint's player-relative distance, bearing, and screen projection after walking.
        if (pickedPlace is { } prior)
        {
            pickedPlace = mapBook.Survey(prior.WorldX, prior.WorldZ, prior.WorldY, prior.PlaceId, CurrentTravellerPlace());
            Vector3 mapPt = pickedMapPoint ?? reliefField.WorldToMap(prior.WorldX, prior.WorldZ);
            CameraProjectionResult proj = camera.Project(mapPt);
            pickedScreenNormalized = proj.InClip ? proj.NormalizedPoint : null;
        }
        PublishScene();
    }

    /// <summary>Closes the relief map and clears held map controls.</summary>
    internal void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        camera.ClearInput();
        hoveredTarget = null;
        lastHoverKey = null;
        hoverFromLabel = false;
        pickIsActiveDestination = false;
        statusMessage = "";
        statusIsDeparture = false;
        ClearRouteOverlayResources();
        routeOverlayHash = 0;
    }

    /// <summary>Updates player-visible intel while open (used if refreshed without changing physical state).</summary>
    internal void UpdateIntel(ReliefMapIntel intel)
    {
        currentIntel = intel;
        sceneDirty = true;
    }

    /// <summary>Updates the live traveller pawn pose and player-only intel while open during a road trip without altering static map detail.</summary>
    internal void SyncTraveller(Vector3 playerWorldFeet, float playerYawRadians, ReliefMapIntel intel)
    {
        bool posMoved = double.Hypot(travellerWorldFeet.X - playerWorldFeet.X, travellerWorldFeet.Z - playerWorldFeet.Z) > 1e-2;
        bool moved = posMoved
            || MathF.Abs(travellerWorldFeet.Y - playerWorldFeet.Y) > 1e-2f
            || MathF.Abs(travellerYawRadians - playerYawRadians) > 1e-3f;
        bool reportsChanged = currentIntel.DatedReports.Count != intel.DatedReports.Count
            || currentIntel.KnownMovers.Count != intel.KnownMovers.Count
            || currentIntel.LostTrail != intel.LostTrail;
        if (!reportsChanged && currentIntel.KnownMovers.Count > 0)
        {
            for (int i = 0; i < intel.KnownMovers.Count; i++)
            {
                ReliefMapMover a = currentIntel.KnownMovers[i];
                ReliefMapMover b = intel.KnownMovers[i];
                if (a.Id != b.Id || a.SightingKind != b.SightingKind || a.InSightNow != b.InSightNow
                    || a.Escorting != b.Escorting
                    || Math.Abs(a.WorldX - b.WorldX) > 0.25 || Math.Abs(a.WorldZ - b.WorldZ) > 0.25
                    || MathF.Abs(a.YawRadians - b.YawRadians) > 0.02f)
                {
                    reportsChanged = true;
                    break;
                }
            }
        }
        travellerWorldFeet = playerWorldFeet;
        travellerYawRadians = playerYawRadians;
        currentIntel = intel;
        if (posMoved && camera.FollowingTraveller)
        {
            if (camera.FollowTraveller(playerWorldFeet.X, playerWorldFeet.Z))
                sceneDirty = true;
        }
        if (moved && pickedPlace is { } prior)
            pickedPlace = mapBook.Survey(prior.WorldX, prior.WorldZ, prior.WorldY, prior.PlaceId, CurrentTravellerPlace());
        if (moved || reportsChanged) sceneDirty = true;
        if (isOpen && sceneDirty) PublishScene();
    }

    /// <summary>Updates the map status message shown in the Survey & Dispatches slate.</summary>
    internal void SetStatus(string message)
    {
        statusMessage = message ?? "";
        statusIsDeparture = false;
        sceneDirty = true;
    }

    /// <summary>Records the active trip departure status so arrival or reversal can clear it without clobbering newer picks.</summary>
    internal void SetDepartureStatus(string destinationLabel)
    {
        statusMessage = $"Bound for {destinationLabel}.";
        statusIsDeparture = true;
        sceneDirty = true;
    }

    /// <summary>Clears the departure status if it is still the active Survey & Dispatches message.</summary>
    internal bool ClearDepartureStatus()
    {
        if (!statusIsDeparture) return false;
        statusMessage = "";
        statusIsDeparture = false;
        return true;
    }

    /// <summary>Handles one update of map input while open, returning camera/travel actions and republishing the diorama snapshot.</summary>
    internal bool StepInput(ReadOnlySpan<ProductInputEvent> events, float hostSeconds, out ReliefCameraAction action, bool handleStandardPicks = true)
    {
        action = default;
        if (!isOpen || disposed) return false;

        action = camera.ProcessInput(events, hostSeconds);
        bool dirty = action.CameraChanged;

        if ((action.HoverForceCleared || (action.HoverCleared && !hoverFromLabel)) && ClearHover())
            dirty = true;

        if (action.NorthResetRequested)
        {
            ResetNorth();
            dirty = true;
        }

        if (handleStandardPicks)
        {
            if (action.ClearPickRequested && pickedPlace is not null)
            {
                ClearPick();
                dirty = true;
            }
            if (action.RecenterRequested)
            {
                RecenterOnTraveller();
                dirty = true;
            }
            if (action.PickAtScreenNormalized is Vector2 norm)
            {
                PickScreen(norm);
                dirty = true;
            }
        }

        if (camera.FlushPendingSample()) dirty = true;
        if (dirty || sceneDirty)
            PublishScene();
        return dirty;
    }

    internal void RecenterOnTraveller()
    {
        camera.ReattachFollow(travellerWorldFeet.X, travellerWorldFeet.Z);
        statusMessage = "Following traveller.";
        statusIsDeparture = false;
        if (isOpen) PublishScene();
    }

    internal void ResetNorth()
    {
        camera.ResetNorth();
        statusMessage = "Compass reset to north.";
        statusIsDeparture = false;
        if (isOpen) PublishScene();
    }

    internal bool SetEdgePan(bool enabled)
    {
        if (camera.EdgePanEnabled == enabled) return false;
        camera.EdgePanEnabled = enabled;
        statusMessage = enabled ? "Edge panning enabled." : "Edge panning off.";
        statusIsDeparture = false;
        sceneDirty = true;
        if (isOpen) PublishScene();
        return true;
    }

    internal bool ToggleEdgePan() => SetEdgePan(!camera.EdgePanEnabled);

    internal void ClearPick()
    {
        pickedPlace = null;
        pickedMapPoint = null;
        pickedScreenNormalized = null;
        pickIsActiveDestination = false;
        selectedRouteOption = 0;
        hasExplicitRouteOption = false;
        statusMessage = "Cleared waypoint.";
        statusIsDeparture = false;
        if (isOpen) PublishScene();
    }

    internal bool ClearHover()
    {
        bool had = hoveredTarget is not null || hoverFromLabel;
        hoveredTarget = null;
        lastHoverKey = null;
        hoverFromLabel = false;
        return had;
    }

    /// <summary>Updates the hover tooltip for a named projected label without clicking or moving the camera.</summary>
    internal bool UpdateHoverNamed(string placeId, float screenX, float screenY, ChaosWorld world)
    {
        if (string.IsNullOrWhiteSpace(placeId)) return ClearHover();
        if (!mapBook.TryResolveNamedPoint(placeId, out string id, out _, out _, out double wx, out double wz))
            return ClearHover();
        double elev = reliefField.SampleElevationMetres(wx, wz);
        SurveyedPlace surveyed = mapBook.Survey(wx, wz, elev, id, CurrentTravellerPlace());
        ReliefMapHover next = BuildHoverForSurveyed(surveyed, screenX, screenY, world);
        bool changed = !Equals(hoveredTarget, next);
        hoveredTarget = next;
        hoverFromLabel = true;
        lastHoverKey = null;
        return changed;
    }

    /// <summary>Updates the hover tooltip under a normalized bottom-left pointer coordinate without clicking.</summary>
    internal bool UpdateHoverScreen(Vector2? screenNormalized, ChaosWorld world, double? aspectOverride = null)
    {
        if (hoverFromLabel && screenNormalized is null)
            return false;
        if (screenNormalized is not Vector2 screen)
            return ClearHover();
        if (screen.X < 0f || screen.X > 1f || screen.Y < 0f || screen.Y > 1f)
            return ClearHover();

        hoverFromLabel = false;
        HoverCacheKey key = new(
            (int)MathF.Round(screen.X * 250f),
            (int)MathF.Round(screen.Y * 250f),
            (int)Math.Round(camera.FocusWorldX / 8.0),
            (int)Math.Round(camera.FocusWorldZ / 8.0),
            (int)MathF.Round(camera.Distance * 4f),
            (int)MathF.Round(camera.YawDegrees * 2f),
            (int)MathF.Round(camera.PitchDegrees * 2f),
            (long)(world.Clock.Now / 15.0),
            world.Travel.IsActive,
            currentIntel.KnownMovers.Count,
            currentIntel.DatedReports.Count,
            world.TravelRules.TravelMode,
            world.WeatherRevision);
        if (lastHoverKey == key) return false;
        lastHoverKey = key;

        double aspect = aspectOverride ?? camera.CurrentAspect();

        // 1. Known parties / movers (shown at live sight or last-known spot with age).
        ReliefMapMover? bestMover = null;
        float bestMoverScreen = 0.032f;
        for (int i = 0; i < currentIntel.KnownMovers.Count; i++)
        {
            ReliefMapMover m = currentIntel.KnownMovers[i];
            Vector3 mPos = reliefField.WorldToMap(m.WorldX, m.WorldZ, liftMapUnits: 0.20f);
            CameraProjectionResult proj = camera.Project(mPos, aspect);
            if (!proj.InClip) continue;
            float d = Vector2.Distance(proj.NormalizedPoint, screen);
            if (d < bestMoverScreen)
            {
                bestMoverScreen = d;
                bestMover = m;
            }
        }
        if (bestMover is { } mover)
        {
            double moverElev = reliefField.SampleElevationMetres(mover.WorldX, mover.WorldZ);
            SurveyedPlace moverSpot = mapBook.Survey(mover.WorldX, mover.WorldZ, moverElev, null, CurrentTravellerPlace());
            (string distText, string timeText, bool canReach) = EstimateHoverTravel(
                world, null, mover.WorldX, mover.WorldZ, mover.Name, moverSpot.DistanceFromPlayerMetres, moverSpot.DistanceText, isWater: false);
            ReliefMapHover next = new(
                mover.Name,
                mover.Kind,
                distText,
                timeText,
                mover.KnowledgeAge,
                canReach,
                screen.X,
                screen.Y,
                mover.WorldX,
                mover.WorldZ,
                mover.Id);
            bool changed = !Equals(hoveredTarget, next);
            hoveredTarget = next;
            return changed;
        }

        // 2. Geolocated dated report pins (e.g. broken bridge or shut gate last seen by player).
        ReliefMapReport? bestReport = null;
        float bestReportScreen = 0.026f;
        for (int i = 0; i < currentIntel.DatedReports.Count; i++)
        {
            ReliefMapReport rep = currentIntel.DatedReports[i];
            if (rep.WorldX is not double rx || rep.WorldZ is not double rz) continue;
            Vector3 rPos = reliefField.WorldToMap(rx, rz, liftMapUnits: 0.20f);
            CameraProjectionResult proj = camera.Project(rPos, aspect);
            if (!proj.InClip) continue;
            float d = Vector2.Distance(proj.NormalizedPoint, screen);
            if (d < bestReportScreen)
            {
                bestReportScreen = d;
                bestReport = rep;
            }
        }
        if (bestReport is { WorldX: double repX, WorldZ: double repZ } report)
        {
            double repElev = reliefField.SampleElevationMetres(repX, repZ);
            SurveyedPlace repSpot = mapBook.Survey(repX, repZ, repElev, report.RelatedPlaceId, CurrentTravellerPlace());
            (string distText, string timeText, bool canReach) = EstimateHoverTravel(
                world, repSpot.PlaceId, repX, repZ, repSpot.Name, repSpot.DistanceFromPlayerMetres, repSpot.DistanceText, isWater: false);
            string age = string.IsNullOrWhiteSpace(report.KnowledgeAge) ? $"Observed {report.ObservedAt}" : report.KnowledgeAge;
            ReliefMapHover next = new(
                repSpot.Name,
                repSpot.Kind,
                distText,
                timeText,
                age,
                canReach,
                screen.X,
                screen.Y,
                repX,
                repZ,
                repSpot.PlaceId);
            bool changed = !Equals(hoveredTarget, next);
            hoveredTarget = next;
            return changed;
        }

        // 3. Static charted place, bridge, road, or open country under pointer ray.
        CameraRay ray = camera.Ray(screen, aspect);
        if (!reliefField.TryPickRay(ray, out ReliefSurfaceHit hit))
            return ClearHover();

        SurveyedPlace surveyed = mapBook.Survey(hit.WorldX, hit.WorldZ, hit.WorldY, explicitPlaceId: null, CurrentTravellerPlace());
        ReliefMapHover built = BuildHoverForSurveyed(surveyed, screen.X, screen.Y, world);
        bool diff = !Equals(hoveredTarget, built);
        hoveredTarget = built;
        return diff;
    }

    private ReliefMapHover BuildHoverForSurveyed(SurveyedPlace surveyed, float screenX, float screenY, ChaosWorld world)
    {
        bool isWater = surveyed.Kind == ChaosMapBook.KindWater;
        (string distText, string timeText, bool canReach) = EstimateHoverTravel(
            world,
            surveyed.PlaceId,
            surveyed.WorldX,
            surveyed.WorldZ,
            surveyed.Name,
            surveyed.DistanceFromPlayerMetres,
            surveyed.DistanceText,
            isWater);
        string knowledgeAge = ResolveKnowledgeAge(surveyed, world);
        return new ReliefMapHover(
            surveyed.Name,
            surveyed.Kind,
            distText,
            timeText,
            knowledgeAge,
            canReach,
            screenX,
            screenY,
            surveyed.WorldX,
            surveyed.WorldZ,
            surveyed.PlaceId);
    }

    private static (string DistanceText, string TravelTimeText, bool CanReach) EstimateHoverTravel(
        ChaosWorld world,
        string? placeId,
        double worldX,
        double worldZ,
        string label,
        double straightDistanceMetres,
        string straightDistanceText,
        bool isWater)
    {
        if (isWater)
            return (straightDistanceText, "Impassable water", false);

        // Try built-road preview first (sub-millisecond, never allocates field paths).
        GrainRoadPreview roadPreview = world.TravelRules.PlanGrainRoadTrip(
            targetQuery: placeId,
            targetWorldX: worldX,
            targetWorldZ: worldZ,
            targetLabel: label,
            allowField: false);
        if (roadPreview.CanSetOut && !roadPreview.HasKnownBlocker)
        {
            return (
                Distance.Say(roadPreview.StretchMetres),
                "~" + ChaosTravelRules.FormatDuration(roadPreview.ExpectedWorldSeconds),
                true);
        }
        if (roadPreview.Refusal == ChaosNoticing.ChasedRefusal
            || (roadPreview.Refusal is not null && roadPreview.Refusal.StartsWith("Already at ", StringComparison.Ordinal))
            || (roadPreview.Refusal is not null && roadPreview.Refusal.Contains("Watchhouse", StringComparison.OrdinalIgnoreCase)))
        {
            return (straightDistanceText, roadPreview.Refusal, false);
        }

        // Fall back to non-blocking across-country foot preview (cached 8-slot lookup, never blocks UI).
        GrainRoadPreview fullPreview = world.TravelRules.PlanGrainRoadTrip(
            targetQuery: placeId,
            targetWorldX: worldX,
            targetWorldZ: worldZ,
            targetLabel: label,
            allowField: true,
            allowSyncFieldPrepare: false);
        if (fullPreview.CanSetOut)
        {
            return (
                Distance.Say(fullPreview.StretchMetres),
                "~" + ChaosTravelRules.FormatDuration(fullPreview.ExpectedWorldSeconds),
                true);
        }
        if (fullPreview.IsFieldPreparing)
        {
            double footSpeed = Math.Max(0.2, world.Layout.TravelSpeedAt(world.Clock.Pace) * 0.75);
            double approxSec = straightDistanceMetres / footSpeed;
            return (
                straightDistanceText,
                FormattableString.Invariant($"~{ChaosTravelRules.FormatDuration(approxSec)} (surveying {world.FieldPreparationPercent} %)"),
                true);
        }
        return (straightDistanceText, fullPreview.Refusal ?? "Cannot reach on foot", false);
    }

    private string ResolveKnowledgeAge(SurveyedPlace surveyed, ChaosWorld world)
    {
        double now = world.Clock.Now;

        // 1. Check player's own last-seen blocked bridge or shut gate records.
        if (surveyed.PlaceId is string pid)
        {
            foreach ((int bridgeIdx, double seenAt) in world.TravelRules.KnownBlockedBridges)
            {
                if (string.Equals(pid, ChaosValleyLayout.BridgeGateName(bridgeIdx), StringComparison.OrdinalIgnoreCase))
                {
                    double age = Math.Max(0.0, now - seenAt);
                    return age < 30.0 ? "Seen broken just now" : $"Seen broken {ChaosMapBook.FormatAge(age)} ago";
                }
            }
            if (string.Equals(pid, "redgate", StringComparison.OrdinalIgnoreCase)
                && world.TravelRules.KnownShutWestGateAt is double gateAt)
            {
                double age = Math.Max(0.0, now - gateAt);
                return age < 30.0 ? "Gate seen shut just now" : $"Gate seen shut {ChaosMapBook.FormatAge(age)} ago";
            }
        }

        // 2. Check dated reports in player's own knowledge ledger for this place.
        for (int i = 0; i < currentIntel.DatedReports.Count; i++)
        {
            ReliefMapReport rep = currentIntel.DatedReports[i];
            if (surveyed.PlaceId is string pid2
                && rep.RelatedPlaceId is string rel
                && string.Equals(pid2, rel, StringComparison.OrdinalIgnoreCase))
            {
                string age = string.IsNullOrWhiteSpace(rep.KnowledgeAge) ? $"observed {rep.ObservedAt}" : rep.KnowledgeAge;
                return $"{rep.Source} · {age}";
            }
        }

        if (surveyed.DistanceFromPlayerMetres < 15.0)
            return "Standing here";
        return "Charted survey";
    }

    /// <summary>Picks the relief surface under normalized viewport coordinates (bottom-left origin, 0..1).</summary>
    internal SurveyedPlace? PickScreen(Vector2 screenNormalized, double? aspectOverride = null)
    {
        double aspect = aspectOverride ?? camera.CurrentAspect();

        // Check player-known mover pins first (strictly at the mover's known/frozen SightingRecord coordinates).
        ReliefMapMover? bestMover = null;
        float bestMoverScreen = 0.032f;
        for (int i = 0; i < currentIntel.KnownMovers.Count; i++)
        {
            ReliefMapMover m = currentIntel.KnownMovers[i];
            Vector3 mPos = reliefField.WorldToMap(m.WorldX, m.WorldZ, liftMapUnits: 0.20f);
            CameraProjectionResult proj = camera.Project(mPos, aspect);
            if (!proj.InClip) continue;
            float d = Vector2.Distance(proj.NormalizedPoint, screenNormalized);
            if (d < bestMoverScreen)
            {
                bestMoverScreen = d;
                bestMover = m;
            }
        }
        if (bestMover is { } pickedMover)
            return PickWorld(pickedMover.WorldX, pickedMover.WorldZ, explicitPlaceId: pickedMover.Id, aspectOverride);

        CameraRay ray = camera.Ray(screenNormalized, aspect);
        if (!reliefField.TryPickRay(ray, out ReliefSurfaceHit hit))
        {
            statusMessage = "Pointer missed the relief map.";
            statusIsDeparture = false;
            return null;
        }
        return SetPicked(hit.WorldX, hit.WorldZ, hit.MapPoint, screenNormalized, explicitPlaceId: null, aspect);
    }

    /// <summary>Picks an exact world (X, Z) coordinate on the relief map (reproducible typed pick).</summary>
    internal SurveyedPlace PickWorld(double worldX, double worldZ, string? explicitPlaceId = null, double? aspectOverride = null)
    {
        double wx = Math.Clamp(worldX, -ChaosReliefField.HalfWorld, ChaosReliefField.HalfWorld);
        double wz = Math.Clamp(worldZ, -ChaosReliefField.HalfWorld, ChaosReliefField.HalfWorld);
        Vector3 mapPt = reliefField.WorldToMap(wx, wz);
        double aspect = aspectOverride ?? camera.CurrentAspect();
        CameraProjectionResult proj = camera.Project(mapPt, aspect);
        Vector2? screen = proj.InClip ? proj.NormalizedPoint : null;
        return SetPicked(wx, wz, mapPt, screen, explicitPlaceId, aspect);
    }

    /// <summary>Picks a charted landmark, bridge, bend, known mover pin, or open field by name (reproducible typed pick).</summary>
    internal bool TryPickNamed(string query, bool focusCamera, out SurveyedPlace? picked, double? aspectOverride = null)
    {
        picked = null;
        string trimmed = query.Trim();
        // Allow picking a known mover strictly from currentIntel.KnownMovers — never leaks unseen positions.
        for (int i = 0; i < currentIntel.KnownMovers.Count; i++)
        {
            ReliefMapMover m = currentIntel.KnownMovers[i];
            bool match = string.Equals(m.Id, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(m.Name, trimmed, StringComparison.OrdinalIgnoreCase)
                || (m.Id == ChaosMap.GrainWagonId && string.Equals(trimmed, "wagon", StringComparison.OrdinalIgnoreCase))
                || (m.Id == ChaosMap.RoadBandId && (string.Equals(trimmed, "patrol", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, "outriders", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(trimmed, "band", StringComparison.OrdinalIgnoreCase)));
            if (match)
            {
                if (focusCamera)
                    camera.Recenter(m.WorldX, m.WorldZ);
                picked = PickWorld(m.WorldX, m.WorldZ, explicitPlaceId: m.Id, aspectOverride);
                return true;
            }
        }
        if (string.Equals(trimmed, ChaosMap.GrainWagonId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "wagon", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, ChaosMap.RoadBandId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "patrol", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "outriders", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "band", StringComparison.OrdinalIgnoreCase))
        {
            statusMessage = currentIntel.LostTrail is { } lost
                ? lost.Summary
                : "No known sighting, report, or tracks for that party.";
            statusIsDeparture = false;
            return false;
        }
        if (!mapBook.TryResolveNamedPoint(query, out string id, out _, out _, out double wx, out double wz))
        {
            statusMessage = $"Unknown map place '{query}'.";
            statusIsDeparture = false;
            return false;
        }
        if (focusCamera)
            camera.Recenter(wx, wz);
        picked = PickWorld(wx, wz, explicitPlaceId: id is "grain-bend" or "open-field" ? null : id, aspectOverride);
        return true;
    }

    /// <summary>
    /// Projects a world (X, Z) point through World → Map → Screen and then unprojects that exact screen
    /// coordinate back through Screen → Map → World to measure round-trip accuracy.
    /// </summary>
    internal ReliefRoundTripResult RoundTripWorld(double worldX, double worldZ, string label = "", double? aspectOverride = null)
    {
        double wx = Math.Clamp(worldX, -ChaosReliefField.HalfWorld, ChaosReliefField.HalfWorld);
        double wz = Math.Clamp(worldZ, -ChaosReliefField.HalfWorld, ChaosReliefField.HalfWorld);
        double aspect = aspectOverride ?? camera.CurrentAspect();

        Vector3 sourceMap = reliefField.WorldToMap(wx, wz);
        double sourceElev = reliefField.SampleElevationMetres(wx, wz);
        CameraProjectionResult proj = camera.Project(sourceMap, aspect);
        if (!proj.InFront || !proj.InClip)
        {
            return new ReliefRoundTripResult(
                label, false, false, wx, sourceElev, wz, sourceMap, proj.NormalizedPoint,
                double.NaN, double.NaN, double.NaN, default,
                double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        }

        CameraRay ray = camera.Ray(proj.NormalizedPoint, aspect);
        if (!reliefField.TryPickRay(ray, out ReliefSurfaceHit hit))
        {
            return new ReliefRoundTripResult(
                label, true, false, wx, sourceElev, wz, sourceMap, proj.NormalizedPoint,
                double.NaN, double.NaN, double.NaN, default,
                double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        }

        CameraProjectionResult reproj = camera.Project(hit.MapPoint, aspect);
        double horizErr = double.Hypot(hit.WorldX - wx, hit.WorldZ - wz);
        double vertErr = Math.Abs(hit.WorldY - sourceElev);
        double screenErr = Vector2.Distance(reproj.NormalizedPoint, proj.NormalizedPoint);

        return new ReliefRoundTripResult(
            label,
            VisibleOnScreen: true,
            PickSucceeded: true,
            SourceWorldX: wx,
            SourceWorldY: sourceElev,
            SourceWorldZ: wz,
            SourceMapPoint: sourceMap,
            ScreenNormalized: proj.NormalizedPoint,
            PickedWorldX: hit.WorldX,
            PickedWorldY: hit.WorldY,
            PickedWorldZ: hit.WorldZ,
            PickedMapPoint: hit.MapPoint,
            HorizontalErrorMetres: horizErr,
            VerticalErrorMetres: vertErr,
            ScreenErrorNormalized: screenErr);
    }

    /// <summary>Projected screen position (bottom-left normalized 0..1) of the traveller's standing pawn, or null if off-screen.</summary>
    internal Vector2? GetTravellerScreenNormalized(double? aspectOverride = null)
    {
        double aspect = aspectOverride ?? camera.CurrentAspect();
        float lift = Math.Clamp(camera.Distance * 0.011f, 0.22f, 2.35f) * 1.65f + 0.35f;
        Vector3 mapPt = reliefField.WorldToMap(travellerWorldFeet.X, travellerWorldFeet.Z, lift);
        CameraProjectionResult proj = camera.Project(mapPt, aspect);
        return proj.InClip ? proj.NormalizedPoint : null;
    }

    /// <summary>Computes screen-projected labels for visible landmarks and bridges (used by the cartography UI overlay).</summary>
    internal ProjectedMapLabel[] GetProjectedLabels(double? aspectOverride = null)
    {
        double aspect = aspectOverride ?? camera.CurrentAspect();
        List<ProjectedMapLabel> labels = [];
        List<MapPoint> all = [];
        mapBook.Book.All(ChaosMapBook.ValleyMapId, all);

        bool showDistricts = camera.Distance <= 320f;
        bool showOutposts = camera.Distance <= 210f;
        bool showBridges = camera.Distance <= 145f;

        foreach (MapPoint pt in all)
        {
            bool show = pt.Kind switch
            {
                ChaosMapBook.KindStronghold or ChaosMapBook.KindTown or ChaosMapBook.KindPort => true,
                ChaosMapBook.KindDistrict => showDistricts,
                ChaosMapBook.KindOutpost => showOutposts,
                ChaosMapBook.KindBridge => showBridges || (pickedPlace?.PlaceId == pt.Id),
                _ => true,
            };
            if (!show) continue;

            float labelLift = pt.Kind switch
            {
                ChaosMapBook.KindStronghold or ChaosMapBook.KindTown or ChaosMapBook.KindPort => 1.15f,
                ChaosMapBook.KindDistrict => 0.85f,
                ChaosMapBook.KindBridge => 0.65f,
                _ => 0.55f,
            };
            Vector3 mapPt = reliefField.WorldToMap(pt.At.X, pt.At.Z, labelLift);
            CameraProjectionResult proj = camera.Project(mapPt, aspect);
            if (!proj.InClip) continue;

            labels.Add(new ProjectedMapLabel(
                pt.Id,
                pt.Name,
                pt.Kind,
                proj.NormalizedPoint.X,
                proj.NormalizedPoint.Y,
                pt.First,
                pickedPlace?.PlaceId == pt.Id));
        }
        return [.. labels];
    }

    internal void PublishScene()
    {
        if (!isOpen || !built || disposed) return;
        sceneDirty = false;
        snapshotBuffer.Clear();
        snapshotBuffer.AddRange(staticFacts);
        if (routeOverlayFacts.Count > 0)
            snapshotBuffer.AddRange(routeOverlayFacts);

        float dist = camera.Distance;
        // Gentle zoom-responsive scale: unmistakable at country scale, fine enough at street approach.
        float markerScale = Math.Clamp(dist * 0.0115f, 0.24f, 2.55f);

        // 1. Traveller token at exact walked world position & facing.
        Vector3 travBase = reliefField.WorldToMap(travellerWorldFeet.X, travellerWorldFeet.Z, liftMapUnits: 0.14f);
        Quaternion travRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -travellerYawRadians);
        snapshotBuffer.Add(new AppearanceFact(
            TravellerId, false, 0,
            new Transform(travBase, travRot, Vector3.One * (markerScale * 1.42f)),
            travellerLook, true, RenderLayer.Scene));

        // 2. Center pan reticle at camera focus.
        Vector3 focusPt = reliefField.WorldToMap(camera.FocusWorldX, camera.FocusWorldZ, liftMapUnits: 0.12f);
        snapshotBuffer.Add(new AppearanceFact(
            ReticleId, false, 0,
            new Transform(focusPt, Quaternion.Identity, Vector3.One * (markerScale * 0.85f)),
            reticleLook, true, RenderLayer.Scene));

        // 3. Picked destination / waypoint surveyor's pin + engraved ring (sits cleanly above road decks & terrain).
        if (pickedMapPoint is Vector3 pinPos)
        {
            Vector3 pinBase = pinPos + Vector3.UnitY * 0.24f;
            snapshotBuffer.Add(new AppearanceFact(
                PickedPinId, false, 0,
                new Transform(pinBase, Quaternion.Identity, Vector3.One * (markerScale * 1.32f)),
                pickedPinLook, true, RenderLayer.Scene));
            snapshotBuffer.Add(new AppearanceFact(
                PickedRingId, false, 0,
                new Transform(pinBase, Quaternion.Identity, Vector3.One * (markerScale * 1.50f)),
                pickedRingLook, true, RenderLayer.Scene));
        }

        // 4. Optional player-known visible/last-seen/reported/tracked movers (strictly from ReliefMapIntel / SightingRecord).
        for (int i = 0; i < currentIntel.KnownMovers.Count && i < 32; i++)
        {
            ReliefMapMover mover = currentIntel.KnownMovers[i];
            Vector3 mPos = reliefField.WorldToMap(mover.WorldX, mover.WorldZ, liftMapUnits: 0.10f);
            Quaternion mRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -mover.YawRadians);
            Appearance look = mover.InSightNow ? knownMoverLook : staleMoverLook;
            snapshotBuffer.Add(new AppearanceFact(
                KnownMoverIdBase + (ulong)i, false, 0,
                new Transform(mPos, mRot, Vector3.One * (markerScale * (mover.InSightNow ? 1.00f : 0.88f))),
                look, true, RenderLayer.Scene));
        }

        // 5. Optional geolocated dated reports (strictly from player knowledge).
        int reportIdx = 0;
        for (int i = 0; i < currentIntel.DatedReports.Count && reportIdx < 16; i++)
        {
            ReliefMapReport rep = currentIntel.DatedReports[i];
            if (rep.WorldX is not double rx || rep.WorldZ is not double rz) continue;
            Vector3 rPos = reliefField.WorldToMap(rx, rz, liftMapUnits: 0.11f);
            snapshotBuffer.Add(new AppearanceFact(
                ReportPinIdBase + (ulong)reportIdx++, false, 0,
                new Transform(rPos, Quaternion.Identity, Vector3.One * (markerScale * 0.85f)),
                reportPinLook, true, RenderLayer.Scene));
        }

        engine.Graphics.PublishSnapshot(snapshotBuffer.ToArray());
    }

    internal string DescribeState()
    {
        string pick = pickedPlace is { } p
            ? FormattableString.Invariant($"pick=\"{p.Name}\"({p.Kind})@({p.WorldX:F1},{p.WorldY:F1},{p.WorldZ:F1}) dist={p.DistanceText} {p.WindFromPlayer}")
            : "pick=none";
        string hover = hoveredTarget is { } h
            ? FormattableString.Invariant($"hover=\"{h.Name}\"({h.Kind},{h.DistanceText},{h.TravelTimeText},{h.KnowledgeAge})")
            : "hover=none";
        return FormattableString.Invariant(
            $"open={isOpen} seed={land.Seed} scale=\"{camera.ScaleName}\" span={camera.SpanMetres:F0}m follow={camera.FollowingTraveller} edgePan={camera.EdgePanEnabled} ")
            + FormattableString.Invariant(
            $"focus=({camera.FocusWorldX:F1},{camera.FocusWorldZ:F1}) cam=(dist={camera.Distance:F1}u/{camera.DistanceMetres:F0}m,yaw={camera.YawDegrees:F1},pitch={camera.PitchDegrees:F1}) ")
            + FormattableString.Invariant(
            $"traveller=({travellerWorldFeet.X:F1},{travellerWorldFeet.Y:F1},{travellerWorldFeet.Z:F1},yaw={travellerYawRadians * 180f / MathF.PI:F1}) {pick} {hover} reports={currentIntel.DatedReports.Count} movers={currentIntel.KnownMovers.Count}");
    }

    private MapPlace CurrentTravellerPlace() =>
        new(ChaosMapBook.ValleyMapId, travellerWorldFeet, travellerYawRadians);

    private SurveyedPlace SetPicked(double worldX, double worldZ, Vector3 mapPt, Vector2? screenNorm, string? explicitPlaceId, double aspect)
    {
        double elev = reliefField.SampleElevationMetres(worldX, worldZ);
        SurveyedPlace surveyed = mapBook.Survey(worldX, worldZ, elev, explicitPlaceId, CurrentTravellerPlace());
        if (explicitPlaceId is not null)
        {
            for (int i = 0; i < currentIntel.KnownMovers.Count; i++)
            {
                ReliefMapMover m = currentIntel.KnownMovers[i];
                if (string.Equals(m.Id, explicitPlaceId, StringComparison.OrdinalIgnoreCase))
                {
                    string kindLabel = m.SightingKind switch
                    {
                        "live" => "seen now",
                        "last_seen" => "last seen",
                        "report" => "report",
                        "trail" => "tracks",
                        _ => m.Kind,
                    };
                    surveyed = surveyed with
                    {
                        PlaceId = m.Id,
                        Name = m.Name,
                        Kind = kindLabel,
                        Detail = $"{m.Source} · {m.KnowledgeAge} — {m.Summary}",
                    };
                    break;
                }
            }
        }
        pickedPlace = surveyed;
        pickedMapPoint = mapPt;
        pickIsActiveDestination = false;
        selectedRouteOption = 0;
        hasExplicitRouteOption = false;
        if (screenNorm is Vector2 s)
            pickedScreenNormalized = s;
        else
        {
            CameraProjectionResult proj = camera.Project(mapPt, aspect);
            pickedScreenNormalized = proj.InClip ? proj.NormalizedPoint : null;
        }
        statusMessage = surveyed.DistanceFromPlayerMetres < 1.0
            ? $"Picked {surveyed.Name} (where you stand)."
            : $"Picked {surveyed.Name} — {surveyed.DistanceText} {surveyed.WindFromPlayer}.";
        statusIsDeparture = false;
        if (isOpen) PublishScene();
        return surveyed;
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        Material terrainMat = CreateVertexColorMaterial(roughness: 0.90f, flatShading: false);
        Material waterRibbonMat = CreateVertexColorMaterial(roughness: 0.34f, flatShading: false);
        Material structureMat = CreateVertexColorMaterial(roughness: 0.82f, flatShading: true);
        Material brassMat = CreateVertexColorMaterial(roughness: 0.42f, flatShading: true);
        routeOverlayMaterial = structureMat;

        // 1. 8×8 tiled 19th-century relief height mesh (512×512 = 16 m spacing).
        BuildTerrainTiles(terrainMat);

        // 2. Mahogany tabletop frame, dark slate drafting base, and compass rose medallion.
        BuildTableFrameAndCompass(structureMat, brassMat);

        // 3. Smooth 3D river ribbons from LandMap.Rivers.Reaches.
        BuildRivers(waterRibbonMat);

        // 4. Crisp 3D road ribbons (grain road, Winter Porte ferry road, district approaches).
        BuildRoads(structureMat);

        // 5. Miniature 3D arched stone bridges at all charted crossings (strictly static geography!).
        BuildChartedBridges(structureMat);

        // 6. Recognisable 3D architectural town, port, district, and outpost miniatures.
        BuildChartedTowns(structureMat);

        // 7. Dynamic markers (traveller pawn, pan reticle, picked pin & ring, future mover/report pins).
        travellerLook = BuildTravellerPawn(brassMat);
        reticleLook = BuildCrosshairRing(brassMat, ChaosReliefField.Srgb(0xE2C17A), innerR: 0.48f, outerR: 0.64f, height: 0.06f);
        pickedPinLook = BuildSurveyorPin(brassMat, ChaosReliefField.Srgb(0xC9382B), ChaosReliefField.Srgb(0xE5C57B));
        pickedRingLook = BuildCrosshairRing(brassMat, ChaosReliefField.Srgb(0xD8503C), innerR: 0.72f, outerR: 0.92f, height: 0.08f);
        knownMoverLook = BuildTravellerPawn(brassMat, primaryColor: ChaosReliefField.Srgb(0xE09C34));
        staleMoverLook = BuildTravellerPawn(brassMat, primaryColor: ChaosReliefField.Srgb(0x8C7E66));
        reportPinLook = BuildSurveyorPin(brassMat, ChaosReliefField.Srgb(0xD9C28B), ChaosReliefField.Srgb(0x5A4632));
    }

    private void BuildTerrainTiles(Material mat)
    {
        const int vertsPerTileSide = ChaosReliefField.TileCells + 1;
        const float cellMap = (float)(ChaosReliefField.CellSpacingMetres / ChaosReliefField.MapUnitMetres);
        ReadOnlySpan<float> heights = reliefField.MapHeights;
        ReadOnlySpan<Vector3> norms = reliefField.Normals;
        ReadOnlySpan<Color> cols = reliefField.Colors;

        ulong tileId = TerrainTileIdBase;
        for (int tz = 0; tz < ChaosReliefField.TilesPerSide; tz++)
        for (int tx = 0; tx < ChaosReliefField.TilesPerSide; tx++)
        {
            int vertCount = vertsPerTileSide * vertsPerTileSide;
            Vector3[] pos = new Vector3[vertCount];
            Vector3[] nrm = new Vector3[vertCount];
            Vector2[] uv = new Vector2[vertCount];
            Color[] col = new Color[vertCount];

            int gx0 = tx * ChaosReliefField.TileCells;
            int gz0 = tz * ChaosReliefField.TileCells;

            for (int lz = 0; lz < vertsPerTileSide; lz++)
            {
                int gz = gz0 + lz;
                float mz = -ChaosReliefField.HalfMap + gz * cellMap;
                int srcRow = gz * ChaosReliefField.GridVerts;
                int dstRow = lz * vertsPerTileSide;
                for (int lx = 0; lx < vertsPerTileSide; lx++)
                {
                    int gx = gx0 + lx;
                    int dst = dstRow + lx;
                    int src = srcRow + gx;
                    pos[dst] = new Vector3(-ChaosReliefField.HalfMap + gx * cellMap, heights[src], mz);
                    nrm[dst] = norms[src];
                    col[dst] = cols[src];
                }
            }

            uint[] indices = new uint[ChaosReliefField.TileCells * ChaosReliefField.TileCells * 6];
            int idx = 0;
            for (int lz = 0; lz < ChaosReliefField.TileCells; lz++)
            for (int lx = 0; lx < ChaosReliefField.TileCells; lx++)
            {
                uint i00 = (uint)(lz * vertsPerTileSide + lx);
                uint i10 = i00 + 1;
                uint i01 = i00 + (uint)vertsPerTileSide;
                uint i11 = i01 + 1;
                // Exact same triangulation as ChaosReliefField.SampleMapY / TestCell (wound up, CCW looking down +Y).
                indices[idx++] = i00;
                indices[idx++] = i01;
                indices[idx++] = i10;
                indices[idx++] = i10;
                indices[idx++] = i01;
                indices[idx++] = i11;
            }

            Appearance look = CreateStaticAppearance(pos, nrm, uv, col, indices, mat);
            staticFacts.Add(new AppearanceFact(tileId++, false, 0, IdentityTransform, look, true, RenderLayer.Scene));
        }
    }

    private void BuildTableFrameAndCompass(Material woodMat, Material brassMat)
    {
        float half = ChaosReliefField.HalfMap;
        float seaY = ChaosReliefField.MapOriginY + (float)(reliefField.SeaLevel * ChaosReliefField.VerticalScale);
        float baseFloor = seaY - 4.5f;
        float rimTop = seaY + 1.4f;
        float frameW = 7.5f;

        // Dark mahogany moulded relief-map frame enclosing the 256×256 country board.
        MeshBuilder frame = new();
        Color walnut = ChaosReliefField.Srgb(0x3B281B);
        Color darkWalnut = ChaosReliefField.Srgb(0x281B12);
        Color brass = ChaosReliefField.Srgb(0xC8A153);

        // Four sides of the bevelled wooden frame.
        frame.AddBox(new Vector3(0, (baseFloor + rimTop) * 0.5f, -half - frameW * 0.5f), new Vector3((half + frameW) * 2f, rimTop - baseFloor, frameW), walnut);
        frame.AddBox(new Vector3(0, (baseFloor + rimTop) * 0.5f, half + frameW * 0.5f), new Vector3((half + frameW) * 2f, rimTop - baseFloor, frameW), walnut);
        frame.AddBox(new Vector3(-half - frameW * 0.5f, (baseFloor + rimTop) * 0.5f, 0), new Vector3(frameW, rimTop - baseFloor, half * 2f), walnut);
        frame.AddBox(new Vector3(half + frameW * 0.5f, (baseFloor + rimTop) * 0.5f, 0), new Vector3(frameW, rimTop - baseFloor, half * 2f), walnut);

        // Inner dark trim ledge.
        float innerW = 1.1f;
        float innerTop = rimTop + 0.35f;
        frame.AddBox(new Vector3(0, innerTop - 0.3f, -half - innerW * 0.5f), new Vector3((half + innerW) * 2f, 0.6f, innerW), darkWalnut);
        frame.AddBox(new Vector3(0, innerTop - 0.3f, half + innerW * 0.5f), new Vector3((half + innerW) * 2f, 0.6f, innerW), darkWalnut);
        frame.AddBox(new Vector3(-half - innerW * 0.5f, innerTop - 0.3f, 0), new Vector3(innerW, 0.6f, half * 2f), darkWalnut);
        frame.AddBox(new Vector3(half + innerW * 0.5f, innerTop - 0.3f, 0), new Vector3(innerW, 0.6f, half * 2f), darkWalnut);

        // Brass corner brackets and cardinal degree ticks along the rim.
        foreach (float sx in (ReadOnlySpan<float>)[-1f, 1f])
        foreach (float sz in (ReadOnlySpan<float>)[-1f, 1f])
            frame.AddBox(new Vector3(sx * (half + frameW * 0.5f), rimTop + 0.16f, sz * (half + frameW * 0.5f)), new Vector3(frameW * 1.12f, 0.34f, frameW * 1.12f), brass);

        // North cardinal brass pointer embossed on the northern rim (-Z is North).
        frame.AddPyramid(new Vector3(0, rimTop + 0.15f, -half - frameW * 0.55f), 4.5f, 1.4f, 6.2f, brass);
        for (int tick = -3; tick <= 3; tick++)
        {
            if (tick == 0) continue;
            float offset = tick * 32f;
            frame.AddBox(new Vector3(offset, rimTop + 0.12f, -half - frameW * 0.5f), new Vector3(0.6f, 0.22f, 3.2f), brass);
            frame.AddBox(new Vector3(offset, rimTop + 0.12f, half + frameW * 0.5f), new Vector3(0.6f, 0.22f, 3.2f), brass);
            frame.AddBox(new Vector3(-half - frameW * 0.5f, rimTop + 0.12f, offset), new Vector3(3.2f, 0.22f, 0.6f), brass);
            frame.AddBox(new Vector3(half + frameW * 0.5f, rimTop + 0.12f, offset), new Vector3(3.2f, 0.22f, 0.6f), brass);
        }

        Appearance frameLook = CreateStaticAppearance(frame, woodMat);
        staticFacts.Add(new AppearanceFact(FrameObjectId, false, 0, IdentityTransform, frameLook, true, RenderLayer.Scene));

        // Large warm dark drafting table surface beneath the relief box.
        MeshBuilder table = new();
        table.AddBox(new Vector3(0, baseFloor - 1.5f, 0), new Vector3(1100f, 3.0f, 1100f), ChaosReliefField.Srgb(0x1E2226));
        Appearance tableLook = CreateStaticAppearance(table, woodMat);
        staticFacts.Add(new AppearanceFact(TableObjectId, false, 0, IdentityTransform, tableLook, true, RenderLayer.Scene));

        // Decorative engraved brass compass rose resting on the south-west bay sea corner.
        MeshBuilder rose = new();
        Vector3 rc = new(-half + 24f, seaY + 0.14f, half - 24f);
        rose.AddRing(rc, 9.2f, 10.2f, 0.16f, 32, brass);
        rose.AddRing(rc, 3.4f, 4.0f, 0.16f, 24, brass);
        // North (gold-crimson highlight), South, East, West needle arms.
        rose.AddBox(rc + new Vector3(0, 0.14f, -5.8f), new Vector3(1.5f, 0.20f, 11.4f), ChaosReliefField.Srgb(0xD8A84E));
        rose.AddBox(rc + new Vector3(0, 0.10f, 4.8f), new Vector3(1.1f, 0.16f, 9.2f), ChaosReliefField.Srgb(0x8C7444));
        rose.AddBox(rc + new Vector3(4.8f, 0.10f, 0), new Vector3(9.2f, 0.16f, 1.1f), ChaosReliefField.Srgb(0x8C7444));
        rose.AddBox(rc + new Vector3(-4.8f, 0.10f, 0), new Vector3(9.2f, 0.16f, 1.1f), ChaosReliefField.Srgb(0x8C7444));
        Appearance roseLook = CreateStaticAppearance(rose, brassMat);
        staticFacts.Add(new AppearanceFact(CompassRoseId, false, 0, IdentityTransform, roseLook, true, RenderLayer.Scene));
    }

    private void BuildRivers(Material riverMat)
    {
        MeshBuilder mb = new();
        Color riverCore = ChaosReliefField.Srgb(0x2F7496);
        Color riverBank = ChaosReliefField.Srgb(0x1C4B63);
        Color riverSkirt = ChaosReliefField.Srgb(0x1A3D4F);
        double sea = land.SeaLevel;

        foreach (RiverPoint[] reach in land.Map.Rivers.Reaches)
        {
            if (reach.Length < 2) continue;
            List<RiverSample> dense = DensifyRiver(reach, maxStepMetres: 6.0);
            for (int i = 0; i + 1 < dense.Count; i++)
            {
                RiverSample a = dense[i], b = dense[i + 1];
                double midX = 0.5 * (a.X + b.X), midZ = 0.5 * (a.Z + b.Z);
                if (reliefField.SampleElevationMetres(midX, midZ) <= sea + 0.05 && a.Surface <= sea + 0.05 && b.Surface <= sea + 0.05)
                    continue;

                // Exaggerate narrow brooks so rivers trace clearly like engraved Prussian-blue ink from country to approach scale.
                double hwA = Math.Max(a.HalfWidth * 1.55, 8.5);
                double hwB = Math.Max(b.HalfWidth * 1.55, 8.5);
                (Vector3 aL, Vector3 aR) = RibbonCross(dense, i, hwA, RiverLift);
                (Vector3 bL, Vector3 bR) = RibbonCross(dense, i + 1, hwB, RiverLift);
                mb.AddQuadUp(aL, aR, bR, bL, riverCore, riverBank);
                mb.AddSkirt(aL, bL, RiverSkirtDepth, riverSkirt);
                mb.AddSkirt(bR, aR, RiverSkirtDepth, riverSkirt);
            }
        }

        if (mb.IndexCount > 0)
        {
            Appearance look = CreateStaticAppearance(mb, riverMat);
            staticFacts.Add(new AppearanceFact(RiversObjectId, false, 0, IdentityTransform, look, true, RenderLayer.Scene));
        }
    }

    private void BuildRoads(Material roadMat)
    {
        // Primary grain road: strongest road on the map — bold amber-ochre causeway with deep espresso ink borders.
        if (land.PrimaryRoadPoints.Count >= 2)
        {
            MeshBuilder primary = new();
            AddRoadRibbon(primary, land.PrimaryRoadPoints, halfWidthMetres: 12.5, borderExtraMetres: 6.5, PrimaryRoadLift,
                ChaosReliefField.Srgb(0xE08C34), ChaosReliefField.Srgb(0x261408));
            if (primary.IndexCount > 0)
                staticFacts.Add(new AppearanceFact(PrimaryRoadId, false, 0, IdentityTransform, CreateStaticAppearance(primary, roadMat), true, RenderLayer.Scene));
        }

        // Winter Porte incoming ferry road: second-tier dark-cased valley trunk.
        if (land.WinterPorte.RoadPoints.Length >= 2)
        {
            MeshBuilder porte = new();
            AddRoadRibbon(porte, land.WinterPorte.RoadPoints, halfWidthMetres: 9.2, borderExtraMetres: 5.0, SecondaryRoadLift,
                ChaosReliefField.Srgb(0xC69252), ChaosReliefField.Srgb(0x301E10));
            if (porte.IndexCount > 0)
                staticFacts.Add(new AppearanceFact(PorteRoadId, false, 0, IdentityTransform, CreateStaticAppearance(porte, roadMat), true, RenderLayer.Scene));
        }

        // Valley district approach roads: clear dark-sepia ink borders so old roads stay crisp at Country scale.
        MeshBuilder districtRoads = new();
        Color trackFill = ChaosReliefField.Srgb(0xB68956);
        Color trackEdge = ChaosReliefField.Srgb(0x352314);
        foreach (ChaosTownSite dist in land.TownSites)
        {
            if (dist.Approach is not { Line.Count: >= 2 } approach) continue;
            Vector3[] pts = new Vector3[approach.Line.Count];
            for (int i = 0; i < approach.Line.Count; i++)
                pts[i] = new Vector3((float)approach.Line[i].X, (float)approach.Line[i].Height, (float)approach.Line[i].Z);
            AddRoadRibbon(districtRoads, pts, halfWidthMetres: 7.2, borderExtraMetres: 4.5, SecondaryRoadLift - 0.012f, trackFill, trackEdge);
        }
        if (districtRoads.IndexCount > 0)
            staticFacts.Add(new AppearanceFact(DistrictRoadsId, false, 0, IdentityTransform, CreateStaticAppearance(districtRoads, roadMat), true, RenderLayer.Scene));

        // Earned secondary country byways and outpost lanes: finer warm brown than main roads, with crisp dark-umber casing so they are easy to spot from far out.
        MeshBuilder secondaryRoads = new();
        Color bywayFill = ChaosReliefField.Srgb(0xA68158);
        Color bywayEdge = ChaosReliefField.Srgb(0x3E2B1A);
        foreach (ChaosSecondaryRoad sec in land.SecondaryRoads)
        {
            if (sec.Road.Line.Count < 2) continue;
            Vector3[] pts = new Vector3[sec.Road.Line.Count];
            for (int i = 0; i < sec.Road.Line.Count; i++)
                pts[i] = new Vector3((float)sec.Road.Line[i].X, (float)sec.Road.Line[i].Height, (float)sec.Road.Line[i].Z);
            AddRoadRibbon(secondaryRoads, pts, halfWidthMetres: 5.4, borderExtraMetres: 3.6, SecondaryRoadLift - 0.020f, bywayFill, bywayEdge);
        }
        if (secondaryRoads.IndexCount > 0)
            staticFacts.Add(new AppearanceFact(SecondaryRoadsId, false, 0, IdentityTransform, CreateStaticAppearance(secondaryRoads, roadMat), true, RenderLayer.Scene));
    }

    private void AddDashedDivergentRoadRibbon(
        MeshBuilder mb,
        IReadOnlyList<Vector3> pts,
        IReadOnlyList<Vector3>? primary,
        double halfWidthMetres,
        double borderExtraMetres,
        float lift,
        Color centerColor,
        Color borderColor,
        double divergeThresholdMetres,
        double dashMetres,
        double gapMetres)
    {
        List<Vector3> dense = DensifyRoad(pts, maxStepMetres: 7.0);
        double thresholdSq = divergeThresholdMetres * divergeThresholdMetres;
        double period = dashMetres + gapMetres;
        double along = 0.0;

        for (int i = 0; i + 1 < dense.Count; i++)
        {
            Vector3 a = dense[i], b = dense[i + 1];
            double segLen = double.Hypot((double)b.X - a.X, (double)b.Z - a.Z);
            double midAlong = along + segLen * 0.5;
            along += segLen;

            if (primary is { Count: >= 2 })
            {
                double mx = 0.5 * ((double)a.X + b.X), mz = 0.5 * ((double)a.Z + b.Z);
                if (DistanceSqToPolyline2D(mx, mz, primary) <= thresholdSq)
                    continue;
            }
            if (midAlong % period >= dashMetres)
                continue;

            (Vector3 bAL, Vector3 bAR, Vector3 cAL, Vector3 cAR) = RoadSection(dense, i, halfWidthMetres, borderExtraMetres, lift);
            (Vector3 bBL, Vector3 bBR, Vector3 cBL, Vector3 cBR) = RoadSection(dense, i + 1, halfWidthMetres, borderExtraMetres, lift);
            mb.AddQuadUp(bAL, bAR, bBR, bBL, borderColor, borderColor);
            mb.AddSkirt(bAL, bBL, RoadSkirtDepth, borderColor);
            mb.AddSkirt(bBR, bAR, RoadSkirtDepth, borderColor);
            mb.AddQuadUp(cAL, cAR, cBR, cBL, centerColor, centerColor);
        }
    }

    private static double DistanceSqToPolyline2D(double x, double z, IReadOnlyList<Vector3> pts)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            double ax = pts[i].X, az = pts[i].Z, bx = pts[i + 1].X, bz = pts[i + 1].Z;
            double dx = bx - ax, dz = bz - az, lenSq = dx * dx + dz * dz;
            double t = lenSq > 1e-6 ? Math.Clamp(((x - ax) * dx + (z - az) * dz) / lenSq, 0.0, 1.0) : 0.0;
            double px = ax + dx * t - x, pz = az + dz * t - z;
            double dSq = px * px + pz * pz;
            if (dSq < best) best = dSq;
        }
        return best;
    }

    private void AddRoadRibbon(MeshBuilder mb, IReadOnlyList<Vector3> pts, double halfWidthMetres, double borderExtraMetres, float lift, Color centerColor, Color borderColor)
    {
        List<Vector3> dense = DensifyRoad(pts, maxStepMetres: 7.0);
        for (int i = 0; i + 1 < dense.Count; i++)
        {
            // Compute border and road crown from ONE shared section topY so the warm ochre crown always sits above its sepia casing even on steep cross-slopes.
            (Vector3 bAL, Vector3 bAR, Vector3 cAL, Vector3 cAR) = RoadSection(dense, i, halfWidthMetres, borderExtraMetres, lift);
            (Vector3 bBL, Vector3 bBR, Vector3 cBL, Vector3 cBR) = RoadSection(dense, i + 1, halfWidthMetres, borderExtraMetres, lift);
            mb.AddQuadUp(bAL, bAR, bBR, bBL, borderColor, borderColor);
            mb.AddSkirt(bAL, bBL, RoadSkirtDepth, borderColor);
            mb.AddSkirt(bBR, bAR, RoadSkirtDepth, borderColor);
            mb.AddQuadUp(cAL, cAR, cBR, cBL, centerColor, centerColor);
        }
    }

    private void BuildChartedBridges(Material mat)
    {
        MeshBuilder mb = new();
        Color stoneArch = ChaosReliefField.Srgb(0xA69C8C);
        Color parapet = ChaosReliefField.Srgb(0x6D6356);
        Color roadDeck = ChaosReliefField.Srgb(0xD2AF78);

        foreach (ChartedBridge b in mapBook.Bridges)
        {
            Vector3 center = reliefField.WorldToMap(b.WorldX, b.WorldZ, BridgeLift);
            float spanUnits = Math.Clamp((float)(b.SpanMetres / ChaosReliefField.MapUnitMetres) * 1.45f, 0.72f, 2.8f);
            float widthUnits = b.IsPrimaryGrainCrossing ? 0.56f : 0.44f;
            float yaw = b.DirectionYawRadians;

            // Arched stone bridge deck + raised stone parapets + flanking bank abutments.
            mb.AddRotatedBox(center + Vector3.UnitY * 0.04f, new Vector3(widthUnits, 0.14f, spanUnits), yaw, roadDeck);
            mb.AddRotatedBox(center + RotateY(new Vector3(-widthUnits * 0.52f, 0.15f, 0f), yaw), new Vector3(0.11f, 0.22f, spanUnits * 1.06f), yaw, parapet);
            mb.AddRotatedBox(center + RotateY(new Vector3(widthUnits * 0.52f, 0.15f, 0f), yaw), new Vector3(0.11f, 0.22f, spanUnits * 1.06f), yaw, parapet);
            mb.AddRotatedBox(center + RotateY(new Vector3(0f, -0.04f, -spanUnits * 0.46f), yaw), new Vector3(widthUnits * 1.45f, 0.26f, 0.26f), yaw, stoneArch);
            mb.AddRotatedBox(center + RotateY(new Vector3(0f, -0.04f, spanUnits * 0.46f), yaw), new Vector3(widthUnits * 1.45f, 0.26f, 0.26f), yaw, stoneArch);
        }

        if (mb.IndexCount > 0)
            staticFacts.Add(new AppearanceFact(BridgesObjectId, false, 0, IdentityTransform, CreateStaticAppearance(mb, mat), true, RenderLayer.Scene));
    }

    private void BuildChartedTowns(Material mat)
    {
        MeshBuilder mb = new();

        Color stoneWall = ChaosReliefField.Srgb(0x9E9689);
        Color darkStone = ChaosReliefField.Srgb(0x6D675E);
        Color plaster = ChaosReliefField.Srgb(0xD8CCB5);
        Color slateRoof = ChaosReliefField.Srgb(0x47525E);
        Color clayRoof = ChaosReliefField.Srgb(0x9E4B39);
        Color timber = ChaosReliefField.Srgb(0x6C4D31);
        Color brassAccent = ChaosReliefField.Srgb(0xC69F4E);

        // 1. REDGATE — walled Crown garrison stronghold rotated by RedgateQuarterTurns.
        {
            Vector3 rg = reliefField.WorldToMap(land.Redgate.X, land.Redgate.Z, liftMapUnits: 0.06f);
            float yaw = land.RedgateQuarterTurns * (MathF.PI * 0.5f);
            // Exaggerated slightly (~1.8× footprint) so the walled square reads clearly from country overview AND sits accurately at Redgate.
            float halfW = 1.25f;
            float wallH = 0.46f;
            float wallT = 0.20f;

            // Stone plinth.
            mb.AddRotatedBox(rg + Vector3.UnitY * 0.05f, new Vector3(halfW * 2.1f, 0.12f, halfW * 2.1f), yaw, darkStone);
            // North, South, East walls + split West wall leaving the real West Gate opening facing the grain road.
            mb.AddRotatedBox(rg + RotateY(new Vector3(0, wallH * 0.5f, -halfW), yaw), new Vector3(halfW * 2f, wallH, wallT), yaw, stoneWall);
            mb.AddRotatedBox(rg + RotateY(new Vector3(0, wallH * 0.5f, halfW), yaw), new Vector3(halfW * 2f, wallH, wallT), yaw, stoneWall);
            mb.AddRotatedBox(rg + RotateY(new Vector3(halfW, wallH * 0.5f, 0), yaw), new Vector3(wallT, wallH, halfW * 2f), yaw, stoneWall);
            mb.AddRotatedBox(rg + RotateY(new Vector3(-halfW, wallH * 0.5f, -halfW * 0.62f), yaw), new Vector3(wallT, wallH, halfW * 0.76f), yaw, stoneWall);
            mb.AddRotatedBox(rg + RotateY(new Vector3(-halfW, wallH * 0.5f, halfW * 0.62f), yaw), new Vector3(wallT, wallH, halfW * 0.76f), yaw, stoneWall);
            // West Gate lintel & gatehouse turrets.
            mb.AddRotatedBox(rg + RotateY(new Vector3(-halfW, wallH * 1.15f, 0), yaw), new Vector3(0.32f, 0.24f, 0.72f), yaw, darkStone);

            // Four corner bastion towers.
            foreach (float sx in (ReadOnlySpan<float>)[-halfW, halfW])
            foreach (float sz in (ReadOnlySpan<float>)[-halfW, halfW])
            {
                mb.AddRotatedBox(rg + RotateY(new Vector3(sx, wallH * 0.72f, sz), yaw), new Vector3(0.38f, wallH * 1.44f, 0.38f), yaw, stoneWall);
                mb.AddPyramid(rg + RotateY(new Vector3(sx, wallH * 1.44f, sz), yaw), 0.44f, 0.32f, 0.44f, clayRoof);
            }

            // Granary barn inside east half & Watchhouse keep inside north-west corner.
            mb.AddRotatedBox(rg + RotateY(new Vector3(0.55f, 0.28f, -0.25f), yaw), new Vector3(0.62f, 0.48f, 0.85f), yaw, plaster);
            mb.AddPyramid(rg + RotateY(new Vector3(0.55f, 0.52f, -0.25f), yaw), 0.70f, 0.34f, 0.92f, clayRoof);
            mb.AddRotatedBox(rg + RotateY(new Vector3(-0.45f, 0.42f, 0.48f), yaw), new Vector3(0.46f, 0.76f, 0.46f), yaw, darkStone);
            mb.AddPyramid(rg + RotateY(new Vector3(-0.45f, 0.80f, 0.48f), yaw), 0.54f, 0.36f, 0.54f, slateRoof);
        }

        // 2. NORTHBANK — Guild river depot town rotated by NorthbankQuarterTurns.
        {
            Vector3 nb = reliefField.WorldToMap(land.Northbank.X, land.Northbank.Z, liftMapUnits: 0.06f);
            float yaw = land.NorthbankQuarterTurns * (MathF.PI * 0.5f);
            mb.AddRotatedBox(nb + Vector3.UnitY * 0.05f, new Vector3(2.1f, 0.12f, 1.85f), yaw, darkStone);
            // Main Guild grain warehouse + slate pitched roof.
            mb.AddRotatedBox(nb + RotateY(new Vector3(-0.32f, 0.30f, -0.20f), yaw), new Vector3(0.95f, 0.50f, 0.70f), yaw, plaster);
            mb.AddPyramid(nb + RotateY(new Vector3(-0.32f, 0.55f, -0.20f), yaw), 1.05f, 0.36f, 0.78f, slateRoof);
            // Factor's counting house + clock spire.
            mb.AddRotatedBox(nb + RotateY(new Vector3(0.55f, 0.36f, 0.10f), yaw), new Vector3(0.58f, 0.62f, 0.56f), yaw, plaster);
            mb.AddPyramid(nb + RotateY(new Vector3(0.55f, 0.67f, 0.10f), yaw), 0.66f, 0.42f, 0.64f, clayRoof);
            // Timber wharf & South Arch.
            mb.AddRotatedBox(nb + RotateY(new Vector3(0.0f, 0.14f, -0.82f), yaw), new Vector3(1.45f, 0.16f, 0.34f), yaw, timber);
            mb.AddRotatedBox(nb + RotateY(new Vector3(0.0f, 0.34f, 0.78f), yaw), new Vector3(0.95f, 0.42f, 0.22f), yaw, stoneWall);
        }

        // 3. WINTER PORTE — terraced 3-row harbour town with real footprint + seaward ferry pier!
        {
            ChaosPorteSite p = land.WinterPorte;
            float w = MathF.Max(2.5f, (float)(p.Columns * p.Side / ChaosReliefField.MapUnitMetres));
            float rowD = MathF.Max(0.85f, (float)(p.Side / ChaosReliefField.MapUnitMetres));
            double midX = p.AnchorX;

            for (int r = 0; r < p.Rows; r++)
            {
                double rowZ = p.OriginZ + (r + 0.5) * p.Side;
                Vector3 rowPos = reliefField.WorldToMap(midX, rowZ, liftMapUnits: 0.06f);
                float tierBoost = r * 0.14f;
                // Stepped stone terrace platform.
                mb.AddBox(rowPos + Vector3.UnitY * (0.08f + tierBoost * 0.5f), new Vector3(w * 1.08f, 0.18f + tierBoost, rowD * 1.02f), darkStone);

                // Three miniature gabled townhouses per terrace row (leaving central High Steps avenue visible).
                float[] cols = [-w * 0.34f, 0f, w * 0.34f];
                for (int c = 0; c < cols.Length; c++)
                {
                    if (c == 1 && r == 1)
                    {
                        // Silk Market pavilion in the middle terrace.
                        mb.AddBox(rowPos + new Vector3(0, 0.28f + tierBoost, 0), new Vector3(0.62f, 0.34f, 0.56f), plaster);
                        mb.AddPyramid(rowPos + new Vector3(0, 0.45f + tierBoost, 0), 0.72f, 0.28f, 0.66f, brassAccent);
                        continue;
                    }
                    float bh = (0.36f + (r == 2 ? 0.10f : 0f) + (c == 1 ? 0.08f : 0f));
                    Color roof = (r + c) % 2 == 0 ? slateRoof : clayRoof;
                    mb.AddBox(rowPos + new Vector3(cols[c], 0.16f + tierBoost + bh * 0.5f, 0), new Vector3(0.66f, bh, 0.58f), plaster);
                    mb.AddPyramid(rowPos + new Vector3(cols[c], 0.16f + tierBoost + bh, 0), 0.74f, 0.30f, 0.66f, roof);
                }
            }

            // South Gate wall facing the incoming ferry road.
            Vector3 gatePos = reliefField.WorldToMap(p.GateWorld.X, p.GateWorld.Z, liftMapUnits: 0.10f);
            mb.AddBox(gatePos + Vector3.UnitY * 0.28f, new Vector3(w * 1.08f, 0.44f, 0.22f), stoneWall);
            mb.AddBox(gatePos + new Vector3(-0.34f, 0.46f, 0), new Vector3(0.28f, 0.58f, 0.32f), darkStone);
            mb.AddBox(gatePos + new Vector3(0.34f, 0.46f, 0), new Vector3(0.28f, 0.58f, 0.32f), darkStone);

            // Seaward wooden ferry pier jutting north into the harbour bay (-Z from NorthEdgeZ).
            Vector3 pierBase = reliefField.WorldToMap(p.AnchorX, p.NorthEdgeZ - 20.0, liftMapUnits: 0.08f);
            mb.AddBox(pierBase + Vector3.UnitY * 0.08f, new Vector3(0.38f, 0.14f, 1.65f), timber);
            mb.AddBox(pierBase + new Vector3(0, 0.16f, -0.78f), new Vector3(0.75f, 0.18f, 0.38f), timber);
        }

        // 4. EIGHT VALLEY DISTRICTS — placed at their exact ChaosTownSite footprints with distinct silhouettes.
        foreach (ChaosTownSite dist in land.TownSites)
        {
            double cx = dist.Origin.X + dist.Width * 0.5;
            double cz = dist.Origin.Z + dist.Depth * 0.5;
            Vector3 pos = reliefField.WorldToMap(cx, cz, liftMapUnits: 0.06f);
            float dw = MathF.Max(1.85f, (float)(dist.Width / ChaosReliefField.MapUnitMetres));
            float dd = MathF.Max(1.05f, (float)(dist.Depth / ChaosReliefField.MapUnitMetres));
            Color roofColor = DistrictRoofColor(dist.Set);

            mb.AddBox(pos + Vector3.UnitY * 0.07f, new Vector3(dw * 1.05f, 0.16f, dd * 1.05f), darkStone);
            int houses = Math.Max(2, dist.Rows + 1);
            for (int h = 0; h < houses; h++)
            {
                float frac = houses > 1 ? (float)h / (houses - 1) - 0.5f : 0f;
                float ox = frac * dw * 0.62f;
                float oz = (h % 2 == 0 ? -0.18f : 0.18f) * dd;
                float bh = dist.Set is "heights" or "celestial" ? 0.52f : 0.38f;
                mb.AddBox(pos + new Vector3(ox, 0.14f + bh * 0.5f, oz), new Vector3(0.56f, bh, 0.50f), plaster);
                mb.AddPyramid(pos + new Vector3(ox, 0.14f + bh, oz), 0.64f, 0.28f, 0.58f, roofColor);
            }
            // Signature silhouette accent per notable district.
            if (dist.Set is "heights" or "celestial")
            {
                mb.AddBox(pos + new Vector3(0, 0.55f, 0), new Vector3(0.36f, 0.90f, 0.36f), stoneWall);
                mb.AddPyramid(pos + new Vector3(0, 1.0f, 0), 0.44f, 0.42f, 0.44f, brassAccent);
            }
            else if (dist.Set == "utilitarian")
            {
                mb.AddBox(pos + new Vector3(0, 0.34f, 0), new Vector3(dw * 0.85f, 0.36f, 0.44f), darkStone);
            }
        }

        // 5. FOUR OUTPOSTS — compact clustered stone cottages + watch spire.
        foreach (ChaosSite site in land.Sites)
        {
            if (site.Kind != ChaosSiteKind.Outpost) continue;
            Vector3 op = reliefField.WorldToMap(site.X, site.Z, liftMapUnits: 0.06f);
            mb.AddBox(op + Vector3.UnitY * 0.05f, new Vector3(1.25f, 0.12f, 1.25f), darkStone);
            mb.AddBox(op + new Vector3(-0.24f, 0.25f, -0.16f), new Vector3(0.46f, 0.38f, 0.42f), plaster);
            mb.AddPyramid(op + new Vector3(-0.24f, 0.44f, -0.16f), 0.54f, 0.24f, 0.50f, clayRoof);
            mb.AddBox(op + new Vector3(0.28f, 0.34f, 0.20f), new Vector3(0.34f, 0.56f, 0.34f), stoneWall);
            mb.AddPyramid(op + new Vector3(0.28f, 0.62f, 0.20f), 0.40f, 0.26f, 0.40f, slateRoof);
        }

        if (mb.IndexCount > 0)
            staticFacts.Add(new AppearanceFact(TownsObjectId, false, 0, IdentityTransform, CreateStaticAppearance(mb, mat), true, RenderLayer.Scene));
    }

    private static Color DistrictRoofColor(string set) => set switch
    {
        "heights" => ChaosReliefField.Srgb(0xA64B38),
        "still_current" => ChaosReliefField.Srgb(0x49666F),
        "colonial" => ChaosReliefField.Srgb(0x526A78),
        "necromancers" => ChaosReliefField.Srgb(0x3D6A54),
        "utilitarian" => ChaosReliefField.Srgb(0x50555B),
        "celestial" => ChaosReliefField.Srgb(0x4A5B82),
        "long_caravan" => ChaosReliefField.Srgb(0xB8894A),
        "rural" => ChaosReliefField.Srgb(0x9C593B),
        _ => ChaosReliefField.Srgb(0x6D5A48),
    };

    private Appearance BuildTravellerPawn(Material mat, Color? primaryColor = null)
    {
        MeshBuilder mb = new();
        Color body = primaryColor ?? ChaosReliefField.Srgb(0xC9362A);
        Color ivory = ChaosReliefField.Srgb(0xF6EFE0);
        Color brass = ChaosReliefField.Srgb(0xE0B85A);
        Color baseRim = ChaosReliefField.Srgb(0x2D2219);

        // Tall scarlet-and-brass 19th-century tabletop traveller figurine + bold forward directional prow (-Z = yaw 0).
        mb.AddRing(Vector3.Zero, 0.14f, 0.68f, 0.16f, 20, baseRim);
        mb.AddRing(new Vector3(0, 0.14f, 0), 0.06f, 0.52f, 0.18f, 20, brass);
        mb.AddBox(new Vector3(0, 0.72f, 0), new Vector3(0.40f, 0.96f, 0.40f), body);
        mb.AddBox(new Vector3(0, 1.24f, 0), new Vector3(0.46f, 0.14f, 0.46f), brass);
        mb.AddPyramid(new Vector3(0, 1.31f, 0), 0.44f, 0.48f, 0.44f, ivory);
        // Directional prow chevron facing -Z (north at yaw 0).
        mb.AddBox(new Vector3(0, 0.24f, -0.68f), new Vector3(0.28f, 0.20f, 0.62f), brass);
        mb.AddPyramid(new Vector3(0, 0.24f, -1.10f), 0.42f, 0.22f, 0.36f, ivory);
        return CreateStaticAppearance(mb, mat);
    }

    private Appearance BuildSurveyorPin(Material mat, Color headColor, Color shaftColor)
    {
        MeshBuilder mb = new();
        // Slender brass shaft + faceted crimson/enamel pinhead hovering cleanly above exact ground point.
        mb.AddBox(new Vector3(0, 0.85f, 0), new Vector3(0.14f, 1.70f, 0.14f), shaftColor);
        mb.AddBox(new Vector3(0, 1.85f, 0), new Vector3(0.56f, 0.56f, 0.56f), headColor);
        mb.AddPyramid(new Vector3(0, 2.13f, 0), 0.58f, 0.35f, 0.58f, headColor);
        return CreateStaticAppearance(mb, mat);
    }

    private Appearance BuildCrosshairRing(Material mat, Color color, float innerR, float outerR, float height)
    {
        MeshBuilder mb = new();
        mb.AddRing(Vector3.Zero, innerR, outerR, height, 28, color);
        return CreateStaticAppearance(mb, mat);
    }

    private readonly record struct RiverSample(double X, double Z, double Surface, double HalfWidth);

    private (Vector3 Left, Vector3 Right) RibbonCross(List<RiverSample> pts, int i, double halfWidthMetres, float lift)
    {
        RiverSample prev = pts[Math.Max(0, i - 1)], next = pts[Math.Min(pts.Count - 1, i + 1)], at = pts[i];
        double tx = next.X - prev.X, tz = next.Z - prev.Z;
        double len = Math.Max(double.Hypot(tx, tz), 1e-6);
        double sx = -tz / len * halfWidthMetres, sz = tx / len * halfWidthMetres;
        double lx = at.X + sx, lz = at.Z + sz;
        double rx = at.X - sx, rz = at.Z - sz;
        float topY = MathF.Max(reliefField.SampleMapY(at.X, at.Z), MathF.Max(reliefField.SampleMapY(lx, lz), reliefField.SampleMapY(rx, rz))) + lift;
        return (
            new Vector3((float)(lx / ChaosReliefField.MapUnitMetres), topY, (float)(lz / ChaosReliefField.MapUnitMetres)),
            new Vector3((float)(rx / ChaosReliefField.MapUnitMetres), topY, (float)(rz / ChaosReliefField.MapUnitMetres)));
    }

    private (Vector3 BorderL, Vector3 BorderR, Vector3 CenterL, Vector3 CenterR) RoadSection(
        List<Vector3> pts, int i, double halfWidthMetres, double borderExtraMetres, float lift)
    {
        Vector3 prev = pts[Math.Max(0, i - 1)], next = pts[Math.Min(pts.Count - 1, i + 1)], at = pts[i];
        double tx = next.X - prev.X, tz = next.Z - prev.Z;
        double len = Math.Max(double.Hypot(tx, tz), 1e-6);
        double nx = -tz / len, nz = tx / len;
        double outerHalf = halfWidthMetres + borderExtraMetres;
        double blx = at.X + nx * outerHalf, blz = at.Z + nz * outerHalf;
        double brx = at.X - nx * outerHalf, brz = at.Z - nz * outerHalf;
        double clx = at.X + nx * halfWidthMetres, clz = at.Z + nz * halfWidthMetres;
        double crx = at.X - nx * halfWidthMetres, crz = at.Z - nz * halfWidthMetres;

        float crownY = MathF.Max(
            reliefField.SampleMapY(at.X, at.Z),
            MathF.Max(reliefField.SampleMapY(blx, blz), reliefField.SampleMapY(brx, brz))) + lift;
        float borderY = crownY - 0.032f;

        return (
            new Vector3((float)(blx / ChaosReliefField.MapUnitMetres), borderY, (float)(blz / ChaosReliefField.MapUnitMetres)),
            new Vector3((float)(brx / ChaosReliefField.MapUnitMetres), borderY, (float)(brz / ChaosReliefField.MapUnitMetres)),
            new Vector3((float)(clx / ChaosReliefField.MapUnitMetres), crownY, (float)(clz / ChaosReliefField.MapUnitMetres)),
            new Vector3((float)(crx / ChaosReliefField.MapUnitMetres), crownY, (float)(crz / ChaosReliefField.MapUnitMetres)));
    }

    private static List<RiverSample> DensifyRiver(RiverPoint[] reach, double maxStepMetres)
    {
        List<RiverSample> result = [new(reach[0].X, reach[0].Z, reach[0].Surface, reach[0].HalfWidth)];
        for (int i = 1; i < reach.Length; i++)
        {
            RiverSample a = result[^1];
            RiverPoint b = reach[i];
            double dist = double.Hypot(b.X - a.X, b.Z - a.Z);
            if (dist < 2.0 && i < reach.Length - 1) continue;
            int steps = Math.Max(1, (int)Math.Ceiling(dist / maxStepMetres));
            for (int s = 1; s <= steps; s++)
            {
                double t = (double)s / steps;
                result.Add(new RiverSample(
                    a.X + (b.X - a.X) * t,
                    a.Z + (b.Z - a.Z) * t,
                    a.Surface + (b.Surface - a.Surface) * t,
                    a.HalfWidth + (b.HalfWidth - a.HalfWidth) * t));
            }
        }
        return result;
    }

    private static List<Vector3> DensifyRoad(IReadOnlyList<Vector3> pts, double maxStepMetres)
    {
        List<Vector3> result = [pts[0]];
        for (int i = 1; i < pts.Count; i++)
        {
            Vector3 a = result[^1];
            Vector3 b = pts[i];
            double dist = double.Hypot(b.X - a.X, b.Z - a.Z);
            if (dist < 2.5 && i < pts.Count - 1) continue;
            int steps = Math.Max(1, (int)Math.Ceiling(dist / maxStepMetres));
            for (int s = 1; s <= steps; s++)
                result.Add(Vector3.Lerp(a, b, (float)s / steps));
        }
        return result;
    }

    private static Vector3 RotateY(Vector3 v, float yawRadians)
    {
        (float s, float c) = MathF.SinCos(yawRadians);
        return new Vector3(v.X * c - v.Z * s, v.Y, v.X * s + v.Z * c);
    }

    private Material CreateVertexColorMaterial(float roughness, bool flatShading) =>
        Keep(engine.Graphics.CreateMaterial(
            new MaterialRequest(new Color(1, 1, 1, 1), default, roughness, new Color(1, 1, 1, 1), Vector3.Zero, 0f, false) with
            {
                FlatShading = flatShading,
            }));

    private Appearance CreateStaticAppearance(MeshBuilder mb, Material mat) =>
        CreateStaticAppearance(mb.Positions.ToArray(), mb.Normals.ToArray(), mb.Uvs.ToArray(), mb.Colors.ToArray(), mb.Indices.ToArray(), mat);

    private Appearance CreateStaticAppearance(Vector3[] pos, Vector3[] nrm, Vector2[] uv, Color[] col, uint[] idx, Material mat)
    {
        MeshResource mesh = Keep(engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
            pos, nrm, uv, col, idx,
            new MeshGroup[] { new(0, 0, (uint)idx.Length) },
            new MeshMaterialBinding[] { new(0, mat) })));
        return Keep(engine.Graphics.CreateMeshAppearance(mesh));
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (isOpen)
        {
            isOpen = false;
            engine.Graphics.PublishSnapshot([]);
        }
        camera.Dispose();
        ClearRouteOverlayResources();
        for (int i = owned.Count - 1; i >= 0; i--)
            owned[i].Dispose();
        owned.Clear();
        staticFacts.Clear();
    }

    /// <summary>Compact procedural mesh accumulator for tabletop map geometry (boxes, pyramids, rings, ribbons).</summary>
    private sealed class MeshBuilder
    {
        internal List<Vector3> Positions { get; } = [];
        internal List<Vector3> Normals { get; } = [];
        internal List<Vector2> Uvs { get; } = [];
        internal List<Color> Colors { get; } = [];
        internal List<uint> Indices { get; } = [];
        internal int IndexCount => Indices.Count;

        internal void AddQuadUp(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color innerColor, Color edgeColor)
        {
            uint start = (uint)Positions.Count;
            Vector3 n = Vector3.Cross(b - a, c - a);
            Vector3 normal = n.LengthSquared() > 1e-10f ? Vector3.Normalize(n) : Vector3.UnitY;
            if (normal.Y < 0f) normal = -normal;

            Positions.Add(a); Normals.Add(normal); Uvs.Add(Vector2.Zero); Colors.Add(edgeColor);
            Positions.Add(b); Normals.Add(normal); Uvs.Add(Vector2.Zero); Colors.Add(innerColor);
            Positions.Add(c); Normals.Add(normal); Uvs.Add(Vector2.Zero); Colors.Add(innerColor);
            Positions.Add(d); Normals.Add(normal); Uvs.Add(Vector2.Zero); Colors.Add(edgeColor);

            AddTriUp(start, start + 1, start + 2);
            AddTriUp(start, start + 2, start + 3);
        }

        internal void AddSkirt(Vector3 topA, Vector3 topB, float depth, Color color)
        {
            Vector3 botA = topA - Vector3.UnitY * depth;
            Vector3 botB = topB - Vector3.UnitY * depth;
            Vector3 edge = topB - topA;
            Vector3 outN = new(edge.Z, 0.25f, -edge.X);
            outN = outN.LengthSquared() > 1e-8f ? Vector3.Normalize(outN) : Vector3.UnitX;
            uint s = (uint)Positions.Count;
            AddVert(topA, outN, color);
            AddVert(topB, outN, color);
            AddVert(botB, outN, color);
            AddVert(botA, outN, color);
            Indices.Add(s); Indices.Add(s + 1); Indices.Add(s + 2);
            Indices.Add(s); Indices.Add(s + 2); Indices.Add(s + 3);
            // Back side as well so banked skirts stay solid from every orbit angle.
            uint b = (uint)Positions.Count;
            AddVert(topB, -outN, color);
            AddVert(topA, -outN, color);
            AddVert(botA, -outN, color);
            AddVert(botB, -outN, color);
            Indices.Add(b); Indices.Add(b + 1); Indices.Add(b + 2);
            Indices.Add(b); Indices.Add(b + 2); Indices.Add(b + 3);
        }

        internal void AddBox(Vector3 center, Vector3 size, Color color) =>
            AddRotatedBox(center, size, 0f, color);

        internal void AddRotatedBox(Vector3 center, Vector3 size, float yawRadians, Color color)
        {
            Vector3 h = size * 0.5f;
            ReadOnlySpan<(Vector3 N, Vector3 A, Vector3 B, Vector3 C, Vector3 D)> faces =
            [
                ( Vector3.UnitY, new(-h.X,  h.Y, -h.Z), new(-h.X,  h.Y,  h.Z), new( h.X,  h.Y,  h.Z), new( h.X,  h.Y, -h.Z)),
                (-Vector3.UnitY, new(-h.X, -h.Y,  h.Z), new(-h.X, -h.Y, -h.Z), new( h.X, -h.Y, -h.Z), new( h.X, -h.Y,  h.Z)),
                ( Vector3.UnitX, new( h.X, -h.Y, -h.Z), new( h.X,  h.Y, -h.Z), new( h.X,  h.Y,  h.Z), new( h.X, -h.Y,  h.Z)),
                (-Vector3.UnitX, new(-h.X, -h.Y,  h.Z), new(-h.X,  h.Y,  h.Z), new(-h.X,  h.Y, -h.Z), new(-h.X, -h.Y, -h.Z)),
                ( Vector3.UnitZ, new(-h.X, -h.Y,  h.Z), new( h.X, -h.Y,  h.Z), new( h.X,  h.Y,  h.Z), new(-h.X,  h.Y,  h.Z)),
                (-Vector3.UnitZ, new( h.X, -h.Y, -h.Z), new(-h.X, -h.Y, -h.Z), new(-h.X,  h.Y, -h.Z), new( h.X,  h.Y, -h.Z)),
            ];

            foreach ((Vector3 n, Vector3 a, Vector3 b, Vector3 c, Vector3 d) in faces)
            {
                Vector3 rn = RotateY(n, yawRadians);
                uint s = (uint)Positions.Count;
                AddVert(center + RotateY(a, yawRadians), rn, color);
                AddVert(center + RotateY(b, yawRadians), rn, color);
                AddVert(center + RotateY(c, yawRadians), rn, color);
                AddVert(center + RotateY(d, yawRadians), rn, color);
                Indices.Add(s); Indices.Add(s + 1); Indices.Add(s + 2);
                Indices.Add(s); Indices.Add(s + 2); Indices.Add(s + 3);
            }
        }

        internal void AddPyramid(Vector3 baseCenter, float widthX, float heightY, float depthZ, Color color)
        {
            float hx = widthX * 0.5f, hz = depthZ * 0.5f;
            Vector3 apex = baseCenter + Vector3.UnitY * heightY;
            Vector3 p0 = baseCenter + new Vector3(-hx, 0, -hz);
            Vector3 p1 = baseCenter + new Vector3(hx, 0, -hz);
            Vector3 p2 = baseCenter + new Vector3(hx, 0, hz);
            Vector3 p3 = baseCenter + new Vector3(-hx, 0, hz);

            AddFaceTri(p0, apex, p1, color);
            AddFaceTri(p1, apex, p2, color);
            AddFaceTri(p2, apex, p3, color);
            AddFaceTri(p3, apex, p0, color);
        }

        internal void AddRing(Vector3 center, float innerR, float outerR, float height, int segments, Color color)
        {
            float topY = center.Y + height;
            float botY = center.Y;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * (MathF.Tau / segments);
                float a1 = (i + 1) * (MathF.Tau / segments);
                (float s0, float c0) = MathF.SinCos(a0);
                (float s1, float c1) = MathF.SinCos(a1);

                Vector3 i0 = new(center.X + c0 * innerR, topY, center.Z + s0 * innerR);
                Vector3 o0 = new(center.X + c0 * outerR, topY, center.Z + s0 * outerR);
                Vector3 o1 = new(center.X + c1 * outerR, topY, center.Z + s1 * outerR);
                Vector3 i1 = new(center.X + c1 * innerR, topY, center.Z + s1 * innerR);
                AddQuadUp(i0, o0, o1, i1, color, color);

                // Outer rim skirt (outward CCW).
                Vector3 ob0 = new(o0.X, botY, o0.Z);
                Vector3 ob1 = new(o1.X, botY, o1.Z);
                Vector3 outN = Vector3.Normalize(new Vector3(c0 + c1, 0f, s0 + s1));
                uint s = (uint)Positions.Count;
                AddVert(o0, outN, color);
                AddVert(o1, outN, color);
                AddVert(ob1, outN, color);
                AddVert(ob0, outN, color);
                Indices.Add(s); Indices.Add(s + 1); Indices.Add(s + 2);
                Indices.Add(s); Indices.Add(s + 2); Indices.Add(s + 3);
            }
        }

        private void AddFaceTri(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            Vector3 normal = n.LengthSquared() > 1e-10f ? Vector3.Normalize(n) : Vector3.UnitY;
            uint s = (uint)Positions.Count;
            AddVert(a, normal, color);
            AddVert(b, normal, color);
            AddVert(c, normal, color);
            Indices.Add(s); Indices.Add(s + 1); Indices.Add(s + 2);
        }

        private void AddTriUp(uint a, uint b, uint c)
        {
            Vector3 cross = Vector3.Cross(Positions[(int)b] - Positions[(int)a], Positions[(int)c] - Positions[(int)a]);
            if (cross.Y >= 0f)
            {
                Indices.Add(a); Indices.Add(b); Indices.Add(c);
            }
            else
            {
                Indices.Add(a); Indices.Add(c); Indices.Add(b);
            }
        }

        private void AddVert(Vector3 p, Vector3 n, Color c)
        {
            Positions.Add(p);
            Normals.Add(n);
            Uvs.Add(Vector2.Zero);
            Colors.Add(c);
        }
    }
}
