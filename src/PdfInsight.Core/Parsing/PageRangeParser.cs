namespace PdfInsight.Core.Parsing;

/// <summary>
/// Parses the <c>pages</c> argument of the MCP tools: "5-20", "1,3,7",
/// "10-5" (reversed), or empty/null for the whole document.
/// Out-of-range pages are silently dropped.
/// Limits the total number of pages requested to prevent resource exhaustion.
/// </summary>
public static class PageRangeParser
{
    /// <summary>Maximum number of pages that can be requested in a single call.</summary>
    private const int MaxPagesLimit = 1000;

    public static IReadOnlyList<int> Parse(string? spec, int pageCount)
    {
        if (pageCount <= 0)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(spec))
        {
            // Limit the default range as well.
            var count = Math.Min(pageCount, MaxPagesLimit);
            return Enumerable.Range(1, count).ToList();
        }

        var result = new SortedSet<int>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Stop if we've reached the limit.
            if (result.Count >= MaxPagesLimit)
            {
                break;
            }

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
                
                // Stop early if we hit the limit within a range.
                if (result.Count >= MaxPagesLimit)
                {
                    break;
                }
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