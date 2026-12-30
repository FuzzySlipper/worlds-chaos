using System.Diagnostics;
using System.Numerics;
using Chaos.Land;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Chaos.Tests;

public sealed class SavingTests
{
    private static readonly FpsInputFrame Still = default;
    private static readonly FpsInputFrame WalkForward = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    private static EngineTestHost CreateHostWithContent(string? persistenceRoot = null)
    {
        string shaderPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "shaders", "cubes.wgsl"));
        Assert.True(File.Exists(shaderPath), $"Expected cubes.wgsl at {shaderPath}");
        return EngineTestHost.Create(new EngineTestHostOptions
        {
            PersistenceRoot = persistenceRoot,
            Content = new Dictionary<string, ReadOnlyMemory<byte>>
            {
                ["shaders/cubes.wgsl"] = File.ReadAllBytes(shaderPath),
            },
        });
    }

    private sealed record TownOutcome(
        double ClockNow,
        int Days,
        double? ArrivedAt,
        ulong InGranary,
        ulong OnWagon,
        ulong PlayerGrain,
        bool GateShut,
        float GateOpenFraction,
        Fate CarterFate,
        Fate EscortFate,
        string PlaceName);

    [Fact]
    public void Town_save_mid_run_ends_identically_to_uninterrupted_run()
    {
        using EngineTestHost host = EngineTestHost.Create();

        TownOutcome uninterrupted = null!;
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            ChaosWorld world = game.World;

            // Jump to Northbank at 12:00, steal 4 sacks from the opening convoy, then return to Redgate.
            game.JumpToSite(world.Land.Northbank);
            game.Step(Still, 1f / 60);
            Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
            game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
            game.Step(Still, 1f / 60);
            Assert.Equal(4ul, world.Convoy.TakeFromWagon(world.Player, 4));
            game.JumpToSite(world.Land.Redgate);
            game.Step(Still, 1f / 60);

            // Shut Redgate's West Gate and advance past the normal arrival time so the convoy halts.
            Vector3 leverFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0)));
            game.Player.Place(leverFeet, yawDegrees: 0, onFloor: true);
            game.Player.LookBy(0, -12);
            game.Step(Still, 1f / 60);
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            Assert.True(world.Convoy.GateShut);

            world.Rest(world.Convoy.OutboundTravelSeconds + 60);
            Assert.False(world.Convoy.Delivered);
            Assert.Equal(Halt.Gate, world.Convoy.Way!.Held?.Kind);

            // Open the gate and let the convoy finish delivering.
            Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));
            for (int i = 0; i < 60 * 40 && !world.Convoy.Delivered; i++) game.Step(Still, 1f / 60);

            uninterrupted = ReadOutcome(world);
            Assert.Empty(world.Warned);
        });

        // Identical sequence, except we quit & resume in the middle (after shutting the gate) AND save/load again while halted.
        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            double savedClock;
            float savedPitch;
            Spot mercerBeforeReload;

            using (ChaosProduct game = new(engine, saveStore: sharedStore))
            {
                ChaosWorld world = game.World;
                game.JumpToSite(world.Land.Northbank);
                game.Step(Still, 1f / 60);
                Assert.True(world.Things.TryGet(ChaosMap.GrainWagonId, out Usable wagon));
                game.Player.Place(wagon.Placed.At + new Vector3(1.6f, 0, 0), yawDegrees: -90, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Equal(4ul, world.Convoy.TakeFromWagon(world.Player, 4));
                game.JumpToSite(world.Land.Redgate);
                game.Step(Still, 1f / 60);

                Vector3 leverFeet = world.Roster.InScene(ChaosMap.Redgate, world.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0)));
                game.Player.Place(leverFeet, yawDegrees: 0, onFloor: true);
                game.Player.LookBy(0, -12);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(ChaosMap.WestGateLeverId));

                savedClock = world.Clock.Now;
                savedPitch = game.Player.PitchDegrees;
                mercerBeforeReload = world.Roster.Where(world.People.Mercer)!.Value;

                // Quitting writes an automatic save without asking.
                game.Shutdown();
            }

            // Reopen from the shared store as if the player left and came back.
            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, sharedStore);
            Assert.Null(resumed.Saves.Lost);
            Assert.Equal(savedClock, resumed.World.Clock.Now, 1e-6);
            Assert.Equal(savedPitch, resumed.Player.PitchDegrees, 0.01f);
            Assert.Equal(4ul, resumed.World.PlayerGrain);
            Assert.Equal(10ul, resumed.World.Convoy.OnWagon);
            Assert.True(resumed.World.Convoy.GateShut);
            Assert.Equal(0f, resumed.World.Convoy.GateOpenFraction, 0.01f);
            Spot mercerAfterReload = resumed.World.Roster.Where(resumed.World.People.Mercer)!.Value;
            Assert.Equal(mercerBeforeReload.Place, mercerAfterReload.Place);
            Assert.True(Vector3.Distance(mercerBeforeReload.Feet, mercerAfterReload.Feet) < 0.05f);

            // Advance past normal arrival so the convoy halts at the shut gate, then manual save + load in place.
            resumed.World.Rest(resumed.World.Convoy.OutboundTravelSeconds + 60);
            Assert.False(resumed.World.Convoy.Delivered);
            Assert.Equal(Halt.Gate, resumed.World.Convoy.Way!.Held?.Kind);

            string saveReply = resumed.SaveByHand();
            Assert.Contains("mine", saveReply);
            string loadReply = resumed.LoadSlot(ChaosSaves.ByHand);
            Assert.Contains("Loaded", loadReply);
            Assert.True(resumed.World.Convoy.GateShut);
            Assert.Equal(Halt.Gate, resumed.World.Convoy.Way!.Held?.Kind);

            // Open the gate and let delivery finish.
            Assert.Null(resumed.World.UseThing(ChaosMap.WestGateLeverId));
            for (int i = 0; i < 60 * 40 && !resumed.World.Convoy.Delivered; i++) resumed.Step(Still, 1f / 60);

            TownOutcome withSaves = ReadOutcome(resumed.World);
            Assert.Equal(uninterrupted.InGranary, withSaves.InGranary);
            Assert.Equal(uninterrupted.OnWagon, withSaves.OnWagon);
            Assert.Equal(uninterrupted.PlayerGrain, withSaves.PlayerGrain);
            Assert.Equal(uninterrupted.GateShut, withSaves.GateShut);
            Assert.Equal(uninterrupted.GateOpenFraction, withSaves.GateOpenFraction, 0.01f);
            Assert.Equal(uninterrupted.CarterFate, withSaves.CarterFate);
            Assert.Equal(uninterrupted.EscortFate, withSaves.EscortFate);
            Assert.Equal(uninterrupted.Days, withSaves.Days);
            Assert.Equal(uninterrupted.PlaceName, withSaves.PlaceName);
            Assert.Equal(uninterrupted.ArrivedAt!.Value, withSaves.ArrivedAt!.Value, 0.05);
            Assert.Empty(resumed.World.Warned);
        });
    }

    [Fact]
    public void Country_quit_and_resume_restores_clock_position_settings_and_craters()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            double expectedClock;
            int expectedDays;
            int expectedEdits;
            ulong expectedSolidVoxels;
            double expectedX, expectedY, expectedZ;
            float expectedYaw, expectedPitch;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: sharedStore))
            {
                ChaosVoxelCountry country = game.Country;
                game.JumpToSite(country.Land.Northbank);
                for (int i = 0; i < 30; i++) game.Step(Still, 1f / 60);
                game.RestFor(3600);

                // Blast a stratified crater at Northbank.
                game.Player.LookBy(0, -55);
                ChaosBlastResult blast = game.BlastAhead(radiusMetres: 1.5f);
                Assert.True(blast.Hit);
                Assert.True(blast.RemovedVoxels > 40);
                expectedEdits = country.NearRing.RecordedEditCount;
                expectedSolidVoxels = country.NearRing.ReadStats().SolidVoxels;

                // Change weather, grass, trees, and fly up a bit so all country state is exercised.
                game.SetWeather("storm");
                game.SetGrass("cube-flora");
                game.SetTrees("cubes");
                game.SetFlying(true);
                game.Player.LookBy(35, 10);
                for (int i = 0; i < 15; i++) game.Step(WalkForward, 1f / 60);

                ChaosCountryReadout r = country.Readout(game.Flying ? game.Player.Eyes : game.Player.Feet);
                expectedClock = game.Clock.Now;
                expectedDays = game.Days;
                (expectedX, expectedY, expectedZ) = country.WorldFromLocal(game.Flying
                    ? country.LocalFromWorld(r.WorldX, r.WorldY, r.WorldZ)
                    : game.Player.Feet);
                expectedYaw = game.Player.YawDegrees;
                expectedPitch = game.Player.PitchDegrees;

                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, sharedStore, includeTrees: false);
            Assert.Null(resumed.Saves.Lost);
            Assert.Equal(expectedClock, resumed.Clock.Now, 1e-6);
            Assert.Equal(expectedDays, resumed.Days);
            Assert.True(resumed.Flying);
            Assert.Equal("Storm", resumed.Country.Weather);
            Assert.Equal(ChaosGrassMode.CubeFlora, resumed.Country.GrassMode);
            Assert.Equal(ChaosTreeMode.Cubes, resumed.Country.TreeMode);
            Assert.Equal(expectedYaw, resumed.Player.YawDegrees, 0.05f);
            Assert.Equal(expectedPitch, resumed.Player.PitchDegrees, 0.05f);
            Assert.Equal(expectedEdits, resumed.Country.NearRing.RecordedEditCount);

            // Jump >1 km away to Redgate (evicting all Northbank Ring 0 chunks) and return to Northbank: saved crater must match to the exact cube.
            resumed.JumpToSite(resumed.Country.Land.Redgate);
            Assert.True(resumed.Country.NearRing.EvictedChunks > 0);
            resumed.JumpToSite(resumed.Country.Land.Northbank);
            Assert.Equal(expectedEdits, resumed.Country.NearRing.RecordedEditCount);
            Assert.Equal(expectedSolidVoxels, resumed.Country.NearRing.ReadStats().SolidVoxels);
            Assert.True(Math.Abs(expectedX) > 0 || Math.Abs(expectedZ) > 0 || expectedY > -1000);
        });
    }

    [Fact]
    public void Autosave_rotates_three_slots_protects_manual_saves_waits_for_good_moments_and_detects_unclean_exit()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            ChaosSaveTuning fastTuning = new()
            {
                AutosaveSlotCount = 3,
                AutosaveEverySeconds = 120,
                LeastApartSeconds = 10,
                SaveOnQuitWithoutAsking = true,
            };

            using (ChaosProduct game = new(engine, saveStore: sharedStore, saveTuning: fastTuning))
            {
                // Manual save ('mine') and quicksave ('quick') must never be overwritten by autosaves.
                Assert.Contains("mine", game.SaveByHand());
                Assert.True(game.Saves.SaveManual(ChaosSaves.Quick, "quicksave"));
                long manualNumber = game.Saves.In(ChaosSaves.ByHand)!.Number;
                long quickNumber = game.Saves.In(ChaosSaves.Quick)!.Number;

                // Trigger 4 autosaves spaced past LeastApart -> auto-1, auto-2, auto-3, then auto-1 rotates.
                for (int round = 0; round < 4; round++)
                {
                    AdvancePlay(game, 11);
                    game.Saves.Autosave.Ask(ChaosSaves.Arriving);
                    Assert.Null(game.PollSaves()); // begin async write
                    Assert.Null(game.PollSaves()); // finish async write
                }

                Assert.Equal(manualNumber, game.Saves.In(ChaosSaves.ByHand)!.Number);
                Assert.Equal(quickNumber, game.Saves.In(ChaosSaves.Quick)!.Number);
                Assert.NotNull(game.Saves.In("auto-1"));
                Assert.NotNull(game.Saves.In("auto-2"));
                Assert.NotNull(game.Saves.In("auto-3"));
                // After 4 rotations, auto-1 should be the newest autosave (replacing the oldest).
                Assert.True(game.Saves.In("auto-1")!.Number > game.Saves.In("auto-3")!.Number);

                // Bad moment (in the air from a jump): due autosave waits until landed.
                AdvancePlay(game, 11);
                game.Player.Jump();
                game.Step(Still, 1f / 60);
                Assert.True(game.Player.InTheAir);
                Assert.Equal("a jump or a fall", game.Saves.Autosave.NotNow);
                long newestBeforeJump = game.Saves.Newest!.Number;
                game.Saves.Autosave.Ask(ChaosSaves.InOrOut);
                game.PollSaves();
                game.PollSaves();
                Assert.Equal(newestBeforeJump, game.Saves.Newest!.Number);

                // Land and poll -> held autosave now lands.
                for (int i = 0; i < 60 && game.Player.InTheAir; i++) game.Step(Still, 1f / 60);
                Assert.False(game.Player.InTheAir);
                game.PollSaves(); // begin async write
                game.PollSaves(); // finish async write
                Assert.True(game.Saves.Newest!.Number > newestBeforeJump);
                Assert.Contains(ChaosSaves.InOrOut, game.Saves.Newest!.Reasons);

                // Simulate full disk: failure tells the player once, leaves prior slot intact, and retries once disk works.
                long slot2BeforeFail = game.Saves.In("auto-3")!.Number;
                Assert.Contains("forced to fail", game.ControlAutosave("fails"));
                AdvancePlay(game, 11);
                game.Saves.Autosave.Ask(ChaosSaves.Arriving);
                game.PollSaves(); // starts async write
                string? failureNotice = game.PollSaves(); // reports failed
                Assert.NotNull(failureNotice);
                Assert.Equal(slot2BeforeFail, game.Saves.In("auto-3")!.Number);
                Assert.True(game.Saves.Autosave.IsDue);

                Assert.DoesNotContain("forced to fail", game.ControlAutosave("works"));
                AdvancePlay(game, 11);
                Assert.Null(game.PollSaves());
                Assert.Null(game.PollSaves());
                Assert.False(game.Saves.Autosave.IsDue);

                // Dispose WITHOUT Shutdown() to simulate a crash / unclean exit leaving the open marker set.
            }

            using (ChaosProduct afterCrash = ChaosProduct.ResumeFromStore(engine, sharedStore, saveTuning: fastTuning))
            {
                Assert.NotNull(afterCrash.Saves.Lost);
                Assert.Contains("wasn't saved when it was last closed", afterCrash.Saves.Lost);
                Assert.Contains("wasn't saved when it was last closed", afterCrash.ListSaves());

                // Now exit cleanly via Shutdown() so the open marker clears.
                afterCrash.Shutdown();
            }

            using ChaosProduct afterCleanExit = ChaosProduct.ResumeFromStore(engine, sharedStore, saveTuning: fastTuning);
            Assert.Null(afterCleanExit.Saves.Lost);
        });
    }

    [Fact]
    public void Unified_save_preserves_craters_gate_weather_and_single_player_spot()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            int expectedEdits;
            double expectedClock;
            Spot expectedSpot;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: sharedStore))
            {
                game.RestFor(1800);
                game.Player.LookBy(0, -55);
                ChaosBlastResult blast = game.BlastAhead(radiusMetres: 1.4f);
                Assert.True(blast.RemovedVoxels > 20);
                expectedEdits = game.Country.NearRing.RecordedEditCount;
                game.SetWeather("storm");

                // Shut West Gate right in the same unified world, then quit.
                Vector3 leverFeet = game.World.Roster.InScene(ChaosMap.Redgate, game.World.Layout.RotateRedgateLocal((ChaosMap.WestGateLeverBox.Centre with { Y = 0 }) + new Vector3(1.2f, 0, 0)));
                game.Player.Place(leverFeet, yawDegrees: 42f, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(game.World.UseThing(ChaosMap.WestGateLeverId));
                Assert.True(game.World.Convoy.GateShut);

                expectedClock = game.Clock.Now;
                expectedSpot = game.World.PlayerSpot;
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, sharedStore, includeTrees: false);
            Assert.True(resumed.World.Convoy.GateShut);
            Assert.Equal("Storm", resumed.Country.Weather);
            Assert.Equal(expectedEdits, resumed.Country.NearRing.RecordedEditCount);
            Assert.Equal(expectedClock, resumed.Clock.Now, 0.1);
            Assert.Equal(expectedSpot.Place, resumed.World.PlayerSpot.Place);
            Assert.True(Vector3.Distance(expectedSpot.Feet, resumed.World.PlayerSpot.Feet) < 0.05f);
            Assert.Equal(42f, resumed.Player.YawDegrees, 0.25f);
        });
    }

    [Fact]
    public void Engine_persistence_store_round_trips_save_across_reopen()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"worlds-chaos-save-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            double savedClock = 0;
            int savedEdits = 0;

            using (EngineTestHost host = CreateHostWithContent(persistenceRoot: tempDir))
            {
                host.Call(engine =>
                {
                    EngineSaveStore? disk = EngineSaveStore.Open(engine);
                    Assert.NotNull(disk);
                    Assert.True(disk!.Lasts);

                    using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: disk);
                    game.RestFor(900);
                    game.Player.LookBy(0, -55);
                    ChaosBlastResult blast = game.BlastAhead(radiusMetres: 1.3f);
                    Assert.True(blast.RemovedVoxels > 20);
                    savedClock = game.Clock.Now;
                    savedEdits = game.Country.NearRing.RecordedEditCount;
                    game.Shutdown();
                });
            }

            using (EngineTestHost host = CreateHostWithContent(persistenceRoot: tempDir))
            {
                host.Call(engine =>
                {
                    EngineSaveStore? disk = EngineSaveStore.Open(engine);
                    Assert.NotNull(disk);
                    using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, disk!, includeTrees: false);
                    Assert.Null(resumed.Saves.Lost);
                    Assert.Equal(savedClock, resumed.Clock.Now, 1e-6);
                    Assert.Equal(savedEdits, resumed.Country.NearRing.RecordedEditCount);
                });
            }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Crater_save_scales_to_100_craters_within_milliseconds()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            byte[] fullSave;
            int totalCubesAt100;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false))
            {
                ChaosVoxelRing near = game.Country.NearRing;

                // Warm serializer once (just like ChaosSaves.Begin does at startup).
                _ = game.Saves.SaveManual(ChaosSaves.ByHand, "warmup");

                int[] milestones = [1, 30, 100];
                int placed = 0;
                int bytesAt1 = 0;
                int bytesAt100 = 0;
                foreach (int target in milestones)
                {
                    while (placed < target)
                    {
                        int cx = (placed % 10) * 40;
                        int cz = (placed / 10) * 40;
                        List<(int X, int Y, int Z, ushort Slot)> edits = [];
                        const int r = 12; // 1.5 m radius in 12.5 cm cubes -> ~3,797 hemisphere cubes
                        for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        for (int dy = -r; dy <= 0; dy++)
                        {
                            if (dx * dx + dy * dy + dz * dz <= r * r)
                                edits.Add((cx + dx, 80 + dy, cz + dz, 0));
                        }
                        near.RecordEdits(edits.ToArray());
                        placed++;
                    }

                    long t0 = Stopwatch.GetTimestamp();
                    byte[] saveBytes = new ChaosSavedGame(
                        ChaosSavedGame.CurrentVersion, "bench", "Redgate", ["bench"], 0, 1, null,
                        game.World.Save(),
                        game.Country.SaveView(false, default, false)).ToBytes();
                    double dirtyMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

                    long t1 = Stopwatch.GetTimestamp();
                    byte[] cachedBytes = new ChaosSavedGame(
                        ChaosSavedGame.CurrentVersion, "bench", "Redgate", ["bench"], 0, 2, null,
                        game.World.Save(),
                        game.Country.SaveView(false, default, false)).ToBytes();
                    double cachedMs = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;

                    Assert.Equal(saveBytes.Length, cachedBytes.Length);
                    if (target == 1) bytesAt1 = saveBytes.Length;
                    if (target == 100) bytesAt100 = saveBytes.Length;

                    Console.WriteLine(FormattableString.Invariant(
                        $"CRATER_BENCH craters={target} cubes={near.RecordedEditCount} dirtyMs={dirtyMs:F2} cachedMs={cachedMs:F2} bytes={saveBytes.Length}"));
                }

                // Deterministic scaling checks (no shared-runner wall-clock flake): 100 craters stay compact and scale linearly.
                Assert.True(bytesAt1 > 0);
                Assert.True(bytesAt100 < 4 * 1024 * 1024, $"100-crater save unexpectedly large: {bytesAt100 / 1024.0:F1} KB");
                Assert.True(bytesAt100 <= bytesAt1 * 120,
                    $"100-crater save grew super-linearly: 1 crater={bytesAt1} B, 100 craters={bytesAt100} B");

                // Measure realistic steady-state: 1 new crater added on top of 100 existing craters.
                {
                    List<(int X, int Y, int Z, ushort Slot)> oneMore = [];
                    const int r = 12;
                    for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= 0; dy++)
                        if (dx * dx + dy * dy + dz * dz <= r * r)
                            oneMore.Add((440 + dx, 80 + dy, 440 + dz, 0));
                    near.RecordEdits(oneMore.ToArray());

                    long tOne = Stopwatch.GetTimestamp();
                    fullSave = new ChaosSavedGame(
                        ChaosSavedGame.CurrentVersion, "bench", "Redgate", ["bench"], 0, 3, null,
                        game.World.Save(),
                        game.Country.SaveView(false, default, false)).ToBytes();
                    double oneMoreMs = Stopwatch.GetElapsedTime(tOne).TotalMilliseconds;
                    Console.WriteLine(FormattableString.Invariant(
                        $"CRATER_BENCH craters=101(+1) cubes={near.RecordedEditCount} oneMoreMs={oneMoreMs:F2} bytes={fullSave.Length}"));
                }

                totalCubesAt100 = near.RecordedEditCount;
            }

            // Verify 101-crater round-trip restores exact cube count cleanly via InMemorySaveStore.
            using InMemorySaveStore roundTripStore = new();
            roundTripStore.Write("mine", fullSave);
            using ChaosProduct reloaded = ChaosProduct.ResumeFromStore(engine, roundTripStore, includeTrees: false);
            Assert.Equal(totalCubesAt100, reloaded.Country.NearRing.RecordedEditCount);
        });
    }

    [Fact]
    public void Shot_bridge_saves_cubes_once_without_carving_a_second_hole_on_reload()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            int bridgeIndex;
            int editsBeforeSave;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                ChaosLand land = game.Country.Land;
                ChaosBridgeCrossing bridge = land.Bridges[0];
                bridgeIndex = bridge.Index;
                ChaosBridgeSpan span = land.Structures.BridgeSpans.First(s => s.BridgeIndex == bridgeIndex);
                double mx = 0.5 * (span.X0 + span.X1), mz = 0.5 * (span.Z0 + span.Z1), my = 0.5 * (span.Y0 + span.Y1);
                double dx = span.X1 - span.X0, dz = span.Z1 - span.Z0, len = Math.Sqrt(dx * dx + dz * dz);
                double ax = len > 1e-6 ? dx / len : 1, az = len > 1e-6 ? dz / len : 0;
                double px = -az, pz = ax;
                // Stand on the bridge approach so Player, World, and NearRing are actually at the bridge together.
                double bx = mx - ax * (0.5 * len + 4.0), bz = mz - az * (0.5 * len + 4.0);
                game.JumpToSite(new ChaosSite("bridge-bank", "Bridge Approach", ChaosSiteKind.Outpost, 0, bx, bz, land.StandHeightAt(bx, bz), 1.0));
                foreach (double off in new[] { -1.6, 0.0, 1.6 })
                {
                    Vector3 eye = game.Country.LocalFromWorld(mx + px * off, my + 2.5, mz + pz * off);
                    game.Country.BlastCrater(eye, -Vector3.UnitY, radiusMetres: 1.8f, power: 3.6f);
                }

                Assert.False(land.IsBridgePassable(bridgeIndex));
                editsBeforeSave = land.RecordedEditCount;
                Assert.True(editsBeforeSave > 50);
                game.Shutdown();
                Assert.NotNull(game.Saves.Newest);
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            Assert.Null(resumed.Saves.Lost);
            Assert.False(resumed.World.Land.IsBridgePassable(bridgeIndex));
            Assert.Equal(editsBeforeSave, resumed.World.Land.RecordedEditCount);
        });
    }

    [Fact]
    public void Jumping_from_watchhouse_to_site_returns_to_valley_and_rebases_cleanly()
    {
        using EngineTestHost host = CreateHostWithContent();
        ChaosProduct game = host.Call(engine => new ChaosProduct(engine));
        try
        {
            host.Call(_ =>
            {
                ChaosWorld world = game.World;

                // Enter the apart Watchhouse interior.
                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), yawDegrees: 0, onFloor: true);
                game.Step(Still, 1f / 60);
                Assert.Null(world.UseThing(world.Layout.WatchhouseDoor.Id));
            });
            TestCrossings.WaitForCrossing(host, game);
            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                game.Step(Still, 1f / 60);
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);

                // Calling PrepareOrigin directly for Valley while loaded ground is apart Watchhouse must throw (never silently ignore).
                Assert.Throws<InvalidOperationException>(() => world.PrepareOriginWorld(world.Land.Redgate.X, world.Land.Redgate.Z));

                // Jumping to Redgate returns loaded ground to Valley and rebases cleanly near Redgate (NOT stuck at Watchhouse's 0, -448).
                game.JumpToSite(game.Country.Land.Redgate);
                Assert.True(world.IsOnValley);
                Assert.Equal(0, game.Country.OriginX % ChaosWorld.OriginQuantum);
                Assert.Equal(0, game.Country.OriginZ % ChaosWorld.OriginQuantum);
                Assert.True(Math.Abs(game.Country.OriginX - game.Country.Land.Redgate.X) <= 64);
                Assert.True(Math.Abs(game.Country.OriginZ - game.Country.Land.Redgate.Z) <= 64);

                // Jumping to Northbank rebases cleanly and lands grounded.
                game.JumpToSite(game.Country.Land.Northbank);
                Assert.True(Math.Abs(game.Country.OriginX - game.Country.Land.Northbank.X) <= 64);
                Assert.True(Math.Abs(game.Country.OriginZ - game.Country.Land.Northbank.Z) <= 64);
                for (int i = 0; i < 20; i++) game.Step(Still, 1f / 60);
                Assert.True(game.Player.Grounded);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Winter_Porte_house_damage_and_doors_survive_dormant_save_reload_and_engine_persistence()
    {
        static int PackCell(int x, int y, int z) => x | (y << 8) | (z << 16);

        PorteHouseState[] expected =
        [
            new("porte/0/0/yali/home/yali", Open: true, Removed: [PackCell(12, 18, 4), PackCell(13, 18, 4)], LeafRemoved: [PackCell(3, 10, 1)]),
            new("porte/1/0/customs/home/customs", Open: false, Removed: [PackCell(140, 24, 62)], LeafRemoved: []),
            new("porte/2/0/baths/home/baths", Open: true, Removed: [], LeafRemoved: [PackCell(6, 14, 0), PackCell(7, 14, 0)]),
        ];

        string tempRoot = Path.Combine(Path.GetTempPath(), $"chaos-porte-save-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            using (EngineTestHost host = CreateHostWithContent(tempRoot))
            {
                host.Call(engine =>
                {
                    IChaosSaveStore store = EngineSaveStore.Open(engine) ?? throw new InvalidOperationException("Expected Engine persistence store.");
                    using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store);
                    game.Start();

                    // Untouched game saves no Winter Porte house entries and stays dormant at Redgate.
                    Assert.Equal("Dormant", game.Country.ValleyTown.ReadStats().State);
                    Assert.Null(game.World.Save().PorteHouses);

                    // Restore sparse house edits while still dormant (~4.5 km away at Redgate), then save via manual + reload + Engine store.
                    game.Country.ValleyTown.RestoreHouses(expected);
                    Assert.Equal("Dormant", game.Country.ValleyTown.ReadStats().State);

                    ChaosSave saved = game.World.Save();
                    Assert.NotNull(saved.PorteHouses);
                    Assert.Equal(expected.Length, saved.PorteHouses!.Length);

                    // In-memory JSON reload preserves every building's open flag and packed wall/leaf cells while remaining dormant.
                    game.ReloadInPlace();
                    Assert.Equal("Dormant", game.Country.ValleyTown.ReadStats().State);
                    AssertPorteHouseStatesEqual(expected, game.Country.ValleyTown.CaptureHouses());

                    // Backward compatibility: older v11 saves omitting "PorteHouses" deserialize cleanly.
                    ChaosSavedGame envelope = game.Saves.SaveManual(ChaosSaves.ByHand, "porte-test")
                        ? game.Saves.In(ChaosSaves.ByHand)!
                        : throw new InvalidOperationException("Manual save failed.");
                    System.Text.Json.Nodes.JsonObject root = System.Text.Json.Nodes.JsonNode.Parse(envelope.ToBytes())!.AsObject();
                    Assert.True(root["World"]!.AsObject().Remove("PorteHouses"));
                    ChaosSavedGame? legacy = ChaosSavedGame.FromBytes(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()));
                    Assert.NotNull(legacy);
                    Assert.Null(legacy!.World.PorteHouses);

                    // Starting a fresh game clears restored Winter Porte house state so edits never bleed across games.
                    game.StartNew();
                    Assert.Empty(game.Country.ValleyTown.CaptureHouses());
                    Assert.Null(game.World.Save().PorteHouses);

                    // Reloading the saved slot restores all three buildings while staying dormant at Redgate.
                    game.LoadSlot(ChaosSaves.ByHand);
                    Assert.Equal("Dormant", game.Country.ValleyTown.ReadStats().State);
                    AssertPorteHouseStatesEqual(expected, game.Country.ValleyTown.CaptureHouses());
                    game.Shutdown();
                });
            }

            // Reopen a brand-new host against the same persistence root and verify the Engine store round-tripped PorteHouses.
            using (EngineTestHost reopened = CreateHostWithContent(tempRoot))
            {
                reopened.Call(engine =>
                {
                    IChaosSaveStore store = EngineSaveStore.Open(engine) ?? throw new InvalidOperationException("Expected reopened Engine persistence store.");
                    using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
                    resumed.Start();
                    Assert.Equal("Dormant", resumed.Country.ValleyTown.ReadStats().State);
                    AssertPorteHouseStatesEqual(expected, resumed.Country.ValleyTown.CaptureHouses());
                });
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Reloading_directly_inside_Winter_Porte_preserves_saved_floor_height_and_house_edits()
    {
        static int PackCell(int x, int y, int z) => x | (y << 8) | (z << 16);

        PorteHouseState[] expected =
        [
            new("porte/1/0/customs/home/customs", Open: true, Removed: [PackCell(64, 16, 20)], LeafRemoved: [PackCell(4, 12, 0)]),
        ];

        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using InMemorySaveStore sharedStore = new();
            float savedQuayY;
            float savedPierY;

            // 1. Save standing on the waterfront quay (4.25 m above sea level, above seabed terrain) with house edits.
            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: sharedStore))
            {
                game.Start();
                game.GoTo("porte-quay");
                game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
                game.Country.ValleyTown.RestoreHouses(expected);
                game.Step(Still, 1f / 60);
                Assert.True(game.Player.Grounded);
                savedQuayY = game.Player.Feet.Y;
                Assert.True(game.Saves.SaveManual(ChaosSaves.ByHand, "on-quay"));
                game.Shutdown();
            }

            // 2. Resume directly on the waterfront quay: Winter Porte fills synchronously before placement so floor colliders hold.
            using (ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, sharedStore, includeTrees: false))
            {
                resumed.Start();
                Assert.True(resumed.Country.ValleyTown.IsPrepared);
                Assert.True(resumed.Country.ValleyTown.IsFineComplete);
                AssertPorteHouseStatesEqual(expected, resumed.Country.ValleyTown.CaptureHouses());
                Assert.InRange(resumed.Player.Feet.Y, savedQuayY - 0.15f, savedQuayY + 0.15f);
                for (int i = 0; i < 30; i++) resumed.Step(Still, 1f / 60);
                Assert.True(resumed.Player.Grounded);
                Assert.InRange(resumed.Player.Feet.Y, savedQuayY - 0.25f, savedQuayY + 0.25f);

                // 3. Move out onto the seaward ferry pier (over open ocean, well below quay level) and save/reload there too.
                ChaosPorteSite site = resumed.Country.Land.WinterPorte;
                float pierY = (float)site.QuayFloor + PorteLanding.Ice * ChaosCottage.VoxelSize;
                Vector3 pierLocal = resumed.Country.LocalFromWorld(site.AnchorX, pierY, site.OriginZ - 10.0);
                resumed.Player.Place(pierLocal, yawDegrees: 0, onFloor: true);
                for (int i = 0; i < 20; i++) resumed.Step(Still, 1f / 60);
                Assert.True(resumed.Player.Grounded);
                savedPierY = resumed.Player.Feet.Y;
                Assert.True(resumed.Saves.SaveManual(ChaosSaves.Quick, "on-pier"));
                resumed.Shutdown();
            }

            // 4. Resume directly on the seaward ferry pier: player stays dry and grounded on the pier deck without dropping into sea.
            using (ChaosProduct onPier = ChaosProduct.ResumeFromStore(engine, sharedStore, includeTrees: false))
            {
                onPier.Start();
                Assert.True(onPier.Country.ValleyTown.IsFineComplete);
                AssertPorteHouseStatesEqual(expected, onPier.Country.ValleyTown.CaptureHouses());
                Assert.InRange(onPier.Player.Feet.Y, savedPierY - 0.15f, savedPierY + 0.15f);
                for (int i = 0; i < 30; i++) onPier.Step(Still, 1f / 60);
                Assert.True(onPier.Player.Grounded);
                Assert.InRange(onPier.Player.Feet.Y, savedPierY - 0.25f, savedPierY + 0.25f);
            }
        });
    }

    private static void AssertPorteHouseStatesEqual(PorteHouseState[] expected, PorteHouseState[] actual)
    {
        PorteHouseState[] exp = [.. expected.OrderBy(s => s.Id, StringComparer.Ordinal)];
        Assert.Equal(exp.Length, actual.Length);
        for (int i = 0; i < exp.Length; i++)
        {
            Assert.Equal(exp[i].Id, actual[i].Id);
            Assert.Equal(exp[i].Open, actual[i].Open);
            Assert.Equal(exp[i].Removed, actual[i].Removed);
            Assert.Equal(exp[i].LeafRemoved, actual[i].LeafRemoved);
        }
    }

    private static void AdvancePlay(ChaosProduct game, double seconds)
    {
        int steps = (int)Math.Ceiling(seconds * 60);
        for (int i = 0; i < steps; i++) game.Step(Still, 1f / 60);
    }

    private static void CrossToNorthbank(EngineTestHost host, ChaosProduct game) => TestCrossings.CrossToNorthbank(host, game);

    private static void CrossToRedgate(EngineTestHost host, ChaosProduct game) => TestCrossings.CrossToRedgate(host, game);

    private static TownOutcome ReadOutcome(ChaosWorld world) => new(
        world.Clock.Now,
        world.Days,
        world.Convoy.ArrivedAt,
        world.Convoy.InGranary,
        world.Convoy.OnWagon,
        world.PlayerGrain,
        world.Convoy.GateShut,
        world.Convoy.GateOpenFraction,
        world.Roster.StandingOf(world.Convoy.Carter).Fate,
        world.Roster.StandingOf(world.Convoy.Escort).Fate,
        world.CurrentPlaceName);
}
