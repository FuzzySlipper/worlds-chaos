using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Street side of the necromancers' public works. A living registrar has
// the middle door. To either side the dead face out on open machine beds.
// The moving ironwork and the crews share these dimensions in ShiftMotion.
internal sealed partial class ChaosCottage
{
    private static uint[] BuildMunicipalWorks(CubeCanvas c)
    {
        var plan = c.Plan;
        int right = 54 + plan.East, back = plan.BackWall;
        bool lift = plan.Form.Urban == "lift", pump = plan.Form.Urban == "pump";
        int eave = lift ? 93 : pump ? 63 : 54;
        const int left = -56, front = -42;
        c.HollowBox(left, -36, front, right + 1, 11, back + 1, 5, Bluestone);
        c.HollowBox(left, 11, front, right + 1, eave, back + 1, 5, Clinker);
        c.HollowBox(left - 2, 8, front - 2, right + 3, 11, back + 3, 6, Porcelain);
        c.HollowBox(left - 1, 41, front - 1, right + 2, 44, back + 2, 5, Tile);
        c.HollowBox(left - 2, eave - 6, front - 2, right + 3, eave - 3, back + 3, 6, Porcelain);
        c.Box(left - 3, eave - 3, front - 3, right + 4, eave, back + 4, CastIron);
        c.HollowBox(left - 4, eave - 1, front - 4, right + 5, eave + 2, back + 5, 4, Patina);
        c.Box(left, eave, front, right + 1, eave + 1, back + 1, RoofSlate);

        foreach (int x in (int[])[left, right])
        {
            int sign = x < 0 ? -1 : 1;
            var side = new QuayFace(c, x, true, sign);
            for (int i = 1; i <= 3; i++)
            {
                int middle = front + (back - front) * i / 4;
                SteelLight(side, middle, 13, 37, 9);
                if (lift) SteelLight(side, middle, 51, 78, 9);
            }
            foreach (int z in (int[])[front + 2, back - 2])
            {
                c.Box(x - 3, -25, z - 4, x + 4, eave - 4, z + 5, Tile);
                foreach (int y in (int[])[8, 38, eave - 8])
                    c.Box(x - 4, y, z - 5, x + 5, y + 3, z + 6, Porcelain);
                int outside = x + sign * 5;
                c.Box(outside - 1, 2, z - 1, outside + 2, eave, z + 2, Copper);
                foreach (int y in (int[])[8, 24, 38, eave - 5]) c.Box(outside - 2, y, z - 2, outside + 3, y + 2, z + 3, CastIron);
            }
            // A paired supply and return. The collars stay broad enough
            // to see where each run turns through the wall.
            int riser = x + sign * 7;
            c.Box(riser - 2, -16, -17, riser + 3, 35, -12, Patina);
            c.Box(Math.Min(x, riser) - 2, 31, -17, Math.Max(x, riser) + 3, 36, -12, Patina);
            for (int y = 4; y < 33; y += 12) c.Box(riser - 3, y, -18, riser + 4, y + 2, -11, Copper);
            c.Box(riser - 1, 0, -13, riser + 2, 4, 18, Patina);
            c.Box(Math.Min(x, riser) - 1, 0, 14, Math.Max(x, riser) + 2, 4, 18, CastIron);
        }
        var rear = new QuayFace(c, back, false, 1);
        foreach (int x in (int[])[-24, plan.EastWindow])
        {
            rear.Box(x - 11, 12, 0, x + 12, 15, 3, Porcelain);
            rear.Box(x - 11, 30, 0, x + 12, 33, 2, Patina);
            if (lift) SteelLight(rear, x, 52, 77, 10);
        }

        foreach (int x in (int[])[ShiftMotion.Left, ShiftMotion.Right(plan)])
        {
            // Dark backboard and a thin copper feed running down to each yoke.
            c.Box(x - 18, 4, -44, x + 19, 43, -41, Pitch);
            for (int j = -12; j <= 12; j += 6) c.Box(x + j, 5, -45, x + j + 1, 42, -42, Tile);
            c.Box(x - 15, 34, -45, x + 16, 40, -43, Charge);
            for (int j = -15; j <= 15; j += 5) c.Box(x + j, 34, -46, x + j + 1, 40, -42, CastIron);
            c.Box(x - 18, -28, -67, x + 19, 4, -41, Bluestone);
            // The glazed feeds belong to the machine, with a cold line
            // at the stopcock and a worn brass ferrule on each end.
            foreach (int side in (int[])[-1, 1])
            {
                int valve = x + side * 14;
                c.Box(valve - 1, 10, -47, valve + 2, 39, -44, Patina);
                c.Box(valve, 12, -48, valve + 1, 34, -46, Charge);
                c.Box(valve, 27, -49, valve + 1, 33, -47, Phosphor);
                foreach (int y in (int[])[10, 17, 33]) c.Box(valve - 2, y, -49, valve + 3, y + 2, -43, Copper);
            }
            c.Box(x - 19, 2, -68, x + 20, 5, -42, Tile);
            c.Box(x - 19, 5, -68, x + 20, 6, -42, Copper);
            c.Box(x - 18, 6, -67, x + 19, 7, -42, CastIron);
            c.Box(x - 13, -2, -68, x + 14, 2, -66, Pitch);
            for (int j = -12; j <= 12; j += 3) c.Box(x + j, -2, -69, x + j + 1, 2, -67, CastIron);
            foreach (int dx in (int[])[-17, 17])
            {
                int post = x + dx;
                c.Box(post - 1, 7, -66, post + 2, lift ? 99 : 44, -63, CastIron);
                c.Box(post, 9, -67, post + 1, lift ? 98 : 43, -65, Copper);
                foreach (int y in (int[])[7, 36, 40]) c.Box(post - 2, y, -67, post + 3, y + 2, -62, Porcelain);
                c.Box(post - 1, 39, -65, post + 2, 42, -41, CastIron);
                if (!lift) c.Box(post - 1, 42, -65, post + 2, eave, -62, Tile);
            }
            if (lift)
            {
                c.Box(x - 18, 44, -44, x + 19, 89, -41, Tile);
                for (int y = 45; y <= 86; y += 4) c.Box(x - 14, y, -45, x + 15, y + 1, -43, CastIron);
                c.Box(x - 18, 93, -66, x + 19, 98, -37, CastIron);
                c.Box(x - 19, 96, -67, x + 20, 98, -36, Patina);
                foreach (int j in (int[])[-17, 17])
                    c.Box(x + j - 1, 80, -64, x + j + 2, 83, -40, CastIron);
            }
            else
            {
                c.Box(x - 19, 40, -68, x + 20, 44, -41, CastIron);
                c.Box(x - 19, 43, -69, x + 20, 45, -43, Patina);
                // The operator gets a strip of borrowed daylight below the roof.
                SteelLight(new(c, front, false, -1), x, 46, eave - 5, 14);
            }
        }

        uint[] leaf = BuildPorchAndDoorway(c, -2, front);
        for (int i = 0; i < leaf.Length; i++)
        {
            if (leaf[i] == DoorWood) leaf[i] = GoodsDoor;
            if (leaf[i] == WindowGlow) leaf[i] = LamplitGlass;
        }
        // A square portal for the clerk. Retain the original hinge and the
        // full swept opening. The pale lintel echoes a ceramic fuse housing.
        foreach (int x in (int[])[-15, 8])
        {
            c.Box(x, 3, -46, x + 4, 41, -40, Porcelain);
            c.Box(x, 3, -47, x + 4, 11, -43, Tile);
        }
        c.Box(-16, 36, -46, 13, 42, -41, Porcelain);
        c.Box(-18, 39, -55, 15, 41, -42, Patina);
        c.Box(-19, 38, -56, 16, 40, -54, Copper);
        c.Box(-4, 34, -52, 1, 39, -47, CastIron);
        c.Box(-3, 35, -53, 0, 38, -51, LamplitGlass);
        c.Box(-5, 33, -53, 2, 35, -47, Copper);
        c.Box(-17, 41, -46, 14, eave - 2, -40, Tile);
        NumberPlate(c, pump ? 1 : lift ? 2 : 3);
        if (lift)
        {
            SteelLight(new(c, front, false, -1), -2, 59, 84, 11);
            WindingTower(c);
        }
        else if (pump) PumpFrame(c);
        else TelegraphRoof(c);
        BuildRoom(c);
        return leaf;
    }

    private static void SteelLight(QuayFace wall, int x, int lower, int upper, int half)
    {
        wall.Box(x - half - 1, lower - 1, 0, x + half + 2, upper + 1, 2, CastIron);
        wall.Box(x - half, lower, -1, x + half + 1, upper, 2, 0);
        wall.Box(x - half, lower, -2, x + half + 1, upper, -1, SmokedGlass);
        wall.Box(x - half, upper - 5, -2, x + half + 1, upper, -1, SkyGlass);
        for (int u = -half; u <= half; u += 5) wall.Box(x + u, lower, -1, x + u + 1, upper, 1, CastIron);
        for (int y = lower + 5; y < upper; y += 6) wall.Box(x - half, y, -1, x + half + 1, y + 1, 1, CastIron);
        wall.Box(x - half - 2, lower - 2, 0, x + half + 3, lower, 3, Patina);
    }

    private static void NumberPlate(CubeCanvas c, int number)
    {
        c.Box(-14, 41, -48, 11, 54, -43, Copper);
        c.Box(-13, 42, -49, 10, 53, -46, Pitch);
        foreach (int dx in (int[])[-12, 8])
            foreach (int y in (int[])[43, 51]) c.Set(dx, y, -49, Copper);
        // A small cast "Nº" and a slab serif numeral, facing north.
        void Letter(int start, params string[] rows)
        {
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '#') c.Set(start - x, 50 - y, -49, ClockFace);
        }
        Letter(6, "#...#", "##..#", "##..#", "#.#.#", "#..##", "#..##", "#...#");
        Letter(0, "###", "#.#", "###", "...", "###");
        switch (number)
        {
            case 1: Letter(-5, "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###."); break;
            case 2: Letter(-5, ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####"); break;
            case 3: Letter(-5, "####.", "....#", "....#", ".###.", "....#", "....#", "####."); break;
        }
    }

    // Square footings, iron hoops and porcelain feed-throughs. The gap in
    // the middle carries the captive light. The live core floats inside it.
    private static void Accumulator(CubeCanvas c, int x, int y, int z, int h)
    {
        for (int i = 0; i < h; i++)
        {
            bool foot = i < 4 || i >= h - 4;
            bool ring = i == 4 || i == h - 5;
            int radius = foot ? 8 : ring ? 7 : 5;
            uint slot = foot ? i % 3 == 0 ? Copper : Patina : ring ? Porcelain : Charge;
            for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                    if (dx * dx + dz * dz <= radius * radius) c.Set(x + dx, y + i, z + dz, slot);
        }
        foreach (int dx in (int[])[-6, 6])
            c.Box(x + dx - 1, y + 3, z - 5, x + dx + 1, y + h - 3, z - 3, CastIron);
        // A pale reflection down one side leaves the dark well legible
        // behind the small moving lights, even in afternoon sun.
        c.Box(x + 3, y + 6, z - 5, x + 4, y + h - 6, z - 4, Phosphor);
        c.Box(x - 4, y + 5, z - 5, x - 3, y + h - 5, z - 4, Patina);
        c.Box(x - 2, y + h, z - 2, x + 3, y + h + 3, z + 3, Copper);
    }

    private static void PumpFrame(CubeCanvas c)
    {
        var plan = c.Plan;
        // The beam hangs clear above an iron A-frame. Each rod goes
        // through its own brass guide, all the way to the hand lever.
        foreach (int side in (int[])[-1, 1])
        {
            int tank = side * 45 - 2 + plan.East / 2;
            Accumulator(c, tank, 64, -18, 23);
            c.Box(tank - 2, 73, -41, tank + 3, 78, -16, Patina);
            c.Box(tank - 3, 72, -43, tank + 4, 79, -40, Copper);
            for (int i = 0; i <= 31; i++)
            {
                int x = -2 + plan.East / 2 + side * (16 - i / 2);
                c.Box(x - 2, 63 + i, -40, x + 3, 64 + i, -32, CastIron);
                if (i % 7 == 0) c.Box(x - 2, 63 + i, -41, x + 3, 64 + i, -39, Copper);
            }
            int rod = ShiftMotion.PumpX(plan, side);
            c.Box(rod - 3, 40, -63, rod + 4, 65, -57, Tile);
            c.Box(rod - 4, 62, -64, rod + 5, 66, -56, Copper);
            c.Box(rod - 3, 66, -63, rod + 4, 68, -57, Porcelain);
        }
        var middle = c.Shift(plan.East / 2, 0);
        middle.Box(-7, 89, -54, 4, 99, -31, Patina);
        middle.Box(-4, 91, -61, 1, 96, -52, Copper);
        middle.Box(-6, 92, -62, 3, 95, -60, CastIron);
        middle.Box(-6, 68, -54, 3, 78, -32, Patina);
        middle.Box(-7, 62, -44, 4, 69, -31, CastIron);
        middle.Box(-8, 65, -45, 5, 67, -30, Copper);
    }

    private static void WindingTower(CubeCanvas c)
    {
        int left = ShiftMotion.Left, right = ShiftMotion.Right(c.Plan);
        // The sliding supply shoe on the cage stays on this copper rail.
        c.Box(right - 2, 36, -45, right, 88, -42, Copper);
        foreach (int x in (int[])[left, right])
        {
            foreach (int side in (int[])[-1, 1])
            {
                int post = x + side * 14;
                c.Box(post - 2, 97, -64, post + 2, 125, -59, CastIron);
                for (int y = 0; y < 28; y++)
                {
                    int u = x + side * (14 - y / 2);
                    c.Box(u - 1, 97 + y, -60, u + 2, 98 + y, -55, Patina);
                }
                c.Box(post - 3, 108, -65, post + 3, 111, -58, Copper);
            }
            c.Box(x - 18, 122, -66, x + 19, 127, -54, CastIron);
            c.Box(x - 3, 121, -71, x + 4, 128, -56, Copper);
            c.Box(x - 3, 96, -59, x + 4, 103, -32, Tile);
        }
        c.Box(left, 120, -61, right + 1, 123, -55, CastIron);
        c.Box(left, 126, -62, right + 1, 128, -55, Patina);
        c.Box(-18, 98, -50, 15, 101, -36, Copper);
        c.Box(-16, 94, -43, 13, 101, -29, Tile);
        // A visible spine of ceramic insulators carries the return to the brake.
        c.Box(-4, 54, -49, 1, 100, -43, Copper);
        c.Box(-3, 54, -50, 0, 99, -48, Charge);
        for (int y = 56; y < 96; y += 6)
        {
            c.Box(-8, y, -51, 5, y + 2, -45, Porcelain);
            c.Box(-3, y + 1, -52, 0, y + 3, -48, Phosphor);
        }
        Accumulator(c, -2, 101, -42, 31);
        foreach (int x in (int[])[-16, 12])
        {
            c.Box(x - 1, 99, -46, x + 2, 138, -42, CastIron);
            foreach (int y in (int[])[106, 112, 118, 124, 130])
                c.Box(x - 3, y, -47, x + 4, y + 2, -41, Porcelain);
        }
        c.Box(-19, 136, -48, 16, 139, -40, Patina);
        c.Box(-12, 135, -47, 9, 137, -41, Copper);
    }

    private static void TelegraphRoof(CubeCanvas c)
    {
        int right = ShiftMotion.Right(c.Plan);
        foreach (int x in (int[])[ShiftMotion.Left, right])
        {
            c.Box(x - 5, 54, -36, x + 6, 62, -27, CastIron);
            c.Box(x - 2, 60, -34, x + 3, 110, -29, Patina);
            for (int n = 0; n < 3; n++)
            {
                int y = 84 + 10 * n;
                c.Box(x - 16, y, -34, x + 17, y + 3, -30, CastIron);
                foreach (int offset in (int[])[-14, -7, 7, 14])
                {
                    c.Box(x + offset - 2, y + 2, -35, x + offset + 3, y + 4, -30, Copper);
                    c.Box(x + offset - 1, y + 4, -34, x + offset + 2, y + 7, -31, Porcelain);
                }
            }
        }
        // Drooping conductors between the two rows of insulators.
        int a = ShiftMotion.Left + 7, b = right - 7;
        for (int x = a; x <= b; x++)
        {
            float s = (x - a) / (float)(b - a);
            for (int i = 0; i < 3; i++)
            {
                int y = 89 + 10 * i - (int)MathF.Round((7 + i) * 4 * s * (1 - s));
                c.Box(x, y, -33, x + 1, y + 2, -31, i == 0 ? Copper : CastIron);
            }
        }
        for (int x = ShiftMotion.Left; x <= right; x += 21)
        {
            Accumulator(c, x, 55, -17, 21);
        }
        c.Box(ShiftMotion.Left, 59, -19, right + 1, 62, -15, Copper);
        c.Box(-7, 54, -48, 4, 60, -13, Patina);
    }
}
