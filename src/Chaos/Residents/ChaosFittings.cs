using RustyWorlds.Residents;

namespace Chaos.Residents;

// Only the affected material keys change. Two readers can share the same
// bonnet, hair and cut mesh without sharing a star on the back of the hand.
internal static class ChaosFittings
{
    internal const string Wind = "atelier/village/wind/";
    internal const string Soundings = "atelier/village/soundings/";

    internal static void Apply(DrawnPerson p, CutSpec cut, PersonLod _, List<PieceSpec> pieces)
    {
        string? glaze = p.Glaze();
        string? tide = p.Tide();
        string? horns = p.Horns();
        string? fleece = p.Fleece();
        string? working = p.Working();
        string? finish = glaze ?? tide ?? fleece;
        bool stars = working == "stars";
        bool marked = stars || working == "eclipse";
        bool horned = horns != null;
        string tone = finish == null ? "" : $"|{p.Ancestry}:{finish}";
        for (int i = 0; i < pieces.Count; i++)
        {
            PieceSpec part = pieces[i];
            pieces[i] = part.Slot switch
            {
                PersonPieceSlot.Head => part with
                {
                    MeshPath = horned ? $"{Wind}{p.Face}.glb" : part.MeshPath,
                    AppearanceKey = part.AppearanceKey + tone + (marked ? "|" + working : "")
                },
                PersonPieceSlot.Coat => part with { AppearanceKey = part.AppearanceKey + tone + (stars ? "|stars" : "") },
                PersonPieceSlot.Beard => part with { AppearanceKey = part.AppearanceKey + tone },
                PersonPieceSlot.Hair => part with
                {
                    AppearanceKey = part.AppearanceKey + (tide != null || horned ? tone : ""),
                    MorphTargets = cut.Trims is "canal" or "road" or "strand" && !part.MorphTargets.Contains("jacket")
                        ? [.. part.MorphTargets, "jacket"] : part.MorphTargets
                },
                PersonPieceSlot.Hat when horned => part with { MorphTargets = [.. part.MorphTargets, "horn-seat"] },
                _ => part
            };
        }

        if (tide != null)
            pieces.Add(new(PersonPieceSlot.Crest, $"{Soundings}fans-{p.Frame}.glb", $"fans:{tide}", []));
        if (horned)
        {
            string kit = ChaosPeopleCatalog.Fit(p).Kit;
            pieces.Add(new(PersonPieceSlot.Crest, $"{Wind}{horns}-{p.Frame}.glb", $"horns:{horns}", []));
            pieces.Add(new(PersonPieceSlot.Footwear, $"{Wind}kit-{kit}.glb", $"boots:{cut.Shoes}",
                cut.Shoes == "festival" ? [p.Build, "curl"] : [p.Build]));
        }
        if (working == "wanderer")
            pieces.Add(new(PersonPieceSlot.Ornament, $"{ChaosPeopleCatalog.Hours}sun-{p.Frame}.glb", "sun", []));
    }
}
