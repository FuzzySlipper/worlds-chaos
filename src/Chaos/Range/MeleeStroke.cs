using System.Numerics;
using Chaos.Field;

namespace Chaos.Range;

/// <summary>The motion into contact, in right/up/forward coordinates. The
/// reticle supplies a separate ray. Neither requires a rendered weapon.</summary>
internal readonly record struct MeleeStroke(Vector3 Way, float Impulse, float Power, float SmashRadius = 0, float CrateDamage = 0)
{
    // Sample the moving end, before follow-through or the stop on a thrust.
    // The window is fixed in authored seconds, independent of draw rate.
    private const float Lead = .020f;

    internal static MeleeStroke For(string deed)
    {
        Vector3 motion = (Point(deed, 0) - Point(deed, -Lead)) / Lead;
        motion.Z = -motion.Z; // The first-person lens looks down -Z.
        float speed = motion.Length();
        if (speed < .001f) return default;

        // Effective mass at the striking end and cutting/crushing power against the
        // country's material palette. Heavy demolition tools smash a wider cluster of cubes.
        (float mass, float power, float smashRadius, float crateDamage) = deed switch
        {
            WeaponIds.Sledgehammer => (3.4f, 4.5f, 0.42f, 2.2f),
            WeaponIds.SledgehammerSweep => (3.1f, 4.0f, 0.36f, 2.0f),
            WeaponIds.Pickaxe => (1.8f, 3.5f, 0f, 0.8f),
            WeaponIds.SabreForehand or WeaponIds.SabreBackhand => (.62f, 1.5f, 0f, 0.4f),
            WeaponIds.SabreThrust => (1.85f, 1.3f, 0f, 0.4f),
            WeaponIds.CarbineBayonet or WeaponIds.FlintRifleBayonet => (2.15f, 1.5f, 0f, 0.4f),
            WeaponIds.CarbineStock or WeaponIds.FlintRifleStock => (2.4f, 1.45f, 0f, 0.5f),
            WeaponIds.RevolverWhip or WeaponIds.FlintPistolWhip => (1.65f, 1.05f, 0f, 0.3f),
            WeaponIds.FistHook => (1.9f, .45f, 0f, 0.2f),
            _ => (1.05f, .35f, 0f, 0.1f)
        };
        return new(motion / speed, MathF.Min(32, mass * speed), power, smashRadius, crateDamage);
    }

    private static Vector3 Point(string deed, float offset) => deed switch
    {
        WeaponIds.SabreForehand => Sabre.ContactPoint(SwordStroke.Forehand, offset),
        WeaponIds.SabreBackhand => Sabre.ContactPoint(SwordStroke.Backhand, offset),
        WeaponIds.SabreThrust => Sabre.ContactPoint(SwordStroke.Thrust, offset),
        WeaponIds.Pickaxe => PickaxeSwing.ContactPoint(offset),
        WeaponIds.Sledgehammer => SledgehammerSwing.ContactPoint(SledgeStroke.Overhead, offset),
        WeaponIds.SledgehammerSweep => SledgehammerSwing.ContactPoint(SledgeStroke.Sweep, offset),
        WeaponIds.CarbineStock or WeaponIds.FlintRifleStock or WeaponIds.CarbineBayonet or WeaponIds.FlintRifleBayonet =>
            RifleMelee.ContactPoint(deed is WeaponIds.FlintRifleStock or WeaponIds.FlintRifleBayonet,
                deed is WeaponIds.CarbineBayonet or WeaponIds.FlintRifleBayonet, offset),
        WeaponIds.RevolverWhip or WeaponIds.FlintPistolWhip => PistolWhip.ContactPoint(deed == WeaponIds.FlintPistolWhip, offset),
        WeaponIds.FistJab => Fists.ContactPoint(Punch.Jab, offset),
        WeaponIds.FistCross => Fists.ContactPoint(Punch.Cross, offset),
        WeaponIds.FistHook => Fists.ContactPoint(Punch.Hook, offset),
        _ => default
    };

    internal Vector3 InScene(Vector3 forward)
    {
        Vector3 right = Vector3.Cross(forward, Vector3.UnitY);
        right = right.LengthSquared() > 1e-8f ? Vector3.Normalize(right) : Vector3.UnitX;
        return right * Way.X + Vector3.Cross(right, forward) * Way.Y + forward * Way.Z;
    }
}
