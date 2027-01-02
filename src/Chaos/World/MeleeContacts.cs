using System.Numerics;
using Chaos.Range;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Chaos.World;

internal readonly record struct MeleeContact(
    string Deed, Vector3 Point, Vector3 Normal, Vector3 Impulse, int Removed, bool Loose);

/// <summary>One centre-ray contact per accepted country swing. Worlds owns
/// contact time, interruption, actors and boards. The viewmodel is optional.</summary>
internal sealed class MeleeContacts(ChaosWorld world)
{
    private Attack? swing;
    private Vector3 eyes, aim;
    private SpatialHit wall;
    private DynamicsRayHit body;
    private bool solid, sampled, reached, delivered;

    internal MeleeContact? Last { get; private set; }
    internal Action<MeleeContact>? OnContact { get; set; }

    internal void Aim(Vector3 eye, Vector3 direction)
    {
        eyes = eye;
        aim = direction.LengthSquared() > 1e-8f ? Vector3.Normalize(direction) : Vector3.Zero;
    }

    internal void Rebase(Vector3 delta) => eyes += delta;

    internal void Begin(Attack attack)
    {
        swing = attack.Speed == 0 && !WeaponIds.IsBomb(attack.Name) ? attack : null;
        solid = sampled = reached = delivered = false;
        Last = null;
    }

    // Do the query before Strikes visits actors and boards. Do not edit
    // terrain until the strike actually lands, even on a long step.
    internal void Prepare(float seconds, Vector3 origin)
    {
        if (swing is null || delivered) return;
        var doing = world.TryDoingOf(world.Player)?.Of(swing.Hands);
        if (doing?.Attack != swing || !world.IsOnValley)
        {
            swing = null;
            return;
        }
        if (sampled || aim == Vector3.Zero || doing.Value.Into + seconds < swing.WindUp - .00001f) return;

        sampled = true;
        float distance = world.Walk.Barriers.Clear(swing.As, eyes, eyes + aim * swing.Reach, out wall);
        if (distance > 0) body = world.Cargo.Cast(eyes, aim, distance);
        else body = default;
        if (!wall.Present && !body.Hit) return;
        if (body.Hit) distance = body.Distance;

        // Use Worlds' read-only line query for a person or board in front
        // of this surface. It creates no projectile and applies no damage.
        Shot line = new(world.Player, swing with { Girth = 0 }, ChaosMap.Valley, eyes + origin, aim, 0);
        var first = world.Strikes.Meets(line, swing.Reach);
        // The melee query above already tested the actual rotated bodies.
        solid = first is not { } other || other.After > distance ||
            other.Who is null && (other.Thing is null || LooseCargo.IsCase(other.Thing.Value.Key));
    }

    // Once a surface stops the swing, its remaining contact window may
    // not also hurt an actor or strike a board behind the opening.
    internal bool Stops(Attack attack)
    {
        if (!solid || attack != swing) return false;
        reached = true;
        return true;
    }

    internal bool MetSurface(in News news)
    {
        if (news.Kind != NewsKind.Missed || !solid || swing is null) return false;
        var doing = world.TryDoingOf(world.Player)?.Of(swing.Hands);
        if (doing?.Attack != swing || doing.Value.Into < swing.WindUp) return false;
        reached = true;
        return true;
    }

    internal void Finish()
    {
        if (!sampled || delivered || swing is null) return;
        var doing = world.TryDoingOf(world.Player)?.Of(swing.Hands);
        if (!reached && (doing?.Attack != swing || doing.Value.Into < swing.WindUp))
        {
            // Worlds can split the step around another combatant's lunge.
            sampled = solid = false;
            return;
        }
        delivered = true;
        if (world.IsOnValley && aim != Vector3.Zero)
        {
            (long ox, long oz) = world.CurrentOrigin;
            Vector3 worldEye = new(eyes.X + ox, eyes.Y, eyes.Z + oz);
            double meleeDamage = world.Weapons.TryGet(swing.Name, out WeaponSpec wSpec) && wSpec.Damage > 0 ? wSpec.Damage : 2.0;
            world.Dens.TryHitByRay(worldEye, aim, swing.Reach + 0.5f, meleeDamage, world.Clock.Now, out _, out _);
        }
        if (!solid) return;

        MeleeStroke stroke = MeleeStroke.For(swing.Name);
        if (world.Weapons.TryGet(swing.Name, out WeaponSpec spec))
        {
            if (spec.BlastRadius > 0f) stroke = stroke with { SmashRadius = spec.BlastRadius };
            if (spec.Power > 0f) stroke = stroke with { Power = spec.Power };
        }
        Vector3 impulse = stroke.InScene(aim) * stroke.Impulse;
        MeleeContact contact;
        if (body.Hit)
        {
            impulse = world.Cargo.Strike(body, impulse, stroke.CrateDamage);
            contact = new(swing.Name, body.Point, body.Normal, impulse, 0, true);
        }
        else
        {
            int removed = 0;
            if (wall.Kind == SpatialHitKind.Voxel && world.LoadedGround.Country is { } country)
            {
                removed = stroke.SmashRadius > 0f
                    ? country.Smash(wall, impulse, stroke.Power, stroke.SmashRadius, out uint slot)
                    : country.Cut(wall, impulse, stroke.Power, out slot);
                if (removed > 0)
                    world.Cargo.Scatter(wall.Point, wall.Normal, impulse, ChaosVoxelPalette.ChipColor(slot), removed);
            }
            else if (world.Kegs.Owns(wall))
            {
                bool smash = swing.Name is WeaponIds.Sledgehammer or WeaponIds.SledgehammerSweep or WeaponIds.Pickaxe;
                if (smash) world.Kegs.DetonateByHit(wall, world.Player);
                else world.Kegs.LightByHit(wall, world.Player, fuseSeconds: 1.2f);
            }
            else if (world.Cannons.Owns(wall))
            {
                removed = world.Cannons.Strike(wall, aim, stroke.Power, stroke.SmashRadius, impulse, out _);
            }
            else if (world.LoadedGround.Country?.OwnsTown(wall) is { } town)
            {
                removed = town.Strike(wall, stroke.Power, stroke.SmashRadius, out uint slot);
                if (removed > 0)
                {
                    world.Cargo.Scatter(wall.Point, wall.Normal, impulse, ChaosVoxelPalette.ChipColor(slot), removed);
                    world.LoadedGround.InvalidateCubeWalkGrid(synchronous: false);
                    world.Porte.InvalidateGrid(deferred: true);
                    world.OnAutosaveReason?.Invoke(Saving.ChaosSaves.Impact);
                }
            }
            contact = new(swing.Name, wall.Point, wall.Normal, impulse, removed, false);
        }
        Last = contact;
        world.Blows.RecordContact(world.Clock.Now, contact);
        OnContact?.Invoke(contact);
    }
}
