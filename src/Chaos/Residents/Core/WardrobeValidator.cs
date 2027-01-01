using System.Globalization;

namespace Chaos.Residents.Core;

public enum ValidationSeverity
{
    Error,
    Warning,
}

public sealed record ValidationIssue(
    ValidationSeverity Severity,
    string Scope,
    string Message);

public sealed record TwinPair(
    string Place,
    string FirstId,
    string SecondId,
    string Face,
    string Hair,
    string Cut);

public sealed record ValidationReport(
    IReadOnlyList<ValidationIssue> Issues,
    IReadOnlyList<TwinPair> Twins)
{
    public bool IsValid => !Issues.Any(i => i.Severity == ValidationSeverity.Error);
    public IEnumerable<ValidationIssue> Errors => Issues.Where(i => i.Severity == ValidationSeverity.Error);
    public IEnumerable<ValidationIssue> Warnings => Issues.Where(i => i.Severity == ValidationSeverity.Warning);
}

/// <summary>
/// Maps catalog piece keys to content asset paths so <see cref="WardrobeValidator"/> remains
/// independent of any game's folder layout.
/// </summary>
public sealed record WardrobeAssetLayout(
    Func<string, string> FaceModel,
    Func<string, string> FaceTexture,
    Func<string, string> FaceDryTexture,
    Func<string, string, string> HairModel,
    Func<string, string> CutModel,
    Func<string, string> FabricTexture,
    Func<string, string> TrimTexture,
    Func<string, string> HatModel,
    Func<string, string> HatTexture,
    Func<string, string> BeardModel,
    Func<string, string> EyeTexture,
    Func<string, string, string>? GlazeTexture = null,
    Func<string, string, string>? TideTexture = null,
    Func<string, string, string[]>? TidePieces = null,
    Func<WardrobeCatalog, IEnumerable<string>>? WorkingAssets = null,
    Action<DrawnPerson, CutSpec, List<PieceSpec>>? FitPieces = null);

/// <summary>
/// Full cross-set and cross-place validation check: confirms every referenced asset exists,
/// every piece fits its frame, every combination can be worn together, every trade works across
/// every applicable wardrobe set, and reports any visual twins (same face, finish, hair, and cut) in a place.
/// </summary>
public static class WardrobeValidator
{
    public const int MinAdultHeightCm = 140;
    public const int MaxAdultHeightCm = 215;

    public static ValidationReport ValidateAll(
        WardrobeCatalog catalog,
        IReadOnlyList<PlacePeopleSpec> places,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(assetExists);

        List<ValidationIssue> issues = [];
        List<TwinPair> twins = [];

        ValidateCatalog(catalog, layout, assetExists, issues);
        foreach (PlacePeopleSpec place in places)
            ValidatePlace(catalog, place, layout, assetExists, issues, twins);

        return new ValidationReport(issues, twins);
    }

    public static void ValidateCatalog(
        WardrobeCatalog catalog,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists,
        List<ValidationIssue> issues)
    {
        void Error(string scope, string message) => issues.Add(new(ValidationSeverity.Error, scope, message));

        // 1. Frames & body weights
        HashSet<string> allBuildKeys = new(StringComparer.Ordinal);
        foreach ((string frameId, FrameSpec frame) in catalog.Frames)
        {
            if (frame.StatureM <= 0f) Error($"frame:{frameId}", "Frame stature must be positive.");
            if (frame.Builds.Length == 0) Error($"frame:{frameId}", "Frame has no builds.");
            foreach (FrameBuildSpec b in frame.Builds) allBuildKeys.Add(b.Key);
        }
        foreach (string buildKey in catalog.BodyWeights.Keys)
            if (!allBuildKeys.Contains(buildKey))
                Error($"bodyWeights:{buildKey}", $"Body weight references unknown build '{buildKey}'.");

        // 2. Inks & colours
        foreach ((string inkId, string hex) in catalog.Inks)
            if (!IsHexColor(hex)) Error($"ink:{inkId}", $"Ink '{inkId}' has invalid hex colour '{hex}'.");

        foreach ((string colId, string[] palette) in catalog.Colours)
        {
            if (palette.Length < 3) Error($"colour:{colId}", $"Colour '{colId}' needs at least 3 hex entries.");
            for (int i = 0; i < palette.Length; i++)
                if (!IsHexColor(palette[i])) Error($"colour:{colId}", $"Colour '{colId}[{i}]' is invalid hex '{palette[i]}'.");
        }

        if (layout.WorkingAssets != null)
            foreach (string path in layout.WorkingAssets(catalog))
                CheckAsset("workings", path, assetExists, issues);
        if (catalog.WorkingWeights != null)
            foreach (var (origin, weights) in catalog.WorkingWeights)
            {
                string scope = $"workingWeights:{origin}";
                if (origin != "default" && !catalog.Sets.ContainsKey(origin)) Error(scope, "Unknown origin.");
                if (!weights.Values.Any(w => w > 0)) Error(scope, "No positive weight.");
                foreach (var (key, weight) in weights)
                {
                    if (key != "plain" && catalog.Workings?.Contains(key) != true)
                        Error(scope, $"Unknown working '{key}'.");
                    if (weight < 0 || !double.IsFinite(weight)) Error(scope, $"Invalid weight for '{key}'.");
                }
            }

        if (catalog.Ancestries is { } families)
        {
            if (catalog.AncestryWeights != null)
                foreach (var (origin, weights) in catalog.AncestryWeights)
                {
                    if (!catalog.Sets.ContainsKey(origin)) Error(origin, "Unknown origin for ancestry weights.");
                    if (!weights.Values.Any(w => w > 0)) Error(origin, "No ancestry has positive weight.");
                    foreach (string key in weights.Keys)
                        if (!families.ContainsKey(key)) Error(origin, $"Unknown ancestry '{key}'.");
                }
            foreach (var (ancestry, family) in families)
            {
                void CheckPaint(string kind, Dictionary<string, double>? paints, Func<string, string, string>? texture)
                {
                    if (paints == null) return;
                    if (!paints.Values.Any(w => w > 0)) Error(ancestry, $"No {kind} has positive weight.");
                    if (texture == null) return;
                    foreach (string paint in paints.Keys)
                        foreach (string face in catalog.Faces.Keys)
                            CheckAsset(ancestry, texture(face, paint), assetExists, issues);
                }
                CheckPaint("glaze", family.Glazes, layout.GlazeTexture);
                CheckPaint("tide", family.Tides, layout.TideTexture);
                CheckPaint("horn type", family.Horns, null);
                if (family.Horns != null)
                    foreach (string face in catalog.Faces.Keys)
                        if (family.FleeceByFace?.ContainsKey(face) != true)
                            Error(ancestry, $"No fleece for '{face}'.");
                if (family.Tides == null || layout.TidePieces == null) continue;
                foreach (string tide in family.Tides.Keys)
                    foreach (string frame in catalog.Frames.Keys)
                        foreach (string path in layout.TidePieces(frame, tide))
                            CheckAsset(ancestry, path, assetExists, issues);
            }
        }

        // 3. Eyes
        if (catalog.Eyes.Count == 0) Error("eyes", "Catalog has no eye paints.");
        foreach (string eye in catalog.Eyes)
        {
            string path = layout.EyeTexture(eye);
            if (!assetExists(path)) Error($"eye:{eye}", $"Missing eye texture '{path}'.");
        }

        // 4. Grooming (beards)
        foreach (string beard in catalog.Grooming.Keys)
        {
            if (beard == "none") continue;
            string path = layout.BeardModel(beard);
            if (!assetExists(path)) Error($"groom:{beard}", $"Missing beard mesh '{path}'.");
        }

        // 5. Faces & skull-fitted hair
        foreach ((string faceId, FaceSpec face) in catalog.Faces)
        {
            if (!catalog.Frames.ContainsKey(face.Frame))
                Error($"face:{faceId}", $"Face '{faceId}' references unknown frame '{face.Frame}'.");
            if (!IsHexColor(face.Skin))
                Error($"face:{faceId}", $"Face '{faceId}' has invalid skin hex '{face.Skin}'.");
            if (face.Hair.Length == 0)
                Error($"face:{faceId}", $"Face '{faceId}' has no hairstyles.");
            if (face.Inks.Length == 0)
                Error($"face:{faceId}", $"Face '{faceId}' has no hair inks.");

            CheckAsset($"face:{faceId}", layout.FaceModel(faceId), assetExists, issues);
            CheckAsset($"face:{faceId}", layout.FaceTexture(faceId), assetExists, issues);
            CheckAsset($"face:{faceId}", layout.FaceDryTexture(faceId), assetExists, issues);

            foreach (string hair in face.Hair)
                CheckAsset($"face:{faceId}", layout.HairModel(faceId, hair), assetExists, issues);
            foreach (string ink in face.Inks)
                if (!catalog.Inks.ContainsKey(ink))
                    Error($"face:{faceId}", $"Face '{faceId}' references unknown ink '{ink}'.");
        }

        // 6. Cuts
        foreach ((string cutId, CutSpec cut) in catalog.Cuts)
        {
            if (!catalog.Frames.ContainsKey(cut.Frame))
                Error($"cut:{cutId}", $"Cut '{cutId}' references unknown frame '{cut.Frame}'.");
            if (!catalog.Faces.TryGetValue(cut.BaseFace, out FaceSpec? baseFace))
                Error($"cut:{cutId}", $"Cut '{cutId}' references unknown base face '{cut.BaseFace}'.");
            else if (baseFace.Frame != cut.Frame)
                Error($"cut:{cutId}", $"Cut '{cutId}' frame '{cut.Frame}' does not match base face '{cut.BaseFace}' frame '{baseFace.Frame}'.");

            CheckAsset($"cut:{cutId}", layout.CutModel(cutId), assetExists, issues);
            CheckAsset($"cut:{cutId}", layout.FabricTexture(cut.Pattern ?? cutId), assetExists, issues);
            if (cut.Pattern is not null)
                CheckAsset($"cut:{cutId}", layout.TrimTexture(cut.Trims), assetExists, issues);
        }

        // 7. Hats
        foreach ((string hatId, HatSpec hat) in catalog.Hats)
        {
            if (!catalog.Frames.ContainsKey(hat.Frame))
                Error($"hat:{hatId}", $"Hat '{hatId}' references unknown frame '{hat.Frame}'.");
            CheckAsset($"hat:{hatId}", layout.HatModel(hatId), assetExists, issues);
            CheckAsset($"hat:{hatId}", layout.HatTexture(hatId), assetExists, issues);
        }

        // 8. Sets & their roles
        foreach ((string setId, DressSetSpec set) in catalog.Sets)
        {
            bool isLiverySet = !string.IsNullOrWhiteSpace(set.Livery);
            if (isLiverySet && !catalog.Colours.ContainsKey(set.Livery!))
                Error($"set:{setId}", $"Set '{setId}' references unknown livery colour '{set.Livery}'.");
            if (set.Liveries is not null)
            {
                foreach (string liv in set.Liveries)
                    if (!catalog.Colours.ContainsKey(liv))
                        Error($"set:{setId}", $"Set '{setId}' references unknown livery '{liv}' in liveries.");
            }

            foreach ((string slotId, RoleRecipe role) in set.Roles)
            {
                string scope = $"set:{setId}/{slotId}";
                if (role.Cuts.Length == 0) Error(scope, "Role defines no cuts.");
                string? expectedFrame = null;
                foreach (string cutId in role.Cuts)
                {
                    if (!catalog.Cuts.TryGetValue(cutId, out CutSpec? cut))
                        Error(scope, $"Role references unknown cut '{cutId}'.");
                    else
                    {
                        expectedFrame ??= cut.Frame;
                        if (cut.Frame != expectedFrame)
                            Error(scope, $"Role mixes frames: cut '{cutId}' is '{cut.Frame}' vs '{expectedFrame}'.");
                    }
                }
                foreach (string hatId in role.Hats)
                {
                    if (hatId == "none") continue;
                    if (!catalog.Hats.TryGetValue(hatId, out HatSpec? hat))
                        Error(scope, $"Role references unknown hat '{hatId}'.");
                    else if (expectedFrame is not null && hat.Frame != expectedFrame)
                        Error(scope, $"Hat '{hatId}' frame '{hat.Frame}' does not match role cut frame '{expectedFrame}'.");
                }
                if (role.Colours is { Length: > 0 })
                {
                    foreach (string col in role.Colours)
                        if (!catalog.Colours.ContainsKey(col))
                            Error(scope, $"Role references unknown colour '{col}'.");
                }
                else if (!isLiverySet)
                {
                    Error(scope, "Non-livery role defines no colours.");
                }
            }
        }

        // 9. Trades across all compatible sets & both frames
        foreach ((string tradeKey, TradeRecipe trade) in catalog.Trades)
        {
            string scope = $"trade:{tradeKey}";
            string[] frames = trade.Frames is { Length: > 0 } ? trade.Frames : catalog.Frames.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            if (trade.WorkingAffinity < 0 || !double.IsFinite(trade.WorkingAffinity))
                Error(scope, "Working affinity must be a non-negative multiplier.");
            if (frames.Length == 0) Error(scope, "Trade allows no frames.");

            foreach (string frame in frames)
            {
                if (!catalog.Frames.ContainsKey(frame))
                {
                    Error(scope, $"Trade references unknown frame '{frame}'.");
                    continue;
                }
                if (!trade.RoleSlotsByFrame.TryGetValue(frame, out string[]? slots) || slots.Length == 0)
                {
                    Error(scope, $"Trade has no role slot mapping for frame '{frame}'.");
                    continue;
                }

                foreach ((string setId, DressSetSpec set) in catalog.Sets)
                {
                    string requiredKind = trade.Guard ? "guard" : "civilian";
                    if (!string.Equals(set.SetKind, requiredKind, StringComparison.Ordinal)) continue;
                    (string[] cuts, string[] colours, string[] hats) = PlacePeopleGenerator.ResolveTradeWardrobe(catalog, trade, set, frame);
                    if (cuts.Length == 0)
                        Error(scope, $"Trade '{tradeKey}' yields no cuts for frame '{frame}' in set '{setId}'.");
                    if (colours.Length == 0)
                        Error(scope, $"Trade '{tradeKey}' yields no colours/livery for frame '{frame}' in set '{setId}'.");
                    if (hats.Length == 0)
                        Error(scope, $"Trade '{tradeKey}' yields no hats for frame '{frame}' in set '{setId}'.");
                }
            }
        }

        // 10. Name pools
        if (!catalog.Names.ContainsKey("default"))
            Error("names", "Catalog must provide a 'default' name pool.");
        foreach ((string poolKey, NamePoolSpec pool) in catalog.Names)
        {
            if (pool.MaleGiven.Length == 0 || pool.FemaleGiven.Length == 0 || pool.Surnames.Length == 0)
                Error($"names:{poolKey}", $"Name pool '{poolKey}' must have male given names, female given names, and surnames.");
        }
    }

    public static void ValidatePlace(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists,
        List<ValidationIssue> issues,
        List<TwinPair> twins)
    {
        string scope = $"place:{place.Place}";
        void Error(string sub, string msg) => issues.Add(new(ValidationSeverity.Error, sub, msg));

        if (string.IsNullOrWhiteSpace(place.Place))
            Error(scope, "Place id is empty.");
        if (!catalog.Sets.ContainsKey(place.People))
            Error(scope, $"Place people '{place.People}' is not a known wardrobe set.");

        if (place.Guard is not null)
        {
            if (!catalog.Sets.TryGetValue(place.Guard.Set, out DressSetSpec? guardSet))
                Error(scope, $"Place guard set '{place.Guard.Set}' is not a known wardrobe set.");
            else if (!string.IsNullOrWhiteSpace(place.Guard.Livery))
            {
                if (!catalog.Colours.ContainsKey(place.Guard.Livery))
                    Error(scope, $"Place guard livery '{place.Guard.Livery}' is not a known colour.");
                else if (guardSet.Liveries is { Length: > 0 } && !guardSet.Liveries.Contains(place.Guard.Livery, StringComparer.Ordinal))
                    Error(scope, $"Place guard livery '{place.Guard.Livery}' is not issued by guard set '{place.Guard.Set}'.");
            }
        }

        if (place.Outsiders is not null)
        {
            if (place.Outsiders.Share is < 0.0 or > 1.0)
                Error(scope, $"Outsider share {place.Outsiders.Share} must be between 0 and 1.");
            if (place.Outsiders.From is not null)
            {
                foreach ((string origin, double weight) in place.Outsiders.From)
                {
                    if (!catalog.Sets.ContainsKey(origin))
                        Error(scope, $"Outsider people '{origin}' is not a known wardrobe set.");
                    if (weight <= 0.0)
                        Error(scope, $"Outsider people '{origin}' must have positive weight.");
                }
            }
        }

        if (place.Trades is not null)
        {
            foreach ((string tradeKey, int count) in place.Trades)
            {
                if (!catalog.Trades.ContainsKey(tradeKey))
                    Error(scope, $"Trade count references unknown trade '{tradeKey}'.");
                if (count < 0)
                    Error(scope, $"Trade count for '{tradeKey}' cannot be negative.");
            }
        }

        HashSet<string> seenIds = new(StringComparer.Ordinal);
        bool preCheckFailed = false;
        if (place.Named is not null)
        {
            foreach (PlaceResidentSpec spec in place.Named)
            {
                string rScope = $"{scope}/named:{spec.Id}";
                if (string.IsNullOrWhiteSpace(spec.Id))
                {
                    Error(rScope, "Named resident has empty id.");
                    preCheckFailed = true;
                    continue;
                }
                if (!seenIds.Add(spec.Id))
                {
                    Error(rScope, $"Duplicate resident id '{spec.Id}' in place '{place.Place}'.");
                    preCheckFailed = true;
                }
                if (!catalog.Trades.ContainsKey(spec.Trade))
                {
                    Error(rScope, $"Named resident references unknown trade '{spec.Trade}'.");
                    preCheckFailed = true;
                }
                if (spec.People is not null && !catalog.Sets.ContainsKey(spec.People))
                {
                    Error(rScope, $"Named resident references unknown people '{spec.People}'.");
                    preCheckFailed = true;
                }
                if (spec.Set is not null && !catalog.Sets.ContainsKey(spec.Set))
                {
                    Error(rScope, $"Named resident references unknown set '{spec.Set}'.");
                    preCheckFailed = true;
                }
                if (spec.Livery is not null && !catalog.Colours.ContainsKey(spec.Livery))
                {
                    Error(rScope, $"Named resident references unknown livery '{spec.Livery}'.");
                    preCheckFailed = true;
                }
                if (spec.Frame is not null && !catalog.Frames.ContainsKey(spec.Frame))
                {
                    Error(rScope, $"Named resident references unknown frame '{spec.Frame}'.");
                    preCheckFailed = true;
                }
                if (spec.Age is not null && !TryParseAge(spec.Age))
                {
                    Error(rScope, $"Named resident has invalid age '{spec.Age}' (adults only: young, adult, older).");
                    preCheckFailed = true;
                }
                if (spec.Means is not null && !TryParseMeans(spec.Means))
                {
                    Error(rScope, $"Named resident has invalid means '{spec.Means}'.");
                    preCheckFailed = true;
                }
                if (spec.Face is not null && !catalog.Faces.ContainsKey(spec.Face))
                {
                    Error(rScope, $"Named resident references unknown face '{spec.Face}'.");
                    preCheckFailed = true;
                }
                if (spec.Hair is not null && !catalog.Faces.Values.Any(f => f.Hair.Contains(spec.Hair, StringComparer.Ordinal)))
                {
                    Error(rScope, $"Named resident references unknown hair '{spec.Hair}'.");
                    preCheckFailed = true;
                }
                if (spec.Cut is not null && !catalog.Cuts.ContainsKey(spec.Cut))
                {
                    Error(rScope, $"Named resident references unknown cut '{spec.Cut}'.");
                    preCheckFailed = true;
                }
                if (spec.Hat is not null && spec.Hat != "none" && !catalog.Hats.ContainsKey(spec.Hat))
                {
                    Error(rScope, $"Named resident references unknown hat '{spec.Hat}'.");
                    preCheckFailed = true;
                }
                if (spec.Colour is not null && !catalog.Colours.ContainsKey(spec.Colour))
                {
                    Error(rScope, $"Named resident references unknown colour '{spec.Colour}'.");
                    preCheckFailed = true;
                }
                if (spec.Ink is not null && !catalog.Inks.ContainsKey(spec.Ink))
                {
                    Error(rScope, $"Named resident references unknown ink '{spec.Ink}'.");
                    preCheckFailed = true;
                }
                if (spec.Eyes is not null && !catalog.Eyes.Contains(spec.Eyes, StringComparer.Ordinal))
                {
                    Error(rScope, $"Named resident references unknown eyes '{spec.Eyes}'.");
                    preCheckFailed = true;
                }
                if (spec.Beard is not null && spec.Beard != "none" && !catalog.Grooming.ContainsKey(spec.Beard))
                {
                    Error(rScope, $"Named resident references unknown beard '{spec.Beard}'.");
                    preCheckFailed = true;
                }

                // Report all cross-frame pin incompatibilities up front so authors see every issue at once.
                string? pinnedFrame = spec.Frame
                    ?? (spec.Face is not null && catalog.Faces.TryGetValue(spec.Face, out FaceSpec? pf) ? pf.Frame : null);
                if (pinnedFrame is not null)
                {
                    if (spec.Face is not null && catalog.Faces.TryGetValue(spec.Face, out FaceSpec? faceSpec) && faceSpec.Frame != pinnedFrame)
                    {
                        Error(rScope, $"Face '{spec.Face}' belongs to frame '{faceSpec.Frame}', not '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Cut is not null && catalog.Cuts.TryGetValue(spec.Cut, out CutSpec? cutSpec) && cutSpec.Frame != pinnedFrame)
                    {
                        Error(rScope, $"Cut '{spec.Cut}' belongs to frame '{cutSpec.Frame}', not '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Hat is not null && spec.Hat != "none" && catalog.Hats.TryGetValue(spec.Hat, out HatSpec? hatSpec) && hatSpec.Frame != pinnedFrame)
                    {
                        Error(rScope, $"Hat '{spec.Hat}' belongs to frame '{hatSpec.Frame}', not '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Build is not null && catalog.Frames.TryGetValue(pinnedFrame, out FrameSpec? frameSpec)
                        && !frameSpec.Builds.Any(b => b.Key == spec.Build))
                    {
                        Error(rScope, $"Build '{spec.Build}' does not belong to frame '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (pinnedFrame == "f" && spec.Beard is not null && spec.Beard != "none")
                    {
                        Error(rScope, $"Female frame cannot wear beard '{spec.Beard}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Hair is not null && !catalog.Faces.Values.Any(f => f.Frame == pinnedFrame && f.Hair.Contains(spec.Hair, StringComparer.Ordinal)))
                    {
                        Error(rScope, $"Hair '{spec.Hair}' has no fitted head on frame '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                }
                if (spec.Face is not null && spec.Hair is not null
                    && catalog.Faces.TryGetValue(spec.Face, out FaceSpec? pinnedHead)
                    && !pinnedHead.Hair.Contains(spec.Hair, StringComparer.Ordinal))
                {
                    Error(rScope, $"Hair '{spec.Hair}' is not fitted to skull '{spec.Face}'.");
                    preCheckFailed = true;
                }
            }
        }

        if (preCheckFailed || !catalog.Sets.ContainsKey(place.People))
            return;

        // Generate the entire place and verify every resolved outfit fits together cleanly.
        IReadOnlyList<DrawnPerson> drawn;
        try
        {
            drawn = PlacePeopleGenerator.Generate(catalog, place);
        }
        catch (Exception ex)
        {
            Error(scope, $"Generation failed: {ex.Message}");
            return;
        }

        HashSet<string> uniqueIds = new(StringComparer.Ordinal);
        HashSet<string> uniqueNames = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<(string Face, string Hair, string Cut, string Ancestry, string? Glaze, string? Tide, string? Horns, string? Working), string> seenLooks = [];

        foreach (DrawnPerson p in drawn)
        {
            string pScope = $"{scope}/person:{p.Id}";
            if (!uniqueIds.Add(p.Id))
                Error(pScope, $"Duplicate resident id '{p.Id}' in place '{place.Place}'.");
            if (!uniqueNames.Add(p.Name))
                Error(pScope, $"Duplicate name '{p.Name}' in place '{place.Place}'.");

            ValidatePersonFit(catalog, p, layout, assetExists, pScope, issues);

            if (p.Working != null && catalog.Workings?.Contains(p.Working) != true)
                Error(pScope, $"Unknown working '{p.Working}'.");

            var lookKey = (p.Face, p.Hair, p.Cut, p.Ancestry, p.Glaze, p.Tide, p.Horns, p.Working);
            if (seenLooks.TryGetValue(lookKey, out string? earlierId))
            {
                twins.Add(new TwinPair(place.Place, earlierId, p.Id, p.Face, p.Hair, p.Cut));
                issues.Add(new(ValidationSeverity.Warning, pScope,
                    $"Visual twin with '{earlierId}' (same face '{p.Face}', hair '{p.Hair}', cut '{p.Cut}')."));
            }
            else
            {
                seenLooks[lookKey] = p.Id;
            }
        }
    }

    public static void ValidatePersonFit(
        WardrobeCatalog catalog,
        DrawnPerson p,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists,
        string scope,
        List<ValidationIssue> issues)
    {
        void Error(string msg) => issues.Add(new(ValidationSeverity.Error, scope, msg));

        if (p.HeightCm is < MinAdultHeightCm or > MaxAdultHeightCm)
            Error($"Height {p.HeightCm} cm is outside adult bounds [{MinAdultHeightCm}, {MaxAdultHeightCm}].");

        if (catalog.Ancestries is { } families)
        {
            if (!families.TryGetValue(p.Ancestry, out var family))
                Error($"Unknown ancestry '{p.Ancestry}'.");
            else if (p.Glaze is { } glaze ? family.Glazes?.ContainsKey(glaze) != true : family.Glazes != null)
                Error($"Glaze '{p.Glaze ?? "(none)"}' does not fit ancestry '{p.Ancestry}'.");
            else if (p.Tide is { } tide ? family.Tides?.ContainsKey(tide) != true : family.Tides != null)
                Error($"Tide '{p.Tide ?? "(none)"}' does not fit ancestry '{p.Ancestry}'.");
            else if (p.Horns is { } crest ? family.Horns?.ContainsKey(crest) != true : family.Horns != null)
                Error($"Horns '{p.Horns ?? "(none)"}' do not fit ancestry '{p.Ancestry}'.");
        }

        if (!catalog.Frames.TryGetValue(p.Frame, out FrameSpec? frame))
        {
            Error($"Unknown frame '{p.Frame}'.");
            return;
        }

        if (!catalog.Faces.TryGetValue(p.Face, out FaceSpec? face))
            Error($"Unknown face '{p.Face}'.");
        else
        {
            if (face.Frame != p.Frame)
                Error($"Face '{p.Face}' belongs to frame '{face.Frame}', not '{p.Frame}'.");
            if (!face.Hair.Contains(p.Hair, StringComparer.Ordinal))
                Error($"Hair '{p.Hair}' is not fitted to skull '{p.Face}'.");
            CheckAsset(scope, layout.HairModel(p.Face, p.Hair), assetExists, issues);
        }

        if (!catalog.Cuts.TryGetValue(p.Cut, out CutSpec? cut))
            Error($"Unknown cut '{p.Cut}'.");
        else if (cut.Frame != p.Frame)
            Error($"Cut '{p.Cut}' belongs to frame '{cut.Frame}', not '{p.Frame}'.");

        if (p.Hat != "none")
        {
            if (!catalog.Hats.TryGetValue(p.Hat, out HatSpec? hat))
                Error($"Unknown hat '{p.Hat}'.");
            else if (hat.Frame != p.Frame)
                Error($"Hat '{p.Hat}' belongs to frame '{hat.Frame}', not '{p.Frame}'.");
        }

        if (!catalog.Colours.ContainsKey(p.Colour))
            Error($"Unknown colour '{p.Colour}'.");
        if (!catalog.Sets.TryGetValue(p.Set, out DressSetSpec? dressSet))
        {
            Error($"Unknown wardrobe set '{p.Set}'.");
        }
        else if (dressSet.Liveries is { Length: > 0 })
        {
            if (string.IsNullOrWhiteSpace(p.Livery) || !dressSet.Liveries.Contains(p.Livery, StringComparer.Ordinal))
                Error($"Livery '{p.Livery ?? "(none)"}' is not issued by uniform set '{p.Set}'.");
            if (!dressSet.Liveries.Contains(p.Colour, StringComparer.Ordinal))
                Error($"Uniform colour '{p.Colour}' is not issued by uniform set '{p.Set}'.");
        }
        if (!catalog.Inks.ContainsKey(p.Ink))
            Error($"Unknown ink '{p.Ink}'.");
        if (!catalog.Eyes.Contains(p.Eyes, StringComparer.Ordinal))
            Error($"Unknown eyes '{p.Eyes}'.");
        if (!frame.Builds.Any(b => b.Key == p.Build))
            Error($"Build '{p.Build}' does not belong to frame '{p.Frame}'.");

        if (p.Frame == "f" && p.Beard != "none")
            Error($"Female frame cannot wear beard '{p.Beard}'.");
        else if (p.Beard != "none" && !catalog.Grooming.ContainsKey(p.Beard))
            Error($"Unknown beard '{p.Beard}'.");
    }

    private static void CheckAsset(string scope, string path, Func<string, bool> assetExists, List<ValidationIssue> issues)
    {
        if (!assetExists(path))
            issues.Add(new(ValidationSeverity.Error, scope, $"Missing content asset '{path}'."));
    }

    private static bool IsHexColor(string hex) =>
        hex.Length == 7 && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);

    private static bool TryParseAge(string s) => s.Trim().ToLowerInvariant() is "young" or "adult" or "older";
    private static bool TryParseMeans(string s) => s.Trim().ToLowerInvariant() is "humble" or "modest" or "comfortable" or "wealthy";
}
