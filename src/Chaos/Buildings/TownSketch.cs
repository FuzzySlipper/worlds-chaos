using System.Numerics;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Buildings;

// Studio, the command line and the walk consume the same choice of block,
// turning and house. The preview's origin is the north-west corner.
internal sealed record TownSketch(string Set, int Seed, int Rows, bool Tiers, int Side, BlockTown Town, TownCatalogue Catalogue)
{
    internal static int Facing(float yaw) => ((int)MathF.Round(yaw / (MathF.PI / 2)) + 4) % 4;

    internal static TownSketch? Make(BuildingStyles styles, StyleInventory inv, string set, int seed, int rows, bool tiers,
        out string problem, string? pin = null, int turn = 0)
    {
        problem = "";
        var cat = styles.Town;
        if (cat == null || !styles.Sets.ContainsKey(set) || rows is not (2 or 3))
        {
            problem = "Choose a known set and a preview of two or three rows.";
            return null;
        }
        var ids = cat.Blocks.Where(b => b.Value.Sets.Contains(set)).Select(b => b.Key).ToArray();
        if (ids.Length == 0) { problem = "This set has no town blocks. Assign a drawing to it first."; return null; }
        try
        {
            var library = cat.Library(ids);
            Dictionary<Cell, TurnedBlock> fixedBlocks = [];
            if (!string.IsNullOrEmpty(pin))
            {
                if (turn < 0 || turn >= 8 || library.Find(pin, Turning.All[turn]) is not { } placed)
                {
                    problem = "The pinned block must belong to this set and allow the chosen orientation.";
                    return null;
                }
                fixedBlocks.Add(new(1, 1), placed);
            }
            var pools=new Dictionary<(string,string),HousePlan[]>();
            foreach(string id in ids)
            foreach(var p in cat.Blocks[id].Plots)
                pools.Add((id,p.Name),p.Candidates(styles,inv).Select(key=>
                {
                    var b=inv.Buildings[key];
                    return new HousePlan(key,b.Kind,new(b.Width,b.Depth),b.Height)
                    {
                        Doors=[new("front",new(b.Door,0,p.Depth/2+.5f))]
                    };
                }).ToArray());
            List<CellGround> cells=[];
            for(int z=0;z<rows;z++)
            for(int x=0;x<3;x++)cells.Add(new(new(x,z), tiers?z*1.5f:0));

            List<TownRule> rules = [new WaysOut(1, 6)];
            foreach (string id in ids)
            {
                var b = cat.Blocks[id];
                if (b.Minimum > 0 || b.Maximum != null)
                    rules.Add(new HowMany("@" + id, b.Minimum, b.Maximum ?? int.MaxValue));
            }
            var wish = new TownWish("Chaos block study", library, cells)
            {
                Draws = new TownDraws($"chaos-{set}-{seed}"),
                Arrivals = [BlockSide.North],
                Rules = rules,
                Fixed = fixedBlocks,
                Middle = new(1.5f * cat.Side, 0, rows * cat.Side / 2f),
                Houses = at => pools[(at.Block.Block.Name, at.Plot.Name)],
                Apart = cat.Side * 1.1f,
                Tries = 15000
            };
            if (TownMaker.TryMake(wish, out var town, out var why))
                return new(set, seed, rows, tiers, cat.Side, town, cat);
            problem = why.Says;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            problem = e.Message;
        }
        return null;
    }

    internal object Describe()
    {
        static object Point(Vector3 v) => new { v.X, v.Y, z = v.Z };
        return new
        {
            Set, Seed, Rows, Columns=3, Tiers, Side,
            cells=Town.Shape.Cells.Select(g=>
            {
                var block = Town[g.Cell];
                var source = Catalogue.Blocks[block.Block.Name];
                return new
                {
                    x=g.Cell.Column,z=g.Cell.Row,y=g.Height,id=block.Block.Name,
                    turn=block.Turning.Quarters+(block.Turning.Mirrored?4:0),
                    objects=source.Props.Select(item=>
                    {
                        var placed = Town.Stands(g.Cell, new(item.X, 0, item.Z), item.Facing * MathF.PI / 2);
                        return new { item.Name, item.Kind, at = Point(placed.At), facing = Facing(placed.Yaw) };
                    }),
                    spots = block.Spots.Select(s => new { s.Name, at = Point(s.At), facing = Facing(s.Yaw) })
                };
            }),
            houses=Town.Houses.Select(h=>new {id=h.House.Name,plot=h.Plot.Plot.Name,at=Point(h.Foot),
                x=h.Plot.Cell.Column,z=h.Plot.Cell.Row,facing=Facing(h.Yaw)}),
            steps=Town.Steps.Select(s=>new {foot=Point(s.Foot),facing=Facing(s.Yaw),s.Width,s.Rise,s.Run}),
            walls=Town.Plan.Walls.Select(w=>new { w.Name, line=w.Line.Select(Point),w.Height }),
            entrances=Town.Plan.WaysIn.Count
        };
    }
}
