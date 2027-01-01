using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

internal enum SwordStroke { Forehand, Backhand, Thrust }

/// <summary>The survey guard's curved sabre. Swing through the reticle with
/// the edge, or extend the point to it. The glove stays closed on the hilt.</summary>
internal sealed class Sabre(ReadOnlyMemory<AnimationJointInfo> rig)
{
    // The edge at the 61 cm station and the upswept point in sword.mjs.
    internal static readonly Vector3 Edge = new(0, .61f, .0068f);
    internal static readonly Vector3 Point = new(0, .8678f, .1324f);
    private static readonly Vector3 Wrist = new(.020116f, -.0184f, .03854f);
    private static readonly Vector3 Forearm = Vector3.Normalize(new Vector3(.37f, -.92f, .21f)) * .236f;
    private readonly uint elbow = AnimationJoints.IndexOf(rig.Span, "Shooting forearm");
    private readonly uint upper = AnimationJoints.IndexOf(rig.Span, "Shooting upper sleeve");
    private readonly uint fold = AnimationJoints.IndexOf(rig.Span, "Shooting elbow fold");
    private readonly JointOverride[] joints = new JointOverride[3];
    private SwordStroke previous;
    private SwordStroke? queued;
    private bool backhand;
    private float recovered;

    internal bool Active { get; private set; }
    internal SwordStroke Stroke { get; private set; }
    internal float Time { get; private set; }
    private static float HitsAt(SwordStroke stroke) => stroke == SwordStroke.Thrust ? 8f / 30 : .30f;
    internal float Contact => HitsAt(Stroke);
    internal float Duration => Stroke == SwordStroke.Thrust ? .78f : .84f;
    private float Link => Contact + .16f;
    /// <summary>The cut came straight out of the other one, before the arm was back.</summary>
    internal bool Linked => recovered < .5f && Stroke != SwordStroke.Thrust && previous != SwordStroke.Thrust && previous != Stroke;
    private float Recovery => Smooth(Link, Duration, Time);

    internal void Begin(bool thrust)
    {
        var next = thrust ? SwordStroke.Thrust : backhand ? SwordStroke.Backhand : SwordStroke.Forehand;
        Begin(next);
    }

    internal void Begin(SwordStroke next)
    {
        if (!Active || Time >= Link) Start(next);
        else if (Time >= Contact) queued ??= next;
    }

    private void Start(SwordStroke next)
    {
        // A second press can carry the follow-through straight into the
        // next wind-up, including part way through returning to guard.
        previous = Stroke;
        recovered = Active ? Recovery : 1;
        Stroke = next;
        if (next != SwordStroke.Thrust) backhand = next == SwordStroke.Forehand;
        queued = null;
        Time = 0;
        Active = true;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        if (queued is { } next && Time + seconds >= Link)
        {
            seconds -= Link - Time;
            Time = Link;
            Start(next);
        }
        Time = Math.Min(Time + seconds, Duration);
        Active = Time < Duration;
    }

    internal void ClearQueue() => queued = null;

    internal void Reset()
    {
        Active = backhand = false;
        queued = null;
    }

    private static Transform Mix(Transform a, Transform b, float t) =>
        new(Vector3.Lerp(a.Translation, b.Translation, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.One);

    // Local +Y follows the blade and -Z faces the cutting edge. Roll about
    // the blade first so the backhand presents the same edge on the return.
    private static Quaternion Aim(float yaw, float lift, float bank) =>
        Quaternion.CreateFromYawPitchRoll(yaw, lift - MathF.PI / 2, 0) *
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, bank);

    private static Transform Cut(SwordStroke stroke, float angle)
    {
        bool back = stroke == SwordStroke.Backhand;
        Quaternion centre = back ? Aim(.018f, .228f, -1.69f) : Aim(.224f, .17f, 1.14f);
        // The hand traces a short arc while the tip describes a much
        // larger one. At zero the sharpened edge crosses the aiming ray.
        float lift = MathF.Max(0, angle);
        float travel = back ? .335f - .14f * lift * lift : .236f;
        Vector3 arc = new(0, .236f * (MathF.Cos(angle) - 1), -travel * MathF.Sin(angle));
        Vector3 at = -Vector3.UnitZ * (back ? 1.175f : 1.105f) + Vector3.Transform(arc - Edge, centre);
        at.Y += .06f * lift * lift;
        return new(at, centre * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -angle), Vector3.One);
    }

    private static Transform Finish(SwordStroke stroke) => stroke == SwordStroke.Thrust
        ? new(new(.164f, -.121f, -.511f), Aim(.277f, .038f, .72f), Vector3.One)
        : Cut(stroke, .94f);

    internal Transform Hold(Transform ready)
    {
        if (!Active) return ready;
        if (Time >= Link) return Mix(Finish(Stroke), ready, Recovery);
        Transform start = recovered == 1 ? ready : Mix(Finish(previous), ready, recovered);
        return Drive(start, Stroke, Time - Contact);
    }

    internal static Vector3 ContactPoint(SwordStroke stroke, float offset)
    {
        Transform pose = Drive(new(Vector3.Zero, Quaternion.Identity, Vector3.One), stroke, offset);
        return pose.Translation + Vector3.Transform(stroke == SwordStroke.Thrust ? Point : Edge, pose.Rotation);
    }

    private static Transform Drive(Transform start, SwordStroke stroke, float t)
    {
        if (stroke == SwordStroke.Thrust)
        {
            Transform draw = new(new(.217f, -.119f, -.262f), Aim(.416f, .105f, .96f), Vector3.One);
            Quaternion turn = Aim(.268f, .026f, .84f);
            Transform reach = new(-Vector3.UnitZ * 1.468f - Vector3.Transform(Point, turn), turn, Vector3.One);
            Transform pose = Mix(start, draw, Smooth(-HitsAt(stroke), -.06f, t));
            float u = Math.Clamp(1 + t / .06f, 0, 1);
            pose = Mix(pose, reach, u * u * (2 - u));
            return Mix(pose, Finish(stroke), Smooth(0, .16f, t));
        }

        // Cross at peak speed. Spend 80 ms on the cut and let the wrist
        // carry the edge a little farther after it clears the centre.
        float sweep = Smooth(-.04f, .04f, t);
        float angle = .72f * (2 * sweep - 1) + .22f * Smooth(.04f, .16f, t);
        return Mix(start, Cut(stroke, angle), Smooth(-HitsAt(stroke), -.04f, t));
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold)
    {
        float reach = Smooth(Contact - .105f, Contact, Time) * (1 - Smooth(Contact, Link, Time));
        float wind = Smooth(0, Contact - .05f, Time);
        float follow = Active ? (1 - recovered * (1 - wind)) * (1 - Recovery) : 0;
        // Bring the elbow in behind the backhand. Blend it out through the
        // next wind-up if a second attack starts before the hand has settled.
        float back = (previous == SwordStroke.Backhand ? (1 - recovered) * (1 - wind) : 0)
            + (Stroke == SwordStroke.Backhand ? wind * (1 - Recovery) : 0);
        // Turn the right shoulder forward to reach across the chest, then
        // open it as the backhand travels right. Leave room to bend the elbow.
        float open = Stroke == SwordStroke.Backhand ? Smooth(Contact - .06f, Contact + .08f, Time) : 1;
        Vector3 across = Vector3.Lerp(new(.19f, -.16f, -.175f), new(.34f, -.17f, -.081f), open);
        Vector3 shoulder = Vector3.Lerp(new(.29f - .046f * reach, -.177f, -.05f - .107f * reach), across, back);
        Vector3 pole = Vector3.Lerp(new(.75f, -1, .08f), new(-.38f, -.68f, 1), back);
        Sleeve sleeve = new(elbow, upper, fold, Forearm, pole);
        sleeve.Place(joints, hold, shoulder, Wrist, Quaternion.Identity, follow);
        return joints;
    }
}
