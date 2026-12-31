using RustyWorlds.Towns;

namespace Chaos.Residents.Core;

public sealed record WorkplaceAssignment(
    string PersonId,
    string PersonName,
    string Trade,
    int BuildingNumber,
    string BuildingName,
    string BuildingKind,
    string WorkplaceGood,
    bool SharedSlot);

public sealed record UnplacedWorker(
    string PersonId,
    string PersonName,
    string Trade,
    string? WorkplaceGood,
    string Reason);

public sealed record WorkplaceReport(
    IReadOnlyList<WorkplaceAssignment> Assigned,
    IReadOnlyList<UnplacedWorker> Unplaced)
{
    public bool AllPlaced => Unplaced.Count == 0;
}

/// <summary>
/// Binds generated residents to concrete workplaces offered by a <see cref="Building"/> list
/// (such as <see cref="Town.Buildings"/>). Any worker whose trade finds no matching workplace is
/// reported in <see cref="WorkplaceReport.Unplaced"/> rather than dropped in silence.
/// </summary>
public static class WorkplaceMatcher
{
    public static WorkplaceReport Match(
        IReadOnlyList<DrawnPerson> people,
        WardrobeCatalog catalog,
        IReadOnlyList<Building> buildings,
        IReadOnlyDictionary<string, GoodFor> goodsByKey)
    {
        ArgumentNullException.ThrowIfNull(people);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(goodsByKey);

        List<WorkplaceAssignment> assigned = [];
        List<UnplacedWorker> unplaced = [];
        Dictionary<(int BuildingNumber, string GoodKey), int> occupancy = [];

        foreach (DrawnPerson person in people)
        {
            if (!catalog.Trades.TryGetValue(person.Trade, out TradeRecipe? trade))
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, null,
                    $"Trade '{person.Trade}' is not defined in the trade catalogue."));
                continue;
            }

            if (!trade.NeedsWorkplace)
                continue;

            if (string.IsNullOrWhiteSpace(trade.WorkplaceGood) || !goodsByKey.TryGetValue(trade.WorkplaceGood, out GoodFor good))
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, trade.WorkplaceGood,
                    $"Trade '{person.Trade}' references unknown workplace good '{trade.WorkplaceGood ?? "(none)"}'."));
                continue;
            }

            List<Building> matching = [];
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i].RoomFor(good) > 0)
                    matching.Add(buildings[i]);
            }

            if (matching.Count == 0)
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, trade.WorkplaceGood,
                    $"Town has no building or open-air post offering '{trade.WorkplaceGood}' ({good})."));
                continue;
            }

            Building? chosen = ChooseBuilding(matching, trade, person, good, occupancy);
            if (chosen is null)
            {
                unplaced.Add(new UnplacedWorker(person.Id, person.Name, person.Trade, trade.WorkplaceGood,
                    $"No suitable workplace offering '{trade.WorkplaceGood}' was available."));
                continue;
            }

            (int, string) key = (chosen.Number, trade.WorkplaceGood);
            int usedBefore = occupancy.GetValueOrDefault(key, 0);
            occupancy[key] = usedBefore + 1;
            bool shared = usedBefore >= chosen.RoomFor(good);

            assigned.Add(new WorkplaceAssignment(
                PersonId: person.Id,
                PersonName: person.Name,
                Trade: person.Trade,
                BuildingNumber: chosen.Number,
                BuildingName: chosen.Name,
                BuildingKind: chosen.Kind,
                WorkplaceGood: trade.WorkplaceGood,
                SharedSlot: shared));
        }

        return new WorkplaceReport(assigned, unplaced);
    }

    private static Building? ChooseBuilding(
        List<Building> matching,
        TradeRecipe trade,
        DrawnPerson person,
        GoodFor good,
        Dictionary<(int BuildingNumber, string GoodKey), int> occupancy)
    {
        // Score each matching building:
        // 1. Free capacity first (used < RoomFor(good)) so every open post fills before shifts share a workplace.
        // 2. Person's HomeKind matches building kind (shopkeeper works at their own shop).
        // 3. Trade's PreferredBuildingKinds order.
        // 4. Least occupied building (balances workers across multiple stalls/counters).
        // 5. Building number tie-break for total determinism.
        Building? best = null;
        (int Overflow, int KindRank, int Load, int Number) bestScore = (int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);

        for (int i = 0; i < matching.Count; i++)
        {
            Building b = matching[i];
            int capacity = b.RoomFor(good);
            int used = occupancy.GetValueOrDefault((b.Number, trade.WorkplaceGood!), 0);
            int overflow = used < capacity ? 0 : (used - capacity) + 1;
            int kindRank = RankBuildingKind(b.Kind, person.HomeKind, trade.PreferredBuildingKinds);
            var score = (overflow, kindRank, used, b.Number);
            if (best is null || score.CompareTo(bestScore) < 0)
            {
                best = b;
                bestScore = score;
            }
        }

        return best;
    }

    private static int RankBuildingKind(string buildingKind, string? homeKind, string[]? preferredKinds)
    {
        if (!string.IsNullOrWhiteSpace(homeKind) && buildingKind.Equals(homeKind, StringComparison.Ordinal))
            return 0;
        if (preferredKinds is { Length: > 0 })
        {
            for (int i = 0; i < preferredKinds.Length; i++)
                if (buildingKind.Equals(preferredKinds[i], StringComparison.Ordinal))
                    return 1 + i;
            return 100;
        }
        return 10;
    }
}
