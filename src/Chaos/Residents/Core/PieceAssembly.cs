namespace Chaos.Residents.Core;

/// <summary>Distance level-of-detail tier for a piece-assembled person.</summary>
public enum PersonLod
{
    Near,
    Far,
}

/// <summary>Named skinned piece slot on a multi-part person assembly.</summary>
public enum PersonPieceSlot
{
    Coat = 0,
    Head = 1,
    Hair = 2,
    Beard = 3,
    Hat = 4,
    Crest = 5,
    Footwear = 6,
    Ornament = 7,
}

/// <summary>
/// Tuning for near/far LOD hysteresis, draw culling, and on-demand piece opening budget.
/// </summary>
public sealed record PersonLodTuning(
    float FarEnterMetres = 22.0f,
    float FarLeaveMetres = 19.0f,
    float CullMetres = 115.0f,
    int MaxOpensPerFrame = 2);

/// <summary>One shared skinned piece required to draw a person at a given <see cref="PersonLod"/>.</summary>
public sealed record PieceSpec(
    PersonPieceSlot Slot,
    string MeshPath,
    string AppearanceKey,
    string[] MorphTargets);

/// <summary>Complete, Engine-free piece plan for one <see cref="DrawnPerson"/> at one <see cref="PersonLod"/>.</summary>
public sealed record PersonAssemblyPlan(
    PersonLod Lod,
    float Scale,
    PieceSpec[] Pieces);

/// <summary>Live sharing, streaming, and LOD metrics reported by a piece-based person renderer.</summary>
public readonly record struct PersonRenderStats(
    int ActiveWearers,
    int NearWearers,
    int FarWearers,
    int DrawnParts,
    int DistinctMeshesLoaded,
    int DistinctTexturesLoaded,
    int DistinctMaterialsCreated,
    int DistinctAppearancesCreated,
    long LoadedAssetBytes,
    double FirstPublishedMs,
    double AllPublishedMs,
    ulong FirstPublishedStep,
    ulong AllPublishedStep,
    int PendingWearers);

/// <summary>
/// Game-agnostic planner for piece-assembled people: selects near/far LOD with hysteresis,
/// builds deduplicated piece and appearance keys so wearers share meshes, textures, materials,
/// and appearances, and collects unique on-demand asset paths for trickle preloading.
/// Knows no Chaos-specific names or Engine types.
/// </summary>
public static class PieceAssemblyPlanner
{
    public const int MaxPartsPerPerson = 8;

    /// <summary>
    /// Selects <see cref="PersonLod.Near"/>, <see cref="PersonLod.Far"/>, or <see langword="null"/> (culled)
    /// using hysteresis so wearers never flicker across the near/far boundary.
    /// </summary>
    public static PersonLod? ChooseLod(PersonLod? current, float distanceSquared, PersonLodTuning tuning)
    {
        if (distanceSquared > tuning.CullMetres * tuning.CullMetres)
            return null;

        float threshold = current == PersonLod.Far ? tuning.FarLeaveMetres : tuning.FarEnterMetres;
        return distanceSquared <= threshold * threshold ? PersonLod.Near : PersonLod.Far;
    }

    /// <summary>
    /// Computes the exact shared pieces and morph targets for <paramref name="person"/> at <paramref name="lod"/>.
    /// Near draws full face, hair, coat, beard, and hat. Far preserves the coat outline and colours, head
    /// silhouette, and hat (dropping beard and dropping hair whenever covered by a hat, plus disabling blink/IK).
    /// </summary>
    public static PersonAssemblyPlan Plan(
        WardrobeCatalog catalog,
        WardrobeAssetLayout layout,
        DrawnPerson person,
        PersonLod lod)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(person);

        CutSpec cut = catalog.Cuts[person.Cut];
        FaceSpec face = catalog.Faces[person.Face];
        HatSpec? hat = person.Hat == "none" ? null : catalog.Hats[person.Hat];

        List<PieceSpec> pieces = new(MaxPartsPerPerson);

        // 1. Coat + body below collar (always present, near and far).
        string coatMesh = layout.CutModel(person.Cut);
        string coatKey = $"coat:{person.Cut}|{person.Colour}|{face.Skin}";
        pieces.Add(new PieceSpec(PersonPieceSlot.Coat, coatMesh, coatKey, [person.Build]));

        // 2. Head + eyes (always present so face/neck silhouette stays solid from afar).
        string headMesh = layout.FaceModel(person.Face);
        string headKey = $"head:{person.Face}|{person.Eyes}";
        pieces.Add(new PieceSpec(PersonPieceSlot.Head, headMesh, headKey, []));

        // 3. Hair (always near; kept far only if bare-headed so hatless wearers never turn bald at 22 m).
        bool includeHair = lod == PersonLod.Near || hat is null;
        if (includeHair)
        {
            string hairMesh = layout.HairModel(person.Face, person.Hair);
            string hairKey = $"hair:{person.Face}|{person.Hair}|{person.Ink}";
            List<string> hairMorphs = [person.Build];
            if (hat?.Fit == "block") hairMorphs.Add("hat-seat");
            if (cut.BoundLegs) hairMorphs.Add("jacket");
            pieces.Add(new PieceSpec(PersonPieceSlot.Hair, hairMesh, hairKey, [.. hairMorphs]));
        }

        // 4. Beard (near only — drops cleanly at far distance).
        if (lod == PersonLod.Near && person.Beard != "none")
        {
            string beardMesh = layout.BeardModel(person.Beard);
            string beardKey = $"beard:{person.Beard}|{person.Face}|{person.Ink}|{face.Skin}";
            pieces.Add(new PieceSpec(PersonPieceSlot.Beard, beardMesh, beardKey, [person.Face]));
        }

        // 5. Hat (always present near and far so silhouette and faction headwear remain legible at distance).
        if (hat is not null)
        {
            string hatMesh = layout.HatModel(person.Hat);
            string hatKey = hat.Uniform
                ? $"hat-u:{person.Hat}|{person.Colour}"
                : $"hat:{person.Hat}";
            string hatMorph = hat.Fit == "sewn" ? $"{person.Face}-{person.Hair}" : person.Face;
            pieces.Add(new PieceSpec(PersonPieceSlot.Hat, hatMesh, hatKey, [hatMorph]));
        }

        // Apply fitted extras before collecting preload paths or caching appearances.
        layout.FitPieces?.Invoke(person, cut, pieces);
        return new PersonAssemblyPlan(lod, person.Scale, [.. pieces]);
    }

    /// <summary>
    /// Collects the deduplicated mesh paths needed for a set of <paramref name="people"/> in deterministic preload order:
    /// far-visible pieces (coats, heads, hats) first so wearers appear quickly from afar, then near-only hair and beards.
    /// </summary>
    public static string[] CollectPreloadMeshes(
        WardrobeCatalog catalog,
        WardrobeAssetLayout layout,
        IEnumerable<DrawnPerson> people)
    {
        HashSet<string> farMeshes = new(StringComparer.Ordinal);
        HashSet<string> nearOnlyMeshes = new(StringComparer.Ordinal);

        foreach (DrawnPerson person in people)
        {
            PersonAssemblyPlan farPlan = Plan(catalog, layout, person, PersonLod.Far);
            foreach (PieceSpec piece in farPlan.Pieces)
                farMeshes.Add(piece.MeshPath);

            PersonAssemblyPlan nearPlan = Plan(catalog, layout, person, PersonLod.Near);
            foreach (PieceSpec piece in nearPlan.Pieces)
                if (!farMeshes.Contains(piece.MeshPath))
                    nearOnlyMeshes.Add(piece.MeshPath);
        }

        List<string> ordered = new(farMeshes.Count + nearOnlyMeshes.Count);
        ordered.AddRange(farMeshes.OrderBy(p => p, StringComparer.Ordinal));
        ordered.AddRange(nearOnlyMeshes.OrderBy(p => p, StringComparer.Ordinal));
        return [.. ordered];
    }
}
