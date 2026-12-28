using System.Numerics;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Buildings;

internal sealed partial record TownCatalogue
{
    private readonly record struct Area(float X, float Z, float W, float D)
    {
        internal bool Overlaps(Area b) => Math.Abs(X - b.X) * 2 < W + b.W - .001f && Math.Abs(Z - b.Z) * 2 < D + b.D - .001f;
        internal bool Inside(int side) => X - W / 2 >= 0 && Z - D / 2 >= 0 && X + W / 2 <= side && Z + D / 2 <= side;
        internal static Area Of(float x, float z, float w, float d, int facing) =>
            facing % 2 == 0 ? new(x, z, w, d) : new(x, z, d, w);
    }

    // Measure the narrowest promised path, including the approach outside a
    // door. Authoring is on a quarter-metre snap. Each flood cell represents
    // the centre of a 75 cm square, so a diagonal crack isn't an aisle.
    private void CheckPassage(string id, BlockDrawing b, BlockSet single, BuildingStyles styles, StyleInventory inv,
        Action<string, string> error)
    {
        string path = "town.blocks." + id + ".";
        List<(string Name, Area Box)> solids = [];
        foreach (var p in b.Plots)
            solids.Add((p.Name, Area.Of(p.X, p.Z, p.Width, p.Depth, p.Facing)));
        foreach (var item in b.Props)
        {
            var size = Sizes[item.Kind];
            var box = Area.Of(item.X, item.Z, size.Width, size.Depth, item.Facing);
            if (!box.Inside(Side)) error(path + item.Name, "The prop extends over the edge.");
            foreach (var other in solids)
                if (other.Box.Overlaps(box)) error(path + item.Name, $"Overlaps {other.Name}.");
            solids.Add((item.Name, box));
        }
        var water = new List<Area>();
        for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
                if (b.Surface(x, z, Side) == 'w') water.Add(new(x + .5f, z + .5f, 1, 1));
        foreach (var pair in solids)
            if (water.Any(pair.Box.Overlaps)) error(path + pair.Name, "The footprint extends into water.");

        // Check every straight run, including bends around a square. Clip
        // at the block edge where the next block supplies the continuation.
        var targets=new List<Vector2>();
        foreach(var street in single.Turned[0].Block.Streets)
        for(int i=1;i<street.Line.Count;i++)
        {
            var a=street.Line[i-1];var end=street.Line[i];
            var delta=Vector2.Abs(end-a);
            var centre=(a+end)/2;
            var lane=new Area(centre.X,centre.Y,delta.X+1.25f,delta.Y+1.25f);
            var roadway=new Area(centre.X,centre.Y,delta.X+street.Width,delta.Y+street.Width);
            foreach(var lot in b.Plots)
                if(roadway.Overlaps(Area.Of(lot.X,lot.Z,lot.Width,lot.Depth,lot.Facing)))
                    error(path+lot.Name,$"Plot reaches into the {street.Name} street.");
            foreach(var (name,box) in solids)
                if(lane.Overlaps(box)) error(path+name,$"Blocks the 1.25 m wagon route on {street.Name}.");
            if(water.Any(lane.Overlaps)) error(path+street.Name,"Water cuts the 1.25 m wagon route.");
            for(int k=0;k<=Math.Max(delta.X,delta.Y);k++)
            {
                var at=a+Vector2.Normalize(end-a)*k;
                if(at.X>0 && at.Y>0 && at.X<Side && at.Y<Side)targets.Add(at);
                // Both centre tiles must carry the lane, including at each
                // gate. A single metre is narrower than a wagon.
                bool road=true;
                for(int dx=-1;dx<=0;dx++)
                for(int dz=-1;dz<=0;dz++)
                {
                    int x=(int)at.X+dx,z=(int)at.Y+dz;
                    if(x>=0 && z>=0 && x<Side && z<Side && b.Surface(x,z,Side)!='r')road=false;
                }
                if(!road)
                {
                    error(path+street.Name,$"The wagon lane needs road at {at.X:g}, {at.Y:g}.");
                    break;
                }
            }
        }
        // A yard without a street may reach the street through open edges.
        if(targets.Count==0)
        {
            for(int i=0;i<4;i++)
                if(b.Sides[i]=="open")
                    for(int j=1;j<Side;j++)targets.Add(new Turning(i).Of(new Vector2(j,.5f),Side));
        }
        if(b.Plots.Length==0 && b.Spots.Length==0)return;
        int n=Side*4;
        bool[,] blocked=new bool[n,n], reached=new bool[n,n];
        void Block(Area box)
        {
            int left = Math.Max(0, (int)MathF.Floor((box.X - box.W / 2) * 4) - 1);
            int right = Math.Min(n, (int)MathF.Ceiling((box.X + box.W / 2) * 4) + 1);
            int top = Math.Max(0, (int)MathF.Floor((box.Z - box.D / 2) * 4) - 1);
            int bottom = Math.Min(n, (int)MathF.Ceiling((box.Z + box.D / 2) * 4) + 1);
            for (int i = left; i < right; i++)
                for (int j = top; j < bottom; j++) blocked[i, j] = true;
        }
        foreach (var (_, box) in solids) Block(box);
        foreach (var area in water) Block(area);
        Queue<(int X, int Z)> open = [];
        void Reach(int x, int z)
        {
            if (x < 1 || z < 1 || x >= n - 1 || z >= n - 1 || blocked[x, z] || reached[x, z]) return;
            reached[x, z] = true;
            open.Enqueue((x, z));
        }
        foreach (var a in targets) Reach((int)(a.X * 4), (int)(a.Y * 4));
        while (open.TryDequeue(out var p))
        {
            Reach(p.X + 1, p.Z); Reach(p.X - 1, p.Z); Reach(p.X, p.Z + 1); Reach(p.X, p.Z - 1);
        }
        bool Free(float x, float z) => x >= 0 && z >= 0 && x < Side && z < Side && reached[(int)(x * 4), (int)(z * 4)];
        foreach (var spot in b.Spots)
            if (!Free(spot.X, spot.Z)) error(path + spot.Name, $"No 0.75 m walk to the spot at {spot.X:g}, {spot.Z:g}.");
        foreach (var lot in b.Plots)
        {
            // Worlds mirrors the lot and leaves the actual house handed.
            // A door to the right of centre changes sides in the source plan.
            foreach(bool flip in b.Turns.Select(t=>t>=4).Distinct())
            foreach(string key in lot.Candidates(styles,inv))
            {
                var piece=inv.Buildings[key];
                var doorstep=new Turning(lot.Facing).Of(new Vector2((flip?-1:1)*piece.Door,-lot.Depth/2-.5f),0);
                if(!Free(lot.X+doorstep.X,lot.Z+doorstep.Y))
                {
                    error(path+lot.Name,$"No 0.75 m walk from {piece.Name} to the street{(flip?" when mirrored":"")}.");
                    break;
                }
            }
        }
    }
}
