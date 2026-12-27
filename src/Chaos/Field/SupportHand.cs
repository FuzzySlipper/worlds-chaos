using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.CottageLatch;

namespace Chaos.Field;

/// <summary>The fitted grasp in carbine.glb is the rest pose. Take only the
/// support hand off the stock, keeping the firing hand and sights together.</summary>
internal sealed class SupportHand
{
    // Pivot positions from the stock maker, in model metres.
    private static readonly Vector3 Grip = new(0, -.02f, -.1818f);
    private static readonly Vector3 Cuff = new(-.0455f, -.1447f, -.106f);
    private static readonly Vector3 SleeveEnd = new(-.08f, -.27f, -.02f);
    private readonly uint shootingThumb, palm, cuff, sleeve, thumb, thumbTip;
    private readonly (uint Base, uint Middle, uint Tip)[] fingers = new (uint, uint, uint)[4];
    private readonly JointOverride[] joints = new JointOverride[18];
    private float lastRoll = -1;
    private Transform target;

    internal SupportHand(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        shootingThumb = Joint("Shooting thumb");
        palm = Joint("Support palm");
        cuff = Joint("Support cuff");
        sleeve = Joint("Sleeve end");
        thumb = Joint("Support thumb");
        thumbTip = Joint("Thumb tip");
        for (int i = 0; i < fingers.Length; i++)
            fingers[i] = (Joint($"Finger {i}"), Joint($"Knuckle {i}"), Joint($"Tip {i}"));
    }

    internal static Transform Lower(Transform hold, CottageLatch door)
    {
        float tilt = Smooth(.14f, .68f, door.Time) * (1 - Smooth(1.80f, 2.34f, door.Time)) * (1 - door.ReturnBlend);
        return new(hold.Translation + new Vector3(.078f, -.052f, 0) * tilt,
            Quaternion.CreateFromYawPitchRoll(-.22f * tilt, -.14f * tilt, .08f * tilt) * hold.Rotation, Vector3.One);
    }

    // The scene and the hands use different lenses. Match the same point
    // on the screen, including off-centre and when the player looks down.
    internal static Transform OnHandle(CottageLatch door, Vector3 eye, Vector3 forward, float fieldOfView)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        Vector3 Camera(Vector3 v) => new(Vector3.Dot(v, right), Vector3.Dot(v, up), -Vector3.Dot(v, forward));
        float lens = MathF.Tan(FieldKit.VerticalFieldOfView * MathF.PI / 360) / MathF.Tan(fieldOfView * MathF.PI / 360);
        Vector3 centre = Camera(door.Handle - eye) * new Vector3(lens, lens, 1);
        // Thumb to the front, index at the top of the wooden spindle.
        Quaternion turn = door.Lever.Rotation;
        Vector3 x = Camera(Vector3.Transform(Vector3.UnitZ, turn));
        Vector3 y = Camera(Vector3.Transform(-Vector3.UnitX, turn));
        Vector3 z = Camera(Vector3.Transform(-Vector3.UnitY, turn));
        Quaternion rotation = Quaternion.CreateFromRotationMatrix(new(
            x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        return new(centre * .86f, rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.52f), Vector3.One);
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float roll, CottageLatch door,
        Vector3 eye, Vector3 forward, float fieldOfView)
    {
        if (!door.Active && lastRoll == roll) return default;
        lastRoll = door.Active ? -1 : roll;
        joints[0] = JointOverride.AddLocalRotation(shootingThumb, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.66f), roll);
        // Replacing the overrides with just the shooting thumb restores all
        // the original contacts, even after a cancelled reach.
        if (!door.Active) return joints.AsMemory(0, 1);

        float t = door.Time;
        if (!door.Returning && t <= Released) target = OnHandle(door, eye, forward, fieldOfView);
        float reach = Smooth(.19f, .85f, t) * (1 - Smooth(Released, 2.32f, t)) * (1 - door.ReturnBlend);
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 Model(Vector3 p) => Vector3.Transform(p - hold.Translation, inverse);
        Vector3 arc = new Vector3(-.155f, -.025f, .052f) * MathF.Sin(MathF.PI * reach);
        // Clear the lower edge of the stock before turning over the hand.
        arc.Y -= .039f * Smooth(0, .13f, reach) * (1 - Smooth(.13f, .56f, reach));
        Vector3 at = Vector3.Lerp(Grip, Model(target.Translation), reach) + Vector3.Transform(arc, inverse);
        // Roll the wrist through a consistent intermediate pose. An extreme
        // look angle can otherwise flip which way the hand turns.
        Quaternion midway = Quaternion.CreateFromYawPitchRoll(1.13f, .76f, -.24f);
        Quaternion turn = Quaternion.Slerp(Quaternion.Identity, inverse * midway, Smooth(0, .69f, reach));
        turn = Quaternion.Slerp(turn, inverse * target.Rotation, Smooth(.33f, 1, reach));
        joints[1] = JointOverride.Place(palm, PoseSpace.Model, at, turn);

        // Follow the wrist at the seam and let the cloth spread the bend
        // down the sleeve. Its far end stays below the lower left of frame.
        Vector3 wrist = at + Vector3.Transform(Cuff - Grip, turn);
        Vector3 along = Vector3.Transform(SleeveEnd - Cuff, turn);
        Vector3 end = Vector3.Lerp(wrist + along, Model(new(-.19f, -.26f, -.126f)), reach);
        Vector3 a = Vector3.Normalize(along);
        Vector3 b = end == wrist ? a : Vector3.Normalize(end - wrist);
        float dot = Vector3.Dot(a, b);
        Quaternion bend = dot < -.9999f ? Quaternion.Identity
            : Quaternion.Normalize(new Quaternion(Vector3.Cross(a, b), 1 + dot));
        joints[2] = JointOverride.Place(cuff, PoseSpace.Model, wrist, Quaternion.Slerp(Quaternion.Identity, bend, .42f) * turn);
        joints[3] = JointOverride.Place(sleeve, PoseSpace.Model, end, bend * turn);

        float Open(float u)
        {
            float away = Smooth(0, .24f, u) * (1 - Smooth(.79f, 1.03f, u));
            float back = Smooth(1.36f, Released, u) * (1 - Smooth(2.20f, Regrip - .04f, u));
            float withdraw = Smooth(0, .18f, door.ReturnBlend) * Smooth(0, .3f, reach);
            return MathF.Max(away + back, withdraw) * (1 - Smooth(.64f, 1, door.ReturnBlend));
        }

        // Uncurl from the little finger to the index. The thumb peels
        // independently, on the opposite side of each grip.
        for (int i = 0; i < fingers.Length; i++)
        {
            float open = Open(t - i * .013f);
            float close = reach * (1 - open);
            float curl = open * (.32f + .199f * i);
            var finger = fingers[i];
            joints[4 + 3 * i] = JointOverride.AddLocalRotation(finger.Base,
                Quaternion.CreateFromYawPitchRoll(0, (.063f - .044f * i) * open, -(.39f + .064f * i) * open + .09f * close));
            joints[5 + 3 * i] = JointOverride.AddLocalRotation(finger.Middle, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.70f * curl + .32f * close));
            joints[6 + 3 * i] = JointOverride.AddLocalRotation(finger.Tip, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.35f * curl + .23f * close));
        }
        float peel = Open(t);
        joints[16] = JointOverride.AddLocalRotation(thumb,
            Quaternion.CreateFromYawPitchRoll(.20f * peel, -.35f * reach, .63f * peel - .14f * reach));
        joints[17] = JointOverride.AddLocalRotation(thumbTip,
            Quaternion.CreateFromYawPitchRoll(.12f * peel, .41f * reach, 0));
        return joints;
    }
}
