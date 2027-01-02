using System.Reflection;
using System.Text.Json;

namespace Chaos.Dens;

/// <summary>
/// Loads and validates data-driven wild den recipes from <c>content/dens/*.json</c> (preferring live files on disk
/// for studio tooling and fast iteration, falling back cleanly to build-embedded resources in headless tests).
/// </summary>
internal sealed class DenCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly Lazy<DenCatalog> DefaultLazy = new(() => Load(TryFindContentDirectory()));

    private readonly Dictionary<string, DenKindSpec> byId;

    private DenCatalog(DenKindSpec[] kinds, string? sourceDirectory)
    {
        Kinds = kinds;
        SourceDirectory = sourceDirectory;
        byId = kinds.ToDictionary(k => k.Id, StringComparer.OrdinalIgnoreCase);
    }

    internal static DenCatalog Default => DefaultLazy.Value;

    internal IReadOnlyList<DenKindSpec> Kinds { get; }
    internal string? SourceDirectory { get; }

    internal bool TryGet(string id, out DenKindSpec? spec) => byId.TryGetValue(id, out spec);

    /// <summary>Reloads den recipes from disk (or embedded fallback) so edits in <c>content/dens/</c> can be tested immediately.</summary>
    internal static DenCatalog Reload(string? explicitDirectory = null) =>
        Load(explicitDirectory ?? TryFindContentDirectory());

    internal static DenCatalog Load(string? contentDensDirectory)
    {
        List<DenKindSpec> loaded = [];
        string? resolvedDir = null;

        if (!string.IsNullOrWhiteSpace(contentDensDirectory) && Directory.Exists(contentDensDirectory))
        {
            string[] files = Directory.GetFiles(contentDensDirectory, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.Ordinal);
            if (files.Length > 0)
            {
                resolvedDir = contentDensDirectory;
                foreach (string file in files)
                    loaded.Add(ParseAndValidate(File.ReadAllText(file), file));
            }
        }

        if (loaded.Count == 0)
        {
            Assembly asm = typeof(DenCatalog).Assembly;
            foreach (string entry in DenContentManifest.Entries)
            {
                using Stream? stream = asm.GetManifestResourceStream(entry);
                if (stream is null)
                    throw new InvalidOperationException($"Missing embedded den content resource '{entry}'.");
                using StreamReader reader = new(stream);
                loaded.Add(ParseAndValidate(reader.ReadToEnd(), entry));
            }
        }

        return new DenCatalog([.. loaded], resolvedDir);
    }

    internal static DenKindSpec ParseAndValidate(string json, string sourceLabel)
    {
        DenKindSpec spec = JsonSerializer.Deserialize<DenKindSpec>(json, JsonOptions)
            ?? throw new InvalidDataException($"Den spec '{sourceLabel}' deserialized to null.");
        IReadOnlyList<string> errors = Validate(spec);
        if (errors.Count > 0)
            throw new InvalidDataException($"Invalid den spec '{sourceLabel}': {string.Join("; ", errors)}");
        return spec;
    }

    internal static IReadOnlyList<string> Validate(DenKindSpec spec)
    {
        List<string> errors = [];
        if (string.IsNullOrWhiteSpace(spec.Id)) errors.Add("id must be non-empty");
        if (string.IsNullOrWhiteSpace(spec.Name)) errors.Add("name must be non-empty");
        if (spec.Placement.MaxCount < 0 || spec.Placement.MinCount < 0 || spec.Placement.MinCount > spec.Placement.MaxCount)
            errors.Add("placement minCount/maxCount out of range");
        if (spec.Geometry.Pitch <= 0) errors.Add("geometry.pitch must be > 0");
        if (spec.Geometry.MinRoofThickness < 0.5) errors.Add("geometry.minRoofThickness must be >= 0.5 m");

        double maxPassageHeight = Math.Max(
            spec.Clearance.PlayerStanding.Height,
            Math.Max(spec.Clearance.DefenderWorking.Height, spec.Clearance.WatcherFolded.Height));
        double maxPassageDiameter = 2.0 * Math.Max(
            spec.Clearance.PlayerStanding.Radius,
            Math.Max(spec.Clearance.DefenderWorking.Radius, spec.Clearance.WatcherFolded.Radius));

        if (spec.Geometry.Mouth.Height < maxPassageHeight)
            errors.Add($"mouth.height ({spec.Geometry.Mouth.Height:F2}) < required passage height ({maxPassageHeight:F2})");
        if (spec.Geometry.Mouth.Width < maxPassageDiameter)
            errors.Add($"mouth.width ({spec.Geometry.Mouth.Width:F2}) < required passage width ({maxPassageDiameter:F2})");
        if (spec.Geometry.Throat.MinHeight < maxPassageHeight)
            errors.Add($"throat.minHeight ({spec.Geometry.Throat.MinHeight:F2}) < required passage height ({maxPassageHeight:F2})");
        if (spec.Geometry.Throat.MinWidth < maxPassageDiameter)
            errors.Add($"throat.minWidth ({spec.Geometry.Throat.MinWidth:F2}) < required passage width ({maxPassageDiameter:F2})");
        if (spec.Geometry.Chamber.Height < spec.Clearance.WatcherUnfolded.Height)
            errors.Add($"chamber.height ({spec.Geometry.Chamber.Height:F2}) < unfolded watcher height ({spec.Clearance.WatcherUnfolded.Height:F2})");
        if (spec.Geometry.AirVents.Count > 0 && spec.Geometry.AirVents.Width > spec.Clearance.AirCreviceMaxHumanWidth)
            errors.Add($"airVents.width ({spec.Geometry.AirVents.Width:F2}) exceeds airCreviceMaxHumanWidth ({spec.Clearance.AirCreviceMaxHumanWidth:F2})");

        return errors;
    }

    internal static string? TryFindContentDirectory()
    {
        foreach (string root in CandidateRoots())
        {
            string candidate = Path.Combine(root, "content", "dens");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    private static IEnumerable<string> CandidateRoots()
    {
        string? cur = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && !string.IsNullOrEmpty(cur); i++)
        {
            yield return cur;
            cur = Path.GetDirectoryName(cur);
        }
        cur = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && !string.IsNullOrEmpty(cur); i++)
        {
            yield return cur;
            cur = Path.GetDirectoryName(cur);
        }
    }
}
