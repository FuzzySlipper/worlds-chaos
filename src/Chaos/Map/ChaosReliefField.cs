using System.Numerics;
using Chaos.Land;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Chaos.Map;

/// <summary>Result of intersecting a map camera ray with the triangulated relief surface.</summary>
internal readonly record struct ReliefSurfaceHit(
    double WorldX,
    double WorldY,
    double WorldZ,
    Vector3 MapPoint,
    float RayDistance);

/// <summary>
/// Pure C# deterministic relief heightfield and 19th-century hypsometric cartography surface sampled strictly
/// from static <see cref="ChaosLand"/> geography (<see cref="WalkedGround"/> and <see cref="LandMap"/>).
/// Owns the exact World ↔ Map coordinate transform, vertex colours, normals, and exact 2D DDA + ray-triangle
/// picking so rendered geometry and screen picking share one exact mathematical surface.
/// </summary>
internal sealed class ChaosReliefField
{
    /// <summary>World metres represented by one horizontal map unit (8,192 m country = 256 map units wide).</summary>
    internal const double MapUnitMetres = 32.0;

    /// <summary>Vertical relief exaggeration so 220 m valley ranges read sculpturally over an 8 km relief table.</summary>
    internal const double VerticalExaggeration = 3.6;

    /// <summary>Map units of vertical rise per real world metre of elevation.</summary>
    internal const double VerticalScale = VerticalExaggeration / MapUnitMetres;

    /// <summary>Y offset isolating the relief map 20 km below the physical voxel world (matches Wandering's proven isolation).</summary>
    internal const float MapOriginY = -20_000f;

    /// <summary>Grid resolution: 512 × 512 cells (16 m spacing, matching TrailGround) split into 4 × 4 GPU tiles for fast first-open upload.</summary>
    internal const int GridCells = 512;
    internal const int GridVerts = GridCells + 1;
    internal const int TileCells = 128;
    internal const int TilesPerSide = GridCells / TileCells;

    internal const double WorldSize = ChaosLandRecipe.Size;
    internal const double HalfWorld = WorldSize * 0.5;
    internal const double CellSpacingMetres = WorldSize / GridCells; // 16 m
    internal const float HalfMap = (float)(HalfWorld / MapUnitMetres); // 128 map units

    private const int MaxCachedSeeds = 4;
    private static readonly object CacheLock = new();
    private static readonly Dictionary<ulong, ChaosReliefField> Cache = [];
    private static readonly Queue<ulong> CacheOrder = [];

    private readonly float[] surfaceMetres;
    private readonly float[] mapHeights;
    private readonly Vector3[] normals;
    private readonly Color[] colors;

    private ChaosReliefField(ulong seed, double seaLevel, float[] surfaceMetres, float[] mapHeights, Vector3[] normals, Color[] colors)
    {
        Seed = seed;
        SeaLevel = seaLevel;
        this.surfaceMetres = surfaceMetres;
        this.mapHeights = mapHeights;
        this.normals = normals;
        this.colors = colors;
        MinMapY = mapHeights.Min();
        MaxMapY = mapHeights.Max();
    }

    internal ulong Seed { get; }
    internal double SeaLevel { get; }
    internal float MinMapY { get; }
    internal float MaxMapY { get; }

    internal ReadOnlySpan<float> MapHeights => mapHeights;
    internal ReadOnlySpan<Vector3> Normals => normals;
    internal ReadOnlySpan<Color> Colors => colors;

    /// <summary>Returns the cached deterministic relief field for <paramref name="land"/>'s seed (sampling static geography once per seed).</summary>
    internal static ChaosReliefField For(ChaosLand land)
    {
        lock (CacheLock)
        {
            if (Cache.TryGetValue(land.Seed, out ChaosReliefField? hit))
                return hit;
        }

        ChaosReliefField built = Sample(land);
        lock (CacheLock)
        {
            if (Cache.TryGetValue(land.Seed, out ChaosReliefField? existing))
                return existing;
            while (Cache.Count >= MaxCachedSeeds && CacheOrder.TryDequeue(out ulong oldest))
                Cache.Remove(oldest);
            Cache[land.Seed] = built;
            CacheOrder.Enqueue(land.Seed);
        }
        return built;
    }

    /// <summary>Converts world horizontal coordinates and an arbitrary world elevation into map space.</summary>
    internal static Vector3 WorldToMapAtElevation(double worldX, double worldElevationMetres, double worldZ, float liftMapUnits = 0f) =>
        new((float)(worldX / MapUnitMetres),
            MapOriginY + (float)(worldElevationMetres * VerticalScale) + liftMapUnits,
            (float)(worldZ / MapUnitMetres));

    /// <summary>Converts a world (X, Z) point directly onto the exact triangulated relief surface in map space.</summary>
    internal Vector3 WorldToMap(double worldX, double worldZ, float liftMapUnits = 0f)
    {
        float mapY = SampleMapY(worldX, worldZ) + liftMapUnits;
        return new Vector3((float)(worldX / MapUnitMetres), mapY, (float)(worldZ / MapUnitMetres));
    }

    /// <summary>Converts a map-space point back to global world coordinates (metres).</summary>
    internal static (double WorldX, double WorldY, double WorldZ) MapToWorld(Vector3 mapPoint) =>
        (mapPoint.X * MapUnitMetres,
         (mapPoint.Y - MapOriginY) / VerticalScale,
         mapPoint.Z * MapUnitMetres);

    /// <summary>Evaluates the exact barycentric Y height (in map units) of the rendered terrain triangle at (worldX, worldZ).</summary>
    internal float SampleMapY(double worldX, double worldZ)
    {
        double u = Math.Clamp((worldX + HalfWorld) / CellSpacingMetres, 0.0, GridCells);
        double v = Math.Clamp((worldZ + HalfWorld) / CellSpacingMetres, 0.0, GridCells);
        int ix = Math.Min((int)u, GridCells - 1);
        int iz = Math.Min((int)v, GridCells - 1);
        double fx = u - ix;
        double fz = v - iz;

        int i00 = iz * GridVerts + ix;
        int i10 = i00 + 1;
        int i01 = i00 + GridVerts;
        int i11 = i01 + 1;

        // Matches the exact quad triangulation built into the GPU tiles: (i00, i01, i10) and (i10, i01, i11).
        if (fx + fz <= 1.0)
            return (float)(mapHeights[i00] + fx * (mapHeights[i10] - mapHeights[i00]) + fz * (mapHeights[i01] - mapHeights[i00]));
        return (float)(mapHeights[i11] + (1.0 - fx) * (mapHeights[i01] - mapHeights[i11]) + (1.0 - fz) * (mapHeights[i10] - mapHeights[i11]));
    }

    /// <summary>Evaluates the exact relief surface elevation in world metres at (worldX, worldZ).</summary>
    internal double SampleElevationMetres(double worldX, double worldZ) =>
        (SampleMapY(worldX, worldZ) - MapOriginY) / VerticalScale;

    /// <summary>
    /// Exact 2D Amanatides–Woo grid DDA + Möller–Trumbore ray-triangle intersection against the exact
    /// triangulated relief surface. Guarantees sub-decimetre screen ↔ map ↔ world round-trip accuracy
    /// without missing thin ridges or suffering fixed-step march errors.
    /// </summary>
    internal bool TryPickRay(CameraRay ray, out ReliefSurfaceHit hit)
    {
        hit = default;
        Vector3 dir = Vector3.Normalize(ray.Direction);
        if (!float.IsFinite(dir.X) || !float.IsFinite(dir.Y) || !float.IsFinite(dir.Z))
            return false;

        // Clip ray to the relief volume AABB in map space.
        Vector3 boxMin = new(-HalfMap, MinMapY - 0.5f, -HalfMap);
        Vector3 boxMax = new(HalfMap, MaxMapY + 0.5f, HalfMap);
        if (!IntersectAabb(ray.Origin, dir, boxMin, boxMax, out float tEnter, out float tExit))
            return false;

        tEnter = MathF.Max(0f, tEnter);
        if (tExit < tEnter) return false;

        float cellMap = (float)(CellSpacingMetres / MapUnitMetres); // 0.5 map units
        Vector3 start = ray.Origin + dir * tEnter;
        double startGx = Math.Clamp((start.X + HalfMap) / cellMap, 0.0, GridCells - 1e-6);
        double startGz = Math.Clamp((start.Z + HalfMap) / cellMap, 0.0, GridCells - 1e-6);
        int ix = Math.Clamp((int)Math.Floor(startGx), 0, GridCells - 1);
        int iz = Math.Clamp((int)Math.Floor(startGz), 0, GridCells - 1);

        int stepX = dir.X > 1e-7f ? 1 : dir.X < -1e-7f ? -1 : 0;
        int stepZ = dir.Z > 1e-7f ? 1 : dir.Z < -1e-7f ? -1 : 0;

        float tDeltaX = stepX != 0 ? MathF.Abs(cellMap / dir.X) : float.PositiveInfinity;
        float tDeltaZ = stepZ != 0 ? MathF.Abs(cellMap / dir.Z) : float.PositiveInfinity;

        float nextBoundaryX = stepX > 0 ? (-HalfMap + (ix + 1) * cellMap) : (-HalfMap + ix * cellMap);
        float nextBoundaryZ = stepZ > 0 ? (-HalfMap + (iz + 1) * cellMap) : (-HalfMap + iz * cellMap);
        float tMaxX = stepX != 0 ? (nextBoundaryX - ray.Origin.X) / dir.X : float.PositiveInfinity;
        float tMaxZ = stepZ != 0 ? (nextBoundaryZ - ray.Origin.Z) / dir.Z : float.PositiveInfinity;

        float tCurrent = tEnter;
        int maxSteps = GridCells * 3 + 8;
        for (int s = 0; s < maxSteps; s++)
        {
            float tNext = MathF.Min(tExit, MathF.Min(tMaxX, tMaxZ));

            if (TestCell(ray.Origin, dir, ix, iz, cellMap, tCurrent, tNext, out float bestT, out Vector3 hitMap))
            {
                (double wx, double wy, double wz) = MapToWorld(hitMap);
                hit = new ReliefSurfaceHit(wx, wy, wz, hitMap, bestT);
                return true;
            }

            if (tNext >= tExit - 1e-5f) break;
            if (tMaxX < tMaxZ)
            {
                tCurrent = tMaxX;
                tMaxX += tDeltaX;
                ix += stepX;
            }
            else
            {
                tCurrent = tMaxZ;
                tMaxZ += tDeltaZ;
                iz += stepZ;
            }
            if ((uint)ix >= GridCells || (uint)iz >= GridCells) break;
        }
        return false;
    }

    private bool TestCell(Vector3 orig, Vector3 dir, int ix, int iz, float cellMap, float tLo, float tHi, out float bestT, out Vector3 hitMap)
    {
        bestT = float.PositiveInfinity;
        hitMap = default;

        int i00 = iz * GridVerts + ix;
        int i10 = i00 + 1;
        int i01 = i00 + GridVerts;
        int i11 = i01 + 1;

        float h00 = mapHeights[i00], h10 = mapHeights[i10], h01 = mapHeights[i01], h11 = mapHeights[i11];
        float cMinY = MathF.Min(MathF.Min(h00, h10), MathF.Min(h01, h11)) - 1e-3f;
        float cMaxY = MathF.Max(MathF.Max(h00, h10), MathF.Max(h01, h11)) + 1e-3f;

        float rayY0 = orig.Y + dir.Y * tLo;
        float rayY1 = orig.Y + dir.Y * tHi;
        if (MathF.Max(rayY0, rayY1) < cMinY || MathF.Min(rayY0, rayY1) > cMaxY)
            return false;

        float x0 = -HalfMap + ix * cellMap;
        float x1 = x0 + cellMap;
        float z0 = -HalfMap + iz * cellMap;
        float z1 = z0 + cellMap;

        Vector3 v00 = new(x0, h00, z0);
        Vector3 v10 = new(x1, h10, z0);
        Vector3 v01 = new(x0, h01, z1);
        Vector3 v11 = new(x1, h11, z1);

        bool found = false;
        if (RayTriangle(orig, dir, v00, v01, v10, out float t0) && t0 < bestT)
        {
            bestT = t0;
            found = true;
        }
        if (RayTriangle(orig, dir, v10, v01, v11, out float t1) && t1 < bestT)
        {
            bestT = t1;
            found = true;
        }
        if (!found) return false;
        hitMap = orig + dir * bestT;
        return true;
    }

    private static bool RayTriangle(Vector3 orig, Vector3 dir, Vector3 v0, Vector3 v1, Vector3 v2, out float t)
    {
        t = 0f;
        Vector3 e1 = v1 - v0;
        Vector3 e2 = v2 - v0;
        Vector3 p = Vector3.Cross(dir, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-8f) return false;

        float invDet = 1f / det;
        Vector3 s = orig - v0;
        float u = Vector3.Dot(s, p) * invDet;
        if (u < -1e-5f || u > 1f + 1e-5f) return false;

        Vector3 q = Vector3.Cross(s, e1);
        float v = Vector3.Dot(dir, q) * invDet;
        if (v < -1e-5f || u + v > 1f + 1e-5f) return false;

        float dist = Vector3.Dot(e2, q) * invDet;
        if (dist < 0f) return false;
        t = dist;
        return true;
    }

    private static bool IntersectAabb(Vector3 orig, Vector3 dir, Vector3 min, Vector3 max, out float tEnter, out float tExit)
    {
        tEnter = float.NegativeInfinity;
        tExit = float.PositiveInfinity;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis == 0 ? orig.X : axis == 1 ? orig.Y : orig.Z;
            float d = axis == 0 ? dir.X : axis == 1 ? dir.Y : dir.Z;
            float bMin = axis == 0 ? min.X : axis == 1 ? min.Y : min.Z;
            float bMax = axis == 0 ? max.X : axis == 1 ? max.Y : max.Z;
            if (MathF.Abs(d) < 1e-8f)
            {
                if (o < bMin || o > bMax) return false;
            }
            else
            {
                float inv = 1f / d;
                float t1 = (bMin - o) * inv;
                float t2 = (bMax - o) * inv;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tEnter = MathF.Max(tEnter, t1);
                tExit = MathF.Min(tExit, t2);
                if (tExit < tEnter) return false;
            }
        }
        return true;
    }

    private static ChaosReliefField Sample(ChaosLand land)
    {
        double sea = land.SeaLevel;
        int total = GridVerts * GridVerts;
        float[] surface = new float[total];
        float[] mapY = new float[total];
        Color[] cols = new Color[total];
        Vector3[] norms = new Vector3[total];

        const int stripRows = 32;
        int strips = (GridVerts + stripRows - 1) / stripRows;
        Parallel.For(0, strips, strip =>
        {
            int z0 = strip * stripRows;
            int rows = Math.Min(stripRows, GridVerts - z0);
            WalkedSpot[] spots = new WalkedSpot[GridVerts * rows];
            land.Ground.Fill(new GroundPatch(-HalfWorld, -HalfWorld + z0 * CellSpacingMetres, CellSpacingMetres, GridVerts, rows), spots, slopes: true);

            for (int r = 0; r < rows; r++)
            {
                int iz = z0 + r;
                int dstRow = iz * GridVerts;
                int srcRow = r * GridVerts;
                for (int ix = 0; ix < GridVerts; ix++)
                {
                    ref readonly WalkedSpot sp = ref spots[srcRow + ix];
                    double wx = -HalfWorld + ix * CellSpacingMetres;
                    double wz = -HalfWorld + iz * CellSpacingMetres;
                    bool wetStanding = sp.Water is WaterKind.Sea or WaterKind.Lake;
                    double drawnElev = wetStanding ? Math.Max(sp.Height, sp.WaterSurface) : Math.Max(sp.Height, sea);
                    surface[dstRow + ix] = (float)drawnElev;
                    mapY[dstRow + ix] = MapOriginY + (float)(drawnElev * VerticalScale);
                    cols[dstRow + ix] = CartographicColor(sp, sea, wx, wz);
                }
            }
        });

        // Compute smooth relief normals directly from exaggerated map heights for tactile sculptural lighting.
        float twoCellMap = (float)(2.0 * CellSpacingMetres / MapUnitMetres);
        Parallel.For(0, GridVerts, iz =>
        {
            int zPrev = Math.Max(0, iz - 1);
            int zNext = Math.Min(GridCells, iz + 1);
            float dzSpan = (zNext - zPrev) * (float)(CellSpacingMetres / MapUnitMetres);
            int row = iz * GridVerts;
            for (int ix = 0; ix < GridVerts; ix++)
            {
                int xPrev = Math.Max(0, ix - 1);
                int xNext = Math.Min(GridCells, ix + 1);
                float dxSpan = (xNext - xPrev) * (float)(CellSpacingMetres / MapUnitMetres);
                float dhx = (mapY[row + xNext] - mapY[row + xPrev]) / MathF.Max(dxSpan, 1e-4f);
                float dhz = (mapY[zNext * GridVerts + ix] - mapY[zPrev * GridVerts + ix]) / MathF.Max(dzSpan, 1e-4f);
                norms[row + ix] = Vector3.Normalize(new Vector3(-dhx, 1f, -dhz));
            }
        });

        // Suppress unused-variable warning if twoCellMap isn't needed directly.
        _ = twoCellMap;
        return new ChaosReliefField(land.Seed, sea, surface, mapY, norms, cols);
    }

    /// <summary>
    /// Tactile 19th-century engraved relief-map hypsometric colouring:
    /// Prussian-slate bathymetric sea, verdigris coastal shallows, parchment-sage lowlands,
    /// muted antique olive forests, warm ochre-umber uplands, pale limestone ridges, and fine contour rings.
    /// </summary>
    private static Color CartographicColor(in WalkedSpot sp, double sea, double wx, double wz)
    {
        // Fine organic paper/plaster grain so the surface reads tactile rather than plastic.
        float grain = 1f + (HashNoise(wx, wz) - 0.5f) * 0.045f;

        if (sp.Water == WaterKind.Sea)
        {
            double waterDepth = Math.Max(0.0, sp.WaterSurface - sp.Height);
            float depth = (float)Math.Clamp(waterDepth / 34.0, 0.0, 1.0);
            Color shoal = Srgb(0x7DA2A8);   // Soft engraved pale celadon shoal
            Color mid = Srgb(0x456D7E);     // Classic 19th-century Prussian slate
            Color deep = Srgb(0x284759);    // Deep nautical indigo-slate
            Color water = depth < 0.32f
                ? Lerp(shoal, mid, depth / 0.32f)
                : Lerp(mid, deep, (depth - 0.32f) / 0.68f);
            // Smooth warm shore feathering right at the waterline to soften 16 m grid coastlines.
            if (waterDepth < 2.4)
            {
                float shoreBlend = (float)(1.0 - waterDepth / 2.4);
                water = Lerp(water, Srgb(0xBEB99D), shoreBlend * shoreBlend * 0.42f);
            }
            return Scale(water, grain);
        }

        if (sp.Water == WaterKind.Lake)
        {
            float depth = (float)Math.Clamp((sp.WaterSurface - sp.Height) / 18.0, 0.0, 1.0);
            Color lake = Lerp(Srgb(0x52889A), Srgb(0x2B566B), depth);
            return Scale(lake, grain);
        }

        double aboveSea = Math.Max(0.0, sp.Height - sea);
        double slope = double.IsNaN(sp.Slope) ? 0.0 : sp.Slope;
        Biome biome = Biomes.Of(sp.Land.Temperature, sp.Land.Moisture, sp.Land.Rock, new());

        Color landColor;
        if (sp.Place is not null && sp.PlaceShare >= 0.85)
        {
            // Warm dressed-stone / survey parchment plaza under towns & districts.
            landColor = Srgb(0xC5B595);
        }
        else if (sp.Road is not null && sp.RoadShare >= 0.7)
        {
            // Warm ochre-sepia graded road verge beneath the raised road ribbon.
            landColor = Srgb(0xB49063);
        }
        else
        {
            // Hypsometric base blended with biome tint (muted 19th-century mineral pigments).
            Color hypso = HypsometricTint((float)aboveSea);
            Color bio = biome switch
            {
                Biome.IceField => Srgb(0xDDDAD0),
                Biome.Tundra => Srgb(0xB7B3A2),
                Biome.BorealForest => Srgb(0x586E51),
                Biome.TemperateForest or Biome.Rainforest => Srgb(0x667C56),
                Biome.Grassland => Srgb(0x94A176),
                Biome.ColdSteppe or Biome.Shrubland => Srgb(0xB2A179),
                Biome.Desert => Srgb(0xC4AE86),
                _ => Srgb(0x88966F),
            };
            landColor = Lerp(bio, hypso, 0.46f);

            // Smooth warm coastal sand rim fading cleanly into lowland grass over 0..3.6 m.
            if (aboveSea < 3.6 && sp.Water == WaterKind.None)
            {
                float beach = 1f - (float)(aboveSea / 3.6);
                landColor = Lerp(landColor, Srgb(0xCFC09B), beach * beach * 0.78f);
            }

            // Exposed rock / steep cliffs pick up sepia-limestone hachure shading.
            float rockShare = Math.Clamp((float)Math.Max((sp.Land.Rock - 0.30) / 0.5, (slope - 0.32) / 0.45), 0f, 1f);
            if (rockShare > 0f)
                landColor = Lerp(landColor, Srgb(0x84786A), rockShare * 0.74f);
        }

        // Smooth engraved 19th-century hypsometric contour rings every 20 m (darker index contour every 60 m).
        if (aboveSea > 4.0)
        {
            double mod20 = aboveSea % 20.0;
            double dist20 = Math.Min(mod20, 20.0 - mod20);
            double mod60 = aboveSea % 60.0;
            double dist60 = Math.Min(mod60, 60.0 - mod60);
            if (dist60 < 2.2)
            {
                float w = (float)(1.0 - dist60 / 2.2);
                landColor = Lerp(landColor, Srgb(0x4A3D2E), w * 0.28f);
            }
            else if (dist20 < 1.5)
            {
                float w = (float)(1.0 - dist20 / 1.5);
                landColor = Lerp(landColor, Srgb(0x5C4E3C), w * 0.15f);
            }
        }

        return Scale(landColor, grain);
    }

    private static Color HypsometricTint(float elevAboveSea)
    {
        if (elevAboveSea < 28f) return Lerp(Srgb(0x9AA57D), Srgb(0xB8B185), elevAboveSea / 28f);
        if (elevAboveSea < 75f) return Lerp(Srgb(0xB8B185), Srgb(0xC4A77B), (elevAboveSea - 28f) / 47f);
        if (elevAboveSea < 135f) return Lerp(Srgb(0xC4A77B), Srgb(0xA48B6E), (elevAboveSea - 75f) / 60f);
        if (elevAboveSea < 185f) return Lerp(Srgb(0xA48B6E), Srgb(0xBEB7AC), (elevAboveSea - 135f) / 50f);
        return Lerp(Srgb(0xBEB7AC), Srgb(0xDDD9CF), Math.Clamp((elevAboveSea - 185f) / 40f, 0f, 1f));
    }

    private static float HashNoise(double wx, double wz)
    {
        uint x = (uint)(int)Math.Floor(wx / 16.0);
        uint z = (uint)(int)Math.Floor(wz / 16.0);
        uint h = x * 0x9E3779B1u ^ z * 0x85EBCA77u;
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return ((h ^ (h >> 15)) & 0xFFFFu) / 65535f;
    }

    internal static Color Srgb(int hex)
    {
        float r = ((hex >> 16) & 0xFF) / 255f;
        float g = ((hex >> 8) & 0xFF) / 255f;
        float b = (hex & 0xFF) / 255f;
        return new Color(ToLinear(r), ToLinear(g), ToLinear(b), 1f);
    }

    private static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);

    private static Color Lerp(Color a, Color b, float t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, 1f);

    private static Color Scale(Color c, float factor) =>
        new(Math.Clamp(c.R * factor, 0f, 1f), Math.Clamp(c.G * factor, 0f, 1f), Math.Clamp(c.B * factor, 0f, 1f), 1f);
}
