using System.Numerics;
using Chaos.Buildings;
using Chaos.Saving;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Developing;

namespace Chaos.Tests;

public sealed class BuildingContentTests
{
    private static string RepoBuildingsDirectory() =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "buildings"));

    [Fact]
    public void BuildingContentManifest_names_every_file_in_content_buildings()
    {
        string dir = RepoBuildingsDirectory();
        string[] onDisk = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .Select(path => ChaosBuildingLibrary.ContentPrefix + Path.GetRelativePath(dir, path).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();

        Assert.NotEmpty(onDisk);
        Assert.Contains("buildings/palettes.json", onDisk);
        Assert.Contains(CottageRules.ContentPath, onDisk);
        Assert.Contains(BuildingStyles.ContentPath, onDisk);
        Assert.Equal(onDisk, BuildingContentManifest.Entries);
    }

    [Fact]
    public void Building_library_palettes_cottages_and_styles_load_from_engine_content_matching_disk()
    {
        string dir = RepoBuildingsDirectory();
        Dictionary<string, ReadOnlyMemory<byte>> staged = StageBuildingContent(dir);

        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions { Content = staged });
        host.Call(engine =>
        {
            ChaosBuildingLibrary fromContent = ChaosBuildingLibrary.Load(engine);
            ChaosBuildingLibrary fromDisk = ChaosBuildingLibrary.Load(dir);

            Assert.True(fromContent.IsFromContent);
            Assert.False(fromDisk.IsFromContent);

            Assert.Equal(fromDisk.Palettes.DefaultId, fromContent.Palettes.DefaultId);
            Assert.Equal(
                fromDisk.Palettes.Palettes.Keys.OrderBy(k => k, StringComparer.Ordinal),
                fromContent.Palettes.Palettes.Keys.OrderBy(k => k, StringComparer.Ordinal));

            Assert.Equal(
                fromDisk.Buildings.Keys.OrderBy(k => k, StringComparer.Ordinal),
                fromContent.Buildings.Keys.OrderBy(k => k, StringComparer.Ordinal));
            foreach ((string id, ChaosBuilding diskB) in fromDisk.Buildings)
            {
                ChaosBuilding contentB = fromContent.Get(id);
                Assert.Equal(diskB.Name, contentB.Name);
                Assert.Equal((diskB.SizeX, diskB.SizeY, diskB.SizeZ), (contentB.SizeX, contentB.SizeY, contentB.SizeZ));
                Assert.Equal(diskB.Meta.DefaultPalette, contentB.Meta.DefaultPalette);
            }

            CottageRules contentCottages = fromContent.LoadCottages();
            CottageRules diskCottages = fromDisk.LoadCottages();
            Assert.Equal(diskCottages.Reference, contentCottages.Reference);
            Assert.Equal(
                diskCottages.Households.Keys.OrderBy(k => k, StringComparer.Ordinal),
                contentCottages.Households.Keys.OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal(
                diskCottages.Homes.Keys.OrderBy(k => k, StringComparer.Ordinal),
                contentCottages.Homes.Keys.OrderBy(k => k, StringComparer.Ordinal));

            BuildingStyles contentStyles = fromContent.LoadStyles();
            BuildingStyles diskStyles = fromDisk.LoadStyles();
            Assert.Equal(diskStyles.BlockSide, contentStyles.BlockSide);
            Assert.Equal(
                diskStyles.Sets.Keys.OrderBy(k => k, StringComparer.Ordinal),
                contentStyles.Sets.Keys.OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal(
                diskStyles.Blocks.Keys.OrderBy(k => k, StringComparer.Ordinal),
                contentStyles.Blocks.Keys.OrderBy(k => k, StringComparer.Ordinal));

            StyleInventory inv = StyleInventory.Collect(fromContent, contentCottages);
            Assert.Empty(contentStyles.Check(inv, fromContent.Palettes));
        });
    }

    [Fact]
    public void ChaosProduct_starts_and_runs_building_commands_from_engine_content()
    {
        string contentRoot = Path.GetFullPath(Path.Combine(RepoBuildingsDirectory(), ".."));
        Dictionary<string, ReadOnlyMemory<byte>> staged = StageBuildingContent(Path.Combine(contentRoot, "buildings"));
        foreach (string tuningFile in Directory.GetFiles(Path.Combine(contentRoot, "tuning"), "*.json", SearchOption.TopDirectoryOnly))
        {
            string rel = "tuning/" + Path.GetFileName(tuningFile);
            staged[rel] = File.ReadAllBytes(tuningFile);
        }

        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions { Content = staged });
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            Assert.True(ChaosBuildingLibrary.Default.IsFromContent);

            for (int i = 0; i < 15; i++)
                game.Step(default, 1f / 60f);

            Assert.True(game.Player.Grounded, "Player should stand grounded when started from Engine content.");
            string homeReply = game.PreviewHome("seeded");
            Assert.Contains("home=", homeReply);
            Assert.Empty(game.World.Warned);
        });
    }

    [Fact]
    public void Fire_refusal_keeps_game_running_blasts_harmful_developer_page_informed_and_loads_burning_desktop_save()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            int editsBefore;
            Vector3 feetBefore;

            // 1. Desktop session with live Engine fire: blast ground, light fire, and save while fire is active.
            using (ChaosProduct desktop = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                desktop.Start();
                Assert.True(desktop.Country.FireSystem.Available);
                for (int i = 0; i < 6; i++) desktop.Step(default, 1f / 60f);

                desktop.Player.LookBy(0, -55);
                ChaosBlastResult firstBlast = desktop.BlastAhead(radiusMetres: 1.5f);
                Assert.True(firstBlast.Hit && firstBlast.RemovedVoxels > 20);

                desktop.LightFireAhead();
                Assert.True(desktop.Country.FireSystem.Ignitions > 0);
                Assert.True(desktop.Country.FireSystem.HasHeat);
                for (int i = 0; i < 6; i++) desktop.Step(default, 1f / 60f);

                editsBefore = desktop.Country.NearRing.RecordedEditCount;
                feetBefore = desktop.Player.Feet;
                Assert.True(editsBefore >= firstBlast.RemovedVoxels);
                desktop.Shutdown();
            }

            // 2. Resume that exact save when Engine Fire.Create refuses (as on single-threaded WASM where no fire worker starts).
            using (ChaosProduct browser = ChaosProduct.ResumeFromStore(
                engine,
                store,
                includeTrees: false,
                createFire: _ => throw new EngineCallException(
                    "fire.create",
                    "the fire worker did not start: Resource temporarily unavailable (os error 6)",
                    1)))
            {
                browser.Start();
                Assert.False(browser.Country.FireSystem.Available);
                Assert.False(string.IsNullOrWhiteSpace(browser.Country.FireSystem.UnavailableReason));
                Assert.Contains("does not spread here", browser.InspectFire(), StringComparison.OrdinalIgnoreCase);

                string worldPage = new MenuDebugModule(() => [browser.WorldPage()]).Data("world").Message;
                Assert.Contains("Fire does not spread here", worldPage, StringComparison.OrdinalIgnoreCase);

                // Every saved terrain edit and player position survived reload with zero loss.
                Assert.Equal(editsBefore, browser.Country.NearRing.RecordedEditCount);
                Assert.InRange(Vector3.Distance(browser.Player.Feet, feetBefore), 0f, 0.25f);
                for (int i = 0; i < 10; i++) browser.Step(default, 1f / 60f);
                Assert.True(browser.Player.Grounded);

                // Actions that would normally ignite fire still deal their other harm cleanly without throwing.
                browser.Player.LookBy(45, 0);
                ChaosBlastResult secondBlast = browser.BlastAhead(radiusMetres: 1.5f);
                Assert.True(secondBlast.Hit && secondBlast.RemovedVoxels > 10);
                Assert.True(browser.Country.NearRing.RecordedEditCount > editsBefore);

                Assert.Contains("does not spread here", browser.LightFireAhead(), StringComparison.OrdinalIgnoreCase);
                Assert.Contains("does not spread here", browser.SplashOilAhead(), StringComparison.OrdinalIgnoreCase);
                Assert.Contains("does not spread here", browser.WetFireAhead(), StringComparison.OrdinalIgnoreCase);
                browser.Country.FireSystem.Ignite(browser.Player.Feet);
                browser.Country.FireSystem.OnOriginMoved();
                Assert.False(browser.Country.FireSystem.Step(1f / 60f));
                Assert.Empty(browser.World.Warned);
            }
        });
    }

    private static Dictionary<string, ReadOnlyMemory<byte>> StageBuildingContent(string buildingsDir)
    {
        Dictionary<string, ReadOnlyMemory<byte>> map = new(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(buildingsDir, "*.json", SearchOption.AllDirectories))
        {
            string rel = ChaosBuildingLibrary.ContentPrefix + Path.GetRelativePath(buildingsDir, file).Replace('\\', '/');
            map[rel] = File.ReadAllBytes(file);
        }
        return map;
    }
}
