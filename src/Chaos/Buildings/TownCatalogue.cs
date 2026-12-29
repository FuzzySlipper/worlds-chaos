using System.Numerics;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Buildings;

// All positions are metres from the north-west corner. Facing and turn
// count clockwise quarter turns. Turns 4..7 reflect north/south first.
internal sealed record TownLot(string Name, float X, float Z, float Width, float Depth, int Facing,
    string? Building = null, string? Set = null, string? Kind = null, string[]? Choices = null, bool Enterable = false)
{
    internal IEnumerable<string> Candidates(BuildingStyles styles, StyleInventory inventory)
    {
        // A fixed building may be borrowed. A pool is narrowed by the lot's
        // envelope so that adding a large landmark won't break a small yard.
        if (!string.IsNullOrEmpty(Building))
        {
            if (inventory.Buildings.ContainsKey(Building)) yield return Building;
            yield break;
        }
        IEnumerable<string> keys = string.IsNullOrEmpty(Set)
            ? inventory.Buildings.Keys : styles.Sets.GetValueOrDefault(Set)?.Buildings ?? [];
        foreach (string key in keys.Order(StringComparer.Ordinal))
        {
            if (!inventory.Buildings.TryGetValue(key, out var p)) continue;
            if (p.Width <= Width && p.Depth <= Depth && (string.IsNullOrEmpty(Kind) || p.Kind == Kind)
                && (Choices is not { Length: > 0 } || Choices.Contains(key)))
                yield return key;
        }
    }
}

internal sealed record YardItem(string Name, string Kind, float X, float Z, int Facing);
internal sealed record YardSpot(string Name, string Use, string Who, float X, float Z, int Facing);
internal sealed record YardSize(float Width, float Depth);
internal sealed record BlockDrawing(string Name, string[] Sets, string[] Sides, int[] Turns,
    string[] Ground, TownLot[] Plots, YardItem[] Props, YardSpot[] Spots, bool Square = false,
    int Minimum = 0, int? Maximum = null, string Zone = "")
{
    internal Block Make(string id, int side)
    {
        float m = side / 2f;
        Vector2 centre = new(m, m);
        Vector2[] axes = [-Vector2.UnitY, Vector2.UnitX, Vector2.UnitY, -Vector2.UnitX];
        List<BlockStreet> lines = [];
        for (int i = 0; i < 4; i++)
        {
            if (Sides[i] != "street") continue;
            lines.Add(new(((BlockSide)i).ToString(), [centre + axes[i] * m, centre + axes[i] * (Square ? 5 : 0)], 4));
        }
        // The wagon goes round a well in a square. Its centre stays usable.
        if (Square && lines.Count > 0)
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = axes[i] * 5, b = axes[(i + 1) % 4] * 5;
                lines.Add(new($"arc{i}", [centre + a, centre + a + b, centre + b], 4));
            }
        return new(id, Sides[0], Sides[1], Sides[2], Sides[3])
        {
            Words = ["@" + id, .. Sets],
            Turnings = [.. Turns.Select(t => Turning.All[t])],
            Streets = lines,
            Plots = [.. Plots.Select(p => new Plot(p.Name, new(p.X,p.Z), p.Facing * MathF.PI/2, new(p.Width,p.Depth))
                { Words = [.. new[] {p.Building,p.Set,p.Kind}.OfType<string>().Where(s => s.Length > 0)] })],
            Spots = [.. Spots.Select(s => new LocalSpot(s.Name, new(s.Use, s.Who), new(s.X, 0, s.Z), s.Facing * MathF.PI / 2))],
            Ground = [.. Enumerable.Range(0, side).Select(z => new string(Enumerable.Range(0, side).Select(x => Surface(x, z, side)).ToArray()))]
        };
    }

    // A dot retains the normal surface for this shape. A painted letter
    // always survives changes to the street mouths.
    internal char Surface(int x, int z, int side)
    {
        char paint = Ground.Length == 0 ? '.' : Ground[z][x];
        if (paint != '.') return paint;
        float dx = x + .5f - side / 2f, dz = z + .5f - side / 2f;
        float a = Math.Abs(dx), b = Math.Abs(dz), r = Math.Max(a, b);
        if (Square && r < 7) return r > 3 && Sides.Contains("street") ? 'r' : 'p';
        bool along = Sides[dz < 0 ? 0 : 2] == "street", across = Sides[dx < 0 ? 3 : 1] == "street";
        if (along && a < 2 || across && b < 2 || r < 2 && Sides.Contains("street")) return 'r';
        if (along && a < 3 || across && b < 3 || r < 3 && Sides.Contains("street")) return 'p';
        return 'e';
    }
}

// A short hand-drawn plan specifies where the centre gives way to gardens.
// Only the role of each cell is fixed. Worlds still chooses the streets.
internal sealed record MarketQuarter(string Name, string[] Rows, Dictionary<string, string[]>? Choices = null)
{
    // Ordinary markets leave a whole zone open. A waterfront can specify
    // the few drawings that meet a particular landing or gate instead.
    internal bool Allows(char mark, string id, BlockDrawing block) =>
        Choices == null ? Zone(mark) == block.Zone :
        Choices.TryGetValue(mark.ToString(), out var allowed) && allowed.Contains(id);

    internal Cell? Square()
    {
        if (Rows is not { Length: > 0 } || Rows.Any(string.IsNullOrEmpty)) return null;
        int width = Rows[0].Length;
        bool Known(char c) => Choices?.ContainsKey(c.ToString()) ?? (Zone(c) != "");
        if (Rows.Any(r => r.Length != width || r.All(c => c == '.') || r.Any(c => c != '.' && !Known(c))) ||
            Rows.All(r => r[0] == '.') || Rows.All(r => r[^1] == '.') || Rows.Sum(r => r.Count(c => c == 'M')) != 1)
            return null;
        int z = Array.FindIndex(Rows, line => line.Contains('M'));
        int x = Rows[z].IndexOf('M');
        return Rows.Take(z).Any(line => line[x] == '.') ? null : new Cell(x, z);
    }

    internal static string Zone(char mark) => mark switch
    {
        'M' => "market", '+' => "centre", 'o' => "edge", _ => ""
    };
}

internal sealed partial record TownCatalogue(int Side, Dictionary<string, BlockDrawing> Blocks, string[]? Joins = null,
    Dictionary<string, MarketQuarter>? Quarters = null)
{
    internal static readonly Dictionary<string, YardSize> Sizes = new()
    {
        ["bench"]=new(2,.75f), ["lamp"]=new(.5f,.5f), ["well"]=new(3,3),
        ["tree"]=new(2,2), ["stall"]=new(3,2), ["cart"]=new(1.5f,3),
        ["fence"]=new(3,.5f), ["crates"]=new(1.5f,1)
    };
    internal const string Letters = ".rpgefw";
    internal static readonly string[] Edges = ["street", "open", "closed", "water"];
    private bool Join(string a, string b) => a == b || Joins != null && (Joins.Contains(a + "/" + b) || Joins.Contains(b + "/" + a));

    internal BlockSet Library(IEnumerable<string> keys) =>
        new(Side, ["street"], keys.Select(k => Blocks[k].Make(k, Side)), Join);

    internal void Check(BuildingStyles styles, StyleInventory inventory, List<ChaosBuildingProblem> problems)
    {
        void Error(string where, string msg) => problems.Add(new("error", where, msg));
        if (Side is < 16 or > 64 || Side % 2 != 0)
        {
            Error("town.side", "Use an even side from 16 to 64 metres so the street and pavement align to whole tiles.");
            return;
        }
        if (Blocks == null || Blocks.Count == 0) { Error("town.blocks", "Keep at least one drawing."); return; }
        foreach (var (key, q) in Quarters ?? [])
        {
            if (q?.Square() == null)
                Error("town.quarters." + key, "Draw equal rows with one M for the market, + for its streets, o for outskirts and . for gaps. Keep the north approach continuous and trim empty margins.");
            else if (q.Choices != null)
                foreach (var (mark, allowed) in q.Choices)
                    if (allowed is not { Length: > 0 } || allowed.Any(id => id == null || !Blocks.ContainsKey(id)))
                        Error($"town.quarters.{key}.{mark}", "Choose existing drawings for this part of the town.");
        }
        foreach (var pair in Joins ?? [])
        {
            var ends = pair?.Split('/');
            if (ends is not { Length: 2 } || ends.Any(e => !Edges.Contains(e) || e == "street"))
                Error("town.joins", $"Unknown boundary pairing '{pair}'. Streets meet streets.");
        }
        foreach (var (id, b) in Blocks)
        {
            string loc = "town.blocks." + id;
            int prior = problems.Count;
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(b?.Name) || b.Sets == null ||
                b.Plots == null || b.Props == null || b.Spots == null || b.Ground == null || b.Turns == null || b.Sides == null)
            { Error(loc, "Supply a name, sets, sides, turns, ground, plots, props and spots."); continue; }
            if (b.Sets.Length == 0 || b.Sets.Any(k => string.IsNullOrEmpty(k) || !styles.Sets.ContainsKey(k)))
                Error(loc + ".sets", "Choose an existing style for the block.");
            if (b.Zone is not ("" or "market" or "centre" or "edge" or "named"))
                Error(loc + ".zone", "Choose a known role for the block.");
            if (b.Sides.Length != 4 || b.Sides.Any(k => !Edges.Contains(k)))
                Error(loc + ".sides", "Give the north, east, south and west edges a known type.");
            if (b.Turns.Length == 0 || b.Turns.Any(t => t < 0 || t >= 8))
                Error(loc + ".turns", "Allow at least one of the eight orientations.");
            if (b.Minimum < 0 || b.Maximum < b.Minimum)
                Error(loc + ".minimum", "The minimum must be non-negative and no greater than the maximum.");
            if (b.Ground.Length != 0 && (b.Ground.Length != Side || b.Ground.Any(row => row == null || row.Length != Side || row.Any(c => !Letters.Contains(c)))))
                Error(loc + ".ground", $"Use {Side} rows of {Side} one-metre tiles, or leave ground empty for automatic paving.");
            var names = new HashSet<string>();
            void Name(string? name, int facing, string what)
            {
                if (string.IsNullOrWhiteSpace(name) || !names.Add(name)) Error(loc + "." + what, $"Give '{name}' a unique name.");
                if (facing is < 0 or > 3) Error(loc + "." + name, "Face north, east, south or west.");
            }
            foreach (var plot in b.Plots)
            {
                if (plot == null) { Error(loc, "Empty plot."); continue; }
                Name(plot.Name, plot.Facing, "plots");
                if (string.IsNullOrEmpty(plot.Building) && string.IsNullOrEmpty(plot.Kind) && string.IsNullOrEmpty(plot.Set) && plot.Choices is not { Length: > 0 })
                    Error(loc + "." + plot.Name, "Choose a building, set or kind.");
                foreach (string key in plot.Choices ?? [])
                    if (string.IsNullOrEmpty(key) || !inventory.Buildings.ContainsKey(key))
                        Error(loc + "." + plot.Name, $"Missing choice '{key}'.");
                var choices = plot.Candidates(styles, inventory).ToList();
                if (choices.Count == 0) Error(loc + "." + plot.Name, $"No matching house fits {plot.Width} × {plot.Depth} m.");
                if (plot.Enterable && choices.Any(k => !k.StartsWith("home/", StringComparison.Ordinal)))
                    Error(loc + "." + plot.Name, "A playable plot needs a furnished home with a hinged front door.");
                foreach (var key in choices)
                {
                    var house = inventory.Buildings[key];
                    if (house.Width > plot.Width || house.Depth > plot.Depth)
                        Error(loc + "." + plot.Name, $"{house.Name} needs {house.Width} × {house.Depth} m including eaves.");
                }
            }
            foreach (var item in b.Props)
            {
                if (item == null) { Error(loc, "Empty prop."); continue; }
                Name(item.Name, item.Facing, "props");
                if (string.IsNullOrWhiteSpace(item.Kind) || !Sizes.ContainsKey(item.Kind)) Error(loc + "." + item.Name, "Choose a known prop.");
            }
            foreach (var spot in b.Spots)
            {
                if (spot == null) { Error(loc, "Empty spot."); continue; }
                Name(spot.Name, spot.Facing, "spots");
                if (string.IsNullOrWhiteSpace(spot.Use) || string.IsNullOrWhiteSpace(spot.Who))
                    Error(loc + "." + spot.Name, "Say what the spot is for and who uses it.");
            }
            if (problems.Count != prior) continue;
            try
            {
                var single = Library([id]);
                CheckPassage(id, b, single, styles, inventory, Error);
            }
            catch (ArgumentException e) { Error(loc, e.Message); }
        }
    }
}
