using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private static void HeightsTrim(CubeCanvas c)
    {
        var p = c.Plan;
        var rear = c.Shift(0, p.Rear);
        uint paving = p.RoomLayout != null ? ChaosRoomSlot.Paving : TerraceStone;
        uint colour = p.Household.Trade is "cistern keeper" or "dyer" ? BlueGreen : RedEarth;
        // A plastered stone plinth inside, with the same worn bands as
        // the street. The recesses keep their sightlines to the garden.
        for (int x = -49; x <= 47 + p.East; x++)
            for (int z = -34; z <= 35 + p.Rear; z++)
            {
                int u = x - p.DeskX, v = z - p.DeskZ;
                if (c.Get(x, 1, z) == ChaosRoomSlot.Floor)
                    c.Set(x, 1, z, Math.Abs(u) is 33 or 34 || Math.Abs(v) is 26 or 27 ? colour : paving);
                if (c.Get(x, 39, z) == ChaosRoomSlot.Joist) c.Set(x, 39, z, Ironwood);
            }
        for (int x = -49; x < 48 + p.East; x++)
        {
            rear.Box(x, 3, 36, x + 1, 11, 37, colour);
            rear.Set(x, 10, 36, Maize);
            int fret = Math.Abs(x - p.DeskX) % 12;
            rear.Box(x, 32, 35, x + 1, 37, 37, colour);
            rear.Set(x, 32 + Math.Abs(fret - 6) * 2 / 3, 35, ShellLime);
        }
        foreach (int x in (int[])[-24, p.EastWindow])
        {
            rear.Box(x - 11, 12, 33, x + 12, 14, 38, Limestone);
            rear.Box(x - 11, 29, 34, x + 12, 32, 38, Ironwood);
            foreach (int s in (int[])[-1, 1])
            {
                int u = x + s * 10;
                rear.Box(u - 1, 14, 34, u + 2, 30, 36, Limestone);
                rear.Box(u - 1, 27, 33, u + 2, 30, 35, colour);
            }
        }
        // A woven wall hanging in three coloured wefts, on a timber bar.
        rear.Box(p.DeskX - 8, 29, 33, p.DeskX + 6, 31, 37, Ironwood);
        for (int x = -6; x <= 6; x++)
            for (int y = 0; y < 16; y++)
            {
                int edge = Math.Abs(x) + Math.Abs(y - 8);
                rear.Set(x - 1 + p.DeskX, 29 - y, 33, edge is 3 or 6 ? Maize : y is 1 or 14 ? ShellLime : BlueGreen);
            }
        for (int z = -5; z < 21; z++)
            for (int y = 3; y < 24; y++)
                if (c.Get(-41, y, z) == ChaosRoomSlot.Brick)
                    c.Set(-41, y, z, y > 18 ? colour : Limestone);
        c.Box(-44, 29, -2, -42, 40, 18, Limestone);
        for (int u = -8; u <= 8; u++)
            for (int y = -4; y <= 4; y++)
            {
                int edge = Math.Abs(u) + Math.Abs(y);
                uint tile = edge <= 2 ? Maize : edge is 4 or 8 ? ShellLime : colour;
                c.Set(-42, 34 + y, 8 + u, tile);
            }
    }

    private static void FitHeightsRoom(CubeCanvas c)
    {
        HeightsTrim(c);
        var p = c.Plan;
        var desk = c.Shift(p.DeskX, p.DeskZ);
        if (p.Household.Trade == "signaller")
        {
            // A bank of brass dispatch keys doubles the signal arms outside.
            desk.Box(13, 14, 6, 21, 16, 8, Ironwood);
            for (int x = 14; x < 21; x += 2) desk.Box(x, 16, 6, x + 1, 17, 9, Bronze);
        }
        if (p.Household.Trade == "dyer")
        {
            for (int i = 0; i < 3; i++)
                desk.Box(-5 + i, 14 + 2 * i, 9, 5 + i, 16 + 2 * i, 17, i switch { 0 => Maize, 1 => RedEarth, _ => Lagoon });
        }
        if (p.Household.Trade == "cacao factor") Bale(desk, -6, 14, 7, 8, 5);
        if (p.Household.Trade == "cistern keeper")
        {
            desk.Box(-5, 14, 7, 17, 15, 11, Basalt);
            for (int x = -4; x < 17; x += 4) desk.Box(x, 15, 7, x + 1, 16, 10, Bronze);
        }
    }
}
