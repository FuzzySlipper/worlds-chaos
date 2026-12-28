using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Chaos.Voxels;

/// <summary>
/// Paint guides for rock.wgsl. The hillside gives the direction of a large face.
/// Close to the eye, the actual broken cubes give its lips, hollows and patches of moss.
/// Built off the update from the same land and recorded edits as the terrain rings.
/// </summary>
internal sealed class RockLightMap(ChaosLand land)
{
    // Average blocks of 2³ small cubes first. The resulting 24 m box has
    // 96 horizontal slices, laid out 12 by 8 in a single linear texture.
    private const int Chunks = 6;
    private const int Block = ChaosVoxelRing.ChunkEdge / 2;
    internal const int Side = Chunks * Block;
    internal const int Columns = 12;
    internal const int Width = Side * Columns;
    internal const int Height = Side * (Side / Columns);
    internal const float Half = Side * ChaosVoxelPitch.Medium;

    private const int HillSide = 128;
    private const int HillStep = 2;
    internal const int HillMetres = HillSide * HillStep;

    internal static byte[] Hillside(WalkedGround ground, Vector3 centre)
    {
        const int stride = HillSide + 2;
        const int corner = HillMetres / 2 + HillStep / 2;
        var heights = new double[stride * stride];
        ground.Fill(new GroundPatch(centre.X - corner, centre.Z - corner, HillStep, stride, stride), heights);
        byte[] pixels = new byte[HillSide * HillSide * 4];
        for (int z = 0; z < HillSide; z++)
        for (int x = 0; x < HillSide; x++)
        {
            int i = (z + 1) * stride + x + 1;
            var n = Vector3.Normalize(new((float)(heights[i - 1] - heights[i + 1]), 2 * HillStep,
                (float)(heights[i - stride] - heights[i + stride])));
            int at = (z * HillSide + x) * 4;
            pixels[at] = Signed(n.X);
            pixels[at + 1] = Signed(n.Z);
            pixels[at + 3] = 255;
        }
        return Png(HillSide, HillSide, pixels);
    }

    // Keep just the last 6³ chunks on the worker. When walking a chunk east
    // only the entering strip is new. A cell packs 0..8 solids in the low
    // nibble and 0..8 moss cubes in the high nibble.
    private sealed record Counts(byte[] Cells, bool HasRock);
    private Dictionary<(int X, int Y, int Z), Counts?> previous = [];
    private long version = -1;

    internal byte[]? Ledges(Vector3 centre, CancellationToken cancel)
    {
        long edits = land.EditVersion;
        if (version != edits) previous.Clear();
        version = edits;
        Dictionary<(int X, int Y, int Z), Counts?> next = new(Chunks * Chunks * Chunks);
        var sampler = new ChaosVoxelRing.ChaosChunkSampler(land, ChaosVoxelCountry.NearSpec, ChaosVoxelCountry.NearChunkMetres);
        int west = (int)(centre.X / ChaosVoxelCountry.NearChunkMetres) - Chunks / 2;
        int low = (int)(centre.Y / ChaosVoxelCountry.NearChunkMetres) - Chunks / 2;
        int north = (int)(centre.Z / ChaosVoxelCountry.NearChunkMetres) - Chunks / 2;
        uint[] chunk = new uint[ChaosVoxelRing.ChunkVolume];
        var occupancy = ArrayPool<Vector2>.Shared.Rent(Side * Side * Side);
        try
        {
            Array.Clear(occupancy, 0, Side * Side * Side);
            bool found = false;
            for (int z = 0; z < Chunks; z++)
            for (int x = 0; x < Chunks; x++)
            {
                if (cancel.IsCancellationRequested) return null;
                VoxelColumnExtent? extent = null;
                for (int y = 0; y < Chunks; y++)
                {
                    var key = (west + x, low + y, north + z);
                    if (!previous.TryGetValue(key, out var counts))
                    {
                        extent ??= sampler.Extent(west + x, north + z);
                        if (low + y >= extent.Value.Lowest && low + y <= extent.Value.Highest)
                            counts = Reduce(sampler.SampleRawChunk(west + x, low + y, north + z, chunk));
                    }
                    next.Add(key, counts);
                    if (counts == null) continue;
                    found |= counts.HasRock;
                    Unpack(counts.Cells, occupancy, Block * (x + Side * (z + Side * y)));
                }
            }
            previous = next;
            return found && !cancel.IsCancellationRequested ? Paint(occupancy) : null;
        }
        finally { ArrayPool<Vector2>.Shared.Return(occupancy); }
    }

    // The chunk is X,Y,Z. The lighting volume is X,Z,Y so each horizontal
    // slice is contiguous.
    private static Counts Reduce(uint[] chunk)
    {
        byte[] cells = new byte[Block * Block * Block];
        bool rock = false;
        const int edge = ChaosVoxelRing.ChunkEdge;
        for (int z = 0; z < edge; z++)
        for (int y = 0; y < edge; y++)
        {
            int at = Block * (z / 2 + Block * (y / 2));
            int row = edge * (y + edge * z);
            for (int x = 0; x < edge; x++)
            {
                uint slot = chunk[row + x];
                if (slot == 0) continue;
                rock |= ChaosRockSlot.IsRock(slot);
                cells[at + x / 2] += (byte)(slot == ChaosRockSlot.Moss ? 17 : 1);
            }
        }
        return new(cells, rock);
    }

    private static void Unpack(byte[] cells, Vector2[] occupancy, int first)
    {
        int source = 0;
        for (int y = 0; y < Block; y++)
        for (int z = 0; z < Block; z++)
        {
            int row = first + Side * (z + Side * y);
            for (int x = 0; x < Block; x++)
            {
                int b = cells[source++];
                occupancy[row + x] = new((b & 15) * .125f, (b >> 4) * .125f);
            }
        }
    }

    private static byte[] Paint(Vector2[] occupancy)
    {
        var pool = ArrayPool<Vector2>.Shared;
        var fine = pool.Rent(Side * Side * Side);
        var broad = pool.Rent(Side * Side * Side);
        try
        {
            // Two scales, about 18 and 40 cm. The fine scale follows a broken
            // corner while the broad one carries light across several steps.
            Smooth(occupancy, fine, broad, narrow: true);
            Smooth(fine, broad, occupancy, narrow: false);
            byte[] pixels = new byte[Width * Height * 4];
            for (int y = 1; y < Side - 1; y++)
            for (int z = 1; z < Side - 1; z++)
            for (int x = 1; x < Side - 1; x++)
            {
                int i = x + Side * (z + Side * y);
                int at = (x + (y % Columns) * Side + (z + (y / Columns) * Side) * Width) * 4;
                if (broad[i].X is < .005f or > .995f)
                {
                    pixels[at] = pixels[at + 1] = pixels[at + 2] = 128;
                    continue;
                }
                Vector3 n = .54f * Gradient(fine, i) + .46f * Gradient(broad, i);
                // Octahedral normal in RG, convexity in B, moss in A.
                n /= Math.Abs(n.X) + Math.Abs(n.Y) + Math.Abs(n.Z) + 1e-7f;
                float nx = n.X, nz = n.Z;
                if (n.Y < 0)
                {
                    nx = MathF.CopySign(1 - Math.Abs(n.Z), n.X);
                    nz = MathF.CopySign(1 - Math.Abs(n.X), n.Z);
                }
                pixels[at] = Signed(nx);
                pixels[at + 1] = Signed(nz);
                pixels[at + 2] = Signed(1 - 2 * (.69f * fine[i].X + .31f * broad[i].X));
                pixels[at + 3] = (byte)Math.Min(255, 255 * (2.4f * fine[i].Y + 5.8f * broad[i].Y));
            }
            return pixels;
        }
        finally
        {
            pool.Return(fine);
            pool.Return(broad);
        }
    }

    private static Vector3 Gradient(Vector2[] v, int i) => new(
        v[i - 1].X - v[i + 1].X,
        v[i - Side * Side].X - v[i + Side * Side].X,
        v[i - Side].X - v[i + Side].X);

    private static byte Signed(float value) => (byte)Math.Clamp(MathF.Round(127.5f * (1 + value)), 0, 255);

    private static void Smooth(Vector2[] source, Vector2[] dest, Vector2[] scratch, bool narrow)
    {
        // Separable box filters. The shader fades to the hillside before the
        // boundary, so the outer cells are never sampled.
        Pass(source, dest, 1);
        Pass(dest, scratch, Side);
        Pass(scratch, dest, Side * Side);
        void Pass(Vector2[] input, Vector2[] output, int step)
        {
            int length = Side * Side * Side;
            for (int i = 0; i < length; i++)
            {
                int at = i / step % Side;
                if (at < 2 || at >= Side - 2) { output[i] = input[i]; continue; }
                Vector2 adjacent = input[i - step] + input[i + step];
                output[i] = narrow ? .25f * (adjacent + 2 * input[i])
                    : .2f * (adjacent + input[i] + input[i - 2 * step] + input[i + 2 * step]);
            }
        }
    }

    // OpenResourceFromContent expects a PNG. Each chunk must include its
    // type and payload CRC or the decoder can discard the lighting texture.
    internal static byte[] Png(int width, int height, byte[] rgba)
    {
        using var stream = new MemoryStream();
        stream.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = 6;
        header[10..].Clear();
        Chunk("IHDR"u8, header);
        using var body = new MemoryStream();
        using (var deflate = new ZLibStream(body, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (int row = 0; row < height; row++)
            {
                deflate.WriteByte(0);
                deflate.Write(rgba.AsSpan(row * width * 4, width * 4));
            }
        }
        Chunk("IDAT"u8, body.GetBuffer().AsSpan(0, (int)body.Length));
        Chunk("IEND"u8, []);
        return stream.ToArray();

        void Chunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> word = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
            stream.Write(word);
            var crc = new Crc32();
            crc.Append(type);
            crc.Append(data);
            stream.Write(type);
            stream.Write(data);
            BinaryPrimitives.WriteUInt32BigEndian(word, crc.GetCurrentHashAsUInt32());
            stream.Write(word);
        }
    }
}
