using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Developing;
using RustyWorlds.Holding;
using RustyWorlds.Moving;

namespace Chaos.Player;

/// <summary>
/// Developer menu page ("Hands &amp; view feel") and <c>feel.*</c> commands backing Chaos's shared
/// <see cref="BodyMotion"/> controls (#13178, default switched to Small in #13321). Starts Small with no hotkeys
/// while keeping Off (today), Strong, All zero, and individual channel sliders available on the page.
/// </summary>
internal sealed class ChaosFeelDebug(ChaosProduct product) : IDebugCommandModule
{
    public string Name => "feel";

    internal DeveloperPage BuildPage() => new("feel", "Hands & view feel", page =>
    {
        ChaosBodyMotion bm = product.BodyMotion;
        MotionAmounts a = bm.Amounts;
        string preset = bm.PresetLabel;

        page.Says("Starts Small (gentle gait, shared eye/hand landing dip, subtle breath, soft blows, hitstop off; Off (today) restores the earlier baseline). Gaze, aim, and hits never change.");

        page.Under("Presets");
        page.Choice("Feel preset", preset,
        [
            ("Off (today)", "feel.preset off"),
            ("Small", "feel.preset small"),
            ("Strong", "feel.preset strong"),
            ("All zero", "feel.preset zero"),
        ]);

        page.Under("Gait & landing");
        page.Slider("Eye bob", "feel.amount eye {value}", a.EyeBob, 0, 1, 0.05);
        page.Slider("Hand walk sway", "feel.amount hand {value}", a.HandSway, 0, 1, 0.05);
        page.Slider("Landing dip", "feel.amount land {value}", a.LandingDip, 0, 1, 0.05);
        page.Slider("Idle breath", "feel.amount breath {value}", a.IdleBreath, 0, 1, 0.05);

        page.Under("Blows & hits");
        page.Slider("View blow jolt", "feel.amount view-blow {value}", a.ViewBlow, 0, 1, 0.05);
        page.Slider("Hand blow jolt", "feel.amount hand-blow {value}", a.HandBlow, 0, 1, 0.05);
        page.Slider("Impact hitstop catch", "feel.amount hitstop {value}", a.HitstopScale, 0, 1, 0.05);

        page.Under("Trial places");
        page.Button("Go to firing range", "chaos.goto range", "Walk, aim, jump/land, and shoot on the Redgate firing range.");
        page.Button("Go to Northbank wharf (cases)", "chaos.goto impacts", "Strike loose Northbank cases and wooden decks.");

        HandOffset r = bm.RightHand;
        HandOffset l = bm.LeftHand;
        ViewOffset v = bm.ViewOffset;
        string lastCue = bm.LastCue is { } c ? $"{c.Outcome} ({c.Hand}, w={c.Weight:0.00})" : "none";
        page.Under("Live readout");
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"Preset: {preset} · Gait: {bm.GaitDistance:0.00} m · Landings: {bm.LandingCount} · Cues: {bm.CueCount} ({lastCue}) · Rate: {bm.HitstopRate:0.00}x"));
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"Eye: ({v.LocalPosition.X:+0.000;-0.000;0.000}, {v.LocalPosition.Y:+0.000;-0.000;0.000}) roll {v.RollDegrees:+0.00;-0.00;0.00}° · Right: ({r.Position.X:+0.000;-0.000;0.000}, {r.Position.Y:+0.000;-0.000;0.000}) · Left: ({l.Position.X:+0.000;-0.000;0.000}, {l.Position.Y:+0.000;-0.000;0.000})"));
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"Engine Camera Motion: {product.Player.Input.CameraMotion:0.##}"));
    });

    [DebugCommand("feel.read", Description = "Reads current Hands & view feel preset, channel amounts, gait distance, offsets, last blow cue and hitstop rate.")]
    public DebugCommandResult Read()
    {
        ChaosBodyMotion bm = product.BodyMotion;
        MotionAmounts a = bm.Amounts;
        HandOffset r = bm.RightHand;
        HandOffset l = bm.LeftHand;
        ViewOffset v = bm.ViewOffset;

        JsonObject json = new()
        {
            ["preset"] = bm.PresetLabel,
            ["allowViewLanding"] = bm.AllowViewLanding,
            ["amounts"] = new JsonObject
            {
                ["eyeBob"] = Math.Round(a.EyeBob, 3),
                ["handSway"] = Math.Round(a.HandSway, 3),
                ["landingDip"] = Math.Round(a.LandingDip, 3),
                ["idleBreath"] = Math.Round(a.IdleBreath, 3),
                ["viewBlow"] = Math.Round(a.ViewBlow, 3),
                ["handBlow"] = Math.Round(a.HandBlow, 3),
                ["hitstopScale"] = Math.Round(a.HitstopScale, 3),
            },
            ["gaitDistance"] = Math.Round(bm.GaitDistance, 4),
            ["landingCount"] = bm.LandingCount,
            ["cueCount"] = bm.CueCount,
            ["lastOutcome"] = bm.LastCue?.Outcome.ToString() ?? "none",
            ["lastHand"] = bm.LastCue?.Hand.ToString() ?? "None",
            ["hitstopRate"] = Math.Round(bm.HitstopRate, 3),
            ["cameraMotion"] = Math.Round(product.Player.Input.CameraMotion, 3),
            ["viewOffset"] = new JsonObject
            {
                ["x"] = Math.Round(v.LocalPosition.X, 4),
                ["y"] = Math.Round(v.LocalPosition.Y, 4),
                ["z"] = Math.Round(v.LocalPosition.Z, 4),
                ["pitch"] = Math.Round(v.PitchDegrees, 4),
                ["yaw"] = Math.Round(v.YawDegrees, 4),
                ["roll"] = Math.Round(v.RollDegrees, 4),
            },
            ["rightHand"] = Vec(r.Position),
            ["leftHand"] = Vec(l.Position),
        };
        return DebugCommandResult.Success(json.ToJsonString());
    }

    [DebugCommand("feel.preset", Description = "Applies a Hands & view feel preset: 'small' (default), 'off' (earlier baseline), 'strong', or 'zero' (all 0).")]
    public DebugCommandResult Preset(string name)
    {
        ChaosBodyMotion bm = product.BodyMotion;
        switch (name.Trim().ToLowerInvariant())
        {
            case "off" or "today" or "baseline":
                bm.SetOff();
                break;
            case "small" or "gentle" or "default":
                bm.SetSmall();
                break;
            case "strong" or "full":
                bm.SetStrong();
                break;
            case "zero" or "none":
                bm.SetAllZero();
                break;
            default:
                return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments,
                    $"Unknown preset '{name}'. Use off, small, strong, or zero.");
        }
        return Read();
    }

    [DebugCommand("feel.amount", Description = "Sets one Hands & view feel slider in [0, 1]: eye, hand, land, breath, view-blow, hand-blow, or hitstop.")]
    public DebugCommandResult SetAmount(string channel, string value)
    {
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)
            || !float.IsFinite(v) || v < 0f || v > 1f)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Give a number in [0, 1].");

        ChaosBodyMotion bm = product.BodyMotion;
        MotionAmounts a = bm.Amounts;
        switch (channel.Trim().ToLowerInvariant())
        {
            case "eye":
                bm.SetAmounts(a with { EyeBob = v });
                break;
            case "hand":
                bm.SetAmounts(a with { HandSway = v });
                break;
            case "land":
                bm.SetAmounts(a with { LandingDip = v }, enableViewLanding: v > 0f);
                break;
            case "breath":
                bm.SetAmounts(a with { IdleBreath = v });
                break;
            case "view-blow":
                bm.SetAmounts(a with { ViewBlow = v });
                break;
            case "hand-blow":
                bm.SetAmounts(a with { HandBlow = v });
                break;
            case "hitstop":
                bm.SetAmounts(a with { HitstopScale = v });
                break;
            default:
                return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments,
                    $"Unknown channel '{channel}'. Use eye, hand, land, breath, view-blow, hand-blow, or hitstop.");
        }
        return Read();
    }

    private static JsonArray Vec(Vector3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));
}
