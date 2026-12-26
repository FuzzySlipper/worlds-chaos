using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>The Redgate carbine, both gloves and the cuffs are one authored hold.
/// The rear notch and foresight are 27.2 mm above the breech in the sight picture.</summary>
internal sealed class Carbine
{
    internal const float VerticalFieldOfView = 55.1f;
    private static readonly Vector3 Carry = new(.146f, -.101f, -.305f);
    private static readonly Vector3 Inspect = new(.085f, -.075f, -.340f);
    private static readonly Vector3 Sight = new(0, -.0272f, -.355f);
    private static readonly Vector3 CarryTurn = new(.031f, .074f, -.06f);
    private static readonly Vector3 InspectTurn = new(.052f, .866f, -.39f);

    private float inspect, aim, down, walk, stride;

    internal bool Slung { get; private set; }
    internal bool Inspecting { get; private set; }
    internal bool Visible => down < 1;
    internal float ThumbRoll => Ease(aim);

    internal void ToggleSling()
    {
        Slung = !Slung;
        Inspecting = false;
    }

    internal void ToggleInspect()
    {
        Inspecting = !Inspecting;
        Slung = false;
    }

    internal Transform Pose(float delta, double seconds, bool walking, bool aiming)
    {
        if (aiming && !Slung) Inspecting = false;
        inspect = Approach(inspect, Inspecting, delta / .52f);
        aim = Approach(aim, aiming && !Slung, delta / .27f);
        down = Approach(down, Slung, delta / .37f);
        walk = Approach(walk, walking, delta / .18f);
        stride = (stride + delta * walk * 10) % MathF.Tau;

        float turn = Ease(inspect), raise = Ease(aim), lower = Ease(down);
        Vector3 pose = Vector3.Lerp(Vector3.Lerp(Carry, Inspect, turn), Sight, raise);
        Vector3 angles = Vector3.Lerp(CarryTurn, InspectTurn, turn) * (1 - raise);
        float sway = (1 - raise) * (1 - lower);
        pose.X += sway * (.006f * walk * MathF.Sin(stride) + .001f * (float)Math.Sin(seconds * 1.8));
        pose.Y += sway * (.004f * walk * MathF.Cos(2 * stride) + .002f * (float)Math.Sin(seconds * 2.5)) - lower * .38f;
        angles.X -= .45f * lower;
        return new Transform(pose, Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z), Vector3.One);
    }

    private static float Ease(float t) => t * t * (3 - 2 * t);
    private static float Approach(float t, bool up, float by) => Math.Clamp(t + (up ? by : -by), 0, 1);
}
