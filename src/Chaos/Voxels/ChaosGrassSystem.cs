using System.Numerics;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>Selectable grass rendering methods for head-to-head visual and performance comparison.</summary>
internal enum ChaosGrassMode
{
    /// <summary>No grass blades (bare small-cube terrain baseline).</summary>
    None,

    /// <summary>Actual 12.5 cm small-cube grass &amp; wildflower voxels baked into Ring 0's SpatialSession.</summary>
    Voxels,

    /// <summary>Fake 6.25 cm small-cube stalk &amp; flower meshes scattered via VoxelScenePresentation.SetScatter.</summary>
    CubeFlora,

    /// <summary>Rusty-Dagger style perturbed fake-voxel blade prisms + crossed pixel-art tufts via SetScatter.</summary>
    DaggerFlora,

    /// <summary>Low fans of grass and drifts of taller seed heads over painted turf.</summary>
    Painted,
}

/// <summary>
/// Owns scatter-based grass on Ring 0 and Ring 1's <see cref="VoxelScenePresentation"/>s.
/// Switches cleanly at runtime so Patch can compare visual look and GPU pass cost side-by-side.
/// </summary>
internal sealed class ChaosGrassSystem : IDisposable
{
    private const uint PrimaryScatterId = 0;
    private const uint SecondaryScatterId = 1;
    private const float FloraReach = 78f;

    private static readonly uint[] LushGroundSlots =
    [
        (uint)ChaosTerrainMaterial.Grass,
        (uint)ChaosTerrainMaterial.Meadow,
        (uint)ChaosTerrainMaterial.ForestFloor,
    ];

    private static readonly uint[] SunnyFlowerSlots =
    [
        (uint)ChaosTerrainMaterial.Grass,
        (uint)ChaosTerrainMaterial.Meadow,
    ];

    private readonly IEngineContext engine;
    private readonly VoxelScenePresentation nearPresentation;
    private readonly VoxelScenePresentation midPresentation;
    private readonly List<IDisposable> owned = [];

    // CubeFlora: crisp 6.25 cm fake-voxel stalks + cube flower sprigs (zero alpha overdraw).
    private readonly Material cubeGrassMat;
    private readonly Appearance cubeGrassLook;
    private readonly Appearance cubeFlowerLook;

    // DaggerFlora: perturbed fake-voxel jagged blade clumps + crossed pixel-art tuft.png cards.
    private readonly Material perturbedBladeMat;
    private readonly Appearance perturbedBladeLook;
    private readonly Material? daggerTuftMat;
    private readonly Appearance? daggerTuftLook;
    private readonly (Appearance Look, Material Material) shortGrass;
    private readonly (Appearance Look, Material Material) longGrass;

    private ChaosGrassMode mode = ChaosGrassMode.None;
    private bool disposed;

    internal ChaosGrassSystem(IEngineContext engine, VoxelScenePresentation nearPresentation, VoxelScenePresentation midPresentation)
    {
        this.engine = engine;
        this.nearPresentation = nearPresentation;
        this.midPresentation = midPresentation;

        // 1. CubeFlora materials & meshes (solid 6.25 cm fake small cubes with wind sway).
        cubeGrassMat = Keep(engine.Graphics.CreateMaterial(
            new MaterialRequest(new Color(1, 1, 1, 1), default, 0.88f, new Color(1, 1, 1, 1), Vector3.Zero, 0, false) with
            {
                FlatShading = true,
                WindBend = 0.045f,
                WindFlutter = 0.065f,
            }));
        cubeGrassLook = Keep(engine.Graphics.CreateMeshAppearance(
            Keep(engine.Graphics.CreateMeshResource(BuildFakeCubeGrassClump(cubeGrassMat, withFlowers: false, seed: 101)))));
        cubeFlowerLook = Keep(engine.Graphics.CreateMeshAppearance(
            Keep(engine.Graphics.CreateMeshResource(BuildFakeCubeGrassClump(cubeGrassMat, withFlowers: true, seed: 202)))));

        // 2. DaggerFlora materials & meshes: perturbed fake-voxel blade prisms + rusty-dagger pixel tuft cards.
        perturbedBladeMat = Keep(engine.Graphics.CreateMaterial(
            new MaterialRequest(new Color(1, 1, 1, 1), default, 0.86f, new Color(1, 1, 1, 1), Vector3.Zero, 0, true) with
            {
                FlatShading = true,
                WindBend = 0.095f,
                WindFlutter = 0.14f,
            }));
        perturbedBladeLook = Keep(engine.Graphics.CreateMeshAppearance(
            Keep(engine.Graphics.CreateMeshResource(BuildPerturbedVoxelClump(perturbedBladeMat, seed: 303)))));

        RenderResource? tuftTex = TryOpenTexture(engine, "textures/foliage/dagger-tuft.png");
        if (tuftTex is not null)
        {
            daggerTuftMat = Keep(engine.Graphics.CreateMaterial(
                new MaterialRequest(new Color(1, 1, 1, 1), new RenderResourceReference(tuftTex), 0.90f, new Color(1, 1, 1, 1), Vector3.Zero, 0, true) with
                {
                    AlphaMode = MaterialAlphaMode.Mask,
                    AlphaCutoff = 0.50f,
                    WindBend = 0.085f,
                    WindFlutter = 0.12f,
                }));
            daggerTuftLook = Keep(engine.Graphics.CreateMeshAppearance(
                Keep(engine.Graphics.CreateMeshResource(BuildDaggerCrossedTuft(daggerTuftMat, width: 0.58f, height: 0.46f)))));
        }

        RenderResource? verge = TryOpenTexture(engine, "textures/foliage/verge.png", TextureFilter.NearestMipmapped);
        RenderResource? meadow = verge is null ? null : Keep(engine.Graphics.OpenResource(
            new RenderResourceRequest("shaders/meadow.wgsl") { ShaderKeywords = "TUFT" }).Handle);

        shortGrass = Fans(tall: false);
        longGrass = Fans(tall: true);

        (Appearance, Material) Fans(bool tall)
        {
            if (verge is null || meadow is null) return (perturbedBladeLook, perturbedBladeMat);
            Material material = Keep(engine.Graphics.CreateMaterial(
                new MaterialRequest(new Color(1, 1, 1, 1), new RenderResourceReference(verge), .94f, new Color(1, 1, 1, 1), Vector3.Zero, 0, true)
                {
                    AlphaMode = MaterialAlphaMode.Mask,
                    AlphaCutoff = .42f,
                    WindBend = .18f,
                    WindFlutter = tall ? .035f : .012f,
                    Shader = new MaterialShader(meadow, new Vector4(tall ? 1 : 0, 0, 0, 0)),
                }));
            var mesh = Keep(engine.Graphics.CreateMeshResource(BuildFans(material, tall)));
            return (Keep(engine.Graphics.CreateMeshAppearance(mesh)), material);
        }
    }

    internal ChaosGrassMode Mode => mode;

    internal void ApplyMode(ChaosGrassMode next)
    {
        if (disposed || mode == next) return;
        mode = next;

        switch (next)
        {
            case ChaosGrassMode.None:
            case ChaosGrassMode.Voxels:
                RemoveAllScatter();
                break;
            case ChaosGrassMode.CubeFlora:
                ApplyCubeFlora();
                break;
            case ChaosGrassMode.DaggerFlora:
                ApplyDaggerFlora();
                break;
            case ChaosGrassMode.Painted:
                ApplyPaintedGrass();
                break;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        RemoveAllScatter();
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private void RemoveAllScatter()
    {
        engine.VoxelScenePresentation.RemoveScatter(new VoxelSceneScatterRemoval(nearPresentation, PrimaryScatterId));
        engine.VoxelScenePresentation.RemoveScatter(new VoxelSceneScatterRemoval(nearPresentation, SecondaryScatterId));
        engine.VoxelScenePresentation.RemoveScatter(new VoxelSceneScatterRemoval(midPresentation, PrimaryScatterId));
    }

    private void ApplyCubeFlora()
    {
        // Carry the grass across the full near surface. The coarser ring only starts at 72 m.
        engine.VoxelScenePresentation.SetScatter(
            new VoxelSceneScatterRequest(nearPresentation, PrimaryScatterId, cubeGrassLook, cubeGrassMat, LushGroundSlots, 3.6f, FloraReach) with
            {
                ScaleMin = 0.78f,
                ScaleMax = 1.32f,
                TintLow = new Vector3(0.76f, 0.84f, 0.66f),
                TintHigh = new Vector3(1.18f, 1.14f, 0.88f),
                SlopeLimitDegrees = 36f,
                Align = 0.20f,
                MaximumInstances = 36_000,
                Seed = 701,
            });

        // Scattered 6.25 cm cube wildflowers on sunny grass & meadow.
        engine.VoxelScenePresentation.SetScatter(
            new VoxelSceneScatterRequest(nearPresentation, SecondaryScatterId, cubeFlowerLook, cubeGrassMat, SunnyFlowerSlots, 0.45f, 34f) with
            {
                ScaleMin = 0.85f,
                ScaleMax = 1.25f,
                TintLow = new Vector3(0.92f, 0.92f, 0.88f),
                TintHigh = new Vector3(1.08f, 1.06f, 1.02f),
                SlopeLimitDegrees = 32f,
                Align = 0.15f,
                MaximumInstances = 6_000,
                Seed = 709,
            });

        // Mid Ring 1: lighter continuation out to 80 m so grass doesn't cut off sharply at Ring 0's border.
        engine.VoxelScenePresentation.SetScatter(
            new VoxelSceneScatterRequest(midPresentation, PrimaryScatterId, cubeGrassLook, cubeGrassMat, LushGroundSlots, 1.15f, FloraReach) with
            {
                ScaleMin = 0.90f,
                ScaleMax = 1.45f,
                TintLow = new Vector3(0.78f, 0.84f, 0.68f),
                TintHigh = new Vector3(1.15f, 1.10f, 0.86f),
                SlopeLimitDegrees = 34f,
                Align = 0.25f,
                MaximumInstances = 22_000,
                Seed = 719,
            });
    }

    private void ApplyPaintedGrass()
    {
        // Both layers fade within the detailed ring. Use the same seed on
        // the coarse surface when it fills in during streaming.
        engine.VoxelScenePresentation.SetScatter(new VoxelSceneScatterRequest(
            nearPresentation, SecondaryScatterId, shortGrass.Look, shortGrass.Material, LushGroundSlots, 4.1f, 32f)
        {
            ScaleMin = .72f, ScaleMax = 1.25f, Align = .18f, Fade = 14f,
            TintLow = new(.74f, .85f, .87f), TintHigh = new(1.12f, 1.08f, .97f),
            MaximumInstances = 18_000, Seed = 883,
        });
        Drifts(nearPresentation);
        Drifts(midPresentation);

        void Drifts(VoxelScenePresentation scene) =>
            engine.VoxelScenePresentation.SetScatter(new VoxelSceneScatterRequest(
                scene, PrimaryScatterId, longGrass.Look, longGrass.Material, LushGroundSlots, 1.22f, 56f)
            {
                ScaleMin = .70f, ScaleMax = 1.28f, Align = .12f, Fade = 24f,
                TintLow = new(.69f, .79f, .77f), TintHigh = new(1.15f, 1.06f, .90f),
                MaximumInstances = 14_000, Seed = 887,
            });
    }

    // Offset the roots so the fans overlap without crossing down one central seam.
    private static MeshResourceCreateRequest BuildFans(Material material, bool tall)
    {
        List<Vector3> pos = [];
        List<Vector2> uv = [];
        List<Color> col = [];
        List<uint> idx = [];

        if (tall)
        {
            Fan(3, -.12f, -.06f, .16f, .68f, .57f);
            Fan(0, .14f, .09f, 1.15f, .64f, .50f);
            Fan(1, .04f, -.14f, 2.34f, .56f, .43f);
            Fan(2, .21f, -.19f, .64f, .54f, .40f);
        }
        else
        {
            Fan(2, -.05f, .06f, 0, .51f, .26f);
            Fan(1, .07f, -.04f, 1.44f, .42f, .23f);
        }
        return new MeshResourceCreateRequest(
            pos.ToArray(), Enumerable.Repeat(Vector3.UnitY, pos.Count).ToArray(), uv.ToArray(), col.ToArray(),
            idx.ToArray(), new MeshGroup[] { new(0, 0, (uint)idx.Count) }, new MeshMaterialBinding[] { new(0, material) });

        void Fan(int tile, float x, float z, float yaw, float width, float height)
        {
            Vector3 root = new(x, -.018f, z);
            Vector3 across = new Vector3(MathF.Cos(yaw), 0, MathF.Sin(yaw)) * (width * .5f);
            Vector3 top = root + Vector3.UnitY * height + Vector3.Cross(across, Vector3.UnitY) * .13f;
            uint f = (uint)pos.Count;
            pos.AddRange([root - across, root + across, top + across, top - across]);
            float left = tile * .25f, right = left + .25f;
            uv.AddRange([new(left, 1), new(right, 1), new(right, 0), new(left, 0)]);
            col.AddRange([new(.84f, .88f, .94f, 0), new(.84f, .88f, .94f, 0), new(1, 1, 1, 1), new(1, 1, 1, 1)]);
            idx.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
        }
    }

    private void ApplyDaggerFlora()
    {
        // Near Ring 0: perturbed fake-voxel jagged blade clumps (solid geometry, dark mossy roots -> sunlit VGA tips).
        engine.VoxelScenePresentation.SetScatter(
            new VoxelSceneScatterRequest(nearPresentation, PrimaryScatterId, perturbedBladeLook, perturbedBladeMat, LushGroundSlots, 3.2f, FloraReach) with
            {
                ScaleMin = 0.78f,
                ScaleMax = 1.38f,
                TintLow = new Vector3(0.74f, 0.82f, 0.64f),
                TintHigh = new Vector3(1.22f, 1.16f, 0.86f),
                SlopeLimitDegrees = 38f,
                Align = 0.35f,
                MaximumInstances = 32_000,
                Seed = 801,
            });

        // Crossed rusty-dagger pixel-art tuft cards layered through the meadow for classic crunchy VGA silhouettes.
        if (daggerTuftLook is not null && daggerTuftMat is not null)
        {
            engine.VoxelScenePresentation.SetScatter(
                new VoxelSceneScatterRequest(nearPresentation, SecondaryScatterId, daggerTuftLook, daggerTuftMat, LushGroundSlots, 2.2f, 40f) with
                {
                    ScaleMin = 0.72f,
                    ScaleMax = 1.35f,
                    TintLow = ChaosVoxelPalette.Linear(0x365C1E),
                    TintHigh = ChaosVoxelPalette.Linear(0x6D9634),
                    SlopeLimitDegrees = 38f,
                    Align = 0.30f,
                    MaximumInstances = 24_000,
                    Seed = 811,
                });
        }
        else
        {
            engine.VoxelScenePresentation.RemoveScatter(new VoxelSceneScatterRemoval(nearPresentation, SecondaryScatterId));
        }

        // Mid Ring 1 continuation out to 80 m.
        engine.VoxelScenePresentation.SetScatter(
            new VoxelSceneScatterRequest(midPresentation, PrimaryScatterId, perturbedBladeLook, perturbedBladeMat, LushGroundSlots, 1.1f, FloraReach) with
            {
                ScaleMin = 0.90f,
                ScaleMax = 1.45f,
                TintLow = new Vector3(0.76f, 0.82f, 0.66f),
                TintHigh = new Vector3(1.18f, 1.12f, 0.86f),
                SlopeLimitDegrees = 35f,
                Align = 0.30f,
                MaximumInstances = 22_000,
                Seed = 821,
            });
    }

    /// <summary>
    /// Builds a clump of crisp 6.25 cm square voxel-stalk boxes (fake small cubes via scatter).
    /// Vertex colors carry root-to-tip shading and alpha carries wind-sway weight.
    /// </summary>
    private static MeshResourceCreateRequest BuildFakeCubeGrassClump(Material material, bool withFlowers, int seed)
    {
        const float cube = 0.0625f;
        Random rng = new(seed);
        List<Vector3> pos = [], norm = [];
        List<Vector2> uv = [];
        List<Color> col = [];
        List<uint> idx = [];

        // True linear RGB matching the rich VGA mossy-green shadow bases and warm sunlit olive-gold tips.
        Vector3 rootRgb = ChaosVoxelPalette.Linear(0x162A0D);
        Vector3 midRgb = ChaosVoxelPalette.Linear(0x3A6422);
        Vector3 tipRgb = ChaosVoxelPalette.Linear(0x6D9632);
        Vector3 dryRgb = ChaosVoxelPalette.Linear(0x9E8E3A);

        int stalks = withFlowers ? 7 : 10;
        for (int s = 0; s < stalks; s++)
        {
            float ang = s * 2.39996f + (float)(rng.NextDouble() * 0.5);
            float dist = (withFlowers ? 0.22f : 0.28f) * MathF.Sqrt((s + 0.4f) / stalks);
            // Snap stalk centres onto a 6.25 cm sub-grid so they read as authentic small cubes.
            float ox = MathF.Round(MathF.Cos(ang) * dist / cube) * cube;
            float oz = MathF.Round(MathF.Sin(ang) * dist / cube) * cube;
            int tiers = rng.Next(3, 9); // 18.75 cm .. 50 cm tall
            float h = tiers * cube;
            float leanX = (float)((rng.NextDouble() - 0.5) * 0.025);
            float leanZ = (float)((rng.NextDouble() - 0.5) * 0.025);
            bool dry = !withFlowers && rng.NextDouble() < 0.09;
            float shadeJitter = 0.86f + (float)rng.NextDouble() * 0.28f;

            Vector3 cBot = rootRgb * shadeJitter;
            Vector3 cTop = (dry ? dryRgb : (tiers >= 6 ? tipRgb : midRgb)) * shadeJitter;
            AddVoxelPillar(pos, norm, uv, col, idx, new Vector3(ox, -0.02f, oz), cube, h + 0.02f, leanX, leanZ, cBot, cTop, 0f, 1f);

            if (withFlowers && s < 2)
            {
                Vector3 budColor = s == 0 ? ChaosVoxelPalette.Linear(0xE8C438) : ChaosVoxelPalette.Linear(0x6C74D4);
                AddVoxelPillar(pos, norm, uv, col, idx, new Vector3(ox + leanX, h, oz + leanZ), cube * 1.1f, cube * 1.1f, 0f, 0f, budColor * 0.75f, budColor, 1f, 1f);
            }
        }

        return new MeshResourceCreateRequest(
            pos.ToArray(), norm.ToArray(), uv.ToArray(), col.ToArray(), idx.ToArray(),
            new MeshGroup[] { new(0, 0, (uint)idx.Count) },
            new MeshMaterialBinding[] { new(0, material) });
    }

    private static void AddVoxelPillar(
        List<Vector3> pos, List<Vector3> norm, List<Vector2> uv, List<Color> col, List<uint> idx,
        Vector3 baseCenter, float width, float height, float leanX, float leanZ,
        Vector3 botRgb, Vector3 topRgb, float botWind, float topWind)
    {
        float hw = width * 0.5f;
        Vector3 b0 = baseCenter + new Vector3(-hw, 0, -hw);
        Vector3 b1 = baseCenter + new Vector3(hw, 0, -hw);
        Vector3 b2 = baseCenter + new Vector3(hw, 0, hw);
        Vector3 b3 = baseCenter + new Vector3(-hw, 0, hw);
        Vector3 topShift = new(leanX, height, leanZ);
        Vector3 t0 = b0 + topShift, t1 = b1 + topShift, t2 = b2 + topShift, t3 = b3 + topShift;

        Color cB = new(botRgb.X, botRgb.Y, botRgb.Z, botWind);
        Color cT = new(topRgb.X, topRgb.Y, topRgb.Z, topWind);

        void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, Color k0, Color k1)
        {
            // Blend normals partially upward so grass pillars light as cohesive lush turf rather than stark dark slivers.
            Vector3 blended = Vector3.Normalize(Vector3.Lerp(n, Vector3.UnitY, 0.45f));
            uint f = (uint)pos.Count;
            pos.AddRange([p0, p1, p2, p3]);
            norm.AddRange([blended, blended, blended, blended]);
            uv.AddRange([Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY]);
            col.AddRange([k0, k0, k1, k1]);
            idx.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
        }

        Quad(b0, b1, t1, t0, -Vector3.UnitZ, cB, cT);
        Quad(b1, b2, t2, t1, Vector3.UnitX, cB, cT);
        Quad(b2, b3, t3, t2, Vector3.UnitZ, cB, cT);
        Quad(b3, b0, t0, t3, -Vector3.UnitX, cB, cT);
        Quad(t0, t1, t2, t3, Vector3.UnitY, cT, cT);
    }

    /// <summary>
    /// Builds a perturbed fake-voxel grass clump (inspired by rusty-dagger &amp; rusty-wandering GrassBlades):
    /// 18 bent, jagged, twisted blocky tapered blades radiating from one root with deep VGA mossy shadows to bright tips.
    /// </summary>
    private static MeshResourceCreateRequest BuildPerturbedVoxelClump(Material material, int seed)
    {
        Random rng = new(seed);
        List<Vector3> pos = [], norm = [];
        List<Vector2> uv = [];
        List<Color> col = [];
        List<uint> idx = [];

        Vector3 root = ChaosVoxelPalette.Linear(0x13240B);
        Vector3 body = ChaosVoxelPalette.Linear(0x31581D);
        Vector3 tip = ChaosVoxelPalette.Linear(0x68902F);
        Vector3 dry = ChaosVoxelPalette.Linear(0x9C8A38);

        const int bladeCount = 18;
        const int segments = 3;
        for (int b = 0; b < bladeCount; b++)
        {
            float az = (float)(rng.NextDouble() * Math.Tau);
            float rad = 0.32f * MathF.Pow((float)rng.NextDouble(), 0.7f);
            Vector3 basePos = new(MathF.Cos(az) * rad, -0.02f, MathF.Sin(az) * rad);
            float leanAz = az + (float)((rng.NextDouble() - 0.5) * 1.1);
            Vector3 outward = new(MathF.Cos(leanAz), 0, MathF.Sin(leanAz));
            float lean = 0.18f + (float)rng.NextDouble() * 0.45f;
            float height = 0.22f + (float)rng.NextDouble() * 0.40f;
            float width = 0.036f + (float)rng.NextDouble() * 0.024f; // Chunky fake-voxel blade width
            float twist = (float)((rng.NextDouble() - 0.5) * 1.3);
            Vector3 across = Vector3.Normalize(Vector3.Transform(Vector3.Cross(Vector3.UnitY, outward), Quaternion.CreateFromAxisAngle(Vector3.UnitY, twist)));
            bool isDry = rng.NextDouble() < 0.08;
            float jitter = 0.86f + (float)rng.NextDouble() * 0.28f;

            uint first = (uint)pos.Count;
            for (int step = 0; step <= segments; step++)
            {
                float t = step / (float)segments;
                // Stepped/perturbed bend so blades read as crunchy blocky voxel ribbons rather than smooth splines.
                float bend = lean * (t + 0.48f * t * t);
                float jagged = step is 1 or 2 ? (float)((rng.NextDouble() - 0.5) * 0.018) : 0f;
                Vector3 center = basePos + outward * (bend * height) + across * jagged + Vector3.UnitY * (height * t * (1f - 0.22f * bend * bend));
                float hw = width * 0.5f * MathF.Pow(1f - t * 0.85f, 0.65f);
                Vector3 face = Vector3.Normalize(Vector3.Cross(across, outward * lean + Vector3.UnitY));
                Vector3 n = Vector3.Normalize(Vector3.Lerp(face, Vector3.UnitY, 0.42f));
                Vector3 rgb = (t < 0.5f ? Vector3.Lerp(root, body, t * 2f) : Vector3.Lerp(body, isDry ? dry : tip, (t - 0.5f) * 2f)) * jitter;
                Color c = new(rgb.X, rgb.Y, rgb.Z, t);

                if (step < segments)
                {
                    pos.AddRange([center - across * hw, center + across * hw]);
                    norm.AddRange([n, n]);
                    uv.AddRange([new Vector2(0, t), new Vector2(1, t)]);
                    col.AddRange([c, c]);
                }
                else
                {
                    pos.Add(center);
                    norm.Add(n);
                    uv.Add(new Vector2(0.5f, 1f));
                    col.Add(c);
                }
            }

            for (int step = 0; step < segments - 1; step++)
            {
                uint a = first + (uint)(step * 2);
                idx.AddRange([a, a + 1, a + 3, a, a + 3, a + 2]);
            }
            uint last = first + (uint)((segments - 1) * 2);
            idx.AddRange([last, last + 1, last + 2]);
        }

        return new MeshResourceCreateRequest(
            pos.ToArray(), norm.ToArray(), uv.ToArray(), col.ToArray(), idx.ToArray(),
            new MeshGroup[] { new(0, 0, (uint)idx.Count) },
            new MeshMaterialBinding[] { new(0, material) });
    }

    /// <summary>Three crossed pixel-art tuft quads at 60-degree intervals (matching rusty-dagger DaggerfallGroundCover.Tuft).</summary>
    private static MeshResourceCreateRequest BuildDaggerCrossedTuft(Material material, float width, float height)
    {
        const float footV = 0.52f;
        List<Vector3> pos = [], norm = [];
        List<Vector2> uv = [];
        List<Color> col = [];
        List<uint> idx = [];

        for (int q = 0; q < 3; q++)
        {
            float angle = q * MathF.PI / 3f;
            Vector3 across = new(MathF.Cos(angle) * width * 0.5f, 0, MathF.Sin(angle) * width * 0.5f);
            uint f = (uint)pos.Count;
            pos.AddRange([-across, across, across + Vector3.UnitY * height, -across + Vector3.UnitY * height]);
            norm.AddRange([Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY]);
            uv.AddRange([new Vector2(0, footV), new Vector2(1, footV), new Vector2(1, 0), new Vector2(0, 0)]);
            col.AddRange([new Color(0.65f, 0.65f, 0.65f, 0f), new Color(0.65f, 0.65f, 0.65f, 0f), new Color(1f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 1f)]);
            idx.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
        }

        return new MeshResourceCreateRequest(
            pos.ToArray(), norm.ToArray(), uv.ToArray(), col.ToArray(), idx.ToArray(),
            new MeshGroup[] { new(0, 0, (uint)idx.Count) },
            new MeshMaterialBinding[] { new(0, material) });
    }

    private RenderResource? TryOpenTexture(IEngineContext eng, string path, TextureFilter filter = TextureFilter.Nearest)
    {
        try
        {
            using ContentReference source = eng.Content.OpenReference(new(path));
            return Keep(eng.Graphics.OpenResourceFromContent(
                new RenderResourceContentRequest(source, filter, TextureWrap.Clamp) { Deferred = true }).Handle);
        }
        catch
        {
            return null;
        }
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        owned.Add(resource);
        return resource;
    }
}
