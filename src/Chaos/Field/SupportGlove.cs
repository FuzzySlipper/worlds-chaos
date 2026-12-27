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
    // The wrist-to-knuckle line and the row of knuckles define the glove's
    // axes. The stock itself is already held with the wrist bent back.
    private static readonly Vector3 Along = Vector3.Normalize(new Vector3(.0268f, -.0525f, -.1796f) - Wrist);
    internal static readonly Vector3 PalmNormal = Vector3.Normalize(Vector3.Cross(Along, -Vector3.UnitZ));
    private static readonly Vector3 ThumbSide = Vector3.Cross(PalmNormal, Along);
    // Artist's guide for a loose reach. These are projections of the
    // forearm on the glove axes. Let the forearm roll before bending sideways.
    private const float Degree = MathF.PI / 180;
    private static readonly float PalmBend = MathF.Sin(37 * Degree);
    private static readonly float BackBend = MathF.Sin(19 * Degree);
    private static readonly float SideBend = MathF.Sin(11 * Degree);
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

    // A round handle lets the hand settle at an angle that suits the arm.
    // Estimate the elbow, then roll the whole grip about the contact point.
    // A rigid grasp such as the loader already specifies this orientation.
    internal static Transform Reach(Vector3 contact, Quaternion turn)
    {
        Vector3 ArmInHand(Quaternion rotation)
        {
            Vector3 wrist = OnRay(contact, rotation) + Vector3.Transform(Wrist - Grip, rotation);
            return Vector3.Transform(ToElbow(Shoulder - wrist), Quaternion.Conjugate(rotation));
        }

        // Reaching up from below can fold the wrist far back. Take that
        // turn around the spindle first, keeping the fingers on the wood.
        Vector3 lower = ArmInHand(turn);
        float roll = Math.Clamp(-Vector3.Dot(lower, PalmNormal), 0, 37 * Degree);
        if (roll > 0)
        {
            turn *= Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);
            lower = ArmInHand(turn);
        }

        float flex = Math.Clamp(Vector3.Dot(lower, PalmNormal), -BackBend, PalmBend);
        float side = Math.Clamp(Vector3.Dot(lower, ThumbSide), -SideBend, SideBend);
        Vector3 guided = PalmNormal * flex + ThumbSide * side - Along * MathF.Sqrt(1 - flex * flex - side * side);
        Quaternion adjust = Align(guided, lower);
        // At oblique views keep the fingers around the spindle.
        const float maxTurn = 30 * Degree;
        if (adjust.W < MathF.Cos(maxTurn * .5f))
            adjust = Quaternion.Slerp(Quaternion.Identity, adjust, maxTurn / (2 * MathF.Acos(adjust.W)));
        turn *= adjust;
        return new(OnRay(contact, turn), turn, Vector3.One);
    }

    // Keep the centre on the same screen ray even as the lever swings past
    // full reach. Ease into extension so the elbow never snaps straight.
    private static Vector3 OnRay(Vector3 contact, Quaternion turn)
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

    // Unit direction from wrist to elbow, given wrist to shoulder in camera space.
    private static Vector3 ToElbow(Vector3 toward)
    {
        float distance = toward.Length();
        Vector3 line = distance > .0001f ? toward / distance : Vector3.UnitZ;
        Vector3 down = Pole - line * Vector3.Dot(Pole, line);
        if (down.LengthSquared() < .0001f) down = Vector3.UnitZ;
        down = Vector3.Normalize(down);

        // The elbow lies on the circle shared by two fixed-length links.
        distance = Math.Clamp(distance, UpperArm - Forearm, UpperArm + Forearm);
        float across = (distance * distance + Forearm * Forearm - UpperArm * UpperArm) / (2 * distance);
        float drop = MathF.Sqrt(MathF.Max(0, Forearm * Forearm - across * across));
        return (across * line + drop * down) / Forearm;
    }

    internal void Place(Span<JointOverride> joints, Vector3 at, Quaternion turn, Transform hold, float follow)
    {
        joints[0] = JointOverride.Place(palm, PoseSpace.Model, at, turn);
        Vector3 wrist = at + Vector3.Transform(Wrist - Grip, turn);
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 toward = Shoulder - (hold.Translation + Vector3.Transform(wrist, hold.Rotation));
        Vector3 lower = Vector3.Transform(ToElbow(toward), inverse);
        Vector3 upperDirection = Vector3.Normalize(Vector3.Transform(toward, inverse) - lower * Forearm);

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

    internal void ReloadThumb(Span<JointOverride> joints, float open, float release, float pinch)
    {
        float grasp = release * (1 - open);
        joints[17] = JointOverride.AddLocalRotation(thumb, Quaternion.CreateFromYawPitchRoll(0,
            .22f * open + (.8f - .5f * pinch) * grasp, .27f * open - (.34f - .08f * pinch) * grasp));
        joints[18] = JointOverride.AddLocalRotation(thumbTip, Quaternion.CreateFromYawPitchRoll(
            -.65f * grasp - .16f * open, .52f * grasp + .17f * open, -.82f * grasp));
    }

    internal void LatchThumb(Span<JointOverride> joints, float peel, float reach)
    {
        float grip = reach * (1 - peel);
        joints[17] = JointOverride.AddLocalRotation(thumb,
            Quaternion.CreateFromYawPitchRoll(.04f * grip, .22f * peel + .54f * grip, .27f * peel - .04f * grip));
        joints[18] = JointOverride.AddLocalRotation(thumbTip,
            Quaternion.CreateFromYawPitchRoll(-.53f * grip - .16f * peel, .63f * grip + .17f * peel, -.56f * grip));
    }
}
