namespace PdfInsight.Core.Parsing;

/// <summary>
/// Parses the <c>pages</c> argument of the MCP tools: "5-20", "1,3,7",
/// "10-5" (reversed), or empty/null for the whole document.
/// Out-of-range pages are silently dropped.
/// </summary>
public static class PageRangeParser
{
    public static IReadOnlyList<int> Parse(string? spec, int pageCount)
    {
        if (pageCount <= 0)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(spec))
        {
            return Enumerable.Range(1, pageCount).ToList();
        }

        var result = new SortedSet<int>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = part.IndexOf('-', StringComparison.Ordinal);
            if (dash < 0)
            {
                Add(result, ParseNumber(part), pageCount);
                continue;
            }

            var from = ParseNumber(part[..dash].Trim());
            var to = ParseNumber(part[(dash + 1)..].Trim());
            if (to < from)
            {
                (from, to) = (to, from);
            }

            for (var page = from; page <= to; page++)
            {
                Add(result, page, pageCount);
            }
        }

        return result.ToList();
    }

    private static int ParseNumber(string value) =>
        int.TryParse(value, out var number)
            ? number
            : throw new FormatException($"Invalid page specification: '{value}'.");

    private static void Add(ISet<int> pages, int page, int pageCount)
    {
        if (page >= 1 && page <= pageCount)
        {
            pages.Add(page);
        }
    }
}