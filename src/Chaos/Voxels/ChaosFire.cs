using System.Numerics;
using System.Runtime.InteropServices;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>
/// Wind-driven spreading voxel fire for Chaos and Opportunity, backed directly by Rusty Engine's
/// native <see cref="IFireService"/> and <see cref="FirePresentation"/> on Ring 0's 12.5 cm
/// <see cref="SpatialSession"/>.
/// <para>
/// At rest (<see cref="FireReadout.AtRest"/>), costs 0 ms per frame. When ignited by a powder keg,
/// fireball, explosive shell, iron bomb, or debug flame, fire spreads across timber beams, crates, thatch roofs,
/// trees, grass, and spilt oil with the live <see cref="ChaosWeather"/> wind, chars wood to
/// <see cref="ChaosStructureSlot.CharredTimber"/>, cracks <see cref="ChaosStructureSlot.WindowGlass"/>,
/// burns voxels out of the terrain and town houses, and quenches under heavy rain or water splashes.
/// </para>
/// </summary>
internal sealed partial class ChaosFire : IDisposable
{
    /// <summary>Disjoint presentation ID band for fire lamps, emitters, and particle place lists (above towns 48M, cannons 96M, kegs 97M).</summary>
    internal const ulong FirstPresentationId = 98_000_000UL;

    private const float WeatherSyncMinIntervalSeconds = 0.5f;

    private readonly IEngineContext engine;
    private readonly ChaosVoxelCountry country;
    private readonly SpatialSession session;
    private readonly Fire? fire;
    private readonly ulong seed;
    private readonly List<(int X, int Y, int Z, ushort Slot)> pendingEdits = [];
    private readonly List<VoxelEdit> pendingVoxelEdits = [];
    private readonly Dictionary<ulong, float> timedTorches = [];

    private FirePresentation? presentation;
    private Vector3 lastWind = new(float.NaN, 0f, 0f);
    private float lastRain = -1f;
    private float weatherSyncCooldown;
    private Vector3? windOverride;
    private float? rainOverride;
    private bool wasActive;
    private bool disposed;

    internal ChaosFire(IEngineContext engine, SpatialSession session, ulong seed, ChaosVoxelCountry country,
        Func<FireCreateRequest, Fire>? createFire = null)
    {
        this.engine = engine;
        this.country = country;
        this.session = session;
        this.seed = seed;

        try
        {
            FireCreateRequest request = new(session, seed == 0 ? 1UL : seed, false, FireStepping.Updates);
            fire = createFire is not null ? createFire(request) : engine.Fire.Create(request);
            RegisterMatters();
            presentation = CreatePresentation();
        }
        catch (EngineCallException failure)
        {
            UnavailableReason = failure.Message;
            Console.WriteLine($"chaos: fire does not spread here ({failure.Message})");
        }
    }

    internal bool Available => !disposed && fire is not null;
    internal string? UnavailableReason { get; }
    internal Fire Handle => fire ?? throw new InvalidOperationException($"Engine fire is unavailable here ({UnavailableReason}).");
    internal int Ignitions { get; private set; }
    internal int TotalCharred { get; private set; }
    internal int TotalBurnt { get; private set; }
    internal int TotalGlassBroken { get; private set; }
    internal Vector3 ActiveWind => windOverride ?? (float.IsNaN(lastWind.X) ? Vector3.Zero : lastWind);
    internal float ActiveRainMmPerHour => rainOverride ?? MathF.Max(0f, lastRain);

    internal FireReadout Readout() => fire is { } active && !disposed ? engine.Fire.Read(active) : default;

    internal bool IsAtRest => disposed || fire is not { } active || (timedTorches.Count == 0 && engine.Fire.Read(active).AtRest);

    internal bool HasHeat => Available && wasActive;
    internal ReadOnlySpan<FireSpot> Burning => fire is { } active && !disposed ? engine.Fire.ReadBurning(active).Span : [];

    internal uint ActiveBurningCount => fire is { } active && !disposed ? engine.Fire.Read(active).Burning : 0u;

    private void RegisterMatters()
    {
        const uint charSlot = ChaosStructureSlot.CharredTimber;

        // Slightly brisker burn durations than real-life hours so timber barns, crates, and thatch
        // visibly catch, char, spread in the wind, and burn down within tens of seconds of play.
        FireMatter HeavyTimber(uint slot) => FireMatters.Timber(slot, charSlot) with
        {
            Ignites = 290f,
            Skin = 1_400f,
            Seconds = 52f,
            Grows = 5f,
            Sustains = 1.15f,
            Creeps = 0.008f,
            Smoke = 2.4f,
        };

        FireMatter LightWood(uint slot) => FireMatters.Timber(slot, charSlot) with
        {
            Ignites = 260f,
            Skin = 750f,
            Seconds = 28f,
            Grows = 3f,
            Sustains = 1.25f,
            Creeps = 0.015f,
            Smoke = 3.0f,
        };

        FireMatter Leaf(uint slot) => FireMatters.Thatch(slot) with
        {
            Ignites = 250f,
            Skin = 320f,
            Seconds = 20f,
            Grows = 2f,
            Sustains = 1.2f,
            Creeps = 0.02f,
            Smoke = 6.5f,
        };

        engine.Fire.SetMatters(fire!,
            HeavyTimber(ChaosStructureSlot.TimberBeam),
            HeavyTimber(ChaosStructureSlot.TimberDark),
            HeavyTimber(ChaosStructureSlot.DoorOak),
            LightWood(DryBoards) with { Skin = 540f, Seconds = 40f, Grows = 2.5f },
            HeavyTimber(ChaosStructureSlot.PlankFloor),
            HeavyTimber(ChaosTreeSlot.OakBark),
            HeavyTimber(ChaosTreeSlot.PineBark),
            LightWood(ChaosStructureSlot.WoodCrate),
            LightWood(ChaosStructureSlot.ShutterSage),
            LightWood(ChaosStructureSlot.ShutterOchre),
            LightWood(ChaosStructureSlot.ShutterBurgundy),
            FireMatters.Char(charSlot) with { Ignites = 260f, Skin = 900f, Seconds = 32f, Sustains = 1.1f },
            FireMatters.Thatch(ChaosStructureSlot.ThatchRoof) with
            {
                Ignites = 240f,
                Skin = 300f,
                Seconds = 32f,
                Grows = 2.5f,
                Sustains = 1.3f,
                Creeps = 0.025f,
                Smoke = 7.5f,
            },
            Leaf(ChaosTreeSlot.OakLeaf),
            Leaf(ChaosTreeSlot.OakLeafLight),
            Leaf(ChaosTreeSlot.OakLeafDark),
            Leaf(ChaosTreeSlot.PineNeedle),
            Leaf(ChaosTreeSlot.PineNeedleDark),
            Leaf(ChaosTreeSlot.PineNeedleLight),
            FireMatters.Grass(ChaosTreeSlot.GrassBlade),
            FireMatters.Grass(ChaosTreeSlot.GrassTip),
            FireMatters.Grass(ChaosTreeSlot.WildflowerGold),
            FireMatters.Grass(ChaosTreeSlot.WildflowerBlue),
            FireMatters.Glass(ChaosStructureSlot.WindowGlass) with { Skin = 4_500f },
            FireMatters.Oil(ChaosStructureSlot.OilPool));
    }

    private FirePresentation CreatePresentation() => new(engine, fire!, new FireLook
    {
        Open = true,
        Session = session,
        VoxelSize = ChaosVoxelPitch.Medium,
        Lamps = 6,
        ShadowedLamps = 2,
        LampReach = 12f,
        LampIntensity = 8.5f,
        MostLampIntensity = 30f,
        Height = 1.15f,
        FlameAmount = 1.1f,
        SmokeAmount = 1.0f,
        FirstId = FirstPresentationId,
    }, unchecked((int)(seed ^ 0xF1AE_7731UL)));

    /// <summary>Syncs live weather wind (m/s) and rain (mm/h) into the Engine fire simulation.</summary>
    internal void SyncWeather(Vector2 wind2, float rainMmPerHour, float elapsedSeconds, bool force = false)
    {
        if (disposed || fire is not { } active) return;
        weatherSyncCooldown -= elapsedSeconds;
        if (!force && weatherSyncCooldown > 0f) return;
        weatherSyncCooldown = WeatherSyncMinIntervalSeconds;

        Vector3 targetWind = windOverride ?? new Vector3(wind2.X, 0f, wind2.Y);
        float targetRain = rainOverride ?? MathF.Max(0f, rainMmPerHour);

        if (!force
            && !float.IsNaN(lastWind.X)
            && Vector3.DistanceSquared(targetWind, lastWind) < 0.04f
            && MathF.Abs(targetRain - lastRain) < 0.1f)
            return;

        lastWind = targetWind;
        lastRain = targetRain;
        engine.Fire.SetWeather(active, targetWind, targetRain);
    }

    internal void SetWeatherOverride(Vector3? wind, float? rainMmPerHour)
    {
        windOverride = wind;
        rainOverride = rainMmPerHour;
        SyncWeather(Vector2.Zero, 0f, 0f, force: true);
    }

    /// <summary>
    /// Ignites flammable voxels within <paramref name="radiusMetres"/> of session-local <paramref name="localCenter"/>
    /// using an immediate Engine flare plus an optional brief thermal ember torch so heavy timber catches reliably.
    /// </summary>
    internal void Ignite(Vector3 localCenter, float radiusMetres = 1.5f, float joules = 1_800_000f, float emberSeconds = 2.8f)
    {
        if (disposed || fire is not { } active) return;
        float r = Math.Clamp(radiusMetres, 0.25f, 6.0f);
        NearbyBuildings(localCenter, r + .5f);
        engine.Fire.Flare(active, localCenter, new Vector3(r, MathF.Max(0.75f, r * 0.85f), r), MathF.Max(50_000f, joules));
        Ignitions++;
        if (emberSeconds > 0f)
        {
            ulong torchId = (ulong)Math.Abs(HashCode.Combine(
                (int)MathF.Round(localCenter.X * 2f),
                (int)MathF.Round(localCenter.Y * 2f),
                (int)MathF.Round(localCenter.Z * 2f))) + 1UL;
            engine.Fire.SetTorch(active, torchId, localCenter, watts: 28_000f);
            timedTorches[torchId] = MathF.Max(timedTorches.GetValueOrDefault(torchId), emberSeconds);
        }
        wasActive = true;
    }

    /// <summary>Lays a flammable spilt-oil cover on solid surfaces inside the box around <paramref name="localCenter"/>.</summary>
    internal void SplashOil(Vector3 localCenter, float radiusMetres = 1.8f, float amount = 1.0f)
    {
        if (disposed || fire is not { } active) return;
        float r = Math.Clamp(radiusMetres, 0.25f, 6.0f);
        NearbyBuildings(localCenter, r + 1.25f);
        engine.Fire.Cover(active, localCenter, new Vector3(r, 1.25f, r), ChaosStructureSlot.OilPool, Math.Clamp(amount, 0.2f, 2.0f));
        wasActive = true;
    }

    /// <summary>Douses flames and wets surfaces around <paramref name="localCenter"/>, raising steam.</summary>
    internal void SplashWater(Vector3 localCenter, float radiusMetres = 2.6f, float waterMm = 8.0f)
    {
        if (disposed || fire is not { } active) return;
        float r = Math.Clamp(radiusMetres, 0.35f, 8.0f);
        NearbyBuildings(localCenter, r + .5f);
        engine.Fire.Wet(active, localCenter, new Vector3(r, MathF.Max(1.5f, r), r), MathF.Max(0.5f, waterMm));
        // Also snuff any lingering ember torches inside the drenched zone.
        foreach (ulong id in timedTorches.Keys.ToArray())
        {
            engine.Fire.RemoveTorch(active, id);
            timedTorches.Remove(id);
        }
        wasActive = true;
    }

    /// <summary>Samples fire warmth, flame flux, and glare at one session-local point.</summary>
    internal FireSample Sample(Vector3 localPoint) =>
        fire is { } active && !disposed ? engine.Fire.Sample(active, localPoint) : default;

    /// <summary>Recreates the local particle/lamp presentation after a 64 m WorldOrigin rebase so lamps never linger at stale coordinates.</summary>
    internal void OnOriginMoved()
    {
        if (disposed || fire is not { } active) return;
        SyncBuildings(finished: false);
        // Clear short-lived session-local ember torches on origin shift; real burning voxels persist in global VoxelCoord!
        if (timedTorches.Count > 0)
        {
            foreach (ulong id in timedTorches.Keys)
                engine.Fire.RemoveTorch(active, id);
            timedTorches.Clear();
        }
        presentation?.Dispose();
        presentation = CreatePresentation();
    }

    /// <summary>
    /// Drains Engine fire voxel transitions (charring timber, burning out voxels, cracking glass), applies them
    /// to the terrain and town parts, and updates particles and lamps. Returns true when a house lost cells.
    /// </summary>
    internal bool Step(float seconds)
    {
        if (disposed || fire is not { } active) return false;

        if (timedTorches.Count > 0 && seconds > 0f)
        {
            foreach (ulong id in timedTorches.Keys.ToArray())
            {
                float left = timedTorches[id] - seconds;
                if (left <= 0f)
                {
                    engine.Fire.RemoveTorch(active, id);
                    timedTorches.Remove(id);
                }
                else
                {
                    timedTorches[id] = left;
                }
            }
        }

        FireReadout readout = engine.Fire.Read(active);
        bool activeNow = !readout.AtRest || readout.Burning > 0 || timedTorches.Count > 0;
        if (!activeNow && !wasActive) return false;

        ReadOnlyMemory<FireChange> changes = engine.Fire.ReadChanges(active);
        bool opened = BurnBuildings(changes.Span);
        SyncBuildings(finished: !activeNow);
        if (readout.Burning > 0) FollowFlames(seconds);
        if (!changes.IsEmpty)
        {
            pendingEdits.Clear();
            pendingVoxelEdits.Clear();
            foreach (FireChange c in changes.Span)
            {
                if (c.Ground || c.Body.Value != 0 || c.Panel.Place != 0) continue;
                if (c.Event is not (FireEvent.Charred or FireEvent.Burnt or FireEvent.Broke)) continue;

                int vx = (int)c.Address.X;
                int vy = (int)c.Address.Y;
                int vz = (int)c.Address.Z;
                if (c.Solid && c.MaterialSlot != 0)
                {
                    pendingEdits.Add((vx, vy, vz, (ushort)c.MaterialSlot));
                    pendingVoxelEdits.Add(new VoxelEdit(0, VoxelEditKind.Set, c.Address, c.MaterialSlot));
                    if (c.Event == FireEvent.Charred) TotalCharred++;
                }
                else
                {
                    pendingEdits.Add((vx, vy, vz, 0));
                    pendingVoxelEdits.Add(new VoxelEdit(0, VoxelEditKind.Clear, c.Address, 0));
                    if (c.Event == FireEvent.Broke) TotalGlassBroken++;
                    else TotalBurnt++;
                }
            }

            if (pendingEdits.Count > 0)
                country.ApplyFireEdits(CollectionsMarshal.AsSpan(pendingEdits), pendingVoxelEdits.ToArray());
        }

        presentation?.Update(MathF.Max(0f, seconds));
        wasActive = activeNow;
        return opened;
    }

    internal string Describe()
    {
        if (disposed) return "fire: disposed";
        if (fire is not { } active) return $"fire: does not spread here ({UnavailableReason})";
        FireReadout r = engine.Fire.Read(active);
        Vector3 w = ActiveWind;
        return FormattableString.Invariant(
            $"fire: burning={r.Burning} watts={r.Watts:0} ignitions={Ignitions} caught={r.Caught} burnt={r.Burnt} charred={TotalCharred} gone={TotalBurnt} houseBlocks={HouseBodies.Count} glass={TotalGlassBroken} atRest={r.AtRest} wind=({w.X:F1},{w.Z:F1})m/s rain={ActiveRainMmPerHour:F1}mm/h load={r.Load:P1}");
    }

    public void Dispose()
    {
        if (disposed) return;
        SyncBuildings(finished: true);
        disposed = true;
        if (fire is { } active)
        {
            foreach (ulong id in timedTorches.Keys)
            {
                try { engine.Fire.RemoveTorch(active, id); }
                catch { }
            }
            timedTorches.Clear();
            presentation?.Dispose();
            active.Dispose();
        }
        else
        {
            timedTorches.Clear();
        }
    }
}
