using System.Diagnostics;
using System.Numerics;
using Chaos.Field;
using RustyWorlds.Residents;
using static Chaos.Field.ResidentPaint;
using static Chaos.Residents.ChaosFittings;
using Trace = Chaos.Field.ResidentPaint.Trace;
using Chaos.Towns;
using Chaos.World;
using Rusty.Engine;

namespace Chaos.Residents;

/// <summary>
/// Unified piece-based renderer for any <see cref="DrawnPerson"/> (townspeople, guards, convoy, soldiers).
/// Shares meshes, textures, outdoor painted materials, and piece <see cref="Appearance"/> handles across all
/// wearers, loads pieces strictly on demand within a per-frame open budget, switches near/far LOD with
/// hysteresis (preserving coat outline, colours, and hat from afar), and drives stride-matched walking,
/// near-only blinking, and synchronized multi-part head turning.
/// </summary>
internal sealed class ChaosPersonRenderer : IDisposable
{
    private const float BlendSeconds = 0.25f;
    private const float SlowestWalk = 0.10f;
    private const float FastestWalk = 4.0f;
    private const float MaxNeckRadians = 1.15f;
    private const float BodyLength = 1.7f;
    private const float LieAboveSurface = 0.11f;
    private const ulong PartStride = PieceAssemblyPlanner.MaxPartsPerPerson;
    private const ulong RendererIdBase = 400_000UL;

    private readonly record struct ColorKey(int R, int G, int B, int A);
    private readonly record struct TextureKey(string Path, TextureWrap Wrap, TextureColorSpace Space);
    private readonly record struct MaterialKey(Surface Surface, string TexturePath, TextureWrap Wrap, ColorKey Tint,
        Trace Working, string? Mask, bool Cutout);
    private readonly record struct AppearanceCacheKey(string MeshPath, string AppearanceKey);

    private sealed record LoadedMesh(
        string Path,
        RenderResource Resource,
        long ByteLength,
        uint IdleClip,
        float IdleDuration,
        uint WalkClip,
        float WalkDuration,
        uint NeckJoint,
        uint HeadJoint,
        uint LeftArm,
        uint RightArm,
        string[] MorphNames,
        int BlinkLeft,
        int BlinkRight);

    private sealed class BoundPart
    {
        internal required PieceSpec Spec;
        internal required LoadedMesh Mesh;
        internal required Appearance Appearance;
        internal ulong FactId;
        internal AnimationInstance? Instance;
        internal float[]? MorphWeights;
        internal bool MorphApplied;
        internal float ToldNeckYaw;
    }

    private sealed class ShownWearer(ulong key, ulong baseId, DrawnPerson person)
    {
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[2];
        internal readonly JointOverride[] HeadPose = new JointOverride[4];
        internal readonly List<BoundPart> Parts = new(PieceAssemblyPlanner.MaxPartsPerPerson);
        internal ulong Key => key;
        internal ulong BaseId => baseId;
        internal DrawnPerson Person { get; set; } = person;
        internal PersonLod? ActiveLod { get; set; }
        internal Vector3 Feet { get; set; }
        internal PersonMove Move { get; set; }
        internal double Time { get; set; }
        internal double IdlePhase { get; set; }
        internal double WalkPhase { get; set; }
        internal float WalkWeight { get; set; }
        internal float NeckYaw { get; set; }
        internal float BlinkShut { get; set; }
        internal bool ActiveThisFrame { get; set; }
        internal bool PublishedInBatch { get; set; }
    }

    private readonly IEngineContext engine;
    private readonly BoxWorld boxes;
    private readonly WardrobeCatalog catalog;
    private readonly OrchardCast roster;
    private readonly WardrobeAssetLayout layout;
    private readonly PersonLodTuning tuning;

    private readonly Dictionary<string, LoadedMesh> meshes = new(StringComparer.Ordinal);
    private readonly Dictionary<TextureKey, RenderResource> textures = [];
    private readonly Dictionary<MaterialKey, Material> materials = [];
    private readonly Dictionary<AppearanceCacheKey, Appearance> appearances = [];
    private readonly Dictionary<string, float> frameStrides = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, ShownWearer> wearers = [];
    private readonly List<ulong> staleBuffer = [];
    private readonly Queue<string> preloadQueue = [];
    private readonly HashSet<string> preloadQueued = new(StringComparer.Ordinal);

    private RenderResource? outdoorShader;
    private long loadedAssetBytes;
    private int opensThisFrame;
    private int lastNearCount;
    private int lastFarCount;
    private int lastDrawnParts;
    private int lastPendingWearers;
    private ulong currentFrameStep;
    private long batchStartTicks;
    private bool batchTimingActive;
    private bool batchFirstPublished;
    private bool batchAllPublished;
    private double firstPublishedMs;
    private double allPublishedMs;
    private ulong firstPublishedStep;
    private ulong allPublishedStep;
    private bool unavailable;
    private bool disposed;

    internal ChaosPersonRenderer(
        IEngineContext engine,
        BoxWorld boxes,
        ChaosPeopleCatalog people,
        WardrobeAssetLayout? layout = null,
        PersonLodTuning? tuning = null)
    {
        this.engine = engine;
        this.boxes = boxes;
        catalog = people.Catalog;
        roster = people.Roster;
        this.layout = layout ?? ChaosPeopleCatalog.AssetLayout;
        this.tuning = tuning ?? new PersonLodTuning();
        boxes.Published += Play;
    }

    /// <summary>Camera / viewer scene position used for near/far LOD hysteresis and culling.</summary>
    internal Vector3 SeenFrom { get; set; }

    /// <summary>Optional forced LOD override for controlled benchmarks (<see langword="null"/> uses distance hysteresis).</summary>
    internal PersonLod? ForcedLod { get; set; }

    internal bool HasPreloadWork => preloadQueue.Count > 0;

    internal PersonRenderStats Stats => new(
        ActiveWearers: wearers.Count,
        NearWearers: lastNearCount,
        FarWearers: lastFarCount,
        DrawnParts: lastDrawnParts,
        DistinctMeshesLoaded: meshes.Count,
        DistinctTexturesLoaded: textures.Count,
        DistinctMaterialsCreated: materials.Count,
        DistinctAppearancesCreated: appearances.Count,
        LoadedAssetBytes: loadedAssetBytes,
        FirstPublishedMs: firstPublishedMs,
        AllPublishedMs: allPublishedMs,
        FirstPublishedStep: firstPublishedStep,
        AllPublishedStep: allPublishedStep,
        PendingWearers: lastPendingWearers);

    /// <summary>Queues unique mesh paths for upcoming wearers so approaching a town can trickle-load pieces.</summary>
    internal void QueuePreload(IEnumerable<DrawnPerson> upcoming)
    {
        foreach (string path in PieceAssemblyPlanner.CollectPreloadMeshes(catalog, layout, upcoming))
        {
            if (meshes.ContainsKey(path) || !preloadQueued.Add(path)) continue;
            preloadQueue.Enqueue(path);
        }
    }

    /// <summary>Opens at most one queued mesh for smooth approach preloading.</summary>
    internal bool PreloadOne()
    {
        if (disposed || unavailable) return false;
        while (preloadQueue.Count > 0)
        {
            string path = preloadQueue.Dequeue();
            if (meshes.ContainsKey(path)) continue;
            TryOpenMesh(path);
            return true;
        }
        return false;
    }

    /// <summary>Shifts tracked positions on world-origin rebase so stride integration never sees a 64 m jump.</summary>
    internal void ShiftOrigin(Vector3 delta)
    {
        foreach (ShownWearer one in wearers.Values)
            one.Feet += delta;
        SeenFrom += delta;
    }

    /// <summary>Resets per-frame streaming budget and frame counters (call once before <see cref="Show"/> calls).</summary>
    internal void BeginFrame(ulong step = 0)
    {
        currentFrameStep = step;
        opensThisFrame = 0;
        lastNearCount = 0;
        lastFarCount = 0;
        lastDrawnParts = 0;
        lastPendingWearers = 0;
    }

    /// <summary>
    /// Starts one shared batch timer (for example when spawning a crowd benchmark or entering a place)
    /// so <see cref="PersonRenderStats.FirstPublishedMs"/> and <see cref="PersonRenderStats.AllPublishedMs"/>
    /// measure from one batch start until wearers are actually drawn, published, and posed in <see cref="Play"/>,
    /// including already-bound wearers.
    /// </summary>
    internal void BeginBatchTiming()
    {
        batchStartTicks = Stopwatch.GetTimestamp();
        batchTimingActive = true;
        batchFirstPublished = false;
        batchAllPublished = false;
        firstPublishedMs = 0.0;
        allPublishedMs = 0.0;
        firstPublishedStep = 0;
        allPublishedStep = 0;
        foreach (ShownWearer one in wearers.Values)
            one.PublishedInBatch = false;
    }

    /// <summary>
    /// Draws a recipe-generated <paramref name="person"/> into <see cref="BoxWorld"/> for this frame.
    /// Returns <see langword="false"/> only if content assets are unavailable in this runtime.
    /// </summary>
    internal bool Show(ulong key, DrawnPerson person, PersonMove move, Vector3 feet, float yaw, double now, float? lookYaw = null)
    {
        if (disposed || unavailable) return false;

        if (!batchTimingActive)
        {
            batchStartTicks = Stopwatch.GetTimestamp();
            batchTimingActive = true;
            batchFirstPublished = false;
            batchAllPublished = false;
            firstPublishedMs = 0.0;
            allPublishedMs = 0.0;
            firstPublishedStep = 0;
            allPublishedStep = 0;
        }

        float distSq = Vector3.DistanceSquared(feet, SeenFrom);
        if (!wearers.TryGetValue(key, out ShownWearer? one))
        {
            PersonLod? initialLod = ForcedLod ?? PieceAssemblyPlanner.ChooseLod(null, distSq, tuning);
            if (initialLod is null) return true;
            one = new ShownWearer(key, RendererIdBase + key * PartStride, person)
            {
                Feet = feet,
                Time = now,
                Move = move,
                IdlePhase = (key * 0.37) % 1.0,
                WalkPhase = (key * 0.19) % 1.0,
            };
            wearers[key] = one;
        }

        PersonLod? desiredLod = ForcedLod ?? PieceAssemblyPlanner.ChooseLod(one.ActiveLod, distSq, tuning);
        if (desiredLod is null)
            return true; // Beyond cull distance; Play() disposes instances cleanly at frame end.

        one.ActiveThisFrame = true;

        bool personChanged = one.Person != person;
        if (personChanged)
        {
            one.Person = person;
            ClearWearerParts(one);
            one.ActiveLod = null;
        }

        // Build or switch piece bindings if newly created, recipe changed, or LOD transitioned.
        if (one.ActiveLod != desiredLod || one.Parts.Count == 0)
        {
            if (TryBindParts(one, desiredLod.Value))
            {
                one.ActiveLod = desiredLod.Value;
            }
            else
            {
                if (unavailable) return false;
                lastPendingWearers++;
                if (one.Parts.Count == 0)
                    return true; // Still streaming initial pieces within MaxOpensPerFrame; no box flash.
                // Otherwise keep drawing existing parts at one.ActiveLod so Far -> Near upgrades never flicker invisible.
            }
        }

        PersonLod activeLod = one.ActiveLod ?? desiredLod.Value;
        if (activeLod == PersonLod.Near) lastNearCount++;
        else lastFarCount++;

        // Advance stride-matched walk/idle phase and smooth blend weights.
        float dt = MathF.Max(0f, (float)(now - one.Time));
        float dist = Vector2.Distance(new(feet.X, feet.Z), new(one.Feet.X, one.Feet.Z));
        if (dt > 0f || move != one.Move)
        {
            one.Move = move;
            bool walking = move == PersonMove.Walk
                || (dt > 0f && move == PersonMove.Stand && dist / dt is > SlowestWalk and < FastestWalk);

            LoadedMesh coatMesh = one.Parts[0].Mesh;
            float stride = GetFrameStride(person.Frame, coatMesh);
            double idleAdv = coatMesh.IdleDuration > 0f ? dt / coatMesh.IdleDuration : 0.0;
            double walkAdv = stride > 0f && dist < FastestWalk * dt
                ? dist / stride
                : (coatMesh.WalkDuration > 0f ? dt / coatMesh.WalkDuration : 0.0);

            one.IdlePhase = (one.IdlePhase + idleAdv) % 1.0;
            one.WalkPhase = (one.WalkPhase + walkAdv) % 1.0;

            float targetWalk = walking ? 1f : 0f;
            one.WalkWeight = dt <= 0f || move == PersonMove.Lie
                ? targetWalk
                : one.WalkWeight + Math.Clamp(targetWalk - one.WalkWeight, -dt / BlendSeconds, dt / BlendSeconds);

            one.Feet = feet;
            one.Time = now;
        }

        // Near-only neck/head turning toward camera while spoken to.
        if (activeLod == PersonLod.Near && lookYaw is float targetLook && move != PersonMove.Lie)
        {
            float aside = MathF.IEEERemainder(targetLook - yaw, MathF.Tau);
            one.NeckYaw = Math.Clamp(aside, -MaxNeckRadians, MaxNeckRadians);
            yaw += aside - one.NeckYaw;
        }
        else
        {
            one.NeckYaw = 0f;
        }

        // Subtle vertical offset matches OrchardSitter's adult frame grounding.
        Vector3 groundedFeet = person.Frame == "f" ? feet : feet + Vector3.UnitY * 0.003f;
        Vector3 scale = new(person.Scale);
        // Motions (#13332) are separate; until sit/lie clips are baked for Chaos frames, Lie uses a clean
        // laid-down transform and Sit stands upright cleanly at the seat spot.
        Transform pose = move == PersonMove.Lie
            ? LaidTransform(groundedFeet, yaw, scale)
            : new Transform(groundedFeet, Upright(yaw), scale);

        for (int i = 0; i < one.Parts.Count; i++)
        {
            BoundPart part = one.Parts[i];
            boxes.Draw(part.FactId, part.Appearance, in pose);
            lastDrawnParts++;
        }

        return true;
    }

    private bool TryBindParts(ShownWearer one, PersonLod lod)
    {
        PersonAssemblyPlan plan = PieceAssemblyPlanner.Plan(catalog, layout, one.Person, lod);

        // First verify or open all required piece meshes within the per-frame open budget.
        LoadedMesh[] resolvedMeshes = new LoadedMesh[plan.Pieces.Length];
        for (int i = 0; i < plan.Pieces.Length; i++)
        {
            string meshPath = plan.Pieces[i].MeshPath;
            if (!meshes.TryGetValue(meshPath, out LoadedMesh? loaded))
            {
                if (opensThisFrame >= tuning.MaxOpensPerFrame)
                    return false;
                opensThisFrame++;
                loaded = TryOpenMesh(meshPath);
                if (loaded is null) return false;
            }
            resolvedMeshes[i] = loaded;
        }

        // Reuse existing BoundPart instances whose AppearanceKey + MeshPath didn't change across Near <-> Far swaps!
        List<BoundPart> nextParts = new(plan.Pieces.Length);
        for (int i = 0; i < plan.Pieces.Length; i++)
        {
            PieceSpec spec = plan.Pieces[i];
            LoadedMesh mesh = resolvedMeshes[i];
            ulong factId = one.BaseId + (ulong)spec.Slot;

            BoundPart? existing = null;
            for (int j = 0; j < one.Parts.Count; j++)
            {
                if (one.Parts[j].Spec.Slot == spec.Slot
                    && one.Parts[j].Spec.MeshPath == spec.MeshPath
                    && one.Parts[j].Spec.AppearanceKey == spec.AppearanceKey
                    && one.Parts[j].Spec.MorphTargets.AsSpan().SequenceEqual(spec.MorphTargets))
                {
                    existing = one.Parts[j];
                    one.Parts.RemoveAt(j);
                    break;
                }
            }

            if (existing is not null)
            {
                existing.Spec = spec;
                nextParts.Add(existing);
                continue;
            }

            Appearance? appearance = GetOrCreateAppearance(one.Person, spec, mesh);
            if (appearance is null) return false;

            float[]? morphWeights = BuildMorphWeights(mesh, spec.MorphTargets);
            nextParts.Add(new BoundPart
            {
                Spec = spec,
                Mesh = mesh,
                Appearance = appearance,
                FactId = factId,
                MorphWeights = morphWeights,
            });
        }

        // Dispose any leftover parts from the previous LOD/recipe (e.g., hair/beard dropped on Near -> Far).
        ClearWearerParts(one);
        one.Parts.AddRange(nextParts);
        return true;
    }

    private void Play()
    {
        if (disposed || wearers.Count == 0) return;

        staleBuffer.Clear();
        foreach ((ulong key, ShownWearer one) in wearers)
        {
            if (!one.ActiveThisFrame)
            {
                ClearWearerParts(one);
                staleBuffer.Add(key);
                continue;
            }
            one.ActiveThisFrame = false;
            if (one.Parts.Count == 0) continue;

            bool isNear = one.ActiveLod == PersonLod.Near;
            bool isLying = one.Move == PersonMove.Lie;

            // Compute near-only blink weight once per wearer.
            float blinkShut = 0f;
            if (isNear && !isLying)
            {
                double t = one.Time + (one.Key * 1.31);
                blinkShut = MathF.Max(0f, 1f - MathF.Abs((float)(t % 4.2) - 0.12f) * 10f);
            }

            for (int i = 0; i < one.Parts.Count; i++)
            {
                BoundPart part = one.Parts[i];
                if (part.Instance is null)
                {
                    part.Instance = engine.Animation.CreateInstance(new(part.Appearance, boxes.IdOf(part.FactId)));
                    part.MorphApplied = false;
                    part.ToldNeckYaw = float.NaN;
                }

                // Apply static morph targets (build shape, hat-seat, face fit) once on instance creation.
                if (!part.MorphApplied && part.MorphWeights is { Length: > 0 })
                {
                    engine.Animation.SetMorphWeights(new(part.Instance, part.MorphWeights));
                    part.MorphApplied = true;
                }

                // Apply idle + walk layers.
                int layerCount = 1;
                one.Layers[0] = new AnimationClipLayer(
                    part.Mesh.IdleClip,
                    Time: (float)one.IdlePhase,
                    Normalized: true,
                    Weight: 1f,
                    Additive: false,
                    ReferenceTime: 0f,
                    JointWeightsStart: 0,
                    JointWeightsLen: 0);

                if (one.WalkWeight > 0.001f && !isLying)
                {
                    one.Layers[1] = new AnimationClipLayer(
                        part.Mesh.WalkClip,
                        Time: (float)one.WalkPhase,
                        Normalized: true,
                        Weight: one.WalkWeight,
                        Additive: false,
                        ReferenceTime: 0f,
                        JointWeightsStart: 0,
                        JointWeightsLen: 0);
                    layerCount = 2;
                }
                engine.Animation.SetLayers(new(part.Instance, one.Layers.AsMemory(0, layerCount), default));

                // Near-only blinking on the Head piece.
                if (part.Spec.Slot == PersonPieceSlot.Head
                    && part.Mesh.BlinkLeft >= 0
                    && part.Mesh.BlinkRight >= 0
                    && blinkShut != one.BlinkShut)
                {
                    part.MorphWeights ??= new float[part.Mesh.MorphNames.Length];
                    part.MorphWeights[part.Mesh.BlinkLeft] = blinkShut;
                    part.MorphWeights[part.Mesh.BlinkRight] = blinkShut;
                    engine.Animation.SetMorphWeights(new(part.Instance, part.MorphWeights));
                }

                // Near-only synchronized head/neck turning across all parts sharing the skeleton.
                if (part.ToldNeckYaw != one.NeckYaw
                    && part.Mesh.NeckJoint != uint.MaxValue
                    && part.Mesh.HeadJoint != uint.MaxValue)
                {
                    bool tall = one.Person.Horns() != null;
                    if (tall || MathF.Abs(one.NeckYaw) > 0.001f)
                    {
                        one.HeadPose[0] = Turn(part.Mesh.NeckJoint, -one.NeckYaw * .4f, 0, tall);
                        one.HeadPose[1] = Turn(part.Mesh.HeadJoint, -one.NeckYaw * .6f, 0, tall);
                        int count = 2;
                        if (tall && one.Person.Cut is not ("parasol" or "rose-fan")
                            && part.Mesh.LeftArm != uint.MaxValue && part.Mesh.RightArm != uint.MaxValue)
                        {
                            float spread = one.Person.Frame == "f" ? .108f : .054f;
                            one.HeadPose[count++] = Spread(part.Mesh.LeftArm, spread);
                            one.HeadPose[count++] = Spread(part.Mesh.RightArm, -spread);
                        }
                        engine.Animation.SetPose(new(part.Instance, default, one.HeadPose.AsMemory(0, count), default));
                    }
                    else if (!float.IsNaN(part.ToldNeckYaw))
                        engine.Animation.SetPose(new(part.Instance, default, default, default));
                    part.ToldNeckYaw = one.NeckYaw;
                }
            }

            one.BlinkShut = blinkShut;
            one.PublishedInBatch = true;
        }

        for (int i = 0; i < staleBuffer.Count; i++)
            wearers.Remove(staleBuffer[i]);

        // Record batch publish-and-pose completion AFTER boxes.Draw, boxes.Publish(), CreateInstance,
        // SetMorphWeights, and SetLayers have all executed for the active wearers.
        if (batchTimingActive && wearers.Count > 0)
        {
            int publishedCount = 0;
            foreach (ShownWearer one in wearers.Values)
                if (one.PublishedInBatch && one.Parts.Count > 0) publishedCount++;

            if (publishedCount > 0 && !batchFirstPublished)
            {
                batchFirstPublished = true;
                firstPublishedMs = Math.Max(0.001, Stopwatch.GetElapsedTime(batchStartTicks).TotalMilliseconds);
                firstPublishedStep = currentFrameStep;
            }
            if (publishedCount > 0 && lastPendingWearers == 0 && publishedCount == wearers.Count && !batchAllPublished)
            {
                batchAllPublished = true;
                allPublishedMs = Math.Max(firstPublishedMs, Stopwatch.GetElapsedTime(batchStartTicks).TotalMilliseconds);
                allPublishedStep = currentFrameStep;
            }
        }
    }

    private Appearance? GetOrCreateAppearance(DrawnPerson person, PieceSpec spec, LoadedMesh mesh)
    {
        AppearanceCacheKey cacheKey = new(spec.MeshPath, spec.AppearanceKey);
        if (appearances.TryGetValue(cacheKey, out Appearance? cached))
            return cached;

        try
        {
            Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(mesh.Resource));
            MeshMaterialBinding[] bindings = BuildMaterialBindings(person, spec.Slot);
            engine.Animation.UpdateAnimatedMeshMaterials(new(look, bindings));
            appearances[cacheKey] = look;
            return look;
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            unavailable = true;
            Console.Error.WriteLine($"ChaosPersonRenderer appearance unavailable ({spec.AppearanceKey}): {ex.Message}");
            return null;
        }
    }

    private MeshMaterialBinding[] BuildMaterialBindings(DrawnPerson person, PersonPieceSlot slot)
    {
        var look = ChaosPeopleCatalog.Fit(person);
        var (skin, ink) = Tones(roster, look);
        const string hours = ChaosPeopleCatalog.Hours;
        CutSpec cut = catalog.Cuts[person.Cut];
        string[] palette = catalog.Colours[person.Colour];
        Color white = new(1f, 1f, 1f, 1f);

        switch (slot)
        {
            case PersonPieceSlot.Coat:
            {
                string fabricPath = layout.FabricTexture(cut.Pattern ?? person.Cut);
                string? trimPath = cut.Pattern is not null ? layout.TrimTexture!(cut.Trims) : null;
                string baseSkin = catalog.Faces[cut.BaseFace].Skin;
                Color dye0 = Dye(palette[0]);
                Color dye1 = Dye(palette[1]);
                Color dye2 = Dye(palette[2]);
                Color skinTransfer = Dye(skin, baseSkin);
                string fabric = cut.Pattern ?? person.Cut;
                string? working = person.Working();
                string? fleece = person.Fleece();
                string? wrist = working == "stars" ? $"{hours}hand-{fabric}.png" : null;
                string? hands = fleece == null ? null : $"{Wind}hands/{fabric}";
                Color dye3 = Dye(palette.Length > 3 ? palette[3] : palette[2]);
                bool frontPanel = cut.Uniform || cut.Panel;

                List<MeshMaterialBinding> list = new(8);
                void Add(Surface surface, string tex, Color tint) =>
                    list.Add(new((uint)list.Count, GetOrCreateMaterial(surface, tex, TextureWrap.Clamp, tint)));

                if (hands != null)
                    list.Add(new(0, GetOrCreateMaterial(Surface.Cloth, hands + "-upper.png", TextureWrap.Clamp, white, cutout: true)));
                else Add(Surface.Cloth, fabricPath, white);
                Add(Surface.Cloth, fabricPath, dye0);
                Add(Surface.Cloth, fabricPath, dye1);
                Add(Surface.Cloth, cut.BoundLegs && trimPath is not null ? trimPath : fabricPath, dye2);
                var cuff = person.Tide() != null || person.Glaze() != null ? Surface.Bisque : Surface.Skin;
                list.Add(new((uint)list.Count, GetOrCreateMaterial(cuff,
                    hands == null ? fabricPath : $"{hands}-{fleece}.png", TextureWrap.Clamp,
                    hands == null ? skinTransfer : white, wrist == null ? Trace.None : Trace.Stars, wrist)));
                if (trimPath is not null)
                {
                    Add(Surface.Cloth, trimPath, white);
                    Add(Surface.Cloth, trimPath, dye3);
                    if (frontPanel) Add(Surface.Cloth, trimPath, dye0);
                }
                return [.. list];
            }
            case PersonPieceSlot.Head:
            {
                string? horns = person.Horns();
                string? tide = person.Tide();
                string? glaze = person.Glaze();
                string? fleece = person.Fleece();
                string? working = person.Working();
                string faceTex = horns is not null
                    ? $"{Wind}{person.Face}.png"
                    : tide is not null
                        ? ChaosPeopleCatalog.TideTexture(person.Face, tide)
                        : glaze is not null
                            ? ChaosPeopleCatalog.GlazeTexture(person.Face, glaze)
                            : layout.FaceTexture(person.Face);
                string eyeTex = fleece is not null
                    ? $"{Wind}{fleece}-eyes.png"
                    : tide is not null
                        ? $"{Soundings}{tide}-eyes.png"
                        : layout.EyeTexture(person.Eyes);
                var trace = working switch { "stars" => Trace.Stars, "eclipse" => Trace.Eclipse, _ => Trace.None };
                string? mask = trace == Trace.None ? null : $"{hours}{working}-{look.WorkingFace}.png";
                return
                [
                    new(0, GetOrCreateMaterial(FaceSurface(look), faceTex, TextureWrap.Clamp, white, trace, mask)),
                    new(1, GetOrCreateMaterial(Surface.Cloth, eyeTex, TextureWrap.Clamp, white,
                        trace == Trace.Eclipse ? Trace.Iris : Trace.None)),
                ];
            }
            case PersonPieceSlot.Crest:
                return person.Horns() is { } crestHorns
                    ? [new(0, GetOrCreateMaterial(Surface.Cloth, $"{Wind}{crestHorns}.png", TextureWrap.Clamp, white))]
                    : [new(0, GetOrCreateMaterial(Surface.Fan, $"{Soundings}{person.Tide()}-fans.png", TextureWrap.Clamp, white))];
            case PersonPieceSlot.Footwear:
                return [new(0, GetOrCreateMaterial(Surface.Cloth, $"{Wind}{cut.Shoes}-leather.png", TextureWrap.Clamp, white))];
            case PersonPieceSlot.Ornament:
                return [new(0, GetOrCreateMaterial(Surface.Cloth, hours + "sun.png", TextureWrap.Clamp, white, Trace.Sun))];
            case PersonPieceSlot.Hair:
            {
                string dryTex = layout.FaceDryTexture!(person.Face);
                Color hairTint = Dye(ink);
                return
                [
                    new(0, GetOrCreateMaterial(Surface.Locks, dryTex, TextureWrap.Repeat, hairTint)),
                    new(1, GetOrCreateMaterial(Surface.Scalp, dryTex, TextureWrap.Repeat, hairTint)),
                ];
            }
            case PersonPieceSlot.Beard:
            {
                string dryTex = layout.FaceDryTexture!(person.Face);
                Color whiskerTint = Dye(ink, skin: skin);
                return
                [
                    new(0, GetOrCreateMaterial(Surface.Locks, dryTex, TextureWrap.Repeat, whiskerTint)),
                ];
            }
            case PersonPieceSlot.Hat:
            {
                HatSpec hat = catalog.Hats[person.Hat];
                string hatTex = layout.HatTexture(person.Hat);
                if (hat.Uniform)
                {
                    Color dye0 = Dye(palette[0]);
                    Color dye3 = Dye(palette.Length > 3 ? palette[3] : palette[2]);
                    return
                    [
                        new(0, GetOrCreateMaterial(Surface.Cloth, hatTex, TextureWrap.Clamp, dye0)),
                        new(1, GetOrCreateMaterial(Surface.Cloth, hatTex, TextureWrap.Clamp, dye3)),
                        new(2, GetOrCreateMaterial(Surface.Cloth, hatTex, TextureWrap.Clamp, white)),
                    ];
                }
                return [new(0, GetOrCreateMaterial(Surface.Cloth, hatTex, TextureWrap.Clamp, white))];
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(slot), slot, null);
        }
    }

    private Material GetOrCreateMaterial(Surface surface, string texturePath, TextureWrap wrap, Color tint,
        Trace trace = Trace.None, string? mask = null, bool cutout = false)
    {
        ColorKey tintKey = QuantizeColor(tint);
        MaterialKey key = new(surface, texturePath, wrap, tintKey, trace, mask, cutout);
        if (materials.TryGetValue(key, out Material? cached))
            return cached;

        RenderResource texture = GetOrCreateTexture(texturePath, wrap);
        Color white = new(1f, 1f, 1f, 1f);
        bool isHair = surface is Surface.Locks or Surface.Scalp;

        MaterialRequest req = isHair
            ? new MaterialRequest(
                white,
                new RenderResourceReference(texture),
                0.80f,
                tint,
                Vector3.Zero,
                0f,
                false,
                surface == Surface.Scalp ? MaterialAlphaMode.Blend : MaterialAlphaMode.Opaque,
                0f)
            : new MaterialRequest(
                white,
                new RenderResourceReference(texture),
                surface switch { Surface.Porcelain => .36f, Surface.Skin => .87f, _ => .94f },
                tint,
                Vector3.Zero,
                0f,
                true,
                surface == Surface.Fan ? MaterialAlphaMode.Blend : cutout ? MaterialAlphaMode.Mask : MaterialAlphaMode.Opaque,
                .5f);

        if (!isHair)
        {
            outdoorShader ??= engine.Graphics.OpenResource(new RenderResourceRequest("shaders/mapmaker.wgsl")).Handle;
            req = req with
            {
                Shader = new MaterialShader(outdoorShader, new Vector4((int)surface, 0f, 0f, 0f),
                    Vector4.Zero, new Vector4(0, 0, 0, (int)trace), Vector4.Zero)
                {
                    Skinned = true,
                    TextureA = mask == null ? default : new RenderResourceReference(
                        GetOrCreateTexture(mask, TextureWrap.Clamp, TextureColorSpace.Linear))
                },
            };
        }

        Material created = engine.Graphics.CreateMaterial(req);
        materials[key] = created;
        return created;
    }

    private RenderResource GetOrCreateTexture(string path, TextureWrap wrap, TextureColorSpace space = TextureColorSpace.Srgb)
    {
        TextureKey key = new(path, wrap, space);
        if (textures.TryGetValue(key, out RenderResource? cached))
            return cached;

        using ContentReference source = engine.Content.OpenReference(new(path));
        long bytes = (long)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
        RenderResource handle = engine.Graphics.OpenResourceFromContent(
            new RenderResourceContentRequest(source, TextureFilter.Nearest, wrap, space) { Deferred = true }).Handle;
        textures[key] = handle;
        loadedAssetBytes += bytes;
        return handle;
    }

    private LoadedMesh? TryOpenMesh(string path)
    {
        if (meshes.TryGetValue(path, out LoadedMesh? existing))
            return existing;
        try
        {
            using ContentReference source = engine.Content.OpenReference(new(path));
            long bytes = (long)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
            RenderResource resource = engine.Animation.OpenAnimatedMeshFromContent(new(source) { Deferred = true });

            ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(resource).Span;
            (uint idleClip, float idleDur) = FindClip(clips, "Standing-Idle", 0u);
            (uint walkClip, float walkDur) = FindClip(clips, "Walk", clips.Length > 1 ? 1u : 0u);

            AnimationJointInfo[] joints = engine.Animation.ReadJoints(resource).ToArray();
            uint neck = FindJoint(joints, "neck_01");
            uint head = FindJoint(joints, "head");

            var morphSpan = engine.Animation.ReadMorphTargets(resource).Span;
            string[] morphNames = new string[morphSpan.Length];
            int blinkLeft = -1, blinkRight = -1;
            for (int i = 0; i < morphSpan.Length; i++)
            {
                string name = morphSpan[i].Name;
                morphNames[i] = name;
                if (name == "blink_L") blinkLeft = i;
                else if (name == "blink_R") blinkRight = i;
            }

            LoadedMesh loaded = new(
                path, resource, bytes, idleClip, idleDur, walkClip, walkDur,
                neck, head, FindJoint(joints, "upperarm_l"), FindJoint(joints, "upperarm_r"),
                morphNames, blinkLeft, blinkRight);
            meshes[path] = loaded;
            loadedAssetBytes += bytes;
            return loaded;
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            unavailable = true;
            Console.Error.WriteLine($"ChaosPersonRenderer mesh unavailable ({path}): {ex.Message}");
            return null;
        }
    }

    private float GetFrameStride(string frame, LoadedMesh coatMesh)
    {
        if (frameStrides.TryGetValue(frame, out float cached))
            return cached;

        float measured = MeasureStride(coatMesh.Resource, "Walk");
        frameStrides[frame] = measured;
        return measured;
    }

    private float MeasureStride(RenderResource mesh, string clipName)
    {
        const int samples = 24;
        AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
        int left = Array.FindIndex(joints, j => j.Id == "ball_l");
        int right = Array.FindIndex(joints, j => j.Id == "ball_r");
        if (left < 0 || right < 0) return 1.3f;

        List<float> back = new(samples);
        (Vector3 L, Vector3 R) prev = default;
        for (int i = 0; i <= samples; i++)
        {
            ReadOnlySpan<JointPose> pose = engine.Animation.SampleModelJointPose(
                AnimationModelPoseSampleRequest.OfClip(mesh, clipName, i / (float)samples, new(default, Quaternion.Identity, Vector3.One))).Span;
            (Vector3 L, Vector3 R) cur = (pose[left].Model.Translation, pose[right].Model.Translation);
            if (i > 0)
            {
                float stepZ = cur.L.Y + prev.L.Y < cur.R.Y + prev.R.Y
                    ? prev.L.Z - cur.L.Z
                    : prev.R.Z - cur.R.Z;
                back.Add(stepZ);
            }
            prev = cur;
        }
        back.Sort();
        float stride = back[samples / 2] * samples;
        return stride > 0.2f ? stride : 1.3f;
    }

    private static float[]? BuildMorphWeights(LoadedMesh mesh, string[] requested)
    {
        if (mesh.MorphNames.Length == 0 || requested.Length == 0) return null;
        float[] weights = new float[mesh.MorphNames.Length];
        bool any = false;
        for (int i = 0; i < mesh.MorphNames.Length; i++)
        {
            for (int r = 0; r < requested.Length; r++)
            {
                if (mesh.MorphNames[i] == requested[r])
                {
                    weights[i] = 1f;
                    any = true;
                    break;
                }
            }
        }
        return any ? weights : null;
    }

    private static (uint Index, float Duration) FindClip(ReadOnlySpan<AnimationClipInfo> clips, string name, uint fallback)
    {
        for (int i = 0; i < clips.Length; i++)
            if (clips[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return ((uint)i, clips[i].DurationSeconds);
        return clips.Length > 0 ? (fallback, clips[(int)fallback].DurationSeconds) : (0u, 1f);
    }

    private static uint FindJoint(AnimationJointInfo[] joints, string id)
    {
        for (int i = 0; i < joints.Length; i++)
            if (joints[i].Id.Equals(id, StringComparison.Ordinal)) return (uint)i;
        return uint.MaxValue;
    }

    private static ColorKey QuantizeColor(Color c) => new(
        (int)MathF.Round(c.R * 1000f),
        (int)MathF.Round(c.G * 1000f),
        (int)MathF.Round(c.B * 1000f),
        (int)MathF.Round(c.A * 1000f));

    private static Quaternion Upright(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - yaw);

    private static Transform LaidTransform(Vector3 middle, float yaw, Vector3 scale)
    {
        Vector3 towardFeet = new(MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        return new Transform(
            middle + towardFeet * (BodyLength * 0.5f) + Vector3.UnitY * LieAboveSurface,
            Quaternion.Normalize(Upright(yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI * 0.5f)),
            scale);
    }

    private static void ClearWearerParts(ShownWearer one)
    {
        for (int i = 0; i < one.Parts.Count; i++)
            one.Parts[i].Instance?.Dispose();
        one.Parts.Clear();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        boxes.Published -= Play;
        foreach (ShownWearer one in wearers.Values)
            ClearWearerParts(one);
        wearers.Clear();
        foreach (Appearance look in appearances.Values) look.Dispose();
        appearances.Clear();
        foreach (Material mat in materials.Values) mat.Dispose();
        materials.Clear();
        foreach (RenderResource tex in textures.Values) tex.Dispose();
        textures.Clear();
        foreach (LoadedMesh mesh in meshes.Values) mesh.Resource.Dispose();
        meshes.Clear();
        outdoorShader?.Dispose();
        outdoorShader = null;
    }
}
