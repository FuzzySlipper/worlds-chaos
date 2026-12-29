using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal enum CannonPartKind : byte
{
    Carriage,
    Barrel,
    TargetWall,
}

internal readonly record struct CannonBlueprintGrid(PorteVoxelGrid Grid, Vector3 FootMetres);

/// <summary>
/// Builds articulated 3.125 cm fine-voxel cannon parts (matching <see cref="ShiftMotion.Battery.Gun"/>)
/// plus visible cast-iron roundshot, fused explosive shells, burning slow-match, and a destructible
/// stone-and-timber artillery test wall for the Firing Range.
/// </summary>
internal static class CannonMesh
{
    /// <summary>Half of a 6.25 cm cottage cell (3.125 cm), matching <see cref="ShiftMotion.Battery.Gun"/>.</summary>
    internal const float Cell = ChaosCottage.VoxelSize * 0.5f;

    /// <summary>Outer radius of the four carriage wheels in metres (10.5 half-cells).</summary>
    internal const float WheelRadius = 10.5f * Cell;

    /// <summary>Trunnion pivot in carriage-local coordinates (ground centre = origin, -Z = forward).</summary>
    internal static readonly Vector3 TrunnionLocal = new(0f, 39f * Cell, -12f * Cell);

    /// <summary>Muzzle mouth offset from the trunnion pivot along the bore (-Z).</summary>
    internal static readonly Vector3 MuzzleFromTrunnion = new(0f, 0f, -82f * Cell);

    /// <summary>Breech touchhole / vent boss offset from the trunnion pivot.</summary>
    internal static readonly Vector3 VentFromTrunnion = new(0f, 15.5f * Cell, 24f * Cell);

    /// <summary>Four axle wheel centres in carriage-local space: front-left, front-right, rear-left, rear-right.</summary>
    internal static readonly Vector3[] WheelAxles =
    [
        new(-24f * Cell, WheelRadius, -16f * Cell),
        new(24f * Cell, WheelRadius, -16f * Cell),
        new(-24f * Cell, WheelRadius, 29f * Cell),
        new(24f * Cell, WheelRadius, 29f * Cell),
    ];

    internal const float WoodSupportStrength = 1.2f;
    internal const float IronFittingStrength = 2.6f;
    internal const float OrdnanceBarrelStrength = 6.2f;

    internal static readonly CannonBlueprintGrid CarriageTemplate = BuildCarriage();
    internal static readonly CannonBlueprintGrid WheelTemplate = BuildWheel();
    internal static readonly CannonBlueprintGrid BarrelTemplate = BuildBarrel();
    internal static readonly CannonBlueprintGrid FuseTemplate = BuildFuse();
    internal static readonly CannonBlueprintGrid RoundShotTemplate = BuildRoundShot();
    internal static readonly CannonBlueprintGrid ExplosiveShellTemplate = BuildExplosiveShell();
    internal static readonly CannonBlueprintGrid PowderKegTemplate = BuildPowderKeg();
    internal static readonly CannonBlueprintGrid RangeWallTemplate = BuildArtilleryWall();

    internal static float MaterialStrength(CannonPartKind kind, uint slot) => kind switch
    {
        // Heavy cast-iron ordnance tube shrugs off small-arms and hand bombs; only heavy shot/shells breach it.
        CannonPartKind.Barrel => OrdnanceBarrelStrength,
        // Carriage wood cheeks/bed/quoin splinter under gunfire, sledgehammer, and bombs; iron axles are tougher.
        CannonPartKind.Carriage => slot is PitchBlack or Basalt or Bronze or CastIron or Iron or Footing
            ? IronFittingStrength
            : WoodSupportStrength,
        _ => ChaosVoxelPalette.Strength(PortePart.Material(slot)),
    };

    internal static uint StructureSlotOf(CannonPartKind kind, uint slot) => kind switch
    {
        CannonPartKind.Barrel => ChaosStructureSlot.IronTrim,
        CannonPartKind.Carriage => slot is PitchBlack or Basalt or Bronze or CastIron or Iron or Footing
            ? ChaosStructureSlot.IronTrim
            : ChaosStructureSlot.TimberBeam,
        _ => PortePart.Material(slot),
    };

    private static CannonBlueprintGrid BuildCarriage()
    {
        const int sx = 60, sy = 46, sz = 82;
        const int ox = 30, oy = 0, oz = 34;
        uint[] cells = new uint[sx * sy * sz];

        void Fill(int x, int y, int z, int w, int h, int d, uint slot)
        {
            for (int k = z; k < z + d; k++)
            for (int j = y; j < y + h; j++)
            for (int i = x; i < x + w; i++)
            {
                int gx = i + ox, gy = j + oy, gz = k + oz;
                if ((uint)gx < sx && (uint)gy < sy && (uint)gz < sz)
                    cells[gx + sx * (gy + sy * gz)] = slot;
            }
        }

        // Solid timber carriage bed & transom.
        Fill(-20, 12, -30, 41, 7, 72, Ironwood);
        Fill(-18, 19, -28, 37, 5, 14, Ironwood);
        // Elevating stool and wooden quoin wedge supporting the breech.
        Fill(-18, 19, 9, 37, 5, 26, RedEarth);
        Fill(-10, 24, 15, 21, 5, 18, Timber);
        Fill(-8, 29, 20, 17, 4, 12, RedEarth);

        // Stepped naval/garrison cheeks on left and right, plus trunnion cap-squares and breeching rings.
        foreach (int s in (int[])[-1, 1])
        {
            int x = s * 16;
            for (int i = 0; i < 4; i++)
                Fill(x - 3, 16 + i * 5, -29, 7, 6, 68 - i * 12, Oxblood);
            Fill(x - 4, 32, -25, 9, 4, 31, RedEarth);
            Fill(x - 4, 37, -18, 9, 5, 11, PitchBlack);
            // Brass breeching-rope ringbolts on the outer cheeks.
            Fill(x + (s > 0 ? 4 : -6), 24, 14, 3, 4, 4, Bronze);
            Fill(x + (s > 0 ? 4 : -6), 20, -24, 3, 4, 4, Bronze);
        }

        // Front and rear heavy axles extending out to wheel hubs.
        foreach (int z in (int[])[-16, 29])
        {
            Fill(-26, 8, z - 3, 53, 5, 6, PitchBlack);
            Fill(-20, 6, z - 4, 41, 4, 8, Ironwood);
        }

        return new(new PorteVoxelGrid(sx, sy, sz, Cell, cells), new Vector3(ox, oy, oz) * Cell);
    }

    private static CannonBlueprintGrid BuildWheel()
    {
        const int sx = 9, sy = 23, sz = 23;
        const int ox = 4, oy = 11, oz = 11;
        uint[] cells = new uint[sx * sy * sz];

        void Fill(int x, int y, int z, int w, int h, int d, uint slot)
        {
            for (int k = z; k < z + d; k++)
            for (int j = y; j < y + h; j++)
            for (int i = x; i < x + w; i++)
            {
                int gx = i + ox, gy = j + oy, gz = k + oz;
                if ((uint)gx < sx && (uint)gy < sy && (uint)gz < sz)
                    cells[gx + sx * (gy + sy * gz)] = slot;
            }
        }

        for (int y = -10; y <= 10; y++)
        for (int z = -10; z <= 10; z++)
        {
            int d = y * y + z * z;
            if (d > 105) continue;
            bool spoke = Math.Abs(y) <= 1 || Math.Abs(z) <= 1;
            uint slot = d >= 72 ? PitchBlack
                : d < 12 ? Bronze
                : spoke ? TimberDark
                : Ironwood;
            Fill(-3, y, z, 7, 1, 1, slot);
        }
        // Projecting bronze hub cap & linchpin on both faces so rotation is immediately legible.
        Fill(-4, -2, -2, 9, 5, 5, Bronze);
        return new(new PorteVoxelGrid(sx, sy, sz, Cell, cells), new Vector3(ox + 0.5f, oy + 0.5f, oz + 0.5f) * Cell);
    }

    private static CannonBlueprintGrid BuildBarrel()
    {
        // Trunnion-centred local grid: z = -80 (muzzle) .. +42 (cascabel), y = 0 at bore centreline.
        const int sx = 50, sy = 36, sz = 128;
        const int ox = 25, oy = 17, oz = 84;
        uint[] cells = new uint[sx * sy * sz];

        void Dot(int x, int y, int z, uint slot)
        {
            int gx = x + ox, gy = y + oy, gz = z + oz;
            if ((uint)gx < sx && (uint)gy < sy && (uint)gz < sz)
                cells[gx + sx * (gy + sy * gz)] = slot;
        }

        void Fill(int x, int y, int z, int w, int h, int d, uint slot)
        {
            for (int k = z; k < z + d; k++)
            for (int j = y; j < y + h; j++)
            for (int i = x; i < x + w; i++)
                Dot(i, j, k, slot);
        }

        for (int z = -80; z <= 41; z++)
        {
            bool lip = z < -70;
            bool cascabel = z > 28;
            int radius = cascabel
                ? Math.Max(4, 14 - (z - 28))
                : lip ? 12
                : z < -22 ? 9
                : z < 12 ? 11
                : 14;
            bool ring = z is >= -66 and <= -63 or >= -30 and <= -26 or >= 21 and <= 24;
            bool brassBand = z is -64 or -28 or 22;
            if (ring) radius += 2;
            int r2 = radius * radius;
            for (int x = -radius; x <= radius; x++)
            for (int y = -radius; y <= radius; y++)
            {
                int d = x * x + y * y;
                if (d > r2) continue;
                // Hollow out the dark bore mouth so looking down the muzzle shows an open tube.
                if (z < -49 && d < 43) continue;
                uint slot = brassBand ? Bronze
                    : ring ? Basalt
                    : lip && z == -80 ? Footing
                    : (z > 28 && z < 32) ? Bronze
                    : ((x + y + z) & 7) == 0 ? CastIron
                    : PitchBlack;
                Dot(x, y, z, slot);
            }
        }

        // Cylindrical trunnions projecting left and right through the carriage cheeks.
        for (int y = -3; y <= 3; y++)
        for (int z = -4; z <= 3; z++)
        {
            if (y * y + z * z > 13) continue;
            Fill(-24, y, z, 49, 1, 1, Basalt);
        }

        // Raised brass touchhole / vent boss on top of the breech for the slow-match fuse.
        Fill(-2, 13, 22, 5, 3, 5, Bronze);
        Dot(0, 15, 24, PitchBlack);

        return new(new PorteVoxelGrid(sx, sy, sz, Cell, cells), new Vector3(ox + 0.5f, oy + 0.5f, oz + 0.5f) * Cell);
    }

    private static CannonBlueprintGrid BuildFuse()
    {
        const int sx = 5, sy = 8, sz = 5;
        const int ox = 2, oy = 0, oz = 2;
        uint[] cells = new uint[sx * sy * sz];

        void Dot(int x, int y, int z, uint slot)
        {
            int gx = x + ox, gy = y + oy, gz = z + oz;
            if ((uint)gx < sx && (uint)gy < sy && (uint)gz < sz)
                cells[gx + sx * (gy + sy * gz)] = slot;
        }

        // Slightly curved slow-match cord with glowing hot ember tip.
        Dot(0, 0, 0, Cord);
        Dot(0, 1, 0, Cord);
        Dot(0, 2, 1, Cord);
        Dot(0, 3, 1, Cord);
        Dot(1, 4, 1, Cord);
        Dot(1, 5, 1, Flame);
        Dot(1, 6, 1, LanternGlow);
        return new(new PorteVoxelGrid(sx, sy, sz, Cell, cells), new Vector3(ox + 0.5f, oy, oz + 0.5f) * Cell);
    }

    private static CannonBlueprintGrid BuildRoundShot()
    {
        const int n = 6;
        uint[] cells = new uint[n * n * n];
        float c = (n - 1) * 0.5f;
        float r2 = (n * 0.5f) * (n * 0.5f);
        for (int z = 0; z < n; z++)
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = x - c, dy = y - c, dz = z - c;
            if (dx * dx + dy * dy + dz * dz > r2) continue;
            cells[x + n * (y + n * z)] = ((x + y + z) & 3) == 0 ? Basalt : PitchBlack;
        }
        return new(new PorteVoxelGrid(n, n, n, Cell, cells), new Vector3(n * 0.5f) * Cell);
    }

    private static CannonBlueprintGrid BuildExplosiveShell()
    {
        const int n = 9;
        uint[] cells = new uint[n * n * n];
        float c = 3.5f;
        float r2 = 3.55f * 3.55f;
        for (int z = 0; z < 8; z++)
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
        {
            float dx = x - c, dy = y - c, dz = z - c;
            if (dx * dx + dy * dy + dz * dz > r2) continue;
            cells[x + n * (y + n * z)] = ((x ^ y ^ z) & 3) == 0 ? CastIron : PitchBlack;
        }
        // Brass fuse plug + glowing burning tip protruding from the top of the shell.
        cells[3 + n * (7 + n * 3)] = Bronze;
        cells[4 + n * (7 + n * 3)] = Bronze;
        cells[3 + n * (7 + n * 4)] = Bronze;
        cells[4 + n * (7 + n * 4)] = Bronze;
        cells[4 + n * (8 + n * 4)] = Flame;
        cells[3 + n * (8 + n * 4)] = LanternGlow;
        return new(new PorteVoxelGrid(n, n, n, Cell, cells), new Vector3(4f, 4f, 4f) * Cell);
    }

    private static CannonBlueprintGrid BuildPowderKeg()
    {
        // 3.125 cm fine-voxel black-powder barrel (~0.56 m wide x 0.78 m tall):
        // oak staves with recessed seams, oxblood hazard powder band around the waist,
        // four iron barrel hoops, recessed oak head, brass bung, and protruding slow-match cord.
        const int sx = 18, sy = 27, sz = 18;
        const float cx = 8.5f, cz = 8.5f;
        uint[] cells = new uint[sx * sy * sz];

        void Set(int x, int y, int z, uint slot)
        {
            if ((uint)x < sx && (uint)y < sy && (uint)z < sz)
                cells[x + sx * (y + sy * z)] = slot;
        }

        for (int y = 0; y < 24; y++)
        {
            float ny = (y - 11.5f) / 11.5f;
            float radius = 8.1f - 1.35f * ny * ny;
            bool hoop = y is 2 or 3 or 7 or 16 or 20 or 21;
            bool band = y is >= 9 and <= 14;
            bool chime = y is 0 or 23;
            float rOuter = hoop ? radius + 0.35f : radius;
            float rInner = chime ? radius - 1.35f : 0f;

            for (int z = 0; z < sz; z++)
            for (int x = 0; x < sx; x++)
            {
                float dx = x - cx, dz = z - cz;
                float d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > rOuter) continue;
                if (chime && d < rInner) continue;

                uint slot;
                if (hoop && d >= radius - 0.85f)
                    slot = ((x + z) & 3) == 0 ? CastIron : PitchBlack;
                else if (y is 1 or 22 && d < radius - 1.0f)
                    slot = Timber; // recessed oak barrel heads
                else if (band && d >= radius - 1.1f)
                    slot = y is 11 or 12 ? RedEarth : Oxblood;
                else
                {
                    float angle = MathF.Atan2(dz, dx);
                    int stave = (int)MathF.Floor((angle + MathF.PI) / (MathF.Tau / 12f));
                    float frac = ((angle + MathF.PI) / (MathF.Tau / 12f)) - stave;
                    slot = frac < 0.14f ? TimberDark : ((stave & 1) == 0 ? Ironwood : Timber);
                }
                Set(x, y, z, slot);
            }
        }

        // Brass bung plug and protruding slow-match fuse stub on top of the barrel head.
        Set(8, 22, 8, Bronze);
        Set(9, 22, 8, Bronze);
        Set(8, 22, 9, Bronze);
        Set(9, 22, 9, Bronze);
        Set(8, 23, 8, Bronze);
        Set(9, 23, 8, Bronze);
        Set(8, 24, 8, Cord);
        Set(8, 25, 8, Cord);
        Set(9, 26, 8, Cord);

        return new(new PorteVoxelGrid(sx, sy, sz, Cell, cells), new Vector3(sx * 0.5f, 0f, sz * 0.5f) * Cell);
    }

    private static CannonBlueprintGrid BuildArtilleryWall()
    {
        // Destructible 6.25 cm test breastwork: lower stone masonry parapet + upper timber-and-plaster
        // casemate with a glazed ClearGlass window and overhanging timber eave (7.50 m wide x 2.75 m tall x 0.625 m thick),
        // wide enough that an explosive shell carves a dramatic ruined breach leaving ragged flanks standing.
        const float pitch = ChaosCottage.VoxelSize;
        const int sx = 10, sy = 44, sz = 120;
        uint[] cells = new uint[sx * sy * sz];

        void Fill(int x0, int y0, int z0, int x1, int y1, int z1, uint slot)
        {
            for (int z = Math.Max(0, z0); z < Math.Min(sz, z1); z++)
            for (int y = Math.Max(0, y0); y < Math.Min(sy, y1); y++)
            for (int x = Math.Max(0, x0); x < Math.Min(sx, x1); x++)
                cells[x + sx * (y + sy * z)] = slot;
        }

        // Heavy coursed stone plinth and lower wall (0..1.31 m).
        Fill(1, 0, 0, 9, 6, sz, Footing);
        Fill(2, 6, 0, 8, 20, sz, Limestone);
        Fill(1, 20, 0, 9, 22, sz, RedEarth);

        // Upper timber-framed plaster breastwork (1.37..2.50 m).
        Fill(2, 22, 0, 8, 40, sz, Plaster);
        // Timber posts and lintels framing five bays.
        foreach (int zPost in (int[])[0, 22, 44, 72, 94, 116])
            Fill(2, 22, zPost, 8, 40, zPost + 4, Timber);
        Fill(2, 22, 0, 8, 25, sz, TimberDark);
        Fill(2, 37, 0, 8, 40, sz, TimberDark);
        // Timber plank roof cap / eave.
        Fill(0, 40, 0, 10, 44, sz, Planks);

        // Open glazed window bay in the centre (z = 50..68, y = 26..36) for grapeshot/roundshot glass shatters.
        Fill(2, 26, 50, 8, 36, 68, 0);
        Fill(4, 26, 50, 5, 36, 68, ClearGlass);
        Fill(3, 26, 58, 6, 36, 60, TimberDark);
        Fill(3, 30, 50, 6, 32, 68, TimberDark);

        return new(new PorteVoxelGrid(sx, sy, sz, pitch, cells), new Vector3(sx * 0.5f, 0f, sz * 0.5f) * pitch);
    }
}

/// <summary>
/// One independently destructible voxel part (carriage, iron barrel, or artillery test wall)
/// backed by a private <see cref="PorteVoxelGrid"/> and greedy <see cref="PorteShell"/> triangle collider.
/// </summary>
internal sealed class DestructibleVoxelPart
{
    private readonly bool anchorBottom;
    private readonly uint[] initialCells;

    internal CannonPartKind Kind { get; }
    internal ulong InstanceId { get; }
    internal Vector3 FootMetres { get; }
    internal PorteVoxelGrid Grid { get; private set; }
    internal PorteShell Shell { get; private set; }
    internal List<int> Removed { get; } = [];
    internal int InitialSolidCount { get; }
    internal int RemainingSolidCount => Math.Max(0, InitialSolidCount - Removed.Count);
    internal float Integrity => InitialSolidCount <= 0 ? 0f : (float)RemainingSolidCount / InitialSolidCount;
    internal bool Gone => Shell.Triangles.Length == 0 || RemainingSolidCount == 0;
    internal bool MeshDirty { get; set; } = true;
    internal bool ColliderDirty { get; set; } = true;

    internal DestructibleVoxelPart(CannonPartKind kind, ulong instanceId, CannonBlueprintGrid template, int[]? removed = null, bool anchorBottom = true)
    {
        Kind = kind;
        InstanceId = instanceId;
        FootMetres = template.FootMetres;
        this.anchorBottom = anchorBottom;
        initialCells = [.. template.Grid.Cells];
        int solids = 0;
        for (int i = 0; i < initialCells.Length; i++)
            if (initialCells[i] != 0) solids++;
        InitialSolidCount = solids;

        uint[] copy = [.. initialCells];
        Grid = template.Grid with { Cells = copy };
        ApplyRemovedList(removed);
        Shell = new PorteShell(Grid);
    }

    internal Transform CornerPose(Vector3 pivotLocal, Quaternion turn) =>
        new(pivotLocal - Vector3.Transform(FootMetres, turn), turn, Vector3.One);

    internal void Reset()
    {
        if (Removed.Count == 0) return;
        Removed.Clear();
        Array.Copy(initialCells, Grid.Cells, initialCells.Length);
        Shell = new PorteShell(Grid);
        MeshDirty = true;
        ColliderDirty = true;
    }

    internal int[]? CaptureRemoved() => Removed.Count == 0 ? null : [.. Removed];

    internal int Carve(Vector3 worldHitLocal, Vector3 pivotLocal, Quaternion turn, float radiusMetres, float power, out uint dominantSlot, out uint dominantStructureSlot)
    {
        dominantSlot = 0;
        dominantStructureSlot = ChaosStructureSlot.TimberBeam;
        if (Gone) return 0;

        PorteVoxelGrid g = Grid;
        Vector3 corner = pivotLocal - Vector3.Transform(FootMetres, turn);
        Vector3 at = Vector3.Transform(worldHitLocal - corner, Quaternion.Conjugate(turn)) / g.Pitch - new Vector3(0.5f);
        float r = MathF.Max(0.75f, radiusMetres / g.Pitch);
        float reach = r > 3f ? r * 1.12f : r;

        int x0 = Math.Max(0, (int)MathF.Floor(at.X - reach));
        int x1 = Math.Min(g.SizeX - 1, (int)MathF.Ceiling(at.X + reach));
        int y0 = Math.Max(0, (int)MathF.Floor(at.Y - reach));
        int y1 = Math.Min(g.SizeY - 1, (int)MathF.Ceiling(at.Y + reach));
        int z0 = Math.Max(0, (int)MathF.Floor(at.Z - reach));
        int z1 = Math.Min(g.SizeZ - 1, (int)MathF.Ceiling(at.Z + reach));
        if (x0 > x1 || y0 > y1 || z0 > z1) return 0;

        Vector3 first = new(g.SizeX, g.SizeY, g.SizeZ);
        Vector3 last = Vector3.Zero;
        int before = Removed.Count;
        float closest = float.MaxValue;

        for (int z = z0; z <= z1; z++)
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int idx = x + g.SizeX * (y + g.SizeY * z);
            uint slot = g.Cells[idx];
            if (slot == 0) continue;

            float d = Vector3.Distance(at, new Vector3(x, y, z)) / r;
            if (r > 3f && d > 0.78f)
            {
                float chip = ChaosVoxelCountry.CellNoise(x / 3, y / 2, z / 3);
                if (d > 0.80f + 0.30f * chip) continue;
            }
            else if (d > 1.0f) continue;

            if (d < closest)
            {
                closest = d;
                dominantSlot = slot;
                dominantStructureSlot = CannonMesh.StructureSlotOf(Kind, slot);
            }

            float strength = CannonMesh.MaterialStrength(Kind, slot);
            if (power * (1.20f - 0.50f * d) < strength) continue;

            Clear(x, y, z);
        }

        if (Removed.Count == before) return 0;

        if (anchorBottom)
        {
            int groundY = Kind == CannonPartKind.Carriage ? 6 : 0;
            var cut = Removed.Skip(before).Select(Unpack);
            foreach ((int ux, int uy, int uz) in ChaosRockCrater.Unsupported(cut, Solid, (_, y, _) => y <= groundY))
                Clear(ux, uy, uz);
        }

        Shell.Recut(Grid, first, last);
        MeshDirty = true;
        ColliderDirty = true;
        return Removed.Count - before;

        bool Solid(int x, int y, int z) =>
            (uint)x < g.SizeX && (uint)y < g.SizeY && (uint)z < g.SizeZ
            && g.Cells[x + g.SizeX * (y + g.SizeY * z)] != 0;

        void Clear(int x, int y, int z)
        {
            int idx = x + g.SizeX * (y + g.SizeY * z);
            if (g.Cells[idx] == 0) return;
            g.Cells[idx] = 0;
            Removed.Add(Pack(x, y, z));
            first = Vector3.Min(first, new(x, y, z));
            last = Vector3.Max(last, new(x, y, z));
        }
    }

    private void ApplyRemovedList(int[]? removed)
    {
        if (removed is null || removed.Length == 0) return;
        PorteVoxelGrid g = Grid;
        foreach (int packed in removed)
        {
            (int x, int y, int z) = Unpack(packed);
            if ((uint)x >= g.SizeX || (uint)y >= g.SizeY || (uint)z >= g.SizeZ) continue;
            int idx = x + g.SizeX * (y + g.SizeY * z);
            if (g.Cells[idx] == 0) continue;
            g.Cells[idx] = 0;
            Removed.Add(packed);
        }
    }

    private static int Pack(int x, int y, int z) => (x & 0xFF) | ((y & 0xFF) << 8) | ((z & 0xFFFF) << 16);
    private static (int X, int Y, int Z) Unpack(int packed) => (packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFFFF);
}
