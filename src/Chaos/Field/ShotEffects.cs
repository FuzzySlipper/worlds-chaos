using System.Numerics;
using Chaos.Player;
using Rusty.Engine;
using static Chaos.Field.FieldKit;

namespace Chaos.Field;

/// <summary>The cottage guns share one flash light and one field of
/// drifting smoke. The light follows a short pulse, independent of pose time.</summary>
internal sealed class ShotEffects : IDisposable
{
    private readonly IEngineContext engine;
    private readonly Light light;
    private AnimationInstance? litGun;
    private Vector3 lamp;
    private double litUntil;
    private ulong seed;
    private bool revolver;
    private float FlashSeconds => revolver ? .073f : .105f;

    internal ShotEffects(IEngineContext engine)
    {
        this.engine = engine;
        engine.PowderSmoke.SetLook(new(new(.76f, .81f, .87f), .42f, 1, false));
        light = engine.Graphics.CreateLight(Flash(0));
    }

    // Fire from the unrecoiled pose. Convert the model lens to the world
    // lens before letting smoke and sparks travel independently of the gun.
    internal static (Vector3 At, Vector3 Direction, Vector3 Vent, Vector3 Across) Barrel(Transform hold, Vector3 eyes,
        Vector3 forward, float fov, bool pistol)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        float lens = MathF.Tan(fov * MathF.PI / 360) / MathF.Tan(VerticalFieldOfView * MathF.PI / 360);
        Vector3 World(Vector3 p) => (right * p.X + up * p.Y) * lens - forward * p.Z;
        Vector3 Point(Vector3 local) => eyes + World(hold.Translation + Vector3.Transform(local, hold.Rotation));
        return (Point(pistol ? RevolverShot.Muzzle : CarbineShot.Muzzle),
            Vector3.Normalize(World(Vector3.Transform(-Vector3.UnitZ, hold.Rotation))),
            Point(pistol ? RevolverShot.Gap : CarbineShot.PinTop),
            World(Vector3.Transform(Vector3.UnitX, hold.Rotation)));
    }

    internal void Fire(AnimationInstance gun, Transform carry, Vector3 eyes, PlayerBody player, double seconds, bool pistol)
    {
        if (litGun is not null) Illuminate(litGun, 0);
        litGun = gun;
        revolver = pistol;
        var (muzzle, direction, vent, across) = Barrel(carry, eyes, player.Forward, player.ViewFov, pistol);
        engine.PowderSmoke.Fire(muzzle, direction, pistol ? 1.15f : 6, MathF.Max(0, muzzle.Y - player.Feet.Y));
        Burst(muzzle, direction);
        if (pistol) CylinderGap(vent, across);
        else CapFlash(vent, player.Forward);
        // Light the near lip of the revolver. A light inside the new
        // powder cloud washes out the sparks on closely spaced shots.
        lamp = muzzle + direction * (pistol ? -.063f : .16f);
        litUntil = seconds + FlashSeconds;
    }

    internal void Present(Transform hold, double seconds)
    {
        if (litGun is null) return;
        float fade = Math.Clamp((float)(litUntil - seconds) / FlashSeconds, 0, 1);
        Vector3 local = revolver ? RevolverShot.Gap : CarbineShot.PinTop - .004f * Vector3.UnitY;
        Illuminate(litGun, fade * fade, hold.Translation + Vector3.Transform(local, hold.Rotation));
        if (fade == 0) litGun = null;
    }

    private void CylinderGap(Vector3 at, Vector3 across)
    {
        // Both lips follow the roll of the gun in inspection view.
        Vector3 side = Vector3.Normalize(across);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 outwards = side * sign;
            Vector3 lip = at + sign * across * .019f;
            var jet = ParticleEffects.MuzzleFlash(lip, outwards, ++seed, .032f);
            engine.Presentation.EmitParticles(jet with
            {
                SignalId = "revolver.gap", BurstCount = 3, MaxParticles = 3,
                LifetimeMinSeconds = .026f, LifetimeMaxSeconds = .047f,
                Motion = jet.Motion with { ConeDegrees = 19, ConeSpeedMin = .42f, ConeSpeedMax = 1.22f }
            });
            var puff = ParticleEffects.Impact(lip, outwards, ++seed, .054f, new(.55f, .54f, .49f, .23f));
            engine.Presentation.EmitParticles(puff with
            {
                SignalId = "revolver.gap-smoke", BurstCount = 4, MaxParticles = 4,
                LifetimeMinSeconds = .13f, LifetimeMaxSeconds = .42f, Acceleration = new(0, .92f, 0),
                Motion = puff.Motion with { ConeDegrees = 24, ConeSpeedMin = .31f, ConeSpeedMax = .78f, Drag = 4 }
            });
        }
    }

    // A small lick of light escaping the edge of the hammer, just a few frames.
    private void CapFlash(Vector3 at, Vector3 forward)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 outwards = Vector3.Normalize(Vector3.Cross(right, forward) - right);
        var snap = ParticleEffects.MuzzleFlash(at, outwards, ++seed, .033f);
        engine.Presentation.EmitParticles(snap with
        {
            SignalId = "carbine.cap", BurstCount = 3, MaxParticles = 3,
            LifetimeMinSeconds = .032f, LifetimeMaxSeconds = .052f,
            Motion = snap.Motion with { ConeDegrees = 35, ConeSpeedMin = .28f, ConeSpeedMax = .76f },
        });
    }

    private void Illuminate(AnimationInstance gun, float brightness, Vector3 hotSpot = default)
    {
        engine.Graphics.UpdateLight(new(light, Flash(brightness)));
        engine.Animation.SetInstanceParameter(new(gun, new Vector4(hotSpot, brightness)));
    }

    // Adapt the Engine skirmish effects for a muzzle less than a metre from
    // the eye. Keep the hot core short so the grains show at its edges.
    private void Burst(Vector3 at, Vector3 direction)
    {
        var fire = ParticleEffects.MuzzleFlash(at, direction, ++seed, revolver ? .133f : .28f);
        engine.Presentation.EmitParticles(fire with
        {
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(18, 8, 2, 1)), new(.48f, new(9, 2.3f, .35f, .85f)), new(1, new(2, .28f, .04f, 0))
            },
            Motion = fire.Motion with { ConeDegrees = 12, ConeSpeedMax = revolver ? 7 : 12, SizeSpread = .68f },
        });
        var grains = ParticleEffects.MuzzleSparks(at, direction, ++seed, revolver ? .32f : .57f, revolver ? 13u : 30u);
        engine.Presentation.EmitParticles(grains with
        {
            LifetimeMaxSeconds = revolver ? .29f : .55f,
            Motion = grains.Motion with { ConeDegrees = revolver ? 18 : 24, StretchSeconds = revolver ? .015f : .023f },
        });
        // Wisps hanging at the lip while the denser jet rolls ahead.
        var wisp = ParticleEffects.Impact(at, direction, ++seed, revolver ? .095f : .18f, new(.39f, .45f, .52f, .25f));
        engine.Presentation.EmitParticles(wisp with
        {
            SignalId = revolver ? "revolver.powder-wisps" : "carbine.powder-wisps",
            BurstCount = revolver ? 6u : 10u, MaxParticles = 10,
            LifetimeMinSeconds = .28f, LifetimeMaxSeconds = .84f,
            Acceleration = new(0, .9f, 0),
            Motion = wisp.Motion with { ConeDegrees = 43, Drag = 3, Wind = .27f, Turbulence = .8f },
        });
    }

    private LightRequest Flash(float brightness) =>
        new(5003, false, 0, new LightDescriptor(LightKind.Point, new(1, .48f, .14f), (revolver ? .75f : 17) * brightness,
            brightness > 0, lamp, Vector3.UnitY, true, 8, 2, 0, 0, LightShadowIntent.Disabled));

    internal void Shift(Vector3 delta)
    {
        engine.PowderSmoke.Shift(delta);
        engine.Presentation.ShiftParticles(delta);
        lamp += delta;
    }

    internal void Reset()
    {
        if (litGun is not null) Illuminate(litGun, 0);
        litGun = null;
        engine.PowderSmoke.Clear();
    }

    public void Dispose()
    {
        engine.PowderSmoke.Clear();
        engine.PowderSmoke.SetLook(default);
        light.Dispose();
    }
}
