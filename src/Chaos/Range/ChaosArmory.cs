using System.Globalization;

namespace Chaos.Range;

/// <summary>Serializable snapshot of what is loaded in each weapon, reserves, bayonets, and selected item.</summary>
internal sealed record ArmorySave(
    string Selected = "carbine",
    bool CarbineLoaded = true,
    int RevolverRounds = 6,
    bool RevolverHasCases = true,
    bool FlintPistolLoaded = true,
    bool FlintRifleLoaded = true,
    bool CarbineBayonet = false,
    bool FlintRifleBayonet = false,
    int ReserveCarbine = 24,
    int ReserveRevolver = 36,
    int ReserveFlint = 24,
    GunReload[]? Reloads = null,
    string? ActiveReload = null,
    int Chamber = 0,
    int? Cases = null);

/// <summary>
/// Authoritative player weapon &amp; ammunition state across the whole world (Redgate, firing range, open country, cottage).
/// Each gun keeps its own work through interruptions. Only the selected gun can advance.
/// </summary>
internal sealed class ChaosArmory
{
    internal const int RevolverCapacity = 6;
    private static readonly string[] ItemOrder = ["carbine", "pistol", "pickaxe", "flint-pistol", "flint-rifle", "fists", "sword"];

    private bool sabreBackhand;
    private bool fistCross;

    internal ChaosArmory(ArmorySave? saved = null) => Restore(saved);

    internal string Selected { get; private set; } = "carbine";
    internal bool CarbineLoaded { get; private set; } = true;
    internal int RevolverRounds { get; private set; } = RevolverCapacity;
    internal int Chamber { get; private set; }
    internal int Cases { get; private set; } = RevolverCapacity;
    internal bool RevolverHasCases => Cases > 0;
    internal bool FlintPistolLoaded { get; private set; } = true;
    internal bool FlintRifleLoaded { get; private set; } = true;
    internal bool CarbineBayonet { get; private set; }
    internal bool FlintRifleBayonet { get; private set; }
    internal int ReserveCarbine { get; private set; } = 24;
    internal int ReserveRevolver { get; private set; } = 36;
    internal int ReserveFlint { get; private set; } = 24;

    private readonly Dictionary<string, GunReload> reloads = new(4);
    internal WeaponHandling Handling { get; } = new();
    internal string? ReloadingWeapon { get; private set; }
    internal bool IsReloading => ReloadingWeapon is not null;
    internal GunReload? ReloadFor(string weapon) => reloads.TryGetValue(weapon, out var work) ? work : null;
    internal GunReload? CurrentReload => ReloadingWeapon is { } id ? ReloadFor(id) : null;
    internal float ReloadElapsed => (float)(CurrentReload?.Elapsed ?? 0);
    internal float ReloadProgress => CurrentReload?.Progress ?? 0;

    internal bool TrySelect(string item, out string? error)
    {
        if (TryNormalizeItem(item) is not string norm)
        {
            error = $"Unknown item '{item}'. Use: {string.Join(", ", ItemOrder)}.";
            return false;
        }
        error = null;
        if (norm == Selected) return true;
        CancelReload();
        Selected = norm;
        Handling.Switch(norm);
        return true;
    }

    internal void Select(string item) => TrySelect(item, out _);

    internal void Cycle(int delta)
    {
        int idx = Array.IndexOf(ItemOrder, Selected);
        if (idx < 0) idx = 0;
        int next = (idx + delta % ItemOrder.Length + ItemOrder.Length) % ItemOrder.Length;
        Select(ItemOrder[next]);
    }

    internal string PrimaryDeed() => Selected switch
    {
        "carbine" => WeaponIds.Carbine,
        "pistol" => WeaponIds.Revolver,
        "pickaxe" => WeaponIds.Pickaxe,
        "flint-pistol" => WeaponIds.FlintPistol,
        "flint-rifle" => WeaponIds.FlintRifle,
        "fists" => fistCross ? WeaponIds.FistCross : WeaponIds.FistJab,
        "sword" => sabreBackhand ? WeaponIds.SabreBackhand : WeaponIds.SabreForehand,
        _ => WeaponIds.Carbine,
    };

    internal string MeleeDeed() => Selected switch
    {
        "carbine" => CarbineBayonet ? WeaponIds.CarbineBayonet : WeaponIds.CarbineStock,
        "pistol" => WeaponIds.RevolverWhip,
        "flint-pistol" => WeaponIds.FlintPistolWhip,
        "flint-rifle" => FlintRifleBayonet ? WeaponIds.FlintRifleBayonet : WeaponIds.FlintRifleStock,
        "fists" => WeaponIds.FistHook,
        "sword" => WeaponIds.SabreThrust,
        "pickaxe" => WeaponIds.Pickaxe,
        _ => WeaponIds.CarbineStock,
    };

    internal int LoadedFor(string deed) => deed switch
    {
        WeaponIds.Carbine => CarbineLoaded ? 1 : 0,
        WeaponIds.Revolver => RevolverRounds,
        WeaponIds.FlintPistol => FlintPistolLoaded ? 1 : 0,
        WeaponIds.FlintRifle => FlintRifleLoaded ? 1 : 0,
        _ => 0,
    };

    internal int ReserveFor(string deed) => deed switch
    {
        WeaponIds.Carbine => ReserveCarbine,
        WeaponIds.Revolver => ReserveRevolver,
        WeaponIds.FlintPistol or WeaponIds.FlintRifle => ReserveFlint,
        _ => 0,
    };

    // A shared flintlock pouch can run dry while the other gun is holstered.
    // A charge which already entered a barrel belongs to that weapon.
    private bool NeedsCartridge(GunReload work) => work.Stage == ReloadStage.Charge && ReserveFor(work.Weapon) == 0;

    internal bool CanBegin(string deed, out string? refusal)
    {
        refusal = null;
        if (ReloadingWeapon == deed)
        {
            refusal = "reloading";
            return false;
        }
        if (ReloadFor(deed) is { } work && LoadedFor(deed) == 0 && !NeedsCartridge(work))
        {
            refusal = "reload paused (R to resume)";
            return false;
        }
        switch (deed)
        {
            case WeaponIds.Carbine:
                if (!CarbineLoaded) { refusal = ReserveCarbine > 0 ? "unloaded (reload)" : "out of shot"; return false; }
                return true;
            case WeaponIds.Revolver:
                if (RevolverRounds <= 0) { refusal = ReserveRevolver > 0 ? "empty cylinder (reload)" : "out of shot"; return false; }
                return true;
            case WeaponIds.FlintPistol:
                if (!FlintPistolLoaded) { refusal = ReserveFlint > 0 ? "unloaded (reload)" : "out of shot"; return false; }
                return true;
            case WeaponIds.FlintRifle:
                if (!FlintRifleLoaded) { refusal = ReserveFlint > 0 ? "unloaded (reload)" : "out of shot"; return false; }
                return true;
            case WeaponIds.CarbineBayonet:
                if (!CarbineBayonet) { refusal = "no bayonet"; return false; }
                return true;
            case WeaponIds.FlintRifleBayonet:
                if (!FlintRifleBayonet) { refusal = "no bayonet"; return false; }
                return true;
            default:
                return true;
        }
    }

    internal void OnAttackBegan(string deed, WeaponSpec spec)
    {
        if (IsReloading) CancelReload();
        // A shot uses the interrupted gun as it stands. Melee leaves its
        // saved work intact, including a charge already inside the barrel.
        reloads.Remove(deed);
        Handling.Began(spec);
        switch (deed)
        {
            case WeaponIds.Carbine:
                CarbineLoaded = false;
                break;
            case WeaponIds.Revolver:
                if (RevolverRounds > 0) RevolverRounds--;
                Chamber = (Chamber + 1) % RevolverCapacity;
                break;
            case WeaponIds.FlintPistol:
                FlintPistolLoaded = false;
                break;
            case WeaponIds.FlintRifle:
                FlintRifleLoaded = false;
                break;
            case WeaponIds.SabreForehand:
                sabreBackhand = true;
                break;
            case WeaponIds.SabreBackhand:
                sabreBackhand = false;
                break;
            case WeaponIds.FistJab:
                fistCross = true;
                break;
            case WeaponIds.FistCross:
                fistCross = false;
                break;
        }
    }

    internal string? BeginReload(ChaosWeaponTable table)
    {
        string target = PrimaryDeed();
        if (ReloadingWeapon is not null) return "Already reloading.";

        WeaponSpec spec = table.Get(target);
        if (spec.Capacity <= 0) return "Nothing to reload.";

        if (!reloads.TryGetValue(target, out var saved))
        {
            if (LoadedFor(target) >= spec.Capacity) return $"{spec.Label} is already loaded.";
            if (ReserveFor(target) <= 0) return $"No reserve rounds left for {spec.Label}.";
            reloads[target] = new(target, MathF.Max(.1f, spec.ReloadSeconds));
        }
        else if (NeedsCartridge(saved))
        {
            return $"No reserve rounds left for {spec.Label}.";
        }

        Handling.StartReload(saved.Elapsed > 0);
        ReloadingWeapon = target;
        return null;
    }

    internal void CancelReload()
    {
        if (CurrentReload is { } work)
        {
            if (work.Elapsed == 0) reloads.Remove(work.Weapon);
            // Withdrawal closes the frame. A seated cylinder only needs
            // its catch checked on return, even after another save/load.
            else if (work.Stage == ReloadStage.Close) reloads[work.Weapon] = work with { Latched = true };
        }
        ReloadingWeapon = null;
    }

    internal void Step(float seconds)
    {
        if (seconds <= 0) return;
        float available = Handling.Step(seconds);
        if (available <= 0 || CurrentReload is not { } before) return;

        var after = before with { Elapsed = Math.Min(before.Duration, before.Elapsed + available) };
        // Test each irreversible crossing, in order. One step may cover all
        // of them. Pausing retains the exact position on this same timeline.
        if (before.Weapon == WeaponIds.Revolver)
        {
            if (before.CurveTime < GunReload.Eject && after.CurveTime >= GunReload.Eject)
            {
                // Keep unfired rounds from a partial cylinder.
                ReserveRevolver += RevolverRounds;
                Cases = RevolverRounds = 0;
            }
            if (before.CurveTime < GunReload.Seat && after.CurveTime >= GunReload.Seat)
            {
                Cases = RevolverRounds = Math.Min(RevolverCapacity, ReserveRevolver);
                ReserveRevolver -= RevolverRounds;
                Chamber = (Chamber + 1) % RevolverCapacity;
            }
        }
        else if (before.Stage == ReloadStage.Charge && after.Stage != ReloadStage.Charge)
        {
            if (before.Weapon == WeaponIds.Carbine) ReserveCarbine--;
            else ReserveFlint--;
        }

        if (after.Elapsed < after.Duration)
        {
            reloads[after.Weapon] = after;
            return;
        }

        switch (after.Weapon)
        {
            case WeaponIds.Carbine: CarbineLoaded = true; break;
            case WeaponIds.FlintPistol: FlintPistolLoaded = true; break;
            case WeaponIds.FlintRifle: FlintRifleLoaded = true; break;
        }
        reloads.Remove(after.Weapon);
        ReloadingWeapon = null;
    }

    internal (bool Changed, bool Mounted, string Message) ToggleBayonet(string? weaponId = null)
    {
        string target = weaponId ?? Selected;
        if (target is "carbine" or WeaponIds.Carbine)
        {
            CarbineBayonet = !CarbineBayonet;
            return (true, CarbineBayonet, $"Carbine bayonet {(CarbineBayonet ? "mounted" : "removed")}.");
        }
        if (target is "flint-rifle" or WeaponIds.FlintRifle)
        {
            FlintRifleBayonet = !FlintRifleBayonet;
            return (true, FlintRifleBayonet, $"Flintlock rifle bayonet {(FlintRifleBayonet ? "mounted" : "removed")}.");
        }
        return (false, false, $"{DisplayItemName(target)} has no bayonet lug.");
    }

    internal string ReloadStatus(ChaosWeaponTable table)
    {
        if (CurrentReload is not { } work) return "";
        string label = table.TryGet(work.Weapon, out WeaponSpec spec) ? spec.Label : work.Weapon;
        string stage = Handling.CanReload && Handling.Grip == 1 ? work.Label : "readying";
        return string.Create(CultureInfo.InvariantCulture,
            $"Reloading {label} — {stage} · {work.Progress * 100:0}% ({work.Duration - work.Elapsed:0.0} s left) · R pause");
    }

    internal string ResumeHint
    {
        get
        {
            if (IsReloading || ReloadFor(PrimaryDeed()) is not { } work) return "";
            if (NeedsCartridge(work)) return "Reload paused · no reserve rounds";
            return string.Create(CultureInfo.InvariantCulture, $"R resume reload · {work.Label} · {work.Progress * 100:0}%");
        }
    }

    private static string DisplayItemName(string item) => item switch
    {
        "carbine" or WeaponIds.Carbine => "Redgate Carbine",
        "pistol" or WeaponIds.Revolver => "Dispatch Revolver",
        "pickaxe" or WeaponIds.Pickaxe => "Pickaxe",
        "flint-pistol" or WeaponIds.FlintPistol => "Flintlock Pistol",
        "flint-rifle" or WeaponIds.FlintRifle => "Flintlock Rifle",
        "fists" => "Fists",
        "sword" => "Sabre",
        _ => item,
    };

    internal void Restock(int carbine = 24, int revolver = 36, int flint = 24)
    {
        CancelReload();
        reloads.Clear();
        Handling.ClearBuffer();
        Chamber = 0;
        CarbineLoaded = true;
        RevolverRounds = RevolverCapacity;
        Cases = RevolverCapacity;
        FlintPistolLoaded = true;
        FlintRifleLoaded = true;
        ReserveCarbine = carbine;
        ReserveRevolver = revolver;
        ReserveFlint = flint;
    }

    internal void SetLoadedAndReserve(string weaponId, int loaded, int reserve)
    {
        CancelReload();
        reloads.Remove(weaponId);
        switch (weaponId)
        {
            case WeaponIds.Carbine:
                CarbineLoaded = loaded > 0;
                ReserveCarbine = Math.Max(0, reserve);
                break;
            case WeaponIds.Revolver:
                RevolverRounds = Math.Clamp(loaded, 0, RevolverCapacity);
                Cases = RevolverRounds;
                ReserveRevolver = Math.Max(0, reserve);
                break;
            case WeaponIds.FlintPistol:
                FlintPistolLoaded = loaded > 0;
                ReserveFlint = Math.Max(0, reserve);
                break;
            case WeaponIds.FlintRifle:
                FlintRifleLoaded = loaded > 0;
                ReserveFlint = Math.Max(0, reserve);
                break;
        }
    }

    internal string Summary()
    {
        string reload = IsReloading ? $" [reloading {ReloadingWeapon} {ReloadProgress * 100:0}%]" : "";
        return string.Create(CultureInfo.InvariantCulture,
            $"Held: {Selected} · Carbine {(CarbineLoaded ? 1 : 0)}/1 (+{ReserveCarbine}, bayo={(CarbineBayonet ? "on" : "off")}) · Revolver {RevolverRounds}/6 (+{ReserveRevolver}) · Flint P:{(FlintPistolLoaded ? 1 : 0)}/1 R:{(FlintRifleLoaded ? 1 : 0)}/1 (+{ReserveFlint}, bayo={(FlintRifleBayonet ? "on" : "off")}){reload}");
    }

    internal ArmorySave Save() => new(
        Selected,
        CarbineLoaded,
        RevolverRounds,
        RevolverHasCases,
        FlintPistolLoaded,
        FlintRifleLoaded,
        CarbineBayonet,
        FlintRifleBayonet,
        ReserveCarbine,
        ReserveRevolver,
        ReserveFlint,
        reloads.Count == 0 ? null : reloads.Values.ToArray(),
        ReloadingWeapon, Chamber, Cases);

    internal void Restore(ArmorySave? saved)
    {
        ReloadingWeapon = null;
        reloads.Clear();
        Chamber = 0;
        if (saved is null)
        {
            Selected = "carbine";
            Handling.Equip(Selected);
            CarbineLoaded = true;
            RevolverRounds = RevolverCapacity;
            Cases = RevolverCapacity;
            FlintPistolLoaded = true;
            FlintRifleLoaded = true;
            CarbineBayonet = false;
            FlintRifleBayonet = false;
            ReserveCarbine = 24;
            ReserveRevolver = 36;
            ReserveFlint = 24;
            return;
        }

        Selected = NormalizeItem(saved.Selected);
        CarbineLoaded = saved.CarbineLoaded;
        RevolverRounds = Math.Clamp(saved.RevolverRounds, 0, RevolverCapacity);
        Cases = Math.Clamp(saved.Cases ?? (saved.RevolverHasCases ? RevolverCapacity : 0), RevolverRounds, RevolverCapacity);
        Chamber = saved.Chamber % RevolverCapacity;
        FlintPistolLoaded = saved.FlintPistolLoaded;
        FlintRifleLoaded = saved.FlintRifleLoaded;
        CarbineBayonet = saved.CarbineBayonet;
        FlintRifleBayonet = saved.FlintRifleBayonet;
        ReserveCarbine = Math.Max(0, saved.ReserveCarbine);
        ReserveRevolver = Math.Max(0, saved.ReserveRevolver);
        ReserveFlint = Math.Max(0, saved.ReserveFlint);
        Handling.Equip(Selected);
        if (saved.Reloads is { } progress)
            foreach (var work in progress) reloads[work.Weapon] = work;
        if (saved.ActiveReload == PrimaryDeed() && reloads.ContainsKey(saved.ActiveReload))
            ReloadingWeapon = saved.ActiveReload;
    }

    private static string? TryNormalizeItem(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "carbine" => "carbine",
        "pistol" or "revolver" => "pistol",
        "pickaxe" or "pick" => "pickaxe",
        "flint-pistol" or "flintpistol" => "flint-pistol",
        "flint-rifle" or "flintrifle" => "flint-rifle",
        "fists" or "fist" or "unarmed" => "fists",
        "sword" or "sabre" => "sword",
        _ => null,
    };

    private static string NormalizeItem(string raw) => TryNormalizeItem(raw) ?? "carbine";
}
