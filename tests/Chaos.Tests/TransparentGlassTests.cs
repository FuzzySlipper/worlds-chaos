using System.Numerics;
using Chaos.Buildings;
using Chaos.Land;
using Chaos.Voxels;
using Xunit;

namespace Chaos.Tests;

public sealed class TransparentGlassTests
{
    private static readonly ChaosBuildingLibrary Lib = ChaosBuildingLibrary.Default;

    [Fact]
    public void Cottage_and_porte_enterable_windows_are_glazed_with_clear_glass_and_valid()
    {
        var rules = CottageRules.Load(Lib.RootDirectory);
        foreach (string id in (string[])["mapmaker", "kiln", "customs", "packet", "yali", "baths", "mercer", "chandler", "coffee"])
        {
            var proof = ChaosCottage.Prove(rules.Plan(id));
            Assert.Empty(proof.Problems);
            var model = proof.Model;
            uint[] slots = model.ResolveSlotTable(proof.Paint);

            int frontClear = 0;
            int rearClear = 0;
            int upperOpaque = 0;
            for (int y = 0; y < model.SizeY; y++)
            for (int z = 0; z < model.SizeZ; z++)
            for (int x = 0; x < model.SizeX; x++)
            {
                uint slot = slots[model.At(x, y, z)];
                if (slot == ChaosCottageSlot.ClearGlass)
                {
                    if (z < proof.ZeroZ) frontClear++;
                    else rearClear++;
                }
                else if (y >= 42 && slot is ChaosCottageSlot.WindowGlow or ChaosCottageSlot.UpperGlass)
                {
                    upperOpaque++;
                }
            }

            Assert.True(frontClear > 0, $"{id} should glaze its front ground-floor enterable windows with ClearGlass.");
            Assert.True(rearClear > 0, $"{id} should glaze its rear ground-floor enterable windows with ClearGlass.");
            if (id == "mapmaker")
                Assert.True(upperOpaque > 0, "Upper dormer/turret/gable windows without furnished upper rooms should remain opaque backlit glass.");
        }
    }

    [Fact]
    public void Porte_clear_glass_pane_breaks_at_glass_strength_and_opens_collision_shell()
    {
        Assert.Equal(ChaosStructureSlot.WindowGlass, PortePart.Material(ChaosCottageSlot.ClearGlass));

        var rules = CottageRules.Load(Lib.RootDirectory);
        var plan = rules.Plan("customs");
        var proof = ChaosCottage.Prove(plan);
        var house = new PorteHouse("test/customs", plan, proof, Vector3.Zero, Quaternion.Identity, 1000, null);
        var g = house.Hall.Grid;

        // Locate a ClearGlass voxel inside a front casement window.
        int gx = -1, gy = -1, gz = -1;
        for (int z = 0; z < proof.ZeroZ && gx < 0; z++)
        for (int y = 15; y < 29 && gx < 0; y++)
        for (int x = 0; x < g.SizeX; x++)
        {
            if (g.Cells[x + g.SizeX * (y + g.SizeY * z)] == ChaosCottageSlot.ClearGlass)
            {
                (gx, gy, gz) = (x, y, z);
                break;
            }
        }
        Assert.True(gx >= 0, "Customs House should have ClearGlass voxels in its front casements.");

        Vector3 paneWorld = new Vector3(gx + 0.5f, gy + 0.5f, gz + 0.5f) * g.Pitch;
        int carved = house.Hall.Carve(paneWorld, radius: 0.14f, power: 1.0f, out uint hitMaterial);
        Assert.True(carved > 0, "A light shot should shatter ClearGlass panes.");
        Assert.Equal(ChaosStructureSlot.WindowGlass, hitMaterial);
        Assert.Equal(0u, house.Hall.Grid.Cells[gx + g.SizeX * (gy + g.SizeY * gz)]);
    }

    [Fact]
    public void Cottage_palette_and_session_register_clear_glass_as_see_through()
    {
        Assert.Contains(ChaosCottageSlot.ClearGlass, ChaosCottagePalette.SeeThroughSlots);
        Assert.Contains(ChaosCottagePalette.Occlusion, o => o.MaterialSlot == ChaosCottageSlot.ClearGlass && !o.Occludes);

        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var info = game.Country.StartCottage().Readout();
            Assert.True(info.SolidVoxels > 0);
            Assert.True(info.Chunks > 0);
        });
    }
}
