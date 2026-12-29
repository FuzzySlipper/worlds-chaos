using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// The Court of Hours keeps the country house's usable threshold and room.
// A tiled entry vault is set ahead of the wall, with a different skyline
// and a different rhythm of glazed recesses for each of the three houses.
internal sealed partial class ChaosCottage
{
    private static uint[] BuildCourtHouse(CubeCanvas c)
    {
        var plan = c.Plan;
        const int left = -56, front = -42;
        int right = 54 + plan.East, back = plan.BackWall;
        bool lodge = plan.Form.Urban == "lodge", fire = plan.Form.Urban == "ember";
        int roof = lodge ? 51 : fire ? 61 : 69;
        uint wall = fire ? Alabaster : BakedClay;
        uint trim = fire ? Garnet : lodge ? Peacock : Cobalt;
        c.HollowBox(left, -30, front, right + 1, 9, back + 1, 5, Bluestone);
        c.HollowBox(left, 9, front, right + 1, roof, back + 1, 5, wall);
        c.HollowBox(left - 1, 7, front - 1, right + 2, 10, back + 2, 6, Freestone);
        c.HollowBox(left - 1, 10, front - 1, right + 2, 12, back + 2, 5, trim);
        c.HollowBox(left - 1, roof - 5, front - 1, right + 2, roof, back + 2, 6, trim);
        c.Box(left - 3, roof - 2, front - 3, right + 4, roof + 1, back + 4, Alabaster);
        c.HollowBox(left - 2, roof + 1, front - 2, right + 3, roof + 3, back + 3, 3, Turquoise);
        c.Box(left, roof + 1, front, right + 1, roof + 2, back + 1, OchreWash);

        foreach (int x in (int[])[left, right])
        {
            var side = new QuayFace(c, x, true, x == left ? -1 : 1);
            int bays = plan.Rear > 8 ? 4 : 3;
            for (int i = 0; i < bays; i++)
                CourtLight(side, front + (2 * i + 1) * (back - front) / (2 * bays), 12, 30, 8, 12, trim);
            foreach (int z in (int[])[front + 1, back - 1])
            {
                c.Box(x - 4, -19, z - 4, x + 5, 9, z + 5, Bluestone);
                c.Box(x - 3, 9, z - 3, x + 4, roof, z + 4, wall);
                c.Box(x - 4, 8, z - 4, x + 5, 12, z + 5, Alabaster);
                c.Box(x - 4, roof - 8, z - 4, x + 5, roof - 3, z + 5, trim);
                c.Box(x - 5, roof - 5, z - 5, x + 6, roof - 2, z + 6, Turquoise);
                c.Box(x - 4, roof - 2, z - 4, x + 5, roof + 4, z + 5, Alabaster);
                c.Box(x - 3, roof + 4, z - 3, x + 4, roof + 6, z + 4, trim);
                c.Box(x - 1, roof + 6, z - 1, x + 2, roof + 9, z + 2, Gilt);
            }
            if (!lodge) StarBand(side, front + 5, back - 4, roof - 16, trim);
        }

        QuayFace face = new(c, front, false, -1), rear = new(c, back, false, 1);
        foreach (int x in (int[])[-34, 32 + plan.East])
        {
            CourtLight(face, x, 12, lodge ? 30 : 32, 10, lodge ? 11 : 14, trim);
            if (!lodge && !fire) StarBand(face, x - 14, x + 15, roof - 15, trim);
        }
        foreach (int x in (int[])[-24, plan.EastWindow])
        {
            rear.Box(x - 11, 12, 0, x + 12, 15, 3, trim);
            rear.Box(x - 10, 30, 0, x + 11, 32, 2, Peacock);
            for (int u = -9; u <= 9; u++)
            {
                int top = Pointed(u, 9, 11) + 31;
                rear.Box(x + u, 31, 0, x + u + 1, top, 2, StarTile(u, 35 - top, 5, trim));
                rear.Box(x + u, top, 0, x + u + 1, top + 2, 3, Alabaster);
            }
        }
        if (!lodge) StarBand(rear, left + 5, right - 4, roof - 16, trim);

        var leaf = BuildPorchAndDoorway(c, -2, front);
        for (int y = 0; y < DoorHeight; y++)
            for (int x = 0; x < DoorWidth; x++)
            {
                int i = x + DoorWidth * (y + DoorHeight);
                if (leaf[i] == DoorWood)
                {
                    int u = Math.Abs(x - 9);
                    if (u == 0 || y is 3 or 21) leaf[i] = Gilt;
                    else if (u is >= 2 and <= 7 && y is >= 6 and <= 19)
                        leaf[i] = StarTile(u - 5, (y - 12) * .6f, 3, fire ? Garnet : Peacock);
                    else leaf[i] = Night;
                }
                else if (leaf[i] == WindowGlow) leaf[i] = HoneyGlass;
            }
        if (lodge) ReadingGallery(c, right);
        else if (fire) FireGate(c);
        else CourtPortal(c);
        var terrace = c.Shift(-1 + plan.East / 2, plan.Rear / 2);
        if (lodge) WindLodge(terrace, roof);
        else if (fire) EmberPavilion(terrace, roof);
        else StarTower(terrace, roof);
        if (plan.Partition is { } wallPlan) new CourtInterior(c, wallPlan, roof).Furnish();
        else BuildRoom(c);
        return leaf;
    }

    // Two shoulders meet at a pointed crown. Use one profile at several
    // offsets to carry the arch all the way into the shadow of a reveal.
    private static int Pointed(int u, int radius, int rise)
    {
        float t = Math.Min(1, Math.Abs(u) / (float)radius);
        return (int)MathF.Round(rise * MathF.Sqrt((1 - t) * (1 + .3f * t)) * (1 - .18f * t));
    }

    // Two interlaced squares. Change scale with the width of the panel,
    // keeping the field between adjacent stars largely a single glaze.
    private static uint StarTile(float x, float y, float radius, uint ground)
    {
        float a = Math.Abs(x) / radius, b = Math.Abs(y) / radius;
        float axis = Math.Max(a, b), diagonal = (a + b) * .707107f;
        float edge = Math.Min(axis, diagonal);
        if (edge > 1) return ground;
        if (edge > .78f) return axis < diagonal ? Turquoise : Pearl;
        if (edge > .55f) return Lapis;
        if (edge > .33f) return ground;
        return Gilt;
    }

    private static void StarBand(QuayFace wall, int a, int b, int y, uint ground)
    {
        wall.Box(a, y, 0, b, y + 10, 2, ground);
        wall.Box(a, y + 9, 1, b, y + 10, 3, Turquoise);
        wall.Box(a, y, 1, b, y + 1, 3, OchreTile);
        int mid = (a + b) / 2;
        for (int u = a; u < b; u++)
            for (int v = -4; v <= 4; v++)
            {
                int offset = Math.Abs(u - mid) % 14;
                uint tile = StarTile(Math.Min(offset, 14 - offset), v, 3.6f, ground);
                if (tile != ground) wall.Box(u, y + 5 + v, 1, u + 1, y + 6 + v, 2, tile);
            }
    }

    private static void CourtLight(QuayFace face, int x, int sill, int spring, int w, int rise, uint trim)
    {
        face.Box(x - w - 3, sill - 2, 0, x + w + 4, sill, 4, Alabaster);
        face.Box(x - w - 2, sill - 3, 0, x + w + 3, sill - 2, 3, trim);
        for (int u = -w - 3; u <= w + 3; u++)
        {
            int k = x + u, a = Math.Abs(u);
            int crown = spring + Pointed(u, w, rise);
            int outer = spring + Pointed(u, w + 3, rise + 4);
            if (a >= w)
            {
                face.Box(k, sill, 0, k + 1, outer + 1, 3, a == w ? trim : Alabaster);
                continue;
            }
            face.Box(k, sill, -2, k + 1, crown, 2, 0);
            for (int y = sill; y < crown; y++)
            {
                bool bars = a == 0 || a == w - 1 || y == spring || y == sill + 2;
                bool fret = (a + y) % 8 == 0 || (a - y) % 8 == 0;
                uint glass = y > spring ? StarTile(u, y - spring - rise / 3, w * .53f, trim) :
                    ((a / 4 + (y - sill) / 4) % 4) switch { 0 => HoneyGlass, 1 => Garnet, 2 => Peacock, _ => Lapis };
                face.Box(k, y, -3, k + 1, y + 1, bars ? 0 : -2, bars ? Night : glass);
                if (fret && !bars) face.Box(k, y, -2, k + 1, y + 1, -1, y > spring ? Gilt : Night);
            }
            face.Box(k, crown, -2, k + 1, outer + 1, 3, Alabaster);
            face.Box(k, crown, 1, k + 1, crown + 2, 4, trim);
            face.Box(k, outer, 1, k + 1, outer + 1, 3, Turquoise);
        }
    }

    // The household carries this finish, including when seen alone in Studio.
    // Replace visible joinery in place to preserve the hall and the aisles.
    private static void TileStudy(CubeCanvas c)
    {
        int rear = c.Plan.Rear, east = c.Plan.East;
        uint glaze = c.Plan.Household.Trade switch
        {
            "mapmaker" => Cobalt,
            "potter" => Garnet,
            _ => Peacock,
        };
        for (int x = -49; x < 48 + east; x++)
        {
            if (x < -14 || x >= 11) Dado(x, -36, x);
            Dado(x, 36 + rear, x);
        }
        for (int z = -35; z < 36 + rear; z++)
        {
            Dado(-50, z, z);
            Dado(48 + east, z, z);
        }
        // A star ceiling, a narrow tile surround at the hearth and a
        // coloured fan at the head of each window, open below to the garden.
        for (int x = -48; x <= 46 + east; x++)
            for (int z = -34; z <= 34 + rear; z++)
            {
                int u = x - c.Plan.DeskX, v = z - c.Plan.DeskZ;
                float r = MathF.Sqrt(u * u + v * v);
                if (r < 19)
                {
                    uint tile = r > 17 ? ChaosRoomSlot.Walnut : r > 16 ? Gilt : StarTile(u, v, 10, glaze);
                    c.Set(x, 39, z, tile);
                    c.Box(x, 40, z, x + 1, 42, z + 1, ChaosRoomSlot.Joist);
                }
                else if (c.Get(x, 39, z) == ChaosRoomSlot.Joist && (z + 36) % 9 == 0) c.Set(x, 39, z, OchreTile);
            }
        for (int z = -5; z <= 20; z++)
            for (int y = 4; y <= 23; y++)
            {
                if (c.Get(-41, y, z) == ChaosRoomSlot.Brick)
                    c.Set(-41, y, z, StarTile((z + 5) % 7 - 3, (y - 4) % 7 - 3, 2.7f, glaze));
                if (y == 22) c.Set(-38, y, z, Gilt);
            }
        foreach (int x in (int[])[-24, c.Plan.EastWindow])
            for (int u = -8; u <= 8; u++)
            {
                int top = Pointed(u, 9, 7) + 25;
                for (int y = 25; y <= 32; y++)
                    c.Set(x + u, y, 36 + rear, y == top ? Gilt : y > top ? glaze :
                        StarTile(u, y - 27, 4.8f, Lapis));
            }
        void Dado(int x, int z, int u)
        {
            for (int y = 3; y <= 11; y++)
            {
                uint current = c.Get(x, y, z);
                if (current is not (0 or ChaosRoomSlot.Joist or ChaosRoomSlot.Oak)) continue;
                float a = Math.Abs((u + 126) % 14 - 7);
                float d = a + Math.Abs(y - 7);
                uint tile = y is 3 or 11 ? ChaosRoomSlot.Walnut :
                    d == 4 ? Turquoise : d < 2 ? OchreTile : a == 7 && y == 7 ? Pearl : glaze;
                c.Set(x, y, z, tile);
            }
        }
    }

    private static void ReadingGallery(CubeCanvas c, int right)
    {
        // Two shaded benches beneath a continuous carved timber canopy.
        // The path between them keeps the standard accessible threshold.
        c.Box(-58, -28, -59, right + 3, 2, -41, BakedClay);
        c.Box(-59, 0, -60, right + 4, 3, -42, Alabaster);
        c.Box(-61, 43, -64, right + 6, 46, -41, TimberDark);
        c.Box(-62, 46, -65, right + 7, 48, -41, Peacock);
        c.Box(-62, 48, -65, right + 7, 49, -41, Turquoise);
        for (int u = -58; u <= right + 2; u += 5)
        {
            c.Box(u, 42, -64, u + 2, 44, -48, Timber);
            c.Box(u, 42, -65, u + 2, 44, -63, Gilt);
        }
        foreach (int x in (int[])[-54, -21, 17, right - 2])
        {
            c.Box(x - 3, 3, -60, x + 4, 8, -53, Freestone);
            c.Box(x - 2, 8, -59, x + 3, 11, -54, Peacock);
            c.Box(x - 1, 11, -58, x + 2, 37, -55, TimberDark);
            c.Box(x, 12, -59, x + 1, 36, -57, Timber);
            for (int j = 0; j < 5; j++)
                c.Box(x - j - 1, 35 + j, -59, x + j + 2, 38 + j, -54, j % 2 == 0 ? TimberDark : OchreTile);
            c.Box(x - 5, 41, -59, x + 6, 43, -54, TimberDark);
        }
        foreach ((int start, int end) in ((int, int)[])[(-51, -23), (20, right - 4)])
        {
            c.Box(start, 3, -56, end, 9, -46, Timber);
            c.Box(start - 1, 9, -57, end + 1, 10, -45, TimberDark);
            c.Box(start, 10, -56, end, 12, -46, Garnet);
            for (int x = start; x < end; x++)
            {
                int h = (x - start) % 6;
                c.Box(x, 3, -59, x + 1, 7 + h % 2, -56, Peacock);
                c.Box(x, 10, -61, x + 1, 12, -57, TimberDark);
                if (h == 0) c.Box(x, 6, -59, x + 1, 11, -58, Timber);
                c.Box(x, 38 + h % 3, -60, x + 1, 43, -58, h == 0 ? OchreTile : TimberDark);
            }
            c.Box(start, 12, -55, start + 4, 16, -47, Peacock);
            c.Box(end - 6, 12, -54, end - 3, 13, -48, ChaosRoomSlot.Linen);
            c.Box(end - 6, 13, -54, end - 3, 14, -48, ChaosRoomSlot.Indigo);
        }
        c.Box(-18, 36, -58, 15, 42, -55, TimberDark);
        for (int x = -17; x <= 13; x++)
            for (int y = 37; y < 42; y++)
                c.Set(x, y, -58, (Math.Abs(x + 2) + y) % 5 == 0 ? Gilt : Peacock);
        c.Box(-3, 35, -60, 0, 42, -57, Gilt);
        c.Box(-4, 36, -61, 1, 40, -56, HoneyGlass);
    }

    private static void FireGate(CubeCanvas c)
    {
        // Repeat the open pavilion's round arch on the small scale. Brick
        // voussoirs turn around it. A pair of copper lamps guard the steps.
        var gate = c.Shift(-2, 0);
        for (int u = -28; u <= 28; u++)
        {
            int a = Math.Abs(u);
            int inner = a >= 17 ? 3 : 30 + (int)MathF.Round(MathF.Sqrt(289 - u * u));
            int outer = 30 + (int)MathF.Round(MathF.Sqrt(Math.Max(0, 784 - u * u)));
            gate.Box(u, inner, -57, u + 1, outer + 1, -41, BakedClay);
            for (int y = inner; y <= outer; y++)
            {
                float d = y > 30 ? MathF.Sqrt(u * u + (y - 30) * (y - 30)) : a;
                int course = y > 30 ? (int)(MathF.Atan2(a, y - 30) * 16) : y / 3;
                uint col = d < 19 ? Garnet : d < 23 ? (course % 2 == 0 ? OchreTile : Alabaster) : d < 25 ? Gilt : Garnet;
                gate.Set(u, y, -57, col);
                if (d is >= 23 and < 25) gate.Set(u, y, -58, col);
            }
            if (a >= 17) gate.Box(u, -22, -57, u + 1, 6, -41, Freestone);
            if (a <= 25) gate.Box(u, outer, -52, u + 1, 61, -42, Alabaster);
        }
        foreach (int s in (int[])[-1, 1])
        {
            int x = s * 22;
            gate.Box(x - 6, 27, -59, x + 7, 30, -42, Garnet);
            gate.Box(x - 6, 30, -60, x + 7, 32, -42, Gilt);
            gate.Box(x - 4, 3, -61, x + 5, 9, -54, Bluestone);
            gate.Box(x - 2, 9, -61, x + 3, 18, -56, OchreTile);
            gate.Box(x - 3, 17, -62, x + 4, 19, -55, Gilt);
            gate.Box(x - 2, 19, -61, x + 3, 24, -56, HoneyGlass);
            gate.Box(x - 3, 24, -62, x + 4, 25, -55, OchreTile);
            gate.Box(x - 1, 25, -60, x + 2, 28, -57, Gilt);
        }
        gate.Box(-3, 46, -59, 4, 59, -56, Alabaster);
        for (int y = 47; y <= 57; y++) gate.Set(0, y, -59, y % 4 == 0 ? Gilt : Garnet);
    }

    private static void CourtPortal(CubeCanvas c)
    {
        const uint trim = Cobalt;
        const int top = 74;
        var door = c.Shift(-2, 0);
        // The wide piers have real depth, leaving room for the moving door.
        for (int u = -24; u <= 24; u++)
        {
            int a = Math.Abs(u);
            int spring = top - 30;
            int arch = spring + Pointed(u, 17, 21);
            int start = a >= 17 ? 3 : arch;
            if (a >= 17) door.Box(u, -18, -59, u + 1, 4, -41, Bluestone);
            door.Box(u, start, -59, u + 1, top, -41, trim);
            for (int y = start; y < top; y++)
            {
                uint colour = a switch { 24 => Alabaster, 23 => Gilt, 18 => Turquoise, 17 => Pearl, _ => trim };
                if (a is >= 19 and <= 22 && y >= 10 && y < top - 2)
                {
                    int d = Math.Abs((y - 10) % 12 - 6);
                    colour = d == Math.Abs(2 * a - 41) ? Turquoise : d == 0 && a is 20 or 21 ? Gilt : trim;
                }
                if (a < 17)
                {
                    int depth = y - arch;
                    colour = depth switch { 0 or 1 => Pearl, 2 => Gilt, 3 or 4 => Turquoise, _ => trim };
                    if (depth > 4) colour = StarTile(a - 10, y - top + 10, 6.1f, trim);
                }
                door.Set(u, y, -59, colour);
            }
            // Glazed stepped cells return over the entrance. The shortest
            // course still leaves headroom along the centre line.
            if (a < 17)
            {
                for (int d = 0; d < 14; d += 3)
                {
                    int drop = (int)Math.Round((17 - a) * .34) + ((a + d / 3) % 5 < 3 ? 2 : 0);
                    int y = Math.Max(36, arch - drop);
                    if (y < arch) door.Box(u, y, -57 + d, u + 1, arch + 1, -54 + d, (a / 3 + d / 3) % 3 == 0 ? Turquoise : Lapis);
                }
            }
        }
        door.Box(-25, top - 2, -60, 26, top + 1, -40, Alabaster);
        door.Box(-26, top, -61, 27, top + 2, -40, Gilt);
        door.Box(-24, top + 2, -59, 25, top + 4, -41, trim);
        foreach (int s in (int[])[-1, 1])
        {
            int u = s * 21;
            door.Box(u - 4, 3, -60, u + 5, 10, -42, Freestone);
            door.Box(u - 4, 9, -61, u + 5, 11, -43, trim);
            door.Box(u - 2, top + 3, -58, u + 3, top + 7, -53, Turquoise);
            door.Box(u - 1, top + 7, -57, u + 2, top + 10, -54, Gilt);
            for (int z = -57; z <= -44; z++)
                for (int y = 11; y <= 68; y++)
                {
                    int d = Math.Abs((y - 11) % 18 - 9);
                    int v = Math.Abs(z + 51);
                    uint tile = v + d == 7 ? Turquoise : StarTile(z + 51, d, 4.3f, trim);
                    door.Set(24 * s, y, z, tile);
                    if (y < 42) door.Set(17 * s, y, z, tile);
                }
        }
        // A downlight at the entrance and a radial fan over the outer arch.
        for (int u = -14; u <= 14; u++)
            for (int y = 37; y < 54; y++)
            {
                if (Pointed(u, 15, 17) + 37 <= y) continue;
                door.Set(u, y, -43, StarTile(u, (y - 43) * 1.2f, 8.3f, Peacock));
            }
        const int height = 47;
        door.Box(0, height, -51, 1, top, -50, Gilt);
        var lantern = door.Shift(0, -51);
        for (int i = -2; i < 10; i++)
        {
            int r = i switch { < 0 => 1, 0 or 6 => 3, < 6 => 2, _ => 1 };
            RoundCourse(lantern, height + i, height + i + 1, r, r, i is > 0 and < 6 ? HoneyGlass : Gilt);
        }
        lantern.Box(0, height + 1, -3, 1, height + 5, -2, Gilt);
        for (int u = -5; u <= 5; u++)
            for (int y = -5; y <= 5; y++)
                if (u * u + y * y <= 25) door.Box(u, top - 7 + y, -60, u + 1, top - 6 + y, -58, StarTile(u, y, 3.8f, Cobalt));
    }
}
