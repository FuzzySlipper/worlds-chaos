using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>One gauntlet shared by the carbine and the brass loading tool.
/// The palm owns contact. The elbow folds between the wrist and shoulder.</summary>
internal sealed class SupportGlove
{
    internal const int Count = 19;
    // Pivot positions from the stock maker, in model metres.
    internal static readonly Vector3 Grip = new(0, -.02f, -.1818f);
    private static readonly Vector3 Wrist = new(-.021f, -.085f, -.152f);
    private static readonly Vector3 Cuff = new(-.0455f, -.1447f, -.106f);
    private static readonly Vector3 Elbow = new(-.08f, -.27f, -.02f);
    private static readonly float Forearm = Vector3.Distance(Elbow, Wrist);
    private const float UpperArm = .322f;
    // First-person shoulder and the direction the left elbow prefers in camera space.
    private static readonly Vector3 Shoulder = new(-.306f, -.198f, -.127f);
    private static readonly Vector3 Pole = new(-.56f, -1, 0);
    private readonly uint palm, cuff, elbow, upper, fold, thumb, thumbTip;
    private readonly (uint Base, uint Middle, uint Tip)[] fingers = new (uint, uint, uint)[4];

    internal SupportGlove(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        palm = Joint("Support palm");
        cuff = Joint("Support cuff");
        elbow = Joint("Elbow");
        upper = Joint("Upper sleeve");
        fold = Joint("Elbow fold");
        thumb = Joint("Support thumb");
        thumbTip = Joint("Thumb tip");
        for (int i = 0; i < fingers.Length; i++)
            fingers[i] = (Joint($"Finger {i}"), Joint($"Knuckle {i}"), Joint($"Tip {i}"));
    }

    // Keep the centre on the same screen ray even as the lever swings past
    // full reach. Ease into extension so the elbow never snaps straight.
    internal static Vector3 Reach(Vector3 contact, Quaternion turn)
    {
        Vector3 ray = Vector3.Normalize(contact);
        Vector3 offset = Shoulder - Vector3.Transform(Wrist - Grip, turn);
        float along = Vector3.Dot(ray, offset);
        float radius = Forearm + UpperArm - .009f;
        float far = along + MathF.Sqrt(radius * radius - (offset - ray * along).LengthSquared());
        const float ease = .10f;
        float travel = contact.Length() - (far - ease);
        return travel <= 0 ? contact : ray * (far - ease * ease / (ease + travel));
    }

    private static Quaternion Align(Vector3 from, Vector3 to)
    {
        float dot = Vector3.Dot(from, to);
        if (dot < -.9999f)
        {
            Vector3 axis = MathF.Abs(from.X) < .9f ? Vector3.UnitX : Vector3.UnitY;
            return new(Vector3.Normalize(Vector3.Cross(from, axis)), 0);
        }
        return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1 + dot));
    }

    internal void Place(Span<JointOverride> joints, Vector3 at, Quaternion turn, Transform hold, float follow)
    {
        joints[0] = JointOverride.Place(palm, PoseSpace.Model, at, turn);
        Vector3 wrist = at + Vector3.Transform(Wrist - Grip, turn);
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 shoulder = Vector3.Transform(Shoulder - hold.Translation, inverse);
        Vector3 toward = shoulder - wrist;
        float distance = toward.Length();
        Vector3 line = distance > .0001f ? toward / distance : Vector3.Transform(Vector3.UnitZ, inverse);
        Vector3 pole = Vector3.Transform(Pole, inverse);
        Vector3 down = pole - line * Vector3.Dot(pole, line);
        if (down.LengthSquared() < .0001f) down = Vector3.Transform(Vector3.UnitZ, inverse);
        down = Vector3.Normalize(down);

        // The elbow lies on the circle shared by two fixed-length links.
        distance = Math.Clamp(distance, UpperArm - Forearm, UpperArm + Forearm);
        float across = (distance * distance + Forearm * Forearm - UpperArm * UpperArm) / (2 * distance);
        float drop = MathF.Sqrt(MathF.Max(0, Forearm * Forearm - across * across));
        Vector3 lower = (across * line + drop * down) / Forearm;
        Vector3 upperDirection = Vector3.Normalize(toward - lower * Forearm);

        // Blend directions as the glove leaves the stock. Blending the
        // positions instead would shorten the arm on the way out.
        Vector3 rest = Vector3.Transform((Elbow - Wrist) / Forearm, turn);
        Quaternion bend = Quaternion.Slerp(Quaternion.Identity, Align(rest, lower), follow);
        Quaternion forearm = bend * turn;
        Vector3 pivot = wrist + Vector3.Transform(Elbow - Wrist, forearm);
        Quaternion arm = Quaternion.Slerp(Quaternion.Identity, Align(lower, upperDirection), follow) * forearm;
        // Support the inside of the fold. A direct skin blend between the
        // two sleeve directions loses volume at a right angle.
        Quaternion crease = Quaternion.Slerp(forearm, arm, .5f);
        Quaternion band = Quaternion.Slerp(Quaternion.Identity, bend, .78f) * turn;
        Vector3 seam = wrist + Vector3.Transform(Cuff - Wrist, band);
        joints[1] = JointOverride.Place(cuff, PoseSpace.Model, seam, band);
        joints[2] = JointOverride.Place(elbow, PoseSpace.Model, pivot, forearm);
        joints[3] = JointOverride.Place(upper, PoseSpace.Model, pivot, arm);
        joints[4] = JointOverride.Place(fold, PoseSpace.Model, pivot, crease);
    }

    internal void Finger(Span<JointOverride> joints, int i, float open, float close)
    {
        float curl = open * (.32f + .199f * i);
        var finger = fingers[i];
        joints[5 + 3 * i] = JointOverride.AddLocalRotation(finger.Base,
            Quaternion.CreateFromYawPitchRoll(0, (.063f - .044f * i) * open, -(.39f + .064f * i) * open + .09f * close));
        joints[6 + 3 * i] = JointOverride.AddLocalRotation(finger.Middle, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.70f * curl + .32f * close));
        joints[7 + 3 * i] = JointOverride.AddLocalRotation(finger.Tip, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.35f * curl + .23f * close));
    }

    internal void LoaderThumb(Span<JointOverride> joints, float push)
    {
        joints[17] = JointOverride.AddLocalRotation(thumb, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -.03f * push));
        joints[18] = JointOverride.AddLocalRotation(thumbTip, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -.035f * push));
    }

    internal void Thumb(Span<JointOverride> joints, float peel, float reach)
    {
        joints[17] = JointOverride.AddLocalRotation(thumb,
            Quaternion.CreateFromYawPitchRoll(.20f * peel, -.35f * reach, .63f * peel - .14f * reach));
        joints[18] = JointOverride.AddLocalRotation(thumbTip,
            Quaternion.CreateFromYawPitchRoll(.12f * peel, .41f * reach, 0));
    }
}
