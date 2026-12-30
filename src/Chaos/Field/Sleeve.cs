using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>Drive the two sleeve sections and the crease between them.
/// Each arm has its own rest direction and elbow preference.</summary>
internal readonly struct Sleeve(uint elbow, uint upper, uint fold, Vector3 bind, Vector3 pole)
{
    internal void Hide(Span<JointOverride> joints)
    {
        joints[0] = JointOverride.LocalScale(elbow, 0);
        joints[1] = JointOverride.LocalScale(upper, 0);
        joints[2] = JointOverride.LocalScale(fold, 0);
    }

    internal const float UpperArm = .322f;

    internal static Quaternion Align(Vector3 from, Vector3 to)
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
    internal static Vector3 ToElbow(Vector3 toward, Vector3 pole, float forearm)
    {
        float distance = toward.Length();
        Vector3 line = distance > .0001f ? toward / distance : Vector3.UnitZ;
        Vector3 down = pole - line * Vector3.Dot(pole, line);
        if (down.LengthSquared() < .0001f) down = Vector3.UnitZ;
        down = Vector3.Normalize(down);

        // The elbow lies on the circle shared by two fixed-length links.
        distance = Math.Clamp(distance, UpperArm - forearm, UpperArm + forearm);
        float across = (distance * distance + forearm * forearm - UpperArm * UpperArm) / (2 * distance);
        float drop = MathF.Sqrt(MathF.Max(0, forearm * forearm - across * across));
        return (across * line + drop * down) / forearm;
    }

    // Returns the bend relative to the glove for a separately weighted cuff.
    internal Quaternion Place(Span<JointOverride> joints, Transform hold, Vector3 shoulder,
        Vector3 wrist, Quaternion turn, float follow)
    {
        float length = bind.Length();
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 toward = shoulder - (hold.Translation + Vector3.Transform(wrist, hold.Rotation));
        Vector3 lower = Vector3.Transform(ToElbow(toward, pole, length), inverse);
        Vector3 upperDirection = Vector3.Normalize(Vector3.Transform(toward, inverse) - lower * length);

        // Blend directions, since blending positions would shorten the arm.
        Vector3 rest = Vector3.Transform(bind / length, turn);
        Quaternion bend = Quaternion.Slerp(Quaternion.Identity, Align(rest, lower), follow);
        Quaternion forearm = bend * turn;
        Vector3 pivot = wrist + Vector3.Transform(bind, forearm);
        Quaternion arm = Quaternion.Slerp(Quaternion.Identity, Align(lower, upperDirection), follow) * forearm;
        // Support the inside of the fold. A direct skin blend between the
        // two sleeve directions loses volume at a right angle.
        Quaternion crease = Quaternion.Slerp(forearm, arm, .5f);
        joints[0] = JointOverride.Place(elbow, PoseSpace.Model, pivot, forearm);
        joints[1] = JointOverride.Place(upper, PoseSpace.Model, pivot, arm);
        joints[2] = JointOverride.Place(fold, PoseSpace.Model, pivot, crease);
        return bend;
    }
}
