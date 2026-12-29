using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Keep the entrance clear and the room open up to the roof wheel.
    // The stove, crown posts and sleeping ledges travel with every trade.
    private static void CaravanRoom(CubeCanvas c)
    {
        var p = c.Plan;
        var desk = c.Shift(p.DeskX, p.DeskZ);
        var rear = c.Shift(0, p.Rear);
        var dresser = c.Shift(p.East, p.DeskZ);
        uint cloth = p.Household.Trade switch
        {
            "route keeper" => Room.Madder,
            "miller" => Room.Ochre,
            "silk merchant" => Room.Green,
            _ => Room.Indigo
        };
        // Inlaid floor edge and felt runners beneath the painted furniture.
        for (int u = -55 - p.DeskX; u <= 54 + p.DeskX; u++)
            for (int v = -37 - p.DeskZ; v <= 42 + p.DeskZ; v++)
            {
                if (desk.Get(u, 1, v) != Larch) continue;
                int edge = Math.Max(Math.Abs(u) - 38, Math.Abs(v - 4) - 26);
                uint tone = edge is 0 or 3 ? Room.Edge : edge is 1 or 2 ? cloth : Room.Floor;
                desk.Set(u, 1, v, tone);
            }
        // Two posts carry the crown. The paired resting ledges are high
        // enough for someone on the upper one to look over the table.
        int high = p.Form.Urban switch { "council" => 72, "sailmill" => 67, "silkyard" => 74, _ => 61 };
        foreach (int side in (int[])[-1, 1])
        {
            int x = -1 + side * 21;
            desk.Box(x - 1, 2, -2, x + 2, high - 7, 1, Room.Madder);
            desk.Box(x - 2, 2, -3, x + 3, 8, 2, Room.Frame);
            for (int y = 12; y < high - 8; y += 12)
            {
                desk.Box(x - 2, y, -3, x + 3, y + 3, 2, cloth);
                desk.Box(x - 2, y + 1, -3, x + 3, y + 2, 2, Room.Ochre);
            }
            Spar(desk, new(x, high - 14, 0), new(side * 11, high + 1, 2), 3, Room.Oak);
            Spar(desk, new(x, high - 21, 0), new(side * 39, high - 13, 2), 2, Room.Walnut);
        }
        // Woven chests are also low benches. A high shelf follows the front
        // of the settle, with its own padding and a braided hanging grip.
        rear.Box(-32, 2, 26, -11, 10, 35, Room.Frame);
        rear.Box(-32, 9, 26, -10, 12, 35, cloth);
        rear.Box(-31, 9, 25, -11, 10, 27, Room.Ochre);
        rear.Box(-30, 24, 26, -6, 26, 36, Room.Oak);
        rear.Box(-28, 26, 26, -6, 28, 36, Room.Indigo);
        for (int x = -29; x <= -7; x += 22) rear.Box(x, 10, 31, x + 2, 38, 33, Room.Walnut);
        rear.Box(-31, 34, 29, -4, 36, 32, Room.Madder);
        rear.Box(-8, 28, 26, -7, 34, 27, Room.Brass);
        // Dark portable stove and raised firebox. Its pipe turns inwards
        // under the poles and joins a roof vent.
        c.Box(-50, 2, -3, -37, 5, 20, Room.Slate);
        c.Box(-49, 5, -1, -38, 23, 18, Stove);
        c.Box(-39, 7, 2, -37, 17, 15, Room.Coal);
        c.Box(-39, 7, 3, -37, 9, 14, Room.Ember);
        c.Box(-49, 20, -2, -37, 23, 19, Room.Pewter);
        c.Box(-47, 23, 4, -43, 38, 9, Stove);
        Spar(c, new(-45, 38, 6), new(-32, 48, 6), 4, Stove);
        int flue = 48;
        while (flue < 90 && c.Get(-32, flue, 6) == 0) flue++;
        c.Box(-34, 47, 4, -30, flue + 1, 9, Stove);
        if (p.RoomLayout != null)
        {
            new WindRoadInterior(c, cloth).Furnish();
            return;
        }
        for (int s = -1; s <= 1; s += 2)
        {
            int x = 7 + p.DeskX + s * 9;
            rear.Box(x - 9, 2, 29, x + 9, 14, 38, Room.Oak);
            rear.Box(x - 8, 4, 28, x + 8, 13, 29, cloth);
            rear.Box(x - 9, 13, 28, x + 9, 15, 38, Room.Frame);
            rear.Box(x - 1, 10, 27, x + 1, 14, 29, Room.Brass);
            for (int u = -6; u <= 6; u++)
                rear.Set(x + u, 5 + Math.Abs(u) % 5, 28, Room.Ochre);
        }
        // A curved room can have a flat hanging. Leave the lattice visible
        // beside it and below the hanging pole.
        rear.Box(-14 + p.DeskX, 37, 34, 19 + p.DeskX, 39, 36, Room.Frame);
        foreach (int x in (int[])[-11 + p.DeskX, 15 + p.DeskX])
            rear.Box(x - 1, 34, 35, x + 2, 38, 46, Room.Oak);
        HangingRug(rear, 2 + p.DeskX, 36, 33, 24, 18, cloth);
        if (p.Household.Curtains)
        {
            foreach (int x in (int[])[-11 + p.DeskX, 15 + p.DeskX])
                rear.Box(x - 1, 16, 32, x + 2, 37, 35, Room.Madder);
        }
        // Painted work chests on the right, a low tea stand on the left.
        dresser.Box(40, 2, -5, 48, 13, 21, Room.Oak);
        dresser.Box(39, 3, -4, 40, 12, 20, cloth);
        dresser.Box(39, 12, -5, 49, 15, 22, Room.Walnut);
        for (int j = 0; j < 3; j++) dresser.Box(38, 7, j * 8 - 2, 40, 9, j * 8 + 2, Room.Brass);
        dresser.Box(42, 15, -3, 45, 35, 0, Room.Frame);
        dresser.Box(42, 15, 16, 45, 35, 19, Room.Frame);
        dresser.Box(39, 27, -4, 49, 29, 20, Room.Frame);
        c.Box(-44, 2, -19, -36, 15, -7, Room.Oak);
        c.Box(-44, 13, -20, -36, 15, -6, Room.Walnut);

        desk.Box(-8, 10, 5, 22, 13, 23, Room.Walnut);
        desk.Box(-8, 13, 5, 22, 14, 23, Room.Oak);
        desk.Box(-8, 11, 4, 22, 12, 5, cloth);
        foreach (int x in (int[])[-7, 18])
            foreach (int z in (int[])[6, 19])
                desk.Box(x, 2, z, x + 3, 11, z + 3, Room.Frame);
        desk.Box(11, 2, -5, 20, 8, 4, Room.Oak);
        desk.Box(11, 7, -5, 20, 10, 4, cloth);
        desk.Box(11, 9, -5, 20, 11, -4, Room.Edge);
        CaravanGoods(c, desk, cloth);
    }

    private static void CaravanGoods(CubeCanvas c, CubeCanvas desk, uint cloth)
    {
        var p = c.Plan;
        var rack = c.Shift(p.East, p.DeskZ);
        for (int j = 0; j < 4; j++)
        {
            uint thread = j switch { 0 => Room.Indigo, 1 => cloth, 2 => Room.Linen, _ => Room.Madder };
            rack.Box(40, 15 + j * 2, 8, 47, 17 + j * 2, 18, thread);
            if (p.Household.Means != "modest") rack.Box(41, 29 + j * 2, 0, 47, 31 + j * 2, 11, thread);
        }
        switch (p.Household.Trade)
        {
            case "silk merchant":
                for (int j = 0; j < 4; j++)
                    desk.Box(4 + j, 14 + 2 * j, 8, 18, 16 + 2 * j, 17, j switch { 0 => Room.Indigo, 1 => Room.Madder, 2 => Room.Linen, _ => Room.Ochre });
                break;
            case "wheelwright":
                SpokedWheel(c, 23 + p.East, 23, 27 + p.Rear, 11);
                for (int i = 0; i < 4; i++)
                    desk.Box(1, 14, 10 + i * 3, 15 + i, 15, 11 + i * 3, i % 2 == 0 ? Room.Oak : Room.Edge);
                desk.Box(17, 14, 8, 19, 16, 18, Room.Frame);
                desk.Box(15, 14, 15, 21, 18, 18, Room.Walnut);
                break;
            case "miller":
                desk.Box(0, 14, 10, 16, 15, 19, Room.Edge);
                for (int z = 11; z < 18; z++)
                    for (int x = 1; x < 15; x++)
                        desk.Set(x, 15, z, (x * 5 + z * 3) % 5 < 3 ? Room.Ochre : Room.Linen);
                break;
        }
    }
}
