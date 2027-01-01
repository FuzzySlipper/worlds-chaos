using System.Numerics;
using Chaos.Residents;
using Chaos.Residents.Core;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using RustyWorlds.Playing;
using static Chaos.World.ChaosSpells;

namespace Chaos.World;

/// <summary>Only observes the cast, the flying shots and the actual unoccluded length of a channel.</summary>
internal sealed class SpellView(IEngineContext engine, BoxWorld boxes, ChaosWorld world) : IDisposable
{
    private DrawnPerson? mageLook;
    private Light? light;
    private bool lightOn;
    private Appearance? white, frost, flame, coals, violet, gold, amber;
    private ulong id, seed;
    private float time;
    private const ulong BodyId = 85000;
    private readonly record struct BurstLight(string Place, Vector3 At, float Radius, double Began);
    private readonly BurstLight[] bursts = new BurstLight[4];
    private int nextBurst;

    internal void Burst(in Burst burst) =>
        bursts[nextBurst++ % bursts.Length] = new(burst.Place, burst.At, burst.Of.With.Reach, world.Clock.Played);

    private void Open()
    {
        if (white is not null) return;
        white = boxes.Glow(new(5, 4.4f, 3.1f));
        frost = boxes.Glow(new(.025f, .87f, 2.7f));
        flame = boxes.Glow(new(2.7f, .38f, .016f));
        coals = boxes.Glow(new(.82f, .031f, .006f));
        violet = boxes.Glow(new(.7f, .09f, 2));
        gold = boxes.Glow(new(2.3f, 1.05f, .09f));
        amber = boxes.Glow(new(.86f, .33f, .06f));
    }

    internal void Draw(ref ulong fact, Vector3? channelPoint, Gaze gaze)
    {
        id = 85001;
        time = (float)world.Clock.Played;
        float brightness = 0;
        Vector3 lamp = default, tint = default;
        if (world.IsOnValley && world.Mage.Active && world.Roster.PresenceOf(world.Mage.Who) == Presence.Awake)
        {
            var mage = world.Roster.StandingOf(world.Mage.Who);
            ChaosPersonRenderer renderer = world.EnsurePersonRenderer();
            mageLook ??= PlacePeopleGenerator.Generate(
                world.EnsurePeopleCatalog().Catalog,
                new PlacePeopleSpec(
                    Place: "range-mage",
                    Seed: 42UL,
                    People: "celestial",
                    Allegiance: "celestial",
                    Named: [new PlaceResidentSpec("range-soldier-mage", "practitioner", Name: "Range Mage", Frame: "m", Working: "stars")]))[0];
            bool down = mage.Fate != Fate.Alive;
            PersonMove move = down ? PersonMove.Lie : world.Mage.Walking ? PersonMove.Walk : PersonMove.Stand;
            if (!renderer.Show(BodyId, mageLook, move, mage.Feet, down ? mage.Yaw + MathF.PI : mage.Yaw, world.Clock.Played))
                world.Range.DrawSoldier(boxes, ref fact, mage.Who, world);

            if (world.DoingOf(mage.Who) is { IsUnderWay: true, Attack: { Cast: not null } spell } doing)
            {
                Open();
                float charge = Math.Clamp(doing.Into / spell.WindUp, 0, 1);
                Vector3 forward = Facing.Forward(mage.Yaw);
                Vector3 palm = mage.Feet + Vector3.UnitY * (mage.Body.Height * spell.Starts) + forward * .45f;
                if (spell.Name == Shield) Ward(palm, forward, .25f + .75f * charge);
                else
                {
                    Seal(palm, forward, spell.Name, charge);
                    Orb(palm, forward, spell.Name, .42f + .58f * charge);
                }
                (lamp, tint, brightness) = (palm, Tint(spell.Name), .8f + charge * 2.4f);
            }
        }

        foreach (ref readonly Shot shot in world.Strikes.Shots)
        {
            if (shot.Attack.Cast is null || !world.Together(shot.Place, world.PlayerSpot.Place) || world.Spells.Stopped(shot.Attack)) continue;
            Open();
            Vector3 centre = world.Roster.InScene(shot.Place, shot.At);
            bool yours = shot.By == world.Player;
            // The glove motes carry the first handspan. Keep the projectile's
            // geometry and trail out of the camera as the shot leaves the eye.
            if (yours && shot.Gone < .72f) continue;
            Orb(centre, shot.Way, shot.Attack.Name, 1);
            var colour = shot.Attack.Name == Fireball ? flame : frost;
            for (int i = 0; i < 15; i++)
            {
                float behind = (i + 1) * .095f;
                if (shot.Gone < behind + (yours ? .72f : 0)) break;
                float radius = .07f * (1 - i / 16f);
                Vector3 point = centre - shot.Way * behind + Vector3.UnitY * (.033f * MathF.Sin(8 * behind + time * 18));
                Dot(point, radius, colour!);
            }
            (lamp, tint, brightness) = (centre, Tint(shot.Attack.Name), 6);
        }
        foreach (ref readonly KeptUp cast in world.Strikes.KeptUp)
        {
            if (!world.Together(cast.Place, world.PlayerSpot.Place) || world.TryDoingOf(cast.By)?.Of(cast.With.Hands).Is != DoingIs.Keeping) continue;
            Open();
            Vector3 start = world.Roster.InScene(cast.Place, cast.From);
            if (cast.With.Name == Shield)
            {
                Vector3 forward = Facing.Forward(world.Roster.StandingOf(cast.By).Yaw);
                if (cast.By == world.Player) Ward(gaze.Eyes + gaze.Forward, gaze.Forward, .55f, .44f);
                else Ward(start + forward * .53f, forward, 1);
            }
            else if (cast.With.Name == Beam)
            {
                Vector3 end = start + cast.Way * cast.Far;
                if (cast.Who is ActorId met && world.Spells.Blocked(met, cast.By))
                {
                    // The hit is against a person, but the visible beam should stop
                    // at the ward in front of them, before it crosses their face.
                    var defender = world.Roster.StandingOf(met);
                    Vector3 n = met == world.Player ? gaze.Forward : Facing.Forward(defender.Yaw);
                    Vector3 plane = met == world.Player ? gaze.Eyes + n :
                        defender.Feet + Vector3.UnitY * defender.Body.Height * .76f + n * .53f;
                    float toward = Vector3.Dot(cast.Way, n);
                    if (toward < -.01f)
                    {
                        float far = Math.Clamp(Vector3.Dot(plane - start, n) / toward, 0, cast.Far);
                        Vector3 contact = start + cast.Way * far - plane;
                        // A low shot can meet the body below the visible ring.
                        // Show that interception on its nearest rim.
                        float rim = met == world.Player ? .49f : .91f;
                        end = plane + contact * (rim / Math.Max(rim, contact.Length()));
                        Dot(end, .044f, gold!);
                    }
                }
                if (cast.By == world.Player)
                {
                    // Preserve the actual contact and turn limit, but join the ray
                    // to the palms instead of drawing through the eye.
                    if (cast.Far <= .62f) continue;
                    start = channelPoint ?? start + cast.Way * .5f - Vector3.UnitY * .1f;
                }
                else if (cast.Far > .5f) Seal(start + cast.Way * .45f, cast.Way, Beam, 1);
                Vector3 line = end - start;
                if (line.LengthSquared() > .0001f) Ray(start, Vector3.Normalize(line), line.Length());
            }
            (lamp, tint, brightness) = (start + .38f * cast.Way, Tint(cast.With.Name), 1.35f);
        }
        // A brief expanding shell reads even when the impact itself is below
        // the camera. The bomb presentation supplies debris, smoke and sound.
        foreach (ref readonly var burst in bursts.AsSpan())
        {
            float age = (float)(world.Clock.Played - burst.Began);
            if (burst.Radius <= 0 || age is < 0 or >= .48f || !world.Together(burst.Place, world.PlayerSpot.Place)) continue;
            Open();
            Vector3 at = world.Roster.InScene(burst.Place, burst.At);
            BurstSparks(at, burst.Radius, age);
            (lamp, tint, brightness) = (at, Tint(Fireball), 18 * MathF.Max(0, 1 - age * 3));
        }
        if (brightness > 0 || lightOn)
        {
            LightRequest request = new(5031, false, 0, new LightDescriptor(LightKind.Point, tint, brightness,
                brightness > 0, lamp, default, true, 4, 2, 0, 0, LightShadowIntent.Disabled));
            if (light is null) light = engine.Graphics.CreateLight(request);
            else engine.Graphics.UpdateLight(new(light, request));
            lightOn = brightness > 0;
        }
    }

    private static Vector3 Tint(string name) => name switch
    {
        Fireball => new(1, .22f, .04f), Beam => new(.5f, .19f, 1),
        Shield => new(1, .55f, .12f), _ => new(.12f, .7f, 1)
    };

    private static Vector3 Right(Vector3 normal) =>
        Math.Abs(normal.Y) > .98f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(normal, Vector3.UnitY));

    // The seal hangs in front of the chest. Its outline still reads during
    // the earliest, dimmest part of the cast, before the moving core fills it.
    private void Seal(Vector3 at, Vector3 normal, string name, float charge)
    {
        var side = Right(normal);
        var up = Vector3.Cross(side, normal);
        var rim = name == Fireball ? flame! : name == Beam ? violet! : frost!;
        int points = name == Bolt ? 4 : name == Beam ? 3 : 8;
        float r = .26f + charge * .14f;
        float turn = name == Bolt ? 0 : time * (name == Beam ? 1.5f : -.75f);
        Vector3 Point(float a, float radius) => at + radius * (side * MathF.Cos(a) + up * MathF.Sin(a));
        for (int i = 0; i < points; i++)
        {
            float a = i * MathF.Tau / points + turn;
            float b = a + MathF.Tau / points;
            Stroke(Point(a, r), Point(b, r), .016f, rim);
            Stroke(Point(a, r * .89f), Point(a, r * 1.13f), .024f, rim);
            Dot(Point(a, r), .032f, white!);
            if (name == Beam) Stroke(Point(-a, r * .77f), Point(-b, r * .77f), .014f, rim);
        }
    }

    private void Orb(Vector3 at, Vector3 forward, string name, float size)
    {
        Vector3 side = Right(forward), up = Vector3.Cross(side, forward);
        float r = (name == Fireball ? .21f : .13f) * size;
        Appearance rim = name == Fireball ? flame! : name == Beam ? violet! : frost!;
        Dot(at, .84f * r, name == Fireball ? flame! : white!);
        for (int i = 0; i < 24; i++)
        {
            float phase = time * (i % 2 == 0 ? 3.3f : -4.1f) + i * 2.4f;
            Vector3 off = side * MathF.Cos(phase) + up * MathF.Sin(phase);
            float depth = MathF.Cos(i * 1.63f + time * 4);
            if (name == Fireball)
            {
                float life = (time * 1.8f + i / 24f) % 1;
                Dot(at + r * (off * (.73f + .17f * depth) + up * life * life * 1.7f + forward * depth * .54f),
                    r * (.56f - .46f * life), life > .41f ? coals! : rim);
                if (i % 2 == 0)
                {
                    Vector3 ember = at + r * (off * (1 + 1.25f * life) + up * life * 1.6f);
                    Stroke(ember, ember + up * r * .24f, r * .075f, flame!);
                }
            }
            else Dot(at + r * (off * 1.23f + forward * depth * .58f), r * .23f, rim);
        }
        if (name == Bolt)
            for (int i = 0; i < 4; i++)
            {
                Vector3 offset = (i < 2 ? side : up) * (i % 2 == 0 ? r : -r);
                Stroke(at + offset, at + offset * 2.35f, .019f * size, frost!);
            }
        if (name == Beam)
            for (int i = -1; i <= 1; i++)
                Stroke(at + side * (.11f * i) - up * .32f * size, at + side * (.11f * i) + up * .32f * size, .026f, violet!);
    }

    private void Ray(Vector3 at, Vector3 way, float far)
    {
        if (far <= .01f) return;
        Vector3 side = Right(way), up = Vector3.Cross(side, way);
        Stroke(at, at + way * far, .031f, white!);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 last = at;
            int steps = Math.Max(4, (int)MathF.Ceiling(far * 6));
            for (int i = 1; i <= steps; i++)
            {
                float u = (float)i / steps, phase = u * far * 4 - 15 * time;
                Vector3 point = at + way * (far * u) + sign * .098f * MathF.Sin(MathF.PI * u) *
                    (side * MathF.Cos(phase) + up * MathF.Sin(phase));
                Stroke(last, point, .021f, violet!);
                last = point;
            }
        }
    }

    private void BurstSparks(Vector3 at, float radius, float age)
    {
        float fade = 1 - age / .48f;
        for (int i = 0; i < 56; i++)
        {
            float a = i * 2.39996f;
            var horizontal = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            float height = .15f + (i % 13) * .065f; // direction cosine from .15 through .93
            Vector3 dir = horizontal * MathF.Sqrt(1 - height * height) + Vector3.UnitY * height;
            float r = radius * (1 - fade * fade * fade) * (.7f + .05f * (i % 9));
            Vector3 spark = at + r * dir - Vector3.UnitY * (4.9f * age * age);
            Stroke(spark - dir * (.18f * fade), spark, (.028f + .018f * (i % 3)) * fade,
                i % 3 == 0 ? gold! : fade > .55f ? flame! : coals!);
        }
    }

    private void Ward(Vector3 at, Vector3 normal, float size, float stroke = 1)
    {
        Vector3 side = Right(normal);
        Vector3 up = Vector3.Cross(side, normal);
        Vector3 Point(float angle, float r) => at + size * (r * (side * MathF.Cos(angle) + up * MathF.Sin(angle))
            + normal * (.22f * (1 - r)));
        for (int i = 0; i < 48; i++)
        {
            float a = i * MathF.Tau / 48, b = (i + 1) * MathF.Tau / 48;
            Stroke(Point(a, .92f), Point(b, .92f), .033f * stroke, gold!);
            if (i % 4 != 3) Stroke(Point(a + time * .4f, .79f), Point(b + time * .4f, .79f), .019f * stroke, amber!);
            if (i % 6 != 0) continue;
            Stroke(Point(a, .92f), Point(a, .68f), .035f * stroke, gold!);
            Stroke(Point(a, .68f), Point(a + MathF.PI / 4, .68f), .020f * stroke, amber!);
            Dot(Point(a, .92f), .064f * stroke, white!);
        }
    }

    private void Dot(Vector3 at, float size, Appearance look) =>
        boxes.Draw(id++, look, new Transform(at, Quaternion.CreateFromYawPitchRoll(time * 4, time * 2, .72f), new(size)));

    private void Stroke(Vector3 a, Vector3 b, float size, Appearance look)
    {
        Vector3 dir = b - a;
        float length = dir.Length();
        if (length < .0001f) return;
        dir /= length;
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(dir.X, dir.Z), -MathF.Asin(Math.Clamp(dir.Y, -1, 1)), 0);
        boxes.Draw(id++, look, new Transform((a + b) / 2, turn, new(size, size, length)));
    }

    internal void Impact(Vector3 point, Vector3 way)
    {
        var sparks = ParticleEffects.MuzzleSparks(point, -way, ++seed, .16f, 24);
        engine.Presentation.EmitParticles(sparks with
        {
            SignalId = "spell.bolt",
            ColorCurve = new PresentationParticleColorKey[]
            {
                new(0, new(3, 9, 14, 1)), new(.52f, new(.2f, 3, 8, .8f)), new(1, new(.1f, .5f, 3, 0))
            }
        });
    }

    public void Dispose()
    {
        light?.Dispose();
    }
}
