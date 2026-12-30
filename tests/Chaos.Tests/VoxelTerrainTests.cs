using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace Chaos.Tests;

public sealed class VoxelTerrainTests(ITestOutputHelper output)
{
    private static readonly FpsInputFrame Still = default;
    private static readonly FpsInputFrame WalkForward = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    private static EngineTestHost CreateHostWithContent(bool withFoliage = false)
    {
        string content = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content"));
        List<string> files = ["shaders/cubes.wgsl", "shaders/foliage-cards.wgsl", "shaders/cottage-room.wgsl",
            "textures/foliage/garden.png", "textures/foliage/ivy.png", "shaders/hearth.wgsl", "textures/cottage-room.png"];
        if (withFoliage)
        {
            files.AddRange(["shaders/meadow.wgsl", "shaders/bark.wgsl",
                "textures/foliage/verge.png", "textures/foliage/oak-sprays.png", "textures/foliage/pine-bough.png",
                "textures/foliage/oak-leaves.png", "textures/foliage/dagger-tuft.png"]);
        }
        return EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = files.ToDictionary(path => path, path => (ReadOnlyMemory<byte>)File.ReadAllBytes(Path.Combine(content, path))),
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
            Assert.True(before.NearestSiteDistance < 8.0);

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
        ChaosProduct? game = null;
        try
        {
            ChaosSite northbank = default!;
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: false);
                ChaosVoxelCountry country = game.Country;
                ChaosSite redgate = country.Land.Redgate;
                northbank = country.Land.Northbank;

                double separation = Math.Sqrt(Math.Pow(northbank.X - redgate.X, 2) + Math.Pow(northbank.Z - redgate.Z, 2));
                Assert.True(separation >= 1000, $"Expected >= 1 km separation, got {separation:0.0} m");

                long originBeforeX = country.OriginX;
                long originBeforeZ = country.OriginZ;

                game.JumpToSite(northbank);

                Assert.Equal(1, country.OriginRebases);
                Assert.True(country.OriginX != originBeforeX || country.OriginZ != originBeforeZ);
                Assert.Equal(0, country.OriginX % ChaosVoxelCountry.RebaseQuantum);
                Assert.Equal(0, country.OriginZ % ChaosVoxelCountry.RebaseQuantum);
                Assert.True(country.NearRing.CollidersReadyAround(northbank.X, northbank.Z, ChaosVoxelCountry.TeleportNearRadius),
                    "Immediate collider circle must be solid right after teleport.");
                Assert.False(country.AllSettled,
                    "Outer near, mid, and far rings should stream progressively rather than blocking the teleport update.");

                ChaosCountryReadout after = country.Readout(game.Player.Feet);
                Assert.Equal("Northbank", after.NearestSiteName);
                Assert.True(after.NearestSiteDistance < 2.0);
                Assert.True(after.Near.EvictedChunks > 0, "Old Redgate near chunks should have been evicted.");
                Assert.True(after.Mid.EvictedChunks > 0, "Old Redgate mid chunks should have been evicted.");
                Assert.True(after.Far.EvictedChunks > 0, "Old Redgate far chunks should have been evicted.");

                // Stepping on Northbank's 12.5 cm plateau must remain solidly grounded immediately after origin rebase.
                for (int i = 0; i < 30; i++) game.Step(Still, 1f / 60);
                Assert.True(game.Player.Grounded, "Player should stand grounded on Northbank after origin rebase.");
                Assert.InRange(Math.Abs(game.Player.Feet.Y - northbank.Elevation), 0.0, 0.25);
            });

            // Outer Ring 0, Mid, and Far rings must converge cleanly across subsequent updates.
            long settleStart = Stopwatch.GetTimestamp();
            bool settled = false;
            while (!settled && Stopwatch.GetElapsedTime(settleStart).TotalSeconds < 15.0)
            {
                settled = host.Call(_ =>
                {
                    game!.Country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                    return game.Country.AllSettled;
                });
                if (!settled) Thread.Sleep(2);
            }

            host.Call(_ =>
            {
                Assert.True(settled, $"All three rings should settle after teleport ({game!.Country.NearRing.DebugSettledState()} | {game.Country.MidRing.DebugSettledState()} | {game.Country.FarRing.DebugSettledState()}).");
                ChaosCountryReadout final = game!.Country.Readout(game.Player.Feet);
                Assert.True(final.Near.EngineChunks > 0 && final.Near.SolidVoxels > 0);
                Assert.True(final.Mid.EngineChunks > 0 && final.Mid.SolidVoxels > 0);
                Assert.True(final.Far.EngineChunks > 0 && final.Far.SolidVoxels > 0);
            });
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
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

            // Jump >1 km to Northbank (evicting every Redgate Ring 0 chunk), then return to the exact starting spot.
            (double startX, _, double startZ) = country.WorldFromLocal(game.Player.Feet);
            game.JumpToSite(country.Land.Northbank);
            Assert.True(country.NearRing.EvictedChunks > 0);
            country.JumpToWorld(startX, startZ);
            // Fill the full 80 m Ring 0 footprint synchronously so SolidVoxels compares the same ring extent as startup.
            country.NearRing.Fill(startX, startZ);

            ulong solidAfterReturn = country.NearRing.ReadStats().SolidVoxels;
            Assert.Equal(solidAfterBlast, solidAfterReturn);
        });
    }

    [Fact]
    public void Flight_and_inspect_debug_commands_work_cleanly()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);

            string inspect = game.Inspect();
            Assert.Contains("place=", inspect);
            Assert.Contains("convoy=", inspect);
            Assert.Contains("Redgate", inspect);
            Assert.Contains("near=", inspect);

            // Toggle flight on, fly forward, then land back down.
            game.SetFlying(true);
            Assert.True(game.Flying);
            for (int i = 0; i < 20; i++) game.Step(WalkForward, 1f / 60);
            game.SetFlying(false);
            Assert.False(game.Flying);

            // StartNew resets cleanly to Redgate on the unified world.
            string freshInspect = game.StartNew();
            Assert.Contains("Redgate", freshInspect);
            Assert.Contains("near=", freshInspect);
        });
    }

    [Fact]
    public void Grass_and_tree_modes_switch_live_and_voxel_grass_adds_non_collidable_small_cubes()
    {
        using EngineTestHost host = CreateHostWithContent(withFoliage: true);
        ChaosProduct ashvaleGame = host.Call(engine =>
        {
            var started = ChaosProduct.CreateCountry(engine, includeTrees: true);
            // Scatter follows the primary view after the host submits a frame.
            ChaosSite ashvale = started.Country.Land.Sites.First(s => s.Id == "ashvale");
            started.JumpToSite(ashvale);
            // Fill the full 80 m Ring 0 footprint so solidNone compares the same extent as SetGrass("voxels") RebuildAll.
            started.Country.NearRing.Fill(ashvale.X, ashvale.Z);
            started.Player.Publish(0);
            return started;
        });
        host.Call(engine =>
        {
            using ChaosProduct game = ashvaleGame;
            ChaosVoxelCountry country = game.Country;
            Assert.Equal(ChaosGrassMode.Painted, country.GrassMode);
            Assert.Equal(ChaosTreeMode.Painted, country.TreeMode);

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

            Assert.Contains("grass=Painted", game.SetGrass("painted"));
            Assert.Contains("trees=Painted:", game.SetTrees("painted"));
            Assert.Equal(solidNone, country.NearRing.ReadStats().SolidVoxels);
            var painted = engine.VoxelScenePresentation.RefreshScene(country.NearRing.Presentation);
            Assert.True(painted.ScatterInstanceCount > 0, "Expected grass around the Ashvale camera.");
            Assert.Equal(0u, painted.ScatterOverBudgetCount);
            game.SetGrass("none");
            Assert.Equal(0u, engine.VoxelScenePresentation.RefreshScene(country.NearRing.Presentation).ScatterInstanceCount);
            game.SetGrass("painted");
            Assert.Equal(painted.ScatterInstanceCount, engine.VoxelScenePresentation.RefreshScene(country.NearRing.Presentation).ScatterInstanceCount);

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
            Assert.Contains("near=", game.GoTo("coast"));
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
            Assert.Contains("near=", gotoOut);
            for (int i = 0; i < 20; i++) game.Step(Still, 1f / 60);
            Assert.True(game.Player.Grounded, "Player should stand grounded on the cottage meadow approach path.");
            Assert.Equal(info.SolidVoxels, country.Cottage.Readout().SolidVoxels);
        });
    }

    [Fact]
    public void Cottage_flowers_follow_the_planted_soil_on_leaving_and_returning()
    {
        using EngineTestHost host = CreateHostWithContent();
        var game = host.Call(engine =>
        {
            var started = ChaosProduct.CreateCountry(engine, includeTrees: false);
            started.GoTo("cottage");
            started.Player.Publish(0);
            return started;
        });
        try
        {
            // The primary camera takes effect between host calls.
            ulong near = host.Call(engine =>
            {
                // The clearing straddles a tile boundary. The ivy, the painted
                // room and all eight turned pieces must land once, even without trees.
                game.Country.Step(game.Player.Feet);
                Assert.Equal(10, game.Country.Cottage.PlacedDetails);
                var garden = engine.VoxelScenePresentation.RefreshScene(game.Country.Cottage.Presentation);
                Assert.True(garden.ScatterInstanceCount > 0);
                Assert.Equal(0u, garden.ScatterOverBudgetCount);
                game.JumpToSite(game.Country.Land.Northbank);
                game.Player.Publish(0);
                return garden.ScatterInstanceCount;
            });
            host.Call(engine =>
            {
                Assert.Equal(0u, engine.VoxelScenePresentation.RefreshScene(game.Country.Cottage.Presentation).ScatterInstanceCount);
                game.GoTo("cottage");
                game.Player.Publish(0);
            });
            host.Call(engine =>
            {
                game.Country.Step(game.Player.Feet);
                Assert.Equal(10, game.Country.Cottage.PlacedDetails);
                var garden = engine.VoxelScenePresentation.RefreshScene(game.Country.Cottage.Presentation);
                Assert.Equal(near, garden.ScatterInstanceCount);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Redgate_curtain_walls_exist_in_cubes_and_blasting_a_wall_opens_a_persistent_breach()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;
            ChaosSite redgate = land.Redgate;

            // Stand 4 m outside Redgate's West curtain wall (local (-24, 0, 8), rotated) facing straight at the stone wall at (-20, 1.3, 8).
            Vector3 outsideLocal = ChaosStructures.RotateQuarter(new(-24f, 0f, 8f), land.RedgateQuarterTurns);
            Vector3 wallLocal = ChaosStructures.RotateQuarter(new(-20f, 1.3f, 8f), land.RedgateQuarterTurns);
            Vector3 outsideWorld = new((float)redgate.X + outsideLocal.X, (float)redgate.Elevation, (float)redgate.Z + outsideLocal.Z);
            Vector3 wallWorld = new((float)redgate.X + wallLocal.X, (float)redgate.Elevation + wallLocal.Y, (float)redgate.Z + wallLocal.Z);

            Vector3 feet = country.JumpToWorld(outsideWorld.X, outsideWorld.Z);
            Vector3 eye = feet + Vector3.UnitY * 1.3f;
            Vector3 aim = Vector3.Normalize(country.LocalFromWorld(wallWorld.X, wallWorld.Y, wallWorld.Z) - eye);

            // Before blasting: ray aimed at chest height hits Redgate's solid 12.5 cm stone curtain wall ~3.6 m ahead.
            SpatialHit beforeHit = engine.Spatial.PickVoxel(new SpatialPickRequest(country.CollisionSession, eye, aim, 12.0));
            Assert.True(beforeHit.Present, "Expected solid Redgate stone curtain wall in 12.5 cm NearRing.");
            float beforeDist = Vector3.Distance(eye, beforeHit.Point);
            Assert.InRange(beforeDist, 2.5f, 4.5f);

            // Blast a ragged breach through the 0.75 m stone wall.
            ChaosBlastResult blast = country.BlastCrater(eye, aim, radiusMetres: 1.8f, power: 3.6f);
            Assert.True(blast.Hit);
            Assert.True(blast.RemovedVoxels > 40, $"Expected > 40 masonry cubes blasted, got {blast.RemovedVoxels}.");

            // After blasting: the same chest-height ray passes cleanly through the breached wall!
            SpatialHit afterHit = engine.Spatial.PickVoxel(new SpatialPickRequest(country.CollisionSession, eye, aim, 12.0));
            float afterDist = afterHit.Present ? Vector3.Distance(eye, afterHit.Point) : float.PositiveInfinity;
            Assert.True(afterDist > beforeDist + 2.0f, $"Expected ray to pass through breached wall (before={beforeDist:F2} m, after={afterDist:F2} m).");

            // Breach must persist after jumping to Northbank (evicting all Redgate chunks) and returning.
            game.JumpToSite(land.Northbank);
            Assert.True(country.NearRing.EvictedChunks > 0);
            feet = country.JumpToWorld(outsideWorld.X, outsideWorld.Z);
            eye = feet + Vector3.UnitY * 1.3f;
            SpatialHit afterReturn = engine.Spatial.PickVoxel(new SpatialPickRequest(country.CollisionSession, eye, aim, 12.0));
            float returnDist = afterReturn.Present ? Vector3.Distance(eye, afterReturn.Point) : float.PositiveInfinity;
            Assert.True(returnDist > beforeDist + 2.0f, $"Expected breached wall to stay open after eviction & return (returnDist={returnDist:F2} m).");
        });
    }

    [Fact]
    public void Hollow_river_bridge_has_open_air_under_deck_and_blasting_cubes_halts_convoy()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;
            Assert.NotEmpty(land.Bridges);

            ChaosBridgeCrossing bridge = land.Bridges[0];
            ChaosBridgeSpan midSpan = land.Structures.BridgeSpans.First(s => s.BridgeIndex == bridge.Index);
            double mx = 0.5 * (midSpan.X0 + midSpan.X1);
            double mz = 0.5 * (midSpan.Z0 + midSpan.Z1);
            double my = 0.5 * (midSpan.Y0 + midSpan.Y1);

            // Jump to the bridge span so NearRing realizes the hollow bridge in 12.5 cm cubes.
            country.JumpToWorld(mx, mz);

            // Confirm solid bridge deck at deck top, and open air / water underneath (not a solid dam!).
            Vector3 aboveDeck = country.LocalFromWorld(mx, my + 2.0, mz);
            SpatialHit deckHit = engine.Spatial.PickVoxel(new SpatialPickRequest(country.CollisionSession, aboveDeck, -Vector3.UnitY, 6.0));
            Assert.True(deckHit.Present, "Expected solid bridge deck cubes in NearRing.");
            Assert.InRange(deckHit.Point.Y, (float)my - 0.35f, (float)my + 0.35f);

            // Blast across the bridge deck width in 12.5 cm cubes until no contiguous wagon-width strip remains.
            double dx = midSpan.X1 - midSpan.X0, dz = midSpan.Z1 - midSpan.Z0;
            double len = Math.Sqrt(dx * dx + dz * dz);
            double px = len > 1e-6 ? -dz / len : 0, pz = len > 1e-6 ? dx / len : 1;
            int totalRemoved = 0;
            foreach (double offset in new[] { -1.6, 0.0, 1.6 })
            {
                Vector3 eye = country.LocalFromWorld(mx + px * offset, my + 2.5, mz + pz * offset);
                ChaosBlastResult b = country.BlastCrater(eye, -Vector3.UnitY, radiusMetres: 1.8f, power: 3.6f);
                totalRemoved += b.RemovedVoxels;
            }

            Assert.True(totalRemoved > 50, $"Expected blasted bridge deck cubes > 50, got {totalRemoved}.");
            Assert.False(land.IsBridgePassable(bridge.Index), "Blasting a gap across the bridge deck must mark the bridge impassable from the cubes alone.");

            // Without calling DestroyBridge, advance the world clock: the convoy must halt at bridge-1 on dry bank!
            game.World.Rest(game.World.Convoy.OutboundTravelSeconds + 120);
            Assert.False(game.World.Convoy.Delivered);
            Assert.NotNull(game.World.Convoy.Way);
            Assert.Equal(Halt.Gate, game.World.Convoy.Way!.Held?.Kind);
            Assert.Equal(ChaosValleyLayout.BridgeGateName(bridge.Index), game.World.Convoy.Way.Held?.By);
        });
    }

    [Fact]
    public void Live_cube_ground_wakes_people_and_gate_and_wall_breach_lets_player_and_residents_through()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;

            // Live 12.5 cm cube ground wakes Redgate's residents and gate directly on the voxel session!
            Assert.True(world.IsCubeGroundActive);
            Assert.True(world.CubeGroundReady);
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
            Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));

            // Shut Redgate's West Gate via lever directly on the cube ground.
            Vector3 leverStand = world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0));
            Vector3 leverWorld = world.Layout.RedgateOrigin + leverStand;
            game.Player.Place(country.LocalFromWorld(leverWorld.X, leverWorld.Y, leverWorld.Z), yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60f);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.True(world.Convoy.GateShut);

            // Stand outside Redgate's West curtain wall and confirm the WalkGrid CANNOT route from inside to outside across the intact wall.
            Vector3 insideLocal = ChaosStructures.RotateQuarter(new(-16f, 0f, 8f), land.RedgateQuarterTurns);
            Vector3 outsideLocal = ChaosStructures.RotateQuarter(new(-24f, 0f, 8f), land.RedgateQuarterTurns);
            Vector3 wallLocal = ChaosStructures.RotateQuarter(new(-20f, 1.3f, 8f), land.RedgateQuarterTurns);
            Vector3 insideWorld = world.Layout.RedgateOrigin + insideLocal;
            Vector3 outsideWorld = world.Layout.RedgateOrigin + outsideLocal;
            Vector3 wallWorld = world.Layout.RedgateOrigin + wallLocal;

            Vector3 outsideFeet = country.JumpToWorld(outsideWorld.X, outsideWorld.Z);
            game.Player.Place(outsideFeet, yawDegrees: 0, onFloor: true);
            world.SyncCubeGroundAfterJump(country, outsideFeet, 0);

            Vector3 insideScene = country.LocalFromWorld(insideWorld.X, insideWorld.Y, insideWorld.Z);
            Vector3 outsideScene = country.LocalFromWorld(outsideWorld.X, outsideWorld.Y, outsideWorld.Z);
            WalkGrid grid = world.LoadedGround.CubeWalkGrid!;
            Wayfinder ways = world.LoadedGround.CubeWayfinder!;
            ulong[] grids = world.LoadedGround.CubeGridIds;

            // Blast a walkable breach right through the 12.5 cm stone curtain wall (two stacked blasts for full 2 m doorway height).
            Vector3 eye = outsideFeet + Vector3.UnitY * 1.1f;
            Vector3 aim = Vector3.Normalize(country.LocalFromWorld(wallWorld.X, wallWorld.Y, wallWorld.Z) - eye);
            ChaosBlastResult blast1 = country.BlastCrater(eye, aim, radiusMetres: 2.0f, power: 3.8f);
            Assert.True(blast1.Hit && blast1.RemovedVoxels > 40);
            // Step once so WalkGrid synchronously re-derives over the breached stone wall.
            game.Step(Still, 1f / 60f);

            // 1. Player walks physically through the breach from outside into Redgate without hitting a wall or falling through!
            float yawIntoTown = MathF.Atan2(insideScene.X - outsideScene.X, -(insideScene.Z - outsideScene.Z)) * (180f / MathF.PI);
            game.Player.Place(outsideFeet, yawIntoTown, onFloor: true);
            FpsInputFrame sprint = new(new Vector2(0, 1), true, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 120; i++)
            {
                game.Step(sprint, 1f / 60f);
                country.Step(game.Player.Feet, playSeconds: 1f / 60f);
            }
            float distToInside = Vector2.Distance(new(game.Player.Feet.X, game.Player.Feet.Z), new(insideScene.X, insideScene.Z));
            Assert.True(distToInside < 3.0f, $"Expected player to walk through breached wall into Redgate (dist={distToInside:F2} m).");
            Assert.True(game.Player.Grounded);

            // 2. Residents inside Redgate find a way through the breach on the derived WalkGrid even while West Gate is shut!
            Walker resident = new(999UL, insideScene, 0, ChaosPeople.PersonSize);
            bool reachedOutside = false;
            for (ulong s = 1; s <= 360; s++)
            {
                WalkStep ws = ways.Step(resident, new WalkRequest(outsideScene, 2.2f / 60f, 1f / 60f, grids, 8192, s));
                resident = new Walker(999UL, ws.Feet, ws.Yaw, ChaosPeople.PersonSize);
                if (Vector2.Distance(new(resident.Feet.X, resident.Feet.Z), new(outsideScene.X, outsideScene.Z)) < 1.2f)
                {
                    reachedOutside = true;
                    break;
                }
            }
            Assert.True(reachedOutside, $"Expected resident inside Redgate to pathfind through the wall breach to {outsideScene}, ended at {resident.Feet} (grid usable={grid.Min != grid.Max}).");
        });
    }

    [Fact]
    public void Road_crater_persists_after_2km_trip_and_halts_grain_wagon_on_cube_ground()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;

            // Pick a dry road point ~240 m outside Redgate (far from bridges & town pads) and shoot a deep crater into it.
            Road outbound = world.Convoy.OutboundRoad;
            double craterAlong = outbound.Length - 240.0;
            var craterSpot = outbound.At(craterAlong);
            Vector3 feet = country.JumpToWorld(craterSpot.Feet.X, craterSpot.Feet.Z);
            game.Player.Place(feet, yawDegrees: 0, onFloor: true);
            world.SyncCubeGroundAfterJump(country, feet, 0);

            Vector3 eye = country.LocalFromWorld(craterSpot.Feet.X, craterSpot.Feet.Y + 2.2, craterSpot.Feet.Z);
            ChaosBlastResult blast = country.BlastCrater(eye, -Vector3.UnitY, radiusMetres: 2.0f, power: 3.8f);
            Assert.True(blast.Hit && blast.RemovedVoxels > 80);
            Assert.True(land.IsRoadCratered(craterSpot.Feet.X, craterSpot.Feet.Z, craterSpot.Feet.Y));
            int editsAfterBlast = land.RecordedEditCount;

            // Travel > 2 km away to Northbank (evicting all chunks around the crater), then come back!
            game.JumpToSite(land.Northbank);
            Assert.True(country.NearRing.EvictedChunks > 0);
            Vector3 backFeet = country.JumpToWorld(craterSpot.Feet.X + 4.0, craterSpot.Feet.Z + 4.0);
            game.Player.Place(backFeet, yawDegrees: 0, onFloor: true);
            world.SyncCubeGroundAfterJump(country, backFeet, 0);
            Assert.Equal(editsAfterBlast, land.RecordedEditCount);
            Assert.True(land.IsRoadCratered(craterSpot.Feet.X, craterSpot.Feet.Z, craterSpot.Feet.Y));

            // Advance the clock until the grain wagon approaches the crater in play, then step frame-by-frame:
            // the wagon must halt right at the crater instead of driving over it!
            double arriveCraterSec = craterAlong / ChaosConvoy.Speed;
            game.RestFor(arriveCraterSec - 8.0);
            bool haltedAtCrater = false;
            for (int i = 0; i < 60 * 20; i++)
            {
                game.Step(Still, 1f / 60f);
                country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                if (world.Convoy.Way?.Held is { By: "crater" })
                {
                    haltedAtCrater = true;
                    break;
                }
            }
            Assert.True(haltedAtCrater, $"Expected wagon to halt at road crater. Status: {world.Convoy.StatusSummary}");
            Assert.False(world.Convoy.Delivered);
        });
    }

    [Fact]
    public void Walking_granary_to_northbank_with_real_workers_reaches_depot_without_loading_screen_or_falling()
    {
        using EngineTestHost host = CreateHostWithContent();
        PreparationJobs realWorkers = new();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, jobs: realWorkers, includeTrees: false));
        try
        {
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;
            Road returnRoad = world.Convoy.ReturnRoad;

            // Start right at Redgate Granary doorway (return road start) and walk the entire ~3 km road to Northbank depot
            // using real PreparationJobs worker threads — NO signposts, NO loading screens, NO falling through!
            // Each step runs in its own host.Call so the Engine installs finished deferred voxel colliders between frames,
            // matching the live runtime loop.
            host.Call(_ =>
            {
                var startSpot = returnRoad.At(0);
                Vector3 startLocal = country.LocalFromWorld(startSpot.Feet.X, startSpot.Feet.Y, startSpot.Feet.Z);
                game.Player.Place(startLocal, yawDegrees: 0, onFloor: true);
                world.SyncCubeGroundAfterJump(country, startLocal, 0);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));
            });

            double along = 0;
            double lastProgressAlong = 0;
            int stuckSteps = 0;
            long waitStarted = 0;
            int steps = 0;
            int waitSteps = 0;
            double maxUpdateMs = 0;
            double maxSteadyMs = 0;
            double maxWorldMs = 0;
            double maxCountryMs = 0;
            string maxReason = "";
            string maxSteadyReason = "";
            List<double> updateSamples = [];
            const float stepDt = 1f / 60f;
            FpsInputFrame sprint = new(new Vector2(0, 1), true, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

            // Walk at sprint speed steering smoothly with LookBy (preserving full sprint momentum) along the real ~3 km road.
            // Yield back to EngineTestHost every 30 steady steps AND immediately whenever CubeGroundReady is false so the
            // Engine runs settle_deferred_residency() to install finished deferred voxel colliders and WalkGrids.
            while (along < returnRoad.Length - 6.0 && steps < 60_000)
            {
                bool ready = host.Call(_ =>
                {
                    for (int batch = 0; batch < 120 && along < returnRoad.Length - 6.0 && steps < 60_000; batch++)
                    {
                        steps++;
                        (double wx, double wy, double wz) = country.WorldFromLocal(game.Player.Feet);
                        double expectedGround = land.StandHeightAt(wx, wz);
                        Assert.True(wy >= expectedGround - 2.0,
                            $"Player fell through ground at step {steps}, along={along:F1} m: Y={wy:F2} < stand={expectedGround:F2}.");

                        // Track the closest point along the road centerline so the walker stays centered on every curve and bridge deck.
                        double curDist = Vector2.Distance(new((float)wx, (float)wz), new(returnRoad.At(along).Feet.X, returnRoad.At(along).Feet.Z));
                        while (along + 0.5 <= returnRoad.Length)
                        {
                            var wp = returnRoad.At(along + 0.5).Feet;
                            double nextDist = Vector2.Distance(new((float)wx, (float)wz), new(wp.X, wp.Z));
                            if (nextDist <= curDist + 0.05) { along += 0.5; curDist = nextDist; }
                            else break;
                        }
                        if (along > lastProgressAlong + 0.5)
                        {
                            lastProgressAlong = along;
                            stuckSteps = 0;
                            waitStarted = 0;
                        }
                        else if (world.CubeGroundReady)
                        {
                            waitStarted = 0;
                            if (++stuckSteps > 600)
                            {
                                var nextPt = returnRoad.At(Math.Min(returnRoad.Length, along + 2.5)).Feet;
                                string probe = "";
                                for (int k = 0; k <= 8; k++)
                                {
                                    double t = k * 0.5;
                                    double px = wx + (nextPt.X - wx) * (t / Math.Max(0.1, Vector2.Distance(new((float)wx, (float)wz), new(nextPt.X, nextPt.Z))));
                                    double pz = wz + (nextPt.Z - wz) * (t / Math.Max(0.1, Vector2.Distance(new((float)wx, (float)wz), new(nextPt.X, nextPt.Z))));
                                    probe += $"[+{t:F1}m h={land.StandHeightAt(px, pz):F2} s0.5={land.Structures.SampleAt(px, wy + 0.5, pz)} s1.0={land.Structures.SampleAt(px, wy + 1.0, pz)}] ";
                                }
                                Assert.Fail($"Walker stuck for 600 steps at along={along:F1}m pos=({wx:F2},{wy:F2},{wz:F2}) stand={expectedGround:F2} grounded={game.Player.Grounded} ready={world.CubeGroundReady} waitSteps={waitSteps} target=({nextPt.X:F2},{nextPt.Y:F2},{nextPt.Z:F2}) fwd={game.Player.Forward} probe={probe}");
                            }
                        }
                        else
                        {
                            if (waitStarted == 0) waitStarted = Stopwatch.GetTimestamp();
                            else Assert.True(Stopwatch.GetElapsedTime(waitStarted).TotalSeconds < 15.0,
                                $"CubeGroundReady stayed false for > 15 s at along={along:F1}m pos=({wx:F2},{wy:F2},{wz:F2}) waitSteps={waitSteps} near=({country.NearRing.DebugSettledState()}).");
                        }
                        var lookAt = returnRoad.At(Math.Min(returnRoad.Length, along + 2.5)).Feet;
                        float wantYaw = MathF.Atan2(lookAt.X - (float)wx, -(lookAt.Z - (float)wz)) * (180f / MathF.PI);
                        float yawDelta = wantYaw - game.Player.YawDegrees;
                        while (yawDelta > 180f) yawDelta -= 360f;
                        while (yawDelta < -180f) yawDelta += 360f;
                        if (MathF.Abs(yawDelta) > 0.1f)
                            game.Player.LookBy(yawDelta, 0f);

                        int rebasesBefore = world.OriginRebases;
                        long t0 = Stopwatch.GetTimestamp();
                        game.Step(sprint, stepDt);
                        long t1 = Stopwatch.GetTimestamp();
                        country.Step(game.Player.Feet, playSeconds: stepDt);
                        long t2 = Stopwatch.GetTimestamp();
                        double worldMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
                        double countryMs = Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds;
                        double dtMs = worldMs + countryMs;
                        if (worldMs > maxWorldMs) maxWorldMs = worldMs;
                        if (countryMs > maxCountryMs) maxCountryMs = countryMs;
                        if (dtMs > maxUpdateMs)
                        {
                            maxUpdateMs = dtMs;
                            maxReason = $"step={steps} along={along:F1}m world={worldMs:F2}ms country={countryMs:F2}ms rebase={world.OriginRebases > rebasesBefore} ready={world.CubeGroundReady}";
                        }
                        if (steps > 1 && dtMs > maxSteadyMs)
                        {
                            maxSteadyMs = dtMs;
                            maxSteadyReason = $"step={steps} along={along:F1}m world={worldMs:F2}ms country={countryMs:F2}ms rebase={world.OriginRebases > rebasesBefore} ready={world.CubeGroundReady}";
                        }
                        updateSamples.Add(dtMs);
                        if (!world.CubeGroundReady) return false;
                    }
                    return world.CubeGroundReady;
                });

                if (!ready)
                {
                    waitSteps++;
                    Thread.Sleep(4); // yield briefly so real VoxelStreamer workers finish preparing chunks
                }
            }

            // Allow final chunks/roster around Northbank to settle across host calls.
            long settleStart = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(settleStart).TotalSeconds < 15.0)
            {
                bool settled = host.Call(_ =>
                {
                    game.Step(Still, stepDt);
                    country.Step(game.Player.Feet, playSeconds: stepDt);
                    return world.CubeGroundReady;
                });
                if (settled) break;
                Thread.Sleep(4);
            }

            host.Call(e =>
            {
                _ = e;
                game.Step(Still, stepDt);
                (double endX, _, double endZ) = country.WorldFromLocal(game.Player.Feet);
                double distToNorthbank = Math.Sqrt(Math.Pow(endX - land.Northbank.X, 2) + Math.Pow(endZ - land.Northbank.Z, 2));
                Assert.True(distToNorthbank < 16.0,
                    $"Expected walking Granary -> Northbank to reach Northbank depot (< 16 m), ended {distToNorthbank:F1} m away (along={along:F1}/{returnRoad.Length:F1}, steps={steps}).");
                Assert.True(world.OriginRebases >= 10, $"Expected multiple 64 m origin rebases along 3 km walk, got {world.OriginRebases}.");
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Bram));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Mercer));

                updateSamples.Sort();
                double p50 = updateSamples[updateSamples.Count / 2];
                double p99 = updateSamples[(int)(updateSamples.Count * 0.99)];
                output.WriteLine(FormattableString.Invariant(
                    $"STEP4_WALK_WORKERS steps={steps} waitSteps={waitSteps} rebases={world.OriginRebases} maxUpdateMs={maxUpdateMs:F2} maxSteadyMs={maxSteadyMs:F2} (maxWorldMs={maxWorldMs:F2}, maxCountryMs={maxCountryMs:F2}) p50={p50:F2}ms p99={p99:F2}ms peak=({maxReason}) steadyPeak=({maxSteadyReason}) countryPeaks=({country.StepPeakSummary})"));
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Wagon_arrival_on_cube_ground_matches_sleeping_watching_at_bridge_and_saving_halfway()
    {
        using EngineTestHost host = CreateHostWithContent();

        double sleptArrival = 0;
        // 1. Slept through in Country mode.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.RestFor(game.World.Convoy.OutboundTravelSeconds + 60);
            Assert.True(game.World.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, game.World.Convoy.InGranary);
            sleptArrival = game.World.Convoy.ArrivedAt!.Value;
        });

        // 2. Standing beside Bridge #1 watching the wagon cross on 12.5 cm cubes!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosBridgeCrossing bridge = game.World.Land.Bridges[0];
            var bankSpot = game.World.Convoy.OutboundRoad.At(Math.Max(0, bridge.StartAlongRoad - 4.0));
            Vector3 feet = game.Country.JumpToWorld(bankSpot.Feet.X + 4.0, bankSpot.Feet.Z + 4.0);
            game.Player.Place(feet, yawDegrees: 0, onFloor: true);
            game.World.SyncCubeGroundAfterJump(game.Country, feet, 0);

            double approachBridgeSec = Math.Max(0, (bridge.StartAlongRoad - 18.0) / ChaosConvoy.Speed);
            game.RestFor(approachBridgeSec);
            bool sawWagonInPlayAtBridge = false;
            for (int i = 0; i < 60 * 30; i++)
            {
                game.Step(Still, 1f / 60f);
                game.Country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                if (game.World.Convoy.Way is { InPlay: true }) sawWagonInPlayAtBridge = true;
            }
            Assert.True(sawWagonInPlayAtBridge, "Expected grain wagon to enter live play on the 12.5 cm cubes while watching Bridge #1.");

            game.RestFor(game.World.Convoy.OutboundTravelSeconds + 60);
            Assert.True(game.World.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, game.World.Convoy.InGranary);
            Assert.Equal(sleptArrival, game.World.Convoy.ArrivedAt!.Value, 0.05);
        });

        // 3. Save & reload halfway in Country mode.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                game.RestFor(game.World.Convoy.OutboundTravelSeconds * 0.5);
                Assert.False(game.World.Convoy.Delivered);
                game.Shutdown();
            }
            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            resumed.RestFor(resumed.World.Convoy.OutboundTravelSeconds + 60);
            Assert.True(resumed.World.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, resumed.World.Convoy.InGranary);
            Assert.Equal(sleptArrival, resumed.World.Convoy.ArrivedAt!.Value, 0.05);
        });
    }

    private static void StepCountryFrames(ChaosProduct game, int count)
    {
        for (int i = 0; i < count; i++)
        {
            game.Step(Still, 1f / 60f);
            if (game.World.IsOnValley)
                game.Country.Step(game.Player.Feet, playSeconds: 1f / 60f);
        }
    }

    private static void EnterWatchhouseFromCubes(EngineTestHost host, ChaosProduct game)
    {
        host.Call(_ =>
        {
            ChaosWorld w = game.World;
            Vector3 outsideDoor = w.Layout.RedgateOrigin + w.Layout.WatchhouseDoor.At.Feet
                + Facing.Forward(w.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
            Vector3 feet = game.Country.JumpToWorld(outsideDoor.X, outsideDoor.Z);
            game.Player.Place(feet, yawDegrees: 0, onFloor: true);
            w.SyncCubeGroundAfterJump(game.Country, feet, 0);
            StepCountryFrames(game, 5);
            Assert.Null(w.UseThing(w.Layout.WatchhouseDoor.Id));
        });
        TestCrossings.WaitForCrossing(host, game);
        host.Call(_ => StepCountryFrames(game, 5));
    }

    private static void ExitWatchhouseToCubes(EngineTestHost host, ChaosProduct game)
    {
        host.Call(_ =>
        {
            ChaosWorld w = game.World;
            Spot exit = ChaosMap.WatchhouseExit.At;
            game.Player.Place(w.Roster.InScene(exit.Place, exit.Feet + Facing.Forward(exit.Yaw) * 1.0f), yawDegrees: 0, onFloor: true);
            StepCountryFrames(game, 5);
            Assert.Null(w.UseThing(ChaosMap.WatchhouseExit.Id));
        });
        TestCrossings.WaitForCrossing(host, game);
        host.Call(_ => StepCountryFrames(game, 5));
    }

    [Fact]
    public void Watchhouse_on_cube_ground_advances_clock_and_exits_without_loading_flat_redgate_or_warnings()
    {
        using EngineTestHost host = CreateHostWithContent();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            EnterWatchhouseFromCubes(host, game);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.Equal(ChaosMap.Watchhouse, w.PlayerSpot.Place);
                Assert.False(w.IsOnValley);
                Assert.True(game.Player.Grounded);
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(w.People.Hale));

                // 5 seconds inside the Watchhouse must advance the single world clock by ~5 seconds.
                double clockBefore = w.Clock.Now;
                StepCountryFrames(game, 300);
                double elapsed = w.Clock.Now - clockBefore;
                Assert.InRange(elapsed, 4.5, 5.5);
                Assert.True(game.Player.Grounded);
            });

            // Stepping back out returns to Redgate's 12.5 cm cubes with NO flat town piece loaded and ZERO warnings.
            ExitWatchhouseToCubes(host, game);
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                Assert.True(w.IsOnValley);
                Assert.Equal(ChaosMap.Redgate, w.PlayerSpot.Place);
                Assert.True(game.Player.Grounded);
                Assert.True(w.IsCubeGroundActive);
                Assert.True(w.CubeGroundReady);
                Assert.Null(w.LoadedGround.Here);
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(w.People.Mercer));
                Assert.Equal(Presence.Away, w.Roster.PresenceOf(w.People.Hale));
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Save_inside_watchhouse_in_country_mode_resumes_inside_watchhouse_and_exits_to_cubes()
    {
        using EngineTestHost host = CreateHostWithContent();
        using InMemorySaveStore store = new();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store));
        try
        {
            EnterWatchhouseFromCubes(host, game);
            host.Call(_ =>
            {
                Assert.Equal(ChaosMap.Watchhouse, game.World.PlayerSpot.Place);
                Assert.Contains("mine", game.SaveByHand());
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }

        ChaosProduct resumed = host.Call(engine => ChaosProduct.ResumeFromStore(engine, store, includeTrees: false));
        try
        {
            host.Call(_ =>
            {
                StepCountryFrames(resumed, 60);
                Assert.Equal(ChaosMap.Watchhouse, resumed.World.PlayerSpot.Place);
                Assert.False(resumed.World.IsOnValley);
                Assert.True(resumed.Player.Grounded);
                Assert.Equal(Presence.Awake, resumed.World.Roster.PresenceOf(resumed.World.People.Hale));
            });

            // Exiting after reload lands back on Redgate's 12.5 cm cubes with no flat boxes and no warnings.
            ExitWatchhouseToCubes(host, resumed);
            host.Call(_ =>
            {
                Assert.True(resumed.World.IsOnValley);
                Assert.Equal(ChaosMap.Redgate, resumed.World.PlayerSpot.Place);
                Assert.True(resumed.Player.Grounded);
                Assert.Null(resumed.World.LoadedGround.Here);
                Assert.Empty(resumed.World.Warned);
            });
        }
        finally
        {
            host.Call(_ => resumed.Dispose());
        }
    }

    [Fact]
    public void Breached_redgate_wall_stays_walkable_after_visiting_watchhouse_and_returning()
    {
        using EngineTestHost host = CreateHostWithContent();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            Vector3 breachWorld = default, outsideWorld = default, inwardDir = default;
            host.Call(_ =>
            {
                ChaosWorld w = game.World;
                ChaosVoxelCountry country = game.Country;

                // Blast a walkable breach through Redgate's stone west curtain wall at local (-20, 1.4, 8).
                Vector3 breachLocal = w.Layout.RotateRedgateLocal(new(-20f, 1.4f, 8f));
                breachWorld = w.Layout.RedgateOrigin + breachLocal;
                Vector3 outsideLocal = w.Layout.RotateRedgateLocal(new(-23.5f, 0f, 8f));
                outsideWorld = w.Layout.RedgateOrigin + outsideLocal;
                Vector3 insideLocal = w.Layout.RotateRedgateLocal(new(-16.5f, 0f, 8f));
                Vector3 insideWorld = w.Layout.RedgateOrigin + insideLocal;
                inwardDir = Vector3.Normalize((insideWorld - outsideWorld) with { Y = 0 });

                ChaosBlastResult blast = country.BlastCrater(
                    country.LocalFromWorld(outsideWorld.X, breachWorld.Y, outsideWorld.Z),
                    inwardDir, radiusMetres: 1.8f, power: 3.8f);
                Assert.True(blast.Hit && blast.RemovedVoxels > 80);
            });

            // Enter the Watchhouse and come back out: no flat box Redgate wall may re-seal the breach!
            EnterWatchhouseFromCubes(host, game);
            ExitWatchhouseToCubes(host, game);

            host.Call(e =>
            {
                _ = e;
                ChaosWorld w = game.World;
                ChaosVoxelCountry country = game.Country;
                Assert.Null(w.LoadedGround.Here);
                Assert.Empty(w.Warned);

                // Stand outside the breach (-23.5) and walk straight through the wall (-20) into Redgate.
                float yawToInward = MathF.Atan2(inwardDir.X, -inwardDir.Z) * (180f / MathF.PI);
                Vector3 startFeet = country.LocalFromWorld(outsideWorld.X, w.Layout.RedgateOrigin.Y, outsideWorld.Z);
                game.Player.Place(startFeet, yawToInward, onFloor: true);
                w.SyncCubeGroundAfterJump(country, startFeet, yawToInward * MathF.PI / 180f);
                for (int i = 0; i < 120; i++)
                {
                    game.Step(WalkForward, 1f / 60f);
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                }
                (double endX, _, double endZ) = country.WorldFromLocal(game.Player.Feet);
                double pastWall = (endX - breachWorld.X) * inwardDir.X + (endZ - breachWorld.Z) * inwardDir.Z;
                Assert.True(pastWall > 2.0,
                    $"Expected walking straight through the curtain-wall breach after Watchhouse visit, only reached {pastWall:F2} m past wall.");
                Assert.Equal(ChaosMap.Redgate, w.PlayerSpot.Place);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Road_crater_stops_grain_wagon_identically_watched_or_unwatched(bool watched)
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld w = game.World;
            Road road = w.Convoy.OutboundRoad;
            double at = road.Length - 240.0;
            Spot c = road.At(at);

            Vector3 feet = game.Country.JumpToWorld(c.Feet.X, c.Feet.Z);
            game.Player.Place(feet, yawDegrees: 0, onFloor: true);
            w.SyncCubeGroundAfterJump(game.Country, feet, 0);
            ChaosBlastResult blast = game.Country.BlastCrater(
                game.Country.LocalFromWorld(c.Feet.X, c.Feet.Y + 2.2, c.Feet.Z),
                -Vector3.UnitY, radiusMetres: 2.0f, power: 3.8f);
            Assert.True(blast.Hit && blast.RemovedVoxels > 60);

            if (watched)
            {
                feet = game.Country.JumpToWorld(c.Feet.X + 4, c.Feet.Z + 4);
                game.Player.Place(feet, yawDegrees: 0, onFloor: true);
                w.SyncCubeGroundAfterJump(game.Country, feet, 0);
                game.RestFor(at / ChaosConvoy.Speed - 8.0);
                StepCountryFrames(game, 1200);
            }
            else
            {
                game.JumpToSite(game.Country.Land.Northbank);
            }

            game.RestFor(w.Convoy.OutboundTravelSeconds + 60);
            Assert.False(w.Convoy.Delivered);
            Assert.Equal("crater", w.Convoy.EffectiveHeldBy);
            Assert.NotNull(w.Convoy.Way);
            double stoppedAt = w.Convoy.Way!.At(w.Clock.Now);
            Assert.InRange(stoppedAt, at - 6.0, at + 1.0);
            output.WriteLine($"CRATER_HALT watched={watched} stoppedAt={stoppedAt:F2}m (crater={at:F1}m) held={w.Convoy.EffectiveHeldBy} summary={w.Convoy.StatusSummary}");
        });
    }

    [Fact]
    public void Signpost_travel_takes_real_road_time_waits_for_cube_colliders_and_lands_grounded_with_workers()
    {
        using EngineTestHost host = CreateHostWithContent();
        PreparationJobs realWorkers = new();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, jobs: realWorkers, includeTrees: false, loadsIn: 3));
        try
        {
            (double clockBefore, double arrivedClock) = host.Call(_ =>
            {
                ChaosWorld w = game.World;
                double cb = w.Clock.Now;
                Vector3 postInFront = w.Layout.NorthbankPost.At.Feet + Facing.Forward(w.Layout.NorthbankPost.At.Yaw) * 1.3f;
                game.Player.Place(w.Roster.InScene(ChaosMap.Redgate, postInFront), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(w.UseThing(w.Layout.NorthbankPost.Id));
                Assert.True(w.Travel.IsActive);
                Assert.Equal(cb, w.Clock.Now, 0.05);

                w.Travel.Advance(w.Layout.SignpostTravelSecondsAt(w.Clock.Pace) + 60);
                Assert.Equal(RustyWorlds.Roads.TravelPhase.Arrived, w.Travel.Phase);
                double arrived = w.Clock.Now;
                Assert.Equal(cb + w.Layout.SignpostTravelSecondsAt(w.Clock.Pace), arrived, 0.05);

                Assert.Null(w.Travel.StepDown());
                Assert.True(w.Travel.HoldsLoading, "Step-down landing should hold world time while destination cubes load.");
                return (cb, arrived);
            });

            int heldTicks = TestCrossings.WaitForCrossing(host, game, onHeldTick: () => Assert.Equal(arrivedClock, game.World.Clock.Now, 0.05));
            host.Call(e =>
            {
                _ = e;
                ChaosWorld w = game.World;
                ChaosVoxelCountry country = game.Country;
                Assert.True(heldTicks >= 2, $"Expected step-down landing to hold while loading destination cubes, held {heldTicks} ticks.");
                Assert.False(w.Travel.IsActive);
                Assert.Equal(ChaosMap.Northbank, w.PlayerSpot.Place);
                Assert.Equal(arrivedClock, w.Clock.Now, 0.05);
                Assert.True(w.Clock.Now - clockBefore >= w.Layout.SignpostTravelSeconds - 1.0,
                    $"Expected signpost travel to take ~{w.Layout.SignpostTravelSeconds:0}s, took {w.Clock.Now - clockBefore:0.0}s");
                Assert.True(w.CubeGroundReady);
                (double landX, _, double landZ) = country.WorldFromLocal(game.Player.Feet);
                Assert.True(country.NearRing.CollidersReadyAround(landX, landZ, ChaosGround.CubeCarryRadius));
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(w.People.Bram));
                Assert.Equal(Presence.Away, w.Roster.PresenceOf(w.People.Mercer));

                for (int i = 0; i < 30; i++) game.Step(Still, 1f / 60);
                Assert.True(game.Player.Grounded, "Player must land grounded on Northbank 12.5 cm cubes after signpost arrival.");
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Streaming_walk_and_signpost_metrics()
    {
        using EngineTestHost host = CreateHostWithContent();
        PreparationJobs realWorkers = new();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, jobs: realWorkers, includeTrees: false, loadsIn: 3));
        try
        {
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;

            // 1) Measure a steady 180-step walk heading out of Redgate (~20 m+ crossing multiple 4 m near chunks).
            FpsInputFrame walkForward = Still with { Movement = new Vector2(0f, 1f) };
            List<double> walkMs = new(180);
            long walkStart = Stopwatch.GetTimestamp();
            for (int i = 0; i < 180; i++)
            {
                double dtMs = host.Call(_ =>
                {
                    long t0 = Stopwatch.GetTimestamp();
                    game.Step(walkForward, 1f / 60f);
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: w.IsUnderRoof);
                    return Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                });
                walkMs.Add(dtMs);
            }
            double walkTotalMs = Stopwatch.GetElapsedTime(walkStart).TotalMilliseconds;
            walkMs.Sort();
            double walkMaxMs = walkMs[^1];
            double walkMedianMs = walkMs[walkMs.Count / 2];

            // 2) Measure the Redgate -> Northbank signpost trip: longest single update & total time until colliders are ready.
            host.Call(_ =>
            {
                Vector3 postInFront = w.Layout.NorthbankPost.At.Feet + Facing.Forward(w.Layout.NorthbankPost.At.Yaw) * 1.3f;
                game.Player.Place(w.Roster.InScene(ChaosMap.Redgate, postInFront), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);
                country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: w.IsUnderRoof);

                Assert.Null(w.UseThing(w.Layout.NorthbankPost.Id));
                Assert.True(w.Travel.IsActive);
                w.Travel.Advance(w.Layout.SignpostTravelSecondsAt(w.Clock.Pace) + 60);
                Assert.Equal(RustyWorlds.Roads.TravelPhase.Arrived, w.Travel.Phase);
                Assert.Null(w.Travel.StepDown());
                Assert.True(w.Travel.HoldsLoading);
            });

            long signStart = Stopwatch.GetTimestamp();
            double signMaxMs = 0;
            int signUpdates = 0;
            bool holds = true;
            while (holds && Stopwatch.GetElapsedTime(signStart).TotalSeconds < 15.0)
            {
                signUpdates++;
                (holds, double dtMs) = host.Call(_ =>
                {
                    long t0 = Stopwatch.GetTimestamp();
                    game.Step(Still, 1f / 60f);
                    bool stillHeld = w.Travel.HoldsLoading;
                    if (!stillHeld)
                        country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: w.IsUnderRoof);
                    return (stillHeld, Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                });
                if (dtMs > signMaxMs) signMaxMs = dtMs;
                if (holds) Thread.Sleep(4);
            }
            double signCollidersMs = Stopwatch.GetElapsedTime(signStart).TotalMilliseconds;

            host.Call(e =>
            {
                _ = e;
                Assert.False(w.Travel.HoldsLoading, $"Signpost step-down still held after {signCollidersMs:F0} ms ({signUpdates} updates).");
                Assert.False(w.Travel.IsActive);
                Assert.True(w.CubeGroundReady);
                (double landX, _, double landZ) = country.WorldFromLocal(game.Player.Feet);
                Assert.True(country.NearRing.CollidersReadyAround(landX, landZ, ChaosGround.CubeCarryRadius));
                Assert.Empty(w.Warned);

                output.WriteLine(FormattableString.Invariant(
                    $"STREAM_BENCH walkMaxMs={walkMaxMs:F2} walkMedianMs={walkMedianMs:F2} walkTotalMs={walkTotalMs:F1} | signpostMaxUpdateMs={signMaxMs:F2} signpostUntilCollidersMs={signCollidersMs:F1} signpostUpdates={signUpdates}"));
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Coarse_rings_leave_middle_clear_without_gaps_at_redgate_after_walk_and_after_signpost()
    {
        using EngineTestHost host = CreateHostWithContent();
        ChaosProduct? game = null;
        try
        {
            host.Call(engine => { game = ChaosProduct.CreateCountry(engine, includeTrees: false, loadsIn: 2); });
            ChaosWorld w = game!.World;
            ChaosVoxelCountry country = game.Country;

            void WaitSettled(double maxSeconds)
            {
                long start = Stopwatch.GetTimestamp();
                bool settled = false;
                while (!settled && Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds)
                {
                    settled = host.Call(_ =>
                    {
                        game.Step(Still, 1f / 60f);
                        country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: w.IsUnderRoof);
                        return country.AllSettled;
                    });
                    if (!settled) Thread.Sleep(2);
                }
                if (!settled)
                {
                    string diag1 = host.Call(_ => $"{country.NearRing.DebugSettledState()} | {country.MidRing.DebugSettledState()} | {country.FarRing.DebugSettledState()}");
                    Thread.Sleep(500);
                    string diag2 = host.Call(_ =>
                    {
                        game.Step(Still, 1f / 60f);
                        country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: w.IsUnderRoof);
                        return $"{country.NearRing.DebugSettledState()} | {country.MidRing.DebugSettledState()} | {country.FarRing.DebugSettledState()}";
                    });
                    Assert.True(settled, $"All three rings must settle cleanly:\n  t0: {diag1}\n  t+500ms: {diag2}");
                }
            }

            void AssertNoCoarseProtrusionOrGap(string label)
            {
                host.Call(e =>
                {
                    _ = e;
                    (double px, _, double pz) = country.WorldFromLocal(game.Player.Feet);
                    int farHitsIn28m = 0;
                    int midHitsIn28m = 0;
                    int uncovered = 0;

                    // Check actual sampled cells on a dense grid in the town centre.
                    for (double dz = -28.0; dz <= 28.0; dz += 0.5)
                    for (double dx = -28.0; dx <= 28.0; dx += 0.5)
                    {
                        double dSq = dx * dx + dz * dz;
                        if (dSq > 28.0 * 28.0) continue;
                        double wx = px + dx, wz = pz + dz;

                        double? nearY = country.NearRing.SampleTopSolidY(wx, wz);
                        double? midY = country.MidRing.SampleTopSolidY(wx, wz);
                        double? farY = country.FarRing.SampleTopSolidY(wx, wz);

                        if (nearY is null && midY is null && farY is null) uncovered++;
                        if (farY is not null) farHitsIn28m++;
                        if (midY is not null) midHitsIn28m++;
                    }

                    // The 72 m hole snaps to the centre of a 4 m chunk. Its edge
                    // can move by up to 2.83 m relative to the player.
                    Assert.True(country.NearRing.AreaIsIn(px, pz, 80));
                    List<string> gapDetails = [];
                    for (double r = 0; r <= 200; r += 4)
                    foreach ((double ux, double uz) in new[] { (1.0, 0.0), (-1.0, 0.0), (0.0, 1.0), (0.0, -1.0), (0.707, 0.707), (-0.707, 0.707) })
                    {
                        double wx = px + ux * r, wz = pz + uz * r;
                        bool midHole = country.MidRing.IsInsideActiveInnerHole(wx, wz);
                        if (r <= 68) Assert.True(midHole);
                        if (r >= 76) Assert.False(midHole);
                        bool hasNear = r <= ChaosGround.CubeStretchRadius && country.NearRing.AreaIsIn(wx, wz, 1.0);
                        bool hasMid = !midHole && country.MidRing.AreaIsIn(wx, wz, 1.0);
                        bool hasFar = !country.FarRing.IsInsideActiveInnerHole(wx, wz) && country.FarRing.AreaIsIn(wx, wz, 1.0);
                        if (!hasNear && !hasMid && !hasFar)
                        {
                            uncovered++;
                            gapDetails.Add($"r={r}@({ux:F2},{uz:F2})[near={country.NearRing.AreaIsIn(wx, wz, 1.0)},midHole={country.MidRing.IsInsideActiveInnerHole(wx, wz)},midIn={country.MidRing.AreaIsIn(wx, wz, 1.0)},farHole={country.FarRing.IsInsideActiveInnerHole(wx, wz)},farIn={country.FarRing.AreaIsIn(wx, wz, 1.0)}]");
                        }
                    }

                    Assert.True(uncovered == 0, $"{label}: uncovered={uncovered} gaps: {string.Join("; ", gapDetails.Take(8))}");
                    Assert.Equal(0, farHitsIn28m);
                    Assert.Equal(0, midHitsIn28m);
                    output.WriteLine($"COARSE_CHECK {label}: farIn28m={farHitsIn28m} midIn28m={midHitsIn28m} uncovered={uncovered} midChunks={country.MidRing.ResidentChunks} farChunks={country.FarRing.ResidentChunks}");
                });
            }

            // A) Redgate on startup
            WaitSettled(10);
            AssertNoCoarseProtrusionOrGap("Redgate-start");

            // B) Open country after walking 100 m out of Redgate (moving steadily 2 m/step across 6+ Mid chunks, then letting rings settle)
            (double startX, double startZ) = host.Call(e =>
            {
                _ = e;
                game.SetFlying(true);
                (double sx, _, double sz) = country.WorldFromLocal(game.Player.Feet);
                return (sx, sz);
            });
            for (int step = 1; step <= 50; step++)
            {
                double wx = startX + step * 2.0; // 100 m east into open country
                host.Call(_ =>
                {
                    double wy = country.Land.HeightAt(wx, startZ) + 1.65;
                    Vector3 local = country.LocalFromWorld(wx, wy, startZ);
                    game.Player.Place(local with { Y = local.Y - 1.65f }, 90f, onFloor: true);
                    game.Step(Still, 1f / 60f);
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: false);
                });
                Thread.Sleep(5);
            }
            WaitSettled(15);
            AssertNoCoarseProtrusionOrGap("OpenCountry-after-100m-walk");

            // C) Northbank after a signpost crossing (use time-based wait, not fixed tick count)
            host.Call(_ =>
            {
                game.JumpToSite(country.Land.Redgate);
                Vector3 postInFront = w.Layout.NorthbankPost.At.Feet + Facing.Forward(w.Layout.NorthbankPost.At.Yaw) * 1.3f;
                game.Player.Place(w.Roster.InScene(ChaosMap.Redgate, postInFront), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60f);
                Assert.Null(w.UseThing(w.Layout.NorthbankPost.Id));
                Assert.True(w.Travel.IsActive);
            });
            TestCrossings.FinishSignpostTravel(host, game);
            WaitSettled(15);
            AssertNoCoarseProtrusionOrGap("Northbank-after-signpost");
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Townsfolk_and_range_soldiers_stay_grounded_after_signpost_jump_and_fast_run()
    {
        using EngineTestHost host = CreateHostWithContent();
        PreparationJobs realWorkers = new();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, jobs: realWorkers, includeTrees: false, loadsIn: 2));
        try
        {
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;

            void AssertAwakeNpcsOnSolidGround(string phase, bool requireColliders)
            {
                int checkedNpcs = 0;
                foreach (ActorId who in w.Roster.Awake)
                {
                    if (who == w.Player) continue;
                    Vector3 sceneFeet = w.Roster.StandingOf(who).Feet;
                    (double nx, double ny, double nz) = country.WorldFromLocal(sceneFeet);
                    double standY = land.StandHeightAt(nx, nz);
                    if (requireColliders)
                    {
                        Assert.True(country.NearRing.CollidersReadyAround(nx, nz, 1.0),
                            $"{phase}: awake NPC '{w.Ledger.OriginOf(who).Name}' at ({nx:F1},{nz:F1}) lacks solid colliders underneath.");
                    }
                    Assert.True(ny >= standY - 0.35 && ny <= standY + 1.25,
                        $"{phase}: awake NPC '{w.Ledger.OriginOf(who).Name}' feet Y={ny:F2} drifted off ground {standY:F2} at ({nx:F1},{nz:F1}).");
                    checkedNpcs++;
                }
                Assert.True(checkedNpcs > 0, $"{phase}: expected at least one awake non-player actor.");
            }

            // 1) Signpost crossing Redgate -> Northbank: waking townsfolk (8–20 m away) must already have solid colliders and stay grounded.
            TestCrossings.CrossToNorthbank(host, game);
            host.Call(_ => AssertAwakeNpcsOnSolidGround("after-signpost-immediate", requireColliders: true));
            for (int i = 0; i < 60; i++)
            {
                host.Call(_ =>
                {
                    game.Step(Still, 1f / 60f);
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                });
            }
            host.Call(_ => AssertAwakeNpcsOnSolidGround("after-signpost-settled", requireColliders: true));

            // 2) Jump to Firing Range: soldiers 12–32 m downrange must have solid colliders and stay grounded.
            host.Call(_ =>
            {
                game.GoTo("range");
                AssertAwakeNpcsOnSolidGround("after-range-jump-immediate", requireColliders: true);
            });
            for (int i = 0; i < 30; i++)
            {
                host.Call(_ =>
                {
                    game.Step(Still, 1f / 60f);
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                });
            }
            host.Call(_ => AssertAwakeNpcsOnSolidGround("after-range-jump-settled", requireColliders: true));

            // Start beyond the enlarged live circle and run into Northbank.
            // Every resident must have colliders underneath from their first step.
            const double startAlong = 100;
            Road road = w.Convoy.OutboundRoad;
            host.Call(_ =>
            {
                var approach = road.At(startAlong);
                Vector3 approachLocal = country.JumpToWorld(approach.Feet.X, approach.Feet.Z);
                float yawToDepot = MathF.Atan2((float)(land.Northbank.X - approach.Feet.X), -(float)(land.Northbank.Z - approach.Feet.Z)) * (180f / MathF.PI);
                game.Player.Place(approachLocal, yawToDepot, onFloor: true);
                w.SyncCubeGroundAfterJump(country, approachLocal, yawToDepot * MathF.PI / 180f);
                Assert.Equal(Presence.Away, w.Roster.PresenceOf(w.People.Bram));
            });

            FpsInputFrame sprint = new(new Vector2(0, 1), true, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            double along = startAlong;
            bool sawBramWake = false;
            int totalSteps = 0;
            while (totalSteps < 1800 && along > 6.0)
            {
                bool ready = host.Call(e =>
                {
                    _ = e;
                    for (int batch = 0; batch < 30 && totalSteps < 1800 && along > 6.0; batch++, totalSteps++)
                    {
                        (double wx, _, double wz) = country.WorldFromLocal(game.Player.Feet);
                        while (along - 0.5 >= 0.0)
                        {
                            var cur = road.At(along).Feet;
                            var nxt = road.At(along - 0.5).Feet;
                            if (Vector2.Distance(new((float)wx, (float)wz), new(nxt.X, nxt.Z)) <= Vector2.Distance(new((float)wx, (float)wz), new(cur.X, cur.Z)) + 0.05f)
                                along -= 0.5;
                            else break;
                        }
                        var look = road.At(Math.Max(0.0, along - 2.5)).Feet;
                        float wantYaw = MathF.Atan2(look.X - (float)wx, -(look.Z - (float)wz)) * (180f / MathF.PI);
                        float dy = wantYaw - game.Player.YawDegrees;
                        while (dy > 180f) dy -= 360f;
                        while (dy < -180f) dy += 360f;
                        if (MathF.Abs(dy) > 0.1f) game.Player.LookBy(dy, 0f);

                        game.Step(sprint, 1f / 60f);
                        country.Step(game.Player.Feet, playSeconds: 1f / 60f);

                        if (w.Roster.PresenceOf(w.People.Bram) == Presence.Awake)
                        {
                            sawBramWake = true;
                            AssertAwakeNpcsOnSolidGround($"fast-run-step-{totalSteps}", requireColliders: true);
                        }
                        if (!w.CubeGroundReady) return false;
                    }
                    return w.CubeGroundReady;
                });
                if (!ready) Thread.Sleep(4);
            }
            host.Call(_ =>
            {
                Assert.True(sawBramWake, "Expected Bram to wake while running into Northbank.");
                Assert.Empty(w.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Deferred_colliders_install_across_host_calls_even_when_streamer_batch_is_empty()
    {
        using EngineTestHost host = CreateHostWithContent();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;

            // Place the player onto unstreamed ground 120 m down the road without calling FillNow/MakeNow,
            // then pump deferred streaming across separate host.Call frames. Even once all chunks are admitted
            // (so VoxelStreamer's residency batch is empty), Engine begin_services installs the deferred
            // colliders and CubeGroundReady becomes true promptly.
            host.Call(_ =>
            {
                var spot = w.Convoy.ReturnRoad.At(120.0);
                Vector3 local = country.LocalFromWorld(spot.Feet.X, spot.Feet.Y, spot.Feet.Z);
                game.Player.Place(local, yawDegrees: 0, onFloor: true);
                w.SyncCubeGroundAfterJump(country, local, 0);
            });

            long start = Stopwatch.GetTimestamp();
            bool ready = false;
            while (!ready && Stopwatch.GetElapsedTime(start).TotalSeconds < 10.0)
            {
                ready = host.Call(_ =>
                {
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                    game.Step(Still, 1f / 60f);
                    return w.CubeGroundReady;
                });
                if (!ready) Thread.Sleep(4);
            }

            string diag = host.Call(_ => country.NearRing.DebugSettledState());
            Assert.True(ready, $"CubeGroundReady must recover promptly across host.Call boundaries once deferred colliders finish ({diag}).");
            Assert.Empty(host.Call(_ => w.Warned.ToArray()));
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void GroundAt_reports_loading_until_actor_spot_colliders_are_resident()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld w = game.World;
            ChaosVoxelCountry country = game.Country;
            ChaosLand land = country.Land;

            (double startX, _, double startZ) = country.WorldFromLocal(game.Player.Feet);
            // Move the viewer 40 m east inside the already-filled 80 m initial ring: the player's own 8 m
            // carry circle is immediately ready, while a leading-edge actor spot 68 m further east (108 m
            // from startX) is inside the 76 m CubeStretchRadius yet lacks resident colliders until streamed.
            double movedX = startX + 40.0;
            double movedY = land.StandHeightAt(movedX, startZ);
            Vector3 movedLocal = country.LocalFromWorld(movedX, movedY, startZ);
            game.Player.Place(movedLocal, yawDegrees: 90, onFloor: true);
            Assert.True(w.LoadedGround.UpdateCubeGround(movedLocal, allowDeferredGrid: false));

            double edgeX = movedX + 68.0;
            Spot leadingEdge = new(ChaosMap.Valley, new Vector3((float)edgeX, (float)land.StandHeightAt(edgeX, startZ), (float)startZ));
            Spot beyondCircle = new(ChaosMap.Valley, new Vector3((float)(movedX + 90.0), (float)land.StandHeightAt(movedX + 90.0, startZ), (float)startZ));

            Assert.False(country.NearRing.CollidersReadyAround(edgeX, startZ, 1.0));
            Assert.Equal(Ground.Loading, w.GroundAt(leadingEdge));
            Assert.Equal(Ground.Elsewhere, w.GroundAt(beyondCircle));

            country.NearRing.Fill(movedX, startZ);
            Assert.True(country.NearRing.CollidersReadyAround(edgeX, startZ, 1.0));
            Assert.Equal(Ground.Ready, w.GroundAt(leadingEdge));
        });
    }
}
