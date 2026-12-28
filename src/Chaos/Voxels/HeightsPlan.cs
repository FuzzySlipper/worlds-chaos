using System.Numerics;
using Chaos.Buildings;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Voxels;

// The summit doorway is the local origin. The main stair climbs south
// from the gate. Worlds owns the plots, drops and street connections.
internal static class HeightsPlan
{
    internal const int Side = 12, Strip = 6;
    internal const float Lift = 10;
    internal static readonly string[] Designs = ["cacao", "raincourt", "dyeworks", "signal"];

    internal static CottageComparison? Make(CottageRules rules, int seed, out string note)
    {
        foreach (string name in Designs)
            if (!rules.Homes.TryGetValue(name, out var h) || h.Urban != name)
            {
                note = $"Restore the {name} study in Cottage rules to visit the fort.";
                return null;
            }

        const string street = "stair", closed = "closed";
        Plot plot = new("house", new(6, 6), 0, new(10.5f, 10));
        Block flank = new("flank", closed, closed, closed, closed) { Plots = [plot] };
        Block flight = new("flight", street, closed, street, closed)
        {
            Streets = [new("stair", [new(6, 0), new(6, 12)], 5)]
        };
        Block summit = new("signal", street, closed, closed, closed)
        {
            Streets = [new("landing", [new(6, 0), new(6, 1.6f)], 5)],
            Plots = [plot]
        };
        BlockSet set = new(Side, [street], [flank, flight, summit]);
        List<CellGround> cells = [];
        Dictionary<Cell, TurnedBlock> fixedBlocks = [];
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
            {
                Cell cell = new(x, y);
                cells.Add(new(cell, (y - 2) * 3));
                fixedBlocks.Add(cell, set[x != 1 ? "flank" : y == 2 ? "signal" : "flight"]);
            }

        HousePlan House(string id) => new(id, "heights", new(10, 9.5f), id == "signal" ? 12 : 8);
        var wish = new TownWish("Painted Heights", set, cells)
        {
            Middle = new(0, 0, -Side),
            Arrivals = [BlockSide.North],
            Wall = new("curtain", Strip, 1, 1.25f, 5),
            Slope = 2,
            Climbs = 3,
            Fixed = fixedBlocks,
            Draws = new TownDraws($"heights-{seed}"),
            // Keep the view open across the two lower roofs. The draws
            // alternate trading houses and cisterns at the market levels.
            Houses = at => at.Cell.Column == 1 ? [House("signal")] : at.Cell.Row switch
            {
                0 => [House("cacao"), House("raincourt")],
                1 => [House("raincourt"), House("dyeworks")],
                _ => [House("dyeworks")],
            },
            Apart = 25
        };
        if (!TownMaker.TryMake(wish, out var town, out var why))
        {
            note = why.Says;
            return null;
        }

        var neighbours = town.Houses.Where(h => h.Plot.Cell.Column != 1).Select(h =>
            new CottageNeighbour(rules.Plan(h.House.Name), Cells(h.Foot.X))
            { Y = Cells(h.Foot.Y), Z = Cells(h.Foot.Z) }).ToArray();
        note = $"fort={seed} houses={town.Houses.Count} stairs={town.Steps.Count} ledges={town.Plan.Walls.Count - 1}";
        return new(0, 47, neighbours, town);
    }
    internal static int Cells(float metres) => (int)MathF.Round(metres * ChaosCottage.PerMetre);
}
