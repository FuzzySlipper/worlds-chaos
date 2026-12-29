using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // The street, workshop and roof are one editable volume. A tall wall
    // carries the upper storey even where a court interrupts the joists.
    private sealed class HeightsInterior(CubeCanvas c, ShopPartition wall)
    {
        private readonly uint field = c.Plan.RoomLayout switch
        {
            "raincourt" or "dyeworks" => BlueGreen, "signal" => Oxblood, _ => RedEarth
        };

        private void Bound(int x, int z, int u, int v, int height) =>
            c.RoomBounds.Add((new(x, 2, z), new(u, height, v)));

        internal void Furnish()
        {
            HeightsTrim(c);
            // Continue the painted skirting around the returns. The jambs
            // and the corner posts stay dark against the lime plaster.
            foreach (int x in (int[])[-49, 47 + c.Plan.East])
            {
                c.Box(x, 3, -34, x + 1, 10, 35 + c.Plan.Rear, field);
                c.Box(x, 10, -34, x + 1, 11, 35 + c.Plan.Rear, Maize);
            }
            Bound(-50, -6, -37, 22, 40);
            int end = wall.Spine ? 37 + c.Plan.Rear : 49 + c.Plan.East;
            int start = wall.Spine ? -36 : -39;
            Pier(start, wall.Start);
            Portal(wall.Start, wall.End);
            if (c.Plan.RoomLayout == "cacao")
            {
                Pier(wall.End, 21);
                Portal(21, 38);
                Pier(38, end);
            }
            else Pier(wall.End, end);

            switch (c.Plan.RoomLayout)
            {
                case "raincourt": RainCourt(); break;
                case "cacao": Exchange(); break;
                case "dyeworks": DyeWorks(); break;
                case "signal": Dispatch(); break;
            }
        }

        private void Course(int a, int bottom, int b, int top, uint slot, int lip = 0)
        {
            if (wall.Spine) c.Box(wall.At - lip, bottom, a, wall.Back + lip, top, b, slot);
            else c.Box(a, bottom, wall.At - lip, b, top, wall.Back + lip, slot);
        }

        private void Pier(int a, int b)
        {
            if (wall.Spine) Bound(wall.At - 1, a, wall.Back + 1, b, 42);
            else Bound(a, wall.At - 1, b, wall.Back + 1, 42);
            Course(a, 2, b, 42, Limestone);
            Course(a, 2, b, 5, Basalt, 1);
            Course(a, 5, b, 11, field, 1);
            Course(a, 11, b, 12, Maize, 1);
            Course(a, 13, b, 31, Room.Lime);
            foreach (int x in (int[])[a + 1, b - 3])
                Course(x, 12, x + 2, 33, field, 1);
            Lintel(a, b);
        }

        private void Lintel(int a, int b)
        {
            Course(a, 32, b, 34, Ironwood, 1);
            Course(a, 34, b, 40, field, 1);
            Course(a, 40, b, 42, Limestone, 2);
            for (int x = a; x < b; x++)
            {
                int h = Math.Abs((x - a) % 12 - 6) / 2;
                Course(x, 35 + h, x + 1, 37 + h, Room.Linen, 1);
            }
        }

        private void Portal(int a, int b)
        {
            // Step in above shoulder height. A strip of dark wood shows
            // the short span the last pair of corbels actually bridges.
            for (int j = 0; j < 4; j++)
            {
                int over = 2 * j + 2, y = 26 + 2 * j;
                Course(a, y, a + over, y + 2, Limestone);
                Course(b - over, y, b, y + 2, Limestone);
            }
            Lintel(a, b);
            int mid = (a + b) / 2;
            Course(mid - 3, 33, mid + 3, 41, Maize, 2);
            Course(mid - 1, 35, mid + 1, 39, field, 2);
            // A pair of corner stones under the last corbel.
            foreach (int edge in (int[])[a, b - 3]) Course(edge, 25, edge + 3, 27, field);
        }

        // Carry a lined opening through every intervening slab. The coping
        // stands above the roof finish, including the reservoir's waterline.
        private void Sky(int x, int z, int u, int v, int roof)
        {
            c.HollowBox(x - 3, 38, z - 3, u + 3, roof + 2, v + 3, 3, ShellLime);
            c.Box(x, 38, z, u, roof + 2, v, 0);
            c.HollowBox(x - 4, 36, z - 4, u + 4, 39, v + 4, 4, Ironwood);
            c.HollowBox(x - 3, 39, z - 3, u + 3, 41, v + 3, 3, field);
            c.HollowBox(x - 4, roof + 2, z - 4, u + 4, roof + 4, v + 4, 4, Limestone);
        }

        private void Plinth(int x, int z, int u, int v, int top, uint facing, uint cap = Limestone)
        {
            Bound(x, z, u, v, top);
            c.Box(x, 2, z, u, 4, v, Basalt);
            c.Box(x + 1, 4, z + 1, u - 1, top - 2, v - 1, facing);
            c.Box(x, top - 2, z, u, top, v, cap);
        }

        // The larger wheels need two-cell rims and stepped spokes.
        // Corner contact alone leaves loose pieces when the wall breaks.
        private void Wheel(int x, int y, int z, int radius, uint rim)
        {
            int inner = radius - (radius > 6 ? 2 : 1);
            for (int i = -radius; i <= radius; i++)
            for (int j = -radius; j <= radius; j++)
            {
                int d = i * i + j * j;
                if (d > radius * radius) continue;
                bool edge = d >= inner * inner;
                int diagonal = Math.Abs(i) - Math.Abs(j);
                if (edge || i == 0 || j == 0 || radius > 6 && diagonal is 0 or 1)
                    c.Box(x - 1, y + i, z + j, x + (edge ? 2 : 1), y + i + 1, z + j + 1, edge ? rim : Bronze);
            }
            c.Box(x - 2, y - 1, z - 1, x + 2, y + 2, z + 2, Ironwood);
        }

        private void RainCourt()
        {
            Sky(-15, -12, 24, 12, 66);
            // The collector at the lip drains into a stepped settling pool.
            Plinth(8, -10, 29, 10, 7, BlueGreen);
            c.HollowBox(10, 7, -8, 27, 9, 8, 2, BlueGreen);
            c.Box(12, 7, -6, 25, 8, 6, Lagoon);
            for (int z = -4; z <= 4; z += 4)
                c.Box(16 + z, 7, z, 21 + z, 8, z + 1, Room.Glaze);
            Bound(25, -9, 29, -5, 42);
            c.Box(25, 8, -9, 29, 62, -5, Bronze);
            foreach (int y in (int[])[10, 21, 34, 52])
                c.Box(24, y, -10, 30, y + 2, -4, Basalt);
            c.Box(17, 17, -9, 26, 21, -5, Bronze);
            c.Box(17, 14, -9, 21, 18, -5, Bronze);
            c.Box(16, 14, -10, 22, 16, -4, Basalt);
            c.Box(18, 8, -8, 20, 14, -6, Lagoon);
            // A shutoff wheel on the dry side, just above the pipe collar.
            c.Box(21, 26, -8, 26, 28, -6, Basalt);
            Wheel(21, 27, -7, 5, RedEarth);
            // Three shallow treads up to the inspection walk. Leave the
            // walk to the keeper's gallery at the original floor height.
            for (int i = 0; i < 3; i++)
            {
                int x = 31 + i * 6, y = 4 + 2 * i;
                Bound(x, -25, x + 6, 14, y);
                c.Box(x, 2, -25, x + 6, y, 14, i == 1 ? TerraceStone : Limestone);
                c.Box(x, y - 2, -25, x + 1, y - 1, 14, BlueGreen);
            }
            Bound(49, -25, 56, 14, 8);
            c.Box(49, 2, -25, 56, 8, 14, Limestone);
            Course(10, 14, 45, 30, 0);
            Course(9, 12, 46, 14, TerraceStone, 2);
            for (int x = 15; x < 43; x += 7) Course(x, 14, x + 2, 30, BlueGreen, -2);
            Plinth(-45, -33, -15, -22, 9, BlueGreen);
            Plinth(-41, 38, -11, 48, 12, BlueGreen);
            Plinth(7, 37, 50, 48, 14, BlueGreen, Ironwood);
            for (int x = 10; x < 31; x += 3)
                c.Box(x, 14, 38, x + 1, 15, x % 2 == 0 ? 45 : 42, Bronze);
        }

        private void Exchange()
        {
            Sky(25, -26, 47, -3, 59);
            Plinth(-46, -33, -14, -23, 9, RedEarth);
            // A beam balance and two bronze pans sit on the counting stone.
            Plinth(-36, 26, 6, 40, 16, RedEarth);
            c.Box(-12, 16, 34, -9, 32, 37, Ironwood);
            c.Box(-24, 28, 32, 3, 30, 35, Bronze);
            c.Box(-13, 27, 31, -8, 32, 34, Basalt);
            c.Box(-11, 28, 30, -10, 31, 31, Maize);
            foreach (int x in (int[])[-21, -1])
            {
                const int y = 20;
                for (int i = 0; i < 4; i++)
                    foreach (int s in (int[])[-1, 1])
                        c.Box(x + s * i, 26 - 2 * i, 33, x + s * i + 1, 29 - 2 * i, 34, Ironwood);
                c.Box(x - 4, y, 30, x + 5, y + 1, 37, Bronze);
                c.Box(x - 3, y - 1, 31, x + 4, y, 36, Bronze);
                if (x < 0) c.Box(x - 2, y + 1, 31, x + 3, y + 3, 36, Oxblood);
            }
            Plinth(22, -32, 53, -14, 11, Limestone, Ironwood);
            for (int i = 0; i < 2; i++)
            {
                int x = 23 + i * 15;
                c.HollowBox(x, 11, -31, x + 13, 14, -15, 1, Timber);
                for (int a = 1; a < 12; a++)
                for (int b = 1; b < 15; b++)
                    c.Box(x + a, 11, -31 + b, x + a + 1, 13 + (a * b + b) % 2, -30 + b,
                        (a * 7 + b * 3) % 5 == 0 ? RedEarth : i == 0 ? Oxblood : Room.Walnut);
            }
            Plinth(24, 22, 54, 40, 8, RedEarth);
            for (int x = 25; x <= 42; x += 14)
            {
                Bale(c, x, 8, 24, 13, 8);
                Bale(c, x, 8, 32, 13, 8);
            }
            Bale(c, 32, 16, 28, 13, 7);
        }

        private void DyeWorks()
        {
            Sky(-12, 18, 32, 41, 114);
            Plinth(-45, -33, -14, -23, 9, RedEarth);
            Plinth(13, -33, 51, -18, 14, BlueGreen, Ironwood);
            for (int i = 0; i < 3; i++)
                c.Box(33 + i, 14 + i * 2, -30, 46 + i, 16 + i * 2, -20,
                    i switch { 0 => Maize, 1 => RedEarth, _ => Lagoon });
            // A long opening above the low wall. Fresh lengths hang in
            // the shaft with daylight between them, clear of the dye baths.
            Course(6, 11, 49, 32, 0);
            Course(4, 10, 51, 12, Limestone, 2);
            c.Box(-18, 38, 32, 39, 40, 35, Ironwood);
            for (int i = 0; i < 3; i++)
            {
                int x = -12 + i * 15;
                uint dye = i switch { 0 => RedEarth, 1 => Maize, _ => Lagoon };
                int hem = 17 + i % 2 * 5;
                c.Box(x, hem, 33, x + 12, 40, 34, dye);
                c.Box(x, hem + 1, 33, x + 12, hem + 2, 34, ShellLime);
                for (int u = 0; u < 12; u++)
                for (int y = 0; y < 11; y++)
                {
                    int d = Math.Abs(6 - u) + Math.Abs(y - 5);
                    if (d is 3 or 5) c.Set(x + u, 26 + y, 33, SunCloth);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                int x = -9 + i * 19;
                Plinth(x, 33, x + 17, 49, 10, BlueGreen);
                c.HollowBox(x + 1, 10, 34, x + 16, 12, 48, 2, Ironwood);
                c.Box(x + 3, 10, 36, x + 14, 11, 46, i switch { 0 => Oxblood, 1 => Maize, _ => Lagoon });
            }
        }

        private void Dispatch()
        {
            Plinth(-43, -32, -14, -21, 9, RedEarth);
            Plinth(-39, 33, 5, 48, 15, Oxblood, Ironwood);
            // A dark chart recess on a red spine, with paired bronze
            // transmission rods continuing up to the foot of the mast.
            Course(-31, 12, -6, 31, Ironwood, 1);
            Course(-29, 14, -8, 29, Room.Inset, 1);
            foreach (int z in (int[])[-23, -6])
            {
                c.Box(3, 34, z, 6, 40, z + 3, Basalt);
                c.Box(4, 37, z + 1, 45, 39, z + 2, Bronze);
                c.Box(4, 38, z + 1, 6, 63, z + 2, Bronze);
                c.Box(4, 61, z + 1, 6, 63, 0, Bronze);
                c.Box(42, 23, z - 1, 51, 26, z + 2, Basalt);
                Wheel(43, 24, z, 8, Room.Brass);
                c.Box(43, 32, z, 45, 39, z + 1, Bronze);
            }
            c.Box(4, 61, -1, 6, 114, 1, Bronze);
            Plinth(23, -32, 52, -3, 13, Oxblood, Ironwood);
            Bound(49, -31, 55, 4, 36);
            Bound(42, -31, 49, 3, 39);
            for (int i = 0; i < 6; i++)
            {
                int x = 26 + i * 4, z = i % 3 == 0 ? -8 : -14;
                c.Box(x, 13, -18, x + 2, 14, -5, Basalt);
                c.Box(x, 14, z, x + 2, 18, z + 2, Bronze);
                c.Box(x - 1, 18, z, x + 3, 20, z + 2, i % 2 == 0 ? Ironwood : PitchBlack);
                c.Box(x, 13, -5, x + 2, 14, -4, i % 2 == 0 ? RedEarth : SunCloth);
            }
            // The little flag case sits beyond the sweep of the wheels.
            c.Box(49, 2, -31, 55, 36, 4, Ironwood);
            Plinth(43, 5, 55, 43, 13, RedEarth);
            for (int i = 0; i < 5; i++)
            {
                int z = 8 + i * 6;
                uint cloth = i switch { 1 => RedEarth, 3 => Room.Indigo, _ => SunCloth };
                c.Box(44, 13, z, 53, 15 + z % 4, z + 4, cloth);
                c.Box(47, 13, z, 48, 16 + z % 4, z + 4, Ironwood);
            }
        }
    }
}
