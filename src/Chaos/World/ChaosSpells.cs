using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Chaos.World;

internal sealed record MageTuning(float Health, float Distance, float Speed, float FireballChance,
    float BeamChance, float ShieldChance, float Wait, float ExtraWait, float Weight,
    float TurnCasting, float TurnBetween, float ShieldLinger);

internal sealed record Spell(float Warning, float Recovery, float Cost, double Damage = 0, float Speed = 0,
    float Reach = 0, float Hold = 0, float Radius = 0, float Power = 0, float Impulse = 0,
    float Every = 0, float Longest = 0, float Turn = 0, float FacingCosine = 0)
{
    internal Attack Attack(string name, bool firstPerson)
    {
        bool shield = name == ChaosSpells.Shield;
        return new(name, Reach, Warning, Recovery)
        {
            As = Reaching.Spell, Starts = firstPerson ? .85f : .76f, Girth = .08f, Speed = Speed,
            Cast = new(shield ? CastTo.Oneself : CastTo.Line)
            {
                Harms = !shield, FlinchBreaks = false, Slows = name != ChaosSpells.Bolt, Holds = Hold,
                Keeps = Every > 0 ? new(Every) { Longest = Longest, Turns = Turn * MathF.PI / 180 } : null,
                Bursts = Radius > 0 ? new Charge(new Attack(name, Radius, 0, 0)
                    { As = Reaching.Spell, Heavy = true, Push = .8f }) { StaggersFrom = .35f } : null
            }
        };
    }
}

internal sealed record SpellBook(MageTuning Mage, Dictionary<string, Spell> Spells)
{
    internal static SpellBook Read()
    {
        using Stream stream = typeof(SpellBook).Assembly.GetManifestResourceStream("spells.json")!;
        return JsonSerializer.Deserialize<SpellBook>(stream)!;
    }
}

/// <summary>Shared spell rules. Strikes owns warnings, holds, flight, channel beats, cover and interruption.</summary>
internal sealed class ChaosSpells(ChaosWorld world)
{
    internal const string Bolt = "bolt", Fireball = "fireball", Beam = "beam", Shield = "shield";
    internal static readonly string[] Names = [Bolt, Fireball, Beam, Shield];
    internal SpellBook Book { get; private set; } = SpellBook.Read();
    internal Spell this[string name] => Book.Spells[name];
    internal void Defaults() => Book = SpellBook.Read();
    internal void Tune(MageTuning mage) => Book = Book with { Mage = mage };

    internal bool Begin(ActorId who, string name, Vector3? aim = null, ActorId? target = null, bool hold = false)
    {
        if (!Book.Spells.TryGetValue(name, out Spell? spell) || world.Roster.PresenceOf(who) != Presence.Awake
            || world.Ledger.FateOf(who) != Fate.Alive || world.TryDoingOf(who) is not { Is: DoingIs.Free } doing
            || world.FocusOf(who) < spell.Cost) return false;
        return world.Strikes.Begin(who, name, aim, target, hold) && doing.Attack?.Name == name && doing.IsUnderWay;
    }

    // The first payment is at release, including beat zero of a channel.
    internal bool Pay(ActorId who, Attack attack) => world.Living.SpendFocus(who, this[attack.Name].Cost);

    internal bool Blocked(ActorId defender, ActorId caster)
    {
        if (caster == defender || world.TryDoingOf(defender) is not { Is: DoingIs.Keeping, Attack.Name: Shield }
            || world.Roster.PresenceOf(caster) == Presence.Away) return false;
        Standing standing = world.Roster.StandingOf(defender);
        var to = (world.Roster.StandingOf(caster).Feet - standing.Feet) with { Y = 0 };
        return Vector3.Dot(to, Facing.Forward(standing.Yaw)) >= this[Shield].FacingCosine * to.Length();
    }

    private readonly Dictionary<ActorId, ActorId> beamed = [];

    internal IReadOnlyList<BeamedTargetSave>? SaveBeamed()
    {
        if (beamed.Count == 0) return null;
        List<BeamedTargetSave> list = new(beamed.Count);
        foreach (var (by, met) in beamed) list.Add(new(by, met));
        list.Sort(static (a, b) => a.By.Value.CompareTo(b.By.Value));
        return list;
    }

    internal void RestoreBeamed(IReadOnlyList<BeamedTargetSave>? saved)
    {
        beamed.Clear();
        if (saved is null) return;
        foreach (BeamedTargetSave one in saved)
            beamed[one.By] = one.Met;
    }

    internal Blow? Hit(ActorId by, string name, ActorId met, double share, out string? why)
    {
        if (Blocked(met, by))
        {
            why = "shield";
            return null;
        }
        why = null;
        if (name == Beam) beamed[by] = met;
        return new Blow(this[name].Damage * share, name, by);
    }

    internal void Kept(in KeptUp cast, string? why)
    {
        if (cast.With.Name == Beam && beamed.Remove(cast.By, out ActorId last)
            && why is null && cast.Who == last && !Blocked(last, cast.By)
            && world.Roster.TryGet(last, out var actor) && world.TryDoingOf(last) is Doing struck)
            struck.Takes(HitDoes.Stagger, default, world.ReelsOf(last, actor));
    }

    // Resetting a practice match disarms just its outstanding shots. Worlds still
    // flies them to their natural end. Ordinary shots survive their caster falling.
    private readonly HashSet<Cast> stopped = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Charge> duds = new(ReferenceEqualityComparer.Instance);
    internal void Disarm(ActorId who)
    {
        beamed.Remove(who);
        foreach (ref readonly Shot shot in world.Strikes.Shots)
            if (shot.By == who && shot.Attack.Cast is Cast cast)
            {
                stopped.Add(cast);
                if (cast.Bursts is Charge burst) duds.Add(burst);
            }
    }
    internal bool Stopped(Attack attack) => attack.Cast is Cast cast && stopped.Contains(cast);
    internal bool Stopped(Charge charge) => duds.Contains(charge);

    internal void Ended(in ShotEnd end)
    {
        if (end.Shot.Attack.Cast is not Cast cast) return;
        bool cancelled = stopped.Remove(cast);
        if (cast.Bursts is Charge burst) duds.Remove(burst);
        else if (!cancelled && end.On is EndedOn.Somebody or EndedOn.Wall or EndedOn.Breakable)
            world.SpellView.Impact(world.Roster.InScene(end.Shot.Place, end.Shot.At), end.Shot.Way);
    }
}
