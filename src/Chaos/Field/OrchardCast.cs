using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Rusty.Engine;

namespace Chaos.Field;

// A face and a cut meet at the same frame's collar. Hair is fitted to
// the individual skull. The skin on exposed hands follows the face.
internal sealed record OrchardJob(string Id, string Trade, string Frame, string[] Cuts, string[] Colours, string[] Hats);
internal sealed record TownDress(string Label, string District, Dictionary<string, TownRole> Roles, Dictionary<string, OrchardEdit> Edits,
    string? Livery = null, string[]? Liveries = null);
internal sealed record TownRole(string Trade, string[] Cuts, string[] Hats, string[]? Colours = null);
// An extra fitting borrows roles, never a population identity, from a town.
internal sealed record WardrobeFitting(string Label, string Source, Dictionary<string, string> Slots,
    Dictionary<string, OrchardEdit> Edits, string? Livery = null);
internal sealed record OrchardHead(string Frame, string Skin, string[] Hair, string[] Inks);
internal sealed record Fleece(string Skin, string Ink, string[] Faces);
internal sealed record RiverPaint(string Skin, string Ink, string[] Eye, string[] Faces);
internal sealed record PorcelainGlaze(string Skin, string[] Faces, int Weight = 1);
internal sealed record OrchardHat(string Frame, string Label, string Fit, float Shade, bool Uniform = false);
internal sealed record OrchardCut(string Frame, string Label, string Base, string? Pattern = null, bool Uniform = false,
    string Trims = "trims", bool Panel = false, bool BoundLegs = false, string Shoes = "caravan");
internal sealed record OrchardBuild(string Key, string Name);
internal sealed record OrchardFrame(float StatureM, OrchardBuild[] Builds);
internal sealed record OrchardEdit(string? Face = null, string? Hair = null, string? Ink = null,
    string? Cut = null, string? Colour = null, string? Eyes = null, int? Height = null,
    string? Build = null, string? Beard = null, string? Hat = null);
internal sealed record OrchardLook(string Name, string Trade, string Face, string Hair, string Ink,
    string Cut, string Colour, string Eyes, int Height, bool Female, string Build, string Beard, float StatureM,
    string Hat, bool Skeletal = false, string? Rank = null, string? Glaze = null, string? Tide = null,
    string? Horns = null, string? Fleece = null, bool Listening = false, bool TallNeck = false,
    string? Shoes = null, string Nails = "horn", string? Working = null, bool Reading = false)
{
    internal string WorkingFace => Horns == null ? Face : "wind-" + Face;
    internal string Kit => Cut is "parasol" or "rose-fan" ? Cut : Female ? "f" : "m";
    public float Scale => Skeletal ? 1 : Height / (100 * StatureM);
    public string Description => Skeletal
        ? $"{Name} · {Trade} · {Cut}/{Colour} · {Height} cm · {Hat}"
        : $"{Name} · {Trade} · {Face}/{Hair}/{Ink} · {Cut}/{Colour} · {Eyes} · {Height} cm · {Build} · {Beard} · {Hat}"
            + (Glaze == null ? "" : $" · {Glaze} porcelain")
            + (Tide == null ? "" : $" · {Tide} tide")
            + (Horns == null ? "" : $" · {Fleece} with {Horns} horns · {Shoes ?? "by trade"} boots · {Nails} nails") + (TallNeck ? " · long neck" : "")
            + (Working == null ? "" : $" · trace of {Working}");
}

internal sealed record OrchardCast(uint Seed, OrchardJob[] People, Dictionary<string, OrchardHead> Faces,
    Dictionary<string, OrchardCut> Cuts, Dictionary<string, string> Inks, Dictionary<string, string[]> Colours,
    Dictionary<string, OrchardEdit> Edits, Dictionary<string, int> BodyWeights, Dictionary<string, int> Grooming,
    Dictionary<string, OrchardHat> Hats, Dictionary<string, TownDress> Sets, Dictionary<string, PorcelainGlaze> Porcelain)
{
    internal Dictionary<string, OrchardFrame> Frames { get; private init; } = [];
    public Dictionary<string, Dictionary<string, double>> AncestryWeights { get; init; } = [];
    public Dictionary<string, Fleece> Fleeces { get; init; } = [];
    public Dictionary<string, string[]> Horns { get; init; } = [];
    public Dictionary<string, string[]> Workings { get; init; } = [];
    public Dictionary<string, Dictionary<string, double>> WorkingWeights { get; init; } = [];
    public Dictionary<string, RiverPaint> Soundings { get; init; } = [];
    public Dictionary<string, WardrobeFitting> Fittings { get; init; } = [];

    internal TownDress? Fitting(string key)
    {
        if (!Fittings.TryGetValue(key, out var fitting)) return Sets.GetValueOrDefault(key);
        var source = Sets[fitting.Source];
        return source with
        {
            Label = fitting.Label, Edits = fitting.Edits, Livery = fitting.Livery ?? source.Livery,
            Roles = fitting.Slots.ToDictionary(p => p.Key, p => source.Roles[p.Value])
        };
    }

    private static T Read<T>(IEngineContext engine, string file, JsonTypeInfo<T> typeInfo)
    {
        using var source = engine.Content.OpenReference(new($"atelier/village/{file}.json"));
        uint length = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
        return JsonSerializer.Deserialize(
            engine.Content.ReadBytes(new(source, 0, length)).Span, typeInfo)!;
    }

    internal static OrchardCast Load(IEngineContext engine) =>
        Read(engine, "roster", ChaosWebJson.Default.OrchardCast) with
        {
            Frames = Read(engine, "bodies", ChaosWebJson.Default.DictionaryStringOrchardFrame)
        };

    // The operator's pre-fitted uniform and headwear use the same adult bind
    // frame as the living. These choices never enter the town's random draw.
    internal sealed record Operator(string Name, string Trade, string Cut, string Colour, string Face,
        string Build, string? Hat);

    internal sealed record Soldier(string Name, string Trade, string Rank, string Cut, string Face);

    internal OrchardLook[] Reserve(IEngineContext engine, string issue) =>
        Read(engine, "operator/reserve", ChaosWebJson.Default.SoldierArray).Select(p => new OrchardLook(p.Name, p.Trade, p.Face,
            "none", "none", p.Cut, issue, "none", (int)MathF.Round(100 * Frames["m"].StatureM), false,
            "m-regular", "none", Frames["m"].StatureM, "none", Skeletal: true, Rank: p.Rank)).ToArray();

    internal OrchardLook[] SecondShift(IEngineContext engine) =>
        Read(engine, "operator/shift", ChaosWebJson.Default.OperatorArray).Select(p => new OrchardLook(p.Name, p.Trade, p.Face,
            "none", "none", p.Cut, p.Colour, "none", (int)MathF.Round(100 * Frames["m"].StatureM), false, p.Build, "none", Frames["m"].StatureM,
            p.Hat ?? "none", Skeletal: true)).ToArray();

    // Same unsigned draw as the Wardrobe preview. Independent named draws
    // let a change of coat leave every face, height and eye colour alone.
    internal OrchardLook[] Dress(uint seed, ResidentWardrobe book, TownDress? town = null, string? glaze = null)
    {
        uint Rank(string name)
        {
            uint h = seed ^ 2166136261;
            foreach (char c in name) h = (h ^ c) * 16777619;
            h = (h ^ (h >> 16)) * 0x7feb352d;
            h = (h ^ (h >> 15)) * 0x846ca68b;
            return h ^ (h >> 16);
        }
        string Weighted(string channel, string? pin, string[] keys, Dictionary<string, int> weights)
        {
            if (pin != null && keys.Contains(pin)) return pin;
            int Weight(string key) => Math.Max(0, weights.GetValueOrDefault(key, 1));
            int total = keys.Sum(Weight);
            if (total == 0) return keys[0];
            int roll = (int)(Rank(channel) % (uint)total);
            foreach (var key in keys)
                if ((roll -= Weight(key)) < 0) return key;
            return keys[0];
        }

        var builds = Frames.ToDictionary(f => f.Key, f => f.Value.Builds.Select(b => b.Key).ToArray());
        var beards = Grooming.Keys.Order(StringComparer.Ordinal).ToArray();

        // Reserve pinned identities before drawing without replacement.
        var worn = Edits.Values.Select(e => e.Face).ToHashSet();
        var clothes = town?.Edits ?? Edits;
        var used = clothes.Values.Select(e => e.Cut).ToHashSet();
        var cast = new Dictionary<string, OrchardLook>();
        foreach (var job in People.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            var edit = Edits.GetValueOrDefault(job.Id);
            string Pick(string part, IEnumerable<string> choices, HashSet<string?>? taken = null) =>
                choices.OrderBy(key => taken?.Contains(key) ?? false)
                    .ThenBy(key => Rank($"{job.Id}/{part}/{key}")).ThenBy(key => key, StringComparer.Ordinal).First();
            var faces = Faces.Keys.Where(f => Faces[f].Frame == job.Frame);
            string face = edit?.Face ?? Pick("face", faces, worn);
            worn.Add(face);
            // Reserve every head before skipping a job. A four-person
            // uniform fitting must retain the faces of the full cast.
            var role = town?.Roles.GetValueOrDefault(job.Id);
            if (town != null && role == null) continue;
            var outfit = clothes.GetValueOrDefault(job.Id);
            var head = Faces[face];
            string cut = outfit?.Cut ?? Pick("cut", role?.Cuts ?? job.Cuts, used);
            used.Add(cut);
            var hats = role?.Hats ?? job.Hats;
            bool female = job.Frame == "f";
            cast[job.Id] = new(job.Id, role?.Trade ?? job.Trade, face, edit?.Hair ?? Pick("hair", head.Hair),
                edit?.Ink ?? Pick("ink", head.Inks), cut, town?.Livery ?? outfit?.Colour ?? Pick("colour", role?.Colours ?? job.Colours),
                edit?.Eyes ?? Pick("eyes", book.Eyes.Keys),
                edit?.Height ?? (female ? 155 : 166) + (int)(Rank(job.Id + "/height") % 19), female,
                Weighted(job.Id + "/body-shape", edit?.Build, builds[job.Frame], BodyWeights),
                female ? "none" : Weighted(job.Id + "/facial", edit?.Beard, beards, Grooming),
                Frames[job.Frame].StatureM, outfit?.Hat ?? hats[Rank(job.Id + "/hat") % hats.Length],
                Glaze: glaze == "mixed" ? Porcelain.FirstOrDefault(p => p.Value.Faces.Contains(face)).Key : glaze);
        }
        return People.Where(job => cast.ContainsKey(job.Id)).Select(job => cast[job.Id]).ToArray();
    }
}
