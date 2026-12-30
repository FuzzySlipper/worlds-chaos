using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Chaos.Range;

/// <summary>Canonical identifiers for enemy soldier blows read from <c>content/tuning/soldier-blows.json</c>.</summary>
internal static class SoldierBlowIds
{
    internal const string SabreFromRight = "sabre-from-right";
    internal const string SabreFromLeft = "sabre-from-left";
    internal const string SabreFromAbove = "sabre-from-above";
    internal const string SabreThrust = "sabre-thrust";
}

/// <summary>
/// Data-driven enemy blow row read from Chaos's JSON file (<c>content/tuning/soldier-blows.json</c>).
/// Always deserialized into this game-owned record and constructed into <see cref="Lunge"/> via its constructors
/// so omitted optional fields retain their documented defaults.
/// </summary>
internal sealed record SoldierBlowSpec(
    string Id,
    string Label,
    double Damage,
    float Push,
    float Costs,
    float Back,
    float Holds,
    float Strike,
    float Recovery,
    float[] HandFrom,
    float[] HandTo,
    float BladeRight,
    float BladeUp,
    float Drawn,
    float Climax,
    string From,
    float Leads,
    float ComesTo,
    float ComesAtMost,
    float TurnsInWarning,
    float TurnsUntil,
    float TurnsBetween,
    float TurnsSmooth,
    float OutAt = 1f,
    float GrowsFrom = 0.35f,
    float Threatens = 2.4f,
    float Waits = 1.2f,
    float WaitsLonger = 0.8f,
    bool FlinchStops = true,
    bool Heavy = false,
    float EndsUp = 0f,
    float ToSide = 0f,
    float[]? Way = null,
    Hands Needs = Hands.Right)
{
    internal float HitTime => Back + Holds + Strike;
    internal float TotalTime => Back + Holds + Strike + Recovery;
    internal TurnValues Turns => new(TurnsInWarning, TurnsUntil, TurnsBetween, TurnsSmooth);
    internal BlowPath ToBlowPath() => new(ToVec(HandFrom), ToVec(HandTo), BladeRight, BladeUp) { EndsUp = EndsUp };

    internal Attack ToAttack() => new(Id, new Lunge(
        new BlowTimes(Back, Strike, Recovery) { Holds = Holds },
        ToBlowPath(),
        new BlowCurve(Drawn, Climax)
        {
            From = Enum.Parse<SwingsFrom>(From, ignoreCase: true),
            Leads = Leads,
            ToSide = ToSide,
            OutAt = OutAt,
            GrowsFrom = GrowsFrom,
        },
        Turns)
    {
        ComesTo = ComesTo,
        ComesAtMost = ComesAtMost,
    })
    {
        Hands = Needs,
        Push = Push,
        Heavy = Heavy,
        Way = Way is { Length: >= 3 } ? Vector3.Normalize(ToVec(Way)) : Vector3.UnitZ,
    };

    internal static Vector3 ToVec(float[]? values) =>
        values is { Length: >= 3 } ? new Vector3(values[0], values[1], values[2]) : Vector3.Zero;
}

/// <summary>
/// Holds Chaos's enemy soldier blow definitions, loads optional JSON overrides from
/// <c>content/tuning/soldier-blows.json</c>, supports live slider tuning, and writes updated data back to disk.
/// </summary>
internal sealed class ChaosSoldierBlowTable
{
    internal const string ContentPath = "tuning/soldier-blows.json";

    private static readonly SoldierBlowSpec[] Defaults =
    [
        new(
            Id: SoldierBlowIds.SabreFromRight,
            Label: "Sabre Cut from Right",
            Damage: 1.0,
            Push: 0.4f,
            Costs: 20f,
            Back: 0.4f,
            Holds: 0.48f,
            Strike: 0.12f,
            Recovery: 0.6f,
            HandFrom: [0.62f, 1.4f, -0.1f],
            HandTo: [0.05f, 1.3f, 0.5f],
            BladeRight: 125f,
            BladeUp: 12f,
            Drawn: 1.4f,
            Climax: 2.0f,
            From: "Right",
            Leads: 16f,
            ComesTo: 1.8f,
            ComesAtMost: 1.5f,
            TurnsInWarning: 60f,
            TurnsUntil: 0.6f,
            TurnsBetween: 150f,
            TurnsSmooth: 0.25f,
            OutAt: 0.6f,
            GrowsFrom: 0.35f,
            Threatens: 2.4f,
            Waits: 1.2f,
            WaitsLonger: 0.8f,
            FlinchStops: true,
            Heavy: false,
            EndsUp: 0f,
            ToSide: 0f,
            Way: [-0.8f, 0f, 0.6f]),
        new(
            Id: SoldierBlowIds.SabreFromLeft,
            Label: "Sabre Cut from Left",
            Damage: 1.0,
            Push: 0.4f,
            Costs: 20f,
            Back: 0.4f,
            Holds: 0.48f,
            Strike: 0.12f,
            Recovery: 0.6f,
            HandFrom: [-0.45f, 1.4f, 0.05f],
            HandTo: [0.0f, 1.3f, 0.5f],
            BladeRight: -125f,
            BladeUp: 12f,
            Drawn: 1.4f,
            Climax: 2.0f,
            From: "Left",
            Leads: 16f,
            ComesTo: 1.8f,
            ComesAtMost: 1.5f,
            TurnsInWarning: 60f,
            TurnsUntil: 0.6f,
            TurnsBetween: 150f,
            TurnsSmooth: 0.25f,
            OutAt: 0.6f,
            GrowsFrom: 0.35f,
            Threatens: 2.4f,
            Waits: 1.2f,
            WaitsLonger: 0.8f,
            FlinchStops: true,
            Heavy: false,
            EndsUp: 0f,
            ToSide: 0f,
            Way: [0.8f, 0f, 0.6f]),
        new(
            Id: SoldierBlowIds.SabreFromAbove,
            Label: "Sabre Cleave from Above",
            Damage: 1.5,
            Push: 0.5f,
            Costs: 30f,
            Back: 0.45f,
            Holds: 0.50f,
            Strike: 0.13f,
            Recovery: 0.65f,
            HandFrom: [0.20f, 1.95f, -0.05f],
            HandTo: [0.05f, 1.40f, 0.55f],
            BladeRight: 0f,
            BladeUp: 140f,
            Drawn: 1.4f,
            Climax: 2.2f,
            From: "Ahead",
            Leads: 0f,
            ComesTo: 1.8f,
            ComesAtMost: 1.5f,
            TurnsInWarning: 60f,
            TurnsUntil: 0.6f,
            TurnsBetween: 150f,
            TurnsSmooth: 0.25f,
            OutAt: 1.0f,
            GrowsFrom: 0.35f,
            Threatens: 2.4f,
            Waits: 1.2f,
            WaitsLonger: 0.8f,
            FlinchStops: true,
            Heavy: true,
            EndsUp: -8f,
            ToSide: 0.35f,
            Way: [0f, -0.89f, 0.45f]),
        new(
            Id: SoldierBlowIds.SabreThrust,
            Label: "Sabre Point Thrust",
            Damage: 1.0,
            Push: 0.45f,
            Costs: 15f,
            Back: 0.35f,
            Holds: 0.42f,
            Strike: 0.11f,
            Recovery: 0.55f,
            HandFrom: [0.58f, 0.94f, -0.38f],
            HandTo: [0.05f, 1.32f, 0.62f],
            BladeRight: 38f,
            BladeUp: -10f,
            Drawn: 1.5f,
            Climax: 2.4f,
            From: "Ahead",
            Leads: 0f,
            ComesTo: 1.8f,
            ComesAtMost: 1.5f,
            TurnsInWarning: 60f,
            TurnsUntil: 0.6f,
            TurnsBetween: 150f,
            TurnsSmooth: 0.25f,
            OutAt: 1.0f,
            GrowsFrom: 0.35f,
            Threatens: 2.4f,
            Waits: 1.2f,
            WaitsLonger: 0.8f,
            FlinchStops: true,
            Heavy: false,
            EndsUp: 0f,
            ToSide: 0.25f,
            Way: [0f, 0f, 1f]),
    ];

    private readonly Dictionary<string, SoldierBlowSpec> specs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> order = [];

    internal ChaosSoldierBlowTable(IEngineContext? engine = null)
    {
        Reset();
        if (engine is not null) TryLoadFromContent(engine);
    }

    internal IReadOnlyList<SoldierBlowSpec> All => order.Select(id => specs[id]).ToList();

    internal bool TryGet(string id, out SoldierBlowSpec spec) => specs.TryGetValue(id, out spec!);

    internal SoldierBlowSpec Get(string id) => specs.TryGetValue(id, out SoldierBlowSpec? spec)
        ? spec
        : throw new KeyNotFoundException($"Unknown soldier blow '{id}'.");

    internal void Reset()
    {
        specs.Clear();
        order.Clear();
        foreach (SoldierBlowSpec def in Defaults)
        {
            specs[def.Id] = def;
            order.Add(def.Id);
        }
    }

    internal string SetField(string id, string field, double value)
    {
        if (!specs.TryGetValue(id, out SoldierBlowSpec? cur))
            return $"Unknown soldier blow '{id}'.";
        if (!double.IsFinite(value))
            return "Value must be a finite number.";

        SoldierBlowSpec? updated = field.Trim().ToLowerInvariant() switch
        {
            "damage" => cur with { Damage = Math.Clamp(value, 0.1, 10.0) },
            "push" => cur with { Push = (float)Math.Clamp(value, 0.0, 2.0) },
            "costs" => cur with { Costs = (float)Math.Clamp(value, 0.0, 60.0) },
            "back" => cur with { Back = (float)Math.Clamp(value, 0.05, 1.5) },
            "holds" => cur with { Holds = (float)Math.Clamp(value, 0.0, 1.5) },
            "strike" => cur with { Strike = (float)Math.Clamp(value, 0.04, 0.6) },
            "recovery" => cur with { Recovery = (float)Math.Clamp(value, 0.1, 2.0) },
            "threatens" => cur with { Threatens = (float)Math.Clamp(value, 1.4, 5.0) },
            "comesto" => cur with { ComesTo = (float)Math.Clamp(value, 0.8, 3.5) },
            "comesatmost" => cur with { ComesAtMost = (float)Math.Clamp(value, 0.0, 4.0) },
            "waits" => cur with { Waits = (float)Math.Clamp(value, 0.0, 5.0) },
            "waitslonger" => cur with { WaitsLonger = (float)Math.Clamp(value, 0.0, 5.0) },
            "flinchstops" => cur with { FlinchStops = value >= 0.5 },
            "drawn" => cur with { Drawn = (float)Math.Clamp(value, 0.5, 3.0) },
            "climax" => cur with { Climax = (float)Math.Clamp(value, 0.8, 4.0) },
            _ => null,
        };
        if (updated is null)
            return $"Unknown soldier blow field '{field}'. Use: damage, push, costs, back, holds, strike, recovery, threatens, comesto, comesatmost, waits, waitslonger, flinchstops, drawn, climax.";

        specs[cur.Id] = updated;
        return string.Create(CultureInfo.InvariantCulture,
            $"{updated.Id}: {field}={value:0.###} (dmg={updated.Damage:0.##}, hit={updated.HitTime:0.##}s, rec={updated.Recovery:0.##}s, comesTo={updated.ComesTo:0.##}m, costs={updated.Costs:0.#})");
    }

    internal string ToJson() => JsonSerializer.Serialize(All, ChaosTuningJson.Default.IReadOnlyListSoldierBlowSpec);

    internal void LoadJson(string json)
    {
        SoldierBlowSpec[]? loaded = JsonSerializer.Deserialize(json, ChaosTuningJson.Default.SoldierBlowSpecArray);
        if (loaded is null) return;
        foreach (SoldierBlowSpec item in loaded)
        {
            if (string.IsNullOrWhiteSpace(item.Id)) continue;
            if (!specs.ContainsKey(item.Id)) order.Add(item.Id);
            specs[item.Id] = item;
        }
    }

    internal string WriteToFile(string? path = null)
    {
        if (OperatingSystem.IsBrowser())
            throw new NotSupportedException("Writing tuning files to disk is not available in a browser.");
        string target = path ?? ResolveRepoTuningPath(ContentPath);
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(target, ToJson() + Environment.NewLine);
        return target;
    }

    private void TryLoadFromContent(IEngineContext engine)
    {
        try
        {
            using ContentReference source = engine.Content.OpenReference(new(ContentPath));
            uint len = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
            ReadOnlySpan<byte> bytes = engine.Content.ReadBytes(new(source, 0, len)).Span;
            LoadJson(System.Text.Encoding.UTF8.GetString(bytes));
        }
        catch (Exception)
        {
            // Headless tests without content/tuning/soldier-blows.json fall back cleanly to built-in defaults.
        }
    }

    internal static string ResolveRepoTuningPath(string relativeContentPath)
    {
        string cwd = Environment.CurrentDirectory;
        if (!string.IsNullOrEmpty(cwd) && Directory.Exists(Path.Combine(cwd, "content")))
            return Path.Combine(cwd, "content", relativeContentPath);
        string anchor = !string.IsNullOrEmpty(AppContext.BaseDirectory) ? AppContext.BaseDirectory : cwd;
        if (!string.IsNullOrEmpty(anchor))
        {
            for (DirectoryInfo? dir = new(anchor); dir is not null; dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "content")))
                    return Path.Combine(dir.FullName, "content", relativeContentPath);
            }
            return Path.GetFullPath(Path.Combine(anchor, "..", "..", "..", "..", "..", "content", relativeContentPath));
        }
        throw new DirectoryNotFoundException($"Could not locate a writable content/{relativeContentPath} path.");
    }
}

/// <summary>
/// Figure-agnostic move timing row (<c>content/tuning/soldier-moves.json</c>).
/// Fighting code names logical moves only; which Motion Builder motion plays a move is data in one place.
/// </summary>
internal sealed record SoldierMoveTiming(
    string Move,
    string Kind,
    float Length,
    float Back,
    float Holds,
    float Strike,
    float Hit,
    float Recovery,
    float[]? Way = null,
    string? Motion = null,
    string? Notes = null);

/// <summary>
/// Loads the logical soldier move timing table from <c>content/tuning/soldier-moves.json</c>
/// (the contract Motion Builder animations are authored against and checked by automated timing tests).
/// </summary>
internal sealed class ChaosSoldierMoveTable
{
    internal const string ContentPath = "tuning/soldier-moves.json";

    private static readonly SoldierMoveTiming[] Defaults =
    [
        new("walk", "locomotion", 0.90f, 0f, 0f, 0f, 0f, 0f),
        new("step-back", "locomotion", 0.80f, 0f, 0f, 0f, 0f, 0f),
        new(SoldierBlowIds.SabreFromRight, "blow", 1.60f, 0.40f, 0.48f, 0.12f, 1.00f, 0.60f, [-1f, 0f, 0f]),
        new("sabre-from-left", "blow", 1.60f, 0.40f, 0.48f, 0.12f, 1.00f, 0.60f, [1f, 0f, 0f]),
        new("sabre-from-above", "blow", 1.73f, 0.45f, 0.50f, 0.13f, 1.08f, 0.65f, [0f, -1f, 0f]),
        new("sabre-thrust", "blow", 1.43f, 0.35f, 0.42f, 0.11f, 0.88f, 0.55f, [0f, 0f, 1f]),
        new("guard", "guard", 0.40f, 0.13f, 0f, 0f, 0.13f, 0.27f),
        new("flinch", "reaction", 0.30f, 0f, 0f, 0f, 0f, 0.30f),
        new("stagger", "reaction", 0.90f, 0f, 0f, 0f, 0f, 0.90f),
        new("fall", "reaction", 0.85f, 0f, 0f, 0f, 0f, 0.85f),
    ];

    private readonly Dictionary<string, SoldierMoveTiming> moves = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> order = [];

    internal ChaosSoldierMoveTable(IEngineContext? engine = null)
    {
        Reset();
        if (engine is not null) TryLoadFromContent(engine);
    }

    internal IReadOnlyList<SoldierMoveTiming> All => order.Select(m => moves[m]).ToList();

    internal bool TryGet(string move, out SoldierMoveTiming timing) => moves.TryGetValue(move, out timing!);

    internal void Reset()
    {
        moves.Clear();
        order.Clear();
        foreach (SoldierMoveTiming def in Defaults)
        {
            moves[def.Move] = def;
            order.Add(def.Move);
        }
    }

    internal void LoadJson(string json)
    {
        SoldierMoveTiming[]? loaded = JsonSerializer.Deserialize(json, ChaosTuningJson.Default.SoldierMoveTimingArray);
        if (loaded is null) return;
        foreach (SoldierMoveTiming item in loaded)
        {
            if (string.IsNullOrWhiteSpace(item.Move)) continue;
            if (!moves.ContainsKey(item.Move)) order.Add(item.Move);
            moves[item.Move] = item;
        }
    }

    private void TryLoadFromContent(IEngineContext engine)
    {
        try
        {
            using ContentReference source = engine.Content.OpenReference(new(ContentPath));
            uint len = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
            ReadOnlySpan<byte> bytes = engine.Content.ReadBytes(new(source, 0, len)).Span;
            LoadJson(System.Text.Encoding.UTF8.GetString(bytes));
        }
        catch (Exception)
        {
            // Headless tests without content/tuning/soldier-moves.json fall back cleanly to built-in defaults.
        }
    }
}

/// <summary>Snapshot captured when the player presses "That was wrong" during a duel.</summary>
internal sealed record DuelWrongNote(
    int Number,
    double ClockSeconds,
    string Note,
    string Summary);
