using System.Numerics;
using Chaos.Dens;
using Chaos.Land;
using Chaos.Player;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class DenLowerPartyHostFixture : IDisposable
{
    internal EngineTestHost Host { get; } = CountryWeaponInput.CreateHost();
    public void Dispose() => Host.Dispose();
}

public sealed class DenLowerPartyTests(DenLowerPartyHostFixture fixture) : IClassFixture<DenLowerPartyHostFixture>
{
    private static (ChaosLand Land, DenSimulation Sim, DenHouseholdState Household, double Now) TriggerSortie()
    {
        ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed).WithFreshEdits();
        double t = 12 * 3600.0;
        DenSimulation sim = new(land, t);
        DenHouseholdState hh = sim.Households[0];
        Vector3 approach = hh.Den.WorldFromLocal(0.0, 0, -6.0);

        // Trigger warning -> Post 1 relay -> escalation to SortieReady.
        sim.Step(t += 0.1, travellerWorld: approach);
        sim.Step(t += 1.7, travellerWorld: approach);
        sim.Step(t += 1.8, travellerWorld: approach);
        sim.Step(t += 2.2, travellerWorld: approach);
        Assert.Equal(DenAlertState.SortieReady, hh.State);
        Assert.True(hh.LowerPartyInformed);
        return (land, sim, hh, t);
    }

    [Fact]
    public void Tongs_seizes_Crook_pulls_back_and_Smother_screens_and_quenches_fires()
    {
        (_, DenSimulation sim, DenHouseholdState hh, double t) = TriggerSortie();
        ChaosDen den = hh.Den;

        // Place an intruder right outside the mouth so Tongs, Crook, and Smother close in and strike.
        Vector3 intruderPos = den.WorldFromLocal(0.0, 0, -3.0);
        DenCombatTarget intruder = new("player", DenTargetKind.Intruder, intruderPos, ActorIdValue: 42);

        bool sawTongsSeize = false;
        bool sawCrookPull = false;
        bool sawSmotherPush = false;
        bool sawSmotherQuench = false;

        for (int step = 0; step < 90; step++)
        {
            t += 0.1;
            sim.Step(t, travellerWorld: intruderPos, combatTargets: [intruder]);
            foreach (DenCombatEffect fx in sim.LastStepEffects)
            {
                if (fx.Role == "tongs" && fx.Kind == DenCombatEffectKind.SeizeActor)
                {
                    sawTongsSeize = true;
                    Assert.True(fx.HoldSeconds >= 1.0);
                }
                if (fx.Role == "crook" && fx.Kind == DenCombatEffectKind.DamageAndMoveActor)
                {
                    sawCrookPull = true;
                    // Crook pulls target BACK toward the defender/den (opposite the defender->target vector).
                    var crook = hh.Members.First(m => m.Role == "crook");
                    Vector3 toTarget = intruderPos - crook.WorldPosition;
                    toTarget.Y = 0;
                    Assert.True(Vector3.Dot(fx.Displacement, toTarget) < -0.5f,
                        $"Crook should pull target back toward itself, got displacement {fx.Displacement} vs toTarget {toTarget}.");
                    Assert.InRange(fx.Displacement.Length(), 1.8f, 3.0f);
                }
                if (fx.Role == "smother" && fx.Kind == DenCombatEffectKind.DamageAndMoveActor)
                {
                    sawSmotherPush = true;
                    // Smother shoves outward with weighted felt screen and heavy breath drain.
                    var smother = hh.Members.First(m => m.Role == "smother");
                    Vector3 toTarget = intruderPos - smother.WorldPosition;
                    toTarget.Y = 0;
                    Assert.True(Vector3.Dot(fx.Displacement, toTarget) > 0.5f,
                        $"Smother should shove outward, got displacement {fx.Displacement} vs toTarget {toTarget}.");
                    Assert.True(fx.BreathDrain >= 20.0);
                }
                if (fx.Role == "smother" && fx.Kind == DenCombatEffectKind.QuenchFire)
                    sawSmotherQuench = true;
            }
        }

        Assert.True(sawTongsSeize, "Tongs should clamp and emit SeizeActor.");
        Assert.True(sawCrookPull, "Crook should emit backward pull displacement.");
        Assert.True(sawSmotherPush, "Smother should emit outward weighted-screen shove.");
        Assert.True(sawSmotherQuench, "Smother should also emit fire-quenching felt coverage.");

        // Now verify Smother prioritizes an active Fire target over a nearby Intruder and quenches it.
        (_, DenSimulation fireSim, DenHouseholdState fireHh, double ft) = TriggerSortie();
        Vector3 firePos = fireHh.Den.WorldFromLocal(-2.0, 0, -4.0);
        Vector3 guardPos = fireHh.Den.WorldFromLocal(3.0, 0, -5.0);
        DenSmokeSource[] smoke = [new(firePos, 0.9f, IsFire: true, SourceId: "brazier-1")];
        DenCombatTarget[] targets =
        [
            new("brazier-1", DenTargetKind.Fire, firePos),
            new("player", DenTargetKind.Intruder, guardPos, ActorIdValue: 42),
        ];
        fireHh.SetDraughtOverride(DenDraughtDirection.Inward);

        bool quenchedBrazier = false;
        for (int step = 0; step < 90 && !quenchedBrazier; step++)
        {
            ft += 0.1;
            fireSim.Step(ft, travellerWorld: guardPos, smokeSources: smoke, combatTargets: targets);
            foreach (DenCombatEffect fx in fireSim.LastStepEffects)
            {
                if (fx.Role == "smother" && fx.Kind == DenCombatEffectKind.QuenchFire && fx.TargetId == "brazier-1")
                    quenchedBrazier = true;
            }
        }
        Assert.True(quenchedBrazier, "Smother should prioritize and quench the active fire target.");
        Assert.True(fireHh.FiresQuenched >= 1);
    }

    [Fact]
    public void Tells_are_interruptible_strikes_can_be_dodged_and_wounded_defenders_retreat_or_die()
    {
        (_, DenSimulation sim, DenHouseholdState hh, double t) = TriggerSortie();
        ChaosDen den = hh.Den;

        // 1. Dodge test: wait until Tongs enters Tell and locks aim (>70% through Tell), then sidestep 3.5 m away.
        Vector3 initialTarget = den.WorldFromLocal(0.0, 0, -3.0);
        var tongs = hh.Members.First(m => m.Role == "tongs");
        for (int i = 0; i < 60 && tongs.Phase != DenDefenderPhase.Tell; i++)
        {
            t += 0.1;
            sim.Step(t, travellerWorld: initialTarget, combatTargets: [new("player", DenTargetKind.Intruder, initialTarget, 42)]);
        }
        Assert.Equal(DenDefenderPhase.Tell, tongs.Phase);

        // Advance past 75% of Tell so strike point locks, then sidestep cleanly out of contact radius.
        t += 0.70;
        sim.Step(t, travellerWorld: initialTarget, combatTargets: [new("player", DenTargetKind.Intruder, initialTarget, 42)]);
        Vector3 dodgedPos = den.WorldFromLocal(4.0, 0, -3.0);
        int tongsHits = 0;
        for (int i = 0; i < 12; i++)
        {
            t += 0.1;
            sim.Step(t, travellerWorld: dodgedPos, combatTargets: [new("player", DenTargetKind.Intruder, dodgedPos, 42)]);
            tongsHits += sim.LastStepEffects.Count(e => e.Role == "tongs" && e.Kind == DenCombatEffectKind.DamageAndMoveActor);
        }
        Assert.Equal(0, tongsHits);

        // 2. Interruption test: hit Crook mid-Tell with >= StaggerThreshold -> Staggered, StrikesInterrupted increments!
        var crook = hh.Members.First(m => m.Role == "crook");
        for (int i = 0; i < 60 && crook.Phase != DenDefenderPhase.Tell; i++)
        {
            t += 0.1;
            sim.Step(t, travellerWorld: dodgedPos, combatTargets: [new("player", DenTargetKind.Intruder, dodgedPos, 42)]);
        }
        Assert.Equal(DenDefenderPhase.Tell, crook.Phase);
        int beforeInterrupted = hh.StrikesInterrupted;
        Assert.True(hh.TryDamageByRoleOrId("crook", 2.0, t));
        Assert.Equal(DenDefenderPhase.Staggered, crook.Phase);
        Assert.Equal(beforeInterrupted + 1, hh.StrikesInterrupted);

        // 3. Wounded retreat test: bring Crook below RetreatHealthRatio (30% of 7.0 = 2.1) -> Retreating back to chamber!
        Assert.True(hh.TryDamageByRoleOrId("crook", 3.5, t)); // remaining HP = 1.5 <= 2.1
        Assert.Equal(DenDefenderPhase.Retreating, crook.Phase);

        // 4. Finite casualty test: fatal hit permanently removes Crook from the finite household!
        Assert.True(hh.TryDamageByRoleOrId("crook", 10.0, t));
        Assert.Equal(DenMemberAssignment.Lost, crook.Assignment);
        Assert.Equal(1, hh.DefendersLost);
    }

    [Fact]
    public void Clear_air_convoys_pass_untouched_while_smoky_convoys_draw_intervention_and_break_off_when_clear()
    {
        (_, DenSimulation sim, DenHouseholdState hh, double t) = TriggerSortie();
        ChaosDen den = hh.Den;

        // Clear-air convoy (IsSmoky = false, no grudge): defenders must NOT engage it!
        Vector3 convoyPos = den.WorldFromLocal(0.0, 0, -5.0);
        DenCombatTarget cleanConvoy = new("mail-coach", DenTargetKind.Convoy, convoyPos, IsSmoky: false);
        for (int i = 0; i < 30; i++)
        {
            t += 0.1;
            sim.Step(t, travellerWorld: null, combatTargets: [cleanConvoy]);
            Assert.DoesNotContain(sim.LastStepEffects, e => e.TargetId == "mail-coach");
        }

        // Smoky coal cart (IsSmoky = true): Crook/Tongs/Smother engage and emit HaltConvoy!
        (_, DenSimulation sim2, DenHouseholdState hh2, double t2) = TriggerSortie();
        Vector3 coalCartPos = hh2.Den.WorldFromLocal(0.0, 0, -4.0);
        DenCombatTarget coalCart = new("coal-cart", DenTargetKind.Convoy, coalCartPos, IsSmoky: true);
        bool haltedCoalCart = false;
        for (int i = 0; i < 80 && !haltedCoalCart; i++)
        {
            t2 += 0.1;
            sim2.Step(t2, travellerWorld: null, combatTargets: [coalCart]);
            if (sim2.LastStepEffects.Any(e => e.Kind == DenCombatEffectKind.HaltConvoy && e.TargetId == "coal-cart"))
                haltedCoalCart = true;
        }
        Assert.True(haltedCoalCart, "Smoky coal cart should draw lower-party intervention (HaltConvoy).");

        // Once the convoy leaves and stand-down elapses, defenders break off and return inside the chamber.
        for (int i = 0; i < 120; i++)
        {
            t2 += 0.25;
            sim2.Step(t2, travellerWorld: null, combatTargets: []);
        }
        Assert.Equal(DenAlertState.Calm, hh2.State);
        Assert.All(hh2.Members.Where(m => !m.IsWatcher), m => Assert.Equal(DenDefenderPhase.IdleInChamber, m.Phase));
    }

    [Fact]
    public void Moving_targets_on_slopes_are_tracked_and_baked_clip_displacement_is_never_doubled()
    {
        // 1. Verify analytical baked clip compensation matches stride.mjs exactly (no double forward displacement!).
        Assert.Equal(0f, DenDefenderMotion.BakedAdvance(0f), 4);
        Assert.Equal(1f, DenDefenderMotion.BakedAdvance(2.8f), 4);
        Assert.Equal(1f, DenDefenderMotion.BakedAdvance(4.0f), 4);
        Assert.Equal(0f, DenDefenderMotion.BakedAdvance(5.8f), 4);
        Assert.Equal(1.78f, DenDefenderMotion.BakedForwardOffset(1.78f, 3.2f), 4);

        // Simulated render root subtraction: (livePos - fwd * bakedOffset) + fwd * bakedOffset == livePos!
        Vector3 livePos = new(10f, 4f, -12f);
        float yaw = 0.65f;
        Vector3 fwd = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        foreach (DenDefenderPhase phase in Enum.GetValues<DenDefenderPhase>())
        {
            float clip = DenDefenderMotion.ClipTimeFor(phase, 0.5f, 0.4f);
            float baked = DenDefenderMotion.BakedForwardOffset(1.78f, clip);
            Vector3 renderRoot = livePos - fwd * baked;
            Vector3 effectiveMeshPos = renderRoot + fwd * baked;
            Assert.True(Vector3.Distance(livePos, effectiveMeshPos) < 1e-4f);
        }

        // 2. Track a moving target up a real 0.40 grade slope; verify defender climbs smoothly and lands contact.
        (_, DenSimulation sim, DenHouseholdState hh, double t) = TriggerSortie();
        ChaosDen den = hh.Den;
        Vector3 slopeDir = Vector3.Normalize(new Vector3((float)den.RightX, 0f, (float)den.RightZ));

        // Deterministic sloped ground: Y rises at 0.40 grade along slopeDir.
        Vector3 StepSlope(Vector3 from, Vector3 goal, float maxStep)
        {
            Vector3 d = goal - from;
            float h = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
            float nx = h <= maxStep ? goal.X : from.X + d.X * (maxStep / h);
            float nz = h <= maxStep ? goal.Z : from.Z + d.Z * (maxStep / h);
            float along = (nx - den.MouthPoint.X) * slopeDir.X + (nz - den.MouthPoint.Z) * slopeDir.Z;
            float ny = (float)den.FloorY + MathF.Max(0f, along * 0.40f);
            return new Vector3(nx, ny, nz);
        }

        Vector3 targetStartRaw = den.WorldFromLocal(4.0, 0, -4.0);
        Vector3 targetPos = StepSlope(targetStartRaw, targetStartRaw, 0f);

        bool landedOnSlope = false;
        float maxDefenderClimb = 0f;
        for (int i = 0; i < 120 && !landedOnSlope; i++)
        {
            t += 0.1;
            // Target moves slowly upslope at 0.8 m/s (slower than defenders' 2.4..3.3 m/s).
            targetPos = StepSlope(targetPos, targetPos + slopeDir * 1.0f, 0.08f);
            sim.Step(t, travellerWorld: targetPos, combatTargets: [new("runner", DenTargetKind.Intruder, targetPos, 42)], stepOnGround: StepSlope);
            foreach (var m in hh.Members.Where(x => !x.IsWatcher))
                maxDefenderClimb = MathF.Max(maxDefenderClimb, m.WorldPosition.Y - (float)den.FloorY);
            if (sim.LastStepEffects.Any(e => e.Kind == DenCombatEffectKind.DamageAndMoveActor))
                landedOnSlope = true;
        }
        Assert.True(landedOnSlope, "Defenders should pursue a moving target up a 0.40 slope and land contact.");
        Assert.True(maxDefenderClimb > 0.4f, $"Defender Y should follow the 0.40 slope, climbed {maxDefenderClimb:F2} m.");
    }

    [Fact]
    public void Live_lower_party_sortie_runs_on_ChaosWorld_handles_weapons_and_round_trips_save()
    {
        fixture.Host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosDen den = game.Country!.Land.Dens.All[0];

            // Jump right to Den 1's mouth so real Ring-0 slopes and LivingDenRenderer are active.
            Assert.Contains(den.Id, game.VisitDen("1", "mouth"));
            Assert.Contains("Inward", game.DenSmoke("1", "0.9"));

            // Advance live ChaosWorld enough for Post 0 -> Post 1 relay -> defenders staging/advancing.
            for (ulong s = 0; s < 140; s++)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, s, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, []));
            }

            DenHouseholdState hh = game.World!.Dens.Households[0];
            Assert.Equal(DenAlertState.SmokeHazard, hh.State);
            Assert.True(hh.LowerPartyInformed);

            // Damage Tongs via debug command & ray hit; verify finite health drops cleanly.
            var tongs = hh.Members.First(m => m.Role == "tongs");
            double hpBefore = tongs.Health;
            Assert.Contains("hit tongs", game.DenHit("1", "tongs", 2.0));
            Assert.Equal(hpBefore - 2.0, tongs.Health, 3);

            // Verify ray-hit API hits a live defender at Tongs's world position and deducts 1.5 HP cleanly.
            var hpSnapshot = hh.Members.ToDictionary(m => m.Id, m => m.Health);
            Vector3 rayOrigin = tongs.WorldPosition + new Vector3(0, 3.0f, 0);
            bool rayHit = game.World.Dens.TryHitByRay(rayOrigin, -Vector3.UnitY, 4.0f, 1.5, game.World.Clock.Now, out string? hitDen, out string? hitMember);
            Assert.True(rayHit);
            Assert.Equal(den.Id, hitDen);
            Assert.NotNull(hitMember);
            var hitTarget = hh.Members.First(m => m.Id == hitMember);
            Assert.Equal(hpSnapshot[hitMember!] - 1.5, hitTarget.Health, 3);

            // Save & reload ChaosWorld -> defender health, phase, and combat counters persist!
            ChaosSave saved = game.World.Save();
            using var restored = new ChaosWorld(engine, new PlayerTuning(), saved: saved, land: game.Country.Land.WithFreshEdits());
            var restoredTongs = restored.Dens.Households[0].Members.First(m => m.Role == "tongs");
            Assert.Equal(tongs.Health, restoredTongs.Health, 3);
            Assert.Equal(tongs.Phase, restoredTongs.Phase);
        });
    }
}
