using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;

namespace Chaos.Range;

/// <summary>What the held weapon's clips should show now: the clip at rest, how far it is raised to its sights and into
/// guard, and the action over them.</summary>
internal readonly record struct ClipView(string Rest, string? Aim, float Aiming, string? Guard, float Guarding, ClipAction? Action);

/// <summary>One action's clip at its own time. <paramref name="Raised"/> is the same action from the sights.
/// <paramref name="Share"/> is how far the action itself has hold of the arms.</summary>
internal readonly record struct ClipAction(string Clip, float Time, string? Raised = null, float Share = 1, float Fade = .1f, bool Loops = false);

/// <summary>
/// Chaos's gloves on the shared first-person rig (<c>fp-view-68</c>), playing clips (see
/// <c>authoring/tools/arms/clips.py</c>). The clips hold the weapon too: <see cref="Play"/> says where its model goes.
/// </summary>
internal sealed class ClipArms : IDisposable
{
    private static readonly Quaternion Ahead = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
    private static readonly Transform Unplaced = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    private readonly IEngineContext engine;
    private readonly RenderResource model;
    private readonly Appearance look;
    private readonly ulong id;
    private readonly Dictionary<string, (uint Index, float Length)> clips = [];
    private readonly Dictionary<string, Transform> seats = [];
    private readonly AnimationJointWeight[][] arms;
    private readonly uint weaponJoint;
    private readonly Chain[] chains;
    private readonly AnimationLayerSet layers = new();
    private readonly List<(string Clip, float Time, float Weight)> laid = [];
    private readonly Dictionary<string, Hold> still = [];
    private readonly JointOverride[] joined = new JointOverride[8];
    private AnimationInstance? instance;
    private double? last;
    private string? rest;
    private (string Clip, string? Raised, float Time, float Weight)? playing, leaving;
    private float blend = 1, fade;

    internal ClipArms(IEngineContext engine, ulong id, JsonElement about, IReadOnlyList<Material> finishes)
    {
        (this.engine, this.id) = (engine, id);
        using (ContentReference source = engine.Content.OpenReference(new("atelier/arms/arms.glb")))
            model = engine.Animation.OpenAnimatedMeshFromContent(new(source));
        look = engine.Animation.CreateAnimatedMeshAppearance(new(model));
        engine.Animation.UpdateAnimatedMeshMaterials(new(look, finishes.Select((finish, i) => new MeshMaterialBinding((uint)i, finish)).ToArray()));
        JsonElement lengths = about.GetProperty("clips");
        uint index = 0;
        foreach (AnimationClipInfo clip in engine.Animation.ReadClips(model).Span)
            clips[clip.Id] = (index++, lengths.GetProperty(clip.Id).GetProperty("length").GetSingle());
        foreach (JsonProperty weapon in about.GetProperty("weapons").EnumerateObject())
        {
            float[] at = Numbers(weapon.Value, "at"), turn = Numbers(weapon.Value, "turn");
            seats[weapon.Name] = new(new(at[0], at[1], at[2]), new(turn[0], turn[1], turn[2], turn[3]), Vector3.One);
        }
        ReadOnlySpan<AnimationJointInfo> joints = engine.Animation.ReadJoints(model).Span;
        weaponJoint = AnimationJoints.IndexOf(joints, Ue5FirstPersonRig.RightWeapon);
        arms = [Below(joints, "clavicle_l"), Below(joints, "clavicle_r")];
        JointPose[] atRest = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(model, "", 0, Unplaced)).ToArray();
        chains = [Chain.Of(joints, atRest, "l"), Chain.Of(joints, atRest, "r")];
    }

    /// <summary>The drawn arms, for light in the gloves. Null until they have been drawn.</summary>
    internal AnimationInstance? Instance => instance;

    /// <summary>
    /// Lays this update's clips and returns where the weapon's model goes (view space), or null for hands without one.
    /// <paramref name="left"/> and <paramref name="right"/> cast with one arm beside the weapon, <paramref name="raised"/>
    /// over where the whole assembly is drawn.
    /// </summary>
    internal Transform? Play(in ClipView view, string? weapon, double now, in ClipAction? left = null, in ClipAction? right = null, float raised = 0)
    {
        float seconds = last is { } before ? Math.Clamp((float)(now - before), 0, .1f) : 0;
        last = now;
        if (instance is null)
        {
            instance = engine.Animation.CreateInstance(new(look, id));
            engine.Animation.SetPlayback(new(instance, AnimationPlaybackKind.Play, view.Rest, AnimationLoopMode.Repeat, 1, 1, true, 0, true, 0));
        }
        if (rest is null || Family(rest) != Family(view.Rest)) Forget();
        else if (rest != view.Rest && playing is null) (leaving, blend, fade) = ((rest, null, 0, 1), 0, .16f);
        rest = view.Rest;

        // An action whose own start is where the arms already are needs no blend into it or out of it.
        float apart = view.Action?.Raised is null ? MathF.Max(view.Aiming, view.Guarding) : view.Guarding;
        Advance(view.Action, seconds, apart);

        layers.Clear();
        laid.Clear();
        Lay(view.Rest, 0, 1);
        if (view.Aim is { } aim) Lay(aim, 0, view.Aiming);
        if (view.Guard is { } guard) Lay(guard, 0, view.Guarding);
        float leave = playing is null ? 1 - Ease(blend) : 1;
        if (leaving is { } old) LayAction(old, old.Weight * leave, view.Aiming);
        if (playing is { } doing) LayAction(doing, doing.Weight, view.Aiming);
        if (left is { } l) Lay(l.Clip, l.Time, l.Share, arms[0]);
        if (right is { } r) Lay(r.Clip, r.Time, r.Share, arms[1]);
        engine.Animation.SetLayers(layers.ToRequest(instance));

        Hold all = Blended();
        Arm[] drawn = [all.Left.Under(all.Weapon), all.Right.Under(all.Weapon)];
        if (left is { } lc) drawn[0] = Mix(drawn[0], Sample(lc.Clip, lc.Time, raised).Left, lc.Share, chains[0]);
        if (right is { } rc) drawn[1] = Mix(drawn[1], Sample(rc.Clip, rc.Time, raised).Right, rc.Share, chains[1]);
        for (int i = 0; i < 2; i++) chains[i].Pose(joined.AsSpan(4 * i), drawn[i]);
        engine.Animation.SetPose(new(instance, default, joined));

        if (weapon is null || !seats.TryGetValue(weapon, out Transform seat)) return null;
        Transform held = Under(all.Weapon, seat);
        return new(Vector3.Transform(held.Translation, Ahead), Quaternion.Normalize(Ahead * held.Rotation), Vector3.One);
    }

    /// <summary>The arms' fact, moved as a whole from where the clips hold them (view space).</summary>
    internal AppearanceFact Fact(Transform moved) =>
        new(id, false, 0, moved with { Rotation = Quaternion.Normalize(moved.Rotation * Ahead) }, look, true, RenderLayer.Viewmodel, ShadowCasting.None);

    /// <summary>The arms are not in this update's scene.</summary>
    internal void Hidden()
    {
        last = null;
        instance?.Dispose();
        instance = null;
        rest = null;
        Forget();
    }

    internal static Transform Under(Transform parent, Transform child) => new(
        parent.Translation + Vector3.Transform(child.Translation, parent.Rotation), Quaternion.Normalize(parent.Rotation * child.Rotation), Vector3.One);

    /// <summary>The move that takes one placement to another.</summary>
    internal static Transform Between(Transform from, Transform to)
    {
        Quaternion turn = Quaternion.Normalize(to.Rotation * Quaternion.Conjugate(from.Rotation));
        return new(to.Translation - Vector3.Transform(from.Translation, turn), turn, Vector3.One);
    }

    private void Advance(in ClipAction? action, float seconds, float apart)
    {
        if (action is not { } next)
        {
            if (playing is { } last)
            {
                // Played out, it ended where the arms rest. Cut short, it lets go from where it was.
                bool ended = last.Time >= clips[last.Clip].Length - .05f || last.Weight < .01f;
                leaving = ended ? null : last;
                (playing, blend, fade) = (null, ended ? 1 : 0, .2f);
            }
        }
        else if (playing is not { } now || now.Clip != next.Clip || (next.Time < now.Time - .001f && !next.Loops))
        {
            leaving = playing ?? (leaving is { } going ? going with { Weight = going.Weight * (1 - Ease(blend)) } : null);
            // What it starts from is either its own first frame or something it has to come out of.
            blend = leaving is null && apart <= 0 ? 1 : 0;
            fade = next.Fade;
        }
        blend = fade <= 0 ? 1 : MathF.Min(1, blend + seconds / fade);
        if (blend >= 1) leaving = null;
        if (action is { } at)
        {
            float length = clips[at.Clip].Length;
            float out_ = at.Loops ? 0 : apart * Ease(Math.Clamp((at.Time - length + .15f) / .15f, 0, 1));
            playing = (at.Clip, at.Raised, at.Time, at.Share * Ease(blend) * (1 - out_));
        }
    }

    private void LayAction((string Clip, string? Raised, float Time, float Weight) action, float weight, float aiming)
    {
        Lay(action.Clip, action.Time, weight);
        if (action.Raised is { } raised) Lay(raised, action.Time, weight * aiming);
    }

    private void Lay(string clip, float time, float weight, ReadOnlySpan<AnimationJointWeight> joints = default)
    {
        if (weight <= .0005f) return;
        (uint index, float length) = clips[clip];
        time = Math.Clamp(time, 0, length);
        layers.Override(index, time, MathF.Min(1, weight), joints, normalized: false);
        if (joints.IsEmpty) laid.Add((clip, time, MathF.Min(1, weight)));
    }

    // Blending clips joint by joint swings each hand about its own shoulder and the weapon about the eye, so between two
    // poses the hands come off the weapon. Blend each arm as the weapon sees it instead: then whatever holds in both
    // clips holds all the way between them.
    private Hold Blended()
    {
        Hold all = default;
        for (int i = 0; i < laid.Count; i++)
        {
            var (clip, time, weight) = laid[i];
            if (i == 0) { all = Against(Sample(clip, time)); continue; }
            Hold next = Against(Sample(clip, time));
            all = new(Mix(all.Weapon, next.Weapon, weight), Mix(all.Left, next.Left, weight, chains[0]), Mix(all.Right, next.Right, weight, chains[1]));
        }
        return all;
    }

    private static Hold Against(Hold pose)
    {
        Quaternion back = Quaternion.Conjugate(pose.Weapon.Rotation);
        Transform inverse = new(-Vector3.Transform(pose.Weapon.Translation, back), back, Vector3.One);
        return new(pose.Weapon, pose.Left.Under(inverse), pose.Right.Under(inverse));
    }

    private Hold Sample(string clip, float time, float raised = 0)
    {
        if (time == 0 && raised == 0 && still.TryGetValue(clip, out Hold known)) return known;
        ReadOnlySpan<JointPose> joints = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(model, clip, time, Unplaced, normalized: false)).Span;
        Transform up = new(Vector3.UnitY * raised, Quaternion.Identity, Vector3.One);
        Hold pose = new(joints[(int)weaponJoint].Model, chains[0].Read(joints).Under(up), chains[1].Read(joints).Under(up));
        if (time == 0 && raised == 0) still[clip] = pose;
        return pose;
    }

    private static Transform Mix(Transform a, Transform b, float t) =>
        new(Vector3.Lerp(a.Translation, b.Translation, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.One);

    private static Arm Mix(Arm a, Arm b, float t, Chain chain)
    {
        // The hand leads. The bones keep their lengths, so the elbow and shoulder follow from it.
        Transform hand = Mix(a.Hand, b.Hand, t);
        Quaternion lower = Quaternion.Slerp(a.Lower.Rotation, b.Lower.Rotation, t), upper = Quaternion.Slerp(a.Upper.Rotation, b.Upper.Rotation, t);
        Vector3 elbow = hand.Translation - Vector3.Transform(chain.Forearm, lower);
        return new(new(elbow - Vector3.Transform(chain.UpperArm, upper), upper, Vector3.One), new(elbow, lower, Vector3.One), hand);
    }

    private readonly record struct Hold(Transform Weapon, Arm Left, Arm Right);

    private readonly record struct Arm(Transform Upper, Transform Lower, Transform Hand)
    {
        internal Arm Under(Transform parent) => new(ClipArms.Under(parent, Upper), ClipArms.Under(parent, Lower), ClipArms.Under(parent, Hand));
    }

    /// <summary>One arm's joints, its bones in their own joints' space, and how the sleeve folds at the elbow.</summary>
    private sealed record Chain(uint Upper, uint Lower, uint Fold, uint Hand, Vector3 UpperArm, Vector3 Forearm, Quaternion Straight)
    {
        internal static Chain Of(ReadOnlySpan<AnimationJointInfo> joints, JointPose[] rest, string side)
        {
            uint upper = AnimationJoints.IndexOf(joints, $"upperarm_{side}"), lower = AnimationJoints.IndexOf(joints, $"lowerarm_{side}"), hand = AnimationJoints.IndexOf(joints, $"hand_{side}");
            Transform u = rest[upper].Model, l = rest[lower].Model, h = rest[hand].Model;
            return new(upper, lower, AnimationJoints.IndexOf(joints, $"lowerarm_twist_02_{side}"), hand,
                Vector3.Transform(l.Translation - u.Translation, Quaternion.Conjugate(u.Rotation)),
                Vector3.Transform(h.Translation - l.Translation, Quaternion.Conjugate(l.Rotation)),
                Quaternion.Conjugate(u.Rotation) * l.Rotation);
        }

        internal Arm Read(ReadOnlySpan<JointPose> joints) => new(joints[(int)Upper].Model, joints[(int)Lower].Model, joints[(int)Hand].Model);

        internal void Pose(Span<JointOverride> to, Arm arm)
        {
            to[0] = JointOverride.Place(Upper, PoseSpace.Model, arm.Upper.Translation, arm.Upper.Rotation);
            to[1] = JointOverride.Place(Lower, PoseSpace.Model, arm.Lower.Translation, arm.Lower.Rotation);
            to[2] = JointOverride.Place(Fold, PoseSpace.Model, arm.Lower.Translation, Quaternion.Slerp(arm.Lower.Rotation, arm.Upper.Rotation * Straight, .5f));
            to[3] = JointOverride.Place(Hand, PoseSpace.Model, arm.Hand.Translation, arm.Hand.Rotation);
        }
    }

    private void Forget() => (playing, leaving, blend) = (null, null, 1);

    private static float Ease(float t) => t * t * (3 - 2 * t);
    private static string Family(string clip) => clip[..clip.IndexOf('_')];

    private static float[] Numbers(JsonElement of, string name) => [.. of.GetProperty(name).EnumerateArray().Select(v => v.GetSingle())];

    // The Engine doesn't list parents before their children, so look upward from each joint.
    private static AnimationJointWeight[] Below(ReadOnlySpan<AnimationJointInfo> joints, string from)
    {
        uint top = AnimationJoints.IndexOf(joints, from);
        List<AnimationJointWeight> below = [];
        for (uint i = 0; i < joints.Length; i++)
        {
            uint at = i;
            while (at != top && at < joints.Length) at = joints[(int)at].Parent;
            if (at == top) below.Add(new(i, 1));
        }
        return [.. below];
    }

    public void Dispose()
    {
        instance?.Dispose();
        look.Dispose();
        model.Dispose();
    }
}
