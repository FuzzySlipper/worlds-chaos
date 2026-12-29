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
        if (p.HasVeranda)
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
