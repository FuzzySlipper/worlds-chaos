using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Heave the pick with two hands, let the head fall and lever
/// it free. On repeated strokes keep both hands on the handle.</summary>
internal sealed class PickaxeSwing(ReadOnlyMemory<AnimationJointInfo> rig)
{
    internal const float Catch = .25f;
    internal const float Release = .52f;
    internal const float Contact = .60f;
    internal const float Free = .84f;
    internal const float Gather = 1.29f;
    internal const float Duration = 1.56f;
    // End of the diamond point and the lower grasp, from pickaxe.mjs.
    internal static readonly Vector3 Point = new(0, .2731f, -.2764f);
    internal static readonly Vector3 Anchor = new(0, -.279f, .0056f);
    private static readonly Vector3 Wrist = new(.022684f, -.0184f, .04346f);
    private readonly uint grip = AnimationJoints.IndexOf(rig.Span, "Sliding grip");
    private readonly uint lower = AnimationJoints.IndexOf(rig.Span, "Lower hand");
    private readonly SupportGlove left = new(rig);
    private readonly Sleeve right = new(AnimationJoints.IndexOf(rig.Span, "Shooting forearm"),
        AnimationJoints.IndexOf(rig.Span, "Shooting upper sleeve"), AnimationJoints.IndexOf(rig.Span, "Shooting elbow fold"),
        Vector3.Normalize(new Vector3(.31f, -.66f, .67f)) * .236f, new(.72f, -1, .12f));
    private readonly JointOverride[] joints = new JointOverride[5 + SupportGlove.Count];

    internal bool Active { get; private set; }
    internal float Time { get; private set; }
    private bool held, queued;

    internal void Input(bool press, bool hold)
    {
        held = hold;
        if (!press) return;
        if (Active)
        {
            if (Time is >= Contact and < Gather) queued = true;
            return;
        }
        Time = 0;
        Active = true;
    }

    internal void StopRepeating() => held = queued = false;

    internal void Step(float seconds)
    {
        if (!Active) return;
        float next = Time + seconds;
        if ((held || queued) && Time < Gather && next >= Gather)
        {
            float extra = next - Gather;
            next = Catch + (held ? extra % (Gather - Catch) : extra);
            queued = false;
        }
        Time = Math.Min(next, Duration);
        Active = Time < Duration;
    }

    internal void Reset()
    {
        StopRepeating();
        Active = false;
    }

    private static Transform At(Vector3 position, float yaw, float pitch, float roll) =>
        new(position, Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll), Vector3.One);

    private static Transform Mix(Transform a, Transform b, float t) =>
        new(Vector3.Lerp(a.Translation, b.Translation, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.One);

    internal Transform Hold(Transform ready)
    {
        return Active ? Swing(ready, Time) : ready;
    }

    internal static Vector3 ContactPoint(float offset)
    {
        Transform pose = Swing(new(Vector3.Zero, Quaternion.Identity, Vector3.One), Contact + offset);
        return pose.Translation + Vector3.Transform(Point, pose.Rotation);
    }

    private static Transform Swing(Transform ready, float t)
    {
        Transform brace = At(new(.116f, -.006f, -.524f), .91f, .107f, -1.16f);
        Transform lift = At(new(.217f, .072f, -.366f), .66f, .70f, -.61f);
        Transform high = At(new(.166f, .079f, -.307f), .62f, 1.07f, -.35f);
        Transform pose = Mix(ready, brace, Smooth(0, Catch, t));
        pose = Mix(pose, lift, Smooth(Catch, .46f, t));
        pose = Mix(pose, high, Smooth(.36f, Release, t));

        // Carry speed into a hard stop. The two hands take up the shock,
        // then rock the handle against the point before the head comes free.
        float u = Math.Clamp((t - Release) / (Contact - Release), 0, 1);
        float shudder = Smooth(Contact, .631f, t) - Smooth(.631f, .70f, t);
        float pry = Smooth(.69f, Free, t);
        Quaternion hit = Quaternion.CreateFromYawPitchRoll(.75f + .092f * pry,
            -.436f - .062f * shudder + .135f * pry, -.96f - .088f * pry);
        Transform planted = new(-Vector3.UnitZ * 1.022f - Vector3.Transform(Point, hit), hit, Vector3.One);
        pose = Mix(pose, planted, u * u * (2 - u));

        // The head drops under its own weight as the right hand climbs
        // back up the haft. Catch and Gather meet at the same two-hand hold.
        Transform pull = At(new(.103f, -.064f, -.443f), 1.03f, -.196f, -1.176f);
        Transform dip = At(new(.167f, -.106f, -.482f), 1.181f, -.296f, -1.22f);
        pose = Mix(pose, pull, Smooth(Free, 1.00f, t));
        pose = Mix(pose, dip, Smooth(.934f, 1.095f, t));
        pose = Mix(pose, brace, Smooth(1.045f, Gather, t));
        return Mix(pose, ready, Smooth(Gather, Duration, t));
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float guard = 0)
    {
        bool twoHands = Active || guard > 0;
        joints[0] = JointOverride.LocalScale(lower, twoHands ? 1 : 0);
        if (!twoHands) return joints.AsMemory(0, 1);
        float t = Active ? Time : 0;
        float reach = guard > 0 ? guard : Smooth(0, Catch, t) * (1 - Smooth(Gather, Duration, t));
        float drive = Smooth(.48f, Contact, t) * (1 - Smooth(Free, 1.025f, t));
        float slide = Smooth(.46f, .618f, t) * (1 - Smooth(.877f, 1.23f, t));
        Vector3 shift = new(0, -.158f * slide, .0013f * slide);
        joints[1] = JointOverride.Place(grip, PoseSpace.Model, shift, Quaternion.Identity);
        right.Place(joints.AsSpan(2), hold, new(.292f - .083f * drive, -.16f, -.038f - .131f * drive),
            Wrist + shift, Quaternion.Identity, reach);

        // Bring the left palm up from below the frame with the thumb
        // toward the head. Wrap only after the wrist reaches the wood.
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 low = Vector3.Transform(new Vector3(-.191f, -.466f, -.308f) - hold.Translation, inverse);
        Vector3 at = Vector3.Lerp(low, Anchor, reach);
        float roll = Smooth(Catch, .50f, t) * (1 - Smooth(.51f, .638f, t));
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 3.72f - .68f * roll + .23f * drive)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Span<JointOverride> hand = joints.AsSpan(5);
        left.Place(hand, at, turn, hold, 1, new(.048f * drive, 0, -.055f * drive));
        float open = guard > 0 ? 1 - guard : 1 - Smooth(.16f, Catch, t) + Smooth(Gather, 1.395f, t);
        for (int i = 0; i < 4; i++)
            left.Finger(hand, i, open * (.72f + i * .073f), .62f * (1 - open));
        left.LatchThumb(hand, open, 1);
        return joints;
    }
}
