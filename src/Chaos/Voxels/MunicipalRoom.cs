using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // The municipal standard is an uninterrupted operating aisle between
    // the window machines and a glazed service room. Keep the paving at
    // the street threshold all the way to the far side of the building.
    private sealed class MunicipalRoom(CubeCanvas c, ShopPartition wall)
    {
        private readonly int east = c.Plan.East;
        private readonly int rear = c.Plan.Rear;

        private void Bound(int x, int z, int u, int v, int y) =>
            c.RoomBounds.Add((new(x, 2, z), new(u, y, v)));

        internal void Furnish()
        {
            int right = 49 + east, back = 37 + rear;
            c.Box(-51, 0, -37, right + 1, 2, back + 1, Room.Paving);
            for (int z = -35; z < back; z++)
            {
                foreach (int x in (int[])[-50, right])
                {
                    c.Box(x, 2, z, x + 1, 38, z + 1, Room.Lime);
                    c.Box(x, 2, z, x + 1, 13, z + 1, z % 6 == 0 ? Clinker : Tile);
                    c.Set(x, 13, z, Porcelain);
                }
            }
            c.Box(-49, 2, back, right, 38, back + 1, Room.Lime);
            c.Box(-49, 2, back, right, 13, back + 1, Tile);
            c.Box(-49, 13, back, right, 14, back + 1, Porcelain);
            foreach (int x in (int[])[-24, c.Plan.EastWindow])
            {
                c.Box(x - 11, 14, back - 2, x + 12, 31, back + 1, CastIron);
                c.Box(x - 9, 15, back - 2, x + 10, 30, back + 6, 0);
                c.Box(x - 9, 15, back + 3, x + 10, 30, back + 4, ClearGlass);
                for (int i = -5; i <= 5; i += 5)
                    c.Box(x + i, 15, back + 3, x + i + 1, 30, back + 4, CastIron);
                c.Box(x - 9, 23, back + 3, x + 10, 24, back + 4, CastIron);
            }
            // One can see along the whole shift through the end windows.
            // Keep the paired pressure risers outside the glass.
            foreach (int side in (int[])[-1, 1])
            {
                int x = side < 0 ? -56 : 54 + east;
                var face = new QuayFace(c, x, true, side);
                face.Box(-32, 14, -7, -4, 36, 3, 0);
                face.Box(-32, 14, -2, -4, 36, -1, ClearGlass);
                for (int z = -32; z < -4; z += 7) face.Box(z, 14, -3, z + 1, 36, 1, CastIron);
                face.Box(-32, 27, -3, -4, 28, 1, CastIron);
                face.Box(-33, 13, -7, -3, 14, 1, Patina);
            }
            // Open trusses over the machines. A flat, lower ceiling over
            // the desks lets the two floors read separately from outside.
            c.Box(-51, 40, wall.At, right + 1, 43, back + 1, CastIron);
            for (int z = -31; z <= wall.At; z += 15)
            {
                c.Box(-51, 40, z, right + 1, 44, z + 2, CastIron);
                c.Box(-51, 39, z - 1, right + 1, 40, z + 3, Patina);
            }
            for (int i = 0; i < c.Plan.MachineBays; i++)
                Bay(ShiftMotion.BayX(c.Plan, i));
            for (int bay = 1; bay < c.Plan.MachineBays - 1; bay++)
                Lamp(ShiftMotion.BayX(c.Plan, bay), -14, 39);
            foreach (int x in (int[])[-23, 20 + east])
            {
                Lamp(x, -14, 39);
                Lamp(x, 20 + rear, 40);
            }
            Divider(-50, wall.Start);
            Divider(wall.End, right);
            c.Box(wall.Start, 34, wall.At, wall.End, 40, wall.Back, CastIron);
            c.Box(wall.Start, 34, wall.At, wall.End, 35, wall.Back, Copper);
            switch (c.Plan.RoomLayout)
            {
                case "pump": Pressure(); break;
                case "lift": Store(); break;
                case "exchange": Switches(); break;
            }
        }

        private void Lamp(int x, int z, int ceiling)
        {
            // Keep the shade and bulb above a standing head along the aisle.
            c.Box(x, 38, z, x + 1, ceiling + 1, z + 1, CastIron);
            c.Box(x - 2, 37, z - 2, x + 3, 39, z + 3, Patina);
            c.Box(x - 4, 36, z - 4, x + 5, 37, z + 5, Patina);
            c.Box(x - 2, 34, z - 2, x + 3, 36, z + 3, LamplitGlass);
        }

        private void Divider(int start, int end)
        {
            Bound(start, wall.At, end, wall.Back, 40);
            c.Box(start, 2, wall.At, end, 40, wall.Back, Clinker);
            c.Box(start, 4, wall.At, end, 12, wall.Back, Tile);
            c.Box(start, 12, wall.At - 1, end, 13, wall.Back + 1, Porcelain);
            c.Box(start, 34, wall.At, end, 37, wall.Back, CastIron);
            c.Box(start + 2, 14, wall.At, end - 2, 33, wall.Back, 0);
            for (int x = start + 2; x < end - 2; x++)
            for (int y = 14; y < 33; y++)
                c.Set(x, y, wall.At + 2, (x - start) % 9 == 0 || y == 27 ? CastIron : ClearGlass);
        }

        private void Bay(int x)
        {
            // A recessed foot grating and a porcelain stripe mark the safe
            // side of the moving equipment. Keep the entire row behind it clear.
            int a = x - 15, b = x + 16;
            Bound(a, -37, b, -29, 18);
            c.Box(a, 2, -37, b, 8, -29, Clinker);
            c.Box(a, 8, -37, b, 9, -29, Patina);
            c.Box(a, 1, -28, b, 2, -25, CastIron);
            for (int u = a; u < b; u += 2) c.Box(u, 1, -28, u + 1, 2, -25, Pitch);
            c.Box(a, 1, -14, b, 2, -13, Tile);
            foreach (int u in (int[])[a, b - 2])
            {
                c.Box(u, 9, -31, u + 2, 20, -29, CastIron);
                c.Box(u, 17, -31, u + 2, 19, -29, Porcelain);
            }
            c.Box(a, 19, -30, b, 20, -29, Copper);
            if (c.Plan.Form.Urban == "lift" && x > 0)
            {
                for (int u = a; u < b; u += 4) c.Box(u, 9, -32, u + 1, 26, -31, CastIron);
                c.Box(a, 25, -32, b, 26, -31, Patina);
                return;
            }
            if (c.Plan.Form.Urban == "exchange")
            {
                // Four porcelain relay housings, with a brass key at the
                // working edge and a live contact over the distributor.
                c.Box(a, 9, -37, b, 15, -29, Room.Green);
                c.Box(a, 15, -37, b, 16, -29, Room.Walnut);
                c.Box(a, 34, -53, b, 37, -48, Tile);
                c.Box(a, 35, -54, b, 36, -53, Charge);
                foreach (int u in (int[])[x - 8, x + 8])
                {
                    c.Box(u - 2, 15, -39, u + 3, 26, -36, CastIron);
                    c.Box(u - 3, 22, -37, u + 4, 27, -34, Copper);
                    c.Box(u - 2, 23, -35, u + 3, 26, -33, Tile);
                    c.Box(u - 4, 16, -34, u + 5, 17, -30, Porcelain);
                    c.Box(u, 17, -34, u + 1, 18, -30, Copper);
                    c.Box(u - 1, 18, -32, u + 2, 19, -30, Pitch);
                    c.Box(u - 3, 8, -61, u + 4, 11, -57, Patina);
                    c.Box(u, 36, -51, u + 1, 48, -50, Copper);
                }
                return;
            }
            c.Box(x - 4, 9, -41, x + 5, 13, -36, Patina);
            c.Box(x - 2, 12, -40, x + 3, 25, -37, CastIron);
            c.Box(x - 4, 22, -41, x + 5, 28, -36, Copper);
            c.Box(x - 3, 23, -42, x + 4, 27, -36, Pitch);
        }

        private void Counter(int x, int z, int u, int v, int y, uint top = Room.Walnut)
        {
            Bound(x, z, u, v, y);
            c.Box(x, 2, z, u, 4, v, CastIron);
            c.Box(x + 1, 4, z + 1, u - 1, y - 2, v - 1, Room.Green);
            c.Box(x, y - 2, z, u, y - 1, v, Patina);
            c.Box(x, y - 1, z, u, y, v, top);
        }

        private void Pressure()
        {
            Counter(2, 17 + rear, 35, 29 + rear, 15);
            Counter(39, 7, 47, 27, 9);
            for (int i = 0; i < c.Plan.MachineBays - 2; i++)
            {
                int x = 54 + i * 39;
                Counter(x, 18 + rear, x + 30, 30 + rear, 13, Patina);
                for (int k = 0; k < 4; k++)
                {
                    int u = x + 3 + k * 7;
                    c.Box(u, 13, 23 + rear, u + 3, 41, 26 + rear, Copper);
                    c.Box(u - 1, 18, 22 + rear, u + 4, 32, 27 + rear, CastIron);
                    c.Box(u, 20, 21 + rear, u + 3, 31, 22 + rear, Tile);
                    c.Box(u, 20, 21 + rear, u + 3, 22 + (i + k * 3) % 9, 22 + rear, Charge);
                }
            }
            Bound(-49, 7, -37, 34 + rear, 40);
            c.Box(-48, 5, 7, -43, 36, 34 + rear, Tile);
            for (int i = 0; i < 3; i++)
            {
                int z = 14 + 12 * i;
                c.Box(-45, 2, z - 2, -40, 41, z + 3, Patina);
                foreach (int h in (int[])[7, 17, 32])
                    c.Box(-46, h, z - 3, -39, h + 2, z + 4, Copper);
                for (int y = -5; y <= 5; y++)
                for (int j = -5; j <= 5; j++)
                {
                    int d = y * y + j * j;
                    if (d > 26) continue;
                    c.Box(-43, 25 + y, z + j, -37, 26 + y, z + j + 1, CastIron);
                    if (d < 18) c.Set(-37, 25 + y, z + j, Porcelain);
                }
                for (int y = 0; y <= 3; y++) c.Set(-37, 25 + y, z + (i - 1) * y, Pitch);
                c.Box(-43, 11, z - 1, -36, 13, z + 1, Copper);
                c.Box(-37, 10, z - 4, -36, 12, z + 4, Room.Madder);
            }
        }

        private void Store()
        {
            Counter(16 + east, 16 + rear, 44 + east, 30 + rear, 16);
            Counter(-21, 22 + rear, 10, 32 + rear, 9);
            Bound(-49, 9, -32, 34 + rear, 39);
            foreach (int z in (int[])[9, 28, 47])
                c.Box(-47, 2, z, -33, 40, z + 2, CastIron);
            foreach (int y in (int[])[5, 16, 27])
            {
                c.Box(-49, y, 9, -32, y + 2, 49, Patina);
                for (int i = 0; i < 4; i++)
                {
                    if (i == y % 4) continue;
                    int z = 12 + 9 * i, top = y + (i % 2 == 0 ? 9 : 7);
                    c.Box(-46, y + 2, z, -34, top, z + 7, Planks);
                    c.Box(-46, y + 2, z + 3, -33, top + 1, z + 4, CastIron);
                    c.Box(-34, y + 3, z, -33, y + 6, z + 3, Room.Linen);
                }
            }
        }

        private void Switches()
        {
            Counter(-33, 12, 3, 25, 15);
            Counter(19, 24 + rear, 45, 33 + rear, 9);
            Bound(-46, 26 + rear, 13, 37 + rear, 39);
            c.Box(-46, 2, 28 + rear, 13, 38, 37 + rear, Room.Walnut);
            for (int x = -44; x < 10; x += 11)
            {
                c.Box(x, 11, 27 + rear, x + 9, 36, 30 + rear, Pitch);
                c.Box(x, 31, 26 + rear, x + 9, 34, 28 + rear, Porcelain);
                for (int y = 13; y < 30; y += 4)
                for (int u = x + 1; u < x + 9; u += 3)
                    c.Box(u, y, 26 + rear, u + 1, y + 1, 28 + rear, y == 25 && u == x + 4 ? Phosphor : Copper);
                c.Box(x, 8, 25 + rear, x + 9, 10, 30 + rear, Patina);
            }
        }
    }
}
