using System.Numerics;
using static Chaos.Voxels.ChaosCottageSlot;

namespace Chaos.Voxels;

internal sealed partial class ShiftMotion
{
    // One hull and two instances of the same wheel. The reference point
    // is the ship's waterline, with the bow along local positive X.
    private static class Packet
    {
        internal static readonly ShiftMesh Hull = BuildHull(), Paddle = BuildPaddle();
        private static ShiftMesh BuildHull()
        {
            var m = new ShiftMesh(251, 134, 83, 125, 20, 41, 1);
            // Sheer lifts the bow above the saloon deck. Narrow the whole
            // underwater section towards the keel.
            for (int x = -115; x <= 119; x++)
            {
                float tip = Math.Clamp((x - 64) / 56f, 0, 1);
                float stern = Math.Clamp((-77 - x) / 42f, 0, 1);
                int beam = 33 - (int)(tip * tip * 31 + stern * stern * 17);
                int top = 20 + (int)(tip * tip * 9 + stern * stern * 5);
                for (int y = -14; y <= top; y++)
                {
                    int b = beam - (int)(Math.Max(0, 16 - y) * (.19f + .24f * tip));
                    if (b < 1) continue;
                    uint tint = y < 2 ? Cinder : y == top ? Jetty : y == top - 1 ? Locket : y == top - 5 ? Lace : Bilge;
                    m.Fill(x, y, -b, 1, 1, b * 2 + 1, tint);
                    if (y == 10 && Math.Abs(x) % 10 < 3 && Math.Abs(x) < 88)
                        foreach (int side in (int[])[-1, 1])
                            m.Fill(x, y, side * b - 1, 1, 3, 3, Locket);
                }
            }
            m.Fill(-84, 20, -25, 156, 26, 51, Pile);
            // Transverse fenders on the long straight run of the hull.
            for (int x = -62; x <= 62; x += 21)
                for (int s = -1; s <= 1; s += 2)
                {
                    m.Fill(x, 2, s * 31 - 2, 3, 16, 5, Pile);
                    m.Fill(x - 1, 16, s * 31 - 2, 5, 2, 5, Locket);
                }
            m.Fill(-86, 21, -26, 160, 4, 53, Lace);
            for (int s = -1; s <= 1; s += 2)
            {
                int z = s * 25;
                for (int i = 0; i < 16; i++)
                {
                    int x = i * 9 - 79;
                    m.Fill(x, 28, z - 1, 7, 13, 3, Lace);
                    m.Fill(x + 1, 29, z - 2, 5, 10, 5, i % 5 == 0 ? LanternPane : SeaGlass);
                    m.Fill(x + 1, 36, z - 3, 5, 1, 7, Pile);
                }
                for (int x = -97; x < 94; x += 7)
                {
                    int edge = Math.Abs(x) > 85 ? 26 : 31;
                    m.Fill(x, 20, s * edge, 1, 14, 1, Bilge);
                }
                m.Fill(-85, 33, s * 31, 168, 2, 1, Bilge);
                m.Fill(-85, 28, s * 31, 168, 1, 1, Bilge);
                m.Fill(-84, 34, s * 31, 168, 1, 1, Jetty);
                m.Fill(-5, 7, s * 30 - 2, 10, 9, 5, Pile);
            }
            m.Fill(-89, 43, -31, 167, 4, 63, BottleTin);
            m.Fill(-88, 46, -30, 165, 2, 61, Salt);
            // Raised pilot house, speaking tube and the glazed bridge.
            m.Fill(29, 48, -19, 35, 20, 39, OxbloodBoard);
            for (int i = 0; i < 4; i++)
            {
                for (int s = -1; s <= 1; s += 2)
                    m.Fill(31 + i * 8, 54, s * 19 - 1, 6, 11, 3, i == 2 ? LanternPane : SeaGlass);
                m.Fill(64, 54, i * 9 - 17, 1, 11, 7, SeaGlass);
            }
            m.Fill(25, 67, -22, 43, 3, 45, Bilge);
            m.Fill(24, 70, -23, 45, 1, 47, Lace);
            m.Fill(53, 71, -6, 2, 10, 2, Locket);
            m.Fill(53, 78, -7, 8, 3, 4, Locket);
            // The company owns the yellow band. Keep the lip, jacket
            // and the dark bore visible from the upper row of houses.
            for (int y = 47; y < 97; y++)
                for (int x = -11; x <= 11; x++)
                    for (int z = -11; z <= 11; z++)
                    {
                        int r = x * x + z * z;
                        if (r < (y > 89 ? 67 : 0) || r > (y >= 93 ? 121 : 90)) continue;
                        uint tone = y is >= 58 and <= 84 ? Butter : y is 86 or 87 ? Ensign : y is 56 or 57 ? Locket : Bilge;
                        m.Dot(-13 + x - (y - 47) / 7, y, z, tone);
                    }
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int x = sign < 0 ? -91 : 88;
                m.Fill(x - 1, 18, -1, 3, 79, 3, Pile);
                m.Fill(x - 1, 93, -1, 3, 5, 3, Locket);
                m.Fill(x - 10, 81, -1, 21, 2, 3, Pile);
                for (int s = -1; s <= 1; s += 2)
                    for (int j = 0; j < 68; j++)
                    {
                        int v = s * (int)(20 * j / 68f);
                        m.Dot(x + sign * j / 3, 90 - j, v, Bilge);
                        m.Dot(x - sign * j / 3, 90 - j, v, Bilge);
                    }
            }
            for (int j = 0; j < 32; j++)
            {
                int z = (int)(MathF.Sin(j * .31f) * 2);
                int y = 93 - j / 8;
                m.Fill(-92 - j, y - 11, z, 1, 11, 1, j is 6 or 7 ? Lace : Ensign);
            }
            return m;
        }

        private static ShiftMesh BuildPaddle()
        {
            var m = new ShiftMesh(95, 95, 21, 47, 47, 10, .5f);
            for (int x = -46; x <= 46; x++)
                for (int y = -46; y <= 46; y++)
                {
                    float r = MathF.Sqrt(x * x + y * y);
                    float spoke = MathF.Abs(MathF.Sin(7 * MathF.Atan2(y, x)) * r);
                    if (r > 46) continue;
                    if (r < 10) m.Fill(x, y, -10, 1, 1, 21, r < 5 ? Locket : Bilge);
                    else if (r is >= 38 and <= 42 || r is >= 25 and <= 27)
                        m.Fill(x, y, -8, 1, 1, 17, r > 40 ? Locket : OxbloodBoard);
                    else if (spoke < 9)
                        m.Fill(x, y, -6, 1, 1, 13, r > 37 ? Bilge : Jetty);
                    if (spoke < 5 && r > 9 && r < 40)
                    {
                        m.Dot(x, y, -8, Locket);
                        m.Dot(x, y, 8, Locket);
                    }
                }
            return m;
        }
    }

    internal Vector3? Funnel { get; private set; }

    private void Ferry(double seconds)
    {
        float phase = (float)(seconds % 30 * Math.Tau / 30);
        float run = 119 * (1 - MathF.Cos(phase));
        var pos = new Vector3(203 + run, PorteLanding.Sea + .7f * MathF.Sin(phase * 7), -331);
        var rock = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .017f * MathF.Sin(phase * 9));
        Place(Packet.Hull, pos, rock, Vector3.One);
        Funnel = pos + Vector3.Transform(new Vector3(-20, 97, 0), rock);
        var rot = rock * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -run / 20f);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 hub = pos + Vector3.Transform(new Vector3(0, 11, 37 * s), rock);
            Place(Packet.Paddle, hub, rot, Vector3.One);
            for (int j = 0; j < 11; j++)
            {
                float ripple = phase * 14 + j * 1.7f;
                var splash = pos + new Vector3((j - 5) * 4, -1.2f + MathF.Sin(ripple) * 1.6f, s * (40 + 2 * MathF.Cos(ripple)));
                Block(Foam, splash, new(5, 3, 4));
            }
        }
    }

    private void CustomsSilk(Chaos.Buildings.CottagePlan p, float phase)
    {
        // Two vertical lengths of crimson cloth, each fastened under
        // the gallery. Only the lower half lifts clear of the masonry.
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 pin = new(p.DeskX - 1 + s * 32, 160, p.DeskZ - 14);
            for (int j = 0; j < 11; j++)
            {
                float wave = .14f * MathF.Sin(phase * 2 - .57f * j + s);
                var rot = Quaternion.CreateFromYawPitchRoll(.1f * MathF.Sin(j * .5f + phase), wave, .04f + j * .011f + wave);
                Vector3 d = Vector3.Transform(new Vector3(0, -4, 0), rot);
                Place(BlockMesh(j is 1 or 9 ? Locket : Ensign), pin + d * .5f, rot, new(14, 4.85f, 1.4f));
                // Repeat the brass lozenge from the customs pediment.
                if (j is >= 3 and <= 5)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float y = (j - 4) * 4 + (k - 1) * 1.4f;
                        float width = 11 - 1.65f * MathF.Abs(y);
                        var stripe = Vector3.Transform(new Vector3(0, (1 - k) * 1.4f, -1), rot);
                        Place(BlockMesh(Locket), pin + d * .5f + stripe, rot, new(width, 1.6f, 1));
                    }
                }
                pin += d;
            }
        }
    }

    private void PacketSignal(Chaos.Buildings.CottagePlan p, float phase)
    {
        Vector3 tip = new(p.DeskX - 2, 118, p.DeskZ);
        for (int j = 0; j < 9; j++)
        {
            var rot = Quaternion.CreateFromYawPitchRoll(.46f * MathF.Sin(phase * 2 - j * .64f), 0, .17f * MathF.Cos(phase * 2 - j * .62f));
            var d = Vector3.Transform(new Vector3(-5, 0, 0), rot);
            Place(BlockMesh(j is 1 or 3 ? Lace : Ensign), tip + d * .5f, rot, new(5.6f, 13 - j * .7f, 1.3f));
            tip += d;
        }
        // The station board hangs clear of the ticket window.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .13f * MathF.Sin(phase * 3));
        Vector3 pin = new(-1, 41, -72);
        Place(BlockMesh(Bilge), pin + Vector3.Transform(new Vector3(0, -6, 0), turn), turn, new(19, 12, 2));
        Place(BlockMesh(Locket), pin + Vector3.Transform(new Vector3(0, -6, -1), turn), turn, new(16, 9, 2));
        Place(BlockMesh(BottleTin), pin + Vector3.Transform(new Vector3(0, -6, -2), turn), turn, new(14, 7, 1));
        for (int i = -1; i <= 1; i++)
            Place(BlockMesh(Lace), pin + Vector3.Transform(new Vector3(i * 4, -6, -3), turn), turn, new(2, 4, 1));
    }
}
