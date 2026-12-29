using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Flying;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Chaos.Player;

/// <summary>
/// The first-person body and camera: the Engine reads the controls, turns the view and moves the capsule one admitted
/// step at a time; this class keeps where the body is and which way it looks.
/// Look runs on host time, so turning keeps its speed while the world holds.
/// Provenance: rusty-fptester <c>PlayerController</c>, trimmed to walking, swimming, looking, jumping and crouching. Its
/// sprint, head bob, body events, moving supports and recovery from being stuck stay there until a scene needs them.
/// </summary>
internal sealed class PlayerBody : IDisposable
{
    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly PlayerTuning tuning;
    private readonly CharacterControllerConfig walking;
    private readonly FpsInput input;
    private readonly Camera camera;
    private CharacterMotion motion;
    private LookState look;
    private ulong commandSequence;
    private bool jumpPending, crouches, bends;
    private bool cut, apart;
    private readonly float drawnTo;

    /// <param name="input">The player's keys, sticks and mouse, which stay the same from scene to scene (<see cref="Reads"/>).</param>
    /// <param name="drawnTo">How far off anything is drawn, in metres.</param>
    internal PlayerBody(IEngineContext engine, SpatialSession session, PlayerTuning tuning, FpsInput input, float drawnTo = 120)
    {
        this.drawnTo = drawnTo;
        this.engine = engine;
        this.session = session;
        this.tuning = tuning;
        this.input = input;
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        walking = standard with
        {
            Shape = standard.Shape with { StandingHeight = tuning.Height, CrouchedHeight = tuning.CrouchedHeight, Radius = tuning.Radius },
            Ground = standard.Ground with { ForwardSpeed = tuning.Speed, BackwardSpeed = tuning.Speed, StrafeSpeed = tuning.Speed },
            Air = standard.Air with { MaximumSpeed = tuning.Speed, WishSpeedCap = tuning.Speed },
            Vertical = standard.Vertical with { Gravity = tuning.Gravity, JumpSpeed = tuning.JumpSpeed },
        };
        engine.Spatial.ValidateCharacterControllerConfig(walking);
        Place(Vector3.Zero, 0);
        camera = engine.CameraView.CreateCamera(Descriptor(new CameraPose(Eyes, PitchDegrees, YawDegrees)));
        engine.CameraView.SetActiveCamera(camera);
    }

    /// <summary>
    /// How the Engine reads the player's controls here: walking, looking, jumping and crouching, each of which they can give another
    /// key. For using things the keys are the game's own, and there is no running.
    /// </summary>
    internal static FpsInputConfig Reads(PlayerTuning tuning, IReadOnlyList<string> afoot) => FpsInputConfig.Standard with
    {
        Bindings = FpsInputBindings.Standard with
        {
            CrouchKey = KeyboardControl.KeyC, SprintKey = KeyboardControl.None, SprintButton = ControllerButton.None,
        },
        PointerLookConfig = FpsInputConfig.Standard.PointerLookConfig with
        {
            HorizontalRadiansPerUnit = tuning.PointerRadiansPerUnit,
            VerticalRadiansPerUnit = tuning.PointerRadiansPerUnit,
        },
        FieldOfViewDegrees = tuning.FieldOfViewDegrees,
        CrouchSwitching = PlayerActionSwitching.Switch,
        Sets = afoot,
    };

    /// <summary>The middle of the capsule.</summary>
    internal Vector3 Position { get; private set; }
    internal Camera Camera => camera;
    internal float? PortraitFov { get; set; }
    internal float ViewFov => PortraitFov ?? input.FieldOfView(tuning.FieldOfViewDegrees);
    internal Vector3 Feet => Position - Vector3.UnitY * (Size.Height / 2);
    internal Vector3 Eyes => Position + Vector3.UnitY * (Size.Height / 2 - tuning.EyeBelowTop);
    internal Gaze Gaze => new(Eyes, Forward);
    internal bool Grounded => motion.Grounded;
    internal float FallSpeed => MathF.Max(0, -motion.ControlledVelocity.Y - motion.ExternalVelocity.Y);

    /// <summary>Whether they swam in the last step.</summary>
    internal bool Swims { get; private set; }
    /// <summary>The steepest slope it can stand on, in radians.</summary>
    internal float Steepest => (float)walking.Surface.MaximumSlopeRadians;
    internal LookState Looks => look;
    internal bool Crouched => motion.Stance == CharacterStance.Crouched;

    /// <summary>The room the body takes as it is now, and what it takes upright.</summary>
    internal BodySize Size => new(tuning.Radius, Crouched ? tuning.CrouchedHeight : tuning.Height);
    internal BodySize Upright => new(tuning.Radius, tuning.Height);

    /// <summary>Whether it was asked to crouch or stand up, and is about to.</summary>
    internal bool Bending => bends;

    /// <summary>Whether something was asked of the body that begins at its next step: a jump, a crouch or standing up.</summary>
    internal bool AboutTo => jumpPending || bends;

    /// <summary>Whether the body has yet to come to rest across the floor.</summary>
    internal bool Moving => Across(motion.ControlledVelocity) || Across(motion.ExternalVelocity);

    /// <summary>Everything there is to the body and the view, to the last digit.</summary>
    internal string Everything => $"{Position} {motion.ControlledVelocity} {motion.ExternalVelocity} {motion.Grounded} {motion.Stance} {crouches} {jumpPending} {look.YawRadians:R} {look.PitchRadians:R}";

    /// <summary>Whether it is off the floor, or about to leave it for a jump that was asked for.</summary>
    internal bool InTheAir => jumpPending || !motion.Grounded && !Swims;
    internal float YawDegrees => look.YawRadians * 180 / MathF.PI;
    internal float PitchDegrees => look.PitchRadians * 180 / MathF.PI;

    /// <summary>Which way the player looks, one metre long.</summary>
    internal Vector3 Forward
    {
        get
        {
            (float sin, float cos) = MathF.SinCos(look.PitchRadians);
            return new Vector3(MathF.Sin(look.YawRadians) * cos, sin, -MathF.Cos(look.YawRadians) * cos);
        }
    }

    /// <summary>
    /// What helps them keep the view on something, or null: given how far they turned it, to the right and up in radians, how long
    /// the update is and whether they walk, it says how far the view turns.
    /// </summary>
    internal Func<Vector2, float, bool, Vector2>? Helped { get; set; }

    /// <summary>
    /// Takes in what the player did and turns the view. Call it at every update, whether or not the world steps. An update can come in
    /// several pieces, and then its time, for which a stick turns the view, belongs to the last.
    /// </summary>
    internal FpsInputFrame ReadInput(ReadOnlySpan<ProductInputEvent> events, float hostSeconds)
    {
        FpsInputFrame frame = input.Consume(events, hostSeconds);
        // Turning by nothing would round the view, so that it isn't quite where it was.
        LookState turned = frame.ControllerLookRadians == Vector2.Zero && frame.PointerDelta == Vector2.Zero ? look : input.IntegrateLook(look, frame).After;
        Vector2 by = new(MathF.IEEERemainder(turned.YawRadians - look.YawRadians, MathF.Tau), turned.PitchRadians - look.PitchRadians);
        if (Helped?.Invoke(by, hostSeconds, frame.Movement != Vector2.Zero) is Vector2 helped && helped != by) TurnBy(helped);
        else look = turned;
        return frame;
    }

    /// <summary>One admitted step of the body, in the water that it swims in, if any.</summary>
    internal void Step(FpsInputFrame frame, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles = default,
        CharacterMovementRequest water = default, Vector3 externalVelocity = default)
    {
        Swims = water.Mode == CharacterMovementMode.Swimming;
        bool hasPush = externalVelocity.LengthSquared() > 1e-8f;
        Vector3 clampedExternal = hasPush ? ClampExternalVelocity(externalVelocity, seconds) : Vector3.Zero;
        CharacterStepReceipt moved = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(session, Position, motion, default,
            obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, walking,
            new CharacterControllerCommand(water, frame.Movement, look.YawRadians, jumpPending, frame.JumpHeld, crouches,
                clampedExternal, Vector3.Zero, seconds, ++commandSequence)));
        jumpPending = bends = false;
        Position = moved.Transform.Translation;
        // Worlds.Doing.Goes() already integrates knockback across ticks; clear residual external velocity
        // after each swept push step so the player does not keep coasting out of melee reach.
        motion = hasPush ? moved.Motion with { ExternalVelocity = Vector3.Zero } : moved.Motion;
    }

    private Vector3 ClampExternalVelocity(Vector3 velocity, float seconds)
    {
        if (velocity.LengthSquared() <= 1e-8f) return Vector3.Zero;
        float dt = MathF.Max(seconds, 1f / 120f);
        float maxSpeed = MathF.Min(18f, (float)(walking.Solver.MaximumDisplacementPerStep / dt) * 0.85f);
        float speed = velocity.Length();
        return speed > maxSpeed ? velocity * (maxSpeed / speed) : velocity;
    }

    /// <summary>The scene's origin has moved. The body goes on as it went, and the view doesn't glide after it.</summary>
    internal void MoveOrigin(Vector3 by) => (Position, motion, cut) = (Position + by, motion.Rebased(by), true);

    /// <summary>
    /// Sets the body down at rest with its feet here. Yaw 0 faces -Z. A jump, a crouch or standing up that was asked for and hasn't
    /// begun lapses, for whether there is room for it was asked where they were.
    /// </summary>
    /// <param name="feet">Where its feet are.</param>
    /// <param name="yawDegrees">Which way it faces.</param>
    /// <param name="onFloor">Whether they are known to be on the floor. Otherwise it falls the last little way.</param>
    /// <param name="crouched">Whether it is crouched. Null is as it is now.</param>
    internal void Place(Vector3 feet, float yawDegrees, bool onFloor = false, bool? crouched = null)
    {
        motion = motion with { Stance = crouched ?? Crouched ? CharacterStance.Crouched : CharacterStance.Standing };
        Position = feet + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
        motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, onFloor, motion.Stance, 0, 0, 0, false, 0,
            Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, Position.Y, Position.Y, 0, 0);
        look = new LookState(yawDegrees * MathF.PI / 180, 0);
        ReleaseInput();
        (cut, Swims) = (true, false);
    }

    internal void LookBy(double yawDegrees, double pitchDegrees) => TurnBy(new Vector2((float)(yawDegrees * Math.PI / 180), (float)(pitchDegrees * Math.PI / 180)));

    /// <summary>Turns the view so far to the right and up, in radians.</summary>
    private void TurnBy(Vector2 radians) =>
        look = Look.IntegrateClamped(new LookRequest(look, radians,
            input.Config.PointerLookConfig with { HorizontalRadiansPerUnit = 1, VerticalRadiansPerUnit = 1, InvertVertical = false })).After;

    /// <summary>Turns the view to a point.</summary>
    internal void LookAt(Vector3 point) => Face(point - Eyes);

    internal void Face(Vector3 way)
    {
        double yaw = Math.Atan2(way.X, -way.Z) * 180 / Math.PI, pitch = Math.Atan2(way.Y, Math.Sqrt(way.X * way.X + way.Z * way.Z)) * 180 / Math.PI;
        LookBy(Math.IEEERemainder(yaw - YawDegrees, 360), pitch - PitchDegrees);
    }

    /// <summary>Has the body jump at the next step. Whether it may is asked before, in the one list of actions.</summary>
    internal void Jump() => jumpPending = true;

    /// <summary>Has the body crouch or stand up at the next step, with its feet where they are. Whether there is room to is asked before.</summary>
    internal void Crouch(bool down) => (crouches, bends) = (down, down != Crouched);

    /// <summary>Forgets held keys, and what was asked of the body but hasn't begun, so nothing stays pressed across a pause or a restart.</summary>
    internal void ReleaseInput()
    {
        LetGoOfSticks();
        input.Controls.DropAll();
        (jumpPending, bends, crouches) = (false, false, Crouched);
    }

    /// <summary>
    /// Forgets where the sticks are, because they belong to something else for a while: they walk on once they push one anew. A jump
    /// that was asked for still comes. Of the keys the Engine says itself which are held no longer (<see cref="PlayerControls.Live"/>).
    /// </summary>
    internal void LetGoOfSticks() => input.Physical.Clear();

    /// <summary>Forces the next camera publish to snap without interpolation (used when returning from the relief map).</summary>
    internal void SnapCut() => cut = true;

    /// <summary>
    /// Places the camera at the eyes, or where a view is that flies about without the body. Such a view moves on real time and at every
    /// update, and so it is shown as it is, while the body moves with the world's steps and glides from one to the next.
    /// </summary>
    internal void Publish(double worldSeconds, FlyingView? view = null)
    {
        bool flies = view is { IsUp: true };
        CameraPose pose = flies ? view!.Pose : new CameraPose(Eyes, PitchDegrees, YawDegrees);
        engine.CameraView.UpdateCameraSample(new CameraSampleRequest(camera, Descriptor(pose), worldSeconds, flies ? 0 : 1d / 60,
            flies ? CameraInterpolation.Latest : CameraInterpolation.Position, cut || flies != apart ? (byte)1 : (byte)0));
        (cut, apart) = (false, flies);
    }

    /// <summary>Publishes the active camera at an explicit eye position (e.g. free flight) while preserving look pitch/yaw and held keys.</summary>
    internal void PublishAt(Vector3 eyePosition, double worldSeconds)
    {
        CameraPose pose = new(eyePosition, PitchDegrees, YawDegrees);
        engine.CameraView.UpdateCameraSample(new CameraSampleRequest(camera, Descriptor(pose), worldSeconds, 0,
            CameraInterpolation.Latest, cut || !apart ? (byte)1 : (byte)0));
        (cut, apart) = (false, true);
    }

    public void Dispose()
    {
        engine.CameraView.ClearActiveCamera(new ClearActiveCameraRequest(0));
        camera.Dispose();
    }

    /// <summary>A centimetre in a second or less is what is left over from sums, and not movement.</summary>
    private static bool Across(Vector3 velocity) => new Vector2(velocity.X, velocity.Z).LengthSquared() > .0001f;

    private CameraDescriptor Descriptor(CameraPose pose) => new(
        pose,
        CameraBasisMode.Derived, default,
        new CameraProjection(CameraProjectionKind.Perspective, ViewFov, 0, .05, drawnTo),
        new CameraViewport(0, 0, 1, 1), Field.FieldKit.VerticalFieldOfView);
}
