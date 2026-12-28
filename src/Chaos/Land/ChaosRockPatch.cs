namespace Chaos.Land;

/// <summary>Material slots of broken rock: a trial for Patch (rusty-worlds #13021). Four in a row, one for each kind of rock.</summary>
internal static class ChaosRockSlot
{
    internal const uint Dark = 70;
    internal const uint Relief = 74;
    internal const uint Moss = 78;

    internal static uint Of(uint first, ChaosTerrainMaterial rock) => first + (uint)(rock - ChaosTerrainMaterial.Shale);
}

/// <summary>
/// One 4 m piece of land with its rock worked out for every single cube, and a border around it so that faces come out the
/// same from both sides of an edge. It is filled again and again by one thread.
/// </summary>
internal sealed class ChaosRockPatch
{
    internal const int Edge = 32, Pad = 6, Side = Edge + 2 * Pad;

    /// <summary>The topmost cube of each column, and the height its wall stands on.</summary>
    internal readonly int[] Tops = new int[Side * Side];
    internal readonly int[] Foots = new int[Side * Side];

    /// <summary>The rock a column is made of; Air where it is soil, water, a road or a place.</summary>
    internal readonly ChaosTerrainMaterial[] Rocks = new ChaosTerrainMaterial[Side * Side];

    /// <summary>Whether a block may stand out over the column, and whether the column is near the corner of its slab.</summary>
    internal readonly bool[] Open = new bool[Side * Side];
    internal readonly bool[] AtEdge = new bool[Side * Side];

    internal int West, North;
    internal bool HasRock;

    // How far a cube is from the face: 1 to 3 outside, 0 to -2 inside, Deep behind that and Far in front.
    private const sbyte Deep = -9, Far = 9;
    private const int Below = 20;
    private sbyte[] off = new sbyte[Side * Side], offBelow = new sbyte[Side * Side];
    private readonly bool[] solid = new bool[Side * Side], below = new bool[Side * Side], held = new bool[Side * Side];
    private readonly List<int> waiting = new(Side * Side);
    private readonly List<int> near = new(Side * Side);
    private readonly int[] wall = new int[Side * Side];
    private byte[] kinds = new byte[Side * Side], kindsBelow = new byte[Side * Side];
    private RockBreak[] breaks = new RockBreak[Side * Side], breaksBelow = new RockBreak[Side * Side];
    private static readonly BreakSettings Broken = new();

    /// <summary>Way A: breaks the faces between the heights in <paramref name="materials"/>, a cube of 32 with x fastest, then y, then z.</summary>
    internal void Break(ulong seed, int baseY, uint[] materials)
    {
        if (!HasRock) return;
        (int low, int high) = Reaches();
        if (low >= high || baseY >= high + 1 || baseY + Edge <= low) return;
        // From the ground up, two good courses below the piece: what a cube rests on has to be known first.
        int first = Math.Max(low, baseY - Below);
        Array.Fill(below, true);
        bool broke = false;
        for (int y = first; y <= Math.Min(high, baseY + Edge); y++)
        {
            bool any = Solve(seed, y);
            if (any) Settle();
            // A layer is written once the next one is known, for moss grows only where nothing lies on it.
            if (broke && y > baseY) Write(seed, y - 1, baseY, materials);
            solid.CopyTo(below, 0);
            (kinds, kindsBelow) = (kindsBelow, kinds);
            (breaks, breaksBelow) = (breaksBelow, breaks);
            (off, offBelow) = (offBelow, off);
            broke = any;
        }
        Array.Clear(solid);
        if (broke && high < baseY + Edge) Write(seed, high, baseY, materials);
    }

    /// <summary>Takes away what neither rests on a cube nor is held from the side by one that does.</summary>
    private void Settle()
    {
        Array.Clear(held);
        waiting.Clear();
        foreach (int i in near)
        {
            if (!solid[i]) continue;
            int x = i % Side, z = i / Side;
            if (below[i] || x == 0 || z == 0 || x == Side - 1 || z == Side - 1 || Beside(i, Deep, true) >= 0)
            {
                held[i] = true;
                waiting.Add(i);
            }
        }
        for (int at = 0; at < waiting.Count; at++)
        {
            int i = waiting[at], x = i % Side, z = i / Side;
            if (x > 0) Hold(i - 1);
            if (x < Side - 1) Hold(i + 1);
            if (z > 0) Hold(i - Side);
            if (z < Side - 1) Hold(i + Side);
        }
        foreach (int i in near)
            if (solid[i] && !held[i]) solid[i] = false;

        void Hold(int i)
        {
            if (!solid[i] || held[i] || off[i] is Deep or Far) return;
            held[i] = true;
            waiting.Add(i);
        }
    }

    /// <summary>Writes the layer below the one that was solved last.</summary>
    private void Write(ulong seed, int y, int baseY, uint[] materials)
    {
        if (y < baseY || y >= baseY + Edge) return;
        for (int z = 0; z < Edge; z++)
        for (int x = 0; x < Edge; x++)
        {
            int i = (z + Pad) * Side + x + Pad;
            if (offBelow[i] is Deep or Far) continue;
            ref uint cell = ref materials[(z * Edge + y - baseY) * Edge + x];
            if (!below[i])
            {
                if (offBelow[i] <= 0) cell = 0;
                continue;
            }
            if (kindsBelow[i] == 0) continue;
            ChaosTerrainMaterial rock = (ChaosTerrainMaterial)kindsBelow[i];
            cell = !solid[i] && RockBreaks.IsMossy(seed, West + x, y, North + z, breaksBelow[i].Strength, Broken) ? ChaosRockSlot.Moss
                : breaksBelow[i].Dark ? ChaosRockSlot.Of(ChaosRockSlot.Dark, rock)
                : (uint)rock;
        }
    }

    /// <summary>Way C: gives the broken places of the faces the material with relief. Where the cubes were broken before, it goes onto what stands.</summary>
    internal void Mark(ulong seed, int baseY, bool broken, uint[] materials)
    {
        if (!HasRock) return;
        (int low, int high) = Reaches();
        int deep = broken ? RockBreaks.Most : 1;
        for (int y = Math.Max(baseY, low + 1); y <= Math.Min(high, baseY + Edge - 1); y++)
        for (int z = 0; z < Edge; z++)
        for (int x = 0; x < Edge; x++)
        {
            ref uint cell = ref materials[(z * Edge + y - baseY) * Edge + x];
            // Dark beds and moss keep their own look, and a hole stays a hole.
            if (cell is < (uint)ChaosTerrainMaterial.Shale or > (uint)ChaosTerrainMaterial.Granite) continue;
            int i = (z + Pad) * Side + x + Pad, wall = y <= Tops[i] ? i : -1;
            bool atFace = false;
            for (int d = 1; d <= deep; d++)
                foreach (int beside in (ReadOnlySpan<int>)[i - d, i + d, i - d * Side, i + d * Side])
                    if (Tops[beside] < y) atFace = true;
                    else if (wall < 0) wall = beside;
            if (!atFace || wall < 0 || Rocks[wall] == ChaosTerrainMaterial.Air) continue;
            if (RockBreaks.Strength(seed, West + x, y, North + z, SpotOf(wall, y), Broken) > .3)
                cell = ChaosRockSlot.Of(ChaosRockSlot.Relief, Rocks[wall]);
        }
    }

    internal double StrengthAt(ulong seed, int x, int y, int z)
    {
        int i = (z + Pad) * Side + x + Pad;
        return RockBreaks.Strength(seed, West + x, y, North + z, SpotOf(i, y), Broken);
    }

    private WallSpot SpotOf(int i, int y) => new(y - Foots[i], Tops[i] - Foots[i], AtEdge[i]);

    private (int Low, int High) Reaches()
    {
        int low = int.MaxValue, high = int.MinValue;
        foreach (int top in Tops)
        {
            low = Math.Min(low, top);
            high = Math.Max(high, top);
        }
        return (low, high);
    }

    /// <summary>One layer: what is solid once the faces are broken. False if no face runs through it.</summary>
    private bool Solve(ulong seed, int y)
    {
        near.Clear();
        for (int i = 0; i < off.Length; i++) solid[i] = Tops[i] >= y;
        for (int z = 0, i = 0; z < Side; z++)
        for (int x = 0; x < Side; x++, i++)
        {
            bool own = solid[i];
            off[i] = own ? Deep : Far;
            kinds[i] = 0;
            if ((x > 0 && solid[i - 1] != own) || (x < Side - 1 && solid[i + 1] != own) || (z > 0 && solid[i - Side] != own) || (z < Side - 1 && solid[i + Side] != own)) near.Add(i);
        }
        if (near.Count == 0) return false;

        // How far each cube is from the nearest one on the other side of the face.
        foreach (int i in near) off[i] = solid[i] ? (sbyte)0 : (sbyte)1;
        int from = 0;
        for (int round = 0; round < 2; round++)
        {
            int to = near.Count;
            for (; from < to; from++)
            {
                int i = near[from], x = i % Side, z = i / Side;
                sbyte next = (sbyte)(off[i] > 0 ? off[i] + 1 : off[i] - 1), blank = off[i] > 0 ? Far : Deep;
                if (x > 0) Reached(i - 1, blank, next);
                if (x < Side - 1) Reached(i + 1, blank, next);
                if (z > 0) Reached(i - Side, blank, next);
                if (z < Side - 1) Reached(i + Side, blank, next);
            }
        }

        // The list runs from the face away. Inwards, a cube goes only if the one before it went, so nothing is hollowed out.
        foreach (int i in near)
        {
            int depth = off[i];
            if (depth > 0 || Rocks[i] == ChaosTerrainMaterial.Air) continue;
            wall[i] = i;
            kinds[i] = (byte)Rocks[i];
            breaks[i] = RockBreaks.At(seed, West - Pad + i % Side, y, North - Pad + i / Side, SpotOf(i, y), Broken);
            // The innermost cubes of something thin stay, or what lies on them would hang in the air.
            if (breaks[i].Out < depth && (depth == 0 || Beside(i, depth + 1, false) >= 0) && Beside(i, depth == -2 ? Deep : depth - 1, true) >= 0) solid[i] = false;
        }
        // Outwards, a cube stands only on one that stands, and is of the same wall.
        foreach (int i in near)
        {
            int depth = off[i];
            if (depth <= 0 || !Open[i]) continue;
            int before = Beside(i, depth - 1, true);
            if (before < 0 || kinds[before] == 0) continue;
            wall[i] = wall[before];
            breaks[i] = RockBreaks.At(seed, West - Pad + i % Side, y, North - Pad + i / Side, SpotOf(wall[i], y), Broken);
            if (breaks[i].Out < depth) continue;
            solid[i] = true;
            kinds[i] = kinds[before];
        }
        return true;

        void Reached(int i, sbyte blank, sbyte next)
        {
            if (off[i] != blank) return;
            off[i] = next;
            near.Add(i);
        }
    }

    private int Beside(int i, int depth, bool stands)
    {
        int x = i % Side, z = i / Side;
        if (x > 0 && off[i - 1] == depth && solid[i - 1] == stands) return i - 1;
        if (x < Side - 1 && off[i + 1] == depth && solid[i + 1] == stands) return i + 1;
        if (z > 0 && off[i - Side] == depth && solid[i - Side] == stands) return i - Side;
        if (z < Side - 1 && off[i + Side] == depth && solid[i + Side] == stands) return i + Side;
        return -1;
    }
}
