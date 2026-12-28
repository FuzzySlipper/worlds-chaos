using System.Numerics;
using RustyWorlds.Towns.Blocks;
using static Chaos.Voxels.ChaosCottageSlot;
using static Chaos.Voxels.HeightsPlan;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    internal List<(Vector3 Min, Vector3 Max)> FortBounds { get; } = [];
    internal Vector3 FortStart { get; private set; }

    // Local cells about the centre of the fort. The summit door is one
    // block south. Keep the four projecting corners open to the wall walk.
    private void BuildFort(CubeCanvas canvas, BlockTown town)
    {
        int middle = -Cells(Side);
        var c = canvas.Shift(0, middle);
        void Solid(int x, int y, int z, int end, int top, int back) =>
            FortBounds.Add((new(x, y, z + middle), new(end, top, back + middle)));
        int half = Cells(Side / 2);
        int[] levels = Enumerable.Range(0, 3).Select(row => Cells(town.MiddleOf(new(1, row)).Y)).ToArray();
        var curtain = town.Plan.Walls.First(w => w.Name == "curtain");
        int edge = Cells(curtain.Line.Max(p => p.X));
        int parapet = Cells(curtain.Height);
        int gate = Cells(town.Steps[0].Width / 2);
        int Level(int z) => levels[z < -half ? 0 : z < half ? 1 : 2];

        // The flanks turn back towards a short curtain between bastions.
        // A sloping toe, coping and courses of different depth draw the
        // outline even in raking sun. Leave the buried mass hollow.
        int extent = Cells(31);
        for (int z = -extent; z <= extent; z++)
            for (int x = -extent; x <= extent; x++)
            {
                int a = Math.Abs(x), b = Math.Abs(z);
                int near = Math.Min(a, b), far = Math.Max(a, b);
                int cheek = Cells(26) + (near - Cells(10)) / 5;
                int d = Math.Max(edge - far, Math.Min(near - Cells(10), cheek - far));
                if (d < -14) continue;
                int y = Level(z);
                if (d >= 0)
                {
                    uint floor = d < 19 ? Limestone : TerraceStone;
                    if (d >= 28 && (a % 96 is 0 or 1 || b % 96 is 0 or 1)) floor = Limestone;
                    if (d is 21 or 22 || a is 52 or 53) floor = Footing;
                    if (d > 32 && a < 50 && (z + extent) % 12 < 2) floor = Limestone;
                    if (d == 18 || d == 19) floor = RedEarth;
                    c.Box(x, y - 3, z, x + 1, y, z + 1, floor);
                    if (d < 13 && !(z < 0 && a < gate))
                    {
                        bool opening = far > edge && near > Cells(13)
                            && (Math.Abs(near - GunLanes[0]) < 13 || Math.Abs(near - GunLanes[1]) < 13);
                        int h = opening ? 7 : parapet;
                        c.Box(x, y, z, x + 1, y + h - 4, z + 1, Limestone);
                        c.Box(x, y + h - 4, z, x + 1, y + h - 2, z + 1, Oxblood);
                        c.Box(x, y + h - 2, z, x + 1, y + h, z + 1, ShellLime);
                    }
                }
                if (d > 3) continue;
                for (int course = 0; course < 5; course++)
                {
                    int outwards = course * 3;
                    if (d < -outwards || d > 3 - outwards) continue;
                    int upper = y - course * 18;
                    int low = course == 4 ? Math.Min(-272, upper - 20) : upper - 20;
                    c.Box(x, low, z, x + 1, upper, z + 1, course < 2 ? Limestone : Footing);
                    if (course == 0) c.Box(x, upper - 10, z, x + 1, upper - 6, z + 1, RedEarth);
                    if (course == 1) c.Box(x, upper - 6, z, x + 1, upper - 3, z + 1, Footing);
                }
            }

        for (int i = 0; i < 3; i++)
        {
            int y = levels[i], z0 = i == 0 ? -edge : (2 * i - 3) * half, z1 = i == 2 ? edge : (2 * i - 1) * half;
            Solid(-edge, y - 55, z0, edge, y, z1);
        }
        // The outside faces are stepped in collision as well. Short strips
        // follow each taper and enclose the guns on their stone platforms.
        foreach (int s in (int[])[-1, 1])
        {
            // The curtain changes level twice, including the short runs
            // between the retaining walls and the shoulders of the guns.
            int wallX = s > 0 ? edge - 12 : -edge;
            for (int row = 0; row < levels.Length; row++)
            {
                int y = levels[row];
                Solid(wallX, y - 50, row == 0 ? -160 : (2 * row - 3) * half,
                    wallX + 12, y + parapet, row == 2 ? 160 : (2 * row - 1) * half);
            }
            int floor = s < 0 ? levels[0] : levels[2];
            int gap = s < 0 ? gate : 0;
            Solid(-160, floor - 22, s * edge - 12, -gap, floor + parapet, s * edge + 12);
            Solid(gap, floor - 22, s * edge - 12, 160, floor + parapet, s * edge + 12);
            foreach (int side in (int[])[-1, 1])
            {
                // One collision strip per metre around a projecting corner.
                for (int a = 160; a < 480; a += 16)
                {
                    int b = 416 + (a - 160) / 5;
                    int x = side > 0 ? a : -a - 16;
                    int near = a < edge ? edge - 16 : 160 + Math.Max(0, a - 416) * 5;
                    int low = s > 0 ? near : -b, high = s > 0 ? b : -near;
                    if (high > low) Solid(x, floor - 32, low, x + 16, floor, high);
                    int wallZ = s > 0 ? b - 13 : -b - 5;
                    Solid(x, floor - 24, wallZ, x + 16, floor + parapet, wallZ + 18);
                    int z = s > 0 ? a : -a - 16;
                    int cornerX = side > 0 ? b - 13 : -b - 5;
                    Solid(cornerX, floor - 24, z, cornerX + 18, floor + parapet, z + 16);
                }
                Solid(side * 160 - 5, floor - 24, s < 0 ? -418 : edge, side * 160 + 5, floor + parapet, s < 0 ? -edge : 418);
                Solid(side < 0 ? -418 : edge, floor - 24, s * 160 - 5, side < 0 ? -edge : 418, floor + parapet, s * 160 + 5);
            }
        }

        // Each cross-street rises at the line of ledges supplied by Worlds.
        // Lay both sides of the seam and cut the fairway for the stairs.
        foreach (var step in town.Steps)
        {
            int bottom = Cells(step.Foot.Y), top = bottom + Cells(step.Rise);
            int start = Cells(step.Foot.Z) - middle, finish = start + Cells(step.Run);
            int radius = Cells(step.Width / 2);
            c.Box(-edge, bottom - 4, finish, edge + 1, top, finish + 4, Limestone);
            foreach (var wall in town.Plan.Walls)
            {
                if (wall == curtain || wall.Line.Count != 2 || wall.Line.Any(p => Cells(p.Z) - middle != finish)) continue;
                int left = Cells(wall.Line.Min(p => p.X)), right = Cells(wall.Line.Max(p => p.X));
                if (right <= left) continue;
                c.Box(left, bottom, finish - 1, right, top, finish + 3, Limestone);
                c.Box(left, top - 10, finish - 2, right, top - 6, finish + 1, RedEarth);
                c.Box(left, top - 5, finish - 3, right, top, finish + 2, ShellLime);
                c.Box(left, top, finish, right, top + 9, finish + 5, Limestone);
                c.Box(left, top + 8, finish - 1, right, top + 11, finish + 6, RedEarth);
                Solid(left, bottom, finish - 2, right, top + 11, finish + 6);
                for (int x = left + 8; x + 6 < right; x += 26)
                    c.Box(x, bottom, finish - 4, x + 6, top - 11, finish, Footing);
            }
            Climb(start, finish, bottom, top, radius);
        }
        foreach (var n in comparison!.Neighbours)
            Solid(n.X - 59, n.Y - 3, n.Z - middle - 61, n.X + 57 + n.Home.East, n.Y + 122, n.Z - middle + n.Home.BackWall + 3);

        FurnishTerraces(c, levels, middle);
        Gateway(c, edge, levels[0], gate);
        foreach (int sign in (int[])[-1, 1])
        {
            int u = sign * (gate + 18);
            Solid(u - 18, levels[0] - 12, -edge - 25, u + 18, levels[0] + 60, -edge + 24);
            GateBird(c.Shift(u, -edge - 26), levels[0] + 31, sign);
        }
        int apron = -edge - 23;
        int rises = 1;
        while (rises < 72 && levels[0] - 3 * rises > canvas.Ground(0, middle + apron - 6 * rises) + 2) rises++;
        int foot = apron - rises * 6, baseY = levels[0] - 3 * rises;
        Climb(foot, apron, baseY, levels[0], gate);
        c.Box(-gate, levels[0] - 38, apron, gate + 1, levels[0], -edge + 1, Limestone);
        Solid(-gate, levels[0] - 38, apron, gate, levels[0], -edge);
        c.Box(-gate, baseY - 24, foot - 32, gate + 1, baseY, foot, Limestone);
        Solid(-gate, baseY - 24, foot - 32, gate, baseY, foot);
        FortStart = WorldFromLocalCube(-2, baseY, middle + foot - 14);

        void Climb(int start, int finish, int bottom, int top, int radius)
        {
            int steps = (top - bottom) / 3;
            for (int k = 0; k < steps; k++)
            {
                int a = start + (finish - start) * k / steps, b = start + (finish - start) * (k + 1) / steps;
                int y = bottom + (k + 1) * 3;
                c.Box(-radius, y - 7, a, radius + 1, y, b, k % 4 == 3 ? ShellLime : Limestone);
                Solid(-radius, y - 9, a, radius + 1, y, b);
                foreach (int sign in (int[])[-1, 1])
                {
                    int x = sign * radius + (sign == -1 ? -9 : 0);
                    c.Box(x, bottom - 10, a, x + 10, y + 10, b, Limestone);
                    c.Box(x, y + 6, a, x + 10, y + 8, b, RedEarth);
                    c.Box(x, y + 9, a, x + 10, y + 11, b, ShellLime);
                    Solid(x, bottom - 10, a, x + 10, y + 10, b);
                }
            }
        }
    }

    internal static readonly int[] GunLanes = [Cells(16), Cells(23)];

    private static void Gateway(CubeCanvas c, int edge, int floor, int gate)
    {
        var entry = c.Shift(0, -edge);
        foreach (int sign in (int[])[-1, 1])
        {
            int a = sign < 0 ? -gate - 36 : gate;
            entry.Box(a, floor - 54, -24, a + 36, floor + 60, 24, Limestone);
            entry.Box(a - 3, floor - 12, -27, a + 39, floor + 6, 26, Footing);
            entry.Box(a + 3, floor + 6, -25, a + 33, floor + 53, -23, RedEarth);
            entry.Box(a + 9, floor + 14, -26, a + 27, floor + 49, -24, Oxblood);
            for (int i = 0; i < 5; i++)
            {
                int reach = gate - 6 * i;
                int x = sign < 0 ? -reach : reach - 6;
                entry.Box(x, floor + 43 + i * 4, -21, x + 6, floor + 64, 20, ShellLime);
                entry.Box(x, floor + 43 + i * 4, -24, x + 6, floor + 47 + i * 4, -20, BlueGreen);
            }
            int post = sign * (gate + 17);
            entry.Box(post - 1, floor + 75, 2, post + 2, floor + 129, 5, Ironwood);
            entry.Box(post - 2, floor + 126, 1, post + 3, floor + 130, 6, Bronze);
            for (int x = 1; x <= 39; x++)
            {
                int y = floor + 125 - x / 9;
                int z = 3 + (int)MathF.Round(2 * MathF.Sin(x * .22f));
                entry.Box(post + sign * x, y - 18, z, post + sign * x + 1, y, z + 2, RedEarth);
                entry.Box(post + sign * x, y - 17, z, post + sign * x + 1, y - 14, z + 2, BlueGreen);
                int d = Math.Abs(x - 15);
                if (d <= 7) entry.Box(post + sign * x, y - 15 + d, z, post + sign * x + 1, y - 1 - d, z + 1, Maize);
            }
        }
        entry.Box(-gate - 40, floor + 60, -25, gate + 41, floor + 65, 26, RedEarth);
        entry.Box(-gate - 43, floor + 65, -27, gate + 44, floor + 69, 27, ShellLime);
        entry.Box(-gate - 37, floor + 69, -23, gate + 38, floor + 77, 23, BlueGreen);
        entry.Box(-gate - 39, floor + 77, -25, gate + 40, floor + 80, 25, Limestone);
        for (int x = -66; x <= 66; x += 12)
            entry.Box(x - 2, floor + 69, -25, x + 3, floor + 77, -23, Maize);
    }
}
