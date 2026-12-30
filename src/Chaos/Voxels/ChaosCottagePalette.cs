using Chaos.Buildings;
using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>Material slot IDs for the 6.25 cm wilderness cottage <see cref="SpatialSession"/>.</summary>
internal static class ChaosCottageSlot
{
    internal const uint Stone = 1;
    internal const uint StoneDark = 2;
    internal const uint StoneQuoin = 3;
    internal const uint StoneMoss = 4;
    internal const uint Plaster = 5;
    internal const uint PlasterWarm = 6;
    internal const uint Timber = 7;
    internal const uint TimberDark = 8;
    internal const uint Planks = 9;
    internal const uint DoorWood = 10;
    internal const uint ShutterGreen = 11;
    internal const uint Shingle = 12;
    internal const uint ShingleDark = 13;
    internal const uint ShingleMoss = 14;
    internal const uint ChimneyBrick = 15;
    internal const uint ChimneyCap = 16;
    internal const uint Iron = 17;
    internal const uint WindowGlow = 18;
    internal const uint LanternGlow = 19;
    internal const uint WindowLead = 20;
    internal const uint Flagstone = 21;
    internal const uint GardenSoil = 22;
    internal const uint IvyLeaf = 23;
    internal const uint IvyDark = 24;
    internal const uint GeraniumSoil = 25;
    internal const uint CalendulaSoil = 26;
    internal const uint LavenderSoil = 27;
    internal const uint Pumpkin = 28;
    internal const uint Charred = 29;
    internal const uint Firewood = 30;
    internal const uint UpperGlass = 31;
    internal const uint SlateFlag = 32;
    internal const uint WindowBoxSoil = 33;
    internal const uint ClearGlass = 34;
    internal const uint Weatherboard = 70, Ivory = 71, Louver = 72, DeepGreen = 73,
        Teak = 74, Deck = 75, Zinc = 76, Seam = 77, Sash = 78, Sand = 79;
    internal const uint RedStock = 80, PurpleStock = 81, BuffStock = 82, ArchBrick = 83,
        Freestone = 84, Bluestone = 85, RoofSlate = 86, RidgeSlate = 87, CastIron = 88,
        Enamel = 89, GoodsDoor = 90, SkyGlass = 91, SmokedGlass = 92, ClockFace = 93,
        OchreWash = 94, LamplitGlass = 95;
    internal const uint Clinker = 100, Tile = 101, Patina = 102, Copper = 103, Charge = 104,
        Porcelain = 105, Phosphor = 106, Pitch = 109, Core = 110;
    internal const uint BakedClay = 120, Alabaster = 121, Cobalt = 122, Lapis = 123, Peacock = 124,
        Turquoise = 125, Pearl = 126, Gilt = 127, OchreTile = 128, Garnet = 129, Night = 130,
        HoneyGlass = 131, Starlight = 132, Flame = 133;
    internal const uint Limewash = 140, RiverBrick = 141, TilePan = 142, TileRoll = 143, Ink = 144,
        Elm = 145, Lacquer = 146, Paper = 147, Gauze = 148, Boiler = 149, Biscuit = 150, Signal = 151,
        BrassEdge = 152, GaugeWater = 153, Dye = 154, Reed = 155;
    // Retired architectural crew slots. Keep the IDs reserved for old proofs.
    internal const uint Bone = 107, BoneShade = 108;
    internal const uint Limestone = 160, Footing = 161, ShellLime = 162, RedEarth = 163,
        Oxblood = 164, BlueGreen = 165, Lagoon = 166, Maize = 167, Ironwood = 168,
        Basalt = 169, Bronze = 170, SunCloth = 171, PitchBlack = 172, TerraceStone = 173;
    internal const uint Felt = 180, Fleece = 181, Russet = 182, Mulberry = 183, Saffron = 184,
        Woad = 185, IndigoCloth = 186, Lake = 187, Cord = 188, Larch = 189, SplitAsh = 190,
        Tar = 191, Buckle = 192, FeltShade = 193, Dune = 194, Stove = 195;
    internal const uint OxbloodBoard = 200, Carmine = 201, Butter = 202, Lace = 203,
        BottleTin = 204, CopperSeam = 205, WharfStone = 206, Jetty = 207, Pile = 208,
        Bilge = 209, Ensign = 210, LanternPane = 211, SeaGlass = 212, Locket = 213,
        Cinder = 214, StoveTile = 215, SlateBlue = 216, Salt = 217, Snowcap = 218,
        RiverIce = 219, ThinSnow = 220, Hoarfrost = 221, Foam = 222;
}

/// <summary>
/// Architectural VGA pixel-art small-cube palette for <see cref="ChaosCottage"/>.
/// Pairs cool/warm hue-shifted <c>shaders/cubes.wgsl</c> materials with Engine 3.125 cm half-cube
/// surface reliefs (<see cref="IGraphicsService.SetCubeRelief"/>): inset plaster bays, coursed fieldstone
/// ashlar, overlapping roof shingles, louvered shutters, paneled oak doors, Flemish brick, and chamfered quoins.
/// </summary>
internal sealed partial class ChaosCottagePalette : IDisposable
{
    internal const float CornerShade = 0.54f;
    internal static readonly uint[] SeeThroughSlots = [ChaosCottageSlot.ClearGlass];
    internal static readonly VoxelMaterialOcclusion[] Occlusion = [new(ChaosCottageSlot.ClearGlass, false)];
    private static readonly Color White = new(1, 1, 1, 1);

    private sealed record ReliefSpec(string Picture, uint Border, float Wear);

    private sealed record Look(uint BaseColor)
    {
        public float Roughness { get; init; } = 0.90f;
        public float Metalness { get; init; }
        public float Alpha { get; init; } = 1f;
        public float ScreenReflection { get; init; }
        public Vector3 Emission { get; init; }
        public (float Amplitude, float Rate) Flicker { get; init; }
        public (float Cube, float Patch, float Stretch) Tones { get; init; } = (0.18f, 0.16f, 0.20f);
        public Vector2 Patch { get; init; } = new(4, 2);
        public float Stretch { get; init; } = 32;
        public (uint Dark, uint Light) Lean { get; init; } = (0xA8B4CC, 0xFFF2D4);
        public (uint Color, float Amount) Grime { get; init; } = (0x1A1816, 0.64f);
        public (uint Color, float Share, float Clump) Odd { get; init; }
        public float Grain { get; init; } = 0.12f;
        public ReliefSpec? Relief { get; init; }
    }

    // --- 3.125 cm half-cube relief patterns ('.' cuts 1 half-cube deep, '#' stays proud) ---

    /// <summary>Staggered running-bond coursed ashlar/fieldstone masonry with mortar joints (repeats world-wide).</summary>
    private const string StoneCourseRelief = """
        ........................
        .###########.###########
        .###########.###########
        .###########.###########
        .###########.###########
        .###########.###########
        ........................
        #####.###########.######
        #####.###########.######
        #####.###########.######
        #####.###########.######
        #####.###########.######
        """;

    /// <summary>Heavy quarry-dressed foundation stone blocks with deep mortar beds.</summary>
    private const string PlinthStoneRelief = """
        ................................
        .##############..##############.
        .##############..##############.
        .##############..##############.
        .##############..##############.
        .##############..##############.
        .##############..##############.
        ................................
        #######..##############..#######
        #######..##############..#######
        #######..##############..#######
        #######..##############..#######
        #######..##############..#######
        #######..##############..#######
        """;

    /// <summary>Chamfered dressed quoin / lintel / sill block framed around each flat face.</summary>
    private const string QuoinFrameRelief = """
        ............
        .##########.
        .##########.
        .##########.
        .##########.
        .##########.
        .##########.
        .##########.
        .##########.
        .##########.
        .##########.
        ............
        """;

    /// <summary>
    /// Inset cob/limewash plaster bay framed by a proud outer bevel with subtle corner peg dimples
    /// (echoes Asset Studio Voxel Lab inset wall panels so timber-framed plaster reads richly architectural).
    /// </summary>
    private const string InsetPlasterRelief = """
        ########################
        ########################
        ##....................##
        ##....................##
        ##..#..............#..##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##....................##
        ##..#..............#..##
        ##....................##
        ##....................##
        ########################
        ########################
        """;

    /// <summary>Hand-hewn oak framing timber with shallow mortise groove and wooden treenail pegs.</summary>
    private const string TimberBeamRelief = """
        ################
        ################
        ##............##
        ##..#......#..##
        ##............##
        ##............##
        ##............##
        ##............##
        ##............##
        ##............##
        ##............##
        ##............##
        ##..#......#..##
        ##............##
        ################
        ################
        """;

    /// <summary>Horizontal clapboard / oak plank tongue-and-groove seams with staggered board ends.</summary>
    private const string PlanksRelief = """
        ................................
        .##############################.
        .##############################.
        .##############################.
        ................................
        ###############..###############
        ###############..###############
        ###############..###############
        """;

    /// <summary>Paneled cottage oak door: heavy raised stile-and-rail frame around recessed center boards with iron studs.</summary>
    private const string DoorPanelRelief = """
        ####################
        ####################
        ##................##
        ##.#..#......#..#.##
        ##................##
        ##....########....##
        ##....########....##
        ##....########....##
        ##....########....##
        ##................##
        ##....########....##
        ##....########....##
        ##....########....##
        ##....########....##
        ##................##
        ##.#..#......#..#.##
        ##................##
        ####################
        ####################
        """;

    /// <summary>Painted wooden shutter: proud frame enclosing crisp horizontal louver slats.</summary>
    private const string ShutterLouverRelief = """
        ##############
        ##############
        ##..........##
        ##.########.##
        ##..........##
        ##.########.##
        ##..........##
        ##.########.##
        ##..........##
        ##.########.##
        ##..........##
        ##.########.##
        ##..........##
        ##############
        ##############
        """;

    /// <summary>Overlapping staggered cedar/clay roof shingle courses.</summary>
    private const string ShingleRelief = """
        ........................
        .#####.#####.#####.#####
        .#####.#####.#####.#####
        .#####.#####.#####.#####
        .#####.#####.#####.#####
        ........................
        ###.#####.#####.#####.##
        ###.#####.#####.#####.##
        ###.#####.#####.#####.##
        ###.#####.#####.#####.##
        """;

    /// <summary>Fine Flemish-bond hand-fired chimney brickwork.</summary>
    private const string BrickRelief = """
        ........................
        .#######.#######.#######
        .#######.#######.#######
        .#######.#######.#######
        ........................
        ####.#######.#######.###
        ####.#######.#######.###
        ####.#######.#######.###
        """;

    /// <summary>Chamfered garden flagstone stepping slab.</summary>
    private const string FlagstoneRelief = """
        ..........
        .########.
        .########.
        .########.
        .########.
        .########.
        .########.
        .########.
        .########.
        ..........
        """;

    private static readonly Look Flag = new(0x827D78)
    {
        Roughness = .91f,
        Tones = (.055f, .12f, .19f),
        Patch = new(5, 4),
        Stretch = 28,
        Lean = (0x727A8E, 0xE6DEC8),
        Grime = (0x24261E, .66f),
        Grain = .09f,
        Relief = new(FlagstoneRelief, Border: 2, Wear: .22f),
    };

    // The fired colour changes in groups of bricks. Keep the faces quiet
    // enough to read the punched openings from the other end of the street.
    private static Look Stock(uint colour, uint burnt) => new(colour)
    {
        Relief = new(BrickRelief, 0, .04f),
        Tones = (.04f, .13f, .09f), Patch = new(4, 2), Stretch = 25,
        Lean = (0x725059, 0xF9C48A), Odd = (burnt, .055f, .6f),
        Grime = (0x403034, .47f), Grain = .08f,
    };

    private static Look Glaze(uint colour) => new(colour)
    {
        Tones = (.054f, .11f, .05f), Patch = new(5, 4), Roughness = .71f,
        Lean = (0x425184, 0xFFF0B7), Grime = (0x231E3E, .38f), Grain = .07f,
    };

    private static readonly IReadOnlyDictionary<uint, Look> Looks = new Dictionary<uint, Look>
    {
        [ChaosCottageSlot.Stone] = new(0x928C82)
        {
            Roughness = 0.94f,
            Tones = (0.06f, 0.15f, 0.18f),
            Patch = new(5, 3),
            Stretch = 36,
            Lean = (0x7486A4, 0xF4E8C6),
            Grime = (0x201E1A, 0.72f),
            Grain = 0.10f,
            Relief = new(StoneCourseRelief, Border: 0, Wear: 0.16f),
        },
        [ChaosCottageSlot.StoneDark] = new(0x726D6C)
        {
            Roughness = 0.95f,
            Tones = (0.07f, 0.15f, 0.17f),
            Patch = new(6, 3),
            Stretch = 32,
            Lean = (0x4A5876, 0xC6C4BC),
            Grime = (0x16181E, 0.76f),
            Grain = 0.09f,
            Relief = new(PlinthStoneRelief, Border: 0, Wear: 0.23f),
        },
        [ChaosCottageSlot.StoneQuoin] = new(0xAEA28A)
        {
            Roughness = 0.92f,
            Tones = (0.05f, 0.09f, 0.13f),
            Patch = new(4, 3),
            Stretch = 28,
            Lean = (0x7E8CA8, 0xF4ECD6),
            Grime = (0x26221C, 0.64f),
            Grain = 0.08f,
            Relief = new(QuoinFrameRelief, Border: 2, Wear: 0.15f),
        },
        [ChaosCottageSlot.StoneMoss] = new(0x576043)
        {
            Roughness = 0.95f,
            Tones = (0.13f, 0.15f, 0.20f),
            Patch = new(4, 3),
            Stretch = 26,
            Lean = (0x3E5840, 0xB8CE78),
            Grime = (0x141E10, 0.76f),
            Grain = 0.10f,
            Relief = new(StoneCourseRelief, Border: 0, Wear: 0.21f),
        },
        [ChaosCottageSlot.Plaster] = new(0xDBCAAB)
        {
            Roughness = 0.95f,
            Tones = (0.02f, 0.05f, 0.14f),
            Patch = new(6, 6),
            Stretch = 42,
            Lean = (0x909AA8, 0xF8F0DC),
            Grime = (0x443B2E, 0.64f),
            Grain = 0.08f,
            Relief = new(InsetPlasterRelief, Border: 6, Wear: 0.09f),
        },
        [ChaosCottageSlot.PlasterWarm] = new(0xCFB28A)
        {
            Roughness = 0.95f,
            Tones = (0.03f, 0.07f, 0.16f),
            Patch = new(6, 6),
            Stretch = 40,
            Lean = (0x8A807E, 0xF4E6BE),
            Grime = (0x423324, 0.66f),
            Grain = 0.07f,
            Relief = new(InsetPlasterRelief, Border: 6, Wear: 0.08f),
        },
        [ChaosCottageSlot.Timber] = new(0x54332B)
        {
            Roughness = 0.92f,
            Tones = (0.07f, 0.17f, 0.19f),
            Patch = new(2, 8),
            Stretch = 26,
            Lean = (0x403240, 0xBC8E5A), // VGA violet-brown shadows -> warm oak highlights
            Grime = (0x18100C, 0.74f),
            Grain = 0.11f,
            Relief = new(TimberBeamRelief, Border: 3, Wear: 0.15f),
        },
        [ChaosCottageSlot.Charred] = new(0x221D1B) { Grain = .18f, Roughness = .96f, Tones = (.08f, .12f, .07f) },
        [ChaosCottageSlot.TimberDark] = new(0x39242A)
        {
            Roughness = 0.93f,
            Tones = (0.07f, 0.15f, 0.18f),
            Patch = new(2, 8),
            Stretch = 26,
            Lean = (0x261E2C, 0x8E6846),
            Grime = (0x100A08, 0.78f),
            Grain = 0.10f,
            Relief = new(TimberBeamRelief, Border: 2, Wear: 0.14f),
        },
        [ChaosCottageSlot.Planks] = new(0x886240)
        {
            Roughness = 0.90f,
            Tones = (0.18f, 0.18f, 0.18f),
            Patch = new(8, 2),
            Stretch = 32,
            Lean = (0x5E4844, 0xDCAC74),
            Grime = (0x24180E, 0.64f),
            Grain = 0.13f,
            Relief = new(PlanksRelief, Border: 0, Wear: 0.18f),
        },
        [ChaosCottageSlot.DoorWood] = new(0x633822)
        {
            Roughness = 0.86f,
            Tones = (0.06f, 0.20f, 0.16f),
            Patch = new(2, 8),
            Stretch = 24,
            Lean = (0x422628, 0xC07E4A),
            Grime = (0x1A0E08, 0.70f),
            Grain = 0.13f,
            Relief = new(DoorPanelRelief, Border: 4, Wear: 0.14f),
        },
        [ChaosCottageSlot.ShutterGreen] = new(0x3E5D51)
        {
            Roughness = 0.86f,
            Tones = (0.06f, 0.12f, 0.18f),
            Patch = new(4, 4),
            Stretch = 28,
            Lean = (0x244644, 0x90BE8E),
            Grime = (0x12221A, 0.62f),
            Grain = 0.09f,
            Relief = new(ShutterLouverRelief, Border: 3, Wear: 0.10f),
        },
        [ChaosCottageSlot.Shingle] = new(0x844834)
        {
            Roughness = 0.91f,
            Tones = (0.06f, 0.13f, 0.24f),
            Patch = new(3, 2),
            Stretch = 28,
            Lean = (0x50323E, 0xE29E6E),
            Grime = (0x22120E, 0.70f),
            Grain = 0.07f,
            Relief = new(ShingleRelief, Border: 0, Wear: 0.14f),
        },
        [ChaosCottageSlot.ShingleDark] = new(0x693C32)
        {
            Roughness = 0.93f,
            Tones = (0.06f, 0.14f, 0.18f),
            Patch = new(3, 2),
            Stretch = 28,
            Lean = (0x362230, 0xAC7252),
            Grime = (0x160C0A, 0.76f),
            Grain = 0.08f,
            Relief = new(ShingleRelief, Border: 0, Wear: 0.15f),
        },
        [ChaosCottageSlot.ShingleMoss] = new(0x585633)
        {
            Roughness = 0.92f,
            Tones = (0.09f, 0.18f, 0.21f),
            Patch = new(3, 2),
            Stretch = 24,
            Lean = (0x3A5036, 0xB8CC68),
            Grime = (0x141C0C, 0.72f),
            Grain = 0.09f,
            Relief = new(ShingleRelief, Border: 0, Wear: 0.18f),
        },
        [ChaosCottageSlot.ChimneyBrick] = new(0x944A36)
        {
            Roughness = 0.92f,
            Tones = (0.07f, 0.15f, 0.18f),
            Patch = new(4, 2),
            Stretch = 28,
            Lean = (0x5C2E38, 0xEA9A6E),
            Grime = (0x221412, 0.70f),
            Grain = 0.10f,
            Relief = new(BrickRelief, Border: 0, Wear: 0.21f),
        },
        [ChaosCottageSlot.ChimneyCap] = new(0x705B4D)
        {
            Roughness = 0.91f,
            Tones = (0.06f, 0.11f, 0.17f),
            Patch = new(4, 2),
            Stretch = 24,
            Lean = (0x443A3A, 0xB89E82),
            Grime = (0x161210, 0.78f),
            Grain = 0.08f,
            Relief = new(QuoinFrameRelief, Border: 2, Wear: 0.11f),
        },
        [ChaosCottageSlot.Iron] = new(0x2E323A)
        {
            Roughness = 0.42f,
            Metalness = 0.78f,
            Tones = (0.12f, 0.08f, 0.10f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x1C222C, 0x6C7482),
            Grime = (0x101216, 0.55f),
            Grain = 0.08f,
        },
        [ChaosCottageSlot.UpperGlass] = new(0x5E5D65)
        {
            Roughness = .31f,
            Emission = new Vector3(.15f, .125f, .13f),
            Tones = (.04f, .17f, .25f),
            Patch = new(5, 4),
            Lean = (0x53617D, 0xEBC69A),
            Grime = (0x241C2E, .50f),
            Grain = .04f,
        },
        // Antique crown window glass: light cool-green tint with full Fresnel sky/scene reflection.
        [ChaosCottageSlot.ClearGlass] = new(0x7DA2AA)
        {
            Roughness = 0.05f,
            Alpha = 0.16f,
            ScreenReflection = 0.38f,
        },
        [ChaosCottageSlot.WindowGlow] = new(0xD7954C)
        {
            Roughness = 0.35f,
            Emission = new Vector3(.87f, .41f, .13f),
            Flicker = (.05f, 3.6f),
            Tones = (0.18f, 0.10f, 0.12f),
            Patch = new(3, 3),
            Stretch = 16,
            Lean = (0xC46C20, 0xFFE898),
            Grime = (0x542C10, 0.38f),
            Grain = 0.05f,
        },
        [ChaosCottageSlot.LanternGlow] = new(0xFFD87C)
        {
            Roughness = 0.25f,
            Emission = new Vector3(1.65f, 0.98f, 0.30f),
            Flicker = (0.16f, 6.2f),
            Tones = (0.12f, 0.06f, 0.08f),
            Patch = new(2, 2),
            Stretch = 12,
            Lean = (0xDC8C28, 0xFFF4BE),
            Grime = (0x623A12, 0.28f),
            Grain = 0.04f,
        },
        [ChaosCottageSlot.WindowLead] = new(0x32363E)
        {
            Roughness = 0.48f,
            Metalness = 0.55f,
            Tones = (0.10f, 0.06f, 0.08f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x1E222A, 0x6A707C),
            Grime = (0x121418, 0.50f),
        },
        [ChaosCottageSlot.Flagstone] = Flag,
        [ChaosCottageSlot.SlateFlag] = Flag with { BaseColor = 0x625F67 },
        [ChaosCottageSlot.GardenSoil] = new(0x4E3622)
        {
            Roughness = 0.96f,
            Tones = (0.28f, 0.16f, 0.22f),
            Patch = new(3, 2),
            Stretch = 22,
            Lean = (0x32221A, 0x8E6C4C),
            Grime = (0x18100A, 0.72f),
            Odd = (0x685644, 0.06f, 0.4f),
        },
        [ChaosCottageSlot.IvyLeaf] = new(0x3E742C)
        {
            Roughness = 0.84f,
            Tones = (0.42f, 0.16f, 0.22f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x224A2E, 0xA6D458),
            Grime = (0x0E1E0C, 0.74f),
        },
        [ChaosCottageSlot.IvyDark] = new(0x244C20)
        {
            Roughness = 0.88f,
            Tones = (0.36f, 0.14f, 0.20f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x143022, 0x6E9C48),
            Grime = (0x08140A, 0.80f),
        },
        [ChaosCottageSlot.Pumpkin] = new(0xD46820)
        {
            Roughness = 0.88f,
            Tones = (0.22f, 0.12f, 0.14f),
            Patch = new(2, 4),
            Stretch = 14,
            Lean = (0x983C16, 0xF4A848),
            Grime = (0x421E08, 0.52f),
        },
        // One shadow course every 15.6 cm. These are surface cuts in a
        // continuous wall. Reserve real gaps for the gallery and its rails.
        [ChaosCottageSlot.Weatherboard] = new(0xB69F7C)
        {
            Relief = new("########\n########\n########\n########\n........", 0, .03f),
            Tones = (.05f, .07f, .06f), Patch = new(18, 3), Grime = (0x53423A,.41f),
        },
        [ChaosCottageSlot.Sand] = new(0xBF8051)
        {
            Relief = new(InsetPlasterRelief, 4, .08f),
            Tones = (.06f, .1f, .09f), Patch = new(9, 8), Grime = (0x5D3727,.45f),
        },
        [ChaosCottageSlot.Ivory] = new(0xD0C3A4)
        {
            Relief = new("########\n########\n##....##\n##....##\n##....##\n##....##\n########\n########", 2, .03f),
            Tones = (.05f,.07f,.07f), Patch = new(4, 18), Grime = (0x533E35, .4f),
        },
        [ChaosCottageSlot.Louver] = new(0x315B55)
        {
            Relief = new("############\n############\n##........##\n############\n############\n##........##\n############\n############", 2, .06f),
            Patch = new(7, 2), Tones = (.075f,.12f,.08f), Grime = (0x1B242A, .65f),
        },
        [ChaosCottageSlot.DeepGreen] = new(0x213E3D)
        {
            Patch = new(5, 18), Tones = (.08f,.14f,.08f), Grime = (0x161826,.6f),
        },
        [ChaosCottageSlot.Teak] = new(0x70422D)
        {
            Relief = new(DoorPanelRelief, 4, .08f),
            Patch = new(3,16), Tones = (.08f,.10f,.11f), Grime = (0x342025,.6f),
        },
        [ChaosCottageSlot.Deck] = new(0x805540)
        {
            Relief = new(PlanksRelief, 0, .07f),
            Patch = new(4, 24), Tones = (.08f,.11f,.09f), Grime = (0x362423,.5f),
        },
        [ChaosCottageSlot.Zinc] = new(0x53666C)
        {
            Patch = new(7, 16), Tones = (.05f,.11f,.07f), Grime = (0x202732,.44f), Metalness = .09f,
        },
        [ChaosCottageSlot.Seam] = new(0x354852)
        {
            Patch = new(6, 12), Tones = (.06f,.09f,.08f), Grime = (0x202832,.46f),
        },
        [ChaosCottageSlot.Sash] = new(0x684C38)
        {
            Emission = new(.12f, .045f, .01f), Tones = (.04f,.06f,.06f), Patch = new(6, 7)
        },
        [ChaosCottageSlot.RedStock] = Stock(0x89493A, 0x734739),
        [ChaosCottageSlot.PurpleStock] = Stock(0x6F3F38, 0x583537),
        [ChaosCottageSlot.BuffStock] = Stock(0xA6815D, 0x957453),
        [ChaosCottageSlot.ArchBrick] = Stock(0xB96442, 0x9C5038),
        [ChaosCottageSlot.Freestone] = new(0xC9B595)
        {
            Tones = (.045f,.095f,.065f), Patch = new(10,4), Grime = (0x403731,.51f),
            Relief = new(QuoinFrameRelief, 2, .08f),
        },
        [ChaosCottageSlot.Bluestone] = new(0x625F60)
        {
            Tones = (.055f,.13f,.1f), Patch = new(10,4), Grime = (0x23242B,.65f),
            Relief = new(StoneCourseRelief, 0, .12f),
        },
        [ChaosCottageSlot.RoofSlate] = new(0x465364)
        {
            Tones = (.06f,.15f,.08f), Patch = new(5,3), Grime = (0x1C2132,.54f),
            Relief = new(ShingleRelief, 0, .07f),
        },
        [ChaosCottageSlot.RidgeSlate] = new(0x2D3845) { Patch = new(7,2), Tones = (.07f,.1f,.06f) },
        [ChaosCottageSlot.CastIron] = new(0x253033) { Roughness = .67f, Metalness = .25f, Tones = (.04f,.08f,.06f) },
        [ChaosCottageSlot.Enamel] = new(0x3C5956) { Roughness = .64f, Metalness = .15f, Tones = (.05f,.08f,.08f) },
        [ChaosCottageSlot.GoodsDoor] = new(0x475645)
        {
            Patch = new(3,18), Tones = (.06f,.12f,.07f), Grime = (0x221F20,.6f),
            Relief = new(".#####\n.#####", 0, .07f),
        },
        [ChaosCottageSlot.SkyGlass] = new(0x77868D) { Roughness = .35f, Tones = (.035f,.08f,.05f), Patch = new(5,6) },
        [ChaosCottageSlot.SmokedGlass] = new(0x3C4B53) { Roughness = .48f, Tones = (.04f,.12f,.06f), Patch = new(5,6) },
        [ChaosCottageSlot.ClockFace] = new(0xC4A87B) { Tones = (.025f,.035f,.02f) },
        [ChaosCottageSlot.OchreWash] = new(0xAF916E)
        {
            Tones = (.045f,.10f,.08f), Patch = new(12,6), Grime = (0x493934,.54f),
            Lean = (0x786469,0xF3CB8C), Grain = .075f,
        },
        [ChaosCottageSlot.LamplitGlass] = new(0xBE8452)
        {
            Tones = (.025f,.14f,.03f), Patch = new(5,6), Emission = new(.31f,.155f,.055f),
        },
        // Dense, washed industrial brick. The light is confined to the
        // conductors, not every glazed tile and brass seam in the building.
        [ChaosCottageSlot.Clinker] = Stock(0x45414A, 0x332F39),
        [ChaosCottageSlot.Tile] = new(0x294A4A)
        {
            Tones = (.046f,.09f,.05f), Patch = new(6,4), Grime = (0x191B28,.55f),
            Relief = new(StoneCourseRelief,0,.04f), Roughness=.67f,
        },
        [ChaosCottageSlot.Patina] = new(0x355F58)
        {
            Tones = (.06f,.14f,.07f), Patch = new(6,6), Grime = (0x1F2929,.63f),
            Odd = (0x61694D,.075f,.7f), Roughness=.67f, Metalness=.2f,
        },
        [ChaosCottageSlot.Copper] = new(0x925935)
        {
            Tones = (.05f,.11f,.08f), Patch = new(3,8), Grime = (0x331F22,.6f),
            Lean = (0x784931,0xFFE19B), Roughness=.57f, Metalness=.32f,
        },
        [ChaosCottageSlot.Porcelain] = new(0xB5AF95)
        {
            Tones = (.045f,.07f,.04f), Patch = new(12,5), Grime = (0x4A3937,.52f),
            Relief = new(QuoinFrameRelief,2,.035f), Roughness=.74f,
        },
        [ChaosCottageSlot.Charge] = new(0x174442) { Emission = new(.004f,.067f,.035f), Tones = (.06f,.09f,.04f) },
        [ChaosCottageSlot.Phosphor] = new(0x55A587) { Emission = new(.048f,.44f,.23f), Tones = (.04f,.03f,.015f), Flicker=(.10f,3) },
        [ChaosCottageSlot.Core] = new(0x89D4B1) { Emission = new(.15f,1.4f,.72f), Tones = (0,0,0) },
        [ChaosCottageSlot.Pitch] = new(0x151823) { Tones = (.03f,.055f,.03f) },
        [ChaosCottageSlot.BakedClay] = Stock(0xAA764F, 0x92583E),
        [ChaosCottageSlot.Alabaster] = new(0xC3A27C)
        {
            Tones = (.025f, .082f, .12f), Patch = new(9, 6), Grime = (0x5E342A, .45f),
        },
        [ChaosCottageSlot.Cobalt] = Glaze(0x172443),
        [ChaosCottageSlot.Lapis] = Glaze(0x264275),
        [ChaosCottageSlot.Peacock] = Glaze(0x125260),
        [ChaosCottageSlot.Turquoise] = Glaze(0x29878B),
        [ChaosCottageSlot.Pearl] = Glaze(0xC9C1A6),
        [ChaosCottageSlot.OchreTile] = Glaze(0xAD6634),
        [ChaosCottageSlot.Garnet] = Glaze(0x75352B),
        [ChaosCottageSlot.Night] = Glaze(0x211B37),
        [ChaosCottageSlot.Gilt] = Glaze(0xBB863F) with { Metalness = .29f, Roughness = .59f },
        [ChaosCottageSlot.HoneyGlass] = Glaze(0xAC5D2F) with { Emission = new(.076f, .024f, .006f) },
        [ChaosCottageSlot.Starlight] = Glaze(0xFDD396) with { Emission = new(1.14f, .54f, .164f) },
        [ChaosCottageSlot.Flame] = Glaze(0xE46826) with { Emission = new(.52f, .083f, .008f), Flicker = (.19f, 5f) },
        // Reedbank distinguishes the warm shutters from the cooler baked
        // tile. Reserve the bright mark for an energised ceramic contact.
        [ChaosCottageSlot.Limewash] = new(0xD4CDB8)
        {
            Tones = (.025f,.095f,.048f), Patch = new(10,9), Stretch=38,
            Lean = (0x798088,0xFFE5BA), Grime = (0x484034,.45f), Grain=.11f
        },
        [ChaosCottageSlot.RiverBrick] = Stock(0x6A6965,0x545252) with { Lean = (0x595D74,0xE6D5B5) },
        [ChaosCottageSlot.TilePan] = new(0x303338)
        {
            Tones = (.035f,.094f,.08f), Patch = new(5,4), Roughness=.76f,
            Relief = new(".######.\n########\n########\n########",0,.045f)
        },
        [ChaosCottageSlot.TileRoll] = new(0x464A4D)
        {
            Tones = (.033f,.11f,.09f), Patch = new(2,6), Roughness=.69f,
            Grime = (0x1A212C,.47f), Stretch=18
        },
        [ChaosCottageSlot.Ink] = new(0x21232B) { Tones=(.036f,.08f,.07f), Patch=new(5,3) },
        [ChaosCottageSlot.Elm] = new(0x5C3930)
        {
            Tones=(.047f,.13f,.10f), Patch=new(3,14), Stretch=22, Grime=(0x201211,.55f),
            Lean=(0x482A28,0xD49160)
        },
        [ChaosCottageSlot.Lacquer] = new(0x913D2B) { Tones=(.035f,.085f,.05f), Patch=new(4,5), Roughness=.67f },
        [ChaosCottageSlot.Paper] = new(0xD3B485) { Tones=(.02f,.075f,.035f), Emission=new(.049f,.024f,.008f) },
        [ChaosCottageSlot.Gauze] = new(0x898781) { Tones=(.028f,.09f,.04f), Patch=new(6,8) },
        [ChaosCottageSlot.Boiler] = new(0x3B5056)
        {
            Tones=(.035f,.083f,.05f), Roughness=.62f, Metalness=.18f, Patch=new(8,8),
            Lean=(0x23344A,0xB8B295), Grime=(0x202427,.38f)
        },
        [ChaosCottageSlot.Biscuit] = Glaze(0xB7B6A2),
        [ChaosCottageSlot.Signal] = Glaze(0xEDA146) with { Emission=new(.84f,.265f,.046f) },
        [ChaosCottageSlot.BrassEdge] = Glaze(0xA57845) with { Metalness=.26f, Roughness=.55f },
        [ChaosCottageSlot.GaugeWater] = Glaze(0x538C9C) with { Roughness=.4f },
        [ChaosCottageSlot.Dye] = new(0x2F475F) { Tones=(.04f,.12f,.12f), Patch=new(4,8), Grain=.15f },
        [ChaosCottageSlot.Reed] = new(0xAA8252) { Tones=(.05f,.11f,.06f), Patch=new(12,2), Grain=.13f },
        [ChaosCottageSlot.Limestone] = new(0xBBA47F)
        {
            Tones=(.045f,.13f,.08f), Patch=new(9,5), Grain=.14f,
            Grime=(0x503C32,.53f), Relief=new(StoneCourseRelief,0,.1f),
        },
        [ChaosCottageSlot.Footing] = new(0x766B5D)
        {
            Tones=(.06f,.13f,.09f), Patch=new(10,5), Grain=.14f,
            Grime=(0x372D25,.66f), Relief=new(StoneCourseRelief,0,.14f),
        },
        [ChaosCottageSlot.ShellLime] = Wash(0xD9C49E),
        [ChaosCottageSlot.TerraceStone] = Wash(0xB49A7A) with { Patch = new(14, 9), Grain = .14f },
        [ChaosCottageSlot.RedEarth] = Wash(0xAD4730),
        [ChaosCottageSlot.Oxblood] = Wash(0x6D3028),
        [ChaosCottageSlot.BlueGreen] = Wash(0x1F686A),
        [ChaosCottageSlot.Lagoon] = Wash(0x409793),
        [ChaosCottageSlot.Maize] = Wash(0xDA9337),
        [ChaosCottageSlot.Ironwood] = new(0x593322) { Tones = (.05f, .12f, .11f), Patch = new(4, 15) },
        [ChaosCottageSlot.Basalt] = Wash(0x3F3C41),
        [ChaosCottageSlot.Bronze] = Glaze(0x986438) with { Metalness = .38f, Roughness = .53f },
        [ChaosCottageSlot.SunCloth] = Wash(0xEBD3A8) with { Grain = .17f },
        [ChaosCottageSlot.PitchBlack] = new(0x23232A) { Tones = (.054f, .08f, .06f), Roughness = .58f, Metalness = .28f },
        [ChaosCottageSlot.Felt] = Wool(0xC7AD85),
        [ChaosCottageSlot.Fleece] = Wool(0xDAC39D),
        [ChaosCottageSlot.FeltShade] = Wool(0x997855),
        [ChaosCottageSlot.Russet] = Wool(0x963E2F),
        [ChaosCottageSlot.Mulberry] = Wool(0x6D2737),
        [ChaosCottageSlot.Saffron] = Wool(0xC38235),
        [ChaosCottageSlot.Woad] = Wool(0x355375),
        [ChaosCottageSlot.IndigoCloth] = Wool(0x25324E),
        [ChaosCottageSlot.Lake] = Wool(0x366C6F),
        [ChaosCottageSlot.Cord] = Wool(0x866341),
        [ChaosCottageSlot.Larch] = new(0x804326) { Tones = (.07f,.18f,.1f), Patch = new(3,9), Grain = .19f },
        [ChaosCottageSlot.SplitAsh] = new(0xA97348) { Tones = (.05f,.17f,.14f), Patch = new(4,11), Grain = .16f },
        [ChaosCottageSlot.Tar] = new(0x412829) { Tones = (.08f,.15f,.11f), Patch = new(5,12), Grain = .18f },
        [ChaosCottageSlot.Buckle] = Glaze(0xBE8C45) with { Metalness = .38f, Roughness = .55f },
        [ChaosCottageSlot.Dune] = new(0x715035) { Tones = (.09f,.18f,.08f), Patch = new(7,6), Grain = .19f },
        [ChaosCottageSlot.Stove] = new(0x302B32) { Tones = (.065f,.13f,.08f), Roughness = .65f },
        [ChaosCottageSlot.OxbloodBoard] = Boards(0x7B322B),
        [ChaosCottageSlot.Carmine] = Boards(0xA04731),
        [ChaosCottageSlot.Butter] = Wash(0xD49B59),
        [ChaosCottageSlot.Lace] = Wash(0xE1C596),
        [ChaosCottageSlot.BottleTin] = Wash(0x23494B) with { Metalness = .24f, Roughness = .49f },
        [ChaosCottageSlot.CopperSeam] = Wash(0x40706A) with { Metalness = .28f, Roughness = .55f },
        [ChaosCottageSlot.WharfStone] = new(0x776766)
        {
            Tones=(.07f,.15f,.11f), Patch=new(9,5), Grain=.16f,
            Grime=(0x303445,.72f), Relief=new(StoneCourseRelief,0,.11f)
        },
        [ChaosCottageSlot.Jetty] = Boards(0x83523B),
        [ChaosCottageSlot.Pile] = Boards(0x40282A),
        [ChaosCottageSlot.Bilge] = Wash(0x23212D) with { Metalness = .26f, Roughness = .54f },
        [ChaosCottageSlot.Ensign] = Wool(0xA82827),
        [ChaosCottageSlot.LanternPane] = new(0xE2A24F) { Emission = new(.54f, .20f, .046f), Tones = (.02f, .05f, .03f) },
        [ChaosCottageSlot.SeaGlass] = new(0x445965) { Roughness = .29f, Tones = (.04f, .09f, .05f), Patch = new(7, 11) },
        [ChaosCottageSlot.Locket] = Glaze(0xC08D47) with { Metalness = .45f, Roughness = .45f },
        [ChaosCottageSlot.Cinder] = Wash(0x824131),
        [ChaosCottageSlot.StoveTile] = Glaze(0x326165),
        [ChaosCottageSlot.SlateBlue] = Boards(0x40555E),
        [ChaosCottageSlot.Salt] = Wash(0xB5A798),
        [ChaosCottageSlot.Snowcap] = Frost(0xE9E5D9),
        [ChaosCottageSlot.RiverIce] = Frost(0x628596) with { Roughness = .24f, Metalness = .18f },
        [ChaosCottageSlot.ThinSnow] = Frost(0xA3B9CB),
        [ChaosCottageSlot.Hoarfrost] = Frost(0xCBD5DA),
        [ChaosCottageSlot.Foam] = Frost(0xBCD5D6),
        [ChaosCottageSlot.Firewood] = new(0xA6845C)
        {
            Roughness = 0.92f,
            Tones = (0.34f, 0.18f, 0.16f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x5C422E, 0xE6CAA0),
            Grime = (0x24180E, 0.72f),
            Odd = (0x543824, 0.22f, 0.4f),
        },
    };

    private static Look Frost(uint colour) => new(colour)
    {
        Tones=(.018f,.063f,.027f), Patch=new(19,13), Grain=.078f,
        Lean=(0x7892BE,0xFFEADA), Grime=(0x8F9FB3,.15f)
    };

    private static Look Boards(uint colour) => new(colour)
    {
        Tones=(.045f,.124f,.095f), Patch=new(18,3), Grain=.175f,
        Lean=(0x887CA7,0xFFDEAF), Grime=(0x271C2D,.67f)
    };

    private static Look Wool(uint colour) => new(colour)
    {
        Tones = (.036f,.115f,.085f), Patch = new(8,6), Grain = .2f, Roughness = 1,
        Grime = (0x493032,.5f), Lean = (0x786B88,0xFFD99A)
    };

    private static Look Wash(uint colour) => new(colour)
    {
        Tones=(.032f,.108f,.054f), Patch=new(7,5), Grain=.09f,
        Grime=(0x4C3325,.5f), Lean=(0x706780,0xFAD09D)
    };

    private readonly List<IDisposable> owned = [];

    // Matches the finish numbers in the COTTAGE variant of cubes.wgsl.
    private enum Finish { Plain, Stone, Tile, Flagstone, Joinery }

    internal ChaosCottagePalette(IEngineContext engine, int originVx, int floorVy, int originVz, CottagePlan plan,
        CottageComparison? comparison = null, bool townFittings = false)
    {
        var neighbours = comparison?.Neighbours ?? [];
        var tower = neighbours.FirstOrDefault(p => p.Home.Form.Turret);
        int? neighbourTurret = tower == null ? null : tower.X + tower.Home.East;
        bool includeVeranda = plan.HasVeranda || neighbours.Any(p => p.Home.HasVeranda);
        bool includeUrban = plan.IsUrban || neighbours.Any(p => p.Home.IsUrban);
        bool includeWorks = plan.DeadLabour || neighbours.Any(p => p.Home.DeadLabour);
        bool includeCourt = plan.Celestial || plan.Household.Mosaic
            || neighbours.Any(p => p.Home.Celestial || p.Home.Household.Mosaic);
        bool includeCanal = plan.Canal || plan.Household.CanalTrade
            || neighbours.Any(p => p.Home.Canal || p.Home.Household.CanalTrade);
        bool includeHeights = plan.Heights || plan.Household.HeightsTrade
            || neighbours.Any(p => p.Home.Heights || p.Home.Household.HeightsTrade);
        bool includeCaravan = plan.Caravan || plan.Household.CaravanTrade
            || neighbours.Any(p => p.Home.Caravan || p.Home.Household.CaravanTrade);
        bool includePorte = townFittings || plan.Porte || plan.Household.PorteTrade
            || neighbours.Any(p => p.Home.Porte || p.Home.Household.PorteTrade);
        RenderResource? plain = TryOpenCubeShader(engine);
        RenderResource? cottage = plain is null ? null : TryOpenCubeShader(engine, "COTTAGE");
        // Centres run through the middle of the column at dx = dz = 0.
        Vector4 centres = new Vector4(
            originVx + (neighbourTurret ?? plan.East) + ChaosCottage.TurretX + .5f, originVz + ChaosCottage.TurretZ + .5f,
            originVx + ChaosCottage.WellX + .5f, originVz + ChaosCottage.WellZ + .5f) * ChaosCottage.VoxelSize;
        List<VoxelSceneMaterialBinding> bindings = new(Looks.Count);
        int reliefCount = 0;

        foreach ((uint slot, Look look) in Looks)
        {
            if (slot is >= ChaosCottageSlot.RedStock and < ChaosCottageSlot.Clinker && !includeUrban) continue;
            if (slot is >= ChaosCottageSlot.Clinker and < ChaosCottageSlot.BakedClay && !includeWorks) continue;
            if (slot is >= ChaosCottageSlot.BakedClay and < ChaosCottageSlot.Limewash && !includeCourt) continue;
            if (slot is >= ChaosCottageSlot.Limewash and < ChaosCottageSlot.Limestone && !includeCanal) continue;
            if (slot is >= ChaosCottageSlot.Limestone and < ChaosCottageSlot.Felt && !includeHeights) continue;
            if (slot is >= ChaosCottageSlot.Felt and < ChaosCottageSlot.OxbloodBoard && !includeCaravan) continue;
            if (slot >= ChaosCottageSlot.OxbloodBoard && !includePorte) continue;
            if (slot is >= ChaosCottageSlot.Weatherboard and < ChaosCottageSlot.RedStock && !includeVeranda) continue;
            bool blended = look.Alpha < 1f;
            Vector3 rgb = ChaosVoxelPalette.Linear(look.BaseColor);
            Color baseColor = blended ? new(rgb.X, rgb.Y, rgb.Z, look.Alpha) : ChaosVoxelPalette.Opaque(look.BaseColor);
            MaterialRequest request = new MaterialRequest(
                baseColor,
                default,
                look.Roughness,
                White,
                look.Emission,
                slot is ChaosCottageSlot.Phosphor or ChaosCottageSlot.Core or ChaosCottageSlot.Charge
                    or ChaosCottageSlot.HoneyGlass or ChaosCottageSlot.Starlight or ChaosCottageSlot.Flame
                    or ChaosCottageSlot.Paper or ChaosCottageSlot.Signal ? 1 : 0,
                false) with
            {
                Metalness = look.Metalness,
                AlphaMode = blended ? MaterialAlphaMode.Blend : MaterialAlphaMode.Opaque,
                ScreenReflection = look.ScreenReflection,
            };

            Finish finish = slot switch
            {
                ChaosCottageSlot.Stone or ChaosCottageSlot.StoneDark or ChaosCottageSlot.StoneQuoin
                    or ChaosCottageSlot.StoneMoss => Finish.Stone,
                ChaosCottageSlot.Shingle or ChaosCottageSlot.ShingleDark or ChaosCottageSlot.ShingleMoss
                    or ChaosCottageSlot.RoofSlate or ChaosCottageSlot.RidgeSlate => Finish.Tile,
                ChaosCottageSlot.Flagstone or ChaosCottageSlot.SlateFlag => Finish.Flagstone,
                ChaosCottageSlot.Timber or ChaosCottageSlot.TimberDark or ChaosCottageSlot.Planks
                    or ChaosCottageSlot.DoorWood or ChaosCottageSlot.ShutterGreen
                    or ChaosCottageSlot.Weatherboard or ChaosCottageSlot.Ivory or ChaosCottageSlot.Louver
                    or ChaosCottageSlot.Teak or ChaosCottageSlot.DeepGreen or ChaosCottageSlot.Deck
                    or ChaosCottageSlot.GoodsDoor or ChaosCottageSlot.Elm => Finish.Joinery,
                _ => Finish.Plain,
            };
            bool detailed = finish != Finish.Plain && cottage is not null;
            RenderResource? shader = blended ? null : (detailed ? cottage : plain);
            if (shader is not null)
            {
                request = request with
                {
                    Shader = new MaterialShader(shader,
                        new Vector4(look.Tones.Cube, look.Tones.Patch, look.Tones.Stretch, (slot + 50) * 131f),
                        new Vector4(ChaosVoxelPalette.Linear(look.Lean.Dark), 0),
                        new Vector4(ChaosVoxelPalette.Linear(look.Lean.Light), 0),
                        new Vector4(ChaosVoxelPalette.Linear(look.Grime.Color), look.Grime.Amount)) with
                    {
                        Parameter4 = detailed
                            ? new Vector4(plan.Form.Turret || neighbourTurret.HasValue ? ChaosCottage.TurretRadius * ChaosCottage.VoxelSize : -10f, ChaosCottage.WellRadius * ChaosCottage.VoxelSize,
                                ChaosVoxelCountry.RebaseQuantum, (float)finish)
                            : new Vector4(ChaosVoxelPalette.Linear(look.Odd.Color), look.Odd.Share),
                        Parameter5 = new Vector4(look.Patch, look.Stretch, look.Odd.Clump),
                        Parameter6 = new Vector4(-0.55f, look.Flicker.Amplitude, look.Flicker.Rate, look.Grain),
                        Parameter7 = centres,
                    },
                };
            }

            Material material = Keep(engine.Graphics.CreateMaterial(request));

            // Half-cube 3.125 cm surface relief MUST be registered before the presentation is created.
            if (look.Relief is ReliefSpec relief)
            {
                engine.Graphics.SetCubeRelief(new CubeReliefRequest(material, relief.Picture, relief.Border, relief.Wear));
                reliefCount++;
            }

            bindings.Add(new VoxelSceneMaterialBinding(slot, material));
            if (slot == ChaosCottageSlot.GardenSoil)
            {
                // One earth material. The planting plan lives on the exposed soil cubes.
                bindings.Add(new(ChaosCottageSlot.GeraniumSoil, material));
                bindings.Add(new(ChaosCottageSlot.CalendulaSoil, material));
                bindings.Add(new(ChaosCottageSlot.LavenderSoil, material));
                bindings.Add(new(ChaosCottageSlot.WindowBoxSoil, material));
            }
        }

        roomStart = bindings.Count;
        AddRoomMaterials(engine, bindings, new Vector3(originVx, floorVy, originVz) * ChaosCottage.VoxelSize, plan);
        Bindings = [.. bindings];
        ReliefMaterialCount = reliefCount;
    }

    internal VoxelSceneMaterialBinding[] Bindings { get; }
    internal int ReliefMaterialCount { get; }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private RenderResource? TryOpenCubeShader(IEngineContext engine, string keywords = "")
    {
        try
        {
            return Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/cubes.wgsl") { ShaderKeywords = keywords }).Handle);
        }
        catch (Exception ex)
        {
            if (keywords.Length > 0)
                Console.Error.WriteLine($"chaos: using plain cubes for cottage finishes: {ex.Message}");
            return null;
        }
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }
}
