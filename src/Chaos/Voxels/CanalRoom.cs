using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private sealed class CanalRoom(CubeCanvas c, ShopPartition wall)
    {
        // The valley collides with the individual cells. Record the footprint
        // too for the freestanding shop and the four-shop latch study.
        private void Solid(int x, int z, int u, int v, int top) =>
            c.RoomBounds.Add((new(x, 2, z), new(u, top, v)));

        internal void Furnish()
        {
            CanalTrim(c);
            Solid(-50, -6, -37, 22, 41);
            Division();
            switch (c.Plan.RoomLayout)
            {
                case "teahouse": Tea(); break;
                case "post": Letters(); break;
                case "silk": Silk(); break;
                case "cistern": Water(); break;
            }
        }

        // Draw both orientations from the public side. Depth zero is the
        // front face. The room labels and the walk study use the same cut.
        private void Panel(int left, int y, int depth, int right, int top, int end, uint slot)
        {
            if (wall.Spine) c.Box(wall.At + depth, y, left, wall.At + end, top, right, slot);
            else c.Box(left, y, wall.At + depth, right, top, wall.At + end, slot);
        }

        private void Division()
        {
            int lo = wall.Spine ? -36 : -39;
            int hi = wall.Spine ? 37 + c.Plan.Rear : 49 + c.Plan.East;
            void Wing(int a, int b)
            {
                if (wall.Spine) Solid(wall.At, a, wall.Back, b, 42);
                else Solid(a, wall.At, b, wall.Back, 42);
                Panel(a, 2, 1, b, 42, 3, Room.Lime);
                Panel(a, 2, 0, b, 12, 4, Room.Green);
                Panel(a, 2, 0, b, 4, 4, Ink);
                Panel(a, 11, 0, b, 13, 4, Elm);
                for (int i = a + 2; i < b; i += 9)
                    Panel(i, 4, 0, i + 1, 11, 4, Room.Inset);
            }
            Wing(lo, wall.Start);
            Wing(wall.End, hi);
            Panel(lo, 36, 0, hi, 42, 4, Elm);
            Panel(lo, 36, -1, hi, 37, 5, Ink);
            Panel(lo, 38, 0, hi, 39, 4, Reed);
            foreach (int i in (int[])[lo, hi - 3, wall.Start - 3, wall.End])
            {
                Panel(i, 2, 0, i + 3, 37, 4, Elm);
                Panel(i, 3, 0, i + 3, 6, 4, Ink);
                Panel(i, 32, 0, i + 3, 33, 4, BrassEdge);
            }
            Panel(wall.Start, 33, 0, wall.End, 36, 4, Ink);
        }

        private void Lattice(int a, int b, uint pane)
        {
            Panel(a, 13, 0, b, 36, 4, Elm);
            Panel(a + 1, 15, 0, b - 1, 34, 4, 0);
            Panel(a + 1, 15, 2, b - 1, 34, 3, pane);
            for (int i = a + 4; i < b - 1; i += 6)
                Panel(i, 15, 1, i + 1, 34, 3, Elm);
            foreach (int y in (int[])[18, 30])
                Panel(a, y, 1, b, y + 1, 3, Elm);
        }

        private void Lamp(int x, int z)
        {
            c.Box(x - 1, 36, z - 1, x + 1, 42, z + 1, Ink);
            c.Box(x - 4, 31, z - 4, x + 4, 36, z + 4, Paper);
            foreach (int y in (int[])[30, 36])
                c.Box(x - 5, y, z - 5, x + 5, y + 1, z + 5, Boiler);
            foreach (int dx in (int[])[-4, 3])
            foreach (int dz in (int[])[-4, 3])
                c.Box(x + dx, 31, z + dz, x + dx + 1, 36, z + dz + 1, Elm);
            c.Box(x - 2, 30, z - 2, x + 2, 31, z + 2, Signal);
        }

        private void Table(int x, int z, int u, int v, int height, uint top = Room.Oak)
        {
            Solid(x, z, u, v, height);
            foreach (int a in (int[])[x + 1, u - 3])
            foreach (int b in (int[])[z + 1, v - 3])
                c.Box(a, 2, b, a + 2, height, b + 2, Elm);
            c.Box(x + 1, height - 3, z + 1, u - 1, height - 1, v - 1, Ink);
            c.Box(x, height - 1, z, u, height, v, top);
        }

        private void Tea()
        {
            // A moon gate with a flattened sill. The daylight beyond it
            // frames the tea service, with no step to catch a walking foot.
            for (int y = 2; y < 42; y++)
            {
                int Half(int radius) => (int)Math.Sqrt(Math.Max(0, radius * radius - (y - 19) * (y - 19)));
                int r = y < 19 ? Math.Max(10, Half(20)) : Half(20);
                int outer = Math.Max(13, Half(23));
                Panel(4 - outer, y, -1, 5 + outer, y + 1, 5, Elm);
                if (y < 40)
                {
                    Panel(3 - r, y, -1, 6 + r, y + 1, 5, Room.Green);
                    Panel(4 - r, y, -1, 5 + r, y + 1, 5, 0);
                }
            }
            Lattice(-35, -21, Paper);
            Lattice(29, 49, Paper);
            Lamp(39, -18);
            Lamp(-23, 20);
            // A standing counter facing the street, with a bank of tea tins.
            Table(20, -13, 48, -3, 16, Room.Walnut);
            c.Box(16, 3, -12, 46, 14, -4, Room.Green);
            for (int x = 21; x <= 42; x += 7)
            {
                c.Box(x, 16, -10, x + 4, 21, -6, x == 28 ? Lacquer : Ink);
                c.Box(x, 21, -10, x + 4, 22, -6, BrassEdge);
                c.Box(x + 1, 17, -11, x + 3, 20, -10, Paper);
            }
            Table(-44, -32, -17, -23, 9, Reed);
            Table(-39, 33, 41, 41, 9, Reed);
            foreach (int x in (int[])[-31, -15, 13, 29])
                c.Box(x - 5, 9, 33, x + 5, 11, 40, x < 0 ? Room.Indigo : Room.Madder);
            Table(-32, 17, -12, 27, 10);
            Table(11, 13, 31, 21, 10);
            Table(44, 10, 54, 36, 14);
        }

        private void Letters()
        {
            // The wall is also the sorting hatch. Parcels can pass through
            // the broad side. Only letters fit between the brass uprights.
            Panel(-4, 14, 0, 33, 32, 4, 0);
            foreach (int x in (int[])[-5, 15, 32])
                Panel(x, 13, 0, x + 2, 34, 4, Elm);
            for (int x = 20; x < 32; x += 4) Panel(x, 22, 1, x + 1, 32, 3, BrassEdge);
            Panel(17, 21, 1, 32, 22, 3, BrassEdge);
            Panel(-6, 31, -1, 35, 34, 5, Ink);
            for (int x = -3; x < 33; x += 6)
                Panel(x, 32, -1, x + 3, 33, 0, x == 9 ? Signal : Reed);
            Table(-5, 12, 36, 30, 16);
            Parcel(c, 25, 16, 13, 9, 6);
            Table(37, -32, 47, -8, 10, Reed);
            Table(-46, -33, -19, -19, 15);
            Lamp(-31, -22);
            Lamp(11, 39);
            // Stacked pigeonholes, letter bundles and vermilion seals.
            Solid(38, 26, 49, 57, 36);
            c.Box(40, 2, 26, 49, 36, 57, Elm);
            for (int y = 6; y < 35; y += 5)
            for (int z = 27; z < 55; z += 6)
            {
                c.Box(39, y, z, 41, y + 4, z + 5, Room.Inset);
                c.Box(39, y - 1, z + 1, 40, y, z + 4, Reed);
                int count = (y + 3 * z) % 4;
                if (count == 0) continue;
                c.Box(38, y, z, 40, y + count, z + 4, Paper);
                c.Set(37, y, z + 1, Lacquer);
            }
            Table(-46, 45, 6, 56, 14, Room.Green);
            for (int i = 0; i < 3; i++) Parcel(c, -42 + i * 12, 14, 47, 10, i == 1 ? 5 : 8);
        }

        private void Silk()
        {
            Lattice(17, 46, 0);
            Lattice(-32, -17, Paper);
            Lamp(-20, 27);
            Lamp(39, -17);
            Table(-42, -33, -14, -24, 9, Reed);
            Table(-35, 28, 9, 43, 14);
            for (int i = 0; i < 4; i++)
            {
                int y = 14 + 2 * i;
                c.Box(-20 + i, y, 32, -5 + i, y + 2, 41, i % 2 == 0 ? Dye : Paper);
                c.Box(-15 + i, y, 32, -14 + i, y + 2, 41, Reed);
            }
            // Hang sample lengths from a rail above the bolt table.
            c.Box(-36, 35, 45, 11, 37, 47, Elm);
            foreach (int x in (int[])[-33, 6]) c.Box(x, 36, 45, x + 1, 42, 47, Ink);
            for (int i = 0; i < 4; i++)
            {
                int x = -34 + i * 11;
                c.Box(x, 19 + i % 3 * 3, 44, x + 9, 36, 46, i switch { 1 => Lacquer, 2 => Reed, _ => Dye });
                c.Box(x, 20 + i % 3 * 3, 44, x + 9, 21 + i % 3 * 3, 46, Paper);
            }
            // A tall loom. Follow the warp over both rollers to the woven
            // cloth, with narrow selvedges repeated on the finished bolts.
            Solid(23, 20, 60, 46, 34);
            foreach (int x in (int[])[24, 57])
            {
                c.Box(x, 2, 21, x + 3, 34, 24, Elm);
                c.Box(x, 2, 42, x + 3, 26, 45, Elm);
                c.Box(x, 12, 20, x + 3, 15, 46, Ink);
                c.Box(x, 29, 21, x + 3, 31, 24, BrassEdge);
            }
            c.Box(23, 30, 21, 61, 33, 24, Elm);
            c.Box(23, 15, 41, 61, 18, 44, Room.Oak);
            c.Box(23, 12, 20, 61, 15, 23, Room.Oak);
            for (int x = 27; x < 57; x++)
            {
                uint thread = x % 7 == 0 ? Reed : x % 2 == 0 ? Paper : Dye;
                c.Box(x, 15, 22, x + 1, 31, 23, thread);
                c.Box(x, 15, 23, x + 1, 16, 42, thread);
                c.Box(x, 7, 20, x + 1, 16, 21, x is 29 or 54 ? Reed : Dye);
            }
            c.Box(26, 19, 21, 58, 21, 22, Elm);
            c.Box(28, 16, 20, 39, 18, 22, Lacquer);
            Table(25, -32, 60, -21, 14);
            for (int i = 0; i < 5; i++) c.Box(27 + i * 6, 14, -30, 32 + i * 6, 21, -23, i % 2 == 0 ? Dye : Paper);
        }

        private void Water()
        {
            Lattice(-32, -1, ClearGlass);
            Lamp(-24, -24);
            Lamp(30, 21);
            Table(-42, -32, -14, -18, 15);
            Table(-35, 31, 0, 41, 9, Reed);
            // The clerk sees the levels through the glazed wall. The brass
            // scale is inside the wet room, between two cast-iron returns.
            Solid(35, -32, 49, 29, 41);
            c.Box(35, 2, -33, 49, 29, 28, Boiler);
            for (int z = -26; z <= 14; z += 20)
            {
                c.Box(38, 29, z + 3, 43, 42, z + 8, Ink);
                c.Box(37, 32, z + 2, 44, 34, z + 9, BrassEdge);
                c.Box(34, 5, z, 36, 26, z + 12, Room.Green);
                c.Box(33, 6, z + 1, 34, 25, z + 11, Ink);
                int level = z == -6 ? 12 : 17;
                c.Box(32, 7, z + 2, 33, level, z + 5, GaugeWater);
                c.Box(32, level, z + 2, 33, level + 1, z + 5, Signal);
                for (int y = 7; y <= 23; y += 2)
                    c.Box(32, y, z + 7, 33, y + 1, z + (y % 4 == 3 ? 10 : 9), BrassEdge);
            }
            for (int x = 13; x < 48; x++)
            for (int z = -35; z < 43; z++)
                c.Set(x, 1, z, x % 8 == 0 || z % 8 == 0 ? Ink : Room.Slate);
            Table(18, 31, 44, 41, 14, Room.Green);
        }
    }

    private static void CanalTrim(CubeCanvas c)
    {
        var p = c.Plan;
        int rear = p.Rear, right = 48 + p.East;
        var wall = c.Shift(0, rear);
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
        // A cast stove face with the coals visible through vertical ribs.
        c.Box(-41, 4, -1, -39, 6, 17, Boiler);
        c.Box(-41, 15, -1, -39, 19, 17, Boiler);
        for (int z = 0; z <= 16; z += 3) c.Box(-40, 6, z, -39, 16, z + 1, Ink);
        c.Box(-40, 17, 2, -39, 18, 14, BrassEdge);
        c.Box(-41, 21, -4, -37, 24, 21, Ink);
        c.Box(-43, 29, -1, -42, 40, 17, Elm);
    }

    private static void FitCanalRoom(CubeCanvas c)
    {
        CanalTrim(c);
        var p = c.Plan;
        var wall = c.Shift(0, p.Rear);
        var desk = c.Shift(p.DeskX, p.DeskZ);
        wall.Box(p.DeskX - 7, 31, 34, p.DeskX + 5, 32, 37, Elm);
        wall.Box(p.DeskX - 7, 13, 34, p.DeskX + 5, 14, 37, Elm);
        wall.Box(-38, 9, 26, -12, 10, 34, Dye);
        wall.Box(-37, 10, 28, -30, 12, 34, Reed);

        // Suspended work light.
        desk.Box(-2, 40, 10, 14, 42, 14, Elm);
        foreach (int x in (int[])[0, 11]) desk.Box(x, 35, 11, x + 1, 41, 12, Ink);
        desk.Box(-2, 35, 9, 14, 36, 15, Boiler);
        desk.Box(-1, 32, 10, 13, 35, 14, Paper);
        desk.Box(-2, 31, 9, 14, 32, 15, Ink);
        foreach (int x in (int[])[-1, 3, 8, 12]) desk.Box(x, 31, 9, x + 1, 36, 10, Boiler);
        desk.Box(5, 31, 10, 8, 32, 14, Signal);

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
