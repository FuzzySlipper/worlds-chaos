using System.Numerics;
using Chaos.Residents.Core;
using Rusty.Engine;

namespace Chaos.Residents;

/// <summary>
/// Recipe-drawn cast for Redgate, Northbank (including the grain convoy crew), the Ridge outriders,
/// and the firing range soldiers, loaded directly from <c>content/places/{redgate,northbank,ridge-road,firing-range}.json</c>.
/// Preserves saved <see cref="DrawnPerson"/> looks across reloads so recipe edits never re-dress an existing run
/// unless explicitly redrawn via <see cref="RedrawPlace"/>.
/// </summary>
internal sealed class ChaosValleyCast
{
    private const ulong ValleyKeyBase = 30_000UL;

    internal static readonly string[] PlaceIds = ["redgate", "northbank", "ridge-road", "firing-range"];

    private sealed class Entry(string placeId, ulong key, DrawnPerson person)
    {
        internal string PlaceId => placeId;
        internal ulong Key => key;
        internal DrawnPerson Person { get; set; } = person;
    }

    private readonly IEngineContext engine;
    private readonly ChaosPeopleCatalog peopleCatalog;
    private readonly List<Entry> entries = [];
    private readonly Dictionary<string, Entry> byId = new(StringComparer.Ordinal);

    internal ChaosValleyCast(
        IEngineContext engine,
        ChaosPeopleCatalog peopleCatalog,
        IReadOnlyList<DrawnPerson>? savedDrawn = null)
    {
        this.engine = engine;
        this.peopleCatalog = peopleCatalog;

        Dictionary<string, DrawnPerson>? savedById = savedDrawn is { Count: > 0 }
            ? savedDrawn.ToDictionary(p => p.Id, StringComparer.Ordinal)
            : null;
        List<ValidationIssue> fitIssues = [];

        ulong nextKey = ValleyKeyBase;
        foreach (string placeId in PlaceIds)
        {
            PlacePeopleSpec spec = ChaosPeopleCatalog.LoadPlace(engine, placeId);
            IReadOnlyList<DrawnPerson> generated = PlacePeopleGenerator.Generate(peopleCatalog.Catalog, spec);
            for (int i = 0; i < generated.Count; i++)
            {
                DrawnPerson fresh = generated[i];
                DrawnPerson active = fresh;
                if (savedById is not null && savedById.TryGetValue(fresh.Id, out DrawnPerson? kept))
                {
                    fitIssues.Clear();
                    WardrobeValidator.ValidatePersonFit(
                        peopleCatalog.Catalog, kept, ChaosPeopleCatalog.AssetLayout, static _ => true, kept.Id, fitIssues);
                    if (fitIssues.Count == 0)
                        active = kept;
                }
                Entry entry = new(placeId, nextKey++, active);
                entries.Add(entry);
                byId[active.Id] = entry;
            }
        }
    }

    internal IReadOnlyList<DrawnPerson> AllDrawn => entries.Select(e => e.Person).ToArray();

    internal DrawnPerson? DrawnOf(string originName) =>
        byId.TryGetValue(originName, out Entry? entry) ? entry.Person : null;

    internal string? DisplayNameOf(string originName) =>
        byId.TryGetValue(originName, out Entry? entry) ? entry.Person.Name : null;

    /// <summary>
    /// Draws <paramref name="originName"/> via <paramref name="renderer"/> using its recipe-drawn look.
    /// Returns <see langword="false"/> if the actor has no recipe entry or piece assets are unavailable.
    /// </summary>
    internal bool Show(
        ChaosPersonRenderer renderer,
        string originName,
        PersonMove move,
        Vector3 feet,
        float yaw,
        double played,
        float? lookYaw = null)
    {
        if (!byId.TryGetValue(originName, out Entry? entry))
            return false;
        return renderer.Show(entry.Key, entry.Person, move, feet, yaw, played, lookYaw);
    }

    /// <summary>Explicitly redraws one valley place (or all of them when <paramref name="placeOverride"/> is null) from its place file.</summary>
    internal int RedrawPlace(string placeId, PlacePeopleSpec? placeOverride = null)
    {
        PlacePeopleSpec spec = placeOverride ?? ChaosPeopleCatalog.LoadPlace(engine, placeId);
        IReadOnlyList<DrawnPerson> fresh = PlacePeopleGenerator.Generate(peopleCatalog.Catalog, spec);
        Dictionary<string, DrawnPerson> freshById = fresh.ToDictionary(p => p.Id, StringComparer.Ordinal);
        int updated = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            if (!entry.PlaceId.Equals(placeId, StringComparison.Ordinal)) continue;
            if (!freshById.TryGetValue(entry.Person.Id, out DrawnPerson? next)) continue;
            entry.Person = next;
            updated++;
        }
        return updated;
    }

    internal DrawnPerson[] Save()
    {
        DrawnPerson[] drawn = new DrawnPerson[entries.Count];
        for (int i = 0; i < entries.Count; i++)
            drawn[i] = entries[i].Person;
        return drawn;
    }
}
