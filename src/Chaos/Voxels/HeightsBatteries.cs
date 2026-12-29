using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class PorteTownArt
{
    // A low battery at each corner. The parapet follows the local floor,
    // while the outer cheeks step back to the curtain beside the street.
    internal void Batteries()
    {
        const string gunKey = "heights/gun";
        var gun = ShiftMotion.Battery.Gun;
        meshes.Add(gunKey, new(gunKey, () => Grid(gun), GenerateCoarseLod: false));
        float summit = site.RowOffset(site.Rows - 1);
        for (int row = 0; row < site.Rows; row++)
        {
            float y = site.RowOffset(row);
            Wall(new(0, y, row * site.Side), 1, site.Side);
            Wall(new(width, y, (row + 1) * site.Side), 3, site.Side);
        }
        Wall(new(0, 0, 0), 0, (int)width / 2 - 4);
        Wall(new(width / 2 + 4, 0, 0), 0, (int)width / 2 - 4);
        Wall(new(width, summit, depth), 2, (int)width);

        for (int end = 0; end < 2; end++)
        {
            int facing = end * 2;
            var turn = Rotation(facing);
            var start = end == 0 ? Vector3.Zero : new Vector3(width, summit, depth);
            foreach (float x in (float[])[6, width - 6])
            {
                Vector3 at = start + Vector3.Transform(Vector3.UnitX * x, turn);
                for (int strip = 0; strip < 20; strip++)
                {
                    float half = strip < 8 ? 5 : (21 - strip) * .4f;
                    var near = at + Vector3.Transform(new(0, 0, -strip * .25f), turn);
                    var far = near + Vector3.Transform(new(0, 0, -.25f), turn);
                    Vector3 lo = Vector3.Min(near, far) - new Vector3(half, 4, 0);
                    float high = 2.125f;
                    Box(Footing, lo, new(half * 2, 5.25f, .25f));
                    Box(RedEarth, lo + Vector3.UnitY * 5.25f, new(half * 2, .375f, .25f));
                    Box(Limestone, lo + Vector3.UnitY * 5.625f, new(half * 2, .5f, .25f));
                    solids.Add(new(lo, lo + new Vector3(half * 2, high + 4, .25f)));
                }
                var pivot = at + Vector3.Transform(new(0, 2.125f, -2.25f), turn);
                Place(gunKey, pivot - Vector3.Transform(gun.Foot * (Cube * gun.PitchCells), turn), facing);
                solids.Add(new(pivot - new Vector3(.8f, 0, 1), pivot + new Vector3(.8f, 1.7f, 1)));
            }
        }
        // The corbelled gate frames the red crest of the signal hall.
        for (int s = -1; s <= 1; s += 2)
        {
            var pier = new Vector3(width / 2 + s * 4.75f - 1.25f, 0, -1.5f);
            Box(Limestone, pier, new(2.5f, 5, 3.5f));
            Box(RedEarth, pier + new Vector3(-.125f, 3.5f, -.125f), new(2.75f, .5f, 3.75f));
            solids.Add(new(pier, pier + new Vector3(2.5f, 5, 3.5f)));
        }
        for (int i = 0; i < 7; i++)
        {
            float half = 6.5f - i * .5f;
            Box(i % 3 == 0 ? Oxblood : ShellLime,
                new(width / 2 - half, 5 + i * .4375f, -1.75f), new(half * 2, .4375f, 4));
        }
        solids.Add(new(new(width / 2 - 6, 5, -1.75f), new(width / 2 + 6, 8, 2.25f)));
    }

    private void Wall(Vector3 at, int facing, int length)
    {
        var turn = Rotation(facing);
        const string key = "heights/wall";
        meshes.TryAdd(key, new(key, () =>
        {
            ShiftMesh wall = new(64, 104, 24, 0, 0, 0, 1);
            wall.Fill(0, 0, 0, 64, 64, 24, Footing);
            wall.Fill(0, 64, 1, 64, 36, 22, Limestone);
            wall.Fill(0, 68, 0, 64, 5, 24, RedEarth);
            wall.Fill(0, 91, 0, 64, 5, 24, Oxblood);
            wall.Fill(0, 99, 0, 64, 5, 24, ShellLime);
            for (int x = 0; x < 64; x++)
            {
                int h = Math.Abs(x % 16 - 8) / 2 * 2;
                wall.Fill(x, 75 + h, 0, 1, 3, 24, RedEarth);
                wall.Fill(x, 84, 1, 1, 2, 22, Maize);
            }
            return Grid(wall);
        }, Priority: 10));
        for (int i = 0; i < length; i += 4)
        {
            var pos = at + Vector3.Transform(new(i, -4, -.75f), turn);
            instances.Add(new(key, pos, turn, new(Math.Min(4, length - i) / 4f, 1, 1)));
        }
        var low = at + Vector3.Transform(new(0, -4, -.75f), turn);
        var high = at + Vector3.Transform(new(length, 2.5f, .75f), turn);
        solids.Add(new(Vector3.Min(low, high), Vector3.Max(low, high)));
    }
}
