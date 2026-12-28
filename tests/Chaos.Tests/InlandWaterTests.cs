using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Testing;
using Xunit.Abstractions;

namespace Chaos.Tests;

public sealed class InlandWaterTests(ITestOutputHelper output)
{
    [Fact]
    public void Lake_continues_across_tile_edges_at_its_own_level_and_sea_stays_separate()
    {
        var land = LandTests.ReadOnlySeed(7);
        const int width = ChaosInlandWater.Tile;
        foreach (var (x, z) in new[] { (2240, 640), (1472, -1024) })
        {
            var lake = land.ColumnAt(x, z);
            Assert.Equal(ChaosWaterKind.Lake, lake.WaterKind);
            var (left, _) = ChaosInlandWater.Surface(land.Ground, x - width, z);
            var (right, _) = ChaosInlandWater.Surface(land.Ground, x, z);
            var edge = right.Where(v => v.X == 0).OrderBy(v => v.Z).ToArray();
            Assert.Contains(new Vector3(0, (float)lake.WaterY, 0), edge);
            Assert.Equal(edge, left.Where(v => v.X == width).Select(v => v with { X = 0 }).OrderBy(v => v.Z));
        }
        Assert.Empty(ChaosInlandWater.Surface(land.Ground, -3840, 3776).Indices);
    }

    [Fact]
    public void River_follows_the_channel_under_each_bridge_without_leaving_water_cubes()
    {
        var land = LandTests.ReadOnlySeed(7);
        var sampler = new ChaosVoxelRing.ChaosChunkSampler(land, ChaosVoxelCountry.NearSpec, ChaosVoxelCountry.NearChunkMetres);
        foreach (var bridge in land.Bridges)
        {
            const int width = ChaosInlandWater.Tile;
            int west = (int)Math.Floor(bridge.X / width) * width, north = (int)Math.Floor(bridge.Z / width) * width;
            var (vertices, indices) = ChaosInlandWater.Surface(land.Ground, west, north);
            Assert.NotEmpty(indices);
            var at = vertices.MinBy(v => Vector2.DistanceSquared(new(v.X, v.Z), new((float)bridge.X - west, (float)bridge.Z - north)));
            var col = land.ColumnAt(west + at.X, north + at.Z);
            Assert.Equal(ChaosWaterKind.River, col.WaterKind);
            Assert.Equal((float)col.WaterY, at.Y);
            Assert.True(at.Y < bridge.DeckY - ChaosLand.BridgeDeckThicknessMetres);
            Assert.True(vertices.Max(v => v.Y) > vertices.Min(v => v.Y));
            uint[] cubes = sampler.SampleRawChunk((int)Math.Floor(bridge.X / 4), (int)Math.Floor(at.Y / 4), (int)Math.Floor(bridge.Z / 4));
            Assert.DoesNotContain((uint)ChaosTerrainMaterial.Water, cubes);
        }
    }

    [Fact]
    public void Water_tracks_the_visible_country_and_reuses_meshes_through_rebases_and_storms()
    {
        var land = LandTests.ReadOnlySeed(7);
        var content = new Dictionary<string, ReadOnlyMemory<byte>>();
        foreach (string name in new[] { "foam.png", "slope0.png", "slope1.png" })
        {
            string file = "textures/water/" + name;
            content[file] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "../../../../../content", file));
        }
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions { Content = content });
        host.Call(engine =>
        {
            using var water = new ChaosInlandWater(engine, land);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            water.Follow(2100, 621, fillNow: true);
            var before = water.WithWater([], 2048, 576).ToArray();
            output.WriteLine($"{before.Length} water meshes in {watch.Elapsed.TotalMilliseconds:F1} ms");
            Assert.NotEmpty(before);
            engine.Graphics.PublishSnapshot(before);
            var lake = Assert.Single(before, f => f.Transform.Translation == new Vector3(192, 0, 64));
            var fine = default(WeatherAir) with { Wind = new(4.2f, 1.8f) };
            water.SetWeather(fine);
            float fair = water.RippleScale;
            water.SetWeather(fine with { Fog = .006f });
            Assert.True(water.RippleScale < fair);
            water.SetWeather(fine with { Rain = 6 });
            float rain = water.RippleScale;
            Assert.True(rain > fair);
            water.SetWeather(fine with { Rain = 12, Wind = new(12, 0) });
            Assert.True(water.RippleScale > rain);
            water.SetWeather(fine);
            Assert.Equal(fair, water.RippleScale, .005f);

            watch.Restart();
            water.Follow(2164, 621);
            output.WriteLine($"Crossed a tile edge in {watch.Elapsed.TotalMilliseconds:F1} ms");
            var shifted = water.WithWater([], 2112, 576).ToArray();
            var moved = Assert.Single(shifted, f => f.ObjectId == lake.ObjectId);
            Assert.Equal(lake.Appearance, moved.Appearance);
            Assert.Equal(new Vector3(128, 0, 64), moved.Transform.Translation);
            engine.Graphics.PublishSnapshot(shifted);
            // An immediate jump replaces any work still queued at the old horizon.
            water.Follow(1480, -1040, fillNow: true);
            var other = water.WithWater([], 1472, -1088).ToArray();
            Assert.NotEmpty(other);
            Assert.DoesNotContain(other, f => f.ObjectId == lake.ObjectId);
            engine.Graphics.PublishSnapshot(other);
            engine.Graphics.PublishSnapshot([]);
        });
    }
}
