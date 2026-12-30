using System.Numerics;
using Chaos.Land;
using Chaos.Voxels;
using Chaos.World;
using Rusty.Engine;
using static Rusty.Engine.KeyboardControl;

namespace Chaos.Tests;

public sealed class TownShotTests
{
    [Fact]
    public void Penetration_follows_thickness_and_angle_and_stops_on_embedded_metal_or_stone()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            Breach Fire(float pitch, float slope, uint? backing = null, float power = 6)
            {
                using var session = engine.Spatial.CreateSession(new SpatialSessionConfig(.125f, 32, VoxelSurfaceMode.GreedyCubes));
                int depth = (int)(.25f / pitch);
                var cells = Enumerable.Repeat(ChaosCottageSlot.Timber, 24 * 24 * depth).ToArray();
                if (backing.HasValue) Array.Fill(cells, backing.Value, cells.Length - 576, 576);
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .61f);
                var part = new PortePart("wall", 1, new(24, 24, depth, pitch, cells), new(3, 0, 4), turn, null);
                Vector3 anchor = new(-12, 1, 33);
                var shell = part.Shell;
                engine.Spatial.ApplyCollisionResidency(new(session,
                    new StaticMeshAsset[] { new(1, default, 0, (uint)shell.Vertices.Length, 0, (uint)shell.Triangles.Length) },
                    shell.Vertices, shell.Triangles, new StaticMeshInstance[] { new(1, 1, part.Pose(anchor)) }, default, default));
                Vector3 way = Vector3.Transform(Vector3.Normalize(new Vector3(slope, 0, 1)), turn);
                Vector3 start = anchor + part.Corner + Vector3.Transform(new Vector3(8.5f, 12.5f, 0) * pitch, turn) - way;
                var hit = engine.Spatial.CastRay(new(session, start, way, 2, new(uint.MaxValue, uint.MaxValue), default, default, default));
                Assert.Equal(1UL, hit.Instance);
                return new ShotDamage(engine.Voxel).Drill(session, part, anchor, hit, way, power, 20);
            }

            var coarse = Fire(.125f, 0);
            var fine = Fire(.0625f, 0);
            Assert.Equal(.2505f, fine.ExitDistance, 4);
            Assert.Equal(coarse.Remaining, fine.Remaining, 4);
            Assert.InRange(fine.Remaining, 3.59f, 3.61f);
            var diagonal = Fire(.0625f, 1);
            Assert.True(diagonal.ExitDistance > .35f);
            Assert.InRange(diagonal.Remaining, .01f, fine.Remaining - .1f);
            Assert.Equal(0, Fire(.0625f, 0, power: 1).Remaining);
            Assert.Equal(0, Fire(.0625f, 0, ChaosCottageSlot.Iron).ExitDistance);
            Assert.Equal(0, Fire(.0625f, 0, ChaosCottageSlot.RiverBrick).Remaining);
            Assert.True(Fire(.0625f, 0, ChaosCottageSlot.ClearGlass).Remaining > fine.Remaining);
        });
    }

    [Fact]
    public void One_round_passes_the_customs_door_and_breaks_cover_inside()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("customs-door");
            var country = game.Country;
            var town = country.ValleyTown;
            town.FillNow(country.OriginX, country.OriginZ);
            var plan = town.Blueprint!;
            var house = Assert.Single(plan.Houses, h => h.Id.EndsWith("/customs"));
            var player = game.Player;
            var keys = new CountryWeaponInput(game);
            var anchor = plan.Origin - new Vector3(country.OriginX, 0, country.OriginZ);
            Assert.Equal(BuildingStudy.Off, country.Study);
            keys.Press(steps: 12);
            var w = game.World;
            List<BallHit> hits = [];
            w.Powder.OnHit += hits.Add;
            keys.Press(KeyU, 34);
            Assert.True(hits.Count >= 2, string.Join(", ",hits));
            Assert.Equal(ShotMaterial.Wood, hits[0].Material);
            Assert.True(hits[0].ExitDistance > .12f);
            Assert.InRange(hits[1].Force, .01f, .99f);
            Assert.NotEmpty(house.Door.Removed);
            Assert.NotEmpty(house.Hall.Removed);
            Assert.True(Vector3.Distance(hits[0].At, hits[1].At) > 5);
            Assert.Equal(ShotMaterial.Plaster, hits[1].Material);
            Assert.False(w.Armory.CarbineLoaded);
            Assert.Equal(24, w.Armory.ReserveCarbine);

            // The firing ray now goes through the door even before a redraw.
            SpatialHit Pick(Vector3 start, Vector3 way, float length) =>
                engine.Spatial.CastRay(new(game.World.Session, start, way, length,
                    new(uint.MaxValue, uint.MaxValue), default, default, default));
            Vector3 entry = hits[0].At;
            Assert.False(Pick(entry - player.Forward * .4f, player.Forward, .8f).Present);
            var relative = Vector3.Transform(entry - (anchor + house.Door.Corner), Quaternion.Conjugate(house.Door.Turn));
            town.Toggle(house);
            var normal = Vector3.Transform(Vector3.UnitZ, house.Door.Turn);
            var rotated = anchor + house.Door.Corner + Vector3.Transform(relative, house.Door.Turn);
            Assert.False(Pick(rotated - normal * .4f, normal, .8f).Present);
            Assert.Equal(house.Door.Instance, Pick(rotated - normal * .4f - Vector3.UnitY * .42f, normal, .8f).Instance);
            var saved = house.Capture();
            game.ReloadInPlace();
            var reloaded = Assert.Single(game.Country.ValleyTown.Blueprint!.Houses, h => h.Id == house.Id);
            Assert.True(reloaded.Open);
            Assert.Equal(saved.LeafRemoved, reloaded.Door.Removed);
            Assert.Equal(saved.Removed, reloaded.Hall.Removed);
            Assert.False(Pick(rotated - normal * .4f, normal, .8f).Present);
        });
    }

    [Fact]
    public void Closed_shop_fronts_share_only_the_intact_geometry()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("porte-quay");
            var country = game.Country;
            var town = country.ValleyTown;
            town.FillNow(country.OriginX, country.OriginZ);
            var plan = town.Blueprint!;
            Assert.Equal(plan.BuildingCount, plan.Houses.Count + plan.Facades.Count);
            var shops = plan.Facades.Where(f => f.SharedMesh == "home/mercer").ToArray();
            var first = shops[0];
            var neighbour = shops[1];
            Assert.Same(first.Grid.Cells, neighbour.Grid.Cells);
            Assert.Same(first.Shell, neighbour.Shell);
            Vector3 anchor = plan.Origin - new Vector3(country.OriginX, 0, country.OriginZ);
            var grid = first.Grid;
            Vector3 inward = Vector3.Transform(Vector3.UnitZ, first.Turn);
            SpatialHit Pick(Vector3 from) => engine.Spatial.CastRay(new(game.World.Session, from, inward,
                .65f, new(uint.MaxValue, uint.MaxValue), default, default, default));

            // Find a wood panel on the street-facing exterior at chest height,
            // clear of eaves, braces and any other prop.
            for (int x = 0; x < grid.SizeX; x++)
            {
                int y = (int)(1.4f / grid.Pitch), z = 0;
                while (z < grid.SizeZ && first.SlotAt(x, y, z) == 0) z++;
                if (first.SlotAt(x, y, z) != ChaosStructureSlot.TimberBeam) continue;
                int end = z;
                while (first.SlotAt(x, y, end) == ChaosStructureSlot.TimberBeam) end++;
                if (end - z > 5 || first.SlotAt(x, y, end) != 0) continue;
                Vector3 face = new(x + .5f, y + .5f, z);
                Vector3 start = anchor + first.Corner + Vector3.Transform(face * grid.Pitch, first.Turn) - .2f * inward;
                SpatialHit hit = Pick(start);
                if (hit.Instance != first.Instance) continue;
                var cut = town.Drill(new ShotDamage(engine.Voxel), hit, inward, 6, 76);
                Assert.Equal(ShotMaterial.Wood, cut.Material);
                Assert.True(cut.ExitDistance > 0);
                Assert.InRange(cut.Remaining, .01f, 5.99f);
                var next = Pick(start);
                Assert.True(!next.Present || next.Distance > .20f + cut.ExitDistance);
                Assert.Equal(0u, first.SlotAt(x, y, z));
                Assert.Equal(ChaosStructureSlot.TimberBeam, neighbour.SlotAt(x, y, z));
                Assert.NotSame(first.Shell, neighbour.Shell);
                Assert.Empty(neighbour.Removed);
                var edit = Assert.Single(town.CaptureHouses());
                Assert.Equal(first.Key, edit.Id);
                game.ReloadInPlace();
                var again = game.Country.ValleyTown.Blueprint!.Facades;
                Assert.Equal(0u, again.Single(f => f.Key == first.Key).SlotAt(x, y, z));
                Assert.Equal(ChaosStructureSlot.TimberBeam, again.Single(f => f.Key == neighbour.Key).SlotAt(x, y, z));
                return;
            }
            Assert.Fail("The mercer has no wooden front panel accessible to a shot.");
        });
    }
}
