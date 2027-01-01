namespace Chaos.Residents.Core;

/// <summary>Adult age bands. No children exist in the body library.</summary>
public enum AdultAge
{
    Young,
    Adult,
    Older,
}

/// <summary>Socio-economic means band influencing cut, colour, and headwear weights within a trade's valid wardrobe.</summary>
public enum MeansBand
{
    Humble,
    Modest,
    Comfortable,
    Wealthy,
}

public sealed record FrameBuildSpec(string Key, string Name);

public sealed record FrameSpec(
    float StatureM,
    FrameBuildSpec[] Builds,
    int MinHeightCm,
    int MaxHeightCm);

public sealed record FaceSpec(
    string Frame,
    string Skin,
    string[] Hair,
    string[] Inks,
    bool Older = false);

public sealed record CutSpec(
    string Frame,
    string Label,
    string BaseFace,
    string? Pattern = null,
    bool Uniform = false,
    string Trims = "trims",
    bool Panel = false,
    bool BoundLegs = false,
    string? Shoes = null);

public sealed record HatSpec(
    string Frame,
    string Label,
    string Fit,
    float Shade,
    bool Uniform = false);

public sealed record RoleRecipe(
    string TradeLabel,
    string[] Cuts,
    string[] Hats,
    string[]? Colours = null);

public sealed record DressSetSpec(
    string Id,
    string Label,
    string District,
    Dictionary<string, RoleRecipe> Roles,
    string? Livery = null,
    string[]? Liveries = null,
    string SetKind = "civilian");

/// <summary>
/// Single-source trade definition from <c>trades.json</c>: stable trade key, frame-compatible role references
/// into the wardrobe roster, workplace good/building preferences, and adult age/means weight tendencies.
/// </summary>
public sealed record TradeRecipe(
    string Key,
    string Label,
    bool Guard,
    Dictionary<string, string[]> RoleSlotsByFrame,
    string? WorkplaceGood = null,
    string[]? PreferredBuildingKinds = null,
    bool NeedsWorkplace = true,
    string[]? Frames = null,
    int Frequency = 1,
    Dictionary<string, int>? MeansWeights = null,
    Dictionary<string, int>? AgeWeights = null,
    string? DefaultWorkLine = null,
    string? DefaultRestLine = null,
    bool CombineRoleSlots = false,
    double WorkingAffinity = 1);

public sealed record AncestryRecipe(
    Dictionary<string, double>? Glazes = null,
    Dictionary<string, double>? Tides = null,
    Dictionary<string, double>? Horns = null,
    Dictionary<string, string>? FleeceByFace = null);

public sealed record NamePoolSpec(
    string[] MaleGiven,
    string[] FemaleGiven,
    string[] Surnames);

/// <summary>
/// Complete game-agnostic wardrobe, trade, and naming catalog consumed by <see cref="PlacePeopleGenerator"/>
/// and <see cref="WardrobeValidator"/>. Knows no Chaos-specific identifiers.
/// </summary>
public sealed record WardrobeCatalog(
    IReadOnlyDictionary<string, FrameSpec> Frames,
    IReadOnlyDictionary<string, FaceSpec> Faces,
    IReadOnlyDictionary<string, CutSpec> Cuts,
    IReadOnlyDictionary<string, HatSpec> Hats,
    IReadOnlyDictionary<string, string> Inks,
    IReadOnlyDictionary<string, string[]> Colours,
    IReadOnlyList<string> Eyes,
    IReadOnlyDictionary<string, int> BodyWeights,
    IReadOnlyDictionary<string, int> Grooming,
    IReadOnlyDictionary<string, DressSetSpec> Sets,
    IReadOnlyDictionary<string, TradeRecipe> Trades,
    IReadOnlyDictionary<string, NamePoolSpec> Names,
    IReadOnlyDictionary<string, MeansBand>? CutMeans = null,
    IReadOnlyDictionary<string, MeansBand>? HatMeans = null,
    IReadOnlySet<string>? OlderInks = null,
    IReadOnlySet<string>? OlderHairs = null,
    IReadOnlyDictionary<AdultAge, IReadOnlyDictionary<string, double>>? GroomingAgeMultipliers = null,
    IReadOnlyDictionary<string, Dictionary<string, double>>? AncestryWeights = null,
    IReadOnlyDictionary<string, AncestryRecipe>? Ancestries = null,
    IReadOnlyDictionary<string, Dictionary<string, double>>? WorkingWeights = null,
    IReadOnlySet<string>? Workings = null);

/// <summary>Guard wardrobe set and issued livery for a place. Shift (day/night) lives on the person, never here.</summary>
public sealed record PlaceGuardSpec(
    string Set,
    string? Livery = null,
    string? Allegiance = null);

/// <summary>Share and weighted origins of residents whose cultural people differs from the place's primary people.</summary>
public sealed record PlaceOutsidersSpec(
    double Share = 0.0,
    Dictionary<string, double>? From = null);

/// <summary>
/// Partial hand-authored person specification inside a place file's <c>named</c> list.
/// Any omitted field is drawn deterministically from <c>(place.Seed, Id)</c> and the wardrobe recipes.
/// People is cultural origin. Ancestry, Glaze, Tide and Horns belong to the individual, independent of their set.
/// A working is acquired separately. Omit to draw, or pin "plain" to leave the person unmarked.
/// </summary>
public sealed record PlaceResidentSpec(
    string Id,
    string Trade,
    string? Name = null,
    string? Shift = null,
    string? People = null,
    string? Allegiance = null,
    string? Set = null,
    string? Livery = null,
    string? Frame = null,
    string? Age = null,
    string? Means = null,
    string? Face = null,
    string? Hair = null,
    string? Ink = null,
    string? Eyes = null,
    string? Build = null,
    int? HeightCm = null,
    string? Cut = null,
    string? Colour = null,
    string? Hat = null,
    string? Beard = null,
    string? HomeKind = null,
    string? WorkLine = null,
    string? RestLine = null,
    string? Ancestry = null,
    string? Glaze = null,
    string? Tide = null,
    string? Horns = null,
    string? Working = null);

/// <summary>
/// Declarative place population file.
/// <c>Named</c> residents keep their explicit IDs and partial hand overrides; <c>Trades</c> counts generate
/// <em>additional</em> procedural residents with stable IDs <c>&lt;place&gt;/&lt;trade&gt;/&lt;1..n&gt;</c>.
/// </summary>
public sealed record PlacePeopleSpec(
    string Place,
    ulong Seed,
    string People,
    string? Allegiance = null,
    PlaceGuardSpec? Guard = null,
    PlaceOutsidersSpec? Outsiders = null,
    Dictionary<string, int>? Trades = null,
    PlaceResidentSpec[]? Named = null);

/// <summary>
/// Fully resolved, save-ready person produced from a <see cref="PlacePeopleSpec"/> and <see cref="WardrobeCatalog"/>.
/// Kept in saves so recipe edits never re-dress an existing resident mid-game unless explicitly redrawn.
/// </summary>
public sealed record DrawnPerson(
    string Id,
    string Name,
    string Trade,
    string? Shift,
    string People,
    string Allegiance,
    string Set,
    string? Livery,
    string Frame,
    AdultAge Age,
    MeansBand Means,
    string Face,
    string Hair,
    string Ink,
    string Eyes,
    string Build,
    int HeightCm,
    float StatureM,
    string Cut,
    string Colour,
    string Hat,
    string Beard,
    string? HomeKind,
    string? WorkLine,
    string? RestLine,
    bool IsGuard,
    bool IsOutsider,
    string Ancestry = "human",
    string? Glaze = null,
    string? Tide = null,
    string? Horns = null,
    string? Fleece = null,
    string? Working = null)
{
    public float Scale => StatureM > 0f ? HeightCm / (100f * StatureM) : 1f;
}
