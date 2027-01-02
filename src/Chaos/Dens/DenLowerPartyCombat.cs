using System.Numerics;

namespace Chaos.Dens;

internal enum DenDefenderPhase : byte
{
    IdleInChamber = 0,
    StagingAtMouth = 1,
    Advancing = 2,
    Tell = 3,
    Striking = 4,
    Holding = 5,
    Recovering = 6,
    Staggered = 7,
    Retreating = 8,
}

internal enum DenTargetKind : byte
{
    Intruder = 0,
    Fire = 1,
    Smoke = 2,
    FactionActor = 3,
    Convoy = 4,
}

internal enum DenCombatEffectKind : byte
{
    DamageAndMoveActor = 0,
    SeizeActor = 1,
    QuenchFire = 2,
    HaltConvoy = 3,
}

/// <summary>One live world target passed into <see cref="DenSimulation.Step"/> without allocations.</summary>
internal readonly record struct DenCombatTarget(
    string Id,
    DenTargetKind Kind,
    Vector3 WorldPosition,
    ulong ActorIdValue = 0,
    bool IsSmoky = false);

/// <summary>One authoritative combat/intervention effect emitted once per strike for <see cref="Chaos.World.ChaosWorld"/> to apply.</summary>
internal readonly record struct DenCombatEffect(
    string DenId,
    string MemberId,
    string Role,
    DenCombatEffectKind Kind,
    string TargetId,
    ulong TargetActorId,
    Vector3 WorldPosition,
    Vector3 Displacement,
    double Damage,
    double BreathDrain,
    double HoldSeconds,
    float QuenchRadius);

/// <summary>Serializable live combat state for one household member.</summary>
internal sealed record DenDefenderCombatSave(
    double Health,
    double MaxHealth,
    DenDefenderPhase Phase,
    double PhaseElapsed,
    float FacingYaw,
    string? TargetId,
    DenTargetKind? TargetKind,
    Vector3 LockedStrikePoint,
    bool ContactApplied,
    double WalkCycle);

/// <summary>
/// Analytical timing and baked-displacement compensation for the seven-second defender clips
/// authored in <c>scripts/atelier/mantles/stride.mjs</c>, ensuring live pathing never applies
/// forward clip travel twice.
/// </summary>
internal static class DenDefenderMotion
{
    /// <summary>Exact normalized forward curve <c>advance = pulse(1.3, 2.8, 4.0, 5.8)</c> from <c>stride.mjs</c>.</summary>
    internal static float BakedAdvance(float clipTime)
    {
        float t = Math.Clamp(clipTime, 0f, 7f);
        return Fade(t, 1.3f, 2.8f) - Fade(t, 4.0f, 5.8f);
    }

    /// <summary>Exact local +Z forward travel (metres) baked into the defender clip at <paramref name="clipTime"/>.</summary>
    internal static float BakedForwardOffset(float bakedClipStride, float clipTime) =>
        bakedClipStride * BakedAdvance(clipTime);

    /// <summary>Maps a live defender phase, normalized progress [0..1], and walk cycle onto the matching clip time.</summary>
    internal static float ClipTimeFor(DenDefenderPhase phase, float phaseProgress, float walkCycle)
    {
        float p = Math.Clamp(phaseProgress, 0f, 1f);
        return phase switch
        {
            DenDefenderPhase.IdleInChamber or DenDefenderPhase.StagingAtMouth => 0f,
            // Loop the baked 9-step forward leg cycle while live AI drives world translation.
            DenDefenderPhase.Advancing => 1.30f + Repeat01(walkCycle) * 1.50f,
            // Play the readable windup/tell pose (jaws splay, crook lifts upright, smother pleats open).
            DenDefenderPhase.Tell => 0.40f + p * 0.88f,
            // Play the strike / pull / felt-press window.
            DenDefenderPhase.Striking => 2.70f + p * 1.35f,
            // Hold clamped jaws at peak grip while seizing.
            DenDefenderPhase.Holding => 3.35f + 0.12f * MathF.Sin(p * MathF.Tau),
            // Recover back out of strike pose.
            DenDefenderPhase.Recovering => 4.10f + p * 1.50f,
            // Recoil on interruption/stagger.
            DenDefenderPhase.Staggered => 0.35f * (1f - p),
            // Loop return stride window while retreating back to the den mouth.
            DenDefenderPhase.Retreating => 4.00f + Repeat01(walkCycle) * 1.80f,
            _ => 0f,
        };
    }

    private static float Repeat01(float v)
    {
        float frac = v - MathF.Floor(v);
        return frac < 0f ? frac + 1f : frac;
    }

    private static float Smooth(float x) => x * x * (3f - 2f * x);
    private static float Fade(float t, float a, float b) => Smooth(Math.Clamp((t - a) / (b - a), 0f, 1f));
}

/// <summary>
/// Live lower-party AI and combat state machine for Tongs (seize), Crook (draw back),
/// and Smother (weighted screen + fire suppression). Runs on the shared world clock with
/// interruptible tells, dodgeable contact windows, slope-aware stepping, and clean retreat.
/// </summary>
internal static class DenLowerParty
{
    internal static bool ApplyDamage(
        DenHouseholdState household,
        DenHouseholdState.Member member,
        double damage,
        double now,
        ref int strikesInterrupted,
        ref int defendersLost)
    {
        if (damage <= 0 || member.Assignment == DenMemberAssignment.Lost) return false;
        DenCombatSpec combat = household.Den.Spec.Household.ResolvedCombat;

        member.Health = Math.Max(0.0, member.Health - damage);
        if (member.Health <= 0.0)
        {
            member.Assignment = DenMemberAssignment.Lost;
            member.Phase = DenDefenderPhase.IdleInChamber;
            member.PhaseElapsed = 0;
            member.TargetId = null;
            member.TargetKind = null;
            member.ContactApplied = false;
            if (!member.IsWatcher) defendersLost++;
            return true;
        }

        if (!member.IsWatcher)
        {
            if (damage >= combat.StaggerThreshold
                && member.Phase is DenDefenderPhase.Tell or DenDefenderPhase.Striking or DenDefenderPhase.Holding)
            {
                member.Phase = DenDefenderPhase.Staggered;
                member.PhaseElapsed = 0;
                member.ContactApplied = false;
                strikesInterrupted++;
            }

            if (member.MaxHealth > 0 && (member.Health / member.MaxHealth) <= combat.RetreatHealthRatio)
            {
                member.Phase = DenDefenderPhase.Retreating;
                member.PhaseElapsed = 0;
                member.TargetId = null;
                member.TargetKind = null;
                member.ContactApplied = false;
            }
        }
        return true;
    }

    internal static void StepDefenders(
        DenHouseholdState household,
        double now,
        double dt,
        ReadOnlySpan<DenCombatTarget> targets,
        Func<Vector3, Vector3, float, Vector3>? stepOnGround,
        List<DenCombatEffect> outEffects,
        ref int strikesLanded,
        ref int firesQuenched)
    {
        DenCombatSpec combat = household.Den.Spec.Household.ResolvedCombat;
        ChaosDen den = household.Den;
        bool sortieActive = household.LowerPartyInformed
            && household.State is DenAlertState.SortieReady or DenAlertState.SmokeHazard;
        bool alertStaging = household.LowerPartyInformed
            && household.State is DenAlertState.Warning or DenAlertState.Alerted;

        int slotIndex = 0;
        for (int i = 0; i < household.Members.Count; i++)
        {
            DenHouseholdState.Member m = household.Members[i];
            if (m.IsWatcher || m.Assignment is DenMemberAssignment.Lost or DenMemberAssignment.Relocating or DenMemberAssignment.CarryingMessage)
                continue;

            int mySlot = slotIndex++;
            DenDefenderRoleSpec role = combat.RoleFor(m.Role);
            Vector3 chamberHome = den.ChamberPoint + new Vector3((float)(den.RightX * (mySlot - 1) * 1.35), 0f, (float)(den.RightZ * (mySlot - 1) * 1.35));
            Vector3 mouthStaging = den.WorldFromLocal((mySlot - 1) * 1.15, 0, 0.75);

            // Handle stagger timer before normal decisions.
            if (m.Phase == DenDefenderPhase.Staggered)
            {
                m.PhaseElapsed += dt;
                if (m.PhaseElapsed >= combat.StaggerSeconds)
                {
                    m.PhaseElapsed = 0;
                    m.Phase = (m.MaxHealth > 0 && m.Health / m.MaxHealth <= combat.RetreatHealthRatio)
                        ? DenDefenderPhase.Retreating
                        : DenDefenderPhase.Recovering;
                }
                continue;
            }

            // Force retreat if wounded below threshold or if the sortie has ended / wandered past leash.
            bool woundedRetreat = m.MaxHealth > 0 && (m.Health / m.MaxHealth) <= combat.RetreatHealthRatio;
            double distFromMouth = DistanceXZ(m.WorldPosition, den.MouthPoint);
            bool beyondLeash = distFromMouth > combat.LeashReturnDistance;

            if (woundedRetreat || beyondLeash || (!sortieActive && !alertStaging))
            {
                if (m.Phase != DenDefenderPhase.IdleInChamber)
                {
                    m.Phase = DenDefenderPhase.Retreating;
                    m.TargetId = null;
                    m.TargetKind = null;
                    m.ContactApplied = false;
                }
            }

            if (m.Phase == DenDefenderPhase.Retreating)
            {
                m.Assignment = DenMemberAssignment.ReadyAtMouth;
                Vector3 goal = alertStaging ? mouthStaging : chamberHome;
                StepMove(den, m, goal, (float)role.RetreatSpeed, dt, stepOnGround, combat.MaxSlopeGrade);
                if (DistanceXZ(m.WorldPosition, goal) <= 0.65)
                {
                    m.WorldPosition = goal;
                    m.FacingYaw = den.FacingOutwardYaw;
                    m.PhaseElapsed = 0;
                    if (alertStaging)
                    {
                        m.Phase = DenDefenderPhase.StagingAtMouth;
                        m.Assignment = DenMemberAssignment.ReadyAtMouth;
                    }
                    else
                    {
                        m.Phase = DenDefenderPhase.IdleInChamber;
                        m.Assignment = DenMemberAssignment.InsideChamber;
                    }
                }
                continue;
            }

            if (!sortieActive)
            {
                if (alertStaging)
                {
                    m.Assignment = DenMemberAssignment.ReadyAtMouth;
                    if (DistanceXZ(m.WorldPosition, mouthStaging) > 0.65)
                    {
                        m.Phase = DenDefenderPhase.Advancing;
                        StepMove(den, m, mouthStaging, (float)role.MoveSpeed, dt, stepOnGround, combat.MaxSlopeGrade);
                    }
                    else
                    {
                        m.Phase = DenDefenderPhase.StagingAtMouth;
                        m.WorldPosition = mouthStaging;
                        m.FacingYaw = den.FacingOutwardYaw;
                    }
                }
                else
                {
                    m.Assignment = DenMemberAssignment.InsideChamber;
                    m.Phase = DenDefenderPhase.IdleInChamber;
                    m.WorldPosition = chamberHome;
                    m.FacingYaw = den.FacingOutwardYaw;
                }
                continue;
            }

            // Active sortie! Pick or refresh target.
            // While advancing/staging (not mid-Tell/Striking/Holding), allow switching immediately to a higher-priority
            // target (e.g. Smother switching from an intruder to an active fire!), with small hysteresis on same-priority targets.
            m.Assignment = DenMemberAssignment.ReadyAtMouth;
            bool lockedInStrike = m.Phase is DenDefenderPhase.Tell or DenDefenderPhase.Striking or DenDefenderPhase.Holding;
            DenCombatTarget? chosen = lockedInStrike
                ? FindTargetById(targets, m.TargetId, den.MouthPoint, combat.MaxPursuitRadius)
                    ?? PickBestTarget(household, role, targets, combat, m.TargetId)
                : PickBestTarget(household, role, targets, combat, m.TargetId);

            if (chosen is not DenCombatTarget target)
            {
                // No valid target in pursuit range -> break off and retreat cleanly back to mouth/chamber!
                if (m.Phase is not (DenDefenderPhase.IdleInChamber or DenDefenderPhase.StagingAtMouth))
                {
                    m.Phase = DenDefenderPhase.Retreating;
                    m.PhaseElapsed = 0;
                    m.TargetId = null;
                    m.TargetKind = null;
                    m.ContactApplied = false;
                }
                continue;
            }

            m.TargetId = target.Id;
            m.TargetKind = target.Kind;

            double distToTarget = DistanceXZ(m.WorldPosition, target.WorldPosition);
            double dyToTarget = Math.Abs(m.WorldPosition.Y - target.WorldPosition.Y);

            switch (m.Phase)
            {
                case DenDefenderPhase.IdleInChamber:
                case DenDefenderPhase.StagingAtMouth:
                case DenDefenderPhase.Advancing:
                    // Close cleanly inside 78% of reach before winding up Tell so a slowly moving target cannot casually out-walk the swing.
                    if (distToTarget <= role.ReachMetres * 0.78 && dyToTarget <= 2.4)
                    {
                        m.Phase = DenDefenderPhase.Tell;
                        m.PhaseElapsed = 0;
                        m.ContactApplied = false;
                        m.LockedStrikePoint = target.WorldPosition;
                        m.FacingYaw = YawTo(m.WorldPosition, target.WorldPosition, m.FacingYaw);
                    }
                    else
                    {
                        m.Phase = DenDefenderPhase.Advancing;
                        StepMove(den, m, target.WorldPosition, (float)role.MoveSpeed, dt, stepOnGround, combat.MaxSlopeGrade);
                    }
                    break;

                case DenDefenderPhase.Tell:
                    m.PhaseElapsed += dt;
                    // Track moving target during first 70% of Tell (taking a short committed closing step if still outside 60% reach),
                    // then lock aim for the final 30% so players can actively dodge/sidestep!
                    if (m.PhaseElapsed <= role.TellSeconds * 0.70)
                    {
                        m.LockedStrikePoint = target.WorldPosition;
                        m.FacingYaw = YawTo(m.WorldPosition, target.WorldPosition, m.FacingYaw);
                        if (distToTarget > role.ReachMetres * 0.60)
                            StepMove(den, m, target.WorldPosition, (float)(role.MoveSpeed * 0.55), dt, stepOnGround, combat.MaxSlopeGrade);
                    }
                    if (m.PhaseElapsed >= role.TellSeconds)
                    {
                        m.Phase = DenDefenderPhase.Striking;
                        m.PhaseElapsed = 0;
                        m.ContactApplied = false;
                    }
                    break;

                case DenDefenderPhase.Striking:
                    m.PhaseElapsed += dt;
                    if (!m.ContactApplied && m.PhaseElapsed >= role.StrikeSeconds * 0.35)
                    {
                        m.ContactApplied = true;
                        bool hit = TryApplyRoleStrike(household, m, role, target, outEffects, ref strikesLanded, ref firesQuenched);
                        if (hit && role.HoldSeconds > 0.01 && target.Kind is DenTargetKind.Intruder or DenTargetKind.FactionActor)
                        {
                            // Tongs seized the target -> transition into brief interruptible hold!
                            m.Phase = DenDefenderPhase.Holding;
                            m.PhaseElapsed = 0;
                            break;
                        }
                    }
                    if (m.PhaseElapsed >= role.StrikeSeconds)
                    {
                        m.Phase = DenDefenderPhase.Recovering;
                        m.PhaseElapsed = 0;
                    }
                    break;

                case DenDefenderPhase.Holding:
                    m.PhaseElapsed += dt;
                    // If target escaped or hold finished, release and recover.
                    if (m.PhaseElapsed >= role.HoldSeconds || distToTarget > role.ReachMetres + 1.25)
                    {
                        m.Phase = DenDefenderPhase.Recovering;
                        m.PhaseElapsed = 0;
                    }
                    break;

                case DenDefenderPhase.Recovering:
                    m.PhaseElapsed += dt;
                    if (m.PhaseElapsed >= role.RecoverSeconds)
                    {
                        m.Phase = DenDefenderPhase.Advancing;
                        m.PhaseElapsed = 0;
                    }
                    break;
            }
        }
    }

    private static bool TryApplyRoleStrike(
        DenHouseholdState household,
        DenHouseholdState.Member m,
        DenDefenderRoleSpec role,
        in DenCombatTarget target,
        List<DenCombatEffect> outEffects,
        ref int strikesLanded,
        ref int firesQuenched)
    {
        // Dodgeable contact check: target must still be within contact distance of the locked strike zone AND within defender reach.
        double distFromLocked = DistanceXZ(target.WorldPosition, m.LockedStrikePoint);
        double distFromDefender = DistanceXZ(target.WorldPosition, m.WorldPosition);
        double dy = Math.Abs(target.WorldPosition.Y - m.WorldPosition.Y);
        if (dy > 2.4 || distFromDefender > role.ReachMetres + 0.55 || distFromLocked > role.ContactRadiusMetres + 0.65)
            return false;

        strikesLanded++;
        string roleKey = m.Role.ToLowerInvariant();
        Vector3 toTarget = target.WorldPosition - m.WorldPosition;
        toTarget.Y = 0;
        Vector3 fwd = toTarget.LengthSquared() > 1e-4f
            ? Vector3.Normalize(toTarget)
            : new Vector3(MathF.Sin(m.FacingYaw), 0f, MathF.Cos(m.FacingYaw));

        if (target.Kind is DenTargetKind.Fire or DenTargetKind.Smoke)
        {
            firesQuenched++;
            outEffects.Add(new DenCombatEffect(
                household.Den.Id, m.Id, m.Role,
                DenCombatEffectKind.QuenchFire,
                target.Id, 0, target.WorldPosition,
                Vector3.Zero, 0, 0, 0, (float)role.QuenchRadiusMetres));
            return true;
        }

        if (target.Kind == DenTargetKind.Convoy)
        {
            Vector3 pull = role.PullMetres > 0 ? -fwd * (float)role.PullMetres : fwd * (float)role.PushMetres;
            outEffects.Add(new DenCombatEffect(
                household.Den.Id, m.Id, m.Role,
                DenCombatEffectKind.HaltConvoy,
                target.Id, target.ActorIdValue, target.WorldPosition,
                pull, role.Damage, role.BreathDrain, Math.Max(1.5, role.HoldSeconds), (float)role.QuenchRadiusMetres));
            return true;
        }

        // Player or other-faction actor contact:
        // - Crook pulls back toward defender/den (-fwd * PullMetres)
        // - Smother shoves outward with soaked felt screen (+fwd * PushMetres) and also quenches nearby embers
        // - Tongs clamps and seizes (SeizeActor for HoldSeconds)
        Vector3 displacement = Vector3.Zero;
        if (role.PullMetres > 0.01) displacement = -fwd * (float)role.PullMetres;
        else if (role.PushMetres > 0.01) displacement = fwd * (float)role.PushMetres;

        outEffects.Add(new DenCombatEffect(
            household.Den.Id, m.Id, m.Role,
            DenCombatEffectKind.DamageAndMoveActor,
            target.Id, target.ActorIdValue, target.WorldPosition,
            displacement, role.Damage, role.BreathDrain, role.HoldSeconds, 0f));

        if (role.HoldSeconds > 0.01)
        {
            outEffects.Add(new DenCombatEffect(
                household.Den.Id, m.Id, m.Role,
                DenCombatEffectKind.SeizeActor,
                target.Id, target.ActorIdValue, target.WorldPosition,
                Vector3.Zero, 0, 0, role.HoldSeconds, 0f));
        }

        if (roleKey == "smother" && role.QuenchRadiusMetres > 0.1)
        {
            outEffects.Add(new DenCombatEffect(
                household.Den.Id, m.Id, m.Role,
                DenCombatEffectKind.QuenchFire,
                target.Id, 0, target.WorldPosition,
                Vector3.Zero, 0, 0, 0, (float)role.QuenchRadiusMetres));
        }
        return true;
    }

    private static DenCombatTarget? FindTargetById(
        ReadOnlySpan<DenCombatTarget> targets,
        string? targetId,
        Vector3 mouthWorld,
        double maxPursuitRadius)
    {
        if (string.IsNullOrEmpty(targetId)) return null;
        double maxSq = maxPursuitRadius * maxPursuitRadius;
        for (int i = 0; i < targets.Length; i++)
        {
            if (!string.Equals(targets[i].Id, targetId, StringComparison.OrdinalIgnoreCase)) continue;
            if (DistanceSqXZ(targets[i].WorldPosition, mouthWorld) <= maxSq)
                return targets[i];
        }
        return null;
    }

    private static DenCombatTarget? PickBestTarget(
        DenHouseholdState household,
        DenDefenderRoleSpec role,
        ReadOnlySpan<DenCombatTarget> targets,
        DenCombatSpec combat,
        string? currentTargetId = null)
    {
        if (targets.IsEmpty) return null;
        ChaosDen den = household.Den;
        double maxSq = combat.MaxPursuitRadius * combat.MaxPursuitRadius;
        string[] priorities = role.ResolvedPriorities;

        DenCombatTarget? best = null;
        double bestScore = double.NegativeInfinity;

        for (int i = 0; i < targets.Length; i++)
        {
            DenCombatTarget t = targets[i];
            double distSq = DistanceSqXZ(t.WorldPosition, den.MouthPoint);
            if (distSq > maxSq) continue;

            // Convoy targeting rule: in clear air, ignore passing convoys unless smoky or remembered repeat threat!
            if (t.Kind == DenTargetKind.Convoy
                && !t.IsSmoky
                && household.State != DenAlertState.SmokeHazard
                && household.RepeatCountFor(t.Id) < 2)
            {
                continue;
            }

            // During pure SmokeHazard, focus on fires/smoke or guards standing near the fire/mouth; ignore distant passersby.
            if (household.State == DenAlertState.SmokeHazard
                && t.Kind is DenTargetKind.Intruder or DenTargetKind.FactionActor
                && distSq > 18.0 * 18.0)
            {
                continue;
            }

            int prioIndex = PriorityIndex(priorities, t.Kind);
            if (prioIndex < 0) continue;

            double dist = Math.Sqrt(distSq);
            double sticky = !string.IsNullOrEmpty(currentTargetId)
                && string.Equals(t.Id, currentTargetId, StringComparison.OrdinalIgnoreCase)
                ? 4.0 : 0.0;
            double score = (priorities.Length - prioIndex) * 100.0 - dist + sticky;
            if (score > bestScore)
            {
                bestScore = score;
                best = t;
            }
        }
        return best;
    }

    private static int PriorityIndex(string[] priorities, DenTargetKind kind)
    {
        string name = kind.ToString();
        for (int i = 0; i < priorities.Length; i++)
            if (string.Equals(priorities[i], name, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    /// <summary>
    /// Guides defenders cleanly along the exact carved fissure throat centerline (<see cref="ChaosDen.ThroatCenterU"/>)
    /// whenever crossing between the interior nursery and the exterior hillside so they never clip chamber shoulders or throat walls.
    /// </summary>
    private static Vector3 NextWaypointToward(ChaosDen den, Vector3 current, Vector3 finalGoal)
    {
        den.LocalFromWorld(current.X, current.Z, out double curU, out double curW);
        den.LocalFromWorld(finalGoal.X, finalGoal.Z, out _, out double goalW);
        double throatLen = den.Spec.Geometry.Throat.Length;
        double mouthClearHalf = den.Spec.Geometry.Mouth.Width * 0.32;

        // Heading out of the den (chamber -> throat centerline -> mouthStaging or exterior target)
        if (curW > -0.35 && goalW < throatLen && curW > goalW + 0.5)
        {
            double bendU = den.ThroatCenterU(throatLen);
            if (curW > throatLen + 0.2)
            {
                if (Math.Abs(curU - bendU) > 0.45)
                    return den.WorldFromLocal(bendU, 0, Math.Max(throatLen + 1.0, curW));
                return den.WorldFromLocal(bendU, 0, throatLen - 0.5);
            }
            double nextW = Math.Max(Math.Min(-0.9, goalW), curW - 1.25);
            if (goalW > 0.0) nextW = Math.Max(goalW, curW - 1.25);
            double nextU = nextW > 0 ? den.ThroatCenterU(nextW) : 0.0;
            return den.WorldFromLocal(nextU, 0, nextW);
        }

        // Returning into the den (exterior -> mouth apron -> throat centerline -> chamber)
        if (curW < throatLen + 0.25 && goalW > throatLen + 0.25)
        {
            if (curW < -0.45 && Math.Abs(curU) > mouthClearHalf)
                return den.WorldFromLocal(0, 0, -0.75);
            double nextW = Math.Min(throatLen + 0.75, curW + 1.25);
            double nextU = den.ThroatCenterU(Math.Max(0.0, nextW));
            return den.WorldFromLocal(nextU, 0, nextW);
        }

        return finalGoal;
    }

    private static void StepMove(
        ChaosDen den,
        DenHouseholdState.Member m,
        Vector3 finalGoal,
        float speed,
        double dt,
        Func<Vector3, Vector3, float, Vector3>? stepOnGround,
        double maxSlopeGrade)
    {
        float maxStep = (float)(speed * dt);
        if (maxStep <= 1e-5f) return;

        Vector3 goal = NextWaypointToward(den, m.WorldPosition, finalGoal);
        Vector3 next;
        if (stepOnGround is not null)
        {
            next = stepOnGround(m.WorldPosition, goal, maxStep);
        }
        else
        {
            Vector3 diff = goal - m.WorldPosition;
            float horiz = MathF.Sqrt(diff.X * diff.X + diff.Z * diff.Z);
            if (horiz <= maxStep)
            {
                next = goal;
            }
            else
            {
                float frac = maxStep / horiz;
                next = new Vector3(
                    m.WorldPosition.X + diff.X * frac,
                    m.WorldPosition.Y + diff.Y * frac,
                    m.WorldPosition.Z + diff.Z * frac);
            }
        }

        // Enforce step/slope limit so defenders step cleanly down 12.5 cm voxel terraces at 60 Hz
        // while never teleporting vertically up or down sheer cliff walls.
        float movedHoriz = MathF.Sqrt(MathF.Pow(next.X - m.WorldPosition.X, 2) + MathF.Pow(next.Z - m.WorldPosition.Z, 2));
        float movedY = MathF.Abs(next.Y - m.WorldPosition.Y);
        float allowedDy = MathF.Max(0.55f, movedHoriz * (float)(maxSlopeGrade + 0.35));
        if (movedHoriz > 1e-3f && movedY <= allowedDy)
        {
            m.FacingYaw = YawTo(m.WorldPosition, next, m.FacingYaw);
            m.WorldPosition = next;
            m.WalkCycle += movedHoriz / 1.6;
        }
        else if (movedHoriz <= 1e-3f && movedY <= 0.35f)
        {
            m.WorldPosition = next;
        }
    }

    private static float YawTo(Vector3 from, Vector3 to, float fallback)
    {
        float dx = to.X - from.X, dz = to.Z - from.Z;
        return dx * dx + dz * dz > 1e-5f ? MathF.Atan2(dx, dz) : fallback;
    }

    private static double DistanceXZ(Vector3 a, Vector3 b) => Math.Sqrt(DistanceSqXZ(a, b));
    private static double DistanceSqXZ(Vector3 a, Vector3 b)
    {
        double dx = a.X - b.X, dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }
}
