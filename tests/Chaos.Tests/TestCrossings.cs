using System.Diagnostics;
using System.Numerics;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;
using RustyWorlds.Places;

namespace Chaos.Tests;

/// <summary>
/// Shared time-based crossing waiters for tests. Real <see cref="Rusty.Engine.VoxelStreamer"/> workers need wall-clock
/// time to sample destination chunks and install colliders, so tests must never rely on a fixed tick count.
/// </summary>
internal static class TestCrossings
{
    internal static readonly FpsInputFrame Still = new(Vector2.Zero, false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    internal static int WaitForCrossing(ChaosProduct game, double maxSeconds = 25.0, Action? onHeldTick = null)
    {
        ChaosWorld world = game.World;
        long start = Stopwatch.GetTimestamp();
        int ticks = 0;
        while (world.Crossings.HoldsWorld && Stopwatch.GetElapsedTime(start).TotalSeconds < maxSeconds)
        {
            ticks++;
            game.Step(Still, 1f / 60f);
            if (world.Crossings.HoldsWorld)
            {
                onHeldTick?.Invoke();
                Thread.Sleep(4);
            }
        }
        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        Assert.False(world.Crossings.HoldsWorld,
            $"Crossing still held the world after {elapsed:F2} s ({ticks} ticks, place={world.PlayerSpot.Place}).");
        return ticks;
    }

    internal static int WaitForCrossing(EngineTestHost host, ChaosProduct game, double maxSeconds = 25.0)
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
                return game.World.Crossings.HoldsWorld;
            });
            if (holds) Thread.Sleep(4);
        }
        double elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
        Assert.False(holds, $"Crossing still held the world after {elapsed:F2} s ({ticks} ticks).");
        return ticks;
    }

    internal static void CrossToNorthbank(ChaosProduct game)
    {
        ChaosWorld world = game.World;
        Vector3 postFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.2f);
        game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60f);
        Assert.Null(world.UseThing(world.Layout.NorthbankPost.Id));
        WaitForCrossing(game);
        game.Step(Still, 1f / 60f);
        Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
    }

    internal static void CrossToRedgate(ChaosProduct game)
    {
        ChaosWorld world = game.World;
        Vector3 postFeet = world.Roster.InScene(ChaosMap.Northbank, world.Layout.RedgatePost.At.Feet + Facing.Forward(world.Layout.RedgatePost.At.Yaw) * 1.2f);
        game.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
        game.Step(Still, 1f / 60f);
        Assert.Null(world.UseThing(world.Layout.RedgatePost.Id));
        WaitForCrossing(game);
        game.Step(Still, 1f / 60f);
        Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
    }
}
