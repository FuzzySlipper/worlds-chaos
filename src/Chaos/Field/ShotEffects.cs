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
    /// <summary>The hands on the gun, when they are a model of their own.</summary>
    internal AnimationInstance? Gloves { get; set; }
    private Vector3 lamp;
    private double litUntil;
    private ulong seed;
    internal BallEffects Ball { get; }
    internal float SmokeScale { get; set; } = 1;
    private FieldItem weapon;
    private bool panLight;
    private bool blastLight;
    private bool cannonLight;
    private float FlashSeconds => cannonLight ? .38f : blastLight ? .34f : panLight ? .107f : weapon == FieldItem.Pistol ? .073f : .105f;

    internal ShotEffects(IEngineContext engine)
    {
        this.engine = engine;
        Ball = new BallEffects(engine);
        engine.PowderSmoke.SetLook(new(new(.76f, .81f, .87f), .42f, 1, false));
        light = engine.Graphics.CreateLight(Flash(0));
    }

    // The same lens conversion joins casting motes to a channel and the
    // muzzle to its flash. The renderer uses a separate lens for the hands.
    internal static Vector3 ToWorld(Vector3 p, Vector3 forward, float fov, float handFov = VerticalFieldOfView)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        float lens = MathF.Tan(fov * MathF.PI / 360) / MathF.Tan(handFov * MathF.PI / 360);
        return (right * p.X + up * p.Y) * lens - forward * p.Z;
    }

    // Fire from the unrecoiled pose. Convert the model lens to the world
    // lens before letting smoke and sparks travel independently of the gun.
    internal static (Vector3 At, Vector3 Direction, Vector3 Vent, Vector3 Across) Barrel(Transform hold, Vector3 eyes,
        Vector3 forward, float fov, FieldItem item, float handFov = VerticalFieldOfView)
    {
        Vector3 World(Vector3 p) => ToWorld(p, forward, fov, handFov);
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
        var (_, forward, vent, across) = Barrel(carry, eyes, player.Forward, player.ViewFov, weapon, player.HandFov);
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
        var (muzzle, direction, vent, across) = Barrel(carry, eyes, player.Forward, player.ViewFov, item, player.HandFov);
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
        cannonLight = false;
        panLight = false;
        lamp = at + Vector3.UnitY * 0.45f;
        litUntil = double.NaN;
        engine.Graphics.UpdateLight(new(light, Flash(1)));
    }

    internal void CannonVent(Chaos.World.CannonVentEvent vent)
    {
        var jet = ParticleEffects.MuzzleFlash(vent.VentLocal, vent.VentUp, ++seed, 0.24f);
        engine.Presentation.EmitParticles(jet with
        {
            SignalId = "cannon.vent-flash",
            BurstCount = 10,
            MaxParticles = 10,
            LifetimeMinSeconds = 0.05f,
            LifetimeMaxSeconds = 0.13f,
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(20, 9, 1.4f, 1)), new(.5f, new(10, 2.2f, .25f, .85f)), new(1, new(2.5f, .25f, .02f, 0))
            },
            Motion = jet.Motion with { ConeDegrees = 24, ConeSpeedMin = 1.6f, ConeSpeedMax = 5.4f },
        });
        var sparks = ParticleEffects.MuzzleSparks(vent.VentLocal, vent.VentUp, ++seed, 0.34f, 18);
        engine.Presentation.EmitParticles(sparks with
        {
            SignalId = "cannon.vent-sparks",
            LifetimeMinSeconds = 0.12f,
            LifetimeMaxSeconds = 0.38f,
            Motion = sparks.Motion with { ConeDegrees = 34, ConeSpeedMin = 2.0f, ConeSpeedMax = 7.2f, StretchSeconds = 0.015f },
        });
        var wisp = ParticleEffects.Impact(vent.VentLocal, vent.VentUp, ++seed, 0.18f, new(.76f, .78f, .82f, .44f));
        engine.Presentation.EmitParticles(wisp with
        {
            SignalId = "cannon.vent-smoke",
            BurstCount = 8,
            MaxParticles = 8,
            LifetimeMinSeconds = 0.55f,
            LifetimeMaxSeconds = 1.35f,
            Acceleration = new(0, 1.4f, 0),
            Motion = wisp.Motion with { ConeDegrees = 26, ConeSpeedMin = 0.8f, ConeSpeedMax = 2.6f, Drag = 2.4f, Wind = 0.3f },
        });
    }

    internal void CannonFire(Chaos.World.CannonFireEvent fire)
    {
        bool grape = fire.Ammo == Chaos.World.CannonAmmoKind.Grapeshot;
        float size = grape ? 1.15f : 1.45f;

        // Dense billowing volumetric black-powder cloud from the bore + rising jet from the breech vent.
        if (SmokeScale > 0)
        {
            float muzzleHeight = MathF.Max(0.2f, fire.MuzzleLocal.Y - fire.CarriageFloorLocal.Y);
            engine.PowderSmoke.Fire(fire.MuzzleLocal, fire.MuzzleDir, (grape ? 24f : 32f) * SmokeScale, muzzleHeight);
            engine.PowderSmoke.Fire(fire.VentLocal, fire.VentUp, 5.5f * SmokeScale, muzzleHeight + 0.35f);
        }

        // Fierce orange-white cannon fireball shooting forward out of the muzzle.
        var flash = ParticleEffects.MuzzleFlash(fire.MuzzleLocal + fire.MuzzleDir * 0.14f, fire.MuzzleDir, ++seed, size * 1.2f);
        engine.Presentation.EmitParticles(flash with
        {
            SignalId = "cannon.muzzle-fire",
            BurstCount = 28,
            MaxParticles = 28,
            LifetimeMinSeconds = 0.14f,
            LifetimeMaxSeconds = 0.36f,
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(30, 14, 3.2f, 1)), new(.45f, new(16, 4.2f, .5f, .94f)), new(1, new(3.2f, .38f, .05f, 0))
            },
            Motion = flash.Motion with
            {
                ConeDegrees = grape ? 32f : 22f,
                ConeSpeedMin = 5.5f,
                ConeSpeedMax = 20f,
                Drag = 3.0f,
                SizeSpread = 0.72f,
            },
        });

        // Hot burning black-powder grains & fiery embers showering forward.
        var embers = ParticleEffects.MuzzleSparks(fire.MuzzleLocal, fire.MuzzleDir, ++seed, 1.05f * size, grape ? 72u : 56u);
        engine.Presentation.EmitParticles(embers with
        {
            SignalId = "cannon.muzzle-sparks",
            LifetimeMinSeconds = 0.22f,
            LifetimeMaxSeconds = 0.82f,
            Motion = embers.Motion with
            {
                ConeDegrees = grape ? 34f : 24f,
                ConeSpeedMin = 7.5f,
                ConeSpeedMax = 24f,
                StretchSeconds = 0.024f,
            },
        });

        // Heavy rolling muzzle smoke collar & deck concussion dust under the barrel mouth.
        var collar = ParticleEffects.Impact(fire.MuzzleLocal, fire.MuzzleDir, ++seed, 0.72f, new(.74f, .76f, .80f, .52f));
        engine.Presentation.EmitParticles(collar with
        {
            SignalId = "cannon.muzzle-smoke",
            BurstCount = 26,
            MaxParticles = 26,
            LifetimeMinSeconds = 0.9f,
            LifetimeMaxSeconds = 2.6f,
            Acceleration = new(0, 0.95f, 0),
            Motion = collar.Motion with { ConeDegrees = 48, ConeSpeedMin = 2.4f, ConeSpeedMax = 10.5f, Drag = 2.1f, Wind = 0.35f, Turbulence = 0.9f },
        });
        Vector3 underMuzzle = new(fire.MuzzleLocal.X, fire.CarriageFloorLocal.Y + 0.08f, fire.MuzzleLocal.Z);
        var dust = ParticleEffects.Impact(underMuzzle, Vector3.UnitY, ++seed, 0.55f, new(.62f, .57f, .48f, .44f));
        engine.Presentation.EmitParticles(dust with
        {
            SignalId = "cannon.concussion",
            BurstCount = 16,
            MaxParticles = 16,
            LifetimeMinSeconds = 0.45f,
            LifetimeMaxSeconds = 1.25f,
            Motion = dust.Motion with { ConeDegrees = 82, ConeSpeedMin = 2.0f, ConeSpeedMax = 6.5f, Drag = 2.8f },
        });

        cannonLight = true;
        blastLight = false;
        panLight = false;
        lamp = fire.MuzzleLocal + fire.MuzzleDir * 0.45f;
        litUntil = double.NaN;
        engine.Graphics.UpdateLight(new(light, Flash(1)));
    }

    internal void CannonTrail(Vector3 at, Vector3 backDir, bool isShell)
    {
        var puff = ParticleEffects.Impact(at, backDir, ++seed, isShell ? 0.16f : 0.13f,
            isShell ? new(.68f, .64f, .58f, .42f) : new(.76f, .79f, .83f, .34f));
        engine.Presentation.EmitParticles(puff with
        {
            SignalId = isShell ? "cannon.shell-trail" : "cannon.round-trail",
            BurstCount = 2,
            MaxParticles = 120,
            LifetimeMinSeconds = 0.35f,
            LifetimeMaxSeconds = 0.95f,
            Acceleration = new(0, 0.55f, 0),
            Motion = puff.Motion with { ConeDegrees = 28, ConeSpeedMin = 0.25f, ConeSpeedMax = 1.1f, Drag = 2.6f, Wind = 0.22f },
        });
    }

    internal void CannonImpact(Chaos.World.CannonProjectileImpact impact)
    {
        Vector3 front = impact.LocalPos + impact.Normal * 0.08f;
        float scale = impact.Bounced ? 1.05f : 1.35f;
        bool hard = impact.Material is Chaos.Voxels.ShotMaterial.Masonry or Chaos.Voxels.ShotMaterial.Iron;
        if (hard || impact.Bounced)
        {
            Vector3 bounceDir = Vector3.Normalize(Vector3.Reflect(impact.Velocity, impact.Normal));
            engine.Presentation.EmitParticles(ParticleEffects.Sparks(front, bounceDir, ++seed,
                impact.Material == Chaos.Voxels.ShotMaterial.Iron ? 34u : 18u, 11f * scale));
        }

        var cloud = ParticleEffects.Impact(front, impact.Normal, ++seed, 0.62f * scale, impact.Color);
        engine.Presentation.EmitParticles(cloud with
        {
            SignalId = "cannon.impact-dust",
            BurstCount = 26,
            MaxParticles = 26,
            LifetimeMinSeconds = 0.48f,
            LifetimeMaxSeconds = 1.65f,
            Acceleration = new(0, 0.85f, 0),
            Motion = cloud.Motion with { ConeDegrees = 72, ConeSpeedMin = 2.2f * scale, ConeSpeedMax = 8.5f * scale, Drag = 2.2f, Wind = 0.28f },
        });

        var chips = ParticleEffects.Chips(front, impact.Normal, ++seed, 0.052f * scale, 34, impact.Color);
        engine.Presentation.EmitParticles(chips with
        {
            SignalId = "cannon.impact-chips",
            LifetimeMinSeconds = 0.45f,
            LifetimeMaxSeconds = 1.55f,
            Motion = chips.Motion with { ConeDegrees = 78, ConeSpeedMin = 3.5f * scale, ConeSpeedMax = 12.5f * scale },
        });
    }

    internal void CannonDeckThump(Vector3 at, float scale)
    {
        var puff = ParticleEffects.Impact(at + Vector3.UnitY * 0.06f, Vector3.UnitY, ++seed, 0.28f * scale, new(.58f, .54f, .46f, .35f));
        engine.Presentation.EmitParticles(puff with
        {
            SignalId = "cannon.deck-thump",
            BurstCount = 10,
            MaxParticles = 10,
            LifetimeMinSeconds = 0.30f,
            LifetimeMaxSeconds = 0.78f,
            Motion = puff.Motion with { ConeDegrees = 85, ConeSpeedMin = 0.8f, ConeSpeedMax = 2.8f, Drag = 3.2f },
        });
    }

    internal void Present(Transform hold, double seconds)
    {
        if (blastLight || cannonLight)
        {
            if (double.IsNaN(litUntil)) litUntil = seconds + FlashSeconds;
            float blastFade = Math.Clamp((float)(litUntil - seconds) / FlashSeconds, 0, 1);
            engine.Graphics.UpdateLight(new(light, Flash(blastFade * blastFade)));
            if (blastFade == 0)
            {
                blastLight = false;
                cannonLight = false;
            }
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
        if (Gloves is not null) engine.Animation.SetInstanceParameter(new(Gloves, new Vector4(hotSpot, brightness)));
    }

    /// <summary>The gun last lit is no longer drawn.</summary>
    internal void Forget() => (litGun, Gloves) = (null, null);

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
        float power = cannonLight ? 115f : blastLight ? 65f : panLight ? 2.5f : weapon switch { FieldItem.Pistol => .75f, FieldItem.FlintPistol => 3f, _ => 17 };
        float range = cannonLight ? 36f : blastLight ? 24f : 8f;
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
