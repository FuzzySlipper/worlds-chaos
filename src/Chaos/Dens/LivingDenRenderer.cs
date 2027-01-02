using System.Numerics;
using Chaos.Field;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Dens;

/// <summary>
/// Renders live High Mantles household members on every placed valley den within range,
/// preserving the approved amber-lining handoff, independent crown gaze, weighted hem sway,
/// and rolling 7-lid blink driven directly by <see cref="DenSimulation"/> state.
/// </summary>
internal sealed class LivingDenRenderer : IDisposable
{
    /// <summary>Disjoint presentation ID band above opt-in <see cref="HighMantles"/> studies (91_300).</summary>
    private const ulong FirstId = 92_000UL;
    private const float VisibleRangeMetres = 105f;
    private const float VisibleRangeSq = VisibleRangeMetres * VisibleRangeMetres;

    private readonly IEngineContext engine;
    private readonly OrchardLibrary library;
    private readonly Dictionary<string, RoleAsset> roleAssets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RenderedMember> rendered = new(StringComparer.Ordinal);
    private readonly List<RenderedMember> ordered = [];
    private ulong nextId = FirstId;
    private bool disposed;

    private sealed class RoleAsset(RenderResource mesh, Material cloth, uint crown, uint? hem, uint[] lids, float eyeHeight) : IDisposable
    {
        internal readonly RenderResource Mesh = mesh;
        internal readonly Material Cloth = cloth;
        internal readonly uint Crown = crown;
        internal readonly uint? Hem = hem;
        internal readonly uint[] Lids = lids;
        internal readonly float EyeHeight = eyeHeight;

        public void Dispose() => Cloth.Dispose();
    }

    private sealed class RenderedMember : IDisposable
    {
        internal readonly ulong Id;
        internal readonly RoleAsset Asset;
        internal readonly Appearance Look;
        internal AnimationInstance? Instance;
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[1];
        internal readonly JointOverride[] Pose;
        internal Vector3 RelativeTarget;
        internal float Yaw;
        internal float Opening;
        internal float DefenderClipTime;
        internal int PhaseSlot;
        internal bool Visible;

        internal RenderedMember(ulong id, RoleAsset asset, IEngineContext engine)
        {
            Id = id;
            Asset = asset;
            Pose = new JointOverride[(asset.Hem.HasValue ? 2 : 1) + asset.Lids.Length];
            Look = engine.Animation.CreateAnimatedMeshAppearance(new(asset.Mesh));
            engine.Animation.UpdateAnimatedMeshMaterials(new(Look, new MeshMaterialBinding[] { new(0, asset.Cloth) }));
        }

        public void Dispose()
        {
            Instance?.Dispose();
            Look.Dispose();
        }
    }

    internal LivingDenRenderer(IEngineContext engine)
    {
        this.engine = engine;
        library = new OrchardLibrary(engine);
    }

    /// <summary>Maximum number of appearance facts this renderer can emit for <paramref name="sim"/>.</summary>
    internal static int MaxFactCount(DenSimulation sim)
    {
        int total = 0;
        for (int i = 0; i < sim.Households.Count; i++)
            total += sim.Households[i].Members.Count;
        return total;
    }

    /// <summary>Writes live appearance facts for all visible household members near the viewer (zero per-frame heap allocations once warmed).</summary>
    internal int Write(Span<AppearanceFact> target, ChaosVoxelCountry country, DenSimulation sim, Vector3 viewerLocalEyes, double clockNow)
    {
        if (disposed || target.IsEmpty) return 0;

        for (int i = 0; i < ordered.Count; i++)
            ordered[i].Visible = false;

        int written = 0;
        for (int h = 0; h < sim.Households.Count; h++)
        {
            DenHouseholdState household = sim.Households[h];
            if (household.State == DenAlertState.Abandoned) continue;

            // Coarse distance reject per den before touching members.
            Vector3 mouthLocal = country.LocalFromWorld(household.Den.MouthPoint.X, household.Den.MouthPoint.Y, household.Den.MouthPoint.Z);
            if (Vector3.DistanceSquared(mouthLocal, viewerLocalEyes) > (VisibleRangeMetres + 30f) * (VisibleRangeMetres + 30f))
                continue;

            Vector3 lookWorld = household.HasLookTarget
                ? household.LookTargetWorld
                : new Vector3(
                    (float)(viewerLocalEyes.X + country.OriginX),
                    viewerLocalEyes.Y,
                    (float)(viewerLocalEyes.Z + country.OriginZ));
            Vector3 lookLocal = country.LocalFromWorld(lookWorld.X, lookWorld.Y, lookWorld.Z);

            for (int mIdx = 0; mIdx < household.Members.Count && written < target.Length; mIdx++)
            {
                DenHouseholdState.Member m = household.Members[mIdx];
                if (m.Assignment is DenMemberAssignment.Lost or DenMemberAssignment.Relocating) continue;

                Vector3 footLocal = country.LocalFromWorld(m.WorldPosition.X, m.WorldPosition.Y, m.WorldPosition.Z);
                Vector3 toViewer = viewerLocalEyes - footLocal;
                if (toViewer.LengthSquared() > VisibleRangeSq) continue;

                RenderedMember rm = GetOrCreateMember(m);
                rm.Visible = true;
                rm.PhaseSlot = mIdx;
                rm.Yaw = ComputeFacingYaw(household, m, lookLocal - footLocal);
                rm.RelativeTarget = lookLocal - footLocal;
                rm.Opening = m.Assignment == DenMemberAssignment.WatchingPerch
                    ? household.SignalOpeningAt(m.HomePerchIndex, clockNow)
                    : 0f;

                Vector3 drawPos = footLocal;
                if (!m.IsWatcher)
                {
                    DenDefenderRoleSpec roleSpec = household.Den.Spec.Household.ResolvedCombat.RoleFor(m.Role);
                    float phaseDuration = m.Phase switch
                    {
                        DenDefenderPhase.Tell => (float)roleSpec.TellSeconds,
                        DenDefenderPhase.Striking => (float)roleSpec.StrikeSeconds,
                        DenDefenderPhase.Holding => (float)Math.Max(0.2, roleSpec.HoldSeconds),
                        DenDefenderPhase.Recovering => (float)roleSpec.RecoverSeconds,
                        DenDefenderPhase.Staggered => (float)household.Den.Spec.Household.ResolvedCombat.StaggerSeconds,
                        _ => 1f,
                    };
                    float progress = phaseDuration > 1e-4f ? Math.Clamp((float)m.PhaseElapsed / phaseDuration, 0f, 1f) : 0f;
                    rm.DefenderClipTime = DenDefenderMotion.ClipTimeFor(m.Phase, progress, (float)m.WalkCycle);

                    // Cancel the forward travel baked into the 7-second stride.mjs clip along the defender's
                    // facing axis so live pathing never applies forward displacement twice!
                    float bakedForward = DenDefenderMotion.BakedForwardOffset(roleSpec.BakedClipStride, rm.DefenderClipTime);
                    if (MathF.Abs(bakedForward) > 1e-4f)
                    {
                        drawPos.X -= MathF.Sin(rm.Yaw) * bakedForward;
                        drawPos.Z -= MathF.Cos(rm.Yaw) * bakedForward;
                    }
                }
                else
                {
                    rm.DefenderClipTime = 0f;
                }

                Transform xform = new(drawPos, Quaternion.CreateFromAxisAngle(Vector3.UnitY, rm.Yaw), Vector3.One);
                target[written++] = new AppearanceFact(rm.Id, false, 0, xform, rm.Look, true, RenderLayer.Scene);
            }
        }

        return written;
    }

    /// <summary>Drives amber-lining fan opening, independent crown gaze, weighted hem sway, and rolling 7-lid blinks on visible den figures.</summary>
    internal void Animate(double sampleTime)
    {
        if (disposed) return;

        for (int i = 0; i < ordered.Count; i++)
        {
            RenderedMember rm = ordered[i];
            if (!rm.Visible) continue;

            RoleAsset asset = rm.Asset;
            AnimationInstance actor = rm.Instance ??= engine.Animation.CreateInstance(new(rm.Look, rm.Id));
            float clip = asset.Hem.HasValue ? rm.Opening : rm.DefenderClipTime;
            rm.Layers[0] = new(0, clip, false, 1, false, 0, 0, 0);
            engine.Animation.SetLayers(new(actor, rm.Layers, default));

            // Independent crown gaze & weighted hem sway (identical craft to HighMantles.cs).
            float beat = (float)sampleTime * 1.66f + rm.PhaseSlot * 1.98f;
            Vector3 eye = rm.RelativeTarget;
            float d = MathF.Sqrt(eye.X * eye.X + eye.Z * eye.Z);
            float yaw = MathF.IEEERemainder(MathF.Atan2(eye.X, eye.Z) - rm.Yaw, MathF.Tau);
            yaw *= Math.Clamp((MathF.PI - MathF.Abs(yaw)) / 1.12f, 0f, 1f);
            float nod = MathF.Atan2(asset.EyeHeight - eye.Y, MathF.Max(0.25f, d));
            if (!asset.Hem.HasValue)
            {
                // Counter the forward torso pitch of the gathered coat through the strike so eyes stay on target.
                nod -= 0.18f * Math.Clamp(MathF.Min(clip - 1f, 4.45f - clip), 0f, 1f);
            }
            Quaternion turn = Quaternion.CreateFromYawPitchRoll(
                Math.Clamp(yaw, -1.12f, 1.12f),
                Math.Clamp(nod, asset.Hem.HasValue ? 0.02f : -0.38f, 0.49f),
                (0.054f + 0.19f * rm.Opening) * (rm.PhaseSlot == 1 ? 1f : -1f));
            rm.Pose[0] = JointOverride.LocalRotation(asset.Crown, turn, 1);

            int next = 1;
            if (asset.Hem is uint hem)
            {
                rm.Pose[next++] = JointOverride.LocalRotation(hem, Quaternion.CreateFromYawPitchRoll(
                    0.032f * MathF.Sin(beat), 0.011f * MathF.Cos(beat * 0.78f), 0.012f * MathF.Sin(beat * 0.73f)), 1);
            }

            // Rolling 7-lid blink wave always leaving part of the horizon watched.
            double phase = (sampleTime + rm.PhaseSlot * 2.19) % 7.0;
            for (int lens = 0; lens < asset.Lids.Length; lens++)
            {
                float a = (lens - 3) * 0.473f;
                Vector3 axis = new(MathF.Cos(a), 0, -MathF.Sin(a));
                float shut = MantleWatch.Lid(phase, lens);
                rm.Pose[next + lens] = JointOverride.LocalRotation(asset.Lids[lens],
                    Quaternion.CreateFromAxisAngle(axis, 2.21f * shut), 1);
            }

            engine.Animation.SetPose(new(actor, default, rm.Pose, default));
        }
    }

    private float ComputeFacingYaw(DenHouseholdState household, DenHouseholdState.Member m, Vector3 toTarget)
    {
        if (m.Assignment == DenMemberAssignment.WatchingPerch
            && m.HomePerchIndex >= 0
            && m.HomePerchIndex < household.Den.Perches.Length)
        {
            return household.Den.Perches[m.HomePerchIndex].FacingYaw;
        }
        if (!m.IsWatcher)
            return m.FacingYaw;
        if (m.Assignment == DenMemberAssignment.ReadyAtMouth && toTarget.LengthSquared() > 0.25f)
            return MathF.Atan2(toTarget.X, toTarget.Z);
        return household.Den.FacingOutwardYaw;
    }

    private RenderedMember GetOrCreateMember(DenHouseholdState.Member m)
    {
        if (rendered.TryGetValue(m.Id, out RenderedMember? existing)) return existing;
        RoleAsset asset = GetOrCreateAsset(m.Role);
        RenderedMember created = new(nextId++, asset, engine);
        rendered[m.Id] = created;
        ordered.Add(created);
        return created;
    }

    private RoleAsset GetOrCreateAsset(string role)
    {
        if (roleAssets.TryGetValue(role, out RoleAsset? cached)) return cached;

        string cut = role.ToLowerInvariant() switch
        {
            "sill" or "reed" or "fold" or "tongs" or "crook" or "smother" => role.ToLowerInvariant(),
            _ => "sill",
        };
        string path = "mantles/" + cut;
        RenderResource mesh = library.Model(path);
        ReadOnlySpan<AnimationJointInfo> rig = engine.Animation.ReadJoints(mesh).Span;
        float eyeHeight = cut switch
        {
            "sill" => 3.67f,
            "reed" => 3.99f,
            "fold" => 2.73f,
            "crook" => 2.46f,
            "smother" => 1.78f,
            _ => 1.73f,
        };
        uint? hem = cut is "tongs" or "crook" or "smother" ? null : AnimationJoints.IndexOf(rig, "hem");
        Color white = new(1, 1, 1, 1);
        Material cloth = engine.Graphics.CreateMaterial(new MaterialRequest(white, new(library.Texture(path)), 0.94f,
            white, Vector3.Zero, 0, true)
        {
            Shader = new MaterialShader(library.Shader("mapmaker"), new Vector4(1, 0, 0, 0)) { Skinned = true },
        });
        uint[] lids = new uint[7];
        for (int i = 0; i < lids.Length; i++)
            lids[i] = AnimationJoints.IndexOf(rig, "lid" + i);

        RoleAsset created = new(mesh, cloth, AnimationJoints.IndexOf(rig, "crown"), hem, lids, eyeHeight);
        roleAssets[role] = created;
        return created;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        for (int i = 0; i < ordered.Count; i++) ordered[i].Dispose();
        ordered.Clear();
        rendered.Clear();
        foreach (RoleAsset asset in roleAssets.Values) asset.Dispose();
        roleAssets.Clear();
        library.Dispose();
    }
}
