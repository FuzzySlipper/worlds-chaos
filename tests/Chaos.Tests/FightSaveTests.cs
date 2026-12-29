using System.Numerics;
using Chaos.Range;
using Chaos.Saving;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using static Chaos.World.ChaosSpells;

namespace Chaos.Tests;

public sealed class FightSaveTests
{
    private static readonly FpsInputFrame Still = default;
    private const float StepSeconds = 1f / 60f;

    private static void StepFor(ChaosProduct game, float seconds)
    {
        int steps = Math.Max(1, (int)MathF.Round(seconds / StepSeconds));
        for (int i = 0; i < steps; i++) game.Step(Still, StepSeconds);
    }

    private static void PlaceSoldierAt(ChaosProduct game, ActorId soldier, Vector3 offsetFromPlayer, float yaw = 0f)
    {
        ChaosWorld world = game.World;
        Vector3 targetLocal = game.Player.Feet + offsetFromPlayer;
        Vector3 valleySpot = world.Roster.InPlace(ChaosMap.Valley, targetLocal);
        valleySpot.Y = (float)Chaos.Land.ChaosVoxelPitch.Snap(world.Land.StandHeightAt(valleySpot.X, valleySpot.Z), Chaos.Land.ChaosVoxelPitch.Medium);
        world.Roster.Send(soldier, Whereabouts.At(new Spot(ChaosMap.Valley, valleySpot, yaw)));
        world.Roster.Step(world.Clock.Now);
        Vector3 localSpot = world.Roster.InScene(ChaosMap.Valley, valleySpot);
        world.Roster.Walk(soldier, localSpot, yaw);
    }

    [Fact]
    public void Soldier_lunge_blow_saved_mid_warning_lands_identically_after_reload()
    {
        using EngineTestHost host = EngineTestHost.Create();

        double uninterruptedHealth = 0;
        DoingIs uninterruptedPlayerDoing = DoingIs.Free;
        Vector3 uninterruptedSoldierEnd = default;
        uint uninterruptedCount = 0;

        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
            StepFor(game, 0.05f);

            ActorId he = world.Range.CloseSoldier;
            PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.5f), yaw: MathF.PI);
            Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreThrust, Vector3.UnitZ, at: world.Player));

            StepFor(game, 0.45f);
            DoingIs midState = world.DoingOf(he).Is;
            Assert.True(midState is DoingIs.Warning or DoingIs.Committed, $"Expected mid-blow state, got {midState}.");
            Assert.Equal(20.0, world.PlayerHealth, 0.01);

            StepFor(game, 0.55f);
            uninterruptedHealth = world.PlayerHealth;
            uninterruptedPlayerDoing = world.DoingOf(world.Player).Is;
            uninterruptedSoldierEnd = world.Roster.InPlace(ChaosMap.Valley, world.Roster.StandingOf(he).Feet);
            uninterruptedCount = world.DoingOf(he).State.Count;
            Assert.Empty(world.Warned);
        });

        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            DoingIs savedState;
            using (ChaosProduct game = new(engine, saveStore: sharedStore))
            {
                ChaosWorld world = game.World;
                game.GoTo("range");
                world.Armory.Select("sword");
                game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true);
                StepFor(game, 0.05f);

                ActorId he = world.Range.CloseSoldier;
                PlaceSoldierAt(game, he, new Vector3(0f, 0f, -2.5f), yaw: MathF.PI);
                Assert.True(world.Strikes.Begin(he, SoldierBlowIds.SabreThrust, Vector3.UnitZ, at: world.Player));

                StepFor(game, 0.45f);
                savedState = world.DoingOf(he).Is;
                Assert.True(savedState is DoingIs.Warning or DoingIs.Committed);
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, sharedStore);
            ChaosWorld worldAfter = resumed.World;
            ActorId heAfter = worldAfter.Range.CloseSoldier;
            Assert.Equal(savedState, worldAfter.DoingOf(heAfter).Is);
            Assert.Equal(SoldierBlowIds.SabreThrust, worldAfter.DoingOf(heAfter).Attack?.Name);
            Assert.Empty(worldAfter.Warned);

            StepFor(resumed, 0.55f);
            Vector3 resumedSoldierEnd = worldAfter.Roster.InPlace(ChaosMap.Valley, worldAfter.Roster.StandingOf(heAfter).Feet);
            Vector3 resumedPlayerEnd = worldAfter.Roster.InPlace(ChaosMap.Valley, worldAfter.Roster.StandingOf(worldAfter.Player).Feet);
            Assert.True(Math.Abs(uninterruptedHealth - worldAfter.PlayerHealth) <= 0.01,
                $"Expected health {uninterruptedHealth} (uninterrupted soldier={uninterruptedSoldierEnd}), got {worldAfter.PlayerHealth} (resumed soldier={resumedSoldierEnd}, player={resumedPlayerEnd}, dist={Vector3.Distance(resumedSoldierEnd, resumedPlayerEnd):F2}, heDoing={worldAfter.DoingOf(heAfter).Is} into={worldAfter.DoingOf(heAfter).Into:F3}, lastBlow={worldAfter.Blows.Last?.Summary ?? "none"}).");
            Assert.Equal(uninterruptedPlayerDoing, worldAfter.DoingOf(worldAfter.Player).Is);
            Assert.Equal(uninterruptedCount, worldAfter.DoingOf(heAfter).State.Count);
            Assert.True(Vector3.Distance(uninterruptedSoldierEnd, resumedSoldierEnd) < 0.08f,
                $"Expected soldier lunge end {uninterruptedSoldierEnd}, got {resumedSoldierEnd}.");
            Assert.Empty(worldAfter.Warned);
        });
    }

    [Fact]
    public void Flying_bolt_and_fireball_shots_survive_reload_and_hit_identically()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            ulong savedDeed = 0;
            double focusAfterCast = 0;

            using (ChaosProduct game = new(engine, saveStore: sharedStore))
            {
                ChaosWorld world = game.World;
                game.GoTo("range");
                game.Player.Place(game.Player.Feet, yawDegrees: 90f, onFloor: true);
                StepFor(game, 0.05f);

                ActorId east = world.Range.EastSoldier;
                Vector3 eastTarget = world.Roster.StandingOf(east).Middle;
                game.Player.LookAt(eastTarget);
                Vector3 aim = Vector3.Normalize(eastTarget - game.Player.Eyes);
                Assert.True(world.Spells.Begin(world.Player, Bolt, aim));

                // Step past the 0.5 s warning so the bolt is mid-flight toward EastSoldier (32 m away).
                for (int i = 0; i < 60 && world.Strikes.Shots.IsEmpty; i++)
                    game.Step(Still, StepSeconds);
                Assert.Equal(1, world.Strikes.Shots.Length);
                savedDeed = world.Strikes.Shots[0].Attack.Deed;
                focusAfterCast = world.FocusOf(world.Player);
                Assert.True(savedDeed > 0);
                Assert.Equal(96.0, focusAfterCast, 0.5);
                Assert.Equal(2.0, world.HealthOf(east), 0.01);

                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, sharedStore);
            ChaosWorld worldAfter = resumed.World;
            ActorId eastAfter = worldAfter.Range.EastSoldier;
            Assert.Equal(1, worldAfter.Strikes.Shots.Length);
            Assert.Equal(Bolt, worldAfter.Strikes.Shots[0].Attack.Name);
            Assert.Equal(savedDeed, worldAfter.Strikes.Shots[0].Attack.Deed);
            Assert.Equal(focusAfterCast, worldAfter.FocusOf(worldAfter.Player), 0.5);
            Assert.Empty(worldAfter.Warned);

            // Let the restored bolt finish flying (18 m/s over 32 m takes ~1.8 s) and strike EastSoldier without charging focus twice.
            StepFor(resumed, 2.2f);
            Assert.Empty(worldAfter.Strikes.Shots.ToArray());
            Assert.True(worldAfter.HealthOf(eastAfter) < 2.0,
                $"Expected restored flying bolt to strike EastSoldier, health remained {worldAfter.HealthOf(eastAfter)}.");
            Assert.True(worldAfter.FocusOf(worldAfter.Player) >= focusAfterCast - 0.1,
                "Restored flying bolt must not charge focus a second time.");
            Assert.Empty(worldAfter.Warned);
        });
    }

    [Fact]
    public void Actor_aware_restore_distinguishes_player_and_soldier_sabre_thrust_and_preserves_guard_and_pressure()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;
            game.GoTo("range");
            world.Armory.Select("sword");
            game.Player.Place(game.Player.Feet, yawDegrees: 0f, onFloor: true, crouched: true);
            StepFor(game, 0.05f);

            ActorId close = world.Range.CloseSoldier;
            ActorId east = world.Range.EastSoldier;
            PlaceSoldierAt(game, close, new Vector3(0f, 0f, -1.35f), yaw: MathF.PI);
            PlaceSoldierAt(game, east, new Vector3(0.9f, 0f, -2.6f), yaw: MathF.PI);

            // CloseSoldier raises guard long enough that it is no longer fresh, while EastSoldier lunges with
            // SoldierBlowIds.SabreThrust ("sabre-thrust" WITH Lunge) and Player thrusts with WeaponIds.SabreThrust
            // ("sabre-thrust" WITHOUT Lunge).
            world.DoingOf(close).Guard!.Press();
            StepFor(game, 1.2f);
            game.Player.LookAt(world.Roster.StandingOf(close).Middle);
            game.Step(Still, StepSeconds);

            Assert.True(world.Strikes.Begin(east, SoldierBlowIds.SabreThrust, Vector3.Normalize(game.Player.Feet - world.Roster.StandingOf(east).Feet), at: world.Player));
            Assert.True(world.BeginPlayerAttack(WeaponIds.SabreThrust, game.Player.Forward, game.Player.Eyes));
            StepFor(game, 0.12f);

            Assert.Equal(WeaponIds.SabreThrust, world.DoingOf(world.Player).Attack?.Name);
            Assert.Equal(SoldierBlowIds.SabreThrust, world.DoingOf(east).Attack?.Name);
            Assert.NotNull(world.Strikes.KeepsPressure(world.Player));

            game.ReloadInPlace();
            ChaosWorld after = game.World;
            ActorId closeAfter = after.Range.CloseSoldier;
            ActorId eastAfter = after.Range.EastSoldier;

            Assert.Empty(after.Warned);
            Assert.Equal(WeaponIds.SabreThrust, after.DoingOf(after.Player).Attack?.Name);
            Assert.Equal(SoldierBlowIds.SabreThrust, after.DoingOf(eastAfter).Attack?.Name);
            Assert.True(after.DoingOf(closeAfter).Guard!.IsUp);
            Assert.NotNull(after.Strikes.KeepsPressure(after.Player));

            // Stepping forward lets the player's restored thrust meet CloseSoldier's restored guard (spending soldier breath)
            // and lets EastSoldier's restored lunging thrust finish cleanly.
            StepFor(game, 0.25f);
            Assert.Equal(2.0, after.HealthOf(closeAfter), 0.01);
            Assert.True(after.BreathOf(closeAfter) < 99.5f, "Restored soldier guard should stop the player's thrust and spend breath.");
            Assert.Empty(after.Warned);
        });
    }

    [Fact]
    public void Reload_releases_player_held_channel_warning_ready_spell_and_guard_cleanly()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            game.GoTo("range");
            ChaosWorld world = game.World;

            // 1. Player keeping a Beam channel up: reload calls LetsGo so it ends on the next tick without further focus drain.
            Assert.True(world.Spells.Begin(world.Player, Beam, Vector3.UnitX));
            StepFor(game, 0.70f);
            Assert.Equal(DoingIs.Keeping, world.DoingOf(world.Player).Is);
            double focusBeforeReload = world.FocusOf(world.Player);
            game.ReloadInPlace();
            StepFor(game, 0.05f);
            Assert.Empty(game.World.Strikes.KeptUp.ToArray());
            // Finish Beam's 0.6 s recovery so the player is Free before starting Shield.
            StepFor(game, 0.70f);
            Assert.Equal(DoingIs.Free, game.World.DoingOf(game.World.Player).Is);
            Assert.True(game.World.FocusOf(game.World.Player) >= focusBeforeReload - 0.01);

            // 2. Player starting a Shield channel still in Warning (key held): reload calls Drops so it cancels for free.
            world = game.World;
            double focusBeforeShield = world.FocusOf(world.Player);
            Assert.True(world.Spells.Begin(world.Player, Shield));
            StepFor(game, 0.10f);
            Assert.Equal(DoingIs.Warning, world.DoingOf(world.Player).Is);
            game.ReloadInPlace();
            Assert.Equal(DoingIs.Free, game.World.DoingOf(game.World.Player).Is);
            StepFor(game, 0.40f);
            Assert.Equal(focusBeforeShield, game.World.FocusOf(game.World.Player), 0.5);
            Assert.Empty(game.World.Strikes.KeptUp.ToArray());

            // 3. Player holding sword guard: reload preserves height smoothly while releasing Held so guard lowers instead of sticking.
            world = game.World;
            world.Armory.Select("sword");
            world.SetPlayerGuard(true);
            StepFor(game, 0.30f);
            Assert.True(world.PlayerGuardHeight > 0.8f);
            game.ReloadInPlace();
            Assert.False(game.World.DoingOf(game.World.Player).Guard!.State.Held);
            StepFor(game, 0.50f);
            Assert.Equal(0f, game.World.PlayerGuardHeight, 0.01f);
            Assert.Empty(game.World.Warned);
        });
    }

    [Fact]
    public void Unknown_saved_attack_drops_gracefully_with_warning_and_keeps_player_free()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            ChaosSave roundTripped;
            using (ChaosProduct game = new(engine))
            {
                game.GoTo("range");
                ChaosSave raw = game.World.Save();
                StrikesState bogusStrikes = new(
                    NextDeed: 12,
                    UnderWay:
                    [
                        new UnderWayState(game.World.Player)
                        {
                            Attack = "retired-halberd",
                            Deed = 11,
                            Is = DoingIs.Warning,
                            Times = new BlowTimes(0.4f, 0.05f, 0.3f),
                        },
                    ],
                    Shots: []);
                ChaosSave mutated = raw with { Fight = new FightSave(bogusStrikes) };
                string json = System.Text.Json.JsonSerializer.Serialize(mutated, ChaosSavedGame.JsonOptions);
                roundTripped = ChaosWorld.LoadJson(json);
            }

            using ChaosProduct loaded = new(engine, saved: roundTripped);
            Assert.Equal(DoingIs.Free, loaded.World.DoingOf(loaded.World.Player).Is);
            Assert.Contains(loaded.World.Warned, w => w.Contains("retired-halberd", StringComparison.Ordinal));
            StepFor(loaded, 0.25f);
        });
    }
}
