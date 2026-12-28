using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

internal enum Punch { Jab, Cross, Hook }

/// <summary>Work from the knuckles back to the shoulder. Each closed
/// glove turns with its own forearm, including the pistol's free hand.</summary>
internal sealed class Fists(ReadOnlyMemory<AnimationJointInfo> rig)
{
    private readonly Arm left = new(rig, "Left", -1);
    private readonly Arm right = new(rig, "Right", 1);
    private readonly uint rightArm = AnimationJoints.IndexOf(rig.Span, "Right arm");
    private readonly JointOverride[] joints = new JointOverride[9];
    private bool cross;
    private Punch? queued;

    internal bool Active { get; private set; }
    internal Punch Stroke { get; private set; }
    internal float Time { get; private set; }
    internal float Contact => Stroke switch { Punch.Jab => 5f / 30, Punch.Cross => .20f, _ => .30f };
    internal float Duration => Stroke switch { Punch.Jab => .40f, Punch.Cross => .50f, _ => .72f };

    internal void Begin(bool hook)
    {
        Punch next = hook ? Punch.Hook : cross ? Punch.Cross : Punch.Jab;
        Begin(next);
    }

    internal void Begin(Punch next)
    {
        if (!Active) Start(next);
        else if (Time >= Contact) queued ??= next;
    }

    private void Start(Punch next)
    {
        Stroke = next;
        if (next != Punch.Hook) cross = next == Punch.Jab;
        Active = true;
        Time = 0;
        queued = null;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        if (queued is { } next && Time + seconds >= Duration)
        {
            seconds -= Duration - Time;
            Start(next);
        }
        Time = Math.Min(Time + seconds, Duration);
        Active = Time < Duration;
    }

    internal void ClearQueue() => queued = null;

    internal void Reset()
    {
        Active = cross = false;
        queued = null;
    }

    private readonly struct Arm(ReadOnlyMemory<AnimationJointInfo> rig, string side, int sign)
    {
        private readonly uint fist = AnimationJoints.IndexOf(rig.Span, side + " fist");
        private readonly uint elbow = AnimationJoints.IndexOf(rig.Span, side + " forearm");
        private readonly uint upper = AnimationJoints.IndexOf(rig.Span, side + " upper sleeve");
        private readonly uint fold = AnimationJoints.IndexOf(rig.Span, side + " elbow fold");

        internal void Place(Span<JointOverride> pose, Transform hold, Vector3 target, float roll, float drive, float hook)
        {
            Vector3 shoulder = new(sign * (.247f - .102f * drive), -.165f + .019f * drive, -.038f - .097f * drive);
            Vector3 pole = new(sign * (.39f + .73f * hook), -1 + .89f * hook, .06f);
            // Count the fist as part of the lower link. This keeps a straight
            // wrist even as the elbow moves out to the side for the hook.
            Vector3 back = Sleeve.ToElbow(shoulder - target, pole, .236f + .102f);
            Quaternion direction = Sleeve.Align(Vector3.UnitZ, back) *
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, sign * roll);
            Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
            Quaternion turn = inverse * direction;
            Vector3 wrist = Vector3.Transform(target + .102f * back - hold.Translation, inverse);
            pose[0] = JointOverride.Place(fist, PoseSpace.Model, wrist, turn);
            Sleeve sleeve = new(elbow, upper, fold, Vector3.UnitZ * .236f, pole);
            sleeve.Place(pose[1..], hold, shoulder, wrist, turn, 1);
        }
    }

    private static float Snap(Punch stroke) => stroke == Punch.Hook ? .073f : .058f;

    internal static Vector3 ContactPoint(Punch stroke, float offset) => Travel(stroke, default, 1, offset);

    private static Vector3 Travel(Punch stroke, Vector3 hand, float wind, float t)
    {
        float u = Math.Clamp(1 + t / Snap(stroke), 0, 1);
        float hit = u * u * (2 - u);
        bool jab = stroke == Punch.Jab, round = stroke == Punch.Hook;
        Vector3 draw = round ? new(.224f, -.029f, -.345f)
            : jab ? new(-.142f, .002f, -.338f) : new(.172f, -.027f, -.277f);
        Vector3 contact = new(0, 0, round ? -.452f : jab ? -.607f : -.649f);
        Vector3 at = Vector3.Lerp(Vector3.Lerp(hand, draw, wind), contact, hit);
        if (round)
        {
            // Sweep through the target, then fold back low to the right.
            at.Z -= .071f * MathF.Sin(MathF.PI * hit);
            at += new Vector3(-.124f, -.035f, .035f) * Smooth(0, .11f, t);
        }
        else at.Z += .031f * Smooth(0, .073f, t);
        return at;
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float guard, bool offHandOnly = false)
    {
        joints[0] = JointOverride.LocalScale(rightArm, offHandOnly ? 0 : 1);
        if (offHandOnly)
        {
            Vector3 low = new(-.225f, -.357f, -.31f);
            Vector3 block = new(-.024f, .102f, -.379f);
            Vector3 at = Vector3.Lerp(low, block, guard);
            at.X -= .055f * MathF.Sin(MathF.PI * guard);
            left.Place(joints.AsSpan(1), hold, at, 1.68f + .43f * guard, 0, .60f * guard);
            return joints.AsMemory(0, 5);
        }

        // The lead hand is higher and farther forward. Bring the two
        // forearms up on either side of the sight line when covering.
        Vector3 lead = Vector3.Lerp(new(-.159f, -.03f, -.416f), new(-.071f, .076f, -.318f), guard);
        Vector3 rear = Vector3.Lerp(new(.141f, -.063f, -.358f), new(.08f, .055f, -.284f), guard);
        lead = hold.Translation + Vector3.Transform(lead, hold.Rotation);
        rear = hold.Translation + Vector3.Transform(rear, hold.Rotation);
        float leadRoll = 1.71f + .22f * guard, rearRoll = -.51f - .36f * guard;
        bool jab = Stroke == Punch.Jab;
        float drive = 0, hook = 0;
        if (Active)
        {
            bool round = Stroke == Punch.Hook;
            float t = Time - Contact;
            float snap = Snap(Stroke);
            float wind = Smooth(0, Contact - snap, Time);
            float recover = Smooth(round ? .112f : .034f, Duration - Contact, t);
            drive = Smooth(-snap - .049f, .012f, t) * (1 - recover);
            float cover = wind * (1 - recover);
            ref Vector3 hand = ref (jab ? ref lead : ref rear);
            ref Vector3 other = ref (jab ? ref rear : ref lead);
            ref float roll = ref (jab ? ref leadRoll : ref rearRoll);
            Vector3 at = Travel(Stroke, hand, wind, t);
            if (round) hook = cover;
            hand = Vector3.Lerp(at, hand, recover);
            hand.Y -= (round ? .127f : .043f) * MathF.Sin(MathF.PI * recover);
            // Start pronating before extension, particularly when the rear
            // fist has to turn out of a high guard.
            float twist = Smooth(-snap - .101f, .005f, t) * (1 - recover);
            roll = float.Lerp(roll, round ? .33f : 1.47f, twist);
            Vector3 tuck = round ? new(-.147f, .046f, -.306f) : new(jab ? .11f : -.11f, .025f, -.315f);
            other = Vector3.Lerp(other, tuck, round ? cover : cover * (1 - guard));
        }
        left.Place(joints.AsSpan(1), hold, lead, leadRoll, jab ? drive : 0, 0);
        right.Place(joints.AsSpan(5), hold, rear, rearRoll, jab ? 0 : drive, hook);
        return joints;
    }
}
