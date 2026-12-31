using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class PowderAndFireTests
{
    private static void StepSeconds(ChaosProduct game, float seconds, int fps = 60)
    {
        int steps = Math.Max(1, (int)MathF.Ceiling(seconds * fps));
        float dt = seconds / steps;
        for (int i = 0; i < steps; i++)
            game.Step(default, dt);
    }

    [Fact]
    public void Shooting_first_keg_triggers_sequential_Worlds_SetsOff_domino_chain_and_blasts_craters()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("kegs");

            ChaosPowderKegs kegs = game.World.Kegs;
            ChaosPowderKegs.KegUnit k1 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-chain-1"));
            ChaosPowderKegs.KegUnit k2 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-chain-2"));
            ChaosPowderKegs.KegUnit k3 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-chain-3"));
            ChaosPowderKegs.KegUnit k4 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-chain-4"));
            ChaosPowderKegs.KegUnit k5 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-chain-5"));
            ChaosPowderKegs.KegUnit northAmmo = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-north-ammo-1"));

            Assert.False(k1.Detonated);
            Assert.False(k5.Detonated);

            // Aim the Redgate Carbine straight at range-chain-1 and pull the trigger.
            Vector3 k1Local = k1.LocalCenter(game.Country.OriginX, game.Country.OriginZ);
            game.Player.LookAt(k1Local);
            Vector3 aim = Vector3.Normalize(k1Local - game.Player.Eyes);
            game.World.Armory.Select("carbine");
            Assert.True(game.World.BeginPlayerAttack(WeaponIds.Carbine, aim, game.Player.Eyes));

            // Advance just past the carbine's 0.095 s strike + flight time: keg #1 detonates, lighting #2 via Worlds SetsOff,
            // while #3..#5 have NOT detonated yet (proving staggered step-by-step domino cascade).
            StepSeconds(game, 0.14f);
            Assert.True(k1.Detonated, "Shooting range-chain-1 with the carbine should detonate it.");
            Assert.False(k5.Detonated, "Domino chain should cascade sequentially rather than all at once.");
            Assert.True(k2.Detonated || kegs.IsLit(k2.Key), "Blast from range-chain-1 should set off range-chain-2 via Blasts.SetsOff.");

            // Let the full 5-keg domino wave finish cascading into the supply barn doorway.
            StepSeconds(game, 1.35f);
            Assert.True(k2.Detonated);
            Assert.True(k3.Detonated);
            Assert.True(k4.Detonated);
            Assert.True(k5.Detonated);
            Assert.True(kegs.ChainDetonated >= 4, $"Expected >= 4 Worlds SetsOff chain triggers, got {kegs.ChainDetonated}.");
            Assert.False(northAmmo.Detonated, "Unrelated distant cannon reserve kegs should remain intact.");
            Assert.True(game.Country.Land.RecordedEditCount > 40,
                $"Expected 5-keg chain to carve substantial craters & barn damage, got {game.Country.Land.RecordedEditCount} edits.");
        });
    }

    [Fact]
    public void Lighting_fuse_on_cannon_ammo_keg_sparks_chains_reserve_and_dismounts_wooden_carriage()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("cannon");

            ChaosPowderKegs kegs = game.World.Kegs;
            ChaosCannons.CannonUnit north = Assert.IsType<ChaosCannons.CannonUnit>(game.World.Cannons.FindById("range-north"));
            ChaosPowderKegs.KegUnit ammo1 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-north-ammo-1"));
            ChaosPowderKegs.KegUnit ammo2 = Assert.IsType<ChaosPowderKegs.KegUnit>(kegs.FindById("range-north-ammo-2"));

            int sparks = 0;
            game.World.Bombs.OnFuseSpark += (_, _) => sparks++;

            Assert.True(kegs.LightFuse(ammo1.Key, game.World.Player, fuseSeconds: 1.0f));
            Assert.True(kegs.IsLit(ammo1.Key));

            // Halfway through fuse: sparking visibly, keg still intact.
            StepSeconds(game, 0.50f);
            Assert.False(ammo1.Detonated);
            Assert.True(sparks >= 5, $"Expected sparks from lit powder keg fuse, saw {sparks}.");

            // After fuse + chain delay: both ammo kegs detonate, shattering range-north's wooden carriage
            // while its heavy cast-iron barrel survives dismounted!
            StepSeconds(game, 1.00f);
            Assert.True(ammo1.Detonated);
            Assert.True(ammo2.Detonated);
            Assert.True(north.Dismounted, $"Expected dual powder keg blast to dismount range-north carriage (integrity={north.Carriage.Integrity:P0}).");
            Assert.False(north.Destroyed, "Heavy cast-iron ordnance barrel should survive powder keg carriage collapse.");
        });
    }

    [Fact]
    public void Supply_barn_is_real_flammable_ring0_voxels_and_fire_service_couples_weather_and_accepts_ignition_oil_and_water()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        ChaosProduct game = null!;
        host.Call(engine =>
        {
            game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("kegs");
        });

        try
        {
            // Give the Engine fire worker one finish_call/begin_call settle pass so config revision catches up to AtRest.
            Thread.Sleep(50);
            host.Call(engine =>
            {
                ChaosFire fire = game.Country.FireSystem;
                FireReadout initial = fire.Readout();
                Assert.Equal(0u, initial.Burning);
                Assert.Equal(0.0, initial.Watts);

                // Verify the Firing Range Supply Barn exists as real 12.5 cm Ring-0 Timber, Thatch, Crate, and Glass voxels.
                Vector3 barnWorld = game.Country.RangeBarnWorld;
                int timber = 0, thatch = 0, crates = 0, glass = 0;
                const float pitch = ChaosVoxelPitch.Medium;
                int cx = (int)MathF.Floor(barnWorld.X / pitch);
                int cy = (int)MathF.Floor((barnWorld.Y - 1.25f) / pitch);
                int cz = (int)MathF.Floor(barnWorld.Z / pitch);
                for (int dz = -24; dz <= 24; dz += 2)
                for (int dy = 0; dy <= 34; dy += 2)
                for (int dx = -28; dx <= 24; dx += 2)
                {
                    VoxelReadout r = engine.Voxel.Read(new(game.Country.CollisionSession, new(cx + dx, cy + dy, cz + dz)));
                    if (!r.Present) continue;
                    if (r.MaterialSlot is ChaosStructureSlot.TimberBeam or ChaosStructureSlot.TimberDark or ChaosStructureSlot.PlankFloor) timber++;
                    else if (r.MaterialSlot == ChaosStructureSlot.ThatchRoof) thatch++;
                    else if (r.MaterialSlot == ChaosStructureSlot.WoodCrate) crates++;
                    else if (r.MaterialSlot == ChaosStructureSlot.WindowGlass) glass++;
                }
                Assert.True(timber >= 50, $"Expected substantial Timber voxels in range supply barn, found {timber}.");
                Assert.True(thatch >= 40, $"Expected substantial ThatchRoof voxels in range supply barn, found {thatch}.");
                Assert.True(crates >= 10, $"Expected dry WoodCrate voxels by barn doorway, found {crates}.");
                Assert.True(glass >= 4, $"Expected WindowGlass voxels in barn south wall, found {glass}.");

                // Verify ChaosWeather live rain & wind couple directly into ChaosFire.
                game.SetWeather("fine");
                Assert.Equal(0f, fire.ActiveRainMmPerHour, 0.1f);
                Assert.True(fire.ActiveWind.Length() > 0.5f, "Fair weather should feed prevailing breeze into ChaosFire.");

                game.SetWeather("storm");
                Assert.True(fire.ActiveRainMmPerHour >= 8.0f, $"Expected Storm rain to feed into ChaosFire, got {fire.ActiveRainMmPerHour:F1} mm/h.");
                game.SetWeather("fine");

                // Verify Ignite, SplashOil, SplashWater, Sample, and origin rebase work cleanly with zero Engine refusals.
                Vector3 barnLocal = game.Country.LocalFromWorld(barnWorld.X - 2.4, barnWorld.Y - 0.25, barnWorld.Z);
                fire.SplashOil(barnLocal, radiusMetres: 1.8f);
                fire.Ignite(barnLocal, radiusMetres: 1.8f, joules: 2_400_000f, emberSeconds: 2.0f);
                _ = fire.Sample(barnLocal);
                fire.SplashWater(barnLocal, radiusMetres: 3.0f, waterMm: 10f);
                fire.OnOriginMoved();
                string summary = game.InspectFire();
                Assert.Contains("fire: burning=", summary);
                Assert.DoesNotContain("wind=(71", summary);
            });
        }
        finally
        {
            host.Call(_ => game?.Dispose());
        }
    }

    [Fact]
    public void Sledgehammer_and_cannon_roundshot_detonate_powder_kegs()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("kegs");

            // 1. Place a keg right in front of the player and smash it with the 2H sledgehammer.
            Vector3 flatFwd = Vector3.Normalize(game.Player.Forward with { Y = 0f });
            (double kx, _, double kz) = game.Country.WorldFromLocal(game.Player.Feet + flatFwd * 1.45f);
            float ky = (float)ChaosVoxelPitch.Snap(game.Country.Land.StandHeightAt(kx, kz), ChaosVoxelPitch.Medium);
            ChaosPowderKegs.KegUnit meleeKeg = game.World.Kegs.PlaceAt(new Vector3((float)kx, ky, (float)kz));
            game.World.Kegs.Step(0f, game.Player.Feet, game.Country.OriginX, game.Country.OriginZ, game.Country);

            Vector3 meleeLocal = meleeKeg.LocalCenter(game.Country.OriginX, game.Country.OriginZ);
            game.Player.LookAt(meleeLocal);
            game.World.Armory.Select("sledgehammer");
            Assert.True(game.World.BeginPlayerAttack(WeaponIds.Sledgehammer, Vector3.Normalize(meleeLocal - game.Player.Eyes), game.Player.Eyes));
            StepSeconds(game, 0.90f);
            Assert.True(meleeKeg.Detonated, "Smashing a powder keg with the 2H sledgehammer should detonate it.");

            // 2. Fire solid Round Shot from Range East Cannon through a powder keg placed on its firing line
            // (muzzle is 1.22 m high; -3.5 deg pitch puts the ball right through the 0.80 m tall keg at 12 m).
            game.GoTo("cannon");
            ChaosCannons.CannonUnit east = game.World.Cannons.FindById("range-east")!;
            game.World.Cannons.SetAmmo(east, CannonAmmoKind.RoundShot);
            game.World.Cannons.SetAimDegrees(east, 0f, -3.5f);
            double lineX = east.WorldPivot.X + 12.0;
            double lineZ = east.WorldPivot.Z;
            float lineY = (float)ChaosVoxelPitch.Snap(game.Country.Land.StandHeightAt(lineX, lineZ), ChaosVoxelPitch.Medium);
            ChaosPowderKegs.KegUnit lineKeg = game.World.Kegs.PlaceAt(new Vector3((float)lineX, lineY, (float)lineZ));
            game.World.Kegs.Step(0f, game.Player.Feet, game.Country.OriginX, game.Country.OriginZ, game.Country);

            Assert.True(game.World.Cannons.LightFuse(east, game.World.Player));
            StepSeconds(game, ChaosCannons.FuseSeconds + 0.55f);
            Assert.True(lineKeg.Detonated, "Solid cannon roundshot should detonate a powder keg on contact.");
        });
    }

    [Fact]
    public void Powder_kegs_and_placed_kegs_persist_across_save_and_reload()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("kegs");

            string placedMsg = game.PlacePowderKeg();
            Assert.Contains("placed-keg-1", placedMsg);

            ChaosPowderKegs.KegUnit barnKeg = game.World.Kegs.FindById("range-barn-keg")!;
            Assert.True(game.World.Kegs.DetonateNow(barnKeg.Key, game.World.Player));
            StepSeconds(game, 0.25f);
            Assert.True(barnKeg.Detonated);

            game.ReloadInPlace();

            Assert.True(game.World.Kegs.FindById("range-barn-keg")!.Detonated, "Detonated keg should stay gone after save/reload.");
            ChaosPowderKegs.KegUnit? reloadedPlaced = game.World.Kegs.FindById("placed-keg-1");
            Assert.NotNull(reloadedPlaced);
            Assert.False(reloadedPlaced!.Detonated);
        });
    }

    [Fact]
    public void Player_and_follower_walk_through_fresh_blasted_crater_cleanly()
    {
        using EngineTestHost host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("kegs");

            Vector3 startFeet = game.Player.Feet;
            Vector3 flatFwd = Vector3.Normalize(game.Player.Forward with { Y = 0f });
            Vector3 flatRight = new(-flatFwd.Z, 0f, flatFwd.X);

            // Blast a wide, ragged, stepped 12.5 cm crater right along the player's forward path
            // (elevating the blast centre slightly keeps the bowl ragged and >100 carved voxels while leaving
            // climbable 12.5 cm terraced rims so both walkers genuinely traverse through the crater rather than stalling).
            const float craterAlong = 2.4f;
            const float farSideAlong = 4.2f;
            Vector3 craterCenter = startFeet + flatFwd * craterAlong;
            ChaosBlastResult blast = game.Country.BlastAt(craterCenter + new Vector3(0f, 0.75f, 0f), radiusMetres: 1.85f, power: 4.5f, out _);
            Assert.True(blast.Hit && blast.RemovedVoxels > 100,
                $"Expected fresh crater blast to carve > 100 voxels, removed {blast.RemovedVoxels}.");

            // Give the terrain collision revision and following WalkGrid a few frames to absorb the crater.
            StepSeconds(game, 0.20f);

            float Along(Vector3 feet) => Vector3.Dot((feet - startFeet) with { Y = 0f }, flatFwd);
            float Lateral(Vector3 feet) => MathF.Abs(Vector3.Dot((feet - startFeet) with { Y = 0f }, flatRight));
            float CraterDistXZ(Vector3 feet) => Vector2.Distance(new(feet.X, feet.Z), new(craterCenter.X, craterCenter.Z));

            // 1. Walk the player straight into, through, and out the far side of the fresh crater via live OnFoot ProposeCharacterStep.
            FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            bool playerEnteredCrater = false;
            float playerMinYInCrater = float.PositiveInfinity;
            float playerMaxLateral = 0f;
            for (int i = 0; i < 180; i++)
            {
                game.Step(forward, 1f / 60f);
                Vector3 feet = game.Player.Feet;
                playerMaxLateral = MathF.Max(playerMaxLateral, Lateral(feet));
                if (CraterDistXZ(feet) <= 0.85f)
                {
                    playerEnteredCrater = true;
                    playerMinYInCrater = MathF.Min(playerMinYInCrater, feet.Y);
                }
                if (playerEnteredCrater && Along(feet) >= farSideAlong && game.Player.Grounded)
                    break;
            }

            Vector3 playerAfter = game.Player.Feet;
            float playerAlong = Along(playerAfter);
            Assert.True(playerEnteredCrater && playerMinYInCrater < startFeet.Y - 0.12f,
                $"Expected player to step down into the fresh crater (entered={playerEnteredCrater}, minY={playerMinYInCrater:F2}, startY={startFeet.Y:F2}).");
            Assert.True(playerAlong >= farSideAlong,
                $"Expected player to cross out onto the far side of the crater (along={playerAlong:F2} m, need >= {farSideAlong:F2} m).");
            Assert.True(playerMaxLateral < 1.2f,
                $"Expected player to walk through the crater rather than bypass it (maxLateral={playerMaxLateral:F2} m).");
            Assert.True(game.Player.Grounded, "Expected player to stay grounded after crossing the fresh crater.");

            // 2. Walk a follower from the near rim into the crater bowl and out across the far rim to the player via Worlds Wayfinder.
            Wayfinder? ways = game.World.LoadedGround.CubeWayfinder;
            Assert.NotNull(ways);
            ulong[] grids = game.World.LoadedGround.CubeGridIds;
            Walker follower = new(998UL, startFeet, 0f, ChaosPeople.PersonSize);
            bool followerEnteredCrater = false;
            float followerMinYInCrater = float.PositiveInfinity;
            bool followerReachedFarSide = false;
            for (ulong s = 1; s <= 480; s++)
            {
                Vector3 waypoint = followerEnteredCrater ? playerAfter : craterCenter;
                WalkStep ws = ways!.Step(follower, new WalkRequest(waypoint, 3.0f / 60f, 1f / 60f, grids, 8192, s));
                follower = new Walker(998UL, ws.Feet, ws.Yaw, ChaosPeople.PersonSize);
                if (CraterDistXZ(follower.Feet) <= 0.85f)
                {
                    followerMinYInCrater = MathF.Min(followerMinYInCrater, follower.Feet.Y);
                    if (followerMinYInCrater < startFeet.Y - 0.12f)
                        followerEnteredCrater = true;
                }
                if (followerEnteredCrater
                    && Along(follower.Feet) >= farSideAlong
                    && Vector2.Distance(new(follower.Feet.X, follower.Feet.Z), new(playerAfter.X, playerAfter.Z)) < 1.0f)
                {
                    followerReachedFarSide = true;
                    break;
                }
            }
            Assert.True(followerEnteredCrater && followerMinYInCrater < startFeet.Y - 0.12f,
                $"Expected follower to step down into the fresh crater (entered={followerEnteredCrater}, minY={followerMinYInCrater:F2}, startY={startFeet.Y:F2}).");
            Assert.True(followerReachedFarSide,
                $"Expected follower to climb out the far side of the crater to the player (along={Along(follower.Feet):F2} m, distToPlayer={Vector2.Distance(new(follower.Feet.X, follower.Feet.Z), new(playerAfter.X, playerAfter.Z)):F2} m).");
        });
    }
}
