using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Chaos.Land;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;

namespace Chaos.World;

/// <summary>
/// Chaos's <see cref="ITravelRules"/> for <see cref="RoadTravel"/> along <see cref="ChaosValleyLayout.TravelGrainRoad"/>,
/// plus dynamic road crater discovery (both ways) and human-readable status formatting.
/// Never leaks unseen bridge breaks or unseen craters before the traveller approaches them.
/// </summary>
internal sealed class ChaosTravelRules(ChaosWorld world) : ITravelRules
{
    private const double Hair = 0.001;
    private const double EdgeTolerance = 0.002;
    private const double CoarseCraterStep = 0.5;

    private long craterCacheVersion = -1;
    private readonly List<(double Start, double End)> craterIntervals = [];

    /// <summary>How many times the traveller reached the end of the road on this world instance.</summary>
    internal int ArrivalsCount { get; private set; }

    /// <summary>How many times the traveller completed stepping down into live play.</summary>
    internal int SteppedDownCount { get; private set; }

    /// <summary>Most recent road-travel event summary (block, crater, arrival, step-down, or landing failure).</summary>
    internal string LastEvent { get; private set; } = "";

    public string MovingDoing => ChaosLiving.Travelling;
    public string WaitingDoing => "waiting-on-road";
    public string StepDownWhy => "travel-step-down";

    public bool MayPass(RoadCourse course, Gate gate, double moment)
    {
        if (gate.Name == ChaosMap.WestGateOutsideId)
            return course.Direction != RoadDirection.Forward || !world.Convoy.GateShut;

        if (gate.Name == ChaosMap.WestGateInsideId)
            return course.Direction != RoadDirection.Backward || !world.Convoy.GateShut;

        if (ChaosValleyLayout.TryParseTravelBridgeGate(gate.Name, out int bridgeIndex, out bool isNorthApproach))
        {
            bool approaching = (course.Direction == RoadDirection.Forward && isNorthApproach)
                || (course.Direction == RoadDirection.Backward && !isNorthApproach);
            return !approaching || !world.Land.IsBridgeDestroyed(bridgeIndex);
        }

        // Pass-through road fork landmark.
        return true;
    }

    public void LeftScene(RoadCourse course)
    {
        string destination = DestinationName(course.Direction);
        LastEvent = $"Set out along the grain road toward {destination}.";
        world.OnTravelLeftScene(course, LastEvent);
    }

    public void Blocked(RoadCourse course, Gate gate, double moment)
    {
        LastEvent = DescribeGateBlock(gate.Name);
        world.LastNotice = LastEvent;
    }

    public void Arrived(RoadCourse course, double moment)
    {
        ArrivalsCount++;
        string destination = DestinationName(course.Direction);
        LastEvent = $"Arrived at {destination}. Step down to enter, or turn back.";
        world.LastNotice = LastEvent;
    }

    public void SteppedDown(in Spot landed)
    {
        SteppedDownCount++;
        world.OnTravelSteppedDown(landed);
        LastEvent = $"Stepped down in {world.CurrentPlaceName}.";
    }

    public void LandingFailed(in TripEnd end)
    {
        LastEvent = end.How == TripOutcome.NoRoom
            ? "No clear room to step down here — retry, wait, or turn back."
            : end.Why ?? $"Could not step down ({end.How}).";
        world.OnTravelLandingFailed(end, LastEvent);
    }

    /// <summary>Next world clock moment at which a moving road trip reaches a blasted road crater in its direction of travel.</summary>
    internal double? NextCraterHitAt
    {
        get
        {
            if (!world.Land.HasVoxelEdits || world.Clock.StoppedBy is not null) return null;
            RoadTravel travel = world.Travel;
            if (!travel.IsActive || travel.Phase != TravelPhase.Moving || travel.Course is not RoadCourse course) return null;
            if (!(course.Speed > 0)) return null;
            if (FindNextCraterStop(course, course.At(world.Clock.Now)) is not double stopAt) return null;

            double delta = course.Direction == RoadDirection.Forward
                ? stopAt - course.Metres
                : course.Metres - stopAt;
            if (delta <= 0) return Math.Max(course.Since, world.Clock.Now);
            return Math.Max(course.Since, Math.Round(course.Since + delta / course.Speed, RoadCourse.TimeDigits));
        }
    }

    /// <summary>Interrupts a moving road trip cleanly at the exact crater edge discovered on approach.</summary>
    internal void HandleCraterAt(double moment)
    {
        if (!world.Land.HasVoxelEdits) return;
        RoadTravel travel = world.Travel;
        if (!travel.IsActive || travel.Phase != TravelPhase.Moving || travel.Course is not RoadCourse course) return;

        double cur = course.At(moment);
        double probe = course.Direction == RoadDirection.Forward
            ? Math.Max(0, cur - 0.05)
            : Math.Min(course.Road.Length, cur + 0.05);
        if (FindNextCraterStop(course, probe) is not double stopAt) return;
        if (Math.Abs(stopAt - cur) > 0.05) return;

        const string why = "The road ahead is broken by a crater.";
        LastEvent = "Stopped before a road crater. Step down, wait, or turn back.";
        world.LastNotice = LastEvent;
        world.Clock.Interrupt("crater", why);
    }

    internal static string OriginName(RoadDirection direction) =>
        direction == RoadDirection.Forward ? "Northbank" : "Redgate";

    internal static string DestinationName(RoadDirection direction) =>
        direction == RoadDirection.Forward ? "Redgate" : "Northbank";

    internal static string DescribeGateBlock(string gateName)
    {
        if (gateName == ChaosMap.WestGateOutsideId)
            return "Stopped outside Redgate's shut West Gate. Wait for it to open, step down, or turn back.";
        if (gateName == ChaosMap.WestGateInsideId)
            return "Stopped inside Redgate's shut West Gate. Wait for it to open, step down, or turn back.";
        if (ChaosValleyLayout.TryParseTravelBridgeGate(gateName, out int bridgeIndex, out bool isNorthApproach))
        {
            string side = isNorthApproach ? "Northbank" : "Redgate";
            return $"Stopped on the {side} dry approach before broken Bridge #{bridgeIndex}. Wait, step down, or turn back.";
        }
        return $"Stopped at {gateName}.";
    }

    internal string DescribeTravelStatus()
    {
        RoadTravel travel = world.Travel;
        if (!travel.IsActive)
            return FormattableString.Invariant($"active=false place=\"{world.CurrentPlaceName}\" clock={world.Clock.Now:0.###} pace={world.Clock.Pace:0.###} arrivals={ArrivalsCount} steppedDown={SteppedDownCount}");

        RoadCourse course = travel.Course!.Value;
        double metres = travel.Metres!.Value;
        double remaining = course.Direction == RoadDirection.Forward ? course.Road.Length - metres : metres;
        Spot where = world.PlayerSpot;
        Vector3 valley = world.PlayerValleyWorldFeet();
        string heldBy = travel.Held?.By ?? "none";
        string pendingBy = travel.Pending?.By ?? "none";
        string lastLand = travel.LastLanding?.How.ToString() ?? "none";
        return FormattableString.Invariant(
            $"active=true phase={travel.Phase} dir={course.Direction} route=\"{OriginName(course.Direction)}->{DestinationName(course.Direction)}\" ")
            + FormattableString.Invariant(
            $"metres={metres:0.###}/{course.Road.Length:0.###} remaining={remaining:0.###} clock={world.Clock.Now:0.###} pace={world.Clock.Pace:0.###} playback={travel.Playback:0.###} ")
            + FormattableString.Invariant(
            $"held={heldBy} pending={pendingBy} arrived={travel.HasArrived} steppingDown={travel.IsSteppingDown} lastLanding={lastLand} ")
            + FormattableString.Invariant(
            $"place=\"{where.Place}\" pos=({valley.X:0.0},{valley.Y:0.0},{valley.Z:0.0}) yaw={world.PlayerYawDegrees:0.0} wagon=\"{world.Convoy.StatusSummary}\"");
    }

    private double? FindNextCraterStop(in RoadCourse course, double fromAlong)
    {
        EnsureCraterIntervals(course.Road);
        if (craterIntervals.Count == 0) return null;

        double nextStop = course.NextStop;
        if (course.Direction == RoadDirection.Forward)
        {
            for (int i = 0; i < craterIntervals.Count; i++)
            {
                (double start, double end) = craterIntervals[i];
                if (fromAlong > start && fromAlong < end && IsCraterAt(course.Road, fromAlong))
                    return fromAlong;
                if (start >= fromAlong - EdgeTolerance && start <= nextStop)
                    return Math.Max(fromAlong, start);
            }
            return null;
        }

        for (int i = craterIntervals.Count - 1; i >= 0; i--)
        {
            (double start, double end) = craterIntervals[i];
            if (fromAlong > start && fromAlong < end && IsCraterAt(course.Road, fromAlong))
                return fromAlong;
            if (end <= fromAlong + EdgeTolerance && end >= nextStop)
                return Math.Min(fromAlong, end);
        }
        return null;
    }

    private bool IsCraterAt(Road road, double along)
    {
        Spot spot = road.At(Math.Clamp(along, 0, road.Length));
        return world.Land.IsRoadCratered(spot.Feet.X, spot.Feet.Z, spot.Feet.Y);
    }

    private void EnsureCraterIntervals(Road road)
    {
        long version = world.Land.EditVersion;
        if (craterCacheVersion == version) return;
        craterCacheVersion = version;
        craterIntervals.Clear();
        if (!world.Land.HasVoxelEdits) return;

        bool inside = false;
        double startEdge = 0;
        double len = road.Length;
        for (double d = 0; d <= len; d += CoarseCraterStep)
        {
            Spot s = road.At(d);
            bool hit = world.Land.HasEditsInArea(s.Feet.X - 1.0, s.Feet.X + 1.0, s.Feet.Z - 1.0, s.Feet.Z + 1.0)
                && world.Land.IsRoadCratered(s.Feet.X, s.Feet.Z, s.Feet.Y);

            if (hit && !inside)
            {
                double clear = Math.Max(0, d - CoarseCraterStep);
                double blocked = d;
                if (IsCraterAt(road, clear))
                {
                    startEdge = clear;
                }
                else
                {
                    while (blocked - clear > Hair)
                    {
                        double mid = 0.5 * (clear + blocked);
                        if (IsCraterAt(road, mid)) blocked = mid;
                        else clear = mid;
                    }
                    startEdge = clear;
                }
                inside = true;
            }
            else if (!hit && inside)
            {
                double blocked = Math.Max(0, d - CoarseCraterStep);
                double clear = d;
                while (clear - blocked > Hair)
                {
                    double mid = 0.5 * (blocked + clear);
                    if (IsCraterAt(road, mid)) blocked = mid;
                    else clear = mid;
                }
                craterIntervals.Add((startEdge, clear));
                inside = false;
            }
        }
        if (inside)
            craterIntervals.Add((startEdge, len));
    }
}

/// <summary>Typed UI bridge for the in-transit signpost travel progress panel (<c>ui/travel.ts</c>).</summary>
internal sealed class ChaosTravelUi
{
    internal static UiIntent Intent { get; } = new("chaos.travel", "chaos.travel.v1");

    internal bool TryHandle(ChaosWorld world, in ProductInputEvent ev)
    {
        if (!Intent.TryRead(ev, TravelUiJson.Default.TravelUiRequest, out TravelUiRequest? req))
            return false;
        if (!world.Travel.IsActive) return true;

        RoadTravel travel = world.Travel;
        if (travel.IsSteppingDown && req.Act != "cancel-landing") return true;

        switch (req.Act)
        {
            case "halt":
                if (travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
                    travel.Halt("Halted on the road.");
                return true;
            case "resume":
                if (travel.HasArrived) return true;
                travel.Resume();
                return true;
            case "wait":
                double? duration = req.Seconds is double secs && secs > 0
                    ? secs * world.Clock.Pace
                    : null;
                travel.Wait(duration);
                return true;
            case "reverse":
                bool autoResume = travel.Phase is TravelPhase.Moving or TravelPhase.Blocked or TravelPhase.Arrived;
                travel.Reverse(resume: autoResume);
                return true;
            case "speed":
                if (req.Playback is double pb && double.IsFinite(pb) && pb >= 0)
                    travel.Playback = Math.Clamp(pb, 0, 240);
                return true;
            case "step-down":
                travel.StepDown();
                return true;
            default:
                return true;
        }
    }

    internal uint Write(UiValueBuilder values, ChaosWorld world, string clockText, string weatherName, string noticeText)
    {
        RoadTravel travel = world.Travel;
        if (!travel.IsActive || travel.Course is not RoadCourse course) return values.Null();

        double metres = travel.Metres!.Value;
        double length = course.Road.Length;
        double covered = course.Direction == RoadDirection.Forward ? metres : length - metres;
        double remaining = Math.Max(0, length - covered);
        double fraction = length > 0 ? Math.Clamp(metres / length, 0, 1) : 0;

        string origin = ChaosTravelRules.OriginName(course.Direction);
        string dest = ChaosTravelRules.DestinationName(course.Direction);
        string phaseLabel = travel.IsSteppingDown ? "Stepping down…"
            : travel.Phase switch
            {
                TravelPhase.Moving => "Travelling",
                TravelPhase.Paused => "Halted",
                TravelPhase.Waiting => "Waiting in place",
                TravelPhase.Blocked => "Blocked ahead",
                TravelPhase.Arrived => $"Arrived at {dest}",
                _ => travel.Phase.ToString(),
            };

        string stopText = travel.IsSteppingDown
            ? "Loading ground and colliders — world time held."
            : travel.LastLanding is { Arrived: false } failed
                ? (failed.How == TripOutcome.NoRoom ? "No clear room to step down here — retry, wait, or turn back." : failed.Why ?? $"Landing failed ({failed.How}).")
                : travel.Held is { } held
                    ? ChaosTravelRules.DescribeGateBlock(held.By)
                    : travel.Pending is { } pending
                        ? pending.Why
                        : noticeText;

        string distanceText = string.Create(CultureInfo.InvariantCulture,
            $"{covered:0} m covered · {remaining:0} m to {dest} (of {length:0} m)");
        string speedText = string.Create(CultureInfo.InvariantCulture,
            $"{travel.Playback:0.#}×");

        return values.Object(
            ("route", values.String($"{origin} → {dest}")),
            ("origin", values.String(origin)),
            ("destination", values.String(dest)),
            ("direction", values.String(course.Direction == RoadDirection.Forward ? "forward" : "backward")),
            ("phase", values.String(travel.IsSteppingDown ? "loading" : travel.Phase.ToString().ToLowerInvariant())),
            ("phaseLabel", values.String(phaseLabel)),
            ("clock", values.String(clockText)),
            ("weather", values.String(weatherName)),
            ("place", values.String(world.CurrentPlaceName)),
            ("convoy", values.String(world.PlayConvoyLine)),
            ("metres", values.Number(metres)),
            ("length", values.Number(length)),
            ("fraction", values.Number(fraction)),
            ("distanceText", values.String(distanceText)),
            ("playback", values.Number(travel.Playback)),
            ("speedText", values.String(speedText)),
            ("canResume", values.Boolean(!travel.IsSteppingDown && !travel.HasArrived && travel.Phase != TravelPhase.Moving)),
            ("canHalt", values.Boolean(!travel.IsSteppingDown && travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)),
            ("canWait", values.Boolean(!travel.IsSteppingDown && travel.Phase != TravelPhase.Waiting)),
            ("canReverse", values.Boolean(!travel.IsSteppingDown)),
            ("canStepDown", values.Boolean(!travel.IsSteppingDown)),
            ("arrived", values.Boolean(travel.HasArrived)),
            ("blocked", values.Boolean(travel.Phase == TravelPhase.Blocked || travel.Pending?.By == "crater")),
            ("steppingDown", values.Boolean(travel.IsSteppingDown)),
            ("status", values.String(stopText)),
            ("controls", values.String("Space halt / resume · W wait · R turn back · 1-4 playback speed · E step down · F5/F9 save/load")));
    }
}

internal sealed record TravelUiRequest(string Act, double? Seconds = null, double? Playback = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TravelUiRequest))]
internal sealed partial class TravelUiJson : JsonSerializerContext;
