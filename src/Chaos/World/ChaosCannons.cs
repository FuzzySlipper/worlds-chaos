using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Chaos.Range;
using Chaos.Saving;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Playing;

namespace Chaos.World;

internal enum CannonAmmoKind : byte
{
    RoundShot = 0,
    ExplosiveShell = 1,
    Grapeshot = 2,
}

/// <summary>Serializable persistent state for one working cannon or artillery test wall.</summary>
internal sealed record CannonSaveState(
    string Id,
    CannonAmmoKind Ammo,
    float YawOffsetRadians,
    float PitchRadians,
    int[]? CarriageRemoved = null,
    int[]? BarrelRemoved = null,
    bool Dismounted = false,
    bool Destroyed = false);

internal readonly record struct CannonFireEvent(
    string CannonId,
    CannonAmmoKind Ammo,
    Vector3 MuzzleLocal,
    Vector3 MuzzleDir,
    Vector3 VentLocal,
    Vector3 VentUp,
    Vector3 CarriageFloorLocal);

internal readonly record struct CannonVentEvent(Vector3 VentLocal, Vector3 VentUp);

internal readonly record struct CannonProjectileImpact(
    CannonAmmoKind Ammo,
    Vector3 LocalPos,
    Vector3 Normal,
    Vector3 Velocity,
    ShotMaterial Material,
    Color Color,
    int RemovedVoxels,
    bool Bounced);

/// <summary>
/// Owns all live, animated, destructible voxel cannons (Firing Range battery + Painted Heights corner bastions),
/// their destructible Firing Range masonry-and-timber test parapet, and 120 Hz deterministic artillery ballistics
/// (careening solid roundshot, Worlds-integrated fused explosive shells, and multi-pellet musket-style grapeshot).
/// </summary>
internal sealed class ChaosCannons : IDisposable
{
    internal const float FuseSeconds = 0.85f;
    internal const float RecoilSeconds = 1.45f;
    internal const float ActiveRadiusMetres = 195f;
    internal const float MinPitchDegrees = -8f;
    internal const float MaxPitchDegrees = 28f;
    internal const float TraverseSpeedRad = 0.72f;
    internal const float ElevateSpeedRad = 0.45f;
    internal const int GrapeshotPelletCount = 14;

    private const float Tick = 1f / 120f;
    private const float FuseSparkInterval = 0.045f;
    private const float ShellTrailInterval = 0.032f;
    private const float RoundTrailInterval = 0.040f;
    private const float CarriageCollapseIntegrity = 0.56f;
    private const float BarrelDestroyIntegrity = 0.58f;
    private const float InteractReachMetres = 3.6f;

    // Dedicated disjoint Engine ID bands (never overlap towns 48M+, range 500K, cottage 91K).
    private const ulong FirstColliderId = 96_000_000UL;
    private const ulong FirstWheelFactId = 96_020_000UL;
    private const ulong FirstFuseFactId = 96_030_000UL;
    private const ulong FirstBallFactId = 96_040_000UL;

    private readonly IEngineContext engine;
    private readonly ChaosWorld world;
    private readonly ShotDamage grapeDamage;
    private readonly List<CannonUnit> cannons = [];
    private readonly Dictionary<ulong, (CannonUnit? Cannon, DestructibleVoxelPart Part)> partByInstance = [];
    private readonly Dictionary<string, CannonSaveState> savedStates = new(StringComparer.Ordinal);
    private readonly List<FlyingBall> balls = [];
    private readonly List<GrapePellet> pellets = [];
    private readonly List<IDisposable> ownedMeshes = [];
    private readonly HashSet<string> syncedDistricts = new(StringComparer.Ordinal);

    private ChaosCottagePalette? palette;
    private DestructibleVoxelPart? rangeWall;
    private Vector3 rangeWallWorld;
    private Quaternion rangeWallTurn = Quaternion.Identity;
    private MeshResource? rangeWallMesh;
    private Appearance? rangeWallLook;
    private bool rangeWallResident;

    private Appearance? wheelLook;
    private Appearance? fuseLook;
    private Appearance? roundShotLook;
    private Appearance? shellLook;
    private AppearanceFact[] factsBuffer = new AppearanceFact[128];

    private float simOwed;
    private ulong nextInstanceId = FirstColliderId;
    private ulong nextProjectileId = 1;
    private long lastOriginX = long.MinValue;
    private long lastOriginZ = long.MinValue;
    private bool visualsInitialized;
    private bool disposed;

    internal ChaosCannons(IEngineContext engine, ChaosWorld world, IReadOnlyList<CannonSaveState>? saved = null)
    {
        this.engine = engine;
        this.world = world;
        grapeDamage = new ShotDamage(engine.Voxel);

        if (saved is not null)
        {
            foreach (CannonSaveState s in saved)
                savedStates[s.Id] = s;
        }

        InstallRangeBattery();
    }

    internal Action<CannonFireEvent>? OnCannonFired { get; set; }
    internal Action<CannonVentEvent>? OnVentFlash { get; set; }
    internal Action<Vector3, Vector3>? OnFuseSpark { get; set; }
    internal Action<Vector3, Vector3, bool>? OnProjectileTrail { get; set; }
    internal Action<CannonProjectileImpact>? OnProjectileImpact { get; set; }
    internal Action<Vector3, float>? OnDeckThump { get; set; }
    internal Action<BallHit>? OnGrapeHit { get; set; }
    internal Action<Vector3, Vector3>? OnGrapeStreak { get; set; }

    internal CannonUnit? MannedCannon { get; private set; }
    internal IReadOnlyList<CannonUnit> All => cannons;
    internal int ActiveProjectileCount => balls.Count + pellets.Count;
    internal int ActiveBallCount => balls.Count;
    internal int ActivePelletCount => pellets.Count;
    internal int TotalShotsFired { get; private set; }
    internal int TotalRoundBounces { get; private set; }
    internal int TotalWallCubesRemoved => rangeWall?.Removed.Count ?? 0;
    internal Vector3 RangeBatteryWorld { get; private set; }
    internal Vector3 RangeWallWorld => rangeWallWorld;
    internal DestructibleVoxelPart? RangeWall => rangeWall;

    internal static string AmmoLabel(CannonAmmoKind ammo) => ammo switch
    {
        CannonAmmoKind.RoundShot => "Round Shot",
        CannonAmmoKind.ExplosiveShell => "Explosive Shell",
        CannonAmmoKind.Grapeshot => "Grapeshot",
        _ => "Round Shot",
    };

    internal static bool TryParseAmmo(string text, out CannonAmmoKind ammo)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "round" or "roundshot" or "ball" or "solid" or "iron":
                ammo = CannonAmmoKind.RoundShot;
                return true;
            case "shell" or "explosive" or "bomb" or "mortar":
                ammo = CannonAmmoKind.ExplosiveShell;
                return true;
            case "grape" or "grapeshot" or "canister" or "scatter":
                ammo = CannonAmmoKind.Grapeshot;
                return true;
            default:
                ammo = CannonAmmoKind.RoundShot;
                return false;
        }
    }

    private void InstallRangeBattery()
    {
        ChaosLand land = world.Land;
        Vector3 fw = world.Range.FiringWorld;

        double c1x = fw.X;
        double c1z = fw.Z - 7.5;
        float c1y = (float)ChaosVoxelPitch.Snap(land.StandHeightAt(c1x, c1z), ChaosVoxelPitch.Medium);
        RangeBatteryWorld = new Vector3((float)c1x, c1y, (float)c1z);

        // Primary Firing Range gun aimed straight East (+X, yaw = -PI/2) at the destructible test parapet 28 m away.
        AddCannon(
            id: "range-east",
            name: "Range East Cannon",
            worldPivot: RangeBatteryWorld,
            baseYaw: -MathF.PI * 0.5f,
            maxTraverseRad: 68f * MathF.PI / 180f,
            initialPitchDeg: 2.2f,
            seed: land.Seed ^ 0xCA01_0001UL);

        // Second Firing Range gun slightly north-west, useful both for flanking fire and testing destructible carriage vs barrel.
        double c2x = fw.X - 1.5;
        double c2z = fw.Z - 12.5;
        float c2y = (float)ChaosVoxelPitch.Snap(land.StandHeightAt(c2x, c2z), ChaosVoxelPitch.Medium);
        AddCannon(
            id: "range-north",
            name: "Range North Cannon",
            worldPivot: new Vector3((float)c2x, c2y, (float)c2z),
            baseYaw: -MathF.PI * 0.5f + 0.14f,
            maxTraverseRad: 72f * MathF.PI / 180f,
            initialPitchDeg: 3.5f,
            seed: land.Seed ^ 0xCA01_0002UL);

        // Destructible stone-and-timber artillery test breastwork 28 m due East of Range East Cannon.
        double wx = fw.X + 28.0;
        double wz = fw.Z - 7.5;
        float wy = (float)ChaosVoxelPitch.Snap(land.StandHeightAt(wx, wz), ChaosVoxelPitch.Medium);
        rangeWallWorld = new Vector3((float)wx, wy, (float)wz);
        rangeWallTurn = Quaternion.Identity;
        savedStates.TryGetValue("range-wall", out CannonSaveState? wallState);
        rangeWall = new DestructibleVoxelPart(
            CannonPartKind.TargetWall,
            nextInstanceId++,
            CannonMesh.RangeWallTemplate,
            wallState?.CarriageRemoved,
            anchorBottom: true);
        partByInstance[rangeWall.InstanceId] = (null, rangeWall);
    }

    private CannonUnit AddCannon(string id, string name, Vector3 worldPivot, float baseYaw, float maxTraverseRad, float initialPitchDeg, ulong seed)
    {
        savedStates.TryGetValue(id, out CannonSaveState? saved);
        ulong carriageId = nextInstanceId++;
        ulong barrelId = nextInstanceId++;
        DestructibleVoxelPart carriage = new(CannonPartKind.Carriage, carriageId, CannonMesh.CarriageTemplate, saved?.CarriageRemoved, anchorBottom: true);
        DestructibleVoxelPart barrel = new(CannonPartKind.Barrel, barrelId, CannonMesh.BarrelTemplate, saved?.BarrelRemoved, anchorBottom: false);

        CannonUnit unit = new(
            id,
            name,
            worldPivot,
            baseYaw,
            maxTraverseRad,
            seed,
            carriage,
            barrel,
            saved?.Ammo ?? CannonAmmoKind.RoundShot,
            saved?.YawOffsetRadians ?? 0f,
            saved?.PitchRadians ?? (initialPitchDeg * MathF.PI / 180f),
            saved?.Dismounted ?? false,
            saved?.Destroyed ?? false);

        cannons.Add(unit);
        partByInstance[carriageId] = (unit, carriage);
        partByInstance[barrelId] = (unit, barrel);
        return unit;
    }

    /// <summary>
    /// Upgrades Painted Heights' 4 corner bastion guns into live animated, destructible cannons
    /// and suppresses their static duplicate instances on the town renderer (keeping Blueprint.Instances intact).
    /// </summary>
    internal void SyncDistrictBatteries(ChaosVoxelCountry? country)
    {
        if (disposed || country is null) return;
        for (int t = 0; t < country.ActiveTowns.Count; t++)
        {
            ChaosValleyTown town = country.ActiveTowns[t];
            if (town.Site.Set != "heights" || town.Blueprint is not { } bp) continue;
            town.SuppressStaticGunMeshes = true;
            if (!syncedDistricts.Add(town.Site.Set)) continue;

            Vector3 staticFoot = ShiftMotion.Battery.Gun.Foot * (ChaosCottage.VoxelSize * ShiftMotion.Battery.Gun.PitchCells);
            int idx = 0;
            for (int i = 0; i < bp.Instances.Count; i++)
            {
                PorteInstance inst = bp.Instances[i];
                if (inst.MeshKey != "heights/gun") continue;
                Vector3 pivotFromOrigin = inst.PositionFromOrigin + Vector3.Transform(staticFoot, inst.Turn);
                Vector3 worldPivot = bp.Origin + pivotFromOrigin;
                Vector3 fwd = Vector3.Transform(-Vector3.UnitZ, inst.Turn);
                float yaw = MathF.Atan2(-fwd.X, -fwd.Z);
                AddCannon(
                    id: $"heights-{idx}",
                    name: $"Painted Heights Gun #{idx + 1}",
                    worldPivot: worldPivot,
                    baseYaw: yaw,
                    maxTraverseRad: 44f * MathF.PI / 180f,
                    initialPitchDeg: 2.0f,
                    seed: world.Land.Seed ^ (0xCA02_0000UL + (ulong)idx));
                idx++;
            }
        }
    }

    internal CannonUnit? FindById(string id)
    {
        for (int i = 0; i < cannons.Count; i++)
            if (cannons[i].Id.Equals(id, StringComparison.OrdinalIgnoreCase)) return cannons[i];
        return null;
    }

    internal CannonUnit? NearestTo(Vector3 localPos, long originX, long originZ, float maxDist = float.PositiveInfinity)
    {
        Vector3 worldPos = localPos + new Vector3(originX, 0, originZ);
        CannonUnit? best = null;
        float bestSq = maxDist * maxDist;
        for (int i = 0; i < cannons.Count; i++)
        {
            float d2 = Vector3.DistanceSquared(cannons[i].WorldPivot, worldPos);
            if (d2 < bestSq)
            {
                bestSq = d2;
                best = cannons[i];
            }
        }
        return best;
    }

    internal CannonUnit? PointedAt(in Gaze gaze, long originX, long originZ)
    {
        if (MannedCannon is not null) return MannedCannon;
        SpatialHit hit = engine.Spatial.CastRay(new(world.Session, gaze.Eyes, gaze.Forward, InteractReachMetres,
            new(uint.MaxValue, uint.MaxValue), default, default, default));
        if (hit.Kind == SpatialHitKind.StaticMesh && partByInstance.TryGetValue(hit.Instance, out var entry) && entry.Cannon is { } direct)
            return direct;

        // Also allow looking right behind the breech/wheels within short reach even between voxels.
        Vector3 eyeWorld = gaze.Eyes + new Vector3(originX, 0, originZ);
        CannonUnit? best = null;
        float bestDist = InteractReachMetres;
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            Vector3 center = c.WorldPivot + Vector3.UnitY * 0.95f;
            Vector3 to = center - eyeWorld;
            float dist = to.Length();
            if (dist > bestDist || dist < 0.1f) continue;
            if (Vector3.Dot(to / dist, gaze.Forward) < 0.72f) continue;
            bestDist = dist;
            best = c;
        }
        return best;
    }

    internal string PromptFor(in Gaze gaze, long originX, long originZ)
    {
        if (MannedCannon is { } manned)
        {
            string state = manned.State switch
            {
                CannonStateKind.FuseLit => "FUSE BURNING!",
                CannonStateKind.Recoiling => "RECOILING...",
                _ => "READY",
            };
            return FormattableString.Invariant(
                $"{manned.Name} · {AmmoLabel(manned.Ammo)} · Elev {manned.PitchDegrees:+0.0;-0.0;0.0}° · Yaw {manned.YawOffsetDegrees:+0.0;-0.0;0.0}° · {state}  [LMB] Fire · [R] Ammo · [WASD] Aim · [E] Leave");
        }
        if (PointedAt(gaze, originX, originZ) is not { } pointed) return "";
        if (pointed.Destroyed) return $"{pointed.Name} (barrel burst — unusable)";
        if (pointed.Dismounted) return $"{pointed.Name} (carriage shattered — dismounted)";
        return $"[E] Man {pointed.Name} ({AmmoLabel(pointed.Ammo)})";
    }

    internal bool TryToggleMan(in Gaze gaze, long originX, long originZ)
    {
        if (MannedCannon is not null)
        {
            string name = MannedCannon.Name;
            MannedCannon = null;
            world.SetNotice($"Stepped off {name}.");
            return true;
        }
        if (PointedAt(gaze, originX, originZ) is not { } target) return false;
        if (target.Destroyed)
        {
            world.SetNotice($"{target.Name} is destroyed — its iron barrel is burst.");
            return true;
        }
        if (target.Dismounted)
        {
            world.SetNotice($"{target.Name} cannot fire — its wooden carriage is shattered.");
            return true;
        }
        MannedCannon = target;
        world.SetNotice($"Manning {target.Name} ({AmmoLabel(target.Ammo)}). WASD to aim, LMB to light fuse, R to switch ammo, E to step off.");
        return true;
    }

    internal void LeaveManned() => MannedCannon = null;

    internal void CycleAmmo(CannonUnit? cannon = null)
    {
        CannonUnit? target = cannon ?? MannedCannon;
        if (target is null) return;
        target.Ammo = (CannonAmmoKind)(((int)target.Ammo + 1) % 3);
        world.SetNotice($"{target.Name} loaded with {AmmoLabel(target.Ammo)}.");
    }

    internal void SetAmmo(CannonUnit cannon, CannonAmmoKind ammo)
    {
        cannon.Ammo = ammo;
        world.SetNotice($"{cannon.Name} loaded with {AmmoLabel(ammo)}.");
    }

    internal void AimBy(CannonUnit cannon, float deltaYawRad, float deltaPitchRad)
    {
        if (!cannon.IsOperational) return;
        float prevYaw = cannon.YawOffsetRadians;
        float prevPitch = cannon.PitchRadians;
        cannon.YawOffsetRadians = Math.Clamp(cannon.YawOffsetRadians + deltaYawRad, -cannon.MaxTraverseRadians, cannon.MaxTraverseRadians);
        cannon.PitchRadians = Math.Clamp(cannon.PitchRadians + deltaPitchRad, MinPitchDegrees * MathF.PI / 180f, MaxPitchDegrees * MathF.PI / 180f);
        if (MathF.Abs(cannon.YawOffsetRadians - prevYaw) > 1e-5f || MathF.Abs(cannon.PitchRadians - prevPitch) > 1e-5f)
            cannon.PoseDirty = true;
    }

    internal void SetAimDegrees(CannonUnit cannon, float yawOffsetDeg, float pitchDeg)
    {
        if (!cannon.IsOperational) return;
        cannon.YawOffsetRadians = Math.Clamp(yawOffsetDeg * MathF.PI / 180f, -cannon.MaxTraverseRadians, cannon.MaxTraverseRadians);
        cannon.PitchRadians = Math.Clamp(pitchDeg * MathF.PI / 180f, MinPitchDegrees * MathF.PI / 180f, MaxPitchDegrees * MathF.PI / 180f);
        cannon.PoseDirty = true;
    }

    internal bool LightFuse(CannonUnit cannon, ActorId firedBy)
    {
        if (!cannon.IsOperational || cannon.State != CannonStateKind.Ready) return false;
        cannon.State = CannonStateKind.FuseLit;
        cannon.StateElapsed = 0f;
        cannon.SparkTimer = 0f;
        cannon.VentFlashed = false;
        cannon.Thumped = false;
        cannon.FiredBy = firedBy;
        world.SetNotice($"{cannon.Name} fuse lit ({AmmoLabel(cannon.Ammo)})!");
        return true;
    }

    internal void RepairAll()
    {
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            c.Carriage.Reset();
            c.Barrel.Reset();
            c.Dismounted = false;
            c.Destroyed = false;
            c.State = CannonStateKind.Ready;
            c.StateElapsed = 0f;
            c.PoseDirty = true;
        }
        rangeWall?.Reset();
        world.SetNotice("Repaired all cannons and the range target parapet.");
    }

    internal bool Owns(in SpatialHit hit) =>
        hit.Kind == SpatialHitKind.StaticMesh && partByInstance.ContainsKey(hit.Instance);

    internal int Strike(in SpatialHit hit, Vector3 way, float power, float radius, Vector3 impulse, out uint structureSlot)
    {
        structureSlot = ChaosStructureSlot.TimberBeam;
        if (hit.Kind != SpatialHitKind.StaticMesh || !partByInstance.TryGetValue(hit.Instance, out var entry)) return 0;

        Vector3 normal = hit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(hit.Normal) : -way;
        Vector3 carvePoint = hit.Point - normal * (radius > 0f ? 0.06f : 0.025f);
        float carveRadius = radius > 0f ? radius : 0.085f;
        return CarveEntry(entry.Cannon, entry.Part, carvePoint, normal, impulse, carveRadius, power, out structureSlot);
    }

    internal int Blast(Vector3 localPos, float radius, float power, float impulse)
    {
        if (radius <= 0f || !world.IsOnValley) return 0;
        (long ox, long oz) = world.CurrentOrigin;
        int totalRemoved = 0;

        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            Vector3 pivotLocal = c.PivotLocal(ox, oz);
            if (Vector3.DistanceSquared(pivotLocal + Vector3.UnitY * 0.9f, localPos) > (radius + 3.2f) * (radius + 3.2f))
                continue;

            Vector3 dir = pivotLocal - localPos;
            float dist = dir.Length();
            Vector3 push = (dist > 1e-4f ? dir / dist : Vector3.UnitY) * impulse;

            totalRemoved += CarveEntry(c, c.Carriage, localPos, Vector3.UnitY, push, radius, power, out _);
            totalRemoved += CarveEntry(c, c.Barrel, localPos, Vector3.UnitY, push, radius, power, out _);
        }

        if (rangeWall is not null && !rangeWall.Gone)
        {
            Vector3 wallLocal = rangeWallWorld - new Vector3(ox, 0, oz);
            if (Vector3.DistanceSquared(wallLocal + Vector3.UnitY * 1.3f, localPos) <= (radius + 4.2f) * (radius + 4.2f))
                totalRemoved += CarveEntry(null, rangeWall, localPos, Vector3.UnitY, Vector3.UnitY * impulse, radius, power, out _);
        }

        return totalRemoved;
    }

    private int CarveEntry(CannonUnit? cannon, DestructibleVoxelPart part, Vector3 carveLocal, Vector3 normal, Vector3 impulse, float radius, float power, out uint structureSlot)
    {
        (long ox, long oz) = world.CurrentOrigin;
        (Vector3 pivotLocal, Quaternion turn) = ResolvePartPose(cannon, part, ox, oz);
        int removed = part.Carve(carveLocal, pivotLocal, turn, radius, power, out uint dominantSlot, out structureSlot);
        if (part.Kind == CannonPartKind.Barrel && removed == 0)
            structureSlot = ChaosStructureSlot.IronTrim;

        if (removed > 0)
        {
            world.Cargo.Scatter(carveLocal, normal, impulse * 0.45f, ChaosVoxelPalette.ChipColor(structureSlot), Math.Min(8, removed));
            world.OnAutosaveReason?.Invoke(ChaosSaves.Impact);
            if (cannon is not null) CheckCannonDamageState(cannon, ox, oz);
        }
        return removed;
    }

    private void CheckCannonDamageState(CannonUnit cannon, long ox, long oz)
    {
        if (!cannon.Dismounted && (cannon.Carriage.Gone || cannon.Carriage.Integrity < CarriageCollapseIntegrity))
        {
            cannon.Dismounted = true;
            cannon.State = CannonStateKind.Ready;
            cannon.StateElapsed = 0f;
            cannon.PoseDirty = true;
            if (MannedCannon == cannon) MannedCannon = null;
            Vector3 pivotLocal = cannon.PivotLocal(ox, oz);
            world.Cargo.Scatter(pivotLocal + Vector3.UnitY * 0.6f, Vector3.UnitY, new Vector3(0, 9f, 0),
                ChaosVoxelPalette.ChipColor(ChaosStructureSlot.TimberBeam), 8);
            world.SetNotice($"{cannon.Name}'s wooden carriage shattered — heavy iron barrel dismounted!");
        }
        if (!cannon.Destroyed && (cannon.Barrel.Gone || cannon.Barrel.Integrity < BarrelDestroyIntegrity))
        {
            cannon.Destroyed = true;
            cannon.Dismounted = true;
            cannon.State = CannonStateKind.Ready;
            cannon.StateElapsed = 0f;
            cannon.PoseDirty = true;
            if (MannedCannon == cannon) MannedCannon = null;
            Vector3 pivotLocal = cannon.PivotLocal(ox, oz);
            world.Cargo.Scatter(pivotLocal + Vector3.UnitY * 1.1f, Vector3.UnitY, new Vector3(0, 12f, 0),
                ChaosVoxelPalette.ChipColor(ChaosStructureSlot.IronTrim), 8);
            world.SetNotice($"{cannon.Name}'s cast-iron barrel burst!");
        }
    }

    internal void Step(float seconds, Vector3 viewerLocal, long originX, long originZ, ChaosVoxelCountry? country)
    {
        if (disposed || !world.IsOnValley) return;
        SyncDistrictBatteries(country);

        bool originMoved = originX != lastOriginX || originZ != lastOriginZ;
        if (originMoved)
        {
            lastOriginX = originX;
            lastOriginZ = originZ;
        }

        // Advance cannon fuse timers, discharge, recoil bounce, and run-up.
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            if (c.State == CannonStateKind.FuseLit)
            {
                c.StateElapsed += seconds;
                c.SparkTimer -= seconds;
                if (c.SparkTimer <= 0f)
                {
                    c.SparkTimer = FuseSparkInterval;
                    (Vector3 tipLocal, Vector3 upDir) = c.FuseTipLocal(originX, originZ);
                    OnFuseSpark?.Invoke(tipLocal, upDir);
                }
                if (!c.VentFlashed && c.StateElapsed >= FuseSeconds - 0.085f)
                {
                    c.VentFlashed = true;
                    (Vector3 ventLocal, Vector3 ventUp) = c.VentLocal(originX, originZ);
                    OnVentFlash?.Invoke(new CannonVentEvent(ventLocal, ventUp));
                }
                if (c.StateElapsed >= FuseSeconds)
                    Discharge(c, originX, originZ);
            }
            else if (c.State == CannonStateKind.Recoiling)
            {
                float prev = c.StateElapsed;
                c.StateElapsed += seconds;
                c.PoseDirty = true;
                if (!c.Thumped && prev < 0.22f && c.StateElapsed >= 0.22f)
                {
                    c.Thumped = true;
                    OnDeckThump?.Invoke(c.CarriageLocal(originX, originZ), c.RecoilKickScale);
                }
                if (c.StateElapsed >= RecoilSeconds)
                {
                    c.State = CannonStateKind.Ready;
                    c.StateElapsed = 0f;
                    c.PoseDirty = true;
                }
            }
        }

        // Keep spatial colliders synchronized for nearby cannons & the firing range wall.
        SyncColliders(viewerLocal, originX, originZ, originMoved);

        // Step flying cannonballs, shells, and grapeshot pellets on fixed 120 Hz ticks (matching Worlds Blasts.Tick).
        if (balls.Count > 0 || pellets.Count > 0)
        {
            for (simOwed += seconds; simOwed > Tick * 0.99f; simOwed -= Tick)
            {
                StepBalls(Tick, originX, originZ, country);
                StepPellets(Tick, originX, originZ, country);
            }
            if (country is not null && grapeDamage.Apply(country))
            {
                world.NotifyVoxelsEdited();
                world.OnAutosaveReason?.Invoke(ChaosSaves.Impact);
            }
        }
        else
        {
            simOwed = 0f;
        }
    }

    private void Discharge(CannonUnit cannon, long originX, long originZ)
    {
        cannon.State = CannonStateKind.Recoiling;
        cannon.StateElapsed = 0f;
        cannon.ShotsFired++;
        cannon.RecoilKickScale = cannon.Ammo == CannonAmmoKind.Grapeshot ? 0.72f : 1.0f;
        cannon.PoseDirty = true;
        TotalShotsFired++;

        (Vector3 muzzleLocal, Vector3 muzzleDir) = cannon.MuzzleLocal(originX, originZ);
        (Vector3 ventLocal, Vector3 ventUp) = cannon.VentLocal(originX, originZ);
        Vector3 floorLocal = cannon.PivotLocal(originX, originZ);

        OnCannonFired?.Invoke(new CannonFireEvent(cannon.Id, cannon.Ammo, muzzleLocal, muzzleDir, ventLocal, ventUp, floorLocal));

        Vector3 muzzleWorld = muzzleLocal + new Vector3(originX, 0, originZ);
        ActorId shooter = cannon.FiredBy == default ? world.Player : cannon.FiredBy;

        switch (cannon.Ammo)
        {
            case CannonAmmoKind.RoundShot:
                balls.Add(new FlyingBall(
                    nextProjectileId++,
                    CannonAmmoKind.RoundShot,
                    shooter,
                    cannon.Id,
                    muzzleWorld + muzzleDir * 0.14f,
                    muzzleDir * 58f,
                    Quaternion.Identity,
                    fuseLeft: 7.5f,
                    bounces: 0,
                    pierces: 0,
                    trailTimer: 0f));
                world.SetNotice($"{cannon.Name} fired solid Round Shot!");
                break;

            case CannonAmmoKind.ExplosiveShell:
                balls.Add(new FlyingBall(
                    nextProjectileId++,
                    CannonAmmoKind.ExplosiveShell,
                    shooter,
                    cannon.Id,
                    muzzleWorld + muzzleDir * 0.14f,
                    muzzleDir * 44f,
                    Quaternion.Identity,
                    fuseLeft: 4.4f,
                    bounces: 0,
                    pierces: 0,
                    trailTimer: 0f));
                world.SetNotice($"{cannon.Name} fired an Explosive Shell!");
                break;

            case CannonAmmoKind.Grapeshot:
                SpawnGrapeshotSalvo(cannon, shooter, muzzleWorld, muzzleDir);
                world.SetNotice($"{cannon.Name} unleashed a {GrapeshotPelletCount}-ball Grapeshot salvo!");
                break;
        }
    }

    private void SpawnGrapeshotSalvo(CannonUnit cannon, ActorId shooter, Vector3 muzzleWorld, Vector3 muzzleDir)
    {
        Vector3 right = Vector3.Cross(muzzleDir, Vector3.UnitY);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(right, muzzleDir);

        ulong rng = cannon.Seed ^ ((ulong)cannon.ShotsFired * 0x9E3779B97F4A7C15UL) ^ 0x6A09E667F3BCC909UL;
        const float maxYawRad = 5.8f * MathF.PI / 180f;
        const float maxPitchRad = 3.6f * MathF.PI / 180f;
        Attack pelletAttack = world.Weapons.Get(WeaponIds.CannonGrapeshot).ToAttack();

        for (int i = 0; i < GrapeshotPelletCount; i++)
        {
            float yawOffset = i == 0 ? 0f : (NextSigned(ref rng) * 0.65f + NextSigned(ref rng) * 0.35f) * maxYawRad;
            float pitchOffset = i == 0 ? 0f : (NextSigned(ref rng) * 0.65f + NextSigned(ref rng) * 0.35f) * maxPitchRad;
            Vector3 dir = Vector3.Normalize(muzzleDir + right * MathF.Tan(yawOffset) + up * MathF.Tan(pitchOffset));
            float speed = 215f + NextSigned(ref rng) * 18f;
            Vector3 start = muzzleWorld + dir * (0.14f + (i % 3) * 0.05f);
            pellets.Add(new GrapePellet(shooter, cannon.Id, pelletAttack, start, dir, speed, gone: 0f, force: 1f, passed: 0));
        }
    }

    private void StepBalls(float dt, long ox, long oz, ChaosVoxelCountry? country)
    {
        Vector3 origin = new(ox, 0, oz);
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            FlyingBall b = balls[i];
            b.FuseLeft -= dt;
            b.TrailTimer -= dt;

            if (b.FuseLeft <= 0f)
            {
                if (b.Ammo == CannonAmmoKind.ExplosiveShell)
                    DetonateShell(b, b.WorldPos, Vector3.UnitY);
                balls.RemoveAt(i);
                continue;
            }

            Vector3 prevWorld = b.WorldPos;
            Vector3 vel = b.Velocity + new Vector3(0f, -9.81f * dt, 0f);
            vel *= 1f - 0.014f * dt;

            float speed = vel.Length();
            if (speed < 0.05f)
            {
                balls.RemoveAt(i);
                continue;
            }

            Vector3 dir = vel / speed;
            float stepDist = speed * dt;
            Vector3 fromLocal = prevWorld - origin;
            Vector3 toLocal = fromLocal + dir * stepDist;

            // Emit visible smoke / burning fuse spark trail.
            if (b.TrailTimer <= 0f)
            {
                bool isShell = b.Ammo == CannonAmmoKind.ExplosiveShell;
                b.TrailTimer = isShell ? ShellTrailInterval : RoundTrailInterval;
                if (isShell)
                    OnFuseSpark?.Invoke(fromLocal + Vector3.UnitY * 0.10f, Vector3.Normalize(Vector3.UnitY - dir * 0.25f));
                OnProjectileTrail?.Invoke(fromLocal, -dir, isShell);
            }

            // 1. Check actors and breakables via Worlds' read-only Strikes.Meets query.
            WeaponSpec spec = world.Weapons.Get(b.Ammo == CannonAmmoKind.ExplosiveShell ? WeaponIds.CannonShell : WeaponIds.CannonRoundShot);
            Attack probeAttack = spec.ToAttack() with { Reach = stepDist + 0.2f, Girth = b.Ammo == CannonAmmoKind.ExplosiveShell ? 0.16f : 0.14f };
            Shot probe = new(b.FiredBy, probeAttack, ChaosMap.Valley, prevWorld, dir, 0f);
            Meeting? actorOrBoard = world.Strikes.Meets(probe, stepDist);

            // 2. Check loose cargo crates.
            DynamicsRayHit cargoHit = world.Cargo.Cast(fromLocal, dir, stepDist + 0.10f);

            // 3. Check static world geometry (terrain voxels, town buildings, cannons, artillery test wall).
            SpatialHit wallHit = engine.Spatial.CastRay(new(world.Session, fromLocal, dir, stepDist + 0.10f,
                new(uint.MaxValue, uint.MaxValue), default, default, default));

            // Ignore the cannon that just fired this shot while clearing its own muzzle.
            if (wallHit.Present && IsSameCannon(wallHit, b.SourceCannonId) && b.Age < 0.12f)
                wallHit = default;

            float bestDist = float.PositiveInfinity;
            int hitKind = 0; // 1 = actor, 2 = range board, 3 = loose cargo, 4 = spatial wall/voxel/cannon
            if (actorOrBoard is { Who: not null } am && am.After < bestDist)
            {
                bestDist = am.After;
                hitKind = 1;
            }
            if (actorOrBoard is { Thing: { } bt } && !LooseCargo.IsCase(bt.Key) && actorOrBoard.Value.After < bestDist)
            {
                bestDist = actorOrBoard.Value.After;
                hitKind = 2;
            }
            if (cargoHit.Hit && cargoHit.Distance < bestDist)
            {
                bestDist = cargoHit.Distance;
                hitKind = 3;
            }
            if (wallHit.Present && (float)wallHit.Distance < bestDist)
            {
                bestDist = (float)wallHit.Distance;
                hitKind = 4;
            }

            b.Age += dt;
            if (hitKind == 0)
            {
                b.WorldPos = prevWorld + dir * stepDist;
                b.Velocity = vel;
                b.Rotation = SpinBall(b.Rotation, vel, dt, 0.10f);
                balls[i] = b;
                continue;
            }

            Vector3 hitLocal = fromLocal + dir * MathF.Max(0f, bestDist);
            Vector3 hitWorld = hitLocal + origin;

            if (b.Ammo == CannonAmmoKind.ExplosiveShell)
            {
                Vector3 blastNormal = hitKind == 4 && wallHit.Normal.LengthSquared() > 0.5f
                    ? Vector3.Normalize(wallHit.Normal)
                    : hitKind == 3 && cargoHit.Normal.LengthSquared() > 0.5f
                        ? Vector3.Normalize(cargoHit.Normal)
                        : -dir;
                DetonateShell(b, hitWorld, blastNormal);
                balls.RemoveAt(i);
                continue;
            }

            // Solid Round Shot: heavy careening, breaching, skipping iron ball!
            float energy = Math.Clamp(speed / 58f, 0.25f, 1.15f);
            if (hitKind == 1 && actorOrBoard is { Who: ActorId victim })
            {
                if (world.Ledger.FateOf(victim) == Fate.Alive)
                {
                    world.Harm.Hurt(victim, new Blow(spec.Damage * energy, spec.Id, b.FiredBy));
                    world.SetNotice("Round shot struck a target downrange!");
                }
                OnProjectileImpact?.Invoke(new(b.Ammo, hitLocal, -dir, vel, ShotMaterial.Earth, ChaosVoxelPalette.Opaque(0x6E2E26u), 0, false));
                b.WorldPos = hitWorld + dir * 0.45f;
                b.Velocity = vel * 0.82f;
                b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                balls[i] = b;
                continue;
            }

            if (hitKind == 2 && actorOrBoard is { Thing: Breakable board })
            {
                if (ChaosPowderKegs.IsKeg(board.Key))
                {
                    world.Kegs.DetonateNow(board.Key, b.FiredBy);
                    OnProjectileImpact?.Invoke(new(b.Ammo, hitLocal, -dir, vel, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), 0, false));
                    b.WorldPos = hitWorld + dir * 0.40f;
                    b.Velocity = vel * 0.85f;
                    b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                    balls[i] = b;
                    continue;
                }
                world.Range.RecordBreakableHit(board.Key, spec.Id);
                world.Cargo.Scatter(hitLocal, -dir, dir * 18f, ChaosVoxelPalette.Opaque(0xA76537u), 6);
                OnProjectileImpact?.Invoke(new(b.Ammo, hitLocal, -dir, vel, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), 0, false));
                b.WorldPos = hitWorld + dir * 0.35f;
                b.Velocity = vel * 0.88f;
                b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                balls[i] = b;
                continue;
            }

            if (hitKind == 3)
            {
                Vector3 cNorm = cargoHit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(cargoHit.Normal) : -dir;
                world.Cargo.Strike(cargoHit, dir * (48f * energy), (float)(spec.Damage * energy));
                OnProjectileImpact?.Invoke(new(b.Ammo, cargoHit.Point, cNorm, vel, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), 0, false));
                b.WorldPos = hitWorld + dir * 0.42f;
                b.Velocity = vel * 0.86f;
                b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                balls[i] = b;
                continue;
            }

            // Hit world geometry / destructible cannon / target wall / town house / terrain voxels.
            Vector3 normal = wallHit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(wallHit.Normal) : -dir;
            float headOn = MathF.Max(0f, -Vector3.Dot(dir, normal));
            int removed = 0;
            uint slot = (uint)ChaosTerrainMaterial.Soil;
            ShotMaterial mat = ShotMaterial.Masonry;
            bool softCover = false;

            if (world.Kegs.Owns(wallHit))
            {
                world.Kegs.DetonateByHit(wallHit, b.FiredBy);
                OnProjectileImpact?.Invoke(new(b.Ammo, hitLocal, normal, vel, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), 0, false));
                b.WorldPos = hitWorld + dir * 0.40f;
                b.Velocity = vel * 0.85f;
                b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                balls[i] = b;
                continue;
            }
            if (Owns(wallHit))
            {
                removed = Strike(wallHit, dir, power: 7.4f * energy, radius: 0.48f, dir * (42f * energy), out slot);
                mat = ShotDamage.Material(slot);
                softCover = mat is ShotMaterial.Wood or ShotMaterial.Plaster or ShotMaterial.Glass;
            }
            else if (country?.OwnsTown(wallHit) is { } town)
            {
                removed = town.Strike(wallHit, power: 6.6f * energy, radius: 0.52f, out slot);
                mat = ShotDamage.Material(slot);
                softCover = mat is ShotMaterial.Wood or ShotMaterial.Plaster or ShotMaterial.Glass;
                if (removed > 0)
                {
                    world.Cargo.Scatter(hitLocal, normal, dir * (32f * energy), ChaosVoxelPalette.ChipColor(slot), Math.Min(8, removed));
                    world.LoadedGround.InvalidateCubeWalkGrid(synchronous: false);
                    world.Porte.InvalidateGrid(deferred: true);
                    world.OnAutosaveReason?.Invoke(ChaosSaves.Impact);
                }
            }
            else if (wallHit.Kind == SpatialHitKind.Voxel && country is not null)
            {
                Vector3 impactCenter = hitLocal + dir * 0.16f;
                ChaosBlastResult gouge = country.BlastAt(impactCenter, radiusMetres: 0.54f * Math.Clamp(energy, 0.55f, 1.1f), power: 5.8f * energy, out slot);
                removed = gouge.RemovedVoxels;
                mat = ShotDamage.Material(slot);
                softCover = mat is ShotMaterial.Wood or ShotMaterial.Plaster or ShotMaterial.Glass;
                if (removed > 0)
                {
                    world.Cargo.Scatter(hitLocal + normal * 0.12f, normal, (dir + normal * 0.6f) * (22f * energy), ChaosVoxelPalette.ChipColor(slot), Math.Min(8, removed));
                    world.OnAutosaveReason?.Invoke(ChaosSaves.Impact);
                }
            }

            // Decide whether the heavy iron ball punches straight through, skips/careens, or embeds and stops.
            bool punchedThrough = (softCover || (removed >= 12 && speed > 28f)) && b.Pierces < 4 && speed > 14f;
            bool skips = !punchedThrough && headOn < 0.72f && speed > 11f && b.Bounces < 5;

            OnProjectileImpact?.Invoke(new(b.Ammo, hitLocal, normal, vel, mat, ChaosVoxelPalette.ChipColor(slot), removed, skips));

            if (punchedThrough)
            {
                b.Pierces++;
                float retain = softCover ? 0.76f : 0.56f;
                b.WorldPos = hitWorld + dir * 0.58f;
                b.Velocity = vel * retain;
                b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                balls[i] = b;
            }
            else if (skips)
            {
                b.Bounces++;
                TotalRoundBounces++;
                Vector3 tangent = vel - normal * Vector3.Dot(vel, normal);
                Vector3 bounced = tangent * 0.76f - normal * (Vector3.Dot(vel, normal) * 0.44f);
                if (normal.Y > 0.5f && bounced.Y < 3.6f) bounced.Y = MathF.Min(7.5f, MathF.Max(bounced.Y, speed * 0.18f));
                b.WorldPos = hitWorld + normal * 0.16f;
                b.Velocity = bounced;
                b.FuseLeft = MathF.Min(b.FuseLeft, 3.2f);
                b.Rotation = SpinBall(b.Rotation, b.Velocity, dt, 0.10f);
                balls[i] = b;
            }
            else
            {
                balls.RemoveAt(i);
            }
        }
    }

    private void DetonateShell(in FlyingBall shell, Vector3 worldHitPos, Vector3 normal)
    {
        Charge charge = world.Weapons.Get(WeaponIds.CannonShell).ToCharge();
        world.Blasts.GoesOff(new Burst(charge, ChaosMap.Valley, worldHitPos, shell.FiredBy) { Off = normal });
    }

    private void StepPellets(float dt, long ox, long oz, ChaosVoxelCountry? country)
    {
        Vector3 origin = new(ox, 0, oz);
        WeaponSpec grapeSpec = world.Weapons.Get(WeaponIds.CannonGrapeshot);

        for (int i = pellets.Count - 1; i >= 0; i--)
        {
            GrapePellet p = pellets[i];
            float remaining = p.Attack.Reach - p.Gone;
            if (remaining <= 0.01f)
            {
                pellets.RemoveAt(i);
                continue;
            }

            float stepDist = MathF.Min(p.Speed * dt, remaining);
            Vector3 fromLocal = p.WorldPos - origin;
            Shot shot = new(p.FiredBy, p.Attack with { Force = p.Force }, ChaosMap.Valley, p.WorldPos, p.Way, p.Gone);

            Meeting? met = world.Strikes.Meets(shot, stepDist);
            DynamicsRayHit cargoHit = world.Cargo.Cast(fromLocal, p.Way, stepDist);
            SpatialHit wallHit = engine.Spatial.CastRay(new(world.Session, fromLocal, p.Way, stepDist,
                new(uint.MaxValue, uint.MaxValue), default, default, default));

            if (wallHit.Present && IsSameCannon(wallHit, p.SourceCannonId) && p.Gone < 1.2f)
                wallHit = default;

            float best = float.PositiveInfinity;
            int kind = 0; // 1 = actor, 2 = range board, 3 = cargo, 4 = spatial wall
            if (met is { Who: not null } && met.Value.After < best) { best = met.Value.After; kind = 1; }
            if (met is { Thing: { } bt } && !LooseCargo.IsCase(bt.Key) && met.Value.After < best) { best = met.Value.After; kind = 2; }
            if (cargoHit.Hit && cargoHit.Distance < best) { best = cargoHit.Distance; kind = 3; }
            if (wallHit.Present && (float)wallHit.Distance < best) { best = (float)wallHit.Distance; kind = 4; }

            if (kind == 0)
            {
                p.WorldPos += p.Way * stepDist;
                p.Gone += stepDist;
                OnGrapeStreak?.Invoke(fromLocal, p.WorldPos - origin);
                pellets[i] = p;
                continue;
            }

            float goneNow = p.Gone + best;
            Vector3 hitLocal = fromLocal + p.Way * best;
            Vector3 push = p.Way * (grapeSpec.Impulse * p.Force);
            OnGrapeStreak?.Invoke(fromLocal, hitLocal);

            if (kind == 1 && met is { Who: ActorId victim })
            {
                if (world.Ledger.FateOf(victim) == Fate.Alive)
                    world.Harm.Hurt(victim, new Blow(grapeSpec.Damage * p.Force, grapeSpec.Id, p.FiredBy));
                pellets.RemoveAt(i);
                continue;
            }

            if (kind == 2 && met is { Thing: Breakable board })
            {
                if (ChaosPowderKegs.IsKeg(board.Key))
                {
                    world.Kegs.DetonateNow(board.Key, p.FiredBy);
                    OnGrapeHit?.Invoke(new BallHit(hitLocal, -p.Way, p.Way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), p.Force, 0f, 0));
                    pellets.RemoveAt(i);
                    continue;
                }
                world.Range.RecordBreakableHit(board.Key, grapeSpec.Id);
                OnGrapeHit?.Invoke(new BallHit(hitLocal, -p.Way, p.Way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), p.Force, 0f, 0));
                pellets.RemoveAt(i);
                continue;
            }

            if (kind == 3)
            {
                Vector3 cNorm = cargoHit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(cargoHit.Normal) : -p.Way;
                world.Cargo.Strike(cargoHit, push, (float)(grapeSpec.Damage * p.Force));
                OnGrapeHit?.Invoke(new BallHit(cargoHit.Point, cNorm, p.Way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), p.Force, 0f, 0));
                pellets.RemoveAt(i);
                continue;
            }

            Vector3 normal = wallHit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(wallHit.Normal) : -p.Way;
            float power = grapeSpec.Penetration * p.Force;
            if (world.Kegs.Owns(wallHit))
            {
                world.Kegs.DetonateByHit(wallHit, p.FiredBy);
                OnGrapeHit?.Invoke(new BallHit(hitLocal, normal, p.Way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537u), p.Force, 0f, 0));
                pellets.RemoveAt(i);
                continue;
            }
            if (Owns(wallHit))
            {
                int removed = Strike(wallHit, p.Way, power, radius: 0.085f, push, out uint slot);
                OnGrapeHit?.Invoke(new BallHit(hitLocal, normal, p.Way, ShotDamage.Material(slot), ChaosVoxelPalette.ChipColor(slot), p.Force, 0f, removed));
                pellets.RemoveAt(i);
                continue;
            }

            if (wallHit.Kind == SpatialHitKind.Voxel && country is not null)
            {
                Breach cut = grapeDamage.Drill(country, wallHit, p.Way, power, p.Attack.Reach - goneNow);
                Color tint = ChaosVoxelPalette.ChipColor(cut.Slot);
                OnGrapeHit?.Invoke(new BallHit(wallHit.Point, normal, p.Way, cut.Material, tint, p.Force, cut.ExitDistance, cut.Removed));
                if (cut.Removed > 0)
                    world.Cargo.Scatter(wallHit.Point, normal, push, tint, Math.Min(3, cut.Removed));
                if (cut.Remaining > 0.05f && p.Passed < 4)
                {
                    p.WorldPos += p.Way * (best + cut.ExitDistance + 0.01f);
                    p.Gone = goneNow + cut.ExitDistance + 0.01f;
                    p.Force = cut.Remaining / grapeSpec.Penetration;
                    p.Passed++;
                    pellets[i] = p;
                    continue;
                }
                pellets.RemoveAt(i);
                continue;
            }

            if (country?.OwnsTown(wallHit) is { } town)
            {
                int count = town.Strike(wallHit, power, 0f, out uint slot);
                Color tint = ChaosVoxelPalette.ChipColor(slot);
                OnGrapeHit?.Invoke(new BallHit(wallHit.Point, normal, p.Way, ShotDamage.Material(slot), tint, p.Force, 0f, count));
                if (count > 0)
                {
                    world.Cargo.Scatter(wallHit.Point, normal, push, tint, Math.Min(3, count));
                    world.LoadedGround.InvalidateCubeWalkGrid(synchronous: false);
                    world.Porte.InvalidateGrid(deferred: true);
                    world.OnAutosaveReason?.Invoke(ChaosSaves.Impact);
                }
                pellets.RemoveAt(i);
                continue;
            }

            OnGrapeHit?.Invoke(new BallHit(hitLocal, normal, p.Way, ShotMaterial.Masonry, ChaosVoxelPalette.Opaque(0x867F79u), p.Force, 0f, 0));
            pellets.RemoveAt(i);
        }
    }

    private bool IsSameCannon(in SpatialHit hit, string cannonId) =>
        hit.Kind == SpatialHitKind.StaticMesh
        && partByInstance.TryGetValue(hit.Instance, out var entry)
        && entry.Cannon is { } c
        && c.Id == cannonId;

    private (Vector3 PivotLocal, Quaternion Turn) ResolvePartPose(CannonUnit? cannon, DestructibleVoxelPart part, long ox, long oz)
    {
        if (cannon is null) return (rangeWallWorld - new Vector3(ox, 0, oz), rangeWallTurn);
        return part.Kind == CannonPartKind.Barrel
            ? cannon.BarrelPose(ox, oz)
            : cannon.CarriagePose(ox, oz);
    }

    private void SyncColliders(Vector3 viewerLocal, long ox, long oz, bool originMoved)
    {
        float activeSq = ActiveRadiusMetres * ActiveRadiusMetres;

        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            Vector3 pivotLocal = c.PivotLocal(ox, oz);
            bool want = Vector3.DistanceSquared(pivotLocal, viewerLocal) <= activeSq;

            SyncPartCollider(c, c.Carriage, ref c.CarriageResident, want, originMoved || c.PoseDirty, ox, oz);
            SyncPartCollider(c, c.Barrel, ref c.BarrelResident, want, originMoved || c.PoseDirty, ox, oz);
            c.PoseDirty = false;
        }

        if (rangeWall is not null)
        {
            Vector3 wallLocal = rangeWallWorld - new Vector3(ox, 0, oz);
            bool want = Vector3.DistanceSquared(wallLocal, viewerLocal) <= activeSq;
            SyncPartCollider(null, rangeWall, ref rangeWallResident, want, originMoved, ox, oz);
        }
    }

    private void SyncPartCollider(CannonUnit? cannon, DestructibleVoxelPart part, ref bool resident, bool want, bool poseMoved, long ox, long oz)
    {
        if (!want || part.Gone)
        {
            if (resident)
            {
                ulong[] ids = [part.InstanceId];
                engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default, default, ids, ids));
                resident = false;
            }
            return;
        }

        (Vector3 pivotLocal, Quaternion turn) = ResolvePartPose(cannon, part, ox, oz);
        Transform pose = part.CornerPose(pivotLocal, turn);

        if (!resident || part.ColliderDirty)
        {
            if (resident)
            {
                ulong[] ids = [part.InstanceId];
                engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default, default, ids, ids));
            }
            ulong id = part.InstanceId;
            engine.Spatial.ApplyCollisionResidency(new(world.Session,
                new StaticMeshAsset[] { new(id, default, 0, (uint)part.Shell.Vertices.Length, 0, (uint)part.Shell.Triangles.Length) },
                part.Shell.Vertices,
                part.Shell.Triangles,
                new StaticMeshInstance[] { new(id, id, pose) },
                default,
                default));
            resident = true;
            part.ColliderDirty = false;
        }
        else if (poseMoved)
        {
            ulong id = part.InstanceId;
            engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default,
                new StaticMeshInstance[] { new(id, id, pose) }, default, default));
        }
    }

    internal ReadOnlySpan<AppearanceFact> WithFacts(ReadOnlySpan<AppearanceFact> prior, Vector3 viewerLocal, long ox, long oz)
    {
        if (disposed || !world.IsOnValley) return prior;
        EnsureVisuals();

        int count = prior.Length;
        EnsureFactCapacity(count + cannons.Count * 8 + balls.Count + 4);
        prior.CopyTo(factsBuffer);

        float drawSq = (ActiveRadiusMetres + 120f) * (ActiveRadiusMetres + 120f);
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            Vector3 pivotLocal = c.PivotLocal(ox, oz);
            if (Vector3.DistanceSquared(pivotLocal, viewerLocal) > drawSq) continue;

            // 1. Destructible wooden carriage frame.
            if (!c.Carriage.Gone)
            {
                EnsurePartMesh(c.Carriage, ref c.CarriageMesh, ref c.CarriageLook);
                (Vector3 cPos, Quaternion cTurn) = c.CarriagePose(ox, oz);
                EnsureFactCapacity(count + 1);
                factsBuffer[count++] = new(c.Carriage.InstanceId, false, 0, c.Carriage.CornerPose(cPos, cTurn), c.CarriageLook!, true, RenderLayer.Scene);

                // 2. Four rotating carriage wheels (disappear when carriage collapses).
                if (!c.Dismounted && wheelLook is not null)
                {
                    Quaternion wheelRoll = Quaternion.CreateFromAxisAngle(Vector3.UnitX, c.WheelRollRadians);
                    for (int w = 0; w < CannonMesh.WheelAxles.Length; w++)
                    {
                        Vector3 wheelPivot = cPos + Vector3.Transform(CannonMesh.WheelAxles[w], cTurn);
                        Quaternion wheelTurn = cTurn * wheelRoll;
                        Vector3 corner = wheelPivot - Vector3.Transform(CannonMesh.WheelTemplate.FootMetres, wheelTurn);
                        EnsureFactCapacity(count + 1);
                        factsBuffer[count++] = new(FirstWheelFactId + (ulong)(i * 4 + w), false, 0,
                            new Transform(corner, wheelTurn, Vector3.One), wheelLook, true, RenderLayer.Scene);
                    }
                }
            }

            // 3. Tough destructible cast-iron barrel.
            if (!c.Barrel.Gone)
            {
                EnsurePartMesh(c.Barrel, ref c.BarrelMesh, ref c.BarrelLook);
                (Vector3 bPos, Quaternion bTurn) = c.BarrelPose(ox, oz);
                EnsureFactCapacity(count + 1);
                factsBuffer[count++] = new(c.Barrel.InstanceId, false, 0, c.Barrel.CornerPose(bPos, bTurn), c.BarrelLook!, true, RenderLayer.Scene);

                // 4. Burning slow-match fuse rising out of the breech vent while FuseLit.
                if (c.State == CannonStateKind.FuseLit && fuseLook is not null)
                {
                    float remain = Math.Clamp(1f - c.StateElapsed / FuseSeconds, 0.12f, 1f);
                    Vector3 ventLocal = bPos + Vector3.Transform(CannonMesh.VentFromTrunnion, bTurn);
                    Vector3 scale = new(1f, remain, 1f);
                    Vector3 corner = ventLocal - Vector3.Transform(CannonMesh.FuseTemplate.FootMetres * scale, bTurn);
                    EnsureFactCapacity(count + 1);
                    factsBuffer[count++] = new(FirstFuseFactId + (ulong)i, false, 0,
                        new Transform(corner, bTurn, scale), fuseLook, true, RenderLayer.Scene);
                }
            }
        }

        // 5. Destructible Firing Range masonry-and-timber target wall.
        if (rangeWall is not null && !rangeWall.Gone)
        {
            Vector3 wallLocal = rangeWallWorld - new Vector3(ox, 0, oz);
            if (Vector3.DistanceSquared(wallLocal, viewerLocal) <= drawSq)
            {
                EnsurePartMesh(rangeWall, ref rangeWallMesh, ref rangeWallLook);
                EnsureFactCapacity(count + 1);
                factsBuffer[count++] = new(rangeWall.InstanceId, false, 0,
                    rangeWall.CornerPose(wallLocal, rangeWallTurn), rangeWallLook!, true, RenderLayer.Scene);
            }
        }

        // 6. Visible flying roundshot iron balls & fused explosive shells.
        Vector3 origin = new(ox, 0, oz);
        for (int i = 0; i < balls.Count; i++)
        {
            FlyingBall b = balls[i];
            bool isShell = b.Ammo == CannonAmmoKind.ExplosiveShell;
            Appearance? look = isShell ? shellLook : roundShotLook;
            if (look is null) continue;
            Vector3 foot = isShell ? CannonMesh.ExplosiveShellTemplate.FootMetres : CannonMesh.RoundShotTemplate.FootMetres;
            Vector3 corner = (b.WorldPos - origin) - Vector3.Transform(foot, b.Rotation);
            EnsureFactCapacity(count + 1);
            factsBuffer[count++] = new(FirstBallFactId + b.Id, false, 0,
                new Transform(corner, b.Rotation, Vector3.One), look, true, RenderLayer.Scene);
        }

        return factsBuffer.AsSpan(0, count);
    }

    internal CannonSaveState[]? Save()
    {
        List<CannonSaveState> list = [];
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            int[]? carRem = c.Carriage.CaptureRemoved();
            int[]? barRem = c.Barrel.CaptureRemoved();
            if (c.Ammo != CannonAmmoKind.RoundShot || MathF.Abs(c.YawOffsetRadians) > 1e-4f || carRem is not null || barRem is not null || c.Dismounted || c.Destroyed)
                list.Add(new(c.Id, c.Ammo, c.YawOffsetRadians, c.PitchRadians, carRem, barRem, c.Dismounted, c.Destroyed));
        }
        if (rangeWall?.CaptureRemoved() is { Length: > 0 } wallRem)
            list.Add(new("range-wall", CannonAmmoKind.RoundShot, 0f, 0f, wallRem));
        return list.Count == 0 ? null : [.. list];
    }

    internal string DescribeAll()
    {
        List<string> lines = [];
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            string status = c.Destroyed ? "DESTROYED" : c.Dismounted ? "DISMOUNTED" : c.State.ToString();
            lines.Add(FormattableString.Invariant(
                $"{c.Id} ({c.Name}) ammo={c.Ammo} yaw={c.YawOffsetDegrees:+0.0;-0.0;0.0}° pitch={c.PitchDegrees:+0.0;-0.0;0.0}° carriage={c.Carriage.Integrity * 100f:0}% barrel={c.Barrel.Integrity * 100f:0}% state={status}"));
        }
        if (rangeWall is not null)
            lines.Add(FormattableString.Invariant($"range-wall integrity={rangeWall.Integrity * 100f:0}% removed={rangeWall.Removed.Count}"));
        return string.Join(Environment.NewLine, lines);
    }

    private void EnsureVisuals()
    {
        if (visualsInitialized) return;
        visualsInitialized = true;
        CottageRules rules = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);
        CottageNeighbour[] all = [.. rules.Homes.Keys.Select(k => new CottageNeighbour(rules.Plan(k), 0))];
        palette = new ChaosCottagePalette(engine, 0, 0, 0, rules.Plan(rules.Reference), new CottageComparison(0, 0, all), townFittings: true);
        wheelLook = UploadStatic(CannonMesh.WheelTemplate.Grid);
        fuseLook = UploadStatic(CannonMesh.FuseTemplate.Grid);
        roundShotLook = UploadStatic(CannonMesh.RoundShotTemplate.Grid);
        shellLook = UploadStatic(CannonMesh.ExplosiveShellTemplate.Grid);
    }

    private Appearance UploadStatic(PorteVoxelGrid grid)
    {
        MeshResource mesh = engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
            new((uint)grid.SizeX, (uint)grid.SizeY, (uint)grid.SizeZ),
            grid.Pitch,
            default,
            grid.Cells,
            palette!.Bindings)
        {
            CornerOcclusion = ChaosCottagePalette.CornerShade,
            SeeThroughSlots = ChaosCottagePalette.SeeThroughSlots,
            Relief = true,
        });
        Appearance look = engine.Graphics.CreateMeshAppearance(mesh);
        ownedMeshes.Add(mesh);
        ownedMeshes.Add(look);
        return look;
    }

    private void EnsurePartMesh(DestructibleVoxelPart part, ref MeshResource? mesh, ref Appearance? look)
    {
        if (!part.MeshDirty && look is not null) return;
        part.MeshDirty = false;
        look?.Dispose();
        mesh?.Dispose();
        PorteVoxelGrid g = part.Grid;
        mesh = engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
            new((uint)g.SizeX, (uint)g.SizeY, (uint)g.SizeZ),
            g.Pitch,
            default,
            g.Cells,
            palette!.Bindings)
        {
            CornerOcclusion = ChaosCottagePalette.CornerShade,
            SeeThroughSlots = ChaosCottagePalette.SeeThroughSlots,
            Relief = true,
        });
        look = engine.Graphics.CreateMeshAppearance(mesh);
    }

    private void EnsureFactCapacity(int needed)
    {
        if (factsBuffer.Length < needed)
            Array.Resize(ref factsBuffer, Math.Max(needed, factsBuffer.Length * 2));
    }

    private static Quaternion SpinBall(Quaternion current, Vector3 velocity, float dt, float radius)
    {
        Vector3 axis = new(velocity.Z, 0f, -velocity.X);
        float len = axis.Length();
        if (len < 0.05f) return current;
        float rate = MathF.Min(22f, len / MathF.Max(0.05f, radius));
        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / len, rate * dt) * current);
    }

    private static float NextSigned(ref ulong state)
    {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return ((state >> 40) / (float)(1u << 24)) * 2f - 1f;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        List<ulong> removeIds = [];
        for (int i = 0; i < cannons.Count; i++)
        {
            CannonUnit c = cannons[i];
            if (c.CarriageResident) removeIds.Add(c.Carriage.InstanceId);
            if (c.BarrelResident) removeIds.Add(c.Barrel.InstanceId);
            c.CarriageLook?.Dispose();
            c.CarriageMesh?.Dispose();
            c.BarrelLook?.Dispose();
            c.BarrelMesh?.Dispose();
        }
        if (rangeWallResident && rangeWall is not null) removeIds.Add(rangeWall.InstanceId);
        rangeWallLook?.Dispose();
        rangeWallMesh?.Dispose();
        if (removeIds.Count > 0)
        {
            ulong[] ids = [.. removeIds];
            try { engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default, default, ids, ids)); }
            catch { }
        }
        for (int i = ownedMeshes.Count - 1; i >= 0; i--) ownedMeshes[i].Dispose();
        ownedMeshes.Clear();
        palette?.Dispose();
        palette = null;
    }

    internal enum CannonStateKind : byte
    {
        Ready,
        FuseLit,
        Recoiling,
    }

    internal sealed class CannonUnit(
        string id,
        string name,
        Vector3 worldPivot,
        float baseYaw,
        float maxTraverseRadians,
        ulong seed,
        DestructibleVoxelPart carriage,
        DestructibleVoxelPart barrel,
        CannonAmmoKind ammo,
        float yawOffsetRadians,
        float pitchRadians,
        bool dismounted,
        bool destroyed)
    {
        internal string Id { get; } = id;
        internal string Name { get; } = name;
        internal Vector3 WorldPivot { get; } = worldPivot;
        internal float BaseYawRadians { get; } = baseYaw;
        internal float MaxTraverseRadians { get; } = maxTraverseRadians;
        internal ulong Seed { get; } = seed;
        internal DestructibleVoxelPart Carriage { get; } = carriage;
        internal DestructibleVoxelPart Barrel { get; } = barrel;

        internal CannonAmmoKind Ammo { get; set; } = ammo;
        internal float YawOffsetRadians { get; set; } = yawOffsetRadians;
        internal float PitchRadians { get; set; } = pitchRadians;
        internal bool Dismounted { get; set; } = dismounted;
        internal bool Destroyed { get; set; } = destroyed;
        internal CannonStateKind State { get; set; } = CannonStateKind.Ready;
        internal float StateElapsed { get; set; }
        internal float SparkTimer { get; set; }
        internal bool VentFlashed { get; set; }
        internal bool Thumped { get; set; }
        internal float RecoilKickScale { get; set; } = 1f;
        internal int ShotsFired { get; set; }
        internal ActorId FiredBy { get; set; }
        internal bool PoseDirty { get; set; } = true;
        internal bool CarriageResident;
        internal bool BarrelResident;
        internal MeshResource? CarriageMesh;
        internal Appearance? CarriageLook;
        internal MeshResource? BarrelMesh;
        internal Appearance? BarrelLook;

        internal bool IsOperational => !Dismounted && !Destroyed && !Carriage.Gone && !Barrel.Gone;
        internal float TotalYawRadians => BaseYawRadians + YawOffsetRadians;
        internal float YawOffsetDegrees => YawOffsetRadians * (180f / MathF.PI);
        internal float PitchDegrees => PitchRadians * (180f / MathF.PI);

        internal float WheelRollRadians
        {
            get
            {
                (float recoilZ, _, _, _) = RecoilKinematics();
                return recoilZ / CannonMesh.WheelRadius;
            }
        }

        internal Vector3 PivotLocal(long ox, long oz) => WorldPivot - new Vector3(ox, 0, oz);

        internal Vector3 CarriageLocal(long ox, long oz) => CarriagePose(ox, oz).Pos;

        internal (Vector3 Pos, Quaternion Turn) CarriagePose(long ox, long oz)
        {
            Quaternion yawTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, TotalYawRadians);
            (float recoilZ, float bounceY, float bouncePitch, _) = RecoilKinematics();
            Vector3 pos = PivotLocal(ox, oz) + Vector3.Transform(new Vector3(0f, bounceY, recoilZ), yawTurn);
            Quaternion turn = yawTurn * Quaternion.CreateFromAxisAngle(Vector3.UnitX, bouncePitch);
            return (pos, turn);
        }

        internal (Vector3 Pos, Quaternion Turn) BarrelPose(long ox, long oz)
        {
            (Vector3 cPos, Quaternion cTurn) = CarriagePose(ox, oz);
            if (Dismounted || Destroyed)
            {
                // Barrel falls crooked onto the splintered deck when wooden carriage supports fail.
                Quaternion yawTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, TotalYawRadians);
                Vector3 fallenPos = PivotLocal(ox, oz) + Vector3.Transform(new Vector3(0.08f, 0.44f, -0.18f), yawTurn);
                Quaternion fallenTurn = yawTurn
                    * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.24f)
                    * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.34f);
                return (fallenPos, fallenTurn);
            }
            (_, _, _, float barrelKickZ) = RecoilKinematics();
            Vector3 trunnion = cPos + Vector3.Transform(CannonMesh.TrunnionLocal + new Vector3(0f, 0f, barrelKickZ), cTurn);
            Quaternion barrelTurn = cTurn * Quaternion.CreateFromAxisAngle(Vector3.UnitX, PitchRadians);
            return (trunnion, barrelTurn);
        }

        internal (Vector3 Muzzle, Vector3 Direction) MuzzleLocal(long ox, long oz)
        {
            (Vector3 bPos, Quaternion bTurn) = BarrelPose(ox, oz);
            Vector3 dir = Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, bTurn));
            Vector3 muzzle = bPos + Vector3.Transform(CannonMesh.MuzzleFromTrunnion, bTurn);
            return (muzzle, dir);
        }

        internal (Vector3 Vent, Vector3 Up) VentLocal(long ox, long oz)
        {
            (Vector3 bPos, Quaternion bTurn) = BarrelPose(ox, oz);
            Vector3 up = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, bTurn));
            Vector3 vent = bPos + Vector3.Transform(CannonMesh.VentFromTrunnion, bTurn);
            return (vent, up);
        }

        internal (Vector3 Tip, Vector3 Up) FuseTipLocal(long ox, long oz)
        {
            (Vector3 bPos, Quaternion bTurn) = BarrelPose(ox, oz);
            float remain = Math.Clamp(1f - StateElapsed / FuseSeconds, 0.10f, 1f);
            Vector3 localTip = CannonMesh.VentFromTrunnion + new Vector3(CannonMesh.Cell * 1.0f, CannonMesh.Cell * 6.5f * remain, CannonMesh.Cell * 1.0f);
            Vector3 up = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, bTurn));
            return (bPos + Vector3.Transform(localTip, bTurn), up);
        }

        internal (float RecoilZ, float BounceY, float BouncePitch, float BarrelKickZ) RecoilKinematics()
        {
            if (State != CannonStateKind.Recoiling || Dismounted || Destroyed) return (0f, 0f, 0f, 0f);
            float t = Math.Clamp(StateElapsed, 0f, RecoilSeconds);
            float k = RecoilKickScale;
            float maxRecoil = 0.86f * k;

            // 1. Snappy violent rearward kick (0..0.18 s), hold (0.18..0.44 s), smooth crew run-up (0.44..1.45 s).
            float recoilZ;
            if (t < 0.18f)
            {
                float u = t / 0.18f;
                float inv = 1f - u;
                recoilZ = maxRecoil * (1f - inv * inv * inv);
            }
            else if (t < 0.44f)
            {
                recoilZ = maxRecoil;
            }
            else
            {
                float u = (t - 0.44f) / (RecoilSeconds - 0.44f);
                float smooth = u * u * (3f - 2f * u);
                recoilZ = maxRecoil * (1f - smooth);
            }

            // 2. Front carriage hop & muzzle-up buck on discharge, then damped secondary bounce after touchdown.
            float bounceY = 0f;
            float bouncePitch = 0f;
            if (t < 0.22f)
            {
                float arc = MathF.Sin(MathF.PI * (t / 0.22f));
                bounceY = 0.115f * k * arc;
                bouncePitch = 0.135f * k * arc;
            }
            else if (t < 0.37f)
            {
                float arc = MathF.Sin(MathF.PI * ((t - 0.22f) / 0.15f));
                bounceY = 0.034f * k * arc;
                bouncePitch = 0.042f * k * arc;
            }

            // 3. Brief elastic barrel kick inside its trunnion caps.
            float barrelKickZ = 0.06f * k * MathF.Exp(-14f * t) * MathF.Sin(t * 28f);
            return (recoilZ, bounceY, bouncePitch, barrelKickZ);
        }
    }

    private struct FlyingBall(
        ulong id,
        CannonAmmoKind ammo,
        ActorId firedBy,
        string sourceCannonId,
        Vector3 worldPos,
        Vector3 velocity,
        Quaternion rotation,
        float fuseLeft,
        int bounces,
        int pierces,
        float trailTimer)
    {
        internal ulong Id = id;
        internal CannonAmmoKind Ammo = ammo;
        internal ActorId FiredBy = firedBy;
        internal string SourceCannonId = sourceCannonId;
        internal Vector3 WorldPos = worldPos;
        internal Vector3 Velocity = velocity;
        internal Quaternion Rotation = rotation;
        internal float FuseLeft = fuseLeft;
        internal int Bounces = bounces;
        internal int Pierces = pierces;
        internal float TrailTimer = trailTimer;
        internal float Age = 0f;
    }

    private struct GrapePellet(
        ActorId firedBy,
        string sourceCannonId,
        Attack attack,
        Vector3 worldPos,
        Vector3 way,
        float speed,
        float gone,
        float force,
        int passed)
    {
        internal ActorId FiredBy = firedBy;
        internal string SourceCannonId = sourceCannonId;
        internal Attack Attack = attack;
        internal Vector3 WorldPos = worldPos;
        internal Vector3 Way = way;
        internal float Speed = speed;
        internal float Gone = gone;
        internal float Force = force;
        internal int Passed = passed;
    }
}
