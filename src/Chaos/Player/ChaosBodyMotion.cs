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
/// Starts in Small (Patch's chosen default, #13321): gentle gait bob/sway, shared eye and hand landing dip,
/// subtle idle breath, soft blow jolts, and zero impact hitstop. The earlier <see cref="BaselineAmounts"/>
/// ("Off (today)") baseline remains available from the developer menu.
/// </para>
/// </summary>
internal sealed class ChaosBodyMotion
{
    private const float DegToRad = MathF.PI / 180f;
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
    /// Chaos's earlier pre-#13178 baseline ("Off (today)"): all new channels at 0 (no eye bob, no hand walk sway,
    /// no eye landing dip, no idle breath, no view blow jolt, no hitstop), keeping Chaos's earlier hand landing dip,
    /// directional shove lag and melee contact check recognisable.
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

    /// <summary>Chaos's default starting feel ("Small": gentle gait, shared eye/hand landing dip, soft blows, hitstop 0).</summary>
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
    private long totalCueCount;
    private BlowCue? lastCue;

    internal ChaosBodyMotion(MotionAmounts? amounts = null, bool? allowViewLanding = null)
    {
        MotionAmounts initial = amounts ?? SmallAmounts;
        motion = new BodyMotion(ChaosTuning, initial);
        this.allowViewLanding = allowViewLanding ?? (initial != BaselineAmounts && !initial.IsZero);
    }

    internal BodyMotion Motion => motion;
    internal MotionAmounts Amounts => motion.Amounts;
    internal bool AllowViewLanding => allowViewLanding;
    internal float GaitDistance => motion.GaitDistance;
    internal long LandingCount => motion.LandingCount;
    internal long CueCount => totalCueCount;
    internal BlowCue? LastCue => lastCue;

    /// <summary>Human-readable label for the active preset ("Off (today)", "Small", "Strong", "All zero", or "Custom").</summary>
    internal string PresetLabel
    {
        get
        {
            MotionAmounts a = motion.Amounts;
            if (!allowViewLanding && a == BaselineAmounts) return "Off (today)";
            if (a.IsZero) return "All zero";
            if (allowViewLanding && a == SmallAmounts) return "Small";
            if (allowViewLanding && a == StrongAmounts) return "Strong";
            return "Custom";
        }
    }

    /// <summary>World-time speed multiplier wired to <c>PlayTime.Changes</c>; exact 1.0 whenever <c>HitstopScale == 0</c>.</summary>
    internal double HitstopRate => motion.HitstopRate;

    /// <summary>
    /// Purely visual eye offset and roll passed to <see cref="PlayerBody.VisualOffset"/>.
    /// Exact <see cref="ViewOffset.None"/> in the "Off (today)" baseline (<see cref="BaselineAmounts"/> with eye landing off) and "All zero".
    /// </summary>
    internal ViewOffset ViewOffset =>
        allowViewLanding || motion.Amounts.EyeBob > 0f || motion.Amounts.ViewBlow > 0f
            ? motion.ViewOffset
            : ViewOffset.None;

    /// <summary>Camera-space pose offset for the right hand (and any supporting hand on a right-hand weapon).</summary>
    internal HandOffset RightHand => motion.RightHand;

    /// <summary>Camera-space pose offset for an independent left hand (off-hand spell or pistol guard).</summary>
    internal HandOffset LeftHand => motion.LeftHand;

    /// <summary>Applies the earlier "Off (today)" baseline (all new channels at 0, earlier hand landing/shove/contact kept).</summary>
    internal void SetOff()
    {
        allowViewLanding = false;
        SetInternalAmounts(BaselineAmounts);
    }

    /// <summary>Sets every channel to exact zero (including baseline hand landing, shove lag, and hand contact).</summary>
    internal void SetAllZero()
    {
        allowViewLanding = false;
        SetInternalAmounts(MotionAmounts.None);
    }

    /// <summary>Applies Chaos's default Small preset (gentle gait, shared eye+hand landing dip, soft blow jolts, hitstop 0).</summary>
    internal void SetSmall()
    {
        allowViewLanding = true;
        SetInternalAmounts(SmallAmounts);
    }

    /// <summary>Applies the strong trial preset (stronger gait, landing, blows and brief opt-in impact hitstop).</summary>
    internal void SetStrong()
    {
        allowViewLanding = true;
        SetInternalAmounts(StrongAmounts);
    }

    /// <summary>Sets explicit channel amounts (enabling shared eye+hand landing dip whenever eye channels or explicit landing are active).</summary>
    internal void SetAmounts(MotionAmounts amounts, bool? enableViewLanding = null)
    {
        SetInternalAmounts(amounts);
        if (enableViewLanding is bool explicitView) allowViewLanding = explicitView;
        else if (amounts.IsZero) allowViewLanding = false;
        else if (amounts.EyeBob > 0f || amounts.ViewBlow > 0f) allowViewLanding = true;
    }

    /// <summary>
    /// Advances gait, calming blends, landing dip, directional shove lag, blow springs and optional hitstop by one resolved world step.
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
        motion.Step(in move, walkSpeed, sprintSpeed, seconds, in calm, look: forward, shown: handsHidden ? Hands.None : Hands.Both);
    }

    /// <summary>Applies one resolved combat or contact cue once; blows struck while hands are hidden never load either hand spring.</summary>
    internal void Trigger(in BlowCue cue, bool handsHidden = false)
    {
        totalCueCount++;
        lastCue = cue;
        motion.Trigger(handsHidden ? cue with { Hand = Hands.None } : cue);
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

    /// <summary>Explicit discontinuity cut (teleport, flight toggle, map return, recovery or reload): resets gait phase and clears springs/hitstop.</summary>
    internal void Cut() => motion.Cut();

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

    private void SetInternalAmounts(MotionAmounts amounts) => motion.Amounts = amounts;
}
