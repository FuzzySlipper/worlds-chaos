using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Chaos.Range;
using Chaos.Saving;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace Chaos.World;

/// <summary>Serializable persistent state for one destructible black-powder keg.</summary>
internal sealed record PowderKegSaveState(
    string Id,
    float WorldX,
    float WorldY,
    float WorldZ,
    float YawRadians,
    bool Detonated = false,
    bool Placed = false);

/// <summary>
/// Owns all destructible black-powder kegs in the valley (Firing Range 5-keg domino chain into the
/// flammable supply barn, battery ammo reserves, Painted Heights bastion reserves, and player-placed kegs).
/// <para>
/// Chain reactions are settled natively by Rusty Worlds' <see cref="Blasts"/> via <see cref="SetsOff"/>
/// (preserving original attacker attribution and preventing double detonation even when shot mid-fuse),
/// while nearby spreading Engine fire (<see cref="ChaosFire"/>) cooks off keg fuses automatically.
/// </para>
/// </summary>
internal sealed class ChaosPowderKegs : IDisposable
{
    internal const ulong FirstKegKey = 520_000UL;
    internal const ulong LastKegKey = 529_999UL;
    internal const float DefaultFuseSeconds = 2.5f;
    internal const float FireCookOffFuseSeconds = 0.85f;
    internal const float ActiveRadiusMetres = 195f;

    private const float InteractReachMetres = 3.4f;
    private const float FireSampleIntervalSeconds = 0.20f;
    private const float HalfWidth = 0.30f;
    private const float Height = 0.80f;

    // Dedicated disjoint Engine ID bands (towns 48M+, cannons 96M, kegs 97M, fire 98M).
    private const ulong FirstColliderId = 97_000_000UL;
    private const ulong FirstFuseFactId = 97_020_000UL;

    private readonly IEngineContext engine;
    private readonly ChaosWorld world;
    private readonly List<KegUnit> kegs = [];
    private readonly Dictionary<ulong, KegUnit> byKey = [];
    private readonly Dictionary<ulong, KegUnit> byColliderId = [];
    private readonly Dictionary<string, PowderKegSaveState> savedById = new(StringComparer.Ordinal);
    private readonly HashSet<string> syncedDistricts = new(StringComparer.Ordinal);
    private readonly List<IDisposable> ownedVisuals = [];
    private readonly PorteShell sharedShell;

    private ChaosCottagePalette? palette;
    private Appearance? kegLook;
    private Appearance? fuseLook;
    private AppearanceFact[] factsBuffer = new AppearanceFact[64];

    private ulong nextKey = FirstKegKey;
    private ulong nextColliderId = FirstColliderId;
    private int nextPlacedNumber = 1;
    private long lastOriginX = long.MinValue;
    private long lastOriginZ = long.MinValue;
    private float fireSampleCooldown;
    private bool visualsInitialized;
    private bool disposed;

    internal ChaosPowderKegs(IEngineContext engine, ChaosWorld world, IReadOnlyList<PowderKegSaveState>? saved = null)
    {
        this.engine = engine;
        this.world = world;
        sharedShell = new PorteShell(CannonMesh.PowderKegTemplate.Grid);

        if (saved is not null)
        {
            foreach (PowderKegSaveState s in saved)
                savedById[s.Id] = s;
        }

        InstallRangeKegs();

        // Rehydrate any player/debug-placed kegs that weren't part of the default Range layout.
        if (saved is not null)
        {
            foreach (PowderKegSaveState s in saved)
            {
                if (!s.Placed || s.Detonated) continue;
                AddKeg(s.Id, new Vector3(s.WorldX, s.WorldY, s.WorldZ), s.YawRadians, placed: true, detonated: false);
                nextPlacedNumber++;
            }
        }
    }

    internal static bool IsKeg(ulong key) => key is >= FirstKegKey and <= LastKegKey;

    internal IReadOnlyList<KegUnit> All => kegs;
    internal int IntactCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < kegs.Count; i++)
                if (!kegs[i].Detonated) n++;
            return n;
        }
    }
    internal int TotalDetonated { get; private set; }
    internal int ChainDetonated { get; private set; }
    internal Vector3 RangeChainStartWorld { get; private set; }

    private void InstallRangeKegs()
    {
        ChaosLand land = world.Land;
        Vector3 fw = world.Range.FiringWorld;

        Vector3 Ground(double x, double z) =>
            new((float)x, (float)ChaosVoxelPitch.Snap(land.StandHeightAt(x, z), ChaosVoxelPitch.Medium), (float)z);

        // 5-keg domino chain (~2.7 m spacing -> strictly sequential Worlds Blasts.SetsOff cascade)
        // leading straight into the west doorway & dry wooden crates of the flammable Supply Barn!
        (double X, double Z, float Yaw)[] chainCoords =
        [
            (fw.X + 10.5, fw.Z - 12.2, 0.2f),
            (fw.X + 13.2, fw.Z - 12.9, 1.1f),
            (fw.X + 15.9, fw.Z - 13.6, 2.0f),
            (fw.X + 18.6, fw.Z - 14.3, 0.6f),
            (fw.X + 21.2, fw.Z - 15.0, 1.7f),
        ];
        RangeChainStartWorld = Ground(chainCoords[0].X, chainCoords[0].Z);
        for (int i = 0; i < chainCoords.Length; i++)
        {
            string id = $"range-chain-{i + 1}";
            bool blown = savedById.TryGetValue(id, out PowderKegSaveState? s) && s.Detonated;
            AddKeg(id, Ground(chainCoords[i].X, chainCoords[i].Z), chainCoords[i].Yaw, placed: false, detonated: blown);
        }

        // 2 ammo reserve kegs right behind range-north cannon (close enough to shatter its wooden carriage!).
        AddBuiltIn("range-north-ammo-1", Ground(fw.X - 2.9, fw.Z - 11.4), 0.4f);
        AddBuiltIn("range-north-ammo-2", Ground(fw.X - 2.9, fw.Z - 12.3), 1.9f);

        // 1 reserve keg tucked beside the east timber wall of the Supply Barn (clear of range-east's shell lane,
        // and primed to cook off once wind-driven fire sweeps across the barn!).
        AddBuiltIn("range-barn-keg", Ground(fw.X + 27.6, fw.Z - 15.5), 0.8f);

        void AddBuiltIn(string id, Vector3 pos, float yaw)
        {
            bool blown = savedById.TryGetValue(id, out PowderKegSaveState? s) && s.Detonated;
            AddKeg(id, pos, yaw, placed: false, detonated: blown);
        }
    }

    private KegUnit AddKeg(string id, Vector3 worldFeet, float yawRadians, bool placed, bool detonated)
    {
        ulong key = nextKey++;
        ulong colliderId = nextColliderId++;
        KegUnit keg = new(id, key, colliderId, worldFeet, yawRadians, placed, detonated);
        kegs.Add(keg);
        byKey[key] = keg;
        byColliderId[colliderId] = keg;
        return keg;
    }

    /// <summary>Places 2 ready-use ammo kegs behind each Painted Heights bastion cannon once the district loads.</summary>
    internal void SyncDistrictKegs(ChaosVoxelCountry? country)
    {
        if (disposed || country is null) return;
        for (int t = 0; t < country.ActiveTowns.Count; t++)
        {
            ChaosValleyTown town = country.ActiveTowns[t];
            if (town.Site.Set != "heights" || town.Blueprint is null) continue;
            if (!syncedDistricts.Add(town.Site.Set)) continue;

            for (int c = 0; c < world.Cannons.All.Count; c++)
            {
                ChaosCannons.CannonUnit gun = world.Cannons.All[c];
                if (!gun.Id.StartsWith("heights-", StringComparison.Ordinal)) continue;
                Quaternion yawTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, gun.BaseYawRadians);
                Vector3 backRight = Vector3.Transform(new Vector3(1.15f, 0f, 1.45f), yawTurn);
                Vector3 backLeft = Vector3.Transform(new Vector3(-1.15f, 0f, 1.45f), yawTurn);
                string idA = $"{gun.Id}-keg-1";
                string idB = $"{gun.Id}-keg-2";
                AddKeg(idA, gun.WorldPivot + backRight, gun.BaseYawRadians + 0.3f, placed: false,
                    detonated: savedById.TryGetValue(idA, out var sa) && sa.Detonated);
                AddKeg(idB, gun.WorldPivot + backLeft, gun.BaseYawRadians + 1.4f, placed: false,
                    detonated: savedById.TryGetValue(idB, out var sb) && sb.Detonated);
            }
        }
    }

    internal KegUnit? FindById(string id)
    {
        for (int i = 0; i < kegs.Count; i++)
            if (kegs[i].Id.Equals(id, StringComparison.OrdinalIgnoreCase)) return kegs[i];
        return null;
    }

    internal KegUnit? FindByKey(ulong key) => byKey.TryGetValue(key, out KegUnit? keg) ? keg : null;

    internal KegUnit PlaceAt(Vector3 worldFeet, float yawRadians = 0f)
    {
        string id = $"placed-keg-{nextPlacedNumber++}";
        KegUnit keg = AddKeg(id, worldFeet, yawRadians, placed: true, detonated: false);
        world.SetNotice($"Placed black-powder keg ({id}). Shoot it, bomb it, or press [E] to light the fuse.");
        return keg;
    }

    internal int PlaceChainAhead(Vector3 startWorld, Vector3 flatForward, int count = 5, float spacing = 2.7f)
    {
        Vector3 dir = flatForward with { Y = 0f };
        dir = dir.LengthSquared() > 1e-6f ? Vector3.Normalize(dir) : Vector3.UnitX;
        int n = Math.Clamp(count, 2, 10);
        for (int i = 0; i < n; i++)
        {
            Vector3 p = startWorld + dir * (i * spacing);
            float y = (float)ChaosVoxelPitch.Snap(world.Land.StandHeightAt(p.X, p.Z), ChaosVoxelPitch.Medium);
            AddKeg($"placed-keg-{nextPlacedNumber++}", new Vector3(p.X, y, p.Z), i * 0.7f, placed: true, detonated: false);
        }
        world.SetNotice($"Placed {n}-keg black-powder domino chain ({spacing:0.0} m spacing).");
        return n;
    }

    internal void ResetRangeKegs()
    {
        for (int i = 0; i < kegs.Count; i++)
        {
            KegUnit k = kegs[i];
            if (!k.Id.StartsWith("range-", StringComparison.Ordinal)) continue;
            k.Detonated = false;
        }
        world.SetNotice("Restored all Firing Range powder kegs.");
    }

    internal bool Owns(in SpatialHit hit) =>
        hit.Kind == SpatialHitKind.StaticMesh
        && byColliderId.TryGetValue(hit.Instance, out KegUnit? keg)
        && !keg.Detonated;

    internal void CollectBreakables(Vector3 atScene, float reach, List<Breakable> into)
    {
        (long ox, long oz) = world.CurrentOrigin;
        float limit = reach + 1.5f;
        for (int i = 0; i < kegs.Count; i++)
        {
            KegUnit k = kegs[i];
            if (k.Detonated) continue;
            Breakable b = SceneBreakableOf(k, ox, oz);
            Vector3 nearest = Vector3.Clamp(atScene, b.Min, b.Max);
            if (Vector3.Distance(atScene, nearest) <= limit)
                into.Add(b);
        }
    }

    /// <summary>Scene-local bounding box for <see cref="IStrikeRules.Breakables"/> queries.</summary>
    internal Breakable SceneBreakableOf(KegUnit keg, long ox, long oz)
    {
        Vector3 feetLocal = keg.LocalFeet(ox, oz);
        Vector3 min = feetLocal + new Vector3(-HalfWidth, 0f, -HalfWidth);
        Vector3 max = feetLocal + new Vector3(HalfWidth, Height, HalfWidth);
        return new Breakable(keg.Key, min, max);
    }

    /// <summary>Valley place-local bounding box for <see cref="Lit.Thing"/> and <see cref="Burst.Thing"/> (Blasts shifts it by SceneOffset).</summary>
    internal Breakable PlaceBreakableOf(KegUnit keg)
    {
        Vector3 feet = keg.WorldFeet;
        Vector3 min = feet + new Vector3(-HalfWidth, 0f, -HalfWidth);
        Vector3 max = feet + new Vector3(HalfWidth, Height, HalfWidth);
        return new Breakable(keg.Key, min, max);
    }

    internal bool IsLit(ulong key)
    {
        ReadOnlySpan<Lit> lit = world.Blasts.Lit;
        for (int i = 0; i < lit.Length; i++)
            if (lit[i].Thing is { } t && t.Key == key) return true;
        return false;
    }

    /// <summary>Lights a powder keg's fuse on Worlds' <see cref="Blasts"/> list so it sparks visibly and detonates when the fuse runs out.</summary>
    internal bool LightFuse(ulong key, ActorId by, float fuseSeconds = DefaultFuseSeconds)
    {
        if (!byKey.TryGetValue(key, out KegUnit? keg) || keg.Detonated || IsLit(key))
            return false;

        Charge charge = world.Weapons.Get(WeaponIds.PowderKeg).ToCharge();
        Lit lit = new(charge, ChaosMap.Valley, keg.WorldCenter, by)
        {
            Fuse = MathF.Max(0.05f, fuseSeconds),
            Thing = PlaceBreakableOf(keg),
        };
        if (!world.Blasts.Lights(lit)) return false;
        world.SetNotice(FormattableString.Invariant($"Lit powder keg fuse ({fuseSeconds:0.0} s) — stand clear!"));
        return true;
    }

    /// <summary>Immediately detonates an intact powder keg through Worlds' <see cref="Blasts.GoesOff"/> (cancelling any running fuse and cascading via <see cref="SetsOff"/>).</summary>
    internal bool DetonateNow(ulong key, ActorId by)
    {
        if (!byKey.TryGetValue(key, out KegUnit? keg) || keg.Detonated)
            return false;

        Charge charge = world.Weapons.Get(WeaponIds.PowderKeg).ToCharge();
        Breakable thing = PlaceBreakableOf(keg);
        world.Blasts.GoesOff(new Burst(charge, ChaosMap.Valley, keg.WorldCenter, by) { Thing = thing });
        return true;
    }

    internal bool DetonateByHit(in SpatialHit hit, ActorId by)
    {
        if (hit.Kind != SpatialHitKind.StaticMesh || !byColliderId.TryGetValue(hit.Instance, out KegUnit? keg) || keg.Detonated)
            return false;
        return DetonateNow(keg.Key, by);
    }

    internal bool LightByHit(in SpatialHit hit, ActorId by, float fuseSeconds = 1.2f)
    {
        if (hit.Kind != SpatialHitKind.StaticMesh || !byColliderId.TryGetValue(hit.Instance, out KegUnit? keg) || keg.Detonated)
            return false;
        return LightFuse(keg.Key, by, fuseSeconds);
    }

    /// <summary>Called by <see cref="ThrownBombs.Reached"/> when any blast reaches an intact powder keg.</summary>
    internal SetsOff? OnBlastReached(in Breakable thing, float share)
    {
        if (!byKey.TryGetValue(thing.Key, out KegUnit? keg) || keg.Detonated)
            return null;
        ChainDetonated++;
        Charge charge = world.Weapons.Get(WeaponIds.PowderKeg).ToCharge();
        float delay = 0.15f + 0.08f * Math.Clamp(1f - share, 0f, 1f);
        return new SetsOff(charge, After: delay);
    }

    /// <summary>Called by <see cref="ThrownBombs.WentOff"/> as soon as a powder keg explodes so its collider &amp; visual disappear immediately.</summary>
    internal void OnKegExploded(ulong key)
    {
        if (!byKey.TryGetValue(key, out KegUnit? keg) || keg.Detonated)
            return;
        keg.Detonated = true;
        TotalDetonated++;
        if (keg.ColliderResident)
        {
            ulong[] ids = [keg.ColliderId];
            engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default, default, ids, ids));
            keg.ColliderResident = false;
        }
        world.OnAutosaveReason?.Invoke(ChaosSaves.Crater);
    }

    internal KegUnit? PointedAt(in Gaze gaze, long ox, long oz)
    {
        SpatialHit hit = engine.Spatial.CastRay(new(world.Session, gaze.Eyes, gaze.Forward, InteractReachMetres,
            new(uint.MaxValue, uint.MaxValue), default, default, default));
        if (hit.Kind == SpatialHitKind.StaticMesh && byColliderId.TryGetValue(hit.Instance, out KegUnit? direct) && !direct.Detonated)
            return direct;

        Vector3 eyeWorld = gaze.Eyes + new Vector3(ox, 0, oz);
        KegUnit? best = null;
        float bestDist = InteractReachMetres;
        for (int i = 0; i < kegs.Count; i++)
        {
            KegUnit k = kegs[i];
            if (k.Detonated) continue;
            Vector3 to = k.WorldCenter - eyeWorld;
            float dist = to.Length();
            if (dist > bestDist || dist < 0.1f) continue;
            if (Vector3.Dot(to / dist, gaze.Forward) < 0.80f) continue;
            bestDist = dist;
            best = k;
        }
        return best;
    }

    internal string PromptFor(in Gaze gaze, long ox, long oz)
    {
        if (PointedAt(gaze, ox, oz) is not { } keg) return "";
        return IsLit(keg.Key) ? "Powder keg fuse burning — stand clear!" : "[E] Light powder keg";
    }

    internal bool TryLightPointed(in Gaze gaze, long ox, long oz)
    {
        if (PointedAt(gaze, ox, oz) is not { } keg) return false;
        if (IsLit(keg.Key))
        {
            world.SetNotice("That powder keg fuse is already burning!");
            return true;
        }
        return LightFuse(keg.Key, world.Player, DefaultFuseSeconds);
    }

    internal void Step(float seconds, Vector3 viewerLocal, long ox, long oz, ChaosVoxelCountry? country)
    {
        if (disposed || !world.IsOnValley) return;
        SyncDistrictKegs(country);

        bool originMoved = ox != lastOriginX || oz != lastOriginZ;
        if (originMoved)
        {
            lastOriginX = ox;
            lastOriginZ = oz;
        }

        SyncColliders(viewerLocal, ox, oz, originMoved);

        // Spreading voxel fire heats and cooks off nearby intact powder kegs!
        ChaosFire? fire = country?.FireSystem;
        if (fire is not null && !fire.IsAtRest)
        {
            fireSampleCooldown -= seconds;
            if (fireSampleCooldown <= 0f)
            {
                fireSampleCooldown = FireSampleIntervalSeconds;
                float checkSq = 64f * 64f;
                for (int i = 0; i < kegs.Count; i++)
                {
                    KegUnit k = kegs[i];
                    if (k.Detonated || IsLit(k.Key)) continue;
                    Vector3 centerLocal = k.LocalCenter(ox, oz);
                    if (Vector3.DistanceSquared(centerLocal, viewerLocal) > checkSq) continue;
                    FireSample sample = fire.Sample(centerLocal);
                    if (sample.Burning || sample.Warmth >= 95f || sample.Flames >= 3_000f || sample.Glare >= 4_000f)
                        LightFuse(k.Key, world.Player, FireCookOffFuseSeconds);
                }
            }
        }
    }

    private void SyncColliders(Vector3 viewerLocal, long ox, long oz, bool originMoved)
    {
        float activeSq = ActiveRadiusMetres * ActiveRadiusMetres;
        for (int i = 0; i < kegs.Count; i++)
        {
            KegUnit k = kegs[i];
            Vector3 localFeet = k.LocalFeet(ox, oz);
            bool want = !k.Detonated && Vector3.DistanceSquared(localFeet, viewerLocal) <= activeSq;
            if (!want)
            {
                if (k.ColliderResident)
                {
                    ulong[] ids = [k.ColliderId];
                    engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default, default, ids, ids));
                    k.ColliderResident = false;
                }
                continue;
            }

            Transform pose = CornerPose(localFeet, k.Turn);
            if (!k.ColliderResident)
            {
                ulong id = k.ColliderId;
                engine.Spatial.ApplyCollisionResidency(new(world.Session,
                    new StaticMeshAsset[] { new(id, default, 0, (uint)sharedShell.Vertices.Length, 0, (uint)sharedShell.Triangles.Length) },
                    sharedShell.Vertices,
                    sharedShell.Triangles,
                    new StaticMeshInstance[] { new(id, id, pose) },
                    default,
                    default));
                k.ColliderResident = true;
            }
            else if (originMoved)
            {
                ulong id = k.ColliderId;
                engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default,
                    new StaticMeshInstance[] { new(id, id, pose) }, default, default));
            }
        }
    }

    internal ReadOnlySpan<AppearanceFact> WithFacts(ReadOnlySpan<AppearanceFact> prior, Vector3 viewerLocal, long ox, long oz)
    {
        if (disposed || !world.IsOnValley) return prior;
        EnsureVisuals();
        if (kegLook is null) return prior;

        int count = prior.Length;
        EnsureFactCapacity(count + kegs.Count * 2 + 4);
        prior.CopyTo(factsBuffer);

        float drawSq = (ActiveRadiusMetres + 100f) * (ActiveRadiusMetres + 100f);
        ReadOnlySpan<Lit> litSpan = world.Blasts.Lit;

        for (int i = 0; i < kegs.Count; i++)
        {
            KegUnit k = kegs[i];
            if (k.Detonated) continue;
            Vector3 localFeet = k.LocalFeet(ox, oz);
            if (Vector3.DistanceSquared(localFeet, viewerLocal) > drawSq) continue;

            EnsureFactCapacity(count + 2);
            factsBuffer[count++] = new(k.ColliderId, false, 0, CornerPose(localFeet, k.Turn), kegLook, true, RenderLayer.Scene);

            if (fuseLook is not null && TryFindLitFuse(litSpan, k.Key, out float fuseLeft))
            {
                float remain = Math.Clamp(fuseLeft / DefaultFuseSeconds, 0.25f, 1.0f);
                Vector3 topLocal = localFeet + new Vector3(0f, Height - 0.04f, 0f);
                Vector3 scale = new(1.1f, remain, 1.1f);
                Vector3 corner = topLocal - Vector3.Transform(CannonMesh.FuseTemplate.FootMetres * scale, k.Turn);
                factsBuffer[count++] = new(FirstFuseFactId + (ulong)i, false, 0,
                    new Transform(corner, k.Turn, scale), fuseLook, true, RenderLayer.Scene);
            }
        }

        return factsBuffer.AsSpan(0, count);
    }

    private static bool TryFindLitFuse(ReadOnlySpan<Lit> lit, ulong key, out float fuseLeft)
    {
        for (int i = 0; i < lit.Length; i++)
        {
            if (lit[i].Thing is { } t && t.Key == key)
            {
                fuseLeft = lit[i].Fuse;
                return true;
            }
        }
        fuseLeft = 0f;
        return false;
    }

    internal PowderKegSaveState[]? Save()
    {
        List<PowderKegSaveState> list = [];
        for (int i = 0; i < kegs.Count; i++)
        {
            KegUnit k = kegs[i];
            if (k.Detonated || k.Placed)
                list.Add(new(k.Id, k.WorldFeet.X, k.WorldFeet.Y, k.WorldFeet.Z, k.YawRadians, k.Detonated, k.Placed));
        }
        return list.Count == 0 ? null : [.. list];
    }

    internal string DescribeAll() => FormattableString.Invariant(
        $"kegs: intact={IntactCount}/{kegs.Count} detonated={TotalDetonated} chainTriggers={ChainDetonated} lit={world.Blasts.Lit.Length}");

    private static Transform CornerPose(Vector3 localFeet, Quaternion turn) =>
        new(localFeet - Vector3.Transform(CannonMesh.PowderKegTemplate.FootMetres, turn), turn, Vector3.One);

    private void EnsureVisuals()
    {
        if (visualsInitialized) return;
        visualsInitialized = true;
        CottageRules rules = CottageRules.Load(ChaosBuildingLibrary.Default.RootDirectory);
        CottageNeighbour[] all = [.. rules.Homes.Keys.Select(k => new CottageNeighbour(rules.Plan(k), 0))];
        palette = new ChaosCottagePalette(engine, 0, 0, 0, rules.Plan(rules.Reference), new CottageComparison(0, 0, all), townFittings: true);
        kegLook = Upload(CannonMesh.PowderKegTemplate.Grid);
        fuseLook = Upload(CannonMesh.FuseTemplate.Grid);
    }

    private Appearance Upload(PorteVoxelGrid grid)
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
        ownedVisuals.Add(mesh);
        ownedVisuals.Add(look);
        return look;
    }

    private void EnsureFactCapacity(int needed)
    {
        if (factsBuffer.Length < needed)
            Array.Resize(ref factsBuffer, Math.Max(needed, factsBuffer.Length * 2));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        List<ulong> removeIds = [];
        for (int i = 0; i < kegs.Count; i++)
            if (kegs[i].ColliderResident) removeIds.Add(kegs[i].ColliderId);
        if (removeIds.Count > 0)
        {
            ulong[] ids = [.. removeIds];
            try { engine.Spatial.ApplyCollisionResidency(new(world.Session, default, default, default, default, ids, ids)); }
            catch { }
        }
        for (int i = ownedVisuals.Count - 1; i >= 0; i--) ownedVisuals[i].Dispose();
        ownedVisuals.Clear();
        palette?.Dispose();
        palette = null;
    }

    internal sealed class KegUnit(
        string id,
        ulong key,
        ulong colliderId,
        Vector3 worldFeet,
        float yawRadians,
        bool placed,
        bool detonated)
    {
        internal string Id { get; } = id;
        internal ulong Key { get; } = key;
        internal ulong ColliderId { get; } = colliderId;
        internal Vector3 WorldFeet { get; } = worldFeet;
        internal Vector3 WorldCenter => WorldFeet + new Vector3(0f, Height * 0.5f, 0f);
        internal float YawRadians { get; } = yawRadians;
        internal Quaternion Turn { get; } = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRadians);
        internal bool Placed { get; } = placed;
        internal bool Detonated { get; set; } = detonated;
        internal bool ColliderResident;

        internal Vector3 LocalFeet(long ox, long oz) => WorldFeet - new Vector3(ox, 0, oz);
        internal Vector3 LocalCenter(long ox, long oz) => WorldCenter - new Vector3(ox, 0, oz);
    }
}
