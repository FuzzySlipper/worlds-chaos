using Chaos.Land;
using Chaos.Buildings;

namespace Chaos.Voxels;

// A single shoreline in both seasons. The house axis is fixed so the
// landing faces north, and the packet runs east-west outside the steps.
internal sealed record PorteLanding(double X, double Z, double Floor, bool Frozen)
{
    internal const int Sea = -36;
    internal const int Ice = Sea + 9;

    internal CottageComparison? Row(CottageRules rules)
    {
        foreach (string id in (string[])["yali", "customs", "packet", "baths"])
            if (!rules.Homes.TryGetValue(id, out var home) || home.Urban != id) return null;
        return new(0, -26, [
            new(rules.Plan("yali"),-166),
            new(rules.Plan("packet"),164),
            new(rules.Plan("baths"),329) {Z=9}
        ])
        { Harbour = this };
    }

    internal static PorteLanding? Find(ChaosLand land, bool frozen)
    {
        double best = double.MaxValue;
        PorteLanding? landing = null;
        double sea = land.SeaLevel;
        for (int x = -3300; x <= 3300; x += 32)
            for (int z = -3300; z <= 3300; z += 32)
            {
                double h = land.HeightAt(x, z) - sea;
                if (h is < -7 or > 2 || land.ColumnAt(x, z - 26).WaterKind != ChaosWaterKind.Sea
                    || !land.ColumnAt(x, z + 26).IsDryLand) continue;
                // Centre the wharf just off the beach. Allow the island to
                // rise behind the rear row but keep the sailing lane clear.
                double score = 0;
                for (int dx = -30; dx <= 30; dx += 10)
                {
                    double surface = land.HeightAt(x + dx, z) - sea;
                    score += Math.Abs(surface + .65) + Math.Max(0, surface - 1.5) * 20;
                    score += .6 * Math.Abs(land.HeightAt(x + dx, z + 12) - sea - 1.55);
                    score += .22 * Math.Abs(land.HeightAt(x + dx, z + 32) - sea - 5);
                    foreach (int dz in (ReadOnlySpan<int>)[-12, -22, -42, -60])
                    {
                        var c = land.ColumnAt(x + dx, z + dz);
                        if (c.WaterKind != ChaosWaterKind.Sea) score += 50;
                        score += 10 * Math.Max(0, c.SurfaceY - sea + 1.25);
                    }
                    if (score >= best) break;
                }
                if (score >= best) continue;
                best = score;
                landing = new(x, z, sea - Sea * ChaosCottage.VoxelSize, frozen);
            }
        return landing;
    }
}
