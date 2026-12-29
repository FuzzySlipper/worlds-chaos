using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    internal int StreetSteps { get; private set; }
    internal (int Top, int Back) StreetTread(int n) => (-3 - 2 * n, -66 - WalkDepth - 4 * n);

    // The two standard steps bring the threshold to the nominal plot level.
    // On sloping ground continue the flight until it meets the flagstones.
    private int ExtendSteps(CubeCanvas c)
    {
        if (WalkDepth > 0)
        {
            int front = -60 - WalkDepth;
            c.Box(-15,-25,front-6,12,-1,front-3,RiverBrick);
            c.Box(-15,-25,front-3,12,1,front,RiverBrick);
            c.Box(-15,-2,front-6,12,-1,front-3,Flagstone);
            c.Box(-15,0,front-3,12,1,front,Flagstone);
        }
        int n = 0;
        while (true)
        {
            var (top, back) = StreetTread(n);
            int ground = c.Ground(-2, back - 2);
            if (top <= ground + 2 || back <= -210) return n;
            c.Box(-15, ground - 6, back - 4, 12, top - 1, back, Bluestone);
            c.Box(-15, top - 1, back - 4, 12, top, back, Flagstone);
            n++;
        }
    }

    // The quayside buildings keep the same furnished hall and latch as the
    // other studies. Their roof spaces, loft and upper storeys are exteriors.
    private static uint[] BuildQuayHouse(CubeCanvas c)
    {
        var plan = c.Plan;
        int right = 54 + plan.East, back = plan.BackWall;
        const int left = -56, front = -42;
        bool station = plan.Form.Urban == "station", works = plan.Form.Urban == "works";
        bool lodgings = plan.Form.Urban == "lodgings";
        int eave = works ? 62 : station ? 86 : lodgings ? 84 : 88;
        uint brick = works ? BuffStock : station ? RedStock : lodgings ? OchreWash : PurpleStock;
        uint trim = works ? RedStock : Freestone;

        c.HollowBox(left, -36, front, right + 1, 12, back + 1, 5, Bluestone);
        c.HollowBox(left, 12, front, right + 1, eave + 1, back + 1, 5, brick);
        c.HollowBox(left - 1, 9, front - 1, right + 2, 12, back + 2, 7, Freestone);
        c.HollowBox(left - 1, eave - 4, front - 1, right + 2, eave - 2, back + 2, 5, trim);
        c.HollowBox(left - 2, eave - 2, front - 2, right + 3, eave, back + 3, 5, Bluestone);
        if (lodgings)
        {
            c.HollowBox(left, 11, front, right + 1, 45, back + 1, 5, RedStock);
            c.HollowBox(left - 1, 47, front - 1, right + 2, 50, back + 2, 4, Freestone);
        }

        // Corner piers, a projecting water table and a continuous tie at the
        // floor. Avoid a band through the high factory lights.
        foreach (int x in (int[])[left + 2, right - 2])
            foreach (int z in (int[])[front + 2, back - 2])
            {
                c.Box(x - 5, -21, z - 5, x + 6, 11, z + 6, Bluestone);
                c.Box(x - 6, 9, z - 6, x + 7, 12, z + 7, Freestone);
                c.Box(x - 4, 12, z - 4, x + 5, eave - 3, z + 5, works ? RedStock : lodgings ? Freestone : brick);
                c.Box(x - 5, eave - 6, z - 5, x + 6, eave - 3, z + 6, trim);
            }
        if (!works)
        {
            c.HollowBox(left - 2, 44, front - 2, right + 3, 46, back + 3, 5, station || lodgings ? Freestone : ArchBrick);
            c.HollowBox(left - 1, 46, front - 1, right + 2, 47, back + 2, 5, station ? Bluestone : Freestone);
        }

        // Pairs of deep brick reveals on the street. The entrance has a
        // movable leaf with an iron kick plate and arched limestone surround.
        QuayFace facade = new(c, front, false, -1);
        foreach (int x in (int[])[-34, 32 + plan.East])
        {
            YardLight(facade, x, works ? 11 : 14, works ? 48 : 33, works ? 14 : 11, works ? 6 : 4,
                trim, warm: x < 0 && !works);
            if (!works && !lodgings) YardLight(facade, x, 53, 72, 10, 5, trim, warm: x > 0 && !station);
            // Recess a small barred cellar light in the stone plinth.
            facade.Box(x - 7, 1, 0, x + 8, 8, 2, StoneDark);
            facade.Box(x - 6, 2, 1, x + 7, 7, 2, CastIron);
            for (int u = x - 5; u <= x + 5; u += 3) facade.Box(u, 2, 2, u + 1, 7, 3, Bluestone);
            facade.Box(x - 7, 7, 0, x + 8, 8, 3, Bluestone);
        }
        if (station) YardLight(facade, -2, 53, 72, 10, 5, Freestone, false);

        foreach (int x in (int[])[left, right])
        {
            QuayFace side = new(c, x, true, x == left ? -1 : 1);
            for (int i = 1; i <= 3; i++)
            {
                int z = front + (back - front) * i / 4;
                YardLight(side, z, works ? 13 : 14, works ? 47 : 33, 9, 4, trim, false);
                if (!works) YardLight(side, z, 53, 72, 9, 4, trim, false);
            }
            // The iron shoe projects below the last clamp.
            side.Box(front + 7, -4, 1, front + 10, eave, 3, CastIron);
            foreach (int y in (int[])[4, 30, eave - 10])
                side.Box(front + 6, y, 1, front + 11, y + 2, 4, Enamel);
        }

        QuayFace rear = new(c, back, false, 1);
        foreach (int x in (int[])[-24, plan.EastWindow])
        {
            rear.Box(x - 11, 12, 0, x + 12, 15, 3, Freestone);
            rear.Box(x - 11, 30, 0, x + 12, 33, 2, trim);
            if (!works) YardLight(rear, x, 53, 72, 10, 4, trim, false);
        }

        if (works) Northlight(c, right, back, eave);
        else if (station) StationRoof(c, right, back, eave);
        else if (lodgings) Lodgings(c, right, back, eave);
        else WarehouseRoof(c, right, back, eave);

        var door = BuildPorchAndDoorway(c, -2, front);
        for (int i = 0; i < door.Length; i++)
        {
            if (door[i] == DoorWood) door[i] = lodgings ? DoorWood : station ? Enamel : GoodsDoor;
            if (door[i] == WindowGlow) door[i] = lodgings ? LamplitGlass : SkyGlass;
        }
        for (int x = -15; x <= 11; x++)
        {
            int rise = 36 - (x + 2) * (x + 2) / 26;
            c.Box(x, rise, -46, x + 1, rise + 4, -41, Freestone);
        }
        c.Box(-4, 36, -47, 1, 41, -42, Freestone);
        if (station || works) Canopy(c, works ? 18 : 24);
        else
        {
            c.Box(-20, 40, -45, 17, 43, -42, Bluestone);
            c.Box(-19, 43, -46, 16, 44, -42, Freestone);
        }
        StreetLamp(c, -19);
        if (plan.Form.Urban == "warehouse") Freight(c, plan.East);
        // An iron handrail catches the light at the edge of the landing.
        foreach (int x in (int[])[-19, 15])
        {
            c.Box(x, 3, -60, x + 2, 18, -58, CastIron);
            c.Box(x - 1, 17, -61, x + 3, 19, -57, Enamel);
            c.Box(x, 15, -60, x + 2, 17, -42, CastIron);
            for (int z = -55; z <= -46; z += 4) c.Box(x, 3, z, x + 1, 15, z + 1, Enamel);
        }
        c.Box(-11, 3, -42, 8, 36, -36, 0);
        BuildRoom(c);
        return door;
    }

    // Low freight platform beside the entrance. Two banded cases and a
    // smaller one above them leave the first-floor hoist free to read.
    private static void Freight(CubeCanvas c, int east)
    {
        var dock = c.Shift(east, 0);
        dock.Box(22, -25, -62, 54, 1, -42, Bluestone);
        dock.Box(21, 1, -63, 55, 3, -42, TimberDark);
        Case(23, 3, -59, 12, 10);
        Case(36, 3, -60, 16, 14);
        Case(39, 17, -57, 11, 7);

        void Case(int x, int y, int z, int width, int height)
        {
            dock.Box(x, y, z, x + width, y + height, z + width, Planks);
            foreach (int at in (int[])[x + 2, x + width - 3])
                dock.Box(at, y, z - 1, at + 1, y + height + 1, z + width, CastIron);
            foreach (int at in (int[])[y, y + height - 2])
                dock.Box(x, at, z - 1, x + width, at + 2, z + 1, Timber);
        }
    }

    // A positive depth is proud of the wall. Keep the pane, iron sash and
    // arch in the same section on all four elevations.
    private readonly record struct QuayFace(CubeCanvas C, int Plane, bool Side, int Sign)
    {
        internal void Box(int u, int y, int d, int end, int top, int depth, uint slot)
        {
            int start = Plane + (Sign > 0 ? d : 1 - depth);
            int stop = Plane + (Sign > 0 ? depth : 1 - d);
            if (Side) C.Box(start, y, u, stop, top, end, slot);
            else C.Box(u, y, start, end, top, stop, slot);
        }
    }

    private static void YardLight(QuayFace wall, int x, int sill, int spring, int radius, int rise, uint trim, bool warm)
    {
        wall.Box(x - radius - 3, sill - 2, 0, x + radius + 4, sill, 4, Freestone);
        for (int u = -radius - 2; u <= radius + 2; u++)
        {
            int a = Math.Abs(u), at = x + u;
            int head = spring + (int)Math.Round(rise * (1.0 - Math.Pow(Math.Min(a, radius) / (double)radius, 2)));
            if (a <= radius)
            {
                // Recessed cast-iron lights. Keep a cool band of reflected
                // sky above a few panes which catch the lamplight.
                wall.Box(at, sill, -2, at + 1, head, 2, 0);
                wall.Box(at, sill, -3, at + 1, head, -2, warm ? LamplitGlass : SmokedGlass);
                wall.Box(at, spring - 5, -3, at + 1, head, -2, SkyGlass);
                if (a == radius || a % 5 == 0)
                    wall.Box(at, sill, -2, at + 1, head, -1, CastIron);
                for (int y = sill + 6; y < head - 1; y += 6)
                    wall.Box(at, y, -2, at + 1, y + 1, -1, CastIron);
                wall.Box(at, spring - 1, -2, at + 1, spring + 1, 0, Enamel);
                wall.Box(at, head - 1, -2, at + 1, head, 0, CastIron);
            }
            else wall.Box(at, sill, 0, at + 1, head, 2, trim == Freestone ? RedStock : ArchBrick);
            wall.Box(at, head, 0, at + 1, head + 3, 3, a <= 1 ? Freestone : trim);
            if (a <= 1) wall.Box(at, head - 1, 2, at + 1, head + 4, 4, Freestone);
        }
    }

    private static void Canopy(CubeCanvas c, int half)
    {
        int front = half == 24 ? -66 : -57;
        for (int z = front; z <= -42; z++)
        {
            int y = 39 + (z - front) / 5;
            c.Box(-2 - half, y, z, half - 1, y + 2, z + 1, Enamel);
            if ((z - front) % 5 == 0) c.Box(-2 - half, y - 1, z, half - 1, y, z + 1, CastIron);
        }
        c.Box(-3 - half, 37, front - 1, half, 40, front + 1, CastIron);
        foreach (int x in (int[])[-17, 13])
        {
            c.Box(x, 28, -46, x + 2, 42, -41, CastIron);
            for (int k = 0; k < 12; k++)
                c.Box(x, 28 + k, -46 - k, x + 2, 31 + k, -44 - k, Enamel);
        }
    }

    private static void StreetLamp(CubeCanvas c, int x)
    {
        c.Box(x - 1, 25, -46, x + 2, 33, -42, CastIron);
        c.Box(x - 1, 31, -54, x + 2, 33, -44, CastIron);
        c.Box(x, 27, -53, x + 1, 32, -52, CastIron);
        c.Box(x - 2, 26, -55, x + 3, 28, -50, CastIron);
        c.Box(x - 1, 22, -54, x + 2, 26, -51, WindowGlow);
        c.Box(x - 2, 21, -55, x + 3, 22, -50, CastIron);
        foreach (int dx in (int[])[-2, 2])
            foreach (int z in (int[])[-55, -51]) c.Box(x + dx, 22, z, x + dx + 1, 26, z + 1, CastIron);
    }

    // The station house has a low slate hip, paired chimney pots and a
    // clock set in a projecting brick dormer. The hands are fixed scenery.
    private static void StationRoof(CubeCanvas c, int right, int back, int eave)
    {
        c.HollowBox(-60, eave, -46, right + 5, eave + 3, back + 5, 6, Freestone);
        for (int x = -61; x <= right + 5; x++)
            for (int z = -47; z <= back + 5; z++)
            {
                int dx = Math.Min(x + 61, right + 5 - x), dz = Math.Min(z + 47, back + 5 - z);
                int y = eave + 3 + Math.Min(dx, dz) * 2 / 3;
                c.Box(x, y - 2, z, x + 1, y + 1, z + 1, dx < 2 || dz < 2 ? CastIron : RoofSlate);
                if (Math.Abs(dx - dz) <= 1 || Math.Abs(2 * z - (back - 42)) <= 2)
                    c.Set(x, y + 1, z, RidgeSlate);
            }
        foreach (int x in (int[])[-45, right - 11])
        {
            c.Box(x - 5, eave - 5, -3, x + 6, 124, 15, RedStock);
            c.Box(x - 6, 119, -4, x + 7, 121, 16, ArchBrick);
            c.Box(x - 6, 123, -4, x + 7, 126, 16, Bluestone);
            for (int z = 0; z <= 12; z += 6)
            {
                c.Box(x - 2, 126, z - 2, x + 3, 133, z + 3, PurpleStock);
                c.Box(x - 2, 131, z - 2, x + 3, 132, z + 3, CastIron);
            }
        }
        for (int x = -24; x <= 20; x++)
        {
            int y = 121 - Math.Abs(x + 2) * 2 / 3;
            c.Box(x, 84, -46, x + 1, y, -32, RedStock);
            c.Box(x, y - 1, -51, x + 1, y + 2, -16, RoofSlate);
            c.Box(x, y - 2, -51, x + 1, y, -47, Freestone);
        }
        c.Box(-25, 86, -49, 22, 89, -43, Freestone);
        const int cy = 101;
        for (int dx = -11; dx <= 11; dx++)
            for (int dy = -11; dy <= 11; dy++)
            {
                int r = dx * dx + dy * dy;
                if (r > 121) continue;
                uint slot = r > 102 ? Enamel : r > 71 ? CastIron : ClockFace;
                if (r >= 44 && r <= 71 && (dx == 0 || dy == 0 || Math.Abs(2 * Math.Abs(dx) - Math.Abs(dy)) <= 1
                    || Math.Abs(2 * Math.Abs(dy) - Math.Abs(dx)) <= 1)) slot = CastIron;
                c.Box(dx - 2, cy + dy, -49, dx - 1, cy + dy + 1, -45, slot);
            }
        c.Box(-2, cy, -50, -1, cy + 8, -48, CastIron);
        for (int i = 0; i <= 5; i++) c.Box(-2 + i, cy - i / 2 - 1, -50, i, cy - i / 2 + 1, -48, CastIron);
        c.Box(-3, cy - 1, -51, 0, cy + 2, -49, CastIron);
    }

    // A residential infill house. The lower roof pitch is steep enough to
    // tuck the three dormers into it without adding another full brick floor.
    private static void Lodgings(CubeCanvas c, int right, int back, int eave)
    {
        c.HollowBox(-60, eave, -46, right + 5, eave + 3, back + 5, 6, Freestone);
        for (int x = -59; x <= right + 3; x++)
            for (int z = -45; z <= back + 3; z++)
            {
                int dx = Math.Min(x + 59, right + 3 - x), dz = Math.Min(z + 45, back + 3 - z);
                int depth = Math.Min(dx, dz);
                int y = eave + 4 + Math.Min(depth, 12) * 2 + Math.Max(0, depth - 12) / 4;
                c.Box(x, y - 4, z, x + 1, y + 1, z + 1, depth == 12 || depth == 0 || Math.Abs(dx - dz) < 2 ? RidgeSlate : RoofSlate);
            }
        foreach (int x in (int[])[-45, right - 11])
        {
            // Party walls showing above the slate, with three salt-glazed pots.
            c.Box(x - 4, eave, 8, x + 5, 122, 30, PurpleStock);
            c.Box(x - 5, 121, 7, x + 6, 124, 31, Bluestone);
            for (int z = 11; z < 30; z += 8)
            {
                c.Box(x - 2, 124, z - 2, x + 3, 131, z + 3, ArchBrick);
                c.Box(x - 3, 129, z - 3, x + 4, 131, z + 4, ChimneyCap);
            }
        }
        foreach (int x in (int[])[-34, -2, 32 + c.Plan.East])
        {
            c.Box(x - 10, 51, -44, x + 11, 78, -41, Freestone);
            c.Box(x - 8, 52, -45, x + 9, 76, -42, Enamel);
            c.Box(x - 7, 52, -46, x + 8, 75, -43, x > 0 ? LamplitGlass : SmokedGlass);
            c.Box(x - 7, 69, -46, x + 8, 75, -44, SkyGlass);
            c.Box(x, 52, -47, x + 1, 76, -44, CastIron);
            foreach (int y in (int[])[60, 68]) c.Box(x - 7, y, -47, x + 8, y + 1, -44, CastIron);
            c.Box(x - 12, 77, -46, x + 13, 79, -41, Bluestone);
            c.Box(x - 11, 79, -47, x + 12, 80, -41, Freestone);
            // Shallow iron guard, set forward from the tall sash.
            c.Box(x - 11, 49, -53, x + 12, 52, -42, Freestone);
            if (x == -2 && c.Plan.Form.FlowerBox)
            {
                c.Box(x - 9, 54, -58, x + 10, 59, -52, Timber);
                c.Box(x - 10, 58, -59, x + 11, 60, -52, Enamel);
                c.Box(x - 9, 59, -58, x + 10, 60, -53, WindowBoxSoil);
            }
            c.Box(x - 11, 52, -53, x + 12, 53, -51, CastIron);
            c.Box(x - 11, 62, -53, x + 12, 64, -51, CastIron);
            for (int u = -10; u <= 10; u += 4)
                c.Box(x + u, 53, -53, x + u + 1, 62, -52, CastIron);
            foreach (int dx in (int[])[-11, 10])
            {
                c.Box(x + dx, 52, -53, x + dx + 2, 64, -51, CastIron);
                c.Box(x + dx, 62, -52, x + dx + 2, 64, -42, CastIron);
            }
            // Weathered dormer cheeks, sill flashing and a small paired light.
            c.Box(x - 9, 88, -43, x + 10, 108, -32, RidgeSlate);
            c.Box(x - 7, 91, -44, x + 8, 107, -42, Freestone);
            c.Box(x - 5, 93, -45, x + 6, 105, -42, x < 0 ? LamplitGlass : SmokedGlass);
            c.Box(x, 93, -46, x + 1, 105, -44, CastIron);
            c.Box(x - 5, 99, -46, x + 6, 100, -44, CastIron);
            c.Box(x - 9, 90, -46, x + 10, 92, -43, Enamel);
            for (int u = -11; u <= 11; u++)
            {
                int top = 113 - Math.Abs(u) / 2;
                c.Box(x + u, 107, -44, x + u + 1, top + 1, -33, Enamel);
                c.Box(x + u, top, -47, x + u + 1, top + 2, -31, RidgeSlate);
                c.Box(x + u, top - 1, -47, x + u + 1, top, -44, Freestone);
            }
        }
    }

    // A hoist over two stacked loading doors. The gable steps rise in full
    // masonry courses with a stone weathering cap on each horizontal tread.
    private static void WarehouseRoof(CubeCanvas c, int right, int back, int eave)
    {
        int centre = (right - 56) / 2;
        for (int x = -56; x <= right; x++)
        {
            int h = Math.Abs(x - centre), top = eave + 55 - h * 110 / (right + 56);
            c.Box(x, top - 3, -43, x + 1, top + 1, back + 2, RoofSlate);
            int cap = eave + 5 + Math.Max(0, 7 - (h + 3) * 14 / (right + 57)) * 8;
            cap = Math.Max(cap, top + 1);
            c.Box(x, eave - 2, -45, x + 1, cap, -39, PurpleStock);
            c.Box(x, eave - 2, back - 3, x + 1, top, back + 1, PurpleStock);
            c.Box(x, cap, -46, x + 1, cap + 3, -38, Freestone);
            c.Box(x, cap + 3, -47, x + 1, cap + 4, -37, Bluestone);
        }
        foreach (int x in (int[])[-50, -18, 15, right - 5])
        {
            c.Box(x - 2, 11, -46, x + 3, eave + 3, -41, PurpleStock);
            c.Box(x - 3, eave, -47, x + 4, eave + 4, -41, ArchBrick);
            foreach (int y in (int[])[40, 81])
            {
                c.Box(x - 2, y, -47, x + 3, y + 2, -45, CastIron);
                c.Box(x, y - 2, -47, x + 1, y + 4, -45, CastIron);
            }
        }
        foreach (int bottom in (int[])[49, 88])
        {
            c.Box(-15, bottom - 3, -48, 12, bottom, -41, Freestone);
            c.Box(-14, bottom, -46, 11, bottom + 30, -41, CastIron);
            c.Box(-12, bottom, -47, 9, bottom + 27, -45, GoodsDoor);
            c.Box(-2, bottom, -48, -1, bottom + 27, -45, CastIron);
            foreach (int y in (int[])[bottom + 4, bottom + 22])
            {
                c.Box(-13, y, -48, -6, y + 2, -46, CastIron);
                c.Box(3, y, -48, 10, y + 2, -46, CastIron);
            }
            c.Box(-14, bottom + 29, -48, 11, bottom + 32, -43, ArchBrick);
        }
        c.Box(-4, 124, -73, 1, 129, -39, TimberDark);
        for (int i = 0; i < 17; i++) c.Box(-3, 109 + i, -47 - i, 0, 112 + i, -45 - i, CastIron);
        c.Box(-5, 123, -71, 2, 130, -68, CastIron);
        c.Box(-2, 98, -70, -1, 125, -69, Iron);
        c.Box(-3, 97, -71, 0, 100, -68, CastIron);
        c.Box(-2, 94, -70, 1, 98, -69, CastIron);
        c.Box(0, 95, -70, 2, 97, -69, CastIron);
    }

    // Three asymmetric workshop roof spans. The upright side of each tooth
    // carries the glazed strip. A tapering flue rises behind the end wall.
    private static void Northlight(CubeCanvas c, int right, int back, int eave)
    {
        for (int i = 0; i < 3; i++)
        {
            int start = -58 + (right + 61) * i / 3, end = -58 + (right + 61) * (i + 1) / 3;
            for (int x = start; x < end; x++)
            {
                int rise = (x - start) * 27 / (end - start - 1);
                int top = eave + rise;
                c.Box(x, eave - 2, -43, x + 1, top + 1, -39, BuffStock);
                c.Box(x, eave - 2, back - 3, x + 1, top + 1, back + 2, BuffStock);
                c.Box(x, top, -46, x + 1, top + 3, back + 4, RoofSlate);
                c.Box(x, top - 1, -46, x + 1, top + 1, -43, CastIron);
                if (rise > 12)
                {
                    c.Box(x, eave + 4, -44, x + 1, top - 3, -41, SkyGlass);
                    if ((x - start) % 6 == 0) c.Box(x, eave + 4, -45, x + 1, top - 2, -43, CastIron);
                    c.Box(x, eave + 9, -45, x + 1, eave + 10, -43, CastIron);
                }
            }
            c.Box(end - 2, eave, -43, end, eave + 27, back + 1, SkyGlass);
            for (int z = -43; z <= back; z += 9)
                c.Box(end - 3, eave, z, end + 1, eave + 28, z + 1, CastIron);
        }
        foreach (int x in (int[])[-16, 13])
        {
            c.Box(x - 2, 10, -45, x + 2, 59, -41, RedStock);
            c.Box(x - 3, 54, -46, x + 3, 57, -40, Freestone);
        }
        YardLight(new(c, -42, false, -1), -2, 44, 51, 7, 3, RedStock, false);
        // The supply riser and red cast valve sit clear of the doorway.
        int pipe = 22 + c.Plan.East / 4;
        c.Box(pipe - 1, -5, -48, pipe + 2, 56, -45, Enamel);
        c.Box(pipe - 1, 54, -48, pipe + 2, 57, -41, CastIron);
        foreach (int y in (int[])[6, 15, 28, 46])
            c.Box(pipe - 2, y, -49, pipe + 3, y + 2, -41, CastIron);
        c.Box(pipe - 1, 20, -52, pipe + 2, 23, -46, CastIron);
        for (int x = -5; x <= 5; x++)
            for (int y = -5; y <= 5; y++)
            {
                int r = x * x + y * y;
                if (r <= 27 && (r >= 14 || x == 0 || y == 0)) c.Box(pipe + x, 21 + y, -53, pipe + x + 1, 22 + y, -51, ArchBrick);
            }
        const int chimney = -46;
        for (int y = 12; y < 156; y++)
        {
            int w = 10 - (y - 12) / 34;
            bool band = y is 33 or 34 or 70 or 71 or 107 or 108 or 141 or 142;
            bool lip = y is >= 146 and < 150 or >= 153;
            if (lip) w += 2;
            for (int x = -w; x <= w; x++)
                for (int z = -w; z <= w; z++)
                {
                    int r = x * x + z * z;
                    if (r > w * w || (r < (w - 3) * (w - 3) && y > eave)) continue;
                    c.Set(chimney + x, y, back - 12 + z, band ? CastIron : lip ? BuffStock : y >= 150 ? PurpleStock : RedStock);
                }
        }
    }
}
