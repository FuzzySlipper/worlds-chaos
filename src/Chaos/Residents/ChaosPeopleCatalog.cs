using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Chaos.Field;
using Chaos.Towns;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Residents;
using RustyWorlds.Towns;

namespace Chaos.Residents;

/// <summary>Chaos-specific ancestry and trait keys over canonical <see cref="RustyWorlds.Residents"/>.</summary>
internal static class ChaosTraits
{
    internal const string HumanAncestry = "human";
    internal const string PorcelainAncestry = "porcelain";
    internal const string TwoSightedAncestry = "two_sighted";
    internal const string RiverAncestry = "river";

    internal const string GlazeKey = "glaze";
    internal const string TideKey = "tide";
    internal const string HornsKey = "horns";
    internal const string FleeceKey = "fleece";
    internal const string WorkingKey = "working";

    internal static string? Glaze(this DrawnPerson p) => p.Trait(GlazeKey);
    internal static string? Tide(this DrawnPerson p) => p.Trait(TideKey);
    internal static string? Horns(this DrawnPerson p) => p.Trait(HornsKey);
    internal static string? Fleece(this DrawnPerson p) => p.Trait(FleeceKey);
    internal static string? Working(this DrawnPerson p) => p.Trait(WorkingKey);

    internal static DrawnPerson WithGlaze(this DrawnPerson p, string? glaze) => p.WithTrait(GlazeKey, glaze);
    internal static DrawnPerson WithTide(this DrawnPerson p, string? tide) => p.WithTrait(TideKey, tide);
    internal static DrawnPerson WithHorns(this DrawnPerson p, string? horns) => p.WithTrait(HornsKey, horns);
    internal static DrawnPerson WithFleece(this DrawnPerson p, string? fleece) => p.WithTrait(FleeceKey, fleece);
    internal static DrawnPerson WithWorking(this DrawnPerson p, string? working) => p.WithTrait(WorkingKey, working);

    internal static PlaceResidentSpec WithGlaze(this PlaceResidentSpec s, string? glaze) => s.WithTrait(GlazeKey, glaze);
    internal static PlaceResidentSpec WithTide(this PlaceResidentSpec s, string? tide) => s.WithTrait(TideKey, tide);
    internal static PlaceResidentSpec WithHorns(this PlaceResidentSpec s, string? horns) => s.WithTrait(HornsKey, horns);
    internal static PlaceResidentSpec WithFleece(this PlaceResidentSpec s, string? fleece) => s.WithTrait(FleeceKey, fleece);
    internal static PlaceResidentSpec WithWorking(this PlaceResidentSpec s, string? working) => s.WithTrait(WorkingKey, working);

    /// <summary>Maps legacy saved people whose JSON omitted <c>ancestry</c> (deserializing as <c>"default"</c>) back to <see cref="HumanAncestry"/>.</summary>
    internal static DrawnPerson NormalizeSaved(DrawnPerson p) =>
        string.Equals(p.Ancestry, "default", StringComparison.Ordinal) ? p with { Ancestry = HumanAncestry } : p;
}

internal sealed record TradeCatalogueDocument(
    Dictionary<string, TradeRecipe> Trades,
    Dictionary<string, string>? CutMeans = null,
    Dictionary<string, string>? HatMeans = null,
    Dictionary<string, Dictionary<string, double>>? GroomingAgeMultipliers = null);

internal sealed record NameCatalogueDocument(
    Dictionary<string, NamePoolSpec> Pools);

/// <summary>
/// Chaos-specific adapter bridging <c>content/atelier/village/roster.json</c>, <c>bodies.json</c>,
/// <c>content/atelier/wardrobe.json</c>, <c>content/places/trades.json</c>, <c>content/places/names.json</c>,
/// and <c>content/places/*.json</c> onto the Chaos-free <see cref="WardrobeCatalog"/> core.
/// </summary>
internal sealed class ChaosPeopleCatalog
{
    private static readonly HashSet<string> OlderInkKeys = new(["salt", "pewter", "iron"], StringComparer.Ordinal);
    private static readonly HashSet<string> OlderHairKeys = new(["thinning", "balding", "receding"], StringComparer.Ordinal);

    internal static string GlazeTexture(string face, string glaze) => $"atelier/village/porcelain/{face}-{glaze}.png";
    internal static string TideTexture(string face, string tide) => $"atelier/village/soundings/{face}-{tide}.png";
    internal static string[] TidePieces(string frame, string tide) =>
        [$"atelier/village/soundings/{tide}-eyes.png", $"atelier/village/soundings/{tide}-fans.png", $"atelier/village/soundings/fans-{frame}.glb"];

    internal static readonly WardrobeAssetLayout AssetLayout = new(
        FaceModel: face => $"atelier/village/{face}.glb",
        FaceTexture: face => $"atelier/village/{face}.png",
        FaceDryTexture: face => $"atelier/village/{face}-dry.png",
        HairModel: (face, hair) => $"atelier/village/{face}-{hair}.glb",
        CutModel: cut => $"atelier/village/{cut}.glb",
        FabricTexture: fabric => $"atelier/village/{fabric}.png",
        TrimTexture: trims => $"atelier/village/{trims}.png",
        HatModel: hat => $"atelier/village/hats/{hat}.glb",
        HatTexture: hat => $"atelier/village/hats/{hat}.png",
        BeardModel: beard => $"atelier/village/groom/{beard}.glb",
        EyeTexture: eye => $"atelier/eyes/{eye}.png",
        FitPieces: ChaosFittings.Apply,
        ValidateCustomAssets: ValidateCustomAssets);

    internal const string Hours = "atelier/village/hours/";
    private static IEnumerable<string> WorkingAssets(WardrobeCatalog catalog)
    {
        foreach (string face in catalog.Faces.Keys)
        {
            yield return $"{Hours}stars-{face}.png";
            yield return $"{Hours}eclipse-{face}.png";
            yield return $"{Hours}stars-wind-{face}.png";
            yield return $"{Hours}eclipse-wind-{face}.png";
        }
        foreach (string fabric in catalog.Cuts.Select(c => c.Value.Pattern ?? c.Key).Distinct())
            yield return $"{Hours}hand-{fabric}.png";
        foreach (string frame in catalog.Frames.Keys)
            yield return $"{Hours}sun-{frame}.glb";
        yield return Hours + "sun.png";
    }

    private static void ValidateCustomAssets(WardrobeCatalog catalog, Func<string, bool> assetExists, List<ValidationIssue> issues)
    {
        void Check(string scope, string path)
        {
            if (!assetExists(path))
                issues.Add(new(ValidationSeverity.Error, scope, $"Missing asset '{path}'."));
        }

        foreach (string path in WorkingAssets(catalog))
            Check("workings", path);

        if (catalog.Ancestries is not { } families) return;

        if (families.TryGetValue(ChaosTraits.PorcelainAncestry, out AncestrySpec? porcelain)
            && porcelain.Traits?.TryGetValue(ChaosTraits.GlazeKey, out IReadOnlyDictionary<string, double>? glazes) == true)
        {
            foreach (string glaze in glazes.Keys)
                foreach (string face in catalog.Faces.Keys)
                    Check(ChaosTraits.PorcelainAncestry, GlazeTexture(face, glaze));
        }

        if (families.TryGetValue(ChaosTraits.RiverAncestry, out AncestrySpec? river)
            && river.Traits?.TryGetValue(ChaosTraits.TideKey, out IReadOnlyDictionary<string, double>? tides) == true)
        {
            foreach (string tide in tides.Keys)
            {
                foreach (string face in catalog.Faces.Keys)
                    Check(ChaosTraits.RiverAncestry, TideTexture(face, tide));
                foreach (string frame in catalog.Frames.Keys)
                    foreach (string path in TidePieces(frame, tide))
                        Check(ChaosTraits.RiverAncestry, path);
            }
        }
    }

    internal static readonly IReadOnlyDictionary<string, GoodFor> WorkplaceGoods = new Dictionary<string, GoodFor>(StringComparer.Ordinal)
    {
        ["watch"] = ChaosTownGood.Watch,
        ["port_work"] = ChaosTownGood.PortWork,
        ["trade_work"] = ChaosTownGood.TradeWork,
        ["market"] = ChaosTownGood.Market,
        ["shelter"] = ChaosTownGood.Shelter,
        ["stand"] = ChaosTownGood.Stand,
    };

    internal WardrobeCatalog Catalog { get; }

    internal OrchardCast Roster { get; }

    private ChaosPeopleCatalog(WardrobeCatalog catalog, OrchardCast roster) => (Catalog, Roster) = (catalog, roster);

    internal static ChaosPeopleCatalog Load(IEngineContext engine) => Load(engine, OrchardCast.Load(engine));

    internal static ChaosPeopleCatalog Load(IEngineContext engine, OrchardCast roster)
    {
        ResidentWardrobe wardrobe = ResidentWardrobe.Load(engine);
        TradeCatalogueDocument tradesDoc = ReadContent(engine, "places/trades.json", ChaosWebJson.Default.TradeCatalogueDocument);
        NameCatalogueDocument namesDoc = ReadContent(engine, "places/names.json", ChaosWebJson.Default.NameCatalogueDocument);
        return FromSources(roster, wardrobe, tradesDoc, namesDoc);
    }

    internal static ChaosPeopleCatalog FromSources(
        OrchardCast roster,
        ResidentWardrobe wardrobe,
        TradeCatalogueDocument tradesDoc,
        NameCatalogueDocument namesDoc)
    {
        Dictionary<string, FrameSpec> frames = new(StringComparer.Ordinal);
        foreach ((string frameKey, OrchardFrame f) in roster.Frames)
        {
            (int minCm, int maxCm) = frameKey == "f" ? (155, 173) : (166, 184);
            frames[frameKey] = new FrameSpec(
                f.StatureM,
                f.Builds.Select(b => new FrameBuildSpec(b.Key, b.Name)).ToArray(),
                minCm,
                maxCm);
        }

        Dictionary<string, FaceSpec> faces = new(StringComparer.Ordinal);
        foreach ((string faceKey, OrchardHead h) in roster.Faces)
        {
            bool older = h.Inks.All(ink => OlderInkKeys.Contains(ink));
            faces[faceKey] = new FaceSpec(h.Frame, h.Skin, h.Hair, h.Inks, Older: older);
        }

        Dictionary<string, CutSpec> cuts = new(StringComparer.Ordinal);
        foreach ((string cutKey, OrchardCut c) in roster.Cuts)
            cuts[cutKey] = new CutSpec(c.Frame, c.Label, c.Base, c.Pattern, c.Uniform, c.Trims, c.Panel, c.BoundLegs, c.Shoes);

        Dictionary<string, HatSpec> hats = new(StringComparer.Ordinal);
        foreach ((string hatKey, OrchardHat h) in roster.Hats)
            hats[hatKey] = new HatSpec(h.Frame, h.Label, h.Fit, h.Shade, h.Uniform);

        // Build unified dress sets: the rural base set from roster.People plus every named set in roster.Sets.
        Dictionary<string, DressSetSpec> sets = new(StringComparer.Ordinal);
        Dictionary<string, RoleRecipe> ruralRoles = new(StringComparer.Ordinal);
        foreach (OrchardJob job in roster.People)
            ruralRoles[job.Id] = new RoleRecipe(job.Trade, job.Cuts, job.Hats, job.Colours);
        sets["rural"] = new DressSetSpec("rural", "Rural Valley", "rural", ruralRoles);

        foreach ((string setId, TownDress dress) in roster.Sets)
        {
            Dictionary<string, RoleRecipe> roles = new(StringComparer.Ordinal);
            foreach ((string slotId, TownRole role) in dress.Roles)
                roles[slotId] = new RoleRecipe(role.Trade, role.Cuts, role.Hats, role.Colours);
            string setKind = setId.EndsWith("_fire", StringComparison.Ordinal)
                ? "service"
                : !string.IsNullOrWhiteSpace(dress.Livery)
                    ? "guard"
                    : "civilian";
            sets[setId] = new DressSetSpec(setId, dress.Label, dress.District, roles, dress.Livery, dress.Liveries, setKind);
        }

        Dictionary<string, TradeRecipe> trades = new(StringComparer.Ordinal);
        foreach ((string key, TradeRecipe recipe) in tradesDoc.Trades)
            trades[key] = recipe with { Key = key };

        Dictionary<string, MeansBand> cutMeans = ParseMeansMap(tradesDoc.CutMeans);
        Dictionary<string, MeansBand> hatMeans = ParseMeansMap(tradesDoc.HatMeans);
        Dictionary<AdultAge, IReadOnlyDictionary<string, double>> groomingAge = ParseGroomingAgeMap(tradesDoc.GroomingAgeMultipliers);

        string[] eyes = wardrobe.Eyes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();

        Dictionary<string, IReadOnlyDictionary<string, double>> ancestryWeights =
            roster.AncestryWeights.ToDictionary(
                k => k.Key,
                k => (IReadOnlyDictionary<string, double>)new Dictionary<string, double>(k.Value, StringComparer.Ordinal),
                StringComparer.Ordinal);
        Dictionary<string, IReadOnlyDictionary<string, double>> workingWeights =
            roster.WorkingWeights.ToDictionary(
                k => k.Key,
                k => (IReadOnlyDictionary<string, double>)new Dictionary<string, double>(k.Value, StringComparer.Ordinal),
                StringComparer.Ordinal);

        WardrobeCatalog catalog = new(
            Frames: frames,
            Faces: faces,
            Cuts: cuts,
            Hats: hats,
            Inks: roster.Inks,
            Colours: roster.Colours,
            Eyes: eyes,
            BodyWeights: roster.BodyWeights,
            Grooming: roster.Grooming,
            Sets: sets,
            Trades: trades,
            Names: namesDoc.Pools,
            CutMeans: cutMeans,
            HatMeans: hatMeans,
            OlderInks: OlderInkKeys,
            OlderHairs: OlderHairKeys,
            GroomingAgeMultipliers: groomingAge,
            DefaultAncestry: ChaosTraits.HumanAncestry,
            AncestryWeights: ancestryWeights,
            Ancestries: new Dictionary<string, AncestrySpec>(StringComparer.Ordinal)
            {
                [ChaosTraits.HumanAncestry] = new(),
                [ChaosTraits.PorcelainAncestry] = new(
                    Traits: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        [ChaosTraits.GlazeKey] = roster.Porcelain.ToDictionary(k => k.Key, k => (double)k.Value.Weight, StringComparer.Ordinal),
                    }),
                [ChaosTraits.TwoSightedAncestry] = new(
                    Traits: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        [ChaosTraits.HornsKey] = roster.Horns.Keys.ToDictionary(k => k, _ => 1d, StringComparer.Ordinal),
                    },
                    FaceTraits: new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
                    {
                        [ChaosTraits.FleeceKey] = roster.Fleeces.SelectMany(pair => pair.Value.Faces.Select(face => (face, pair.Key)))
                            .ToDictionary(pair => pair.face, pair => pair.Key, StringComparer.Ordinal),
                    },
                    SuppressBeard: true),
                [ChaosTraits.RiverAncestry] = new(
                    Traits: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        [ChaosTraits.TideKey] = roster.Soundings.Keys.ToDictionary(k => k, _ => 1d, StringComparer.Ordinal),
                    }),
            },
            TraitGroups: new Dictionary<string, TraitGroupSpec>(StringComparer.Ordinal)
            {
                [ChaosTraits.WorkingKey] = new TraitGroupSpec(
                    Key: ChaosTraits.WorkingKey,
                    Values: roster.Workings.Keys.ToHashSet(StringComparer.Ordinal),
                    WeightsByOrigin: workingWeights,
                    NoneKey: "plain",
                    IncludeInTwinCheck: true),
            });

        return new ChaosPeopleCatalog(catalog, roster);
    }

    // Supply an already drawn look to the fitted renderer. Never roll a second
    // head or let a change of uniform choose the wearer's ancestry.
    internal static OrchardLook Fit(DrawnPerson p) =>
        new(p.Id, p.Trade, p.Face, p.Hair, p.Ink, p.Cut, p.Colour, p.Eyes, p.HeightCm, p.Frame == "f",
            p.Build, p.Beard, p.StatureM, p.Hat, Glaze: p.Glaze(), Tide: p.Tide(),
            Horns: p.Horns(), Fleece: p.Fleece(), TallNeck: p.Horns() != null, Working: p.Working());

    internal static PlacePeopleSpec LoadPlace(IEngineContext engine, string placeIdOrPath)
    {
        string path = placeIdOrPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? placeIdOrPath
            : $"places/{placeIdOrPath}.json";
        return ReadContent(engine, path, ChaosWebJson.Default.PlacePeopleSpec);
    }

    internal static bool TryLoadPlace(IEngineContext engine, string placeIdOrPath, [NotNullWhen(true)] out PlacePeopleSpec? spec)
    {
        string path = placeIdOrPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? placeIdOrPath
            : $"places/{placeIdOrPath}.json";
        try
        {
            spec = ReadContent(engine, path, ChaosWebJson.Default.PlacePeopleSpec);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            spec = null;
            return false;
        }
    }

    internal static IReadOnlyList<PlacePeopleSpec> LoadAllPlaces(IEngineContext engine)
    {
        List<PlacePeopleSpec> places = new(PlaceContentManifest.Entries.Length);
        foreach (string entry in PlaceContentManifest.Entries)
            places.Add(ReadContent(engine, entry, ChaosWebJson.Default.PlacePeopleSpec));
        return places;
    }

    /// <summary>
    /// Converts what <paramref name="person"/> wears into a <see cref="PerceivedSide"/> for
    /// <see cref="Sides.TakenFor"/> (#13237): witnesses read the wearer's coat/set, not their private allegiance.
    /// </summary>
    internal PerceivedSide PerceivedSideOf(DrawnPerson person) =>
        PerceivedSide.OfSide(PlacePeopleGenerator.PerceivedSideOf(Catalog, person));

    /// <summary>
    /// Runs the full cross-set and cross-place validation check against real content assets in <paramref name="engine"/>.
    /// </summary>
    internal ValidationReport ValidateAll(IEngineContext engine, IReadOnlyList<PlacePeopleSpec>? places = null)
    {
        IReadOnlyList<PlacePeopleSpec> targets = places ?? LoadAllPlaces(engine);
        Dictionary<string, bool> existsCache = new(StringComparer.Ordinal);
        bool Exists(string path)
        {
            if (existsCache.TryGetValue(path, out bool found)) return found;
            try
            {
                using ContentReference r = engine.Content.OpenReference(new(path));
                found = engine.Content.ReadReferenceInfo(r).Span[0].ByteLength > 0;
            }
            catch
            {
                found = false;
            }
            existsCache[path] = found;
            return found;
        }
        return WardrobeValidator.ValidateAll(Catalog, targets, AssetLayout, Exists);
    }

    internal static T ReadContent<T>(IEngineContext engine, string path, JsonTypeInfo<T> typeInfo)
    {
        try
        {
            using ContentReference source = engine.Content.OpenReference(new(path));
            uint length = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
            return JsonSerializer.Deserialize(engine.Content.ReadBytes(new(source, 0, length)).Span, typeInfo)
                ?? throw new InvalidOperationException($"Failed to deserialize content '{path}'.");
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            using Stream? embedded = typeof(ChaosPeopleCatalog).Assembly.GetManifestResourceStream(path);
            if (embedded is null) throw;
            return JsonSerializer.Deserialize(embedded, typeInfo)
                ?? throw new InvalidOperationException($"Failed to deserialize embedded content '{path}'.");
        }
    }

    private static Dictionary<string, MeansBand> ParseMeansMap(Dictionary<string, string>? raw)
    {
        Dictionary<string, MeansBand> map = new(StringComparer.Ordinal);
        if (raw is null) return map;
        foreach ((string key, string value) in raw)
            map[key] = PlacePeopleGenerator.ParseMeans(value);
        return map;
    }

    private static Dictionary<AdultAge, IReadOnlyDictionary<string, double>> ParseGroomingAgeMap(
        Dictionary<string, Dictionary<string, double>>? raw)
    {
        Dictionary<AdultAge, IReadOnlyDictionary<string, double>> map = [];
        if (raw is null) return map;
        foreach ((string ageKey, Dictionary<string, double> weights) in raw)
            map[PlacePeopleGenerator.ParseAge(ageKey)] = new Dictionary<string, double>(weights, StringComparer.Ordinal);
        return map;
    }
}
