using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

internal enum SledgeStroke { Overhead, Sweep }

/// <summary>
/// Two-handed procedural swing for the Redgate sapper sledgehammer.
/// Shares the sliding-grip + lower support-glove skeleton of <see cref="PickaxeSwing"/>,
/// tuned for heavier inertia: a slow high heave into a crushing overhead blow, plus a wide
/// horizontal-diagonal breaching sweep that tears open masonry and timber.
/// </summary>
internal sealed class SledgehammerSwing(ReadOnlyMemory<AnimationJointInfo> rig)
{
    // Overhead crush cues (seconds).
    internal const float Catch = .28f;
    internal const float Release = .62f;
    internal const float Contact = .72f;
    internal const float Free = .98f;
    internal const float Gather = 1.40f;
    internal const float Duration = 1.68f;

    // Wide demolish sweep cues (seconds).
    internal const float SweepCatch = .20f;
    internal const float SweepRelease = .48f;
    internal const float SweepContact = .56f;
    internal const float SweepFree = .86f;
    internal const float SweepDuration = 1.46f;

    // Forward striking crown and lower haft grasp from sledgehammer.mjs (reflected -Z in GLB metres).
    internal static readonly Vector3 Point = new(0, .362f, -.1125f);
    internal static readonly Vector3 Anchor = new(0, -.295f, .0056f);
    private static readonly Vector3 Wrist = new(.022684f, -.0184f, .04346f);

    private readonly uint grip = AnimationJoints.IndexOf(rig.Span, "Sliding grip");
    private readonly uint lower = AnimationJoints.IndexOf(rig.Span, "Lower hand");
    private readonly SupportGlove left = new(rig);
    private readonly Sleeve right = new(
        AnimationJoints.IndexOf(rig.Span, "Shooting forearm"),
        AnimationJoints.IndexOf(rig.Span, "Shooting upper sleeve"),
        AnimationJoints.IndexOf(rig.Span, "Shooting elbow fold"),
        Vector3.Normalize(new Vector3(.31f, -.66f, .67f)) * .236f,
        new(.72f, -1, .12f));
    private readonly JointOverride[] joints = new JointOverride[5 + SupportGlove.Count];

    internal bool Active { get; private set; }
    internal SledgeStroke Stroke { get; private set; }
    internal float Time { get; private set; }
    private bool held, queued;

    internal void Begin(SledgeStroke stroke, bool hold = false)
    {
        held = hold && stroke == SledgeStroke.Overhead;
        if (Active)
        {
            if (Stroke == SledgeStroke.Overhead && stroke == SledgeStroke.Overhead && Time is >= Contact and < Gather)
                queued = true;
            return;
        }
        Stroke = stroke;
        Time = 0;
        Active = true;
    }

    internal void Input(bool press, bool hold)
    {
        held = hold;
        if (press) Begin(SledgeStroke.Overhead, hold);
    }

    internal void StopRepeating() => held = queued = false;

    internal void Step(float seconds)
    {
        if (!Active) return;
        float duration = Stroke == SledgeStroke.Sweep ? SweepDuration : Duration;
        float next = Time + seconds;
        if (Stroke == SledgeStroke.Overhead && (held || queued) && Time < Gather && next >= Gather)
        {
            float extra = next - Gather;
            next = Catch + (held ? extra % (Gather - Catch) : extra);
            queued = false;
        }
        Time = Math.Min(next, duration);
        Active = Time < duration;
    }

    internal void Reset()
    {
        StopRepeating();
        Active = false;
        Time = 0;
    }

    private static Transform At(Vector3 position, float yaw, float pitch, float roll) =>
        new(position, Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll), Vector3.One);

    private static Transform Mix(Transform a, Transform b, float t) =>
        new(Vector3.Lerp(a.Translation, b.Translation, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.One);

    internal Transform Hold(Transform ready) =>
        Active ? (Stroke == SledgeStroke.Sweep ? Sweep(ready, Time) : Overhead(ready, Time)) : ready;

    internal static Vector3 ContactPoint(SledgeStroke stroke, float offset)
    {
        Transform identity = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
        Transform pose = stroke == SledgeStroke.Sweep
            ? Sweep(identity, SweepContact + offset)
            : Overhead(identity, Contact + offset);
        return pose.Translation + Vector3.Transform(Point, pose.Rotation);
    }

    private static Transform Overhead(Transform ready, float t)
    {
        // Two-handed brace, heavy heave up past the right brow, then drop the iron crown
        // cleanly onto the crosshair ray with heavy impact shudder and recovery lift.
        Transform brace = At(new(.128f, -.026f, -.536f), .86f, .06f, -1.12f);
        Transform lift = At(new(.238f, .078f, -.372f), .58f, .76f, -.54f);
        Transform high = At(new(.176f, .106f, -.298f), .54f, 1.18f, -.28f);
        Transform pose = Mix(ready, brace, Smooth(0, Catch, t));
        pose = Mix(pose, lift, Smooth(Catch, .52f, t));
        pose = Mix(pose, high, Smooth(.42f, Release, t));

        float u = Math.Clamp((t - Release) / (Contact - Release), 0, 1);
        float shudder = Smooth(Contact, .765f, t) - Smooth(.765f, .86f, t);
        float bounce = Smooth(.80f, Free, t);
        Quaternion hit = Quaternion.CreateFromYawPitchRoll(
            .72f + .08f * bounce,
            -.52f - .085f * shudder + .16f * bounce,
            -.94f - .07f * bounce);
        Transform planted = new(-Vector3.UnitZ * 1.06f - Vector3.Transform(Point, hit), hit, Vector3.One);
        pose = Mix(pose, planted, u * u * (2 - u));

        Transform recover = At(new(.112f, -.088f, -.462f), 1.02f, -.24f, -1.18f);
        Transform dip = At(new(.174f, -.122f, -.494f), 1.16f, -.32f, -1.24f);
        pose = Mix(pose, recover, Smooth(Free, 1.12f, t));
        pose = Mix(pose, dip, Smooth(1.04f, 1.22f, t));
        pose = Mix(pose, brace, Smooth(1.16f, Gather, t));
        return Mix(pose, ready, Smooth(Gather, Duration, t));
    }

    private static Transform Sweep(Transform ready, float t)
    {
        // Draw back low-right with both hands wide, then whip the iron face across
        // the centre line from right to left to knock open walls and scatter crates.
        Transform coil = At(new(.335f, -.075f, -.415f), -.34f, .24f, -1.28f);
        Transform wind = At(new(.365f, -.048f, -.335f), -.62f, .30f, -1.44f);
        Transform pose = Mix(ready, coil, Smooth(0, SweepCatch, t));
        pose = Mix(pose, wind, Smooth(SweepCatch, SweepRelease, t));

        float u = Math.Clamp((t - SweepRelease) / (SweepContact - SweepRelease), 0, 1);
        Quaternion impactRot = Quaternion.CreateFromYawPitchRoll(1.08f, -.14f, -1.52f);
        Transform impact = new(-Vector3.UnitZ * 1.04f - Vector3.Transform(Point, impactRot), impactRot, Vector3.One);
        pose = Mix(pose, impact, u * u * (2 - u));

        Transform follow = At(new(-.215f, -.058f, -.475f), 1.92f, -.22f, -1.32f);
        Transform settle = At(new(.06f, -.115f, -.495f), 1.28f, -.18f, -1.04f);
        pose = Mix(pose, follow, Smooth(SweepContact, SweepFree, t));
        pose = Mix(pose, settle, Smooth(.80f, 1.16f, t));
        return Mix(pose, ready, Smooth(1.10f, SweepDuration, t));
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float guard = 0)
    {
        bool twoHands = Active || guard > 0;
        joints[0] = JointOverride.LocalScale(lower, twoHands ? 1 : 0);
        if (!twoHands) return joints.AsMemory(0, 1);

        float t = Active ? Time : 0;
        bool sweep = Active && Stroke == SledgeStroke.Sweep;
        float catchAt = sweep ? SweepCatch : Catch;
        float contactAt = sweep ? SweepContact : Contact;
        float freeAt = sweep ? SweepFree : Free;
        float gatherAt = sweep ? 1.16f : Gather;
        float duration = sweep ? SweepDuration : Duration;

        float reach = guard > 0 ? guard : Smooth(0, catchAt, t) * (1 - Smooth(gatherAt, duration, t));
        float drive = Smooth(contactAt - .14f, contactAt, t) * (1 - Smooth(freeAt, freeAt + .22f, t));
        float slide = sweep
            ? Smooth(.34f, contactAt, t) * (1 - Smooth(freeAt, 1.14f, t)) * .75f
            : Smooth(.54f, contactAt + .02f, t) * (1 - Smooth(freeAt + .04f, Gather - .06f, t));
        Vector3 shift = new(0, -.175f * slide, .0014f * slide);
        joints[1] = JointOverride.Place(grip, PoseSpace.Model, shift, Quaternion.Identity);
        right.Place(joints.AsSpan(2), hold, new(.292f - .088f * drive, -.16f, -.038f - .136f * drive),
            Wrist + shift, Quaternion.Identity, reach);

        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 low = Vector3.Transform(new Vector3(-.205f, -.472f, -.312f) - hold.Translation, inverse);
        Vector3 at = Vector3.Lerp(low, Anchor, reach);
        float roll = Smooth(catchAt, contactAt - .10f, t) * (1 - Smooth(contactAt - .08f, contactAt + .05f, t));
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 3.72f - .65f * roll + .22f * drive)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Span<JointOverride> hand = joints.AsSpan(5);
        left.Place(hand, at, turn, hold, 1, new(.052f * drive, 0, -.058f * drive));
        float open = guard > 0 ? 1 - guard : 1 - Smooth(.14f, catchAt, t) + Smooth(gatherAt, duration - .15f, t);
        for (int i = 0; i < 4; i++)
            left.Finger(hand, i, open * (.72f + i * .073f), .62f * (1 - open));
        left.LatchThumb(hand, open, 1);
        return joints;
    }
}
