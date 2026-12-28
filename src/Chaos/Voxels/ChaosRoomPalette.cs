using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

// Interior materials use their own light and wear. The exterior keeps its daylight palette.
internal static class ChaosRoomSlot
{
    internal const uint Lime = 40, Floor = 41, Joist = 42, Oak = 43, Edge = 44, Walnut = 45,
        Frame = 46, Green = 47, Inset = 48, Brick = 49, Soot = 50, Coal = 51,
        Pewter = 52, Brass = 53, Glaze = 54, Linen = 55, Madder = 56, Indigo = 57,
        Ochre = 58, Slate = 60, Ember = 61, Wax = 62, Bottle = 63, Fieldstone = 64;
}

internal sealed partial class ChaosCottagePalette
{
    private void AddRoomMaterials(IEngineContext engine, List<VoxelSceneMaterialBinding> bindings, Vector3 anchor)
    {
        RenderResource? shader = null;
        try
        {
            shader = Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/cottage-room.wgsl")).Handle);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"chaos: using plain cottage interior materials: {ex.Message}");
        }

        const int wood = 1, boards = 2, plaster = 3, masonry = 4, enamel = 5, cloth = 6;
        Add(ChaosRoomSlot.Lime,   0xDCC59E, plaster);
        Add(ChaosRoomSlot.Floor,  0x936343, boards);
        Add(ChaosRoomSlot.Joist,  0x55352A, wood);
        Add(ChaosRoomSlot.Oak,    0x9E613B, wood);
        Add(ChaosRoomSlot.Edge,   0xC68C55, wood);
        Add(ChaosRoomSlot.Walnut, 0x71412F, wood);
        Add(ChaosRoomSlot.Frame,  0x442B29, wood);
        Add(ChaosRoomSlot.Green,  0x39625A, wood);
        Add(ChaosRoomSlot.Inset,  0x284347, wood);
        Add(ChaosRoomSlot.Brick,  0xA25438, masonry);
        Add(ChaosRoomSlot.Soot,   0x45272B, masonry);
        Add(ChaosRoomSlot.Coal,   0x261C23);
        Add(ChaosRoomSlot.Pewter, 0x53616A, enamel);
        Add(ChaosRoomSlot.Brass,  0xD19A4F, enamel);
        Add(ChaosRoomSlot.Glaze,  0x7EAE9A, enamel);
        Add(ChaosRoomSlot.Linen,  0xDDD1AE, cloth);
        Add(ChaosRoomSlot.Madder, 0x9C3F32, cloth);
        Add(ChaosRoomSlot.Indigo, 0x374663, cloth);
        Add(ChaosRoomSlot.Ochre,  0xC1833B, cloth);
        Add(ChaosRoomSlot.Fieldstone, 0xA89A8C, masonry);
        Add(ChaosRoomSlot.Slate,  0x645658, masonry);
        Add(ChaosRoomSlot.Ember,  0xB84827, 0, new(.38f, .043f, .005f));
        Add(ChaosRoomSlot.Wax,    0xE6CD95);
        Add(ChaosRoomSlot.Bottle, 0x29504A, enamel);

        void Add(uint slot, uint rgb, int finish = 0, Vector3 light = default)
        {
            var req = new MaterialRequest(ChaosVoxelPalette.Opaque(rgb), default,
                finish == enamel ? .39f : .92f, White, light, 0, false);
            if (shader is not null)
                req = req with { Shader = RoomShader(shader, anchor, finish) };
            bindings.Add(new(slot, Keep(engine.Graphics.CreateMaterial(req))));
        }
    }

    internal static MaterialShader RoomShader(RenderResource shader, Vector3 anchor, int finish = 0) =>
        new(shader, new Vector4(anchor, ChaosVoxelCountry.RebaseQuantum), new Vector4(finish, 0, 0, 0), default, default);
}
