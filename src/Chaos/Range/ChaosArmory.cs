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
    int ReserveFlint = 24);

/// <summary>
/// Authoritative player weapon &amp; ammunition state across the whole world (Redgate, firing range, open country, cottage).
/// Rounds count, reloads take real time and can be interrupted before seating, and everything loaded in each weapon is saved.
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
    internal bool RevolverHasCases { get; private set; } = true;
    internal bool FlintPistolLoaded { get; private set; } = true;
    internal bool FlintRifleLoaded { get; private set; } = true;
    internal bool CarbineBayonet { get; private set; }
    internal bool FlintRifleBayonet { get; private set; }
    internal int ReserveCarbine { get; private set; } = 24;
    internal int ReserveRevolver { get; private set; } = 36;
    internal int ReserveFlint { get; private set; } = 24;

    internal string? ReloadingWeapon { get; private set; }
    internal float ReloadElapsed { get; private set; }
    internal float ReloadDuration { get; private set; }
    internal bool ReloadEjected { get; private set; }
    internal bool LastReloadCancelled { get; private set; }
    internal bool IsReloading => ReloadingWeapon is not null;
    internal float ReloadProgress => ReloadDuration > 0f ? Math.Clamp(ReloadElapsed / ReloadDuration, 0f, 1f) : 0f;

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

    internal bool CanBegin(string deed, out string? refusal)
    {
        refusal = null;
        if (ReloadingWeapon == deed)
        {
            refusal = "reloading";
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
        if (ReloadingWeapon is not null && ReloadingWeapon != deed) CancelReload();
        switch (deed)
        {
            case WeaponIds.Carbine:
                CarbineLoaded = false;
                break;
            case WeaponIds.Revolver:
                if (RevolverRounds > 0) RevolverRounds--;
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

    internal string? BeginReload(ChaosWeaponTable table, string? weaponId = null)
    {
        string target = weaponId ?? Selected switch
        {
            "carbine" => WeaponIds.Carbine,
            "pistol" => WeaponIds.Revolver,
            "flint-pistol" => WeaponIds.FlintPistol,
            "flint-rifle" => WeaponIds.FlintRifle,
            _ => "",
        };
        if (string.IsNullOrEmpty(target)) return "Nothing to reload.";
        if (ReloadingWeapon is not null) return "Already reloading.";

        WeaponSpec spec = table.Get(target);
        if (spec.Capacity <= 0) return $"{spec.Label} does not reload.";

        int loaded = LoadedFor(target);
        if (loaded >= spec.Capacity) return $"{spec.Label} is already loaded.";
        if (ReserveFor(target) <= 0) return $"No reserve rounds left for {spec.Label}.";

        ReloadingWeapon = target;
        ReloadElapsed = 0f;
        ReloadDuration = MathF.Max(0.1f, spec.ReloadSeconds);
        ReloadEjected = false;
        LastReloadCancelled = false;
        return null;
    }

    internal void CancelReload()
    {
        if (ReloadingWeapon is not null) LastReloadCancelled = true;
        ClearReloadState();
    }

    private void ClearReloadState()
    {
        ReloadingWeapon = null;
        ReloadElapsed = 0f;
        ReloadDuration = 0f;
        ReloadEjected = false;
    }

    internal void Step(float seconds)
    {
        if (ReloadingWeapon is null || seconds <= 0f) return;
        ReloadElapsed += seconds;

        // Revolver ejects brass partway through the break-open reload; cancelling after eject leaves chambers empty.
        if (ReloadingWeapon == WeaponIds.Revolver && !ReloadEjected && ReloadElapsed >= ReloadDuration * 0.45f)
        {
            ReloadEjected = true;
            RevolverHasCases = false;
            RevolverRounds = 0;
        }

        if (ReloadElapsed < ReloadDuration) return;

        string finished = ReloadingWeapon;
        LastReloadCancelled = false;
        ClearReloadState();
        switch (finished)
        {
            case WeaponIds.Carbine when ReserveCarbine > 0:
                ReserveCarbine--;
                CarbineLoaded = true;
                break;
            case WeaponIds.Revolver when ReserveRevolver > 0:
                int take = Math.Min(RevolverCapacity, ReserveRevolver);
                ReserveRevolver -= take;
                RevolverRounds = take;
                RevolverHasCases = true;
                break;
            case WeaponIds.FlintPistol when ReserveFlint > 0:
                ReserveFlint--;
                FlintPistolLoaded = true;
                break;
            case WeaponIds.FlintRifle when ReserveFlint > 0:
                ReserveFlint--;
                FlintRifleLoaded = true;
                break;
        }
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
        if (ReloadingWeapon is null) return "";
        string label = table.TryGet(ReloadingWeapon, out WeaponSpec spec) ? spec.Label : ReloadingWeapon;
        float left = MathF.Max(0f, ReloadDuration - ReloadElapsed);
        return string.Create(CultureInfo.InvariantCulture,
            $"Reloading {label} — {ReloadProgress * 100:0}% ({left:0.0} s left) · R cancel");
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
        CarbineLoaded = true;
        RevolverRounds = RevolverCapacity;
        RevolverHasCases = true;
        FlintPistolLoaded = true;
        FlintRifleLoaded = true;
        ReserveCarbine = carbine;
        ReserveRevolver = revolver;
        ReserveFlint = flint;
    }

    internal void SetLoadedAndReserve(string weaponId, int loaded, int reserve)
    {
        CancelReload();
        switch (weaponId)
        {
            case WeaponIds.Carbine:
                CarbineLoaded = loaded > 0;
                ReserveCarbine = Math.Max(0, reserve);
                break;
            case WeaponIds.Revolver:
                RevolverRounds = Math.Clamp(loaded, 0, RevolverCapacity);
                RevolverHasCases = RevolverRounds > 0;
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
        ReserveFlint);

    internal void Restore(ArmorySave? saved)
    {
        CancelReload();
        if (saved is null)
        {
            Selected = "carbine";
            CarbineLoaded = true;
            RevolverRounds = RevolverCapacity;
            RevolverHasCases = true;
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
        RevolverHasCases = saved.RevolverHasCases;
        FlintPistolLoaded = saved.FlintPistolLoaded;
        FlintRifleLoaded = saved.FlintRifleLoaded;
        CarbineBayonet = saved.CarbineBayonet;
        FlintRifleBayonet = saved.FlintRifleBayonet;
        ReserveCarbine = Math.Max(0, saved.ReserveCarbine);
        ReserveRevolver = Math.Max(0, saved.ReserveRevolver);
        ReserveFlint = Math.Max(0, saved.ReserveFlint);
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
