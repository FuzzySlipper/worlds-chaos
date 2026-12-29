using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Work outwards from the two crown posts. The bay settings stretch
    // the ring of lattice and the rafters. Only the threshold stays put.
    private static uint[] BuildCaravanHouse(CubeCanvas c)
    {
        var plan = c.Plan;
        bool hall = plan.Form.Urban == "council", silk = plan.Form.Urban == "silkyard";
        bool mill = plan.Form.Urban == "sailmill";
        int x = plan.DeskX - 1, z = plan.DeskZ + 2;
        var round = c.Shift(x, z);
        int rx = 57 + plan.DeskX, rz = 45 + plan.DeskZ;
        int eave = hall ? 52 : silk ? 47 : mill ? 48 : 41;
        uint cloth = hall ? Mulberry : silk ? IndigoCloth : mill ? Saffron : Fleece;
        uint belt = hall ? IndigoCloth : silk ? Lake : mill ? Mulberry : Woad;
        FeltWall(round, rx, rz, eave, hall ? Mulberry : mill ? FeltShade : Felt, belt);
        if (silk) SaddleRoof(round, rx + 6, rz + 8, eave);
        else
        {
            FeltRoof(round, rx + 5, rz + 5, eave, hall ? 77 : mill ? 69 : 67,
                hall ? 27 : mill ? 21 : 12, cloth, belt);
            if (hall)
            {
                LanternRing(round, 74, 94, 29, Mulberry);
                FeltRoof(round, 39, 39, 93, 119, 10, Russet, IndigoCloth);
                RoofEye(round, 10, 118);
                // A pair of huge bowed spars cradle the upper chamber.
                foreach (int side in (int[])[-1, 1])
                    Bow(round, side, rx - 9, -18, 113);
            }
            else if (mill) MillHead(round);
            else RoofEye(round, 12, 66);
        }
        var door = CaravanThreshold(c, belt, hall);
        if (silk) SilkStalls(c);
        if (mill) MillYard(c);
        if (hall) CouncilPorch(c);
        if (plan.Form.Urban == "wheelwright") WheelYard(c);

        // Streamers are separate moving meshes attached at these pins.
        var pin = WindPin(plan);
        int u = (int)pin.X, v = (int)pin.Z, high = (int)pin.Y;
        int baseY = hall ? 111 : mill ? 119 : silk ? 75 : 54;
        c.Box(u - 1, baseY, v - 1, u + 2, high + 3, v + 2, Tar);
        for (int j = 0; j < 3; j++) c.Box(u - 2, high - 5 + j * 4, v - 2, u + 3, high - 3 + j * 4, v + 3, j == 1 ? Russet : Buckle);
        c.Box(u - 1, high + 5, v - 1, u + 2, high + 9, v + 2, Buckle);
        CaravanRoom(c);
        return door;
    }

    internal static Vector3 WindPin(Chaos.Buildings.CottagePlan p) => p.Form.Urban switch
    {
        "council" => new(p.DeskX - 1, 155, p.DeskZ + 12),
        "sailmill" => new(p.DeskX - 1, 147, p.DeskZ + 2),
        "silkyard" => new(p.DeskX - 42, 109, p.DeskZ + 2),
        _ => new(p.DeskX - 1, 88, p.DeskZ + 14)
    };

    // Thin cords and thicker poles have the same endpoints. Keep contact
    // between successive cross sections, even on a steep rake.
    private static void Spar(CubeCanvas c, Vector3 from, Vector3 to, int size, uint slot)
    {
        var d = Vector3.Abs(to - from);
        int n = Math.Max(1, (int)MathF.Ceiling(MathF.Max(d.X, MathF.Max(d.Y, d.Z))));
        int lastX = 0, lastY = 0, lastZ = 0;
        for (int i = 0; i <= n; i++)
        {
            var p = Vector3.Lerp(from, to, i / (float)n);
            int x = (int)MathF.Round(p.X) - size / 2, y = (int)MathF.Round(p.Y) - size / 2, z = (int)MathF.Round(p.Z) - size / 2;
            // A single cord needs an elbow where it would touch the
            // previous cell only at a corner. Join the three axes in order.
            if (size == 1 && i > 0)
            {
                if (x != lastX) c.Set(x, lastY, lastZ, slot);
                if (y != lastY) c.Set(x, y, lastZ, slot);
            }
            c.Box(x, y, z, x + size, y + size, z + size, slot);
            (lastX, lastY, lastZ) = (x, y, z);
        }
    }

    private static void FeltWall(CubeCanvas c, int rx, int rz, int eave, uint wall, uint belt, int footing = -35)
    {
        uint lining = c.Plan.RoomLayout switch
        {
            "silkyard" => ChaosRoomSlot.Inset, "sailmill" => ChaosRoomSlot.Walnut,
            "wheelwright" => ChaosRoomSlot.Slate,
            _ => wall == Mulberry ? Mulberry : FeltShade
        };
        for (int z = -rz; z <= rz; z++)
            for (int x = -rx; x <= rx; x++)
            {
                float u = x / (float)rx, v = z / (float)rz;
                float distance = (1 - MathF.Sqrt(u * u + v * v)) * rz;
                if (distance < 0) continue;
                c.Box(x, -3, z, x + 1, 2, z + 1, Larch);
                if (distance > 5) continue;
                int t = (int)MathF.Round((MathF.Atan2(u, v) + MathF.PI) * 54);
                c.Box(x, footing, z, x + 1, 5, z + 1, distance > 2 || footing == 0 ? Tar : StoneDark);
                c.Box(x, 4, z, x + 1, 9, z + 1, Tar);
                if (distance < 3.3f)
                {
                    c.Box(x, 9, z, x + 1, eave, z + 1, wall);
                    if (t % 28 == 0) c.Box(x, 10, z, x + 1, eave, z + 1, FeltShade);
                    c.Box(x, 9, z, x + 1, 13, z + 1, belt);
                    c.Set(x, 11, z, Fleece);
                    c.Box(x, 24, z, x + 1, 26, z + 1, belt);
                    c.Set(x, 26, z, Cord);
                    c.Box(x, eave - 8, z, x + 1, eave, z + 1, belt);
                    int dy = Math.Abs(t % 12 - 6);
                    c.Set(x, eave - 7 + dy, z, Fleece);
                    c.Set(x, eave - 8 + dy, z, Saffron);
                    if (t % 28 == 1) c.Box(x, 5, z, x + 1, eave, z + 1, Tar);
                }
                else
                {
                    // A light felt lining above the kick rail keeps the
                    // lattice legible without showing the outside straps.
                    if (distance < 4.15f) c.Box(x, 9, z, x + 1, eave, z + 1, lining);
                    c.Box(x, 4, z, x + 1, 10, z + 1, Russet);
                    for (int h = 10; h < eave - 4; h++)
                        if ((t + h) % 13 < 2 || (t + 130 - h) % 13 < 2)
                            c.Set(x, h, z, (t + h) % 13 < 2 ? Larch : Tar);
                    c.Box(x, eave - 5, z, x + 1, eave + 1, z + 1, Larch);
                }
            }
    }

    // A taut cover consists of individually lapped gores, a broad woven
    // hem and a single stitched figure repeated on the slope. The radial
    // poles and the underside of the cover remain visible from the floor.
    private static void FeltRoof(CubeCanvas c, int rx, int rz, int eave, int peak,
        int ring, uint cloth, uint hem)
    {
        int panels = rx < 48 ? 12 : 16;
        for (int x = -rx; x <= rx; x++)
            for (int z = -rz; z <= rz; z++)
            {
                float u = x / (float)rx, v = z / (float)rz;
                float r = MathF.Sqrt(u * u + v * v);
                if (r > 1 || r * rx < ring - 1) continue;
                float turns = (MathF.Atan2(u, v) / MathF.Tau + .5f) * panels;
                float edge = Math.Abs(turns - MathF.Round(turns));
                int k = (int)MathF.Round(edge * r * rx * MathF.Tau / panels);
                int margin = (int)((1 - r) * rz);
                float t = Math.Clamp((1 - r) / (1 - ring / (float)rx), 0, 1);
                int y = eave + (int)MathF.Round((peak - eave) * t - 3.5f * MathF.Sin(t * MathF.PI) + edge * 2);
                uint tone = margin switch { < 3 => hem, 3 => Fleece, 4 => Saffron, < 7 => hem, _ => cloth };
                bool cord = k == 0 && margin > 1;
                int knot = k + Math.Abs(margin - 11);
                if (rx >= 46 && knot <= 5) tone = knot == 5 ? hem : knot is 1 or 2 ? Saffron : Fleece;
                if (t > .86f) tone = hem;
                if (t > .93f) tone = Russet;
                if (margin == 0) c.Box(x, y - 4, z, x + 1, y + 1, z + 1, hem);
                c.Box(x, y - 3, z, x + 1, y + 1, z + 1, tone);
                c.Set(x, y - 3, z, margin < 3 ? Tar : Felt);
                if (cord) c.Box(x, y, z, x + 1, y + 2, z + 1, cloth == Fleece ? Cord : FeltShade);
                if (k <= 1 && margin > 3) c.Box(x, y - 6, z, x + 1, y - 3, z + 1, margin % 21 < 2 ? Saffron : Russet);
            }
    }

    private static void LanternRing(CubeCanvas c, int low, int high, int radius, uint field)
    {
        for (int z = -radius - 2; z <= radius + 2; z++)
            for (int x = -radius - 2; x <= radius + 2; x++)
            {
                float r = MathF.Sqrt(x * x + z * z);
                if (r < radius - 3 || r > radius + 2) continue;
                int turn = (int)((MathF.Atan2(z, x) / MathF.Tau + 1) * 16 * 12) % 12;
                if (r <= radius)
                {
                    c.Box(x, low - 4, z, x + 1, high, z + 1, turn < 4 ? field : LamplitGlass);
                    if (turn is 4 or 8) c.Box(x, low, z, x + 1, high, z + 1, Tar);
                    c.Set(x, high - 7, z, Larch);
                }
                c.Box(x, low, z, x + 1, low + 5, z + 1, field);
                c.Set(x, low + 3, z, Buckle);
                c.Box(x, high - 4, z, x + 1, high + 1, z + 1, Tar);
            }
    }

    private static void RoofEye(CubeCanvas c, int r, int y)
    {
        for (int z = -r - 3; z <= r + 3; z++)
            for (int x = -r - 3; x <= r + 3; x++)
            {
                float d = MathF.Sqrt(x * x + z * z);
                if (d <= r + 3 && d >= r - 2)
                {
                    c.Box(x, y - 5, z, x + 1, y + 5, z + 1, Russet);
                    c.Set(x, y + 2, z, Buckle);
                    if (d >= r && z > 0) c.Box(x, y + 4, z, x + 1, y + 7, z + 1, Fleece);
                }
            }
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.Tau * i / 8;
            Spar(c, new(0, y + 3, 0), new(MathF.Cos(a) * r, y, MathF.Sin(a) * r), 1, Larch);
        }
    }

    private static void Bow(CubeCanvas c, int side, int width, int front, int height)
    {
        for (int y = 0; y < height; y++)
        {
            float t = y / (float)height;
            int x = side * (int)(width - 15 * t + 14 * MathF.Sin(t * MathF.PI * 1.2f));
            int z = front + (int)(t * 19);
            int w = y < height - 12 ? 3 : 2;
            c.Box(x - w, y, z - 2, x + w + 1, y + 1, z + 3, Tar);
            c.Box(x - w + 1, y, z - 3, x + w, y + 1, z - 2, y % 24 < 4 ? Buckle : SplitAsh);
            if (y % 24 < 3) c.Box(x - w - 1, y, z - 3, x + w + 2, y + 1, z + 4, y % 24 == 0 ? Saffron : Mulberry);
        }
        int tip = side * (width - 23);
        Spar(c, new(tip, height, front + 18), new(0, height - 6, 0), 2, Cord);
        Spar(c, new(tip, height, front + 18), new(side * 54, 4, front - 25), 1, Cord);
    }

    private static uint[] CaravanThreshold(CubeCanvas c, uint braid, bool hall)
    {
        c.Box(-14, 2, -46, 11, 42, -34, 0);
        c.Box(-12, 0, -42, 9, 2, -34, Larch);
        uint[] door = BuildPorchAndDoorway(c, -2, -42);
        c.Box(-19, 0, -60, 16, 3, -37, Tar);
        for (int z = -60; z <= -38; z++) c.Box(-18, 2, z, 15, 3, z + 1, z % 4 == 0 ? Larch : SplitAsh);
        c.Box(-11, 3, -45, 8, 36, -36, 0);
        c.Box(-17, 36, -46, 14, 40, -35, Larch);
        c.Box(-18, 37, -47, 15, 39, -46, braid);
        for (int x = -17; x <= 13; x += 4) c.Set(x, 38, -47, Buckle);
        for (int s = -1; s <= 1; s += 2)
        {
            int a = -2 + s * 12;
            c.Box(a - 2, 3, -45, a + 3, 36, -34, Russet);
            c.Box(a - 1, 3, -46, a + 2, 36, -45, braid);
            for (int y = 5; y < 36; y += 8) c.Box(a - 2, y, -47, a + 3, y + 2, -45, Saffron);
        }
        // Painted leaves keep the common latch and swinging clearance.
        for (int i = 0; i < DoorHeight; i++)
            for (int j = 0; j < DoorWidth; j++)
            {
                int n = i * DoorWidth + j;
                int d = Math.Abs(j - 9) + Math.Abs(i - 16);
                uint panel = hall ? d is 5 or 6 ? Buckle : d < 5 ? Lake : Mulberry :
                    c.Plan.Form.Urban switch
                    {
                        "wheelwright" => i is 6 or 24 ? Tar : j % 4 == 0 ? Larch : SplitAsh,
                        "silkyard" => i is 5 or 26 || j is 4 or 14 ? Larch : IndigoCloth,
                        _ => i is 9 or 27 || j % 5 == 0 ? Tar : Larch
                    };
                if (j is 0 or 18 || i is 0 or 32) panel = Tar;
                else if (hall && (i is 3 or 29 || j is 3 or 15)) panel = Saffron;
                door[n + DoorWidth * DoorHeight] = panel;
                door[n + 2 * DoorWidth * DoorHeight] = panel;
            }
        return door;
    }
}
