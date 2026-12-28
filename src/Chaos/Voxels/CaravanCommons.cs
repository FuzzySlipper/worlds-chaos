using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // An invented wayside instrument. Two bent spars under tension,
    // a bank of unequal hanging tubes and a narrow sail on the outer bow.
    private static void WindHarp(CubeCanvas c)
    {
        c.Box(-13, -32, -10, 14, 10, 11, Tar);
        for (int a = -1; a < 2; a += 2)
        {
            Spar(c, new(a * 18, -13, -16), new(0, 45, 0), 4, Larch);
            Spar(c, new(a * 16, -10, 14), new(0, 51, 0), 4, SplitAsh);
            Spar(c, new(a * 19, 3, 0), new(0, 37, 0), 2, Cord);
        }
        for (int y = 4; y <= 144; y++)
        {
            float t = (y - 4) / 140f;
            int right = (int)(6 * MathF.Sin(t * 5) + 12 * t);
            int left = right - 4 - (int)(42 * MathF.Pow(MathF.Sin(t * MathF.PI), 1.28f));
            int w = y > 120 ? 2 : 3;
            foreach (int x in (int[])[left, right])
            {
                c.Box(x - w, y, -2, x + w + 1, y + 1, 3, Tar);
                c.Box(x - w + 1, y, -3, x + w, y + 1, -2, y % 23 < 3 ? Buckle : Larch);
            }
            if (y > 104 || y < 33)
            {
                c.Box(left, y, 0, right, y + 1, 2, y % 19 < 3 ? Saffron : Mulberry);
                c.Set(left + 4, y, -1, Buckle);
            }
            if (y >= 52 && y < 131)
            {
                int depth = 2 + (y - 52) / 5;
                c.Box(left - depth, y, 0, left - 1, y + 1, 2, y is 70 or 104 or 105 ? Saffron : IndigoCloth);
                c.Box(left - depth - 1, y, -1, left - depth + 1, y + 1, 2, Woad);
            }
        }
        // The moving tubes hang from this beam.
        c.Box(-31, 100, -3, 10, 105, 4, SplitAsh);
        c.Box(-30, 101, -4, 10, 103, -3, Buckle);
        for (int k = 0; k < 3; k++)
            c.Box(-7, 10 + k * 6, -5, 9, 13 + k * 6, 6, k % 2 == 0 ? Cord : Russet);
        c.Box(7, 140, -3, 15, 146, 4, Buckle);
        Spar(c, new(11, 145, 0), new(18, 156, 0), 3, Larch);
        for (int j = 0; j < 3; j++)
        {
            int y = 132 - j * 7;
            Spar(c, new(-13, y, 1), new(-32 - j * 4, y - 13, 1), 3, j == 1 ? Russet : Saffron);
        }
    }

    private static void CookFire(CubeCanvas c)
    {
        for (int x = -24; x <= 24; x++)
            for (int z = -24; z <= 24; z++)
            {
                float radius = MathF.Sqrt(x * x + z * z);
                if (radius > 23) continue;
                c.Box(x, -15, z, x + 1, 1, z + 1, radius > 12 ? Dune : Stove);
                if (radius is > 9 and < 14)
                    c.Box(x, 0, z, x + 1, 4 + Math.Abs(3 * x + z) % 2, z + 1, StoneDark);
                if (radius < 7) c.Box(x, 1, z, x + 1, 3, z + 1, (x + z) % 3 == 0 ? ChaosRoomSlot.Ember : ChaosRoomSlot.Coal);
                if (radius <= 9)
                {
                    int bottom = 8 + (int)(radius * .7f);
                    c.Box(x, bottom, z, x + 1, 17, z + 1, Stove);
                    c.Set(x, 17, z, radius > 7 ? Buckle : ChaosRoomSlot.Coal);
                }
            }
        for (int i = 0; i < 3; i++)
        {
            float a = (i + .25f) * MathF.Tau / 3;
            Spar(c, new(MathF.Sin(a) * 22, -8, MathF.Cos(a) * 22), new(0, 44, 0), 3, Tar);
        }
        c.Box(-3, 36, -3, 4, 40, 4, Cord);
        c.Box(-1, 22, -1, 1, 38, 1, Stove);
        for (int s = -1; s <= 1; s += 2)
        {
            Spar(c, new(0, 24, 0), new(8 * s, 16, 0), 1, Stove);
            int x = 27 * s;
            c.Box(x - 6, -18, -14, x + 7, 8, 15, Larch);
            c.Box(x - 7, 7, -15, x + 8, 10, 16, s < 0 ? Mulberry : IndigoCloth);
            for (int j = -1; j <= 1; j += 2) c.Box(x - 7, 9, 11 * j, x + 8, 11, 11 * j + 2, Felt);
        }
    }

    private static void Repairs(CubeCanvas c)
    {
        c.Box(-43, -30, -6, 44, 12, 14, Tar);
        for (int i = 0; i < 4; i++)
            c.Box(-44, 11, i * 6 - 8, 45, 14, i * 6 - 3, Larch);
        SpokedWheel(c, -18, 22, -12, 19);
        for (int j = 0; j < 5; j++)
        {
            Spar(c, new(8 + j * 6, -2, -17), new(33 + j * 4, 36 + j * 2, 9), 3, j % 2 == 0 ? SplitAsh : Larch);
            c.Box(7 + j * 6, 1, -19, 11 + j * 6, 5, -16, Tar);
        }
        c.Box(31, -25, -19, 35, 56, -15, Tar);
        c.Box(24, 36, -24, 42, 40, -11, SplitAsh);
        c.Box(27, 26, -24, 33, 35, -18, LanternGlow);
        c.Box(26, 24, -25, 34, 27, -17, Buckle);
        c.Box(28, 34, -23, 32, 37, -19, Tar);
    }

    private static void DyeRack(CubeCanvas c)
    {
        for (int i = -1; i <= 1; i++)
        {
            int a = i * 36;
            c.Box(a - 1, -27, -1, a + 2, 46, 2, Larch);
            c.Box(a - 2, 38, -2, a + 3, 41, 3, Cord);
            if (i != 0) Spar(c, new(a, 38, 0), new(a, -14, 18), 2, Tar);
        }
        c.Box(-40, 35, -2, 41, 38, 3, Tar);
        for (int j = -2; j <= 2; j++) HangingRug(c, j * 14, 36, -4, 13, 26 - (j + 1) * (j + 1), j switch
        {
            -2 => Mulberry,
            -1 => Woad,
            0 => Russet,
            1 => IndigoCloth,
            _ => Lake
        });
    }
}
