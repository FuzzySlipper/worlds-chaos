using System.Numerics;
using Chaos.Range;
using Chaos.World;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;
using static Chaos.World.ChaosSpells;

namespace Chaos.Tests;

public class MageTests
{
    private static void Ticks(ChaosWorld w, int count)
    {
        for (int i = 0; i < count; i++) w.Strikes.Step(1f / 60);
    }

    [Fact]
    public void Each_spell_releases_on_its_ring_tick_pays_once_and_player_uses_the_same_catalogue()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var w = game.World;
            game.RangeDebug.StartMage();
            foreach ((string name, int ticks) in new[] { (Bolt, 30), (Fireball, 90), (Beam, 36), (Shield, 18) })
            {
                foreach (ActorId caster in new[] { w.Mage.Who, w.Player })
                {
                    double before = w.FocusOf(caster);
                    Assert.True(w.Spells.Begin(caster, name, Vector3.UnitY), name);
                    Ticks(w, ticks - 1);
                    Assert.Equal(before, w.FocusOf(caster));
                    Assert.Empty(w.Strikes.Shots.ToArray());
                    Assert.Empty(w.Strikes.KeptUp.ToArray());
                    // A 60 Hz sum may fall just short of the decimal wind-up.
                    // The release must occur on the next sample at the latest.
                    Ticks(w, 1);
                    if (w.FocusOf(caster) == before) Ticks(w, 1);
                    var spell = w.Spells[name];
                    Assert.Equal(ticks / 60f, spell.Warning, 5);
                    Assert.Equal(before - spell.Cost, w.FocusOf(caster));
                    if (spell.Every > 0)
                    {
                        Assert.Equal(name, Assert.Single(w.Strikes.KeptUp.ToArray()).With.Name);
                        Ticks(w, (int)(spell.Every * 60));
                        Assert.Equal(before - spell.Cost * 2, w.FocusOf(caster));
                        Assert.True(w.Strikes.LetsGo(caster));
                    }
                    else
                        Assert.Equal(name, Assert.Single(w.Strikes.Shots.ToArray()).Attack.Name);
                    Ticks(w, 220);
                    Assert.Equal(DoingIs.Free, w.DoingOf(caster).Is);
                }
            }
        });
    }

    [Fact]
    public void Stagger_interrupts_the_cast_and_channel_but_flinch_does_not_and_nothing_is_paid_early()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var w = game.World;
            game.RangeDebug.StartMage();
            var id = w.Mage.Who;
            var doing = w.DoingOf(id);
            using var visit = w.Roster.Visit(id);
            var reels = w.ReelsOf(id, visit.Actor);
            Assert.True(w.Spells.Begin(id, Fireball, Vector3.UnitY));
            Ticks(w, 45);
            Assert.False(doing.Takes(HitDoes.Flinch, default, reels));
            Assert.True(doing.IsUnderWay);
            Assert.True(doing.Takes(HitDoes.Stagger, default, reels));
            Ticks(w, 90);
            Assert.Equal(100, w.FocusOf(id));
            Assert.Empty(w.Strikes.Shots.ToArray());
            Assert.True(w.Spells.Begin(id, Beam, Vector3.UnitY));
            Ticks(w, 39);
            Assert.False(doing.Takes(HitDoes.Flinch, default, reels));
            Assert.Equal(DoingIs.Keeping, doing.Is);
            Assert.True(doing.Takes(HitDoes.Stagger, default, reels));
            Ticks(w, 60);
            Assert.Empty(w.Strikes.KeptUp.ToArray());
            Assert.Equal(96, w.FocusOf(id));
            Assert.True(w.Living.SpendFocus(id, 95));
            Assert.False(w.Spells.Begin(id, Fireball, Vector3.UnitY));
        });
    }

    [Fact]
    public void Cover_intercepts_bolt_fireball_and_beam_and_the_burst_hurts_its_own_caster()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var w = game.World;
            game.RangeDebug.StartMage();
            var mage = w.Mage.Who;
            var player = w.Player;
            var start = w.PlayerSceneFeet;
            w.Roster.Walk(player, start + Vector3.UnitX * 20, -MathF.PI / 2);
            w.Roster.Walk(mage, start + Vector3.UnitX * 12, MathF.PI / 2);
            Assert.True(game.RangeDebug.SetWall("east", true).Succeeded);
            Assert.True(w.Spells.Begin(mage, Bolt, Vector3.UnitX));
            Ticks(w, 70);
            Assert.Empty(w.Strikes.Shots.ToArray());
            Assert.Equal(20, w.PlayerHealth);
            Assert.True(w.Spells.Begin(mage, Beam, Vector3.UnitX));
            Ticks(w, 85);
            var channel = Assert.Single(w.Strikes.KeptUp.ToArray());
            Assert.InRange(channel.Far, 3, 4);
            Assert.Null(channel.Who);
            Assert.Equal(20, w.PlayerHealth);
            w.Strikes.LetsGo(mage);
            Ticks(w, 65);
            w.Roster.Walk(mage, start + Vector3.UnitX * 14.65f, MathF.PI / 2);
            Assert.True(w.Spells.Begin(mage, Fireball, Vector3.UnitX));
            Ticks(w, 110);
            Assert.NotNull(w.Bombs.LastDetonation);
            Assert.InRange(w.Bombs.LastDetonation!.Value.LocalPos.X - start.X, 15, 16);
            Assert.Equal(20, w.PlayerHealth);
            Assert.True(w.HealthOf(mage) < w.Mage.Tuning.Health);
            Assert.True(w.Mage.Cuts.Count > 0);
            var removed = w.Mage.Cuts.ToArray();
            game.ReloadInPlace();
            w = game.World;
            Assert.Equal(removed.Length, w.Mage.Cuts.Count);
            game.RangeDebug.ResetRange();
            Assert.All(removed, cell => Assert.False(w.Land.IsVoxelCleared(cell.X, cell.Y, cell.Z)));
        });
    }

    [Fact]
    public void Shield_stops_a_frontal_spell_but_not_a_shot_or_a_spell_from_behind()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            game.RangeDebug.StartMage();
            var w = game.World;
            var mage = w.Mage.Who;
            Assert.True(w.Spells.Begin(mage, Shield));
            Ticks(w, 22);
            Assert.True(w.Spells.Begin(w.Player, Bolt, Vector3.UnitX));
            Ticks(w, 65);
            Assert.Equal(4, w.HealthOf(mage));
            Assert.True(w.Strikes.Begin(w.Player, WeaponIds.Carbine, Vector3.UnitX));
            Ticks(w, 90);
            Assert.True(w.HealthOf(mage) < w.Mage.Tuning.Health);
            Assert.Equal(DoingIs.Keeping, w.DoingOf(mage).Is);
            double left = w.HealthOf(mage);
            w.Roster.Walk(mage, w.Roster.StandingOf(mage).Feet, MathF.PI / 2);
            Assert.True(w.Spells.Begin(w.Player, Bolt, Vector3.UnitX));
            Ticks(w, 65);
            // With the carbine out this is a left-hand bolt.
            Assert.Equal(Hands.Left, w.Casting.Need(Bolt));
            Assert.Equal(left - w.Spells[Bolt].Damage * w.Spells.Book.LeftPower, w.HealthOf(mage), 3);
        });
    }

    [Fact]
    public void Range_menu_restarts_after_a_save_and_keeps_only_one_duel_active()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var debug = game.RangeDebug;
            MenuDebugModule menu = new(() => [debug.BuildRangePage()]);
            var page = menu.Data("range");
            Assert.Contains("range.mage.start", page.Message);
            Assert.Contains("range.mage.set beam", page.Message);
            debug.MageOnly(Fireball);
            debug.StartMage();
            for (int i = 0; i < 74; i++) game.Step(default, 1f / 60);
            Assert.Contains("Warning fireball", debug.MageStatus());
            game.ReloadInPlace();
            var w = game.World;
            Assert.False(w.Mage.Active);
            Assert.Equal(Presence.Away, w.Roster.PresenceOf(w.Mage.Who));
            debug.MageOnly(Beam);
            debug.StartMage();
            for (int i = 0; i < 95; i++) game.Step(default, 1f / 60);
            Assert.Contains("Keeping beam", debug.MageStatus());
            Assert.True(w.PlayerHealth < 20);
            debug.StartDuel();
            Assert.False(w.Mage.Active);
            Assert.True(w.Range.DuelActive);
            debug.MageOnly(Fireball);
            debug.StartMage();
            Assert.False(w.Range.DuelActive);
            for (int i = 0; i < 135; i++) game.Step(default, 1f / 60);
            Assert.Single(w.Strikes.Shots.ToArray());
            debug.ResetRange();
            Ticks(w, 90);
            Assert.Equal(20, w.PlayerHealth);
            Assert.Null(w.Bombs.LastDetonation);
            Assert.Empty(w.Strikes.KeptUp.ToArray());

            // Normal game steps put the caster in the local valley cell, unlike
            // a direct Strikes test in the parent place. The blast still digs.
            debug.StartMage();
            for (int i = 0; i < 175; i++) game.Step(default, 1f / 60);
            Assert.NotNull(w.Bombs.LastDetonation);
            Assert.NotEmpty(w.Mage.Cuts);
            // AtRest also waits for the worker to see the latest weather.
            Assert.Equal(0, game.Country.FireSystem.Ignitions);
            w.Publish(); // Exercise the live blast, including spark transforms, in the Engine snapshot.
            Assert.True(w.PlayerHealth < 20);
            // A player can have fallen into the crater when it is filled.
            Vector3 below = w.PlayerSceneFeet with { Y = w.Range.FiringWorld.Y - .8f };
            game.Player.Place(below, yawDegrees: 90, onFloor: true);
            w.Roster.Walk(w.Player, below, MathF.PI / 2);
            debug.ResetRange();
            Assert.Empty(w.Mage.Cuts);
            Assert.True(game.Player.Feet.Y >= w.Range.FiringWorld.Y - .05f);
            game.Step(default, 1f / 60);
        });
    }

    [Fact]
    public void Channel_runs_out_of_focus_without_an_extra_hit_and_full_beam_staggers_the_last_person()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var w = game.World;
            game.RangeDebug.StartMage();
            var id = w.Mage.Who;
            Assert.True(w.Living.SpendFocus(id, 96));
            Assert.True(w.Spells.Begin(id, Beam, target: w.Player));
            Ticks(w, 64);
            Assert.Equal(0, w.FocusOf(id));
            Assert.Empty(w.Strikes.KeptUp.ToArray());
            Assert.Equal(19.6, w.PlayerHealth, 3);
            Assert.NotEqual(DoingIs.Stagger, w.DoingOf(w.Player).Is);
            Ticks(w, 60);
            w.Bodies.Change(id, w.Living.Focus, 100);
            Assert.True(w.Spells.Begin(id, Beam, target: w.Player));
            Ticks(w, 218);
            Assert.Equal(52, w.FocusOf(id));
            Assert.Equal(14.8, w.PlayerHealth, 3);
            Assert.Equal(DoingIs.Stagger, w.DoingOf(w.Player).Is);
        });
    }

    [Fact]
    public void A_raised_carbine_can_draw_a_shield_and_the_round_passes_through()
    {
        using var host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using var game = new ChaosProduct(engine);
            var w = game.World;
            var debug = game.RangeDebug;
            debug.MageSet("shield", 100);
            debug.StartMage();
            Assert.True(w.BeginPlayerAttack(WeaponIds.Carbine, game.Player.Forward, game.Player.Eyes));
            for (int i = 0; i < 24; i++) game.Step(default, 1f / 60);
            Assert.Equal(Shield, w.DoingOf(w.Mage.Who).Attack?.Name);
            Assert.Equal(DoingIs.Keeping, w.DoingOf(w.Mage.Who).Is);
            Assert.True(w.HealthOf(w.Mage.Who) < w.Mage.Tuning.Health);
            Assert.Equal(96, w.FocusOf(w.Mage.Who));
            for (int i = 0; i < 65; i++) game.Step(default, 1f / 60);
            Assert.Equal(DoingIs.Free, w.DoingOf(w.Mage.Who).Is);
            w.Harm.Hurt(w.Mage.Who, Blow.Everything("test"));
            Assert.Equal(Fate.Down, w.Ledger.FateOf(w.Mage.Who));
            debug.StartMage();
            Assert.Equal(Fate.Alive, w.Ledger.FateOf(w.Mage.Who));
            Assert.Equal(w.Mage.Tuning.Health, w.HealthOf(w.Mage.Who));
        });
    }
}
