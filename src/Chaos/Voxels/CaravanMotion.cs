using Chaos.Buildings;
using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ShiftMotion
{
    // Each sail is made once at half pitch. A bowed spar, a short rope
    // to the shaft and cloth cupped towards the trailing edge turn together.
    private static class Windmill
    {
        internal static readonly ShiftMesh Sail = MakeSail();
        private static ShiftMesh MakeSail()
        {
            var m = new ShiftMesh(49, 124, 18, 9, 2, 10, .5f);
            m.Fill(-3, 0, -2, 7, 119, 5, Tar);
            m.Fill(-2, 3, -4, 5, 112, 2, SplitAsh);
            for (int i = 0; i < 4; i++) m.Fill(-4, 10 + 32 * i, -5, 9, 4, 8, i == 0 ? Buckle : Larch);
            for (int y = 28; y < 114; y++)
            {
                int w = 14 + (y - 28) / 5;
                for (int x = 4; x <= w; x++)
                {
                    float t = (x - 4f) / (w - 4f);
                    int z = (int)(6 * t - 6 * MathF.Sin(t * MathF.PI));
                    uint ink = x == w || y is 28 or 113 ? Cord : y is > 93 and < 101 ? Russet :
                        y is 90 or 104 ? Mulberry : y < 42 || x < 6 ? FeltShade : Felt;
                    m.Fill(x, y, z - 1, 1, 1, 3, ink);
                }
                if (y % 17 == 10) m.Fill(0, y, -1, w + 3, 2, 3, Larch);
            }
            for (int y = 3; y < 30; y++) m.Fill(y / 2 - 1, y, y / 5 - 1, 3, 2, 2, Cord);
            return m;
        }
    }

    private void TurnSails(CottagePlan p, float angle)
    {
        Vector3 hub = new(p.DeskX - 1, 105, -51);
        for (int i = 0; i < 6; i++)
            Place(Windmill.Sail, hub, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle + i * MathF.Tau / 6), Vector3.One);
        Block(Larch, hub - new Vector3(0, 0, 3), new(13, 13, 8));
        Block(Buckle, hub - new Vector3(0, 0, 7), new(9, 9, 3));
        Block(Stove, hub - new Vector3(0, 0, 9), new(4, 4, 2));
    }

    private void Chimes(Vector3 beam, float phase)
    {
        for (int i = 0; i < 6; i++)
        {
            // The lighter clapper has a separate swing inside the tube.
            // Shorter tubes respond faster to the same gust.
            Vector3 hook = beam + new Vector3(-25.5f + i * 6, 0, 1);
            float length = 47 - i * 5;
            float wave = phase * (6 + i) + .72f * i;
            float gust = .055f + .04f * MathF.Sin(phase * 2 - .25f * i);
            var turn = Quaternion.CreateFromYawPitchRoll(0, .13f * MathF.Sin(wave), gust * MathF.Cos(wave));
            var bob = turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .17f * MathF.Sin(wave * 2 - .5f));
            void Hang(uint slot, float down, Vector3 size) =>
                Place(BlockMesh(slot), hook + Vector3.Transform(new Vector3(0, -down, 0), turn), turn, size);
            Hang(Tar, 7, new(1, 14, 1));
            Hang(Buckle, (length + 14) / 2, new(3, length - 14, 3));
            Hang(Larch, length, new(4, 2, 4));
            var pivot = hook + Vector3.Transform(new Vector3(0, -length, 0), turn);
            Place(BlockMesh(Tar), pivot + Vector3.Transform(new Vector3(0, -4, 0), bob), bob, new(1, 8, 1));
            Place(BlockMesh(Buckle), pivot + Vector3.Transform(new Vector3(0, -9, 0), bob), bob, new(3, 3, 3));
        }
    }

    private void WindCords(CottagePlan p, float phase)
    {
        var pin = ChaosCottage.WindPin(p);
        bool hall = p.Form.Urban == "council", market = p.Form.Urban == "silkyard";
        uint cloth = hall ? Mulberry : market ? Lake : p.Form.Urban == "sailmill" ? Russet : Woad;
        int length = hall ? 12 : market ? 10 : 7;
        // Two tails sewn to one hoist. A wave travels down the braid
        // with a little slack near the end. Pivot every link at the last.
        for (int tail = 0; tail < 2; tail++)
        {
            float height = hall ? 6 : 4;
            Vector3 cursor = pin - new Vector3(0, tail * height, 0);
            for (int j = 0; j < length - 3 * tail; j++)
            {
                float t = (float)j / length;
                float turn = phase * 2 - j * .87f + pin.Y;
                float yaw = .18f + MathF.Sin(turn) * (.3f + .44f * t);
                float pitch = -.21f + t * (.25f + .24f * MathF.Sin(phase) + .29f * MathF.Cos(turn + tail * .4f));
                var rot = Quaternion.CreateFromYawPitchRoll(yaw, 0, pitch);
                Vector3 travel = Vector3.Transform(new Vector3(4.5f, 0, 0), rot);
                uint slot = j == 0 ? Buckle : j == 2 ? Saffron : j == 3 ? Fleece : tail == 0 ? cloth : hall ? Russet : IndigoCloth;
                Place(BlockMesh(slot), cursor + travel * .5f, rot, new(5, height + .34f - t * t * 1.8f, 1));
                cursor += travel;
            }
        }
    }
}
