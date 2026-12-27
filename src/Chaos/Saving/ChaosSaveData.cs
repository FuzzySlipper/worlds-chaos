using System.Text.Json;
using Chaos.Voxels;
using Chaos.World;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace Chaos.Saving;

/// <summary>
/// Central autosave tuning for Chaos and Opportunity. Defaults follow Dagger's choices
/// (3 rotating autosave slots, every 10 minutes of play, at least 1 minute apart, save on quit without asking)
/// so Patch can adjust every number in one place.
/// </summary>
internal sealed class ChaosSaveTuning
{
    internal string AutosavePrefix { get; init; } = "auto";
    internal int AutosaveSlotCount { get; init; } = 3;
    internal double AutosaveEverySeconds { get; init; } = 600;
    internal double LeastApartSeconds { get; init; } = 60;
    internal bool SaveOnQuitWithoutAsking { get; init; } = true;
}

/// <summary>Serializable patrol progress for one resident so patrols resume cleanly across reloads.</summary>
internal sealed record PatrolState(string OriginName, int Index, float Wait, Spot? At = null);

/// <summary>Serializable snapshot of the small-cube voxel country (seed, clock, viewer, visual settings, and blasted craters).</summary>
internal sealed record CountrySave(
    ulong Seed,
    double WorldX,
    double WorldY,
    double WorldZ,
    float YawDegrees,
    float PitchDegrees,
    bool Crouched,
    bool Flying,
    ClockState Clock,
    int Days,
    ChaosGrassMode GrassMode,
    ChaosTreeMode TreeMode,
    ChaosWeatherPreset Weather,
    bool MaxGraphics,
    bool PostEnabled,
    bool ProbesEnabled,
    bool InParty,
    int[] Craters);

/// <summary>One persisted save slot envelope covering whichever Chaos mode(s) the player has visited.</summary>
internal sealed record ChaosSavedGame(
    int Version,
    string Slot,
    ChaosMode Mode,
    string Where,
    IReadOnlyList<string> Reasons,
    double Played,
    long Number,
    DateTime? At,
    ChaosSave? Town,
    CountrySave? Country)
{
    internal const int CurrentVersion = 1;

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        IncludeFields = true,
    };

    internal byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);

    /// <summary>Deserializes a save blob, returning null if corrupted or incompatible.</summary>
    internal static ChaosSavedGame? FromBytes(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            ChaosSavedGame? parsed = JsonSerializer.Deserialize<ChaosSavedGame>(bytes, JsonOptions);
            return parsed is { Version: CurrentVersion } ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal string InWords =>
        $"{Slot}: {Mode.ToString().ToLowerInvariant()}, {Where}, {string.Join(", ", Reasons)}, after {(int)Played / 60}:{(int)Played % 60:00} of play"
        + (At is DateTime at ? $", {at.ToLocalTime():d MMM HH:mm}" : "");
}
