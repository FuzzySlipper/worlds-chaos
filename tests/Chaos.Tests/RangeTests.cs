using System.Numerics;
using System.Text.Json;
using Chaos.Land;
using Chaos.Range;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class RangeTests
{
    private static readonly FpsInputFrame Still = default;

    private static EngineTestHost CreateHostWithContent()
    {
        string shaderPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        Assert.True(File.Exists(shaderPath), $"Expected cubes.wgsl at {shaderPath}");
        return EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                ["shaders/cubes.wgsl"] = File.ReadAllBytes(shaderPath),
            },
        });
    }

    private static void AimPlayerAt(ChaosProduct game, Vector3 targetScenePoint)
    {
        game.Player.LookAt(targetScenePoint);
        game.Step(Still, 1f / 60f);
    }

    private static void StepSeconds(ChaosProduct game, float seconds)
    {
        int steps = (int)MathF.Ceiling(seconds * 60f);
        for (int i = 0; i < steps; i++)
            game.Step(Still, 1f / 60f);
    }

    [Theory]
    [InlineData("east", false)]
    [InlineData("east", true)]
    [InlineData("diagonal", false)]
    [InlineData("diagonal", true)]
    public void Firing_lanes_32m_east_and_diagonal_clear_and_walled_match_at_two_flight_speeds(string laneName, bool walled)
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            ChaosRange range = world.Range;
            game.GoTo("range");
            StepSeconds(game, 0.1f);

            Assert.True(world.CubeGroundReady, "Range firing point must have colliders ready across all 32 m lanes.");
            ActorId targetSoldier = laneName == "east" ? range.EastSoldier : range.DiagonalSoldier;
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(targetSoldier));

            // Set one-shot lethal damage and fixed 36 m reach, then test at two distinct flight speeds (80 m/s vs 320 m/s).
            world.Weapons.SetField(WeaponIds.Carbine, "damage", 2.0);
            world.Weapons.SetField(WeaponIds.Carbine, "reach", 36.0);
            Assert.True(game.RangeDebug.SetWall(laneName, walled).Succeeded);

            (Fate FateAfter, ChaosStrikeOutcome Outcome) RunAtSpeed(double speed)
            {
                Assert.True(game.RangeDebug.ResetRange().Succeeded);
                Assert.True(game.RangeDebug.Restock().Succeeded);
                world.Blows.Clear();
                world.Weapons.SetField(WeaponIds.Carbine, "speed", speed);
                StepSeconds(game, 0.05f);

                Assert.Equal(Fate.Alive, world.Ledger.FateOf(targetSoldier));
                Standing standing = world.Roster.StandingOf(targetSoldier);
                Vector3 aimPoint = standing.Middle;
                AimPlayerAt(game, aimPoint);

                Vector3 dir = Vector3.Normalize(aimPoint - game.Player.Eyes);
                Assert.True(world.BeginPlayerAttack(WeaponIds.Carbine, dir, game.Player.Eyes));
                // Wait past wind-up (0.095 s) + flight time at 80 m/s (32 / 80 = 0.40 s) + margin.
                StepSeconds(game, 0.70f);

                Assert.NotNull(world.Blows.Last);
                return (world.Ledger.FateOf(targetSoldier), world.Blows.Last!.Outcome);
            }

            var slow = RunAtSpeed(80.0);
            var fast = RunAtSpeed(320.0);

            Assert.Equal(slow.FateAfter, fast.FateAfter);
            Assert.Equal(slow.Outcome, fast.Outcome);

            if (!walled)
            {
                Assert.Equal(Fate.Down, slow.FateAfter);
                Assert.Equal(ChaosStrikeOutcome.HitActor, slow.Outcome);
            }
            else
            {
                Assert.Equal(Fate.Alive, slow.FateAfter);
                Assert.Equal(ChaosStrikeOutcome.Wall, slow.Outcome);
            }
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void All_field_kit_weapons_hit_targets_and_soldiers_and_flintlock_uses_release_moment_aim()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            ChaosRange range = world.Range;
            game.GoTo("range");
            StepSeconds(game, 0.1f);

            // 1. Flintlock real pan-to-bore delay (0.20 s): pull trigger aimed AWAY from East soldier, then swing onto target at 0.10 s -> hits!
            world.Weapons.SetField(WeaponIds.FlintRifle, "damage", 2.0);
            Standing east = world.Roster.StandingOf(range.EastSoldier);
            Vector3 onEast = Vector3.Normalize(east.Middle - game.Player.Eyes);
            Vector3 offTarget = Vector3.Normalize(onEast + new Vector3(0, 0, -0.75f));

            game.Player.LookAt(game.Player.Eyes + offTarget * 10f);
            game.Step(Still, 1f / 60f);
            Assert.True(world.BeginPlayerAttack(WeaponIds.FlintRifle, game.Player.Forward, game.Player.Eyes));
            // Halfway through the 0.20 s lock delay (after scrape at 0.083 s, before discharge at 0.20 s): swing barrel onto the soldier!
            StepSeconds(game, 0.10f);
            Assert.Equal(Fate.Alive, world.Ledger.FateOf(range.EastSoldier));
            game.Player.LookAt(east.Middle);
            StepSeconds(game, 0.35f);
            Assert.Equal(Fate.Down, world.Ledger.FateOf(range.EastSoldier));
            Assert.Equal(ChaosStrikeOutcome.HitActor, world.Blows.Last?.Outcome);

            // Reverse proof: flintlock pistol aimed ON target at trigger pull, jerked away at 0.10 s -> misses!
            Assert.True(game.RangeDebug.ResetRange().Succeeded);
            world.Weapons.SetField(WeaponIds.FlintPistol, "damage", 2.0);
            game.Player.LookAt(east.Middle);
            game.Step(Still, 1f / 60f);
            Assert.True(world.BeginPlayerAttack(WeaponIds.FlintPistol, game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.10f);
            game.Player.LookAt(game.Player.Eyes + offTarget * 10f);
            StepSeconds(game, 0.35f);
            Assert.Equal(Fate.Alive, world.Ledger.FateOf(range.EastSoldier));

            // 2. Revolver hits 32 m soldier across two shots (default 1.1 hp per shot -> 2 shots drop 2.0 hp soldier).
            Assert.True(game.RangeDebug.ResetRange().Succeeded);
            Assert.True(game.RangeDebug.Restock().Succeeded);
            game.Player.LookAt(east.Middle);
            game.Step(Still, 1f / 60f);
            Assert.True(world.BeginPlayerAttack(WeaponIds.Revolver, game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.60f);
            Assert.Equal(Fate.Alive, world.Ledger.FateOf(range.EastSoldier)); // 0.9 hp remaining
            Assert.True(world.BeginPlayerAttack(WeaponIds.Revolver, game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.60f);
            Assert.Equal(Fate.Down, world.Ledger.FateOf(range.EastSoldier));

            // 3. All melee strokes hit the close range soldier / close wooden target board:
            // carbine stock, carbine bayonet (refused until mounted!), revolver whip, flintlock whip, flintlock bayonet, sabre cuts & thrust, pickaxe.
            Standing closeSoldier = world.Roster.StandingOf(range.CloseSoldier);
            (double csx, _, double csz) = game.Country.WorldFromLocal(closeSoldier.Feet);
            double nearX = csx + 0.95, nearZ = csz + 0.65;
            double nearY = Chaos.Land.ChaosVoxelPitch.Snap(world.Land.HeightAt(nearX, nearZ), Chaos.Land.ChaosVoxelPitch.Medium);
            game.Player.Place(game.Country.LocalFromWorld(nearX, nearY, nearZ), yawDegrees: 0f, onFloor: true);
            game.Player.LookAt(closeSoldier.Middle);
            game.Step(Still, 1f / 60f);

            // Bayonet refused before mounting.
            world.Blows.Clear();
            Assert.True(world.BeginPlayerAttack(WeaponIds.CarbineBayonet, game.Player.Forward, game.Player.Eyes));
            Assert.Equal(ChaosStrikeOutcome.Refused, world.Blows.Last?.Outcome);

            // Mount bayonets on both carbine and flintlock rifle.
            world.Armory.ToggleBayonet(WeaponIds.Carbine);
            world.Armory.ToggleBayonet(WeaponIds.FlintRifle);

            string[] meleeDeeds =
            [
                WeaponIds.CarbineBayonet,
                WeaponIds.CarbineStock,
                WeaponIds.RevolverWhip,
                WeaponIds.FlintPistolWhip,
                WeaponIds.FlintRifleBayonet,
                WeaponIds.FlintRifleStock,
                WeaponIds.SabreForehand,
                WeaponIds.SabreBackhand,
                WeaponIds.SabreThrust,
                WeaponIds.Pickaxe,
            ];

            foreach (string deed in meleeDeeds)
            {
                Assert.True(game.RangeDebug.ResetRange().Succeeded);
                world.Blows.Clear();
                game.Player.LookAt(closeSoldier.Middle);
                game.Step(Still, 1f / 60f);
                Assert.True(world.BeginPlayerAttack(deed, game.Player.Forward, game.Player.Eyes), $"Expected {deed} to begin");
                StepSeconds(game, 1.15f);
                Assert.True(world.Blows.Last?.Outcome == ChaosStrikeOutcome.HitActor,
                    $"Expected {deed} to hit close soldier, got {world.Blows.Last?.Outcome}: {world.Blows.Last?.Summary}");
            }

            // 4. Breakable wooden target board also registers hits (e.g. pickaxe / sabre on close board).
            RangeTargetState closeBoard = range.Targets.First(t => t.Key == ChaosRange.CloseTargetKey);
            Vector3 boardScene = closeBoard.WorldCentre + world.Roster.InScene(ChaosMap.Valley, Vector3.Zero);
            double bx = closeBoard.WorldCentre.X, bz = closeBoard.WorldCentre.Z + 1.3;
            double by = Chaos.Land.ChaosVoxelPitch.Snap(world.Land.HeightAt(bx, bz), Chaos.Land.ChaosVoxelPitch.Medium);
            game.Player.Place(game.Country.LocalFromWorld(bx, by, bz), yawDegrees: 0f, onFloor: true);
            game.Player.LookAt(boardScene);
            game.Step(Still, 1f / 60f);
            int beforeHits = closeBoard.Hits;
            Assert.True(world.BeginPlayerAttack(WeaponIds.Pickaxe, game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 1.15f);
            Assert.Equal(beforeHits + 1, closeBoard.Hits);
            Assert.Equal(ChaosStrikeOutcome.HitTarget, world.Blows.Last?.Outcome);
            Assert.Empty(world.Warned);
        });
    }

    [Fact]
    public void Rounds_count_reloads_take_real_time_interrupts_work_and_weapon_state_saves_and_reloads()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                ChaosWorld world = game.World;
                world.Armory.Select("pistol");
                Assert.Equal(6, world.Armory.RevolverRounds);
                Assert.Equal(36, world.Armory.ReserveRevolver);

                // Fire all 6 chambers -> 7th pull refuses with empty cylinder.
                for (int i = 0; i < 6; i++)
                {
                    Assert.True(world.BeginPlayerAttack(WeaponIds.Revolver, game.Player.Forward, game.Player.Eyes));
                    StepSeconds(game, 0.55f);
                }
                Assert.Equal(0, world.Armory.RevolverRounds);
                world.Blows.Clear();
                Assert.True(world.BeginPlayerAttack(WeaponIds.Revolver, game.Player.Forward, game.Player.Eyes));
                Assert.Equal(ChaosStrikeOutcome.Refused, world.Blows.Last?.Outcome);
                Assert.Contains("empty", world.Blows.Last!.Summary);

                // Start reload, advance past eject midpoint (45%), then interrupt -> chambers stay empty and reserve is unspent.
                Assert.True(game.RangeDebug.Reload().Succeeded);
                Assert.True(world.Armory.IsReloading);
                StepSeconds(game, world.Weapons.Get(WeaponIds.Revolver).ReloadSeconds * 0.55f);
                Assert.False(world.Armory.RevolverHasCases);
                world.Armory.CancelReload();
                Assert.False(world.Armory.IsReloading);
                Assert.Equal(0, world.Armory.RevolverRounds);
                Assert.Equal(36, world.Armory.ReserveRevolver);

                // Complete a full reload -> seats 6 rounds and consumes 6 from reserve (36 -> 30).
                Assert.True(game.RangeDebug.Reload().Succeeded);
                StepSeconds(game, world.Weapons.Get(WeaponIds.Revolver).ReloadSeconds + 0.1f);
                Assert.False(world.Armory.IsReloading);
                Assert.Equal(6, world.Armory.RevolverRounds);
                Assert.True(world.Armory.RevolverHasCases);
                Assert.Equal(30, world.Armory.ReserveRevolver);

                // Spend 2 revolver rounds (4 left), spend the single carbine round (0/1), mount flintlock bayonet, then quit/save.
                for (int i = 0; i < 2; i++)
                {
                    Assert.True(world.BeginPlayerAttack(WeaponIds.Revolver, game.Player.Forward, game.Player.Eyes));
                    StepSeconds(game, 0.55f);
                }
                world.Armory.Select("carbine");
                Assert.True(world.BeginPlayerAttack(WeaponIds.Carbine, game.Player.Forward, game.Player.Eyes));
                StepSeconds(game, 0.60f);
                world.Armory.ToggleBayonet("flint-rifle");

                Assert.Equal(4, world.Armory.RevolverRounds);
                Assert.False(world.Armory.CarbineLoaded);
                Assert.True(world.Armory.FlintRifleBayonet);
                game.Shutdown();
            }

            // Reload from save: exact rounds in cylinder, unloaded carbine, reserves, selection, and bayonet survive!
            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            ChaosArmory loaded = resumed.World.Armory;
            Assert.Equal("carbine", loaded.Selected);
            Assert.False(loaded.CarbineLoaded);
            Assert.Equal(4, loaded.RevolverRounds);
            Assert.Equal(30, loaded.ReserveRevolver);
            Assert.True(loaded.FlintRifleBayonet);
            Assert.False(loaded.CarbineBayonet);

            // Trying to fire the unloaded carbine after reload refuses until reloaded.
            resumed.World.Blows.Clear();
            Assert.True(resumed.World.BeginPlayerAttack(WeaponIds.Carbine, resumed.Player.Forward, resumed.Player.Eyes));
            Assert.Equal(ChaosStrikeOutcome.Refused, resumed.World.Blows.Last?.Outcome);
        });
    }

    [Fact]
    public void Beyond_ready_ground_distinguished_from_clean_miss_and_dev_page_tunes_and_writes_data()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            StepSeconds(game, 0.1f);

            // Set reach to 60 m and moderate speed (80 m/s), aim south-west over open valley away from any targets/walls
            // so the shot leaves the 36 m ready circle before hitting full reach.
            Assert.True(game.RangeDebug.SetWeaponField(WeaponIds.Carbine, "reach", 60.0).Succeeded);
            Assert.True(game.RangeDebug.SetWeaponField(WeaponIds.Carbine, "speed", 80.0).Succeeded);
            game.Player.LookAt(game.Player.Eyes + Vector3.Normalize(new Vector3(-1f, 0.08f, 1f)) * 40f);
            game.Step(Still, 1f / 60f);

            world.Blows.Clear();
            Assert.True(world.BeginPlayerAttack(WeaponIds.Carbine, game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.90f);

            Assert.NotNull(world.Blows.Last);
            Assert.Equal(ChaosStrikeOutcome.BeyondReadyGround, world.Blows.Last!.Outcome);
            Assert.Contains("beyond ready ground", world.Blows.Last.Summary);

            // Verify MenuDebugModule renders the Range DeveloperPage with sliders, wall switches, and the recorded miss reason.
            MenuDebugModule menu = new(() => [game.RangeDebug.BuildRangePage()]);
            DebugCommandResult data = menu.Data("range");
            Assert.True(data.Succeeded);
            using JsonDocument doc = JsonDocument.Parse(data.Message);
            Assert.Equal("range", doc.RootElement.GetProperty("page").GetString());
            string pageJson = data.Message;
            Assert.Contains("\"kind\":\"slider\"", pageJson);
            Assert.Contains("range.set carbine damage {value}", pageJson);
            Assert.DoesNotContain("range.set carbine windup", pageJson);
            Assert.DoesNotContain("range.set carbine reload", pageJson);
            Assert.Contains("range.wall east true", pageJson);
            Assert.Contains("beyond ready ground", pageJson);

            // Verify weapon data writes cleanly to JSON and round-trips into a fresh table.
            string tempFile = Path.Combine(Path.GetTempPath(), $"chaos-weapons-{Guid.NewGuid():N}.json");
            try
            {
                string written = world.Weapons.WriteToFile(tempFile);
                Assert.Equal(tempFile, written);
                ChaosWeaponTable reloaded = new();
                reloaded.LoadJson(File.ReadAllText(tempFile));
                Assert.Equal(60f, reloaded.Get(WeaponIds.Carbine).Reach, 0.01f);
                Assert.Equal(80f, reloaded.Get(WeaponIds.Carbine).Speed, 0.01f);
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        });
    }

    [Fact]
    public void Blasting_granary_roof_cubes_lets_rain_in_overhead()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            ChaosVoxelCountry country = game.Country;
            game.SetWeather("storm");

            // Stand directly inside Redgate Granary under its 12.5 cm slate/timber roof.
            Vector3 insideGranary = world.Layout.RotateRedgateLocal(new Vector3(10.0f, 0f, -4.0f));
            game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, insideGranary), yawDegrees: 0f, onFloor: true);
            game.Step(Still, 1f / 60f);
            country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);
            Assert.Equal(ChaosMap.Granary, world.PlayerSpot.Place);
            Assert.True(world.IsUnderRoof, "Intact Granary roof cubes should shelter from rain.");
            Assert.True(country.Atmosphere.IsUnderRoof);

            // Blast the roof cubes directly overhead so sky opens above the player.
            ChaosBlastResult blast = country.BlastCrater(game.Player.Eyes, Vector3.UnitY, radiusMetres: 2.4f, power: 4.5f);
            Assert.True(blast.Hit && blast.RemovedVoxels > 40, $"Expected roof blast to clear overhead cubes, got hit={blast.Hit} removed={blast.RemovedVoxels}");
            country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);

            Assert.False(world.IsUnderRoof, "After shooting away the Granary roof cubes overhead, rain must no longer be sheltered.");
            Assert.False(country.Atmosphere.IsUnderRoof);
        });
    }

    [Fact]
    public void Named_townsfolk_go_down_never_dead_and_can_be_helped_back_up()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            StepSeconds(game, 0.1f);

            // Walk close to Captain Mercer in Redgate and shoot him twice with the carbine.
            Vector3 mercerFeet = world.Roster.StandingOf(world.People.Mercer).Feet;
            Vector3 stand = mercerFeet + new Vector3(1.5f, 0f, 0f);
            (double swx, _, double swz) = game.Country.WorldFromLocal(stand);
            stand.Y = (float)ChaosVoxelPitch.Snap(world.Land.HeightAt(swx, swz), ChaosVoxelPitch.Medium);
            game.Player.Place(stand, yawDegrees: 90f, onFloor: true);
            game.Player.LookAt(mercerFeet + Vector3.UnitY * 1.1f);
            game.Step(Still, 1f / 60f);

            for (int shot = 0; shot < 2; shot++)
            {
                world.Armory.Restock();
                Assert.True(world.BeginPlayerAttack(WeaponIds.Carbine, game.Player.Forward, game.Player.Eyes));
                StepSeconds(game, 0.55f);
            }

            // Townsfolk must be Down (never Dead) after accidental/combat harm.
            Assert.Equal(Fate.Down, world.Ledger.FateOf(world.People.Mercer));

            // Maren and Bram likewise go Down on lethal harm, never Dead.
            world.Harm.Hurt(world.People.Maren, Blow.Everything("stray-shot"));
            Assert.Equal(Fate.Down, world.Ledger.FateOf(world.People.Maren));

            // Helping Mercer back up via normal Use ("Help Captain Mercer up") restores him to Alive.
            Assert.Null(world.UseThing("mercer"));
            Assert.Equal(Fate.Alive, world.Ledger.FateOf(world.People.Mercer));
            Assert.Contains("Helped Captain Mercer", world.LastNotice);

            // Speaking with him works normally again once back on his feet.
            Assert.Null(world.UseThing("mercer"));
            Assert.Contains("Captain Mercer:", world.LastNotice);

            // Reviving remaining downed townsfolk via chaos.revive brings Maren back up too.
            string reviveReply = game.ReviveTownsfolk();
            Assert.Contains("1", reviveReply);
            Assert.Equal(Fate.Alive, world.Ledger.FateOf(world.People.Maren));
        });
    }

    [Fact]
    public void Bayonet_refuses_non_rifles_reloads_report_progress_and_fists_strike_only_when_accepted()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.GoTo("range");
            StepSeconds(game, 0.1f);

            // Refusing ToggleBayonet on revolver, sabre, pickaxe, and fists must not touch CarbineBayonet.
            Assert.False(world.Armory.CarbineBayonet);
            foreach (string nonRifle in new[] { "pistol", "flint-pistol", "sword", "pickaxe", "fists" })
            {
                Assert.True(game.RangeDebug.SelectWeapon(nonRifle).Succeeded);
                DebugCommandResult bayo = game.RangeDebug.ToggleBayonet();
                Assert.False(bayo.Succeeded, $"Expected bayonet toggle refused on {nonRifle}.");
                Assert.Contains("no bayonet", bayo.Message, StringComparison.OrdinalIgnoreCase);
                Assert.False(world.Armory.CarbineBayonet);
            }

            // Carbine reload surfaces progress text while loading.
            Assert.True(game.RangeDebug.SelectWeapon("carbine").Succeeded);
            world.Armory.SetLoadedAndReserve(WeaponIds.Carbine, loaded: 0, reserve: 10);
            Assert.True(game.RangeDebug.Reload().Succeeded);
            StepSeconds(game, 2.0f);
            string progress = world.Armory.ReloadStatus(world.Weapons);
            Assert.Contains("Reloading Redgate Carbine", progress);
            Assert.Contains("%", progress);
            world.Armory.CancelReload();

            // Accepted-only visual callback: refused attack (unloaded carbine) must NOT fire OnPlayerAttackBegan!
            List<string> accepted = [];
            world.OnPlayerAttackBegan = deed => accepted.Add(deed);
            Assert.True(world.BeginPlayerAttack(WeaponIds.Carbine, game.Player.Forward, game.Player.Eyes));
            Assert.Empty(accepted);
            Assert.Equal(ChaosStrikeOutcome.Refused, world.Blows.Last?.Outcome);

            // Fists (jab, cross, hook) alternate and hit the close melee board, firing OnPlayerAttackBegan once per accepted punch.
            Assert.True(game.RangeDebug.SelectWeapon("fists").Succeeded);
            RangeTargetState closeBoard = world.Range.Targets.Single(t => t.Lane == RangeLane.Close);
            Vector3 boardScene = closeBoard.WorldCentre + world.Roster.InScene(ChaosMap.Valley, Vector3.Zero);
            Vector3 stand = boardScene + new Vector3(0f, 0f, 1.0f);
            (double swx, _, double swz) = game.Country.WorldFromLocal(stand);
            stand.Y = (float)ChaosVoxelPitch.Snap(world.Land.HeightAt(swx, swz), ChaosVoxelPitch.Medium);
            game.Player.Place(stand, yawDegrees: 0f, onFloor: true);
            game.Player.LookAt(boardScene);
            game.Step(Still, 1f / 60f);

            int hitsBefore = closeBoard.Hits;
            Assert.Equal(WeaponIds.FistJab, world.Armory.PrimaryDeed());
            Assert.True(world.BeginPlayerAttack(world.Armory.PrimaryDeed(), game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.50f);
            Assert.Equal(WeaponIds.FistCross, world.Armory.PrimaryDeed());
            Assert.True(world.BeginPlayerAttack(world.Armory.PrimaryDeed(), game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.60f);
            Assert.True(world.BeginPlayerAttack(world.Armory.MeleeDeed(), game.Player.Forward, game.Player.Eyes));
            StepSeconds(game, 0.85f);

            Assert.Equal([WeaponIds.FistJab, WeaponIds.FistCross, WeaponIds.FistHook], accepted);
            Assert.Equal(hitsBefore + 3, closeBoard.Hits);
        });
    }

    [Fact]
    public void Country_firearms_split_fire_and_reload_and_cancel_cleanly()
    {
        string contentRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content"));
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = Directory.EnumerateFiles(contentRoot, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(contentRoot, file).Replace('\\', '/'), file => (ReadOnlyMemory<byte>)File.ReadAllBytes(file)),
        });
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ChaosWorld world = game.World;
            ChaosCountryArms arms = game.CountryArms!;
            Assert.True(arms.HasVisuals, arms.LoadWarning ?? "Expected real weapon models to load.");

            ulong tick = 0;
            void Press(KeyboardControl key)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, key == KeyboardControl.None ? [] : [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released },
                ]));
            }
            void Advance(float seconds)
            {
                int steps = (int)MathF.Ceiling(seconds * 60f);
                for (int i = 0; i < steps; i++)
                {
                    ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick++, 60, 1, 0, 1.0 / 60);
                    game.Update(new ProductUpdate(facts, []));
                }
            }

            // Test carbine, flintlock pistol, and flintlock rifle: fire stops after recoil in spent state,
            // never auto-reloads, R triggers the visual + armory reload in lockstep, and R cancels both cleanly.
            var singleShots = new (string Select, string WeaponId, Func<bool> Firing, Func<bool> Reloading, Func<bool> Cancelling, Func<bool> Spent)[]
            {
                ("carbine", WeaponIds.Carbine, () => arms.CarbineFiring, () => arms.CarbineReloading, () => arms.CarbineCancellingReload, () => arms.CarbineSpent),
                ("flint-pistol", WeaponIds.FlintPistol, () => arms.FlintPistolFiring, () => arms.FlintPistolReloading, () => arms.FlintPistolCancellingReload, () => arms.FlintPistolSpent),
                ("flint-rifle", WeaponIds.FlintRifle, () => arms.FlintRifleFiring, () => arms.FlintRifleReloading, () => arms.FlintRifleCancellingReload, () => arms.FlintRifleSpent),
            };

            foreach (var gun in singleShots)
            {
                Assert.True(game.RangeDebug.SelectWeapon(gun.Select).Succeeded);
                Advance(0.5f); // settle draw animation
                Assert.False(gun.Spent());

                // Fire with U -> short firing animation only, no auto-reload.
                Press(KeyboardControl.KeyU);
                Assert.True(gun.Firing(), $"{gun.WeaponId} should be firing.");
                Assert.False(gun.Reloading(), $"{gun.WeaponId} must not auto-reload when firing.");
                Assert.Equal(0, world.Armory.LoadedFor(gun.WeaponId));

                Advance(1.0f);
                Assert.False(gun.Firing(), $"{gun.WeaponId} shot should finish within 1 s.");
                Assert.False(gun.Reloading(), $"{gun.WeaponId} must stay idle after firing until reload is pressed.");
                Assert.True(gun.Spent(), $"{gun.WeaponId} should remain visually spent.");

                // Start reload with R -> armory + visual reload run together, then cancel with R mid-reload.
                Press(KeyboardControl.KeyR);
                Assert.True(world.Armory.IsReloading, $"{gun.WeaponId} armory should start reloading on R.");
                Assert.True(gun.Reloading(), $"{gun.WeaponId} visual reload should start on R.");
                Advance(1.5f);
                Press(KeyboardControl.KeyR);
                Assert.False(world.Armory.IsReloading, $"{gun.WeaponId} armory reload should cancel on second R.");
                Assert.True(gun.Cancelling(), $"{gun.WeaponId} visual reload should enter smooth cancel.");
                Advance(0.45f);
                Assert.False(gun.Reloading(), $"{gun.WeaponId} visual cancel should finish cleanly.");
                Assert.True(gun.Spent(), $"{gun.WeaponId} must remain spent after cancelled reload.");
                Assert.Equal(0, world.Armory.LoadedFor(gun.WeaponId));

                // Start reload with R and run to completion -> armory and visual controller finish together.
                float reloadSeconds = world.Weapons.Get(gun.WeaponId).ReloadSeconds;
                Press(KeyboardControl.KeyR);
                Assert.True(gun.Reloading());
                Advance(reloadSeconds + 0.1f);
                Assert.False(world.Armory.IsReloading);
                Assert.False(gun.Reloading(), $"{gun.WeaponId} visual reload should finish with armory.");
                Assert.False(gun.Spent(), $"{gun.WeaponId} should be ready/cocked after reload.");
                Assert.Equal(1, world.Armory.LoadedFor(gun.WeaponId));
            }

            // Revolver: firing works all the way to empty, R starts visual + armory reload, R cancels both, and full reload finishes together.
            Assert.True(game.RangeDebug.SelectWeapon("pistol").Succeeded);
            Advance(0.5f);
            Press(KeyboardControl.KeyU);
            Advance(0.6f);
            Assert.Equal(5, world.Armory.RevolverRounds);
            Press(KeyboardControl.KeyR);
            Assert.True(world.Armory.IsReloading);
            Assert.True(arms.RevolverReloading);
            Advance(0.4f);
            Press(KeyboardControl.KeyR);
            Assert.False(world.Armory.IsReloading);
            Assert.True(arms.RevolverCancellingReload);
            Advance(1.2f);
            Assert.False(arms.RevolverReloading || arms.RevolverCancellingReload);

            Press(KeyboardControl.KeyR);
            Assert.True(arms.RevolverReloading);
            Advance(world.Weapons.Get(WeaponIds.Revolver).ReloadSeconds + 0.1f);
            Assert.False(world.Armory.IsReloading);
            Assert.False(arms.RevolverReloading);
            Assert.Equal(6, world.Armory.RevolverRounds);
        });
    }
}
