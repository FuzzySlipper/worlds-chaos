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
                var m = TownPieces.Revetment(w, h, ivy);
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
            var m = TownPieces.StepLamp(h);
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
