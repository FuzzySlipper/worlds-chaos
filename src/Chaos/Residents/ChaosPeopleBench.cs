using System.Globalization;
using System.Numerics;
using Chaos.Land;
using RustyWorlds.Residents;
using Chaos.Towns;
using Chaos.Voxels;
using Rusty.Engine;

namespace Chaos.Residents;

/// <summary>
/// Opt-in street crowd benchmark harness for <see cref="ChaosPersonRenderer"/>: spawns 20, 50, or 100
/// recipe-drawn residents along a real street in front of the player camera so frame time, distinct meshes,
/// memory, near/far LOD mix, and first-appearance latency can be measured cleanly on desktop.
/// </summary>
internal sealed class ChaosPeopleBench
{
    private const ulong BenchKeyOffset = 10_000UL;

    private readonly record struct BenchActor(
        ulong Key,
        DrawnPerson Person,
        double BaseWorldX,
        double BaseWorldZ,
        float BaseYaw,
        float PaceSpan,
        float PaceSpeed,
        float PhaseOffset);

    private readonly List<BenchActor> actors = [];
    private string mode = "street";

    internal int Count => actors.Count;
    internal string Mode => mode;

    internal void Clear()
    {
        actors.Clear();
        mode = "off";
    }

    /// <summary>
    /// Populates <paramref name="count"/> recipe-generated Winter Porte residents + guards + outsiders
    /// in a realistic street formation stretching forward from <paramref name="anchorWorld"/> along <paramref name="forward"/>.
    /// </summary>
    internal string Spawn(
        ChaosPeopleCatalog catalog,
        PlacePeopleSpec basePlace,
        ChaosPersonRenderer renderer,
        Vector3 anchorWorld,
        Vector3 forward,
        int count,
        string lodMode)
    {
        // The existing street timing includes drawing the roster from its recipes.
        Begin(renderer, lodMode);
        if (count <= 0)
            return "People street benchmark cleared (0 wearers).";

        // Start from Winter Porte's 20 named residents and add realistic counted trades to reach count.
        int extra = Math.Max(0, count - (basePlace.Named?.Length ?? 0));
        Dictionary<string, int> trades = new(StringComparer.Ordinal);
        if (extra > 0)
        {
            int guards = Math.Max(2, extra / 6);
            int porters = Math.Max(1, extra / 4);
            int hawkers = Math.Max(1, extra / 4);
            int crafters = Math.Max(1, extra / 6);
            int townsfolk = Math.Max(0, extra - guards - porters - hawkers - crafters);
            trades["gate_watch"] = guards;
            trades["porter"] = porters;
            trades["market_hawker"] = hawkers;
            trades["weaver"] = crafters;
            if (townsfolk > 0) trades["townsfolk"] = townsfolk;
        }

        PlacePeopleSpec crowdPlace = basePlace with { Trades = trades };
        IReadOnlyList<DrawnPerson> generated = PlacePeopleGenerator.Generate(catalog.Catalog, crowdPlace);
        int actual = Math.Min(count, generated.Count);

        Arrange(generated, actual, anchorWorld, forward);
        return FormattableString.Invariant(
            $"People street benchmark active: {actual} wearers ({lodMode} mode) from {basePlace.Place} recipes.");
    }

    private void Begin(ChaosPersonRenderer renderer, string lodMode)
    {
        actors.Clear();
        mode = lodMode;
        renderer.ForcedLod = lodMode switch
        {
            "near" => PersonLod.Near,
            "far" => PersonLod.Far,
            _ => null,
        };
        renderer.BeginBatchTiming();
    }

    // Show the exact household, including its counted trades. Keep the line
    // still so that a resident can be inspected at conversation distance.
    internal void Preview(ChaosPersonRenderer renderer, IReadOnlyList<DrawnPerson> residents,
        Vector3 anchorWorld, Vector3 forward)
    {
        Begin(renderer, "place");
        Arrange(residents, residents.Count, anchorWorld, forward);
    }

    private void Arrange(IReadOnlyList<DrawnPerson> generated, int actual, Vector3 anchorWorld, Vector3 forward)
    {
        bool preview = mode == "place";

        Vector2 fwd = new(forward.X, forward.Z);
        if (fwd.LengthSquared() < 1e-4f) fwd = new(0f, -1f);
        else fwd = Vector2.Normalize(fwd);
        Vector2 right = new(-fwd.Y, fwd.X);

        // Arrange in a 4-across street column from 4.5 m out to ~45 m so a natural mix of Near (<22 m)
        // and Far (>=22 m) wearers fills the street view, with half gently strolling along the lane.
        int columns = preview ? Math.Min(6, actual) : 4;
        float startDist = actual == 1 && preview ? .95f : mode == "far" ? 26.0f : 4.5f;
        float rowSpacing = preview ? 1.1f : mode == "near" ? 1.35f : 1.75f;
        float colSpacing = preview ? 1.09f : 1.65f;

        for (int i = 0; i < actual; i++)
        {
            int row = i / columns;
            int col = i % columns;
            float along = startDist + row * rowSpacing + (col % 2 == 0 ? 0 : preview ? .18f : .45f);
            float across = (col - (columns - 1) * .5f) * colSpacing;
            // Keep a gap between adjacent faces for the next row from the original viewpoint.
            if (preview && actual > columns)
                across = (across + (row % 2 == 1 ? .25f : -.25f) * colSpacing) * along / startDist;
            double wx = anchorWorld.X + fwd.X * along + right.X * across;
            double wz = anchorWorld.Z + fwd.Y * along + right.Y * across;
            float yaw = MathF.Atan2(-fwd.X, fwd.Y);
            yaw += preview ? MathF.Atan2(across, along) : i % 3 == 0 ? .35f : i % 3 == 1 ? -.35f : 0f;
            bool strolls = !preview && i % 2 == 0;
            actors.Add(new BenchActor(
                Key: BenchKeyOffset + (ulong)i,
                Person: generated[i],
                BaseWorldX: wx,
                BaseWorldZ: wz,
                BaseYaw: yaw,
                PaceSpan: strolls ? 2.4f : 0f,
                PaceSpeed: strolls ? 0.45f + (i % 5) * 0.08f : 0f,
                PhaseOffset: i * 0.73f));
        }
    }

    internal void Draw(ChaosPersonRenderer renderer, ChaosVoxelCountry? country, double playedSeconds, float fallbackGroundY)
    {
        if (actors.Count == 0) return;

        for (int i = 0; i < actors.Count; i++)
        {
            BenchActor a = actors[i];
            double wx = a.BaseWorldX;
            double wz = a.BaseWorldZ;
            float yaw = a.BaseYaw;
            PersonMove move = PersonMove.Stand;

            if (a.PaceSpan > 0f)
            {
                float wave = MathF.Sin((float)(playedSeconds * a.PaceSpeed + a.PhaseOffset));
                float vel = MathF.Cos((float)(playedSeconds * a.PaceSpeed + a.PhaseOffset));
                double dx = -MathF.Sin(a.BaseYaw) * wave * a.PaceSpan;
                double dz = -MathF.Cos(a.BaseYaw) * wave * a.PaceSpan;
                wx += dx;
                wz += dz;
                if (vel < 0f) yaw += MathF.PI;
                move = PersonMove.Walk;
            }

            Vector3 feet;
            if (country is not null)
            {
                float wy = (float)ChaosVoxelPitch.Snap(country.Land.StandHeightAt(wx, wz), ChaosVoxelPitch.Medium);
                // Inside a settled block the paving sits above the raw land.
                // Stand on the same terrace as the fitting room and the player.
                var town = country.ValleyTown;
                var site = town.Site;
                double x = wx - site.Origin.X, z = wz - site.Origin.Z;
                if (mode == "place" && !town.Suppressed && x >= 0 && x < site.Width && z >= 0 && z < site.Depth)
                    wy = site.RowFloors[(int)(z / site.Side)];
                feet = country.LocalFromWorld(wx, wy, wz);
            }
            else
            {
                feet = new Vector3((float)wx, fallbackGroundY, (float)wz);
            }

            renderer.Show(a.Key, a.Person, move, feet, yaw, playedSeconds);
        }
    }

    internal string FormatStats(ChaosPersonRenderer renderer)
    {
        PersonRenderStats s = renderer.Stats;
        double mb = s.LoadedAssetBytes / (1024.0 * 1024.0);
        return string.Create(CultureInfo.InvariantCulture,
            $"people.bench mode={mode} | wearers={s.ActiveWearers} (near={s.NearWearers}, far={s.FarWearers}, pending={s.PendingWearers}) | parts={s.DrawnParts} | meshes={s.DistinctMeshesLoaded} | textures={s.DistinctTexturesLoaded} | materials={s.DistinctMaterialsCreated} | appearances={s.DistinctAppearancesCreated} | loaded={mb:F1} MiB | firstPublished={s.FirstPublishedMs:F1} ms (step {s.FirstPublishedStep}) | allPublished={s.AllPublishedMs:F1} ms (step {s.AllPublishedStep})");
    }
}
