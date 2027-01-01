using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Chaos.World;

/// <summary>
/// Real inventory items carried by the player and stored in wagons, granaries, supply chests, and dropped satchels,
/// backed directly by Rusty Worlds' <see cref="ItemContainers"/> and the Engine's <see cref="InventoryStore"/>.
/// Item IDs stay clean lowercase tokens (<c>[a-z0-9._@+-]</c>) so future item pictures map straight to <c>pictures/{id}.png</c>.
/// </summary>
internal sealed class ChaosGoods : IContentRules
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");

    // Unique weapons & tools (one entity each, moved as whole items between pack, chests, and dropped bags).
    internal static readonly ItemDefinition Carbine = Unique("carbine", 4);
    internal static readonly ItemDefinition Revolver = Unique("revolver", 2);
    internal static readonly ItemDefinition FlintPistol = Unique("flint-pistol", 2);
    internal static readonly ItemDefinition FlintRifle = Unique("flint-rifle", 5);
    internal static readonly ItemDefinition Sabre = Unique("sabre", 2);
    internal static readonly ItemDefinition Pickaxe = Unique("pickaxe", 3);
    internal static readonly ItemDefinition Sledgehammer = Unique("sledgehammer", 6);

    // Stackable ammunition and ordnance (ammo is zero weight; iron bombs weigh 1 each).
    internal static readonly ItemDefinition CarbineAmmo = Stack("carbine-ammo", 60, 0);
    internal static readonly ItemDefinition RevolverAmmo = Stack("revolver-ammo", 60, 0);
    internal static readonly ItemDefinition FlintAmmo = Stack("flint-ammo", 60, 0);
    internal static readonly ItemDefinition Bomb = Stack("bomb", 12, 1);

    // Stackable supplies and trade goods.
    internal static readonly ItemDefinition Grain = Stack("grain", 60, 1);
    internal static readonly ItemDefinition Bandage = Stack("bandage", 10, 1);
    internal static readonly ItemDefinition Hardtack = Stack("hardtack", 10, 1);

    private static readonly ItemDefinition[] AllItems =
    [
        Carbine, Revolver, FlintPistol, FlintRifle, Sabre, Pickaxe, Sledgehammer, Bomb,
        CarbineAmmo, RevolverAmmo, FlintAmmo,
        Bandage, Hardtack, Grain,
    ];

    /// <summary>Starting grain load on the Northbank convoy, granary bin room, player pack capacity and grid geometry.</summary>
    internal const ulong WagonLoad = 14, GranaryRoom = 120, PlayerCapacity = 60;
    internal const int PackSlots = 24, PackColumns = 6, HotbarSlots = 10;
    internal const ulong StartingCarbineAmmo = 24, StartingRevolverAmmo = 36, StartingFlintAmmo = 24;
    internal const ulong StartingBombs = 6, StartingBandages = 3, StartingHardtack = 3;
    internal const string BagKind = "field-bag";

    private static readonly InventoryStackId[] PlayerSlotIds =
        [.. Enumerable.Range(1, PackSlots).Select(i => InventoryStackId.Parse($"stack.{i}"))];

    internal ItemMarks Marks { get; } = new();
    internal ItemContainers Containers { get; }
    internal Ownership? Ownership { get; set; }

    internal ChaosGoods(EntityStore entities, Action<string> warn) : this(entities, warn, new ItemMarks()) { }

    private ChaosGoods(EntityStore entities, Action<string> warn, ItemMarks marks)
    {
        this.entities = entities;
        this.warn = warn;
        Marks = marks;
        Containers = new ItemContainers(new InventoryStore(), Of, marks: marks);
    }

    private readonly EntityStore entities;
    private readonly Action<string> warn;

    internal static ItemDefinition Of(ItemDefinitionId id)
    {
        foreach (ItemDefinition item in AllItems)
            if (item.Id == id) return item;
        throw new ArgumentException($"Unknown Chaos item '{id.Value}'.", nameof(id));
    }

    internal static bool TryGet(string id, out ItemDefinition item)
    {
        foreach (ItemDefinition candidate in AllItems)
        {
            if (candidate.Id.Value.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                item = candidate;
                return true;
            }
        }
        item = null!;
        return false;
    }

    internal static string Label(ItemDefinitionId id) => id.Value switch
    {
        "carbine" => "Redgate Carbine",
        "revolver" => "Dispatch Revolver",
        "flint-pistol" => "Flintlock Pistol",
        "flint-rifle" => "Flintlock Rifle",
        "sabre" => "Survey Sabre",
        "pickaxe" => "Mining Pickaxe",
        "sledgehammer" => "Sapper Sledgehammer",
        "bomb" => "Iron Bomb",
        "carbine-ammo" => "Carbine Cartridges",
        "revolver-ammo" => "Revolver Rounds",
        "flint-ammo" => "Flintlock Charges",
        "bandage" => "Field Bandage",
        "hardtack" => "Hardtack Ration",
        "grain" => "Grain Sack",
        _ => id.Value,
    };

    internal static ulong Weighs(ItemDefinitionId id)
    {
        ulong sum = 0;
        foreach (ItemCapacityCost cost in Of(id).CapacityCosts)
            if (cost.Metric == Weight) sum += cost.Units;
        return sum;
    }

    internal static bool IsWeapon(ItemDefinitionId id) => ArmoryItemOf(id) is not null;

    internal static bool IsAmmo(ItemDefinitionId id) =>
        id == CarbineAmmo.Id || id == RevolverAmmo.Id || id == FlintAmmo.Id;

    internal static string? ArmoryItemOf(ItemDefinitionId id) => id.Value switch
    {
        "carbine" => "carbine",
        "revolver" => "pistol",
        "flint-pistol" => "flint-pistol",
        "flint-rifle" => "flint-rifle",
        "sabre" => "sword",
        "pickaxe" => "pickaxe",
        "sledgehammer" => "sledgehammer",
        "bomb" => "bomb",
        _ => null,
    };

    internal static ItemDefinition? WeaponForArmory(string armoryItem) => armoryItem switch
    {
        "carbine" => Carbine,
        "pistol" or "revolver" => Revolver,
        "flint-pistol" => FlintPistol,
        "flint-rifle" => FlintRifle,
        "sword" or "sabre" => Sabre,
        "pickaxe" => Pickaxe,
        "sledgehammer" or "sledge" or "hammer" => Sledgehammer,
        "bomb" or "bombs" or "grenade" or "grenades" => Bomb,
        _ => null,
    };

    internal static ItemDefinition? AmmoForKind(string ammoKind) => ammoKind switch
    {
        "carbine" => CarbineAmmo,
        "revolver" or "pistol" => RevolverAmmo,
        "flintlock" or "flint" => FlintAmmo,
        _ => null,
    };

    internal Container Pack(EntityId owner, string? written, bool populateDefault = false)
    {
        Container pack = new Weighed(owner, PlayerCapacity) { Slots = PlayerSlotIds };
        if (written is not null)
        {
            Read(pack, written);
        }
        else if (populateDefault)
        {
            // Place starting weapons/tools in slots 1..7, iron bombs in slot 8, and ammo + supplies in slots 9..13.
            Containers.Restore(pack, new ContainerContents(
                [
                    new InventoryStack(PlayerSlotIds[7], Bomb.Id, StartingBombs),
                    new InventoryStack(PlayerSlotIds[8], CarbineAmmo.Id, StartingCarbineAmmo),
                    new InventoryStack(PlayerSlotIds[9], RevolverAmmo.Id, StartingRevolverAmmo),
                    new InventoryStack(PlayerSlotIds[10], FlintAmmo.Id, StartingFlintAmmo),
                    new InventoryStack(PlayerSlotIds[11], Bandage.Id, StartingBandages),
                    new InventoryStack(PlayerSlotIds[12], Hardtack.Id, StartingHardtack),
                ],
                [
                    new ItemState(entities.Create(), Carbine),
                    new ItemState(entities.Create(), Revolver),
                    new ItemState(entities.Create(), FlintPistol),
                    new ItemState(entities.Create(), FlintRifle),
                    new ItemState(entities.Create(), Sabre),
                    new ItemState(entities.Create(), Pickaxe),
                    new ItemState(entities.Create(), Sledgehammer),
                ]));
        }
        else
        {
            Read(pack, "");
        }
        return pack;
    }

    internal Container BandPack(EntityId owner, bool isLeader)
    {
        Container pack = new Weighed(owner, PlayerCapacity) { Slots = PlayerSlotIds };
        if (isLeader)
        {
            Containers.Restore(pack, new ContainerContents(
                [
                    new InventoryStack(PlayerSlotIds[0], Hardtack.Id, 2),
                    new InventoryStack(PlayerSlotIds[1], Bandage.Id, 1),
                ],
                [
                    new ItemState(entities.Create(), Sabre),
                ]));
        }
        else
        {
            Containers.Restore(pack, new ContainerContents(
                [
                    new InventoryStack(PlayerSlotIds[0], FlintAmmo.Id, 6),
                    new InventoryStack(PlayerSlotIds[1], Hardtack.Id, 1),
                ],
                [
                    new ItemState(entities.Create(), FlintPistol),
                ]));
        }
        return pack;
    }

    internal void Put(ContainerEdit edit, Container into, ItemDefinition item, ulong count)
    {
        if (count == 0) return;
        if (item.Kind == ItemKind.Fungible)
            edit.Add(into, item.Id, count, WhenFull.MoveWhatFits);
        else
            for (ulong i = 0; i < count; i++)
                edit.AddUnique(into, new ItemState(entities.Create(), item));
    }

    internal ulong Count(Container container, ItemDefinition item)
    {
        ContainerContents contents = Containers.Read(container);
        ulong sum = 0;
        foreach (InventoryStack stack in contents.Stacks)
            if (stack.Definition == item.Id) sum += stack.Quantity;
        foreach (ItemState unique in contents.UniqueItems)
            if (unique.Definition.Id == item.Id) sum++;
        return sum;
    }

    internal ulong TotalWeight(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        ulong sum = 0;
        foreach (InventoryStack stack in contents.Stacks)
            sum += Weighs(stack.Definition) * stack.Quantity;
        foreach (ItemState unique in contents.UniqueItems)
            sum += Weighs(unique.Definition.Id);
        return sum;
    }

    Container IContentRules.Make(EntityId owner, string thing) =>
        new Weighed(owner, thing == ChaosMap.GranaryBinId ? GranaryRoom : ulong.MaxValue);

    public string Write(Container container)
    {
        ContainerContents contents = Containers.Read(container);
        return string.Join(';', contents.Stacks
            .Select(stack =>
            {
                string mark = Ownership?.Write(Marks.Of(new StackPlace(container.Owner, stack.Id))) ?? "";
                return mark.Length > 0
                    ? string.Create(CultureInfo.InvariantCulture, $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity},{mark}")
                    : string.Create(CultureInfo.InvariantCulture, $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity}");
            })
            .Concat(contents.UniqueItems.Select(item =>
            {
                string mark = Ownership?.Write(Marks.Of(item.Entity)) ?? "";
                return mark.Length > 0 ? $"*,{item.Definition.Id.Value},1,{mark}" : $"*,{item.Definition.Id.Value},1";
            })));
    }

    public void Read(Container container, string written)
    {
        string[][] rows = [.. written.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split(','))];
        List<InventoryStack> stacks = [];
        List<ItemState> uniques = [];
        List<(InventoryStackId Stack, string Mark)> stackMarks = [];
        List<(EntityId Unique, string Mark)> uniqueMarks = [];

        foreach (string[] row in rows)
        {
            if (row.Length >= 3 && row[0] != "*")
            {
                InventoryStackId sid = InventoryStackId.Parse(row[0]);
                stacks.Add(new InventoryStack(sid, ItemDefinitionId.Parse(row[1]), ulong.Parse(row[2], CultureInfo.InvariantCulture)));
                if (row.Length >= 4 && row[3].Length > 0) stackMarks.Add((sid, row[3]));
            }
            else if (row.Length >= 2 && row[0] == "*")
            {
                EntityId uid = entities.Create();
                uniques.Add(new ItemState(uid, Of(ItemDefinitionId.Parse(row[1]))));
                if (row.Length >= 4 && row[3].Length > 0) uniqueMarks.Add((uid, row[3]));
            }
        }

        Containers.Restore(container, new(stacks, uniques));
        if (Ownership is not null)
        {
            foreach ((InventoryStackId sid, string mark) in stackMarks)
                Marks.Set(new StackPlace(container.Owner, sid), Ownership.ReadMark(mark));
            foreach ((EntityId uid, string mark) in uniqueMarks)
                Marks.Set(uid, Ownership.ReadMark(mark));
        }
    }

    public void Gone(IReadOnlyList<EntityId> items)
    {
        foreach (EntityId item in items) entities.Destroy(item);
    }

    public int Compare(in Lot one, in Lot other)
    {
        int order = SortGroup(one.Item).CompareTo(SortGroup(other.Item));
        return order != 0 ? order : string.Compare(Label(one.Item), Label(other.Item), StringComparison.OrdinalIgnoreCase);
    }

    string? IContentRules.KindOf(in Lot lot) => BagKind;
    void IContentRules.Warn(string what) => warn(what);

    private static int SortGroup(ItemDefinitionId id) => id.Value switch
    {
        "carbine" or "revolver" or "flint-pistol" or "flint-rifle" or "sabre" or "pickaxe" or "sledgehammer" or "bomb" => 0,
        "carbine-ammo" or "revolver-ammo" or "flint-ammo" => 1,
        "bandage" or "hardtack" => 2,
        _ => 3,
    };

    private static ItemDefinition Stack(string id, ulong maxStack, ulong weight) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Fungible, maxStack, capacityCosts: weight == 0 ? null : [new(Weight, weight)]);

    private static ItemDefinition Unique(string id, ulong weight) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Unique, 1, capacityCosts: weight == 0 ? null : [new(Weight, weight)]);

    private sealed class Weighed(EntityId owner, ulong limit) : Container(owner)
    {
        public override ulong? Limit(CapacityMetricId measure) => measure == Weight && limit < ulong.MaxValue ? limit : null;
    }
}
