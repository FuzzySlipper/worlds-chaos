using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Flying;
using RustyWorlds.Moving;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Chaos.Player;

/// <summary>
/// The first-person body and camera: the Engine reads the controls, turns the view and moves the capsule one admitted
/// step at a time; <see cref="OnFoot"/> decides speeds, surface grip, stance requests and real deliberate travel;
/// <see cref="BodyRecovery"/> makes bounded recovery decisions if the Engine refuses unresolved penetration;
/// this class keeps where the body is and which way it looks.
/// Look runs on host time, so turning keeps its speed while the world holds.
/// </summary>
internal sealed class PlayerBody : IDisposable
{
    private readonly IEngineContext engine;
    private readonly SpatialSession session;
    private readonly PlayerTuning tuning;
    private readonly CharacterControllerConfig walking;
    private readonly OnFoot onFoot;
    private readonly BodyRecovery recovery;
    private readonly FpsInput input;
    private readonly Camera camera;
    private CharacterMotion motion;
    private LookState look;
    private ulong commandSequence;
    private bool jumpPending;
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
        onFoot = new OnFoot(tuning.ToMoveTuning(), tuning.MoveRules);
        recovery = new BodyRecovery(tuning.RecoveryRules);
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

    /// <summary>The shared on-foot movement policy, bounded penetration recovery and the facts of the last resolved step.</summary>
    internal OnFoot OnFoot => onFoot;
    internal BodyRecovery Recovery => recovery;
    internal MoveStep LastStep { get; private set; }
    internal RecoveryResult? LastRecovery { get; private set; }
    internal bool StandWaits => onFoot.StandWaits;

    /// <summary>Whether the last resolved step earned real deliberate travel on the ground.</summary>
    internal bool Walking => LastStep.Grounded && LastStep.Travelled > 0f;

    /// <summary>The room the body takes as it is now, and what it takes upright.</summary>
    internal BodySize Size => new(tuning.Radius, Crouched ? tuning.CrouchedHeight : tuning.Height);
    internal BodySize Upright => new(tuning.Radius, tuning.Height);

    /// <summary>Whether it was asked to crouch or stand up, and is about to. Waiting for headroom under a low roof does not keep the world running.</summary>
    internal bool Bending => onFoot.AboutTo;

    /// <summary>Whether something was asked of the body that begins at its next step: a jump, a crouch or standing up.</summary>
    internal bool AboutTo => jumpPending || onFoot.AboutTo;

    /// <summary>Whether the body has yet to come to rest across the floor.</summary>
    internal bool Moving => Across(motion.ControlledVelocity) || !Swims && Across(motion.ExternalVelocity);

    /// <summary>Everything there is to the body and the view, to the last digit.</summary>
    internal string Everything => $"{Position} {motion.ControlledVelocity} {motion.ExternalVelocity} {motion.Grounded} {motion.Stance} {onFoot.WantsCrouch} {jumpPending} {look.YawRadians:R} {look.PitchRadians:R}";

    /// <summary>Whether it is off the floor, or about to leave it for a jump that was asked for. Wedged between steep faces is not in the air.</summary>
    internal bool InTheAir => jumpPending || !motion.Grounded && !motion.Wedged && !Swims;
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
    /// Turns the view on host time after the active screen has had a chance to take the pointer and stick.
    /// </summary>
    internal void ApplyLook(FpsInputFrame frame, float hostSeconds)
    {
        // Turning by nothing would round the view, so that it isn't quite where it was.
        LookState turned = frame.ControllerLookRadians == Vector2.Zero && frame.PointerDelta == Vector2.Zero ? look : input.IntegrateLook(look, frame).After;
        Vector2 by = new(MathF.IEEERemainder(turned.YawRadians - look.YawRadians, MathF.Tau), turned.PitchRadians - look.PitchRadians);
        if (Helped?.Invoke(by, hostSeconds, frame.Movement != Vector2.Zero) is Vector2 helped && helped != by) TurnBy(helped);
        else look = turned;
    }

    /// <summary>One admitted step of the body, in the water that it swims in, if any.</summary>
    internal void Step(FpsInputFrame frame, float seconds, ReadOnlyMemory<CharacterObstacle> obstacles = default,
        CharacterMovementRequest water = default, SurfaceGrip grip = default,
        Vector3 shove = default, Vector3 impulse = default, WalkGround? ground = null,
        string place = "", Vector3 placeOffset = default, bool collidersPending = false, ulong groundRevision = 0)
    {
        Swims = water.Mode == CharacterMovementMode.Swimming;
        CharacterMotion before = motion;
        MovePlan plan = onFoot.Prepare(walking, before, frame.Movement, grip, seconds, shove, impulse, aside: Swims);
        CharacterStepReceipt moved;
        try
        {
            moved = engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(session, Position, before, default,
                obstacles, ReadOnlyMemory<CharacterMeshInstance>.Empty, plan.Config,
                new CharacterControllerCommand(water, plan.Wish, look.YawRadians, jumpPending, frame.JumpHeld, plan.CrouchRequested,
                    plan.ExternalVelocity, plan.ExternalImpulse, seconds, ++commandSequence)));
        }
        catch (EngineCallException failure) when (ground is not null && BodyRecovery.IsUnresolvedPenetration(failure))
        {
            Spot current = new(place, Feet - placeOffset, look.YawRadians);
            RecoveryResult result = recovery.Recover(ground, current, before, Size, walking.Shape.ContactSkin,
                s => s.Feet + placeOffset, v => new Spot(place, v - placeOffset, look.YawRadians),
                obstacles, collidersPending, failure, seconds, groundRevision);
            LastRecovery = result;
            LastStep = default;
            if (result.Moved && result.Spot is Spot recovered)
            {
                motion = result.Motion;
                Position = recovered.Feet + placeOffset + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
                jumpPending = false;
                cut = true;
            }
            return;
        }
        jumpPending = false;
        LastRecovery = null;
        LastStep = onFoot.Settle(plan, before, moved, seconds);
        Position = moved.Transform.Translation;
        motion = LastStep.Motion;
        if (ground is not null)
            recovery.NoteHealthy(new Spot(place, Feet - placeOffset, look.YawRadians), Size, motion.Stance, motion.Grounded, !collidersPending);
    }

    /// <summary>The scene's origin has moved. The body goes on as it went, and the view doesn't glide after it.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        (Position, motion, cut) = (Position + by, motion.Rebased(by), true);
        onFoot.MoveOrigin(by);
    }

    /// <summary>
    /// Sets the body down at rest with its feet here. Yaw 0 faces -Z. A jump, a crouch or standing up that was asked for and hasn't
    /// begun lapses, for whether there is room for it was asked where they were.
    /// </summary>
    /// <param name="feet">Where its feet are.</param>
    /// <param name="yawDegrees">Which way it faces.</param>
    /// <param name="onFloor">Whether they are known to be on the floor. Otherwise it falls the last little way.</param>
    /// <param name="crouched">Whether it is crouched. Null is as it is now.</param>
    /// <param name="standWaits">Whether a crouched body is waiting for headroom to stand up.</param>
    internal void Place(Vector3 feet, float yawDegrees, bool onFloor = false, bool? crouched = null, bool standWaits = false)
    {
        CharacterStance stance = crouched ?? Crouched ? CharacterStance.Crouched : CharacterStance.Standing;
        motion = motion with { Stance = stance };
        Position = feet + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
        motion = new CharacterMotion(Vector3.Zero, Vector3.Zero, onFloor, stance, 0, 0, 0, false, 0,
            Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, Position.Y, Position.Y, 0, 0);
        look = new LookState(yawDegrees * MathF.PI / 180, 0);
        onFoot.Place(stance, standWaits);
        recovery.Invalidate();
        LastStep = default;
        LastRecovery = null;
        ReleaseInput();
        (cut, Swims) = (true, false);
    }

    internal OnFootState ReadOnFoot() => onFoot.Read();
    internal RecoveryState ReadRecovery() => recovery.Read();
    internal void RestoreRecovery(RecoveryState state) => recovery.Restore(state);

    internal void RestoreOnFoot(OnFootState state)
    {
        onFoot.Restore(state);
        if (motion.Stance != state.Stance)
        {
            Vector3 feet = Feet;
            motion = motion with { Stance = state.Stance };
            Position = feet + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
        }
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

    /// <summary>Drops a queued jump (e.g. when casting suppresses jumping).</summary>
    internal void CancelJump() => jumpPending = false;

    /// <summary>Has the body crouch or stand up at the next step, with its feet where they are.</summary>
    internal void Crouch(bool down, bool fromHold = false) => onFoot.Crouch(down, fromHold);

    /// <summary>Flips crouch as a switch.</summary>
    internal void ToggleCrouch(bool waitIfBlocked = false) => onFoot.ToggleCrouch(waitIfBlocked);

    /// <summary>Sets held running on or off, or flips switched running.</summary>
    internal void Sprint(bool on) => onFoot.Sprint(on);
    internal void ToggleSprint() => onFoot.ToggleSprint();

    /// <summary>Forgets held keys, and what was asked of the body but hasn't begun, so nothing stays pressed across a pause or a restart.</summary>
    internal void ReleaseInput()
    {
        LetGoOfSticks();
        input.Controls.DropAll();
        jumpPending = false;
        onFoot.ReleaseInput();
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
