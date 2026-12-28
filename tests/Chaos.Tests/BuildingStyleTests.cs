using Chaos.Buildings;
using RustyWorlds.Towns.Blocks;

namespace Chaos.Tests;

public sealed class BuildingStyleTests
{
    private static readonly ChaosBuildingLibrary Library = ChaosBuildingLibrary.Default;
    private static BuildingStyles Styles() => BuildingStyles.Read(Path.Combine(Library.RootDirectory, BuildingStyles.FileName));

    private static StyleInventory Inventory() => StyleInventory.Collect(Library, CottageRules.Load(Library.RootDirectory));

    [Fact]
    public void Blocks_use_the_real_plot_widths_and_multiple_independent_style_memberships()
    {
        var styles = Styles();
        var inventory = Inventory();
        Assert.Empty(styles.Check(inventory, Library.Palettes));
        var rural = styles.Sets["rural"];
        var colonial = styles.Sets["colonial"];
        Assert.Contains("household/surveyor", rural.Interiors);
        Assert.Contains("household/surveyor", colonial.Interiors);
        Assert.DoesNotContain("home/mapmaker", colonial.Buildings);
        Assert.Equal(10.5f, inventory.Buildings["model/redgate_granary"].Width); // west front

        styles.Sets["colonial"] = colonial with { Blocks = [.. colonial.Blocks, "mill_lane"] };
        var lane = styles.MakeBlock("mill_lane", inventory);
        Assert.Equal(["colonial", "rural"], lane.Words);
        Assert.Equal(styles.Blocks["mill_lane"].Frontage, lane.Plots.Select(p => p.Words.Single()));
        Assert.Equal(158 / 16f, lane.Plots[0].Size.X);
        Assert.Equal(styles.BlockSide / 2 - 3, lane.Plots[0].At.Y + lane.Plots[0].Size.Y / 2);
        var blocks = new BlockSet(styles.BlockSide, ["street"], [lane]);
        Assert.NotNull(blocks.Find("mill_lane"));
    }

    [Fact]
    public void A_stale_reference_or_overlapping_frontage_is_reported_where_it_was_authored()
    {
        var styles = Styles();
        var inventory = Inventory();
        styles.Sets["additional"] = styles.Sets["rural"] with
        {
            Buildings = ["home/removed"], Interiors = ["home/mapmaker"], Blocks = ["lost_block"]
        };
        styles.Blocks["narrow"] = new("Narrow", Enumerable.Repeat("home/mapmaker", 4).ToArray());
        var errors = styles.Check(inventory, Library.Palettes);
        Assert.Contains(errors, e => e.Where == "sets.additional.buildings");
        Assert.Contains(errors, e => e.Where == "sets.additional.interiors");
        Assert.Contains(errors, e => e.Where == "sets.additional.blocks");
        Assert.Contains(errors, e => e.Where == "blocks.narrow" && e.Message.Contains("overlap"));
    }
}
