using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Chaos.Buildings;
using Chaos.Land;
using Chaos.Voxels;

JsonSerializerOptions jsonOpts = new()
{
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    WriteIndented = false,
};

if (args.Length < 2)
{
    PrintUsage();
    return 2;
}

string command = args[0].ToLowerInvariant();
string dir = Path.GetFullPath(args[1]);
if (!Directory.Exists(dir))
{
    Console.Error.WriteLine($"Buildings directory not found: {dir}");
    return 2;
}

try
{
    return command switch
    {
        "styles" => Styles(dir, args[2..], jsonOpts),
        "town" => Styles(dir, args[2..], jsonOpts, true),
        "style-view" => StyleView(dir, args[2..], jsonOpts),
        "cottage" => Cottage(dir, args[2..], jsonOpts),
        "check" => RunCheck(dir, args[2..], jsonOpts),
        "inspect" => RunInspect(dir, args[2..], jsonOpts),
        "blast" => RunBlast(dir, args[2..], jsonOpts),
        "lod" => RunLod(dir, args[2..], jsonOpts),
        "compare" => RunCompare(dir, args[2..], jsonOpts),
        _ => UnknownCommand(command),
    };
}
catch (Exception ex) when (ex is InvalidDataException or JsonException or KeyNotFoundException or FileNotFoundException or FormatException)
{
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        problems = new[] { new { severity = "error", where = "$", message = ex.Message } },
        @checked = Array.Empty<string>(),
    }, jsonOpts));
    return args.Contains("--strict") ? 1 : 0;
}

static int UnknownCommand(string cmd)
{
    Console.Error.WriteLine($"Unknown command '{cmd}'.");
    PrintUsage();
    return 2;
}

static void PrintUsage()
{
    Console.Error.WriteLine("usage:");
    Console.Error.WriteLine("  BuildingCheck styles <content/buildings> [--rules file] [--strict]");
    Console.Error.WriteLine("  BuildingCheck town <content/buildings> [--rules file] [--set id] [--seed n] [--rows 2|3 | --quarter id] [--tiers] [--pin block --turn 0..7] [--strict]");
    Console.Error.WriteLine("  BuildingCheck style-view <content/buildings> <piece> [--palette p] [--lod near|mid|far]");
    Console.Error.WriteLine("  BuildingCheck cottage <content/buildings> [--id home | --seed n --plot n | --all] [--rules file] [--boxes] [--lod near|mid|far] [--model] [--strict]");
    Console.Error.WriteLine("  BuildingCheck check <content/buildings> [<id> <candidate.json>] [--strict]");
    Console.Error.WriteLine("  BuildingCheck inspect <content/buildings> <id> [--palette <p>] [--variant <v>] [--lod near|mid|far] [--boxes]");
    Console.Error.WriteLine("  BuildingCheck blast <content/buildings> <id> <x> <y> <z> <radius> [--palette <p>] [--variant <v>] [--boxes]");
    Console.Error.WriteLine("  BuildingCheck lod <content/buildings> <id> [--palette <p>] [--variant <v>] [--boxes]");
    Console.Error.WriteLine("  BuildingCheck compare <content/buildings> [--palette <p>]");
}

static string? Flag(string[] rest, string name)
{
    for (int i = 0; i < rest.Length - 1; i++)
        if (rest[i] == name) return rest[i + 1];
    return null;
}

static bool HasFlag(string[] rest, string name) => rest.Contains(name);

static int RunCheck(string dir, string[] rest, JsonSerializerOptions jsonOpts)
{
    bool strict = HasFlag(rest, "--strict");
    string[] positional = [.. rest.Where(a => !a.StartsWith("--", StringComparison.Ordinal))];
    ChaosBuildingPaletteSet palettes = ChaosBuildingPaletteSet.LoadFile(Path.Combine(dir, "palettes.json"));

    List<object> problems = [];
    List<string> checkedIds = [];
    Dictionary<string, object> metricsById = [];
    int errorCount = 0;
    var inventory = new StyleInventory();

    void CheckOne(ChaosBuilding b)
    {
        checkedIds.Add(b.Id);
        List<ChaosBuildingProblem> issues = ChaosBuildingValidator.Check(b, palettes);
        foreach (ChaosBuildingProblem p in issues)
        {
            if (p.Severity == "error") errorCount++;
            problems.Add(new { id = b.Id, severity = p.Severity, where = p.Where, message = p.Message });
        }
        ChaosBuildingPalette pal = palettes.GetOrDefault(b.Meta.DefaultPalette);
        metricsById[b.Id] = FormatMetrics(b.Measure(pal));
    }

    void CheckVariants(ChaosBuilding b)
    {
        CheckOne(b);
        inventory.AddModel(b, b.Id);
        if (b.Meta.Parametric is not null)
            foreach (var spec in b.Meta.Parametric.Variants)
            {
                var variant = ChaosBuildingVariants.BuildVariant(b, spec.Id, spec);
                CheckOne(variant);
                inventory.AddModel(variant, b.Id, spec);
            }
    }

    string stylesFile = Path.Combine(dir, BuildingStyles.FileName);
    bool checkStyles = File.Exists(stylesFile);
    if (positional.Length >= 2)
    {
        string candidatePath = positional[1];
        ChaosBuilding candidate = ChaosBuilding.LoadFile(candidatePath);
        CheckVariants(candidate);
        // Editing a named room or turning the front of an authored house can
        // orphan a set member or widen its plot. Exports are standalone copies.
        checkStyles &= errorCount == 0 && File.Exists(Path.Combine(dir, $"{candidate.Id}.json"));
        if (checkStyles)
            inventory = StyleInventory.Collect(ChaosBuildingLibrary.Load(dir), CottageRules.Load(dir), candidate);
    }
    else
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Load(dir);
        foreach (ChaosBuilding b in lib.Buildings.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
            CheckVariants(b);
        if (File.Exists(Path.Combine(dir, CottageRules.FileName)))
        {
            var rules = CottageRules.Load(dir);
            inventory.AddHouseholds(rules);
            foreach (string id in rules.Homes.Keys)
            {
                var proof = ChaosCottage.Prove(rules.Plan(id));
                inventory.AddHome(rules.Plan(id), proof.Model);
                checkedIds.Add(id);
                foreach (var p in proof.Problems)
                {
                    if (p.Severity == "error") errorCount++;
                    problems.Add(new { id, p.Severity, p.Where, p.Message });
                }
                metricsById[id] = FormatMetrics(proof.Model.Measure(proof.Paint));
            }
        }
    }
    if (checkStyles)
        foreach (var issue in BuildingStyles.Read(stylesFile).Check(inventory, palettes))
        {
            if (issue.Severity == "error") errorCount++;
            problems.Add(new { id = "style-sets", issue.Severity, issue.Where, issue.Message });
        }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        ok = errorCount == 0,
        problems,
        @checked = checkedIds,
        metrics = metricsById,
    }, jsonOpts));
    return strict && errorCount > 0 ? 1 : 0;
}

// The proof sheet, destruction and LOD tools all operate on the same solids.
// Cottages also have their own paint and aisle checks.
static (ChaosBuilding, ChaosBuildingPalette, IReadOnlyList<ChaosBuildingProblem>) Resolve(
    string dir, string id, string? palette, string? variant, bool check = false)
{
    var lib = ChaosBuildingLibrary.Load(dir);
    if (!lib.Buildings.ContainsKey(id) && File.Exists(Path.Combine(dir, CottageRules.FileName)))
    {
        var rules = CottageRules.Load(dir);
        if (rules.Homes.ContainsKey(id))
        {
            var proof = ChaosCottage.Prove(rules.Plan(id));
            return (proof.Model, proof.Paint, proof.Problems);
        }
    }
    var b = lib.GetOrBuildVariant(id, variant);
    var paint = lib.Palettes.GetOrDefault(palette ?? b.Meta.DefaultPalette);
    return (b, paint, check ? ChaosBuildingValidator.Check(b, lib.Palettes) : []);
}

static ChaosBuilding AtLod(ChaosBuilding b, string lod) => lod switch
{
    "mid" => ChaosBuildingLod.Downsample(b, "Mid", ChaosBuildingLod.MidCubeMetres, ChaosBuildingLod.MidDistanceHintMetres).Building,
    "far" => ChaosBuildingLod.Downsample(b, "Far", ChaosBuildingLod.FarCubeMetres, 180f).Building,
    _ => b,
};

static int RunInspect(string dir, string[] rest, JsonSerializerOptions jsonOpts)
{
    if (rest.Length < 1) { PrintUsage(); return 2; }
    string id = rest[0];
    string? palName = Flag(rest, "--palette");
    string? variantName = Flag(rest, "--variant");
    string lodName = (Flag(rest, "--lod") ?? "near").ToLowerInvariant();
    bool includeBoxes = HasFlag(rest, "--boxes");

    var (building, pal, problems) = Resolve(dir, id, palName, variantName, check: true);
    ChaosBuildingMetrics metrics = building.Measure(pal);
    ChaosBuilding drawTarget = AtLod(building, lodName);

    object? boxesPayload = includeBoxes ? EncodeBoxes(drawTarget, pal) : null;
    Dictionary<string, string> roleColors = building.Roles.ToDictionary(r => r, r => pal.ResolveColor(r));

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        id = building.Id,
        baseId = id,
        name = building.Name,
        variant = variantName ?? "base",
        palette = pal.Id,
        lod = lodName,
        cube = drawTarget.CubeSize,
        size = new[] { drawTarget.SizeX, drawTarget.SizeZ, drawTarget.SizeY },
        roleColors,
        meta = building.Meta,
        metrics = FormatMetrics(metrics),
        problems = problems.Select(p => new { severity = p.Severity, where = p.Where, message = p.Message }),
        boxes = boxesPayload,
    }, jsonOpts));
    return 0;
}

static int RunBlast(string dir, string[] rest, JsonSerializerOptions jsonOpts)
{
    if (rest.Length < 5) { PrintUsage(); return 2; }
    string id = rest[0];
    float bx = float.Parse(rest[1], CultureInfo.InvariantCulture);
    float by = float.Parse(rest[2], CultureInfo.InvariantCulture);
    float bz = float.Parse(rest[3], CultureInfo.InvariantCulture);
    float radius = float.Parse(rest[4], CultureInfo.InvariantCulture);
    string? palName = Flag(rest, "--palette");
    string? variantName = Flag(rest, "--variant");
    bool includeBoxes = HasFlag(rest, "--boxes");

    var (building, pal, _) = Resolve(dir, id, palName, variantName);
    ChaosBlastSimulationResult sim = ChaosBuildingDestruction.SimulateBlast(building, new Vector3(bx, by, bz), radius);

    object? supportedBoxes = null;
    object? unsupportedBoxes = null;
    if (includeBoxes)
    {
        ChaosBuilding supB = new(building.Id, building.Name, building.CubeSize, building.SizeX, building.SizeY, building.SizeZ,
            [.. building.Roles], [.. building.Marks], sim.PostBlastSupportedGrid, building.Meta);
        ChaosBuilding unsupB = new(building.Id, building.Name, building.CubeSize, building.SizeX, building.SizeY, building.SizeZ,
            [.. building.Roles], [.. building.Marks], sim.UnsupportedMask, building.Meta);
        supportedBoxes = EncodeBoxes(supB, pal);
        unsupportedBoxes = EncodeBoxes(unsupB, pal);
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        id = building.Id,
        palette = pal.Id,
        center = new[] { sim.CenterMetres.X, sim.CenterMetres.Y, sim.CenterMetres.Z },
        radius = sim.RadiusMetres,
        originalSolidCubes = sim.OriginalSolidCubes,
        removedByBlast = sim.RemovedByBlast,
        supportedRemainingCubes = sim.SupportedRemainingCubes,
        unsupportedCollapseCubes = sim.UnsupportedCollapseCubes,
        roofShelterFraction = Math.Round(sim.RoofShelterFraction, 4),
        survivingSpots = sim.SurvivingSpotIds,
        lostSpots = sim.LostSpotIds,
        supportedBoxes,
        unsupportedBoxes,
    }, jsonOpts));
    return 0;
}

static int RunLod(string dir, string[] rest, JsonSerializerOptions jsonOpts)
{
    if (rest.Length < 1) { PrintUsage(); return 2; }
    string id = rest[0];
    string? palName = Flag(rest, "--palette");
    string? variantName = Flag(rest, "--variant");
    bool includeBoxes = HasFlag(rest, "--boxes");

    var (building, pal, _) = Resolve(dir, id, palName, variantName);
    ChaosBuildingLodLevel[] levels = ChaosBuildingLod.BuildAllRings(building);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        id = building.Id,
        palette = pal.Id,
        rings = levels.Select(l => new
        {
            ring = l.RingName,
            cube = l.TargetCubeMetres,
            distanceHintMetres = l.DistanceHintMetres,
            size = new[] { l.SizeX, l.SizeZ, l.SizeY },
            solidCubes = l.SolidCubes,
            silhouetteRetention = Math.Round(l.SilhouetteRetention, 4),
            boxes = includeBoxes ? EncodeBoxes(l.Building, pal) : null,
        }),
    }, jsonOpts));
    return 0;
}

static int RunCompare(string dir, string[] rest, JsonSerializerOptions jsonOpts)
{
    string? palName = Flag(rest, "--palette");
    ChaosBuildingLibrary lib = ChaosBuildingLibrary.Load(dir);
    ChaosBuildingPalette pal = lib.Palettes.GetOrDefault(palName ?? "redgate");

    ChaosBuilding h125 = lib.Get("townhouse_125");
    ChaosBuilding h0625 = lib.Get("townhouse_0625");
    ChaosBuildingMetrics m125 = h125.Measure(pal);
    ChaosBuildingMetrics m0625 = h0625.Measure(pal);

    // Also measure a diverse 20-house street cycling all 5 variants
    string[] variantNames = ["narrow", "standard", "cottage_one", "tall", "wide_merchant"];
    long street125Cubes = 0, street125Faces = 0, street0625Cubes = 0, street0625Faces = 0;
    double street125Ms = 0, street0625Ms = 0;
    foreach (string vn in variantNames)
    {
        ChaosBuildingMetrics v125 = lib.GetOrBuildVariant("townhouse_125", vn).Measure(pal);
        ChaosBuildingMetrics v0625 = lib.GetOrBuildVariant("townhouse_0625", vn).Measure(pal);
        street125Cubes += v125.SolidCubes * 4L;
        street125Faces += v125.GreedyFaces * 4L;
        street125Ms += v125.BuildMilliseconds * 4.0;
        street0625Cubes += v0625.SolidCubes * 4L;
        street0625Faces += v0625.GreedyFaces * 4L;
        street0625Ms += v0625.BuildMilliseconds * 4.0;
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        palette = pal.Id,
        house125 = FormatMetrics(m125),
        house0625 = FormatMetrics(m0625),
        cubeRatio = Math.Round((double)m0625.SolidCubes / Math.Max(1, m125.SolidCubes), 2),
        faceRatio = Math.Round((double)m0625.GreedyFaces / Math.Max(1, m125.GreedyFaces), 2),
        streetOf20 = new
        {
            scale125 = new { solidCubes = street125Cubes, greedyFaces = street125Faces, buildMs = Math.Round(street125Ms, 2) },
            scale0625 = new { solidCubes = street0625Cubes, greedyFaces = street0625Faces, buildMs = Math.Round(street0625Ms, 2) },
        },
    }, jsonOpts));
    return 0;
}

static object FormatMetrics(ChaosBuildingMetrics m) => new
{
    id = m.Id,
    cube = m.CubeSize,
    size = new[] { m.SizeX, m.SizeZ, m.SizeY },
    widthMetres = Math.Round(m.WidthMetres, 3),
    heightMetres = Math.Round(m.HeightMetres, 3),
    depthMetres = Math.Round(m.DepthMetres, 3),
    solidCubes = m.SolidCubes,
    greedyFaces = m.GreedyFaces,
    greedyBoxes = m.GreedyBoxes,
    buildMs = Math.Round(m.BuildMilliseconds, 2),
    streetOf20 = new
    {
        solidCubes = m.StreetOf20SolidCubes,
        greedyFaces = m.StreetOf20GreedyFaces,
        buildMs = Math.Round(m.StreetOf20BuildMilliseconds, 2),
    },
};

static IEnumerable<object> EncodeBoxes(ChaosBuilding b, ChaosBuildingPalette pal)
{
    // Map slot -> display hex colour
    Dictionary<uint, string> slotColors = [];
    foreach (ChaosRoleMaterial rm in pal.Roles.Values)
        slotColors.TryAdd(rm.Slot, rm.ColorHex);

    List<ChaosStructureBox> boxes = b.ToBoxes(Vector3.Zero, Vector3.Zero, 0, pal);
    return boxes.Select(box => new
    {
        min = new[] { MathF.Round(box.Min.X, 4), MathF.Round(box.Min.Y, 4), MathF.Round(box.Min.Z, 4) },
        max = new[] { MathF.Round(box.Max.X, 4), MathF.Round(box.Max.Y, 4), MathF.Round(box.Max.Z, 4) },
        slot = box.MaterialSlot,
        color = slotColors.TryGetValue(box.MaterialSlot, out string? hex) ? hex : "#808080",
    });
}

static int Styles(string dir, string[] rest, JsonSerializerOptions json, bool town = false)
{
    var styles = BuildingStyles.Read(Flag(rest, "--rules") ?? Path.Combine(dir, BuildingStyles.FileName));
    var lib = ChaosBuildingLibrary.Load(dir);
    var rules = Flag(rest, "--cottages") is string cottages ? CottageRules.Read(cottages) : CottageRules.Load(dir);
    var inventory = StyleInventory.Collect(lib, rules);
    var problems = styles.Check(inventory, lib.Palettes);
    TownSketch? sketch=null;
    if(town && problems.Count==0)
    {
        int Number(string flag,int fallback)=>Flag(rest,flag) is string s?int.Parse(s):fallback;
        sketch=TownSketch.Make(styles,inventory,Flag(rest,"--set")??"winter_porte",Number("--seed",7),
            Number("--rows",3),HasFlag(rest,"--tiers"),out string why,Flag(rest,"--pin"),Number("--turn",0),Flag(rest,"--quarter"));
        if(sketch==null)problems.Add(new("error","town.preview",why));
    }
    bool ok = problems.Count == 0;
    // Supply the real plot centres to the editor, including the setback from the street.
    // One unfinished row shouldn't hide the good comparisons in other sets.
    var layouts = styles.Blocks?.Keys
        .Where(id => !problems.Any(p => p.Where == "blocks." + id || p.Where == "blockSide" || p.Where.StartsWith("sets")))
        .ToDictionary(id => id, id =>
            styles.MakeBlock(id, inventory).Plots.Select(p => new { x = p.At.X, z = p.At.Y }));
    Console.WriteLine(JsonSerializer.Serialize(new { ok, problems, inventory, layouts, rules = styles,
        preview=sketch?.Describe(),propSizes=TownCatalogue.Sizes }, json));
    return !ok && HasFlag(rest, "--strict") ? 1 : 0;
}

// Compare every household in the same shell. A household may be shared by
// several homes, and its current owners can move without changing its key.
static int StyleView(string dir, string[] rest, JsonSerializerOptions json)
{
    if (rest.Length == 0) { PrintUsage(); return 2; }
    string[] parts = rest[0].Split('/');
    string lod = Flag(rest, "--lod") ?? "near";
    ChaosBuilding b;
    ChaosBuildingPalette paint;
    object? fittings = null, room = null;
    IEnumerable<object> movingPieces = [];
    if (parts.Length == 2 && parts[0] is "home" or "household")
    {
        var rules = CottageRules.Load(dir);
        var plan = parts[0] == "home" ? rules.Plan(parts[1])
            : new CottagePlan(rules.Reference, rules.Homes[rules.Reference] with { Household = parts[1] },
                rules.Households[parts[1]]);
        // A round room uses its own lattice, rafters and crown. Show that
        // volume for a caravan household if its tent is in the catalogue.
        if (parts[0] == "household" && plan.Household.CaravanTrade)
            plan = rules.Homes.Where(h => h.Value.Household == parts[1])
                .Select(h => rules.Plan(h.Key)).FirstOrDefault(p => p.Caravan) ?? plan;
        var proof = ChaosCottage.Prove(plan);
        b = proof.Model;
        paint = proof.Paint;
        if (parts[0] == "household") fittings = Fittings(plan, proof);
        else if (lod == "near") movingPieces = WorkingPose(plan, proof);
    }
    else if (parts[0] == "model" && parts.Length is 2 or 3 || parts[0] == "room" && parts.Length is 3 or 4)
    {
        var lib = ChaosBuildingLibrary.Load(dir);
        bool interior = parts[0] == "room";
        b = lib.GetOrBuildVariant(parts[1], parts.Length == (interior ? 4 : 3) ? parts[2] : null);
        paint = lib.Palettes.GetOrDefault(Flag(rest, "--palette") ?? b.Meta.DefaultPalette);
        if (interior)
        {
            var r = b.Meta.Rooms.FirstOrDefault(r => r.Id == parts[^1]);
            if (r == null) return Missing();
            float c = b.CubeSize;
            room = new
            {
                min = new[] { r.MinX*c, r.MinY*c, r.MinZ*c },
                max = new[] { r.MaxX*c, r.MaxY*c, r.MaxZ*c }
            };
        }
    }
    else return Missing();
    var target = room is null && fittings is null ? AtLod(b, lod) : b;
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        b.Meta.Front, b.WidthMetres, b.HeightMetres, b.DepthMetres, boxes = EncodeBoxes(target, paint).Concat(movingPieces), room, fittings
    }, json));
    return 0;

    int Missing()
    {
        Console.WriteLine(JsonSerializer.Serialize(new { error = $"Missing style reference '{rest[0]}'." }, json));
        return 1;
    }
}

static int Cottage(string dir, string[] rest, JsonSerializerOptions json)
{
    var rules = Flag(rest, "--rules") is string path ? CottageRules.Read(path) : CottageRules.Load(dir);
    bool all = HasFlag(rest, "--all");
    string id = Flag(rest, "--id") ?? (Flag(rest, "--seed") is string seed
        ? rules.Pick(ulong.Parse(seed, CultureInfo.InvariantCulture),
            int.Parse(Flag(rest, "--plot") ?? "0", CultureInfo.InvariantCulture)).Id : rules.Reference);
    List<object> rows = [];
    bool ok = true;
    foreach (string key in all ? rules.Homes.Keys.ToArray() : new[] { id })
    {
        var plan = rules.Plan(key);
        var proof = ChaosCottage.Prove(plan);
        var b = proof.Model;
        var m = b.Meta;
        var meta = new
        {
            schema = "chaos-building/1", m.Kind, m.Description, plot = new[] { b.WidthMetres, b.DepthMetres },
            m.Front, palette = "redgate", m.BlockMetres, m.Hollow, m.Storeys,
            doors = m.Doors.Select(d => new { d.Id, d.Name, d.Kind, d.Side, at = new[] { d.X,d.Y,d.Z },
                d.Width, d.Height, doorstep = new[] { d.DoorstepX,d.DoorstepY,d.DoorstepZ } }),
            rooms = m.Rooms.Select(r => new { r.Id, r.Name, r.Storey, min = new[] { r.MinX,r.MinY,r.MinZ },
                max = new[] { r.MaxX,r.MaxY,r.MaxZ } }),
            spots = m.Spots.Select(s => new { s.Id, s.Name, s.GoodFor, s.ForWhom, s.Storey,
                at = new[] { s.X,s.Y,s.Z }, s.Facing, s.Indoor }),
        };
        if (proof.Problems.Any(p => p.Severity == "error")) ok = false;
        if (HasFlag(rest, "--model") && !all)
        {
            // Bake a separate sculpting copy. Nothing writes back over the procedural source.
            var model = new
            {
                type = "voxel_model", b.Id, b.Name, surfaces = "chaos_roles", surfaces_file = "surfaces.json",
                cube = b.CubeSize, size = new[] { b.SizeX, b.SizeZ, b.SizeY }, min = new int[3],
                legend = b.Marks.Select((c,i) => (mark:c.ToString(),role:proof.Paint.Roles[b.Roles[i]].SlotName))
                    .ToDictionary(p => p.mark, p => p.role),
                layers = b.EncodeRleLayers().Select(l => new { l.Times, l.Rows }),
                chaos = meta
            };
            Console.WriteLine(JsonSerializer.Serialize(model, json));
            return ok ? 0 : 1;
        }
        string lod = Flag(rest, "--lod") ?? "near";
        var target = AtLod(b, lod);
        rows.Add(new
        {
            b.Id, b.Name, plan.Form, plan.Household, cube = b.CubeSize, metrics = FormatMetrics(b.Measure(proof.Paint)),
            origin = new[] { proof.ZeroX, 0, proof.ZeroZ }, meta, problems = proof.Problems,
            fittings = HasFlag(rest, "--boxes") && lod == "near" ? Fittings(plan, proof) : null,
            boxes = HasFlag(rest, "--boxes") ? EncodeBoxes(target, proof.Paint)
                .Concat(lod == "near" ? WorkingPose(plan, proof) : []) : null,
        });
    }
    Console.WriteLine(JsonSerializer.Serialize(new { ok, homes = rows }, json));
    return ok || !HasFlag(rest, "--strict") ? 0 : 1;
}

// Use the exact in-game rig for the native turntable. Keep moving pieces out
// of the load-bearing model, the coarse shells and the Voxel Lab export.
static IEnumerable<object> WorkingPose(CottagePlan plan, CottageProof proof)
{
    if (!plan.HasMotion) yield break;
    var origin = new Vector3(proof.ZeroX, 0, proof.ZeroZ);
    float cell = proof.Model.CubeSize;
    foreach (var piece in new ShiftMotion(plan).Pose(2.75))
    {
        var mesh = piece.Mesh;
        var step = cell * mesh.PitchCells * piece.Scale;
        var corner = (origin + piece.Corner) * cell;
        var q = piece.Turn;
        float[]? rotation = q == Quaternion.Identity ? null : [q.X, q.Y, q.Z, q.W];
        foreach (var (first, end, slot) in Runs(mesh.Cells, mesh.Width, mesh.Height, mesh.Depth))
        {
            Vector3 centre = corner + Vector3.Transform(.5f * (first + end) * step, q);
            Vector3 half = .5f * (end - first) * step;
            yield return new { min = Coordinates(centre - half), max = Coordinates(centre + half),
                slot, color = $"#{ChaosCottagePalette.Colour(slot):X6}", rotation };
        }
    }

    static float[] Coordinates(Vector3 v) => [MathF.Round(v.X, 5), MathF.Round(v.Y, 5), MathF.Round(v.Z, 5)];
}

// Join runs of the same glaze. Keep quarter cells out of the structural grid.
static IEnumerable<(Vector3 Min, Vector3 Max, uint Slot)> Runs(uint[] cells, int width, int height, int depth)
{
    for (int z = 0; z < depth; z++)
    for (int y = 0; y < height; y++)
    {
        int row = width * (y + height * z);
        for (int x = 0; x < width;)
        {
            int first = x;
            uint slot = cells[row + x++];
            while (x < width && cells[row+x] == slot) x++;
            if (slot != 0) yield return (new(first, y, z), new(x, y+1, z+1), slot);
        }
    }
}

static object Fittings(CottagePlan plan, CottageProof proof)
{
    var room = ChaosCottage.LayOutRoom(plan);
    float cell = proof.Model.CubeSize;
    Vector3 anchor = new Vector3(proof.ZeroX, 0, proof.ZeroZ) * cell;
    List<object> boxes = [];
    foreach (var piece in room.Pieces)
    {
        int side = piece.Side;
        Vector3 origin = anchor + piece.Corner * cell;
        foreach (var (first, end, slot) in Runs(piece.Cells, side, piece.Height, side))
        {
            var min = origin + first * (cell / 4);
            var max = origin + end * (cell / 4);
            boxes.Add(new { min = new[] { min.X, min.Y, min.Z }, max = new[] { max.X, max.Y, max.Z },
                slot, color = $"#{ChaosCottagePalette.Colour(slot):X6}" });
        }
    }
    return new
    {
        boxes, positions = room.Positions.SelectMany(v => new[] { v.X+anchor.X, v.Y, v.Z+anchor.Z }),
        uv = room.Uv.SelectMany(v => new[] { v.X, v.Y }), room.Indices,
        eye = new[] { anchor.X + 1.4f, 1.67f, anchor.Z - 1.45f },
        target = new[] { anchor.X - .91f, 1.05f, anchor.Z + .68f + plan.DeskZ * cell }
    };
}
