using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// The three veranda houses share the cottage floor and latch datum. The
// gallery is open all the way around the two front corners. Negative Z is
// the street. All dimensions here are in the same 6.25 cm building cells.
internal sealed partial class ChaosCottage
{
    internal const int VerandaFront = -80;
    internal const int VerandaLeft = -90;
    internal const int VerandaRight = 89;
    private const int RailZ = -76;
    private const int Storey = 46;

    private static uint[] BuildVerandaHouse(CubeCanvas c)
    {
        var plan = c.Plan;
        bool doubleHeight = plan.Form.Veranda == "gallery";
        bool formal = plan.Form.Veranda == "portico";
        int east = plan.East, back = plan.BackWall;
        int right = VerandaRight + east;
        int eave = doubleHeight ? 94 : 48;
        uint wall = formal ? Sand : Weatherboard;
        int[] posts = [-86, -51, -17, 14, 48 + east, 85 + east];

        // Carry the boards around the two front corners. Narrow piers
        // run below grade, with a recessed timber skirt between them.
        c.HollowBox(-56, -28, -42, 55 + east, 1, back + 1, 5, StoneDark);
        c.Box(VerandaLeft, 0, VerandaFront, right, 3, -42, Deck);
        c.Box(VerandaLeft, 0, -42, -56, 3, back + 6, Deck);
        c.Box(55 + east, 0, -42, right, 3, back + 6, Deck);
        c.Box(VerandaLeft, -3, VerandaFront, right, 1, VerandaFront + 2, Teak);
        for (int x = VerandaLeft + 2; x < right - 2; x += 3)
            c.Box(x, -13, VerandaFront + 4, x + 2, 0, VerandaFront + 5, DeepGreen);
        c.Box(VerandaLeft + 2, -14, VerandaFront + 4, right - 2, -12, VerandaFront + 6, DeepGreen);
        c.Box(-16, -20, VerandaFront - 4, 13, 1, VerandaFront, StoneQuoin);
        c.Box(-17, -20, VerandaFront - 8, 14, -1, VerandaFront - 4, Stone);
        c.Box(-18, -20, VerandaFront - 12, 15, -3, VerandaFront - 8, StoneDark);
        c.Box(-16, 1, VerandaFront, 13, 3, VerandaFront + 1, Ivory);
        c.Box(-56, 0, -42, 55 + east, 3, -37, Deck);
        c.HollowBox(-56, 2, -42, 55 + east, eave, back + 1, 5, wall);
        // Carry the room walls through the eaves into the underside of the hip.
        c.HollowBox(-56, eave, -42, 55 + east, eave + 5, back + 1, 3, wall);
        c.Box(-56, eave + 4, -42, 55 + east, eave + 6, back + 1, Teak);
        if (doubleHeight)
        {
            c.Box(VerandaLeft, Storey, VerandaFront, right, Storey + 3, back + 6, Deck);
            c.HollowBox(VerandaLeft, Storey - 3, VerandaFront, right, Storey + 1, back + 6, 3, DeepGreen);
            c.HollowBox(VerandaLeft - 1, Storey + 1, VerandaFront - 1, right + 1, Storey + 3, back + 7, 2, Ivory);
        }

        for (int level = 0; level <= (doubleHeight ? 1 : 0); level++)
        {
            int y = level * Storey;
            int top = y + 44;
            foreach (int x in posts) Post(x, RailZ, y, top);
            for (int i = 1; i < posts.Length; i++)
            {
                int start = posts[i - 1], end = posts[i];
                if (i != 3 || level == 1) Railing(start, end, RailZ, y, false);
                for (int j = 0; j < 9; j++)
                {
                    int drop = formal ? 2 : 10 - j;
                    c.Box(start + j, top - drop, RailZ - 1, start + j + 1, top - drop + 3, RailZ + 1, Ivory);
                    c.Box(end - j, top - drop, RailZ - 1, end - j + 1, top - drop + 3, RailZ + 1, Ivory);
                }
            }
            c.Box(posts[0] - 2, top - 1, RailZ - 2, posts[^1] + 3, top + 3, RailZ + 3, Ivory);
            foreach (int x in (int[])[posts[0], posts[^1]])
            {
                int prev = RailZ;
                foreach (int z in (int[])[-42, -12, 18 + plan.DeskZ, back + 1])
                {
                    Post(x, z, y, top);
                    Railing(prev, z, x, y, true);
                    prev = z;
                }
                c.Box(x - 2, top - 1, RailZ, x + 3, top + 3, back + 3, Ivory);
                int edge = x < 0 ? VerandaLeft : right - 2;
                if (y == 0) c.Box(edge, -3, VerandaFront, edge + 2, 1, back + 6, Teak);
            }

            FrontSash(-34, y);
            FrontSash(32 + east, y);
            if (level == 1)
            {
                FrontSash(-2, y);
                // Two small herb boxes catch the light outside the upstairs doors.
                if (plan.Form.FlowerBox)
                    foreach (int start in (int[])[-45, 21 + east])
                    {
                        c.Box(start, y + 10, RailZ - 6, start + 19, y + 15, RailZ + 1, Teak);
                        c.Box(start - 1, y + 14, RailZ - 7, start + 20, y + 16, RailZ + 1, DeepGreen);
                        c.Box(start + 1, y + 15, RailZ - 6, start + 18, y + 16, RailZ, WindowBoxSoil);
                    }
            }
            foreach (int x in (int[])[-56, 54 + east])
                foreach (int z in (int[])[-23, back - 19])
                {
                    int sign = x < 0 ? -1 : 1;
                    int outer = x + sign;
                    c.Box(outer, y + 11, z - 9, outer + 1, y + 36, z + 10, Ivory);
                    c.Box(x, y + 13, z - 7, x + 1, y + 34, z + 8, Sash);
                    c.Box(outer, y + 13, z - 7, outer + 1, y + 34, z + 8, 0);
                    foreach (int sx in (int[])[-3, 3]) c.Box(outer, y + 13, z + sx, outer + 1, y + 34, z + sx + 1, DeepGreen);
                    foreach (int sy in (int[])[20, 27]) c.Box(outer, y + sy, z - 7, outer + 1, y + sy + 1, z + 8, DeepGreen);
                    if (plan.Form.Shutters)
                        foreach (int dz in (int[])[-15, 10]) c.Box(outer, y + 11, z + dz, outer + 1, y + 36, z + dz + 6, Louver);
                }
            foreach (int x in (int[])[-24, plan.EastWindow])
            {
                c.Box(x - 11, y + 12, back, x + 12, y + 32, back + 2, Ivory);
                c.Box(x - 8, y + 15, back, x + 9, y + 29, back + 2, level == 0 ? 0 : Sash);
                if (level == 1) c.Box(x, y + 15, back + 1, x + 1, y + 29, back + 2, DeepGreen);
            }
        }

        // Draw the load-bearing rafters and fascia below the continuous roof.
        c.Box(VerandaLeft, eave - 1, VerandaFront, right, eave + 1, back + 7, Deck);
        c.Box(-3, eave - 2, VerandaFront, 0, eave, -41, Teak);
        for (int x = VerandaLeft + 3; x < right; x += 9)
            c.Box(x, eave - 2, VerandaFront - 3, x + 2, eave, -41, Teak);
        c.HollowBox(VerandaLeft - 2, eave - 1, VerandaFront - 4, right + 2, eave + 1, back + 10, 3, Ivory);
        c.HollowBox(VerandaLeft - 4, eave + 1, VerandaFront - 6, right + 4, eave + 3, back + 12, 3, DeepGreen);
        Hip(c, VerandaLeft - 6, right + 6, VerandaFront - 8, back + 14, eave + 3, doubleHeight, formal ? 5 : 4);
        if (formal) Pediment(c, eave);
        // Small service flue, kept back from the veranda's leading edge.
        int chimney = eave + (doubleHeight ? 42 : 35);
        int flue = plan.RoomLayout == "gallery" ? 21 : 0;
        c.Box(-52, plan.RoomLayout == null ? 39 : 44, flue + 3, -43, chimney, flue + 13, ChimneyBrick);
        c.Box(-53, chimney - 5, flue + 2, -42, chimney - 3, flue + 14, StoneQuoin);
        c.Box(-53, chimney - 2, flue + 2, -42, chimney, flue + 14, ChimneyCap);
        c.Box(-50, chimney, flue + 5, -45, chimney + 4, flue + 11, ChimneyBrick);
        c.Box(-51, chimney + 3, flue + 4, -44, chimney + 5, flue + 12, ChimneyCap);

        VerandaLantern(c);
        // A slatted settle against the cool return, clear of the doorway.
        foreach (int x in (int[])[-80, -60])
        {
            c.Box(x, 3, -57, x + 2, 11, -55, Teak);
            c.Box(x, 3, -49, x + 2, 21, -47, Teak);
            c.Box(x, 10, -57, x + 2, 11, -47, Teak);
        }
        for (int z = -57; z <= -49; z += 3) c.Box(-81, 11, z, -57, 12, z + 2, Deck);
        for (int y = 13; y <= 19; y += 3) c.Box(-81, y, -50, -57, y + 2, -48, DeepGreen);
        if (plan.Form.FlowerBox)
        {
            Pot(-23, -70, WindowBoxSoil);
            Pot(20, -70, WindowBoxSoil);
            Pot(68 + east, -53, LavenderSoil);
        }
        if (plan.RoomLayout == null)
        {
            BuildRoom(c);
            return VerandaDoor(c);
        }
        var leaf = VerandaDoor(c);
        new VerandaInterior(c).Furnish();
        return leaf;

        void Pot(int x, int z, uint soil)
        {
            for (int y = 3; y < 12; y++)
                for (int dx = -5; dx <= 5; dx++)
                    for (int dz = -5; dz <= 5; dz++)
                    {
                        int r = dx * dx + dz * dz;
                        int radius = y <= 5 ? 3 : y < 10 ? 4 : 5;
                        if (r <= radius * radius) c.Set(x + dx, y, z + dz, y == 11 && r < 16 ? soil : y == 9 ? Teak : ChimneyBrick);
                    }
        }

        void Post(int x, int z, int y, int top)
        {
            if (y == 0)
            {
                c.Box(x - 3, -23, z - 3, x + 4, 1, z + 4, Stone);
                c.Box(x - 3, 1, z - 3, x + 4, 4, z + 4, StoneQuoin);
            }
            int radius = formal ? 2 : 1;
            c.Box(x - 2, y + 3, z - 2, x + 3, y + 11, z + 3, Ivory);
            c.Box(x - 3, y + 10, z - 3, x + 4, y + 12, z + 4, formal ? StoneQuoin : DeepGreen);
            c.Box(x - radius, y + 12, z - radius, x + radius + 1, top, z + radius + 1, Ivory);
            c.Box(x - 2, top - 5, z - 2, x + 3, top - 3, z + 3, Ivory);
            c.Box(x - 3, top - 3, z - 3, x + 4, top, z + 4, Ivory);
        }

        void Railing(int start, int end, int fixedAt, int y, bool alongZ)
        {
            void Rail(int a, int b, int bottom, int upper, int thickness, uint slot)
            {
                if (alongZ) c.Box(fixedAt, y + bottom, a, fixedAt + thickness, y + upper, b, slot);
                else c.Box(a, y + bottom, fixedAt, b, y + upper, fixedAt + thickness, slot);
            }
            Rail(start + 1, end, 5, 7, 2, Ivory);
            Rail(start + 1, end, 16, 18, 2, Teak);
            Rail(start + 1, end, 15, 16, 2, Ivory);
            int bays = Math.Max(1, (end - start) / 12);
            for (int a = start + 2; a < end - 1; a++)
            {
                if (doubleHeight || formal)
                {
                    if ((a - start) % 3 == 0) Rail(a, a + 1, 7, 15, 1, formal ? DeepGreen : Ivory);
                }
                else
                {
                    float t = (float)(a - start - 1) * bays / (end - start - 2);
                    int h = (int)((t - MathF.Floor(t)) * 8f);
                    Rail(a, a + 1, 6 + h, 8 + h, 1, DeepGreen);
                    Rail(a, a + 1, 13 - h, 15 - h, 1, DeepGreen);
                }
            }
        }

        void FrontSash(int x, int y)
        {
            int low = y == 0 ? 12 : 7;
            c.Box(x - 11, y + low - 2, -45, x + 12, y + 37, -40, Ivory);
            c.Box(x - 9, y + low, -44, x + 10, y + 35, -37, Sash);
            c.Box(x - 9, y + low + 11, -42, x + 10, y + 35, -40, UpperGlass);
            c.Box(x - 9, y + low, -46, x + 10, y + 35, -41, 0);
            for (int dx = -5; dx <= 5; dx += 5) c.Box(x + dx, y + low, -43, x + dx + 1, y + 35, -41, DeepGreen);
            for (int dy = low + 5; dy < 35; dy += 6) c.Box(x - 9, y + dy, -43, x + 10, y + dy + 1, -41, DeepGreen);
            c.Box(x - 12, y + low - 2, -47, x + 13, y + low, -41, Teak);
            c.Box(x - 12, y + 37, -46, x + 13, y + 39, -41, Ivory);
            if (!plan.Form.Shutters || x == -2) return;
            foreach (int left in (int[])[x - 18, x + 12])
            {
                c.Box(left, y + low - 1, -45, left + 7, y + 37, -42, Louver);
                foreach (int bar in (int[])[low - 1, 22, 35])
                    c.Box(left, y + bar, -46, left + 7, y + bar + 1, -44, DeepGreen);
            }
        }
    }

    // Closed hips with turned seams along the four diagonals. Use shallow
    // rolled metal for the bungalow and baked clay on the high gallery.
    private static void Hip(CubeCanvas c, int left, int right, int front, int rear, int y, bool clay, int run)
    {
        for (int x = left; x < right; x++)
            for (int z = front; z < rear; z++)
            {
                int dx = Math.Min(x - left, right - 1 - x);
                int dz = Math.Min(z - front, rear - 1 - z);
                int depth = Math.Min(dx, dz);
                int top = y + (clay ? depth / 2 : (depth * 2) / run);
                bool ridge = Math.Abs(dx - dz) <= 1 || Math.Abs(2 * z - front - rear + 1) <= 2;
                bool fold = !clay && (dx < dz ? z : x) % 11 == 0;
                uint paint = clay ? RoofTile(c, dx < dz ? z : x, depth, false, 41) : Zinc;
                c.Box(x, top - 2, z, x + 1, top + 1, z + 1, depth < 2 ? DeepGreen : paint);
                if (ridge || fold) c.Set(x, top + 1, z, clay ? ShingleDark : Seam);
            }
    }

    private static void Pediment(CubeCanvas c, int top)
    {
        // A broad gable projects over the front steps. The small sunburst
        // vent sits back from a stepped rake, inside the real shadow line.
        for (int x = -41; x <= 37; x++)
        {
            int across = Math.Abs(x + 2);
            int rise = (39 - across) * 3 / 5;
            c.Box(x, top - 2, -89, x + 1, top + rise + 2, -85, Sand);
            c.Box(x, top + rise, -94, x + 1, top + rise + 3, -48, Zinc);
            c.Box(x, top + rise - 1, -94, x + 1, top + rise + 2, -91, Ivory);
            c.Box(x, top + rise + 2, -94, x + 1, top + rise + 3, -91, Seam);
            c.Box(x, top - 3, -92, x + 1, top, -85, Ivory);
            c.Box(x, top, -91, x + 1, top + 1, -86, Teak);
        }
        for (int x = -10; x <= 10; x++)
            for (int y = 0; y <= 10; y++)
            {
                int r = x * x + y * y;
                if (r > 100) continue;
                bool spoke = x == 0 || y == 0 || Math.Abs(x) == y;
                c.Box(x - 2, top + 4 + y, -90, x - 1, top + 5 + y, -88, r > 70 || spoke ? Ivory : Louver);
            }
        foreach (int x in (int[])[-35, 31])
        {
            c.Box(x - 4, -19, -89, x + 5, 10, -80, StoneQuoin);
            c.Box(x - 3, 10, -88, x + 4, top - 3, -81, Ivory);
            c.Box(x - 4, top - 8, -89, x + 5, top - 4, -80, Ivory);
        }
    }

    private static void VerandaLantern(CubeCanvas c)
    {
        c.Box(-2, 43, -64, -1, 47, -63, Iron);
        c.Box(-4, 41, -66, 1, 43, -61, DeepGreen);
        c.Box(-3, 36, -65, 0, 41, -62, WindowGlow);
        c.Box(-4, 35, -66, 1, 36, -61, Iron);
        foreach (int x in (int[])[-4, 0])
            foreach (int z in (int[])[-66, -62]) c.Box(x, 36, z, x + 1, 41, z + 1, Iron);
    }

    private static uint[] VerandaDoor(CubeCanvas c)
    {
        c.Box(-14, 2, -45, 11, 40, -37, Ivory);
        c.Box(-11, 3, -46, 8, 36, -37, 0);
        c.Box(-15, 39, -46, 12, 41, -38, DeepGreen);
        uint[] door = new uint[DoorWidth * DoorHeight * DoorDepth];
        for (int x = 0; x < DoorWidth; x++)
            for (int y = 0; y < DoorHeight; y++)
            {
                int i = x + y * DoorWidth, plane = DoorWidth * DoorHeight;
                door[i + plane * 2] = ChaosRoomSlot.Walnut;
                door[i + plane] = y >= 22 && y < 30 && x >= 3 && x <= 15 ? Sash : Teak;
                if (x is 0 or 9 or 18 || y is 0 or 12 or 21 or 30 || y >= 22 && x is 5 or 13) door[i] = Teak;
                if (x is 14 or 15 && y >= 18 && y <= 22) door[i] = Iron;
            }
        return door;
    }
}
