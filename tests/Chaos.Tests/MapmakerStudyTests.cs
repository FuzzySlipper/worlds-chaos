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
            Assert.Contains("Ivar · cottage · room", game.StudyMapmaker("cottage"));
            Draw();
            var eye = game.Player.Eyes;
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
            Assert.Equal("Orchard Cross · paint", game.StudyMapmaker("paint"));
            Draw();
            Assert.Empty(game.Country.ValleyTown.CaptureHouses());
            game.GoTo("cottage");
            Draw();
            Assert.StartsWith("Start with", game.StudyMapmaker("room"));
        });
    }
}
