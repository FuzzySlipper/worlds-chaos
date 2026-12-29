using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Unlike the villas, every board, coping and pot stays between the two
    // party walls. A pair of unextended shops occupies exactly 14 m.
    private static uint[] BuildPorteShop(CubeCanvas c, bool winter)
    {
        var p = c.Plan;
        bool cloth = p.Form.Urban == "mercer";
        bool coffee = p.Form.Urban == "coffee";
        int right = 56 + p.East, back = p.BackWall, mid = p.DeskX;
        const int left = -56, front = -42;
        int eave = cloth ? 96 : coffee ? 88 : 79;
        uint upper = cloth ? Butter : coffee ? OxbloodBoard : SlateBlue;
        uint lower = cloth ? OxbloodBoard : coffee ? Pile : BottleTin;
        c.HollowBox(left, -36, front, right, 12, back + 1, 6, WharfStone);
        c.HollowBox(left, 12, front, right, eave, back + 1, 5, upper);
        c.Box(left, 42, front, right, 45, back + 1, Pile);
        var face = new QuayFace(c, front, false, -1);
        var rear = new QuayFace(c, back, false, 1);
        foreach (var wall in new[] { face, rear })
        {
            wall.Box(left, 7, 0, right, 10, 2, Salt);
            wall.Box(left, 40, 0, right, 45, 4, Pile);
            wall.Box(left, 44, 0, right, 46, 5, Lace);
            wall.Box(left, eave - 5, 0, right, eave, 4, Pile);
            wall.Box(left, eave - 6, 0, right, eave - 4, 3, Lace);
            foreach (int x in (int[])[left + 2, right - 3])
            {
                wall.Box(x - 2, 10, 0, x + 3, eave - 5, 4, Pile);
                wall.Box(x - 1, 46, 3, x + 2, eave - 6, 5, Lace);
            }
            for (int i = 0; i < 4; i++)
            {
                int x = left + 17 + i * (right - left - 34) / 3;
                Casement(wall, x, 52, eave - 15, 7, (i == 2) == cloth, cloth);
            }
        }
        foreach (int x in (int[])[-24, p.EastWindow])
            Casement(rear, x, 12, 31, 9, false, false);

        // The exposed gable is a limewashed fire wall. The seam roof
        // discharges front and back, with a raised coping at each end.
        int ridge = (front + back) / 2;
        for (int z = front - 6; z < back + 7; z++)
        {
            int h = eave + (48 + p.DeskZ - Math.Abs(z - ridge)) * (cloth ? 5 : 7) / 10;
            c.Box(left, h - 2, z, right, h + 1, z + 1, BottleTin);
            for (int x = left + 5; x < right - 3; x += 10) c.Set(x, h + 1, z, CopperSeam);
            foreach (int x in (int[])[left, right - 3])
            {
                if (z >= front && z <= back)
                {
                    // Firebreak, with the timber set into the render rather
                    // than projecting into the neighbouring plot.
                    int dz = Math.Abs(z - ridge);
                    c.Box(x, 10, z, x + 3, h + 2, z + 1, coffee ? Cinder : cloth ? PlasterWarm : WharfStone);
                    c.Box(x, 40, z, x + 3, 44, z + 1, Pile);
                    c.Box(x, eave - 5, z, x + 3, eave - 2, z + 1, Pile);
                    if ((z - front) % 28 < 3 || z >= back - 2)
                        c.Box(x, 10, z, x + 3, eave, z + 1, Pile);
                    if (dz is >= 14 and <= 42)
                    {
                        int brace = eave - 6 - (42 - dz) * (eave - 50) / 28;
                        c.Box(x, brace - 1, z, x + 3, brace + 3, z + 1, Pile);
                    }
                    if (dz <= 9)
                    {
                        c.Box(x, eave + dz, z, x + 3, eave + 19 - dz, z + 1, Pile);
                        if (dz <= 5) c.Box(x, eave + 4 + dz, z, x + 3, eave + 15 - dz, z + 1, Locket);
                    }
                    // Weathering rises from the stone foot in uneven runs.
                    int stain = (int)(Hash01(z / 5, x, 0, 6) * 4);
                    c.Box(x, 8, z, x + 3, 11 + stain, z + 1, StoneDark);
                }
                c.Box(x, h, z, x + 3, h + 4, z + 1, Cinder);
                c.Box(x, h + 3, z, x + 3, h + 5, z + 1, winter ? Snowcap : Salt);
            }
            if (winter) c.Box(left + 3, h + 1, z, right - 3, h + 3, z + 1, Snowcap);
        }
        Pot(c, cloth ? left + 9 : right - 10, ridge + 7, eave, eave + 46, winter);
        if (cloth)
        {
            // A shallow iron balcony, with a bolt of carpet hung out.
            face.Box(mid - 30, 46, 1, mid + 30, 49, 14, Pile);
            for (int x = mid - 29; x < mid + 30; x += 3)
                face.Box(x, 49, 12, x + 1, 62, 13, Iron);
            face.Box(mid - 30, 61, 12, mid + 30, 63, 14, Iron);
            for (int x = mid - 20; x < mid - 5; x++)
                for (int y = 47; y <= 63; y++)
                {
                    int r = Math.Abs(x - mid + 13) + Math.Abs(y - 55);
                    uint yarn = r is 4 or 6 || y is 48 or 62 ? Room.Ochre : r < 4 ? Room.Indigo : Room.Madder;
                    c.Set(x, y, -55, yarn);
                }
        }
        else if (coffee)
        {
            // Screened gallery over the door. The timber lattice stays
            // within the shopfront, even across a pair of party walls.
            var bay = new QuayFace(c, -51, false, -1);
            bay.Box(mid - 40, 43, -9, mid + 41, 80, 1, OxbloodBoard);
            bay.Box(mid - 41, 43, -9, mid + 42, 47, 3, Pile);
            bay.Box(mid - 41, 47, 0, mid + 42, 49, 3, Locket);
            for (int i = -2; i <= 2; i++)
            {
                int x = mid + i * 15;
                bay.Box(x - 6, 52, 0, x + 7, 73, 2, i == 0 ? LanternPane : SeaGlass);
                for (int u = -6; u <= 6; u++)
                for (int y = 52; y < 73; y++)
                    if ((u + y) % 6 == 0 || (y - u) % 6 == 0) bay.Box(x + u, y, 2, x + u + 1, y + 1, 3, Jetty);
                bay.Box(x - 7, 50, 2, x - 5, 76, 4, Lace);
                bay.Box(x - 8, 74, 1, x + 8, 76, 4, Lace);
                bay.Box(x - 1, 39, -8, x + 2, 44, 2, Pile);
            }
            bay.Box(mid - 43, 78, -10, mid + 44, 81, 5, BottleTin);
            bay.Box(mid - 41, 81, -10, mid + 42, 83, 2, CopperSeam);
        }
        else
        {
            // Leaded attic light let into the lower eave.
            for (int x = -15; x <= 15; x++)
            {
                int y = eave + 15 + (15 - Math.Abs(x)) / 2;
                face.Box(mid + x, eave, -33, mid + x + 1, y, -3, SlateBlue);
                face.Box(mid + x, y - 1, -34, mid + x + 1, y + 2, -1, CopperSeam);
            }
            Casement(new(c, front + 4, false, -1), mid, eave + 3, eave + 14, 7, false, false);
        }

        uint[] door = BuildPorchAndDoorway(c, -2, front);
        for (int i = 0; i < door.Length; i++)
            if (door[i] == DoorWood) door[i] = lower;
        face.Box(-15, 35, 0, 12, 40, 6, Lace);
        face.Box(-17, 38, 0, 14, 40, 8, Pile);
        foreach (int x in (int[])[-34, 32 + p.East])
        {
            face.Box(x - 17, 2, 0, x + 18, 39, 1, lower);
            Casement(face, x, 13, 33, 12, true, false, true);
            if (coffee)
            {
                for (int j = -13; j <= 13; j += 26) face.Box(x + j - 2, 1, 0, x + j + 2, 40, 8, Pile);
                face.Box(x - 15, 6, 1, x + 15, 9, 13, Jetty);
                face.Box(x - 14, 9, 3, x + 14, 11, 12, Room.Madder);
                face.Box(x - 14, 11, 2, x + 14, 15, 4, Room.Indigo);
                face.Box(x - 3, 29, 4, x + 3, 37, 10, LanternPane);
                face.Box(x - 4, 37, 3, x + 4, 39, 11, Locket);
                face.Box(x - 4, 28, 3, x + 4, 30, 11, Bilge);
                continue;
            }
            face.Box(x - 16, 10, 3, x + 17, 13, 11, Jetty);
            for (int u = -15; u < 16; u += 7)
            {
                face.Box(x + u, 4, 4, x + u + 2, 10, 6, Pile);
                if (cloth)
                    face.Box(x + u, 13, 5, x + u + 6, 16, 10, u < -5 ? Room.Indigo : u > 0 ? Room.Madder : Room.Linen);
                else
                {
                    int h = u == -1 ? 22 : u is -15 or 13 ? 18 : 20;
                    face.Box(x + u, 13, 6, x + u + 4, h, 11, Bilge);
                    face.Box(x + u + 1, 14, 10, x + u + 3, h - 1, 11, u < 0 ? LanternPane : SeaGlass);
                    face.Box(x + u, h - 1, 6, x + u + 4, h, 11, Locket);
                    face.Box(x + u + 1, h, 7, x + u + 3, h + 1, 10, Bilge);
                }
            }
            for (int d = 0; d < 14; d++)
            {
                int h = 38 - d / 3;
                face.Box(x - 18, h, d, x + 19, h + 2, d + 1, cloth ? Room.Madder : CopperSeam);
            }
            for (int u = -18; u <= 18; u++)
                face.Box(x + u, 31 + Math.Abs(u % 6) / 3, 13, x + u + 1, 35, 14,
                    cloth ? (u % 6 == 0 ? Room.Ochre : Room.Madder) : BottleTin);
        }
        c.Box(-11, 3, -48, 8, 36, -36, 0);
        BuildRoom(c);
        return door;
    }
}
