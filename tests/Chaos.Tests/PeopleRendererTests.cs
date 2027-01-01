using System.Numerics;
using Chaos.Residents;
using Chaos.Residents.Core;
using Chaos.Towns;
using Chaos.World;

namespace Chaos.Tests;

public sealed class PeopleRendererTests
{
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
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos.Catalog,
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
            Assert.True(s.FirstAppearMs > 0.0);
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
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos.Catalog,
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
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos.Catalog,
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
            using ChaosPersonRenderer renderer = new(engine, boxes, chaos.Catalog,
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
                using ChaosPersonRenderer r2 = new(engine, boxes2, chaos.Catalog,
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
}
