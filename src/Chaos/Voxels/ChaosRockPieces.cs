using System.Collections.Concurrent;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>
/// Way B of the trial with bare rock (rusty-worlds #13021): a handful of broken pieces of finer cubes, turned and mirrored, set
/// onto the faces of plain slabs where <see cref="RockBreaks"/> says the rock is broken. They are only seen: walking, shots and
/// craters meet the slabs. A piece is gone as soon as a cube behind it is.
/// </summary>
internal sealed class ChaosRockPieces : IDisposable
{
    private const float TileMetres = 8f, ReachMetres = 44f;
    private const int Rocks = 4;

    /// <summary>Width and height of each kind in the ground's cubes.</summary>
    private static readonly (int Wide, int High)[] Kinds = [(26, 18), (20, 26), (30, 12), (14, 14), (18, 9), (10, 20), (10, 10)];
    private static int Shapes => Kinds.Length * 2;

    private readonly IEngineContext engine;
    private readonly ChaosLand land;
    private readonly VegetationField field;
    private readonly List<IDisposable> owned = [];
    private readonly HashSet<(long X, long Z, uint Revision)> working = [];
    private readonly ConcurrentQueue<(VegetationTileRequest Tile, float[] Heights, VegetationRecord[] Records)> done = [];
    private bool disposed;

    internal int Placed { get; private set; }
    private volatile string? LastFault;
    internal string Describe()
    {
        VegetationReadout now = engine.Vegetation.Read(field);
        return $"planted={plantedTiles} tiles at {System.Diagnostics.Stopwatch.GetElapsedTime(0, plantTicks).TotalMilliseconds / Math.Max(1, plantedTiles):0.00} ms pieces placed={Placed} working={working.Count} pending={now.PendingTiles} {now} fault={LastFault}";
    }

    internal ChaosRockPieces(IEngineContext engine, SpatialSession session, ChaosLand land, ChaosVoxelPalette palette, Camera? camera, double x, double z)
    {
        this.engine = engine;
        this.land = land;
        field = engine.Vegetation.Create(new VegetationFieldCreateRequest(session, TileMetres, 1, camera is not null ? VegetationFocus.Following(camera) : VegetationFocus.At(x, 0, z)));
        int fine = land.BareRock.PieceCubes;
        for (int rock = 0; rock < Rocks; rock++)
        {
            ChaosTerrainMaterial kind = (ChaosTerrainMaterial)((int)ChaosTerrainMaterial.Shale + rock);
            VoxelSceneMaterialBinding[] materials = palette.RockPieceBindings(kind);
            for (int shape = 0; shape < Shapes; shape++)
            {
                (VoxelBodyCell size, VoxelBodyCell foot, uint[] slots) = Carve(shape, fine, kind);
                CubeMeshRequest mesh = new CubeMeshRequest(size, ChaosVoxelPitch.Medium / fine, foot, slots, materials) with { CornerOcclusion = ChaosVoxelPalette.CornerShade, Deferred = true };
                Appearance Look(uint step) => Keep(engine.Graphics.CreateMeshAppearance(Keep(engine.Graphics.CreateCubeMesh(mesh with { Step = step }))));
                uint layer = (uint)(rock * Shapes + shape);
                engine.Vegetation.SetLayer(new VegetationLayerRequest(field, layer, Look(1), default(OptionalMaterial), 0, ReachMetres) with { Fade = 1f, CastsShadows = true });
                engine.Vegetation.SetLayerDetail(new VegetationLayerDetailRequest(field, layer, new[] { VegetationLod.Mesh(Look(2), fine == 4 ? 9f : 20f) }, 2f));
            }
        }
    }

    internal void Step()
    {
        if (disposed) return;
        while (done.TryDequeue(out var ready))
        {
            working.Remove((ready.Tile.X, ready.Tile.Z, ready.Tile.Revision));
            engine.Vegetation.CommitTile(new VegetationTileCommit(field, ready.Tile.X, ready.Tile.Z, ready.Tile.Revision, ready.Heights, default, default, ready.Records));
            Placed += ready.Records.Length;
        }
        if (engine.Vegetation.Read(field).PendingTiles == 0) return;
        foreach (VegetationTileRequest tile in engine.Vegetation.ReadRequests(new(field, 0)).ToArray())
        {
            if (working.Count >= 8) break;
            if (working.Add((tile.X, tile.Z, tile.Revision))) Task.Run(() =>
            {
                try { done.Enqueue((tile, HeightsOf(tile.X, tile.Z), Plant(tile.X, tile.Z))); }
                catch (Exception e)
                {
                    LastFault = e.ToString();
                    done.Enqueue((tile, new float[16], []));
                }
            });
        }
    }

    /// <summary>After a blast: the pieces around it are chosen again, without those whose rock is gone.</summary>
    internal void Renew(double minX, double maxX, double minZ, double maxZ) =>
        engine.Vegetation.Invalidate(new VegetationInvalidateRequest(field, minX - 2, minZ - 2, maxX + 2, maxZ + 2));

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        field.Dispose();
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
    }

    private T Keep<T>(T thing) where T : IDisposable
    {
        owned.Add(thing);
        return thing;
    }

    /// <summary>The field goes by the ground's height for what is in reach, so it has to be the real one.</summary>
    private float[] HeightsOf(long tileX, long tileZ)
    {
        float[] heights = new float[4 * 4];
        for (int i = 0; i < heights.Length; i++) heights[i] = (float)land.HeightAt((tileX + i % 4 - 1) * TileMetres, (tileZ + i / 4 - 1) * TileMetres);
        return heights;
    }

    [ThreadStatic] private static ChaosRockPatch? patch;

    private VegetationRecord[] Plant(long tileX, long tileZ)
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        List<VegetationRecord> records = [];
        const int across = (int)(TileMetres / (ChaosRockPatch.Edge * ChaosVoxelPitch.Medium));
        ChaosRockPatch ground = patch ??= new();
        for (int pz = 0; pz < across; pz++)
        for (int px = 0; px < across; px++)
            if (land.TryShapeRockAt((int)tileX * across + px, (int)tileZ * across + pz, ground))
                for (int side = 0; side < 4; side++) OnSide(ground, side, (int)tileX * across * ChaosRockPatch.Edge, (int)tileZ * across * ChaosRockPatch.Edge, records);
        Interlocked.Add(ref plantTicks, System.Diagnostics.Stopwatch.GetTimestamp() - began);
        Interlocked.Increment(ref plantedTiles);
        return [.. records];
    }

    private long plantTicks, plantedTiles;

    /// <summary>Goes along every wall that looks to one side and sets pieces where the rock is broken.</summary>
    private void OnSide(ChaosRockPatch ground, int side, int tileWest, int tileNorth, List<VegetationRecord> records)
    {
        const int edge = ChaosRockPatch.Edge, pad = ChaosRockPatch.Pad, width = ChaosRockPatch.Side;
        (int outX, int outZ) = side switch { 0 => (0, 1), 1 => (1, 0), 2 => (0, -1), _ => (-1, 0) };
        (int alongX, int alongZ) = (outZ, -outX);
        ulong seed = land.BareRock.BreakSeed;
        List<(int Along, int Line, int Low, int Wide, int High)> taken = [];
        for (int z = 0; z < edge; z++)
        for (int x = 0; x < edge; x++)
        {
            int at = (z + pad) * width + x + pad;
            ChaosTerrainMaterial rock = ground.Rocks[at];
            if (rock == ChaosTerrainMaterial.Air) continue;
            int low = ground.Tops[at + outZ * width + outX] + 1, high = ground.Tops[at];
            if (high - low < 8) continue;
            int cx = ground.West + x, cz = ground.North + z;
            int along = cx * alongX + cz * alongZ, line = cx * outX + cz * outZ;
            for (int y = low; y + 8 <= high; y += 2)
            {
                uint chance = Mix(cx, y, cz, side);
                if (chance % 2 != 0) continue;
                double strength = ground.StrengthAt(seed, x, Math.Min(high, y + 6), z);
                if ((chance >> 8 & 1023) / 1023.0 > strength * 1.4) continue;
                int first = (int)((chance >> 18) % (uint)Kinds.Length);
                for (int k = 0; k < Kinds.Length; k++)
                {
                    int kind = (first + k) % Kinds.Length;
                    (int wide, int tall) = Kinds[kind];
                    if (y + tall > high + 1 || !Fits(ground, x, z, y, wide, tall, outX, outZ, alongX, alongZ)) continue;
                    bool free = true;
                    foreach (var other in taken)
                        free &= Math.Abs(other.Line - line) > 3 || Math.Abs(other.Along - along) * 2 >= (other.Wide + wide) * .74 || other.Low >= y + tall - 2 || y >= other.Low + other.High - 2;
                    if (!free) continue;
                    taken.Add((along, line, y, wide, tall));
                    int shape = kind * 2 + (int)(chance >> 28 & 1);
                    // It stands on the middle of the outer side of its cube, and looks outwards.
                    double wx = cx + .5 + outX * .5, wz = cz + .5 + outZ * .5;
                    records.Add(new VegetationRecord((uint)((rock - ChaosTerrainMaterial.Shale) * Shapes + shape),
                        new Vector3((float)(wx - tileWest), y, (float)(wz - tileNorth)) * ChaosVoxelPitch.Medium, MathF.Atan2(outX, outZ), 1f));
                    break;
                }
            }
        }
    }

    private bool Fits(ChaosRockPatch ground, int x, int z, int y, int wide, int tall, int outX, int outZ, int alongX, int alongZ)
    {
        const int width = ChaosRockPatch.Side, pad = ChaosRockPatch.Pad;
        int buried = 0, seen = 0;
        for (int i = -wide / 2; i < wide / 2; i++)
        {
            int px = x + pad + i * alongX, pz = z + pad + i * alongZ;
            if (px < 2 || pz < 2 || px >= width - 2 || pz >= width - 2) continue;
            seen++;
            int at = pz * width + px, back = at - outZ * width - outX, front = at + outZ * width + outX;
            // Thin at its ends, a piece needs rock only behind its middle there.
            bool end = Math.Abs(i) > wide * .36;
            int upTo = y + (end ? tall / 2 : tall) - 1;
            if (ground.Rocks[back] == ChaosTerrainMaterial.Air || ground.Tops[back] < upTo) return false;
            if (ground.Tops[front] >= y + tall / 3) buried++;
        }
        if (seen < wide * .6 || buried > seen * .3) return false;
        for (int i = -wide / 2; i < wide / 2; i += 2)
        for (int h = 0; h < tall; h += 2)
        {
            int cx = ground.West + x + i * alongX, cz = ground.North + z + i * alongZ;
            if (land.IsVoxelCleared(cx, y + h, cz) || land.IsVoxelCleared(cx - outX, y + h, cz - outZ)) return false;
        }
        return true;
    }

    /// <summary>One piece: uneven blocks in courses, thick in the middle and run out to nothing at its rim. Seen from the front, z looks out of the wall.</summary>
    private static (VoxelBodyCell Size, VoxelBodyCell Foot, uint[] Slots) Carve(int shape, int fine, ChaosTerrainMaterial rock)
    {
        (int across, int up) = Kinds[shape / 2];
        bool mirrored = (shape & 1) == 1;
        int wide = across * fine, high = up * fine, back = 2 * fine, most = 3 * fine, deep = back + most + 1;
        uint[] slots = new uint[wide * high * deep];
        uint dark = ChaosRockSlot.Of(ChaosRockSlot.Dark, rock);
        Random random = new(4000 + shape / 2 * 131);
        int[] stands = new int[wide * high];
        bool[] shaded = new bool[wide * high];
        double lean = random.NextDouble() * .5 - .25;
        for (int y = 0; y < high;)
        {
            int course = Math.Min(random.Next(5, 13), high - y);
            for (int x = -random.Next(9); x < wide;)
            {
                int block = random.Next(6, 17);
                double mx = (x + block * .5) / wide * 2 - 1, my = (y + course * .5) / high * 2 - 1;
                double level = 1.2 - Math.Sqrt((mx + lean * my) * (mx + lean * my) + my * my * .8) + (random.NextDouble() - .5) * .5;
                int stand = level <= .08 ? 0 : 1 + (int)(random.NextDouble() * Math.Min(1, level * 1.15) * most * .999);
                int split = course > 5 && random.NextDouble() < .35 ? random.Next(2, course - 2) : 0;
                int lower = stand == 0 ? 0 : Math.Max(0, stand + random.Next(-2, 2));
                if (stand > 0 && random.NextDouble() < .16) stand = lower = 0;
                bool isDark = random.NextDouble() < .14;
                for (int dy = 0; dy < course; dy++)
                for (int dx = Math.Max(0, -x); dx < block && x + dx < wide; dx++)
                {
                    int at = (y + dy) * wide + x + dx, own = Math.Min(dy < split ? lower : stand, most);
                    bool bed = dy == course - 1;
                    stands[at] = bed ? Math.Min(own, stand > 2 ? 1 : 0) : own;
                    shaded[at] = isDark || bed || random.NextDouble() < .02;
                }
                x += block;
            }
            y += course;
        }
        for (int y = 0; y < high; y++)
        for (int x = 0; x < wide; x++)
        {
            int own = stands[y * wide + x];
            if (own == 0) continue;
            for (int z = 0; z < back + own; z++)
            {
                bool open = y == high - 1 || back + stands[(y + 1) * wide + x] <= z;
                bool moss = open && z >= back && (Mix(x / 3, y, z / 2, shape / 2) & 255) < 50;
                slots[(z * high + y) * wide + (mirrored ? wide - 1 - x : x)] = moss ? ChaosRockSlot.Moss : shaded[y * wide + x] ? dark : (uint)rock;
            }
        }
        return (new((uint)wide, (uint)high, (uint)deep), new((uint)wide / 2, 0, (uint)back), slots);
    }

    private static uint Mix(int a, int b, int c, int d)
    {
        uint h = (uint)a * 0x8DA6B343u ^ (uint)b * 0xD8163841u ^ (uint)c * 0xCB1AB31Fu ^ (uint)d * 0x165667B1u;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return h ^ (h >> 15);
    }
}
