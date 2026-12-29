using System.Numerics;
using Chaos.Buildings;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // Coordinates in the right half of the room sheet, woven by
    // scripts/atelier/caravan-loom.mjs. Each dye lot has a story cloth,
    // a rug, a fringed border and two smaller pieces of embroidery.
    private static void WindRoadCloth(CottagePlan plan,
        Action<(int X, int Y, int W, int H), Vector3, Vector3, Vector3, Vector3?> print)
    {
        int lot = plan.RoomLayout switch { "council" => 0, "silkyard" => 1, "wheelwright" => 2, _ => 3 };
        int rear = plan.Rear, centre = plan.DeskX - 1;
        void Rug(int colour, int x, int z, int w, int d)
        {
            if (!plan.Household.Rug) return;
            var tile = (512 + colour % 2 * 256, 176 + colour / 2 * 124, 256, 124);
            if (d > w) print(tile, new(x, 2.04f, z + d), new(0, 0, -d), new(w, 0, 0), null);
            else print(tile, new(x + w, 2.04f, z + d), new(-w, 0, 0), new(0, 0, -d), null);
        }

        void Pad(int pattern, int x, int z, int y, int w, int d)
        {
            print((512 + pattern * 64, 472, 64, 40), new(x + w, y + .05f, z + d),
                new(-w, 0, 0), new(0, 0, -d), null);
        }

        // Use the same warp around each bend, with a real fold in depth.
        // Leave a little slack below the pole. A dark return between the
        // broad faces shows when passing the piece at an angle.
        void Hanging(int colour, Vector3 from, Vector3 span, float height)
        {
            Vector3 normal = Vector3.Normalize(Vector3.Cross(-Vector3.UnitY, span));
            Vector3 Point(int i) => from + span * (i / 8f)
                + normal * (i % 4 == 1 ? .72f : i % 4 == 2 ? .46f : 0)
                - Vector3.UnitY * (1 - MathF.Abs(i - 4) * .25f);
            for (int i = 0; i < 8; i++)
                print((512 + 128 * colour + 16 * i, 0, 16, 176), Point(i), Point(i + 1) - Point(i),
                    new(0, -height, 0), null);
        }

        int top = lot == 0 ? 46 : 38;
        Hanging(lot, new(centre + 18, top, 29.85f + rear), new(-24, 0, 0), lot == 0 ? 33 : 26);
        // The corners of the cover tuck over the edge of the sleeping ledges.
        for (int n = 0; n < 2; n++)
        {
            float y = n == 0 ? 12 : 28;
            int offset = (lot + n) % 4;
            print((512 + 128 * offset, 424, 128, 30), new(-11, y + .04f, 34 + rear),
                new(-19, 0, 0), new(0, 0, -8), null);
            print((512 + 128 * offset, 440, 128, 32), new(-11, y, 25.9f + rear),
                new(-19, 0, 0), new(0, -4.5f, -.35f), null);
        }

        // Two lengths tied at the centre of the span under the roof ring.
        float height = lot == 0 ? 51 : 46;
        for (int i = 0; i < 2; i++)
            print((512 + lot * 128, 424, 128, 48),
                new(centre + 21 - i * 21, height - i * 2, plan.DeskZ - .4f),
                new(-21, i == 0 ? -2 : 2, 0), new(0, -9, -.5f), null);

        if (plan.Household.Curtains)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                // A shallow belly between the ties. Keep the woven pattern
                // continuous as the band turns over the top of the post.
                int x = centre + side * 21;
                Vector3 Point(int i) => new(x + side * i * 7, height - i - (i == 2 ? 2 : 0),
                    plan.DeskZ - 1.2f - MathF.Sin(i * MathF.PI / 4) * 2);
                for (int i = 0; i < 4; i++)
                    print((512 + lot * 128 + i * 32, 424, 32, 48), Point(i), Point(i+1) - Point(i),
                        new(0, -9, .45f), -Vector3.UnitZ);
            }
        }

        switch (plan.RoomLayout)
        {
            case "council":
                Rug(0, -32, -5, 66, 38);
                // Two long bands descend from the crown with a little
                // slack between the lantern ring and the lower beams.
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 Tie(int j) => new(centre + side * (11 + j * 4), 73 - j * 3.75f - 4 * MathF.Sin(j * MathF.PI / 4), plan.DeskZ + 23 - j * 1.5f);
                    for (int j = 0; j < 4; j++)
                        print((640 + j * 32, 424, 32, 48), Tie(j), Tie(j+1) - Tie(j), new(0, -8, -5), -Vector3.UnitY);
                }
                Rug(2, -13, -32, 26, 26);
                print((512, 176, 256, 124), new(47.85f, 36, -13), new(0, 0, 34), new(-.3f, -17, 0), null);
                print((264, 0, 240, 133), new(13, 11.05f, 20), new(-19, 0, -.8f), new(.45f, 0, -10), null);
                for (int i = 0; i < 3; i++)
                {
                    Pad(i % 2, -4 + 12 * i, 25 + rear, 11, 10, 8);
                    Pad(2 + i, 36, -11 + i * 11, 13, 8, 9);
                }
                break;
            case "silkyard":
                Rug(1, -13, -29, 29, 60);
                for (int j = 0; j < 3; j++)
                    Hanging((j + 2) % 4, new(40.9f, 38, -13 + j * 12), new(0, 0, 12), 20 - j);
                // A contrasting length off the bolt falls towards the customer.
                print((512, 424, 128, 35), new(43, 14.05f, 5), new(0, 0, -14), new(-13, 0, 0), Vector3.UnitY);
                print((512, 424, 128, 48), new(29.95f, 14, -9), new(0, 0, 14), new(-1, -11, 0), null);
                Pad(2, 31, 10, 22, 11, 11);
                for (int i = 0; i < 2; i++) Pad(i == 0 ? 5 : 7, -5 + i * 14, 26 + rear, 11, 12, 8);
                break;
            case "wheelwright":
                Rug(2, -16, -30, 24, 57);
                Pad(4, -6, 25 + rear, 11, 13, 8);
                print((768, 424, 128, 48), new(15, 12.9f, -6.95f), new(24, 0, 0), new(0, -7, .5f), null);
                break;
            case "sailmill":
                Rug(3, -15, -21, 21, 47);
                print((896, 424, 128, 48), new(19, 30.8f, 14), new(0, 0, 19), new(-.1f, -5, 0), null);
                Pad(6, -5, 25 + rear, 11, 12, 8);
                print((896, 424, 128, 48), new(14, 12.9f, -6.95f), new(24, 0, 0), new(0, -7, .4f), null);
                break;
        }
    }
}
