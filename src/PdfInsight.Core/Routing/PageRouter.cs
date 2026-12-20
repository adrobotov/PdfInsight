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
    public PageKind Classify(string pageText, int imageCount)
    {
        var textChars = CountTextChars(pageText);

        if (textChars < options.MinTextChars)
        {
            return PageKind.Scanned;
        }

        return imageCount > 0 ? PageKind.Mixed : PageKind.Text;
    }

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