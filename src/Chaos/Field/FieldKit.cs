using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>Matches the first-person looks in CottageParty, in cycling order.</summary>
internal enum FieldItem { Carbine, Pistol, Pickaxe, FlintPistol, FlintRifle, Sword }

/// <summary>Camera-space holds. Positions are in metres, turns in radians
/// (pitch, yaw, roll). Each model carries its own fitted glove and cuff.</summary>
internal sealed class FieldKit(FieldItem initial = FieldItem.Carbine)
{
    internal const float VerticalFieldOfView = 55.1f;

    private readonly record struct Hold(Vector3 Position, Vector3 Turn);
    private readonly record struct Poses(Hold Carry, Hold Inspect, Hold Raised, float Drop);

    private static readonly Poses[] Holds =
    [
        // Rear notch and foresight are 27.2 mm above the carbine breech.
        new Poses(new(new(.146f, -.101f, -.305f), new(.031f, .074f, -.06f)),
            new(new(.085f, -.075f, -.340f), new(.052f, .866f, -.39f)),
            new(new(0, -.0272f, -.355f), Vector3.Zero), .38f),
        // The revolver is authored about the palm, 111 mm below its sights.
        new Poses(new(new(.170f, -.158f, -.336f), new(.026f, .37f, -.096f)),
            new(new(.082f, -.126f, -.321f), new(.119f, 1.23f, -.023f)),
            new(new(0, -.111f, -.466f), Vector3.Zero), .42f),
        // The pick hangs below the balance point. Roll the eye toward us for inspection.
        new Poses(new(new(.194f, -.132f, -.447f), new(.104f, 1.37f, -.684f)),
            new(new(.055f, -.122f, -.332f), new(-.203f, 1.22f, -.64f)),
            new(new(.17f, -.12f, -.41f), new(-.49f, 1.01f, -.94f)), .77f),
        // The flintlocks share a breech datum and a 25.5 mm sight line.
        new Poses(new(new(.168f, -.081f, -.378f), new(.023f, .37f, -.105f)),
            new(new(.092f, -.068f, -.363f), new(.133f, 1.18f, -.18f)),
            new(new(0, -.0255f, -.465f), Vector3.Zero), .43f),
        new Poses(new(new(.157f, -.107f, -.317f), new(.046f, .125f, -.10f)),
            new(new(.117f, -.083f, -.374f), new(.101f, .93f, -.31f)),
            new(new(0, -.0255f, -.362f), Vector3.Zero), .42f),
        // Carry the sabre upright, turn it broadside and raise it into a diagonal guard.
        new Poses(new(new(.207f, -.123f, -.356f), new(-.87f, .56f, -.726f)),
            new(new(.15f, -.098f, -.40f), new(-1.491f, 1.22f, -.14f)),
            new(new(.111f, -.121f, -.362f), new(-1.075f, .82f, -.182f)), .95f)
    ];

    private float inspect, aim, down, walk, stride;

    internal FieldItem Selected { get; private set; } = initial;
    internal FieldItem Showing { get; private set; } = initial;
    internal bool Slung { get; private set; }
    internal bool Inspecting { get; private set; }
    internal bool Visible => down < 1;
    internal float ThumbRoll => Ease(aim);
    private bool Drawn => Selected == Showing && !Slung && down == 0;
    internal bool CanReload => Drawn && Showing == FieldItem.Pistol;
    internal bool CanFire => Drawn && Showing == FieldItem.Carbine;
    internal bool CanSwing => Drawn && Showing == FieldItem.Sword;
    internal bool CanPick => Drawn && Showing == FieldItem.Pickaxe;
    internal bool CanFireFlintlock => Drawn && Showing is FieldItem.FlintPistol or FieldItem.FlintRifle;
    internal bool CanUseRifle => Drawn && Showing is FieldItem.Carbine or FieldItem.FlintRifle;
    internal bool CanWhip => Drawn && Showing is FieldItem.Pistol or FieldItem.FlintPistol;
    internal bool CanReach => CanFire && !Inspecting && inspect == 0 && aim == 0;

    internal void Cycle(int step)
    {
        Selected = (FieldItem)(((int)Selected + step + Holds.Length) % Holds.Length);
        Slung = false;
    }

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

    internal Transform Pose(float delta, double seconds, bool walking, bool aiming, bool bayonet = false)
    {
        if (aiming && !Slung) Inspecting = false;
        inspect = Approach(inspect, Inspecting, delta / .52f);
        aim = Approach(aim, aiming && !Slung, delta / .27f);
        // Preserve the selected view across a swap. Change the mesh only below the frame.
        bool switching = Selected != Showing;
        down = Approach(down, Slung || switching, delta / (switching ? .18f : .37f));
        if (down == 1) Showing = Selected;
        walk = Approach(walk, walking, delta / .18f);
        stride = (stride + delta * walk * 10) % MathF.Tau;

        Poses item = Holds[(int)Showing];
        if (Showing is FieldItem.Carbine or FieldItem.FlintRifle && bayonet)
        {
            // Turn the bar and the broad face of the blade into the light.
            // The sight picture is the same with or without the blade.
            item = item with
            {
                Carry = new(new(.199f, -.108f, -.27f), new(.046f, .245f, .19f)),
                Inspect = Showing == FieldItem.FlintRifle
                    ? new(new(.193f, -.088f, -.453f), new(.122f, 1.025f, .52f))
                    : new(new(.20f, -.091f, -.442f), new(.124f, 1.136f, .54f))
            };
        }
        float turn = Ease(inspect), raise = Ease(aim), lower = Ease(down);
        Vector3 pose = Vector3.Lerp(Vector3.Lerp(item.Carry.Position, item.Inspect.Position, turn), item.Raised.Position, raise);
        Vector3 angles = Vector3.Lerp(Vector3.Lerp(item.Carry.Turn, item.Inspect.Turn, turn), item.Raised.Turn, raise);
        float sway = (1 - raise) * (1 - lower);
        pose.X += sway * (.006f * walk * MathF.Sin(stride) + .001f * (float)Math.Sin(seconds * 1.8));
        pose.Y += sway * (.004f * walk * MathF.Cos(2 * stride) + .002f * (float)Math.Sin(seconds * 2.5)) - lower * item.Drop;
        angles.X -= .45f * lower;
        return new Transform(pose, Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z), Vector3.One);
    }

    internal static float Smooth(float start, float end, float t)
    {
        float u = Math.Clamp((t - start) / (end - start), 0, 1);
        return Ease(u);
    }

    private static float Ease(float t) => t * t * (3 - 2 * t);
    private static float Approach(float t, bool up, float by) => Math.Clamp(t + (up ? by : -by), 0, 1);
}
