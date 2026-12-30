using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;

namespace Chaos.Tests;

public sealed class DistrictTests
{
    [Fact]
    public void The_north_road_reaches_each_authored_district_and_its_promised_rooms()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var country = game.Country;
            var player = game.Player;
            var keys = new CountryWeaponInput(game);
            var opened = new HashSet<string>();
            Assert.Equal(8, country.Land.TownSites.Count);
            var list = game.InspectDistricts();
            foreach (var id in country.Land.TownSites.Select(s => s.Set).Append("porte"))
            {
                Assert.Contains($"chaos.goto {id} ·", list);
                game.GoTo(id == "porte" ? "porte-quay" : id);
                var town = country.ValleyTown;
                town.FillNow(country.OriginX, country.OriginZ);
                var plan = town.Blueprint!;
                Assert.NotNull(plan.Town);
                Assert.Equal(id == "porte" ? "winter_porte" : id, plan.Site.Set);
                if (id == "heights")
                {
                    // Centre the rings before trying the hall on the far terrace.
                    country.JumpToWorld(plan.Origin.X + 42, plan.Origin.Z + 42);
                    Assert.Equal(4, plan.Town.Steps.Count);
                    Assert.Equal(2, plan.Town.Steps.Select(s => s.Foot.Y).Distinct().Count());
                    Assert.Equal(4, plan.Instances.Count(i => i.MeshKey == "heights/gun"));
                }
                // Synchronous single-call walk places the player straight at every house across all three rows.
                country.NearRing.Fill(plan.Origin.X + 42, plan.Origin.Z + 42);
                Assert.True(plan.Houses.Count >= 2);
                if (id == "rural") Assert.Equal(6, plan.Houses.Count);
                if (id == "colonial") Assert.Equal(3, plan.Houses.Count);
                if (id == "necromancers") Assert.Equal(4, plan.Houses.Count);
                if (id is "utilitarian" or "still_current" or "heights" or "long_caravan") Assert.Equal(4, plan.Houses.Count);
                Assert.Equal(town.Site.Name, game.World.CurrentPlaceName);
                Vector3 anchor = plan.Origin - new Vector3(country.OriginX, 0, country.OriginZ);
                Assert.Equal(opened.Count, town.CaptureHouses().Length);
                foreach (var house in plan.Houses)
                {
                    var hinge = anchor + house.Hinge;
                    Vector3 InRoom(Vector3 at) => hinge + Vector3.Transform(at, house.Hall.Turn);
                    player.Place(InRoom(new(.6f, -.1875f, -3.2f)), 0);
                    player.LookAt(InRoom(new(.6f, 1.48f, 0)));
                    for (int i = 0; i < 59; i++) game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                    keys.Press();
                    keys.Press(KeyboardControl.KeyE);
                    for (int i = 0; i < 34; i++) game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                    var at = Vector3.Transform(player.Feet - hinge, Quaternion.Conjugate(house.Hall.Turn));
                    var roof = game.World.Walk.Barriers.Stops(Reaching.Look, player.Eyes, player.Eyes + Vector3.UnitY * 10);
                    // At this distance the keeper has stepped out from under
                    // the entry lintel and into the open catchment court.
                    bool covered = house.Plan.RoomLayout != "raincourt";
                    Assert.True(house.Open && at.Z > 1.1f && roof == covered,
                        $"{house.Id} open={house.Open} roof={roof} feet relative to hinge={at}");
                    Assert.True(opened.Add(house.Id));

                    if (house.Plan.RoomLayout == "gallery")
                    {
                        // Climb from the foot of the stairs, cross the landing
                        // and go through the tall doors onto the upper veranda.
                        var foot = anchor + house.RoomOrigin;
                        Vector3 Point(int x, int y, int z) => foot + Vector3.Transform(
                            new Vector3(x, y, z) * Voxels.ChaosCottage.VoxelSize, house.Hall.Turn);
                        int stair = Voxels.ChaosCottage.StairCentre + house.Plan.East;
                        player.Place(Point(stair, 2, -29), 0);
                        foreach (var (x, z) in new (int, int)[] { (stair, 44), (-1, 44), (-1, -60) })
                        {
                            var target = Point(x, Voxels.ChaosCottage.GalleryFloor, z);
                            player.LookAt(target with { Y = player.Eyes.Y });
                            for (int i = 0; i < 160 && Vector3.Distance(player.Feet, target) > .1f; i++)
                                game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                            Assert.True(Vector3.Distance(player.Feet, target) <= .1f,
                                $"Blocked on way to {x},{z}, at {Vector3.Transform(player.Feet - foot, Quaternion.Conjugate(house.Hall.Turn)) * 16}");
                        }
                    }

                    // Check the narrower interior passage too, in each shop's
                    // actual street orientation. Start just short of the jambs.
                    if (house.Plan.Partition is not { } wall) continue;
                    var origin = anchor + house.RoomOrigin;
                    Vector3 Passage(int offset)
                    {
                        float mid = (wall.Start + wall.End) * .5f, along = wall.At + offset;
                        Vector3 local = wall.Spine ? new(along, 2, mid) : new(mid, 2, along);
                        return origin + Vector3.Transform(local * Voxels.ChaosCottage.VoxelSize, house.Hall.Turn);
                    }
                    player.Place(Passage(-10), 0);
                    player.LookAt(Passage(20) + Vector3.UnitY * 1.6f);
                    for (int i = 0; i < 31; i++)
                        game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                    var cells = Vector3.Transform(player.Feet - origin, Quaternion.Conjugate(house.Hall.Turn))
                        / Voxels.ChaosCottage.VoxelSize;
                    Assert.True((wall.Spine ? cells.X : cells.Z) >= wall.Back + 5,
                        $"{house.Id} stopped at {cells} before clearing the passage into {wall.Inner}");

                    if (house.Plan.DeadLabour)
                    {
                        // Pass all the stations, under the lights and behind the open leaf.
                        Vector3 Aisle(int x) => origin + Vector3.Transform(
                            new Vector3(x, 2, -12) * Voxels.ChaosCottage.VoxelSize, house.Hall.Turn);
                        var end = Aisle(34 + house.Plan.East);
                        player.Place(Aisle(-41), 0);
                        player.LookAt(end + Vector3.UnitY * 1.6f);
                        for (int i = 0; i < 210 && Vector3.Distance(player.Feet, end) > .2f; i++)
                            game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                        Assert.True(Vector3.Distance(player.Feet, end) <= .2f, $"Blocked aisle in {house.Id}");
                    }
                    if (house.Plan.RoomLayout != "raincourt") continue;
                    Vector3 Tread(float x) => origin + Vector3.Transform(
                        new Vector3(x, 2, -18) * Voxels.ChaosCottage.VoxelSize, house.Hall.Turn);
                    player.Place(Tread(19), 0);
                    player.LookAt(Tread(54) + Vector3.UnitY * 1.6f);
                    for (int i = 0; i < 34; i++)
                        game.Step(new FpsInputFrame { Movement = Vector2.UnitY }, 1f / 60);
                    var landing = Vector3.Transform(player.Feet - origin, Quaternion.Conjugate(house.Hall.Turn))
                        / Voxels.ChaosCottage.VoxelSize;
                    Assert.True(landing.X >= 47 && landing.Y >= 7.9f, $"Missed the inspection walk at {landing}");
                }
            }

            // The final visit only draws Winter Porte. A reload must also
            // keep the plots of districts whose graphics have been released.
            game.ReloadInPlace();
            Assert.True(opened.SetEquals(game.Country.ValleyTown.CaptureHouses().Select(h => h.Id)));
            game.GoTo("still_current");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            Assert.All(game.Country.ValleyTown.Blueprint!.Houses, h => Assert.True(h.Open));
        });
    }

    [Fact]
    public void Overlapping_district_skylines_stream_simultaneously_with_disjoint_engine_ids_and_generalized_walk()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            var country = game.Country;
            Chaos.Land.ChaosTownSite[] all = [Chaos.Land.ChaosTownSite.Harbour(country.Land.WinterPorte), .. country.Land.TownSites];

            // Find the closest pair of districts on seed 7 so their 640 m coarse visibility ranges overlap at the midpoint.
            Chaos.Land.ChaosTownSite? a = null, b = null;
            double bestMidDist = double.PositiveInfinity;
            for (int i = 0; i < all.Length; i++)
            for (int j = i + 1; j < all.Length; j++)
            {
                double mx = 0.5 * (all[i].Origin.X + all[i].Width * 0.5 + all[j].Origin.X + all[j].Width * 0.5);
                double mz = 0.5 * (all[i].Origin.Z + all[i].Depth * 0.5 + all[j].Origin.Z + all[j].Depth * 0.5);
                double dMax = Math.Max(Chaos.Voxels.ChaosValleyTown.DistanceTo(all[i], mx, mz), Chaos.Voxels.ChaosValleyTown.DistanceTo(all[j], mx, mz));
                if (dMax < bestMidDist)
                {
                    bestMidDist = dMax;
                    a = all[i];
                    b = all[j];
                }
            }
            Assert.NotNull(a);
            Assert.NotNull(b);
            Assert.True(bestMidDist <= Chaos.Voxels.ChaosValleyTown.CoarseShowRadiusMetres,
                $"Expected at least one pair of districts within overlapping 640 m skylines on seed 7, closest midpoint distance was {bestMidDist:F1} m.");

            double midX = 0.5 * (a!.Origin.X + a.Width * 0.5 + b!.Origin.X + b.Width * 0.5);
            double midZ = 0.5 * (a.Origin.Z + a.Depth * 0.5 + b.Origin.Z + b.Depth * 0.5);
            country.JumpToWorld(midX, midZ);

            Assert.True(country.ActiveTowns.Count >= 2, $"Expected >= 2 simultaneously active skylines, got {country.ActiveTowns.Count}.");
            Chaos.Voxels.ChaosValleyTown? townA = country.FindTown(a.Set);
            Chaos.Voxels.ChaosValleyTown? townB = country.FindTown(b.Set);
            Assert.NotNull(townA);
            Assert.NotNull(townB);
            Assert.NotEqual(townA!.DistrictIndex, townB!.DistrictIndex);

            townA.FillNow(country.OriginX, country.OriginZ);
            townB.FillNow(country.OriginX, country.OriginZ);

            // Both skylines render into the same snapshot with strictly disjoint Engine AppearanceFact IDs.
            ReadOnlySpan<AppearanceFact> facts = country.WithScenery([], 0);
            HashSet<ulong> seenFactIds = [];
            foreach (ref readonly AppearanceFact f in facts)
                Assert.True(seenFactIds.Add(f.ObjectId), $"Duplicate AppearanceFact ObjectId {f.ObjectId} across simultaneous district skylines.");
            Assert.True(seenFactIds.Count > 100);
            Assert.Contains("active=", game.InspectPorte());

            // Generalized chaos.walk works on non-Porte districts as well as Winter Porte.
            string started = game.WalkDistrictApproach("heights", 120);
            Assert.Contains("walking district=heights", started);
            string stopped = game.WalkDistrictApproach("heights", 0);
            Assert.Contains("Stopped", stopped);
        });
    }
}
