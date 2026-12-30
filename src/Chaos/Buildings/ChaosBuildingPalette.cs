using System.Text.Json;
using Chaos.Land;

namespace Chaos.Buildings;

/// <summary>Resolved material slot and display colour for one architectural role inside a town palette.</summary>
internal readonly record struct ChaosRoleMaterial(string SlotName, uint Slot, string ColorHex);

/// <summary>Maps architectural roles ("wall", "trim", "roof", "floor", …) to Chaos voxel slots for one town/quarter style.</summary>
internal sealed class ChaosBuildingPalette
{
    private readonly Dictionary<string, ChaosRoleMaterial> roles;

    internal ChaosBuildingPalette(
        string id,
        string name,
        string description,
        string wealth,
        Dictionary<string, ChaosRoleMaterial> roles)
    {
        Id = id;
        Name = name;
        Description = description;
        Wealth = wealth;
        this.roles = roles;
    }

    internal string Id { get; }
    internal string Name { get; }
    internal string Description { get; }
    internal string Wealth { get; }
    internal IReadOnlyDictionary<string, ChaosRoleMaterial> Roles => roles;

    internal bool TryResolve(string role, out ChaosRoleMaterial material) =>
        roles.TryGetValue(role, out material);

    internal uint ResolveSlot(string role) =>
        roles.TryGetValue(role, out ChaosRoleMaterial m) ? m.Slot : ChaosStructureSlot.StoneMasonry;

    internal string ResolveColor(string role) =>
        roles.TryGetValue(role, out ChaosRoleMaterial m) ? m.ColorHex : "#808080";
}

/// <summary>Collection of named town palettes loaded from <c>content/buildings/palettes.json</c>.</summary>
internal sealed class ChaosBuildingPaletteSet
{
    private readonly Dictionary<string, ChaosBuildingPalette> palettes;

    internal ChaosBuildingPaletteSet(string defaultId, Dictionary<string, ChaosBuildingPalette> palettes)
    {
        DefaultId = defaultId;
        this.palettes = palettes;
    }

    internal string DefaultId { get; }
    internal IReadOnlyDictionary<string, ChaosBuildingPalette> Palettes => palettes;

    internal ChaosBuildingPalette Default =>
        palettes.TryGetValue(DefaultId, out ChaosBuildingPalette? p)
            ? p
            : palettes.Values.First();

    internal bool TryGet(string id, out ChaosBuildingPalette palette) =>
        palettes.TryGetValue(id, out palette!);

    internal ChaosBuildingPalette GetOrDefault(string? id) =>
        !string.IsNullOrWhiteSpace(id) && palettes.TryGetValue(id, out ChaosBuildingPalette? p) ? p : Default;

    internal static ChaosBuildingPaletteSet LoadJson(string json, string sourceName = "palettes.json")
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{sourceName}: root must be a JSON object.");

        string defaultId = root.TryGetProperty("default", out JsonElement defEl) && defEl.ValueKind == JsonValueKind.String
            ? defEl.GetString()!
            : "redgate";

        if (!root.TryGetProperty("palettes", out JsonElement palObj) || palObj.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"{sourceName}: missing 'palettes' object.");

        Dictionary<string, ChaosBuildingPalette> map = new(StringComparer.Ordinal);
        foreach (JsonProperty palProp in palObj.EnumerateObject())
        {
            JsonElement p = palProp.Value;
            string name = p.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String ? n.GetString()! : palProp.Name;
            string desc = p.TryGetProperty("description", out JsonElement d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : "";
            string wealth = p.TryGetProperty("wealth", out JsonElement w) && w.ValueKind == JsonValueKind.String ? w.GetString()! : "modest";

            Dictionary<string, ChaosRoleMaterial> roles = new(StringComparer.Ordinal);
            if (!p.TryGetProperty("roles", out JsonElement rObj) || rObj.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"{sourceName}: palette '{palProp.Name}' missing 'roles'.");

            foreach (JsonProperty rProp in rObj.EnumerateObject())
            {
                JsonElement r = rProp.Value;
                string slotName = r.TryGetProperty("slot", out JsonElement sEl) && sEl.ValueKind == JsonValueKind.String
                    ? sEl.GetString()!
                    : throw new InvalidDataException($"{sourceName}: palette '{palProp.Name}' role '{rProp.Name}' missing 'slot'.");
                if (!ChaosStructureSlot.TryParse(slotName, out uint slot))
                    throw new InvalidDataException($"{sourceName}: palette '{palProp.Name}' role '{rProp.Name}' references unknown slot '{slotName}'.");
                string color = r.TryGetProperty("color", out JsonElement cEl) && cEl.ValueKind == JsonValueKind.String
                    ? cEl.GetString()!
                    : "#808080";
                roles[rProp.Name] = new ChaosRoleMaterial(slotName, slot, color);
            }

            map[palProp.Name] = new ChaosBuildingPalette(palProp.Name, name, desc, wealth, roles);
        }

        if (map.Count == 0)
            throw new InvalidDataException($"{sourceName}: at least one palette is required.");
        if (!map.ContainsKey(defaultId))
            throw new InvalidDataException($"{sourceName}: default palette '{defaultId}' does not exist.");

        return new ChaosBuildingPaletteSet(defaultId, map);
    }

    internal static ChaosBuildingPaletteSet Load(Rusty.Engine.IEngineContext engine, string contentPath = ChaosBuildingLibrary.PalettesContentPath) =>
        LoadJson(ChaosBuildingLibrary.ReadContentText(engine, contentPath), contentPath);

    internal static ChaosBuildingPaletteSet LoadFile(string path) =>
        LoadJson(File.ReadAllText(path), Path.GetFileName(path));
}
