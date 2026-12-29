using System.Numerics;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>A short afterimage of the flight that already happened. Only
/// the simulation decides where to end the streak and what broke.</summary>
internal sealed class BallEffects(IEngineContext engine)
{
    private static readonly PresentationParticleColorKey[] Glint =
        [new(0, new(9, 6, 3, .95f)), new(.45f, new(5, 3.1f, 1.4f, .6f)), new(1, new(1, .62f, .29f, 0))];
    private ulong seed = 40_000;
    private Vector3? last;
    private (Vector3 Head, Vector3 Way, float Flown)? pending;
    internal Vector3? TrailStart { get; private set; }
    internal int Impacts { get; private set; }

    internal void Begin()
    {
        last = TrailStart = null;
        pending = null;
    }

    internal void Muzzle(Vector3 point) => last ??= point;

    internal void Shift(Vector3 delta)
    {
        last += delta;
        TrailStart += delta;
        if (pending is { } flight) pending = (flight.Head + delta, flight.Way, flight.Flown);
    }

    // Multiple steps, even the whole shot, may precede the pose that
    // supplies the muzzle. Draw once from the last visible position.
    internal void Fly(Vector3 head, Vector3 way, float flown) => pending = (head, way, flown);

    internal void Present()
    {
        if (pending is not { } flight) return;
        pending = null;
        var (head, way, flown) = flight;
        Vector3 start = last ?? head - way * Math.Max(0, flown - .8f);
        Vector3 segment = head - start;
        float distance = segment.Length();
        if (distance < .15f || distance > flown + .1f || Vector3.Dot(segment, way) <= 0) return;

        // Converge from the model's muzzle to the actual crosshair ray.
        // The spark follows the travelled segment, never overshooting cover.
        float length = MathF.Min(distance, 9);
        Vector3 direction = segment / distance;
        const float life = .042f;
        float speed = length / life;
        var spark = ParticleEffects.MuzzleSparks(start, direction, ++seed, .1f, 1);
        float width = Math.Clamp(.007f + flown * .00085f, .01f, .041f);
        engine.Presentation.EmitParticles(spark with
        {
            SignalId = "powder.glint", LifetimeMinSeconds = life, LifetimeMaxSeconds = life,
            Acceleration = default, HasCollision = false, MeetsWorld = false, Collision = default,
            ColorCurve = Glint,
            SizeCurve = new PresentationParticleScalarKey[] { new(0, width), new(.55f, width * .75f), new(1, 0) },
            Motion = new()
            {
                ConeDirection = direction, ConeSpeedMin = speed, ConeSpeedMax = speed,
                Facing = PresentationParticleFacing.Velocity, StretchSeconds = .0075f
            }
        });
        TrailStart = start;
        last = head;
    }

    /// <summary>Draws one independent streaking shot glint for a multi-pellet grapeshot burst without sharing <see cref="last"/>.</summary>
    internal void PelletStreak(Vector3 start, Vector3 end)
    {
        Vector3 segment = end - start;
        float distance = segment.Length();
        if (distance < 0.15f) return;
        float length = MathF.Min(distance, 7.5f);
        Vector3 direction = segment / distance;
        const float life = 0.048f;
        float speed = length / life;
        var spark = ParticleEffects.MuzzleSparks(start, direction, ++seed, 0.12f, 1);
        engine.Presentation.EmitParticles(spark with
        {
            SignalId = "cannon.grape-glint",
            LifetimeMinSeconds = life,
            LifetimeMaxSeconds = life,
            Acceleration = default,
            HasCollision = false,
            MeetsWorld = false,
            Collision = default,
            ColorCurve = Glint,
            SizeCurve = new PresentationParticleScalarKey[] { new(0, 0.022f), new(.55f, 0.016f), new(1, 0) },
            Motion = new()
            {
                ConeDirection = direction,
                ConeSpeedMin = speed,
                ConeSpeedMax = speed,
                Facing = PresentationParticleFacing.Velocity,
                StretchSeconds = 0.009f,
            },
        });
    }

    internal void Impact(in BallHit hit)
    {
        Impacts++;
        float weight = MathF.Sqrt(hit.Force);
        if (hit.Material == ShotMaterial.Water)
        {
            engine.Presentation.EmitParticles(ParticleEffects.Splash(hit.At, ++seed, .38f * weight, 48));
            return;
        }
        bool timber = hit.Material == ShotMaterial.Wood;
        bool hard = hit.Material is ShotMaterial.Masonry or ShotMaterial.Iron;
        Vector3 front = hit.At + hit.Normal * .035f;
        if (hard)
        {
            Vector3 reflection = Vector3.Reflect(hit.Way, hit.Normal);
            engine.Presentation.EmitParticles(ParticleEffects.Sparks(front, reflection, ++seed,
                hit.Material == ShotMaterial.Iron ? 23u : 7u, 7f * weight));
        }
        Color dust = hit.Material switch
        {
            ShotMaterial.Wood => new(.68f, .39f, .16f, .76f),
            ShotMaterial.Plaster => new(.88f, .80f, .64f, .84f),
            ShotMaterial.Glass => new(.66f, .82f, .93f, .3f),
            _ => hit.Color
        };
        Color chipColor = hit.Color;
        float scale = weight * (hit.Split ? 1.4f : 1);
        Burst(front, hit.Normal, scale);
        if (hit.ExitDistance > 0)
            Burst(hit.At + hit.Way * (hit.ExitDistance + .035f), hit.Way, scale * 1.14f);

        void Burst(Vector3 start, Vector3 direction, float size)
        {
            float width = (hard ? .125f : .19f) * size;
            var cloud = ParticleEffects.Impact(start, direction, ++seed, width, dust);
            engine.Presentation.EmitParticles(cloud with
            {
                SignalId = "powder.impact", BurstCount = 15, MaxParticles = 15,
                LifetimeMinSeconds = .19f, LifetimeMaxSeconds = .64f,
                Motion = cloud.Motion with { ConeDegrees = 54, ConeSpeedMin = size, ConeSpeedMax = size * 5.8f },
            });
            var chips = ParticleEffects.Chips(start, direction, ++seed, (timber ? .036f : .022f) * size,
                timber ? 32u : hard ? 11u : 23u, chipColor);
            engine.Presentation.EmitParticles(chips with
            {
                SignalId = "powder.chips", LifetimeMinSeconds = .36f, LifetimeMaxSeconds = 1.15f,
                Motion = chips.Motion with { ConeDegrees = 63, ConeSpeedMin = 1.8f * size, ConeSpeedMax = 10 * size }
            });
        }
    }
}
