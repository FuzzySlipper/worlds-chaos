using System.Numerics;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.World;

/// <summary>Each crate moves as one cuboid. Slats, iron straps and the
/// merchant's paint mark stay put on every side as it tumbles.</summary>
internal static class WharfCase
{
    internal static readonly Vector3 Half = new(.294f, .24f, .235f);
    private readonly record struct Part(Box Box, Quaternion Turn);
    private static readonly Part[][] Cases = [Build(0xA23223), Build(0x365951), Build(0x936125), Build(0x24516A)];

    internal static void Draw(BoxWorld boxes, ref ulong id, Transform pose, int index)
    {
        foreach (var part in Cases[index])
        {
            var box = part.Box;
            var centre = pose.Translation + Vector3.Transform(box.Centre, pose.Rotation);
            boxes.Draw(id++, box with { Centre = centre }, pose.Rotation * part.Turn);
        }
    }

    private static Part[] Build(uint paint)
    {
        List<Part> parts = [];
        Quaternion face = Quaternion.Identity;
        void Board(Vector3 centre, Vector3 size, uint tint, float tilt = 0)
        {
            var box = new Box(Vector3.Transform(centre, face), size, ChaosVoxelPalette.Opaque(tint));
            parts.Add(new(box, face * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt)));
        }

        Board(default, new(.547f, .449f, .427f), 0x492B1A);
        uint[] oak = [0x90512F, 0xA86737, 0xA9653B, 0x8C502E, 0x9D5C34];
        for (int side = 0; side < 4; side++)
        {
            face = Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * MathF.PI / 2);
            bool end = side % 2 != 0;
            float width = end ? Half.Z : Half.X;
            float z = end ? Half.X : Half.Z;
            float span = (width - .036f) * 2;
            int planks = end ? 4 : 5;
            for (int i = 0; i < planks; i++)
                Board(new(span * ((i + .5f) / planks - .5f), 0, z - .024f),
                    new(span / planks - .004f, .43f, .015f), oak[(i + side) % oak.Length]);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = sign * (width - .035f);
                Board(new(0, sign * .209f, z - .018f), new(2 * width - .01f, .061f, .032f), 0xC28C53);
                Board(new(x, 0, z - .014f), new(.056f, .361f, .024f), 0xAE7444);
                Board(new(x, 0, z - .004f), new(.032f, .477f, .008f), 0x3B3636);
                Board(new(x, .187f, z), new(.012f, .012f, .006f), 0xCDAB72);
                Board(new(x, -.187f, z), new(.012f, .012f, .006f), 0xA27F50);
            }
            if (!end)
            {
                Board(new(0, 0, z - .011f), new(.549f, .063f, .016f), 0xC2864C, .599f);
                Board(new(0, 0, z - .002f), new(.114f, .114f, .006f), paint, MathF.PI / 4);
                Board(new(0, 0, z + .002f), new(.046f, .046f, .004f), 0xE7C48E, MathF.PI / 4);
            }
            else
            {
                Board(new(0, -.061f, z - .01f), new(.343f, .041f, .015f), paint);
                Board(new(0, .075f, z - .014f), new(.195f, .057f, .018f), 0x422814);
                Board(new(0, .103f, z - .006f), new(.23f, .035f, .016f), 0xC4884A);
            }
        }
        for (int sign = -1; sign <= 1; sign += 2)
        {
            face = Quaternion.CreateFromAxisAngle(Vector3.UnitX, sign * MathF.PI / 2);
            for (int i = 0; i < 4; i++)
                Board(new(0, (i - 1.5f) * .103f, .23f), new(.552f, .098f, .016f), oak[i]);
            Board(new(0, 0, .238f), new(.074f, .41f, .004f), paint);
            for (int end = -1; end <= 1; end += 2)
                Board(new(.259f * end, 0, .238f), new(.032f, .47f, .004f), 0x3B3636);
        }
        return parts.ToArray();
    }
}
