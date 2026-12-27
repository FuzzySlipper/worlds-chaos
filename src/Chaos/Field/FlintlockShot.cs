using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>Firing and muzzle-loading for the flintlock pistol and rifle. Firing
/// runs only the scrape, pan flash, recoil and open-frizzen spent state; reloading
/// (muzzle work + priming flask + cocking) is triggered separately.</summary>
internal sealed class FlintlockShot
{
    internal const float Scrape = .083f;
    internal const float Ignite = .12f;
    internal const float Strike = .20f;
    internal const float Duration = .88f;
    internal const float CancelDuration = .32f;
    internal static readonly Vector3 Pan = new(-.0283f, .006f, -.0625f);
    internal static readonly Vector3 RifleMuzzle = new(0, 0, -.79f);
    internal static readonly Vector3 PistolMuzzle = new(0, 0, -.32f);
    private static readonly Vector3 CockAxis = new(-.0292f, -.0096f, -.0045f);
    private static readonly Vector3 LidAxis = new(-.0292f, .0035f, -.0762f);
    private readonly uint cock, steel, trigger, index, knuckleOrThumb, flask, powder, lower;
    private readonly JointOverride[] joints = new JointOverride[11 + SupportGlove.Count];
    private readonly SupportGlove glove;
    private readonly MuzzleWork work;
    private float reloadDuration;
    private float cancelCurveTime, cancelElapsed;

    internal FlintlockShot(ReadOnlyMemory<AnimationJointInfo> rig, bool pistol)
    {
        Pistol = pistol;
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        cock = Joint("Cock");
        steel = Joint("Frizzen");
        trigger = Joint("Trigger");
        index = Joint(pistol ? "Dispatch index" : "Shooting index");
        knuckleOrThumb = Joint(pistol ? "Dispatch knuckle" : "Shooting thumb");
        flask = Joint("Priming flask");
        powder = Joint("Priming dust");
        if (pistol)
        {
            lower = Joint("Lower hand");
            Whip = new(rig, flintlock: true);
        }
        else Rifle = new(rig, flintlock: true);
        glove = new(rig);
        work = new(rig, Muzzle, new(0, -.0218f, -.04f), pistol ? .32f : .79f, pistol);
        reloadDuration = ReloadDuration;
    }

    internal bool Pistol { get; }
    internal RifleHandling? Rifle { get; }
    internal PistolWhip? Whip { get; }
    private bool Mounted => Rifle?.Bayonet.Mounted == true;
    internal Vector3 Muzzle => Pistol ? PistolMuzzle : RifleMuzzle;
    internal float PrimeAt => Pistol ? 5.85f : 7.48f;
    private float WorkStart => .36f + .28f * (PrimeAt - .36f) / 5.60f;
    private float FullReloadEnd => PrimeAt + 3.82f;
    internal float ReloadDuration => FullReloadEnd - WorkStart;
    internal float Time { get; private set; }
    internal bool Firing { get; private set; }
    internal bool Reloading { get; private set; }
    internal bool CancellingReload { get; private set; }
    internal bool Active => Firing || Reloading;
    internal bool Spent { get; private set; }
    internal bool Sparks { get; private set; }
    internal bool PanFlash { get; private set; }
    internal bool Discharge { get; private set; }
    private float CancelBlend => CancellingReload ? 1 - Smooth(0, CancelDuration, cancelElapsed) : 1f;
    private float ReloadCurveTime => CancellingReload
        ? cancelCurveTime
        : WorkStart + (FullReloadEnd - WorkStart) * Math.Clamp(Time / reloadDuration, 0, 1);
    private float WorkTime => !Reloading ? 0 : Math.Clamp((ReloadCurveTime - .36f) * 5.60f / (PrimeAt - .36f), 0, 5.60f);

    internal void Begin()
    {
        if (Active) return;
        Time = 0;
        Firing = true;
        Reloading = CancellingReload = false;
        Spent = false;
    }

    internal void BeginReload(float? duration = null)
    {
        if (Active) return;
        reloadDuration = MathF.Max(.1f, duration ?? ReloadDuration);
        Time = 0;
        cancelElapsed = 0;
        Reloading = true;
        Firing = CancellingReload = false;
        Spent = true;
    }

    internal void CancelReload()
    {
        if (!Reloading || CancellingReload) return;
        cancelCurveTime = ReloadCurveTime;
        cancelElapsed = 0;
        CancellingReload = true;
    }

    internal void AbortReload()
    {
        if (!Reloading) return;
        Reloading = CancellingReload = false;
        Time = cancelElapsed = 0;
        Spent = true;
    }

    internal void SetSpent(bool spent)
    {
        if (!Active) Spent = spent;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        if (Firing)
        {
            float previous = Time;
            Time = Math.Min(Time + seconds, Duration);
            if (previous < Scrape && Time >= Scrape) Sparks = true;
            if (previous < Ignite && Time >= Ignite) PanFlash = true;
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
        if (CancellingReload)
        {
            cancelElapsed += seconds;
            if (cancelElapsed >= CancelDuration)
            {
                Reloading = CancellingReload = false;
                Time = cancelElapsed = 0;
                Spent = true;
            }
            return;
        }
        Time = Math.Min(Time + seconds, reloadDuration);
        if (Time >= reloadDuration)
        {
            Reloading = false;
            Time = 0;
            Spent = false;
        }
    }

    internal void Presented() => Sparks = PanFlash = Discharge = false;

    internal void Reset()
    {
        Rifle?.Bayonet.Reset();
        Rifle?.Melee.Reset();
        Whip?.Reset();
        Firing = Reloading = CancellingReload = Spent = false;
        Time = cancelElapsed = 0;
        Presented();
    }

    private Transform Recoil(Transform ready, float aim)
    {
        if (!Firing) return ready;
        float t = Time - Strike;
        if (t <= 0 || t >= .68f) return ready;
        float kick = Smooth(0, .05f, t) - Smooth(.05f, .255f, t);
        float rise = Smooth(.005f, .115f, t) - Smooth(.115f, .44f, t);
        float dip = Smooth(.27f, .46f, t) - Smooth(.46f, .68f, t);
        float brace = 1 - .35f * aim;
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(-.032f * rise * brace,
            ((Pistol ? .36f : .185f) * rise - .041f * dip) * brace, (.084f * kick - .031f * dip) * brace);
        Vector3 pivot = Pistol ? new(.0214f, -.0954f, .08344f) : new(0, -.042f, .165f);
        Vector3 shift = pivot - Vector3.Transform(pivot, turn) + Vector3.UnitZ * (.068f * kick * brace);
        return new(ready.Translation + Vector3.Transform(shift, ready.Rotation), ready.Rotation * turn, Vector3.One);
    }

    internal Transform Hold(Transform ready, float aim)
    {
        if (Firing) return Recoil(ready, aim);
        if (!Reloading) return ready;
        float rt = ReloadCurveTime;
        Transform pose = MuzzleWork.Hold(ready, Muzzle, WorkTime, Mounted);
        float t = rt - PrimeAt;
        if (t >= 0)
        {
            float present = Smooth(0, .73f, t);
            float pour = Smooth(.70f, 1.19f, t) - Smooth(1.66f, 2.06f, t);
            float snap = Smooth(2.42f, 2.54f, t) - Smooth(2.54f, 2.68f, t);
            float cocking = Smooth(2.90f, 3.14f, t) - Smooth(3.14f, 3.32f, t);
            Vector3 lockView = new(.129f + .012f * cocking, -.109f - .016f * pour - .008f * snap, -.37f);
            Quaternion turn = Quaternion.CreateFromYawPitchRoll(1.08f, .13f + .052f * cocking, -.34f - .24f * pour + .07f * snap);
            float lower = Smooth(3.13f, 3.82f, t);
            pose = new(Vector3.Lerp(Vector3.Lerp(pose.Translation, lockView, present), ready.Translation, lower),
                Quaternion.Slerp(Quaternion.Slerp(pose.Rotation, turn, present), ready.Rotation, lower), Vector3.One);
        }
        if (!CancellingReload) return pose;
        float blend = CancelBlend;
        return new(Vector3.Lerp(ready.Translation, pose.Translation, blend),
            Quaternion.Slerp(ready.Rotation, pose.Rotation, blend), Vector3.One);
    }

    private float CockAngle => Firing
        ? -.48f * Smooth(.022f, Scrape, Time) - .36f * Smooth(Scrape, .139f, Time) + .41f * Smooth(.51f, .86f, Time)
        : Reloading ? -.43f + .43f * Smooth(PrimeAt + 2.9f, PrimeAt + 3.16f, ReloadCurveTime) * CancelBlend
        : Spent ? -.43f
        : 0f;

    private float LidAngle => Firing
        ? -1.54f * Smooth(.097f, .161f, Time)
        : Reloading ? -1.54f * (1 - Smooth(PrimeAt + 2.34f, PrimeAt + 2.54f, ReloadCurveTime) * CancelBlend)
        : Spent ? -1.54f
        : 0f;

    internal ReadOnlyMemory<JointOverride> Pose(Transform hold, float aim, float guard = 0)
    {
        float rt = Reloading ? ReloadCurveTime : 0f;
        float t = Reloading ? rt - PrimeAt : -1f;
        float stage = WorkTime;
        float blend = CancelBlend;
        float release = Reloading ? Smooth(.34f, .82f, stage) * (1 - Smooth(3.18f, 3.76f, t)) * blend : 0f;
        float pull = Firing ? Smooth(.015f, .095f, Time) - Smooth(.33f, .53f, Time) : 0f;
        float finger = Firing ? Smooth(0, .056f, Time) - Smooth(.40f, .59f, Time) : 0f;
        joints[0] = JointOverride.AddLocalRotation(cock, Quaternion.CreateFromAxisAngle(Vector3.UnitX, CockAngle));
        joints[1] = JointOverride.AddLocalRotation(steel, Quaternion.CreateFromAxisAngle(Vector3.UnitX, LidAngle));
        joints[2] = JointOverride.AddLocalRotation(trigger, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.31f * pull));
        joints[3] = JointOverride.AddLocalRotation(index, Pistol
            ? Quaternion.CreateFromYawPitchRoll(.038f * pull, -.314f * finger, 0)
            : Quaternion.CreateFromAxisAngle(Vector3.UnitY, .19f * pull));
        joints[4] = JointOverride.AddLocalRotation(knuckleOrThumb, Pistol
            ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.17f * finger + .32f * pull)
            : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.66f * Rifle!.Thumb(aim) * (1 - release)));

        var (hand, turn, curl, open) = Reloading
            ? work.Pose(joints.AsSpan(5), hold, stage, Mounted, CancellingReload, blend)
            : RestWork(joints.AsSpan(5));
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 Model(Vector3 v) => Vector3.Transform(v, inverse);
        Vector3 pocket = Model(MuzzleWork.Pocket - hold.Translation);
        float fetch = (Smooth(.42f, 1.12f, t) - Smooth(1.61f, 2.04f, t)) * blend;
        float pour = (Smooth(.94f, 1.24f, t) - Smooth(1.52f, 1.79f, t)) * blend;
        Quaternion bottle = inverse * Quaternion.CreateFromYawPitchRoll(-1.37f, -.02f - .60f * pour, .11f);
        Vector3 mouth = Vector3.Lerp(pocket, Pan + Vector3.UnitY * (.049f - .026f * pour), fetch);
        mouth += Model(new(-.122f, .07f, .06f)) * MathF.Sin(MathF.PI * fetch);
        joints[7] = Reloading && t is > .42f and < 2.04f && (!CancellingReload || blend > .08f)
            ? JointOverride.Place(flask, PoseSpace.Model, mouth, bottle)
            : JointOverride.LocalScale(flask, 0);
        joints[8] = Reloading && !CancellingReload && t is > 1.19f and < 1.57f
            ? JointOverride.Place(powder, PoseSpace.Model, mouth + Vector3.UnitY * (.001f * MathF.Sin(93 * t)), Quaternion.Identity)
            : JointOverride.LocalScale(powder, 0);

        float pinch = Smooth(1.78f, 2.09f, t) * blend;
        if (Reloading && t >= 0)
        {
            float stow = Smooth(0, .42f, t);
            Vector3 grasp = mouth + Vector3.Transform(Vector3.UnitZ * .103f, bottle);
            hand = Vector3.Lerp(hand, grasp, stow);
            turn = Quaternion.Slerp(turn, bottle * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.46f), stow);
            // Travel from the flask to the lid, then follow the jaw screw
            // back to full cock. Both contacts move with the actual joints.
            Quaternion tips = inverse * Quaternion.Normalize(new Quaternion(-.645f, -.7f, .265f, .153f));
            Vector3 lid = LidAxis + Vector3.Transform(new Vector3(-.008f, .042f, .022f), joints[1].Rotation);
            Vector3 screw = CockAxis + Vector3.Transform(new Vector3(0, .081f, .0177f), joints[0].Rotation);
            float across = Smooth(2.56f, 2.90f, t);
            Vector3 target = Vector3.Lerp(lid, screw, across) - Vector3.Transform(new Vector3(.011f, .0235f, -.046f), tips);
            target += Model(new(-.026f, .046f, .03f)) * MathF.Sin(across * MathF.PI);
            hand = Vector3.Lerp(hand, target, Smooth(1.96f, 2.33f, t));
            turn = Quaternion.Slerp(turn, tips, pinch);
            open = (.65f * (1 - stow) + .62f * (Smooth(1.72f, 2.05f, t) - Smooth(2.07f, 2.33f, t))
                + .44f * MathF.Sin(across * MathF.PI) + Smooth(3.10f, 3.37f, t) - Smooth(3.60f, 3.82f, t)) * blend;
            curl = 1.36f + .76f * pinch;
        }
        else if (CancellingReload)
        {
            open *= blend;
        }
        if (Pistol)
        {
            joints[9] = JointOverride.LocalScale(lower, release > 0 ? 1 : 0);
            if (Whip!.Active)
            {
                Whip.Pose(joints.AsSpan(10), hold);
                return joints.AsMemory(0, 13);
            }
            if (release == 0) return joints.AsMemory(0, 10);
            hand = Vector3.Lerp(pocket, hand, release);
        }
        else
        {
            int count = Rifle!.Pose(joints.AsSpan(9), glove, hold, guard);
            if (Rifle.Melee.Active || Rifle.Bayonet.Active || guard > 0) return joints.AsMemory(0, 9 + count);
            if (t > 3.18f)
            {
                turn = Quaternion.Slerp(inverse * MuzzleWork.Fetch, turn, Smooth(.32f, 1, release));
                turn = Quaternion.Slerp(Quaternion.Identity, turn, Smooth(0, .62f, release));
            }
            else if (CancellingReload || stage < .82f) turn = Quaternion.Slerp(Quaternion.Identity, turn, release);
            hand = Vector3.Lerp(SupportGlove.Grip, hand, release);
        }
        hand += Model(new(-.11f, -.038f, .048f)) * MathF.Sin(release * MathF.PI);
        var fingers = joints.AsSpan(10);
        glove.Place(fingers, hand, turn, hold, Pistol ? 1 : release);
        for (int i = 0; i < 4; i++)
            glove.Finger(fingers, i, open * (.7f + .09f * i), release * (1 - open) * (i == 3 ? curl - 2.18f * pinch : curl));
        glove.ReloadThumb(fingers, open, release, pinch);
        return joints.AsMemory(0, 10 + SupportGlove.Count);
    }

    private (Vector3 Hand, Quaternion Turn, float Curl, float Open) RestWork(Span<JointOverride> workJoints)
    {
        work.PoseRest(workJoints);
        return (SupportGlove.Grip, Quaternion.Identity, 0f, 0f);
    }
}
