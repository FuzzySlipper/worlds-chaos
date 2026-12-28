using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Long tent cloth has two high points and a dipped ridge. A rolled
    // border caps each gable, with bags of ballast at the ends of the stays.
    private static void SaddleRoof(CubeCanvas c, int rx, int rz, int y)
    {
        for (int x = -rx; x <= rx; x++)
        {
            float a = Math.Abs(x);
            float rise = a <= 41 ? 14 * MathF.Pow(a / 41, 2) : 14 - (a - 41) * .86f;
            int peak = y + 27 + (int)rise;
            for (int z = -rz; z <= rz; z++)
            {
                float t = Math.Abs(z) / (float)rz;
                float dip = 5 * MathF.Sin(t * MathF.PI);
                int top = (int)(peak + (y - peak) * t - dip + rise * t * .23f + .8f * MathF.Sin(x * .46f));
                int edge = Math.Min(rx - Math.Abs(x), rz - Math.Abs(z));
                uint cloth = edge switch { 0 or 1 => Tar, 2 => Saffron, 3 or 4 => Mulberry, 5 => Fleece, _ => Woad };
                if (edge > 5 && Math.Abs(x) % 21 < 3) cloth = IndigoCloth;
                if (edge > 5 && Math.Abs(z) < 4) cloth = Lake;
                c.Box(x, top - 4, z, x + 1, top + 1, z + 1, cloth);
                c.Set(x, top - 4, z, Felt);
                if (Math.Abs(x) % 21 == 1 || z == 0) c.Box(x, top - 7, z, x + 1, top - 4, z + 1, Larch);
                if (edge < 2)
                {
                    int h = top - 7 - Math.Abs((x + z + 240) % 12 - 6) / 2;
                    c.Box(x, h, z, x + 1, top - 1, z + 1, Mulberry);
                    c.Set(x, h, z, Saffron);
                }
            }
        }
        foreach (int side in (int[])[-1, 1])
        {
            int x = side * 41;
            Spar(c, new(x + side * c.Plan.DeskX, 3, 0), new(x, y + 44, 0), 4, Larch);
            c.Box(x - 2, y + 43, -2, x + 3, y + 48, 3, Buckle);
            foreach (int end in (int[])[-1, 1])
            {
                int u = side * (rx - 3), z = end * (rz - 2);
                c.Box(u - 2, -29, z - 2, u + 3, y + 3, z + 3, Tar);
                c.Box(u - 2, y - 8, z - 2, u + 3, y - 2, z + 3, Russet);
                c.Box(u - 1, y + 3, z - 1, u + 2, y + 9, z + 2, Buckle);
                Spar(c, new(x, y + 45, 0), new(u, y + 1, z), 1, Cord);
            }
        }
    }

    private static void SilkStalls(CubeCanvas c)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            int x = s < 0 ? -38 : 35 + c.Plan.East;
            PlankStand(c, x, -64, 19, 5);
            c.Box(x - 19, 5, -65, x + 20, 7, -38, SplitAsh);
            for (int j = -1; j <= 1; j++)
            {
                int a = x + j * 12;
                uint cloth = (j, s) switch { (-1, -1) => Saffron, (0, 1) => Lake, (0, _) => Russet, (1, _) => IndigoCloth, _ => Mulberry };
                HangingRug(c, a, 37, -54, 10, 23 - 4 * j * s, cloth);
                for (int i = 0; i < 3 - j * s; i++)
                {
                    uint tone = i switch { 0 => Lake, 1 => Mulberry, 2 => Fleece, _ => Woad };
                    c.Box(a - 5, 7 + i * 2, -65, a + 6, 9 + i * 2, -56, tone);
                    c.Set(a + 3, 8 + i * 2, -65, Saffron);
                }
            }
            foreach (int end in (int[])[-1, 1])
            {
                int a = x + end * 19;
                c.Box(a - 1, 3, -62, a + 2, 37, -59, Tar);
                c.Box(a - 1, 8, -62, a + 2, 11, -59, Saffron);
                Spar(c, new(a, 33, -60), new(a, 42, -44), 2, Larch);
            }
            c.Box(x - 21, 37, -56, x + 22, 39, -52, SplitAsh);
            for (int a = -21; a <= 21; a++)
                for (int j = 0; j < 23; j++)
                {
                    int y = 43 - j / 3 - Math.Abs(a) / 9;
                    c.Box(x + a, y - (j == 22 ? 4 : 1), -44 - j, x + a + 1, y + 1, -43 - j, j >= 20 ? Mulberry : Math.Abs(a) % 10 < 2 ? Saffron : Russet);
                }
        }
    }

    private static void HangingRug(CubeCanvas c, int x, int y, int z, int width, int drop, uint cloth)
    {
        for (int a = 0; a < width; a++)
        {
            int u = a - width / 2, depth = z + (int)MathF.Round(.7f * MathF.Sin(a * 1.6f));
            for (int j = 0; j < drop; j++)
            {
                int d = Math.Abs(u) + Math.Abs((j + 2) % 12 - 6);
                uint thread = a == 0 || a == width - 1 ? Tar : j == drop - 2 || j == 1 ? Saffron :
                    d == 4 ? Fleece : d == 2 ? Saffron : cloth;
                c.Box(x + u, y - j, depth, x + u + 1, y - j + 1, z + 3, thread);
            }
            if (a % 2 == 0) c.Box(x + u, y - drop - 2, depth, x + u + 1, y - drop + 1, depth + 1, Felt);
        }
    }

    private static void CouncilPorch(CubeCanvas c)
    {
        c.Box(-39, 39, -48, 36, 44, -29, Tar);
        for (int x = -42; x <= 38; x++)
        {
            int h = Math.Abs(x + 2);
            int baseY = 44 + h * h / 180;
            for (int z = -67; z <= -40; z++)
            {
                int y = baseY + (67 + z) / 4;
                c.Box(x, y - 3, z, x + 1, y, z + 1, IndigoCloth);
                c.Set(x, y, z, h % 17 == 0 ? Buckle : Woad);
                if (z == -67)
                {
                    int trim = y - 6 - Math.Abs(h % 10 - 5) / 2;
                    c.Box(x, trim, z, x + 1, y - 1, z + 2, Mulberry);
                    c.Set(x, trim, z, Buckle);
                }
            }
        }
        foreach (int s in (int[])[-1, 1])
        {
            int a = -2 + s * 29;
            c.Box(a - 3, -25, -65, a + 4, 50, -58, Tar);
            c.Box(a - 2, 6, -66, a + 3, 43, -64, Russet);
            foreach (int y in (int[])[5, 9, 32, 36, 40])
                c.Box(a - 3, y, -66, a + 4, y + 2, -57, y == 36 ? Lake : Buckle);
            Spar(c, new(a, 34, -61), new(a + s * 10, 50, -61), 3, Larch);
            Spar(c, new(a, 43, -62), new(a, 51, -38), 3, Larch);
            // A high, padded landing beside a smaller one at seat height.
            c.Box(a - 7, 21, -58, a + 8, 23, -37, Tar);
            c.Box(a - 7, 23, -58, a + 8, 26, -37, IndigoCloth);
            c.Box(a - 7, 8, -59, a + 8, 11, -40, Larch);
            c.Box(a - 7, 11, -59, a + 8, 13, -40, s < 0 ? Mulberry : Russet);
            c.Box(a - 1, 28, -70, a + 2, 39, -66, Tar);
            c.Box(a - 3, 24, -73, a + 4, 32, -67, LanternGlow);
            foreach (int y in (int[])[23, 31]) c.Box(a - 3, y, -73, a + 4, y + 2, -66, Buckle);
            c.Box(a - 1, 17, -71, a + 2, 23, -69, Mulberry);
        }
    }

    private static void MillHead(CubeCanvas c)
    {
        for (int z = -26; z <= 26; z++)
            for (int x = -26; x <= 26; x++)
            {
                float r = MathF.Sqrt(x * x + z * z);
                if (r < 12 || r > 26) continue;
                int t = (int)((MathF.Atan2(z, x) + MathF.PI) * 22);
                for (int y = 64; y < 121; y++)
                {
                    int radius = 24 - (y - 64) / 8;
                    if (r > radius || r < radius - 5) continue;
                    c.Set(x, y, z, y is 70 or 71 or 89 or 90 or 116 or 117 ? Tar :
                        t % 12 < 2 ? Larch : y < 90 ? SplitAsh : y is >= 97 and <= 110 ? IndigoCloth : Russet);
                }
            }
        FeltRoof(c, 26, 26, 119, 137, 3, IndigoCloth, Saffron);
        for (int side = -1; side <= 1; side += 2)
        {
            int x = side * 6;
            Spar(c, new(x, 67, -26), new(x, 103, -43), 4, Tar);
            c.Box(x - 2, 100, -45, x + 3, 109, -18, Larch);
        }
        c.Box(-8, 100, -46, 9, 110, -41, Larch);
        c.Box(-5, 101, -54, 6, 109, -18, Stove);
    }

    private static void MillYard(CubeCanvas c)
    {
        for (int s = -1; s <= 1; s += 2)
        {
            int x = s < 0 ? -38 : 35 + c.Plan.East;
            PlankStand(c, x, -56, 18, 7);
            c.Box(x - 20, 7, -57, x + 21, 9, -30, SplitAsh);
            if (s == 1)
            {
                // Two plank bins of unground grain on the receiving side.
                for (int t = 0; t < 2; t++)
                {
                    int a = x + t * 16 - 15;
                    c.HollowBox(a, 9, -54, a + 15, 21, -39, 2, Larch);
                    c.Box(a + 2, 9, -52, a + 13, 19, -41, Dune);
                    c.HollowBox(a - 1, 19, -55, a + 16, 21, -38, 2, SplitAsh);
                    for (int u = a + 3; u < a + 12; u++)
                        for (int v = -51; v < -42; v++)
                            c.Box(u, 19, v, u + 1, 20 + ((u + v) & 1), v + 1, t == 1 ? Saffron : FeltShade);
                }
            }
            else for (int i = 0; i < 3; i++)
            {
                int a = x - 12 + 12 * i, height = 18 + (i + s + 2) % 3 * 4;
                for (int j = 0; j < height; j++)
                {
                    int w = j == height - 3 ? 2 : j >= height - 5 ? 3 : j >= height - 7 ? 4 : 5;
                    for (int u = -w; u <= w; u++)
                    {
                        int b = (int)MathF.Round(MathF.Sqrt(w * w - u * u));
                        c.Box(a + u, 9 + j, -48 - b, a + u + 1, 10 + j, -47 + b, j == height - 3 ? Tar : j is 5 or 6 ? Mulberry : i == 0 ? Cord : i == 1 ? FeltShade : Felt);
                    }
                }
            }
            c.Box(x - 19, 14, -57, x + 20, 16, -54, Tar);
            foreach (int i in (int[])[-18, 18]) c.Box(x + i - 1, 9, -57, x + i + 2, 20, -54, Larch);
        }
    }

    private static void WheelYard(CubeCanvas c)
    {
        foreach (int s in (int[])[-1, 1])
        {
            int x = s < 0 ? -39 : 36 + c.Plan.East;
            PlankStand(c, x, -55, 17, 4);
            c.Box(x - 18, 4, -57, x + 19, 6, -31, SplitAsh);
            if (s == -1)
            {
                // Stacked bent felloes, a clamped hub and spare ash staves.
                for (int i = 0; i < 6; i++)
                {
                    int u = x + 4 + i * 2;
                    Spar(c, new(u, 6, -48), new(u - 8, 29 + i % 3 * 4, -37), 2, i % 2 == 1 ? Larch : SplitAsh);
                }
                c.Box(x - 14, 6, -53, x + 1, 15, -42, Tar);
                c.Box(x - 16, 15, -55, x + 3, 18, -40, Larch);
                c.Box(x - 9, 18, -54, x - 3, 25, -45, SplitAsh);
                for (int i = 0; i < 3; i++) c.Box(x + 2, 6 + i * 3, -56, x + 16, 9 + i * 3, -50, i == 1 ? Tar : Larch);
                c.Box(x + 9, 6, -57, x + 11, 16, -50, Cord);
                continue;
            }
            c.Box(x - 2, 6, -49, x + 3, 27, -44, Larch);
            SpokedWheel(c, x, 22, -51, 16);
            c.Box(x - 15, 5, -57, x - 12, 10, -52, Tar);
            c.Box(x + 12, 5, -57, x + 15, 10, -52, Tar);
        }
        // Short dark stove pipe just behind the crown.
        c.Box(17, 48, 14, 22, 79, 19, Stove);
        c.Box(16, 75, 13, 23, 77, 20, Buckle);
        c.Box(15, 79, 12, 24, 81, 21, Stove);
    }

    private static void PlankStand(CubeCanvas c, int x, int z, int half, int top)
    {
        c.Box(x - half, -29, z + 1, x + half + 1, top, z + 25, Tar);
        for (int y = top - 3; y >= -24; y -= 4)
            c.Box(x - half, y, z, x + half + 1, y + 3, z + 1, (y - top) % 12 == -3 ? Larch : TimberDark);
        foreach (int u in (int[])[x - half + 2, x + half - 2])
            c.Box(u - 1, -26, z - 1, u + 2, top, z + 3, Tar);
    }

    private static void SpokedWheel(CubeCanvas c, int x, int y, int z, int radius)
    {
        for (int i = 0; i < 12; i++)
        {
            float turn = i * MathF.Tau / 12;
            Spar(c, new(x, y, z), new(x + MathF.Cos(turn) * radius, y + MathF.Sin(turn) * radius, z), 2, SplitAsh);
        }
        for (int u = -radius; u <= radius; u++)
            for (int v = -radius; v <= radius; v++)
            {
                float r = MathF.Sqrt(u * u + v * v);
                if (r > radius + .5f || r > 4 && r < radius - 3) continue;
                int w = r <= 4 ? 5 : 2;
                c.Box(x + u, y + v, z - w, x + u + 1, y + v + 1, z + w + 1, r < 2 ? Buckle : r > radius - 1 ? Tar : Larch);
            }
    }
}
