using System.Text.RegularExpressions;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Scoring;

/// <summary>Page-level context needed to score one block.</summary>
public readonly record struct ScoringContext(bool OverlapsNeighbor, bool ReadingOrderJump);

/// <summary>
/// Purely heuristic, millisecond-scale confidence estimation.
/// No ML, no external services: flags OCR garbage, fragmentation and layout
/// anomalies so the pipeline can route only suspect blocks to the VLM.
/// </summary>
public sealed partial class ConfidenceScorer(ScoringOptions options)
{
    public PdfBlock Score(PdfBlock block, ScoringContext context)
    {
        var score = 1.0;
        var flags = new List<string>();
        var text = block.Text;
        var digitRatio = ComputeDigitRatio(text);

        // Tables legitimately contain digits (prices, counts) and short tokens (IDs,
        // codes), so the digit-garbage and fragmentation heuristics do not apply to them.
        var isTable = block.Type == BlockType.TableGuess;

        if (text.Length > 0)
        {
            if (!isTable && digitRatio > options.DigitRatioThreshold && !LooksLikeNumber(text))
            {
                score -= 0.25;
                flags.Add("digit_garbage");
            }

            if (ComputeSpecialRatio(text) > options.SpecialCharRatioThreshold)
            {
                score -= 0.20;
                flags.Add("special_chars");
            }

            var wordCount = CountWords(text);
            if (!isTable && wordCount >= 3 && AverageWordLength(text, wordCount) < options.FragmentedWordLength)
            {
                score -= 0.10;
                flags.Add("fragmented");
            }

            // CORE-15: replacement (U+FFFD) and control characters are a hard sign of
            // broken decoding; they are never legitimate document content.
            if (HasReplacementOrControlChars(text))
            {
                score -= 0.30;
                flags.Add("replacement_chars");
            }

            // CORE-15: words that are mostly consonant clusters or contain long runs of
            // the same character are typical OCR garbage. Skipped for tables (codes, IDs).
            if (!isTable && wordCount >= 2 && GarbledWordRatio(text) > options.GarbledWordRatioThreshold)
            {
                score -= 0.15;
                flags.Add("garbled_words");
            }
        }

        if (context.OverlapsNeighbor)
        {
            score -= 0.20;
            flags.Add("overlap");
        }

        if (context.ReadingOrderJump)
        {
            score -= 0.10;
            flags.Add("reading_order_jump");
        }

        return block with
        {
            Confidence = Math.Clamp(score, 0.0, 1.0),
            DigitRatio = digitRatio,
            Flags = flags,
        };
    }

    /// <summary>
    /// Computes the page-level confidence weight: average block confidence weighted by block size.
    /// </summary>
    public double ComputePageConfidence(IEnumerable<PdfBlock> blocks)
    {
        var blockList = blocks.ToList();
        if (blockList.Count == 0)
        {
            return 0;
        }

        var totalWeight = blockList.Sum(b => Math.Max(1, b.Text.Length));
        if (totalWeight == 0)
        {
            return 0;
        }

        var weightedSum = blockList.Sum(b => b.Confidence * Math.Max(1, b.Text.Length));
        return Math.Clamp(weightedSum / totalWeight, 0.0, 1.0);
    }

    private static double ComputeDigitRatio(string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        var digits = text.Count(char.IsDigit);
        return (double)digits / text.Length;
    }

    private static bool LooksLikeNumber(string text) => NumberLike().IsMatch(text.Trim());

    private static double ComputeSpecialRatio(string text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        var special = text.Count(c => !IsAllowedChar(c));
        return (double)special / text.Length;
    }

    private static bool IsAllowedChar(char c)
    {
        if (char.IsLetterOrDigit(c) || char.IsWhiteSpace(c))
        {
            return true;
        }

        // Common typographic punctuation seen in normal documents.
        return ".,;:!?()[]{}<>«»\"'`´-–—–—…/\\&%$#@*+=|_~^№§°±©®™€₽£¥".Contains(c);
    }

    private static int CountWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>True when the text contains U+FFFD or C0 control characters (except tab/CR/LF).</summary>
    private static bool HasReplacementOrControlChars(string text)
    {
        foreach (var c in text)
        {
            if (c == '\uFFFD' || (c < ' ' && c != '	' && c != '\r' && c != '\n'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Share of words that look like OCR garbage: vowel-less clusters or runs of three or
    /// more identical characters. Only words of length three or more are considered.
    /// </summary>
    private static double GarbledWordRatio(string text)
    {
        var words = text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.Length >= 3)
            .ToList();

        if (words.Count == 0)
        {
            return 0;
        }

        var garbled = words.Count(IsGarbledWord);
        return (double)garbled / words.Count;
    }

    private static bool IsGarbledWord(string word)
    {
        // Long run of the same character: "aaaa", "!!!!".
        for (var i = 2; i < word.Length; i++)
        {
            if (word[i] == word[i - 1] && word[i] == word[i - 2])
            {
                return true;
            }
        }

        // Vowel-less cluster: no vowels in a word of four or more characters.
        if (word.Length >= 4 && !word.Any(IsVowel))
        {
            return true;
        }

        return false;
    }

    private static bool IsVowel(char c) =>
        "aeiouyAEIOUYаеёиоуыэюяАЕЁИОУЫЭЮЯ".Contains(c);

    private static double AverageWordLength(string text, int wordCount) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Sum(w => w.Length) / (double)wordCount;

    [GeneratedRegex(@"^[\d\s.,%$€₽+\-–—()]+$")]
    private static partial Regex NumberLike();
}