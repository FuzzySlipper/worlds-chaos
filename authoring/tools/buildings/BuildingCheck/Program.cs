using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Chaos.Buildings;
using Chaos.Land;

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

    if (positional.Length >= 2)
    {
        string candidatePath = positional[1];
        ChaosBuilding candidate = ChaosBuilding.LoadFile(candidatePath);
        CheckOne(candidate);
    }
    else
    {
        ChaosBuildingLibrary lib = ChaosBuildingLibrary.Load(dir);
        foreach (ChaosBuilding b in lib.Buildings.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            CheckOne(b);
            if (b.Meta.Parametric is not null)
            {
                foreach (ChaosBuildingVariantSpec spec in b.Meta.Parametric.Variants)
                {
                    ChaosBuilding variant = ChaosBuildingVariants.BuildVariant(b, spec.Id, spec);
                    CheckOne(variant);
                }
            }
        }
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

static int RunInspect(string dir, string[] rest, JsonSerializerOptions jsonOpts)
{
    if (rest.Length < 1) { PrintUsage(); return 2; }
    string id = rest[0];
    string? palName = Flag(rest, "--palette");
    string? variantName = Flag(rest, "--variant");
    string lodName = (Flag(rest, "--lod") ?? "near").ToLowerInvariant();
    bool includeBoxes = HasFlag(rest, "--boxes");

    ChaosBuildingLibrary lib = ChaosBuildingLibrary.Load(dir);
    ChaosBuilding building = lib.GetOrBuildVariant(id, variantName);
    ChaosBuildingPalette pal = lib.Palettes.GetOrDefault(palName ?? building.Meta.DefaultPalette);
    List<ChaosBuildingProblem> problems = ChaosBuildingValidator.Check(building, lib.Palettes);
    ChaosBuildingMetrics metrics = building.Measure(pal);

    ChaosBuilding drawTarget = lodName switch
    {
        "mid" => ChaosBuildingLod.Downsample(building, "Mid", ChaosBuildingLod.MidCubeMetres, 40f).Building,
        "far" => ChaosBuildingLod.Downsample(building, "Far", ChaosBuildingLod.FarCubeMetres, 180f).Building,
        _ => building,
    };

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

    ChaosBuildingLibrary lib = ChaosBuildingLibrary.Load(dir);
    ChaosBuilding building = lib.GetOrBuildVariant(id, variantName);
    ChaosBuildingPalette pal = lib.Palettes.GetOrDefault(palName ?? building.Meta.DefaultPalette);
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

    ChaosBuildingLibrary lib = ChaosBuildingLibrary.Load(dir);
    ChaosBuilding building = lib.GetOrBuildVariant(id, variantName);
    ChaosBuildingPalette pal = lib.Palettes.GetOrDefault(palName ?? building.Meta.DefaultPalette);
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

static object EncodeBoxes(ChaosBuilding b, ChaosBuildingPalette pal)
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
