using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using RustyWorlds.Moving;
using RustyWorlds.Playing;

namespace Chaos.Player;

/// <summary>
/// Chaos's presentation wrapper around Worlds' shared <see cref="BodyMotion"/> (#13178).
/// Feeds accepted <see cref="MoveStep"/> travel, landings, shoves and settled combat/contact outcomes into one
/// shared gait and per-hand blow response without ever mutating <see cref="Gaze"/>, strike geometry or world state.
/// <para>
/// Starts in <see cref="Off"/> (today's baseline): every new channel (eye bob, hand walk sway, eye landing dip,
/// idle breath, view blow jolt, impact hitstop) starts at 0 while Chaos's existing hand landing dip, shove lag
/// and solid-vs-loose melee check stay recognisable as Chaos's own figures.
/// </para>
/// </summary>
internal sealed class ChaosBodyMotion
{
    private const float DegToRad = MathF.PI / 180f;
    private const float HiddenHurtSuppressDuration = 0.65f;
    private static readonly Vector3 CameraRigPivot = new(0f, -0.15f, -0.36f);

    /// <summary>Chaos's own tuning figures passed directly to Worlds' <see cref="BodyMotion"/>.</summary>
    internal static BodyMotionTuning ChaosTuning { get; } = new()
    {
        HeadBob = new HeadBobTuning(
            Walk: new BobGait(StepMetres: 1.8f, Rise: .022f, Sway: .012f, RollDegrees: .38f),
            Sprint: new BobGait(StepMetres: 2.2f, Rise: .036f, Sway: .020f, RollDegrees: .70f),
            BlendSeconds: .18f,
            Landing: new BobLanding(MetresPerSpeed: .011f, Softest: 1.5f, Deepest: .042f, Seconds: .24f, Down: .30f)),
        HeldSway = new SwayTuning(BlendSeconds: .16f, Acting: .25f, LongestStride: 4f),
        AimEyeScale = .10f,
        AimHandScale = 0f,
        HandLandingMetresPerSpeed = .0065f,
        HandLandingMaxDrop = .032f,
        HandLandingPitchDegrees = 4.5f,
        HandSpringFrequency = 22f,
        HandSpringDamping = .85f,
        MaxHandShiftMetres = .060f,
    };

    /// <summary>
    /// Chaos's default starting feel ("Off / today"): all new channels at 0 (no eye bob, no hand walk sway,
    /// no eye landing dip, no idle breath, no view blow jolt, no hitstop), keeping Chaos's existing hand landing dip,
    /// shove lag and melee contact check recognisable.
    /// </summary>
    internal static MotionAmounts BaselineAmounts { get; } = new()
    {
        EyeBob = 0f,
        HandSway = 0f,
        LandingDip = .50f,
        IdleBreath = 0f,
        ViewBlow = 0f,
        HandBlow = .55f,
        HitstopScale = 0f,
    };

    /// <summary>Small trial preset (gentle gait, shared eye/hand landing dip, soft blows, hitstop still 0).</summary>
    internal static MotionAmounts SmallAmounts { get; } = new()
    {
        EyeBob = .25f,
        HandSway = .35f,
        LandingDip = .35f,
        IdleBreath = .20f,
        ViewBlow = .30f,
        HandBlow = .45f,
        HitstopScale = 0f,
    };

    /// <summary>Stronger trial preset (full gait, landing, blows and brief opt-in impact hitstop).</summary>
    internal static MotionAmounts StrongAmounts { get; } = new()
    {
        EyeBob = .75f,
        HandSway = .85f,
        LandingDip = .80f,
        IdleBreath = .50f,
        ViewBlow = .80f,
        HandBlow = .90f,
        HitstopScale = .65f,
    };

    private readonly BodyMotion motion;
    private bool allowViewLanding;
    private float hiddenHurtSuppress;

    internal ChaosBodyMotion(MotionAmounts? amounts = null, bool allowViewLanding = false)
    {
        motion = new BodyMotion(ChaosTuning, amounts ?? BaselineAmounts);
        this.allowViewLanding = allowViewLanding;
    }

    internal BodyMotion Motion => motion;
    internal MotionAmounts Amounts => motion.Amounts;
    internal bool AllowViewLanding => allowViewLanding;
    internal float GaitDistance => motion.GaitDistance;
    internal long LandingCount => motion.LandingCount;
    internal long CueCount => motion.CueCount;
    internal BlowCue? LastCue => motion.LastCue;

    /// <summary>World-time speed multiplier wired to <c>PlayTime.Changes</c>; exact 1.0 whenever <c>HitstopScale == 0</c>.</summary>
    internal double HitstopRate => motion.HitstopRate;

    /// <summary>
    /// Purely visual eye offset and roll passed to <see cref="PlayerBody.VisualOffset"/>.
    /// Exact <see cref="ViewOffset.None"/> in Chaos's default baseline (<see cref="BaselineAmounts"/> with eye landing off).
    /// </summary>
    internal ViewOffset ViewOffset => allowViewLanding || motion.Amounts.EyeBob > 0f || motion.Amounts.ViewBlow > 0f
        ? motion.ViewOffset
        : ViewOffset.None;

    /// <summary>Camera-space pose offset for the right hand (and any supporting hand on a right-hand weapon).</summary>
    internal HandOffset RightHand => hiddenHurtSuppress > 0f ? HandOffset.None : motion.RightHand;

    /// <summary>Camera-space pose offset for an independent left hand (off-hand spell or pistol guard).</summary>
    internal HandOffset LeftHand => hiddenHurtSuppress > 0f ? HandOffset.None : motion.LeftHand;

    /// <summary>Applies Chaos's default baseline ("Off / today": all new channels at 0, existing hand landing/shove/contact kept).</summary>
    internal void SetOff()
    {
        allowViewLanding = false;
        motion.Amounts = BaselineAmounts;
    }

    /// <summary>Sets every channel to exact zero (including baseline hand landing and hand contact).</summary>
    internal void SetAllZero()
    {
        allowViewLanding = false;
        motion.Amounts = MotionAmounts.None;
    }

    /// <summary>Applies the small trial preset (gentle gait, shared eye+hand landing dip, soft blow jolts, hitstop 0).</summary>
    internal void SetSmall()
    {
        allowViewLanding = true;
        motion.Amounts = SmallAmounts;
    }

    /// <summary>Applies the strong trial preset (stronger gait, landing, blows and brief opt-in impact hitstop).</summary>
    internal void SetStrong()
    {
        allowViewLanding = true;
        motion.Amounts = StrongAmounts;
    }

    /// <summary>Sets explicit channel amounts (enabling shared eye+hand landing dip whenever eye channels or explicit landing are active).</summary>
    internal void SetAmounts(MotionAmounts amounts, bool? enableViewLanding = null)
    {
        motion.Amounts = amounts;
        if (enableViewLanding is bool explicitView) allowViewLanding = explicitView;
        else if (amounts.IsZero) allowViewLanding = false;
        else if (amounts.EyeBob > 0f || amounts.ViewBlow > 0f) allowViewLanding = true;
    }

    /// <summary>
    /// Advances gait, calming blends, landing dip, shove impulse, blow springs and optional hitstop by one resolved world step.
    /// Triggers any one-step shove BEFORE stepping the springs so shove lag is step-independent and immediate on the shove frame.
    /// </summary>
    internal void Step(
        in MoveStep move,
        float walkSpeed,
        float sprintSpeed,
        float seconds,
        in ActionCalm calm,
        Vector3 forward,
        bool handsHidden = false)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f) return;

        if (move.Shoved > 0f && move.ShovedDisplacement.LengthSquared() > 1e-8f)
            TriggerShove(move.ShovedDisplacement, forward, handsHidden);

        motion.Step(in move, walkSpeed, sprintSpeed, seconds, in calm);

        if (hiddenHurtSuppress > 0f)
            hiddenHurtSuppress = MathF.Max(0f, hiddenHurtSuppress - seconds);
    }

    /// <summary>Applies one resolved combat, contact or shove cue once; blows struck while hands are hidden never save a jolt for later.</summary>
    internal void Trigger(in BlowCue cue, bool handsHidden = false)
    {
        if (handsHidden)
        {
            // Keep ViewOffset, HitstopRate and CueCount identical for gameplay parity with hidden hands,
            // while never storing a hand spring jolt that could appear when hands are shown later.
            if (cue.Outcome == BlowOutcome.Hurt)
            {
                hiddenHurtSuppress = HiddenHurtSuppressDuration;
                motion.Trigger(in cue);
            }
            else
            {
                motion.Trigger(cue with { Hand = Hands.None });
            }
            return;
        }

        hiddenHurtSuppress = 0f;
        motion.Trigger(in cue);
    }

    /// <summary>Triggers melee contact feedback from a settled surface or loose-cargo hit (solid faces check sharper than loose cases).</summary>
    internal void TriggerContact(Vector3 impulse, Vector3 forward, bool loose, Hands hand, bool handsHidden = false)
    {
        float magnitude = impulse.Length();
        if (magnitude <= 1e-5f) return;
        Vector3 localDir = ToCameraLocal(impulse / magnitude, forward);
        float weight = Math.Clamp(magnitude / 12f, 0.85f, 2.2f);
        BlowOutcome outcome = loose ? BlowOutcome.HitLoose : BlowOutcome.HitSolid;
        Trigger(new BlowCue(outcome, hand == Hands.None ? Hands.Right : hand, localDir, weight), handsHidden);
    }

    /// <summary>Triggers inertial hand lag from a resolved non-walking shove displacement (step-independent, zeroed under full aim).</summary>
    internal void TriggerShove(Vector3 displacement, Vector3 forward, bool handsHidden = false)
    {
        float dist = displacement.Length();
        if (dist <= 1e-5f) return;
        Vector3 localDir = ToCameraLocal(displacement / dist, forward);
        float weight = Math.Clamp(dist * 5.0f, 0.25f, 1.5f);
        Trigger(new BlowCue(BlowOutcome.HitLoose, Hands.Both, localDir, weight), handsHidden);
    }

    /// <summary>Explicit discontinuity cut (teleport, flight toggle, map return, recovery or reload): resets gait phase and clears springs/hitstop.</summary>
    internal void Cut()
    {
        hiddenHurtSuppress = 0f;
        motion.Cut();
    }

    /// <summary>Scene origin shifted: earns no travel, no landing and causes no phase jump.</summary>
    internal void MoveOrigin() => motion.MoveOrigin();

    /// <summary>Converts a world-space direction or displacement into camera-local coordinates (+X right, +Y up, -Z forward).</summary>
    internal static Vector3 ToCameraLocal(Vector3 worldVector, Vector3 forward)
    {
        Vector3 fwd = forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : -Vector3.UnitZ;
        Vector3 rawRight = Vector3.Cross(fwd, Vector3.UnitY);
        Vector3 right = rawRight.LengthSquared() > 1e-8f ? Vector3.Normalize(rawRight) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, fwd);
        return new Vector3(
            Vector3.Dot(worldVector, right),
            Vector3.Dot(worldVector, up),
            -Vector3.Dot(worldVector, fwd));
    }

    /// <summary>
    /// Applies a camera-space <see cref="HandOffset"/> once to a held weapon or camera-space hand rig.
    /// Attenuates cleanly to exact identity at full aim (<paramref name="aim"/> == 1) so raised iron sights never drift off centre.
    /// </summary>
    internal static Transform ApplyHandOffset(Transform pose, in HandOffset offset, float aim)
    {
        float share = 1f - Math.Clamp(aim, 0f, 1f);
        if (share <= 0f || offset == HandOffset.None) return pose;

        Vector3 shift = offset.Position * share;
        Vector3 deg = offset.Rotation * share;
        if (deg == Vector3.Zero)
            return pose with { Translation = pose.Translation + shift };

        Quaternion turn = Quaternion.CreateFromYawPitchRoll(deg.Y * DegToRad, deg.X * DegToRad, deg.Z * DegToRad);
        if (pose.Translation == Vector3.Zero)
        {
            // Camera-space bare-hand rigs sit at origin with wrists out at CameraRigPivot: rotate about the grip pivot.
            Vector3 pivoted = CameraRigPivot - Vector3.Transform(CameraRigPivot, turn) + shift;
            return new Transform(pivoted, turn * pose.Rotation, pose.Scale);
        }
        return new Transform(pose.Translation + shift, turn * pose.Rotation, pose.Scale);
    }
}
