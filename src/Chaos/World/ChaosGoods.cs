using System.Globalization;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace Chaos.World;

/// <summary>Goods carried between Northbank and Redgate, backed by the Engine's inventory store.</summary>
internal sealed class ChaosGoods(Action<string> warn) : IContentRules
{
    internal static readonly CapacityMetricId Weight = CapacityMetricId.Parse("weight");
    internal static readonly ItemDefinition Grain = new(ItemDefinitionId.Parse("grain"), ItemKind.Fungible, 60, capacityCosts: [new(Weight, 1)]);

    /// <summary>Starting grain load on the Northbank convoy, granary bin room, and player pack capacity.</summary>
    internal const ulong WagonLoad = 14, GranaryRoom = 120, PlayerCapacity = 24;

    internal ItemContainers Containers { get; } = new(
        new InventoryStore(),
        id => id == Grain.Id ? Grain : throw new ArgumentException($"Unknown Chaos item '{id.Value}'."));

    internal Container Pack(EntityId owner, string? written)
    {
        Container pack = new Weighed(owner, PlayerCapacity);
        Read(pack, written ?? "");
        return pack;
    }

    internal ulong Count(Container container, ItemDefinition item)
    {
        ulong sum = 0;
        foreach (InventoryStack stack in Containers.Read(container).Stacks)
            if (stack.Definition == item.Id) sum += stack.Quantity;
        return sum;
    }

    Container IContentRules.Make(EntityId owner, string thing) =>
        new Weighed(owner, thing == ChaosMap.GranaryBinId ? GranaryRoom : ulong.MaxValue);

    public string Write(Container container) =>
        string.Join(';', Containers.Read(container).Stacks.Select(stack =>
            string.Create(CultureInfo.InvariantCulture, $"{stack.Id.Value},{stack.Definition.Value},{stack.Quantity}")));

    public void Read(Container container, string written) =>
        Containers.Restore(container, new(
            [.. written.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(row => row.Split(','))
                .Select(row => new InventoryStack(
                    InventoryStackId.Parse(row[0]),
                    ItemDefinitionId.Parse(row[1]),
                    ulong.Parse(row[2], CultureInfo.InvariantCulture)))],
            []));

    string? IContentRules.KindOf(in Lot lot) => "sack";
    void IContentRules.Warn(string what) => warn(what);

    private sealed class Weighed(EntityId owner, ulong limit) : Container(owner)
    {
        public override ulong? Limit(CapacityMetricId measure) => measure == Weight && limit < ulong.MaxValue ? limit : null;
    }
}
