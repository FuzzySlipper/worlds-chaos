using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

internal sealed partial class ChaosValleyTown
{
    private Vector2 viewer;
    private readonly Dictionary<string, VoxelSceneMaterialBinding[]> roomPaint = [];
    private readonly Dictionary<string, List<Detail>> rooms = [];
    private RenderResource? cloth, roomShader, hearthShader;

    // Room prints and turned vessels sit on the editable structure. Test
    // only new cuts since the last visit, including edits restored on load.
    private sealed class Detail(Appearance look, Vector3 offset, Vector3 min, Vector3 max)
    {
        internal Appearance Look => look;
        internal Vector3 Offset => offset;
        private int seen;
        private bool lost;

        internal bool Lost(List<int> removed)
        {
            while (!lost && seen < removed.Count)
            {
                int address = removed[seen++];
                Vector3 p = new(address & 255, (address >> 8) & 255, address >> 16);
                lost = p == Vector3.Clamp(p, min, max);
            }
            return lost;
        }
    }

    private List<Detail> Fittings(PorteHouse house)
    {
        if (rooms.TryGetValue(house.Id, out var drawn)) return drawn;
        rooms.Add(house.Id, drawn = []);
        const float cell = ChaosCottage.VoxelSize;
        var layout = ChaosCottage.LayOutRoom(house.Plan);
        // The brass foot, wax and two painted faces of the flame all
        // belong to one candlestick. They fall with the same patch of desk.
        var stick = house.Plan.Candlestick;
        var stickMin = house.RoomZero + stick - new Vector3(2, 3, 2);
        var stickMax = house.RoomZero + stick + new Vector3(2, 9, 2);
        foreach (var piece in layout.Pieces)
        {
            uint side = (uint)piece.Side;
            var mesh = Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(new(side, (uint)piece.Height, side),
                cell / 4, default, piece.Cells, roomPaint[house.Id]) { CornerOcclusion = ChaosCottagePalette.CornerShade }));
            var start = house.RoomZero + piece.Corner;
            var extent = new Vector3(side, piece.Height, side) * .25f;
            var centre = piece.Corner + extent / 2;
            bool candle = Math.Abs(centre.X - stick.X) < .01f && Math.Abs(centre.Z - stick.Z) < .01f;
            drawn.Add(new(Keep(engine.Graphics.CreateMeshAppearance(mesh)), piece.Corner * cell,
                candle ? stickMin : start - new Vector3(1, 3, 1),
                candle ? stickMax : start + extent + Vector3.One));
        }

        try
        {
            if (cloth is null)
            {
                using ContentReference source = engine.Content.OpenReference(new("textures/cottage-room.png"));
                cloth = Keep(engine.Graphics.OpenResourceFromContent(new RenderResourceContentRequest(
                    source, TextureFilter.NearestMipmapped, TextureWrap.Clamp) { Deferred = true }).Handle);
            }
            roomShader ??= Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/cottage-room.wgsl")).Handle);
            hearthShader ??= Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/hearth.wgsl")).Handle);
        }
        catch (Exception ex) when (ex is FileNotFoundException or EngineCallException)
        {
            Console.Error.WriteLine($"Town room prints unavailable: {ex.Message}");
            return drawn;
        }

        Color white = new(1, 1, 1, 1);
        var paper = Keep(engine.Graphics.CreateMaterial(new MaterialRequest(white, new RenderResourceReference(cloth),
            .95f, white, Vector3.Zero, 0, true)
        {
            AlphaMode = MaterialAlphaMode.Mask, AlphaCutoff = .45f,
            Shader = ChaosCottagePalette.RoomShader(roomShader, Site.Origin + house.RoomOrigin, house.Plan,
                turn: house.Hall.Turn)
        }));
        var fire = Keep(engine.Graphics.CreateMaterial(new MaterialRequest(white, default, 1, white, Vector3.Zero, 0, true)
        {
            AlphaMode = MaterialAlphaMode.Mask,
            Shader = new MaterialShader(hearthShader, Vector4.Zero) { TextureA = cloth }
        }));

        // Each printed rectangle has four vertices and two triangles. Keep
        // unrelated fittings when a hole opens beside a particular window.
        for (int i = 0; i < layout.Positions.Length; i += 4)
        {
            var corners = layout.Positions.AsMemory(i, 4);
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            foreach (var v in corners.Span)
            {
                low = Vector3.Min(low, v);
                high = Vector3.Max(high, v);
            }
            bool glow = i / 4 * 6 >= layout.LitCount;
            var mesh = Keep(engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
                corners, layout.Normals.AsMemory(i, 4), layout.Uv.AsMemory(i, 4),
                new[] { white, white, white, white }, new uint[] { 0, 1, 2, 0, 2, 3 },
                new MeshGroup[] { new(0, 0, 6) }, new MeshMaterialBinding[] { new(0, glow ? fire : paper) })));
            var margin = new Vector3(2, glow ? 9 : 3, 2);
            bool wick = glow && !house.Plan.Caravan && layout.Uv[i].Y < .4f;
            drawn.Add(new(Keep(engine.Graphics.CreateMeshAppearance(mesh)), Vector3.Zero,
                wick ? stickMin : house.RoomZero + low / cell - margin,
                wick ? stickMax : house.RoomZero + high / cell + margin));
        }
        return drawn;
    }
}
