using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>What Factor Bram decided about a Redgate grain consignment.</summary>
internal enum BramAction
{
    HoldSteady,
    SendReplacement,
    SendInquiry,
}

/// <summary>One recorded decision by Factor Bram, with the exact clock moment and inspectable reason.</summary>
internal sealed record BramOrder(
    double At,
    BramAction Action,
    ulong ReplacementSacks,
    string Why,
    bool IsFollowUp = false,
    int ConvoyId = 1,
    string? IssuedBy = null);

/// <summary>A signed unloading receipt currently travelling north from Redgate to Northbank.</summary>
internal sealed record PendingReceipt(
    double ArrivesAt,
    double ObservedAt,
    ulong Sacks,
    long Happening,
    int ConvoyId = 1);

/// <summary>Tunable timing parameters for the storekeeper's receipt dispatch and the factor's decision deadline (0 = derive from road length).</summary>
internal readonly record struct BramSchedule(
    double ReceiptTravelSeconds = ChaosReports.DefaultReceiptTravelSeconds,
    double DecisionDeadlineOffsetSeconds = 0);

/// <summary>One replacement convoy dispatched by Northbank's factor, linked to the convoy that triggered it.</summary>
internal sealed record ReplacementDispatchNote(
    int TriggerConvoyId,
    int ReplacementConvoyId,
    ulong Sacks,
    double DispatchedAt,
    string? IssuedBy = null);

/// <summary>Serializable snapshot of what people know, any receipt in transit, the depot book, and the factor's recorded orders.</summary>
internal sealed record ReportsSave(
    KnowledgeState Knows,
    PendingReceipt? PendingReceipt,
    double? DecidesAt,
    double ReceiptTravelSeconds,
    IReadOnlyList<BramOrder> Orders,
    long NextHappening,
    int ActiveConvoyId = 1,
    double DecisionDeadlineOffsetSeconds = ChaosReports.DefaultDecisionDeadlineOffsetSeconds,
    bool DepotBookIntact = true,
    IReadOnlyList<int>? UnreadDeskReceipts = null,
    IReadOnlyList<PendingReceipt>? PendingReceipts = null,
    IReadOnlyList<ReplacementDispatchNote>? ReplacementDispatches = null);

/// <summary>Memory, trust, and formatting rules for Chaos's knowledge ledger.</summary>
internal sealed class ChaosKnowingRules(Func<string, string>? resolveName = null) : IKnowingRules
{
    private const double MonthSeconds = 30 * 24 * 60 * 60;

    public double Lasts(string holder, Learned learned) =>
        holder is ChaosReports.ReceiptHolder or ChaosReports.DepotBookHolder or ChaosReports.ScheduleHolder ? double.PositiveInfinity : MonthSeconds;

    public Sure Trusts(string holder, string from, Account account, How how) =>
        how == How.Read || holder is ChaosReports.ReceiptHolder or ChaosReports.DepotBookHolder or ChaosReports.ScheduleHolder || account.Sure == Sure.Hardly
            ? account.Sure
            : account.Sure - 1;

    public string Name(string id) => id switch
    {
        "player" => "you",
        ChaosReports.ReceiptHolder => "Redgate's signed receipt",
        ChaosReports.DepotBookHolder => "Northbank's depot ledger",
        ChaosReports.ScheduleHolder => "the posted grain schedule",
        _ => resolveName?.Invoke(id) ?? ChaosPeople.DisplayName(id),
    };

    public string Time(double at) => FormatClock(at);

    public string Say(Account account) => account.What switch
    {
        ChaosReports.Dispatched => $"{Sacks(account.Much)} left Northbank for Redgate",
        ChaosReports.Delivered => $"{Sacks(account.Much)} unloaded into Redgate Granary" +
            (account.By is string signer ? $" · {Name(signer)}'s signed receipt" : ""),
        ChaosReports.Died when account.Who is string who => $"{Name(who)} died",
        ChaosReports.WagonCount => $"{Sacks(account.Much)} on the grain wagon",
        _ when account.Matter == ChaosMap.GrainWagonId => account.What,
        _ when Uniforms.IsDeed(account) => DescribeDeed(account),
        _ => $"{account.Matter}: {account.What}",
    };

    private string DescribeDeed(Account account)
    {
        string doer = account.By is string by ? Name(by) : "someone";
        int lastColon = account.What.LastIndexOf(':');
        string deed = lastColon >= 0 && lastColon + 1 < account.What.Length ? account.What[(lastColon + 1)..] : account.What;
        return deed switch
        {
            "stole" => $"{doer} stole from Northbank's grain wagon",
            "carried off" => $"{doer} carried off Northbank's goods",
            "reached for" => $"{doer} reached for Northbank's grain wagon",
            "fumbled at" => $"{doer} fumbled at Northbank's grain wagon",
            "tried to steal" => $"{doer} tried to steal from Northbank's grain wagon",
            "returned" => $"{doer} returned Northbank's grain",
            _ => $"{doer} {deed} ({account.Who ?? account.Matter})",
        };
    }

    internal static string FormatClock(double seconds)
    {
        TimeSpan t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.Days > 0
            ? string.Format(CultureInfo.InvariantCulture, "Day {0}, {1:00}:{2:00}:{3:00}", t.Days, t.Hours, t.Minutes, t.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", t.Hours, t.Minutes, t.Seconds);
    }

    internal static string Sacks(double? count)
    {
        if (count is null) return "grain";
        ulong n = (ulong)Math.Max(0, Math.Round(count.Value));
        return n == 1 ? "1 sack" : $"{n} sacks";
    }
}

/// <summary>
/// Owns what Bram, Maren, the carter, the signed receipt, and the player know about each grain convoy
/// via <see cref="Knowledge"/> (using per-convoy matters <c>convoy:&lt;id&gt;:sent</c> and <c>convoy:&lt;id&gt;:delivered</c>),
/// plus the scheduled receipt dispatch from Redgate to Northbank and Bram's inspectable orders on the single world clock.
/// </summary>
internal sealed class ChaosReports
{
    /// <summary>Default 5-minute courier ride for the signed receipt across the valley road.</summary>
    internal const double DefaultReceiptTravelSeconds = 300;

    /// <summary>Grace margin after expected receipt arrival before the factor's decision deadline fires.</summary>
    internal const double DefaultDecisionGraceSeconds = 120;

    /// <summary>Fallback deadline offset used only when deserializing older snapshots lacking an explicit offset.</summary>
    internal const double DefaultDecisionDeadlineOffsetSeconds = 1320;

    /// <summary>Computes the factor's decision deadline offset directly from the routed road length and receipt ride.</summary>
    internal static double DefaultDeadlineOffsetFor(double roadLengthMetres, double receiptTravelSeconds = DefaultReceiptTravelSeconds) =>
        Math.Ceiling(roadLengthMetres / ChaosConvoy.Speed + receiptTravelSeconds + DefaultDecisionGraceSeconds);

    internal const string Dispatched = "dispatched";
    internal const string Delivered = "delivered";
    internal const string Died = "died";
    internal const string WagonCount = "on-wagon";
    // Kept distinct from ChaosMap.GrainWagonId ("grain-wagon") so C5 cargo counts (which have no Where)
    // never shadow spatial RoadSightings records for the moving wagon.
    internal const string WagonMatter = "grain-wagon-cargo";
    internal const string ReceiptHolder = "redgate-receipt";
    internal const string DepotBookHolder = "northbank-book";
    internal const string ScheduleHolder = "grain-schedule";

    private readonly List<BramOrder> orders = [];
    private readonly List<int> unreadDeskReceipts = [];
    private readonly List<PendingReceipt> pendingReceipts = [];
    private readonly List<ReplacementDispatchNote> replacementDispatches = [];
    private readonly Func<string, string?> getPostHolder;
    private readonly Action<ulong, double>? onReplacementOrdered;
    private readonly Func<string, string> resolveName;
    private double? decidesAt;
    private readonly double receiptTravelSeconds;
    private readonly double decisionDeadlineOffsetSeconds;
    private int activeConvoyId;
    private long nextHappening;
    private bool depotBookIntact = true;

    internal ChaosReports(
        ReportsSave? saved,
        double startClock,
        double pace,
        double roadLengthMetres,
        BramSchedule schedule = default,
        Func<string, string?>? getPostHolder = null,
        Action<ulong, double>? onReplacementOrdered = null,
        Func<string, string>? resolveName = null)
    {
        this.getPostHolder = getPostHolder ?? (post => post switch
        {
            ChaosPeople.NorthbankFactorPost => "bram",
            ChaosPeople.RedgateStorekeeperPost => "maren",
            ChaosPeople.ValleyCarterPost => "carter",
            _ => null,
        });
        this.onReplacementOrdered = onReplacementOrdered;
        this.resolveName = resolveName ?? ChaosPeople.DisplayName;
        Knowledge = new(new ChaosKnowingRules(this.resolveName));
        double travel = schedule.ReceiptTravelSeconds > 0 ? schedule.ReceiptTravelSeconds : DefaultReceiptTravelSeconds;
        double deadlineOffset = schedule.DecisionDeadlineOffsetSeconds > 0
            ? schedule.DecisionDeadlineOffsetSeconds
            : DefaultDeadlineOffsetFor(roadLengthMetres, travel);
        receiptTravelSeconds = saved?.ReceiptTravelSeconds ?? (travel * pace);
        decisionDeadlineOffsetSeconds = saved?.DecisionDeadlineOffsetSeconds > 0 ? saved.DecisionDeadlineOffsetSeconds : (deadlineOffset * pace);

        if (saved is not null)
        {
            Knowledge.Restore(saved.Knows);
            if (saved.PendingReceipts is { Count: > 0 } savedPending)
                pendingReceipts.AddRange(savedPending);
            else if (saved.PendingReceipt is { } singlePending)
                pendingReceipts.Add(singlePending);
            if (saved.ReplacementDispatches is { Count: > 0 } savedReps)
                replacementDispatches.AddRange(savedReps);
            decidesAt = saved.DecidesAt;
            orders.AddRange(saved.Orders);
            nextHappening = saved.NextHappening;
            activeConvoyId = saved.ActiveConvoyId;
            depotBookIntact = saved.DepotBookIntact;
            if (saved.UnreadDeskReceipts is not null) unreadDeskReceipts.AddRange(saved.UnreadDeskReceipts);
        }
        else
        {
            decidesAt = startClock + decisionDeadlineOffsetSeconds;
            activeConvoyId = 1;
            nextHappening = 1;
        }
    }

    internal Knowledge Knowledge { get; }
    internal Spot? NorthbankDepotSpot { get; set; }
    /// <summary>
    /// Optional hook wired by <see cref="ChaosWorld"/> to forward dated wagon reports into <see cref="RoadSightings.ReceiveReport"/>.
    /// Parameters: (speakerOrigin, reportAccount, sourceHolderOrNullIfWitnessed, heardHow, heardAt).
    /// </summary>
    internal Action<string, Account, string?, How, double>? OnWagonReportLearned { get; set; }
    internal PendingReceipt? PendingReceipt => EarliestPendingReceipt();
    internal IReadOnlyList<PendingReceipt> PendingReceipts => pendingReceipts;
    internal IReadOnlyList<ReplacementDispatchNote> ReplacementDispatches => replacementDispatches;
    internal double? DecidesAt => decidesAt;
    internal int ActiveConvoyId => activeConvoyId;
    internal bool DepotBookIntact => depotBookIntact;
    internal IReadOnlyList<BramOrder> Orders => orders;
    internal BramOrder? FirstOrder => orders.Count > 0 ? orders[0] : null;
    internal BramOrder? LatestOrder => orders.Count > 0 ? orders[^1] : null;
    internal long AllocateHappening() => nextHappening++;

    /// <summary>Destroys Northbank's written depot ledger so any future factor successor cannot read past dispatches from it.</summary>
    internal void DestroyDepotBook() => depotBookIntact = false;

    /// <summary>
    /// Called when a new person takes over <see cref="ChaosPeople.NorthbankFactorPost"/>.
    /// Personal memory does NOT transfer; instead the new factor reads what is written in Northbank's depot ledger
    /// (if intact) plus any signed receipts that arrived while the desk was empty.
    /// </summary>
    internal void OnFactorChanged(string newFactorOrigin, double at)
    {
        if (depotBookIntact)
        {
            foreach (Learned entry in Knowledge.Of(DepotBookHolder, at))
                Knowledge.Hears(newFactorOrigin, DepotBookHolder, entry.Account, How.Read, at);
        }

        if (unreadDeskReceipts.Count > 0)
        {
            int[] waiting = [.. unreadDeskReceipts];
            unreadDeskReceipts.Clear();
            foreach (int convoyId in waiting)
                ReadReceiptIntoFactor(newFactorOrigin, convoyId, at);
        }
    }

    internal static string SentMatter(int convoyId) => FormattableString.Invariant($"convoy:{convoyId}:sent");
    internal static string DeliveredMatter(int convoyId) => FormattableString.Invariant($"convoy:{convoyId}:delivered");

    /// <summary>Clock line delivering signed receipts to the current factor in Northbank.</summary>
    internal Timed ReceiptLine => new Due("redgate-receipt", () => EarliestPendingReceipt()?.ArrivesAt, DeliverReceipt);

    /// <summary>Clock line firing Factor Bram's decision deadline for the active convoy.</summary>
    internal Timed DecisionLine => new Due("bram-decision", () => decidesAt, DecideAtDeadline);

    /// <summary>Records the active Northbank factor dispatching a grain convoy and entering it in Northbank's depot ledger.</summary>
    internal void OnDispatched(int convoyId, ulong sacks, double at, string? driverOrigin = null, bool isReplacement = false)
    {
        activeConvoyId = convoyId;
        decidesAt = at + decisionDeadlineOffsetSeconds;
        long happening = nextHappening++;
        Account sent = new(SentMatter(convoyId), Dispatched)
        {
            Much = sacks,
            At = at,
            Happening = happening,
        };
        string? factor = getPostHolder(ChaosPeople.NorthbankFactorPost);
        if (factor is not null)
        {
            Learned factorLearned = Knowledge.Learns(factor, sent, How.Saw, at);
            if (depotBookIntact)
                Knowledge.Hears(DepotBookHolder, factor, factorLearned.Account, How.Told, at);
        }
        if (isReplacement)
        {
            int triggerId = 0;
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                if (orders[i].Action == BramAction.SendReplacement)
                {
                    triggerId = orders[i].ConvoyId;
                    break;
                }
            }
            replacementDispatches.Add(new ReplacementDispatchNote(triggerId, convoyId, sacks, at, factor));
        }
        string? driver = driverOrigin ?? getPostHolder(ChaosPeople.ValleyCarterPost);
        if (driver is not null)
            Knowledge.Learns(driver, sent, How.Saw, at);
    }

    /// <summary>Records the player directly observing or taking from the grain wagon on the road.</summary>
    internal void PlayerObservedWagon(ulong remainingOnWagon, double at)
    {
        Account seen = new(WagonMatter, WagonCount)
        {
            Much = remainingOnWagon,
            At = at,
        };
        Knowledge.Learns("player", seen, How.Saw, at);
    }

    /// <summary>
    /// Called at the exact arrival moment in Redgate: whoever currently holds Redgate's storekeeper post witnesses
    /// <paramref name="unloaded"/> sacks accepted into Redgate Granary and sends a signed receipt north.
    /// If the storekeeper post is vacant, no receipt is sent.
    /// </summary>
    internal void OnUnloaded(int convoyId, ulong unloaded, double at, string? driverOrigin)
    {
        long happening = nextHappening++;
        Account receipt = new(DeliveredMatter(convoyId), Delivered)
        {
            Much = unloaded,
            At = at,
            Happening = happening,
        };
        if (driverOrigin is not null)
            Knowledge.Learns(driverOrigin, receipt, How.Saw, at);

        if (getPostHolder(ChaosPeople.RedgateStorekeeperPost) is not string storekeeper) return;

        // Preserve the signature with the report, even if a different person holds
        // the post by the time the message reaches Northbank.
        Learned witnessed = Knowledge.Learns(storekeeper, receipt with { By = storekeeper }, How.Saw, at);
        Knowledge.Hears(ReceiptHolder, storekeeper, witnessed.Account, How.Told, at);

        pendingReceipts.Add(new PendingReceipt(
            ArrivesAt: at + receiptTravelSeconds,
            ObservedAt: at,
            Sacks: unloaded,
            Happening: happening,
            ConvoyId: convoyId));
    }

    // The ledger can settle a post immediately. Knowledge of a death still needs
    // a witness on the same ground, facing the fall with a clear view.
    internal void WitnessDeath(ChaosWorld world, ActorId who, double at, Gaze player)
    {
        if (world.Roster.PresenceOf(who) != Presence.Awake || at < world.Roster.Now) return;
        Standing fallen = world.Roster.StandingOf(who);
        string name = world.Ledger.OriginOf(who).Name;
        var death = new Account($"death-{name}", Died) { Who = name, At = at, Happening = nextHappening++ };
        Vector3 point = fallen.Feet + Vector3.UnitY;
        foreach (ActorId witness in world.Roster.Awake)
        {
            if (witness == who || (witness == world.Player && (world.Clock.Passage is not null || world.Travel.IsActive))) continue;
            Standing one = world.Roster.StandingOf(witness);
            if (one.Fate != Fate.Alive || !world.Together(fallen.Place, one.Place)) continue;
            Gaze gaze = witness == world.Player ? player : new(one.Feet + Vector3.UnitY * 1.55f, Facing.Forward(one.Yaw));
            Vector3 to = point - gaze.Eyes;
            float metres = to.Length();
            if (metres > world.Living.Tuning.WitnessMetres || Vector3.Dot(to, gaze.Forward) < metres * .5f) continue;
            if (world.Walk.Barriers.Stops(Reaching.Look, gaze.Eyes, point)) continue;
            Knowledge.Learns(world.Ledger.OriginOf(witness).Name, death, How.Saw, at);
        }
    }

    internal string TellPlayer(string speaker, double now, string line)
    {
        foreach (Learned seen in Knowledge.Of(speaker, now))
        {
            if (seen.How != How.Saw || seen.Account.What != Died || seen.Account.Who is not string who) continue;
            if (Knowledge.GoesBy("player", seen.Account.Matter, now).Goes is not null) continue;
            if (Knowledge.Hears("player", speaker, seen.Account, How.Told, now) is null) continue;
            return $"{line} \"I saw {resolveName(who)} fall. They died there.\"";
        }
        return line;
    }

    /// <summary>Player asks the active Redgate storekeeper about the granary; player inherits what they know.</summary>
    internal string SpeakAsStorekeeper(
        string speakerOrigin,
        double now,
        RedgateRationStatus rationStatus,
        ulong granaryStock,
        ChaosGrainEconomy? grain = null)
    {
        string speakerName = resolveName(speakerOrigin);
        IReadOnlyList<Learned> all = Knowledge.Of(speakerOrigin, now);
        foreach (Learned one in all)
            if (one.Account.What != Died && !Uniforms.IsDeed(one.Account))
                Knowledge.Hears("player", speakerOrigin, one.Account, How.Told, now);

        Learned? delivered = Knowledge.GoesBy(speakerOrigin, DeliveredMatter(activeConvoyId), now).Goes
            ?? LatestOf(all, Delivered);
        string rationNote = rationStatus switch
        {
            RedgateRationStatus.Starving => $" Redgate is starving ({granaryStock} sacks left in the bin).",
            RedgateRationStatus.Short => $" Rations are short ({granaryStock} sacks left in the bin).",
            _ => "",
        };

        string historyNote = BuildStoreHistoryNote(grain);

        if (delivered is null)
        {
            if (grain is not null && NorthbankDepotSpot is Spot nbSpot)
            {
                // Maren only knows the public daily schedule — never read Northbank's private depot ledger
                // or register her as a firsthand witness (How.Saw) of a remote dispatch.
                double dayStart = Math.Floor(now / ChaosGrainEconomy.DaySeconds) * ChaosGrainEconomy.DaySeconds;
                double scheduledAt = dayStart + grain.Tuning.DispatchTimeOfDaySeconds;
                if (now >= scheduledAt)
                {
                    Account scheduleEstimate = new(ChaosMap.GrainWagonId,
                        $"Scheduled {ChaosKnowingRules.Sacks(grain.Tuning.ScheduledWagonLoad)} usually leaves Northbank at {ChaosKnowingRules.FormatClock(grain.Tuning.DispatchTimeOfDaySeconds)}")
                    {
                        At = scheduledAt,
                        Where = nbSpot,
                        Within = 60f,
                        Sure = Sure.Hardly,
                    };
                    OnWagonReportLearned?.Invoke(speakerOrigin, scheduleEstimate, ScheduleHolder, How.Told, now);
                }
            }
            string scheduleNote = grain is not null
                ? $" The daily grain wagon leaves Northbank at {ChaosKnowingRules.FormatClock(grain.Tuning.DispatchTimeOfDaySeconds)} with {ChaosKnowingRules.Sacks(grain.Tuning.ScheduledWagonLoad)}."
                : "";
            return $"{speakerName}: \"I have no unloading record. There are {ChaosKnowingRules.Sacks(granaryStock)} in the bin.{scheduleNote}{rationNote}{historyNote}\"";
        }

        string when = ChaosKnowingRules.FormatClock(delivered.Account.At);
        string sacks = ChaosKnowingRules.Sacks(delivered.Account.Much);
        const string factorLabel = "the Northbank depot";
        PendingReceipt? nextReceipt = EarliestPendingReceipt();
        string dispatchNote = nextReceipt is not null
            ? $"My signed receipt is on the road north to {factorLabel} (due {ChaosKnowingRules.FormatClock(nextReceipt.ArrivesAt)})."
            : $"My signed receipt should have reached {factorLabel} by now.";
        return $"{speakerName}: \"I saw {sacks} unloaded into Redgate Granary at {when}. {dispatchNote}{rationNote}{historyNote}\"";
    }

    private static string BuildStoreHistoryNote(ChaosGrainEconomy? grain)
    {
        if (grain is null || grain.RationHistory.Count == 0) return "";
        const double eps = 1e-6;
        if (grain.LatestAffectedRation() is RationDayRecord affected)
        {
            string rationClock = ChaosKnowingRules.FormatClock(affected.At);
            bool hasShort = affected.ShortConvoyId.HasValue && affected.ShortDeliveredAt.HasValue;
            bool hasRelief = affected.ReliefConvoyId.HasValue && affected.ReliefDeliveredAt.HasValue;
            bool reliefBeforeRations = hasRelief && affected.ReliefDeliveredAt!.Value <= affected.At + eps;

            if (affected.Missed > 0)
            {
                if (reliefBeforeRations)
                {
                    string shortRef = hasShort
                        ? $"Convoy #{affected.ShortConvoyId!.Value} arrived short ({ChaosKnowingRules.Sacks(affected.ShortSacks)} at {ChaosKnowingRules.FormatClock(affected.ShortDeliveredAt!.Value)}); "
                        : "";
                    return $" {shortRef}relief convoy #{affected.ReliefConvoyId!.Value} ({ChaosKnowingRules.Sacks(affected.ReliefSacks)}) arrived in time at {ChaosKnowingRules.FormatClock(affected.ReliefDeliveredAt!.Value)} before {rationClock} rations, but still left Redgate short by {ChaosKnowingRules.Sacks(affected.Missed)}.";
                }

                string shortLead = hasShort
                    ? $"Convoy #{affected.ShortConvoyId!.Value} arrived short ({ChaosKnowingRules.Sacks(affected.ShortSacks)} at {ChaosKnowingRules.FormatClock(affected.ShortDeliveredAt!.Value)}), leaving Redgate short by {ChaosKnowingRules.Sacks(affected.Missed)} at {rationClock} rations."
                    : $"Redgate fell short by {ChaosKnowingRules.Sacks(affected.Missed)} at {rationClock} rations.";
                string lateRelief = hasRelief
                    ? $" Relief convoy #{affected.ReliefConvoyId!.Value} ({ChaosKnowingRules.Sacks(affected.ReliefSacks)}) arrived at {ChaosKnowingRules.FormatClock(affected.ReliefDeliveredAt!.Value)}, after that evening's rations."
                    : "";
                return $" {shortLead}{lateRelief}";
            }

            if (reliefBeforeRations)
            {
                string shortRef = hasShort
                    ? $"Convoy #{affected.ShortConvoyId!.Value} arrived short ({ChaosKnowingRules.Sacks(affected.ShortSacks)} at {ChaosKnowingRules.FormatClock(affected.ShortDeliveredAt!.Value)}), but "
                    : "";
                return $" {shortRef}relief convoy #{affected.ReliefConvoyId!.Value} ({ChaosKnowingRules.Sacks(affected.ReliefSacks)}) arrived at {ChaosKnowingRules.FormatClock(affected.ReliefDeliveredAt!.Value)} before {rationClock} rations and kept Redgate fed with no shortage.";
            }

            if (hasShort)
            {
                return $" Convoy #{affected.ShortConvoyId!.Value} arrived short ({ChaosKnowingRules.Sacks(affected.ShortSacks)} at {ChaosKnowingRules.FormatClock(affected.ShortDeliveredAt!.Value)}), but Redgate's stock covered {rationClock} rations with no shortage.";
            }
        }
        bool anyShortDelivery = grain.Deliveries.Any(d => d.WasShort);
        return grain.ShortageDays == 0 && !anyShortDelivery
            ? " Deliveries arrived intact and Redgate stayed fed with no shortage."
            : "";
    }

    /// <summary>Player asks the active Northbank factor; they speak strictly from their own knowledge and explain the post's orders.</summary>
    internal string SpeakAsFactor(string speakerOrigin, double now)
    {
        string speakerName = resolveName(speakerOrigin);
        IReadOnlyList<Learned> all = Knowledge.Of(speakerOrigin, now);
        foreach (Learned one in all)
            if (one.Account.What != Died && !Uniforms.IsDeed(one.Account))
                Knowledge.Hears("player", speakerOrigin, one.Account, How.Told, now);

        Learned? sent = Knowledge.GoesBy(speakerOrigin, SentMatter(activeConvoyId), now).Goes ?? LatestOf(all, Dispatched);
        Learned? received = Knowledge.GoesBy(speakerOrigin, DeliveredMatter(activeConvoyId), now).Goes;

        if (sent is not null && NorthbankDepotSpot is Spot nbSpot)
        {
            // Forward the dated Northbank departure dispatch into RoadSightings so the map shows the frozen reported spot & age
            // (saying only what was dispatched, never the wagon's live position or current sacks).
            Account report = new(ChaosMap.GrainWagonId,
                $"{ChaosKnowingRules.Sacks(sent.Account.Much)} left Northbank for Redgate")
            {
                At = sent.Account.At,
                Where = nbSpot,
                Within = 30f,
                Sure = Sure.Certain,
            };
            string? sourceHolder = sent.How == How.Saw ? null : DepotBookHolder;
            OnWagonReportLearned?.Invoke(speakerOrigin, report, sourceHolder, How.Told, now);
        }

        List<string> parts = [];
        if (sent is not null)
            parts.Add($"{ChaosKnowingRules.Sacks(sent.Account.Much)} left for Redgate at {ChaosKnowingRules.FormatClock(sent.Account.At)}.");
        else
            parts.Add("I have no dispatch record.");

        if (received is null)
        {
            parts.Add("I have heard nothing from Redgate since.");
        }
        else
        {
            string source = SourceOf(received);
            parts.Add($"At {ChaosKnowingRules.FormatClock(received.Since)} I read {source} (observed {ChaosKnowingRules.FormatClock(received.Account.At)}): {ChaosKnowingRules.Sacks(received.Account.Much)} unloaded at Redgate.");
        }

        if (decidesAt is double deadline)
        {
            parts.Add($"If I have to act, my deadline is {ChaosKnowingRules.FormatClock(deadline)}.");
        }
        if (orders.Count > 0 && orders[^1].IssuedBy == speakerOrigin)
        {
            BramOrder latest = orders[^1];
            parts.Add($"Order at {ChaosKnowingRules.FormatClock(latest.At)}: {DescribeAction(latest)} — {latest.Why}");
            if (orders.Count > 1 && orders[^2].ConvoyId == latest.ConvoyId && orders[^2].IssuedBy == speakerOrigin)
                parts.Add($"(Earlier at {ChaosKnowingRules.FormatClock(orders[^2].At)}: {DescribeAction(orders[^2])}.)");
        }

        // Report earlier non-steady orders and any dispatched relief strictly from this factor's own orders and received receipts.
        BramOrder? notableOrder = null;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            BramOrder o = orders[i];
            if (o.Action != BramAction.HoldSteady && (o.IssuedBy == speakerOrigin || depotBookIntact))
            {
                notableOrder = o;
                break;
            }
        }
        if (notableOrder is not null && (orders.Count == 0 || notableOrder.ConvoyId != orders[^1].ConvoyId || orders[^1].IssuedBy != speakerOrigin))
        {
            parts.Add($"Earlier on convoy #{notableOrder.ConvoyId} ({ChaosKnowingRules.FormatClock(notableOrder.At)}): {DescribeAction(notableOrder)} — {notableOrder.Why}");
            for (int i = orders.Count - 1; i >= 0; i--)
            {
                BramOrder prior = orders[i];
                if (prior.ConvoyId == notableOrder.ConvoyId && prior != notableOrder && !prior.IsFollowUp)
                {
                    parts.Add($"(Before that at {ChaosKnowingRules.FormatClock(prior.At)}: {DescribeAction(prior)}.)");
                    break;
                }
            }
        }

        if (replacementDispatches.Count > 0)
        {
            ReplacementDispatchNote rep = replacementDispatches[^1];
            if (rep.IssuedBy == speakerOrigin || depotBookIntact)
            {
                Learned? repReceived = Knowledge.GoesBy(speakerOrigin, DeliveredMatter(rep.ReplacementConvoyId), now).Goes;
                if (repReceived is not null)
                {
                    parts.Add($"Relief convoy #{rep.ReplacementConvoyId} ({ChaosKnowingRules.Sacks(rep.Sacks)} sent {ChaosKnowingRules.FormatClock(rep.DispatchedAt)}) was confirmed by {SourceOf(repReceived)} (read {ChaosKnowingRules.FormatClock(repReceived.Since)}): {ChaosKnowingRules.Sacks(repReceived.Account.Much)} unloaded at {ChaosKnowingRules.FormatClock(repReceived.Account.At)}.");
                }
                else
                {
                    parts.Add($"Relief convoy #{rep.ReplacementConvoyId} ({ChaosKnowingRules.Sacks(rep.Sacks)} sent {ChaosKnowingRules.FormatClock(rep.DispatchedAt)}) is still awaiting Redgate's signed receipt.");
                }
            }
        }

        Learned? witnessedTheft = LatestTheftDeed(all);
        if (witnessedTheft is not null)
        {
            string thief = Knowledge.Rules.Name(witnessedTheft.Account.By ?? "someone");
            string stolenAt = ChaosKnowingRules.FormatClock(witnessedTheft.Account.At);
            if (witnessedTheft.From is string witness)
                parts.Add($"{Knowledge.Rules.Name(witness)} came back and told me at {ChaosKnowingRules.FormatClock(witnessedTheft.Since)} that they saw {thief} steal from the grain wagon at {stolenAt}.");
            else
                parts.Add($"I saw {thief} steal from the grain wagon at {stolenAt}.");
        }

        return $"{speakerName}: \"{string.Join(" ", parts)}\"";
    }

    /// <summary>Short, non-spoiling line for the player HUD reflecting only what the player has seen or been told.</summary>
    internal string PlayerKnowledgeSummary(double now, bool wagonInSight)
    {
        if (wagonInSight) return "Grain wagon in sight";
        IReadOnlyList<Learned> all = Knowledge.Of("player", now);
        if (all.Count == 0) return "No word on the grain convoy";
        Learned latest = all[^1];
        string from = latest.From is null ? "saw" : $"heard from {Knowledge.Rules.Name(latest.From)}";
        return $"You {from} ({ChaosKnowingRules.FormatClock(latest.Account.At)}): {Knowledge.Rules.Say(latest.Account)}";
    }

    /// <summary>Human-readable developer readout of what one holder currently knows (plus Bram's recorded orders).</summary>
    internal string DescribeHolder(string holder, double now)
    {
        IReadOnlyList<Learned> all = Knowledge.Of(holder, now);
        List<string> lines = [];
        if (all.Count == 0)
        {
            lines.Add($"{Knowledge.Rules.Name(holder)} knows nothing yet.");
        }
        else
        {
            foreach (Learned one in all)
            {
                string via = one.From is null ? one.How.ToString().ToLowerInvariant() : $"{one.How.ToString().ToLowerInvariant()} from {Knowledge.Rules.Name(one.From)}";
                lines.Add($"[{ChaosKnowingRules.FormatClock(one.Since)}] {Knowledge.Rules.Say(one.Account)} (at {ChaosKnowingRules.FormatClock(one.Account.At)}, {via}, {one.Account.Sure})");
            }
        }
        string? activeFactor = getPostHolder(ChaosPeople.NorthbankFactorPost);
        if (holder.Equals(activeFactor, StringComparison.OrdinalIgnoreCase) && decidesAt is double due)
            lines.Add($"Next decision deadline: {ChaosKnowingRules.FormatClock(due)}.");
        foreach (BramOrder o in orders)
            if (holder.Equals(o.IssuedBy, StringComparison.OrdinalIgnoreCase))
                lines.Add($"Order #{o.ConvoyId}{(o.IsFollowUp ? " (follow-up)" : "")} at {ChaosKnowingRules.FormatClock(o.At)}: {DescribeAction(o)} — {o.Why}");
        return string.Join("\n", lines);
    }

    /// <summary>Traces every convoy happening forward across all holders via <see cref="Knowledge.Follow"/>.</summary>
    internal string DescribeTrace(double now)
    {
        long[] happenings = [.. Knowledge.Holders
            .SelectMany(h => Knowledge.Of(h, now))
            .Where(l => l.Account.Happening is not null)
            .Select(l => l.Account.Happening!.Value)
            .Distinct()
            .Order()];
        if (happenings.Length == 0) return "No happenings recorded yet.";

        List<string> lines = [];
        foreach (long h in happenings)
        {
            foreach (Followed f in Knowledge.Follow(h, now))
            {
                string indent = new(' ', f.Deep * 2);
                string via = f.Learned.From is null ? f.Learned.How.ToString().ToLowerInvariant() : $"{f.Learned.How.ToString().ToLowerInvariant()} from {Knowledge.Rules.Name(f.Learned.From)}";
                lines.Add($"{indent}{Knowledge.Rules.Name(f.Holder)} [{ChaosKnowingRules.FormatClock(f.Learned.Since)}]: {Knowledge.Rules.Say(f.Learned.Account)} (at {ChaosKnowingRules.FormatClock(f.Learned.Account.At)}, {via})");
            }
        }
        return string.Join("\n", lines);
    }

    internal ReportsSave Save(double now) => new(
        Knowledge.Read(now),
        EarliestPendingReceipt(),
        decidesAt,
        receiptTravelSeconds,
        [.. orders],
        nextHappening,
        activeConvoyId,
        decisionDeadlineOffsetSeconds,
        depotBookIntact,
        [.. unreadDeskReceipts],
        pendingReceipts.Count > 0 ? [.. pendingReceipts] : null,
        replacementDispatches.Count > 0 ? [.. replacementDispatches] : null);

    private PendingReceipt? EarliestPendingReceipt()
    {
        if (pendingReceipts.Count == 0) return null;
        PendingReceipt best = pendingReceipts[0];
        for (int i = 1; i < pendingReceipts.Count; i++)
            if (pendingReceipts[i].ArrivesAt < best.ArrivesAt
                || (pendingReceipts[i].ArrivesAt == best.ArrivesAt && pendingReceipts[i].ConvoyId < best.ConvoyId))
                best = pendingReceipts[i];
        return best;
    }

    private void DeliverReceipt(double at)
    {
        if (pendingReceipts.Count == 0) return;
        const double eps = 1e-6;
        List<PendingReceipt> due = [];
        for (int i = pendingReceipts.Count - 1; i >= 0; i--)
        {
            if (pendingReceipts[i].ArrivesAt <= at + eps)
            {
                due.Add(pendingReceipts[i]);
                pendingReceipts.RemoveAt(i);
            }
        }
        if (due.Count == 0) return;
        due.Sort(static (a, b) =>
        {
            int cmp = a.ArrivesAt.CompareTo(b.ArrivesAt);
            return cmp != 0 ? cmp : a.ConvoyId.CompareTo(b.ConvoyId);
        });

        string? factor = getPostHolder(ChaosPeople.NorthbankFactorPost);
        foreach (PendingReceipt arriving in due)
        {
            if (factor is null)
            {
                if (!unreadDeskReceipts.Contains(arriving.ConvoyId))
                    unreadDeskReceipts.Add(arriving.ConvoyId);
                continue;
            }

            ReadReceiptIntoFactor(factor, arriving.ConvoyId, at);

            // If the factor already issued a deadline order for this convoy before the late receipt arrived,
            // keep the first order in the record and add a follow-up order reflecting the new information.
            if (orders.Exists(o => o.ConvoyId == arriving.ConvoyId && !o.IsFollowUp))
            {
                BramOrder followUp = MakeOrder(factor, arriving.ConvoyId, at, isFollowUp: true);
                orders.Add(followUp with { IssuedBy = factor });
                if (followUp.Action == BramAction.SendReplacement && followUp.ReplacementSacks > 0)
                    onReplacementOrdered?.Invoke(followUp.ReplacementSacks, at);
            }
        }
    }

    private void ReadReceiptIntoFactor(string factor, int convoyId, double at)
    {
        string matter = DeliveredMatter(convoyId);
        foreach (Learned written in Knowledge.Of(ReceiptHolder, at))
            if (written.Account.Matter == matter)
            {
                Learned? read = Knowledge.Hears(factor, ReceiptHolder, written.Account, How.Read, at);
                if (read is not null && depotBookIntact)
                    Knowledge.Hears(DepotBookHolder, factor, read.Account, How.Told, at);
            }
    }

    private void DecideAtDeadline(double at)
    {
        decidesAt = null;
        if (getPostHolder(ChaosPeople.NorthbankFactorPost) is not string factor) return;

        BramOrder order = MakeOrder(factor, activeConvoyId, at, isFollowUp: false);
        orders.Add(order with { IssuedBy = factor });
        if (order.Action == BramAction.SendReplacement && order.ReplacementSacks > 0)
            onReplacementOrdered?.Invoke(order.ReplacementSacks, at);
    }

    private string SourceOf(Learned delivery) => delivery.From switch
    {
        ReceiptHolder when delivery.Account.By is string signer => $"{Knowledge.Rules.Name(signer)}'s signed receipt",
        string source => Knowledge.Rules.Name(source),
        _ => "a direct report",
    };

    private BramOrder MakeOrder(string factor, int convoyId, double at, bool isFollowUp)
    {
        Learned? sent = Knowledge.GoesBy(factor, SentMatter(convoyId), at).Goes;
        Learned? delivery = Knowledge.GoesBy(factor, DeliveredMatter(convoyId), at).Goes;

        if (sent is null)
        {
            return delivery is null
                ? new BramOrder(
                    At: at,
                    Action: BramAction.SendInquiry,
                    ReplacementSacks: 0,
                    Why: $"I have no record of what was dispatched and have heard nothing from Redgate by {ChaosKnowingRules.FormatClock(at)}; sending a rider to inquire.",
                    IsFollowUp: isFollowUp,
                    ConvoyId: convoyId)
                : new BramOrder(
                    At: at,
                    Action: BramAction.HoldSteady,
                    ReplacementSacks: 0,
                    Why: $"{SourceOf(delivery)} reports {ChaosKnowingRules.Sacks(delivery.Account.Much)} unloaded at {ChaosKnowingRules.FormatClock(delivery.Account.At)}, but I have no dispatch record to compare it against.",
                    IsFollowUp: isFollowUp,
                    ConvoyId: convoyId);
        }

        ulong sentSacks = (ulong)Math.Max(0, Math.Round(sent.Account.Much ?? 0));
        string sentAt = ChaosKnowingRules.FormatClock(sent.Account.At);

        if (delivery is null)
        {
            return new BramOrder(
                At: at,
                Action: BramAction.SendInquiry,
                ReplacementSacks: 0,
                Why: $"{ChaosKnowingRules.Sacks(sentSacks)} left at {sentAt} and I have heard nothing from Redgate by {ChaosKnowingRules.FormatClock(at)}; sending a rider to inquire.",
                IsFollowUp: isFollowUp,
                ConvoyId: convoyId);
        }

        ulong receivedSacks = (ulong)Math.Max(0, Math.Round(delivery.Account.Much ?? 0));
        string obsAt = ChaosKnowingRules.FormatClock(delivery.Account.At);
        string readAt = ChaosKnowingRules.FormatClock(delivery.Since);
        string from = SourceOf(delivery);

        if (receivedSacks >= sentSacks)
        {
            string prefix = isFollowUp ? $"Late word amends my earlier inquiry: {from}" : $"{from}";
            return new BramOrder(
                At: at,
                Action: BramAction.HoldSteady,
                ReplacementSacks: 0,
                Why: $"{prefix} (observed {obsAt}, read {readAt}) confirmed {ChaosKnowingRules.Sacks(receivedSacks)} of {ChaosKnowingRules.Sacks(sentSacks)} unloaded at Redgate; no spare wagon needed.",
                IsFollowUp: isFollowUp,
                ConvoyId: convoyId);
        }

        ulong shortfall = sentSacks - receivedSacks;
        string followNote = isFollowUp ? " (amending my earlier inquiry)" : "";
        return new BramOrder(
            At: at,
            Action: BramAction.SendReplacement,
            ReplacementSacks: shortfall,
            Why: $"{ChaosKnowingRules.Sacks(sentSacks)} left at {sentAt}, and {from} (observed {obsAt}, read {readAt}) reports {ChaosKnowingRules.Sacks(receivedSacks)} unloaded — a shortfall of {ChaosKnowingRules.Sacks(shortfall)} with no culprit named; ordering {ChaosKnowingRules.Sacks(shortfall)} replacement{followNote}.",
            IsFollowUp: isFollowUp,
            ConvoyId: convoyId);
    }

    private static Learned? LatestOf(IReadOnlyList<Learned> all, string what)
    {
        Learned? best = null;
        foreach (Learned one in all)
            if (one.Account.What == what && (best is null || one.Account.At >= best.Account.At))
                best = one;
        return best;
    }

    private static Learned? LatestTheftDeed(IReadOnlyList<Learned> all)
    {
        Learned? best = null;
        foreach (Learned one in all)
            if (ChaosUniformRules.IsTheftDeed(one.Account) && (best is null || one.Since >= best.Since))
                best = one;
        return best;
    }

    private static string DescribeAction(BramOrder order) => order.Action switch
    {
        BramAction.HoldSteady => "hold steady (no spare wagon)",
        BramAction.SendReplacement => $"order {ChaosKnowingRules.Sacks(order.ReplacementSacks)} replacement grain",
        BramAction.SendInquiry => "dispatch a rider to inquire along the road",
        _ => order.Action.ToString(),
    };
}
