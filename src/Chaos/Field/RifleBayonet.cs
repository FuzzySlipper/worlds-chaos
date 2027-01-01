using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>One sword bayonet travels from the belt to the barrel and back.
/// Its hilt and the support glove share the same contact while in motion.</summary>
internal sealed class RifleBayonet
{
    internal const float Duration = 2.52f;
    private const float Seat = 1.51f;
    internal const float Unfix = 1.14f;
    private readonly Vector3 muzzle, socket;
    private static readonly Vector3 Belt = new(-.145f, -.46f, -.31f);
    private static readonly Quaternion Sheathed = Quaternion.CreateFromYawPitchRoll(.76f, -.13f, -1.38f);
    private readonly uint blade, button;
    private float phase;
    private bool fixing;

    internal RifleBayonet(ReadOnlyMemory<AnimationJointInfo> rig, Vector3 muzzle)
    {
        this.muzzle = muzzle;
        socket = muzzle + new Vector3(.052f, 0, .0797f);
        blade = AnimationJoints.IndexOf(rig.Span, "Sword bayonet");
        button = AnimationJoints.IndexOf(rig.Span, "Bayonet catch");
    }

    internal bool Mounted { get; private set; }
    internal bool Active { get; private set; }
    internal (bool Fixing, float Time) View => (fixing, fixing ? phase : (Duration - phase) / Unfix);
    internal float Reach => Smooth(.12f, .53f, phase) * (1 - Smooth(1.76f, 2.34f, phase));

    internal void Begin()
    {
        if (Active) return;
        fixing = !Mounted;
        phase = fixing ? 0 : Duration;
        Active = true;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        phase = Math.Clamp(phase + (fixing ? seconds : -Unfix * seconds), 0, Duration);
        Mounted = phase >= Seat;
        Active = fixing ? phase < Duration : phase > 0;
    }

    internal void SetMounted(bool mounted)
    {
        Mounted = mounted;
        phase = mounted ? Duration : 0;
        Active = false;
    }

    internal void Reset() => Active = false;

    internal Transform Hold(Transform carry)
    {
        // Dip the stock before rolling the right-hand bar toward the left
        // glove. The same intermediate pose works from sights and inspection.
        float lift = Smooth(.09f, .77f, phase) * (1 - Smooth(1.73f, Duration, phase));
        float dip = Smooth(0, .65f, lift);
        float roll = Smooth(.29f, 1, lift);
        float click = Smooth(1.43f, Seat, phase) - Smooth(Seat, 1.65f, phase);
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(.65f, .76f - .032f * click, -1.94f - .04f * click);
        Vector3 at = new Vector3(.04f, -.02f - .012f * click, -.456f) - Vector3.Transform(muzzle, turn);
        Vector3 middle = Vector3.Lerp(carry.Translation, new(.203f, -.277f, -.258f), dip);
        Quaternion midway = Quaternion.Slerp(carry.Rotation, Quaternion.CreateFromYawPitchRoll(.61f, .4f, -.64f), dip);
        return new(Vector3.Lerp(middle, at, roll), Quaternion.Slerp(midway, turn, roll), Vector3.One);
    }

    internal JointOverride Rest => JointOverride.LocalScale(blade, Mounted ? 1 : 0);

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold)
    {
        float t = phase;
        float draw = Smooth(.54f, 1.17f, t);
        float slide = Smooth(1.18f, Seat, t);
        float press = fixing ? Smooth(1.32f, 1.47f, t) - Smooth(1.47f, Seat, t)
            : Smooth(1.23f, 1.37f, t) - Smooth(1.55f, 1.67f, t);
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 belt = Vector3.Transform(Belt - hold.Translation, inverse);
        // Line up the guard ring first. Only axial motion remains as it
        // slides home. Swing farther out to the side on the way to the belt.
        Vector3 hilt = Vector3.Lerp(belt, socket - Vector3.UnitZ * (.158f * (1 - slide)), draw);
        Vector3 arc = new(fixing ? -.198f : -.23f, fixing ? .09f : .05f, .052f);
        hilt += Vector3.Transform(arc, inverse) * MathF.Sin(MathF.PI * draw);
        Quaternion orientation = Quaternion.Slerp(inverse * Sheathed, Quaternion.Identity, Smooth(.55f, 1.12f, t));
        joints[0] = t < .51f ? JointOverride.LocalScale(blade, 0)
            : JointOverride.Place(blade, PoseSpace.Model, hilt, orientation);
        joints[1] = JointOverride.Place(button, PoseSpace.Local, new(0, -.005f * press, .0615f), Quaternion.Identity);

        float reach = Reach;
        float open = Smooth(.02f, .23f, t) - Smooth(.33f, .56f, t)
            + Smooth(1.57f, 1.84f, t) - Smooth(2.19f, 2.42f, t);
        Quaternion wrap = orientation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 2.07f)
            * Quaternion.CreateFromAxisAngle(SupportGlove.PalmNormal, -.1f);
        Vector3 at = Vector3.Lerp(SupportGlove.Grip, hilt, reach);
        at += Vector3.Transform(new Vector3(-.124f, -.048f, .065f), inverse) * MathF.Sin(MathF.PI * reach);
        Span<JointOverride> fingers = joints[2..];
        glove.Place(fingers, at, Quaternion.Slerp(Quaternion.Identity, wrap, reach), hold, reach);
        for (int i = 0; i < 4; i++)
            glove.Finger(fingers, i, open * (.74f + .08f * i), reach * (1 - open) * (1.28f + .13f * press));
        glove.LatchThumb(fingers, open, reach);
    }
}
