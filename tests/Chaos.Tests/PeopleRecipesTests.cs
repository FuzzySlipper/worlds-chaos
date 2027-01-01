using System.Text.Json;
using Chaos.Land;
using Chaos.Residents;
using RustyWorlds.Residents;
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
            Assert.Contains(places, p => p.Place == "redgate");
            Assert.Contains(places, p => p.Place == "northbank");
            Assert.Contains(places, p => p.Place == "ridge-road");
            Assert.Contains(places, p => p.Place == "firing-range");

            ValidationReport report = chaos.ValidateAll(engine, places);
            Assert.True(report.IsValid, string.Join(Environment.NewLine, report.Errors.Select(e => $"{e.Scope}: {e.Message}")));
            Assert.Empty(report.Twins);

            // Confirm the four Landing 4 valley place files keep all stable actor IDs, names, liveries, and allegiances.
            IReadOnlyList<DrawnPerson> redgate = PlacePeopleGenerator.Generate(chaos.Catalog, places.Single(p => p.Place == "redgate"));
            Assert.Equal(["mercer", "maren", "hale"], redgate.Select(p => p.Id));
            Assert.Equal("garrison", redgate.Single(p => p.Id == "mercer").Set);
            Assert.Equal("midnight", redgate.Single(p => p.Id == "mercer").Livery);
            Assert.Equal("crown", redgate.Single(p => p.Id == "maren").Allegiance);

            IReadOnlyList<DrawnPerson> northbank = PlacePeopleGenerator.Generate(chaos.Catalog, places.Single(p => p.Place == "northbank"));
            Assert.Equal(["bram", "osric", "carter", "escort-1"], northbank.Select(p => p.Id));
            Assert.Equal("wind_lancers", northbank.Single(p => p.Id == "escort-1").Set);
            Assert.Equal("storm-blue", northbank.Single(p => p.Id == "escort-1").Livery);
            Assert.Equal("guild", northbank.Single(p => p.Id == "carter").Allegiance);

            IReadOnlyList<DrawnPerson> ridge = PlacePeopleGenerator.Generate(chaos.Catalog, places.Single(p => p.Place == "ridge-road"));
            Assert.Equal(["raider-lead", "raider-scout"], ridge.Select(p => p.Id));
            Assert.Equal("terrace_guard", ridge.Single(p => p.Id == "raider-lead").Set);
            Assert.Equal("nightwatch", ridge.Single(p => p.Id == "raider-lead").Livery);
            Assert.Equal("raiders", ridge.Single(p => p.Id == "raider-scout").Allegiance);

            IReadOnlyList<DrawnPerson> range = PlacePeopleGenerator.Generate(chaos.Catalog, places.Single(p => p.Place == "firing-range"));
            Assert.Equal(["range-soldier-east", "range-soldier-diag", "range-soldier-close", "range-soldier-mage"], range.Select(p => p.Id));
            Assert.Equal("madder", range.Single(p => p.Id == "range-soldier-east").Livery);
            DrawnPerson rangeMage = range.Single(p => p.Id == "range-soldier-mage");
            Assert.Equal("celestial", rangeMage.People);
            Assert.Equal("stars", rangeMage.Working());
            Assert.Equal("target", rangeMage.Allegiance);

            // Confirm Winter Porte keeps all 20 stable origin IDs and names from winter-porte.json cleanly.
            PlacePeopleSpec porteSpec = places.Single(p => p.Place == "winter-porte");
            IReadOnlyList<DrawnPerson> porte = PlacePeopleGenerator.Generate(chaos.Catalog, porteSpec);
            string[] expectedIds =
            [
                "porte-sera", "porte-corin", "porte-olen", "porte-miri", "porte-tov",
                "porte-bramwell", "porte-nessa", "porte-pip", "porte-ren", "porte-daro",
                "porte-yael", "porte-sola", "porte-orla", "porte-tamsin", "porte-kael",
                "porte-jora", "porte-ives", "porte-mava", "porte-fenn", "porte-lin",
            ];
            Assert.Equal(expectedIds.Length, porte.Count);
            Assert.Equal(expectedIds, porte.Select(p => p.Id));
            Assert.Equal(porteSpec.Named!.Select(n => n.Name), porte.Select(p => p.Name));

            // Check specific art/lead edge cases on Winter Porte.
            DrawnPerson sera = porte.Single(p => p.Id == "porte-sera");
            Assert.Equal("gate_watch", sera.Trade);
            Assert.Equal("day", sera.Shift);
            Assert.Equal("f", sera.Frame);
            Assert.Equal("quay_guard", sera.Set);
            Assert.Equal("deep-water", sera.Livery);
            bool hasSentry = chaos.Catalog.Sets["quay_guard"].Roles.ContainsKey("sentry_f");
            Assert.Equal(hasSentry ? "quay-sentry" : "lantern", sera.Cut);
            Assert.Equal(hasSentry ? "gate-fez" : "lantern-cap", sera.Hat);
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
                Outsiders: new PlaceOutsidersSpec(0.2, new Dictionary<string, double> { ["utilitarian"] = 2, ["long_caravan"] = 3 }),
                Trades: new Dictionary<string, int> { ["porter"] = 3, ["market_hawker"] = 3, ["gate_watch"] = 2 },
                Named:
                [
                    new PlaceResidentSpec("test-olen", "harbour_master", Name: "Olen Vane", Frame: "m"),
                    new PlaceResidentSpec("test-miri", "customs_registrar", Name: "Miri Sol", Frame: "f"),
                ]);

            IReadOnlyList<DrawnPerson> before = PlacePeopleGenerator.Generate(catalog, baseline);

            // Insert a new resident at index 0, grow porter from 3 -> 5, and add a new trade cooper: 2.
            PlacePeopleSpec expanded = baseline with
            {
                Trades = new Dictionary<string, int> { ["porter"] = 5, ["market_hawker"] = 3, ["gate_watch"] = 2, ["cooper"] = 2 },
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

            // Confirm that prepending a colliding unnamed resident never renames resident-42 regardless of roster order (R13336-1).
            PlacePeopleSpec solo = new(
                Place: "collision-test",
                Seed: 42,
                People: "winter_porte",
                Named: [new PlaceResidentSpec("resident-42", "porter", Frame: "m")]);
            DrawnPerson r42Solo = Assert.Single(PlacePeopleGenerator.Generate(catalog, solo));

            PlacePeopleSpec prepended = solo with
            {
                Named =
                [
                    new PlaceResidentSpec("resident-5", "porter", Frame: "m"),
                    new PlaceResidentSpec("resident-42", "porter", Frame: "m"),
                ],
            };
            IReadOnlyList<DrawnPerson> withPrepend = PlacePeopleGenerator.Generate(catalog, prepended);
            Assert.Equal(r42Solo, withPrepend.Single(p => p.Id == "resident-42"));
            Assert.NotEqual(withPrepend[0].Name, withPrepend[1].Name);

            // Reversing roster list order changes nobody's whole DrawnPerson (including Name).
            PlacePeopleSpec reversed = prepended with { Named = prepended.Named!.Reverse().ToArray() };
            IReadOnlyList<DrawnPerson> withReverse = PlacePeopleGenerator.Generate(catalog, reversed);
            Assert.Equal(
                withPrepend.OrderBy(p => p.Id, StringComparer.Ordinal),
                withReverse.OrderBy(p => p.Id, StringComparer.Ordinal));

            // In a game under way (keptById), even a lexically earlier colliding newcomer never renames a saved resident.
            DrawnPerson r5Solo = Assert.Single(PlacePeopleGenerator.Generate(catalog, solo with
            {
                Named = [new PlaceResidentSpec("resident-5", "porter", Frame: "m")],
            }));
            Dictionary<string, DrawnPerson> saved = new(StringComparer.Ordinal) { [r5Solo.Id] = r5Solo };
            IReadOnlyList<DrawnPerson> withKept = PlacePeopleGenerator.Generate(catalog, prepended, saved);
            Assert.Equal(r5Solo, withKept.Single(p => p.Id == "resident-5"));
            Assert.NotEqual(withKept[0].Name, withKept[1].Name);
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
                Trades: new Dictionary<string, int> { ["porter"] = 60 });

            IReadOnlyList<DrawnPerson> before = PlacePeopleGenerator.Generate(catalog, town);

            // Add a brand-new male hat ("highland", which already exists in Hats) to the active male porter slot.
            DressSetSpec origSet = catalog.Sets["winter_porte"];
            Dictionary<string, RoleRecipe> newRoles = new(origSet.Roles, StringComparer.Ordinal);
            string slot = catalog.Trades["porter"].RoleSlotsByFrame["m"].First(newRoles.ContainsKey);
            RoleRecipe role = newRoles[slot];
            newRoles[slot] = role with { Hats = [.. role.Hats, "highland"] };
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
                Trades: new Dictionary<string, int> { ["porter"] = 2 });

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
                Trades: new Dictionary<string, int> { ["porter"] = 4 },
                Named: [new PlaceResidentSpec("pin-1", "harbour_master", Name: "Olen Hal", Frame: "m")]);

            IReadOnlyList<DrawnPerson> tight = PlacePeopleGenerator.Generate(tinyNames, tightPlace);
            Assert.Equal("Olen Hal", tight.Single(p => p.Id == "pin-1").Name);
            Assert.Equal(tight.Count, tight.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });
    }

    [Fact]
    public void Means_influences_clothing_across_all_seven_civilian_peoples()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            string[] civilianPeoples =
            [
                "winter_porte", "utilitarian", "celestial", "necromancers",
                "heights", "still_current", "long_caravan",
            ];

            foreach (string peopleSet in civilianPeoples)
            {
                PlacePeopleSpec humbleSpec = new(
                    Place: $"means-{peopleSet}",
                    Seed: 202,
                    People: peopleSet,
                    Named: Enumerable.Range(1, 60)
                        .Select(i => new PlaceResidentSpec($"p-{i}", "townsfolk", Means: "humble"))
                        .ToArray());
                PlacePeopleSpec wealthySpec = humbleSpec with
                {
                    Named = Enumerable.Range(1, 60)
                        .Select(i => new PlaceResidentSpec($"p-{i}", "townsfolk", Means: "wealthy"))
                        .ToArray(),
                };

                IReadOnlyList<DrawnPerson> humble = PlacePeopleGenerator.Generate(catalog, humbleSpec);
                IReadOnlyList<DrawnPerson> wealthy = PlacePeopleGenerator.Generate(catalog, wealthySpec);

                int humbleHighCuts = humble.Count(p => catalog.CutMeans!.TryGetValue(p.Cut, out MeansBand m) && m >= MeansBand.Comfortable);
                int wealthyHighCuts = wealthy.Count(p => catalog.CutMeans!.TryGetValue(p.Cut, out MeansBand m) && m >= MeansBand.Comfortable);
                Assert.True(wealthyHighCuts > humbleHighCuts + 5,
                    $"Set '{peopleSet}': expected wealthy townsfolk to wear finer cuts more often ({wealthyHighCuts} vs {humbleHighCuts}).");

                int humbleHighHats = humble.Count(p => catalog.HatMeans!.TryGetValue(p.Hat, out MeansBand m) && m >= MeansBand.Comfortable);
                int wealthyHighHats = wealthy.Count(p => catalog.HatMeans!.TryGetValue(p.Hat, out MeansBand m) && m >= MeansBand.Comfortable);
                Assert.True(wealthyHighHats > humbleHighHats + 5,
                    $"Set '{peopleSet}': expected wealthy townsfolk to wear finer hats more often ({wealthyHighHats} vs {humbleHighHats}).");
            }
        });
    }

    [Fact]
    public void Hair_only_override_constrains_frame_and_face_to_fitted_assets_across_seeds()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);

            // R13336-4: hair-only pin 'low-bun' (female-only) and 'one-braid' (plum/rue only) and 'balding' (alder/elm only)
            // must always resolve a compatible frame and face with an existing fitted hair GLB across every seed.
            foreach ((string hair, string expectedFrame, string[] allowedFaces) in new[]
            {
                ("low-bun", "f", new[] { "lilac", "plum", "quince", "rose", "rue", "sorrel" }),
                ("one-braid", "f", new[] { "plum", "rue" }),
                ("balding", "m", new[] { "alder", "elm" }),
            })
            {
                for (ulong seed = 0; seed < 48; seed++)
                {
                    PlacePeopleSpec spec = new(
                        Place: "hair-pin",
                        Seed: seed,
                        People: "winter_porte",
                        Named: [new PlaceResidentSpec("resident-1", "porter", Hair: hair)]);

                    ValidationReport report = chaos.ValidateAll(engine, [spec]);
                    Assert.True(report.IsValid, $"seed={seed} hair={hair}: " + string.Join("; ", report.Errors.Select(e => e.Message)));

                    DrawnPerson person = Assert.Single(PlacePeopleGenerator.Generate(chaos.Catalog, spec));
                    Assert.Equal(expectedFrame, person.Frame);
                    Assert.Equal(hair, person.Hair);
                    Assert.Contains(person.Face, allowedFaces);
                }
            }

            // Genuinely incompatible pins (male frame + female-only hair, or face without that hairstyle) fail validation clearly.
            PlacePeopleSpec badHairFrame = new(
                Place: "bad-hair-frame",
                Seed: 42,
                People: "winter_porte",
                Named: [new PlaceResidentSpec("bad-hf", "porter", Frame: "m", Hair: "low-bun")]);
            Assert.False(chaos.ValidateAll(engine, [badHairFrame]).IsValid);

            PlacePeopleSpec badHairFace = new(
                Place: "bad-hair-face",
                Seed: 42,
                People: "winter_porte",
                Named: [new PlaceResidentSpec("bad-hface", "porter", Face: "lilac", Hair: "one-braid")]);
            Assert.False(chaos.ValidateAll(engine, [badHairFace]).IsValid);
        });
    }

    [Fact]
    public void Overriding_guard_set_uses_new_sets_livery_and_rejects_mismatched_livery()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");

            // R13336-5: overriding a Winter Porte gate_watch resident's Set to terrace_guard without Livery
            // must issue terrace_guard's default livery (snowline), NOT quay_guard's deep-water.
            PlacePeopleSpec withForeignGuard = porte with
            {
                Named =
                [
                    .. porte.Named!,
                    new PlaceResidentSpec("visiting-guard", "gate_watch", Name: "Amaru Condori", Shift: "day",
                        Frame: "m", Set: "terrace_guard"),
                ],
            };

            ValidationReport valid = chaos.ValidateAll(engine, [withForeignGuard]);
            Assert.True(valid.IsValid, string.Join("; ", valid.Errors.Select(e => e.Message)));

            DrawnPerson visitor = PlacePeopleGenerator.Generate(chaos.Catalog, withForeignGuard)
                .Single(p => p.Id == "visiting-guard");
            Assert.Equal("terrace_guard", visitor.Set);
            Assert.Equal("snowline", visitor.Livery);
            Assert.Equal("snowline", visitor.Colour);
            Assert.Equal(PerceivedSide.OfSide("heights"), chaos.PerceivedSideOf(visitor));

            // Same through RedressForTrade when switching to another guard set without specifying livery.
            DrawnPerson corin = PlacePeopleGenerator.Generate(chaos.Catalog, porte).Single(p => p.Id == "porte-corin");
            DrawnPerson seconded = PlacePeopleGenerator.RedressForTrade(
                chaos.Catalog, porte, corin, "gate_watch", overrideSet: "terrace_guard");
            Assert.Equal("terrace_guard", seconded.Set);
            Assert.Equal("snowline", seconded.Livery);
            Assert.Equal("snowline", seconded.Colour);

            // Explicitly pinning quay_guard's deep-water livery onto terrace_guard is rejected by ValidateAll.
            PlacePeopleSpec mismatched = porte with
            {
                Named =
                [
                    new PlaceResidentSpec("bad-livery", "gate_watch", Name: "Amaru Condori",
                        Frame: "m", Set: "terrace_guard", Livery: "deep-water"),
                ],
            };
            ValidationReport badReport = chaos.ValidateAll(engine, [mismatched]);
            Assert.False(badReport.IsValid);
            Assert.Contains(badReport.Errors, e => e.Message.Contains("deep-water", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Portable_core_grooming_and_exact_slot_first_fallback_work_without_chaos_keys()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            WardrobeCatalog chaosCatalog = ChaosPeopleCatalog.Load(engine).Catalog;

            // R13336-3: synthetic non-Chaos grooming keys are weighted solely through catalog.GroomingAgeMultipliers.
            WardrobeCatalog customGrooming = chaosCatalog with
            {
                Grooming = new Dictionary<string, int>(StringComparer.Ordinal) { ["clean"] = 10, ["wizard-beard"] = 10 },
                GroomingAgeMultipliers = new Dictionary<AdultAge, IReadOnlyDictionary<string, double>>
                {
                    [AdultAge.Young] = new Dictionary<string, double>(StringComparer.Ordinal) { ["clean"] = 10.0, ["wizard-beard"] = 0.05 },
                    [AdultAge.Older] = new Dictionary<string, double>(StringComparer.Ordinal) { ["clean"] = 0.05, ["wizard-beard"] = 10.0 },
                },
            };

            PlacePeopleSpec youngMen = new("g-y", 11, "winter_porte",
                Named: Enumerable.Range(1, 40).Select(i => new PlaceResidentSpec($"m-{i}", "porter", Frame: "m", Age: "young")).ToArray());
            PlacePeopleSpec olderMen = youngMen with
            {
                Named = Enumerable.Range(1, 40).Select(i => new PlaceResidentSpec($"m-{i}", "porter", Frame: "m", Age: "older")).ToArray(),
            };
            int youngBeards = PlacePeopleGenerator.Generate(customGrooming, youngMen).Count(p => p.Beard == "wizard-beard");
            int olderBeards = PlacePeopleGenerator.Generate(customGrooming, olderMen).Count(p => p.Beard == "wizard-beard");
            Assert.True(olderBeards > youngBeards + 25, $"Expected custom older grooming multiplier to dominate ({olderBeards} vs {youngBeards}).");

            // Exact-slot-first: when sentry_f exists in quay_guard, gate_watch picks sentry_f exclusively without mixing mara.
            DressSetSpec quay = chaosCatalog.Sets["quay_guard"];
            Dictionary<string, RoleRecipe> withSentry = new(quay.Roles, StringComparer.Ordinal)
            {
                ["sentry_f"] = new RoleRecipe("Gate sentry", ["signals"], ["signals-cap"]),
            };
            WardrobeCatalog withSentryCatalog = chaosCatalog with
            {
                Sets = new Dictionary<string, DressSetSpec>(chaosCatalog.Sets, StringComparer.Ordinal)
                {
                    ["quay_guard"] = quay with { Roles = withSentry },
                },
            };
            (string[] cuts, _, string[] hats) = PlacePeopleGenerator.ResolveTradeWardrobe(
                withSentryCatalog, withSentryCatalog.Trades["gate_watch"], withSentryCatalog.Sets["quay_guard"], "f");
            Assert.Equal(["signals"], cuts);
            Assert.Equal(["signals-cap"], hats);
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
                Outsiders: new PlaceOutsidersSpec(0.15, new Dictionary<string, double> { ["utilitarian"] = 2, ["long_caravan"] = 3, ["celestial"] = 2 }),
                Trades: new Dictionary<string, int> { ["townsfolk"] = 60 });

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
