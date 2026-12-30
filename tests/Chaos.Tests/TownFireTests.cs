using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class TownFireTests
{
    [Fact]
    public void A_cast_opens_the_customs_door_and_exposes_the_surrounding_house_to_the_same_fire()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("customs-door");
            var country = game.Country;
            var town = country.ValleyTown;
            var house = Assert.Single(town.Blueprint!.Houses, h => h.Id.EndsWith("/customs"));
            var fire = country.FireSystem;
            var input = new CountryWeaponInput(game);
            var player = game.Player;
            SpatialHit Sight() => engine.Spatial.CastRay(new(game.World.Session, player.Eyes, player.Forward,
                4, new(uint.MaxValue, uint.MaxValue), default, default, default));
            input.Press(steps: 12);
            Assert.Empty(fire.HouseBodies);
            Assert.Equal(house.Door.Instance, Sight().Instance);
            input.Press(KeyV, 32);
            input.Press(Digit2, 8);
            input.Press(KeyU, 132);
            var blast = Assert.IsType<BombDetonation>(game.World.Bombs.LastDetonation);
            Assert.True(blast.RemovedVoxels > 0);
            Assert.Equal(ChaosSpells.Fireball, game.World.Blows.Last?.Weapon);
            Assert.NotEmpty(house.Hall.Removed);
            Assert.NotEmpty(house.Door.Removed);
            Assert.False(Sight().Present);
            Assert.Equal(1, fire.Ignitions);
            Assert.NotEmpty(fire.HouseBodies);
            int count = fire.HouseBodies.Count;
            fire.Ignite(blast.LocalPos, radiusMetres: .5f);
            Assert.Equal(count, fire.HouseBodies.Count);
            fire.SplashWater(blast.LocalPos);
            var cut = house.Capture();
            game.ReloadInPlace();
            var back = Assert.Single(game.Country.ValleyTown.Blueprint!.Houses, h => h.Id == house.Id);
            Assert.Equal(cut.Removed, back.Hall.Removed);
            Assert.Equal(cut.LeafRemoved, back.Door.Removed);
            Assert.Empty(game.Country.FireSystem.HouseBodies);
        });
    }

    [Fact]
    public void Char_stays_on_the_leaf_when_it_swings_and_is_saved_and_only_real_wood_burns()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("customs-door");
            var town = game.Country.ValleyTown;
            var house = Assert.Single(town.Blueprint!.Houses, h => h.Id.EndsWith("/customs"));
            var leaf = house.Door;
            var grid = leaf.Grid;
            int wood = Array.FindIndex(grid.Cells, c => c != 0 && ShotDamage.Material(PortePart.Material(c)) == ShotMaterial.Wood);
            Assert.True(wood >= 0);
            int x = wood % grid.SizeX, y = wood / grid.SizeX % grid.SizeY, z = wood / (grid.SizeX * grid.SizeY);
            var fire = game.Country.FireSystem;
            var pose = leaf.Pose(town.Anchor);
            fire.Ignite(pose.Translation, .5f);
            var body = Assert.Single(fire.HouseBodies, b => engine.VoxelBodies.Read(b).Transform.Translation == pose.Translation);
            // EngineTestHost does not advance the fire worker. Feed a change
            // for a real fire body at its actual local address.
            FireChange change = new() { Body = body, BodyCell = new((uint)x, (uint)y, (uint)z),
                Event = FireEvent.Charred, Solid = true, MaterialSlot = ChaosStructureSlot.CharredTimber };
            Assert.False(fire.BurnBuildings([change]));
            Assert.Equal(1, fire.TotalCharred);
            town.Toggle(house);
            fire.Step(.1f);
            Assert.Equal(leaf.Pose(town.Anchor).Translation, engine.VoxelBodies.Read(body).Transform.Translation);
            var size = engine.VoxelBodies.Read(body).Size;
            int inBlock = x + (int)size.X * (y + z * (int)size.Y);
            Assert.Equal(ChaosStructureSlot.CharredTimber, engine.VoxelBodies.ReadCells(body).Span[inBlock].MaterialSlot);
            town.Toggle(house);
            game.ReloadInPlace();
            var saved = Assert.Single(game.Country.ValleyTown.Blueprint!.Houses, h => h.Id == house.Id);
            Assert.Equal(ChaosStructureSlot.CharredTimber, saved.Door.SlotAt(x, y, z));
            Assert.False(saved.Door.Char(x, y, z));
            var restoredTown = game.Country.ValleyTown;
            var restoredFire = game.Country.FireSystem;
            var closed = saved.Door.Pose(restoredTown.Anchor);
            restoredFire.Ignite(closed.Translation, .5f);
            var again = Assert.Single(restoredFire.HouseBodies, b => engine.VoxelBodies.Read(b).Transform.Translation == closed.Translation);
            var burnt = change with { Body = again, Solid = false, MaterialSlot = 0, Event = FireEvent.Burnt };
            Assert.True(restoredFire.BurnBuildings([burnt, burnt]));
            Assert.Equal(1, restoredFire.TotalBurnt);
            Assert.Contains(x | y << 8 | z << 16, Assert.Single(restoredTown.CaptureHouses()).LeafRemoved);
            Assert.Null(saved.Door.SavedChar);
            Assert.False(saved.Door.Char(x, y, z));
            var part = new PortePart("trim", 1, new(3, 1, 1, .0625f,
                [ChaosCottageSlot.RiverBrick, ChaosCottageSlot.Iron, ChaosCottageSlot.ClearGlass]), default,
                Quaternion.Identity, null);
            for (int i = 0; i < 3; i++) Assert.False(part.Char(i, 0, 0));
        });
    }
}
