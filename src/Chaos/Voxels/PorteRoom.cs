using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private static void PorteRoom(CubeCanvas c)
    {
        var p = c.Plan;
        var rear = c.Shift(0, p.Rear);
        var desk = c.Shift(p.DeskX, p.DeskZ);
        bool baths = p.Household.Trade == "bath keeper", home = p.Household.Trade is "importer" or "coffee seller";
        uint field = baths ? Room.Linen : home ? Room.Madder : Room.Indigo;
        // A stove finished with hand-sized ceramic tiles. Leave an iron
        // mouth in front of the existing flame and a ledge for the kettle.
        c.Box(-49, 22, -3, -40, 40, 20, Room.Walnut);
        for (int y = 4; y < 38; y++)
            for (int z = -4; z <= 20; z++)
            {
                if (y < 18 && z is >= 1 and <= 15) continue;
                int a = (z + 4) % 5, b = (y - 3) % 5;
                uint colour = a == 0 || b == 0 ? Room.Green : a == 2 && b == 2 ? Room.Ochre :
                    ((z + 4) / 5 + (y - 3) / 5) % 2 == 0 ? StoveTile : Room.Glaze;
                c.Box(-43, y, z, -39, y + 1, z + 1, colour);
            }
        c.Box(-40, 4, 0, -38, 18, 1, Bilge);
        c.Box(-40, 4, 16, -38, 18, 17, Bilge);
        c.Box(-40, 17, 0, -38, 19, 17, Bilge);
        foreach (int y in (int[])[21, 36])
        {
            c.Box(-50, y, -5, -37, y + 2, 22, Room.Linen);
            c.Box(-50, y + 2, -4, -38, y + 3, 21, Room.Green);
        }
        // Paneled divan, with the upholstery allowed to turn the corner.
        for (int x = -47; x <= 45 + p.East; x++)
        {
            rear.Box(x, 3, 35, x + 1, 12, 38, x % 9 == 0 ? Room.Oak : Room.Walnut);
            rear.Box(x, 32, 35, x + 1, 37, 37, field);
            rear.Set(x, 32 + Math.Abs(x % 8 - 4) % 4, 35, Room.Ochre);
            rear.Set(x, 37, 35, Room.Frame);
        }
        rear.Box(-40, 2, 26, 35 + p.East, 9, 35, Room.Walnut);
        rear.Box(-39, 9, 26, 35 + p.East, 11, 35, field);
        rear.Box(-40, 7, 25, 35 + p.East, 8, 26, Room.Ochre);
        for (int x = -38; x <= 22 + p.East; x += 13)
        {
            rear.Box(x, 3, 25, x + 10, 6, 26, Room.Frame);
            rear.Box(x + 1, 11, 30, x + 10, 15, 34, x % 2 == 0 ? Room.Indigo : Room.Madder);
            rear.Box(x + 4, 11, 29, x + 6, 14, 30, Room.Ochre);
        }
        if (baths)
        {
            for (int i = 0; i < 3; i++)
                desk.Box(3 + i, 14 + i * 2, 10, 16, 16 + i * 2, 19, i == 1 ? Room.Indigo : Room.Linen);
            for (int z = -32; z < -8; z += 2)
                c.Box(-43, 4, z, -39, 11, z + 1, Room.Edge);
        }
        else if (p.Household.Trade == "mercer")
        {
            // A swatch book and the bolts left on the cutting table.
            for (int j = 0; j < 3; j++)
                desk.Box(5 + j, 14 + j * 2, 9 + j, 18, 16 + j * 2, 19, j == 1 ? Room.Linen : Room.Madder);
            desk.Box(4, 14, 8, 5, 15, 20, Room.Ochre);
        }
        else if (p.Household.Trade == "chandler")
        {
            for (int i = 0; i < 3; i++)
            {
                desk.Box(7 + i * 4, 14, 10, 10 + i * 4, 20 - i, 13, Room.Linen);
                desk.Set(8 + i * 4, 20 - i, 11, Room.Soot);
            }
            desk.Box(6, 14, 15, 19, 16, 19, Room.Ochre);
        }
        else if (home)
        {
            desk.Box(0, 14, 8, 19, 15, 19, Room.Brass);
            desk.Box(1, 15, 9, 18, 16, 18, Room.Walnut);
        }
        else
        {
            // A ticket rack at the station, a wax seal at customs.
            desk.Box(14, 14, 8, 20, 16, 15, Room.Madder);
            desk.Box(14, 16, 8, 20, 17, 15, Room.Linen);
            if (p.Household.Trade == "purser")
            {
                desk.Box(0, 14, 16, 13, 21, 21, Room.Walnut);
                for (int x = 1; x <= 11; x += 4)
                    for (int y = 15; y <= 19; y += 2)
                        desk.Box(x, y, 15, x + 3, y + 1, 17, (x + y) % 3 == 0 ? Room.Ochre : Room.Linen);
            }
            else
            {
                desk.Box(16, 17, 10, 19, 18, 13, Room.Brass);
                desk.Box(17, 18, 11, 18, 22, 12, Room.Frame);
                desk.Box(16, 21, 10, 19, 23, 13, Room.Walnut);
            }
        }
    }
}
