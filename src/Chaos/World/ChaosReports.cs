using System.Globalization;
using RustyWorlds.Noticing;
using RustyWorlds.Time;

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
    int ConvoyId = 1);

/// <summary>A signed unloading receipt currently travelling north from Redgate to Northbank.</summary>
internal sealed record PendingReceipt(
    double ArrivesAt,
    double ObservedAt,
    ulong Sacks,
    long Happening,
    int ConvoyId = 1);

/// <summary>Tunable timing parameters for Maren's receipt dispatch and Bram's decision deadline.</summary>
internal readonly record struct BramSchedule(
    double ReceiptTravelSeconds = ChaosReports.DefaultReceiptTravelSeconds,
    double DecisionDeadlineOffsetSeconds = ChaosReports.DefaultDecisionDeadlineOffsetSeconds);

/// <summary>Serializable snapshot of what people know, any receipt in transit, and Bram's recorded orders.</summary>
internal sealed record ReportsSave(
    KnowledgeState Knows,
    PendingReceipt? PendingReceipt,
    double? DecidesAt,
    double ReceiptTravelSeconds,
    IReadOnlyList<BramOrder> Orders,
    long NextHappening,
    int ActiveConvoyId = 1,
    double DecisionDeadlineOffsetSeconds = ChaosReports.DefaultDecisionDeadlineOffsetSeconds);

/// <summary>Memory, trust, and formatting rules for Chaos's knowledge ledger.</summary>
internal sealed class ChaosKnowingRules : IKnowingRules
{
    private const double MonthSeconds = 30 * 24 * 60 * 60;

    public double Lasts(string holder, Learned learned) =>
        holder == ChaosReports.ReceiptHolder ? double.PositiveInfinity : MonthSeconds;

    public Sure Trusts(string holder, string from, Account account, How how) =>
        how == How.Read || holder == ChaosReports.ReceiptHolder || account.Sure == Sure.Hardly
            ? account.Sure
            : account.Sure - 1;

    public string Name(string id) => id switch
    {
        "player" => "you",
        ChaosReports.ReceiptHolder => "Maren's signed receipt",
        _ => ChaosPeople.DisplayName(id),
    };

    public string Time(double at) => FormatClock(at);

    public string Say(Account account) => account.What switch
    {
        ChaosReports.Dispatched => $"{Sacks(account.Much)} left Northbank for Redgate",
        ChaosReports.Delivered => $"{Sacks(account.Much)} unloaded into Redgate Granary",
        ChaosReports.WagonCount => $"{Sacks(account.Much)} on the grain wagon",
        _ => $"{account.Matter}: {account.What}",
    };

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
    /// <summary>Default 5-minute courier ride for Maren's signed receipt across the 1.2 km valley road.</summary>
    internal const double DefaultReceiptTravelSeconds = 300;

    /// <summary>Default decision deadline: 22 minutes after convoy departure (12:22:00 for a 12:00:00 start).</summary>
    internal const double DefaultDecisionDeadlineOffsetSeconds = 1320;

    internal const string Dispatched = "dispatched";
    internal const string Delivered = "delivered";
    internal const string WagonCount = "on-wagon";
    internal const string WagonMatter = "grain-wagon";
    internal const string ReceiptHolder = "redgate-receipt";

    private readonly List<BramOrder> orders = [];
    private readonly Func<string, bool> isAlive;
    private readonly Action<ulong, double>? onReplacementOrdered;
    private PendingReceipt? pendingReceipt;
    private double? decidesAt;
    private readonly double receiptTravelSeconds;
    private readonly double decisionDeadlineOffsetSeconds;
    private int activeConvoyId;
    private long nextHappening;

    internal ChaosReports(
        ReportsSave? saved,
        double startClock,
        double pace,
        BramSchedule schedule = default,
        Func<string, bool>? isAlive = null,
        Action<ulong, double>? onReplacementOrdered = null)
    {
        this.isAlive = isAlive ?? (_ => true);
        this.onReplacementOrdered = onReplacementOrdered;
        double travel = schedule.ReceiptTravelSeconds > 0 ? schedule.ReceiptTravelSeconds : DefaultReceiptTravelSeconds;
        double deadlineOffset = schedule.DecisionDeadlineOffsetSeconds > 0 ? schedule.DecisionDeadlineOffsetSeconds : DefaultDecisionDeadlineOffsetSeconds;
        receiptTravelSeconds = saved?.ReceiptTravelSeconds ?? (travel * pace);
        decisionDeadlineOffsetSeconds = saved?.DecisionDeadlineOffsetSeconds > 0 ? saved.DecisionDeadlineOffsetSeconds : (deadlineOffset * pace);

        if (saved is not null)
        {
            Knowledge.Restore(saved.Knows);
            pendingReceipt = saved.PendingReceipt;
            decidesAt = saved.DecidesAt;
            orders.AddRange(saved.Orders);
            nextHappening = saved.NextHappening;
            activeConvoyId = saved.ActiveConvoyId;
        }
        else
        {
            decidesAt = startClock + decisionDeadlineOffsetSeconds;
            activeConvoyId = 1;
            nextHappening = 1;
        }
    }

    internal Knowledge Knowledge { get; } = new(new ChaosKnowingRules());
    internal PendingReceipt? PendingReceipt => pendingReceipt;
    internal double? DecidesAt => decidesAt;
    internal int ActiveConvoyId => activeConvoyId;
    internal IReadOnlyList<BramOrder> Orders => orders;
    internal BramOrder? FirstOrder => orders.Count > 0 ? orders[0] : null;
    internal BramOrder? LatestOrder => orders.Count > 0 ? orders[^1] : null;

    internal static string SentMatter(int convoyId) => FormattableString.Invariant($"convoy:{convoyId}:sent");
    internal static string DeliveredMatter(int convoyId) => FormattableString.Invariant($"convoy:{convoyId}:delivered");

    /// <summary>Clock line delivering Maren's signed receipt to Factor Bram in Northbank.</summary>
    internal Timed ReceiptLine => new Due("redgate-receipt", () => pendingReceipt?.ArrivesAt, DeliverReceipt);

    /// <summary>Clock line firing Factor Bram's decision deadline for the active convoy.</summary>
    internal Timed DecisionLine => new Due("bram-decision", () => decidesAt, DecideAtDeadline);

    /// <summary>Records Bram dispatching a grain convoy (scheduled or replacement) from Northbank.</summary>
    internal void OnDispatched(int convoyId, ulong sacks, double at)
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
        if (isAlive("bram"))
            Knowledge.Learns("bram", sent, How.Saw, at);
        if (isAlive("carter"))
            Knowledge.Learns("carter", sent, How.Saw, at);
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
    /// Called at the exact arrival moment in Redgate: if Maren is alive, she witnesses <paramref name="unloaded"/> sacks
    /// actually accepted into Redgate Granary and sends a signed receipt north to Bram.
    /// </summary>
    internal void OnUnloaded(int convoyId, ulong unloaded, double at, bool carterAlive)
    {
        long happening = nextHappening++;
        Account receipt = new(DeliveredMatter(convoyId), Delivered)
        {
            Much = unloaded,
            At = at,
            Happening = happening,
        };
        if (carterAlive)
            Knowledge.Learns("carter", receipt, How.Saw, at);

        if (!isAlive("maren")) return;

        Learned marenLearned = Knowledge.Learns("maren", receipt, How.Saw, at);
        Knowledge.Hears(ReceiptHolder, "maren", marenLearned.Account, How.Told, at);

        pendingReceipt = new PendingReceipt(
            ArrivesAt: at + receiptTravelSeconds,
            ObservedAt: at,
            Sacks: unloaded,
            Happening: happening,
            ConvoyId: convoyId);
    }

    /// <summary>Player asks Maren about the granary; player inherits what Maren knows.</summary>
    internal string SpeakAsMaren(double now, RedgateRationStatus rationStatus, ulong granaryStock)
    {
        IReadOnlyList<Learned> all = Knowledge.Of("maren", now);
        foreach (Learned one in all)
            Knowledge.Hears("player", "maren", one.Account, How.Told, now);

        Learned? delivered = Knowledge.GoesBy("maren", DeliveredMatter(activeConvoyId), now).Goes
            ?? LatestOf(all, Delivered);
        string rationNote = rationStatus switch
        {
            RedgateRationStatus.Starving => $" Redgate is starving ({granaryStock} sacks left in the bin).",
            RedgateRationStatus.Short => $" Rations are short ({granaryStock} sacks left in the bin).",
            _ => "",
        };

        if (delivered is null)
            return $"Maren: \"The granary bin is empty. Northbank's grain convoy has not reached us yet.{rationNote}\"";

        string when = ChaosKnowingRules.FormatClock(delivered.Account.At);
        string sacks = ChaosKnowingRules.Sacks(delivered.Account.Much);
        string dispatchNote = pendingReceipt is not null
            ? $"My signed receipt is on the road north to Factor Bram (due {ChaosKnowingRules.FormatClock(pendingReceipt.ArrivesAt)})."
            : "My signed receipt should have reached Factor Bram by now.";
        return $"Maren: \"I saw {sacks} unloaded into Redgate Granary at {when}. {dispatchNote}{rationNote}\"";
    }

    /// <summary>Player asks Factor Bram; Bram speaks strictly from what he knows and explains his orders.</summary>
    internal string SpeakAsBram(double now)
    {
        IReadOnlyList<Learned> all = Knowledge.Of("bram", now);
        foreach (Learned one in all)
            Knowledge.Hears("player", "bram", one.Account, How.Told, now);

        Learned? sent = Knowledge.GoesBy("bram", SentMatter(activeConvoyId), now).Goes ?? LatestOf(all, Dispatched);
        Learned? received = Knowledge.GoesBy("bram", DeliveredMatter(activeConvoyId), now).Goes;

        List<string> parts = [];
        if (sent is not null)
            parts.Add($"I sent {ChaosKnowingRules.Sacks(sent.Account.Much)} for Redgate at {ChaosKnowingRules.FormatClock(sent.Account.At)}.");
        else
            parts.Add("No consignment has left Northbank yet.");

        if (received is null)
        {
            parts.Add("I have heard nothing from Redgate since.");
        }
        else
        {
            string source = received.From is null ? "myself" : Knowledge.Rules.Name(received.From);
            parts.Add($"At {ChaosKnowingRules.FormatClock(received.Since)} I read {source} (observed {ChaosKnowingRules.FormatClock(received.Account.At)}): {ChaosKnowingRules.Sacks(received.Account.Much)} unloaded at Redgate.");
        }

        if (orders.Count == 0 && decidesAt is double deadline)
        {
            parts.Add($"If I have to act, my deadline is {ChaosKnowingRules.FormatClock(deadline)}.");
        }
        else if (orders.Count > 0)
        {
            BramOrder latest = orders[^1];
            parts.Add($"Order at {ChaosKnowingRules.FormatClock(latest.At)}: {DescribeAction(latest)} — {latest.Why}");
            if (orders.Count > 1 && orders[^2].ConvoyId == latest.ConvoyId)
                parts.Add($"(Earlier at {ChaosKnowingRules.FormatClock(orders[^2].At)}: {DescribeAction(orders[^2])}.)");
        }

        return $"Factor Bram: \"{string.Join(" ", parts)}\"";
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
        if (holder.Equals("bram", StringComparison.OrdinalIgnoreCase))
        {
            if (orders.Count == 0)
                lines.Add(decidesAt is double d ? $"Next decision deadline: {ChaosKnowingRules.FormatClock(d)}." : "No pending decision.");
            else
                foreach (BramOrder o in orders)
                    lines.Add($"Order #{o.ConvoyId}{(o.IsFollowUp ? " (follow-up)" : "")} at {ChaosKnowingRules.FormatClock(o.At)}: {DescribeAction(o)} — {o.Why}");
        }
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
        if (happenings.Length == 0) return "No convoy happenings recorded yet.";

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
        pendingReceipt,
        decidesAt,
        receiptTravelSeconds,
        [.. orders],
        nextHappening,
        activeConvoyId,
        decisionDeadlineOffsetSeconds);

    private void DeliverReceipt(double at)
    {
        if (pendingReceipt is not PendingReceipt arriving) return;
        pendingReceipt = null;
        if (!isAlive("bram")) return;

        string matter = DeliveredMatter(arriving.ConvoyId);
        foreach (Learned written in Knowledge.Of(ReceiptHolder, at))
            if (written.Account.Matter == matter)
                Knowledge.Hears("bram", ReceiptHolder, written.Account, How.Read, at);

        // If Bram already issued his deadline order for this convoy before the late receipt arrived,
        // keep the first order in the record and add a follow-up order reflecting the new information.
        if (orders.Exists(o => o.ConvoyId == arriving.ConvoyId && !o.IsFollowUp))
        {
            BramOrder followUp = MakeOrder(arriving.ConvoyId, at, isFollowUp: true);
            orders.Add(followUp);
            if (followUp.Action == BramAction.SendReplacement && followUp.ReplacementSacks > 0)
                onReplacementOrdered?.Invoke(followUp.ReplacementSacks, at);
        }
    }

    private void DecideAtDeadline(double at)
    {
        decidesAt = null;
        if (!isAlive("bram")) return;

        BramOrder order = MakeOrder(activeConvoyId, at, isFollowUp: false);
        orders.Add(order);
        if (order.Action == BramAction.SendReplacement && order.ReplacementSacks > 0)
            onReplacementOrdered?.Invoke(order.ReplacementSacks, at);
    }

    private BramOrder MakeOrder(int convoyId, double at, bool isFollowUp)
    {
        Learned? sent = Knowledge.GoesBy("bram", SentMatter(convoyId), at).Goes;
        Learned? delivery = Knowledge.GoesBy("bram", DeliveredMatter(convoyId), at).Goes;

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
                    Why: $"Maren's signed receipt reports {ChaosKnowingRules.Sacks(delivery.Account.Much)} unloaded at {ChaosKnowingRules.FormatClock(delivery.Account.At)}, but I have no dispatch record to compare it against.",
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
                Why: $"I sent {ChaosKnowingRules.Sacks(sentSacks)} at {sentAt} and have heard nothing from Redgate by {ChaosKnowingRules.FormatClock(at)}; sending a rider to inquire.",
                IsFollowUp: isFollowUp,
                ConvoyId: convoyId);
        }

        ulong receivedSacks = (ulong)Math.Max(0, Math.Round(delivery.Account.Much ?? 0));
        string obsAt = ChaosKnowingRules.FormatClock(delivery.Account.At);
        string readAt = ChaosKnowingRules.FormatClock(delivery.Since);
        string from = delivery.From is null ? "direct report" : Knowledge.Rules.Name(delivery.From);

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
            Why: $"I sent {ChaosKnowingRules.Sacks(sentSacks)} at {sentAt}, and {from} (observed {obsAt}, read {readAt}) reports {ChaosKnowingRules.Sacks(receivedSacks)} unloaded — a shortfall of {ChaosKnowingRules.Sacks(shortfall)} with no culprit named; ordering {ChaosKnowingRules.Sacks(shortfall)} replacement{followNote}.",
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

    private static string DescribeAction(BramOrder order) => order.Action switch
    {
        BramAction.HoldSteady => "hold steady (no spare wagon)",
        BramAction.SendReplacement => $"order {ChaosKnowingRules.Sacks(order.ReplacementSacks)} replacement grain",
        BramAction.SendInquiry => "dispatch a rider to inquire along the road",
        _ => order.Action.ToString(),
    };
}
