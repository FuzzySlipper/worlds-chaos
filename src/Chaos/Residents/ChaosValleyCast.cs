using System.Numerics;
using Chaos.Land;
using RustyWorlds.Residents;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace Chaos.Residents;

/// <summary>One valley site populated from a place recipe file, ready for <see cref="Roster.Belong"/>.</summary>
internal sealed record SitePopulation(string SiteId, double X, double Z, Placing[] Placings);

/// <summary>
/// Recipe-drawn cast for Redgate, Northbank (including the grain convoy crew), the Ridge outriders,
/// the firing range soldiers, and any other valley site whose <c>content/places/&lt;site&gt;.json</c>
/// file is present. Preserves saved <see cref="DrawnPerson"/> looks across reloads so recipe edits never
/// re-dress an existing run unless explicitly redrawn via <see cref="RedrawPlace"/>, drives ordinary
/// resident placement and drawing directly from discovered place files, and resolves gameplay allegiance
/// from each active <see cref="DrawnPerson.Allegiance"/>.
/// </summary>
internal sealed class ChaosValleyCast
{
    private const ulong ValleyKeyBase = 30_000UL;
    private const float MinResidentSpacing = 2.0f;

    // Special actors whose roster placement, patrols, journeys, or range lanes are owned by dedicated subsystems.
    private static readonly HashSet<string> SpecialActorIds = new(
    [
        "mercer", "maren", "hale",
        "bram", "osric",
        "carter", "escort-1",
        "raider-lead", "raider-scout",
        "range-soldier-east", "range-soldier-diag", "range-soldier-close", "range-soldier-mage",
    ], StringComparer.Ordinal);

    private static readonly HashSet<string> NonSiteValleyPlaces = new(
    [
        "ridge-road", "firing-range",
    ], StringComparer.Ordinal);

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
    private readonly Dictionary<string, List<Entry>> byPlace = new(StringComparer.Ordinal);
    private readonly List<SitePopulation> sitePopulations = [];
    private readonly List<(ActorId Who, string OriginName)> ordinaryResidents = [];
    private readonly Dictionary<ActorOrigin, Spot> homeSpots = [];

    internal ChaosValleyCast(
        IEngineContext engine,
        ChaosPeopleCatalog peopleCatalog,
        ChaosValleyLayout layout,
        Ledger<ActorKept, string> ledger,
        IReadOnlyList<DrawnPerson>? savedDrawn = null)
    {
        this.engine = engine;
        this.peopleCatalog = peopleCatalog;

        ChaosLand land = layout.Land;
        Dictionary<string, ChaosSite> siteByKey = new(StringComparer.Ordinal);
        foreach (ChaosSite site in land.Sites)
        {
            if (IsWinterPorte(site.Id)) continue;
            siteByKey[site.Id] = site;
            string hyphen = site.Id.Replace('_', '-');
            if (!siteByKey.ContainsKey(hyphen))
                siteByKey[hyphen] = site;
        }

        List<PlacePeopleSpec> discovered = [];
        HashSet<string> seenPlaces = new(StringComparer.Ordinal);

        // 1. Discover compiled manifest place files matching any playable valley site or valley journey/range place.
        foreach (PlacePeopleSpec spec in ChaosPeopleCatalog.LoadAllPlaces(engine))
        {
            if (IsWinterPorte(spec.Place)) continue;
            if (!NonSiteValleyPlaces.Contains(spec.Place) && !siteByKey.ContainsKey(spec.Place)) continue;
            if (seenPlaces.Add(spec.Place))
                discovered.Add(spec);
        }

        // 2. Probe live engine content for any additional valley site (e.g., places/millford.json) with zero code changes.
        foreach (ChaosSite site in land.Sites)
        {
            if (IsWinterPorte(site.Id)) continue;
            string hyphen = site.Id.Replace('_', '-');
            if (seenPlaces.Contains(site.Id) || seenPlaces.Contains(hyphen)) continue;

            if (ChaosPeopleCatalog.TryLoadPlace(engine, site.Id, out PlacePeopleSpec? loaded)
                || (hyphen != site.Id && ChaosPeopleCatalog.TryLoadPlace(engine, hyphen, out loaded)))
            {
                if (seenPlaces.Add(loaded.Place))
                    discovered.Add(loaded);
            }
        }

        Dictionary<string, DrawnPerson>? savedById = savedDrawn is { Count: > 0 }
            ? savedDrawn.ToDictionary(p => p.Id, StringComparer.Ordinal)
            : null;
        List<ValidationIssue> fitIssues = [];

        ulong nextKey = ValleyKeyBase;
        foreach (PlacePeopleSpec spec in discovered)
        {
            IReadOnlyList<DrawnPerson> generated = PlacePeopleGenerator.Generate(peopleCatalog.Catalog, spec);
            if (!byPlace.TryGetValue(spec.Place, out List<Entry>? placeList))
            {
                placeList = [];
                byPlace[spec.Place] = placeList;
            }
            for (int i = 0; i < generated.Count; i++)
            {
                DrawnPerson fresh = generated[i];
                DrawnPerson active = fresh;
                if (savedById is not null && savedById.TryGetValue(fresh.Id, out DrawnPerson? rawKept))
                {
                    DrawnPerson kept = ChaosTraits.NormalizeSaved(rawKept);
                    fitIssues.Clear();
                    WardrobeValidator.ValidatePersonFit(
                        peopleCatalog.Catalog, kept, ChaosPeopleCatalog.AssetLayout, static _ => true, kept.Id, fitIssues);
                    if (fitIssues.Count == 0)
                        active = kept;
                }
                Entry entry = new(spec.Place, nextKey++, active);
                entries.Add(entry);
                placeList.Add(entry);
                byId[active.Id] = entry;
            }
        }

        BuildSitePopulations(layout, ledger, siteByKey);
    }

    internal IReadOnlyList<DrawnPerson> AllDrawn => entries.Select(e => e.Person).ToArray();

    internal IReadOnlyList<SitePopulation> SitePopulations => sitePopulations;

    internal IReadOnlyList<(ActorId Who, string OriginName)> OrdinaryResidents => ordinaryResidents;

    internal bool Contains(string originName) => byId.ContainsKey(originName);

    internal DrawnPerson? DrawnOf(string originName) =>
        byId.TryGetValue(originName, out Entry? entry) ? entry.Person : null;

    internal string? DisplayNameOf(string originName) =>
        byId.TryGetValue(originName, out Entry? entry) ? entry.Person.Name : null;

    internal string? AllegianceOf(string originName) =>
        byId.TryGetValue(originName, out Entry? entry) && !string.IsNullOrWhiteSpace(entry.Person.Allegiance)
            ? entry.Person.Allegiance
            : null;

    internal Spot? HomeSpotOf(ActorOrigin origin) =>
        homeSpots.TryGetValue(origin, out Spot spot) ? spot : null;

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

    /// <summary>Explicitly redraws one valley place from its place file.</summary>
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

    private void BuildSitePopulations(
        ChaosValleyLayout layout,
        Ledger<ActorKept, string> ledger,
        Dictionary<string, ChaosSite> siteByKey)
    {
        ChaosLand land = layout.Land;

        // 1. Redgate: preserve Mercer & Maren's special spots, plus any extra residents declared in redgate.json.
        List<Placing> redgate = [.. ChaosPeople.RedgateLivingFor(layout)];
        List<Vector3> redgateTaken =
        [
            layout.RedgateOrigin + layout.PlayerStart.Feet,
            .. redgate.Select(p => layout.RedgateOrigin + p.At.Feet),
        ];
        if (byPlace.TryGetValue("redgate", out List<Entry>? redgateEntries))
        {
            int extraIdx = 0;
            foreach (Entry entry in redgateEntries)
            {
                if (SpecialActorIds.Contains(entry.Person.Id)) continue;
                (Vector3 localFeet, float yaw) = FindClearLocalYardSpot(
                    land, layout.RedgateOrigin, layout.RotateRedgateLocal, layout.RotateRedgateYaw, redgateTaken, extraIdx++);
                ActorOrigin origin = ActorOrigin.Seeded(ChaosMap.Redgate, entry.Person.Id);
                redgate.Add(new Placing(origin, new Spot(ChaosMap.Redgate, localFeet, yaw), ChaosMap.Redgate));
                ordinaryResidents.Add((ledger.Know(origin), entry.Person.Id));
            }
        }
        AddSitePopulation("redgate", land.Redgate.X, land.Redgate.Z, [.. redgate]);

        // 2. Northbank: preserve Bram & Osric's special spots, plus any extra non-convoy residents declared in northbank.json.
        List<Placing> northbank = [.. ChaosPeople.NorthbankLivingFor(layout)];
        List<Vector3> northbankTaken = [.. northbank.Select(p => layout.NorthbankOrigin + p.At.Feet)];
        if (byPlace.TryGetValue("northbank", out List<Entry>? northbankEntries))
        {
            int extraIdx = 0;
            foreach (Entry entry in northbankEntries)
            {
                if (SpecialActorIds.Contains(entry.Person.Id)) continue;
                (Vector3 localFeet, float yaw) = FindClearLocalYardSpot(
                    land, layout.NorthbankOrigin, layout.RotateNorthbankLocal, layout.RotateNorthbankYaw, northbankTaken, extraIdx++);
                ActorOrigin origin = ActorOrigin.Seeded(ChaosMap.Northbank, entry.Person.Id);
                northbank.Add(new Placing(origin, new Spot(ChaosMap.Northbank, localFeet, yaw), ChaosMap.Northbank));
                ordinaryResidents.Add((ledger.Know(origin), entry.Person.Id));
            }
        }
        AddSitePopulation("northbank", land.Northbank.X, land.Northbank.Z, [.. northbank]);

        // 3. Any additional valley site whose place file was discovered (e.g., millford, stonebridge, ashvale, highwatch, or districts).
        foreach ((string placeId, List<Entry> placeEntries) in byPlace)
        {
            if (placeId is "redgate" or "northbank" || NonSiteValleyPlaces.Contains(placeId)) continue;
            if (!siteByKey.TryGetValue(placeId, out ChaosSite? site)) continue;

            List<Placing> placings = [];
            List<Vector3> taken = [new((float)site.X, (float)site.Elevation, (float)site.Z)];
            int idx = 0;
            foreach (Entry entry in placeEntries)
            {
                if (SpecialActorIds.Contains(entry.Person.Id)) continue;
                (Vector3 worldFeet, float yaw) = FindClearValleySiteSpot(land, site, taken, idx++);
                ActorOrigin origin = ActorOrigin.Seeded(ChaosMap.Valley, entry.Person.Id);
                placings.Add(new Placing(origin, new Spot(ChaosMap.Valley, worldFeet, yaw), ChaosMap.Valley));
                ordinaryResidents.Add((ledger.Know(origin), entry.Person.Id));
            }
            if (placings.Count > 0)
                AddSitePopulation(placeId, site.X, site.Z, [.. placings]);
        }
    }

    private void AddSitePopulation(string siteId, double x, double z, Placing[] placings)
    {
        sitePopulations.Add(new SitePopulation(siteId, x, z, placings));
        foreach (Placing p in placings)
            homeSpots[p.Who] = p.At;
    }

    private static (Vector3 LocalFeet, float Yaw) FindClearLocalYardSpot(
        ChaosLand land,
        Vector3 originWorld,
        Func<Vector3, Vector3> rotateLocal,
        Func<float, float> rotateYaw,
        List<Vector3> takenWorld,
        int index)
    {
        const float goldenAngle = 2.3999632f;
        for (int attempt = 0; attempt < 96; attempt++)
        {
            int slot = index * 5 + attempt;
            float radius = 4.0f + (slot % 16) * 0.85f;
            float angle = slot * goldenAngle;
            Vector3 unrotated = new(MathF.Cos(angle) * radius, 0f, MathF.Sin(angle) * radius);
            Vector3 local = rotateLocal(unrotated);
            Vector3 world = originWorld + local;
            if (!IsClearGround(land, world.X, world.Z, out double standY)) continue;
            world.Y = (float)standY;
            if (IsTooClose(world, takenWorld)) continue;
            takenWorld.Add(world);
            float faceInward = rotateYaw(MathF.Atan2(-unrotated.X, -unrotated.Z));
            return (local with { Y = 0f }, faceInward);
        }

        Vector3 fallback = rotateLocal(new Vector3(-4f + (index % 5) * 2.2f, 0f, -6f - (index / 5) * 2.2f));
        takenWorld.Add(originWorld + fallback);
        return (fallback, rotateYaw(0f));
    }

    private static (Vector3 WorldFeet, float Yaw) FindClearValleySiteSpot(
        ChaosLand land,
        ChaosSite site,
        List<Vector3> takenWorld,
        int index)
    {
        const float goldenAngle = 2.3999632f;
        for (int attempt = 0; attempt < 96; attempt++)
        {
            int slot = index * 5 + attempt;
            float radius = 3.5f + (slot % 20) * 1.0f;
            float angle = slot * goldenAngle;
            double wx = site.X + Math.Cos(angle) * radius;
            double wz = site.Z + Math.Sin(angle) * radius;
            if (!IsClearGround(land, wx, wz, out double standY)) continue;
            Vector3 world = new((float)wx, (float)ChaosVoxelPitch.Snap(standY, ChaosVoxelPitch.Medium), (float)wz);
            if (IsTooClose(world, takenWorld)) continue;
            takenWorld.Add(world);
            float faceInward = MathF.Atan2((float)(site.X - wx), (float)(site.Z - wz));
            return (world, faceInward);
        }

        double fx = site.X + 4.0 + index * 2.2;
        double fz = site.Z + 4.0;
        double fy = ChaosVoxelPitch.Snap(land.StandHeightAt(fx, fz), ChaosVoxelPitch.Medium);
        Vector3 fallback = new((float)fx, (float)fy, (float)fz);
        takenWorld.Add(fallback);
        return (fallback, 0f);
    }

    private static bool IsClearGround(ChaosLand land, double wx, double wz, out double standY)
    {
        ChaosColumn col = land.ColumnAt(wx, wz);
        standY = col.SurfaceY;
        if (!col.CanStandDry) return false;
        return !land.Structures.HasStaticObstacleAt(wx, standY + 0.5, wz)
            && !land.Structures.HasStaticObstacleAt(wx, standY + 1.5, wz);
    }

    private static bool IsTooClose(in Vector3 world, List<Vector3> takenWorld)
    {
        const float minSq = MinResidentSpacing * MinResidentSpacing;
        for (int i = 0; i < takenWorld.Count; i++)
        {
            float dx = world.X - takenWorld[i].X;
            float dz = world.Z - takenWorld[i].Z;
            if (dx * dx + dz * dz < minSq) return true;
        }
        return false;
    }

    private static bool IsWinterPorte(string placeId) =>
        string.Equals(placeId, "winter-porte", StringComparison.Ordinal)
        || string.Equals(placeId, "winter_porte", StringComparison.Ordinal);
}
