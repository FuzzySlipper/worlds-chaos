using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Testing;
using Xunit.Abstractions;

namespace Chaos.Tests;

public sealed class RockLightTests(ITestOutputHelper output)
{
    private static readonly Vector3 Ridge = new(2100, 48, 620);

    [Fact]
    public void Ledge_light_stays_on_the_rock_when_the_window_moves_and_rebuilds_after_a_cut()
    {
        var land = LandTests.ReadOnlySeed(7).WithFreshEdits();
        var map = new RockLightMap(land);
        var watch = Stopwatch.StartNew();
        var first = map.Ledges(Ridge, default)!;
        output.WriteLine($"First window {watch.Elapsed.TotalMilliseconds:F1} ms");
        watch.Restart();
        var next = Ridge + new Vector3(4, 0, 0);
        var moved = map.Ledges(next, default)!;
        output.WriteLine($"Moved one chunk {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.Equal(RockLightMap.Width * RockLightMap.Height * 4, first.Length);
        // Same metres on both sides of multiple slice and chunk boundaries.
        int moss = 0, shade = 0;
        for (int y = -24; y < 24; y++)
        for (int z = -16; z < 16; z++)
        for (int x = -16; x < 16; x++)
        {
            uint pixel = Read(first, x, y, z);
            Assert.Equal(pixel, Read(moved, x - 16, y, z));
            if (pixel >> 24 != 0) moss++;
            if ((pixel >> 16 & 255) < 100) shade++;
        }
        Assert.True(moss > 0 && shade > 0);

        // Clear a notch at the surface, including the shared edge of two chunks.
        List<(int, int, int, ushort)> edits = [];
        for (int z = -4; z < 4; z++)
        for (int x = -4; x < 4; x++)
        for (int y = -24; y < 8; y++)
            edits.Add((2100 * 8 + x, 48 * 8 + y, 620 * 8 + z, 0));
        land.SetVoxelEdits(edits.ToArray());
        var cut = map.Ledges(next, default)!;
        Assert.False(moved.AsSpan().SequenceEqual(cut));
        Assert.True(cut.AsSpan().SequenceEqual(new RockLightMap(land).Ledges(next, default)));
        Assert.Equal(edits.Count, land.RecordedEditCount);
    }

    private static uint Read(byte[] rgba, int x, int y, int z)
    {
        const int side = RockLightMap.Side;
        int layer = y + side / 2;
        int column = layer % RockLightMap.Columns * side + x + side / 2;
        int row = layer / RockLightMap.Columns * side + z + side / 2;
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(rgba.AsSpan(4 * (row * RockLightMap.Width + column)));
    }

    [Fact]
    public void Real_worker_discards_superseded_light_and_binds_the_edited_rock_in_both_palettes()
    {
        const string file = "shaders/rock.wgsl";
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                [file] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "../../../../../content", file)),
            },
        });
        var land = LandTests.ReadOnlySeed(7).WithFreshEdits();
        PreparationJobs jobs = new();
        host.Call(engine =>
        {
            using var palette = new ChaosVoxelPalette(engine, land, jobs);
            using var ring = new ChaosVoxelRing(engine, jobs, land, palette, ChaosVoxelCountry.NearSpec with { RadiusChunks = 1 });
            ring.Fill(Ridge.X, Ridge.Z);
            var rock = Assert.IsType<RockLight>(palette.Rock);
            rock.Rebase(2048, 576);
            Assert.False(rock.Follow(Ridge));
            land.SetVoxelEdits([(16800, 369, 4960, 0)]);
            var watch = Stopwatch.StartNew();
            while (!rock.Follow(Ridge) && watch.Elapsed.TotalSeconds < 20) Thread.Sleep(5);
            Assert.Equal(land.EditVersion, rock.PaintedVersion);
            foreach (var bindings in new[] { palette.Bindings, palette.PaintedBindings })
            {
                engine.VoxelScenePresentation.UpdateSceneDirectional(new(ring.Presentation, bindings,
                    ReadOnlyMemory<VoxelSceneFaceMaterialBinding>.Empty));
                Assert.Equal(9, bindings.Count(b => ChaosRockSlot.IsRock(b.MaterialSlot)));
            }
            Assert.False(rock.Follow(Ridge));
        });
    }
}
