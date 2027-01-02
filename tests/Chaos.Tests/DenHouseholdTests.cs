using System.Numerics;
using Chaos.Dens;
using Chaos.Land;
using Chaos.Player;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class DenHouseholdHostFixture : IDisposable
{
    internal EngineTestHost Host { get; } = CountryWeaponInput.CreateHost();
    public void Dispose() => Host.Dispose();
}

public sealed class DenHouseholdTests(DenHouseholdHostFixture fixture) : IClassFixture<DenHouseholdHostFixture>
{
    [Fact]
    public void Ordinary_traveller_passes_safely_without_warning_or_sortie()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        double t = 12 * 3600.0;
        DenSimulation sim = new(land, t);
        DenHouseholdState hh = sim.Households[0];
        ChaosDen den = hh.Den;

        // Walk past well outside the approach strip (20 m to the side, still inside the 56 m pass radius).
        Vector3 passSpot = den.WorldFromLocal(20.0, 0, -10.0);
        for (int i = 0; i < 10; i++)
        {
            t += 1.0;
            sim.Step(t, travellerWorld: passSpot);
        }
        Assert.Equal(DenAlertState.Calm, hh.State);
        Assert.True(hh.HasLookTarget);
        Assert.Equal(0, hh.WarningsIssued);
        Assert.Equal(0, hh.SortiesQueued);
        Assert.False(hh.LowerPartyInformed);

        // Leave the pass peacefully.
        Vector3 farSpot = den.WorldFromLocal(90.0, 0, -90.0);
        t += 1.0;
        sim.Step(t, travellerWorld: farSpot);
        Assert.Equal(DenAlertState.Calm, hh.State);
        Assert.Equal(1, hh.PassagesAllowed);
        Assert.Equal(0, hh.WarningsIssued);
        Assert.Equal(0, hh.SortiesQueued);
    }

    [Fact]
    public void Warning_is_observable_and_heeding_it_stands_down_without_violence()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        double t = 12 * 3600.0;
        DenSimulation sim = new(land, t);
        DenHouseholdState hh = sim.Households[0];
        ChaosDen den = hh.Den;
        Vector3 approach = den.WorldFromLocal(0.5, 0, -8.0);

        // Brief dip shorter than warning dwell (1.6 s) does NOT trigger a warning.
        sim.Step(t += 0.5, travellerWorld: approach);
        sim.Step(t += 0.5, travellerWorld: approach);
        Assert.Equal(DenAlertState.Calm, hh.State);
        Assert.Equal(0, hh.WarningsIssued);

        // Lingering past dwell (total 1.7 s >= 1.6 s) opens Post 0's amber lining cleanly before lower party is informed.
        sim.Step(t += 1.2, travellerWorld: approach);
        Assert.Equal(DenAlertState.Warning, hh.State);
        Assert.Equal(1, hh.WarningsIssued);
        Assert.False(hh.LowerPartyInformed);

        sim.Step(t += 0.55, travellerWorld: approach);
        Assert.InRange(hh.SignalOpeningAt(0, t), 0.8f, 1.0f);
        Assert.Equal(0f, hh.SignalOpeningAt(1, t));

        // Traveller heeds the warning and retreats past RetreatRadius -> stands down with zero sortie!
        Vector3 retreated = den.WorldFromLocal(0.0, 0, -30.0);
        sim.Step(t += 0.25, travellerWorld: retreated);
        Assert.Equal(DenAlertState.Calm, hh.State);
        Assert.Equal(1, hh.WarningsHeeded);
        Assert.Equal(0, hh.SortiesQueued);
        Assert.False(hh.LowerPartyInformed);
        Assert.Equal(0f, hh.SignalOpeningAt(0, t));
    }

    [Fact]
    public void Unheeded_warning_relays_through_occupied_posts_informs_lower_party_remembers_threat_and_stands_down()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        double t = 12 * 3600.0;
        DenSimulation sim = new(land, t);
        DenHouseholdState hh = sim.Households[0];
        ChaosDen den = hh.Den;
        Vector3 approach = den.WorldFromLocal(0.0, 0, -6.0);

        // Trigger warning at t0.
        sim.Step(t += 0.1, travellerWorld: approach);
        sim.Step(t += 1.7, travellerWorld: approach);
        Assert.Equal(DenAlertState.Warning, hh.State);
        Assert.False(hh.LowerPartyInformed);

        // After 1.38 s relay delay + fan rise, Post 1 answers and informs the lower mouth visually.
        sim.Step(t += 1.50, travellerWorld: approach);
        Assert.True(hh.SignalOpeningAt(1, t) > 0.1f, "Post 1 should open its amber lining after relay delay.");
        sim.Step(t += 0.30, travellerWorld: approach);
        Assert.True(hh.LowerPartyInformed, "Lower party should be informed once answering Post 1 visibly opens.");

        // After another 1.38 s, Post 2 echoes the relay; continuing to ignore warning escalates to SortieReady.
        sim.Step(t += 1.30, travellerWorld: approach);
        Assert.True(hh.SignalOpeningAt(2, t) > 0.1f, "Post 2 should answer Post 1.");
        sim.Step(t += 0.80, travellerWorld: approach);
        Assert.Equal(DenAlertState.SortieReady, hh.State);
        Assert.Equal(1, hh.SortiesQueued);
        Assert.Contains(hh.Members, m => !m.IsWatcher && m.Assignment == DenMemberAssignment.ReadyAtMouth);
        Assert.Contains(hh.Threats, tr => tr.SourceId == "player" && tr.RepeatCount == 1);

        // Threat retreats and stays clear for StandDownSeconds -> den stands down and recalls defenders.
        Vector3 retreated = den.WorldFromLocal(0.0, 0, -35.0);
        for (int i = 0; i < 10; i++)
            sim.Step(t += 1.0, travellerWorld: retreated);
        Assert.Equal(DenAlertState.Calm, hh.State);
        Assert.False(hh.LowerPartyInformed);
        Assert.All(hh.Members.Where(m => !m.IsWatcher), m => Assert.Equal(DenMemberAssignment.InsideChamber, m.Assignment));

        // Returning after 25 s increments repeat threat count and shortens required warning dwell!
        t += 25.0;
        sim.Step(t, travellerWorld: retreated);
        sim.Step(t += 0.1, travellerWorld: approach);
        sim.Step(t += 1.05, travellerWorld: approach); // 1.05 s < 1.6 s normal dwell, >= 0.96 s repeat dwell
        Assert.Equal(DenAlertState.Warning, hh.State);
        Assert.Contains(hh.Threats, tr => tr.SourceId == "player" && tr.RepeatCount >= 2);
    }

    [Fact]
    public void Missing_or_obstructed_post_breaks_visual_relay_and_dispatches_physical_messenger()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        double t = 12 * 3600.0;
        DenSimulation sim = new(land, t);
        DenHouseholdState hh = sim.Households[0];
        ChaosDen den = hh.Den;
        Vector3 approach = den.WorldFromLocal(0.0, 0, -6.0);

        // Obstruct both answering posts (Post 1 and Post 2) so Post 0 cannot visually relay to the lower mouth.
        Assert.True(hh.SetPostObstructed(1, true));
        Assert.True(hh.SetPostObstructed(2, true));

        sim.Step(t += 0.1, travellerWorld: approach);
        sim.Step(t += 1.7, travellerWorld: approach);
        Assert.Equal(DenAlertState.Warning, hh.State);

        // Advance past normal visual relay window: visual chain breaks and a real physical messenger is dispatched!
        sim.Step(t += 1.8, travellerWorld: approach);
        Assert.Equal(1, hh.RelayBrokenCount);
        Assert.Equal(1, hh.MessengersDispatched);
        Assert.False(hh.LowerPartyInformed, "Lower party must NOT know until the physical messenger arrives.");
        Assert.Contains(hh.Members, m => m.Assignment == DenMemberAssignment.CarryingMessage);
        Assert.Single(hh.ActiveMessengers);

        // Halfway down ReturnPath: still NOT informed (no omniscient shortcut).
        sim.Step(t += 1.0, travellerWorld: approach);
        Assert.False(hh.LowerPartyInformed);

        // Advance until the messenger physically reaches the lower mouth.
        for (int i = 0; i < 20 && !hh.LowerPartyInformed; i++)
            sim.Step(t += 1.0, travellerWorld: approach);
        Assert.True(hh.LowerPartyInformed, "Lower party should be informed once the physical messenger reaches the mouth.");
        Assert.Equal(1, hh.MessengersDelivered);
        Assert.Empty(hh.ActiveMessengers);

        // Second check: diverting Post 1 to cistern and marking Post 2 lost leaves only 1 watcher on the ridge.
        DenSimulation sim2 = new(land, 12 * 3600.0);
        DenHouseholdState hh2 = sim2.Households[0];
        Assert.True(hh2.SetPostMemberAssignment(1, DenMemberAssignment.TendingCistern));
        Assert.True(hh2.SetPostMemberAssignment(2, DenMemberAssignment.Lost));
        Assert.Equal(1, hh2.Snapshot(12 * 3600.0).WatchingCount);
    }

    [Fact]
    public void Paired_air_mouths_smoke_cistern_tending_and_relocation_on_lost_openings_work_deterministically()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        Assert.True(land.Dens.Count >= 2, "Seed 7 should place at least 2 dens to verify relocation between dens.");
        double t = 12 * 3600.0;
        DenSimulation sim = new(land, t);
        DenHouseholdState hh = sim.Households[0];
        ChaosDen den = hh.Den;

        // 1. Draught direction gates exterior smoke: outward draught keeps moderate smoke below threshold.
        hh.SetDraughtOverride(DenDraughtDirection.Outward);
        hh.SetSmokeOverride(0.50);
        sim.Step(t += 1.0);
        Assert.Equal(DenAlertState.Calm, hh.State);

        // Flipping draught inward pulls smoke into the nursery -> SmokeHazard!
        hh.SetDraughtOverride(DenDraughtDirection.Inward);
        sim.Step(t += 1.0);
        Assert.Equal(DenAlertState.SmokeHazard, hh.State);
        Assert.Contains(hh.Threats, tr => tr.Kind == DenThreatKind.Smoke);

        // Clearing smoke and waiting SmokeClearSeconds stands the den down cleanly.
        hh.SetSmokeOverride(null);
        for (int i = 0; i < 12; i++) sim.Step(t += 1.0);
        Assert.Equal(DenAlertState.Calm, hh.State);

        // 2. Low cistern diverts an outer ridge watcher to TendingCistern, then returns them once refilled.
        hh.SetCisternLevel(0.25);
        sim.Step(t += 1.0);
        Assert.Equal(2, hh.Snapshot(t).WatchingCount);
        Assert.Contains(hh.Members, m => m.Assignment == DenMemberAssignment.TendingCistern);
        for (int i = 0; i < 20; i++) sim.Step(t += 300.0); // 100 minutes of tending
        Assert.True(hh.CisternLevel >= den.Spec.Household.ResolvedVentilation.CisternTargetLevel - 0.05);
        Assert.Equal(3, hh.Snapshot(t).WatchingCount);

        // 3. Blocking ONE of the two paired air vents diverts a watcher to ClearingOpening.
        const float pitch = ChaosVoxelPitch.Medium;
        DenAirVent v0 = den.AirVents[0];
        int vx0 = (int)Math.Floor(v0.ChamberCeilingWorld.X / pitch);
        int vy0 = (int)Math.Floor((v0.ChamberCeilingWorld.Y + 0.5) / pitch);
        int vz0 = (int)Math.Floor(v0.ChamberCeilingWorld.Z / pitch);
        land.SetVoxelEdits([(vx0, vy0, vz0, (ushort)ChaosTerrainMaterial.Granite)]);
        sim.Step(t += 1.0);
        Assert.Equal(2, hh.Snapshot(t).WatchingCount);
        Assert.Contains(hh.Members, m => m.Assignment == DenMemberAssignment.ClearingOpening);

        // 4. Blocking ALL paired air vents past RelocationGraceSeconds relocates the finite household to an alternate open den!
        DenAirVent v1 = den.AirVents[1];
        int vx1 = (int)Math.Floor(v1.ChamberCeilingWorld.X / pitch);
        int vy1 = (int)Math.Floor((v1.ChamberCeilingWorld.Y + 0.5) / pitch);
        int vz1 = (int)Math.Floor(v1.ChamberCeilingWorld.Z / pitch);
        land.SetVoxelEdits([(vx1, vy1, vz1, (ushort)ChaosTerrainMaterial.Granite)]);

        DenHouseholdState targetBefore = sim.FindRelocationTarget(hh)!;
        Assert.NotNull(targetBefore);
        int targetMembersBefore = targetBefore.Members.Count;
        int sourceAliveBefore = hh.Members.Count(m => m.Assignment != DenMemberAssignment.Lost);

        sim.Step(t += 1.0);
        sim.Step(t += den.Spec.Household.ResolvedVentilation.RelocationGraceSeconds + 5.0);
        Assert.Equal(DenAlertState.Abandoned, hh.State);
        Assert.Equal(1, hh.Relocations);
        Assert.Equal(targetBefore.Den.Id, hh.RelocatedToDenId);
        Assert.Equal(targetMembersBefore + sourceAliveBefore, targetBefore.Members.Count);
    }

    [Fact]
    public void Live_den_watchers_render_respond_to_debug_commands_and_round_trip_through_ChaosSave()
    {
        fixture.Host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            // Visit Den 1 mouth so live watchers render with amber handoff, gaze, and rolling lids.
            Assert.Contains("high-mantles-1", game.VisitDen("1", "mouth"));
            for (ulong s = 0; s < 10; s++)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, s, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, []));
            }

            // Exercise observable debug commands.
            Assert.Contains("high-mantles-1", game.DenState("1"));
            Assert.Contains("Inward", game.DenSmoke("1", "0.85"));
            for (ulong s = 10; s < 16; s++)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, s, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, []));
            }
            Assert.Equal(DenAlertState.SmokeHazard, game.World!.Dens.Households[0].State);
            Assert.Contains("obstructed=True", game.DenObstruct("1", 1, "on"));
            Assert.Contains("TendingCistern", game.DenDivert("1", 2, "cistern"));

            // Opt-in art study still works cleanly alongside living dens and yields back on 'off'.
            Assert.Contains("3 watchers", game.StudyMantles("relay"));
            game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, 17, 60, 1, 0, 1.0 / 60), []));
            Assert.Contains("off", game.StudyMantles("off"));
            game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, 18, 60, 1, 0, 1.0 / 60), []));

            // Save and restore ChaosWorld -> den household state, smoke, obstruction, and assignments survive intact!
            ChaosSave saved = game.World.Save();
            Assert.NotNull(saved.Dens);
            using var restored = new ChaosWorld(engine, new PlayerTuning(), saved: saved, land: game.Country!.Land.WithFreshEdits());
            DenHouseholdState orig = game.World.Dens.Households[0];
            DenHouseholdState loaded = restored.Dens.Households[0];
            Assert.Equal(orig.State, loaded.State);
            Assert.Equal(orig.Draught, loaded.Draught);
            Assert.Equal(orig.CisternLevel, loaded.CisternLevel, 5);
            Assert.Equal(orig.Members.Count, loaded.Members.Count);
            Assert.Equal(orig.Snapshot(game.World.Clock.Now).WatchingCount, loaded.Snapshot(restored.Clock.Now).WatchingCount);
            Assert.True(loaded.Snapshot(restored.Clock.Now).Posts[1].Obstructed);
        });
    }
}
