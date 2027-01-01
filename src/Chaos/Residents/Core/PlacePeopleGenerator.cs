namespace Chaos.Residents.Core;

/// <summary>
/// Deterministically generates stable <see cref="DrawnPerson"/> rosters from a <see cref="PlacePeopleSpec"/>
/// and a <see cref="WardrobeCatalog"/>.
/// <list type="bullet">
/// <item><description><c>Named</c> residents always come first with their explicit IDs; <c>Trades</c> counts generate additional residents with stable IDs <c>&lt;place&gt;/&lt;trade&gt;/&lt;1..n&gt;</c>.</description></item>
/// <item><description>Every physical and wardrobe attribute is drawn via <see cref="KeyedDraw"/> from <c>(seed, id, part, candidateKey)</c>.</description></item>
/// <item><description>Saved looks passed in <c>keptById</c> are preserved verbatim so recipe edits never re-dress a resident mid-game.</description></item>
/// <item><description>Names are guaranteed unique within a place: saved and pinned names are reserved first, then freshly drawn unnamed residents resolve ties in ordinal <c>Id</c> order (independent of roster list position), taking their next-best ranked name pair on collision.</description></item>
/// </list>
/// </summary>
public static class PlacePeopleGenerator
{
    private static readonly (string Key, double Weight)[] DefaultAgeWeights =
    [
        ("young", 25.0),
        ("adult", 50.0),
        ("older", 25.0),
    ];

    private static readonly (string Key, double Weight)[] DefaultMeansWeights =
    [
        ("humble", 20.0),
        ("modest", 45.0),
        ("comfortable", 28.0),
        ("wealthy", 7.0),
    ];

    /// <summary>
    /// Builds the stable opaque birth ID for counted trade slot <paramref name="ordinal"/> (1-based).
    /// Encodes only where the person was first drawn (<paramref name="placeId"/>) plus a deterministic 48-bit token
    /// hashed from <c>(placeId, tradeKey, ordinal)</c>, so it never embeds their job and survives later trade changes,
    /// while adding another trade or increasing counts never shifts anyone else's ID.
    /// </summary>
    public static string CountedResidentId(string placeId, string tradeKey, int ordinal)
    {
        ulong token = KeyedDraw.Hash(0x50454F504C455F31UL, placeId, tradeKey, ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return $"{placeId}/p-{(token & 0xFFFF_FFFF_FFFFUL):x12}";
    }

    /// <summary>
    /// Derives the side a witness takes <paramref name="person"/> for purely from the clothes they wear
    /// (their wardrobe set's district/owner, and livery when uniformed), never duplicating allegiance on the coat recipe.
    /// </summary>
    public static string PerceivedSideOf(WardrobeCatalog catalog, DrawnPerson person)
    {
        if (catalog.Sets.TryGetValue(person.Set, out DressSetSpec? set) && !string.IsNullOrWhiteSpace(set.District))
            return set.District;
        return person.Set;
    }

    /// <summary>
    /// Generates all residents of <paramref name="place"/>.
    /// Entries present in <paramref name="keptById"/> are returned unchanged so an active save keeps what was drawn.
    /// </summary>
    public static IReadOnlyList<DrawnPerson> Generate(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        IReadOnlyDictionary<string, DrawnPerson>? keptById = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);

        List<(PlaceResidentSpec Spec, bool FromNamed)> specs = BuildResidentSpecs(place);
        DrawnPerson[] results = new DrawnPerson[specs.Count];
        bool[] needsGeneratedName = new bool[specs.Count];
        HashSet<string> reservedNames = new(StringComparer.OrdinalIgnoreCase);

        // Pass 1: preserve kept (saved) looks and draw all non-name traits independently per person ID.
        // Reserve saved and hand-pinned names before resolving any generated names so insertions never steal them.
        for (int i = 0; i < specs.Count; i++)
        {
            PlaceResidentSpec spec = specs[i].Spec;
            if (keptById is not null && keptById.TryGetValue(spec.Id, out DrawnPerson? kept))
            {
                results[i] = kept;
                reservedNames.Add(kept.Name);
                continue;
            }

            DrawnPerson drawn = DrawOne(catalog, place, spec, resolvedName: spec.Name);
            results[i] = drawn;
            if (!string.IsNullOrWhiteSpace(spec.Name))
                reservedNames.Add(drawn.Name);
            else
                needsGeneratedName[i] = true;
        }

        // Pass 2: assign unique generated names in deterministic ordinal Id order, completely independent of roster list order.
        // Saved and pinned names were reserved in Pass 1 so they are never stolen; among fresh draws, the lexically earlier Id
        // keeps its top ranked pair and any later Id takes its next-best available pair.
        List<int> unnamedIndices = [];
        for (int i = 0; i < specs.Count; i++)
            if (needsGeneratedName[i]) unnamedIndices.Add(i);
        unnamedIndices.Sort((a, b) => string.CompareOrdinal(results[a].Id, results[b].Id));

        for (int k = 0; k < unnamedIndices.Count; k++)
        {
            int idx = unnamedIndices[k];
            DrawnPerson person = results[idx];
            string uniqueName = DrawUniqueName(catalog, place.Seed, person.Id, person.People, person.Frame, reservedNames);
            reservedNames.Add(uniqueName);
            results[idx] = person with { Name = uniqueName };
        }

        return results;
    }

    /// <summary>
    /// Draws a single person fresh from the current recipes and <paramref name="place"/> seed.
    /// Does not consult any other resident.
    /// </summary>
    public static DrawnPerson DrawOne(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        PlaceResidentSpec spec,
        string? resolvedName = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(spec);

        if (!catalog.Trades.TryGetValue(spec.Trade, out TradeRecipe? trade))
            throw new InvalidOperationException($"Unknown trade '{spec.Trade}' for resident '{spec.Id}' in '{place.Place}'.");

        string id = spec.Id;
        ulong seed = place.Seed;
        bool isGuard = trade.Guard;

        // 1. People (cultural origin) — strictly separate from allegiance.
        string people;
        bool isOutsider;
        if (!string.IsNullOrWhiteSpace(spec.People))
        {
            people = spec.People;
            isOutsider = !string.Equals(people, place.People, StringComparison.Ordinal);
        }
        else if (!isGuard
            && place.Outsiders is { Share: > 0.0, From.Count: > 0 } outsiders
            && KeyedDraw.Chance(seed, id, "outsider", outsiders.Share))
        {
            people = KeyedDraw.PickWeighted(seed, id, "people", BuildWeights(outsiders.From));
            isOutsider = !string.Equals(people, place.People, StringComparison.Ordinal);
        }
        else
        {
            people = place.People;
            isOutsider = false;
        }

        // Origin supplies a distribution, never a rule about where someone
        // may live. A pinned finish can also identify its ancestry.
        string? ancestry = spec.Ancestry;
        if (ancestry is null && catalog.Ancestries is { } families && (spec.Glaze != null || spec.Tide != null || spec.Horns != null))
            ancestry = families.Where(pair =>
                    (spec.Glaze != null && pair.Value.Glazes?.ContainsKey(spec.Glaze) == true)
                    || (spec.Tide != null && pair.Value.Tides?.ContainsKey(spec.Tide) == true)
                    || (spec.Horns != null && pair.Value.Horns?.ContainsKey(spec.Horns) == true))
                .Select(pair => pair.Key).Order(StringComparer.Ordinal).FirstOrDefault();
        if (ancestry is null && catalog.AncestryWeights?.TryGetValue(people, out var weights) == true && weights.Count > 0)
            ancestry = KeyedDraw.PickWeighted(seed, id, "ancestry", BuildWeights(weights));
        ancestry ??= "human";
        var family = catalog.Ancestries?.GetValueOrDefault(ancestry);
        string? Paint(string part, Dictionary<string, double>? options) => options is { Count: > 0 }
            ? KeyedDraw.PickWeighted(seed, id, part, BuildWeights(options)) : null;
        string? glaze = spec.Glaze ?? Paint("glaze", family?.Glazes);
        string? tide = spec.Tide ?? Paint("tide", family?.Tides);
        string? horns = spec.Horns ?? Paint("horns", family?.Horns);

        // 2. Actual allegiance — independent of people and coat.
        string allegiance = !string.IsNullOrWhiteSpace(spec.Allegiance)
            ? spec.Allegiance
            : isGuard
                ? place.Guard?.Allegiance ?? place.Allegiance ?? place.People
                : place.Allegiance ?? place.People;

        // 3. Wardrobe set and issued livery.
        string setId = !string.IsNullOrWhiteSpace(spec.Set)
            ? spec.Set
            : isGuard
                ? place.Guard?.Set ?? throw new InvalidOperationException($"Place '{place.Place}' has guard trade '{spec.Trade}' but no guard set.")
                : people;

        if (!catalog.Sets.TryGetValue(setId, out DressSetSpec? dressSet))
            throw new InvalidOperationException($"Unknown wardrobe set '{setId}' for resident '{id}' in '{place.Place}'.");

        // Apply place.Guard.Livery only when wearing the place's own guard set; overriding to another guard set
        // uses that set's own default livery unless spec.Livery is explicitly given.
        bool usesPlaceGuardSet = place.Guard is not null
            && string.Equals(setId, place.Guard.Set, StringComparison.Ordinal);
        string? livery = !string.IsNullOrWhiteSpace(spec.Livery)
            ? spec.Livery
            : usesPlaceGuardSet
                ? place.Guard!.Livery ?? dressSet.Livery
                : dressSet.Livery;

        // 4. Constrain compatible faces & frames from all pinned pieces (frame, face, hair, cut, hat, build, beard)
        // so partial overrides like a hair-only pin never draw an incompatible frame or skull.
        string[] compatibleFaces = ResolveCompatibleFaces(catalog, spec, id, place.Place);
        string frame = ResolveFrame(catalog, seed, id, trade, dressSet, spec, compatibleFaces);
        FrameSpec frameSpec = catalog.Frames[frame];
        string[] frameCompatibleFaces = compatibleFaces
            .Where(faceKey => catalog.Faces[faceKey].Frame == frame)
            .ToArray();
        if (frameCompatibleFaces.Length == 0)
            throw new InvalidOperationException(
                $"Pinned pieces for resident '{id}' in '{place.Place}' leave no compatible face on frame '{frame}'.");

        // 5. Adults-only age and socio-economic means bands.
        AdultAge age = !string.IsNullOrWhiteSpace(spec.Age)
            ? ParseAge(spec.Age)
            : ParseAge(KeyedDraw.PickWeighted(seed, id, "age", ToWeightList(trade.AgeWeights, DefaultAgeWeights)));

        MeansBand means = !string.IsNullOrWhiteSpace(spec.Means)
            ? ParseMeans(spec.Means)
            : ParseMeans(KeyedDraw.PickWeighted(seed, id, "means", ToWeightList(trade.MeansWeights, DefaultMeansWeights)));

        // 6. Face, hair, ink, eyes, build, height (adult age biases face, hair, and ink weights).
        string face = !string.IsNullOrWhiteSpace(spec.Face)
            ? spec.Face
            : PickFace(catalog, seed, id, frameCompatibleFaces, age);
        FaceSpec faceSpec = catalog.Faces[face];

        string hair = !string.IsNullOrWhiteSpace(spec.Hair)
            ? spec.Hair
            : PickHair(catalog, seed, id, faceSpec, age);

        string ink = !string.IsNullOrWhiteSpace(spec.Ink)
            ? spec.Ink
            : PickInk(catalog, seed, id, faceSpec, age);

        string eyes = !string.IsNullOrWhiteSpace(spec.Eyes)
            ? spec.Eyes
            : KeyedDraw.Pick(seed, id, "eyes", catalog.Eyes);

        string build = !string.IsNullOrWhiteSpace(spec.Build)
            ? spec.Build
            : PickBuild(catalog, seed, id, frameSpec);

        int heightCm = spec.HeightCm
            ?? KeyedDraw.RangeInt(seed, id, "height", frame, frameSpec.MinHeightCm, frameSpec.MaxHeightCm);

        // 7. Garment cut, colour/livery, hat, and beard (means biases cut, colour, and hat weights within the trade's valid set).
        (string[] cuts, string[] colours, string[] hats) = ResolveTradeWardrobe(catalog, trade, dressSet, frame);

        string cut = !string.IsNullOrWhiteSpace(spec.Cut)
            ? spec.Cut
            : PickMeansWeighted(seed, id, "cut", cuts, means, catalog.CutMeans);

        string colour = !string.IsNullOrWhiteSpace(spec.Colour)
            ? spec.Colour
            : !string.IsNullOrWhiteSpace(livery)
                ? livery
                : KeyedDraw.Pick(seed, id, "colour", colours);

        string hat = !string.IsNullOrWhiteSpace(spec.Hat)
            ? spec.Hat
            : PickMeansWeighted(seed, id, "hat", hats, means, catalog.HatMeans);

        string beard = horns != null ? "none" : frame == "f"
            ? (!string.IsNullOrWhiteSpace(spec.Beard) ? spec.Beard : "none")
            : !string.IsNullOrWhiteSpace(spec.Beard)
                ? spec.Beard
                : PickBeard(catalog, seed, id, age);

        // 8. Name (drawn if not provided).
        string name = !string.IsNullOrWhiteSpace(resolvedName)
            ? resolvedName
            : DrawSingleName(catalog, seed, id, people, frame);

        return new DrawnPerson(
            Id: id,
            Name: name,
            Trade: spec.Trade,
            Shift: spec.Shift,
            People: people,
            Allegiance: allegiance,
            Set: setId,
            Livery: livery,
            Frame: frame,
            Age: age,
            Means: means,
            Face: face,
            Hair: hair,
            Ink: ink,
            Eyes: eyes,
            Build: build,
            HeightCm: heightCm,
            StatureM: frameSpec.StatureM,
            Cut: cut,
            Colour: colour,
            Hat: hat,
            Beard: beard,
            HomeKind: spec.HomeKind,
            WorkLine: spec.WorkLine ?? trade.DefaultWorkLine,
            RestLine: spec.RestLine ?? trade.DefaultRestLine,
            IsGuard: isGuard,
            IsOutsider: isOutsider,
            Ancestry: ancestry,
            Glaze: glaze,
            Tide: tide,
            Horns: horns,
            Fleece: family?.FleeceByFace?.GetValueOrDefault(face),
            Working: DrawWorking(catalog, seed, id, people, trade, spec.Working));
    }

    // A lifetime of practice can leave a trace. Only a new draw uses origin
    // and trade. Resolve explicit "plain" to the same null as old saves.
    internal static string? DrawWorking(WardrobeCatalog catalog, ulong seed, string id,
        string people, TradeRecipe trade, string? pinned = null)
    {
        if (pinned != null) return pinned == "plain" ? null : pinned;
        if (catalog.WorkingWeights is not { } tables ||
            !(tables.TryGetValue(people, out var weights) || tables.TryGetValue("default", out weights)))
            return null;

        var candidates = new List<(string Key, double Weight)>(weights.Count);
        foreach (var (key, weight) in weights)
        {
            double effective = key == "plain" ? weight : weight * trade.WorkingAffinity;
            if (effective > 0) candidates.Add((key, effective));
        }
        if (candidates.Count == 0) return null;
        string working = KeyedDraw.PickWeighted(seed, id, "working", candidates);
        return working == "plain" ? null : working;
    }

    /// <summary>
    /// Re-dresses an existing person for a new trade while preserving their birth <c>Id</c>, name, body, face, hair,
    /// eyes, people, and age — enforcing that person, job, and clothes are three distinct things.
    /// </summary>
    public static DrawnPerson RedressForTrade(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        DrawnPerson person,
        string newTradeKey,
        string? newShift = null,
        string? overrideSet = null,
        string? overrideLivery = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(person);

        PlaceResidentSpec pinnedBody = new(
            Id: person.Id,
            Trade: newTradeKey,
            Name: person.Name,
            Shift: newShift ?? person.Shift,
            People: person.People,
            Allegiance: person.Allegiance,
            Set: overrideSet,
            Livery: overrideLivery,
            Frame: person.Frame,
            Age: person.Age.ToString().ToLowerInvariant(),
            Means: person.Means.ToString().ToLowerInvariant(),
            Face: person.Face,
            Hair: person.Hair,
            Ink: person.Ink,
            Eyes: person.Eyes,
            Build: person.Build,
            HeightCm: person.HeightCm,
            Beard: person.Beard,
            HomeKind: person.HomeKind,
            Ancestry: person.Ancestry,
            Glaze: person.Glaze,
            Tide: person.Tide,
            Horns: person.Horns,
            Working: person.Working ?? "plain");

        return DrawOne(catalog, place, pinnedBody, resolvedName: person.Name) with { Fleece = person.Fleece };
    }

    /// <summary>
    /// Collects the deduplicated, ordinal-sorted lists of valid cuts, colours, and hats for <paramref name="trade"/>
    /// in <paramref name="dressSet"/> on <paramref name="frame"/>.
    /// </summary>
    public static (string[] Cuts, string[] Colours, string[] Hats) ResolveTradeWardrobe(
        WardrobeCatalog catalog,
        TradeRecipe trade,
        DressSetSpec dressSet,
        string frame)
    {
        HashSet<string> cuts = new(StringComparer.Ordinal);
        HashSet<string> colours = new(StringComparer.Ordinal);
        HashSet<string> hats = new(StringComparer.Ordinal);

        if (trade.RoleSlotsByFrame.TryGetValue(frame, out string[]? slots))
        {
            foreach (string slot in slots)
            {
                if (!dressSet.Roles.TryGetValue(slot, out RoleRecipe? role)) continue;
                int cutsBefore = cuts.Count;
                foreach (string c in role.Cuts)
                    if (catalog.Cuts.TryGetValue(c, out CutSpec? cs) && cs.Frame == frame) cuts.Add(c);
                if (cuts.Count == cutsBefore) continue;
                foreach (string h in role.Hats)
                    if (h == "none" || (catalog.Hats.TryGetValue(h, out HatSpec? hs) && hs.Frame == frame)) hats.Add(h);
                if (role.Colours is { Length: > 0 })
                    foreach (string col in role.Colours) colours.Add(col);
                // Specific trades prefer the first matching role slot (exact match before fallback) so
                // supplemental slots never mix uniforms or hats with fallback roles; broad trades opt into unioning.
                if (!trade.CombineRoleSlots) break;
            }
        }

        if (colours.Count == 0 && !string.IsNullOrWhiteSpace(dressSet.Livery))
            colours.Add(dressSet.Livery);

        if (hats.Count == 0)
            hats.Add("none");

        return (
            cuts.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
            colours.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
            hats.OrderBy(k => k, StringComparer.Ordinal).ToArray());
    }

    internal static List<(PlaceResidentSpec Spec, bool FromNamed)> BuildResidentSpecs(PlacePeopleSpec place)
    {
        List<(PlaceResidentSpec Spec, bool FromNamed)> specs = [];
        if (place.Named is { Length: > 0 })
        {
            for (int i = 0; i < place.Named.Length; i++)
                specs.Add((place.Named[i], true));
        }

        if (place.Trades is { Count: > 0 })
        {
            foreach (string tradeKey in place.Trades.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                int count = place.Trades[tradeKey];
                for (int ordinal = 1; ordinal <= count; ordinal++)
                {
                    string id = CountedResidentId(place.Place, tradeKey, ordinal);
                    specs.Add((new PlaceResidentSpec(Id: id, Trade: tradeKey), false));
                }
            }
        }

        return specs;
    }

    private static string[] ResolveCompatibleFaces(WardrobeCatalog catalog, PlaceResidentSpec spec, string id, string place)
    {
        IEnumerable<string> candidates = !string.IsNullOrWhiteSpace(spec.Face)
            ? (catalog.Faces.ContainsKey(spec.Face)
                ? [spec.Face]
                : throw new InvalidOperationException($"Unknown face '{spec.Face}' for resident '{id}' in '{place}'."))
            : catalog.Faces.Keys;

        string? requiredFrame = null;
        void RequireFrame(string frame, string source)
        {
            if (requiredFrame is not null && requiredFrame != frame)
                throw new InvalidOperationException(
                    $"Incompatible pins for resident '{id}' in '{place}': {source} requires frame '{frame}' but another pin requires '{requiredFrame}'.");
            requiredFrame = frame;
        }

        if (!string.IsNullOrWhiteSpace(spec.Frame))
            RequireFrame(spec.Frame, $"frame '{spec.Frame}'");
        if (!string.IsNullOrWhiteSpace(spec.Face))
            RequireFrame(catalog.Faces[spec.Face].Frame, $"face '{spec.Face}'");
        if (!string.IsNullOrWhiteSpace(spec.Cut) && catalog.Cuts.TryGetValue(spec.Cut, out CutSpec? cutSpec))
            RequireFrame(cutSpec.Frame, $"cut '{spec.Cut}'");
        if (!string.IsNullOrWhiteSpace(spec.Hat) && spec.Hat != "none" && catalog.Hats.TryGetValue(spec.Hat, out HatSpec? hatSpec))
            RequireFrame(hatSpec.Frame, $"hat '{spec.Hat}'");
        if (!string.IsNullOrWhiteSpace(spec.Build))
        {
            foreach ((string fKey, FrameSpec fSpec) in catalog.Frames)
            {
                if (fSpec.Builds.Any(b => b.Key == spec.Build))
                {
                    RequireFrame(fKey, $"build '{spec.Build}'");
                    break;
                }
            }
        }

        List<string> matched = [];
        foreach (string faceKey in candidates.OrderBy(k => k, StringComparer.Ordinal))
        {
            FaceSpec face = catalog.Faces[faceKey];
            if (requiredFrame is not null && face.Frame != requiredFrame) continue;
            if (!string.IsNullOrWhiteSpace(spec.Beard) && spec.Beard != "none" && face.Frame == "f") continue;
            if (!string.IsNullOrWhiteSpace(spec.Hair) && !face.Hair.Contains(spec.Hair, StringComparer.Ordinal)) continue;
            matched.Add(faceKey);
        }

        if (matched.Count == 0)
            throw new InvalidOperationException(
                $"Pinned pieces for resident '{id}' in '{place}' match no compatible face in the catalog.");

        return [.. matched];
    }

    private static string ResolveFrame(
        WardrobeCatalog catalog,
        ulong seed,
        string id,
        TradeRecipe trade,
        DressSetSpec dressSet,
        PlaceResidentSpec spec,
        string[] compatibleFaces)
    {
        if (!string.IsNullOrWhiteSpace(spec.Frame)) return spec.Frame;

        HashSet<string> faceFrames = new(compatibleFaces.Select(f => catalog.Faces[f].Frame), StringComparer.Ordinal);
        IEnumerable<string> candidates = trade.Frames is { Length: > 0 } ? trade.Frames : catalog.Frames.Keys;
        string[] supported = candidates
            .Where(fr => catalog.Frames.ContainsKey(fr)
                && faceFrames.Contains(fr)
                && (ResolveTradeWardrobe(catalog, trade, dressSet, fr).Cuts.Length > 0 || !string.IsNullOrWhiteSpace(spec.Cut)))
            .OrderBy(fr => fr, StringComparer.Ordinal)
            .ToArray();

        if (supported.Length == 0)
            throw new InvalidOperationException(
                $"Trade '{trade.Key}' has no compatible frame in wardrobe set '{dressSet.Id}' matching pinned pieces for '{id}'.");

        return KeyedDraw.Pick(seed, id, "frame", supported);
    }

    private static string PickFace(WardrobeCatalog catalog, ulong seed, string id, string[] compatibleFaces, AdultAge age)
    {
        List<(string Key, double Weight)> weighted = new(compatibleFaces.Length);
        foreach (string key in compatibleFaces)
        {
            FaceSpec face = catalog.Faces[key];
            double weight = age switch
            {
                AdultAge.Older => face.Older ? 3.5 : 1.0,
                AdultAge.Young => face.Older ? 0.35 : 3.0,
                _ => face.Older ? 0.85 : 1.5,
            };
            weighted.Add((key, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, "face", weighted);
    }

    private static string PickHair(WardrobeCatalog catalog, ulong seed, string id, FaceSpec face, AdultAge age)
    {
        List<(string Key, double Weight)> weighted = new(face.Hair.Length);
        foreach (string hair in face.Hair)
        {
            bool olderHair = catalog.OlderHairs?.Contains(hair) == true;
            double weight = age switch
            {
                AdultAge.Older => olderHair ? 3.0 : 1.0,
                AdultAge.Young => olderHair ? 0.2 : 2.0,
                _ => olderHair ? 0.8 : 1.4,
            };
            weighted.Add((hair, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, "hair", weighted);
    }

    private static string PickInk(WardrobeCatalog catalog, ulong seed, string id, FaceSpec face, AdultAge age)
    {
        HashSet<string> pool = new(face.Inks, StringComparer.Ordinal);
        if (age == AdultAge.Older && catalog.OlderInks is not null)
        {
            foreach (string silver in catalog.OlderInks)
                if (catalog.Inks.ContainsKey(silver)) pool.Add(silver);
        }

        List<(string Key, double Weight)> weighted = new(pool.Count);
        foreach (string ink in pool.OrderBy(k => k, StringComparer.Ordinal))
        {
            bool silver = catalog.OlderInks?.Contains(ink) == true;
            double weight = age switch
            {
                AdultAge.Older => silver ? 3.5 : 1.0,
                AdultAge.Young => silver ? 0.25 : 2.5,
                _ => silver ? 0.7 : 1.5,
            };
            weighted.Add((ink, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, "ink", weighted);
    }

    private static string PickBuild(WardrobeCatalog catalog, ulong seed, string id, FrameSpec frameSpec)
    {
        List<(string Key, double Weight)> weighted = new(frameSpec.Builds.Length);
        foreach (FrameBuildSpec b in frameSpec.Builds)
        {
            double w = catalog.BodyWeights.TryGetValue(b.Key, out int raw) ? Math.Max(0, raw) : 1.0;
            weighted.Add((b.Key, w));
        }
        return KeyedDraw.PickWeighted(seed, id, "build", weighted);
    }

    private static string PickBeard(WardrobeCatalog catalog, ulong seed, string id, AdultAge age)
    {
        IReadOnlyDictionary<string, double>? ageMap = catalog.GroomingAgeMultipliers is not null
            && catalog.GroomingAgeMultipliers.TryGetValue(age, out IReadOnlyDictionary<string, double>? found)
            ? found
            : null;
        List<(string Key, double Weight)> weighted = new(catalog.Grooming.Count);
        foreach (string key in catalog.Grooming.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            double baseWeight = Math.Max(0, catalog.Grooming[key]);
            if (baseWeight <= 0.0) continue;
            double ageFactor = ageMap is not null && ageMap.TryGetValue(key, out double mult) ? mult : 1.0;
            weighted.Add((key, baseWeight * ageFactor));
        }
        return KeyedDraw.PickWeighted(seed, id, "beard", weighted);
    }

    private static string PickMeansWeighted(
        ulong seed,
        string id,
        string part,
        string[] candidates,
        MeansBand means,
        IReadOnlyDictionary<string, MeansBand>? tiers)
    {
        if (candidates.Length == 1) return candidates[0];
        List<(string Key, double Weight)> weighted = new(candidates.Length);
        foreach (string key in candidates)
        {
            double weight = 1.0;
            if (tiers is not null && tiers.TryGetValue(key, out MeansBand tier))
            {
                int gap = Math.Abs((int)tier - (int)means);
                weight = gap switch
                {
                    0 => 3.0,
                    1 => 1.5,
                    2 => 0.65,
                    _ => 0.3,
                };
            }
            weighted.Add((key, weight));
        }
        return KeyedDraw.PickWeighted(seed, id, part, weighted);
    }

    private static NamePoolSpec PoolFor(WardrobeCatalog catalog, string people)
    {
        if (catalog.Names.TryGetValue(people, out NamePoolSpec? specific)) return specific;
        if (catalog.Names.TryGetValue("default", out NamePoolSpec? fallback)) return fallback;
        throw new InvalidOperationException($"No name pool registered for '{people}' or 'default'.");
    }

    private static string DrawSingleName(WardrobeCatalog catalog, ulong seed, string id, string people, string frame)
    {
        NamePoolSpec pool = PoolFor(catalog, people);
        string[] given = frame == "f" ? pool.FemaleGiven : pool.MaleGiven;
        string first = KeyedDraw.Pick(seed, id, "given", given);
        string last = KeyedDraw.Pick(seed, id, "surname", pool.Surnames);
        return $"{first} {last}";
    }

    private static string DrawUniqueName(
        WardrobeCatalog catalog,
        ulong seed,
        string id,
        string people,
        string frame,
        HashSet<string> reservedNames)
    {
        NamePoolSpec pool = PoolFor(catalog, people);
        string[] given = KeyedDraw.RankAll(seed, id, "given", frame == "f" ? pool.FemaleGiven : pool.MaleGiven);
        string[] surnames = KeyedDraw.RankAll(seed, id, "surname", pool.Surnames);

        // Try top combinations in expanding rank-sum shells so the person keeps their top surname or given name whenever possible.
        int maxSum = (given.Length - 1) + (surnames.Length - 1);
        for (int sum = 0; sum <= maxSum; sum++)
        {
            int gStart = Math.Max(0, sum - (surnames.Length - 1));
            int gEnd = Math.Min(given.Length - 1, sum);
            for (int g = gStart; g <= gEnd; g++)
            {
                int s = sum - g;
                string candidate = $"{given[g]} {surnames[s]}";
                if (!reservedNames.Contains(candidate))
                    return candidate;
            }
        }

        // Exhausted every distinct given+surname pair in the pool (e.g. a huge crowd): fall back cleanly with a deterministic suffix.
        string baseName = $"{given[0]} {surnames[0]}";
        for (int n = 2; ; n++)
        {
            string fallback = $"{baseName} {n}";
            if (!reservedNames.Contains(fallback)) return fallback;
        }
    }

    private static List<(string Key, double Weight)> BuildWeights(Dictionary<string, double> map) =>
        map.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, kv.Value)).ToList();

    private static IReadOnlyList<(string Key, double Weight)> ToWeightList(
        Dictionary<string, int>? custom,
        (string Key, double Weight)[] fallback)
    {
        if (custom is not { Count: > 0 }) return fallback;
        return custom.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => (kv.Key, (double)kv.Value))
            .ToArray();
    }

    public static AdultAge ParseAge(string value) => value.Trim().ToLowerInvariant() switch
    {
        "young" => AdultAge.Young,
        "adult" => AdultAge.Adult,
        "older" => AdultAge.Older,
        _ => throw new InvalidOperationException($"Unsupported adult age '{value}'. Expected 'young', 'adult', or 'older'."),
    };

    public static MeansBand ParseMeans(string value) => value.Trim().ToLowerInvariant() switch
    {
        "humble" => MeansBand.Humble,
        "modest" => MeansBand.Modest,
        "comfortable" => MeansBand.Comfortable,
        "wealthy" => MeansBand.Wealthy,
        _ => throw new InvalidOperationException($"Unsupported means band '{value}'. Expected 'humble', 'modest', 'comfortable', or 'wealthy'."),
    };
}
