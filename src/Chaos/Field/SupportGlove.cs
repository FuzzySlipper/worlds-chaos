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
    private readonly Sleeve sleeve;
    private readonly uint palm, cuff, thumb, thumbTip;
    private readonly (uint Base, uint Middle, uint Tip)[] fingers = new (uint, uint, uint)[4];

    internal SupportGlove(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        palm = Joint("Support palm");
        cuff = Joint("Support cuff");
        sleeve = new(Joint("Elbow"), Joint("Upper sleeve"), Joint("Elbow fold"), Elbow - Wrist, Pole);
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
            return Vector3.Transform(Sleeve.ToElbow(Shoulder - wrist, Pole, Forearm), Quaternion.Conjugate(rotation));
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
        Quaternion adjust = Sleeve.Align(guided, lower);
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
        float radius = Forearm + Sleeve.UpperArm - .009f;
        float far = along + MathF.Sqrt(radius * radius - (offset - ray * along).LengthSquared());
        const float ease = .10f;
        float travel = contact.Length() - (far - ease);
        return travel <= 0 ? contact : ray * (far - ease * ease / (ease + travel));
    }

    // A single wrist landmark in view space joins the stock and open
    // glove rigs. Travel under the fore-end before curling around it.
    internal const float HandOff = .36f;
    internal static readonly Vector3 Passing = new(-.093f, -.239f, -.389f);

    internal int LeaveStock(Span<JointOverride> joints, Transform hold, float away)
    {
        if (away >= HandOff)
        {
            Hide(joints);
            return 5;
        }
        float reach = FieldKit.Smooth(0, HandOff, away);
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 wrist = Vector3.Lerp(Wrist, Vector3.Transform(Passing - hold.Translation, inverse), reach);
        wrist.Y -= .039f * MathF.Sin(MathF.PI * reach);
        Quaternion turn = Quaternion.Slerp(Quaternion.Identity,
            inverse * Quaternion.CreateFromYawPitchRoll(.48f, .48f, -.12f), reach);
        Place(joints, wrist + Vector3.Transform(Grip - Wrist, turn), turn, hold, reach);
        for (int i = 0; i < 4; i++)
            Finger(joints, i, FieldKit.Smooth(.018f * i, .20f, away), 0);
        LatchThumb(joints, FieldKit.Smooth(0, .14f, away), 0);
        return Count;
    }

    // The open casting glove supplies this whole arm while it is off the stock.
    internal void Hide(Span<JointOverride> joints)
    {
        joints[0] = JointOverride.LocalScale(palm, 0);
        joints[1] = JointOverride.LocalScale(cuff, 0);
        sleeve.Hide(joints[2..]);
    }

    internal void Place(Span<JointOverride> joints, Vector3 at, Quaternion turn, Transform hold, float follow,
        Vector3 shoulderShift = default)
    {
        joints[0] = JointOverride.Place(palm, PoseSpace.Model, at, turn);
        Vector3 wrist = at + Vector3.Transform(Wrist - Grip, turn);
        Quaternion bend = sleeve.Place(joints[2..], hold, Shoulder + shoulderShift, wrist, turn, follow);
        Quaternion band = Quaternion.Slerp(Quaternion.Identity, bend, .78f) * turn;
        Vector3 seam = wrist + Vector3.Transform(Cuff - Wrist, band);
        joints[1] = JointOverride.Place(cuff, PoseSpace.Model, seam, band);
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
