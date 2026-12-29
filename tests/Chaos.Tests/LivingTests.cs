using System.Numerics;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Living;

namespace Chaos.Tests;

public sealed class LivingTests
{
    [Fact]
    public void Wounds_gauges_and_modifiers_survive_reload_for_player_and_packless_soldier()
    {
        using var host = EngineTestHost.Create(new EngineTestHostOptions());
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("range");
            var world = game.World;
            var people = new[] { world.Player, world.Range.EastSoldier };
            foreach (var who in people)
            {
                using var visit = world.Roster.Visit(who);
                visit.Actor.Get<StatsComponent>().GetTrack(world.Health).Maximum.BaseValue += 3;
                world.Bodies.Give(who, world.Living.Fortified, strength: 4, lasts: 10, by: world.Player);
                world.Harm.Hurt(who, new Blow(1, "cut"));
                world.Bodies.Change(who, world.Living.Breath, -35);
                Assert.True(world.Living.SpendFocus(who, 85));
                Assert.False(world.Living.SpendFocus(who, 20));
            }
            game.ReloadInPlace();
            world = game.World;
            foreach (var who in people)
            {
                double full = who == world.Player ? 20 : 2;
                Assert.Equal(full + 3 + 4, world.Living.Amount(who, world.Health, maximum: true));
                Assert.Equal(full - 1, world.HealthOf(who));
                Assert.Equal(65, world.BreathOf(who));
                Assert.Equal(15, world.FocusOf(who));
                using var visit = world.Roster.Visit(who);
                var body = visit.Actor.Get<Condition>();
                Assert.True(body.Is(world.Living.Focus.Marks[0]));
                Assert.Equal(world.Player, body.Find("fortified")!.By);
            }
            for (int i = 0; i < 32; i++) game.Step(default, 1f / 32);
            Assert.Equal(85, world.PlayerBreath, 3);
            Assert.Equal(15, world.FocusOf(world.Player), 4);
            world.Rest(2);
            foreach (var who in people)
            {
                Assert.Equal(100, world.BreathOf(who));
                Assert.Equal(20, world.FocusOf(who), 4);
            }
            world.Rest(7);
            Assert.Equal(23, world.PlayerMaxHealth);
            Assert.Equal(19, world.PlayerHealth);
            Assert.Equal(1, world.HealthOf(world.Range.EastSoldier));
            foreach (var who in people)
            {
                using var visit = world.Roster.Visit(who);
                Assert.False(visit.Actor.Get<Condition>().Is(world.Living.Focus.Marks[0]));
            }
        });
    }

    [Fact]
    public void Overlapping_zones_keep_their_owner_and_beat_through_save_and_release_on_exit()
    {
        using var host = EngineTestHost.Create(new EngineTestHostOptions());
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            game.GoTo("range");
            var w = game.World;
            var npc = w.Range.CloseSoldier;
            var spot = w.PlayerSpot;
            double startTime = w.Clock.Now;
            var floor = spot.Feet;
            w.Zones.Lay(w.Living.Scorch, spot.Place, floor, 3, by: w.Player);
            w.Zones.Lay(w.Living.Scorch, spot.Place, floor, 6, by: w.Player);
            w.Zones.Step();
            Assert.NotNull(w.Zones.Shunned(npc, game.Player.Feet));
            Assert.Null(w.Zones.Shunned(npc, game.Player.Feet + Vector3.UnitY * 3));
            w.Rest(1.5);
            Assert.Equal(19.5, w.PlayerHealth);
            Assert.Equal(1.5, w.HealthOf(npc));
            game.ReloadInPlace();
            w = game.World;
            Assert.Equal(2, w.Zones.All.Length);
            Assert.Equal(w.Player, w.Zones.All[0].By);
            Assert.Equal(19.5, w.PlayerHealth);
            w.Rest(.5);
            Assert.Equal(19, w.PlayerHealth);
            Assert.Equal(1, w.HealthOf(npc));
            var start = game.Player.Feet;
            game.Player.Place(start + Vector3.UnitZ * 4, 0);
            game.Step(default, 1f / 60);
            Assert.Null(w.Zones.Since(w.Player, w.Living.Scorch));
            game.Player.Place(start, 0);
            game.Step(default, 1f / 60);
            w.Rest(.5);
            Assert.Equal(19, w.PlayerHealth);
            w.Rest(4);
            Assert.True(w.Zones.All.IsEmpty);
            Assert.Equal(17, w.PlayerHealth);
            Assert.Equal(Fate.Down, w.Ledger.FateOf(npc));
            Assert.Equal(0, w.HealthOf(npc));
            Assert.Equal(startTime + 4, w.Ledger.FateSince(npc), 3);
            w.Harm.Heal(npc, .5, "helped-up");
            Assert.Equal(Fate.Alive, w.Ledger.FateOf(npc));
            var debug = game.LivingDebug;
            var page = new MenuDebugModule(() => [debug.Page()]).Data("living");
            Assert.True(page.Succeeded);
            Assert.Contains($"living.try {npc.Value} bleed", page.Message);
            Assert.Contains("living.zone refuge", page.Message);
            debug.Zone("refuge");
            w.Rest(1);
            Assert.Equal(17.5, w.PlayerHealth);
            Assert.Equal(1, w.HealthOf(npc));
            debug.Zone("clear");
            Assert.True(w.Zones.All.IsEmpty);
            Assert.Null(w.ApplyBandage(w.Player, 1));
            Assert.Equal(w.PlayerMaxHealth, w.PlayerHealth);
            debug.Try("player", "bleed");
            Assert.True(w.Living.NeedsBandage(w.Player));
            Assert.Null(w.ApplyBandage(w.Player, 1)); // A fresh cut can be dressed before the first loss.
            w.Rest(6);
            Assert.Equal(w.PlayerMaxHealth, w.PlayerHealth);
            Assert.False(w.Living.NeedsBandage(w.Player));
        });
    }

    [Fact]
    public void Timed_wounds_keep_the_actual_fate_time_over_a_reload_while_away()
    {
        using var host = EngineTestHost.Create(new EngineTestHostOptions());
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            var w = game.World;
            var captain = w.People.Mercer;
            var merchant = w.People.Maren;
            double start = w.Clock.Now;
            w.Ledger.Protect(merchant, false);
            foreach (var who in new[] { captain, merchant, w.Player })
            {
                w.Bodies.Give(who, w.Living.Bleeding, .5, lasts: 5, by: w.Player);
                w.Bodies.Change(who, w.Living.Breath, -80);
                Assert.True(w.Living.SpendFocus(who, 90));
            }
            game.GoTo("northbank");
            Assert.Equal(Presence.Away, w.Roster.PresenceOf(captain));
            w.Rest(1.5);
            game.ReloadInPlace();
            w = game.World;
            w.Rest(4.5);
            Assert.Equal(17.5, w.PlayerHealth);
            Assert.Equal(30, w.FocusOf(w.Player), 4);
            Assert.Equal(Fate.Down, w.Ledger.FateOf(captain)); // The handover cannot depend on someone visiting them.
            Assert.Equal(Fate.Dead, w.Ledger.FateOf(merchant));
            Assert.Equal(0, w.HealthOf(captain));
            Assert.Equal(0, w.HealthOf(merchant));
            Assert.Equal(start + 4, w.Ledger.FateSince(captain), 4);
            Assert.Equal(start + 4, w.Ledger.FateSince(merchant), 4);
            game.GoTo("redgate");
            Assert.Equal(Fate.Down, w.Ledger.FateOf(captain));
            Assert.Equal(0, w.HealthOf(captain));
            Assert.Equal(100, w.BreathOf(captain));
            Assert.Equal(20, w.FocusOf(captain), 4);
        });
    }

    [Fact]
    public void Leaving_by_signpost_ends_contact_but_carries_a_wound_along()
    {
        using var host = EngineTestHost.Create();
        using var game = host.Call(engine => new ChaosProduct(engine));
        host.Call(_ =>
        {
            var world = game.World;
            var post = world.Layout.NorthbankPost.At;
            world.Zones.Lay(world.Living.Scorch, post.Place, post.Feet, 120);
            world.Bodies.Give(world.Player, world.Living.Bleeding, .25, lasts: 4);
        });
        TestCrossings.CrossToNorthbank(host, game);
        host.Call(_ =>
        {
            Assert.Equal(19, game.World.PlayerHealth);
            Assert.Equal(Fate.Alive, game.World.Ledger.FateOf(game.World.Player));
        });
    }

    [Fact]
    public void A_distant_wound_changes_the_factor_once_whether_waiting_in_pieces_or_saving()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            for (int run = 0; run < 3; run++)
            {
                using var game = new ChaosProduct(engine);
                var w = game.World;
                var who = w.People.Bram;
                Assert.Equal(Presence.Away, w.Roster.PresenceOf(who));
                double start = w.Clock.Now;
                w.Bodies.Give(who, w.Living.Bleeding, .5, lasts: 6);
                Assert.True(w.Living.SpendFocus(who, 90));
                if (run == 1)
                    for (int i = 0; i < 20; i++) w.Rest(.25);
                if (run == 2)
                {
                    w.Rest(1.5);
                    game.ReloadInPlace();
                    w = game.World;
                }
                w.Rest(start + 8 * 3600 - w.Clock.Now);
                Assert.Equal(Fate.Down, w.Ledger.FateOf(who));
                Assert.Equal(start + 4, w.Ledger.FateSince(who), 5);
                Assert.Equal("osric", w.People.HolderOriginName(ChaosPeople.NorthbankFactorPost));
                Assert.Equal(20, w.FocusOf(who), 5);
                Assert.Empty(w.Warned);
            }
        });
    }
}
