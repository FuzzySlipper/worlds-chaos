using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Field;

// An opt-in study of three responses to the same disturbance in a clay bed.
// The clips share one timeline, including a quiet beginning and end.
internal sealed class HollowChoir : IDisposable
{
    private const ulong FirstId = 91_510;
    private readonly IEngineContext engine;
    private readonly OrchardLibrary library;
    private readonly List<Voice> voices = [];
    private readonly bool approach;
    private AppearanceFact[] facts = [];
    private double? began;
    private float distance;
    private static long sequence;

    private sealed class Voice(Vector3 at, float yaw, float cue, Appearance look, Material material, MaterialRequest paint)
    {
        internal readonly Vector3 At = at;
        internal readonly Quaternion Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI + yaw);
        internal readonly float Cue = cue;
        internal readonly Appearance Look = look;
        internal readonly Material Glaze = material;
        internal readonly MaterialRequest Paint = paint;
        internal readonly AnimationClipLayer[] Layer = new AnimationClipLayer[1];
        internal int Last = -1;
        internal Vector3 Source;
        internal AudioClip? Call;
        internal AudioSignalHandle? Sound;
        internal bool Active;
        internal AnimationInstance? Instance;
    }

    internal static (double X, double Z, float Distance, float Pitch) Setting(string view) => view switch
    {
        "lake" => (1344, -978, 5.4f, -9),
        "bend" => (2782, 672, 5.8f, -6),
        "alder" => (-1645, 357, 5.6f, -6),
        "approach" => (2875, -576, 12f, -3),
        "sounder" => (2875, -576, 3.34f, -10),
        "caller" => (2875, -576, 3.42f, -5),
        "drumback" => (2875, -576, 3.5f, -16),
        _ => (2875, -576, 5.6f, -6)
    };

    internal HollowChoir(IEngineContext engine, ChaosVoxelCountry country, string view)
    {
        this.engine = engine;
        library = new(engine);
        approach = view == "approach";
        var (x, z, _, _) = Setting(view);
        try
        {
            if (view is "sounder" or "caller" or "drumback") Add(view, 0, 0, view == "drumback" ? -.74f : .25f);
            else
            {
                Add("sounder", .06, 0, .12f);
                Add("caller", 2.54, .46, .41f);
                Add("drumback", -2.55, -.42, -.91f);
            }
        }
        catch
        {
            Dispose();
            throw;
        }

        void Add(string kind, double dx, double dz, float yaw)
        {
            double wx = x + dx, wz = z + dz;
            double ground = ChaosVoxelPitch.Snap(country.Land.StandHeightAt(wx, wz), ChaosVoxelPitch.Medium);
            float y = (float)country.NearRing.RoomFrom(wx, ground, wz, .22f, 1);
            var at = new Vector3((float)wx, y, (float)wz);
            string path = "choir/" + kind;
            var mesh = library.Model(path);
            var look = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));
            Color white = new(1, 1, 1, 1);
            MaterialRequest paint = new(white, new(library.Texture(path)), .81f, white, Vector3.Zero, 0, true)
            {
                Shader = new MaterialShader(library.Shader("choir"), new Vector4(-1, 0, 0, 0))
                {
                    Skinned = true,
                    TextureA = new(library.Texture(path + "-line", space: TextureColorSpace.Linear))
                }
            };
            var material = engine.Graphics.CreateMaterial(paint);
            float cue = kind switch { "sounder" => 1.38f, "caller" => 4.16f, _ => 6.82f };
            voices.Add(new(at, yaw, cue, look, material, paint));
            voices[^1].Call = OpenCall(kind);
            engine.Animation.UpdateAnimatedMeshMaterials(new(look, new MeshMaterialBinding[] { new(0, material) }));
        }
    }

    private AudioClip? OpenCall(string kind)
    {
        string name = "choir-" + kind + ".ogg";
        try
        {
            using var stream = typeof(HollowChoir).Assembly.GetManifestResourceStream(name);
            if (stream == null) return null;
            byte[] bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            using var content = engine.Content.AdmitReference(new(name, bytes, ReadOnlyMemory<ContentSourceFile>.Empty));
            return engine.Audio.OpenClipFromContent(new(content));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"chaos: {name} unavailable: {ex.Message}");
            return null;
        }
    }

    internal int Count => voices.Count;
    internal int Calls { get; private set; }

    private void Stop(Voice voice)
    {
        if (voice.Sound is { } handle) engine.Audio.RetireOneShot(handle);
        voice.Sound = null;
    }

    private void Speak(Voice voice, float t)
    {
        bool sounding = t >= voice.Cue && t < voice.Cue + 3f;
        if (voice.Active == sounding) return;
        voice.Active = sounding;
        Stop(voice);
        if (!sounding || voice.Call == null || t - voice.Cue > .25f) return;
        voice.Sound = engine.Audio.Emit(new AudioEmitRequest(
            $"choir-{Interlocked.Increment(ref sequence)}",
            new AudioSourceDescriptor(voice.Call, AudioBus.Sfx, .67f, 1, false,
                spatialBlend: 1, maxDistance: 24, AudioRolloff.Linear, 0, AudioEmitterKind.World3d,
                voice.Source, 0, Vector3.Zero)));
        Calls++;
    }

    internal ReadOnlySpan<AppearanceFact> Present(ReadOnlySpan<AppearanceFact> scene, ChaosVoxelCountry country, Vector3 viewer)
    {
        var centre = voices[0].At;
        distance = Vector3.Distance(viewer, country.LocalFromWorld(centre.X, centre.Y, centre.Z));
        if (distance > 85) return scene;
        int total = scene.Length + Count;
        if (facts.Length < total) facts = new AppearanceFact[total];
        scene.CopyTo(facts);
        for (int i = 0; i < Count; i++)
        {
            Voice voice = voices[i];
            var p = voice.At;
            Transform pose = new(country.LocalFromWorld(p.X, p.Y, p.Z), voice.Turn, Vector3.One);
            voice.Source = pose.Translation + Vector3.UnitY;
            facts[scene.Length + i] = new(FirstId + (ulong)i, false, 0, pose, voice.Look, true, RenderLayer.Scene);
        }
        return facts.AsSpan(0, total);
    }

    internal static float Score(double time, bool approach, float distance, ref double? began)
    {
        if (approach && distance > 10) began = null;
        if (!approach || distance < 7) began ??= time;
        double t = time - (began ?? time);
        return (float)(approach ? Math.Min(t, 10) : t % 10);
    }

    internal void Animate(double seconds)
    {
        float t = Score(seconds, approach, distance, ref began);
        if (distance > 85) return;
        for (int i = 0; i < Count; i++)
        {
            var voice = voices[i];
            var instance = voice.Instance ??= engine.Animation.CreateInstance(new(voice.Look, FirstId + (ulong)i));
            voice.Layer[0] = new(0, t, false, 1, false, 0, 0, 0);
            engine.Animation.SetLayers(new(instance, voice.Layer, default));
            Speak(voice, t);
            int tick = (int)MathF.Floor((t - voice.Cue) * 15);
            if (tick is < 0 or > 33) tick = -1;
            if (voice.Last == tick) continue;
            voice.Last = tick;
            float phase = tick < 0 ? -1 : tick / 18f - .42f;
            var shader = voice.Paint.Shader with { Parameter0 = new(phase, 0, 0, 0) };
            engine.Graphics.UpdateMaterial(new(voice.Glaze, voice.Paint with { Shader = shader }));
        }
    }

    public void Dispose()
    {
        foreach (Voice voice in voices)
        {
            Stop(voice);
            voice.Call?.Dispose();
            voice.Instance?.Dispose();
            voice.Look.Dispose();
            voice.Glaze.Dispose();
        }
        library.Dispose();
    }
}
