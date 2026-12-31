using System.Numerics;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

/// <summary>
/// Headless real-Engine proofs for #13179: Northbank grain-wagon ownership (<see cref="Ownership.StealWords"/>),
/// <see cref="TakingWitnesses"/> writing observations into <see cref="ChaosReports.Knowledge"/> via
/// <see cref="Uniforms.WitnessedDeed"/>, <see cref="ChaosNoticing"/> reading <see cref="Knowledge"/> for pursuit,
/// unseen vs witnessed vs shut-gate-obstructed takings, full-pack/partial-fit/interrupted takings with zero delivery
/// discrepancy, dead witnesses never telling Bram, and Bram learning the thief only when a surviving witness gets home.
/// </summary>
public sealed class TakingWitnessesTests
{
    private static readonly FpsInputFrame Still = default;

    [Fact]
    public void Wagon_prompt_names_stealing_and_ownership_marks_survive_save_reload()
    {
        using EngineTestHost host = EngineTestHost.Create();
        using InMemorySaveStore store = new();

        host.Call(engine =>
        {
            using ChaosProduct game = new(engine, saveStore: store);
            ChaosWorld world = game.World;

            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            world.Look(game.Player.Gaze);

            // 1. Direct prompt at the wagon names stealing via Ownership.StealWords.
            Assert.Equal(ChaosMap.GrainWagonId, world.Pointing.At?.Id);
            Named primary = world.Pointing.Named(0);
            Assert.True(primary.Minded);
            Assert.Equal("Steal 1 grain sack (Northbank's)", primary.Words);
            Assert.StartsWith("[E] Steal 1 grain sack (Northbank's)", world.Prompt, StringComparison.Ordinal);

            // 2. Permitted guild member (Carter) has Leave.InTrust, NOT minded, and does not read as stealing.
            Assert.Equal(Leave.InTrust, world.Uses.May(world.Convoy.Carter, wagon, world.Contents.Take.Verb));
            List<Use> carterUses = [];
            world.Uses.Of(world.Convoy.Carter, wagon, carterUses);
            Use carterTake = Assert.Single(carterUses, u => u.Verb.Name == world.Contents.Take.Verb.Name);
            Assert.False(carterTake.Minded);
            Assert.Equal("Take 1 grain sack", carterTake.Words);

            // 3. Opening the wagon in Search also names taking a portion as stealing.
            Assert.Null(world.OpenContainer(ChaosMap.GrainWagonId));
            Assert.True(world.Search.IsOpen);
            Assert.True(wagon.Actor.TryGet(out HoldsThings? wagonHolds));
            Lot wagonGrain = Assert.Single(wagonHolds.Lots, l => l.Item == ChaosGoods.Grain.Id);
            List<Use> portionUses = [];
            world.Uses.Of(world.Player, wagon, portionUses, new Portion(wagonGrain, 1));
            Use portionTake = Assert.Single(portionUses, u => u.Verb.Name == world.Contents.Take.Verb.Name);
            Assert.True(portionTake.Minded);
            Assert.Equal("Steal (Northbank's)", portionTake.Words);
            world.ClosePackAndHotbar();

            // 4. Steal 6 sacks and verify stolen Ownership marks persist in the player's pack across save/reload.
            for (int i = 0; i < 6; i++) Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(6ul, world.PlayerGrain);
            Assert.Equal(8ul, world.Convoy.OnWagon);

            Assert.True(world.TryGetPlayerPack(out HoldsThings? pack));
            Lot stolen = Assert.Single(pack!.Lines, l => l.Item == ChaosGoods.Grain.Id);
            Assert.Equal(ChaosOwnerRules.GuildOwner, world.Ownership.Of(stolen));
            Assert.Equal(6ul, world.Ownership.NotTheirs(world.Player, stolen));
            Assert.Contains("not yours", world.Ownership.Says(world.Player, "Grain Sack", stolen), StringComparison.OrdinalIgnoreCase);

            game.Shutdown();
        });

        ChaosProduct resumed = host.Call(engine => ChaosProduct.ResumeFromStore(engine, store));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld world = resumed.World;
                Assert.Equal(6ul, world.PlayerGrain);
                Assert.True(world.TryGetPlayerPack(out HoldsThings? pack));
                Lot stolenAfterReload = Assert.Single(pack!.Lines, l => l.Item == ChaosGoods.Grain.Id);
                Assert.Equal(ChaosOwnerRules.GuildOwner, world.Ownership.Of(stolenAfterReload));
                Assert.Equal(6ul, world.Ownership.NotTheirs(world.Player, stolenAfterReload));
                Assert.Empty(world.Warned);
            });
        }
        finally
        {
            host.Call(_ => resumed.Dispose());
        }
    }

    [Fact]
    public void Six_sacks_behind_escorts_back_vs_before_their_eyes_changes_pursuit_and_what_bram_hears()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Run A: UNSEEN (behind escort's, carter's, and Bram's backs).
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            TurnAwayFrom(world, world.Convoy.Escort, game.Player.Feet);
            TurnAwayFrom(world, world.Convoy.Carter, game.Player.Feet);
            TurnAwayFrom(world, world.People.Bram, game.Player.Feet);

            // Take 6 of 14 sacks unseen -> 0 witnesses, 0 chase, 0 shout, travel NOT refused!
            for (int i = 0; i < 6; i++)
            {
                Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
                Assert.DoesNotContain("Guild Escort:", world.LastNotice);
            }
            Assert.Equal(6ul, world.PlayerGrain);
            Assert.Equal(8ul, world.Convoy.OnWagon);
            Assert.Empty(TheftDeedsOf(world, "escort-1"));
            Assert.Empty(TheftDeedsOf(world, "carter"));
            Assert.Empty(TheftDeedsOf(world, "bram"));
            Assert.False(world.NoticingRules.IsHostile("escort-1"));
            Assert.Null(world.NoticingRules.PursuedBy());

            // Advance past Redgate unloading (8 arrive), Maren's receipt + Bram's decision, AND convoy return home to Northbank
            // (stopping at 2 * oneWay + 15 s, after return home and before the 60 s replacement loading delay dispatches Convoy #2).
            double oneWay = world.Convoy.OutboundTravelSeconds;
            double homeAt = 12 * 3600 + 2 * oneWay + 15;
            world.Rest(homeAt - world.Clock.Now);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(8ul, world.Convoy.InGranary);
            Assert.True(world.Convoy.IsWagonHome);
            Assert.Single(world.Reports.Orders);
            Assert.Equal(BramAction.SendReplacement, world.Reports.FirstOrder!.Action);
            Assert.Equal(6ul, world.Reports.FirstOrder!.ReplacementSacks);
            Assert.Contains("no culprit", world.Reports.FirstOrder!.Why);

            // Even after the convoy is home, Bram has ZERO theft deeds and never names the player!
            Assert.Empty(TheftDeedsOf(world, "bram"));
            string bramSpeaks = world.Reports.SpeakAsFactor("bram", world.Clock.Now);
            Assert.Contains("shortfall of 6 sacks with no culprit named", bramSpeaks);
            Assert.DoesNotContain("steal from the grain wagon", bramSpeaks);
            Assert.Empty(world.Warned);
        });

        // Run B: OBSERVED (right before the escort's eyes; Bram turned away so he cannot see it himself).
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            FaceToward(world, world.Convoy.Escort, game.Player.Feet, withinMetres: 4.0f);
            TurnAwayFrom(world, world.Convoy.Carter, game.Player.Feet);
            TurnAwayFrom(world, world.People.Bram, game.Player.Feet);

            // DiscoveryPolicy.Witnessed: player CAN steal all 6 sacks right in front of the escort, who shouts & gives chase!
            Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            string firstNotice = world.LastNotice;
            Assert.Contains("Guild Escort:", firstNotice);
            for (int i = 1; i < 6; i++)
            {
                Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
                Assert.DoesNotContain("Guild Escort:", world.LastNotice);
            }
            Assert.Equal(6ul, world.PlayerGrain);
            Assert.Equal(8ul, world.Convoy.OnWagon);

            // TakingWitnesses recorded the theft in Knowledge for escort-1 only; ChaosNoticing set escort-1 after the player.
            Assert.NotEmpty(TheftDeedsOf(world, "escort-1"));
            Assert.Empty(TheftDeedsOf(world, "bram"));
            Assert.True(world.NoticingRules.IsHostile("escort-1"));
            Assert.Equal(ChaosNoticing.ChasedRefusal, world.NoticingRules.PursuedBy());

            // Advance to just after Maren's short receipt arrives and Bram decides (BEFORE the empty wagon gets home!):
            // Maren's receipt alone says 6 are missing and NEVER gives Bram the thief!
            double decidesAt = world.Reports.DecidesAt!.Value;
            world.Rest(decidesAt - world.Clock.Now + 30);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(8ul, world.Convoy.InGranary);
            Assert.False(world.Convoy.IsWagonHome);
            Assert.Single(world.Reports.Orders);
            Assert.Contains("no culprit", world.Reports.FirstOrder!.Why);
            Assert.Empty(TheftDeedsOf(world, "bram"));
            string bramBeforeReturn = world.Reports.SpeakAsFactor("bram", world.Clock.Now);
            Assert.DoesNotContain("steal from the grain wagon", bramBeforeReturn);

            // Advance until the surviving escort returns home to Northbank with the empty wagon
            // (before the 60 s replacement loading delay dispatches Convoy #2):
            // NOW the witness tells Bram via TakingWitnesses.TellOn -> Knowledge.Hears!
            double oneWay = world.Convoy.OutboundTravelSeconds;
            double returnTarget = 12 * 3600 + 2 * oneWay + 15;
            if (returnTarget > world.Clock.Now) world.Rest(returnTarget - world.Clock.Now);
            Assert.True(world.Convoy.IsWagonHome);

            List<Learned> bramDeeds = TheftDeedsOf(world, "bram");
            Assert.Equal(6, bramDeeds.Count);
            Assert.All(bramDeeds, d =>
            {
                Assert.Equal("escort-1", d.From);
                Assert.Equal(How.Told, d.How);
                Assert.Equal("player", d.Account.By);
            });

            string bramAfterReturn = world.Reports.SpeakAsFactor("bram", world.Clock.Now);
            Assert.Contains("Guild Escort came back and told me", bramAfterReturn);
            Assert.Contains("saw you steal from the grain wagon", bramAfterReturn);

            string trace = game.FollowNews();
            Assert.Contains("Guild Escort", trace);
            Assert.Contains("Factor Bram", trace);
            Assert.Contains("stole from Northbank's grain wagon", trace);

            // No new punishment: player remains alive and unharmed.
            Assert.Equal(Fate.Alive, world.Ledger.FateOf(world.Player));
            Assert.Equal(world.PlayerMaxHealth, world.PlayerHealth);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Closed_west_gate_blocks_witness_sight_and_opening_it_restores_witnessing()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Shut Redgate's West Gate and advance until the convoy arrives and halts right outside the shut gate.
            world.Convoy.SetGate(shut: true);
            for (int i = 0; i < 40; i++) game.Step(Still, 1f / 60f);
            Assert.True(world.Convoy.GateOpenFraction < 0.05f);

            double oneWay = world.Convoy.OutboundTravelSeconds;
            world.Rest(oneWay + 60);
            Assert.False(world.Convoy.Delivered);
            Assert.True(world.Convoy.Way is { InPlay: true });
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            // Place the player right beside the wagon on the WEST (outside) of the shut gate leaf,
            // and place escort-1 on the EAST (inside) of the shut gate leaf looking straight west through the gate!
            Vector3 gateWestWorld = world.Layout.RedgateOrigin + world.Layout.RotateRedgateLocal(new Vector3(ChaosMap.WestGateX - 1.5f, 0f, 0f));
            Vector3 gateEastWorld = world.Layout.RedgateOrigin + world.Layout.RotateRedgateLocal(new Vector3(ChaosMap.WestGateX + 1.5f, 0f, 0f));
            Vector3 gateWestScene = world.Roster.InScene(ChaosMap.Valley, gateWestWorld);
            Vector3 gateEastScene = world.Roster.InScene(ChaosMap.Valley, gateEastWorld);

            // Stand beside the halted wagon outside the shut gate (move wagon right outside West Gate if needed).
            world.Things.Move(ChaosMap.GrainWagonId, new Spot(ChaosMap.Valley, gateWestWorld + world.Layout.RotateRedgateLocal(new Vector3(-0.8f, 0f, 0f))));
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out wagon));

            game.Player.Place(gateWestScene, 0f, onFloor: true);
            game.Player.LookAt(wagon.Placed.Bounds.Middle);
            game.Step(Still, 1f / 60f);

            // Place escort-1 inside the shut gate staring straight at the player (3 m away, well inside 14 m SightRange),
            // and turn carter + Redgate garrison away so only escort-1 faces the theft across the gate.
            float towardPlayerYaw = Facing.Yaw((game.Player.Feet - gateEastScene) with { Y = 0f });
            world.Roster.Walk(world.Convoy.Escort, gateEastScene, towardPlayerYaw);
            TurnAwayFrom(world, world.Convoy.Carter, game.Player.Feet);
            foreach (ActorId other in world.Roster.Awake)
                if (other != world.Player && other != world.Convoy.Escort)
                    TurnAwayFrom(world, other, game.Player.Feet);

            // Confirm the shut West Gate leaf actually blocks sight between escort-1 and player.
            Vector3 escortEyes = gateEastScene + Vector3.UnitY * 1.6f;
            Assert.True(world.Walk.Barriers.Stops(Reaching.Look, escortEyes, game.Player.Eyes),
                "Expected closed West Gate ClosesWay barrier to block line of sight.");

            // 1. Steal 1 sack while West Gate is SHUT -> blocked sight -> ZERO witness, NO hostility, NO shout!
            Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(1ul, world.PlayerGrain);
            Assert.Empty(TheftDeedsOf(world, "escort-1"));
            Assert.False(world.NoticingRules.IsHostile("escort-1"));
            Assert.DoesNotContain("Guild Escort:", world.LastNotice);

            // 2. Open West Gate -> keep escort-1 and player at the exact same spots -> steal 1 sack -> WITNESSED!
            world.Convoy.SetGate(shut: false);
            for (int i = 0; i < 40; i++) game.Step(Still, 1f / 60f);
            Assert.True(world.Convoy.GateOpenFraction > 0.95f);

            // Re-pin positions after gate swing so geometry is identical except the open doorway.
            world.Things.Move(ChaosMap.GrainWagonId, new Spot(ChaosMap.Valley, gateWestWorld + world.Layout.RotateRedgateLocal(new Vector3(-0.8f, 0f, 0f))));
            game.Player.Place(gateWestScene, 0f, onFloor: true);
            world.Roster.Walk(world.Convoy.Escort, gateEastScene, towardPlayerYaw);
            Assert.False(world.Walk.Barriers.Stops(Reaching.Look, escortEyes, game.Player.Eyes),
                "Expected open West Gate to restore line of sight.");

            Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(2ul, world.PlayerGrain);
            Assert.NotEmpty(TheftDeedsOf(world, "escort-1"));
            Assert.True(world.NoticingRules.IsHostile("escort-1"));
            Assert.Contains("Guild Escort:", world.LastNotice);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Full_pack_partial_fit_and_interrupted_taking_never_create_delivery_discrepancy()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Full pack + interrupted taking (UsedHow.BrokeOff): 0 sacks lost, all 14 delivered cleanly to Redgate!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            FaceToward(world, world.Convoy.Escort, game.Player.Feet, withinMetres: 4.0f);
            TurnAwayFrom(world, world.Convoy.Carter, game.Player.Feet);
            TurnAwayFrom(world, world.People.Bram, game.Player.Feet);

            // Fill player's pack to exact capacity (60/60 wt).
            Assert.True(world.TryGetPlayerPack(out HoldsThings? pack));
            ulong freeWt = ChaosGoods.PlayerCapacity - world.Goods.TotalWeight(pack!.Container);
            using (var edit = world.Goods.Containers.Edit())
            {
                edit.Add(pack.Container, ChaosGoods.Grain.Id, freeWt, WhenFull.MoveWhatFits);
                Assert.True(edit.Publish());
            }
            Assert.Equal(ChaosGoods.PlayerCapacity, world.Goods.TotalWeight(pack.Container));
            ulong grainBefore = world.PlayerGrain;

            // Attempting to take with a full pack fails cleanly with zero wagon loss and zero theft deed.
            Assert.NotNull(world.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(0ul, world.Convoy.TakeFromWagon(world.Player, 6));
            Assert.Equal(grainBefore, world.PlayerGrain);
            Assert.Equal(14ul, world.Convoy.OnWagon);
            Assert.Empty(TheftDeedsOf(world, "escort-1"));
            Assert.False(world.NoticingRules.IsHostile("escort-1"));

            // Free 6 weight and exercise a timed taking that breaks off mid-way (UsedHow.BrokeOff):
            // witness records "reached for" / "fumbled at", NOT "stole", 0 sacks move, 14 arrive at Redgate!
            using (var edit = world.Goods.Containers.Edit())
            {
                edit.Use(pack.Container, ChaosGoods.Grain.Id, 6);
                Assert.True(edit.Publish());
            }
            world.WagonTakeDuration = 0.5f;
            Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            for (int i = 0; i < 6; i++) game.Step(Still, 1f / 60f); // 0.1 s < 0.5 s

            // Walk away to break off the underway use before completion.
            game.Player.Place(game.Player.Feet + new Vector3(6f, 0f, 0f), 0f, onFloor: true);
            for (int i = 0; i < 6; i++) game.Step(Still, 1f / 60f);
            world.WagonTakeDuration = 0f;

            Assert.Equal(14ul, world.Convoy.OnWagon);
            Assert.Empty(TheftDeedsOf(world, "escort-1"));
            Assert.False(world.NoticingRules.IsHostile("escort-1"));
            Assert.Contains(world.Reports.Knowledge.Of("escort-1", world.Clock.Now),
                l => l.Account.What.EndsWith(":fumbled at", StringComparison.Ordinal));

            // Advance through delivery: all 14 sacks arrive intact with zero discrepancy!
            world.Rest(world.Convoy.OutboundTravelSeconds + 60);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(14ul, world.Convoy.InGranary);
            Assert.Empty(world.Warned);
        });

        // 2. Partial fit (room for only 3 sacks): TakeFromWagon(6) moves exactly 3, leaving 11 delivered to Redgate.
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            Assert.True(world.TryGetPlayerPack(out HoldsThings? pack));
            ulong fillToLeaveThree = ChaosGoods.PlayerCapacity - world.Goods.TotalWeight(pack!.Container) - 3;
            using (var edit = world.Goods.Containers.Edit())
            {
                edit.Add(pack.Container, ChaosGoods.Grain.Id, fillToLeaveThree, WhenFull.MoveWhatFits);
                Assert.True(edit.Publish());
            }

            Assert.Equal(3ul, world.Convoy.TakeFromWagon(world.Player, 6));
            Assert.Equal(11ul, world.Convoy.OnWagon);
            Assert.Equal(ChaosGoods.PlayerCapacity, world.Goods.TotalWeight(pack.Container));

            world.Rest(world.Convoy.OutboundTravelSeconds + 60);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(11ul, world.Convoy.InGranary);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Dead_witness_never_tells_bram_and_save_between_taking_and_delivery_preserves_witness_tell()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // 1. Dead witness: escort-1 sees the theft, dies before getting home -> Bram gets short receipt with no culprit!
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            FaceToward(world, world.Convoy.Escort, game.Player.Feet, withinMetres: 4.0f);
            TurnAwayFrom(world, world.Convoy.Carter, game.Player.Feet);
            TurnAwayFrom(world, world.People.Bram, game.Player.Feet);

            for (int i = 0; i < 6; i++) Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            Assert.NotEmpty(TheftDeedsOf(world, "escort-1"));
            Assert.Empty(TheftDeedsOf(world, "carter"));
            Assert.Empty(TheftDeedsOf(world, "bram"));

            // Escort dies before reaching Northbank.
            world.Harm.Hurt(world.Convoy.Escort, new Blow(100.0, "test", null));
            Assert.Equal(Fate.Dead, world.Ledger.FateOf(world.Convoy.Escort));
            game.Step(Still, 1f / 60f);

            // Carter still delivers the remaining 8 sacks and brings the empty wagon back to Northbank,
            // knowing nothing of who took the missing 6 sacks.
            double oneWay = world.Convoy.OutboundTravelSeconds;
            double homeAt = 12 * 3600 + 2 * oneWay + 15;
            world.Rest(homeAt - world.Clock.Now);
            Assert.True(world.Convoy.Delivered);
            Assert.Equal(8ul, world.Convoy.InGranary);
            Assert.True(world.Convoy.IsWagonHome);
            Assert.Empty(TheftDeedsOf(world, "bram"));
            string bramSpeaks = world.Reports.SpeakAsFactor("bram", world.Clock.Now);
            Assert.Contains("no culprit named", bramSpeaks);
            Assert.DoesNotContain("steal from the grain wagon", bramSpeaks);
            Assert.Empty(world.Warned);
        });

        // 2. Save between witnessed taking and delivery: witness memory survives reload and tells Bram once on return!
        using InMemorySaveStore store = new();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine, saveStore: store);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            FaceToward(world, world.Convoy.Escort, game.Player.Feet, withinMetres: 4.0f);
            TurnAwayFrom(world, world.Convoy.Carter, game.Player.Feet);
            TurnAwayFrom(world, world.People.Bram, game.Player.Feet);

            for (int i = 0; i < 6; i++) Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(6ul, world.PlayerGrain);
            Assert.Equal(8ul, world.Convoy.OnWagon);
            Assert.NotEmpty(TheftDeedsOf(world, "escort-1"));
            Assert.Empty(TheftDeedsOf(world, "bram"));

            game.Shutdown();
        });

        ChaosProduct resumed = host.Call(engine => ChaosProduct.ResumeFromStore(engine, store));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld world = resumed.World;
                Assert.Equal(6ul, world.PlayerGrain);
                Assert.Equal(8ul, world.Convoy.OnWagon);
                Assert.NotEmpty(TheftDeedsOf(world, "escort-1"));
                Assert.Empty(TheftDeedsOf(world, "bram"));

                // Advance through Redgate delivery (8 arrive) and return home to Northbank (before replacement dispatch).
                double oneWay = world.Convoy.OutboundTravelSeconds;
                double homeAt = 12 * 3600 + 2 * oneWay + 15;
                world.Rest(homeAt - world.Clock.Now);
                Assert.True(world.Convoy.Delivered);
                Assert.Equal(8ul, world.Convoy.InGranary);
                Assert.True(world.Convoy.IsWagonHome);

                List<Learned> toldDeeds = TheftDeedsOf(world, "bram");
                Assert.Equal(6, toldDeeds.Count);
                Assert.All(toldDeeds, d =>
                {
                    Assert.Equal("escort-1", d.From);
                    Assert.Equal(How.Told, d.How);
                    Assert.Equal("player", d.Account.By);
                });
                Assert.Contains("Guild Escort came back and told me", world.Reports.SpeakAsFactor("bram", world.Clock.Now));
                Assert.Empty(world.Warned);
            });
        }
        finally
        {
            host.Call(_ => resumed.Dispose());
        }
    }

    [Fact]
    public void Carter_only_witness_records_deed_and_tells_bram_without_chasing_or_refusing_travel()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60f);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));

            PlacePlayerBesideWagon(game, wagon);
            TurnAwayFrom(world, world.Convoy.Escort, game.Player.Feet);
            TurnAwayFrom(world, world.People.Bram, game.Player.Feet);
            FaceToward(world, world.Convoy.Carter, game.Player.Feet, withinMetres: 4.0f);

            // Steal 1 sack while ONLY the carter (driver, index 0) is watching.
            Assert.Null(world.UseThing(ChaosMap.GrainWagonId));
            Assert.Equal(1ul, world.PlayerGrain);
            Assert.DoesNotContain("Guild Escort:", world.LastNotice);

            // Remain in the carter's view while stepping so Notices.Step runs repeatedly.
            for (int i = 0; i < 60; i++) game.Step(Still, 1f / 60f);

            // The carter keeps his witnessed theft deed, but neither carter nor escort enters the chase or locks travel.
            Assert.NotEmpty(TheftDeedsOf(world, "carter"));
            Assert.Empty(TheftDeedsOf(world, "escort-1"));
            Assert.False(world.NoticingRules.IsHostile("carter"));
            Assert.False(world.NoticingRules.IsHostile("escort-1"));
            Assert.Null(world.NoticingRules.PursuedBy());
            Assert.Null(world.SignpostTravelRefusal());

            // Once the convoy returns home to Northbank, the carter still tells Bram, and travel stays open.
            double oneWay = world.Convoy.OutboundTravelSeconds;
            double homeAt = 12 * 3600 + 2 * oneWay + 15;
            world.Rest(homeAt - world.Clock.Now);
            Assert.True(world.Convoy.IsWagonHome);

            List<Learned> bramDeeds = TheftDeedsOf(world, "bram");
            Assert.Single(bramDeeds);
            Assert.Equal("carter", bramDeeds[0].From);
            Assert.Equal(How.Told, bramDeeds[0].How);
            Assert.Contains("Tomas the Carter came back and told me", world.Reports.SpeakAsFactor("bram", world.Clock.Now));
            Assert.False(world.NoticingRules.IsHostile("bram"));
            Assert.Null(world.NoticingRules.PursuedBy());
            Assert.Null(world.SignpostTravelRefusal());
            Assert.Empty(world.Warned);
        });
    }

    private static void PlacePlayerBesideWagon(ChaosProduct game, Usable wagon)
    {
        Vector3 ahead = Facing.Forward(wagon.Placed.Turn);
        Vector3 beside = new(-ahead.Z, 0f, ahead.X);
        game.Player.Place(wagon.Placed.At + beside * 1.5f, 0f, onFloor: true);
        game.Player.LookAt(wagon.Placed.Bounds.Middle);
        game.Step(Still, 1f / 60f);
    }

    private static void FaceToward(ChaosWorld world, ActorId who, Vector3 targetFeet, float withinMetres)
    {
        if (world.Roster.PresenceOf(who) != Presence.Awake) return;
        Standing s = world.Roster.StandingOf(who);
        Vector3 diff = (s.Feet - targetFeet) with { Y = 0f };
        Vector3 feet = s.Feet;
        if (diff.Length() > withinMetres || diff.Length() < 1.2f)
        {
            Vector3 dir = diff.LengthSquared() > 1e-4f ? Vector3.Normalize(diff) : Vector3.UnitZ;
            feet = targetFeet + dir * MathF.Min(withinMetres, 3.5f);
        }
        float yaw = Facing.Yaw((targetFeet - feet) with { Y = 0f });
        world.Roster.Walk(who, feet, yaw);
    }

    private static void TurnAwayFrom(ChaosWorld world, ActorId who, Vector3 targetFeet)
    {
        if (world.Roster.PresenceOf(who) != Presence.Awake) return;
        Standing s = world.Roster.StandingOf(who);
        Vector3 away = (s.Feet - targetFeet) with { Y = 0f };
        if (away.LengthSquared() < 1e-4f) away = Vector3.UnitZ;
        world.Roster.Walk(who, s.Feet, Facing.Yaw(away));
    }

    private static List<Learned> TheftDeedsOf(ChaosWorld world, string holder) =>
        [.. world.Reports.Knowledge.Of(holder, world.Clock.Now).Where(l => ChaosUniformRules.IsTheftDeed(l.Account))];
}
