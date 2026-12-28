using Chaos.Land;

namespace Chaos.Voxels;

/// <summary>How bare rock is coloured: a trial for Patch (rusty-worlds #13021).</summary>
internal enum ChaosRockColours : byte
{
    Today,

    /// <summary>Every rock the same plain grey, so that only the shape speaks.</summary>
    Grey,

    /// <summary>One calm family for each kind of rock.</summary>
    Calm,
}

internal sealed partial class ChaosVoxelPalette
{
    /// <summary>What the next palette is made with. Only the trial's command sets them.</summary>
    internal static ChaosRockColours NextRockColours { get; set; }
    internal static bool NextRockRelief { get; set; }

    private static Look RockLook(uint slot, Look standard)
    {
        ChaosTerrainMaterial rock = (ChaosTerrainMaterial)slot;
        if (rock is not (ChaosTerrainMaterial.Shale or ChaosTerrainMaterial.Sandstone or ChaosTerrainMaterial.Limestone or ChaosTerrainMaterial.Granite))
            return standard;
        Look look = NextRockColours switch
        {
            ChaosRockColours.Grey => Plain(standard, 0x6E6D69),
            ChaosRockColours.Calm => Plain(standard, rock switch
            {
                ChaosTerrainMaterial.Shale => 0x4C5057u,
                ChaosTerrainMaterial.Sandstone => 0x86705Au,
                ChaosTerrainMaterial.Limestone => 0x7E7B71u,
                _ => 0x5F5F64u,
            }) with { Tones = (.05f, .07f, .16f) },
            _ => standard,
        };
        return NextRockRelief ? look with { Relief = new(RockPictures.Of(rock), Border: 0, Wear: .38f) } : look;
    }

    private static Look Plain(Look standard, uint color) => standard with
    {
        BaseColor = color,
        Tones = (.03f, .02f, .04f),
        Lean = (0xD2D2D4, 0xECEAE6),
        Grime = (standard.Grime.Color, .35f),
        Odd = default,
    };
}
