using System.Numerics;
using Chaos.Land;
using Rusty.Engine;

namespace Chaos.Voxels;

/// <summary>The nine stone and moss materials share one pair of moving light maps.
/// Only the maps move. All the brushwork is anchored in country coordinates.</summary>
internal sealed class RockLight(IEngineContext engine, RenderResource shader, ChaosLand land, PreparationJobs jobs) : IDisposable
{
    private sealed record Bake(Vector3 Centre, long Edits, byte[] Hillside, byte[]? Ledges);

    private readonly List<(Material Handle, MaterialRequest Request)> materials = [];
    private readonly RockLightMap map = new(land);
    private PreparationJob<Bake?>? pending;
    private RenderResource? hillside, ledges;
    private Vector3 centre, origin;
    internal long PaintedVersion { get; private set; } = -1;

    internal MaterialShader Stone(uint slot) => new(shader, Vector4.Zero)
    {
        Parameter2 = new Vector4(slot is >= ChaosRockSlot.Dark and < ChaosRockSlot.Moss ? 1 : 0,
            slot == ChaosRockSlot.Moss ? 1 : 0,
            slot == (uint)ChaosTerrainMaterial.Sandstone || slot == ChaosRockSlot.Of(ChaosRockSlot.Dark, ChaosTerrainMaterial.Sandstone) ? 1 : 0,
            0),
        Parameter3 = new Vector4(RockLightMap.Side, RockLightMap.Columns, RockLightMap.Side / RockLightMap.Columns, 0),
    };

    internal void Add(Material handle, MaterialRequest request) => materials.Add((handle, request));

    // Only one worker at a time. A superseded edit or a jump to another
    // hillside drops the result before it can colour the new faces.
    internal bool Follow(Vector3 viewer)
    {
        bool changed = false;
        if (pending != null)
        {
            if (!pending.TryTake(out var result)) return false;
            pending.Dispose();
            pending = null;
            if (result != null && result.Edits == land.EditVersion && Distance(viewer, result.Centre) < RockLightMap.Half)
            {
                var oldHill = hillside;
                var oldLedges = ledges;
                hillside = Open("hill.png", result.Hillside);
                ledges = result.Ledges == null ? null : Open("ledges.png", result.Ledges);
                centre = result.Centre;
                PaintedVersion = result.Edits;
                Update();
                oldLedges?.Dispose();
                oldHill?.Dispose();
                changed = true;
            }
        }

        long edits = land.EditVersion;
        if (edits != PaintedVersion || Distance(viewer, centre) >= ChaosVoxelCountry.NearChunkMetres)
            Start(Snap(viewer), edits);
        return changed;
    }

    private void Start(Vector3 target, long edits)
    {
        pending = jobs.Run(cancel =>
        {
            byte[] hill = RockLightMap.Hillside(land.Ground, target);
            byte[]? pixels = map.Ledges(target, cancel);
            if (cancel.IsCancellationRequested || edits != land.EditVersion) return null;
            byte[]? local = pixels == null ? null : RockLightMap.Png(RockLightMap.Width, RockLightMap.Height, pixels);
            return new Bake(target, edits, hill, local);
        });
    }

    private static float Distance(Vector3 a, Vector3 b)
    {
        Vector3 d = Vector3.Abs(a - b);
        return Math.Max(d.X, Math.Max(d.Y, d.Z));
    }

    private static Vector3 Snap(Vector3 p)
    {
        const float step = ChaosVoxelCountry.NearChunkMetres;
        return Vector3.Round(p / step) * step;
    }

    private RenderResource Open(string name, byte[] bytes)
    {
        using var source = engine.Content.AdmitReference(new(name, bytes, ReadOnlyMemory<ContentSourceFile>.Empty));
        return engine.Graphics.OpenResourceFromContent(new RenderResourceContentRequest(
            source, TextureFilter.Linear, TextureWrap.Clamp, TextureColorSpace.Linear) { Deferred = true }).Handle;
    }

    internal void Rebase(long x, long z)
    {
        origin = new(x, 0, z);
        Update();
    }

    private void Update()
    {
        foreach (var (handle, request) in materials)
        {
            var paint = request.Shader with
            {
                Parameter0 = new Vector4(origin, hillside == null ? 0 : 1f / RockLightMap.HillMetres),
                Parameter1 = new Vector4(centre, ledges == null ? 0 : .5f / RockLightMap.Half),
                TextureA = ledges == null ? default : new RenderResourceReference(ledges),
                TextureB = hillside == null ? default : new RenderResourceReference(hillside),
            };
            engine.Graphics.UpdateMaterial(new(handle, request with { Shader = paint }));
        }
    }

    public void Dispose()
    {
        pending?.Dispose();
        ledges?.Dispose();
        hillside?.Dispose();
    }
}
