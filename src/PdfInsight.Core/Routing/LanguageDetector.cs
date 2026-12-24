namespace PdfInsight.Core.Routing;

/// <summary>
/// Heuristic language detection by stop-word frequency, with a script-based fallback.
/// Kept deliberately cheap and dependency-free: it only needs to separate the common
/// Latin/Cyrillic document languages so the result can be surfaced as a hint
/// (<see cref="Models.DocumentInfo.Language"/>) without affecting the VLM prompt,
/// which is driven by the writing system instead (see <see cref="PageRouter.DetectScript"/>).
/// </summary>
public static class LanguageDetector
{
    private static readonly HashSet<string> RussianWords = new(StringComparer.Ordinal)
    {
        "и", "в", "не", "на", "что", "с", "как", "это", "по", "из", "для", "к", "у", "о", "а", "но",
        "он", "она", "они", "мы", "вы", "я", "быть", "был", "была", "были", "при", "от", "до", "за",
        "над", "под", "без", "также", "или", "если", "когда", "который", "которая", "которые",
        "его", "её", "их", "этот", "эта", "эти", "только", "уже", "ещё", "может", "можно", "нужно",
        "должно", "весь", "все", "один", "одако", "тем", "том", "том", "без", "более", "меньше",
    };

    private static readonly HashSet<string> EnglishWords = new(StringComparer.Ordinal)
    {
        "the", "and", "of", "to", "in", "is", "that", "for", "on", "with", "as", "was", "were",
        "are", "be", "been", "this", "these", "those", "it", "its", "by", "at", "from", "or",
        "an", "a", "not", "but", "have", "has", "had", "will", "would", "can", "could", "should",
        "which", "who", "what", "when", "where", "how", "their", "they", "we", "you", "he",
        "she", "i", "there", "than", "then", "also", "more", "most", "some", "any", "all",
        "each", "other", "such", "only", "into", "over", "under", "between", "report", "summary",
    };

    /// <summary>
    /// Detects the dominant language code ("ru", "en", ...) or <c>"unknown"</c> when
    /// no stop-words match. Falls back to the writing system when stop-words are absent.
    /// </summary>
    public static string Detect(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "unknown";
        }

        var words = text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new string(word.Where(char.IsLetter).ToArray()).ToLowerInvariant())
            .Where(word => word.Length > 0)
            .ToList();

        if (words.Count == 0)
        {
            return "unknown";
        }

        var russian = words.Count(word => RussianWords.Contains(word));
        var english = words.Count(word => EnglishWords.Contains(word));

        if (russian == 0 && english == 0)
        {
            // No stop-word evidence: fall back to the dominant script.
            return DetectScript(text) switch
            {
                "cyrillic" => "ru",
                "latin" => "en",
                "cjk" => "zh",
                "arabic" => "ar",
                _ => "unknown",
            };
        }

        return russian >= english ? "ru" : "en";
    }

    private static string DetectScript(string text)
    {
        // Reuse the router's script heuristic without instantiating it.
        var cyrillic = 0;
        var latin = 0;
        var cjk = 0;
        var arabic = 0;

        foreach (var c in text)
        {
            if (!char.IsLetter(c))
            {
                continue;
            }

            if ((c >= '\u0400' && c <= '\u04FF') || (c >= '\u0500' && c <= '\u052F'))
            {
                cyrillic++;
            }
            else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u017F'))
            {
                latin++;
            }
            else if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3040' && c <= '\u30FF'))
            {
                cjk++;
            }
            else if (c >= '\u0600' && c <= '\u06FF')
            {
                arabic++;
            }
        }

        if (cyrillic == 0 && latin == 0 && cjk == 0 && arabic == 0)
        {
            return "unknown";
        }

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

        return "arabic";
    }
}