using PdfInsight.Core.Models;

namespace PdfInsight.Core.Routing;

public sealed class RouterOptions
{
    /// <summary>Non-whitespace characters below which a page counts as scanned.</summary>
    public int MinTextChars { get; set; } = 30;
}

/// <summary>
/// Decides how a page should be handled, based on text-layer density and images.
/// Kept heuristic and cheap so it can run on every page of a large document.
/// </summary>
public sealed class PageRouter(RouterOptions options)
{
    /// <summary>The options this router was created with.</summary>
    public RouterOptions Options => options;

    public PageKind Classify(string pageText, int imageCount)
    {
        var textChars = CountTextChars(pageText);

        if (textChars < options.MinTextChars)
        {
            return PageKind.Scanned;
        }

        return imageCount > 0 ? PageKind.Mixed : PageKind.Text;
    }

    /// <summary>
    /// Detects the dominant script/writing system in the text.
    /// Returns a language hint for downstream processing (e.g., VLM prompts).
    /// </summary>
    public string DetectScript(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "unknown";
        }

        var cyrillic = 0;
        var latin = 0;
        var cjk = 0;
        var arabic = 0;
        var other = 0;

        foreach (var c in text)
        {
            if (char.IsLetter(c))
            {
                if (IsCyrillic(c))
                {
                    cyrillic++;
                }
                else if (IsLatin(c))
                {
                    latin++;
                }
                else if (IsCjk(c))
                {
                    cjk++;
                }
                else if (IsArabic(c))
                {
                    arabic++;
                }
                else
                {
                    other++;
                }
            }
        }

        var total = cyrillic + latin + cjk + arabic + other;
        if (total == 0)
        {
            return "unknown";
        }

        // Return the dominant script.
        if (cyrillic >= latin && cyrillic >= cjk && cyrillic >= arabic)
        {
            return "cyrillic";
        }
        if (latin >= cyrillic && latin >= cjk && latin >= arabic)
        {
            return "latin";
        }
        if (cjk >= cyrillic && cjk >= latin && cjk >= arabic)
        {
            return "cjk";
        }
        if (arabic >= cyrillic && arabic >= latin && arabic >= cjk)
        {
            return "arabic";
        }

        return "mixed";
    }

    private static bool IsCyrillic(char c) =>
        (c >= '\u0400' && c <= '\u04FF') || (c >= '\u0500' && c <= '\u052F');

    private static bool IsLatin(char c) =>
        (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u017F');

    private static bool IsCjk(char c) =>
        (c >= '\u4E00' && c <= '\u9FFF') ||  // CJK Unified Ideographs
        (c >= '\u3400' && c <= '\u4DBF') ||  // CJK Unified Ideographs Extension A
        (c >= '\u3040' && c <= '\u309F') ||  // Hiragana
        (c >= '\u30A0' && c <= '\u30FF');    // Katakana

    private static bool IsArabic(char c) =>
        (c >= '\u0600' && c <= '\u06FF') ||  // Arabic
        (c >= '\u0750' && c <= '\u077F');    // Arabic Supplement

    private static int CountTextChars(string text)
    {
        var count = 0;
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                count++;
            }
        }

        return count;
    }
}