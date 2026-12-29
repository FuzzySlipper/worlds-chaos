using System.Numerics;
using RustyWorlds.Land;

namespace Chaos.Land;

// A site in the valley. The block drawing starts at the north-west corner.
// Floors are absolute. A plot, stair or prop is measured up from the first row.
internal sealed record ChaosTownSite(string Set, string Name, Vector3 Origin, int Columns, int Rows,
    int Side, float[] RowFloors)
{
    internal int Width => Columns * Side;
    internal int Depth => Rows * Side;
    internal LevelRoad? Approach { get; set; }
    internal float RowOffset(int row) => RowFloors[row] - Origin.Y;

    internal static ChaosTownSite Harbour(ChaosPorteSite port) =>
        new("winter_porte", ChaosPorteSite.SiteName, port.Origin, port.Columns, port.Rows, port.Side, port.RowFloors);
}
