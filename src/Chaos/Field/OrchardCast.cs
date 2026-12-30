using System.Text.Json;
using Rusty.Engine;

namespace Chaos.Field;

// A face and a cut meet at the same frame's collar. Hair is fitted to
// the individual skull. The skin on exposed hands follows the face.
internal sealed record OrchardJob(string Id, string Trade, string Frame, string[] Cuts, string[] Colours);
internal sealed record OrchardHead(string Frame, string Skin, string[] Hair, string[] Inks);
internal sealed record OrchardCut(string Frame, string Label, string Base);
internal sealed record OrchardEdit(string? Face = null, string? Hair = null, string? Ink = null,
    string? Cut = null, string? Colour = null, string? Eyes = null, int? Height = null);
internal sealed record OrchardLook(string Name, string Trade, string Face, string Hair, string Ink,
    string Cut, string Colour, string Eyes, int Height, bool Female)
{
    public float Scale => Height / (Female ? 159f : 175f);
    public string Description => $"{Name} · {Trade} · {Face}/{Hair}/{Ink} · {Cut}/{Colour} · {Eyes} · {Height} cm";
}

internal sealed record OrchardCast(uint Seed, OrchardJob[] People, Dictionary<string, OrchardHead> Faces,
    Dictionary<string, OrchardCut> Cuts, Dictionary<string, string> Inks, Dictionary<string, string[]> Colours,
    Dictionary<string, OrchardEdit> Edits)
{
    internal static OrchardCast Load(IEngineContext engine)
    {
        using var source = engine.Content.OpenReference(new("atelier/village/roster.json"));
        uint length = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
        return JsonSerializer.Deserialize<OrchardCast>(
            engine.Content.ReadBytes(new(source, 0, length)).Span, JsonSerializerOptions.Web)!;
    }

    // Same unsigned draw as the Wardrobe preview. Independent named draws
    // let a change of coat leave every face, height and eye colour alone.
    internal OrchardLook[] Dress(uint seed, ResidentWardrobe book)
    {
        uint Rank(string name)
        {
            uint h = seed ^ 2166136261;
            foreach (char c in name) h = (h ^ c) * 16777619;
            h = (h ^ (h >> 16)) * 0x7feb352d;
            h = (h ^ (h >> 15)) * 0x846ca68b;
            return h ^ (h >> 16);
        }

        // Reserve pinned identities before drawing without replacement.
        var worn = Edits.Values.Select(e => e.Face).ToHashSet();
        var used = Edits.Values.Select(e => e.Cut).ToHashSet();
        var cast = new List<OrchardLook>();
        foreach (var job in People.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            var edit = Edits.GetValueOrDefault(job.Id);
            string Pick(string part, IEnumerable<string> choices, HashSet<string?>? taken = null) =>
                choices.OrderBy(key => taken?.Contains(key) ?? false)
                    .ThenBy(key => Rank($"{job.Id}/{part}/{key}")).ThenBy(key => key, StringComparer.Ordinal).First();
            var faces = Faces.Keys.Where(f => Faces[f].Frame == job.Frame);
            string face = edit?.Face ?? Pick("face", faces, worn);
            worn.Add(face);
            var head = Faces[face];
            string cut = edit?.Cut ?? Pick("cut", job.Cuts, used);
            used.Add(cut);
            bool female = job.Frame == "f";
            cast.Add(new(job.Id, job.Trade, face, edit?.Hair ?? Pick("hair", head.Hair),
                edit?.Ink ?? Pick("ink", head.Inks), cut, edit?.Colour ?? Pick("colour", job.Colours),
                edit?.Eyes ?? Pick("eyes", book.Eyes.Keys),
                edit?.Height ?? (female ? 155 : 166) + (int)(Rank(job.Id + "/height") % 19), female));
        }
        return People.Select(job => cast.First(look => look.Name == job.Id)).ToArray();
    }
}
