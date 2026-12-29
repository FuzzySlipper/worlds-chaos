using System.Numerics;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Field;

// One opt-in sitter, kept out of the town simulation and the saved roster.
// The finished brush marks are shared across all three material choices.
internal sealed class MapmakerStudy : IDisposable
{
    private const ulong SitterId = 90_080;
    private readonly IEngineContext engine;
    private readonly Stack<IDisposable> owned = new();
    private readonly Appearance look;
    private readonly RenderResource atlas, dry, partyShader, roomShader;
    private enum Surface { Skin, Cloth, Locks, Scalp }
    private readonly Dictionary<string, MeshMaterialBinding[]> treatments = [];
    private string place = "";
    private Vector3 hearth, window;
    private readonly float[] weights;
    private readonly int blinkLeft, blinkRight;
    private AnimationInstance? instance;
    private AppearanceFact[] facts = [];
    private Vector3 feet;
    private Quaternion turn;
    private bool visible;

    internal MapmakerStudy(IEngineContext engine)
    {
        this.engine = engine;
        try
        {
            using var source = engine.Content.OpenReference(new("atelier/ivar.glb"));
            var model = Keep(engine.Animation.OpenAnimatedMeshFromContent(new(source)));
            look = Keep(engine.Animation.CreateAnimatedMeshAppearance(new(model)));
            var shapes = engine.Animation.ReadMorphTargets(model).ToArray();
            blinkLeft = Array.FindIndex(shapes, s => s.Name == "blink_L");
            blinkRight = Array.FindIndex(shapes, s => s.Name == "blink_R");
            weights = new float[shapes.Length];
            atlas = Texture("ivar", TextureWrap.Clamp);
            dry = Texture("ivar-dry", TextureWrap.Repeat);
            partyShader = Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/painted.wgsl")).Handle);
            roomShader = Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/mapmaker.wgsl")).Handle);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal string FinishName { get; private set; } = "room";

    // A brush cell keeps its edge at conversation distance and across the room.
    private RenderResource Texture(string name, TextureWrap wrap) =>
        Keep(engine.Graphics.OpenResource(new RenderResourceRequest($"atelier/{name}.png",
            TextureFilter.Nearest, wrap)).Handle);

    private Material Paint(string finish, Surface surface)
    {
        Color white = new(1, 1, 1, 1);
        bool hair = surface is Surface.Locks or Surface.Scalp;
        var spec = hair
            ? new MaterialRequest(white, new RenderResourceReference(dry), .8f,
                new Color(.1582f, .0983f, .0768f, 1), Vector3.Zero, 0, false,
                surface == Surface.Scalp ? MaterialAlphaMode.Blend : MaterialAlphaMode.Opaque, 0)
            : new MaterialRequest(white, new RenderResourceReference(atlas),
                surface == Surface.Skin ? .87f : .94f, white, Vector3.Zero, 0, true);
        if (finish == "crunch" && !hair)
            spec = spec with { Shader = new MaterialShader(partyShader, new Vector4((int)surface, 0, 0, 0)) { Skinned = true } };
        if (finish == "room")
            spec = spec with { Shader = new MaterialShader(roomShader,
                new Vector4((int)surface, place == "path" ? 0 : 1, ChaosVoxelCountry.RebaseQuantum, 0),
                new Vector4(feet, 0), new Vector4(hearth, 0), new Vector4(window, 0)) { Skinned = true } };
        return Keep(engine.Graphics.CreateMaterial(spec));
    }

    internal void Select(string finish)
    {
        string key = finish == "room" ? place : finish;
        if (!treatments.TryGetValue(key, out var materials))
        {
            // Slot order from the light copy. Spectacles have no paint map.
            materials =
            [
                new(0, Paint(finish, Surface.Cloth)), new(1, Paint(finish, Surface.Locks)),
                new(2, Paint(finish, Surface.Scalp)), new(3, Paint(finish, Surface.Skin))
            ];
            treatments.Add(key, materials);
        }
        engine.Animation.UpdateAnimatedMeshMaterials(new(look, materials));
        FinishName = finish;
    }

    internal void Place(string location, Vector3 at, Vector3 camera, Vector3 firelight, Vector3 daylight)
    {
        place = location;
        feet = at + Vector3.UnitY * .003f; // sole below the root in Standing-Idle
        hearth = firelight - at;
        window = daylight - at;
        var direction = camera - at;
        turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(direction.X, direction.Z));
        Select(FinishName);
    }

    internal bool InRange(ChaosVoxelCountry country, Vector3 viewer) =>
        Vector3.DistanceSquared(viewer, country.LocalFromWorld(feet.X, feet.Y, feet.Z)) < 35 * 35;

    internal ReadOnlySpan<AppearanceFact> Include(ReadOnlySpan<AppearanceFact> others, ChaosVoxelCountry country, Vector3 viewer)
    {
        Vector3 at = country.LocalFromWorld(feet.X, feet.Y, feet.Z);
        visible = InRange(country, viewer);
        if (!visible) return others;
        if (facts.Length < others.Length + 1) facts = new AppearanceFact[others.Length + 1];
        others.CopyTo(facts);
        facts[others.Length] = new(SitterId, false, 0, new Transform(at, turn, Vector3.One), look, true, RenderLayer.Scene);
        return facts.AsSpan(0, others.Length + 1);
    }

    internal void Animate(double seconds)
    {
        if (!visible) return;
        if (instance == null)
        {
            instance = engine.Animation.CreateInstance(new(look, SitterId));
            engine.Animation.SetPlayback(new(instance, AnimationPlaybackKind.Play, "Standing-Idle",
                AnimationLoopMode.Repeat, 1, 1, true, 0, false, 0));
        }
        if (blinkLeft < 0 || blinkRight < 0) return;
        float shut = Math.Max(0, 1 - MathF.Abs((float)(seconds % 4.2) - .12f) * 10);
        if (shut == weights[blinkLeft]) return;
        weights[blinkLeft] = weights[blinkRight] = shut;
        engine.Animation.SetMorphWeights(new(instance, weights));
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        owned.Push(item);
        return item;
    }

    public void Dispose()
    {
        instance?.Dispose();
        instance = null;
        while (owned.TryPop(out var item)) item.Dispose();
    }
}
