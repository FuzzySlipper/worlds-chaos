namespace Chaos.Voxels;

// One placed house, independent of its shared drawing and the terrain edit log.
// Each removed cell is x | y << 8 | z << 16 in the 256-cell authoring box.
// Door cells stay in the leaf's own coordinates when it turns.
internal sealed record PorteHouseState(string Id, bool Open, int[] Removed, int[] LeafRemoved,
    int[]? Charred = null, int[]? LeafCharred = null);

internal sealed partial class ChaosValleyTown
{
    private readonly Dictionary<string, PorteHouseState> houseStates;

    internal PorteHouseState[] CaptureHouses() => [.. houseStates.Values.OrderBy(s => s.Id, StringComparer.Ordinal)];

    // Called once on the new country, before the town worker starts.
    internal void RestoreHouses(PorteHouseState[]? saved)
    {
        if (saved is null) return;
        foreach (var state in saved) houseStates[state.Id] = state;
    }
}
