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
        ChaosPorteSite site = land.WinterPorte;
        return new PorteLanding(site.AnchorX, site.AnchorZ, site.QuayFloor, frozen);
    }
}
