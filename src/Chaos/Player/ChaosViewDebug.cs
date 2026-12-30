using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using RustyWorlds.Developing;
using RustyWorlds.Moving;
using RustyWorlds.Playing;

namespace Chaos.Player;

/// <summary>
/// Developer menu page and commands for Chaos's shared first-person view and controller-stick controls (#13176).
/// Every optional stick setting starts switched off so baseline play feels unchanged until Patch chooses otherwise.
/// </summary>
internal sealed class ChaosViewDebug(ChaosProduct product) : IDebugCommandModule
{
    public string Name => "view";

    internal DeveloperPage BuildPage() => new("view", "View & controls", page =>
    {
        PlayerBody player = product.Player;
        FirstPersonView view = player.View;
        ChaosStickFocus focus = product.StickFocus;
        StickTuning stickTuning = focus.Stick.Tuning;
        ViewLens lens = view.Lens(player.Input);

        string fineAimLabel = stickTuning.FineAimTurnScale >= 0.999f ? "Off (100%)"
            : MathF.Abs(stickTuning.FineAimTurnScale - 0.65f) < 0.02f ? "Gentle (65%)"
            : MathF.Abs(stickTuning.FineAimTurnScale - 0.45f) < 0.02f ? "Fine (45%)"
            : FormattableString.Invariant($"{MathF.Round(stickTuning.FineAimTurnScale * 100f):0}%");

        page.Under("Controller stick");
        page.Choice("Slower turning while aiming", fineAimLabel,
        [
            ("Off (100%)", "view.fine-aim off"),
            ("Gentle (65%)", "view.fine-aim gentle"),
            ("Fine (45%)", "view.fine-aim fine"),
        ]);
        page.Switch("Stick aiming help", stickTuning.AssistEnabled, "view.stick-help on", "view.stick-help off",
            "Gently slows and follows visible targets on a controller stick only; never alters mouse turning or bends shots.");

        page.Under("Live readout");
        string owner = focus.OwnerName is string name ? $"{focus.Focus} ({name})" : focus.Focus.ToString();
        page.Says($"Focus: {owner} · Move stick latched: {focus.Stick.MoveStickLatched} · Look stick latched: {focus.Stick.LookStickLatched}");
        page.Says(FormattableString.Invariant(
            $"World FOV: {lens.WorldFovDegrees:0.#}° · Hand lens: {lens.EffectiveHandFovDegrees:0.#}° · Engine Camera Motion: {player.Input.CameraMotion:0.##}"));
        Gaze gaze = player.Gaze;
        page.Says(FormattableString.Invariant(
            $"Gaze eyes: ({gaze.Eyes.X:0.00}, {gaze.Eyes.Y:0.00}, {gaze.Eyes.Z:0.00}) · Yaw: {player.YawDegrees:0.0}° · Pitch: {player.PitchDegrees:0.0}°"));
    });

    [DebugCommand("view.read", Description = "Reads current view lenses, gaze, camera cut, focus owner, stick latches and optional stick tuning.")]
    public DebugCommandResult Read()
    {
        PlayerBody player = product.Player;
        FirstPersonView view = player.View;
        ChaosStickFocus focus = product.StickFocus;
        StickTuning tuning = focus.Stick.Tuning;
        ViewLens lens = view.Lens(player.Input);
        Gaze gaze = player.Gaze;
        CameraSampleRequest sample = player.LastSample;

        JsonObject json = new()
        {
            ["focus"] = focus.Focus.ToString(),
            ["owner"] = focus.OwnerName,
            ["moveLatched"] = focus.Stick.MoveStickLatched,
            ["lookLatched"] = focus.Stick.LookStickLatched,
            ["fineAimTurnScale"] = Math.Round(tuning.FineAimTurnScale, 3),
            ["stickAssistEnabled"] = tuning.AssistEnabled,
            ["worldFovDegrees"] = Math.Round(lens.WorldFovDegrees, 3),
            ["handFovDegrees"] = Math.Round(lens.HandFovDegrees, 3),
            ["effectiveHandFovDegrees"] = Math.Round(lens.EffectiveHandFovDegrees, 3),
            ["yawDegrees"] = Math.Round(player.YawDegrees, 3),
            ["pitchDegrees"] = Math.Round(player.PitchDegrees, 3),
            ["gazeEyes"] = Vec(gaze.Eyes),
            ["gazeForward"] = Vec(gaze.Forward),
            ["drawnEyes"] = Vec(sample.Descriptor.Pose.Position),
            ["cut"] = sample.Cut,
        };
        return DebugCommandResult.Success(json.ToJsonString());
    }

    [DebugCommand("view.fine-aim", Description = "Sets stick turning slowdown while aiming: off (1.0), gentle (0.65), fine (0.45), or a factor in (0, 1]. Never alters mouse.")]
    public DebugCommandResult SetFineAim(string setting)
    {
        float scale;
        if (string.Equals(setting, "off", StringComparison.OrdinalIgnoreCase)) scale = 1f;
        else if (string.Equals(setting, "gentle", StringComparison.OrdinalIgnoreCase)) scale = 0.65f;
        else if (string.Equals(setting, "fine", StringComparison.OrdinalIgnoreCase) || string.Equals(setting, "on", StringComparison.OrdinalIgnoreCase)) scale = 0.45f;
        else if (float.TryParse(setting, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) && float.IsFinite(parsed) && parsed > 0f && parsed <= 1f) scale = parsed;
        else return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Give 'off', 'gentle', 'fine', or a number in (0, 1].");

        StickControl stick = product.StickFocus.Stick;
        stick.Tuning = stick.Tuning with { FineAimTurnScale = scale };
        return Read();
    }

    [DebugCommand("view.stick-help", Description = "Turns optional controller-stick aiming help on or off (starts off; never alters mouse or bends shots).")]
    public DebugCommandResult SetStickHelp(string state)
    {
        bool enabled;
        if (string.Equals(state, "on", StringComparison.OrdinalIgnoreCase)) enabled = true;
        else if (string.Equals(state, "off", StringComparison.OrdinalIgnoreCase)) enabled = false;
        else return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");

        StickControl stick = product.StickFocus.Stick;
        stick.Tuning = stick.Tuning with { AssistEnabled = enabled };
        product.StickFocus.SyncTuning(product.World, product.Player.Input);
        return Read();
    }

    [DebugCommand("view.console", Description = "Sets or clears console focus suspension (on/off).")]
    public DebugCommandResult SetConsole(string state)
    {
        bool active;
        if (string.Equals(state, "on", StringComparison.OrdinalIgnoreCase)) active = true;
        else if (string.Equals(state, "off", StringComparison.OrdinalIgnoreCase)) active = false;
        else return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");

        product.SetConsoleFocus(active);
        return Read();
    }

    private static JsonArray Vec(Vector3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));
}
