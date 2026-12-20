namespace PdfInsight.Core.Comparison;

/// <summary>Outcome of aligning two token sequences.</summary>
public sealed record TokenAlignment(
    double Similarity,
    IReadOnlyList<string> MissingInB,
    IReadOnlyList<string> ExtraInB,
    bool Exact);

/// <summary>
/// Token-level comparison of two renderings of the same source (text layer vs VLM).
/// Uses Levenshtein alignment over tokens, which tolerates reordering of isolated
/// words far better than a raw character diff.
/// </summary>
public static class TextComparer
{
    /// <summary>
    /// Above this many token pairs the quadratic alignment is skipped in favour of a
    /// Dice coefficient over token sets.
    /// </summary>
    public const long ExactAlignmentBudget = 4_000_000;

    /// <summary>Lower bound of the agreement band.</summary>
    public const double DisagreeBelow = 0.6;

    /// <summary>Upper bound of the agreement band; at or above it the engines agree.</summary>
    public const double AgreeAtLeast = 0.9;

    /// <summary>Maximum number of differing tokens reported per side.</summary>
    public const int MaxReportedTokens = 20;

    /// <summary>Splits text into comparable tokens: lowercase alphanumeric words.</summary>
    public static IReadOnlyList<string> Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();

        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                current.Append(char.ToLowerInvariant(c));
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    public static TokenAlignment Align(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count == 0 && b.Count == 0)
        {
            return new TokenAlignment(1.0, [], [], true);
        }

        if (a.Count == 0 || b.Count == 0)
        {
            // One side empty: no overlap is possible, but the diff list stays capped.
            return new TokenAlignment(
                0,
                Differences(a, b),
                Differences(b, a),
                true);
        }

        if ((long)a.Count * b.Count > ExactAlignmentBudget)
        {
            var dice = Dice(a, b);
            return new TokenAlignment(dice, Differences(a, b), Differences(b, a), false);
        }

        var distance = Levenshtein(a, b);
        var similarity = 1.0 - (double)distance / Math.Max(a.Count, b.Count);

        return new TokenAlignment(
            Math.Round(similarity, 3),
            Differences(a, b),
            Differences(b, a),
            true);
    }

    /// <summary>Maps a similarity score onto the verdict labels used by the tool.</summary>
    public static string Verdict(double similarity, bool textLayerEmpty, bool vlmEmpty)
    {
        if (textLayerEmpty && !vlmEmpty)
        {
            return "vlm_only";
        }

        if (!textLayerEmpty && vlmEmpty)
        {
            return "text_only";
        }

        return similarity >= AgreeAtLeast ? "agree" : similarity >= DisagreeBelow ? "partial" : "disagree";
    }

    private static double Dice(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var countsA = Count(a);
        var countsB = Count(b);

        var intersection = 0;
        foreach (var (token, count) in countsA)
        {
            countsB.TryGetValue(token, out var other);
            intersection += Math.Min(count, other);
        }

        var total = a.Count + b.Count;
        return total == 0 ? 1.0 : Math.Round(2.0 * intersection / total, 3);
    }

    private static int Levenshtein(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var previous = new int[b.Count + 1];
        var current = new int[b.Count + 1];

        for (var j = 0; j <= b.Count; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= a.Count; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Count; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[b.Count];
    }

    /// <summary>Tokens of <paramref name="source"/> in excess of <paramref name="other"/>, with repeats.</summary>
    private static IReadOnlyList<string> Differences(IReadOnlyList<string> source, IReadOnlyList<string> other)
    {
        var counts = Count(other);
        var result = new List<string>();

        foreach (var token in source)
        {
            counts.TryGetValue(token, out var count);
            if (count > 0)
            {
                counts[token] = count - 1;
            }
            else if (result.Count < MaxReportedTokens)
            {
                result.Add(token);
            }
        }

        return result;
    }

    private static Dictionary<string, int> Count(IReadOnlyList<string> tokens)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var token in tokens)
        {
            counts[token] = counts.GetValueOrDefault(token) + 1;
        }

        return counts;
    }
}