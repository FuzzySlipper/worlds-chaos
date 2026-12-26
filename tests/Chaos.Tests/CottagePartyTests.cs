using System.Numerics;
using Chaos.Field;
using Rusty.Engine;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

public sealed class CottagePartyTests
{
    [Fact]
    public void Raising_the_inspected_rifle_clears_the_thumb_and_keeps_both_sights_on_axis()
    {
        Carbine gun = new();
        gun.ToggleInspect();
        Transform turned = gun.Pose(.6f, 1, false, false);
        Assert.True(turned.Rotation.Y > .35f);
        Transform aimed = gun.Pose(.6f, 2, true, true);
        Assert.False(gun.Inspecting);
        Assert.Equal(1f, gun.ThumbRoll);
        foreach (float z in new[] { -.0465f, -.52f })
        {
            Vector3 sight = Vector3.Transform(new Vector3(0, .0272f, z), aimed.Rotation) + aimed.Translation;
            Assert.Equal(0, sight.X, .0001f);
            Assert.Equal(0, sight.Y, .0001f);
        }
        gun.ToggleSling();
        gun.Pose(.5f, 3, true, false);
        Assert.False(gun.Visible);
        gun.ToggleInspect();
        gun.Pose(.6f, 4, false, false);
        Assert.True(gun.Visible && gun.Inspecting);
    }

    [Fact]
    public void A_visit_loads_the_cast_and_releases_the_portrait_camera_on_return_to_the_cottage()
    {
        string content = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../content"));
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(content, file).Replace('\\', '/'), file => (ReadOnlyMemory<byte>)File.ReadAllBytes(file)),
        });
        host.Call(engine =>
        {
            using ChaosProduct game = ChaosProduct.CreateCountry(engine, includeTrees: false);
            game.Start();
            ulong step = 0;
            void Press(KeyboardControl key)
            {
                ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, step++, 60, 1, 0, 1.0 / 60);
                game.Update(new ProductUpdate(facts, [
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
                    new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released }
                ]));
            }
            Press(KeyboardControl.Digit9);
            Press(KeyboardControl.Digit0);
            Assert.InRange(game.Player.PortraitFov!.Value, 14, 19);
            Press(KeyboardControl.KeyE);
            Press(KeyboardControl.KeyI);
            Assert.Null(game.Player.PortraitFov);
            Press(KeyboardControl.Digit0);
            Press(KeyboardControl.Digit8);
            Assert.Null(game.Player.PortraitFov);
            Assert.Equal(ChaosMode.Country, game.Mode);
        });
    }
}
