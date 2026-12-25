using PdfInsight.Core.Comparison;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Routing;

/// <summary>
/// Smart router that uses quality metrics (CER/WER) to decide whether VLM is needed.
/// Compares text layer quality against thresholds and routes to VLM only when necessary.
/// </summary>
public sealed class SmartRouter
{
    private readonly double _cerThreshold;
    private readonly double _werThreshold;

    public SmartRouter(double cerThreshold = 0.1, double werThreshold = 0.15)
    {
        _cerThreshold = cerThreshold;
        _werThreshold = werThreshold;
    }

    /// <summary>
    /// Decides whether a page should be sent to VLM based on text layer quality.
    /// Returns true if VLM is recommended, false if text layer is sufficient.
    /// </summary>
    public bool NeedsVlm(string textLayerText, string? vlmReferenceText = null)
    {
        // If we have a reference, we can compute actual CER/WER
        if (vlmReferenceText is not null)
        {
            var cer = TextMetrics.ComputeCER(vlmReferenceText, textLayerText);
            var wer = TextMetrics.ComputeWER(vlmReferenceText, textLayerText);
            
            return cer > _cerThreshold || wer > _werThreshold;
        }

        // Without reference, use heuristic based on text characteristics
        return NeedsVlmHeuristic(textLayerText);
    }

    /// <summary>
    /// Heuristic-based decision when no reference is available.
    /// Uses text quality indicators to estimate if VLM would help.
    /// </summary>
    private bool NeedsVlmHeuristic(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return true; // Empty text definitely needs VLM
        }

        // Check for common OCR error patterns
        var errorIndicators = 0;

        // 1. Very high ratio of special characters (possible OCR errors)
        var specialCharRatio = text.Count(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c));
        if (specialCharRatio > text.Length * 0.15) // More than 15% special chars
        {
            errorIndicators++;
        }

        // 2. Very short text (might be incomplete extraction)
        if (text.Length < 30)
        {
            errorIndicators++;
        }

        // 3. Extremely high entropy (random-looking text suggests errors)
        if (HasHighEntropy(text))
        {
            errorIndicators++;
        }

        // Decision: if 2+ indicators present, recommend VLM
        return errorIndicators >= 2;
    }

    /// <summary>
    /// Checks for unusual character patterns that suggest OCR errors.
    /// </summary>
    private static bool HasUnusualPatterns(string text)
    {
        // Look for common OCR error patterns:
        // - Repeated characters (rn->m, cl->d, etc.)
        // - Mixed case in unexpected places
        // - Unusual punctuation sequences
        
        var suspiciousPatterns = 0;

        // Check for repeated characters that might be OCR errors
        for (var i = 1; i < text.Length; i++)
        {
            if (text[i] == text[i - 1] && char.IsLetter(text[i]))
            {
                suspiciousPatterns++;
                if (suspiciousPatterns > 5) return true;
            }
        }

        // Check for unusual punctuation sequences
        var punctuationCount = text.Count(c => "!@#$%^&*()".Contains(c));
        if (punctuationCount > text.Length * 0.05) // More than 5% punctuation
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Checks if text has high entropy (random-looking), suggesting OCR errors.
    /// </summary>
    private static bool HasHighEntropy(string text)
    {
        if (text.Length < 10)
        {
            return false;
        }

        // Calculate character frequency distribution
        var freq = new Dictionary<char, int>();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
            {
                freq[c] = freq.GetValueOrDefault(c) + 1;
            }
        }

        if (freq.Count == 0)
        {
            return false;
        }

        // Calculate Shannon entropy
        var total = (double)freq.Values.Sum();
        var entropy = 0.0;
        
        foreach (var count in freq.Values)
        {
            var probability = count / total;
            entropy -= probability * Math.Log(probability);
        }

        // Normalized entropy (0 to 1)
        var maxEntropy = Math.Log(freq.Count);
        var normalizedEntropy = maxEntropy > 0 ? entropy / maxEntropy : 0;

        // High entropy (> 0.9) suggests random characters (OCR errors)
        return normalizedEntropy > 0.9;
    }

    /// <summary>
    /// Gets quality metrics for a text layer compared to a reference.
    /// Useful for monitoring and debugging.
    /// </summary>
    public (double Cer, double Wer) GetQualityMetrics(string textLayerText, string referenceText)
    {
        var cer = TextMetrics.ComputeCER(referenceText, textLayerText);
        var wer = TextMetrics.ComputeWER(referenceText, textLayerText);
        return (cer, wer);
    }
}