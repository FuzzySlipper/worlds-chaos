using Chaos.Range;
using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Firing and muzzle-loading for the Redgate carbine. Firing runs only
/// the strike, recoil and half-cock spent state; reloading is triggered separately.</summary>
internal sealed class CarbineShot
{
    internal const float Strike = .095f;
    internal const float Duration = GripTiming.Carbine;
    internal const float ReloadDuration = CarbineReload.Duration;
    internal const int JointCount = 4 + CarbineReload.Parts + SupportGlove.Count;
    internal const int SpentJointCount = 2;
    internal static readonly Vector3 PinTop = new(-.0233f, .0197f, -.05f);
    internal static readonly Vector3 Muzzle = new(0, 0, -.5642f);
    private readonly CarbineReload reload;
    private readonly uint hammer, pin, trigger, index;
    private bool withBayonet;
    private readonly MuzzleReload loading = new();
    private float shotTime;
    internal bool Capped { get; private set; }

    internal CarbineShot(ReadOnlyMemory<AnimationJointInfo> rig)
    {
        reload = new(rig);
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        hammer = Joint("Hammer");
        pin = Joint("Firing pin");
        trigger = Joint("Trigger");
        index = HeldJoints.Hand(rig.Span, "Shooting index");
    }

    internal float Time => Reloading ? loading.Time : shotTime;
    internal bool Firing { get; private set; }
    internal bool Reloading => loading.Active;
    internal bool CancellingReload => loading.Cancelling;
    internal (float Time, float Share) ReloadView => (loading.CurveTime - CarbineReload.Start, loading.Blend);
    internal bool Active => Firing || Reloading;
    internal bool Spent { get; private set; }
    private float CancelBlend => loading.Blend;
    private float ReloadCurveTime => loading.CurveTime;
    internal float SupportRelease => Reloading ? CarbineReload.Release(ReloadCurveTime) * CancelBlend : 0f;

    internal void Begin(bool bayonet = false)
    {
        if (Active) return;
        withBayonet = bayonet;
        Firing = true;
        Capped = false;
        Spent = false;
        shotTime = 0;
    }

    internal void BeginReload(bool bayonet = false, float? duration = null)
    {
        if (Active) return;
        withBayonet = bayonet;
        loading.BeginPreview(WeaponIds.Carbine, duration ?? ReloadDuration);
        shotTime = 0;
        Spent = true;
    }

    internal void FollowReload(GunReload work, bool bayonet, float grip)
    {
        withBayonet = bayonet;
        Firing = false;
        shotTime = 0;
        Spent = true;
        loading.Follow(work, grip);
    }

    internal void CancelReload() => loading.Cancel();
    internal void AbortReload() => loading.Reset();

    internal void SetSpent(bool spent, bool primed = false)
    {
        if (!Active) Spent = spent;
        if (!Firing) Capped = primed;
    }

    internal void Step(float delta)
    {
        if (!Active) return;
        if (Firing)
        {
            float previous = Time;
            shotTime += delta;
            if (previous < Strike && Time >= Strike)
            {
                Discharge = true;
                Spent = true;
            }
            if (Time >= Duration)
            {
                Firing = false;
                Spent = true;
            }
            return;
        }
        bool withdrawing = CancellingReload;
        loading.Step(delta);
        if (!Reloading)
        {
            shotTime = 0;
            Spent = withdrawing;
        }
    }

    internal void PoseSpent(Span<JointOverride> joints)
    {
        joints[0] = JointOverride.AddLocalRotation(hammer, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.076f));
        joints[1] = reload.CapAtRest(Capped);
    }

    internal void Pose(Span<JointOverride> joints, SupportGlove glove, Transform hold)
    {
        if (Firing)
        {
            float t = Time;
            float pull = Smooth(0, .065f, t) * (1 - Smooth(.22f, .38f, t));
            float fall = Smooth(.027f, Strike, t) * (1 - Smooth(.36f, .65f, t));
            float press = Smooth(.081f, Strike, t) * (1 - Smooth(.145f, .21f, t));
            // Leave the hammer partway back until a reload seats the new cap.
            float halfCock = Smooth(.36f, .59f, t);
            joints[0] = JointOverride.AddLocalRotation(trigger, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.29f * pull));
            joints[1] = JointOverride.AddLocalRotation(index, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .19f * pull));
            joints[2] = JointOverride.AddLocalRotation(hammer, Quaternion.CreateFromAxisAngle(Vector3.UnitX,
                -.246f * fall - .129f * press - .076f * halfCock));
            joints[3] = JointOverride.Place(pin, PoseSpace.Model, PinTop - Vector3.UnitY * (.005f * press), Quaternion.Identity);
            reload.PoseRest(joints[4..], glove, hold, capVisible: t < .18f);
            return;
        }

        float rt = ReloadCurveTime;
        float blend = CancelBlend;
        float reloadHalfCock = 1 - Smooth(6.63f, 6.92f, rt) * blend;
        float catchBack = (Smooth(6.81f, 6.94f, rt) - Smooth(6.94f, 7.02f, rt)) * blend;
        joints[0] = JointOverride.AddLocalRotation(trigger, Quaternion.Identity);
        joints[1] = JointOverride.AddLocalRotation(index, Quaternion.Identity);
        joints[2] = JointOverride.AddLocalRotation(hammer, Quaternion.CreateFromAxisAngle(Vector3.UnitX,
            -.076f * reloadHalfCock + .046f * catchBack));
        joints[3] = JointOverride.Place(pin, PoseSpace.Model, PinTop, Quaternion.Identity);
        reload.Pose(joints[4..], glove, hold, rt, withBayonet, blend, Capped);
    }

    internal Transform Recoil(Transform hold, float aim)
    {
        if (!Firing) return hold;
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

    internal Transform Hold(Transform carry, float aim)
    {
        if (Firing) return Recoil(carry, aim);
        if (!Reloading) return carry;
        Transform loading = CarbineReload.Hold(carry, ReloadCurveTime, withBayonet);
        if (CancelBlend == 1) return loading;
        float blend = CancelBlend;
        return new(Vector3.Lerp(carry.Translation, loading.Translation, blend),
            Quaternion.Slerp(carry.Rotation, loading.Rotation, blend), Vector3.One);
    }

    internal bool Discharge { get; private set; }

    internal void Presented() => Discharge = false;

    internal void Reset()
    {
        Firing = Capped = Discharge = Spent = false;
        shotTime = 0;
        loading.Reset();
    }
}
