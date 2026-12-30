using System.Numerics;
using Chaos.World;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Walking;
using static Chaos.World.ChaosSpells;

namespace Chaos.Range;

/// <summary>The range opponent chooses actions. Strikes is the only clock for a cast.</summary>
internal sealed class RangeMage
{
    private readonly ChaosWorld world;
    private readonly List<(int X, int Y, int Z)> cuts;
    private readonly Random dice;
    private float wait;
    private float safe;
    private bool wasBusy;
    private bool answered;
    private string? next;
    internal ActorId Who { get; }
    internal bool Active { get; private set; }
    internal string? Only { get; private set; }
    internal bool Walking { get; private set; }
    internal MageTuning Tuning => world.Spells.Book.Mage;

    internal RangeMage(ChaosWorld world, (int X, int Y, int Z)[]? saved)
    {
        this.world = world;
        // Successive drills vary without consuming the world's other random streams.
        dice = new(unchecked((int)world.Land.Seed));
        cuts = saved is null ? [] : [.. saved];
        Who = world.Ledger.Know(ActorOrigin.Named("range-soldier-mage"));
        // The range is a drill, like the sabre duel. A restored save has no
        // active AI and must not wake the opponent at his old mark.
        if (world.Ledger.WhereaboutsOf(Who) is not null) world.Roster.Send(Who, null);
    }

    internal (int X, int Y, int Z)[]? SaveCuts() => cuts.Count == 0 ? null : cuts.ToArray();
    internal List<(int X, int Y, int Z)> Cuts => cuts;

    internal void Repair()
    {
        if (cuts.Count == 0 || world.LoadedGround.Country is not { } country) return;
        cuts.RemoveAll(c => !world.Land.IsVoxelCleared(c.X, c.Y, c.Z));
        country.ClearExternalEdits(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cuts));
        cuts.Clear();
        world.NotifyVoxelsEdited();
        world.SetOnTop(country, includePlayer: true);
    }

    internal void Choose(string? spell)
    {
        Only = spell;
        next = null;
    }

    internal void Start()
    {
        Stop();
        world.Range.SetDuelActive(false, world);
        world.TryDoingOf(world.Range.CloseSoldier)?.Stops();
        world.Range.ResetTargetsAndSoldiers(world.Harm);
        world.ResetDuelState(world.Player);
        world.Harm.Heal(world.Player, world.PlayerMaxHealth, "mage-start");
        world.Harm.Heal(Who, Tuning.Health, "mage-start");
        world.Bodies.Change(Who, world.Living.Focus, world.Living.Tuning.Focus);

        var range = world.Range;
        Vector3 at = range.GroundAt(range.FiringPoint.X + Tuning.Distance, range.FiringPoint.Z);
        world.Roster.Send(Who, Whereabouts.At(new Spot(ChaosMap.Valley, at, -MathF.PI / 2)));
        world.Roster.Step(world.Clock.Now);
        Active = true;
        wasBusy = answered = Walking = false;
        wait = .6f;
        safe = 0;
        next = null;
        world.Strikes.IsAfter(Who, world.Player);
    }

    internal void Stop()
    {
        if (!Active) return;
        Active = Walking = false;
        world.Spells.Disarm(Who);
        world.TryDoingOf(Who)?.Stops();
        world.Strikes.FightIsOver(world.Player);
        world.Roster.Leave(Who);
        world.Roster.Send(Who, null);
    }

    internal void CheckPlace()
    {
        if (!Active) return;
        if (!world.IsOnValley || world.Roster.PresenceOf(world.Player) != Presence.Awake) { Stop(); return; }
        Vector3 here = world.Roster.InPlace(ChaosMap.Valley, world.PlayerSceneFeet);
        if (!world.Range.IsNearRange(here.X, here.Z)) Stop();
    }

    internal void Step(float seconds)
    {
        if (!Active || seconds <= 0) return;
        CheckPlace();
        if (!Active || world.Roster.PresenceOf(Who) != Presence.Awake) return;
        Walking = false;
        Standing he = world.Roster.StandingOf(Who), you = world.Roster.StandingOf(world.Player);
        Doing doing = world.DoingOf(Who);
        if (he.Fate != Fate.Alive || you.Fate != Fate.Alive) return;

        MageTuning t = Tuning;
        bool free = doing.Is == DoingIs.Free;
        if (free && wasBusy)
            wait = t.Wait + dice.NextSingle() * t.ExtraWait;
        wasBusy = !free;
        Vector3 delta = (you.Feet - he.Feet) with { Y = 0 };
        float distance = delta.Length();
        if (distance < .01f) return;
        float want = Facing.Yaw(delta);
        TurnValues turns = new(t.TurnCasting, 1, t.TurnBetween, .15f);
        (float yaw, float off) = doing.IsUnderWay
            ? doing.Lunging.InWarning(he.Yaw, want, turns, seconds)
            : doing.Lunging.Between(he.Yaw, want, turns, seconds);
        if (doing.Is == DoingIs.Keeping && doing.Attack?.Name == Beam)
            foreach (ref readonly KeptUp beam in world.Strikes.KeptUp)
                if (beam.By == Who) yaw = Facing.Yaw(beam.Way, he.Yaw);

        var feet = he.Feet;
        if (free || doing.IsUnderWay || doing.Is == DoingIs.Keeping)
        {
            float left = distance - t.Distance;
            float speed = free || doing.MayRun ? t.Speed : t.Speed * .35f;
            if (MathF.Abs(left) > .25f && distance < 32)
            {
                Vector3 step = delta / distance * Math.Clamp(left, -speed * seconds, speed * seconds);
                if (world.Zones.MayStep(he.Walker, feet + step))
                    feet = world.MoveActorStoppingAtWalls(Who, feet, step);
            }
            Walking = Vector3.DistanceSquared(he.Feet, feet) > 1e-8f;
            world.Roster.Walk(Who, feet, yaw);
        }

        bool incoming = Threatened(you, delta);
        safe = incoming || (doing.IsUnderWay && doing.Attack?.Name == Shield) ? 0 : safe + seconds;
        if (!incoming) answered = false;
        if (doing is { Is: DoingIs.Keeping, Attack.Name: Shield })
        {
            if (safe >= t.ShieldLinger) world.Strikes.LetsGo(Who);
            return;
        }
        if (!free) return;
        wait = MathF.Max(0, wait - seconds);
        if (MathF.Abs(off) > .6f || world.Walk.Barriers.Stops(Reaching.Look, he.Middle, you.Middle)) return;

        if (Only is null && incoming && !answered)
        {
            answered = true;
            if (dice.NextSingle() < t.ShieldChance && Cast(Shield)) return;
        }
        if (wait > 0 || distance > t.Distance + .5f) return;
        next ??= Only ?? Pick(t);
        if (Cast(next)) next = null;
    }

    private bool Threatened(Standing player, Vector3 toPlayer)
    {
        Doing doing = world.DoingOf(world.Player);
        static bool Threat(HandState hand) =>
            hand.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Keeping &&
            hand.Attack is { } attack && (attack.Cast?.Harms == true || attack.Speed > 0);
        return (Threat(doing.Of(Hands.Right)) || Threat(doing.Of(Hands.Left)))
            && Vector3.Dot(Facing.Forward(player.Yaw), -toPlayer) > .85f * toPlayer.Length();
    }

    private bool Cast(string name)
    {
        if (!world.Spells.Begin(Who, name, target: world.Player)) return false;
        if (name == Shield) safe = 0;
        wasBusy = true;
        return true;
    }

    private string Pick(MageTuning t)
    {
        float roll = dice.NextSingle();
        return roll < t.FireballChance ? Fireball : roll < t.FireballChance + t.BeamChance ? Beam : Bolt;
    }
}
