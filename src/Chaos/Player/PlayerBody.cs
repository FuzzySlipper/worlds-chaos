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
/// <see cref="FirstPersonView"/> keeps authoritative eyes, gaze, world/hand lenses and explicit camera cuts;
/// this class keeps where the body is and publishes its camera.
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
    private readonly FirstPersonView view;
    private readonly FpsInput input;
    private readonly Camera camera;
    private CharacterMotion motion;
    private ulong commandSequence;
    private bool jumpPending;
    private bool publishedApart;

    /// <param name="input">The player's keys, sticks and mouse, which stay the same from scene to scene (<see cref="Reads"/>).</param>
    /// <param name="drawnTo">How far off anything is drawn, in metres.</param>
    internal PlayerBody(IEngineContext engine, SpatialSession session, PlayerTuning tuning, FpsInput input, float drawnTo = 120)
    {
        this.engine = engine;
        this.session = session;
        this.tuning = tuning;
        this.input = input;
        onFoot = new OnFoot(tuning.ToMoveTuning(), tuning.MoveRules);
        recovery = new BodyRecovery(tuning.RecoveryRules);
        view = new FirstPersonView(tuning.ToViewTuning(drawnTo));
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
        camera = engine.CameraView.CreateCamera(view.Describe(Eyes, input));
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
    internal FirstPersonView View => view;
    internal FpsInput Input => input;
    internal CameraSampleRequest LastSample { get; private set; }
    internal ViewOffset VisualOffset { get; set; }
    internal float? PortraitFov
    {
        get => (float?)view.WorldFovOverride;
        set => view.WorldFovOverride = value;
    }
    internal float ViewFov => (float)view.Lens(input).WorldFovDegrees;
    internal float HandFov => (float)view.Lens(input).EffectiveHandFovDegrees;
    internal Vector3 Feet => Position - Vector3.UnitY * (Size.Height / 2);
    internal Vector3 Eyes => view.EyesFromCentre(Position, Size, motion.Stance);
    internal Gaze Gaze => view.GazeAt(Eyes);
    internal bool Grounded => motion.Grounded;
    internal float FallSpeed => MathF.Max(0, -motion.ControlledVelocity.Y - motion.ExternalVelocity.Y);

    /// <summary>Whether they swam in the last step.</summary>
    internal bool Swims { get; private set; }
    /// <summary>The steepest slope it can stand on, in radians.</summary>
    internal float Steepest => (float)walking.Surface.MaximumSlopeRadians;
    internal LookState Looks => view.Look;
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
    internal string Everything => $"{Position} {motion.ControlledVelocity} {motion.ExternalVelocity} {motion.Grounded} {motion.Stance} {onFoot.WantsCrouch} {jumpPending} {Looks.YawRadians:R} {Looks.PitchRadians:R}";

    /// <summary>Whether it is off the floor, or about to leave it for a jump that was asked for. Wedged between steep faces is not in the air.</summary>
    internal bool InTheAir => jumpPending || !motion.Grounded && !motion.Wedged && !Swims;
    internal float YawDegrees => view.YawDegrees;
    internal float PitchDegrees => view.PitchDegrees;

    /// <summary>Which way the player looks, one metre long.</summary>
    internal Vector3 Forward => view.Forward;

    /// <summary>
    /// What helps them keep the view on something, or null: given how far they turned it, to the right and up in radians, how long
    /// the update is and whether they walk, it says how far the view turns.
    /// </summary>
    internal Func<Vector2, float, bool, Vector2>? Helped { get; set; }

    /// <summary>
    /// Turns the view on host time after the active screen has had a chance to take the pointer and stick.
    /// </summary>
    internal void ApplyLook(FpsInputFrame frame, float hostSeconds) =>
        view.ApplyLook(input, in frame, hostSeconds, Helped, frame.Movement != Vector2.Zero);

    /// <summary>
    /// Turns the view from a <see cref="StickFrame"/> so mouse deltas never receive stick curves,
    /// stick fine-aim slowdown or stick aiming help.
    /// </summary>
    internal void ApplyLook(in StickFrame frame, float hostSeconds) =>
        view.ApplyLook(input, in frame, hostSeconds, Helped, frame.WorldMovement != Vector2.Zero);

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
                new CharacterControllerCommand(water, plan.Wish, Looks.YawRadians, jumpPending, frame.JumpHeld, plan.CrouchRequested,
                    plan.ExternalVelocity, plan.ExternalImpulse, seconds, ++commandSequence)));
        }
        catch (EngineCallException failure) when (ground is not null && BodyRecovery.IsUnresolvedPenetration(failure))
        {
            Spot current = new(place, Feet - placeOffset, Looks.YawRadians);
            RecoveryResult result = recovery.Recover(ground, current, before, Size, walking.Shape.ContactSkin,
                s => s.Feet + placeOffset, v => new Spot(place, v - placeOffset, Looks.YawRadians),
                obstacles, collidersPending, failure, seconds, groundRevision);
            LastRecovery = result;
            LastStep = default;
            if (result.Moved && result.Spot is Spot recovered)
            {
                motion = result.Motion;
                Position = recovered.Feet + placeOffset + Vector3.UnitY * (Size.Height / 2 + walking.Shape.ContactSkin);
                jumpPending = false;
                view.Cut();
            }
            return;
        }
        jumpPending = false;
        LastRecovery = null;
        LastStep = onFoot.Settle(plan, before, moved, seconds);
        Position = moved.Transform.Translation;
        motion = LastStep.Motion;
        if (ground is not null)
            recovery.NoteHealthy(new Spot(place, Feet - placeOffset, Looks.YawRadians), Size, motion.Stance, motion.Grounded, !collidersPending);
    }

    /// <summary>The scene's origin has moved. The body goes on as it went, and the view doesn't glide after it.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        (Position, motion) = (Position + by, motion.Rebased(by));
        view.MoveOrigin();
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
        view.Place(new LookState(yawDegrees * MathF.PI / 180, 0));
        onFoot.Place(stance, standWaits);
        recovery.Invalidate();
        LastStep = default;
        LastRecovery = null;
        ReleaseInput();
        Swims = false;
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

    internal void LookBy(double yawDegrees, double pitchDegrees) =>
        view.LookBy(yawDegrees, pitchDegrees, input.Config.PointerLookConfig);

    /// <summary>Turns the view to a point.</summary>
    internal void LookAt(Vector3 point) =>
        view.LookAt(Eyes, point, input.Config.PointerLookConfig);

    internal void Face(Vector3 way) =>
        view.LookAt(Vector3.Zero, way, input.Config.PointerLookConfig);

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
        DropPendingActions();
    }

    /// <summary>Clears pending jump and crouch/sprint intent without wiping live physical stick axes needed by <see cref="StickControl"/> latches.</summary>
    internal void DropPendingActions()
    {
        jumpPending = false;
        onFoot.ReleaseInput();
    }

    /// <summary>
    /// Forgets where the sticks are, because they belong to something else for a while: they walk on once they push one anew. A jump
    /// that was asked for still comes. Of the keys the Engine says itself which are held no longer (<see cref="PlayerControls.Live"/>).
    /// </summary>
    internal void LetGoOfSticks() => input.Physical.Clear();

    /// <summary>Forces the next camera publish to snap without interpolation (used when returning from the relief map).</summary>
    internal void SnapCut() => view.Cut();

    /// <summary>
    /// Places the camera at the eyes, or where a view is that flies about without the body. Such a view moves on real time and at every
    /// update, and so it is shown as it is, while the body moves with the world's steps and glides from one to the next.
    /// </summary>
    internal void Publish(double worldSeconds, FlyingView? flyingView = null, in ViewClearance clearance = default, bool worldHeld = false)
    {
        if (publishedApart)
        {
            publishedApart = false;
            view.Cut();
        }
        CameraSampleRequest sample = view.Sample(camera, Eyes, input, worldSeconds, flyingView, VisualOffset, clearance, worldHeld);
        LastSample = sample;
        engine.CameraView.UpdateCameraSample(sample);
    }

    /// <summary>Publishes the active camera at an explicit eye position (e.g. free flight) while preserving look pitch/yaw and held keys.</summary>
    internal void PublishAt(Vector3 eyePosition, double worldSeconds)
    {
        if (!publishedApart)
        {
            publishedApart = true;
            view.Cut();
        }
        CameraSampleRequest sample = view.Sample(camera, eyePosition, input, worldSeconds) with
        {
            DelaySeconds = 0,
            Interpolation = CameraInterpolation.Latest,
        };
        LastSample = sample;
        engine.CameraView.UpdateCameraSample(sample);
    }

    public void Dispose()
    {
        engine.CameraView.ClearActiveCamera(new ClearActiveCameraRequest(0));
        camera.Dispose();
    }

    /// <summary>A centimetre in a second or less is what is left over from sums, and not movement.</summary>
    private static bool Across(Vector3 velocity) => new Vector2(velocity.X, velocity.Z).LengthSquared() > .0001f;
}
