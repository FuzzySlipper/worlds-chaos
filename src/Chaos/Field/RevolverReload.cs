using Chaos.Range;
using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>A top-break reload for the dispatch revolver. The right glove owns
/// the grip. The left one steers the loader, then leaves the rounds behind.</summary>
internal sealed class RevolverReload
{
    // Hinge and cylinder face in pistol.glb, metres in the closed pose.
    private static readonly Vector3 Pivot = new(0, .0497f, -.1002f);
    private static readonly Vector3 Face = new(0, .0796f, -.0256f);
    internal const float Eject = GunReload.Eject;
    internal const float Seat = GunReload.Seat;
    internal const float Duration = GunReload.CylinderDuration;
    private const float Open = -1.29f;
    private static readonly Transform Launch = HoldAt(new(Vector3.Zero, Quaternion.Identity, Vector3.One), Eject, 0, 0);
    private readonly uint hinge, cylinder, catchLever, extractor, thumb, index, loader, rounds;
    private readonly uint[] cases = new uint[RevolverCylinder.Capacity];
    private readonly uint[] cartridges = new uint[RevolverCylinder.Capacity];
    private readonly SupportGlove glove;
    private readonly JointOverride[] gun = new JointOverride[12];
    private readonly JointOverride[] left = new JointOverride[2 + SupportGlove.Count + RevolverCylinder.Capacity];
    private readonly bool[] departing = new bool[RevolverCylinder.Capacity];
    private int loadCount;
    private bool driven, latched;
    private float withdrawal, startAngle;

    internal RevolverReload(ReadOnlyMemory<AnimationJointInfo> pistol, ReadOnlyMemory<AnimationJointInfo> tool)
    {
        uint Joint(string name) => AnimationJoints.IndexOf(pistol.Span, name);
        hinge = Joint("Hinge");
        cylinder = Joint("Cylinder");
        catchLever = Joint("Catch");
        extractor = Joint("Extractor");
        thumb = HeldJoints.Hand(pistol.Span, "Dispatch thumb");
        index = HeldJoints.Hand(pistol.Span, "Dispatch index");
        for (int i = 0; i < cases.Length; i++) cases[i] = Joint($"Case {i}");
        loader = AnimationJoints.IndexOf(tool.Span, "Loader");
        rounds = AnimationJoints.IndexOf(tool.Span, "Cartridges");
        for (int i = 0; i < cartridges.Length; i++) cartridges[i] = AnimationJoints.IndexOf(tool.Span, $"Round {i}");
        glove = new(tool);
    }

    internal bool Active { get; private set; }
    internal bool Cancelling { get; private set; }
    internal RevolverCylinder Drum { get; } = new();
    internal bool Loaded => Drum.Rounds > 0;
    internal float Time { get; private set; }
    internal ReadOnlyMemory<JointOverride> Gun => gun;
    internal ReadOnlyMemory<JointOverride> Left => left;
    internal bool ShowLoader => Active && !latched && Time >= .90f && Time < 3.04f;

    internal void Begin()
    {
        if (Active) return;
        for (int i = 0; i < cases.Length; i++) departing[i] = Drum.HasCase(i);
        startAngle = Drum.Angle;
        loadCount = RevolverCylinder.Capacity;
        Active = true;
    }

    // The armory already committed ejection or seating before this call.
    // Keep the departing cases just for the toss. Resuming an emptied gun
    // never launches its old brass a second time.
    internal void Follow(GunReload work, int available, float grip)
    {
        Time = work.CurveTime;
        latched = work.Latched;
        float retreat = (1 - grip) * (CloseDelay + .55f);
        withdrawal = Active ? Math.Min(withdrawal, retreat) : retreat;
        if (!Active || Cancelling)
        {
            for (int i = 0; i < cases.Length; i++) departing[i] = work.CurveTime < Eject && Drum.HasCase(i);
            startAngle = Drum.Angle;
            Active = driven = true;
            Cancelling = false;
        }
        loadCount = Math.Min(available, RevolverCylinder.Capacity);
    }

    internal void Cancel(bool force = false)
    {
        if (!Active || Cancelling || (!force && Time >= 2.62f)) return;
        Cancelling = true;
    }

    internal void Reset()
    {
        Active = Cancelling = false;
        withdrawal = Time = 0;
        driven = latched = false;
    }

    internal void Step(float seconds)
    {
        if (!Active) return;
        if (Cancelling)
        {
            // Keep the grip and action at the interruption until the tool clears.
            withdrawal += driven ? seconds * (CloseDelay + .55f) / .23f : seconds;
            if (withdrawal >= CloseDelay + .55f) Reset();
            return;
        }
        if (driven) return;
        float previous = Time;
        Time += seconds;
        if (previous < Eject && Time >= Eject) Drum.Eject();
        if (previous < Seat && Time >= Seat) Drum.Seat();
        if (Time >= Duration) Reset();
    }

    internal float Share => 1 - Smooth(CloseDelay + .16f, CloseDelay + .55f, withdrawal);
    private float CloseDelay => Time >= .96f ? .47f : 0;
    private float Closing => latched ? 1 : Smooth(CloseDelay, CloseDelay + .31f, withdrawal);
    private float HingeAngle => Open * Smooth(.31f, Eject, Time) * (1 - Smooth(2.64f, 2.90f, Time)) * (1 - Closing);

    internal Transform Hold(Transform carry) => HoldAt(carry, Time, Closing,
        Smooth(CloseDelay + .16f, CloseDelay + .55f, withdrawal));

    private static Transform HoldAt(Transform carry, float t, float closing, float released)
    {
        float raise = Smooth(0, .39f, t) * (1 - Smooth(2.97f, Duration, t)) * (1 - released);
        float roll = Smooth(.31f, .81f, t) * (1 - Smooth(2.53f, 2.97f, t)) * (1 - closing);
        float present = Smooth(.83f, 1.61f, t) * roll;
        float snap = Smooth(2.73f, 2.90f, t) * (1 - Smooth(2.90f, 3.09f, t));
        // The heel yields slightly as the brass seats and springs back on release.
        float seat = Smooth(1.75f, 1.95f, t) * (1 - Smooth(2.02f, 2.39f, t)) * roll;
        Vector3 pos = new(.101f + .014f * roll + .022f * present + .008f * seat,
            -.112f + .025f * roll - .011f * present + .022f * snap - .004f * seat, -.357f - .007f * present - .012f * seat);
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(.92f - .72f * roll - .16f * present,
            .16f + .11f * roll - .072f * present + .23f * snap - .039f * seat,
            .09f + .77f * roll + .036f * present + .07f * seat);
        return new(Vector3.Lerp(carry.Translation, pos, raise), Quaternion.Slerp(carry.Rotation, turn, raise), Vector3.One);
    }

    private static Vector3 Chamber(int i) =>
        new(.0143f * MathF.Sin(i * RevolverCylinder.Pitch), .0143f * MathF.Cos(i * RevolverCylinder.Pitch), 0);

    // Resolve the moving contacts in the same model space as the frame.
    // Both meshes are then drawn with exactly the same viewmodel transform.
    internal void Pose(Transform hold)
    {
        float t = Time;
        Quaternion tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, HingeAngle);
        Vector3 rear = Pivot + Vector3.Transform(Face - Pivot, tilt);
        Vector3 axis = Vector3.Transform(Vector3.UnitZ, tilt);
        float latch = Smooth(.06f, .32f, t) * (1 - Smooth(.38f, .74f, t)) * (1 - Closing);
        float press = Smooth(.02f, .27f, t) * (1 - Smooth(.42f, .8f, t)) * (1 - Closing);
        if (latched)
            press = .6f * Smooth(Seat, 2.42f, t) * (1 - Smooth(2.54f, 2.83f, t)) * (1 - Smooth(0, .55f, withdrawal));
        float spin = !Active || t >= Seat ? Drum.Angle
            : startAngle + Smooth(.84f, 1.34f, t) * (1 - Closing) * RevolverCylinder.Pitch;
        gun[0] = JointOverride.AddLocalRotation(hinge, tilt);
        gun[1] = JointOverride.AddLocalRotation(cylinder, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, spin));
        gun[2] = JointOverride.AddLocalRotation(catchLever, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.32f * latch));
        gun[3] = JointOverride.AddLocalRotation(thumb, Quaternion.CreateFromYawPitchRoll(.07f * press, .46f * press, -.083f * press));
        gun[4] = JointOverride.AddLocalRotation(index, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .032f * HingeAngle));
        float lift = .029f * Smooth(.57f, Eject, t) * (1 - Smooth(Eject, .85f, t + withdrawal)) * (1 - Closing);
        gun[5] = JointOverride.Place(extractor, PoseSpace.Model, rear + axis * lift, tilt * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, spin));
        bool seated = driven || !Active || t < Eject;
        for (int i = 0; i < cases.Length; i++)
        {
            if (seated && Drum.HasCase(i))
                gun[6 + i] = JointOverride.LocalScale(cases[i], 1);
            else if (Active && departing[i] && t >= Eject && t + withdrawal < Eject + .7f)
                gun[6 + i] = Toss(i, hold, t + withdrawal - Eject);
            else
                gun[6 + i] = JointOverride.LocalScale(cases[i], 0);
        }
        if (ShowLoader) Load(hold, rear, axis, tilt);
    }

    // After launch the brass travels in camera space independently of the hinge.
    private JointOverride Toss(int i, Transform hold, float elapsed)
    {
        Quaternion tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Open);
        Vector3 seat = Vector3.Transform(Chamber(i), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, startAngle));
        Vector3 local = Pivot + Vector3.Transform(Face - Pivot + seat + .029f * Vector3.UnitZ, tilt);
        Vector3 velocity = new(-.53f - .157f * (i * 5 % 6), .63f + .157f * i, .24f + .055f * (i % 4));
        Vector3 at = Launch.Translation + Vector3.Transform(local, Launch.Rotation)
            + velocity * elapsed - Vector3.UnitY * (4.905f * elapsed * elapsed);
        Vector3 spin = Vector3.Normalize(new Vector3(1, .37f * (i - 3), i % 2 == 0 ? 1 : -1));
        Quaternion turn = Quaternion.CreateFromAxisAngle(spin, (9 + i * 2) * elapsed) * Launch.Rotation * tilt;
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        return JointOverride.Place(cases[i], PoseSpace.Model, Vector3.Transform(at - hold.Translation, inverse), inverse * turn);
    }

    private void Load(Transform hold, Vector3 rear, Vector3 axis, Quaternion tilt)
    {
        float t = Time;
        float approach = Smooth(.90f, 1.56f, t) * (1 - Smooth(2.39f, 2.94f, t)) * (1 - Smooth(.12f, .47f, withdrawal));
        float push = Smooth(1.55f, Seat, t) * (1 - Smooth(2.12f, 2.43f, t)) * (1 - Smooth(0, .17f, withdrawal));
        float twist = Smooth(Seat, 2.12f, t) * -.24f * approach;
        Quaternion inverse = Quaternion.Conjugate(hold.Rotation);
        Vector3 Model(Vector3 p) => Vector3.Transform(p - hold.Translation, inverse);

        // Lift from the belt in front of the body. Turn into line on the
        // way up and finish the travel along the axis of the cylinder.
        Vector3 tool = Vector3.Lerp(Model(new(.028f, -.31f, -.346f)), rear + axis * (.075f * (1 - push)), approach);
        tool += Vector3.Transform(new Vector3(-.052f, .062f, .01f), inverse) * MathF.Sin(approach * MathF.PI);
        // Keep the palm facing in toward the player throughout the lift.
        Quaternion leading = inverse * Quaternion.CreateFromYawPitchRoll(-1.35f, -.06f, 1.17f);
        Quaternion turn = Quaternion.Slerp(leading, tilt, Smooth(.1f, 1, approach));
        Quaternion lockTurn = turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, twist);
        left[0] = JointOverride.Place(loader, PoseSpace.Model, tool, lockTurn);
        left[1] = JointOverride.Place(rounds, PoseSpace.Model, t < Seat ? tool : rear, t < Seat ? turn : tilt);

        // In country play the cylinder owns the cartridges from the seat
        // cue onward. The cottage preview keeps its original handoff.
        // Position zero is already under the hammer at seating. Fill
        // forward from the next chamber in the loader's local frame.
        for (int i = 0; i < cartridges.Length; i++)
            left[2 + SupportGlove.Count + i] = JointOverride.LocalScale(cartridges[i],
                (i == 0 ? cartridges.Length : i) <= loadCount && (!driven || t < Seat) ? 1 : 0);

        Span<JointOverride> fingers = left.AsSpan(2);
        // Thumb and index at the cap, little finger at the cartridge collar.
        Quaternion hand = lockTurn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 2.48f);
        glove.Place(fingers, tool + Vector3.Transform(Vector3.UnitZ * .0565f, turn), hand, hold, 1);
        for (int i = 0; i < 4; i++)
            glove.Finger(fingers, i, (.072f - i * .02f) * (1 - push), .96f + push * .18f);
        glove.LoaderThumb(fingers, push);
    }
}
