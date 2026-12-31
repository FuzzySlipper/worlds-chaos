using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace Chaos.Map;

/// <summary>Result of ray-picking a relief surface in map/world coordinates.</summary>
internal readonly record struct ReliefCameraSurfaceHit(
    double WorldX,
    double WorldZ,
    Vector3 MapPoint);

/// <summary>
/// Host-supplied terrain, bounds, and tuning configuration for <see cref="ReliefMapCameraRig"/>.
/// Keeps all map camera behaviour independent of any specific game so it can move to Rusty Worlds cleanly.
/// </summary>
internal sealed record ReliefMapCameraConfig(
    double MapUnitMetres,
    double MinWorldX,
    double MaxWorldX,
    double MinWorldZ,
    double MaxWorldZ,
    float HalfMapSpan,
    Func<double, double, float> SampleMapY,
    Func<CameraRay, (bool Hit, ReliefCameraSurfaceHit SurfaceHit)>? TryPickRay = null,
    float MinDistance = 4.5f,
    float DefaultOpenDistance = 58f,
    float MaxDistance = 315f,
    float MinPitchDegrees = -85f,
    float MaxPitchDegrees = -18f,
    float ClosePitchDegrees = -30f,
    float FarPitchDegrees = -76f,
    double FieldOfViewDegrees = 50.0,
    double FallbackAspect = 16.0 / 9.0);

/// <summary>Actions emitted by <see cref="ReliefMapCameraRig"/> when processing one frame of relief-map input.</summary>
internal readonly record struct ReliefCameraAction(
    bool CameraChanged,
    bool CloseRequested,
    bool BackRequested,
    bool ClearPickRequested,
    bool RecenterRequested,
    bool NorthResetRequested,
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
    Vector2? PickAtScreenNormalized,
    Vector2? HoverScreenNormalized,
    bool HoverCleared,
    bool HoverForceCleared = false);

/// <summary>
/// Reusable 3D tabletop/relief map camera rig with Mount &amp; Blade style controls:
/// smooth pointer-anchored wheel zoom with distance-coupled pitch, right- or middle-drag orbit/tilt,
/// north reset, WASD / left-drag / left-stick / switchable screen-edge panning, clean click vs drag
/// discrimination, hover tracking, and automatic traveller follow that detaches on manual pan and
/// reattaches on recenter. Contains zero Chaos-specific types so it can move into Rusty Worlds.
/// </summary>
internal sealed class ReliefMapCameraRig
{
    // Browser host clamps each wheel notch to 64 units; exp(±64 * 0.0031) zooms ~20% per notch.
    private const float ZoomPerWheelUnit = 0.0031f;
    private const float ZoomSmoothRate = 15f;
    private const float ZoomSnapEpsilon = 0.02f;
    private const float OrbitRadiansPerPointerUnit = 0.006f;
    private const float OrbitRadiansPerViewport = MathF.PI * 1.1f;
    private const float KeyPanSpeedFraction = 0.85f;
    private const float EdgePanSpeedFraction = 0.72f;
    private const float EdgeMarginNormalized = 0.035f;
    private const float EdgeFullSpeedMargin = 0.005f;
    private const float EdgePanGraceSeconds = 0.25f;
    private const float KeyOrbitRadiansPerSecond = 1.45f;
    private const float KeyPitchRadiansPerSecond = 1.10f;
    private const float KeyZoomExponentPerSecond = 1.35f;
    private const float DragThresholdNormalized = 0.007f;
    private const float StickDeadzone = 0.16f;
    private const float MaxFrameStepSeconds = 0.5f;
    private const float MaxTapStepSeconds = 0.12f;
    private const double SampleIntervalSeconds = 1.0 / 60.0;

    private readonly ReliefMapCameraConfig config;
    private readonly Func<double> readAspect;

    private double focusWorldX;
    private double focusWorldZ;
    private float distance;
    private float targetDistance;
    private float yawRadians;
    private float manualPitchOffsetRadians;
    private float pitchRadians;
    private bool followingTraveller = true;
    private bool edgePanEnabled = true;

    // Pointer-anchored smooth zoom state
    private bool hasZoomAnchor;
    private Vector2 zoomAnchorScreen;
    private Vector3 zoomAnchorMapPoint;

    // Held keyboard states
    private bool keyPanFwd, keyPanBack, keyPanLeft, keyPanRight;
    private bool keyOrbitLeft, keyOrbitRight, keyTiltUp, keyTiltDown;
    private bool keyZoomIn, keyZoomOut;

    // Held controller states
    private float stickPanX, stickPanY;
    private float stickOrbitX, stickOrbitY;
    private bool padZoomIn, padZoomOut;

    // Pointer states (left-drag pan / click send, right- or middle-drag orbit, hover)
    private bool primaryDown;
    private bool primaryDragging;
    private Vector2 primaryDownScreen;
    private Vector2 lastPrimaryScreen;
    private bool secondaryDown;
    private bool middleDown;
    private Vector2? orbitCursor;
    private Vector2 lastCursorNormalized = new(0.5f, 0.5f);
    private bool hasCursorPosition;
    private bool hasActiveCanvasPointer;
    private bool edgePanArmed = true;
    private float edgePanGraceRemaining;
    private Vector2? hoverScreenNormalized;

    internal ReliefMapCameraRig(
        ReliefMapCameraConfig config,
        Func<double> readAspect,
        double initialWorldX,
        double initialWorldZ)
    {
        this.config = config;
        this.readAspect = readAspect;
        focusWorldX = ClampWorldX(initialWorldX);
        focusWorldZ = ClampWorldZ(initialWorldZ);
        distance = Math.Clamp(config.DefaultOpenDistance, config.MinDistance, config.MaxDistance);
        targetDistance = distance;
        pitchRadians = ComputePitchRadians(distance, 0f);
    }

    internal ReliefMapCameraConfig Config => config;
    internal double FocusWorldX => focusWorldX;
    internal double FocusWorldZ => focusWorldZ;
    internal Vector3 FocusMapPoint => WorldToMap(focusWorldX, focusWorldZ);
    internal float Distance => distance;
    internal float TargetDistance => targetDistance;
    internal float DistanceMetres => (float)(distance * config.MapUnitMetres);
    internal float YawDegrees => NormalizeDegrees(yawRadians * 180f / MathF.PI);
    internal float PitchDegrees => pitchRadians * 180f / MathF.PI;
    internal float YawRadians => yawRadians;
    internal float PitchRadians => pitchRadians;
    internal bool FollowingTraveller => followingTraveller;
    internal bool EdgePanEnabled { get => edgePanEnabled; set => edgePanEnabled = value; }
    internal bool HasPendingSmoothing => MathF.Abs(targetDistance - distance) > ZoomSnapEpsilon;
    internal Vector2? HoverScreenNormalized => hoverScreenNormalized;
    internal CameraDescriptor Descriptor => BuildDescriptor();

    /// <summary>Approximate ground span across the vertical viewport at the current focus, in world metres.</summary>
    internal double SpanMetres =>
        2.0 * distance * config.MapUnitMetres * Math.Tan(config.FieldOfViewDegrees * Math.PI / 360.0);

    /// <summary>Unit horizontal forward direction on the X/Z plane (0 yaw = north = -Z).</summary>
    internal Vector2 GroundForward => new(MathF.Sin(yawRadians), -MathF.Cos(yawRadians));

    /// <summary>Unit horizontal right direction on the X/Z plane.</summary>
    internal Vector2 GroundRight => new(MathF.Cos(yawRadians), MathF.Sin(yawRadians));

    private bool Orbiting => secondaryDown || middleDown;

    internal double CurrentAspect()
    {
        double aspect = readAspect();
        return double.IsFinite(aspect) && aspect > 0.1 ? aspect : config.FallbackAspect;
    }

    internal CameraRay Ray(Vector2 normalizedBottomLeft, double? aspectOverride = null) =>
        CameraQueries.Ray(BuildDescriptor(), aspectOverride ?? CurrentAspect(), normalizedBottomLeft);

    internal CameraProjectionResult Project(Vector3 mapPoint, double? aspectOverride = null) =>
        CameraQueries.Project(BuildDescriptor(), aspectOverride ?? CurrentAspect(), mapPoint);

    /// <summary>
    /// Places the camera focus and optional distance/yaw/pitch immediately.
    /// Detaches traveller follow unless <paramref name="attachFollow"/> is true.
    /// </summary>
    internal void Recenter(
        double worldX,
        double worldZ,
        float? setDistance = null,
        float? setYawDegrees = null,
        float? setPitchDegrees = null,
        bool attachFollow = false)
    {
        focusWorldX = ClampWorldX(worldX);
        focusWorldZ = ClampWorldZ(worldZ);
        hasZoomAnchor = false;
        followingTraveller = attachFollow;

        if (setDistance is float d)
        {
            distance = Math.Clamp(d, config.MinDistance, config.MaxDistance);
            targetDistance = distance;
        }
        if (setYawDegrees is float y)
            yawRadians = WrapRadians(y * MathF.PI / 180f);

        if (setPitchDegrees is float p)
        {
            float clamped = Math.Clamp(p, config.MinPitchDegrees, config.MaxPitchDegrees) * MathF.PI / 180f;
            manualPitchOffsetRadians = clamped - BaselinePitchRadians(distance);
            pitchRadians = clamped;
        }
        else if (setDistance is not null)
        {
            manualPitchOffsetRadians = 0f;
            pitchRadians = ComputePitchRadians(distance, 0f);
        }
    }

    /// <summary>Recenters on the traveller and re-enables automatic follow while keeping current zoom and orientation.</summary>
    internal void ReattachFollow(double worldX, double worldZ, float? setDistance = null, float? setYawDegrees = null, float? setPitchDegrees = null) =>
        Recenter(worldX, worldZ, setDistance, setYawDegrees, setPitchDegrees, attachFollow: true);

    /// <summary>Moves camera focus along with a moving traveller while <see cref="FollowingTraveller"/> is enabled.</summary>
    internal bool FollowTraveller(double worldX, double worldZ)
    {
        if (!followingTraveller) return false;
        double clampedX = ClampWorldX(worldX);
        double clampedZ = ClampWorldZ(worldZ);
        if (double.Hypot(clampedX - focusWorldX, clampedZ - focusWorldZ) <= 1e-4)
            return false;
        focusWorldX = clampedX;
        focusWorldZ = clampedZ;
        hasZoomAnchor = false;
        return true;
    }

    internal void ResetNorth()
    {
        yawRadians = 0f;
        hasZoomAnchor = false;
    }

    internal void PanByWorldMetres(double dxMetres, double dzMetres)
    {
        focusWorldX = ClampWorldX(focusWorldX + dxMetres);
        focusWorldZ = ClampWorldZ(focusWorldZ + dzMetres);
        hasZoomAnchor = false;
        followingTraveller = false;
    }

    internal void SetCamera(float distanceMapUnits, float yawDegrees, float pitchDegrees)
    {
        distance = Math.Clamp(distanceMapUnits, config.MinDistance, config.MaxDistance);
        targetDistance = distance;
        yawRadians = WrapRadians(yawDegrees * MathF.PI / 180f);
        float clamped = Math.Clamp(pitchDegrees, config.MinPitchDegrees, config.MaxPitchDegrees) * MathF.PI / 180f;
        manualPitchOffsetRadians = clamped - BaselinePitchRadians(distance);
        pitchRadians = clamped;
        hasZoomAnchor = false;
    }

    internal void OrbitByDegrees(float deltaYawDegrees, float deltaPitchDegrees)
    {
        Turn(deltaYawDegrees * MathF.PI / 180f, deltaPitchDegrees * MathF.PI / 180f);
        hasZoomAnchor = false;
    }

    internal void ZoomBySteps(int steps)
    {
        if (steps == 0) return;
        distance = Math.Clamp(distance * MathF.Pow(1.28f, -steps), config.MinDistance, config.MaxDistance);
        targetDistance = distance;
        pitchRadians = ComputePitchRadians(distance, manualPitchOffsetRadians);
        hasZoomAnchor = false;
    }

    internal void ZoomToDistance(float distanceMapUnits)
    {
        distance = Math.Clamp(distanceMapUnits, config.MinDistance, config.MaxDistance);
        targetDistance = distance;
        pitchRadians = ComputePitchRadians(distance, manualPitchOffsetRadians);
        hasZoomAnchor = false;
    }

    internal void ClearInput()
    {
        keyPanFwd = keyPanBack = keyPanLeft = keyPanRight = false;
        keyOrbitLeft = keyOrbitRight = keyTiltUp = keyTiltDown = false;
        keyZoomIn = keyZoomOut = false;
        stickPanX = stickPanY = stickOrbitX = stickOrbitY = 0f;
        padZoomIn = padZoomOut = false;
        primaryDown = primaryDragging = secondaryDown = middleDown = false;
        orbitCursor = null;
        hasActiveCanvasPointer = false;
        edgePanArmed = false;
        edgePanGraceRemaining = EdgePanGraceSeconds;
        hoverScreenNormalized = null;
    }

    internal void NotifyPointerLeave()
    {
        hasActiveCanvasPointer = false;
        hoverScreenNormalized = null;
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
        bool northReset = false;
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
        bool hoverCleared = false;
        bool hoverForceCleared = false;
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
                    hoverCleared = true;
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
                        case KeyboardControl.KeyN when pressed: northReset = true; break;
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
                {
                    Vector2 cursorScreen = hasCursorPosition ? lastCursorNormalized : new Vector2(0.5f, 0.5f);
                    CaptureZoomAnchor(cursorScreen, aspect);
                    targetDistance = Math.Clamp(targetDistance * MathF.Exp(ev.Y * ZoomPerWheelUnit), config.MinDistance, config.MaxDistance);
                    changed = true;
                    break;
                }

                case InputEventKind.PointerPosition:
                {
                    Vector2 cur = new(ev.X, ev.Y);
                    lastCursorNormalized = cur;
                    hasCursorPosition = true;
                    hasActiveCanvasPointer = true;
                    if (!edgePanArmed && cur.X >= EdgeMarginNormalized && cur.X <= 1f - EdgeMarginNormalized
                        && cur.Y >= EdgeMarginNormalized && cur.Y <= 1f - EdgeMarginNormalized)
                    {
                        edgePanArmed = true;
                    }

                    if (Orbiting)
                    {
                        if (orbitCursor is Vector2 from)
                        {
                            Turn(-(cur.X - from.X) * OrbitRadiansPerViewport, (cur.Y - from.Y) * OrbitRadiansPerViewport);
                            hasZoomAnchor = false;
                            changed = true;
                        }
                        orbitCursor = cur;
                        hoverScreenNormalized = null;
                    }

                    if (primaryDown)
                    {
                        if (!primaryDragging && Vector2.Distance(cur, primaryDownScreen) >= DragThresholdNormalized)
                        {
                            primaryDragging = true;
                            hoverScreenNormalized = null;
                            hoverCleared = true;
                            hoverForceCleared = true;
                        }
                        if (primaryDragging)
                        {
                            if (DragPanBetween(lastPrimaryScreen, cur, aspect))
                            {
                                followingTraveller = false;
                                hasZoomAnchor = false;
                                changed = true;
                            }
                            lastPrimaryScreen = cur;
                        }
                    }

                    if (!primaryDown && !Orbiting)
                        hoverScreenNormalized = cur;
                    break;
                }

                case InputEventKind.PointerDelta:
                    if (Orbiting)
                    {
                        Turn(-ev.X * OrbitRadiansPerPointerUnit, -ev.Y * OrbitRadiansPerPointerUnit);
                        hasZoomAnchor = false;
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
                            hasActiveCanvasPointer = true;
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
                        if (!Orbiting && hasActiveCanvasPointer)
                            hoverScreenNormalized = pos;
                    }
                    break;

                case InputEventKind.PointerButton when ev.PointerButton is PointerButton.Secondary or PointerButton.Middle:
                {
                    bool isSecondary = ev.PointerButton == PointerButton.Secondary;
                    if (ev.Edge == InputEdge.Pressed)
                    {
                        bool wasOrbiting = Orbiting;
                        if (isSecondary) secondaryDown = true;
                        else middleDown = true;
                        if (ev.HasPosition)
                        {
                            lastCursorNormalized = new Vector2(ev.X, ev.Y);
                            hasCursorPosition = true;
                            hasActiveCanvasPointer = true;
                        }
                        if (!wasOrbiting)
                            orbitCursor = hasCursorPosition ? lastCursorNormalized : null;
                        hoverScreenNormalized = null;
                        hoverCleared = true;
                        hoverForceCleared = true;
                    }
                    else if (ev.Edge == InputEdge.Released)
                    {
                        if (isSecondary) secondaryDown = false;
                        else middleDown = false;
                        if (!Orbiting)
                        {
                            orbitCursor = null;
                            if (!primaryDown && hasActiveCanvasPointer)
                                hoverScreenNormalized = lastCursorNormalized;
                        }
                    }
                    break;
                }
            }
        }

        // Continuous keyboard + controller pan / orbit / tilt / zoom + switchable screen-edge pan.
        float tapDt = MathF.Min(dt, MaxTapStepSeconds);
        Vector2 leftStick = ApplyDeadzone(new Vector2(stickPanX, -stickPanY));
        Vector2 rightStick = ApplyDeadzone(new Vector2(stickOrbitX, stickOrbitY));

        float panRightStep = AxisStep(keyPanRight, tapPanRight, keyPanLeft, tapPanLeft, leftStick.X, dt, tapDt);
        float panFwdStep = AxisStep(keyPanFwd, tapPanFwd, keyPanBack, tapPanBack, leftStick.Y, dt, tapDt);
        bool allowEdgePanThisFrame = edgePanArmed && edgePanGraceRemaining <= 0f;
        if (edgePanGraceRemaining > 0f)
            edgePanGraceRemaining = MathF.Max(0f, edgePanGraceRemaining - dt);

        if (panRightStep != 0f || panFwdStep != 0f)
        {
            Vector2 move = GroundRight * panRightStep + GroundForward * panFwdStep;
            float moveLen = move.Length();
            if (moveLen > dt) move *= dt / moveLen;
            double metresPerSec = distance * config.MapUnitMetres * KeyPanSpeedFraction;
            focusWorldX = ClampWorldX(focusWorldX + move.X * metresPerSec);
            focusWorldZ = ClampWorldZ(focusWorldZ + move.Y * metresPerSec);
            followingTraveller = false;
            hasZoomAnchor = false;
            changed = true;
        }
        else if (edgePanEnabled && hasActiveCanvasPointer && allowEdgePanThisFrame && !primaryDown && !Orbiting)
        {
            Vector2 edgeDir = ComputeEdgePan(lastCursorNormalized);
            if (edgeDir.LengthSquared() > 1e-6f)
            {
                Vector2 move = GroundRight * edgeDir.X + GroundForward * edgeDir.Y;
                double metresPerSec = distance * config.MapUnitMetres * EdgePanSpeedFraction;
                focusWorldX = ClampWorldX(focusWorldX + move.X * metresPerSec * dt);
                focusWorldZ = ClampWorldZ(focusWorldZ + move.Y * metresPerSec * dt);
                followingTraveller = false;
                hasZoomAnchor = false;
                changed = true;
            }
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
            hasZoomAnchor = false;
            changed = true;
        }

        if (zoomStep != 0f)
        {
            distance = Math.Clamp(distance * MathF.Exp(zoomStep * KeyZoomExponentPerSecond), config.MinDistance, config.MaxDistance);
            targetDistance = distance;
            pitchRadians = ComputePitchRadians(distance, manualPitchOffsetRadians);
            hasZoomAnchor = false;
            changed = true;
        }

        // Smooth wheel zoom toward the ground point under the pointer with distance-coupled pitch.
        if (MathF.Abs(targetDistance - distance) > 1e-4f)
        {
            float alpha = 1f - MathF.Exp(-ZoomSmoothRate * dt);
            float nextDist = MathF.Abs(targetDistance - distance) <= ZoomSnapEpsilon
                ? targetDistance
                : distance + (targetDistance - distance) * alpha;
            distance = Math.Clamp(nextDist, config.MinDistance, config.MaxDistance);
            pitchRadians = ComputePitchRadians(distance, manualPitchOffsetRadians);

            if (hasZoomAnchor)
            {
                double beforeX = focusWorldX;
                double beforeZ = focusWorldZ;
                ApplyPointerZoomAnchor(aspect);
                if (double.Hypot(focusWorldX - beforeX, focusWorldZ - beforeZ) > 0.5)
                    followingTraveller = false;
            }

            if (MathF.Abs(targetDistance - distance) <= ZoomSnapEpsilon)
            {
                distance = targetDistance;
                pitchRadians = ComputePitchRadians(distance, manualPitchOffsetRadians);
                if (hasZoomAnchor) ApplyPointerZoomAnchor(aspect);
                hasZoomAnchor = false;
            }
            changed = true;
        }

        return new ReliefCameraAction(
            changed, close, back, clearPick, recenter, northReset, pickCenter,
            spacePressed, enterPressed, padPrimary, focusStep, clearFocus,
            waitRequested, reverseRequested, stepDownRequested, speedPreset,
            pickScreen, hoverScreenNormalized, hoverCleared, hoverForceCleared);
    }

    internal CameraDescriptor BuildDescriptor()
    {
        (float sinP, float cosP) = MathF.SinCos(pitchRadians);
        (float sinY, float cosY) = MathF.SinCos(yawRadians);
        Vector3 forward = new(sinY * cosP, sinP, -cosY * cosP);
        Vector3 focus = FocusMapPoint;
        Vector3 eye = focus - forward * distance;
        float near = MathF.Max(0.08f, distance * 0.005f);
        float far = MathF.Max(900f, distance * 3.5f + config.HalfMapSpan * 4.5f);
        return new CameraDescriptor(
            new CameraPose(eye, pitchRadians * 180f / MathF.PI, yawRadians * 180f / MathF.PI),
            CameraBasisMode.Derived,
            default,
            new CameraProjection(CameraProjectionKind.Perspective, config.FieldOfViewDegrees, 0.0, near, far),
            CameraViewports.Full);
    }

    private void CaptureZoomAnchor(Vector2 cursorScreen, double aspect)
    {
        if (hasZoomAnchor && Vector2.Distance(cursorScreen, zoomAnchorScreen) <= 0.005f)
            return;

        CameraRay ray = CameraQueries.Ray(BuildDescriptor(), aspect, cursorScreen);
        if (config.TryPickRay is not null)
        {
            (bool hit, ReliefCameraSurfaceHit surfaceHit) = config.TryPickRay(ray);
            if (hit)
            {
                zoomAnchorScreen = cursorScreen;
                zoomAnchorMapPoint = surfaceHit.MapPoint;
                hasZoomAnchor = true;
                return;
            }
        }

        if (IntersectHorizontalPlane(ray, FocusMapPoint.Y, out Vector3 planeHit))
        {
            zoomAnchorScreen = cursorScreen;
            zoomAnchorMapPoint = planeHit;
            hasZoomAnchor = true;
            return;
        }

        hasZoomAnchor = false;
    }

    private void ApplyPointerZoomAnchor(double aspect)
    {
        // Two passes converge to sub-pixel accuracy even across varying terrain elevation under focus.
        for (int pass = 0; pass < 2; pass++)
        {
            CameraRay ray = CameraQueries.Ray(BuildDescriptor(), aspect, zoomAnchorScreen);
            if (!IntersectHorizontalPlane(ray, zoomAnchorMapPoint.Y, out Vector3 currentUnderCursor))
                return;

            double dx = (zoomAnchorMapPoint.X - currentUnderCursor.X) * config.MapUnitMetres;
            double dz = (zoomAnchorMapPoint.Z - currentUnderCursor.Z) * config.MapUnitMetres;
            focusWorldX = ClampWorldX(focusWorldX + dx);
            focusWorldZ = ClampWorldZ(focusWorldZ + dz);
        }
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

        double dx = (a.X - b.X) * config.MapUnitMetres;
        double dz = (a.Z - b.Z) * config.MapUnitMetres;
        double maxStep = distance * config.MapUnitMetres * 0.6;
        double len = double.Hypot(dx, dz);
        if (len > maxStep && len > 1e-6)
        {
            dx *= maxStep / len;
            dz *= maxStep / len;
        }
        focusWorldX = ClampWorldX(focusWorldX + dx);
        focusWorldZ = ClampWorldZ(focusWorldZ + dz);
        return true;
    }

    private static Vector2 ComputeEdgePan(Vector2 cursor)
    {
        if (cursor.X < 0f || cursor.X > 1f || cursor.Y < 0f || cursor.Y > 1f)
            return Vector2.Zero;

        float right = 0f;
        if (cursor.X < EdgeMarginNormalized)
            right = -EdgeWeight(EdgeMarginNormalized - cursor.X);
        else if (cursor.X > 1f - EdgeMarginNormalized)
            right = EdgeWeight(cursor.X - (1f - EdgeMarginNormalized));

        // Bottom-left normalized Y: near 1.0 is top edge (+forward), near 0.0 is bottom edge (-forward).
        float forward = 0f;
        if (cursor.Y > 1f - EdgeMarginNormalized)
            forward = EdgeWeight(cursor.Y - (1f - EdgeMarginNormalized));
        else if (cursor.Y < EdgeMarginNormalized)
            forward = -EdgeWeight(EdgeMarginNormalized - cursor.Y);

        Vector2 dir = new(right, forward);
        float len = dir.Length();
        return len > 1f ? dir / len : dir;
    }

    private static float EdgeWeight(float penetration) =>
        Math.Clamp(penetration / MathF.Max(EdgeMarginNormalized - EdgeFullSpeedMargin, 1e-4f), 0f, 1f);

    private void Turn(float deltaYawRad, float deltaPitchRad)
    {
        yawRadians = WrapRadians(yawRadians + deltaYawRad);
        float basePitch = BaselinePitchRadians(distance);
        float minPitch = config.MinPitchDegrees * MathF.PI / 180f;
        float maxPitch = config.MaxPitchDegrees * MathF.PI / 180f;
        float nextPitch = Math.Clamp(basePitch + manualPitchOffsetRadians + deltaPitchRad, minPitch, maxPitch);
        manualPitchOffsetRadians = nextPitch - basePitch;
        pitchRadians = nextPitch;
    }

    private float BaselinePitchRadians(float dist)
    {
        float logMin = MathF.Log(MathF.Max(config.MinDistance, 0.01f));
        float logMax = MathF.Log(MathF.Max(config.MaxDistance, config.MinDistance + 0.01f));
        float frac = Math.Clamp((MathF.Log(MathF.Max(dist, 0.01f)) - logMin) / MathF.Max(logMax - logMin, 1e-4f), 0f, 1f);
        float deg = config.ClosePitchDegrees + (config.FarPitchDegrees - config.ClosePitchDegrees) * frac;
        return deg * MathF.PI / 180f;
    }

    private float ComputePitchRadians(float dist, float manualOffsetRad)
    {
        float minPitch = config.MinPitchDegrees * MathF.PI / 180f;
        float maxPitch = config.MaxPitchDegrees * MathF.PI / 180f;
        return Math.Clamp(BaselinePitchRadians(dist) + manualOffsetRad, minPitch, maxPitch);
    }

    private Vector3 WorldToMap(double worldX, double worldZ) =>
        new((float)(worldX / config.MapUnitMetres), config.SampleMapY(worldX, worldZ), (float)(worldZ / config.MapUnitMetres));

    private double ClampWorldX(double x) => Math.Clamp(x, config.MinWorldX, config.MaxWorldX);
    private double ClampWorldZ(double z) => Math.Clamp(z, config.MinWorldZ, config.MaxWorldZ);

    private static bool IntersectHorizontalPlane(CameraRay ray, float planeY, out Vector3 point)
    {
        point = default;
        if (MathF.Abs(ray.Direction.Y) < 1e-4f) return false;
        float t = (planeY - ray.Origin.Y) / ray.Direction.Y;
        if (t <= 0f || t > 2500f) return false;
        point = ray.Origin + ray.Direction * t;
        return true;
    }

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

    private static float WrapRadians(float rad) => MathF.IEEERemainder(rad, MathF.Tau);

    private static float NormalizeDegrees(float deg)
    {
        float d = deg % 360f;
        if (d > 180f) d -= 360f;
        if (d <= -180f) d += 360f;
        return d;
    }
}
