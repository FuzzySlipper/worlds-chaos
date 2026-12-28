using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ShiftMotion
{
    private static class PostTeam
    {
        internal static readonly ShiftMesh Sledge = BuildSledge(), Bay = Horse(Jetty), Black = Horse(Pile);
        private static ShiftMesh BuildSledge()
        {
            var m = new ShiftMesh(147, 88, 64, 76, 0, 32, .5f);
            foreach (int s in (int[])[-1, 1])
            {
                int z = 21 * s;
                m.Fill(-70, 0, z - 2, 123, 4, 5, Bilge);
                m.Fill(-69, 3, z - 2, 122, 2, 5, Jetty);
                for (int i = 0; i < 16; i++) m.Fill(52 + i, i * i / 14, z - 2, 3, 5, 5, Locket);
                foreach (int x in (int[])[-56, -14, 35]) m.Fill(x, 4, z - 2, 6, 10, 5, Pile);
            }
            m.Fill(-64, 11, -27, 119, 7, 55, Jetty);
            m.Fill(-64, 14, -28, 119, 2, 57, Butter);
            m.Fill(-63, 18, -26, 82, 32, 53, OxbloodBoard);
            for (int i = 0; i < 8; i++) m.Fill(-63 + i / 2, 48 + i, -26 + i, 82 - i, 1, 53 - 2 * i, FeltCover(i));
            for (int i = -57; i < 19; i += 21) m.Fill(i, 17, -27, 3, 41, 55, Pile);
            m.Fill(-64, 30, -27, 84, 3, 55, Locket);
            foreach (int s in (int[])[-1, 1])
            {
                int a = 27 * s;
                m.Fill(-38, 23, a - 1, 13, 16, 3, BottleTin);
                for (int i = -5; i <= 5; i++) m.Fill(-32 + i, 26 + Math.Abs(i), a - 2, 1, 11 - 2 * Math.Abs(i), 5, Locket);
            }
            // Seat, bootboard and the driver in a long, dark coat.
            m.Fill(21, 18, -24, 12, 23, 49, BottleTin);
            m.Fill(32, 18, -23, 17, 4, 47, Pile);
            m.Fill(24, 34, -11, 19, 9, 23, SlateBlue);
            m.Oval(26, 50, 0, 9, 16, 11, SlateBlue);
            m.Oval(29, 66, 0, 6, 8, 6, Jetty);
            m.Oval(30, 65, 0, 6, 5, 5, Butter);
            m.Fill(22, 58, -8, 14, 5, 17, Ensign);
            m.Fill(22, 69, -7, 14, 8, 15, Bilge);
            m.Fill(21, 69, -8, 16, 3, 17, Pile);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Fill(38, 22, s * 7 - 3, 6, 16, 7, Bilge);
                for (int j = 0; j < 16; j++) m.Fill(27 + j, 54 - j / 2, s * 9 - 2, 5, 6, 5, SlateBlue);
                m.Oval(45, 49, s * 9, 4, 3, 3, Pile);
            }
            return m;
            static uint FeltCover(int i) => i > 3 ? Salt : WharfStone;
        }

        // Shoulder, barrel, haunch and high collar. Local ground is Y=0.
        // A half cell is 3.125 cm and the withers stand 1.65 m high.
        private static ShiftMesh Horse(uint hair)
        {
            var m = new ShiftMesh(102, 81, 37, 43, 0, 18, .5f);
            m.Oval(-3, 40, 0, 26, 12, 11, hair);
            m.Oval(-19, 42, 0, 12, 12, 11, hair);
            m.Oval(14, 41, 0, 11, 13, 10, hair);
            for (int i = 0; i < 21; i++)
            {
                int x = 12 + i * 3 / 4;
                m.Oval(x, 44 + i, 0, 9 - i / 4, 5, 8 - i / 6, hair);
                m.Oval(x - 8 + i / 4, 47 + i, 0, 3, 3, 4, Bilge);
                if (i < 8) m.Oval(x + 6, 40 + i, 0, 5, 3, 10, Bilge);
            }
            m.Oval(31, 62, 0, 9, 8, 6, hair);
            for (int j = 0; j < 11; j++) m.Oval(33 + j, 61 - j * 3 / 4, 0, 5, 5, 5, hair);
            m.Oval(44, 53, 0, 5, 4, 5, Pile);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Oval(28, 70, s * 4, 2, 5, 2, hair);
                m.Oval(35, 64, s * 6, 1, 1, 1, Bilge);
                m.Fill(30, 57, s * 6 - 1, 2, 10, 2, Pile);
                m.Fill(41, 51, s * 5 - 1, 2, 9, 3, Bilge);
                m.Fill(17, 35, s * 10 - 1, 5, 16, 3, Bilge);
                m.Fill(18, 39, s * 10 - 2, 3, 4, 5, Locket);
            }
            m.Fill(-14, 44, -11, 23, 6, 23, OxbloodBoard);
            m.Fill(-15, 47, -10, 24, 6, 21, Ensign);
            m.Fill(-6, 33, -12, 3, 21, 25, Bilge);
            m.Fill(-5, 49, -13, 2, 5, 27, Locket);
            for (int j = 0; j <= 24; j++) m.Oval(-29 - j / 3, 46 - j, 0, 3, 4, 3, Bilge);
            return m;
        }
    }

    // The route curves past the steps and returns on the seaward side.
    // The runner follows the traces rather than rotating about the horses.
    private void FreightSledge(double seconds)
    {
        float t = (float)(seconds % 30 * Math.Tau / 30);
        static Vector3 Road(float a) => new(336 * MathF.Sin(a), PorteLanding.Ice, -405 + 122 * MathF.Cos(a));
        Vector3 pair = Road(t);
        float rate = Vector3.Distance(pair, Road(t - .01f)) * 100;
        var behind = Road(t - 69 / rate);
        Vector3 along = Vector3.Normalize(pair - behind);
        var rear = pair - along * 69;
        var teamTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(122 * MathF.Sin(t), 336 * MathF.Cos(t)));
        var wagonTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-along.Z, along.X));
        Place(PostTeam.Sledge, rear, wagonTurn, Vector3.One);
        float stride = 32 * t + 3.6f * MathF.Sin(2 * t);
        float reach = rate / (32 + 7.2f * MathF.Cos(2 * t)) * 1.4f;
        for (int s = -1; s <= 1; s += 2)
        {
            float phase = stride + .35f * s;
            Vector3 foot = pair + Vector3.Transform(new Vector3(0, 0, s * 9), teamTurn);
            Vector3 body = foot + new Vector3(0, .38f * MathF.Cos(phase * 2), 0);
            Place(s < 0 ? PostTeam.Bay : PostTeam.Black, body, teamTurn, Vector3.One);
            Link(rear + Vector3.Transform(new Vector3(23, 24, s * 5), wagonTurn),
                body + Vector3.Transform(new Vector3(21, 27, s * 3), teamTurn), .52f, Pile);
            Link(rear + Vector3.Transform(new Vector3(16, 9, s * 10), wagonTurn),
                body + Vector3.Transform(new Vector3(9, 20, s * 5), teamTurn), .9f, Bilge);
            for (int leg = -1; leg <= 1; leg += 2)
                for (int side = -1; side <= 1; side += 2)
                {
                    // Diagonal pairs trot together. Keep the planted hoof
                    // travelling back at ground speed during its support phase.
                    float a = phase + (leg * side < 0 ? MathF.PI : 0);
                    float swing = MathF.Max(0, -MathF.Cos(a));
                    float x = leg > 0 ? 7 : -9;
                    Vector3 socket = body + Vector3.Transform(new Vector3(x, 18, side * 3.4f), teamTurn);
                    Vector3 hoof = foot + Vector3.Transform(new Vector3(x - MathF.Sin(a) * reach, 1.35f + swing * 3.5f, side * 3.4f), teamTurn);
                    Vector3 knee = Vector3.Lerp(socket, hoof, .48f) + Vector3.Transform(new Vector3(leg * (1.3f + 2.6f * swing), .7f * swing, 0), teamTurn);
                    Link(socket, knee, 3.2f, s < 0 ? Jetty : Pile);
                    Link(knee, hoof, 1.85f, Pile);
                    Place(BlockMesh(Bilge), hoof, teamTurn, new Vector3(3, 2.6f, 2.3f));
                }
        }
        void Link(Vector3 a, Vector3 b, float w, uint colour)
        {
            var v = b - a;
            Place(BlockMesh(colour), (a + b) * .5f, Swing(v), new(w, v.Length() + w * .55f, w));
        }
    }
}
