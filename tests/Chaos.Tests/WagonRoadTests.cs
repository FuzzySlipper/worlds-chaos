using System.Numerics;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;

namespace Chaos.Tests;

public sealed class WagonRoadTests
{
    private static readonly FpsInputFrame Still = default;

    [Fact]
    public void Convoy_arrives_at_same_moment_watched_or_unwatched_and_at_pace_30()
    {
        using EngineTestHost host = EngineTestHost.Create();

        double unwatchedArrival = 0;
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.OnWagon);
            Assert.Equal(0ul, world.Convoy.InGranary);

            world.Rest(1000);
            Assert.True(world.Convoy.Delivered);
            Assert.Null(world.Convoy.Way);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Equal(0ul, world.Convoy.OnWagon);
            Assert.NotNull(world.Convoy.ArrivedAt);
            unwatchedArrival = world.Convoy.ArrivedAt!.Value;
            Assert.Empty(world.Warned);
        });

        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Jump to just before the wagon enters Redgate's loaded north-west approach (1204 m of 1266.5 m).
            world.Rest(860);
            Assert.False(world.Convoy.Delivered);
            Assert.NotNull(world.Convoy.Way);

            // Step frame-by-frame so the wagon enters play, crosses the West Gate, and reaches the Granary in view.
            bool sawInPlay = false;
            for (int i = 0; i < 60 * 60 && !world.Convoy.Delivered; i++)
            {
                game.Step(Still, 1f / 60);
                if (world.Convoy.Way is { InPlay: true }) sawInPlay = true;
            }

            Assert.True(sawInPlay, $"Expected grain wagon to enter live play on Redgate's approach. Status: {world.Convoy.StatusSummary}");
            Assert.True(world.Convoy.Delivered, $"Expected delivery. Status: {world.Convoy.StatusSummary}, Clock: {world.Clock.Now}");
            Assert.Equal(unwatchedArrival, world.Convoy.ArrivedAt!.Value, 1e-6);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Equal(0ul, world.Convoy.OnWagon);
            Assert.Empty(world.Warned);
        });

        host.Call(engine =>
        {
            const double pace = 30;
            using ChaosProduct game = new(engine, pace: pace);
            ChaosWorld world = game.World;

            world.Rest(1000 * pace);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            double expected = 12 * 3600 + Math.Round(ChaosMap.GrainRoad.Length / (ChaosConvoy.Speed / pace), 3);
            Assert.Equal(expected, world.Convoy.ArrivedAt!.Value, .01);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Stealing_grain_in_northbank_reduces_redgate_delivery_and_survives_save_reload()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            string savedJson;
            using (ChaosProduct game = new(engine))
            {
                ChaosWorld world = game.World;

                // Travel immediately to Northbank while the convoy is still rolling out of the yard.
                game.Player.Place(new Vector3(0, 0, -18.5f), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(ChaosMap.NorthbankPost.Id));
                for (int i = 0; i < 10 && world.Crossings.HoldsWorld; i++) game.Step(Still, 1f / 60);
                game.Step(Still, 1f / 60);

                Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
                Assert.NotNull(world.Convoy.Way);
                Assert.True(world.Convoy.Way!.InPlay);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Convoy.Carter));
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Convoy.Escort));

                // Stand beside the wagon, take 1 sack via Uses (E) and 5 more into pack.
                Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
                game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
                Assert.Equal(5ul, world.Convoy.TakeFromWagon(world.Player, 5));

                Assert.Equal(6ul, world.PlayerGrain);
                Assert.Equal(8ul, world.Convoy.OnWagon);

                savedJson = world.SaveJson();
            }

            ChaosSave restored = ChaosWorld.LoadJson(savedJson);
            using (ChaosProduct reloaded = new(engine, restored))
            {
                ChaosWorld world = reloaded.World;
                Assert.Equal(6ul, world.PlayerGrain);
                Assert.Equal(8ul, world.Convoy.OnWagon);

                // Let the rest of the journey play out while we stay in Northbank, then visit Redgate.
                world.Rest(1000);
                Assert.True(world.Convoy.Delivered);
                Assert.Equal(8ul, world.Convoy.InGranary);
                Assert.Equal(0ul, world.Convoy.OnWagon);
                Assert.Equal(6ul, world.PlayerGrain);

                // Travel back to Redgate and confirm Maren's granary count matches.
                Vector3 postFeet = world.Roster.InScene(ChaosMap.Northbank, ChaosMap.RedgatePost.At.Feet);
                reloaded.Player.Place(postFeet + new Vector3(0, 0, -1.2f), yawDegrees: 180, onFloor: true);
                reloaded.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(ChaosMap.RedgatePost.Id));
                for (int i = 0; i < 10 && world.Crossings.HoldsWorld; i++) reloaded.Step(Still, 1f / 60);
                reloaded.Step(Still, 1f / 60);

                Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
                Assert.Equal(8ul, world.Convoy.InGranary);
                Assert.Empty(world.Warned);
            }
        });
    }

    [Fact]
    public void Shut_west_gate_halts_convoy_until_lever_opens_it()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Stand beside Redgate's West Gate lever and shut the gate.
            game.Player.Place(ChaosMap.WestGateLeverBox.Centre with { Y = 0 } + new Vector3(1.2f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.True(world.Convoy.GateShut);

            // Advance past normal arrival time: convoy must be halted at west-gate with nothing delivered.
            world.Rest(1000);
            Assert.False(world.Convoy.Delivered);
            Assert.Equal(0ul, world.Convoy.InGranary);
            Assert.NotNull(world.Convoy.Way);
            Assert.Equal(Halt.Gate, world.Convoy.Way!.Held?.Kind);
            Assert.Equal(ChaosMap.WestGateId, world.Convoy.Way.Held?.By);

            // Open the gate with the lever and step forward until it rolls through and delivers.
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.False(world.Convoy.GateShut);

            for (int i = 0; i < 60 * 40 && !world.Convoy.Delivered; i++) game.Step(Still, 1f / 60);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Lost_driver_hands_reins_to_escort_and_losing_both_strands_wagon()
    {
        using EngineTestHost host = EngineTestHost.Create();

        double baselineArrival = 0;
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.World.Rest(1000);
            baselineArrival = game.World.Convoy.ArrivedAt!.Value;
        });

        // Case A: Driver dies en route -> Escort takes over after HandsOver (10 s) and delivers the grain.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            world.Rest(200);
            world.Harm.Hurt(world.Convoy.Carter, Blow.Everything("ambush"));
            world.Rest(1000);

            Assert.True(world.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Equal(baselineArrival + ChaosConvoy.HandsOver, world.Convoy.ArrivedAt!.Value, .01);
            Assert.Empty(world.Warned);
        });

        // Case B: Both driver and escort die -> journey ends and wagon stands with all 14 grain.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            world.Rest(875);
            game.Step(Still, 1f / 60);
            Assert.NotNull(world.Convoy.Way);
            Assert.True(world.Convoy.Way!.InPlay);

            world.Harm.Hurt(world.Convoy.Carter, Blow.Everything("ambush"));
            world.Harm.Hurt(world.Convoy.Escort, Blow.Everything("ambush"));
            game.Step(Still, 1f / 60);

            Assert.Null(world.Convoy.Way);
            Assert.False(world.Convoy.Delivered);
            Assert.Equal(0ul, world.Convoy.InGranary);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.OnWagon);
            Assert.Empty(world.Warned);
        });
    }
}
