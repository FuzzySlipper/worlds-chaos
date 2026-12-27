using System.Numerics;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class FieldTests
{
    [Fact]
    public void Walking_for_a_second_takes_a_second_and_a_night_brings_noon_once()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using ChaosProduct game = new(engine);
            Vector2 startXZ = new(game.Player.Feet.X, game.Player.Feet.Z);
            FpsInputFrame ahead = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 60; i++) game.Step(ahead, 1f / 60);
            float walked = Vector2.Distance(startXZ, new Vector2(game.Player.Feet.X, game.Player.Feet.Z));
            Assert.True(game.Player.Grounded && walked > 2, $"feet at {game.Player.Feet} (started at {startXZ}, walked {walked:F2} m)");
            Assert.Equal(12 * 3600 + 1, game.Clock.Now, .001);
            game.Clock.Begin("sleeping", 24 * 3600);
            game.Clock.Pass();
            Assert.Equal(1, game.Days);
        });
    }
}
