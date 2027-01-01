using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Field;

// A removable study of the lip of a den. The stone sits over the same
// level shelf used for measuring the approach. No edits to the valley.
internal sealed class MantleHollow : IDisposable
{
    internal const float Pitch = ChaosVoxelPitch.Medium;
    internal const int Width = 148, Height = 50, Depth = 82;
    private const int Centre = Width / 2, Floor = 10, Front = 18;
    private readonly MeshResource stone;
    private readonly Appearance look;
    private readonly Vector3 origin;
    private readonly int[] heights = new int[Width * Depth];

    internal MantleHollow(IEngineContext engine, ChaosVoxelCountry country, double x, double z)
    {
        float y = (float)ChaosVoxelPitch.Snap(country.Land.StandHeightAt(x, z), Pitch);
        origin = new((float)x - Centre * Pitch, y - Floor * Pitch, (float)z - Front * Pitch);
        var cells = Carve(heights);
        stone = engine.Graphics.CreateCubeMesh(new CubeMeshRequest(new(Width, Height, Depth),
            Pitch, default, cells, country.Palette.Bindings) { CornerOcclusion = ChaosVoxelPalette.CornerShade });
        look = engine.Graphics.CreateMeshAppearance(stone);
    }

    internal Vector3 Ledge(int across, int deep)
    {
        int x = Centre + across, z = Front + deep;
        return origin + new Vector3(x + .5f, heights[x + z * Width], z + .5f) * Pitch;
    }

    internal AppearanceFact At(ChaosVoxelCountry country, ulong id)
    {
        var at = country.LocalFromWorld(origin.X, origin.Y, origin.Z);
        return new(id, false, 0, new(at, Quaternion.Identity, Vector3.One), look, true, RenderLayer.Scene);
    }

    internal static uint[] Carve(int[] heights)
    {
        const uint light = (uint)ChaosTerrainMaterial.Sandstone;
        const uint seam = (uint)ChaosTerrainMaterial.Shale;
        const uint deep = ChaosRockSlot.Dark;
        uint[] cells = new uint[Width * Height * Depth];
        for (int z = 0; z < Depth; z++)
        for (int x = 0; x < Width; x++)
        {
            int i = x - Centre, k = z - Front;
            double flank = Math.Abs(i);
            double bed = 1.2 * Math.Sin(i * .18 + k * .12) + .7 * Math.Sin(i * .56 - k * .24);
            double lip = -2 + .00013 * Math.Pow(flank - 22, 3) + 2.5 * Math.Sin(i * .21) - .065 * i;
            int top = (int)Math.Min(Height - 1, Floor + 35 + bed + 2.4 * Math.Sin(i * .13)
                - Math.Max(0, flank - 27) * .75 - Math.Max(0, k - 23) * .69);
            for (int h = 0; h < top; h++)
            {
                int j = h - Floor;
                int layer = (int)Math.Floor((h + .072 * i + bed * .65) / 4);
                double outcrop = Math.Floor(1.56 * Math.Sin(layer * 7.1 + i * .12) + 1.12 * Math.Cos(layer * 2.2));
                double toe = j < 6 ? (6 - j) * .47 : 0;
                if (k < lip + outcrop - toe + Math.Max(0, j - 26) * .63) continue;

                // A leaning fissure narrows behind two flared jambs. The
                // throat turns out of sight rather than ending at a door.
                double mid = .13 * j + .057 * k + Math.Max(0, k - 18) * .45;
                double width = 15.8 - .08 * k - .37 * Math.Max(0, k - 14)
                    + .6 * Math.Sin(layer * 2.4) - Math.Max(0, j - 10) * .72;
                if (j < 23 + bed + .12 * i && Math.Abs(i - mid) < width) continue;
                if (flank < 17 && k < -3) continue;
                if (j < 6 && flank < 19 && k < 3) continue;
                // Raised lips in the bedding planes and occasional seams.
                uint rock = k > 11 || (flank < 15 && j < 23) ? deep :
                    layer is 3 or 8 ? (uint)ChaosTerrainMaterial.Granite :
                    layer == 6 ? seam : light;
                cells[x + Width * (h + Height * z)] = rock;
                heights[x + Width * z] = h + 1;
            }
        }
        return cells;
    }

    public void Dispose()
    {
        look.Dispose();
        stone.Dispose();
    }
}
