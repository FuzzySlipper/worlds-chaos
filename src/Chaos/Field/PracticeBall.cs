using System.Numerics;
using Rusty.Engine;

namespace Chaos.Field;

/// <summary>Cosmetic flight for the cottage demonstration. Hand off from
/// the viewmodel lens to the scene lens without a jump in size or position.</summary>
internal sealed class PracticeBall
{
    private Transform launch;
    private Vector3 velocity, spin;
    private float age;

    internal bool Flying { get; private set; }
    internal void Reset() => Flying = false;

    internal void Launch(Transform grip, Vector3 eyes, Vector3 forward, float fov, float elapsed, float handFov = FieldKit.VerticalFieldOfView)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        Quaternion camera = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, forward, up));
        float lens = MathF.Tan(fov * MathF.PI / 360) / MathF.Tan(handFov * MathF.PI / 360);
        Vector3 local = grip.Translation * new Vector3(lens, lens, 1);
        launch = new(eyes + Vector3.Transform(local, camera), camera * grip.Rotation, new Vector3(lens));
        velocity = forward * 8.4f + up * 1.55f - right * (local.X * 2.5f);
        spin = right;
        Flying = true;
        age = 0;
        Step(elapsed);
    }

    internal void Step(float delta)
    {
        if (!Flying) return;
        age += delta;
        Flying = age < .96f;
    }

    internal void Shift(Vector3 delta) => launch = launch with { Translation = launch.Translation + delta };

    internal Transform Pose() => new(
        launch.Translation + velocity * age - Vector3.UnitY * (4.905f * age * age),
        Quaternion.CreateFromAxisAngle(spin, -16 * age) * launch.Rotation, launch.Scale);
}
