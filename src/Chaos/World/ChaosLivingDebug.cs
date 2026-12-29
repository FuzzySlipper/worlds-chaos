using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Living;

namespace Chaos.World;

/// <summary>Inspect and exercise the same actor rules used by the country. No separate test stats.</summary>
internal sealed class ChaosLivingDebug(Func<ChaosWorld> current) : IDebugCommandModule
{
    internal DeveloperPage Page() => new("living", "Living", page =>
    {
        ChaosWorld world = current();
        page.Button("Visit firing range", "range.goto", "The close soldier is within the same 3 m circle as you.");
        Show(world.Player);
        if (Nearest(world) is ActorId who) Show(who);
        page.Under("Ground effects");
        page.Says("Circles affect everyone inside, including you. Scorch can kill townspeople permanently.");
        page.Button("Scorch at your feet", "living.zone scorch", "Orange · damages everyone standing here for six seconds.");
        page.Button("Recovery at your feet", "living.zone refuge", "Green · heals everyone standing here for six seconds.");
        page.Button("Clear trial circles", "living.zone clear");
        page.Button("Advance one second", "chaos.rest 1");

        void Show(ActorId id)
        {
            string name = world.Ledger.OriginOf(id).Name;
            page.Under(id == world.Player ? "You" : $"Nearest · {ChaosPeople.DisplayName(name)}");
            page.Says(Describe(world, id));
            if (world.Ledger.FateOf(id) != Fate.Alive) return;
            page.Button("Spend 80 focus", $"living.try {id.Value} focus");
            page.Button("Fortify health", $"living.try {id.Value} fortify", "Raise maximum health by four for 15 seconds.");
            page.Button("Start bleeding", $"living.try {id.Value} bleed", "Lose 0.25 health a second for six seconds.");
            page.Button("Stop bleeding", $"living.try {id.Value} cure");
        }
    });

    private static ActorId? Nearest(ChaosWorld world)
    {
        ActorId? nearest = null;
        if (world.Roster.PresenceOf(world.Player) != Presence.Awake) return null;
        float closest = float.PositiveInfinity;
        Vector3 from = world.PlayerSceneFeet;
        foreach (ActorId id in world.Roster.Awake)
        {
            if (id == world.Player) continue;
            float d = Vector3.DistanceSquared(from, world.Roster.StandingOf(id).Feet);
            if (d < closest) (nearest, closest) = (id, d);
        }
        return nearest;
    }

    private static string Describe(ChaosWorld world, ActorId who)
    {
        using var visit = world.Roster.Visit(who);
        var stats = visit.Actor.Get<StatsComponent>();
        List<Sign> signs = [];
        world.Bodies.List(who, signs);
        string Amount(TrackId id)
        {
            Track value = stats.GetTrack(id);
            return $"{value.Current:0.##}/{value.MaximumValue:0.##}";
        }
        string notes = string.Join(" · ", signs.Select(s => s.Left is double left ? $"{s.Name} {left:0.#}s" : s.Name));
        return $"{world.Ledger.FateOf(who)} · HP {Amount(world.Health)} · breath {Amount(world.Living.Breath.Track)} · focus {Amount(world.Living.Focus.Track)}" +
            (notes.Length == 0 ? "" : $" · {notes}");
    }

    [DebugCommand("living.status", Description = "Read player and nearest NPC health, breath, focus and conditions.")]
    public string Status()
    {
        ChaosWorld world = current();
        string player = $"Player {world.Player.Value} · {Describe(world, world.Player)}";
        return Nearest(world) is ActorId id
            ? $"{player} | {ChaosPeople.DisplayName(world.Ledger.OriginOf(id).Name)} {id.Value} · {Describe(world, id)}"
            : player;
    }

    [DebugCommand("living.try", Description = "Try an effect on a loaded actor by number or player. Use focus, fortify, bleed or cure.")]
    public string Try(string actor, string action)
    {
        ChaosWorld world = current();
        ActorId who = actor == "player" ? world.Player : ulong.TryParse(actor, out ulong n) ? new ActorId(n) : ActorId.Nobody;
        if (world.Roster.PresenceOf(who) != Presence.Awake) return "That actor has left.";
        if (world.Ledger.FateOf(who) == Fate.Dead) return "That person is dead.";
        if (world.Ledger.FateOf(who) != Fate.Alive) return "That actor is down.";
        switch (action)
        {
            case "focus":
                if (!world.Living.SpendFocus(who, 80)) return "Requires 80 focus.";
                break;
            case "fortify":
                world.Bodies.Give(who, world.Living.Fortified, 4, 15 * world.Clock.Pace, by: world.Player);
                break;
            case "bleed":
                world.Bodies.Give(who, world.Living.Bleeding, .25, 6 * world.Clock.Pace, by: world.Player);
                break;
            case "cure":
                world.Bodies.EndAll(who, e => e.Kind == world.Living.Bleeding, Ending.Cured);
                break;
            default: return "Use focus, fortify, bleed or cure.";
        }
        return Describe(world, who);
    }

    [DebugCommand("living.zone", Description = "Lay a six-second scorch or refuge, or clear the trial circles.")]
    public string Zone(string kind)
    {
        ChaosWorld w = current();
        if (kind == "clear")
        {
            foreach (var zone in w.Zones.All.ToArray())
                if (zone.Kind == w.Living.Scorch || zone.Kind == w.Living.Refuge) w.Zones.End(zone);
            return "Trial circles cleared.";
        }
        ZoneKind? type = kind switch { "scorch" => w.Living.Scorch, "refuge" => w.Living.Refuge, _ => null };
        if (type is null) return "Use scorch, refuge or clear.";
        var spot = w.PlayerSpot;
        w.Zones.Lay(type, spot.Place, spot.Feet, 6 * w.Clock.Pace, by: w.Player);
        w.Zones.Step();
        return Status();
    }

    internal static void Draw(ChaosWorld world, BoxWorld boxes, ref ulong id)
    {
        foreach (var zone in world.Zones.All)
        {
            if (zone.Kind != world.Living.Scorch && zone.Kind != world.Living.Refuge) continue;
            if (!world.Atlas.Together(zone.Place, world.PlayerSpot.Place)) continue;
            Vector3 centre = world.Roster.InScene(zone.Place, zone.At);
            Color color = zone.Kind == world.Living.Scorch ? new(1, .22f, .06f, 1) : new(.12f, .84f, .42f, 1);
            for (int i = 0; i < 32; i++)
            {
                float angle = i * MathF.Tau / 32;
                Vector3 at = centre + zone.Kind.Shape.Radius * new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle));
                boxes.Draw(id++, new Box(at + Vector3.UnitY * .06f, new(.32f, .06f, .06f), color), -angle);
            }
        }
    }
}
