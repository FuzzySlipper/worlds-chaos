using Chaos.Range;
using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;
using static Chaos.Field.CarbineShot;

namespace Chaos.Field;

/// <summary>The left hand works the muzzle while the right keeps the stock.
/// The paper, rod and cap are joints of the same model as the barrel.</summary>
internal sealed class CarbineReload
{
    internal const float Start = GunReload.CarbineStart;
    internal const float Ready = GunReload.CarbineEnd;
    internal const float Duration = Ready - Start;
    internal const int Parts = 3;
    private readonly MuzzleWork work;
    private readonly uint cap;

    internal CarbineReload(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        work = new(rig, Muzzle, new(0, -.021f, -.058f), .547f);
        cap = AnimationJoints.IndexOf(rig.Span, "Copper cap");
    }

    internal JointOverride CapAtRest(bool visible) => JointOverride.LocalScale(cap, visible ? 1 : 0);

    internal static Transform Hold(Transform carry, float t, bool bayonet)
    {
        Transform upright = MuzzleWork.Hold(carry, Muzzle, t, bayonet);
        Vector3 at = upright.Translation;
        Quaternion turn = upright.Rotation;
        // Roll the lock toward the eye. The stock yields to the press of
        // the thumb, then turns forward as the support hand takes its weight.
        float present = Smooth(5.56f, 6.12f, t);
        float press = Smooth(6.34f, GunReload.Capped, t) - Smooth(6.5f, 6.68f, t);
        at = Vector3.Lerp(at, new(.109f, -.09f - .008f * press, -.363f - .008f * press), present);
        turn = Quaternion.Slerp(turn, Quaternion.CreateFromYawPitchRoll(.95f, .145f, -.24f + .04f * press), present);
        float back = Smooth(6.57f, Ready, t);
        return new(Vector3.Lerp(at, carry.Translation, back), Quaternion.Slerp(turn, carry.Rotation, back), Vector3.One);
    }

    internal static float Release(float t) => Smooth(.34f, .82f, t) * (1 - Smooth(6.68f, 7.16f, t));

    internal void PoseRest(Span<JointOverride> joints, SupportGlove glove, Transform hold, bool capVisible)
    {
        work.PoseRest(joints);
        joints[2] = JointOverride.LocalScale(cap, capVisible ? 1 : 0);
        Span<JointOverride> fingers = joints[Parts..];
        glove.Place(fingers, SupportGlove.Grip, Quaternion.Identity, hold, 0);
        for (int i = 0; i < 4; i++) glove.Finger(fingers, i, 0, 0);
        glove.ReloadThumb(fingers, 0, 0, 0);
    }

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold, float t, bool bayonet,
        float cancelBlend = 1f, bool capped = false)
    {
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 pocket = Vector3.Transform(MuzzleWork.Pocket - hold.Translation, inverse);
        var (hand, turn, curl, open) = work.Pose(joints, hold, t, bayonet, cancelBlend);
        float fetch = Smooth(5.99f, 6.4f, t);
        float place = Smooth(6.37f, GunReload.Capped, t);
        Vector3 copper = Vector3.Lerp(pocket, PinTop, fetch);
        copper += Vector3.Transform(new Vector3(-.078f, .105f, .018f), inverse) * MathF.Sin(fetch * MathF.PI);
        copper += Vector3.UnitY * (.032f * (1 - place));
        if (!capped && cancelBlend < 1) copper = Vector3.Lerp(pocket, copper, cancelBlend);
        joints[2] = capped ? CapAtRest(true) : cancelBlend < .08f || t < 5.91f
            ? JointOverride.LocalScale(cap, 0)
            : JointOverride.Place(cap, PoseSpace.Model, copper, Quaternion.Identity);

        float stow = Smooth(5.53f, 5.94f, t);
        float release = Release(t) * cancelBlend;
        float pinch = (Smooth(5.68f, 6.02f, t) - Smooth(6.59f, 6.96f, t)) * cancelBlend;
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
            turn = Quaternion.Slerp(inverse * MuzzleWork.Fetch, turn, Smooth(.32f, 1, release));
            turn = Quaternion.Slerp(Quaternion.Identity, turn, Smooth(0, .62f, release));
        }
        else if (cancelBlend < 1 || t < .82f) turn = Quaternion.Slerp(Quaternion.Identity, turn, release);
        hand = Vector3.Lerp(SupportGlove.Grip, hand, release);
        hand += Vector3.Transform(new Vector3(-.113f, -.034f, .052f), inverse) * MathF.Sin(release * MathF.PI);
        open = (open + Smooth(GunReload.Capped, 6.73f, t) - Smooth(7.04f, Ready, t)) * cancelBlend;
        Span<JointOverride> fingers = joints[Parts..];
        glove.Place(fingers, hand, turn, hold, release);
        for (int i = 0; i < 4; i++)
        {
            float bend = i == 3 ? curl - 2.31f * pinch : curl;
            glove.Finger(fingers, i, open * (.7f + .09f * i), release * (1 - open) * bend);
        }
        glove.ReloadThumb(fingers, open, release, pinch);
    }
}
