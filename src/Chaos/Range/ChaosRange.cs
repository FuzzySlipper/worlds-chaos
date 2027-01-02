using System.Numerics;
using Chaos.Land;
using Chaos.Residents;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace Chaos.Range;

/// <summary>Explicit firing lanes supported on the Redgate firing range.</summary>
internal enum RangeLane { East, Diagonal, Close }

/// <summary>Mutable record of hits scored on one wooden breakable target board.</summary>
internal sealed class RangeTargetState(ulong key, string name, RangeLane lane, Vector3 worldCentre, Vector3 halfSize)
{
    internal ulong Key { get; } = key;
    internal string Name { get; } = name;
    internal RangeLane Lane { get; } = lane;
    internal Vector3 WorldCentre { get; } = worldCentre;
    internal Vector3 HalfSize { get; } = halfSize;
    internal int Hits { get; set; }
    internal string LastWeapon { get; set; } = "";
}

/// <summary>
/// Redgate's 32 m firing range placed on a flat dry clearing near Redgate:
/// supports an exact 32 m due-east lane, an exact 32 m south-east diagonal lane, a close melee/sidearm bay,
/// toggleable solid walls at 16 m on each 32 m lane, breakable wooden target boards, and live range soldiers
/// settled through <see cref="Strikes"/> and <see cref="Harm"/>.
/// </summary>
internal sealed class ChaosRange : IDisposable
{
    internal const float LaneDistanceMetres = 32f;
    internal const float WallDistanceMetres = 16f;
    internal const ulong EastTargetKey = 500_001;
    internal const ulong DiagonalTargetKey = 500_002;
    internal const ulong CloseTargetKey = 500_003;

    internal static readonly ActorOrigin
        EastSoldierOrigin = ActorOrigin.Seeded(ChaosMap.Valley, "range-soldier-east"),
        DiagonalSoldierOrigin = ActorOrigin.Seeded(ChaosMap.Valley, "range-soldier-diag"),
        CloseSoldierOrigin = ActorOrigin.Seeded(ChaosMap.Valley, "range-soldier-close");

    private static readonly float DiagStep = LaneDistanceMetres / MathF.Sqrt(2f);
    private static readonly float DiagWallStep = WallDistanceMetres / MathF.Sqrt(2f);
    private static readonly Color Timber = new(.52f, .38f, .24f, 1);
    private static readonly Color BoardWhite = new(.88f, .84f, .74f, 1);
    private static readonly Color BullseyeRed = new(.72f, .16f, .14f, 1);
    private static readonly Color WallStone = new(.46f, .44f, .41f, 1);
    private static readonly Color TargetCoat = new(.58f, .22f, .19f, 1);
    private static readonly Color Skin = new(.86f, .72f, .60f, 1);
    private static readonly Color HatDark = new(.22f, .20f, .18f, 1);
    private static readonly Color SabreSteel = new(.82f, .84f, .88f, 1);
    private static readonly Color SabreHilt = new(.76f, .62f, .24f, 1);
    private static readonly Color WarningFlash = new(.95f, .76f, .26f, 1);
    private static readonly Color OpenTint = new(.88f, .46f, .34f, 1);
    private static readonly Color FlinchTint = new(.74f, .30f, .54f, 1);
    private static readonly Vector3 RightShoulderLocal = new(0.26f, 1.36f, 0.02f);
    private static readonly WeaponArm ArmAtRest = WeaponArm.Posed(new(0.28f, 1.05f, 0.32f), 0f, 48f);
    private static readonly WeaponArm ArmOnGuard = WeaponArm.Posed(new(0.24f, 1.18f, 0.46f), -58f, 38f);
    private static readonly WeaponArm ArmThrownOut = WeaponArm.Posed(new(0.62f, 1.12f, 0.22f), 78f, 4f);
    private static readonly WeaponArm ArmFlinched = WeaponArm.Posed(new(0.42f, 0.84f, -0.05f), 25f, -40f);

    private readonly ChaosLand land;
    private readonly BoxWorld boxes;
    private readonly Ledger<ActorKept, string> ledger;
    private readonly Roster roster;
    private readonly List<RangeTargetState> targets = [];
    private readonly Placing[] soldierPlacings;
    private IDisposable? eastWallHandle;
    private IDisposable? diagWallHandle;
    private long wallsOriginX = long.MinValue;
    private long wallsOriginZ = long.MinValue;
    private bool duelActive;
    private bool duelSoldierGuards;
    private bool duelSoldierMoved;
    private string? duelOnlyBlowId;
    private string lastDuelBlowId = SoldierBlowIds.SabreFromRight;
    private float duelWaitSeconds;
    private float duelGuardHoldSeconds;
    private DoingIs lastDuelState = DoingIs.Free;
    private uint duelRngState = 1;
    private readonly List<DuelWrongNote> wrongNotes = [];
    private int nextWrongNote;

    internal ChaosRange(ChaosLand land, BoxWorld boxes, Ledger<ActorKept, string> ledger, Roster roster)
    {
        this.land = land;
        this.boxes = boxes;
        this.ledger = ledger;
        this.roster = roster;

        (double fx, double fz, double felev) = FindRangeOrigin(land);
        FiringPoint = new ChaosSite("range", "Firing Range", ChaosSiteKind.Outpost, 0, fx, fz, felev, 1.0);
        FiringWorld = new Vector3((float)fx, (float)felev, (float)fz);

        EastSoldier = ledger.Know(EastSoldierOrigin);
        DiagonalSoldier = ledger.Know(DiagonalSoldierOrigin);
        CloseSoldier = ledger.Know(CloseSoldierOrigin);

        Vector3 eastPos = GroundAt(fx + LaneDistanceMetres, fz);
        Vector3 diagPos = GroundAt(fx + DiagStep, fz + DiagStep);
        Vector3 closePos = GroundAt(fx - 1.3f, fz - 1.1f);

        soldierPlacings =
        [
            new(EastSoldierOrigin, new Spot(ChaosMap.Valley, eastPos, MathF.PI / 2f), ChaosMap.Valley),
            new(DiagonalSoldierOrigin, new Spot(ChaosMap.Valley, diagPos, -MathF.PI * 0.75f), ChaosMap.Valley),
            new(CloseSoldierOrigin, new Spot(ChaosMap.Valley, closePos, 0f), ChaosMap.Valley),
        ];

        // Wooden target boards stand right alongside the lane soldiers (plus a close melee board 2 m north).
        Vector3 eastBoard = GroundAt(fx + LaneDistanceMetres, fz - 1.8) + Vector3.UnitY * 1.15f;
        Vector3 diagBoard = GroundAt(fx + DiagStep + 1.3, fz + DiagStep - 1.3) + Vector3.UnitY * 1.15f;
        Vector3 closeBoard = GroundAt(fx, fz - 1.9) + Vector3.UnitY * 1.15f;

        targets.Add(new(EastTargetKey, "East 32m board", RangeLane.East, eastBoard, new(0.18f, 0.75f, 0.55f)));
        targets.Add(new(DiagonalTargetKey, "Diagonal 32m board", RangeLane.Diagonal, diagBoard, new(0.50f, 0.75f, 0.50f)));
        targets.Add(new(CloseTargetKey, "Close melee board", RangeLane.Close, closeBoard, new(0.55f, 0.75f, 0.18f)));
    }

    internal ChaosSite FiringPoint { get; }
    internal Vector3 FiringWorld { get; }
    internal ActorId EastSoldier { get; }
    internal ActorId DiagonalSoldier { get; }
    internal ActorId CloseSoldier { get; }
    internal IReadOnlyList<RangeTargetState> Targets => targets;
    internal bool EastWallUp { get; private set; }
    internal bool DiagonalWallUp { get; private set; }
    internal bool DuelActive => duelActive;
    internal bool DuelSoldierGuards
    {
        get => duelSoldierGuards;
        set => duelSoldierGuards = value;
    }
    internal bool DuelWarningFlash { get; set; } = true;
    internal string? DuelOnlyBlowId
    {
        get => duelOnlyBlowId;
        set => duelOnlyBlowId = string.IsNullOrWhiteSpace(value) || value.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : value.Trim();
    }
    internal string LastDuelBlowId => lastDuelBlowId;
    internal IReadOnlyList<DuelWrongNote> WrongNotes => wrongNotes;

    internal bool IsNearRange(double wx, double wz) =>
        double.Hypot(wx - FiringPoint.X, wz - FiringPoint.Z) <= 56.0;

    internal Placing[] SoldierPlacings => soldierPlacings;

    internal Vector3 LaneDirection(RangeLane lane) => lane switch
    {
        RangeLane.East => Vector3.UnitX,
        RangeLane.Diagonal => Vector3.Normalize(new Vector3(1f, 0f, 1f)),
        _ => -Vector3.UnitZ,
    };

    internal void SetLaneWall(RangeLane lane, bool walled, long originX, long originZ)
    {
        if (lane == RangeLane.East) EastWallUp = walled;
        else if (lane == RangeLane.Diagonal) DiagonalWallUp = walled;
        RebuildWalls(originX, originZ, force: true);
    }

    internal void SyncOrigin(long originX, long originZ)
    {
        if (originX == wallsOriginX && originZ == wallsOriginZ) return;
        RebuildWalls(originX, originZ, force: true);
    }

    internal void CollectBreakables(Vector3 atScene, float reach, List<Breakable> into)
    {
        Vector3 valleyOffset = roster.InScene(ChaosMap.Valley, Vector3.Zero);
        foreach (RangeTargetState t in targets)
        {
            Vector3 centre = t.WorldCentre + valleyOffset;
            Vector3 min = centre - t.HalfSize;
            Vector3 max = centre + t.HalfSize;
            Vector3 nearest = Vector3.Clamp(atScene, min, max);
            if (Vector3.Distance(atScene, nearest) <= reach + 1.5f)
                into.Add(new Breakable(t.Key, min, max));
        }
    }

    internal bool RecordBreakableHit(ulong key, string weaponId)
    {
        foreach (RangeTargetState t in targets)
        {
            if (t.Key != key) continue;
            t.Hits++;
            t.LastWeapon = weaponId;
            return true;
        }
        return false;
    }

    internal void ResetTargetsAndSoldiers(Harm harm)
    {
        foreach (RangeTargetState t in targets)
        {
            t.Hits = 0;
            t.LastWeapon = "";
        }

        (ActorId Who, Spot At)[] resetList =
        [
            (EastSoldier, soldierPlacings[0].At),
            (DiagonalSoldier, soldierPlacings[1].At),
            (CloseSoldier, soldierPlacings[2].At),
        ];
        foreach ((ActorId who, Spot at) in resetList)
        {
            harm.Heal(who, 100, "range-reset");
            roster.Send(who, Whereabouts.At(at));
        }
    }

    /// <summary>Starts or stops the one-soldier sabre duel on the firing range (places CloseSoldier ~3.2 m north of the firing line facing you).</summary>
    internal void SetDuelActive(bool active, ChaosWorld world)
    {
        if (active) world.Mage.Stop();
        duelActive = active;
        if (!active)
        {
            world.Strikes.FightIsOver(world.Player);
            if (world.TryDoingOf(CloseSoldier) is Doing d && d.Guard is Guard g) g.Release();
            return;
        }

        world.Harm.Heal(world.Player, 100, "duel-start");
        world.Harm.Heal(CloseSoldier, 100, "duel-start");
        world.ResetDuelState(world.Player);
        world.ResetDuelState(CloseSoldier);
        duelWaitSeconds = 0.6f;
        duelGuardHoldSeconds = 0f;
        lastDuelState = DoingIs.Free;
        lastDuelBlowId = duelOnlyBlowId ?? SoldierBlowIds.SabreFromRight;
        duelRngState = 1;

        // Place CloseSoldier 3.2 m due east of the firing point facing west (-X) straight toward the player's GoTo("range") view.
        Vector3 startWorld = GroundAt(FiringPoint.X + 3.2, FiringPoint.Z);
        float facePlayerYaw = -MathF.PI / 2f;
        Spot duelSpot = new(ChaosMap.Valley, startWorld, facePlayerYaw);
        roster.Send(CloseSoldier, Whereabouts.At(duelSpot));
        roster.Step(world.Clock.Now);
        if (roster.PresenceOf(CloseSoldier) == Presence.Awake)
        {
            Vector3 sceneFeet = roster.InScene(ChaosMap.Valley, startWorld);
            roster.Walk(CloseSoldier, sceneFeet, facePlayerYaw);
        }
        world.Strikes.IsAfter(CloseSoldier, world.Player);
    }

    /// <summary>
    /// Advances the single duelling soldier on the firing range using Worlds' shared <see cref="Strikes"/>,
    /// <see cref="Doing"/>, <see cref="Lunging"/>, and <see cref="Pressure"/>. Leaves his feet untouched while
    /// <see cref="Doing.IsComing"/> is true.
    /// </summary>
    internal void StepDuel(float seconds, ChaosWorld world)
    {
        if (!duelActive || seconds <= 0f) return;
        if (roster.PresenceOf(CloseSoldier) != Presence.Awake) return;
        if (ledger.FateOf(CloseSoldier) != Fate.Alive || ledger.FateOf(world.Player) != Fate.Alive) return;
        if (world.TryDoingOf(CloseSoldier) is not Doing doing) return;

        SoldierBlowSpec refBlow = world.SoldierBlows.TryGet(lastDuelBlowId, out SoldierBlowSpec? prevSpec)
            ? prevSpec
            : world.SoldierBlows.Get(SoldierBlowIds.SabreFromRight);
        DoingIs state = doing.Is;
        if (state == DoingIs.Free && lastDuelState is DoingIs.Recovery or DoingIs.Flinch or DoingIs.Stagger or DoingIs.Strike or DoingIs.Warning or DoingIs.Committed)
            duelWaitSeconds = MathF.Max(0f, refBlow.Waits + refBlow.WaitsLonger * NextDuelUnit());
        lastDuelState = state;

        // While a lunge owns his feet (from warning until hit point), never walk or turn him beside Strikes.
        duelSoldierMoved = doing.IsComing;
        if (doing.IsComing) return;

        Standing he = roster.StandingOf(CloseSoldier);
        Standing you = roster.StandingOf(world.Player);
        Vector3 toYou = you.Feet - he.Feet;
        toYou.Y = 0f;
        float dist = toYou.Length();
        if (dist < 1e-4f) return;

        float wantYaw = RustyWorlds.Walking.Facing.Yaw(toYou);
        (float nextYaw, float yawOff) = doing.Lunging.Between(he.Yaw, wantYaw, refBlow.Turns, seconds);

        // Optional reactive guard when DuelSoldierGuards is toggled on and the player is winding up a swing.
        if (doing.Guard is Guard soldierGuard)
        {
            if (duelGuardHoldSeconds > 0f)
                duelGuardHoldSeconds = MathF.Max(0f, duelGuardHoldSeconds - seconds);

            bool playerSwinging = world.TryDoingOf(world.Player) is Doing pd && pd.IsUnderWay;
            if (duelSoldierGuards && playerSwinging && dist <= 3.0f && state is DoingIs.Free or DoingIs.Guard)
            {
                if (!soldierGuard.Held) soldierGuard.Press();
                duelGuardHoldSeconds = MathF.Max(duelGuardHoldSeconds, 0.55f);
            }
            else if (soldierGuard.Held && duelGuardHoldSeconds <= 0f)
            {
                soldierGuard.Release();
            }
        }

        Vector3 nextFeet = he.Feet;
        if (state == DoingIs.Free)
        {
            if (duelWaitSeconds > 0f)
                duelWaitSeconds = MathF.Max(0f, duelWaitSeconds - seconds);

            const float walkSpeed = 2.2f;
            const float nearDeadzone = 0.15f;
            float wants = dist - refBlow.Threatens;
            if (dist <= 18.0f && MathF.Abs(wants) > nearDeadzone)
            {
                float step = Math.Clamp(wants, -walkSpeed * seconds, walkSpeed * seconds);
                if (step < 0f && duelWaitSeconds <= 0.25f) step = 0f;
                if (Math.Abs(step) > 1e-4f)
                {
                    Vector3 delta = (toYou / dist) * step;
                    nextFeet = world.MoveActorStoppingAtWalls(CloseSoldier, he.Feet, delta);
                    duelSoldierMoved = Vector3.DistanceSquared(he.Feet, nextFeet) > 1e-6f;
                }
            }
            roster.Walk(CloseSoldier, nextFeet, nextYaw);

            // Ask Strikes for our turn once the shared pause has passed, he faces you, and he is within threaten reach.
            bool guarding = doing.Guard?.Held == true;
            if (!guarding && duelWaitSeconds <= 0f && dist <= refBlow.Threatens + 0.45f && MathF.Abs(yawOff) <= 0.6f)
            {
                SoldierBlowSpec chosen = PickDuelBlow(world.SoldierBlows);
                Vector3 aim = Vector3.Normalize(toYou);
                if (world.Strikes.Begin(CloseSoldier, chosen.Id, aim, at: world.Player))
                    lastDuelBlowId = chosen.Id;
            }
        }
        else if (state == DoingIs.Guard)
        {
            roster.Walk(CloseSoldier, nextFeet, nextYaw);
        }
    }

    private SoldierBlowSpec PickDuelBlow(ChaosSoldierBlowTable table)
    {
        if (duelOnlyBlowId is string only && table.TryGet(only, out SoldierBlowSpec? forced))
            return forced;
        IReadOnlyList<SoldierBlowSpec> all = table.All;
        if (all.Count == 1) return all[0];

        int pick = Math.Min(all.Count - 1, (int)(NextDuelUnit() * all.Count));
        // Avoid repeating the same blow back-to-back when multiple blows exist so variety reads clearly.
        if (all[pick].Id == lastDuelBlowId)
            pick = (pick + 1 + (int)(NextDuelUnit() * (all.Count - 1))) % all.Count;
        return all[pick];
    }

    private float NextDuelUnit()
    {
        duelRngState = duelRngState * 1664525u + 1013904223u;
        return (duelRngState >> 8) / (float)(1 << 24);
    }

    internal DuelWrongNote RecordWrongNote(ChaosWorld world, string note = "")
    {
        Standing you = roster.StandingOf(world.Player);
        Standing he = roster.PresenceOf(CloseSoldier) == Presence.Awake ? roster.StandingOf(CloseSoldier) : default;
        float dist = roster.PresenceOf(CloseSoldier) == Presence.Awake ? Vector3.Distance(you.Feet, he.Feet) : -1f;
        Doing? yourDoing = world.TryDoingOf(world.Player);
        Doing? hisDoing = world.TryDoingOf(CloseSoldier);
        string lastBlow = world.Blows.Last is { } b ? $"{b.Weapon}: {b.Summary}" : "none";
        string summary = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"dist={dist:0.00}m | you={yourDoing?.Is} hp={world.HealthOf(world.Player):0.#} breath={world.BreathOf(world.Player):0} guard={(yourDoing?.Guard?.Height ?? 0f):0.00} | soldier={hisDoing?.Is}{(hisDoing?.IsOpen == true ? "(OPEN)" : "")} hp={world.HealthOf(CloseSoldier):0.#} breath={world.BreathOf(CloseSoldier):0} | last=[{lastBlow}]");
        DuelWrongNote entry = new(++nextWrongNote, world.Clock.Now, string.IsNullOrWhiteSpace(note) ? "that was wrong" : note.Trim(), summary);
        if (wrongNotes.Count >= 20) wrongNotes.RemoveAt(0);
        wrongNotes.Add(entry);
        return entry;
    }

    internal void Draw(BoxWorld drawBoxes, ref ulong id, ChaosWorld? world = null)
    {
        Vector3 valleyOffset = roster.InScene(ChaosMap.Valley, Vector3.Zero);
        Vector3 fireScene = FiringWorld + valleyOffset;
        // Firing line timber marker at the shooter's feet.
        drawBoxes.Draw(id++, new Box(fireScene + new Vector3(0f, 0.04f, 0f), new Vector3(1.8f, 0.08f, 0.35f), Timber));

        foreach (RangeTargetState t in targets)
        {
            Vector3 c = t.WorldCentre + valleyOffset;
            float yaw = t.Lane == RangeLane.Diagonal ? MathF.PI / 4f : 0f;
            Vector3 boardSize = t.Lane == RangeLane.Diagonal ? new Vector3(0.36f, t.HalfSize.Y * 2f, 1.10f) : t.HalfSize * 2f;
            Vector3 bullSize = t.Lane == RangeLane.Close
                ? new Vector3(0.38f, 0.36f, boardSize.Z + 0.04f)
                : new Vector3(boardSize.X + 0.04f, 0.36f, 0.38f);
            // Post + white board + red bullseye centre facing the firing line.
            drawBoxes.Draw(id++, new Box(c - Vector3.UnitY * 0.55f, new Vector3(0.14f, 1.1f, 0.14f), Timber));
            drawBoxes.Draw(id++, new Box(c, boardSize, BoardWhite), yaw);
            drawBoxes.Draw(id++, new Box(c, bullSize, BullseyeRed), yaw);
        }

        DrawSoldier(drawBoxes, ref id, EastSoldier, world);
        DrawSoldier(drawBoxes, ref id, DiagonalSoldier, world);
        DrawSoldier(drawBoxes, ref id, CloseSoldier, world);
    }

    internal void DrawSoldier(BoxWorld drawBoxes, ref ulong id, ActorId who, ChaosWorld? world, bool allowRecipe = true)
    {
        if (roster.PresenceOf(who) == Presence.Away) return;
        Standing s = roster.StandingOf(who);
        Doing? doing = world?.TryDoingOf(who);
        bool down = s.Fate != Fate.Alive;

        bool renderedRecipe = false;
        if (allowRecipe && world is not null)
        {
            string originName = ledger.OriginOf(who).Name;
            PersonMove move = down
                ? PersonMove.Lie
                : who == CloseSoldier && duelActive && (duelSoldierMoved || doing?.IsComing == true)
                    ? PersonMove.Walk
                    : PersonMove.Stand;
            renderedRecipe = world.ValleyCast.Show(
                world.EnsurePersonRenderer(),
                originName,
                move,
                s.Feet,
                down ? s.Yaw + MathF.PI : s.Yaw,
                world.Clock.Played);
        }

        Color coat = doing is { IsOpen: true } or { Is: DoingIs.Stagger } ? OpenTint
            : doing is { Is: DoingIs.Flinch } ? FlinchTint
            : DuelWarningFlash && doing is { Is: DoingIs.Warning or DoingIs.Committed } && who == CloseSoldier && duelActive ? WarningFlash
            : TargetCoat;

        if (!renderedRecipe)
        {
            if (down)
            {
                drawBoxes.Draw(id++, new Box(s.Feet + Vector3.UnitY * 0.15f, new Vector3(0.50f, 0.30f, 1.6f), TargetCoat), s.Yaw);
                return;
            }

            Vector3 forward = RustyWorlds.Walking.Facing.Forward(s.Yaw);
            float leanBack = doing?.Is switch
            {
                DoingIs.Flinch => MathF.Sin(MathF.PI * Math.Clamp(doing.Over, 0f, 1f)) * 0.20f,
                DoingIs.Stagger => MathF.Sin(MathF.PI * Math.Clamp(doing.Over, 0f, 1f)) * 0.34f,
                _ => 0f,
            };
            Vector3 torsoBack = -forward * (leanBack * 0.35f);
            Quaternion bodyTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -s.Yaw);
            if (leanBack > 1e-4f)
                bodyTurn *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, leanBack);

            drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 0.72f, 0) + torsoBack, new Vector3(0.50f, 1.44f, 0.34f), coat), bodyTurn);
            drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 1.58f, 0) + torsoBack * 1.4f, new Vector3(0.28f, 0.30f, 0.28f), Skin), bodyTurn);
            drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 1.75f, 0) + torsoBack * 1.5f, new Vector3(0.36f, 0.10f, 0.36f), HatDark), bodyTurn);
            drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 1.58f, 0) + torsoBack * 1.4f + forward * 0.15f, new Vector3(0.16f, 0.08f, 0.04f), HatDark), bodyTurn);
        }

        // Plain figure-agnostic stand-in arm (2 boxes) + sabre aligned to the active blow's BlowPath (replaced by Motion Builder clips later).
        if (!down && duelActive && who == CloseSoldier && doing is not null && world is not null)
        {
            string blowId = doing.Attack?.Name is string activeName && world.SoldierBlows.TryGet(activeName, out _)
                ? activeName
                : lastDuelBlowId;
            SoldierBlowSpec activeBlow = world.SoldierBlows.TryGet(blowId, out SoldierBlowSpec? spec)
                ? spec
                : world.SoldierBlows.Get(SoldierBlowIds.SabreFromRight);
            DrawStandInSabre(drawBoxes, ref id, s, doing, activeBlow, coat);
        }
    }

    private static void DrawStandInSabre(BoxWorld drawBoxes, ref ulong id, in Standing s, Doing doing, SoldierBlowSpec blow, Color sleeve)
    {
        BlowPath path = blow.ToBlowPath();
        WeaponArm arm = doing.Is switch
        {
            DoingIs.Warning => LerpArm(ArmAtRest, path.At(0f), SmoothStep(doing.Over)),
            DoingIs.Committed => path.At(0f),
            DoingIs.Strike => path.At(doing.IntoStrike),
            DoingIs.Recovery when doing.IsOpen => LerpArm(ArmThrownOut, ArmAtRest, SmoothStep((doing.Over - 0.5f) / 0.5f)),
            DoingIs.Recovery => doing.Over < 0.25f
                ? path.At(1f + doing.Over)
                : LerpArm(path.At(1.25f), ArmAtRest, SmoothStep((doing.Over - 0.25f) / 0.75f)),
            DoingIs.Guard => LerpArm(ArmAtRest, ArmOnGuard, doing.Guard?.Height ?? 1f),
            DoingIs.Flinch or DoingIs.Stagger => LerpArm(ArmFlinched, ArmAtRest, SmoothStep(doing.Over)),
            _ => ArmAtRest,
        };

        Striker stance = new(s.Feet, s.Yaw);
        Vector3 shoulder = stance.At(RightShoulderLocal);
        Vector3 hand = stance.At(arm.Hand);
        float elbowY = arm.Hand.Y > 1.60f ? 0.06f : -0.10f;
        Vector3 elbowLocal = Vector3.Lerp(RightShoulderLocal, arm.Hand, 0.5f) + new Vector3(0.08f, elbowY, -0.05f);
        Vector3 elbow = stance.At(elbowLocal);

        // Two boxes joining shoulder -> elbow -> hand so the sabre never floats disconnected from the body.
        DrawLimb(drawBoxes, ref id, shoulder, elbow, 0.11f, sleeve);
        DrawLimb(drawBoxes, ref id, elbow, hand, 0.095f, sleeve);

        Vector3 bladeDir = Vector3.Normalize(Striker.Turned(arm.Blade, s.Yaw));
        float bladeLength = path.LengthFor(blow.Drawn);
        DrawLimb(drawBoxes, ref id, hand - bladeDir * 0.12f, hand + bladeDir * 0.06f, 0.055f, SabreHilt);
        drawBoxes.Draw(id++, new Box(hand + bladeDir * 0.08f, new Vector3(0.20f, 0.05f, 0.04f), SabreHilt), AlongWorld(bladeDir));
        DrawLimb(drawBoxes, ref id, hand + bladeDir * 0.10f, hand + bladeDir * bladeLength, 0.05f, SabreSteel);
    }

    private static void DrawLimb(BoxWorld drawBoxes, ref ulong id, Vector3 from, Vector3 to, float thick, Color color)
    {
        Vector3 delta = to - from;
        float length = MathF.Max(0.02f, delta.Length());
        drawBoxes.Draw(id++, new Box((from + to) * 0.5f, new Vector3(thick, thick, length), color), AlongWorld(delta));
    }

    private static Quaternion AlongWorld(Vector3 dir)
    {
        if (dir.LengthSquared() < 1e-8f) return Quaternion.Identity;
        Vector3 to = Vector3.Normalize(dir);
        float right = MathF.Atan2(-to.X, -to.Z);
        float up = MathF.Asin(Math.Clamp(to.Y, -1f, 1f));
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY, right) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, up);
    }

    private static WeaponArm LerpArm(in WeaponArm from, in WeaponArm to, float t)
    {
        float f = Math.Clamp(t, 0f, 1f);
        Vector3 blade = Vector3.Lerp(from.Blade, to.Blade, f);
        return new(Vector3.Lerp(from.Hand, to.Hand, f), blade.LengthSquared() < 1e-4f ? to.Blade : Vector3.Normalize(blade));
    }

    private static float SmoothStep(float t)
    {
        float f = Math.Clamp(t, 0f, 1f);
        return f * f * (3f - 2f * f);
    }

    private void RebuildWalls(long originX, long originZ, bool force)
    {
        if (!force && originX == wallsOriginX && originZ == wallsOriginZ) return;
        eastWallHandle?.Dispose();
        eastWallHandle = null;
        diagWallHandle?.Dispose();
        diagWallHandle = null;
        wallsOriginX = originX;
        wallsOriginZ = originZ;

        if (EastWallUp)
        {
            Vector3 w = GroundAt(FiringPoint.X + WallDistanceMetres, FiringPoint.Z);
            Vector3 local = new(w.X - originX, w.Y + 1.6f, w.Z - originZ);
            eastWallHandle = boxes.Add([new Box(local, new Vector3(0.75f, 3.2f, 3.8f), WallStone)]);
        }

        if (DiagonalWallUp)
        {
            Vector3 w = GroundAt(FiringPoint.X + DiagWallStep, FiringPoint.Z + DiagWallStep);
            Vector3 local = new(w.X - originX, w.Y + 1.6f, w.Z - originZ);
            diagWallHandle = boxes.Add([new Box(local, new Vector3(2.8f, 3.2f, 2.8f), WallStone)]);
        }
    }

    internal Vector3 GroundAt(double wx, double wz) =>
        new((float)wx, (float)ChaosVoxelPitch.Snap(land.HeightAt(wx, wz), ChaosVoxelPitch.Medium), (float)wz);

    /// <summary>
    /// Deterministically finds the flattest dry 36 m clearing within 100..420 m of Redgate so both the
    /// 32 m due-east lane and 32 m south-east diagonal lane have clean sightlines on every seed.
    /// </summary>
    private static (double X, double Z, double Elev) FindRangeOrigin(ChaosLand land)
    {
        double rx = land.Redgate.X, rz = land.Redgate.Z;
        double bestX = rx + 120, bestZ = rz + 120, bestElev = land.HeightAt(bestX, bestZ);
        double bestScore = double.PositiveInfinity;

        for (int dz = -360; dz <= 360; dz += 24)
        for (int dx = -360; dx <= 360; dx += 24)
        {
            double distRed = double.Hypot(dx, dz);
            if (distRed < 100 || distRed > 420) continue;

            double x = rx + dx, z = rz + dz;
            ChaosColumn c0 = land.ColumnAt(x, z);
            if (!c0.IsDryLand || c0.IsOnRoad || HasStructureNear(land, x, z, 42)) continue;

            double h0 = c0.SurfaceY;
            double maxDiff = 0;
            bool ok = true;

            // Keep a dry, road-free buffer around the firing line and close melee bay so no river laps the stand.
            for (int bz = -6; bz <= 6 && ok; bz += 3)
            for (int bx = -6; bx <= 6 && ok; bx += 3)
            {
                ChaosColumn cb = land.ColumnAt(x + bx, z + bz);
                if (!cb.IsDryLand || cb.IsOnRoad)
                {
                    ok = false;
                    break;
                }
                maxDiff = Math.Max(maxDiff, Math.Abs(cb.SurfaceY - h0));
            }
            if (!ok) continue;

            // Sample along the 32 m east lane and 32 m SE diagonal lane (with a 4 m dry lateral margin on each side).
            for (int step = 1; step <= 8 && ok; step++)
            {
                double t = step / 8.0;
                double ex = x + LaneDistanceMetres * t, ez = z;
                double gx = x + DiagStep * t, gz = z + DiagStep * t;
                foreach ((double sx, double sz) in new (double, double)[]
                {
                    (ex, ez), (ex, ez - 4), (ex, ez + 4),
                    (gx, gz), (gx + 2.8, gz - 2.8), (gx - 2.8, gz + 2.8),
                })
                {
                    ChaosColumn col = land.ColumnAt(sx, sz);
                    if (!col.IsDryLand || col.IsOnRoad)
                    {
                        ok = false;
                        break;
                    }
                    maxDiff = Math.Max(maxDiff, Math.Abs(col.SurfaceY - h0));
                }
            }
            if (!ok) continue;

            // Also ensure the lane endpoints aren't inside a town structure.
            if (HasStructureNear(land, x + LaneDistanceMetres, z, 8)
                || HasStructureNear(land, x + DiagStep, z + DiagStep, 8))
                continue;

            // Prefer flattest ground, lightly favoring closer to Redgate.
            double score = maxDiff * 100.0 + distRed * 0.05;
            if (score < bestScore)
            {
                bestScore = score;
                bestX = x;
                bestZ = z;
                bestElev = ChaosVoxelPitch.Snap(h0, ChaosVoxelPitch.Medium);
            }
        }
        return (bestX, bestZ, bestElev);
    }

    private static bool HasStructureNear(ChaosLand land, double x, double z, double margin)
    {
        foreach (ChaosStructureBox box in land.Structures.Boxes)
        {
            if (x >= box.Min.X - margin && x <= box.Max.X + margin
                && z >= box.Min.Z - margin && z <= box.Max.Z + margin)
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        eastWallHandle?.Dispose();
        eastWallHandle = null;
        diagWallHandle?.Dispose();
        diagWallHandle = null;
    }
}
