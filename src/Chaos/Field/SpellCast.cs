using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

internal enum CastHands { Both, Left, Right }
internal enum CastMotion { Quick, Long, Channel }

/// <summary>One motion in hand space, reflected at the wrist. The light is
/// a visual cue. Combat can supply the spell independently of this rig.</summary>
internal sealed class SpellCast(ReadOnlyMemory<AnimationJointInfo> rig)
{
    internal const float Enter = .15f;
    internal const float Exit = .17f;
    internal const float Period = 1.20f;
    private const int Motes = 10;
    private readonly Hand left = new(rig, "Left", -1);
    private readonly Hand right = new(rig, "Right", 1);
    private readonly uint[] sparks = Enumerable.Range(0, Motes)
        .Select(i => AnimationJoints.IndexOf(rig.Span, $"Spark {i}")).ToArray();
    private readonly JointOverride[] joints = new JointOverride[2 * Hand.Count + Motes];
    private float channel;
    internal CastHands Hands { get; private set; } = CastHands.Both;
    internal CastMotion Motion { get; private set; }
    internal bool Active { get; private set; }
    internal float Time { get; private set; }
    internal float Release => Motion == CastMotion.Quick ? .20f : 1.10f;
    internal float Duration => Motion == CastMotion.Quick ? .52f : 1.56f;
    internal Vector4 Light { get; private set; }

    internal void Select(CastHands hands)
    {
        if (!Active) Hands = hands;
    }

    internal void Begin(CastMotion motion)
    {
        if (Active) return;
        Active = true;
        Motion = motion;
        channel = Time = 0;
    }

    internal void Step(float seconds, bool held)
    {
        if (!Active) return;
        if (Motion == CastMotion.Channel)
        {
            // Let go on any beat, including during the lift. Keep the phase
            // running as the weight comes off so there is no last-frame hitch.
            channel = Math.Clamp(channel + (held ? seconds / Enter : -seconds / Exit), 0, 1);
            Time = (Time + seconds) % Period;
            Active = held || channel > 0;
        }
        else
        {
            Time = Math.Min(Time + seconds, Duration);
            Active = Time < Duration;
        }
    }

    internal void Reset()
    {
        Active = false;
        channel = Time = 0;
        Light = default;
    }

    // Finger curl is ordered index to little finger. Spread fans the digits
    // across the palm. Turn is the whole forearm roll, before wrist flexion.
    private readonly record struct Gesture(Vector3 Wrist, float Turn, float Flex, float Spread, Vector4 Curl)
    {
        internal Gesture To(Gesture target, float t) => new(
            Vector3.Lerp(Wrist, target.Wrist, t), float.Lerp(Turn, target.Turn, t),
            float.Lerp(Flex, target.Flex, t), float.Lerp(Spread, target.Spread, t),
            Vector4.Lerp(Curl, target.Curl, t));
    }

    private Gesture MotionAt(int side)
    {
        bool pair = Hands == CastHands.Both;
        // The left hand leads in a pair. A solo cast has the same
        // silhouette on either side of the screen.
        float bias = pair ? side : 0;
        Gesture rest = new(new(.192f + .009f * bias, -.17f - .014f * bias, -.36f + .022f * bias),
            .57f - .24f * bias, .03f, .44f, new(.18f, .29f, .44f, .56f));
        if (!Active) return rest;
        float t = Time;
        if (Motion == CastMotion.Channel)
        {
            float phase = MathF.Tau * t / Period + (pair ? side * .56f : 0);
            float wave = MathF.Sin(phase), roll = MathF.Cos(phase);
            Gesture stream = new(new((pair ? .185f : .162f) + .021f * roll, -.088f + .018f * wave, -.474f - .024f * wave),
                1.91f + .30f * roll, -.18f + .075f * wave, 1.14f + .21f * wave,
                new(.06f, .19f + .1f * roll, .35f + .14f * wave, .22f + .12f * roll));
            return rest.To(stream, Smooth(0, 1, channel));
        }

        bool quick = Motion == CastMotion.Quick;
        // The long cast scoops up the light, brings the fingertips together
        // and opens the palms. The short cast leads with two fingers.
        Gesture gather = quick
            ? new(new(.194f, -.102f + .012f * bias, -.318f), .22f, .24f, .12f, new(.46f,.57f,.76f,.84f))
            : new(new(.227f, -.096f - .022f * bias, -.377f + .018f * bias), -.73f, -.10f, .88f, new(.25f,.35f,.42f,.50f));
        Gesture pose = rest.To(gather, Smooth(0, quick ? .13f : .46f, t));
        if (!quick)
        {
            float offset = bias * .024f;
            Gesture close = new(new(pair ? .133f : .149f, -.105f + offset, -.342f), -.23f, .19f,
                .28f, new(.36f,.52f,.65f,.71f));
            pose = pose.To(close, Smooth(.37f + offset, .97f, t));
        }
        Gesture send = quick
            ? new(new(pair ? .157f : .132f, -.082f, -.534f), 1.6f, .026f, .71f, new(.02f,.05f,.73f,.82f))
            : new(new(pair ? .204f : .17f, -.074f, -.51f), 1.89f, -.27f, 1.26f, new(.02f, .03f, .09f, .04f));
        float dt = t - Release;
        pose = pose.To(send, Smooth(quick ? -.07f : -.12f, 0, dt));
        Gesture follow = send with { Wrist = send.Wrist + new Vector3(.035f,-.036f,.036f), Flex = .12f };
        pose = pose.To(follow, Smooth(0, .12f, dt));
        return pose.To(rest, Smooth(Release + .047f, Duration, t));
    }

    private sealed class Hand
    {
        internal const int Count = 19;
        private readonly uint root, palm, thumb, tip;
        private readonly uint[] fingers = new uint[12];
        private readonly int side;
        private readonly Sleeve sleeve;
        private readonly Vector3 pole;

        internal Hand(ReadOnlyMemory<AnimationJointInfo> rig, string name, int side)
        {
            this.side = side;
            uint Joint(string part) => AnimationJoints.IndexOf(rig.Span, name + " " + part);
            root = Joint("arm");
            palm = Joint("palm");
            thumb = Joint("thumb");
            tip = Joint("thumb tip");
            for (int i = 0; i < 4; i++)
            {
                fingers[i * 3] = Joint($"finger {i}");
                fingers[i * 3 + 1] = Joint($"middle {i}");
                fingers[i * 3 + 2] = Joint($"tip {i}");
            }
            pole = new(side * .51f, -1, .12f);
            sleeve = new(Joint("forearm"), Joint("upper sleeve"), Joint("elbow fold"), Vector3.UnitZ * .236f, pole);
        }

        internal int Place(Span<JointOverride> pose, Transform hold, Gesture gesture, bool visible)
        {
            pose[0] = JointOverride.LocalScale(root, visible ? 1 : 0);
            if (!visible) return 1;

            Vector3 wrist = gesture.Wrist with { X = side * gesture.Wrist.X };
            Vector3 shoulder = new(side * .253f, -.173f, -.045f);
            Vector3 back = Sleeve.ToElbow(shoulder - (hold.Translation + Vector3.Transform(wrist, hold.Rotation)), pole, .236f);
            Quaternion arm = Sleeve.Align(Vector3.UnitZ, Vector3.Transform(back, Quaternion.Conjugate(hold.Rotation)));
            Quaternion turn = arm * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * gesture.Turn)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * gesture.Flex);
            pose[1] = JointOverride.Place(palm, PoseSpace.Model, wrist, turn);
            sleeve.Place(pose[2..], hold, shoulder, wrist, turn, 1);
            for (int i = 0; i < 4; i++)
            {
                int j = 3 * i;
                float curl = side * gesture.Curl[i];
                float spread = gesture.Spread * (.144f - i * .108f);
                pose[5 + j] = JointOverride.AddLocalRotation(fingers[j], Quaternion.CreateFromYawPitchRoll(.83f * curl, spread, 0));
                pose[6 + j] = JointOverride.AddLocalRotation(fingers[j+1], Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.18f * curl));
                pose[7 + j] = JointOverride.AddLocalRotation(fingers[j+2], Quaternion.CreateFromAxisAngle(Vector3.UnitY, .66f * curl));
            }
            float pinch = gesture.Curl.X;
            pose[17] = JointOverride.AddLocalRotation(thumb, Quaternion.CreateFromYawPitchRoll(
                side * (.36f * pinch - .16f * gesture.Spread), -.79f * pinch, side * .22f * gesture.Spread));
            pose[18] = JointOverride.AddLocalRotation(tip, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.64f * pinch));
            return Count;
        }
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold)
    {
        int n = left.Place(joints, hold, MotionAt(-1), Hands != CastHands.Right);
        n += right.Place(joints.AsSpan(n), hold, MotionAt(1), Hands != CastHands.Left);
        Illuminate(joints.AsSpan(n), hold);
        return joints.AsMemory(0, n + Motes);
    }

    private void Illuminate(Span<JointOverride> pose, Transform hold)
    {
        int side = Hands == CastHands.Both ? 0 : Hands == CastHands.Left ? -1 : 1;
        bool loop = Motion == CastMotion.Channel;
        float phase = MathF.Tau * Time / Period;
        float dt = Time - Release;
        float charge = !Active ? 0 : loop ? Smooth(0,1,channel) :
            Smooth(0, Release, Time) * (1 - Smooth(.018f, .21f, dt));
        float send = loop ? 0 : Smooth(-.118f, .10f, dt);
        Vector3 at = loop ? new(side * .017f, .027f + .014f * MathF.Sin(phase), -.64f) :
            Vector3.Lerp(new(side * .067f, .029f, -.443f), new(0, 0, -.91f), send);
        Light = new(hold.Translation + Vector3.Transform(at, hold.Rotation), -charge);
        for (int i = 0; i < Motes; i++)
        {
            if (charge <= 0)
            {
                pose[i] = JointOverride.LocalScale(sparks[i], 0);
                continue;
            }
            float angle = phase + i * MathF.Tau / (Motes-1);
            float pulse = .5f + .5f * MathF.Sin(phase*2 + i*2.4f);
            float radius = (.047f + .027f * pulse) * (loop ? 1 : 1.73f - .94f * charge + send);
            Vector3 offset = new(MathF.Cos(angle), .75f * MathF.Sin(angle), .5f * MathF.Cos(angle*2));
            float size = i == 0 ? .72f + .205f * pulse + .84f * send : .55f + .92f * pulse;
            Quaternion spin = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .19f * MathF.Sin(phase));
            pose[i] = new(sparks[i], PoseSpace.Model, false, true, spin, true,
                i == 0 ? at : at + radius * offset, true, size * charge, 1);
        }
    }
}
