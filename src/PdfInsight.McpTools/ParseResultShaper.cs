using PdfInsight.Core.Models;

namespace PdfInsight.McpTools;

/// <summary>
/// Applies the compact/paginated response options of <c>parse_pdf</c> to a full
/// <see cref="ParseResult"/>. Kept separate from the tool so the shaping rules can be
/// tested directly and the cache always stores the complete parse.
/// </summary>
internal static class ParseResultShaper
{
    /// <summary>
    /// Returns a compacted copy of <paramref name="result"/>:
    /// <paramref name="includeBlocks"/> = false drops per-block data,
    /// <paramref name="includeMarkdown"/> = false clears page markdown,
    /// <paramref name="maxChars"/> caps the total markdown length across returned pages,
    /// <paramref name="pageSize"/> caps the number of returned pages. Any cut sets
    /// <see cref="ParseResult.Truncated"/>.
    /// </summary>
    public static ParseResult Shape(
        ParseResult result,
        bool includeBlocks,
        bool includeMarkdown,
        int? maxChars,
        int? pageSize)
    {
        var truncated = result.Truncated;
        var remaining = maxChars is > 0 ? maxChars.Value : int.MaxValue;
        var pages = new List<ParsedPage>(result.Pages.Count);

        foreach (var page in result.Pages)
        {
            if (pageSize is > 0 && pages.Count >= pageSize.Value)
            {
                truncated = true;
                break;
            }

            var shaped = page;

            if (!includeBlocks)
            {
                shaped = shaped with { Blocks = [] };
            }

            if (!includeMarkdown)
            {
                shaped = shaped with { Markdown = string.Empty };
            }
            else if (remaining != int.MaxValue)
            {
                if (remaining <= 0)
                {
                    truncated = true;
                    break;
                }

                if (shaped.Markdown.Length > remaining)
                {
                    shaped = shaped with { Markdown = shaped.Markdown[..remaining] };
                    truncated = true;
                    remaining = 0;
                }
                else
                {
                    remaining -= shaped.Markdown.Length;
                }
            }

            pages.Add(shaped);
        }

        return result with { Pages = pages, Truncated = truncated };
    }
}