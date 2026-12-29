using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private sealed partial class FurnishedRoom
    {
        internal static int RailwayCeiling(string layout) => layout switch
        {
            "works" => 62, "warehouse" => 81, _ => 45
        };

        internal void Railway()
        {
            var plan = c.Plan;
            string layout = plan.RoomLayout!;
            bool shop = layout == "works", freight = layout == "warehouse";
            int ceiling = RailwayCeiling(layout);
            uint wall = freight || shop ? Room.Brick : Room.Lime;
            uint dado = layout switch
            {
                "station" => Room.Green, "lodgings" => Room.Madder, _ => Room.Slate
            };
            c.Box(-51, 0, -37, right + 1, 2, rear + 1, shop || layout == "station" ? Room.Paving : Room.Floor);
            if (!shop) c.Box(-51, ceiling - 2, -37, right + 1, ceiling, rear + 1, Room.Lime);
            for (int z = -31; z < rear; z += 18)
            {
                c.Box(-51, ceiling - 5, z, right + 1, ceiling - 2, z + 3, freight || shop ? CastIron : Room.Frame);
                if (shop || freight)
                    foreach (int x in (int[])[-51, right - 10])
                        for (int i = 0; i < 10; i++)
                        {
                            int y = ceiling - 15 + (x < 0 ? i : 9 - i);
                            c.Box(x + i, y, z, x + i + 1, y + 3, z + 3, CastIron);
                        }
            }
            void Lining(QuayFace side, int a, int b)
            {
                side.Box(a, 2, 0, b, ceiling - 2, 1, wall);
                side.Box(a, 2, 0, b, 12, 1, dado);
                side.Box(a, 11, 1, b, 12, 2, Room.Frame);
                side.Box(a, 2, 1, b, 4, 2, Room.Walnut);
                if (!shop && !freight)
                    for (int t = a + 2; t < b; t += 8)
                        side.Box(t, 4, 1, t + 1, 11, 2, Room.Frame);
            }
            var front = new QuayFace(c, -37, false, 1);
            Lining(front, -50, -11);
            Lining(front, 8, right);
            front.Box(-11, 33, 0, 8, ceiling - 2, 1, wall);
            foreach (int x in (int[])[-34, 32 + east])
                IronLight(front, x, shop ? 14 : 11, shop ? 48 : 33, shop ? 6 : 4);
            foreach (int x in (int[])[-51, right])
            {
                QuayFace side = new(c, x, true, x < 0 ? 1 : -1);
                Lining(side, -37, rear + 1);
                for (int j = 1; j <= 3; j++)
                {
                    int z = -42 + (plan.BackWall + 42) * j / 4;
                    IronLight(side, z, 9, shop ? 47 : 33, 4);
                    if (freight) IronLight(side, z, 9, 72, 4, 53);
                }
            }
            var end = new QuayFace(c, rear, false, -1);
            Lining(end, -50, right);
            foreach (int x in (int[])[-24, plan.EastWindow])
            {
                IronLight(end, x, 9, 29, 3);
                if (freight) IronLight(end, x, 10, 72, 4, 53);
            }

            Partition(plan.Partition!.Value, layout, ceiling);
            switch (layout)
            {
                case "station": Station(); break;
                case "warehouse": WeighHouse(); break;
                case "works": PressShop(); break;
                case "lodgings": LodgingsRoom(); break;
            }
        }

        // Reopen the deep brick reveals all the way to the iron on the
        // street. Each curved head follows the outside arch.
        private static void IronLight(QuayFace side, int mid, int r, int spring, int rise, int sill = 14)
        {
            side.Box(mid - r - 1, sill - 2, 0, mid + r + 2, sill, 3, Room.Frame);
            for (int i = -r + 1; i < r; i++)
            {
                int x = mid + i, top = spring + (int)Math.Round(rise * (1.0 - (double)(i*i)/(r*r))) - 1;
                side.Box(x, sill, -6, x + 1, top, 2, 0);
                side.Box(x, sill, -4, x + 1, top, -3, i % 5 == 0 ? CastIron : ClearGlass);
                for (int y = sill + 6; y < top; y += 6)
                    side.Box(x, y, -4, x + 1, y + 1, -3, CastIron);
                side.Box(x, top, 0, x + 1, top + 1, 2, Room.Walnut);
            }
        }

        private void Partition(Buildings.ShopPartition wall, string layout, int ceiling)
        {
            var face = new QuayFace(c, wall.At, wall.Spine, 1);
            int start = wall.Spine ? -36 : -50, end = wall.Spine ? rear : right;
            int lintel = layout == "warehouse" ? 48 : 34;
            foreach (var (a, b) in ((int, int)[])[(start, wall.Start), (wall.End, end)])
            {
                if (wall.Spine) Bound(wall.At, a, wall.Back, b, lintel);
                else Bound(a, wall.At, b, wall.Back, lintel);
                if (layout == "warehouse")
                {
                    face.Box(a, 2, 0, b, lintel, 4, Room.Brick);
                    face.Box(a, 2, -1, b, 9, 5, Room.Slate);
                }
                else if (layout == "lodgings" || (layout == "station" && a < 0))
                {
                    face.Box(a, 2, 0, b, lintel, 4, Room.Lime);
                    face.Box(a, 2, 0, b, 12, 4, Room.Walnut);
                    face.Box(a, 11, -1, b, 12, 5, Room.Oak);
                }
                else
                {
                    // A ticket grille on the public side. The tool office
                    // looks through a taller version onto the press floor.
                    face.Box(a, 2, 0, b, 17, 4, Room.Green);
                    face.Box(a, 16, -3, b, 18, 7, Room.Oak);
                    face.Box(a, 18, 1, b, lintel, 2, ClearGlass);
                    for (int x = a + 2; x < b; x += 5)
                        face.Box(x, 18, 0, x + 1, lintel, 3, Room.Frame);
                    face.Box(a, 28, 0, b, 29, 3, Room.Frame);
                    if (layout == "station")
                    {
                        face.Box(20, 18, 0, 35, 27, 3, 0);
                        for (int x = 20; x <= 35; x += 3)
                            face.Box(x, 20, 1, x + 1, 28, 2, Room.Brass);
                    }
                }
            }
            foreach (int x in (int[])[start, wall.Start - 3, wall.End, end - 3])
            {
                face.Box(x, 2, 0, x + 3, ceiling - 3, 4, Room.Frame);
                face.Box(x, lintel - 3, -1, x + 3, lintel, 5, Room.Oak);
            }
            face.Box(start, lintel, 0, end, lintel + 3, 4, Room.Frame);
            if (layout == "warehouse") return;
            face.Box(start, lintel + 3, 1, end, ceiling - 2, 2, ClearGlass);
            for (int x = start; x < end; x += 6)
                face.Box(x, lintel + 3, 0, x + 1, ceiling - 2, 3, Room.Walnut);
        }

        private void Bench(int x, int z, int length, bool left)
        {
            Table(x, z, x + 10, z + length, 10);
            int back = left ? x + 9 : x;
            for (int j = 1; j < length; j += 10)
                c.Box(back, 9, z + j, back + 1, 21, z + j + 1, Room.Frame);
            for (int y = 13; y <= 19; y += 3)
                c.Box(back, y, z, back + 1, y + 2, z + length, Room.Oak);
            Bound(x, z, x + 10, z + length, 21);
        }

        private void Station()
        {
            Bench(-46, -31, 28, false);
            Bench(34 + east, -30, 25, true);
            for (int x = -17; x <= 14; x += 31)
                c.Box(x, 1, -35, x + 2, 2, 4, Room.Slate);
            Frame(new(c, 5, false, -1), -31, 16, 26, 16);
            c.Box(11, 29, 3, 46, 34, 6, Room.Frame);
            Table(-46, 21, -10, 37, 17);
            // Insulators on the line down to the receiver.
            c.Box(-44, 17, 33, -42, 43, 35, Room.Frame);
            foreach (int y in (int[])[22, 28, 34])
                c.Box(-45, y, 32, -41, y + 2, 36, Room.Glaze);
            c.Box(-34, 17, 23, -18, 18, 33, Room.Frame);
            c.Box(-43, 17, 33, -27, 18, 34, Room.Brass);
            c.Box(-28, 17, 31, -27, 18, 34, Room.Brass);
            Drawers(8, rear - 12, 3, 11, 15);
            for (int x = 9; x < 44; x += 7)
                c.Box(x, 15, rear - 9, x + 1, 34, rear - 1, Room.Frame);
            for (int y = 15; y < 35; y += 6)
            {
                c.Box(9, y, rear - 9, 45, y + 1, rear - 1, Room.Walnut);
                for (int x = 10; x < 42; x += 7)
                    if ((x + y) % 4 != 0) c.Box(x, y + 1, rear - 9, x + 5, y + 2 + x % 3, rear - 3, Room.Linen);
            }
            Frame(new(c, rear, false, -1), -2, 15, 20, 19);
        }

        private void Crate(int x, int y, int z, int w)
        {
            c.Box(x, y, z, x + w, y + w, z + w, Room.Oak);
            foreach (int dx in (int[])[2, w - 3])
                c.Box(x + dx, y, z, x + dx + 1, y + w, z + w, Room.Coal);
            foreach (int dy in (int[])[0, w - 2])
                c.Box(x, y + dy, z - 1, x + w, y + dy + 2, z, Room.Frame);
            for (int i = 1; i < w - 2; i++)
                c.Box(x + i, y + i, z - 1, x + i + 1, y + i + 2, z, Room.Edge);
            Bound(x, z - 1, x + w, z + w, y + w);
        }

        private void WeighHouse()
        {
            Table(23, -26, 46, -10, 16);
            Bench(-45, -32, 26, false);
            foreach (int x in (int[])[-47, 32 + east])
            {
                for (int j = 0; j < 3; j++)
                    for (int k = 0; k < 2 + (j == 1 ? 1 : 0); k++)
                        Crate(x, 2 + k * 14, 10 + j * 16, 14);
            }
            // Two chains on each side leave the hanging pans free to find level.
            Table(-24, 32, 24, 49, 11);
            c.Box(-4, 11, 36, 4, 14, 44, Room.Coal);
            c.Box(-2, 14, 38, 2, 39, 42, Room.Pewter);
            c.Box(-2, 35, 35, 2, 39, 39, Room.Brass);
            c.Box(-21, 49, 1, 21, 58, 7, Room.Green);
            Frame(new(c, rear, false, -1), 0, 18, 22, 29);
            // Mark and number the inbound lots on their aisle faces.
            foreach (int x in (int[])[-33, 32 + east])
            for (int z = 10; z <= 42; z += 16)
            {
                int sign = x < 0 ? 1 : -1;
                var face = new QuayFace(c, x < 0 ? x - 1 : x, true, sign);
                for (int y = 2; y < 30; y += 14)
                {
                    face.Box(z, y, 1, z + 14, y + 2, 2, Room.Frame);
                    face.Box(z, y + 12, 1, z + 14, y + 14, 2, Room.Frame);
                    foreach (int u in (int[])[z+1, z+12])
                        face.Box(u, y, 1, u + 1, y + 14, 2, Room.Coal);
                }
            }
        }

        private void PressShop()
        {
            Table(-47, 23, -20, 40, 16);
            Frame(new(c, -14, true, -1), 27, 16, 32, 17);
            Bench(-46, -33, 26, false);
            Drawers(15, -34, 3, 12, 15);
            c.Box(15, 18, -37, 46, 25, -35, Room.Frame);
            // Main casting, slide guides, anvil and feed table.
            Bound(3, 15, 58, 46, 54);
            c.Box(3, 2, 17, 58, 6, 46, Room.Slate);
            c.Box(5, 6, 24, 56, 11, 44, CastIron);
            foreach (int x in (int[])[7, 40])
            {
                c.Box(x, 11, 30, x + 9, 49, 43, Enamel);
                c.Box(x - 2, 11, 29, x + 11, 16, 44, CastIron);
                c.Box(x, 17, 29, x + 9, 46, 31, Room.Pewter);
                c.Box(x + 2, 18, 28, x + 7, 46, 30, Enamel);
            }
            c.Box(7, 45, 30, 49, 51, 43, Enamel);
            c.Box(12, 35, 27, 55, 42, 38, CastIron);
            c.Box(14, 14, 20, 41, 17, 36, Room.Pewter);
            c.Box(17, 11, 26, 39, 15, 37, CastIron);
            c.Box(19, 17, 22, 37, 18, 32, Room.Ochre);
            c.Box(27, 37, 23, 30, 40, 30, Room.Brass);
            for (int x = 11; x <= 45; x += 34)
            for (int y = 18; y < 46; y += 9)
                c.Box(x - 1, y, 27, x + 1, y + 2, 29, Room.Brass);
            // A jig, stops and two bright rails on the feed bed.
            foreach (int x in (int[])[16, 38])
            {
                c.Box(x, 17, 20, x + 2, 19, 34, CastIron);
                c.Box(x, 19, 21, x + 2, 20, 23, Room.Brass);
            }
        }

        private void LodgingsRoom()
        {
            Table(20, -24, 44, -7, 15);
            Table(21, -34, 43, -26, 10);
            c.Box(21, 10, -34, 43, 17, -33, Room.Frame);
            // Cast stove on a tiled hearth, with a black flue into the ceiling.
            Bound(-46, -30, -27, -7, 21);
            c.Box(-46, 2, -30, -27, 3, -7, Room.Slate);
            c.Box(-44, 3, -28, -29, 20, -9, CastIron);
            c.Box(-45, 19, -29, -28, 21, -8, Room.Pewter);
            c.Box(-43, 21, -26, -39, 43, -22, CastIron);
            // Kettle bail and spout. The rounded body carries both fittings.
            for (int i = -4; i <= 4; i++)
            for (int j = -4; j <= 4; j++)
            {
                int r = i*i + j*j;
                if (r <= 17) c.Box(-35 + i, 21, -15 + j, -34 + i, r <= 10 ? 26 : 25, -14 + j, Room.Brass);
            }
            foreach (int z in (int[])[-19, -12])
            {
                c.Box(-36, 24, z, -35, 30, z + 1, CastIron);
                c.Box(-36, 24, z, -35, 25, z + 2, Room.Brass);
            }
            c.Box(-36, 30, -19, -35, 31, -11, CastIron);
            Spar(c, new(-33, 23, -15), new(-29, 27, -15), 2, Room.Brass);
            c.Box(-29, 7, -25, -28, 16, -12, Room.Frame);
            for (int z = -24; z <= -14; z += 2)
                c.Box(-28, 9, z, -27, 14, z + 1, Room.Ember);
            foreach (int x in (int[])[-44, 19])
            {
                Table(x, 6, x + 23, 40, 9);
                c.Box(x, 9, 6, x + 23, 12, 40, Room.Linen);
                c.Box(x + 2, 12, 32, x + 21, 15, 39, Room.Linen);
                c.Box(x, 7, 39, x + 23, 19, 41, Room.Frame);
                c.Box(x, 6, 6, x + 23, 14, 8, Room.Frame);
            }
            Drawers(-10, rear - 10, 2, 9, 13);
            foreach (int x in (int[])[-24, c.Plan.EastWindow])
                c.Box(x - 14, 34, rear - 4, x + 14, 35, rear, Room.Frame);
            foreach (int x in (int[])[-44, 19])
            {
                c.Box(x, 12, 30, x + 23, 13, 32, Room.Linen);
                c.Box(x + 4, 15, 35, x + 19, 16, 38, Room.Linen);
            }
            Frame(new(c, 0, false, -1), -31, 16, 20, 16);
        }
    }
}
