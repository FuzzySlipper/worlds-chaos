using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Holding;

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
    int? Cases = null,
    HeldHandsState? Grips = null,
    double ReloadAfter = 0);

/// <summary>Bridge between <see cref="ChaosArmory"/> and the player's real inventory container so weapons and reserve ammo live once in the pack.</summary>
internal interface IArmoryPack
{
    bool IsReady { get; }
    bool HasWeapon(string armoryItem);
    int AmmoCount(string ammoKind);
    bool TakeAmmo(string ammoKind, int count);
    void ReturnAmmo(string ammoKind, int count);
    void SetAmmo(string ammoKind, int count);
}

/// <summary>
/// Authoritative player weapon &amp; ammunition state across the whole world (Redgate, firing range, open country, cottage).
/// Each gun keeps its own work through interruptions. Only the selected gun can advance.
/// When bound to <see cref="IArmoryPack"/>, carried weapons and reserve ammunition are read from and mutated directly in the player's Worlds container.
/// </summary>
internal sealed class ChaosArmory
{
    internal const int RevolverCapacity = 6;
    private static readonly string[] ItemOrder = ["carbine", "pistol", "pickaxe", "sledgehammer", "bomb", "flint-pistol", "flint-rifle", "fists", "sword"];

    private readonly IArmoryPack? pack;
    private int localReserveCarbine = 24;
    private int localReserveRevolver = 36;
    private int localReserveFlint = 24;
    private bool sabreBackhand;
    private bool fistCross;

    internal ChaosArmory(ArmorySave? saved = null, IArmoryPack? pack = null)
    {
        this.pack = pack;
        Restore(saved);
    }

    internal string Selected { get; private set; } = "carbine";
    // Casting borrows the hands. The selected pack weapon and every paused
    // reload stay with the armory, including in the save.
    internal const string SpellGrip = "casting";
    internal bool SpellHands { get; private set; }
    internal string Grip => SpellHands ? SpellGrip : Selected;
    internal Action? OnStowMagic { get; set; }

    internal void SetSpellHands(bool drawn)
    {
        if (SpellHands == drawn) return;
        if (drawn) CancelReload();
        else OnStowMagic?.Invoke();
        SpellHands = drawn;
        Switch(Grip);
    }
    internal bool CarbineLoaded { get; private set; } = true;
    internal int RevolverRounds { get; private set; } = RevolverCapacity;
    internal int Chamber { get; private set; }
    internal int Cases { get; private set; } = RevolverCapacity;
    internal bool RevolverHasCases => Cases > 0;
    internal bool FlintPistolLoaded { get; private set; } = true;
    internal bool FlintRifleLoaded { get; private set; } = true;
    internal bool CarbineBayonet { get; private set; }
    internal bool FlintRifleBayonet { get; private set; }
    internal int ReserveCarbine => pack is { IsReady: true } ? pack.AmmoCount("carbine") : localReserveCarbine;
    internal int ReserveRevolver => pack is { IsReady: true } ? pack.AmmoCount("revolver") : localReserveRevolver;
    internal int ReserveFlint => pack is { IsReady: true } ? pack.AmmoCount("flintlock") : localReserveFlint;

    private readonly Dictionary<string, GunReload> reloads = new(4);
    internal HeldHands Grips { get; } = new(GripTiming.For);
    internal Action? ForgetTrigger { get; set; }
    private double reloadAfter;

    private void Switch(string item)
    {
        ForgetTrigger?.Invoke();
        Grips.Select(Hands.Right, item);
    }

    // Regrip is visible. Waiting for the previous shot or a fresh draw is not.
    internal bool InReloadPose
    {
        get
        {
            HeldHandState hand = Grips.State.Right;
            return hand.WorkNeeds != Hands.None && hand.WorkDelay <= 0 && hand.WorkRegrip <= 0
                && hand.Phase is HeldPhase.Ready or HeldPhase.Regripping;
        }
    }
    internal string? ReloadingWeapon { get; private set; }
    internal bool IsReloading => ReloadingWeapon is not null;
    internal GunReload? ReloadFor(string weapon) => reloads.TryGetValue(weapon, out var work) ? work : null;
    internal GunReload? CurrentReload => ReloadingWeapon is { } id ? ReloadFor(id) : null;
    internal float ReloadElapsed => (float)(CurrentReload?.Elapsed ?? 0);
    internal float ReloadProgress => CurrentReload?.Progress ?? 0;

    internal bool HasCarried(string item) =>
        TryNormalizeItem(item) is string norm && (norm == "fists" || pack is not { IsReady: true } || pack.HasWeapon(norm));

    internal bool TrySelect(string item, out string? error)
    {
        if (TryNormalizeItem(item) is not string norm)
        {
            error = $"Unknown item '{item}'. Use: {string.Join(", ", ItemOrder)}.";
            return false;
        }
        if (norm != "fists" && pack is { IsReady: true } && !pack.HasWeapon(norm))
        {
            error = $"You don't carry a {DisplayItemName(norm)}.";
            return false;
        }
        error = null;
        if (SpellHands) SetSpellHands(false);
        else if (norm != Selected) OnStowMagic?.Invoke();
        if (norm == Selected) return true;
        CancelReload();
        Selected = norm;
        Switch(norm);
        return true;
    }

    internal void Select(string item) => TrySelect(item, out _);

    /// <summary>Switches to bare hands if the currently selected weapon is no longer in the player's pack.</summary>
    internal bool EnsureSelectedCarried()
    {
        if (Selected == "fists" || pack is not { IsReady: true } || pack.HasWeapon(Selected)) return false;
        CancelReload();
        Selected = "fists";
        if (!SpellHands) Switch("fists");
        return true;
    }

    internal void Cycle(int delta)
    {
        int idx = Array.IndexOf(ItemOrder, Selected);
        if (idx < 0) idx = 0;
        int step = delta >= 0 ? 1 : -1;
        for (int tries = 1; tries <= ItemOrder.Length; tries++)
        {
            int next = (idx + step * tries % ItemOrder.Length + ItemOrder.Length) % ItemOrder.Length;
            string candidate = ItemOrder[next];
            if (HasCarried(candidate))
            {
                Select(candidate);
                return;
            }
        }
        Select("fists");
    }

    internal string PrimaryDeed() => Selected switch
    {
        "carbine" => WeaponIds.Carbine,
        "pistol" => WeaponIds.Revolver,
        "pickaxe" => WeaponIds.Pickaxe,
        "sledgehammer" => WeaponIds.Sledgehammer,
        "bomb" => WeaponIds.BombThrow,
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
        "sledgehammer" => WeaponIds.SledgehammerSweep,
        "bomb" => WeaponIds.BombLob,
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
        if (SpellHands) { refusal = "spell hands drawn"; return false; }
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
            case WeaponIds.BombThrow:
            case WeaponIds.BombLob:
                if (!HasCarried("bomb")) { refusal = "out of iron bombs"; return false; }
                return true;
            default:
                return true;
        }
    }

    internal void OnAttackBegan(string deed, double played)
    {
        if (IsReloading) CancelReload();
        // A shot uses the interrupted gun as it stands. Melee leaves its
        // saved work intact, including a charge already inside the barrel.
        reloads.Remove(deed);
        reloadAfter = played + GripTiming.Recoil(deed);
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
        if (SpellHands) return "Draw a weapon first.";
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

        ForgetTrigger?.Invoke();
        ReloadingWeapon = target;
        return null;
    }

    internal void CancelReload()
    {
        Grips.EndWork(Hands.Right);
        if (CurrentReload is { } work)
        {
            if (work.Elapsed == 0) reloads.Remove(work.Weapon);
            // Withdrawal closes the frame. A seated cylinder only needs
            // its catch checked on return, even after another save/load.
            else if (work.Stage == ReloadStage.Close) reloads[work.Weapon] = work with { Latched = true };
        }
        ReloadingWeapon = null;
    }

    internal void Step(float seconds, Doing? doing = null, double playedAtStart = 0)
    {
        if (seconds <= 0) return;
        // R can be pressed during ignition or a bash. Starting work while
        // the blow is still committed would immediately interrupt it.
        if (CurrentReload is { } work && !Grips.IsWorking &&
            doing?.Of(Hands.Right).Is is not (DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Guard))
        {
            float delay = Grips.ShownOf(Hands.Right) == Selected ? (float)Math.Max(0, reloadAfter - playedAtStart) : 0;
            Grips.BeginWork(Hands.Right, Hands.Both,
                regripSeconds: work.Elapsed > 0 ? GripTiming.For(Selected).RegripSeconds : 0,
                delaySeconds: delay);
        }

        HandStep hand = Grips.Step(seconds, doing).Right;
        if (hand.Swapped || playedAtStart + seconds >= reloadAfter) reloadAfter = 0;
        if (hand.Interrupted)
        {
            CancelReload();
            return;
        }
        float available = hand.WorkAvailable;
        if (available <= 0 || CurrentReload is not { } before) return;

        var after = before with { Elapsed = Math.Min(before.Duration, before.Elapsed + available) };
        // Test each irreversible crossing, in order. One step may cover all
        // of them. Pausing retains the exact position on this same timeline.
        if (before.Weapon == WeaponIds.Revolver)
        {
            if (before.CurveTime < GunReload.Eject && after.CurveTime >= GunReload.Eject)
            {
                // Keep unfired rounds from a partial cylinder.
                ReturnAmmo("revolver", RevolverRounds);
                Cases = RevolverRounds = 0;
            }
            if (before.CurveTime < GunReload.Seat && after.CurveTime >= GunReload.Seat)
            {
                int seat = Math.Min(RevolverCapacity, ReserveRevolver);
                if (seat > 0 && !TakeAmmo("revolver", seat)) seat = 0;
                Cases = RevolverRounds = seat;
                Chamber = (Chamber + 1) % RevolverCapacity;
            }
        }
        else if (before.Stage == ReloadStage.Charge && after.Stage != ReloadStage.Charge)
        {
            TakeAmmo(before.Weapon == WeaponIds.Carbine ? "carbine" : "flintlock", 1);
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
        Grips.EndWork(Hands.Right);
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
        string stage = InReloadPose && Grips.Sample(Hands.Right).IsReady ? work.Label : "readying";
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

    internal static string DisplayItemName(string item) => item switch
    {
        "carbine" or WeaponIds.Carbine => "Redgate Carbine",
        "pistol" or WeaponIds.Revolver => "Dispatch Revolver",
        "pickaxe" or WeaponIds.Pickaxe => "Pickaxe",
        "sledgehammer" or WeaponIds.Sledgehammer or WeaponIds.SledgehammerSweep => "Sapper Sledgehammer",
        "bomb" or WeaponIds.BombThrow or WeaponIds.BombLob => "Iron Bomb",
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
        ForgetTrigger?.Invoke();
        Chamber = 0;
        CarbineLoaded = true;
        RevolverRounds = RevolverCapacity;
        Cases = RevolverCapacity;
        FlintPistolLoaded = true;
        FlintRifleLoaded = true;
        SetAmmo("carbine", carbine);
        SetAmmo("revolver", revolver);
        SetAmmo("flintlock", flint);
    }

    internal void SetLoadedAndReserve(string weaponId, int loaded, int reserve)
    {
        CancelReload();
        reloads.Remove(weaponId);
        int clamped = Math.Max(0, reserve);
        switch (weaponId)
        {
            case WeaponIds.Carbine:
                CarbineLoaded = loaded > 0;
                SetAmmo("carbine", clamped);
                break;
            case WeaponIds.Revolver:
                RevolverRounds = Math.Clamp(loaded, 0, RevolverCapacity);
                Cases = RevolverRounds;
                SetAmmo("revolver", clamped);
                break;
            case WeaponIds.FlintPistol:
                FlintPistolLoaded = loaded > 0;
                SetAmmo("flintlock", clamped);
                break;
            case WeaponIds.FlintRifle:
                FlintRifleLoaded = loaded > 0;
                SetAmmo("flintlock", clamped);
                break;
        }
    }

    private bool TakeAmmo(string kind, int count)
    {
        if (count <= 0) return true;
        if (pack is { IsReady: true }) return pack.TakeAmmo(kind, count);
        switch (kind)
        {
            case "carbine":
                if (localReserveCarbine < count) return false;
                localReserveCarbine -= count;
                return true;
            case "revolver":
                if (localReserveRevolver < count) return false;
                localReserveRevolver -= count;
                return true;
            default:
                if (localReserveFlint < count) return false;
                localReserveFlint -= count;
                return true;
        }
    }

    private void ReturnAmmo(string kind, int count)
    {
        if (count <= 0) return;
        if (pack is { IsReady: true }) { pack.ReturnAmmo(kind, count); return; }
        switch (kind)
        {
            case "carbine": localReserveCarbine += count; break;
            case "revolver": localReserveRevolver += count; break;
            default: localReserveFlint += count; break;
        }
    }

    private void SetAmmo(string kind, int count)
    {
        int clamped = Math.Max(0, count);
        if (pack is { IsReady: true }) { pack.SetAmmo(kind, clamped); return; }
        switch (kind)
        {
            case "carbine": localReserveCarbine = clamped; break;
            case "revolver": localReserveRevolver = clamped; break;
            default: localReserveFlint = clamped; break;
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
        ReloadingWeapon, Chamber, Cases, Grips.State, reloadAfter);

    internal void Restore(ArmorySave? saved)
    {
        SpellHands = false;
        ForgetTrigger?.Invoke();
        reloadAfter = saved?.ReloadAfter ?? 0;
        ReloadingWeapon = null;
        reloads.Clear();
        Chamber = 0;
        if (saved is null)
        {
            Selected = "carbine";
            CarbineLoaded = true;
            RevolverRounds = RevolverCapacity;
            Cases = RevolverCapacity;
            FlintPistolLoaded = true;
            FlintRifleLoaded = true;
            CarbineBayonet = false;
            FlintRifleBayonet = false;
            localReserveCarbine = 24;
            localReserveRevolver = 36;
            localReserveFlint = 24;
            EnsureSelectedCarried();
            Grips.Equip(Hands.Right, Selected);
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
        localReserveCarbine = Math.Max(0, saved.ReserveCarbine);
        localReserveRevolver = Math.Max(0, saved.ReserveRevolver);
        localReserveFlint = Math.Max(0, saved.ReserveFlint);
        EnsureSelectedCarried();
        if (saved.Grips is HeldHandsState grips && grips.Right.Requested is not null)
        {
            Grips.Restore(grips, item => item == SpellGrip || HasCarried(item));
            // Spell hands are stowed on load. Reverse a partial draw from
            // its saved height, without replaying the draw or any press.
            if (Grips.RequestedOf(Hands.Right) != Selected) Grips.Select(Hands.Right, Selected);
        }
        else Grips.Equip(Hands.Right, Selected);
        if (saved.Reloads is { } progress)
            foreach (var work in progress) reloads[work.Weapon] = work;
        if (saved.ActiveReload == PrimaryDeed() && reloads.ContainsKey(saved.ActiveReload))
            ReloadingWeapon = saved.ActiveReload;
        else Grips.EndWork(Hands.Right);
    }

    private static string? TryNormalizeItem(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "carbine" => "carbine",
        "pistol" or "revolver" => "pistol",
        "pickaxe" or "pick" => "pickaxe",
        "sledgehammer" or "sledge" or "hammer" => "sledgehammer",
        "bomb" or "bombs" or "grenade" or "grenades" => "bomb",
        "flint-pistol" or "flintpistol" => "flint-pistol",
        "flint-rifle" or "flintrifle" => "flint-rifle",
        "fists" or "fist" or "unarmed" => "fists",
        "sword" or "sabre" => "sword",
        _ => null,
    };

    private static string NormalizeItem(string raw) => TryNormalizeItem(raw) ?? "carbine";
}
