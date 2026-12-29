using System.Numerics;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Field;

// One animated figure in the opt-in Orchard Cross study, kept out of the town simulation and the saved roster.
// The finished brush marks are shared across all three material choices.
internal sealed class OrchardSitter : IDisposable
{
    private readonly ulong sitterId;
    private readonly Color hairTint;
    private readonly float idleOffset;
    internal string Name { get; }
    private readonly AnimationClipLayer[] layers = new AnimationClipLayer[2];
    private Vector3 crossing;
    private double? walkStart;
    private float walkPhase, stride;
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

    internal OrchardSitter(IEngineContext engine, string name)
    {
        this.engine = engine;
        Name = name;
        // Each fit has a distinct appearance and Studio hair dye in linear RGB.
        (sitterId, hairTint, idleOffset) = name switch
        {
            "marta" => (90_081UL, new Color(.1903f, .0627f, .0345f, 1), 1.72f),
            "pavel" => (90_082UL, new Color(.0696f, .0502f, .0428f, 1), 4.76f),
            _ => (90_080UL, new Color(.1582f, .0983f, .0768f, 1), 0f)
        };
        try
        {
            using var source = engine.Content.OpenReference(new($"atelier/{name}.glb"));
            var model = Keep(engine.Animation.OpenAnimatedMeshFromContent(new(source)));
            look = Keep(engine.Animation.CreateAnimatedMeshAppearance(new(model)));
            var shapes = engine.Animation.ReadMorphTargets(model).ToArray();
            blinkLeft = Array.FindIndex(shapes, s => s.Name == "blink_L");
            blinkRight = Array.FindIndex(shapes, s => s.Name == "blink_R");
            weights = new float[shapes.Length];
            atlas = Texture(name, TextureWrap.Clamp);
            dry = Texture(name + "-dry", TextureWrap.Repeat);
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
                hairTint, Vector3.Zero, 0, false,
                surface == Surface.Scalp ? MaterialAlphaMode.Blend : MaterialAlphaMode.Opaque, 0)
            : new MaterialRequest(white, new RenderResourceReference(atlas),
                surface == Surface.Skin ? .87f : .94f, white, Vector3.Zero, 0, true);
        if (finish == "crunch" && !hair)
            spec = spec with { Shader = new MaterialShader(partyShader, new Vector4((int)surface, 0, 0, 0)) { Skinned = true } };
        if (finish == "room")
            spec = spec with { Shader = new MaterialShader(roomShader,
                new Vector4((int)surface, place is "path" or "green" or "walk" ? 0 : 1, ChaosVoxelCountry.RebaseQuantum, 0),
                new Vector4(feet, 0), new Vector4(hearth, 0), new Vector4(window, 0)) { Skinned = true } };
        return Keep(engine.Graphics.CreateMaterial(spec));
    }

    internal void Select(string finish)
    {
        string key = finish == "room" ? place : finish;
        if (!treatments.TryGetValue(key, out var materials))
        {
            // Slot order from the light copy. Metal fittings keep their own materials.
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

    internal void Place(string location, Vector3 at, Vector3 camera, Vector3 firelight, Vector3 daylight, Vector3 walk = default)
    {
        place = location;
        feet = at + Vector3.UnitY * (Name == "marta" ? 0 : .003f);
        crossing = walk;
        walkStart = null;
        walkPhase = stride = 0;
        hearth = firelight - at;
        window = daylight - at;
        var direction = walk == default ? camera - at : walk;
        turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(direction.X, direction.Z));
        Select(FinishName);
    }

    internal bool InRange(ChaosVoxelCountry country, Vector3 viewer) =>
        Vector3.DistanceSquared(viewer, country.LocalFromWorld(feet.X, feet.Y, feet.Z)) < 35 * 35;

    internal ReadOnlySpan<AppearanceFact> Include(ReadOnlySpan<AppearanceFact> others, ChaosVoxelCountry country, Vector3 viewer, double seconds)
    {
        Vector3 at = country.LocalFromWorld(feet.X, feet.Y, feet.Z);
        if (crossing != default)
        {
            // Three strides across the level lane. Ease in and out with
            // the idle blend so the feet settle at the end of the walk.
            walkStart ??= seconds;
            float t = Math.Clamp((float)(seconds - walkStart.Value - .45) / 1.25f, 0, 3.4f);
            float edge = Math.Min(t, 3.4f - t);
            stride = Math.Min(1, edge / .4f);
            float distance = edge < .4f ? .5f * edge * stride : edge - .2f;
            if (t > 1.7f) distance = 3 - distance;
            at += crossing * (distance / 3);
            walkPhase = distance - MathF.Floor(distance);
        }
        visible = InRange(country, viewer);
        if (!visible) return others;
        if (facts.Length < others.Length + 1) facts = new AppearanceFact[others.Length + 1];
        others.CopyTo(facts);
        facts[others.Length] = new(sitterId, false, 0, new Transform(at, turn, Vector3.One), look, true, RenderLayer.Scene);
        return facts.AsSpan(0, others.Length + 1);
    }

    internal void Animate(double seconds)
    {
        if (!visible) return;
        instance ??= engine.Animation.CreateInstance(new(look, sitterId));
        // Keep the three villagers from breathing and blinking in unison.
        seconds += idleOffset;
        layers[0] = new(0, (float)(seconds % 8), false, 1, false, 0, 0, 0);
        layers[1] = new(1, walkPhase, true, stride, false, 0, 0, 0);
        engine.Animation.SetLayers(new(instance, layers.AsMemory(0, stride > 0 ? 2 : 1), default));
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
