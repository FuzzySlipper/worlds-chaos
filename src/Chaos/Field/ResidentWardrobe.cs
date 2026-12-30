using System.Text.Json;
using Rusty.Engine;

namespace Chaos.Field;

// One fitted model includes a cut, a head and its moving lids. A resident
// can change eye paint without a new copy of any of those assets.
internal sealed record ResidentFit(string Trade, string Eyes, float[] Hair);
internal sealed record ResidentWardrobe(Dictionary<string, string[]> Eyes, Dictionary<string, ResidentFit> Fits)
{
    internal static ResidentWardrobe Load(IEngineContext engine)
    {
        using var source = engine.Content.OpenReference(new("atelier/wardrobe.json"));
        uint length = (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength;
        return JsonSerializer.Deserialize<ResidentWardrobe>(
            engine.Content.ReadBytes(new(source, 0, length)).Span, JsonSerializerOptions.Web)!;
    }

    // The same kind of keyed draw as CottageRules.Pick. Reordering the
    // cards or changing a trade cannot change the eyes of a generated actor.
    internal string PickEyes(ulong seed, ulong person)
    {
        ulong Score(string id)
        {
            ulong h = seed ^ (person * 0x9E3779B97F4A7C15UL) ^ 0x65796573UL;
            foreach (char c in id) h = (h ^ c) * 1099511628211UL;
            h = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
            h = (h ^ (h >> 27)) * 0x94d049bb133111ebUL;
            return h ^ (h >> 31);
        }
        return Eyes.Keys.MaxBy(Score)!;
    }
}
