using System.Numerics;
using Chaos.Residents;
using RustyWorlds.Residents;
using Chaos.Towns;
using Chaos.World;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace Chaos.Tests;

public sealed class PeopleRendererTests
{
    [Fact]
    public void Shared_looks_keep_workings_separate_on_every_ancestry_at_both_distances()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            var chaos = ChaosPeopleCatalog.Load(engine);
            var catalog = chaos.Catalog;
            var place = ChaosPeopleCatalog.LoadPlace(engine, "court-of-hours");
            var seed = place.Named![0];
            using BoxWorld boxes = new(engine, []);
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                tuning: new PersonLodTuning(MaxOpensPerFrame: 100));
            List<DrawnPerson> residents = [];
            foreach (var ancestry in catalog.Ancestries!.Keys)
            {
                var visitor = PlacePeopleGenerator.DrawOne(catalog, place, seed with { Ancestry = ancestry });
                residents.AddRange(new string?[] { null, "stars", "eclipse", "wanderer" }
                    .Select(key => visitor.WithWorking(key)));
            }
            foreach (var distance in new[] { 3f, 30f, 4f })
            {
                var lod = distance > 22 ? PersonLod.Far : PersonLod.Near;
                var heads = new HashSet<string>();
                var sleeves = new HashSet<string>();
                int expectedParts = 0;
                renderer.BeginFrame();
                for (int i = 0; i < residents.Count; i++)
                {
                    var person = residents[i];
                    var plan = PieceAssemblyPlanner.Plan(catalog, ChaosPeopleCatalog.AssetLayout, person, lod);
                    Assert.Equal(plan.Pieces.Length, plan.Pieces.Select(p => p.Slot).Distinct().Count());
                    Assert.All(plan.Pieces, p => Assert.InRange((int)p.Slot, 0, PieceAssemblyPlanner.MaxPartsPerPerson - 1));
                    heads.Add(plan.Pieces.Single(p => p.Slot == PersonPieceSlot.Head).AppearanceKey);
                    sleeves.Add(plan.Pieces.Single(p => p.Slot == PersonPieceSlot.Coat).AppearanceKey);
                    Assert.Equal(person.Working() == "wanderer", plan.Pieces.Any(p => p.Slot == PersonPieceSlot.Ornament));
                    Assert.Equal(person.Horns() != null, plan.Pieces.Any(p => p.Slot == PersonPieceSlot.Footwear));
                    Assert.Equal(person.Tide() != null || person.Horns() != null, plan.Pieces.Any(p => p.Slot == PersonPieceSlot.Crest));
                    expectedParts += plan.Pieces.Length;
                    Assert.True(renderer.Show((ulong)i, person, PersonMove.Stand, new Vector3(0, 0, distance), 0, 2, .4f));
                }
                boxes.Publish();
                Assert.Equal(catalog.Ancestries.Count * 3, heads.Count);
                Assert.Equal(catalog.Ancestries.Count * 2, sleeves.Count);
                Assert.Equal(expectedParts, renderer.Stats.DrawnParts);
                Assert.Equal(0, renderer.Stats.PendingWearers);
            }

            var household = PlacePeopleGenerator.Generate(catalog, place);
            ChaosPeopleBench bench = new();
            bench.Preview(renderer, household, Vector3.Zero, -Vector3.UnitZ);
            renderer.BeginFrame();
            bench.Draw(renderer, country: null, playedSeconds: 3, fallbackGroundY: 0);
            boxes.Publish();
            Assert.Equal(household.Count, renderer.Stats.NearWearers);
            Assert.Equal(0, renderer.Stats.PendingWearers);
        });
    }

    [Fact]
    public void Piece_assembly_planner_uses_hysteresis_and_preserves_coat_and_hat_at_far_lod()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porteSpec = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
            IReadOnlyList<DrawnPerson> porte = PlacePeopleGenerator.Generate(chaos.Catalog, porteSpec);

            PersonLodTuning tuning = new(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 115f, MaxOpensPerFrame: 2);

            // Hysteresis prevents flickering around 20.5 m.
            Assert.Equal(PersonLod.Near, PieceAssemblyPlanner.ChooseLod(null, 15f * 15f, tuning));
            Assert.Equal(PersonLod.Near, PieceAssemblyPlanner.ChooseLod(PersonLod.Near, 20.5f * 20.5f, tuning));
            Assert.Equal(PersonLod.Far, PieceAssemblyPlanner.ChooseLod(PersonLod.Near, 23f * 23f, tuning));
            Assert.Equal(PersonLod.Far, PieceAssemblyPlanner.ChooseLod(PersonLod.Far, 20.5f * 20.5f, tuning));
            Assert.Equal(PersonLod.Near, PieceAssemblyPlanner.ChooseLod(PersonLod.Far, 18.5f * 18.5f, tuning));
            Assert.Null(PieceAssemblyPlanner.ChooseLod(PersonLod.Far, 120f * 120f, tuning));

            // Male wearer with beard & hat: Near has Coat+Head+Hair+Beard+Hat; Far keeps Coat+Head+Hat and drops Hair+Beard.
            DrawnPerson bearded = porte.First(p => p.Frame == "m" && p.Hat != "none") with { Beard = "full" };
            PersonAssemblyPlan nearPlan = PieceAssemblyPlanner.Plan(chaos.Catalog, ChaosPeopleCatalog.AssetLayout, bearded, PersonLod.Near);
            PersonAssemblyPlan farPlan = PieceAssemblyPlanner.Plan(chaos.Catalog, ChaosPeopleCatalog.AssetLayout, bearded, PersonLod.Far);

            Assert.Equal(5, nearPlan.Pieces.Length);
            Assert.Contains(nearPlan.Pieces, p => p.Slot == PersonPieceSlot.Coat);
            Assert.Contains(nearPlan.Pieces, p => p.Slot == PersonPieceSlot.Head);
            Assert.Contains(nearPlan.Pieces, p => p.Slot == PersonPieceSlot.Hair);
            Assert.Contains(nearPlan.Pieces, p => p.Slot == PersonPieceSlot.Beard);
            Assert.Contains(nearPlan.Pieces, p => p.Slot == PersonPieceSlot.Hat);

            Assert.Equal(3, farPlan.Pieces.Length);
            Assert.Contains(farPlan.Pieces, p => p.Slot == PersonPieceSlot.Coat);
            Assert.Contains(farPlan.Pieces, p => p.Slot == PersonPieceSlot.Head);
            Assert.Contains(farPlan.Pieces, p => p.Slot == PersonPieceSlot.Hat);
            Assert.DoesNotContain(farPlan.Pieces, p => p.Slot == PersonPieceSlot.Beard);
            Assert.DoesNotContain(farPlan.Pieces, p => p.Slot == PersonPieceSlot.Hair);

            // Bare-headed wearer keeps Hair even at Far LOD so they never turn bald at 22 m.
            DrawnPerson hatless = bearded with { Hat = "none" };
            PersonAssemblyPlan farHatless = PieceAssemblyPlanner.Plan(chaos.Catalog, ChaosPeopleCatalog.AssetLayout, hatless, PersonLod.Far);
            Assert.Contains(farHatless.Pieces, p => p.Slot == PersonPieceSlot.Hair);
            Assert.DoesNotContain(farHatless.Pieces, p => p.Slot == PersonPieceSlot.Beard);

            // Preload list deduplicates and puts Far meshes strictly before Near-only hair/beards.
            string[] preload = PieceAssemblyPlanner.CollectPreloadMeshes(chaos.Catalog, ChaosPeopleCatalog.AssetLayout, porte);
            Assert.Equal(preload.Length, preload.Distinct(StringComparer.Ordinal).Count());
            int firstGroom = Array.FindIndex(preload, p => p.Contains("/groom/", StringComparison.Ordinal));
            int lastHat = Array.FindLastIndex(preload, p => p.Contains("/hats/", StringComparison.Ordinal));
            if (firstGroom >= 0 && lastHat >= 0)
                Assert.True(lastHat < firstGroom, "Far-visible hats must preload before near-only beards.");
        });
    }

    [Fact]
    public void Unified_renderer_loads_strictly_on_demand_shares_pieces_and_respects_open_budget()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
            PlacePeopleSpec garrison = porte with
            {
                Trades = new Dictionary<string, int>(StringComparer.Ordinal) { ["gate_watch"] = 20 },
            };
            IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(chaos.Catalog, garrison);

            using BoxWorld boxes = new(engine, []);
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                tuning: new PersonLodTuning(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 115f, MaxOpensPerFrame: 2));

            // Strictly on demand: zero meshes or textures loaded before anyone is drawn.
            Assert.Equal(0, renderer.Stats.DistinctMeshesLoaded);
            Assert.Equal(0, renderer.Stats.DistinctTexturesLoaded);

            renderer.SeenFrom = Vector3.Zero;

            // Frame 1 with MaxOpensPerFrame=2: opens at most 2 meshes (never stalls opening the entire town at once).
            renderer.BeginFrame();
            for (int i = 0; i < people.Count; i++)
                Assert.True(renderer.Show((ulong)i, people[i], PersonMove.Stand, new Vector3((i % 8) * 1.5f, 0f, 6f + (i / 8) * 1.5f), 0f, 0.016));
            boxes.Publish();
            Assert.InRange(renderer.Stats.DistinctMeshesLoaded, 1, 2);
            Assert.True(renderer.Stats.PendingWearers > 0);

            // Pump frames until every wearer is live.
            double t = 0.016;
            for (int frame = 0; frame < 120 && renderer.Stats.PendingWearers > 0; frame++)
            {
                t += 0.016;
                renderer.BeginFrame();
                for (int i = 0; i < people.Count; i++)
                    renderer.Show((ulong)i, people[i], PersonMove.Stand, new Vector3((i % 8) * 1.5f, 0f, 6f + (i / 8) * 1.5f), 0f, t);
                boxes.Publish();
            }

            PersonRenderStats s = renderer.Stats;
            Assert.Equal(0, s.PendingWearers);
            Assert.Equal(people.Count, s.ActiveWearers);
            Assert.Equal(people.Count, s.NearWearers);
            Assert.Equal(0, s.FarWearers);
            Assert.True(s.FirstPublishedMs > 0.0);
            Assert.True(s.AllPublishedMs >= s.FirstPublishedMs);
            Assert.True(s.LoadedAssetBytes > 0);

            // Strong piece and appearance sharing across 40 wearers (20 townsfolk + 20 guards in shared livery).
            Assert.True(s.DistinctMeshesLoaded < s.DrawnParts,
                $"Expected shared meshes ({s.DistinctMeshesLoaded}) to be far fewer than drawn parts ({s.DrawnParts}).");
            Assert.True(s.DistinctAppearancesCreated < s.DrawnParts,
                $"Expected shared appearances ({s.DistinctAppearancesCreated}) to be fewer than drawn parts ({s.DrawnParts}).");
        });
    }

    [Fact]
    public void Unified_renderer_transitions_near_far_cull_and_survives_redress_and_origin_shift()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
            IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(chaos.Catalog, porte);
            DrawnPerson olen = people.Single(p => p.Id == "porte-olen") with { Beard = "full" };

            using BoxWorld boxes = new(engine, []);
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                tuning: new PersonLodTuning(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 80f, MaxOpensPerFrame: 16));

            void DrawAt(Vector3 viewer, DrawnPerson person, PersonMove move, Vector3 feet, double now, float? lookYaw = null)
            {
                renderer.SeenFrom = viewer;
                renderer.BeginFrame();
                Assert.True(renderer.Show(1UL, person, move, feet, 0f, now, lookYaw));
                boxes.Publish();
            }

            // 1. Near (5 m away): full 5 parts (Coat, Head, Hair, Beard, Hat) + head turn.
            DrawAt(new Vector3(0f, 1.6f, 0f), olen, PersonMove.Stand, new Vector3(0f, 0f, 5f), 1.0, lookYaw: 0.4f);
            Assert.Equal(1, renderer.Stats.NearWearers);
            Assert.Equal(5, renderer.Stats.DrawnParts);

            // 2. Far (30 m away): drops Hair & Beard, keeps Coat, Head, Hat (3 parts).
            DrawAt(new Vector3(0f, 1.6f, 0f), olen, PersonMove.Walk, new Vector3(0f, 0f, 30f), 1.1);
            Assert.Equal(1, renderer.Stats.FarWearers);
            Assert.Equal(3, renderer.Stats.DrawnParts);

            // 3. Culled (100 m away): 0 drawn parts and disposed cleanly after Publish.
            DrawAt(new Vector3(0f, 1.6f, 0f), olen, PersonMove.Stand, new Vector3(0f, 0f, 100f), 1.2);
            Assert.Equal(0, renderer.Stats.DrawnParts);
            Assert.Equal(0, renderer.Stats.ActiveWearers);

            // 4. Back Near + RedressForTrade + origin shift + Lie posture all work cleanly.
            DrawnPerson guardOlen = PlacePeopleGenerator.RedressForTrade(chaos.Catalog, porte, olen, "gate_watch");
            DrawAt(new Vector3(0f, 1.6f, 0f), guardOlen, PersonMove.Stand, new Vector3(0f, 0f, 6f), 1.3);
            Assert.Equal(1, renderer.Stats.NearWearers);
            Assert.Equal(5, renderer.Stats.DrawnParts);

            renderer.ShiftOrigin(new Vector3(64f, 0f, 0f));
            DrawAt(new Vector3(64f, 1.6f, 0f), guardOlen, PersonMove.Lie, new Vector3(64f, 0f, 6f), 1.35);
            Assert.Equal(1, renderer.Stats.ActiveWearers);
        });
    }

    [Fact]
    public void Street_crowd_bench_scales_20_50_and_100_wearers_with_bounded_mesh_sharing()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");

            using BoxWorld boxes = new(engine, []);
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                tuning: new PersonLodTuning(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 115f, MaxOpensPerFrame: 16));
            ChaosPeopleBench bench = new();

            int[] sizes = [20, 50, 100];
            int[] meshesAtSize = new int[sizes.Length];
            double t = 0.0;

            for (int si = 0; si < sizes.Length; si++)
            {
                int count = sizes[si];
                bench.Spawn(chaos, porte, renderer, Vector3.Zero, -Vector3.UnitZ, count, "street");

                for (int frame = 0; frame < 60; frame++)
                {
                    t += 0.016;
                    renderer.SeenFrom = new Vector3(0f, 1.6f, 0f);
                    renderer.BeginFrame();
                    bench.Draw(renderer, country: null, t, fallbackGroundY: 0f);
                    boxes.Publish();
                    if (renderer.Stats.PendingWearers == 0) break;
                }

                PersonRenderStats stats = renderer.Stats;
                Assert.Equal(0, stats.PendingWearers);
                Assert.Equal(count, stats.ActiveWearers);
                Assert.True(stats.NearWearers > 0);
                if (count >= 50) Assert.True(stats.FarWearers > 0, "Expected 50+ street crowd to span both Near and Far LOD.");
                meshesAtSize[si] = stats.DistinctMeshesLoaded;
            }

            // Going from 50 -> 100 wearers must reuse already-loaded wardrobe pieces rather than doubling distinct meshes.
            Assert.True(meshesAtSize[2] < meshesAtSize[1] * 1.35,
                $"Expected strong mesh sharing at 100 wearers (50: {meshesAtSize[1]} meshes, 100: {meshesAtSize[2]} meshes).");

            bench.Clear();
            renderer.BeginFrame();
            boxes.Publish();
            Assert.Equal(0, renderer.Stats.ActiveWearers);
        });
    }

    [Fact]
    public void Far_to_near_upgrade_keeps_drawing_far_parts_while_near_pieces_stream_and_preserves_hdr_skin_materials()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
            IReadOnlyList<DrawnPerson> people = PlacePeopleGenerator.Generate(chaos.Catalog, porte);

            // Pick a male wearer with hat + beard and two distinct lighter skin faces on the same cut/colour.
            DrawnPerson baseWearer = people.First(p => p.Frame == "m" && p.Hat != "none") with { Beard = "full" };

            using BoxWorld boxes = new(engine, []);
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                tuning: new PersonLodTuning(FarEnterMetres: 22f, FarLeaveMetres: 19f, CullMetres: 115f, MaxOpensPerFrame: 1));

            // 1. Stream Far LOD (3 meshes: Coat, Head, Hat) at 30 m.
            double t = 0.0;
            for (int f = 0; f < 10 && renderer.Stats.DrawnParts == 0; f++)
            {
                t += 0.016;
                renderer.SeenFrom = Vector3.Zero;
                renderer.BeginFrame();
                renderer.Show(1UL, baseWearer, PersonMove.Stand, new Vector3(0f, 0f, 30f), 0f, t);
                boxes.Publish();
            }
            Assert.Equal(1, renderer.Stats.FarWearers);
            Assert.Equal(3, renderer.Stats.DrawnParts);

            // 2. Step inside Near range (5 m) with MaxOpensPerFrame=1: Hair + Beard need 2 opens, so frame 1 is pending,
            // yet the wearer MUST keep drawing their 3 Far parts instead of flickering invisible for a frame.
            t += 0.016;
            renderer.BeginFrame();
            renderer.Show(1UL, baseWearer, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, t);
            boxes.Publish();
            Assert.Equal(1, renderer.Stats.PendingWearers);
            Assert.Equal(3, renderer.Stats.DrawnParts);
            Assert.Equal(1, renderer.Stats.FarWearers);

            // 3. Next frame finishes opening the 2nd Near piece and upgrades cleanly to 5 Near parts.
            t += 0.016;
            renderer.BeginFrame();
            renderer.Show(1UL, baseWearer, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, t);
            boxes.Publish();
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.Equal(5, renderer.Stats.DrawnParts);
            Assert.Equal(1, renderer.Stats.NearWearers);

            // 4. Two wearers on the same cut/colour whose faces have distinct skin tones lighter than the cut's BaseFace
            // must create distinct skin-transfer materials (no clamping HDR ratio > 1.0 to white).
            CutSpec cut = chaos.Catalog.Cuts[baseWearer.Cut];
            string baseSkin = chaos.Catalog.Faces[cut.BaseFace].Skin;
            string[] lighterFaces = chaos.Catalog.Faces
                .Where(kv => kv.Value.Frame == baseWearer.Frame && string.CompareOrdinal(kv.Value.Skin, baseSkin) > 0)
                .Select(kv => kv.Key)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (lighterFaces.Length >= 2)
            {
                DrawnPerson a = baseWearer with { Face = lighterFaces[0], Hat = "none", Beard = "none" };
                DrawnPerson b = baseWearer with { Face = lighterFaces[1], Hat = "none", Beard = "none" };
                using BoxWorld boxes2 = new(engine, []);
                using ChaosPersonRenderer r2 = new(engine, boxes2, chaos,
                    tuning: new PersonLodTuning(MaxOpensPerFrame: 16));
                r2.SeenFrom = Vector3.Zero;
                r2.BeginFrame();
                r2.Show(10UL, a, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, 1.0);
                boxes2.Publish();
                int matsAfterA = r2.Stats.DistinctMaterialsCreated;

                r2.BeginFrame();
                r2.Show(10UL, a, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, 1.02);
                r2.Show(11UL, b, PersonMove.Stand, new Vector3(2f, 0f, 5f), 0f, 1.02);
                boxes2.Publish();
                Assert.True(r2.Stats.DistinctMaterialsCreated > matsAfterA + 1,
                    "Distinct skin-transfer ratios (>1.0 linear) must produce distinct Coat skin materials, not collide.");
            }
        });
    }

    [Fact]
    public void Distinct_hair_and_beard_styles_with_same_face_and_ink_use_distinct_appearances_in_both_orders_while_identical_pieces_share()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");
            IReadOnlyList<DrawnPerson> portePeople = PlacePeopleGenerator.Generate(chaos.Catalog, porte);

            // Pick a male wearer with two distinct valid hairs on the same face and two distinct beards.
            DrawnPerson template = portePeople.First(p => p.Frame == "m");
            FaceSpec faceSpec = chaos.Catalog.Faces[template.Face];
            Assert.True(faceSpec.Hair.Length >= 2, $"Face '{template.Face}' must have at least two hairs for test.");
            string hairA = faceSpec.Hair[0];
            string hairB = faceSpec.Hair[1];
            string[] beards = chaos.Catalog.Grooming.Keys.Where(b => b != "none").Take(2).ToArray();
            Assert.Equal(2, beards.Length);

            DrawnPerson wearerA = template with { Hair = hairA, Beard = beards[0], Hat = "none" };
            DrawnPerson wearerB = template with { Hair = hairB, Beard = beards[1], Hat = "none" };
            DrawnPerson cloneA = wearerA with { Id = "clone-a" };

            // 1. Planner keys themselves distinguish hair and beard style IDs.
            PersonAssemblyPlan planA = PieceAssemblyPlanner.Plan(chaos.Catalog, ChaosPeopleCatalog.AssetLayout, wearerA, PersonLod.Near);
            PersonAssemblyPlan planB = PieceAssemblyPlanner.Plan(chaos.Catalog, ChaosPeopleCatalog.AssetLayout, wearerB, PersonLod.Near);
            PieceSpec hairSpecA = planA.Pieces.Single(p => p.Slot == PersonPieceSlot.Hair);
            PieceSpec hairSpecB = planB.Pieces.Single(p => p.Slot == PersonPieceSlot.Hair);
            PieceSpec beardSpecA = planA.Pieces.Single(p => p.Slot == PersonPieceSlot.Beard);
            PieceSpec beardSpecB = planB.Pieces.Single(p => p.Slot == PersonPieceSlot.Beard);

            Assert.NotEqual(hairSpecA.MeshPath, hairSpecB.MeshPath);
            Assert.NotEqual(hairSpecA.AppearanceKey, hairSpecB.AppearanceKey);
            Assert.NotEqual(beardSpecA.MeshPath, beardSpecB.MeshPath);
            Assert.NotEqual(beardSpecA.AppearanceKey, beardSpecB.AppearanceKey);

            // 2. Renderer creates distinct Appearance handles for A and B in BOTH draw orders (A then B, B then A),
            // and reuses all 4 Appearance handles when cloneA matches wearerA.
            int RunOrder(DrawnPerson first, DrawnPerson second, DrawnPerson duplicateOfFirst)
            {
                using BoxWorld boxes = new(engine, []);
                using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                    tuning: new PersonLodTuning(MaxOpensPerFrame: 16));
                renderer.SeenFrom = Vector3.Zero;

                renderer.BeginFrame(1);
                renderer.Show(1UL, first, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, 1.0);
                boxes.Publish();
                int appsAfterFirst = renderer.Stats.DistinctAppearancesCreated;
                Assert.Equal(4, appsAfterFirst); // Coat, Head, Hair, Beard

                renderer.BeginFrame(2);
                renderer.Show(1UL, first, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, 1.02);
                renderer.Show(2UL, second, PersonMove.Stand, new Vector3(2f, 0f, 5f), 0f, 1.02);
                boxes.Publish();
                int appsAfterSecond = renderer.Stats.DistinctAppearancesCreated;
                // Coat + Head are shared; Hair + Beard MUST create 2 new appearances (4 + 2 = 6).
                Assert.Equal(appsAfterFirst + 2, appsAfterSecond);

                renderer.BeginFrame(3);
                renderer.Show(1UL, first, PersonMove.Stand, new Vector3(0f, 0f, 5f), 0f, 1.04);
                renderer.Show(2UL, second, PersonMove.Stand, new Vector3(2f, 0f, 5f), 0f, 1.04);
                renderer.Show(3UL, duplicateOfFirst, PersonMove.Stand, new Vector3(4f, 0f, 5f), 0f, 1.04);
                boxes.Publish();
                // Identical wearer reuses every single Appearance handle (0 new appearances).
                Assert.Equal(appsAfterSecond, renderer.Stats.DistinctAppearancesCreated);
                Assert.Equal(12, renderer.Stats.DrawnParts);
                return appsAfterSecond;
            }

            Assert.Equal(6, RunOrder(wearerA, wearerB, cloneA));
            Assert.Equal(6, RunOrder(wearerB, wearerA, wearerB with { Id = "clone-b" }));
        });
    }

    [Fact]
    public void Batch_publish_timing_records_after_publish_and_measures_repeated_settled_bench()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            ChaosPeopleCatalog chaos = ChaosPeopleCatalog.Load(engine);
            PlacePeopleSpec porte = ChaosPeopleCatalog.LoadPlace(engine, "winter-porte");

            using BoxWorld boxes = new(engine, []);
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos,
                tuning: new PersonLodTuning(MaxOpensPerFrame: 16));
            ChaosPeopleBench bench = new();

            bench.Spawn(chaos, porte, renderer, Vector3.Zero, -Vector3.UnitZ, 20, "street");
            renderer.SeenFrom = new Vector3(0f, 1.6f, 0f);

            // Before boxes.Publish(), publish timing must STILL be zero (not recorded prematurely inside TryBindParts).
            renderer.BeginFrame(10);
            bench.Draw(renderer, country: null, 1.0, fallbackGroundY: 0f);
            Assert.Equal(0.0, renderer.Stats.FirstPublishedMs);
            Assert.Equal(0.0, renderer.Stats.AllPublishedMs);
            Assert.Equal(0UL, renderer.Stats.FirstPublishedStep);

            boxes.Publish();
            Assert.True(renderer.Stats.FirstPublishedMs > 0.0);
            Assert.Equal(10UL, renderer.Stats.FirstPublishedStep);

            // Pump until settled.
            ulong step = 10;
            for (int f = 0; f < 30 && renderer.Stats.PendingWearers > 0; f++)
            {
                step++;
                renderer.BeginFrame(step);
                bench.Draw(renderer, country: null, 1.0 + f * 0.016, fallbackGroundY: 0f);
                boxes.Publish();
            }
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.AllPublishedMs >= renderer.Stats.FirstPublishedMs);
            Assert.Equal(step, renderer.Stats.AllPublishedStep);

            // Repeating the exact same already-bound bench must still record non-zero publish times on the next Publish().
            bench.Spawn(chaos, porte, renderer, Vector3.Zero, -Vector3.UnitZ, 20, "street");
            Assert.Equal(0.0, renderer.Stats.FirstPublishedMs);
            Assert.Equal(0.0, renderer.Stats.AllPublishedMs);

            step++;
            renderer.BeginFrame(step);
            bench.Draw(renderer, country: null, 2.0, fallbackGroundY: 0f);
            boxes.Publish();
            Assert.True(renderer.Stats.FirstPublishedMs > 0.0);
            Assert.True(renderer.Stats.AllPublishedMs >= renderer.Stats.FirstPublishedMs);
            Assert.Equal(step, renderer.Stats.FirstPublishedStep);
            Assert.Equal(step, renderer.Stats.AllPublishedStep);
        });
    }

    [Fact]
    public void Winter_Porte_lives_from_place_file_via_shared_person_renderer_and_preserves_drawn_looks_across_saves()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            // 1. All 20 Winter Porte residents come from content/places/winter-porte.json.
            IReadOnlyList<DrawnPerson> drawn = game.World.Porte.DrawnResidents;
            Assert.Equal(20, drawn.Count);
            DrawnPerson sera = Assert.Single(drawn, p => p.Id == "porte-sera");
            Assert.Equal("Sera Vance", sera.Name);
            Assert.Equal("quay_guard", sera.Set);
            Assert.Equal("deep-water", sera.Livery);
            DrawnPerson olen = Assert.Single(drawn, p => p.Id == "porte-olen");
            Assert.Equal("council", olen.Cut);
            DrawnPerson lin = Assert.Single(drawn, p => p.Id == "porte-lin");
            Assert.Equal("still_current", lin.People);

            // 2. Waking Winter Porte at noon renders all awake residents through the shared ChaosPersonRenderer.
            game.AdvanceToHour(12.5);
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);
            Assert.True(game.World.Porte.IsAwake);

            int awake = game.World.Porte.AwakeCount;
            Assert.True(awake >= 16, $"Expected >= 16 awake Winter Porte residents at noon, got {awake}.");

            ChaosPersonRenderer renderer = game.World.EnsurePersonRenderer();
            for (int f = 0; f < 60; f++)
            {
                game.World.Publish(viewerScenePos: game.Player.Feet + Vector3.UnitY * 1.6f);
                if (renderer.Stats.PendingWearers == 0 && renderer.Stats.ActiveWearers >= awake) break;
            }

            PersonRenderStats stats = renderer.Stats;
            Assert.Equal(0, stats.PendingWearers);
            Assert.Equal(awake, stats.ActiveWearers);
            Assert.True(stats.DrawnParts >= awake * 2);
            Assert.True(stats.DistinctMeshesLoaded < stats.DrawnParts);

            // 3. Save preserves every resident's drawn look so recipe edits never re-dress a game under way.
            ChaosSave save = game.World.Save();
            Assert.NotNull(save.PorteLife?.Drawn);
            Assert.Equal(20, save.PorteLife!.Drawn!.Count);

            string json = game.World.SaveJson();
            ChaosSave roundTripped = ChaosWorld.LoadJson(json);
            Assert.NotNull(roundTripped.PorteLife?.Drawn);
            Assert.Equal(olen, roundTripped.PorteLife!.Drawn!.Single(p => p.Id == "porte-olen"));

            // Simulate an existing save whose Olen was drawn with a different valid male cut ("merchantman")
            // than the current winter-porte.json pin ("council"): reloading MUST keep the saved look.
            DrawnPerson savedOlen = olen with { Cut = "merchantman" };
            DrawnPerson[] tweakedDrawn = [.. roundTripped.PorteLife.Drawn.Select(p => p.Id == "porte-olen" ? savedOlen : p)];
            ChaosSave modifiedSave = roundTripped with
            {
                PorteLife = roundTripped.PorteLife with { Drawn = tweakedDrawn },
            };

            using var restored = new ChaosWorld(engine, new Chaos.Player.PlayerTuning(), saved: modifiedSave, land: game.Country.Land);
            Assert.Equal("merchantman", restored.Porte.DrawnOf("porte-olen")!.Cut);
            Assert.Equal("Harbourmaster Olen", restored.DisplayName("porte-olen"));

            // 4. Explicit RedrawFromPlace adopts the current winter-porte.json recipe on demand.
            int redrawn = restored.Porte.RedrawFromPlace();
            Assert.Equal(20, redrawn);
            Assert.Equal("council", restored.Porte.DrawnOf("porte-olen")!.Cut);
        });
    }

    [Fact]
    public void Witnessed_Winter_Porte_death_uses_display_names_in_dialogue_and_knowledge_summary_while_keeping_stable_ids()
    {
        using var host = CountryWeaponInput.CreateHost();
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            game.AdvanceToHour(12.5);
            game.GoTo("porte");
            game.Country.ValleyTown.FillNow(game.Country.OriginX, game.Country.OriginZ);
            game.World.Porte.WakeNow(game.Country, game.Player.Feet);

            ChaosWorld world = game.World;
            ActorId olen = world.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-olen"));
            ActorId miri = world.Ledger.Know(ActorOrigin.Seeded(ChaosMap.WinterPorte, "porte-miri"));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(olen));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(miri));

            // Place Miri 3 m in front of Olen facing him cleanly, while the player looks away from outside sight.
            Standing olenStand = world.Roster.StandingOf(olen);
            Vector3 miriFeet = olenStand.Feet + new Vector3(0f, 0f, 3f);
            float faceOlenYaw = RustyWorlds.Walking.Facing.Yaw(olenStand.Feet - miriFeet, 0f);
            world.Roster.Walk(miri, miriFeet, faceOlenYaw);

            // Kill Olen out of player view so OnFateChanged automatically triggers WitnessDeath for Miri.
            world.Harm.Hurt(olen, Blow.Everything("accident"));

            // Stable origin IDs remain stored in Knowledge accounts.
            var miriKnown = world.Reports.Knowledge.Of("porte-miri", world.Clock.Now);
            var deathRecord = Assert.Single(miriKnown, l => l.Account.What == ChaosReports.Died);
            Assert.Equal("porte-olen", deathRecord.Account.Who);

            // Witness dialogue and player knowledge summary expose resident display names, never raw origin IDs.
            string spoken = world.Reports.TellPlayer("porte-miri", world.Clock.Now, world.Porte.SpeakWith("porte-miri"));
            Assert.Contains("Harbourmaster Olen", spoken);
            Assert.DoesNotContain("porte-olen", spoken);

            string summary = world.Reports.PlayerKnowledgeSummary(world.Clock.Now, wagonInSight: false);
            Assert.Contains("Clerk Miri", summary);
            Assert.Contains("Harbourmaster Olen died", summary);
            Assert.DoesNotContain("porte-miri", summary);
            Assert.DoesNotContain("porte-olen", summary);
        });
    }

    [Fact]
    public void Valley_places_convoy_outriders_watchhouse_and_range_render_from_recipes_and_preserve_saved_looks()
    {
        using var host = CountryWeaponInput.CreateHost();
        ChaosProduct? game = null;
        host.Call(engine =>
        {
            game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            ChaosWorld world = game.World;
            ChaosPersonRenderer renderer = world.EnsurePersonRenderer();

            static void PumpPublish(ChaosWorld w, ChaosPersonRenderer r, Vector3 viewPos, int expectedMinWearers)
            {
                for (int f = 0; f < 60; f++)
                {
                    w.Publish(viewerScenePos: viewPos);
                    if (r.Stats.PendingWearers == 0 && r.Stats.ActiveWearers >= expectedMinWearers) break;
                }
            }

            // 1. All 13 valley/range actors come from redgate.json, northbank.json, ridge-road.json, firing-range.json.
            Assert.Equal(13, world.ValleyCast.AllDrawn.Count);
            DrawnPerson mercer = Assert.Single(world.ValleyCast.AllDrawn, p => p.Id == "mercer");
            Assert.Equal("Captain Mercer", world.DisplayName("mercer"));
            Assert.Equal("garrison", mercer.Set);
            Assert.Equal("midnight", mercer.Livery);

            // 2. Redgate (Mercer & Maren) render through the shared ChaosPersonRenderer.
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
            Vector3 mercerView = world.Roster.StandingOf(world.People.Mercer).Feet + new Vector3(0f, 1.6f, 2f);
            PumpPublish(world, renderer, mercerView, expectedMinWearers: 2);
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.ActiveWearers >= 2, $"Expected Mercer & Maren active at Redgate, got {renderer.Stats.ActiveWearers}.");
            Assert.True(renderer.Stats.DrawnParts >= 4);

            // 3. Northbank (Bram & Osric) + Grain Convoy (Carter & Escort, starting out from Northbank) render through ChaosPersonRenderer.
            game.GoTo("northbank");
            world.Roster.Step(world.Clock.Now);
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Bram));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Osric));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Convoy.Carter));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Convoy.Escort));
            Vector3 bramView = world.Roster.StandingOf(world.People.Bram).Feet + new Vector3(0f, 1.6f, 2f);
            PumpPublish(world, renderer, bramView, expectedMinWearers: 4);
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.ActiveWearers >= 4, $"Expected Bram, Osric, Carter & Escort active at Northbank, got {renderer.Stats.ActiveWearers}.");

            // 4. Ridge Outriders (Vane & Tamsin) render through ChaosPersonRenderer when awake on the road beside Northbank.
            world.RoadBand.PlaceOnGrainRoad(alongMetres: 12.0, returning: false, now: world.Clock.Now);
            world.Convoy.Journeys.Step(0, ChaosWorld.ClockPace);
            world.Roster.Step(world.Clock.Now);
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.RoadBand.Leader));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.RoadBand.Scout));
            Vector3 vaneView = world.Roster.StandingOf(world.RoadBand.Leader).Feet + new Vector3(0f, 1.6f, 2f);
            PumpPublish(world, renderer, vaneView, expectedMinWearers: 6);
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.ActiveWearers >= 6, $"Expected Northbank + convoy + outriders active, got {renderer.Stats.ActiveWearers}.");

            // 5. Firing Range soldiers (East, Diagonal, Close) + Range Mage render from firing-range.json through ChaosPersonRenderer.
            game.GoTo("range");
            world.Mage.Start();
            world.Roster.Step(world.Clock.Now);
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Range.EastSoldier));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Range.DiagonalSoldier));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Range.CloseSoldier));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.Mage.Who));
            Vector3 rangeView = game.Player.Feet + Vector3.UnitY * 1.6f;
            PumpPublish(world, renderer, rangeView, expectedMinWearers: 4);
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.ActiveWearers >= 4, $"Expected all 4 range figures active, got {renderer.Stats.ActiveWearers}.");
            Assert.True(renderer.Stats.DrawnParts >= 12);

            // 6. Save/reload preserves ValleyDrawn looks across recipe changes, and RedrawPlace adopts new recipes on demand.
            ChaosSave save = world.Save();
            Assert.NotNull(save.ValleyDrawn);
            Assert.Equal(13, save.ValleyDrawn!.Count);

            string json = world.SaveJson();
            ChaosSave roundTripped = ChaosWorld.LoadJson(json);
            Assert.NotNull(roundTripped.ValleyDrawn);
            Assert.Equal(mercer, roundTripped.ValleyDrawn!.Single(p => p.Id == "mercer"));

            DrawnPerson savedMercer = mercer with { Name = "Captain Mercer (Veteran)", Colour = "madder" };
            DrawnPerson[] tweaked = [.. roundTripped.ValleyDrawn.Select(p => p.Id == "mercer" ? savedMercer : p)];
            ChaosSave modifiedSave = roundTripped with { ValleyDrawn = tweaked };

            using var restored = new ChaosWorld(engine, new Chaos.Player.PlayerTuning(), saved: modifiedSave, land: game.Country.Land);
            Assert.Equal("madder", restored.ValleyCast.DrawnOf("mercer")!.Colour);
            Assert.Equal("Captain Mercer (Veteran)", restored.DisplayName("mercer"));
            Assert.Contains("Captain Mercer (Veteran)", restored.People.SpeakLine("mercer", 0, 12 * 3600, 0));

            int redrawn = restored.ValleyCast.RedrawPlace("redgate");
            Assert.Equal(3, redrawn);
            Assert.Equal(mercer.Colour, restored.ValleyCast.DrawnOf("mercer")!.Colour);
            Assert.Equal("Captain Mercer", restored.DisplayName("mercer"));

            // 7. Cross into the Redgate Watchhouse (!IsOnValley) so Corporal Hale renders indoors via ChaosPersonRenderer too.
            game.GoTo("redgate");
            Vector3 doorInFront = world.Layout.WatchhouseDoor.At.Feet
                + RustyWorlds.Walking.Facing.Forward(world.Layout.WatchhouseDoor.At.Yaw) * 1.2f;
            game.Player.Place(world.Roster.InScene(ChaosMap.Redgate, doorInFront), yawDegrees: 0f, onFloor: true);
            game.Step(default, 1f / 60f);
            Assert.Null(world.UseThing(world.Layout.WatchhouseDoor.Id));
        });

        TestCrossings.WaitForCrossing(host, game!);

        host.Call(_ =>
        {
            try
            {
                ChaosWorld world = game!.World;
                game.Step(default, 1f / 60f);
                Assert.False(world.IsOnValley);
                Assert.Equal(ChaosMap.Watchhouse, world.PlayerSpot.Place);
                Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Hale));

                ChaosPersonRenderer renderer = world.EnsurePersonRenderer();
                Vector3 haleView = world.Roster.StandingOf(world.People.Hale).Feet + new Vector3(0f, 1.6f, 2f);
                for (int f = 0; f < 40; f++)
                {
                    world.Publish(viewerScenePos: haleView);
                    if (renderer.Stats.PendingWearers == 0 && renderer.Stats.ActiveWearers >= 1) break;
                }
                Assert.Equal(0, renderer.Stats.PendingWearers);
                Assert.Equal(1, renderer.Stats.ActiveWearers);
                Assert.True(renderer.Stats.DrawnParts >= 3);
            }
            finally
            {
                game?.Dispose();
            }
        });
    }

    [Fact]
    public void Place_file_additions_populate_existing_town_and_new_valley_site_through_roster_and_publish()
    {
        const string redgateWithExtra = """
        {
          "place": "redgate",
          "seed": 101,
          "people": "utilitarian",
          "allegiance": "crown",
          "guard": { "set": "garrison", "livery": "midnight", "allegiance": "crown" },
          "trades": { "townsfolk": 1 },
          "named": [
            { "id": "mercer", "name": "Captain Mercer", "trade": "guard_officer", "shift": "day", "frame": "m", "age": "older", "means": "comfortable" },
            { "id": "maren", "name": "Maren", "trade": "storekeeper", "frame": "f", "age": "adult", "means": "modest" },
            { "id": "hale", "name": "Corporal Hale", "trade": "gate_watch", "shift": "day", "frame": "m", "age": "adult", "means": "modest" }
          ]
        }
        """;

        const string millfordPlace = """
        {
          "place": "millford",
          "seed": 505,
          "people": "still_current",
          "allegiance": "still_current",
          "guard": { "set": "quay_guard", "livery": "deep-water", "allegiance": "still_current" },
          "trades": { "porter": 1 },
          "named": [
            { "id": "millford-keeper", "name": "Keeper Nori", "trade": "harbour_master", "frame": "f", "age": "older", "means": "comfortable" }
          ]
        }
        """;

        Dictionary<string, ReadOnlyMemory<byte>> overrides = new(StringComparer.Ordinal)
        {
            ["places/redgate.json"] = System.Text.Encoding.UTF8.GetBytes(redgateWithExtra),
            ["places/millford.json"] = System.Text.Encoding.UTF8.GetBytes(millfordPlace),
        };

        using var host = CountryWeaponInput.CreateHost(overrides);
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();

            ChaosWorld world = game.World;
            ChaosPersonRenderer renderer = world.EnsurePersonRenderer();

            // 1. Redgate keeps Mercer & Maren's special roles AND wakes + draws the file-added townsfolk through Roster and Publish.
            DrawnPerson extraRedgate = Assert.Single(world.ValleyCast.AllDrawn, p => p.Id.StartsWith("redgate/p-", StringComparison.Ordinal));
            ActorId extraId = world.Ledger.Know(ActorOrigin.Seeded(ChaosMap.Redgate, extraRedgate.Id));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Mercer));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(world.People.Maren));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(extraId));
            Assert.Equal(extraRedgate.Name, world.DisplayName(extraRedgate.Id));
            Assert.Equal("crown", world.SideOf(extraRedgate.Id));

            Vector3 redgateView = world.Roster.StandingOf(extraId).Feet + new Vector3(0f, 1.6f, 2f);
            for (int f = 0; f < 60; f++)
            {
                world.Publish(viewerScenePos: redgateView);
                if (renderer.Stats.PendingWearers == 0 && renderer.Stats.ActiveWearers >= 3) break;
            }
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.ActiveWearers >= 3, $"Expected Mercer, Maren, and extra Redgate townsfolk active, got {renderer.Stats.ActiveWearers}.");

            // 2. A brand-new place file for an existing valley site (Millford) populates the world Roster and renders through Publish with zero code changes.
            DrawnPerson keeper = Assert.Single(world.ValleyCast.AllDrawn, p => p.Id == "millford-keeper");
            DrawnPerson millfordPorter = Assert.Single(world.ValleyCast.AllDrawn, p => p.Id.StartsWith("millford/p-", StringComparison.Ordinal));
            ActorId keeperId = world.Ledger.Know(ActorOrigin.Seeded(ChaosMap.Valley, keeper.Id));
            ActorId porterId = world.Ledger.Know(ActorOrigin.Seeded(ChaosMap.Valley, millfordPorter.Id));

            game.GoTo("millford");
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(keeperId));
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(porterId));
            Assert.True(world.Roster.TryGet(keeperId, out Actor? keeperActor));
            Assert.Equal("still_current", keeperActor!.Get<Side>().Name);

            Vector3 millfordView = world.Roster.StandingOf(keeperId).Feet + new Vector3(0f, 1.6f, 2f);
            for (int f = 0; f < 60; f++)
            {
                world.Publish(viewerScenePos: millfordView);
                if (renderer.Stats.PendingWearers == 0 && renderer.Stats.ActiveWearers >= 2) break;
            }
            Assert.Equal(0, renderer.Stats.PendingWearers);
            Assert.True(renderer.Stats.ActiveWearers >= 2, $"Expected both Millford residents active through Publish, got {renderer.Stats.ActiveWearers}.");
            Assert.True(renderer.Stats.DrawnParts >= 6);
        });
    }

    [Fact]
    public void Valley_actor_allegiance_override_drives_gameplay_side_and_ownership_while_keeping_uniform_perception_separate()
    {
        const string northbankCrownEscort = """
        {
          "place": "northbank",
          "seed": 202,
          "people": "long_caravan",
          "allegiance": "guild",
          "guard": { "set": "wind_lancers", "livery": "storm-blue", "allegiance": "guild" },
          "trades": {},
          "named": [
            { "id": "bram", "name": "Factor Bram", "trade": "factor", "frame": "m", "age": "older", "means": "comfortable" },
            { "id": "osric", "name": "Osric", "trade": "storekeeper", "frame": "m", "age": "adult", "means": "modest" },
            { "id": "carter", "name": "Tomas the Carter", "trade": "carter", "frame": "m", "age": "adult", "means": "humble" },
            { "id": "escort-1", "name": "Guild Escort", "trade": "escort", "shift": "day", "allegiance": "crown", "frame": "m", "age": "adult", "means": "modest" }
          ]
        }
        """;

        Dictionary<string, ReadOnlyMemory<byte>> overrides = new(StringComparer.Ordinal)
        {
            ["places/northbank.json"] = System.Text.Encoding.UTF8.GetBytes(northbankCrownEscort),
        };

        using var host = CountryWeaponInput.CreateHost(overrides);
        host.Call(engine =>
        {
            using var game = ChaosProduct.CreateCountry(engine, seed: 7, includeTrees: false);
            game.Start();
            game.GoTo("northbank");

            ChaosWorld world = game.World;
            ActorId escort = world.Convoy.Escort;
            Assert.Equal(Presence.Awake, world.Roster.PresenceOf(escort));

            // 1. DrawnPerson keeps the wind_lancers / storm-blue uniform while carrying true allegiance "crown".
            DrawnPerson escortDrawn = world.ValleyCast.DrawnOf("escort-1")!;
            Assert.Equal("crown", escortDrawn.Allegiance);
            Assert.Equal("wind_lancers", escortDrawn.Set);
            Assert.Equal("storm-blue", escortDrawn.Livery);

            // 2. Gameplay Side (Make), SideOf, and wagon guild ownership all follow DrawnPerson.Allegiance ("crown"), NOT hardcoded IDs.
            Assert.Equal("crown", world.SideOf("escort-1"));
            Assert.True(world.Roster.TryGet(escort, out Actor? escortActor));
            Assert.Equal("crown", escortActor!.Get<Side>().Name);
            Assert.False(world.Ownership.IsTheirs(escort, ChaosOwnerRules.GuildOwner));
            Assert.True(world.Ownership.IsTheirs(world.Convoy.Carter, ChaosOwnerRules.GuildOwner));

            // 3. Uniform-based perception stays separate from true gameplay allegiance.
            Assert.Equal(PerceivedSide.OfSide("long_caravan"), world.EnsurePeopleCatalog().PerceivedSideOf(escortDrawn));
        });
    }
}
