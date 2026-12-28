using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Centres are relative to the terrace. Keep the silhouette and the
    // animated instrument registered when the editor adds a half-metre bay.
    private static void StarTower(CubeCanvas c, int roof)
    {
        // A broad drum with twelve recessed lights carries a slimmer shaft.
        RoundCourse(c, roof, roof + 6, 44, 4, Cobalt);
        RoundCourse(c, roof + 4, roof + 7, 45, 4, Turquoise);
        Drum(c, roof + 6, 113, 40, 12, BakedClay, Cobalt);
        RoundCourse(c, 112, 115, 42, 6, Lapis);
        RoundCourse(c, 115, 117, 44, 7, Alabaster);
        RoundCourse(c, 117, 119, 45, 7, Gilt);
        RoundCourse(c, 119, 121, 44, 11, Cobalt);
        // The observation walk is thin against the sky. Small brackets
        // continue down into the shoulders of the lower openings.
        for (int i = 0; i < 36; i++)
        {
            float theta = i * MathF.Tau / 36;
            int x = (int)MathF.Round(MathF.Sin(theta) * 43), z = (int)MathF.Round(MathF.Cos(theta) * 43);
            bool pier = i % 3 == 0;
            int w = pier ? 1 : 0;
            c.Box(x - w, 120, z - w, x + w + 1, 131, z + w + 1, pier ? Gilt : Peacock);
            if (pier)
            {
                c.Box(x - 1, 130, z - 1, x + 2, 133, z + 2, OchreTile);
                c.Box(x - 1, 110, z - 1, x + 2, 116, z + 2, Gilt);
            }
        }
        RoundCourse(c, 124, 125, 44, 2, Peacock);
        RoundCourse(c, 129, 131, 44, 2, Gilt);
        Drum(c, 120, 155, 33, 10, Alabaster, Peacock);
        RoundCourse(c, 153, 157, 35, 5, Turquoise);
        RoundCourse(c, 156, 160, 36, 6, Cobalt);
        RoundCourse(c, 159, 161, 37, 6, Gilt);
        Dome(c, 160, 49, 39, Turquoise, Lapis, false);
        RoundCourse(c, 206, 211, 8, 8, Gilt);
        RoundCourse(c, 211, 213, 6, 6, Cobalt);
        // Lower horns of the meridian cradle. The moving rings sit within.
        for (int y = 0; y < 21; y++)
        {
            int x = (int)MathF.Round(MathF.Sqrt(24 * 24 - (22 - y) * (22 - y)));
            foreach (int side in (int[])[-1, 1])
                c.Box(side * x - 1, 210 + y, -2, side * x + 2, 212 + y, 3, y > 17 ? Gilt : OchreTile);
        }
        c.Box(-11, 209, -2, 12, 212, 3, Gilt);
        foreach (int side in (int[])[-1, 1])
            c.Box(side * 24 - 2, 229, -3, side * 24 + 3, 235, 4, Gilt);
    }

    private static void RoundCourse(CubeCanvas c, int y, int top, int radius, int thickness, uint slot)
    {
        int inside = Math.Max(0, radius - thickness);
        for (int z = -radius; z <= radius; z++)
            for (int x = -radius; x <= radius; x++)
            {
                int d = x * x + z * z;
                if (d <= radius * radius && d >= inside * inside) c.Box(x, y, z, x + 1, top, z + 1, slot);
            }
    }

    private static void Drum(CubeCanvas c, int bottom, int top, int radius, int count, uint field, uint trim)
    {
        // Project the glazing onto the cylinder by distance along the arc.
        // Radial thickness ties even a very narrow mullion into the masonry.
        for (int z = -radius - 2; z <= radius + 2; z++)
            for (int x = -radius - 2; x <= radius + 2; x++)
            {
                float r = MathF.Sqrt(x * x + z * z);
                if (r < radius - 6 || r > radius + 2) continue;
                float turn = MathF.Atan2(x, -z) * count / MathF.Tau;
                int u = (int)MathF.Round(MathF.Abs(turn - MathF.Round(turn)) * MathF.Tau * radius / count);
                for (int y = bottom; y < top; y++)
                {
                    int v = y - bottom;
                    int apex = top - 15 + Pointed(u, 6, 10);
                    uint slot = field;
                    int outer = 0;
                    if (v < 4) slot = v == 1 ? Turquoise : trim;
                    else if (u <= 5 && v >= 7 && y < apex)
                    {
                        bool bars = u == 0 || v == 10 || y == top - 15 || (u + v) % 7 == 0 || (v - u) % 7 == 0;
                        slot = bars ? Night : y >= top - 15 ? Peacock :
                            ((int)MathF.Round(turn) + count) % 3 == 0 ? HoneyGlass : SmokedGlass;
                        outer = bars ? -1 : -2;
                    }
                    else if (u <= 7 && v >= 5 && y <= top - 15 + Pointed(u, 8, 13))
                    {
                        outer = 1;
                        slot = u == 6 || y == apex ? Gilt : trim;
                    }
                    else if (u >= 9)
                    {
                        outer = 2;
                        slot = v is 5 or 6 || y >= top - 5 ? trim : field;
                    }
                    if (y >= top - 2) slot = trim;
                    if (r <= radius + outer) c.Set(x, y, z, slot);
                }
            }
    }

    // Each gore has a central lozenge and two smaller petals. Use the same
    // angular coordinate on every course so the ribs meet cleanly at the tip.
    private static void Dome(CubeCanvas c, int baseY, int height, int radius, uint light, uint dark, bool shallow)
    {
        int gores = radius > 30 ? 12 : 8;
        for (int y = 0; y <= height; y++)
        {
            float t = y / (float)height;
            float profile = shallow ? MathF.Sqrt(MathF.Max(0, 1 - t * t))
                : .92f * (1 - MathF.Pow(t, 2.45f)) + .085f * MathF.Sin(MathF.PI * Math.Min(1, t / .48f));
            float rim = MathF.Max(2, radius * profile);
            int outer = (int)Math.Ceiling(rim + 1);
            for (int z = -outer; z <= outer; z++)
                for (int x = -outer; x <= outer; x++)
                {
                    float d = MathF.Sqrt(x * x + z * z);
                    if (d < rim - (shallow && t > .91f ? 12 : 4) || d > rim + 1) continue;
                    float phase = MathF.Atan2(x, -z) * gores / MathF.Tau;
                    float u = MathF.Abs(phase - MathF.Round(phase)) * 2;
                    float distance = (1 - u) * MathF.PI * rim / gores;
                    bool rib = distance < 1.12f && t < .88f;
                    if (d > rim && !rib) continue;
                    float leaf = u + MathF.Abs(t - .38f) * 2.95f;
                    uint slot = light;
                    if (leaf < .93f) slot = dark;
                    if (leaf is > .75f and < .9f) slot = Pearl;
                    if (leaf < .55f) slot = StarTile(u * 10, (t - .38f) * 31, 3.8f, dark);
                    if (t > .64f && u < .62f - 2 * MathF.Abs(t - .78f)) slot = dark;
                    if (rib) slot = shallow || t < .15f ? Gilt : Peacock;
                    if (t > .88f) slot = Gilt;
                    c.Set(x, baseY + y, z, slot);
                }
        }
    }

    private static void WindLodge(CubeCanvas c, int roof)
    {
        // An asymmetric library with a small reading dome and a tall
        // windcatcher. The baffles are separated by open, shaded channels.
        var library = c.Shift(-21, 0);
        RoundCourse(library, roof, roof + 6, 29, 5, Cobalt);
        Drum(library, roof + 4, 89, 27, 8, BakedClay, Peacock);
        RoundCourse(library, 87, 92, 29, 6, Turquoise);
        RoundCourse(library, 91, 94, 30, 6, Gilt);
        Dome(library, 93, 31, 29, Peacock, Cobalt, false);
        Finial(library, 122);
        var tower = c.Shift(31, 3);
        tower.HollowBox(-21, roof, -20, 22, 162, 21, 4, BakedClay);
        tower.Box(-21, 107, -20, 22, 111, 21, Alabaster);
        tower.HollowBox(-22, 101, -21, 23, 106, 22, 6, Cobalt);
        tower.HollowBox(-23, 105, -22, 24, 108, 23, 5, Turquoise);
        foreach (int s in (int[])[-1, 1])
            foreach (bool side in (bool[])[false, true])
            {
                var wall = new QuayFace(tower, (side ? 21 : 20) * s, side, s);
                CourtLight(wall, 0, 60, 75, 9, 12, Cobalt);
                StarBand(wall, -20, 21, 91, Peacock);
                wall.Box(-19, 112, -6, 20, 155, 1, 0);
                for (int i = -18; i <= 18; i += 9)
                {
                    int u = i + 1;
                    wall.Box(i - 1, 111, -5, i + 2, 157, 3, Alabaster);
                    wall.Box(i, 113, 2, u, 151, 4, Peacock);
                    wall.Box(i - 1, 147, 1, i + 2, 149, 4, Gilt);
                    if (i == 18) continue;
                    for (int j = 2; j < 8; j++)
                    {
                        int depth = Math.Min(j - 2, 7 - j);
                        wall.Box(i + j, 150 + 2 * depth, -4, i + j + 1, 157, 2, Turquoise);
                    }
                }
                wall.Box(-21, 156, 0, 22, 159, 3, Lapis);
            }
        tower.Box(-24, 159, -23, 25, 162, 24, Alabaster);
        tower.Box(-25, 161, -24, 26, 163, 25, Cobalt);
        tower.Box(-23, 163, -22, 24, 165, 23, Turquoise);
        tower.HollowBox(-22, 165, -21, 23, 168, 22, 3, Alabaster);
        for (int x = -20; x <= 20; x += 10)
            foreach (int z in (int[])[-19, 19])
            {
                tower.Box(x - 2, 167, z - 2, x + 3, 171, z + 3, Peacock);
                tower.Box(x - 1, 171, z - 1, x + 2, 173, z + 2, Gilt);
            }
        // Darken the shaft by setting deep internal baffles on the diagonals.
        for (int i = -17; i <= 17; i++)
        {
            tower.Box(i, 111, i, i + 1, 159, i + 1, Night);
            tower.Box(i, 111, -i, i + 1, 159, -i + 1, Night);
        }
        // Open-air row of hanging lamps along the projecting lintel.
        tower.Box(-24, 104, -28, 25, 107, -17, Cobalt);
        tower.Box(-24, 106, -29, 25, 108, -22, Gilt);
        for (int x = -16; x <= 16; x += 8)
            tower.Box(x - 1, 102, -27, x + 2, 105, -24, OchreTile);
    }

    private static void EmberPavilion(CubeCanvas c, int roof)
    {
        // Four piers take the dome. Keep sky visible behind the fire.
        c.Box(-41, roof, -41, 42, roof + 5, 42, Freestone);
        c.Box(-39, roof + 5, -39, 40, roof + 8, 40, Garnet);
        c.Box(-38, roof + 8, -38, 39, roof + 10, 39, OchreTile);
        foreach (int x in (int[])[-29, 29])
            foreach (int z in (int[])[-29, 29])
            {
                c.Box(x - 7, roof + 9, z - 7, x + 8, 133, z + 8, Alabaster);
                c.Box(x - 8, roof + 10, z - 8, x + 9, roof + 15, z + 9, OchreTile);
                c.Box(x - 8, 102, z - 8, x + 9, 105, z + 9, Garnet);
                c.Box(x - 9, 105, z - 9, x + 10, 108, z + 10, Gilt);
                c.Box(x - 7, roof + 15, z - 7, x + 8, 102, z + 8, BakedClay);
                for (int u = -3; u <= 3; u++)
                    for (int y = 80; y <= 99; y++)
                    {
                        uint tile = StarTile(u, (y - 90) * .42f, 3.1f, Garnet);
                        c.Set(x + u, y, z + Math.Sign(z) * 7, tile);
                        c.Set(x + Math.Sign(x) * 7, y, z + u, tile);
                    }
            }
        foreach (int s in (int[])[-1, 1])
            foreach (bool side in (bool[])[true, false])
            {
                var arch = new QuayFace(c, 36 * s, side, s);
                for (int u = -22; u <= 22; u++)
                {
                    int underside = 104 + (int)MathF.Round(MathF.Sqrt(Math.Max(0, 22 * 22 - u * u)));
                    arch.Box(u, underside, -13, u + 1, 134, 1, Alabaster);
                    arch.Box(u, underside, 0, u + 1, underside + 4, 2, Garnet);
                    arch.Box(u, underside + 3, 1, u + 1, underside + 5, 3, OchreTile);
                }
                StarBand(arch, -36, 37, 131, Garnet);
            }
        c.HollowBox(-36, 130, -36, 37, 141, 37, 6, BakedClay);
        c.HollowBox(-39, 141, -39, 40, 144, 40, 10, Alabaster);
        c.HollowBox(-37, 144, -37, 38, 146, 38, 11, Peacock);
        // Four corner transitions leave an octagonal seat beneath the dome.
        for (int x = -36; x <= 36; x++)
            for (int z = -36; z <= 36; z++)
                if (x * x + z * z >= 28 * 28) c.Box(x, 137, z, x + 1, 145, z + 1, Alabaster);
        RoundCourse(c, 145, 150, 34, 6, Gilt);
        Dome(c, 149, 25, 34, OchreTile, Garnet, true);
        Finial(c, 173);
        RoundCourse(c, 71, 75, 15, 15, Alabaster);
        RoundCourse(c, 75, 82, 8, 8, Peacock);
        for (int i = 0; i < 5; i++) RoundCourse(c, 82 + i, 83 + i, 9 + i, 13, Gilt);
        RoundCourse(c, 87, 89, 13, 4, Garnet);
    }

    private static void Finial(CubeCanvas c, int y)
    {
        RoundCourse(c, y, y + 5, 5, 5, Gilt);
        RoundCourse(c, y + 5, y + 9, 2, 2, OchreTile);
        RoundCourse(c, y + 9, y + 14, 3, 3, Gilt);
        c.Box(-1, y + 14, -1, 2, y + 18, 2, Gilt);
        c.Set(0, y + 18, 0, Starlight);
    }
}
