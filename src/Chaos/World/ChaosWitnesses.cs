using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;

namespace Chaos.World;

/// <summary>
/// Chaos's <see cref="IOwnerRules"/>: Northbank's guild owns the grain wagon (<see cref="ChaosMap.GrainWagonId"/>)
/// and its cargo, so taking grain from it without belonging to the guild is minded (<see cref="Leave.No"/>) and
/// reads as stealing via <see cref="Ownership.StealWords"/>. Redgate's Quartermaster Chest and unowned ground
/// items stay free to use.
/// </summary>
internal sealed class ChaosOwnerRules(ChaosWorld world) : IOwnerRules
{
    internal const string GuildGroup = "guild";
    internal static readonly Owner GuildOwner = Owner.Of(GuildGroup);

    public Owner Around(string thing, in Spot began) =>
        string.Equals(thing, ChaosMap.GrainWagonId, StringComparison.Ordinal) ? GuildOwner : Owner.Nobody;

    public Owner Away(string thing) =>
        string.Equals(thing, ChaosMap.GrainWagonId, StringComparison.Ordinal) ? GuildOwner : Owner.Nobody;

    public Leave May(in Asking asking, Verb verb, in Owner owner)
    {
        if (owner == GuildOwner && string.Equals(verb.Name, world.Contents.Take.Verb.Name, StringComparison.Ordinal))
            return Leave.No;
        return Leave.Free;
    }

    public bool IsOf(ActorId who, string group) =>
        string.Equals(group, GuildGroup, StringComparison.Ordinal)
        && string.Equals(ChaosPeople.SideOf(world.Ledger.OriginOf(who).Name), GuildGroup, StringComparison.Ordinal);

    public Owner? After(in Owner gone) => null;

    public string Says(in Owner owner) => owner == GuildOwner
        ? "Northbank's"
        : owner.Person is ActorId person && world.Ledger.Knows(person)
            ? $"{ChaosPeople.DisplayName(world.Ledger.OriginOf(person).Name)}'s"
            : owner.Group ?? "";

    public string Say(Verb verb, string words, string whose, bool minded) =>
        Ownership.StealWords(verb, words, whose, minded);
}

/// <summary>
/// Chaos's <see cref="IUniformRules"/> backing <see cref="TakingWitnesses"/> so witnessed theft deeds are stored
/// directly in <see cref="ChaosReports.Knowledge"/> through <see cref="Uniforms.WitnessedDeed"/> with no second store.
/// Completed thefts ("stole" / "carried off") against a watcher's own side turn them hostile; interrupted attempts
/// ("reached for" / "fumbled at") remain distinct observations in <see cref="Knowledge"/> without marking them hostile.
/// </summary>
internal sealed class ChaosUniformRules : IUniformRules
{
    public UniformPiece? PieceOf(in Lot lot) => null;

    public IReadOnlyList<Worn> WornBy(string subject) => [];

    public string? TrueSideOf(string subject) => ChaosPeople.SideOf(subject);

    public string SideName(string side) => side switch
    {
        ChaosOwnerRules.GuildGroup => "Northbank's guild",
        "crown" => "the Crown",
        "porte" => "Winter Porte",
        _ => side,
    };

    public Attitude? AgainstDeed(string watcher, string? watcherSide, string victimSide, ReadOnlySpan<char> deed)
    {
        if (deed.SequenceEqual("returned")) return Attitude.Neutral;
        if (watcherSide is null) return null;
        if (!deed.SequenceEqual("stole") && !deed.SequenceEqual("carried off")) return null;
        return string.Equals(watcherSide, victimSide, StringComparison.Ordinal)
            ? Attitude.Hostile
            : null;
    }

    internal static bool IsTheftDeed(in Account account) =>
        Uniforms.IsDeed(account)
        && (account.What.EndsWith(":stole", StringComparison.Ordinal)
            || account.What.EndsWith(":carried off", StringComparison.Ordinal));
}
