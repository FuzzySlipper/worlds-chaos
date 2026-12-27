using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    private VegetationField? ivyField;
    internal bool IvyPlanted { get; private set; }

    private void BuildClimbingIvy(CubeCanvas walls)
    {
        Material? material = GardenCutout("ivy", 32, bend: 0, glareReduction: .64f);
        if (material is null) return;
        var mesh = Keep(engine.Graphics.CreateMeshResource(IvyMesh(walls, material)));
        Appearance look = Keep(engine.Graphics.CreateMeshAppearance(mesh));
        // One fixed planting in the cottage session. The field follows the
        // house through origin shifts and both the country and party views.
        ivyField = Keep(engine.Vegetation.Create(new(session, 128, 1, VegetationFocus.At(WorldX, FloorY, WorldZ))));
        engine.Vegetation.SetLayer(new VegetationLayerRequest(ivyField, 0, look, default(OptionalMaterial), 0, 72)
        {
            CastsShadows = true, Fade = 0,
        });
    }

    // The Engine requests the fixed focus's tiles on the next update.
    internal void PlantIvy()
    {
        if (IvyPlanted || ivyField is not { } field) return;
        var tiles = engine.Vegetation.ReadRequests(new(field, 16)).Span;
        if (tiles.Length == 0) return;
        int side = tiles[0].HeightSide;
        float[] heights = new float[side * side];
        foreach (var tile in tiles)
        {
            double x = WorldX - tile.OriginX, z = WorldZ - tile.OriginZ;
            double size = tile.TileCells * tile.CellSize;
            VegetationRecord[] records = x >= 0 && x < size && z >= 0 && z < size
                ? [new(0, new((float)x, (float)FloorY, (float)z), 0, 1)] : [];
            var receipt = engine.Vegetation.CommitTile(new(field, tile.X, tile.Z, tile.Revision, heights, default, default, records));
            if (records.Length > 0) IvyPlanted = receipt.Accepted;
        }
    }

    private enum Wall { Front, Tower, Rear, Gable }

    private MeshResourceCreateRequest IvyMesh(CubeCanvas walls, Material material)
    {
        List<Vector3> positions = [], normals = [];
        List<Vector2> uv = [];
        List<Color> colours = [];
        List<uint> indices = [];

        // Each run is drawn on the masonry in cottage cubes (across, up).
        // Turn around the quoin and send one feeler under the window box.
        Run(Wall.Front, 313, 1, (-55, GroundLocalY(-55, -44) - 1), (-56, 3), (-53, 8),
            (-55, 15), (-55, 21), (-56, 25), (-54, 31), (-51, 34), (-45, 35), (-43, 37));
        Run(Wall.Front, 319, .82f, (-53, 8), (-49, 10), (-44, 9), (-40, 6));
        Run(Wall.Front, 320, .92f, (-56, 3), (-52, 4), (-50, 6), (-46, 4), (-45, 2));
        Run(Wall.Front, 321, .8f, (-55, 15), (-52, 18), (-51, 19));
        Run(Wall.Front, 323, .68f, (-54, 31), (-51, 30), (-50, 26));
        Run(Wall.Front, 325, 1, (-55, 21), (-56.95f, 22));
        Run(Wall.Gable, 331, .95f, (-42.95f, 22), (-39, 24), (-37, 29), (-33, 32), (-30, 31));
        Run(Wall.Gable, 333, .8f, (-39, 24), (-36, 26), (-31, 24));

        // Leave the lancet open. Split at the sill and follow one side of the arch.
        Run(Wall.Tower, 307, 1.24f, (41, GroundLocalY(41, -56) - 1), (40, 1), (44, 6), (44, 12),
            (46, 16), (43, 23), (44, 30), (47, 35), (46, 39), (49, 43), (49, 49), (53, 54));
        Run(Wall.Tower, 327, 1.04f, (40, 1), (36, 4), (35, 8), (31, 9));
        Run(Wall.Tower, 337, 1, (44, 12), (49, 12), (52, 10), (57, 10));
        Run(Wall.Tower, 338, 1.12f, (40, 1), (45, 2), (48, 5), (48, 10), (52, 12));
        Run(Wall.Tower, 341, .98f, (44, 6), (41, 11), (37, 13), (36, 18));
        Run(Wall.Tower, 347, 1.1f, (43, 23), (39, 26), (37, 31), (34, 32));
        Run(Wall.Tower, 348, 1, (44, 30), (41, 32), (43, 36), (42, 41));
        Run(Wall.Tower, 349, .84f, (47, 35), (50, 37), (55, 37));
        Run(Wall.Tower, 311, 1.09f, (71, GroundLocalY(71, -54) - 1), (67, 3), (66, 9),
            (68, 14), (65, 18), (63, 21));
        Run(Wall.Tower, 350, 1, (67, 3), (70, 7), (74, 8), (76, 6));
        Run(Wall.Tower, 351, .94f, (66, 9), (63, 10), (60, 7), (55, 6));
        Run(Wall.Tower, 353, 1, (68, 14), (71, 17), (72, 21), (75, 23));

        Run(Wall.Rear, 317, 1.12f, (49, GroundLocalY(49, 44) - 1), (47, 4), (50, 10),
            (47, 16), (47, 21), (43, 25), (42, 32), (38, 35), (31, 34), (28, 31));
        Run(Wall.Rear, 357, 1, (47, 4), (43, 1), (38, 2), (35, 5));
        Run(Wall.Rear, 359, .85f, (47, 16), (42, 18), (40, 23), (36, 24));
        Run(Wall.Rear, 365, 1.1f, (47, 4), (44, 8), (38, 10), (33, 8), (31, 5));
        Run(Wall.Rear, 366, .98f, (44, 8), (41, 12), (35, 12));
        Run(Wall.Rear, 367, .82f, (43, 25), (49, 29), (50, 35));

        return new MeshResourceCreateRequest(
            positions.ToArray(), normals.ToArray(), uv.ToArray(), colours.ToArray(),
            indices.ToArray(), new MeshGroup[] { new(0, 0, (uint)indices.Count) }, new MeshMaterialBinding[] { new(0, material) });

        // Let the stem rise a little before a proud block. Joining only the
        // nearest faces would run a diagonal stem through the corner of a stone.
        Vector3 Surface(Wall wall, Vector2 p)
        {
            int u = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
            int outward = wall == Wall.Rear ? 1 : -1;
            int limit = wall switch { Wall.Tower => 66, Wall.Gable => 60, _ => 49 };
            float depth = 0;
            for (int v = y - 1; v <= y + 1; v++)
            for (int h = u - 1; h <= u + 1; h++)
            {
                int d = limit;
                while (d > 35 && (wall == Wall.Gable ? walls.Get(-d, v, h) : walls.Get(h, v, outward * d)) == 0) d--;
                float gap = Vector2.Distance(p, Vector2.Clamp(p, new(h, v), new(h + 1, v + 1)));
                depth = MathF.Max(depth, d - 1.6f * gap);
            }
            float face = outward > 0 ? depth + 1.18f : -depth - .18f;
            return wall == Wall.Gable ? new(face, p.Y, p.X) : new(p.X, p.Y, face);
        }

        void Run(Wall wall, int seed, float vigour, params (float Across, float Up)[] path)
        {
            Random rng = new(seed);
            Vector2 start = new(path[0].Across, path[0].Up);
            Vector3 previous = Surface(wall, start);
            float spacing = 0, distance = 0;
            int side = 1;
            for (int segment = 1; segment < path.Length; segment++)
            {
                Vector2 end = new(path[segment].Across, path[segment].Up);
                Vector2 offset = end - start;
                float length = offset.Length();
                int steps = (int)MathF.Ceiling(length * 2);
                Vector2 across = new Vector2(-offset.Y, offset.X) / length;
                Vector3 half = wall == Wall.Gable ? new(0, across.Y, across.X) : new(across.X, across.Y, 0);
                for (int i = 1; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    float age = 1 - (segment - 1 + t) / (path.Length - 1);
                    Vector2 at = start + offset * t + across * (.36f * MathF.Sin(t * MathF.Tau));
                    Vector3 point = Surface(wall, at);
                    Vector3 normal = wall switch
                    {
                        Wall.Tower => Vector3.Normalize(new(point.X - TurretX - .5f, 0, point.Z - TurretZ - .5f)),
                        Wall.Front => -Vector3.UnitZ,
                        Wall.Rear => Vector3.UnitZ,
                        _ => -Vector3.UnitX,
                    };
                    Vector3 width = half * ((.06f + .16f * age) * vigour);
                    Vector3 sky = Vector3.Normalize(normal + Vector3.UnitY * .65f);
                    Card(3, previous, point, width, width, sky, new(.7f, .78f, .84f, 0), new(.7f, .78f, .84f, 0));
                    previous = point;

                    distance += length / steps;
                    spacing -= length / steps;
                    if (spacing > 0) continue;
                    float patch = .5f + .5f * MathF.Sin(seed + distance * .68f);
                    float reach = vigour * (.51f + .4f * age + .29f * patch) * (.75f + .47f * rng.NextSingle());
                    Leaf(point, normal, side, reach, age, rng);
                    if (rng.NextSingle() < .5f + .46f * patch)
                        Leaf(point, normal, -side, .95f * reach, age, rng);
                    if (patch > .42f)
                        Leaf(point, normal, side, .74f * reach, age, rng);
                    side = -side;
                    spacing = (1.17f - patch + .48f * rng.NextSingle()) / vigour;
                }
                start = end;
            }
        }

        void Leaf(Vector3 root, Vector3 normal, int side, float size, float age, Random rng)
        {
            Vector3 tangent = Vector3.Cross(normal, Vector3.UnitY);
            float angle = -1.52f + 2.18f * rng.NextSingle() + .88f * (1 - age);
            Vector3 along = tangent * (side * MathF.Cos(angle)) + Vector3.UnitY * MathF.Sin(angle);
            Vector3 reach = (along + normal * (.18f + .49f * rng.NextSingle())) * (size * 2.73f);
            Vector3 half = Vector3.Cross(normal, along) * (1.42f * size);
            Vector3 lit = Vector3.Normalize(normal + Vector3.UnitY * (.52f + rng.NextSingle()) + along * .33f);
            float light = (.57f + .76f * rng.NextSingle()) * (1.14f - .46f * age);
            int leaf = age < .18f ? 2 : rng.Next(2);
            Card(leaf, root, root + reach, half, half * .9f, lit, new(.56f, .66f, .76f, 0), new(light, light, .96f, .8f));
        }

        void Card(int tile, Vector3 start, Vector3 end, Vector3 foot, Vector3 tip, Vector3 normal, Color low, Color high)
        {
            uint f = (uint)positions.Count;
            positions.AddRange([(start - foot) * VoxelSize, (start + foot) * VoxelSize,
                (end + tip) * VoxelSize, (end - tip) * VoxelSize]);
            normals.AddRange([normal, normal, normal, normal]);
            float u0 = (tile + .02f) / 4, u1 = (tile + .98f) / 4;
            uv.AddRange([new(u0, 1), new(u1, 1), new(u1, 0), new(u0, 0)]);
            colours.AddRange([low, low, high, high]);
            indices.AddRange([f, f + 1, f + 2, f, f + 2, f + 3]);
        }
    }
}
