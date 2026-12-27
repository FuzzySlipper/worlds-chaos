using Rusty.Engine;
using Rusty.Engine.Persistence;

namespace Chaos.Saving;

/// <summary>
/// Backing storage for saved games, keyed by slot name. Existing slot contents stay intact
/// until a replacement save finishes writing whole.
/// </summary>
internal interface IChaosSaveStore : IDisposable
{
    /// <summary>Whether writes persist across process restarts (true on disk, false in memory).</summary>
    bool Lasts { get; }

    byte[]? Read(string slot);

    /// <summary>Begins an asynchronous write beside the game.</summary>
    void Begin(string slot, byte[] save);

    /// <summary>Completion status of the latest <see cref="Begin"/> write, or null while still running.</summary>
    bool? Written { get; }

    /// <summary>Writes a small status note (such as the open-session marker) asynchronously.</summary>
    void Note(string name, byte[] what);

    /// <summary>Writes synchronously and returns whether the save landed whole.</summary>
    bool Write(string slot, byte[] save);
}

/// <summary>Deterministic in-memory store used by headless tests or when no persistence folder is configured.</summary>
internal sealed class InMemorySaveStore : IChaosSaveStore
{
    private readonly Dictionary<string, byte[]> slots = [];

    public bool Lasts => false;
    public byte[]? Read(string slot) => slots.GetValueOrDefault(slot);
    public void Begin(string slot, byte[] save) => slots[slot] = [.. save];
    public void Note(string name, byte[] what) => slots[name] = [.. what];
    public bool? Written => true;

    public bool Write(string slot, byte[] save)
    {
        Begin(slot, save);
        return true;
    }

    public void Dispose() { }
}

/// <summary>
/// Disk-backed store using Rusty Engine's <see cref="IPersistenceService"/>: writes run off the simulation
/// thread, replace previous files atomically once complete, and flush pending writes on shutdown.
/// </summary>
internal sealed class EngineSaveStore : IChaosSaveStore
{
    private const string StoreName = "chaos/saves";

    private readonly IPersistenceService disk;
    private readonly PersistenceStore store;
    private ulong ticket;

    private EngineSaveStore(IPersistenceService disk, PersistenceStore store) => (this.disk, this.store) = (disk, store);

    /// <summary>Opens the Engine persistence store, or returns null when the host has no persistence root.</summary>
    internal static EngineSaveStore? Open(IEngineContext engine)
    {
        try
        {
            return new(engine.Persistence, engine.Persistence.OpenStore(new PersistenceOpenRequest(StoreName)));
        }
        catch (EngineCallException)
        {
            return null;
        }
    }

    public bool Lasts => true;

    public byte[]? Read(string slot)
    {
        try
        {
            using PersistenceBlob blob = disk.Load(new PersistenceLoadRequest(store, slot));
            return disk.DescribeBlob(blob).Present ? disk.ReadBlobBytes(blob).ToArray() : null;
        }
        catch (EngineCallException)
        {
            return null;
        }
    }

    public void Begin(string slot, byte[] save) =>
        ticket = disk.Save(new PersistenceSaveRequest(store, slot, PersistenceRevisionGuard.Any, 0, save, true)).Ticket;

    public void Note(string name, byte[] what) =>
        disk.Save(new PersistenceSaveRequest(store, name, PersistenceRevisionGuard.Any, 0, what, true));

    public bool? Written
    {
        get
        {
            PersistenceSaveReadout now = disk.ReadSaves(store);
            return now.Finished < ticket ? null : now.LastFailed != ticket;
        }
    }

    public bool Write(string slot, byte[] save)
    {
        try
        {
            return disk.Save(new PersistenceSaveRequest(store, slot, PersistenceRevisionGuard.Any, 0, save)).Outcome == PersistenceSaveOutcome.Saved;
        }
        catch (EngineCallException)
        {
            return false;
        }
    }

    public void Dispose() => store.Dispose();
}
