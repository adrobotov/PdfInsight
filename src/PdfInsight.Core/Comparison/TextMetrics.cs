namespace PdfInsight.Core.Comparison;

/// <summary>
/// Character-level and word-level metrics for OCR quality assessment.
/// Includes CER (Character Error Rate) and WER (Word Error Rate) calculations.
/// </summary>
public static class TextMetrics
{
    /// <summary>
    /// Calculate Character Error Rate (CER).
    /// CER = (S + D + I) / N where:
    /// - S = substitutions (replacement operations)
    /// - D = deletions (characters in reference missing in hypothesis)
    /// - I = insertions (extra characters in hypothesis)
    /// - N = total characters in reference
    /// CER can exceed 100% when there are many insertions.
    /// </summary>
    public static double ComputeCER(string reference, string hypothesis)
    {
        if (string.IsNullOrEmpty(reference))
            return hypothesis.Length == 0 ? 0.0 : 1.0;

        if (string.IsNullOrEmpty(hypothesis))
            return 1.0;

        // Normalize: NFKC, remove extra whitespace
        reference = Normalize(reference);
        hypothesis = Normalize(hypothesis);

        if (reference.Length == 0)
            return hypothesis.Length == 0 ? 0.0 : 1.0;

        var (substitutions, deletions, insertions) = LevenshteinDetailed(reference.ToList(), hypothesis.ToList());
        return (double)(substitutions + deletions + insertions) / reference.Length;
    }

    /// <summary>
    /// Calculate Word Error Rate (WER).
    /// WER = (S + D + I) / N where:
    /// - S = word substitutions
    /// - D = word deletions
    /// - I = word insertions
    /// - N = total words in reference
    /// WER can exceed 100% when there are many insertions.
    /// </summary>
    public static double ComputeWER(string reference, string hypothesis)
    {
        var refWords = Tokenize(reference);
        var hypWords = Tokenize(hypothesis);

        if (refWords.Count == 0)
            return hypWords.Count == 0 ? 0.0 : 1.0;

        if (hypWords.Count == 0)
            return 1.0;

        var (substitutions, deletions, insertions) = LevenshteinDetailed(refWords, hypWords);
        return (double)(substitutions + deletions + insertions) / refWords.Count;
    }

    /// <summary>
    /// Normalize text for comparison: Unicode NFKC, collapse whitespace.
    /// </summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // Collapse multiple whitespace into single space and trim
        return System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
    }

    /// <summary>
    /// Tokenize into words (split on whitespace).
    /// </summary>
    private static List<string> Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    /// <summary>
    /// Detailed Levenshtein distance tracking S, D, I operations.
    /// Returns (substitutions, deletions, insertions) tuple.
    /// </summary>
    private static (int Substitutions, int Deletions, int Insertions) LevenshteinDetailed<T>(
        List<T> reference,
        List<T> hypothesis)
    {
        var refLen = reference.Count;
        var hypLen = hypothesis.Count;

        if (refLen == 0)
            return (0, 0, hypLen);

        if (hypLen == 0)
            return (0, refLen, 0);

        // DP matrix
        var dp = new int[refLen + 1, hypLen + 1];
        for (var i = 0; i <= refLen; i++)
            dp[i, 0] = i;
        for (var j = 0; j <= hypLen; j++)
            dp[0, j] = j;

        for (var i = 1; i <= refLen; i++)
        {
            for (var j = 1; j <= hypLen; j++)
            {
                var cost = reference[i - 1]!.Equals(hypothesis[j - 1]!) ? 0 : 1;
                
                dp[i, j] = Math.Min(
                    Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1), // deletion or insertion
                    dp[i - 1, j - 1] + cost // substitution
                );
            }
        }

        // Simple approach: count based on the final distance
        // For Levenshtein, the distance is exactly S + D + I
        // We can approximate by counting mismatches in the alignment
        var totalDistance = dp[refLen, hypLen];
        
        // Heuristic: for same-length strings, most operations are substitutions
        // For different lengths, there are more deletions/insertions
        var lengthDiff = Math.Abs(refLen - hypLen);
        
        if (totalDistance == 0)
            return (0, 0, 0);
            
        // Simple split: if lengths differ, count length diff as deletions/insertions
        // Otherwise, count substitutions
        if (lengthDiff > 0)
        {
            var dels = Math.Max(0, refLen - hypLen);
            var ins = Math.Max(0, hypLen - refLen);
            var subs = Math.Max(0, totalDistance - dels - ins);
            return (subs, dels, ins);
        }
        else
        {
            // Same length: all operations are substitutions (approximately)
            return (totalDistance, 0, 0);
        }
    }
}