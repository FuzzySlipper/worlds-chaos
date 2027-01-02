using System.Numerics;
using Chaos.Land;
using Chaos.Range;
using Chaos.Voxels;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Chaos.World;

internal readonly record struct BallHit(Vector3 At, Vector3 Normal, Vector3 Way, ShotMaterial Material,
    Color Color, float Force, float ExitDistance, int Removed, bool Split = false);

/// <summary>Chaos decides what a contact does. Strikes alone advances each
/// shot and charges the passage through cover against its time and reach.</summary>
internal sealed class PowderShots(ChaosWorld world, IVoxelService voxels)
{
    private readonly ShotDamage damage = new(voxels);
    internal Action<BallHit>? OnHit { get; set; }
    internal Action<Vector3, Vector3, float>? OnFlight { get; set; }
    internal BallHit? LastHit { get; private set; }
    internal ShotEnd? LastEnd { get; private set; }
    internal int Hits { get; private set; }
    internal int Removed { get; private set; }
    internal float SmokeScale { get; set; } = 1;
    internal bool ShowStreak { get; set; } = true;

    internal void Begin()
    {
        LastHit = null;
        LastEnd = null;
        Hits = Removed = 0;
    }

    internal GoesOn? Through(in ShotEnd met)
    {
        var shot = met.Shot;
        if (shot.By != world.Player || !world.Weapons.TryGet(shot.Attack.Name, out var gun)) return null;
        var country = world.LoadedGround.Country;
        bool valley = country is not null && world.Atlas.Together(shot.Place, ChaosMap.Valley);
        Vector3 point = world.Roster.InScene(shot.Place, shot.At);
        var way = shot.Way;
        float force = shot.Attack.Force;
        float power = gun.Penetration * force;
        float reach = shot.Attack.Reach - shot.Gone;
        Vector3 push = way * (gun.Impulse * force);

        if (valley && world.Dens.Households.Count > 0)
        {
            Vector3 shotWorld = world.Atlas.In(ChaosMap.Valley, new Spot(shot.Place, shot.At)).Feet;
            Vector3 startWorld = shotWorld - way * MathF.Max(0.5f, shot.Gone);
            world.Dens.TryHitByRay(startWorld, way, MathF.Max(1.0f, shot.Gone + 0.5f), Math.Max(1.5, gun.Damage * force), world.Clock.Now, out _, out _);
        }

        if (met.Thing is { } box)
        {
            if (ChaosPowderKegs.IsKeg(box.Key))
            {
                Contact(new(point, -way, way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537), force, 0, 0, true));
                world.Kegs.DetonateNow(box.Key, shot.By);
                return null;
            }
            bool cargo = LooseCargo.IsCase(box.Key);
            bool split = cargo && world.Cargo.Shoot(box.Key, point, push, (float)gun.Damage * force);
            // A hollow case costs two thin boards. Range scoring boards
            // count a hit and absorb it, preserving the range's scoring.
            float depth = cargo ? ExitBox(box, point, way) : 0;
            float left = power - 2;
            bool through = cargo && depth > 0 && left > .01f && depth < reach;
            BallHit hit = new(point, -way, way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537),
                force, through ? depth : 0, 0, split);
            Contact(hit);
            if (cargo)
            {
                world.Blows.RecordCase(world.Clock.Now, gun.Id, hit);
                world.OnAutosaveReason?.Invoke(Saving.ChaosSaves.Impact);
            }
            return through ? new GoesOn(depth, left / gun.Penetration) : null;
        }

        if (met.Wall is not SpatialHit wall) return null;
        Vector3 normal = wall.Normal.LengthSquared() > .5f ? wall.Normal : -way;
        if (valley && wall.Kind == SpatialHitKind.Voxel)
        {
            var cut = damage.Drill(country!, wall, way, power, reach);
            Color tint = ChaosVoxelPalette.ChipColor(cut.Slot);
            Contact(new(wall.Point, normal, way, cut.Material, tint, force, cut.ExitDistance, cut.Removed));
            if (cut.Removed > 0)
            {
                world.Cargo.Scatter(wall.Point, normal, push, tint, cut.Removed);
                world.Blows.RecordBreach(world.Clock.Now, gun.Id, cut);
            }
            return cut.Remaining > 0 ? new GoesOn(cut.ExitDistance, cut.Remaining / gun.Penetration) : null;
        }

        if (valley && world.Kegs.Owns(wall))
        {
            Contact(new(wall.Point, normal, way, ShotMaterial.Wood, ChaosVoxelPalette.Opaque(0xA76537), force, 0, 0, true));
            world.Kegs.DetonateByHit(wall, shot.By);
            return null;
        }

        if (valley && world.Cannons.Owns(wall))
        {
            int count = world.Cannons.Strike(wall, way, power, 0f, push, out uint slot);
            var tint = ChaosVoxelPalette.ChipColor(slot);
            Contact(new(wall.Point, normal, way, ShotDamage.Material(slot), tint, force, 0, count));
            if (count > 0)
                world.Blows.RecordBreach(world.Clock.Now, gun.Id, new(slot, ShotDamage.Material(slot), count, 0, 0));
            return null;
        }

        if (valley && country!.OwnsTown(wall) is { } hitTown)
        {
            Breach cut = hitTown.Drill(damage, wall, way, power, reach);
            var tint = ChaosVoxelPalette.ChipColor(cut.Slot);
            Contact(new(wall.Point, normal, way, cut.Material, tint, force, cut.ExitDistance, cut.Removed));
            if (cut.Removed > 0)
            {
                world.Cargo.Scatter(wall.Point, normal, push, tint, cut.Removed);
                world.Blows.RecordBreach(world.Clock.Now, gun.Id, cut);
                world.LoadedGround.InvalidateCubeWalkGrid(synchronous: false);
                world.Porte.InvalidateGrid(deferred: true);
                world.OnAutosaveReason?.Invoke(Saving.ChaosSaves.Impact);
            }
            return cut.Remaining > 0 ? new GoesOn(cut.ExitDistance, cut.Remaining / gun.Penetration) : null;
        }

        // A gate, wagon or indoor solid is not part of the terrain grid.
        bool wood = wall.Kind == SpatialHitKind.Entity;
        Contact(new(wall.Point, normal, way, wood ? ShotMaterial.Wood : ShotMaterial.Masonry,
            ChaosVoxelPalette.Opaque(wood ? 0x9D6333u : 0x867F79u), force, 0, 0));
        return null;
    }

    private static float ExitBox(Breakable box, Vector3 point, Vector3 way)
    {
        float distance = float.PositiveInfinity;
        for (int axis = 0; axis < 3; axis++)
        {
            float velocity = way[axis];
            if (MathF.Abs(velocity) < 1e-6f) continue;
            float far = velocity > 0 ? box.Max[axis] : box.Min[axis];
            distance = Math.Min(distance, (far - point[axis]) / velocity);
        }
        return distance;
    }

    private void Contact(in BallHit hit)
    {
        Hits++;
        Removed += hit.Removed;
        LastHit = hit;
        OnHit?.Invoke(hit);
    }

    internal void End(in ShotEnd end)
    {
        LastEnd = end;
        Trace(end.Shot);
    }

    private void Trace(in Shot shot)
    {
        if (ShowStreak && shot.Attack.Cast is null && shot.Gone > 0 && shot.By == world.Player)
            OnFlight?.Invoke(world.Roster.InScene(shot.Place, shot.At), shot.Way, shot.Gone);
    }

    internal void Finish()
    {
        if (world.LoadedGround.Country is { } country && damage.Apply(country))
        {
            world.NotifyVoxelsEdited();
            world.OnAutosaveReason?.Invoke(Saving.ChaosSaves.Impact);
        }
        foreach (ref readonly var shot in world.Strikes.Shots) Trace(shot);
    }
}
