using RustyWorlds.Towns;

namespace Chaos.Towns;

/// <summary>
/// What places and spots in Chaos towns are good for, in Chaos's own words.
/// Shared by <see cref="ChaosPorteTownSource"/>, day schedules, damage updates, and <see cref="TownDrawing"/>.
/// </summary>
internal static class ChaosTownGood
{
    internal static readonly GoodFor Bed = new("bed", "resident");
    internal static readonly GoodFor GuestBed = new("bed", "guest");
    internal static readonly GoodFor Watch = new("watch", "gate");
    internal static readonly GoodFor Market = new("sell", "market");
    internal static readonly GoodFor TradeWork = new("work", "trade");
    internal static readonly GoodFor PortWork = new("work", "port");
    internal static readonly GoodFor HomeSeat = new("seat", "resident");
    internal static readonly GoodFor PublicSeat = new("seat", "public");
    internal static readonly GoodFor Shelter = new("shelter", "roof");
    internal static readonly GoodFor Stand = new("stand", "open");

    internal const string RuinKind = "ruin";

    /// <summary>Stable building colours for <see cref="TownDrawing"/> so damaged buildings never shift neighbouring colours.</summary>
    internal static string ColorOf(Building building) => building.Kind switch
    {
        "customs" => "#6d92b8",
        "packet" => "#7ba9c4",
        "baths" => "#68b5a4",
        "coffee" => "#c89262",
        "mercer" => "#c47d94",
        "chandler" => "#d6b05c",
        "yali" => "#a3bc74",
        RuinKind => "#6f6760",
        _ => "#b8ad94",
    };
}
