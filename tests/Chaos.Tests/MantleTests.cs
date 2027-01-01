using Chaos.Field;
using Rusty.Engine;

namespace Chaos.Tests;

public sealed class MantleTests
{
    [Fact]
    public void Passing_across_the_slope_and_retreating_do_not_warn_the_den()
    {
        var watch = new MantleWatch();
        Assert.Null(watch.Observe(0, 0, 20));
        Assert.Null(watch.Observe(12, -8, 9));
        Assert.Null(watch.Observe(14, 1, 8));
        Assert.Null(watch.Observe(15, 6, 7));
        Assert.Null(watch.Observe(18, 2, 10));
        Assert.Equal(0d, watch.Observe(20, 2, 10));
        Assert.Equal(1d, watch.Observe(21, 1, 9));
        Assert.Null(watch.Observe(29, 1, 9));
        Assert.Null(watch.Observe(40, 1, 9));
        Assert.Null(watch.Observe(41, 1, 19));
        Assert.Null(watch.Observe(42, 1, 10));
        Assert.Equal(0d, watch.Observe(44, 1, 10));
    }

    [Fact]
    public void The_amber_fold_passes_from_one_post_to_the_next()
    {
        for (int i = 0; i < 3; i++)
        {
            double time = 1.38 * i;
            Assert.Equal(0f, MantleWatch.Opening(time, i), 4);
            Assert.Equal(1f, MantleWatch.Opening(time + 1.1, i));
            Assert.Equal(0f, MantleWatch.Opening(time + 2.8, i));
            if (i == 0) continue;
            // Wait for the answer to start before folding the previous fan.
            Assert.Equal(1f, MantleWatch.Opening(time + .3, i - 1));
            Assert.InRange(MantleWatch.Opening(time + .3, i), .4f, .8f);
            Assert.InRange(MantleWatch.Opening(time + 1.1, i - 1), .01f, .4f);
        }
    }

    [Fact]
    public void The_blink_crosses_the_crown_without_ever_closing_every_eye()
    {
        for (int i = 0; i < 7; i++)
        {
            double t = 1.35 + i * .126;
            Assert.Equal(1, MantleWatch.Lid(t, i), 4);
            Assert.Contains(Enumerable.Range(0, 7), eye => MantleWatch.Lid(t, eye) == 0);
        }
    }

    [Fact]
    public void The_lower_road_defender_waits_for_the_second_signal_then_finishes_one_return_stride()
    {
        var watch = new MantleWatch();
        float Sample(double t, float z) => MantleWatch.Sortie(watch.Observe(t, 1.6f, z));
        Assert.Equal(0f, Sample(0, 17));
        Assert.Equal(0f, Sample(1, 12));
        Assert.Equal(0f, Sample(3, 12));
        Assert.Equal(0f, Sample(4.4, 11));
        Assert.InRange(Sample(4.8, 11), .10f, .13f);
        Assert.InRange(Sample(7.8, 12), 3f, 3.2f);
        Assert.Equal(7f, Sample(11.9, 10));
        Assert.Equal(0f, Sample(15, 10));
        Assert.Equal(0f, Sample(35, 10));
    }

    [Fact]
    public void The_three_watchers_can_fold_and_leave_the_study()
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
            Assert.Contains("3 watchers", game.StudyMantles("relay"));
            Draw(0);
            Draw(126);
            Draw(287);
            Assert.Contains("3 defenders", game.StudyMantles("crew"));
            Draw(340);
            Draw(450);
            Draw(531);
            Draw(760);
            Assert.Contains("2 watchers and 1 defender", game.StudyMantles("below"));
            Draw(761);
            Draw(1040);
            Assert.Contains("2 watchers and 1 defender", game.StudyMantles("den"));
            Draw(1070);
            Draw(1480);
            Assert.Contains("off", game.StudyMantles("off"));
            Draw(1490);
        });
    }
}
