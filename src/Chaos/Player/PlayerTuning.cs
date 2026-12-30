using RustyWorlds.Moving;
using RustyWorlds.Places;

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

    /// <summary>Running speed in metres a second, or null when running is disabled (baseline off).</summary>
    internal float? SprintSpeed { get; init; }

    /// <summary>How fast they go crouched, or null to keep the Engine default.</summary>
    internal float? CrouchedSpeed { get; init; }
    internal float BackwardShare { get; init; } = 1f;
    internal float StrafeShare { get; init; } = 1f;
    internal float StrideLength { get; init; } = .9f;
    internal bool KeepSprintWhenStopped { get; init; }
    internal IMoveRules? MoveRules { get; init; }
    internal RecoveryRules? RecoveryRules { get; init; }
    internal float JumpSpeed { get; init; } = 6.5f;
    internal float Gravity { get; init; } = 20;
    internal float PointerRadiansPerUnit { get; init; } = .002f;
    internal float FieldOfViewDegrees { get; init; } = 75;
    internal float HandFieldOfViewDegrees { get; init; } = Field.FieldKit.VerticalFieldOfView;

    internal MoveTuning ToMoveTuning() => new()
    {
        WalkSpeed = Speed,
        SprintSpeed = SprintSpeed,
        CrouchedSpeed = CrouchedSpeed,
        BackwardShare = BackwardShare,
        StrafeShare = StrafeShare,
        StandingEyeBelowTop = EyeBelowTop,
        CrouchedEyeBelowTop = EyeBelowTop,
        StrideLength = StrideLength,
        KeepSprintWhenStopped = KeepSprintWhenStopped,
    };

    internal ViewTuning ToViewTuning(float drawnTo = 120f) => new()
    {
        StandingEyeBelowTop = EyeBelowTop,
        CrouchedEyeBelowTop = EyeBelowTop,
        WorldFovDegrees = FieldOfViewDegrees,
        HandFovDegrees = HandFieldOfViewDegrees,
        NearPlane = .05,
        FarPlane = drawnTo,
        SampleDelaySeconds = 1d / 60,
        AimWorldScale = 1f,
        AimTurnScale = 1f,
    };
}
