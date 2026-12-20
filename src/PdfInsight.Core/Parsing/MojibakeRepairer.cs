namespace PdfInsight.Core.Parsing;

/// <summary>
/// Detects and repairs Russian CP1251 text that was decoded as Latin-1
/// (e.g. <c>Ïðèâåò</c> instead of <c>Привет</c>). The repair is applied only when
/// the text actually looks like mojibake, so valid accented Latin text such as
/// <c>café</c>, <c>Müller</c> or <c>Straße</c> is left intact.
/// </summary>
public static class MojibakeRepairer
{
    // CP1251 Cyrillic letters (0xC0..0xFF) reinterpreted as Latin-1:
    // 0xC0..0xDF -> А..Я (0x0410..0x042F), 0xE0..0xFF -> а..я (0x0430..0x044F).
    private static readonly Dictionary<char, char> Latin1ToCyrillic = BuildMap();

    /// <summary>
    /// Repairs mojibake text, or returns the text unchanged when it is not mojibake.
    /// </summary>
    public static string Repair(string text)
    {
        if (string.IsNullOrEmpty(text) || !LooksLikeMojibake(text))
        {
            return text;
        }

        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var ch in text)
        {
            builder.Append(Latin1ToCyrillic.TryGetValue(ch, out var cyrillic) ? cyrillic : ch);
        }

        return builder.ToString();
    }

    /// <summary>
    /// Heuristic: mojibake is dominated by Latin-1 characters that map to Cyrillic
    /// in CP1251, while ordinary Latin text has more plain ASCII letters and proper
    /// Cyrillic text lives outside the Latin-1 range entirely.
    /// </summary>
    public static bool LooksLikeMojibake(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var candidates = 0;
        var asciiLetters = 0;
        var cyrillic = 0;

        foreach (var ch in text)
        {
            if (Latin1ToCyrillic.ContainsKey(ch))
            {
                candidates++;
            }
            else if (ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
            {
                asciiLetters++;
            }
            else if (ch is >= '\u0400' and <= '\u04FF')
            {
                cyrillic++;
            }
        }

        return candidates >= 2 && candidates > asciiLetters + cyrillic;
    }

    private static Dictionary<char, char> BuildMap()
    {
        var map = new Dictionary<char, char>(64);
        for (var i = 0; i < 32; i++)
        {
            map[(char)(0xC0 + i)] = (char)(0x0410 + i);
            map[(char)(0xE0 + i)] = (char)(0x0430 + i);
        }

        return map;
    }
}
