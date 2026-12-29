using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;
using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

// Incoming station call "CUT 7". Eight 60 Hz steps per dot. The local
// audio and moving armature both sample this line, even after a long absence.
internal static class StationWire
{
    internal static readonly Vector3 Support = new(-26, 17, 28);
    internal static readonly Vector3 Pivot = new(-22, 24.125f, 28);
    private const string Call = "11101011101" + "000" + "1010111" + "000" + "111"
        + "0000000" + "1110111010101" + "00000000000000000000000";

    internal static bool Closed(double seconds) => Call[(int)(seconds * 7.5) % Call.Length] == '1';
}

internal sealed partial class ShiftMotion
{
    private static class RailParts
    {
        internal static readonly ShiftMesh Receiver = MakeReceiver();
        internal static readonly ShiftMesh Weight = MakeWeight();

        // Eighth-pitch copper coils and stop screws sit on an editable
        // hardwood base. The armature is posed separately around its pin.
        private static ShiftMesh MakeReceiver()
        {
            var m = new ShiftMesh(112, 72, 56, 56, 0, 28, .125f);
            m.Fill(-55, 0, -26, 110, 3, 52, Room.Brass);
            m.Fill(-52, 3, -23, 104, 2, 46, Room.Frame);
            foreach (int x in (int[])[-32, 0])
            {
                for (int y = 5; y < 39; y++)
                {
                    int r = y < 8 || y >= 35 ? 14 : y % 3 == 0 ? 11 : 12;
                    uint wire = r == 14 ? CastIron : r == 11 ? Room.Madder : Room.Ochre;
                    for (int j = -r; j <= r; j++)
                    for (int k = -r; k <= r; k++)
                        if (j*j + k*k <= r*r) m.Dot(x+j, y, k, wire);
                }
                m.Fill(x-4, 39, -4, 8, 2, 8, Room.Pewter);
            }
            foreach (int z in (int[])[-11, 7])
            {
                m.Fill(28, 5, z, 8, 49, 4, Room.Brass);
                m.Fill(24, 5, z-1, 16, 4, 6, Room.Ochre);
            }
            m.Fill(30, 47, -13, 4, 4, 26, CastIron);
            m.Fill(43, 5, -4, 6, 40, 8, Room.Brass);
            for (int x = -47; x <= 47; x += 94)
            for (int z = -18; z <= 18; z += 36)
            {
                m.Fill(x-2, 5, z-2, 5, 5, 5, Room.Brass);
                m.Fill(x-3, 10, z-3, 7, 2, 7, Room.Pewter);
            }
            return m;
        }

        private static ShiftMesh MakeWeight()
        {
            var m = new ShiftMesh(22, 28, 22, 11, 0, 11, .25f);
            for (int x = -10; x <= 10; x++)
            for (int z = -10; z <= 10; z++)
                if (x*x + z*z <= 100)
                    m.Fill(x, 0, z, 1, x*x+z*z > 64 ? 11 : 14, 1, CastIron);
            for (int x = -6; x <= 6; x++)
            for (int y = -5; y <= 6; y++)
                if (x*x+y*y is >= 14 and <= 36) m.Fill(x, y+18, -1, 1, 1, 3, Room.Brass);
            return m;
        }

        internal static readonly ShiftMesh Wheel = ShiftMesh.Wheel(RedStock, Room.Brass, Room.Ochre);
        internal static readonly ShiftMesh Pan = MakePan();
        internal static readonly ShiftMesh Lid = MakeLid();

        private static ShiftMesh MakePan()
        {
            var mesh = new ShiftMesh(31, 33, 31, 15, 30, 15, .5f);
            for (int i = -14; i <= 14; i++)
            for (int j = -14; j <= 14; j++)
            {
                int r = i*i + j*j;
                if (r > 196) continue;
                int y = r > 160 ? -28 : r > 122 ? -29 : -30;
                mesh.Fill(i, y, j, 1, 2, 1, r > 160 ? Room.Brass : Room.Ochre);
            }
            for (int i = 0; i < 28; i++)
            {
                mesh.Dot(0, -i, i/2, CastIron);
                mesh.Dot(i*4/9, -i, -i/4, CastIron);
                mesh.Dot(-i*4/9, -i, -i/4, CastIron);
            }
            return mesh;
        }

        private static ShiftMesh MakeLid()
        {
            var mesh = new ShiftMesh(23, 8, 23, 11, 0, 11, .25f);
            for (int x = -11; x <= 11; x++)
            for (int z = -11; z <= 11; z++)
            {
                int r = x*x + z*z;
                if (r <= 121) mesh.Fill(x, 0, z, 1, r <= 9 ? 7 : r <= 72 ? 3 : 1, 1, r <= 9 ? CastIron : Room.Brass);
            }
            return mesh;
        }
    }

    private void RailwayFitting(string layout, double seconds)
    {
        int first = parts.Count;
        switch (layout)
        {
            case "station":
                Place(RailParts.Receiver, StationWire.Support + Vector3.UnitY);
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, StationWire.Closed(seconds) ? .085f : -.05f);
                Place(BlockMesh(Room.Brass), StationWire.Pivot + Vector3.Transform(new Vector3(-3.75f,0,0), turn),
                    turn, new(11.5f, .5f, 1));
                Place(BlockMesh(CastIron), StationWire.Pivot + Vector3.Transform(new Vector3(-6,-.2f,0), turn),
                    turn, new(6, .55f, 1.6f));
                SupportedFrom(first, StationWire.Support);
                break;
            case "works":
                Press((float)(seconds % 2 * Math.PI));
                SupportedFrom(first, new(28, 38, 28));
                break;
            case "warehouse":
                // Equal lever arms, both pans hang vertically as the beam settles.
                Vector3 axle = new(0, 37, 34);
                float t = (float)(seconds % 8);
                float tilt = .10f * MathF.Sin(5*t) * MathF.Exp(-.62f*t) - .025f;
                var balance = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt);
                Place(BlockMesh(Room.Brass), axle, balance, new(36, 1.5f, 1.5f));
                Block(CastIron, axle, new(2, 2, 4));
                for (int side = -1; side <= 1; side += 2)
                {
                    var chain = axle + Vector3.Transform(new Vector3(16*side,0,0), balance);
                    Place(RailParts.Pan, chain);
                    if (side < 0)
                    {
                        Block(Room.Frame, chain - new Vector3(0,11,0), new(6, 5, 6));
                        Block(Room.Linen, chain - new Vector3(0,11,0), new(1, 5.1f, 6.1f));
                    }
                    else Place(RailParts.Weight, chain - new Vector3(0,14,0));
                }
                SupportedFrom(first, new(0, 37, 36));
                break;
            case "lodgings":
                float heat = MathF.Max(0, MathF.Sin((float)(seconds % 5 * Math.Tau / 5)));
                float lift = heat * MathF.Abs(MathF.Sin((float)(seconds % 1 * Math.Tau * 2)));
                Place(RailParts.Lid, new(-35, 26 + .5f * lift, -15),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .15f * lift), Vector3.One);
                SupportedFrom(first, new(-35, 20, -15));
                break;
        }
    }

    private void Press(float angle)
    {
        // A fixed-length pitman connects the eccentric pin to the vertical
        // slide. At bottom dead centre the die just kisses the workpiece.
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
        var hub = new Vector3(28, 39, 22);
        Place(RailParts.Wheel, hub, rotation, Vector3.One);
        var pin = hub + Vector3.Transform(new Vector3(4, 0, -4), rotation);
        var slide = new Vector3(hub.X, pin.Y - MathF.Sqrt(121 - (pin.X-hub.X)*(pin.X-hub.X)), pin.Z);
        Block(Room.Brass, pin, new(3, 3, 6));
        Place(BlockMesh(Room.Pewter), (pin + slide) / 2, Swing(pin - slide), new(2.5f, 11, 2));
        Block(CastIron, slide + new Vector3(0, -1, 4), new(8, 5, 10));
        Block(Room.Brass, slide - Vector3.UnitZ, new(3, 3, 3));
        Block(Enamel, slide + new Vector3(0, -4, 7), new(15, 2, 11));
        Block(Room.Pewter, slide + new Vector3(0, -5.5f, 7), new(12, 1, 10));
    }
}
