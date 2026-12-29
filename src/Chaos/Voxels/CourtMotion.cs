using System.Numerics;
using Chaos.Buildings;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

// The same cube parts are posed in the game and for the Studio turntable.
// Only ornaments move. The silhouette underneath belongs to the shell.
internal sealed partial class ShiftMotion
{
    private static class CourtPieces
    {
        internal static readonly ShiftMesh Meridian = Ring(40), Orbit = Ring(32),
            Star = CompassStar(), Pendant = Lamp(), Tongue = Fire(), Leaf = Folio();

        // A single illuminated leaf hinged at the spine of the open book.
        // Both faces carry a ruled margin, short ink lines and a painted
        // miniature. The marks are invented, without any sacred text.
        private static ShiftMesh Folio()
        {
            var m = new ShiftMesh(89, 2, 76, 44, 1, 0, .125f);
            for (int x = -44; x <= 44; x++)
            for (int z = 0; z < 76; z++)
            {
                int edge = Math.Min(44 - Math.Abs(x), Math.Min(z, 75 - z));
                uint slot = edge switch
                {
                    1 or 6 => Gilt, 2 or 3 or 4 => (x + z) % 9 == 0 ? Turquoise : Lapis,
                    8 => Garnet, _ => Pearl
                };
                if (edge >= 11)
                {
                    int row = (x + 44) / 7;
                    int gap = (z + row * 11) % 15;
                    int nib = (x + 44) % 7;
                    if (nib == 1 && z < 61 - row % 4 * 3 && gap < 12 ||
                        nib is 2 or 3 && z % 7 == row % 5 && gap < 10)
                        slot = row % 5 == 0 ? Garnet : Night;
                    if (x <= -6 && z >= 35)
                    {
                        int u = Math.Abs(x + 20), v = Math.Abs(z - 50);
                        int d = u + v;
                        slot = d switch
                        {
                            < 4 => Starlight, < 8 => Garnet, 8 or 13 => Gilt,
                            < 13 => Turquoise, _ => Lapis
                        };
                    }
                }
                m.Fill(x, -1, z, 1, 2, 1, slot);
            }
            return m;
        }

        private static ShiftMesh Ring(int radius)
        {
            int r = radius + 4;
            var mesh = new ShiftMesh(2 * r + 1, 2 * r + 1, 9, r, r, 4, .5f);
            for (int x = -r; x <= r; x++)
                for (int y = -r; y <= r; y++)
                {
                    float dist = MathF.Sqrt(x * x + y * y);
                    if (MathF.Abs(dist - radius) > 1.65f) continue;
                    mesh.Fill(x, y, -1, 1, 1, 3, dist > radius + 1 ? OchreTile : Gilt);
                }
            for (int i = 0; i < 24; i++)
            {
                float a = i * MathF.Tau / 24;
                int x = (int)MathF.Round(radius * MathF.Cos(a)), y = (int)MathF.Round(radius * MathF.Sin(a));
                if (i % 3 == 0)
                {
                    mesh.Fill(x - 3, y - 3, -2, 7, 7, 5, Gilt);
                    mesh.Fill(x - 1, y - 1, -3, 3, 3, 7, i % 6 == 0 ? Starlight : Peacock);
                }
                else mesh.Fill(x - 1, y - 1, -2, 3, 3, 5, OchreTile);
            }
            return mesh;
        }

        private static ShiftMesh CompassStar()
        {
            var mesh = new ShiftMesh(29, 29, 29, 14, 14, 14, .5f);
            for (int z = -13; z <= 13; z++)
                for (int y = -13; y <= 13; y++)
                    for (int x = -13; x <= 13; x++)
                    {
                        int sum = Math.Abs(x) + Math.Abs(y) + Math.Abs(z);
                        int axis = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
                        if (axis + 3 * (sum - axis) <= 13 || sum <= 7)
                            mesh.Dot(x, y, z, sum < 6 || sum > 10 ? Starlight : Gilt);
                    }
            for (int i = -8; i <= 8; i++)
            {
                mesh.Dot(i, i, 0, Gilt);
                mesh.Dot(-i, i, 0, Gilt);
            }
            return mesh;
        }

        private static ShiftMesh Lamp()
        {
            var mesh = new ShiftMesh(11, 21, 11, 5, 19, 5, .5f);
            for (int h = 0; h <= 19; h++)
            {
                int r = h switch { < 3 => 1, < 6 => h - 1, < 14 => 4, < 17 => 17 - h, _ => 1 };
                for (int x = -r; x <= r; x++)
                    for (int z = -r; z <= r; z++)
                    {
                        if (Math.Abs(x) + Math.Abs(z) > r + 1) continue;
                        uint colour = h is < 6 or >= 14 || x == 0 || z == 0 ? Gilt : h == 9 ? Starlight : HoneyGlass;
                        mesh.Dot(x, -h, z, colour);
                    }
            }
            return mesh;
        }

        // A bent, tapered column with a hotter core. Several smaller lobes
        // turn and rise at different speeds inside the open arch.
        private static ShiftMesh Fire()
        {
            var mesh = new ShiftMesh(35, 49, 29, 17, 0, 14, .5f);
            for (int y = 0; y < 48; y++)
            {
                float t = y / 48f;
                int cx = (int)MathF.Round(6 * t * MathF.Sin(t * 8));
                float r = 1 + Math.Min(12 * MathF.Sqrt(t * 5), 15 * (1 - t));
                for (int z = -13; z <= 13; z++)
                    for (int x = -13; x <= 13; x++)
                    {
                        if (x * x + z * z > r * r) continue;
                        mesh.Dot(cx + x, y, z, y < 9 || x * x + z * z < r * r * .42f ? Starlight : Flame);
                    }
            }
            return mesh;
        }
    }

    private static Vector3 Terrace(CottagePlan plan) => new(-.5f + plan.East / 2, 0, .5f + plan.Rear / 2);

    // Link each enchantment to its own architectural cell. All its pieces
    // disappear together when the lectern, lamp foot or dial is broken.
    private void SupportedFrom(int first, Vector3 support)
    {
        for (int i = first; i < parts.Count; i++)
            parts[i] = parts[i] with { Support = support + shift };
    }

    private void Orrery(CottagePlan plan, float t)
    {
        var centre = Terrace(plan) + new Vector3(0, 232, 0);
        var meridian = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .32f * MathF.Sin(t));
        var orbit = meridian * Quaternion.CreateFromYawPitchRoll(t, .47f, .75f);
        Place(CourtPieces.Meridian, centre, meridian, Vector3.One);
        Place(CourtPieces.Orbit, centre, orbit, Vector3.One);
        Place(CourtPieces.Orbit, centre, orbit * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.28f), new Vector3(.74f));
        Place(CourtPieces.Star, centre, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -t), new Vector3(1.12f));
        foreach (int s in (ReadOnlySpan<int>)[-1, 1])
        {
            Vector3 satellite = new(16 * MathF.Cos(3 * t), 16 * MathF.Sin(3 * t), 0);
            Place(CourtPieces.Star, centre + s * Vector3.Transform(satellite, orbit), orbit, new Vector3(.42f));
        }

        if (plan.RoomLayout != "astrolabe") return;
        int first = parts.Count;
        // The smaller armillary hangs a hand above the divided brass dial.
        var pivot = new Vector3(3.5f, 32 + .7f * MathF.Sin(2 * t), 29.5f);
        var tilt = Quaternion.CreateFromYawPitchRoll(t, .61f, .24f);
        Place(CourtPieces.Meridian, pivot, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .27f), new(.60f));
        Place(CourtPieces.Orbit, pivot, tilt, new(.60f));
        Place(CourtPieces.Orbit, pivot, tilt * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.44f), new(.44f));
        Place(CourtPieces.Star, pivot, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -2 * t), new(.76f));
        var planet = Vector3.Transform(new Vector3(9.6f * MathF.Cos(3 * t), 9.6f * MathF.Sin(3 * t), 0), tilt);
        Place(CourtPieces.Star, pivot + planet, tilt, new(.27f));
        SupportedFrom(first, new(3, 15, 29));
    }

    private void WindLamps(CottagePlan plan, float t)
    {
        for (int i = -2; i <= 2; i++)
        {
            var anchor = Terrace(plan) + new Vector3(31 + 8 * i, 103, -23);
            float length = 21 - 5 * Math.Abs(i);
            float angle = .17f * MathF.Sin(2 * t + .31f * i) + .045f * MathF.Sin(3 * t);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
            var drop = Vector3.Transform(-Vector3.UnitY * length, turn);
            Place(BlockMesh(Gilt), anchor + drop * .5f, turn, new(.65f, length, .65f));
            Place(CourtPieces.Pendant, anchor + drop, turn, Vector3.One);
        }

        if (plan.RoomLayout != "lodge") return;
        int first = parts.Count;
        // As the sound returns, the page lifts out of the stack, holds
        // upright, then settles on the other reading slope.
        var spine = new Vector3(43.5f, 15.85f, .5f);
        foreach (float roll in (ReadOnlySpan<float>)[-.31f, .31f - MathF.PI])
            Place(CourtPieces.Leaf, spine, Quaternion.CreateFromAxisAngle(Vector3.UnitX, roll), Vector3.One);
        float lift = .5f - .5f * MathF.Cos(t);
        float sweep = .5f + .5f * MathF.Tanh(1.85f * MathF.Cos(t)) / MathF.Tanh(1.85f);
        var leaf = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -.31f - (MathF.PI - .62f) * sweep);
        Place(CourtPieces.Leaf, spine + Vector3.UnitY * .68f, leaf, Vector3.One);
        for (int i = 0; i < 3; i++)
        {
            float a = t + i * MathF.Tau / 3;
            float r = 10 + 2 * lift;
            Place(CourtPieces.Star, new(43.5f + 6 * MathF.Cos(a), 25 + 3 * MathF.Cos(2 * a), r * MathF.Sin(a)),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, a), new(.19f));
        }
        SupportedFrom(first, new(43, 14, 0));
    }

    private void FloatingFire(CottagePlan plan, float t)
    {
        if (plan.RoomLayout == "ember")
        {
            int first = parts.Count;
            // The smaller lights follow the same rising and falling
            // course around the suspended flame.
            var centre = new Vector3(-12.5f, 21 + MathF.Sin(t), 30.5f);
            Place(CourtPieces.Tongue, centre, Quaternion.CreateFromAxisAngle(Vector3.UnitY, t),
                new(.54f, .65f + .06f * MathF.Sin(4 * t), .54f));
            for (int k = 0; k < 6; k++)
            {
                float a = t + k * MathF.Tau / 6;
                float y = 7 + MathF.Sin(a * 2) * 4;
                Place(CourtPieces.Tongue, centre + new Vector3(9 * MathF.Cos(a), y, 9 * MathF.Sin(a)),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, -a), new(.16f, .21f, .16f));
            }
            SupportedFrom(first, new(-13, 13, 30));
            for (int j = 0; j < 3; j++)
            {
                var wick = new Vector3(56.5f, 25.2f + .65f * MathF.Sin(t + j * 1.3f), 20.5f + j * 11);
                Place(CourtPieces.Tongue, wick, Quaternion.CreateFromAxisAngle(Vector3.UnitY, t + j),
                    new(.20f, .22f + .05f * MathF.Cos(3 * t + j), .20f));
                SupportedFrom(parts.Count - 1, new(56, 14, 20 + j * 11));
            }
        }
        var hearth = Terrace(plan) + new Vector3(0, 92 + 1.35f * MathF.Sin(t), 0);
        Place(CourtPieces.Tongue, hearth, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2 * t),
            new(1, 1.08f + .12f * MathF.Sin(5 * t), 1));
        for (int i = 0; i < 5; i++)
        {
            float a = t + MathF.Tau * i / 5;
            float height = .55f + .15f * MathF.Cos(4 * t + i * 3);
            Place(CourtPieces.Tongue, hearth + new Vector3(4 * MathF.Cos(a), 2, 4 * MathF.Sin(a)),
                Quaternion.CreateFromYawPitchRoll(-a, 0, .23f), new(.58f, height, .58f));
        }
        for (int i = 0; i < 9; i++)
        {
            float a = 2 * t + 2.4f * i;
            float u = (2 * t / MathF.Tau + i / 9f) % 1;
            float r = 1.55f * MathF.Sin(MathF.PI * u) + .05f;
            Block(Starlight, hearth + new Vector3(10 * MathF.Cos(a), 3 + u * 24, 10 * MathF.Sin(a)), new(r, 1.55f * r, r));
        }
    }
}
