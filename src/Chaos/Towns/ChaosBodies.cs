using System.Numerics;
using Chaos.World;
using Rusty.Engine;

namespace Chaos.Towns;

/// <summary>Townsfolk animation posture driven purely by Motion Studio clips (no scripted joint animations).</summary>
internal enum PersonMove
{
    Stand,
    Walk,
    Sit,
    Lie,
}

/// <summary>
/// Renders parahuman townsfolk with Asset Studio outfits and Motion Studio clip packs from <c>content/people/</c>:
/// near/far LOD switching (18 m / 16 m), stride-matched walking so feet never slide, bench sitting, lying down when
/// sleeping or knocked down, smooth head/neck turning only while being talked to, and staggered one-file-at-a-time
/// preloading so approaching a populated town never stalls for seconds opening 20 GLB assets on one frame.
/// </summary>
internal sealed class ChaosBodies : IDisposable
{
    private const float BlendSeconds = 0.25f;
    private const float SlowestWalk = 0.10f;
    private const float FastestWalk = 4.0f;
    private const float FarEnterMetres = 18.0f;
    private const float FarLeaveMetres = 16.0f;
    private const float MaxNeckRadians = 1.15f;
    private const float BodyLength = 1.7f;
    private const float SeatClipHeight = 0.48f;
    private const float LieAboveSurface = 0.11f;

    private readonly record struct BodyFiles(string Near, string Far, string Motions);
    private readonly record struct PlayedClip(uint Clip, float Duration, float Stride);
    private sealed record Level(RenderResource Mesh, Appearance Look, PlayedClip[] Clips, uint Neck, uint Head);

    private sealed class KindSlot
    {
        internal Level? Far { get; set; }
        internal Level? Near { get; set; }
    }

    private readonly record struct PreloadItem(string BodyKind, bool IsPack, bool IsNear);

    private static readonly Dictionary<string, BodyFiles> BodyTable = new(StringComparer.Ordinal)
    {
        ["guard"] = new("people/guard.glb", "people/guard-far.glb", "people/tall-man-motions.glb"),
        ["man"] = new("people/man.glb", "people/man-far.glb", "people/tall-man-motions.glb"),
        ["farmhand"] = new("people/farmhand.glb", "people/farmhand-far.glb", "people/tall-man-motions.glb"),
        ["keeper"] = new("people/keeper.glb", "people/keeper-far.glb", "people/short-man-motions.glb"),
        ["woman"] = new("people/woman.glb", "people/woman-far.glb", "people/short-woman-motions.glb"),
        ["grandmother"] = new("people/grandmother.glb", "people/grandmother-far.glb", "people/short-woman-motions.glb"),
        ["maid"] = new("people/maid.glb", "people/maid-far.glb", "people/tall-woman-motions.glb"),
        ["weaver"] = new("people/weaver.glb", "people/weaver-far.glb", "people/tall-woman-motions.glb"),
    };

    private static readonly string[] ClipNames = ["Standing-Idle", "Walk", "Sit", "Lie"];

    private sealed class ShownPerson(string bodyKind, ulong factId)
    {
        internal readonly double[] Phase = new double[ClipNames.Length];
        internal readonly float[] Weight = new float[ClipNames.Length];
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[ClipNames.Length];
        internal readonly JointOverride[] HeadPose = new JointOverride[2];
        internal string BodyKind => bodyKind;
        internal ulong FactId => factId;
        internal Level? Level { get; set; }
        internal AnimationInstance? Instance { get; set; }
        internal Vector3 Feet { get; set; }
        internal PersonMove Move { get; set; }
        internal double Time { get; set; }
        internal float NeckYaw { get; set; }
        internal float ToldNeckYaw { get; set; }
        internal bool ActiveThisFrame { get; set; }
    }

    private readonly IEngineContext engine;
    private readonly BoxWorld boxes;
    private readonly Dictionary<string, KindSlot> kinds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RenderResource> clipPacks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> packWalkStrides = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, ShownPerson> shown = [];
    private readonly List<ulong> staleBuffer = [];
    private readonly PreloadItem[] preloadPlan;
    private int preloadCursor;
    private bool openedThisFrame;
    private bool unavailable;
    private bool disposed;

    internal ChaosBodies(IEngineContext engine, BoxWorld boxes)
    {
        this.engine = engine;
        this.boxes = boxes;
        boxes.Published += Play;

        // Preload order: 4 shared motion packs first, then 8 tiny -far.glb meshes, then 8 near .glb meshes.
        List<PreloadItem> plan = [];
        HashSet<string> seenPacks = new(StringComparer.Ordinal);
        foreach ((string key, BodyFiles files) in BodyTable)
            if (seenPacks.Add(files.Motions))
                plan.Add(new PreloadItem(key, IsPack: true, IsNear: false));
        foreach (string key in BodyTable.Keys)
            plan.Add(new PreloadItem(key, IsPack: false, IsNear: false));
        foreach (string key in BodyTable.Keys)
            plan.Add(new PreloadItem(key, IsPack: false, IsNear: true));
        preloadPlan = [.. plan];
    }

    /// <summary>Camera / viewer scene position used for near/far parahuman LOD hysteresis.</summary>
    internal Vector3 SeenFrom { get; set; }

    /// <summary>True once all 4 motion packs and 16 near/far parahuman meshes have been opened.</summary>
    internal bool IsPreloadComplete => unavailable || preloadCursor >= preloadPlan.Length;

    /// <summary>
    /// Opens at most ONE single GLB asset (motion pack, far LOD, or near LOD) so approaching Winter Porte
    /// spreads the 20 parahuman assets smoothly across dozens of frames with zero multi-second stall.
    /// </summary>
    internal bool PreloadOne()
    {
        if (disposed || unavailable || preloadCursor >= preloadPlan.Length) return false;
        while (preloadCursor < preloadPlan.Length)
        {
            PreloadItem item = preloadPlan[preloadCursor++];
            if (!BodyTable.TryGetValue(item.BodyKind, out BodyFiles files)) continue;
            if (item.IsPack)
            {
                if (clipPacks.ContainsKey(files.Motions)) continue;
                TryOpenPack(files.Motions);
                return true;
            }
            KindSlot slot = GetOrCreateSlot(item.BodyKind);
            if (item.IsNear)
            {
                if (slot.Near is not null) continue;
                TryEnsureLevel(item.BodyKind, slot, needNear: true);
                return true;
            }
            else
            {
                if (slot.Far is not null) continue;
                TryEnsureLevel(item.BodyKind, slot, needNear: false);
                return true;
            }
        }
        return false;
    }

    /// <summary>Shifts cached previous-frame positions when <c>SceneOrigin</c> rebases so stride tracking never sees a 64 m jump.</summary>
    internal void ShiftOrigin(Vector3 delta)
    {
        foreach (ShownPerson one in shown.Values)
            one.Feet += delta;
        SeenFrom += delta;
    }

    /// <summary>Resets the per-frame synchronous load cap (call once at the start of each Draw pass).</summary>
    internal void BeginFrame() => openedThisFrame = false;

    /// <summary>
    /// Draws a parahuman body into <see cref="BoxWorld"/> for the current frame.
    /// Returns <c>false</c> only if the body assets are unavailable in this runtime (headless tests without GLBs).
    /// When preloading is still in progress after a sudden teleport, opens at most one missing asset per frame
    /// and uses the Far LOD as an interim stand-in if Near is still loading, preventing multi-second hitches.
    /// </summary>
    internal bool Show(ulong id, string bodyKind, PersonMove move, Vector3 at, float yaw, double now, float? looks = null)
    {
        if (disposed || unavailable) return false;
        if (!BodyTable.ContainsKey(bodyKind)) return false;

        if (!shown.TryGetValue(id, out ShownPerson? one) || one.BodyKind != bodyKind)
        {
            one?.Instance?.Dispose();
            one = new ShownPerson(bodyKind, boxes.IdOf(id)) { Feet = at, Time = now, Move = move };
            for (int i = 0; i < ClipNames.Length; i++) one.Phase[i] = (id * 0.37) % 1.0;
            one.Weight[(int)move] = 1f;
            shown[id] = one;
        }

        KindSlot slot = GetOrCreateSlot(bodyKind);
        float threshold = one.Level == slot.Far ? FarLeaveMetres : FarEnterMetres;
        bool wantNear = Vector3.DistanceSquared(at, SeenFrom) <= threshold * threshold;

        Level? level = wantNear ? slot.Near : slot.Far;
        if (level is null && !openedThisFrame)
        {
            openedThisFrame = true;
            level = TryEnsureLevel(bodyKind, slot, needNear: wantNear);
            if (unavailable) return false;
        }
        // If Near is still streaming in after a sudden jump, fall back to Far seamlessly for a frame or two.
        level ??= wantNear ? slot.Far : slot.Near;
        if (level is null)
            return true; // Still streaming one-per-frame; omit box placeholder so they appear smoothly once ready.

        float dt = MathF.Max(0f, (float)(now - one.Time));
        float dist = Vector2.Distance(new(at.X, at.Z), new(one.Feet.X, one.Feet.Z));
        if (dt > 0f || move != one.Move)
        {
            one.Move = move;
            PersonMove effective = move;
            if (dt > 0f && move == PersonMove.Stand && dist / dt is > SlowestWalk and < FastestWalk)
                effective = PersonMove.Walk;

            bool snap = dt <= 0f || effective == PersonMove.Lie || one.Weight[(int)PersonMove.Lie] > 0f;
            for (int i = 0; i < ClipNames.Length; i++)
            {
                PlayedClip clip = level.Clips[i];
                double advance = clip.Stride > 0f
                    ? (dist < FastestWalk * dt ? dist / clip.Stride : 0.0)
                    : (clip.Duration > 0f ? dt / clip.Duration : 0.0);
                one.Phase[i] = (one.Phase[i] + advance) % 1.0;
                float target = i == (int)effective ? 1f : 0f;
                one.Weight[i] = snap
                    ? target
                    : one.Weight[i] + Math.Clamp(target - one.Weight[i], -dt / BlendSeconds, dt / BlendSeconds);
            }
            one.Feet = at;
            one.Time = now;
        }

        float aside = looks is float lookYaw ? MathF.IEEERemainder(lookYaw - yaw, MathF.Tau) : 0f;
        one.NeckYaw = Math.Clamp(aside, -MaxNeckRadians, MaxNeckRadians);
        yaw += aside - one.NeckYaw;

        ApplyLevel(one, level);
        Transform pose = move switch
        {
            PersonMove.Lie => LaidTransform(at, yaw),
            PersonMove.Sit => new Transform(at - Vector3.UnitY * SeatClipHeight, Upright(yaw), Vector3.One),
            _ => new Transform(at, Upright(yaw), Vector3.One),
        };
        boxes.Draw(id, level.Look, pose);
        return true;
    }

    private static void ApplyLevel(ShownPerson one, Level wanted)
    {
        one.ActiveThisFrame = true;
        if (wanted == one.Level) return;
        one.Instance?.Dispose();
        one.Instance = null;
        one.Level = wanted;
        one.ToldNeckYaw = 0f;
    }

    private KindSlot GetOrCreateSlot(string bodyKind)
    {
        if (!kinds.TryGetValue(bodyKind, out KindSlot? slot))
        {
            slot = new KindSlot();
            kinds[bodyKind] = slot;
        }
        return slot;
    }

    private Level? TryEnsureLevel(string bodyKind, KindSlot slot, bool needNear)
    {
        if (unavailable || !BodyTable.TryGetValue(bodyKind, out BodyFiles files)) return null;
        Level? existing = needNear ? slot.Near : slot.Far;
        if (existing is not null) return existing;
        try
        {
            RenderResource? pack = TryOpenPack(files.Motions);
            if (pack is null) return null;
            Level opened = OpenLevel(needNear ? files.Near : files.Far, files.Motions, pack);
            if (needNear) slot.Near = opened;
            else slot.Far = opened;
            return opened;
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            unavailable = true;
            Console.Error.WriteLine($"ChaosBodies unavailable ({bodyKind}): {ex.Message}");
            return null;
        }
    }

    private RenderResource? TryOpenPack(string path)
    {
        if (clipPacks.TryGetValue(path, out RenderResource? pack)) return pack;
        try
        {
            using ContentReference content = engine.Content.OpenReference(new(path));
            pack = engine.Animation.OpenAnimationClipPackFromContent(new(content));
            clipPacks[path] = pack;
            return pack;
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            unavailable = true;
            Console.Error.WriteLine($"ChaosBodies motion pack unavailable ({path}): {ex.Message}");
            return null;
        }
    }

    private Level OpenLevel(string modelPath, string motionPackPath, RenderResource pack)
    {
        using ContentReference content = engine.Content.OpenReference(new(modelPath));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(content) { Deferred = true });
        engine.Animation.AssociateAnimationClipPack(new(mesh, pack, "content/people/LICENSES.md", "MIT"));
        ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(mesh).Span;
        PlayedClip[] played = new PlayedClip[ClipNames.Length];
        for (int i = 0; i < ClipNames.Length; i++)
        {
            uint clipIdx = FindClip(clips, ClipNames[i]);
            float duration = clips[(int)clipIdx].DurationSeconds;
            float stride = 0f;
            if (i == (int)PersonMove.Walk)
            {
                if (!packWalkStrides.TryGetValue(motionPackPath, out stride))
                {
                    stride = MeasureStride(mesh, ClipNames[i]);
                    packWalkStrides[motionPackPath] = stride;
                }
            }
            played[i] = new PlayedClip(clipIdx, duration, stride);
        }
        AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
        uint neck = FindJoint(joints, "neck_01");
        uint head = FindJoint(joints, "head");
        Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));
        return new Level(mesh, look, played, neck, head);
    }

    private static uint FindClip(ReadOnlySpan<AnimationClipInfo> clips, string name)
    {
        for (int i = 0; i < clips.Length; i++)
            if (clips[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return (uint)i;
        throw new InvalidOperationException($"Motion clip '{name}' missing from parahuman pack.");
    }

    private static uint FindJoint(AnimationJointInfo[] joints, string id)
    {
        for (int i = 0; i < joints.Length; i++)
            if (joints[i].Id.Equals(id, StringComparison.Ordinal)) return (uint)i;
        return uint.MaxValue;
    }

    private float MeasureStride(RenderResource mesh, string clip)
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
                AnimationModelPoseSampleRequest.OfClip(mesh, clip, i / (float)samples, new(default, Quaternion.Identity, Vector3.One))).Span;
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

    // Parahuman models look along +Z while Rusty Worlds yaw=0 looks along -Z.
    private static Quaternion Upright(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - yaw);

    private static Transform LaidTransform(Vector3 middle, float yaw)
    {
        Vector3 towardFeet = new(MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        return new Transform(
            middle + towardFeet * (BodyLength * 0.5f) + Vector3.UnitY * LieAboveSurface,
            Quaternion.Normalize(Upright(yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI * 0.5f)),
            Vector3.One);
    }

    private void Play()
    {
        if (disposed || shown.Count == 0) return;
        staleBuffer.Clear();
        foreach ((ulong id, ShownPerson one) in shown)
        {
            if (!one.ActiveThisFrame)
            {
                one.Instance?.Dispose();
                staleBuffer.Add(id);
                continue;
            }
            one.ActiveThisFrame = false;
            Level? level = one.Level;
            if (level is null) continue;
            one.Instance ??= engine.Animation.CreateInstance(new(level.Look, one.FactId));
            float accum = 0f;
            int layerCount = 0;
            for (int i = 0; i < ClipNames.Length; i++)
            {
                if (one.Weight[i] <= 0f) continue;
                accum += one.Weight[i];
                one.Layers[layerCount++] = new AnimationClipLayer(
                    level.Clips[i].Clip,
                    Time: (float)one.Phase[i],
                    Normalized: true,
                    Weight: one.Weight[i] / accum,
                    Additive: false,
                    ReferenceTime: 0f,
                    JointWeightsStart: 0,
                    JointWeightsLen: 0);
            }
            if (layerCount > 0)
                engine.Animation.SetLayers(new(one.Instance, one.Layers.AsMemory(0, layerCount), default));

            if (one.NeckYaw != one.ToldNeckYaw && level.Neck != uint.MaxValue && level.Head != uint.MaxValue)
            {
                one.HeadPose[0] = HeadTurn(level.Neck, one.NeckYaw * 0.4f);
                one.HeadPose[1] = HeadTurn(level.Head, one.NeckYaw * 0.6f);
                engine.Animation.SetPose(new(one.Instance, ReadOnlyMemory<TwoBoneIk>.Empty, one.HeadPose, ReadOnlyMemory<JointTwist>.Empty));
                one.ToldNeckYaw = one.NeckYaw;
            }
        }
        for (int i = 0; i < staleBuffer.Count; i++) shown.Remove(staleBuffer[i]);
    }

    private static JointOverride HeadTurn(uint joint, float radians) => new(
        joint, PoseSpace.Model, Additive: true, OverrideRotation: true,
        Rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitY, -radians),
        OverrideTranslation: false, Translation: default, OverrideScale: false, Scale: 1f, Weight: 1f);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        boxes.Published -= Play;
        foreach (ShownPerson one in shown.Values) one.Instance?.Dispose();
        shown.Clear();
        foreach (KindSlot slot in kinds.Values)
        {
            slot.Near?.Look.Dispose();
            slot.Near?.Mesh.Dispose();
            slot.Far?.Look.Dispose();
            slot.Far?.Mesh.Dispose();
        }
        kinds.Clear();
        foreach (RenderResource pack in clipPacks.Values) pack.Dispose();
        clipPacks.Clear();
    }
}
