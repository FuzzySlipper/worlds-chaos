namespace Chaos.Buildings;

/// <summary>Summary of one distance-ring LOD realization of a building (Near 12.5/6.25 cm, Mid 50 cm, Far 2 m).</summary>
internal sealed record ChaosBuildingLodLevel(
    string RingName,
    float TargetCubeMetres,
    float DistanceHintMetres,
    int SizeX,
    int SizeY,
    int SizeZ,
    int SolidCubes,
    double SilhouetteRetention,
    ChaosBuilding Building);

/// <summary>
/// Downsamples a Chaos building into Chaos's three concentric distance rings:
/// Near (native 12.5 cm / 6.25 cm), Mid (50 cm), and Far (2 m).
/// </summary>
internal static class ChaosBuildingLod
{
    internal const float MidCubeMetres = 0.5f;
    internal const float MidDistanceHintMetres = Voxels.ChaosVoxelCountry.NearRadiusMetres;
    internal const float FarCubeMetres = 2.0f;

    internal static ChaosBuildingLodLevel[] BuildAllRings(ChaosBuilding building)
    {
        int nativeSolid = building.CountSolid();
        ChaosBuildingLodLevel near = new(
            "Near",
            building.CubeSize,
            0f,
            building.SizeX,
            building.SizeY,
            building.SizeZ,
            nativeSolid,
            1.0,
            building);

        ChaosBuildingLodLevel mid = Downsample(building, "Mid", MidCubeMetres, MidDistanceHintMetres);
        ChaosBuildingLodLevel far = Downsample(building, "Far", FarCubeMetres, 180f);
        return [near, mid, far];
    }

    internal static ChaosBuildingLodLevel Downsample(ChaosBuilding building, string ringName, float targetCubeMetres, float distanceHintMetres)
    {
        int factor = Math.Max(1, (int)MathF.Round(targetCubeMetres / building.CubeSize));
        if (factor <= 1)
        {
            return new ChaosBuildingLodLevel(
                ringName, building.CubeSize, distanceHintMetres,
                building.SizeX, building.SizeY, building.SizeZ,
                building.CountSolid(), 1.0, building);
        }

        int nx = (building.SizeX + factor - 1) / factor;
        int ny = (building.SizeY + factor - 1) / factor;
        int nz = (building.SizeZ + factor - 1) / factor;
        byte[] dst = new byte[nx * ny * nz];
        int[] counts = new int[building.Roles.Count + 1];

        // A coarse cell becomes solid if enough fine cubes occupy it (matches thin walls staying legible at 50 cm / 2 m)
        int cellVolume = factor * factor * factor;
        int minSolid = Math.Max(1, (int)Math.Ceiling(cellVolume * (targetCubeMetres >= 1.5f ? 0.06 : 0.12)));

        int solidOut = 0;
        for (int cy = 0; cy < ny; cy++)
        for (int cz = 0; cz < nz; cz++)
        for (int cx = 0; cx < nx; cx++)
        {
            Array.Clear(counts);
            int filled = 0;
            int y0 = cy * factor, y1 = Math.Min(building.SizeY, y0 + factor);
            int z0 = cz * factor, z1 = Math.Min(building.SizeZ, z0 + factor);
            int x0 = cx * factor, x1 = Math.Min(building.SizeX, x0 + factor);

            for (int y = y0; y < y1; y++)
            for (int z = z0; z < z1; z++)
            for (int x = x0; x < x1; x++)
            {
                byte r = building.At(x, y, z);
                if (r == 0) continue;
                filled++;
                counts[r]++;
            }

            if (filled < minSolid) continue;

            byte bestRole = 1;
            int bestCount = -1;
            for (int r = 1; r < counts.Length; r++)
            {
                if (counts[r] > bestCount)
                {
                    bestCount = counts[r];
                    bestRole = (byte)r;
                }
            }
            dst[(cy * nz + cz) * nx + cx] = bestRole;
            solidOut++;
        }

        // Measure silhouette retention: fraction of fine front-projected (X, Y) silhouette covered by coarse silhouette
        int fineSil = 0, coveredSil = 0;
        for (int y = 0; y < building.SizeY; y++)
        for (int x = 0; x < building.SizeX; x++)
        {
            bool fineHit = false;
            for (int z = 0; z < building.SizeZ; z++)
                if (building.At(x, y, z) != 0) { fineHit = true; break; }
            if (!fineHit) continue;
            fineSil++;

            int cx = x / factor, cy = y / factor;
            bool coarseHit = false;
            for (int cz = 0; cz < nz; cz++)
                if (dst[(cy * nz + cz) * nx + cx] != 0) { coarseHit = true; break; }
            if (coarseHit) coveredSil++;
        }

        double retention = fineSil > 0 ? (double)coveredSil / fineSil : 1.0;
        ChaosBuilding lodBuilding = new(
            $"{building.Id}_{ringName.ToLowerInvariant()}",
            $"{building.Name} ({ringName} {targetCubeMetres:0.##} m)",
            targetCubeMetres,
            nx, ny, nz,
            [.. building.Roles],
            [.. building.Marks],
            dst,
            building.Meta);

        return new ChaosBuildingLodLevel(ringName, targetCubeMetres, distanceHintMetres, nx, ny, nz, solidOut, retention, lodBuilding);
    }
}
