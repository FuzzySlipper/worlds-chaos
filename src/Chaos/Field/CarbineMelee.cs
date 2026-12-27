using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Two-handed strokes with the Redgate carbine. Both grips stay
/// on the wood. The stock and the point have different paths to the centre.</summary>
internal sealed class CarbineMelee(ReadOnlyMemory<AnimationJointInfo> rig)
{
    internal const int JointCount = 5 + 3;
    // Ends of the fitted model in camera convention, +Z toward the eye.
    internal static readonly Vector3 Point = new(.0632f, 0, -1.0821f);
    internal static readonly Vector3 Heel = new(0, -.068f, .3812f);
    private static readonly Vector3 Wrist = new(.0674f, -.0748f, .097f);
    private static readonly Vector3 Forearm = Vector3.Normalize(new Vector3(.7f, -.34f, .63f)) * .236f;
    private readonly Sleeve sleeve = new(AnimationJoints.IndexOf(rig.Span, "Shooting forearm"),
        AnimationJoints.IndexOf(rig.Span, "Shooting upper sleeve"), AnimationJoints.IndexOf(rig.Span, "Shooting elbow fold"),
        Forearm, new(.69f, -1, .12f));

    internal bool Active { get; private set; }
    internal bool Thrust { get; private set; }
    internal float Time { get; private set; }
    internal float Duration => Thrust ? .90f : 1.10f;
    internal float Drive => Smooth(0, Thrust ? .18f : .28f, Time) * (1 - Smooth(Thrust ? .57f : .72f, Duration, Time));

    internal void Begin(bool mounted)
    {
        if (Active) return;
        Active = true;
        Thrust = mounted;
        Time = 0;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        Time = Math.Min(Time + seconds, Duration);
        Active = Time < Duration;
    }

    internal void Reset() => Active = false;

    private static Transform At(Vector3 position, float yaw, float pitch, float roll) =>
        new(position, Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll), Vector3.One);

    private static Transform Mix(Transform a, Transform b, float t) =>
        new(Vector3.Lerp(a.Translation, b.Translation, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.One);

    internal Transform Hold(Transform ready)
    {
        // Build the full extension around the leading end. A long blade
        // magnifies even a small change of wrist angle at the breech.
        float t = Time;
        if (Thrust)
        {
            Transform gather = At(new(.192f, -.092f, -.196f), .363f, .105f, .71f);
            Quaternion reach = Quaternion.CreateFromYawPitchRoll(.195f, .089f, .44f);
            Transform outstretched = new(-Vector3.UnitZ * 1.56f - Vector3.Transform(Point, reach), reach, Vector3.One);
            Transform check = At(new(.149f, -.119f, -.45f), .19f, .084f, .29f);
            Transform withdraw = At(new(.206f, -.143f, -.258f), .30f, .043f, .085f);
            Transform pose = Mix(ready, gather, Smooth(0, .212f, t));
            pose = Mix(pose, outstretched, Smooth(.171f, .328f, t));
            pose = Mix(pose, check, Smooth(.33f, .427f, t));
            pose = Mix(pose, withdraw, Smooth(.46f, .704f, t));
            return Mix(pose, ready, Smooth(.619f, Duration, t));
        }

        // Lead with the muzzle going left, then lift the butt past the
        // right edge. Let the heel follow through and drop on the way back.
        Transform wind = At(new(.112f, -.104f, -.327f), .91f, .169f, -.55f);
        Transform across = At(new(-.062f, -.091f, -.414f), 1.48f, -.228f, -.688f);
        Quaternion strike = Quaternion.CreateFromYawPitchRoll(2.13f, -.38f, -.76f);
        Transform contact = new(new Vector3(.006f, .006f, -.582f) - Vector3.Transform(Heel, strike), strike, Vector3.One);
        Transform follow = At(new(-.348f, -.138f, -.383f), 2.32f, -.28f, -1.005f);
        Transform low = At(new(.014f, -.143f, -.381f), 1.28f, -.014f, -.38f);
        Transform swing = Mix(ready, wind, Smooth(0, .235f, t));
        swing = Mix(swing, across, Smooth(.152f, .353f, t));
        swing = Mix(swing, contact, Smooth(.264f, .438f, t));
        swing = Mix(swing, follow, Smooth(.439f, .585f, t));
        swing = Mix(swing, low, Smooth(.591f, .891f, t));
        return Mix(swing, ready, Smooth(.782f, Duration, t));
    }

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold)
    {
        float swing = Thrust ? 0 : Smooth(.09f, .411f, Time) * (1 - Smooth(.598f, .94f, Time));
        float lunge = Thrust ? Smooth(.16f, .323f, Time) * (1 - Smooth(.46f, .69f, Time)) : 0;
        // Let the fore-end roll in the left palm while the right shoulder
        // comes across. The wrist of the stock stays in the shooting hand.
        Quaternion slip = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .624f * swing);
        glove.Place(joints, SupportGlove.Grip, slip, hold, Drive,
            new Vector3(.096f * lunge - .05f * swing, -.025f * lunge, -.153f * lunge + .056f * swing));

        // Tuck the stock beside the chest before thrusting. Keep the
        // shoulder behind the eye until the wrist has passed it.
        Vector3 shoulder = Thrust ? new(.301f, -.165f, .055f - .112f * lunge)
            : new(.306f - .114f * swing, -.198f, -.127f - .111f * swing);
        sleeve.Place(joints[5..], hold, shoulder, Wrist, Quaternion.Identity, Drive);
    }
}
