using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;

namespace Chaos.World;

/// <summary>Serializable in-flight iron bomb state in valley metres so active bombs survive save/reload.</summary>
internal readonly record struct ThrownBombState(
    Vector3 WorldPos,
    Vector3 Velocity,
    Quaternion Rotation,
    Vector3 SpinAxis,
    float FuseRemaining,
    float BlastRadius,
    float BlastPower,
    double MaxDamage,
    float Impulse,
    bool ShortLob);

/// <summary>Reported when an iron bomb detonates so presentation can trigger fireball, smoke, and spark effects.</summary>
internal readonly record struct BombDetonation(
    Vector3 LocalPos,
    float BlastRadius,
    int RemovedVoxels,
    uint DominantMaterial,
    int ActorsHit,
    int CratesBroken);

/// <summary>
/// Authoritative simulation for player-thrown cast-iron bombs:
/// handles wind-up to release, ballistic flight with wall/ground bounce and friction,
/// burning fuse countdown, persistent 12.5 cm voxel crater excavation, loose cargo shattering,
/// and line-of-sight-attenuated blast damage &amp; knockback to actors and range targets.
/// </summary>
internal sealed class ThrownBombs(ChaosWorld world)
{
    private const float Gravity = 9.81f;
    private const float BombRadius = 0.065f;
    private const float Restitution = 0.24f;
    private const float SurfaceFriction = 0.48f;
    private const float FullThrowSpeed = 14.5f;
    private const float FullThrowLift = 3.2f;
    private const float ShortLobSpeed = 4.8f;
    private const float ShortLobLift = 1.1f;
    private const float FullFuseSeconds = 2.0f;
    private const float ShortFuseSeconds = 1.5f;
    private const float MaxSubstepSeconds = 1f / 60f;

    private sealed class ActiveBomb
    {
        public Vector3 LocalPos;
        public Vector3 Velocity;
        public Quaternion Rotation;
        public Vector3 SpinAxis;
        public float FuseRemaining;
        public float BlastRadius;
        public float BlastPower;
        public double MaxDamage;
        public float Impulse;
        public bool ShortLob;
        public float SparkCooldown;
    }

    private sealed class PendingThrow
    {
        public WeaponSpec Spec = null!;
        public bool ShortLob;
        public float Elapsed;
        public Vector3 Eyes;
        public Vector3 Aim;
    }

    private readonly List<ActiveBomb> active = [];
    private readonly List<ActorId> blastActors = [];
    private PendingThrow? pending;
    private Vector3 lastEyes;
    private Vector3 lastAim = -Vector3.UnitZ;

    internal int ActiveCount => active.Count;
    internal bool WindingUp => pending is not null;
    internal BombDetonation? LastDetonation { get; private set; }
    internal Action<BombDetonation>? OnDetonated { get; set; }
    internal Action<Vector3, Vector3>? OnFuseSpark { get; set; }

    internal void Restore(ThrownBombState[]? saved, Vector3 sceneOrigin)
    {
        active.Clear();
        pending = null;
        if (saved is null) return;
        foreach (ThrownBombState s in saved)
        {
            if (s.FuseRemaining <= 0f) continue;
            active.Add(new ActiveBomb
            {
                LocalPos = s.WorldPos - sceneOrigin,
                Velocity = s.Velocity,
                Rotation = s.Rotation == default ? Quaternion.Identity : Quaternion.Normalize(s.Rotation),
                SpinAxis = s.SpinAxis.LengthSquared() > 1e-6f ? Vector3.Normalize(s.SpinAxis) : Vector3.UnitX,
                FuseRemaining = s.FuseRemaining,
                BlastRadius = s.BlastRadius > 0 ? s.BlastRadius : 2.6f,
                BlastPower = s.BlastPower > 0 ? s.BlastPower : 4.6f,
                MaxDamage = s.MaxDamage > 0 ? s.MaxDamage : 4.5,
                Impulse = s.Impulse > 0 ? s.Impulse : 32f,
                ShortLob = s.ShortLob,
            });
        }
    }

    internal ThrownBombState[]? Save(Vector3 sceneOrigin)
    {
        if (active.Count == 0) return null;
        ThrownBombState[] list = new ThrownBombState[active.Count];
        for (int i = 0; i < active.Count; i++)
        {
            ActiveBomb b = active[i];
            list[i] = new ThrownBombState(
                b.LocalPos + sceneOrigin,
                b.Velocity,
                b.Rotation,
                b.SpinAxis,
                b.FuseRemaining,
                b.BlastRadius,
                b.BlastPower,
                b.MaxDamage,
                b.Impulse,
                b.ShortLob);
        }
        return list;
    }

    internal void Rebase(Vector3 delta)
    {
        lastEyes += delta;
        if (pending is not null) pending.Eyes += delta;
        for (int i = 0; i < active.Count; i++)
            active[i].LocalPos += delta;
    }

    internal void CancelWindUp() => pending = null;

    internal bool BeginThrow(WeaponSpec spec, bool shortLob)
    {
        if (pending is not null) return false;
        if (world.PlayerItemCount(ChaosGoods.Bomb.Id) == 0) return false;
        pending = new PendingThrow
        {
            Spec = spec,
            ShortLob = shortLob,
            Elapsed = 0f,
            Eyes = lastEyes,
            Aim = lastAim,
        };
        return true;
    }

    internal void Aim(Vector3 eyes, Vector3 aim)
    {
        lastEyes = eyes;
        if (aim.LengthSquared() > 1e-8f) lastAim = Vector3.Normalize(aim);
        if (pending is null) return;
        pending.Eyes = lastEyes;
        pending.Aim = lastAim;
    }

    internal void Step(float seconds, Vector3 sceneOrigin)
    {
        if (seconds <= 0f) return;

        // 1. Step already-flying bombs first so step-size invariance holds when a new bomb launches mid-step.
        for (int i = active.Count - 1; i >= 0; i--)
            StepActiveBomb(i, seconds, sceneOrigin);

        // 2. Advance pending throw wind-up; consume real pack bomb and launch at exact Release moment.
        if (pending is { } wind)
        {
            Doing? doing = world.TryDoingOf(world.Player);
            bool interrupted = world.Armory.Selected != "bomb"
                || world.Ledger.FateOf(world.Player) != Fate.Alive
                || (doing is not null && doing.Attack?.Name != wind.Spec.Id && wind.Elapsed < wind.Spec.WindUp - 0.001f);
            if (interrupted)
            {
                pending = null;
                return;
            }

            wind.Elapsed += seconds;
            if (wind.Elapsed >= wind.Spec.WindUp)
            {
                float postRelease = MathF.Min(seconds, wind.Elapsed - wind.Spec.WindUp);
                pending = null;
                if (Launch(wind) && postRelease > 1e-6f)
                    StepActiveBomb(active.Count - 1, postRelease, sceneOrigin);
            }
        }
    }

    private void StepActiveBomb(int index, float seconds, Vector3 sceneOrigin)
    {
        ActiveBomb bomb = active[index];
        float left = seconds;
        while (left > 1e-6f && bomb.FuseRemaining > 0f)
        {
            float dt = MathF.Min(left, MaxSubstepSeconds);
            left -= dt;
            StepBallistic(bomb, dt);
            bomb.FuseRemaining -= dt;
            bomb.SparkCooldown -= dt;
            if (bomb.SparkCooldown <= 0f)
            {
                bomb.SparkCooldown = 0.055f;
                Vector3 fuseTip = bomb.LocalPos + Vector3.Transform(new Vector3(0.035f, 0.072f, -0.01f), bomb.Rotation);
                OnFuseSpark?.Invoke(fuseTip, Vector3.Normalize(Vector3.UnitY + bomb.Velocity * 0.08f));
            }
        }

        if (bomb.FuseRemaining <= 0f)
        {
            active.RemoveAt(index);
            Detonate(bomb, sceneOrigin);
        }
    }

    internal void ReadVisualPoses(List<Transform> into)
    {
        for (int i = 0; i < active.Count; i++)
        {
            ActiveBomb b = active[i];
            into.Add(new Transform(b.LocalPos, b.Rotation, Vector3.One));
        }
    }

    private bool Launch(PendingThrow wind)
    {
        // Debit 1 real iron bomb from the player's Worlds pack at release.
        if (!world.ConsumePlayerItem(ChaosGoods.Bomb, 1))
            return false;

        Vector3 forward = wind.Aim;
        Vector3 right = Vector3.Cross(forward, Vector3.UnitY);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, forward);

        Vector3 start = wind.Eyes + forward * 0.42f + right * 0.14f - up * 0.08f;
        // Clamp spawn point if standing nose-to-wall so the bomb never spawns inside geometry.
        float clear = world.Walk.Barriers.Clear(Reaching.Blow, wind.Eyes, start, out SpatialHit block);
        if (block.Present && clear < Vector3.Distance(wind.Eyes, start))
            start = block.Point + block.Normal * (BombRadius + 0.02f);

        float speed = wind.ShortLob ? ShortLobSpeed : FullThrowSpeed;
        float lift = wind.ShortLob ? ShortLobLift : FullThrowLift;
        Vector3 vel = forward * speed + up * lift;
        Quaternion rot = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, forward, up));

        active.Add(new ActiveBomb
        {
            LocalPos = start,
            Velocity = vel,
            Rotation = rot,
            SpinAxis = right,
            FuseRemaining = wind.ShortLob ? ShortFuseSeconds : FullFuseSeconds,
            BlastRadius = wind.Spec.BlastRadius > 0f ? wind.Spec.BlastRadius : 2.6f,
            BlastPower = wind.Spec.Power > 0f ? wind.Spec.Power : 4.6f,
            MaxDamage = wind.Spec.Damage > 0 ? wind.Spec.Damage : 4.5,
            Impulse = wind.Spec.Impulse > 0f ? wind.Spec.Impulse : 32f,
            ShortLob = wind.ShortLob,
        });

        // If that was the player's last bomb, drop back to bare hands once release clears.
        world.SyncArmoryWithPack();
        return true;
    }

    private void StepBallistic(ActiveBomb bomb, float dt)
    {
        bomb.Velocity.Y -= Gravity * dt;
        Vector3 step = bomb.Velocity * dt;
        float dist = step.Length();
        if (dist < 1e-6f) return;

        Vector3 dir = step / dist;
        Vector3 from = bomb.LocalPos;
        Vector3 to = from + step;
        float travel = world.Walk.Barriers.Clear(Reaching.Blow, from, to + dir * BombRadius, out SpatialHit wall);
        DynamicsRayHit cargoHit = world.Cargo.Cast(from, dir, dist + BombRadius);

        bool hitCargo = cargoHit.Hit && (!wall.Present || cargoHit.Distance < travel);
        bool hitWall = wall.Present && travel <= dist + BombRadius && !hitCargo;

        if (hitCargo)
        {
            Vector3 normal = cargoHit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(cargoHit.Normal) : -dir;
            bomb.LocalPos = cargoHit.Point + normal * BombRadius;
            Bounce(bomb, normal);
            world.Cargo.Strike(cargoHit, dir * 1.4f);
        }
        else if (hitWall)
        {
            Vector3 normal = wall.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(wall.Normal) : -dir;
            bomb.LocalPos = wall.Point + normal * BombRadius;
            Bounce(bomb, normal);
        }
        else
        {
            bomb.LocalPos = to;
            float spinRate = MathF.Min(16f, bomb.Velocity.Length() * 1.15f);
            bomb.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(bomb.SpinAxis, -spinRate * dt) * bomb.Rotation);
        }
    }

    private static void Bounce(ActiveBomb bomb, Vector3 normal)
    {
        float vn = Vector3.Dot(bomb.Velocity, normal);
        if (vn < 0f)
        {
            Vector3 normalComp = normal * vn;
            Vector3 tangent = bomb.Velocity - normalComp;
            bomb.Velocity = tangent * SurfaceFriction - normalComp * Restitution;
        }
        if (normal.Y > 0.5f && bomb.Velocity.LengthSquared() < 0.45f)
            bomb.Velocity = Vector3.Zero;
    }

    private void Detonate(ActiveBomb bomb, Vector3 sceneOrigin)
    {
        int removed = 0;
        uint dominantSlot = (uint)ChaosTerrainMaterial.Soil;
        if (world.IsOnValley && world.LoadedGround.Country is { } country)
        {
            ChaosBlastResult blast = country.BlastAt(bomb.LocalPos, bomb.BlastRadius, bomb.BlastPower, out dominantSlot);
            removed = blast.RemovedVoxels;
            if (removed > 0)
            {
                world.OnAutosaveReason?.Invoke(Chaos.Saving.ChaosSaves.Crater);
                world.Cargo.Scatter(
                    bomb.LocalPos + Vector3.UnitY * 0.25f,
                    Vector3.UnitY,
                    Vector3.UnitY * 14f,
                    ChaosVoxelPalette.ChipColor(dominantSlot),
                    Math.Min(10, removed));
            }
        }

        // Shatter and throw loose physics crates within blast reach.
        int cratesBroken = world.Cargo.Blast(bomb.LocalPos, bomb.BlastRadius * 1.9f, bomb.Impulse, (float)bomb.MaxDamage);

        // Hit breakable range targets within blast radius.
        float damageRadius = bomb.BlastRadius * 1.85f;
        Vector3 worldBlast = bomb.LocalPos + sceneOrigin;
        foreach (RangeTargetState target in world.Range.Targets)
        {
            if (Vector3.Distance(target.WorldCentre, worldBlast) <= damageRadius)
                world.Range.RecordBreakableHit(target.Key, WeaponIds.BombThrow);
        }

        // Damage and knock back every living actor within blast reach (attenuated by distance and solid cover).
        int actorsHit = 0;
        blastActors.Clear();
        foreach (ActorId who in world.Roster.Awake) blastActors.Add(who);
        Vector3 blastEye = bomb.LocalPos + Vector3.UnitY * 0.18f;
        foreach (ActorId who in blastActors)
        {
            if (world.Ledger.FateOf(who) != Fate.Alive) continue;
            Standing standing = world.Roster.StandingOf(who);
            Vector3 chest = standing.Feet + Vector3.UnitY * (standing.Body.Height * 0.55f);
            Vector3 diff = chest - blastEye;
            float dist = diff.Length();
            if (dist > damageRadius) continue;

            float falloff = Math.Clamp(1f - dist / damageRadius, 0.12f, 1f);
            bool occluded = dist > 0.35f && world.Walk.Barriers.Stops(Reaching.Look, blastEye, chest);
            float cover = occluded ? 0.35f : 1f;
            double dmg = bomb.MaxDamage * falloff * cover;
            if (who == world.Player) dmg *= 0.65; // Forgiving self-damage tuning while testing demolitions.

            if (dmg > 0.05)
            {
                world.Harm.Hurt(who, new Blow(dmg, WeaponIds.BombThrow, world.Player));
                actorsHit++;
            }

            Vector3 dir = dist > 1e-4f ? diff / dist : Vector3.UnitY;
            Vector3 horiz = new(dir.X, 0f, dir.Z);
            if (horiz.LengthSquared() > 1e-6f)
            {
                Vector3 push = Vector3.Normalize(horiz) * (falloff * cover * 0.85f);
                world.ApplyBlastPush(who, push);
            }
        }

        BombDetonation result = new(bomb.LocalPos, bomb.BlastRadius, removed, dominantSlot, actorsHit, cratesBroken);
        LastDetonation = result;
        world.Blows.RecordBlast(world.Clock.Now, result);
        world.SetNotice($"Iron bomb detonated — blasted {removed} cubes" + (actorsHit > 0 ? $", {actorsHit} hit" : "") + (cratesBroken > 0 ? $", {cratesBroken} crates shattered" : "") + ".");
        OnDetonated?.Invoke(result);
    }
}
