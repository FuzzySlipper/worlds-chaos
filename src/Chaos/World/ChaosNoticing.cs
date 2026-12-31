using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Source-generator-safe snapshot of an active hostile pursuer's <see cref="Noticing"/> state.
/// Kept as a plain public record until <see cref="Aware"/> in RustyWorlds exposes source-gen-visible
/// deserialization setters for WASM/AOT (<see cref="ChaosSaveJson"/>).
/// </summary>
internal sealed record ChasedNoticeSave(
    string Watcher,
    Awareness How,
    Vector3 WhereWorld,
    double At);

/// <summary>
/// Chaos's <see cref="INoticingRules"/> bridge into <see cref="Noticing"/> for live pursuer awareness.
/// Drives both hostile convoy-escort pursuit (walking toward <see cref="Aware.Where"/>) and Patch's
/// chased travel refusal ("They're still after you.") strictly from what <see cref="Noticing"/> says,
/// with no invented chase distance and no fixed chase timer of its own.
/// </summary>
internal sealed class ChaosNoticing(ChaosWorld world) : INoticingRules
{
    internal const string PlayerSubjectId = "player";
    internal const string TheftMatter = "wagon-theft";
    internal const string ChasedRefusal = "They're still after you.";

    private readonly HashSet<string> hostileWatchers = new(StringComparer.Ordinal);
    private readonly HashSet<string> shoutedInPursuit = new(StringComparer.Ordinal);
    private List<ChasedNoticeSave>? pendingRestoredNotices;
    private string? restoringWatcher;
    private Vector3? lastPlayerSceneFeet;
    private float playerSpeed;

    internal bool IsHostile(string watcherOrigin) => hostileWatchers.Contains(watcherOrigin);

    internal void MarkHostile(string watcherOrigin)
    {
        if (!string.IsNullOrWhiteSpace(watcherOrigin))
            hostileWatchers.Add(watcherOrigin);
    }

    internal void ClearHostile(string watcherOrigin) => hostileWatchers.Remove(watcherOrigin);

    internal IReadOnlyList<string>? SaveHostiles() =>
        hostileWatchers.Count == 0 ? null : [.. hostileWatchers.Order(StringComparer.Ordinal)];

    internal void RestoreHostiles(IReadOnlyList<string>? saved)
    {
        hostileWatchers.Clear();
        if (saved is null) return;
        for (int i = 0; i < saved.Count; i++)
            if (!string.IsNullOrWhiteSpace(saved[i]))
                hostileWatchers.Add(saved[i]);
    }

    internal IReadOnlyList<ChasedNoticeSave>? SaveActive()
    {
        if (pendingRestoredNotices is { Count: > 0 })
            return [.. pendingRestoredNotices];
        if (hostileWatchers.Count == 0) return null;

        List<ChasedNoticeSave>? active = null;
        (long ox, long oz) = world.CurrentOrigin;
        bool onValley = world.IsOnValley;
        foreach (string origin in hostileWatchers.Order(StringComparer.Ordinal))
        {
            if (world.Notices.Of(origin, PlayerSubjectId) is not { How: Awareness.Knows or Awareness.Uneasy } aware)
                continue;
            Vector3 whereWorld = onValley
                ? new Vector3(aware.Where.X + ox, aware.Where.Y, aware.Where.Z + oz)
                : aware.Where;
            active ??= [];
            active.Add(new ChasedNoticeSave(origin, aware.How, whereWorld, Math.Max(aware.Looked, aware.Seen)));
        }
        return active;
    }

    internal void QueueRestore(IReadOnlyList<ChasedNoticeSave>? saved)
    {
        pendingRestoredNotices = saved is { Count: > 0 } ? [.. saved] : null;
    }

    internal void ApplyPendingRestoredNotices()
    {
        if (pendingRestoredNotices is not { Count: > 0 } pending) return;
        pendingRestoredNotices = null;

        (long ox, long oz) = world.CurrentOrigin;
        bool onValley = world.IsOnValley;
        foreach (ChasedNoticeSave item in pending)
        {
            if (string.IsNullOrWhiteSpace(item.Watcher)) continue;
            MarkHostile(item.Watcher);
            shoutedInPursuit.Add(item.Watcher);
            double at = item.At > 0 ? item.At : world.Clock.Now;
            if (item.How == Awareness.Knows)
            {
                world.Notices.Touches(item.Watcher, PlayerSubjectId, at);
            }
            else if (item.How == Awareness.Uneasy)
            {
                Vector3 whereScene = onValley
                    ? new Vector3(item.WhereWorld.X - ox, item.WhereWorld.Y, item.WhereWorld.Z - oz)
                    : item.WhereWorld;
                Account account = new(TheftMatter, "heard the fleeing thief")
                {
                    By = PlayerSubjectId,
                    At = at,
                    Where = world.Roster.Where(world.Player),
                    Sure = Sure.Certain,
                };
                restoringWatcher = item.Watcher;
                try
                {
                    world.Notices.Sounds(new Sound(PlayerSubjectId, whereScene, Carries: 10_000f, account), at);
                }
                finally
                {
                    restoringWatcher = null;
                }
            }
        }
    }

    internal void MoveOrigin(Vector3 delta)
    {
        if (lastPlayerSceneFeet is Vector3 prev)
            lastPlayerSceneFeet = prev + delta;
    }

    internal void ResetPlayerMotion()
    {
        lastPlayerSceneFeet = null;
        playerSpeed = 0f;
    }

    internal void RecordPlayerMotion(Vector3 sceneFeet, float seconds)
    {
        if (lastPlayerSceneFeet is Vector3 prev && seconds > 1e-4f)
            playerSpeed = Math.Clamp(Vector3.Distance(sceneFeet, prev) / seconds, 0f, 8f);
        else
            playerSpeed = 0f;
        lastPlayerSceneFeet = sceneFeet;
    }

    /// <summary>
    /// Refreshes hostile watchers from <see cref="ChaosReports.Knowledge"/> via <see cref="Uniforms"/>:
    /// only living awake actors whose recorded deeds turn them hostile against the player are marked hostile.
    /// </summary>
    internal void SyncHostilesFromKnowledge(double at)
    {
        foreach (ActorId who in world.Roster.Awake)
        {
            if (who == world.Player || world.Ledger.FateOf(who) != Fate.Alive) continue;
            string origin = world.Ledger.OriginOf(who).Name;
            if (IsHostileInKnowledge(origin, at))
                MarkHostile(origin);
        }
    }

    /// <summary>
    /// Reacts to a completed minded taking from the grain wagon by consulting <see cref="ChaosReports.Knowledge"/>
    /// (populated by <see cref="TakingWitnesses"/>) for who witnessed it. Only living awake convoy escorts
    /// (index &gt;= 1, so the driver keeps rolling the wagon on down the road) who actually witnessed this taking
    /// and hold a hostile theft deed in <see cref="Knowledge"/> are set after the player.
    /// Returns a single spoken call from the first newly pursuing escort on the first witnessed sack, or null.
    /// </summary>
    internal string? ReactToUsed(in Used used, double at)
    {
        SyncHostilesFromKnowledge(at);
        if (!used.Minded || used.Noticed.Count == 0) return null;
        if (world.Convoy.Way is not { InPlay: true } way) return null;

        bool anyWitnessEscort = false;
        string? shout = null;
        for (int i = 1; i < way.People.Count; i++)
        {
            ActorId escort = way.People[i];
            if (world.Ledger.FateOf(escort) != Fate.Alive) continue;
            if (world.Roster.PresenceOf(escort) != Presence.Awake) continue;
            if (!NoticedContains(used.Noticed, escort)) continue;

            string origin = world.Ledger.OriginOf(escort).Name;
            if (!IsHostileInKnowledge(origin, at)) continue;

            MarkHostile(origin);
            anyWitnessEscort = true;
            world.Notices.Touches(origin, PlayerSubjectId, at);
            if (shout is null && !shoutedInPursuit.Contains(origin))
            {
                shoutedInPursuit.Add(origin);
                shout = $"{ChaosPeople.DisplayName(origin)}: \"Thief! Drop that grain!\"";
            }
        }
        if (anyWitnessEscort)
            world.Notices.Step(at);
        return shout;
    }

    private bool IsHostileInKnowledge(string origin, double at) =>
        world.Uniforms.TakenFor(origin, PlayerSubjectId, at) is { Kind: TakenKind.Deed, Attitude: Attitude.Hostile };

    private static bool NoticedContains(IReadOnlyList<ActorId> noticed, ActorId who)
    {
        for (int i = 0; i < noticed.Count; i++)
            if (noticed[i] == who) return true;
        return false;
    }

    /// <summary>
    /// Returns the scene-space point a hostile watcher is currently chasing or searching toward
    /// (<see cref="Aware.Where"/> while <see cref="Awareness.Knows"/> or <see cref="Awareness.Uneasy"/>),
    /// or null when they have lost the player or are not hostile.
    /// </summary>
    internal Vector3? PursuitGoalFor(ActorId who)
    {
        if (who == world.Player || world.Ledger.FateOf(who) != Fate.Alive) return null;
        if (world.Roster.PresenceOf(who) != Presence.Awake) return null;
        string origin = world.Ledger.OriginOf(who).Name;
        if (!hostileWatchers.Contains(origin)) return null;
        return world.Notices.Of(origin, PlayerSubjectId) is { How: Awareness.Knows or Awareness.Uneasy } aware
            ? aware.Where
            : null;
    }

    /// <summary>
    /// Returns a plain-word travel refusal ("They're still after you.") while any alive hostile watcher in play
    /// currently knows where the player is or is still looking for them (<see cref="Awareness.Knows"/> or <see cref="Awareness.Uneasy"/>).
    /// Hostile actors who know nothing of the player (<see cref="Awareness.Unaware"/>) or are away never lock the map.
    /// </summary>
    internal string? PursuedBy()
    {
        if (!world.RefuseTravelWhileChased) return null;
        if (hostileWatchers.Count == 0) return null;
        foreach (ActorId who in world.Roster.Awake)
        {
            if (who == world.Player || world.Ledger.FateOf(who) != Fate.Alive) continue;
            string origin = world.Ledger.OriginOf(who).Name;
            if (!hostileWatchers.Contains(origin)) continue;
            if (world.Notices.Of(origin, PlayerSubjectId) is { How: Awareness.Knows or Awareness.Uneasy })
                return ChasedRefusal;
        }
        return null;
    }

    // INoticingRules

    public void Watchers(List<Watcher> watchers)
    {
        if (hostileWatchers.Count == 0) return;
        foreach (ActorId who in world.Roster.Awake)
        {
            if (who == world.Player || world.Ledger.FateOf(who) != Fate.Alive) continue;
            string origin = world.Ledger.OriginOf(who).Name;
            if (!hostileWatchers.Contains(origin)) continue;
            if (restoringWatcher is not null && !string.Equals(origin, restoringWatcher, StringComparison.Ordinal)) continue;
            Standing s = world.Roster.StandingOf(who);
            Vector3 eyes = s.Feet + Vector3.UnitY * MathF.Max(1.0f, s.Body.Height - 0.25f);
            Awareness aware = world.Notices.HowMuch(origin, PlayerSubjectId);
            if (aware == Awareness.Unaware) shoutedInPursuit.Remove(origin);
            bool keen = aware != Awareness.Unaware;
            watchers.Add(new Watcher(origin, new Gaze(eyes, Facing.Forward(s.Yaw))) { Looks = true, Keen = keen });
        }
    }

    public float? Round(Vector3 from, Vector3 to, float within) =>
        restoringWatcher is not null ? 0.01f : null;

    public void Subjects(List<Subject> subjects)
    {
        if (world.Travel.IsActive || world.Ledger.FateOf(world.Player) != Fate.Alive || world.Roster.PresenceOf(world.Player) != Presence.Awake)
            return;
        Standing you = world.Roster.StandingOf(world.Player);
        double hour = (world.Clock.Now % ChaosGrainEconomy.DaySeconds) / 3600.0;
        float light = hour is >= 6.0 and <= 20.0 ? 1.0f : 0.15f;
        subjects.Add(new Subject(new Thing(PlayerSubjectId, ThingKind.Someone, you.Feet, you.Body))
        {
            Speed = playerSpeed,
            Crouched = you.Body.Height < 1.5f,
            Light = light,
            Against = Backdrop.Bare,
        });
    }

    public bool Minds(in Watcher watcher, in Subject subject) =>
        subject.Thing.Id == PlayerSubjectId && hostileWatchers.Contains(watcher.Id);

    public Spot? SpotOf(in Thing thing) =>
        thing.Id == PlayerSubjectId ? world.Roster.Where(world.Player) : null;

    public Account Knows(in Watcher watcher, in Subject subject, double at) =>
        new(TheftMatter, "spotted the grain thief")
        {
            By = PlayerSubjectId,
            At = at,
            Where = SpotOf(subject.Thing),
            Sure = Sure.Certain,
        };
}
