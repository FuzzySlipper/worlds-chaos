using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class VoxelTerrainTests
{
    private static readonly FpsInputFrame Still = default;
    private static readonly FpsInputFrame WalkForward = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    private static EngineTestHost CreateHostWithContent()
    {
        string shaderPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        Assert.True(File.Exists(shaderPath), $"Expected cubes.wgsl at {shaderPath}");
        return EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                ["shaders/cubes.wgsl"] = File.ReadAllBytes(shaderPath),
            },
        });
    }

    [Fact]
    public void Country_mode_populates_three_concentric_small_cube_rings_and_grounds_player_on_redgate()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: true);
            ChaosVoxelCountry country = game.Country;

            Assert.Equal(ChaosMode.Country, game.Mode);
            Assert.True(country.Palette.HasCubeShader, "Expected content/shaders/cubes.wgsl to load.");
            Assert.True(country.AllSettled, "All three rings should be synchronously filled on startup.");

            // Origin must start aligned to the 64 m Ring 2 chunk boundary so all 3 rings stay in lockstep.
            Assert.Equal(0, country.OriginX % ChaosVoxelCountry.RebaseQuantum);
            Assert.Equal(0, country.OriginZ % ChaosVoxelCountry.RebaseQuantum);
            Assert.InRange(game.Player.Feet.X, 0f, ChaosVoxelCountry.RebaseQuantum);
            Assert.InRange(game.Player.Feet.Z, 0f, ChaosVoxelCountry.RebaseQuantum);

            ChaosCountryReadout before = country.Readout(game.Player.Feet);
            Assert.True(before.Near.EngineChunks > 0 && before.Near.SolidVoxels > 0);
            Assert.True(before.Mid.EngineChunks > 0 && before.Mid.SolidVoxels > 0);
            Assert.True(before.Far.EngineChunks > 0 && before.Far.SolidVoxels > 0);
            Assert.Equal("Redgate", before.NearestSiteName);
            Assert.True(before.NearestSiteDistance < 2.0);

            // Walk across Redgate's 12.5 cm small-cube plateau and verify player stays grounded.
            Vector3 startFeet = game.Player.Feet;
            for (int i = 0; i < 45; i++)
            {
                game.Step(WalkForward, 1f / 60);
                country.Step(game.Player.Feet);
            }

            float moved = Vector2.Distance(new Vector2(startFeet.X, startFeet.Z), new Vector2(game.Player.Feet.X, game.Player.Feet.Z));
            Assert.True(moved > 1.5f, $"Expected player to walk across 12.5 cm cubes, moved only {moved:0.00} m");
            Assert.True(game.Player.Grounded, "Player should remain grounded on 12.5 cm small-cube terrain.");
            Assert.InRange(MathF.Abs(game.Player.Feet.Y - startFeet.Y), 0f, 0.25f);
        });
    }

    [Fact]
    public void Jumping_over_a_kilometre_to_northbank_rebases_origin_streams_new_rings_and_evicts_old_chunks()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            ChaosSite redgate = country.Land.Redgate;
            ChaosSite northbank = country.Land.Northbank;

            double separation = Math.Sqrt(Math.Pow(northbank.X - redgate.X, 2) + Math.Pow(northbank.Z - redgate.Z, 2));
            Assert.True(separation >= 1000, $"Expected >= 1 km separation, got {separation:0.0} m");

            long originBeforeX = country.OriginX;
            long originBeforeZ = country.OriginZ;

            game.JumpToSite(northbank);

            Assert.Equal(1, country.OriginRebases);
            Assert.True(country.OriginX != originBeforeX || country.OriginZ != originBeforeZ);
            Assert.Equal(0, country.OriginX % ChaosVoxelCountry.RebaseQuantum);
            Assert.Equal(0, country.OriginZ % ChaosVoxelCountry.RebaseQuantum);
            Assert.True(country.AllSettled);

            ChaosCountryReadout after = country.Readout(game.Player.Feet);
            Assert.Equal("Northbank", after.NearestSiteName);
            Assert.True(after.NearestSiteDistance < 2.0);
            Assert.True(after.Near.EvictedChunks > 0, "Old Redgate near chunks should have been evicted.");
            Assert.True(after.Mid.EvictedChunks > 0, "Old Redgate mid chunks should have been evicted.");
            Assert.True(after.Far.EvictedChunks > 0, "Old Redgate far chunks should have been evicted.");

            // Stepping on Northbank's 12.5 cm plateau must remain solidly grounded after origin rebase.
            for (int i = 0; i < 30; i++) game.Step(Still, 1f / 60);
            Assert.True(game.Player.Grounded, "Player should stand grounded on Northbank after origin rebase.");
            Assert.InRange(Math.Abs(game.Player.Feet.Y - northbank.Elevation), 0.0, 0.25);
        });
    }

    [Fact]
    public void Crater_blast_removes_small_cubes_and_persists_across_eviction_and_return()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;

            ulong solidBefore = country.NearRing.ReadStats().SolidVoxels;

            // Aim down at the 12.5 cm ground ahead of our feet and blast a stratified crater.
            game.Player.LookBy(0, -55);
            ChaosBlastResult blast = game.BlastAhead(radiusMetres: 1.5f);

            Assert.True(blast.Hit, "Expected crosshair ray to hit Ring 0 terrain.");
            Assert.True(blast.RemovedVoxels > 40, $"Expected > 40 small cubes cleared, got {blast.RemovedVoxels}");
            Assert.Equal(blast.RemovedVoxels, country.NearRing.RecordedEditCount);

            ulong solidAfterBlast = country.NearRing.ReadStats().SolidVoxels;
            Assert.True(solidAfterBlast < solidBefore, $"Expected solid voxel count to drop ({solidBefore} -> {solidAfterBlast})");
            Assert.Equal(solidBefore - (ulong)blast.RemovedVoxels, solidAfterBlast);

            // Jump >1 km to Northbank (evicting every Redgate Ring 0 chunk), then return to Redgate.
            game.JumpToSite(country.Land.Northbank);
            Assert.True(country.NearRing.EvictedChunks > 0);
            game.JumpToSite(country.Land.Redgate);

            ulong solidAfterReturn = country.NearRing.ReadStats().SolidVoxels;
            Assert.Equal(solidAfterBlast, solidAfterReturn);
        });
    }

    [Fact]
    public void Flight_debug_commands_and_mode_switching_work_cleanly()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);

            string countryInspect = game.Inspect();
            Assert.Contains("mode=country", countryInspect);
            Assert.Contains("near=", countryInspect);

            // Toggle flight on, fly forward, then land back down.
            game.SetFlying(true);
            Assert.True(game.Flying);
            for (int i = 0; i < 20; i++) game.Step(WalkForward, 1f / 60);
            game.SetFlying(false);
            Assert.False(game.Flying);

            // Switch to town mode and verify the Redgate/convoy simulation starts cleanly.
            string townInspect = game.SetMode("town");
            Assert.Equal(ChaosMode.Town, game.Mode);
            Assert.Contains("mode=town", townInspect);
            Assert.Contains("Redgate", townInspect);

            // Switch back to country mode cleanly.
            string backInspect = game.SetMode("country");
            Assert.Equal(ChaosMode.Country, game.Mode);
            Assert.Contains("mode=country", backInspect);
        });
    }

    [Fact]
    public void Grass_and_tree_modes_switch_live_and_voxel_grass_adds_non_collidable_small_cubes()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: true);
            ChaosVoxelCountry country = game.Country;

            // Move off Redgate's stone pad onto surrounding grassy terrain so voxel grass grows inside Ring 0.
            ChaosSite ashvale = country.Land.Sites.First(s => s.Id == "ashvale");
            game.JumpToSite(ashvale);

            string noneOut = game.SetGrass("none");
            Assert.Contains("grass=None", noneOut);
            ulong solidNone = country.NearRing.ReadStats().SolidVoxels;

            string voxelsOut = game.SetGrass("voxels");
            Assert.Contains("grass=Voxels", voxelsOut);
            ulong solidVoxels = country.NearRing.ReadStats().SolidVoxels;
            Assert.True(solidVoxels > solidNone + 1000, $"Expected real voxel grass to add >1000 cubes, delta={solidVoxels - solidNone}");

            string cubeFloraOut = game.SetGrass("cube-flora");
            Assert.Contains("grass=CubeFlora", cubeFloraOut);
            Assert.Equal(solidNone, country.NearRing.ReadStats().SolidVoxels);

            string daggerFloraOut = game.SetGrass("dagger-flora");
            Assert.Contains("grass=DaggerFlora", daggerFloraOut);
            Assert.Equal(solidNone, country.NearRing.ReadStats().SolidVoxels);

            string hybridTreesOut = game.SetTrees("hybrid");
            Assert.Contains("trees=HybridSprites:", hybridTreesOut);
            Assert.Equal(ChaosTreeMode.HybridSprites, country.TreeMode);

            string cubeTreesOut = game.SetTrees("cubes");
            Assert.Contains("trees=Cubes:", cubeTreesOut);
            Assert.Equal(ChaosTreeMode.Cubes, country.TreeMode);

            // Verify land weather overrides (fine/mist/rain/storm), graphics toggle (max <-> classic), post-FX toggle, and coastal jump work cleanly.
            Assert.Contains("weather=Fine", game.SetWeather("fine"));
            Assert.Contains("weather=Mist", game.SetWeather("mist"));
            Assert.Contains("weather=Rain", game.SetWeather("rain"));
            Assert.Contains("weather=Storm", game.SetWeather("storm"));
            Assert.Contains("weather=Fine", game.SetWeather("golden"));
            Assert.Contains("gfx=classic", game.SetGraphics("classic"));
            Assert.Contains("gfx=max", game.SetGraphics("max"));
            Assert.Contains("post=False", game.SetPost(false));
            Assert.Contains("post=True", game.SetPost(true));
            Assert.False(country.ProbesEnabled);
            Assert.Contains("probes=True", game.SetProbes(true));
            Assert.Contains("probes=False", game.SetProbes(false));
            Assert.Contains("mode=country", game.GoTo("coast"));
        });
    }

    [Fact]
    public void Wilderness_cottage_builds_6_25cm_voxels_with_reliefs_exclusions_and_rebases_cleanly()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;

            ChaosCottageReadout info = country.Cottage.Readout();
            Assert.True(info.Chunks >= 40, $"Expected cottage to span >= 40 chunks, got {info.Chunks}");
            Assert.True(info.SolidVoxels >= 100_000, $"Expected detailed 6.25 cm cottage voxels, got {info.SolidVoxels}");
            Assert.True(info.ReliefMaterials >= 12, $"Expected half-cube relief materials, got {info.ReliefMaterials}");
            Assert.True(country.Cottage.ExcludesTree(info.WorldX, info.WorldZ));
            Assert.False(country.Cottage.ExcludesTree(info.WorldX + 40, info.WorldZ + 40));

            string inspect = game.InspectCottage();
            Assert.Contains("cottage=", inspect);
            Assert.Contains("reliefs=", inspect);

            // Jump to the cottage approach path and verify rebasing keeps solid cottage voxels intact and player grounded.
            string gotoOut = game.GoTo("cottage");
            Assert.Contains("mode=country", gotoOut);
            for (int i = 0; i < 20; i++) game.Step(Still, 1f / 60);
            Assert.True(game.Player.Grounded, "Player should stand grounded on the cottage meadow approach path.");
            Assert.Equal(info.SolidVoxels, country.Cottage.Readout().SolidVoxels);
        });
    }
}
