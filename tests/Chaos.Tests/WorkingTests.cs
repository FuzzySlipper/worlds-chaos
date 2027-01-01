using System.Text.Json;
using Xunit.Abstractions;
using Chaos.Residents;
using RustyWorlds.Residents;

namespace Chaos.Tests;

public sealed class WorkingTests(ITestOutputHelper output)
{
    [Fact]
    public void Unpinned_tables_keep_stars_ahead_of_eclipses_and_suns_rare()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            var workingGroup = catalog.TraitGroups![ChaosTraits.WorkingKey];
            foreach (string people in new[] { "celestial", "rural" })
            foreach (string job in new[] { "townsfolk", "practitioner" })
            {
                var trade = catalog.Trades[job];
                Dictionary<string, int> counts = new();
                for (ulong seed = 0; seed < 100_000; seed++)
                {
                    var key = PlacePeopleGenerator.DrawTrait(workingGroup, seed, "reader", people, trade) ?? "plain";
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                }
                output.WriteLine($"{people}/{job} " + string.Join(" ", counts.Select(c => $"{c.Key}={c.Value}")));
                Assert.True(counts["stars"] > counts["eclipse"] && counts["eclipse"] > counts["wanderer"]);
                Assert.InRange(counts["wanderer"], 1, 1000);
                if (job == "townsfolk") Assert.True(counts["plain"] > 50_000);
            }
        });
    }

    [Fact]
    public void A_trace_survives_a_new_trade_and_is_independent_of_origin_ancestry_allegiance_and_means()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            var court = ChaosPeopleCatalog.LoadPlace(engine, "court-of-hours");
            var port = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte") with { Seed = 233 };
            var cast = PlacePeopleGenerator.Generate(catalog, court);
            Assert.Equal(12, cast.Count);
            Assert.Equal(["stars", "wanderer", "eclipse", "plain"], cast.Take(4).Select(p => p.Working() ?? "plain").ToArray());

            var saved = JsonSerializer.Serialize(cast.ToArray(), ChaosWebJson.Default.DrawnPersonArray);
            var kept = JsonSerializer.Deserialize(saved, ChaosWebJson.Default.DrawnPersonArray)!.ToDictionary(p => p.Id);
            var edited = court with { Seed = 190, Named = court.Named!.Select(s => s.WithWorking("stars")).ToArray() };
            Assert.Equal(cast, PlacePeopleGenerator.Generate(catalog, edited, kept));
            Assert.All(PlacePeopleGenerator.Generate(catalog, edited).Take(4), p => Assert.Equal("stars", p.Working()));
            var old = JsonSerializer.SerializeToNode(cast[3], ChaosWebJson.Default.DrawnPerson)!.AsObject();
            old.Remove("traits");
            Assert.Equal(cast[3], old.Deserialize(ChaosWebJson.Default.DrawnPerson));

            foreach (var ancestry in catalog.Ancestries!.Keys)
            foreach (var marked in court.Named!)
            {
                var spec = marked with { People = "rural", Set = "celestial", Ancestry = ancestry, Allegiance = "winter_porte" };
                var person = PlacePeopleGenerator.DrawOne(catalog, court, spec);
                var plain = PlacePeopleGenerator.DrawOne(catalog, court, spec.WithWorking("plain"));
                Assert.Equal(plain, person.WithWorking(null));
                Assert.Equal(ancestry, person.Ancestry);
                Assert.Equal(cast.Single(p => p.Id == spec.Id).Working(), person.Working());
                var guard = PlacePeopleGenerator.RedressForTrade(catalog, port, person, "gate_watch");
                Assert.Equal("quay_guard", guard.Set);
                Assert.Equal(ancestry, guard.Ancestry);
                Assert.Equal(person.Working(), ChaosPeopleCatalog.Fit(guard).Working);
            }
        });
    }

    [Fact]
    public void Court_and_practice_raise_the_odds_but_any_resident_can_draw_all_three_traces()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            var court = ChaosPeopleCatalog.LoadPlace(engine, "court-of-hours");
            var spec = new PlaceResidentSpec("reader", "townsfolk", "Reader", Frame: "f");
            int courtMarks = 0, practitioners = 0, away = 0;
            HashSet<string> atCourt = [], abroad = [];
            for (ulong i = 0; i < 768; i++)
            {
                var place = court with { Seed = i };
                var first = PlacePeopleGenerator.DrawOne(catalog, place, spec);
                var scholar = PlacePeopleGenerator.DrawOne(catalog, place, spec with { Trade = "practitioner" });
                var guest = PlacePeopleGenerator.DrawOne(catalog, place, spec with { People = "rural", Set = "celestial" });
                var other = PlacePeopleGenerator.DrawOne(catalog, place, spec with
                {
                    Ancestry = "porcelain", Set = "utilitarian", Allegiance = "rural", Means = "humble"
                });
                Assert.Equal(first.Working(), other.Working());
                if (first.Working() is { } mark)
                {
                    courtMarks++;
                    atCourt.Add(mark);
                    Assert.Equal(mark, scholar.Working());
                }
                if (scholar.Working() != null) practitioners++;
                if (guest.Working() is { } trace) { away++; abroad.Add(trace); }
            }
            Assert.InRange(courtMarks, 110, 235);
            Assert.InRange(practitioners, 320, 510);
            Assert.InRange(away, 4, 38);
            Assert.Contains("stars", abroad);
            Assert.Contains("stars", atCourt);
            Assert.Contains("eclipse", atCourt);
            // Rare variants are exercised without relying on a lucky seed.
            var workingGroup = catalog.TraitGroups![ChaosTraits.WorkingKey];
            foreach (string key in workingGroup.Values)
            {
                var forcedGroups = new Dictionary<string, TraitGroupSpec>(catalog.TraitGroups, StringComparer.Ordinal)
                {
                    [ChaosTraits.WorkingKey] = workingGroup with
                    {
                        WeightsByOrigin = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                        {
                            ["default"] = new Dictionary<string, double>(StringComparer.Ordinal) { [key] = 1 },
                        },
                    },
                };
                var forced = catalog with { TraitGroups = forcedGroups };
                var guest = spec with { People = "colonial", Ancestry = "river" };
                var drawn = PlacePeopleGenerator.DrawOne(forced, court, guest);
                Assert.Equal(key, drawn.Working());
                var unmarked = drawn.WithWorking(null);
                Assert.Null(PlacePeopleGenerator.RedressForTrade(forced, court, unmarked, "gate_watch").Working());
            }
            var bad = court with { Named = [spec.WithWorking("mist")] };
            var report = WardrobeValidator.ValidateAll(catalog, [bad], ChaosPeopleCatalog.AssetLayout,
                path => !path.EndsWith("sun-f.glb", StringComparison.Ordinal));
            Assert.Contains(report.Errors, e => e.Message.Contains("sun-f.glb", StringComparison.Ordinal));
            Assert.Contains(report.Errors, issue => issue.Message.Contains("Unknown trait 'working' value 'mist'", StringComparison.Ordinal));
        });
    }
}
