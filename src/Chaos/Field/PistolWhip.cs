using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Strike with the capped butt while keeping the index off the
/// trigger. Poses are authored at the grip so both guns use the same hand.</summary>
internal sealed class PistolWhip(ReadOnlyMemory<AnimationJointInfo> rig, bool flintlock)
{
    // The revolver is authored at the palm, the flintlock at the breech.
    private readonly Vector3 grip = flintlock ? new(0, -.077f, .036f) : Vector3.Zero;
    internal Vector3 Heel { get; } = flintlock ? new(0, -.1705f, .0933f) : new(0, -.0755f, .0484f);
    private readonly Sleeve sleeve = new(AnimationJoints.IndexOf(rig.Span, "Shooting forearm"),
        AnimationJoints.IndexOf(rig.Span, "Shooting upper sleeve"), AnimationJoints.IndexOf(rig.Span, "Shooting elbow fold"),
        Vector3.Normalize(new Vector3(.42f, -.48f, .87f)) * .236f, new(.91f, -.48f, .12f));

    internal bool Active { get; private set; }
    internal float Time { get; private set; }
    internal float Contact => flintlock ? 10f / 30 : 8f / 30;
    internal float Duration => flintlock ? .88f : .76f;

    internal void Begin()
    {
        if (Active) return;
        Active = true;
        Time = 0;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        Time = Math.Min(Time + seconds, Duration);
        Active = Time < Duration;
    }

    internal void Reset() => Active = false;

    private Transform At(Vector3 palm, float yaw, float pitch, float roll)
    {
        Quaternion rotation = Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll);
        return new(palm - Vector3.Transform(grip, rotation), rotation, Vector3.One);
    }

    private static Transform Mix(Transform a, Transform b, float weight) =>
        new(Vector3.Lerp(a.Translation, b.Translation, weight), Quaternion.Slerp(a.Rotation, b.Rotation, weight), Vector3.One);

    internal Transform Hold(Transform ready)
    {
        if (!Active) return ready;
        float t = Time - Contact;
        float wind = Smooth(0, Contact - .065f, Time);
        Transform windup = At(new(.225f, .088f, -.336f), .59f, .64f, .53f);
        Transform hand = Mix(ready, windup, wind);
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(.71f, .927f, .267f);
        Transform hit = new(-Vector3.UnitZ * .583f - Vector3.Transform(Heel, turn), turn, Vector3.One);
        float u = Math.Clamp(1 + t / .065f, 0, 1);
        hand = Mix(hand, hit, u * u * (2 - u));
        // The elbow keeps moving past the strike. Return along the bottom
        // of the screen, clear of the target.
        hand = Mix(hand, At(new(-.135f, -.012f, -.491f), 1.235f, .347f, .82f), Smooth(0, .108f, t));
        hand = Mix(hand, At(new(.034f, -.177f, -.41f), .97f, .126f, .46f), Smooth(.086f, .344f, t));
        return Mix(hand, ready, Smooth(.237f, Duration - Contact, t));
    }

    internal void Pose(Span<JointOverride> arm, Transform hold)
    {
        float reach = Smooth(Contact - .142f, Contact, Time) * (1 - Smooth(Contact + .098f, Contact + .305f, Time));
        float bend = Smooth(0, Contact - .07f, Time) * (1 - Smooth(Contact + .24f, Duration, Time));
        Vector3 shoulder = new(.303f - .108f * reach, -.162f - .053f * reach, -.026f - .131f * reach);
        sleeve.Place(arm, hold, shoulder, grip + new Vector3(.0214f, -.0184f, .04744f), Quaternion.Identity, bend);
    }
}
