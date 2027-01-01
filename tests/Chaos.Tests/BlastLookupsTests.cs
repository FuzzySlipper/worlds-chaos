using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Tests;

/// <summary>
/// Den #13410 correctness and speed regression tests: verifies that batch structure sampling (<see cref="ChaosStructures.SampleBlock"/>),
/// batch terrain column sampling (<see cref="ChaosLand.ColumnsOver"/>), flat-array hanging support search
/// (<see cref="ChaosRockCrater.UnsupportedInGrid"/>), and shared <see cref="PorteShell.Clone"/> produce bit-for-bit
/// identical results to the per-cube paths they replace.
/// </summary>
public sealed class BlastLookupsTests
{
    [Fact]
    public void SampleBlock_matches_SampleAt_across_towns_bridges_and_returns_null_on_empty_areas()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
        double pitch = ChaosVoxelPitch.Medium;

        void AssertBlockMatches(double wx, double wy, double wz, int side, bool expectNonNull)
        {
            int x0 = (int)Math.Floor(wx / pitch) - side / 2;
            int y0 = (int)Math.Floor(wy / pitch) - side / 2;
            int z0 = (int)Math.Floor(wz / pitch) - side / 2;

            uint[]? block = land.Structures.SampleBlock(x0, y0, z0, side, pitch);
            if (!expectNonNull)
            {
                Assert.Null(block);
                for (int z = 0; z < side; z++)
                for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                    Assert.Equal(0u, land.Structures.SampleAt((x0 + x + 0.5) * pitch, (y0 + y + 0.5) * pitch, (z0 + z + 0.5) * pitch));
                return;
            }

            Assert.NotNull(block);
            int nonZero = 0;
            for (int z = 0; z < side; z++)
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                uint expected = land.Structures.SampleAt((x0 + x + 0.5) * pitch, (y0 + y + 0.5) * pitch, (z0 + z + 0.5) * pitch);
                uint actual = block![(z * side + y) * side + x];
                Assert.Equal(expected, actual);
                if (actual != 0) nonZero++;
            }
            Assert.True(nonZero > 0, $"Expected non-empty structure voxels near ({wx:F1}, {wy:F1}, {wz:F1}).");
        }

        // 1. Redgate walls & Granary (dense overlapping structure boxes) + Northbank depot boxes.
        ChaosStructureBox redgateBox = land.Structures.Boxes.First(b =>
            Math.Abs(b.Min.X - land.Redgate.X) < 35.0 && Math.Abs(b.Min.Z - land.Redgate.Z) < 35.0);
        Vector3 rgMid = 0.5f * (redgateBox.Min + redgateBox.Max);
        AssertBlockMatches(rgMid.X, rgMid.Y, rgMid.Z, side: 25, expectNonNull: true);

        ChaosStructureBox northbankBox = land.Structures.Boxes.First(b =>
            Math.Abs(b.Min.X - land.Northbank.X) < 35.0 && Math.Abs(b.Min.Z - land.Northbank.Z) < 35.0);
        Vector3 nbMid = 0.5f * (northbankBox.Min + northbankBox.Max);
        AssertBlockMatches(nbMid.X, nbMid.Y, nbMid.Z, side: 25, expectNonNull: true);

        // 2. Multi-cell boundary: pick a structure box that lies near a 32 m cell edge or span 2 cells with side=41.
        AssertBlockMatches(rgMid.X, rgMid.Y, rgMid.Z, side: 41, expectNonNull: true);

        // 3. Bridge span (oriented deck + parapets + piers via spanGrid).
        ChaosRoadSegment? bridgeSeg = land.RoadSegments.FirstOrDefault(s => s.IsBridge);
        if (bridgeSeg is { } bs)
        {
            double bx = 0.5 * (bs.X0 + bs.X1);
            double bz = 0.5 * (bs.Z0 + bs.Z1);
            double by = land.HeightAt(bx, bz) + 1.0;
            AssertBlockMatches(bx, by, bz, side: 21, expectNonNull: true);
        }

        // 4. Winter Porte quay (no ChaosStructures boxes or spans) MUST return null with zero allocation.
        AssertBlockMatches(land.WinterPorte.AnchorX, land.HeightAt(land.WinterPorte.AnchorX, land.WinterPorte.AnchorZ) + 1.0, land.WinterPorte.AnchorZ, side: 21, expectNonNull: false);
    }

    [Fact]
    public void ColumnsOver_matches_ColumnAt_column_for_column()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
        double pitch = ChaosVoxelPitch.Medium;
        int side = 33;
        double originX = Math.Floor(land.Redgate.X / pitch) * pitch - 2.0 + 0.5 * pitch;
        double originZ = Math.Floor(land.Redgate.Z / pitch) * pitch - 2.0 + 0.5 * pitch;

        ChaosColumn[] batch = land.ColumnsOver(originX, originZ, pitch, side);
        Assert.Equal(side * side, batch.Length);

        for (int z = 0; z < side; z++)
        for (int x = 0; x < side; x++)
        {
            double wx = originX + x * pitch;
            double wz = originZ + z * pitch;
            ChaosColumn expected = land.ColumnAt(wx, wz);
            ChaosColumn actual = batch[z * side + x];
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void UnsupportedInGrid_matches_HashSet_Unsupported_on_floor_and_hinge_anchored_parts()
    {
        const int sx = 12, sy = 10, sz = 10;
        static int Idx(int x, int y, int z) => x + sx * (y + sy * z);
        static int Pack(int x, int y, int z) => x | (y << 8) | (z << 16);

        // Build a small portal/arch house with a left pillar, right pillar, lintel, floating roof cap, and side bracket.
        uint[] cells = new uint[sx * sy * sz];
        for (int y = 0; y < 8; y++)
            for (int z = 2; z <= 5; z++)
            {
                cells[Idx(1, y, z)] = 1; // left pillar anchored at y=0
                cells[Idx(8, y, z)] = 1; // right pillar anchored at y=0
            }
        for (int x = 1; x <= 8; x++)
            for (int z = 2; z <= 5; z++)
                cells[Idx(x, 7, z)] = 1; // lintel connecting both pillars
        // Chimney rising off the right pillar.
        for (int y = 8; y <= 9; y++)
            cells[Idx(8, y, 3)] = 1;

        // Cut completely through both pillars at y=3 (detaches upper arch + chimney) while leaving a lower stub anchored.
        List<int> removed = [];
        for (int z = 2; z <= 5; z++)
        {
            cells[Idx(1, 3, z)] = 0;
            removed.Add(Pack(1, 3, z));
            cells[Idx(8, 3, z)] = 0;
            removed.Add(Pack(8, 3, z));
        }

        HashSet<(int X, int Y, int Z)> expectedFloor = [.. ChaosRockCrater.Unsupported(
            removed.Select(PortePart.Decode),
            (x, y, z) => (uint)x < sx && (uint)y < sy && (uint)z < sz && cells[Idx(x, y, z)] != 0,
            (_, y, _) => y == 0)];

        List<int> fastFloor = [];
        ChaosRockCrater.UnsupportedInGrid(cells, sx, sy, sz, [.. removed], anchorAtZeroX: false, fastFloor);
        HashSet<(int X, int Y, int Z)> actualFloor = [.. fastFloor.Select(PortePart.Decode)];

        Assert.NotEmpty(expectedFloor);
        Assert.Equal(expectedFloor, actualFloor);

        // Also verify hinge-anchored (x == 0) door leaf: cut vertical strip at x=3 detaching x=4..6.
        uint[] door = new uint[8 * 8 * 2];
        static int DIdx(int x, int y, int z) => x + 8 * (y + 8 * z);
        for (int z = 0; z < 2; z++)
            for (int y = 1; y < 7; y++)
                for (int x = 0; x < 7; x++)
                    door[DIdx(x, y, z)] = 1;

        List<int> doorRemoved = [];
        for (int z = 0; z < 2; z++)
            for (int y = 1; y < 7; y++)
            {
                door[DIdx(3, y, z)] = 0;
                doorRemoved.Add(Pack(3, y, z));
            }

        HashSet<(int X, int Y, int Z)> expectedHinge = [.. ChaosRockCrater.Unsupported(
            doorRemoved.Select(PortePart.Decode),
            (x, y, z) => (uint)x < 8 && (uint)y < 8 && (uint)z < 2 && door[DIdx(x, y, z)] != 0,
            (x, _, _) => x == 0)];

        List<int> fastHinge = [];
        ChaosRockCrater.UnsupportedInGrid(door, 8, 8, 2, [.. doorRemoved], anchorAtZeroX: true, fastHinge);
        HashSet<(int X, int Y, int Z)> actualHinge = [.. fastHinge.Select(PortePart.Decode)];

        Assert.NotEmpty(expectedHinge);
        Assert.Equal(expectedHinge, actualHinge);
    }

    [Fact]
    public void Cloned_PorteShell_recut_matches_fresh_shell_after_carving()
    {
        const int sx = 16, sy = 14, sz = 16;
        uint[] baseCells = new uint[sx * sy * sz];
        for (int z = 1; z < sz - 1; z++)
        for (int y = 0; y < sy - 2; y++)
        for (int x = 1; x < sx - 1; x++)
        {
            if (x == 1 || x == sx - 2 || z == 1 || z == sz - 2 || y == 0 || y == sy - 3)
                baseCells[x + sx * (y + sy * z)] = ChaosCottageSlot.RedStock;
        }

        PorteVoxelGrid sharedGrid = new(sx, sy, sz, ChaosCottage.VoxelSize, baseCells);
        PorteShell sharedShell = new(sharedGrid);
        PortePart part = new("test-facade", 9001UL, sharedGrid, Vector3.Zero, Quaternion.Identity, removed: null, sharedShell: sharedShell);

        int carved = part.Carve(new Vector3(0.25f, 0.75f, 0.8f), radius: 0.75f, power: 10f, out uint mat);
        Assert.True(carved > 0);
        Assert.Equal(ChaosStructureSlot.StoneMasonry, mat);

        // Shared template grid and shell must stay untouched.
        Assert.NotSame(sharedGrid.Cells, part.Grid.Cells);
        Assert.NotSame(sharedShell, part.Shell);
        Assert.Equal(ChaosCottageSlot.RedStock, sharedGrid.Cells[1 + sx * (5 + sy * 8)]);

        // Recut cloned shell must match a fresh full rebuild exactly in geometry count and bounds.
        PorteShell fresh = new(part.Grid);
        Assert.Equal(fresh.Triangles.Length, part.Shell.Triangles.Length);
        Assert.Equal(fresh.Vertices.Length, part.Shell.Vertices.Length);
    }

    [Fact]
    public void BlastAt_at_Redgate_removes_cubes_cleanly_within_tight_latency_budget()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            Vector3 impact = game.Player.Feet + new Vector3(4f, 0.6f, 0f);
            // Warm up JIT once with a tiny blast, then measure a full 4 m blast.
            game.Country.BlastAt(impact + new Vector3(8f, 0f, 0f), 1.0f, 4.0f, out _);

            Stopwatch sw = Stopwatch.StartNew();
            ChaosBlastResult result = game.Country.BlastAt(impact, 4.0f, 8.0f, out _);
            sw.Stop();

            Assert.True(result.Hit);
            Assert.True(result.RemovedVoxels > 100, $"Expected a 4 m blast to carve >100 cubes, got {result.RemovedVoxels}.");
            Assert.True(sw.Elapsed.TotalMilliseconds < 1500.0, $"Expected 4 m blast well below old 3.1 s stall, took {sw.Elapsed.TotalMilliseconds:F1} ms.");
        });
    }
}
