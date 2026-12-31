namespace Chaos.Residents.Core;

/// <summary>
/// Stateless per-candidate keyed draw primitives.
/// Every choice is scored independently from <c>(seed, personId, part, candidateKey)</c> —
/// never from a shared sequential RNG stream or list-index modulo — so inserting a resident
/// anywhere in a place file changes nobody else, and adding a candidate (such as a new hat)
/// changes only persons whose newly scored candidate beats their previous winner.
/// </summary>
public static class KeyedDraw
{
    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;
    private const double InvTwoPow53 = 1.0 / (1UL << 53);

    /// <summary>
    /// Deterministic 64-bit hash over <c>(seed, personId, part, candidateKey)</c>.
    /// Uses length/delimiter separation so adjacent strings never alias.
    /// </summary>
    public static ulong Hash(ulong seed, string personId, string part, string candidateKey)
    {
        ulong h = FnvOffsetBasis ^ (seed * 0x9E3779B97F4A7C15UL);
        h = MixString(h, personId);
        h = MixString(h, part);
        h = MixString(h, candidateKey);
        return Finalize(h);
    }

    /// <summary>Maps <see cref="Hash"/> strictly into the open unit interval <c>(0, 1)</c>.</summary>
    public static double Unit(ulong seed, string personId, string part, string candidateKey)
    {
        ulong h = Hash(seed, personId, part, candidateKey);
        return ((h >> 11) + 0.5) * InvTwoPow53;
    }

    /// <summary>
    /// Monotone share gate: increasing <paramref name="probability"/> can only turn false into true,
    /// never flipping an existing true back to false.
    /// </summary>
    public static bool Chance(ulong seed, string personId, string part, double probability)
    {
        if (probability <= 0.0) return false;
        if (probability >= 1.0) return true;
        return Unit(seed, personId, part, "gate") < probability;
    }

    /// <summary>Deterministic integer in <c>[minInclusive, maxInclusive]</c>.</summary>
    public static int RangeInt(ulong seed, string personId, string part, string key, int minInclusive, int maxInclusive)
    {
        if (maxInclusive <= minInclusive) return minInclusive;
        ulong span = (ulong)(maxInclusive - minInclusive) + 1UL;
        ulong h = Hash(seed, personId, part, key);
        return minInclusive + (int)(h % span);
    }

    /// <summary>
    /// Unweighted per-candidate keyed draw (equivalent to <c>ResidentWardrobe.PickEyes</c>).
    /// Order-independent and strictly subset-monotone on additions.
    /// </summary>
    public static string Pick(ulong seed, string personId, string part, IReadOnlyList<string> candidates)
    {
        if (candidates.Count == 0)
            throw new ArgumentException($"No candidates provided for '{part}'.", nameof(candidates));

        string bestKey = candidates[0];
        ulong bestHash = Hash(seed, personId, part, bestKey);
        for (int i = 1; i < candidates.Count; i++)
        {
            string key = candidates[i];
            ulong hash = Hash(seed, personId, part, key);
            if (hash > bestHash || (hash == bestHash && string.CompareOrdinal(key, bestKey) < 0))
            {
                bestHash = hash;
                bestKey = key;
            }
        }
        return bestKey;
    }

    /// <summary>
    /// Weighted per-candidate keyed draw using A-Res exponential race keys:
    /// <c>score(k) = -ln(Unit(seed, personId, part, k)) / weight(k)</c>, picking the minimum score.
    /// Guarantees exact weighted probabilities <c>w_k / sum(w)</c>, complete order independence,
    /// and strict addition stability: adding a new candidate only changes draws that now pick that new candidate.
    /// </summary>
    public static string PickWeighted(ulong seed, string personId, string part, IReadOnlyList<(string Key, double Weight)> candidates)
    {
        if (candidates.Count == 0)
            throw new ArgumentException($"No weighted candidates provided for '{part}'.", nameof(candidates));

        string? bestKey = null;
        double bestScore = double.PositiveInfinity;
        for (int i = 0; i < candidates.Count; i++)
        {
            (string key, double weight) = candidates[i];
            if (weight <= 0.0 || double.IsNaN(weight)) continue;
            double score = -Math.Log(Unit(seed, personId, part, key)) / weight;
            if (bestKey is null
                || score < bestScore
                || (score == bestScore && string.CompareOrdinal(key, bestKey) < 0))
            {
                bestScore = score;
                bestKey = key;
            }
        }

        return bestKey ?? Pick(seed, personId, part, candidates.Select(c => c.Key).ToArray());
    }

    /// <summary>
    /// Returns all candidates ranked best-first by <see cref="Hash"/> (ordinal tie-break),
    /// used for deterministic fallback when resolving unique names within a place.
    /// </summary>
    public static string[] RankAll(ulong seed, string personId, string part, IReadOnlyList<string> candidates)
    {
        string[] copy = [.. candidates];
        Array.Sort(copy, (a, b) =>
        {
            ulong ha = Hash(seed, personId, part, a);
            ulong hb = Hash(seed, personId, part, b);
            int cmp = hb.CompareTo(ha);
            return cmp != 0 ? cmp : string.CompareOrdinal(a, b);
        });
        return copy;
    }

    private static ulong MixString(ulong h, string value)
    {
        h = (h ^ (ulong)value.Length) * FnvPrime;
        for (int i = 0; i < value.Length; i++)
            h = (h ^ value[i]) * FnvPrime;
        return (h ^ 0xFFUL) * FnvPrime;
    }

    private static ulong Finalize(ulong h)
    {
        h = (h ^ (h >> 30)) * 0xbf58476d1ce4e5b9UL;
        h = (h ^ (h >> 27)) * 0x94d049bb133111ebUL;
        return h ^ (h >> 31);
    }
}
