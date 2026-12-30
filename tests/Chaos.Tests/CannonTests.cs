using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class CannonTests
{
    private static void StepSeconds(ChaosProduct game, float seconds, int fps = 60)
    {
        int steps = Math.Max(1, (int)MathF.Ceiling(seconds * fps));
        float dt = seconds / steps;
        for (int i = 0; i < steps; i++)
            game.Step(default, dt);
    }

    [Fact]
    public void Fuse_burn_fires_cannon_animates_recoil_bounce_wheel_roll_and_runup()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("cannon");

            ChaosCannons cannons = game.World.Cannons;
            ChaosCannons.CannonUnit east = Assert.IsType<ChaosCannons.CannonUnit>(cannons.FindById("range-east"));

            int sparks = 0, ventFlashes = 0, shotsFired = 0, thumps = 0;
            cannons.OnFuseSpark += (_, _) => sparks++;
            cannons.OnVentFlash += _ => ventFlashes++;
            cannons.OnCannonFired += _ => shotsFired++;
            cannons.OnDeckThump += (_, _) => thumps++;

            Assert.Equal(ChaosCannons.CannonStateKind.Ready, east.State);
            Assert.True(cannons.LightFuse(east, game.World.Player));
            Assert.Equal(ChaosCannons.CannonStateKind.FuseLit, east.State);

            // Halfway through fuse burn: sparks active, no premature discharge yet.
            StepSeconds(game, 0.50f);
            Assert.Equal(ChaosCannons.CannonStateKind.FuseLit, east.State);
            Assert.True(sparks >= 6, $"Expected fuse sparks during burn, saw {sparks}.");
            Assert.Equal(0, shotsFired);

            // Cross discharge instant (0.85 s total) into peak recoil kick & front carriage hop.
            StepSeconds(game, 0.48f);
            Assert.Equal(1, ventFlashes);
            Assert.Equal(1, shotsFired);
            Assert.Equal(ChaosCannons.CannonStateKind.Recoiling, east.State);

            (float recoilZ, float bounceY, float bouncePitch, _) = east.RecoilKinematics();
            Assert.True(recoilZ > 0.45f, $"Expected strong rearward recoil, got {recoilZ:F3} m.");
            Assert.True(bounceY > 0.04f, $"Expected front carriage hop on discharge, got {bounceY:F3} m.");
            Assert.True(bouncePitch > 0.04f, $"Expected muzzle-up buck on discharge, got {bouncePitch:F3} rad.");
            Assert.True(east.WheelRollRadians > 1.2f, $"Expected visible backward wheel roll, got {east.WheelRollRadians:F2} rad.");

            // Finish recoil bounce & crew run-up back into battery.
            StepSeconds(game, 1.55f);
            Assert.Equal(ChaosCannons.CannonStateKind.Ready, east.State);
            Assert.Equal(1, thumps);
            Assert.Equal(0f, east.RecoilKinematics().RecoilZ, 0.001f);
            Assert.Equal(0f, east.WheelRollRadians, 0.001f);
        });
    }

    [Fact]
    public void Solid_roundshot_flies_visibly_breaches_target_wall_and_careens_downrange()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("cannon");
            // Fill the full 80 m Ring 0 footprint synchronously so roundshot skipping past 44 m downrange hits ground inside one host call.
            game.Country.NearRing.Fill(game.World.Cannons.RangeBatteryWorld.X, game.World.Cannons.RangeBatteryWorld.Z);

            ChaosCannons cannons = game.World.Cannons;
            ChaosCannons.CannonUnit east = cannons.FindById("range-east")!;
            cannons.SetAmmo(east, CannonAmmoKind.RoundShot);
            cannons.SetAimDegrees(east, 0f, 2.2f);

            int trails = 0;
            List<CannonProjectileImpact> impacts = [];
            cannons.OnProjectileTrail += (_, _, isShell) =>
            {
                if (!isShell) trails++;
            };
            cannons.OnProjectileImpact += impact => impacts.Add(impact);

            Assert.True(cannons.LightFuse(east, game.World.Player));

            // Advance just past discharge so the cast-iron cannonball is visibly in mid-air flight.
            StepSeconds(game, ChaosCannons.FuseSeconds + 0.12f);
            Assert.Equal(1, cannons.ActiveBallCount);
            ReadOnlySpan<AppearanceFact> facts = cannons.WithFacts([], game.Player.Feet, game.Country.OriginX, game.Country.OriginZ);
            Assert.Contains(facts.ToArray(), f => f.ObjectId >= 96_040_000UL);

            // Continue stepping so the ball breaches the 28 m parapet wall and careens beyond it.
            StepSeconds(game, 2.2f);
            Assert.True(trails >= 6, $"Expected visible powder wake trail puffs in flight, saw {trails}.");
            Assert.True(cannons.TotalWallCubesRemoved >= 20, $"Expected solid roundshot to smash a clean breach through range-wall, removed {cannons.TotalWallCubesRemoved}.");
            Assert.True(impacts.Count >= 2 || cannons.TotalRoundBounces >= 1,
                $"Expected heavy roundshot to punch through and keep careening/skipping (impacts={impacts.Count}, bounces={cannons.TotalRoundBounces}).");
        });
    }

    [Fact]
    public void Explosive_shell_travels_in_arc_and_detonates_through_worlds_blasts()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("cannon");

            ChaosCannons cannons = game.World.Cannons;
            ChaosCannons.CannonUnit east = cannons.FindById("range-east")!;
            cannons.SetAmmo(east, CannonAmmoKind.ExplosiveShell);
            cannons.SetAimDegrees(east, 0f, 3.0f);

            int shellTrails = 0;
            cannons.OnProjectileTrail += (_, _, isShell) =>
            {
                if (isShell) shellTrails++;
            };

            int blastsBefore = game.World.Blasts.Count;
            Assert.True(cannons.LightFuse(east, game.World.Player));

            // Mid-flight check: shell visibly airborne with burning trail.
            StepSeconds(game, ChaosCannons.FuseSeconds + 0.20f);
            Assert.Equal(1, cannons.ActiveBallCount);
            Assert.True(shellTrails >= 3, $"Expected shell fuse smoke trail in flight, saw {shellTrails}.");

            // Advance until shell impacts the parapet wall and detonates via Rusty Worlds Blasts.
            StepSeconds(game, 1.4f);
            Assert.Equal(blastsBefore + 1, game.World.Blasts.Count);
            Assert.NotNull(game.World.Bombs.LastDetonation);
            Assert.True(game.World.Bombs.LastDetonation!.Value.RemovedVoxels >= 120,
                $"Expected massive explosive shell crater, removed {game.World.Bombs.LastDetonation.Value.RemovedVoxels}.");
            Assert.Contains("Explosive shell detonated", game.World.LastNotice);
        });
    }

    [Fact]
    public void Grapeshot_fires_musket_like_multi_pellet_spread_riddling_target_wall()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("cannon");

            ChaosCannons cannons = game.World.Cannons;
            ChaosCannons.CannonUnit east = cannons.FindById("range-east")!;
            cannons.SetAmmo(east, CannonAmmoKind.Grapeshot);
            cannons.SetAimDegrees(east, 0f, 2.2f);

            int streaks = 0;
            List<BallHit> hits = [];
            cannons.OnGrapeStreak += (_, _) => streaks++;
            cannons.OnGrapeHit += hit => hits.Add(hit);

            int blastsBefore = game.World.Blasts.Count;
            Assert.True(cannons.LightFuse(east, game.World.Player));

            // Right after discharge: 14 musket-like pellets fanning out.
            StepSeconds(game, ChaosCannons.FuseSeconds + 0.02f);
            Assert.True(cannons.ActivePelletCount > 0 || hits.Count > 0);

            StepSeconds(game, 0.55f);
            Assert.Equal(blastsBefore, game.World.Blasts.Count); // Grapeshot is kinetic pellets, not an explosive blast.
            Assert.True(streaks >= ChaosCannons.GrapeshotPelletCount, $"Expected streaks for all pellets, saw {streaks}.");
            Assert.True(hits.Count >= 6, $"Expected multiple grapeshot pellet impacts across wall/terrain, saw {hits.Count}.");
            Assert.True(cannons.TotalWallCubesRemoved > 0 && cannons.TotalWallCubesRemoved < 400,
                $"Expected scattered musket-like holes rather than a giant blast crater, removed {cannons.TotalWallCubesRemoved}.");
        });
    }

    [Fact]
    public void Wooden_carriage_shatters_and_dismounts_while_tougher_iron_barrel_resists_small_arms_and_hand_bomb()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("cannon");

            ChaosCannons cannons = game.World.Cannons;
            ChaosCannons.CannonUnit target = cannons.FindById("range-north")!;
            (long ox, long oz) = game.World.CurrentOrigin;

            // Ensure colliders are resident for direct raycast strikes.
            StepSeconds(game, 0.05f);

            // 1. Small-arms & sledgehammer hit on the heavy cast-iron barrel (Strength 6.2) -> barrel resists cleanly!
            (Vector3 barrelCenter, _) = target.BarrelPose(ox, oz);
            SpatialHit barrelRay = engine.Spatial.CastRay(new(game.World.Session,
                barrelCenter + new Vector3(0, 1.5f, 0), -Vector3.UnitY, 3.0f,
                new(uint.MaxValue, uint.MaxValue), default, default, default));
            Assert.True(barrelRay.Present && barrelRay.Instance == target.Barrel.InstanceId,
                $"Expected ray to hit cannon barrel collider {target.Barrel.InstanceId}, got {barrelRay.Instance}.");

            int barrelSmallArms = cannons.Strike(barrelRay, -Vector3.UnitY, power: 4.5f, radius: 0.14f, Vector3.Zero, out uint barrelMat);
            Assert.Equal(0, barrelSmallArms);
            Assert.Equal(ChaosStructureSlot.IronTrim, barrelMat);
            Assert.Equal(1.0f, target.Barrel.Integrity, 0.0001f);

            // 2. Small-arms / sledgehammer strike on the wooden carriage cheeks (Strength 1.2) -> chews wood cleanly!
            (Vector3 carriagePos, _) = target.CarriagePose(ox, oz);
            SpatialHit carriageRay = engine.Spatial.CastRay(new(game.World.Session,
                carriagePos + new Vector3(0, 0.65f, 2.2f), -Vector3.UnitZ, 4.0f,
                new(uint.MaxValue, uint.MaxValue), default, default, default));
            Assert.True(carriageRay.Present && carriageRay.Instance == target.Carriage.InstanceId,
                $"Expected ray to hit cannon carriage collider {target.Carriage.InstanceId}, got {carriageRay.Instance}.");

            int carriageWoodChipped = cannons.Strike(carriageRay, -Vector3.UnitZ, power: 4.5f, radius: 0.35f, Vector3.Zero, out _);
            Assert.True(carriageWoodChipped > 10, $"Expected sledgehammer-strength hit to smash wooden carriage, removed {carriageWoodChipped}.");
            Assert.True(target.Carriage.Integrity < 1.0f);

            // 3. Hand Iron Bomb blast (power 4.6, radius 2.6 m) right beside the cannon:
            //    obliterates wooden carriage supports & dismounts the cannon, while the heavy iron barrel stays intact!
            int bombRemoved = cannons.Blast(carriagePos + Vector3.UnitY * 0.6f, radius: 2.6f, power: 4.6f, impulse: 32f);
            Assert.True(bombRemoved > 100, $"Expected hand bomb to shatter wooden carriage supports, removed {bombRemoved}.");
            Assert.True(target.Dismounted, "Expected cannon to dismount once wooden carriage supports collapsed.");
            Assert.False(target.Destroyed, "Expected tougher cast-iron barrel to survive a single hand bomb.");
            Assert.Equal(1.0f, target.Barrel.Integrity, 0.0001f);
            Assert.False(cannons.LightFuse(target, game.World.Player), "Dismounted cannon must not be fireable.");

            // 4. Heavy artillery ordnance (power 7.4) can fracture and burst even the heavy cast-iron barrel!
            (Vector3 fallenBarrel, _) = target.BarrelPose(ox, oz);
            int heavyRemoved = cannons.Blast(fallenBarrel, radius: 2.2f, power: 7.4f, impulse: 64f);
            Assert.True(heavyRemoved > 50, $"Expected heavy artillery power to fracture the iron barrel, removed {heavyRemoved}.");
            Assert.True(target.Barrel.Integrity < 1.0f);
        });
    }

    [Fact]
    public void Painted_heights_batteries_become_live_cannons_and_state_persists_across_reload()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("heights");
            ChaosValleyTown heights = game.Country.ValleyTown;
            heights.FillNow(game.Country.OriginX, game.Country.OriginZ);
            StepSeconds(game, 0.05f);

            Assert.True(heights.SuppressStaticGunMeshes);
            Assert.Equal(4, heights.Blueprint!.Instances.Count(i => i.MeshKey == "heights/gun"));
            Assert.Equal(4, game.World.Cannons.All.Count(c => c.Id.StartsWith("heights-", StringComparison.Ordinal)));

            // Configure range-east cannon and damage it, then snapshot & reload in place.
            game.GoTo("cannon");
            ChaosCannons.CannonUnit east = game.World.Cannons.FindById("range-east")!;
            game.World.Cannons.SetAmmo(east, CannonAmmoKind.ExplosiveShell);
            game.World.Cannons.SetAimDegrees(east, 12.5f, 8.0f);
            (long ox, long oz) = game.World.CurrentOrigin;
            int carved = game.World.Cannons.Blast(east.PivotLocal(ox, oz) + new Vector3(0.55f, 0.45f, 0.45f), radius: 0.55f, power: 3.5f, impulse: 10f);
            Assert.True(carved > 0);
            int expectedRemoved = east.Carriage.Removed.Count;

            game.ReloadInPlace();

            ChaosCannons.CannonUnit reloaded = game.World.Cannons.FindById("range-east")!;
            Assert.Equal(CannonAmmoKind.ExplosiveShell, reloaded.Ammo);
            Assert.Equal(12.5f, reloaded.YawOffsetDegrees, 0.05f);
            Assert.Equal(8.0f, reloaded.PitchDegrees, 0.05f);
            Assert.Equal(expectedRemoved, reloaded.Carriage.Removed.Count);
        });
    }
}
