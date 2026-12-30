using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Playing;

namespace Chaos.Voxels;

internal sealed partial class ChaosValleyTown
{
    internal const int RoofLossCubeThreshold = 120;

    private readonly Dictionary<string, PortePart> parts = [];
    private readonly Dictionary<string, UploadedMesh> facadeLooks = [];
    private readonly HashSet<ulong> resident = [];
    private readonly List<ulong> solidsResident = [];
    private readonly HashSet<string> reportedDamaged = new(StringComparer.Ordinal);
    private bool solidAssetInstalled;
    internal Vector3 Anchor => Site.Origin - new Vector3(obstacleOriginX, 0, obstacleOriginZ);

    internal bool IsSolidsInstalled => solidsResident.Count > 0;
    internal Action<string, bool, bool>? OnHouseDamaged { get; set; }

    private static readonly Vector3[] UnitCubeVertices = BuildUnitCubeVertices();
    private static readonly Triangle[] UnitCubeTriangles = BuildUnitCubeTriangles();

    private static Vector3[] BuildUnitCubeVertices()
    {
        List<Vector3> verts = new(24);
        foreach (Vector3 normal in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            Vector3 side = new(normal.Y, normal.Z, normal.X), up = Vector3.Cross(normal, side);
            verts.Add((normal - side - up) * 0.5f);
            verts.Add((normal + side - up) * 0.5f);
            verts.Add((normal + side + up) * 0.5f);
            verts.Add((normal - side + up) * 0.5f);
        }
        return verts.ToArray();
    }

    private static Triangle[] BuildUnitCubeTriangles()
    {
        Triangle[] tris = new Triangle[12];
        for (uint face = 0; face < 6; face++)
        {
            uint first = face * 4;
            tris[face * 2] = new(first, first + 1, first + 2);
            tris[face * 2 + 1] = new(first, first + 2, first + 3);
        }
        return tris;
    }

    private void UpdateHouses(double distance)
    {
        if (suppressed || distance > ColliderRadiusMetres)
        {
            RemoveHouses();
            return;
        }

        InstallSolidsIfNeeded();
        foreach (var part in parts.Values)
            if (!part.Gone && !resident.Contains(part.Instance)) Install(part);
    }

    private void InstallSolidsIfNeeded()
    {
        if (blueprint is null || solidsResident.Count > 0 || blueprint.Solids.Count == 0) return;
        Vector3 anchor = Anchor;
        ulong assetId = solidAssetIdBase;
        List<StaticMeshInstance> instances = new(blueprint.Solids.Count);
        for (int i = 0; i < blueprint.Solids.Count; i++)
        {
            PorteSolid s = blueprint.Solids[i];
            Vector3 size = s.High - s.Low;
            if (size.X <= 1e-4f || size.Y <= 1e-4f || size.Z <= 1e-4f) continue;
            ulong id = assetId + 1UL + (ulong)i;
            Transform pose = new(anchor + (s.Low + s.High) * 0.5f, Quaternion.Identity, size);
            instances.Add(new StaticMeshInstance(id, assetId, pose));
            solidsResident.Add(id);
        }
        if (instances.Count == 0) return;

        if (!solidAssetInstalled)
        {
            solidAssetInstalled = true;
            engine.Spatial.ApplyCollisionResidency(new(session,
                new StaticMeshAsset[] { new(assetId, default, 0, (uint)UnitCubeVertices.Length, 0, (uint)UnitCubeTriangles.Length) },
                UnitCubeVertices,
                UnitCubeTriangles,
                instances.ToArray(),
                default,
                default));
        }
        else
        {
            engine.Spatial.ApplyCollisionResidency(new(session, default, default, default, instances.ToArray(), default, default));
        }
    }

    private void RemoveHouses()
    {
        if (resident.Count > 0)
        {
            ulong[] ids = [.. resident];
            engine.Spatial.ApplyCollisionResidency(new(session, default, default, default, default, ids, ids));
            resident.Clear();
        }
        if (solidsResident.Count > 0)
        {
            ulong[] solidIds = [.. solidsResident];
            ulong[] removedAssets = solidAssetInstalled ? [solidAssetIdBase] : [];
            engine.Spatial.ApplyCollisionResidency(new(session, default, default, default, default, removedAssets, solidIds));
            solidsResident.Clear();
            solidAssetInstalled = false;
        }
    }

    private void Install(PortePart part)
    {
        var pose = part.Pose(Anchor);
        ulong id = part.Instance;
        engine.Spatial.ApplyCollisionResidency(new(session,
            new StaticMeshAsset[] { new(id, default, 0, (uint)part.Shell.Vertices.Length, 0, (uint)part.Shell.Triangles.Length) },
            part.Shell.Vertices, part.Shell.Triangles, new StaticMeshInstance[] { new(id, id, pose) }, default, default));
        resident.Add(id);
    }

    internal PorteHouse? DoorAt(in Gaze gaze)
    {
        if (resident.Count == 0 || blueprint == null) return null;
        SpatialHit hit = engine.Spatial.CastRay(new(session, gaze.Eyes, gaze.Forward, 2.5f,
            new(uint.MaxValue, uint.MaxValue), default, default, default));
        if (hit.Kind != SpatialHitKind.StaticMesh) return null;
        foreach (var house in blueprint.Houses)
            if (house.Door.Instance == hit.Instance) return house;
        return null;
    }

    internal void Toggle(PorteHouse house)
    {
        house.SetOpen(!house.Open);
        var door = house.Door;
        var pose = door.Pose(Anchor);
        engine.Spatial.ApplyCollisionResidency(new(session, default, default, default,
            new StaticMeshInstance[] { new(door.Instance, door.Instance, pose) }, default, default));
        if (!house.Open && house.Hall.Removed.Count == 0 && house.Door.Removed.Count == 0
            && !house.Hall.HasChar && !house.Door.HasChar)
            houseStates.Remove(house.Id);
        else
            houseStates[house.Id] = house.Capture();
    }

    internal bool Owns(in SpatialHit hit) =>
        hit.Kind == SpatialHitKind.StaticMesh && resident.Contains(hit.Instance);

    internal int Strike(in SpatialHit hit, float power, float radius, out uint slot)
    {
        Vector3 centre = hit.Point - hit.Normal * (radius > 0 ? .09f : .032f);
        return Damage(centre, radius > 0 ? radius : .085f, power, hit.Instance, out slot);
    }

    internal Breach Drill(ShotDamage damage, in SpatialHit hit, Vector3 way, float power, float reach)
    {
        if (blueprint is null || !Owns(hit)) return default;
        foreach (var house in blueprint.Houses)
        {
            PortePart part = hit.Instance == house.Door.Instance ? house.Door : house.Hall;
            if (part.Instance == hit.Instance) return DrillPart(part, house, damage, hit, way, power, reach);
        }
        foreach (var part in blueprint.Facades)
            if (part.Instance == hit.Instance) return DrillPart(part, null, damage, hit, way, power, reach);
        return default;
    }

    private Breach DrillPart(PortePart part, PorteHouse? house, ShotDamage damage, in SpatialHit hit,
        Vector3 way, float power, float reach)
    {
        var cut = damage.Drill(session, part, Anchor, hit, way, power, reach);
        if (cut.Removed > 0) Commit(part, house);
        return cut;
    }

    internal int Damage(Vector3 local, float radius, float power, ulong target, out uint slot)
    {
        slot = 0;
        if (resident.Count == 0 || blueprint == null) return 0;
        uint first = 0;
        int removed = 0;
        foreach (var house in blueprint.Houses)
        {
            Carve(house.Hall, house);
            Carve(house.Door, house);
        }
        foreach (var part in blueprint.Facades) Carve(part, null);
        slot = first;
        return removed;

        void Carve(PortePart part, PorteHouse? house)
        {
            if (part.Gone || (target != 0 && part.Instance != target)) return;
            int count = part.Carve(local - Anchor, radius, power, out uint surface);
            if (first == 0) first = surface;
            if (count == 0) return;
            removed += count;
            Commit(part, house);
        }
    }

    internal void CommitFire(PortePart part, int before)
    {
        bool cut = part.FinishCut(before) > 0;
        var house = part.SharedMesh == null
            ? blueprint!.Houses.FirstOrDefault(h => part == h.Hall || part == h.Door) : null;
        if (cut) Commit(part, house);
        else
        {
            // A blackened beam still supports the roof and blocks a shot.
            part.Dirty = true;
            Record(part, house);
        }
    }

    private void Commit(PortePart part, PorteHouse? house)
    {
        ulong[] ids = [part.Instance];
        engine.Spatial.ApplyCollisionResidency(new(session, default, default, default, default, ids, ids));
        resident.Remove(part.Instance);
        if (!part.Gone)
        {
            Install(part);
            part.Dirty = true;
        }
        Record(part, house);
    }

    private void Record(PortePart part, PorteHouse? house)
    {
        if (house is null)
            houseStates[part.Key] = new(part.Key, false, [.. part.Removed], [], part.SavedChar);
        else
        {
            houseStates[house.Id] = house.Capture();
            NotifyHouseDamageIfCrossed(house);
        }
    }

    private void NotifyHouseDamageIfCrossed(PorteHouse house)
    {
        bool roofLost = house.Hall.Gone || house.Hall.Removed.Count >= RoofLossCubeThreshold;
        if (!roofLost) return;
        if (house.Hall.Gone || reportedDamaged.Add(house.Id))
            OnHouseDamaged?.Invoke(house.Id, true, house.Hall.Gone);
    }

    // A hit changes cover immediately. Let the Engine build the new relief
    // on its workers, retaining the previous appearance until the swap.
    private string? RefreshHouse()
    {
        foreach (var part in parts.Values)
        {
            if (!part.Dirty || part.Gone || !fineLooks.ContainsKey(part.SharedMesh ?? part.Key)) continue;
            bool pending = false;
            foreach (var item in pendingFine)
                if (item.Key == part.Key) pending = true;
            if (pending) continue;
            part.Dirty = false;
            var mesh = Upload(part.Key, part.Grid, Vector3.Zero, deferred: true);
            var prep = engine.Graphics.ReadResourcePreparation();
            pendingFine.Add(new(part.Key, mesh, prep.LastBatch, false));
            return part.Key;
        }
        return null;
    }

    private void AcceptFine(PendingMesh item)
    {
        if (parts.TryGetValue(item.Key, out var part) && part.SharedMesh != null)
        {
            // Leave the shared fine and distant meshes for the other plots.
            if (facadeLooks.Remove(item.Key, out var previous)) Release(previous);
            facadeLooks[item.Key] = item.Mesh;
            return;
        }
        if (fineLooks.TryGetValue(item.Key, out var old))
        {
            // Never show the unbroken silhouette again on the way out.
            var distant = coarseLooks[item.Key];
            coarseLooks[item.Key] = item.Mesh;
            if (distant != old) Release(distant);
            Release(old);
        }
        fineLooks[item.Key] = item.Mesh;

        void Release(UploadedMesh mesh)
        {
            owned.Remove(mesh.Look);
            owned.Remove(mesh.Resource);
            mesh.Look.Dispose();
            mesh.Resource.Dispose();
        }
    }
}
