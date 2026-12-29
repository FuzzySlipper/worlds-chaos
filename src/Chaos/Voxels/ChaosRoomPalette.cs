using Chaos.Buildings;
using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

// Interior materials use their own light and wear. The exterior keeps its daylight palette.
internal static class ChaosRoomSlot
{
    internal const uint Lime = 40, Floor = 41, Joist = 42, Oak = 43, Edge = 44, Walnut = 45,
        Frame = 46, Green = 47, Inset = 48, Brick = 49, Soot = 50, Coal = 51,
        Pewter = 52, Brass = 53, Glaze = 54, Linen = 55, Madder = 56, Indigo = 57,
        Ochre = 58, Slate = 60, Ember = 61, Wax = 62, Bottle = 63, Fieldstone = 64, Paving = 65;
}

internal sealed partial class ChaosCottagePalette
{
    private readonly record struct RoomPaint(uint Slot, uint Colour, int Finish = 0, Vector3 Light = default);
    private const int wood = 1, boards = 2, plaster = 3, masonry = 4, enamel = 5, cloth = 6, flags = 7;
    private static readonly RoomPaint[] RoomPaints =
    [
        new(ChaosRoomSlot.Lime,   0xDCC59E, plaster),
        new(ChaosRoomSlot.Floor,  0x936343, boards),
        new(ChaosRoomSlot.Joist,  0x55352A, wood),
        new(ChaosRoomSlot.Oak,    0x9E613B, wood),
        new(ChaosRoomSlot.Edge,   0xC68C55, wood),
        new(ChaosRoomSlot.Walnut, 0x71412F, wood),
        new(ChaosRoomSlot.Frame,  0x442B29, wood),
        new(ChaosRoomSlot.Green,  0x39625A, wood),
        new(ChaosRoomSlot.Inset,  0x284347, wood),
        new(ChaosRoomSlot.Brick,  0xA25438, masonry),
        new(ChaosRoomSlot.Soot,   0x45272B, masonry),
        new(ChaosRoomSlot.Coal,   0x261C23),
        new(ChaosRoomSlot.Pewter, 0x53616A, enamel),
        new(ChaosRoomSlot.Brass,  0xD19A4F, enamel),
        new(ChaosRoomSlot.Glaze,  0x7EAE9A, enamel),
        new(ChaosRoomSlot.Linen,  0xDDD1AE, cloth),
        new(ChaosRoomSlot.Madder, 0x9C3F32, cloth),
        new(ChaosRoomSlot.Indigo, 0x374663, cloth),
        new(ChaosRoomSlot.Ochre,  0xC1833B, cloth),
        new(ChaosRoomSlot.Fieldstone, 0xA89A8C, masonry),
        new(ChaosRoomSlot.Paving, 0xB69E7D, flags),
        new(ChaosRoomSlot.Slate,  0x645658, masonry),
        new(ChaosRoomSlot.Ember,  0xB84827, 0, new(.38f, .043f, .005f)),
        new(ChaosRoomSlot.Wax,    0xE6CD95),
        new(ChaosRoomSlot.Bottle, 0x29504A, enamel),
    ];

    internal static uint Colour(uint slot)
    {
        if (slot is ChaosCottageSlot.WindowBoxSoil or ChaosCottageSlot.LavenderSoil
            or ChaosCottageSlot.GeraniumSoil or ChaosCottageSlot.CalendulaSoil)
            slot = ChaosCottageSlot.GardenSoil;
        if (Looks.TryGetValue(slot, out var paint)) return paint.BaseColor;
        return RoomPaints.First(p => p.Slot == slot).Colour;
    }

    private readonly int roomStart;

    internal VoxelSceneMaterialBinding[] ForRoom(IEngineContext engine, Vector3 anchor, CottagePlan plan, Quaternion turn)
    {
        List<VoxelSceneMaterialBinding> bindings = [.. Bindings.AsSpan(0, roomStart)];
        AddRoomMaterials(engine, bindings, anchor, plan, turn);
        return [.. bindings];
    }

    private void AddRoomMaterials(IEngineContext engine, List<VoxelSceneMaterialBinding> bindings, Vector3 anchor,
        CottagePlan plan, Quaternion turn = default)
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

        foreach (var (slot, rgb, finish, light) in RoomPaints)
        {
            var req = new MaterialRequest(ChaosVoxelPalette.Opaque(rgb), default,
                finish == enamel ? .39f : .92f, White, light, 0, false);
            if (shader is not null)
                req = req with { Shader = RoomShader(shader, anchor, plan, finish, turn) };
            bindings.Add(new(slot, Keep(engine.Graphics.CreateMaterial(req))));
        }
    }

    internal static MaterialShader RoomShader(RenderResource shader, Vector3 anchor, CottagePlan plan, int finish = 0, Quaternion turn = default) =>
        new(shader, new Vector4(anchor, ChaosVoxelCountry.RebaseQuantum),
            new Vector4(finish, plan.East, plan.Rear, RoomLight(plan)),
            new Vector4(Vector3.Transform(Vector3.UnitX, turn), 0), new Vector4(plan.Candlestick, plan.RoomLayout != null ? 1 : 0));

    // parameters[1].w in cottage-room.wgsl. Only the compact rooms and
    // the earlier furnished halls have a hearth against the west wall.
    private static float RoomLight(CottagePlan plan) => plan.RoomLayout switch
    {
        "astrolabe" => 2, "lodge" => 3, "ember" => 4,
        "gallery" => 6, "bungalow" or "portico" => 5,
        "station" => 7, "warehouse" or "works" => 8, "lodgings" => 9,
        _ => plan.DeadLabour ? 1 : 0
    };
}
