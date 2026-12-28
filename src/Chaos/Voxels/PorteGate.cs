using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// The south arch is a working gatehouse. The same brass seal is visible
// on the customs tower at the opposite end of the street.
internal static class PorteGate
{
    internal const int HalfWidth = 96, Opening = 40;

    // Centre of the road at the south edge of the paving. +Z faces the valley.
    internal static ShiftMesh Arch()
    {
        var m = new ShiftMesh(2 * HalfWidth, 184, 64, HalfWidth, 16, 0, 1);
        int Vault(int x)
        {
            float t = MathF.Abs(x + .5f) / Opening;
            return t >= 1 ? 0 : 48 + (int)MathF.Round(22 * MathF.Sqrt(1 - t * t));
        }

        // A warm stone arch ring on both faces of the barrel vault.
        for (int x = -HalfWidth; x < HalfWidth; x++)
        {
            int y = Vault(x);
            int u = x < 0 ? -x - 1 : x;
            if (u >= Opening) m.Fill(x, -16, 5, 1, 83, 43, WharfStone);
            m.Fill(x, y, 5, 1, 89 - y, 43, u < Opening ? StoneDark : Cinder);
            int rim = 48 + (int)MathF.Round(MathF.Sqrt(Math.Max(0, 48 * 48 - u * u)) * .62f);
            if (u >= 48) continue;
            m.Fill(x, y, 4, 1, rim - y, 45, Salt);
            m.Fill(x, rim - 2, 3, 1, 4, 47, WharfStone);
            if (u is >= 39 and < 45) m.Fill(x, 47, 2, 1, 3, 49, Lace);
            if (u < 5) m.Fill(x, 69, 2, 1, 12, 49, Lace);
        }
        m.Fill(-94, 84, 2, 188, 4, 49, Salt);
        m.Fill(-94, 88, 1, 188, 2, 52, Pile);

        // Screened watch room over the roadway. Leave light and sky
        // through the bays so the wall reads as a gate from the market.
        m.Fill(-59, 90, 7, 118, 34, 39, OxbloodBoard);
        m.Fill(-60, 95, 5, 120, 3, 43, Lace);
        m.Fill(-60, 117, 5, 120, 3, 43, Lace);
        for (int x = -44; x <= 44; x += 11)
        {
            m.Fill(x - 4, 98, 6, 9, 19, 41, Pile);
            m.Fill(x - 3, 99, 5, 7, 17, 43, x % 33 == 0 ? LanternPane : SeaGlass);
            m.Fill(x, 99, 4, 1, 17, 45, Jetty);
            m.Fill(x - 4, 110, 4, 9, 1, 45, Jetty);
        }
        for (int x = -54; x <= 54; x += 9)
            m.Fill(x, 119, 2, 2, 5, 51, Jetty);
        Hip(m, 0, 62, 27, 122, 16);

        foreach (int sign in (int[])[-1, 1])
        {
            int x = sign * 68;
            m.Fill(x - 21, -16, 4, 42, 31, 52, WharfStone);
            m.Fill(x - 20, 15, 5, 40, 73, 50, Cinder);
            for (int h = 20; h < 81; h += 13)
                m.Fill(x - 20, h, 4, 40, 2, 52, WharfStone);
            foreach (int dx in (int[])[-19, 15])
            {
                m.Fill(x + dx, 9, 3, 4, 81, 54, Salt);
                m.Fill(x + dx - 1, 10, 2, 6, 6, 56, Lace);
                m.Fill(x + dx - 1, 79, 2, 6, 6, 56, Lace);
            }
            m.Fill(x - 10, 30, 3, 20, 36, 54, WharfStone);
            m.Fill(x - 7, 34, 2, 14, 29, 56, Bilge);
            for (int u = -4; u <= 4; u += 4) m.Fill(x + u, 34, 1, 1, 29, 58, Pile);
            m.Fill(x - 11, 29, 1, 22, 3, 58, Salt);
            m.Fill(x - 22, 86, 2, 44, 4, 56, Lace);
            m.Fill(x - 20, 90, 4, 40, 18, 52, Pile);
            for (int u = -14; u <= 14; u += 7)
                m.Fill(x + u - 2, 92, 3, 5, 13, 54, u == 0 ? LanternPane : SeaGlass);
            Hip(m, x, 27, 30, 107, 24);
            m.Fill(x - 1, 130, 28, 3, 29, 3, Pile);
            m.Fill(x - 2, 157, 27, 5, 4, 5, Locket);
            // Torn fly at the end of a narrow salt-faded pennant.
            for (int u = 1; u < 26; u++)
            {
                int height = 12 - Math.Max(0, u - 19);
                m.Fill(x - u, 154 - height - u / 9, 29 + (int)(Math.Sin(u * .29) * 2),
                    1, height, 1, u is 4 or 7 ? Lace : Ensign);
            }
        }
        foreach (int face in (int[])[1, 51])
        {
            for (int i = -10; i <= 10; i++)
            {
                int r = 10 - Math.Abs(i);
                m.Fill(i, 83 - r, face, 1, r * 2 + 1, 2, OxbloodBoard);
                if (r > 2) m.Fill(i, 86 - r, face, 1, r * 2 - 5, 2, Locket);
                if (r > 5) m.Fill(i, 89 - r, face, 1, r * 2 - 11, 2, Carmine);
            }
        }
        return m;
    }

    private static void Hip(ShiftMesh m, int x, int half, int z, int start, int rise)
    {
        int span = Math.Min(half, z - 1);
        for (int u = -half; u < half; u++)
        for (int v = -z + 1; v < z; v++)
        {
            int a = Math.Min(u + half, half - 1 - u), b = z - 1 - Math.Abs(v);
            int h = start + Math.Min(a, b) * rise / span;
            bool seam = (a > b ? u : v) % 8 == 0 || Math.Abs(a - b) < 2;
            m.Fill(x + u, h - 1, z + v, 1, seam ? 5 : 4, 1, seam ? CopperSeam : BottleTin);
            if (a + b > 0 && Math.Min(a, b) == 0) m.Fill(x + u, start - 3, z + v, 1, 2, 1, Pile);
        }
    }

    // Local X follows the parapet. Repeat the shallow bays between
    // projecting piers. The lower courses are buried on uneven land.
    internal static ShiftMesh Curtain(int metres)
    {
        int w = metres * 16;
        var m = new ShiftMesh(w, 108, 24, 0, 48, 0, 1);
        m.Fill(0, -48, 4, w, 59, 16, StoneDark);
        m.Fill(0, 11, 4, w, 35, 16, WharfStone);
        m.Fill(0, 46, 4, w, 7, 16, Cinder);
        m.Fill(0, 8, 3, w, 3, 18, Stone);
        m.Fill(0, 52, 2, w, 3, 20, Salt);
        m.Fill(0, 55, 3, w, 1, 18, SlateFlag);
        for (int i = 0; i < w; i += 48)
        {
            int width = Math.Min(8, w - i);
            m.Fill(i, -48, 1, width, 102, 22, WharfStone);
            m.Fill(i, 12, 0, width, 4, 24, StoneQuoin);
            m.Fill(i, 49, 0, width, 4, 24, Cinder);
            m.Fill(i, 54, 0, width, 4, 24, Lace);
            m.Fill(i, 58, 0, width, 2, 24, BottleTin);
            if (w - i < 36) continue;
            m.Fill(i + 24, 32, 3, 4, 12, 18, StoneDark);
            m.Fill(i + 25, 33, 2, 2, 10, 20, Bilge);
            m.Fill(i + 22, 30, 2, 8, 2, 20, Salt);
        }
        return m;
    }
}
