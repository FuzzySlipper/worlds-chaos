using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Viewed from the door, the space between the two back windows is
    // almost always visible. Put the trade there and its tools on the desk.
    private static void WorkingRoom(CubeCanvas c)
    {
        var p = c.Plan;
        var wall = c.Shift(p.DeskX, p.Rear);
        var desk = c.Shift(p.DeskX, p.DeskZ);
        if (p.DeadLabour)
        {
            // One standard bank of relays. A single charged line catches
            // the eye. Dark ceramic and copper carry the other circuits.
            wall.Box(-12, 11, 32, 11, 34, 37, Pitch);
            wall.Box(-11, 12, 31, 10, 33, 33, Patina);
            for (int i = 0; i < 5; i++)
            {
                int x = -9 + 4 * i;
                wall.Box(x, 17, 30, x + 2, 40, 31, Copper);
                wall.Box(x - 1, 15, 29, x + 3, 30, 32, Clinker);
                wall.Box(x, 20, 28, x + 2, 27, 30, i == 2 ? Charge : Tile);
                wall.Box(x, 17, 28, x + 2, 19, 29, Porcelain);
                wall.Box(x, 27, 28, x + 2, 29, 29, Copper);
            }
            wall.Box(-13, 12, 27, 12, 14, 34, Pitch);
            wall.Box(-6, 13, 26, 5, 14, 27, Copper);
            for (int x = -48; x < 47 + p.East; x++)
                for (int y = 3; y < 12; y++)
                    wall.Set(x, y, 35, x % 5 == 0 || y % 5 == 0 ? Clinker : Tile);
            desk.Box(3, 14, 9, 17, 16, 18, Pitch);
            desk.Box(4, 16, 10, 16, 17, 17, Patina);
            if (p.Form.Urban == "pump")
            {
                desk.Box(8, 17, 11, 11, 20, 14, Copper);
                for (int u = -4; u <= 4; u++)
                for (int v = -4; v <= 4; v++)
                {
                    int r = u * u + v * v;
                    if (r <= 19 && (r > 8 || v == 0 || u == 0)) desk.Set(9 + u, 20, 12 + v, Copper);
                }
            }
            else
            {
                for (int x = 5; x <= 13; x += 4)
                    desk.Box(x, 17, 10, x + 2, 18, 15, Porcelain);
                desk.Box(9, 18, 8, 11, 19, 16, Copper);
                desk.Box(8, 19, 8, 12, 20, 11, Pitch);
            }
        }
        else if (p.HasVeranda)
        {
            // A linen survey pinned between teak battens, with a mouth of
            // the river left blue and ochre dots marking the coast road.
            wall.Box(-13, 12, 34, 12, 33, 36, Teak);
            for (int y = 13; y <= 31; y++)
            {
                int coast = -5 + (y - 14) / 3 + Math.Abs(y % 8 - 4);
                for (int x = -12; x <= 10; x++)
                {
                    bool water = x < coast || x < 7 && Math.Abs(y - 23 + x / 4) < 1;
                    wall.Set(x, y, 33, water ? Room.Glaze : x == coast + 2 && (y & 1) == 1
                        ? Room.Madder : x % 6 == 0 || y % 6 == 0 ? Room.Ochre : Room.Linen);
                }
            }
            wall.Box(-14, 32, 32, 13, 34, 36, Teak);
            desk.Box(-3, 14, 7, 15, 15, 20, Room.Linen);
            for (int i = 0; i < 12; i++) desk.Set(1 + i, 15, 9 + i / 2, Room.Brass);
            desk.Box(15, 14, 6, 18, 17, 21, Ivory);
            desk.Box(4, 15, 15, 8, 17, 19, Room.Brass);
            desk.Box(5, 17, 16, 7, 18, 18, Room.Glaze);
        }
        else
        {
            // Parcel tickets above the counter and a small mechanical clock.
            wall.Box(-12, 13, 32, 11, 29, 37, Room.Walnut);
            for (int x = -11; x <= 6; x += 4)
            for (int y = 14; y <= 26; y += 4)
            {
                wall.Box(x, y, 31, x + 3, y + 3, 33, Room.Soot);
                if ((y * 7 + x) % 5 != 0)
                    wall.Box(x, y, 30, x + 3, y + (y + x) % 3 + 1, 32, (x + y) % 3 == 0 ? Room.Ochre : Room.Linen);
            }
            wall.Box(-6, 28, 31, 5, 39, 36, CastIron);
            for (int x = -4; x <= 4; x++)
            for (int y = -4; y <= 4; y++)
                if (x*x + y*y < 20)
                    wall.Set(x - 1, y + 33, 30, x == 0 && y >= 0 || y == 0 && x < 0 ? CastIron : ClockFace);
            desk.Box(4, 14, 12, 14, 20, 21, Room.Oak);
            desk.Box(4, 17, 11, 14, 18, 22, Room.Linen);
            desk.Box(8, 14, 11, 9, 21, 22, Room.Linen);
            desk.Box(10, 20, 14, 13, 21, 18, Room.Linen);
        }
    }
}
