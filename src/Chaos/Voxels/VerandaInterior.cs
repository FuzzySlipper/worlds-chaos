using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    internal const int StairCentre = 37;
    internal const int GalleryFloor = Storey + 3;

    // Facing inland from the veranda, east (+X) is on the left.
    // Keep the common sill and let the outside shutters shade real panes.
    private sealed class VerandaInterior(CubeCanvas c)
    {
        private readonly int east = c.Plan.East;
        private readonly int rear = 37 + c.Plan.Rear;
        private readonly int right = 49 + c.Plan.East;
        private readonly bool gallery = c.Plan.RoomLayout == "gallery";
        private readonly bool formal = c.Plan.RoomLayout == "portico";

        private void Bound(int x, int z, int u, int v, int top, int floor = 2) =>
            c.RoomBounds.Add((new(x, floor, z), new(u, top, v)));

        internal void Furnish()
        {
            c.Box(-51, 0, -37, right + 1, 2, rear + 1, Room.Floor);
            Finish(2, Storey);
            if (gallery)
            {
                Finish(GalleryFloor, 92);
                Stair();
                SurveyOffice();
                Upstairs();
                return;
            }
            var wall = c.Plan.Partition!.Value;
            Screen(wall.At, wall.Back, wall.Start, wall.End);
            if (formal) Residence();
            else Bungalow();
        }

        private void Finish(int y, int ceiling)
        {
            bool upper = y == GalleryFloor;
            uint paint = upper ? Room.Glaze : formal ? Room.Pewter : Room.Green;
            c.Box(-51, ceiling - 2, -37, right + 1, ceiling, rear + 1, Room.Lime);
            for (int z = -32; z < rear; z += 15)
                c.Box(-51, ceiling - 5, z, right + 1, ceiling - 2, z + 3, Room.Walnut);
            foreach (int x in (int[])[-51, right])
            {
                var side = new QuayFace(c, x, true, x < 0 ? 1 : -1);
                Wall(side, -37, rear + 1, y, ceiling, paint);
                foreach (int z in (int[])[-23, rear - 14])
                    SashWindow(side, z, 7, y + 11, y + 32);
            }
            var front = new QuayFace(c, -37, false, 1);
            Wall(front, -50, -11, y, ceiling, paint);
            Wall(front, 8, right, y, ceiling, paint);
            front.Box(-11, y + 34, 0, 8, ceiling, 2, Room.Lime);
            foreach (int x in (int[])[-34, 32 + east])
                SashWindow(front, x, 9, y + (upper ? 4 : 10), y + 33);
            var garden = new QuayFace(c, rear, false, -1);
            Wall(garden, -50, right, y, ceiling, paint);
            foreach (int x in (int[])[-24, 18 + east])
                SashWindow(garden, x, 8, y + 13, y + 27);

            // Tall glazed leaves stand folded against the upstairs wall.
            if (upper)
            {
                c.Box(-11, y, -47, 8, y + 33, -35, 0);
                foreach (int x in (int[])[-20, 8])
                {
                    c.Box(x, y, -45, x + 9, y + 33, -43, DeepGreen);
                    c.Box(x + 1, y + 4, -45, x + 8, y + 31, -44, Louver);
                }
                c.Box(-11, y - 1, -47, 8, y, -35, Deck);
                c.Box(-11, y + 33, -42, 8, y + 34, -35, DeepGreen);
            }
        }

        private static void Wall(QuayFace f, int start, int end, int y, int ceiling, uint colour)
        {
            f.Box(start, y, 0, end, ceiling, 1, Room.Lime);
            f.Box(start, y, 0, end, y + 10, 1, colour);
            f.Box(start, y, 1, end, y + 2, 2, Room.Frame);
            f.Box(start, y + 9, 1, end, y + 10, 2, Room.Oak);
            f.Box(start, ceiling - 6, 0, end, ceiling - 3, 2, Room.Frame);
            for (int t = start + 3; t < end; t += 9)
                f.Box(t, y + 2, 1, t + 1, y + 9, 2, Room.Walnut);
        }

        private static void SashWindow(QuayFace f, int centre, int half, int y, int top)
        {
            int a = centre - half, b = centre + half + 1;
            f.Box(a - 2, y - 2, 0, b + 2, top + 2, 2, Room.Walnut);
            f.Box(a - 3, y - 1, 1, b + 3, y, 4, Room.Edge);
            f.Box(a, y, -7, b, top, 2, 0);
            f.Box(a, y, -5, b, top, -4, ClearGlass);
            for (int i = centre - 5; i <= centre + 5; i += 5)
                f.Box(i, y, -6, i + 1, top, -4, DeepGreen);
            for (int k = y + 5; k < top - 1; k += 6)
                f.Box(a, k, -6, b, k + 1, -4, DeepGreen);
        }

        private void Screen(int front, int back, int lo, int hi)
        {
            // Slatted transoms continue over the opening so air can pass
            // even where a bank of files or the bed blocks the lower light.
            foreach (var (a, b) in ((int, int)[])[(-50, lo), (hi, right)])
            {
                Bound(a, front, b, back, 44);
                c.Box(a, 2, front, b, 15, back, formal ? Room.Walnut : Room.Green);
                c.Box(a, 14, front - 1, b, 15, back + 1, Room.Oak);
                for (int x = a + 1; x < b; x += 10)
                    c.Box(x, 3, front, x + 1, 14, back, Room.Frame);
                if (formal)
                    c.Box(a, 15, front, b, 34, back - 1, Room.Lime);
                else
                    for (int z = 0; z < 2; z++)
                    for (int y = 15; y < 34; y += 3)
                        c.Box(a, y + z, front + z, b, y + z + 1, front + z + 2, Teak);
            }
            foreach (int x in (int[])[-49, lo - 3, hi, right - 3])
            {
                c.Box(x, 2, front, x + 3, 44, back, Room.Frame);
                c.Box(x, 30, front - 1, x + 3, 33, back + 1, Room.Oak);
            }
            c.Box(-50, 33, front, right, 35, back, Teak);
            for (int x = -49; x < right; x += 3)
                c.Box(x, 35, front + 1, x + 1, 42, back - 1, Room.Walnut);
            c.Box(-50, 41, front, right, 44, back, Room.Frame);
        }

        private void Table(int x, int z, int u, int v, int height, int floor = 2)
        {
            Bound(x, z, u, v, height, floor);
            foreach (int a in (int[])[x + 1, u - 3])
            foreach (int b in (int[])[z + 1, v - 3])
            {
                c.Box(a, floor, b, a + 2, height, b + 2, Room.Walnut);
                c.Box(a, floor, b, a + 2, floor + 1, b + 2, Room.Brass);
            }
            c.Box(x + 1, height - 4, z + 1, u - 1, height, v - 1, Room.Frame);
            c.Box(x, height - 2, z, u, height - 1, v, Room.Edge);
            c.Box(x, height - 1, z, u, height, v, Room.Oak);
        }

        private void Drawers(int x, int z, int n, int depth, int height)
        {
            Bound(x, z, x + n * 12, z + depth, height);
            c.Box(x, 2, z, x + n * 12, height, z + depth, Room.Frame);
            for (int j = 0; j < n; j++)
            for (int y = 4; y < height - 3; y += 4)
            {
                int a = x + j * 12;
                c.Box(a + 1, y, z - 1, a + 11, y + 3, z + 1, Room.Walnut);
                c.Box(a + 4, y + 1, z - 2, a + 8, y + 2, z - 1, Room.Brass);
            }
            c.Box(x - 1, height - 1, z - 1, x + n * 12 + 1, height, z + depth, Room.Oak);
        }

        private void Frame(QuayFace face, int mid, int y, int w, int h)
        {
            face.Box(mid - w/2 - 1, y - 1, 1, mid + w/2 + 1, y + h + 1, 3, Room.Frame);
            face.Box(mid - w/2, y, 2, mid + w/2, y + h, 3, Room.Brass);
        }

        private void Bungalow()
        {
            Table(-45, -16, -16, -2, 15);
            Table(26, -28, 45, -9, 14);
            // The field press holds blotting paper between threaded bars.
            c.Box(29, 14, -25, 43, 15, -14, Room.Walnut);
            c.Box(30, 15, -24, 42, 18, -15, Room.Linen);
            c.Box(29, 18, -25, 43, 19, -14, Room.Oak);
            foreach (int x in (int[])[30, 40])
            {
                c.Box(x, 15, -20, x + 2, 23, -18, Room.Pewter);
                c.Box(x - 1, 22, -20, x + 3, 23, -18, Room.Brass);
            }
            foreach (int x in (int[])[-39, -23, 20, 36])
                Frame(new(c, 5, false, -1), x, 17, 12, 15);
            // A travelling trunk, strapped across the lid.
            Bound(-46, 14, -32, 26, 12);
            c.Box(-46, 2, 14, -32, 12, 26, Room.Walnut);
            foreach (int x in (int[])[-44, -36])
            {
                c.Box(x, 3, 14, x + 2, 13, 26, Room.Frame);
                c.Box(x, 5, 13, x + 2, 7, 14, Room.Brass);
            }
            Drawers(-43, 36, 2, 11, 15);
            Bound(12, 12, 44, 48, 38);
            c.Box(12, 5, 12, 44, 9, 48, Room.Frame);
            c.Box(13, 9, 13, 43, 13, 47, Room.Linen);
            foreach (int pillow in (int[])[15, 29])
            {
                c.Box(pillow, 13, 39, pillow + 12, 15, 46, Room.Linen);
                c.Box(pillow + 1, 15, 40, pillow + 11, 16, 45, Room.Linen);
            }
            c.Box(12, 34, 12, 44, 36, 48, Room.Walnut);
            c.Box(13, 34, 13, 43, 35, 47, Room.Linen);
            foreach (int x in (int[])[12, 42])
            foreach (int z in (int[])[12, 46])
            {
                c.Box(x, 2, z, x + 2, 38, z + 2, Room.Walnut);
                c.Box(x, 32, z, x + 2, 34, z + 2, Room.Brass);
            }
        }

        private void Residence()
        {
            for (int x = -48; x < right - 1; x++)
            for (int z = -35; z < rear - 1; z++)
            {
                int diamond = (x + z + 100) / 9 + (x - z + 100) / 9;
                c.Set(x, 1, z, (diamond & 1) == 0 ? Room.Paving : Room.Pewter);
            }
            Table(-45, -22, -19, -8, 16);
            Table(26, -27, 44, -15, 10);
            c.Box(41, 10, -27, 44, 22, -15, Room.Walnut);
            Frame(new(c, 1, false, -1), -33, 17, 22, 13);
            Frame(new(c, 1, false, -1), 30, 18, 22, 12);
            c.Box(-24, 41, 31, 18, 44, 34, Room.Walnut);
            Table(-30, 24, 25, 40, 15);
            for (int x = -22; x <= 18; x += 19)
            foreach (int side in (int[])[-1, 1])
            {
                // Leave a place open opposite the passage for serving.
                if (x == -3 && side < 0) continue;
                int z = side < 0 ? 19 : 40;
                Table(x - 5, z, x + 5, z + 9, 9);
                int edge = side < 0 ? z : z + 8;
                c.Box(x - 5, 9, edge, x + 5, 11, edge + 1, Room.Green);
                foreach (int i in (int[])[-5, 3])
                    c.Box(x + i, 9, edge, x + i + 2, 23, edge + 1, Room.Frame);
                c.Box(x - 5, 20, edge, x + 5, 23, edge + 1, Room.Walnut);
                c.Box(x - 5, 17, edge, x + 5, 18, edge + 1, Room.Oak);
                Bound(x - 5, edge, x + 5, edge + 1, 23);
            }
            Bound(39, 14, 47, 44, 16);
            c.Box(39, 2, 14, 47, 16, 44, Room.Walnut);
            c.Box(38, 15, 13, 48, 16, 45, Room.Oak);
            Frame(new(c, rear, false, -1), -3, 17, 18, 15);
        }

        private void Stair()
        {
            int x = StairCentre + east;
            // Fifteen 18.75 cm risers and a final 12.5 cm step onto
            // the landing. The entire run is open above the stair.
            c.Box(x - 11, 37, -23, x + 12, GalleryFloor, 37, 0);
            for (int i = 0; i < 15; i++)
            {
                int z = -23 + i * 4, top = 5 + 3 * i;
                c.Box(x - 10, 2, z, x + 11, top, z + 4, Room.Walnut);
                c.Box(x - 10, top - 1, z, x + 11, top, z + 4, Room.Oak);
                c.Box(x - 9, top - 1, z, x + 10, top, z + 1, Room.Edge);
                Bound(x - 10, z, x + 11, z + 4, top);
                c.Box(x - 12, 2, z, x - 10, top, z + 4, Room.Frame);
                c.Box(x - 12, top, z, x - 10, top + 13, z + 2, Ivory);
                // Rake the handrail continuously between the balusters.
                for (int j = 0; j < 4; j++)
                    c.Box(x - 12, top + 12 + j, z + j, x - 10, top + 14 + j, z + j + 1, Room.Oak);
            }

            for (int z = -23; z < 37; z += 4)
                c.Box(x - 12, GalleryFloor, z, x - 10, GalleryFloor + 14, z + 1, Ivory);
            c.Box(x - 12, GalleryFloor + 13, -23, x - 10, GalleryFloor + 15, 37, Teak);
            c.Box(x - 12, GalleryFloor, -25, x + 12, GalleryFloor + 14, -23, Room.Frame);
            Bound(x - 12, -23, x - 10, 37, GalleryFloor + 15);
            Bound(x - 12, -25, x + 12, -23, GalleryFloor + 14, GalleryFloor);

            // The separate latch preview uses boxes. In the valley each
            // tread, rail, window and landing collides through its cells.
            Bound(VerandaLeft, VerandaFront, x - 11, rear + 11, GalleryFloor, Storey);
            Bound(x - 11, VerandaFront, x + 12, -23, GalleryFloor, Storey);
            Bound(x - 11, 37, x + 12, rear + 11, GalleryFloor, Storey);
            Bound(x + 12, VerandaFront, VerandaRight + east, rear + 11, GalleryFloor, Storey);
            Bound(-56, -42, -11, -37, 92, GalleryFloor);
            Bound(8, -42, right + 6, -37, 92, GalleryFloor);
            Bound(-56, -37, -50, rear + 6, 92, GalleryFloor);
            Bound(right, -37, right + 6, rear + 6, 92, GalleryFloor);
            Bound(-50, rear, right, rear + 6, 92, GalleryFloor);
            Bound(-87, -77, 87 + east, -74, 69, GalleryFloor);
            Bound(-87, -74, -83, rear + 11, 69, GalleryFloor);
            Bound(83 + east, -74, 87 + east, rear + 11, 69, GalleryFloor);
        }

        private void SurveyOffice()
        {
            Table(-43, 11, -10, 27, 16);
            Drawers(-43, 39, 4, 10, 15);
            Frame(new(c, rear, false, -1), -3, 16, 18, 16);
            // Sheets waiting to be put away, some still tied in rolls.
            for (int i = 0; i < 3; i++)
            {
                int z = 41 + i * 3;
                c.Box(-39, 15, z, -18 + i * 2, 17, z + 2, Room.Linen);
                foreach (int x in (int[])[-35, -23])
                    c.Box(x, 15, z, x + 1, 18, z + 2, Room.Madder);
            }
            c.Box(-13, 15, 40, -2, 16, 48, Room.Green);
            c.Box(-13, 16, 40, -2, 17, 48, Room.Linen);
            c.Box(-13, 17, 40, -2, 18, 48, Room.Frame);
            // Tripod and sighting telescope beside the shaded entrance.
            Bound(-40, -29, -23, -12, 25);
            foreach (int z in (int[])[-28, -14])
                Spar(c, new(-38, 2, z), new(-31, 19, -21), 2, Room.Oak);
            Spar(c, new(-24, 2, -21), new(-31, 19, -21), 2, Room.Oak);
            c.Box(-35, 18, -25, -27, 20, -17, Room.Brass);
            c.Box(-34, 20, -23, -32, 25, -20, Room.Frame);
            c.Box(-30, 20, -23, -28, 25, -20, Room.Frame);
            c.Box(-33, 23, -29, -29, 26, -14, Room.Brass);
            c.Box(-34, 22, -29, -28, 27, -27, Room.Frame);
            // A tall case clock facing the drawing board.
            Bound(14 + east, 6, 25 + east, 19, 39);
            c.Box(15 + east, 2, 7, 25 + east, 39, 18, Room.Walnut);
            c.Box(14 + east, 7, 8, 16 + east, 25, 17, Room.Frame);
            c.Box(12 + east, 25, 11, 16 + east, 26, 14, Room.Brass);
            c.Box(14 + east, 26, 7, 16 + east, 36, 18, Room.Edge);
            c.Box(13 + east, 36, 6, 25 + east, 38, 19, Room.Frame);
        }

        private void Upstairs()
        {
            const int y = GalleryFloor;
            foreach (int x in (int[])[-24, 18 + east])
                c.Box(x - 13, y + 32, rear - 3, x + 13, y + 33, rear, Room.Walnut);
            c.Box(-50, y - 1, -36, right, y, rear, Room.Floor);
            c.Box(26 + east, y - 1, -23, right, y, 37, 0);
            // A shallow bookcase built around the flue.
            c.Box(-50, y, 23, -42, 90, 34, Room.Frame);
            for (int h = y + 2; h < 85; h += 8)
            {
                c.Box(-44, h, 23, -39, h + 1, 34, Room.Oak);
                for (int z = 24; z < 33; z += 2)
                {
                    uint book = (z + h) % 6 == 0 ? Room.Green : z % 4 == 0 ? Room.Madder : Room.Walnut;
                    c.Box(-43, h + 1, z, -40, h + 6 + (z + h) % 3, z + 2, book);
                    c.Box(-41, h + 2, z, -40, h + 3, z + 2, Room.Brass);
                }
            }
            Bound(-50, 23, -39, 34, 90, y);
            Table(-42, 34, -10, 48, y + 13, y);
            Table(23 + east, -65, 40 + east, -53, y + 11, y);
            // Upholstered settle and a tea tray facing the open doors.
            Table(-47, -18, -34, 21, y + 7, y);
            c.Box(-47, y + 7, -18, -35, y + 9, 21, Room.Green);
            c.Box(-47, y + 8, -18, -44, y + 19, 21, Room.Green);
            foreach (int z in (int[])[-18, 18])
                c.Box(-47, y + 8, z, -34, y + 14, z + 3, Room.Walnut);
            Table(-21, -12, -8, 9, y + 9, y);
            Frame(new(c, -51, true, 1), 3, y + 20, 30, 16);
        }
    }
}
