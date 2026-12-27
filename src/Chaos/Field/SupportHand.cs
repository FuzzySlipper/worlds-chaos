using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.CottageLatch;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>The fitted grasp in carbine.glb is the rest pose. Take only the
/// support hand off the stock, keeping the firing hand and sights together.</summary>
internal sealed class SupportHand
{
    private readonly SupportGlove glove;
    private readonly uint shootingThumb;
    private readonly JointOverride[] joints = new JointOverride[2 + CarbineShot.JointCount];
    private float lastRoll = -1;
    private bool lastMounted;
    private Transform target;
    internal CarbineBayonet Bayonet { get; }
    internal CarbineMelee Melee { get; }

    internal SupportHand(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        shootingThumb = AnimationJoints.IndexOf(rig.Span, "Shooting thumb");
        glove = new(rig);
        Bayonet = new(rig);
        Melee = new(rig);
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
        // The index and thumb meet at the upper end of the spindle.
        Quaternion turn = door.Lever.Rotation;
        Vector3 x = Camera(Vector3.Transform(Vector3.UnitZ, turn));
        Vector3 y = Camera(Vector3.Transform(-Vector3.UnitX, turn));
        Vector3 z = Camera(Vector3.Transform(-Vector3.UnitY, turn));
        Quaternion rotation = Quaternion.CreateFromRotationMatrix(new(
            x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        return SupportGlove.Reach(centre * .86f, rotation);
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float roll, CottageLatch door,
        Vector3 eye, Vector3 forward, float fieldOfView, CarbineShot? shot = null)
    {
        if (!door.Active && !Bayonet.Active && !Melee.Active && shot?.Active != true && lastRoll == roll && lastMounted == Bayonet.Mounted)
            return default;
        lastRoll = -1;
        float thumb = roll;
        if (Bayonet.Active) thumb *= 1 - Bayonet.Reach;
        else if (Melee.Active) thumb *= 1 - Melee.Drive;
        else if (shot is { Active: true }) thumb *= 1 - CarbineReload.Release(shot.Time);
        joints[0] = JointOverride.AddLocalRotation(shootingThumb, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.66f), thumb);
        if (Bayonet.Active)
        {
            Bayonet.Pose(joints.AsSpan(1), glove, hold);
            return joints.AsMemory(0, 3 + SupportGlove.Count);
        }
        joints[1] = Bayonet.Rest;
        if (Melee.Active)
        {
            Melee.Pose(joints.AsSpan(2), glove, hold);
            return joints.AsMemory(0, 2 + CarbineMelee.JointCount);
        }
        if (shot is { Active: true })
        {
            shot.Pose(joints.AsSpan(2), glove, hold);
            return joints;
        }
        // At rest the support hand returns to its fitted stock grip.
        if (!door.Active)
        {
            lastRoll = roll;
            lastMounted = Bayonet.Mounted;
            return joints.AsMemory(0, 2);
        }

        float t = door.Time;
        if (!door.Returning && t <= Released) target = OnHandle(door, eye, forward, fieldOfView);
        float reach = Smooth(.19f, .85f, t) * (1 - Smooth(Released, 2.32f, t)) * (1 - door.ReturnBlend);
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 Model(Vector3 p) => Vector3.Transform(p - hold.Translation, inverse);
        Vector3 arc = new Vector3(-.155f, -.025f, .052f) * MathF.Sin(MathF.PI * reach);
        // Clear the lower edge of the stock before turning over the hand.
        arc.Y -= .039f * Smooth(0, .13f, reach) * (1 - Smooth(.13f, .56f, reach));
        Vector3 at = Vector3.Lerp(SupportGlove.Grip, Model(target.Translation), reach) + Vector3.Transform(arc, inverse);
        // Roll the wrist through a consistent intermediate pose. An extreme
        // look angle can otherwise flip which way the hand turns.
        Quaternion midway = Quaternion.CreateFromYawPitchRoll(.70f, .84f, .03f);
        Quaternion turn = Quaternion.Slerp(Quaternion.Identity, inverse * midway, Smooth(0, .69f, reach));
        turn = Quaternion.Slerp(turn, inverse * target.Rotation, Smooth(.33f, 1, reach));
        Span<JointOverride> support = joints.AsSpan(2);
        glove.Place(support, at, turn, hold, reach);

        float Open(float u)
        {
            float away = Smooth(0, .24f, u) * (1 - Smooth(.79f, 1.03f, u));
            float back = Smooth(1.36f, Released, u) * (1 - Smooth(2.20f, Regrip - .04f, u));
            float withdraw = Smooth(0, .18f, door.ReturnBlend) * Smooth(0, .3f, reach);
            return MathF.Max(away + back, withdraw) * (1 - Smooth(.64f, 1, door.ReturnBlend));
        }

        // Clear the stock, then let the outer fingers curl a little in
        // transit. The thumb closes across the handle once the palm lands.
        float loose = MathF.Sin(MathF.PI * reach);
        for (int i = 0; i < 4; i++)
        {
            float open = Open(t - i * .013f);
            float close = reach * (1 - open);
            glove.Finger(support, i, open * (1 - (.32f - .07f * i) * loose), close);
        }
        glove.LatchThumb(support, Open(t), reach);
        return joints.AsMemory(0, 2 + SupportGlove.Count);
    }
}
