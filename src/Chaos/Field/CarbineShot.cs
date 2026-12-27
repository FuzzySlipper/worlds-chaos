using System.Numerics;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>One pull of the Redgate carbine. The lock and both gloves travel
/// with the stock. The flash, sparks and powder leave it at the strike.</summary>
internal sealed class CarbineShot : IDisposable
{
    internal const float Strike = .095f;
    internal const float Duration = .82f;
    private const float FlashSeconds = .105f;
    private static readonly Vector3 PinTop = new(-.0233f, .0197f, -.05f);
    private static readonly Vector3 Muzzle = new(0, 0, -.5642f);
    private readonly IEngineContext engine;
    private readonly uint hammer, pin, trigger, index;
    private readonly Light light;
    private Vector3 lamp, flashDirection;
    private double litUntil;
    private ulong seed;
    private bool discharge;

    internal CarbineShot(IEngineContext engine, ReadOnlyMemory<AnimationJointInfo> rig)
    {
        this.engine = engine;
        uint Joint(string name) => AnimationJoints.IndexOf(rig.Span, name);
        hammer = Joint("Hammer");
        pin = Joint("Firing pin");
        trigger = Joint("Trigger");
        index = Joint("Shooting index");
        // Warm the smoke pass before the first pull. Cooler shadows help
        // separate the rolling smoke from the warm light of the flash.
        engine.PowderSmoke.SetLook(new(new(.76f, .81f, .87f), .42f, 1, false));
        light = engine.Graphics.CreateLight(Flash(0));
    }

    internal float Time { get; private set; }
    internal bool Active { get; private set; }

    internal void Begin()
    {
        if (Active) return;
        Active = true;
        Time = 0;
    }

    internal void Step(float delta)
    {
        if (!Active) return;
        float previous = Time;
        Time += delta;
        if (previous < Strike && Time >= Strike) discharge = true;
        if (Time >= Duration) Active = false;
    }

    internal void Pose(Span<JointOverride> joints)
    {
        float t = Time;
        float pull = Smooth(0, .065f, t) * (1 - Smooth(.22f, .38f, t));
        float fall = Smooth(.027f, Strike, t) * (1 - Smooth(.36f, .65f, t));
        float press = Smooth(.081f, Strike, t) * (1 - Smooth(.145f, .21f, t));
        // The hammer rebounds off the pin, then catches with a small overshoot.
        float catchBack = Smooth(.55f, .65f, t) * (1 - Smooth(.65f, .715f, t));
        joints[0] = JointOverride.AddLocalRotation(trigger, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.29f * pull));
        joints[1] = JointOverride.AddLocalRotation(index, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .19f * pull));
        joints[2] = JointOverride.AddLocalRotation(hammer, Quaternion.CreateFromAxisAngle(Vector3.UnitX,
            -.246f * fall - .129f * press + .046f * catchBack));
        joints[3] = JointOverride.Place(pin, PoseSpace.Model, PinTop - Vector3.UnitY * (.005f * press), Quaternion.Identity);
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

    // Inverse of the lens correction used to reach the latch. Convert the
    // barrel to the world lens before leaving particles at its tip.
    internal static (Vector3 At, Vector3 Direction) Barrel(Transform hold, Vector3 eyes, Vector3 forward, float fov)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        float lens = MathF.Tan(fov * MathF.PI / 360) / MathF.Tan(VerticalFieldOfView * MathF.PI / 360);
        Vector3 World(Vector3 p) => (right * p.X + up * p.Y) * lens - forward * p.Z;
        Vector3 tip = hold.Translation + Vector3.Transform(Muzzle, hold.Rotation);
        return (eyes + World(tip), Vector3.Normalize(World(Vector3.Transform(-Vector3.UnitZ, hold.Rotation))));
    }

    internal void Present(AnimationInstance rifle, Transform hold, Vector3 eyes, Vector3 forward, float fov, float floor, double seconds)
    {
        if (discharge)
        {
            discharge = false;
            var (muzzle, direction) = Barrel(hold, eyes, forward, fov);
            engine.PowderSmoke.Fire(muzzle, direction, 6, MathF.Max(0, muzzle.Y - floor));
            Burst(muzzle, direction);
            lamp = muzzle + direction * .16f;
            flashDirection = Vector3.Transform(-Vector3.UnitZ, hold.Rotation);
            litUntil = seconds + FlashSeconds;
        }
        if (litUntil == 0) return;
        float fade = Math.Clamp((float)(litUntil - seconds) / FlashSeconds, 0, 1);
        Illuminate(rifle, fade * fade);
        if (fade == 0) litUntil = 0;
    }

    private void Illuminate(AnimationInstance rifle, float brightness)
    {
        engine.Graphics.UpdateLight(new(light, Flash(brightness)));
        engine.Animation.SetInstanceParameter(new(rifle, new Vector4(flashDirection, brightness)));
    }

    // Adapt the Engine skirmish effects for a muzzle less than a metre from
    // the eye. Keep the hot core short so the grains show at its edges.
    private void Burst(Vector3 at, Vector3 direction)
    {
        var fire = ParticleEffects.MuzzleFlash(at, direction, ++seed, .28f);
        engine.Presentation.EmitParticles(fire with
        {
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(18, 8, 2, 1)), new(.48f, new(9, 2.3f, .35f, .85f)), new(1, new(2, .28f, .04f, 0))
            },
            Motion = fire.Motion with { ConeDegrees = 12, ConeSpeedMax = 12, SizeSpread = .68f },
        });
        var grains = ParticleEffects.MuzzleSparks(at, direction, ++seed, .57f, 30);
        engine.Presentation.EmitParticles(grains with
        {
            LifetimeMaxSeconds = .55f,
            Motion = grains.Motion with { ConeDegrees = 24, StretchSeconds = .023f },
        });
        // Wisps hanging at the lip while the denser jet rolls ahead.
        var wisp = ParticleEffects.Impact(at, direction, ++seed, .18f, new(.39f, .45f, .52f, .25f));
        engine.Presentation.EmitParticles(wisp with
        {
            SignalId = "carbine.powder-wisps", BurstCount = 10, MaxParticles = 10,
            LifetimeMinSeconds = .28f, LifetimeMaxSeconds = .84f,
            Acceleration = new(0, .9f, 0),
            Motion = wisp.Motion with { ConeDegrees = 43, Drag = 3, Wind = .27f, Turbulence = .8f },
        });
    }

    private LightRequest Flash(float brightness) =>
        new(5003, false, 0, new LightDescriptor(LightKind.Point, new(1, .48f, .14f), 17 * brightness,
            brightness > 0, lamp, Vector3.UnitY, true, 8, 2, 0, 0, LightShadowIntent.Disabled));

    internal void Shift(Vector3 delta)
    {
        engine.PowderSmoke.Shift(delta);
        engine.Presentation.ShiftParticles(delta);
        lamp += delta;
    }

    internal void Reset(AnimationInstance? rifle)
    {
        Active = discharge = false;
        Time = 0;
        litUntil = 0;
        if (rifle is not null) Illuminate(rifle, 0);
        engine.PowderSmoke.Clear();
    }

    public void Dispose()
    {
        engine.PowderSmoke.Clear();
        engine.PowderSmoke.SetLook(default);
        light.Dispose();
    }
}
