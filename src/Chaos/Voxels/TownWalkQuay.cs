using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class TownWalk
{
    // The long quay and the smaller revetments either side of the stairs
    // share a stone facing. Work down from the lip in four-metre lengths.
    private void QuayWall(Vector3 lip, int facing, int length, float height)
    {
        int h = (int)MathF.Round(height * 16);
        var along = Vector3.Transform(Vector3.UnitX, Rotation(facing));
        for (int offset = 0; offset < length; offset += 4)
        {
            int w = Math.Min(4, length - offset) * 16;
            bool ivy = ((int)lip.X + (int)lip.Z + offset / 4 + facing) % 3 == 1;
            string key = $"revetment/{w}/{h}/{ivy}";
            if (!looks.ContainsKey(key))
            {
                var m = new ShiftMesh(w, h, 7, 0, 0, 6, 1);
                m.Fill(0, 0, -2, w, h, 3, WharfStone);
                for (int row = 0; row < h - 3; row += 5)
                for (int x = row % 2 == 0 ? 0 : -7; x < w; x += 15)
                {
                    int a = Math.Max(0, x);
                    uint stone = (x + row * 3) % 7 == 0 ? StoneMoss : row < h - 29 ? StoneDark : Stone;
                    m.Fill(a, row, -3, Math.Min(w, x + 14) - a, 4, 1, stone);
                }
                m.Fill(0, h - 6, -3, w, 3, 2, Cinder);
                m.Fill(0, h - 3, -4, w, 3, 4, Salt);
                m.Fill(0, h - 1, -4, w, 1, 4, SlateFlag);
                if (h > 30)
                {
                    m.Fill(0, h - 23, -4, w, 5, 2, Jetty);
                    m.Fill(2, 0, -6, 5, h - 2, 4, Pile);
                    m.Fill(2, h - 9, -6, 5, 2, 4, Bilge);
                }
                else
                {
                    m.Fill(1, 0, -4, 6, h - 2, 3, WharfStone);
                    m.Fill(0, h - 5, -5, 8, 4, 4, Salt);
                    m.Fill(2, 8, -5, 4, 4, 2, Pile);
                    m.Fill(3, 9, -6, 2, 2, 1, Locket);
                }
                if (ivy)
                {
                    for (int x = 12; x < w - 4; x += 3)
                    {
                        int fall = (x * 7 % 11) + (x < 31 ? 7 : 1);
                        for (int y = 1; y < fall; y += 2)
                        {
                            int stem = x + y % 3 - 1;
                            m.Fill(stem, h - y - 1, -5, 3, 2, 3, IvyDark);
                            if ((x + y) % 5 < 3) m.Fill(stem, h - y, -6, 2, 1, 1, IvyLeaf);
                        }
                    }
                }
                Mesh(key, w, h, 7, ChaosCottage.VoxelSize, m.Cells, paint.Bindings);
            }
            Place(key, lip + along * offset - Vector3.UnitY * height +
                Vector3.Transform(new Vector3(0, 0, -6 / 16f), Rotation(facing)), facing);
        }
    }

    // The lamp sits on the end of the wall, outside the full stair width.
    private void StepLights(Vector3 foot, float width, float rise, Vector3 forward)
    {
        int h = (int)MathF.Round(rise * 16);
        string key = $"stair lamp/{h}";
        if (!looks.ContainsKey(key))
        {
            var m = new ShiftMesh(10, h + 35, 10, 5, 0, 5, 1);
            m.Fill(-4, 0, -4, 8, h + 4, 8, WharfStone);
            m.Fill(-5, 0, -5, 10, 5, 10, Salt);
            m.Fill(-5, h - 1, -5, 10, 4, 10, Salt);
            m.Fill(-3, h + 3, -3, 6, 5, 6, BottleTin);
            m.Fill(-1, h + 8, -1, 2, 12, 2, Bilge);
            m.Fill(-2, h + 14, -2, 4, 2, 4, Locket);
            m.Fill(-4, h + 19, -4, 8, 2, 8, Pile);
            m.Fill(-3, h + 21, -3, 6, 8, 6, LanternPane);
            for (int x = -3; x <= 2; x += 5)
            for (int z = -3; z <= 2; z += 5)
                m.Fill(x, h + 21, z, 1, 8, 1, Bilge);
            for (int i = 0; i < 4; i++)
                m.Fill(i - 5, h + 29 + i, i - 5, 10 - i * 2, 1, 10 - i * 2, BottleTin);
            m.Fill(-1, h + 33, -1, 2, 2, 2, Locket);
            Mesh(key, 10, h + 35, 10, ChaosCottage.VoxelSize, m.Cells, paint.Bindings);
        }
        var side = new Vector3(forward.Z, 0, -forward.X);
        var half = new Vector3(5, 0, 5) / 16;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var at = foot + side * (sign * (width / 2 + .4375f));
            Place(key, at - half);
            Solid(at - half, at + half + Vector3.UnitY * (rise + 2));
        }
    }
}
