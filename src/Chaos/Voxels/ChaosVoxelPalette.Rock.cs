using System.Text;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>The materials of broken rock: a trial for Patch (rusty-worlds #13021). They are the ground's own rock, darker, or with relief, and moss.</summary>
internal sealed partial class ChaosVoxelPalette
{
    private static Dictionary<uint, Look> WithBrokenRock(Dictionary<uint, Look> looks)
    {
        for (ChaosTerrainMaterial rock = ChaosTerrainMaterial.Shale; rock <= ChaosTerrainMaterial.Granite; rock++)
        {
            Look look = looks[(uint)rock];
            looks[ChaosRockSlot.Of(ChaosRockSlot.Dark, rock)] = look with { BaseColor = Darker(look.BaseColor, .62) };
            looks[ChaosRockSlot.Of(ChaosRockSlot.Relief, rock)] = look with { Relief = new(BlocksPicture(97 * (int)rock), Border: 0, Wear: .12f) };
        }
        looks[ChaosRockSlot.Moss] = new(0x4F5A33)
        {
            Roughness = .96f,
            Tones = (.26f, .14f, .26f),
            Patch = new(2, 1),
            Stretch = 40,
            Lean = (0xA0A088, 0xDCD6A8),
            Grime = (0x15190C, .6f),
            Strength = .9f,
        };
        return looks;
    }

    /// <summary>What the cubes of set-on pieces are made of: the same rock, its dark and moss.</summary>
    internal VoxelSceneMaterialBinding[] RockPieceBindings(ChaosTerrainMaterial rock) =>
        [
        ..new[] { (uint)rock, ChaosRockSlot.Of(ChaosRockSlot.Dark, rock), ChaosRockSlot.Moss }
            .Select(slot => Bindings[Array.IndexOf([.. Looks.Keys], slot)]),
    ];

    private static uint Darker(uint colour, double share) =>
        (uint)((colour >> 16 & 255) * share) << 16 | (uint)((colour >> 8 & 255) * share) << 8 | (uint)((colour & 255) * share);

    /// <summary>Courses of uneven blocks, some lying back, with open seams between them. A dot is cut half a cube deep. It repeats without an edge.</summary>
    private static string BlocksPicture(int seed)
    {
        const int width = 112, height = 72;
        bool[] cut = new bool[width * height];
        Random random = new(seed);
        for (int y = 0; y < height;)
        {
            int high = random.Next(4, 13);
            if (height - y - high < 4) high = height - y;
            int shift = random.Next(width);
            for (int x = 0; x < width;)
            {
                int wide = random.Next(6, 24);
                if (width - x - wide < 7) wide = width - x;
                // Most blocks lie flush and show no seam, or it would look laid by a mason.
                bool back = random.NextDouble() < .36, bed = random.NextDouble() < .4, joint = random.NextDouble() < .25;
                int split = high > 5 && random.NextDouble() < .35 ? random.Next(2, high - 2) : 0;
                for (int dy = 0; dy < high; dy++)
                for (int dx = 0; dx < wide; dx++)
                    cut[(y + dy) * width + (x + dx + shift) % width] = (bed && dy == high - 1) || (joint && dx == wide - 1) || (back && dy >= split) || random.NextDouble() < .012;
                x += wide;
            }
            y += high;
        }
        StringBuilder text = new((width + 1) * height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++) text.Append(cut[y * width + x] ? '.' : '#');
            if (y < height - 1) text.Append('\n');
        }
        return text.ToString();
    }
}
