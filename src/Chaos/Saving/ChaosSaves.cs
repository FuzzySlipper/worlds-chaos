using RustyWorlds.Saving;

namespace Chaos.Saving;

/// <summary>
/// Manages Chaos's manual saves, quicksaves, and <see cref="Autosave"/> / <see cref="AutosaveSlots"/> lifecycle.
/// Mirrors <c>docs/saving.md</c>: manual/quick slots are never overwritten by autosaves, write failures retry
/// without clobbering prior slots, and an open-session marker detects crashes or failed exit saves.
/// </summary>
internal sealed class ChaosSaves : IDisposable
{
    internal const string ByHand = "mine";
    internal const string Quick = "quick";

    internal const string Arriving = "arriving";
    internal const string InOrOut = "going in or out";
    internal const string Resting = "before a rest";
    internal const string Crater = "after a blast";
    internal const string Impact = "after impact damage";
    internal const string Playing = "every ten minutes";
    internal const string Quitting = "quitting";

    private const string FailedMessage = "The game couldn't be saved. What was saved before is still there.";
    private const string OpenMarker = "open";
    private const double ShownForSeconds = 3;
    private const double FailureShownForSeconds = 10;

    private static readonly byte[] MarkerOpen = [1];
    private static readonly byte[] MarkerClosed = [0];

    private readonly IChaosSaveStore store;
    private readonly ChaosSaveTuning tuning;
    private readonly AutosaveSlots slots;
    private readonly Func<string, IReadOnlyList<string>, long, ChaosSavedGame> takeSnapshot;
    private readonly Action<Autosave> configureBadMoments;
    private readonly List<ChaosSavedGame> kept;

    private (ChaosSavedGame Game, Autosave For)? writing;
    private long number;
    private bool notedOpen;
    private bool warmedUp;
    private (string Text, double Left) sign = ("", 0);

    internal ChaosSaves(
        IChaosSaveStore store,
        ChaosSaveTuning tuning,
        Func<string, IReadOnlyList<string>, long, ChaosSavedGame> takeSnapshot,
        Action<Autosave> configureBadMoments)
    {
        this.store = store;
        this.tuning = tuning;
        this.takeSnapshot = takeSnapshot;
        this.configureBadMoments = configureBadMoments;
        slots = new AutosaveSlots(tuning.AutosavePrefix, tuning.AutosaveSlotCount);

        bool sawOlderVersion = false;
        List<ChaosSavedGame> loaded = [];
        foreach (string slot in slots.Names.Append(ByHand).Append(Quick))
        {
            if (ChaosSavedGame.TryFromBytes(store.Read(slot), out ChaosSavedGame? game, out bool older) && game is not null)
                loaded.Add(game);
            else if (older)
                sawOlderVersion = true;
        }
        kept = [.. loaded.OrderBy(game => game.Number)];
        number = kept is [.., ChaosSavedGame last] ? last.Number : 0;

        if (sawOlderVersion && kept.Count == 0)
        {
            OlderVersionNotice = "An older version of Chaos made the previous save, so this run starts fresh.";
            sign = (OlderVersionNotice, FailureShownForSeconds);
        }
        else if (store.Read(OpenMarker) is [1])
        {
            Lost = $"The game wasn't saved when it was last closed. {(Newest is { } newest ? $"The newest save is {newest.InWords}" : "There is no saved game")}.";
            sign = (Lost, double.PositiveInfinity);
        }

        Autosave = Make();
    }

    internal Autosave Autosave { get; private set; }
    internal ChaosSaveTuning Tuning => tuning;
    internal bool Lasts => store.Lasts;

    /// <summary>Player/developer switch controlling whether autosaves fire.</summary>
    internal bool IsOn { get; set; } = true;

    /// <summary>Test switch that simulates write failures (e.g. full disk) without touching previous saves.</summary>
    internal bool Fails { get; set; }

    /// <summary>Warning message when the previous session exited without a clean save, or null otherwise.</summary>
    internal string? Lost { get; }

    /// <summary>One-time notice when only older-format saves were found on disk, or null otherwise.</summary>
    internal string? OlderVersionNotice { get; }

    /// <summary>All known saved games ordered oldest first.</summary>
    internal IReadOnlyList<ChaosSavedGame> Kept => kept;

    /// <summary>Most recently written save across all slots, or null if none exist.</summary>
    internal ChaosSavedGame? Newest => kept.Count > 0 ? kept[^1] : null;

    /// <summary>Current short HUD status banner for saving/saved/error notices.</summary>
    internal string Sign => sign.Text;

    /// <summary>Resets autosave timers for a newly started or loaded game and warms up serializer JIT.</summary>
    internal void Begin(bool warmSerializer = true)
    {
        Autosave = Make();
        if (warmSerializer && !warmedUp)
        {
            warmedUp = true;
            _ = takeSnapshot(ByHand, [], number).ToBytes();
        }
        if (sign.Text == Lost && Lost is not null)
        {
            // Keep the unclean-exit notice visible briefly so the player sees it after resuming.
            sign = (Lost, FailureShownForSeconds);
        }
        if (!notedOpen && !Fails)
        {
            store.Note(OpenMarker, MarkerOpen);
            notedOpen = true;
        }
    }

    /// <summary>Restores a previous <see cref="Autosave"/> instance if a load/transition rolls back.</summary>
    internal void GoBack(Autosave before) => Autosave = before;

    /// <summary>Polls in-flight async save completion and starts any due autosave at a good moment.</summary>
    internal string? Look()
    {
        string? news = null;
        if (writing is not null && (Fails ? false : store.Written) is bool done)
            news = Ended(done);
        if (writing is null && Autosave.Look() is { } reasons)
            WriteAsync(reasons);
        return news;
    }

    /// <summary>Advances the on-screen save badge timer by real/host seconds.</summary>
    internal void Shown(double hostSeconds)
    {
        if (writing is null && sign.Left > 0 && !double.IsPositiveInfinity(sign.Left) && (sign.Left -= hostSeconds) <= 0)
            sign = ("", 0);
    }

    /// <summary>Requests an immediate autosave before an action that passes time (such as resting).</summary>
    internal void Before(string reason)
    {
        if (writing is null && Autosave.Now(reason) is { } reasons)
            WriteAsync(reasons);
    }

    /// <summary>Manual save into <see cref="ByHand"/> or <see cref="Quick"/> (never overwritten by autosaves).</summary>
    internal bool SaveManual(string slot = ByHand, string reason = "by hand")
    {
        long nextNumber = number + 1;
        ChaosSavedGame game = takeSnapshot(slot, [reason], nextNumber);
        if (Fails || !store.Write(game.Slot, game.ToBytes()))
        {
            sign = (FailedMessage, FailureShownForSeconds);
            return false;
        }
        number = nextNumber;
        Keep(game);
        Autosave.SavedByHand();
        sign = ($"Saved ({slot}): {reason}", ShownForSeconds);
        return true;
    }

    /// <summary>
    /// Flushes any in-flight save and writes a final quitting autosave synchronously (when enabled).
    /// Leaves the open-session marker set if the quit save could not be made so the next launch informs the player.
    /// </summary>
    internal void Quit()
    {
        if (writing is { } inFlight)
            Ended(!Fails && store.Write(inFlight.Game.Slot, inFlight.Game.ToBytes()));

        if (IsOn && tuning.SaveOnQuitWithoutAsking)
        {
            if (Autosave.Now(Quitting, evenSoSoon: true) is not { } reasons) return;
            long nextNumber = number + 1;
            ChaosSavedGame game = takeSnapshot(slots.Next(UsedSlots), reasons, nextNumber);
            writing = (game, Autosave);
            bool done = !Fails && store.Write(game.Slot, game.ToBytes());
            if (done) number = nextNumber;
            Ended(done);
            if (!done) return;
        }

        if (notedOpen)
        {
            store.Write(OpenMarker, MarkerClosed);
            notedOpen = false;
        }
    }

    internal ChaosSavedGame? In(string slot) => kept.Find(game => game.Slot.Equals(slot, StringComparison.OrdinalIgnoreCase));

    private string[] UsedSlots => [.. kept.Select(game => game.Slot)];

    private Autosave Make()
    {
        Autosave autosave = new(tuning.LeastApartSeconds, () => IsOn);
        foreach (string reason in new[] { Arriving, InOrOut, Resting, Crater, Impact, Quitting })
            autosave.For(reason);
        autosave.Every(Playing, () => tuning.AutosaveEverySeconds);
        configureBadMoments(autosave);
        return autosave;
    }

    private void WriteAsync(IReadOnlyList<string> reasons)
    {
        long nextNumber = number + 1;
        ChaosSavedGame game = takeSnapshot(slots.Next(UsedSlots), reasons, nextNumber);
        number = nextNumber;
        writing = (game, Autosave);
        sign = ("Saving...", ShownForSeconds);
        if (!Fails) store.Begin(game.Slot, game.ToBytes());
    }

    private string? Ended(bool done)
    {
        (ChaosSavedGame game, Autosave made) = writing!.Value;
        writing = null;
        if (done)
        {
            Keep(game);
            made.Written();
            sign = ($"Saved: {string.Join(", ", game.Reasons)}", ShownForSeconds);
            return null;
        }

        if (!made.NotWritten())
        {
            sign = ("", 0);
            return null;
        }

        sign = (FailedMessage, FailureShownForSeconds);
        return FailedMessage;
    }

    private void Keep(ChaosSavedGame game)
    {
        kept.RemoveAll(one => one.Slot == game.Slot);
        kept.Add(game);
    }

    public void Dispose() => store.Dispose();
}
