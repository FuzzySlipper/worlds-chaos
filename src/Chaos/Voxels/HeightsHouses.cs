using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// A quiet lower wall and a carved upper register. The stepped frets turn
// corners, so the houses still belong together seen from the next terrace.
internal sealed partial class ChaosCottage
{
    private static uint[] BuildHeightsHouse(CubeCanvas c)
    {
        var p = c.Plan;
        int right = 54 + p.East, back = p.BackWall;
        const int left = -56, front = -42;
        bool market = p.Form.Urban == "cacao", water = p.Form.Urban == "raincourt";
        bool signal = p.Form.Urban == "signal";
        uint field = water ? BlueGreen : signal ? Oxblood : RedEarth;
        uint trim = water ? Lagoon : market ? Maize : ShellLime;
        c.HollowBox(left, -32, front, right + 1, 17, back + 1, 5, Footing);
        for (int i = 0; i < 4; i++)
            c.HollowBox(left - 4 + i, 3 * i, front - 4 + i, right + 5 - i, 3 * i + 3, back + 5 - i, 6, Limestone);
        c.HollowBox(left - 3, 10, front - 3, right + 4, 13, back + 4, 6, field);
        c.HollowBox(left, 13, front, right + 1, 47, back + 1, 5, market ? ShellLime : Limestone);
        foreach (int x in (int[])[left, right])
        {
            var side = new QuayFace(c, x, true, x == left ? -1 : 1);
            for (int j = 1; j <= 3; j++)
                ShutterBay(side, front + (back - front) * j / 4, 15, 37, 7, field, false);
            foreach (int z in (int[])[front, back])
            {
                c.Box(x - 2, 12, z - 2, x + 3, 43, z + 3, field);
                c.Box(x - 3, 34, z - 3, x + 4, 37, z + 4, trim);
            }
        }
        var face = new QuayFace(c, front, false, -1);
        foreach (int x in (int[])[-35, 31 + p.East]) ShutterBay(face, x, 14, 36, 11, field, true);
        foreach (int x in (int[])[-24, p.EastWindow])
        {
            c.Box(x - 12, 12, back - 1, x + 13, 15, back + 4, field);
            c.Box(x - 10, 29, back - 1, x + 11, 33, back + 3, Ironwood);
            c.Box(x - 13, 32, back - 2, x + 14, 35, back + 5, ShellLime);
        }
        Frieze(c, left, right, front, back, 39, field, trim);
        c.Box(left - 2, 54, front - 2, right + 3, 58, back + 3, Limestone);
        c.Box(left - 1, 58, front - 1, right + 2, 59, back + 2, ShellLime);

        c.Box(-11, 3, front - 4, 8, 36, front, 0);
        uint[] leaf = BuildPorchAndDoorway(c, -2, front);
        for (int y = 0; y < DoorHeight; y++)
            for (int x = 0; x < DoorWidth; x++)
            {
                int i = x + DoorWidth * (DoorHeight + y);
                if (leaf[i] == DoorWood) leaf[i] = x % 5 == 0 ? TimberDark : Ironwood;
                if (leaf[i] == WindowGlow) leaf[i] = LamplitGlass;
            }
        // Two square jambs and the recessed corbel hood above the lintel.
        var gate = c.Shift(-2, 0);
        foreach (int s in (int[])[-1, 1])
        {
            int x = 15 * s;
            gate.Box(x - 3, -18, -52, x + 4, 37, -41, Limestone);
            gate.Box(x - 4, 3, -54, x + 5, 10, -41, field);
            gate.Box(x - 2, 10, -54, x + 3, 35, -51, ShellLime);
            gate.Box(x - 4, 33, -54, x + 5, 37, -41, field);
            for (int i = 0; i < 5; i++)
            {
                int u = s * (15 - 2 * i);
                gate.Box(u - 4, 37 + i * 3, -53, u + 5, 40 + i * 3, -42, i == 0 ? trim : field);
            }
        }
        gate.Box(-12, 35, -45, 13, 38, -41, Ironwood);
        gate.Box(-9, 49, -54, 10, 53, -42, ShellLime);
        gate.Box(-18, 52, -55, 19, 55, -44, Limestone);
        gate.Box(-5, 46, -55, 6, 55, -49, field);
        gate.Box(-3, 47, -56, 4, 54, -54, trim);
        gate.Box(-1, 49, -57, 2, 52, -55, BlueGreen);
        if (market) MarketStalls(c);
        else if (water) Catchment(c);
        else UpperHouse(c, signal);
        BuildRoom(c);
        return leaf;
    }

    private static void ShutterBay(QuayFace wall, int x, int low, int high, int w, uint header, bool sunny)
    {
        wall.Box(x - w - 3, low - 2, 0, x + w + 4, low, 4, Limestone);
        wall.Box(x - w - 2, low, -1, x + w + 3, high + 1, 2, Ironwood);
        wall.Box(x - w, low, -2, x + w + 1, high, 2, 0);
        wall.Box(x - w, low, -3, x + w + 1, high, -2, sunny ? LamplitGlass : SmokedGlass);
        for (int u = x - w; u <= x + w; u += 5) wall.Box(u, low, -2, u + 1, high, 0, TimberDark);
        wall.Box(x - w, high - 5, -2, x + w + 1, high - 4, 0, TimberDark);
        wall.Box(x - w - 4, high, 0, x + w + 5, high + 3, 4, header);
        foreach (int s in (int[])[-1, 1])
        {
            int a = x + s * (w + 2);
            wall.Box(a - 1, low, 1, a + 2, high, 4, BlueGreen);
            for (int y = low + 2; y < high; y += 5) wall.Box(a - 1, y, 4, a + 2, y + 1, 5, Ironwood);
        }
    }

    private static void Frieze(CubeCanvas c, int left, int right, int front, int back, int y, uint field, uint trim)
    {
        c.HollowBox(left - 4, y, front - 4, right + 5, y + 3, back + 5, 8, Limestone);
        c.HollowBox(left - 2, y + 3, front - 2, right + 3, y + 14, back + 3, 6, field);
        c.HollowBox(left - 4, y + 13, front - 4, right + 5, y + 16, back + 5, 7, ShellLime);
        c.HollowBox(left - 5, y + 16, front - 5, right + 6, y + 18, back + 6, 8, field);
        foreach (int sign in (int[])[-1, 1])
        {
            Run(new(c, sign < 0 ? front : back, false, sign), left, right);
            Run(new(c, sign < 0 ? left : right, true, sign), front, back);
        }
        void Run(QuayFace wall, int first, int last)
        {
            // Alternating mirrored hooks, separated by groups of colonnettes.
            for (int u = first; u <= last; u++)
            {
                int a = Math.Abs(u - (first + last) / 2) % 26;
                if (a >= 19)
                {
                    if (a % 3 == 1) wall.Box(u, y + 4, 2, u + 2, y + 13, 5, trim);
                    continue;
                }
                int rise = a switch { < 3 => 0, < 6 => 3, < 9 => 6, < 17 => 8, _ => 3 };
                wall.Box(u, y + 4 + rise, 2, u + 1, y + 6 + rise, 4, trim);
                if (a is >= 10 and <= 16) wall.Box(u, y + 7, 2, u + 1, y + 9, 4, trim);
                if (a >= 16) wall.Box(u, y + 7, 2, u + 1, y + 13, 4, trim);
            }
        }
    }

    private static void MarketStalls(CubeCanvas c)
    {
        foreach (int x in (int[])[-36, 32 + c.Plan.East])
        {
            uint shade = x < 0 ? BlueGreen : RedEarth;
            c.Box(x - 18, -23, -60, x + 19, 4, -40, Footing);
            c.Box(x - 19, 3, -61, x + 20, 6, -40, Limestone);
            foreach (int side in (int[])[-1, 1])
            {
                int u = x + 16 * side;
                c.Box(u - 1, 6, -59, u + 2, 36, -56, Ironwood);
                c.Box(u - 2, 5, -60, u + 3, 10, -55, ShellLime);
            }
            c.Box(x - 17, 6, -56, x + 18, 16, -47, Timber);
            c.Box(x - 18, 15, -58, x + 19, 17, -46, Ironwood);
            for (int i = 0; i < 3; i++)
            {
                int u = x - 14 + i * 10;
                c.Box(u, 17, -57, u + 9, 21, -49, Planks);
                c.HollowBox(u, 20, -57, u + 9, 23, -49, 1, Timber);
                for (int j = 0; j < 28; j++)
                {
                    int a = u + 1 + (j * 5) % 7, b = -56 + j / 7;
                    c.Box(a, 21, b, a + 1, 23 + (a + b & 1), b + 1, i == 0 ? Maize : i == 1 ? Oxblood : BlueGreen);
                }
            }
            for (int d = 0; d <= 20; d++)
                for (int u = -18; u <= 18; u++)
                {
                    int y = 39 - d / 4 - (18 - Math.Abs(u)) / 10;
                    uint thread = Math.Abs(u) % 12 < 2 ? SunCloth : shade;
                    c.Box(x + u, y - (d == 20 ? 4 : 1), -43 - d, x + u + 1, y + 1, -42 - d, thread);
                }
        }
        // A vented shade on the flat roof and sacks waiting at the head of the chute.
        var roof = c.Shift(c.Plan.DeskX, c.Plan.DeskZ);
        roof.HollowBox(-36, 58, 3, 37, 72, 30, 4, RedEarth);
        for (int x = -29; x < 32; x += 10) roof.Box(x, 61, 2, x + 6, 69, 4, Ironwood);
        roof.Box(-39, 71, -1, 40, 74, 33, Limestone);
        roof.Box(-40, 74, -2, 41, 76, 34, ShellLime);
        for (int i = 0; i < 4; i++) Bale(roof, -29 + i * 12, 59, -20, 10, 7 + i % 2 * 3);
    }

    private static void Bale(CubeCanvas c, int x, int y, int z, int width, int height)
    {
        c.Box(x, y, z, x + width, y + height, z + 7, SunCloth);
        c.Box(x + width / 2, y, z - 1, x + width / 2 + 1, y + height + 1, z + 7, Ironwood);
        c.Box(x, y + height / 2, z - 1, x + width, y + height / 2 + 1, z + 7, Oxblood);
    }

    private static void Catchment(CubeCanvas c)
    {
        int east = c.Plan.East;
        // Lined catch basin carried by stone piers. Brass shutoffs and
        // riveted downpipes take the water to glazed street basins.
        var roof = c.Shift(east / 2, c.Plan.Rear / 2);
        roof.HollowBox(-44, 58, -30, 45, 66, 31, 5, BlueGreen);
        roof.HollowBox(-45, 65, -31, 46, 68, 32, 6, ShellLime);
        roof.Box(-39, 59, -25, 40, 65, 26, Lagoon);
        foreach (int x in (int[])[-36, 32 + east])
        {
            c.Box(x - 16, -16, -56, x + 17, 6, -41, Limestone);
            c.HollowBox(x - 15, 6, -56, x + 16, 14, -42, 3, BlueGreen);
            c.Box(x - 12, 6, -53, x + 13, 13, -45, Lagoon);
            c.Box(x - 11, 13, -52, x - 5, 79, -46, Bronze);
            c.Box(x - 11, 73, -49, x - 5, 79, 8, Bronze);
            c.Box(x - 11, 65, 2, x - 5, 77, 8, Bronze);
            for (int j = 16; j < 76; j += 13) c.Box(x - 12, j, -53, x - 4, j + 2, -45, Basalt);
            c.Box(x - 7, 21, -51, x + 7, 25, -47, Bronze);
            c.Box(x + 3, 17, -51, x + 7, 23, -47, Bronze);
            c.Box(x + 4, 13, -50, x + 6, 18, -48, Lagoon);
            c.Box(x - 3, 23, -52, x - 1, 29, -49, Basalt);
            c.Box(x - 6, 28, -53, x + 3, 30, -48, RedEarth);
        }
        roof.Box(-32, 59, 12, 33, 84, 32, ShellLime);
        roof.Box(-36, 83, 8, 37, 86, 36, BlueGreen);
        for (int x = -27; x < 30; x += 9) roof.Box(x, 66, 11, x + 5, 80, 13, Basalt);
    }

    private static void UpperHouse(CubeCanvas c, bool signal)
    {
        int right = 54 + c.Plan.East, back = c.Plan.BackWall;
        int a = signal ? -45 : -52, b = right - (signal ? 11 : 4);
        uint colour = signal ? RedEarth : ShellLime;
        c.HollowBox(a, 57, -28, b + 1, 101, back - 5, 5, colour);
        var face = new QuayFace(c, -28, false, -1);
        for (int i = 1; i <= 3; i++) ShutterBay(face, a + (b - a) * i / 4, 65, 89, 8, signal ? Oxblood : RedEarth, true);
        Frieze(c, a, b, -28, back - 6, 94, signal ? RedEarth : BlueGreen, signal ? ShellLime : Lagoon);
        c.Box(a - 1, 110, -30, b + 2, 114, back - 4, Limestone);
        foreach (int x in (int[])[a, b])
        {
            var side = new QuayFace(c, x, true, x == a ? -1 : 1);
            for (int z = -8; z < back - 12; z += 22) ShutterBay(side, z, 67, 87, 6, RedEarth, false);
        }
        // A shallow gallery facing the plaza.
        c.Box(a - 3, 57, -45, b + 4, 60, -25, ShellLime);
        c.Box(a - 3, 70, -44, b + 4, 72, -41, Ironwood);
        for (int x = a - 1; x <= b + 1; x += 6) c.Box(x, 59, -44, x + 2, 71, -41, Ironwood);
        if (!signal)
        {
            for (int i = 0; i < 3; i++)
            {
                int x = a + 6 + 31 * i;
                uint dye = i switch { 0 => RedEarth, 1 => Maize, _ => Lagoon };
                for (int v = 0; v < 18; v++)
                    for (int u = 0; u < 21; u++)
                    {
                        int edge = Math.Abs(u - 10) + Math.Abs(v - 9);
                        c.Box(x + u, 55 + v, -46, x + u + 1, 56 + v, -44, edge is 5 or 7 || v is 1 or 15 ? SunCloth : dye);
                    }
            }
            for (int i = 0; i < 3; i++) c.Box(a + 9 + i * 23, 114, 4, a + 16 + i * 23, 122, 13, Ironwood);
            return;
        }
        // A perforated roof comb. The sky shows through the three registers.
        var crest = c.Shift(c.Plan.DeskX, 0);
        for (int i = 0; i < 3; i++)
        {
            int w = 40 - i * 9, y = 114 + i * 13;
            crest.Box(-w, y, -16, w + 1, y + 3, -8, ShellLime);
            for (int x = -w + 3; x <= w - 2; x += 8)
                crest.Box(x - 2, y + 3, -15, x + 2, y + 11, -9, RedEarth);
            crest.Box(-w, y + 11, -16, w + 1, y + 13, -8, Oxblood);
        }
        crest.Box(-3, 112, -5, 4, 187, 2, Ironwood);
        for (int y = 121; y < 187; y += 11) crest.Box(-4, y, -6, 5, y + 2, 3, Bronze);
        crest.Box(-3, 165, -10, 4, 172, -4, Basalt);
        crest.Box(-2, 187, -4, 3, 193, 1, Bronze);
        crest.Box(-1, 193, -3, 2, 197, 0, LanternGlow);
    }
}
