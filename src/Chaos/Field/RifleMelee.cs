using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Two-handed strokes with either rifle. Both grips stay
/// on the wood. The stock and the point have different paths to the centre.</summary>
internal sealed class RifleMelee(ReadOnlyMemory<AnimationJointInfo> rig, Vector3 muzzle, Vector3 heel)
{
    internal const int JointCount = 5 + 3;
    // Ends of the fitted model in camera convention, +Z toward the eye.
    private const float Projection = .5179f;
    private static Vector3 Tip(Vector3 end) => end + new Vector3(.0632f, 0, -Projection);
    internal Vector3 Point { get; } = Tip(muzzle);
    internal Vector3 Heel { get; } = heel;
    private static readonly Vector3 Wrist = new(.0674f, -.0748f, .097f);
    private static readonly Vector3 Forearm = Vector3.Normalize(new Vector3(.7f, -.34f, .63f)) * .236f;
    private readonly Sleeve sleeve = new(AnimationJoints.IndexOf(rig.Span, "Shooting forearm"),
        AnimationJoints.IndexOf(rig.Span, "Shooting upper sleeve"), AnimationJoints.IndexOf(rig.Span, "Shooting elbow fold"),
        Forearm, new(.69f, -1, .12f));

    internal bool Active { get; private set; }
    internal bool Thrust { get; private set; }
    internal float Time { get; private set; }
    private static float EndsAt(bool thrust) => thrust ? .90f : 1.10f;
    private static float ReleaseAt(bool thrust) => thrust ? .24f : .32f;
    private static float HitsAt(bool thrust) => thrust ? .30f : .40f;
    internal float Duration => EndsAt(Thrust);
    private float Release => ReleaseAt(Thrust);
    internal float Contact => HitsAt(Thrust);
    internal float Drive => Smooth(0, Release, Time) * (1 - Smooth(Thrust ? .57f : .72f, Duration, Time));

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

    internal Transform Hold(Transform ready) => Swing(ready, Time, Thrust, Thrust ? Point : Heel);

    internal static Vector3 ContactPoint(bool flintlock, bool thrust, float offset)
    {
        Vector3 muzzle = flintlock ? FlintlockShot.RifleMuzzle : CarbineShot.Muzzle;
        Vector3 point = thrust ? Tip(muzzle) : RifleHandling.Heel(flintlock);
        Transform pose = Swing(new(Vector3.Zero, Quaternion.Identity, Vector3.One), HitsAt(thrust) + offset, thrust, point);
        return pose.Translation + Vector3.Transform(point, pose.Rotation);
    }

    private static Transform Swing(Transform ready, float t, bool thrust, Vector3 point)
    {
        // Build the full extension around the leading end. A long blade
        // magnifies even a small change of wrist angle at the breech.
        float release = ReleaseAt(thrust);
        float contactTime = HitsAt(thrust);
        // Accelerate out of the wind-up. Keep speed through the last frame
        // before contact, then check the weapon sharply at the reticle.
        float u = Math.Clamp((t - release) / (contactTime - release), 0, 1);
        float strike = u * u * (2 - u);
        if (thrust)
        {
            Transform gather = At(new(.192f, -.092f, -.196f), .363f, .105f, .71f);
            // Keep the same hand extension. The longer barrel reaches
            // farther, with a slightly shallower angle to the sight line.
            float reference = Projection - CarbineShot.Muzzle.Z;
            float extra = -point.Z - reference;
            float slope = reference / -point.Z;
            Quaternion reach = Quaternion.CreateFromYawPitchRoll(.195f * slope, .089f * slope, .44f);
            Transform outstretched = new(-Vector3.UnitZ * (1.56f + extra) - Vector3.Transform(point, reach), reach, Vector3.One);
            Transform check = At(new(.149f, -.119f, -.45f), .19f, .084f, .29f);
            Transform withdraw = At(new(.206f, -.143f, -.258f), .30f, .043f, .085f);
            Transform pose = Mix(ready, gather, Smooth(0, release, t));
            pose = Mix(pose, outstretched, strike);
            pose = Mix(pose, check, Smooth(contactTime, .38f, t));
            pose = Mix(pose, withdraw, Smooth(.405f, .704f, t));
            return Mix(pose, ready, Smooth(.619f, EndsAt(thrust), t));
        }

        // Lead with the muzzle going left, then lift the butt past the
        // right edge. Let the heel follow through and drop on the way back.
        Transform wind = At(new(.112f, -.104f, -.327f), .91f, .169f, -.55f);
        Transform across = At(new(-.062f, -.091f, -.414f), 1.48f, -.228f, -.688f);
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(2.13f, -.38f, -.76f);
        Transform contact = new(-Vector3.UnitZ * .582f - Vector3.Transform(point, turn), turn, Vector3.One);
        Transform follow = At(new(-.348f, -.138f, -.383f), 2.32f, -.28f, -1.005f);
        Transform low = At(new(.014f, -.143f, -.381f), 1.28f, -.014f, -.38f);
        Transform swing = Mix(ready, wind, Smooth(0, .268f, t));
        swing = Mix(swing, across, Smooth(.21f, .385f, t));
        swing = Mix(swing, contact, strike);
        swing = Mix(swing, follow, Smooth(contactTime, .522f, t));
        swing = Mix(swing, low, Smooth(.555f, .891f, t));
        return Mix(swing, ready, Smooth(.782f, EndsAt(thrust), t));
    }

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold, float guard)
    {
        if (guard > 0)
        {
            // Keep the stock between both hands as the elbows rise behind it.
            glove.Place(joints, SupportGlove.Grip, Quaternion.Identity, hold, guard, new(-.028f, .054f, -.06f));
            sleeve.Place(joints[5..], hold, new(.294f, -.121f, -.099f), Wrist, Quaternion.Identity, guard);
            return;
        }
        float swing = Thrust ? 0 : Smooth(.155f, Contact, Time) * (1 - Smooth(.56f, .94f, Time));
        float lunge = Thrust ? Smooth(Release - .018f, Contact, Time) * (1 - Smooth(.405f, .69f, Time)) : 0;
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
