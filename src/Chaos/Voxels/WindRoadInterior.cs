using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // A single room packed around the two crown posts. The furniture and
    // poles keep their volume when viewed sideways. The rugs, stitching
    // and fringe follow their surfaces in WindRoadCloth.
    private sealed class WindRoadInterior(CubeCanvas c, uint cloth)
    {
        private readonly int rear = c.Plan.Rear;
        private readonly int east = c.Plan.East;
        private readonly int middle = c.Plan.DeskX - 1;

        private void Bound(int x, int z, int u, int v, int height) =>
            c.RoomBounds.Add((new(x, 2, z), new(u, height, v)));

        internal void Furnish()
        {
            Bound(-50, -3, -37, 20, 39);
            Bound(-32, 25 + rear, -5, 36 + rear, 38);
            // The two ledges and grip are common even to the small work
            // tents. Keep the second bed above a seated traveller's head.
            Table(-43, -17, -34, -6, 14);
            int top = c.Plan.RoomLayout == "council" ? 46 : 38;
            int cx = middle + 6;
            c.Box(cx - 14, top, 30 + rear, cx + 15, top + 2, 32 + rear, Room.Walnut);
            foreach (int x in (int[])[cx - 11, cx + 11])
            {
                c.Box(x - 1, top - 3, 31 + rear, x + 2, top + 1, 44 + rear, Larch);
                c.Box(x - 1, top - 1, 29 + rear, x + 2, top + 2, 32 + rear, Buckle);
            }

            // Rope across the two crown posts. Its centre falls two cells
            // at the knot. The two facing panels leave the height visible.
            int h = c.Plan.RoomLayout == "council" ? 51 : 46;
            foreach (int s in (int[])[-1, 1])
            {
                int x = middle + s * 21;
                Spar(c, new(x, h, c.Plan.DeskZ), new(middle, h - 2, c.Plan.DeskZ), 1, Cord);
                c.Box(x - 2, h - 1, c.Plan.DeskZ - 2, x + 3, h + 2, c.Plan.DeskZ + 2, Buckle);
            }

            if (c.Plan.Household.Curtains)
            {
                // Brace the two side runs of cloth from post to eave.
                foreach (int side in (int[])[-1, 1])
                {
                    int x = middle + side * 21;
                    Spar(c, new(x, h, c.Plan.DeskZ), new(x + side * 32, h - 4, c.Plan.DeskZ), 2, Larch);
                    Spar(c, new(x + side * 31, h - 5, c.Plan.DeskZ), new(x + side * 31, 32, c.Plan.DeskZ), 1, Cord);
                }
            }
            switch (c.Plan.RoomLayout)
            {
                case "council": Council(); break;
                case "silkyard": Silk(); break;
                case "wheelwright": Wheelwright(); break;
                case "sailmill": Mill(); break;
            }
        }

        private void Table(int x, int z, int u, int v, int height)
        {
            Bound(x, z, u, v, height);
            foreach (int a in (int[])[x + 1, u - 3])
            foreach (int b in (int[])[z + 1, v - 3])
            {
                c.Box(a, 2, b, a + 2, height, b + 2, Room.Frame);
                c.Box(a, 4, b, a + 2, 5, b + 2, Buckle);
            }
            c.Box(x, height - 3, z, u, height, v, Room.Walnut);
            c.Box(x, height - 2, z, u, height - 1, v, cloth);
            c.Box(x, height - 1, z, u, height, v, Room.Oak);
        }

        private void Chest(int x, int z, int w, uint cushion)
        {
            Bound(x, z, x + w, z + 9, 11);
            c.Box(x, 2, z, x + w, 8, z + 9, Room.Walnut);
            c.Box(x, 8, z, x + w, 9, z + 9, Room.Frame);
            c.Box(x + 1, 9, z, x + w - 1, 11, z + 8, cushion);
            foreach (int u in (int[])[x + 2, x + w - 3])
                c.Box(u, 3, z - 1, u + 1, 9, z + 9, Buckle);
        }

        private void Council()
        {
            foreach (int side in (int[])[-1, 1])
            {
                int z = c.Plan.DeskZ;
                Spar(c, new(middle + side * 11, 73, z + 23), new(middle + side * 11, 75, z + 26), 1, Cord);
                Spar(c, new(middle + side * 27, 58, z + 17), new(middle + side * 21, 56, z), 1, Cord);
            }
            // The map is open to the whole ring of seats. The travel
            // chests form a second arc behind the route keeper.
            Bound(-10, 2, 17, 29, 11);
            var hub = c.Shift(3, 15);
            RoundCourse(hub, 2, 4, 8, 9, Room.Frame);
            RoundCourse(hub, 4, 8, 6, 7, Room.Madder);
            RoundCourse(hub, 8, 9, 12, 13, Room.Walnut);
            RoundCourse(hub, 9, 10, 13, 14, Buckle);
            RoundCourse(hub, 10, 11, 13, 14, Room.Oak);
            for (int i = 0; i < 3; i++) Chest(-5 + 12 * i, 25 + rear, 12, i == 1 ? Room.Indigo : cloth);
            Table(35, -12, 48, 23, 10);
            for (int i = 0; i < 3; i++)
                c.Box(36, 10, -11 + i * 11, 47, 13, -2 + i * 11, i == 1 ? Room.Ochre : Room.Madder);
            c.Box(46, 10, -12, 48, 19, 22, Room.Walnut);
            for (int i = 0; i < 3; i++)
                c.Box(43, 12, -10 + 11 * i, 46, 18, -2 + 11 * i, i % 2 == 0 ? Room.Indigo : cloth);
            // A low screen behind the group of cushions.
            c.Box(48, 11, -14, 50, 37, 22, Mulberry);
            c.Box(47, 36, -14, 51, 38, 22, Room.Frame);
            foreach (int z in (int[])[-14, 20]) c.Box(47, 2, z, 50, 40, z + 2, Larch);
            Bound(47, -14, 51, 22, 40);
            // A folded road standard and its replacement staff.
            for (int j = 0; j < 2; j++)
            {
                int x = 33 + j * 4;
                c.Box(x, 2, 25, x + 2, 38 + j * 3, 27, Larch);
                c.Box(x - 1, 16, 24, x + 3, 33, 28, j == 0 ? Russet : Saffron);
                for (int y = 17; y < 34; y += 7) c.Box(x - 1, y, 24, x + 3, y + 1, 28, Cord);
            }
            Bound(32, 24, 40, 28, 41);
        }

        private void Silk()
        {
            // No permanent divider. Folded cloth runs across the table
            // and over its near edge. Full lengths hang from the side rack.
            Table(30, -12, 44, 21, 14);
            for (int i = 0; i < 4; i++)
            {
                int y = 14 + 2 * i;
                c.Box(31, y, 7 + i, 42, y + 2, 18 + i,
                    i switch { 0 => Room.Indigo, 1 => Room.Madder, 2 => Room.Ochre, _ => Room.Green });
            }
            c.Box(30, 14, -12, 31, 15, 6, Buckle);
            for (int z = -11; z < 6; z += 3) c.Set(30, 14, z, Room.Frame);
            c.Box(41, 38, -14, 43, 40, 25, Larch);
            foreach (int z in (int[])[-13, 22])
            {
                c.Box(46, 2, z, 48, 42, z + 2, Room.Walnut);
                c.Box(41, 37, z, 49, 39, z + 2, Buckle);
            }
            Bound(45, -14, 49, 25, 42);
            for (int i = 0; i < 2; i++) Chest(-6 + 14 * i, 26 + rear, 14, i == 1 ? Room.Indigo : cloth);
            Table(23, 26, 36, 34, 9);
            for (int j = 0; j < 3; j++)
            {
                int x = 25 + 4 * j, end = 25 + 3 * j;
                var bolt = c.Shift(x, 29);
                RoundCourse(bolt, 9, end, 2, 3, j switch { 0 => Lake, 1 => Saffron, _ => Mulberry });
                RoundCourse(bolt, 13, 14, 2, 3, Cord);
                RoundCourse(bolt, end - 3, end - 2, 2, 3, Fleece);
                bolt.Box(0, end, 0, 1, end + 2, 1, SplitAsh);
            }
        }

        private void Wheelwright()
        {
            // Wheel on a truing stand. The indexed hub and tyre are one
            // rigid mesh. The two fork uprights stay with the floor grid.
            Table(15, -21, 39, -7, 13);
            for (int i = 0; i < 4; i++) c.Box(16, 13, -19 + 3 * i, 29 + i, 14, -18 + 3 * i, SplitAsh);
            c.Box(34, 13, -19, 36, 15, -8, Larch);
            c.Box(32, 14, -13, 38, 18, -9, Room.Walnut);
            Bound(10, 17, 37, 30, 35);
            c.Box(10, 2, 17, 37, 4, 30, Room.Frame);
            foreach (int z in (int[])[17, 28])
            {
                c.Box(21, 4, z, 26, 22, z + 2, Larch);
                c.Box(20, 18, z, 27, 22, z + 2, Buckle);
            }
            c.Box(22, 19, 16, 25, 22, 31, Tar);
            c.Box(23, 20, 15, 24, 21, 16, Buckle);
            Chest(-7, 25 + rear, 15, Room.Indigo);
            for (int j = 0; j < 3; j++)
                c.Box(40, 2 + 3 * j, -7 + j, 46, 5 + 3 * j, 22 - j, j % 2 == 0 ? Larch : SplitAsh);
            Bound(40, -7, 46, 22, 11);
        }

        private void Mill()
        {
            Table(14, -20, 38, -7, 13);
            c.HollowBox(16, 13, -19, 36, 17, -9, 2, SplitAsh);
            for (int x = 18; x < 34; x++)
            for (int z = -17; z < -11; z++)
                c.Box(x, 13, z, x + 1, 15 + ((x * 7 + z) & 1), z + 1, x % 3 == 0 ? Fleece : Saffron);

            Bound(15, 10, 41, 36, 40);
            var stone = c.Shift(28, 23);
            RoundCourse(stone, 2, 5, 12, 13, Larch);
            RoundCourse(stone, 5, 7, 11, 12, Room.Slate);
            RoundCourse(stone, 7, 9, 11, 12, Room.Paving);
            // The upright shaft turns the runner beneath the timber hopper.
            stone.Box(-2, 8, -2, 3, 53, 3, Larch);
            RoundCourse(stone, 14, 16, 4, 5, Tar);
            RoundCourse(stone, 16, 17, 3, 4, Buckle);
            Spar(c, new(28, 50, 23), new(-1, 63, 6), 4, Larch);
            for (int y = 0; y < 7; y++)
                stone.HollowBox(-3 - y, 24 + y, -3 - y, 4 + y, 25 + y, 4 + y, 2, y == 6 ? Room.Madder : Larch);
            stone.Box(-7, 29, -7, 8, 30, 8, Saffron);
            stone.HollowBox(-8, 27, -8, 9, 29, 9, 2, Mulberry);
            stone.HollowBox(-9, 29, -9, 10, 30, 10, 2, Cord);
            foreach (int x in (int[])[-12, 11])
            {
                stone.Box(x, 3, -2, x + 2, 31, 0, Room.Walnut);
                stone.Box(x, 17, -2, x + 2, 19, 0, Buckle);
            }
            stone.Box(-12, 27, -2, 13, 29, 0, Room.Oak);
            Chest(-6, 25 + rear, 14, Room.Ochre);
            for (int i = 0; i < 3; i++)
            {
                int x = 39 + i * 4, z = -8 + i * 7;
                var sack = c.Shift(x, z);
                for (int y = 2; y < 18; y++)
                {
                    int r = y < 10 ? 4 : y < 14 ? 3 : y < 16 ? 1 : 2;
                    RoundCourse(sack, y, y + 1, r, r + 1, y is 14 or 15 ? Cord : y is 6 or 7 ? Mulberry : Felt);
                }
            }
            Bound(35, -12, 51, 10, 18);
        }
    }
}
