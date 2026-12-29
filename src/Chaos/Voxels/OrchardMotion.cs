using System.Numerics;
using static Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ShiftMotion
{
    private static class OrchardPieces
    {
        internal static readonly ShiftMesh Village = MillGreen();
        internal static readonly ShiftMesh Wheel = Paddles();
        internal static readonly ShiftMesh Throwing = Croft();
        internal static readonly ShiftMesh Bell = TollBell();
        internal static readonly ShiftMesh Paper = ProofSheet();
        internal static readonly ShiftMesh Neck = MakeNeck();

        private static ShiftMesh MakeNeck()
        {
            // Narrow drawn tube and a collar where it meets the boiler.
            var m = new ShiftMesh(76, 36, 16, 64, 8, 8, .25f);
            m.Fill(-5, -4, -5, 10, 4, 10, Ochre);
            m.Fill(-3, 0, -3, 6, 14, 6, Brass);
            for (int i = 0; i <= 56; i++)
            {
                int y = 11 - i*14/56;
                m.Fill(-i, y, -2, 1, 4, 4, Brass);
                if (i%21 == 6) m.Fill(-i, y-1, -3, 2, 6, 6, Ochre);
            }
            m.Fill(-58, -8, -2, 4, 8, 4, Brass);
            return m;
        }

        // A surveyor's painted wood relief. Four small cubes to a building
        // cell, so the board can hold an orchard, a stream and both banks.
        private static ShiftMesh MillGreen()
        {
            var m = new ShiftMesh(164, 56, 84, 0, 0, 0, .25f);
            for (int x = 0; x < 164; x++)
            for (int z = 0; z < 84; z++)
            {
                int hill = Math.Max(0, (z + Math.Abs(x - 80)/2 - 70) / 6);
                int water = 15 + (int)(4 * Math.Sin(x * .08));
                uint colour = Math.Abs(z-water) < 6 ? Glaze :
                    Math.Abs(z-42) < 3 || Math.Abs(x-117) < 3 ? Paving :
                    hill > 3 ? Inset : Green;
                m.Fill(x, 0, z, 1, 1 + hill, 1, colour);
            }
            void House(int x, int z, int w, int height, uint tile)
            {
                m.Fill(x, 1, z, w, height, 14, Lime);
                m.Fill(x, height, z, w, 1, 14, Frame);
                m.Fill(x+w/2-2, 1, z, 4, 7, 1, Walnut);
                for (int i = 3; i < w; i += 6)
                    m.Fill(x+i, height-4, z, 2, 3, 1, Bottle);
                for (int i = 0; i < 9; i++)
                {
                    m.Fill(x-1, height+i+1, z-1+i, w+2, 1, 1, tile);
                    m.Fill(x-1, height+i+1, z+15-i, w+2, 1, 1, tile);
                    if(i < 8) m.Fill(x, height+i+1, z+i, w, 1, 15-2*i, Lime);
                }
                m.Fill(x+2, height+2, z+6, 3, 11, 3, Brick);
            }
            House(6, 47, 23, 15, Madder);
            House(40, 48, 19, 12, Ochre);
            House(71, 24, 34, 21, Madder);
            House(87, 56, 19, 13, Slate);
            House(124, 47, 25, 14, Madder);
            House(131, 21, 18, 10, Brick);
            // The mapmaker's tower on the near side of the road.
            for (int y = 0; y < 36; y++)
            {
                int r = y < 22 ? 6 : 7 - (y-22)/2;
                for (int i = -r; i <= r; i++)
                for (int j = -r; j <= r; j++)
                {
                    if (i*i+j*j > r*r) continue;
                    m.Dot(146+i, y+1, 20+j, y >= 22 ? Madder : y == 20 || y == 11 ? Walnut :
                        Math.Abs(i) < 2 && y is > 12 and < 18 ? Bottle : Lime);
                }
            }
            m.Fill(71, 14, 24, 34, 1, 1, Walnut);
            for (int x = 73; x <= 104; x += 6) m.Fill(x, 13, 24, 1, 9, 1, Frame);
            // Road bridge with parapets. The mill axle reaches out over the leat.
            m.Fill(111, 1, 5, 12, 2, 20, Oak);
            foreach (int x in (int[])[111,121]) m.Fill(x, 3, 5, 2, 2, 20, Walnut);
            m.Fill(78, 10, 13, 4, 4, 12, Frame);
            for (int i = 0; i < 24; i++)
            {
                int x = 8 + i%6*10, z = 25 + i/6*10;
                if (z > 40) { z += 13; x += 6; }
                m.Fill(x, 1, z, 2, 10, 2, Walnut);
                m.Oval(x, 10+i%3, z, 5, 6, 5, i%3 == 0 ? ChaosCottageSlot.IvyLeaf : Bottle);
                m.Oval(x-1, 13+i%3, z, 4, 4, 4, ChaosCottageSlot.IvyLeaf);
                m.Fill(x-1, 12+i%3, z-4, 2, 2, 2, Madder);
            }
            return m;
        }

        private static ShiftMesh Paddles()
        {
            var m = new ShiftMesh(25, 25, 10, 12, 12, 5, .25f);
            for (int x = -11; x <= 11; x++)
            for (int y = -11; y <= 11; y++)
            {
                int r = x*x+y*y;
                if (r > 121) continue;
                if (r >= 76 || x == 0 || y == 0 || Math.Abs(x) == Math.Abs(y))
                    m.Fill(x, y, -2, 1, 1, 5, Walnut);
                if (r >= 78 && Math.Cos(12*Math.Atan2(y,x)) > .44)
                    m.Fill(x, y, -3, 1, 1, 7, Edge);
            }
            m.Fill(-2, -2, -4, 5, 5, 8, Brass);
            return m;
        }

        private static ShiftMesh Croft()
        {
            var m = new ShiftMesh(72, 94, 72, 36, 48, 36, .25f);
            for (int y = -48; y < 46; y++)
            {
                int radius = y switch
                {
                    < -42 => 30, < -1 => 0, < 4 => 34, < 7 => 13,
                    < 28 => 14 + (int)(9*Math.Sin((y-7)*.14)),
                    < 34 => 17-(y-27), < 41 => 10, _ => 12
                };
                if (radius == 0) continue;
                for (int x = -radius; x <= radius; x++)
                for (int z = -radius; z <= radius; z++)
                {
                    int r = x*x+z*z;
                    if (r > radius*radius || y > 10 && r < (radius-3)*(radius-3)) continue;
                    double a = Math.Atan2(z,x);
                    int wave = (int)(3*Math.Sin(a*6));
                    uint colour = y < 4 ? (Math.Cos(a*5) > .90 ? Edge : Oak)
                        : y is 12 or 13 or 25 or 26 or 41 or 42 ? Indigo
                        : Math.Abs(y-19-wave) <= 1 ? Linen
                        : y > 26 ? Brick : Madder;
                    m.Dot(x,y,z,colour);
                }
            }
            return m;
        }

        private static ShiftMesh TollBell()
        {
            var m = new ShiftMesh(28, 29, 28, 14, 28, 14, .25f);
            m.Fill(-2, -8, -2, 4, 9, 4, Frame);
            for (int h = 6; h <= 25; h++)
            {
                int radius = h < 10 ? h - 1 : 8 + (h-10)*(h-10)/45;
                for (int x = -radius; x <= radius; x++)
                for (int z = -radius; z <= radius; z++)
                {
                    int r = x*x+z*z;
                    if (r <= radius*radius && (h < 9 || r > (radius-3)*(radius-3)))
                        m.Dot(x,-h,z,h is 10 or 21 or 22 ? Ochre : Brass);
                }
            }
            return m;
        }

        // The binder has left an untrimmed sheet held down at the fold.
        private static ShiftMesh ProofSheet()
        {
            var m = new ShiftMesh(56, 2, 40, 0, 0, 0, .125f);
            m.Fill(0,0,0,56,1,40,Linen);
            for (int z = 6; z < 35; z += 4)
            for (int x = 5; x < 48 - z%7; x++)
                if ((x+z)%9 != 0) m.Dot(x,0,z, z == 34 ? Madder : Frame);
            return m;
        }
    }

    private void OrchardFitting(string layout, double seconds)
    {
        int first = parts.Count;
        switch (layout)
        {
            case "fieldoffice":
                Vector3 corner = new(-20,15,17);
                Place(OrchardPieces.Village, corner);
                Place(OrchardPieces.Wheel, corner + new Vector3(20,3,4),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(seconds%6 * Math.Tau/6)), Vector3.One);
                SupportedFrom(first, new(0,14,28));
                break;
            case "kiln":
                Place(OrchardPieces.Throwing, new(10,17,13),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(seconds%4 * Math.Tau/4)), Vector3.One);
                SupportedFrom(first, new(10,16,13));
                break;
            case "stillroom":
                // Grow at the lip, then fall into the receiving cup.
                float t = (float)(seconds % 1.5 / 1.5);
                float fall = MathF.Max(0, (t-.78f)/.22f);
                float drop = .12f + .85f*MathF.Min(1,t*1.5f);
                Place(OrchardPieces.Neck, new(37,27,26));
                Block(Glaze, new(23,25 - drop*.5f - 9*fall*fall,26), new(drop, drop*1.5f, drop));
                SupportedFrom(first, new(37,26,26));
                break;
            case "tollhouse":
                float time = (float)(seconds%7);
                float swing = .55f*MathF.Sin(time*8)*MathF.Exp(-time);
                Vector3 hook = new(19,31,4);
                Place(OrchardPieces.Bell, hook, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, swing), Vector3.One);
                Block(Walnut, hook + new Vector3(6*MathF.Sin(swing*1.7f), -6.5f, 0), new(1.4f,1.7f,1.4f));
                SupportedFrom(first, hook);
                break;
            case "bindery":
                float draft = .5f + .5f*MathF.Sin((float)(seconds%5 * Math.Tau/5));
                Place(OrchardPieces.Paper, new(-24,16.1f,-23),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .36f*draft*draft), Vector3.One);
                SupportedFrom(first, new(-24,15,-23));
                break;
        }
    }
}
