using System.Numerics;
using System.Text.Json;

namespace Chaos.Buildings;

internal sealed record CottageHousehold(string Trade, string Means, string Textiles, bool Mosaic = false)
{
    public bool Rug => Textiles is "rug" or "both";
    public bool Curtains => Textiles is "curtains" or "both";
    public bool RailwayTrade => Trade is "telegrapher" or "weighmaster" or "machinist" or "porter";
    public bool CanalTrade => Trade is "weaver" or "postmaster" or "waterkeeper" or "tea merchant";
    public bool HeightsTrade => Trade is "cacao factor" or "cistern keeper" or "dyer" or "signaller";
    public bool CaravanTrade => Trade is "silk merchant" or "route keeper" or "wheelwright" or "miller";
    public bool PorteTrade => Trade is "bath keeper" or "purser" or "customs inspector" or "importer" or "mercer" or "chandler" or "coffee seller";
}

internal sealed record CottageForm(string Name, int EastBays, int RearBays, bool Turret,
    bool Dormer, bool Porch, bool Shutters, bool FlowerBox, string Upkeep, string Household,
    string? Veranda = null, string? Urban = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsStudy => !string.IsNullOrEmpty(Veranda) || !string.IsNullOrEmpty(Urban);
}

internal readonly record struct ShopPartition(bool Spine, int At, int Start, int End, string Front, string Inner, int Thickness = 4)
{
    public int Back => At + Thickness;
}

// Work from the door and chimney corner. A bay adds half a metre. The
// room, its colliders, the fittings and their light all use these offsets.
internal sealed record CottagePlan(string Id, CottageForm Form, CottageHousehold Household)
{
    // The long hall adds two complete 2.5 m machine bays to the standard
    // station. Editor half-metre additions still widen the entrance lobby.
    public int MachineBays => Form.Urban == "pumphall" ? 4 : 2;
    public int EngineWing => (MachineBays - 2) * 40;
    public int East => Form.EastBays * 8 + EngineWing;
    public int Rear => Form.RearBays * 8;
    public int DeskX => East / 2;
    public int DeskZ => Rear / 2;
    public Vector3 Desk => new(DeskX, 0, DeskZ);
    internal int WicketPitch => (66 + East) / 3;
    internal int Wicket(int bay) => -21 + WicketPitch / 2 + bay * WicketPitch;

    // Anchor the candlestick, both flame cards and their pool of light
    // to the same work surface, even when it is below desk height.
    internal Vector3 Candlestick => RoomLayout switch
    {
        "stillroom" => new(-38, 15, -22),
        "kiln" => new(-39, 14, -21),
        "bindery" => new(-37, 15, -21),
        "tollhouse" => new(36, 18, 9),
        "fieldoffice" => new(-26, 14, 19),
        "station" => new(-40, 17, 24),
        "works" => new(-39, 16, 28),
        "warehouse" => new(38, 16, -15),
        "lodgings" => new(34, 15, -11),
        "bungalow" => new(-39, 15, -8),
        "gallery" => new(-34, 16, 17),
        "portico" => new(-37, 16, -13),
        "lodge" => new(28, 14, -27),
        "astrolabe" => new(-39, 15, -24),
        "ember" => new(39, 14, -21),
        "pump" => new(8, 15, 23 + Rear),
        "lift" => new(21 + East, 16, 22 + Rear),
        "exchange" => new(-26, 15, 19),
        "cacao" => new(-27, 16, 29),
        "raincourt" => new(40, 14, 41),
        "dyeworks" => new(20, 14, -22),
        "signal" => new(-23, 15, 39),
        "teahouse" => new(-21, 10, 19),
        "post" => new(22, 16, 15),
        "silk" => new(-30, 14, 31),
        "cistern" => new(-20, 15, -25),
        "customs" => new(9, 17, -4),
        "packet" => new(4, 17, 15 + Rear),
        "baths" => new(-33, 9, 26 + Rear),
        "yali" => new(21, 11, -12),
        "coffee" => new(-35, 10, -12),
        "mercer" => new(15, 15, -21),
        "chandler" => new(10, 12, 30),
        _ => Desk + new Vector3(-2.5f, 14, 20)
    };
    public Vector3 Seat => new(0, 0, Rear);
    public Vector3 Dresser => new(East, 0, DeskZ);
    public Vector3 Tower => new(East, 0, 0);
    public int EastWindow => 18 + East;
    public int BackWall => 42 + Rear;
    public bool HasVeranda => !string.IsNullOrEmpty(Form.Veranda);
    public bool IsUrban => !string.IsNullOrEmpty(Form.Urban);
    public bool DeadLabour => Form.Urban is "pump" or "pumphall" or "lift" or "exchange";
    public bool Celestial => Form.Urban is "lodge" or "astrolabe" or "ember";
    public bool Canal => Form.Urban is "silk" or "post" or "cistern" or "teahouse";

    // Studio can move a household into another shell or shrink the plot.
    // Keep the compact furnishings when the trade needs more room than it has.
    public string? RoomLayout
    {
        get
        {
            // The original surveyor's cottage remains the compact reference.
            // Larger rural households can use the extra bays for their trade.
            if (!Form.IsStudy && !Household.Mosaic) return (Form.Household, Household.Trade) switch
            {
                (_, "herbalist") when Rear >= 8 && !Form.Turret => "stillroom",
                (_, "potter") when East >= 8 && !Form.Turret => "kiln",
                ("archivist", "binder") when East >= 16 && Rear >= 8 => "bindery",
                ("clerk", "binder") when East >= 8 && Rear >= 16 => "tollhouse",
                (_, "mapmaker") when East >= 24 && Rear >= 16 && !Form.Turret => "fieldoffice",
                _ => null
            };
            if (Railway) return (Form.Urban, Household.Trade) switch
            {
                ("station", "telegrapher") when Rear >= 16 => "station",
                ("lodgings", "porter") when Rear >= 8 => "lodgings",
                ("warehouse", "weighmaster") when Rear >= 24 => "warehouse",
                ("works", "machinist") when East >= 16 && Rear >= 16 => "works",
                _ => null
            };
            if (HasVeranda && Rear >= 16 && Household.Trade == "mapmaker") return Form.Veranda;
            if (Canal) return Household.Trade switch
            {
                "tea merchant" when East >= 8 && Rear >= 8 => "teahouse",
                "postmaster" when Rear >= 24 => "post",
                "weaver" when East >= 16 && Rear >= 16 => "silk",
                "waterkeeper" when Rear >= 8 => "cistern",
                _ => null
            };
            if (Caravan && Rear >= 8) return (Form.Urban, Household.Trade) switch
            {
                ("council", "route keeper") when East >= 8 && Rear >= 16 => "council",
                ("silkyard", "silk merchant") when East >= 8 => "silkyard",
                ("wheelwright", "wheelwright") => "wheelwright",
                ("sailmill", "miller") => "sailmill",
                _ => null
            };
            if (Celestial && Household.Mosaic) return (Form.Urban, Household.Trade) switch
            {
                ("lodge", "binder") when East >= 24 && Rear >= 8 => "lodge",
                ("astrolabe", "mapmaker") when East >= 8 && Rear >= 16 => "astrolabe",
                ("ember", "potter") when East >= 16 && Rear >= 16 => "ember",
                _ => null
            };
            // The open shafts must meet their own roof, clear of the shade,
            // the catchment pipes, the dye vents or the semaphore mast.
            if (Heights && East >= 8) return (Form.Urban, Household.Trade) switch
            {
                ("cacao", "cacao factor") when Rear >= 8 => "cacao",
                ("raincourt", "cistern keeper") when Rear >= 16 => "raincourt",
                ("dyeworks", "dyer") when Rear >= 16 => "dyeworks",
                ("signal", "signaller") when Rear >= 16 => "signal",
                _ => null
            };
            return Form.Urban == "pumphall" ? "pump" : Porte || DeadLabour ? Form.Urban : null;
        }
    }

    // Positions in floor cells. A cross wall faces the door, a spine runs into the shop.
    public ShopPartition? Partition => RoomLayout switch
    {
        "stillroom" => new(true, 11, -14, 9, "Herb kitchen", "Still room"),
        "fieldoffice" => new(true, 37, -17, 8, "Relief room", "Survey office"),
        "bindery" => new(true, 19, -9, 14, "Reading room", "Press room"),
        "tollhouse" => new(false, 8, -13, 10, "Toll window", "Keeper’s room"),
        "station" => new(false, 5, -12, 10, "Waiting room", "Telegraph office"),
        "warehouse" => new(false, 2, -21, 21, "Receiving bay", "Weigh house"),
        "lodgings" => new(false, 0, -14, 9, "Mess", "Bunk room"),
        "works" => new(true, -14, -18, 6, "Tool office", "Press floor"),
        "bungalow" => new(false, 5, -14, 10, "Field study", "Sleeping room", 4),
        "portico" => new(false, 1, -16, 13, "Customs office", "Dining room", 5),
        "lodge" => new(true, 14, -15, 16, "Listening salon", "Private library", 5),
        "astrolabe" => new(false, -4, -15, 22, "Chart room", "Meridian chamber", 6),
        "ember" => new(false, 4, 16, 45, "Glass atelier", "Hall of the ember", 6),
        "pump" => new(false, 0, -29, -7, "Pump floor", "Pressure gallery"),
        "lift" => new(false, 1, -14, 12, "Winding floor", "Bonded store"),
        "exchange" => new(false, -3, 11, 34, "Distributor floor", "Switch room"),
        "cacao" => new(true, 10, -13, 13, "Weigh house", "Drying yard", 8),
        "raincourt" => new(false, 16, -26, 0, "Rain court", "Keeper’s gallery", 8),
        "dyeworks" => new(false, 9, -27, -1, "Cloth hall", "Dye court", 8),
        "signal" => new(true, 10, 4, 30, "Dispatch hall", "Relay room", 8),
        "teahouse" => new(false, 0, -6, 15, "Tea counter", "Willow room"),
        "post" => new(false, 21, -28, -7, "Public office", "Sorting room"),
        "silk" => new(true, 15, -12, 9, "Sample room", "Weaving room"),
        "cistern" => new(true, 9, 4, 25, "Water office", "Gauge room"),
        _ => null
    };
    public bool Heights => Form.Urban is "cacao" or "raincourt" or "dyeworks" or "signal";
    public bool Caravan => Form.Urban is "silkyard" or "council" or "wheelwright" or "sailmill";
    public bool Shop => Form.Urban is "mercer" or "chandler" or "coffee";
    public bool Porte => Shop || Form.Urban is "baths" or "packet" or "customs" or "yali";
    public bool Railway => Form.Urban is "station" or "warehouse" or "lodgings" or "works";
    public bool OrchardRoom => !Form.IsStudy && RoomLayout != null;
    public bool HasMotion => OrchardRoom || (Railway && RoomLayout != null) || RoomLayout is "gallery" or "portico"
        || DeadLabour || Celestial || Canal || Form.Urban is "signal" or "customs" or "packet" || Caravan;
    public bool Ivy => !Form.IsStudy && Form.Upkeep != "kept";
    public float Weathering => Form.Upkeep switch { "kept" => .18f, "overgrown" => 1.85f, _ => 1f };
}

internal sealed record CottageRules(string Reference, Dictionary<string, CottageHousehold> Households,
    Dictionary<string, CottageForm> Homes)
{
    internal const string FileName = "rules/cottages.json";
    internal const string ContentPath = ChaosBuildingLibrary.ContentPrefix + FileName;

    internal static CottageRules Load(string directory) => Read(Path.Combine(directory, FileName));

    internal static CottageRules Read(Rusty.Engine.IEngineContext engine, string contentPath = ContentPath) =>
        ParseJson(ChaosBuildingLibrary.ReadContentText(engine, contentPath));

    internal static CottageRules Read(string file) => ParseJson(File.ReadAllText(file));

    internal static CottageRules ParseJson(string json)
    {
        var rules = JsonSerializer.Deserialize(json, ChaosWebJson.Default.CottageRules);
        // A broken reference must not silently replace the household when a saved site reloads.
        if (rules?.Homes is null || rules.Households is null || string.IsNullOrEmpty(rules.Reference)
            || !rules.Homes.ContainsKey(rules.Reference))
            throw new InvalidDataException("Choose a reference home in the cottage catalogue.");
        foreach (var (id, h) in rules.Households)
        {
            if (h is null || (!h.RailwayTrade && !h.CanalTrade && !h.HeightsTrade && !h.CaravanTrade && !h.PorteTrade
                && h.Trade is not ("mapmaker" or "herbalist" or "binder" or "potter"))
                || h.Means is not ("modest" or "comfortable" or "prosperous")
                || h.Textiles is not ("none" or "rug" or "curtains" or "both"))
                throw new InvalidDataException($"Unknown trade, means or textiles for household '{id}'.");
        }
        foreach (var (id, home) in rules.Homes)
        {
            if (home is null || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(home.Name)
                || string.IsNullOrEmpty(home.Household) || !rules.Households.ContainsKey(home.Household))
                throw new InvalidDataException($"Home '{id}' needs a name and an existing household.");
            // Larger additions would leave the bracing, ivy and roof beyond their supported spans.
            if (home.EastBays is < 0 or > 3 || home.RearBays is < 0 or > 3)
                throw new InvalidDataException($"Home '{id}' supports 0–3 extra bays per side.");
            if (home.Upkeep is not ("kept" or "lived-in" or "overgrown"))
                throw new InvalidDataException($"Unknown upkeep for '{id}'.");
            if (home.Veranda is not (null or "" or "bungalow" or "gallery" or "portico"))
                throw new InvalidDataException($"Unknown veranda design on '{id}'.");
            if (home.Urban is not (null or "" or "station" or "warehouse" or "works" or "lodgings" or
                "pump" or "pumphall" or "lift" or "exchange" or "lodge" or "astrolabe" or "ember" or
                "silk" or "post" or "cistern" or "teahouse" or "cacao" or "raincourt" or "dyeworks" or "signal" or
                "silkyard" or "council" or "wheelwright" or "sailmill" or "baths" or "packet" or "customs" or "yali" or
                "mercer" or "chandler" or "coffee") ||
                !string.IsNullOrEmpty(home.Urban) && !string.IsNullOrEmpty(home.Veranda))
                throw new InvalidDataException($"Choose one known exterior for '{id}' so its roof and floor agree.");
        }
        return rules;
    }

    internal CottagePlan Plan(string id)
    {
        CottageForm form = Homes[id];
        if (!string.IsNullOrEmpty(form.Urban))
            form = form with { Turret = false, Porch = false, Dormer = false };
        return new(id, form, Households[form.Household]);
    }

    // Preserve the seed-seven proving ground. Score stable IDs separately,
    // so file order and decoration rolls cannot move a family across town.
    internal CottagePlan Pick(ulong seed, int plot = 0)
    {
        if (seed == 7 && plot == 0) return Plan(Reference);
        ulong Score(string key)
        {
            ulong h = (seed ^ (uint)plot * 0x9E3779B97F4A7C15UL) + 17;
            foreach (char c in key) h = (h ^ c) * 1099511628211UL;
            h = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
            h = (h ^ (h >> 27)) * 0x94d049bb133111ebUL;
            return h ^ (h >> 31);
        }
        // The comparison houses are explicit visits, outside the seeded rural catalogue.
        var settled = Homes.Keys.Where(id => !Homes[id].IsStudy).Order(StringComparer.Ordinal);
        return Plan(settled.MaxBy(Score) ?? Reference);
    }
}
