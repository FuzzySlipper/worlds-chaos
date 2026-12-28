using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// Ordinary fittings do the work. One impossibility per shop is enough.
// The fixed cases and stops are part of the 6.25 cm building, while the
// moving objects and small handles can be drawn on a finer grid.
internal sealed partial class ShiftMotion
{
    private static float Ease(float t)
    {
        float q = Math.Clamp(t, 0, 1);
        return q * q * (3 - 2 * q);
    }

    private static float Traverse(float cycle, float pause)
    {
        float travel = 1 - MathF.Abs(2 * cycle - 1);
        return Ease((travel - pause) / (1 - 2 * pause));
    }

    private void LetterCarrier(CottagePlan plan, float cycle)
    {
        float slide = Traverse(cycle, .11f);
        // Dock the two ceramic shoes against the terminal faces. A narrow
        // amber strip travels with the carriage. The letter stays level.
        float x = -28 + slide * (54 + plan.East);
        Block(Boiler, new(x, 66, -60), new(14, 8, 7));
        Block(Ink, new(x, 66, -64), new(11, 6, 1));
        foreach (int sign in (ReadOnlySpan<int>)[-1, 1])
        {
            Block(Biscuit, new(x + sign * 6.5f, 66, -60), new(2, 8, 8));
            Block(BrassEdge, new(x, 66 + sign * 3.5f, -63), new(12, 1, 3));
        }
        Block(Paper, new(x, 66, -64.7f), new(8, 4, .65f));
        Block(Lacquer, new(x, 66, -65.08f), new(1.5f, 1.5f, .3f));
        Block(Signal, new(x, 62.6f, -64.55f), new(5, .68f, .55f));
    }

    private void LiftWater(CottagePlan plan, float cycle)
    {
        float x = 34.5f + plan.East / 2;
        // Each measure takes its shape from the lower aperture. Let the
        // visible volume grow and shrink as it enters the two fixed boxes.
        for (int i = 0; i < 3; i++)
        {
            float u = (cycle + i / 3f) % 1;
            float y = 19 + 81 * u;
            float bottom = Math.Max(23, y - 4.5f), top = Math.Min(96, y + 4.5f);
            float h = top - bottom;
            float wave = MathF.Sin(u * MathF.Tau * 5);
            Place(CanalPieces.Measure, new(x, bottom, -58), Quaternion.Identity, new(1 + .04f * wave, h / 9, 1 - .04f * wave));
            // Bubbles rise faster than the measure and fade at its lip.
            for (int j = 0; j < 3; j++)
            {
                float t = (u * 3 + j * .33f) % 1;
                float r = .05f + .69f * MathF.Sin(MathF.PI * t);
                Block(Biscuit, new(x + 2.2f * (j - 1) + wave * .54f, bottom + t * h, -62.25f), new(r, r, .47f));
            }
        }
        // The service light marks the column, not each rising measure.
        float mark = 5 * MathF.Sin(cycle * MathF.Tau);
        Block(Signal, new(x + mark, 101.5f, -66), new(2, 1.5f, 1));
        Block(GaugeWater, new(-36.5f, 19, -53.5f), new(.62f, 6, .62f));
        Block(Biscuit, new(-36.5f, 16.12f, -53.5f), new(2.2f + mark * .2f, .33f, 1.24f));
    }

    private void Weave(CottagePlan plan, float cycle)
    {
        float x = 34.5f + plan.East / 2;
        float phase = (2 * cycle) % 1;
        float shed = MathF.Cos(MathF.Tau * (cycle - .24f));
        // Alternating heddles lift one half of the threads, then the batten
        // packs the last course when the shuttle is clear at either end.
        for (int side = -1; side <= 1; side += 2)
        {
            float y = 29.5f + side * 2 * shed;
            float z = -52.4f + side * .46f;
            Block(Elm, new(x, y, z), new(29, 1, 1));
            for (int i = -12; i <= 12; i += 4)
            {
                float u = x + i + side;
                Block(side == 1 ? Paper : Gauze, new(u, (y + 22) * .5f, z), new(.35f, y - 22, .4f));
            }
        }
        float beat = MathF.Pow(MathF.Abs(MathF.Cos(MathF.PI * phase)), 10);
        float shuttle = x - 11.5f + Traverse(cycle, .14f) * 23;
        Block(Elm, new(x, 22.5f + beat, -55.3f), new(30, .83f, 1.1f));
        Block(BrassEdge, new(shuttle, 24, -55), new(5.5f, 1.68f, 2.8f));
        Block(Lacquer, new(shuttle, 24, -56.38f), new(3, 1.16f, .7f));
        Block(Signal, new(shuttle, 24, -56.7f), new(1, .78f, .42f));
    }

    private void PourTea(float cycle)
    {
        float up = Ease((cycle - .12f) / .17f) - Ease((cycle - .68f) / .17f);
        float tilt = Ease((cycle - .29f) / .14f) - Ease((cycle - .54f) / .14f);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.66f * tilt);
        var basePoint = new Vector3(-41.8f + up, 18 + up * 6.3f, -50.2f - 3.15f * up);
        Place(CanalPieces.Pot, basePoint, turn, Vector3.One);
        Place(CanalPieces.Cup, new(-31, 15, -53.5f));
        Place(CanalPieces.Cup, new(-25, 15, -53.5f));
        var lip = basePoint + Vector3.Transform(new Vector3(7.9f, 5.8f, 0), turn);
        var cup = new Vector3(-31, 17.65f, -53.5f);
        // Both ends move down. The tail falls into the cup as the pot rises.
        var start = Vector3.Lerp(lip, cup, Ease((cycle - .54f) / .04f));
        var end = Vector3.Lerp(lip, cup, Ease((cycle - .395f) / .04f));
        var stream = start - end;
        Place(BlockMesh(Reed), (start + end) * .5f, stream.LengthSquared() > .0001f ? Swing(stream) : Quaternion.Identity,
            new(.38f, stream.Length() + .08f, .38f));
    }

    private static class CanalPieces
    {
        internal static readonly ShiftMesh Pot = MakePot(), Cup = MakeCup(), Measure = MakeMeasure();

        private static ShiftMesh MakeMeasure()
        {
            // A soft meniscus at both ends and a broken reflection along
            // the front edge keep the plugs of water distinct from the case.
            var mesh = new ShiftMesh(25, 18, 21, 12, 0, 10, .5f);
            for (int y = 0; y < 18; y++)
                for (int z = -9; z <= 9; z++)
                    for (int x = -11; x <= 11; x++)
                    {
                        int a = Math.Abs(x), b = Math.Abs(z), lip = Math.Min(y, 17 - y);
                        int cut = Math.Max(0, 3 - lip);
                        if (a + cut > 11 || b + cut > 9 || a + b + cut > 16) continue;
                        uint col = y <= 2 || b < 3 && y < 6 ? Boiler : GaugeWater;
                        if (y == 16 || y == 14 && x > 3 || x == -8 && y > 7 && y < 14) col = Biscuit;
                        if (y == 17 && x < 1 && z < 1) col = Paper;
                        mesh.Dot(x, y, z, col);
                    }
            return mesh;
        }

        private static ShiftMesh MakeCup()
        {
            var cup = new ShiftMesh(19, 12, 19, 9, 0, 9, .25f);
            for (int y = 0; y < 12; y++)
                for (int x = -9; x <= 9; x++)
                    for (int z = -9; z <= 9; z++)
                    {
                        int d = x * x + z * z, r = Math.Min(9, 4 + y / 2);
                        if (d <= r * r && (y < 10 || d >= (r - 1) * (r - 1)))
                            cup.Dot(x, y, z, y == 9 && d < 42 ? Reed : y is 3 or 8 ? Dye : Biscuit);
                    }
            return cup;
        }

        private static ShiftMesh MakePot()
        {
            var m = new ShiftMesh(64, 42, 36, 28, 0, 18, .25f);
            int y = 0;
            foreach (int radius in (int[])[10, 11, 12, 13, 14, 15, 15, 15, 15, 15, 14, 14, 13, 12, 11, 10, 11, 11, 10, 9, 8, 7, 4, 3, 4, 4])
            {
                for (int x = -radius; x <= radius; x++)
                    for (int z = -radius; z <= radius; z++)
                        if (x * x + z * z <= radius * radius) m.Dot(x, y, z, y switch { 1 or 16 or 17 => BrassEdge, >= 22 => Elm, _ => Boiler });
                y++;
            }
            for (int i = 0; i <= 20; i++)
            {
                int r = i < 5 ? 4 : 2;
                int h = 6 + (int)MathF.Round(17 * MathF.Pow(i / 20f, 1.4f));
                m.Fill(i + 11, h - r, -r, 2, r * 2 + 1, r * 2 + 1, i > 18 ? BrassEdge : Boiler);
            }
            for (int i = 0; i <= 38; i++)
            {
                float a = MathF.PI * i / 38;
                int x = (int)MathF.Round(17 * MathF.Cos(a)), h = 14 + (int)MathF.Round(23 * MathF.Sin(a));
                m.Fill(x - 1, h - 1, -1, 3, 3, 3, h > 29 ? Reed : Ink);
            }
            m.Fill(-18, 12, -2, 9, 5, 5, BrassEdge);
            m.Fill(10, 12, -2, 8, 5, 5, BrassEdge);
            return m;
        }
    }
}
