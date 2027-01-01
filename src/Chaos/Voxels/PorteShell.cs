using System.Numerics;
using Rusty.Engine;

namespace Chaos.Voxels;

// Collision is the envelope of occupied cells. A whole plaster wall can
// be two triangles even when the artist has used many different paints.
// Cache the rectangles by plane so a chip only recuts the planes it touches.
internal sealed class PorteShell
{
    private readonly record struct Panel(Vector3 Corner, Vector3 Across, Vector3 Up);
    private readonly List<Panel>[][] panels;
    private readonly int[] sizes;
    private readonly int[] strides;
    private readonly sbyte[] mask;
    private static readonly Vector3[] Axes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];

    internal Vector3[] Vertices { get; private set; } = [];
    internal Triangle[] Triangles { get; private set; } = [];

    internal PorteShell(PorteVoxelGrid grid)
    {
        sizes = [grid.SizeX, grid.SizeY, grid.SizeZ];
        strides = [1, grid.SizeX, grid.SizeX * grid.SizeY];
        panels = sizes.Select(n => Enumerable.Range(0, n + 1).Select(_ => new List<Panel>()).ToArray()).ToArray();
        mask = new sbyte[grid.Cells.Length / sizes.Min()];
        Recut(grid, Vector3.Zero, new(grid.SizeX, grid.SizeY, grid.SizeZ));
    }

    private PorteShell(int[] sizes, int[] strides, List<Panel>[][] panels, int maskLength, Vector3[] vertices, Triangle[] triangles)
    {
        this.sizes = sizes;
        this.strides = strides;
        this.panels = panels;
        mask = new sbyte[maskLength];
        Vertices = vertices;
        Triangles = triangles;
    }

    /// <summary>Clones cached plane panels so a damaged facade can recut only the touched planes instead of rebuilding the whole shell.</summary>
    internal PorteShell Clone()
    {
        List<Panel>[][] copy = new List<Panel>[panels.Length][];
        for (int d = 0; d < panels.Length; d++)
        {
            List<Panel>[] srcAxis = panels[d];
            List<Panel>[] dstAxis = new List<Panel>[srcAxis.Length];
            for (int p = 0; p < srcAxis.Length; p++)
                dstAxis[p] = new List<Panel>(srcAxis[p]);
            copy[d] = dstAxis;
        }
        return new PorteShell(sizes, strides, copy, mask.Length, Vertices, Triangles);
    }

    internal void Recut(PorteVoxelGrid grid, Vector3 first, Vector3 last)
    {
        int count = 0;
        for (int d = 0; d < 3; d++)
        {
            for (int plane = (int)first[d]; plane <= Math.Min(sizes[d], last[d] + 1); plane++)
                Slice(grid, d, plane);
            foreach (var row in panels[d]) count += row.Count;
        }

        Vertices = new Vector3[4 * count];
        Triangles = new Triangle[2 * count];
        uint k = 0;
        foreach (var axis in panels)
        foreach (var row in axis)
        foreach (var (p, across, up) in row)
        {
            Vertices[k] = p;
            Vertices[k + 1] = p + across;
            Vertices[k + 2] = p + across + up;
            Vertices[k + 3] = p + up;
            Triangles[k / 2] = new(k, k + 1, k + 2);
            Triangles[k / 2 + 1] = new(k, k + 2, k + 3);
            k += 4;
        }
    }

    private void Slice(PorteVoxelGrid grid, int d, int plane)
    {
        int u = (d + 1) % 3, v = (d + 2) % 3;
        int width = sizes[u], height = sizes[v], depth = sizes[d];
        int dx = strides[u], dy = strides[v], dz = strides[d];
        Span<sbyte> face = mask.AsSpan(0, width * height);
        uint[] cells = grid.Cells;
        List<Panel> row = panels[d][plane];
        row.Clear();

        // +1 looks out of a solid on the near side, -1 on the far side.
        // Hoist boundary plane checks out of the inner pixel loop and short-circuit empty slices.
        bool anyFace = false;
        int planeOff = plane * dz;
        if (plane == 0)
        {
            for (int y = 0; y < height; y++)
            {
                int i = y * dy;
                int rowOff = y * width;
                for (int x = 0; x < width; x++, i += dx)
                {
                    sbyte val = cells[i] != 0 ? (sbyte)-1 : (sbyte)0;
                    face[rowOff + x] = val;
                    if (val != 0) anyFace = true;
                }
            }
        }
        else if (plane == depth)
        {
            int nearOff = planeOff - dz;
            for (int y = 0; y < height; y++)
            {
                int i = nearOff + y * dy;
                int rowOff = y * width;
                for (int x = 0; x < width; x++, i += dx)
                {
                    sbyte val = cells[i] != 0 ? (sbyte)1 : (sbyte)0;
                    face[rowOff + x] = val;
                    if (val != 0) anyFace = true;
                }
            }
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                int i = planeOff + y * dy;
                int rowOff = y * width;
                for (int x = 0; x < width; x++, i += dx)
                {
                    bool nearSolid = cells[i - dz] != 0;
                    bool farSolid = cells[i] != 0;
                    if (nearSolid == farSolid)
                    {
                        face[rowOff + x] = 0;
                    }
                    else
                    {
                        face[rowOff + x] = nearSolid ? (sbyte)1 : (sbyte)-1;
                        anyFace = true;
                    }
                }
            }
        }

        if (!anyFace) return;

        int start = 0;
        while (start < face.Length)
        {
            int next = face[start..].IndexOfAnyExcept((sbyte)0);
            if (next < 0) break;
            int first = start + next;
            int y = first / width, x = first % width;
            sbyte normal = face[first];
            int w = 1, h = 1;
            while (x + w < width && face[first + w] == normal) w++;
            while (y + h < height && !face.Slice(first + h * width, w).ContainsAnyExcept(normal)) h++;
            for (int j = 0; j < h; j++) face.Slice(first + j * width, w).Clear();
            start = first + w;

            Vector3 corner = (Axes[d] * plane + Axes[u] * x + Axes[v] * y) * grid.Pitch;
            Vector3 across = Axes[u] * (w * grid.Pitch), up = Axes[v] * (h * grid.Pitch);
            row.Add(normal > 0 ? new(corner, across, up) : new(corner, up, across));
        }
    }
}
