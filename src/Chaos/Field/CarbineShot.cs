using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>One pull of the Redgate carbine. The lock and both gloves travel
/// with the stock. The flash, sparks and powder leave it at the strike.</summary>
internal sealed class CarbineShot
{
    internal const float Strike = .095f;
    internal const float Duration = CarbineReload.Ready;
    internal const int JointCount = 4 + CarbineReload.Parts + SupportGlove.Count;
    internal static readonly Vector3 PinTop = new(-.0233f, .0197f, -.05f);
    internal static readonly Vector3 Muzzle = new(0, 0, -.5642f);
    private readonly CarbineReload reload;
    private readonly uint hammer, pin, trigger, index;
    private bool withBayonet;

    internal CarbineShot(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        reload = new(rig);
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        hammer = Joint("Hammer");
        pin = Joint("Firing pin");
        trigger = Joint("Trigger");
        index = Joint("Shooting index");
    }

    internal float Time { get; private set; }
    internal bool Active { get; private set; }

    internal void Begin(bool bayonet = false)
    {
        if (Active) return;
        withBayonet = bayonet;
        Active = true;
        Time = 0;
    }

    internal void Step(float delta)
    {
        if (!Active) return;
        float previous = Time;
        Time += delta;
        if (previous < Strike && Time >= Strike) Discharge = true;
        if (Time >= Duration) Active = false;
    }

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold)
    {
        float t = Time;
        float pull = Smooth(0, .065f, t) * (1 - Smooth(.22f, .38f, t));
        float fall = Smooth(.027f, Strike, t) * (1 - Smooth(.36f, .65f, t));
        float press = Smooth(.081f, Strike, t) * (1 - Smooth(.145f, .21f, t));
        // Leave the hammer partway back until the new cap is in place.
        float halfCock = Smooth(.36f, .59f, t) - Smooth(6.63f, 6.92f, t);
        float catchBack = Smooth(6.81f, 6.94f, t) - Smooth(6.94f, 7.02f, t);
        joints[0] = JointOverride.AddLocalRotation(trigger, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.29f * pull));
        joints[1] = JointOverride.AddLocalRotation(index, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .19f * pull));
        joints[2] = JointOverride.AddLocalRotation(hammer, Quaternion.CreateFromAxisAngle(Vector3.UnitX,
            -.246f * fall - .129f * press - .076f * halfCock + .046f * catchBack));
        joints[3] = JointOverride.Place(pin, PoseSpace.Model, PinTop - Vector3.UnitY * (.005f * press), Quaternion.Identity);
        reload.Pose(joints[4..], glove, hold, t, withBayonet);
    }

    internal Transform Recoil(Transform hold, float aim)
    {
        // A short shove into the shoulder leads the climb. The fore-end
        // dips below the original line once before the sights settle.
        float t = Time - Strike;
        float kick = Smooth(0, .056f, t) * (1 - Smooth(.056f, .255f, t));
        float climb = Smooth(.008f, .112f, t) * (1 - Smooth(.112f, .36f, t));
        float dip = Smooth(.24f, .405f, t) * (1 - Smooth(.405f, .69f, t));
        float brace = 1 - .38f * aim;
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(-.022f * climb * brace,
            (.151f * climb - .034f * dip) * brace, (.047f * kick - .026f * dip) * brace);
        Vector3 heel = new(0, -.042f, .165f);
        Vector3 shift = heel - Vector3.Transform(heel, turn) + Vector3.UnitZ * (.057f * kick * brace);
        return new(hold.Translation + Vector3.Transform(shift, hold.Rotation), hold.Rotation * turn, Vector3.One);
    }

    internal Transform Hold(Transform carry, float aim) => CarbineReload.Hold(Recoil(carry, aim), Time, withBayonet);

    internal bool Discharge { get; private set; }

    internal void Presented() => Discharge = false;

    internal void Reset()
    {
        Active = Discharge = false;
        Time = 0;
    }
}
