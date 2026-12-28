using System.Text;
using Chaos.Land;

namespace Chaos.Voxels;

/// <summary>
/// The Engine's relief pictures for bare rock, drawn once from fixed numbers: a dot is cut half a cube deep. They are large,
/// so that their repeat is hard to see, and what runs out at one side comes in at the other.
/// </summary>
internal static class RockPictures
{
    private const int Width = 96, Height = 64;

    internal static string Of(ChaosTerrainMaterial rock)
    {
        bool[] cut = new bool[Width * Height];
        Random random = new(rock switch { ChaosTerrainMaterial.Shale => 11, ChaosTerrainMaterial.Sandstone => 23, ChaosTerrainMaterial.Limestone => 37, _ => 53 });
        switch (rock)
        {
            case ChaosTerrainMaterial.Shale:
                // Thin layers: seams close above each other, each broken in many places.
                for (int y = 1; y < Height; y += random.Next(2, 5)) Seam(cut, random, y, least: 5, most: 26, gap: 9, drift: .06);
                break;
            case ChaosTerrainMaterial.Sandstone:
                for (int y = 3; y < Height; y += random.Next(6, 12)) Seam(cut, random, y, least: 14, most: 44, gap: 12, drift: .10);
                for (int i = 0; i < 26; i++) Pit(cut, random, random.Next(1, 3));
                break;
            case ChaosTerrainMaterial.Limestone:
                for (int i = 0; i < 9; i++) Crack(cut, random, length: random.Next(18, 46), upright: .75);
                for (int i = 0; i < 40; i++) Pit(cut, random, random.Next(1, 4));
                break;
            default:
                for (int i = 0; i < 5; i++) Crack(cut, random, length: random.Next(30, 70), upright: .5);
                for (int i = 0; i < 14; i++) Pit(cut, random, 1);
                break;
        }

        StringBuilder text = new((Width + 1) * Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++) text.Append(cut[y * Width + x] ? '.' : '#');
            if (y < Height - 1) text.Append('\n');
        }
        return text.ToString();
    }

    private static void Cut(bool[] cut, int x, int y) => cut[((y % Height + Height) % Height) * Width + (x % Width + Width) % Width] = true;

    private static void Seam(bool[] cut, Random random, int y, int least, int most, int gap, double drift)
    {
        int x = random.Next(gap);
        while (x < Width - 2)
        {
            int run = random.Next(least, most + 1), at = y;
            for (int i = 0; i < run && x < Width - 1; i++, x++)
            {
                if (random.NextDouble() < drift) at += random.Next(2) * 2 - 1;
                Cut(cut, x, at);
            }
            x += random.Next(2, gap);
        }
    }

    private static void Crack(bool[] cut, Random random, int length, double upright)
    {
        int x = random.Next(Width), y = random.Next(Height), side = random.Next(2) * 2 - 1;
        for (int i = 0; i < length; i++)
        {
            Cut(cut, x, y);
            if (random.NextDouble() < upright) y++;
            else x += random.NextDouble() < .8 ? side : -side;
        }
    }

    private static void Pit(bool[] cut, Random random, int size)
    {
        int x = random.Next(Width), y = random.Next(Height);
        for (int dy = 0; dy < size; dy++)
        for (int dx = 0; dx < size + 1; dx++)
            if (size < 3 || (dx is not 0 && dx != size) || dy == 1) Cut(cut, x + dx, y + dy);
    }
}
