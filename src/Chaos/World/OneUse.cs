using RustyWorlds.Handling;

namespace Chaos.World;

/// <summary>A single usable action attached to a thing or person.</summary>
internal sealed class OneUse(Use use, Func<Asking, string?> does) : IOffersUses
{
    internal Func<string?>? WhyNot { get; init; }
    internal Func<bool>? When { get; init; }

    public IReadOnlyList<Verb> Verbs { get; } = [use.Verb];

    public void Offer(in Asking asking, List<Use> uses)
    {
        if (When?.Invoke() != false) uses.Add(WhyNot is null ? use : use with { WhyNot = WhyNot() });
    }

    public string? Do(in Asking asking, Verb verb) => does(asking);
}
