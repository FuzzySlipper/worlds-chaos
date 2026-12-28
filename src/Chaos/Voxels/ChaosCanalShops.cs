using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Reedbank is a commercial street. The low service counters, elm frames
// and rain roofs line up, but the work behind each shutter has a different
// height. Keep a full-width door between the two bays for the live hall.
internal sealed partial class ChaosCottage
{
    private const int West = -56, ShopFront = -42;
    internal sealed record CanalWalk(int Left, int Right, int[] Lamps);
    internal CanalWalk? ShopWalk { get; private set; }
    private const int WalkCells = 32;
    internal int WalkDepth => ShopWalk != null ? WalkCells : 0;

    // Only the full commercial frontage shares a walk. Mixed comparisons
    // and individual lots retain their own steps. Keep it out of the house
    // model so changing the number or order of plots moves the two ends.
    private static CanalWalk PaveStreet(CubeCanvas c, CottageNeighbour[] row)
    {
        int a = West - 3, b = 58 + c.Plan.East;
        foreach (var n in row)
        {
            a = Math.Min(a, n.X + West - 3);
            b = Math.Max(b, n.X + 58 + n.Home.East);
        }
        const int front = -60 - WalkCells;
        c.Box(a, -4, front, b, 2, -60, RiverBrick);
        c.HollowBox(a, -34, front, b, -3, -60, 3, RiverBrick);
        // Stagger the broad flags. Only the joints and drain cross the
        // pale surface. One brick support lines up with each party wall.
        for (int z = front; z < -60; z++)
            for (int x = a; x < b; x++)
            {
                int course = (z - front) / 7;
                int joint = (x - a + course * 9) % 22;
                uint stone = z < front + 3 || joint == 0 ? Bluestone : Flagstone;
                if (z >= -69) stone = z is -69 or -61 ? Ink : (x - a) % 3 == 0 ? Boiler : SlateFlag;
                c.Set(x, 2, z, stone);
            }
        int[] piers = row.Select(n => n.X + (n.X < 0 ? 54 + n.Home.East + 6 : West - 6)).Order().ToArray();
        // Put the standards one metre inboard of the outer drains. The
        // projecting signs remain legible from the approach between them.
        int[] lamps = piers.Length == 1 ? piers : [piers[0] + 16, piers[^1] - 16];
        c.Box(a, -3, front - 1, b, 0, front + 1, Bluestone);
        for (int dx = a; dx < b; dx += 21)
            c.Box(dx, 0, front - 1, Math.Min(dx + 20, b), 3, front + 1, Bluestone);
        foreach (int x in piers)
        {
            c.Box(x - 3, -31, front - 1, x + 4, 1, front + 3, Bluestone);
            c.Box(x - 4, -1, front - 2, x + 5, 3, front + 4, Flagstone);
            c.Box(x - 3, -10, front - 2, x + 4, -4, front + 1, Ink);
            for (int u = x - 2; u <= x + 2; u += 2) c.Box(u, -10, front - 3, u + 1, -4, front, Boiler);
        }
        // Light the ends of the run from small overhanging opal boxes.
        foreach (int x in lamps)
        {
            var light = c.Shift(x, front);
            light.Box(-4,-16,-2,5,3,4,Bluestone);
            light.Box(-4,0,-3,5,3,4,Flagstone);
            light.Box(-3, 2, -2, 4, 9, 4, Bluestone);
            light.Box(-2, 8, -1, 3, 13, 3, Boiler);
            light.Box(-1, 12, 0, 2, 48, 2, Ink);
            light.Box(0, 13, -1, 1, 43, 0, Boiler);
            light.Box(-2, 42, -1, 3, 45, 3, Biscuit);
            light.Box(-2, 46, -2, 3, 49, 12, Boiler);
            light.Box(-5, 46, 4, 6, 48, 14, Ink);
            light.Box(-4, 37, 5, 5, 46, 13, Paper);
            light.Box(-5, 36, 4, 6, 38, 14, Ink);
            light.Box(-2, 36, 6, 3, 38, 12, Signal);
            foreach (int u in (int[])[-4, 0, 4]) light.Box(u, 38, 4, u + 1, 46, 5, Boiler);
            light.Box(-1, 21, -1, 2, 25, 0, BrassEdge);
            light.Set(0, 23, -2, Signal);
        }
        return new(a, b, lamps);
    }

    private static uint[] BuildCanalShop(CubeCanvas c)
    {
        var plan = c.Plan;
        int right = 54 + plan.East, back = plan.BackWall;
        bool tea = plan.Form.Urban == "teahouse", post = plan.Form.Urban == "post";
        int eave = plan.Form.Urban switch { "post" => 87, "teahouse" => 79, "silk" => 58, _ => 70 };

        c.HollowBox(West, -34, ShopFront, right + 1, 15, back + 1, 5, RiverBrick);
        c.HollowBox(West, 15, ShopFront, right + 1, eave + 6, back + 1, 5, Limewash);
        c.HollowBox(West - 1, 11, ShopFront - 1, right + 2, 14, back + 2, 6, Bluestone);
        c.HollowBox(West - 1, eave + 1, ShopFront - 1, right + 2, eave + 5, back + 2, 4, Elm);
        foreach (int x in (int[])[West, right])
        {
            var wall = new QuayFace(c, x, true, x < 0 ? -1 : 1);
            wall.Box(ShopFront + 2, 8, 0, ShopFront + 7, eave + 1, 2, RiverBrick);
            wall.Box(back - 6, 7, 0, back - 1, eave + 1, 2, RiverBrick);
            // The hall looks through the rear windows. Keep a long, quiet
            // party wall along the alley, with high ventilation grilles.
            for (int i = 1; i <= 2; i++)
            {
                int mid = ShopFront + (back - ShopFront) * i / 3;
                Screen(wall, mid - 8, 27, mid + 9, 37, 6, false);
                if (tea || post) Screen(wall, mid - 9, 56, mid + 10, 72, 7, false);
            }
        }

        var rear = new QuayFace(c, back, false, 1);
        foreach (int x in (int[])[-24, plan.EastWindow])
        {
            rear.Box(x - 12, 12, 0, x + 13, 15, 3, Bluestone);
            rear.Box(x - 12, 30, 0, x + 13, 32, 4, Elm);
            rear.Box(x - 13, 32, 0, x + 14, 34, 5, TilePan);
            if (tea || post) Screen(rear, x - 13, 53, x + 14, 72, 7, true);
        }
        var front = new QuayFace(c, ShopFront, false, -1);
        foreach ((int a, int b) in ((int, int)[])[(West + 4, -13), (10, right - 3)])
        {
            front.Box(a, 6, 0, b, 40, 1, Elm);
            Screen(front, a + 2, 14, b - 2, 36, 8, tea || post);
            front.Box(a, 35, 1, b, 38, 4, Ink);
            front.Box(a, 37, 2, b, 38, 5, Elm);
            if (tea) Screen(front, a, 51, b, 73, 10, true);
        }

        var leaf = BuildPorchAndDoorway(c, -2, ShopFront);
        for (int y = 0; y < DoorHeight; y++)
            for (int x = 0; x < DoorWidth; x++)
            {
                int i = x + DoorWidth * (y + DoorHeight);
                if (leaf[i] is not (DoorWood or WindowGlow or WindowLead)) continue;
                if (y is >= 16 and <= 28 && x is > 0 and < 18)
                    leaf[i] = x % 4 == 1 || y is 20 or 26 ? Elm : Paper;
                else leaf[i] = x == 9 || y is 3 or 14 or 29 ? Ink : Elm;
            }
        c.Box(-14, 35, -46, 11, 40, -41, Elm);
        c.Box(-12, 34, -47, 9, 36, -42, Ink);
        c.Box(West, 39, -47, right + 1, 43, -41, Elm);
        c.Box(West, 41, -48, right + 1, 43, -42, Ink);

        // Under the common drip line, a stone sill, removable shutters,
        // and square timber posts on stone shoes.
        foreach ((int a, int b) in ((int, int)[])[(West, -17), (14, right + 1)])
        {
            c.Box(a, -29, -59, b, 4, -41, RiverBrick);
            c.Box(a - 1, 2, -61, b + 1, 5, -42, Bluestone);
            c.Box(a, 5, -55, b, 13, -42, Elm);
            for (int x = a + 3; x < b; x += 7) c.Box(x, 6, -56, x + 1, 13, -54, Ink);
            c.Box(a, 12, -57, b, 14, -42, Timber);
            c.Box(a, 13, -58, b, 14, -55, Elm);
        }
        foreach (int x in (int[])[West + 2, -16, 13, right - 2])
        {
            c.Box(x - 2, 2, -61, x + 3, 9, -53, Bluestone);
            c.Box(x - 1, 8, -59, x + 2, 43, -55, Elm);
            c.Box(x - 2, 34, -60, x + 3, 37, -54, Ink);
            for (int i = 0; i < 4; i++)
                c.Box(x - 2 - i, 37 + i, -60, x + 3 + i, 38 + i, -52 + i, Elm);
        }
        c.Box(West - 1, 39, -60, right + 2, 43, -54, Elm);
        c.Box(West - 2, 42, -61, right + 3, 44, -46, Ink);

        if (tea) TeaGallery(c, right);
        else RainRoof(c, right);

        if (plan.Form.Urban == "cistern") WaterTank(c, right, back);
        else
        {
            bool gables = !tea;
            PitchedTiles(c, right, back, eave, gables);
            if (post)
            {
                Screen(front, West + 9, 56, -10, 77, 9, true);
                Screen(front, 6, 56, right - 8, 77, 9, true);
                c.Box(-6, 54, -44, 3, 78, -42, Limewash);
                DeliveryLine(c, right);
            }
            if (plan.Form.Urban == "silk") SilkVents(c, right, back);
        }

        ShopFittings(c, right);
        BuildRoom(c);
        return leaf;
    }

    private static void Screen(QuayFace wall, int a, int bottom, int b, int top, int panel, bool lit)
    {
        wall.Box(a, bottom, -2, b, top, 1, Ink);
        wall.Box(a - 1, bottom - 1, 0, b + 1, bottom + 1, 3, Elm);
        wall.Box(a - 1, top - 1, 0, b + 1, top + 1, 3, Elm);
        int count = Math.Max(1, (b - a) / panel);
        for (int i = 0; i < count; i++)
        {
            int u = a + (b - a - 1) * i / count, last = a + (b - a - 1) * (i + 1) / count;
            uint glass = lit && i % 5 is not 3 ? Paper : Gauze;
            wall.Box(u + 1, bottom + 1, 0, last, top - 1, 1, glass);
            wall.Box(u, bottom, 1, u + 1, top, 2, Elm);
            if (last - u >= 6) wall.Box((u + last) / 2, bottom + 1, 1, (u + last) / 2 + 1, top - 1, 2, Ink);
        }
        wall.Box(a, top - 5, 1, b, top - 4, 2, Ink);
        if (top - bottom > 14) wall.Box(a, bottom + 6, 1, b, bottom + 7, 2, Elm);
    }

    // Concave tile courses. Only the ends of a free eave turn up, and
    // only a few cells. The raised rolls and ridge caps catch broken sun.
    private static void PitchedTiles(CubeCanvas c, int right, int back, int eave, bool gables)
    {
        int ridge = (ShopFront + back) / 2;
        int overhang = gables ? 5 : 9;
        int half = ridge - ShopFront + 12;
        int height = (int)MathF.Round(half * .54f);
        for (int x = West - overhang; x <= right + overhang; x++)
        {
            int end = Math.Min(x - West, right - x);
            bool roll = (x - West) % 4 == 0;
            int tip = gables ? 0 : Math.Max(0, 9 - end);
            for (int dz = -half; dz <= half; dz++)
            {
                int z = ridge + dz;
                float t = 1 - Math.Abs(dz) / (float)half;
                int curve = (int)MathF.Round(height * (.65f * t + .35f * t * t));
                int wing = (int)MathF.Round((1 - t) * tip * tip / 82f);
                int y = eave + curve + wing;
                if (end is >= 0 and <= 4 || (z >= back - 4 && z <= back) || (z >= ShopFront && z < ShopFront + 5))
                    c.Box(x, eave + 4, z, x + 1, y, z + 1, Limewash);
                c.Box(x, y - 3, z, x + 1, y - 1, z + 1, roll ? Elm : Ink);
                c.Box(x, y - 1, z, x + 1, y + 1, z + 1, TilePan);
                if (roll) c.Set(x, y + 1, z, TileRoll);
                if (Math.Abs(dz) == half && roll) c.Box(x - 1, y - 2, z, x + 2, y + 1, z + 1, TileRoll);
            }
            int peak = eave + height;
            c.Box(x, peak - 1, ridge - 2, x + 1, peak + 4, ridge + 3, TilePan);
            c.Box(x, peak + 3, ridge - 1, x + 1, peak + 5, ridge + 2, TileRoll);
        }
        if (!gables) return;
        // Three steps per pitch. A dark tile cap runs out past each riser.
        foreach (int x in (int[])[West, right])
            for (int i = 0; i < 3; i++)
            {
                int reach = (half - 5) * (3 - i) / 3;
                int y = eave + height * (i + 1) / 3 + 7;
                c.Box(x - 2, eave + 1, ridge - reach, x + 3, y, ridge + reach + 1, Limewash);
                c.Box(x - 3, y - 2, ridge - reach - 1, x + 4, y + 1, ridge + reach + 2, Ink);
                c.Box(x - 4, y + 1, ridge - reach - 3, x + 5, y + 3, ridge + reach + 4, TileRoll);
                foreach (int side in (int[])[-1, 1])
                {
                    int z = ridge + side * reach;
                    c.Box(x - 3, y + 2, z - 1, x + 4, y + 5, z + 2, TilePan);
                    c.Box(x - 2, y + 4, z - 1, x + 3, y + 6, z + 2, TileRoll);
                }
            }
    }

    private static void RainRoof(CubeCanvas c, int right)
    {
        for (int x = West - 4; x <= right + 4; x++)
            for (int d = 0; d <= 24; d++)
            {
                int y = 43 + d / 4 + d * d / 260;
                c.Box(x, y - 2, -66 + d, x + 1, y, -65 + d, Ink);
                c.Box(x, y, -66 + d, x + 1, y + 2, -65 + d, TilePan);
                if ((x - West) % 4 == 0) c.Set(x, y + 2, -66 + d, TileRoll);
                if (d == 0 && (x - West) % 4 == 0) c.Set(x, y - 2, -66, Elm);
            }
    }

    private static void TeaGallery(CubeCanvas c, int right)
    {
        c.Box(West - 3, 43, -63, right + 4, 46, -38, Elm);
        c.Box(West - 4, 45, -64, right + 5, 47, -40, Ink);
        c.Box(West - 3, 47, -62, right + 4, 48, -40, Timber);
        c.Box(-13, 48, -43, 10, 75, -41, Elm);
        for (int y = 49; y <= 73; y += 5) c.Box(-11, y, -44, 8, y + 1, -42, Ink);
        for (int x = West + 2; x <= right; x += 18)
        {
            c.Box(x - 1, 46, -59, x + 2, 78, -56, Elm);
            c.Box(x - 2, 71, -60, x + 3, 74, -55, Ink);
        }
        c.Box(West, 74, -60, right + 1, 78, -39, Elm);
        c.Box(West - 2, 78, -62, right + 3, 80, -41, TilePan);
        for (int x = West; x <= right; x += 4)
        {
            c.Box(x, 48, -62, x + 1, 60, -60, Elm);
            c.Box(x, 79, -62, x + 1, 81, -42, TileRoll);
        }
        c.Box(West - 1, 52, -62, right + 2, 53, -60, Elm);
        c.Box(West - 1, 59, -63, right + 2, 61, -60, Ink);
        c.Box(West - 1, 60, -63, right + 2, 61, -60, Timber);
        // Rolled reed shades hang at different heights.
        foreach ((int x, int y) in ((int, int)[])[(West + 6, 64), (West + 24, 67), (right - 21, 62)])
        {
            for (int j = y; j < 75; j++) c.Box(x, j, -61, x + 15, j + 1, -60, j % 3 == 0 ? Timber : Reed);
            c.Box(x - 1, y - 1, -62, x + 16, y + 1, -59, Reed);
            foreach (int u in (int[])[x + 3, x + 11]) c.Box(u, y - 1, -63, u + 1, 75, -61, Elm);
        }
    }

    private static void SilkVents(CubeCanvas c, int right, int back)
    {
        int z = (back + ShopFront) / 2, y = 58 + (int)MathF.Round((z - ShopFront + 12) * .54f);
        int a = West + 11, b = right - 10;
        c.HollowBox(a, y - 12, z - 12, b, y + 14, z + 13, 4, RiverBrick);
        var face = new QuayFace(c, z - 12, false, -1);
        Screen(face, a + 3, y + 4, b - 3, y + 13, 8, false);
        c.Box(a - 4, y + 14, z - 16, b + 4, y + 16, z + 17, Ink);
        c.Box(a - 3, y + 16, z - 15, b + 3, y + 18, z + 16, TilePan);
        for (int x = a; x < b; x += 4) c.Box(x, y + 17, z - 15, x + 1, y + 19, z + 16, TileRoll);
    }
}
