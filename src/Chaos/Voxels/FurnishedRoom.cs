using Room = Chaos.Voxels.ChaosRoomSlot;

namespace Chaos.Voxels;

internal sealed partial class ChaosCottage
{
    // The door faces -Z. Both sets of houses measure their furniture
    // in 6.25 cm cells from the same threshold, including the preview bounds.
    private sealed partial class FurnishedRoom(CubeCanvas c)
    {
        private readonly int east = c.Plan.East;
        private readonly int rear = 37 + c.Plan.Rear;
        private readonly int right = 49 + c.Plan.East;

        private void Bound(int x, int z, int u, int v, int top, int floor = 2) =>
            c.RoomBounds.Add((new(x, floor, z), new(u, top, v)));

        private void Table(int x, int z, int u, int v, int height, int floor = 2)
        {
            Bound(x, z, u, v, height, floor);
            foreach (int a in (int[])[x + 1, u - 3])
            foreach (int b in (int[])[z + 1, v - 3])
            {
                c.Box(a, floor, b, a + 2, height, b + 2, Room.Walnut);
                c.Box(a, floor, b, a + 2, floor + 1, b + 2, Room.Brass);
            }
            c.Box(x + 1, height - 4, z + 1, u - 1, height, v - 1, Room.Frame);
            c.Box(x, height - 2, z, u, height - 1, v, Room.Edge);
            c.Box(x, height - 1, z, u, height, v, Room.Oak);
        }

        private void Drawers(int x, int z, int n, int depth, int height)
        {
            Bound(x, z, x + n * 12, z + depth, height);
            c.Box(x, 2, z, x + n * 12, height, z + depth, Room.Frame);
            for (int j = 0; j < n; j++)
            for (int y = 4; y < height - 3; y += 4)
            {
                int a = x + j * 12;
                c.Box(a + 1, y, z - 1, a + 11, y + 3, z + 1, Room.Walnut);
                c.Box(a + 4, y + 1, z - 2, a + 8, y + 2, z - 1, Room.Brass);
            }
            c.Box(x - 1, height - 1, z - 1, x + n * 12 + 1, height, z + depth, Room.Oak);
        }

        private void Frame(QuayFace face, int mid, int y, int w, int h)
        {
            face.Box(mid - w/2 - 1, y - 1, 1, mid + w/2 + 1, y + h + 1, 3, Room.Frame);
            face.Box(mid - w/2, y, 2, mid + w/2, y + h, 3, Room.Brass);
        }
    }
}
