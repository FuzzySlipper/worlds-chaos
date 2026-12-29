using System.Numerics;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Living;

namespace Chaos.World;

internal sealed partial class ChaosLiving
{
    // A broad phase for the Engine's live fire. Adjacent burning voxels share
    // a 4 m tile, with a metre of overlap for heat reaching across its edges.
    // Occupancy is always decided by a fresh sample, including after quenching.
    private ZoneKind Flames { get; }
    private readonly Dictionary<Vector3, (Zone Zone, ulong Mask)> fires = [];
    private readonly Dictionary<Vector3, ulong> hot = [];
    private float untilFireScan;

    internal void UpdateFire(ChaosVoxelCountry? country, float seconds)
    {
        if (country is null || !country.FireSystem.HasHeat)
        {
            if (fires.Count != 0)
            {
                foreach (var fire in fires.Values) Zones.End(fire.Zone);
                fires.Clear();
                untilFireScan = 0;
            }
            return;
        }
        untilFireScan -= seconds;
        if (untilFireScan > 0) return;
        untilFireScan = .25f;

        hot.Clear();
        static float Edge(float at) => MathF.Floor(at / 4) * 4;
        foreach (ref readonly FireSpot spot in country.FireSystem.Burning)
        {
            Vector3 point = world.Roster.InPlace(ChaosMap.Valley, spot.Position);
            Vector3 tile = new(Edge(point.X) + 2, Edge(point.Y) - 1, Edge(point.Z) + 2);
            // Track which metre cubes burn. Refresh route costs when a front moves
            // inside an existing tile, without invalidating paths for every ember.
            int bit = ((int)MathF.Floor(point.X) & 3) | (((int)MathF.Floor(point.Z) & 3) << 2)
                | (((int)MathF.Floor(point.Y) & 3) << 4);
            hot[tile] = hot.GetValueOrDefault(tile) | (1UL << bit);
        }
        foreach (var (tile, mask) in hot)
        {
            if (!fires.TryGetValue(tile, out var fire))
                fires.Add(tile, (Zones.Lay(Flames, ChaosMap.Valley, tile), mask));
            else if (fire.Mask != mask)
            {
                Zones.Changed(fire.Zone);
                fires[tile] = (fire.Zone, mask);
            }
        }
        foreach (var (tile, fire) in fires)
        {
            if (hot.ContainsKey(tile)) continue;
            fires.Remove(tile);
            Zones.End(fire.Zone);
        }
    }

    public bool IsAt(Zone zone, Vector3 feet)
    {
        if (zone.Kind != Flames) return true;
        if (world.LoadedGround.Country?.FireSystem is not { HasHeat: true } fire) return false;
        Vector3 local = world.Roster.InScene(zone.Place, feet);
        return Dangerous(fire.Sample(local + Vector3.UnitY * .15f))
            || Dangerous(fire.Sample(local + Vector3.UnitY));
    }

    private bool Dangerous(FireSample sample) =>
        sample.Burning || sample.Warmth >= Tuning.FireWarmth || sample.Flames >= Tuning.FireFlux;
}
