using System.Numerics;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Field;

// One animated figure in the opt-in Orchard Cross study, kept out of the town simulation and the saved roster.
// The finished brush marks are shared across all three material choices.
internal sealed class OrchardSitter : IDisposable
{
    internal const int MaxParts = 7; // head, hair, coat, crest, boots, sun and hat
    internal ulong Id { get; }
    private readonly Color hairTint, whiskerTint;
    private readonly float idleOffset;
    private readonly int bay;
    internal string Name { get; }
    internal bool Skeletal => outfit?.Skeletal == true;
    private readonly AnimationClipLayer[] layers = new AnimationClipLayer[2];
    private Vector3 crossing;
    private double? walkStart, saluteStart;
    private float walkPhase, stride;
    private readonly IEngineContext engine;
    private readonly Stack<IDisposable> owned = new();
    private readonly Appearance[] parts;
    private readonly OrchardLook? outfit;
    private readonly RenderResource? fabric, hatCloth, trims, handPaint, upperDetails;
    private readonly string? leather;
    private readonly RenderResource? cheek, wrist;
    // Values used by mapmaker.wgsl in the spare hearth parameter.
    private enum Trace { None, Stars, Eclipse, Iris, Sun }
    private readonly float[] kitWeights = [];
    private readonly bool frontPanel, serviceCap, boundLegs;
    private readonly float brimShade;
    private readonly Color[] dyes = [];
    private readonly float scale = 1;
    private readonly RenderResource atlas, dry, partyShader, roomShader;
    private enum Surface { Skin, Cloth, Locks, Scalp, Porcelain, Bisque, Nacre, Fan }
    private readonly Dictionary<string, MeshMaterialBinding[][]> treatments = [];
    private readonly OrchardLibrary library;
    private readonly Dictionary<(string Finish, string Paint), Material> eyeMaterials = [];
    internal string RecipeEyes { get; }
    internal string EyePaint { get; private set; }
    private string place = "";
    private Vector3 hearth, window;
    private readonly float[] weights;
    private readonly float[] buildWeights = [], hairWeights = [], beardWeights = [], hatWeights = [];
    private readonly int parasolFold = -1;
    private readonly int blinkLeft, blinkRight;
    private Caller? caller;
    private sealed record FitPose(uint Neck, uint Head, JointOverride[] Joints);
    private readonly List<FitPose>? fits;
    private double? listenStart;
    private readonly List<CourtReading>? reading;
    private double? readingStart;
    private AnimationInstance[]? instances;
    private Vector3 feet;
    private Quaternion turn;
    private bool visible;

    internal OrchardSitter(IEngineContext engine, OrchardLibrary library, string name, ResidentFit fit)
        : this(engine, library, name, fit.Eyes, name switch
        {
            "marta" => (90_081UL, 1.72f),
            "pavel" => (90_082UL, 4.76f),
            _ => (90_080UL, 0f)
        }, new Color(fit.Hair[0], fit.Hair[1], fit.Hair[2], 1)) { }

    internal OrchardSitter(IEngineContext engine, OrchardLibrary library, OrchardCast cast, OrchardLook outfit, int seat, int bay = -1)
        : this(engine, library, outfit.Name, outfit.Eyes, (91_000UL + MaxParts * (ulong)seat, 1.31f * seat),
            outfit.Skeletal ? default : Dye(cast.Inks[outfit.Ink]), outfit, cast, bay) { }

    private OrchardSitter(IEngineContext engine, OrchardLibrary library, string name, string eyes,
        (ulong Id, float Offset) placement, Color tint, OrchardLook? clothes = null, OrchardCast? cast = null, int bay = -1)
    {
        this.engine = engine;
        this.bay = bay;
        this.library = library;
        Name = name;
        RecipeEyes = EyePaint = eyes;
        hairTint = tint;
        (Id, idleOffset) = placement;
        outfit = clothes;
        try
        {
            const string operatorPath = "village/operator/";
            string skin = Skeletal ? operatorPath + "bone" : clothes == null ? name : "village/" + clothes.Face;
            var model = library.Model(clothes?.Horns == null ? skin : "village/wind/" + clothes.Face);
            if (clothes?.Horns != null) fits = new(MaxParts);
            if (clothes?.Reading == true) reading = new(MaxParts);
            Appearance Wear(RenderResource mesh)
            {
                reading?.Add(new CourtReading(engine.Animation.ReadJoints(mesh).Span, clothes!.Female));
                if (fits != null)
                {
                    // Signal equipment can add joints to one fitted piece.
                    // Look up each piece once, keeping per-frame poses allocation-free.
                    var rig = engine.Animation.ReadJoints(mesh).Span;
                    bool free = clothes!.Kit is "m" or "f";
                    var joints = new JointOverride[free ? 4 : 2];
                    if (free)
                    {
                        float spread = clothes.Female ? .108f : .054f;
                        joints[2] = Spread(AnimationJoints.IndexOf(rig, "upperarm_l"), spread);
                        joints[3] = Spread(AnimationJoints.IndexOf(rig, "upperarm_r"), -spread);
                    }
                    fits.Add(new(AnimationJoints.IndexOf(rig, "neck_01"), AnimationJoints.IndexOf(rig, "head"), joints));
                }
                return Keep(engine.Animation.CreateAnimatedMeshAppearance(new(mesh)));
            }
            if (clothes != null && cast != null)
            {
                scale = clothes.Scale;
                var river = clothes.Tide is { } tide ? cast.Soundings[tide] : null;
                var fur = clothes.Fleece is { } fleece ? cast.Fleeces[fleece] : null;
                if ((river?.Ink ?? fur?.Ink) is { } hairColour) hairTint = Dye(hairColour);
                string skinTone = river?.Skin ?? fur?.Skin ?? (clothes.Glaze is { } glaze ? cast.Porcelain[glaze].Skin : cast.Faces[clothes.Face].Skin);
                string cut = (Skeletal ? operatorPath : "village/") + clothes.Cut;
                var pattern = cast.Cuts[clothes.Cut];
                fabric = library.Texture("village/" + (pattern.Pattern ?? clothes.Cut));
                if (pattern.Pattern != null) trims = library.Texture("village/" + pattern.Trims);
                frontPanel = pattern.Uniform || pattern.Panel;
                boundLegs = pattern.BoundLegs;
                var garment = library.Model(cut);
                var hat = clothes.Hat == "none" ? null : cast.Hats[clothes.Hat];
                if (Skeletal) parts = [Wear(model), Wear(garment)];
                else
                {
                    buildWeights = Shape(garment, clothes.Build);
                    if (clothes.Cut == "parasol")
                    {
                        var targets = engine.Animation.ReadMorphTargets(garment).Span;
                        for (int i = 0; i < targets.Length; i++)
                            if (targets[i].Name == "fold-parasol") parasolFold = i;
                    }
                    var hair = library.Model(skin + "-" + clothes.Hair);
                    hairWeights = Shape(hair, clothes.Build, hat?.Fit == "block" ? "hat-seat" : null,
                        pattern.Trims is "canal" or "road" or "strand" ? "jacket" : null);
                    parts = [Wear(model), Wear(hair), Wear(garment)];
                }
                if (clothes.Beard != "none")
                {
                    var beard = library.Model("village/groom/" + clothes.Beard);
                    beardWeights = Shape(beard, clothes.Face);
                    whiskerTint = Dye(river?.Ink ?? cast.Inks[clothes.Ink], skin: skinTone);
                    parts = [.. parts, Wear(beard)];
                }
                if (river != null)
                    parts = [.. parts, Wear(library.Model("village/soundings/fans-" + (clothes.Female ? "f" : "m")))];
                if (clothes.Horns is { } horns)
                {
                    string chart = "village/wind/hands/" + (pattern.Pattern ?? clothes.Cut);
                    handPaint = library.Texture(chart + "-" + clothes.Fleece);
                    upperDetails = library.Texture(chart + "-upper");
                    var kit = library.Model("village/wind/kit-" + clothes.Kit);
                    leather = clothes.Shoes ?? pattern.Shoes;
                    kitWeights = Shape(kit, clothes.Build, leather == "festival" ? "curl" : null, clothes.Nails);
                    parts = [.. parts, Wear(library.Model($"village/wind/{horns}-" + (clothes.Female ? "f" : "m"))), Wear(kit)];
                }
                if (clothes.Working is "stars" or "eclipse")
                    cheek = library.Texture($"village/hours/{clothes.Working}-{clothes.Face}", space: TextureColorSpace.Linear);
                if (clothes.Working == "stars")
                    wrist = library.Texture("village/hours/hand-" + (pattern.Pattern ?? clothes.Cut), space: TextureColorSpace.Linear);
                if (clothes.Working == "wanderer")
                    parts = [.. parts, Wear(library.Model("village/hours/sun-" + (clothes.Female ? "f" : "m")))];
                if (hat != null)
                {
                    string path = "village/hats/" + clothes.Hat;
                    var modelHat = library.Model(Skeletal ? operatorPath + clothes.Hat : path);
                    hatCloth = library.Texture(path);
                    brimShade = hat.Shade;
                    serviceCap = hat.Uniform;
                    // The bonnet's gathered back clears this specific bun or plait.
                    if (!Skeletal)
                        hatWeights = Shape(modelHat, hat.Fit == "sewn" ? clothes.Face + "-" + clothes.Hair : clothes.Face,
                            clothes.Horns != null ? "horn-seat" : null);
                    parts = [.. parts, Wear(modelHat)];
                }
                if (clothes.Rank != null)
                {
                    parts = [.. parts, Wear(library.Model(operatorPath + "kit/" + clothes.Name))];
                    brimShade = .17f;
                }
                if (bay >= 0) parts = [.. parts, Wear(library.Model(operatorPath + "crank"))];
                var ink = cast.Colours[clothes.Colour];
                var baseSkin = cast.Faces[cast.Cuts[clothes.Cut].Base].Skin;
                dyes = [Dye(ink[0]), Dye(ink[1]), Dye(ink[2]), Dye(skinTone, baseSkin),
                    Dye(ink.Length > 3 ? ink[3] : ink[2])];
            }
            else parts = [Wear(model)];
            var shapes = engine.Animation.ReadMorphTargets(model).ToArray();
            blinkLeft = Array.FindIndex(shapes, s => s.Name == "blink_L");
            blinkRight = Array.FindIndex(shapes, s => s.Name == "blink_R");
            weights = new float[shapes.Length];
            if (Skeletal)
                for (int i = 0; i < shapes.Length; i++)
                    if (shapes[i].Name == outfit!.Face) weights[i] = 1;
            atlas = library.Texture(clothes switch
            {
                { Horns: not null } => "village/wind/" + clothes.Face,
                { Glaze: { } glazeId } => $"village/porcelain/{clothes.Face}-{glazeId}",
                { Tide: { } tideId } => $"village/soundings/{clothes.Face}-{tideId}",
                _ => skin
            });
            dry = Skeletal ? atlas : library.Texture(skin + "-dry", TextureWrap.Repeat);
            partyShader = library.Shader("painted");
            roomShader = library.Shader("mapmaker");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal string FinishName { get; private set; } = "room";

    private float[] Shape(RenderResource model, string key, string? second = null, string? third = null)
    {
        var shapes = engine.Animation.ReadMorphTargets(model).Span;
        var selected = new float[shapes.Length];
        for (int i = 0; i < shapes.Length; i++)
            if (shapes[i].Name == key || shapes[i].Name == second || shapes[i].Name == third) selected[i] = 1;
        return selected;
    }

    // Dye the plate in linear light. In the exposed skin slot, transfer
    // the colour from the original wearer's skin to this head's tone.
    private static Color Dye(string target, string ground = "#ffffff", string? skin = null)
    {
        static float Linear(string hex, int i)
        {
            var channel = Convert.ToByte(hex.Substring(i, 2), 16) / 255f;
            return channel <= .04045f ? channel / 12.92f : MathF.Pow((channel + .055f) / 1.055f, 2.4f);
        }
        // Let a little of the cheek colour through the whiskers at their roots.
        float Ratio(int i) => skin == null ? Linear(target, i) / Linear(ground, i)
            : .93f * Linear(target, i) + .07f * Linear(skin, i);
        return new Color(Ratio(1), Ratio(3), Ratio(5), 1);
    }

    private Material Paint(string finish, Surface surface, RenderResource? map = null, Color? tint = null,
        Trace trace = Trace.None, RenderResource? marks = null)
    {
        Color white = new(1, 1, 1, 1);
        bool hair = surface is Surface.Locks or Surface.Scalp;
        var spec = hair
            ? new MaterialRequest(white, new RenderResourceReference(dry), .8f,
                tint ?? hairTint, Vector3.Zero, 0, false,
                surface == Surface.Scalp ? MaterialAlphaMode.Blend : MaterialAlphaMode.Opaque, 0)
            : new MaterialRequest(white, new RenderResourceReference(map ?? atlas),
                surface switch { Surface.Porcelain => .36f, Surface.Skin => .87f, _ => .94f }, tint ?? white, Vector3.Zero, 0, true,
                surface == Surface.Fan ? MaterialAlphaMode.Blend :
                    upperDetails != null && ReferenceEquals(map, upperDetails) ? MaterialAlphaMode.Mask : MaterialAlphaMode.Opaque, .5f);
        if (finish == "crunch" && !hair)
            spec = spec with { Shader = new MaterialShader(partyShader, new Vector4((int)surface, 0, 0, 0)) { Skinned = true } };
        if (finish == "room")
            spec = spec with { Shader = new MaterialShader(roomShader,
                new Vector4((int)surface, place is "stride" or "hand" or "boots" or "side" or "path" or "green" or "walk" or "salute" or "march" ? 0 : 1, ChaosVoxelCountry.RebaseQuantum,
                    ReferenceEquals(map, hatCloth) ? 0 : brimShade),
                new Vector4(feet, (outfit?.Height ?? 0) / 100f), new Vector4(hearth, (int)trace), new Vector4(window, 0))
                { Skinned = true, TextureA = marks == null ? default : new RenderResourceReference(marks) } };
        return Keep(engine.Graphics.CreateMaterial(spec));
    }

    internal void Select(string finish, string? eye = null)
    {
        string key = finish == "room" ? place : finish;
        if (!treatments.TryGetValue(key, out var materials))
        {
            // The original studies have a single fitted mesh. The generated
            // cast keeps its face, hairstyle and cut independently reusable.
            if (outfit == null)
            {
                materials = [[new(0, Paint(finish, Surface.Cloth)), new(1, Paint(finish, Surface.Locks)),
                    new(2, Paint(finish, Surface.Scalp)), new(3, Paint(finish, Surface.Skin)), default]];
            }
            else
            {
                // Bind in garment order. The second shift has open cuffs and
                // an empty collar in place of the human skin primitive.
                var coat = new List<MeshMaterialBinding>(8);
                void Add(Material material) => coat.Add(new((uint)coat.Count, material));
                Add(Paint(finish, Surface.Cloth, upperDetails ?? fabric));
                Add(Paint(finish, Surface.Cloth, fabric, dyes[0]));
                Add(Paint(finish, Surface.Cloth, fabric, dyes[1]));
                // The gathered trouser replaces the skirt or trouser in
                // slot three. It takes its own fold paint and the usual dye.
                Add(Paint(finish, Surface.Cloth, boundLegs ? trims : fabric, dyes[2]));
                var skin = outfit.Tide != null ? Surface.Nacre : outfit.Glaze == null ? Surface.Skin : Surface.Porcelain;
                if (handPaint != null) Add(Paint(finish, Surface.Skin, handPaint,
                    trace: wrist == null ? Trace.None : Trace.Stars, marks: wrist));
                else if (!Skeletal) Add(Paint(finish, skin == Surface.Skin ? Surface.Skin : Surface.Bisque, fabric,
                    dyes[3], wrist == null ? Trace.None : Trace.Stars, wrist));
                if (trims != null)
                {
                    Add(Paint(finish, Surface.Cloth, trims));
                    Add(Paint(finish, Surface.Cloth, trims, dyes[4]));
                    if (frontPanel) Add(Paint(finish, Surface.Cloth, trims, dyes[0]));
                }
                materials = Skeletal
                    ? [[new(0, Paint(finish, Surface.Cloth))], coat.ToArray()]
                    : [[new(0, Paint(finish, skin, trace: cheek == null ? Trace.None :
                        outfit.Working == "stars" ? Trace.Stars : Trace.Eclipse, marks: cheek)), default],
                        [new(0, Paint(finish, Surface.Locks)), new(1, Paint(finish, Surface.Scalp))], coat.ToArray()];
                if (outfit.Beard != "none")
                    materials = [.. materials, [new(0, Paint(finish, Surface.Locks, tint: whiskerTint))]];
                if (outfit.Tide is { } tide)
                    materials = [.. materials, [new(0, Paint(finish, Surface.Fan, library.Texture($"village/soundings/{tide}-fans")))]];
                if (outfit.Horns is { } horns)
                    materials = [.. materials,
                        [new(0, Paint(finish, Surface.Cloth, library.Texture("village/wind/" + horns)))],
                        [new(0, Paint(finish, Surface.Cloth, library.Texture($"village/wind/{leather}-leather")))]];
                if (outfit.Working == "wanderer")
                    materials = [.. materials, [new(0, Paint(finish, Surface.Cloth, library.Texture("village/hours/sun"), trace: Trace.Sun))]];
                if (serviceCap)
                    materials = [.. materials, [new(0, Paint(finish, Surface.Cloth, hatCloth, dyes[0])),
                        new(1, Paint(finish, Surface.Cloth, hatCloth, dyes[4])), new(2, Paint(finish, Surface.Cloth, hatCloth))]];
                else if (hatCloth != null)
                    materials = [.. materials, [new(0, Paint(finish, Surface.Cloth, hatCloth))]];
                if (outfit.Rank != null)
                    materials = [.. materials, [new(0, Paint(finish, Surface.Cloth, trims)),
                        new(1, Paint(finish, Surface.Cloth, trims, dyes[0])),
                        new(2, Paint(finish, Surface.Cloth, trims, dyes[4]))]];
                if (bay >= 0)
                    materials = [.. materials, [new(0, Paint(finish, Surface.Cloth, trims))]];
            }
            treatments.Add(key, materials);
        }
        if (!Skeletal)
        {
            EyePaint = eye ?? EyePaint;
            if (!eyeMaterials.TryGetValue((key, EyePaint), out var iris))
                eyeMaterials[(key, EyePaint)] = iris = Paint(finish, Surface.Cloth,
                    library.Texture(outfit switch
                    {
                        { Fleece: { } fleece } when EyePaint == RecipeEyes => $"village/wind/{fleece}-eyes",
                        { Tide: { } river } when EyePaint == RecipeEyes => $"village/soundings/{river}-eyes",
                        _ => "eyes/" + EyePaint
                    }), trace: outfit?.Working == "eclipse" ? Trace.Iris : Trace.None);
            materials[0][^1] = new(outfit == null ? 4u : 1u, iris);
        }
        for (int i = 0; i < parts.Length; i++)
            engine.Animation.UpdateAnimatedMeshMaterials(new(parts[i], materials[i]));
        FinishName = finish;
    }

    internal void Place(string location, Vector3 at, Vector3 camera, Vector3 firelight, Vector3 daylight, Vector3 walk = default)
    {
        place = location;
        if (parasolFold >= 0) buildWeights[parasolFold] = location is "home" or "portrait" ? 1 : 0;
        feet = at + Vector3.UnitY * (Name == "marta" || outfit?.Female == true ? 0 : .003f);
        crossing = walk;
        walkStart = null;
        listenStart = null;
        saluteStart = null;
        walkPhase = stride = 0;
        hearth = firelight - at;
        window = daylight - at;
        var direction = walk == default ? camera - at : walk;
        turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(direction.X, direction.Z));
        Select(FinishName);
    }

    internal bool InRange(ChaosVoxelCountry country, Vector3 viewer) =>
        Vector3.DistanceSquared(viewer, country.LocalFromWorld(feet.X, feet.Y, feet.Z)) < 35 * 35;

    // The box keeps its own pose on the counter. Like the other fittings
    // it disappears on leaving the study, without changing any room cells.
    private sealed record Caller(Appearance Box, Vector3 At, Quaternion Turn)
    {
        internal const ulong Id = 91_201;
        internal AnimationInstance? Instance;
        internal readonly float[] Mouth = new float[2];
    }

    internal void PlaceCaller(Vector3 at, Vector3 facing)
    {
        var box = Keep(engine.Animation.CreateAnimatedMeshAppearance(new(library.Model("village/porcelain/station-call"))));
        MeshMaterialBinding[] fittings = [
            new(0, Paint("room", Surface.Porcelain, library.Texture("village/porcelain/station-face"))),
            new(1, Paint("room", Surface.Cloth, library.Texture("village/porcelain/station-call")))
        ];
        engine.Animation.UpdateAnimatedMeshMaterials(new(box, fittings));
        caller = new(box, at, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(facing.X - at.X, facing.Z - at.Z)));
    }

    internal int Write(Span<AppearanceFact> facts, ChaosVoxelCountry country, Vector3 viewer, double seconds)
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
        if (!visible) return 0;
        var transform = new Transform(at, turn, new Vector3(scale));
        for (int i = 0; i < parts.Length; i++)
            facts[i] = new(Id + (ulong)i, false, 0, transform, parts[i], true, RenderLayer.Scene);
        if (caller == null) return parts.Length;
        var anchored = country.LocalFromWorld(caller.At.X, caller.At.Y, caller.At.Z);
        facts[parts.Length] = new(Caller.Id, false, 0, new Transform(anchored, caller.Turn, Vector3.One), caller.Box, true, RenderLayer.Scene);
        return parts.Length + 1;
    }

    internal void Animate(double seconds)
    {
        if (!visible) return;
        if (caller != null)
        {
            var instance = caller.Instance ??= Keep(engine.Animation.CreateInstance(new(caller.Box, Caller.Id)));
            float time = (float)(seconds % 8);
            layers[0] = new(0, time, false, 1, false, 0, 0, 0);
            engine.Animation.SetLayers(new(instance, layers.AsMemory(0, 1), default));
            // Two short silent calls. Rest while the enamel flap turns.
            float t = time % 4;
            float Syllable(float centre, float width) => Math.Max(0, 1 - Math.Abs(t - centre) / width);
            caller.Mouth[0] = .68f * Syllable(.62f, .21f) + .9f * Syllable(1.04f, .23f)
                + .58f * Syllable(1.88f, .17f) + .46f * Syllable(2.56f, .25f);
            caller.Mouth[1] = .64f * Syllable(time < 4 ? .53f : 1.13f, .23f) + .72f * Syllable(2.2f, .2f);
            engine.Animation.SetMorphWeights(new(instance, caller.Mouth));
        }
        if (instances == null)
        {
            instances = new AnimationInstance[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                instances[i] = Keep(engine.Animation.CreateInstance(new(parts[i], Id + (ulong)i)));
            if (Skeletal) engine.Animation.SetMorphWeights(new(instances[0], weights));
            if (hairWeights.Length != 0) engine.Animation.SetMorphWeights(new(instances[1], hairWeights));
            if (buildWeights.Length != 0) engine.Animation.SetMorphWeights(new(instances[2], buildWeights));
            if (beardWeights.Length != 0) engine.Animation.SetMorphWeights(new(instances[3], beardWeights));
            if (kitWeights.Length != 0) engine.Animation.SetMorphWeights(new(instances[4], kitWeights));
            if (hatWeights.Length != 0) engine.Animation.SetMorphWeights(new(instances[^1], hatWeights));
        }
        if (place == "salute")
        {
            saluteStart ??= seconds;
            layers[0] = new(3, (float)((seconds - saluteStart.Value) % 4), false, 1, false, 0, 0, 0);
            foreach (var instance in instances)
                engine.Animation.SetLayers(new(instance, layers.AsMemory(0, 1), default));
            return;
        }
        if (bay >= 0)
        {
            float at = WindingTime(bay, seconds);
            layers[0] = new(2, at, false, 1, false, 0, 0, 0);
            for (int i = 0; i < instances.Length - 1; i++)
                engine.Animation.SetLayers(new(instances[i], layers.AsMemory(0, 1), default));
            // The removable key has only the working clip.
            layers[0] = new(0, at, false, 1, false, 0, 0, 0);
            engine.Animation.SetLayers(new(instances[^1], layers.AsMemory(0, 1), default));
            return;
        }
        // Give the speaker one eye, then the other. Every fitted piece
        // shares the same bind frame. Let the eyes lead before
        // the head settles and tips to hear the second part of the answer.
        if (fits != null)
        {
            listenStart ??= seconds;
            float t = outfit!.Listening ? (float)((seconds - listenStart.Value) % 6) : 0;
            foreach (var fit in fits)
            {
                fit.Joints[0] = Turn(fit.Neck, Listen(t) * .34f, 0);
                fit.Joints[1] = Turn(fit.Head, Listen(t + .08f) * .66f, .083f * Listen(t - .14f));
            }
        }
        float readTime = 0;
        if (reading != null)
        {
            readingStart ??= seconds;
            readTime = (float)((seconds - readingStart.Value) % 6);
        }
        // Keep the villagers from breathing and blinking in unison.
        seconds += idleOffset;
        layers[0] = new(0, (float)(seconds % 8), false, 1, false, 0, 0, 0);
        layers[1] = new(1, walkPhase, true, stride, false, 0, 0, 0);
        for (int i = 0; i < instances.Length; i++)
        {
            engine.Animation.SetLayers(new(instances[i], layers.AsMemory(0, stride > 0 ? 2 : 1), default));
            if (fits != null) engine.Animation.SetPose(new(instances[i], default, fits[i].Joints, default));
            if (reading != null) engine.Animation.SetPose(new(instances[i], default, reading[i].Sample(readTime), default));
        }
        if (blinkLeft < 0 || blinkRight < 0) return;
        float shut = Math.Max(0, 1 - MathF.Abs((float)(seconds % 4.2) - .12f) * 10);
        if (shut == weights[blinkLeft]) return;
        weights[blinkLeft] = weights[blinkRight] = shut;
        engine.Animation.SetMorphWeights(new(instances[0], weights));
    }

    internal static float Listen(float t)
    {
        static float Rise(float v)
        {
            float u = Math.Clamp(v, 0, 1);
            return u * u * (3 - 2 * u);
        }
        return .68f * Rise((t - .23f) / .63f) - 1.36f * Rise((t - 2.16f) / .93f) + .68f * Rise((t - 4.71f) / .72f);
    }

    private static JointOverride Spread(uint joint, float radians) => new(
        joint, PoseSpace.Model, Additive: true, OverrideRotation: true,
        Rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, radians),
        OverrideTranslation: false, Translation: default, OverrideScale: false, Scale: 1f, Weight: 1f);

    private JointOverride Turn(uint joint, float yaw, float tilt) => new(
        joint, PoseSpace.Model, Additive: true, OverrideRotation: true,
        Rotation: Quaternion.CreateFromYawPitchRoll(yaw, 0, tilt),
        // Distribute the optional 32 mm fitting across two joints in bind metres.
        OverrideTranslation: outfit!.TallNeck, Translation: Vector3.UnitY * .016f,
        OverrideScale: false, Scale: 1f, Weight: 1f);

    // The operator faces local north. The sign reverses across the
    // spindle and the outer left wheel runs backwards (ShiftMotion.Drainage).
    internal static float WindingTime(int bay, double seconds)
    {
        double phase = bay == 0 ? seconds % 4 : -(seconds % 4);
        return (float)((phase + (bay == 1 ? 4 : 6)) % 4);
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        owned.Push(item);
        return item;
    }

    public void Dispose()
    {
        instances = null;
        while (owned.TryPop(out var item)) item.Dispose();
    }
}

// One copy of a cut, dye chart or shader per fitting session. Materials
// remain local to each resident so one person's light and dye stay local.
internal sealed class OrchardLibrary(IEngineContext engine) : IDisposable
{
    private readonly Dictionary<string, RenderResource> assets = [];

    internal RenderResource Model(string name)
    {
        string path = $"atelier/{name}.glb";
        if (assets.TryGetValue(path, out var known)) return known;
        using var source = engine.Content.OpenReference(new(path));
        return assets[path] = engine.Animation.OpenAnimatedMeshFromContent(new(source) { Deferred = true });
    }

    internal RenderResource Texture(string name, TextureWrap wrap = TextureWrap.Clamp, TextureColorSpace space = TextureColorSpace.Srgb)
    {
        string path = $"atelier/{name}.png";
        if (assets.TryGetValue(path, out var known)) return known;
        using var source = engine.Content.OpenReference(new(path));
        return assets[path] = engine.Graphics.OpenResourceFromContent(
            new RenderResourceContentRequest(source, TextureFilter.Nearest, wrap, space) { Deferred = true }).Handle;
    }

    internal RenderResource Shader(string name)
    {
        string path = $"shaders/{name}.wgsl";
        if (assets.TryGetValue(path, out var known)) return known;
        return assets[path] = engine.Graphics.OpenResource(new RenderResourceRequest(path)).Handle;
    }

    public void Dispose()
    {
        foreach (var item in assets.Values) item.Dispose();
        assets.Clear();
    }
}
