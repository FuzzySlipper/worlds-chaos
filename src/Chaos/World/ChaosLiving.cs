using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Moving;

namespace Chaos.World;

/// <summary>One world uses one set of rules, including actors made briefly for a visit off screen.</summary>
internal sealed partial class ChaosLiving : IBodyRules, IZoneRules
{
    private static readonly StatId FullHealth = StatId.Parse("health-at-best");
    private static readonly StatId FullBreath = StatId.Parse("breath-at-best");
    private static readonly StatId FullFocus = StatId.Parse("focus-at-best");
    private readonly ChaosWorld world;
    private readonly GaugeKind[] gauges;
    private readonly double pace;
    private bool playerSprinting;

    internal MoveStep LastPlayerStep { get; private set; }

    internal void NotePlayerStep(in MoveStep step)
    {
        LastPlayerStep = step;
        playerSprinting = step.Sprinting;
    }

    internal void ClearPlayerStep()
    {
        LastPlayerStep = default;
        playerSprinting = false;
    }

    internal LivingTuning Tuning { get; } = LivingTuning.Read();
    internal GaugeKind Breath { get; } = new("breath", TrackId.Parse("breath"));
    internal GaugeKind Focus { get; }
    internal EffectKind Burning { get; }
    internal EffectKind Mending { get; }
    internal EffectKind Bleeding { get; }
    internal EffectKind Fortified { get; } = new("fortified") { Changes = [new StatChange(FullHealth, 1)] };
    internal ZoneKind Scorch { get; }
    internal ZoneKind Refuge { get; }
    internal Bodies Bodies { get; }
    internal Zones Zones { get; }

    internal ChaosLiving(ChaosWorld world, double pace)
    {
        this.world = world;
        this.pace = pace;
        Focus = new("focus", TrackId.Parse("focus"))
        {
            Quiet = Tuning.FocusDelaySeconds * pace,
            Marks = [new GaugeMark("low focus", .2, .4)]
        };
        gauges = [Breath, Focus];
        Burning = new("burning")
        {
            Every = pace, Takes = static (effect, _) => effect.Strength,
            WhenDown = Then.Ends, WhenDead = Then.Ends, WhenAway = Then.Ends
        };
        Mending = new("mending")
        {
            Every = pace, Takes = static (effect, _) => -effect.Strength,
            WhenDown = Then.Ends, WhenDead = Then.Ends, WhenAway = Then.Ends
        };
        Bleeding = new("bleeding")
        {
            Every = pace, Takes = static (effect, _) => effect.Strength,
            WhenDown = Then.Ends, WhenDead = Then.Ends
        };
        var shape = ZoneShape.Round(Tuning.ZoneRadius, Tuning.ZoneHeight);
        Scorch = new("scorch", Burning, shape) { Strength = Tuning.BurnPerSecond };
        Refuge = new("refuge", Mending, shape) { Strength = Tuning.RecoveryPerSecond, Shunned = false };
        Flames = new("voxel-fire", Burning, ZoneShape.Box(new(3, 3), 6))
        {
            OfPlace = true,
            Strength = Tuning.BurnPerSecond,
        };
        Bodies = new(world.Ledger, world.Roster, world.Harm, this);
        Zones = new(world.Ledger, world.Roster, Bodies, this);
    }

    internal void Make(ActorId who, Actor actor, ActorKept? kept)
    {
        StatsComponent stats = new();
        actor.Add(stats);
        Track health = Add(FullHealth, world.Health, kept?.MaxHealth ?? BaseHealth(who));
        Add(FullBreath, Breath.Track, kept?.MaxBreath ?? Tuning.Breath);
        Add(FullFocus, Focus.Track, kept?.MaxFocus ?? Tuning.Focus);
        Condition.Give(actor, kept?.Condition, EffectNamed, gauges);

        // A saved effect can change the maximum. Old saves only knew the ledger fate.
        double fresh = world.Ledger.FateOf(who) == Fate.Alive ? health.MaximumValue : health.Minimum;
        health.SetCurrent(kept?.Health ?? fresh, clamp: true);

        Track Add(StatId stat, TrackId id, double maximum)
        {
            Stat full = new(maximum);
            stats.AddStat(stat, full);
            Track amount = new(full);
            stats.AddTrack(id, amount);
            return amount;
        }
    }

    private double BaseHealth(ActorId who) => who == world.Player ? Tuning.PlayerHealth
        : who == world.Mage.Who ? world.Mage.Tuning.Health : Tuning.ResidentHealth;

    internal ActorKept? Read(ActorId who, Actor actor, string? pack, string? layout)
    {
        StatsComponent stats = actor.Get<StatsComponent>();
        Track health = stats.GetTrack(world.Health);
        // Store permanent gains only. Condition owns the sources of temporary modifiers.
        static double? Change(Stat stat, double normal) => stat.BaseValue == normal ? null : stat.BaseValue;
        var kept = new ActorKept(pack, layout, health.Current == health.MaximumValue ? null : health.Current,
            Condition.Read(actor), Change(health.Maximum, BaseHealth(who)), Change(stats.GetStat(FullBreath), Tuning.Breath),
            Change(stats.GetStat(FullFocus), Tuning.Focus));
        return kept == Empty ? null : kept;
    }

    private static readonly ActorKept Empty = new();

    private EffectKind EffectNamed(string name)
    {
        if (name == Burning.Name) return Burning;
        if (name == Mending.Name) return Mending;
        if (name == Bleeding.Name) return Bleeding;
        if (name == Fortified.Name) return Fortified;
        world.Warn($"Unknown effect '{name}' is inactive.");
        return new EffectKind(name);
    }

    internal void Restore(ZonesState saved) => Zones.Restore(saved, ZoneNamed);

    private ZoneKind ZoneNamed(string name)
    {
        if (name == Scorch.Name) return Scorch;
        if (name == Refuge.Name) return Refuge;
        if (name == Flames.Name) return Flames;
        world.Warn($"Unknown zone '{name}' is inactive.");
        return new ZoneKind(name, new EffectKind(name), ZoneShape.Round(1, 1)) { Shunned = false };
    }

    internal double Amount(ActorId who, TrackId id, bool maximum = false)
    {
        using Visit visit = world.Roster.Visit(who);
        Track track = visit.Actor.Get<StatsComponent>().GetTrack(id);
        return maximum ? track.MaximumValue : track.Current;
    }

    internal bool NeedsBandage(ActorId who)
    {
        using Visit visit = world.Roster.Visit(who);
        Track health = visit.Actor.Get<StatsComponent>().GetTrack(world.Health);
        return health.Current < health.MaximumValue - .01 || visit.Actor.Get<Condition>().Find(Bleeding.Name) is not null;
    }

    internal bool NeedsHardtack(ActorId who)
    {
        using Visit visit = world.Roster.Visit(who);
        StatsComponent stats = visit.Actor.Get<StatsComponent>();
        Track health = stats.GetTrack(world.Health), breath = stats.GetTrack(Breath.Track);
        return health.Current < health.MaximumValue - .01 || breath.Current < breath.MaximumValue - .5;
    }

    internal bool SpendFocus(ActorId who, double cost)
    {
        if (!double.IsFinite(cost) || cost < 0) return false;
        using Visit visit = world.Roster.Visit(who);
        if (world.Ledger.FateOf(who) != Fate.Alive || visit.Actor.Get<StatsComponent>().GetTrack(Focus.Track).Current < cost)
            return false;
        Bodies.Change(who, Focus, -cost);
        return true;
    }

    // Health changes through Harm and specific effects. There is no free healing on travel.
    public double Mends(ActorId who, Actor actor) => 0;

    public double Rate(ActorId who, Actor actor, GaugeKind gauge, double at)
    {
        static bool Exerting(HandState hand) => hand.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike
            or DoingIs.Stagger or DoingIs.Keeping;
        if (world.Ledger.FateOf(who) != Fate.Alive) return 0;
        if (gauge == Focus) return Tuning.FocusPerSecond / pace;
        if (gauge != Breath) return 0;
        if (who == world.Player && world.Clock.Doing is null && playerSprinting)
            return 0;
        if (world.Clock.Doing is null && actor.TryGet(out Doing? doing)
            && (Exerting(doing.Of(Hands.Right)) || Exerting(doing.Of(Hands.Left)) || doing.Guard is { IsUp: true } guard && !guard.Fresh(world.Guarding)))
            return 0;
        return Tuning.BreathPerSecond / pace;
    }

    internal void Live(RustyWorlds.Time.Stretch stretch)
    {
        if (stretch.Doing is not null)
        {
            world.Roster.Pass(stretch.To);
            return;
        }
        foreach (ActorId who in world.Roster.Awake)
            if (world.Roster.TryGet(who, out Actor? actor)) Bodies.Live(who, actor, stretch.To);
        world.Roster.Lived(stretch.To);
    }

    // A missed handover changes who can send the next wagon. Visit wounded crew in due
    // order even without a local body. Only Bodies works out the injury and its result.
    private readonly Dictionary<ActorId, double> visits = [];
    private readonly List<ActorId> dueCrew = [];

    internal void CheckWhileAway(ActorId who, Actor actor)
    {
        visits.Remove(who);
        if (actor.Get<Condition>().Find(Bleeding.Name) is not { } wound
            || world.Ledger.FateIfKnown(who) != Fate.Alive
            || !ChaosPeople.CanHoldPost(world.Ledger.OriginOf(who))) return;
        // Bodies.Next currently only covers awake actors. Use the effect's own next beat.
        double at = wound.At(wound.Times);
        if (wound.Lasts is null || at <= wound.Begins + wound.Lasts)
            visits[who] = at;
    }

    internal double? NextVisit()
    {
        double? first = null;
        foreach (double at in visits.Values)
            if (first is null || at < first) first = at;
        return first;
    }

    internal void VisitCrew(double at)
    {
        // A visit can change the crew and schedule a following visit. Use actor id
        // to break ties at the same instant, just as Bodies does for awake actors.
        dueCrew.Clear();
        foreach (var (who, due) in visits)
            if (due <= at) dueCrew.Add(who);
        dueCrew.Sort(static (a, b) => a.Value.CompareTo(b.Value));
        foreach (ActorId id in dueCrew)
        {
            visits.Remove(id);
            if (world.Roster.PresenceOf(id) == Presence.Awake) continue;
            using Visit visit = world.Roster.Visit(id);
            if (visit.Here) CheckWhileAway(id, visit.Actor);
        }
    }

    internal ZoneCells CostsFor(string place) =>
        new(Zones, world.Roster, which: zone => world.Atlas.Together(zone.Place, place));

    // A signpost holds the player's old body in place until the destination is ready.
    internal const string Travelling = "travelling";
    public bool Spares(Zone zone, ActorId who) => who == world.Player && (world.Travel?.IsActive == true || world.Clock.Passage?.Doing == Travelling);

    public bool Avoids(Zone zone, ActorId who) => who != world.Player;
}

internal sealed record LivingTuning(
    double PlayerHealth, double ResidentHealth, double Breath, double BreathPerSecond,
    double Focus, double FocusPerSecond, double FocusDelaySeconds,
    double BandageHealth, double HardtackHealth, double HardtackBreath,
    double BurnPerSecond, double RecoveryPerSecond, float ZoneRadius, float ZoneHeight,
    float FireWarmth, float FireFlux, int BodiesToKeep, float WitnessMetres)
{
    internal static LivingTuning Read()
    {
        using Stream data = typeof(LivingTuning).Assembly.GetManifestResourceStream("living.json")!;
        return JsonSerializer.Deserialize(data, ChaosTuningJson.Default.LivingTuning)!;
    }
}
