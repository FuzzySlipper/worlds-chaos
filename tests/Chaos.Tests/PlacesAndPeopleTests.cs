using System.Numerics;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class PlacesAndPeopleTests
{
    private static readonly FpsInputFrame Still = default;

    [Fact]
    public void Walking_between_redgate_granary_and_valley_updates_place_and_inherited_rules()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
            Assert.Equal("the Crown", world.Atlas.Ask(ChaosMap.Law, world.PlayerSpot));
            Assert.False(world.Atlas.Ask(ChaosMap.Roof, world.PlayerSpot));
            Assert.False(world.Atlas.Ask(ChaosMap.Camp, world.PlayerSpot));

            // Walk into the joined Granary through its doorway (local x > 6, z = -4, rotated by RedgateQuarterTurns).
            Vector3 granaryApproach = world.Layout.RotateRedgateLocal(new Vector3(4.5f, 0, -4));
            float intoGranaryYaw = world.Layout.RotateRedgateYaw(MathF.PI / 2) * (180f / MathF.PI);
            game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, granaryApproach), yawDegrees: intoGranaryYaw, onFloor: true);
            FpsInputFrame ahead = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 60; i++) game.Step(ahead, 1f / 60);

            Assert.Equal(ChaosMap.Granary, world.PlayerSpot.Place);
            Assert.Equal("Redgate Granary", world.CurrentPlaceName);
            Assert.Equal("the Crown", world.Atlas.Ask(ChaosMap.Law, world.PlayerSpot));
            Assert.True(world.Atlas.Ask(ChaosMap.Roof, world.PlayerSpot));
            Assert.True(world.Atlas.Ask(ChaosMap.Dark, world.PlayerSpot) >= .25f);
            Assert.Contains("Redgate Granary", world.LastNotice);

            // Walk out Redgate's west gate (local x < -20, z = 0, rotated) onto the open valley.
            Vector3 gateApproach = world.Layout.RotateRedgateLocal(new Vector3(-18.5f, 0, 0));
            float outGateYaw = world.Layout.RotateRedgateYaw(-MathF.PI / 2) * (180f / MathF.PI);
            game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, gateApproach), yawDegrees: outGateYaw, onFloor: true);
            for (int i = 0; i < 60; i++) game.Step(ahead, 1f / 60);

            Assert.True(world.Atlas.Within(world.PlayerSpot.Place, ChaosMap.Valley), $"Expected valley square, got {world.PlayerSpot.Place}");
            Assert.Equal("the valley", world.CurrentPlaceName);
            Assert.Null(world.Atlas.Ask(ChaosMap.Law, world.PlayerSpot));
            Assert.True(world.Atlas.Ask(ChaosMap.Camp, world.PlayerSpot));
        });
    }

    [Fact]
    public void Watchhouse_door_crosses_to_apart_interior_wakes_hale_and_returns_facing_out()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine, loadsIn: 4));
        try
        {
            double clockBefore = 0;
            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Hale));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));

                // Stand in front of the Watchhouse door on Redgate's square and look at it.
                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                float lookAtDoorYaw = Facing.Yaw(-Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw)) * (180f / MathF.PI);
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), yawDegrees: lookAtDoorYaw, onFloor: true);
                game.Step(Still, 1f / 60);
                world.Look(game.Player.Gaze);
                Assert.Equal("[E] Enter the Watchhouse", world.Prompt);

                Assert.Null(world.UsePointed());
                Assert.True(world.Crossings.HoldsWorld);

                clockBefore = game.Clock.Now;
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                Assert.False(world.Crossings.HoldsWorld);
                Assert.Equal(clockBefore, game.Clock.Now, .001);
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.Equal("the Crown", world.Atlas.Ask(ChaosMap.Law, world.PlayerSpot));
                Assert.True(world.Atlas.Ask(ChaosMap.Roof, world.PlayerSpot));

                // Step once so roster presence settles in Watchhouse.
                game.Step(Still, 1f / 60);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Hale));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Mercer));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Maren));

                // Speak with Corporal Hale inside the Watchhouse.
                Vector3 haleFeet = world.Roster.StandingOf(world.People.Hale).Feet;
                game.Player.Place(haleFeet + new Vector3(0, 0, -1.2f), yawDegrees: 180, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing("hale"));
                Assert.Contains("Corporal Hale", world.LastNotice);

                // Exit back out to Redgate through watchhouse-exit.
                Vector3 exitFeet = world.Roster.InScene(ChaosMap.Watchhouse, ChaosMap.WatchhouseExit.At.Feet);
                game.Player.Place(exitFeet + new Vector3(0, 0, 1.0f), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(ChaosMap.WatchhouseExit.Id));
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                game.Step(Still, 1f / 60);
                Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Hale));
                Assert.Empty(world.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Road_signposts_cross_1200_metres_to_northbank_rebase_origin_and_wake_bram()
    {
        using EngineTestHost host = EngineTestHost.Create();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine));
        try
        {
            double clockBeforeNorthbank = host.Call(_ =>
            {
                ChaosWorld world = game.World;

                // Stand before Redgate's road signpost and travel to Northbank.
                Vector3 nbPostInFront = world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.3f;
                float lookNbPostYaw = Facing.Yaw(-Facing.Forward(world.Layout.NorthbankPost.At.Yaw)) * (180f / MathF.PI);
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, nbPostInFront), yawDegrees: lookNbPostYaw, onFloor: true);
                game.Step(Still, 1f / 60);
                world.Look(game.Player.Gaze);
                Assert.StartsWith("[E] Travel to Northbank (", world.Prompt);

                double clockBefore = game.Clock.Now;
                Assert.Null(world.UsePointed());
                Assert.True(world.Travel.IsActive);
                return clockBefore;
            });

            TestCrossings.FinishSignpostTravel(host, game);

            float lookRgPostYaw = host.Call(_ =>
            {
                ChaosWorld world = game.World;
                game.Step(Still, 1f / 60);

                Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
                Assert.Equal("Northbank", world.CurrentPlaceName);
                Assert.Equal("the Guild", world.Atlas.Ask(ChaosMap.Law, world.PlayerSpot));
                Assert.True(world.CubeGroundReady);
                // Signpost travel takes real walking time along the grain road on the single world clock.
                Assert.True(game.Clock.Now - clockBeforeNorthbank >= world.Layout.SignpostTravelSeconds - 1.0,
                    $"Expected signpost travel to advance clock by ~{world.Layout.SignpostTravelSeconds:0}s, advanced {game.Clock.Now - clockBeforeNorthbank:0.0}s");
                // Scene origin rebased to a 64 m multiple near Northbank so horizontal scene coordinates stay small.
                (long ox, long oz) = world.CurrentOrigin;
                Assert.Equal(0, ox % ChaosWorld.OriginQuantum);
                Assert.Equal(0, oz % ChaosWorld.OriginQuantum);
                Assert.True(new Vector2(game.Player.Feet.X, game.Player.Feet.Z).Length() < 100, $"Expected rebased horizontal scene feet near origin, got {game.Player.Feet}");
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Bram));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Mercer));

                // Walk a little inside Northbank to confirm ground collision works after rebasing.
                FpsInputFrame ahead = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
                Vector3 startFeet = game.Player.Feet;
                for (int i = 0; i < 30; i++) game.Step(ahead, 1f / 60);
                Assert.True(game.Player.Grounded);
                float walked = Vector2.Distance(new(startFeet.X, startFeet.Z), new(game.Player.Feet.X, game.Player.Feet.Z));
                Assert.True(walked > 1f, $"Expected walking in Northbank > 1 m, walked {walked:F2} m");

                return Facing.Yaw(-Facing.Forward(world.Layout.RedgatePost.At.Yaw)) * (180f / MathF.PI);
            });

            // Speak with Factor Bram.
            TestCrossings.PlaceAndWaitForGround(
                host,
                game,
                world => world.Roster.StandingOf(world.People.Bram).Feet + new Vector3(0, 0, 1.3f),
                yawDegrees: 0);
            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                Assert.Null(world.UseThing("bram"));
                Assert.Contains("Factor Bram", world.LastNotice);
            });

            // Return to Redgate via Northbank's signpost (wait for ground at the manual placement so deferred colliders settle).
            TestCrossings.PlaceAndWaitForGround(
                host,
                game,
                world => world.Roster.InScene(ChaosMap.Northbank, world.Layout.RedgatePost.At.Feet + Facing.Forward(world.Layout.RedgatePost.At.Yaw) * 1.2f),
                yawDegrees: lookRgPostYaw);
            double clockBeforeRedgate = host.Call(_ =>
            {
                ChaosWorld world = game.World;
                double clockBefore = game.Clock.Now;
                Assert.Null(world.UseThing(world.Layout.RedgatePost.Id));
                Assert.True(world.Travel.IsActive);
                return clockBefore;
            });

            TestCrossings.FinishSignpostTravel(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                game.Step(Still, 1f / 60);
                Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
                Assert.True(world.CubeGroundReady);
                Assert.True(game.Clock.Now - clockBeforeRedgate >= world.Layout.SignpostTravelSeconds - 1.0);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Bram));
                Assert.Empty(world.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Residents_patrol_on_walk_grid_hold_posts_and_survive_save_reload()
    {
        using EngineTestHost host = EngineTestHost.Create();
        string savedJson;
        double savedClock;
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                Assert.Equal(world.People.Mercer, world.People.Posts.Holder(ChaosPeople.RedgateWatchPost));

                Vector3 mercerStart = world.Roster.StandingOf(world.People.Mercer).Feet;
                for (int i = 0; i < 180; i++) game.Step(Still, 1f / 60);
                Vector3 mercerAfter = world.Roster.StandingOf(world.People.Mercer).Feet;
                Assert.True(Vector3.Distance(mercerStart, mercerAfter) > 2f, $"Expected Mercer to patrol, moved from {mercerStart} to {mercerAfter}");

                // Travel to Northbank, rest one full day, and save through JSON.
                Vector3 nbPostInFront = world.Layout.NorthbankPost.At.Feet + Facing.Forward(world.Layout.NorthbankPost.At.Yaw) * 1.3f;
                float lookNbPostYaw = Facing.Yaw(-Facing.Forward(world.Layout.NorthbankPost.At.Yaw)) * (180f / MathF.PI);
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, nbPostInFront), yawDegrees: lookNbPostYaw, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(world.Layout.NorthbankPost.Id));
                Assert.True(world.Travel.IsActive);
            });
            TestCrossings.FinishSignpostTravel(host, game);
            (savedClock, savedJson) = host.Call(_ =>
            {
                ChaosWorld world = game.World;
                world.Rest(24 * 3600);
                Assert.Equal(1, game.Days);
                return (game.Clock.Now, world.SaveJson());
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }

        host.Call(engine =>
        {
            ChaosSave restored = ChaosWorld.LoadJson(savedJson);
            using (ChaosProduct reloaded = new(engine, restored))
            {
                ChaosWorld world = reloaded.World;
                Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
                Assert.Equal(1, reloaded.Days);
                Assert.Equal(savedClock, reloaded.Clock.Now, .001);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Bram));
                Assert.Equal(Presence.Away, world.Roster.PresenceOf(world.People.Mercer));
                Assert.Equal(world.People.Mercer, world.People.Posts.Holder(ChaosPeople.RedgateWatchPost));
                Assert.Empty(world.Warned);
            }
        });
    }
}
