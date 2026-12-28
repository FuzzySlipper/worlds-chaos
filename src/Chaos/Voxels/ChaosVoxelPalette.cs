using System.Numerics;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>Additional voxel material slots used for small-cube trees and real-voxel grass beyond <see cref="ChaosTerrainMaterial"/>.</summary>
internal static class ChaosTreeSlot
{
    internal const uint OakBark = 18;
    internal const uint OakLeaf = 19;
    internal const uint OakLeafLight = 20;
    internal const uint OakLeafDark = 21;
    internal const uint PineBark = 22;
    internal const uint PineNeedle = 23;
    internal const uint PineNeedleDark = 24;
    internal const uint PineNeedleLight = 25;
    internal const uint GrassBlade = 26;
    internal const uint GrassTip = 27;
    internal const uint WildflowerGold = 28;
    internal const uint WildflowerBlue = 29;
}

/// <summary>
/// Small-cube material palette for Chaos and Opportunity's terrain and trees.
/// Uses <c>shaders/cubes.wgsl</c> for per-cube tone, brick-like strata patches, landscape stretches,
/// corner grime, and odd-cube accents with no external texture files required.
/// </summary>
internal sealed partial class ChaosVoxelPalette : IDisposable
{
    internal const float CornerShade = 0.42f;
    private static readonly Color White = new(1, 1, 1, 1);

    private sealed record ReliefSpec(string Picture, uint Border, float Wear);

    private sealed record Look(uint BaseColor)
    {
        public float Roughness { get; init; } = 0.92f;
        public float Metalness { get; init; }
        public Vector3 Emission { get; init; }
        public (float Cube, float Patch, float Stretch) Tones { get; init; } = (0.18f, 0.14f, 0.24f);
        public Vector2 Patch { get; init; } = new(3, 2);
        public float Stretch { get; init; } = 44;
        public (uint Dark, uint Light) Lean { get; init; } = (0xD6DCE8, 0xFFF4DC);
        public (uint Color, float Amount) Grime { get; init; } = (0x1B1813, 0.58f);
        public (uint Color, float Share, float Clump) Odd { get; init; }
        public float Grain { get; init; } = 0.11f;
        public float Strength { get; init; } = 1.0f;
        public bool NonCollidable { get; init; }
        public ReliefSpec? Relief { get; init; }
    }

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

    private static readonly IReadOnlyDictionary<uint, Look> Looks = WithBrokenRock(new Dictionary<uint, Look>
    {
        [(uint)ChaosTerrainMaterial.Water] = new(0x2F6682)
        {
            Roughness = 0.14f,
            Tones = (0.10f, 0.10f, 0.20f),
            Patch = new(5, 2),
            Stretch = 56,
            Lean = (0x8AB4CC, 0xD6F0FF),
            Grime = (0x133042, 0.45f),
            Odd = (0xA6D4E8, 0.03f, 0.7f),
            Grain = 0.04f,
            Strength = 0.1f,
            NonCollidable = true,
        },
        [(uint)ChaosTerrainMaterial.Grass] = new(0x5A7E36)
        {
            Roughness = 0.91f,
            Tones = (0.30f, 0.16f, 0.34f),
            Patch = new(2, 1),
            Stretch = 54,
            Lean = (0x9CBC9E, 0xF8EC9E),
            Grime = (0x121B0C, 0.65f),
            Odd = (0x8DA242, 0.05f, 0.8f),
            Strength = 0.6f,
        },
        [(uint)ChaosTerrainMaterial.Meadow] = new(0x6E8E3E)
        {
            Roughness = 0.90f,
            Tones = (0.32f, 0.16f, 0.34f),
            Patch = new(2, 1),
            Stretch = 52,
            Lean = (0xA4C29A, 0xFFF2AA),
            Grime = (0x18220E, 0.62f),
            Odd = (0xD6BE58, 0.035f, 0.9f),
            Strength = 0.6f,
        },
        [(uint)ChaosTerrainMaterial.ForestFloor] = new(0x475A2D)
        {
            Roughness = 0.94f,
            Tones = (0.28f, 0.16f, 0.30f),
            Patch = new(2, 2),
            Stretch = 40,
            Lean = (0x7D9268, 0xC8BC7A),
            Grime = (0x14170C, 0.72f),
            Odd = (0x7E5A38, 0.09f, 0.7f),
            Strength = 0.65f,
        },
        [(uint)ChaosTerrainMaterial.Sand] = new(0xC9A86A)
        {
            Roughness = 0.95f,
            Tones = (0.16f, 0.10f, 0.24f),
            Patch = new(4, 1),
            Stretch = 48,
            Lean = (0xC6B292, 0xFFF0C6),
            Grime = (0x4D3C22, 0.45f),
            Odd = (0xE5CFA0, 0.04f, 0.6f),
            Strength = 0.55f,
        },
        [(uint)ChaosTerrainMaterial.Riverbed] = new(0x6B665A)
        {
            Roughness = 0.86f,
            Tones = (0.24f, 0.16f, 0.22f),
            Patch = new(2, 1),
            Stretch = 36,
            Lean = (0x929AA6, 0xD6CCB8),
            Grime = (0x1F2422, 0.65f),
            Odd = (0x8F8A7B, 0.10f, 0.5f),
            Strength = 1.1f,
        },
        [(uint)ChaosTerrainMaterial.Snow] = new(0xDCE4EC)
        {
            Roughness = 0.82f,
            Tones = (0.09f, 0.08f, 0.14f),
            Patch = new(4, 2),
            Stretch = 64,
            Lean = (0xB6CEE8, 0xFFFFFF),
            Grime = (0x6D86A4, 0.35f),
            Grain = 0.06f,
            Strength = 0.45f,
        },
        [(uint)ChaosTerrainMaterial.Ice] = new(0x9BC4DC)
        {
            Roughness = 0.24f,
            Tones = (0.14f, 0.12f, 0.18f),
            Patch = new(3, 2),
            Stretch = 40,
            Lean = (0x78AAC8, 0xEEF8FF),
            Grime = (0x3D627A, 0.42f),
            Grain = 0.05f,
            Strength = 1.2f,
        },
        [(uint)ChaosTerrainMaterial.Soil] = new(0x694A32)
        {
            Roughness = 0.96f,
            Tones = (0.26f, 0.18f, 0.22f),
            Patch = new(3, 2),
            Stretch = 38,
            Lean = (0x94847A, 0xD8BC9C),
            Grime = (0x21150D, 0.66f),
            Odd = (0x806D56, 0.05f, 0.5f),
            Strength = 0.85f,
        },
        [(uint)ChaosTerrainMaterial.Clay] = new(0x7D6249)
        {
            Roughness = 0.93f,
            Tones = (0.18f, 0.14f, 0.22f),
            Patch = new(4, 2),
            Stretch = 48,
            Lean = (0xA89584, 0xDFCCB8),
            Grime = (0x2E2016, 0.58f),
            Strength = 1.0f,
        },
        [(uint)ChaosTerrainMaterial.Gravel] = new(0x7C7971)
        {
            Roughness = 0.95f,
            Tones = (0.18f, 0.12f, 0.20f),
            Patch = new(3, 1),
            Stretch = 60,
            Lean = (0xB0AEA6, 0xE2DFD6),
            Grime = (0x2B2926, 0.56f),
            Strength = 1.0f,
        },
        [(uint)ChaosTerrainMaterial.RoadDirt] = new(0x8A6C48)
        {
            Roughness = 0.94f,
            Tones = (0.20f, 0.14f, 0.24f),
            Patch = new(3, 1),
            Stretch = 42,
            Lean = (0xA69682, 0xE8D4B0),
            Grime = (0x2C2014, 0.55f),
            Odd = (0x9C9282, 0.08f, 0.4f),
            Strength = 1.0f,
        },
        [(uint)ChaosTerrainMaterial.RoadCobble] = new(0x8E897E)
        {
            Roughness = 0.90f,
            Tones = (0.22f, 0.14f, 0.18f),
            Patch = new(2, 2),
            Stretch = 36,
            Lean = (0xA4A8B4, 0xEAE4D4),
            Grime = (0x2A2924, 0.65f),
            Odd = (0x6C7A4A, 0.04f, 0.9f),
            Strength = 1.8f,
        },
        [(uint)ChaosTerrainMaterial.Shale] = new(0x5E605E)
        {
            Roughness = 0.92f,
            Tones = (0.14f, 0.14f, 0.22f),
            Patch = new(6, 1),
            Stretch = 64,
            Lean = (0xA8ACA8, 0xDCE0DC),
            Grime = (0x242624, 0.60f),
            Strength = 1.8f,
        },
        [(uint)ChaosTerrainMaterial.Sandstone] = new(0x8B7E6C)
        {
            Roughness = 0.94f,
            Tones = (0.14f, 0.14f, 0.22f),
            Patch = new(6, 1),
            Stretch = 72,
            Lean = (0xB4A99A, 0xE6DDD0),
            Grime = (0x362F26, 0.56f),
            Strength = 2.0f,
        },
        [(uint)ChaosTerrainMaterial.Limestone] = new(0x9E9A8E)
        {
            Roughness = 0.93f,
            Tones = (0.13f, 0.13f, 0.20f),
            Patch = new(5, 2),
            Stretch = 72,
            Lean = (0xBCB8AE, 0xECE8DE),
            Grime = (0x3A3832, 0.56f),
            Strength = 2.2f,
        },
        [(uint)ChaosTerrainMaterial.Granite] = new(0x767572)
        {
            Roughness = 0.94f,
            Tones = (0.15f, 0.13f, 0.22f),
            Patch = new(3, 2),
            Stretch = 68,
            Lean = (0xAEADA8, 0xE0DFDA),
            Grime = (0x282826, 0.58f),
            Strength = 2.8f,
        },
        [ChaosTreeSlot.OakBark] = new(0x4E3624)
        {
            Roughness = 0.95f,
            Tones = (0.28f, 0.20f, 0.22f),
            Patch = new(1, 5),
            Stretch = 28,
            Grime = (0x160E08, 0.78f),
            Odd = (0x546830, 0.06f, 1.0f),
            Strength = 1.2f,
        },
        [ChaosTreeSlot.OakLeaf] = new(0x3D6D24)
        {
            Roughness = 0.84f,
            Tones = (0.52f, 0.18f, 0.28f),
            Patch = new(2, 2),
            Stretch = 22,
            Lean = (0x7CA678, 0xF8E87C),
            Grime = (0x0E1B08, 0.76f),
            Odd = (0xA89234, 0.04f, 0.7f),
            Strength = 0.3f,
        },
        [ChaosTreeSlot.OakLeafLight] = new(0x649434)
        {
            Roughness = 0.80f,
            Tones = (0.44f, 0.16f, 0.26f),
            Patch = new(2, 2),
            Stretch = 22,
            Lean = (0x98C088, 0xFFF490),
            Grime = (0x16240B, 0.68f),
            Strength = 0.3f,
        },
        [ChaosTreeSlot.OakLeafDark] = new(0x234218)
        {
            Roughness = 0.88f,
            Tones = (0.40f, 0.14f, 0.24f),
            Patch = new(2, 2),
            Stretch = 20,
            Lean = (0x5A7E5E, 0x9AC070),
            Grime = (0x081206, 0.82f),
            Strength = 0.3f,
        },
        [ChaosTreeSlot.PineBark] = new(0x422E20)
        {
            Roughness = 0.95f,
            Tones = (0.26f, 0.18f, 0.20f),
            Patch = new(1, 5),
            Stretch = 28,
            Grime = (0x140D08, 0.78f),
            Strength = 1.2f,
        },
        [ChaosTreeSlot.PineNeedle] = new(0x254A26)
        {
            Roughness = 0.86f,
            Tones = (0.40f, 0.16f, 0.24f),
            Patch = new(2, 2),
            Stretch = 24,
            Lean = (0x5E8472, 0xA8C87A),
            Grime = (0x0A160B, 0.78f),
            Strength = 0.3f,
        },
        [ChaosTreeSlot.PineNeedleDark] = new(0x16301C)
        {
            Roughness = 0.89f,
            Tones = (0.34f, 0.14f, 0.22f),
            Patch = new(2, 2),
            Stretch = 24,
            Lean = (0x4A6B5C, 0x86A46A),
            Grime = (0x060E08, 0.82f),
            Strength = 0.3f,
        },
        [ChaosTreeSlot.PineNeedleLight] = new(0x467634)
        {
            Roughness = 0.82f,
            Tones = (0.38f, 0.16f, 0.24f),
            Patch = new(2, 2),
            Stretch = 24,
            Lean = (0x7CA27C, 0xD6E88A),
            Grime = (0x122210, 0.70f),
            Strength = 0.3f,
        },
        [ChaosTreeSlot.GrassBlade] = new(0x3D6A24)
        {
            Roughness = 0.88f,
            Tones = (0.46f, 0.12f, 0.30f),
            Patch = new(1, 2),
            Stretch = 40,
            Lean = (0x769A6E, 0xD8EA78),
            Grime = (0x0C1608, 0.74f),
            Strength = 0.2f,
            NonCollidable = true,
        },
        [ChaosTreeSlot.GrassTip] = new(0x749C36)
        {
            Roughness = 0.84f,
            Tones = (0.48f, 0.10f, 0.32f),
            Patch = new(1, 1),
            Stretch = 36,
            Lean = (0x9EC27A, 0xFFF48E),
            Grime = (0x18260C, 0.56f),
            Odd = (0xC6B856, 0.08f, 0.6f),
            Strength = 0.2f,
            NonCollidable = true,
        },
        [ChaosTreeSlot.WildflowerGold] = new(0xE8C438)
        {
            Roughness = 0.76f,
            Tones = (0.28f, 0f, 0.10f),
            Patch = new(1, 1),
            Stretch = 24,
            Lean = (0xD89E28, 0xFFF69A),
            Grime = (0x4A3810, 0.35f),
            Strength = 0.15f,
            NonCollidable = true,
        },
        [ChaosTreeSlot.WildflowerBlue] = new(0x7278D4)
        {
            Roughness = 0.78f,
            Tones = (0.28f, 0f, 0.10f),
            Patch = new(1, 1),
            Stretch = 24,
            Lean = (0x545AA8, 0xB8C2FF),
            Grime = (0x24264E, 0.35f),
            Strength = 0.15f,
            NonCollidable = true,
        },
        [ChaosStructureSlot.StoneMasonry] = new(0x7C7972)
        {
            Roughness = 0.92f,
            Tones = (0.20f, 0.16f, 0.18f),
            Patch = new(3, 1),
            Stretch = 32,
            Lean = (0x969CA8, 0xEAE4D6),
            Grime = (0x22201C, 0.68f),
            Odd = (0x626A4A, 0.04f, 0.85f),
            Strength = 2.0f,
            Relief = new(StoneCourseRelief, Border: 0, Wear: 0.34f),
        },
        [ChaosStructureSlot.PlasterWall] = new(0xB8A98E)
        {
            Roughness = 0.90f,
            Tones = (0.14f, 0.12f, 0.16f),
            Patch = new(4, 3),
            Stretch = 38,
            Lean = (0xC0B4A4, 0xFFF4DC),
            Grime = (0x463B2C, 0.52f),
            Strength = 1.4f,
            Relief = new(InsetPlasterRelief, Border: 6, Wear: 0.16f),
        },
        [ChaosStructureSlot.TimberBeam] = new(0x5E4229)
        {
            Roughness = 0.92f,
            Tones = (0.24f, 0.16f, 0.18f),
            Patch = new(1, 5),
            Stretch = 28,
            Lean = (0x7A6252, 0xC6A27C),
            Grime = (0x1B120A, 0.74f),
            Strength = 1.2f,
            Relief = new(TimberBeamRelief, Border: 3, Wear: 0.22f),
        },
        [ChaosStructureSlot.BrickWall] = new(0x8E4E3D)
        {
            Roughness = 0.91f,
            Tones = (0.22f, 0.16f, 0.18f),
            Patch = new(3, 1),
            Stretch = 30,
            Lean = (0xA46864, 0xE6A488),
            Grime = (0x2D1610, 0.66f),
            Odd = (0x6B3C30, 0.08f, 0.6f),
            Strength = 1.8f,
            Relief = new(BrickRelief, Border: 0, Wear: 0.30f),
        },
        [ChaosStructureSlot.SlateRoof] = new(0x464F5C)
        {
            Roughness = 0.86f,
            Tones = (0.18f, 0.14f, 0.18f),
            Patch = new(2, 2),
            Stretch = 36,
            Lean = (0x667892, 0xB8C6D6),
            Grime = (0x181C24, 0.64f),
            Strength = 1.5f,
            Relief = new(ShingleRelief, Border: 0, Wear: 0.24f),
        },
        [ChaosStructureSlot.WoodCrate] = new(0x9C7E4C)
        {
            Roughness = 0.90f,
            Tones = (0.22f, 0.14f, 0.16f),
            Patch = new(2, 2),
            Stretch = 24,
            Lean = (0xB0946E, 0xF2D8A2),
            Grime = (0x362816, 0.58f),
            Strength = 0.9f,
            Relief = new(PlanksRelief, Border: 0, Wear: 0.18f),
        },
        [ChaosStructureSlot.BridgeStone] = new(0x6E6C66)
        {
            Roughness = 0.91f,
            Tones = (0.22f, 0.16f, 0.20f),
            Patch = new(3, 1),
            Stretch = 30,
            Lean = (0x8A92A0, 0xDED8CA),
            Grime = (0x1E2220, 0.72f),
            Odd = (0x4D6440, 0.06f, 0.85f),
            Strength = 1.8f,
            Relief = new(StoneCourseRelief, Border: 0, Wear: 0.36f),
        },
        [ChaosStructureSlot.StonePlinth] = new(0x62666E)
        {
            Roughness = 0.95f,
            Tones = (0.22f, 0.20f, 0.20f),
            Patch = new(6, 3),
            Stretch = 32,
            Lean = (0x4A5876, 0xC6C4BC),
            Grime = (0x16181E, 0.76f),
            Odd = (0x526440, 0.06f, 0.85f),
            Strength = 2.4f,
            Relief = new(PlinthStoneRelief, Border: 0, Wear: 0.42f),
        },
        [ChaosStructureSlot.StoneQuoin] = new(0xA69E8C)
        {
            Roughness = 0.92f,
            Tones = (0.16f, 0.14f, 0.16f),
            Patch = new(4, 3),
            Stretch = 28,
            Lean = (0x7E8CA8, 0xF4ECD6),
            Grime = (0x26221C, 0.64f),
            Strength = 2.2f,
            Relief = new(QuoinFrameRelief, Border: 2, Wear: 0.24f),
        },
        [ChaosStructureSlot.PlasterCream] = new(0xD4C5A6)
        {
            Roughness = 0.94f,
            Tones = (0.12f, 0.09f, 0.18f),
            Patch = new(6, 6),
            Stretch = 42,
            Lean = (0x909AA8, 0xF8F0DC),
            Grime = (0x443B2E, 0.62f),
            Grain = 0.14f,
            Strength = 1.4f,
            Relief = new(InsetPlasterRelief, Border: 6, Wear: 0.16f),
        },
        [ChaosStructureSlot.PlasterWeathered] = new(0x9D927C)
        {
            Roughness = 0.95f,
            Tones = (0.18f, 0.14f, 0.20f),
            Patch = new(5, 4),
            Stretch = 36,
            Lean = (0x7E786E, 0xDDD0B4),
            Grime = (0x363024, 0.70f),
            Grain = 0.15f,
            Strength = 1.2f,
            Relief = new(InsetPlasterRelief, Border: 5, Wear: 0.26f),
        },
        [ChaosStructureSlot.TimberDark] = new(0x3D2A1C)
        {
            Roughness = 0.93f,
            Tones = (0.18f, 0.16f, 0.16f),
            Patch = new(2, 8),
            Stretch = 26,
            Lean = (0x261E2C, 0x8E6846),
            Grime = (0x100A08, 0.78f),
            Grain = 0.14f,
            Strength = 1.3f,
            Relief = new(TimberBeamRelief, Border: 2, Wear: 0.26f),
        },
        [ChaosStructureSlot.PlankFloor] = new(0x886240)
        {
            Roughness = 0.90f,
            Tones = (0.18f, 0.18f, 0.18f),
            Patch = new(8, 2),
            Stretch = 32,
            Lean = (0x5E4844, 0xDCAC74),
            Grime = (0x24180E, 0.64f),
            Grain = 0.13f,
            Strength = 1.1f,
            Relief = new(PlanksRelief, Border: 0, Wear: 0.18f),
        },
        [ChaosStructureSlot.DoorOak] = new(0x643B22)
        {
            Roughness = 0.86f,
            Tones = (0.16f, 0.14f, 0.14f),
            Patch = new(2, 8),
            Stretch = 24,
            Lean = (0x422628, 0xC07E4A),
            Grime = (0x1A0E08, 0.70f),
            Grain = 0.12f,
            Strength = 1.2f,
            Relief = new(DoorPanelRelief, Border: 4, Wear: 0.14f),
        },
        [ChaosStructureSlot.ShutterSage] = new(0x3F6A4E)
        {
            Roughness = 0.86f,
            Tones = (0.16f, 0.12f, 0.16f),
            Patch = new(4, 4),
            Stretch = 28,
            Lean = (0x244644, 0x90BE8E),
            Grime = (0x12221A, 0.62f),
            Strength = 0.9f,
            Relief = new(ShutterLouverRelief, Border: 3, Wear: 0.15f),
        },
        [ChaosStructureSlot.ShutterOchre] = new(0x8C6E3B)
        {
            Roughness = 0.88f,
            Tones = (0.18f, 0.14f, 0.16f),
            Patch = new(4, 4),
            Stretch = 28,
            Lean = (0x5C4422, 0xD8B46E),
            Grime = (0x2A1E0C, 0.64f),
            Strength = 0.9f,
            Relief = new(ShutterLouverRelief, Border: 3, Wear: 0.20f),
        },
        [ChaosStructureSlot.ShutterBurgundy] = new(0x6A2E32)
        {
            Roughness = 0.85f,
            Tones = (0.15f, 0.12f, 0.16f),
            Patch = new(4, 4),
            Stretch = 28,
            Lean = (0x3A161E, 0xB4605C),
            Grime = (0x1E0A0E, 0.64f),
            Strength = 0.9f,
            Relief = new(ShutterLouverRelief, Border: 3, Wear: 0.14f),
        },
        [ChaosStructureSlot.ClayTileRoof] = new(0x8C4A34)
        {
            Roughness = 0.90f,
            Tones = (0.24f, 0.20f, 0.22f),
            Patch = new(3, 2),
            Stretch = 28,
            Lean = (0x522E36, 0xE69A68),
            Grime = (0x24120E, 0.68f),
            Odd = (0x62723C, 0.05f, 0.85f),
            Strength = 1.4f,
            Relief = new(ShingleRelief, Border: 0, Wear: 0.28f),
        },
        [ChaosStructureSlot.ThatchRoof] = new(0x8A784C)
        {
            Roughness = 0.96f,
            Tones = (0.30f, 0.20f, 0.24f),
            Patch = new(2, 4),
            Stretch = 26,
            Lean = (0x584A2E, 0xD8C27C),
            Grime = (0x2A2212, 0.72f),
            Odd = (0x5E6C38, 0.08f, 0.9f),
            Strength = 0.7f,
        },
        [ChaosStructureSlot.WindowLead] = new(0x32363E)
        {
            Roughness = 0.48f,
            Metalness = 0.55f,
            Tones = (0.10f, 0.06f, 0.08f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x1E222A, 0x6A707C),
            Grime = (0x121418, 0.50f),
            Strength = 1.6f,
        },
        [ChaosStructureSlot.WindowGlass] = new(0xF6B854)
        {
            Roughness = 0.35f,
            Emission = new Vector3(0.95f, 0.52f, 0.14f),
            Tones = (0.18f, 0.10f, 0.12f),
            Patch = new(3, 3),
            Stretch = 16,
            Lean = (0xC46C20, 0xFFE898),
            Grime = (0x542C10, 0.38f),
            Grain = 0.05f,
            Strength = 0.4f,
        },
        [ChaosStructureSlot.IronTrim] = new(0x2E323A)
        {
            Roughness = 0.42f,
            Metalness = 0.78f,
            Tones = (0.12f, 0.08f, 0.10f),
            Patch = new(2, 2),
            Stretch = 16,
            Lean = (0x1C222C, 0x6C7482),
            Grime = (0x101216, 0.55f),
            Grain = 0.08f,
            Strength = 2.6f,
        },
        [ChaosStructureSlot.ChimneyBrick] = new(0x9C4A38)
        {
            Roughness = 0.92f,
            Tones = (0.22f, 0.20f, 0.18f),
            Patch = new(4, 2),
            Stretch = 28,
            Lean = (0x5C2E38, 0xEA9A6E),
            Grime = (0x221412, 0.70f),
            Odd = (0x6A3A30, 0.12f, 0.5f),
            Strength = 1.9f,
            Relief = new(BrickRelief, Border: 0, Wear: 0.34f),
        },
    });

    /// <summary>Whether one walks through it, as through blades of grass.</summary>
    internal static bool IsPassable(uint slot) => Looks.TryGetValue(slot, out Look? look) && look.NonCollidable;

    private static readonly VoxelMaterialCollision[] PlayableCollision =
        [.. Looks.Where(entry => entry.Value.NonCollidable).Select(entry => new VoxelMaterialCollision(entry.Key, false))];

    private static readonly VoxelMaterialCollision[] BackdropCollision =
        [.. Looks.Keys.Select(slot => new VoxelMaterialCollision(slot, false))];

    private readonly List<IDisposable> owned = [];
    private readonly Dictionary<uint, MaterialRequest> requests = [];
    private readonly RenderResource? bark;

    internal ChaosVoxelPalette(IEngineContext engine)
    {
        RenderResource? shader = TryOpenShader(engine, "shaders/cubes.wgsl");
        RenderResource? meadow = TryOpenShader(engine, "shaders/meadow.wgsl");
        bark = TryOpenShader(engine, "shaders/bark.wgsl");
        RenderResource? waterFoam = TryOpenDataTexture(engine, "textures/water/foam.png");
        RenderResource? waterRipples = TryOpenDataTexture(engine, "textures/water/ripples.png");

        List<VoxelSceneMaterialBinding> bindings = new(Looks.Count);
        List<VoxelSceneMaterialBinding> painted = new(Looks.Count);
        foreach ((uint slot, Look look) in Looks)
        {
            MaterialRequest request;
            if (slot == (uint)ChaosTerrainMaterial.Water && waterRipples is not null)
            {
                // Animated reflective river & lake water: shallow emerald-teal -> deep indigo with scrolling ripple normals & shoreline foam.
                MaterialWater water = new(
                    Color.FromSrgbHex(0x2B7A80),
                    Color.FromSrgbHex(0x0B2438),
                    2.2f,
                    0.22f,
                    0.62f,
                    new Vector2(0.025f, 0.012f),
                    new Vector2(0.055f, 0.022f),
                    new Vector2(-0.028f, 0.042f),
                    2.6f,
                    waterFoam is not null ? new RenderResourceReference(waterFoam) : default,
                    new RenderResourceReference(waterRipples),
                    new Color(0.32f, 0.62f, 0.68f, 1f),
                    4.5f,
                    0.28f);
                request = new MaterialRequest(new Color(1, 1, 1, 0.72f), default, 0.06f, White, Vector3.Zero, 0, true, MaterialAlphaMode.Blend, 0) with
                {
                    NormalMap = new RenderResourceReference(waterRipples),
                    NormalScale = 0.55f,
                    Water = water,
                };
            }
            else
            {
                request = new MaterialRequest(Opaque(look.BaseColor), default, look.Roughness, White, look.Emission, 0, false) with
                {
                    Metalness = look.Metalness,
                };
                if (shader is not null)
                {
                    request = request with
                    {
                        Shader = new MaterialShader(shader,
                            new Vector4(look.Tones.Cube, look.Tones.Patch, look.Tones.Stretch, slot * 97f),
                            new Vector4(Linear(look.Lean.Dark), 0),
                            new Vector4(Linear(look.Lean.Light), 0),
                            new Vector4(Linear(look.Grime.Color), look.Grime.Amount)) with
                        {
                            Parameter4 = new Vector4(Linear(look.Odd.Color), look.Odd.Share),
                            Parameter5 = new Vector4(look.Patch, look.Stretch, look.Odd.Clump),
                            Parameter6 = new Vector4(-0.55f, 0, 0, look.Grain),
                        },
                    };
                }
            }
            requests[slot] = request;
            Material material = Keep(engine.Graphics.CreateMaterial(request));
            if (look.Relief is ReliefSpec relief)
                engine.Graphics.SetCubeRelief(new CubeReliefRequest(material, relief.Picture, relief.Border, relief.Wear));
            bindings.Add(new VoxelSceneMaterialBinding(slot, material));

            // Both palettes use the same voxel and collision slots. Swap only
            // the three living surfaces, leaving all edits and tracks intact.
            uint? turf = (ChaosTerrainMaterial)slot switch
            {
                ChaosTerrainMaterial.Meadow => 0x627C3B,
                ChaosTerrainMaterial.ForestFloor => 0x405C36,
                ChaosTerrainMaterial.Grass => 0x4B6935,
                _ => null,
            };
            if (turf is uint colour && meadow is not null)
            {
                material = Keep(engine.Graphics.CreateMaterial(new MaterialRequest(
                    Opaque(colour), default, .96f, White, Vector3.Zero, 0, false)
                {
                    Shader = new MaterialShader(meadow, Vector4.Zero),
                }));
            }
            painted.Add(new VoxelSceneMaterialBinding(slot, material));
        }
        Bindings = [.. bindings];
        PaintedBindings = [.. painted];
        HasCubeShader = shader is not null;
    }

    internal VoxelSceneMaterialBinding[] Bindings { get; }
    internal VoxelSceneMaterialBinding[] PaintedBindings { get; }
    internal bool HasCubeShader { get; }

    internal static void ConfigureSession(IEngineContext engine, SpatialSession session, bool collides)
    {
        engine.Voxel.ConfigureVertexOcclusion(new VoxelVertexOcclusionRequest(session, CornerShade));
        VoxelMaterialCollision[] policies = collides ? PlayableCollision : BackdropCollision;
        if (policies.Length > 0) engine.Voxel.ConfigureMaterialCollision(new VoxelMaterialCollisionRequest(session, policies));
    }

    internal static Color ChipColor(uint slot) =>
        Opaque(Looks.TryGetValue(slot, out Look? look) ? look.BaseColor : 0x846D54);

    internal static float Strength(uint slot) =>
        Looks.TryGetValue(slot, out Look? look) ? look.Strength : 1.0f;

    internal static float Strength(ChaosTerrainMaterial material) => Strength((uint)material);

    internal VoxelSceneMaterialBinding[] CreateSwayingTreeBindings(IEngineContext engine, List<IDisposable> keeper)
    {
        uint[] slots =
        [
            ChaosTreeSlot.OakBark, ChaosTreeSlot.OakLeaf, ChaosTreeSlot.OakLeafLight, ChaosTreeSlot.OakLeafDark,
            ChaosTreeSlot.PineBark, ChaosTreeSlot.PineNeedle, ChaosTreeSlot.PineNeedleDark, ChaosTreeSlot.PineNeedleLight,
        ];
        VoxelSceneMaterialBinding[] bindings = new VoxelSceneMaterialBinding[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            uint slot = slots[i];
            bool isLeaf = slot != ChaosTreeSlot.OakBark && slot != ChaosTreeSlot.PineBark;
            Material material = engine.Graphics.CreateMaterial(requests[slot] with
            {
                WindBend = 0.011f,
                WindFlutter = isLeaf ? 0.028f : 0f,
                WindBow = 1.6f,
            });
            keeper.Add(material);
            bindings[i] = new VoxelSceneMaterialBinding(slot, material);
        }
        return bindings;
    }

    internal Material CreateSwayingWoodMaterial(IEngineContext engine, uint slot, List<IDisposable> keeper, bool painted = false)
    {
        MaterialRequest wood = requests[slot];
        if (painted && bark is not null)
        {
            uint colour = slot == ChaosTreeSlot.OakBark ? 0x514740u : 0x513A30u;
            wood = new MaterialRequest(Opaque(colour), default, .95f, White, Vector3.Zero, 0, false)
            {
                Shader = new MaterialShader(bark, new Vector4(slot, 0, 0, 0)),
            };
        }
        Material material = engine.Graphics.CreateMaterial(wood with
        {
            WindBend = 0.011f,
            WindFlutter = 0f,
            WindBow = 1.6f,
        });
        keeper.Add(material);
        return material;
    }

    internal static Vector3 Linear(uint color) => new(Decode(color >> 16), Decode(color >> 8), Decode(color));

    internal static Color Opaque(uint color) => new(Decode(color >> 16), Decode(color >> 8), Decode(color), 1);

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private RenderResource? TryOpenShader(IEngineContext engine, string path)
    {
        try
        {
            return Keep(engine.Graphics.OpenResource(new RenderResourceRequest(path)).Handle);
        }
        catch
        {
            return null;
        }
    }

    private RenderResource? TryOpenDataTexture(IEngineContext engine, string path)
    {
        try
        {
            return Keep(engine.Graphics.OpenResource(new RenderResourceRequest(path, TextureFilter.Linear, TextureWrap.Repeat, TextureColorSpace.Linear)).Handle);
        }
        catch
        {
            return null;
        }
    }

    private static float Decode(uint channel)
    {
        float value = (channel & 255) / 255f;
        return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }
}
