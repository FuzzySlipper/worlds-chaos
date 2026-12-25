namespace Chaos.Player;

/// <summary>The size and feel of the first-person body, in metres and seconds.</summary>
internal sealed record PlayerTuning
{
    internal float Height { get; init; } = 1.8f;
    internal float CrouchedHeight { get; init; } = 1.1f;
    internal float Radius { get; init; } = .3f;
    /// <summary>How far below the top of the capsule the eye sits.</summary>
    internal float EyeBelowTop { get; init; } = .15f;
    internal float EyeHeight => Height - EyeBelowTop;
    internal float Speed { get; init; } = 4.5f;
    internal float JumpSpeed { get; init; } = 6.5f;
    internal float Gravity { get; init; } = 20;
    internal float PointerRadiansPerUnit { get; init; } = .002f;
    internal float FieldOfViewDegrees { get; init; } = 75;
}
