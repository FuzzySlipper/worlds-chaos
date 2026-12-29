using static Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // The mapmaker's room. The finished floor is at 2. Keep the aisle from
    // the front door (x -11..7, z -37) clear of its inward swing.
    private static void BuildRoom(CubeCanvas c)
    {
        var plan = c.Plan;
        int east = plan.East, rear = plan.Rear;
        var desk = c.Shift(plan.DeskX, plan.DeskZ);
        var seat = c.Shift(0, rear);
        c.Box(-51, 0, -37, 50 + east, 2, 38 + rear, Floor);
        c.Box(-53, 42, -39, 52 + east, 45, 40 + rear, Oak);
        // The inner arc is in the shadow of the loft. Change the finish
        // on the room side of those stones only.
        for (int z = -37; plan.Form.Turret && z < 0; z++)
        for (int x = 25 + east; x < 50 + east; x++)
        for (int y = 2; y < 42; y++)
        {
            uint slot = c.Get(x, y, z);
            if (slot is ChaosCottageSlot.Stone or ChaosCottageSlot.StoneQuoin
                or ChaosCottageSlot.StoneDark or ChaosCottageSlot.StoneMoss)
                c.Set(x, y, z, Fieldstone);
        }
        foreach (int x in (int[])[-50, -37, -11, 5, 31, 46, .. Enumerable.Range(1, plan.Form.EastBays).Select(i => 46 + 8 * i)])
        {
            c.Box(x, 39, -38, x + 3, 43, 39 + rear, Joist);
            for (int i = 0; i < 5; i++)
            {
                c.Box(x, 35 + i, 34 + rear - i, x + 3, 37 + i, 37 + rear - i, Walnut);
                c.Box(x, 35 + i, -37 + i, x + 3, 37 + i, -34 + i, Walnut);
            }
        }

        // Limewash with a low, panelled timber dado. Leave the original
        // curved stone of the tower visible inside the front corner.
        WallRun(-51, 50 + east, 37 + rear, -1);
        WallRun(-51, -11, -37, 1);
        WallRun(8, (plan.Form.Turret ? 31 : 50) + east, -37, 1);
        foreach (int x in (int[])[-51, 49 + east])
        {
            int start = x > 0 && plan.Form.Turret ? -7 : -37;
            c.Box(x, 2, start, x + 1, 42, 38 + rear, Lime);
            c.Box(x, 2, start, x + 1, 12, 38 + rear, Walnut);
            int rail = x > 0 ? x - 1 : x + 1;
            c.Box(rail, 11, start, rail + 1, 12, 38 + rear, Joist);
            c.Box(rail, 2, start, rail + 1, 4, 38 + rear, Joist);
            c.Box(rail, 37, start, rail + 1, 42, 38 + rear, Frame);
        }
        foreach (int x in (int[])[-50, 47 + east])
            seat.Box(x, 2, 34, x + 2, 40, 37, Joist);
        c.Box(-14, 2, -37, -11, 37, -35, Joist);
        c.Box(8, 2, -37, 11, 37, -35, Joist);
        c.Box(-14, 36, -37, 11, 40, -35, Frame);

        Window(-24, 8, 29, rear: true);
        Window(plan.EastWindow, 8, 29, rear: true);
        Window(-34, 10, 31, rear: false);
        if (!plan.Form.Turret) Window(32 + east, 8, 29, rear: false);
        BuildChimneyBreast(c);
        if (plan.Household.Curtains) CurtainRods();
        if (plan.OrchardRoom)
        {
            new FurnishedRoom(c).Orchard();
            return;
        }
        if (plan.Porte)
        {
            new PorteRoom(c).Furnish();
            return;
        }
        if (plan.Partition is { } partition)
        {
            if (plan.Heights) new HeightsInterior(c, partition).Furnish();
            else new CanalRoom(c, partition).Furnish();
            return;
        }
        BuildDesk(desk);
        BuildSettle(seat);
        BuildDresser(c.Shift(east, plan.DeskZ));
        BuildCupboard(c);
        // A framed oil, cup hooks and curtain rods give the painted surfaces real edges.
        if (plan.Household.Means != "modest") c.Box(-43, 29, -1, -42, 40, 17, Frame);

        void CurtainRods()
        {
            foreach (int x in (int[])[-24, plan.EastWindow])
            {
                seat.Box(x - 13, 33, 34, x + 14, 34, 35, Frame);
                seat.Box(x - 11, 33, 35, x - 10, 34, 37, Frame);
                seat.Box(x + 11, 33, 35, x + 12, 34, 37, Frame);
                seat.Set(x - 14, 33, 34, Brass);
                seat.Set(x + 14, 33, 34, Brass);
            }
        }
        seat.Box(-5 + plan.DeskX, 29, 35, 1 + plan.DeskX, 30, 37, Walnut);
        if (plan.Household.Trade is "binder" or "mapmaker")
        {
            desk.Box(15, 14, 14, 21, 15, 19, Madder);
            desk.Box(14, 15, 14, 20, 16, 19, Indigo);
        }
        if (plan.Household.Trade == "binder")
        {
            desk.Box(-4, 14, 9, 6, 15, 16, Walnut);
            desk.Box(-3, 15, 9, 5, 16, 16, Linen);
            desk.Box(-4, 16, 9, 6, 17, 16, Madder);
        }
        c.Box(-49, 31, -24, -45, 32, -18, Madder);
        c.Box(-49, 32, -25, -45, 33, -18, Indigo);
        if (plan.HasVeranda || plan.Form.Urban is "warehouse" or "works" or "lodgings" or "station") WorkingRoom(c);
        if (plan.Household.Mosaic) TileStudy(c);
        if (plan.Household.CanalTrade) FitCanalRoom(c);
        if (plan.Household.HeightsTrade) FitHeightsRoom(c);
        if (plan.Household.CaravanTrade)
        {
            HangingRug(seat,plan.DeskX,29,33,12,15,Indigo);
            CaravanGoods(c,desk,Madder);
        }

        void WallRun(int left, int right, int z, int inward)
        {
            int lip = z + inward;
            c.Box(left, 2, z, right, 42, z + 1, Lime);
            c.Box(left, 2, z, right, 11, z + 1, Walnut);
            c.Box(left, 2, lip, right, 4, lip + 1, Joist);
            c.Box(left, 11, lip, right, 12, lip + 1, Oak);
            c.Box(left, 37, lip, right, 42, lip + 1, Joist);
            for (int x = left + 1; x < right; x += 9)
                c.Box(x, 4, lip, x + 1, 11, lip + 1, Joist);
        }

        void Window(int cx, int half, int top, bool rear)
        {
            int lo = cx - half, hi = cx + half + 1;
            int z = rear ? plan.BackWall - 6 : -37;
            c.Box(lo - 2, 13, z, hi + 2, top + 2, z + 2, Walnut);
            c.Box(lo - 3, top + 1, z - 1, hi + 3, top + 3, z + 2, Joist);
            c.Box(lo - 3, 13, z - 2, hi + 3, 14, z + 3, Oak);
            if (rear)
            {
                // Open the reveal through to the real meadow, glazed with clear panes
                // inside the wooden sash so the jambs have depth from both sides.
                seat.Box(lo, 15, 36, hi, top, 43, 0);
                seat.Box(lo, 15, 40, hi, top, 41, ChaosCottageSlot.ClearGlass);
                foreach (int x in (int[])[cx - 4, cx, cx + 4])
                    seat.Box(x, 15, 40, x + 1, top, 41, Frame);
                foreach (int y in (int[])[20, 25])
                    seat.Box(lo, y, 40, hi, y + 1, 41, Frame);
            }
            else
            {
                // Keep the warm panes to the porch. Remove the board behind them.
                c.Box(lo, 15, -38, hi, top, -35, 0);
                foreach (int x in (int[])[cx - 5, cx, cx + 5])
                    c.Box(x, 15, -38, x + 1, top, -37, Frame);
                foreach (int y in (int[])[20, 23, 26])
                    c.Box(lo, y, -38, hi, y + 1, -37, Frame);
            }
        }
    }

    private static void BuildChimneyBreast(CubeCanvas c)
    {
        c.Box(-51, 2, -7, -34, 3, 23, Slate);
        c.Box(-51, 3, -5, -40, 24, 21, Brick);
        c.Box(-49, 4, -1, -39, 19, 17, 0);
        c.Box(-50, 4, -1, -49, 19, 17, Soot);
        c.Box(-50, 3, -1, -39, 4, 17, Coal);
        for (int i = 0; i < 3; i++)
        {
            c.Box(-49, 16 + i, -1, -40, 17 + i, i, Brick);
            c.Box(-49, 16 + i, 16 - i, -40, 17 + i, 17, Brick);
            c.Box(-42, 18 + i, -5, -39 + i, 21 + i, -2, Walnut);
            c.Box(-42, 18 + i, 18, -39 + i, 21 + i, 21, Walnut);
        }
        c.Box(-50, 22, -6, -37, 24, 22, Joist);
        c.Box(-50, 24, -7, -36, 25, 23, Oak);
        c.Box(-51, 25, -4, -43, 43, 20, Lime);
        for (int i = 0; i < 4; i++)
            c.Box(-51, 25 + i, -5, -40 - i, 26 + i, 21, Lime);

        // Blackened dogs hold split billets above a broken bed of coals.
        for (int z = 1; z < 15; z++)
        for (int x = -48; x < -41; x++)
            c.Set(x, 4, z, Hash01(x, 4, z, 803) < .54f ? Ember : Coal);
        foreach (int z in (int[])[2, 13])
            c.Box(-48, 4, z, -40, 6, z + 1, Coal);
        c.Box(-47, 5, 1, -45, 7, 15, Walnut);
        c.Box(-44, 5, 0, -42, 7, 16, Frame);
        foreach (int z in (int[])[1, 2, 4, 8, 9, 13])
            c.Set(-43, 6, z, Ember);
        foreach (int z in (int[])[1, 14])
            c.Box(-41, 4, z, -40, 9, z + 1, Coal);
    }

    private static void BuildDesk(CubeCanvas c)
    {
        foreach (int x in (int[])[-6, 18])
        foreach (int z in (int[])[7, 19])
        {
            c.Box(x, 2, z, x + 2, 13, z + 2, Walnut);
            c.Box(x, 4, z, x + 2, 5, z + 2, Oak);
            c.Box(x, 9, z, x + 2, 10, z + 2, Oak);
        }
        c.Box(-6, 10, 7, 20, 13, 21, Walnut);
        c.Box(-7, 12, 6, 21, 13, 22, Frame);
        c.Box(-8, 13, 5, 22, 14, 23, Oak);
        foreach (int x in (int[])[-3, 8])
        {
            c.Box(x, 10, 6, x + 9, 12, 7, Oak);
            c.Set(x + 4, 11, 5, Brass);
        }

        // Ladder-back chair pulled clear of the work surface.
        foreach (int x in (int[])[11, 19])
        {
            c.Box(x, 2, -5, x + 1, 18, -4, Walnut);
            c.Box(x, 2, 3, x + 1, 9, 4, Walnut);
            c.Box(x, 4, -4, x + 1, 5, 3, Oak);
        }
        c.Box(11, 8, -5, 20, 9, 4, Walnut);
        c.Box(11, 9, -4, 20, 10, 4, Ochre);
        c.Box(11, 13, -5, 20, 14, -4, Oak);
        c.Box(11, 16, -5, 20, 18, -4, Oak);
    }

    private static void BuildSettle(CubeCanvas c)
    {
        c.Box(-39, 2, 27, -11, 8, 35, Joist);
        c.Box(-39, 8, 26, -11, 9, 35, Oak);
        c.Box(-39, 9, 34, -11, 13, 35, Walnut);
        foreach (int x in (int[])[-39, -12])
        {
            c.Box(x, 8, 27, x + 1, 13, 35, Walnut);
            c.Box(x, 13, 26, x + 1, 14, 35, Oak);
        }
        for (int x = -38; x < -12; x += 9)
            c.Box(x, 3, 26, x + 7, 7, 27, Walnut);
        c.Box(-38, 9, 27, -12, 10, 34, Indigo);
        c.Box(-37, 10, 28, -30, 12, 34, Madder);
    }

    private static void BuildDresser(CubeCanvas c)
    {
        // Painted two-door dresser against the east wall.
        c.Box(41, 2, 1, 49, 15, 33, Green);
        c.Box(40, 2, 0, 49, 4, 34, Inset);
        c.Box(40, 14, 0, 49, 15, 34, Oak);
        c.Box(48, 15, 1, 49, 35, 33, Inset);
        foreach (int z in (int[])[1, 16, 32])
            c.Box(43, 15, z, 49, 35, z + 1, Green);
        foreach (int y in (int[])[21, 28, 34])
            c.Box(43, y, 0, 49, y + 1, 34, Green);
        c.Box(42, 35, 0, 49, 36, 34, Walnut);
        foreach (int z in (int[])[3, 18])
        {
            c.Box(40, 5, z, 41, 12, z + 12, Green);
            c.Set(39, 10, z + 6, Brass);
        }
        for (int i = 0; i < 3; i++)
            Books(c, 44, 15 + i * 7, 18, 8 + i * 2);
        Books(c, 44, 22, 4, 8);
        c.Box(44, 29, 3, 48, 32, 12, Ochre);
        c.Box(44, 32, 6, 48, 33, 13, Madder);
    }

    private static void Books(CubeCanvas c, int x, int y, int z, int width)
    {
        uint[] cloth = [Madder, Indigo, Walnut, Green, Ochre, Frame, Walnut];
        for (int i = 0; i < width; i++)
        {
            int height = 3 + (int)(Hash01(x, i, y, 43) * 3);
            c.Box(x, y, z + i, x + 4, y + height, z + i + 1, cloth[(i + y) % cloth.Length]);
        }
    }

    private static void BuildCupboard(CubeCanvas c)
    {
        c.Box(-50, 2, -34, -42, 14, -9, Green);
        c.Box(-50, 2, -35, -41, 4, -8, Inset);
        c.Box(-50, 14, -35, -41, 15, -8, Oak);
        foreach (int z in (int[])[-33, -21])
        {
            c.Box(-42, 5, z, -41, 13, z + 10, Inset);
            c.Box(-41, 6, z + 1, -40, 12, z + 9, Green);
        }
        c.Box(-50, 30, -34, -44, 31, -9, Walnut);
        c.Box(-50, 26, -33, -48, 30, -32, Joist);
        c.Box(-50, 26, -12, -48, 30, -11, Joist);
        c.Box(-50, 28, -33, -48, 29, -11, Joist);
    }
}
