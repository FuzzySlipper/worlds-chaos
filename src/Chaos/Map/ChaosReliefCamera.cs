using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;

namespace Chaos.Map;

/// <summary>
/// Chaos relief-map camera adapter: wires <see cref="ReliefMapCameraRig"/> to Chaos's
/// <see cref="ChaosReliefField"/> bounds/terrain and Engine <see cref="Camera"/> publishing.
/// Never touches the first-person player camera, physical origin, or terrain streaming centres.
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

    private const double SampleIntervalSeconds = 1.0 / 60.0;

    private readonly IEngineContext engine;
    private readonly ReliefMapCameraRig rig;
    private readonly Camera camera;

    private ulong sampleCounter;
    private bool pendingSampleSync;
    private bool disposed;

    internal ChaosReliefCamera(IEngineContext engine, ChaosReliefField field, double initialWorldX, double initialWorldZ)
    {
        this.engine = engine;
        ReliefMapCameraConfig config = new(
            MapUnitMetres: ChaosReliefField.MapUnitMetres,
            MinWorldX: -ChaosReliefField.HalfWorld,
            MaxWorldX: ChaosReliefField.HalfWorld,
            MinWorldZ: -ChaosReliefField.HalfWorld,
            MaxWorldZ: ChaosReliefField.HalfWorld,
            HalfMapSpan: ChaosReliefField.HalfMap,
            SampleMapY: field.SampleMapY,
            TryPickRay: ray => field.TryPickRay(ray, out ReliefSurfaceHit hit)
                ? (true, new ReliefCameraSurfaceHit(hit.WorldX, hit.WorldZ, hit.MapPoint))
                : (false, default),
            MinDistance: MinDistance,
            DefaultOpenDistance: DefaultOpenDistance,
            MaxDistance: MaxDistance,
            MinPitchDegrees: MinPitchDegrees,
            MaxPitchDegrees: MaxPitchDegrees,
            ClosePitchDegrees: -30f,
            FarPitchDegrees: -76f,
            FieldOfViewDegrees: FieldOfViewDegrees,
            FallbackAspect: FallbackAspect);
        rig = new ReliefMapCameraRig(config, ReadEngineAspect, initialWorldX, initialWorldZ);
        camera = engine.CameraView.CreateCamera(rig.Descriptor);
    }

    internal ReliefMapCameraRig Rig => rig;
    internal double FocusWorldX => rig.FocusWorldX;
    internal double FocusWorldZ => rig.FocusWorldZ;
    internal Vector3 FocusMapPoint => rig.FocusMapPoint;
    internal float Distance => rig.Distance;
    internal float TargetDistance => rig.TargetDistance;
    internal float DistanceMetres => rig.DistanceMetres;
    internal float YawDegrees => rig.YawDegrees;
    internal float PitchDegrees => rig.PitchDegrees;
    internal float YawRadians => rig.YawRadians;
    internal float PitchRadians => rig.PitchRadians;
    internal bool FollowingTraveller => rig.FollowingTraveller;
    internal bool EdgePanEnabled { get => rig.EdgePanEnabled; set => rig.EdgePanEnabled = value; }
    internal bool HasPendingSmoothing => rig.HasPendingSmoothing;
    internal Vector2? HoverScreenNormalized => rig.HoverScreenNormalized;
    internal CameraDescriptor Descriptor => rig.Descriptor;

    /// <summary>Human-readable zoom scale category for HUD and readouts.</summary>
    internal string ScaleName => rig.Distance switch
    {
        <= 18f => "Street approach",
        <= 75f => "Valley sector",
        <= 160f => "Regional",
        _ => "Country",
    };

    /// <summary>Approximate ground span across the vertical viewport at the current focus, in world metres.</summary>
    internal double SpanMetres => rig.SpanMetres;

    /// <summary>Unit horizontal forward direction on the X/Z plane (0 yaw = north = -Z).</summary>
    internal Vector2 GroundForward => rig.GroundForward;

    /// <summary>Unit horizontal right direction on the X/Z plane.</summary>
    internal Vector2 GroundRight => rig.GroundRight;

    /// <summary>Current viewport aspect ratio reported by the Engine host (or 16:9 headless fallback).</summary>
    internal double CurrentAspect() => rig.CurrentAspect();

    internal CameraRay Ray(Vector2 normalizedBottomLeft, double? aspectOverride = null) =>
        rig.Ray(normalizedBottomLeft, aspectOverride);

    internal CameraProjectionResult Project(Vector3 mapPoint, double? aspectOverride = null) =>
        rig.Project(mapPoint, aspectOverride);

    internal void Activate()
    {
        engine.CameraView.SetActiveCamera(camera);
        Publish(cut: true);
    }

    internal void Recenter(double worldX, double worldZ, float? setDistance = null, float? setYawDegrees = null, float? setPitchDegrees = null)
    {
        rig.Recenter(worldX, worldZ, setDistance, setYawDegrees, setPitchDegrees, attachFollow: false);
        pendingSampleSync = true;
        Publish(cut: true);
    }

    internal void ReattachFollow(double worldX, double worldZ, float? setDistance = null, float? setYawDegrees = null, float? setPitchDegrees = null)
    {
        rig.ReattachFollow(worldX, worldZ, setDistance, setYawDegrees, setPitchDegrees);
        pendingSampleSync = true;
        Publish(cut: true);
    }

    internal bool FollowTraveller(double worldX, double worldZ)
    {
        if (!rig.FollowTraveller(worldX, worldZ)) return false;
        Publish(cut: false);
        return true;
    }

    internal void ResetNorth()
    {
        rig.ResetNorth();
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void PanByWorldMetres(double dxMetres, double dzMetres)
    {
        rig.PanByWorldMetres(dxMetres, dzMetres);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void SetCamera(float distanceMapUnits, float yawDegrees, float pitchDegrees)
    {
        rig.SetCamera(distanceMapUnits, yawDegrees, pitchDegrees);
        pendingSampleSync = true;
        Publish(cut: true);
    }

    internal void OrbitByDegrees(float deltaYawDegrees, float deltaPitchDegrees)
    {
        rig.OrbitByDegrees(deltaYawDegrees, deltaPitchDegrees);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void ZoomBySteps(int steps)
    {
        if (steps == 0) return;
        rig.ZoomBySteps(steps);
        pendingSampleSync = true;
        Publish(cut: false);
    }

    internal void ZoomToDistance(float distanceMapUnits)
    {
        rig.ZoomToDistance(distanceMapUnits);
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

    internal void ClearInput() => rig.ClearInput();

    internal void NotifyPointerLeave() => rig.NotifyPointerLeave();

    /// <summary>Processes one frame of keyboard, pointer, and controller input while the relief map is open.</summary>
    internal ReliefCameraAction ProcessInput(ReadOnlySpan<ProductInputEvent> events, float hostSeconds)
    {
        ReliefCameraAction action = rig.ProcessInput(events, hostSeconds);
        if (action.CameraChanged) Publish(cut: false);
        return action;
    }

    private double ReadEngineAspect()
    {
        CameraSurfaceReadout surface = engine.CameraView.ReadSurface();
        return surface.Reported && surface.CssHeight > 0 ? surface.CssWidth / surface.CssHeight : FallbackAspect;
    }

    private void Publish(bool cut)
    {
        if (disposed) return;
        sampleCounter++;
        engine.CameraView.UpdateCameraSample(new CameraSampleRequest(
            camera,
            rig.Descriptor,
            sampleCounter * SampleIntervalSeconds,
            0.0,
            CameraInterpolation.Latest,
            cut ? (byte)1 : (byte)0));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        camera.Dispose();
    }
}
