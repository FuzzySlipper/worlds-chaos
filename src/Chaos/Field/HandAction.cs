using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

internal enum HandMotion { Use, Throw }

/// <summary>One free hand. The prop socket follows the palm until release.
/// The study supplies the object and demonstrates the handoff to the world.</summary>
internal sealed class HandAction
{
    internal const float Ready = .50f;
    internal const float Release = 19f / 30;
    internal const float Contact = .30f;
    private readonly OpenGlove left, right;
    private readonly JointOverride[] joints = new JointOverride[OpenGlove.Count + 1 + SpellCast.Motes];
    private bool waiting, returning;

    internal HandAction(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        left = new(rig, "Left", -1);
        right = new(rig, "Right", 1);
        for (int i = 0; i < SpellCast.Motes; i++)
            joints[OpenGlove.Count + 1 + i] = JointOverride.LocalScale(AnimationJoints.IndexOf(rig.Span, $"Spark {i}"), 0);
    }

    internal bool Left { get; private set; }
    internal HandMotion Motion { get; private set; }
    internal bool Active { get; private set; }
    internal float Time { get; private set; }
    internal float Duration => Motion == HandMotion.Use ? .84f : 1.17f;
    internal bool Carrying => Active && Motion == HandMotion.Throw && Time < Release;
    internal bool ShowProp => Carrying && Time >= .085f;
    internal bool Releasing { get; private set; }

    internal void Swap()
    {
        if (!Active) Left = !Left;
    }

    internal void Begin(HandMotion motion, bool hold = false)
    {
        if (Active) return;
        Motion = motion;
        returning = false;
        waiting = hold && motion == HandMotion.Throw;
        Time = 0;
        Active = true;
        Releasing = false;
    }

    internal void Lower()
    {
        if (Carrying && Time <= Ready) returning = true;
    }

    internal void Step(float delta, bool held)
    {
        if (!Active) return;
        if (returning)
        {
            Time = Math.Max(0, Time - 2 * delta);
            Active = Time > 0;
            return;
        }
        waiting &= held;
        float before = Time;
        Time = Math.Min(Time + delta, waiting ? Ready : Duration);
        if (Motion == HandMotion.Throw && before < Release && Time >= Release) Releasing = true;
        Active = Time < Duration;
    }

    internal void Presented() => Releasing = false;

    internal void Reset()
    {
        Left = Active = Releasing = waiting = returning = false;
        Time = 0;
    }

    private static readonly HandGesture Low = new(new(.159f, -.419f, -.355f), .83f, 0, .29f, new(.17f, .27f, .35f, .46f));
    private static readonly HandGesture CarryProp = new(new(.172f, -.148f, -.382f), -.66f, -.16f, 0, Vector4.Zero, 1);

    // Settle out of inspection before reaching the target. The throw
    // takes its grip below the frame, even when starting from inspection.
    internal Transform Hold(Transform ready)
    {
        if (!Active) return ready;
        float weight = Smooth(0, .084f, Time) * (1 - Smooth(Duration - .12f, Duration, Time));
        return new(Vector3.Lerp(ready.Translation, Vector3.Zero, weight),
            Quaternion.Slerp(ready.Rotation, Quaternion.Identity, weight), Vector3.One);
    }

    private static HandGesture Reach(float t)
    {
        // Raise from low centre, open on approach, take hold and turn in.
        // The knuckles stay out of the way of the point of interaction.
        HandGesture lift = new(new(.148f, -.139f, -.401f), 1.24f, .09f, .51f, new(.12f, .28f, .35f, .48f));
        HandGesture extend = new(new(.082f, -.042f, -.527f), .79f, -.16f, .8f, new(.03f, .13f, .21f, .26f));
        HandGesture close = new(new(.073f, -.011f, -.542f), .52f, -.04f, 0, Vector4.Zero, 1);
        HandGesture twist = close with { Wrist = new(.052f, .016f, -.503f), Turn = 1.13f, Flex = .10f };
        HandGesture open = new(new(.084f, -.041f, -.448f), 1.31f, .01f, .61f, new(.15f, .28f, .34f, .46f));
        HandGesture hand = Low.To(lift, Smooth(0, .175f, t));
        hand = hand.To(extend, Smooth(.11f, .232f, t));
        hand = hand.To(close, Smooth(.221f, Contact, t));
        hand = hand.To(twist, Smooth(.316f, .46f, t));
        hand = hand.To(open, Smooth(.479f, .63f, t));
        return hand.To(Low, Smooth(.581f, .84f, t));
    }

    private static HandGesture Throw(float t)
    {
        // Keep the ball seated while the elbow comes up. Roll over it
        // just before the snap, then follow across the sight line.
        HandGesture show = new(new(.164f, -.121f, -.372f), -.73f, -.19f, 0, Vector4.Zero, 1);
        HandGesture cock = show with { Wrist = new(.212f, -.003f, -.337f), Turn = -.31f, Flex = -.23f };
        HandGesture wind = cock with { Wrist = new(.227f, .044f, -.285f), Turn = -.17f };
        HandGesture pitch = new(new(.146f, .01f, -.523f), .13f, -.205f, .81f, new(.10f, .12f, .24f, .34f));
        HandGesture follow = new(new(.082f, -.162f, -.536f), 1.59f, .33f, .92f, new(.08f,.14f,.27f,.42f));
        HandGesture drop = new(new(-.022f, -.193f, -.404f), 1.88f, .19f, .42f, new(.27f,.32f,.42f,.5f));
        HandGesture hand = (Low with { Turn = -.37f, Cup = 1 }).To(show, Smooth(.02f, .24f, t));
        hand = hand.To(cock, Smooth(.256f, Ready, t));
        hand = hand.To(wind, Smooth(Ready, .565f, t));
        float u = Math.Clamp((t - .55f) / (Release - .55f), 0, 1);
        hand = hand.To(pitch, u * u * (2 - u));
        hand = hand.To(follow, Smooth(Release, .732f, t));
        hand = hand.To(drop, Smooth(.687f, .887f, t));
        hand = hand.To(Low, Smooth(.829f, 1.17f, t));
        hand = hand with { Cup = 1 - Smooth(Release - .036f, Release + .022f, t) };
        return Low.To(hand, Smooth(0, .084f, t));
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, bool carryingIdle = false)
    {
        HandGesture hand = !Active ? (carryingIdle ? CarryProp : Low) : Motion == HandMotion.Use ? Reach(Time) : Throw(Time);
        int n = left.Place(joints, hold, hand, Left);
        right.Place(joints.AsSpan(n), hold, hand, !Left);
        return joints;
    }

    internal Transform Prop(Transform hold, bool carryingIdle = false)
    {
        // The first frame after release can already be part way into the
        // follow-through. Always sample the launch from the release pose.
        HandGesture gesture = !Active && carryingIdle
            ? CarryProp
            : Motion == HandMotion.Use ? Reach(Time) : Throw(Math.Min(Time, Release));
        Transform hand = (Left ? left : right).Palm(hold, gesture);
        Vector3 offset = new(Left ? .0475f : -.0475f, .0017f, -.0845f);
        Vector3 centre = hand.Translation + Vector3.Transform(offset, hand.Rotation);
        return new(hold.Translation + Vector3.Transform(centre, hold.Rotation), hold.Rotation * hand.Rotation, Vector3.One);
    }
}
