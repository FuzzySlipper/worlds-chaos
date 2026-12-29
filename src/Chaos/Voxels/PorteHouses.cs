using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// The Winter Porte. The ordinary room and latch sit between two deep
// openings. Upper rooms can project far enough to see along the quay.
internal sealed partial class ChaosCottage
{
    private static uint[] BuildPorteHouse(CubeCanvas c, bool winter)
    {
        var p = c.Plan;
        int right = 54 + p.East, back = p.BackWall, centre = p.DeskX - 1;
        const int left = -56, front = -42;
        bool yali = p.Form.Urban == "yali", baths = p.Form.Urban == "baths", packet = p.Form.Urban == "packet";
        uint paint = yali ? OxbloodBoard : baths ? SlateBlue : packet ? Carmine : Butter;
        int eave = yali ? 94 : baths ? 70 : packet ? 55 : 64;
        c.HollowBox(left, -39, front, right + 1, 17, back + 1, 6, WharfStone);
        c.HollowBox(left - 2, 7, front - 2, right + 3, 12, back + 3, 6, Salt);
        c.HollowBox(left, 12, front, right + 1, eave, back + 1, 5, paint);
        c.Box(left, 42, front, right + 1, 45, back + 1, Pile);
        c.HollowBox(left - 2, 40, front - 2, right + 3, 43, back + 3, 5, Pile);
        c.HollowBox(left - 2, 43, front - 2, right + 3, 45, back + 3, 5, Lace);
        c.HollowBox(left - 2, eave - 4, front - 2, right + 3, eave, back + 3, 5, Lace);
        c.HollowBox(left - 4, eave - 2, front - 4, right + 5, eave + 2, back + 5, 8, Pile);
        foreach (int x in (int[])[left, right])
            foreach (int z in (int[])[front, back])
            {
                c.Box(x - 2, 9, z - 2, x + 3, eave - 2, z + 3, paint == Butter ? Salt : Pile);
                c.Box(x - 1, 12, z - 2, x + 2, eave - 6, z + 3, Lace);
                c.Box(x - 3, 9, z - 3, x + 4, 13, z + 4, Salt);
            }
        var face = new QuayFace(c, front, false, -1);
        var rear = new QuayFace(c, back, false, 1);
        foreach (int x in (int[])[-34, 32 + p.East])
            Casement(face, x, 14, 33, 10, yali || packet, baths, true);
        foreach (int x in (int[])[-24, p.EastWindow])
        {
            rear.Box(x - 11, 12, 0, x + 12, 15, 4, Salt);
            rear.Box(x - 11, 29, 0, x + 12, 32, 3, Lace);
            foreach (int s in (int[])[-10, 10]) rear.Box(x + s - 1, 14, 0, x + s + 2, 30, 3, Pile);
        }
        foreach (int sign in (int[])[-1, 1])
        {
            var side = new QuayFace(c, sign < 0 ? left : right, true, sign);
            for (int i = 1; i <= 3; i++)
            {
                int z = front + (back - front) * i / 4;
                Casement(side, z, 15, 33, 7, i == 1, baths);
                if (yali) Casement(side, z, 55, 83, 7, i != 2, true);
                if (baths) Casement(side, z, 49, 61, 6, false, false);
                if (packet) side.Box(z - 6, 47, 0, z + 7, 51, 2, SeaGlass);
            }
            side.Box(front + 6, 9, 0, front + 8, eave, 3, BottleTin);
            for (int y = 20; y < eave; y += 24) side.Box(front + 5, y, 1, front + 9, y + 2, 4, Locket);
        }
        if (yali || baths)
        {
            for (int i = 1; i < 5; i++)
                Casement(rear, left + i * (right - left) / 5, 51, yali ? 82 : 62, 7, i % 2 == 1, true);
        }
        else
            InlandCounter(rear, p.DeskX - 1, p.East, packet);
        var door = BuildPorchAndDoorway(c, -2, front);
        for (int i = 0; i < door.Length; i++)
        {
            if (door[i] == DoorWood) door[i] = packet ? BottleTin : Pile;
            if (door[i] == WindowGlow) door[i] = LanternPane;
            if (door[i] == Iron) door[i] = Locket;
        }
        foreach (int s in (int[])[-1, 1])
        {
            int x = -2 + 12 * s;
            c.Box(x - 2, 3, -46, x + 3, 36, -39, paint == Butter ? Lace : Pile);
            c.Box(x - 3, 3, -47, x + 4, 8, -38, WharfStone);
            c.Box(x - 3, 32, -47, x + 4, 35, -39, Lace);
        }
        c.Box(-18, 36, -46, 15, 40, -40, Lace);
        c.Box(-20, 38, -48, 17, 40, -39, Pile);

        if (baths) SteamBaths(c, centre, back, eave, winter);
        else
        {
            TinHip(c, centre, p.DeskZ, 64 + p.DeskX, 51 + p.DeskZ, eave, yali ? 28 : packet ? 16 : 20, winter);
            if (yali) MerchantsBay(c, centre, eave, winter);
            else if (packet) PacketStation(c, centre, eave, winter);
            else CustomsTower(c, centre, eave, winter);
        }
        if (!baths)
        {
            Pot(c, left + 11, 14 + p.DeskZ, eave - 8, eave + 31, winter);
            if (yali) Pot(c, right - 13, back - 19, eave - 8, eave + 27, winter);
        }
        // Leave the full swing clear between the projecting door jambs.
        c.Box(-11, 3, -48, 8, 36, -36, 0);
        BuildRoom(c);
        return door;
    }

    // The public entrance faces the water. From the market there is a
    // barred declarations window at customs and a timetable at the packet
    // office. Keep the two real windows of the furnished hall clear.
    private static void InlandCounter(QuayFace rear, int centre, int east, bool packet)
    {
        foreach (int x in (int[])[-43, -9, 5 + east, 41 + east])
        {
            rear.Box(x - 2, 0, 0, x + 3, 41, 3, packet ? Pile : Salt);
            rear.Box(x - 3, 0, 0, x + 4, 10, 5, WharfStone);
            rear.Box(x - 3, 9, 0, x + 4, 12, 5, Lace);
            rear.Box(x - 3, 36, 0, x + 4, 40, 4, Lace);
            rear.Box(x - 1, 12, 3, x + 2, 36, 4, packet ? Jetty : Lace);
        }
        int half = packet ? 9 : 7;
        rear.Box(centre - half, 14, 0, centre + half + 1, 31, 4, Pile);
        rear.Box(centre - half + 1, 15, 3, centre + half, 30, 5, packet ? BottleTin : SeaGlass);
        rear.Box(centre - half - 2, 12, 0, centre + half + 3, 15, 8, Salt);
        rear.Box(centre - half - 2, 31, 0, centre + half + 3, 33, 7, packet ? Jetty : Lace);
        if (packet)
        {
            for (int y = 17; y < 30; y += 3)
            {
                rear.Box(centre - 7, y, 5, centre + 2, y + 1, 6, Lace);
                rear.Box(centre + 4, y, 5, centre + 7, y + 1, 6, Locket);
            }
        }
        else
        {
            for (int x = centre - 4; x <= centre + 4; x += 4) rear.Box(x, 17, 5, x + 1, 31, 6, Bilge);
            rear.Box(centre - 6, 23, 5, centre + 7, 24, 6, Bilge);
        }
        // High lights and returning piers tie the upper band to the portico.
        foreach (int x in (int[])[-47, -24, centre, 19 + east, 45 + east])
        {
            int top = packet ? 50 : 58;
            rear.Box(x - 7, 45, 0, x + 8, top, 3, Pile);
            rear.Box(x - 6, 46, 2, x + 7, top - 1, 4, SeaGlass);
            for (int u = -3; u <= 3; u += 3) rear.Box(x + u, 46, 3, x + u + 1, top, 5, Jetty);
            rear.Box(x - 8, top - 1, 0, x + 9, top + 1, 4, Lace);
        }
    }

    private static void Casement(QuayFace face, int x, int low, int high, int half, bool lit, bool carved, bool open = false)
    {
        face.Box(x - half - 2, low - 2, 0, x + half + 3, high + 2, 2, Pile);
        face.Box(x - half, low, 0, x + half + 1, high, 3, lit ? LanternPane : SeaGlass);
        if (open)
        {
            // Glaze the lower panes with see-through reflective glass so the harbour reads cleanly from inside.
            face.Box(x - half + 1, low + 1, -5, x + half, high - 4, 4, 0);
            face.Box(x - half + 1, low + 1, 1, x + half, high - 4, 2, ClearGlass);
        }
        for (int i = -half; i <= half; i += half)
            face.Box(x + i, low, 2, x + i + 1, high, 4, Pile);
        face.Box(x - half, high - 6, 2, x + half + 1, high - 5, 4, Pile);
        face.Box(x - half, low + 6, 2, x + half + 1, low + 7, 4, Pile);
        foreach (int s in (int[])[-1, 1])
        {
            int a = x + s * (half + 1);
            face.Box(a - 1, low - 1, 1, a + 2, high + 1, 4, Lace);
            if (carved)
            {
                face.Box(a - 1, low - 4, 2, a + 2, low, 5, Lace);
                face.Box(a, low - 5, 2, a + 1, low - 3, 5, Locket);
                for (int y = low + 3; y < high; y += 6) face.Box(a - 1, y, 3, a + 2, y + 2, 5, Salt);
            }
        }
        face.Box(x - half - 4, low - 2, 0, x + half + 5, low, 6, Salt);
        face.Box(x - half - 3, high, 0, x + half + 4, high + 2, 5, Lace);
        if (carved)
        {
            for (int u = -half; u <= half; u++)
            {
                int h = high + 3 + (half - Math.Abs(u)) / 2;
                face.Box(x + u, high + 1, 2, x + u + 1, h, 4, u % 4 == 0 ? OxbloodBoard : Pile);
                face.Box(x + u, h - 1, 2, x + u + 1, h + 1, 5, Lace);
            }
            face.Box(x - 1, high + 4, 4, x + 2, high + 7, 6, Locket);
        }
    }

    // The seam lines follow the fall of each roof plane. Under the wide
    // eaves the ends of the rafters are left exposed in shadow.
    private static void TinHip(CubeCanvas c, int x, int z, int rx, int rz, int y, int rise, bool winter)
    {
        int reach = Math.Min(rx, rz);
        c.Box(x - rx, y - 1, z - rz, x + rx + 1, y + 2, z + rz + 1, Pile);
        for (int u = -rx; u <= rx; u++)
            for (int v = -rz; v <= rz; v++)
            {
                int dx = rx - Math.Abs(u), dz = rz - Math.Abs(v), d = Math.Min(dx, dz);
                int h = y + 2 + d * rise / reach;
                bool seam = (dx > dz ? u : v) % 9 == 0 || Math.Abs(dx - dz) < 2 || d == reach;
                c.Box(x + u, h - 2, z + v, x + u + 1, h + 1 + (seam ? 1 : 0), z + v + 1, seam ? CopperSeam : BottleTin);
                if (d < 5 && (dx > dz ? u : v) % 8 == 0) c.Box(x + u, y - 4, z + v, x + u + 1, y, z + v + 1, Jetty);
                if (winter)
                {
                    int snow = 2 + (int)(Hash01((x + u) / 9, y, (z + v) / 12, 52) * 2);
                    c.Box(x + u, h + 1, z + v, x + u + 1, h + 1 + snow, z + v + 1, d < 2 ? Hoarfrost : Snowcap);
                    if (d == 0 && Hash01(u, y, v, 42) < .11f) c.Box(x + u, y - 4, z + v, x + u + 1, h + 1, z + v + 1, Hoarfrost);
                }
            }
    }

    private static void Pot(CubeCanvas c, int x, int z, int low, int top, bool winter)
    {
        c.Box(x - 4, low, z - 4, x + 5, top, z + 5, Cinder);
        foreach (int h in (int[])[top - 10, top - 4])
            c.Box(x - 5, h, z - 5, x + 6, h + 2, z + 6, WharfStone);
        c.Box(x - 5, top - 1, z - 5, x + 6, top + 1, z + 6, winter ? Snowcap : Salt);
        c.Box(x - 2, top, z - 2, x + 3, top + 1, z + 3, Bilge);
    }

    private static void MerchantsBay(CubeCanvas c, int centre, int eave, bool winter)
    {
        // Canted upper room above the walk, with a band of narrow
        // lights. Cut the corners back one board at a time.
        int w = 36 + c.Plan.DeskX;
        var bay = c.Shift(centre, 0);
        for (int z = -66; z <= -42; z++)
        {
            int half = w - Math.Max(0, -56 - z);
            bay.Box(-half - 2, 45, z, half + 3, 49, z + 1, Pile);
            bay.Box(-half, 49, z, half + 1, eave, z + 1, OxbloodBoard);
            bay.Box(-half + 3, 49, z, half - 2, eave, z + 1, 0);
            bay.Box(-half - 1, 55, z, half + 2, 57, z + 1, Carmine);
            bay.Box(-half - 1, 85, z, half + 2, 87, z + 1, Lace);
            if (z is > -63 and < -46)
                foreach (int sign in (int[])[-1, 1])
                {
                    int x = half * sign;
                    bay.Box(x - 1, 63, z, x + 2, 81, z + 1, z % 5 == 0 ? Pile : SeaGlass);
                }
        }
        bay.Box(-w + 10, 49, -66, w - 9, eave, -63, OxbloodBoard);
        var face = new QuayFace(bay, -66, false, -1);
        int pitch = (w - 9) * 2 / 5;
        for (int i = -2; i <= 2; i++) Casement(face, pitch * i, 62, 80, 4, i % 3 != 0, true);
        for (int x = -w + 6; x < w; x += 10)
        {
            if (Math.Abs(x + centre + 2) < 14) continue;
            int reach = Math.Min(19, w + 8 - Math.Abs(x));
            for (int j = 0; j < reach; j++)
            {
                int y = 45 - (reach - j) * 2 / 3;
                bay.Box(x - 1, y - 3, -43 - j, x + 2, y + 1, -42 - j, Pile);
            }
            if (Math.Abs(x) <= w - 10) bay.Box(x - 1, 48, -67, x + 2, 53, -63, Lace);
        }
        TinHip(c, centre, -52, w + 5, 21, eave - 2, 14, winter);
        foreach (int x in (int[])[-45, 43 + c.Plan.East])
            Casement(new(c, -42, false, -1), x, 56, 81, 5, false, true);
    }
}
