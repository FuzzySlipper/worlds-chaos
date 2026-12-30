using System.Text.Json;
using Chaos.Voxels;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Buildings;

// Membership is a many-to-many art decision. Ownership of the site can change
// without moving the buildings or reassigning the families living in them.
internal sealed record BuildingStyle(string Name, string Skyline, string Inside, string Palette,
    string[] Buildings, string[] Interiors, string[] Blocks);

internal sealed record FrontageBlock(string Name, string[] Frontage);

internal sealed record BuildingStyles(float BlockSide, Dictionary<string, BuildingStyle> Sets,
    Dictionary<string, FrontageBlock> Blocks)
{
    internal const string FileName = "rules/style-sets.json";
    internal const string ContentPath = ChaosBuildingLibrary.ContentPrefix + FileName;
    // The old frontages have their own 36 m pitch. They are useful studies
    // in their own right, independent of the square blocks in a town.
    public TownCatalogue? Town { get; init; }

    internal static BuildingStyles ParseJson(string json) =>
        JsonSerializer.Deserialize(json, ChaosWebJson.Default.BuildingStyles)
            ?? new(0, [], []);

    internal static BuildingStyles Read(Rusty.Engine.IEngineContext engine, string contentPath = ContentPath) =>
        ParseJson(ChaosBuildingLibrary.ReadContentText(engine, contentPath));

    internal static BuildingStyles Read(string path) =>
        ParseJson(File.ReadAllText(path));

    // A straight east-west street through the middle. Named plots face south.
    // Each one's width includes the eaves. Spread spare space between the houses.
    internal Block MakeBlock(string id, StyleInventory inventory)
    {
        var row = Blocks[id].Frontage;
        float gap = (BlockSide - row.Sum(key => inventory.Buildings[key].Width)) / row.Length;
        float x = gap / 2;
        float middle = BlockSide / 2;
        List<Plot> plots = [];
        foreach (string key in row)
        {
            var b = inventory.Buildings[key];
            plots.Add(new Plot($"lot{plots.Count + 1}", new(x + b.Width / 2, middle - 3 - b.Depth / 2),
                MathF.PI, new(b.Width, b.Depth)) { Words = [key] });
            x += b.Width + gap;
        }
        return new Block(id, "open", "street", "open", "street")
        {
            Words = [.. Sets.Where(s => s.Value.Blocks.Contains(id)).Select(s => s.Key).Order(StringComparer.Ordinal)],
            Plots = plots,
            Streets = [new("street", [new(0, middle), new(BlockSide, middle)], 4)]
        };
    }

    internal List<ChaosBuildingProblem> Check(StyleInventory inventory, ChaosBuildingPaletteSet palettes)
    {
        List<ChaosBuildingProblem> problems = [];
        void Error(string where, string message) => problems.Add(new("error", where, message));
        if (Sets is null || Blocks is null || Sets.Count == 0)
            return [new("error", "sets", "Keep at least one style set and a block catalogue.")];
        if (!(BlockSide > 6)) Error("blockSide", "Allow room for the street and plots on each block.");
        foreach (var (id, set) in Sets)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(set?.Name))
            {
                Error($"sets.{id}", "Give this set a stable ID and a name.");
                continue;
            }
            if (string.IsNullOrEmpty(set.Palette) || !palettes.TryGet(set.Palette, out _))
                Error($"sets.{id}", $"Unknown palette '{set.Palette}'.");
            Members("buildings", set.Buildings, inventory.Buildings.ContainsKey);
            Members("interiors", set.Interiors, inventory.Interiors.ContainsKey);
            Members("blocks", set.Blocks, Blocks.ContainsKey);

            void Members(string kind, string[]? keys, Func<string, bool> exists)
            {
                string where = $"sets.{id}.{kind}";
                if (keys is null) { Error(where, $"Missing list of {kind}."); return; }
                HashSet<string> seen = [];
                foreach (string key in keys)
                {
                    if (string.IsNullOrWhiteSpace(key) || !exists(key)) Error(where, $"Missing member '{key}'.");
                    else if (!seen.Add(key)) Error(where, $"Repeated member '{key}'.");
                }
            }
        }

        foreach (var (id, block) in Blocks)
        {
            string where = $"blocks.{id}";
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(block?.Name) ||
                block.Frontage is not { Length: > 0 })
            {
                Error(where, "Give this block a name and at least one plot.");
                continue;
            }
            float width = 0;
            foreach (string key in block.Frontage)
            {
                if (string.IsNullOrWhiteSpace(key) || !inventory.Buildings.TryGetValue(key, out var b))
                {
                    Error(where, $"Missing frontage building '{key}'.");
                    continue;
                }
                width += b.Width;
                if (b.Depth > BlockSide / 2 - 3)
                    Error(where, $"{b.Name} needs {b.Depth:g} m depth behind the pavement.");
            }
            if (width > BlockSide)
                Error(where, $"Eaves overlap. These buildings need {width:g} m of frontage on a {BlockSide:g} m block.");
        }
        if (problems.Count == 0 && Blocks.Count != 0)
        {
            try { _ = new BlockSet(BlockSide, ["street"], Blocks.Keys.Select(id => MakeBlock(id, inventory))); }
            catch (ArgumentException e) { Error("blocks", e.Message); }
        }
        if (problems.Count == 0) Town?.Check(this, inventory, problems);
        return problems;
    }
}

// Stable keys identify the saved design, never a translated label or a voxel colour.
internal sealed record StylePiece(string Name, string Detail, float Width = 0, float Depth = 0, float Height = 0,
    string? Interior = null, string Kind = "", float Door = 0)
{
    // Distance to the right of centre looking out of the front.
    internal static float Offset(ChaosBuilding model)
    {
        var front = model.Meta.Front;
        var door = model.Meta.Doors.FirstOrDefault(d => d.Side == front);
        if (door == null) return 0;
        float dx = (door.DoorstepX + .5f) * model.CubeSize - model.WidthMetres / 2;
        float dz = (door.DoorstepZ + .5f) * model.CubeSize - model.DepthMetres / 2;
        return front switch { "east" => dz, "west" => -dz, "south" => -dx, _ => dx };
    }
}

internal sealed class StyleInventory
{
    public Dictionary<string, StylePiece> Buildings { get; } = [];
    public Dictionary<string, StylePiece> Interiors { get; } = [];

    public static StyleInventory Collect(ChaosBuildingLibrary library, CottageRules cottages, ChaosBuilding? replacement = null)
    {
        StyleInventory inventory = new();
        inventory.AddLibrary(library, replacement);
        inventory.AddHouseholds(cottages);
        foreach (string key in cottages.Homes.Keys)
        {
            var plan = cottages.Plan(key);
            inventory.AddHome(plan, ChaosCottage.Prove(plan).Model);
        }
        return inventory;
    }

    internal void AddLibrary(ChaosBuildingLibrary library, ChaosBuilding? replacement = null)
    {
        foreach (var existing in library.Buildings.Values)
        {
            var model = existing.Id == replacement?.Id ? replacement : existing;
            AddModel(model, model.Id);
            foreach (var v in model.Meta.Parametric?.Variants ?? [])
                AddModel(ChaosBuildingVariants.BuildVariant(model, v.Id, v), model.Id, v);
        }
    }

    public void AddModel(ChaosBuilding building, string id, ChaosBuildingVariantSpec? variant = null)
    {
        string key = variant is null ? id : $"{id}/{variant.Id}";
        string label = variant?.Label ?? building.Name;
        bool side = building.Meta.Front is "west" or "east";
        Buildings[$"model/{key}"] = new(label, $"{building.CubeSize * 100:g} cm · {building.Meta.Kind}",
            side ? building.DepthMetres : building.WidthMetres, side ? building.WidthMetres : building.DepthMetres,
            building.HeightMetres, Kind: building.Meta.Kind, Door: StylePiece.Offset(building));
        foreach (var room in building.Meta.Rooms)
            Interiors[$"room/{key}/{room.Id}"] = new(room.Name,
                variant is null ? label : $"{label} · {building.CubeSize * 100:g} cm");
    }

    public void AddHome(CottagePlan plan, ChaosBuilding model) =>
        Buildings[$"home/{plan.Id}"] = new(plan.Form.Name, plan.Porte ? "The Winter Porte" :
            plan.Caravan ? "The Long Caravan" : plan.Heights ? "Painted Heights" :
            plan.Canal ? "Still Current" : plan.Celestial ? "Court of Hours" :
            plan.DeadLabour ? "Necromancer study" : plan.IsUrban ? "Utilitarian study" :
            plan.HasVeranda ? "Veranda study" : $"Cottage · {plan.Form.Upkeep}",
            model.WidthMetres, model.DepthMetres, model.HeightMetres, $"household/{plan.Form.Household}",
            plan.Form.Urban ?? plan.Form.Veranda ?? "cottage", StylePiece.Offset(model));

    public void AddHouseholds(CottageRules rules)
    {
        foreach (var (id, h) in rules.Households)
            Interiors[$"household/{id}"] = new(id.Length == 0 ? h.Trade : char.ToUpperInvariant(id[0]) + id[1..],
                $"{h.Trade} · {h.Means} · {h.Textiles switch { "both" => "rug & curtains", "none" => "bare boards", _ => h.Textiles }}");
    }
}
