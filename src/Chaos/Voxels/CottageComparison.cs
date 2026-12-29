using Chaos.Buildings;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Voxels;

// In the clearing the houses face north, so east is on the viewer's left.
// The live house carries the player's latch. Neighbours are closed studies.
internal sealed record CottageNeighbour(CottagePlan Home, int X)
{
    internal int Y { get; init; }
    internal int Z { get; init; }
}
internal sealed record CottageComparison(double CentreOffset, double Approach, CottageNeighbour[] Neighbours, BlockTown? Fort = null)
{
    internal bool Camp { get; init; }
    internal PorteLanding? Harbour { get; init; }

    internal static CottageComparison Pair(CottagePlan cottage) =>
        new(6.5, 21.5, [new(cottage, 208)]);

    internal static CottageComparison Row(CottagePlan cottage, CottagePlan gallery, int wing = 0) =>
        new(wing * ChaosCottage.VoxelSize / 2, 25, [new(cottage, 176 + wing), new(gallery, -182)]);

    // Try a whole urban frontage from Studio, using the same plot widths
    // and gaps. Keep the doorsteps on a common line in the level test clearing.
    internal static CottageComparison? Frontage(BuildingStyles styles, CottageRules rules, string id,
        out CottagePlan? active)
    {
        active = null;
        if (!styles.Blocks.TryGetValue(id, out var block) || block.Frontage.Length == 0) return null;
        StyleInventory inventory = new();
        var designs = new Dictionary<string, (CottagePlan Plan, float Centre)>();
        foreach (var key in block.Frontage.Distinct())
        {
            if (!key.StartsWith("home/", StringComparison.Ordinal) || !rules.Homes.ContainsKey(key[5..])) return null;
            var plan = rules.Plan(key[5..]);
            if (!plan.IsUrban) return null;
            var proof = ChaosCottage.Prove(plan);
            inventory.AddHome(plan, proof.Model);
            designs[key] = (plan, proof.Model.SizeX / 2f - proof.ZeroX);
        }
        var plots = styles.MakeBlock(id, inventory).Plots;
        var row = plots.Select(plot =>
        {
            var (home, centre) = designs[plot.Words[0]];
            int x = (int)MathF.Round((styles.BlockSide / 2 - plot.At.X) * ChaosCottage.PerMetre - centre);
            return new CottageNeighbour(home, x);
        }).ToArray();
        var visit = row.MinBy(h => Math.Abs(h.X))!;
        active = visit.Home;
        var others = row.Where(h => h != visit).Select(h => h with { X = h.X - visit.X }).ToArray();
        return new(-visit.X * ChaosCottage.VoxelSize, 25, others);
    }
}
