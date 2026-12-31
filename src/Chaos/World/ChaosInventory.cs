using System.Globalization;
using System.Numerics;
using Chaos.Range;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace Chaos.World;

/// <summary>HUD snapshot of one hotbar slot for the on-screen bottom bar.</summary>
internal readonly record struct HotbarHudSlot(int Place, string KeyLabel, string Text, string Badge, string Picture, string WhyNot, bool Chosen, bool Empty);

/// <summary>
/// Shared pack verbs, item presentation words, hotbar defaults, and armory-container bridge for Chaos and Opportunity.
/// Everything sits on top of Rusty Worlds' <see cref="Search"/>, <see cref="PackUses"/>, <see cref="Hotbar"/>, and <see cref="Arranging"/>.
/// </summary>
internal static class ChaosInventory
{
    internal static readonly Verb SearchVerb = new("search", "Looks inside a container.");
    internal static readonly Verb EquipVerb = new("equip", "Equips a weapon or tool from your pack.") { Portions = true, OneAtATime = true };
    internal static readonly Verb ApplyVerb = new("apply", "Applies a field bandage to mend wounds.") { Portions = true, OneAtATime = true };
    internal static readonly Verb EatVerb = new("eat", "Eats a hardtack ration to restore breath and health.") { Portions = true, OneAtATime = true };

    internal static readonly Use LookInChest = new(SearchVerb, "Open chest");
    internal static readonly Use LookInChestEmpty = new(SearchVerb, "Open chest (empty)");
    internal static readonly Use LookInBag = new(SearchVerb, "Search satchel");
    internal static readonly Use LookInGranary = new(SearchVerb, "Open Granary bin");
    internal static readonly Use LookInGranaryEmpty = new(SearchVerb, "Open Granary bin (empty)");
    internal static readonly Use LookInWagon = new(SearchVerb, "Search grain wagon");

    internal static string KeyLabelOf(int place) => place == 10 ? "0" : place.ToString(CultureInfo.InvariantCulture);

    internal static HotbarState DefaultHotbar() => new(
        [
            new Asked(EquipVerb.Name, ChaosGoods.Carbine.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.Revolver.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.FlintPistol.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.FlintRifle.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.Sabre.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.Pickaxe.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.Sledgehammer.Id.Value),
            new Asked(EquipVerb.Name, ChaosGoods.Bomb.Id.Value),
            new Asked(ApplyVerb.Name, ChaosGoods.Bandage.Id.Value),
            new Asked(EatVerb.Name, ChaosGoods.Hardtack.Id.Value),
        ],
        Chosen: 1);

    internal static bool GoesInHand(Asked asked, Lot? lot) =>
        asked.Do == EquipVerb.Name || (lot is Lot item && ChaosGoods.IsWeapon(item.Item));

    internal static string TitleOf(string thingId) => thingId switch
    {
        ChaosMap.RedgateChestId => "Quartermaster's Chest",
        ChaosMap.RangeChestId => "Range Supply Chest",
        ChaosMap.GranaryBinId => "Redgate Granary",
        ChaosMap.GrainWagonId => "Grain Wagon",
        _ when thingId.StartsWith(ChaosGoods.BagKind, StringComparison.Ordinal) => "Dropped Satchel",
        _ => thingId,
    };

    internal static string CallHotbar(Asked? asked, Lot? lot)
    {
        if (lot is Lot pile) return ChaosGoods.Label(pile.Item);
        if (asked is { To: string itemName } && ChaosGoods.TryGet(itemName, out ItemDefinition def))
            return ChaosGoods.Label(def.Id);
        if (asked is { Do: PackPlaces.Name, Much: double place })
            return $"Pack slot {(int)place}";
        return asked?.ToString() ?? "";
    }

    internal static bool TryResolveItemId(Asked? asked, Lot? lot, out ItemDefinitionId id)
    {
        if (lot is Lot pile)
        {
            id = pile.Item;
            return true;
        }
        if (asked is { To: string name } && ChaosGoods.TryGet(name, out ItemDefinition def))
        {
            id = def.Id;
            return true;
        }
        id = default!;
        return false;
    }

    internal static string? PictureOf(ItemDefinitionId id) =>
        ChaosGoods.TryGet(id.Value, out _) ? $"pictures/{id.Value}.svg" : null;

    internal static string? PictureOf(Asked? asked, Lot? lot) =>
        TryResolveItemId(asked, lot, out ItemDefinitionId id) ? PictureOf(id) : null;

    internal static string ShortHotbarLabel(Asked? asked, Lot? lot)
    {
        if (!TryResolveItemId(asked, lot, out ItemDefinitionId id)) return CallHotbar(asked, lot);
        return id.Value switch
        {
            "carbine" => "Carbine",
            "revolver" => "Revolver",
            "flint-pistol" => "Flint Pistol",
            "flint-rifle" => "Flint Rifle",
            "sabre" => "Sabre",
            "pickaxe" => "Pickaxe",
            "sledgehammer" => "Sledge",
            "bomb" => "Iron Bomb",
            "bandage" => "Bandage",
            "hardtack" => "Hardtack",
            "grain" => "Grain",
            _ => ChaosGoods.Label(id),
        };
    }

    internal static string BadgeFor(ChaosWorld world, Asked? asked, Lot? lot)
    {
        if (!TryResolveItemId(asked, lot, out ItemDefinitionId id)) return "";
        return id.Value switch
        {
            "carbine" => string.Create(CultureInfo.InvariantCulture, $"{(world.Armory.CarbineLoaded ? 1 : 0)}/1 · {world.Armory.ReserveCarbine}"),
            "revolver" => string.Create(CultureInfo.InvariantCulture, $"{world.Armory.RevolverRounds}/6 · {world.Armory.ReserveRevolver}"),
            "flint-pistol" => string.Create(CultureInfo.InvariantCulture, $"{(world.Armory.FlintPistolLoaded ? 1 : 0)}/1 · {world.Armory.ReserveFlint}"),
            "flint-rifle" => string.Create(CultureInfo.InvariantCulture, $"{(world.Armory.FlintRifleLoaded ? 1 : 0)}/1 · {world.Armory.ReserveFlint}"),
            "sabre" => "Blade",
            "pickaxe" => "Tool",
            "sledgehammer" => "Heavy",
            _ => world.PlayerItemCount(id) is ulong n && n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "0",
        };
    }
}

/// <summary>Implements <see cref="IPackUseRules"/> for equipping weapons/tools and consuming bandages and hardtack.</summary>
internal sealed class ChaosPackUses(ChaosWorld world) : IPackUseRules
{
    private static readonly Verb[] OfferedVerbs = [ChaosInventory.EquipVerb, ChaosInventory.ApplyVerb, ChaosInventory.EatVerb];

    public IReadOnlyList<Verb> Verbs => OfferedVerbs;

    public bool UsesUp(Verb verb, in Lot lot) => verb != ChaosInventory.EquipVerb;

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (ChaosGoods.ArmoryItemOf(lot.Item) is string armoryItem)
        {
            bool equipped = world.Armory.Selected == armoryItem;
            uses.Add(new Use(ChaosInventory.EquipVerb, equipped ? "In hand" : "Equip"));
            return;
        }
        if (lot.Item == ChaosGoods.Bandage.Id)
        {
            uses.Add(new Use(ChaosInventory.ApplyVerb, "Apply bandage")
            {
                WhyNot = world.Living.NeedsBandage(asking.Who) ? null : "already at full health",
            });
            return;
        }
        if (lot.Item == ChaosGoods.Hardtack.Id)
        {
            uses.Add(new Use(ChaosInventory.EatVerb, "Eat hardtack")
            {
                WhyNot = world.Living.NeedsHardtack(asking.Who) ? null : "already rested",
            });
        }
    }

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        if (verb == ChaosInventory.EquipVerb)
            return world.EquipFromPack(lot.Item);
        if (verb == ChaosInventory.ApplyVerb)
            return world.ApplyBandage(asking.Who, many);
        if (verb == ChaosInventory.EatVerb)
            return world.EatHardtack(asking.Who, many);
        return "You can't use that here.";
    }
}

/// <summary>Human-readable labels and subtitles for Rusty Worlds' <see cref="PackPage"/>.</summary>
internal sealed class ChaosPackWords(ChaosWorld world) : IPackWords
{
    public string Title(Search search, bool own) => own ? "Your Pack" : ChaosInventory.TitleOf(search.Showing!);

    public string Call(in SearchLine line) => world.Ownership.Says(world.Player, ChaosGoods.Label(line.Lot.Item), line.Lot);

    public string? Picture(in SearchLine line) => ChaosInventory.PictureOf(line.Lot.Item);

    public string About(in SearchLine line)
    {
        ItemDefinitionId id = line.Lot.Item;
        ulong wt = ChaosGoods.Weighs(id) * line.Lot.Count;
        string wtText = wt > 0 ? string.Create(CultureInfo.InvariantCulture, $"wt {wt}") : "";

        if (ChaosGoods.ArmoryItemOf(id) is string armoryItem)
        {
            bool inHand = world.Armory.Selected == armoryItem;
            string detail = id.Value switch
            {
                "carbine" => string.Create(CultureInfo.InvariantCulture, $"{(world.Armory.CarbineLoaded ? 1 : 0)}/1 (+{world.Armory.ReserveCarbine}){(world.Armory.CarbineBayonet ? " · bayonet" : "")}"),
                "revolver" => string.Create(CultureInfo.InvariantCulture, $"{world.Armory.RevolverRounds}/6 (+{world.Armory.ReserveRevolver})"),
                "flint-pistol" => string.Create(CultureInfo.InvariantCulture, $"{(world.Armory.FlintPistolLoaded ? 1 : 0)}/1 (+{world.Armory.ReserveFlint})"),
                "flint-rifle" => string.Create(CultureInfo.InvariantCulture, $"{(world.Armory.FlintRifleLoaded ? 1 : 0)}/1 (+{world.Armory.ReserveFlint}){(world.Armory.FlintRifleBayonet ? " · bayonet" : "")}"),
                "sledgehammer" => "demolish · 2H",
                "bomb" => "explosive · 2.6m blast",
                _ => "melee",
            };
            return JoinParts(inHand ? "Equipped" : "", detail, wtText);
        }
        return id.Value switch
        {
            "carbine-ammo" or "revolver-ammo" or "flint-ammo" => "Ammunition",
            "bandage" => JoinParts($"+{world.Living.Tuning.BandageHealth} health · stops bleeding", wtText),
            "hardtack" => JoinParts($"+{world.Living.Tuning.HardtackBreath} breath · +{world.Living.Tuning.HardtackHealth} health", wtText),
            "grain" => JoinParts("Supply cargo", wtText),
            _ => wtText,
        };
    }

    public string Holds(Search search, bool own)
    {
        if (own)
        {
            if (!world.TryGetPlayerPack(out HoldsThings? pack)) return "";
            ulong weight = world.Goods.TotalWeight(pack.Container);
            return string.Create(CultureInfo.InvariantCulture, $"{pack.Lots.Count}/{ChaosGoods.PackSlots} slots · {weight}/{ChaosGoods.PlayerCapacity} wt");
        }
        if (search.Showing == ChaosMap.GranaryBinId)
            return string.Create(CultureInfo.InvariantCulture, $"{world.Convoy.InGranary}/{ChaosGoods.GranaryRoom} wt");
        return string.Create(CultureInfo.InvariantCulture, $"{search.Inside.Count} {(search.Inside.Count == 1 ? "lot" : "lots")}");
    }

    public (double Has, double Most)? Load(Search search, bool own)
    {
        if (own)
        {
            if (!world.TryGetPlayerPack(out HoldsThings? pack)) return null;
            return (world.Goods.TotalWeight(pack.Container), ChaosGoods.PlayerCapacity);
        }
        if (search.Showing == ChaosMap.GranaryBinId)
            return (world.Convoy.InGranary, ChaosGoods.GranaryRoom);
        return null;
    }

    public string Sort(Search search, bool own) => "Sort";

    private static string JoinParts(params string[] parts) =>
        string.Join(" · ", parts.Where(p => p.Length > 0));
}

/// <summary>Backs <see cref="ChaosArmory"/> weapons and reserve ammunition directly against the player's Worlds container.</summary>
internal sealed class PlayerArmoryPack(ChaosWorld world) : IArmoryPack
{
    public bool IsReady => world.TryGetPlayerPack(out _);

    public bool HasWeapon(string armoryItem)
    {
        if (!world.TryGetPlayerPack(out HoldsThings? pack)) return true;
        ItemDefinition? def = ChaosGoods.WeaponForArmory(armoryItem);
        return def is not null && world.Goods.Count(pack.Container, def) > 0;
    }

    public int AmmoCount(string ammoKind)
    {
        if (!world.TryGetPlayerPack(out HoldsThings? pack)) return 0;
        ItemDefinition? def = ChaosGoods.AmmoForKind(ammoKind);
        return def is null ? 0 : (int)Math.Min(int.MaxValue, world.Goods.Count(pack.Container, def));
    }

    public bool TakeAmmo(string ammoKind, int count)
    {
        if (count <= 0) return true;
        if (!world.TryGetPlayerPack(out HoldsThings? pack)) return false;
        ItemDefinition? def = ChaosGoods.AmmoForKind(ammoKind);
        if (def is null || world.Goods.Count(pack.Container, def) < (ulong)count) return false;
        using ContainerEdit edit = world.Goods.Containers.Edit();
        edit.Use(pack.Container, def.Id, (ulong)count);
        edit.Publish();
        return true;
    }

    public void ReturnAmmo(string ammoKind, int count)
    {
        if (count <= 0 || !world.TryGetPlayerPack(out HoldsThings? pack)) return;
        ItemDefinition? def = ChaosGoods.AmmoForKind(ammoKind);
        if (def is null) return;
        using ContainerEdit edit = world.Goods.Containers.Edit();
        edit.Add(pack.Container, def.Id, (ulong)count, WhenFull.MoveWhatFits);
        edit.Publish();
    }

    public void SetAmmo(string ammoKind, int count)
    {
        if (!world.TryGetPlayerPack(out HoldsThings? pack)) return;
        ItemDefinition? def = ChaosGoods.AmmoForKind(ammoKind);
        if (def is null) return;
        ulong target = (ulong)Math.Max(0, count);
        ulong cur = world.Goods.Count(pack.Container, def);
        if (cur == target) return;
        using ContainerEdit edit = world.Goods.Containers.Edit();
        if (cur < target) edit.Add(pack.Container, def.Id, target - cur, WhenFull.MoveWhatFits);
        else edit.Use(pack.Container, def.Id, cur - target);
        edit.Publish();
    }
}

/// <summary>Minimal <see cref="ISightRules"/> exposing Chaos's live <see cref="Things"/> to Rusty Worlds' <see cref="Actions"/> and <see cref="UseActions"/>.</summary>
internal sealed class ChaosSightRules(ChaosWorld world) : ISightRules
{
    public string Self => "player";

    public void About(List<Thing> things)
    {
        if (world.Roster.Where(world.Player) is Spot at)
            world.Things.About(things, at.Place);
    }

    public Vector3? BeginningOf(string place) =>
        world.Roster.Where(world.Player) is Spot at && world.Atlas.Together(at.Place, place)
            ? world.Roster.InScene(place, Vector3.Zero)
            : null;
}
