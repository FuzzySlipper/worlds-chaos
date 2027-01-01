using System.Numerics;
using Chaos.Map;
using Chaos.Saving;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using Xunit;
using Xunit.Abstractions;

namespace Chaos.Tests;

/// <summary>
/// Den #13144 Landing 2 acceptance suite: independent Ridge Outriders road band (Vane &amp; Tamsin) riding on the
/// shared <see cref="Journeys"/> clock, asymmetric <see cref="RoadSightings"/> (band sees open-road player first
/// vs off-road/Storm slip-past &amp; timely danger warning), forced ambush handover into real first-person actors
/// and belongings using <see cref="ChaosNoticing"/> and shared <see cref="Strikes"/> ring rules, and zero C5 regression.
/// </summary>
public sealed class RoadBandAmbushTests(ITestOutputHelper output)
{
    [Fact]
    public void Outriders_see_player_first_on_open_road_and_catch_player_between_accelerated_updates_matching_1x_60x_and_save()
    {
        using EngineTestHost host = EngineTestHost.Create();

        (double bandSpottedAt, double playerSpottedAt, double contactAt) RunOpenRoadAmbush(double playback, bool saveMidApproach)
        {
            double bSpot = double.NaN;
            double pSpot = double.NaN;
            double cAt = double.NaN;
            host.Call(engine =>
            {
                using InMemorySaveStore store = new();
                ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false, saveStore: store);
                ChaosProduct? reloaded = null;
                try
                {
                    game.Start();
                    ChaosWorld w = game.World;
                    Vector3 feet = w.PlayerValleyWorldFeet();
                    game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

                    // Move grain wagon past mid-road and place Ridge Outriders southbound at 1700 m along Grain Road (~1.3 km north of Redgate).
                    w.RoadBand.PlaceOnGrainRoad(alongMetres: 1700.0, returning: false, now: w.Clock.Now);
                    Assert.False(w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"));
                    Assert.False(w.Sightings.SeesNow("player", ChaosMap.RoadBandId));

                    // Player walks north from Redgate along open Grain Road.
                    GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
                    Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: playback));

                    bool savedOnce = false;
                    double deadline = w.Clock.Now + 900.0;
                    while (w.Clock.Now < deadline)
                    {
                        if (double.IsNaN(bSpot) && w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"))
                        {
                            bSpot = w.Clock.Now;
                            // Asymmetric first sighting: outriders MUST spot open-road player BEFORE player sees outriders!
                            Assert.False(w.Sightings.SeesNow("player", ChaosMap.RoadBandId),
                                "Outriders should spot an open-road traveller before the player spots them in Fine weather.");
                            // And player map must NOT leak unseen outriders yet!
                            Assert.DoesNotContain(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers,
                                m => m.Id == ChaosMap.RoadBandId);

                            if (saveMidApproach && !savedOnce)
                            {
                                savedOnce = true;
                                Assert.StartsWith("Saved:", game.SaveByHand());
                                game.Dispose();
                                game = null!;
                                reloaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
                                reloaded.Start();
                                w = reloaded.World;
                                reloaded.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
                                Assert.True(w.RoadBand.HasActiveAmbushOnPlayer(),
                                    "Mid-approach save/reload must preserve outriders' ambush state.");
                            }
                        }

                        if (double.IsNaN(pSpot) && w.Sightings.SeesNow("player", ChaosMap.RoadBandId))
                        {
                            pSpot = w.Clock.Now;
                            // Timely danger stop when player finally sees the hostile outriders; press on to verify forced ambush at contact!
                            if (w.Travel.Phase == TravelPhase.Paused)
                                w.Travel.Resume();
                        }

                        if (w.Meetings.Offer is { } offer)
                        {
                            if (offer.Journey == ChaosMap.GrainWagonId)
                            {
                                w.Meetings.Pass();
                                if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                            }
                            else if (offer.Journey == ChaosMap.RoadBandId)
                            {
                                cAt = w.Clock.Now;
                                Assert.True(offer.Forced, "Closing with outriders who spotted the player first must force an ambush meeting.");
                                // MeetNow immediately begins stepping down into the ambush so Pass cannot be used to evade it.
                                Assert.True(w.Travel.IsSteppingDown, "Forced ambush MeetNow must start stepping down immediately.");
                                Assert.Throws<InvalidOperationException>(() => w.Meetings.Pass());
                                Assert.Contains("halt", offer.Why, StringComparison.OrdinalIgnoreCase);
                                break;
                            }
                        }

                        w.Travel.Step(1.0 / Math.Max(1.0, playback));
                    }

                    Assert.False(double.IsNaN(bSpot), "Expected outriders to spot player on open road.");
                    Assert.False(double.IsNaN(pSpot), "Expected player to subsequently spot outriders.");
                    Assert.True(bSpot < pSpot, $"Expected outriders to see player first (band={bSpot:F1}s < player={pSpot:F1}s).");
                    Assert.False(double.IsNaN(cAt), "Expected forced ambush contact on open road.");
                }
                finally
                {
                    game?.Dispose();
                    reloaded?.Dispose();
                }
            });
            return (bSpot, pSpot, cAt);
        }

        (double b1, double p1, double c1) = RunOpenRoadAmbush(playback: 1.0, saveMidApproach: false);
        (double b60, double p60, double c60) = RunOpenRoadAmbush(playback: 60.0, saveMidApproach: false);
        (double bSave, double pSave, double cSave) = RunOpenRoadAmbush(playback: 16.0, saveMidApproach: true);

        Assert.InRange(Math.Abs(b1 - b60), 0, ChaosSightings.WagonCheckEverySeconds + 0.01);
        Assert.InRange(Math.Abs(b1 - bSave), 0, ChaosSightings.WagonCheckEverySeconds + 0.01);
        Assert.InRange(Math.Abs(p1 - p60), 0, ChaosSightings.WagonCheckEverySeconds + 0.01);
        Assert.InRange(Math.Abs(c1 - c60), 0, 2.0);
        output.WriteLine($"Asymmetric ambush parity: bandSpot=(1x:{b1:F1},60x:{b60:F1},save:{bSave:F1}), playerSpot=(1x:{p1:F1},60x:{p60:F1}), contact=(1x:{c1:F1},60x:{c60:F1}).");
    }

    [Fact]
    public void Off_road_cover_and_storm_let_player_spot_outriders_first_or_slip_past_unseen()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // Part A: Off-road cover (> 25 m off built Grain Road in Fine weather) cuts outriders' lookout to 160 m while
        // player sees 240 m -> player spots the Ridge Outriders FIRST with a timely warning while band remains unaware!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            w.RoadBand.PlaceOnGrainRoad(alongMetres: 1200.0, returning: false, now: w.Clock.Now);
            Spot bandSpot = w.RoadBand.Way!.SpotAt(w.RoadBand.Way.At(w.Clock.Now));

            // Stand ~200 m south-west of the band, > 40 m off the built road centerline -> inside player's 240 m Fine sightline
            // and OUTSIDE outriders' 160 m off-road cover lookout!
            Spot roadSouth = w.Layout.BandGrainRoad.At(1400.0);
            Vector3 offRoadFeet = roadSouth.Feet + new Vector3(-55f, 0f, 0f);
            offRoadFeet.Y = (float)w.Land.ColumnAt(offRoadFeet.X, offRoadFeet.Z).StandY;
            Spot offRoadSpot = new(ChaosMap.Valley, offRoadFeet);

            bool playerCanSee = w.SightingRules.HasSightline(offRoadSpot, bandSpot, w.Clock.Now, out double pDist, out double pCap, out _);
            bool bandCanSee = w.SightingRules.HasBandSightline(bandSpot, offRoadSpot, w.Clock.Now, out double bDist, out double bCap, out _);
            Assert.True(playerCanSee, $"Expected player to see outriders from off-road ridge cover ({pDist:F0} m / {pCap:F0} m).");
            Assert.False(bandCanSee, $"Expected outriders NOT to spot off-road player at {bDist:F0} m (cap {bCap:F0} m).");

            w.Roster.Send(w.Player, Whereabouts.At(offRoadSpot));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();
            Assert.True(w.Sightings.SeesNow("player", ChaosMap.RoadBandId));
            Assert.False(w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"));
            Assert.False(w.RoadBand.HasActiveAmbushOnPlayer());
            output.WriteLine($"Off-road warning: player sees band at {pDist:F0} m (cap {pCap:F0} m), band blind (cap {bCap:F0} m).");
        });

        // Part B: Second run on the same road in Storm (70 m outrider cap vs 85 m player cap) -> player spots the outriders
        // first on the road, receives timely danger stop, then detours off-road around them via C3 field route and slips past unseen!
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Storm, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            w.RoadBand.PlaceOnGrainRoad(alongMetres: 1700.0, returning: false, now: w.Clock.Now);
            GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));

            bool playerSpottedFirst = false;
            double deadline = w.Clock.Now + 900.0;
            for (int guard = 0; guard < 2000 && w.Clock.Now < deadline; guard++)
            {
                if (!playerSpottedFirst && w.Sightings.SeesNow("player", ChaosMap.RoadBandId))
                {
                    playerSpottedFirst = true;
                    Assert.False(w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"),
                        "In Storm (85 m player vs 70 m band), player should spot outriders first!");
                    Assert.Equal(TravelPhase.Paused, w.Travel.Phase);
                    break;
                }
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                if (w.Travel.Phase is TravelPhase.Arrived or TravelPhase.Paused || w.Travel.IsSteppingDown) break;
                w.Travel.Step(0.05);
            }
            Assert.True(playerSpottedFirst, "Expected player to get timely warning first in Storm.");
            Assert.False(w.RoadBand.HasActiveAmbushOnPlayer(), "Outriders must NOT have spotted player yet.");

            // Player heeds the warning and cuts laterally off-road onto the dry ridge beside the Grain Road,
            // then slips past the oncoming outriders in Storm completely unseen!
            Vector3 playerNowFeet = w.PlayerValleyWorldFeet();
            Spot bandSeenAt = ChaosWorld.BestSpatialPartyRecord(w.Sightings.Best("player", ChaosMap.RoadBandId, w.Clock.Now))!.Where!.Value;
            Vector3 towardBand = (bandSeenAt.Feet - playerNowFeet) with { Y = 0 };
            Vector3 fwd = towardBand.LengthSquared() > 1e-4f ? Vector3.Normalize(towardBand) : -Vector3.UnitZ;
            Vector3 right = new(-fwd.Z, 0f, fwd.X);
            // Pick whichever dry diagonal-lateral side (back + right or back + left) keeps clear of the oncoming riders.
            Vector3 lateralTarget = playerNowFeet - fwd * 40f + right * 105f;
            if (w.Land.ColumnAt(lateralTarget.X, lateralTarget.Z).IsUnderWater)
                lateralTarget = playerNowFeet - fwd * 40f - right * 105f;

            GrainRoadPreview detour = w.TravelRules.PlanGrainRoadTrip(
                targetWorldX: lateralTarget.X,
                targetWorldZ: lateralTarget.Z,
                targetLabel: "Ridge side detour",
                allowField: true,
                allowSyncFieldPrepare: true);
            Assert.True(detour.CanSetOut, $"Expected C3 off-road detour around outriders to route cleanly: {detour.Refusal}");
            Assert.Null(w.StartOrRerouteMapTravel(detour, paused: false, playback: 16));

            double detourDeadline = w.Clock.Now + 600.0;
            string? spottedDiag = null;
            for (int guard = 0; guard < 2000 && w.Clock.Now < detourDeadline && w.Travel.Phase == TravelPhase.Moving; guard++)
            {
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                w.Travel.Step(0.05);
                if (spottedDiag is null && w.RoadBand.HasActiveAmbushOnPlayer())
                    spottedDiag = $"spotted at guard={guard} road={w.Travel.Course?.Road.Name} legs={string.Join(",", detour.Legs!.Select(l => $"{l.Road.Name}({l.Distance:0}m)"))} truth={w.SightingRules.DescribeTruthDebug(w.Clock.Now)}";
            }
            Assert.False(w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"),
                $"Off-road Storm detour must slip past outriders unseen ({spottedDiag ?? w.SightingRules.DescribeTruthDebug(w.Clock.Now)}).");
            Assert.False(w.RoadBand.HasActiveAmbushOnPlayer(),
                $"Outriders must never trigger an ambush when slipped past off-road ({spottedDiag ?? w.SightingRules.DescribeTruthDebug(w.Clock.Now)}).");
            output.WriteLine($"Storm + C3 off-road slip-past succeeded cleanly ({w.SightingRules.DescribeTruthDebug(w.Clock.Now)}).");
        });
    }

    [Fact]
    public void Ambush_handover_places_real_actors_and_gear_uses_ChaosNoticing_ring_combat_and_persists_fate_and_C5_grain()
    {
        using EngineTestHost host = EngineTestHost.Create();

        host.Call(engine =>
        {
            using InMemorySaveStore store = new();
            ulong wagonSacksBefore;
            ulong granaryBefore;

            using (ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false, saveStore: store))
            {
                game.Start();
                ChaosWorld w = game.World;
                wagonSacksBefore = w.Convoy.OnWagon;
                granaryBefore = w.Convoy.InGranary;
                Vector3 feet = w.PlayerValleyWorldFeet();
                game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

                // Place Ridge Outriders on Grain Road and converge in Fine weather so they spot player first and force ambush!
                w.RoadBand.PlaceOnGrainRoad(alongMetres: 1900.0, returning: false, now: w.Clock.Now);
                GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
                Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));

                double deadline = w.Clock.Now + 900.0;
                while (w.Clock.Now < deadline)
                {
                    if (w.Travel.Phase == TravelPhase.Paused && w.Meetings.Offer is null)
                        w.Travel.Resume();
                    if (w.Meetings.Offer is { } offer)
                    {
                        if (offer.Journey == ChaosMap.GrainWagonId)
                        {
                            w.Meetings.Pass();
                            if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                        }
                        else if (offer.Journey == ChaosMap.RoadBandId)
                        {
                            Assert.True(offer.Forced);
                            break;
                        }
                    }
                    w.Travel.Step(0.05);
                }
                Assert.NotNull(w.Meetings.Offer);
                Assert.Equal(ChaosMap.RoadBandId, w.Meetings.Offer!.Journey);

                // Forced MeetNow already began stepping down onto cold ground (clock held until streamed).
                // Yield briefly between steps so background voxel collider workers finish on slow CI runners.
                double clockAtHandover = w.Clock.Now;
                Assert.True(w.Travel.IsSteppingDown);
                long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();
                while (w.Travel.IsActive && System.Diagnostics.Stopwatch.GetElapsedTime(waitStart).TotalSeconds < 25.0)
                {
                    game.Step(default, 1f / 60f);
                    if (w.Travel.IsActive) Thread.Sleep(10);
                }

                Assert.False(w.Travel.IsActive);
                Assert.InRange(Math.Abs(w.Clock.Now - clockAtHandover), 0, 1.0);

                // Verify real actors (Vane & Tamsin) are awake with real belongings in their packs!
                Spot? bandWaySpot = w.RoadBand.Way is { } bw ? bw.SpotAt(bw.At(w.Clock.Now)) : null;
                string diag = $"way={w.RoadBand.Way is not null}, inPlay={w.RoadBand.Way?.InPlay}, " +
                    $"leadWhere={w.Ledger.WhereaboutsOf(w.RoadBand.Leader)}, scoutWhere={w.Ledger.WhereaboutsOf(w.RoadBand.Scout)}, " +
                    $"leadGround={(bandWaySpot is Spot bs ? w.GroundAt(bs).ToString() : "none")}, " +
                    $"leadPres={w.Roster.PresenceOf(w.RoadBand.Leader)}, scoutPres={w.Roster.PresenceOf(w.RoadBand.Scout)}, " +
                    $"playerFeet={w.PlayerValleyWorldFeet()}, bandFeet={bandWaySpot?.Feet}";
                Assert.True(w.Roster.PresenceOf(w.RoadBand.Leader) == Presence.Awake, $"Expected Vane Awake on ambush landing: {diag}");
                Assert.True(w.Roster.PresenceOf(w.RoadBand.Scout) == Presence.Awake, $"Expected Tamsin Awake on ambush landing: {diag}");
                Assert.True(w.Roster.TryGet(w.RoadBand.Leader, out Actor? vaneActor));
                Assert.True(Contents.PackOf(vaneActor!) is HoldsThings vanePack && vanePack.Container is not null);
                Assert.True(w.Roster.TryGet(w.RoadBand.Scout, out Actor? tamsinActor));
                Assert.True(Contents.PackOf(tamsinActor!) is HoldsThings tamsinPack && tamsinPack.Container is not null);

                // Verify shared #13145 ChaosNoticing pursuit & map escape refusal ("They're still after you.").
                Assert.True(w.NoticingRules.IsHostile(ChaosRoadBand.LeaderOrigin.Name));
                Assert.True(w.NoticingRules.IsHostile(ChaosRoadBand.ScoutOrigin.Name));
                Assert.Equal(ChaosNoticing.ChasedRefusal, w.SignpostTravelRefusal());

                // Step live ground: outriders pursue via PursuitGoalFor and begin a real Strikes melee blow by ring rules!
                bool sawRingStrike = false;
                for (int i = 0; i < 300; i++)
                {
                    game.Step(default, 1f / 60f);
                    Doing? vaneDoing = w.TryDoingOf(w.RoadBand.Leader);
                    Doing? tamsinDoing = w.TryDoingOf(w.RoadBand.Scout);
                    if (vaneDoing is { } vd && vd.Of(Hands.Right).Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike)
                    {
                        sawRingStrike = true;
                        // Toggling map / attempting travel during a blow is blocked by ThreatUnderWay!
                        Assert.NotNull(w.ThreatUnderWay());
                        break;
                    }
                    if (tamsinDoing is { } td && td.Of(Hands.Right).Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike)
                    {
                        sawRingStrike = true;
                        Assert.NotNull(w.ThreatUnderWay());
                        break;
                    }
                }
                Assert.True(sawRingStrike, "Expected pursuing Ridge outrider to initiate a melee strike via Strikes ring rules.");

                // Defeat both raiders via real Harm pipeline -> OnCrewLost fires automatically, ThreatUnderWay clears,
                // player can safely return to the map, leave, and save!
                w.Harm.Hurt(w.RoadBand.Leader, Blow.Everything("ambush-defense"));
                w.Harm.Hurt(w.RoadBand.Scout, Blow.Everything("ambush-defense"));
                // Let any in-flight blow finish before travelling.
                for (int i = 0; i < 120 && w.ThreatUnderWay() is not null; i++)
                    game.Step(default, 1f / 60f);

                Assert.Null(w.SignpostTravelRefusal());
                Assert.False(w.RoadBand.HasActiveFighters);
                Assert.StartsWith("Saved:", game.SaveByHand());
            }

            // Reload save: verify real fate (Dead) persists and C5 grain accounting is completely preserved!
            using ChaosProduct reloaded = ChaosProduct.ResumeFromStore(engine, store, includeTrees: false);
            reloaded.Start();
            ChaosWorld rw = reloaded.World;
            Assert.Equal(Fate.Dead, rw.Ledger.FateOf(rw.RoadBand.Leader));
            Assert.Equal(Fate.Dead, rw.Ledger.FateOf(rw.RoadBand.Scout));
            Assert.False(rw.RoadBand.HasActiveFighters);
            Assert.Equal(wagonSacksBefore, rw.Convoy.OnWagon);
            Assert.Equal(granaryBefore, rw.Convoy.InGranary);
            output.WriteLine($"Ambush handover + ring combat + save/reload verified; C5 grain intact (wagon={rw.Convoy.OnWagon}, granary={rw.Convoy.InGranary}).");
        });
    }

    [Fact]
    public void Outriders_map_states_report_follow_last_seen_tracks_and_lost_trail_never_leak_truth()
    {
        using EngineTestHost host = EngineTestHost.Create();

        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            // 1. Fresh start: Ridge Outriders are patrolling BandRidgeRoad (Painted Heights road); player map shows ZERO outrider pin!
            Assert.Equal(ChaosMap.BandRidgeRoadName, w.RoadBand.Way!.Road.Name);
            Assert.DoesNotContain(w.BuildReliefMapIntel(feet, "Fine").KnownMovers, m => m.Id == ChaosMap.RoadBandId);

            // 2. Deliver a dated report from Captain Mercer at Bridge #1 while the real outriders are > 1 km away.
            w.RoadBand.PlaceOnGrainRoad(alongMetres: 1800.0, returning: false, now: w.Clock.Now);
            ChaosRoadBridge br1 = w.Layout.FindBridge(1)!;
            Spot br1Spot = w.Layout.BandGrainRoad.At(Math.Max(1.0, br1.StartAlong - 2.0));
            w.DeliverPartyReport(ChaosMap.RoadBandId, "mercer", br1Spot, w.Clock.Now - 600.0,
                "Ridge outriders spotted near Bridge #1 headed south");

            ReliefMapMover repMover = Assert.Single(w.BuildReliefMapIntel(feet, "Fine").KnownMovers, m => m.Id == ChaosMap.RoadBandId);
            Assert.Equal("report", repMover.SightingKind);
            Assert.False(repMover.InSightNow);
            Spot realBand = w.RoadBand.Way!.SpotAt(w.RoadBand.Way.At(w.Clock.Now));
            Assert.True(double.Hypot(repMover.WorldX - realBand.Feet.X, repMover.WorldZ - realBand.Feet.Z) > 900.0,
                "Dated outrider report must stay frozen at Bridge #1 and never leak live band position.");

            // 3. Seeing Bridge #1 empty with no band tracks marks Lost trail strictly from sightline!
            Spot vantage = w.Layout.BandGrainRoad.At(br1.StartAlong + 80.0);
            w.Roster.Send(w.Player, Whereabouts.At(vantage));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();
            Assert.True(w.IsPartyTrailLost(ChaosMap.RoadBandId, w.Clock.Now));
            ReliefMapIntel lostIntel = w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine");
            Assert.NotNull(lostIntel.LostTrail);
            Assert.Equal(ChaosMap.RoadBandId, lostIntel.LostTrail!.Value.Id);

            // 4. Stamp fresh band tracks at Bridge #1 and walk up close -> Road tracks supersede Lost trail!
            w.RoadTraces.Leaves($"{ChaosMap.RoadBandId} (outbound) at bridge-1", w.Clock.Now - 120.0, br1Spot);
            w.Roster.Send(w.Player, Whereabouts.At(br1Spot));
            w.Roster.Step(w.Clock.Now);
            w.RefreshPlayerSightings();
            Assert.False(w.IsPartyTrailLost(ChaosMap.RoadBandId, w.Clock.Now));
            ReliefMapMover trackMover = Assert.Single(w.BuildReliefMapIntel(w.PlayerValleyWorldFeet(), "Fine").KnownMovers, m => m.Id == ChaosMap.RoadBandId);
            Assert.Equal("trail", trackMover.SightingKind);
            Assert.Contains("Boot & hoof tracks", trackMover.Summary, StringComparison.OrdinalIgnoreCase);

            // 5. Verify developer truth readout includes BOTH wagon and band asymmetric LOS.
            string truth = w.SightingRules.DescribeTruthDebug(w.Clock.Now);
            Assert.Contains("band=[", truth);
            Assert.Contains("bLos=(", truth);
            output.WriteLine($"Band states verified; truth: {truth}");
        });
    }

    [Fact]
    public void Review_regressions_no_stale_ambush_timer_ridge_tracks_repeat_warning_and_combat_journey_hold()
    {
        using EngineTestHost host = EngineTestHost.Create();

        // R13144-7: Default ridge tracks must report the ridge road & compass heading, NEVER Northbank/Redgate.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Road ridge = w.Layout.BandRidgeRoad!;
            Road ridgeBack = w.Layout.BandRidgeRoadReturn!;

            Trace ridgeUp = new(1, $"{ChaosMap.RoadBandId} (ridge-up) at ridge-foot", w.Clock.Now, ridgeBack.At(0));
            Trace ridgeDown = new(2, $"{ChaosMap.RoadBandId} (ridge-down) at ridge-head", w.Clock.Now, ridge.At(0));
            string upHeading = ChaosSightings.DescribeTrackHeading(ridgeUp, w.Layout.BandRidgeRoadLabel);
            string downHeading = ChaosSightings.DescribeTrackHeading(ridgeDown, w.Layout.BandRidgeRoadLabel);
            Assert.Contains(w.Layout.BandRidgeRoadLabel, upHeading, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("up ", upHeading, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Northbank", upHeading, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Redgate", upHeading, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(w.Layout.BandRidgeRoadLabel, downHeading, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("down ", downHeading, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Northbank", downHeading, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Redgate", downHeading, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("ridge-up", ChaosRoadBand.TrackDirectionTag(ChaosMap.BandRidgeRoadReturnName));
            Assert.Equal("ridge-down", ChaosRoadBand.TrackDirectionTag(ChaosMap.BandRidgeRoadName));
        });

        // R13144-6 & R13144-8: Breaking LOS clears ambush immediately (zero 180 s timer!), and exiting 350 m range
        // yields a fresh danger warning & pause when the same patrol returns on a later trip.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            w.RoadBand.PlaceOnGrainRoad(alongMetres: 1900.0, returning: false, now: w.Clock.Now);
            GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));

            // Advance until both band & player have spotted each other (first encounter danger stop).
            bool firstWarn = false;
            double deadline = w.Clock.Now + 600.0;
            while (w.Clock.Now < deadline)
            {
                if (w.Sightings.SeesNow("player", ChaosMap.RoadBandId) && w.Travel.Phase == TravelPhase.Paused)
                {
                    firstWarn = true;
                    break;
                }
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                w.Travel.Step(0.05);
            }
            Assert.True(firstWarn, "Expected first danger pause when spotting outriders.");
            Assert.True(w.RoadBand.HasActiveAmbushOnPlayer());

            // R13144-10: Start Follow / Trail while outriders are visible, then manually reroute AWAY from them
            // while they remain visible -> both EscortingWagon and EscortingPartyId must clear and subsequent
            // sighting ticks must NOT steer the player back toward the outriders!
            Assert.Null(w.StartFollowingParty(ChaosMap.RoadBandId));
            Assert.Equal(ChaosMap.RoadBandId, w.WagonTrail.ActiveFollowPartyId);
            GrainRoadPreview awayToRedgate = w.TravelRules.PlanGrainRoadTrip(targetQuery: "redgate", allowField: false);
            Assert.True(awayToRedgate.CanSetOut);
            Assert.Null(w.StartOrRerouteMapTravel(awayToRedgate, paused: false, playback: 16));
            Assert.Null(w.WagonTrail.ActiveFollowPartyId);
            Assert.False(w.WagonTrail.EscortingWagon);
            string chosenDest = w.Travel.Destination!;
            for (int tick = 0; tick < 8 && w.Travel.Phase == TravelPhase.Moving; tick++)
            {
                w.Travel.Step(0.5);
                Assert.Null(w.WagonTrail.ActiveFollowPartyId);
                Assert.Equal(chosenDest, w.Travel.Destination);
            }

            // Re-approach slightly to re-confirm live sighting, then verify R13144-6 Storm LOS break!
            GrainRoadPreview backNorth = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(backNorth, paused: false, playback: 16));
            double reSpotDeadline = w.Clock.Now + 300.0;
            while (w.Clock.Now < reSpotDeadline && !w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"))
            {
                if (w.Travel.Phase == TravelPhase.Paused && w.Meetings.Offer is null) w.Travel.Resume();
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                w.Travel.Step(0.05);
            }
            Assert.True(w.RoadBand.HasActiveAmbushOnPlayer());

            // R13144-6: Drop Storm so LOS breaks immediately -> HasActiveAmbushOnPlayer MUST immediately clear (zero 180 s timer)!
            game.Country.WeatherSystem.Have(ChaosWeather.Storm, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            w.Travel.Resume();
            w.Travel.Step(0.5);
            Assert.False(w.Sightings.SeesNow(ChaosMap.RoadBandId, "player"));
            Assert.False(w.RoadBand.HasActiveAmbushOnPlayer(),
                "Breaking sight must immediately clear ambush state with zero separate 180 s timer.");

            // R13144-8: Retreat south past the 350 m exit range back toward Redgate, restore Fine weather,
            // then set out north again -> MUST warn & pause again on the fresh encounter!
            w.Travel.Reverse(resume: true);
            double exitDeadline = w.Clock.Now + 400.0;
            while (w.Clock.Now < exitDeadline && w.Travel.Phase == TravelPhase.Moving)
            {
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                w.Travel.Step(0.05);
            }
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);
            w.RoadBand.PlaceOnGrainRoad(alongMetres: 1900.0, returning: false, now: w.Clock.Now);
            GrainRoadPreview secondTrip = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(secondTrip, paused: false, playback: 16));

            bool secondWarn = false;
            double secondDeadline = w.Clock.Now + 600.0;
            while (w.Clock.Now < secondDeadline)
            {
                if (w.Sightings.SeesNow("player", ChaosMap.RoadBandId) && w.Travel.Phase == TravelPhase.Paused)
                {
                    secondWarn = true;
                    break;
                }
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                w.Travel.Step(0.05);
            }
            Assert.True(secondWarn, "Later trip encountering the patrol again must still raise a danger pause (not silenced by Reacquired).");
        });

        // R13144-9: During live ambush pursuit, journey road progress stays suspended (no phantom moving patrol),
        // MotionAt tracks Vane's actual live spot, and breaking pursuit walks Vane back instead of snapping ahead.
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ChaosWorld w = game.World;
            Vector3 feet = w.PlayerValleyWorldFeet();
            game.Country.WeatherSystem.Have(ChaosWeather.Fine, feet.X, feet.Z, w.Clock.Now, lastsHours: 24, radiusMetres: 24_000);

            w.RoadBand.PlaceOnGrainRoad(alongMetres: 1900.0, returning: false, now: w.Clock.Now);
            GrainRoadPreview toNb = w.TravelRules.PlanGrainRoadTrip(targetQuery: "northbank", allowField: false);
            Assert.Null(w.StartOrRerouteMapTravel(toNb, paused: false, playback: 16));

            double deadline = w.Clock.Now + 900.0;
            while (w.Clock.Now < deadline)
            {
                if (w.Travel.Phase == TravelPhase.Paused && w.Meetings.Offer is null) w.Travel.Resume();
                if (w.Meetings.Offer is { Journey: ChaosMap.GrainWagonId })
                {
                    w.Meetings.Pass();
                    if (w.Travel.Phase == TravelPhase.Paused) w.Travel.Resume();
                }
                else if (w.Meetings.Offer is { Journey: ChaosMap.RoadBandId })
                {
                    break;
                }
                w.Travel.Step(0.05);
            }
            long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();
            while (w.Travel.IsActive && System.Diagnostics.Stopwatch.GetElapsedTime(waitStart).TotalSeconds < 25.0)
            {
                game.Step(default, 1f / 60f);
                if (w.Travel.IsActive) Thread.Sleep(10);
            }
            Assert.False(w.Travel.IsActive);

            double bodyAtFightStart = w.RoadBand.Way!.Body;
            // Displace Vane 12 m off the road while fighting and step 60 frames (~1 s of live play).
            Standing vaneBefore = w.Roster.StandingOf(w.RoadBand.Leader);
            Vector3 kitedScene = vaneBefore.Feet + new Vector3(12f, 0f, 0f);
            w.Roster.Walk(w.RoadBand.Leader, kitedScene, vaneBefore.Yaw);
            for (int i = 0; i < 60; i++)
                game.Step(default, 1f / 60f);

            // Road journey Body must stay frozen during combat (never advancing down the road while Vane fights!).
            Assert.Equal(bodyAtFightStart, w.RoadBand.Way!.Body, 3);
            Assert.Equal("combat", w.RoadBand.Way.Held?.By);
            // RoadMotion supplied to RoadRanges/RoadSightings must report Vane's actual live spot (Standing), not a moving journey!
            RoadMotion liveMotion = w.RoadBand.MotionAt(w.Clock.Now);
            Assert.False(liveMotion.IsMoving);
            Vector3 liveVaneValley = w.Atlas.In(ChaosMap.Valley, w.Roster.Where(w.RoadBand.Leader)!.Value).Feet;
            Vector3 motionValley = w.Atlas.In(ChaosMap.Valley, liveMotion.Stationary).Feet;
            Assert.True(double.Hypot(liveVaneValley.X - motionValley.X, liveVaneValley.Z - motionValley.Z) < 0.5,
                "Band RoadMotion must track Vane's actual live position during combat.");

            // Break pursuit while Vane is still > 5 m off the road -> next tick must NOT snap Vane straight back onto the road!
            w.NoticingRules.ClearHostile(ChaosRoadBand.LeaderOrigin.Name);
            w.NoticingRules.ClearHostile(ChaosRoadBand.ScoutOrigin.Name);
            w.Notices.Forget(ChaosRoadBand.LeaderOrigin.Name);
            w.Notices.Forget(ChaosRoadBand.ScoutOrigin.Name);
            Vector3 vaneAfterBreak = w.Roster.StandingOf(w.RoadBand.Leader).Feet;
            Vector3 offsetFar = vaneAfterBreak + new Vector3(14f, 0f, 0f);
            w.Roster.Walk(w.RoadBand.Leader, offsetFar, vaneBefore.Yaw);
            game.Step(default, 1f / 60f);
            Vector3 vaneOneFrameLater = w.Roster.StandingOf(w.RoadBand.Leader).Feet;
            Assert.True(Vector3.Distance(offsetFar, vaneOneFrameLater) < 1.0f,
                $"Breaking pursuit must walk Vane back smoothly instead of snapping to the road (moved {Vector3.Distance(offsetFar, vaneOneFrameLater):F2} m in 1 frame).");
            Assert.Equal("rejoining-road", w.RoadBand.Way.Held?.By);
            output.WriteLine("R13144-6..9 review regressions verified cleanly.");
        });
    }
}
