using System.Globalization;
using System.Numerics;
using Chaos.World;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Places;

namespace Chaos.Range;

/// <summary>Structured classification of why a shot or melee blow missed or did not fire.</summary>
internal enum ChaosStrikeOutcome
{
    HitActor,
    HitTarget,
    HitBody,
    CutVoxels,
    Guarded,
    Wall,
    BeyondReadyGround,
    OutOfReach,
    Refused,
}

/// <summary>One recorded shot or melee blow for the Range developer page and diagnostics.</summary>
internal sealed record ChaosStrikeEntry(
    int Number,
    double AtSeconds,
    string Weapon,
    bool IsShot,
    ChaosStrikeOutcome Outcome,
    string Summary);

/// <summary>
/// Keeps the last 40 shots and melee blows with why each one hit, missed, hit a wall, went beyond ready ground, or was refused.
/// </summary>
internal sealed class ChaosStrikeLog
{
    internal const int MaxEntries = 40;

    private readonly List<ChaosStrikeEntry> entries = [];
    private string activeWeapon = "";
    private bool activeIsShot;
    private float activeReach;
    private bool activeHit;
    private int nextNumber;

    internal bool IsOn { get; private set; } = true;
    internal IReadOnlyList<ChaosStrikeEntry> Entries => entries;
    internal ChaosStrikeEntry? Last => entries.Count > 0 ? entries[^1] : null;

    internal void Switch(bool on)
    {
        IsOn = on;
        if (!on) entries.Clear();
    }

    internal void Clear() => entries.Clear();

    internal void NoteAttempt(string weapon, bool isShot, float reach)
    {
        activeWeapon = weapon;
        activeIsShot = isShot;
        activeReach = reach;
        activeHit = false;
    }

    internal void RecordHitActor(double clockNow, string weapon, bool isShot, string targetName, double damage, Fate fateAfter)
    {
        activeHit = true;
        string down = fateAfter != Fate.Alive ? $" ({fateAfter.ToString().ToLowerInvariant()})" : "";
        Add(clockNow, weapon, isShot, ChaosStrikeOutcome.HitActor,
            string.Create(CultureInfo.InvariantCulture, $"hit {targetName} for {damage:0.#} hp{down}"));
    }

    internal void RecordContact(double clockNow, MeleeContact hit)
    {
        activeHit = true;
        var outcome = hit.Loose ? ChaosStrikeOutcome.HitBody :
            hit.Removed > 0 ? ChaosStrikeOutcome.CutVoxels : ChaosStrikeOutcome.Wall;
        string result = hit.Loose ? "struck a loose body" :
            hit.Removed > 0 ? $"cut {hit.Removed} voxels" : "stopped by solid material";
        Add(clockNow, hit.Deed, false, outcome, result);
    }

    internal void RecordCase(double clockNow, string weapon, in BallHit hit)
    {
        activeHit = true;
        string result = hit.Split ? "split a case" : "hit a case";
        Add(clockNow, weapon, true, ChaosStrikeOutcome.HitBody,
            $"{result} · {hit.Force:P0} force" + (hit.ExitDistance > 0 ? " · through" : ""));
    }

    internal void RecordBreach(double clockNow, string weapon, in Breach cut)
    {
        activeHit = true;
        Add(clockNow, weapon, true, ChaosStrikeOutcome.CutVoxels,
            $"{cut.Material} · {cut.Removed} cubes" + (cut.ExitDistance > 0 ? $" · through {cut.ExitDistance:0.00} m" : " · stopped"));
    }

    internal void RecordHitTarget(double clockNow, string weapon, bool isShot, string targetName)
    {
        activeHit = true;
        Add(clockNow, weapon, isShot, ChaosStrikeOutcome.HitTarget, $"hit {targetName}");
    }

    internal void RecordGuarded(double clockNow, string weapon, string defenderName, bool parried)
    {
        activeHit = true;
        Add(clockNow, weapon, false, ChaosStrikeOutcome.Guarded,
            parried ? $"parried by {defenderName} (striker open)" : $"guarded by {defenderName}");
    }

    internal void RecordShotEnd(double clockNow, in ShotEnd end)
    {
        if (!IsOn) return;
        string weapon = end.Shot.Attack.Name;
        switch (end.On)
        {
            case EndedOn.NoGround:
                Add(clockNow, weapon, true, ChaosStrikeOutcome.BeyondReadyGround,
                    string.Create(CultureInfo.InvariantCulture, $"beyond ready ground at {end.Shot.Gone:0.0} m (not a clean miss)"));
                break;
            case EndedOn.Wall when end.Wall?.Kind != SpatialHitKind.Voxel || !activeHit:
                string solid = end.Wall is { Kind: SpatialHitKind.Entity } ? "wall or gate" : "terrain or wall";
                Add(clockNow, weapon, true, ChaosStrikeOutcome.Wall,
                    string.Create(CultureInfo.InvariantCulture, $"stopped by {solid} at {end.Shot.Gone:0.0} m"));
                break;
            case EndedOn.Reach when !activeHit:
                Add(clockNow, weapon, true, ChaosStrikeOutcome.OutOfReach,
                    string.Create(CultureInfo.InvariantCulture, $"flew full reach ({end.Shot.Attack.Reach:0.#} m) without hitting"));
                break;
            case EndedOn.Somebody when !activeHit:
                Add(clockNow, weapon, true, ChaosStrikeOutcome.OutOfReach, "met someone already down");
                break;
        }
    }

    internal void RecordBlast(double clockNow, string weapon, string name, in BombDetonation blast)
    {
        if (!IsOn) return;
        ChaosStrikeOutcome outcome = blast.RemovedVoxels > 0
            ? ChaosStrikeOutcome.CutVoxels
            : (blast.ActorsHit > 0 ? ChaosStrikeOutcome.HitActor : ChaosStrikeOutcome.HitTarget);
        // A short lob and a full throw are the same iron bomb in the log.
        if (weapon == WeaponIds.BombLob) weapon = WeaponIds.BombThrow;
        Add(clockNow, weapon, isShot: false, outcome,
            string.Create(CultureInfo.InvariantCulture, $"{name} blasted {blast.RemovedVoxels} cubes (r={blast.BlastRadius:0.#} m, {blast.ActorsHit} hit, {blast.CratesBroken} crates)"));
    }

    internal void RecordNews(double clockNow, in News news)
    {
        if (!IsOn) return;
        if (news.Kind == NewsKind.Refused)
        {
            string why = string.IsNullOrWhiteSpace(news.Why) ? "refused" : news.Why;
            Add(clockNow, activeWeapon, activeIsShot, ChaosStrikeOutcome.Refused, $"refused: {why}");
            return;
        }
        if (news.Kind == NewsKind.Lost)
        {
            // Shots reaching unready ground are logged authoritatively in RecordShotEnd(EndedOn.NoGround).
            return;
        }
        if (news.Kind != NewsKind.Missed || activeHit || activeIsShot || WeaponIds.IsBomb(activeWeapon)) return;

        Add(clockNow, activeWeapon, false, ChaosStrikeOutcome.OutOfReach,
            string.Create(CultureInfo.InvariantCulture, $"missed (nothing hit within {activeReach:0.#} m)"));
    }

    private void Add(double clockNow, string weapon, bool isShot, ChaosStrikeOutcome outcome, string summary)
    {
        if (!IsOn) return;
        if (entries.Count >= MaxEntries) entries.RemoveAt(0);
        entries.Add(new ChaosStrikeEntry(++nextNumber, clockNow, weapon, isShot, outcome, summary));
    }
}

/// <summary>
/// Developer commands and <see cref="DeveloperPage"/> for the firing range, weapon tuning sliders,
/// ammo/reloads, and shot/blow miss readouts (no new hotkeys — mounted inside the existing developer shell).
/// </summary>
internal sealed partial class ChaosRangeDebugModule(
    Func<ChaosWorld> getWorld,
    Action jumpToRange,
    Action<string>? notify = null,
    Func<ChaosCountryArms?>? getArms = null) : IDebugCommandModule
{
    private string selectedWeapon = WeaponIds.Carbine;
    private string selectedSoldierBlow = SoldierBlowIds.SabreFromRight;

    internal DeveloperPage BuildRangePage() => new("range", "Range", page =>
    {
        ChaosWorld world = getWorld();
        ChaosArmory armory = world.Armory;
        ChaosWeaponTable weapons = world.Weapons;
        ChaosRange range = world.Range;
        ChaosStrikeLog log = world.Blows;

        page.Says(armory.Summary());
        page.Button("Start mage duel", "range.mage.start", "Fight with your current weapon. The gold ward stops magic but lets bullets through.");
        page.Button("Jump to firing range", "range.goto", "Moves to the 32 m east & diagonal firing point.");
        page.Button("Shoot loose cases", "chaos.goto powder", "Equip the carbine and reset the Northbank wharf cases.");
        page.Button("Shoot through oak", "chaos.goto penetration", "Stand at the Northbank loading door with a carbine.");
        page.Button("Face customs door", "chaos.goto customs-door", "Stand outside the real Winter Porte customs house. Shots leave permanent holes.");
        page.Button("Repair loading door", "range.repair", "Restore only missing door voxels at Northbank.");
        page.Button("Melee at the wharf", "chaos.goto impacts", "Equip the sabre and reset the cases for another cut.");
        page.Button("Blast at crosshair", "chaos.blast", "Carves a persistent crater in the terrain.");
        page.Choice("Equip", armory.Selected == "pistol" ? "revolver" : armory.Selected, new[] { "carbine", "pistol", "flint-pistol", "flint-rifle", "sword", "pickaxe", "sledgehammer", "bomb", "fists" }
            .Select(item => (item == "pistol" ? "revolver" : item, PageLines.Command("range.select", item))));
        page.Button("Reset range", "range.reset", "Stop the mage, repair his craters and restore the practice targets.");
        MageControls(page, world);
        page.Choice("Arms moved by", getArms?.Invoke()?.ClipLed == true ? "clips" : "curves", new[] { "curves", "clips" }.Select(by => (by, PageLines.Command("range.arms", by))));
        page.Button("Restock ammo", "range.restock", "Tops up every weapon and reserve pool.");
        page.Button("Reload held weapon", "range.reload", "Starts a real-time reload for the currently held firearm.");

        page.Switch("Show shot streak", world.Powder.ShowStreak, "range.streak true", "range.streak false");
        page.Slider("Powder smoke", $"range.smoke {PageLines.Value}", world.Powder.SmokeScale * 100, 0, 100, 5, "%");
        page.Under("Firing lanes (32 m)");
        page.Switch("East 32 m wall (at 16 m)", range.EastWallUp, "range.wall east true", "range.wall east false", "Blocks the due-east 32 m lane with a stone wall at 16 m.");
        page.Switch("Diagonal 32 m wall (at 16 m)", range.DiagonalWallUp, "range.wall diagonal true", "range.wall diagonal false", "Blocks the SE diagonal 32 m lane with a stone wall at 16 m.");

        string SoldierText(ActorId id)
        {
            Fate fate = world.Ledger.FateOf(id);
            string presence = world.Roster.PresenceOf(id).ToString();
            return $"{fate} ({presence})";
        }
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"Soldiers: East={SoldierText(range.EastSoldier)} · Diag={SoldierText(range.DiagonalSoldier)} · Close={SoldierText(range.CloseSoldier)}"));
        page.Says(string.Join(" · ", range.Targets.Select(t => $"{t.Name}: {t.Hits} hit(s){(t.LastWeapon.Length > 0 ? $" [{t.LastWeapon}]" : "")}")));

        page.Under("Weapon data");
        page.Choice("Tuning weapon", selectedWeapon,
            weapons.All.Select(w => (w.Id, PageLines.Command("range.inspect", w.Id))));

        WeaponSpec spec = weapons.Get(selectedWeapon);
        string timingLine = spec.Capacity > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Wind-up: {spec.WindUp:0.###} s · Reload: {spec.ReloadSeconds:0.##} s (matched to pose)")
            : string.Create(CultureInfo.InvariantCulture, $"Wind-up: {spec.WindUp:0.###} s (matched to pose)");
        page.Says($"{spec.Label} ({(spec.IsShot ? "shot" : "melee")}) · {timingLine}");
        page.Slider("Damage", $"range.set {spec.Id} damage {PageLines.Value}", spec.Damage, 0.1, 5.0, 0.1, "hp");
        page.Slider("Reach", $"range.set {spec.Id} reach {PageLines.Value}", spec.Reach, 1.0, spec.IsShot ? ChaosWeaponTable.MaxReach : 60.0, 0.5, "m");
        if (spec.IsShot)
        {
            if (spec.Reach > ChaosGround.CubeStretchRadius)
                page.Says($"Shots stop at the edge of active ground, {ChaosGround.CubeStretchRadius} m around the player.");
            page.Slider("Speed", $"range.set {spec.Id} speed {PageLines.Value}", spec.Speed, 20.0, 1400.0, 10.0, "m/s");
            page.Slider("Penetration", $"range.set {spec.Id} penetration {PageLines.Value}", spec.Penetration, 0, 12, .25, "power");
            page.Slider("Impulse", $"range.set {spec.Id} impulse {PageLines.Value}", spec.Impulse, 0, 50, 1, "N·s");
        }
        else
            page.Slider("Half arc", $"range.set {spec.Id} halfarc {PageLines.Value}", spec.HalfArcDegrees, 4.0, 75.0, 2.0, "deg");

        page.Button("Write weapons.json", "range.write", "Writes the current weapon data table to content/tuning/weapons.json.");
        page.Button("Reset weapon defaults", "range.defaults", "Restores built-in default weapon numbers.");

        page.Under("Sabre duel (1 soldier)");
        page.Switch("Duel soldier active", range.DuelActive, "range.duel true", "range.duel false", "Close Range Soldier steps in and attacks with sabre blows through shared Strikes, Guard, and Pressure.");
        page.Switch("Soldier guards swings", range.DuelSoldierGuards, "range.duel.guard true", "range.duel.guard false", "Close Range Soldier raises the shared Guard against your melee swings.");
        page.Switch("Warning coat flash", range.DuelWarningFlash, "range.duel.flash true", "range.duel.flash false", "Tints the stand-in coat yellow during wind-up; turn off to judge pure silhouette readability.");
        page.Button("Start sabre duel", "range.duel.start", "Jumps to the range, equips the sabre, heals both fighters, and activates the duel.");
        page.Button("That was wrong", "range.wrong", "Captures a snapshot of the current duel state and last blow for tuning feedback.");

        Doing? yourDoing = world.TryDoingOf(world.Player);
        Doing? hisDoing = world.TryDoingOf(range.CloseSoldier);
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"You: {world.PlayerHealth:0.#} hp · breath {world.PlayerBreath:0} · guard {world.PlayerGuardHeight:0.00} · {yourDoing?.Is} | Soldier: {world.HealthOf(range.CloseSoldier):0.#} hp · breath {world.BreathOf(range.CloseSoldier):0} · {hisDoing?.Is}{(hisDoing?.IsOpen == true ? " (OPEN)" : "")}"));

        SoldierBlowSpec blow = world.SoldierBlows.TryGet(selectedSoldierBlow, out SoldierBlowSpec? selBlow)
            ? selBlow
            : world.SoldierBlows.Get(SoldierBlowIds.SabreFromRight);
        page.Choice("Duel blow mode", range.DuelOnlyBlowId ?? "all",
            new[] { ("all", "range.duel.blow all") }.Concat(world.SoldierBlows.All.Select(b => (b.Id, PageLines.Command("range.duel.blow", b.Id)))));
        page.Choice("Tuning soldier blow", blow.Id,
            world.SoldierBlows.All.Select(b => (b.Id, PageLines.Command("range.blow.inspect", b.Id))));
        page.Says(string.Create(CultureInfo.InvariantCulture,
            $"{blow.Label} ({blow.From}{(blow.Heavy ? ", heavy" : "")}) · hit {blow.HitTime:0.##} s · guard cost {blow.Costs:0.#}"));
        page.Slider("Soldier back", $"range.blow.set {blow.Id} back {PageLines.Value}", blow.Back, 0.1, 1.0, 0.02, "s");
        page.Slider("Soldier holds", $"range.blow.set {blow.Id} holds {PageLines.Value}", blow.Holds, 0.0, 1.0, 0.02, "s");
        page.Slider("Soldier strike", $"range.blow.set {blow.Id} strike {PageLines.Value}", blow.Strike, 0.05, 0.4, 0.01, "s");
        page.Slider("Soldier recovery", $"range.blow.set {blow.Id} recovery {PageLines.Value}", blow.Recovery, 0.2, 1.5, 0.05, "s");
        page.Slider("Soldier waits", $"range.blow.set {blow.Id} waits {PageLines.Value}", blow.Waits, 0.0, 4.0, 0.1, "s");
        page.Slider("Soldier comes to", $"range.blow.set {blow.Id} comesto {PageLines.Value}", blow.ComesTo, 1.0, 3.0, 0.05, "m");
        page.Slider("Soldier damage", $"range.blow.set {blow.Id} damage {PageLines.Value}", blow.Damage, 0.5, 5.0, 0.5, "hp");
        page.Button("Write soldier-blows.json", "range.blow.write", "Writes the soldier blow tuning table to content/tuning/soldier-blows.json.");
        if (range.WrongNotes.Count > 0)
        {
            DuelWrongNote lastWrong = range.WrongNotes[^1];
            page.Row($"Note #{lastWrong.Number}", $"{lastWrong.Note}: {lastWrong.Summary}", false);
        }

        page.Under("Shots & misses");
        page.Switch("Record why shots & blows miss", log.IsOn, "range.blows true", "range.blows false", "Logs every shot and melee blow with exact miss reasons (wall, beyond ready ground, out of reach, refused).");
        if (log.IsOn)
        {
            if (log.Entries.Count == 0) page.Says("No shots or blows recorded yet.");
            foreach (ChaosStrikeEntry entry in log.Entries.Reverse().Take(12))
                page.Row($"{entry.Number}. {entry.Weapon}", entry.Summary, false);
        }
    });

    [DebugCommand("range.repair", Description = "Replaces missing voxels in the Northbank loading door.")]
    public DebugCommandResult RepairDoor()
    {
        int count = getWorld().RepairLoadingDoor();
        return DebugCommandResult.Success($"Restored {count} door cubes.");
    }

    [DebugCommand("range.smoke", Description = "Percentage of the usual powder cloud for subsequent shots.")]
    public DebugCommandResult SetSmoke(float percent)
    {
        getWorld().Powder.SmokeScale = Math.Clamp(percent / 100, 0, 1);
        return DebugCommandResult.Success($"Powder smoke {getWorld().Powder.SmokeScale:P0}.");
    }

    [DebugCommand("range.streak", Description = "Shows or hides the brief glint of a flying round.")]
    public DebugCommandResult SetStreak(bool on)
    {
        getWorld().Powder.ShowStreak = on;
        return DebugCommandResult.Success(on ? "Shot streaks on." : "Shot streaks off.");
    }

    [DebugCommand("range.goto", Description = "Jumps to the Redgate 32 m firing range.")]
    public DebugCommandResult GoToRange()
    {
        jumpToRange();
        notify?.Invoke("At Redgate Firing Range (32 m east & diagonal lanes).");
        return DebugCommandResult.Success("At Redgate Firing Range.");
    }

    [DebugCommand("range.reset", Description = "Resets all firing range target hit counts and revives range soldiers.")]
    public DebugCommandResult ResetRange()
    {
        ChaosWorld world = getWorld();
        world.Mage.Stop();
        world.Mage.Repair();
        world.Range.ResetTargetsAndSoldiers(world.Harm);
        world.Harm.Heal(world.Player, 100, "range-reset");
        world.ResetDuelState(world.Player);
        world.ResetDuelState(world.Range.CloseSoldier);
        world.Roster.Step(world.Clock.Now);
        return DebugCommandResult.Success("Range targets and soldiers reset.");
    }

    [DebugCommand("range.duel", Description = "Turns the one-soldier sabre duel on or off (true/false).")]
    public DebugCommandResult SetDuel(bool active)
    {
        ChaosWorld world = getWorld();
        world.Range.SetDuelActive(active, world);
        notify?.Invoke(active ? "Sabre duel active — hold RMB/Q to guard, tap as blow comes to parry." : "Sabre duel paused.");
        return DebugCommandResult.Success($"Duel={(active ? "ON" : "OFF")}");
    }

    [DebugCommand("range.duel.start", Description = "Jumps to the range, equips the sabre, and starts a one-soldier duel.")]
    public DebugCommandResult StartDuel()
    {
        jumpToRange();
        ChaosWorld world = getWorld();
        world.Armory.Select("sword");
        world.Range.SetDuelActive(true, world);
        notify?.Invoke("Sabre duel started (RMB/Q to guard, LMB to cut, MMB/Enter to thrust).");
        return DebugCommandResult.Success("Sabre duel started at Firing Range.");
    }

    [DebugCommand("range.duel.guard", Description = "Sets whether the duelling soldier raises the shared Guard against your swings (true/false).")]
    public DebugCommandResult SetDuelGuard(bool guards)
    {
        getWorld().Range.DuelSoldierGuards = guards;
        return DebugCommandResult.Success($"DuelSoldierGuards={(guards ? "ON" : "OFF")}");
    }

    [DebugCommand("range.duel.flash", Description = "Toggles the stand-in warning coat colour flash during wind-up (true/false).")]
    public DebugCommandResult SetDuelFlash(bool flash)
    {
        getWorld().Range.DuelWarningFlash = flash;
        return DebugCommandResult.Success($"DuelWarningFlash={(flash ? "ON" : "OFF")}");
    }

    [DebugCommand("range.duel.blow", Description = "Locks the duelling soldier to one blow id, or 'all' for full variety.")]
    public DebugCommandResult SetDuelBlow(string blowId)
    {
        ChaosWorld world = getWorld();
        if (blowId.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            world.Range.DuelOnlyBlowId = null;
            return DebugCommandResult.Success("Duel blow mode: all");
        }
        if (!world.SoldierBlows.TryGet(blowId.Trim(), out SoldierBlowSpec? spec))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Unknown soldier blow '{blowId}'.");
        world.Range.DuelOnlyBlowId = spec.Id;
        selectedSoldierBlow = spec.Id;
        return DebugCommandResult.Success($"Duel blow mode: {spec.Id}");
    }

    [DebugCommand("range.blow.inspect", Description = "Selects a soldier blow on the Range developer page and prints its numbers.")]
    public DebugCommandResult InspectSoldierBlow(string blowId)
    {
        ChaosWorld world = getWorld();
        if (!world.SoldierBlows.TryGet(blowId.Trim(), out SoldierBlowSpec? spec))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Unknown soldier blow '{blowId}'.");
        selectedSoldierBlow = spec.Id;
        return DebugCommandResult.Success(string.Create(CultureInfo.InvariantCulture,
            $"{spec.Id}: dmg={spec.Damage:0.##}, heavy={spec.Heavy}, hit={spec.HitTime:0.##}s, rec={spec.Recovery:0.##}s, costs={spec.Costs:0.#}, climax={spec.Climax:0.##}m"));
    }

    [DebugCommand("range.blow.set", Description = "Changes one soldier blow number live: range.blow.set <id> <field> <value>.")]
    public DebugCommandResult SetSoldierBlowField(string blowId, string field, double value)
    {
        string reply = getWorld().SoldierBlows.SetField(blowId, field, value);
        if (reply.StartsWith("Unknown", StringComparison.Ordinal))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, reply);
        return DebugCommandResult.Success(reply);
    }

    [DebugCommand("range.blow.write", Description = "Writes soldier blow data to content/tuning/soldier-blows.json.")]
    public DebugCommandResult WriteSoldierBlows()
    {
        try
        {
            string written = getWorld().SoldierBlows.WriteToFile();
            return DebugCommandResult.Success($"Wrote soldier blow data to {written}.");
        }
        catch (NotSupportedException ex)
        {
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, ex.Message);
        }
    }

    [DebugCommand("range.wrong", Description = "Logs a 'that was wrong' snapshot of the current duel exchange.")]
    public DebugCommandResult RecordWrong(string note = "")
    {
        DuelWrongNote entry = getWorld().Range.RecordWrongNote(getWorld(), note);
        notify?.Invoke($"Logged #{entry.Number}: {entry.Note}");
        return DebugCommandResult.Success($"#{entry.Number} ({entry.Note}): {entry.Summary}");
    }

    [DebugCommand("range.wall", Description = "Toggles a 16 m stone wall on a firing lane (east or diagonal, true/false).")]
    public DebugCommandResult SetWall(string lane, bool up)
    {
        ChaosWorld world = getWorld();
        RangeLane? parsed = lane.Trim().ToLowerInvariant() switch
        {
            "east" => RangeLane.East,
            "diagonal" or "diag" => RangeLane.Diagonal,
            _ => null,
        };
        if (parsed is null)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Unknown lane '{lane}'. Use 'east' or 'diagonal'.");
        (long ox, long oz) = world.CurrentOrigin;
        world.Range.SetLaneWall(parsed.Value, up, ox, oz);
        return DebugCommandResult.Success($"{parsed.Value} wall={(up ? "UP" : "CLEAR")}");
    }

    [DebugCommand("range.inspect", Description = "Selects a weapon on the Range developer page and prints its numbers.")]
    public DebugCommandResult InspectWeapon(string weaponId)
    {
        ChaosWorld world = getWorld();
        if (!world.Weapons.TryGet(weaponId, out WeaponSpec spec))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"Unknown weapon '{weaponId}'.");
        selectedWeapon = spec.Id;
        return DebugCommandResult.Success(string.Create(CultureInfo.InvariantCulture,
            $"{spec.Id}: dmg={spec.Damage:0.##}, reach={spec.Reach:0.##}m, speed={spec.Speed:0.#}m/s, windUp={spec.WindUp:0.###}s, arc={spec.HalfArcDegrees:0.#}deg, reload={spec.ReloadSeconds:0.##}s"));
    }

    [DebugCommand("range.set", Description = "Changes one weapon number live: range.set <weapon> <damage|reach|speed|penetration|impulse|windup|halfarc|reload> <value>.")]
    public DebugCommandResult SetWeaponField(string weaponId, string field, double value)
    {
        ChaosWorld world = getWorld();
        string reply = world.Weapons.SetField(weaponId, field, value);
        if (reply.StartsWith("Unknown", StringComparison.Ordinal))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, reply);
        selectedWeapon = world.Weapons.Get(weaponId).Id;
        return DebugCommandResult.Success(reply);
    }

    [DebugCommand("range.write", Description = "Writes the current weapon data table to content/tuning/weapons.json.")]
    public DebugCommandResult WriteWeapons()
    {
        try
        {
            string written = getWorld().Weapons.WriteToFile();
            return DebugCommandResult.Success($"Wrote weapon data to {written}.");
        }
        catch (NotSupportedException ex)
        {
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, ex.Message);
        }
    }

    [DebugCommand("range.defaults", Description = "Restores built-in default weapon numbers.")]
    public DebugCommandResult ResetDefaults()
    {
        getWorld().Weapons.Reset();
        return DebugCommandResult.Success("Restored default weapon numbers.");
    }

    [DebugCommand("range.arms", Description = "Moves the first-person arms by curves (the default) or by clips on the shared first-person rig.")]
    public DebugCommandResult MoveArmsBy(string by)
    {
        if (by is not ("curves" or "clips")) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say curves or clips.");
        if (getArms?.Invoke() is not { } arms) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "There are no first-person arms here.");
        return arms.LeadByClips(by == "clips") is { } why
            ? DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why)
            : DebugCommandResult.Success($"The arms move by {by}.");
    }

    [DebugCommand("range.pose", Description = "Keeps the held weapon at its sights or in guard, as if the button were held: sights, guard or off.")]
    public DebugCommandResult HoldPose(string pose)
    {
        if (pose is not ("sights" or "guard" or "off")) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say sights, guard or off.");
        if (getArms?.Invoke() is not { } arms) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "There are no first-person arms here.");
        arms.Posed = pose == "off" ? null : pose;
        return DebugCommandResult.Success($"Pose: {pose}.");
    }

    [DebugCommand("range.restock", Description = "Restocks all firearm chambers and reserve ammo.")]
    public DebugCommandResult Restock()
    {
        ChaosWorld world = getWorld();
        world.Armory.Restock();
        return DebugCommandResult.Success(world.Armory.Summary());
    }

    [DebugCommand("range.reload", Description = "Starts reloading the currently held firearm.")]
    public DebugCommandResult Reload()
    {
        ChaosWorld world = getWorld();
        string? err = world.Armory.BeginReload(world.Weapons);
        return err is null
            ? DebugCommandResult.Success($"Reloading {world.Armory.ReloadingWeapon}...")
            : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, err);
    }

    [DebugCommand("range.select", Description = "Selects a weapon (carbine, pistol, pickaxe, sledgehammer, bomb, flint-pistol, flint-rifle, fists, sword).")]
    public DebugCommandResult SelectWeapon(string item)
    {
        ChaosWorld world = getWorld();
        if (!world.Armory.TrySelect(item, out string? error))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, error!);
        return DebugCommandResult.Success(world.Armory.Summary());
    }

    [DebugCommand("range.bayonet", Description = "Toggles the sword bayonet on the held rifle (refused on other weapons).")]
    public DebugCommandResult ToggleBayonet()
    {
        ChaosWorld world = getWorld();
        (bool changed, _, string msg) = world.Armory.ToggleBayonet();
        return changed
            ? DebugCommandResult.Success(msg)
            : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, msg);
    }

    [DebugCommand("range.blows", Description = "Turns the strike/miss log on or off (true/false), or prints the last entries.")]
    public DebugCommandResult SetBlowsLog(string action = "list")
    {
        ChaosStrikeLog log = getWorld().Blows;
        switch (action.Trim().ToLowerInvariant())
        {
            case "true" or "on":
                log.Switch(true);
                return DebugCommandResult.Success("Blows log ON.");
            case "false" or "off":
                log.Switch(false);
                return DebugCommandResult.Success("Blows log OFF.");
            case "clear":
                log.Clear();
                return DebugCommandResult.Success("Blows log cleared.");
            default:
                if (log.Entries.Count == 0) return DebugCommandResult.Success("No shots or blows recorded.");
                return DebugCommandResult.Success(string.Join('\n', log.Entries.Reverse().Select(e => $"{e.Number}. {e.Weapon}: {e.Summary}")));
        }
    }
}
