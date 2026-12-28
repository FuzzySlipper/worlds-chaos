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
    internal BallEffects Ball { get; }
    internal float SmokeScale { get; set; } = 1;
    private FieldItem weapon;
    private bool panLight;
    private bool blastLight;
    private float FlashSeconds => blastLight ? .34f : panLight ? .107f : weapon == FieldItem.Pistol ? .073f : .105f;

    internal ShotEffects(IEngineContext engine)
    {
        this.engine = engine;
        Ball = new BallEffects(engine);
        engine.PowderSmoke.SetLook(new(new(.76f, .81f, .87f), .42f, 1, false));
        light = engine.Graphics.CreateLight(Flash(0));
    }

    // Fire from the unrecoiled pose. Convert the model lens to the world
    // lens before letting smoke and sparks travel independently of the gun.
    internal static (Vector3 At, Vector3 Direction, Vector3 Vent, Vector3 Across) Barrel(Transform hold, Vector3 eyes,
        Vector3 forward, float fov, FieldItem item)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        float lens = MathF.Tan(fov * MathF.PI / 360) / MathF.Tan(VerticalFieldOfView * MathF.PI / 360);
        Vector3 World(Vector3 p) => (right * p.X + up * p.Y) * lens - forward * p.Z;
        Vector3 Point(Vector3 local) => eyes + World(hold.Translation + Vector3.Transform(local, hold.Rotation));
        var (muzzle, vent) = item switch
        {
            FieldItem.FlintPistol => (FlintlockShot.PistolMuzzle, FlintlockShot.Pan),
            FieldItem.FlintRifle => (FlintlockShot.RifleMuzzle, FlintlockShot.Pan),
            FieldItem.Pistol => (RevolverShot.Muzzle, RevolverShot.Gap),
            _ => (CarbineShot.Muzzle, CarbineShot.PinTop)
        };
        return (Point(muzzle),
            Vector3.Normalize(World(Vector3.Transform(-Vector3.UnitZ, hold.Rotation))),
            Point(vent),
            World(Vector3.Transform(Vector3.UnitX, hold.Rotation)));
    }

    internal void Pan(AnimationInstance gun, Transform carry, Vector3 eyes, PlayerBody player, double seconds, FlintlockShot shot)
    {
        weapon = shot.Pistol ? FieldItem.FlintPistol : FieldItem.FlintRifle;
        var (_, forward, vent, across) = Barrel(carry, eyes, player.Forward, player.ViewFov, weapon);
        Vector3 up = Vector3.Normalize(Vector3.Cross(across, forward));
        Vector3 fan = Vector3.Normalize(up - .94f * across - .35f * forward);
        if (shot.Sparks)
        {
            var shower = ParticleEffects.MuzzleSparks(vent + .034f * up, fan, ++seed, .139f, 33);
            engine.Presentation.EmitParticles(shower with
            {
                SignalId = "flintlock.shower", LifetimeMinSeconds = .055f, LifetimeMaxSeconds = .225f,
                Motion = shower.Motion with { ConeDegrees = 43, ConeSpeedMin = .56f, ConeSpeedMax = 2.6f, StretchSeconds = .011f }
            });
        }
        if (!shot.PanFlash) return;
        var flare = ParticleEffects.MuzzleFlash(vent + .019f * fan, fan, ++seed, .116f);
        engine.Presentation.EmitParticles(flare with
        {
            SignalId = "flintlock.pan", BurstCount = 9, MaxParticles = 9,
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(15, 6, .76f, 1)), new(.47f, new(9, 1.58f, .14f, .84f)), new(1, new(4, .28f, .02f, 0))
            },
            LifetimeMinSeconds = .044f, LifetimeMaxSeconds = .092f,
            Motion = flare.Motion with { ConeDegrees = 38, ConeSpeedMin = .36f, ConeSpeedMax = 1.6f }
        });
        var curl = ParticleEffects.Impact(vent, fan, ++seed, .083f, new(.65f, .62f, .57f, .34f));
        engine.Presentation.EmitParticles(curl with
        {
            SignalId = "flintlock.curl", BurstCount = 12, MaxParticles = 12,
            LifetimeMinSeconds = .32f, LifetimeMaxSeconds = .78f, Acceleration = new(0, .8f, 0),
            Motion = curl.Motion with { ConeDegrees = 42, ConeSpeedMin = .26f, ConeSpeedMax = 1.15f, Drag = 3, Wind = .24f }
        });
        litGun = gun;
        panLight = true;
        lamp = vent + fan * .054f;
        litUntil = seconds + FlashSeconds;
    }

    internal void Fire(AnimationInstance gun, Transform carry, Vector3 eyes, PlayerBody player, double seconds, FieldItem item)
    {
        if (litGun is not null) Illuminate(litGun, 0);
        litGun = gun;
        panLight = false;
        weapon = item;
        var (muzzle, direction, vent, across) = Barrel(carry, eyes, player.Forward, player.ViewFov, item);
        float plume = item switch { FieldItem.Pistol => 1.15f, FieldItem.FlintPistol => 2.7f, FieldItem.FlintRifle => 7.2f, _ => 6 };
        Ball.Muzzle(muzzle);
        if (SmokeScale > 0)
            engine.PowderSmoke.Fire(muzzle, direction, plume * SmokeScale, MathF.Max(0, muzzle.Y - player.Feet.Y));
        Burst(muzzle, direction);
        if (item == FieldItem.Pistol) CylinderGap(vent, across);
        else if (item == FieldItem.Carbine) CapFlash(vent, player.Forward);
        // Light the near lip of the revolver. A light inside the new
        // powder cloud washes out the sparks on closely spaced shots.
        lamp = muzzle + direction * (item is FieldItem.Pistol or FieldItem.FlintPistol ? -.063f : .16f);
        litUntil = seconds + FlashSeconds;
    }

    internal void FuseSpark(Vector3 at, Vector3 dir)
    {
        var spark = ParticleEffects.MuzzleSparks(at, dir, ++seed, .09f, 4);
        engine.Presentation.EmitParticles(spark with
        {
            SignalId = "bomb.fuse",
            LifetimeMinSeconds = .06f,
            LifetimeMaxSeconds = .18f,
            Motion = spark.Motion with { ConeDegrees = 68, ConeSpeedMin = .35f, ConeSpeedMax = 1.6f, StretchSeconds = .008f },
        });
    }

    internal void Detonate(Chaos.World.BombDetonation blast)
    {
        Vector3 at = blast.LocalPos + Vector3.UnitY * 0.16f;
        float scale = Math.Clamp(blast.BlastRadius / 2.2f, 0.7f, 2.2f);
        // Blinding black-powder fireball core.
        var fire = ParticleEffects.MuzzleFlash(at, Vector3.UnitY, ++seed, 1.35f * scale);
        engine.Presentation.EmitParticles(fire with
        {
            SignalId = "bomb.fireball",
            BurstCount = 22,
            MaxParticles = 22,
            LifetimeMinSeconds = .14f,
            LifetimeMaxSeconds = .38f,
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(24, 11, 2.5f, 1)), new(.45f, new(12, 3.2f, .45f, .9f)), new(1, new(2.5f, .35f, .06f, 0))
            },
            Motion = fire.Motion with { ConeDegrees = 165, ConeSpeedMin = 1.8f * scale, ConeSpeedMax = 7.5f * scale, Drag = 3.5f },
        });
        // Hot orange shrapnel sparks showering outward.
        var sparks = ParticleEffects.MuzzleSparks(at, Vector3.UnitY, ++seed, 1.1f * scale, 56);
        engine.Presentation.EmitParticles(sparks with
        {
            SignalId = "bomb.sparks",
            LifetimeMinSeconds = .28f,
            LifetimeMaxSeconds = .95f,
            Motion = sparks.Motion with { ConeDegrees = 145, ConeSpeedMin = 4.5f * scale, ConeSpeedMax = 16f * scale, StretchSeconds = .022f },
        });
        // Heavy dark-slate blast dust & debris plume.
        Color dust = Chaos.Voxels.ChaosVoxelPalette.ChipColor(blast.DominantMaterial);
        var cloud = ParticleEffects.Impact(at, Vector3.UnitY, ++seed, 0.85f * scale, dust);
        engine.Presentation.EmitParticles(cloud with
        {
            SignalId = "bomb.dust",
            BurstCount = 36,
            MaxParticles = 36,
            LifetimeMinSeconds = .65f,
            LifetimeMaxSeconds = 2.1f,
            Acceleration = new(0, 1.1f, 0),
            Motion = cloud.Motion with { ConeDegrees = 135, ConeSpeedMin = 2.2f * scale, ConeSpeedMax = 8.5f * scale, Drag = 2.2f, Wind = .35f, Turbulence = 1.1f },
        });
        var chips = ParticleEffects.Chips(at, Vector3.UnitY, ++seed, 0.055f * scale, 40, dust);
        engine.Presentation.EmitParticles(chips with
        {
            SignalId = "bomb.chips",
            LifetimeMinSeconds = .55f,
            LifetimeMaxSeconds = 1.75f,
            Motion = chips.Motion with { ConeDegrees = 125, ConeSpeedMin = 4.0f * scale, ConeSpeedMax = 13.5f * scale },
        });
        if (SmokeScale > 0)
            engine.PowderSmoke.Fire(at, Vector3.UnitY, 18f * scale * SmokeScale, 0.3f);

        blastLight = true;
        panLight = false;
        lamp = at + Vector3.UnitY * 0.45f;
        litUntil = double.NaN;
        engine.Graphics.UpdateLight(new(light, Flash(1)));
    }

    internal void Present(Transform hold, double seconds)
    {
        if (blastLight)
        {
            if (double.IsNaN(litUntil)) litUntil = seconds + FlashSeconds;
            float blastFade = Math.Clamp((float)(litUntil - seconds) / FlashSeconds, 0, 1);
            engine.Graphics.UpdateLight(new(light, Flash(blastFade * blastFade)));
            if (blastFade == 0) blastLight = false;
            return;
        }
        if (litGun is null) return;
        float fade = Math.Clamp((float)(litUntil - seconds) / FlashSeconds, 0, 1);
        Vector3 local = weapon switch
        {
            FieldItem.Pistol => RevolverShot.Gap,
            FieldItem.FlintPistol or FieldItem.FlintRifle => FlintlockShot.Pan,
            _ => CarbineShot.PinTop - .004f * Vector3.UnitY
        };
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
        bool revolver = weapon == FieldItem.Pistol;
        float size = weapon switch { FieldItem.Pistol => .133f, FieldItem.FlintPistol => .2f, FieldItem.FlintRifle => .32f, _ => .28f };
        var fire = ParticleEffects.MuzzleFlash(at, direction, ++seed, size);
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

    private LightRequest Flash(float brightness)
    {
        float power = blastLight ? 65f : panLight ? 2.5f : weapon switch { FieldItem.Pistol => .75f, FieldItem.FlintPistol => 3f, _ => 17 };
        float range = blastLight ? 24f : 8f;
        return new(5003, false, 0, new LightDescriptor(LightKind.Point, new(1, .48f, .14f), power * brightness,
            brightness > 0, lamp, Vector3.UnitY, true, range, 2, 0, 0, LightShadowIntent.Disabled));
    }

    internal void Shift(Vector3 delta)
    {
        engine.PowderSmoke.Shift(delta);
        engine.Presentation.ShiftParticles(delta);
        lamp += delta;
        Ball.Shift(delta);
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
