using PdfInsight.Core.Parsing;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

public class PdfTextExtractorTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    [Fact]
    public void Extract_reads_text_from_generated_pdf()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Hello PdfInsight");
        _tempFiles.Add(path);

        var extractor = new PdfTextExtractor();
        var (pageCount, pages, _) = extractor.Extract(path, [1]);

        Assert.Equal(1, pageCount);
        var page = Assert.Single(pages);
        Assert.Contains("Hello", page.Text);
        Assert.Contains("PdfInsight", page.Text);
        Assert.NotEmpty(page.Blocks.Blocks);
    }

    [Fact]
    public void GetPageCount_matches_generated_document()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Count me");
        _tempFiles.Add(path);

        Assert.Equal(1, new PdfTextExtractor().GetPageCount(path));
    }

    [Fact]
    public void Extract_honors_page_numbers()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Page one");
        _tempFiles.Add(path);

        var (_, pages, _) = new PdfTextExtractor().Extract(path, [5]);

        Assert.Empty(pages);
    }

    [Fact]
    public void Extract_range_overload_matches_explicit_page_numbers()
    {
        var path = MinimalPdfBuilder.WriteMultiPageToTempFile("Range page", 3);
        _tempFiles.Add(path);

        var extractor = new PdfTextExtractor();
        var (pageCount, pages, info) = extractor.Extract(path, "2-3");
        var (_, explicitPages, _) = extractor.Extract(path, [2, 3]);

        Assert.Equal(3, pageCount);
        Assert.Equal(3, info.PagesCount);
        Assert.Equal(explicitPages.Select(page => page.Number), pages.Select(page => page.Number));
        Assert.All(pages, page => Assert.True(page.Height > 0));
    }

    [Fact]
    public void Extract_returns_document_info_with_page_count()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Metadata test");
        _tempFiles.Add(path);

        var (pageCount, _, info) = new PdfTextExtractor().Extract(path, [1]);

        Assert.Equal(1, pageCount);
        Assert.Equal(1, info.PagesCount);
        // MinimalPdfBuilder does not set metadata; fields are null, not empty strings.
        Assert.Null(info.Title);
        Assert.Null(info.Author);
        Assert.Null(info.Subject);
        Assert.Null(info.Keywords);
        Assert.Null(info.Creator);
        Assert.Null(info.Producer);
        Assert.Null(info.Language);
    }

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            File.Delete(file);
        }
    }
}