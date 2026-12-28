namespace Chaos.Range;

internal enum WeaponPress { Primary, Melee }

/// <summary>Draw and recoil gates for player commands. The armory steps these
/// even when there is no viewmodel. A later selection replaces a queued press.</summary>
internal sealed class WeaponHandling
{
    internal const float LowerSeconds = .14f;
    internal const float RaiseSeconds = .22f;
    internal const float CarbineRecovery = .785f;
    internal const float FlintRecovery = .88f;
    internal const float RevolverRecovery = .49f;
    private const float RegripSeconds = .14f;

    private float recovery, untilContact, regrip;
    private string? next;
    private WeaponPress? pending;

    internal string Showing { get; private set; } = "carbine";
    internal float Lowered { get; private set; }
    internal bool Drawn => next is null && Lowered == 0;
    internal bool CanReload => Drawn && recovery == 0;
    internal float Grip => 1 - regrip / RegripSeconds;

    internal void Equip(string item)
    {
        Showing = item;
        Lowered = recovery = untilContact = regrip = 0;
        next = null;
        ClearBuffer();
    }

    internal void Switch(string item)
    {
        next = item == Showing ? null : item;
        ClearBuffer();
    }

    internal void Began(WeaponSpec spec)
    {
        // Keep the weapon on screen through the actual hit. It can go
        // straight into a swap during the return stroke.
        untilContact = spec.WindUp + spec.Lasts;
        recovery = spec.Id switch
        {
            WeaponIds.Carbine => CarbineRecovery,
            WeaponIds.FlintPistol or WeaponIds.FlintRifle => FlintRecovery,
            WeaponIds.Revolver => RevolverRecovery,
            _ => untilContact + spec.Recovery
        };
    }

    internal bool BufferDuringDraw(WeaponPress press)
    {
        if (Drawn && pending is null) return false;
        pending = press;
        return true;
    }

    internal void ClearBuffer() => pending = null;
    internal WeaponPress? DrawnPress => Drawn ? pending : null;

    internal void StartReload(bool resume)
    {
        ClearBuffer();
        regrip = resume ? RegripSeconds : 0;
    }

    // Return only the part of this step for which the hands were available.
    internal float Step(float seconds)
    {
        float wait = MathF.Min(next is null ? recovery : untilContact, seconds);
        recovery = Math.Max(0, recovery - seconds);
        untilContact = Math.Max(0, untilContact - seconds);
        float left = seconds - wait;
        if (next is not null)
        {
            float lower = (1 - Lowered) * LowerSeconds;
            if (left < lower)
            {
                Lowered = Math.Min(1, Lowered + left / LowerSeconds);
                return 0;
            }
            left -= lower;
            Showing = next;
            next = null;
            recovery = 0;
            Lowered = 1;
        }

        float raise = Lowered * RaiseSeconds;
        if (left < raise)
        {
            Lowered = Math.Max(0, Lowered - left / RaiseSeconds);
            return 0;
        }
        Lowered = 0;
        left -= raise;
        float reach = Math.Min(regrip, left);
        regrip -= reach;
        return left - reach;
    }
}
