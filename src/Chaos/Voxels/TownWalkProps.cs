using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class TownWalk
{
    // The editor and the walk share each item's occupied rectangle.
    private void YardProp(string kind, Vector3 at, int facing, bool market)
    {
        var size = TownCatalogue.Sizes[kind];
        if (kind == "tree" && country.StreetOak((int)(at.X * 3 + at.Z)) is { } oak)
        {
            float scale = .62f + ((int)at.X % 4) * .045f;
            models.Add((oak, at, Rotation((int)at.Z % 4), new(scale)));
            Solid(at - new Vector3(.32f, 0, .32f), at + new Vector3(.32f, 3, .32f));
            return;
        }
        int w = (int)(size.Width * 16), d = (int)(size.Depth * 16);
        bool pavilion = market && kind == "well";
        bool bolts = market && kind == "stall" && facing < 2;
        string key = pavilion ? "prop/pavilion" : bolts ? "prop/bolts" : "prop/" + kind;
        if (!looks.ContainsKey(key))
        {
            var m = TownPieces.Prop(kind, pavilion, bolts);
            Mesh(key, w, 88, d, ChaosCottage.VoxelSize, m.Cells, paint.Bindings);
        }
        var half = new Vector3(size.Width, 0, size.Depth) * .5f;
        Place(key, at - Vector3.Transform(half, Rotation(facing)), facing);
        if (facing % 2 == 1) half = new(half.Z, 0, half.X);
        Solid(at - half, at + half + Vector3.UnitY * (pavilion ? 5.125f : kind is "bench" or "fence" ? 1 : 3));
    }
}
