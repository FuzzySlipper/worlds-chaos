using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Chaos.Voxels;

/// <summary>One continuous surface over the seeded beds. The terrain rings overlap and sink by different
/// amounts, so none of them owns the waterline. Neighbouring tiles share their edge samples.</summary>
internal sealed class ChaosInlandWater : IDisposable
{
    internal const int Tile = 64;
    private const int Step = 2;
    private const int Cells = Tile / Step;
    private const int Side = Cells + 3; // one sample beyond each edge for the dry bank
    // One stable appearance per world tile, including an extra tile at either map edge.
    private const int Across = (int)ChaosLandRecipe.Size / Tile + 2;
    private const ulong FirstId = 47_000_000;

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly HashSet<(int X, int Z)> possible = [];
    private readonly Dictionary<(int X, int Z), Patch?> resident = [];
    private readonly PriorityQueue<(int X, int Z), int> pending = new();
    private readonly WalkedSpot[] samples = new WalkedSpot[Side * Side];
    private readonly Material material;
    private readonly MaterialRequest fair;
    private readonly List<RenderResource> textures = [];
    private AppearanceFact[] combined = [];
    private (int X, int Z)? centre;
    internal float RippleScale { get; private set; } = .28f;

    private sealed record Patch(MeshResource Mesh, Appearance Look) : IDisposable
    {
        public void Dispose()
        {
            Look.Dispose();
            Mesh.Dispose();
        }
    }

    internal ChaosInlandWater(IEngineContext engine, ChaosLand land)
    {
        this.engine = engine;
        this.land = land;
        Index(land.Map);
        var first = Texture("slope0.png");
        var second = Texture("slope1.png");
        var foam = Texture("foam.png");
        Color white = new(1, 1, 1, 1);
        fair = new MaterialRequest(new Color(1, 1, 1, .72f), default, .155f, white, Vector3.Zero, 0, true, MaterialAlphaMode.Blend, 0)
        {
            NormalMap = first,
            NormalScale = RippleScale,
            Water = new MaterialWater(Color.FromSrgbHex(0x2B7A80), Color.FromSrgbHex(0x1B4B56),
                DepthScale: 2.2f, ShorelineWidth: .22f, FoamThreshold: .62f,
                FoamScroll: new(.025f, .012f), NormalScrollA: new(.006f, .002f), NormalScrollB: new(-.003f, .005f),
                WaveScale: 48, FoamTexture: foam, RippleTexture: second,
                AbsorptionColor: new(.32f, .62f, .68f, 1), AbsorptionDistance: 4.5f, Refraction: .28f),
        };
        material = engine.Graphics.CreateMaterial(fair);
    }

    private RenderResourceReference Texture(string name)
    {
        try
        {
            using var source = engine.Content.OpenReference(new($"textures/water/{name}"));
            var texture = engine.Graphics.OpenResourceFromContent(new RenderResourceContentRequest(
                source, TextureFilter.Linear, TextureWrap.Repeat, TextureColorSpace.Linear) { Deferred = true }).Handle;
            textures.Add(texture);
            return new(texture);
        }
        catch
        {
            // Content-free test hosts can still draw the Engine's procedural ripples and foam.
            return default;
        }
    }

    // A basin reaches the grid cells touching each of its nodes. A reach can curve
    // between nodes, so use its actual winding polyline, including the banks.
    private void Index(LandMap map)
    {
        var grid = map.Fields.Grid;
        foreach (var lake in map.Lakes)
        foreach (int node in lake.Basin)
            Cover(grid.X(node), grid.Z(node), grid.X(node), grid.Z(node), grid.Spacing);

        foreach (var line in map.Rivers.Reaches)
        for (int i = 1; i < line.Length; i++)
        {
            var a = line[i - 1];
            var b = line[i];
            Cover(a.X, a.Z, b.X, b.Z, Math.Max(a.HalfWidth, b.HalfWidth));
        }

        void Cover(double x, double z, double endX, double endZ, double width)
        {
            double pad = width + Step;
            for (int j = TileAt(Math.Min(z, endZ) - pad); j <= TileAt(Math.Max(z, endZ) + pad); j++)
            for (int i = TileAt(Math.Min(x, endX) - pad); i <= TileAt(Math.Max(x, endX) + pad); i++)
                possible.Add((i, j));
        }
    }

    private static int TileAt(double coordinate) => (int)Math.Floor(coordinate / Tile);

    internal void Follow(double worldX, double worldZ, bool fillNow = false)
    {
        int x = TileAt(worldX), z = TileAt(worldZ);
        if (centre != (x, z))
        {
            centre = (x, z);
            pending.Clear();
            // Match the far terrain's circular reach from any point in the viewer's tile.
            int radius = ChaosVoxelCountry.FarSpec.RadiusChunks;
            foreach (var (key, patch) in resident)
            {
                if (WithinReach(key.X - x, key.Z - z, radius)) continue;
                resident.Remove(key);
                patch?.Dispose();
            }
            for (int dz = -radius - 1; dz <= radius + 1; dz++)
            for (int dx = -radius - 1; dx <= radius + 1; dx++)
            {
                var key = (x + dx, z + dz);
                if (WithinReach(dx, dz, radius) && possible.Contains(key) && !resident.ContainsKey(key))
                    pending.Enqueue(key, dx * dx + dz * dz);
            }
        }

        // Initial placement and teleports fill synchronously with the rings. While
        // travelling, spread the new strip at the horizon over several frames.
        int budget = fillNow ? pending.Count : 1;
        while (budget-- > 0 && pending.TryDequeue(out var tile, out _))
        {
            var (i, j) = tile;
            var (vertices, indices) = Surface(land.Ground, i * Tile, j * Tile, samples);
            if (indices.Length == 0)
            {
                resident.Add((i, j), null);
                continue;
            }
            Vector3[] normals = new Vector3[vertices.Length];
            Array.Fill(normals, Vector3.UnitY);
            var mesh = engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
                vertices, normals, default, indices, new MeshGroup[] { new(0, 0, (uint)indices.Length) },
                new MeshMaterialBinding[] { new(0, material) }) { Deferred = true });
            resident.Add((i, j), new(mesh, engine.Graphics.CreateMeshAppearance(mesh)));
        }
    }

    private static bool WithinReach(int dx, int dz, int radius)
    {
        int gapX = Math.Max(0, Math.Abs(dx) - 1), gapZ = Math.Max(0, Math.Abs(dz) - 1);
        return gapX * gapX + gapZ * gapZ <= radius * radius;
    }

    internal static (Vector3[] Vertices, uint[] Indices) Surface(WalkedGround ground, int west, int north, WalkedSpot[]? buffer = null)
    {
        var spots = buffer ?? new WalkedSpot[Side * Side];
        ground.Fill(new GroundPatch(west - Step, north - Step, Step, Side, Side), spots, slopes: false);
        List<Vector3> vertices = [];
        List<uint> indices = [];
        int[] corners = new int[Side * Side];
        for (int z = 1; z <= Cells; z++)
        for (int x = 1; x <= Cells; x++)
        {
            int at = z * Side + x;
            if (!Wet(at) && !Wet(at + 1) && !Wet(at + Side) && !Wet(at + Side + 1)) continue;
            uint a = Corner(at), b = Corner(at + Side), c = Corner(at + Side + 1), d = Corner(at + 1);
            indices.Add(a); indices.Add(b); indices.Add(c);
            indices.Add(a); indices.Add(c); indices.Add(d);
        }
        return (vertices.ToArray(), indices.ToArray());

        bool Wet(int i) => spots[i].Water is WaterKind.Lake or WaterKind.River;

        uint Corner(int i)
        {
            if (corners[i] != 0) return (uint)(corners[i] - 1);
            // Extend only the last quad into the bank. Let the real cubes cut
            // the shoreline. Sea corners at a mouth meet the ocean at sea level.
            double level = spots[i].WaterSurface;
            if (spots[i].Water == WaterKind.None)
            {
                double sum = 0;
                int count = 0;
                for (int row = i - Side; row <= i + Side; row += Side)
                for (int k = row - 1; k <= row + 1; k++)
                    if (Wet(k)) { sum += spots[k].WaterSurface; count++; }
                level = sum / count; // every drawn quad has a wet corner
            }
            vertices.Add(new((i % Side - 1) * Step, (float)level, (i / Side - 1) * Step));
            corners[i] = vertices.Count;
            return (uint)(vertices.Count - 1);
        }
    }

    internal void SetWeather(in WeatherAir air)
    {
        // Change slope, not UV speed. The shader scrolls from absolute time,
        // so changing the speed as a front arrives would jump the pattern.
        float next = Math.Clamp(.18f + .022f * air.Wind.Length() + .018f * air.Rain
            - .08f * Math.Clamp(air.Fog / .006f, 0, 1), .14f, .66f);
        if (Math.Abs(next - RippleScale) < .005f) return;
        RippleScale = next;
        engine.Graphics.UpdateMaterial(new(material, fair with
        {
            NormalScale = RippleScale,
            Roughness = fair.Roughness + .15f * (RippleScale - fair.NormalScale),
        }));
    }

    internal ReadOnlySpan<AppearanceFact> WithWater(ReadOnlySpan<AppearanceFact> facts, long originX, long originZ)
    {
        int size = facts.Length + resident.Count;
        if (combined.Length < size) combined = new AppearanceFact[size];
        facts.CopyTo(combined);
        int count = facts.Length;
        foreach (var ((x, z), patch) in resident)
        {
            if (patch is null) continue;
            ulong id = FirstId + (ulong)((z + Across / 2) * Across + x + Across / 2);
            Vector3 corner = new(x * Tile - originX, 0, z * Tile - originZ);
            combined[count++] = new(id, false, 0, new(corner, Quaternion.Identity, Vector3.One),
                patch.Look, true, RenderLayer.Scene, ShadowCasting.None);
        }
        return combined.AsSpan(0, count);
    }

    public void Dispose()
    {
        foreach (var patch in resident.Values) patch?.Dispose();
        material.Dispose();
        foreach (var texture in textures) texture.Dispose();
    }
}
