using System.Globalization;
using System.Numerics;
using Chaos.Residents;
using Chaos.Saving;
using Chaos.Towns;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Central role/seat succession tuning for Northbank and Redgate. Keeps post priority (food before watch),
/// handover delay, and preferred deputies in one place alongside <see cref="ChaosGrainTuning"/>.
/// </summary>
internal sealed record ChaosPostTuning(
    double HandoverDelaySeconds = 2 * 3600);

/// <summary>Serializable vacancy timers and human-readable assignment reasons for <see cref="ChaosPeople"/>.</summary>
internal sealed record PostsSave(
    IReadOnlyDictionary<string, double> VacantSince,
    IReadOnlyDictionary<string, string> Reasons,
    IReadOnlyList<string>? Exhausted = null);

/// <summary>
/// Residents of Redgate, the Watchhouse, and Northbank: their stable identities, posts/roles with
/// principled succession criteria, patrol routes, dialogue lines, and box-figure rendering.
/// </summary>
internal sealed class ChaosPeople : IPostRules
{
    // Founded in strict priority order: food/supply before watch so Posts.Review fills vital posts first.
    internal const string NorthbankFactorPost = "northbank.factor";
    internal const string RedgateStorekeeperPost = "redgate.storekeeper";
    internal const string ValleyCarterPost = "valley.carter";
    internal const string ValleyEscortPost = "valley.escort";
    internal const string RedgateWatchPost = "redgate.watch";

    internal static readonly string[] PostPriority =
    [
        NorthbankFactorPost,
        RedgateStorekeeperPost,
        ValleyCarterPost,
        ValleyEscortPost,
        RedgateWatchPost,
    ];

    internal static readonly BodySize PersonSize = new(.3f, 1.8f);
    internal static readonly Verb SpeakVerb = new("speak", "Speaks with them.");
    internal static readonly Verb HelpUpVerb = new("help-up", "Helps them back up.");

    internal static readonly ActorOrigin
        MercerOrigin = ActorOrigin.Seeded(ChaosMap.Redgate, "mercer"),
        MarenOrigin = ActorOrigin.Seeded(ChaosMap.Granary, "maren"),
        HaleOrigin = ActorOrigin.Seeded(ChaosMap.Watchhouse, "hale"),
        BramOrigin = ActorOrigin.Seeded(ChaosMap.Northbank, "bram"),
        OsricOrigin = ActorOrigin.Seeded(ChaosMap.Northbank, "osric");

    internal static readonly Placing[] RedgateLiving =
    [
        new(MercerOrigin, new(ChaosMap.Redgate, new(-12, 0, 5.5f), MathF.PI / 2), ChaosMap.Redgate),
        new(MarenOrigin, new(ChaosMap.Granary, new(10.5f, 0, -4), -MathF.PI / 2), ChaosMap.Granary),
    ];

    internal static readonly Placing[] WatchhouseLiving =
    [
        new(HaleOrigin, new(ChaosMap.Watchhouse, ChaosMap.WatchhouseOffset + new Vector3(4.2f, 0, 4.2f), 0), ChaosMap.Watchhouse),
    ];

    internal static readonly Placing[] NorthbankLiving =
    [
        new(BramOrigin, new(ChaosMap.Northbank, new(-3, 0, 2), MathF.PI), ChaosMap.Northbank),
        new(OsricOrigin, new(ChaosMap.Northbank, new(2.5f, 0, -4), MathF.PI / 2), ChaosMap.Northbank),
    ];

    private sealed record PostSpec(
        string Id,
        string Title,
        ActorOrigin Usual,
        string Settlement,
        Vector3 WorkplaceValley,
        bool Travelling,
        string[] Deputies);

    private static readonly PostSpec[] Specs =
    [
        new(NorthbankFactorPost, "Northbank factor", BramOrigin, ChaosMap.Northbank, Vector3.Zero, Travelling: false, Deputies: ["osric"]),
        new(RedgateStorekeeperPost, "Redgate storekeeper", MarenOrigin, ChaosMap.Redgate, new(10.5f, 0, -4), Travelling: false, Deputies: ["hale", "mercer"]),
        new(ValleyCarterPost, "wagon driver", ChaosConvoy.CarterOrigin, ChaosMap.Northbank, Vector3.Zero, Travelling: true, Deputies: ["osric", "escort-1"]),
        new(ValleyEscortPost, "wagon escort", ChaosConvoy.EscortOrigin, ChaosMap.Northbank, Vector3.Zero, Travelling: true, Deputies: ["osric"]),
        new(RedgateWatchPost, "Redgate watch", MercerOrigin, ChaosMap.Redgate, new(-12, 0, 5.5f), Travelling: false, Deputies: ["hale", "maren"]),
    ];

    private static readonly Dictionary<string, PostSpec> SpecById = Specs.ToDictionary(s => s.Id, StringComparer.Ordinal);

    // Deterministic tie-break order across the full resident pool.
    private static readonly ActorOrigin[] CandidatePool =
    [
        BramOrigin,
        OsricOrigin,
        MarenOrigin,
        HaleOrigin,
        MercerOrigin,
        ChaosConvoy.CarterOrigin,
        ChaosConvoy.EscortOrigin,
    ];

    internal static bool CanHoldPost(ActorOrigin origin) => Array.IndexOf(CandidatePool, origin) >= 0;

    private static readonly Color
        CrownBlue = new(.20f, .28f, .48f, 1),
        GuildGreen = new(.22f, .42f, .28f, 1),
        GuildTan = new(.48f, .42f, .28f, 1),
        WatchSlate = new(.28f, .31f, .36f, 1),
        MillerOchre = new(.68f, .54f, .32f, 1),
        Skin = new(.82f, .65f, .50f, 1),
        Brass = new(.78f, .64f, .26f, 1);

    private readonly ChaosValleyLayout layout;
    private readonly Ledger ledger;
    private readonly Roster roster;
    private readonly ChaosGround ground;
    private readonly ChaosPostTuning tuning;
    private readonly double pace;
    private readonly Func<ActorId, bool> isOnRoad;
    private readonly Action<string, ActorId?, ActorId?, double>? onPostChanged;
    private readonly Func<string, string> resolveName;
    private readonly Patrol[] patrols;
    private readonly Dictionary<string, ActorOrigin> assigned = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> vacantSince = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> reasons = new(StringComparer.Ordinal);
    private readonly HashSet<string> exhausted = new(StringComparer.Ordinal);
    private double reviewNow;

    internal ChaosPeople(
        ChaosValleyLayout layout,
        Ledger ledger,
        Roster roster,
        ChaosGround ground,
        ActorId player,
        double pace,
        Func<ActorId, bool> isOnRoad,
        Action<string, ActorId?, ActorId?, double>? onPostChanged = null,
        ChaosPostTuning? postTuning = null,
        Func<string, string>? resolveName = null)
    {
        (this.layout, this.ledger, this.roster, this.ground, Player, this.pace, this.isOnRoad, this.onPostChanged) =
            (layout, ledger, roster, ground, player, pace, isOnRoad, onPostChanged);
        this.resolveName = resolveName ?? DisplayName;
        tuning = postTuning ?? new ChaosPostTuning();

        Mercer = ledger.Know(MercerOrigin);
        Maren = ledger.Know(MarenOrigin);
        Hale = ledger.Know(HaleOrigin);
        Bram = ledger.Know(BramOrigin);
        Osric = ledger.Know(OsricOrigin);
        Carter = ledger.Know(ChaosConvoy.CarterOrigin);
        Escort = ledger.Know(ChaosConvoy.EscortOrigin);

        Posts = new Posts(ledger, this);
        foreach (PostSpec spec in Specs)
        {
            Posts.Found(spec.Id, spec.Usual);
            assigned[spec.Id] = spec.Usual;
            reasons[spec.Id] = $"{this.resolveName(spec.Usual.Name)} holds {spec.Title} (usual holder)";
        }

        patrols =
        [
            new(Mercer,
                [
                    new(ChaosMap.Redgate, layout.RotateRedgateLocal(new(2.5f, 0, 5.5f))),
                    new(ChaosMap.Redgate, layout.RotateRedgateLocal(new(-2, 0, 7.5f))),
                    new(ChaosMap.Redgate, layout.RotateRedgateLocal(new(-13, 0, 5.5f))),
                ],
                speed: 2.1f),
            new(Bram,
                [
                    new(ChaosMap.Northbank, layout.RotateNorthbankLocal(new(3.5f, 0, -2))),
                    new(ChaosMap.Northbank, layout.RotateNorthbankLocal(new(-5, 0, -8))),
                    new(ChaosMap.Northbank, layout.RotateNorthbankLocal(new(-4, 0, 3))),
                ],
                speed: 1.9f),
        ];
    }

    internal ActorId Player { get; }
    internal ActorId Mercer { get; }
    internal ActorId Maren { get; }
    internal ActorId Hale { get; }
    internal ActorId Bram { get; }
    internal ActorId Osric { get; }
    internal ActorId Carter { get; }
    internal ActorId Escort { get; }
    internal Posts Posts { get; }
    internal ChaosPostTuning PostTuning => tuning;

    /// <summary>Earliest world-clock moment when a vacant post's handover gap finishes, or null if none are pending.</summary>
    internal double? NextReviewAt
    {
        get
        {
            double delay = tuning.HandoverDelaySeconds * pace;
            double? earliest = null;
            foreach ((string post, double since) in vacantSince)
            {
                if (exhausted.Contains(post)) continue;
                double due = since + delay;
                if (earliest is null || due < earliest.Value) earliest = due;
            }
            return earliest;
        }
    }

    /// <summary>Returns the origin name of whoever currently fills <paramref name="post"/>, or null when vacant.</summary>
    internal string? HolderOriginName(string post) =>
        Posts.Holder(post) is ActorId who ? ledger.OriginOf(who).Name : null;

    /// <summary>Returns the driver and optional escort (deduplicated) currently holding the convoy posts.</summary>
    internal IReadOnlyList<ActorId> DispatchCrew()
    {
        List<ActorId> crew = [];
        if (Posts.Holder(ValleyCarterPost) is ActorId driver) crew.Add(driver);
        if (Posts.Holder(ValleyEscortPost) is ActorId escort && !crew.Contains(escort)) crew.Add(escort);
        return crew;
    }

    /// <summary>Reviews all posts at <paramref name="now"/> on the single world clock.</summary>
    internal void ReviewAt(double now)
    {
        reviewNow = now;
        Posts.Review();
        // Clear stale vacancy timers if a post's usual holder became able to fill it again.
        foreach (PostSpec spec in Specs)
        {
            if (Posts.Holder(spec.Id) is ActorId holder)
            {
                vacantSince.Remove(spec.Id);
                exhausted.Remove(spec.Id);
                assigned[spec.Id] = ledger.OriginOf(holder);
            }
        }
    }

    /// <summary>Notifies post succession immediately when any actor's fate changes (e.g., death).</summary>
    internal void OnActorFateChanged(ActorId who, double now)
    {
        exhausted.Clear();
        ReviewAt(now);
    }

    /// <summary>Human-readable summary of all posts and why each holder sits in their seat (shown in <c>chaos.grain</c>).</summary>
    internal string DescribePosts()
    {
        List<string> lines = [];
        foreach (PostSpec spec in Specs)
        {
            if (Posts.Holder(spec.Id) is ActorId holder)
            {
                string reason = reasons.TryGetValue(spec.Id, out string? why)
                    ? why
                    : $"{resolveName(ledger.OriginOf(holder).Name)} holds {spec.Title}";
                lines.Add($"  {spec.Title}: {reason}");
            }
            else if (vacantSince.TryGetValue(spec.Id, out double since))
            {
                string detail = exhausted.Contains(spec.Id)
                    ? "vacant (no eligible replacement)"
                    : $"vacant since {ChaosKnowingRules.FormatClock(since)} (handover due {ChaosKnowingRules.FormatClock(since + tuning.HandoverDelaySeconds * pace)})";
                lines.Add($"  {spec.Title}: {detail}");
            }
            else
            {
                lines.Add($"  {spec.Title}: vacant");
            }
        }
        return "Posts:\n" + string.Join("\n", lines);
    }

    internal PostsSave SavePostsState() => new(
        new Dictionary<string, double>(vacantSince, StringComparer.Ordinal),
        new Dictionary<string, string>(reasons, StringComparer.Ordinal),
        [.. exhausted]);

    internal void RestorePostsState(IReadOnlyList<PostEntry> entries, PostsSave? state)
    {
        Posts.Restore(entries);
        assigned.Clear();
        foreach (PostSpec spec in Specs) assigned[spec.Id] = spec.Usual;
        foreach (PostEntry entry in entries) assigned[entry.Post] = entry.StandIn;

        vacantSince.Clear();
        exhausted.Clear();
        if (state is not null)
        {
            foreach ((string post, double since) in state.VacantSince) vacantSince[post] = since;
            foreach ((string post, string why) in state.Reasons) reasons[post] = why;
            if (state.Exhausted is not null)
                foreach (string post in state.Exhausted) exhausted.Add(post);
        }
    }

    internal static Placing[] RedgateLivingFor(ChaosValleyLayout layout) =>
    [
        new(MercerOrigin, new(ChaosMap.Redgate, layout.RotateRedgateLocal(new(-12, 0, 5.5f)), layout.RotateRedgateYaw(MathF.PI / 2)), ChaosMap.Redgate),
        new(MarenOrigin, new(ChaosMap.Granary, layout.RotateRedgateLocal(new(10.5f, 0, -4)), layout.RotateRedgateYaw(-MathF.PI / 2)), ChaosMap.Granary),
    ];

    internal static Placing[] NorthbankLivingFor(ChaosValleyLayout layout) =>
    [
        new(BramOrigin, new(ChaosMap.Northbank, layout.RotateNorthbankLocal(new(-3, 0, 2)), layout.RotateNorthbankYaw(MathF.PI)), ChaosMap.Northbank),
        new(OsricOrigin, new(ChaosMap.Northbank, layout.RotateNorthbankLocal(new(2.5f, 0, -4)), layout.RotateNorthbankYaw(MathF.PI / 2)), ChaosMap.Northbank),
    ];

    internal static Placing[] LivingForApart(Part apartPart) => WatchhouseLiving;

    internal static string DisplayName(string originName) => originName switch
    {
        "mercer" => "Captain Mercer",
        "maren" => "Maren",
        "hale" => "Corporal Hale",
        "bram" => "Factor Bram",
        "osric" => "Osric",
        "carter" => "Tomas the Carter",
        "escort-1" => "Guild Escort",
        "raider-lead" => "Vane (Ridge outrider)",
        "raider-scout" => "Tamsin (Ridge outrider)",
        "range-soldier-east" => "East 32m Soldier",
        "range-soldier-diag" => "Diagonal 32m Soldier",
        "range-soldier-mage" => "Range Mage",
        "range-soldier-close" => "Close Range Soldier",
        _ => originName,
    };

    internal static string SideOf(string originName) => originName switch
    {
        "player" => "traveller",
        "bram" or "osric" or "carter" or "escort-1" => "guild",
        "raider-lead" or "raider-scout" => "raiders",
        _ when originName.StartsWith("porte-", StringComparison.Ordinal) => "porte",
        _ when originName.StartsWith("range-soldier-", StringComparison.Ordinal) => "target",
        _ => "crown",
    };

    internal string SpeakLine(string originName, int days, double secondsOfDay, ulong wagonGrain)
    {
        string watch = secondsOfDay switch { < 6 * 3600 or >= 20 * 3600 => "night watch", < 12 * 3600 => "morning", < 18 * 3600 => "afternoon", _ => "evening" };
        string speaker = resolveName(originName);
        return originName switch
        {
            "mercer" => $"{speaker}: \"Quiet {watch} at the west gate (day {days}). Keep clear of the wall if the garrison drills.\"",
            "hale" => $"{speaker}: \"Dispatches from the valley go on the desk. The west gate watch keeps its orders there.\"",
            "osric" => $"{speaker}: \"Tallying sacks in Northbank yard (day {days}). If the depot needs a hand or a driver, I'm here.\"",
            "carter" => $"{speaker}: \"Hauling {wagonGrain} sacks of Northbank grain to Redgate Granary. Mind the wheels.\"",
            "escort-1" => $"{speaker}: \"Hired to see this wagon safely through Redgate's West Gate.\"",
            "raider-lead" => $"{speaker}: \"This stretch of the grain road answers to us once the noon watch clears. Pay the toll or draw.\"",
            "raider-scout" => $"{speaker}: \"Saw you coming down the open road from half a ridge away.\"",
            _ => $"{speaker} nods.",
        };
    }

    /// <summary>Advances patrolling residents on their derived walk grids.</summary>
    internal void Step(float seconds, Vector3 playerFeet, ulong step)
    {
        foreach (Patrol patrol in patrols)
        {
            patrol.Walking = false;
            if (roster.PresenceOf(patrol.Who) != Presence.Awake) continue;
            if (roster.StandingOf(patrol.Who).Fate != Fate.Alive) continue;
            if (roster.TryGet(patrol.Who, out Actor? actor) && actor.TryGet(out Doing? doing) && doing.IsComing)
                continue;
            Walker walker = roster.WalkerOf(patrol.Who);

            // Pause and face the player when they come within conversation range.
            Vector3 toPlayer = playerFeet - walker.Feet;
            toPlayer.Y = 0;
            if (toPlayer.LengthSquared() < 2.6f * 2.6f)
            {
                if (toPlayer.LengthSquared() > .001f) roster.Walk(patrol.Who, walker.Feet, Facing.Yaw(toPlayer));
                continue;
            }

            Spot target = patrol.Waypoints[patrol.Index];
            Vector3 goal = roster.InScene(target.Place, target.Feet);
            if (Vector3.Distance(walker.Feet, goal) <= .6f)
            {
                patrol.Wait += seconds;
                if (patrol.Wait >= 1.5f)
                {
                    patrol.Wait = 0;
                    patrol.Index = (patrol.Index + 1) % patrol.Waypoints.Length;
                }
                continue;
            }

            if (ground.GetWalkFor(roster.Where(patrol.Who)!.Value) is not (Wayfinder ways, ulong[] grids)) continue;
            WalkStep next = ways.Step(walker, new WalkRequest(goal, patrol.Speed * seconds, seconds, grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay))
            {
                patrol.Walking = Vector3.DistanceSquared(walker.Feet, next.Feet) > 1e-6f;
                roster.Walk(patrol.Who, next.Feet, next.Yaw);
            }
        }
    }

    private bool IsPatrolWalking(ActorId who)
    {
        for (int i = 0; i < patrols.Length; i++)
            if (patrols[i].Who == who) return patrols[i].Walking;
        return false;
    }

    /// <summary>Draws every resident currently awake in the scene via <see cref="ChaosPersonRenderer"/> (or box fallback in headless tests without GLB assets).</summary>
    internal void Draw(BoxWorld boxes, ref ulong id, ChaosPersonRenderer? renderer = null, ChaosValleyCast? cast = null, double played = 0)
    {
        ulong next = id;
        DrawPerson(Mercer, "mercer", CrownBlue, Brass);
        DrawPerson(Maren, "maren", MillerOchre, MillerOchre);
        DrawPerson(Hale, "hale", WatchSlate, Brass);
        DrawPerson(Bram, "bram", GuildGreen, GuildGreen);
        DrawPerson(Osric, "osric", GuildTan, Brass);
        if (cast is not null)
        {
            IReadOnlyList<(ActorId Who, string OriginName)> ordinary = cast.OrdinaryResidents;
            for (int i = 0; i < ordinary.Count; i++)
                DrawPerson(ordinary[i].Who, ordinary[i].OriginName, WatchSlate, Brass);
        }
        id = next;

        void DrawPerson(ActorId who, string originName, Color coat, Color trim)
        {
            if (roster.PresenceOf(who) == Presence.Away) return;
            Standing s = roster.StandingOf(who);
            bool down = s.Fate != Fate.Alive;
            if (renderer is not null && cast is not null)
            {
                PersonMove move = down ? PersonMove.Lie : IsPatrolWalking(who) ? PersonMove.Walk : PersonMove.Stand;
                if (cast.Show(renderer, originName, move, s.Feet, down ? s.Yaw + MathF.PI : s.Yaw, played))
                    return;
            }
            if (down)
            {
                boxes.Draw(next++, new Box(s.Feet + Vector3.UnitY * .15f, new(.50f, .30f, 1.6f), WatchSlate), s.Yaw);
                return;
            }
            Vector3 forward = Facing.Forward(s.Yaw);
            // Torso / coat.
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, .72f, 0), new(.50f, 1.44f, .34f), coat), s.Yaw);
            // Head + face facing forward.
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.58f, 0), new(.28f, .30f, .28f), Skin), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.75f, 0), new(.34f, .10f, .34f), trim), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.58f, 0) + forward * .15f, new(.16f, .08f, .04f), WatchSlate), s.Yaw);
        }
    }

    // IPostRules — never calls Posts.Holder from Fills (avoids cross-post cycles).

    public bool Fills(string post, ActorId who, bool usually)
    {
        if (ledger.FateOf(who) != Fate.Alive) return false;
        if (!SpecById.TryGetValue(post, out PostSpec? spec)) return usually;
        // Travelling posts (driver, escort) are filled while on the road as well as at Northbank;
        // stationary town posts cannot be tended by someone out on the road driving a wagon at the same hour.
        return spec.Travelling || !isOnRoad(who);
    }

    public ActorOrigin? StandIn(string post, ActorId missing)
    {
        if (!SpecById.TryGetValue(post, out PostSpec? spec)) return null;
        double delay = tuning.HandoverDelaySeconds * pace;

        if (!vacantSince.TryGetValue(post, out double since))
        {
            since = reviewNow;
            vacantSince[post] = since;
            reasons[post] = $"vacant since {ChaosKnowingRules.FormatClock(since)}";
        }

        if (delay > 0 && reviewNow + 1e-6 < since + delay)
            return null;

        (ActorOrigin Origin, string Reason)? best = ChooseSuccessor(spec, missing);
        if (best is null)
        {
            exhausted.Add(post);
            reasons[post] = "vacant (no eligible replacement)";
            return null;
        }

        reasons[post] = best.Value.Reason;
        return best.Value.Origin;
    }

    public void Changed(string post, ActorId? was, ActorId? now)
    {
        vacantSince.Remove(post);
        exhausted.Remove(post);
        if (now is ActorId holder)
        {
            ActorOrigin origin = ledger.OriginOf(holder);
            assigned[post] = origin;
            if (SpecById.TryGetValue(post, out PostSpec? spec) && origin == spec.Usual)
                reasons[post] = $"{resolveName(origin.Name)} holds {spec.Title} (usual holder)";
        }
        onPostChanged?.Invoke(post, was, now, reviewNow);
    }

    private (ActorOrigin Origin, string Reason)? ChooseSuccessor(PostSpec spec, ActorId missing)
    {
        ActorOrigin? bestOrigin = null;
        string bestReason = "";
        (int WrongTown, int Busy, int DeputyRank, float Dist, int Order) bestKey = (int.MaxValue, int.MaxValue, int.MaxValue, float.MaxValue, int.MaxValue);

        for (int order = 0; order < CandidatePool.Length; order++)
        {
            ActorOrigin candidate = CandidatePool[order];
            ActorId id = ledger.Know(candidate);
            if (id == missing) continue;
            if (!Fills(spec.Id, id, usually: true)) continue;

            // Check every OTHER active post this candidate currently holds for clashes and load.
            int otherPosts = 0;
            bool clashes = false;
            foreach (PostSpec other in Specs)
            {
                if (other.Id == spec.Id) continue;
                if (!assigned.TryGetValue(other.Id, out ActorOrigin? holderOrigin) || holderOrigin != candidate) continue;
                if (!Fills(other.Id, id, usually: true)) continue;
                otherPosts++;
                if (PostsClash(spec, other))
                {
                    clashes = true;
                    break;
                }
            }
            if (clashes) continue;

            int deputyRank = Array.IndexOf(spec.Deputies, candidate.Name);
            bool isDeputy = deputyRank >= 0;
            if (!isDeputy) deputyRank = int.MaxValue;

            string candidateTown = SettlementOf(candidate);
            bool sameTown = candidateTown == spec.Settlement;
            float dist = Vector3.Distance(HomeValleyPosition(candidate), WorkplaceValley(spec));

            // Non-arbitrary priority:
            // 1) Already works at the same settlement (keep a town running locally before pulling someone 1.2 km away).
            // 2) Unencumbered (0 other posts) before double-hatting so nobody sits idle while another takes two jobs.
            // 3) Explicitly named deputy for this post (in listed deputy order).
            // 4) Nearest workplace in the valley.
            // 5) Fixed CandidatePool order on ties.
            var key = (sameTown ? 0 : 1, otherPosts > 0 ? 1 : 0, deputyRank, dist, order);
            if (CompareKey(key, bestKey) < 0)
            {
                bestKey = key;
                bestOrigin = candidate;
                bestReason = FormatAssignmentReason(spec, candidate, isDeputy, sameTown, otherPosts);
            }
        }

        return bestOrigin is null ? null : (bestOrigin, bestReason);
    }

    private static bool PostsClash(PostSpec a, PostSpec b)
    {
        // Travelling (road) posts clash with stationary town posts: nobody drives a wagon and keeps the store at the same hour.
        if (a.Travelling != b.Travelling) return true;
        // Two travelling posts (driver + escort) may be combined by one person when short-handed (solo wagon run).
        if (a.Travelling && b.Travelling) return false;
        // Stationary town posts in the same settlement can be double-hatted so the town does not starve;
        // stationary posts in different settlements 1.2 km apart clash.
        return a.Settlement != b.Settlement;
    }

    private string FormatAssignmentReason(PostSpec spec, ActorOrigin candidate, bool isDeputy, bool sameTown, int otherPosts)
    {
        string who = resolveName(candidate.Name);
        string town = spec.Settlement == ChaosMap.Northbank ? "Northbank" : "Redgate";
        if (otherPosts == 0 && isDeputy)
            return $"{who}, because they are named deputy for {spec.Title} at {town} and not needed elsewhere";
        if (otherPosts == 0 && sameTown)
            return $"{who}, because they are the nearest at {town} who isn't needed elsewhere";
        if (otherPosts == 0)
            return $"{who}, because they are the nearest available person not needed elsewhere";
        if (spec.Travelling && isDeputy)
            return $"{who}, stepping up from escort while the town is short-handed";
        if (isDeputy)
            return $"{who}, double-hatting as named deputy at {town}";
        return $"{who}, double-hatting at {town} so the post is not left empty";
    }

    private static int CompareKey(
        (int WrongTown, int Busy, int DeputyRank, float Dist, int Order) a,
        (int WrongTown, int Busy, int DeputyRank, float Dist, int Order) b)
    {
        int c = a.WrongTown.CompareTo(b.WrongTown);
        if (c != 0) return c;
        c = a.Busy.CompareTo(b.Busy);
        if (c != 0) return c;
        c = a.DeputyRank.CompareTo(b.DeputyRank);
        if (c != 0) return c;
        c = a.Dist.CompareTo(b.Dist);
        if (c != 0) return c;
        return a.Order.CompareTo(b.Order);
    }

    private static string SettlementOf(ActorOrigin origin) => origin.Name switch
    {
        "bram" or "osric" or "carter" or "escort-1" => ChaosMap.Northbank,
        _ => ChaosMap.Redgate,
    };

    private Vector3 WorkplaceValley(PostSpec spec) =>
        spec.Settlement == ChaosMap.Northbank
            ? layout.NorthbankOrigin + layout.RotateNorthbankLocal(spec.WorkplaceValley)
            : layout.RedgateOrigin + layout.RotateRedgateLocal(spec.WorkplaceValley);

    private Vector3 HomeValleyPosition(ActorOrigin origin) => origin.Name switch
    {
        "bram" => layout.NorthbankOrigin + layout.RotateNorthbankLocal(new Vector3(-3, 0, 2)),
        "osric" => layout.NorthbankOrigin + layout.RotateNorthbankLocal(new Vector3(2.5f, 0, -4)),
        "carter" or "escort-1" => layout.NorthbankOrigin + layout.RotateNorthbankLocal(new Vector3(0, 0, -6)),
        "maren" => layout.RedgateOrigin + layout.RotateRedgateLocal(new Vector3(10.5f, 0, -4)),
        "mercer" => layout.RedgateOrigin + layout.RotateRedgateLocal(new Vector3(-12, 0, 5.5f)),
        "hale" => layout.RedgateOrigin + layout.RotateRedgateLocal(new Vector3(-10, 0, 10)),
        _ => layout.RedgateOrigin,
    };

    internal IReadOnlyList<PatrolState> ReadPatrols(Ledger ledger) =>
        [.. patrols.Select(p => new PatrolState(ledger.OriginOf(p.Who).Name, p.Index, p.Wait, roster.Where(p.Who)))];

    internal void RestorePatrols(Ledger ledger, IReadOnlyList<PatrolState>? saved)
    {
        if (saved is null) return;
        foreach (PatrolState entry in saved)
        {
            foreach (Patrol patrol in patrols)
            {
                if (ledger.OriginOf(patrol.Who).Name != entry.OriginName) continue;
                patrol.Index = Math.Clamp(entry.Index, 0, patrol.Waypoints.Length - 1);
                patrol.Wait = Math.Max(0, entry.Wait);
                patrol.RestoredAt = entry.At;
                break;
            }
        }
    }

    /// <summary>Places alive, awake patrolling residents back onto their saved spot after the initial roster step.</summary>
    internal void ApplyRestoredPatrolSpots()
    {
        foreach (Patrol patrol in patrols)
        {
            if (patrol.RestoredAt is not Spot at) continue;
            patrol.RestoredAt = null;
            if (roster.PresenceOf(patrol.Who) != Presence.Awake) continue;
            if (roster.StandingOf(patrol.Who).Fate != Fate.Alive) continue;
            roster.Walk(patrol.Who, roster.InScene(at.Place, at.Feet), at.Yaw);
        }
    }

    private sealed class Patrol(ActorId who, Spot[] waypoints, float speed)
    {
        internal ActorId Who => who;
        internal Spot[] Waypoints => waypoints;
        internal float Speed => speed;
        internal int Index { get; set; }
        internal float Wait { get; set; }
        internal bool Walking { get; set; }
        internal Spot? RestoredAt { get; set; }
    }
}
