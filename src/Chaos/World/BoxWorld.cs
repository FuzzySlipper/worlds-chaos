using System.Numerics;
using Chaos.Land;
using Chaos.Player;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Handling;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>A box in a scene: its middle, its size in metres and its colour.</summary>
internal readonly record struct Box(Vector3 Centre, Vector3 Size, Color Color)
{
    /// <summary>The same about its own middle, for something that is used. Without a way it faces, it is used from all sides, and without a reach as far off as a hand goes.</summary>
    internal Shape Shape(Vector3 facing = default, float? reach = null) => new(new Extent(-Size / 2, Size / 2)) { Facing = facing, Reach = reach };
}

/// <summary>
/// Dynamic scene boxes (residents, wagon, gate, doors, signposts) and apart-interior rooms (such as the Watchhouse)
/// sharing the Engine spatial session with live 12.5 cm voxel cubes.
/// </summary>
internal sealed class BoxWorld : IDisposable
{
    private const ulong LampId = 1, SkyId = 2, CubeAsset = 1, FirstDrawnId = 1_000_000;
    private const uint MostCells = 1 << 18;

    private readonly IEngineContext engine;
    // Everything the scene made, let go in the opposite order.
    private readonly Stack<IDisposable> owned = [];
    private readonly Dictionary<Color, Appearance> colors = [];
    private readonly List<AppearanceFact> drawn = [];
    // The still boxes. They are the first that are drawn, in the same order.
    private readonly List<StaticMeshInstance> solid = [];
    private MeshResource? shape;
    private bool cubeAssetInstalled;
    private ulong lastId;
    private static long worlds;
    private readonly ulong firstLook = (ulong)Interlocked.Increment(ref worlds) << 32;

    internal BoxWorld(IEngineContext engine, ReadOnlySpan<Box> boxes, Vector3? lamp = null, bool createDefaultLights = true)
    {
        this.engine = engine;
        Session = Own(engine.Spatial.CreateSession(new SpatialSessionConfig(ChaosVoxelPitch.Medium, ChaosVoxelRing.ChunkEdge, VoxelSurfaceMode.GreedyCubes)));
        Add(boxes);
        if (!createDefaultLights) return;
        Own(engine.Graphics.CreateLight(new LightRequest(LampId, false, 0, lamp is Vector3 at
            ? new LightDescriptor(LightKind.Point, new Vector3(1, .84f, .62f), 14, true, at, Vector3.Zero, true, 14, 2, 0, 0, LightShadowIntent.Disabled)
            : new LightDescriptor(LightKind.Directional, new Vector3(1, .95f, .85f), 2.2f, true, Vector3.Zero, Vector3.Normalize(new Vector3(-.5f, -1, -.35f)), false, 0, 0, 0, 0, LightShadowIntent.Disabled))));
        Own(engine.Graphics.CreateLight(new LightRequest(SkyId, false, 0,
            LightDescriptor.Hemisphere(new Vector3(.62f, .72f, .85f), new Vector3(.28f, .25f, .22f), lamp is null ? 1.4f : .7f))));
    }

    internal SpatialSession Session { get; }

    /// <summary>
    /// Adds still boxes, each this much further on, and says what takes them away again: a piece of ground that is loaded while the
    /// scene goes on. What is there already stays.
    /// </summary>
    internal IDisposable Add(ReadOnlySpan<Box> boxes, Vector3 at = default)
    {
        if (boxes.IsEmpty) return new Piece(this, 1, 0);
        ulong from = lastId + 1;
        foreach (Box box in boxes)
        {
            if (!colors.TryGetValue(box.Color, out Appearance? appearance)) (shape, appearance) = Cube(box.Color);
            Transform pose = new(box.Centre + at, Quaternion.Identity, box.Size);
            drawn.Insert(solid.Count, new AppearanceFact(++lastId, false, 0, pose, appearance, true, RenderLayer.Scene));
            solid.Add(new StaticMeshInstance(lastId, CubeAsset, pose));
        }
        StaticMeshInstance[] added = solid[^boxes.Length..].ToArray();
        if (!cubeAssetInstalled)
        {
            cubeAssetInstalled = true;
            engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(
                Session,
                new[] { new StaticMeshAsset(CubeAsset, new MeshResourceReference(shape!), 0, 0, 0, 0) },
                ReadOnlyMemory<Vector3>.Empty,
                ReadOnlyMemory<Triangle>.Empty,
                added,
                default,
                default));
        }
        else
        {
            engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(Session, default, default, default, added, default, default));
        }
        return new Piece(this, from, lastId);
    }

    private sealed class Piece(BoxWorld world, ulong from, ulong to) : IDisposable
    {
        public void Dispose() => world.Remove(from, to);
    }

    private void Remove(ulong from, ulong to)
    {
        int at = solid.FindIndex(one => one.Id == from), many = (int)(to - from) + 1;
        if (at < 0) return;
        ulong[] gone = [.. solid[at..(at + many)].Select(one => one.Id)];
        solid.RemoveRange(at, many);
        drawn.RemoveRange(at, many);
        engine.Spatial.ApplyCollisionResidency(new CollisionResidencyRequest(Session, default, default, default, default, default, gone));
    }

    /// <summary>A grid of where the player can walk between two corners, for a scene in which nobody else walks.</summary>
    internal WalkGrid Ways(Vector3 min, Vector3 max)
    {
        WalkGrid grid = WaysOf(1, null);
        grid.Derive(min, max);
        return grid;
    }

    /// <summary>One such grid for each piece of ground, by a number of its own. It knows no way until it is derived, and none through a door that is shut.</summary>
    internal WalkGrid WaysOf(ulong id, ShutDoors? doors) => WaysOf(id, .25f, doors is null ? [] : [doors]);

    /// <summary>The same with cells of another size, in metres, and with whatever else closes the way. Large cells are for open ground.</summary>
    internal WalkGrid WaysOf(ulong id, float cell, params IGridCells[] parts) =>
        WaysOf(id, cell, engine.Spatial.DefaultCollisionNavigationConfig().SupportsPerColumn, parts);

    /// <summary>The same with an explicit <see cref="CollisionNavigationConfig.SupportsPerColumn"/> for multi-storey buildings and arched gates.</summary>
    internal WalkGrid WaysOf(ulong id, float cell, uint above, params IGridCells[] parts)
    {
        PlayerTuning body = new();
        CharacterControllerConfig standard = engine.Spatial.DefaultCharacterControllerConfig();
        // Between two stairs a walker is up to a stair's height off either; WalkGrid.ForSlopes widens snap for ramps and hills.
        float snap = MathF.Max(standard.Surface.MaximumStepHeight, cell);
        return new WalkGrid(engine.Spatial, Session, WalkGrid.ForSlopes(engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = id,
            CellSize = cell,
            MaximumCells = MostCells,
            SupportsPerColumn = above,
            SnapAbove = snap,
            SnapBelow = snap,
            Character = standard with { Shape = standard.Shape with { StandingHeight = body.Height, Radius = body.Radius } },
        }), parts);
    }

    /// <summary>
    /// Moves every still box this far, as when the world's origin moves the other way. The scene moves the rest. The lamp
    /// stays, so it is for a test, not for the eye.
    /// </summary>
    internal void MoveOrigin(Vector3 by)
    {
        Follow(by);
        Collide();
    }

    /// <summary>The Engine has moved the session's origin, and what is solid with it. This is for what it was only given to draw. The lamp stays here too.</summary>
    internal void Follow(Vector3 by)
    {
        for (int i = 0; i < solid.Count; i++)
        {
            Transform pose = solid[i].Transform with { Translation = solid[i].Transform.Translation + by };
            (solid[i], drawn[i]) = (solid[i] with { Transform = pose }, drawn[i] with { Transform = pose });
        }
    }

    /// <summary>Draws a box that isn't solid this time only. Its turn about the up axis is in radians.</summary>
    internal void Draw(ulong id, Box box, float yaw = 0) =>
        Draw(id, box, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw));

    /// <summary>Draws a box that isn't solid this time only, turned by an arbitrary orientation.</summary>
    internal void Draw(ulong id, Box box, Quaternion turn)
    {
        if (!colors.TryGetValue(box.Color, out Appearance? appearance)) (_, appearance) = Cube(box.Color);
        Transform pose = new(box.Centre, turn, box.Size);
        drawn.Add(new AppearanceFact(FirstDrawnId + id, false, 0, pose, appearance, true, RenderLayer.Scene));
    }

    /// <summary>Draws an animated or custom appearance (such as a parahuman body) for this frame only.</summary>
    internal void Draw(ulong id, Appearance look, in Transform at) =>
        drawn.Add(new AppearanceFact(IdOf(id), false, 0, at, look, true, RenderLayer.Scene));

    /// <summary>Per-world unique appearance fact ID for animated bodies so recreated worlds never collide with prior AnimationInstances.</summary>
    internal ulong IdOf(ulong id) => firstLook + id;

    /// <summary>Fired right after <see cref="IGraphicsService.PublishSnapshot"/> so animated bodies can apply clips to newly published facts.</summary>
    internal event Action? Published;

    internal void Publish(AppearanceFact? extra = null)
    {
        if (extra is AppearanceFact extraFact) drawn.Add(extraFact);
        engine.Graphics.PublishSnapshot(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(drawn));
        drawn.RemoveRange(solid.Count, drawn.Count - solid.Count);
        Published?.Invoke();
    }

    internal void Publish(AppearanceFact? extra, ReadOnlySpan<AppearanceFact> more)
    {
        if (extra is AppearanceFact extraFact) drawn.Add(extraFact);
        for (int i = 0; i < more.Length; i++) drawn.Add(more[i]);
        engine.Graphics.PublishSnapshot(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(drawn));
        drawn.RemoveRange(solid.Count, drawn.Count - solid.Count);
        Published?.Invoke();
    }

    public void Dispose()
    {
        engine.Graphics.PublishSnapshot([]);
        while (owned.TryPop(out IDisposable? resource)) resource.Dispose();
    }

    /// <summary>Makes the still boxes what the session's bodies collide with.</summary>
    private void Collide()
    {
        if (shape is null) return;
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(Session,
            new[] { new StaticMeshAsset(CubeAsset, new MeshResourceReference(shape), 0, 0, 0, 0) },
            ReadOnlyMemory<Vector3>.Empty, ReadOnlyMemory<Triangle>.Empty, solid.ToArray()));
    }

    private T Own<T>(T resource) where T : IDisposable
    {
        owned.Push(resource);
        return resource;
    }

    internal Appearance Glow(Vector3 light) => Cube(new Color(.08f, .06f, .05f, 1), light).Appearance;

    /// <summary>A cube one metre on a side, each face with its own corners so its edges stay sharp under the lamp.</summary>
    private (MeshResource Mesh, Appearance Appearance) Cube(Color color, Vector3 emission = default)
    {
        Material material = Own(engine.Graphics.CreateMaterial(new MaterialRequest(color, default, .85f, new Color(1, 1, 1, 1), emission, emission == default ? 0 : 1.6f, false)));
        List<Vector3> corners = [], normals = [];
        List<uint> indices = [];
        foreach (Vector3 normal in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            Vector3 side = new(normal.Y, normal.Z, normal.X), up = Vector3.Cross(normal, side);
            uint first = (uint)corners.Count;
            corners.AddRange([(normal - side - up) / 2, (normal + side - up) / 2, (normal + side + up) / 2, (normal - side + up) / 2]);
            normals.AddRange([normal, normal, normal, normal]);
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        MeshResource mesh = Own(engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(corners.ToArray(), normals.ToArray(),
            ReadOnlyMemory<Vector2>.Empty, indices.ToArray(), new[] { new MeshGroup(0, 0, (uint)indices.Count) },
            new[] { new MeshMaterialBinding(0, material) })));
        Appearance appearance = Own(engine.Graphics.CreateMeshAppearance(mesh));
        if (emission == default) colors.Add(color, appearance);
        return (mesh, appearance);
    }
}
