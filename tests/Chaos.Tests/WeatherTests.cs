using System.Numerics;
using Chaos.Land;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;
using RustyWorlds.Weather;

namespace Chaos.Tests;

public sealed class WeatherTests
{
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

    [Fact]
    public void Approaching_storm_appears_in_forecast_arrives_over_redgate_and_passes_with_lightning()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            ChaosWeather weather = country.WeatherSystem;
            ChaosSite redgate = country.Land.Redgate;

            // Start from clear fine weather so the approaching storm front is isolated cleanly.
            game.SetWeather("fine");
            double t0 = country.Clock.Now;
            Assert.Equal(0f, weather.At(redgate.X, redgate.Z, t0).Air.Rain, 0.01f);

            // Call an approaching storm front over the horizon (arrives in ~30 min).
            Front storm = weather.CallApproachingStorm(redgate.X, redgate.Z, t0, arrivesInSeconds: 1800, radiusMetres: 2200, speedMetresPerHour: 6000, lastsHours: 2.5);
            Assert.Equal(ChaosWeather.Storm.Name, storm.Kind.Name);

            // Right now it is still dry at Redgate, and the forecast shows the storm coming over the horizon.
            Assert.Equal(0f, weather.At(redgate.X, redgate.Z, t0).Air.Rain, 0.01f);
            IReadOnlyList<Stay> coming = weather.Forecast(redgate.X, redgate.Z, t0, 4 * ChaosWeather.HourSeconds, covers: 0.2);
            Stay incoming = Assert.Single(coming, s => s.Front.Id == storm.Id);
            Assert.True(incoming.From > t0, $"Expected storm to arrive after {t0}, got {incoming.From}");
            Assert.True(incoming.Until > incoming.From);

            // Rest into the middle of the storm: heavy rain, wet ground, Storm kind, and lightning strikes.
            double midStorm = (incoming.From + incoming.Until) / 2;
            game.RestFor(midStorm - t0);
            Outside inStorm = weather.At(redgate.X, redgate.Z, country.Clock.Now);
            Assert.Equal(ChaosWeather.Storm.Name, inStorm.Kind?.Name);
            Assert.True(inStorm.Air.Rain >= 6.0f, $"Expected heavy storm rain >= 6 mm/h, got {inStorm.Air.Rain}");
            Assert.True(inStorm.Air.Wet > 0.1f, $"Expected wet ground in storm, got {inStorm.Air.Wet}");

            List<Strike> strikes = [];
            weather.Lightning.Between(redgate.X, redgate.Z, 8_000, incoming.From, incoming.Until, strikes);
            Assert.NotEmpty(strikes);

            // Rest past the storm's passage: rain stops while ground stays damp from the downpour.
            game.RestFor((incoming.Until + 600) - country.Clock.Now);
            Outside afterStorm = weather.At(redgate.X, redgate.Z, country.Clock.Now);
            Assert.Equal(0f, afterStorm.Air.Rain, 0.01f);
            Assert.True(afterStorm.Air.Wet > 0.05f, $"Expected damp ground after downpour, got {afterStorm.Air.Wet}");
        });
    }

    [Fact]
    public void Two_carts_at_one_fork_rain_washes_earlier_tracks_while_later_tracks_remain_and_survives_save_in_rain()
    {
        using EngineTestHost host = CreateHostWithContent();

        IReadOnlyList<TrackReading> baselineTracks = null!;
        double forkX = 0, forkZ = 0;

        // Run A: uninterrupted pass through the downpour.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            ChaosWeather weather = country.WeatherSystem;
            forkX = country.Land.Redgate.X + 40;
            forkZ = country.Land.Redgate.Z - 40;

            game.SetWeather("fine");
            double t0 = country.Clock.Now;

            // Cart 1 crosses the fork on the left road before the downpour.
            weather.LeaveWheelTrack("left-road-cart", forkX, forkZ, t0);

            // Storm front arrives over the fork, drops > 2 mm, and passes.
            Front storm = weather.CallApproachingStorm(forkX, forkZ, t0, arrivesInSeconds: 1800, radiusMetres: 2200, speedMetresPerHour: 6000, lastsHours: 2.5);
            Stay stay = Assert.Single(weather.Forecast(forkX, forkZ, t0, 4 * ChaosWeather.HourSeconds, covers: 0.2), s => s.Front.Id == storm.Id);

            // Jump to clear sunshine just after the downpour; Cart 2 takes the right road at the same fork.
            double tAfterRain = stay.Until + 300;
            game.RestFor(tAfterRain - t0);
            Assert.Equal(0f, weather.At(forkX, forkZ, country.Clock.Now).Air.Rain, 0.01f);
            weather.LeaveWheelTrack("right-road-cart", forkX, forkZ, country.Clock.Now);

            // Scout inspects the fork 10 minutes later in sunshine on wet ground.
            game.RestFor(600);
            Assert.Equal(0f, weather.At(forkX, forkZ, country.Clock.Now).Air.Rain, 0.01f);
            Assert.True(weather.At(forkX, forkZ, country.Clock.Now).Air.Wet > 0.05f);

            baselineTracks = weather.InspectTracks(country.Clock.Now)
                .Where(t => t.Trace.What is "left-road-cart" or "right-road-cart").ToList();
            TrackReading survivor = Assert.Single(baselineTracks);
            Assert.Equal("right-road-cart", survivor.Trace.What);
            Assert.True(survivor.Remaining > 0.9f);
            Assert.Equal(0.0, survivor.RainSinceMm ?? -1, 0.01);
            Assert.Contains("right-road-cart", game.InspectTracks());
            Assert.DoesNotContain("left-road-cart", game.InspectTracks());
        });

        // Run B: save in the middle of the rain, close, resume, jump straight to post-rain + scout arrival.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double tAfterRain;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                ChaosVoxelCountry country = game.Country;
                ChaosWeather weather = country.WeatherSystem;
                game.SetWeather("fine");
                double t0 = country.Clock.Now;

                weather.LeaveWheelTrack("left-road-cart", forkX, forkZ, t0);
                Front storm = weather.CallApproachingStorm(forkX, forkZ, t0, arrivesInSeconds: 1800, radiusMetres: 2200, speedMetresPerHour: 6000, lastsHours: 2.5);
                Stay stay = Assert.Single(weather.Forecast(forkX, forkZ, t0, 4 * ChaosWeather.HourSeconds, covers: 0.2), s => s.Front.Id == storm.Id);
                tAfterRain = stay.Until + 300;

                // Rest into the pouring rain and quit/save there!
                double midRain = (stay.From + stay.Until) / 2;
                game.RestFor(midRain - t0);
                Assert.True(weather.At(forkX, forkZ, country.Clock.Now).Air.Rain >= 6.0f);
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            ChaosWeather resumedWeather = resumed.Country.WeatherSystem;
            Assert.True(resumedWeather.At(forkX, forkZ, resumed.Clock.Now).Air.Rain >= 6.0f);

            resumed.RestFor(tAfterRain - resumed.Clock.Now);
            resumedWeather.LeaveWheelTrack("right-road-cart", forkX, forkZ, resumed.Clock.Now);
            resumed.RestFor(600);

            IReadOnlyList<TrackReading> resumedTracks = resumedWeather.InspectTracks(resumed.Clock.Now)
                .Where(t => t.Trace.What is "left-road-cart" or "right-road-cart").ToList();
            TrackReading survivor = Assert.Single(resumedTracks);
            Assert.Equal(baselineTracks[0].Trace.What, survivor.Trace.What);
            Assert.Equal(baselineTracks[0].Remaining, survivor.Remaining, 0.001f);
            Assert.Equal(baselineTracks[0].RainSinceMm!.Value, survivor.RainSinceMm!.Value, 0.001);
        });
    }

    [Fact]
    public void Pushing_storm_away_keeps_fork_dry_so_both_tracks_survive()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            ChaosWeather weather = country.WeatherSystem;
            double forkX = country.Land.Redgate.X + 40;
            double forkZ = country.Land.Redgate.Z - 40;

            game.SetWeather("fine");
            double t0 = country.Clock.Now;

            weather.LeaveWheelTrack("left-road-cart", forkX, forkZ, t0);
            Front storm = weather.CallApproachingStorm(forkX, forkZ, t0, arrivesInSeconds: 1800, radiusMetres: 2200, speedMetresPerHour: 6000, lastsHours: 2.5);
            Stay planned = Assert.Single(weather.Forecast(forkX, forkZ, t0, 4 * ChaosWeather.HourSeconds, covers: 0.2), s => s.Front.Id == storm.Id);

            // Push the approaching storm hard to the north so it misses the fork completely.
            string pushMsg = weather.TogglePush(forkX, forkZ, t0, new Vector2(0, -18_000));
            Assert.Contains("Pushing", pushMsg);
            Assert.True(weather.IsPushing);

            // Advance past the original storm window; fork stays dry, Cart 2 crosses, then scout inspects.
            game.RestFor((planned.Until + 300) - t0);
            Assert.Equal(0.0, weather.Skies.Fell(forkX, forkZ, t0, country.Clock.Now) ?? -1, 0.05);
            weather.LeaveWheelTrack("right-road-cart", forkX, forkZ, country.Clock.Now);
            game.RestFor(600);

            IReadOnlyList<TrackReading> tracks = weather.InspectTracks(country.Clock.Now)
                .Where(t => t.Trace.What is "left-road-cart" or "right-road-cart").ToList();
            Assert.Equal(2, tracks.Count);
            Assert.Contains(tracks, t => t.Trace.What == "left-road-cart");
            Assert.Contains(tracks, t => t.Trace.What == "right-road-cart");

            // Stopping the push ends it cleanly.
            string stopMsg = weather.TogglePush(forkX, forkZ, country.Clock.Now, new Vector2(0, -18_000));
            Assert.Contains("Stopped pushing", stopMsg);
            Assert.False(weather.IsPushing);
        });
    }

    [Fact]
    public void Land_weather_generates_deterministic_fronts_from_seed_across_days()
    {
        using EngineTestHost host = CreateHostWithContent();
        double startClock = 12 * ChaosWeather.HourSeconds;

        string[] firstRun = null!;
        host.Call(engine =>
        {
            ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
            ChaosSite redgate = land.Redgate;
            ChaosWeather weather = new(engine, land, ChaosVoxelCountry.DefaultSeed);
            IReadOnlyList<Stay> stays = weather.Forecast(redgate.X, redgate.Z, startClock, 72 * ChaosWeather.HourSeconds, covers: 0.1);
            Assert.NotEmpty(stays);
            firstRun = [.. stays.Select(s => $"{s.Front.Id}@{s.From:F1}..{s.Until:F1}")];
        });

        host.Call(engine =>
        {
            ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
            ChaosSite redgate = land.Redgate;
            ChaosWeather weather = new(engine, land, ChaosVoxelCountry.DefaultSeed);
            IReadOnlyList<Stay> stays = weather.Forecast(redgate.X, redgate.Z, startClock, 72 * ChaosWeather.HourSeconds, covers: 0.1);
            string[] secondRun = [.. stays.Select(s => $"{s.Front.Id}@{s.From:F1}..{s.Until:F1}")];
            Assert.Equal(firstRun, secondRun);
        });
    }

    [Fact]
    public void Storm_lightning_emits_audible_thunder_claps_with_distance_tiers()
    {
        // Distance tiers and attenuation curve match Crossroads' DownpourThunder.
        Assert.Equal(0, ChaosAtmosphere.ThunderTier(400));
        Assert.Equal(1, ChaosAtmosphere.ThunderTier(2000));
        Assert.Equal(2, ChaosAtmosphere.ThunderTier(8000));
        Assert.True(ChaosAtmosphere.ThunderLoudness(400) > ChaosAtmosphere.ThunderLoudness(4000));
        Assert.True(ChaosAtmosphere.ThunderLoudness(4000) > ChaosAtmosphere.ThunderLoudness(12000));
        Assert.Equal(0f, ChaosAtmosphere.ThunderLoudness(15000));

        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosVoxelCountry country = game.Country;
            Assert.True(country.Atmosphere.HasThunderAudio);

            game.SetWeather("storm");
            ChaosSite redgate = country.Land.Redgate;
            Front dummy = new("trial-storm", ChaosWeather.Storm, 0, 1, [new(0, 0, 0), new(0, 0, 0)], 1);
            // Queue a strike 500 m ahead; sound travels ~343 m/s so the clap arrives in ~1.46 s of play.
            country.WeatherSystem.Thunder.Add(new Strike(dummy, country.Clock.Now, redgate.X + 500, redgate.Z, 0.5));

            for (int i = 0; i < 150 && country.Atmosphere.TotalThunderPlayed == 0; i++)
            {
                game.Step(default, 1f / 60f);
                country.Step(game.Player.Feet, playSeconds: 1f / 60f);
            }

            Assert.True(country.Atmosphere.TotalThunderPlayed >= 1, "Expected audible thunder clap to emit after sound delay.");
            Assert.True(country.Atmosphere.ActiveThunderCount >= 1);

            country.Atmosphere.HushThunder();
            Assert.Equal(0, country.Atmosphere.ActiveThunderCount);
        });
    }

    [Fact]
    public void Weather_holds_in_redgate_and_northbank_with_granary_roof_and_watchhouse_shelter()
    {
        using EngineTestHost host = CreateHostWithContent();
        ChaosProduct game = host.Call(engine => ChaosProduct.CreateCountry(engine, includeTrees: false));
        try
        {
            FpsInputFrame still = default;
            FpsInputFrame ahead = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                ChaosVoxelCountry country = game.Country;

                // Storm holds directly in Redgate town square (open sky).
                game.SetWeather("storm");
                country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);
                Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
                Assert.False(world.IsUnderRoof);
                Assert.Equal("Storm", country.Atmosphere.WeatherName);
                Assert.True(country.Atmosphere.LastAir.Rain >= 8f);
                Assert.False(country.Atmosphere.IsIndoors);
                Assert.False(country.Atmosphere.IsUnderRoof);

                // Walk into Redgate Granary: roof shelters from falling rain particles while storm stays active outside.
                Vector3 granaryApproach = world.Layout.RotateRedgateLocal(new Vector3(4.5f, 0, -4));
                float intoGranaryYaw = world.Layout.RotateRedgateYaw(MathF.PI / 2) * (180f / MathF.PI);
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, granaryApproach), yawDegrees: intoGranaryYaw, onFloor: true);
                for (int i = 0; i < 60; i++)
                {
                    game.Step(ahead, 1f / 60f);
                    country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);
                }
                Assert.Equal(ChaosMap.Granary, world.PlayerSpot.Place);
                Assert.True(world.IsUnderRoof);
                Assert.True(country.Atmosphere.IsUnderRoof);
                Assert.Equal("Storm", country.Atmosphere.WeatherName);

                // Enter the Watchhouse interior: weather is hushed indoors, then immediately restored on exit.
                Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet + Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
                game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), yawDegrees: 0, onFloor: true);
                game.Step(still, 1f / 60f);
                Assert.Null(world.UseThing(world.Layout.WatchhouseDoor.Id));
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                ChaosVoxelCountry country = game.Country;
                game.Step(still, 1f / 60f);
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.True(country.Atmosphere.IsIndoors);

                Vector3 exitFeet = world.Roster.InScene(ChaosMap.Watchhouse, ChaosMap.WatchhouseExit.At.Feet);
                game.Player.Place(exitFeet + new Vector3(0, 0, 1.0f), yawDegrees: 0, onFloor: true);
                game.Step(still, 1f / 60f);
                Assert.Null(world.UseThing(ChaosMap.WatchhouseExit.Id));
            });

            TestCrossings.WaitForCrossing(host, game);

            host.Call(_ =>
            {
                ChaosWorld world = game.World;
                ChaosVoxelCountry country = game.Country;
                game.Step(still, 1f / 60f);
                country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);
                Assert.Equal(ChaosMap.Redgate, world.PlayerSpot.Place);
                Assert.False(country.Atmosphere.IsIndoors);
                Assert.Equal("Storm", country.Atmosphere.WeatherName);
                Assert.True(country.Atmosphere.LastAir.Rain >= 8f);

                // Weather holds in Northbank too.
                game.JumpToSite(country.Land.Northbank);
                game.SetWeather("rain");
                country.Step(game.Player.Feet, playSeconds: 1f / 60f, underRoof: world.IsUnderRoof);
                Assert.Equal(ChaosMap.Northbank, world.PlayerSpot.Place);
                Assert.Equal("Rain", country.Atmosphere.WeatherName);
                Assert.True(country.Atmosphere.LastAir.Rain > 0.5f);
                Assert.Empty(world.Warned);
            });
        }
        finally
        {
            host.Call(_ => game.Dispose());
        }
    }

    [Fact]
    public void Wagon_leaves_wheel_tracks_at_forks_gates_and_bridges_not_every_metre_watched_or_unwatched()
    {
        using EngineTestHost host = CreateHostWithContent();
        List<(string What, double At, float X, float Z)> unwatchedTracks = null!;

        // Run A (unwatched): full outbound + return trip in dry weather.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            ChaosWorld world = game.World;
            game.SetWeather("fine");

            double tripSeconds = world.Convoy.OutboundTravelSeconds * 2.0 + 120.0;
            game.RestFor(tripSeconds);
            Assert.True(world.Convoy.Delivered);
            Assert.True(world.Convoy.IsWagonHome);

            IReadOnlyList<TrackReading> tracks = game.Country.WeatherSystem.InspectTracks(world.Clock.Now);
            // Only landmark crossings (forks, West Gate, bridges) leave tracks — never every metre!
            Assert.InRange(tracks.Count, 4, 24);
            Assert.Contains(tracks, t => t.Trace.What.Contains(ChaosMap.WestGateId));
            Assert.Contains(tracks, t => t.Trace.What.Contains("bridge-"));
            Assert.Contains(tracks, t => t.Trace.What.Contains("fork-"));
            Assert.All(tracks, t => Assert.Equal(ChaosMap.Valley, t.Trace.Where.Place));

            unwatchedTracks = tracks
                .Select(t => (t.Trace.What, t.Trace.At, t.Trace.Where.Feet.X, t.Trace.Where.Feet.Z))
                .ToList();
        });

        // Run B (watched through West Gate + saved/reloaded mid-return): exact same landmark tracks, then rain washes West Gate track!
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            double endAt;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false, saveStore: store))
            {
                ChaosWorld world = game.World;
                game.SetWeather("fine");
                double oneWay = world.Convoy.OutboundTravelSeconds;
                endAt = world.Clock.Now + oneWay * 2.0 + 120.0;

                // Watch the outbound wagon physically drive through West Gate into Redgate.
                game.RestFor(oneWay - 18.0);
                bool sawInPlay = false;
                for (int i = 0; i < 60 * 35 && !world.Convoy.Delivered; i++)
                {
                    game.Step(default, 1f / 60f);
                    if (world.Convoy.Way is { InPlay: true }) sawInPlay = true;
                }
                Assert.True(sawInPlay);
                Assert.True(world.Convoy.Delivered);

                // Quit/save partway through the return journey.
                game.RestFor(oneWay * 0.5);
                game.Shutdown();
            }

            using ChaosProduct resumed = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            resumed.RestFor(endAt - resumed.Clock.Now);
            Assert.True(resumed.World.Convoy.IsWagonHome);

            IReadOnlyList<TrackReading> watchedTracks = resumed.Country.WeatherSystem.InspectTracks(resumed.Clock.Now);
            Assert.Equal(unwatchedTracks.Count, watchedTracks.Count);
            for (int i = 0; i < unwatchedTracks.Count; i++)
            {
                Assert.Equal(unwatchedTracks[i].What, watchedTracks[i].Trace.What);
                Assert.Equal(unwatchedTracks[i].At, watchedTracks[i].Trace.At, 2.0);
                Assert.Equal(unwatchedTracks[i].X, watchedTracks[i].Trace.Where.Feet.X, 0.5f);
                Assert.Equal(unwatchedTracks[i].Z, watchedTracks[i].Trace.Where.Feet.Z, 0.5f);
            }

            // A heavy rainstorm over West Gate washes the wagon's earlier West Gate tracks away while distant fork tracks remain.
            TrackReading gateTrack = watchedTracks.First(t => t.Trace.What.Contains(ChaosMap.WestGateId));
            double gx = gateTrack.Trace.Where.Feet.X, gz = gateTrack.Trace.Where.Feet.Z;
            ChaosWeather weather = resumed.Country.WeatherSystem;
            Front storm = weather.CallApproachingStorm(gx, gz, resumed.Clock.Now, arrivesInSeconds: 600, radiusMetres: 2200, speedMetresPerHour: 6000, lastsHours: 2.5);
            Stay stay = Assert.Single(weather.Forecast(gx, gz, resumed.Clock.Now, 4 * ChaosWeather.HourSeconds, covers: 0.2), s => s.Front.Id == storm.Id);
            resumed.RestFor((stay.Until + 300) - resumed.Clock.Now);

            IReadOnlyList<TrackReading> afterStorm = weather.InspectTracks(resumed.Clock.Now);
            Assert.DoesNotContain(afterStorm, t => t.Trace.Number == gateTrack.Trace.Number);
        });
    }

    [Fact]
    public void Save_prunes_dry_expired_tracks_by_age_without_asking_weather()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
            ChaosWeather weather = new(engine, land, ChaosVoxelCountry.DefaultSeed);
            double t0 = 8 * ChaosWeather.HourSeconds;

            // Leave 11 wheel tracks along the valley road, plus 1 track older than TrackDryLifetimeSeconds (36 h).
            weather.LeaveWheelTrack("ancient-track", land.Redgate.X, land.Redgate.Z, t0 - ChaosWeather.TrackDryLifetimeSeconds - 60);
            for (int i = 0; i < 11; i++)
                weather.LeaveWheelTrack($"wagon-track-{i}", land.Redgate.X + i * 180.0, land.Redgate.Z - i * 90.0, t0 + i * 300.0);

            double t20 = t0 + 20 * ChaosWeather.HourSeconds;
            WeatherSave saved = weather.Save(t20);

            Assert.NotNull(saved.Traces);
            Assert.DoesNotContain(saved.Traces.Each, t => t.What == "ancient-track");
            Assert.Equal(11, saved.Traces.Each.Count);
        });
    }

    [Fact]
    public void InspectTracks_reuses_recorded_rainfall_without_changing_readings()
    {
        using EngineTestHost host = CreateHostWithContent();
        host.Call(engine =>
        {
            ChaosLand land = ChaosLand.Generate(ChaosVoxelCountry.DefaultSeed);
            ChaosWeather weather = new(engine, land, ChaosVoxelCountry.DefaultSeed);
            double x = land.Redgate.X + 20;
            double z = land.Redgate.Z - 20;
            double t0 = 8 * ChaosWeather.HourSeconds;

            // Brief light shower (~10 min of Rain at 2.8 mm/h -> ~0.47 mm, partial wear well below 2 mm washout).
            weather.Have(ChaosWeather.Rain, x, z, t0, lastsHours: 0.25, radiusMetres: 4000, by: "test-shower");
            weather.LeaveWheelTrack("damp-track", x, z, t0);
            double tDry = t0 + 0.35 * ChaosWeather.HourSeconds;
            weather.Have(ChaosWeather.Fine, x, z, tDry, lastsHours: 2.0, radiusMetres: 4000, by: "test-clear");
            weather.LeaveWheelTrack("dry-track", x, z, tDry);

            double tInspect = tDry + 600;
            IReadOnlyList<TrackReading> first = weather.InspectTracks(tInspect);
            IReadOnlyList<TrackReading> second = weather.InspectTracks(tInspect);

            TrackReading damp = Assert.Single(first, t => t.Trace.What == "damp-track");
            TrackReading dry = Assert.Single(first, t => t.Trace.What == "dry-track");
            double? expectedDampRain = weather.Skies.Fell(x, z, damp.Trace.At, tInspect);
            double? expectedDryRain = weather.Skies.Fell(x, z, dry.Trace.At, tInspect);

            Assert.True(expectedDampRain is > 0.1 and < ChaosWeather.TrackWashoutMm);
            Assert.Equal(expectedDampRain!.Value, damp.RainSinceMm ?? -1, 0.0001);
            Assert.Equal(expectedDryRain!.Value, dry.RainSinceMm ?? -1, 0.0001);
            Assert.Equal(first.Count, second.Count);
            Assert.Equal(damp.RainSinceMm, Assert.Single(second, t => t.Trace.What == "damp-track").RainSinceMm);
        });
    }
}
