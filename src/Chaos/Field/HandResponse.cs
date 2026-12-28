using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>A critically damped offset of the entire grip. Feed it actual
/// body motion after collision resolution. It never steers a game attack.</summary>
internal sealed class HandResponse
{
    private const float Damping = 19;
    private Vector3 velocity;
    internal Vector3 Offset { get; private set; }

    internal void Impulse(float landingSpeed, Vector3 displacement, Vector3 forward)
    {
        Vector3 right = Vector3.Cross(forward, Vector3.UnitY);
        right = right.LengthSquared() > 1e-8f ? Vector3.Normalize(right) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, forward);
        Vector3 local = new(Vector3.Dot(displacement, right), Vector3.Dot(displacement, up),
            -Vector3.Dot(displacement, forward));
        velocity -= 2.8f * local + Vector3.UnitY * (.17f * MathF.Max(0, landingSpeed - 1.5f));
        if (velocity.LengthSquared() > 1.4f * 1.4f) velocity = 1.4f * Vector3.Normalize(velocity);
    }

    internal void Contact(Vector3 impulse, Vector3 forward, bool loose)
    {
        // An immovable face checks the grip more sharply than a loose prop.
        Impulse(0, impulse * (loose ? .009f : .018f), forward);
    }

    internal void Step(float seconds)
    {
        float decay = MathF.Exp(-Damping * seconds);
        Vector3 slope = velocity + Damping * Offset;
        Offset = Vector3.Clamp((Offset + seconds * slope) * decay, new(-.032f), new(.032f));
        velocity = (velocity - Damping * seconds * slope) * decay;
    }

    internal Transform Apply(Transform pose, float aim)
    {
        Vector3 shift = Offset * (1 - aim);
        return pose with { Translation = pose.Translation + shift };
    }
}
