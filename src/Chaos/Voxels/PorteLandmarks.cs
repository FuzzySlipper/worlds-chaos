using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private static void SteamBaths(CubeCanvas c, int centre, int back, int eave, bool winter)
    {
        var g = c.Shift(centre, 0);
        int w = 59 + c.Plan.DeskX;
        // A steep double gable, the linen loft over the stove slightly
        // higher than the drying room. Let the fret cast its own shadow.
        foreach (int sign in (int[])[-1, 1])
        {
            int middle = sign * (w / 2), half = w / 2 + 4;
            int end = sign < 0 ? -54 : -50;
            for (int u = -half; u <= half; u++)
            {
                int x = u + middle, rise = (half - Math.Abs(u)) * (sign < 0 ? 5 : 4) / 4;
                int y = eave + rise;
                g.Box(x, eave - 1, -42, x + 1, y + 1, -38, SlateBlue);
                g.Box(x, eave - 1, back - 3, x + 1, y + 1, back + 1, SlateBlue);
                g.Box(x, y - 3, end, x + 1, y + 1, back + 6, BottleTin);
                if (u % 8 == 0) g.Box(x, y, end, x + 1, y + 2, back + 6, CopperSeam);
                if (winter) g.Box(x, y + 1, end, x + 1, y + 4, back + 6, Snowcap);
                g.Box(x, y - 4, end - 1, x + 1, y, end + 2, Lace);
                if (u % 4 == 0) g.Box(x, y - 7, end, x + 1, y - 3, end + 2, Salt);
                if (Math.Abs(u) < 3) g.Box(x, y, end, x + 1, y + 7, end + 2, Pile);
            }
            Casement(new(g, -42, false, -1), middle, 65, 84, 7, sign > 0, true);
            g.Box(middle - 23, 60, -46, middle + 24, 63, -41, Lace);
            for (int u = -18; u <= 18; u += 6) g.Box(middle + u, 56, -45, middle + u + 2, 61, -41, Pile);
            Pot(g, middle, back - 12, 70, 117 + sign * 6, winter);
        }
        c.Box(-18, 35, -58, 15, 39, -42, Pile);
        TinHip(c, -2, -49, 19, 11, 39, 8, winter);
        foreach (int sign in (int[])[-1, 1])
        {
            int x = -2 + sign * 16;
            c.Box(x - 1, 2, -57, x + 2, 37, -54, Jetty);
            c.Box(x - 2, 3, -58, x + 3, 8, -53, Salt);
            c.Box(x - 2, 32, -58, x + 3, 35, -53, Lace);
        }
        // Split logs under the right-hand rack, slatted screens to the left.
        for (int row = 0; row < 3; row++)
            for (int j = 0; j < 5 - row; j++)
            {
                int x = 26 + c.Plan.East + row * 2 + j * 5, y = 5 + row * 4;
                c.Box(x - 2, -16, -56, x + 3, 5, -39, WharfStone);
                c.Box(x - 2, y, -55, x + 3, y + 4, -42, Pile);
                c.Box(x - 1, y + 1, -56, x + 2, y + 4, -54, Jetty);
            }
        for (int x = -46; x <= -22; x += 3) c.Box(x, 12, -48, x + 1, 31, -45, Pile);
        c.Box(-48, 30, -49, -19, 32, -42, Jetty);
        c.Box(-48, 10, -49, -19, 13, -42, Jetty);
    }

    private static void PacketStation(CubeCanvas c, int centre, int eave, bool winter)
    {
        var p = c.Plan;
        int right = 55 + p.East;
        // A real covered walk, with separate boarding and ticket bays.
        c.Box(-57, -34, -69, right + 1, 2, -42, WharfStone);
        c.Box(-57, 2, -69, right + 1, 3, -42, Jetty);
        foreach (int x in (int[])[-54, -34, -15, 12, 32 + p.East, right - 2])
        {
            c.Box(x - 2, 3, -66, x + 3, 42, -61, Pile);
            c.Box(x - 3, 3, -67, x + 4, 10, -60, BottleTin);
            c.Box(x - 2, 11, -67, x + 3, 13, -61, Locket);
            c.Box(x - 3, 33, -67, x + 4, 36, -60, Carmine);
            for (int i = 0; i < 7; i++)
            {
                c.Box(x - 2 - i, 34 + i, -65, x + 3 + i, 35 + i, -62, Pile);
                c.Box(x - 1, 31 + i, -62, x + 2, 34 + i, -61 + i, Jetty);
            }
        }
        c.Box(-59, 40, -68, right + 3, 44, -60, Lace);
        TinHip(c, centre, -54, 61 + p.DeskX, 17, 44, 9, winter);
        c.Box(-57, 45, -71, right + 2, 47, -67, BottleTin);
        foreach (int x in (int[])[-44, 43 + p.East])
        {
            c.Box(x - 9, 4, -58, x + 10, 16, -42, OxbloodBoard);
            c.Box(x - 10, 15, -60, x + 11, 17, -42, Jetty);
            c.Box(x - 6, 17, -54, x + 7, 33, -53, BottleTin);
            for (int y = 19; y < 32; y += 3) c.Box(x - 4, y, -55, x + 4, y + 1, -54, Lace);
        }
        // Raised hall roof and a short signal staff. Each berth has its
        // own season board. The hanging sign is part of the moving pose.
        var high = c.Shift(centre, p.DeskZ);
        high.HollowBox(-32, eave, -23, 33, eave + 27, 24, 4, Pile);
        for (int x = -27; x <= 27; x += 9)
            high.Box(x - 3, 66, -24, x + 4, 78, -20, x % 18 == 0 ? LanternPane : SeaGlass);
        high.Box(-34, 76, -25, 35, 78, 26, Lace);
        TinHip(high, 0, 0, 40, 31, 80, 18, winter);
        high.Box(-1, 94, -1, 2, 125, 2, Pile);
        high.Box(-2, 123, -2, 3, 126, 3, Locket);
        c.Box(-11, 40, -74, 9, 42, -65, Bilge);
    }

    private static void CustomsTower(CubeCanvas c, int x, int eave, bool winter)
    {
        // Dye-dark pennants against dressed plaster. A pediment and very
        // plain columns keep the customs office legible below the watch.
        var p = c.Plan;
        for (int j = 0; j < 6; j++)
        {
            int a = -49 + (96 + p.East) * j / 5;
            if (j == 2) a = -16;
            if (j == 3) a = 13;
            c.Box(a - 5, -26, -64, a + 6, 9, -52, WharfStone);
            c.Box(a - 4, 8, -63, a + 5, 13, -53, Salt);
            c.Box(a - 3, 12, -62, a + 4, 45, -54, Lace);
            c.Box(a - 2, 14, -63, a, 44, -62, Salt);
            c.Box(a - 4, 43, -63, a + 5, 47, -53, Butter);
            c.Box(a - 5, 47, -64, a + 6, 51, -52, Lace);
        }
        int w = 58 + p.DeskX;
        c.Box(x - w, 49, -65, x + w + 1, 54, -38, Butter);
        c.Box(x - w - 1, 53, -66, x + w + 2, 56, -38, Lace);
        for (int u = -w; u <= w; u++)
        {
            int h = 56 + (w - Math.Abs(u)) * 21 / w;
            c.Box(x + u, 56, -61, x + u + 1, h + 1, -42, Butter);
            c.Box(x + u, h, -65, x + u + 1, h + 3, -42, Lace);
            c.Box(x + u, h + 3, -67, x + u + 1, h + 5, -40, winter ? Snowcap : BottleTin);
        }
        for (int u = -8; u <= 8; u++)
            for (int v = -8; v <= 8; v++)
            {
                int d = Math.Abs(u) + Math.Abs(v);
                if (d < 8) c.Box(x + u, 64 + v, -64, x + u + 1, 65 + v, -60, d == 6 || Math.Abs(u) < 2 ? Locket : OxbloodBoard);
            }

        var tower = c.Shift(x, p.DeskZ + 3);
        for (int y = eave; y <= 156; y++)
        {
            int width = 25 - (y - eave) / 12;
            uint stone = y % 16 == 0 ? Salt : Butter;
            Octagon(tower, y, width, 3, stone);
            if (y is 85 or 87 or 128 or 131 or 148) Octagon(tower, y, width + 2, 6, Lace);
            if (y is 86 or 129 or 130 or 149) Octagon(tower, y, width + 2, 6, Pile);
            if (y is >= 92 and < 123 or >= 134 and < 146)
                foreach (int s in (int[])[-1, 1])
                {
                    foreach (int u in (int[])[-7, 3])
                    {
                        int edge = s * width;
                        tower.Box(u, y, edge - 1, u + 5, y + 1, edge + 2, y % 8 == 0 ? Pile : SeaGlass);
                        tower.Box(edge - 1, y, u, edge + 2, y + 1, u + 5, Pile);
                    }
                }
        }
        for (int j = 0; j <= 12; j++)
        {
            Octagon(tower, 149 + j, 19 + j, 6, j == 12 ? Lace : j % 4 == 3 ? Carmine : Pile);
        }
        Octagon(tower, 162, 33, 40, BottleTin);
        Octagon(tower, 163, 33, 40, winter ? Snowcap : Jetty);
        for (int y = 164; y <= 191; y++)
        {
            Octagon(tower, y, 24, 4, y is 165 or 188 ? Locket : OxbloodBoard);
            if (y is 174 or 175) Octagon(tower, y, 32, 3, Pile);
            foreach (int s in (int[])[-1, 1])
            {
                for (int i = -12; i <= 12; i += 6)
                {
                    int k = s * 24;
                    if (y is >= 168 and <= 186)
                    {
                        uint glass = y == 182 ? Pile : LanternPane;
                        tower.Box(i - 2, y, k - 1, i + 2, y + 1, k + 2, glass);
                        tower.Box(k - 1, y, i - 2, k + 2, y + 1, i + 2, glass);
                        tower.Box(i + 2, y, k - 2, i + 4, y + 1, k + 3, Pile);
                        tower.Box(k - 2, y, i + 2, k + 3, y + 1, i + 4, Pile);
                    }
                    if (y < 175)
                    {
                        tower.Set(i, y, 31 * s, Bilge);
                        tower.Set(31 * s, y, i, Bilge);
                    }
                }
            }
        }
        foreach (int s in (int[])[-1, 1])
        {
            int a = s * 32;
            tower.Box(a - 1, 157, -14, a + 2, 213, -11, Pile);
            tower.Box(a - 2, 210, -15, a + 3, 214, -10, Locket);
            tower.Box(a - 1, 160, -17, a + 2, 164, -4, Bilge);
        }
        Octagon(tower, 191, 34, 36, Lace);
        Octagon(tower, 192, 35, 36, Pile);
        for (int j = 0; j < 28; j++)
            Octagon(tower, 193 + j, 35 - j, 5, winter ? Snowcap : j % 7 == 0 ? CopperSeam : BottleTin);
        Octagon(tower, 221, 9, 10, Locket);
        for (int j = 0; j < 11; j++) Octagon(tower, 222 + j, 6, 7, j == 5 ? LanternPane : OxbloodBoard);
        for (int j = 0; j <= 8; j++) Octagon(tower, 233 + j, 10 - j, 12, winter ? Snowcap : BottleTin);
        tower.Box(-1, 240, -1, 2, 250, 2, Bilge);
        tower.Box(-2, 245, -2, 3, 249, 3, Locket);
    }

    private static void Octagon(CubeCanvas c, int y, int radius, int width, uint slot)
    {
        for (int z = -radius; z <= radius; z++)
        {
            int n = Math.Min(radius, radius * 7 / 5 - Math.Abs(z));
            if (Math.Abs(z) > radius - width || n <= width) c.Box(-n, y, z, n + 1, y + 1, z + 1, slot);
            else
            {
                c.Box(-n, y, z, -n + width, y + 1, z + 1, slot);
                c.Box(n + 1 - width, y, z, n + 1, y + 1, z + 1, slot);
            }
        }
    }
}
