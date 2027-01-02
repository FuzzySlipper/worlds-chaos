using Chaos.Field;
using Rusty.Engine;

namespace Chaos.Tests;

public sealed class ChoirTests
{
    [Fact]
    public void The_choir_answers_one_approach_and_waits_for_the_visitor_to_leave()
    {
        double? began = null;
        float Hear(double time, float range) => HollowChoir.Score(time, true, range, ref began);
        Assert.Equal(0, Hear(0, 12));
        Assert.Equal(0, Hear(12, 8));
        Assert.Equal(0, Hear(15, 6));
        Assert.Equal(4, Hear(19, 6));
        Assert.Equal(10, Hear(40, 5));
        Assert.Equal(10, Hear(41, 8));
        Assert.Equal(0, Hear(46, 11));
        Assert.Equal(0, Hear(50, 4));
        Assert.Equal(2, Hear(52, 3));
    }

    [Fact]
    public void Three_clay_voices_share_a_bank_then_leave_it_clear()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            void Draw(ulong step)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, step, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, []));
            }
            Assert.Contains("3 at", game.StudyChoir("bank"));
            Draw(0);
            Draw(88);
            Draw(93);
            Assert.Equal(1, game.ChoirCalls);
            Draw(153);
            Draw(255);
            Draw(324);
            Draw(416);
            Draw(470);
            Assert.Equal(3, game.ChoirCalls);
            Assert.Contains("1 watcher", game.StudyMantles("lone"));
            Assert.Equal(0, game.ChoirCalls);
            Draw(545);
            Assert.Contains("1 at", game.StudyChoir("caller"));
            Draw(580);
            Draw(890);
            Assert.Contains("off", game.StudyChoir("off"));
            Draw(900);
        });
    }
}
