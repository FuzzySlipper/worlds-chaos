using Chaos.Range;

namespace Chaos.Field;

/// <summary>The country samples the saved work directly. Only the cottage
/// preview runs its own clock. Withdrawing and regripping move the hands
/// without rewinding the charge or the lock.</summary>
internal sealed class MuzzleReload
{
    internal const float Withdrawal = .24f;
    private GunReload work;
    private bool preview;
    private float weight;

    internal bool Active { get; private set; }
    internal bool Cancelling { get; private set; }
    internal float Blend => FieldKit.Smooth(0, 1, weight);
    internal float Time => (float)work.Elapsed;
    internal float CurveTime => work.CurveTime;

    internal void BeginPreview(string weapon, float duration)
    {
        Follow(new GunReload(weapon, duration));
        preview = true;
    }

    internal void Follow(GunReload current, float grip = 1)
    {
        weight = Active ? Math.Max(weight, grip) : grip;
        work = current;
        Active = true;
        preview = Cancelling = false;
    }

    internal void Cancel()
    {
        if (Active) Cancelling = true;
    }

    internal void Reset()
    {
        Active = Cancelling = preview = false;
        weight = 0;
        work = default;
    }

    internal void Step(float delta)
    {
        if (!Active) return;
        if (Cancelling)
        {
            weight = Math.Max(0, weight - delta / Withdrawal);
            if (weight == 0) Reset();
            return;
        }
        if (!preview) return;
        work = work with { Elapsed = work.Elapsed + delta };
        if (work.Elapsed >= work.Duration) Reset();
    }
}
