using System.Diagnostics;
using System.Numerics;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class WorldVisualPolishTests
{
    private static void UpdateFrames(EngineTestHost host, ChaosProduct game, ref ulong tick, int count)
    {
        for (int i = 0; i < count; i++)
        {
            ulong t = tick++;
            host.Call(_ => game.Update(new ProductUpdate(
                new ProductUpdateFacts(ProductLifecycleState.Running, 1, 1, 0, t, 60, 1, 0, 1.0 / 60),
                [])));
        }
    }

    [Fact]
    public void Watchhouse_hides_ocean_and_forest_across_door_crossing_and_save_reload_then_restores_on_exit()
    {
        using EngineTestHost host = EngineTestHost.Create();
        using InMemorySaveStore store = new();
        ChaosProduct? game = null;
        ulong tick = 0;
        try
        {
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: true, saveStore: store);
                game.Start();
            });

            // Advance real Engine host frames so Vegetation observes the published camera and commits Redgate tiles.
            for (int i = 0; i < 20; i++)
            {
                UpdateFrames(host, game!, ref tick, 1);
                long committed = host.Call(_ => game!.Country.CommittedTrees);
                if (committed > 0) break;
                Thread.Sleep(5);
            }

            host.Call(_ =>
            {
                Assert.True(game!.World.IsOnValley);
                Assert.True(game.Country.Atmosphere.HasOcean);
                Assert.True(game.Country.Atmosphere.OceanShown);
                Assert.True(game.Country.TreesVisible);
                Assert.True(game.Country.ReadTreeStatus()!.Value.Visible);
                Assert.True(game.Country.CommittedTrees > 0, "Expected valley forest trees to commit around Redgate.");

                Vector3 doorFront = game.World.Layout.WatchhouseDoor.At.Feet
                    + Facing.Forward(game.World.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                game.Player.Place(game.World.Roster.InScene(ChaosMap.Redgate, doorFront), yawDegrees: 0, onFloor: true);
                game.Step(default, 1f / 60f);
                Assert.Null(game.World.UseThing(game.World.Layout.WatchhouseDoor.Id));
            });

            TestCrossings.WaitForCrossing(host, game!);

            int tilesInWatchhouse = host.Call(_ =>
            {
                Assert.False(game!.World.IsOnValley);
                Assert.Equal(ChaosMap.Watchhouse, game.World.PlayerSpot.Place);
                Assert.True(game.Country.Atmosphere.IsIndoors);
                Assert.False(game.Country.Atmosphere.OceanShown);
                Assert.False(game.Country.TreesVisible);
                Assert.False(game.Country.ReadTreeStatus()!.Value.Visible);
                return game.Country.CommittedTreeTiles;
            });

            UpdateFrames(host, game!, ref tick, 10);

            host.Call(_ =>
            {
                Assert.Equal(tilesInWatchhouse, game!.Country.CommittedTreeTiles);

                // Save inside the Watchhouse and dispose before resuming from persisted state.
                game.Shutdown();
                game.Dispose();
                game = null;
            });

            host.Call(engine =>
            {
                game = ChaosProduct.ResumeFromStore(engine, store, includeTrees: true);
                game.Start();

                Assert.False(game.World.IsOnValley);
                Assert.Equal(ChaosMap.Watchhouse, game.World.PlayerSpot.Place);
                Assert.True(game.Country.Atmosphere.IsIndoors);
                Assert.False(game.Country.Atmosphere.OceanShown);
                Assert.False(game.Country.TreesVisible);
                Assert.False(game.Country.ReadTreeStatus()!.Value.Visible);

                // Open and close the Relief Map while indoors: ocean and forest must remain hidden.
                Assert.True(game.OpenReliefMap());
                Assert.False(game.Country.Atmosphere.OceanShown);
                Assert.False(game.Country.TreesVisible);
                game.CloseReliefMap();
                Assert.False(game.Country.Atmosphere.OceanShown);
                Assert.False(game.Country.TreesVisible);
                Assert.False(game.Country.ReadTreeStatus()!.Value.Visible);

                // Exit Watchhouse back into Redgate: ocean and forest return immediately.
                Vector3 exitFront = game.World.Roster.InScene(ChaosMap.Watchhouse, ChaosMap.WatchhouseExit.At.Feet);
                game.Player.Place(exitFront, yawDegrees: 180, onFloor: true);
                game.Step(default, 1f / 60f);
                Assert.Null(game.World.UseThing(ChaosMap.WatchhouseExit.Id));
            });

            TestCrossings.WaitForCrossing(host, game!);

            host.Call(_ =>
            {
                Assert.True(game!.World.IsOnValley);
                Assert.Equal(ChaosMap.Redgate, game.World.PlayerSpot.Place);
                Assert.False(game.Country.Atmosphere.IsIndoors);
                Assert.True(game.Country.Atmosphere.OceanShown);
                Assert.True(game.Country.TreesVisible);
                Assert.True(game.Country.ReadTreeStatus()!.Value.Visible);
            });
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Trees_wait_for_drawn_terrain_after_disjoint_jump_to_northbank_and_plant_once_hills_stream_in()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct? game = null;
        ulong tick = 0;
        try
        {
            long treesBeforeJump = 0;

            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: true);
                game.Start();
            });

            // Wait for Redgate trees to commit across real host frames.
            for (int i = 0; i < 20; i++)
            {
                UpdateFrames(host, game!, ref tick, 1);
                treesBeforeJump = host.Call(_ => game!.Country.CommittedTrees);
                if (treesBeforeJump > 0) break;
                Thread.Sleep(5);
            }
            Assert.True(treesBeforeJump > 0, "Expected Redgate trees to commit once host frames run.");

            // Jump 3 km across the valley to Northbank: MidRing & FarRing evict Redgate and start empty around Northbank.
            int verifiedNorthbankTrees = 0;
            int floatingTrees = 0;
            host.Call(_ =>
            {
                game!.Country.OnTreeTileCommitted = (tx, tz, records) =>
                {
                    double baseX = tx * 64.0;
                    double baseZ = tz * 64.0;
                    foreach (VegetationRecord rec in records)
                    {
                        if (game.Country.HasDrawnGroundAt(baseX + rec.Position.X, baseZ + rec.Position.Z))
                            verifiedNorthbankTrees++;
                        else
                            floatingTrees++;
                    }
                };
                game.JumpToSite(game.Country.Land.Northbank);
            });
            UpdateFrames(host, game!, ref tick, 1);

            // Advance a couple of host frames so Vegetation observes the Northbank camera and asks for Northbank tiles
            // while outer MidRing / FarRing hills are still streaming in.
            int observedPendingWhileUnsettled = 0;
            int tilesWhileUnsettled = 0;
            for (int i = 0; i < 10; i++)
            {
                UpdateFrames(host, game!, ref tick, 1);
                (bool settledNow, int pendingNow, int tilesNow) = host.Call(_ =>
                    (game!.Country.AllSettled, game.Country.PendingGroundTreeTiles, game.Country.CommittedTreeTiles));
                if (!settledNow && pendingNow > 0)
                {
                    observedPendingWhileUnsettled = pendingNow;
                    tilesWhileUnsettled = tilesNow;
                    break;
                }
            }
            Assert.True(observedPendingWhileUnsettled > 0,
                $"Expected unstreamed Northbank hillside tree tiles to wait for terrain while rings are unsettled (pending={observedPendingWhileUnsettled}).");

            // Advance streaming until all three terrain rings settle (progress-checked, bounded against stalls).
            long started = Stopwatch.GetTimestamp();
            long lastProgress = started;
            string lastState = "";
            bool settled = false;
            while (!settled)
            {
                UpdateFrames(host, game!, ref tick, 1);
                (settled, string state) = host.Call(_ =>
                {
                    string diag = $"{game!.Country.NearRing.DebugSettledState()} | {game.Country.MidRing.DebugSettledState()} | {game.Country.FarRing.DebugSettledState()}";
                    return (game.Country.AllSettled, diag);
                });
                if (state != lastState)
                {
                    lastState = state;
                    lastProgress = Stopwatch.GetTimestamp();
                }
                if (!settled)
                {
                    Assert.True(Stopwatch.GetElapsedTime(lastProgress).TotalSeconds < 20.0, $"Streaming stalled before settling: {lastState}");
                    Assert.True(Stopwatch.GetElapsedTime(started).TotalSeconds < 90.0, $"Streaming exceeded 90s: {lastState}");
                    Thread.Sleep(5);
                }
            }

            // Once every hill around Northbank is resident and meshed, every waiting tree tile drains cleanly.
            int drained = 0;
            int pendingAfter = -1;
            for (int i = 0; i < 80; i++)
            {
                UpdateFrames(host, game!, ref tick, 1);
                pendingAfter = host.Call(_ => game!.Country.PendingGroundTreeTiles);
                drained = i + 1;
                if (pendingAfter == 0) break;
                Thread.Sleep(5);
            }

            host.Call(_ =>
            {
                Assert.Equal(0, pendingAfter);
                Assert.Equal(0, floatingTrees);
                Assert.True(verifiedNorthbankTrees > 0, "Expected every committed Northbank tree to be verified on drawn ground.");
                Assert.True(game!.Country.CommittedTreeTiles > tilesWhileUnsettled,
                    $"Expected deferred Northbank hillside tree tiles to commit once hills streamed in (whileUnsettled={tilesWhileUnsettled}, now={game.Country.CommittedTreeTiles}, steps={drained}).");
                Assert.True(game.Country.CommittedTrees > treesBeforeJump);
                Assert.Empty(game.World.Warned);
            });
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Signpost_crossing_to_northbank_evicts_redgate_coarse_rings_and_never_commits_floating_trees()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct? game = null;
        ulong tick = 0;
        try
        {
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: true);
                game.Start();
            });

            for (int i = 0; i < 20; i++)
            {
                UpdateFrames(host, game!, ref tick, 1);
                if (host.Call(_ => game!.Country.CommittedTrees) > 0) break;
                Thread.Sleep(5);
            }

            int verifiedTrees = 0;
            int floatingTrees = 0;
            int redgateMidBefore = 0;
            int redgateFarBefore = 0;

            host.Call(_ =>
            {
                redgateMidBefore = game!.Country.MidRing.ResidentChunks;
                redgateFarBefore = game.Country.FarRing.ResidentChunks;
                Assert.True(redgateMidBefore > 100 && redgateFarBefore > 100);

                game.Country.OnTreeTileCommitted = (tx, tz, records) =>
                {
                    double baseX = tx * 64.0;
                    double baseZ = tz * 64.0;
                    foreach (VegetationRecord rec in records)
                    {
                        if (game.Country.HasDrawnGroundAt(baseX + rec.Position.X, baseZ + rec.Position.Z))
                            verifiedTrees++;
                        else
                            floatingTrees++;
                    }
                };

                Vector3 postFront = game.World.Layout.NorthbankPost.At.Feet
                    + Facing.Forward(game.World.Layout.NorthbankPost.At.Yaw) * 1.3f;
                game.Player.Place(game.World.Roster.InScene(ChaosMap.Redgate, postFront), yawDegrees: 0, onFloor: true);
                game.Step(default, 1f / 60f);
                Assert.Null(game.World.UseThing(game.World.Layout.NorthbankPost.Id));
                Assert.True(game.World.Travel.IsActive);
            });

            TestCrossings.FinishSignpostTravel(host, game!);

            // Immediately on landing in Northbank, stale Redgate Mid/Far chunks must have been evicted
            // (not left resident 3 km away) and zero floating trees may have been committed.
            host.Call(_ =>
            {
                Assert.Equal(ChaosMap.Northbank, game!.World.PlayerSpot.Place);
                Assert.Equal(0, game.Country.MidRing.ResidentChunks);
                Assert.Equal(0, game.Country.FarRing.ResidentChunks);
                Assert.Equal(0, floatingTrees);
            });

            // Stream Northbank's rings to settlement and confirm deferred hillside trees fill in with zero floaters.
            long started = Stopwatch.GetTimestamp();
            long lastProgress = started;
            string lastState = "";
            bool settled = false;
            bool sawPending = false;
            while (!settled)
            {
                UpdateFrames(host, game!, ref tick, 1);
                (settled, int pending, string state) = host.Call(_ =>
                {
                    string diag = $"{game!.Country.NearRing.DebugSettledState()} | {game.Country.MidRing.DebugSettledState()} | {game.Country.FarRing.DebugSettledState()}";
                    return (game.Country.AllSettled, game.Country.PendingGroundTreeTiles, diag);
                });
                if (!settled && pending > 0) sawPending = true;
                if (state != lastState)
                {
                    lastState = state;
                    lastProgress = Stopwatch.GetTimestamp();
                }
                if (!settled)
                {
                    Assert.True(Stopwatch.GetElapsedTime(lastProgress).TotalSeconds < 20.0, $"Streaming stalled before settling: {lastState}");
                    Assert.True(Stopwatch.GetElapsedTime(started).TotalSeconds < 90.0, $"Streaming exceeded 90s: {lastState}");
                    Thread.Sleep(5);
                }
            }

            int pendingAfter = -1;
            for (int i = 0; i < 80; i++)
            {
                UpdateFrames(host, game!, ref tick, 1);
                pendingAfter = host.Call(_ => game!.Country.PendingGroundTreeTiles);
                if (pendingAfter == 0) break;
                Thread.Sleep(5);
            }

            host.Call(_ =>
            {
                Assert.True(sawPending, "Expected Northbank hillside tree tiles to wait while MidRing/FarRing streamed in.");
                Assert.Equal(0, pendingAfter);
                Assert.Equal(0, floatingTrees);
                Assert.True(verifiedTrees > 0);
                Assert.Empty(game!.World.Warned);
            });
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
    }
}
