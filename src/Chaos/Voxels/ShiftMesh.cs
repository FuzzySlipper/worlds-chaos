using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Reusable machinery in pivot-relative coordinates. No extra terrain cells.
internal sealed class ShiftMesh(int width, int height, int depth, int ox, int oy, int oz, float pitch)
{
    internal int Width => width;
    internal int Height => height;
    internal int Depth => depth;
    internal Vector3 Foot => new(ox, oy, oz);
    internal float PitchCells => pitch;
    internal uint[] Cells { get; } = new uint[width * height * depth];

    internal void Fill(int x, int y, int z, int w, int h, int d, uint colour)
    {
        for (int k = z; k < z + d; k++)
            for (int j = y; j < y + h; j++)
                Array.Fill(Cells, colour, x + ox + width * (j + oy + height * (k + oz)), w);
    }

    internal void Dot(int x, int y, int z, uint colour) =>
        Cells[x + ox + width * (y + oy + height * (z + oz))] = colour;

    internal void Oval(int x, int y, int z, int rx, int ry, int rz, uint colour)
    {
        for (int k = -rz; k <= rz; k++)
            for (int j = -ry; j <= ry; j++)
                for (int i = -rx; i <= rx; i++)
                    if ((float)(i * i) / (rx * rx) + (float)(j * j) / (ry * ry) + (float)(k * k) / (rz * rz) <= 1.03f)
                        Dot(x + i, y + j, z + k, colour);
    }

    // Two concentric rims and six deep T-section spokes. The little brass
    // keys on the hub make a full turn legible even through the window bars.
    internal static ShiftMesh Flywheel()
    {
        var m = new ShiftMesh(65, 65, 12, 32, 32, 6, .5f);
        for (int x = -32; x <= 32; x++)
        for (int y = -32; y <= 32; y++)
        {
            float radius = MathF.Sqrt(x * x + y * y);
            if (radius > 32) continue;
            if (radius >= 26)
            {
                m.Fill(x, y, -5, 1, 1, 10, radius > 30 ? Copper : Patina);
                if (radius < 28) m.Dot(x, y, -5, CastIron);
            }
            else
            {
                float web = Math.Min(Math.Abs(y), Math.Abs(.8660254f * Math.Abs(x) - .5f * Math.Abs(y)));
                if (web <= 2) m.Fill(x, y, -2, 1, 1, 5, web <= 1 ? Patina : CastIron);
            }
            if (radius < 8) m.Fill(x, y, -5, 1, 1, 10, radius > 5 ? Copper : CastIron);
        }
        m.Fill(-2, -2, -6, 4, 4, 12, Copper);
        m.Fill(-1, 5, -6, 2, 2, 1, Enamel);
        return m;
    }

    internal static ShiftMesh Wheel(uint rim = Copper, uint lip = Patina, uint pin = Phosphor)
    {
        var m = new ShiftMesh(53, 53, 8, 26, 26, 4, .5f);
        for (int x = -26; x <= 26; x++)
            for (int y = -26; y <= 26; y++)
            {
                float d = MathF.Sqrt(x * x + y * y);
                if (d > 26) continue;
                if (d >= 22)
                {
                    m.Fill(x, y, -3, 1, 1, 6, d > 25 ? CastIron : rim);
                    if (d < 23) m.Dot(x, y, -4, lip);
                }
                else if (Math.Min(Math.Abs(x), Math.Abs(y)) <= 1 || Math.Abs(Math.Abs(x) - Math.Abs(y)) <= 1)
                    m.Fill(x, y, -1, 1, 1, 3, Enamel);
                if (d <= 6) m.Fill(x, y, -4, 1, 1, 8, d < 3 ? pin : rim);
            }
        return m;
    }

    internal static ShiftMesh Beam()
    {
        var m = new ShiftMesh(105, 11, 5, 52, 5, 2, 1);
        for (int x = -52; x <= 52; x++)
        {
            int h = 5 - Math.Abs(x) / 17;
            m.Fill(x, -h, -2, 1, h * 2 + 1, 5, CastIron);
            m.Fill(x, 1 - h, -2, 1, h * 2 - 1, 1, Patina);
            m.Dot(x, h, -2, Copper);
            if (x % 7 == 0) m.Dot(x, 0, -2, Copper);
        }
        return m;
    }

    internal static ShiftMesh Cage()
    {
        var m = new ShiftMesh(29, 37, 19, 14, 0, 9, 1);
        m.Fill(-14, 0, -9, 29, 3, 19, CastIron);
        m.Fill(-14, 2, -9, 29, 1, 19, Timber);
        m.Fill(-14, 34, -9, 29, 3, 19, Patina);
        m.Fill(-14, 34, -9, 29, 1, 1, Copper);
        foreach (int x in (int[])[-14, 13])
        {
            m.Fill(x, 3, -9, 2, 31, 2, Copper);
            m.Fill(x, 3, 8, 2, 31, 2, CastIron);
            m.Fill(x, 15, -9, 2, 2, 18, CastIron);
        }
        for (int x = -12; x <= 12; x += 6) m.Fill(x, 3, 8, 1, 31, 1, CastIron);
        m.Fill(-1, 3, -7, 13, 13, 14, Planks);
        m.Fill(1, 3, -8, 1, 14, 15, CastIron);
        m.Fill(9, 3, -8, 1, 14, 15, CastIron);
        m.Fill(-2, 4, -8, 15, 2, 1, TimberDark);
        return m;
    }
}
