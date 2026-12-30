using System.Globalization;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;

namespace Chaos.Range;

/// <summary>Canonical attack/deed identifiers shared by <see cref="ChaosWeaponTable"/>, <see cref="ChaosArmory"/>, and <see cref="Strikes"/>.</summary>
internal static class WeaponIds
{
    internal const string Carbine = "carbine";
    internal const string CarbineBayonet = "carbine-bayonet";
    internal const string CarbineStock = "carbine-stock";
    internal const string Revolver = "revolver";
    internal const string RevolverWhip = "revolver-whip";
    internal const string FlintPistol = "flint-pistol";
    internal const string FlintPistolWhip = "flint-pistol-whip";
    internal const string FlintRifle = "flint-rifle";
    internal const string FlintRifleBayonet = "flint-rifle-bayonet";
    internal const string FlintRifleStock = "flint-rifle-stock";
    internal const string SabreForehand = "sabre-forehand";
    internal const string SabreBackhand = "sabre-backhand";
    internal const string SabreThrust = "sabre-thrust";
    internal const string Pickaxe = "pickaxe";
    internal const string Sledgehammer = "sledgehammer";
    internal const string SledgehammerSweep = "sledgehammer-sweep";
    internal const string BombThrow = "bomb-throw";
    internal const string BombLob = "bomb-lob";
    internal const string CannonRoundShot = "cannon-roundshot";
    internal const string CannonShell = "cannon-shell";
    internal const string CannonGrapeshot = "cannon-grapeshot";
    internal const string PowderKeg = "powder-keg";
    internal const string FistJab = "fist-jab";
    internal const string FistCross = "fist-cross";
    internal const string FistHook = "fist-hook";

    internal static bool IsBomb(string id) => id is BombThrow or BombLob or PowderKeg;
    internal static bool IsCannon(string id) => id is CannonRoundShot or CannonShell or CannonGrapeshot;
}

/// <summary>Data-driven weapon and stroke numbers (in metres, seconds, degrees, and health points).</summary>
internal sealed record WeaponSpec(
    string Id,
    string Label,
    bool IsShot,
    double Damage,
    float Reach,
    float Speed,
    float Girth,
    float WindUp,
    float Lasts,
    float Recovery,
    float HalfArcDegrees,
    float StartsHeight,
    int Capacity,
    float ReloadSeconds,
    string? AmmoKind,
    float Penetration = 0,
    float Impulse = 0,
    float BlastRadius = 0,
    float Power = 0,
    Hands Needs = Hands.Both,
    Hands GuardWith = Hands.Both)
{
    internal const float FullBombSpeed = 14.5f;
    internal const float FullBombLift = 3.2f;
    internal const float FullBombFuse = 2.0f;
    internal const float ShortBombSpeed = 4.8f;
    internal const float ShortBombLift = 1.1f;
    internal const float ShortBombFuse = 1.5f;

    internal Charge ToCharge()
    {
        bool cannonShell = Id == WeaponIds.CannonShell;
        bool powderKeg = Id == WeaponIds.PowderKeg;
        bool shortLob = Id == WeaponIds.BombLob;
        float blastRadius = BlastRadius > 0f ? BlastRadius : (cannonShell ? 3.5f : powderKeg ? 2.9f : 2.6f);
        // Powder keg reach (4.2 m) makes 2.7 m domino chains cascade strictly step-by-step without skipping kegs.
        float damageReach = powderKeg
            ? (Reach > 0f ? Reach : 4.2f)
            : blastRadius * (cannonShell ? 2.0f : 1.85f);
        return new Charge(new Attack(Id, damageReach, 0f, 0f)
        {
            Push = cannonShell ? 1.45f : powderKeg ? 1.35f : 0.85f,
            Heavy = true,
            As = Reaching.Blow,
        })
        {
            Fuse = cannonShell ? 4.4f : powderKeg ? 2.5f : shortLob ? ShortBombFuse : FullBombFuse,
            Radius = cannonShell ? 0.11f : powderKeg ? 0.26f : 0.065f,
            Bounces = 0.24f,
            Slides = 0.48f,
            Falls = 9.81f,
            Slows = 2.8f,
            StaggersFrom = cannonShell ? 0.25f : powderKeg ? 0.30f : 0.45f,
        };
    }

    internal Attack ToAttack()
    {
        if (WeaponIds.IsBomb(Id))
        {
            bool shortLob = Id == WeaponIds.BombLob;
            return new(Id, Reach, WindUp, Recovery)
            {
                Hands = Needs, Starts = StartsHeight,
                Lasts = 0f,
                HalfArc = 0f,
                Most = 1,
                Speed = shortLob ? ShortBombSpeed : FullBombSpeed,
                Lift = shortLob ? ShortBombLift : FullBombLift,
                Settles = 0f,
                Throws = ToCharge(),
                As = Reaching.Blow,
            };
        }
        return new(Id, Reach, WindUp, Recovery)
        {
            Hands = Needs, Starts = StartsHeight,
            Lasts = Lasts,
            HalfArc = HalfArcDegrees * MathF.PI / 180f,
            Most = 1,
            Speed = IsShot ? Speed : 0f,
            Girth = Girth,
            As = Reaching.Blow,
            Push = IsShot ? Impulse * .016f : Id switch
            {
                WeaponIds.Sledgehammer => 0.55f,
                WeaponIds.SledgehammerSweep => 0.50f,
                WeaponIds.Pickaxe or WeaponIds.CarbineBayonet or WeaponIds.FlintRifleBayonet => 0.30f,
                WeaponIds.CarbineStock or WeaponIds.FlintRifleStock => 0.35f,
                _ => 0.20f,
            },
            // Worlds turns this relative direction with the actor and applies
            // its own guard, weight and horizontal movement rules.
            Way = IsShot ? default : MeleeStroke.For(Id).Way,
        };
    }
}

/// <summary>
/// Holds every weapon's tunable numbers in one data table, loads optional JSON overrides from
/// <c>content/tuning/weapons.json</c>, supports live slider edits, and writes updated tuning back to disk.
/// </summary>
internal sealed class ChaosWeaponTable
{
    internal const string ContentPath = "tuning/weapons.json";
    internal const double MaxReach = 120;

    private static readonly WeaponSpec[] Defaults =
    [
        // Percussion carbine (CarbineShot.Strike = 0.095 s)
        new(WeaponIds.Carbine, "Redgate Carbine", IsShot: true, Damage: 1.5, Reach: 76f, Speed: 900f, Girth: 0.04f,
            WindUp: 0.095f, Lasts: 0f, Recovery: 0.40f, HalfArcDegrees: 0f, StartsHeight: 0.92f, Capacity: 1, ReloadSeconds: 6.95f, AmmoKind: "carbine",
            Penetration: 6, Impulse: 26),
        new(WeaponIds.CarbineBayonet, "Carbine Bayonet Thrust", IsShot: false, Damage: 1.1, Reach: 2.6f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.30f, Lasts: 0.04f, Recovery: 0.56f, HalfArcDegrees: 14f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),
        new(WeaponIds.CarbineStock, "Carbine Buttstock Bash", IsShot: false, Damage: 0.7, Reach: 1.7f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.40f, Lasts: 0.04f, Recovery: 0.66f, HalfArcDegrees: 22f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),

        // Dispatch six-shot revolver (RevolverShot.Strike = 4/30 s)
        new(WeaponIds.Revolver, "Dispatch Revolver", IsShot: true, Damage: 1.1, Reach: 72f, Speed: 720f, Girth: 0.04f,
            WindUp: 4f / 30f, Lasts: 0f, Recovery: 0.35f, HalfArcDegrees: 0f, StartsHeight: 0.92f, Capacity: 6, ReloadSeconds: 2.60f, AmmoKind: "revolver",
            Penetration: 3, Impulse: 16, Needs: Hands.Right, GuardWith: Hands.Left),
        new(WeaponIds.RevolverWhip, "Revolver Pistol Whip", IsShot: false, Damage: 0.6, Reach: 1.5f, Speed: 0f, Girth: 0.05f,
            WindUp: 8f / 30f, Lasts: 0.04f, Recovery: 0.45f, HalfArcDegrees: 24f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null, Needs: Hands.Right, GuardWith: Hands.Left),

        // Flintlock pistol & rifle (FlintlockShot.Strike = 0.20 s — real scrape/pan delay before ball leaves bore)
        new(WeaponIds.FlintPistol, "Flintlock Pistol", IsShot: true, Damage: 1.3, Reach: 72f, Speed: 680f, Girth: 0.04f,
            WindUp: 0.20f, Lasts: 0f, Recovery: 0.40f, HalfArcDegrees: 0f, StartsHeight: 0.92f, Capacity: 1, ReloadSeconds: 9.47f, AmmoKind: "flintlock",
            Penetration: 4, Impulse: 21, Needs: Hands.Right, GuardWith: Hands.Left),
        new(WeaponIds.FlintPistolWhip, "Flintlock Pistol Whip", IsShot: false, Damage: 0.65, Reach: 1.6f, Speed: 0f, Girth: 0.05f,
            WindUp: 10f / 30f, Lasts: 0.04f, Recovery: 0.50f, HalfArcDegrees: 24f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null, Needs: Hands.Right, GuardWith: Hands.Left),
        new(WeaponIds.FlintRifle, "Flintlock Rifle", IsShot: true, Damage: 1.8, Reach: 76f, Speed: 900f, Girth: 0.04f,
            WindUp: 0.20f, Lasts: 0f, Recovery: 0.40f, HalfArcDegrees: 0f, StartsHeight: 0.92f, Capacity: 1, ReloadSeconds: 11.10f, AmmoKind: "flintlock",
            Penetration: 7, Impulse: 30),
        new(WeaponIds.FlintRifleBayonet, "Flintlock Bayonet Thrust", IsShot: false, Damage: 1.15, Reach: 2.8f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.30f, Lasts: 0.04f, Recovery: 0.56f, HalfArcDegrees: 14f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),
        new(WeaponIds.FlintRifleStock, "Flintlock Buttstock Bash", IsShot: false, Damage: 0.75, Reach: 1.75f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.40f, Lasts: 0.04f, Recovery: 0.66f, HalfArcDegrees: 22f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),

        // Survey guard sabre (Sabre.Contact = 0.30 s cut, 8/30 s thrust)
        new(WeaponIds.SabreForehand, "Sabre Forehand Cut", IsShot: false, Damage: 1.0, Reach: 2.0f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.30f, Lasts: 0.06f, Recovery: 0.16f, HalfArcDegrees: 32f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null, Needs: Hands.Right, GuardWith: Hands.Right),
        new(WeaponIds.SabreBackhand, "Sabre Backhand Cut", IsShot: false, Damage: 1.0, Reach: 2.0f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.30f, Lasts: 0.06f, Recovery: 0.16f, HalfArcDegrees: 32f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null, Needs: Hands.Right, GuardWith: Hands.Right),
        new(WeaponIds.SabreThrust, "Sabre Thrust", IsShot: false, Damage: 1.1, Reach: 2.25f, Speed: 0f, Girth: 0.05f,
            WindUp: 8f / 30f, Lasts: 0.04f, Recovery: 0.18f, HalfArcDegrees: 14f, StartsHeight: 0.78f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null, Needs: Hands.Right, GuardWith: Hands.Right),

        // Mining pickaxe (PickaxeSwing.Contact = 0.60 s)
        new(WeaponIds.Pickaxe, "Pickaxe Swing", IsShot: false, Damage: 0.9, Reach: 1.9f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.60f, Lasts: 0.05f, Recovery: 0.39f, HalfArcDegrees: 18f, StartsHeight: 0.75f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),

        // Sapper 2H sledgehammer (SledgehammerSwing.Contact = 0.72 s overhead, 0.56 s wide sweep — specialized in heavy voxel demolition)
        new(WeaponIds.Sledgehammer, "Sledgehammer Crush", IsShot: false, Damage: 1.6, Reach: 2.15f, Speed: 0f, Girth: 0.08f,
            WindUp: 0.72f, Lasts: 0.06f, Recovery: 0.48f, HalfArcDegrees: 22f, StartsHeight: 0.76f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null,
            Impulse: 32f, BlastRadius: 0.42f, Power: 4.5f),
        new(WeaponIds.SledgehammerSweep, "Sledgehammer Demolish Sweep", IsShot: false, Damage: 1.35, Reach: 2.25f, Speed: 0f, Girth: 0.08f,
            WindUp: 0.56f, Lasts: 0.07f, Recovery: 0.44f, HalfArcDegrees: 42f, StartsHeight: 0.76f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null,
            Impulse: 30f, BlastRadius: 0.36f, Power: 4.0f),

        // Sapper cast-iron black-powder hand bomb (HandAction.Release = 19/30 s)
        new(WeaponIds.BombThrow, "Iron Bomb Throw", IsShot: false, Damage: 4.5, Reach: 24f, Speed: 0f, Girth: 0.065f,
            WindUp: 19f / 30f, Lasts: 0.04f, Recovery: 0.55f, HalfArcDegrees: 0f, StartsHeight: 0.88f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: "bomb",
            Impulse: 32f, BlastRadius: 2.6f, Power: 4.6f, Needs: Hands.Right, GuardWith: Hands.None),
        new(WeaponIds.BombLob, "Iron Bomb Short Lob", IsShot: false, Damage: 4.5, Reach: 12f, Speed: 0f, Girth: 0.065f,
            WindUp: 19f / 30f, Lasts: 0.04f, Recovery: 0.50f, HalfArcDegrees: 0f, StartsHeight: 0.88f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: "bomb",
            Impulse: 32f, BlastRadius: 2.6f, Power: 4.6f, Needs: Hands.Right, GuardWith: Hands.None),

        // Field & garrison artillery ordnance (fired from manned/battery voxel cannons)
        new(WeaponIds.CannonRoundShot, "Cannon Round Shot", IsShot: true, Damage: 12.0, Reach: 180f, Speed: 58f, Girth: 0.14f,
            WindUp: 0f, Lasts: 0f, Recovery: 0f, HalfArcDegrees: 0f, StartsHeight: 0.8f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null,
            Penetration: 12f, Impulse: 72f, BlastRadius: 0.54f, Power: 7.4f, Needs: Hands.None, GuardWith: Hands.None),
        new(WeaponIds.CannonShell, "Cannon Explosive Shell", IsShot: true, Damage: 9.0, Reach: 180f, Speed: 44f, Girth: 0.16f,
            WindUp: 0f, Lasts: 0f, Recovery: 0f, HalfArcDegrees: 0f, StartsHeight: 0.8f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null,
            Penetration: 0f, Impulse: 64f, BlastRadius: 3.5f, Power: 6.4f, Needs: Hands.None, GuardWith: Hands.None),
        new(WeaponIds.CannonGrapeshot, "Cannon Grapeshot", IsShot: true, Damage: 1.15, Reach: 58f, Speed: 215f, Girth: 0.045f,
            WindUp: 0f, Lasts: 0f, Recovery: 0f, HalfArcDegrees: 0f, StartsHeight: 0.8f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null,
            Penetration: 4.2f, Impulse: 14f, Needs: Hands.None, GuardWith: Hands.None),

        // Destructible black-powder kegs (chain-react via Worlds Blasts.SetsOff & ignite spreading voxel fire)
        new(WeaponIds.PowderKeg, "Black-Powder Keg", IsShot: false, Damage: 8.5, Reach: 4.2f, Speed: 0f, Girth: 0.28f,
            WindUp: 0f, Lasts: 0f, Recovery: 0f, HalfArcDegrees: 0f, StartsHeight: 0.4f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null,
            Penetration: 0f, Impulse: 56f, BlastRadius: 2.9f, Power: 5.8f, Needs: Hands.None, GuardWith: Hands.None),

        // Bare-knuckle / gloved fists (Fists.Contact = 5/30 jab, 0.20 cross, 0.30 hook)
        new(WeaponIds.FistJab, "Left Jab", IsShot: false, Damage: 0.45, Reach: 1.45f, Speed: 0f, Girth: 0.05f,
            WindUp: 5f / 30f, Lasts: 0.05f, Recovery: 0.24f, HalfArcDegrees: 24f, StartsHeight: 0.80f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),
        new(WeaponIds.FistCross, "Right Cross", IsShot: false, Damage: 0.55, Reach: 1.55f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.20f, Lasts: 0.05f, Recovery: 0.30f, HalfArcDegrees: 24f, StartsHeight: 0.80f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),
        new(WeaponIds.FistHook, "Right Hook", IsShot: false, Damage: 0.70, Reach: 1.45f, Speed: 0f, Girth: 0.05f,
            WindUp: 0.30f, Lasts: 0.06f, Recovery: 0.42f, HalfArcDegrees: 32f, StartsHeight: 0.80f, Capacity: 0, ReloadSeconds: 0f, AmmoKind: null),
    ];

    private readonly Dictionary<string, WeaponSpec> specs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> order = [];

    internal ChaosWeaponTable(IEngineContext? engine = null)
    {
        Reset();
        if (engine is not null) TryLoadFromContent(engine);
    }

    internal IReadOnlyList<WeaponSpec> All => order.Select(id => specs[id]).ToList();

    internal bool TryGet(string id, out WeaponSpec spec) => specs.TryGetValue(id, out spec!);

    internal WeaponSpec Get(string id) => specs.TryGetValue(id, out WeaponSpec? spec)
        ? spec
        : throw new KeyNotFoundException($"Unknown weapon '{id}'.");

    internal void Reset()
    {
        specs.Clear();
        order.Clear();
        foreach (WeaponSpec def in Defaults)
        {
            specs[def.Id] = def;
            order.Add(def.Id);
        }
    }

    internal string SetField(string id, string field, double value)
    {
        if (!specs.TryGetValue(id, out WeaponSpec? cur))
            return $"Unknown weapon '{id}'.";
        if (!double.IsFinite(value))
            return "Value must be a finite number.";

        WeaponSpec? updated = field.Trim().ToLowerInvariant() switch
        {
            "damage" => cur with { Damage = Math.Clamp(value, 0.1, 10.0) },
            "reach" => cur with { Reach = (float)Math.Clamp(value, 0.5, MaxReach) },
            "speed" => cur.IsShot ? cur with { Speed = (float)Math.Clamp(value, 10.0, 1400.0) } : cur,
            "penetration" when cur.IsShot => cur with { Penetration = (float)Math.Clamp(value, 0, 12) },
            "impulse" => cur with { Impulse = (float)Math.Clamp(value, 0, 50) },
            "radius" => cur with { BlastRadius = (float)Math.Clamp(value, 0, 6.0) },
            "power" => cur with { Power = (float)Math.Clamp(value, 0, 12.0) },
            "windup" => cur with { WindUp = (float)Math.Clamp(value, 0.0, 2.0) },
            "halfarc" => cur with { HalfArcDegrees = (float)Math.Clamp(value, 2.0, 90.0) },
            "reload" => cur with { ReloadSeconds = (float)Math.Clamp(value, 0.2, 20.0) },
            _ => null,
        };
        if (updated is null)
            return $"Unknown weapon field '{field}'. Use: damage, reach, speed, penetration, impulse, radius, power, windup, halfarc, reload.";

        specs[cur.Id] = updated;
        return string.Create(CultureInfo.InvariantCulture,
            $"{updated.Id}: {field}={value:0.###} (dmg={updated.Damage:0.##}, reach={updated.Reach:0.##}m, speed={updated.Speed:0.#}m/s, windUp={updated.WindUp:0.###}s, reload={updated.ReloadSeconds:0.##}s)");
    }

    internal string ToJson() => JsonSerializer.Serialize(All, ChaosTuningJson.Default.IReadOnlyListWeaponSpec);

    internal void LoadJson(string json)
    {
        WeaponSpec[]? loaded = JsonSerializer.Deserialize(json, ChaosTuningJson.Default.WeaponSpecArray);
        if (loaded is null) return;
        foreach (WeaponSpec item in loaded)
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
        string target = path ?? ResolveRepoTuningPath();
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
            // Headless tests without content/tuning/weapons.json fall back cleanly to built-in defaults.
        }
    }

    private static string ResolveRepoTuningPath()
    {
        string cwd = Environment.CurrentDirectory;
        if (!string.IsNullOrEmpty(cwd) && Directory.Exists(Path.Combine(cwd, "content")))
            return Path.Combine(cwd, "content", "tuning", "weapons.json");
        string anchor = !string.IsNullOrEmpty(AppContext.BaseDirectory) ? AppContext.BaseDirectory : cwd;
        if (!string.IsNullOrEmpty(anchor))
        {
            for (DirectoryInfo? dir = new(anchor); dir is not null; dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "content")))
                    return Path.Combine(dir.FullName, "content", "tuning", "weapons.json");
            }
            return Path.GetFullPath(Path.Combine(anchor, "..", "..", "..", "..", "..", "content", "tuning", "weapons.json"));
        }
        throw new DirectoryNotFoundException("Could not locate a writable content/tuning/weapons.json path.");
    }
}
