using Chaos.Range;
using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Shared motion of the paper roll, sliding rod and support hand.
/// Each weapon maps its own pacing to this part of the reload.</summary>
internal sealed class MuzzleWork
{
    private const float BayonetCant = 1.21f;
    internal static readonly Vector3 Pocket = new(-.068f, -.338f, -.333f);
    internal static readonly Quaternion Fetch = Quaternion.CreateFromYawPitchRoll(.88f, .86f, .04f);
    private readonly uint paper, rod;
    private readonly Vector3 muzzle, stowed;
    private readonly float scale;
    private readonly bool shortRod;

    internal MuzzleWork(ReadOnlyMemory<AnimationJointInfo> rig, Vector3 muzzle, Vector3 stowed, float travel, bool shortRod = false)
    {
        paper = AnimationJoints.IndexOf(rig.Span, "Paper cartridge");
        rod = AnimationJoints.IndexOf(rig.Span, "Ramrod");
        this.muzzle = muzzle;
        this.stowed = stowed;
        this.shortRod = shortRod;
        scale = travel / .547f;
    }

    // The rod slides in two grasps. Keep the hand fixed on the shaft while
    // it moves, and take a new grip while the shaft rests.
    private static float RodLift(float t) =>
        .272f * Smooth(2.16f, 2.51f, t) + .275f * Smooth(2.76f, 3.06f, t)
        - .218f * Smooth(3.26f, 3.54f, t) - .227f * Smooth(3.76f, GunReload.Rammed, t)
        + .043f * (Smooth(4.05f, 4.18f, t) - Smooth(4.18f, 4.31f, t))
        + .227f * Smooth(4.34f, 4.61f, t) + .218f * Smooth(4.79f, 5.03f, t)
        - .547f * Smooth(5.23f, GunReload.Stowed, t);

    private static float GripAlongRod(float t) =>
        .459f - .245f * Smooth(2.51f, 2.76f, t) + .245f * Smooth(3.54f, 3.76f, t)
        - .245f * Smooth(4.61f, 4.79f, t) + .245f * Smooth(5.36f, GunReload.Stowed, t);

    internal static Transform Hold(Transform carry, Vector3 muzzle, float t, bool bayonet = false)
    {
        if (t <= .41f) return carry;
        // Let the butt drop out of frame. Compose this part around the
        // muzzle so that the small movements also travel through the stock.
        float lift = Smooth(.41f, 1.09f, t);
        float work = Smooth(1.72f, 2.26f, t) - Smooth(5.41f, 5.93f, t);
        float effort = RodLift(t) / .547f;
        float switchGrip = Smooth(2.95f, 3.14f, t) - Smooth(3.14f, 3.42f, t)
            - Smooth(4.91f, 5.11f, t) + Smooth(5.11f, 5.38f, t);
        float seat = Smooth(3.92f, 4.05f, t) - Smooth(4.05f, 4.19f, t)
            + Smooth(4.23f, 4.32f, t) - Smooth(4.32f, 4.46f, t);
        // Roll the blade to the right of the ramrod while the muzzle is up.
        float cant = bayonet ? BayonetCant : 0;
        Quaternion upright = Quaternion.CreateFromYawPitchRoll(1.1f + .09f * effort, 1.405f + .082f * work,
            cant - .28f - .13f * effort + .042f * seat + .095f * switchGrip);
        Vector3 tip = new(.041f - .023f * work - .014f * effort + .015f * switchGrip,
            -.056f - .067f * work - .02f * effort - .014f * seat, -.41f + .02f * work + .008f * effort);
        Vector3 at = tip - Vector3.Transform(muzzle, upright);
        at.X += .075f * MathF.Sin(lift * MathF.PI);
        at = Vector3.Lerp(carry.Translation, at, lift);
        Quaternion turn = Quaternion.Slerp(carry.Rotation, upright, lift);

        return new(at, turn, Vector3.One);
    }

    // The pistol rod clears the barrel in a single grasp.
    private float Lift(float t) => !shortRod ? RodLift(t) * scale : scale * (
        .547f * Smooth(2.16f, 3.06f, t) - .445f * Smooth(3.26f, GunReload.Rammed, t)
        + .043f * (Smooth(4.05f, 4.18f, t) - Smooth(4.18f, 4.31f, t))
        + .445f * Smooth(4.34f, 5.03f, t) - .547f * Smooth(5.23f, GunReload.Stowed, t));

    internal (Vector3 Hand, Quaternion Turn, float Curl, float Open) Pose(
        Span<JointOverride> joints, Transform hold, float t, bool bayonet = false,
        float cancelBlend = 1f)
    {
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 pocket = Vector3.Transform(Pocket - hold.Translation, inverse);
        Quaternion low = inverse * Fetch;

        // Bring the roll up from below the frame, clear the rim, and turn
        // it into line. Let the roll slip out of the fingers as it seats.
        float bring = Smooth(.99f, 1.61f, t);
        float feed = Smooth(1.62f, GunReload.Feed, t);
        // The round cartridge and rod can turn inside the hand. Keep the
        // original wrist angle when the right hand cants the stock.
        Quaternion upright = bayonet ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -BayonetCant) : Quaternion.Identity;
        Quaternion paperTurn = Quaternion.Slerp(low, upright, Smooth(1.22f, 1.6f, t));
        Vector3 roll = Vector3.Lerp(pocket, muzzle + Vector3.UnitZ * (.089f * feed - .037f * (1 - feed)), bring);
        roll += Vector3.Transform(new Vector3(-.124f, .076f, .035f), inverse) * MathF.Sin(MathF.PI * bring);
        if (cancelBlend < 1 && t < GunReload.Feed)
        {
            roll = Vector3.Lerp(pocket, roll, cancelBlend);
            paperTurn = Quaternion.Slerp(low, paperTurn, cancelBlend);
        }
        joints[0] = cancelBlend > .08f && t is >= .8f and < GunReload.Feed
            ? JointOverride.Place(paper, PoseSpace.Model, roll, paperTurn) : JointOverride.LocalScale(paper, 0);

        // Cross from the ferrules to the muzzle only once the rod is clear.
        float over = Smooth(3.06f, 3.26f, t) - Smooth(5.03f, 5.23f, t);
        Vector3 foot = stowed * new Vector3(1, 1 - over, 1) - Vector3.UnitZ * Lift(t);
        foot.X -= .023f * MathF.Sin(over * MathF.PI);
        Vector3 rodAt = cancelBlend < 1 ? Vector3.Lerp(stowed, foot, Smooth(.18f, 1f, cancelBlend)) : foot;
        joints[1] = JointOverride.Place(rod, PoseSpace.Model, rodAt, Quaternion.Identity);

        float takeRod = Smooth(1.78f, 2.15f, t);
        // Roll the forearm in toward the shaft and take it diagonally across
        // the palm. A square grip here bends the wrist back on every lift.
        float grasp = Smooth(.79f, 1.18f, t);
        Quaternion wrap = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (.77f + .19f * takeRod) * grasp)
            * Quaternion.CreateFromAxisAngle(SupportGlove.PalmNormal, .205f * grasp);
        Quaternion turn = paperTurn * wrap;
        Vector3 hand = roll - Vector3.Transform(Vector3.UnitZ * (.058f + .031f * feed), paperTurn)
            - Vector3.Transform(new Vector3(.009f, -.003f, 0), turn);
        Vector3 shaft = rodAt - Vector3.UnitZ * (shortRod ? .234f : GripAlongRod(t) * scale) - Vector3.Transform(new Vector3(.015f, -.003f, 0), turn);
        hand = Vector3.Lerp(hand, shaft, takeRod);
        hand += Vector3.Transform(new Vector3(-.05f, .01f, .039f), inverse) * MathF.Sin(takeRod * MathF.PI);
        float slide = shortRod ? 0 : Smooth(2.44f, 2.61f, t) - Smooth(2.61f, 2.82f, t)
            + Smooth(3.5f, 3.64f, t) - Smooth(3.64f, 3.8f, t)
            + Smooth(4.55f, 4.7f, t) - Smooth(4.7f, 4.83f, t);
        float open = Smooth(.28f, .5f, t) - Smooth(.7f, .94f, t)
            + .7f * (Smooth(1.73f, 1.96f, t) - Smooth(1.96f, 2.15f, t))
            + .62f * (Smooth(5.41f, 5.68f, t) - Smooth(5.77f, 6.01f, t));
        return (hand, turn, 1.72f + .67f * takeRod - .86f * slide, open);
    }

    internal void PoseRest(Span<JointOverride> joints)
    {
        joints[0] = JointOverride.LocalScale(paper, 0);
        joints[1] = JointOverride.Place(rod, PoseSpace.Model, stowed, Quaternion.Identity);
    }
}
