using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Playing;

namespace Chaos.Voxels;

internal sealed partial class ChaosValleyTown
{
    private readonly Dictionary<string, PortePart> parts = [];
    private readonly HashSet<ulong> resident = [];
    private Vector3 Anchor => Site.Origin - new Vector3(obstacleOriginX, 0, obstacleOriginZ);

    private void UpdateHouses(double distance)
    {
        if (suppressed || distance > ColliderRadiusMetres)
        {
            RemoveHouses();
            return;
        }

        foreach (var part in parts.Values)
            if (!part.Gone && !resident.Contains(part.Instance)) Install(part);
    }

    private void RemoveHouses()
    {
        if (resident.Count == 0) return;
        ulong[] ids = [.. resident];
        engine.Spatial.ApplyCollisionResidency(new(session, default, default, default, default, ids, ids));
        resident.Clear();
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
        if (!house.Open && house.Hall.Removed.Count == 0 && house.Door.Removed.Count == 0)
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

    internal int Damage(Vector3 local, float radius, float power, ulong target, out uint slot)
    {
        slot = 0;
        if (resident.Count == 0 || blueprint == null) return 0;
        uint first = 0;
        int removed = 0;
        foreach (var house in blueprint.Houses)
        {
            int before = removed;
            Carve(house.Hall);
            Carve(house.Door);
            if (removed != before) houseStates[house.Id] = house.Capture();
        }
        slot = first;
        return removed;

        void Carve(PortePart part)
        {
            if (part.Gone || (target != 0 && part.Instance != target)) return;
            int count = part.Carve(local - Anchor, radius, power, out uint surface);
            if (first == 0) first = surface;
            if (count == 0) return;
            removed += count;
            ulong[] ids = [part.Instance];
            engine.Spatial.ApplyCollisionResidency(new(session, default, default, default, default, ids, ids));
            resident.Remove(part.Instance);
            if (!part.Gone)
            {
                Install(part);
                part.Dirty = true;
            }
        }
    }

    // A hit changes cover immediately. Let the Engine build the new relief
    // on its workers, retaining the previous appearance until the swap.
    private string? RefreshHouse()
    {
        foreach (var part in parts.Values)
        {
            if (!part.Dirty || part.Gone || !fineLooks.ContainsKey(part.Key)) continue;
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
