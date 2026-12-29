using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Towns;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Towns;
using Xunit;

namespace Chaos.Tests;

public sealed class WinterPorteTownTests
{
    private sealed class QuietTownRules : ITownRules;

    [Theory]
    [InlineData(1ul)]
    [InlineData(2ul)]
    [InlineData(7ul)]
    [InlineData(11ul)]
    [InlineData(19ul)]
    [InlineData(30ul)]
    public void Winter_Porte_describes_itself_with_zero_town_faults_and_clean_drawing(ulong seed)
    {
        ChaosLand land = LandTests.ReadOnlySeed(seed);
        ChaosPorteTownSource source = new(land.WinterPorte, seed);
        RustyWorlds.Towns.Towns towns = new(source, new QuietTownRules());
        Town porte = towns[ChaosMap.WinterPorte];

        IReadOnlyList<TownFault> faults = TownFaults.Of(porte);
        Assert.True(faults.Count == 0,
            $"Seed {seed} reported {faults.Count} town faults:\n" + string.Join('\n', faults.Select(f => $"  [{f.Kind}] b={f.Building} at {f.At}: {f.Says}")));

        Assert.NotNull(porte.Plan);
        Assert.Contains(porte.Plan!.WaysIn, w => w.Name == ChaosPorteTownSource.SouthGateWay && w.Open && w.Width >= 3.5f);
        Assert.Contains(porte.Plan.WaysIn, w => w.Name == ChaosPorteTownSource.FerryLandingWay && w.Open);
        Assert.True(porte.Buildings.Count >= 20, $"Expected >= 20 buildings + open air, got {porte.Buildings.Count}.");

        // Verify key harbour/market capacities exist.
        int beds = porte.Buildings.Sum(b => b.RoomFor(ChaosTownGood.Bed));
        int guestBeds = porte.Buildings.Sum(b => b.RoomFor(ChaosTownGood.GuestBed));
        int watchPosts = porte.Buildings.Sum(b => b.RoomFor(ChaosTownGood.Watch));
        int stalls = porte.Buildings.Sum(b => b.RoomFor(ChaosTownGood.Market));
        int publicSeats = porte.Buildings.Sum(b => b.RoomFor(ChaosTownGood.PublicSeat));
        int standSpots = porte.Buildings.Sum(b => b.RoomFor(ChaosTownGood.Stand));

        Assert.True(beds >= 24, $"Expected >= 24 resident beds, got {beds}.");
        Assert.True(guestBeds >= 6, $"Expected >= 6 guest beds, got {guestBeds}.");
        Assert.True(watchPosts >= 2, $"Expected >= 2 gate watch posts, got {watchPosts}.");
        Assert.True(stalls >= 4, $"Expected >= 4 Silk Market stalls, got {stalls}.");
        Assert.True(publicSeats >= 4, $"Expected >= 4 public seats/benches, got {publicSeats}.");
        Assert.True(standSpots >= 20, $"Expected >= 20 open-air standing spots, got {standSpots}.");

        // Verify TownDrawing SVG renders cleanly with zero faults and includes key building names.
        string svg = new TownDrawing { ColorOf = ChaosTownGood.ColorOf, NameOf = _ => ChaosPorteSite.SiteName }.Of(porte);
        Assert.Contains("<svg", svg);
        Assert.Contains("Nothing is wrong with it.", svg);
        Assert.Contains("Customs House", svg);
        Assert.Contains("Silk Mercer", svg);
    }

    [Fact]
    public void Reporting_house_damage_updates_town_rooms_and_survives_save_restore()
    {
        ChaosLand land = LandTests.ReadOnlySeed(7);
        ChaosPorteTownSource source = new(land.WinterPorte, 7);
        RustyWorlds.Towns.Towns towns = new(source, new QuietTownRules());
        Town porte = towns[ChaosMap.WinterPorte];

        int? customsNum = source.BuildingNumberForHouseId("quay/1/0/stamp/home/customs");
        Assert.NotNull(customsNum);
        int num = customsNum!.Value;

        Assert.True(porte.BuildingOf(num)!.RoomFor(ChaosTownGood.Bed) > 0);
        Assert.True(porte.BuildingOf(num)!.RoomFor(ChaosTownGood.GuestBed) > 0);

        // Shelled/breached Customs House loses beds, shelter, and port counter.
        porte.Say(source.RecordDamage(num, roofLost: true, gone: false));
        Assert.Equal(0, porte.BuildingOf(num)!.RoomFor(ChaosTownGood.Bed));
        Assert.Equal(0, porte.BuildingOf(num)!.RoomFor(ChaosTownGood.GuestBed));
        Assert.Equal(ChaosTownGood.RuinKind, porte.BuildingOf(num)!.Kind);
        Assert.Empty(TownFaults.Of(porte));

        // Round-trip Towns state into a fresh Towns instance.
        IReadOnlyList<TownState> saved = towns.Read();
        Assert.NotEmpty(saved);

        ChaosPorteTownSource restoredSource = new(land.WinterPorte, 7);
        restoredSource.SyncFromSaved(saved);
        RustyWorlds.Towns.Towns restoredTowns = new(restoredSource, new QuietTownRules());
        restoredTowns.Restore(saved);
        Town restoredPorte = restoredTowns[ChaosMap.WinterPorte];

        Assert.Equal(0, restoredPorte.BuildingOf(num)!.RoomFor(ChaosTownGood.Bed));
        Assert.Equal(ChaosTownGood.RuinKind, restoredPorte.BuildingOf(num)!.Kind);
        Assert.Empty(TownFaults.Of(restoredPorte));
    }

    [Fact]
    public void Residents_sleep_when_away_follow_single_clock_across_8_13_23_and_survive_district_swap_and_reload()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            // 1. At Redgate (~4.6 km away), Winter Porte residents are completely asleep with zero grid/crowd overhead.
            Assert.False(game.World.Porte.IsAwake);
            Assert.Equal(0, game.World.Porte.AwakeCount);
            Assert.Null(game.World.Porte.Grid);
            Assert.Null(game.World.Porte.Crowd);

            // 2. Advance to 08:00 (MorningWork) and arrive at Winter Porte.
            game.AdvanceToHour(8.0);
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);

            Assert.True(game.World.Porte.IsAwake);
            Assert.NotNull(game.World.Porte.Grid);
            Assert.NotNull(game.World.Porte.Crowd);
            Assert.True(game.World.Porte.AwakeCount >= 18, $"Expected most residents awake at 08:00, got {game.World.Porte.AwakeCount}.");

            ActorId sera = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-sera"));
            ActorId corin = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-corin"));
            ActorId pip = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-pip"));

            // At 08:00: Sera holds South Gate watch, Pip tends a Silk Market stall, Corin sleeps after night watch.
            Being? seraAt8 = game.World.Porte.Reasons.Now(sera, game.World.Clock.Now);
            Being? pipAt8 = game.World.Porte.Reasons.Now(pip, game.World.Clock.Now);
            Being? corinAt8 = game.World.Porte.Reasons.Now(corin, game.World.Clock.Now);
            Assert.Equal(ChaosTownGood.Watch, seraAt8?.Seat?.For);
            Assert.Equal(ChaosTownGood.Market, pipAt8?.Seat?.For);
            Assert.Equal(ChaosTownGood.Bed, corinAt8?.Seat?.For);

            // 3. Leave Winter Porte for another district (Still Current takes over), advance to 13:00, and reload from save.
            game.GoTo("still_current");
            game.Step(default, 1f / 60f);
            game.Country.Step(game.Player.Feet);
            Assert.False(game.World.Porte.IsAwake);
            Assert.Equal(0, game.World.Porte.AwakeCount);

            game.AdvanceToHour(13.0);
            game.ReloadInPlace();

            // Return to Winter Porte at 13:00 (Noon) after save/reload: Sera still holds gate watch, Pip rests at noon, Corin is awake!
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);

            sera = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-sera"));
            corin = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-corin"));
            pip = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-pip"));

            Being? seraAt13 = game.World.Porte.Reasons.Now(sera, game.World.Clock.Now);
            Being? pipAt13 = game.World.Porte.Reasons.Now(pip, game.World.Clock.Now);
            Being? corinAt13 = game.World.Porte.Reasons.Now(corin, game.World.Clock.Now);
            Assert.Equal(ChaosTownGood.Watch, seraAt13?.Seat?.For);
            Assert.NotEqual(ChaosTownGood.Market, pipAt13?.Seat?.For);
            Assert.NotEqual(ChaosTownGood.Bed, corinAt13?.Seat?.For);
            Assert.Equal(Presence.Awake, game.World.Roster.PresenceOf(corin));

            // 4. Leave again, advance to 23:00 (Night), return to Winter Porte: Corin is now on night watch at South Gate while townsfolk sleep!
            game.GoTo("redgate");
            game.Step(default, 1f / 60f);
            Assert.False(game.World.Porte.IsAwake);

            game.AdvanceToHour(23.0);
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);

            Being? corinAt23 = game.World.Porte.Reasons.Now(corin, game.World.Clock.Now);
            Being? seraAt23 = game.World.Porte.Reasons.Now(sera, game.World.Clock.Now);
            Assert.Equal(ChaosTownGood.Watch, corinAt23?.Seat?.For);
            Assert.Equal(ChaosTownGood.Bed, seraAt23?.Seat?.For);
            Assert.Equal(Presence.Awake, game.World.Roster.PresenceOf(corin));
            Assert.True(game.World.Porte.AwakeCount < 14, $"Expected non-enterable sleepers retired behind doors at 23:00, got {game.World.Porte.AwakeCount} visible.");
        });
    }

    [Fact]
    public void Residents_walk_with_shared_crowd_at_morning_bell_without_getting_stuck_and_turn_only_when_spoken_to()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            // Arrive at Winter Porte right before 08:00 (07:59:58) so the 08:00 work shift transition happens live in front of us!
            game.AdvanceToHour(7.999);
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);
            Assert.True(game.World.Porte.IsAwake);

            game.World.Porte.AllTowns.Step(most: 500);
            IReadOnlyList<TownFault> liveFaults = TownFaults.Of(game.World.Porte.Town);
            Assert.True(liveFaults.Count == 0, $"Live SpotCheck produced {liveFaults.Count} faults:\n" + string.Join("\n", liveFaults.Select(f => $"  [{f.Kind}] b={f.Building} at={f.At} {f.Says}")));

            ActorId sera = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-sera"));
            ActorId pip = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-pip"));
            Vector3 pipBefore = game.World.Roster.StandingOf(pip).Feet;

            // Step 8 seconds of live play across 08:00 so staggered departures trigger and residents walk via WalkCrowd.
            for (int i = 0; i < 480; i++)
                game.Step(default, 1f / 60f);

            Vector3 pipAfter = game.World.Roster.StandingOf(pip).Feet;
            Assert.True(Vector3.Distance(pipBefore, pipAfter) > 0.5f,
                $"Expected Pip to walk toward the Silk Market after 08:00; moved only {Vector3.Distance(pipBefore, pipAfter):F2} m.");
            Assert.Equal(0, game.World.Porte.TimesStuck);

            // Stand beside Sera without speaking: she keeps her South Gate watch facing, not turning toward the player.
            Standing seraStand = game.World.Roster.StandingOf(sera);
            float watchYaw = seraStand.Yaw;
            Vector3 besideSera = seraStand.Feet + new Vector3(1.6f, 0f, 0f);
            game.Player.Place(besideSera, -90f, onFloor: true);
            for (int i = 0; i < 30; i++) game.Step(default, 1f / 60f);
            float yawBeforeTalk = game.World.Roster.StandingOf(sera).Yaw;
            Assert.True(MathF.Abs(MathF.IEEERemainder(yawBeforeTalk - watchYaw, MathF.Tau)) < 0.25f,
                "Gate watch should keep their watch facing until spoken to.");

            // Speak with Sera: she turns toward the player and responds with her watch line.
            string line = game.World.Porte.SpeakWith("porte-sera");
            Assert.Contains("Sera Vance", line);
            Assert.Contains("South Gate", line);
            for (int i = 0; i < 30; i++) game.Step(default, 1f / 60f);
            float yawAfterTalk = game.World.Roster.StandingOf(sera).Yaw;
            float toPlayerYaw = RustyWorlds.Walking.Facing.Yaw(game.Player.Feet - game.World.Roster.StandingOf(sera).Feet);
            Assert.True(MathF.Abs(MathF.IEEERemainder(yawAfterTalk - toPlayerYaw, MathF.Tau)) < 0.25f,
                $"Expected Sera to turn toward player when spoken to (now {yawAfterTalk:F2}, target {toPlayerYaw:F2}).");
        });
    }

    [Fact]
    public void A_bomb_death_and_house_displacement_survive_the_next_shift_and_reload()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            game.AdvanceToHour(23.0);
            game.GoTo("porte-quay");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);

            // A fatal injury releases the seat even if the body is still here.
            ActorId corin = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-corin"));
            game.World.Harm.Hurt(corin, new Blow(50.0, WeaponIds.BombThrow, game.World.Player));
            Assert.Equal(Fate.Dead, game.World.Ledger.FateOf(corin));
            Assert.Equal(0, game.World.ReviveDownedTownsfolk());
            Assert.Null(game.World.Porte.Reasons.Now(corin, game.World.Clock.Now)?.Seat);

            // 2. Blast the Customs House past RoofLossCubeThreshold: Town loses Customs beds, Olen is displaced to a GuestBed, and save/reload preserves it!
            ActorId olen = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-olen"));
            int? customsNum = game.World.Porte.Source.BuildingNumberForHouseId("quay/1/0/stamp/home/customs");
            Assert.NotNull(customsNum);
            Being? olenBefore = game.World.Porte.Reasons.Now(olen, game.World.Clock.Now);
            Assert.Equal(customsNum, olenBefore?.Seat?.Building);
            Assert.Equal(ChaosTownGood.Bed, olenBefore?.Seat?.For);

            // Detonate directly on Customs House's hall voxels to carve > 120 cubes.
            PorteHouse customsHouse = Assert.Single(game.Country.ValleyTown.Blueprint!.Houses, h => h.Id == "quay/1/0/stamp/home/customs");
            Vector3 anchor = game.Country.ValleyTown.Blueprint.Origin - new Vector3(game.Country.OriginX, 0f, game.Country.OriginZ);
            Vector3 wallHit = anchor + customsHouse.Hinge + Vector3.UnitY * 1.2f;
            int carved = game.Country.ValleyTown.Damage(wallHit, radius: 3.0f, power: 8.0f, target: 0, out _);
            Assert.True(carved >= ChaosValleyTown.RoofLossCubeThreshold, $"Expected >= {ChaosValleyTown.RoofLossCubeThreshold} carved cubes, got {carved}.");

            Assert.Equal(0, game.World.Porte.Town.BuildingOf(customsNum!.Value)!.RoomFor(ChaosTownGood.Bed));
            Being? olenAfter = game.World.Porte.Reasons.Now(olen, game.World.Clock.Now);
            Assert.NotNull(olenAfter);
            Assert.Equal("no home any more", olenAfter!.Reason);
            Assert.NotEqual(customsNum, olenAfter.Seat?.Building);
            Assert.Equal(ChaosTownGood.GuestBed, olenAfter.Seat?.For);

            // Save & reload preserves Customs House damage and Olen's displaced guest bed.
            game.ReloadInPlace();
            olen = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-olen"));
            Assert.Equal(0, game.World.Porte.Town.BuildingOf(customsNum.Value)!.RoomFor(ChaosTownGood.Bed));
            Being? olenReloaded = game.World.Porte.Reasons.Now(olen, game.World.Clock.Now);
            Assert.Equal("no home any more", olenReloaded?.Reason);
            Assert.Equal(ChaosTownGood.GuestBed, olenReloaded?.Seat?.For);
            game.AdvanceToHour(13);
            Assert.Equal(Fate.Dead, game.World.Ledger.FateOf(corin));
            Assert.Null(game.World.Porte.Reasons.Now(corin, game.World.Clock.Now)?.Seat);
            Assert.Contains("Dead", game.World.Porte.DescribeResidents());
        });
    }

    [Fact]
    public void Noon_silk_market_is_lively_and_paired_residents_face_counters_or_partners()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            game.AdvanceToHour(12.5);
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);
            Assert.True(game.World.Porte.IsAwake);

            game.World.Porte.AllTowns.Step(most: 500);
            IReadOnlyList<TownFault> liveFaults = TownFaults.Of(game.World.Porte.Town);
            Assert.True(liveFaults.Count == 0,
                $"Noon live SpotCheck produced {liveFaults.Count} faults:\n" + string.Join("\n", liveFaults.Select(f => $"  [{f.Kind}] b={f.Building} at={f.At} {f.Says}")));

            ChaosPorteSite port = game.Country.Land.WinterPorte;
            int inMarket = 0;
            int hawkersTending = 0;
            foreach (PorteResidentSpec spec in ChaosPorteDay.Residents)
            {
                ActorId who = game.World.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, spec.OriginName));
                if (game.World.Roster.PresenceOf(who) != Presence.Awake) continue;
                Being? being = game.World.Porte.Reasons.Now(who, game.World.Clock.Now);
                if (being?.Seat?.For == ChaosTownGood.Market) hawkersTending++;

                Standing stand = game.World.Roster.StandingOf(who);
                Vector3 inTown = new Vector3(stand.Feet.X + game.Country.OriginX, stand.Feet.Y, stand.Feet.Z + game.Country.OriginZ) - port.Origin;
                if (inTown.X is >= 18f and <= 66f && inTown.Z is >= 26f and <= 58f)
                    inMarket++;
            }

            Assert.True(hawkersTending >= 2, $"Expected >= 2 hawkers staffing Silk Market stalls at noon, got {hawkersTending}.");
            Assert.True(inMarket >= 10, $"Expected lively noon Silk Market (>= 10 residents in square), got {inMarket}.");

            // Verify conversational market pairs and Customs clerks face across toward each other rather than parallel walls.
            IReadOnlyList<TownSpot> openSpots = game.World.Porte.Source.Model.OpenAirSpots;
            TownSpot? chatA = openSpots.FirstOrDefault(s => s.Name == "market-chat-1a");
            TownSpot? chatB = openSpots.FirstOrDefault(s => s.Name == "market-chat-1b");
            Assert.NotNull(chatA);
            Assert.NotNull(chatB);
            Vector3 ab = Vector3.Normalize(chatB!.At.Feet - chatA!.At.Feet);
            Assert.True(Vector3.Dot(RustyWorlds.Walking.Facing.Forward(chatA.At.Yaw), ab) > 0.9f, "market-chat-1a should face partner 1b.");
            Assert.True(Vector3.Dot(RustyWorlds.Walking.Facing.Forward(chatB.At.Yaw), -ab) > 0.9f, "market-chat-1b should face partner 1a.");

            int customsNum = game.World.Porte.Source.BuildingNumberForHouseId("quay/1/0/stamp/home/customs")!.Value;
            IReadOnlyList<TownSpot> customsSpots = game.World.Porte.Source.Spots(ChaosMap.WinterPorte, customsNum)!;
            TownSpot desk = Assert.Single(customsSpots, s => s.Name == "customs-desk");
            TownSpot tally = Assert.Single(customsSpots, s => s.Name == "customs-tally");
            float dotClerks = Vector3.Dot(RustyWorlds.Walking.Facing.Forward(desk.At.Yaw), RustyWorlds.Walking.Facing.Forward(tally.At.Yaw));
            Assert.True(dotClerks < 0.5f, $"Customs clerks should angle toward each other across the counter, not stand parallel (dot={dotClerks:F2}).");
        });
    }
}
