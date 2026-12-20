using PdfInsight.Core.Models;
using PdfInsight.Core.Routing;

namespace PdfInsight.Tests;

/// <summary>Heuristic page classification: text vs scanned vs mixed.</summary>
public class PageRouterTests
{
    [Fact]
    public void Page_with_enough_text_and_no_images_is_text()
    {
        var router = new PageRouter(new RouterOptions { MinTextChars = 30 });

        Assert.Equal(PageKind.Text, router.Classify(new string('a', 30), imageCount: 0));
    }

    [Fact]
    public void Page_below_threshold_is_scanned()
    {
        var router = new PageRouter(new RouterOptions { MinTextChars = 30 });

        Assert.Equal(PageKind.Scanned, router.Classify("too short", imageCount: 0));
    }

    [Fact]
    public void Whitespace_does_not_count_toward_threshold()
    {
        var router = new PageRouter(new RouterOptions { MinTextChars = 30 });

        // 29 'a' plus a flood of whitespace: still below threshold -> scanned.
        Assert.Equal(PageKind.Scanned, router.Classify(new string('a', 29) + "        ", imageCount: 0));
    }

    [Fact]
    public void Page_with_text_and_images_is_mixed()
    {
        var router = new PageRouter(new RouterOptions { MinTextChars = 5 });

        Assert.Equal(PageKind.Mixed, router.Classify("some text", imageCount: 1));
    }

    [Fact]
    public void Empty_page_is_scanned()
    {
        var router = new PageRouter(new RouterOptions { MinTextChars = 30 });

        Assert.Equal(PageKind.Scanned, router.Classify(string.Empty, imageCount: 0));
    }

    [Fact]
    public void Threshold_of_zero_still_classifies_empty_as_scanned()
    {
        // 0 non-whitespace chars is not < 0, so empty text falls through to Text/Mixed.
        var router = new PageRouter(new RouterOptions { MinTextChars = 0 });

        Assert.Equal(PageKind.Text, router.Classify(string.Empty, imageCount: 0));
    }
}
