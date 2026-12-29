using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Chaos.Range;
using Chaos.Towns;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class MortalityTests
{
    private const double ThreeDays = 3 * ChaosGrainEconomy.DaySeconds;

    private static ActorId Resident(ChaosPeople p, string name) => name switch
    {
        "bram" => p.Bram, "osric" => p.Osric, "mercer" => p.Mercer, "maren" => p.Maren,
        "hale" => p.Hale, "carter" => p.Carter, "escort-1" => p.Escort,
        _ => ActorId.Nobody
    };

    // No local terrain is needed for the rest of the three days. Retain the real
    // Engine, towns, containers, road, clock and ledger for each independent save.
    private static ChaosWorld Distant(IEngineContext engine, ChaosLand land, ChaosSave? saved = null)
    {
        ChaosWorld world = new(engine, new(), saved, land: land);
        world.Convoy.RegisterRedgateThings();
        return world;
    }

    private static void ThreeDaysWithLoss(IEngineContext engine, ChaosWorld w, params ActorId[] lost)
    {
        double now = w.Clock.Now;
        foreach (var who in lost)
        {
            w.Harm.Hurt(who, Blow.Everything("raid"));
            Assert.Equal(Fate.Dead, w.Ledger.FateOf(who));
        }
        w.Rest(1800); // midway through the vacancy
        using var resumed = Distant(engine, w.Land, ChaosWorld.LoadJson(w.SaveJson()));
        resumed.Rest(ThreeDays - 1800);
        Assert.Equal(now + ThreeDays, resumed.Clock.Now, 4);
        Assert.Equal(0, resumed.ReviveDownedTownsfolk());
        foreach (var who in lost)
        {
            Assert.Equal(Fate.Dead, resumed.Ledger.FateOf(who));
            Assert.Equal(now, resumed.Ledger.FateSince(who), 4);
            Assert.NotNull(resumed.Roster.Where(who));
        }
        foreach (string post in ChaosPeople.PostPriority)
        {
            ActorId? filled = resumed.People.Posts.Holder(post);
            if (lost.Length == 1) Assert.NotNull(filled);
            if (lost.Length == 7) Assert.Null(filled);
            if (filled is ActorId holder)
                Assert.Equal(Fate.Alive, resumed.Ledger.FateOf(holder));
            else Assert.Contains("vacant", resumed.People.DescribePosts());
        }
        if (lost.Length == 1 && lost[0] == w.People.Maren)
            Assert.Equal("hale", resumed.People.HolderOriginName(ChaosPeople.RedgateStorekeeperPost));
        var g = resumed.Grain;
        Assert.Equal(g.Tuning.NorthbankStartingStock + g.TotalProduced,
            g.NorthbankStock + resumed.Convoy.OnWagon + resumed.Convoy.InGranary + g.TotalConsumed);
        Assert.Empty(resumed.Warned);
    }

    [Fact]
    public void Every_absent_candidate_and_whole_towns_can_die_before_three_days_and_a_reload()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            var land = ChaosLand.Generate(7);
            foreach (string name in new[] { "bram", "osric", "mercer", "maren", "hale", "carter", "escort-1" })
            {
                using var w = Distant(engine, land);
                ActorId who = Resident(w.People, name);
                Assert.Equal(Presence.Away, w.Roster.PresenceOf(who));
                ThreeDaysWithLoss(engine, w, who);
            }
            using (var w = Distant(engine, land))
                ThreeDaysWithLoss(engine, w, w.People.Mercer, w.People.Maren, w.People.Hale);
            using (var w = Distant(engine, land))
                ThreeDaysWithLoss(engine, w, w.People.Bram, w.People.Osric, w.People.Carter, w.People.Escort);
            using (var w = Distant(engine, land))
                ThreeDaysWithLoss(engine, w, w.People.Mercer, w.People.Maren, w.People.Hale,
                    w.People.Bram, w.People.Osric, w.People.Carter, w.People.Escort);
        });
    }

    [Fact]
    public void Losing_Winter_Porte_while_unloaded_frees_its_seats_without_a_distant_witness()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            var land = ChaosLand.Generate(7);
            using var w = Distant(engine, land);
            var residents = w.Porte.ResidentIds.ToArray();
            foreach (ActorId who in residents)
            {
                Assert.Equal(Presence.Away, w.Roster.PresenceOf(who));
                w.Harm.Hurt(who, Blow.Everything("raid"));
                w.Rest(1);
            }
            using var resumed = Distant(engine, land, ChaosWorld.LoadJson(w.SaveJson()));
            resumed.Rest(ThreeDays);
            foreach (ActorId who in residents)
            {
                Assert.Equal(Fate.Dead, resumed.Ledger.FateOf(who));
                Assert.Null(resumed.Porte.Reasons.Now(who, resumed.Clock.Now)?.Seat);
            }
            Assert.Equal(residents.TakeLast(w.Living.Tuning.BodiesToKeep), residents.Where(who => resumed.Roster.Where(who) != null));
            Assert.DoesNotContain(resumed.Reports.Knowledge.Of("player", resumed.Clock.Now), news => news.Account.What == ChaosReports.Died);
            Assert.Empty(resumed.Warned);
        });
    }

    [Theory]
    [InlineData("bram")]
    [InlineData("osric")]
    [InlineData("mercer")]
    [InlineData("maren")]
    [InlineData("hale")]
    [InlineData("carter")]
    [InlineData("escort-1")]
    public void Each_present_candidate_can_die_before_three_days_and_a_reload(string name)
    {
        using var host = EngineTestHost.Create();
        var game = host.Call(engine => new ChaosProduct(engine));
        try
        {
            if (name == "hale")
            {
                host.Call(_ =>
                {
                    var w = game.World;
                    var door = w.Layout.WatchhouseDoor;
                    Vector3 feet = w.Roster.InScene(ChaosMap.Redgate, door.At.Feet + Facing.Forward(door.At.Yaw) * 1.2f);
                    game.Player.Place(feet, yawDegrees: 0, onFloor: true);
                    game.Step(default, 1f / 60);
                    Assert.Null(w.UseThing(door.Id));
                });
                TestCrossings.WaitForCrossing(host, game);
            }
            host.Call(engine =>
            {
                var w = game.World;
                if (name is "bram" or "osric") game.GoTo("northbank");
                if (name is "carter" or "escort-1") w.Rest(w.Convoy.OutboundTravelSeconds - 10);
                game.Step(default, 1f / 60);
                ActorId who = Resident(w.People, name);
                Assert.Equal(Presence.Awake, w.Roster.PresenceOf(who));
                ThreeDaysWithLoss(engine, w, who);
            });
        }
        finally { host.Call(_ => game.Dispose()); }
    }

    [Fact]
    public void Player_survives_lethal_blow_shot_burning_bleeding_scorch_and_blast()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.GoTo("range");
            var w = game.World;
            var soldier = w.Range.CloseSoldier;
            Assert.True(w.Harm.Protects(soldier));
            void DownThenRecover()
            {
                Assert.Equal(Fate.Down, w.Ledger.FateOf(w.Player));
                Assert.Equal(0, w.PlayerHealth);
                w.Harm.Heal(w.Player, .25, "helped-up");
                Assert.Equal(Fate.Alive, w.Ledger.FateOf(w.Player));
            }

            // Face the attacker first so the lunge starts in view.
            game.Player.Place(game.Player.Feet, yawDegrees: 0, onFloor: true);
            for (int i = 0; i < 4; i++) game.Step(default, 1f / 60);
            w.Harm.Hurt(w.Player, new Blow(w.PlayerMaxHealth - .25, "wound"));
            foreach (string deed in new[] { SoldierBlowIds.SabreFromRight, WeaponIds.Carbine })
            {
                Vector3 feet = game.Player.Feet + (deed == WeaponIds.Carbine ? Vector3.UnitX : -Vector3.UnitZ) * 2.4f;
                (double x, _, double z) = game.Country.WorldFromLocal(feet);
                feet.Y = (float)ChaosVoxelPitch.Snap(w.Land.StandHeightAt(x, z), ChaosVoxelPitch.Medium);
                w.Roster.Walk(soldier, feet, Facing.Yaw(game.Player.Feet - feet));
                // Aim the ball through the player without assigning an AI target.
                // The deliberate miss rules for an opening duel shot would steer it away.
                if (deed == WeaponIds.Carbine)
                {
                    var attacker = w.Roster.StandingOf(soldier);
                    var attack = w.Weapons.Get(deed).ToAttack();
                    var muzzle = feet + Vector3.UnitY * (attacker.Body.Height * attack.Starts);
                    Vector3 aim = w.Roster.StandingOf(w.Player).Middle - muzzle;
                    Assert.True(w.Strikes.Begin(soldier, deed, Vector3.Normalize(aim)));
                }
                else Assert.True(w.Strikes.Begin(soldier, deed, at: w.Player));
                for (int i = 0; i < 150; i++) game.Step(default, 1f / 60);
                Assert.True(w.PlayerHealth == 0, $"{deed} missed, player still at {w.PlayerHealth} HP");
                DownThenRecover();
            }
            foreach (var kind in new[] { w.Living.Burning, w.Living.Bleeding })
            {
                w.Bodies.Give(w.Player, kind, 1, lasts: 3);
                w.Rest(1);
                DownThenRecover();
            }
            var spot = w.PlayerSpot;
            w.Zones.Lay(w.Living.Scorch, spot.Place, spot.Feet, 1);
            w.Zones.Step();
            w.Rest(1);
            DownThenRecover();
            var at = w.Atlas.In(ChaosMap.Valley, w.PlayerSpot).Feet + Vector3.UnitY;
            w.Blasts.GoesOff(new Burst(w.Weapons.Get(WeaponIds.BombThrow).ToCharge(), ChaosMap.Valley, at, soldier));
            DownThenRecover();
        });
    }

    [Fact]
    public void Only_witnesses_know_until_told_and_a_body_keeps_its_pack_after_a_reload()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var w = game.World;
            ActorId victim = w.People.Mercer, witness = w.People.Maren;
            var feet = w.PlayerSceneFeet;
            w.Roster.Walk(victim, feet + Vector3.UnitZ * 2, 0);
            w.Roster.Walk(witness, feet + Vector3.UnitZ * 3.5f, 0);
            w.Look(new Gaze(feet + Vector3.UnitY * 1.5f, -Vector3.UnitZ));
            using (var visit = w.Roster.Visit(victim))
            {
                var pack = w.Goods.Pack(visit.Actor.Entity, null);
                visit.Actor.Give(new HoldsThings(w.Contents, pack, victim));
                using var edit = w.Goods.Containers.Edit();
                edit.Add(pack, ChaosGoods.Hardtack.Id, 2, WhenFull.RefuseAll);
                edit.Publish();
            }
            var at = w.Roster.Where(victim);
            w.Harm.Hurt(victim, Blow.Everything("raid"));
            Assert.Equal(at, w.Roster.Where(victim));
            game.ReloadInPlace();
            w = game.World;
            var reports = w.Reports;
            double now = w.Clock.Now;
            Assert.Null(reports.Knowledge.GoesBy("bram", "death-mercer", now).Goes);
            Assert.Null(reports.Knowledge.GoesBy("player", "death-mercer", now).Goes);
            Assert.Equal(How.Saw, reports.Knowledge.GoesBy("maren", "death-mercer", now).Goes?.How);
            Assert.Contains("Captain Mercer", reports.TellPlayer("maren", now, "Hello."));
            Assert.Equal(How.Told, reports.Knowledge.GoesBy("player", "death-mercer", now).Goes?.How);
            Assert.Equal("Hello.", reports.TellPlayer("maren", now, "Hello."));
            Assert.Equal(Fate.Dead, w.Ledger.FateOf(victim));
            Assert.Equal(at, w.Roster.Where(victim));
            using var body = w.Roster.Visit(victim);
            var held = Contents.PackOf(body.Actor);
            Assert.NotNull(held);
            Assert.Equal(2ul, w.Goods.Count(held.Container, ChaosGoods.Hardtack));
        });
    }

    [Fact]
    public void Winter_Porte_can_lose_every_resident_and_retains_only_the_latest_bodies()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.GoTo("porte-quay");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            var w = game.World;
            w.Porte.WakeNow(game.Country, game.Player.Feet);
            var residents = ChaosPorteDay.Residents.Select(spec =>
                w.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, spec.OriginName))).ToArray();
            foreach (var who in residents)
            {
                w.Harm.Hurt(who, Blow.Everything("raid"));
                w.Rest(1);
                Assert.Null(w.Porte.Reasons.Now(who, w.Clock.Now)?.Seat);
            }
            game.GoTo("redgate");
            w.Rest(86400);
            game.ReloadInPlace();
            w = game.World;
            w.Rest(2 * 86400);
            game.GoTo("porte-quay");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            w.Porte.WakeNow(game.Country, game.Player.Feet);
            Assert.Equal(0, w.ReviveDownedTownsfolk());
            foreach (var who in residents)
            {
                Assert.Equal(Fate.Dead, w.Ledger.FateOf(who));
                Assert.Null(w.Porte.Reasons.Now(who, w.Clock.Now)?.Seat);
            }
            Assert.True(residents.Length > w.Living.Tuning.BodiesToKeep);
            Assert.Equal(residents.TakeLast(w.Living.Tuning.BodiesToKeep), residents.Where(who => w.Roster.Where(who) != null));
            Assert.Empty(w.Warned);
        });
    }
}
