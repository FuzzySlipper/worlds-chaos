using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;
using static Chaos.Field.CarbineShot;

namespace Chaos.Field;

/// <summary>The left hand works the muzzle while the right keeps the stock.
/// The paper, rod and cap are joints of the same model as the barrel.</summary>
internal sealed class CarbineReload
{
    internal const float Ready = 7.26f;
    internal const int Parts = 3;
    private const float BayonetCant = 1.21f;
    private static readonly Vector3 Stowed = new(0, -.021f, -.058f);
    private static readonly Vector3 Pocket = new(-.068f, -.338f, -.333f);
    private static readonly Quaternion Fetch = Quaternion.CreateFromYawPitchRoll(.88f, .86f, .04f);
    private readonly uint paper, rod, cap;

    internal CarbineReload(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        paper = AnimationJoints.IndexOf(rig.Span, "Paper cartridge");
        rod = AnimationJoints.IndexOf(rig.Span, "Ramrod");
        cap = AnimationJoints.IndexOf(rig.Span, "Copper cap");
    }

    // The rod slides in two grasps. Keep the hand fixed on the shaft while
    // it moves, and take a new grip while the shaft rests.
    private static float RodLift(float t) =>
        .272f * Smooth(2.16f, 2.51f, t) + .275f * Smooth(2.76f, 3.06f, t)
        - .218f * Smooth(3.26f, 3.54f, t) - .227f * Smooth(3.76f, 4.04f, t)
        + .043f * (Smooth(4.05f, 4.18f, t) - Smooth(4.18f, 4.31f, t))
        + .227f * Smooth(4.34f, 4.61f, t) + .218f * Smooth(4.79f, 5.03f, t)
        - .547f * Smooth(5.23f, 5.59f, t);

    private static float GripAlongRod(float t) =>
        .459f - .245f * Smooth(2.51f, 2.76f, t) + .245f * Smooth(3.54f, 3.76f, t)
        - .245f * Smooth(4.61f, 4.79f, t) + .245f * Smooth(5.36f, 5.59f, t);

    internal static Transform Hold(Transform carry, float t, bool bayonet)
    {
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
        Vector3 at = tip - Vector3.Transform(Muzzle, upright);
        at.X += .075f * MathF.Sin(lift * MathF.PI);
        at = Vector3.Lerp(carry.Translation, at, lift);
        Quaternion turn = Quaternion.Slerp(carry.Rotation, upright, lift);

        // Roll the lock toward the eye. The stock yields to the press of
        // the thumb, then turns forward as the support hand takes its weight.
        float present = Smooth(5.56f, 6.12f, t);
        float press = Smooth(6.34f, 6.48f, t) - Smooth(6.5f, 6.68f, t);
        at = Vector3.Lerp(at, new(.109f, -.09f - .008f * press, -.363f - .008f * press), present);
        turn = Quaternion.Slerp(turn, Quaternion.CreateFromYawPitchRoll(.95f, .145f, -.24f + .04f * press), present);
        float back = Smooth(6.57f, Ready, t);
        return new(Vector3.Lerp(at, carry.Translation, back), Quaternion.Slerp(turn, carry.Rotation, back), Vector3.One);
    }

    internal static float Release(float t) => Smooth(.34f, .82f, t) * (1 - Smooth(6.68f, 7.16f, t));

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold, float t, bool bayonet)
    {
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 Model(Vector3 p) => Vector3.Transform(p - hold.Translation, inverse);
        Vector3 pocket = Model(Pocket);
        Quaternion low = inverse * Fetch;

        // Bring the roll up from below the frame, clear the rim, and turn
        // it into line. Let the roll slip out of the fingers as it seats.
        float bring = Smooth(.99f, 1.61f, t);
        float feed = Smooth(1.62f, 1.98f, t);
        // The round cartridge and rod can turn inside the hand. Keep the
        // original wrist angle when the right hand cants the stock.
        Quaternion upright = bayonet ? Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -BayonetCant) : Quaternion.Identity;
        Quaternion paperTurn = Quaternion.Slerp(low, upright, Smooth(1.22f, 1.6f, t));
        Vector3 roll = Vector3.Lerp(pocket, Muzzle + Vector3.UnitZ * (.089f * feed - .037f * (1 - feed)), bring);
        roll += Vector3.Transform(new Vector3(-.124f, .076f, .035f), inverse) * MathF.Sin(MathF.PI * bring);
        joints[0] = t is >= .8f and < 2f
            ? JointOverride.Place(paper, PoseSpace.Model, roll, paperTurn) : JointOverride.LocalScale(paper, 0);

        // Cross from the ferrules to the muzzle only once the rod is clear.
        float over = Smooth(3.06f, 3.26f, t) - Smooth(5.03f, 5.23f, t);
        Vector3 foot = Stowed * new Vector3(1, 1 - over, 1) - Vector3.UnitZ * RodLift(t);
        foot.X -= .023f * MathF.Sin(over * MathF.PI);
        joints[1] = JointOverride.Place(rod, PoseSpace.Model, foot, Quaternion.Identity);

        float fetch = Smooth(5.99f, 6.4f, t);
        float place = Smooth(6.37f, 6.48f, t);
        Vector3 copper = Vector3.Lerp(pocket, PinTop, fetch);
        copper += Vector3.Transform(new Vector3(-.078f, .105f, .018f), inverse) * MathF.Sin(fetch * MathF.PI);
        copper += Vector3.UnitY * (.032f * (1 - place));
        joints[2] = t < .18f ? JointOverride.LocalScale(cap, 1)
            : t < 5.91f ? JointOverride.LocalScale(cap, 0)
            : JointOverride.Place(cap, PoseSpace.Model, copper, Quaternion.Identity);

        float takeRod = Smooth(1.78f, 2.15f, t);
        float stow = Smooth(5.53f, 5.94f, t);
        float release = Release(t);
        float pinch = Smooth(5.68f, 6.02f, t) - Smooth(6.59f, 6.96f, t);
        // Roll the forearm in toward the shaft and take it diagonally across
        // the palm. A square grip here bends the wrist back on every lift.
        float grasp = Smooth(.79f, 1.18f, t);
        Quaternion wrap = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (.77f + .19f * takeRod) * grasp)
            * Quaternion.CreateFromAxisAngle(SupportGlove.PalmNormal, .205f * grasp);
        Quaternion turn = paperTurn * wrap;
        Vector3 hand = roll - Vector3.Transform(Vector3.UnitZ * (.058f + .031f * feed), paperTurn)
            - Vector3.Transform(new Vector3(.009f, -.003f, 0), turn);
        Vector3 shaft = foot - Vector3.UnitZ * GripAlongRod(t) - Vector3.Transform(new Vector3(.015f, -.003f, 0), turn);
        hand = Vector3.Lerp(hand, shaft, takeRod);
        hand += Vector3.Transform(new Vector3(-.05f, .01f, .039f), inverse) * MathF.Sin(takeRod * MathF.PI);
        if (t >= 5.53f)
        {
            // The cap is held between the index and thumb. Leave it on the
            // lock when the fingers open, then pass outside the fore-end.
            Quaternion tips = Quaternion.Normalize(new Quaternion(-.645f, -.7f, .265f, .153f));
            turn = Quaternion.Slerp(turn, inverse * tips, stow);
            hand = Vector3.Lerp(hand, copper - Vector3.Transform(new Vector3(.011f, .0235f, -.046f), turn), stow);
        }
        if (t > 6.68f)
        {
            // As the stock turns forward the pinch passes through a half
            // turn relative to it. Roll palm-up first so the shortest path
            // back to the grip cannot switch sides mid-reach.
            turn = Quaternion.Slerp(inverse * Fetch, turn, Smooth(.32f, 1, release));
            turn = Quaternion.Slerp(Quaternion.Identity, turn, Smooth(0, .62f, release));
        }
        else if (t < .82f) turn = Quaternion.Slerp(Quaternion.Identity, turn, release);
        hand = Vector3.Lerp(SupportGlove.Grip, hand, release);
        hand += Vector3.Transform(new Vector3(-.113f, -.034f, .052f), inverse) * MathF.Sin(release * MathF.PI);
        float slide = Smooth(2.44f, 2.61f, t) - Smooth(2.61f, 2.82f, t)
            + Smooth(3.5f, 3.64f, t) - Smooth(3.64f, 3.8f, t)
            + Smooth(4.55f, 4.7f, t) - Smooth(4.7f, 4.83f, t);
        float open = Smooth(.28f, .5f, t) - Smooth(.7f, .94f, t)
            + .7f * (Smooth(1.73f, 1.96f, t) - Smooth(1.96f, 2.15f, t))
            + .62f * (Smooth(5.41f, 5.68f, t) - Smooth(5.77f, 6.01f, t))
            + Smooth(6.48f, 6.73f, t) - Smooth(7.04f, Ready, t);
        Span<JointOverride> fingers = joints[Parts..];
        glove.Place(fingers, hand, turn, hold, release);
        for (int i = 0; i < 4; i++)
        {
            float curl = 1.72f + .67f * takeRod - .86f * slide;
            if (i == 3) curl -= 2.31f * pinch;
            glove.Finger(fingers, i, open * (.7f + .09f * i), release * (1 - open) * curl);
        }
        glove.ReloadThumb(fingers, open, release, pinch);
    }
}
