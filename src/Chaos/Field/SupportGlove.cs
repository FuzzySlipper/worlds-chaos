using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>One gauntlet shared by the carbine and the brass loading tool.
/// The palm is placed at its contact, with the sleeve anchored below frame.</summary>
internal sealed class SupportGlove
{
    internal const int Count = 17;
    // Pivot positions from the stock maker, in model metres.
    internal static readonly Vector3 Grip = new(0, -.02f, -.1818f);
    private static readonly Vector3 Wrist = new(-.021f, -.085f, -.152f);
    private static readonly Vector3 Cuff = new(-.0455f, -.1447f, -.106f);
    private static readonly Vector3 SleeveEnd = new(-.08f, -.27f, -.02f);
    private readonly uint palm, cuff, sleeve, thumb, thumbTip;
    private readonly (uint Base, uint Middle, uint Tip)[] fingers = new (uint, uint, uint)[4];

    internal SupportGlove(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        palm = Joint("Support palm");
        cuff = Joint("Support cuff");
        sleeve = Joint("Sleeve end");
        thumb = Joint("Support thumb");
        thumbTip = Joint("Thumb tip");
        for (int i = 0; i < fingers.Length; i++)
            fingers[i] = (Joint($"Finger {i}"), Joint($"Knuckle {i}"), Joint($"Tip {i}"));
    }

    internal void Place(Span<JointOverride> joints, Vector3 at, Quaternion turn, Vector3 anchor, float follow)
    {
        joints[0] = JointOverride.Place(palm, PoseSpace.Model, at, turn);

        // Follow the wrist at the seam and let the cloth spread the bend
        // down the sleeve. Its far end stays below the lower left of frame.
        Vector3 wrist = at + Vector3.Transform(Wrist - Grip, turn);
        Vector3 along = Vector3.Transform(SleeveEnd - Wrist, turn);
        Vector3 end = Vector3.Lerp(wrist + along, anchor, follow);
        Vector3 a = Vector3.Normalize(along);
        Vector3 b = end == wrist ? a : Vector3.Normalize(end - wrist);
        float dot = Vector3.Dot(a, b);
        Quaternion bend = dot < -.9999f ? Quaternion.Identity
            : Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1 + dot));
        // The top of the cuff follows some of the hand's roll. Ease the
        // rest of the turn into the wool down to the elbow.
        Quaternion arm = Quaternion.Slerp(Quaternion.Identity, bend, .58f) * turn;
        Vector3 seam = wrist + Vector3.Transform(Cuff - Wrist, arm);
        joints[1] = JointOverride.Place(cuff, PoseSpace.Model, seam, arm);
        joints[2] = JointOverride.Place(sleeve, PoseSpace.Model, end, bend * turn);
    }

    internal void Finger(Span<JointOverride> joints, int i, float open, float close)
    {
        float curl = open * (.32f + .199f * i);
        var finger = fingers[i];
        joints[3 + 3 * i] = JointOverride.AddLocalRotation(finger.Base,
            Quaternion.CreateFromYawPitchRoll(0, (.063f - .044f * i) * open, -(.39f + .064f * i) * open + .09f * close));
        joints[4 + 3 * i] = JointOverride.AddLocalRotation(finger.Middle, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.70f * curl + .32f * close));
        joints[5 + 3 * i] = JointOverride.AddLocalRotation(finger.Tip, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.35f * curl + .23f * close));
    }

    internal void Thumb(Span<JointOverride> joints, float peel, float reach)
    {
        joints[15] = JointOverride.AddLocalRotation(thumb,
            Quaternion.CreateFromYawPitchRoll(.20f * peel, -.35f * reach, .63f * peel - .14f * reach));
        joints[16] = JointOverride.AddLocalRotation(thumbTip,
            Quaternion.CreateFromYawPitchRoll(.12f * peel, .41f * reach, 0));
    }
}
