using System.Text.Json;
using Chaos.Land;
using Chaos.Residents;
using Chaos.Residents.Core;
using Chaos.Towns;
using Chaos.World;
using RustyWorlds.Actors;
using RustyWorlds.Towns;

namespace Chaos.Tests;

public sealed class PeopleRecipesTests
{
    [Fact]
    public void All_sets_trades_and_places_validate_against_real_content_with_zero_errors()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            IReadOnlyList<PlacePeopleSpec> places = ChaosPeopleCatalog.LoadAllPlaces(engine);
            Assert.Contains(places, p => p.Place == "winter-porte");

            ValidationReport report = chaos.ValidateAll(engine, places);
            Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Errors.Select(e => $"{e.Scope}: {e.Message}")));
            Assert.Empty(report.Twins);

            // Confirm Winter Porte keeps all 20 existing origin IDs and names cleanly.
            PlacePeopleSpec porteSpec = places.Single(p => p.Place == "winter-porte");
            IReadOnlyList<DrawnPerson> porte = PlacePeopleGenerator.Generate(chaos.Catalog, porteSpec);
            Assert.Equal(ChaosPorteDay.Residents.Length, porte.Count);
            Assert.Equal(
                ChaosPorteDay.Residents.Select(r => r.OriginName),
                porte.Select(p => p.Id));
            Assert.Equal(
                ChaosPorteDay.Residents.Select(r => r.DisplayName),
                porte.Select(p => p.Name));

            // Check specific art/lead edge cases on Winter Porte.
            DrawnPerson sera = porte.Single(p => p.Id == "porte-sera");
            Assert.Equal("gate_watch", sera.Trade);
            Assert.Equal("day", sera.Shift);
            Assert.Equal("f", sera.Frame);
            Assert.Equal("quay_guard", sera.Set);
            Assert.Equal("deep-water", sera.Livery);
            Assert.Equal("lantern", sera.Cut);
            Assert.Equal("lantern-cap", sera.Hat);
            Assert.True(sera.IsGuard);

            DrawnPerson corin = porte.Single(p => p.Id == "porte-corin");
            Assert.Equal("gate_watch", corin.Trade);
            Assert.Equal("night", corin.Shift);
            Assert.Equal("m", corin.Frame);
            Assert.Equal("quay_guard", corin.Set);
            Assert.Equal("deep-water", corin.Livery);
            Assert.Equal("sentinel", corin.Cut);
            Assert.Equal("watch-fez", corin.Hat);

            DrawnPerson olen = porte.Single(p => p.Id == "porte-olen");
            Assert.Equal("harbour_master", olen.Trade);
            Assert.Equal(AdultAge.Older, olen.Age);
            Assert.Equal(MeansBand.Comfortable, olen.Means);
            Assert.Equal("council", olen.Cut);

            DrawnPerson miri = porte.Single(p => p.Id == "porte-miri");
            Assert.Equal("customs_registrar", miri.Trade);
            Assert.Equal("ledger", miri.Cut);

            DrawnPerson lin = porte.Single(p => p.Id == "porte-lin");
            Assert.True(lin.IsOutsider);
            Assert.Equal("still_current", lin.People);
            Assert.Equal("still_current", lin.Set);
        });
    }

    [Fact]
    public void Inserting_a_resident_early_or_growing_trade_counts_changes_nobody_else()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;

            PlacePeopleSpec baseline = new(
                Place: "harbour-test",
                Seed: 42,
                People: "winter_porte",
                Allegiance: "winter_porte",
                Guard: new PlaceGuardSpec("quay_guard", "deep-water"),
                Outsiders: new PlaceOutsidersSpec(0.2, new() { ["utilitarian"] = 2, ["long_caravan"] = 3 }),
                Trades: new() { ["porter"] = 3, ["market_hawker"] = 3, ["gate_watch"] = 2 },
                Named:
                [
                    new PlaceResidentSpec("test-olen", "harbour_master", Name: "Olen Vane", Frame: "m"),
                    new PlaceResidentSpec("test-miri", "customs_registrar", Name: "Miri Sol", Frame: "f"),
                ]);

            IReadOnlyList<DrawnPerson> before = PlacePeopleGenerator.Generate(catalog, baseline);

            // Insert a new resident at index 0, grow porter from 3 -> 5, and add a new trade cooper: 2.
            PlacePeopleSpec expanded = baseline with
            {
                Trades = new() { ["porter"] = 5, ["market_hawker"] = 3, ["gate_watch"] = 2, ["cooper"] = 2 },
                Named =
                [
                    new PlaceResidentSpec("test-newcomer", "chandler", Name: "Kadir Liman", Frame: "m"),
                    .. baseline.Named!,
                ],
            };

            IReadOnlyList<DrawnPerson> after = PlacePeopleGenerator.Generate(catalog, expanded);
            Assert.Equal(before.Count + 5, after.Count);

            Dictionary<string, DrawnPerson> afterById = after.ToDictionary(p => p.Id, StringComparer.Ordinal);
            foreach (DrawnPerson prior in before)
            {
                Assert.True(afterById.TryGetValue(prior.Id, out DrawnPerson? next), $"Resident '{prior.Id}' disappeared.");
                Assert.Equal(prior, next);
            }
        });
    }

    [Fact]
    public void Adding_a_new_hat_changes_only_wearers_who_now_get_that_hat()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;

            PlacePeopleSpec town = new(
                Place: "hat-test",
                Seed: 77,
                People: "winter_porte",
                Trades: new() { ["porter"] = 60 });

            IReadOnlyList<DrawnPerson> before = PlacePeopleGenerator.Generate(catalog, town);

            // Add a brand-new male hat ("highland", which already exists in Hats) to winter_porte's linus & finn slots.
            DressSetSpec origSet = catalog.Sets["winter_porte"];
            Dictionary<string, RoleRecipe> newRoles = new(origSet.Roles, StringComparer.Ordinal);
            foreach (string slot in new[] { "linus", "finn" })
            {
                RoleRecipe r = newRoles[slot];
                newRoles[slot] = r with { Hats = [.. r.Hats, "highland"] };
            }
            Dictionary<string, DressSetSpec> newSets = new(catalog.Sets, StringComparer.Ordinal)
            {
                ["winter_porte"] = origSet with { Roles = newRoles },
            };
            WardrobeCatalog withExtraHat = catalog with { Sets = newSets };

            IReadOnlyList<DrawnPerson> after = PlacePeopleGenerator.Generate(withExtraHat, town);
            Assert.Equal(before.Count, after.Count);

            int switchedToNewHat = 0;
            for (int i = 0; i < before.Count; i++)
            {
                DrawnPerson a = before[i];
                DrawnPerson b = after[i];
                if (a.Hat != b.Hat)
                {
                    // Anyone whose hat changed MUST have switched strictly to the newly added hat,
                    // and EVERY other part of their look must remain identical.
                    Assert.Equal("highland", b.Hat);
                    Assert.Equal(a with { Hat = "highland" }, b);
                    switchedToNewHat++;
                }
                else
                {
                    Assert.Equal(a, b);
                }
            }

            Assert.True(switchedToNewHat > 0, "Expected at least one male porter to win the newly added hat.");
        });
    }

    [Fact]
    public void Saved_looks_in_a_game_under_way_resist_recipe_changes_until_explicitly_redrawn()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            PlacePeopleSpec place = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");

            DrawnPerson[] initial = PlacePeopleGenerator.Generate(catalog, place).ToArray();

            // Round-trip through ChaosWebJson (AOT/WASM-safe serializer) as a save would store them.
            string json = JsonSerializer.Serialize(initial, ChaosWebJson.Default.DrawnPersonArray);
            DrawnPerson[] restored = JsonSerializer.Deserialize(json, ChaosWebJson.Default.DrawnPersonArray)!;
            Assert.Equal(initial, restored);

            // Change a recipe in memory (swap quay_guard livery to imperial-wine and winter_porte/oskar cut to merchantman).
            Dictionary<string, DressSetSpec> alteredSets = new(catalog.Sets, StringComparer.Ordinal);
            alteredSets["quay_guard"] = alteredSets["quay_guard"] with { Livery = "imperial-wine" };
            WardrobeCatalog alteredCatalog = catalog with { Sets = alteredSets };
            PlacePeopleSpec alteredPlace = place with
            {
                Guard = place.Guard! with { Livery = "imperial-wine" },
            };

            // With kept saved looks: nobody is re-dressed by the changed recipe.
            Dictionary<string, DrawnPerson> kept = restored.ToDictionary(p => p.Id, StringComparer.Ordinal);
            IReadOnlyList<DrawnPerson> keptRun = PlacePeopleGenerator.Generate(alteredCatalog, alteredPlace, kept);
            Assert.Equal(initial, keptRun);

            // Without kept looks (explicit redraw from People page): guards pick up the new livery.
            IReadOnlyList<DrawnPerson> redrawn = PlacePeopleGenerator.Generate(alteredCatalog, alteredPlace, keptById: null);
            Assert.Equal("imperial-wine", redrawn.Single(p => p.Id == "porte-sera").Colour);
            Assert.Equal("imperial-wine", redrawn.Single(p => p.Id == "porte-corin").Colour);
        });
    }

    [Fact]
    public void Person_trade_and_clothes_are_separate_and_birth_id_survives_job_change()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            PlacePeopleSpec place = new(
                Place: "northbank",
                Seed: 31,
                People: "winter_porte",
                Guard: new PlaceGuardSpec("quay_guard", "deep-water"),
                Trades: new() { ["porter"] = 2 });

            DrawnPerson porter = PlacePeopleGenerator.Generate(catalog, place)[0];

            // Generated birth ID records where they were first drawn, NOT their trade.
            Assert.StartsWith("northbank/p-", porter.Id, StringComparison.Ordinal);
            Assert.DoesNotContain("porter", porter.Id, StringComparison.OrdinalIgnoreCase);

            // Changing trade to harbour_master keeps identity & body intact and only changes job & clothes.
            DrawnPerson promoted = PlacePeopleGenerator.RedressForTrade(catalog, place, porter, "harbour_master");
            Assert.Equal(porter.Id, promoted.Id);
            Assert.Equal(porter.Name, promoted.Name);
            Assert.Equal(porter.People, promoted.People);
            Assert.Equal(porter.Allegiance, promoted.Allegiance);
            Assert.Equal(porter.Frame, promoted.Frame);
            Assert.Equal(porter.Age, promoted.Age);
            Assert.Equal(porter.Face, promoted.Face);
            Assert.Equal(porter.Hair, promoted.Hair);
            Assert.Equal(porter.Ink, promoted.Ink);
            Assert.Equal(porter.Eyes, promoted.Eyes);
            Assert.Equal(porter.Build, promoted.Build);
            Assert.Equal(porter.HeightCm, promoted.HeightCm);
            Assert.Equal(porter.Beard, promoted.Beard);
            Assert.Equal("harbour_master", promoted.Trade);
            Assert.Contains(promoted.Cut, PlacePeopleGenerator.ResolveTradeWardrobe(catalog, catalog.Trades["harbour_master"], catalog.Sets[promoted.Set], promoted.Frame).Cuts);
        });
    }

    [Fact]
    public void Outsider_serving_place_keeps_actual_allegiance_apart_from_people_and_coat()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec place = new(
                Place: "winter-porte",
                Seed: 18,
                People: "winter_porte",
                Allegiance: "winter_porte",
                Guard: new PlaceGuardSpec("quay_guard", "deep-water", Allegiance: "winter_porte"),
                Named:
                [
                    // Outsider serving Winter Porte in civilian clothes of their own people.
                    new PlaceResidentSpec("outsider-civ", "porter", Name: "Batu Dorj", Frame: "m",
                        People: "long_caravan", Allegiance: "winter_porte"),
                    // Outsider serving Winter Porte in Straits Guard livery.
                    new PlaceResidentSpec("outsider-guard", "gate_watch", Name: "Saran Gobi", Shift: "day", Frame: "f",
                        People: "long_caravan", Allegiance: "winter_porte"),
                    // Visitor wearing a borrowed Straits Guard uniform while actually loyal to Still Current.
                    new PlaceResidentSpec("spy-coat", "gate_watch", Name: "Lin Bao", Shift: "night", Frame: "m",
                        People: "still_current", Allegiance: "still_current", Set: "quay_guard", Livery: "deep-water"),
                ]);

            IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(chaos.Catalog, place);

            DrawnPerson civ = people.Single(p => p.Id == "outsider-civ");
            Assert.True(civ.IsOutsider);
            Assert.Equal("long_caravan", civ.People);
            Assert.Equal("winter_porte", civ.Allegiance);
            Assert.Equal("long_caravan", civ.Set);
            Assert.Equal(PerceivedSide.OfSide("long_caravan"), chaos.PerceivedSideOf(civ));

            DrawnPerson guard = people.Single(p => p.Id == "outsider-guard");
            Assert.True(guard.IsOutsider);
            Assert.Equal("long_caravan", guard.People);
            Assert.Equal("winter_porte", guard.Allegiance);
            Assert.Equal("quay_guard", guard.Set);
            Assert.Equal("deep-water", guard.Livery);
            Assert.Equal(PerceivedSide.OfSide("winter_porte"), chaos.PerceivedSideOf(guard));

            DrawnPerson spy = people.Single(p => p.Id == "spy-coat");
            Assert.Equal("still_current", spy.People);
            Assert.Equal("still_current", spy.Allegiance);
            Assert.Equal("quay_guard", spy.Set);
            Assert.Equal(PerceivedSide.OfSide("winter_porte"), chaos.PerceivedSideOf(spy));
        });
    }

    [Fact]
    public void Adults_only_age_and_means_influence_head_hair_and_dress_and_names_stay_unique()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;

            PlacePeopleSpec youngHumble = new(
                Place: "sample-yh",
                Seed: 101,
                People: "winter_porte",
                Named: Enumerable.Range(1, 80)
                    .Select(i => new PlaceResidentSpec($"p-{i}", "townsfolk", Age: "young", Means: "humble"))
                    .ToArray());

            PlacePeopleSpec olderWealthy = new(
                Place: "sample-ow",
                Seed: 101,
                People: "winter_porte",
                Named: Enumerable.Range(1, 80)
                    .Select(i => new PlaceResidentSpec($"p-{i}", "townsfolk", Age: "older", Means: "wealthy"))
                    .ToArray());

            IReadOnlyList<DrawnPerson> yh = PlacePeopleGenerator.Generate(catalog, youngHumble);
            IReadOnlyList<DrawnPerson> ow = PlacePeopleGenerator.Generate(catalog, olderWealthy);

            // Unique names across all 80 residents.
            Assert.Equal(80, yh.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(80, ow.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());

            // Older adults significantly more often draw silver/grey inks (salt/pewter/iron).
            HashSet<string> silver = ["salt", "pewter", "iron"];
            int yhSilver = yh.Count(p => silver.Contains(p.Ink));
            int owSilver = ow.Count(p => silver.Contains(p.Ink));
            Assert.True(owSilver > yhSilver + 15, $"Expected older adults to have markedly more silver/grey hair ({owSilver} vs {yhSilver}).");

            // Wealthy adults significantly more often draw finer cuts than humble adults.
            HashSet<string> fineCuts = ["council", "merchantman", "saloon", "silkhouse", "ledger"];
            int yhFine = yh.Count(p => fineCuts.Contains(p.Cut));
            int owFine = ow.Count(p => fineCuts.Contains(p.Cut));
            Assert.True(owFine > yhFine + 10, $"Expected wealthy adults to wear finer cuts more often ({owFine} vs {yhFine}).");

            // Tight name-pool collision test: pinned & saved names are reserved first and never stolen.
            WardrobeCatalog tinyNames = catalog with
            {
                Names = new Dictionary<string, NamePoolSpec>(StringComparer.Ordinal)
                {
                    ["default"] = new NamePoolSpec(["Olen", "Tov"], ["Miri", "Sera"], ["Hal", "Vance"]),
                },
            };
            PlacePeopleSpec tightPlace = new(
                Place: "tiny-pool",
                Seed: 7,
                People: "winter_porte",
                Trades: new() { ["porter"] = 4 },
                Named: [new PlaceResidentSpec("pin-1", "harbour_master", Name: "Olen Hal", Frame: "m")]);

            IReadOnlyList<DrawnPerson> tight = PlacePeopleGenerator.Generate(tinyNames, tightPlace);
            Assert.Equal("Olen Hal", tight.Single(p => p.Id == "pin-1").Name);
            Assert.Equal(tight.Count, tight.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });
    }

    [Fact]
    public void Workplaces_bind_winter_porte_residents_and_report_unplaced_workers_explicitly()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porteSpec = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
            IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(chaos.Catalog, porteSpec);

            ChaosLand land = LandTests.ReadOnlySeed(7);
            ChaosPorteTownSource source = new(land.WinterPorte, land.Seed);
            IReadOnlyList<Building> buildings = source.Buildings(ChaosMap.WinterPorte);

            WorkplaceReport report = WorkplaceMatcher.Match(people, chaos.Catalog, buildings, ChaosPeopleCatalog.WorkplaceGoods);
            Assert.True(report.AllPlaced, string.Join(Environment.NewLine, report.Unplaced.Select(u => $"{u.PersonId}: {u.Reason}")));

            // Confirm shopkeepers and harbour officials land at their matching buildings.
            WorkplaceAssignment olenWork = report.Assigned.Single(a => a.PersonId == "porte-olen");
            Assert.Equal("customs", olenWork.BuildingKind);
            WorkplaceAssignment tovWork = report.Assigned.Single(a => a.PersonId == "porte-tov");
            Assert.Equal("packet", tovWork.BuildingKind);
            WorkplaceAssignment daroWork = report.Assigned.Single(a => a.PersonId == "porte-daro");
            Assert.Equal("chandler", daroWork.BuildingKind);
            WorkplaceAssignment yaelWork = report.Assigned.Single(a => a.PersonId == "porte-yael");
            Assert.Equal("mercer", yaelWork.BuildingKind);
            WorkplaceAssignment solaWork = report.Assigned.Single(a => a.PersonId == "porte-sola");
            Assert.Equal("coffee", solaWork.BuildingKind);
            WorkplaceAssignment orlaWork = report.Assigned.Single(a => a.PersonId == "porte-orla");
            Assert.Equal("baths", orlaWork.BuildingKind);
            WorkplaceAssignment seraWork = report.Assigned.Single(a => a.PersonId == "porte-sera");
            Assert.Equal("watch", seraWork.WorkplaceGood);

            // In a town with NO harbour or watch workplaces, harbour master & gate watch are reported, never dropped.
            Building[] hamletOnly =
            [
                new Building(1, "Cottage", "townhouse", [new RoomFor(ChaosTownGood.Bed, 2)]),
            ];
            WorkplaceReport missing = WorkplaceMatcher.Match(people, chaos.Catalog, hamletOnly, ChaosPeopleCatalog.WorkplaceGoods);
            Assert.False(missing.AllPlaced);
            Assert.Contains(missing.Unplaced, u => u.PersonId == "porte-olen" && u.WorkplaceGood == "port_work");
            Assert.Contains(missing.Unplaced, u => u.PersonId == "porte-sera" && u.WorkplaceGood == "watch");
        });
    }

    [Fact]
    public void Validator_catches_missing_assets_frame_mismatches_and_reports_visual_twins()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);

            // 1. Frame mismatch (female frame pinned to male cut & beard).
            PlacePeopleSpec badFrame = new(
                Place: "bad-frame",
                Seed: 1,
                People: "winter_porte",
                Named:
                [
                    new PlaceResidentSpec("bad-1", "harbour_master", Frame: "f", Cut: "council", Hat: "sable", Beard: "full"),
                ]);
            ValidationReport badReport = chaos.ValidateAll(engine, [badFrame]);
            Assert.False(badReport.IsValid);
            Assert.Contains(badReport.Errors, e => e.Message.Contains("Cut 'council'", StringComparison.Ordinal));
            Assert.Contains(badReport.Errors, e => e.Message.Contains("Hat 'sable'", StringComparison.Ordinal));
            Assert.Contains(badReport.Errors, e => e.Message.Contains("beard 'full'", StringComparison.Ordinal));

            // 2. Visual twins (same face, hair, and cut in one place) are reported explicitly.
            PlacePeopleSpec withTwins = new(
                Place: "twin-town",
                Seed: 5,
                People: "winter_porte",
                Named:
                [
                    new PlaceResidentSpec("twin-a", "harbour_master", Name: "Alin Akar", Frame: "m", Face: "alder", Hair: "short", Cut: "council"),
                    new PlaceResidentSpec("twin-b", "harbour_master", Name: "Bora Demir", Frame: "m", Face: "alder", Hair: "short", Cut: "council"),
                ]);
            ValidationReport twinReport = chaos.ValidateAll(engine, [withTwins]);
            Assert.True(twinReport.IsValid);
            TwinPair twin = Assert.Single(twinReport.Twins);
            Assert.Equal(("twin-a", "twin-b", "alder", "short", "council"), (twin.FirstId, twin.SecondId, twin.Face, twin.Hair, twin.Cut));

            // 3. Missing asset is reported as an error.
            ValidationReport missingAsset = WardrobeValidator.ValidateAll(
                chaos.Catalog,
                [ChaosPeopleCatalog.LoadPlace(engine, "winter-porte")],
                ChaosPeopleCatalog.AssetLayout,
                path => !path.EndsWith("sable.glb", StringComparison.Ordinal));
            Assert.False(missingAsset.IsValid);
            Assert.Contains(missingAsset.Errors, e => e.Message.Contains("sable.glb", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Increasing_outsider_share_is_monotone_and_preserves_existing_outsiders()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            PlacePeopleSpec low = new(
                Place: "share-test",
                Seed: 55,
                People: "winter_porte",
                Allegiance: "winter_porte",
                Outsiders: new PlaceOutsidersSpec(0.15, new() { ["utilitarian"] = 2, ["long_caravan"] = 3, ["celestial"] = 2 }),
                Trades: new() { ["townsfolk"] = 60 });

            PlacePeopleSpec high = low with
            {
                Outsiders = low.Outsiders! with { Share = 0.40 },
            };

            IReadOnlyList<DrawnPerson> a = PlacePeopleGenerator.Generate(catalog, low);
            IReadOnlyList<DrawnPerson> b = PlacePeopleGenerator.Generate(catalog, high);

            int lowOutsiders = a.Count(p => p.IsOutsider);
            int highOutsiders = b.Count(p => p.IsOutsider);
            Assert.True(lowOutsiders > 0, "Expected some outsiders at 15% share.");
            Assert.True(highOutsiders > lowOutsiders, "Expected more outsiders at 40% share.");

            for (int i = 0; i < a.Count; i++)
            {
                // Every person who was already an outsider stays the exact same outsider.
                if (a[i].IsOutsider)
                {
                    Assert.True(b[i].IsOutsider);
                    Assert.Equal(a[i].People, b[i].People);
                    Assert.Equal(a[i].Set, b[i].Set);
                }
                // Actual allegiance stays independent of outsider people origin.
                Assert.Equal("winter_porte", b[i].Allegiance);
            }
        });
    }

    [Fact]
    public void Adding_a_new_place_file_works_with_zero_code_changes()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);

            const string newPlaceJson = """
            {
              "place": "high-terrace-outpost",
              "seed": 99,
              "people": "heights",
              "allegiance": "heights",
              "guard": { "set": "terrace_guard", "livery": "snowline" },
              "outsiders": {
                "share": 0.25,
                "from": { "celestial": 2, "long_caravan": 3 }
              },
              "trades": {
                "gate_watch": 2,
                "market_hawker": 3,
                "weaver": 2,
                "townsfolk": 4
              },
              "named": [
                {
                  "id": "terrace-warden",
                  "name": "Captain Qori",
                  "trade": "guard_officer",
                  "shift": "day",
                  "frame": "m",
                  "age": "older"
                }
              ]
            }
            """;

            PlacePeopleSpec spec = JsonSerializer.Deserialize(newPlaceJson, ChaosWebJson.Default.PlacePeopleSpec)!;
            ValidationReport report = chaos.ValidateAll(engine, [spec]);
            Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Errors.Select(e => $"{e.Scope}: {e.Message}")));

            IReadOnlyList<DrawnPerson> residents = PlacePeopleGenerator.Generate(chaos.Catalog, spec);
            Assert.Equal(12, residents.Count); // 1 named + 11 additional counted trades
            DrawnPerson captain = residents.Single(p => p.Id == "terrace-warden");
            Assert.Equal("terrace_guard", captain.Set);
            Assert.Equal("snowline", captain.Colour);
            Assert.Equal(AdultAge.Older, captain.Age);
        });
    }
}
