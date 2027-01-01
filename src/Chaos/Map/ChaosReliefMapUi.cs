using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;

namespace Chaos.Map;

/// <summary>
/// Writes the unified Chaos relief-map HUD projection facts (camera state, hover tooltip, route choices,
/// active trip controls, and controller focus state) for <c>ui/relief-map.ts</c> and reads UI/button
/// actions back through the typed <c>chaos.map</c> (<c>chaos.map.v1</c>) Engine input intent.
/// </summary>
internal sealed class ChaosReliefMapUi
{
    private readonly record struct QuickEndpointCacheKey(
        bool IsOnValley,
        string Place,
        long FeetX,
        long FeetZ,
        long ClockDeci,
        int PaceMilli,
        int BeliefVersion,
        long LandEditVersion,
        string? SignpostRefusal,
        bool FieldReady,
        ChaosTravelMode TravelMode,
        int WeatherRevision);

    private QuickEndpointCacheKey? cachedQuickKey;
    private int cachedQuickSurveyPct = -1;
    private GrainRoadPreview? cachedNbQuick;
    private GrainRoadPreview? cachedRgQuick;

    internal static UiIntent Intent { get; } = new("chaos.map", "chaos.map.v1");

    /// <summary>Currently focused map HUD button id for controller D-pad navigation, or null when focus rests on the map reticle.</summary>
    internal string? FocusedActionId { get; private set; }

    internal void ClearFocus()
    {
        FocusedActionId = null;
        cachedQuickKey = null;
        cachedNbQuick = null;
        cachedRgQuick = null;
    }

    /// <summary>Builds the ordered list of focusable travel/map action button IDs available in the current state.</summary>
    internal List<string> AvailableFocusActions(
        ChaosWorld world,
        ChaosReliefMap map,
        GrainRoadPreview? pickedPreview,
        GrainRoadPreview? quickNorthbank = null,
        GrainRoadPreview? quickRedgate = null)
    {
        List<string> list = [];
        if (world.Travel.IsActive)
        {
            if (world.Travel.IsSteppingDown) return list;
            if (world.Meetings.Offer is { } offer)
            {
                list.Add("meet");
                if (!offer.Forced) list.Add("pass");
            }
            if (pickedPreview is { CanSetOut: true })
            {
                if (!map.PickIsActiveDestination) list.Add("set-out");
                if (pickedPreview.OptionCount > 1) list.Add("route-next");
            }
            if (world.Meetings.Offer is null)
            {
                if (world.Travel.Phase is TravelPhase.Moving or TravelPhase.Waiting) list.Add("halt");
                else if (!world.Travel.HasArrived) list.Add("resume");
            }
            list.Add("wait");
            list.Add("reverse");
            list.Add("speed:1");
            list.Add("speed:4");
            list.Add("speed:16");
            list.Add("speed:60");
            if (world.Meetings.Offer is null) list.Add("step-down");
            list.Add("pick-center");
            return list;
        }

        if (pickedPreview is { CanSetOut: true })
        {
            list.Add("set-out");
            if (pickedPreview.OptionCount > 1) list.Add("route-next");
        }

        GrainRoadPreview toNb = quickNorthbank ?? PlanQuickEndpoint(world, "northbank");
        if (toNb.CanSetOut) list.Add("go-northbank");
        GrainRoadPreview toRg = quickRedgate ?? PlanQuickEndpoint(world, "redgate");
        if (toRg.CanSetOut) list.Add("go-redgate");
        list.Add("pick-center");
        if (map.PickedPlace is not null) list.Add("clear");
        list.Add("close");
        return list;
    }

    internal (GrainRoadPreview? Northbank, GrainRoadPreview? Redgate) GetCachedQuickEndpoints(ChaosWorld world)
    {
        if (world.Travel.IsActive) return (null, null);
        Vector3 feet = world.PlayerValleyWorldFeet();
        QuickEndpointCacheKey key = new(
            world.IsOnValley,
            world.PlayerSpot.Place,
            (long)Math.Round(feet.X * 100.0),
            (long)Math.Round(feet.Z * 100.0),
            (long)Math.Round(world.Clock.Now * 10.0),
            (int)Math.Round(world.Clock.Pace * 1000.0),
            world.TravelRules.BeliefVersion,
            world.Land.EditVersion,
            world.SignpostTravelRefusal(),
            world.IsFieldPreparationReady,
            world.TravelRules.TravelMode,
            world.WeatherRevision);
        bool preparingStale = (cachedNbQuick?.IsFieldPreparing == true || cachedRgQuick?.IsFieldPreparing == true)
            && cachedQuickSurveyPct != world.FieldPreparationPercent;
        if (cachedQuickKey is { } existing && existing == key && !preparingStale)
            return (cachedNbQuick, cachedRgQuick);
        cachedQuickKey = key;
        cachedQuickSurveyPct = world.FieldPreparationPercent;
        cachedNbQuick = PlanQuickEndpoint(world, "northbank");
        cachedRgQuick = PlanQuickEndpoint(world, "redgate");
        return (cachedNbQuick, cachedRgQuick);
    }

    internal static GrainRoadPreview PlanQuickEndpoint(ChaosWorld world, string targetQuery)
    {
        // Try built roads first so opening the relief map on a road never forces synchronous field-grid preparation
        // just to populate quick-departure buttons; fall back to across-country walking (non-blocking) when off-road or road-blocked.
        GrainRoadPreview roadOnly = world.TravelRules.PlanGrainRoadTrip(targetQuery: targetQuery, allowField: false);
        if ((roadOnly.CanSetOut && !roadOnly.HasKnownBlocker)
            || roadOnly.Refusal == ChaosNoticing.ChasedRefusal
            || (roadOnly.Refusal is not null && roadOnly.Refusal.StartsWith("Already at ", StringComparison.Ordinal)))
            return roadOnly;
        return world.TravelRules.PlanGrainRoadTrip(targetQuery: targetQuery, allowField: true, allowSyncFieldPrepare: false);
    }

    internal bool MoveFocus(ChaosWorld world, ChaosReliefMap map, GrainRoadPreview? pickedPreview, int delta)
    {
        if (delta == 0) return false;
        List<string> actions = AvailableFocusActions(world, map, pickedPreview);
        if (actions.Count == 0)
        {
            FocusedActionId = null;
            return false;
        }
        int cur = FocusedActionId is null ? -1 : actions.IndexOf(FocusedActionId);
        int next = cur < 0
            ? (delta > 0 ? 0 : actions.Count - 1)
            : (cur + delta % actions.Count + actions.Count) % actions.Count;
        FocusedActionId = actions[next];
        return true;
    }

    internal void ValidateFocus(
        ChaosWorld world,
        ChaosReliefMap map,
        GrainRoadPreview? pickedPreview,
        GrainRoadPreview? quickNorthbank = null,
        GrainRoadPreview? quickRedgate = null)
    {
        if (FocusedActionId is null) return;
        List<string> actions = AvailableFocusActions(world, map, pickedPreview, quickNorthbank, quickRedgate);
        if (!actions.Contains(FocusedActionId))
            FocusedActionId = null;
    }

    internal uint Write(
        UiValueBuilder values,
        ChaosReliefMap? map,
        ChaosWorld world,
        string clockText,
        string weatherName,
        string noticeText)
    {
        if (map is not { IsOpen: true })
            return values.Null();

        ChaosReliefCamera cam = map.Camera;
        ProjectedMapLabel[] labels = map.GetProjectedLabels();
        uint[] labelArray = new uint[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            ProjectedMapLabel l = labels[i];
            labelArray[i] = values.Object(
                ("id", values.String(l.Id)),
                ("name", values.String(l.Name)),
                ("kind", values.String(l.Kind)),
                ("x", values.Number(l.ScreenX)),
                ("y", values.Number(l.ScreenY)),
                ("priority", values.Boolean(l.Priority)),
                ("picked", values.Boolean(l.IsPicked)));
        }

        (GrainRoadPreview? nbQuick, GrainRoadPreview? rgQuick) = GetCachedQuickEndpoints(world);
        GrainRoadPreview? pickedPreview = PreviewForPicked(world, map);
        SyncRouteOverlay(world, map, pickedPreview);
        ValidateFocus(world, map, pickedPreview, nbQuick, rgQuick);

        uint pickedValue;
        if (map.PickedPlace is { } p)
        {
            Vector3 mapPt = map.PickedMapPoint ?? map.Field.WorldToMap(p.WorldX, p.WorldZ);
            pickedValue = values.Object(
                ("id", p.PlaceId is null ? values.Null() : values.String(p.PlaceId)),
                ("name", values.String(p.Name)),
                ("kind", values.String(p.Kind)),
                ("detail", values.String(p.Detail)),
                ("worldX", values.Number(Math.Round(p.WorldX, 1))),
                ("worldY", values.Number(Math.Round(p.WorldY, 1))),
                ("worldZ", values.Number(Math.Round(p.WorldZ, 1))),
                ("mapX", values.Number(Math.Round(mapPt.X, 3))),
                ("mapY", values.Number(Math.Round(mapPt.Y, 3))),
                ("mapZ", values.Number(Math.Round(mapPt.Z, 3))),
                ("distance", values.String(p.DistanceText)),
                ("wind", values.String(p.WindFromPlayer)),
                ("way", values.String(p.RelativeWayFromPlayer)),
                ("activeDestination", values.Boolean(map.PickIsActiveDestination)),
                ("preview", WritePreview(values, pickedPreview, world.Travel.IsActive)));
        }
        else
        {
            pickedValue = values.Null();
        }

        uint hoverValue = map.HoveredTarget is { } h
            ? values.Object(
                ("name", values.String(h.Name)),
                ("kind", values.String(h.Kind)),
                ("distance", values.String(h.DistanceText)),
                ("travelTime", values.String(h.TravelTimeText)),
                ("knowledgeAge", values.String(h.KnowledgeAge)),
                ("canReach", values.Boolean(h.CanReach)),
                ("x", values.Number(h.ScreenX)),
                ("y", values.Number(h.ScreenY)))
            : values.Null();

        TravelViewSummary? travelSummary = world.TravelRules.ReadSummary(clockText, weatherName, noticeText);
        string controlsLine = BuildControlsLine(travelSummary, pickedPreview);
        uint travelValue = travelSummary is not null
            ? ChaosTravelUi.WriteSummary(values, travelSummary, controlsLine)
            : values.Null();

        ReliefMapIntel intel = map.Intel;
        uint[] reports = new uint[intel.DatedReports.Count];
        for (int i = 0; i < intel.DatedReports.Count; i++)
        {
            ReliefMapReport r = intel.DatedReports[i];
            reports[i] = values.Object(
                ("source", values.String(r.Source)),
                ("observedAt", values.String(r.ObservedAt)),
                ("learnedAt", values.String(r.LearnedAt)),
                ("summary", values.String(r.Summary)),
                ("knowledgeAge", values.String(r.KnowledgeAge)));
        }

        uint[] movers = new uint[intel.KnownMovers.Count];
        bool canEscortWagon = false;
        for (int i = 0; i < intel.KnownMovers.Count; i++)
        {
            ReliefMapMover m = intel.KnownMovers[i];
            if (m.Id == ChaosMap.GrainWagonId && m.InSightNow) canEscortWagon = true;
            movers[i] = values.Object(
                ("id", values.String(m.Id)),
                ("name", values.String(m.Name)),
                ("kind", values.String(m.Kind)),
                ("summary", values.String(m.Summary)),
                ("knowledgeAge", values.String(m.KnowledgeAge)),
                ("inSightNow", values.Boolean(m.InSightNow)),
                ("sightingKind", values.String(m.SightingKind)),
                ("source", values.String(m.Source)),
                ("observedAt", values.String(m.ObservedAt)),
                ("learnedAt", values.String(m.LearnedAt)),
                ("uncertaintyMetres", values.Number(Math.Round(m.UncertaintyMetres, 1))),
                ("escorting", values.Boolean(m.Escorting)));
        }

        uint lostTrailValue = intel.LostTrail is { } lost
            ? values.Object(
                ("id", values.String(lost.Id)),
                ("name", values.String(lost.Name)),
                ("place", values.String(lost.Place)),
                ("checkedAt", values.String(lost.CheckedAt)),
                ("summary", values.String(lost.Summary)))
            : values.Null();

        Vector2? travScreen = map.GetTravellerScreenNormalized();
        uint travellerScreenValue = travScreen is Vector2 ts
            ? values.Object(("x", values.Number(ts.X)), ("y", values.Number(ts.Y)))
            : values.Null();

        return values.Object(
            ("title", values.String(string.Format(CultureInfo.InvariantCulture, "The Valley · Seed {0}", map.Seed))),
            ("clock", values.String(clockText)),
            ("scale", values.String(cam.ScaleName)),
            ("spanMetres", values.Number(Math.Round(cam.SpanMetres))),
            ("yawDegrees", values.Number(Math.Round(cam.YawDegrees, 1))),
            ("pitchDegrees", values.Number(Math.Round(cam.PitchDegrees, 1))),
            ("focusX", values.Number(Math.Round(cam.FocusWorldX, 1))),
            ("focusZ", values.Number(Math.Round(cam.FocusWorldZ, 1))),
            ("followingTraveller", values.Boolean(cam.FollowingTraveller)),
            ("edgePanEnabled", values.Boolean(cam.EdgePanEnabled)),
            ("travelMode", values.String(world.TravelRules.TravelMode == ChaosTravelMode.Wagon ? "wagon" : "foot")),
            ("travelModeLabel", values.String(world.TravelRules.TravelModeLabel)),
            ("canToggleTravelMode", values.Boolean(world.TravelRules.CanSwitchTravelMode)),
            ("fieldSurveyPercent", values.Number(world.FieldPreparationPercent)),
            ("travellerX", values.Number(Math.Round(map.TravellerWorldFeet.X, 1))),
            ("travellerZ", values.Number(Math.Round(map.TravellerWorldFeet.Z, 1))),
            ("travellerScreen", travellerScreenValue),
            ("weather", values.String(intel.LocalWeather)),
            ("status", values.String(map.StatusMessage)),
            ("picked", pickedValue),
            ("hover", hoverValue),
            ("travel", travelValue),
            ("quickNorthbank", WritePreview(values, nbQuick, world.Travel.IsActive)),
            ("quickRedgate", WritePreview(values, rgQuick, world.Travel.IsActive)),
            ("focusedAction", FocusedActionId is null ? values.Null() : values.String(FocusedActionId)),
            ("labels", values.Array(labelArray)),
            ("reports", values.Array(reports)),
            ("movers", values.Array(movers)),
            ("lostTrail", lostTrailValue),
            ("canEscortWagon", values.Boolean(canEscortWagon)),
            ("escortingWagon", values.Boolean(world.WagonTrail.EscortingWagon)),
            ("controls", values.String(controlsLine)));
    }

    internal static GrainRoadPreview? PreviewForPicked(ChaosWorld world, ChaosReliefMap map)
    {
        if (map.PickedPlace is not { } p) return null;
        string? query = string.Equals(p.PlaceId, ChaosMap.GrainWagonId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(p.PlaceId, ChaosMap.RoadBandId, StringComparison.OrdinalIgnoreCase)
            ? null
            : p.PlaceId;
        GrainRoadPreview preview = world.TravelRules.PlanGrainRoadTrip(
            targetQuery: query,
            targetWorldX: p.WorldX,
            targetWorldZ: p.WorldZ,
            targetLabel: p.Name,
            selectedOption: map.SelectedRouteOption,
            allowSyncFieldPrepare: false);
        if (!map.HasExplicitRouteOption && preview.CanSetOut)
        {
            int fastest = preview.FastestEligibleOptionIndex();
            if (fastest != preview.SelectedOptionIndex)
                preview = preview.WithSelectedOption(fastest);
        }
        return preview;
    }

    internal static void SyncRouteOverlay(ChaosWorld world, ChaosReliefMap map, GrainRoadPreview? pickedPreview)
    {
        bool changed;
        if (pickedPreview is { CanSetOut: true, Options: { Count: > 0 } opts })
        {
            int sel = Math.Clamp(pickedPreview.SelectedOptionIndex, 0, opts.Count - 1);
            Vector3[] primary = opts[sel].Waypoints;
            List<Vector3[]>? alts = opts.Count > 1 ? [] : null;
            if (alts is not null)
            {
                for (int i = 0; i < opts.Count; i++)
                    if (i != sel && opts[i].Waypoints.Length >= 2)
                        alts.Add(opts[i].Waypoints);
            }
            changed = map.SetRouteOverlay(primary, alts);
        }
        else if (world.Travel.IsActive)
        {
            Vector3[] active = ChaosTravelRules.SampleActiveRemainingWaypoints(world.Travel);
            changed = map.SetRouteOverlay(active.Length >= 2 ? active : null, null);
        }
        else
        {
            changed = map.SetRouteOverlay(null, null);
        }
        if (changed && map.IsOpen) map.PublishScene();
    }

    private static uint WritePreview(UiValueBuilder values, GrainRoadPreview? p, bool isReroute)
    {
        if (p is null) return values.Null();
        string stretchText = p.CanSetOut
            ? string.Create(CultureInfo.InvariantCulture,
                $"{p.OriginLabel} → {p.DestinationLabel} · {p.StretchMetres:0} m · ~{ChaosTravelRules.FormatDuration(p.ExpectedWorldSeconds)}")
            : "";
        string actionLabel = isReroute ? "Go here [Enter]" : "Set out [Enter]";
        uint[] optionsArray = [];
        if (p.Options is { Count: > 0 } opts)
        {
            optionsArray = new uint[opts.Count];
            for (int i = 0; i < opts.Count; i++)
            {
                RoadRouteOption o = opts[i];
                string optStretch = string.Create(CultureInfo.InvariantCulture,
                    $"{o.DistanceMetres:0} m · ~{ChaosTravelRules.FormatDuration(o.ExpectedWorldSeconds)}");
                optionsArray[i] = values.Object(
                    ("index", values.Number(o.Index)),
                    ("label", values.String(o.Label)),
                    ("summary", values.String(o.Summary)),
                    ("distanceMetres", values.Number(Math.Round(o.DistanceMetres, 1))),
                    ("expectedSeconds", values.Number(Math.Round(o.ExpectedWorldSeconds, 3))),
                    ("stretchText", values.String(optStretch)),
                    ("selected", values.Boolean(i == p.SelectedOptionIndex)),
                    ("hasKnownBlocker", values.Boolean(o.HasKnownBlocker)),
                    ("isFieldRoute", values.Boolean(o.IsFieldRoute)),
                    ("weatherNote", o.WeatherNote is null ? values.Null() : values.String(o.WeatherNote)),
                    ("costSummary", string.IsNullOrEmpty(o.CostSummary) ? values.Null() : values.String(o.CostSummary)));
            }
        }
        return values.Object(
            ("onGrainRoad", values.Boolean(p.OnGrainRoad)),
            ("isFieldRoute", values.Boolean(p.IsFieldRoute)),
            ("canSetOut", values.Boolean(p.CanSetOut)),
            ("hasKnownBlocker", values.Boolean(p.HasKnownBlocker)),
            ("refusal", p.Refusal is null ? values.Null() : values.String(p.Refusal)),
            ("knownBlockNotice", p.KnownBlockNotice is null ? values.Null() : values.String(p.KnownBlockNotice)),
            ("origin", values.String(p.OriginLabel)),
            ("destination", values.String(p.DestinationLabel)),
            ("direction", values.String(p.Direction == RoadDirection.Forward ? "forward" : "backward")),
            ("fromMetres", values.Number(Math.Round(p.FromMetres, 1))),
            ("toMetres", values.Number(Math.Round(p.ToMetres, 1))),
            ("approachMetres", values.Number(Math.Round(p.ApproachMetres, 1))),
            ("stretchMetres", values.Number(Math.Round(p.StretchMetres, 1))),
            ("expectedSeconds", values.Number(Math.Round(p.ExpectedWorldSeconds, 3))),
            ("stretchText", values.String(stretchText)),
            ("routeSummary", p.RouteSummary is null ? values.Null() : values.String(p.RouteSummary)),
            ("weatherNote", p.WeatherNote is null ? values.Null() : values.String(p.WeatherNote)),
            ("costSummary", string.IsNullOrEmpty(p.CostSummary) ? values.Null() : values.String(p.CostSummary)),
            ("travelMode", values.String(p.TravelMode == ChaosTravelMode.Wagon ? "wagon" : "foot")),
            ("selectedOption", values.Number(p.SelectedOptionIndex)),
            ("options", values.Array(optionsArray)),
            ("actionLabel", values.String(actionLabel)));
    }

    private static string BuildControlsLine(TravelViewSummary? travel, GrainRoadPreview? preview)
    {
        if (travel is not null)
        {
            if (travel.SteppingDown)
                return "Loading ground — world time held.";
            if (travel.HasMeetingOffer)
                return "Enter meet convoy  ·  Space pass and go on  ·  T wait  ·  U turn back  ·  C follow  ·  D-pad focus  ·  F5/F9 save/load";
            if (travel.Arrived)
                return "L / Stand here to enter  ·  Left-click / A go elsewhere  ·  U turn back  ·  C follow  ·  N north  ·  F5/F9 save/load";
            if (travel.Phase == "moving")
                return "Left-click / A change course  ·  Space pause  ·  1-4 speed  ·  Right/Mid drag orbit  ·  N north  ·  C follow  ·  T wait  ·  U turn back  ·  L stand here";
            if (travel.Phase == "waiting")
                return "Left-click / A go elsewhere  ·  Space pause  ·  T stop waiting  ·  1-4 speed  ·  U turn back  ·  L stand here  ·  C follow";
            return preview is { CanSetOut: true }
                ? "Left-click / A go elsewhere  ·  Space resume  ·  Enter go to pin  ·  1-4 speed  ·  T wait  ·  U turn back  ·  L stand here  ·  C follow"
                : "Left-click / A go elsewhere  ·  Space resume  ·  1-4 speed  ·  T wait  ·  U turn back  ·  L stand here  ·  C follow  ·  N north";
        }
        return "Left-click / A go at once  ·  WASD / left-drag / edge pan  ·  Wheel zoom  ·  Right/Mid drag or Q-E orbit  ·  N north  ·  C recenter  ·  M / Esc fold map";
    }

    internal bool TryReadRequest(in ProductInputEvent input, out ReliefMapRequest? request) =>
        Intent.TryRead(input, ReliefMapJson.Default.ReliefMapRequest, out request);
}

internal sealed record ReliefMapRequest(
    string Act,
    string? Id = null,
    int Steps = 0,
    bool Focus = false,
    double? Playback = null,
    int? OptionIndex = null,
    float? X = null,
    float? Y = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReliefMapRequest))]
internal sealed partial class ReliefMapJson : JsonSerializerContext;
