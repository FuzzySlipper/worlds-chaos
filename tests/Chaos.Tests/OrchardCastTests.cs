using Chaos.Field;

namespace Chaos.Tests;

public sealed class OrchardCastTests
{
    [Fact]
    public void Gate_watch_borrows_enlisted_clothes_and_each_fire_service_issues_both_fits()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var book = ResidentWardrobe.Load(engine);
            var catalog = OrchardCast.Load(engine);
            var watch = catalog.Fitting("south_gate")!;
            Assert.Equal("deep-water", watch.Livery);
            Assert.Same(catalog.Sets["quay_guard"].Roles["sentry_f"], watch.Roles["lida"]);
            var pair = catalog.Dress(18, book, watch with { Edits = [] });
            Assert.Equal("quay-sentry sentinel", string.Join(' ', pair.Select(p => p.Cut)));
            Assert.Equal("gate-fez watch-fez", string.Join(' ', pair.Select(p => p.Hat)));
            Assert.Equal("lantern", catalog.Sets["quay_guard"].Roles["mara"].Cuts.Single());
            foreach (var key in catalog.Fittings.Keys)
            {
                var shift = catalog.Fitting(key)!;
                var looks = catalog.Dress(18, book, shift);
                Assert.Equal(shift.Roles.Count, looks.Length);
                foreach (var person in looks)
                    Assert.Equal(catalog.Faces[person.Face].Frame, catalog.Cuts[person.Cut].Frame);
            }
            foreach (var district in new[] { "rural", "utilitarian", "winter_porte", "colonial", "celestial",
                "long_caravan", "heights", "still_current", "necromancers" })
            {
                var company = catalog.Sets[district + "_fire"];
                Assert.Equal(district, company.District);
                var crew = catalog.Dress(18, book, company with { Edits = [] });
                Assert.Equal("pump-f pump-m", string.Join(' ', crew.Select(p => p.Cut)));
                Assert.All(crew, p => Assert.Equal(company.Livery, p.Colour));
            }
        });
    }

    [Fact]
    public void Changing_towns_keeps_the_wearers_and_issuing_colours_keeps_their_uniforms()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var book = ResidentWardrobe.Load(engine);
            var roster = OrchardCast.Load(engine) with { Edits = new() { ["lida"] = new(Hat: "none") } };
            var town = roster.Sets["utilitarian"] with { Edits = new() { ["lida"] = new(Cut: "habit", Hat: "boater") } };
            var unit = roster.Sets["garrison"] with { Edits = [] };
            var port = roster.Sets["winter_porte"] with { Edits = [] };
            var guard = roster.Sets["quay_guard"] with { Edits = [] };
            var court = roster.Sets["celestial"] with { Edits = [] };
            var meridian = roster.Sets["meridian_guard"] with { Edits = [] };
            var register = roster.Sets["necromancers"] with { Edits = [] };
            var reserve = roster.Sets["works_reserve"] with { Edits = [] };
            var heights = roster.Sets["heights"] with { Edits = [] };
            var terrace = roster.Sets["terrace_guard"] with { Edits = [] };
            var current = roster.Sets["still_current"] with { Edits = [] };
            var rifles = roster.Sets["canal_rifles"] with { Edits = [] };
            var caravan = roster.Sets["long_caravan"] with { Edits = [] };
            var lancers = roster.Sets["wind_lancers"] with { Edits = [] };
            var strand = roster.Sets["colonial"] with { Edits = [] };
            var corps = roster.Sets["survey_corps"] with { Edits = [] };
            for (uint seed = 0; seed < 24; seed++)
            {
                var rural = roster.Dress(seed, book);
                var urban = roster.Dress(seed, book, town);
                var porcelain = roster.Dress(seed, book, town, "mixed");
                Assert.Equal(urban, porcelain.Select(p => p with { Glaze = null }));
                Assert.All(porcelain, p => Assert.Contains(p.Face, roster.Porcelain[p.Glaze!].Faces));
                var glazedUnit = roster.Dress(seed, book, unit, "mixed");
                Assert.All(glazedUnit, p => Assert.Equal(porcelain.Single(c => c.Name == p.Name).Glaze, p.Glaze));
                Assert.Equal(("none", "habit", "boater"), (rural[0].Hat, urban[0].Cut, urban[0].Hat));
                var parade = roster.Dress(seed, book, unit);
                Assert.Equal("staff line rifles signals", string.Join(' ', parade.Select(p => p.Cut)));
                var quay = roster.Dress(seed, book, port);
                var watch = roster.Dress(seed, book, guard);
                Assert.Equal("admiral sentinel outrider lantern", string.Join(' ', watch.Select(p => p.Cut)));
                Assert.Equal(rural.Length, quay.Length);
                Assert.All(quay.Concat(watch), look => Assert.Equal("strait", roster.Cuts[look.Cut].Trims));
                var scholars = roster.Dress(seed, book, court);
                var sentries = roster.Dress(seed, book, meridian);
                Assert.Equal("equinox threshold lancer flame", string.Join(' ', sentries.Select(p => p.Cut)));
                Assert.Equal(rural.Length, scholars.Length);
                Assert.All(scholars.Concat(sentries), look => Assert.Equal("hours", roster.Cuts[look.Cut].Trims));
                var staff = roster.Dress(seed, book, register);
                var detail = roster.Dress(seed, book, reserve);
                Assert.Equal("warden-major sapper conscript orderly", string.Join(' ', detail.Select(p => p.Cut)));
                Assert.Equal(rural.Length, staff.Length);
                Assert.All(staff.Concat(detail), look => Assert.Equal("register", roster.Cuts[look.Cut].Trims));
                if (seed == 18) Assert.Equal("tally", staff.Single(p => p.Name == "oskar").Cut);
                var makers = roster.Dress(seed, book, heights);
                var battery = roster.Dress(seed, book, terrace);
                Assert.Equal("bastion gunner wallguard beacon", string.Join(' ', battery.Select(p => p.Cut)));
                Assert.Equal(rural.Length, makers.Length);
                Assert.All(makers.Concat(battery), look => Assert.Equal("terrace", roster.Cuts[look.Cut].Trims));
                var trades = roster.Dress(seed, book, current);
                var companyLine = roster.Dress(seed, book, rifles);
                Assert.Equal("quilted lock-rifle canal-captain wire", string.Join(' ', companyLine.Select(p => p.Cut)));
                Assert.Equal(rural.Length, trades.Length);
                Assert.All(trades.Concat(companyLine), look => Assert.Equal("canal", roster.Cuts[look.Cut].Trims));
                Assert.All(companyLine, look => Assert.True(roster.Cuts[look.Cut].BoundLegs));
                var traders = roster.Dress(seed, book, caravan);
                var riders = roster.Dress(seed, book, lancers);
                Assert.Equal("trail-captain iron-rider advance wind-banner", string.Join(' ', riders.Select(p => p.Cut)));
                Assert.Equal(rural.Length, traders.Length);
                Assert.All(traders.Concat(riders), look => Assert.Equal("road", roster.Cuts[look.Cut].Trims));
                var river = roster.Dress(seed, book, strand);
                var landing = roster.Dress(seed, book, corps);
                Assert.Equal("river-major pioneer landing sextant", string.Join(' ', landing.Select(p => p.Cut)));
                Assert.Equal(rural.Length, river.Length);
                Assert.All(river.Concat(landing), look => Assert.Equal("strand", roster.Cuts[look.Cut].Trims));
                if (seed == 18)
                {
                    Assert.Equal(12, makers.Select(p => p.Cut).Distinct().Count());
                    Assert.Equal(12, makers.Select(p => p.Hat).Distinct().Count());
                    Assert.Equal("cords", makers.Single(p => p.Name == "oskar").Cut);
                    Assert.Equal(12, trades.Select(p => p.Cut).Distinct().Count());
                    Assert.Equal(12, trades.Select(p => p.Hat).Distinct().Count());
                    Assert.Equal("courier", trades.Single(p => p.Name == "silas").Cut);
                    Assert.Equal(12, traders.Select(p => p.Cut).Distinct().Count());
                    Assert.Equal(12, traders.Select(p => p.Hat).Distinct().Count());
                    Assert.Equal("windward", traders.Single(p => p.Name == "mara").Cut);
                    Assert.Equal(12, river.Select(p => p.Cut).Distinct().Count());
                    Assert.Equal(12, river.Select(p => p.Hat).Distinct().Count());
                    Assert.Equal("parasol", river.Single(p => p.Name == "anja").Cut);
                    Assert.Equal("rose-fan", river.Single(p => p.Name == "rosa").Cut);
                }
                foreach (var look in urban.Concat(parade).Concat(quay).Concat(watch).Concat(scholars).Concat(sentries)
                             .Concat(staff).Concat(detail).Concat(makers).Concat(battery).Concat(trades).Concat(companyLine)
                             .Concat(traders).Concat(riders).Concat(river).Concat(landing))
                {
                    var p = rural.Single(r => r.Name == look.Name);
                    Assert.Equal(p with { Trade = look.Trade, Cut = look.Cut, Colour = look.Colour, Hat = look.Hat }, look);
                    Assert.Equal(roster.Faces[p.Face].Frame, roster.Cuts[look.Cut].Frame);
                }
                foreach (var (company, wearers) in new[] { (unit, parade), (guard, watch), (meridian, sentries),
                             (reserve, detail), (terrace, battery), (rifles, companyLine), (lancers, riders), (corps, landing) })
                    foreach (var colour in company.Liveries!)
                        Assert.Equal(wearers.Select(p => p with { Colour = colour }),
                            roster.Dress(seed, book, company with { Livery = colour }));
            }
        });
    }

    [Fact]
    public void Studio_and_game_keep_the_same_faces_when_the_cast_changes_posture_or_clothes()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var book = ResidentWardrobe.Load(engine);
            var roster = OrchardCast.Load(engine) with { Edits = [] };
            // Shared example with the Wardrobe preview test. Keep Studio's
            // saved pins and the currently selected seed out of this comparison.
            var roll = roster.Dress(18, book);
            Assert.Equal("lilac alder elm sorrel plum birch rose oak ash rue yew quince",
                string.Join(' ', roll.Select(p => p.Face)));
            Assert.Equal("riding slouch flat sun coif kepi poke harvest silk kerchief derby boater",
                string.Join(' ', roll.Select(p => p.Hat)));
            var keeper = roll.Single(p => p.Name == "anja");
            Assert.StartsWith("anja · Beekeeper · sorrel/two-braids/auburn · day/ochre · slate · 172 cm · ", keeper.Description);
            Assert.Equal(12, roll.DistinctBy(p => p.Cut).Count());
            var reversed = roster with { People = roster.People.Reverse().ToArray() };
            Assert.Equal(roll, reversed.Dress(18, book).Reverse());
            var changed = roster with { Edits = new() { ["anja"] = new(Cut: "stroll", Colour: "brick") } };
            var dressed = changed.Dress(18, book);
            Assert.Equal(keeper with { Cut = "stroll", Colour = "brick" }, dressed.Single(p => p.Name == "anja"));
            Assert.Equal(roll.Select(p => p.Face), dressed.Select(p => p.Face));
            changed.Edits["anja"] = new(Face: "quince", Hair: "loose", Eyes: "peat", Hat: "coif");
            for (uint seed = 0; seed < 48; seed++)
            {
                var people = changed.Dress(seed, book);
                Assert.Equal(people.Length, people.DistinctBy(p => p.Face).Count());
                foreach (var person in people)
                {
                    var head = roster.Faces[person.Face];
                    Assert.Equal(head.Frame, roster.Cuts[person.Cut].Frame);
                    Assert.Equal(head.Frame, roster.Hats[person.Hat].Frame);
                    Assert.Contains(roster.Frames[head.Frame].Builds, b => b.Key == person.Build);
                    if (person.Female) Assert.Equal("none", person.Beard);
                    else Assert.Contains(person.Beard, roster.Grooming.Keys);
                    Assert.Contains(person.Hair, head.Hair);
                    Assert.Contains(person.Eyes, book.Eyes.Keys);
                    if (person.Name == "anja")
                        Assert.Equal(("quince", "loose", "peat", "coif"), (person.Face, person.Hair, person.Eyes, person.Hat));
                }
            }
        });
    }

    [Fact]
    public void Body_and_beard_weights_leave_height_independent_and_allow_deliberate_overrides()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var book = ResidentWardrobe.Load(engine);
            var roster = OrchardCast.Load(engine) with { Edits = [] };
            var men = roster.Frames["m"].Builds;
            var ordinary = men[0].Key;
            var chosen = men[^1].Key;
            var bodyWeights = new Dictionary<string, int>(roster.BodyWeights);
            foreach (var build in men) bodyWeights[build.Key] = build.Key == ordinary ? 1 : 0;
            var weighted = roster with
            {
                BodyWeights = bodyWeights,
                Grooming = new() { ["none"] = 0, ["full"] = 1 },
                Edits = new() { ["oskar"] = new(Build: chosen, Beard: "none") }
            };
            for (uint seed = 0; seed < 16; seed++)
            {
                var a = roster.Dress(seed, book);
                var b = weighted.Dress(seed, book);
                for (int i = 0; i < a.Length; i++)
                {
                    var expected = a[i].Female ? a[i] : a[i].Name == "oskar" ?
                        a[i] with { Build = chosen, Beard = "none" } :
                        a[i] with { Build = ordinary, Beard = "full" };
                    Assert.Equal(expected, b[i]);
                }
            }
        });
    }
}
