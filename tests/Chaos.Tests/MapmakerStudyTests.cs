using Chaos.Field;
using Rusty.Engine;

namespace Chaos.Tests;

public sealed class MapmakerStudyTests
{
    [Fact]
    public void Mapmaker_study_changes_paint_at_the_same_view_and_leaves_the_cast_alone()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            ulong step = 0;
            void Draw()
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, step++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, []));
            }
            Assert.StartsWith("Start with", game.StudyMapmaker("paint"));
            Assert.StartsWith("Start with", game.StudyEyes("next"));
            Assert.Contains("Ivar · cottage · room", game.StudyMapmaker("cottage"));
            Draw();
            var eye = game.Player.Eyes;
            var book = ResidentWardrobe.Load(engine);
            var recipe = game.StudyEyes("recipe");
            Assert.Equal("ivar " + book.Fits["ivar"].Eyes, recipe);
            foreach (var swatch in book.Eyes.Keys)
            {
                Assert.Equal("ivar " + swatch, game.StudyEyes(swatch));
                Draw();
                Assert.Equal(eye, game.Player.Eyes);
            }
            Assert.StartsWith("Choose", game.StudyEyes("missing"));
            Assert.Equal(recipe, game.StudyEyes("recipe"));
            Assert.NotEqual(recipe, game.StudyEyes("next"));
            foreach (var treatment in new[] { "paint", "crunch", "room" })
            {
                Assert.Equal($"Ivar · {treatment}", game.StudyMapmaker(treatment));
                Draw();
                Assert.Equal(eye, game.Player.Eyes);
            }
            foreach (var place in new[] { "portrait", "path", "survey" })
            {
                Assert.Contains($"Ivar · {place}", game.StudyMapmaker(place));
                Draw();
            }
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("off", game.StudyMapmaker("off"));
            Draw();
            Assert.Contains("Ivar · cottage", game.StudyMapmaker("cottage"));
            Draw();
            foreach (var (id, name) in new[] { ("marta", "Marta"), ("pavel", "Pavel") })
            {
                foreach (string view in new[] { "home", "portrait", "path", "walk" })
                {
                    Assert.StartsWith($"{name} · {view} · room", game.StudyOrchard(id, view));
                    Draw();
                }
                step += 125;
                Draw();
                step += 180;
                Draw();
            }
            Assert.StartsWith("Orchard Cross · green", game.StudyOrchard("all", "green"));
            Draw();
            var defaults = game.StudyEyes("recipe");
            foreach (string id in new[] { "marta", "ivar", "pavel" })
                Assert.Contains(id + " " + book.Fits[id].Eyes, defaults);
            var cast = game.StudyEyes("7");
            Draw();
            Assert.Equal(defaults, game.StudyEyes("recipe"));
            Assert.Equal(cast, game.StudyEyes("7"));
            Assert.Equal("Orchard Cross · paint", game.StudyMapmaker("paint"));
            Draw();
            Assert.Contains("Orchard Cross · green · room", game.StudyCast("saved", "green"));
            Draw();
            var originalEyes = game.StudyEyes("recipe");
            Assert.Equal(12, originalEyes.Split(" · ").Length);
            game.StudyEyes("slate");
            Draw();
            Assert.Equal(originalEyes, game.StudyEyes("recipe"));
            Assert.Contains("anja · walk", game.StudyCast("31", "anja-walk"));
            Draw();
            step += 75;
            Draw();
            Assert.Contains("lida · portrait", game.StudyCast("saved", "lida"));
            Draw();
            Assert.Contains("friendly-chops", game.FitResident("oskar", "keep", "friendly-chops", "walk"));
            Draw();
            step += 63;
            Draw();
            Assert.StartsWith("Choose", game.FitResident("anja", "keep", "swept", "portrait"));
            Assert.StartsWith("Choose", game.FitResident("anja", "m-heavy", "none", "portrait"));
            Assert.EndsWith(" · poke", game.FitHat("anja", "poke", "portrait"));
            Draw();
            Assert.EndsWith(" · boater", game.FitHat("anja", "boater", "walk"));
            Draw();
            Assert.EndsWith(" · none", game.FitHat("anja", "none", "home"));
            Draw();
            Assert.StartsWith("Choose", game.FitHat("anja", "kepi", "portrait"));
            Assert.Contains("Ivar · cottage", game.StudyMapmaker("cottage"));
            Draw();
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("Court of Hours · green", game.StudyDress("celestial", "18", "green"));
            Assert.Equal("celestial", game.Country.ValleyTown.Site.Set);
            Draw();
            Assert.Contains("oskar · home", game.StudyDress("celestial", "18", "oskar-home"));
            Draw();
            step += 60;
            Draw();
            string human = game.StudyDress("celestial", "18", "mara");
            Assert.Contains("mara · portrait", human);
            Draw();
            Assert.Equal(human, game.StudyTrace("celestial", "plain", "18", "mara"));
            Assert.EndsWith(" · trace of stars", game.StudyTrace("celestial", "mixed", "18", "ida-read"));
            Draw();
            step += 145;
            Draw();
            Assert.EndsWith(" · trace of stars", game.StudyTrace("celestial", "stars", "18", "oskar-read"));
            Draw();
            Assert.Equal(human + " · trace of eclipse", game.StudyTrace("celestial", "eclipse", "18", "mara"));
            Draw();
            Assert.EndsWith(" · trace of wanderer", game.StudyTrace("celestial", "wanderer", "18", "oskar-walk"));
            Draw();
            Assert.StartsWith("Choose", game.StudyTrace("celestial", "unknown", "18", "mara"));
            string group = game.StudyTrace("celestial", "mixed", "18", "green");
            Assert.Equal(6, group.Split(" · trace of ").Length - 1);
            Draw();
            Assert.Contains("Meridian Guard · green", game.StudyDress("vesper", "18", "green"));
            Draw();
            Assert.Contains("Green Register · green", game.StudyDress("necromancers", "18", "green"));
            Assert.Equal("necromancers", game.Country.ValleyTown.Site.Set);
            Draw();
            Assert.Contains("oskar · portrait", game.StudyDress("necromancers", "18", "oskar"));
            Draw();
            step += 48;
            Draw();
            Assert.Contains("Works Reserve · green", game.StudyDress("mains", "18", "green"));
            Draw();
            Assert.Contains("fitter · portrait", game.StudyShift("fitter", "portrait"));
            Assert.Contains("no eyes", game.StudyEyes("next"));
            Draw();
            Assert.Contains("Second shift · green", game.StudyShift("pair", "green"));
            Draw();
            Assert.Contains("Second shift · floor", game.StudyShift("all", "floor"));
            Draw();
            step += 81;
            Draw();
            Assert.Contains("Second shift · glass", game.StudyShift("all", "glass"));
            Draw();
            Assert.Contains("sapper · walk", game.StudyShift("sapper", "walk"));
            Draw();
            Assert.Contains("Sixth Regiment · green", game.StudyReserve("mains", "all"));
            Draw();
            Assert.Contains("Sixth Regiment · salute", game.StudyReserve("blackout", "officers-salute"));
            Draw();
            step += 84;
            Draw();
            Assert.Contains("Sixth Regiment · march", game.StudyReserve("limewash", "enlisted-march"));
            Draw();
            step += 104;
            Draw();
            Assert.Contains("colonel · portrait", game.StudyReserve("saved", "colonel"));
            Draw();
            Assert.StartsWith("Choose saved", game.StudyReserve("solar", "enlisted"));
            Assert.StartsWith("Use a lineup", game.StudyReserve("mains", "officers-floor"));
            Assert.StartsWith("Choose a single", game.StudyReserve("mains", "sergeant-glass"));
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("Painted Heights · green", game.StudyDress("heights", "18", "green"));
            Assert.Equal("heights", game.Country.ValleyTown.Site.Set);
            Draw();
            foreach (var name in new[] { "lida", "oskar", "mara", "petra" })
            {
                Assert.Contains(name + " · home", game.StudyDress("heights", "18", name + "-home"));
                Draw();
            }
            Assert.Contains("oskar · walk", game.StudyDress("heights", "18", "oskar-walk"));
            step += 27;
            Draw();
            Assert.Contains("Terrace Guard · green", game.StudyDress("snowline", "18", "green"));
            Draw();
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("Still Current · green", game.StudyDress("still_current", "18", "green"));
            Assert.Equal("still_current", game.Country.ValleyTown.Site.Set);
            Draw();
            foreach (var name in new[] { "lida", "silas", "mara", "anja" })
            {
                Assert.Contains(name + " · home", game.StudyDress("still_current", "18", name + "-home"));
                step += 102;
                Draw();
            }
            Assert.Contains("anja · walk", game.StudyDress("still_current", "18", "anja-walk"));
            step += 71;
            Draw();
            Assert.Contains("Canal Rifles · green", game.StudyDress("field-drab", "18", "green"));
            Draw();
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("The Long Caravan · green", game.StudyDress("long_caravan", "18", "green"));
            Assert.Equal("long_caravan", game.Country.ValleyTown.Site.Set);
            Draw();
            foreach (var name in new[] { "lida", "oskar", "nels", "mara" })
            {
                Assert.Contains(name + " · home", game.StudyDress("long_caravan", "18", name + "-home"));
                step += 42;
                Draw();
            }
            Assert.Contains("Wind Lancers · green", game.StudyDress("storm-blue", "18", "green"));
            Draw();
            Assert.Contains("mara · walk", game.StudyDress("wind_lancers", "18", "mara-walk"));
            step += 92;
            Draw();
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("Orchard Cross · green", game.StudyDress("rural", "18", "strand"));
            Assert.Equal("colonial", game.Country.ValleyTown.Site.Set);
            var atCustoms = game.Player.Feet;
            Draw();
            Assert.Contains("Railway Cut · green", game.StudyDress("utilitarian", "18", "strand"));
            Assert.Equal(atCustoms, game.Player.Feet);
            Draw();
            Assert.Contains("Survey Strand · green", game.StudyDress("colonial", "18", "strand"));
            Assert.Equal(atCustoms, game.Player.Feet);
            Draw();
            foreach (var name in new[] { "anja", "oskar", "rosa" })
            {
                Assert.Contains(name + " · home", game.StudyDress("colonial", "18", name + "-home"));
                step += 27;
                Draw();
            }
            Assert.Contains("anja · walk", game.StudyDress("colonial", "18", "anja-walk"));
            step += 96;
            Draw();
            Assert.Contains("River Survey Corps · green", game.StudyDress("white-station", "18", "green"));
            Draw();
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            Assert.Contains("Railway Cut · green", game.StudyDress("utilitarian", "18", "green"));
            Draw();
            Assert.Contains("lida · home", game.StudyDress("utilitarian", "18", "lida-home"));
            Draw();
            var station = game.Player.Feet;
            foreach (var glaze in new[] { "ivory", "celadon", "ink", "honey" })
            {
                Assert.Contains(glaze + " porcelain", game.StudyPorcelain("utilitarian", glaze, "18", "lida-home"));
                Draw();
                Assert.Equal(station, game.Player.Feet);
            }
            Assert.StartsWith("Choose mixed", game.StudyPorcelain("utilitarian", "bogus", "18", "first"));
            Assert.Contains("porcelain", game.StudyPorcelain("midnight", "mixed", "18", "green"));
            Draw();
            Assert.Contains("plume horns", game.StudyCircuit("first"));
            Draw();
            Assert.Contains("festival boots", game.StudyCobbler("festival", "horn", "oskar-boots"));
            Draw();
            Assert.Contains("hook nails", game.StudyCobbler("caravan", "hook", "mara-hand"));
            Draw();
            Assert.Contains("filed nails", game.StudyCobbler("lancer", "filed", "nels-side"));
            Draw();
            Assert.Contains("lagoon tide", game.StudyLanding("first"));
            Draw();
            Assert.Contains("long neck", game.StudyHorns("long_caravan", "plume", "18", "lida-listen-tall"));
            Draw();
            Assert.Contains("swift horns", game.StudyHorns("long_caravan", "swift", "18", "oskar-listen"));
            Draw();
            Assert.Contains("plume horns", game.StudyHorns("long_caravan", "mixed", "18", "first"));
            Draw();
            Assert.Contains("bow horns", game.StudyHorns("storm-blue", "bow", "18", "mara-walk"));
            Draw();
            Assert.DoesNotContain("horns", game.StudyDress("long_caravan", "18", "first"));
            Draw();
            string platform = game.StudyPlatform("first");
            Assert.Contains("ivory porcelain", platform);
            Assert.Contains("celadon porcelain", platform);
            Draw();
            Assert.Contains("lagoon tide", game.StudyTide("colonial", "lagoon", "18", "anja-walk"));
            Draw();
            Assert.Contains("mist tide", game.StudyTide("colonial", "mixed", "18", "green"));
            Draw();
            Assert.Contains("dusk tide", game.StudyTide("survey_corps", "dusk", "18", "green"));
            Draw();
            Assert.Contains("lida · caller", game.StudyCaller());
            Draw();
            step += 226;
            Draw();
            Assert.DoesNotContain("porcelain", game.StudyDress("utilitarian", "18", "first"));
            Draw();
            Assert.Contains("Railway garrison · green", game.StudyDress("madder", "18", "green"));
            Draw();
            Assert.StartsWith("Use green", game.StudyDress("garrison", "18", "second"));
            Assert.Contains("nels · walk", game.StudyDress("fir", "18", "nels-walk"));
            Draw();
            Assert.Contains("Winter Porte · green", game.StudyDress("winter_porte", "18", "green"));
            Assert.Equal("winter_porte", game.Country.ValleyTown.Site.Set);
            Draw();
            Assert.Contains("lida · home", game.StudyDress("winter_porte", "18", "lida-home"));
            Draw();
            Assert.Contains("Straits Guard · green", game.StudyDress("ice-road", "18", "green"));
            Draw();
            foreach (var fitting in new[] { "south_gate", "bale_wharf", "sail_court", "silk_market",
                "winter_porte_fire", "colonial_fire", "rural_fire" })
            {
                Assert.Contains(" · green", game.StudyDress(fitting, "18", "green"));
                Draw();
            }
            Assert.Contains("quay-sentry", game.StudyDress("south_gate", "18", "lida-walk"));
            Draw();
            Assert.Contains("silas · walk", game.StudyDress("quay_guard", "18", "silas-walk"));
            Draw();
            Assert.Contains("Straits Guard · green", game.StudyDress("ice-road", "18", "ice"));
            Draw();
            Assert.True(game.Country.Cottage?.Harbour?.Frozen);
            var ice = game.Player.Feet.Y;
            for (int i = 0; i < 75; i++) game.Step(default, 1f / 60);
            Assert.Equal(ice, game.Player.Feet.Y, 2);
            Assert.Contains("Winter Porte · green", game.StudyDress("winter_porte", "18", "second"));
            Draw();
            Assert.Contains("Winter Porte · green", game.StudyDress("winter_porte", "18", "green"));
            Draw();
            Assert.Contains("lida · home", game.StudyDress("winter_porte", "18", "lida-home"));
            Draw();
            var floor = game.Player.Feet.Y;
            for (int i = 0; i < 75; i++) game.Step(default, 1f / 60);
            Assert.Equal(floor, game.Player.Feet.Y, 2);
            Assert.Contains("Orchard Cross · green", game.StudyCast("18", "first"));
            Draw();
            Assert.Null(game.Country.Cottage?.Harbour);
            game.GoTo("cottage");
            Draw();
            Assert.StartsWith("Start with", game.StudyEyes("next"));
            Assert.StartsWith("Start with", game.StudyMapmaker("room"));
        });
    }

    [Fact]
    public void Keys_on_the_four_drives_follow_their_own_crank_in_world_time()
    {
        foreach (double seconds in new[] { 0, .13, .75, 1.5, 3.995, 4.02, 56537.2 })
        {
            double t = seconds % 4 * Math.Tau / 4;
            double[] drive = [-t, t + Math.PI, t, t];
            for (int i = 0; i < drive.Length; i++)
            {
                double local = OrchardSitter.WindingTime(i, seconds) * Math.Tau / 4;
                Assert.Equal(Math.Cos(drive[i]), -Math.Cos(local), 5);
                Assert.Equal(Math.Sin(drive[i]), Math.Sin(local), 5);
            }
        }
    }

    [Fact]
    public void ResidentWardrobe_selects_eye_paint_independently_of_cast_and_card_order()
    {
        var book = new ResidentWardrobe(new() { ["amber"] = [], ["green"] = [], ["blue"] = [] }, []);
        var reverse = book with { Eyes = book.Eyes.Reverse().ToDictionary() };
        var choices = Enumerable.Range(0, 500).Select(i => book.PickEyes(7, (ulong)i)).ToArray();
        Assert.Equal(book.Eyes.Count, choices.Distinct().Count());
        for (int i = choices.Length - 1; i >= 0; i--)
            Assert.Equal(choices[i], reverse.PickEyes(7, (ulong)i));
    }
}
