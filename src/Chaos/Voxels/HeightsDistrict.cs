using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Local infill in the leftover strips of the nine-block plan. Keep
    // the street, the four decks and the front doors free of stands.
    private void FurnishTerraces(CubeCanvas c, int[] levels, int middle)
    {
        void Bound(int x, int z, int y, int w, int depth, int height) =>
            FortBounds.Add((new(x - w, y - 3, z + middle - depth), new(x + w + 1, y + height, z + middle + depth + 1)));
        void Annex(int x, int z, int floor, int width, int depth, int storeys, uint colour)
        {
            int left = x - width, right = x + width, front = z - depth, back = z + depth;
            var face = new QuayFace(c, front, false, -1);
            for (int i = 0; i < storeys; i++)
            {
                int y = floor + 51 * i;
                uint paint = i % 2 == 0 ? colour : ShellLime;
                c.HollowBox(left, y, front, right + 1, y + 49, back + 1, 4, paint);
                c.HollowBox(left - 2, y, front - 2, right + 3, y + 6, back + 3, 4, Footing);
                c.Box(left - 3, y + 45, front - 3, right + 4, y + 49, back + 4, Limestone);
                c.Box(left - 4, y + 49, front - 4, right + 5, y + 51, back + 5, i % 2 == 0 ? ShellLime : colour);
                for (int u = left + 12; u < right - 5; u += 21)
                {
                    face.Box(u - 7, y + 7, 0, u + 8, y + 34, 2, Ironwood);
                    face.Box(u - 6, y + 8, 1, u + 7, y + 31, 3, i == 0 ? Basalt : LamplitGlass);
                    for (int j = -6; j <= 6; j += 4) face.Box(u + j, y + 9, 3, u + j + 1, y + 33, 4, TimberDark);
                    face.Box(u - 8, y + 32, 1, u + 9, y + 35, 5, ShellLime);
                }
                foreach (int sign in (int[])[-1, 1])
                {
                    var side = new QuayFace(c, x + width * sign, true, sign);
                    for (int j = front + 12; j < back - 5; j += 23)
                    {
                        side.Box(j - 6, y + 8, 0, j + 7, y + 32, 2, Basalt);
                        for (int v = 0; v < 4; v++) side.Box(j - 6, y + 10 + v * 5, 1, j + 7, y + 12 + v * 5, 4, Ironwood);
                    }
                    side.Box(front, y + 38, 1, back + 1, y + 41, 3, Maize);
                }
                face.Box(left, y + 39, 0, right + 1, y + 43, 2, Oxblood);
                for (int u = left + 2; u < right; u += 7) face.Box(u, y + 38, 2, u + 3, y + 44, 4, Maize);
                if (i > 0)
                {
                    face.Box(left - 1, y - 1, 0, right + 2, y + 2, 14, Limestone);
                    face.Box(left - 1, y + 13, 10, right + 2, y + 15, 13, Ironwood);
                    for (int x0 = left; x0 <= right; x0 += 6) face.Box(x0, y + 1, 10, x0 + 2, y + 14, 12, Timber);
                    Hanging(c, x - 8, y + 14, front - 13, i == 1 ? BlueGreen : RedEarth);
                }
            }
            int h = floor + storeys * 51;
            c.HollowBox(left, h, front, right + 1, h + 7, back + 1, 3, colour);
            c.HollowBox(left - 1, h + 6, front - 1, right + 2, h + 8, back + 2, 4, ShellLime);
            Bound(x, z, floor, width + 3, depth + 4, storeys * 51);
        }

        // Small dwellings built back against the retaining walls. Vary
        // height on opposite sides of the stair, leaving light wells.
        Annex(91, -157, levels[0], 28, 44, 1, RedEarth);
        Annex(-90, -154, levels[0], 26, 43, 1, BlueGreen);
        Annex(90, 17, levels[1], 28, 52, 2, Oxblood);
        Annex(94, 204, levels[2], 27, 54, 2, RedEarth);
        Annex(-96, 211, levels[2], 24, 48, 1, BlueGreen);
        // Stair towers and rooftop service rooms behind the high court.
        Annex(260, 238, levels[2], 28, 51, 3, Oxblood);
        Annex(-264, 234, levels[2], 32, 44, 2, BlueGreen);
        Annex(-148, 285, levels[2], 62, 23, 2, RedEarth);
        Annex(130, 286, levels[2], 67, 24, 1, BlueGreen);
        Annex(2, 270, levels[2], 39, 28, 2, RedEarth);
        // The lift on the west edge of the middle stair carries bales
        // up the slope. Its rails end on a loading ledge above the parapet.
        FreightIncline(c, levels[1]);
        Bound(-87, 20, levels[1], 22, 103, 79);

        foreach (int s in (int[])[-1, 1])
        {
            // Guards' shaded arcades face the guns. The roof sits well
            // below the firing line of the two rear batteries.
            int x = s * 306;
            Annex(x, -208, levels[0], 29, 40, 1, s < 0 ? Oxblood : BlueGreen);
            for (int i = 0; i < 3; i++)
            {
                int z = -266;
                for (int j = 0; j < 3 - i; j++)
                    Bale(c, s * 296 + j * 10 + i * 5, levels[0] + i * 8, z, 10, 8);
            }
            // Outward-facing cabinets on the battery and iron shot racks.
            foreach (int v in (int[])[-1, 1])
            {
                int y = levels[v < 0 ? 0 : 2];
                int rackX = s * 311, rackZ = v * 359;
                c.Box(rackX - 15, y, rackZ - 9, rackX + 16, y + 6, rackZ + 10, Ironwood);
                for (int j = -2; j <= 2; j++)
                    for (int k = -1; k <= 1; k++)
                    {
                        int dx = rackX + 6 * j, dz = rackZ + 6 * k;
                        c.Box(dx - 2, y + 6, dz - 2, dx + 3, y + 10, dz + 3, PitchBlack);
                        c.Box(dx - 1, y + 10, dz - 1, dx + 2, y + 11, dz + 2, Basalt);
                    }
                Bound(rackX, rackZ, y, 15, 9, 10);
                foreach (int lane in GunLanes)
                {
                    int d = 416 + (lane - 160) / 5 - 25;
                    Bound(s * lane, v * d, y, 16, 24, 26);
                    Bound(s * d, v * lane, y, 24, 16, 26);
                }
            }
            // Market tables and planted low retaining beds soften the
            // edge of the stone. Flowers use the same wind as the meadow.
            foreach ((int z, int y) in ((int, int)[])[(-230, levels[0]), (-59, levels[1]), (121, levels[2])])
            {
                int x0 = s * 92;
                if (s == -1 && z != -230) continue;
                c.Box(x0 - 22, y, z - 8, x0 + 23, y + 8, z + 9, RedEarth);
                c.Box(x0 - 24, y + 8, z - 9, x0 + 25, y + 11, z + 10, Limestone);
                c.Box(x0 - 21, y + 11, z - 7, x0 + 22, y + 12, z + 8, z < 0 ? CalendulaSoil : GeraniumSoil);
                Bound(x0, z, y, 24, 10, 12);
            }
            int lampX = s * 55;
            for (int j = 0; j < 3; j++)
            {
                int y = levels[j], z = -210 + j * 192;
                c.Box(lampX - 4, y, z - 4, lampX + 5, y + 8, z + 5, Footing);
                c.Box(lampX - 2, y + 8, z - 2, lampX + 3, y + 14, z + 3, Bronze);
                c.Box(lampX - 1, y + 14, z - 1, lampX + 2, y + 53, z + 2, PitchBlack);
                c.Box(lampX - 4, y + 52, z - 4, lampX + 5, y + 54, z + 5, Bronze);
                c.Box(lampX - 3, y + 54, z - 3, lampX + 4, y + 63, z + 4, LanternGlow);
                c.Box(lampX - 5, y + 62, z - 5, lampX + 6, y + 64, z + 6, PitchBlack);
                c.Box(lampX - 2, y + 64, z - 2, lampX + 3, y + 67, z + 3, Bronze);
                Bound(lampX, z, y, 4, 4, 66);
            }
        }
    }

    private static void Hanging(CubeCanvas c, int x, int y, int z, uint cloth)
    {
        for (int j = 0; j < 17; j++)
            for (int k = 0; k < 20; k++)
            {
                int d = Math.Abs(j - 8) + Math.Abs(k - 9);
                uint dye = d is 3 or 7 || k == 17 ? SunCloth : cloth;
                c.Box(x + j, y - k, z, x + j + 1, y - k + 1, z + 3, dye);
            }
    }

    private static void FreightIncline(CubeCanvas c, int y)
    {
        const int x = -87;
        // Both iron rails and the car follow one in three. The car floor
        // stays horizontal while the wheels rise with the rails.
        for (int d = 0; d < 180; d++)
        {
            int z = d - 80, h = y + 6 + d / 3;
            if (d % 10 == 0) c.Box(x - 17, h - 3, z, x + 18, h, z + 3, Ironwood);
            foreach (int side in (int[])[-12, 12])
            {
                int u = x + side;
                if (d % 20 == 0) c.Box(u - 2, y, z, u + 3, h, z + 4, Footing);
                c.Box(u - 2, h - 2, z, u + 3, h + 1, z + 1, Bronze);
                c.Box(u - 1, h, z, u + 2, h + 3, z + 1, PitchBlack);
            }
            c.Box(x, h + 1, z, x + 1, h + 2, z + 1, Ironwood);
        }
        c.Box(x - 19, y + 48, 97, x + 20, y + 66, 130, Footing);
        c.Box(x - 19, y + 66, 98, x + 20, y + 68, 130, Limestone);
        foreach (int s in (int[])[-1, 1]) c.Box(x + 15 * s - 2, y + 65, 110, x + 15 * s + 3, y + 83, 116, PitchBlack);
        c.Box(x - 19, y + 80, 110, x + 20, y + 85, 116, Ironwood);
        c.Box(x - 11, y + 66, 105, x + 12, y + 78, 116, Bronze);
    }

    // A painted bird in low relief, facing the arrival. A local emblem
    // built for this town, with a swept beak and stepped tail feathers.
    private static void GateBird(CubeCanvas c, int y, int sign)
    {
        for (int u = -9; u <= 9; u++)
            for (int v = -14; v <= 14; v++)
            {
                int x = u * sign;
                uint slot = 0;
                if (v >= 5 && v <= 12 && Math.Abs(x - 2) + Math.Abs(v - 9) < 8) slot = Maize;
                if (x <= -2 && v is >= 4 and <= 8 && -x + 8 - v <= 10) slot = ShellLime;
                if (v is >= -8 and <= 4 && Math.Abs(x - 2) <= 6) slot = Lagoon;
                if (v < 0 && v >= -13 && x is >= -1 and <= 6 && (x + 1) % 3 != 0) slot = Maize;
                if (v is >= -4 and <= 3 && x >= 0 && x < 8 + v) slot = BlueGreen;
                if (v is 8 or 9 && x is 0 or 1) slot = PitchBlack;
                if (slot != 0) c.Box(u, y + v, -3, u + 1, y + v + 1, 1, slot);
            }
    }
}
