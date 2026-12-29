using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // All plans keep the doorway, rear window bays, chimney and model origin.
    // The axes run east and inland, in architectural cells from the sill.
    private sealed class PorteRoom(CubeCanvas c)
    {
        private readonly int east = c.Plan.East;
        private readonly int rear = c.Plan.Rear;

        internal void Furnish()
        {
            Stove();
            switch (c.Plan.Form.Urban)
            {
                case "customs": Customs(); break;
                case "packet": Packet(); break;
                case "baths": Baths(); break;
                case "yali": Residence(); break;
                case "coffee": Coffee(); break;
                case "mercer": Mercer(); break;
                case "chandler": Chandler(); break;
            }
        }

        // The isolated latch study uses boxes. The live town takes collision
        // directly from the occupied cells, including any fresh damage.
        private void Solid(int x, int z, int u, int v, int top) =>
            c.RoomBounds.Add((new(x, 2, z), new(u, top, v)));

        private void Stove()
        {
            Solid(-50, -6, -37, 22, 41);
            bool plain = c.Plan.Form.Urban is "packet" or "chandler" or "customs";
            c.Box(-49, 22, -3, -40, 40, 20, Room.Walnut);
            for (int y = 4; y < 38; y++)
                for (int z = -4; z <= 20; z++)
                {
                    if (y < 18 && z is >= 1 and <= 15) continue;
                    int a = (z + 4) % 5, b = (y - 3) % 5;
                    uint colour = plain ? (b == 0 ? Room.Walnut : Room.Brick)
                        : a == 0 || b == 0 ? Room.Green : a == 2 && b == 2 ? Room.Ochre
                        : ((z + 4) / 5 + (y - 3) / 5) % 2 == 0 ? StoveTile : Room.Glaze;
                    c.Box(-43, y, z, -39, y + 1, z + 1, colour);
                }
            c.Box(-40, 4, 0, -38, 18, 1, Bilge);
            c.Box(-40, 4, 16, -38, 18, 17, Bilge);
            c.Box(-40, 17, 0, -38, 19, 17, Bilge);
            foreach (int y in (int[])[21, 36])
            {
                c.Box(-50, y, -5, -37, y + 2, 22, plain ? Room.Slate : Room.Linen);
                c.Box(-50, y + 2, -4, -38, y + 3, 21, plain ? Bilge : Room.Green);
            }
        }

        private void Counter(int x, int z, int u, int v, int top, uint panel, uint surface = Room.Oak)
        {
            Solid(x, z, u, v, top);
            c.Box(x + 1, 2, z + 1, u - 1, top - 1, v - 1, panel);
            c.Box(x, 2, z, u, 4, v, Room.Frame);
            for (int a = x + 1; a < u - 1; a += 9)
                c.Box(a, 4, z, a + 1, top - 2, z + 1, Room.Frame);
            c.Box(x, top - 2, z, u, top - 1, v, Room.Frame);
            c.Box(x, top - 1, z, u, top, v, surface);
        }

        private void Table(int x, int z, int u, int v, int top)
        {
            Solid(x, z, u, v, top);
            foreach (int a in (int[])[x + 1, u - 3])
                foreach (int b in (int[])[z + 1, v - 3])
                    c.Box(a, 2, b, a + 2, top - 1, b + 2, Room.Walnut);
            c.Box(x + 1, top - 3, z + 1, u - 1, top - 1, v - 1, Room.Frame);
            c.Box(x, top - 1, z, u, top, v, Room.Oak);
        }

        private void Divan(int x, int end, int z, uint cloth, bool againstFront = false)
        {
            Counter(x, z, end, z + 10, 9, Room.Walnut);
            c.Box(x, 9, z, end, 11, z + 10, cloth);
            c.Box(x, 7, z, end, 8, z + 1, Room.Ochre);
            int back = z + (againstFront ? 0 : 8);
            c.Box(x, 11, back, end, 15, back + 2, cloth);
            for (int i = x + 2; i + 9 < end; i += 13)
            {
                int pillow = z + (againstFront ? 1 : 5);
                int band = z + (againstFront ? 5 : 4);
                c.Box(i, 11, pillow, i + 9, 15, pillow + 4, i % 2 == 0 ? Room.Indigo : Room.Madder);
                c.Box(i + 3, 11, band, i + 5, 14, band + 1, Room.Ochre);
            }
        }

        private void Chest(int x, int z, int w, int d, int y = 2)
        {
            if (y == 2) Solid(x, z, x + w, z + d, 13);
            c.Box(x, y, z, x + w, y + 10, z + d, Room.Oak);
            c.Box(x, y + 7, z, x + w, y + 8, z + d, Room.Frame);
            foreach (int a in (int[])[x + 2, x + w - 3])
                c.Box(a, y, z, a + 1, y + 11, z + d, Bilge);
            c.Box(x + w / 2 - 1, y + 5, z - 1, x + w / 2 + 2, y + 8, z + 1, Room.Brass);
        }

        private void Frieze(int x, int end, uint field)
        {
            for (int i = x; i < end; i++)
            {
                c.Box(i, 32, 35 + rear, i + 1, 37, 37 + rear, field);
                c.Set(i, 32 + Math.Abs(i % 8 - 4) % 4, 35 + rear, Room.Ochre);
                c.Set(i, 37, 35 + rear, Room.Frame);
            }
        }

        private void Customs()
        {
            // Enter on the public side of an L. The inspection end stays
            // open for trunks, with a clerk's grille across the other half.
            Counter(5, -10, 48 + east, 2, 17, Room.Green);
            Counter(40 + east, 1, 48 + east, 29 + rear, 17, Room.Green);
            int right = 45 + east;
            for (int x = 24; x <= right; x += 3)
                c.Box(x, 17, -5, x + 1, 36, -4, Room.Brass);
            c.Box(28, 17, -5, 40, 25, -4, 0);
            foreach (int x in (int[])[22, right - 1])
                c.Box(x, 17, -6, x + 3, 42, -3, Room.Walnut);
            c.Box(21, 33, -7, right + 3, 37, -2, Room.Walnut);
            c.Box(21, 33, -8, right + 3, 34, -7, Room.Brass);
            c.Box(25, 35, -8, right, 36, -7, Room.Brass);
            c.Box(25, 17, -8, 30, 18, -3, Room.Madder);
            c.Box(26, 18, -7, 29, 22, -4, Room.Brass);
            c.Box(25, 21, -8, 30, 23, -3, Room.Frame);
            Chest(-46, -31, 17, 13);
            Chest(-44, -30, 13, 10, 13);
            Chest(-35, -18, 14, 10);
            // Sorted manifests, within reach only on the staff side.
            int edge = 48 + east;
            c.Box(edge - 1, 17, 2, edge, 36, 30 + rear, Room.Inset);
            for (int z = 2; z < 29 + rear; z += 7)
            {
                c.Box(edge - 6, 17, z, edge, 36, z + 1, Room.Walnut);
                for (int y = 17; y < 35; y += 6)
                {
                    c.Box(edge - 5, y, z, edge, y + 1, z + 7, Room.Walnut);
                    if ((y + z) % 5 == 0) continue;
                    c.Box(edge - 5, y + 1, z + 1, edge - 1, y + 4, z + 6,
                        (z + y) % 3 == 0 ? Room.Ochre : Room.Linen);
                    c.Box(edge - 6, y + 1, z + 3, edge - 5, y + 4, z + 4, Room.Madder);
                }
            }
            Divan(8, 36 + east, 25 + rear, Room.Green);
            Frieze(-48, 47 + east, Room.Green);
        }

        private void Packet()
        {
            // The ticket wicket runs across the back. Benches face one
            // another across a luggage aisle wide enough for a handcart.
            int z = 13 + rear;
            Counter(-22, z, 47 + east, z + 10, 17, Room.Walnut);
            for (int bay = 0; bay < 3; bay++)
            {
                int mid = c.Plan.Wicket(bay);
                int a = mid - c.Plan.WicketPitch / 2, b = a + c.Plan.WicketPitch - 2;
                c.Box(a, 17, z + 4, a + 3, 42, z + 7, Room.Green);
                c.Box(a + 3, 17, z + 4, b, 32, z + 7, Room.Inset);
                c.Box(mid - 5, 17, z + 3, mid + 7, 26, z + 8, 0);
                c.Box(a + 4, 26, z + 3, b - 1, 27, z + 4, Room.Brass);
                for (int j = 0; j <= bay; j++)
                    c.Box(mid - bay * 2 + j * 4, 28, z + 3, mid + 2 - bay * 2 + j * 4, 31, z + 4, Room.Linen);
            }
            c.Box(-22, 32, z + 3, 47 + east, 35, z + 8, Room.Walnut);
            // Suspended in front of the ticket windows, well above the queue.
            c.Box(-2, 37, z - 1, 1, 42, z + 1, Room.Frame);
            for (int x = -6; x <= 6; x++)
                for (int y = -6; y <= 6; y++)
                {
                    int r = x * x + y * y;
                    if (r > 39) continue;
                    c.Box(x - 1, 35 + y, z - 3, x, 36 + y, z + 1, Room.Green);
                    uint ink = r > 27 ? Room.Brass :
                        x == 0 && y >= 0 || x == y && x >= -3 && x < 0 ? Room.Soot : Room.Linen;
                    c.Set(x - 1, 35 + y, z - 4, ink);
                }
            // A route board on the wall between the bench and luggage.
            c.Box(47 + east, 18, -27, 50 + east, 36, 6, Room.Walnut);
            c.Box(46 + east, 19, -26, 47 + east, 35, 5, Room.Inset);
            for (int y = 21; y <= 33; y += 3)
            {
                c.Box(45 + east, y, -24, 46 + east, y + 1, -20, Room.Ochre);
                c.Box(45 + east, y, -17, 46 + east, y + 1, -9 + y % 7, Room.Linen);
                c.Box(45 + east, y, 0, 46 + east, y + 1, 3, Room.Linen);
            }
            foreach (int x in (int[])[-31, 34 + east])
            {
                Table(x, -29, x + 9, -4, 9);
                int back = x < 0 ? x : x + 7;
                c.Box(back, 9, -29, back + 2, 16, -4, Room.Walnut);
                c.Box(back, 15, -30, back + 2, 16, -3, Room.Edge);
            }
            Chest(15, -31, 14, 10);
            Chest(23, -21, 12, 10);
            Chest(24, -20, 10, 8, 13);
        }

        private void Baths()
        {
            // Changing screens flank a tiled plunge. A bench and dry
            // duckboards lead round its foot to the folded linen.
            for (int x = -49; x < 49 + east; x++)
                for (int z = -35; z < 36 + rear; z++)
                    c.Set(x, 1, z, x % 6 == 0 || z % 6 == 0 ? Room.Slate : (x + z) % 12 == 4 ? Room.Glaze : Room.Linen);
            for (int x = -10; x <= 6; x++)
                for (int z = -35; z <= 4; z++) c.Set(x, 1, z, z % 3 == 0 ? Room.Frame : Room.Edge);
            Solid(10, -25, 45, 7, 11);
            for (int x = 10; x < 45; x++)
                for (int z = -25; z < 7; z++)
                {
                    int rim = Math.Min(Math.Min(x - 10, 44 - x), Math.Min(z + 25, 6 - z));
                    if (rim < 3)
                    {
                        c.Box(x, 2, z, x + 1, 10, z + 1, (x + z) % 5 == 0 ? Room.Green : StoveTile);
                        c.Set(x, 10, z, Room.Linen);
                    }
                    else c.Box(x, 2, z, x + 1, 8, z + 1, (x + z / 2) % 11 == 0 ? Room.Glaze : SeaGlass);
                }
            // One wall supplies the copper taps and ceramic backsplash.
            c.Box(46, 2, -26, 50 + east, 27, 9, Room.Green);
            for (int z = -25; z <= 6; z++)
                for (int y = 5; y <= 25; y++)
                    c.Set(45, y, z, (z + 25) % 5 == 0 || y % 5 == 0 ? StoveTile : Room.Glaze);
            c.Box(44, 26, -26, 50 + east, 28, 9, Room.Linen);
            for (int z = -18; z <= 0; z += 9)
            {
                c.Box(39, 16, z, 46, 18, z + 2, Room.Brass);
                c.Box(39, 14, z, 41, 18, z + 2, Room.Brass);
                c.Box(42, 18, z, 44, 20, z + 2, Room.Brass);
                c.Box(41, 20, z - 1, 45, 21, z + 3, Room.Frame);
            }
            Table(-40, -31, -22, -13, 11);
            for (int i = 0; i < 3; i++)
                c.Box(-38 + i, 11 + i * 2, -28 + i, -25, 13 + i * 2, -16, i == 1 ? Room.Indigo : Room.Linen);
            for (int i = 0; i < 3; i++)
            {
                int x = 5 + 13 * i, z = 24 + i % 2 * 2;
                Solid(x, z, x + 14, z + 3, 32);
                c.Box(x, 2, z, x + 2, 33, z + 3, Room.Green);
                c.Box(x + 1, 29, z, x + 14, 32, z + 3, Room.Green);
                c.Box(x + 2, 5, z + 1, x + 14, 29, z + 2, Room.Linen);
                for (int a = 3; a < 14; a += 4) c.Box(x + a, 6, z, x + a + 1, 28, z + 1, Room.Glaze);
                c.Box(x + 2, 11, z, x + 14, 13, z + 1, StoveTile);
            }
            Table(-37, 22 + rear, -9, 32 + rear, 9);
            Frieze(-48, 48, StoveTile);
        }

        private void Residence()
        {
            // A reception room with a screened sleeping alcove beyond.
            int z = 18 + rear;
            foreach (int x in (int[])[-43, -6, 30 + east])
            {
                Solid(x, z, x + 3, z + 3, 42);
                c.Box(x, 2, z, x + 3, 42, z + 3, Room.Walnut);
                c.Box(x - 1, 3, z - 1, x + 4, 7, z + 4, Room.Brass);
                c.Box(x - 1, 29, z - 1, x + 4, 34, z + 4, Room.Oak);
                for (int i = 0; i < 6; i++) c.Box(x - i, 32 + i, z, x + 3 + i, 34 + i, z + 3, Room.Walnut);
            }
            c.Box(-49, 37, z, 49 + east, 41, z + 3, Room.Walnut);
            Counter(-41, z + 3, -7, z + 18, 8, Room.Walnut);
            c.Box(-40, 8, z + 4, -8, 12, z + 17, Room.Linen);
            c.Box(-38, 12, z + 5, -31, 14, z + 16, Room.Indigo);
            for (int x = -30; x < -12; x++) c.Box(x, 11, z + 3, x + 1, 13, z + 18, x % 6 == 0 ? Room.Ochre : Room.Madder);
            Divan(15, 47 + east, -33, Room.Madder, againstFront: true);
            Table(18, -17, 40, -4, 11);
            Chest(35 + east, 3, 12, 17);
            Frieze(-48, 47 + east, Room.Madder);
        }

        private void Coffee()
        {
            // Three groups of low seats around an open service aisle.
            Divan(-45, 43, 25, Room.Madder);
            Divan(-45, -24, -33, Room.Indigo, againstFront: true);
            Table(-38, -17, -21, -6, 10);
            Counter(29, -34, 45, 14, 16, Room.Green);
            c.Box(30, 16, -33, 44, 17, 13, Room.Brass);
            c.Box(47, 16, -34, 49, 37, 14, Room.Inset);
            for (int y = 23; y <= 35; y += 6)
                c.Box(41, y, -34, 49, y + 1, 14, Room.Walnut);
            for (int z = -34; z <= 12; z += 15)
                c.Box(42, 16, z, 45, 36, z + 2, Room.Walnut);
            Table(-6, 13, 8, 24, 10);
            c.Box(-5, 10, 13, 7, 11, 24, Room.Brass);
            c.Box(-4, 11, 14, 6, 12, 23, Room.Walnut);
            Frieze(-48, 47, Room.Madder);
        }

        private void Mercer()
        {
            // Full-length cutting bench and brass measuring strip, with
            // bolts displayed on end against the wall and draped samples.
            Table(11, -25, 29, 6, 15);
            c.Box(11, 15, -25, 12, 16, 6, Room.Brass);
            for (int i = -24; i < 6; i += 4) c.Set(12, 15, i, Room.Frame);
            for (int i = 0; i < 3; i++) c.Box(17 + i, 15 + 2 * i, -21, 27, 17 + 2 * i, -11,
                i == 0 ? Room.Indigo : i == 1 ? Room.Linen : Room.Madder);
            Counter(37, -34, 48, 30, 8, Room.Walnut);
            uint[] dyes = [Room.Ochre, Room.Madder, Room.Indigo, Room.Glaze, Room.Linen, Room.Green];
            for (int i = 0; i < 12; i++)
            {
                int z = -32 + i * 5, h = 21 + (i * 7) % 9;
                c.Box(39, 8, z, 46, h, z + 4, dyes[i % 6]);
                c.Box(41, h, z + 1, 44, h + 1, z + 3, Room.Edge);
                c.Box(38, 12, z, 39, 14, z + 4, Room.Brass);
            }
            c.Box(-51, 35, 28, 50, 37, 30, Room.Walnut);
            foreach (int start in (int[])[-39, -24, 23])
                for (int x = 0; x < 13; x++)
                {
                    int h = (start < 0 ? 16 : 9) + (x == 0 || x == 12 ? 1 : 0);
                    uint colour = start < -30 ? Room.Indigo : start < 0 ? Room.Madder : Room.Green;
                    for (int y = h; y < 35; y++)
                    {
                        int d = Math.Abs(x - 6) + Math.Abs(y - (h + 35) / 2);
                        c.Set(start + x, y, 28, d is 4 or 8 || y == h + 2 || y == 32 ? Room.Ochre : colour);
                    }
                }
            Divan(-35, -8, 25, Room.Indigo);
            Chest(-44, -30, 15, 14);
        }

        private void Chandler()
        {
            // A wax pan and a rack of tapers hanging in pairs above it.
            Counter(-44, -33, -18, -12, 14, Room.Brick, Room.Slate);
            c.Box(-42, 14, -31, -20, 19, -15, Bilge);
            c.Box(-41, 19, -30, -21, 20, -16, Room.Wax);
            foreach (int x in (int[])[-43, -20])
                c.Box(x, 14, -32, x + 2, 38, -30, Room.Walnut);
            c.Box(-44, 35, -32, -42, 37, -14, Room.Walnut);
            c.Box(-43, 17, -32, -19, 18, -14, Room.Brass);
            for (int z = -31; z <= -16; z += 7)
            {
                c.Box(-44, 35, z, -18, 37, z + 2, Room.Walnut);
                for (int x = -40; x < -20; x += 4)
                {
                    int end = 22 + Math.Abs(x + z) % 4;
                    c.Box(x, end, z, x + 2, 34, z + 2, Room.Wax);
                    c.Box(x, 34, z, x + 1, 35, z + 1, Room.Soot);
                }
            }
            Counter(34, -26, 47, 30, 15, Room.Walnut);
            // Stock tied in bundles. Leave an empty run for wrapping.
            for (int z = -15; z < 28; z += 8)
            {
                int height = 22 + Math.Abs(z * 11) % 9;
                for (int x = 36; x < 45; x += 3)
                    for (int i = 0; i < 6; i += 3)
                    {
                        int h = height - (i + x) % 4;
                        c.Box(x, 15, z + i, x + 2, h, z + i + 2, Room.Wax);
                        c.Set(x, h, z + i, Room.Soot);
                    }
                c.Box(35, 17, z - 1, 45, 19, z + 6, z < 0 ? Room.Madder : Room.Ochre);
            }
            Chest(-42, 23, 21, 12);
            Table(5, 25, 30, 35, 12);
            // A drying rail over the packing table.
            c.Box(6, 34, 24, 29, 36, 26, Room.Walnut);
            foreach (int x in (int[])[7, 26]) c.Box(x, 35, 24, x + 2, 42, 26, Bilge);
            for (int x = 7; x < 27; x += 3)
            {
                c.Box(x, 32, 24, x + 1, 34, 25, Room.Soot);
                c.Box(x, 21 + x % 4, 24, x + 2, 32, 26, Room.Wax);
            }
        }
    }
}
