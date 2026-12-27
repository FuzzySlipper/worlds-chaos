using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Shared by the trigger and the top-break reload. Firing spends a
/// round, but only the extractor can leave a chamber without its brass.</summary>
internal sealed class RevolverCylinder
{
    internal const int Capacity = 6;
    internal const float Pitch = MathF.Tau / Capacity;
    private int position;
    internal float Angle => position * Pitch;
    internal int Rounds { get; private set; } = Capacity;
    internal bool HasCases { get; private set; } = true;

    internal bool Strike()
    {
        position = (position + 1) % Capacity;
        if (Rounds == 0) return false;
        Rounds--;
        return true;
    }

    internal void Eject()
    {
        HasCases = false;
        Rounds = 0;
    }

    internal void Seat()
    {
        // The open cylinder also turns one notch as the loader approaches.
        position = (position + 1) % Capacity;
        HasCases = true;
        Rounds = Capacity;
    }

    internal void Sync(int rounds, bool hasCases)
    {
        Rounds = Math.Clamp(rounds, 0, Capacity);
        HasCases = hasCases || Rounds > 0;
    }
}

/// <summary>One double-action pull. The cylinder locks before the spur
/// falls. The next pull starts from the chamber left by this one.</summary>
internal sealed class RevolverShot(ReadOnlyMemory<AnimationJointInfo> rig, RevolverCylinder drum)
{
    internal const float Strike = 4f / 30;
    internal const float Duration = .49f;
    internal static readonly Vector3 Muzzle = new(0, .0939f, -.26545f);
    internal static readonly Vector3 Gap = new(0, .0939f, -.0896f);
    private readonly uint cylinder = AnimationJoints.IndexOf(rig.Span, "Cylinder");
    private readonly uint contents = AnimationJoints.IndexOf(rig.Span, "Chamber contents");
    private readonly uint hammer = AnimationJoints.IndexOf(rig.Span, "Hammer");
    private readonly uint trigger = AnimationJoints.IndexOf(rig.Span, "Trigger");
    private readonly uint index = AnimationJoints.IndexOf(rig.Span, "Dispatch index");
    private readonly uint knuckle = AnimationJoints.IndexOf(rig.Span, "Dispatch knuckle");
    private readonly JointOverride[] joints = new JointOverride[6];
    private float startAngle;
    private bool kicked;

    internal float Time { get; private set; }
    internal bool Active { get; private set; }
    internal bool Discharge { get; private set; }
    internal PistolWhip Whip { get; } = new(rig, flintlock: false);

    internal void Begin()
    {
        if (Active) return;
        startAngle = drum.Angle;
        Time = 0;
        kicked = false;
        Active = true;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        float previous = Time;
        Time += seconds;
        if (previous < Strike && Time >= Strike)
        {
            kicked = drum.Strike();
            Discharge = kicked;
        }
        if (Time >= (kicked ? Duration : .36f)) Active = false;
    }

    internal void Presented() => Discharge = false;

    internal void Reset()
    {
        Whip.Reset();
        Active = Discharge = kicked = false;
        Time = 0;
    }

    internal ReadOnlyMemory<JointOverride> WhipPose(Transform hold)
    {
        // Keep the current chamber and the brass state even after a dry pull
        // or an interrupted reload. The index stays alongside the frame.
        joints[0] = JointOverride.AddLocalRotation(cylinder, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, drum.Angle));
        joints[1] = JointOverride.LocalScale(contents, drum.HasCases ? 1 : 0);
        Whip.Pose(joints.AsSpan(2), hold);
        return joints.AsMemory(0, 5);
    }

    internal ReadOnlyMemory<JointOverride> Pose()
    {
        float t = Time;
        float finger = Smooth(0, .058f, t) * (1 - Smooth(.24f, .36f, t));
        float pull = Smooth(.034f, .116f, t) * (1 - Smooth(.208f, .304f, t));
        float wind = Smooth(.018f, .104f, t) - Smooth(.106f, Strike, t);
        float fall = Smooth(.117f, Strike, t) - Smooth(.15f, .216f, t);
        float angle = startAngle + RevolverCylinder.Pitch * Smooth(.017f, .101f, t);
        joints[0] = JointOverride.AddLocalRotation(cylinder, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle));
        joints[1] = JointOverride.LocalScale(contents, drum.HasCases ? 1 : 0);
        joints[2] = JointOverride.AddLocalRotation(hammer, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .51f * wind - .073f * fall));
        joints[3] = JointOverride.AddLocalRotation(trigger, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.31f * pull));
        joints[4] = JointOverride.AddLocalRotation(index, Quaternion.CreateFromYawPitchRoll(.038f * pull, -.314f * finger, 0));
        joints[5] = JointOverride.AddLocalRotation(knuckle, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.17f * finger + .32f * pull));
        return joints;
    }

    internal Transform Hold(Transform carry, float aim)
    {
        if (!kicked) return carry;
        float t = Time - Strike;
        float kick = Smooth(0, .039f, t) - Smooth(.039f, .172f, t);
        float rise = Smooth(.003f, .080f, t) - Smooth(.080f, .245f, t);
        float settle = Smooth(.16f, .254f, t) - Smooth(.254f, .35f, t);
        float brace = 1 - .36f * aim;
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(-.034f * rise * brace,
            (.255f * rise - .033f * settle) * brace, (.076f * kick - .029f * settle) * brace);
        // Rotate around the heel of the shooting hand, keeping the cuff
        // close to its original position as the barrel kicks up.
        Vector3 wrist = new(.0214f, -.0184f, .04744f);
        Vector3 shift = wrist - Vector3.Transform(wrist, turn) + Vector3.UnitZ * (.046f * kick * brace);
        return new(carry.Translation + Vector3.Transform(shift, carry.Rotation), carry.Rotation * turn, Vector3.One);
    }
}
