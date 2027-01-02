using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Saving;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Chaos.World;

/// <summary>Reported when an iron bomb detonates so presentation can trigger fireball, smoke, and spark effects.</summary>
internal readonly record struct BombDetonation(
    Vector3 LocalPos,
    float BlastRadius,
    int RemovedVoxels,
    uint DominantMaterial,
    int ActorsHit,
    int CratesBroken);

/// <summary>
/// Chaos's <see cref="IBlastRules"/> bridge on top of Rusty Worlds' <see cref="Blasts"/>:
/// Worlds owns thrown ballistic flight (120 Hz fixed steps), wall/floor bounce, fuse countdown,
/// mind warnings, 3-ray cover-attenuated actor harm &amp; knockback, and mid-flight save/restore.
/// Chaos supplies dynamic loose-cargo bounce (<see cref="Bumps"/>), 12.5 cm voxel crater excavation,
/// loose crate shattering, range breakables, and explosion/fuse VFX.
/// </summary>
internal sealed class ThrownBombs(ChaosWorld world) : IBlastRules
{
    private const float SparkIntervalSeconds = 0.055f;

    private readonly Dictionary<uint, float> sparkTimers = [];
    private readonly List<uint> liveNumbers = [];
    private bool throwCancelled;

    internal Blasts Blasts { get; private set; } = null!;
    internal int ActiveCount => Blasts.Lit.Length;
    internal bool WindingUp => !throwCancelled
        && world.TryDoingOf(world.Player)?.Of(Hands.Right) is { Attack.Throws: not null, Is: DoingIs.Warning or DoingIs.Committed };
    internal BombDetonation? LastDetonation { get; private set; }
    internal Action<BombDetonation>? OnDetonated { get; set; }
    internal Action<Vector3, Vector3>? OnFuseSpark { get; set; }

    internal void Bind(Blasts blasts) => Blasts = blasts;

    internal void NoteThrowBegan() => throwCancelled = false;
    internal void CancelWindUp() => throwCancelled = true;

    /// <summary>
    /// Called by <see cref="ChaosWorld.LetsGo"/> at the exact release instant (<c>HandAction.Release</c>):
    /// debits 1 real <see cref="ChaosGoods.Bomb"/> from the player's pack and returns <c>true</c> to let Worlds launch it.
    /// </summary>
    internal bool ReleaseFromPack(ActorId who, Attack attack)
    {
        if (who != world.Player) return true;
        if (throwCancelled || world.Armory.Selected != "bomb")
        {
            throwCancelled = false;
            return false;
        }
        if (!world.ConsumePlayerItem(ChaosGoods.Bomb, 1))
            return false;
        world.SyncArmoryWithPack();
        return true;
    }

    internal LitState[]? Save()
    {
        LitState[] saved = Blasts.Save();
        return saved.Length == 0 ? null : saved;
    }

    internal void Restore(LitState[]? saved)
    {
        sparkTimers.Clear();
        throwCancelled = false;
        if (saved is null || saved.Length == 0)
        {
            Blasts.Restore([], ResolveCharge);
            return;
        }
        IReadOnlyList<string> dropped = Blasts.Restore(saved, ResolveCharge);
        if (dropped.Count > 0)
            world.Warn($"Dropped {dropped.Count} unknown lit charge(s) on load: {string.Join(", ", dropped)}.");
    }

    internal void StepSparks(float seconds)
    {
        if (seconds <= 0f) return;
        ReadOnlySpan<Lit> lit = Blasts.Lit;
        if (lit.Length == 0)
        {
            if (sparkTimers.Count > 0) sparkTimers.Clear();
            return;
        }

        liveNumbers.Clear();
        for (int i = 0; i < lit.Length; i++)
        {
            Lit one = lit[i];
            liveNumbers.Add(one.Number);
            float left = sparkTimers.TryGetValue(one.Number, out float cur) ? cur - seconds : 0f;
            if (left <= 0f)
            {
                left = SparkIntervalSeconds;
                Vector3 localPos = world.Roster.InScene(one.Place, one.At);
                bool isKeg = one.Thing is { } t && ChaosPowderKegs.IsKeg(t.Key);
                Vector3 fuseTip = isKeg
                    ? localPos + new Vector3(0.02f, 0.44f, 0f)
                    : localPos + Vector3.Transform(new Vector3(0.035f, 0.072f, -0.01f), one.Turn);
                OnFuseSpark?.Invoke(fuseTip, Vector3.Normalize(Vector3.UnitY + one.Going * 0.08f));
            }
            sparkTimers[one.Number] = left;
        }

        if (sparkTimers.Count > liveNumbers.Count)
        {
            foreach (uint key in sparkTimers.Keys.ToArray())
                if (!liveNumbers.Contains(key)) sparkTimers.Remove(key);
        }
    }

    internal void ReadVisualPoses(List<Transform> into)
    {
        ReadOnlySpan<Lit> lit = Blasts.Lit;
        for (int i = 0; i < lit.Length; i++)
        {
            Lit one = lit[i];
            // Lit powder kegs are drawn as 3.125 cm fine-voxel barrels by ChaosPowderKegs, not thrown hand bombs.
            if (one.Thing is { } thing && ChaosPowderKegs.IsKeg(thing.Key)) continue;
            Vector3 localPos = world.Roster.InScene(one.Place, one.At);
            into.Add(new Transform(localPos, one.Turn, Vector3.One));
        }
    }

    private Charge? ResolveCharge(string name)
    {
        if (name == ChaosSpells.Fireball)
            return world.Spells[ChaosSpells.Fireball].Attack(ChaosSpells.Fireball, firstPerson: false).Cast?.Bursts;
        return world.Weapons.TryGet(name, out WeaponSpec spec) ? spec.ToCharge() : null;
    }

    // IBlastRules

    public Bump? Bumps(in Lit thrown, Vector3 from, Vector3 to)
    {
        Vector3 step = to - from;
        float dist = step.Length();
        if (dist <= 1e-6f) return null;
        Vector3 dir = step / dist;
        DynamicsRayHit cargoHit = world.Cargo.Cast(from, dir, dist);
        if (!cargoHit.Hit) return null;
        Vector3 normal = cargoHit.Normal.LengthSquared() > 0.5f ? Vector3.Normalize(cargoHit.Normal) : -dir;
        world.Cargo.Strike(cargoHit, dir * 1.4f);
        return new Bump(cargoHit.Distance, normal);
    }

    public Blow? BlowOf(in Burst blast, ActorId met, float share, out string? why)
    {
        if (world.Ledger.FateOf(met) != Fate.Alive)
        {
            why = "already down";
            return null;
        }
        if (blast.Of.Name == ChaosSpells.Fireball && blast.By is ActorId caster)
        {
            if (world.Spells.Stopped(blast.Of))
            {
                why = "drill ended";
                return null;
            }
            return world.Spells.Hit(caster, blast.Of.Name, met, share * world.Spells.Power(blast), out why);
        }
        why = null;
        double maxDamage = world.Weapons.TryGet(blast.Of.Name, out WeaponSpec spec) && spec.Damage > 0 ? spec.Damage : 4.5;
        double dmg = maxDamage * share;
        if (met == world.Player) dmg *= 0.65; // Forgiving self-damage tuning while testing demolitions.
        if (dmg <= 0.05)
        {
            why = "too far";
            return null;
        }
        return new Blow(dmg, blast.Of.Name, blast.By);
    }

    public SetsOff? Reached(in Burst blast, in Breakable thing, float share)
    {
        if (blast.Of.Name == ChaosSpells.Fireball && (world.Spells.Stopped(blast.Of) ||
            blast.By == world.Mage.Who && ChaosPowderKegs.IsKeg(thing.Key))) return null;
        if (ChaosPowderKegs.IsKeg(thing.Key))
            return world.Kegs.OnBlastReached(thing, share);
        if (!LooseCargo.IsCase(thing.Key))
            world.Range.RecordBreakableHit(thing.Key, blast.Of.Name);
        return null;
    }

    public void WentOff(in Burst blast, ReadOnlySpan<BurstMet> met)
    {
        if (world.Spells.Stopped(blast.Of)) return;
        if (blast.Thing is { } gone && ChaosPowderKegs.IsKeg(gone.Key))
            world.Kegs.OnKegExploded(gone.Key);

        Vector3 localPos = world.Roster.InScene(blast.Place, blast.At);
        bool fireball = blast.Of.Name == ChaosSpells.Fireball;
        bool practice = fireball && blast.By == world.Mage.Who;
        WeaponSpec spec = world.Weapons.TryGet(blast.Of.Name, out WeaponSpec found)
            ? found
            : world.Weapons.Get(WeaponIds.BombThrow);
        float blastRadius = spec.BlastRadius > 0f ? spec.BlastRadius : 2.6f;
        float blastPower = spec.Power > 0f ? spec.Power : 4.6f;
        float impulse = spec.Impulse > 0f ? spec.Impulse : 32f;
        float maxDamage = spec.Damage > 0 ? (float)spec.Damage : 4.5f;

        bool heavyOrdnance = blast.Of.Name is WeaponIds.PowderKeg or WeaponIds.CannonShell;
        float breach = blastRadius, heat = heavyOrdnance ? 2_600_000f : 1_400_000f;
        float flameReach = MathF.Max(1.8f, blastRadius * (heavyOrdnance ? 1.05f : .78f));
        if (fireball)
        {
            Spell spell = world.Spells[ChaosSpells.Fireball];
            blastRadius = blast.Of.With.Reach;
            float strength = world.Spells.Power(blast);
            // Leave a rim of timber around the breach for the flame to catch.
            breach = practice ? blastRadius : blastRadius * spell.BreachShare;
            flameReach = blastRadius * spell.FlameReach;
            heat = spell.FlameJoules * strength;
            blastPower = spell.Power * strength;
            impulse = spell.Impulse * strength;
            maxDamage = (float)spell.Damage * strength;
        }

        int removed = 0;
        uint dominantSlot = (uint)ChaosTerrainMaterial.Soil;
        // A live caster can stand in a child place. Compare in valley coordinates,
        // leaving the local point for Engine effects and voxel edits.
        Vector3 valley = world.Roster.InPlace(ChaosMap.Valley, localPos);
        world.Dens.ApplyBlastDamage(valley, blastRadius + 1.0f, maxDamage, world.Clock.Now);
        bool altersGround = !practice || world.Range.IsNearRange(valley.X, valley.Z);
        if (altersGround && world.IsOnValley && world.LoadedGround.Country is { } country)
        {
            ChaosBlastResult crater = country.BlastAt(localPos, breach, blastPower, out dominantSlot,
                practice ? world.Mage.Cuts : null);
            removed = crater.RemovedVoxels;
            if (removed > 0)
            {
                world.OnAutosaveReason?.Invoke(ChaosSaves.Crater);
                world.Cargo.Scatter(
                    localPos + Vector3.UnitY * 0.25f,
                    Vector3.UnitY,
                    Vector3.UnitY * 14f,
                    ChaosVoxelPalette.ChipColor(dominantSlot),
                    Math.Min(10, removed));
            }

            if (!practice) country.FireSystem.Ignite(
                localPos + Vector3.UnitY * 0.35f, flameReach, heat,
                emberSeconds: heavyOrdnance ? 3.5f : 2.0f);
        }

        if (fireball) world.SpellView.Burst(blast);
        int cannonCubes = practice ? 0 : world.Cannons.Blast(localPos, blastRadius, blastPower, impulse);
        removed += cannonCubes;

        int cratesBroken = practice ? 0 : world.Cargo.Blast(localPos, blastRadius * 1.9f, impulse, maxDamage);

        int actorsHit = 0;
        for (int i = 0; i < met.Length; i++)
            if (met[i] is { Who: not null, Lost: > 0 }) actorsHit++;

        BombDetonation result = new(localPos, blastRadius, removed, dominantSlot, actorsHit, cratesBroken);
        LastDetonation = result;
        string ordnanceName = blast.Of.Name switch
        {
            ChaosSpells.Fireball => "Fireball",
            WeaponIds.PowderKeg => "Powder keg",
            WeaponIds.CannonShell => "Explosive shell",
            _ => "Iron bomb",
        };
        world.Blows.RecordBlast(world.Clock.Now, blast.Of.Name, ordnanceName, result);
        world.SetNotice($"{ordnanceName} detonated — blasted {removed} cubes"
            + (actorsHit > 0 ? $", {actorsHit} hit" : "")
            + (cratesBroken > 0 ? $", {cratesBroken} crates shattered" : "") + ".");
        OnDetonated?.Invoke(result);
    }
}
