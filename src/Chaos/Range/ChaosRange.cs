using System.Numerics;
using Chaos.Land;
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

        // While a lunge owns his feet (from warning until hit point), never walk or turn him beside Strikes.
        if (doing.IsComing) return;

        Standing he = roster.StandingOf(CloseSoldier);
        Standing you = roster.StandingOf(world.Player);
        Vector3 toYou = you.Feet - he.Feet;
        toYou.Y = 0f;
        float dist = toYou.Length();
        if (dist < 1e-4f) return;

        SoldierBlowSpec blow = world.SoldierBlows.Get(SoldierBlowIds.SabreFromRight);
        float wantYaw = RustyWorlds.Walking.Facing.Yaw(toYou);
        (float nextYaw, _) = doing.Lunging.Between(he.Yaw, wantYaw, blow.Turns, seconds);

        // Optional reactive guard when DuelSoldierGuards is toggled on and the player is winding up a swing.
        if (doing.Guard is Guard soldierGuard)
        {
            bool playerSwinging = world.TryDoingOf(world.Player) is Doing pd && pd.IsUnderWay;
            if (duelSoldierGuards && playerSwinging && dist <= 3.0f && doing.Is is DoingIs.Free or DoingIs.Guard)
                soldierGuard.Press();
            else if (soldierGuard.Held)
                soldierGuard.Release();
        }

        Vector3 nextFeet = he.Feet;
        float engageReach = blow.ComesTo + blow.ComesAtMost - 0.15f;
        if (doing.Is == DoingIs.Free)
        {
            if (dist > engageReach && dist <= 18.0f)
            {
                const float walkSpeed = 2.4f;
                float step = MathF.Min(walkSpeed * seconds, dist - (blow.ComesTo + 0.5f));
                if (step > 0f)
                {
                    Vector3 delta = (toYou / dist) * step;
                    nextFeet = world.MoveActorStoppingAtWalls(CloseSoldier, he.Feet, delta);
                }
            }
            roster.Walk(CloseSoldier, nextFeet, nextYaw);

            // Ask Strikes for our turn whenever we are within lunge reach and facing the player.
            if (dist <= engageReach + 0.25f)
            {
                Vector3 aim = Vector3.Normalize(toYou);
                world.Strikes.Begin(CloseSoldier, blow.Id, aim, at: world.Player);
            }
        }
        else if (doing.Is == DoingIs.Guard)
        {
            roster.Walk(CloseSoldier, nextFeet, nextYaw);
        }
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
            $"dist={dist:0.2}m | you={yourDoing?.Is} hp={world.HealthOf(world.Player):0.#} breath={world.BreathOf(world.Player):0} guard={yourDoing?.Guard?.Height:0.2} | soldier={hisDoing?.Is}{(hisDoing?.IsOpen == true ? "(OPEN)" : "")} hp={world.HealthOf(CloseSoldier):0.#} breath={world.BreathOf(CloseSoldier):0} | last=[{lastBlow}]");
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

    private void DrawSoldier(BoxWorld drawBoxes, ref ulong id, ActorId who, ChaosWorld? world)
    {
        if (roster.PresenceOf(who) == Presence.Away) return;
        Standing s = roster.StandingOf(who);
        if (s.Fate != Fate.Alive)
        {
            drawBoxes.Draw(id++, new Box(s.Feet + Vector3.UnitY * 0.15f, new Vector3(0.50f, 0.30f, 1.6f), TargetCoat), s.Yaw);
            return;
        }

        Doing? doing = world?.TryDoingOf(who);
        Vector3 forward = RustyWorlds.Walking.Facing.Forward(s.Yaw);
        Vector3 right = new(-forward.Z, 0f, forward.X);

        Color coat = doing is { IsOpen: true } or { Is: DoingIs.Stagger } ? OpenTint
            : doing is { Is: DoingIs.Warning or DoingIs.Committed } && who == CloseSoldier && duelActive ? WarningFlash
            : TargetCoat;

        drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 0.72f, 0), new Vector3(0.50f, 1.44f, 0.34f), coat), s.Yaw);
        drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 1.58f, 0), new Vector3(0.28f, 0.30f, 0.28f), Skin), s.Yaw);
        drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 1.75f, 0), new Vector3(0.36f, 0.10f, 0.36f), HatDark), s.Yaw);
        drawBoxes.Draw(id++, new Box(s.Feet + new Vector3(0, 1.58f, 0) + forward * 0.15f, new Vector3(0.16f, 0.08f, 0.04f), HatDark), s.Yaw);

        // Plain figure-agnostic stand-in sabre for timing review when duelling (replaced by Motion Builder clips later).
        if (duelActive && who == CloseSoldier && doing is not null)
            DrawStandInSabre(drawBoxes, ref id, s, forward, right, doing);
    }

    private static void DrawStandInSabre(BoxWorld drawBoxes, ref ulong id, in Standing s, Vector3 forward, Vector3 right, Doing doing)
    {
        float sideOffset = 0.36f;
        float aheadOffset = 0.28f;
        float height = 1.15f;
        float bladeYaw = s.Yaw;
        bool horizontalGuard = false;

        switch (doing.Is)
        {
            case DoingIs.Warning:
                // Wind-up clearly to his right (clockwise = +yaw) so the incoming side is unmistakable.
                sideOffset = 0.36f + 0.34f * doing.Over;
                aheadOffset = 0.20f - 0.32f * doing.Over;
                height = 1.15f + 0.30f * doing.Over;
                bladeYaw = s.Yaw + 0.70f * doing.Over;
                break;
            case DoingIs.Committed:
                sideOffset = 0.70f;
                aheadOffset = -0.12f;
                height = 1.45f;
                bladeYaw = s.Yaw + 0.70f;
                break;
            case DoingIs.Strike:
                // Fast cut sweeping from his right (+yaw) across front to his left (-yaw).
                sideOffset = 0.70f - 0.98f * doing.Over;
                aheadOffset = -0.12f + 0.74f * MathF.Sin(doing.Over * MathF.PI * 0.75f + 0.2f);
                height = 1.45f - 0.22f * doing.Over;
                bladeYaw = s.Yaw + 0.70f - 1.90f * doing.Over;
                break;
            case DoingIs.Recovery:
                sideOffset = -0.28f + 0.64f * doing.Over;
                aheadOffset = 0.45f - 0.17f * doing.Over;
                height = 1.23f - 0.08f * doing.Over;
                bladeYaw = s.Yaw - 1.20f * (1f - doing.Over);
                break;
            case DoingIs.Guard:
                sideOffset = 0.04f;
                aheadOffset = 0.48f;
                height = 1.12f + 0.18f * (doing.Guard?.Height ?? 1f);
                horizontalGuard = true;
                break;
            case DoingIs.Flinch:
            case DoingIs.Stagger:
                sideOffset = 0.62f;
                aheadOffset = -0.16f;
                height = 0.96f;
                bladeYaw = s.Yaw + 0.95f;
                break;
        }

        Vector3 hand = s.Feet + Vector3.UnitY * height + right * sideOffset + forward * aheadOffset;
        drawBoxes.Draw(id++, new Box(hand, new Vector3(0.12f, 0.12f, 0.14f), SabreHilt), bladeYaw);
        if (horizontalGuard)
        {
            // Diagonal/horizontal sabre guard across the chest so his ward is unmistakable.
            drawBoxes.Draw(id++, new Box(hand + Vector3.UnitY * 0.06f, new Vector3(0.95f, 0.07f, 0.06f), SabreSteel), s.Yaw);
        }
        else
        {
            Vector3 bladeDir = RustyWorlds.Walking.Facing.Forward(bladeYaw);
            drawBoxes.Draw(id++, new Box(hand + bladeDir * 0.48f, new Vector3(0.06f, 0.08f, 0.96f), SabreSteel), bladeYaw);
        }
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

    private Vector3 GroundAt(double wx, double wz) =>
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
