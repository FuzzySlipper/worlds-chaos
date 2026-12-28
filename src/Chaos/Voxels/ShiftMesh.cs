using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Small, reusable cube meshes in pivot-relative coordinates. A worker is
// cut at 1/4 pitch, a machine at full or half pitch. No extra terrain cells.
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

    internal static ShiftMesh Head()
    {
        // Eye sockets sit under the ridge of the brow. Keep the jaw narrower
        // and further forward than the vault. A copper plug meets the neck.
        var m = new ShiftMesh(17, 20, 21, 8, 1, 11, .25f);
        m.Oval(0, 10, 1, 7, 7, 8, Bone);
        m.Oval(0, 7, -3, 6, 5, 6, Bone);
        m.Fill(-4, 0, -8, 9, 4, 6, BoneShade);
        m.Fill(-4, 0, -9, 9, 2, 4, Bone);
        m.Fill(-4, 2, -9, 9, 1, 2, Pitch);
        m.Fill(-3, 1, -10, 7, 1, 2, BoneShade);
        m.Fill(-4, 3, -9, 9, 2, 3, Bone);
        for (int i = -3; i <= 3; i += 2) m.Dot(i, 3, -9, BoneShade);
        foreach (int s in (int[])[-1, 1])
        {
            m.Oval(3 * s, 8, -7, 2, 2, 3, Pitch);
            m.Fill(3 * s - 1, 7, -10, 3, 3, 3, Pitch);
            m.Fill(3 * s - 1, 7, -11, 2, 2, 2, Phosphor);
            m.Fill(s * 3 - 2, 11, -8, 5, 1, 2, Bone);
            m.Fill(s * 5 - 1, 5, -8, 3, 2, 4, Bone);
            m.Fill(5 * s, 1, -5, 1, 5, 4, Bone);
            m.Fill(7 * s - 1, 7, 0, 3, 4, 3, Copper);
            m.Dot(8 * s, 8, 0, Charge);
        }
        m.Fill(-1, 5, -10, 3, 1, 2, Pitch);
        m.Fill(0, 6, -10, 1, 2, 3, Pitch);
        m.Fill(-3, -1, -2, 7, 3, 6, Copper);
        return m;
    }

    internal static ShiftMesh Chest()
    {
        var m = new ShiftMesh(29, 44, 19, 14, 4, 10, .25f);
        // Vertebrae through the lumbar gap. The shoulder and hip sockets
        // stay at their joint centres even as the worker leans over a key.
        m.Fill(-1, -2, 2, 3, 41, 4, BoneShade);
        for (int y = 1; y <= 37; y += 3) m.Fill(-2, y, 2, 5, 2, 5, Bone);
        m.Oval(-5, 0, 0, 5, 4, 5, Bone);
        m.Oval(5, 0, 0, 5, 4, 5, Bone);
        m.Fill(-3, -3, -3, 7, 5, 6, BoneShade);
        m.Fill(-9, 1, -6, 19, 5, 12, Enamel);
        m.Fill(-9, 4, -7, 19, 1, 2, TimberDark);
        m.Fill(-3, 2, -7, 7, 4, 2, Copper);
        m.Fill(-1, 3, -8, 3, 2, 2, Charge);
        for (int j = 0; j < 6; j++)
        {
            int y = 13 + 3 * j, r = j switch { 0 => 8, 1 => 9, 5 => 8, _ => 10 };
            for (int x = -r; x <= r; x++)
            {
                int z = (int)MathF.Round(6 * MathF.Sqrt(1 - (float)(x * x) / (r * r)));
                int dy = Math.Abs(x) / 5;
                m.Fill(x, y - dy, -z, 1, 2, 2, Bone);
                m.Fill(x, y - dy, z, 1, 2, 2, BoneShade);
            }
        }
        m.Fill(-1, 15, -7, 3, 18, 3, Bone);
        for (int i = 0; i <= 11; i++) foreach (int s in (int[])[-1, 1])
            m.Fill(i * s, 30 + i / 4, -5 + i / 3, 1, 2, 3, Bone);
        foreach (int s in (int[])[-1, 1])
        {
            m.Oval(11 * s, 32, 0, 3, 3, 4, Bone);
            m.Fill(8 * s - 1, 29, -5, 3, 5, 10, Patina);
            for (int y = 0; y < 9; y++) m.Fill(s * (8 - y / 2) - 1, 32 - y, -8, 3, 2, 3, TimberDark);
            m.Fill(s * 8 - 1, 31, -9, 3, 2, 3, Copper);
        }
        // Brass harness and a little light through the breastbone.
        m.Fill(-5, 34, -5, 11, 3, 11, CastIron);
        m.Fill(-5, 35, -6, 11, 1, 11, Copper);
        m.Fill(-2, 34, -2, 5, 5, 5, Bone);
        m.Fill(-3, 21, -8, 7, 7, 3, Copper);
        m.Fill(-2, 22, -9, 5, 5, 2, Pitch);
        m.Fill(-1, 23, -10, 3, 3, 2, Core);
        return m;
    }

    // Long axis is local Y, with the origin at the proximal joint.
    internal static ShiftMesh Limb(bool paired)
    {
        var m = new ShiftMesh(7, 24, 7, 3, 0, 3, .25f);
        if (paired)
        {
            m.Fill(-2, 2, -1, 2, 20, 2, Bone);
            m.Fill(1, 2, 0, 2, 20, 2, BoneShade);
        }
        else m.Fill(-1, 2, -1, 3, 20, 3, Bone);
        m.Fill(-2, 0, -2, 5, 4, 5, Bone);
        m.Fill(-2, 20, -2, 5, 4, 5, Bone);
        if (paired) m.Fill(-3, 17, -2, 7, 2, 5, Copper);
        return m;
    }

    internal static ShiftMesh Fist()
    {
        var m = new ShiftMesh(7, 7, 9, 3, 3, 4, .25f);
        m.Fill(-2, -2, -2, 5, 5, 6, BoneShade);
        for (int x = -2; x <= 2; x += 2) m.Fill(x, -2, -4, 1, 5, 4, Bone);
        m.Fill(-2, 2, -3, 5, 1, 4, Bone);
        m.Fill(-3, -2, -2, 2, 4, 3, Bone);
        return m;
    }

    internal static ShiftMesh Boot()
    {
        var m = new ShiftMesh(8, 9, 17, 4, 5, 12, .25f);
        m.Fill(-4, -5, -11, 8, 2, 16, Pitch);
        m.Fill(-3, -3, -11, 6, 3, 15, TimberDark);
        m.Fill(-3, -1, -4, 6, 5, 8, CastIron);
        m.Fill(-3, 2, -4, 6, 1, 8, Copper);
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
