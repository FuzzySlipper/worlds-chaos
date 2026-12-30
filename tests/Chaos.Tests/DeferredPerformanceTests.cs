using System.Diagnostics;
using System.Numerics;
using Chaos.Towns;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;
using Xunit.Abstractions;

namespace Chaos.Tests;

public sealed class DeferredPerformanceTests(ITestOutputHelper output)
{
    [Fact]
    public void Deferred_assets_open_off_update_and_converge_without_failures()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        ChaosProduct? game = null;
        try
        {
            ResourcePreparationReadout prepStart = default;
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: false);
                game.Start();
                prepStart = engine.Graphics.ReadResourcePreparation();
                Assert.True(game.CountryArms!.HasVisuals, game.CountryArms.LoadWarning);
                Assert.True(prepStart.LastBatch > 0, "Startup textures and weapon meshes should submit deferred preparation batches.");
            });

            // Entering CottageParty opens PNG textures and animated GLB meshes as Deferred while rigs remain usable immediately.
            ResourcePreparationReadout prepParty = default;
            double goToPartyMs = 0;
            host.Call(engine =>
            {
                long t0 = Stopwatch.GetTimestamp();
                game!.GoTo("party");
                goToPartyMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                prepParty = engine.Graphics.ReadResourcePreparation();
                Assert.True(prepParty.LastBatch > prepStart.LastBatch, "CottageParty should submit deferred texture and animated-mesh batches.");
                Assert.NotNull(game.Shot);
                Assert.NotNull(game.Reload);
                Assert.NotNull(game.Sabre);
            });

            // Leaving CottageParty recreates ChaosCountryArms with deferred texture and animated meshes.
            ResourcePreparationReadout prepArms = default;
            double leavePartyMs = 0;
            host.Call(engine =>
            {
                long t0 = Stopwatch.GetTimestamp();
                game!.GoTo("cottage");
                leavePartyMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                prepArms = engine.Graphics.ReadResourcePreparation();
                Assert.True(prepArms.LastBatch > prepParty.LastBatch, "ChaosCountryArms should submit deferred batches on recreate.");
                Assert.True(game.CountryArms!.HasVisuals, game.CountryArms.LoadWarning);
            });

            // OrchardLibrary wardrobe cast opens resident GLBs and PNGs deferred while morph targets apply immediately.
            ResourcePreparationReadout prepCast = default;
            double studyCastMs = 0;
            host.Call(engine =>
            {
                long t0 = Stopwatch.GetTimestamp();
                string reply = game!.StudyCast("saved", "green");
                studyCastMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                prepCast = engine.Graphics.ReadResourcePreparation();
                Assert.Contains("Orchard Cross · green", reply);
                Assert.True(prepCast.LastBatch > prepArms.LastBatch, "OrchardLibrary should submit deferred model and texture batches.");
            });

            // ChaosBodies opens parahuman animated meshes deferred while clips, strides, and joints remain immediately readable.
            ResourcePreparationReadout prepBodies = default;
            double bodiesMs = 0;
            int preloaded = 0;
            host.Call(engine =>
            {
                long t0 = Stopwatch.GetTimestamp();
                using BoxWorld boxes = new(engine, [], createDefaultLights: false);
                using ChaosBodies bodies = new(engine, boxes);
                while (bodies.PreloadOne()) preloaded++;
                bodiesMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                prepBodies = engine.Graphics.ReadResourcePreparation();
                Assert.Equal(20, preloaded);
                Assert.True(bodies.IsPreloadComplete);
                Assert.True(prepBodies.LastBatch > prepCast.LastBatch, "ChaosBodies should submit deferred animated-mesh batches.");
            });

            // Wait for every deferred preparation batch to complete cleanly with zero failures.
            ResourcePreparationReadout prepFinal = default;
            long waitStart = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(waitStart).TotalSeconds < 10.0)
            {
                prepFinal = host.Call(engine => engine.Graphics.ReadResourcePreparation());
                if (prepFinal.PendingResources == 0 && prepFinal.CompletedBatch >= prepFinal.LastBatch) break;
                Thread.Sleep(5);
            }

            Assert.Equal(0u, prepFinal.PendingResources);
            Assert.Equal(0ul, prepFinal.FailedResources);
            Assert.True(prepFinal.CompletedBatch >= prepFinal.LastBatch);
            Assert.Empty(host.Call(_ => game!.World.Warned.ToArray()));

            output.WriteLine(FormattableString.Invariant(
                $"DEFERRED_ASSETS goToParty={goToPartyMs:F1}ms leaveParty={leavePartyMs:F1}ms studyCast12={studyCastMs:F1}ms bodies(20)={bodiesMs:F1}ms batches={prepFinal.LastBatch} failed={prepFinal.FailedResources}"));
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Teleport_builds_immediate_colliders_without_blocking_outer_rings_and_converges_cleanly()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        ChaosProduct? game = null;
        try
        {
            host.Call(engine =>
            {
                game = ChaosProduct.CreateCountry(engine, includeTrees: false);
                game.Start();
            });

            double jumpNorthbankMs = 0;
            host.Call(_ =>
            {
                ChaosVoxelCountry country = game!.Country;
                Chaos.Land.ChaosSite nb = country.Land.Northbank;
                long t0 = Stopwatch.GetTimestamp();
                game.JumpToSite(nb);
                jumpNorthbankMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

                Assert.True(country.NearRing.CollidersReadyAround(nb.X, nb.Z, ChaosVoxelCountry.TeleportNearRadius),
                    "Immediate collider circle must be ready before JumpToSite returns.");
                Assert.False(country.AllSettled,
                    "JumpToSite must not synchronously block on outer near, mid, and far rings.");
                Assert.True(country.NearRing.EvictedChunks > 0);
                Assert.True(country.MidRing.EvictedChunks > 0);
                Assert.True(country.FarRing.EvictedChunks > 0);

                for (int i = 0; i < 15; i++) game.Step(default, 1f / 60f);
                Assert.True(game.Player.Grounded);
            });

            // Stream remaining chunks across frames and verify convergence with no holes or coarse protrusion.
            long settleStart = Stopwatch.GetTimestamp();
            int settleSteps = 0;
            double maxStepMs = 0;
            bool settled = false;
            while (!settled && Stopwatch.GetElapsedTime(settleStart).TotalSeconds < 15.0)
            {
                (settled, double stepMs) = host.Call(_ =>
                {
                    long ts = Stopwatch.GetTimestamp();
                    game!.Country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                    return (game.Country.AllSettled, Stopwatch.GetElapsedTime(ts).TotalMilliseconds);
                });
                settleSteps++;
                if (stepMs > maxStepMs) maxStepMs = stepMs;
                if (!settled) Thread.Sleep(2);
            }

            Assert.True(settled, "All three rings must converge after a long teleport.");

            // Partial-overlap 50 m teleport must clear stale inner holes and converge cleanly without gaps.
            double shortJumpMs = 0;
            host.Call(engine =>
            {
                _ = engine;
                ChaosVoxelCountry country = game!.Country;
                (double wx, _, double wz) = country.WorldFromLocal(game.Player.Feet);
                long t0 = Stopwatch.GetTimestamp();
                Vector3 feet = country.JumpToWorld(wx + 50.0, wz);
                shortJumpMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                game.Player.Place(feet, 0f, onFloor: true);
                game.World.SyncCubeGroundAfterJump(country, feet, 0f);
                Assert.True(country.NearRing.CollidersReadyAround(wx + 50.0, wz, ChaosVoxelCountry.TeleportNearRadius));
            });

            long shortSettleStart = Stopwatch.GetTimestamp();
            settled = false;
            while (!settled && Stopwatch.GetElapsedTime(shortSettleStart).TotalSeconds < 15.0)
            {
                settled = host.Call(_ =>
                {
                    game!.Country.Step(game.Player.Feet, playSeconds: 1f / 60f);
                    return game.Country.AllSettled;
                });
                if (!settled) Thread.Sleep(2);
            }

            host.Call(engine =>
            {
                _ = engine;
                ChaosVoxelCountry country = game!.Country;
                Assert.True(settled, "All three rings must converge cleanly after a 50 m partial-overlap teleport.");
                (double px, _, double pz) = country.WorldFromLocal(game.Player.Feet);
                Assert.True(country.NearRing.AreaIsIn(px, pz, 80));
                Assert.True(country.MidRing.IsInsideActiveInnerHole(px, pz), "Mid ring should reopen its inner hole around the new viewer cell once NearRing settles.");
                Assert.True(country.FarRing.IsInsideActiveInnerHole(px, pz), "Far ring should reopen its inner hole around the new viewer cell once MidRing settles.");
                Assert.Empty(game.World.Warned);
            });

            output.WriteLine(FormattableString.Invariant(
                $"TELEPORT_PERF jumpNorthbank={jumpNorthbankMs:F1}ms settleSteps={settleSteps} maxStepMs={maxStepMs:F2}ms shortJump50m={shortJumpMs:F1}ms"));
        }
        finally
        {
            if (game is not null) host.Call(_ => game.Dispose());
        }
    }
}
