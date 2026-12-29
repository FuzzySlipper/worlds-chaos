using static Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private sealed partial class FurnishedRoom
    {
        internal void Orchard()
        {
            Bound(-51, -6, -37, 22, 25);
            if (c.Plan.Form.Turret)
            {
                Bound(28 + east, -37, 50 + east, -17, 42);
                Bound(35 + east, -17, 50 + east, -7, 42);
            }
            if (c.Plan.Partition is { } partition) PlankWall(partition);
            switch (c.Plan.RoomLayout)
            {
                case "stillroom": Stillroom(); break;
                case "kiln": Pottery(); break;
                case "bindery": Bindery(); break;
                case "tollhouse": Tollhouse(); break;
                case "fieldoffice": FieldOffice(); break;
            }
        }

        private void PlankWall(Buildings.ShopPartition w)
        {
            // The toll window runs into the chimney breast. Stop just
            // short of the firebox and close the gap above the mantel.
            var f = new QuayFace(c, w.At, w.Spine, 1);
            int low = w.Spine ? -36 : -40, high = w.Spine ? rear : right;
            foreach (var (a,b) in ((int,int)[])[(low, w.Start), (w.End, high)])
            {
                if (w.Spine) Bound(w.At, a, w.Back, b, 42);
                else Bound(a, w.At, b, w.Back, 42);
                f.Box(a, 2, 0, b, 42, 4, Lime);
                f.Box(a, 2, 0, b, 13, 4, Green);
                f.Box(a, 12, -1, b, 13, 5, Oak);
                for (int i = a; i < b; i += 7)
                    f.Box(i, 2, 0, i + 1, 12, 4, Inset);
            }
            if (!w.Spine) f.Box(-43, 25, 0, low, 42, 4, Lime);
            f.Box(w.Start, 34, 0, w.End, 42, 4, Lime);
            f.Box(low, 33, -1, high, 36, 5, Joist);
            foreach (int x in (int[])[low, w.Start - 3, w.End, high - 3])
            {
                f.Box(x, 2, 0, x + 3, 42, 4, Joist);
                f.Box(x, 30, -1, x + 3, 33, 5, Oak);
            }
        }

        private void HearthSeat()
        {
            BuildSettle(c.Shift(0, c.Plan.Rear));
            Bound(-39, rear - 11, -11, rear - 2, 14);
        }

        private void Stillroom()
        {
            HearthSeat();
            Table(-46, -30, -16, -15, 15);
            // The laths are high enough to duck under with a basket.
            foreach (int z in (int[])[-26, -16])
            {
                c.Box(-49, 34, z, -14, 35, z + 1, Oak);
                foreach (int x in (int[])[-38, -17])
                    c.Box(x, 35, z, x + 1, 42, z + 1, ChaosRoomSlot.Frame);
            }
            Frame(new(c, 11, true, -1), 21, 16, 16, 15);
            Drawers(19, -34, 2, 12, 16);
            // The water bath sits below the still. A small cup stands
            // under the end of the copper tube.
            Table(18, 18, 46, 33, 14);
            c.Box(30, 14, 20, 44, 17, 32, Brick);
            c.Box(31, 15, 19, 43, 16, 20, Coal);
            for (int x = 32; x < 43; x += 2) c.Set(x, 15, 19, Ember);
            c.Box(36, 17, 25, 38, 27, 27, Brass);
            // Wall pegs and rough boards for the jars.
            foreach (int y in (int[])[19, 27])
            {
                c.Box(41 + east, y, -32, right, y + 1, 10, Walnut);
                foreach (int z in (int[])[-30, -12, 7])
                    c.Box(43 + east, y - 2, z, right, y, z + 2, ChaosRoomSlot.Frame);
            }
            Bound(41 + east, -32, right, 10, 28);
        }

        private void Pottery()
        {
            HearthSeat();
            Table(-46, -31, -17, -14, 14);
            // The flywheel turns inside a three-legged throwing bench.
            Bound(1, 4, 19, 22, 17);
            foreach (var (x,z) in ((int,int)[])[(1,4),(17,4),(9,20)])
                c.Box(x, 2, z, x + 2, 13, z + 2, Walnut);
            c.Box(1, 12, 4, 19, 14, 22, Oak);
            c.Box(9, 2, 12, 11, 17, 14, ChaosRoomSlot.Frame);
            Table(22, 12, 31, 21, 9);
            Bound(right - 13, -30, right, 33, 37);
            foreach (int z in (int[])[-30, 0, 31])
                foreach (int x in (int[])[right - 12, right - 3])
                    c.Box(x, 2, z, x + 2, 37, z + 2, ChaosRoomSlot.Frame);
            foreach (int y in (int[])[4, 15, 26, 36])
                c.Box(right - 13, y - 1, -31, right, y, 34, y == 36 ? Green : Oak);
            Frame(new(c, rear, false, -1), 1, 16, 18, 14);
        }

        private void Bindery()
        {
            HearthSeat();
            Table(-45, -31, -14, -14, 15);
            c.Box(-32, 15, -24, -16, 16, -17, Madder);
            // A sewing frame with waxed linen cords stretched between two rails.
            foreach (int x in (int[])[-33, -16])
                c.Box(x, 15, -29, x + 2, 32, -27, Walnut);
            c.Box(-34, 28, -30, -13, 30, -26, Oak);
            for (int x = -29; x < -16; x += 3)
                c.Box(x, 15, -29, x + 1, 28, -28, Linen);
            Frame(new(c, rear, false, -1), 4, 16, 21, 15);
            // Cut paper and paste pots by the window.
            Table(24, -29, 36, -14, 14);
            for (int i = 0; i < 4; i++)
                c.Box(25, 14+i, -28, 35, 15+i, -20, i == 1 ? Ochre : Linen);
            // A standing nipping press behind the reading room.
            Table(26, 19, 59, 35, 14);
            foreach (int x in (int[])[29, 53])
            {
                c.Box(x, 14, 24, x + 3, 34, 30, ChaosRoomSlot.Frame);
                c.Box(x - 1, 14, 23, x + 4, 17, 31, Oak);
            }
            c.Box(27, 30, 23, 58, 33, 31, Walnut);
            c.Box(33, 14, 21, 52, 19, 32, Linen);
            c.Box(33, 18, 21, 52, 19, 32, Madder);
            c.Box(33, 16, 21, 52, 17, 32, Indigo);
            foreach (int x in (int[])[34, 49]) c.Box(x, 14, 20, x+1, 19, 22, Ochre);
            c.Box(32, 19, 21, 53, 22, 32, Oak);
            c.Box(41, 22, 25, 44, 37, 28, ChaosRoomSlot.Frame);
            for (int y = 23; y < 30; y += 2)
                c.Box(40, y, 25, 45, y + 1, 28, Brass);
            c.Box(33, 34, 26, 52, 36, 28, Walnut);
            Bookcase(new(c, 19, true, -1), 15, rear - 2);
            Bound(11, 15, 19, rear - 2, 33);
        }

        private void Bookcase(QuayFace f, int a, int b)
        {
            f.Box(a, 2, 1, b, 32, 3, ChaosRoomSlot.Frame);
            for (int y = 4; y < 33; y += 9)
            {
                f.Box(a, y, 1, b, y + 1, 9, Walnut);
                if (y == 31) continue;
                for (int i = a + 1; i + 2 < b; i += 2)
                {
                    int j = (i * 11 + y) % 7;
                    uint cover = j switch { 0 or 1 => Madder, 2 => Oak, 3 => Green, 4 => Indigo, _ => ChaosRoomSlot.Frame };
                    f.Box(i, y + 1, 3, i + 2, y + 6 + j%4, 8, cover);
                    f.Box(i, y + 2, 7, i + 2, y + 3, 8, Brass);
                }
            }
        }

        private void Tollhouse()
        {
            // A pass-through with a shelf on both sides and a counterweighted bell.
            c.Box(15, 17, 8, 49, 31, 12, 0);
            c.Box(12, 16, 3, 51, 18, 17, Walnut);
            c.Box(12, 17, 3, 51, 18, 17, Oak);
            Bound(12, 3, 51, 17, 18);
            for (int x = 17; x < 49; x += 5)
                c.Box(x, 22, 9, x + 1, 31, 10, Brass);
            c.Box(15, 22, 8, 49, 23, 11, ChaosRoomSlot.Frame);
            c.Box(18, 31, 3, 20, 33, 9, ChaosRoomSlot.Frame);
            Frame(new(c, 8, false, -1), -25, 14, 17, 17);
            // A box bed built into the warm side of the partition.
            Bound(-44, 23, -19, 51, 37);
            c.Box(-44, 2, 23, -20, 10, 51, Green);
            c.Box(-43, 10, 24, -20, 13, 50, Linen);
            c.Box(-42, 13, 43, -21, 16, 49, Linen);
            foreach (int z in (int[])[23, 49])
                c.Box(-44, 10, z, -19, 35, z + 2, ChaosRoomSlot.Frame);
            c.Box(-44, 34, 23, -19, 36, 51, Walnut);
            Drawers(3, rear - 13, 2, 12, 14);
            Frame(new(c, rear, false, -1), 0, 17, 18, 14);
            Frame(new(c, right, true, -1), 27, 17, 20, 14);
            Bound(35, 30, 54, 44, 15);
            c.Box(35, 2, 30, 54, 15, 44, ChaosRoomSlot.Frame);
            foreach (int x in (int[])[37, 49])
                c.Box(x, 3, 29, x + 2, 16, 44, Pewter);
            c.Box(43, 9, 29, 46, 13, 30, Brass);
        }

        private void FieldOffice()
        {
            Table(-31, 12, 31, 41, 14);
            // A relief model occupies the back of the survey table.
            c.Box(-21, 14, 16, 22, 15, 39, ChaosRoomSlot.Frame);
            c.Box(-20, 14, 17, 21, 15, 38, Green);
            Table(-45, -31, -16, -20, 10);
            c.Box(-45, 9, -33, -16, 21, -31, Walnut);
            Bound(-45, -33, -16, -31, 21);
            Table(44, 24, 70, 40, 15);
            Frame(new(c, 37, true, -1), 27, 15, 26, 16);
            Drawers(44, -31, 2, 12, 15);
            Drawers(-13, rear - 9, 2, 8, 12);
            // Survey rods, rolled elevations and a plumb line.
            Frame(new(c, right, true, -1), 20, 18, 24, 15);
            for (int i = 0; i < 4; i++)
            {
                int x = 44 + i * 3;
                c.Box(x, 15, -28, x + 2, 25 + 3*i, -26, Linen);
                c.Box(x, 18, -28, x + 2, 19, -26, Madder);
            }
            c.Box(40, 30, 11, 46, 32, 13, Walnut);
            c.Box(44, 19, 11, 45, 30, 12, Brass);
            c.Box(43, 16, 10, 46, 19, 13, Pewter);
            c.Box(44, 14, 11, 45, 16, 12, Brass);
            for (int z = 34; z < 39; z += 3)
            {
                c.Box(45, 15, z, 66, 17, z+2, Linen);
                c.Box(55, 15, z, 57, 18, z+2, Indigo);
            }
        }
    }
}
