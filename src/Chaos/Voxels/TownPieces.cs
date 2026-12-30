using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using RustyWorlds.Towns.Blocks;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Pure voxel drawings shared by the Studio walks and the streamed valley.
// Neither the ground level nor the render resources belong to these pieces.
internal static class TownPieces
{
    internal static uint[] Paving(TurnedBlock block, int n, int per, string set)
    {
        // A stone skirt is separate from the thin top surface.
        uint[] top=new uint[n*n];
        for(int x=0;x<n;x++)
        for(int z=0;z<n;z++)
        {
            var point=new Vector2((x+.5f)/per,(z+.5f)/per);
            char? mark=block.GroundAt(point);
            var material=mark switch
            {
                'r'=>ChaosTerrainMaterial.RoadCobble,'p'=>ChaosTerrainMaterial.Limestone,
                'f'=>x%per<per/3?ChaosTerrainMaterial.Grass:ChaosTerrainMaterial.Soil,'g'=>ChaosTerrainMaterial.Grass,
                'w'=>ChaosTerrainMaterial.Water,_=>ChaosTerrainMaterial.RoadDirt
            };
            // A dark stone gutter makes each turn readable on foot.
            if(mark=='r')
            {
                // Three courses per metre, bound with a darker
                // transverse stone every few courses.
                int row=z/3, sett=(x+row%2*3)/6;
                if((sett+row*3)%5==0)material=ChaosTerrainMaterial.Limestone;
                if((row%7==0 && z%3==0) || Edge(1,0)||Edge(-1,0)||Edge(0,1)||Edge(0,-1))
                    material=ChaosTerrainMaterial.Granite;
            }
            if(mark=='p' && (z%per==0|| (x+(z/per%2)*(per/2))%(per*2)==0))
                material=ChaosTerrainMaterial.RoadCobble;
            // Shared block letters describe use. The district supplies the
            // surface, from packed caravan tracks to a cut limestone court.
            if (mark == 'e')
                material = set switch
                {
                    "rural" or "colonial" => ChaosTerrainMaterial.Meadow,
                    "long_caravan" => ChaosTerrainMaterial.Grass,
                    "utilitarian" => ChaosTerrainMaterial.Gravel,
                    "necromancers" => ChaosTerrainMaterial.Shale,
                    "still_current" => ChaosTerrainMaterial.Granite,
                    "heights" => ChaosTerrainMaterial.Limestone,
                    "celestial" => ChaosTerrainMaterial.Sandstone,
                    _ => material
                };
            if (mark is 'r' or 'p')
            {
                bool border = material == ChaosTerrainMaterial.Granite;
                material = set switch
                {
                    "rural" or "long_caravan" => mark == 'p' ? ChaosTerrainMaterial.Soil : ChaosTerrainMaterial.RoadDirt,
                    "colonial" => mark == 'p' ? ChaosTerrainMaterial.Sand : ChaosTerrainMaterial.Sandstone,
                    "heights" => border ? ChaosTerrainMaterial.Clay : ChaosTerrainMaterial.Limestone,
                    "celestial" => border ? ChaosTerrainMaterial.Shale : ChaosTerrainMaterial.Limestone,
                    "necromancers" or "utilitarian" when border => ChaosTerrainMaterial.Shale,
                    _ => material
                };
            }
            top[z*n+x]=(uint)material;
            bool Edge(int u,int v) => x+u>=0&&x+u<n&&z+v>=0&&z+v<n &&
                block.GroundAt(point+new Vector2(u,v)/per)!='r';
        }
        return top;
    }

    internal static uint[] HouseCells(ChaosBuilding b, ChaosBuildingPalette palette, CottageProof? cottage)
    {
        uint[] slots = b.ResolveSlotTable(palette);
        uint[] cells = new uint[b.Grid.Length];
        // Building files advance one storey at a time. Engine cube
        // meshes advance up the column before moving south.
        int sx = b.SizeX, sy = b.SizeY, sz = b.SizeZ;
        ReadOnlySpan<byte> source = b.Grid;
        for (int z = 0; z < sz; z++)
        for (int y = 0; y < sy; y++)
        {
            var row = source.Slice(sx * (z + sz * y), sx);
            int start = row.IndexOfAnyExcept((byte)0);
            if (start < 0) continue;
            int offset = sx * (y + sy * z);
            int last = row.LastIndexOfAnyExcept((byte)0);
            for (int x = start; x <= last; x++) cells[offset + x] = slots[row[x]];
        }
        if (cottage != null)
        {
            for (int z = 0; z < ChaosCottage.DoorDepth; z++)
                for (int y = 0; y < ChaosCottage.DoorHeight; y++)
                    for (int x = 0; x < ChaosCottage.DoorWidth; x++)
                    {
                        uint slot = cottage.Leaf[x + ChaosCottage.DoorWidth * (y + ChaosCottage.DoorHeight * z)];
                        if (slot != 0) cells[cottage.ZeroX - 11 + x + b.SizeX * (y + 3 + b.SizeY * (cottage.ZeroZ - 40 + z))] = slot;
                    }
        }
        return cells;
    }

    internal static ShiftMesh Prop(string kind, bool pavilion, bool bolts)
    {
        var size = TownCatalogue.Sizes[kind];
        int w = (int)(size.Width * 16), d = (int)(size.Depth * 16);
        var m = new ShiftMesh(w, 88, d, w / 2, 0, d / 2, 1);
        switch (kind)
        {
            case "lamp":
                m.Fill(-3, 0, -3, 6, 9, 6, StoneDark);
                m.Fill(-1, 9, -1, 2, 36, 2, Iron);
                m.Fill(-3, 42, -3, 6, 3, 6, TimberDark);
                m.Fill(-3, 45, -3, 6, 8, 6, LanternGlow);
                m.Fill(-4, 53, -4, 8, 2, 8, Iron);
                m.Fill(-2, 55, -2, 4, 2, 4, Iron);
                break;
            case "bench":
                for (int x = -13; x <= 11; x += 24)
                {
                    m.Fill(x, 0, -4, 2, 7, 9, Iron);
                    m.Fill(x, 6, 4, 2, 10, 2, Iron);
                }
                m.Fill(-16, 7, -6, 32, 2, 11, Planks);
                m.Fill(-16, 11, 4, 32, 4, 2, Timber);
                break;
            case "well" when pavilion:
                MarketFountain(m);
                break;
            case "well":
                for(int x=-23;x<=23;x++)
                for(int z=-23;z<=23;z++)
                {
                    int r=x*x+z*z;
                    if(r>23*23)continue;
                    if(r>=17*17)
                    {
                        m.Fill(x,0,z,1,13,1,Stone);
                        m.Fill(x,13,z,1,3,1,Flagstone);
                    }
                    else m.Dot(x,4,z,ShutterGreen);
                }
                for(int x=-21;x<=19;x+=40)m.Fill(x-1,13,-2,4,29,4,Timber);
                m.Fill(-23,33,-1,46,3,3,TimberDark);
                m.Fill(0,4,-1,1,30,1,Iron);
                for(int z=-20;z<20;z++)m.Fill(-23,47-Math.Abs(z)/2,z,46,3,1,Shingle);
                break;
            case "tree":
                m.Fill(-3, 0, -3, 6, 52, 6, TimberDark);
                for (int i = 0; i < 4; i++)
                {
                    int r = 15 - 2 * i;
                    m.Oval(0, 34 + 12 * i, 0, r, 16, r, i % 2 == 0 ? IvyDark : IvyLeaf);
                }
                break;
            case "stall":
                m.Fill(-23, 0, -13, 46, 13, 9, Planks);
                for (int x = -22; x <= 20; x += 42)
                    for (int z = -14; z <= 12; z += 26) m.Fill(x, 0, z, 2, 39, 2, TimberDark);
                for (int x = -24; x < 24; x++)
                {
                    uint cloth = (x + 24) / 6 % 2 == 0
                        ? bolts ? ChaosRoomSlot.Indigo : ChaosRoomSlot.Madder : ChaosRoomSlot.Linen;
                    for (int z = -16; z < 16; z++) m.Fill(x, 42 - Math.Abs(z) / 3, z, 1, 2, 1, cloth);
                    m.Fill(x, 33, -16, 1, 5, 1, cloth);
                    if (bolts && x % 8 == 0)
                    {
                        m.Fill(x, 13, -13, 7, 3, 7, x < 0 ? ChaosRoomSlot.Ochre : ChaosRoomSlot.Madder);
                        m.Fill(x + 1, 16, -12, 6, 2, 6, x == 0 ? ChaosRoomSlot.Linen : ChaosRoomSlot.Green);
                    }
                    else if (!bolts && x % 3 == 0) m.Fill(x, 13, -11, 2, 3, 5, x < 0 ? Pumpkin : ShutterGreen);
                }
                break;
            case "cart":
                m.Fill(-9, 8, -8, 18, 9, 30, Planks);
                for (int x = -9; x <= 7; x += 16) m.Fill(x, 5, -24, 2, 3, 44, Timber);
                for (int x = -12; x < 12; x += 21)
                    for (int z = -8; z <= 8; z++)
                        for (int y = 0; y <= 16; y++)
                        {
                            int r = z * z + (y - 8) * (y - 8);
                            if (r <= 64 && (r > 34 || z == 0 || y == 8)) m.Fill(x, y, z + 6, 3, 1, 1, TimberDark);
                        }
                break;
            case "fence":
                m.Fill(-24, 5, -1, 48, 3, 2, Planks);
                m.Fill(-24, 13, -1, 48, 3, 2, Planks);
                for (int i = -23; i < 23; i += 15) m.Fill(i - 1, 0, -2, 3, 18, 4, Timber);
                break;
            case "crates":
                m.Fill(-12, 0, -8, 24, 12, 16, Planks);
                m.Fill(-11, 12, -6, 15, 10, 12, Timber);
                foreach (int x in (int[])[-10, 7]) m.Fill(x, 0, -8, 2, 12, 16, TimberDark);
                break;
        }
        return m;
    }

    // Same three-metre public water point as the village well. Here the
    // crown of the roof is high enough to see over the market stalls.
    private static void MarketFountain(ShiftMesh m)
    {
        for (int x = -23; x <= 23; x++)
        for (int z = -23; z <= 23; z++)
        {
            int a = Math.Abs(x), b = Math.Abs(z);
            int r = Math.Max(Math.Max(a, b), (a + b) * 7 / 10);
            if (r > 23) continue;
            m.Fill(x, 0, z, 1, 3, 1, SlateFlag);
            if (r <= 19)
            {
                m.Fill(x, 3, z, 1, 10, 1, r == 19 ? WharfStone : StoveTile);
                m.Dot(x, 13, z, r >= 16 ? Salt : SeaGlass);
                if (r >= 16) m.Fill(x, 14, z, 1, 2, 1, Salt);
            }
            int h = 47 + (23 - r) * (23 - r) / 36;
            bool rib = a == 0 || b == 0 || a == b;
            m.Fill(x, h, z, 1, rib ? 5 : 3, 1, rib ? CopperSeam : BottleTin);
            if (r >= 20) m.Fill(x, 42, z, 1, 5, 1, r == 23 ? Pile : OxbloodBoard);
            if (r == 23) m.Dot(x, 44, z, Locket);
        }
        foreach (int x in (int[])[-14, 14])
        foreach (int z in (int[])[-14, 14])
        {
            m.Fill(x - 3, 0, z - 3, 7, 16, 7, WharfStone);
            m.Fill(x - 3, 14, z - 3, 7, 4, 7, Salt);
            m.Fill(x - 2, 18, z - 2, 5, 26, 5, OxbloodBoard);
            m.Fill(x - 3, 37, z - 3, 7, 3, 7, Lace);
            m.Fill(x - 4, 40, z - 4, 9, 8, 9, Pile);
        }
        m.Fill(-4, 14, -4, 9, 13, 9, StoveTile);
        m.Fill(-8, 21, -1, 17, 2, 3, Locket);
        m.Fill(-1, 21, -8, 3, 2, 17, Locket);
        m.Fill(-5, 26, -5, 11, 2, 11, Salt);
        m.Fill(-4, 57, -4, 9, 10, 9, Pile);
        m.Fill(-3, 67, -3, 7, 6, 7, LanternPane);
        m.Fill(-5, 73, -5, 11, 2, 11, BottleTin);
        m.Fill(-1, 75, -1, 3, 7, 3, Locket);
    }

    internal static ShiftMesh Revetment(int w, int h, bool ivy)
    {
        var m = new ShiftMesh(w, h, 7, 0, 0, 6, 1);
        m.Fill(0, 0, -2, w, h, 3, WharfStone);
        for (int row = 0; row < h - 3; row += 5)
        for (int x = row % 2 == 0 ? 0 : -7; x < w; x += 15)
        {
            int a = Math.Max(0, x);
            uint stone = (x + row * 3) % 7 == 0 ? StoneMoss : row < h - 29 ? StoneDark : Stone;
            m.Fill(a, row, -3, Math.Min(w, x + 14) - a, 4, 1, stone);
        }
        m.Fill(0, h - 6, -3, w, 3, 2, Cinder);
        m.Fill(0, h - 3, -4, w, 3, 4, Salt);
        m.Fill(0, h - 1, -4, w, 1, 4, SlateFlag);
        if (h > 30)
        {
            m.Fill(0, h - 23, -4, w, 5, 2, Jetty);
            m.Fill(2, 0, -6, 5, h - 2, 4, Pile);
            m.Fill(2, h - 9, -6, 5, 2, 4, Bilge);
        }
        else
        {
            m.Fill(1, 0, -4, 6, h - 2, 3, WharfStone);
            m.Fill(0, h - 5, -5, 8, 4, 4, Salt);
            m.Fill(2, 8, -5, 4, 4, 2, Pile);
            m.Fill(3, 9, -6, 2, 2, 1, Locket);
        }
        if (ivy)
        {
            for (int x = 12; x < w - 4; x += 3)
            {
                int fall = Math.Min(h - 1, x * 7 % 11 + (x < 31 ? 7 : 1));
                for (int y = 1; y < fall; y += 2)
                {
                    int stem = x + y % 3 - 1;
                    m.Fill(stem, h - y - 1, -5, 3, 2, 3, IvyDark);
                    if ((x + y) % 5 < 3) m.Fill(stem, h - y, -6, 2, 1, 1, IvyLeaf);
                }
            }
        }
        return m;
    }

    internal static ShiftMesh StepLamp(int h)
    {
        var m = new ShiftMesh(10, h + 35, 10, 5, 0, 5, 1);
        m.Fill(-4, 0, -4, 8, h + 4, 8, WharfStone);
        m.Fill(-5, 0, -5, 10, 5, 10, Salt);
        m.Fill(-5, h - 1, -5, 10, 4, 10, Salt);
        m.Fill(-3, h + 3, -3, 6, 5, 6, BottleTin);
        m.Fill(-1, h + 8, -1, 2, 12, 2, Bilge);
        m.Fill(-2, h + 14, -2, 4, 2, 4, Locket);
        m.Fill(-4, h + 19, -4, 8, 2, 8, Pile);
        m.Fill(-3, h + 21, -3, 6, 8, 6, LanternPane);
        for (int x = -3; x <= 2; x += 5)
        for (int z = -3; z <= 2; z += 5)
            m.Fill(x, h + 21, z, 1, 8, 1, Bilge);
        for (int i = 0; i < 4; i++)
            m.Fill(i - 5, h + 29 + i, i - 5, 10 - i * 2, 1, 10 - i * 2, BottleTin);
        m.Fill(-1, h + 33, -1, 2, 2, 2, Locket);
        return m;
    }
}
