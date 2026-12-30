using Chaos.Field;

namespace Chaos.Tests;

public sealed class OrchardCastTests
{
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
            var keeper = roll.Single(p => p.Name == "anja");
            Assert.Equal("anja · Beekeeper · sorrel/two-braids/auburn · day/ochre · slate · 172 cm", keeper.Description);
            Assert.Equal(12, roll.DistinctBy(p => p.Cut).Count());
            var reversed = roster with { People = roster.People.Reverse().ToArray() };
            Assert.Equal(roll, reversed.Dress(18, book).Reverse());
            var changed = roster with { Edits = new() { ["anja"] = new(Cut: "stroll", Colour: "brick") } };
            var dressed = changed.Dress(18, book);
            Assert.Equal(keeper with { Cut = "stroll", Colour = "brick" }, dressed.Single(p => p.Name == "anja"));
            Assert.Equal(roll.Select(p => p.Face), dressed.Select(p => p.Face));
            changed.Edits["anja"] = new(Face: "quince", Hair: "loose", Eyes: "peat");
            for (uint seed = 0; seed < 48; seed++)
            {
                var people = changed.Dress(seed, book);
                Assert.Equal(people.Length, people.DistinctBy(p => p.Face).Count());
                foreach (var person in people)
                {
                    var head = roster.Faces[person.Face];
                    Assert.Equal(head.Frame, roster.Cuts[person.Cut].Frame);
                    Assert.Contains(person.Hair, head.Hair);
                    Assert.Contains(person.Eyes, book.Eyes.Keys);
                    if (person.Name == "anja")
                        Assert.Equal(("quince", "loose", "peat"), (person.Face, person.Hair, person.Eyes));
                }
            }
        });
    }
}
