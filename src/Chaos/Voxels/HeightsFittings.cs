using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;
using static Chaos.Voxels.HeightsPlan;

namespace Chaos.Voxels;

internal sealed partial class ShiftMotion
{
    // These are scenic iron guns. The whole carriage, wheels and barrel
    // form a single reusable half-cell mesh, turned to each embrasure.
    internal static class Battery
    {
        internal static readonly ShiftMesh Gun = MakeGun();
        internal static readonly ShiftMesh Roller = ShiftMesh.Wheel(Basalt, PitchBlack, Bronze);

        private static ShiftMesh MakeGun()
        {
            var m = new ShiftMesh(69, 68, 148, 34, 0, 100, .5f);
            for (int z = -92; z <= 29; z++)
            {
                int axis = 39 - z / 18;
                bool lip = z < -82;
                int radius = z > 16 ? Math.Max(4, 14 - (z - 16)) : lip ? 12 : z < -34 ? 9 : z < 0 ? 11 : 14;
                bool ring = z is >= -78 and <= -75 or >= -42 and <= -38 or >= 9 and <= 12;
                if (ring) radius += 2;
                for (int x = -radius; x <= radius; x++)
                    for (int y = -radius; y <= radius; y++)
                    {
                        int d = x * x + y * y;
                        if (d > radius * radius || z < -61 && d < 43) continue;
                        m.Dot(x, y + axis, z, ring ? Basalt : lip && z == -92 ? Footing : PitchBlack);
                    }
            }
            m.Fill(-24, 35, -16, 49, 7, 8, Basalt);
            m.Fill(-20, 12, -30, 41, 7, 72, Ironwood);
            m.Fill(-18, 19, 9, 37, 5, 26, RedEarth);
            foreach (int s in (int[])[-1, 1])
            {
                int x = s * 16;
                for (int i = 0; i < 4; i++)
                    m.Fill(x - 3, 16 + i * 5, -29, 7, 6, 68 - i * 12, Oxblood);
                m.Fill(x - 4, 32, -25, 9, 4, 31, RedEarth);
                m.Fill(x - 4, 37, -18, 9, 6, 11, PitchBlack);
                foreach (int z in (int[])[-16, 29])
                {
                    m.Fill(-25, 8, z - 3, 51, 5, 6, PitchBlack);
                    for (int y = -10; y <= 10; y++)
                        for (int j = -10; j <= 10; j++)
                        {
                            int d = y * y + j * j;
                            if (d <= 100) m.Fill(s * 24 - 3, 10 + y, z + j, 7, 1, 1, d >= 70 ? PitchBlack : d < 10 ? Bronze : Ironwood);
                        }
                    m.Fill(s * 28 - 2, 8, z - 2, 5, 5, 5, Bronze);
                }
            }
            return m;
        }
    }

    private void WallGuns()
    {
        foreach (int z in (ReadOnlySpan<int>)[-1, 1])
            foreach (int x in (ReadOnlySpan<int>)[-1, 1])
                foreach (int lane in ChaosCottage.GunLanes)
                {
                    int inset = Cells(26) + (lane - Cells(10)) / 5 - 25;
                    int y = z < 0 ? -96 : 0;
                    Place(Battery.Gun, new(x * lane, y, z * inset - Cells(Side)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, z < 0 ? 0 : MathF.PI), Vector3.One);
                    Place(Battery.Gun, new(x * inset, y, z * lane - Cells(Side)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -x * MathF.PI / 2), Vector3.One);
                }
    }

    private void FreightCar(float cycle)
    {
        float run = 136 * Traverse(cycle, .09f);
        float z = -58 + run;
        Vector3 floor = new(-86.5f, -48 + 9 + (z + 80) / 3 + 12, z - Cells(Side));
        float roll = run * MathF.Sqrt(10f / 9) / 5;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);
        for (int end = -1; end <= 1; end += 2)
        {
            var axle = floor + new Vector3(0, -7 + 3 * end, 9 * end);
            Block(PitchBlack, axle, new(30, 2, 2));
            for (int side = -1; side <= 1; side += 2)
            {
                Place(Battery.Roller, axle + new Vector3(12 * side, 0, 0), turn, new Vector3(5 / 13f, 5 / 13f, .8f));
                Block(PitchBlack, axle + new Vector3(8 * side, (7 - 3 * end) * .5f, 0), new(3, 8 - 3 * end, 4));
                Block(Ironwood, floor + new Vector3(15 * side, 7, 13 * end), new(2, 16, 2));
            }
            Block(RedEarth, floor + new Vector3(0, 11, 13 * end), new(32, 4, 2));
            Block(Bronze, floor + new Vector3(0, 5, 13 * end), new(32, 1, 2));
            Block(BlueGreen, floor + new Vector3(15 * end, 10, 0), new(2, 4, 28));
            Block(Planks, floor + new Vector3(6 * end, 7, 0), new(11, 12, 21));
            Block(Ironwood, floor + new Vector3(6 * end, 7, 0), new(2, 13, 22));
        }
        Block(Ironwood, floor, new(34, 3, 30));
        Block(SunCloth, floor + new Vector3(-5, 16, 0), new(13, 6, 19));
        Block(RedEarth, floor + new Vector3(-5, 16, 0), new(3, 7, 20));
    }

    private void SignalArms(CottagePlan plan, float time)
    {
        // Each position is held before the next dispatch. The pivots are
        // on the fixed mast just above the pierced masonry.
        ReadOnlySpan<int> positions = [1, -1, 0, 1, 0, -1];
        int i = (int)(time / 3);
        float turn = Ease((time % 3 - 1.8f) / 1.2f);
        for (int s = 0; s < 2; s++)
        {
            int sign = s * 2 - 1;
            float angle = positions[i + s] + (positions[(i + 1) % 4 + s] - positions[i + s]) * turn;
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .78f * angle * sign);
            Vector3 pin = new(plan.DeskX + .5f, 168, -11);
            void Panel(float start, float end, float h, uint slot)
            {
                var arm = Vector3.Transform(new Vector3(sign * (start + end) / 2, 0, 0), rot);
                Place(BlockMesh(slot), pin + arm, rot, new(end - start, h, 3));
            }
            Panel(0, 23, 4, PitchBlack);
            Panel(22, 27, 9, SunCloth);
            Panel(27, 40, 9, RedEarth);
            Panel(40, 43, 9, SunCloth);
        }
        Block(Bronze, new(plan.DeskX + .5f, 168, -13), new(6, 6, 4));
    }
}
