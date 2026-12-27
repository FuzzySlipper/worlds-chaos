using System.Numerics;
using Chaos.Saving;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace Chaos.World;

/// <summary>
/// Residents of Redgate, the Watchhouse, and Northbank: their stable identities, posts, patrol routes,
/// dialogue lines, and box-figure rendering.
/// </summary>
internal sealed class ChaosPeople : IPostRules
{
    internal const string RedgateWatchPost = "redgate.watch";

    internal static readonly BodySize PersonSize = new(.3f, 1.8f);
    internal static readonly Verb SpeakVerb = new("speak", "Speaks with them.");

    internal static readonly ActorOrigin
        MercerOrigin = ActorOrigin.Seeded(ChaosMap.Redgate, "mercer"),
        MarenOrigin = ActorOrigin.Seeded(ChaosMap.Granary, "maren"),
        HaleOrigin = ActorOrigin.Seeded(ChaosMap.Watchhouse, "hale"),
        BramOrigin = ActorOrigin.Seeded(ChaosMap.Northbank, "bram");

    internal static readonly Placing[] RedgateLiving =
    [
        new(MercerOrigin, new(ChaosMap.Redgate, new(-12, 0, 5.5f), MathF.PI / 2), ChaosMap.Redgate),
        new(MarenOrigin, new(ChaosMap.Granary, new(10.5f, 0, -4), -MathF.PI / 2), ChaosMap.Granary),
    ];

    internal static readonly Placing[] WatchhouseLiving =
    [
        new(HaleOrigin, new(ChaosMap.Watchhouse, ChaosMap.WatchhouseOffset + new Vector3(4.2f, 0, 4.2f), 0), ChaosMap.Watchhouse),
    ];

    internal static readonly Placing[] NorthbankLiving =
    [
        new(BramOrigin, new(ChaosMap.Northbank, new(-3, 0, 2), MathF.PI), ChaosMap.Northbank),
    ];

    private static readonly Color
        CrownBlue = new(.20f, .28f, .48f, 1),
        GuildGreen = new(.22f, .42f, .28f, 1),
        WatchSlate = new(.28f, .31f, .36f, 1),
        MillerOchre = new(.68f, .54f, .32f, 1),
        Skin = new(.82f, .65f, .50f, 1),
        Brass = new(.78f, .64f, .26f, 1);

    private readonly Roster roster;
    private readonly ChaosGround ground;
    private readonly Patrol[] patrols;

    internal ChaosPeople(Ledger ledger, Roster roster, ChaosGround ground, ActorId player)
    {
        (this.roster, this.ground, Player) = (roster, ground, player);
        Mercer = ledger.Know(MercerOrigin);
        Maren = ledger.Know(MarenOrigin);
        Hale = ledger.Know(HaleOrigin);
        Bram = ledger.Know(BramOrigin);
        Posts = new Posts(ledger, this);
        Posts.Found(RedgateWatchPost, MercerOrigin);

        patrols =
        [
            new(Mercer,
                [new(ChaosMap.Redgate, new(2.5f, 0, 5.5f)), new(ChaosMap.Redgate, new(-2, 0, 7.5f)), new(ChaosMap.Redgate, new(-13, 0, 5.5f))],
                speed: 2.1f),
            new(Bram,
                [new(ChaosMap.Northbank, new(3.5f, 0, -2)), new(ChaosMap.Northbank, new(-5, 0, -8)), new(ChaosMap.Northbank, new(-4, 0, 3))],
                speed: 1.9f),
        ];
    }

    internal ActorId Player { get; }
    internal ActorId Mercer { get; }
    internal ActorId Maren { get; }
    internal ActorId Hale { get; }
    internal ActorId Bram { get; }
    internal Posts Posts { get; }

    internal static Placing[] LivingFor(Part part) =>
        part == ChaosMap.RedgatePart ? RedgateLiving
        : part == ChaosMap.WatchhousePart ? WatchhouseLiving
        : NorthbankLiving;

    internal static string DisplayName(string originName) => originName switch
    {
        "mercer" => "Captain Mercer",
        "maren" => "Maren",
        "hale" => "Corporal Hale",
        "bram" => "Factor Bram",
        "carter" => "Tomas the Carter",
        "escort-1" => "Guild Escort",
        _ => originName,
    };

    internal static string SideOf(string originName) => originName switch
    {
        "player" => "traveller",
        "bram" or "carter" or "escort-1" => "guild",
        _ => "crown",
    };

    internal string SpeakLine(string originName, int days, double secondsOfDay, ulong granaryGrain, ulong wagonGrain, bool convoyArrived)
    {
        string watch = secondsOfDay switch { < 6 * 3600 or >= 20 * 3600 => "night watch", < 12 * 3600 => "morning", < 18 * 3600 => "afternoon", _ => "evening" };
        return originName switch
        {
            "mercer" => $"Captain Mercer: \"Quiet {watch} at the west gate (day {days}). Keep clear of the wall if the garrison drills.\"",
            "maren" => granaryGrain > 0
                ? $"Maren: \"We have {granaryGrain} sacks of grain dry and stacked in the granary now.\""
                : $"Maren: \"The granary bin is empty. Northbank's grain convoy is still on the road.\"",
            "hale" => $"Corporal Hale: \"Dispatches from the valley go on the desk. Captain Mercer holds the outer gate.\"",
            "bram" => convoyArrived
                ? $"Factor Bram: \"Our grain convoy reached Redgate. Northbank wharf is open under Guild charter.\""
                : $"Factor Bram: \"Our wagon left with {wagonGrain} sacks for Redgate. Keep the valley road clear.\"",
            "carter" => $"Tomas the Carter: \"Hauling {wagonGrain} sacks of Northbank grain to Redgate Granary. Mind the wheels.\"",
            "escort-1" => $"Guild Escort: \"Hired to see this wagon safely through Redgate's West Gate.\"",
            _ => $"{DisplayName(originName)} nods.",
        };
    }

    /// <summary>Advances patrolling residents on their derived walk grids.</summary>
    internal void Step(float seconds, Vector3 playerFeet, ulong step)
    {
        foreach (Patrol patrol in patrols)
        {
            if (roster.PresenceOf(patrol.Who) != Presence.Awake) continue;
            Walker walker = roster.WalkerOf(patrol.Who);

            // Pause and face the player when they come within conversation range.
            Vector3 toPlayer = playerFeet - walker.Feet;
            toPlayer.Y = 0;
            if (toPlayer.LengthSquared() < 2.6f * 2.6f)
            {
                if (toPlayer.LengthSquared() > .001f) roster.Walk(patrol.Who, walker.Feet, Facing.Yaw(toPlayer));
                continue;
            }

            Spot target = patrol.Waypoints[patrol.Index];
            Vector3 goal = roster.InScene(target.Place, target.Feet);
            if (Vector3.Distance(walker.Feet, goal) <= .6f)
            {
                patrol.Wait += seconds;
                if (patrol.Wait >= 1.5f)
                {
                    patrol.Wait = 0;
                    patrol.Index = (patrol.Index + 1) % patrol.Waypoints.Length;
                }
                continue;
            }

            if (ground.Under(roster.Where(patrol.Who)!.Value) is not ChaosGround.Piece piece) continue;
            WalkStep next = piece.Ways.Step(walker, new WalkRequest(goal, patrol.Speed * seconds, seconds, piece.Grids, 8192, step));
            if (next.Kind is not (WalkKind.Straight or WalkKind.Stay)) roster.Walk(patrol.Who, next.Feet, next.Yaw);
        }
    }

    /// <summary>Draws every resident currently awake in the scene as a readable figure.</summary>
    internal void Draw(BoxWorld boxes, ref ulong id)
    {
        ulong next = id;
        DrawPerson(Mercer, CrownBlue, Brass);
        DrawPerson(Maren, MillerOchre, MillerOchre);
        DrawPerson(Hale, WatchSlate, Brass);
        DrawPerson(Bram, GuildGreen, GuildGreen);
        id = next;

        void DrawPerson(ActorId who, Color coat, Color trim)
        {
            if (roster.PresenceOf(who) == Presence.Away) return;
            Standing s = roster.StandingOf(who);
            Vector3 forward = Facing.Forward(s.Yaw);
            // Torso / coat.
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, .72f, 0), new(.50f, 1.44f, .34f), coat), s.Yaw);
            // Head + face facing forward.
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.58f, 0), new(.28f, .30f, .28f), Skin), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.75f, 0), new(.34f, .10f, .34f), trim), s.Yaw);
            boxes.Draw(next++, new Box(s.Feet + new Vector3(0, 1.58f, 0) + forward * .15f, new(.16f, .08f, .04f), WatchSlate), s.Yaw);
        }
    }

    public ActorOrigin? StandIn(string post, ActorId missing) => post == RedgateWatchPost ? HaleOrigin : null;

    internal IReadOnlyList<PatrolState> ReadPatrols(Ledger ledger) =>
        [.. patrols.Select(p => new PatrolState(ledger.OriginOf(p.Who).Name, p.Index, p.Wait, roster.Where(p.Who)))];

    internal void RestorePatrols(Ledger ledger, IReadOnlyList<PatrolState>? saved)
    {
        if (saved is null) return;
        foreach (PatrolState entry in saved)
        {
            foreach (Patrol patrol in patrols)
            {
                if (ledger.OriginOf(patrol.Who).Name != entry.OriginName) continue;
                patrol.Index = Math.Clamp(entry.Index, 0, patrol.Waypoints.Length - 1);
                patrol.Wait = Math.Max(0, entry.Wait);
                patrol.RestoredAt = entry.At;
                break;
            }
        }
    }

    /// <summary>Places alive, awake patrolling residents back onto their saved spot after the initial roster step.</summary>
    internal void ApplyRestoredPatrolSpots()
    {
        foreach (Patrol patrol in patrols)
        {
            if (patrol.RestoredAt is not Spot at) continue;
            patrol.RestoredAt = null;
            if (roster.PresenceOf(patrol.Who) != Presence.Awake) continue;
            if (roster.StandingOf(patrol.Who).Fate != Fate.Alive) continue;
            roster.Walk(patrol.Who, roster.InScene(at.Place, at.Feet), at.Yaw);
        }
    }

    private sealed class Patrol(ActorId who, Spot[] waypoints, float speed)
    {
        internal ActorId Who => who;
        internal Spot[] Waypoints => waypoints;
        internal float Speed => speed;
        internal int Index { get; set; }
        internal float Wait { get; set; }
        internal Spot? RestoredAt { get; set; }
    }
}
