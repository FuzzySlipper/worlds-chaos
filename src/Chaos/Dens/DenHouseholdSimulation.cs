using System.Numerics;
using Chaos.Land;

namespace Chaos.Dens;

internal enum DenAlertState : byte
{
    Calm = 0,
    Warning = 1,
    Alerted = 2,
    SortieReady = 3,
    SmokeHazard = 4,
    Relocating = 5,
    Abandoned = 6,
}

internal enum DenDraughtDirection : byte
{
    Outward = 0,
    Inward = 1,
}

internal enum DenMemberAssignment : byte
{
    WatchingPerch = 0,
    InsideChamber = 1,
    ReadyAtMouth = 2,
    TendingCistern = 3,
    ClearingOpening = 4,
    CarryingMessage = 5,
    Relocating = 6,
    Lost = 7,
}

internal enum DenThreatKind : byte
{
    Intruder = 0,
    Smoke = 1,
    Fire = 2,
    OpeningDamage = 3,
}

internal enum DenMessengerKind : byte
{
    WarnLowerMouth = 0,
    WarnNeighbourDen = 1,
}

/// <summary>Serializable threat remembered by one living den.</summary>
internal sealed record DenThreatMemory(
    string SourceId,
    DenThreatKind Kind,
    Vector3 LastPosition,
    double FirstSeenAt,
    double LastSeenAt,
    int RepeatCount,
    double RememberedUntil);

/// <summary>Serializable state of one finite household member.</summary>
internal sealed record DenMemberSave(
    string Id,
    string Role,
    bool IsWatcher,
    int HomePerchIndex,
    DenMemberAssignment Assignment,
    Vector3 WorldPosition,
    double WorkUntil = 0,
    DenDefenderCombatSave? Combat = null);

/// <summary>Serializable in-flight physical messenger carrying news along real ground.</summary>
internal sealed record DenMessengerSave(
    string CarrierId,
    DenMessengerKind Kind,
    string TargetDenId,
    Vector3 StartWorld,
    Vector3 GoalWorld,
    double DispatchedAt,
    double DistanceTravelled,
    double TotalDistance,
    double SpeedMetresPerSecond,
    bool Delivered);

/// <summary>Serializable counters for observability and equivalence checks.</summary>
internal sealed record DenCountersSave(
    int PassagesAllowed = 0,
    int WarningsIssued = 0,
    int WarningsHeeded = 0,
    int RelayBrokenCount = 0,
    int MessengersDispatched = 0,
    int MessengersDelivered = 0,
    int SortiesQueued = 0,
    int Relocations = 0,
    int StrikesLanded = 0,
    int StrikesInterrupted = 0,
    int FiresQuenched = 0,
    int DefendersLost = 0);

/// <summary>Serializable snapshot of one den household's simulation state.</summary>
internal sealed record DenHouseholdSave(
    string DenId,
    DenAlertState State,
    double CisternLevel,
    double SmokeLevel,
    DenDraughtDirection Draught,
    DenDraughtDirection? DraughtOverride,
    double? SmokeOverride,
    double? DwellStartedAt,
    double? WarningStartedAt,
    double? CalmSinceAt,
    double? OpeningsLostSinceAt,
    double? SmokeClearSinceAt,
    bool LowerPartyInformed,
    string? RelocatedToDenId,
    DenMemberSave[] Members,
    double?[] PostSignalStartedAt,
    bool[] ManualPostObstructed,
    DenThreatMemory[] Threats,
    DenMessengerSave[] Messengers,
    DenCountersSave Counters);

/// <summary>Serializable top-level container persisted in <see cref="Chaos.World.ChaosSave"/>.</summary>
internal sealed record DenSimulationSave(
    double LastClockNow,
    DenHouseholdSave[] Households);

/// <summary>Structured read-only snapshot of one watch perch for debug commands and studio tooling.</summary>
internal sealed record DenPostSnapshot(
    int Index,
    string Role,
    string? OccupiedBy,
    bool Obstructed,
    float SignalOpening,
    Vector3 WorldFoot);

/// <summary>Structured read-only snapshot of one living den's household, air, signals, and threats.</summary>
internal sealed record DenHouseholdSnapshot(
    string DenId,
    string State,
    string Draught,
    double SmokeLevel,
    double CisternLevel,
    bool LowerPartyInformed,
    string? RelocatedToDenId,
    int AliveMembers,
    int WatchingCount,
    DenMemberSave[] Members,
    DenPostSnapshot[] Posts,
    DenMessengerSave[] ActiveMessengers,
    DenThreatMemory[] Threats,
    DenCountersSave Counters);

/// <summary>Per-step external world observations fed into <see cref="DenSimulation.Step"/> without allocations.</summary>
internal readonly record struct DenSmokeSource(Vector3 WorldPosition, float Intensity, bool IsFire, string SourceId);

/// <summary>
/// Live &amp; offscreen single-clock simulation for all placed wild dens in a <see cref="ChaosLand"/> country.
/// Tracks finite households, territory &amp; safe passage, observable amber-lining post relays, physical
/// messengers when posts are missing/obstructed, paired air mouths/draught/smoke, cistern tending,
/// threat memory, stand-down rules, and relocation when openings are lost.
/// </summary>
internal sealed class DenSimulation
{
    private readonly ChaosLand land;
    private readonly List<DenHouseholdState> households = [];
    private readonly Dictionary<string, DenHouseholdState> byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DenCombatEffect> stepEffects = [];
    private double lastClockNow;

    internal DenSimulation(ChaosLand land, double initialClockNow, DenSimulationSave? saved = null)
    {
        this.land = land;
        lastClockNow = saved?.LastClockNow ?? initialClockNow;

        Dictionary<string, DenHouseholdSave>? savedMap = null;
        if (saved?.Households is { Length: > 0 })
        {
            savedMap = new Dictionary<string, DenHouseholdSave>(saved.Households.Length, StringComparer.OrdinalIgnoreCase);
            foreach (DenHouseholdSave hs in saved.Households)
                savedMap[hs.DenId] = hs;
        }

        for (int i = 0; i < land.Dens.Count; i++)
        {
            ChaosDen den = land.Dens.All[i];
            DenHouseholdSave? restored = savedMap is not null && savedMap.TryGetValue(den.Id, out DenHouseholdSave? hit) ? hit : null;
            DenHouseholdState state = new(den, land.Seed, i, restored);
            households.Add(state);
            byId[den.Id] = state;
        }
    }

    internal IReadOnlyList<DenHouseholdState> Households => households;
    internal IReadOnlyList<DenCombatEffect> LastStepEffects => stepEffects;
    internal double LastClockNow => lastClockNow;

    /// <summary>
    /// Earliest strictly-future world-clock timestamp at which any living den has a scheduled threshold,
    /// draught flip, relay echo, messenger arrival, relocation, or threat expiry due.
    /// Registered directly on <see cref="RustyWorlds.Time.Clock"/> as a <c>Due</c> line so resting,
    /// road travel, and live play share one single clock in exact due order.
    /// </summary>
    internal double? NextDueAt
    {
        get
        {
            double? earliest = null;
            for (int i = 0; i < households.Count; i++)
            {
                double? candidate = households[i].NextDueAt(land, lastClockNow);
                if (candidate is double t && (!earliest.HasValue || t < earliest.Value))
                    earliest = t;
            }
            return earliest;
        }
    }

    internal DenHouseholdState? Find(string id) => byId.TryGetValue(id, out DenHouseholdState? state) ? state : null;

    internal DenHouseholdState? FindByIndexOrId(string which)
    {
        if (int.TryParse(which, out int ordinal) && ordinal >= 1 && ordinal <= households.Count)
            return households[ordinal - 1];
        return Find(which);
    }

    /// <summary>
    /// Advances every living den deterministically to <paramref name="clockNow"/> in exact due order
    /// (splitting long jumps at internal event timestamps so 1 long jump, many short steps, and save/reload
    /// produce equivalent outcomes). Never simulates past <paramref name="clockNow"/>.
    /// </summary>
    internal void Step(
        double clockNow,
        Vector3? travellerWorld = null,
        string travellerId = "player",
        ReadOnlySpan<DenSmokeSource> smokeSources = default,
        float rainMmPerHour = 0f,
        Func<Vector3, Vector3, bool>? isLineOfSightClear = null,
        ReadOnlySpan<DenCombatTarget> combatTargets = default,
        Func<Vector3, Vector3, float, Vector3>? stepOnGround = null)
    {
        if (clockNow < lastClockNow) return;
        double startNow = lastClockNow;
        lastClockNow = clockNow;
        stepEffects.Clear();

        for (int i = 0; i < households.Count; i++)
        {
            households[i].AdvanceTo(
                land,
                this,
                startNow,
                clockNow,
                travellerWorld,
                travellerId,
                smokeSources,
                rainMmPerHour,
                isLineOfSightClear,
                combatTargets,
                stepOnGround,
                stepEffects);
        }
    }

    /// <summary>Tests a world-space ray (shot or melee swing) against all living den household members and applies damage/interruption on hit.</summary>
    internal bool TryHitByRay(Vector3 originWorld, Vector3 dirWorld, float maxRange, double damage, double clockNow, out string? hitDenId, out string? hitMemberId)
    {
        hitDenId = null;
        hitMemberId = null;
        if (dirWorld.LengthSquared() < 1e-6f || maxRange <= 0f || damage <= 0) return false;
        Vector3 dir = Vector3.Normalize(dirWorld);

        DenHouseholdState? bestHousehold = null;
        DenHouseholdState.Member? bestMember = null;
        float bestT = maxRange;

        for (int h = 0; h < households.Count; h++)
        {
            DenHouseholdState hh = households[h];
            if (hh.State == DenAlertState.Abandoned) continue;
            for (int mIdx = 0; mIdx < hh.Members.Count; mIdx++)
            {
                DenHouseholdState.Member m = hh.Members[mIdx];
                if (m.Assignment is DenMemberAssignment.Lost or DenMemberAssignment.Relocating) continue;
                float radius = m.IsWatcher ? 0.65f : 0.72f;
                float height = m.IsWatcher ? 3.2f : 2.2f;
                Vector3 center = m.WorldPosition + new Vector3(0, height * 0.5f, 0);
                Vector3 toCenter = center - originWorld;
                float t = Vector3.Dot(toCenter, dir);
                if (t < 0f || t > bestT) continue;
                Vector3 closest = originWorld + dir * t;
                float dx = closest.X - m.WorldPosition.X, dz = closest.Z - m.WorldPosition.Z;
                if (dx * dx + dz * dz <= radius * radius
                    && closest.Y >= m.WorldPosition.Y - 0.1f
                    && closest.Y <= m.WorldPosition.Y + height + 0.1f)
                {
                    bestT = t;
                    bestHousehold = hh;
                    bestMember = m;
                }
            }
        }

        if (bestHousehold is null || bestMember is null) return false;
        if (!bestHousehold.ApplyDamageToMember(bestMember, damage, clockNow)) return false;
        hitDenId = bestHousehold.Den.Id;
        hitMemberId = bestMember.Id;
        return true;
    }

    /// <summary>Applies radial blast damage to any living den household members within <paramref name="radiusMetres"/>.</summary>
    internal int ApplyBlastDamage(Vector3 centerWorld, float radiusMetres, double maxDamage, double clockNow)
    {
        if (radiusMetres <= 0f || maxDamage <= 0) return 0;
        int hitCount = 0;
        for (int h = 0; h < households.Count; h++)
        {
            DenHouseholdState hh = households[h];
            if (hh.State == DenAlertState.Abandoned) continue;
            for (int mIdx = 0; mIdx < hh.Members.Count; mIdx++)
            {
                DenHouseholdState.Member m = hh.Members[mIdx];
                if (m.Assignment is DenMemberAssignment.Lost or DenMemberAssignment.Relocating) continue;
                float dist = Vector3.Distance(m.WorldPosition + Vector3.UnitY, centerWorld);
                if (dist > radiusMetres) continue;
                double falloff = Math.Clamp(1.0 - (dist / radiusMetres) * 0.65, 0.35, 1.0);
                if (hh.ApplyDamageToMember(m, maxDamage * falloff, clockNow))
                    hitCount++;
            }
        }
        return hitCount;
    }

    /// <summary>Finds another open, non-abandoned den of the same archetype to relocate to when openings are lost.</summary>
    internal DenHouseholdState? FindRelocationTarget(DenHouseholdState source)
    {
        DenHouseholdState? best = null;
        double bestDistSq = double.PositiveInfinity;
        for (int i = 0; i < households.Count; i++)
        {
            DenHouseholdState candidate = households[i];
            if (ReferenceEquals(candidate, source)) continue;
            if (!string.Equals(candidate.Den.Spec.Id, source.Den.Spec.Id, StringComparison.OrdinalIgnoreCase)) continue;
            if (candidate.State is DenAlertState.Abandoned or DenAlertState.Relocating) continue;
            if (!candidate.AreOpeningsUsable(land)) continue;

            double dx = candidate.Den.AnchorX - source.Den.AnchorX;
            double dz = candidate.Den.AnchorZ - source.Den.AnchorZ;
            double d2 = dx * dx + dz * dz;
            if (d2 < bestDistSq)
            {
                bestDistSq = d2;
                best = candidate;
            }
        }
        return best;
    }

    internal DenSimulationSave Save()
    {
        DenHouseholdSave[] saved = new DenHouseholdSave[households.Count];
        for (int i = 0; i < households.Count; i++)
            saved[i] = households[i].Save();
        return new DenSimulationSave(lastClockNow, saved);
    }

    internal DenHouseholdSnapshot[] SnapshotAll(double clockNow)
    {
        DenHouseholdSnapshot[] result = new DenHouseholdSnapshot[households.Count];
        for (int i = 0; i < households.Count; i++)
            result[i] = households[i].Snapshot(clockNow);
        return result;
    }
}

/// <summary>Mutable runtime state for one den's finite household, signals, ventilation, cistern, and threat memory.</summary>
internal sealed class DenHouseholdState
{
    private readonly ChaosDen den;
    private readonly DenHouseholdSpec spec;
    private readonly DenTerritorySpec territory;
    private readonly DenSignalSpec signals;
    private readonly DenVentilationSpec vent;
    private readonly double draughtPhaseOffsetHours;

    private readonly List<Member> members = [];
    private readonly double?[] postSignalStartedAt;
    private readonly bool[] manualPostObstructed;
    private readonly bool[] effectivePostObstructed;
    private readonly List<DenThreatMemory> threats = [];
    private readonly List<Messenger> messengers = [];
    private readonly DenCombatTarget[] fallbackTarget = new DenCombatTarget[1];

    private DenAlertState state;
    private double cisternLevel;
    private double smokeLevel;
    private DenDraughtDirection draught;
    private DenDraughtDirection? draughtOverride;
    private double? smokeOverride;
    private double? dwellStartedAt;
    private double? warningStartedAt;
    private double? calmSinceAt;
    private double? openingsLostSinceAt;
    private double? smokeClearSinceAt;
    private bool lowerPartyInformed;
    private bool travellerWasInPass;
    private bool travellerWarnedThisVisit;
    private string? relocatedToDenId;
    private Vector3 lookTargetWorld;
    private bool hasLookTarget;

    // Cached opening inspection invalidated only when ChaosLand.EditVersion changes.
    private long cachedEditVersion = -1;
    private bool cachedMouthPassable = true;
    private int cachedOpenVents;

    // Counters
    private int passagesAllowed;
    private int warningsIssued;
    private int warningsHeeded;
    private int relayBrokenCount;
    private int messengersDispatched;
    private int messengersDelivered;
    private int sortiesQueued;
    private int relocations;
    private int strikesLanded;
    private int strikesInterrupted;
    private int firesQuenched;
    private int defendersLost;

    internal sealed class Member
    {
        internal required string Id;
        internal required string Role;
        internal required bool IsWatcher;
        internal required int HomePerchIndex;
        internal DenMemberAssignment Assignment;
        internal Vector3 WorldPosition;
        internal double WorkUntil;
        internal double Health;
        internal double MaxHealth;
        internal DenDefenderPhase Phase;
        internal double PhaseElapsed;
        internal float FacingYaw;
        internal string? TargetId;
        internal DenTargetKind? TargetKind;
        internal Vector3 LockedStrikePoint;
        internal bool ContactApplied;
        internal double WalkCycle;
    }

    internal sealed class Messenger
    {
        internal required string CarrierId;
        internal required DenMessengerKind Kind;
        internal required string TargetDenId;
        internal Vector3 StartWorld;
        internal Vector3 GoalWorld;
        internal double DispatchedAt;
        internal double DistanceTravelled;
        internal double TotalDistance;
        internal double SpeedMetresPerSecond;
        internal bool Delivered;
    }

    internal DenHouseholdState(ChaosDen den, ulong worldSeed, int denIndex, DenHouseholdSave? saved)
    {
        this.den = den;
        spec = den.Spec.Household;
        territory = spec.ResolvedTerritory;
        signals = spec.ResolvedSignals;
        vent = spec.ResolvedVentilation;

        // Isolated per-den deterministic draught phase offset (0..2 hours) so dens don't all flip in lockstep.
        ulong h = worldSeed ^ 0xD3A0_1927UL ^ ((ulong)(uint)(denIndex + 1) * 0x9E37_79B9_7F4A_7C15UL);
        h = (h ^ (h >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
        draughtPhaseOffsetHours = ((h & 0xFFFFUL) / 65536.0) * 2.0;

        int perchCount = Math.Max(1, den.Perches.Length);
        postSignalStartedAt = new double?[perchCount];
        manualPostObstructed = new bool[perchCount];
        effectivePostObstructed = new bool[perchCount];
        cachedOpenVents = den.AirVents.Length;

        if (saved is not null)
        {
            state = saved.State;
            cisternLevel = Math.Clamp(saved.CisternLevel, 0.0, 1.0);
            smokeLevel = Math.Max(0.0, saved.SmokeLevel);
            draught = saved.Draught;
            draughtOverride = saved.DraughtOverride;
            smokeOverride = saved.SmokeOverride;
            dwellStartedAt = saved.DwellStartedAt;
            warningStartedAt = saved.WarningStartedAt;
            calmSinceAt = saved.CalmSinceAt;
            openingsLostSinceAt = saved.OpeningsLostSinceAt;
            smokeClearSinceAt = saved.SmokeClearSinceAt;
            lowerPartyInformed = saved.LowerPartyInformed;
            relocatedToDenId = saved.RelocatedToDenId;

            DenCombatSpec combatSpec = spec.ResolvedCombat;
            foreach (DenMemberSave ms in saved.Members)
            {
                double defaultHp = ms.IsWatcher ? 6.0 : combatSpec.RoleFor(ms.Role).MaxHealth;
                members.Add(new Member
                {
                    Id = ms.Id,
                    Role = ms.Role,
                    IsWatcher = ms.IsWatcher,
                    HomePerchIndex = ms.HomePerchIndex,
                    Assignment = ms.Assignment,
                    WorldPosition = ms.WorldPosition,
                    WorkUntil = ms.WorkUntil,
                    Health = ms.Combat?.Health ?? defaultHp,
                    MaxHealth = ms.Combat?.MaxHealth ?? defaultHp,
                    Phase = ms.Combat?.Phase ?? DenDefenderPhase.IdleInChamber,
                    PhaseElapsed = ms.Combat?.PhaseElapsed ?? 0,
                    FacingYaw = ms.Combat?.FacingYaw ?? den.FacingOutwardYaw,
                    TargetId = ms.Combat?.TargetId,
                    TargetKind = ms.Combat?.TargetKind,
                    LockedStrikePoint = ms.Combat?.LockedStrikePoint ?? default,
                    ContactApplied = ms.Combat?.ContactApplied ?? false,
                    WalkCycle = ms.Combat?.WalkCycle ?? 0,
                });
            }
            for (int i = 0; i < Math.Min(postSignalStartedAt.Length, saved.PostSignalStartedAt.Length); i++)
                postSignalStartedAt[i] = saved.PostSignalStartedAt[i];
            for (int i = 0; i < Math.Min(manualPostObstructed.Length, saved.ManualPostObstructed.Length); i++)
                manualPostObstructed[i] = saved.ManualPostObstructed[i];

            threats.AddRange(saved.Threats);
            foreach (DenMessengerSave msg in saved.Messengers)
            {
                messengers.Add(new Messenger
                {
                    CarrierId = msg.CarrierId,
                    Kind = msg.Kind,
                    TargetDenId = msg.TargetDenId,
                    StartWorld = msg.StartWorld,
                    GoalWorld = msg.GoalWorld,
                    DispatchedAt = msg.DispatchedAt,
                    DistanceTravelled = msg.DistanceTravelled,
                    TotalDistance = msg.TotalDistance,
                    SpeedMetresPerSecond = msg.SpeedMetresPerSecond,
                    Delivered = msg.Delivered,
                });
            }

            passagesAllowed = saved.Counters.PassagesAllowed;
            warningsIssued = saved.Counters.WarningsIssued;
            warningsHeeded = saved.Counters.WarningsHeeded;
            relayBrokenCount = saved.Counters.RelayBrokenCount;
            messengersDispatched = saved.Counters.MessengersDispatched;
            messengersDelivered = saved.Counters.MessengersDelivered;
            sortiesQueued = saved.Counters.SortiesQueued;
            relocations = saved.Counters.Relocations;
            strikesLanded = saved.Counters.StrikesLanded;
            strikesInterrupted = saved.Counters.StrikesInterrupted;
            firesQuenched = saved.Counters.FiresQuenched;
            defendersLost = saved.Counters.DefendersLost;
        }
        else
        {
            state = DenAlertState.Calm;
            cisternLevel = 0.85;
            draught = DenDraughtDirection.Outward;
            InitializeDefaultRoster();
        }
    }

    internal ChaosDen Den => den;
    internal DenAlertState State => state;
    internal DenDraughtDirection Draught => draught;
    internal double CisternLevel => cisternLevel;
    internal double SmokeLevel => smokeLevel;
    internal bool LowerPartyInformed => lowerPartyInformed;
    internal string? RelocatedToDenId => relocatedToDenId;
    internal IReadOnlyList<Member> Members => members;
    internal IReadOnlyList<DenThreatMemory> Threats => threats;
    internal IReadOnlyList<Messenger> ActiveMessengers => messengers;
    internal bool HasLookTarget => hasLookTarget;
    internal Vector3 LookTargetWorld => lookTargetWorld;

    internal int PassagesAllowed => passagesAllowed;
    internal int WarningsIssued => warningsIssued;
    internal int WarningsHeeded => warningsHeeded;
    internal int RelayBrokenCount => relayBrokenCount;
    internal int MessengersDispatched => messengersDispatched;
    internal int MessengersDelivered => messengersDelivered;
    internal int SortiesQueued => sortiesQueued;
    internal int Relocations => relocations;
    internal int StrikesLanded => strikesLanded;
    internal int StrikesInterrupted => strikesInterrupted;
    internal int FiresQuenched => firesQuenched;
    internal int DefendersLost => defendersLost;

    internal int RepeatCountFor(string sourceId) => GetThreatRepeatCount(sourceId);

    internal bool ApplyDamageToMember(Member member, double damage, double now) =>
        DenLowerParty.ApplyDamage(this, member, damage, now, ref strikesInterrupted, ref defendersLost);

    internal bool TryDamageByRoleOrId(string roleOrId, double damage, double now)
    {
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            if (m.Assignment == DenMemberAssignment.Lost) continue;
            if (string.Equals(m.Id, roleOrId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(m.Role, roleOrId, StringComparison.OrdinalIgnoreCase))
            {
                return ApplyDamageToMember(m, damage, now);
            }
        }
        return false;
    }

    internal void SetSmokeOverride(double? level) => smokeOverride = level is double v ? Math.Clamp(v, 0.0, 2.0) : null;
    internal void SetDraughtOverride(DenDraughtDirection? direction) => draughtOverride = direction;
    internal void SetCisternLevel(double level) => cisternLevel = Math.Clamp(level, 0.0, 1.0);

    internal bool SetPostObstructed(int postIndex, bool obstructed)
    {
        if (postIndex < 0 || postIndex >= manualPostObstructed.Length) return false;
        manualPostObstructed[postIndex] = obstructed;
        return true;
    }

    /// <summary>Reassigns or removes the member assigned to <paramref name="postIndex"/> (for testing missing/diverted posts and debug commands).</summary>
    internal bool SetPostMemberAssignment(int postIndex, DenMemberAssignment assignment, double until = double.PositiveInfinity)
    {
        Member? m = FindMemberByHomePerch(postIndex);
        if (m is null) return false;
        m.Assignment = assignment;
        m.WorkUntil = assignment == DenMemberAssignment.WatchingPerch ? 0 : until;
        m.WorldPosition = PositionForAssignment(m);
        if (assignment != DenMemberAssignment.WatchingPerch && postIndex >= 0 && postIndex < postSignalStartedAt.Length)
            postSignalStartedAt[postIndex] = null;
        return true;
    }

    /// <summary>Returns the current amber-lining opening [0..1] for watch perch <paramref name="postIndex"/> at <paramref name="clockNow"/>.</summary>
    internal float SignalOpeningAt(int postIndex, double clockNow)
    {
        if (postIndex < 0 || postIndex >= postSignalStartedAt.Length) return 0f;
        if (postSignalStartedAt[postIndex] is not double started) return 0f;
        if (GetActiveWatcherAtPost(postIndex) is null) return 0f;

        double elapsed = clockNow - started;
        if (elapsed <= 0) return 0f;
        double openT = signals.FanOpenSeconds;
        double holdT = signals.FanHoldSeconds;
        double closeT = signals.FanCloseSeconds;
        if (elapsed >= openT + holdT + closeT) return 0f;

        float rise = SmoothStep(0f, (float)openT, (float)elapsed);
        float fall = SmoothStep(0f, (float)closeT, (float)(elapsed - holdT));
        return Math.Clamp(rise - fall, 0f, 1f);
    }

    internal Member? GetActiveWatcherAtPost(int postIndex)
    {
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            if (m.HomePerchIndex == postIndex && m.Assignment == DenMemberAssignment.WatchingPerch)
                return m;
        }
        return null;
    }

    internal bool AreOpeningsUsable(ChaosLand land)
    {
        RefreshOpeningInspection(land);
        return cachedMouthPassable && (den.AirVents.Length == 0 || cachedOpenVents > 0);
    }

    /// <summary>Accepts surviving members relocated from another den that lost its ventilation/openings.</summary>
    internal void AcceptRelocatedHousehold(IReadOnlyList<Member> incoming)
    {
        for (int i = 0; i < incoming.Count; i++)
        {
            Member src = incoming[i];
            if (src.Assignment == DenMemberAssignment.Lost) continue;
            int freePerch = src.IsWatcher ? FindVacantPerch() : -1;
            DenMemberAssignment assign = freePerch >= 0 ? DenMemberAssignment.WatchingPerch : DenMemberAssignment.InsideChamber;
            Member joined = new()
            {
                Id = src.Id,
                Role = src.Role,
                IsWatcher = src.IsWatcher,
                HomePerchIndex = freePerch,
                Assignment = assign,
                WorldPosition = freePerch >= 0 ? den.Perches[freePerch].WorldFoot : den.ChamberPoint,
            };
            members.Add(joined);
        }
    }

    /// <summary>Computes the earliest strictly-future due timestamp for this den after <paramref name="now"/>.</summary>
    internal double? NextDueAt(ChaosLand land, double now, float rainMmPerHour = 0f)
    {
        if (state == DenAlertState.Abandoned) return null;
        RefreshOpeningInspection(land);

        double? best = null;
        void Consider(double t)
        {
            if (double.IsNaN(t) || double.IsInfinity(t)) return;
            if (t <= now + 1e-6) return;
            if (!best.HasValue || t < best.Value) best = t;
        }

        // 1. Next draught flip boundary.
        if (draughtOverride is null)
        {
            double cycleHours = Math.Max(1.0, vent.DraughtFlipHours);
            double shiftedHours = (now / 3600.0) + draughtPhaseOffsetHours;
            double nextFlipHours = (Math.Floor(shiftedHours / cycleHours) + 1.0) * cycleHours - draughtPhaseOffsetHours;
            Consider(nextFlipHours * 3600.0);
        }

        // 2. Cistern threshold crossing (drain to tend threshold OR tending refill to target level).
        double rainShare = Math.Clamp(rainMmPerHour / 6.0, 0.0, 1.5);
        Member? cisternTender = FindMemberByAssignment(DenMemberAssignment.TendingCistern);
        if (cisternTender is not null)
        {
            double netRefillPerHour = vent.CisternTendRefillPerHour + vent.CisternRainRefillPerHour * rainShare - vent.CisternDrainPerHour;
            if (netRefillPerHour > 1e-6 && cisternLevel < vent.CisternTargetLevel)
            {
                double tTarget = now + ((vent.CisternTargetLevel - cisternLevel) / netRefillPerHour) * 3600.0;
                Consider(Math.Max(tTarget, cisternTender.WorkUntil));
            }
            else if (cisternTender.WorkUntil > now + 1e-6)
            {
                Consider(cisternTender.WorkUntil);
            }
        }
        else if (state == DenAlertState.Calm)
        {
            double netDrainPerHour = vent.CisternDrainPerHour - vent.CisternRainRefillPerHour * rainShare;
            if (netDrainPerHour > 1e-6 && cisternLevel > vent.CisternTendThreshold)
            {
                double tTend = now + ((cisternLevel - vent.CisternTendThreshold) / netDrainPerHour) * 3600.0;
                Consider(tTend);
            }
        }

        // 3. Vent clearing completion.
        Member? ventClearer = FindMemberByAssignment(DenMemberAssignment.ClearingOpening);
        if (ventClearer is not null && ventClearer.WorkUntil > now + 1e-6)
            Consider(ventClearer.WorkUntil);

        // 4. Relocation grace expiry when all openings are lost.
        bool openingsLost = !cachedMouthPassable || (den.AirVents.Length > 0 && cachedOpenVents == 0);
        if (openingsLost && vent.RelocateWhenVentsBlocked)
        {
            double lostSince = openingsLostSinceAt ?? now;
            Consider(lostSince + vent.RelocationGraceSeconds);
        }

        // 5. Threat memory expiry.
        for (int i = 0; i < threats.Count; i++)
            Consider(threats[i].RememberedUntil);

        // 6. Active physical messenger arrivals.
        for (int i = 0; i < messengers.Count; i++)
        {
            Messenger msg = messengers[i];
            if (msg.Delivered || msg.SpeedMetresPerSecond <= 1e-5) continue;
            double remaining = Math.Max(0.0, msg.TotalDistance - msg.DistanceTravelled);
            Consider(now + remaining / msg.SpeedMetresPerSecond);
        }

        // 7. Signal relay handoffs, lower-mouth visual confirmation, and broken-relay dispatch.
        if (warningStartedAt is double warnStart)
        {
            for (int prev = 0; prev < postSignalStartedAt.Length - 1; prev++)
            {
                if (postSignalStartedAt[prev] is double prevT && !postSignalStartedAt[prev + 1].HasValue)
                    Consider(prevT + signals.RelayDelaySeconds);
            }
            if (!lowerPartyInformed)
            {
                for (int p = 1; p < postSignalStartedAt.Length; p++)
                    if (postSignalStartedAt[p] is double flashedAt)
                        Consider(flashedAt + 0.30);
                Consider(warnStart + signals.RelayDelaySeconds + 0.35);
            }
            Consider(warnStart + signals.WarningEscalationSeconds);
        }

        // 8. Dwell, smoke clear, and stand-down timers.
        if (dwellStartedAt is double dwellStart)
        {
            Consider(dwellStart + territory.WarningDwellSeconds * territory.RepeatThreatDwellScale);
            Consider(dwellStart + territory.WarningDwellSeconds);
        }
        if (smokeClearSinceAt is double smokeClr)
            Consider(smokeClr + vent.SmokeClearSeconds);
        if (calmSinceAt is double calmAt)
            Consider(calmAt + territory.StandDownSeconds);

        return best;
    }

    /// <summary>
    /// Advances this household from <paramref name="fromNow"/> to <paramref name="targetNow"/> in exact due order:
    /// long jumps split cleanly at every internal threshold/event timestamp so long jumps, short steps, and
    /// save/reload produce equivalent results.
    /// </summary>
    internal void AdvanceTo(
        ChaosLand land,
        DenSimulation sim,
        double fromNow,
        double targetNow,
        Vector3? travellerWorld,
        string travellerId,
        ReadOnlySpan<DenSmokeSource> smokeSources,
        float rainMmPerHour,
        Func<Vector3, Vector3, bool>? isLineOfSightClear,
        ReadOnlySpan<DenCombatTarget> combatTargets,
        Func<Vector3, Vector3, float, Vector3>? stepOnGround,
        List<DenCombatEffect> outEffects)
    {
        if (state == DenAlertState.Abandoned) return;

        // Stamp any newly-observed opening loss at the start of the interval (fromNow) rather than the end,
        // so blocking vents right before a 300 s jump starts the relocation grace timer at the exact same moment as 1 s steps.
        RefreshOpeningInspection(land);
        bool openingsLostAtStart = !cachedMouthPassable || (den.AirVents.Length > 0 && cachedOpenVents == 0);
        if (openingsLostAtStart && openingsLostSinceAt is null)
            openingsLostSinceAt = fromNow;

        double cur = fromNow;
        if (targetNow <= cur + 1e-9)
        {
            StepSlice(land, sim, targetNow, 0.0, travellerWorld, travellerId, smokeSources, rainMmPerHour, isLineOfSightClear, combatTargets, stepOnGround, outEffects);
            return;
        }

        const int maxSlices = 512;
        int slices = 0;
        while (cur < targetNow - 1e-9 && state != DenAlertState.Abandoned && slices < maxSlices)
        {
            slices++;
            double? due = NextDueAt(land, cur, rainMmPerHour);
            double next = due is double d && d < targetNow ? d : targetNow;

            // If defenders are actively walking/fighting in a live sortie, keep motion slices <= 0.10 s for accurate contact.
            if (HasActiveCombatMotion() && next - cur > 0.10)
                next = Math.Min(targetNow, cur + 0.10);

            double sliceDt = Math.Max(0.0, next - cur);
            cur = next;
            StepSlice(land, sim, cur, sliceDt, travellerWorld, travellerId, smokeSources, rainMmPerHour, isLineOfSightClear, combatTargets, stepOnGround, outEffects);
        }

        if (cur < targetNow - 1e-9 && state != DenAlertState.Abandoned)
            StepSlice(land, sim, targetNow, targetNow - cur, travellerWorld, travellerId, smokeSources, rainMmPerHour, isLineOfSightClear, combatTargets, stepOnGround, outEffects);
    }

    private bool HasActiveCombatMotion()
    {
        if (!lowerPartyInformed && state == DenAlertState.Calm) return false;
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            if (!m.IsWatcher && m.Phase is not (DenDefenderPhase.IdleInChamber or DenDefenderPhase.StagingAtMouth))
                return true;
        }
        return state is DenAlertState.SortieReady or DenAlertState.SmokeHazard;
    }

    private void StepSlice(
        ChaosLand land,
        DenSimulation sim,
        double now,
        double dt,
        Vector3? travellerWorld,
        string travellerId,
        ReadOnlySpan<DenSmokeSource> smokeSources,
        float rainMmPerHour,
        Func<Vector3, Vector3, bool>? isLineOfSightClear,
        ReadOnlySpan<DenCombatTarget> combatTargets,
        Func<Vector3, Vector3, float, Vector3>? stepOnGround,
        List<DenCombatEffect> outEffects)
    {
        if (state == DenAlertState.Abandoned) return;

        // 1. Prune expired threat memory.
        for (int i = threats.Count - 1; i >= 0; i--)
        {
            if (now > threats[i].RememberedUntil)
                threats.RemoveAt(i);
        }

        // 2. Refresh real voxel opening passability (cached by ChaosLand.EditVersion).
        RefreshOpeningInspection(land);

        // 3. Update paired air-mouth draught direction from the single world clock (or override).
        if (draughtOverride is DenDraughtDirection forced)
        {
            draught = forced;
        }
        else
        {
            double cycleHours = Math.Max(1.0, vent.DraughtFlipHours);
            double hours = (now / 3600.0) + draughtPhaseOffsetHours;
            int half = ((int)Math.Floor(hours / cycleHours)) & 1;
            draught = half == 0 ? DenDraughtDirection.Outward : DenDraughtDirection.Inward;
        }

        // 4. Advance cistern level (drain + rain + active cistern tending).
        double dtHours = dt / 3600.0;
        double rainShare = Math.Clamp(rainMmPerHour / 6.0, 0.0, 1.5);
        cisternLevel = Math.Clamp(
            cisternLevel - vent.CisternDrainPerHour * dtHours + vent.CisternRainRefillPerHour * rainShare * dtHours,
            0.0,
            1.0);

        Member? cisternTender = FindMemberByAssignment(DenMemberAssignment.TendingCistern);
        if (cisternTender is not null)
        {
            cisternLevel = Math.Clamp(cisternLevel + vent.CisternTendRefillPerHour * dtHours, 0.0, 1.0);
            cisternTender.WorldPosition = den.CisternPoint;
            if (cisternLevel >= vent.CisternTargetLevel - 1e-6 && now >= cisternTender.WorkUntil - 1e-6)
                ReturnToHomeDuty(cisternTender);
        }
        else if (cisternLevel <= vent.CisternTendThreshold + 1e-6 && state == DenAlertState.Calm)
        {
            Member? candidate = PickDivertableWatcher();
            if (candidate is not null)
            {
                candidate.Assignment = DenMemberAssignment.TendingCistern;
                candidate.WorkUntil = now + 30.0;
                candidate.WorldPosition = den.CisternPoint;
            }
        }

        // 5. Handle damaged/blocked air vents & relocation when all openings are lost.
        bool openingsLost = !cachedMouthPassable || (den.AirVents.Length > 0 && cachedOpenVents == 0);
        bool partialVentDamage = !openingsLost && den.AirVents.Length > 0 && cachedOpenVents < den.AirVents.Length;

        Member? ventClearer = FindMemberByAssignment(DenMemberAssignment.ClearingOpening);
        if (ventClearer is not null && !partialVentDamage && !openingsLost && now >= ventClearer.WorkUntil)
        {
            ReturnToHomeDuty(ventClearer);
            ventClearer = null;
        }
        if (partialVentDamage && ventClearer is null)
        {
            Member? candidate = PickDivertableWatcher();
            if (candidate is not null)
            {
                candidate.Assignment = DenMemberAssignment.ClearingOpening;
                candidate.WorkUntil = now + vent.VentClearWorkSeconds;
                candidate.WorldPosition = den.AirVents.Length > 0 ? den.AirVents[0].SurfaceMouthWorld : den.MouthPoint;
                RecordThreat("den-vent-block", DenThreatKind.OpeningDamage, candidate.WorldPosition, now);
            }
        }

        if (openingsLost)
        {
            openingsLostSinceAt ??= now;
            RecordThreat("den-opening-lost", DenThreatKind.OpeningDamage, den.MouthPoint, now);
            if (vent.RelocateWhenVentsBlocked && now - openingsLostSinceAt.Value >= vent.RelocationGraceSeconds - 1e-6)
            {
                DenHouseholdState? destination = sim.FindRelocationTarget(this);
                if (destination is not null)
                {
                    destination.AcceptRelocatedHousehold(members);
                    for (int i = 0; i < members.Count; i++)
                    {
                        if (members[i].Assignment != DenMemberAssignment.Lost)
                            members[i].Assignment = DenMemberAssignment.Relocating;
                    }
                    Array.Clear(postSignalStartedAt);
                    messengers.Clear();
                    relocatedToDenId = destination.Den.Id;
                    state = DenAlertState.Abandoned;
                    lowerPartyInformed = false;
                    relocations++;
                    return;
                }
                else
                {
                    // No alternate den available on this seed; stay relocating/dormant without crashing.
                    state = DenAlertState.Relocating;
                }
            }
        }
        else
        {
            openingsLostSinceAt = null;
            if (state == DenAlertState.Relocating)
                state = DenAlertState.Calm;
        }

        // 6. Advance any physical messengers currently running along ReturnPath (or between dens).
        AdvanceMessengers(now, dt);

        // 7. Evaluate smoke / fire drawing inward through the paired openings.
        EvaluateSmoke(smokeSources, out double measuredSmoke, out Vector3 smokeSourceWorld, out string smokeSourceId, out bool smokeIsFire);
        smokeLevel = measuredSmoke;
        bool smokeHazardNow = smokeLevel >= vent.SmokeThreshold;
        if (smokeHazardNow)
        {
            smokeClearSinceAt = null;
            RecordThreat(smokeSourceId, smokeIsFire ? DenThreatKind.Fire : DenThreatKind.Smoke, smokeSourceWorld, now);
            lookTargetWorld = smokeSourceWorld;
            hasLookTarget = true;
            if (state is DenAlertState.Calm or DenAlertState.Warning)
            {
                state = DenAlertState.SmokeHazard;
                BeginWarningOrRelay(now, smokeSourceWorld, isLineOfSightClear);
            }
            else
            {
                UpdateRelayAndMessengers(now, isLineOfSightClear);
            }
        }
        else if (state == DenAlertState.SmokeHazard)
        {
            smokeClearSinceAt ??= now;
            UpdateRelayAndMessengers(now, isLineOfSightClear);
            if (now - smokeClearSinceAt.Value >= vent.SmokeClearSeconds)
            {
                StandDown(now);
            }
        }

        // 8. Evaluate traveller territory, safe passage, observable warning, heeding, and stand-down.
        EvaluateTraveller(now, travellerWorld, travellerId, smokeHazardNow, isLineOfSightClear);

        // 9. Advance live lower-party AI & combat (Tongs, Crook, Smother) with slope-aware movement, tells, contact, and retreat.
        if (combatTargets.IsEmpty && travellerWorld is Vector3 tPos && state == DenAlertState.SortieReady)
        {
            fallbackTarget[0] = new DenCombatTarget(travellerId, DenTargetKind.Intruder, tPos);
            DenLowerParty.StepDefenders(this, now, dt, fallbackTarget, stepOnGround, outEffects, ref strikesLanded, ref firesQuenched);
        }
        else
        {
            DenLowerParty.StepDefenders(this, now, dt, combatTargets, stepOnGround, outEffects, ref strikesLanded, ref firesQuenched);
        }
    }

    private void EvaluateSmoke(
        ReadOnlySpan<DenSmokeSource> smokeSources,
        out double totalSmoke,
        out Vector3 dominantPos,
        out string dominantId,
        out bool isFire)
    {
        dominantPos = den.MouthPoint;
        dominantId = "smoke-hazard";
        isFire = false;

        if (smokeOverride is double forced)
        {
            // When draught is outward, mild exterior smoke blows clear; high direct smoke still reaches the mouth.
            totalSmoke = draught == DenDraughtDirection.Inward ? forced : forced * 0.30;
            dominantPos = den.ApproachPoint;
            dominantId = "debug-smoke";
            return;
        }

        totalSmoke = 0.0;
        double bestContribution = 0.0;
        double radius = vent.SmokeSenseRadius;
        double radiusSq = radius * radius;
        double draughtWeight = draught == DenDraughtDirection.Inward ? 1.0 : 0.28;

        for (int i = 0; i < smokeSources.Length; i++)
        {
            DenSmokeSource src = smokeSources[i];
            if (src.Intensity <= 0f) continue;

            // Check distance to lower mouth AND each upper air crevice mouth.
            double bestDistSq = DistanceSq(src.WorldPosition, den.MouthPoint);
            for (int v = 0; v < den.AirVents.Length; v++)
            {
                double vd2 = DistanceSq(src.WorldPosition, den.AirVents[v].SurfaceMouthWorld);
                if (vd2 < bestDistSq) bestDistSq = vd2;
            }
            if (bestDistSq > radiusSq) continue;

            double dist = Math.Sqrt(bestDistSq);
            double falloff = 1.0 - (dist / radius);
            // Very close fire right in the mouth (< 6 m) is always dangerous regardless of draught direction.
            double localWeight = dist < 6.0 ? 1.0 : draughtWeight;
            double contribution = src.Intensity * falloff * localWeight;
            totalSmoke += contribution;
            if (contribution > bestContribution)
            {
                bestContribution = contribution;
                dominantPos = src.WorldPosition;
                dominantId = string.IsNullOrEmpty(src.SourceId) ? "world-fire" : src.SourceId;
                isFire = src.IsFire;
            }
        }
    }

    private void EvaluateTraveller(
        double now,
        Vector3? travellerWorld,
        string travellerId,
        bool smokeHazardNow,
        Func<Vector3, Vector3, bool>? isLineOfSightClear)
    {
        if (travellerWorld is not Vector3 pos)
        {
            dwellStartedAt = null;
            if (!smokeHazardNow && state is DenAlertState.Warning or DenAlertState.Alerted or DenAlertState.SortieReady)
            {
                calmSinceAt ??= now;
                UpdateRelayAndMessengers(now, isLineOfSightClear);
                if (now - calmSinceAt.Value >= territory.StandDownSeconds)
                    StandDown(now);
            }
            return;
        }

        double distSq = DistanceSq(pos, den.MouthPoint);
        bool inPass = distSq <= territory.PassRadius * territory.PassRadius;
        if (inPass && !smokeHazardNow)
        {
            lookTargetWorld = pos;
            hasLookTarget = true;
        }
        else if (!smokeHazardNow)
        {
            hasLookTarget = false;
        }

        den.LocalFromWorld(pos.X, pos.Z, out double u, out double w);
        // Approach strip lies in front of the lower mouth (negative w = outward toward approach road).
        bool inApproach = Math.Abs(u) <= territory.ApproachHalfWidth
            && w >= -territory.ApproachFrontMetres
            && w <= territory.ApproachBehindMetres;
        bool retreatedClear = Math.Sqrt(distSq) >= territory.RetreatRadius
            || (Math.Abs(u) > territory.ApproachHalfWidth + 4.0 && !inApproach);

        if (inPass)
        {
            travellerWasInPass = true;
        }
        else if (travellerWasInPass)
        {
            if (!travellerWarnedThisVisit)
                passagesAllowed++;
            travellerWasInPass = false;
            travellerWarnedThisVisit = false;
        }

        // If no watcher is actively watching any perch, an intruder on the approach is NOT spotted from the ridge!
        int leadWatcherPost = FindLeadSpottingPost();
        if (leadWatcherPost < 0)
        {
            dwellStartedAt = null;
            if (!smokeHazardNow && state is DenAlertState.Warning or DenAlertState.Alerted or DenAlertState.SortieReady)
            {
                UpdateRelayAndMessengers(now, isLineOfSightClear);
                calmSinceAt ??= now;
                if (now - calmSinceAt.Value >= territory.StandDownSeconds)
                    StandDown(now);
            }
            return;
        }

        if (smokeHazardNow)
        {
            // Smoke hazard already drives alert/relay; still record intruder if they press right into the mouth.
            if (inApproach) RecordThreat(travellerId, DenThreatKind.Intruder, pos, now);
            return;
        }

        if (state == DenAlertState.Calm)
        {
            if (!inApproach)
            {
                dwellStartedAt = null;
                return;
            }

            dwellStartedAt ??= now;
            double requiredDwell = territory.WarningDwellSeconds;
            if (GetThreatRepeatCount(travellerId) >= 1)
                requiredDwell *= territory.RepeatThreatDwellScale;

            if (now - dwellStartedAt.Value >= requiredDwell)
            {
                dwellStartedAt = null;
                travellerWarnedThisVisit = true;
                RecordThreat(travellerId, DenThreatKind.Intruder, pos, now);
                state = DenAlertState.Warning;
                BeginWarningOrRelay(now, pos, isLineOfSightClear);
            }
            return;
        }

        // Active Warning / Alerted / SortieReady handling.
        UpdateRelayAndMessengers(now, isLineOfSightClear);

        if (retreatedClear)
        {
            // Traveller heeded the warning and backed clear!
            if (state == DenAlertState.Warning && !lowerPartyInformed)
            {
                warningsHeeded++;
                StandDown(now);
                return;
            }

            calmSinceAt ??= now;
            if (now - calmSinceAt.Value >= territory.StandDownSeconds)
            {
                if (state != DenAlertState.SortieReady)
                    warningsHeeded++;
                StandDown(now);
            }
            return;
        }

        calmSinceAt = null;
        if (inApproach)
        {
            RecordThreat(travellerId, DenThreatKind.Intruder, pos, now);
            // Escalate from Warning -> Alerted -> SortieReady ONLY once lower party is actually informed!
            if (warningStartedAt is double started && now - started >= signals.WarningEscalationSeconds)
            {
                if (lowerPartyInformed && HasReadyDefender())
                {
                    if (state != DenAlertState.SortieReady)
                    {
                        state = DenAlertState.SortieReady;
                        sortiesQueued++;
                    }
                }
                else if (state == DenAlertState.Warning)
                {
                    state = DenAlertState.Alerted;
                }
            }
        }
    }

    private void BeginWarningOrRelay(double now, Vector3 threatWorld, Func<Vector3, Vector3, bool>? isLineOfSightClear)
    {
        int spotter = FindLeadSpottingPost();
        if (spotter < 0) return;

        warningsIssued++;
        warningStartedAt = now;
        calmSinceAt = null;
        Array.Clear(postSignalStartedAt);
        postSignalStartedAt[spotter] = now;
        UpdateRelayAndMessengers(now, isLineOfSightClear);
    }

    /// <summary>
    /// Propagates the amber-lining flash strictly across occupied, unobstructed posts.
    /// When the relay link to the lower mouth is broken (missing or obstructed post), dispatches
    /// a real physical messenger along <see cref="ChaosDen.ReturnPath"/> instead of updating omnisciently.
    /// </summary>
    private void UpdateRelayAndMessengers(double now, Func<Vector3, Vector3, bool>? isLineOfSightClear)
    {
        if (warningStartedAt is null) return;

        // Refresh obstruction flags for each perch.
        for (int i = 0; i < effectivePostObstructed.Length; i++)
            effectivePostObstructed[i] = manualPostObstructed[i];

        // Propagate along ordered perches: 0 -> 1 -> 2.
        for (int prev = 0; prev < postSignalStartedAt.Length - 1; prev++)
        {
            if (postSignalStartedAt[prev] is not double prevStarted) continue;
            if (GetActiveWatcherAtPost(prev) is null) continue;

            int next = prev + 1;
            if (postSignalStartedAt[next].HasValue) continue;
            if (now - prevStarted < signals.RelayDelaySeconds) continue;

            bool nextOccupied = GetActiveWatcherAtPost(next) is not null;
            bool sightClear = nextOccupied && IsSightClearBetweenPosts(prev, next, isLineOfSightClear);
            if (!sightClear)
            {
                if (nextOccupied) effectivePostObstructed[next] = true;
                continue;
            }

            postSignalStartedAt[next] = prevStarted + signals.RelayDelaySeconds;
        }

        // Check whether an answering post (preferring Post 1, then Post 2) has flashed AND has unobstructed sight to the lower mouth.
        if (!lowerPartyInformed)
        {
            bool visualDelivered = false;
            for (int p = 1; p < postSignalStartedAt.Length; p++)
            {
                if (postSignalStartedAt[p] is not double flashedAt) continue;
                if (now < flashedAt + 0.30) continue; // Wait until the answering fan has visibly opened.
                if (GetActiveWatcherAtPost(p) is null) continue;
                if (!IsSightClearToMouth(p, isLineOfSightClear))
                {
                    effectivePostObstructed[p] = true;
                    continue;
                }
                visualDelivered = true;
                break;
            }

            if (visualDelivered)
            {
                lowerPartyInformed = true;
            }
            else if (now - warningStartedAt.Value >= signals.RelayDelaySeconds + 0.35
                && !HasActiveMessenger(DenMessengerKind.WarnLowerMouth))
            {
                // Visual relay failed (answering post missing or obstructed!) -> dispatch a physical runner!
                relayBrokenCount++;
                DispatchMessengerToMouth(now);
            }
        }
    }

    private void DispatchMessengerToMouth(double now)
    {
        // Pick an available watching member (preferring outer post, else the spotter itself) to run down ReturnPath.
        Member? runner = null;
        for (int p = postSignalStartedAt.Length - 1; p >= 0; p--)
        {
            Member? candidate = GetActiveWatcherAtPost(p);
            if (candidate is not null) { runner = candidate; break; }
        }
        if (runner is null) return;

        Vector3 start = runner.WorldPosition;
        Vector3 goal = den.MouthPoint;
        double dist = Math.Max(4.0, PolylineLength(start, den.ReturnPath, goal));

        runner.Assignment = DenMemberAssignment.CarryingMessage;
        runner.WorkUntil = now + (dist / Math.Max(0.5, signals.MessengerSpeedMetresPerSecond));
        if (runner.HomePerchIndex >= 0 && runner.HomePerchIndex < postSignalStartedAt.Length)
            postSignalStartedAt[runner.HomePerchIndex] = null;

        messengers.Add(new Messenger
        {
            CarrierId = runner.Id,
            Kind = DenMessengerKind.WarnLowerMouth,
            TargetDenId = den.Id,
            StartWorld = start,
            GoalWorld = goal,
            DispatchedAt = now,
            DistanceTravelled = 0.0,
            TotalDistance = dist,
            SpeedMetresPerSecond = signals.MessengerSpeedMetresPerSecond,
            Delivered = false,
        });
        messengersDispatched++;
    }

    private void AdvanceMessengers(double now, double dt)
    {
        for (int i = messengers.Count - 1; i >= 0; i--)
        {
            Messenger msg = messengers[i];
            Member? carrier = FindMemberById(msg.CarrierId);
            if (carrier is null || carrier.Assignment == DenMemberAssignment.Lost)
            {
                messengers.RemoveAt(i);
                continue;
            }

            msg.DistanceTravelled += msg.SpeedMetresPerSecond * dt;
            double frac = msg.TotalDistance > 1e-3 ? Math.Clamp(msg.DistanceTravelled / msg.TotalDistance, 0.0, 1.0) : 1.0;
            carrier.WorldPosition = Vector3.Lerp(msg.StartWorld, msg.GoalWorld, (float)frac);

            if (frac >= 1.0)
            {
                msg.Delivered = true;
                messengersDelivered++;
                if (msg.Kind == DenMessengerKind.WarnLowerMouth && state != DenAlertState.Calm)
                    lowerPartyInformed = true;
                ReturnToHomeDuty(carrier);
                messengers.RemoveAt(i);
            }
        }
    }

    private void StandDown(double now)
    {
        state = DenAlertState.Calm;
        dwellStartedAt = null;
        warningStartedAt = null;
        calmSinceAt = null;
        smokeClearSinceAt = null;
        lowerPartyInformed = false;
        Array.Clear(postSignalStartedAt);

        // Recall any in-flight lower-mouth messengers back to their home watch perches.
        for (int i = messengers.Count - 1; i >= 0; i--)
        {
            if (messengers[i].Kind != DenMessengerKind.WarnLowerMouth) continue;
            if (FindMemberById(messengers[i].CarrierId) is Member carrier)
                ReturnToHomeDuty(carrier);
            messengers.RemoveAt(i);
        }
        SyncDefenderPositions();
    }

    private void SyncDefenderPositions()
    {
        bool alertLower = lowerPartyInformed && state is DenAlertState.Warning or DenAlertState.Alerted or DenAlertState.SortieReady or DenAlertState.SmokeHazard;
        int readySlot = 0;
        for (int i = 0; i < members.Count; i++)
        {
            Member m = members[i];
            if (m.IsWatcher || m.Assignment is DenMemberAssignment.Lost or DenMemberAssignment.Relocating or DenMemberAssignment.CarryingMessage)
                continue;

            if (alertLower)
            {
                m.Assignment = DenMemberAssignment.ReadyAtMouth;
                double lateral = (readySlot - 1) * 1.15;
                m.WorldPosition = den.WorldFromLocal(lateral, 0, 0.75);
                readySlot++;
            }
            else
            {
                m.Assignment = DenMemberAssignment.InsideChamber;
                double lateral = (readySlot - 1) * 1.35;
                m.WorldPosition = den.ChamberPoint + new Vector3((float)(den.RightX * lateral), 0, (float)(den.RightZ * lateral));
                readySlot++;
            }
        }
    }

    private bool IsSightClearBetweenPosts(int a, int b, Func<Vector3, Vector3, bool>? losCheck)
    {
        if (manualPostObstructed[a] || manualPostObstructed[b]) return false;
        Vector3 pa = den.Perches[a].WorldFoot + new Vector3(0, 2.2f, 0);
        Vector3 pb = den.Perches[b].WorldFoot + new Vector3(0, 2.2f, 0);
        if (Vector3.DistanceSquared(pa, pb) > signals.MaxRelaySightMetres * signals.MaxRelaySightMetres) return false;
        return losCheck is null || losCheck(pa, pb);
    }

    private bool IsSightClearToMouth(int postIndex, Func<Vector3, Vector3, bool>? losCheck)
    {
        if (manualPostObstructed[postIndex]) return false;
        Vector3 pEye = den.Perches[postIndex].WorldFoot + new Vector3(0, 2.5f, 0);
        // Sightline to the open lower approach apron clear of the rocky brow overhang so the lower party sees the skyline flash.
        Vector3 mouthLookout = den.ApproachPoint + new Vector3(0, 1.8f, 0);
        return losCheck is null || losCheck(pEye, mouthLookout);
    }

    private void RefreshOpeningInspection(ChaosLand land)
    {
        long ver = land.EditVersion;
        if (ver == cachedEditVersion) return;
        cachedEditVersion = ver;
        DenInspectionSnapshot snap = den.InspectRuntime(land);
        cachedMouthPassable = snap.MouthPassable;
        cachedOpenVents = snap.OpenAirVents;
    }

    private void InitializeDefaultRoster()
    {
        DenCombatSpec combatSpec = spec.ResolvedCombat;
        int perchCount = den.Perches.Length;
        for (int i = 0; i < spec.Watchers.Length; i++)
        {
            string role = spec.Watchers[i];
            int perchIdx = i < perchCount ? i : -1;
            members.Add(new Member
            {
                Id = $"{den.Id}:w{i + 1}:{role}",
                Role = role,
                IsWatcher = true,
                HomePerchIndex = perchIdx,
                Assignment = perchIdx >= 0 ? DenMemberAssignment.WatchingPerch : DenMemberAssignment.InsideChamber,
                WorldPosition = perchIdx >= 0 ? den.Perches[perchIdx].WorldFoot : den.ChamberPoint,
                Health = 6.0,
                MaxHealth = 6.0,
                FacingYaw = perchIdx >= 0 ? den.Perches[perchIdx].FacingYaw : den.FacingOutwardYaw,
            });
        }
        for (int i = 0; i < spec.Defenders.Length; i++)
        {
            string role = spec.Defenders[i];
            double hp = combatSpec.RoleFor(role).MaxHealth;
            double lateral = (i - 1) * 1.35;
            members.Add(new Member
            {
                Id = $"{den.Id}:d{i + 1}:{role}",
                Role = role,
                IsWatcher = false,
                HomePerchIndex = -1,
                Assignment = DenMemberAssignment.InsideChamber,
                WorldPosition = den.ChamberPoint + new Vector3((float)(den.RightX * lateral), 0, (float)(den.RightZ * lateral)),
                Health = hp,
                MaxHealth = hp,
                Phase = DenDefenderPhase.IdleInChamber,
                FacingYaw = den.FacingOutwardYaw,
            });
        }
    }

    private void RecordThreat(string sourceId, DenThreatKind kind, Vector3 pos, double now)
    {
        double until = now + territory.ThreatMemorySeconds;
        for (int i = 0; i < threats.Count; i++)
        {
            DenThreatMemory existing = threats[i];
            if (!string.Equals(existing.SourceId, sourceId, StringComparison.OrdinalIgnoreCase) || existing.Kind != kind)
                continue;
            // Count a new repeat incident if separated by at least 20 seconds from the last sighting.
            int repeats = now - existing.LastSeenAt >= 20.0 ? existing.RepeatCount + 1 : existing.RepeatCount;
            threats[i] = existing with
            {
                LastPosition = pos,
                LastSeenAt = now,
                RepeatCount = repeats,
                RememberedUntil = until,
            };
            return;
        }
        threats.Add(new DenThreatMemory(sourceId, kind, pos, now, now, 1, until));
    }

    private int GetThreatRepeatCount(string sourceId)
    {
        for (int i = 0; i < threats.Count; i++)
            if (string.Equals(threats[i].SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                return threats[i].RepeatCount;
        return 0;
    }

    private int FindLeadSpottingPost()
    {
        for (int i = 0; i < postSignalStartedAt.Length; i++)
            if (GetActiveWatcherAtPost(i) is not null && !manualPostObstructed[i])
                return i;
        return -1;
    }

    private int FindVacantPerch()
    {
        for (int p = 0; p < den.Perches.Length; p++)
            if (GetActiveWatcherAtPost(p) is null)
                return p;
        return -1;
    }

    private Member? PickDivertableWatcher()
    {
        // Divert outermost perches first (fold -> reed -> sill) so the lead lip watcher stays longest.
        for (int p = den.Perches.Length - 1; p >= 0; p--)
        {
            Member? m = GetActiveWatcherAtPost(p);
            if (m is not null) return m;
        }
        return null;
    }

    private Member? FindMemberByHomePerch(int perchIndex)
    {
        for (int i = 0; i < members.Count; i++)
            if (members[i].HomePerchIndex == perchIndex)
                return members[i];
        return null;
    }

    private Member? FindMemberByAssignment(DenMemberAssignment assignment)
    {
        for (int i = 0; i < members.Count; i++)
            if (members[i].Assignment == assignment)
                return members[i];
        return null;
    }

    private Member? FindMemberById(string id)
    {
        for (int i = 0; i < members.Count; i++)
            if (string.Equals(members[i].Id, id, StringComparison.Ordinal))
                return members[i];
        return null;
    }

    private bool HasReadyDefender()
    {
        for (int i = 0; i < members.Count; i++)
            if (!members[i].IsWatcher && members[i].Assignment is DenMemberAssignment.InsideChamber or DenMemberAssignment.ReadyAtMouth)
                return true;
        return false;
    }

    private bool HasActiveMessenger(DenMessengerKind kind)
    {
        for (int i = 0; i < messengers.Count; i++)
            if (messengers[i].Kind == kind && !messengers[i].Delivered)
                return true;
        return false;
    }

    private void ReturnToHomeDuty(Member m)
    {
        if (m.Assignment == DenMemberAssignment.Lost) return;
        m.WorkUntil = 0;
        if (m.IsWatcher && m.HomePerchIndex >= 0 && m.HomePerchIndex < den.Perches.Length)
        {
            m.Assignment = DenMemberAssignment.WatchingPerch;
            m.WorldPosition = den.Perches[m.HomePerchIndex].WorldFoot;
        }
        else
        {
            m.Assignment = DenMemberAssignment.InsideChamber;
            m.WorldPosition = den.ChamberPoint;
        }
    }

    private Vector3 PositionForAssignment(Member m) => m.Assignment switch
    {
        DenMemberAssignment.WatchingPerch when m.HomePerchIndex >= 0 && m.HomePerchIndex < den.Perches.Length => den.Perches[m.HomePerchIndex].WorldFoot,
        DenMemberAssignment.TendingCistern => den.CisternPoint,
        DenMemberAssignment.ClearingOpening => den.AirVents.Length > 0 ? den.AirVents[0].SurfaceMouthWorld : den.MouthPoint,
        DenMemberAssignment.ReadyAtMouth => den.MouthPoint,
        _ => den.ChamberPoint,
    };

    internal DenHouseholdSave Save() => new(
        DenId: den.Id,
        State: state,
        CisternLevel: cisternLevel,
        SmokeLevel: smokeLevel,
        Draught: draught,
        DraughtOverride: draughtOverride,
        SmokeOverride: smokeOverride,
        DwellStartedAt: dwellStartedAt,
        WarningStartedAt: warningStartedAt,
        CalmSinceAt: calmSinceAt,
        OpeningsLostSinceAt: openingsLostSinceAt,
        SmokeClearSinceAt: smokeClearSinceAt,
        LowerPartyInformed: lowerPartyInformed,
        RelocatedToDenId: relocatedToDenId,
        Members: [.. members.Select(m => new DenMemberSave(
            m.Id, m.Role, m.IsWatcher, m.HomePerchIndex, m.Assignment, m.WorldPosition, m.WorkUntil,
            new DenDefenderCombatSave(m.Health, m.MaxHealth, m.Phase, m.PhaseElapsed, m.FacingYaw, m.TargetId, m.TargetKind, m.LockedStrikePoint, m.ContactApplied, m.WalkCycle)))],
        PostSignalStartedAt: [.. postSignalStartedAt],
        ManualPostObstructed: [.. manualPostObstructed],
        Threats: [.. threats],
        Messengers: [.. messengers.Select(m => new DenMessengerSave(m.CarrierId, m.Kind, m.TargetDenId, m.StartWorld, m.GoalWorld, m.DispatchedAt, m.DistanceTravelled, m.TotalDistance, m.SpeedMetresPerSecond, m.Delivered))],
        Counters: new DenCountersSave(passagesAllowed, warningsIssued, warningsHeeded, relayBrokenCount, messengersDispatched, messengersDelivered, sortiesQueued, relocations, strikesLanded, strikesInterrupted, firesQuenched, defendersLost));

    internal DenHouseholdSnapshot Snapshot(double clockNow)
    {
        DenPostSnapshot[] posts = new DenPostSnapshot[den.Perches.Length];
        int watching = 0;
        for (int i = 0; i < den.Perches.Length; i++)
        {
            Member? occupant = GetActiveWatcherAtPost(i);
            if (occupant is not null) watching++;
            posts[i] = new DenPostSnapshot(
                Index: i,
                Role: den.Perches[i].Role,
                OccupiedBy: occupant?.Id,
                Obstructed: effectivePostObstructed[i] || manualPostObstructed[i],
                SignalOpening: SignalOpeningAt(i, clockNow),
                WorldFoot: den.Perches[i].WorldFoot);
        }

        int alive = 0;
        for (int i = 0; i < members.Count; i++)
            if (members[i].Assignment != DenMemberAssignment.Lost)
                alive++;

        return new DenHouseholdSnapshot(
            DenId: den.Id,
            State: state.ToString(),
            Draught: draught.ToString(),
            SmokeLevel: smokeLevel,
            CisternLevel: cisternLevel,
            LowerPartyInformed: lowerPartyInformed,
            RelocatedToDenId: relocatedToDenId,
            AliveMembers: alive,
            WatchingCount: watching,
            Members: [.. members.Select(m => new DenMemberSave(
                m.Id, m.Role, m.IsWatcher, m.HomePerchIndex, m.Assignment, m.WorldPosition, m.WorkUntil,
                new DenDefenderCombatSave(m.Health, m.MaxHealth, m.Phase, m.PhaseElapsed, m.FacingYaw, m.TargetId, m.TargetKind, m.LockedStrikePoint, m.ContactApplied, m.WalkCycle)))],
            Posts: posts,
            ActiveMessengers: [.. messengers.Select(m => new DenMessengerSave(m.CarrierId, m.Kind, m.TargetDenId, m.StartWorld, m.GoalWorld, m.DispatchedAt, m.DistanceTravelled, m.TotalDistance, m.SpeedMetresPerSecond, m.Delivered))],
            Threats: [.. threats],
            Counters: new DenCountersSave(passagesAllowed, warningsIssued, warningsHeeded, relayBrokenCount, messengersDispatched, messengersDelivered, sortiesQueued, relocations, strikesLanded, strikesInterrupted, firesQuenched, defendersLost));
    }

    private static double DistanceSq(Vector3 a, Vector3 b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    private static double PolylineLength(Vector3 start, Vector3[] via, Vector3 goal)
    {
        double sum = 0;
        Vector3 prev = start;
        for (int i = 0; i < via.Length; i++)
        {
            sum += Vector3.Distance(prev, via[i]);
            prev = via[i];
        }
        sum += Vector3.Distance(prev, goal);
        return sum;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / MathF.Max(1e-5f, edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
