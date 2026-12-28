using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;
using RustyWorlds.Places;

namespace Chaos.Tests;

/// <summary>
/// Shared time-based crossing waiters for tests. Every crossing step runs in its own <see cref="EngineTestHost.Call"/>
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
                bool stillHeld = game.World.Crossings.HoldsWorld;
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

    internal static void CrossToNorthbank(EngineTestHost host, ChaosProduct game)
    {
        host.Call(_ =>
        {
            ChaosWorld world = game.World;
            Vector3 postFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.2f);
            game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60f);
            Assert.Null(world.UseThing(world.Layout.NorthbankPost.Id));
        });
        WaitForCrossing(host, game);
        host.Call(_ =>
        {
            game.Step(Still, 1f / 60f);
            Assert.Equal(ChaosMap.Northbank, game.World.PlayerSpot.Place);
        });
    }

    internal static void CrossToRedgate(EngineTestHost host, ChaosProduct game)
    {
        host.Call(_ =>
        {
            ChaosWorld world = game.World;
            Vector3 postFeet = world.Roster.InScene(ChaosMap.Northbank, world.Layout.RedgatePost.At.Feet + Facing.Forward(world.Layout.RedgatePost.At.Yaw) * 1.2f);
            game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60f);
            Assert.Null(world.UseThing(world.Layout.RedgatePost.Id));
        });
        WaitForCrossing(host, game);
        host.Call(_ =>
        {
            game.Step(Still, 1f / 60f);
            Assert.Equal(ChaosMap.Redgate, game.World.PlayerSpot.Place);
        });
    }
}
