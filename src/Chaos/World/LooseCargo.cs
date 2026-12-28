using System.Numerics;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.World;

/// <summary>Saved in valley metres, independent of the current streaming origin.</summary>
internal readonly record struct CaseState(Vector3 Centre, Quaternion Rotation, Vector3 Velocity = default, Vector3 Spin = default);

/// <summary>Loose trade cases on the Northbank wharf and short-lived chunks
/// knocked out of the landscape. Dynamics owns motion and collision.</summary>
internal sealed class LooseCargo : IDisposable
{
    private const int Limit = 32;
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
        cases = saved is null ? OnWharf() : (CaseState[])saved.Clone();
    }

    internal int Count => count;
    internal Vector3 StandingPoint => Wharf(new(-9.75f, 0, -8.04f));
    internal Vector3 Target => Wharf(new(-9.75f, 1.52f, -9.53f));

    private Vector3 Wharf(Vector3 offset) =>
        new Vector3((float)land.Northbank.X, (float)land.Northbank.Elevation, (float)land.Northbank.Z)
        + ChaosStructures.RotateQuarter(offset, land.NorthbankQuarterTurns);

    private CaseState[] OnWharf()
    {
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -land.NorthbankQuarterTurns * MathF.PI / 2);
        return [new(Target, turn), new(Wharf(new(-10.47f, 1.52f, -10.28f)), turn),
            new(Wharf(new(-9.02f, 1.52f, -10.28f)), turn)];
    }

    internal CaseState[] Save() => (CaseState[])cases.Clone();

    internal void ResetWharf()
    {
        for (int i = count - 1; i >= 0; i--)
            if (pieces[i].Case >= 0) Remove(i);
        OnWharf().CopyTo(cases, 0);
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

    internal void Step(float seconds, Vector3 viewer, Vector3 origin, bool valley)
    {
        // Only simulate where the walkable voxel ring supplies a floor.
        // The last poses of distant cargo stay in valley coordinates.
        int present = 0;
        for (int i = count - 1; i >= 0; i--)
        {
            ref Piece piece = ref pieces[i];
            if (!valley || Vector3.DistanceSquared(viewer, piece.Pose.Translation) > 8 * 8 ||
                (piece.Case < 0 && (piece.Life -= seconds) <= 0))
                Remove(i);
            else if (piece.Case >= 0) present |= 1 << piece.Case;
        }
        if (!valley) return;
        for (int i = 0; i < cases.Length; i++)
        {
            var c = cases[i];
            if ((present & (1 << i)) == 0 && Vector3.DistanceSquared(c.Centre - origin, viewer) < 7 * 7)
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
                    state.LinearVelocity, state.AngularVelocity);
        }
    }

    internal DynamicsRayHit Cast(Vector3 eyes, Vector3 aim, float reach)
    {
        if (count == 0) return default;
        var hit = dynamics.CastRay(new(physics!, eyes, aim, reach));
        return hit.Body.Value == 0 ? default : hit;
    }

    internal Vector3 Strike(DynamicsRayHit hit, Vector3 impulse)
    {
        for (int i = 0; i < count; i++)
        {
            if (hit.Body != bodies[i]) continue;
            if (pieces[i].Case < 0 && impulse.Length() > 1.6f) impulse = Vector3.Normalize(impulse) * 1.6f;
            dynamics.ApplyPointImpulse(new(bodies[i], hit.Point, impulse));
            int index = pieces[i].Case;
            if (index >= 0)
            {
                // A save or departure on this very step must retain the blow.
                var state = dynamics.Read(new(bodies[i]));
                cases[index] = cases[index] with { Velocity = state.LinearVelocity, Spin = state.AngularVelocity };
            }
            return impulse;
        }
        return default;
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
            if (Vector3.DistanceSquared(viewer, centre) < 40 * 40)
                WharfCase.Draw(boxes, ref id, new(centre, state.Rotation, Vector3.One), i);
        }
    }

    public void Dispose()
    {
        while (count > 0) Remove(count - 1);
        physics?.Dispose();
    }
}
