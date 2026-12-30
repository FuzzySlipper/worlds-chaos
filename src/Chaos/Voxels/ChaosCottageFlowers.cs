using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private readonly List<uint> plantedSlots = [];

    private Material? GardenCutout(string name, int tileSize, float bend, float glareReduction = 0)
    {
        RenderResource atlas, shader;
        try
        {
            using ContentReference source = engine.Content.OpenReference(new($"textures/foliage/{name}.png"));
            atlas = Keep(engine.Graphics.OpenResourceFromContent(new RenderResourceContentRequest(
                source, TextureFilter.NearestMipmapped, TextureWrap.Clamp) { Deferred = true }).Handle);
            shader = Keep(engine.Graphics.OpenResource(new RenderResourceRequest(
                "shaders/foliage-cards.wgsl") { ShaderKeywords = "GARDEN" }).Handle);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"chaos: omitting cottage {name}: {ex.Message}");
            return null;
        }

        Color white = new(1, 1, 1, 1);
        return Keep(engine.Graphics.CreateMaterial(
            new MaterialRequest(white, new RenderResourceReference(atlas), .94f, white, Vector3.Zero, 0, true)
            {
                AlphaMode = MaterialAlphaMode.Mask,
                AlphaCutoff = .42f,
                WindBend = bend,
                WindFlutter = .008f,
                Foliage = new(true, new(.06f, .07f, .03f)),
                Shader = new MaterialShader(shader, new Vector4(.045f, .12f, tileSize, 4),
                    new Vector4(glareReduction, 0, 0, 0), default, default),
            }));
    }

    private void PlantFlowers()
    {
        Material? material = GardenCutout("garden", 64, bend: .06f);
        if (material is null) return;

        Appearance geranium = Spray(0, .39f, .36f);
        Plant(ChaosCottageSlot.GeraniumSoil, geranium);
        Plant(ChaosCottageSlot.CalendulaSoil, Spray(1, .39f, .37f));
        Plant(ChaosCottageSlot.LavenderSoil, Spray(2, .39f, .54f));
        Plant(ChaosCottageSlot.WindowBoxSoil, geranium, density: 56, scale: .87f);

        Appearance Spray(int tile, float width, float height)
        {
            var mesh = Keep(engine.Graphics.CreateMeshResource(FlowerMesh(material, tile, width, height)));
            return Keep(engine.Graphics.CreateMeshAppearance(mesh));
        }

        void Plant(uint slot, Appearance flowers, float density = 18f, float scale = 1f)
        {
            engine.VoxelScenePresentation.SetScatter(new VoxelSceneScatterRequest(
                presentation, slot, flowers, material, new[] { slot }, density, 38f)
            {
                ScaleMin = .76f * scale, ScaleMax = 1.22f * scale,
                TintLow = new(.53f, .64f, .79f), TintHigh = new(1.08f, 1.04f, .95f),
                CastsShadows = true, MaximumInstances = 128, Seed = 967,
            });
            plantedSlots.Add(slot);
        }
    }

    // A low spread of leaves and two sprays that lean apart. Cap the tallest
    // bloom of each spray so it still has a face when seen from the path above.
    private static MeshResourceCreateRequest FlowerMesh(Material material, int tile, float width, float height)
    {
        List<Vector3> positions = [];
        List<Vector3> normals = [];
        List<Vector2> uv = [];
        List<Color> colours = [];
        List<uint> indices = [];

        // Pixel rectangles in each 64 × 64 cell in garden.png.
        var face = (0, 0, 48, 48);
        var side = (48, 0, 16, 48);
        var cap = (16, 48, 16, 16);
        Card(3, face, new(0, .067f, 0), new(width * .52f, 0, 0), new(0, .06f, -width * .5f), .04f, .22f);
        Stem(new(0, -.014f, .013f), Vector3.UnitX, width, height);
        Stem(new(-.025f, -.014f, -.017f), new(-.29f, 0, .957f), width * .81f, height * .75f);

        return new MeshResourceCreateRequest(
            positions.ToArray(), normals.ToArray(), uv.ToArray(), colours.ToArray(),
            indices.ToArray(), new MeshGroup[] { new(0, 0, (uint)indices.Count) }, new MeshMaterialBinding[] { new(0, material) });

        void Stem(Vector3 root, Vector3 axis, float w, float h)
        {
            Vector3 depth = Vector3.Cross(axis, Vector3.UnitY);
            Vector3 rise = (Vector3.UnitY + depth * .22f) * h;
            Vector3 centre = root + rise * .5f;
            Card(tile, face, centre, axis * (.5f * w), rise * .5f, 0, 1);
            Card(tile, side, centre, depth * (w / 7f), rise * .5f, 0, 1);
            Vector3 flower = root + rise * (38f / 48f);
            Card(tile, cap, flower, axis * (w / 6f), (depth - Vector3.UnitY * .1f) * (w / 7f), .79f, .79f);
        }

        void Card(int column, (int X, int Y, int W, int H) rect,
            Vector3 centre, Vector3 across, Vector3 up, float foot, float tip)
        {
            uint f = (uint)positions.Count;
            Vector3 sky = Vector3.Normalize(Vector3.UnitY + Vector3.Normalize(across) * .45f);
            normals.AddRange([sky, sky, sky, sky]);
            positions.AddRange([centre - across - up, centre + across - up, centre + across + up, centre - across + up]);
            float u0 = column * .25f + rect.X / 256f, u1 = u0 + rect.W / 256f;
            float v0 = rect.Y / 64f, v1 = v0 + rect.H / 64f;
            uv.AddRange([new(u0, v1), new(u1, v1), new(u1, v0), new(u0, v0)]);
            colours.AddRange([Tint(foot), Tint(foot), Tint(tip), Tint(tip)]);
            indices.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
        }

        static Color Tint(float bend) => new(.62f + .48f * bend, .72f + .36f * bend, .87f + .17f * bend, bend);
    }
}
