using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

namespace Chaos.Tests;

/// <summary>Run key edges through the country controller, fixed steps and actual weapon rigs.</summary>
internal sealed class CountryWeaponInput(ChaosProduct game)
{
    internal static EngineTestHost CreateHost()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../content"));
        return EngineTestHost.Create(new EngineTestHostOptions
        {
            Content = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(root, file).Replace('\\', '/'), file => (ReadOnlyMemory<byte>)File.ReadAllBytes(file)),
        });
    }

    private ulong tick;
    internal void Press(KeyboardControl key = KeyboardControl.None, uint steps = 1)
    {
        ProductUpdateFacts facts = new(ProductLifecycleState.Running, 1, 1, 0, tick, 60, steps, 0, 1.0 / 60);
        tick += steps;
        game.Update(new ProductUpdate(facts, key == KeyboardControl.None ? [] : [
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Released },
        ]));
    }

    internal void Advance(int steps)
    {
        for (int i = 0; i < steps; i++) Press();
    }
}
