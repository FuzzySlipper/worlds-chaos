using Chaos.Buildings;
using System.Numerics;
using Rusty.Engine;
using static Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // The ivy and the room share one fixed planting in the cottage session.
    // Large furniture lives in the editable cube canvas. These are scenic details.
    private readonly List<(Appearance Look, Vector3 Offset, bool Shadows)> details = [];
    private VegetationField? detailField;
    internal int PlacedDetails { get; private set; }

    private void AddDetail(MeshResource mesh, Vector3 offset = default, bool shadows = true) =>
        details.Add((Keep(engine.Graphics.CreateMeshAppearance(mesh)), offset * VoxelSize, shadows));

    private void RegisterDetails()
    {
        if (details.Count == 0) return;
        detailField = Keep(engine.Vegetation.Create(new(session, 128, 1, VegetationFocus.At(WorldX, FloorY, WorldZ))));
        for (int i = 0; i < details.Count; i++)
        {
            engine.Vegetation.SetLayer(new VegetationLayerRequest(detailField, (uint)i, details[i].Look,
                default(OptionalMaterial), 0, 72) { CastsShadows = details[i].Shadows, Fade = 0 });
        }
    }

    // Requests arrive the update after the field is made. The map table and
    // its neighbours can straddle a tile edge even in this small room.
    internal void PlaceDetails()
    {
        if (PlacedDetails == details.Count || detailField is not { } field) return;
        var tiles = engine.Vegetation.ReadRequests(new(field, 16)).Span;
        if (tiles.Length == 0) return;
        int side = tiles[0].HeightSide;
        float[] heights = new float[side * side];
        List<VegetationRecord> records = [];
        foreach (var tile in tiles)
        {
            records.Clear();
            double size = tile.TileCells * tile.CellSize;
            for (int i = 0; i < details.Count; i++)
            {
                Vector3 p = details[i].Offset;
                double x = WorldX + p.X - tile.OriginX, z = WorldZ + p.Z - tile.OriginZ;
                if (x >= 0 && x < size && z >= 0 && z < size)
                    records.Add(new((uint)i, new((float)x, (float)FloorY + p.Y, (float)z), 0, 1));
            }
            var receipt = engine.Vegetation.CommitTile(new(field, tile.X, tile.Z, tile.Revision, heights,
                default, default, records.ToArray()));
            if (receipt.Accepted) PlacedDetails += records.Count;
        }
    }

    internal sealed record TurnedPiece(Vector3 Corner, int Side, int Height, uint[] Cells);
    internal sealed record RoomFittings(List<TurnedPiece> Pieces, Vector3[] Positions, Vector3[] Normals,
        Vector2[] Uv, uint[] Indices, uint LitCount);

    private void BuildRoomDetails()
    {
        RoomFittings room = LayOutRoom(Plan);
        foreach (var item in room.Pieces)
        {
            uint side = (uint)item.Side;
            var turned = Keep(engine.Graphics.CreateCubeMesh(new CubeMeshRequest(
                new(side, (uint)item.Height, side), VoxelSize / 4, default, item.Cells, palette.Bindings)
            { CornerOcclusion = ChaosCottagePalette.CornerShade }));
            AddDetail(turned, item.Corner);
        }
        RenderResource atlas, shade, flame;
        try
        {
            using ContentReference source = engine.Content.OpenReference(new("textures/cottage-room.png"));
            atlas = Keep(engine.Graphics.OpenResourceFromContent(new RenderResourceContentRequest(
                source, TextureFilter.NearestMipmapped, TextureWrap.Clamp) { Deferred = true }).Handle);
            shade = Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/cottage-room.wgsl")).Handle);
            flame = Keep(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/hearth.wgsl")).Handle);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"chaos: omitting painted room details: {ex.Message}");
            return;
        }

        Color white = new(1, 1, 1, 1);
        Material paper = Keep(engine.Graphics.CreateMaterial(
            new MaterialRequest(white, new RenderResourceReference(atlas), .95f, white, Vector3.Zero, 0, true)
            {
                AlphaMode = MaterialAlphaMode.Mask, AlphaCutoff = .45f,
                Shader = ChaosCottagePalette.RoomShader(shade, WorldFromLocalCube(0, 0, 0), Plan),
            }));
        Material fire = Keep(engine.Graphics.CreateMaterial(
            new MaterialRequest(white, default, 1, white, Vector3.Zero, 0, true)
            {
                AlphaMode = MaterialAlphaMode.Mask,
                Shader = new MaterialShader(flame, Vector4.Zero) { TextureA = atlas },
            }));

        var mesh = Keep(engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
            room.Positions, room.Normals, room.Uv,
            Enumerable.Repeat(white, room.Positions.Length).ToArray(), room.Indices,
            new MeshGroup[] { new(0, 0, room.LitCount), new(1, room.LitCount, (uint)room.Indices.Length - room.LitCount) },
            new MeshMaterialBinding[] { new(0, paper), new(1, fire) })));
        AddDetail(mesh);

    }

    // Shared with Studio. All placements are relative to the same desk,
    // dresser, seat and window positions as the solid room.
    internal static RoomFittings LayOutRoom(CottagePlan plan)
    {
        List<TurnedPiece> pieces = [];
        // A hand can pass all the way round these. Turn their profiles in
        // quarter-size cubes, including the lip and hollow of the ink bottle.
        var home = plan.Household;
        var desk = plan.Desk;
        List<Vector3> positions = [], normals = [];
        List<Vector2> uv = [];
        List<uint> indices = [];
        if (plan.RoomLayout != null && !plan.Caravan)
        {
            int rear = plan.Rear;
            int east = plan.East;
            // Preserve the direction of the weave as rugs move to the
            // waiting aisle, bed or low tables. A strip can run either way.
            void Rug(int x, int z, int width, int depth)
            {
                if (!home.Rug) return;
                if (depth > width)
                    Print((0, 0, 256, 144), new(x, 2.045f, z + depth), new(0, 0, -depth), new(width, 0, 0));
                else Print((0, 0, 256, 144), new(x + width, 2.045f, z + depth), new(-width, 0, 0), new(0, 0, -depth));
            }

            void Pot(Vector3 at)
            {
                Turn(at, Brass, [9, 10, 11, 12, 12, 11, 10, 7, 5, 4, 7, 8, 9, 8, 7, 5, 4, 3, 3, 3, 4], Walnut);
                foreach (int side in (int[])[-1, 1])
                    Turn(at + new Vector3(side * 4, 0, -3), Linen, [3, 4, 5, 6, 6, 7, 7], Glaze);
            }

            if (home.Curtains && !plan.HasVeranda)
                foreach (int x in (int[])[-24, plan.EastWindow])
                    foreach (int side in (int[])[-1, 1])
                        Print((0, 248, 48, 144), new(x + 5 * side, 34, 33.8f + rear),
                            new(side * 8f, 0, -.55f), new(0, -22, -1.2f), -Vector3.UnitZ);
            switch (plan.RoomLayout)
            {
                case "fieldoffice":
                    // The same surveyor's inkstand as the small cottage.
                    Turn(desk + new Vector3(12.8f, 14, 9.3f), Bottle, [3,4,4,4,4,3,2,3], Brass);
                    Print((408,160,48,80), desk + new Vector3(8,22,9), new(6,0,-1), new(0,-7,1));
                    Rug(-23, -16, 52, 30);
                    Print((264,0,240,133), new(34.94f,31,14), new(0,0,26), new(0,-16,0));
                    Print((264,0,240,133), new(68,15.06f,33), new(-20,0,1), new(0,0,-9));
                    Print((56,248,64,80), new(-23,14.06f,36), new(-7,0,-1), new(1,0,-10));
                    Print((256,870,246,148), new(46.94f+east,33,8), new(0,0,24), new(0,-15,0));
                    Pot(new(61,15,-24));
                    break;
                case "stillroom":
                    for (int i = 0; i < 5; i++)
                    {
                        int x = -44 + 7*i, z = i%2 == 0 ? -16 : -26;
                        var bunch = (452, 644+110*(i%2), 56, 106);
                        Print(bunch, new(x-4,34,z), new(8,0,0), new(.8f,-13-i,.6f));
                        Print(bunch, new(x,34,z-3), new(0,0,6), new(-.6f,-12-i,1));
                    }
                    Print((100,512,96,124), new(8.92f,31,13), new(0,0,16), new(0,-15,0));
                    Print((260,746,98,116), new(-18,15.06f,-18), new(-13,0,1), new(.5f,0,-10));
                    Turn(new(-43,15,-19), Glaze, [4,6,7,7,7,6,5,4,4,5], Green);
                    // Copper cucurbit under the rising neck, blue cup beneath the lip.
                    Turn(new(37,17,26), Brass, [15,18,19,20,21,22,22,22,22,22,21,21,21,20,20,20,
                        19,19,19,20,20,19,18,17,16,15,14,13,12,11,10,9,8,7,6,5,5,5,5,5], Ochre);
                    Turn(new(23,14,26), Indigo, [6,7,8,9,9,10,10,10,11,11], Linen);
                    for (int i = 0; i < 5; i++)
                    {
                        Turn(new(45+east,20,-26+i*8), i%2 == 0 ? Bottle : Green,
                            [5,7,8,8,8,8,8,8,7,6,4,4,4,4,4,5], Brass);
                        Turn(new(45+east,28,-26+i*8), i%2 == 0 ? Linen : Ochre,
                            [6,7,8,8,8,8,8,8,8,8,7,6,7], Frame);
                    }
                    break;
                case "kiln":
                    Print((0,160,144,80), new(10,30,34.94f+rear), new(-18,0,0), new(0,-14,0));
                    for (int i = 0; i < 6; i++)
                    {
                        int z = -25 + i*10;
                        uint clay = i%3 == 0 ? Glaze : i%3 == 1 ? Madder : Indigo;
                        Turn(new(43+east,4,z), clay, [8,11,12,14,15,15,15,15,15,14,13,12,10,10,11], Linen);
                        Turn(new(43+east,15,z), Linen, [7,9,11,12,13,14,15,15,15,15,15,14,14,13,13,12,11,11,
                            10,9,8,7,6,5,5,6,7], clay);
                        Turn(new(43+east,26,z), clay, [6,7,8,9,10,11,12,13,14,15,15,15], Ochre);
                    }
                    Turn(new(-26,14,-24), Brick, [6,9,11,11,11,11,10,8,7,5,4,4,4,4,5], Ochre);
                    Turn(new(-34,14,-26), Glaze, [5,7,8,9,10,11,12], Linen);
                    break;
                case "bindery":
                    Rug(-27,-10,38,43);
                    Print((256,870,246,148), new(14,31,34.94f+rear), new(-20,0,0), new(0,-15,0));
                    Print((260,746,98,116), new(-17,16.05f,-23), new(-14,0,0), new(0,0,6),
                        Vector3.UnitY);
                    Turn(new(-41,15,-27), Bottle, [3,5,5,5,5,4,4,3], Brass);
                    Print((408,160,48,80), new(-44,24,-27), new(5,0,0), new(0,-8,0));
                    Turn(new(29,14,-17), Ochre, [5,7,7,7,7,7,7,6,6,7], Walnut);
                    break;
                case "tollhouse":
                    Rug(-12,-29,26,37);
                    Print((404,516,104,116), new(-17,31,5.95f), new(-16,0,0), new(0,-17,0));
                    Print((162,394,68,34), new(32,18.04f,10), new(-11,0,0), new(0,0,-6));
                    Turn(new(42,18,6), Brass, [5,8,9,10,11], Walnut);
                    Print((0,780,240,224), new(-20,13.05f,43), new(-23,0,0), new(0,0,-18));
                    Print((0,946,240,58), new(-19.93f,13,43), new(0,0,-18), new(0,-5,0));
                    foreach (int side in (int[])[-1,1])
                        Print((0,248,48,144), new(-18.92f,34,37-side*14),
                            new(0,0,side*10), new(.8f,-28,0), Vector3.UnitX);
                    Print((0,160,144,80), new(9,31,34.94f+rear), new(-18,0,0), new(0,-14,0));
                    Print((264,0,240,133), new(46.94f+east,31,17), new(0,0,20), new(0,-14,0));
                    Pot(new(14,14,32+rear));
                    break;
                case "station":
                    Print((512, 512, 256, 160), new(-18, 32, 2.94f), new(-26, 0, 0), new(0, -16, 0));
                    Print((776, 512, 240, 40), new(46, 34, 2.94f), new(-35, 0, 0), new(0, -5, 0));
                    Print((776, 560, 240, 40), new(10, 37, 4.94f), new(-22, 0, 0), new(0, -3, 0));
                    Print((262, 640, 96, 96), new(8, 34, 34.94f + rear), new(-20, 0, 0), new(0, -19, 0));
                    Print((162, 394, 68, 34), new(-11, 17.07f, 33), new(-6, 0, 0), new(0, 0, -10));
                    Turn(new(-39, 17, 32), Bottle, [4, 6, 6, 6, 6, 4, 4, 4], Brass);
                    Print((408, 160, 48, 80), new(-43, 25, 32), new(5, 0, 0), new(0, -7, 0));
                    Print((820, 864, 176, 96), new(32, 18.05f, 5), new(-7, 0, -1), new(.5f, 0, -3));
                    Turn(new(15, 18, 5), Brass, [8, 8, 4, 6, 7, 7, 7, 6, 4, 2, 2, 3], Brass);
                    break;
                case "warehouse":
                    Print((776, 608, 240, 40), new(21, 57, .94f), new(-42, 0, 0), new(0, -7, 0));
                    Print((56, 248, 64, 80), new(11, 47, 34.94f + rear), new(-22, 0, 0), new(0, -29, 0));
                    Print((162, 394, 68, 34), new(36, 16.05f, -14), new(-11, 0, -1), new(0, 0, -7));
                    Turn(new(41, 16, -20), Bottle, [3, 5, 5, 5, 5, 4, 3, 3], Brass);
                    for (int z = 17; z <= 49; z += 16)
                    {
                        Print((820, 864, 176, 96), new(-32.93f, 26, z + 5), new(0, 0, -10), new(0, -6, 0));
                        Print((820, 864, 176, 96), new(31.93f + east, 12, z - 5), new(0, 0, 10), new(0, -6, 0));
                    }
                    foreach (int x in (int[])[-35, 44 + east])
                        Print((820, 864, 176, 96), new(x, 26, 8.92f), new(-10, 0, 0), new(0, -6, 0));
                    break;
                case "works":
                    Print((728, 704, 280, 152), new(-21, 16.05f, 37), new(-22, 0, 0), new(0, 0, -12));
                    Print((776, 656, 240, 40), new(16, 24, -34.94f), new(29, 0, 0), new(0, -5, 0));
                    Print((728, 704, 280, 152), new(-16.06f, 33, 11), new(0, 0, 32), new(0, -17, 0));
                    Turn(new(-43, 16, 35), Pewter, [4, 6, 7, 7, 6, 4, 4, 4], Brass);
                    for (int i = 0; i < 5; i++)
                        Turn(new(21 + 6 * i, 15, -27), i%2 == 0 ? Brass : Pewter,
                            [8, 8, 8, 6, 6, 6, 6, 6, 8, 8], Pewter);
                    break;
                case "lodgings":
                    Rug(-13, 6, 25, 26);
                    Print((512, 680, 208, 168), new(-21, 32, -2.05f), new(-20, 0, 0), new(0, -16, 0));
                    for (int i = 0; i < 2; i++)
                    {
                        int x = i == 0 ? -21 : 42;
                        Print((512 + 148*i, 864, 144, 156), new(x, 12.05f, 32), new(-23, 0, 0), new(0, 0, -24));
                        Print((512 + 148*i, 864, 144, 36), new(i == 0 ? x + .06f : x - 23.06f, 12, 32),
                            new(0, 0, -24), new(0, -5, 0), i == 0 ? Vector3.UnitX : -Vector3.UnitX);
                    }
                    Print((56, 248, 64, 80), new(32, 15.04f, -11), new(-9, 0, 1), new(0, 0, -11));
                    Turn(new(40, 15, -18), Glaze, [4, 5, 6, 6, 6, 6, 6, 6], Linen);
                    Turn(new(-3, 13, 32 + rear), Glaze, [5, 7, 8, 8, 7, 6, 5, 4], Brass);
                    Print((56, 336, 96, 88), new(2, 24, 32 + rear), new(-10, 0, 1), new(0, -10, 0));
                    break;
                case "bungalow":
                    Rug(-11, -30, 30, 32);
                    Rug(-17, 14, 26, 33);
                    int[] mounts = [-39, -23, 20, 36];
                    for (int i = 0; i < mounts.Length; i++)
                        Print((i * 100, 512, 96, 124), new(mounts[i] + 6, 32, 2.94f), new(-12, 0, 0), new(0, -15, 0));
                    Print((100, 512, 96, 124), new(-21, 15.06f, -4), new(-9, 0, -1), new(1, 0, -11));
                    Print((56, 336, 96, 88), new(-29, 15.13f, -6), new(-8, 0, 2), new(-1, 0, -7));
                    Turn(new(-41, 15, -13), Glaze, [3, 5, 6, 6, 5, 4, 4, 4], Brass);
                    Print((408, 160, 48, 80), new(-41, 24, -13), new(5, 0, 1), new(0, -8, 0));
                    Pot(new(-30, 15, 43));
                    // Drape the print over the side of the mattress, between the posts.
                    Print((0, 780, 240, 224), new(43, 13.05f, 39), new(-30, 0, 0), new(0, 0, -26));
                    Print((0, 946, 240, 58), new(12.94f, 13, 13), new(0, 0, 26), new(0, -6, 0), -Vector3.UnitX);
                    foreach (int side in (int[])[-1, 1])
                        Print((372, 640, 76, 224), new(11.85f, 34, 30 - side * 18), new(0, 0, side * 10),
                            new(-1, -29, 0), -Vector3.UnitX);
                    break;
                case "portico":
                    Print((264, 0, 240, 133), new(-22, 30, -1.05f), new(-22, 0, 0), new(0, -13, 0));
                    Print((0, 640, 252, 134), new(41, 30, -1.05f), new(-22, 0, 0), new(0, -12, 0));
                    Print((56, 248, 64, 80), new(-25, 16.05f, -9), new(-9, 0, -1), new(1, 0, -11));
                    Print((128, 296, 64, 44), new(-35, 16.05f, -15), new(-8, 0, 0), new(0, 0, -5));
                    Turn(new(-22, 16, -12), Bottle, [3, 6, 6, 6, 5, 4, 4, 4], Brass);
                    Print((408, 160, 48, 80), new(-26, 24, -12), new(4, 0, 1), new(0, -7, 0));
                    Print((300, 512, 96, 124), new(6, 32, 34.94f + rear), new(-18, 0, 0), new(0, -15, 0));
                    Print((236, 394, 68, 34), new(25, 15.04f, 36), new(-55, 0, 0), new(0, 0, -8));
                    foreach (int x in (int[])[-22, -3, 16])
                    foreach (int z in (int[])[28, 36])
                    {
                        if (x == -3 && z == 28) continue;
                        Print((320, 248, 53, 53), new(x + 3, 15.09f, z + 3), new(-6, 0, 0), new(0, 0, -6));
                        Turn(new(x + 5, 15, z), Linen, [3, 4, 4, 4, 5, 5], Glaze);
                    }
                    foreach (int x in (int[])[-13, 7])
                        Turn(new(x, 15, 32), Bottle, [4, 6, 6, 6, 6, 6, 6, 6, 6, 6, 5, 4, 3, 2, 2, 2, 2, 3], Brass);
                    Turn(new(-3, 15, 31), Glaze, [6, 8, 10, 11, 12, 13, 14], Linen);
                    Print((56, 336, 96, 88), new(2, 24, 31), new(-10, 0, 2), new(0, -8, -1));
                    Turn(new(43, 16, 27), Brass, [7, 8, 10, 11, 12, 13], Pewter);
                    break;
                case "gallery":
                    Rug(-12, -30, 24, 54);
                    Print((262, 640, 96, 96), new(13.94f + east, 36, 7), new(0, 0, 11), new(0, -10, 0));
                    Print((264, 0, 240, 133), new(-13, 16.05f, 26), new(-20, 0, -1), new(.5f, 0, -12));
                    Print((56, 248, 64, 80), new(6, 32, 34.94f + rear), new(-18, 0, 0), new(0, -16, 0));
                    Turn(new(-39, 16, 22), Pewter, [4, 6, 7, 7, 6, 4, 4, 4], Brass);
                    Print((408, 160, 48, 80), new(-42, 26, 22), new(5, 0, 0), new(0, -9, 0));
                    // Above the survey office, a letter started at the window.
                    const int y = GalleryFloor;
                    Print((0, 640, 252, 134), new(-47.95f, y + 36, 18), new(0, 0, -30), new(0, -16, 0));
                    Print((0, 0, 256, 144), new(-39, y + .05f, 29), new(0, 0, -54), new(34, 0, 0));
                    Print((0, 780, 240, 224), new(-34.94f, y + 9.06f, 17), new(-9, 0, 0), new(0, 0, -32));
                    Print((56, 248, 64, 80), new(-22, y + 13.05f, 47), new(-10, 0, -1), new(1, 0, -11));
                    Turn(new(-16, y + 13, 42), Glaze, [4, 6, 7, 7, 6, 4, 4, 4], Brass);
                    Print((408, 160, 48, 80), new(-21, y + 23, 42), new(6, 0, 0), new(0, -9, 0));
                    Pot(new(-15, y + 9, 1));
                    Pot(new(31 + east, y + 11, -58));
                    foreach (int x in (int[])[-24, 18 + east])
                    foreach (int side in (int[])[-1, 1])
                        Print((372, 640, 76, 224), new(x + 12 * side, y + 32, 34.8f + rear),
                            new(-side * 9, 0, -.55f), new(0, -29, -1), -Vector3.UnitZ);
                    break;
                case "lodge":
                    Rug(-35, -26, 45, 55);
                    Rug(21, -18, 38, 35);
                    Pot(new(-24, 9, 9));
                    foreach (int z in (int[])[-19, 1, 21])
                        Print(z == 1 ? (466, 244, 46, 96) : (444, 366, 64, 60),
                            new(-46.96f, 31, z + 6), new(0, 0, -12), new(0, -14, 0));
                    Print((444, 366, 64, 60), new(50, 14.05f, -23), new(-10, 0, 0), new(0, 0, -9));
                    Turn(new(34, 14, -29), Bottle, [4, 5, 5, 5, 4, 3, 4], Brass);
                    Print((408, 160, 48, 80), new(34, 22, -29), new(4, 0, -.35f), new(0, -6.4f, .2f));
                    break;
                case "astrolabe":
                    Rug(-15, -33, 36, 27);
                    Print((312, 366, 128, 64), new(-19, 15.06f, -21), new(-16, 0, 0), new(0, 0, -10));
                    Print((312, 366, 128, 64), new(-42, 30, -33.95f), new(22, 0, 0), new(0, -11, 0));
                    Print((312, 248, 64, 64), new(8, 32, 49.94f), new(-14, 0, 0), new(0, -14, 0));
                    Turn(new(-41, 15, -30), Bottle, [4, 5, 5, 5, 4, 3, 4], Brass);
                    Print((408, 160, 48, 80), new(-41, 23, -30), new(4, 0, -.35f), new(0, -6.4f, .2f));
                    break;
                case "ember":
                    Rug(-34, -32, 53, 32);
                    Print((444, 366, 64, 60), new(38, 31, -33.96f), new(16, 0, 0), new(0, -15, 0));
                    foreach (int z in (int[])[20, 31, 42])
                    {
                        var lampBase = new Vector3(56.5f, 15, z + .5f);
                        Turn(lampBase, Brass, [10, 11, 11, 8, 6, 5, 4, 4, 3, 3, 4, 6, 6, 4, 4, 3, 3, 4, 5, 6], Ochre);
                        Turn(lampBase + new Vector3(0, 5, 0), z == 31 ? Madder : Glaze,
                            [6, 7, 9, 11, 12, 13, 14, 15, 15, 15, 14, 14, 13, 13, 12, 11, 10, 10, 11, 12], Brass);
                    }
                    Turn(new(49, 14, -24), Glaze, [5, 7, 9, 11, 12, 12, 10, 8, 6, 5, 5, 6, 7], Brass);
                    Turn(new(55, 14, -28), Madder, [6, 8, 9, 9, 7, 5, 4, 4, 5], Ochre);
                    Turn(new(34, 14, -27), Indigo, [5, 8, 9, 8, 8, 9], Linen);
                    break;
                case "pump":
                case "lift":
                case "exchange":
                    var lamp = plan.Candlestick;
                    Turn(lamp + new Vector3(6, 0, 0), Bottle, [4, 5, 5, 5, 5, 4, 3, 4], Pewter);
                    Print((162, 394, 68, 34), lamp + new Vector3(21, .04f, 3),
                        new(-11, 0, -.6f), new(.3f, 0, -6));
                    break;
                case "cacao":
                    Turn(new(-32, 16, 35), Ochre, [5, 6, 8, 9, 9, 8, 6, 6, 7], Madder);
                    Turn(new(3, 16, 29), Glaze, [4, 5, 6, 7, 7, 8], Ochre);
                    Print((162, 394, 68, 34), new(-7, 16.05f, 31), new(-9, 0, 0), new(0, 0, -4));
                    break;
                case "raincourt":
                    foreach (int x in (int[])[-34, -26, -18])
                        Turn(new(x, 12, 43), x == -26 ? Glaze : Ochre,
                            [6, 7, 8, 10, 11, 12, 12, 10, 8, 7, 6, 5, 4, 5, 6], Indigo);
                    Turn(new(34, 14, 43), Glaze, [5, 6, 7, 7, 8], Brass);
                    break;
                case "dyeworks":
                    Rug(-13, -17, 43, 21);
                    Print((236, 394, 68, 34), new(31, 14.05f, -20), new(-9, 0, 0), new(0, 0, -9));
                    Turn(new(17, 14, -29), Madder, [4, 6, 7, 7, 7, 6, 5, 4, 5], Glaze);
                    break;
                case "signal":
                    Print((264, 0, 240, 133), new(8.92f, 28, -28), new(0, 0, 19), new(0, -13, 0));
                    Print((162, 394, 68, 34), new(-7, 15.04f, 43), new(-12, 0, -.4f), new(0, 0, -6));
                    Turn(new(-31, 15, 40), Bottle, [3, 5, 5, 5, 4, 3, 4], Brass);
                    Print((408, 160, 48, 80), new(-31, 23, 40), new(4, 0, -.35f), new(0, -6.4f, .18f));
                    break;
                case "teahouse":
                    Pot(new(-26, 10, 24));
                    Pot(new(21, 10, 18));
                    Turn(new(49, 14, 17), Glaze, [6, 8, 9, 9, 9, 8, 6, 4, 4, 5], Indigo);
                    Turn(new(49, 14, 24), Ochre, [4, 6, 6, 6, 6, 5, 4, 4], Linen);
                    Print((466, 244, 46, 96), new(6, 33, 42.7f), new(-10, 0, 0), new(0, -19, -.18f));
                    break;
                case "post":
                    Print((130, 298, 64, 40), new(10, 16.05f, 20), new(-11, 0, 0), new(0, 0, -6));
                    Print((162, 394, 68, 34), new(-24, 15.05f, -22), new(-10, 0, -1), new(0, 0, -5));
                    Turn(new(-38, 15, -27), Bottle, [3, 5, 5, 5, 5, 4, 3, 4], Brass);
                    Print((408, 160, 48, 80), new(-38, 23, -27), new(4, 0, -.3f), new(0, -6.4f, .2f));
                    break;
                case "silk":
                    Print((236, 394, 68, 34), new(8, 14.04f, 40), new(-11, 0, -1), new(0, 0, -8));
                    Print((200, 248, 112, 64), new(54, 15.3f, 19.9f), new(-24, 0, 0), new(0, -8, 0));
                    break;
                case "cistern":
                    Print((162, 394, 68, 34), new(-25, 15.05f, -23), new(-9, 0, -1), new(.3f, 0, -5));
                    foreach (int x in (int[])[22, 29, 36])
                        Turn(new(x, 14, 36), Glaze, [5, 6, 6, 6, 6, 6, 5, 3, 3, 3, 3, 4], Brass);
                    break;
                case "customs":
                    Rug(-19, -34, 46, 22);
                    Print((264, 0, 240, 133), new(22, 17.05f, 1), new(-15, 0, -1), new(1, 0, -9));
                    Turn(new(20, 17, -6), Bottle, [3, 5, 5, 5, 5, 4, 3, 4], Brass);
                    Print((408, 160, 48, 80), new(20, 25, -6), new(4, 0, -.3f), new(0, -6.4f, .2f));
                    Print((56, 248, 64, 80), new(40, 17.05f, -3), new(-6, 0, 0), new(0, 0, -6));
                    Print((466, 244, 46, 96), new(8, 31, 34.65f + rear), new(-9, 0, 0), new(0, -15, -.2f));
                    break;
                case "packet":
                    Rug(-11, -30, 25, 48);
                    for (int i = 0; i < 3; i++)
                        Print((162, 394, 68, 34), new(plan.Wicket(i) + 4, 17.05f, 18 + rear), new(-9, 0, 0), new(0, 0, -5));
                    Print((128, 248, 64, 48), new(25, 12.05f, -24), new(-7, 0, 0), new(0, 0, -5));
                    break;
                case "baths":
                    Turn(new(-17, 9, 27 + rear), Brass, [6, 8, 10, 11, 12, 12, 13], Glaze);
                    Turn(new(-25, 9, 25 + rear), Glaze, [5, 6, 7, 8, 8, 8, 7, 6, 5, 4, 4, 5], Indigo);
                    Print((236, 394, 68, 34), new(-26, 17.04f, -17), new(-10, 0, 0), new(0, 0, -8));
                    for (int j = 0; j < 3; j++)
                        Print((466, 244, 46, 96), new(17 + 13 * j, 28, 24.92f + j % 2 * 2), new(-9, 0, 0), new(0, -15, 0));
                    break;
                case "yali":
                    Rug(-25, -19, 60, 35);
                    Pot(new(30, 11, -10));
                    Print((0, 248, 48, 144), new(-42, 36, 17.8f + rear), new(10, 0, 0), new(0, -27, -1), -Vector3.UnitZ);
                    Print((0, 248, 48, 144), new(-5, 36, 17.8f + rear), new(-10, 0, 0), new(0, -27, -1));
                    Print((200, 248, 112, 64), new(-15, 13.05f, 34 + rear), new(-13, 0, 0), new(0, 0, -10));
                    Print((0, 160, 144, 80), new(12, 31, 34.7f + rear), new(-15, 0, 0), new(0, -9, 0));
                    Turn(new(41 + east, 12, 11), Bottle, [5, 7, 8, 9, 10, 9, 7, 6, 5, 5, 6], Ochre);
                    Print((56, 336, 96, 88), new(46 + east, 23, 11), new(-10, 0, 0), new(0, -9, 0));
                    break;
                case "coffee":
                    Rug(-28, -8, 52, 31);
                    Pot(new(1, 12, 19));
                    for (int z = -29; z <= 8; z += 5)
                    {
                        Turn(new(44, 24, z), Glaze, [4, 5, 6, 7, 7, 8], Linen);
                        Turn(new(44, 30, z), z < -10 ? Ochre : Indigo, [5, 6, 7, 7, 7, 6, 5, 4, 4, 5], Brass);
                    }
                    Turn(new(-26, 10, -10), Glaze, [5, 6, 7, 8, 8, 9], Linen);
                    Turn(new(36, 17, -17), Brass, [9, 11, 13, 14, 14, 14, 14, 14, 14, 13, 11, 10, 9, 6, 6, 6, 5, 4], Walnut);
                    for (int z = -10; z <= 10; z += 5)
                        Turn(new(33, 17, z), Linen, [4, 4, 5, 6, 7, 7], Glaze);
                    Print((466, 244, 46, 96), new(4, 31, 34.65f), new(-9, 0, 0), new(0, -15, -.2f));
                    break;
                case "mercer":
                    Rug(-17, -24, 25, 45);
                    Print((236, 394, 68, 34), new(26, 21.05f, -12), new(-7, 0, 0), new(0, 0, -8));
                    Print((0, 0, 256, 144), new(21, 35, 27.92f), new(-15, 0, 0), new(0, -26, 0));
                    Print((200, 248, 112, 64), new(27, 15.05f, 3), new(-12, 0, 0), new(0, 0, -10));
                    break;
                case "chandler":
                    Turn(new(22, 12, 30), Brass, [6, 8, 9, 11, 12, 13], Walnut);
                    Turn(new(36, 15, -22), Bottle, [4, 6, 6, 6, 5, 4, 3, 3], Brass);
                    Print((56, 248, 64, 80), new(3, 31, 34.65f), new(-10, 0, 0), new(0, -14, 0));
                    break;
            }

            if (plan.OrchardRoom)
            {
                if (plan.RoomLayout is "kiln" or "bindery" or "stillroom")
                {
                    Print((200,248,112,64), new(-30,12.06f,34+rear), new(-7,0,0), new(0,0,-6));
                    Print((200,248,112,28), new(-30,12,27.95f+rear), new(-7,0,0), new(0,-2,0));
                }
                Turn(new(-40,25,18), Bottle, [4,6,7,7,6,5,4,4,4,4,5], Brass);
                Print((56,336,96,88), new(-39,36,22), new(0,0,-9), new(-1,-9,0));
                Print((320,248,52,52), new(-42,31,5), new(0,0,-6), new(2,-6,0));
            }
            if (plan.Canal)
                Print((198, 312, 116, 30), new(-41.93f, 37.4f, 16.5f), new(0, 0, -17), new(0, -5.3f, 0));
            var stick = plan.Candlestick;
            Turn(stick, Brass, [6, 5, 3, 2, 2, 2, 3, 2, 2, 2, 2, 2, 4, 4], Brass);
            Turn(stick + new Vector3(0, 3.5f, 0), Wax, [2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2], Wax);
            uint painted = (uint)indices.Count;
            if (!plan.DeadLabour && !plan.Celestial && !plan.HasVeranda && !plan.Railway)
            {
                Print((0, 432, 64, 80), new(-44.5f, 17, 15.5f), new(0, 0, -15), new(0, -11, 0));
                Print((0, 432, 64, 80), new(-43.4f, 12, 1.7f), new(0, 0, 10), new(.35f, -5.6f, 0));
            }
            Print((464, 160, 40, 80), stick + new Vector3(.54f, 8.1f, 0), new(-1.08f, 0, 0), new(0, -1.8f, 0));
            Print((464, 160, 40, 80), stick + new Vector3(0, 8.1f, .48f), new(0, 0, -.96f), new(0, -1.8f, 0));
            return new(pieces, [.. positions], [.. normals], [.. uv], [.. indices], painted);
        }
        if (plan.Caravan && plan.RoomLayout != null)
        {
            WindRoadCloth(plan, Print);
            Turn(new(-38, 14, -9), Glaze, [6, 8, 9, 10, 10, 9, 8, 7, 6, 5, 5, 6], Indigo);
            Turn(new(-39, 14, -14), Ochre, [4, 6, 6, 6, 6, 5, 4, 4, 5], Linen);
            if (plan.RoomLayout == "council")
            {
                Turn(new(-6, 11, 20), Brass, [4, 6, 7, 8, 7, 5, 5, 6], Walnut);
                Turn(new(10, 11, 8), Bottle, [3, 4, 5, 5, 4, 3, 4], Brass);
                Print((408, 160, 48, 80), new(10, 19, 8), new(4, 0, -.35f), new(0, -6.4f, .18f));
            }
            uint clothEnd = (uint)indices.Count;
            Print((0, 432, 64, 80), new(-36.9f, 17, 14), new(0, 0, -11), new(0, -9, 0));
            return new(pieces, [.. positions], [.. normals], [.. uv], [.. indices], clothEnd);
        }
        if (plan.Caravan)
        {
            // The tent has a portable stove, no window drapes or chimney.
            // Use the same turned pottery and printed cloth as the cottage.
            Turn(new(-40, 15, -11), Glaze, [6,8,9,10,10,9,8,7,6,5,5,6], Indigo);
            Turn(new(-40, 15, -17), Ochre, [4,6,6,6,6,5,4,4,4,5], Linen);
            Turn(plan.Dresser + new Vector3(44,15,3), Brass, [6,8,9,10,10,9,8,7,5,4,4,5], Walnut);
            Turn(desk + new Vector3(-4,14,9), Indigo, [5,6,7,8,8,9], Ochre);
            Turn(desk + new Vector3(-4,14,17), Glaze, [5,7,8,9,9,8,7,6,6,7,5,2], Brass);
            if (home.Rug) Print((0,0,256,144), desk + new Vector3(29,2.045f,24), new(-61,0,0), new(0,0,-34));
            Print((200,248,112,64), plan.Seat + new Vector3(-18,12.06f,34), new(-12,0,0), new(0,0,-7));
            Print((200,248,112,28), plan.Seat + new Vector3(-18,12,25.96f), new(-12,0,0), new(0,-2,0));
            if (home.Trade is "route keeper" or "mapmaker")
            {
                Print((264,0,240,133), desk+new Vector3(20,14.04f,21), new(-19,0,-1), new(0,0,-10));
                Turn(desk + new Vector3(15,14,8.3f), Bottle, [3,4,4,4,4,3,2,3], Brass);
                Print((408,160,48,80), desk+new Vector3(15,22,8.3f), new(4,0,-.35f), new(0,-6.4f,.18f));
            }
            else if (home.Trade=="silk merchant")
                Print((236,394,68,34),desk+new Vector3(18,22.04f,17),new(-11,0,0),new(0,0,-9));
            uint fabrics = (uint)indices.Count;
            Print((0,432,64,80), new(-36.9f,17,14), new(0,0,-11), new(0,-9,0));
            return new(pieces,positions.ToArray(),normals.ToArray(),uv.ToArray(),indices.ToArray(),fabrics);
        }
        if (home.HeightsTrade)
        {
            if (home.Trade is "cacao factor" or "cistern keeper")
            {
                Turn(desk + new Vector3(16, 14, 18), Ochre, [6, 8, 9, 10, 10, 9, 8, 7, 6, 5, 5, 6], Indigo);
                Turn(desk + new Vector3(10, 14, 18), Madder, [4, 6, 6, 6, 5, 4, 4, 4, 4, 5], Linen);
                Turn(desk + new Vector3(3, 14, 16), Glaze, [4, 5, 6, 7, 8], Ochre);
            }
            else if (home.Trade == "signaller")
                Turn(desk + new Vector3(14, 14, 10), Bottle, [4, 5, 5, 5, 4, 3, 3, 4], Brass);
        }
        if (home.Trade == "tea merchant")
        {
            foreach(int x in (int[])[-1,5,11])
                Turn(desk+new Vector3(x,15,10),Linen,[4,4,5,5,6,6,7,7],Indigo);
            Turn(desk+new Vector3(7,15,14),Glaze,[5,7,8,9,9,8,7,6,6,7,5,2],Ochre);
        }
        if (home.Trade == "waterkeeper")
            foreach(int x in (int[])[0,6])
                Turn(desk+new Vector3(x,14,17),Glaze,[5,6,6,6,6,6,5,3,3,3,3,4],Brass);
        if (home.Trade is "mapmaker" or "binder")
            Turn(desk + new Vector3(12.8f, 14, 9.3f), Bottle, [3, 4, 4, 4, 4, 3, 2, 3], Brass);
        if (home.Trade is "potter" or "herbalist")
        {
            Turn(desk + new Vector3(1, 14, 13), Glaze, [5,6,7,8,8,8,8,7,7,6,5,4,4,4,5], Indigo);
            Turn(desk + new Vector3(10, 14, 15), Ochre, [4,5,6,6,6,6,5,4,4,5], Walnut);
            Turn(desk + new Vector3(15, 14, 11), Linen, [3,4,5,5,5,4,3,4], Green);
        }
        if (home.Means == "prosperous")
            Turn(new(-39, 25, -3), Brass, [4,5,5,5,4,3,2,2,3], Walnut);
        Turn(desk + new Vector3(-2.5f, 14, 20), Brass, [6, 5, 3, 2, 2, 2, 3, 2, 2, 2, 2, 2, 4, 4], Brass);
        Turn(desk + new Vector3(-2.5f, 17.5f, 20), Wax, [2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2], Wax);
        Turn(new(-44, 15, -19), Glaze, [5, 6, 7, 8, 8, 8, 8, 8, 8, 8, 8, 7, 7, 6, 5, 4, 4, 5], Indigo);
        Turn(new(-44, 15, -13), Ochre, [4, 5, 6, 6, 6, 6, 5, 4, 3, 3, 4], Walnut);
        Turn(new(-45, 15, -27), Linen, [4, 5, 6, 7, 7, 7, 7, 7, 7, 7, 7, 6, 6, 5, 5, 5, 5, 6], Green);
        Turn(new(-39, 25, 18), Bottle, [4, 5, 6, 6, 6, 6, 5, 4, 3, 3, 3, 4], Glaze);
        Turn(plan.Dresser + new Vector3(44, 15, 6), Glaze, [4, 6, 6, 6, 6, 6, 5, 5, 4, 4, 4, 4, 5], Indigo);

        // Atlas rectangles are in scripts/atelier/room.mjs. The rug rests just
        // above the floor. Turn the sheet and curl its near edge up from the desk.
        if (home.Rug)
            Print((0, 0, 256, 144), desk + new Vector3(28, 2.045f, 24), new(-61, 0, 0), new(0, 0, -34));
        if (home.Trade is "mapmaker" or "signaller" or "customs inspector")
        {
            Vector3 map = desk + new Vector3(10.6f, 14.05f, 18.6f);
            Vector3 across = new(-15.6f, 0, -1.2f);
            if (home.Mosaic) Print((312, 366, 128, 64), map, across, new(.65f, 0, -9));
            else
            {
                Print((264, 0, 240, 133), map, across, new(.65f, 0, -9));
                Print((264, 133, 240, 19), map + new Vector3(.65f, 0, -9), across, new(.1f, .15f, -1.28f));
            }
        }
        if (home.Trade == "binder")
            Print(home.Mosaic ? (444, 366, 64, 60) : (128, 248, 64, 48),
                desk + new Vector3(6, 17.04f, 16), new(-10, 0, 0), new(0, 0, -7));
        if (home.Trade is "binder" or "mapmaker")
        {
            // The feather's nib is six pixels in from the left, just inside the neck.
            Print((408, 160, 48, 80), desk + new Vector3(12.28f, 21.94f, 9.16f), new(4, 0, -.35f),
                new(0, -6.4f, .18f), new Vector3(0, .35f, -.94f));
            Print((128, 248, 64, 48), desk + new Vector3(20, 16.045f, 19), new(-6, 0, 0), new(0, 0, -5));
            Print((376, 352, 72, 12), desk + new Vector3(20, 16, 13.96f), new(-6, 0, 0), new(0, -1, 0));
            Print((376, 352, 72, 12), desk + new Vector3(21, 15, 13.96f), new(-6, 0, 0), new(0, -1, 0));
            Print((56, 248, 64, 80), desk + new Vector3(16.3f, 14.04f, 13), new(-3.6f, 0, -.75f), new(1, 0, -4.6f));
        }
        if (home.Trade == "herbalist")
        {
            Print((56, 336, 96, 88), desk + new Vector3(5.6f, 25, 13), new(-9, 0, 0), new(0, -7.8f, 0));
            Print((192, 160, 40, 72), desk + new Vector3(13, 14.05f, 9), new(-3, 0, -1), new(-1, 0, 5));
        }

        // The court hangs a celestial chart and a painted folio in the same frames.
        if (home.HeightsTrade)
        {
            if (home.Trade == "signaller")
            {
                Print((408, 160, 48, 80), desk + new Vector3(13.5f, 22, 10), new(4, 0, -.35f), new(0, -6.4f, .18f));
                Print((162, 394, 68, 34), desk + new Vector3(20, 14.06f, 19), new(-8, 0, -.4f), new(.4f, 0, -4));
            }
            if (home.Trade == "dyer")
                Print((236, 394, 68, 34), desk + new Vector3(20, 14.05f, 19), new(-12, 0, -1), new(.5f, 0, -10));
        }
        else if (home.CanalTrade)
        {
            Print((466,244,46,96),new(4+plan.DeskX,31,34.7f+plan.Rear),new(-10,0,0),new(0,-17,-.18f));
            Print((198,312,116,30),new(-41.93f,37.4f,16.5f),new(0,0,-17),new(0,-5.3f,0));
            if(home.Trade == "postmaster")
                Print((130,298,64,40),desk+new Vector3(6,15.04f,15),new(-11,0,0),new(0,0,-6));
            if(home.Trade is "postmaster" or "waterkeeper")
                Print((162,394,68,34),desk+new Vector3(11,14.04f,13),new(-9,0,-.5f),new(.3f,0,-5));
            if(home.Trade == "weaver")
                Print((236,394,68,34),desk+new Vector3(20,14.04f,17),new(-12,0,-1),new(.6f,0,-8));
        }
        else
        {
            if (home.Means != "modest")
                Print(home.Mosaic ? (312, 366, 128, 64) : plan.Id == "mapmaker" ? (256,870,246,148) : (0, 160, 144, 80),
                    new(-41.95f, 39.4f, 16.5f), new(0, 0, -17), new(0, -9.8f, 0));
            Print(home.Mosaic ? (444, 366, 64, 60) : (56, 248, 64, 80),
                new(1 + plan.DeskX, 29, 34.93f + plan.Rear), new(-6, 0, 0), new(0, -7.5f, -.5f));
        }
        Print((56, 336, 96, 88), new(-39, 35, 22.6f), new(.4f, 0, -9.5f), new(-.25f, -8, 0));
        Print((320, 248, 52, 52), new(-40.5f, 30, 4), new(0, 0, -5), new(1, -5, 0));

        // Tied curtains catch the light inside each deep reveal.
        if (home.Curtains)
        {
            foreach (int x in (int[])[-24, plan.EastWindow])
            foreach (int side in (int[])[-1, 1])
                Print((0, 248, 48, 144), new(x + 5 * side, 34, 33.8f + plan.Rear),
                    new(side * 8f, 0, -.55f), new(0, -22, -1.2f), -Vector3.UnitZ);
        }
        Print((200, 248, 112, 64), new(-30, 12.06f, 34 + plan.Rear), new(-7, 0, 0), new(0, 0, -6));
        Print((200, 248, 112, 28), new(-30, 12, 27.95f + plan.Rear), new(-7, 0, 0), new(0, -2, 0));

        // Peg rail. Give a bunch a second spray leaning away from the wall.
        for (int i = 0; i < 3; i++)
        {
            float z = -19 - 3.25f * i;
            var herbs = (152 + i * 40, 160, 40, 72);
            Print(herbs, new(-47.8f, 29, z), new(.5f, 0, -4), new(1, -8 - i, 0));
            Print(herbs, new(-47.9f, 29, z-1), new(.6f, 0, -2), new(3, -7 - i, .7f));
        }
        Print((376, 248, 60, 92), new(-47.7f, 29, -11), new(0, 0, -7), new(.8f, -9, 0));
        Print((440, 248, 24, 92), new(-47.8f, 29, -29), new(0, 0, -2.5f), new(.65f, -8.5f, 0));
        foreach (int z in (int[])[-28, -16])
            Print((320, 312, 48, 32), new(-39.94f, 11.3f, z+1.5f), new(0, 0, -3), new(0, -2, 0));
        Jar(-46, 31, -30, 1, 3, 6);
        Jar(-47, 31, -26.5f, 2, 3, 5);
        Jar(-46, 31, -17, 0, 3, 5);
        Print((320, 248, 52, 52), new(-47, 36.5f, -9.35f), new(0, 0, -5.5f), new(1, -5.5f, 0));

        // Dresser. The bindings are painted onto existing voxel books.
        for (int i = 0; i < 3; i++) Spines(15 + i * 7, 18, 8 + i * 2);
        Spines(22, 4, 8);
        Print((320, 248, 52, 52), plan.Dresser + new Vector3(45, 20.5f, 9), new(0, 0, 5.5f), new(-.6f, -5.5f, 0));
        Print((320, 312, 48, 32), plan.Dresser + new Vector3(39.95f, 11.5f, 7), new(0, 0, 5), new(0, -3, 0));
        Print((320, 312, 48, 32), plan.Dresser + new Vector3(39.95f, 11.5f, 22), new(0, 0, 5), new(0, -3, 0));

        uint litCount = (uint)indices.Count;
        Print((0, 432, 64, 80), new(-44.5f, 17, 15.5f), new(0, 0, -15), new(0, -11, 0));
        Print((0, 432, 64, 80), new(-43.4f, 12, 1.7f), new(0, 0, 10), new(.35f, -5.6f, 0));
        Print((464, 160, 40, 80), desk + new Vector3(-1.96f, 22.1f, 20), new(-1.08f, 0, 0), new(0, -1.8f, 0));
        Print((464, 160, 40, 80), desk + new Vector3(-2.5f, 22.1f, 20.48f), new(0, 0, -.96f), new(0, -1.8f, 0));

        return new(pieces, positions.ToArray(), normals.ToArray(), uv.ToArray(), indices.ToArray(), litCount);

        void Jar(float x, float y, float z, int type, float w, float h) =>
            Print((280 + type * 32, 160, 32, 64), new(x, y+h, z+w*.5f),
                new(.65f, 0, -w), new(0, -h, 0));

        void Spines(int y, int z, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int h = 3 + (int)(Hash01(44, i, y, 43) * 3);
                Print((160 + i * 12, 344, 12, 48), plan.Dresser + new Vector3(43.96f, y+h, z+i), Vector3.UnitZ, new(0, -h, 0));
            }
        }

        void Print((int X, int Y, int W, int H) tile, Vector3 corner, Vector3 right, Vector3 down, Vector3? facing = null)
        {
            uint start = (uint)positions.Count;
            Vector3 n = facing ?? Vector3.Normalize(Vector3.Cross(down, right));
            positions.AddRange([corner * VoxelSize, (corner + down) * VoxelSize,
                (corner + down + right) * VoxelSize, (corner + right) * VoxelSize]);
            normals.AddRange([n, n, n, n]);
            float x = (tile.X + .5f) / 1024, y = (tile.Y + .5f) / 1024;
            float u = (tile.X + tile.W - .5f) / 1024, v = (tile.Y + tile.H - .5f) / 1024;
            uv.AddRange([new(x, y), new(x, v), new(u, v), new(u, y)]);
            indices.AddRange([start, start+1, start+2, start, start+2, start+3]);
        }

        void Turn(Vector3 foot, uint clay, int[] radii, uint rim)
        {
            int side = radii.Max() * 2, height = radii.Length;
            uint[] cells = new uint[side * height * side];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < side; x++)
            for (int z = 0; z < side; z++)
            {
                float dx = x + .5f - side / 2, dz = z + .5f - side / 2;
                float r = MathF.Sqrt(dx * dx + dz * dz);
                if (r > radii[y] || (clay != Wax && y >= height - 2 && r < radii[y] - 1)) continue;
                cells[x + side * (y + height * z)] = y == height - 1 ? rim : clay;
            }
            pieces.Add(new(foot - new Vector3(side / 8f, 0, side / 8f), side, height, cells));
        }
    }
}
