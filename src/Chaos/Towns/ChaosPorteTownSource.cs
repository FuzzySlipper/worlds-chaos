using System.Collections.Concurrent;
using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;
using RustyWorlds.Walking;

namespace Chaos.Towns;

/// <summary>
/// Tells <see cref="RustyWorlds.Towns.Towns"/> everything Winter Porte knows about itself without loading voxel meshes:
/// its 20 buildings, doorsteps, streets, South Gate &amp; ferry landing ways in, enclosure walls, benches, Silk Market stalls,
/// South Gate watch posts, harbour work stations, and live damage state from <see cref="PorteHouse"/> breaches.
/// </summary>
internal sealed class ChaosPorteTownSource : ITownSource
{
    internal const string SouthGateWay = "south gate";
    internal const string FerryLandingWay = "ferry landing";
    internal const float BenchSeatHeight = 0.50f;
    internal const float BenchStandOffset = 0.78f;

    // Lightweight process-wide cache of cottage/library dimensions for Winter Porte's ferry quarter so TownSketch.Make
    // runs in ~2 ms without rebuilding voxel geometry on every world/test creation.
    private static readonly Lazy<(BuildingStyles Styles, StyleInventory Inventory)> FerryCatalogue = new(LoadFerryCatalogue);
    private static readonly ConcurrentDictionary<string, PorteTownModel> ModelCache = new(StringComparer.Ordinal);

    private readonly ChaosPorteSite port;
    private readonly ulong seed;
    private readonly Dictionary<int, BuildingDamage> damaged = [];
    private PorteTownModel? cachedModel;

    internal readonly record struct BuildingDamage(bool RoofLost, bool Gone);

    internal sealed record HouseEntry(
        int Number,
        string Name,
        string Kind,
        string HouseKey,
        string? EnterableId,
        bool Enterable,
        Vector3 FootInPlace,
        float Yaw,
        Vector3 DoorstepInPlace,
        float DoorYaw,
        Site Site,
        IReadOnlyList<TownSpot> IntactSpots,
        IReadOnlyList<TownSpot> DamagedSpots);

    internal sealed record PorteTownModel(
        TownSketch Sketch,
        Vector3 OriginShift,
        Vector3 GateInPlace,
        IReadOnlyList<Building> Buildings,
        TownPlan Plan,
        IReadOnlyList<TownSpot> OpenAirSpots,
        IReadOnlyDictionary<int, HouseEntry> HousesByNumber,
        IReadOnlyDictionary<string, int> BuildingByHouseId);

    internal ChaosPorteTownSource(ChaosPorteSite port, ulong seed)
    {
        this.port = port;
        this.seed = seed;
    }

    internal PorteTownModel Model => cachedModel ??= GetOrBuildModel(port, seed);

    internal int? BuildingNumberForHouseId(string houseId) =>
        Model.BuildingByHouseId.TryGetValue(houseId, out int number) ? number : null;

    internal HouseEntry? HouseOf(int number) =>
        Model.HousesByNumber.TryGetValue(number, out HouseEntry? entry) ? entry : null;

    internal bool IsDamaged(int number) => damaged.ContainsKey(number);

    /// <summary>
    /// Updates a building's local damage state and returns the <see cref="BuildingChange"/> to hand to <see cref="Town.Say"/>.
    /// Passing both flags false restores the intact building.
    /// </summary>
    internal BuildingChange RecordDamage(int number, bool roofLost, bool gone)
    {
        if (!roofLost && !gone)
        {
            damaged.Remove(number);
            return new BuildingChange(number);
        }
        damaged[number] = new BuildingDamage(roofLost, gone);
        if (gone)
        {
            return new BuildingChange(number)
            {
                Kind = ChaosTownGood.RuinKind,
                Gone = true,
                Rooms = [],
            };
        }
        HouseEntry? house = HouseOf(number);
        IReadOnlyList<RoomFor> rooms = house is null
            ? []
            : CountRooms(house.DamagedSpots);
        return new BuildingChange(number)
        {
            Kind = ChaosTownGood.RuinKind,
            Rooms = rooms,
        };
    }

    /// <summary>Rehydrates local damage flags from restored <see cref="TownState"/> records after save/load.</summary>
    internal void SyncFromSaved(IEnumerable<TownState> saved)
    {
        damaged.Clear();
        foreach (TownState town in saved)
        {
            if (town.Name != ChaosMap.WinterPorte) continue;
            foreach (BuildingChange change in town.Buildings)
            {
                if (change.Gone) damaged[change.Number] = new BuildingDamage(RoofLost: true, Gone: true);
                else if (change.Kind == ChaosTownGood.RuinKind) damaged[change.Number] = new BuildingDamage(RoofLost: true, Gone: false);
            }
        }
    }

    // ITownSource

    public IReadOnlyList<Building> Buildings(string town) =>
        town == ChaosMap.WinterPorte ? Model.Buildings : [];

    public TownPlan? Plan(string town) =>
        town == ChaosMap.WinterPorte ? Model.Plan : null;

    public Site? SiteOf(string town, BuildingChange change, TownPlan plan) =>
        change.Gone ? null : plan.SiteOf(change.Number);

    public IReadOnlyList<TownSpot>? Spots(string town, int building)
    {
        if (town != ChaosMap.WinterPorte) return null;
        if (building == Building.OpenAir) return Model.OpenAirSpots;
        if (!Model.HousesByNumber.TryGetValue(building, out HouseEntry? entry)) return [];
        if (damaged.TryGetValue(building, out BuildingDamage state))
            return state.Gone ? [] : entry.DamagedSpots;
        return entry.IntactSpots;
    }

    private static (BuildingStyles Styles, StyleInventory Inventory) LoadFerryCatalogue()
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Default;
        CottageRules cottages = CottageRules.Load(lib.RootDirectory);
        BuildingStyles styles = BuildingStyles.Read(Path.Combine(lib.RootDirectory, BuildingStyles.FileName));
        StyleInventory inv = new();

        HashSet<string> keys = [];
        var drawings = styles.Town?.Quarters?.GetValueOrDefault("ferry")?.Choices;
        IEnumerable<string> ids = drawings?.Values.SelectMany(group => group).Distinct() ?? [];
        foreach (string id in ids)
        {
            if (!styles.Town!.Blocks.TryGetValue(id, out BlockDrawing? block)) continue;
            foreach (TownLot plot in block.Plots)
            {
                if (!string.IsNullOrEmpty(plot.Building)) keys.Add(plot.Building);
                else if (plot.Choices is { Length: > 0 }) keys.UnionWith(plot.Choices);
                else if (!string.IsNullOrEmpty(plot.Set)) keys.UnionWith(styles.Sets[plot.Set].Buildings);
            }
        }
        foreach (string id in cottages.Homes.Keys)
        {
            string key = "home/" + id;
            if (!keys.Contains(key)) continue;
            CottagePlan plan = cottages.Plan(id);
            inv.AddHome(plan, ChaosCottage.Prove(plan).Model);
        }
        if (keys.Any(k => k.StartsWith("model/", StringComparison.Ordinal)))
            inv.AddLibrary(lib);
        return (styles, inv);
    }

    private static PorteTownModel GetOrBuildModel(ChaosPorteSite port, ulong seed)
    {
        string key = FormattableString.Invariant(
            $"{seed}:{port.Origin.X:R},{port.Origin.Y:R},{port.Origin.Z:R}:{port.RowFloors[0]:R},{port.RowFloors[1]:R},{port.RowFloors[2]:R}");
        return ModelCache.GetOrAdd(key, _ => BuildModel(port, seed));
    }

    private static PorteTownModel BuildModel(ChaosPorteSite port, ulong seed)
    {
        (BuildingStyles styles, StyleInventory inv) = FerryCatalogue.Value;
        ChaosTownSite site = ChaosTownSite.Harbour(port);
        float[] heights = site.RowFloors.Select(h => h - site.Origin.Y).ToArray();
        TownSketch sketch = TownSketch.Make(styles, inv, "winter_porte", unchecked((int)seed), site.Rows, tiers: true,
            out string why, quarter: "ferry", rowOffsets: heights, name: ChaosMap.WinterPorte)
            ?? throw new InvalidOperationException($"Winter Porte town sketch failed: {why}");

        // Atlas places WinterPorte at Vector3.Round(port.Origin); shift BlockTown coords so Atlas.In(Valley, spot)
        // reproduces port.Origin + pLocal to exact floating-point precision on every seed.
        Vector3 placeOrigin = new(
            MathF.Round(port.Origin.X, MidpointRounding.AwayFromZero),
            MathF.Round(port.Origin.Y, MidpointRounding.AwayFromZero),
            MathF.Round(port.Origin.Z, MidpointRounding.AwayFromZero));
        Vector3 shift = port.Origin - placeOrigin;
        Vector2 shift2 = new(shift.X, shift.Z);

        BlockTown blockTown = sketch.Town;
        float width = site.Width;
        float depth = site.Depth;
        Vector3 gateLocal = port.GateWorld - site.Origin;
        Vector3 gateInPlace = gateLocal + shift;

        // Build enriched walls: terrace ledges from BlockTown + Winter Porte's South Gate & flank curtain walls.
        List<TownWall> walls = [];
        foreach (TownWall ledge in blockTown.Plan.Walls)
            walls.Add(ledge with { Line = [.. ledge.Line.Select(p => p + shift)] });

        // South curtain wall runs along z = depth + 0.75 (matching PorteTownArt.Enclosure) with a 4 m South Gate opening.
        float southWallZ = depth + 0.75f;
        float southY = gateLocal.Y;
        walls.Add(new TownWall("south wall west", [new Vector3(0, southY, southWallZ) + shift, new Vector3(gateLocal.X - 2.0f, southY, southWallZ) + shift], Thick: 1.5f, Height: 3.75f));
        walls.Add(new TownWall("south wall east", [new Vector3(gateLocal.X + 2.0f, southY, southWallZ) + shift, new Vector3(width, southY, southWallZ) + shift], Thick: 1.5f, Height: 3.75f));
        for (int row = 1; row < site.Rows; row++)
        {
            float y = site.RowOffset(row);
            float z0 = row * site.Side;
            float z1 = (row + 1) * site.Side;
            walls.Add(new TownWall($"west wall {row}", [new Vector3(-0.75f, y, z0) + shift, new Vector3(-0.75f, y, z1) + shift], Thick: 1.5f, Height: 3.75f));
            walls.Add(new TownWall($"east wall {row}", [new Vector3(width + 0.75f, y, z0) + shift, new Vector3(width + 0.75f, y, z1) + shift], Thick: 1.5f, Height: 3.75f));
        }

        // Ways in: South Gate (land road) and Ferry Landing (north street onto the quay/pier).
        List<WayIn> waysIn =
        [
            new WayIn(SouthGateWay, new Spot(ChaosMap.WinterPorte, new Vector3(gateLocal.X, southY, southWallZ) + shift, 0f), Width: port.GateWidth, Height: 4.25f, Open: true),
            new WayIn(FerryLandingWay, new Spot(ChaosMap.WinterPorte, new Vector3(width * 0.5f, 0f, 0f) + shift, MathF.PI), Width: 4.0f, Open: true),
        ];

        // Streets shifted into WinterPorte place coordinates.
        List<Street> streets = [.. blockTown.Plan.Streets.Select(st => st with { Line = [.. st.Line.Select(p => p + shift)] })];

        // Track prop footprints (in WinterPorte place coordinates) so open-air spots never stand inside a stall/cart/well/crate.
        List<(Vector2 Min, Vector2 Max, string Kind)> propBoxes = [];
        foreach (CellGround cell in blockTown.Shape.Cells)
        {
            BlockDrawing drawing = sketch.Catalogue.Blocks[blockTown[cell.Cell].Block.Name];
            foreach (YardItem item in drawing.Props)
            {
                (Vector3 at, float yaw) = blockTown.Stands(cell.Cell, new Vector3(item.X, 0, item.Z), item.Facing * MathF.PI / 2f);
                YardSize sz = TownCatalogue.Sizes[item.Kind];
                int f = TownSketch.Facing(yaw);
                Vector2 half = f % 2 == 1 ? new(sz.Depth * 0.5f, sz.Width * 0.5f) : new(sz.Width * 0.5f, sz.Depth * 0.5f);
                Vector2 centre = new(at.X + shift.X, at.Z + shift.Z);
                propBoxes.Add((centre - half, centre + half, item.Kind));
            }
        }

        // Build Sites + HouseEntries for all 20 standing houses.
        List<Site> sites = [];
        Dictionary<int, HouseEntry> housesByNumber = [];
        Dictionary<string, int> buildingByHouseId = new(StringComparer.Ordinal);
        Dictionary<string, int> labelCounts = new(StringComparer.Ordinal);

        // First collect all shifted building sites so we can test spot clearance against every house footprint.
        List<(StandingHouse Standing, Site ShiftedSite, bool Enterable, string? EnterableId, string Kind, string Label)> rawHouses = [];
        foreach (StandingHouse h in blockTown.Houses)
        {
            Site orig = blockTown.Plan.SiteOf(h.Number)!;
            Vector2[] outline = [.. orig.Outline.Select(c => c + shift2)];
            TownDoor[] doors = [.. orig.Doors.Select(d => new TownDoor(d.Name, new Spot(ChaosMap.WinterPorte, d.Step.Feet + shift, d.Step.Yaw)))];
            Site shiftedSite = new(h.Number, outline, orig.Floor + shift.Y, orig.Height, doors);
            sites.Add(shiftedSite);

            BlockDrawing drawing = sketch.Catalogue.Blocks[h.Plot.Block.Block.Name];
            TownLot lot = drawing.Plots.Single(p => p.Name == h.Plot.Plot.Name);
            bool enterable = h.House.Name.StartsWith("home/", StringComparison.Ordinal) && lot.Enterable;
            string? enterableId = enterable ? $"quay/{h.Plot.Cell.Column}/{h.Plot.Cell.Row}/{h.Plot.Plot.Name}/{h.House.Name}" : null;
            if (enterableId is not null) buildingByHouseId[enterableId] = h.Number;

            string kind = KindOf(h.House.Name, h.House.Kind);
            string baseLabel = BaseLabelOf(h.House.Name, lot.Name, enterable);
            int count = labelCounts.TryGetValue(baseLabel, out int c) ? c + 1 : 1;
            labelCounts[baseLabel] = count;
            string label = count == 1 ? baseLabel : $"{baseLabel} {count}";
            rawHouses.Add((h, shiftedSite, enterable, enterableId, kind, label));
        }

        bool InsideAnySite(Vector2 pt, float margin, int ignoreNumber = -1)
        {
            foreach (Site s in sites)
            {
                if (s.Number == ignoreNumber) continue;
                Vector2 min = s.Outline[0], max = s.Outline[0];
                for (int i = 1; i < s.Outline.Count; i++)
                {
                    min = Vector2.Min(min, s.Outline[i]);
                    max = Vector2.Max(max, s.Outline[i]);
                }
                if (pt.X >= min.X - margin && pt.X <= max.X + margin && pt.Y >= min.Y - margin && pt.Y <= max.Y + margin)
                    return true;
            }
            return false;
        }

        bool InsideAnyProp(Vector2 pt, float margin)
        {
            foreach ((Vector2 min, Vector2 max, _) in propBoxes)
                if (pt.X >= min.X - margin && pt.X <= max.X + margin && pt.Y >= min.Y - margin && pt.Y <= max.Y + margin)
                    return true;
            return false;
        }

        bool ClearOutdoorSpot(Vector2 pt, float margin = 0.42f) =>
            pt.X > 1.0f && pt.X < width - 1.0f && pt.Y > 1.0f && pt.Y < depth - 1.2f
            && !InsideAnySite(pt, margin) && !InsideAnyProp(pt, margin);

        // Flood-fill 0.5 m cells from WaysIn (South Gate + Ferry Landing) around building footprints and enclosure/terrace
        // walls so enclosed back gardens with no street passage (such as a walled orchard behind a continuous house row)
        // never advertise unreachable public spots to residents.
        Func<Vector2, bool> reachableFromGate = BuildReachability(width, depth, shift2, sites, walls, waysIn);

        bool UsableOutdoorSpot(Vector2 pt, float margin = 0.42f) =>
            ClearOutdoorSpot(pt, margin) && reachableFromGate(pt);

        // Track all placed exterior spot coordinates across buildings and open air so spots never crowd each other in SpotCheck.
        List<Vector2> placedExteriorSpots = [];

        bool ClearOfPlacedExterior(Vector2 pt, float minApart = 0.78f)
        {
            float sq = minApart * minApart;
            for (int k = 0; k < placedExteriorSpots.Count; k++)
                if (Vector2.DistanceSquared(pt, placedExteriorSpots[k]) < sq) return false;
            return true;
        }

        // Open-air spots (Building.OpenAir = 0): reserve the two South Gate watch posts first so adjacent
        // Lantern Row frontage spots never crowd the gate sentries.
        List<TownSpot> openSpots = [];
        HashSet<string> usedOpenNames = new(StringComparer.Ordinal);

        void AddOpen(string name, GoodFor good, Vector3 atInPlace, float yaw, Cover cover = Cover.None, Rest? rest = null)
        {
            Vector2 flat = new(atInPlace.X, atInPlace.Z);
            if (!ClearOfPlacedExterior(flat, 0.72f)) return;
            placedExteriorSpots.Add(flat);
            string unique = name;
            for (int n = 2; !usedOpenNames.Add(unique); n++) unique = $"{name}-{n}";
            openSpots.Add(new TownSpot(unique, good, new Spot(ChaosMap.WinterPorte, atInPlace, yaw), cover) { Rest = rest });
        }

        // 1. South Gate watch posts flanking the 4 m wagon arch, facing south toward approaching travellers.
        AddOpen("south-gate-watch-west", ChaosTownGood.Watch,
            new Vector3(gateLocal.X - 2.3f, southY, depth - 1.8f) + shift, MathF.PI);
        AddOpen("south-gate-watch-east", ChaosTownGood.Watch,
            new Vector3(gateLocal.X + 2.3f, southY, depth - 1.8f) + shift, MathF.PI);

        // Now populate spots for each building (all intact spots & reduced damaged spots).
        List<Building> buildings = [];
        for (int idx = 0; idx < rawHouses.Count; idx++)
        {
            (StandingHouse h, Site shiftedSite, bool enterable, string? enterableId, string kind, string label) = rawHouses[idx];
            Spot doorStep = shiftedSite.Doors[0].Step;
            bool doorReachable = reachableFromGate(new Vector2(doorStep.Feet.X, doorStep.Feet.Z));
            Vector3 footInPlace = h.Foot + shift;
            List<TownSpot> intact = [];
            List<TownSpot> ruined = [];

            if (!doorReachable)
            {
                // Back-garden structure walled off by a continuous neighbour row on this seed: keep its footprint
                // solid in TownPlan, with no public doors or rooms so no resident is ever sent behind a sealed row.
                Site sealedSite = shiftedSite with { Doors = [] };
                sites[idx] = sealedSite;
                housesByNumber[h.Number] = new HouseEntry(
                    h.Number, label, kind, h.House.Name, enterableId, enterable,
                    footInPlace, h.Yaw, doorStep.Feet, doorStep.Yaw, sealedSite, intact, ruined);
                buildings.Add(new Building(h.Number, label, kind, []));
                continue;
            }

            Vector3 doorFwd = Facing.Forward(doorStep.Yaw);
            Vector3 doorRight = new(-doorFwd.Z, 0f, doorFwd.X);

            // Places a clear, non-overlapping outdoor sidewalk spot along the building's front apron.
            bool TryFrontSpot(float preferredLateral, float preferredForward, out Spot spot, float? yawOverride = null)
            {
                float yaw = yawOverride ?? doorStep.Yaw;
                float[] laterals = [preferredLateral, 0f, -0.85f, 0.85f, -1.7f, 1.7f, -2.55f, 2.55f];
                float[] forwards = [preferredForward, 0.35f, 1.15f, 0.0f];
                for (int fi = 0; fi < forwards.Length; fi++)
                {
                    float fwdDist = forwards[fi];
                    for (int li = 0; li < laterals.Length; li++)
                    {
                        Vector3 candidate = doorStep.Feet + doorRight * laterals[li] + doorFwd * fwdDist;
                        Vector2 flat = new(candidate.X, candidate.Z);
                        if (!UsableOutdoorSpot(flat, 0.38f) || !ClearOfPlacedExterior(flat)) continue;
                        placedExteriorSpots.Add(flat);
                        spot = new Spot(ChaosMap.WinterPorte, candidate, yaw);
                        return true;
                    }
                }
                spot = default;
                return false;
            }

            void AddFront(string name, GoodFor good, float lateral, Cover cover, float extraForward = 0.35f, float? yawOverride = null)
            {
                // Angle paired porch/counter spots subtly inward toward their shared conversation/counter focus
                // instead of standing parallel staring blankly into empty air.
                float yaw = yawOverride ?? (MathF.Abs(lateral) > 0.25f
                    ? Facing.Yaw(Vector3.Normalize(doorFwd * 0.65f - doorRight * MathF.Sign(lateral) * 0.76f))
                    : doorStep.Yaw);
                if (TryFrontSpot(lateral, extraForward, out Spot spot, yaw))
                    intact.Add(new TownSpot(name, good, spot, cover));
            }

            // Interior spot inside an enterable hall (facing across the central counter/table toward each other
            // instead of standing side by side staring at a wall), or spaced frontage threshold for non-enterable houses.
            void AddSleep(string name, GoodFor good, int slotIndex)
            {
                if (enterable)
                {
                    Vector3 inward = -Facing.Forward(h.Yaw);
                    Vector3 right = new(-inward.Z, 0f, inward.X);
                    float sideOffset = slotIndex switch { 0 => -0.9f, 1 => 0.9f, _ => 0f };
                    float backOffset = slotIndex >= 2 ? 0.6f : 1.1f;
                    Vector3 pos = footInPlace + inward * backOffset + right * sideOffset + Vector3.UnitY * 0.125f;
                    // Focal point at the room's central table/desk so occupants face across the room toward one another.
                    Vector3 tableFocus = footInPlace + inward * 1.1f + Vector3.UnitY * 0.125f;
                    Vector3 toTable = tableFocus - pos;
                    float faceTableYaw = toTable.LengthSquared() > 0.04f ? Facing.Yaw(toTable) : h.Yaw;
                    intact.Add(new TownSpot(name, good, new Spot(ChaosMap.WinterPorte, pos, faceTableYaw), Cover.Indoors));
                    return;
                }
                float lat = slotIndex switch { 0 => -0.85f, 1 => 0.85f, _ => 1.7f };
                float faceDoorYaw = Facing.Yaw(-doorFwd);
                AddFront(name, good, lat, Cover.Indoors, extraForward: 0.35f, yawOverride: faceDoorYaw);
            }

            // Assign realistic Winter Porte roles by building kind.
            switch (kind)
            {
                case "customs":
                    // Two clerks stand angled toward each other across the harbour ledger counter.
                    AddFront("customs-desk", ChaosTownGood.PortWork, -0.55f, Cover.Roof,
                        yawOverride: Facing.Yaw(Vector3.Normalize(doorFwd * 0.55f + doorRight * 0.84f)));
                    AddFront("customs-tally", ChaosTownGood.PortWork, 0.85f, Cover.Roof,
                        yawOverride: Facing.Yaw(Vector3.Normalize(doorFwd * 0.55f - doorRight * 0.84f)));
                    AddSleep("customs-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("customs-guest-1", ChaosTownGood.GuestBed, 1);
                    AddSleep("customs-guest-2", ChaosTownGood.GuestBed, 2);
                    AddFront("customs-shelter-1", ChaosTownGood.Shelter, -1.55f, Cover.Roof);
                    AddFront("customs-seat", ChaosTownGood.HomeSeat, 1.75f, Cover.Roof);
                    break;
                case "packet":
                    AddFront("packet-desk", ChaosTownGood.PortWork, 0f, Cover.Roof);
                    AddSleep("packet-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("packet-guest-1", ChaosTownGood.GuestBed, 1);
                    AddSleep("packet-guest-2", ChaosTownGood.GuestBed, 2);
                    AddFront("packet-shelter-1", ChaosTownGood.Shelter, 1.0f, Cover.Roof);
                    AddFront("packet-seat", ChaosTownGood.HomeSeat, -1.0f, Cover.Roof);
                    break;
                case "baths":
                    AddFront("baths-counter", ChaosTownGood.TradeWork, 0f, Cover.Roof);
                    AddSleep("baths-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("baths-guest-1", ChaosTownGood.GuestBed, 1);
                    AddFront("baths-shelter-1", ChaosTownGood.Shelter, 1.0f, Cover.Roof);
                    AddFront("baths-seat", ChaosTownGood.HomeSeat, -1.0f, Cover.Roof);
                    break;
                case "coffee":
                    AddFront("coffee-counter", ChaosTownGood.TradeWork, 0f, Cover.Roof);
                    AddSleep("coffee-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("coffee-guest-1", ChaosTownGood.GuestBed, 1);
                    if (enterable) AddSleep("coffee-guest-2", ChaosTownGood.GuestBed, 2);
                    AddFront("coffee-shelter-1", ChaosTownGood.Shelter, 1.7f, Cover.Roof);
                    AddFront("coffee-seat", ChaosTownGood.HomeSeat, -1.7f, Cover.Roof);
                    break;
                case "mercer":
                    AddFront("mercer-counter", ChaosTownGood.TradeWork, 0f, Cover.Roof);
                    AddSleep("mercer-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("mercer-bed-2", ChaosTownGood.Bed, 1);
                    AddFront("mercer-shelter", ChaosTownGood.Shelter, 1.7f, Cover.Roof);
                    AddFront("mercer-seat", ChaosTownGood.HomeSeat, -1.7f, Cover.Roof);
                    break;
                case "chandler":
                    AddFront("chandler-counter", ChaosTownGood.TradeWork, 0f, Cover.Roof);
                    AddSleep("chandler-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("chandler-bed-2", ChaosTownGood.Bed, 1);
                    AddFront("chandler-shelter", ChaosTownGood.Shelter, 1.7f, Cover.Roof);
                    AddFront("chandler-seat", ChaosTownGood.HomeSeat, -1.7f, Cover.Roof);
                    break;
                case "yali":
                    AddSleep("yali-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("yali-bed-2", ChaosTownGood.Bed, 1);
                    AddFront("yali-shelter", ChaosTownGood.Shelter, 0f, Cover.Roof);
                    AddFront("yali-seat-1", ChaosTownGood.HomeSeat, -1.7f, Cover.Roof);
                    AddFront("yali-seat-2", ChaosTownGood.HomeSeat, 1.7f, Cover.Roof);
                    break;
                default:
                    AddSleep("house-bed-1", ChaosTownGood.Bed, 0);
                    AddSleep("house-bed-2", ChaosTownGood.Bed, 1);
                    AddFront("house-shelter", ChaosTownGood.Shelter, 0f, Cover.Roof);
                    AddFront("house-seat", ChaosTownGood.HomeSeat, 1.7f, Cover.Roof);
                    break;
            }

            // A damaged/shelled building loses beds, shelter, and trade counter, leaving only an open watch/stand vantage.
            ruined.Add(new TownSpot("ruin-vantage", ChaosTownGood.Stand, new Spot(ChaosMap.WinterPorte, doorStep.Feet + doorFwd * 0.35f, doorStep.Yaw), Cover.None));

            housesByNumber[h.Number] = new HouseEntry(
                h.Number, label, kind, h.House.Name, enterableId, enterable,
                footInPlace, h.Yaw, doorStep.Feet, doorStep.Yaw, shiftedSite, intact, ruined);
            buildings.Add(new Building(h.Number, label, kind, CountRooms(intact)));
        }

        // 2. Authored block spots from style-sets.json (already passage-verified by BlockAccess.cs).
        foreach (CellGround cell in blockTown.Shape.Cells)
        {
            BlockDrawing drawing = sketch.Catalogue.Blocks[blockTown[cell.Cell].Block.Name];
            foreach (YardSpot ys in drawing.Spots)
            {
                (Vector3 at, float yaw) = blockTown.Stands(cell.Cell, new Vector3(ys.X, 0f, ys.Z), ys.Facing * MathF.PI / 2f);
                Vector3 atInPlace = at + shift;
                if (!UsableOutdoorSpot(new Vector2(atInPlace.X, atInPlace.Z), 0.25f)) continue;
                GoodFor good = MapYardSpot(ys.Use, ys.Who);
                AddOpen($"{blockTown[cell.Cell].Block.Name}-{ys.Name}", good, atInPlace, yaw);
            }
        }

        // 3. Silk Market stalls & public benches from authored block props.
        foreach (CellGround cell in blockTown.Shape.Cells)
        {
            BlockDrawing drawing = sketch.Catalogue.Blocks[blockTown[cell.Cell].Block.Name];
            foreach (YardItem item in drawing.Props)
            {
                (Vector3 at, float yaw) = blockTown.Stands(cell.Cell, new Vector3(item.X, 0f, item.Z), item.Facing * MathF.PI / 2f);
                Vector3 atInPlace = at + shift;
                Vector3 fwd = Facing.Forward(yaw);

                if (item.Kind == "bench")
                {
                    // Bench backrest lies along -fwd (+Z in bench local), so sitters stand in front along +fwd and face +fwd.
                    Vector3 standAt = atInPlace + fwd * BenchStandOffset;
                    if (!UsableOutdoorSpot(new Vector2(standAt.X, standAt.Z), 0.30f))
                    {
                        standAt = atInPlace - fwd * BenchStandOffset;
                        yaw = Facing.Yaw(-fwd);
                    }
                    if (UsableOutdoorSpot(new Vector2(standAt.X, standAt.Z), 0.30f))
                    {
                        Rest rest = new(Posture.Sits, atInPlace + Vector3.UnitY * BenchSeatHeight, yaw);
                        AddOpen($"{blockTown[cell.Cell].Block.Name}-bench-{item.Name}", ChaosTownGood.PublicSeat, standAt, yaw, Cover.None, rest);
                    }
                }
                else if (item.Kind == "stall")
                {
                    // Stall counter faces +fwd (-Z in stall local); hawker tends behind it, two shoppers face back across the wares.
                    Vector3 stallRight = new(-fwd.Z, 0f, fwd.X);
                    Vector3 behind = atInPlace - fwd * 1.45f;
                    if (UsableOutdoorSpot(new Vector2(behind.X, behind.Z), 0.30f))
                        AddOpen($"{blockTown[cell.Cell].Block.Name}-stall-{item.Name}", ChaosTownGood.Market, behind, yaw, Cover.Roof);
                    Vector3 frontCenter = atInPlace + fwd * 1.55f;
                    if (UsableOutdoorSpot(new Vector2(frontCenter.X, frontCenter.Z), 0.30f))
                        AddOpen($"{blockTown[cell.Cell].Block.Name}-browse-{item.Name}", ChaosTownGood.Stand, frontCenter, Facing.Yaw(atInPlace - frontCenter));
                    Vector3 frontSide = atInPlace + fwd * 1.62f + stallRight * 1.05f;
                    if (UsableOutdoorSpot(new Vector2(frontSide.X, frontSide.Z), 0.30f))
                        AddOpen($"{blockTown[cell.Cell].Block.Name}-shop-{item.Name}", ChaosTownGood.Stand, frontSide, Facing.Yaw(atInPlace - frontSide));
                }
                else if (item.Kind == "well")
                {
                    // Conversational circle around the square well — people face the well & neighbours across it.
                    for (int k = 0; k < 4; k++)
                    {
                        float angle = k * (MathF.PI * 0.5f) + 0.38f;
                        Vector3 offset = new(MathF.Cos(angle) * 1.85f, 0f, MathF.Sin(angle) * 1.85f);
                        Vector3 spotAt = atInPlace + offset;
                        if (UsableOutdoorSpot(new Vector2(spotAt.X, spotAt.Z), 0.32f))
                            AddOpen($"{blockTown[cell.Cell].Block.Name}-well-{k + 1}", ChaosTownGood.Stand, spotAt, Facing.Yaw(atInPlace - spotAt));
                    }
                }
            }
        }

        // 4. Conversational pairs around Silk Market square (each pair faces one another!) plus Packet Steps & Lantern Row.
        (Vector3 A, Vector3 B)[] marketPairsLocal =
        [
            (new(40.8f, site.RowOffset(1), 37.5f), new(42.4f, site.RowOffset(1), 37.8f)),
            (new(45.2f, site.RowOffset(1), 41.2f), new(45.6f, site.RowOffset(1), 42.8f)),
            (new(38.4f, site.RowOffset(1), 41.2f), new(38.8f, site.RowOffset(1), 42.8f)),
            (new(41.0f, site.RowOffset(1), 46.2f), new(42.6f, site.RowOffset(1), 46.5f)),
            (new(35.2f, site.RowOffset(1), 41.4f), new(35.5f, site.RowOffset(1), 43.0f)),
            (new(48.6f, site.RowOffset(1), 41.4f), new(49.0f, site.RowOffset(1), 43.0f)),
            (new(40.2f, site.RowOffset(1), 34.0f), new(41.8f, site.RowOffset(1), 34.2f)),
            (new(43.2f, site.RowOffset(1), 49.8f), new(44.8f, site.RowOffset(1), 50.0f)),
        ];
        for (int i = 0; i < marketPairsLocal.Length; i++)
        {
            Vector3 pa = marketPairsLocal[i].A + shift;
            Vector3 pb = marketPairsLocal[i].B + shift;
            if (UsableOutdoorSpot(new Vector2(pa.X, pa.Z), 0.35f))
                AddOpen($"market-chat-{i + 1}a", ChaosTownGood.Stand, pa, Facing.Yaw(pb - pa));
            if (UsableOutdoorSpot(new Vector2(pb.X, pb.Z), 0.35f))
                AddOpen($"market-chat-{i + 1}b", ChaosTownGood.Stand, pb, Facing.Yaw(pa - pb));
        }

        // Extra open-air standing pairs along Packet Steps and Lantern Row.
        (Vector3 A, Vector3 B)[] streetPairsLocal =
        [
            (new(40.2f, 0f, 10.0f), new(41.8f, 0f, 10.2f)),
            (new(43.6f, 0f, 15.8f), new(45.2f, 0f, 16.0f)),
            (new(36.0f, 0f, 6.2f), new(37.6f, 0f, 6.4f)),
            (new(40.5f, site.RowOffset(2), 68.0f), new(42.1f, site.RowOffset(2), 68.2f)),
            (new(40.5f, site.RowOffset(2), 75.0f), new(42.1f, site.RowOffset(2), 75.2f)),
            (new(40.5f, site.RowOffset(2), 61.0f), new(42.1f, site.RowOffset(2), 61.2f)),
        ];
        for (int i = 0; i < streetPairsLocal.Length; i++)
        {
            Vector3 pa = streetPairsLocal[i].A + shift;
            Vector3 pb = streetPairsLocal[i].B + shift;
            if (UsableOutdoorSpot(new Vector2(pa.X, pa.Z), 0.35f))
                AddOpen($"street-chat-{i + 1}a", ChaosTownGood.Stand, pa, Facing.Yaw(pb - pa));
            if (UsableOutdoorSpot(new Vector2(pb.X, pb.Z), 0.35f))
                AddOpen($"street-chat-{i + 1}b", ChaosTownGood.Stand, pb, Facing.Yaw(pa - pb));
        }

        // OpenAir is Building 0 at the front of the list.
        buildings.Insert(0, new Building(Building.OpenAir, ChaosPorteSite.SiteName, "open", CountRooms(openSpots)));
        TownPlan plan = new(sites, streets, waysIn) { Walls = walls };

        return new PorteTownModel(sketch, shift, gateInPlace, buildings, plan, openSpots, housesByNumber, buildingByHouseId);
    }

    private static GoodFor MapYardSpot(string use, string who) => (use, who) switch
    {
        ("watch", _) or (_, "watch" or "guard") => ChaosTownGood.Watch,
        ("sell" or "market", _) or (_, "hawker") => ChaosTownGood.Market,
        ("load" or "unload" or "weigh" or "inspect", _) or (_, "porter" or "inspector") => ChaosTownGood.PortWork,
        ("trade", "chandler" or "merchant") => ChaosTownGood.TradeWork,
        ("rest" or "pause", _) => ChaosTownGood.PublicSeat,
        _ => ChaosTownGood.Stand,
    };

    private static string KindOf(string houseName, string fallbackKind)
    {
        if (houseName.StartsWith("home/", StringComparison.Ordinal))
            return houseName[5..];
        return string.IsNullOrWhiteSpace(fallbackKind) ? "townhouse" : fallbackKind;
    }

    private static string BaseLabelOf(string houseName, string plotName, bool enterable) => houseName switch
    {
        "home/customs" => "Customs House",
        "home/packet" => "Packet Office",
        "home/baths" => "Harbour Baths",
        "home/coffee" => "Coffee House",
        "home/mercer" => enterable ? "Silk Mercer" : "Mercer House",
        "home/chandler" => enterable ? "Ship Chandler" : "Chandler House",
        "home/yali" => plotName == "waterview" ? "Waterview Yali" : "Yali House",
        _ => "Townhouse",
    };

    internal static IReadOnlyList<RoomFor> CountRooms(IEnumerable<TownSpot> spots) =>
        [.. spots.GroupBy(s => s.For).Select(g => new RoomFor(g.Key, g.Count()))];

    private static Func<Vector2, bool> BuildReachability(
        float width, float depth, Vector2 shift, IReadOnlyList<Site> sites, IReadOnlyList<TownWall> walls, IReadOnlyList<WayIn> waysIn)
    {
        const float cell = 0.25f;
        const float pad = 2.0f;
        const float body = 0.30f;
        Vector2 least = shift - new Vector2(pad);
        int cols = (int)MathF.Ceiling((width + 2 * pad) / cell) + 1;
        int rows = (int)MathF.Ceiling((depth + 2 * pad) / cell) + 1;
        bool[] blocked = new bool[cols * rows];
        bool[] reached = new bool[cols * rows];

        int Col(float x) => Math.Clamp((int)((x - least.X) / cell), 0, cols - 1);
        int Row(float z) => Math.Clamp((int)((z - least.Y) / cell), 0, rows - 1);

        foreach (Site s in sites)
        {
            Vector2 lo = s.Outline[0], hi = s.Outline[0];
            for (int i = 1; i < s.Outline.Count; i++) { lo = Vector2.Min(lo, s.Outline[i]); hi = Vector2.Max(hi, s.Outline[i]); }
            int c0 = Col(lo.X - body), c1 = Col(hi.X + body), r0 = Row(lo.Y - body), r1 = Row(hi.Y + body);
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                {
                    Vector2 pt = least + new Vector2((c + 0.5f) * cell, (r + 0.5f) * cell);
                    if (pt.X >= lo.X - body && pt.X <= hi.X + body && pt.Y >= lo.Y - body && pt.Y <= hi.Y + body)
                        blocked[r * cols + c] = true;
                }
        }

        foreach (TownWall w in walls)
        {
            float half = w.Thick * 0.5f + body;
            for (int i = 1; i < w.Line.Count; i++)
            {
                Vector2 a = new(w.Line[i - 1].X, w.Line[i - 1].Z);
                Vector2 b = new(w.Line[i].X, w.Line[i].Z);
                Vector2 lo = Vector2.Min(a, b) - new Vector2(half);
                Vector2 hi = Vector2.Max(a, b) + new Vector2(half);
                int c0 = Col(lo.X), c1 = Col(hi.X), r0 = Row(lo.Y), r1 = Row(hi.Y);
                for (int r = r0; r <= r1; r++)
                    for (int c = c0; c <= c1; c++)
                    {
                        Vector2 pt = least + new Vector2((c + 0.5f) * cell, (r + 0.5f) * cell);
                        if (DistToSegment(pt, a, b) <= half) blocked[r * cols + c] = true;
                    }
            }
        }

        // Open gate passages through walls.
        foreach (WayIn way in waysIn)
        {
            Vector2 mid = new(way.At.Feet.X, way.At.Feet.Z);
            float clear = MathF.Max(0.4f, way.Width * 0.5f - body);
            int c0 = Col(mid.X - clear - 1.5f), c1 = Col(mid.X + clear + 1.5f);
            int r0 = Row(mid.Y - clear - 1.5f), r1 = Row(mid.Y + clear + 1.5f);
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                {
                    Vector2 pt = least + new Vector2((c + 0.5f) * cell, (r + 0.5f) * cell);
                    if (Vector2.Distance(pt, mid) <= clear) blocked[r * cols + c] = false;
                }
        }

        Stack<int> stack = [];
        void Push(int c, int r)
        {
            if (c < 0 || c >= cols || r < 0 || r >= rows) return;
            int idx = r * cols + c;
            if (blocked[idx] || reached[idx]) return;
            reached[idx] = true;
            stack.Push(idx);
        }

        foreach (WayIn way in waysIn)
            Push(Col(way.At.Feet.X), Row(way.At.Feet.Z));

        while (stack.TryPop(out int idx))
        {
            int r = idx / cols, c = idx % cols;
            Push(c - 1, r); Push(c + 1, r); Push(c, r - 1); Push(c, r + 1);
        }

        return pt =>
        {
            int cc = Col(pt.X), rr = Row(pt.Y);
            if (reached[rr * cols + cc]) return true;
            for (int dr = -2; dr <= 2; dr++)
                for (int dc = -2; dc <= 2; dc++)
                {
                    int nc = cc + dc, nr = rr + dr;
                    if ((uint)nc < (uint)cols && (uint)nr < (uint)rows && reached[nr * cols + nc])
                        return true;
                }
            return false;
        };

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-6f) return Vector2.Distance(p, a);
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
