using System.Numerics;
using Chaos.Map;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Roads;
using Xunit;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Den #13144 Landing 1 proofs: what the relief map says about the grain wagon
/// (seen now, last seen, dated report, wheel tracks, or lost trail) driven strictly from
/// <see cref="RoadSightings"/> + <see cref="Knowledge"/> with zero live position or cargo leaks.
/// </summary>
public sealed class WagonSightingsTests(ITestOutputHelper output)
{
    [Fact]
    public void Dated_report_freezes_event_time_source_and_spot_and_never_leaks_live_wagon_position_or_load()
    {
        using EngineTestHost host = EngineTestHost.Create();

        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // Before hearing any report or seeing the wagon, the map shows zero movers and no lost trail.
            Assert.True(game.OpenReliefMap());
            Assert.Empty(game.ReliefMap.Intel.KnownMovers);
            Assert.Null(game.ReliefMap.Intel.LostTrail);
            game.CloseReliefMap();

            // Advance 15 minutes (900 s) so the real wagon rolls ~1.26 km south of Northbank.
            w.Rest(900);
            double heardAt = w.Clock.Now;
            Spot realWagonSpot = w.Convoy.Way!.SpotAt(w.Convoy.Way.At(heardAt));
            Spot nbSpot = w.Layout.GrainRoad.At(0);
            double realDistFromNb = double.Hypot(realWagonSpot.Feet.X - nbSpot.Feet.X, realWagonSpot.Feet.Z - nbSpot.Feet.Z);
            Assert.True(realDistFromNb > 900.0, $"Expected live wagon > 900 m from Northbank after 15 min, got {realDistFromNb:F1} m.");

            // Speak to Factor Bram (or receive Northbank's dispatch) at 12:15 about the 12:00 departure of 14 sacks.
            string bramLine = w.Reports.SpeakAsFactor("bram", heardAt);
            Assert.Contains("14 sacks", bramLine, StringComparison.OrdinalIgnoreCase);

            // Open the map: marker MUST be a stale dated report frozen at Northbank with separate EventAt vs LearnedAt.
            Assert.True(game.OpenReliefMap());
            ReliefMapMover reported = Assert.Single(game.ReliefMap.Intel.KnownMovers);
            Assert.Equal("report", reported.SightingKind);
            Assert.False(reported.InSightNow);
            Assert.Equal("12:00:00", reported.ObservedAt);
            Assert.Equal("12:15:00", reported.LearnedAt);
            Assert.Contains("14 sacks", reported.Summary, StringComparison.OrdinalIgnoreCase);
            Assert.InRange(double.Hypot(reported.WorldX - nbSpot.Feet.X, reported.WorldZ - nbSpot.Feet.Z), 0, 2.0);

            // Pan, zoom, and pick the wagon on the map: picked point and route MUST stay frozen at Northbank (never live wagon!).
            game.ReliefMap.Camera.PanByWorldMetres(400, -400);
            game.ReliefMap.Camera.ZoomBySteps(-3);
            Assert.True(game.ReliefMap.TryPickNamed("grain-wagon", focusCamera: true, out SurveyedPlace? picked));
            Assert.NotNull(picked);
            Assert.InRange(double.Hypot(picked!.WorldX - nbSpot.Feet.X, picked.WorldZ - nbSpot.Feet.Z), 0, 2.0);
            Assert.True(double.Hypot(picked.WorldX - realWagonSpot.Feet.X, picked.WorldZ - realWagonSpot.Feet.Z) > 900.0);

            // Advance another 5 minutes while panning/re-opening: the report pin NEVER drifts toward the real wagon.
            game.CloseReliefMap();
            w.Rest(300);
            Assert.True(game.OpenReliefMap());
            ReliefMapMover stillFrozen = Assert.Single(game.ReliefMap.Intel.KnownMovers);
            Assert.Equal(reported.WorldX, stillFrozen.WorldX, 3);
            Assert.Equal(reported.WorldZ, stillFrozen.WorldZ, 3);
            Assert.Equal("12:00:00", stillFrozen.ObservedAt);

            // Developer-only truth view shows both player knowledge and real wagon metres/LOS without exposing it on the player map.
            string truth = game.DescribeReliefMapTruth();
            Assert.Contains("playerKnows=[Report", truth, StringComparison.Ordinal);
            Assert.Contains($"truth=[road={ChaosMap.GrainRoadName}", truth, StringComparison.Ordinal);
            Assert.Contains("los=[visible=False", truth, StringComparison.Ordinal);
            output.WriteLine($"Report proof: marker=({stillFrozen.WorldX:F0},{stillFrozen.WorldZ:F0}) vs live=({realWagonSpot.Feet.X:F0},{realWagonSpot.Feet.Z:F0}); {truth}");
        });
    }

    [Fact]
    public void Empty_reported_spot_marks_lost_on_sightline_finds_tracks_up_close_and_washes_out_in_storm()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Run A: Dry weather -> approach old report at Bridge #1; seeing it empty from sightline marks Lost,
        // walking up to Bridge #1 discovers surviving outbound wheel tracks (superseding Lost -> Trail) and saves ONCE.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // Let the wagon pass Bridge #1 (stamping directional wheel tracks) and roll far south (> 1 km away).
            w.Rest(1000);
            ChaosRoadBridge br1 = w.Layout.FindBridge(1)!;
            Spot br1Spot = w.Layout.GrainRoad.At(Math.Max(1.0, br1.StartAlong - 2.0));
            Spot liveWagon = w.Convoy.Way!.SpotAt(w.Convoy.Way.At(w.Clock.Now));
            Assert.True(double.Hypot(liveWagon.Feet.X - br1Spot.Feet.X, liveWagon.Feet.Z - br1Spot.Feet.Z) > 900.0);

            // Deliver an old report from Bridge #1 (observed ~12:01:00 as the wagon approached Bridge #1, heard now at 12:16:40).
            double reportedAt = w.Clock.Now - 940.0;
            w.DeliverWagonReport("bram", br1Spot, reportedAt, "Grain wagon approaching Bridge #1 headed south");

            // Stand ~90 m south of Bridge #1 on clear road (far from Northbank depot tracks and outside 35 m Bridge #1 tracks,
            // yet within Fine sightline): seeing the reported spot empty immediately marks Lost strictly from sightline + !SeesNow!
            Spot vantage = w.Layout.GrainRoad.At(br1.StartAlong + 90.0);
            Assert.True(w.SightingRules.HasSightline(vantage, br1Spot, w.Clock.Now, out double vDist, out _, out _),
                $"Expected clear sightline from vantage to Bridge #1.");
            Assert.True(vDist > ChaosSightings.TraceInspectRangeMetres);

            // Walk to Bridge #1 on the map via Northbank road (or move player on foot to vantage first).
            w.Roster.Send(w.Player, RustyWorlds.Actors.Whereabouts.At(vantage));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();
            Assert.True(w.IsWagonTrailLost(w.Clock.Now), "Seeing the reported spot empty from sightline must mark Lost.");
            ReliefMapIntel lostIntel = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
            Assert.NotNull(lostIntel.LostTrail);
            Assert.Empty(lostIntel.KnownMovers);

            // Now walk right up to Bridge #1 (<= 35 m): surviving wheel tracks are found and supersede Lost -> Trail!
            w.Roster.Send(w.Player, RustyWorlds.Actors.Whereabouts.At(br1Spot));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();

            Assert.False(w.IsWagonTrailLost(w.Clock.Now), "Finding fresh wheel tracks must supersede Lost.");
            ReliefMapIntel trackIntel = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
            Assert.Null(trackIntel.LostTrail);
            ReliefMapMover trackMover = Assert.Single(trackIntel.KnownMovers);
            Assert.Equal("trail", trackMover.SightingKind);
            Assert.False(trackMover.InSightNow);
            Assert.Contains("south", trackMover.Summary, StringComparison.OrdinalIgnoreCase);
            Assert.True(double.Hypot(trackMover.WorldX - liveWagon.Feet.X, trackMover.WorldZ - liveWagon.Feet.Z) > 900.0,
                "Found wheel tracks must stay at Bridge #1 and never leak live wagon metres.");

            // Verify single-store persistence: tracks are saved ONCE (in ChaosSave.RoadTraces, NOT duplicated in WeatherSave.Traces).
            ChaosSave savedWorld = w.Save();
            WeatherSave savedWeather = game.Country.WeatherSystem.Save(w.Clock.Now);
            Assert.NotNull(savedWorld.RoadTraces);
            Assert.NotEmpty(savedWorld.RoadTraces!.Each);
            Assert.Null(savedWeather.Traces);
            output.WriteLine($"Tracks proof: vantage {vDist:F0} m -> Lost -> up close Trail ({trackMover.Summary}), single-saved traces={savedWorld.RoadTraces.Each.Count}.");
        });

        // Same-timestamp tie-break + sub-place normalization: hearing a 12:00:00 Northbank departure report then
        // jumping into Northbank (Place="northbank", inside Valley) upgrades Dated report -> Wheel tracks!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            w.Rest(900);
            Spot nbSpot = w.Layout.GrainRoad.At(0);
            w.DeliverWagonReport("bram", nbSpot, w.Clock.Now - 900.0, "14 sacks sent from Northbank for Redgate");
            Assert.Equal("report", Assert.Single(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers).SightingKind);

            game.JumpToSite(w.Land.Northbank);
            Assert.Equal(ChaosMap.Northbank, w.PlayerSpot.Place);
            ReliefMapMover upgraded = Assert.Single(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers);
            Assert.Equal("trail", upgraded.SightingKind);
        });

        // Round-trip full ChaosProduct save/reload preserves the Trail knowledge and single RoadTraces store cleanly.
        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            string trackObservedAt;
            using (ChaosProduct g1 = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false, saveStore: store))
            {
                g1.Start();
                ChaosWorld w1 = g1.World;
                Vector3 feet1 = w1.PlayerValleyWorldFeet();
                ChaosRoadBridge br1 = w1.Layout.FindBridge(1)!;
                Spot br1Spot = w1.Layout.GrainRoad.At(Math.Max(1.0, br1.StartAlong - 2.0));
                g1.Country.WeatherSystem.Have(ChaosWeather.Fine, feet1.X, feet1.Z, w1.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
                w1.Rest(1000);
                w1.Roster.Send(w1.Player, RustyWorlds.Actors.Whereabouts.At(br1Spot));
                w1.Roster.Step(w1.Clock.Now);
                w1.RefreshPlayerSightings();
                ReliefMapMover t1 = Assert.Single(w1.BuildReliefMapIntel(w1.PlayerValleyWorldFeet(), "Fine").KnownMovers);
                Assert.Equal("trail", t1.SightingKind);
                trackObservedAt = t1.ObservedAt;
                Assert.NotEmpty(w1.Save().RoadTraces!.Each);
                Assert.Null(g1.Country.WeatherSystem.Save(w1.Clock.Now).Traces);
                Assert.StartsWith("Saved:", g1.SaveByHand());
            }
            using ChaosProduct reloaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            reloaded.Start();
            ReliefMapIntel afterLoad = reloaded.World.BuildReliefMapIntel(reloaded.World.PlayerValleyWorldFeet(), "Fine");
            ReliefMapMover loadedTrack = Assert.Single(afterLoad.KnownMovers);
            Assert.Equal("trail", loadedTrack.SightingKind);
            Assert.Equal(trackObservedAt, loadedTrack.ObservedAt);
        });

        // Run B: Heavy Storm washes out tracks -> standing on the empty reported spot stays Lost until a newer report arrives.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            ChaosRoadBridge br1 = w.Layout.FindBridge(1)!;
            Spot br1Spot = w.Layout.GrainRoad.At(Math.Max(1.0, br1.StartAlong - 2.0));

            // Dry departure across Bridge #1, then bring a heavy Storm long enough (> 2 mm rain) to wash out all tracks.
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, br1Spot.Feet.X, br1Spot.Feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            w.Rest(240);
            game.Country.WeatherSystem.Have(ChaosWeather.Storm, br1Spot.Feet.X, br1Spot.Feet.Z, w.Clock.Now, lastsHours: 6, radiusMetres: 24_000);
            w.Rest(1500); // 25 min of Storm > 2.0 mm rain washes out tracks completely!

            // Confirm grain-wagon tracks at Bridge #1 washed out; deliver old report and step directly onto Bridge #1.
            Assert.DoesNotContain(game.Country.WeatherSystem.InspectTracks(w.Clock.Now),
                t => t.Trace.What.StartsWith(ChaosMap.GrainWagonId, StringComparison.OrdinalIgnoreCase)
                    && t.Trace.What.Contains("bridge-1", StringComparison.OrdinalIgnoreCase));
            w.DeliverWagonReport("bram", br1Spot, w.Clock.Now - 1500, "Grain wagon passed Bridge #1 headed south");

            w.Roster.Send(w.Player, RustyWorlds.Actors.Whereabouts.At(br1Spot));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();

            Assert.True(w.IsWagonTrailLost(w.Clock.Now), "Washed-out tracks at an empty reported spot must leave a Lost trail.");
            ReliefMapIntel lost = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Storm");
            Assert.NotNull(lost.LostTrail);
            Assert.DoesNotContain(lost.KnownMovers, m => m.Id == ChaosMap.GrainWagonId);

            // A newer dated report supersedes Lost immediately!
            ChaosRoadBridge br2 = w.Layout.FindBridge(2)!;
            Spot br2Spot = w.Layout.GrainRoad.At(Math.Max(1.0, br2.StartAlong - 2.0));
            w.DeliverWagonReport("bram", br2Spot, w.Clock.Now - 60, "Grain wagon reported near Bridge #2");
            Assert.False(w.IsWagonTrailLost(w.Clock.Now), "A newer report must supersede a Lost trail.");
            ReliefMapIntel newer = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Storm");
            Assert.Null(newer.LostTrail);
            ReliefMapMover newerPin = Assert.Single(newer.KnownMovers, m => m.Id == ChaosMap.GrainWagonId);
            Assert.Equal("report", newerPin.SightingKind);
        });
    }

    [Fact]
    public void Sightline_weather_and_loss_of_sight_freeze_knowledge_across_playback_speeds_and_saves()
    {
        using EngineTestHost host = EngineTestHost.Create();

        double RunTripAndMeasureSpot(double playback, bool saveMidSighting, bool autoStopDangerOnly, out double frozenDriftMetres)
        {
            double spottedAt = double.NaN;
            double drift = 0;
            host.Call(engine =>
            {
                using InMemorySaveStore store = new();
                ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false, saveStore: store);
                ChaosProduct? reloaded = null;
                try
                {
                    game.Start();
                    ChaosWorld w = game.World;
                    w.MapSettings = w.MapSettings with { AutoStopOnlyForDangerOrObstacle = autoStopDangerOnly };
                    Vector3 feet = w.PlayerValleyWorldFeet();
                    game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

                    // Travel north from Redgate toward Northbank: both parties converge along the Grain Road.
                    GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
                    Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: playback));

                    // Advance until Sightings spots the wagon (strictly before physical contact!).
                    double deadline = w.Clock.Now + 1800;
                    while (w.Clock.Now < deadline && !w.Sightings.SeesNow("player", ChaosMap.GrainWagonId))
                    {
                        if (w.Travel.Phase == TravelPhase.Paused) break;
                        w.Travel.Step(1.0 / Math.Max(1.0, playback));
                    }

                    SightingRecord? live = w.Sightings.Best("player", ChaosMap.GrainWagonId, w.Clock.Now).Goes;
                    Assert.NotNull(live);
                    Assert.Equal(SightingKind.Live, live!.Kind);
                    spottedAt = live.EventAt;

                    if (autoStopDangerOnly)
                    {
                        // Patch's default: spotting the wagon at sighting range does NOT stop the trip by itself!
                        Assert.Equal(TravelPhase.Moving, w.Travel.Phase);
                    }
                    else
                    {
                        // When disabled, spotting interrupts travel cleanly.
                        Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                        w.Travel.Resume();
                    }

                    if (saveMidSighting)
                    {
                        game.Shutdown();
                        game.Dispose();
                        game = null!;
                        reloaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
                        reloaded.Start();
                        w = reloaded.World;
                        reloaded.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
                        Assert.True(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId), "Mid-sighting save/reload must preserve Live sight.");
                    }

                    // Keep moving north past the wagon (passing any physical meeting) so the wagon recedes > 280 m south behind us,
                    // verifying Live -> LastSeen within <= CheckEvery (4 s) and frozen map marker while the real wagon keeps rolling!
                    double exitDeadline = w.Clock.Now + 600;
                    while (w.Clock.Now < exitDeadline && w.Sightings.SeesNow("player", ChaosMap.GrainWagonId))
                    {
                        if (w.Meetings.Offer is not null)
                        {
                            w.Meetings.Pass();
                            if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                        }
                        w.Travel.Step(2.0 / Math.Max(1.0, playback));
                    }

                    Assert.False(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId));
                    ReliefMapIntel rightAfterLoss = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
                    Assert.Null(rightAfterLoss.LostTrail);
                    ReliefMapMover frozen = Assert.Single(rightAfterLoss.KnownMovers);
                    Assert.Equal("last_seen", frozen.SightingKind);
                    Assert.False(frozen.InSightNow);

                    // Even 10 seconds later right after receding at the rim, LastSeen must NOT falsely flip to Lost trail!
                    w.Travel.Step(10.0 / Math.Max(1.0, playback));
                    ReliefMapIntel shortlyAfterLoss = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
                    Assert.Null(shortlyAfterLoss.LostTrail);
                    Assert.Equal("last_seen", Assert.Single(shortlyAfterLoss.KnownMovers).SightingKind);

                    // Let 120 more world seconds pass while out of sight: map marker MUST remain bit-for-bit frozen
                    // while the real wagon moves > 100 m away!
                    w.Travel.Halt();
                    double waitTarget = w.Clock.Now + 120.0;
                    w.Travel.Wait(120.0);
                    w.Travel.Advance(120.0);
                    Assert.True(w.Clock.Now >= waitTarget - 1e-3);

                    ReliefMapIntel laterIntel = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
                    ReliefMapMover stillFrozen = Assert.Single(laterIntel.KnownMovers);
                    Assert.Equal("last_seen", stillFrozen.SightingKind);
                    Assert.Equal(frozen.WorldX, stillFrozen.WorldX, 3);
                    Assert.Equal(frozen.WorldZ, stillFrozen.WorldZ, 3);

                    Spot realNow = w.Convoy.Way!.SpotAt(w.Convoy.Way.At(w.Clock.Now));
                    drift = double.Hypot(realNow.Feet.X - stillFrozen.WorldX, realNow.Feet.Z - stillFrozen.WorldZ);
                    Assert.True(drift > 100.0, $"Expected real wagon to move > 100 m away from frozen LastSeen spot, got {drift:F1} m.");
                }
                finally
                {
                    game?.Dispose();
                    reloaded?.Dispose();
                }
            });
            frozenDriftMetres = drift;
            return spottedAt;
        }

        double at1x = RunTripAndMeasureSpot(playback: 1, saveMidSighting: false, autoStopDangerOnly: true, out double drift1);
        double at60x = RunTripAndMeasureSpot(playback: 60, saveMidSighting: false, autoStopDangerOnly: true, out double drift60);
        double atMidSave = RunTripAndMeasureSpot(playback: 16, saveMidSighting: true, autoStopDangerOnly: true, out double driftSave);
        double atInterrupt = RunTripAndMeasureSpot(playback: 16, saveMidSighting: false, autoStopDangerOnly: false, out _);

        // Anchored CheckEvery = 4.0 s ticks guarantee identical spotting moment across 1x, 16x, 60x, and mid-sighting save!
        Assert.InRange(Math.Abs(at1x - at60x), 0, ChaosSightings.WagonCheckEverySeconds + 0.01);
        Assert.InRange(Math.Abs(at1x - atMidSave), 0, ChaosSightings.WagonCheckEverySeconds + 0.01);
        Assert.InRange(Math.Abs(at1x - atInterrupt), 0, ChaosSightings.WagonCheckEverySeconds + 0.01);
        output.WriteLine($"Sighting parity: 1x={at1x:F1}s, 60x={at60x:F1}s, midSave={atMidSave:F1}s, drifts=({drift1:F0}m,{drift60:F0}m,{driftSave:F0}m).");
    }

    [Fact]
    public void Escorting_live_wagon_supports_fast_time_and_stops_at_frozen_last_seen_spot_never_following_hidden_turn_or_halt()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Test BOTH hidden reversal AND hidden halt right after losing sight while escorting!
        void RunEscortLossScenario(bool reverseHiddenWagon)
        {
            host.Call(engine =>
            {
                using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
                game.Start();
                ChaosWorld w = game.World;
                Vector3 feet = w.PlayerValleyWorldFeet();
                game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

                // Approach Northbank until the live grain wagon is in sight (~150 m out, well clear of 18 m contact).
                GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
                Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));
                while (!w.Sightings.SeesNow("player", ChaosMap.GrainWagonId))
                    w.Travel.Step(0.1);

                // Start escorting at 16x (Patch's default FastTimeWhileEscorting = true allows fast time!).
                Assert.Null(w.StartEscortingWagon(playback: 16));
                Assert.True(w.WagonTrail.EscortingWagon);
                Assert.Equal(16.0, w.Travel.Playback, 3);

                // Verify disabling FastTimeWhileEscorting caps playback at 1x, then restore default true.
                w.MapSettings = w.MapSettings with { FastTimeWhileEscorting = false };
                w.StepWagonEscort(w.Clock.Now);
                Assert.Equal(1.0, w.Travel.Playback, 3);
                w.MapSettings = w.MapSettings with { FastTimeWhileEscorting = true };
                w.Travel.Playback = 16.0;

                // Ensure separation is ~150 m (inside Fine 240 m, OUTSIDE Storm 85 m), then drop a sudden Storm so sight is lost!
                Spot obsNow = w.Sightings.Best("player", ChaosMap.GrainWagonId, w.Clock.Now).Goes!.Where!.Value;
                Vector3 pFeet = w.PlayerValleyWorldFeet();
                double sep = double.Hypot(obsNow.Feet.X - pFeet.X, obsNow.Feet.Z - pFeet.Z);
                Assert.True(sep > ChaosSightings.StormSightRangeMetres + 15.0,
                    $"Expected separation > {ChaosSightings.StormSightRangeMetres + 15} m before Storm loss test, got {sep:F1} m.");

                game.Country.WeatherSystem.Have(ChaosWeather.Storm, obsNow.Feet.X, obsNow.Feet.Z, w.Clock.Now, lastsHours: 6, radiusMetres: 24_000);

                // Advance by one CheckEvery (4 s) -> Live flips to LastSeen within <= 4.0 s and escort stops updating!
                double beforeLoss = w.Clock.Now;
                while (w.Sightings.SeesNow("player", ChaosMap.GrainWagonId) && w.Clock.Now < beforeLoss + ChaosSightings.WagonCheckEverySeconds + 1.0)
                    w.Travel.Step(0.1);

                Assert.False(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId));
                Assert.InRange(w.Clock.Now - beforeLoss, 0, ChaosSightings.WagonCheckEverySeconds + 0.5);
                Assert.False(w.WagonTrail.EscortingWagon, "Losing sight must end active escort retargeting.");

                Spot frozenLastSeen = w.Sightings.Best("player", ChaosMap.GrainWagonId, w.Clock.Now).Goes!.Where!.Value;
                RouteLeg lastLeg = w.Travel.RemainingLegs[^1];
                Vector3 plannedDest = w.Atlas.In(ChaosMap.Valley, lastLeg.Road.At(lastLeg.ToMetres)).Feet;
                double plannedToLastSeen = double.Hypot(plannedDest.X - frozenLastSeen.Feet.X, plannedDest.Z - frozenLastSeen.Feet.Z);
                Assert.True(plannedToLastSeen < 25.0, $"Expected trip destination pinned to frozen LastSeen spot (err={plannedToLastSeen:F1} m).");

                // Now make the HIDDEN wagon turn back (reverse) or halt completely while unseen!
                Journey hiddenWay = w.Convoy.Way!;
                if (reverseHiddenWagon)
                {
                    double curOut = hiddenWay.At(w.Clock.Now);
                    double retAlong = Math.Clamp(w.Layout.GrainRoadReturn.Length - curOut, 0, w.Layout.GrainRoadReturn.Length);
                    ActorId[] crew = hiddenWay.People.ToArray();
                    w.Convoy.ReplaceJourneyState(
                        ChaosMap.GrainWagonId,
                        new JourneyState(ChaosMap.GrainWagonId, ChaosMap.GrainRoadReturnName, retAlong, w.Clock.Now, ChaosConvoy.Speed / w.Clock.Pace, 0, crew),
                        w.ResolveJourneyRoad);
                    w.Ranges.Refresh(ChaosMap.GrainWagonId);
                }
                else
                {
                    w.Convoy.Journeys.SetSpeed(hiddenWay, 0);
                    w.Ranges.Refresh(ChaosMap.GrainWagonId);
                }

                // Step the trip slightly (still outside Storm 85 m sight range) and verify the player's planned destination
                // NEVER turns or changes to chase the hidden wagon!
                w.Travel.Step(0.5);
                RouteLeg afterHiddenAction = w.Travel.RemainingLegs[^1];
                Vector3 destAfter = w.Atlas.In(ChaosMap.Valley, afterHiddenAction.Road.At(afterHiddenAction.ToMetres)).Feet;
                Assert.InRange(double.Hypot(destAfter.X - plannedDest.X, destAfter.Z - plannedDest.Z), 0, 0.5);

                // Keep Storm in place if reversed (wagon moved away) and finish the trip -> stops cleanly at the frozen LastSeen spot!
                if (reverseHiddenWagon)
                {
                    TestCrossings.AdvancePassingMeetings(w, 600);
                    Assert.Equal(TravelPhase.Arrived, w.Travel.Phase);
                    Vector3 endedAt = w.PlayerValleyWorldFeet();
                    Assert.True(double.Hypot(endedAt.X - frozenLastSeen.Feet.X, endedAt.Z - frozenLastSeen.Feet.Z) < 30.0,
                        "After losing sight of a reversing wagon, escort must end at the frozen LastSeen spot.");
                }
                output.WriteLine($"Escort loss ({(reverseHiddenWagon ? "hidden-reverse" : "hidden-halt")}): lost in {w.Clock.Now - beforeLoss:F2}s, destination stayed pinned at ({plannedDest.X:F0},{plannedDest.Z:F0}).");
            });
        }

        RunEscortLossScenario(reverseHiddenWagon: true);
        RunEscortLossScenario(reverseHiddenWagon: false);

        // Close-range escort (R13144-3) + speed preset cap (R13144-1): passing a meeting and starting Follow ~8-10 m
        // behind the moving wagon must NOT arrive and freeze at the previous waypoint — it must keep advancing over
        // multiple sighting looks, and disabling FastTimeWhileEscorting must cap all speed preset paths at 1x immediately.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));
            double deadline = w.Clock.Now + 1800;
            while (w.Clock.Now < deadline)
            {
                if (w.Meetings.Offer is not null)
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                if (w.Sightings.Best("player", ChaosMap.GrainWagonId, w.Clock.Now).Goes is { Kind: SightingKind.Live, Where: Spot obs })
                {
                    Vector3 pf = w.PlayerValleyWorldFeet();
                    double d = double.Hypot(obs.Feet.X - pf.X, obs.Feet.Z - pf.Z);
                    if (d is >= 6.0 and <= 12.0 && pf.Z < obs.Feet.Z) break; // 6-12 m behind southbound wagon
                }
                w.Travel.Step(0.05);
            }
            Assert.True(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId));

            // R13144-1: disable FastTimeWhileEscorting before starting escort, then attempt 60x speed via SetTravelPlayback.
            w.MapSettings = w.MapSettings with { FastTimeWhileEscorting = false };
            Assert.Null(w.StartEscortingWagon(playback: 60));
            Assert.True(w.WagonTrail.EscortingWagon);
            Assert.Equal(1.0, w.Travel.Playback, 3);
            w.SetTravelPlayback(60.0);
            Assert.Equal(1.0, w.Travel.Playback, 3);

            // Re-enable fast escort and step over 15+ sighting looks (> 60 s game time): must keep following and never freeze in Arrived!
            w.MapSettings = w.MapSettings with { FastTimeWhileEscorting = true };
            w.SetTravelPlayback(16.0);
            Assert.Equal(16.0, w.Travel.Playback, 3);
            Vector3 startFollowPos = w.PlayerValleyWorldFeet();
            double startClock = w.Clock.Now;
            for (int step = 0; step < 80 && w.Clock.Now < startClock + 65.0; step++)
            {
                if (w.Meetings.Offer is not null)
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                Assert.NotEqual(TravelPhase.Arrived, w.Travel.Phase);
                w.Travel.Step(0.1);
            }
            Assert.True(w.Clock.Now >= startClock + 60.0, $"Expected escort to keep advancing clock (> 60 s), advanced {w.Clock.Now - startClock:F1} s (phase={w.Travel.Phase}).");
            Assert.True(w.WagonTrail.EscortingWagon);
            Assert.True(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId));
            double followedMetres = double.Hypot(w.PlayerValleyWorldFeet().X - startFollowPos.X, w.PlayerValleyWorldFeet().Z - startFollowPos.Z);
            Assert.True(followedMetres > 50.0, $"Expected close escort to keep moving > 50 m along the road behind the wagon, moved {followedMetres:F1} m.");
        });
    }

    [Fact]
    public void Maren_shares_public_schedule_only_return_tracks_are_discovered_without_report_and_cargo_count_keeps_live_marker()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // R13144-2: Asking Maren at Redgate after a delayed Northbank dispatch reveals ONLY the public daily schedule
        // (Sure.Hardly, How.Read — never Northbank's private ledger time and never How.Saw for Maren).
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            // Record a delayed departure on Northbank's private depot ledger at 12:17:00 (17 min after 12:00 schedule,
            // well before the 36-min arrival at Redgate so Maren has no unloading record yet).
            double delayedAt = w.Clock.Now + 17 * 60;
            w.Rest(20 * 60); // 12:20:00
            w.Reports.OnDispatched(convoyId: 99, sacks: 9, at: delayedAt, driverOrigin: null);

            string marenLine = w.Reports.SpeakAsStorekeeper("maren", w.Clock.Now, RedgateRationStatus.Fed, w.Convoy.InGranary, w.Grain);
            Assert.Contains("12:00:00", marenLine);
            Assert.DoesNotContain("12:17:00", marenLine);

            // Maren must NEVER hold How.Saw knowledge of Northbank's remote grain-wagon dispatch.
            IReadOnlyList<RustyWorlds.Noticing.Learned> marenKnowledge = w.Reports.Knowledge.Of("maren", w.Clock.Now);
            Assert.DoesNotContain(marenKnowledge, k => k.Account.Matter == ChaosMap.GrainWagonId && k.How == How.Saw);

            // The player's map report from Maren must carry the public schedule (12:00:00, Sure.Hardly), NOT the delayed 12:17:00 ledger time!
            SightingRecord? rec = ChaosWorld.BestSpatialWagonRecord(w.Sightings.Best("player", ChaosMap.GrainWagonId, w.Clock.Now));
            Assert.NotNull(rec);
            Assert.Equal(SightingKind.Report, rec!.Kind);
            Assert.Equal(Sure.Hardly, rec.Sure);
            Assert.Equal(12 * 3600.0, rec.EventAt, 1.0);
            Assert.DoesNotContain("12:17", rec.What);
        });

        // R13144-5: Taking grain or speaking to the driver (PlayerObservedWagon) between 4-second looks must NEVER
        // hide the live grain wagon marker or Follow action while still preserving the C5 cargo count in Knowledge.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // Spot the wagon live near Northbank via JumpToSite (clean ground, no pending crossing).
            game.JumpToSite(w.Land.Northbank);
            Assert.True(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId));

            // Advance 1 s (strictly between 4 s CheckEvery looks) and record PlayerObservedWagon (taking grain / speaking to driver).
            w.Rest(1.0);
            w.Reports.PlayerObservedWagon(remainingOnWagon: 11, at: w.Clock.Now);

            ReliefMapMover liveMover = Assert.Single(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers);
            Assert.Equal("live", liveMover.SightingKind);
            Assert.True(liveMover.InSightNow);
            Assert.Null(w.StartEscortingWagon());
            Assert.True(w.WagonTrail.EscortingWagon);

            // C5 cargo count is still preserved in Reports.Knowledge for the player!
            Assert.Contains(w.Reports.Knowledge.Of("player", w.Clock.Now),
                k => k.Account.What == ChaosReports.WagonCount && k.Account.Much == 11);
        });

        // R13144-4: Return-trip wheel tracks stamped at Redgate depot and south bridge banks are discovered by TraceWatch
        // automatically when travelling north from Redgate — with NO injected report!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // Move player cleanly to a western site far from the grain road while the convoy unloads at Redgate
            // and starts returning north, so the player has ZERO sightings and ZERO reports when return tracks are stamped.
            Chaos.Land.ChaosSite westSite = w.Land.Sites.First(s => s.X < w.Land.Redgate.X - 800.0);
            game.JumpToSite(westSite);

            // Wait until the outbound convoy delivers at Redgate AND rolls > 600 m north on the return trip (crossing at least one return bridge bank).
            double waitLimit = w.Clock.Now + 3600.0;
            while (w.Clock.Now < waitLimit)
            {
                if (w.Convoy.Returning && w.Convoy.Way is { } rw && rw.At(w.Clock.Now) > 800.0) break;
                w.Rest(60.0);
            }
            Assert.True(w.Convoy.Returning, "Expected grain wagon to be on its return trip north.");
            Assert.Empty(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers);

            // Now travel north from Redgate along Grain Road with NO report at all -> TraceWatch at redgate-depot / south bridge banks
            // must discover the return wheel tracks headed north toward Northbank!
            game.JumpToSite(w.Land.Redgate);
            GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));
            double searchEnd = w.Clock.Now + 400.0;
            while (w.Clock.Now < searchEnd)
            {
                ReliefMapIntel intel = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
                if (intel.KnownMovers.Any(m => m.SightingKind == "trail")) break;
                w.Travel.Step(0.1);
            }

            ReliefMapMover returnTrack = Assert.Single(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers);
            Assert.Equal("trail", returnTrack.SightingKind);
            Assert.False(returnTrack.InSightNow);
            Assert.Contains("north", returnTrack.Summary, StringComparison.OrdinalIgnoreCase);
            output.WriteLine($"Return tracks discovered without report: {returnTrack.Summary}");
        });
    }

    [Fact]
    public void Settings_toggle_hides_stale_markers_while_keeping_live_sight_and_storm_blocks_distant_spot()
    {
        using EngineTestHost host = EngineTestHost.Create();

        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();

            // 1. ShowLastKnownPartyMarkers = false hides stale report pins while keeping Live sightings visible.
            w.DeliverWagonReport("bram", w.Layout.GrainRoad.At(0), w.Clock.Now - 600, "14 sacks left Northbank");
            Assert.Single(w.BuildReliefMapIntel(feet, "Fine").KnownMovers);

            w.MapSettings = w.MapSettings with { ShowLastKnownPartyMarkers = false };
            Assert.Empty(w.BuildReliefMapIntel(feet, "Fine").KnownMovers);

            // Restore default and verify Storm weather blocks spotting a wagon at 140 m (outside 85 m Storm cap, inside 240 m Fine cap).
            w.MapSettings = w.MapSettings with { ShowLastKnownPartyMarkers = true };
            Spot wagonNow = w.Convoy.Way!.SpotAt(w.Convoy.Way.At(w.Clock.Now));
            Spot spot140m = w.Layout.GrainRoad.At(140.0);
            game.Country.WeatherSystem.Have(ChaosWeather.Storm, spot140m.Feet.X, spot140m.Feet.Z, w.Clock.Now, lastsHours: 6, radiusMetres: 24_000);
            w.Roster.Send(w.Player, RustyWorlds.Actors.Whereabouts.At(spot140m));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();
            Assert.False(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId), "Storm weather (85 m cap) must block spotting the wagon at 140 m.");

            // Clearing weather to Fine at the exact same 140 m spot immediately allows clear sight!
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, spot140m.Feet.X, spot140m.Feet.Z, w.Clock.Now, lastsHours: 6, radiusMetres: 24_000);
            w.Clock.Begin("look", ChaosSightings.WagonCheckEverySeconds + 0.5);
            w.Clock.Pass();
            Assert.True(w.Sightings.SeesNow("player", ChaosMap.GrainWagonId), "Fine weather (240 m cap) must spot the wagon on clear road at 140 m.");

            // Even with ShowLastKnownPartyMarkers = false, a LIVE sighting still renders on the map!
            w.MapSettings = w.MapSettings with { ShowLastKnownPartyMarkers = false };
            ReliefMapMover liveMover = Assert.Single(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers);
            Assert.Equal("live", liveMover.SightingKind);
            Assert.True(liveMover.InSightNow);
        });
    }
}
