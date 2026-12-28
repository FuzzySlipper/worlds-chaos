using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private static void ShopFittings(CubeCanvas c, int right)
    {
        int east = c.Plan.East;
        // One standard enamel box and a thumb-sized ceramic telltale.
        // Keep the terminals just inside the shelter of the rain roof.
        int contact = c.Plan.Form.Urban switch { "cistern" => 19, "teahouse" => -52, _ => -22 };
        c.Box(contact - 4, 14, -56, contact + 5, 26, -50, Ink);
        c.Box(contact - 3, 15, -57, contact + 4, 25, -55, Boiler);
        c.Box(contact - 2, 21, -58, contact + 3, 24, -56, Biscuit);
        c.Box(contact - 1, 22, -59, contact + 2, 23, -57, Signal);
        for (int i = 0; i < 3; i++) c.Box(contact - 2, 16 + i * 2, -58, contact + 3, 17 + i * 2, -56, Ink);
        c.Box(contact, 24, -54, contact + 2, 41, -52, Boiler);
        c.Box(contact - 1, 32, -55, contact + 3, 34, -51, Biscuit);

        switch (c.Plan.Form.Urban)
        {
            case "silk":
                Signboard(c, -47, Dye, ClothSign);
                // Bolts stacked at the counter. The warp runs down behind
                // a shuttle on the other side of the walk-through.
                for (int i = 0; i < 4; i++)
                {
                    uint col = i switch { 0 => Lacquer, 1 => Paper, 2 => Dye, _ => Reed };
                    c.Box(-47 + i % 2, 14 + i * 2, -56, -29 + i % 2, 16 + i * 2, -45, col);
                    c.Box(-42 + i % 2, 14 + i * 2, -57, -40 + i % 2, 16 + i * 2, -45, Biscuit);
                }
                int loom = 34 + east / 2;
                foreach (int x in (int[])[loom - 15, loom + 15]) c.Box(x - 1, 14, -55, x + 2, 37, -48, Elm);
                c.Box(loom - 16, 34, -53, loom + 17, 37, -50, BrassEdge);
                c.Box(loom - 16, 14, -56, loom + 17, 17, -51, Ink);
                for (int i = -13; i <= 13; i++)
                {
                    c.Set(loom + i, 35, -54, Dye);
                    c.Box(loom + i, 21, -51, loom + i + 1, 35, -50, i % 4 == 0 ? Paper : Dye);
                }
                c.Box(loom - 13, 13, -57, loom + 14, 22, -53, Dye);
                c.Box(loom - 13, 12, -60, loom + 14, 15, -54, Dye);
                for (int i = 0; i < 9; i++)
                    for (int x = -13; x <= 13; x++)
                    {
                        int diamond = Math.Abs((x + 15) % 6 - 3) + Math.Abs(i - 4);
                        c.Set(loom + x, 5 + i, -60, i == 1 || diamond == 2 ? Biscuit : Dye);
                    }
                break;
            case "post":
                Signboard(c, 47 + east, Ink, LetterSign);
                c.Box(-52, 14, -52, -27, 33, -42, Ink);
                for (int row = 0; row < 4; row++)
                    for (int i = 0; i < 4; i++)
                    {
                        int x = -51 + 6 * i, y = 15 + 4 * row;
                        c.Box(x, y, -53, x + 5, y + 3, -49, Elm);
                        c.Box(x + 2, y + 1, -54, x + 4, y + 2, -52, BrassEdge);
                        if ((row + 2 * i) % 4 == 1) c.Box(x, y + 2, -56, x + 5, y + 3, -52, Paper);
                    }
                for (int i = 0; i < 3; i++)
                {
                    int x = 21 + 9 * i;
                    Parcel(c, x, 14, -55, 7 + i % 2, 6 + 3 * i);
                }
                break;
            case "cistern":
                Signboard(c, -46, Boiler, WaterSign);
                // Draw-off spouts and a common stone trough.
                c.Box(-51, 8, -60, -23, 15, -46, RiverBrick);
                c.Box(-50, 15, -59, -24, 16, -48, GaugeWater);
                c.HollowBox(-51, 14, -60, -23, 18, -46, 2, Bluestone);
                for (int x = -46; x <= -27; x += 9)
                {
                    c.Box(x - 1, 17, -48, x + 2, 27, -44, Boiler);
                    c.Box(x - 1, 24, -55, x + 2, 27, -45, BrassEdge);
                    c.Box(x - 1, 22, -55, x + 2, 25, -52, Boiler);
                    c.Box(x, 27, -51, x + 1, 30, -50, Ink);
                    c.Box(x - 2, 29, -51, x + 3, 30, -50, Lacquer);
                }
                break;
            case "teahouse":
                Signboard(c, 47 + east, Lacquer, TeaSign);
                // Shutter rail, tea tins, brazier and two cups.
                for (int i = 0; i < 4; i++)
                {
                    int x = 20 + i * 7, y = 21 + i % 3;
                    c.Box(x, 14, -54, x + 6, y, -47, i % 2 == 0 ? Dye : Elm);
                    c.Box(x + 1, 16, -55, x + 5, 20, -53, Paper);
                    c.Box(x, y, -54, x + 6, y + 1, -47, BrassEdge);
                }
                c.Box(-49, 14, -56, -36, 17, -44, Boiler);
                c.Box(-48, 17, -55, -37, 18, -45, BrassEdge);
                c.Box(-46, 17, -56, -39, 18, -55, Signal);
                c.Box(-35, 14, -57, -21, 15, -49, Elm);
                c.Box(-34, 14, -58, -22, 15, -54, Timber);
                break;
        }
    }

    private static void Parcel(CubeCanvas c, int x, int y, int z, int w, int h)
    {
        c.Box(x, y, z, x + w, y + h, z + 7, Reed);
        c.Box(x + w / 2, y, z - 1, x + w / 2 + 1, y + h + 1, z + 7, Elm);
        c.Box(x, y + h / 2, z - 1, x + w, y + h / 2 + 1, z + 7, Elm);
        c.Box(x + 1, y + h - 3, z - 1, x + 3, y + h - 1, z, Paper);
    }

    // The route is a level pair of bus bars. The sealed carrier clears
    // the roof and slides between the two square terminal openings.
    private static void DeliveryLine(CubeCanvas c, int right)
    {
        int a = West + 11, b = right - 11;
        foreach (int x in (int[])[a, b])
        {
            c.Box(x - 4, 43, -61, x + 5, 72, -51, Boiler);
            c.Box(x - 5, 58, -55, x + 6, 64, -41, Ink);
            c.Box(x - 9, 57, -64, x + 10, 74, -50, Boiler);
            c.Box(x - 9, 56, -65, x + 10, 59, -49, Ink);
            c.Box(x - 10, 73, -65, x + 11, 75, -49, Ink);
            c.Box(x - 7, 60, -65, x + 8, 72, -63, Biscuit);
            c.Box(x - 6, 61, -66, x + 7, 71, -64, Ink);
            for (int y = 62; y < 71; y += 2) c.Box(x - 5, y, -66, x + 6, y + 1, -64, Boiler);
            c.Box(x - 2, 58, -66, x + 3, 60, -64, Signal);
            foreach (int y in (int[])[77, 80]) c.Box(x - 2, y, -60, x + 3, y + 2, -55, Biscuit);
            c.Box(x - 1, 74, -59, x + 2, 84, -56, Ink);
        }
        c.Box(a, 69, -60, b + 1, 71, -58, Ink);
        c.Box(a, 61, -60, b + 1, 63, -58, Boiler);
        c.Box(a, 82, -58, b + 1, 83, -57, Ink);
        for (int x = a + 16; x < b - 7; x += 16)
        {
            c.Box(x, 69, -59, x + 2, 71, -42, Boiler);
            c.Box(x, 68, -61, x + 2, 72, -58, BrassEdge);
        }
    }

    private static void WaterTank(CubeCanvas c, int right, int back)
    {
        var face = new QuayFace(c, ShopFront, false, -1);
        Screen(face, West + 7, 54, right - 6, 65, 7, false);
        c.Box(West - 4, 70, -48, right + 5, 74, back + 6, Ink);
        c.Box(West - 3, 74, -47, right + 4, 76, back + 5, TileRoll);
        c.HollowBox(West, 76, -44, right + 1, 81, back + 1, 3, Limewash);
        c.HollowBox(West - 1, 80, -45, right + 2, 82, back + 2, 5, TilePan);

        // Set the covered tank off-centre. Its bolted panels measure the
        // bays in the same way as the timber screens below.
        var tank = c.Shift(11 + c.Plan.East / 2, c.Plan.Rear / 2);
        foreach (int x in (int[])[-27, 27])
            foreach (int z in (int[])[-23, 23])
            {
                tank.Box(x - 3, 75, z - 3, x + 4, 99, z + 4, Boiler);
                tank.Box(x - 4, 75, z - 4, x + 5, 79, z + 5, RiverBrick);
                for (int i = 0; i < 11; i++)
                {
                    int u = x - Math.Sign(x) * i;
                    tank.Box(u - 1, 81 + i, z - 1, u + 2, 83 + i, z + 2, Ink);
                }
            }
        tank.Box(-34, 92, -29, 35, 97, 30, Ink);
        tank.HollowBox(-32, 97, -27, 33, 132, 28, 3, Boiler);
        for (int i = -32; i <= 32; i += 16)
        {
            foreach (int side in (int[])[-27, 27])
                tank.Box(i - 1, 96, side - 2, i + 2, 132, side + 3, Ink);
            for (int y = 100; y < 132; y += 7) tank.Set(i, y, -30, Biscuit);
        }
        for (int z = -27; z <= 27; z += 18)
            foreach (int side in (int[])[-32, 32])
                tank.Box(side - 2, 96, z - 1, side + 3, 132, z + 2, Ink);
        tank.HollowBox(-34, 112, -30, 35, 115, 31, 4, Ink);
        tank.HollowBox(-34, 126, -30, 35, 129, 31, 4, Biscuit);
        tank.Box(-36, 131, -32, 37, 134, 33, Ink);
        tank.Box(-34, 134, -30, 35, 135, 31, TileRoll);
        for (int i = -32; i <= 32; i += 8) tank.Box(i, 134, -30, i + 1, 136, 31, Boiler);
        tank.Box(-15, 135, -10, 14, 138, 10, Boiler);
        tank.Box(-13, 138, -8, 12, 139, 8, Ink);
        // Enamel depth board on the tank and a dark sight glass.
        tank.Box(-28, 97, -31, -20, 128, -26, Biscuit);
        tank.Box(-26, 98, -32, -23, 126, -31, Ink);
        tank.Box(-26, 98, -32, -23, 116, -31, GaugeWater);
        tank.Box(-26, 115, -33, -23, 117, -31, Paper);
        for (int y = 99; y < 127; y += 4) tank.Box(-23, y, -32, -21, y + 1, -30, Ink);
        // Short service ladder with two returns over the coping.
        foreach (int x in (int[])[-44, -36])
        {
            tank.Box(x, 75, -14, x + 2, 141, -12, Boiler);
            tank.Box(x, 138, -14, -28, 140, -12, Boiler);
            foreach (int y in (int[])[98, 118]) tank.Box(x, y, -14, -30, y + 1, -12, Boiler);
        }
        for (int y = 80; y < 139; y += 5) tank.Box(-44, y, -14, -35, y + 1, -12, Ink);

        int lift = 34 + c.Plan.East / 2;
        foreach (int s in (int[])[-1, 1])
        {
            int u = lift + s * 9;
            c.Box(u - 1, 14, -62, u + 2, 108, -58, Ink);
            c.Box(u, 14, -63, u + 1, 108, -61, Biscuit);
            foreach (int y in (int[])[22, 47, 74, 99]) c.Box(u - 2, y, -64, u + 3, y + 3, -56, Boiler);
        }
        c.Box(lift - 12, 12, -64, lift + 13, 22, -44, Boiler);
        c.Box(lift - 10, 13, -65, lift + 11, 21, -64, Ink);
        c.Box(lift - 9, 14, -66, lift + 10, 20, -65, Boiler);
        c.Box(lift - 6, 16, -67, lift - 1, 18, -66, Biscuit);
        for (int x = lift + 3; x < lift + 9; x += 2) c.Box(x, 15, -67, x + 1, 19, -66, Ink);
        c.Box(lift - 11, 21, -63, lift + 12, 24, -48, Ink);
        c.Box(lift - 7, 23, -62, lift + 8, 24, -51, GaugeWater);
        c.Box(lift - 11, 95, -64, lift + 12, 108, -47, Boiler);
        c.Box(lift - 6, 97, -58, lift + 7, 105, -16, Ink);
        c.Box(lift - 8, 98, -65, lift + 9, 105, -63, Biscuit);
        c.Box(lift - 6, 100, -66, lift + 7, 103, -64, Ink);
        // Cut the receiving well through the rain roof.
        c.Box(lift - 7, 36, -64, lift + 8, 54, -48, 0);
    }

    // Cloth, letter, water, tea. Paint the signs from the street towards
    // the wall, where increasing world X reads to the viewer's left.
    private static readonly string[] ClothSign = [
        "....#......","....#......","###########","...#.......","..#..#.....",
        ".#...#.....","##########.","..#..#...#.","..#..#...#.","..#..#...#.","..#..#..##.",".....#....."];
    private static readonly string[] LetterSign = [
        "..#...#....","..#....#...",".#..#######",".#.........","##...#####.",
        ".#.........",".#...#####.",".#.........",".#..######.",".#..#....#.",".#..#....#.",".#..######."];
    private static readonly string[] WaterSign = [
        ".....#.....",".....#.....",".....#....#",".....#...#.","####.#..#..",
        "...#.#.#...","...#.##....","..#..#.#...","..#..#..#..",".#...#...#.","#....#....#","...###....."];
    private static readonly string[] TeaSign = [
        "..#.....#..","###########","..#..#..#..","....#.#....","...#...#...",
        ".##..#..##.","#....#....#","..#######..",".....#.....","..#..#..#..",".#...#...#.",".....#....."];

    private static void Signboard(CubeCanvas c, int x, uint field, string[] sign)
    {
        c.Box(x - 8, 16, -64, x + 9, 38, -61, Ink);
        c.Box(x - 7, 17, -65, x + 8, 37, -63, field);
        for (int j = 0; j < sign.Length; j++)
            for (int i = 0; i < sign[j].Length; i++)
                if (sign[j][i] == '#') c.Set(x + 5 - i, 34 - j, -65, Biscuit);
        foreach (int u in (int[])[x - 5, x + 5]) c.Box(u, 37, -64, u + 1, 43, -62, BrassEdge);
        c.Box(x - 6, 19, -65, x - 3, 22, -64, Lacquer);
        c.Box(x - 6, 18, -65, x + 7, 19, -64, BrassEdge);
    }
}
