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
    double? NextLateDispatchAt = null);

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
    private int convoysDispatched;
    private int replacementsDispatched;
    private ulong totalProduced;
    private ulong totalConsumed;
    private ulong totalShortageSacks;
    private int shortageDays;
    private int consecutiveShortageDays;
    private RedgateRationStatus status;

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
            convoysDispatched = saved.ConvoysDispatched;
            replacementsDispatched = saved.ReplacementsDispatched;
            totalProduced = saved.TotalProduced;
            totalConsumed = saved.TotalConsumed;
            totalShortageSacks = saved.TotalShortageSacks;
            shortageDays = saved.ShortageDays;
            consecutiveShortageDays = saved.ConsecutiveShortageDays;
            status = saved.Status;
        }
        else
        {
            northbankStock = this.tuning.NorthbankStartingStock;
            nextProductionAt = NextOccurrenceAfter(startClock, this.tuning.ProductionTimeOfDaySeconds);
            nextDispatchAt = NextOccurrenceAfter(startClock, this.tuning.DispatchTimeOfDaySeconds);
            nextConsumptionAt = NextOccurrenceAfter(startClock, this.tuning.ConsumptionTimeOfDaySeconds);
            nextConvoyId = 1;
            activeConvoyId = 0;
            status = RedgateRationStatus.Fed;
        }
    }

    internal ChaosGrainTuning Tuning => tuning;
    internal ulong NorthbankStock => northbankStock;
    internal int ActiveConvoyId => activeConvoyId;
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
        nextLateDispatchAt);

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
            if (eaten < tuning.RedgateDailyConsumption)
            {
                ulong missed = tuning.RedgateDailyConsumption - eaten;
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
