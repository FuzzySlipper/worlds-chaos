using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Field;

// Visual encounter study. Crossing the slope is ordinary traffic. Stay
// in the mouth of the pass and the first watcher gives one silent call.
// A retreat before the call is enough to cancel it.
internal sealed class MantleWatch
{
    private double? entered, called;

    internal double? Observe(double now, float across, float ahead)
    {
        bool near = MathF.Abs(across) < 2.75f && ahead is >= -2 and <= 13;
        if (called is { } start)
        {
            if (now - start < 6) return now - start;
            // Leave room to back off without repeatedly sounding the alarm.
            if (MathF.Abs(across) > 7 || ahead > 16 || ahead < -5) called = null;
            return null;
        }
        if (!near) entered = null;
        else if (now - (entered ??= now) >= 1.6)
        {
            entered = null;
            called = now;
            return 0;
        }
        return null;
    }

    private static float Ease(float t)
    {
        float v = Math.Clamp(t, 0, 1);
        return v * v * (3 - 2 * v);
    }

    internal static float Lid(double phase, int lens) =>
        Ease(1 - MathF.Abs((float)phase - 1.35f - lens * .126f) / .28f);

    internal static float Opening(double elapsed, int post)
    {
        float t = (float)elapsed - post * 1.38f;
        return Ease(t / .55f) - Ease((t - 1.84f) / .91f);
    }
}

// Independent of the human wardrobe. The lead, the answering post and
// the shorter listener have different cuts and their own jointed stays.
internal sealed class HighMantles : IDisposable
{
    private const ulong FirstId = 91_300;
    private readonly OrchardLibrary library;
    private readonly IEngineContext engine;
    private readonly List<Watcher> posts = [];
    private readonly MantleWatch watch = new();
    private readonly string view;
    private double? startTime;

    private sealed class Watcher(Vector3 foot, float yaw, Appearance look, Material cloth, uint crown, uint hem, uint[] lids)
    {
        internal readonly Vector3 Foot = foot;
        internal readonly float Yaw = yaw;
        internal readonly Appearance Look = look;
        internal readonly Material Cloth = cloth;
        internal readonly uint Crown = crown, Hem = hem;
        internal AnimationInstance? Instance;
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[1];
        internal readonly uint[] Lids = lids;
        internal readonly JointOverride[] Pose = new JointOverride[2 + lids.Length];
        internal Vector3 RelativeEye;
        internal bool Visible;
    }

    internal static (double X, double Z, float Distance, float Pitch) Setting(string view) => view switch
    {
        "lone" => (-1053.94, -1988.94, 12, 17),
        "grass" => (-447.94, -2338.94, 15, 12),
        "steppe" => (267.06, -2180.94, 15, 10),
        "dune" => (-1053.94, -1988.94, 16, 15),
        "close" or "relay" => (-918.94, -2455.94, 11, 18),
        "sill" or "reed" or "fold" or "line" => (-918.94, -2455.94, 5.3f, 32),
        _ => (-918.94, -2455.94, 23, 11)
    };

    internal HighMantles(IEngineContext engine, ChaosVoxelCountry country, string view)
    {
        this.engine = engine;
        this.view = view;
        library = new(engine);
        var (x, z, _, _) = Setting(view);
        try
        {
            bool line = view == "line";
            if (view == "lone") Add("sill", 0, 0, 0);
            else if (view is "sill" or "reed" or "fold") Add(view, 0, 0, 0);
            else
            {
                Add("sill", 0, 0, 0);
                Add("reed", line ? -2.25 : -4.3, line ? .3 : 1.32, -.26f);
                Add("fold", line ? 2.16 : 6.84, line ? -.2 : -.85, .34f);
            }
        }
        catch
        {
            Dispose();
            throw;
        }

        void Add(string cut, double dx, double dz, float turn)
        {
            // Find a little shelf under all three toes. Never cut a flat pad
            // into the slope for a visitor. Each pose is rooted once on entry.
            float heading = MathF.PI + turn;
            var foot = Perch(country, x + dx, z + dz, heading);
            string path = "mantles/" + cut;
            var mesh = library.Model(path);
            var rig = engine.Animation.ReadJoints(mesh).Span;
            var white = new Color(1, 1, 1, 1);
            var cloth = engine.Graphics.CreateMaterial(new MaterialRequest(white, new(library.Texture(path)), .94f,
                white, Vector3.Zero, 0, true)
            {
                Shader = new MaterialShader(library.Shader("mapmaker"), new Vector4(1, 0, 0, 0)) { Skinned = true }
            });
            var look = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));
            uint[] lids = new uint[7];
            for (int i = 0; i < lids.Length; i++)
                lids[i] = AnimationJoints.IndexOf(rig, "lid" + i);
            posts.Add(new(foot, heading, look, cloth,
                AnimationJoints.IndexOf(rig, "crown"), AnimationJoints.IndexOf(rig, "hem"), lids));
            engine.Animation.UpdateAnimatedMeshMaterials(new(look, new MeshMaterialBinding[] { new(0, cloth) }));
        }
    }

    private static Vector3 Perch(ChaosVoxelCountry country, double x, double z, float yaw)
    {
        const float pitch = ChaosVoxelPitch.Medium;
        Vector3 best = default;
        double score = double.MaxValue;
        for (int j = -4; j <= 4; j++)
        for (int i = -4; i <= 4; i++)
        {
            double wx = x + i * pitch, wz = z + j * pitch;
            double low = double.MaxValue, high = double.MinValue;
            for (int toe = 0; toe < 3; toe++)
            {
                double a = yaw + Math.PI + toe * Math.Tau / 3;
                double ground = country.Land.StandHeightAt(wx + .21 * Math.Sin(a), wz + .21 * Math.Cos(a));
                double y = ChaosVoxelPitch.Snap(ground, pitch);
                low = Math.Min(y, low);
                high = Math.Max(y, high);
            }
            double cost = high - low + .004 * (i * i + j * j);
            if (cost >= score) continue;
            score = cost;
            best = new((float)wx, (float)high, (float)wz);
        }
        best.Y = (float)country.NearRing.RoomFrom(best.X, best.Y, best.Z, .14f, 1f);
        return best;
    }

    internal int Count => posts.Count;
    internal Vector3 Lead => posts[0].Foot;

    internal int Write(Span<AppearanceFact> target, ChaosVoxelCountry country, Vector3 eye)
    {
        int n = 0;
        for (int i = 0; i < posts.Count; i++)
        {
            Watcher p = posts[i];
            Vector3 at = country.LocalFromWorld(p.Foot.X, p.Foot.Y, p.Foot.Z);
            p.RelativeEye = eye - at;
            p.Visible = p.RelativeEye.LengthSquared() < 105 * 105;
            if (!p.Visible) continue;
            Transform t = new(at, Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Yaw), Vector3.One);
            target[n++] = new(FirstId + (ulong)i, false, 0, t, p.Look, true, RenderLayer.Scene);
        }
        return n;
    }

    internal void Animate(double time)
    {
        startTime ??= time;
        var v = posts[0].RelativeEye;
        double? call = view switch
        {
            "relay" => (time - startTime.Value) % 8 - .8,
            "sill" or "reed" or "fold" or "line" or "lone" => null,
            _ => watch.Observe(time, v.X, -v.Z)
        };
        for(int i = 0; i < posts.Count; i++)
        {
            Watcher p = posts[i];
            if (!p.Visible) continue;
            var actor = p.Instance ??= engine.Animation.CreateInstance(new(p.Look, FirstId + (ulong)i));
            float opening = call is { } elapsed ? MantleWatch.Opening(elapsed, i) : 0;
            p.Layers[0] = new(0, opening, false, 1, false, 0, 0, 0);
            engine.Animation.SetLayers(new(actor, p.Layers, default));

            // A tiny motion at the weighted hem. The crown alone follows
            // a traveller, even while the signalling stay is unfurling.
            float beat = (float)time * 1.66f + i * 1.98f;
            var eye = p.RelativeEye;
            float d = MathF.Sqrt(eye.X * eye.X + eye.Z * eye.Z);
            float yaw = MathF.IEEERemainder(MathF.Atan2(eye.X, eye.Z) - p.Yaw, MathF.Tau);
            // Behind the mantle a new set of lenses takes over. Return to
            // centre before the signed bearing wraps round.
            yaw *= Math.Clamp((MathF.PI - MathF.Abs(yaw)) / 1.12f, 0, 1);
            float nod = MathF.Atan2(3.1f - eye.Y, d);
            var turn = Quaternion.CreateFromYawPitchRoll(Math.Clamp(yaw, -1.12f, 1.12f),
                Math.Clamp(nod, .02f, .49f), (.054f + .19f * opening) * (i == 1 ? 1 : -1));
            p.Pose[0] = JointOverride.LocalRotation(p.Crown, turn, 1);
            p.Pose[1] = JointOverride.LocalRotation(p.Hem, Quaternion.CreateFromYawPitchRoll(
                .032f * MathF.Sin(beat), .011f * MathF.Cos(beat * .78f), .012f * MathF.Sin(beat * .73f)), 1);
            // A travelling blink always leaves part of the horizon in view.
            double phase = (time - startTime.Value + i * 2.19) % 7;
            for (int lens = 0; lens < p.Lids.Length; lens++)
            {
                float a = (lens - 3) * .473f;
                Vector3 axis = new(MathF.Cos(a), 0, -MathF.Sin(a));
                float shut = MantleWatch.Lid(phase, lens);
                p.Pose[lens + 2] = JointOverride.LocalRotation(p.Lids[lens],
                    Quaternion.CreateFromAxisAngle(axis, 2.21f * shut), 1);
            }
            engine.Animation.SetPose(new(actor, default, p.Pose, default));
        }
    }

    public void Dispose()
    {
        foreach (var p in posts)
        {
            p.Instance?.Dispose();
            p.Look.Dispose();
            p.Cloth.Dispose();
        }
        library.Dispose();
    }
}
