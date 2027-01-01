using System.Text.Json;
using Chaos.Residents;
using RustyWorlds.Residents;

namespace Chaos.Tests;

public sealed class AncestryTests
{
    [Fact]
    public void Wind_road_keeps_horns_and_fleece_on_a_change_of_clothes()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            var camp = ChaosPeopleCatalog.LoadPlace(engine, "wind-road");
            var group = PlacePeopleGenerator.Generate(catalog, camp);
            var merchant = group.Single(p => p.Id == "road-silk");
            Assert.Equal(("two_sighted", "plume", "wheat"), (merchant.Ancestry, merchant.Horns(), merchant.Fleece()));
            var guest = group.Single(p => p.Id == "road-guest");
            Assert.Equal("rural", guest.Set);
            Assert.NotNull(guest.Horns());
            var types = new HashSet<string>();
            for (ulong seed = 1; seed <= 80; seed++)
            {
                var person = PlacePeopleGenerator.DrawOne(catalog, camp with { Seed = seed }, new("worker", "porter"));
                types.Add(person.Horns() ?? person.Ancestry);
                if (person.Horns() == null) continue;
                Assert.Equal("none", person.Beard);
                var json = JsonSerializer.Serialize(person, ChaosWebJson.Default.DrawnPerson);
                var saved = JsonSerializer.Deserialize(json, ChaosWebJson.Default.DrawnPerson)!;
                var soldier = PlacePeopleGenerator.RedressForTrade(catalog, camp, saved, "soldier");
                var fit = ChaosPeopleCatalog.Fit(soldier);
                Assert.Equal((person.Horns(), person.Fleece(), person.Face), (fit.Horns, fit.Fleece, fit.Face));
                Assert.True(fit.TallNeck);
            }
            Assert.Equal(["bow", "human", "plume", "swift"], types.Order().ToArray());
        });
    }

    [Fact]
    public void Ancestry_travels_with_the_person_across_jobs_saves_and_borders()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            var station = ChaosPeopleCatalog.LoadPlace(engine, "railway-cut");
            var rail = PlacePeopleGenerator.Generate(catalog, station);
            var visitor = rail.Single(p => p.Id == "rail-orchard");
            Assert.True(visitor.IsOutsider);
            Assert.Equal(("rural", "porcelain", "celadon"), (visitor.People, visitor.Ancestry, visitor.Glaze()));
            Assert.Equal("celadon", ChaosPeopleCatalog.Fit(visitor).Glaze);
            var human = rail.Single(p => p.Id == "rail-freight");
            Assert.Equal(("utilitarian", "human"), (human.People, human.Ancestry));
            Assert.Null(human.Glaze());
            // Older saved human looks stay human even if their origin now draws porcelain.
            var old = JsonSerializer.SerializeToNode(human, ChaosWebJson.Default.DrawnPerson)!.AsObject();
            old.Remove("ancestry");
            old.Remove("traits");
            Assert.Equal(human, ChaosTraits.NormalizeSaved(old.Deserialize(ChaosWebJson.Default.DrawnPerson)!));
            var port = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte") with { Seed = 201 };
            var sentry = PlacePeopleGenerator.RedressForTrade(catalog, port, visitor, "gate_watch");
            Assert.Equal(("quay_guard", "utilitarian"), (sentry.Set, sentry.Allegiance));
            Assert.Equal("winter_porte", PlacePeopleGenerator.PerceivedSideOf(catalog, sentry));
            Assert.Equal((visitor.Ancestry, visitor.Glaze(), visitor.Face), (sentry.Ancestry, sentry.Glaze(), sentry.Face));

            var json = JsonSerializer.Serialize(rail.ToArray(), ChaosWebJson.Default.DrawnPersonArray);
            var kept = JsonSerializer.Deserialize(json, ChaosWebJson.Default.DrawnPersonArray)!.ToDictionary(p => p.Id);
            var edited = station with { Seed = 103, Named = station.Named!.Select(p => (p with { Ancestry = "human" }).WithGlaze(null)).ToArray() };
            Assert.Equal(rail, PlacePeopleGenerator.Generate(catalog, edited, kept));
            Assert.Null(PlacePeopleGenerator.Generate(catalog, edited).Single(p => p.Id == visitor.Id).Glaze());
        });
    }

    [Fact]
    public void River_finish_follows_the_traveller_and_keeps_their_fitted_pieces()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var catalog = ChaosPeopleCatalog.Load(engine).Catalog;
            var strand = ChaosPeopleCatalog.LoadPlace(engine, "survey-strand");
            var worker = new PlaceResidentSpec("pilot", "traveller");
            HashSet<string> seen = [];
            for (ulong seed = 1; seed < 96; seed++)
            {
                var person = PlacePeopleGenerator.DrawOne(catalog, strand with { Seed = seed }, worker);
                Assert.Null(person.Glaze());
                seen.Add(person.Tide() ?? person.Ancestry);
                if (person.Tide() == null) continue;
                Assert.Equal("river", person.Ancestry);
                var guard = PlacePeopleGenerator.RedressForTrade(catalog, strand, person, "gate_watch");
                Assert.Equal(person.Tide(), ChaosPeopleCatalog.Fit(guard).Tide);
                Assert.Equal(person.Face, guard.Face);
                var json = JsonSerializer.Serialize(guard, ChaosWebJson.Default.DrawnPerson);
                Assert.Equal(guard, JsonSerializer.Deserialize(json, ChaosWebJson.Default.DrawnPerson));
            }
            Assert.Equal(["dusk", "human", "lagoon", "mist"], seen.Order().ToArray());
            var visitor = PlacePeopleGenerator.DrawOne(catalog, strand, (worker with { People = "rural" }).WithTide("mist"));
            Assert.Equal(("river", "rural", "mist"), (visitor.Ancestry, visitor.Set, visitor.Tide()));
            var bad = strand with { Named = [(worker with { Ancestry = "river" }).WithGlaze("ink")] };
            var report = WardrobeValidator.ValidateAll(catalog, [bad], ChaosPeopleCatalog.AssetLayout,
                path => !path.EndsWith("fans-f.glb", StringComparison.Ordinal));
            Assert.Contains(report.Errors, e => e.Message.Contains("Trait 'glaze' value 'ink'", StringComparison.Ordinal));
            Assert.Contains(report.Errors, e => e.Message.Contains("fans-f.glb", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Origin_weights_and_glaze_are_independent_draws_and_invalid_paint_is_reported()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var chaos = ChaosPeopleCatalog.Load(engine);
            var catalog = chaos.Catalog;
            var place = ChaosPeopleCatalog.LoadPlace(engine, "railway-cut");
            var worker = new PlaceResidentSpec("rail-hand", "porter", Face: "lilac");
            var glazed = PlacePeopleGenerator.DrawOne(catalog, place, (worker with { People = "rural" }).WithGlaze("honey"));
            Assert.Equal(("rural", "porcelain", "honey"), (glazed.People, glazed.Ancestry, glazed.Glaze()));
            HashSet<string> finishes = [];
            int humans = 0;
            for (ulong seed = 0; seed < 128; seed++)
            {
                var scene = place with { Seed = seed };
                var person = PlacePeopleGenerator.DrawOne(catalog, scene, worker);
                var plain = PlacePeopleGenerator.DrawOne(catalog, scene, worker with { Ancestry = "human" });
                Assert.Equal(plain, (person with { Ancestry = "human" }).WithGlaze(null));
                if (person.Ancestry == "human")
                {
                    humans++;
                    Assert.Null(person.Glaze());
                    continue;
                }
                Assert.Equal("porcelain", person.Ancestry);
                finishes.Add(Assert.IsType<string>(person.Glaze()));
                var otherFace = PlacePeopleGenerator.DrawOne(catalog, scene, worker with { Face = "quince" });
                Assert.Equal(person.Glaze(), otherFace.Glaze());
            }
            Assert.InRange(humans, 1, 63);
            Assert.Equal(["celadon", "honey", "ink", "ivory"], finishes.Order().ToArray());
            var invalid = place with { Named = [(worker with { Ancestry = "human" }).WithGlaze("ink")] };
            var report = WardrobeValidator.ValidateAll(catalog, [invalid], ChaosPeopleCatalog.AssetLayout,
                path => !path.EndsWith("quince-honey.png", StringComparison.Ordinal));
            Assert.Contains(report.Errors, e => e.Message.Contains("quince-honey.png", StringComparison.Ordinal));
            Assert.Contains(report.Errors, e => e.Message.Contains("Trait 'glaze' value 'ink'", StringComparison.Ordinal));
        });
    }
}
