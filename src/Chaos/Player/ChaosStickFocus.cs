using System.Numerics;
using System.Text.Json.Serialization;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Pressing;

namespace Chaos.Player;

/// <summary>
/// Chaos's shared controller-stick focus ownership, relief-map stick handoff, fine-aim detection and optional
/// stick aiming help (<see cref="ViewHelp"/>) on top of Rusty Worlds <see cref="StickControl"/>.
/// <para>
/// Starts with <see cref="StickTuning"/> defaults (zero feel change; aiming slowdown and stick aiming help off).
/// Keeps <see cref="Map.ChaosReliefCamera"/> untouched while ensuring a stick still held when opening or closing
/// the relief map neither pans/orbits the map nor walks/turns the player.
/// </para>
/// </summary>
internal sealed class ChaosStickFocus
{
    internal const string ConsoleIntentName = "chaos.console";
    internal const string ConsoleContractName = "chaos.console.v1";
    private static readonly UiIntent ConsoleIntent = new(ConsoleIntentName, ConsoleContractName);

    private const float Degree = MathF.PI / 180f;
    private const float EngineRestEpsilon = 1e-4f;

    // Optional stick aiming help (off by default via StickTuning.AssistEnabled = false).
    // Last two AimAssistConfig values are 0: shots and spells never bend.
    private static readonly AimAssistConfig Slows = new(10 * Degree, .4f, 6 * Degree, 0, 0);
    private static readonly AimAssistConfig Follows = new(8 * Degree, .5f, 20 * Degree, 0, 0);
    private static readonly PointingHelp Some = new() { Beside = 9 * Degree, Slip = 14 * Degree, View = Slows };
    private static readonly PointingHelp Fight = Some with { View = Follows };

    internal static readonly PointingTuning BaselinePointing = new();
    internal static readonly PointingTuning StickPointing = new() { Things = Some, People = Some, Foes = Fight };

    private enum MapLatch : byte { None, Latched, Returning }

    private readonly StickControl stick = new();
    private ProductInputEvent[] mapFilterBuffer = [];
    private ViewHelp? viewHelp;
    private MapLatch mapMoveLatch;
    private MapLatch mapLookLatch;
    private string? ownerName;

    internal StickControl Stick => stick;
    internal ControlFocus Focus => stick.Focus;
    internal string? OwnerName => ownerName;
    internal bool ConsoleSuspended { get; set; }
    internal bool MapMoveLatched => mapMoveLatch != MapLatch.None;
    internal bool MapLookLatched => mapLookLatch != MapLatch.None;

    internal void BeginUpdate(float hostSeconds) => stick.BeginUpdate(hostSeconds);

    /// <summary>Binds optional <see cref="ViewHelp"/> to the active <see cref="ChaosWorld"/> and <see cref="PlayerBody"/>.</summary>
    internal void BindWorld(ChaosWorld world, PlayerBody player, Func<bool> canAssist)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(canAssist);

        viewHelp = new ViewHelp(world.Pointing)
        {
            Foes = (from, beside, into) =>
            {
                if (world.Ledger.FateOf(world.Player) != Fate.Alive) return;
                Attack attack = world.Casting.Selected
                    ? world.Spells.For(world.Player, world.Casting.Name, world.Casting.Need(world.Casting.Name))
                    : world.Weapons.Get(world.Armory.PrimaryDeed()).ToAttack();
                world.Strikes.InReach(world.Player, attack, from.Eyes, from.Forward, beside,
                    who => !world.Spares(world.Player, who), into);
            },
        };

        player.Helped = (by, hostSeconds, moving) =>
            canAssist() && stick.Focus == ControlFocus.World
                ? viewHelp.Turn(player.Gaze, by, hostSeconds, moving || by != Vector2.Zero)
                : by;

        world.Pointing.Tuning = BaselinePointing;
    }

    internal void UnbindWorld() => viewHelp = null;

    /// <summary>Keeps <see cref="Pointing.Tuning"/> at baseline unless stick aiming help is opted in and active on a controller.</summary>
    internal void SyncTuning(ChaosWorld? world, FpsInput input)
    {
        if (world is null) return;
        world.Pointing.Tuning = stick.Tuning.AssistEnabled && input.Controls.OnController
            ? StickPointing
            : BaselinePointing;
    }

    /// <summary>
    /// Updates <see cref="StickControl"/> focus ownership, dropping held triggers and buffered presses when leaving
    /// world play and latching held sticks independently across screen/map transitions.
    /// </summary>
    internal void SyncFocus(
        ControlFocus next,
        string? nextOwner,
        FpsInput input,
        Presses? presses,
        Action? onLeaveWorld = null,
        Action? onReturnToWorldFromScreen = null)
    {
        ControlFocus previous = stick.Focus;
        string? prevOwner = ownerName;
        if (next == previous && string.Equals(nextOwner, prevOwner, StringComparison.Ordinal))
            return;

        if (previous == ControlFocus.World && next != ControlFocus.World)
            onLeaveWorld?.Invoke();

        if (next == ControlFocus.Screen && string.Equals(nextOwner, "the map", StringComparison.Ordinal))
        {
            float moveMag = KeyboardMoveActive(input) ? 0f : input.Read(1f).Movement.Length();
            float lookShare = ReadPostDeadzoneLookShare(input);
            mapMoveLatch = (stick.MoveStickLatched || moveMag > EngineRestEpsilon) ? MapLatch.Latched : MapLatch.None;
            mapLookLatch = (stick.LookStickLatched || lookShare > EngineRestEpsilon) ? MapLatch.Latched : MapLatch.None;
        }
        else if (!string.Equals(nextOwner, "the map", StringComparison.Ordinal))
        {
            mapMoveLatch = MapLatch.None;
            mapLookLatch = MapLatch.None;
        }

        ownerName = next == ControlFocus.World ? null : nextOwner;
        stick.SetFocus(next, input, presses, nextOwner);

        if (previous == ControlFocus.Screen && next == ControlFocus.World)
            onReturnToWorldFromScreen?.Invoke();
    }

    internal StickFrame Consume(
        FpsInput input,
        ReadOnlySpan<ProductInputEvent> events,
        bool consumeInterval,
        bool fineAim,
        bool worldHeld) =>
        stick.Consume(input, events, consumeInterval, fineAim, worldHeld);

    /// <summary>
    /// Consumes events into <see cref="StickControl"/> while the relief map is open (so live stick deflections are
    /// tracked for world latching on close) and suppresses axis events for any stick still held from entering the map
    /// until that stick returns near rest (measured post-deadzone, matching <see cref="StickControl"/>).
    /// </summary>
    internal StickFrame ConsumeForMap(
        FpsInput input,
        ReadOnlySpan<ProductInputEvent> events,
        out ReadOnlySpan<ProductInputEvent> mapEvents)
    {
        StickFrame sf = stick.Consume(input, events, consumeInterval: false, fineAim: false, worldHeld: true);
        if (sf.FocusCleared)
        {
            mapMoveLatch = MapLatch.None;
            mapLookLatch = MapLatch.None;
            mapEvents = events;
            return sf;
        }

        if (!KeyboardMoveActive(input))
            UpdateMapLatch(ref mapMoveLatch, sf.Raw.Movement.Length(), stick.Tuning.RestThreshold);
        UpdateMapLatch(ref mapLookLatch, ReadPostDeadzoneLookShare(input), stick.Tuning.RestThreshold);

        bool moveLatched = mapMoveLatch != MapLatch.None;
        bool lookLatched = mapLookLatch != MapLatch.None;
        if (!moveLatched && !lookLatched)
        {
            mapEvents = events;
            return sf;
        }

        if (mapFilterBuffer.Length < events.Length)
            mapFilterBuffer = new ProductInputEvent[events.Length];
        int kept = 0;
        for (int i = 0; i < events.Length; i++)
        {
            ref readonly ProductInputEvent ev = ref events[i];
            if (ev.Kind == InputEventKind.ControllerAxis)
            {
                if (moveLatched && ev.ControllerAxis is ControllerAxis.Axis0 or ControllerAxis.Axis1)
                    continue;
                if (lookLatched && ev.ControllerAxis is ControllerAxis.Axis2 or ControllerAxis.Axis3)
                    continue;
            }
            mapFilterBuffer[kept++] = ev;
        }
        mapEvents = mapFilterBuffer.AsSpan(0, kept);
        return sf;
    }

    internal void Reset(FpsInput? input = null)
    {
        stick.Reset(input);
        mapMoveLatch = MapLatch.None;
        mapLookLatch = MapLatch.None;
        ownerName = null;
        ConsoleSuspended = false;
    }

    private static void UpdateMapLatch(ref MapLatch state, float mag, float restThreshold)
    {
        if (state == MapLatch.None) return;
        if (mag <= EngineRestEpsilon)
        {
            state = MapLatch.None;
            return;
        }
        if (state == MapLatch.Latched)
        {
            if (restThreshold > EngineRestEpsilon && mag < restThreshold)
                state = MapLatch.Returning;
            return;
        }
        if (restThreshold > EngineRestEpsilon && mag >= restThreshold)
            state = MapLatch.None;
    }

    private static float ReadPostDeadzoneLookShare(FpsInput input)
    {
        float maxRate = MathF.Max(input.Config.ControllerHorizontalRadiansPerSecond, input.Config.ControllerVerticalRadiansPerSecond);
        if (maxRate <= 1e-6f) return 0f;
        return Math.Clamp(input.Read(1f).ControllerLookRadians.Length() / maxRate, 0f, 1f);
    }

    private static bool KeyboardMoveActive(FpsInput input)
    {
        PlayerControls? c = input.Controls;
        if (c is null)
        {
            FpsInputBindings b = input.Config.Bindings;
            return input.Physical.Held(b.ForwardKey) || input.Physical.Held(b.BackwardKey)
                || input.Physical.Held(b.LeftKey) || input.Physical.Held(b.RightKey);
        }
        return (input.Forward is InputAction f && c.Held(f))
            || (input.Back is InputAction bk && c.Held(bk))
            || (input.Left is InputAction l && c.Held(l))
            || (input.Right is InputAction r && c.Held(r));
    }

    /// <summary>
    /// Whether the player is holding an aiming input (RMB, controller LT / Button6, or a readied spell) on this update,
    /// including a press arriving inside <paramref name="events"/> before <see cref="FpsInput.Consume"/> runs.
    /// </summary>
    internal static bool WillBeAiming(
        PhysicalInputState physical,
        ReadOnlySpan<ProductInputEvent> events,
        ChaosWorld? world,
        bool canAim)
    {
        if (!canAim || world is null) return false;
        bool secondary = physical.Held(PointerButton.Secondary);
        bool leftTrigger = physical.Held(ControllerButton.Button6);
        for (int i = 0; i < events.Length; i++)
        {
            ref readonly ProductInputEvent ev = ref events[i];
            if (ev.Kind == InputEventKind.Clear)
            {
                secondary = false;
                leftTrigger = false;
            }
            else if (ev.Kind == InputEventKind.PointerButton && ev.PointerButton == PointerButton.Secondary && ev.Edge != InputEdge.None)
            {
                secondary = ev.Edge is InputEdge.Pressed or InputEdge.Held;
            }
            else if (ev.Kind == InputEventKind.ControllerButton && ev.ControllerButton == ControllerButton.Button6 && ev.Edge != InputEdge.None)
            {
                leftTrigger = ev.Edge is InputEdge.Pressed or InputEdge.Held;
            }
        }
        return secondary || leftTrigger || world.Casting.Readying || world.Casting.Current.Ready is not null;
    }

    /// <summary>
    /// Reads developer-console focus handoff payloads (<c>chaos.console</c> / <c>chaos.console.v1</c>) emitted by
    /// the UI shell when the developer menu/console takes or returns input.
    /// </summary>
    internal static bool TryReadConsoleFocus(ReadOnlySpan<ProductInputEvent> events, out bool active)
    {
        bool found = false;
        active = false;
        for (int i = 0; i < events.Length; i++)
        {
            ref readonly ProductInputEvent ev = ref events[i];
            if (ev.Kind is not (InputEventKind.DirectProductPayload or InputEventKind.MappedProductPayload))
                continue;
            if (ConsoleIntent.TryRead(ev, ChaosConsoleFocusJson.Default.ConsoleFocusRequest, out ConsoleFocusRequest? req))
            {
                active = req.Active;
                found = true;
            }
        }
        return found;
    }
}

internal sealed record ConsoleFocusRequest(bool Active);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ConsoleFocusRequest))]
internal sealed partial class ChaosConsoleFocusJson : JsonSerializerContext;
