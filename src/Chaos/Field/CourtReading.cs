using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

// A fitting for a reader checking the figure on the left hand. These
// local rotations put the wrist 83 mm above shoulder height, 24 cm
// forward on the female frame and 26 cm on the male. Leave the fingers
// and breathing on the original clip. The wrist turns a little on its own.
internal sealed class CourtReading
{
    private readonly record struct Arm(Quaternion Upper, Quaternion Lower, Quaternion Wrist);
    private static readonly Arm Female = new(
        new(-.41071f, .20088f, .35484f, -.81551f), new(.71758f, -.31631f, -.35916f, .50599f),
        new(.14134f, -.10937f, -.08551f, .98018f));
    private static readonly Arm Male = new(
        new(-.43226f, .16446f, .34351f, -.81738f), new(.72116f, -.31381f, -.35078f, .50833f),
        new(.16836f, -.14240f, -.10213f, .97002f));
    private readonly uint shoulder, elbow, hand, neck, head;
    private readonly Arm arm;
    private readonly JointOverride[] pose = new JointOverride[5];

    internal CourtReading(ReadOnlySpan<AnimationJointInfo> joints, bool female)
    {
        shoulder = AnimationJoints.IndexOf(joints, "upperarm_l");
        elbow = AnimationJoints.IndexOf(joints, "lowerarm_l");
        hand = AnimationJoints.IndexOf(joints, "hand_l");
        neck = AnimationJoints.IndexOf(joints, "neck_01");
        head = AnimationJoints.IndexOf(joints, "head");
        arm = female ? Female : Male;
    }

    private static float Rise(float t)
    {
        float u = Math.Clamp(t, 0, 1);
        return u * u * (3 - 2 * u);
    }

    internal ReadOnlyMemory<JointOverride> Sample(float t)
    {
        float Hold(float delay) => Rise((t - .32f - delay) / 1.31f) - Rise((t - 4.23f - delay) / 1.48f);
        float turn = Rise((t - 1.7f) / 1.16f) - Rise((t - 3.36f) / .8f);
        float glance = Hold(-.18f);
        var fingers = arm.Wrist * Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * .32f);
        pose[0] = JointOverride.LocalRotation(shoulder, arm.Upper, Hold(0));
        pose[1] = JointOverride.LocalRotation(elbow, arm.Lower, Hold(.06f));
        pose[2] = JointOverride.LocalRotation(hand, fingers, Hold(.14f));
        pose[3] = Glance(neck, .34f * glance);
        pose[4] = Glance(head, .66f * glance);
        return pose;
    }

    private static JointOverride Glance(uint joint, float weight) => new(
        joint, PoseSpace.Model, Additive: true, OverrideRotation: true,
        Rotation: Quaternion.CreateFromYawPitchRoll(.43f * weight, .22f * weight, -.065f * weight),
        OverrideTranslation: false, Translation: default, OverrideScale: false, Scale: 1f, Weight: 1f);
}
