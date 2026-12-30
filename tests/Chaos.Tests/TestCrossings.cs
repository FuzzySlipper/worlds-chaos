using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Places;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Chaos.Tests;

internal readonly record struct RingSettleMetrics(
    int Steps,
    double ElapsedSeconds,
    double MaxStepMs,
    long AdmittedDelta,
    long EvictedDelta);

/// <summary>
/// Shared time-based crossing and road-travel waiters for tests. Every crossing step runs in its own <see cref="EngineTestHost.Call"/>
/// so the Engine runs <c>settle_deferred_residency</c> between frames (installing finished deferred voxel colliders),
/// matching the live runtime loop and preventing single-call deadlocks when <see cref="Rusty.Engine.VoxelStreamer"/>
/// has an empty batch.
/// </summary>
internal static class TestCrossings
{
    /// <summary>
    /// Ensures the .NET ThreadPool always has worker headroom above xUnit's parallel synchronous test threads.
    /// Otherwise, on 2–4 core runners, xUnit occupies all <c>MinThreads</c> slots with synchronous <c>EngineTestHost.Call</c>
    /// polling loops and <c>FillNow</c> calls, starving <c>EngineWorker.Run</c> (<c>Task.Run</c>) voxel sampler work for 15+ s.
    /// </summary>
    [ModuleInitializer]
    internal static void EnsureWorkerHeadroom()
    {
        ThreadPool.GetMinThreads(out int workers, out int io);
        int want = Math.Max(16, Environment.ProcessorCount * 4 + 8);
        if (workers < want)
            ThreadPool.SetMinThreads(want, Math.Max(io, want));
    }

    internal static readonly FpsInputFrame Still = new(Vector2.Zero, false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    internal static int WaitForCrossing(EngineTestHost host, ChaosProduct game, double maxSeconds = 25.0, Action? onHeldTick = null)
    {
        long start = Stopwatch.GetTimestamp();
        int ticks = 0;
        bool holds = true;
        while (holds && Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds)
        {
            ticks++;
            holds = host.Call(_ =>
            {
                game.Step(Still, 1f / 60f);
                bool stillHeld = game.World.Travel.HoldsLoading;
                if (stillHeld) onHeldTick?.Invoke();
                return stillHeld;
            });
            if (holds) Thread.Sleep(4);
        }
        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        string place = host.Call(_ => game.World.PlayerSpot.Place);
        Assert.False(holds, $"Crossing still held the world after {elapsed:F2} s ({ticks} ticks, place={place}).");
        return ticks;
    }

    /// <summary>
    /// Advances an active <see cref="RoadTravel"/> trip by up to <paramref name="worldSeconds"/>,
    /// declining any optional convoy meeting offers encountered along the way.
    /// </summary>
    internal static TravelStep AdvancePassingMeetings(ChaosWorld world, double worldSeconds)
    {
        double remaining = worldSeconds;
        TravelStep last = default;
        for (int i = 0; i < 16 && remaining > 0; i++)
        {
            last = world.Travel.Advance(remaining);
            remaining = Math.Max(0, remaining - last.Elapsed);
            if (world.Meetings.Offer is { Forced: false })
            {
                world.Meetings.Pass();
                if (!world.Travel.HasArrived) world.Travel.Resume();
                continue;
            }
            break;
        }
        return last;
    }

    /// <summary>
    /// Advances an active signpost <see cref="RoadTravel"/> trip to arrival, requests <see cref="RoadTravel.StepDown"/>,
    /// and waits for 12.5 cm cube colliders to finish loading and place the player.
    /// </summary>
    internal static int FinishSignpostTravel(EngineTestHost host, ChaosProduct game, double maxSeconds = 25.0, Action? onHeldTick = null)
    {
        host.Call(_ =>
        {
            ChaosWorld world = game.World;
            Assert.True(world.Travel.IsActive, "Expected an active RoadTravel trip.");
            double budget = world.Layout.SignpostTravelSecondsAt(world.Clock.Pace) + 60 * world.Clock.Pace;
            TravelStep step = AdvancePassingMeetings(world, budget);
            Assert.Equal(TravelPhase.Arrived, world.Travel.Phase);
            Assert.Equal(Passing.Over, step.Outcome);
            Assert.Null(world.Travel.StepDown());
        });
        return WaitForCrossing(host, game, maxSeconds, onHeldTick);
    }

    /// <summary>
    /// Places the player by hand at <paramref name="sceneFeet"/> and pumps deferred voxel streaming across separate
    /// <see cref="EngineTestHost.Call"/> frames until <see cref="ChaosWorld.CubeGroundReady"/> is true and
    /// <see cref="Roster.Walk"/> has moved the player's spot to the new location.
    /// </summary>
    internal static void PlaceAndWaitForGround(
        EngineTestHost host,
        ChaosProduct game,
        Func<ChaosWorld, Vector3> sceneFeet,
        float yawDegrees = 0,
        double maxSeconds = 15.0)
    {
        long start = Stopwatch.GetTimestamp();
        int ticks = 0;
        bool ready = false;
        while (!ready && Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds)
        {
            ticks++;
            ready = host.Call(_ =>
            {
                ChaosWorld world = game.World;
                Vector3 target = sceneFeet(world);
                if (!world.IsOnValley)
                {
                    game.Player.Place(target, yawDegrees: yawDegrees, onFloor: true);
                    game.Step(Still, 1f / 60f);
                    return true;
                }

                (double wx, double _, double wz) = game.Country.WorldFromLocal(target);
                double carryRadius = world.Range.IsNearRange(wx, wz)
                    ? ChaosGround.RangeCarryRadius
                    : ChaosGround.CubeCarryRadius;
                if (!game.Country.NearRing.CollidersReadyAround(wx, wz, carryRadius))
                {
                    if (!world.Travel.IsActive && !world.Travel.HoldsLoading)
                        game.Country.Step(target, playSeconds: 0f, underRoof: world.IsUnderRoof);
                    return false;
                }

                game.Player.Place(target, yawDegrees: yawDegrees, onFloor: true);
                game.Step(Still, 1f / 60f);
                if (world.CubeGroundReady) return true;
                if (!world.Travel.IsActive && !world.Travel.HoldsLoading)
                    game.Country.Step(game.Player.Feet, playSeconds: 0f, underRoof: world.IsUnderRoof);
                return false;
            });
            if (!ready) Thread.Sleep(4);
        }
        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        string diag = host.Call(_ => game.World.LoadedGround.CubeRingsDebugState());
        Assert.True(ready, $"CubeGroundReady stayed false after manual Player.Place for {elapsed:F2} s ({ticks} ticks; {diag}).");
    }

    /// <summary>
    /// Pumps progressive Near/Mid/Far ring streaming across separate <see cref="EngineTestHost.Call"/> frames until
    /// <see cref="ChaosVoxelCountry.AllSettled"/> is true, tracking chunk progress so contended CI runners don't fail
    /// a live stream while genuine hangs still trip the stall watchdog or hang net with full ring diagnostics.
    /// </summary>
    internal static RingSettleMetrics WaitForAllRingsSettled(
        EngineTestHost host,
        ChaosProduct game,
        string label,
        double stallSeconds = 20.0,
        double maxSeconds = 90.0)
    {
        (long startAdmitted, long startEvicted, (long, long, long, long, long, long, int, int, int) prevSnapshot) = host.Call(_ =>
        {
            ChaosVoxelCountry c = game.Country;
            long admitted = c.NearRing.AdmittedChunks + c.MidRing.AdmittedChunks + c.FarRing.AdmittedChunks;
            long evicted = c.NearRing.EvictedChunks + c.MidRing.EvictedChunks + c.FarRing.EvictedChunks;
            return (admitted, evicted, (
                c.NearRing.AdmittedChunks, c.MidRing.AdmittedChunks, c.FarRing.AdmittedChunks,
                c.NearRing.EvictedChunks, c.MidRing.EvictedChunks, c.FarRing.EvictedChunks,
                c.NearRing.ResidentChunks, c.MidRing.ResidentChunks, c.FarRing.ResidentChunks));
        });

        long start = Stopwatch.GetTimestamp();
        long lastProgress = start;
        int steps = 0;
        double maxStepMs = 0;
        bool settled = false;
        long lastAdmitted = startAdmitted;
        long lastEvicted = startEvicted;
        string? failReason = null;

        while (!settled)
        {
            (settled, double stepMs, long admitted, long evicted, (long, long, long, long, long, long, int, int, int) snapshot) = host.Call(_ =>
            {
                ChaosVoxelCountry c = game.Country;
                long ts = Stopwatch.GetTimestamp();
                c.Step(game.Player.Feet, playSeconds: 1f / 60f);
                double ms = Stopwatch.GetElapsedTime(ts).TotalMilliseconds;
                long a = c.NearRing.AdmittedChunks + c.MidRing.AdmittedChunks + c.FarRing.AdmittedChunks;
                long e = c.NearRing.EvictedChunks + c.MidRing.EvictedChunks + c.FarRing.EvictedChunks;
                return (c.AllSettled, ms, a, e, (
                    c.NearRing.AdmittedChunks, c.MidRing.AdmittedChunks, c.FarRing.AdmittedChunks,
                    c.NearRing.EvictedChunks, c.MidRing.EvictedChunks, c.FarRing.EvictedChunks,
                    c.NearRing.ResidentChunks, c.MidRing.ResidentChunks, c.FarRing.ResidentChunks));
            });

            steps++;
            if (stepMs > maxStepMs) maxStepMs = stepMs;
            lastAdmitted = admitted;
            lastEvicted = evicted;
            if (settled) break;

            long now = Stopwatch.GetTimestamp();
            if (snapshot != prevSnapshot)
            {
                prevSnapshot = snapshot;
                lastProgress = now;
            }
            else if (Stopwatch.GetElapsedTime(lastProgress, now).TotalSeconds >= stallSeconds)
            {
                failReason = $"no ring chunk progress for {stallSeconds:F1} s";
                break;
            }

            if (Stopwatch.GetElapsedTime(start, now).TotalSeconds >= maxSeconds)
            {
                failReason = $"exceeded {maxSeconds:F1} s hang net";
                break;
            }

            Thread.Sleep(2);
        }

        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        long admittedDelta = lastAdmitted - startAdmitted;
        long evictedDelta = lastEvicted - startEvicted;
        if (!settled)
        {
            string diag = host.Call(_ =>
            {
                ChaosVoxelCountry c = game.Country;
                return $"{c.NearRing.DebugSettledState()} | {c.MidRing.DebugSettledState()} | {c.FarRing.DebugSettledState()}";
            });
            Assert.True(settled, $"{label}: all three rings did not converge ({failReason}; steps={steps}, elapsed={elapsed:F2} s, admittedDelta={admittedDelta}, evictedDelta={evictedDelta}).\n  {diag}");
        }

        return new RingSettleMetrics(steps, elapsed, maxStepMs, admittedDelta, evictedDelta);
    }

    internal static void CrossToNorthbank(EngineTestHost host, ChaosProduct game)
    {
        PlaceAndWaitForGround(
            host,
            game,
            world => world.Roster.InScene(ChaosMap.Redgate, world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.2f));
        host.Call(_ =>
        {
            ChaosWorld world = game.World;
            Assert.Null(world.UseThing(world.Layout.NorthbankPost.Id));
            Assert.True(world.Travel.IsActive);
        });
        FinishSignpostTravel(host, game);
        host.Call(_ =>
        {
            game.Step(Still, 1f / 60f);
            Assert.False(game.World.Travel.IsActive);
            Assert.Equal(ChaosMap.Northbank, game.World.PlayerSpot.Place);
        });
    }

    internal static void CrossToRedgate(EngineTestHost host, ChaosProduct game)
    {
        PlaceAndWaitForGround(
            host,
            game,
            world => world.Roster.InScene(ChaosMap.Northbank, world.Layout.RedgatePost.At.Feet + Facing.Forward(world.Layout.RedgatePost.At.Yaw) * 1.2f));
        host.Call(_ =>
        {
            ChaosWorld world = game.World;
            Assert.Null(world.UseThing(world.Layout.RedgatePost.Id));
            Assert.True(world.Travel.IsActive);
        });
        FinishSignpostTravel(host, game);
        host.Call(_ =>
        {
            game.Step(Still, 1f / 60f);
            Assert.False(game.World.Travel.IsActive);
            Assert.Equal(ChaosMap.Redgate, game.World.PlayerSpot.Place);
        });
    }
}
