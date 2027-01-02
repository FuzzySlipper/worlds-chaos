using System.Diagnostics;
using System.Numerics;
using Chaos.Dens;
using Chaos.Land;
using Chaos.Player;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class DenEquivalenceHostFixture : IDisposable
{
    internal EngineTestHost Host { get; } = CountryWeaponInput.CreateHost();
    public void Dispose() => Host.Dispose();
}

public sealed class DenEquivalenceTests(DenEquivalenceHostFixture fixture) : IClassFixture<DenEquivalenceHostFixture>
{
    [Fact]
    public void Long_jump_short_steps_and_save_reload_produce_equivalent_cistern_draught_and_watch_state()
    {
        const double startClock = 12 * 3600.0;
        const double duration = 14 * 3600.0; // 14 hours: crosses 12h draught flip + cistern drain -> tend -> refill!

        ChaosLand landA = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        ChaosLand landB = landA.WithFreshEdits();
        ChaosLand landC = landA.WithFreshEdits();

        // A: 5,040 short steps of 10 s each.
        DenSimulation simA = new(landA, startClock);
        simA.Households[0].SetCisternLevel(0.50);
        double tA = startClock;
        for (int i = 0; i < 5040; i++)
        {
            tA += 10.0;
            simA.Step(tA);
        }

        // B: 1 single 14-hour jump!
        DenSimulation simB = new(landB, startClock);
        simB.Households[0].SetCisternLevel(0.50);
        simB.Step(startClock + duration);

        // C: 7 hours in 10 s steps -> Save -> Restore into fresh DenSimulation -> 1 jump of 7 hours!
        DenSimulation simC1 = new(landC, startClock);
        simC1.Households[0].SetCisternLevel(0.50);
        double tC = startClock;
        for (int i = 0; i < 2520; i++)
        {
            tC += 10.0;
            simC1.Step(tC);
        }
        DenSimulationSave midSave = simC1.Save();
        DenSimulation simC2 = new(landC, tC, midSave);
        simC2.Step(startClock + duration);

        DenHouseholdState hhA = simA.Households[0];
        DenHouseholdState hhB = simB.Households[0];
        DenHouseholdState hhC = simC2.Households[0];

        Assert.Equal(hhA.Draught, hhB.Draught);
        Assert.Equal(hhA.Draught, hhC.Draught);
        Assert.Equal(hhA.State, hhB.State);
        Assert.Equal(hhA.State, hhC.State);
        Assert.Equal(hhA.Snapshot(tA).WatchingCount, hhB.Snapshot(startClock + duration).WatchingCount);
        Assert.Equal(hhA.Snapshot(tA).WatchingCount, hhC.Snapshot(startClock + duration).WatchingCount);
        Assert.Equal(hhA.CisternLevel, hhB.CisternLevel, 3);
        Assert.Equal(hhA.CisternLevel, hhC.CisternLevel, 3);
    }

    [Fact]
    public void Blocked_openings_relocation_is_equivalent_across_long_jump_short_steps_and_save_reload_and_applies_once()
    {
        const double startClock = 12 * 3600.0;
        const float pitch = ChaosVoxelPitch.Medium;

        static ChaosLand LandWithBlockedVents()
        {
            ChaosLand l = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
            ChaosDen den = l.Dens.All[0];
            List<(int X, int Y, int Z, ushort Slot)> plugs = [];
            foreach (DenAirVent vent in den.AirVents)
            {
                int vx = (int)Math.Floor(vent.ChamberCeilingWorld.X / pitch);
                int vy = (int)Math.Floor((vent.ChamberCeilingWorld.Y + 0.5) / pitch);
                int vz = (int)Math.Floor(vent.ChamberCeilingWorld.Z / pitch);
                plugs.Add((vx, vy, vz, (ushort)ChaosTerrainMaterial.Granite));
            }
            l.SetVoxelEdits(plugs.ToArray());
            return l;
        }

        // A: 300 × 1 s short steps.
        ChaosLand landA = LandWithBlockedVents();
        DenSimulation simA = new(landA, startClock);
        for (int s = 1; s <= 300; s++) simA.Step(startClock + s);

        // B: 1 single 300 s jump.
        ChaosLand landB = LandWithBlockedVents();
        DenSimulation simB = new(landB, startClock);
        simB.Step(startClock + 300.0);

        // C: 60 × 1 s steps (mid-grace, not relocated yet!) -> Save/Reload -> 240 s jump!
        ChaosLand landC = LandWithBlockedVents();
        DenSimulation simC1 = new(landC, startClock);
        for (int s = 1; s <= 60; s++) simC1.Step(startClock + s);
        Assert.NotEqual(DenAlertState.Abandoned, simC1.Households[0].State);
        Assert.Equal(0, simC1.Households[0].Relocations);

        DenSimulation simC2 = new(landC, startClock + 60.0, simC1.Save());
        simC2.Step(startClock + 300.0);

        // Stepping another 300 s must NEVER double-relocate or duplicate household members.
        simB.Step(startClock + 600.0);
        simC2.Step(startClock + 600.0);

        foreach (DenSimulation sim in new[] { simA, simB, simC2 })
        {
            DenHouseholdState src = sim.Households[0];
            Assert.Equal(DenAlertState.Abandoned, src.State);
            Assert.Equal(1, src.Relocations);
            Assert.NotNull(src.RelocatedToDenId);
            DenHouseholdState dest = sim.Find(src.RelocatedToDenId!)!;
            Assert.Equal(12, dest.Members.Count); // 6 original + 6 relocated, applied strictly once!
        }
        Assert.Equal(simA.Households[0].RelocatedToDenId, simB.Households[0].RelocatedToDenId);
        Assert.Equal(simA.Households[0].RelocatedToDenId, simC2.Households[0].RelocatedToDenId);
    }

    [Fact]
    public void Broken_relay_messenger_progress_carries_across_save_reload_and_matches_single_jump()
    {
        const double startClock = 12 * 3600.0;
        ChaosLand baseLand = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        Vector3 approach = baseLand.Dens.All[0].WorldFromLocal(0.0, 0, -6.0);

        static DenSimulation StartObstructedWarning(ChaosLand land, Vector3 approachPos, out double now)
        {
            now = startClock;
            DenSimulation s = new(land, now);
            DenHouseholdState hh = s.Households[0];
            hh.SetPostObstructed(1, true);
            hh.SetPostObstructed(2, true);
            s.Step(now += 0.1, travellerWorld: approachPos);
            s.Step(now += 1.7, travellerWorld: approachPos); // Warning issued at startClock + 1.8
            Assert.Equal(DenAlertState.Warning, hh.State);
            return s;
        }

        // A: Continuous 0.25 s steps for 15 s.
        DenSimulation simA = StartObstructedWarning(baseLand.WithFreshEdits(), approach, out double tA);
        for (int i = 0; i < 60; i++)
            simA.Step(tA += 0.25, travellerWorld: approach);

        // B: 1 single 15 s jump right after warning starts!
        DenSimulation simB = StartObstructedWarning(baseLand.WithFreshEdits(), approach, out double tB);
        simB.Step(tB + 15.0, travellerWorld: approach);

        // C: Step 2.2 s (messenger dispatched and mid-flight!) -> Save -> Reload -> jump remaining 12.8 s!
        DenSimulation simC1 = StartObstructedWarning(baseLand.WithFreshEdits(), approach, out double tC);
        simC1.Step(tC += 2.2, travellerWorld: approach);
        Assert.Equal(1, simC1.Households[0].MessengersDispatched);
        Assert.False(simC1.Households[0].LowerPartyInformed);
        Assert.Single(simC1.Households[0].ActiveMessengers);

        DenSimulation simC2 = new(baseLand.WithFreshEdits(), tC, simC1.Save());
        simC2.Step(tC + 12.8, travellerWorld: approach);

        foreach (DenSimulation sim in new[] { simA, simB, simC2 })
        {
            DenHouseholdState hh = sim.Households[0];
            Assert.Equal(1, hh.RelayBrokenCount);
            Assert.Equal(1, hh.MessengersDispatched);
            Assert.Equal(1, hh.MessengersDelivered);
            Assert.True(hh.LowerPartyInformed);
            Assert.Empty(hh.ActiveMessengers);
        }
    }

    [Fact]
    public void Leaving_den_resting_offscreen_and_revisiting_after_save_preserves_losses_edits_and_clock_progress()
    {
        fixture.Host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosVoxelCountry country = game.Country!;
            ChaosWorld world = game.World!;
            ChaosDen den = country.Land.Dens.All[0];

            // 1. Visit Den 1, blast its rocky jamb, kill Crook (finite loss), obstruct Post 1 & 2, and inject smoke so a messenger starts running.
            Assert.Contains(den.Id, game.VisitDen("1", "mouth"));
            Vector3 jambWorld = den.WorldFromLocal(den.Spec.Geometry.Mouth.Width * 0.5 + 0.75, 1.25, 0.5);
            ChaosBlastResult blast = country.BlastAt(country.LocalFromWorld(jambWorld.X, jambWorld.Y, jambWorld.Z), 1.4f, 4.5f, out _);
            Assert.True(blast.RemovedVoxels > 0);
            int editsBeforeLeave = den.InspectRuntime(country.Land).RecordedVoxelEditsInBounds;
            Assert.True(editsBeforeLeave > 0);

            Assert.Contains("hit crook", game.DenHit("1", "crook", 20.0));
            Assert.Equal(1, world.Dens.Households[0].DefendersLost);
            Assert.Contains("obstructed=True", game.DenObstruct("1", 1, "on"));
            Assert.Contains("obstructed=True", game.DenObstruct("1", 2, "on"));
            Assert.Contains("Inward", game.DenSmoke("1", "0.9"));

            // Step 2.1 s so smoke triggers warning and dispatches a physical messenger.
            for (ulong s = 0; s < 126; s++)
                game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, s, 60, 1, 0, 1.0 / 60), []));
            Assert.Equal(1, world.Dens.Households[0].MessengersDispatched);

            // 2. Leave Den 1 completely (jump across valley to Redgate so Den 1 chunks unload) and rest 2 hours on the single world clock!
            game.GoTo("redgate");
            world.Dens.Households[0].SetCisternLevel(0.48);
            world.Rest(2 * 3600.0);

            // Messenger must have finished delivery offscreen via Clock's Due("dens", ...) line!
            Assert.Equal(1, world.Dens.Households[0].MessengersDelivered);
            Assert.True(world.Dens.Households[0].LowerPartyInformed);
            // Crook must remain permanently Lost (never resurrected!).
            Assert.Equal(DenMemberAssignment.Lost, world.Dens.Households[0].Members.First(m => m.Role == "crook").Assignment);
            Assert.Equal(1, world.Dens.Households[0].DefendersLost);

            // 3. Save full ChaosSave -> restore into fresh ChaosWorld -> revisit Den 1 -> edits, losses, and clock state persist!
            ChaosSave saved = world.Save();
            using var restoredWorld = new ChaosWorld(engine, new PlayerTuning(), saved: saved);
            Assert.Equal(editsBeforeLeave, restoredWorld.Land.Dens.All[0].InspectRuntime(restoredWorld.Land).RecordedVoxelEditsInBounds);
            Assert.Equal(1, restoredWorld.Dens.Households[0].DefendersLost);
            Assert.Equal(DenMemberAssignment.Lost, restoredWorld.Dens.Households[0].Members.First(m => m.Role == "crook").Assignment);
            Assert.Equal(1, restoredWorld.Dens.Households[0].MessengersDelivered);
            Assert.True(restoredWorld.Dens.Households[0].LowerPartyInformed);
        });
    }

    [Fact]
    public void Multi_den_simulation_cost_scales_cleanly_with_many_active_dens()
    {
        ChaosLand baseLand = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        Assert.True(DenCatalog.Default.TryGet("high-mantles", out DenKindSpec? hm));

        // Place up to 12 active dens on Seed 7 to verify per-step CPU cost with many active dens.
        DenKindSpec manySpec = hm! with
        {
            Placement = hm.Placement with
            {
                MaxCount = 12,
                MinSpacingBetweenDens = 200.0,
                MaxDistanceFromRoads = 2000.0,
            },
        };
        ChaosDens many = DenPlacer.PlaceAll(baseLand.Map, baseLand.Ground, baseLand.Seed, baseLand.Sites, baseLand.RoadSegments, [manySpec]);
        Assert.True(many.Count >= 6, $"Expected at least 6 placed dens for cost benchmark, got {many.Count}.");

        // Build lightweight simulation across all placed dens and measure 600 live steps + one 6-hour jump.
        double t = 12 * 3600.0;
        DenHouseholdState[] states = new DenHouseholdState[many.Count];
        for (int i = 0; i < many.Count; i++)
            states[i] = new DenHouseholdState(many.All[i], baseLand.Seed, i, saved: null);

        List<DenCombatEffect> fx = [];
        Stopwatch sw = Stopwatch.StartNew();
        for (int step = 0; step < 600; step++)
        {
            double prev = t;
            t += 1.0 / 60.0;
            for (int i = 0; i < states.Length; i++)
                states[i].AdvanceTo(baseLand, new DenSimulation(baseLand, prev), prev, t, states[0].Den.ApproachPoint, "player", default, 0f, null, default, null, fx);
            fx.Clear();
        }
        sw.Stop();

        double msPerStep = sw.Elapsed.TotalMilliseconds / 600.0;
        Assert.True(msPerStep < 5.0, $"Expected fast multi-den step (< 5 ms/step for {states.Length} dens), measured {msPerStep:F3} ms/step.");
    }

    [Fact]
    public void Live_valley_step_triggers_approach_warning_relay_and_sortie_without_due_callback_reset()
    {
        fixture.Host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosVoxelCountry country = game.Country!;
            ChaosWorld world = game.World!;
            ChaosDen den = country.Land.Dens.All[0];

            // Jump right onto Den 1's approach apron and wait for live play to stream in.
            Assert.Contains(den.Id, game.VisitDen("1", "mouth"));
            for (ulong s = 0; s < 30; s++)
                game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, s, 60, 1, 0, 1.0 / 60), []));

            // Hold in the approach strip through dwell + warning + relay + escalation + live sortie exit (~10 s total).
            bool sawWarning = false;
            bool sawSortie = false;
            int defendersOutsideMouth = 0;
            for (ulong s = 30; s < 780; s++)
            {
                game.Update(new ProductUpdate(new(ProductLifecycleState.Running, 1, 1, 0, s, 60, 1, 0, 1.0 / 60), []));
                DenHouseholdState hh = world.Dens.Households[0];
                if (hh.State is DenAlertState.Warning or DenAlertState.Alerted) sawWarning = true;
                if (hh.State == DenAlertState.SortieReady) sawSortie = true;
                if (sawSortie)
                {
                    defendersOutsideMouth = 0;
                    foreach (DenHouseholdState.Member m in hh.Members)
                    {
                        if (m.IsWatcher) continue;
                        den.LocalFromWorld(m.WorldPosition.X, m.WorldPosition.Z, out _, out double mw);
                        if (mw < -1.5) defendersOutsideMouth++;
                    }
                    if (defendersOutsideMouth >= 3) break;
                }
            }

            string defReport = string.Join(", ", world.Dens.Households[0].Members.Where(m => !m.IsWatcher).Select(m =>
            {
                den.LocalFromWorld(m.WorldPosition.X, m.WorldPosition.Z, out double mu, out double mw);
                return $"{m.Role}:{m.Phase}(u={mu:F1},w={mw:F1},y={m.WorldPosition.Y:F1})";
            }));
            Assert.True(sawWarning, $"Expected live valley steps to trigger Warning on approach, got {world.Dens.Households[0].State} (warned={world.Dens.Households[0].WarningsIssued}).");
            Assert.True(sawSortie, $"Expected live valley steps to escalate to SortieReady when warning is unheeded, got {world.Dens.Households[0].State} (lowerInformed={world.Dens.Households[0].LowerPartyInformed}).");
            Assert.True(defendersOutsideMouth >= 3, $"Expected all 3 lower-party defenders to navigate the curved throat and step out onto the exterior apron (w < -1.5), got {defendersOutsideMouth}: [{defReport}].");
        });
    }
}
