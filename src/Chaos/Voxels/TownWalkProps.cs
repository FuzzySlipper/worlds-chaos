using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class TownWalk
{
    // The editor and the walk share each item's occupied rectangle.
    private void YardProp(string kind, Vector3 at, int facing, bool market)
    {
        var size = TownCatalogue.Sizes[kind];
        if (kind == "tree" && country.StreetOak((int)(at.X * 3 + at.Z)) is { } oak)
        {
            float scale = .62f + ((int)at.X % 4) * .045f;
            models.Add((oak, at, Rotation((int)at.Z % 4), new(scale)));
            Solid(at - new Vector3(.32f, 0, .32f), at + new Vector3(.32f, 3, .32f));
            return;
        }
        int w = (int)(size.Width * 16), d = (int)(size.Depth * 16);
        bool pavilion = market && kind == "well";
        bool bolts = market && kind == "stall" && facing < 2;
        string key = pavilion ? "prop/pavilion" : bolts ? "prop/bolts" : "prop/" + kind;
        if (!looks.ContainsKey(key))
        {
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
            Mesh(key, w, 88, d, ChaosCottage.VoxelSize, m.Cells, paint.Bindings);
        }
        var half = new Vector3(size.Width, 0, size.Depth) * .5f;
        Place(key, at - Vector3.Transform(half, Rotation(facing)), facing);
        if (facing % 2 == 1) half = new(half.Z, 0, half.X);
        Solid(at - half, at + half + Vector3.UnitY * (pavilion ? 5.125f : kind is "bench" or "fence" ? 1 : 3));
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
}
