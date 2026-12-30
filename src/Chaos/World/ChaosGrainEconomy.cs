using System.Globalization;
using RustyWorlds.Time;

namespace Chaos.World;

/// <summary>Redgate's food supply status after daily evening rations.</summary>
internal enum RedgateRationStatus
{
    Fed,
    Short,
    Starving,
}

/// <summary>
/// Central grain economy tuning for Northbank and Redgate. Kept in one place so Patch can tune yields,
/// consumption, convoy size, schedules, and shortage thresholds without hunting across files.
/// </summary>
internal sealed record ChaosGrainTuning(
    ulong NorthbankStartingStock = 42,
    ulong NorthbankDailyYield = 14,
    ulong NorthbankCapacity = 120,
    ulong RedgateDailyConsumption = 12,
    ulong ScheduledWagonLoad = 14,
    double ProductionTimeOfDaySeconds = 6 * 3600,
    double DispatchTimeOfDaySeconds = 12 * 3600,
    double ConsumptionTimeOfDaySeconds = 18 * 3600,
    double ReplacementDelaySeconds = 60,
    int StarvationThresholdDays = 2);

/// <summary>One actual unloading into Redgate Granary witnessed at the store.</summary>
internal sealed record GranaryDeliveryRecord(
    int ConvoyId,
    ulong Sacks,
    double DeliveredAt,
    bool IsReplacement,
    bool WasShort);

/// <summary>One daily evening ration at Redgate Granary, tied to any short delivery and relief on that run.</summary>
internal sealed record RationDayRecord(
    int Day,
    double At,
    ulong Needed,
    ulong Eaten,
    ulong Missed,
    RedgateRationStatus Status,
    int? ShortConvoyId = null,
    ulong ShortSacks = 0,
    double? ShortDeliveredAt = null,
    int? ReliefConvoyId = null,
    ulong ReliefSacks = 0,
    double? ReliefDeliveredAt = null,
    bool ReliefBeatRation = false);

/// <summary>Serializable snapshot of the Northbank-Redgate grain economy.</summary>
internal sealed record GrainEconomySave(
    ulong NorthbankStock,
    double NextProductionAt,
    double NextDispatchAt,
    double NextConsumptionAt,
    double? NextReplacementAt,
    ulong PendingReplacementSacks,
    int NextConvoyId,
    int ActiveConvoyId,
    int ConvoysDispatched,
    int ReplacementsDispatched,
    ulong TotalProduced,
    ulong TotalConsumed,
    ulong TotalShortageSacks,
    int ShortageDays,
    int ConsecutiveShortageDays,
    RedgateRationStatus Status,
    bool PendingDailyDispatch = false,
    double? NextLateDispatchAt = null,
    bool ActiveConvoyIsReplacement = false,
    IReadOnlyList<GranaryDeliveryRecord>? Deliveries = null,
    IReadOnlyList<RationDayRecord>? RationHistory = null,
    double? LastConsumptionAt = null,
    ulong ActiveConvoyDispatchedLoad = 0);

/// <summary>
/// Owns Northbank grain production, Redgate daily grain consumption/shortage/starvation, daily scheduled
/// convoy dispatches (rolling out late as soon as the wagon is home rather than losing a full day), and queued
/// replacement wagons from the Northbank factor's orders — driven by a single <see cref="Due"/> line on the world clock
/// so a full week plays out identically watched, away, or slept through.
/// </summary>
internal sealed class ChaosGrainEconomy
{
    internal const double DaySeconds = 24 * 3600;

    private readonly ChaosGrainTuning tuning;
    private readonly double pace;
    private readonly double roadLengthMetres;
    private readonly Func<bool> hasFactor;
    private readonly Func<bool> isWagonHome;
    private readonly Func<ulong, ulong> consumeRedgateGranary;
    private readonly Func<int, ulong, double, bool, bool> dispatchConvoy;
    private readonly Action<string> notify;
    private readonly Func<string>? describePosts;

    private const int MaxHistoryEntries = 32;

    private ulong northbankStock;
    private double nextProductionAt;
    private double nextDispatchAt;
    private double nextConsumptionAt;
    private double? nextReplacementAt;
    private ulong pendingReplacementSacks;
    private bool pendingDailyDispatch;
    private double? nextLateDispatchAt;
    private int nextConvoyId;
    private int activeConvoyId;
    private bool activeConvoyIsReplacement;
    private ulong activeConvoyDispatchedLoad;
    private int convoysDispatched;
    private int replacementsDispatched;
    private ulong totalProduced;
    private ulong totalConsumed;
    private ulong totalShortageSacks;
    private int shortageDays;
    private int consecutiveShortageDays;
    private RedgateRationStatus status;
    private double? lastConsumptionAt;
    private readonly List<GranaryDeliveryRecord> deliveries = [];
    private readonly List<RationDayRecord> rationHistory = [];

    internal ChaosGrainEconomy(
        GrainEconomySave? saved,
        ChaosGrainTuning? tuning,
        double startClock,
        double pace,
        double roadLengthMetres,
        Func<bool> hasFactor,
        Func<bool> isWagonHome,
        Func<ulong, ulong> consumeRedgateGranary,
        Func<int, ulong, double, bool, bool> dispatchConvoy,
        Action<string> notify,
        Func<string>? describePosts = null)
    {
        this.tuning = tuning ?? new ChaosGrainTuning();
        this.pace = pace;
        this.roadLengthMetres = Math.Max(1.0, roadLengthMetres);
        this.hasFactor = hasFactor;
        this.isWagonHome = isWagonHome;
        this.consumeRedgateGranary = consumeRedgateGranary;
        this.dispatchConvoy = dispatchConvoy;
        this.notify = notify;
        this.describePosts = describePosts;

        if (saved is not null)
        {
            northbankStock = saved.NorthbankStock;
            nextProductionAt = saved.NextProductionAt;
            nextDispatchAt = saved.NextDispatchAt;
            nextConsumptionAt = saved.NextConsumptionAt;
            nextReplacementAt = saved.NextReplacementAt;
            pendingReplacementSacks = saved.PendingReplacementSacks;
            pendingDailyDispatch = saved.PendingDailyDispatch;
            nextLateDispatchAt = saved.NextLateDispatchAt;
            nextConvoyId = saved.NextConvoyId;
            activeConvoyId = saved.ActiveConvoyId;
            activeConvoyIsReplacement = saved.ActiveConvoyIsReplacement;
            activeConvoyDispatchedLoad = saved.ActiveConvoyDispatchedLoad > 0
                ? saved.ActiveConvoyDispatchedLoad
                : this.tuning.ScheduledWagonLoad;
            convoysDispatched = saved.ConvoysDispatched;
            replacementsDispatched = saved.ReplacementsDispatched;
            totalProduced = saved.TotalProduced;
            totalConsumed = saved.TotalConsumed;
            totalShortageSacks = saved.TotalShortageSacks;
            shortageDays = saved.ShortageDays;
            consecutiveShortageDays = saved.ConsecutiveShortageDays;
            status = saved.Status;
            lastConsumptionAt = saved.LastConsumptionAt;
            if (saved.Deliveries is not null) deliveries.AddRange(saved.Deliveries);
            if (saved.RationHistory is not null) rationHistory.AddRange(saved.RationHistory);
        }
        else
        {
            northbankStock = this.tuning.NorthbankStartingStock;
            nextProductionAt = NextOccurrenceAfter(startClock, this.tuning.ProductionTimeOfDaySeconds);
            nextDispatchAt = NextOccurrenceAfter(startClock, this.tuning.DispatchTimeOfDaySeconds);
            nextConsumptionAt = NextOccurrenceAfter(startClock, this.tuning.ConsumptionTimeOfDaySeconds);
            nextConvoyId = 1;
            activeConvoyId = 0;
            activeConvoyIsReplacement = false;
            activeConvoyDispatchedLoad = 0;
            status = RedgateRationStatus.Fed;
        }
    }

    internal ChaosGrainTuning Tuning => tuning;
    internal ulong NorthbankStock => northbankStock;
    internal int ActiveConvoyId => activeConvoyId;
    internal bool ActiveConvoyIsReplacement => activeConvoyIsReplacement;
    internal int ConvoysDispatched => convoysDispatched;
    internal int ReplacementsDispatched => replacementsDispatched;
    internal ulong PendingReplacementSacks => pendingReplacementSacks;
    internal bool PendingDailyDispatch => pendingDailyDispatch;
    internal ulong TotalProduced => totalProduced;
    internal ulong TotalConsumed => totalConsumed;
    internal ulong TotalShortageSacks => totalShortageSacks;
    internal int ShortageDays => shortageDays;
    internal int ConsecutiveShortageDays => consecutiveShortageDays;
    internal RedgateRationStatus Status => status;
    internal IReadOnlyList<GranaryDeliveryRecord> Deliveries => deliveries;
    internal IReadOnlyList<RationDayRecord> RationHistory => rationHistory;

    /// <summary>Most recent evening ration affected by a shortage (preferred), a short delivery, or a relief delivery, or null if all runs were routine.</summary>
    internal RationDayRecord? LatestAffectedRation()
    {
        for (int i = rationHistory.Count - 1; i >= 0; i--)
            if (rationHistory[i].Missed > 0)
                return rationHistory[i];
        for (int i = rationHistory.Count - 1; i >= 0; i--)
            if (rationHistory[i].ShortConvoyId is not null)
                return rationHistory[i];
        for (int i = rationHistory.Count - 1; i >= 0; i--)
            if (rationHistory[i].ReliefConvoyId is not null)
                return rationHistory[i];
        return null;
    }

    /// <summary>Records an actual unloading witnessed at Redgate Granary and links late relief to an already-missed ration.</summary>
    internal void RecordDelivery(int convoyId, ulong unloaded, double deliveredAt)
    {
        bool isReplacement = activeConvoyIsReplacement && convoyId == activeConvoyId;
        ulong expectedLoad = activeConvoyDispatchedLoad > 0 ? activeConvoyDispatchedLoad : tuning.ScheduledWagonLoad;
        bool wasShort = !isReplacement && unloaded < expectedLoad;
        deliveries.Add(new GranaryDeliveryRecord(convoyId, unloaded, deliveredAt, isReplacement, wasShort));
        if (deliveries.Count > MaxHistoryEntries)
            deliveries.RemoveRange(0, deliveries.Count - MaxHistoryEntries);

        if (isReplacement && unloaded > 0)
        {
            for (int i = rationHistory.Count - 1; i >= 0; i--)
            {
                RationDayRecord r = rationHistory[i];
                if (r.Missed > 0 && r.ReliefConvoyId is null)
                {
                    rationHistory[i] = r with
                    {
                        ReliefConvoyId = convoyId,
                        ReliefSacks = unloaded,
                        ReliefDeliveredAt = deliveredAt,
                        ReliefBeatRation = false,
                    };
                    break;
                }
            }
        }
    }

    /// <summary>World seconds for one wagon to drive Northbank -> Redgate -> Northbank at the current clock pace.</summary>
    internal double RoundTripWorldSeconds => (2.0 * roadLengthMetres / ChaosConvoy.Speed) * pace;

    /// <summary>Effective daily grain sacks one scheduled wagon can deliver on this road at the current clock pace.</summary>
    internal double SacksPerDayCapacity
    {
        get
        {
            double daysPerTrip = Math.Max(1.0, RoundTripWorldSeconds / DaySeconds);
            return tuning.ScheduledWagonLoad / daysPerTrip;
        }
    }

    /// <summary>One-line capacity calculation comparing road delivery capacity against Redgate's daily consumption (never auto-cured).</summary>
    internal string RoadCapacityLine()
    {
        double sacksPerDay = SacksPerDayCapacity;
        double rtHours = RoundTripWorldSeconds / 3600.0;
        if (sacksPerDay + 1e-6 >= tuning.RedgateDailyConsumption)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "One wagon brings {0:0.#} sacks a day (road {1:0} m, round trip {2:0.#} h at pace {3:0.#}), Redgate eats {4}.",
                sacksPerDay, roadLengthMetres, rtHours, pace, tuning.RedgateDailyConsumption);
        }
        return string.Format(
            CultureInfo.InvariantCulture,
            "One wagon brings {0:0.#} sacks a day (road {1:0} m, round trip {2:0.#} h at pace {3:0.#}), Redgate eats {4} — SHORT by {5:0.#} sacks/day.",
            sacksPerDay, roadLengthMetres, rtHours, pace, tuning.RedgateDailyConsumption, tuning.RedgateDailyConsumption - sacksPerDay);
    }

    /// <summary>One clock line knowing the earliest due grain event (production, consumption, daily dispatch, or replacement).</summary>
    internal Timed Line => new Due("grain-economy", () => EarliestDue(), SettleAt);

    /// <summary>Records the opening Day 0 convoy dispatched at world start and deducts its load from Northbank stock.</summary>
    internal int BeginOpeningConvoy(ulong load)
    {
        ulong taken = Math.Min(load, northbankStock);
        northbankStock -= taken;
        int id = nextConvoyId++;
        activeConvoyId = id;
        activeConvoyIsReplacement = false;
        activeConvoyDispatchedLoad = load;
        convoysDispatched++;
        return id;
    }

    /// <summary>Queues real replacement sacks ordered by Factor Bram so the robbery is felt in Northbank's depot too.</summary>
    internal void QueueReplacement(ulong sacks, double orderedAt)
    {
        if (sacks == 0) return;
        pendingReplacementSacks += sacks;
        double due = orderedAt + tuning.ReplacementDelaySeconds * pace;
        nextReplacementAt = nextReplacementAt is double existing ? Math.Min(existing, due) : due;
    }

    /// <summary>Notifies the economy that the empty grain wagon has returned to Northbank depot so any waiting replacement or late daily convoy can roll out.</summary>
    internal void NotifyWagonHome(double at) => ScheduleWaitingDispatch(at);

    /// <summary>Notifies the economy that Northbank's factor or driver seat has been filled so any waiting dispatch can roll out.</summary>
    internal void NotifyDispatchReady(double at) => ScheduleWaitingDispatch(at);

    internal string Summary(ulong redgateGranary)
    {
        string headline = string.Format(
            CultureInfo.InvariantCulture,
            "Northbank: {0}/{1} grain · Redgate Granary: {2} ({3}, shortage days={4}, missed={5}) · Convoys: {6} ({7} replacement)",
            northbankStock, tuning.NorthbankCapacity, redgateGranary, status, shortageDays, totalShortageSacks, convoysDispatched, replacementsDispatched);
        string capacity = RoadCapacityLine();
        return describePosts is null ? $"{headline}\n{capacity}" : $"{headline}\n{capacity}\n{describePosts()}";
    }

    internal GrainEconomySave Save() => new(
        northbankStock,
        nextProductionAt,
        nextDispatchAt,
        nextConsumptionAt,
        nextReplacementAt,
        pendingReplacementSacks,
        nextConvoyId,
        activeConvoyId,
        convoysDispatched,
        replacementsDispatched,
        totalProduced,
        totalConsumed,
        totalShortageSacks,
        shortageDays,
        consecutiveShortageDays,
        status,
        pendingDailyDispatch,
        nextLateDispatchAt,
        activeConvoyIsReplacement,
        deliveries.Count > 0 ? [.. deliveries] : null,
        rationHistory.Count > 0 ? [.. rationHistory] : null,
        lastConsumptionAt,
        activeConvoyDispatchedLoad);

    private void ScheduleWaitingDispatch(double at)
    {
        if (!hasFactor() || !isWagonHome() || northbankStock == 0) return;
        double due = at + tuning.ReplacementDelaySeconds * pace;
        if (pendingReplacementSacks > 0 && nextReplacementAt is null)
            nextReplacementAt = due;
        else if (pendingDailyDispatch && nextLateDispatchAt is null)
            nextLateDispatchAt = due;
    }

    private double? EarliestDue()
    {
        double earliest = Math.Min(nextProductionAt, Math.Min(nextDispatchAt, nextConsumptionAt));
        if (nextReplacementAt is double rep && rep < earliest) earliest = rep;
        if (nextLateDispatchAt is double late && late < earliest) earliest = late;
        return earliest;
    }

    private void SettleAt(double at)
    {
        const double eps = 1e-6;

        // Deterministic order on exact ties: morning production -> evening consumption -> replacement -> late daily -> daily dispatch.
        if (at + eps >= nextProductionAt)
        {
            ulong room = northbankStock < tuning.NorthbankCapacity ? tuning.NorthbankCapacity - northbankStock : 0;
            ulong added = Math.Min(tuning.NorthbankDailyYield, room);
            northbankStock += added;
            totalProduced += added;
            nextProductionAt += DaySeconds;
            ScheduleWaitingDispatch(at);
        }

        if (at + eps >= nextConsumptionAt)
        {
            ulong eaten = consumeRedgateGranary(tuning.RedgateDailyConsumption);
            totalConsumed += eaten;
            ulong missed = 0;
            if (eaten < tuning.RedgateDailyConsumption)
            {
                missed = tuning.RedgateDailyConsumption - eaten;
                totalShortageSacks += missed;
                shortageDays++;
                consecutiveShortageDays++;
                status = consecutiveShortageDays >= tuning.StarvationThresholdDays
                    ? RedgateRationStatus.Starving
                    : RedgateRationStatus.Short;
                notify($"Redgate rations fell short by {missed} sacks ({status}).");
            }
            else
            {
                consecutiveShortageDays = 0;
                status = RedgateRationStatus.Fed;
            }

            // Tie this evening's ration to actual deliveries that arrived in this ration window (before at).
            GranaryDeliveryRecord? shortDel = null;
            GranaryDeliveryRecord? reliefDel = null;
            ulong reliefSacks = 0;
            for (int i = 0; i < deliveries.Count; i++)
            {
                GranaryDeliveryRecord d = deliveries[i];
                if (lastConsumptionAt is double prev && d.DeliveredAt <= prev + eps) continue;
                if (d.DeliveredAt > at + eps) continue;
                if (d.WasShort) shortDel = d;
                if (d.IsReplacement)
                {
                    reliefDel = d;
                    reliefSacks += d.Sacks;
                }
            }
            int day = (int)Math.Floor(at / DaySeconds);
            bool reliefBeatRation = reliefDel is not null && reliefDel.DeliveredAt <= at + eps;
            rationHistory.Add(new RationDayRecord(
                Day: day,
                At: at,
                Needed: tuning.RedgateDailyConsumption,
                Eaten: eaten,
                Missed: missed,
                Status: status,
                ShortConvoyId: shortDel?.ConvoyId,
                ShortSacks: shortDel?.Sacks ?? 0,
                ShortDeliveredAt: shortDel?.DeliveredAt,
                ReliefConvoyId: reliefDel?.ConvoyId,
                ReliefSacks: reliefSacks,
                ReliefDeliveredAt: reliefDel?.DeliveredAt,
                ReliefBeatRation: reliefBeatRation));
            if (rationHistory.Count > MaxHistoryEntries)
                rationHistory.RemoveRange(0, rationHistory.Count - MaxHistoryEntries);

            lastConsumptionAt = at;
            nextConsumptionAt += DaySeconds;
        }

        if (nextReplacementAt is double repAt && at + eps >= repAt)
        {
            nextReplacementAt = null;
            if (pendingReplacementSacks > 0 && hasFactor() && isWagonHome())
            {
                ulong load = Math.Min(pendingReplacementSacks, northbankStock);
                if (load > 0)
                {
                    int id = nextConvoyId;
                    if (dispatchConvoy(id, load, at, true))
                    {
                        nextConvoyId++;
                        activeConvoyId = id;
                        activeConvoyIsReplacement = true;
                        activeConvoyDispatchedLoad = load;
                        northbankStock -= load;
                        pendingReplacementSacks -= load;
                        convoysDispatched++;
                        replacementsDispatched++;
                    }
                }
            }
        }

        if (nextLateDispatchAt is double lateAt && at + eps >= lateAt)
        {
            nextLateDispatchAt = null;
            if (pendingDailyDispatch && hasFactor() && isWagonHome() && northbankStock > 0)
            {
                ulong load = Math.Min(tuning.ScheduledWagonLoad, northbankStock);
                int id = nextConvoyId;
                if (dispatchConvoy(id, load, at, false))
                {
                    nextConvoyId++;
                    activeConvoyId = id;
                    activeConvoyIsReplacement = false;
                    activeConvoyDispatchedLoad = load;
                    northbankStock -= load;
                    pendingDailyDispatch = false;
                    convoysDispatched++;
                }
            }
        }

        if (at + eps >= nextDispatchAt)
        {
            nextDispatchAt += DaySeconds;
            if (hasFactor() && isWagonHome() && northbankStock > 0)
            {
                ulong load = Math.Min(tuning.ScheduledWagonLoad, northbankStock);
                int id = nextConvoyId;
                if (dispatchConvoy(id, load, at, false))
                {
                    nextConvoyId++;
                    activeConvoyId = id;
                    activeConvoyIsReplacement = false;
                    activeConvoyDispatchedLoad = load;
                    northbankStock -= load;
                    pendingDailyDispatch = false;
                    convoysDispatched++;
                }
                else
                {
                    pendingDailyDispatch = true;
                }
            }
            else
            {
                pendingDailyDispatch = true;
            }
        }
    }

    private static double NextOccurrenceAfter(double now, double timeOfDay)
    {
        double dayStart = Math.Floor(now / DaySeconds) * DaySeconds;
        double candidate = dayStart + timeOfDay;
        if (candidate <= now + 1e-6) candidate += DaySeconds;
        return candidate;
    }
}
