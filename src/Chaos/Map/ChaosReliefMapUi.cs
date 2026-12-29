using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Presentation;

namespace Chaos.Map;

/// <summary>
/// Writes the Chaos relief map HUD projection facts for <c>ui/relief-map.ts</c> and reads button/label
/// actions back through the typed <c>chaos.map</c> (<c>chaos.map.v1</c>) Engine input intent.
/// </summary>
internal sealed class ChaosReliefMapUi
{
    internal static UiIntent Intent { get; } = new("chaos.map", "chaos.map.v1");

    internal uint Write(UiValueBuilder values, ChaosReliefMap? map, string clockText)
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
                ("way", values.String(p.RelativeWayFromPlayer)));
        }
        else
        {
            pickedValue = values.Null();
        }

        ReliefMapIntel intel = map.Intel;
        uint[] reports = new uint[intel.DatedReports.Count];
        for (int i = 0; i < intel.DatedReports.Count; i++)
        {
            ReliefMapReport r = intel.DatedReports[i];
            reports[i] = values.Object(
                ("source", values.String(r.Source)),
                ("observedAt", values.String(r.ObservedAt)),
                ("learnedAt", values.String(r.LearnedAt)),
                ("summary", values.String(r.Summary)));
        }

        uint[] movers = new uint[intel.KnownMovers.Count];
        for (int i = 0; i < intel.KnownMovers.Count; i++)
        {
            ReliefMapMover m = intel.KnownMovers[i];
            movers[i] = values.Object(
                ("id", values.String(m.Id)),
                ("name", values.String(m.Name)),
                ("kind", values.String(m.Kind)),
                ("summary", values.String(m.Summary)));
        }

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
            ("travellerX", values.Number(Math.Round(map.TravellerWorldFeet.X, 1))),
            ("travellerZ", values.Number(Math.Round(map.TravellerWorldFeet.Z, 1))),
            ("travellerScreen", travellerScreenValue),
            ("weather", values.String(intel.LocalWeather)),
            ("status", values.String(map.StatusMessage)),
            ("picked", pickedValue),
            ("labels", values.Array(labelArray)),
            ("reports", values.Array(reports)),
            ("movers", values.Array(movers)),
            ("controls", values.String("Drag / WASD / L-Stick: Pan  ·  Right-Drag / Q-E / R-F / R-Stick: Orbit & Tilt  ·  Wheel / Z-X / Triggers: Zoom  ·  Click / Space / A: Pick  ·  C / Y: Recenter  ·  M / Esc / B: Fold map")));
    }

    internal bool TryHandle(ChaosReliefMap? map, in ProductInputEvent input, out bool closeRequested)
    {
        closeRequested = false;
        if (!Intent.TryRead(input, ReliefMapJson.Default.ReliefMapRequest, out ReliefMapRequest? req))
            return false;
        if (map is not { IsOpen: true }) return true;

        switch (req.Act)
        {
            case "close":
                closeRequested = true;
                return true;
            case "back":
                if (map.PickedPlace is not null) map.ClearPick();
                else closeRequested = true;
                return true;
            case "recenter":
                map.RecenterOnTraveller();
                return true;
            case "zoom":
                map.Camera.ZoomBySteps(Math.Clamp(req.Steps, -6, 6));
                map.PublishScene();
                return true;
            case "preset":
                if (req.Id == "country")
                {
                    map.Camera.Recenter(0, 0, ChaosReliefCamera.CountryDistance, 0f, -62f);
                    map.PublishScene();
                }
                else if (req.Id == "approach")
                {
                    map.Camera.ZoomToDistance(ChaosReliefCamera.ApproachDistance);
                    map.PublishScene();
                }
                return true;
            case "pick":
                if (!string.IsNullOrWhiteSpace(req.Id))
                    map.TryPickNamed(req.Id, focusCamera: req.Focus, out _);
                return true;
            case "clear":
                map.ClearPick();
                return true;
            default:
                return true;
        }
    }
}

internal sealed record ReliefMapRequest(string Act, string? Id = null, int Steps = 0, bool Focus = false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReliefMapRequest))]
internal sealed partial class ReliefMapJson : JsonSerializerContext;
