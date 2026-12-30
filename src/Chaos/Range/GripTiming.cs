using RustyWorlds.Actors;
using RustyWorlds.Holding;

namespace Chaos.Range;

/// <summary>Country carry policy. A long gun borrows the support hand.
/// The hands an attack needs are specified independently in the weapon table.</summary>
internal static class GripTiming
{
    internal const float Carbine = .785f;
    internal const float Flint = .88f;
    internal const float Revolver = .49f;

    internal static HeldItemSpec For(string? item) => item is null ? HeldItemSpec.Empty : new()
    {
        Occupies = item is "fists" or ChaosArmory.SpellGrip ? Hands.Both : Hands.Right,
        UsesSupport = item is "carbine" or "flint-rifle" or "pickaxe" or "sledgehammer",
        LowerSeconds = .14f,
        RaiseSeconds = .22f,
        RegripSeconds = .14f,
        SwitchWhen = SwitchWhen.AfterContact
    };

    // A barrel cannot be worked until the firing mechanism has settled.
    // This restriction is specific to reloads. Doing owns combat recovery.
    internal static float Recoil(string deed) => deed switch
    {
        WeaponIds.Carbine => Carbine,
        WeaponIds.FlintPistol or WeaponIds.FlintRifle => Flint,
        WeaponIds.Revolver => Revolver,
        _ => 0
    };
}
