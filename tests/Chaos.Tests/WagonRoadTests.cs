using System.Numerics;
using Chaos.Land;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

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

            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(oneWay + 60);
            Assert.True(world.Convoy.Delivered);
            Assert.True(world.Convoy.Returning);
            Assert.NotNull(world.Convoy.Way);
            Assert.Equal(ChaosMap.GrainRoadReturnName, world.Convoy.Way!.Road.Name);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Equal(0ul, world.Convoy.OnWagon);
            Assert.NotNull(world.Convoy.ArrivedAt);
            unwatchedArrival = world.Convoy.ArrivedAt!.Value;

            // After the return trip, the empty wagon is parked home at Northbank.
            world.Rest(oneWay + 60);
            Assert.False(world.Convoy.Returning);
            Assert.Null(world.Convoy.Way);
            Assert.True(world.Convoy.IsWagonHome);
            Assert.Empty(world.Warned);
        });

        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Jump to just before the wagon enters Redgate's loaded ground (~25 s before arrival).
            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(oneWay - 25);
            Assert.False(world.Convoy.Delivered);
            Assert.NotNull(world.Convoy.Way);

            // Step frame-by-frame so the wagon enters play, crosses the West Gate, and reaches Redgate in view.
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

            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(oneWay + 60 * pace);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            double expected = 12 * 3600 + Math.Round(world.Convoy.OutboundRoad.Length / (ChaosConvoy.Speed / pace), 3);
            Assert.Equal(expected, world.Convoy.ArrivedAt!.Value, .05);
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
                Vector3 nbPostInFront = world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.3f;
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, nbPostInFront), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(world.Layout.NorthbankPost.Id));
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
                world.Rest(world.Convoy.OutboundTravelSeconds + 60);
                Assert.True(world.Convoy.Delivered);
                Assert.Equal(8ul, world.Convoy.InGranary);
                Assert.Equal(0ul, world.Convoy.OnWagon);
                Assert.Equal(6ul, world.PlayerGrain);

                // Travel back to Redgate and confirm Maren's granary count matches.
                Vector3 postFeet = world.Roster.InScene(ChaosMap.Northbank, world.Layout.RedgatePost.At.Feet + Facing.Forward(world.Layout.RedgatePost.At.Yaw) * 1.2f);
                reloaded.Player.Place(postFeet, yawDegrees: 0, onFloor: true);
                reloaded.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(world.Layout.RedgatePost.Id));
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
            Vector3 leverStand = world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0));
            game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, leverStand), yawDegrees: 0, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.True(world.Convoy.GateShut);

            // Advance past normal arrival time: convoy must be halted at west-gate with nothing delivered.
            world.Rest(world.Convoy.OutboundTravelSeconds + 60);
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
            game.World.Rest(game.World.Convoy.OutboundTravelSeconds + 60);
            baselineArrival = game.World.Convoy.ArrivedAt!.Value;
        });

        // Case A: Driver dies en route -> Escort takes over after HandsOver (10 s) and delivers the grain.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            world.Rest(200);
            world.Harm.Hurt(world.Convoy.Carter, Blow.Everything("ambush"));
            world.Rest(world.Convoy.OutboundTravelSeconds + 60);

            Assert.True(world.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Equal(baselineArrival + ChaosConvoy.HandsOver, world.Convoy.ArrivedAt!.Value, .05);
            Assert.Empty(world.Warned);
        });

        // Case B: Both driver and escort die -> journey ends and wagon stands with all 14 grain.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            world.Rest(world.Convoy.OutboundTravelSeconds - 10);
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

    [Fact]
    public void Empty_wagon_drives_back_through_west_gate_and_shutting_gate_traps_it_delaying_next_convoy()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Case A: Watch delivery and watch the empty wagon turn around and drive back out through the open West Gate.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(oneWay - 10);
            for (int i = 0; i < 60 * 25 && !world.Convoy.Delivered; i++)
                game.Step(Still, 1f / 60);
            Assert.True(world.Convoy.Delivered);
            Assert.True(world.Convoy.Returning);
            Assert.Equal(0ul, world.Convoy.OnWagon);

            // Keep stepping so the empty wagon comes into play and clears Redgate's West Gate westbound.
            bool sawReturnInPlay = false;
            bool passedGate = false;
            for (int i = 0; i < 60 * 35; i++)
            {
                game.Step(Still, 1f / 60);
                if (world.Convoy.Way is { InPlay: true } way && way.Road.Name == ChaosMap.GrainRoadReturnName)
                {
                    sawReturnInPlay = true;
                    if (way.Passed > 0)
                    {
                        passedGate = true;
                        break;
                    }
                }
            }
            Assert.True(sawReturnInPlay, "Expected returning empty wagon to enter live play in Redgate.");
            Assert.True(passedGate, $"Expected returning empty wagon to clear West Gate. Status: {world.Convoy.StatusSummary}");

            world.Rest(oneWay + 60);
            Assert.False(world.Convoy.Returning);
            Assert.True(world.Convoy.IsWagonHome);
            Assert.Null(world.Convoy.Way);
            Assert.Empty(world.Warned);
        });

        // Case B: Shut the West Gate right after delivery -> empty wagon is trapped in Redgate, Day 1 convoy does NOT teleport,
        // save/reload preserves the halted return, and opening the gate lets it roll home and then launch the late Day 1 convoy!
        host.Call(engine =>
        {
            string savedJson;
            double oneWay;
            using (ChaosProduct game = new(engine))
            {
                ChaosWorld world = game.World;
                oneWay = world.Convoy.OutboundTravelSeconds;
                world.Rest(oneWay + 2); // ~2 s after delivery, well before WestGateReturnMetres (19 m / 1.4 = 13.6 s)
                Assert.True(world.Convoy.Delivered);
                Assert.True(world.Convoy.Returning);
                Assert.Equal(1, world.Grain.ConvoysDispatched);

                // Shut the West Gate via the lever.
                Vector3 leverStand = world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0));
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, leverStand), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
                Assert.True(world.Convoy.GateShut);

                // Rest a full day past Day 1 noon: empty wagon stays halted at west-gate, and Day 1 convoy NEVER teleports out!
                world.Rest(ChaosGrainEconomy.DaySeconds + 120);
                Assert.True(world.Convoy.Returning);
                Assert.False(world.Convoy.IsWagonHome);
                Assert.NotNull(world.Convoy.Way);
                Assert.Equal(Halt.Gate, world.Convoy.Way!.Held?.Kind);
                Assert.Equal(ChaosMap.WestGateId, world.Convoy.Way.Held?.By);
                Assert.Equal(1, world.Grain.ConvoysDispatched);

                savedJson = world.SaveJson();
            }

            ChaosSave restored = ChaosWorld.LoadJson(savedJson);
            using (ChaosProduct reloaded = new(engine, restored))
            {
                ChaosWorld world = reloaded.World;
                Assert.True(world.Convoy.Returning);
                Assert.False(world.Convoy.IsWagonHome);
                Assert.NotNull(world.Convoy.Way);
                Assert.Equal(ChaosMap.GrainRoadReturnName, world.Convoy.Way!.Road.Name);
                Assert.Equal(Halt.Gate, world.Convoy.Way.Held?.Kind);

                // Open the gate so the trapped empty wagon drives back to Northbank,
                // then immediately rolls out the late Day 1 convoy (~60 s later) instead of losing a whole day!
                Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
                Assert.False(world.Convoy.GateShut);
                Assert.True(world.Grain.PendingDailyDispatch);

                // Right when it reaches Northbank, it is briefly home before loading.
                world.Rest(oneWay + 10);
                Assert.False(world.Convoy.Returning);
                Assert.True(world.Convoy.IsWagonHome);

                // 80 s later (past the 60 s loading delay), the delayed Day 1 convoy has rolled out!
                world.Rest(80);
                Assert.False(world.Grain.PendingDailyDispatch);
                Assert.Equal(2, world.Grain.ConvoysDispatched);
                Assert.NotNull(world.Convoy.Way);
                Assert.Equal(ChaosMap.GrainRoadName, world.Convoy.Way!.Road.Name);
                Assert.Empty(world.Warned);
            }
        });
    }

    [Fact]
    public void Destroyed_river_bridge_halts_wagon_before_gap_and_restoring_it_resumes_delivery()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            Assert.NotEmpty(world.Land.Bridges);

            int firstBridge = world.Land.Bridges[0].Index;
            string expectedGate = ChaosValleyLayout.BridgeGateName(firstBridge);
            world.DestroyBridge(firstBridge);

            // Advance past normal arrival: wagon must stop on the approaching DRY BANK before the collapsed bridge gap!
            world.Rest(world.Convoy.OutboundTravelSeconds + 120);
            Assert.False(world.Convoy.Delivered);
            Assert.Equal(0ul, world.Convoy.InGranary);
            Assert.NotNull(world.Convoy.Way);
            Assert.Equal(Halt.Gate, world.Convoy.Way!.Held?.Kind);
            Assert.Equal(expectedGate, world.Convoy.Way.Held?.By);

            double haltAlong = world.Convoy.Way.At(world.Clock.Now);
            var haltSpot = world.Convoy.Way.SpotAt(haltAlong);
            ChaosColumn haltCol = world.Land.ColumnAt(haltSpot.Feet.X, haltSpot.Feet.Z);
            Assert.True(haltCol.IsDryLand, $"Expected halted wagon leader on dry bank before bridge, got {haltCol.WaterKind} (surf={haltCol.SurfaceY:F2}, water={haltCol.WaterY:F2}).");
            Assert.False(haltCol.IsOnBridge, "Halted wagon leader must stand on the approaching dry bank, not on the bridge span.");
            Assert.True(world.Land.HasVoxelEdits, "DestroyBridge must clear actual 12.5 cm deck cubes rather than flipping a separate flag.");

            // Restore the bridge -> cubes restored, convoy crosses and delivers all 14 sacks.
            world.RestoreBridge(firstBridge);
            Assert.True(world.Land.IsBridgePassable(firstBridge));
            world.Rest(world.Convoy.OutboundTravelSeconds + 120);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(ChaosGoods.WagonLoad, world.Convoy.InGranary);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Bridge_breaking_while_wagon_is_between_banks_drops_wagon_and_cargo_into_river()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            Assert.NotEmpty(world.Land.Bridges);

            ChaosBridgeCrossing bridge = world.Land.Bridges[0];
            // Advance until the wagon is right between the two banks of bridge #1.
            double midTime = bridge.DistanceAlongRoad / ChaosConvoy.Speed;
            world.Rest(midTime);
            Assert.NotNull(world.Convoy.Way);
            double along = world.Convoy.Way!.At(world.Clock.Now);
            Assert.InRange(along, bridge.StartAlongRoad, bridge.EndAlongRoad);

            // Collapse the bridge underneath the wagon!
            world.DestroyBridge(bridge.Index);

            Assert.Null(world.Convoy.Way);
            Assert.False(world.Convoy.Delivered);
            Assert.False(world.Convoy.WagonAtNorthbank);
            Assert.Equal(0ul, world.Convoy.InGranary);
            Assert.Equal(0ul, world.Convoy.OnWagon);
            Assert.Contains("fell into the river", world.LastNotice);
            var where = world.Things.WhereIs(ChaosMap.GrainWagonId);
            Assert.NotNull(where);
            Assert.True(where!.Value.Feet.Y <= bridge.RiverSurfaceY + 0.1f, $"Expected fallen wagon in riverbed (<= {bridge.RiverSurfaceY:F2}), got Y={where.Value.Feet.Y:F2}.");
            Assert.Empty(world.Warned);
        });
    }
}
