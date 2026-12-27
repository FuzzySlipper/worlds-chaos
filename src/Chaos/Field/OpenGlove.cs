using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

// Finger curl is ordered index to little finger. Spread fans the digits
// across the palm. Turn is the whole forearm roll, before wrist flexion.
internal readonly record struct HandGesture(Vector3 Wrist, float Turn, float Flex, float Spread, Vector4 Curl, float Cup = 0)
{
    internal HandGesture To(HandGesture target, float t) => new(
        Vector3.Lerp(Wrist, target.Wrist, t), float.Lerp(Turn, target.Turn, t),
        float.Lerp(Flex, target.Flex, t), float.Lerp(Spread, target.Spread, t),
        Vector4.Lerp(Curl, target.Curl, t), float.Lerp(Cup, target.Cup, t));
}

internal sealed class OpenGlove
{
    internal const int Count = 19;
    private readonly uint root, palm, thumb, tip;
    private readonly uint[] fingers = new uint[12];
    private readonly int side;
    private readonly Sleeve sleeve;
    private readonly Vector3 pole;

    internal OpenGlove(ReadOnlyMemory<AnimationJointInfo> rig, string name, int side)
    {
        this.side = side;
        uint Joint(string part) => AnimationJoints.IndexOf(rig.Span, name + " " + part);
        root = Joint("arm");
        palm = Joint("palm");
        thumb = Joint("thumb");
        tip = Joint("thumb tip");
        for (int i = 0; i < 4; i++)
        {
            fingers[i * 3] = Joint($"finger {i}");
            fingers[i * 3 + 1] = Joint($"middle {i}");
            fingers[i * 3 + 2] = Joint($"tip {i}");
        }
        pole = new(side * .51f, -1, .12f);
        sleeve = new(Joint("forearm"), Joint("upper sleeve"), Joint("elbow fold"), Vector3.UnitZ * .236f, pole);
    }

    private Vector3 Shoulder => new(side * .253f, -.173f, -.045f);

    // Four joints along the row of knuckles, fitted to a 32 mm radius.
    // Each row gives base flexion, spread, middle flexion and tip flexion.
    private static readonly Vector4[] RoundGrip =
    [
        new(.972f, -.085f, .305f, .621f),
        new(.763f, .012f, .499f, .539f),
        new(.72f, -.047f, .423f, .512f),
        new(1.137f, .002f, .691f, .401f)
    ];

    internal Transform Palm(Transform hold, HandGesture gesture)
    {
        Vector3 wrist = gesture.Wrist with { X = side * gesture.Wrist.X };
        Vector3 back = Sleeve.ToElbow(Shoulder - (hold.Translation + Vector3.Transform(wrist, hold.Rotation)), pole, .236f);
        Quaternion arm = Sleeve.Align(Vector3.UnitZ, Vector3.Transform(back, Quaternion.Conjugate(hold.Rotation)));
        Quaternion turn = arm * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * gesture.Turn)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * gesture.Flex);
        return new(wrist, turn, Vector3.One);
    }

    internal int Place(Span<JointOverride> pose, Transform hold, HandGesture gesture, bool visible)
    {
        pose[0] = JointOverride.LocalScale(root, visible ? 1 : 0);
        if (!visible) return 1;
        Transform hand = Palm(hold, gesture);
        pose[1] = JointOverride.Place(palm, PoseSpace.Model, hand.Translation, hand.Rotation);
        sleeve.Place(pose[2..], hold, Shoulder, hand.Translation, hand.Rotation, 1);
        for (int i = 0; i < 4; i++)
        {
            int j = 3 * i;
            float curl = gesture.Curl[i];
            float spread = gesture.Spread * (.144f - i * .108f);
            Vector4 bend = Vector4.Lerp(new(.83f * curl, spread, 1.18f * curl, .66f * curl), RoundGrip[i], gesture.Cup);
            pose[5 + j] = JointOverride.AddLocalRotation(fingers[j], Quaternion.CreateFromYawPitchRoll(side * bend.X, bend.Y, 0));
            pose[6 + j] = JointOverride.AddLocalRotation(fingers[j + 1], Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * bend.Z));
            pose[7 + j] = JointOverride.AddLocalRotation(fingers[j + 2], Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * bend.W));
        }
        float pinch = gesture.Curl.X;
        Vector4 thumbBend = Vector4.Lerp(new(.36f * pinch - .16f * gesture.Spread, -.79f * pinch,
            .22f * gesture.Spread, -.64f * pinch), new(.82f, -.64f, -.16f, -.6f), gesture.Cup);
        pose[17] = JointOverride.AddLocalRotation(thumb, Quaternion.CreateFromYawPitchRoll(
            side * thumbBend.X, thumbBend.Y, side * thumbBend.Z));
        pose[18] = JointOverride.AddLocalRotation(tip, Quaternion.CreateFromAxisAngle(Vector3.UnitX, thumbBend.W));
        return Count;
    }
}
