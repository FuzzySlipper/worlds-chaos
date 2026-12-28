using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Leave the aisle, desk and window seat where the household expects
    // them. The screen rails, stove and work surfaces use the shop palette.
    private static void FitCanalRoom(CubeCanvas c)
    {
        var p = c.Plan;
        int rear = p.Rear, right = 48 + p.East;
        var wall = c.Shift(0, rear);
        var desk = c.Shift(p.DeskX, p.DeskZ);
        foreach (int x in (int[])[-24, p.EastWindow])
        {
            foreach (int sign in (int[])[-1, 1])
            {
                int u = x + sign * 11;
                wall.Box(u - 1, 2, 35, u + 1, 39, 37, Elm);
                wall.Box(u - 1, 10, 34, u + 1, 12, 36, Ink);
                wall.Box(u - 1, 31, 34, u + 1, 33, 37, Ink);
                wall.Box(u - 1, 34, 34, u + 1, 36, 36, BrassEdge);
            }
            // Lattice transoms over the opening, reed blinds left partway down.
            wall.Box(x - 9, 29, 35, x + 10, 37, 37, Paper);
            for (int z = x - 9; z <= x + 9; z += 3) wall.Box(z, 29, 34, z + 1, 37, 35, Elm);
            foreach (int y in (int[])[29, 33, 36]) wall.Box(x - 10, y, 34, x + 11, y + 1, 36, Elm);
            if (!p.Household.Curtains && x > 0)
            {
                for (int y = 23; y <= 29; y++) wall.Box(x - 9, y, 34, x + 10, y + 1, 36, y % 2 == 0 ? Reed : Timber);
                foreach (int u in (int[])[x - 6, x + 6]) wall.Box(u, 23, 33, u + 1, 30, 34, Elm);
            }
        }
        wall.Box(-49, 36, 34, right, 39, 37, Elm);
        wall.Box(-49, 12, 35, right, 13, 37, Ink);
        wall.Box(p.DeskX - 7, 31, 34, p.DeskX + 5, 32, 37, Elm);
        wall.Box(p.DeskX - 7, 13, 34, p.DeskX + 5, 14, 37, Elm);
        wall.Box(-38, 9, 26, -12, 10, 34, Dye);
        wall.Box(-37, 10, 28, -30, 12, 34, Reed);

        // Box lamp on two drops. It remains clear of the reach to the desk.
        desk.Box(-2, 40, 10, 14, 42, 14, Elm);
        foreach (int x in (int[])[0, 11]) desk.Box(x, 35, 11, x + 1, 41, 12, Ink);
        desk.Box(-2, 35, 9, 14, 36, 15, Boiler);
        desk.Box(-1, 32, 10, 13, 35, 14, Paper);
        desk.Box(-2, 31, 9, 14, 32, 15, Ink);
        foreach (int x in (int[])[-1, 3, 8, 12]) desk.Box(x, 31, 9, x + 1, 36, 10, Boiler);
        desk.Box(5, 31, 10, 8, 32, 14, Signal);

        // A cast stove face with the coals visible through vertical ribs.
        c.Box(-41, 4, -1, -39, 6, 17, Boiler);
        c.Box(-41, 15, -1, -39, 19, 17, Boiler);
        for (int z = 0; z <= 16; z += 3) c.Box(-40, 6, z, -39, 16, z + 1, Ink);
        c.Box(-40, 17, 2, -39, 18, 14, BrassEdge);
        c.Box(-41, 21, -4, -37, 24, 21, Ink);
        c.Box(-43, 29, -1, -42, 40, 17, Elm);
        desk.Box(-8, 13, 5, 22, 14, 23, Elm);
        desk.Box(-8, 13, 5, 22, 14, 6, Ink);
        switch (p.Household.Trade)
        {
            case "weaver":
                for (int i = 0; i < 3; i++)
                {
                    desk.Box(-6 + i, 14 + i * 2, 7, 5 + i, 16 + i * 2, 15, i == 1 ? Paper : Dye);
                    desk.Box(-3 + i, 14 + i * 2, 6, -2 + i, 16 + i * 2, 15, Reed);
                }
                break;
            case "postmaster":
                Parcel(desk, 12, 14, 14, 8, 5);
                desk.Box(-5, 14, 9, 6, 15, 15, Ink);
                desk.Box(12, 14, 7, 14, 17, 9, Lacquer);
                desk.Box(12, 17, 7, 14, 18, 9, BrassEdge);
                break;
            case "waterkeeper":
                // Sample case and a marked sight glass.
                desk.Box(12, 14, 14, 20, 21, 21, Boiler);
                desk.Box(13, 15, 13, 19, 20, 14, Biscuit);
                desk.Box(14, 16, 12, 18, 19, 13, Ink);
                desk.Set(15, 17, 11, Signal);
                desk.Box(12, 21, 14, 20, 22, 21, Ink);
                break;
            case "tea merchant":
                desk.Box(-5, 14, 7, 16, 15, 17, Ink);
                desk.Box(-4, 14, 8, 15, 15, 16, Reed);
                desk.Box(17, 14, 14, 21, 20, 19, Lacquer);
                desk.Box(17, 20, 14, 21, 21, 19, BrassEdge);
                break;
        }
    }
}
