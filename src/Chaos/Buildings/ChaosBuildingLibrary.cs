namespace Chaos.Buildings;

/// <summary>
/// Loads Chaos's authored buildings and town palettes from <c>content/buildings/</c>
/// so the game, headless tests, <c>BuildingCheck</c>, and Studio share one truth.
/// </summary>
internal sealed class ChaosBuildingLibrary
{
    private static readonly Lazy<ChaosBuildingLibrary> LazyDefault = new(() => Load(FindBuildingsDirectory()));

    private readonly Dictionary<string, ChaosBuilding> buildings;

    private ChaosBuildingLibrary(string rootDirectory, ChaosBuildingPaletteSet palettes, Dictionary<string, ChaosBuilding> buildings)
    {
        RootDirectory = rootDirectory;
        Palettes = palettes;
        this.buildings = buildings;
    }

    internal static ChaosBuildingLibrary Default => LazyDefault.Value;

    internal string RootDirectory { get; }
    internal ChaosBuildingPaletteSet Palettes { get; }
    internal IReadOnlyDictionary<string, ChaosBuilding> Buildings => buildings;

    internal ChaosBuilding Get(string id) =>
        buildings.TryGetValue(id, out ChaosBuilding? b)
            ? b
            : throw new KeyNotFoundException($"Unknown Chaos building '{id}' in {RootDirectory}.");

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
        // Probe candidate roots: assembly location, AppContext.BaseDirectory (staged product/tests), CWD, and ancestor repo roots.
        string? assemblyDir = Path.GetDirectoryName(typeof(ChaosBuildingLibrary).Assembly.Location);
        string[] starts = [assemblyDir ?? "", AppContext.BaseDirectory, Directory.GetCurrentDirectory()];
        foreach (string start in starts)
        {
            if (string.IsNullOrWhiteSpace(start)) continue;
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
