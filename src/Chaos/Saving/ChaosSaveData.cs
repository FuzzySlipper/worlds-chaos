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

/// <summary>Packed per-chunk voxel edits: 4 bytes per cell (little-endian ushort local index + ushort material slot).</summary>
internal sealed record ChunkEditsSave(int X, int Y, int Z, byte[] Packed);

/// <summary>Serializable snapshot of the small-cube voxel country overlay (viewer pose, visual settings, weather pushes/tracks, and blasted craters). Seed, clock, and days live once in <see cref="ChaosSave"/>.</summary>
internal sealed record CountrySave(
    double WorldX,
    double WorldY,
    double WorldZ,
    float YawDegrees,
    float PitchDegrees,
    bool Crouched,
    bool Flying,
    ChaosGrassMode GrassMode,
    ChaosTreeMode TreeMode,
    WeatherSave? Weather,
    bool MaxGraphics,
    bool PostEnabled,
    bool ProbesEnabled,
    bool InParty,
    IReadOnlyList<ChunkEditsSave> Craters);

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
    internal const int CurrentVersion = 8;

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        IncludeFields = true,
    };

    internal byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);

    /// <summary>Deserializes a save blob, returning null if corrupted or from another save format version.</summary>
    internal static ChaosSavedGame? FromBytes(byte[]? bytes) =>
        TryFromBytes(bytes, out ChaosSavedGame? game, out _) ? game : null;

    /// <summary>
    /// Deserializes a save blob and distinguishes a mismatched older format version from a missing/corrupt file,
    /// so the game can tell the player once instead of looking like their save vanished.
    /// </summary>
    internal static bool TryFromBytes(byte[]? bytes, out ChaosSavedGame? game, out bool olderVersion)
    {
        game = null;
        olderVersion = false;
        if (bytes is null || bytes.Length == 0) return false;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.TryGetProperty("Version", out JsonElement ver) && ver.TryGetInt32(out int v) && v != CurrentVersion)
            {
                olderVersion = true;
                return false;
            }
            game = JsonSerializer.Deserialize<ChaosSavedGame>(bytes, JsonOptions);
            return game is { Version: CurrentVersion };
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal string InWords =>
        $"{Slot}: {Mode.ToString().ToLowerInvariant()}, {Where}, {string.Join(", ", Reasons)}, after {(int)Played / 60}:{(int)Played % 60:00} of play"
        + (At is DateTime at ? $", {at.ToLocalTime():d MMM HH:mm}" : "");
}
