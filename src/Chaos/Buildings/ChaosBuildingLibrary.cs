using System.Text;
using Rusty.Engine;

namespace Chaos.Buildings;

/// <summary>
/// Loads Chaos's authored buildings, town palettes, cottage rules, and style sets from Engine content
/// (<c>content/buildings/</c> via <see cref="IEngineContext.Content"/> and <see cref="BuildingContentManifest"/>)
/// at run time, with disk loading preserved for headless tests, <c>BuildingCheck</c>, and Studio tools.
/// </summary>
internal sealed class ChaosBuildingLibrary
{
    internal const string ContentPrefix = "buildings/";
    internal const string PalettesContentPath = ContentPrefix + "palettes.json";

    private static volatile ChaosBuildingLibrary? contentDefault;
    private static readonly Lazy<ChaosBuildingLibrary> LazyDiskDefault = new(() => Load(FindBuildingsDirectory()));

    private readonly string? diskRootDirectory;
    private readonly Dictionary<string, ChaosBuilding> buildings;
    private readonly CottageRules? contentCottages;
    private readonly BuildingStyles? contentStyles;

    private ChaosBuildingLibrary(
        string? diskRootDirectory,
        ChaosBuildingPaletteSet palettes,
        Dictionary<string, ChaosBuilding> buildings,
        CottageRules? contentCottages = null,
        BuildingStyles? contentStyles = null)
    {
        this.diskRootDirectory = diskRootDirectory;
        Palettes = palettes;
        this.buildings = buildings;
        this.contentCottages = contentCottages;
        this.contentStyles = contentStyles;
    }

    internal static ChaosBuildingLibrary Default => contentDefault ?? LazyDiskDefault.Value;

    /// <summary>True when this library was loaded through <see cref="IEngineContext.Content"/> rather than from disk.</summary>
    internal bool IsFromContent => diskRootDirectory is null;

    /// <summary>Filesystem root for disk-based tests, Studio, and <c>BuildingCheck</c>. Runtime game code should use <see cref="LoadCottages"/> and <see cref="LoadStyles"/>.</summary>
    internal string RootDirectory => diskRootDirectory ?? FindBuildingsDirectory();

    internal ChaosBuildingPaletteSet Palettes { get; }
    internal IReadOnlyDictionary<string, ChaosBuilding> Buildings => buildings;

    internal CottageRules LoadCottages() =>
        contentCottages ?? CottageRules.Load(diskRootDirectory ?? FindBuildingsDirectory());

    internal BuildingStyles LoadStyles() =>
        contentStyles ?? BuildingStyles.Read(Path.Combine(diskRootDirectory ?? FindBuildingsDirectory(), BuildingStyles.FileName));

    internal ChaosBuilding Get(string id) =>
        buildings.TryGetValue(id, out ChaosBuilding? b)
            ? b
            : throw new KeyNotFoundException($"Unknown Chaos building '{id}' in {(diskRootDirectory ?? ContentPrefix)}.");

    internal bool TryGet(string id, out ChaosBuilding building) =>
        buildings.TryGetValue(id, out building!);

    internal ChaosBuilding GetOrBuildVariant(string id, string? variantName)
    {
        ChaosBuilding baseB = Get(id);
        if (string.IsNullOrWhiteSpace(variantName) || string.Equals(variantName, "base", StringComparison.OrdinalIgnoreCase))
            return baseB;
        ChaosBuildingVariantSpec? spec = baseB.Meta.Parametric?.Variants
            .FirstOrDefault(v => string.Equals(v.Id, variantName, StringComparison.OrdinalIgnoreCase));
        if (spec is null)
            throw new KeyNotFoundException($"Building '{id}' has no variant '{variantName}'.");
        return ChaosBuildingVariants.BuildVariant(baseB, spec.Id, spec);
    }

    internal static string ReadContentText(IEngineContext engine, string contentPath)
    {
        using ContentReference source = engine.Content.OpenReference(new(contentPath));
        uint len = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
        ReadOnlySpan<byte> bytes = engine.Content.ReadBytes(new(source, 0, len)).Span;
        return Encoding.UTF8.GetString(bytes);
    }

    internal static bool TryReadContentText(IEngineContext engine, string contentPath, out string? text)
    {
        try
        {
            text = ReadContentText(engine, contentPath);
            return true;
        }
        catch (EngineCallException)
        {
            text = null;
            return false;
        }
    }

    /// <summary>
    /// Loads every building, palette, cottage rule, and style set listed in <see cref="BuildingContentManifest"/>
    /// strictly through <see cref="IEngineContext.Content"/> (zero filesystem access).
    /// </summary>
    internal static ChaosBuildingLibrary Load(IEngineContext engine)
    {
        string palettesJson = ReadContentText(engine, PalettesContentPath);
        return LoadFromContent(engine, palettesJson);
    }

    /// <summary>
    /// Primes <see cref="Default"/> from <see cref="IEngineContext.Content"/> when building content is staged in the Engine
    /// (browser/WASM, staged desktop runtime, or content-populated tests). Leaves disk fallback intact for minimal headless tests
    /// that do not stage <c>content/buildings/</c>.
    /// </summary>
    internal static bool TryPrimeFromContent(IEngineContext engine)
    {
        if (!TryReadContentText(engine, PalettesContentPath, out string? palettesJson) || palettesJson is null)
        {
            if (OperatingSystem.IsBrowser())
                throw new InvalidOperationException($"Missing required Engine content '{PalettesContentPath}'.");
            return false;
        }
        contentDefault = LoadFromContent(engine, palettesJson);
        return true;
    }

    private static ChaosBuildingLibrary LoadFromContent(IEngineContext engine, string palettesJson)
    {
        ChaosBuildingPaletteSet palettes = ChaosBuildingPaletteSet.LoadJson(palettesJson, PalettesContentPath);
        Dictionary<string, ChaosBuilding> map = new(StringComparer.Ordinal);
        bool hasCottages = false;
        bool hasStyles = false;

        foreach (string entry in BuildingContentManifest.Entries)
        {
            if (!entry.StartsWith(ContentPrefix, StringComparison.Ordinal) || !entry.EndsWith(".json", StringComparison.Ordinal))
                continue;
            if (string.Equals(entry, CottageRules.ContentPath, StringComparison.Ordinal))
            {
                hasCottages = true;
                continue;
            }
            if (string.Equals(entry, BuildingStyles.ContentPath, StringComparison.Ordinal))
            {
                hasStyles = true;
                continue;
            }
            if (entry.IndexOf('/', ContentPrefix.Length) >= 0) continue;

            string name = entry[ContentPrefix.Length..];
            if (name is "palettes.json" or "surfaces.json") continue;
            ChaosBuilding b = ChaosBuilding.LoadJson(ReadContentText(engine, entry), entry);
            map[b.Id] = b;
        }

        CottageRules? cottages = hasCottages ? CottageRules.Read(engine) : null;
        BuildingStyles? styles = hasStyles ? BuildingStyles.Read(engine) : null;
        return new ChaosBuildingLibrary(diskRootDirectory: null, palettes, map, cottages, styles);
    }

    internal static ChaosBuildingLibrary Load(string buildingsDirectory)
    {
        string full = Path.GetFullPath(buildingsDirectory);
        string palettesPath = Path.Combine(full, "palettes.json");
        if (!File.Exists(palettesPath))
            throw new FileNotFoundException($"Missing Chaos building palettes file at {palettesPath}.", palettesPath);

        ChaosBuildingPaletteSet palettes = ChaosBuildingPaletteSet.LoadFile(palettesPath);
        Dictionary<string, ChaosBuilding> map = new(StringComparer.Ordinal);

        foreach (string file in Directory.GetFiles(full, "*.json", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            if (name is "palettes.json" or "surfaces.json") continue;
            ChaosBuilding b = ChaosBuilding.LoadFile(file);
            map[b.Id] = b;
        }
        return new ChaosBuildingLibrary(full, palettes, map);
    }

    internal static string FindBuildingsDirectory()
    {
        // Probe candidate roots: AppContext.BaseDirectory (staged product/tests), CWD, and ancestor repo roots.
        string[] starts = [AppContext.BaseDirectory, Directory.GetCurrentDirectory()];
        foreach (string start in starts)
        {
            // The native product host can leave BaseDirectory empty.
            if (string.IsNullOrEmpty(start)) continue;
            DirectoryInfo? dir = new(start);
            while (dir is not null)
            {
                string direct = Path.Combine(dir.FullName, "content", "buildings");
                if (File.Exists(Path.Combine(direct, "palettes.json")))
                    return direct;
                string staged = Path.Combine(dir.FullName, "buildings");
                if (File.Exists(Path.Combine(staged, "palettes.json")))
                    return staged;
                dir = dir.Parent;
            }
        }
        throw new DirectoryNotFoundException("Could not locate content/buildings/palettes.json from working or base directory.");
    }
}
