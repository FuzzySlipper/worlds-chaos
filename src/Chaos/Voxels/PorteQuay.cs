using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;
using static Chaos.Voxels.PorteLanding;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Local measurements are architectural cells about the customs door.
    // The public quay fronts the existing ocean, with land behind it.
    private void BuildPorteQuay(CubeCanvas c, PorteLanding port)
    {
        const int edge = 520, apron = -150;
        bool winter = port.Frozen;
        void Solid(int x, int y, int z, int end, int high, int back) =>
            SiteBounds.Add((new(x, y, z), new(end, high, back)));
        uint cap = winter ? Snowcap : Salt;
        c.Box(-edge, -4, apron, edge, 0, 286, WharfStone);
        c.Box(-edge, -84, apron, edge, -2, apron + 10, WharfStone);
        c.Box(-edge, -15, apron - 2, edge, -11, apron, SlateBlue);
        c.Box(-edge, -5, apron - 4, edge, 0, apron + 3, Salt);
        c.Box(-edge, -54, 271, edge, -4, 286, WharfStone);
        for (int s = -1; s <= 1; s += 2) c.Box(s * edge - 4, -76, apron, s * edge + 4, 0, 286, WharfStone);
        Solid(-edge, -32, apron, edge, 0, 286);
        // Snow holds at the base of the wall. Feet keep a narrow path clear.
        for (int x = -edge; x < edge; x++)
            for (int z = apron; z < 100; z++)
            {
                int u = Math.Abs(x);
                bool cleared = z is >= -116 and <= -81 || u < 27;
                int t = (x + edge + ((z + 160) / 12 % 2) * 12) % 24;
                uint paint = winter && !cleared ? Hoarfrost : Salt;
                if (z is -125 or -124 or -75 or -74 || u is 27 or 28) paint = WharfStone;
                else if (z % 12 == 0 || t == 0) paint = winter && !cleared ? ThinSnow : WharfStone;
                c.Set(x, -1, z, paint);
                if (winter && !cleared && (z < apron + 9 || z > -66))
                {
                    int drift = (int)(Hash01(x / 17, z / 6, 6, 77) * 4);
                    c.Box(x, 0, z, x + 1, drift, z + 1, Snowcap);
                }
            }

        DrawLanding(c, winter, SiteBounds);
        foreach (var n in comparison!.Neighbours)
            Solid(n.X - 57, n.Y - 10, n.Z - 60, n.X + 55 + n.Home.East, n.Y + 106, n.Z + n.Home.BackWall);

        // Second row: gables in the gaps and larger hipped roofs on the
        // ends. No interior geometry or simulated occupants in these wings.
        Wing(-409, 8, 65, 89, SlateBlue, true);
        Wing(-294, 4, 42, 72, Butter, true);
        Wing(464, 24, 49, 74, OxbloodBoard, false);
        for (int i = 0; i < 9; i++)
        {
            int x = (i - 4) * 113, z = 155 + (i % 3) * 15;
            uint field = (i % 4) switch { 0 => Butter, 1 => OxbloodBoard, 2 => SlateBlue, _ => Carmine };
            Wing(x, z, 51, 85 + (i * 29) % 52, field, i % 3 != 1);
        }
        void Wing(int x, int z, int w, int h, uint colour, bool gable)
        {
            QuayWing(c.Shift(x, z), w, h, colour, gable, winter);
            Solid(x - w, -5, z - 45, x + w, h, z + 45);
        }
    }

    // Keep pier and cargo geometry in bounded, tightly cropped pieces.
    // The picture uses local architectural cells about the pier head.
    internal static IEnumerable<(Vector3 Corner, ShiftMesh Mesh)> LandingPieces(CottagePlan home,
        List<(Vector3 Min, Vector3 Max)> bounds)
    {
        const int shiftX = 128, shiftY = 96;
        var c = new CubeCanvas(shiftX, shiftY, 0, home, (_, _) => 0);
        DrawLanding(c, false, bounds, valley: true);
        foreach (var group in c.Chunks.GroupBy(p => (p.Key.X >> 3, p.Key.Y >> 3, p.Key.Z >> 3)))
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue;
            int x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
            foreach (var ((cx, cy, cz), cells) in group)
            {
                for (int i = 0; i < cells.Length; i++)
                {
                    if (cells[i] == 0) continue;
                    int x = cx * ChunkEdge + i % ChunkEdge;
                    int y = cy * ChunkEdge + i / ChunkEdge % ChunkEdge;
                    int z = cz * ChunkEdge + i / (ChunkEdge * ChunkEdge);
                    x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); z0 = Math.Min(z0, z);
                    x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); z1 = Math.Max(z1, z);
                }
            }
            if (x1 < x0) continue;
            var m = new ShiftMesh(x1 - x0 + 1, y1 - y0 + 1, z1 - z0 + 1, 0, 0, 0, 1);
            foreach (var ((cx, cy, cz), cells) in group)
            {
                int x = cx * ChunkEdge, y = cy * ChunkEdge, z = cz * ChunkEdge;
                int start = Math.Max(x, x0), end = Math.Min(x + ChunkEdge, x1 + 1);
                if (end <= start) continue;
                for (int v = Math.Max(z, z0); v < Math.Min(z + ChunkEdge, z1 + 1); v++)
                for (int u = Math.Max(y, y0); u < Math.Min(y + ChunkEdge, y1 + 1); u++)
                    Array.Copy(cells, start - x + ChunkEdge * (u - y + ChunkEdge * (v - z)), m.Cells,
                        start - x0 + m.Width * (u - y0 + m.Height * (v - z0)), end - start);
            }
            yield return (new(x0 - shiftX, y0 - shiftY, z0), m);
        }
    }

    // Shared by the harbour study and the permanent town. Only the
    // standalone study supplies a platform and the twelve background wings.
    private static void DrawLanding(CubeCanvas c, bool winter, List<(Vector3 Min, Vector3 Max)> bounds, bool valley = false)
    {
        const int apron = -150, foot = apron - 54;
        uint cap = winter ? Snowcap : Salt;
        void Solid(int x, int y, int z, int end, int high, int back) =>
            bounds.Add((new(x, y, z), new(end, high, back)));

        // Iron railings break at the stair and the boarding platforms.
        foreach (int s in (int[])[-1, 1])
        {
            for (int j = 0; j < 19; j++)
            {
                int a = s * (52 + j * 24);
                if (s == 1 && j is >= 3 and <= 6) continue;
                int x = s < 0 ? a - 24 : a;
                c.Box(x, 0, apron + 1, x + 3, 18, apron + 4, Bilge);
                c.Box(x, 14, apron + 1, x + 25, 16, apron + 4, winter ? Hoarfrost : Pile);
                c.Box(x, 4, apron + 1, x + 25, 5, apron + 3, Bilge);
                for (int k = 0; k < 24; k += 5) c.Box(x + k, 4, apron + 2, x + k + 1, 15, apron + 3, Bilge);
                c.Box(x, -57, apron - 7, x + 7, -4, apron + 3, Pile);
                c.Box(x, -13, apron - 8, x + 7, -10, apron + 2, Bilge);
                Solid(x, -2, apron + 1, x + 24, 16, apron + 4);
            }
            int u = s * 42;
            c.Box(u - 7, -62, foot - 2, u + 8, 9, apron + 4, WharfStone);
            c.Box(u - 8, 8, foot - 3, u + 9, 10, apron + 5, cap);
            Solid(u - 7, -54, foot - 2, u + 8, 10, apron + 4);
            foreach (int x in (int[])[54, 234, 393, 485])
            {
                QuayLight(c, s * x, 0, apron + 13, winter);
                Solid(s * x - 4, -2, apron + 9, s * x + 5, 49, apron + 18);
            }
        }
        for (int j = 0; j < 9; j++)
        {
            int z = foot + j * 6, h = Ice + 3 * (j + 1);
            c.Box(-36, Sea - 18, z, 36, h, z + 6, WharfStone);
            c.Box(-36, h - 1, z, 36, h, z + 6, cap);
            Solid(-36, Sea - 18, z, 36, h, z + 6);
        }
        if (winter) FreezeRoad(c, bounds);
        else
        {
            Pier(c, 0, foot, -676, 28);
            Solid(-28, Sea - 14, -676, 29, Ice, foot);
            // A cast-off line and two hand rails end before the stair.
            foreach (int s in (int[])[-1, 1])
            {
                int x = s * 26;
                c.Box(x - 1, Ice + 12, -670, x + 2, Ice + 14, foot, Pile);
                c.Box(x, Ice + 5, -670, x + 1, Ice + 6, foot, Bilge);
                Solid(x - 1, Ice, -674, x + 2, Ice + 15, foot);
            }
        }
        foreach (int s in (int[])[-1, 1])
            foreach (int z in (int[])[foot - 9, -432, -637])
            {
                int x = 22 * s;
                c.Box(x - 5, Sea - 25, z - 5, x + 6, Ice, z + 6, Pile);
                QuayLight(c, x, Ice, z, winter);
                Solid(x - 4, Ice - 3, z - 4, x + 5, Ice + 46, z + 5);
            }

        // Short pier for passengers alongside the packet station.
        Pier(c, 171, apron, -244, 43);
        Solid(128, Sea - 24, -244, 215, Ice, apron);
        for (int j = 0; j < 9; j++)
        {
            int z = apron - 54 + j * 6, h = Ice + 3 * (j + 1);
            c.Box(142, Ice, z, 200, h, z + 6, Jetty);
            c.Box(142, h - 1, z, 200, h, z + 1, cap);
            Solid(142, Ice, z, 200, h, z + 6);
        }
        foreach (int x in (int[])[134, 208])
            foreach (int z in (int[])[-230, -159])
                c.Box(x - 2, Sea - 26, z - 2, x + 3, 39, z + 3, Pile);
        TinHip(c, 171, -195, 47, 45, 39, 17, winter);
        // At the valley site the last waiting bench would block the customs portico.
        foreach (int u in (int[])[-470, -377, -260, -216, valley ? -85 : -135])
        {
            c.Box(u, -2, -65, u + 28, 6, -54, Jetty);
            c.Box(u - 1, 5, -66, u + 29, 8, -53, Pile);
            c.Box(u, 8, -55, u + 28, 15, -53, Jetty);
            if (winter) c.Box(u, 8, -65, u + 28, 10, -55, Snowcap);
            Solid(u, 0, -65, u + 28, 15, -53);
        }
        // Freight awaiting inspection, rolled canvas, and the high posts
        // carrying pennants along the public waterfront.
        for (int s = -1; s <= 1; s += 2)
        {
            int x = s * 319;
            c.Box(x - 3, -4, -137, x + 4, 10, -130, WharfStone);
            c.Box(x - 1, 10, -135, x + 2, 103, -132, Pile);
            c.Box(x - 2, 100, -136, x + 3, 105, -131, Locket);
            Solid(x - 3, 0, -137, x + 4, 103, -130);
            for (int j = 0; j < 37; j++)
            {
                int z = -134 + (int)(MathF.Sin(j * .31f) * 2);
                int y = 97 - j / 9;
                c.Box(x - j, y - 15 + j / 6, z, x - j + 1, y, z + 2, j is 6 or 11 ? Lace : Ensign);
            }
            int baseX = s < 0 ? -265 : 245;
            for (int i = 0; i < 3; i++)
            {
                int a = baseX + (i % 2) * 24 + i / 2 * 11, h = i / 2 * 14;
                c.Box(a, h, -144, a + 23, h + 14, -125, i == 0 ? Jetty : OxbloodBoard);
                c.Box(a, h + 13, -144, a + 23, h + 15, -125, winter ? Snowcap : Jetty);
                for (int k = 3; k < 23; k += 16) c.Box(a + k, h, -145, a + k + 2, h + 15, -124, Pile);
            }
            Solid(baseX, 0, -145, baseX + 47, 29, -124);
        }
        FreightDerrick(c.Shift(-377, -126), winter);
        Solid(-397, 0, -143, -357, 82, -107);
    }

    // A timber jib, iron tension rods and a suspended cargo sling. Low
    // enough to sit below the roofline of the adjoining storehouse.
    private static void FreightDerrick(CubeCanvas c, bool winter)
    {
        c.Box(-17, 0, -15, 18, 8, 16, WharfStone);
        c.Box(-14, 8, -12, 15, 12, 13, Bilge);
        c.Box(-4, 11, -4, 5, 85, 5, Pile);
        c.Box(-3, 12, -5, 4, 83, -4, Jetty);
        for (int i = 0; i < 3; i++) c.Box(-5, 18 + 29 * i, -5, 6, 22 + 29 * i, 6, Bilge);
        Spar(c, new(0, 20, 0), new(-43, 75, -47), 6, Jetty);
        for (int s = -1; s <= 1; s += 2)
        {
            Spar(c, new(s * 4, 82, 1), new(-43 + s * 2, 75, -47), 1, Bilge);
            Spar(c, new(s * 10, 10, 9), new(0, 49, 0), 4, Pile);
        }
        c.Box(-47, 71, -51, -39, 79, -43, Bilge);
        for (int x = -45; x <= -41; x += 4) c.Box(x, 19, -48, x + 1, 75, -47, Pile);
        c.Box(-46, 16, -50, -39, 23, -44, Locket);
        for (int s = -1; s <= 1; s += 2)
        {
            Spar(c, new(-43, 17, -47), new(-43 + s * 14, 4, -47), 1, Bilge);
            c.Box(-43 + s * 14, -18, -58, -41 + s * 14, 5, -36, Bilge);
        }
        c.Box(-58, -17, -57, -27, 4, -37, Jetty);
        for (int y = -15; y <= 3; y += 6) c.Box(-58, y, -58, -27, y + 1, -57, Pile);
        foreach (int x in (int[])[-56, -32]) c.Box(x, -18, -59, x + 2, 5, -36, Pile);
        c.Box(-59, 4, -58, -26, 6, -36, winter ? Snowcap : Pile);
    }

    private static void Pier(CubeCanvas c, int x, int end, int start, int width)
    {
        c.Box(x - width, Ice - 6, start, x + width + 1, Ice, end, Pile);
        for (int z = start; z < end; z += 4)
        {
            c.Box(x - width, Ice - 1, z, x + width + 1, Ice, Math.Min(end, z + 3), Jetty);
            if ((z - start) % 32 != 0) continue;
            foreach (int side in (int[])[-1, 1])
            {
                int u = x + side * (width - 2);
                c.Box(u - 2, Sea - 52, z, u + 3, Ice + 15, z + 5, Pile);
                c.Box(u - 3, Ice + 8, z - 1, u + 4, Ice + 11, z + 6, Bilge);
                c.Box(u - 2, Ice + 14, z, u + 3, Ice + 16, z + 5, Jetty);
            }
        }
    }

    private static void QuayLight(CubeCanvas c, int x, int y, int z, bool winter)
    {
        c.Box(x - 4, y, z - 4, x + 5, y + 7, z + 5, WharfStone);
        c.Box(x - 2, y + 6, z - 2, x + 3, y + 13, z + 3, Bilge);
        c.Box(x - 1, y + 13, z - 1, x + 2, y + 40, z + 2, Bilge);
        foreach (int k in (int[])[12, 32]) c.Box(x - 2, y + k, z - 2, x + 3, y + k + 2, z + 3, Locket);
        c.Box(x - 4, y + 35, z - 4, x + 5, y + 38, z + 5, Bilge);
        c.Box(x - 3, y + 38, z - 3, x + 4, y + 48, z + 4, LanternPane);
        for (int i = -3; i <= 3; i += 6)
            for (int j = -3; j <= 3; j += 6) c.Box(x + i, y + 37, z + j, x + i + 1, y + 49, z + j + 1, Bilge);
        c.Box(x - 5, y + 48, z - 5, x + 6, y + 50, z + 6, Bilge);
        for (int h = 0; h < 5; h++) c.Box(x - 4 + h, y + 50 + h, z - 4 + h, x + 5 - h, y + 51 + h, z + 5 - h, winter ? Snowcap : BottleTin);
        c.Box(x - 1, y + 53, z - 1, x + 2, y + 57, z + 2, Locket);
    }

    private static void QuayWing(CubeCanvas c, int w, int h, uint paint, bool gable, bool winter)
    {
        c.HollowBox(-w, -28, -45, w + 1, h, 46, 4, paint);
        c.HollowBox(-w - 1, -24, -46, w + 2, 12, 47, 4, WharfStone);
        foreach (int side in (int[])[-1, 1])
        {
            var face = new QuayFace(c, side * 45, false, side);
            var end = new QuayFace(c, side * w, true, side);
            for (int y = 15; y < h - 20; y += 35)
            {
                for (int x = -w + 15; x < w - 9; x += 24)
                    Casement(face, x, y, y + 17, 6, (x + y) % 3 == 0, gable);
                for (int z = -28; z <= 28; z += 28) Casement(end, z, y, y + 17, 7, z == 0, false);
                c.HollowBox(-w - 1, y - 3, -46, w + 2, y - 1, 47, 3, Lace);
            }
        }
        c.Box(-9, 1, -48, 10, 34, -44, Pile);
        c.Box(-8, 3, -49, 9, 31, -47, Jetty);
        c.Box(-12, 0, -55, 13, 3, -44, Salt);
        if (!gable) TinHip(c, 0, 0, w + 5, 51, h, 26, winter);
        else
        {
            for (int x = -w - 4; x <= w + 4; x++)
            {
                int top = h + (w + 4 - Math.Abs(x)) * 4 / 5;
                c.Box(x, h, -46, x + 1, top + 1, -42, paint);
                c.Box(x, h, 42, x + 1, top + 1, 46, paint);
                c.Box(x, top - 2, -53, x + 1, top + 2, 52, BottleTin);
                c.Box(x, top - 3, -54, x + 1, top, -49, Lace);
                if (winter) c.Box(x, top + 2, -54, x + 1, top + 5, 52, Snowcap);
                if (x % 5 == 0) c.Box(x, top - 6, -54, x + 1, top - 3, -51, Lace);
            }
            Casement(new(c, -46, false, -1), 0, h + 3, h + 17, 7, true, true);
        }
        Pot(c, w - 16, 18, h - 6, h + 39, winter);
    }

    private static void FreezeRoad(CubeCanvas c, List<(Vector3 Min, Vector3 Max)> bounds)
    {
        // The ice is local to the crossing and is lifted above the
        // sheltered swell. Let it break up well beyond the marked route.
        const int half = 735, start = -822, end = -150;
        bounds.Add((new(-half, Sea - 4, start), new(half, Ice, end)));
        for (int x = -half; x <= half; x++)
            for (int z = start; z < end; z++)
            {
                int rim = Math.Min(half - Math.Abs(x), z - start);
                // Long streaks of windblown powder and seams in the blue ice.
                float f = Hash01((x + 2048) / 23, 2, (z + 2048) / 9, 751);
                bool runner = Math.Abs(x) is 10 or 11 or 12 or 13;
                if (rim < 22 && f < .35f) continue;
                float drift = MathF.Sin(z * .084f + x * .019f) + .67f * MathF.Cos(z * .29f - x * .035f) + .42f * f;
                uint colour = drift > 1.61f ? Hoarfrost : drift > 1.31f ? ThinSnow : RiverIce;
                float a = x / 336f, b = (z + 405) / 122f;
                float route = Math.Abs(1 - MathF.Sqrt(a * a + b * b)) * 122;
                if (Math.Abs(x) < 26 + 7 * f || route < 19 + f * 5) colour = runner ? RiverIce : ThinSnow;
                if (route is > 9 and < 12) colour = RiverIce;
                if (Math.Abs((x - 2 * z) % 173) < 2 && f < .52f && Math.Abs(x) > 30) colour = Hoarfrost;
                c.Box(x, Ice - 2, z, x + 1, Ice, z + 1, colour);
            }
        foreach (int s in (int[])[-1, 1])
            for (int i = 0; i < 10; i++)
            {
                int z = -238 - i * 60, x = s * 37;
                if (i is 1 or 4 or 5) continue;
                c.Box(x - 1, Ice - 2, z - 1, x + 2, Ice + 24, z + 2, Pile);
                c.Box(x - 2, Ice + 18, z - 2, x + 3, Ice + 21, z + 3, Lace);
                c.Box(x - 1, Ice + 21, z, x + 12, Ice + 27, z + 2, Ensign);
                c.Box(x - 1, Ice + 27, z - 1, x + 2, Ice + 30, z + 2, Locket);
            }
    }
}
