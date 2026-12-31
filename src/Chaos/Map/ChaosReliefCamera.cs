using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace Chaos.Map;

/// <summary>Actions emitted by <see cref="ChaosReliefCamera"/> when processing a frame of relief-map input.</summary>
internal readonly record struct ReliefCameraAction(
    bool CameraChanged,
    bool CloseRequested,
    bool BackRequested,
    bool ClearPickRequested,
    bool RecenterRequested,
    bool PickAtCenterRequested,
    bool SpacePressed,
    bool EnterPressed,
    bool PadPrimaryPressed,
    int FocusStep,
    bool ClearFocusRequested,
    bool WaitRequested,
    bool ReverseRequested,
    bool StepDownRequested,
    double? SpeedPreset,
    Vector2? PickAtScreenNormalized);

/// <summary>
/// Independent camera rig for the Chaos 3D relief map: free panning across the valley, 360° orbit,
/// tilt, country-to-street-approach zoom, and recentering on the traveller.
/// Never touches the first-person player camera, physical origin, or terrain streaming centres.
/// Supports keyboard, pointer (click vs drag pan, right-drag orbit, wheel zoom), controller sticks/buttons,
/// and direct typed camera placement.
/// </summary>
internal sealed class ChaosReliefCamera : IDisposable
{
    /// <summary>Closest street-approach camera distance (in map units; 4.5 units ≈ 144 m equivalent).</summary>
    internal const float MinDistance = 4.5f;

    /// <summary>Default opening distance from the player's standing spot (~1,920 m view across).</summary>
    internal const float DefaultOpenDistance = 58f;

    /// <summary>Preset distance for street-approach scale inspection (~380 m across).</summary>
    internal const float ApproachDistance = 12f;

    /// <summary>Preset distance for full 8.192 km country overview showing all four borders of the relief table.</summary>
    internal const float CountryDistance = 276f;

    /// <summary>Farthest zoom-out distance so the entire relief table and frame stay comfortably visible.</summary>
    internal const float MaxDistance = 315f;

    internal const float MinPitchDegrees = -85f;
    internal const float MaxPitchDegrees = -18f;
    internal const float DefaultPitchDegrees = -58f;
    internal const double FieldOfViewDegrees = 50.0;
    internal const double FallbackAspect = 16.0 / 9.0;

    // Browser host clamps each wheel notch to 64 units; exp(±64 * 0.0031) zooms ~20% per notch.
    private const float ZoomPerWheelUnit = 0.0031f;
    private const float OrbitRadiansPerPointerUnit = 0.006f;
    private const float OrbitRadiansPerViewport = MathF.PI * 1.1f;
    private const float KeyPanSpeedFraction = 0.85f; // Fraction of camera distance per second
    private const float KeyOrbitRadiansPerSecond = 1.45f;
    private const float KeyPitchRadiansPerSecond = 1.10f;
    private const float KeyZoomExponentPerSecond = 1.35f;
    private const float DragThresholdNormalized = 0.007f; // ~6-9 px at 1080p: clean clicks stay picks
    private const float StickDeadzone = 0.16f;
    private const float MaxFrameStepSeconds = 0.5f;
    private const float MaxTapStepSeconds = 0.12f;
    private const double SampleIntervalSeconds = 1.0 / 60.0;

    private readonly IEngineContext engine;
    private readonly ChaosReliefField reliefField;
    private readonly Camera camera;

    private double focusWorldX;
    private double focusWorldZ;
    private float distance = DefaultOpenDistance;
    private float yawRadians;
    private float pitchRadians = DefaultPitchDegrees * MathF.PI / 180f;

    // Held keyboard states
    private bool keyPanFwd, keyPanBack, keyPanLeft, keyPanRight;
    private bool keyOrbitLeft, keyOrbitRight, keyTiltUp, keyTiltDown;
    private bool keyZoomIn, keyZoomOut;

    // Held controller states
    private float stickPanX, stickPanY;
    private float stickOrbitX, stickOrbitY;
    private bool padZoomIn, padZoomOut;

    // Pointer drag states (left-drag pan / click pick, right-drag orbit, middle-drag pan)
    private bool primaryDown;
    private bool primaryDragging;
    private Vector2 primaryDownScreen;
    private Vector2 lastPrimaryScreen;
    private bool middleDragging;
    private Vector2? lastMiddleScreen;
    private bool orbiting;
    private Vector2? orbitCursor;
    private Vector2 lastCursorNormalized = new(0.5f, 0.5f);
    private bool hasCursorPosition;

    private ulong sampleCounter;
    private bool pendingSampleSync;
    private bool disposed;

    internal ChaosReliefCamera(IEngineContext engine, ChaosReliefField field, double initialWorldX, double initialWorldZ)
    {
        this.engine = engine;
        reliefField = field;
        focusWorldX = ClampWorld(initialWorldX);
        focusWorldZ = ClampWorld(initialWorldZ);
        camera = engine.CameraView.CreateCamera(BuildDescriptor());
    }

    internal double FocusWorldX => focusWorldX;
    internal double FocusWorldZ => focusWorldZ;
    internal Vector3 FocusMapPoint => reliefField.WorldToMap(focusWorldX, focusWorldZ);
    internal float Distance => distance;
    internal float DistanceMetres => (float)(distance * ChaosReliefField.MapUnitMetres);
    internal float YawDegrees => NormalizeDegrees(yawRadians * 180f / MathF.PI);
    internal float PitchDegrees => pitchRadians * 180f / MathF.PI;
    internal float YawRadians => yawRadians;
    internal float PitchRadians => pitchRadians;
    internal CameraDescriptor Descriptor => BuildDescriptor();

    /// <summary>Human-readable zoom scale category for HUD and readouts.</summary>
    internal string ScaleName => distance switch
    {
        <= 18f => "Street approach",
        <= 75f => "Valley sector",
        <= 160f => "Regional",
        _ => "Country",
    };

    /// <summary>Approximate ground span across the vertical viewport at the current focus, in world metres.</summary>
    internal double SpanMetres => 2.0 * distance * ChaosReliefField.MapUnitMetres * Math.Tan(FieldOfViewDegrees * Math.PI / 360.0);

    /// <summary>Unit horizontal forward direction on the X/Z plane (0 yaw = north = -Z).</summary>
    internal Vector2 GroundForward => new(MathF.Sin(yawRadians), -MathF.Cos(yawRadians));

    /// <summary>Unit horizontal right direction on the X/Z plane.</summary>
    internal Vector2 GroundRight => new(MathF.Cos(yawRadians), MathF.Sin(yawRadians));

    /// <summary>Current viewport aspect ratio reported by the Engine host (or 16:9 headless fallback).</summary>
    internal double CurrentAspect()
    {
        CameraSurfaceReadout surface = engine.CameraView.ReadSurface();
        return surface.Reported && surface.CssHeight > 0 ? surface.CssWidth / surface.CssHeight : FallbackAspect;
    }

    internal CameraRay Ray(Vector2 normalizedBottomLeft, double? aspectOverride = null) =>
        CameraQueries.Ray(BuildDescriptor(), aspectOverride ?? CurrentAspect(), normalizedBottomLeft);

    internal CameraProjectionResult Project(Vector3 mapPoint, double? aspectOverride = null) =>
        CameraQueries.Project(BuildDescriptor(), aspectOverride ?? CurrentAspect(), mapPoint);

    internal void Activate()
    {
        engine.CameraView.SetActiveCamera(camera);
        Publish(cut: true);
    }

    internal void Recenter(double worldX, double worldZ, float? setDistance = null, float? setYawDegrees = null, float? setPitchDegrees = null)
    {
        focusWorldX = ClampWorld(worldX);
        focusWorldZ = ClampWorld(worldZ);
        if (setDistance is float d) distance = Math.Clamp(d, MinDistance, MaxDistance);
        if (setYawDegrees is float y) yawRadians = y * MathF.PI / 180f;
        if (setPitchDegrees is float p) pitchRadians = Math.Clamp(p, MinPitchDegrees, MaxPitchDegrees) * MathF.PI / 180f;
        pendingSampleSync = true;
        Publish(cut: true);
    }

    internal void PanByWorldMetres(double dxMetres, double dzMetres)
    {
        focusWorldX = ClampWorld(focusWorldX + dxMetres);
        focusWorldZ = ClampWorld(focusWorldZ + dzMetres);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void SetCamera(float distanceMapUnits, float yawDegrees, float pitchDegrees)
    {
        distance = Math.Clamp(distanceMapUnits, MinDistance, MaxDistance);
        yawRadians = yawDegrees * MathF.PI / 180f;
        pitchRadians = Math.Clamp(pitchDegrees, MinPitchDegrees, MaxPitchDegrees) * MathF.PI / 180f;
        pendingSampleSync = true;
        Publish(cut: true);
    }

    internal void OrbitByDegrees(float deltaYawDegrees, float deltaPitchDegrees)
    {
        Turn(deltaYawDegrees * MathF.PI / 180f, deltaPitchDegrees * MathF.PI / 180f);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void ZoomBySteps(int steps)
    {
        if (steps == 0) return;
        distance = Math.Clamp(distance * MathF.Pow(1.28f, -steps), MinDistance, MaxDistance);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void ZoomToDistance(float distanceMapUnits)
    {
        distance = Math.Clamp(distanceMapUnits, MinDistance, MaxDistance);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    /// <summary>Re-publishes a pending camera jump on the main update loop so stream viewers always receive the cut cleanly.</summary>
    internal bool FlushPendingSample()
    {
        if (!pendingSampleSync) return false;
        pendingSampleSync = false;
        Publish(cut: true);
        return true;
    }

    internal void ClearInput()
    {
        keyPanFwd = keyPanBack = keyPanLeft = keyPanRight = false;
        keyOrbitLeft = keyOrbitRight = keyTiltUp = keyTiltDown = false;
        keyZoomIn = keyZoomOut = false;
        stickPanX = stickPanY = stickOrbitX = stickOrbitY = 0f;
        padZoomIn = padZoomOut = false;
        primaryDown = primaryDragging = middleDragging = orbiting = false;
        orbitCursor = lastMiddleScreen = null;
    }

    /// <summary>Processes one frame of keyboard, pointer, and controller input while the relief map is open.</summary>
    internal ReliefCameraAction ProcessInput(ReadOnlySpan<ProductInputEvent> events, float hostSeconds)
    {
        float dt = Math.Clamp(hostSeconds > 0f ? hostSeconds : (float)SampleIntervalSeconds, 1f / 240f, MaxFrameStepSeconds);
        bool changed = false;
        bool close = false;
        bool back = false;
        bool clearPick = false;
        bool recenter = false;
        bool pickCenter = false;
        bool spacePressed = false;
        bool enterPressed = false;
        bool padPrimary = false;
        int focusStep = 0;
        bool clearFocus = false;
        bool waitRequested = false;
        bool reverseRequested = false;
        bool stepDownRequested = false;
        double? speedPreset = null;
        Vector2? pickScreen = null;
        double aspect = CurrentAspect();

        // Count a press that both arrived and released within one slow frame's batch.
        bool tapPanFwd = false, tapPanBack = false, tapPanLeft = false, tapPanRight = false;
        bool tapOrbitLeft = false, tapOrbitRight = false, tapTiltUp = false, tapTiltDown = false;
        bool tapZoomIn = false, tapZoomOut = false;
        bool tapPadZoomIn = false, tapPadZoomOut = false;

        foreach (ref readonly ProductInputEvent ev in events)
        {
            switch (ev.Kind)
            {
                case InputEventKind.Clear:
                    ClearInput();
                    tapPanFwd = tapPanBack = tapPanLeft = tapPanRight = false;
                    tapOrbitLeft = tapOrbitRight = tapTiltUp = tapTiltDown = false;
                    tapZoomIn = tapZoomOut = tapPadZoomIn = tapPadZoomOut = false;
                    break;

                case InputEventKind.Key when ev.Edge != InputEdge.None:
                {
                    bool pressed = ev.Edge == InputEdge.Pressed;
                    bool down = ev.Edge is InputEdge.Pressed or InputEdge.Held;
                    switch (ev.Keyboard)
                    {
                        case KeyboardControl.KeyW or KeyboardControl.ArrowUp: keyPanFwd = down; if (pressed) tapPanFwd = true; break;
                        case KeyboardControl.KeyS or KeyboardControl.ArrowDown: keyPanBack = down; if (pressed) tapPanBack = true; break;
                        case KeyboardControl.KeyA or KeyboardControl.ArrowLeft: keyPanLeft = down; if (pressed) tapPanLeft = true; break;
                        case KeyboardControl.KeyD or KeyboardControl.ArrowRight: keyPanRight = down; if (pressed) tapPanRight = true; break;
                        case KeyboardControl.KeyQ: keyOrbitLeft = down; if (pressed) tapOrbitLeft = true; break;
                        case KeyboardControl.KeyE: keyOrbitRight = down; if (pressed) tapOrbitRight = true; break;
                        case KeyboardControl.KeyR: keyTiltUp = down; if (pressed) tapTiltUp = true; break;
                        case KeyboardControl.KeyF: keyTiltDown = down; if (pressed) tapTiltDown = true; break;
                        case KeyboardControl.KeyZ or KeyboardControl.Minus: keyZoomOut = down; if (pressed) tapZoomOut = true; break;
                        case KeyboardControl.KeyX or KeyboardControl.Equal: keyZoomIn = down; if (pressed) tapZoomIn = true; break;
                        case KeyboardControl.KeyC or KeyboardControl.Home when pressed: recenter = true; break;
                        case KeyboardControl.KeyP when pressed: pickCenter = true; break;
                        case KeyboardControl.Space when pressed: spacePressed = true; break;
                        case KeyboardControl.Enter when pressed: enterPressed = true; break;
                        case KeyboardControl.Delete when pressed: clearPick = true; break;
                        case KeyboardControl.Backspace or KeyboardControl.Escape when pressed: back = true; break;
                        case KeyboardControl.KeyM when pressed: close = true; break;
                        case KeyboardControl.KeyT when pressed: waitRequested = true; break;
                        case KeyboardControl.KeyU when pressed: reverseRequested = true; break;
                        case KeyboardControl.KeyL when pressed: stepDownRequested = true; break;
                        case KeyboardControl.Digit1 when pressed: speedPreset = 1; break;
                        case KeyboardControl.Digit2 when pressed: speedPreset = 4; break;
                        case KeyboardControl.Digit3 when pressed: speedPreset = 16; break;
                        case KeyboardControl.Digit4 when pressed: speedPreset = 60; break;
                    }
                    break;
                }

                case InputEventKind.ControllerAxis:
                    switch (ev.ControllerAxis)
                    {
                        case ControllerAxis.Axis0: stickPanX = ev.X; break;
                        case ControllerAxis.Axis1: stickPanY = ev.X; break;
                        case ControllerAxis.Axis2: stickOrbitX = ev.X; break;
                        case ControllerAxis.Axis3: stickOrbitY = ev.X; break;
                    }
                    break;

                case InputEventKind.ControllerButton when ev.Edge != InputEdge.None:
                {
                    bool pressed = ev.Edge == InputEdge.Pressed;
                    bool down = ev.Edge is InputEdge.Pressed or InputEdge.Held;
                    switch (ev.ControllerButton)
                    {
                        case ControllerButton.Button4 or ControllerButton.Button6: padZoomOut = down; if (pressed) tapPadZoomOut = true; break;
                        case ControllerButton.Button5 or ControllerButton.Button7: padZoomIn = down; if (pressed) tapPadZoomIn = true; break;
                        case ControllerButton.Button0 when pressed: padPrimary = true; break;
                        case ControllerButton.Button1 when pressed: back = true; break;
                        case ControllerButton.Button2 when pressed: clearPick = true; break;
                        case ControllerButton.Button3 when pressed: recenter = true; break;
                        case ControllerButton.Button8 when pressed: close = true; break;
                        case ControllerButton.Button14 when pressed: focusStep--; break;
                        case ControllerButton.Button15 when pressed: focusStep++; break;
                        case ControllerButton.Button12 or ControllerButton.Button13 when pressed: clearFocus = true; break;
                    }
                    break;
                }

                case InputEventKind.Wheel:
                    distance = Math.Clamp(distance * MathF.Exp(ev.Y * ZoomPerWheelUnit), MinDistance, MaxDistance);
                    changed = true;
                    break;

                case InputEventKind.PointerPosition:
                {
                    Vector2 cur = new(ev.X, ev.Y);
                    lastCursorNormalized = cur;
                    hasCursorPosition = true;

                    if (orbiting)
                    {
                        if (orbitCursor is Vector2 from)
                        {
                            Turn(-(cur.X - from.X) * OrbitRadiansPerViewport, (cur.Y - from.Y) * OrbitRadiansPerViewport);
                            changed = true;
                        }
                        orbitCursor = cur;
                    }

                    if (primaryDown)
                    {
                        if (!primaryDragging && Vector2.Distance(cur, primaryDownScreen) >= DragThresholdNormalized)
                            primaryDragging = true;
                        if (primaryDragging)
                        {
                            if (DragPanBetween(lastPrimaryScreen, cur, aspect)) changed = true;
                            lastPrimaryScreen = cur;
                        }
                    }

                    if (middleDragging)
                    {
                        if (lastMiddleScreen is Vector2 fromMid && DragPanBetween(fromMid, cur, aspect))
                            changed = true;
                        lastMiddleScreen = cur;
                    }
                    break;
                }

                case InputEventKind.PointerDelta:
                    if (orbiting)
                    {
                        Turn(-ev.X * OrbitRadiansPerPointerUnit, -ev.Y * OrbitRadiansPerPointerUnit);
                        changed = true;
                    }
                    else if (middleDragging)
                    {
                        double scale = distance * ChaosReliefField.MapUnitMetres * 0.0022;
                        Vector2 right = GroundRight;
                        Vector2 fwd = GroundForward;
                        focusWorldX = ClampWorld(focusWorldX + (-right.X * ev.X + fwd.X * ev.Y) * scale);
                        focusWorldZ = ClampWorld(focusWorldZ + (-right.Y * ev.X + fwd.Y * ev.Y) * scale);
                        changed = true;
                    }
                    break;

                case InputEventKind.PointerButton when ev.PointerButton == PointerButton.Primary:
                    if (ev.Edge == InputEdge.Pressed)
                    {
                        primaryDown = true;
                        primaryDragging = false;
                        Vector2 pos = ev.HasPosition ? new Vector2(ev.X, ev.Y) : lastCursorNormalized;
                        if (ev.HasPosition)
                        {
                            lastCursorNormalized = pos;
                            hasCursorPosition = true;
                        }
                        primaryDownScreen = pos;
                        lastPrimaryScreen = pos;
                    }
                    else if (ev.Edge == InputEdge.Released)
                    {
                        Vector2 pos = ev.HasPosition ? new Vector2(ev.X, ev.Y) : lastCursorNormalized;
                        if (primaryDown && !primaryDragging && (ev.HasPosition || hasCursorPosition))
                            pickScreen = pos;
                        primaryDown = false;
                        primaryDragging = false;
                    }
                    break;

                case InputEventKind.PointerButton when ev.PointerButton == PointerButton.Secondary:
                    if (ev.Edge == InputEdge.Pressed)
                    {
                        orbiting = true;
                        if (ev.HasPosition)
                        {
                            lastCursorNormalized = new Vector2(ev.X, ev.Y);
                            hasCursorPosition = true;
                        }
                        orbitCursor = hasCursorPosition ? lastCursorNormalized : null;
                    }
                    else if (ev.Edge == InputEdge.Released)
                    {
                        orbiting = false;
                        orbitCursor = null;
                    }
                    break;

                case InputEventKind.PointerButton when ev.PointerButton == PointerButton.Middle:
                    if (ev.Edge == InputEdge.Pressed)
                    {
                        middleDragging = true;
                        if (ev.HasPosition)
                        {
                            lastCursorNormalized = new Vector2(ev.X, ev.Y);
                            hasCursorPosition = true;
                        }
                        lastMiddleScreen = hasCursorPosition ? lastCursorNormalized : null;
                    }
                    else if (ev.Edge == InputEdge.Released)
                    {
                        middleDragging = false;
                        lastMiddleScreen = null;
                    }
                    break;
            }
        }

        // Continuous keyboard + controller pan / orbit / tilt / zoom.
        // Held keys advance by the full slow-frame dt (up to 0.5 s); a press+release tap inside one
        // slow frame counts as a real tap without teleporting a full half-second.
        float tapDt = MathF.Min(dt, MaxTapStepSeconds);
        Vector2 leftStick = ApplyDeadzone(new Vector2(stickPanX, -stickPanY));
        Vector2 rightStick = ApplyDeadzone(new Vector2(stickOrbitX, stickOrbitY));

        float panRightStep = AxisStep(keyPanRight, tapPanRight, keyPanLeft, tapPanLeft, leftStick.X, dt, tapDt);
        float panFwdStep = AxisStep(keyPanFwd, tapPanFwd, keyPanBack, tapPanBack, leftStick.Y, dt, tapDt);
        if (panRightStep != 0f || panFwdStep != 0f)
        {
            Vector2 move = GroundRight * panRightStep + GroundForward * panFwdStep;
            float moveLen = move.Length();
            if (moveLen > dt) move *= dt / moveLen;
            double metresPerSec = distance * ChaosReliefField.MapUnitMetres * KeyPanSpeedFraction;
            focusWorldX = ClampWorld(focusWorldX + move.X * metresPerSec);
            focusWorldZ = ClampWorld(focusWorldZ + move.Y * metresPerSec);
            changed = true;
        }

        float yawStep = AxisStep(keyOrbitLeft, tapOrbitLeft, keyOrbitRight, tapOrbitRight, -rightStick.X, dt, tapDt);
        float pitchStep = AxisStep(keyTiltDown, tapTiltDown, keyTiltUp, tapTiltUp, -rightStick.Y, dt, tapDt);
        float zoomStep = AxisStep(
            keyZoomOut || padZoomOut, tapZoomOut || tapPadZoomOut,
            keyZoomIn || padZoomIn, tapZoomIn || tapPadZoomIn,
            0f, dt, tapDt);

        if (yawStep != 0f || pitchStep != 0f)
        {
            Turn(yawStep * KeyOrbitRadiansPerSecond, pitchStep * KeyPitchRadiansPerSecond);
            changed = true;
        }
        if (zoomStep != 0f)
        {
            distance = Math.Clamp(distance * MathF.Exp(zoomStep * KeyZoomExponentPerSecond), MinDistance, MaxDistance);
            changed = true;
        }

        if (changed) Publish(cut: false);
        return new ReliefCameraAction(
            changed, close, back, clearPick, recenter, pickCenter,
            spacePressed, enterPressed, padPrimary, focusStep, clearFocus,
            waitRequested, reverseRequested, stepDownRequested, speedPreset, pickScreen);
    }

    /// <summary>Moves camera focus so the relief point under <paramref name="fromScreen"/> follows the pointer to <paramref name="toScreen"/>.</summary>
    private bool DragPanBetween(Vector2 fromScreen, Vector2 toScreen, double aspect)
    {
        float planeY = FocusMapPoint.Y;
        CameraDescriptor desc = BuildDescriptor();
        if (!IntersectHorizontalPlane(CameraQueries.Ray(desc, aspect, fromScreen), planeY, out Vector3 a)
            || !IntersectHorizontalPlane(CameraQueries.Ray(desc, aspect, toScreen), planeY, out Vector3 b))
        {
            return false;
        }

        double dx = (a.X - b.X) * ChaosReliefField.MapUnitMetres;
        double dz = (a.Z - b.Z) * ChaosReliefField.MapUnitMetres;
        // Clamp extreme oblique grazing spikes.
        double maxStep = distance * ChaosReliefField.MapUnitMetres * 0.6;
        double len = double.Hypot(dx, dz);
        if (len > maxStep && len > 1e-6)
        {
            dx *= maxStep / len;
            dz *= maxStep / len;
        }
        focusWorldX = ClampWorld(focusWorldX + dx);
        focusWorldZ = ClampWorld(focusWorldZ + dz);
        return true;
    }

    private static bool IntersectHorizontalPlane(CameraRay ray, float planeY, out Vector3 point)
    {
        point = default;
        if (MathF.Abs(ray.Direction.Y) < 1e-4f) return false;
        float t = (planeY - ray.Origin.Y) / ray.Direction.Y;
        if (t <= 0f || t > 2500f) return false;
        point = ray.Origin + ray.Direction * t;
        return true;
    }

    private void Turn(float deltaYawRad, float deltaPitchRad)
    {
        yawRadians = WrapRadians(yawRadians + deltaYawRad);
        pitchRadians = Math.Clamp(pitchRadians + deltaPitchRad, MinPitchDegrees * MathF.PI / 180f, MaxPitchDegrees * MathF.PI / 180f);
    }

    private void Publish(bool cut)
    {
        if (disposed) return;
        sampleCounter++;
        engine.CameraView.UpdateCameraSample(new CameraSampleRequest(
            camera,
            BuildDescriptor(),
            sampleCounter * SampleIntervalSeconds,
            0.0,
            CameraInterpolation.Latest,
            cut ? (byte)1 : (byte)0));
    }

    private CameraDescriptor BuildDescriptor()
    {
        (float sinP, float cosP) = MathF.SinCos(pitchRadians);
        (float sinY, float cosY) = MathF.SinCos(yawRadians);
        Vector3 forward = new(sinY * cosP, sinP, -cosY * cosP);
        Vector3 focus = FocusMapPoint;
        Vector3 eye = focus - forward * distance;
        float near = MathF.Max(0.08f, distance * 0.005f);
        float far = MathF.Max(900f, distance * 3.5f + ChaosReliefField.HalfMap * 4.5f);
        return new CameraDescriptor(
            new CameraPose(eye, pitchRadians * 180f / MathF.PI, yawRadians * 180f / MathF.PI),
            CameraBasisMode.Derived,
            default,
            new CameraProjection(CameraProjectionKind.Perspective, FieldOfViewDegrees, 0.0, near, far),
            CameraViewports.Full);
    }

    private static double ClampWorld(double coord) =>
        Math.Clamp(coord, -ChaosReliefField.HalfWorld, ChaosReliefField.HalfWorld);

    private static float AxisStep(bool heldPos, bool tapPos, bool heldNeg, bool tapNeg, float stick, float heldDt, float tapDt)
    {
        float pos = heldPos ? heldDt : (tapPos ? tapDt : 0f);
        float neg = heldNeg ? heldDt : (tapNeg ? tapDt : 0f);
        return Math.Clamp(pos - neg + stick * heldDt, -heldDt, heldDt);
    }

    private static Vector2 ApplyDeadzone(Vector2 stick)
    {
        float len = stick.Length();
        if (len <= StickDeadzone) return Vector2.Zero;
        float scaled = Math.Clamp((len - StickDeadzone) / (1f - StickDeadzone), 0f, 1f);
        return stick * (scaled / len);
    }

    private static float WrapRadians(float rad)
    {
        float wrapped = MathF.IEEERemainder(rad, MathF.Tau);
        return wrapped;
    }

    private static float NormalizeDegrees(float deg)
    {
        float d = deg % 360f;
        if (d > 180f) d -= 360f;
        if (d <= -180f) d += 360f;
        return d;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        camera.Dispose();
    }
}
