namespace Chaos.Range;

internal enum ReloadStage { Open, Insert, Close, Charge, Ram, ReturnRod, Prime, ClosePan, Cock, Recover }

/// <summary>One gun's resumable work. These are the authored cue times in
/// seconds. World time scales the whole sequence, including its transfers.</summary>
internal readonly record struct GunReload(string Weapon, float Duration, double Elapsed = 0, bool Latched = false)
{
    internal const float CylinderDuration = 3.48f;
    internal const float Eject = .70f;
    internal const float Seat = 1.93f;
    internal const float CarbineStart = .28f;
    internal const float CarbineEnd = 7.26f;
    internal const float Feed = 1.98f;
    internal const float Rammed = 4.04f;
    internal const float Stowed = 5.59f;
    internal const float Capped = 6.48f;
    internal const float PanPrimed = 1.57f;
    internal const float PanClosed = 2.54f;

    internal static float PrimeAt(bool pistol) => pistol ? 5.85f : 7.48f;
    internal static float FlintStart(float prime) => .36f + .28f * (prime - .36f) / 5.60f;
    internal static float FlintEnd(float prime) => prime + 3.82f;
    internal static float FlintWork(float t, float prime) => Math.Clamp((t - .36f) * 5.60f / (prime - .36f), 0, 5.60f);

    internal float Progress => Math.Clamp((float)(Elapsed / Duration), 0, 1);
    private float Prime => PrimeAt(Weapon == WeaponIds.FlintPistol);
    internal float CurveTime => Weapon switch
    {
        WeaponIds.Revolver => Progress * CylinderDuration,
        WeaponIds.Carbine => float.Lerp(CarbineStart, CarbineEnd, Progress),
        _ => float.Lerp(FlintStart(Prime), FlintEnd(Prime), Progress)
    };

    internal ReloadStage Stage
    {
        get
        {
            float t = CurveTime;
            if (Weapon == WeaponIds.Revolver)
                return t < Eject ? ReloadStage.Open : t < Seat ? ReloadStage.Insert : ReloadStage.Close;

            bool cap = Weapon == WeaponIds.Carbine;
            float work = cap ? t : FlintWork(t, Prime);
            if (work < Feed) return ReloadStage.Charge;
            if (work < Rammed) return ReloadStage.Ram;
            if (work < Stowed) return ReloadStage.ReturnRod;
            if (cap) return t < Capped ? ReloadStage.Prime : t < 6.92f ? ReloadStage.Cock : ReloadStage.Recover;
            float lockTime = t - Prime;
            if (lockTime < PanPrimed) return ReloadStage.Prime;
            if (lockTime < PanClosed) return ReloadStage.ClosePan;
            return lockTime < 3.16f ? ReloadStage.Cock : ReloadStage.Recover;
        }
    }

    internal string Label => Stage switch
    {
        ReloadStage.Open => "opening",
        ReloadStage.Insert => "inserting rounds",
        ReloadStage.Close => Latched ? "checking latch" : "closing",
        ReloadStage.Charge => "charging",
        ReloadStage.Ram => "ramming",
        ReloadStage.ReturnRod => "returning rod",
        ReloadStage.Prime when Weapon == WeaponIds.Carbine => "capping",
        ReloadStage.Prime => "priming",
        ReloadStage.ClosePan => "closing pan",
        ReloadStage.Cock => "cocking",
        _ => "recovering"
    };
}
