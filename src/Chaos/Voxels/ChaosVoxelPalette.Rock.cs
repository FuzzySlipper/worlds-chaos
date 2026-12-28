using Chaos.Land;

namespace Chaos.Voxels;

/// <summary>The materials of broken rock: the ground's own rock, darker, and moss.</summary>
internal sealed partial class ChaosVoxelPalette
{
    private static Dictionary<uint, Look> WithBrokenRock(Dictionary<uint, Look> looks)
    {
        for (ChaosTerrainMaterial rock = ChaosTerrainMaterial.Shale; rock <= ChaosTerrainMaterial.Granite; rock++)
        {
            Look look = looks[(uint)rock];
            looks[ChaosRockSlot.Of(ChaosRockSlot.Dark, rock)] = look with { BaseColor = Darker(look.BaseColor, .62) };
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

    private static uint Darker(uint colour, double share) =>
        (uint)((colour >> 16 & 255) * share) << 16 | (uint)((colour >> 8 & 255) * share) << 8 | (uint)((colour & 255) * share);
}
