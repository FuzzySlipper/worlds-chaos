using System.Numerics;
using Rusty.Engine;
using Chaos.World;
using Chaos.Player;
using RustyWorlds.Actors;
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
    internal const int Motes = 10;
    private readonly OpenGlove left = new(rig, "Left", -1);
    private readonly OpenGlove right = new(rig, "Right", 1);
    private readonly uint[] sparks = Enumerable.Range(0, Motes)
        .Select(i => AnimationJoints.IndexOf(rig.Span, $"Spark {i}")).ToArray();
    private readonly JointOverride[] joints = new JointOverride[2 * OpenGlove.Count + Motes];
    private float channel;
    private float moteTime;
    private float leftLift = 1, rightLift = 1;
    private bool following;
    private int tint;
    private float returning;
    private HandGesture fromLeft, fromRight;
    internal CastHands Hands { get; private set; } = CastHands.Both;
    internal CastMotion Motion { get; private set; }
    internal bool Active { get; private set; }
    internal float Time { get; private set; }
    internal float Release => Motion == CastMotion.Quick ? .20f : 1.10f;
    internal float Duration => Motion == CastMotion.Quick ? .52f : 1.56f;
    internal Vector4 Light { get; private set; }
    internal float Stream => Smooth(0, 1, channel);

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
        channel = Time = returning = moteTime = 0;
        following = false;
        tint = 0;
        Light = default;
    }

    // A country cast samples the existing study's key poses. Only the idle
    // return and hand visibility blends have their own presentation time.
    internal void Follow(PlayerCasting casting, HandState doing, float seconds)
    {
        Attack? attack = doing.Ready ?? doing.Attack;
        Hands = attack?.Cast is null ? casting.Hands : attack.Hands switch
        {
            RustyWorlds.Actors.Hands.Left => CastHands.Left,
            RustyWorlds.Actors.Hands.Right => CastHands.Right,
            _ => CastHands.Both
        };
        float leftGoal = Hands == CastHands.Right ? 0 : 1;
        float rightGoal = Hands == CastHands.Left ? 0 : 1;
        float lift = seconds / .16f;
        leftLift = following ? leftLift + Math.Clamp(leftGoal - leftLift, -lift, lift) : leftGoal;
        rightLift = following ? rightLift + Math.Clamp(rightGoal - rightLift, -lift, lift) : rightGoal;
        following = true;
        if (!casting.Selected) (leftLift, rightLift) = (leftGoal, rightGoal);
        if (attack?.Cast is null)
        {
            if (Active)
            {
                fromLeft = MotionAt(-1);
                fromRight = MotionAt(1);
                returning = 1;
            }
            Active = false;
            channel = 0;
            returning = MathF.Max(0, returning - seconds / Exit);
            return;
        }
        returning = 0;
        Active = true;
        tint = attack.Name switch { ChaosSpells.Bolt => 1, ChaosSpells.Beam => 2, ChaosSpells.Shield => 3, _ => 0 };
        Motion = attack.Name switch
        {
            ChaosSpells.Bolt => CastMotion.Quick,
            ChaosSpells.Fireball => CastMotion.Long,
            _ => CastMotion.Channel
        };
        float progress = Math.Clamp(doing.Into / attack.WindUp, 0, 1);
        if (Motion == CastMotion.Channel)
        {
            channel = doing.Is switch
            {
                DoingIs.Keeping => 1,
                DoingIs.Recovery => MathF.Max(0, 1 - doing.Lasted / Math.Min(Exit, attack.Recovery)),
                _ => progress
            };
            Time = moteTime = doing.Into % Period;
            return;
        }

        float gathered = Motion == CastMotion.Quick ? .13f : .97f;
        Time = doing.Ready is not null ? gathered
            : doing.Is == DoingIs.Recovery ? Release + (Duration - Release) * Math.Clamp(doing.Lasted / attack.Recovery, 0, 1)
            : doing.IsRelease ? gathered + (Release - gathered) * progress
            : casting.Readying ? gathered * progress
            : Release * progress;
        moteTime = doing.Ready is not null ? Time + doing.ReadyFor : Time;
    }

    private HandGesture Presented(int side, float lift)
    {
        HandGesture pose = MotionAt(side);
        if (returning > 0) pose = pose.To(side < 0 ? fromLeft : fromRight, Smooth(0, 1, returning));
        return pose with { Wrist = pose.Wrist - Vector3.UnitY * (.44f * Smooth(1, 0, lift)) };
    }

    private HandGesture MotionAt(int side)
    {
        bool pair = Hands == CastHands.Both;
        // The left hand leads in a pair. A solo cast has the same
        // silhouette on either side of the screen.
        float bias = pair ? side : 0;
        HandGesture rest = new(new(.192f + .009f * bias, -.17f - .014f * bias, -.36f + .022f * bias),
            .57f - .24f * bias, .03f, .44f, new(.18f, .29f, .44f, .56f));
        if (!Active) return rest;
        float t = Time;
        if (Motion == CastMotion.Channel)
        {
            float phase = MathF.Tau * t / Period + (pair ? side * .56f : 0);
            float wave = MathF.Sin(phase), roll = MathF.Cos(phase);
            HandGesture stream = new(new((pair ? .185f : .162f) + .021f * roll, -.088f + .018f * wave, -.474f - .024f * wave),
                1.91f + .30f * roll, -.18f + .075f * wave, 1.14f + .21f * wave,
                new(.06f, .19f + .1f * roll, .35f + .14f * wave, .22f + .12f * roll));
            return rest.To(stream, Smooth(0, 1, channel));
        }

        bool quick = Motion == CastMotion.Quick;
        // The long cast scoops up the light, brings the fingertips together
        // and opens the palms. The short cast leads with two fingers.
        HandGesture gather = quick
            ? new(new(.194f, -.102f + .012f * bias, -.318f), .22f, .24f, .12f, new(.46f,.57f,.76f,.84f))
            : new(new(.227f, -.096f - .022f * bias, -.377f + .018f * bias), -.73f, -.10f, .88f, new(.25f,.35f,.42f,.50f));
        HandGesture pose = rest.To(gather, Smooth(0, quick ? .13f : .46f, t));
        if (!quick)
        {
            float offset = bias * .024f;
            HandGesture close = new(new(pair ? .133f : .149f, -.105f + offset, -.342f), -.23f, .19f,
                .28f, new(.36f,.52f,.65f,.71f));
            pose = pose.To(close, Smooth(.37f + offset, .97f, t));
        }
        HandGesture send = quick
            ? new(new(pair ? .157f : .132f, -.082f, -.534f), 1.6f, .026f, .71f, new(.02f,.05f,.73f,.82f))
            : new(new(pair ? .204f : .17f, -.074f, -.51f), 1.89f, -.27f, 1.26f, new(.02f, .03f, .09f, .04f));
        float dt = t - Release;
        pose = pose.To(send, Smooth(quick ? -.07f : -.12f, 0, dt));
        HandGesture follow = send with { Wrist = send.Wrist + new Vector3(.035f,-.036f,.036f), Flex = .12f };
        pose = pose.To(follow, Smooth(0, .12f, dt));
        return pose.To(rest, Smooth(Release + .047f, Duration, t));
    }

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float fromStock = 1)
    {
        float l = following ? leftLift : Hands == CastHands.Right ? 0 : 1;
        float r = following ? rightLift : Hands == CastHands.Left ? 0 : 1;
        HandGesture gesture = Presented(-1, l);
        if (fromStock < 1)
        {
            Vector3 wrist = SupportGlove.Passing;
            HandGesture passing = new(wrist with { X = -wrist.X }, -.46f, -.08f, .18f, new(.39f,.50f,.61f,.66f));
            gesture = passing.To(gesture, Smooth(SupportGlove.HandOff, 1, fromStock));
        }
        int n = left.Place(joints, hold, gesture, l > 0 && fromStock >= SupportGlove.HandOff);
        n += right.Place(joints.AsSpan(n), hold, Presented(1, r), r > 0);
        Illuminate(joints.AsSpan(n), hold);
        return joints.AsMemory(0, n + Motes);
    }

    private void Illuminate(Span<JointOverride> pose, Transform hold)
    {
        int side = Hands == CastHands.Both ? 0 : Hands == CastHands.Left ? -1 : 1;
        bool loop = Motion == CastMotion.Channel;
        float phase = MathF.Tau * (following ? moteTime : Time) / Period;
        float dt = Time - Release;
        float charge = !Active ? 0 : loop ? Smooth(0,1,channel) :
            Smooth(0, Release, Time) * (1 - Smooth(.018f, .21f, dt));
        float send = loop ? 0 : Smooth(-.118f, .10f, dt);
        Vector3 at = following && loop ? new(side * .109f, -.066f + .013f * MathF.Sin(phase), -.59f)
            : loop ? new(side * .017f, .027f + .014f * MathF.Sin(phase), -.64f)
            : Vector3.Lerp(new(side * .067f, .029f, -.443f), new(0, 0, -.91f), send);
        // Negative W selects spell light. Each palette occupies a two-unit band.
        Light = new(hold.Translation + Vector3.Transform(at, hold.Rotation), charge > 0 ? -(tint * 2 + charge) : 0);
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
