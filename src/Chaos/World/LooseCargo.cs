using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Chaos.World;

/// <summary>Saved in valley metres, independent of the current streaming origin.</summary>
internal readonly record struct CaseState(Vector3 Centre, Quaternion Rotation, Vector3 Velocity = default, Vector3 Spin = default, float Damage = 0);

/// <summary>Loose trade cases on the Northbank wharf and short-lived chunks
/// knocked out of the landscape. Dynamics owns motion and collision.</summary>
internal sealed class LooseCargo : IDisposable
{
    private const int Limit = 32;
    private const ulong FirstKey = 510_000;
    private const float SplitAt = 2;
    private const int Depot = 3;
    private const float CaseMass = 4.5f;
    private readonly IDynamicsService dynamics;
    private readonly SpatialSession session;
    private readonly ChaosLand land;
    private readonly CaseState[] cases;
    private readonly DynamicsBody[] bodies = new DynamicsBody[Limit];
    private readonly DynamicsBodyFact[] facts = new DynamicsBodyFact[Limit];
    private readonly Piece[] pieces = new Piece[Limit];
    private DynamicsWorld? physics;
    private int count;

    private record struct Piece(int Case, Transform Pose, Vector3 Half, Color Color, float Life);

    internal LooseCargo(IEngineContext engine, SpatialSession session, ChaosLand land, CaseState[]? saved)
    {
        dynamics = engine.Dynamics;
        this.session = session;
        this.land = land;
        cases = OnWharf();
        // Older saves have only the three quay cases.
        if (saved is not null) saved.AsSpan(0, Math.Min(cases.Length, saved.Length)).CopyTo(cases);
    }

    internal int Count => count;
    internal Vector3 StandingPoint => Wharf(new(-9.75f, 0, -8.04f));
    internal Vector3 ShootingPoint => Wharf(new(-9.75f, 0, -3.25f));
    internal Vector3 DepotStand => Wharf(new(4.375f, 0, -2.125f));
    internal Vector3 DepotTarget => Wharf(new(9, .28f, -2.125f));
    internal Vector3 Target => Wharf(new(-9.75f, 1.52f, -9.53f));

    private Vector3 Wharf(Vector3 offset) =>
        new Vector3((float)land.Northbank.X, (float)land.Northbank.Elevation, (float)land.Northbank.Z)
        + ChaosStructures.RotateQuarter(offset, land.NorthbankQuarterTurns);

    private CaseState[] OnWharf()
    {
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -land.NorthbankQuarterTurns * MathF.PI / 2);
        return [new(Target, turn), new(Wharf(new(-10.47f, 1.52f, -10.28f)), turn),
            new(Wharf(new(-9.02f, 1.52f, -10.28f)), turn),
            new(DepotTarget, turn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2))];
    }

    internal CaseState[] Save() => (CaseState[])cases.Clone();

    internal void ResetWharf(bool depot = false)
    {
        for (int i = count - 1; i >= 0; i--)
            if (pieces[i].Case >= 0 && (pieces[i].Case == Depot) == depot) Remove(i);
        var start = OnWharf();
        for (int i = 0; i < cases.Length; i++)
            if ((i == Depot) == depot) cases[i] = start[i];
    }

    internal void Rebase(WorldOriginCommitReceipt moved)
    {
        if (physics is null) return;
        dynamics.RebaseWorldOrigin(new(physics, session, moved));
        for (int i = 0; i < count; i++)
        {
            Transform t = pieces[i].Pose;
            pieces[i].Pose = t with { Translation = t.Translation + moved.LocalDelta };
        }
    }

    private void Add(int cargo, Vector3 centre, Quaternion rotation, Vector3 half, Color color, Vector3 speed, Vector3 spin)
    {
        if (physics is null)
        {
            physics = dynamics.CreateWorld(new DynamicsWorldConfig(new(0, -9.81f, 0)));
            dynamics.BindWorldCollision(new(physics, session));
        }
        if (count == Limit)
        {
            int oldest = -1;
            for (int i = 0; i < count; i++)
                if (pieces[i].Case < 0 && (oldest < 0 || pieces[i].Life < pieces[oldest].Life)) oldest = i;
            if (oldest < 0) return;
            Remove(oldest);
        }
        bool chip = cargo < 0;
        Transform pose = new(centre, rotation, Vector3.One);
        DynamicsBodyProperties properties = new(chip ? .18f : CaseMass, default, speed, spin, default,
            .08f, .45f, 1, .58f, chip ? .32f : .18f, uint.MaxValue, uint.MaxValue, true, false, true);
        bodies[count] = dynamics.CreateCuboidBody(new(physics, new(pose, half, properties)));
        pieces[count++] = new(cargo, pose, half, color, 4);
    }

    private void Remove(int index)
    {
        bodies[index].Dispose();
        count--;
        bodies[index] = bodies[count];
        bodies[count] = null!;
        pieces[index] = pieces[count];
    }

    internal void Step(float seconds, Vector3 viewer, Vector3 origin, ChaosVoxelCountry? country)
    {
        // Only simulate where the walkable voxel ring supplies a floor.
        // The last poses of distant cargo stay in valley coordinates.
        bool Ready(Vector3 point)
        {
            if (country is null) return false;
            float distance = Vector3.DistanceSquared(point, viewer);
            return distance < 8 * 8 || distance <= ChaosGround.CubeStretchRadius * ChaosGround.CubeStretchRadius
                && country.NearRing.CollidersReadyAround(point.X + origin.X, point.Z + origin.Z, 1);
        }
        int present = 0;
        for (int i = count - 1; i >= 0; i--)
        {
            ref Piece piece = ref pieces[i];
            if (!Ready(piece.Pose.Translation) ||
                (piece.Case < 0 && (piece.Life -= seconds) <= 0))
                Remove(i);
            else if (piece.Case >= 0) present |= 1 << piece.Case;
        }
        if (country is null) return;
        for (int i = 0; i < cases.Length; i++)
        {
            var c = cases[i];
            if (c.Damage < SplitAt && (present & (1 << i)) == 0 && Ready(c.Centre - origin))
                Add(i, c.Centre - origin, c.Rotation, WharfCase.Half, default, c.Velocity, c.Spin);
        }
        if (count == 0) return;
        dynamics.BindWorldCollision(new(physics!, session));
        dynamics.StepAndRead(new(physics!, seconds, 1, default, bodies.AsMemory(0, count)), facts.AsMemory(0, count));
        for (int i = 0; i < count; i++)
        {
            ref Piece piece = ref pieces[i];
            var state = facts[i].Readout;
            piece.Pose = state.Transform;
            if (piece.Case >= 0)
                cases[piece.Case] = new(state.Transform.Translation + origin, state.Transform.Rotation,
                    state.LinearVelocity, state.AngularVelocity, cases[piece.Case].Damage);
        }
    }

    internal static bool IsCase(ulong key) => key >= FirstKey && key <= FirstKey + Depot;

    // Strikes asks for this step's bounds on every segment. Keep flying
    // fragments out of the list so they cannot intercept the next shot.
    internal void CollectBreakables(Vector3 at, float reach, List<Breakable> into)
    {
        for (int i = 0; i < count; i++)
        {
            var part = pieces[i];
            if (part.Case < 0) continue;
            Vector3 centre = part.Pose.Translation;
            if (Vector3.DistanceSquared(centre, at) > (reach + .5f) * (reach + .5f)) continue;
            var turn = part.Pose.Rotation;
            Vector3 half = Vector3.Abs(Vector3.Transform(Vector3.UnitX, turn)) * part.Half.X
                + Vector3.Abs(Vector3.Transform(Vector3.UnitY, turn)) * part.Half.Y
                + Vector3.Abs(Vector3.Transform(Vector3.UnitZ, turn)) * part.Half.Z;
            into.Add(new(FirstKey + (ulong)part.Case, centre - half, centre + half));
        }
    }

    internal bool Shoot(ulong key, Vector3 point, Vector3 impulse, float damage)
    {
        int index = (int)(key - FirstKey);
        for (int i = 0; i < count; i++)
        {
            var part = pieces[i];
            if (part.Case != index) continue;
            Push(i, point, impulse);
            var hit = cases[index] with { Damage = cases[index].Damage + damage };
            cases[index] = hit;
            if (hit.Damage < SplitAt) return false;

            Remove(i);
            // Turn the slats into short-lived physical pieces. Their initial
            // motion includes the translation and rotation of the struck case.
            for (int plank = 0; plank < 6; plank++)
            {
                Vector3 offset = Vector3.Transform(new Vector3((plank % 3 - 1) * .18f, 0, plank < 3 ? -.16f : .16f), hit.Rotation);
                var speed = hit.Velocity + Vector3.Cross(hit.Spin, offset) + offset * 6 + Vector3.UnitY * (1.5f + .4f * (plank % 3));
                Add(-1, part.Pose.Translation + offset, hit.Rotation, new(.069f, .21f, .028f),
                    ChaosVoxelPalette.Opaque(plank % 2 == 0 ? 0x925B30u : 0xB88048u), speed, hit.Spin + offset * 28);
            }
            return true;
        }
        return false;
    }

    internal DynamicsRayHit Cast(Vector3 eyes, Vector3 aim, float reach)
    {
        if (count == 0) return default;
        var hit = dynamics.CastRay(new(physics!, eyes, aim, reach));
        return hit.Body.Value == 0 ? default : hit;
    }

    internal Vector3 Strike(DynamicsRayHit hit, Vector3 impulse, float damage = 0f)
    {
        for (int i = 0; i < count; i++)
        {
            if (hit.Body != bodies[i]) continue;
            if (pieces[i].Case < 0 && impulse.Length() > 1.6f) impulse = Vector3.Normalize(impulse) * 1.6f;
            Push(i, hit.Point, impulse);
            if (damage > 0f && pieces[i].Case >= 0)
                DamageCase(i, damage);
            return impulse;
        }
        return default;
    }

    /// <summary>Applies radial blast impulse and structural damage to every loose case within <paramref name="radius"/>.</summary>
    internal int Blast(Vector3 localCentre, float radius, float maxImpulse, float maxDamage)
    {
        if (count == 0 || radius <= 0f) return 0;
        int broken = 0;
        for (int i = count - 1; i >= 0; i--)
        {
            var part = pieces[i];
            Vector3 diff = part.Pose.Translation - localCentre;
            float dist = diff.Length();
            if (dist > radius) continue;
            float falloff = Math.Clamp(1f - dist / radius, 0.15f, 1f);
            Vector3 dir = dist > 1e-4f ? diff / dist : Vector3.UnitY;
            Vector3 impulse = Vector3.Normalize(dir + Vector3.UnitY * 0.45f) * (maxImpulse * falloff * (part.Case < 0 ? 0.08f : 0.7f));
            Push(i, part.Pose.Translation, impulse);
            if (part.Case >= 0 && DamageCase(i, maxDamage * falloff))
                broken++;
        }
        return broken;
    }

    private bool DamageCase(int i, float damage)
    {
        var part = pieces[i];
        int index = part.Case;
        if (index < 0) return false;
        var hit = cases[index] with { Damage = cases[index].Damage + damage };
        cases[index] = hit;
        if (hit.Damage < SplitAt) return false;

        Remove(i);
        for (int plank = 0; plank < 6; plank++)
        {
            Vector3 offset = Vector3.Transform(new Vector3((plank % 3 - 1) * .18f, 0, plank < 3 ? -.16f : .16f), hit.Rotation);
            var speed = hit.Velocity + Vector3.Cross(hit.Spin, offset) + offset * 6 + Vector3.UnitY * (1.5f + .4f * (plank % 3));
            Add(-1, part.Pose.Translation + offset, hit.Rotation, new(.069f, .21f, .028f),
                ChaosVoxelPalette.Opaque(plank % 2 == 0 ? 0x925B30u : 0xB88048u), speed, hit.Spin + offset * 28);
        }
        return true;
    }

    private void Push(int i, Vector3 point, Vector3 impulse)
    {
        dynamics.ApplyPointImpulse(new(bodies[i], point, impulse));
        int index = pieces[i].Case;
        if (index < 0) return;
        // A save or departure on this very step must retain the blow.
        var state = dynamics.Read(new(bodies[i]));
        cases[index] = cases[index] with { Velocity = state.LinearVelocity, Spin = state.AngularVelocity };
    }

    internal void Scatter(Vector3 point, Vector3 normal, Vector3 motion, Color color, int removed)
    {
        // Bias ejection along the stroke and out of the newly cut face.
        Vector3 across = Vector3.Cross(normal, MathF.Abs(normal.Y) > .9f ? Vector3.UnitX : Vector3.UnitY);
        Vector3 along = Vector3.Cross(normal, across);
        Vector3 tangent = motion - normal * Vector3.Dot(normal, motion);
        int amount = Math.Min(6, removed + 2);
        for (int i = 0; i < amount; i++)
        {
            float angle = i * MathF.Tau / amount;
            Vector3 spread = across * MathF.Cos(angle) + along * MathF.Sin(angle);
            Vector3 half = new(.021f + i % 3 * .007f, .019f + i % 2 * .012f, .03f);
            Vector3 speed = tangent * .19f + normal * (1.2f + .17f * i) + spread * 1.4f + Vector3.UnitY * 1.7f;
            Add(-1, point + normal * .064f + spread * .079f, Quaternion.Identity, half, color, speed, spread * (9 + i));
        }
    }

    internal void Draw(BoxWorld boxes, ref ulong id, Vector3 origin, Vector3 viewer)
    {
        for (int i = 0; i < count; i++)
        {
            var part = pieces[i];
            Transform pose = part.Pose;
            if (part.Case < 0)
                boxes.Draw(id++, new(pose.Translation, 2 * part.Half, part.Color), pose.Rotation);
        }
        // Cases remain visible on approach, before the near ring is ready
        // to resume their simulation.
        for (int i = 0; i < cases.Length; i++)
        {
            var state = cases[i];
            Vector3 centre = state.Centre - origin;
            if (state.Damage < SplitAt && Vector3.DistanceSquared(viewer, centre) < ChaosVoxelCountry.NearRadiusMetres * ChaosVoxelCountry.NearRadiusMetres)
                WharfCase.Draw(boxes, ref id, new(centre, state.Rotation, Vector3.One), i);
        }
    }

    public void Dispose()
    {
        while (count > 0) Remove(count - 1);
        physics?.Dispose();
    }
}
