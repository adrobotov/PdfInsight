using PdfInsight.Core.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace PdfInsight.Core.Parsing;

/// <summary>One page as read from the text layer, before scoring.</summary>
public sealed record ExtractedPage(
    int Number,
    double Width,
    double Height,
    string Text,
    int ImageCount,
    BlockBuildResult Blocks);

/// <summary>Thin PdfPig adapter: opens a document and turns pages into word lists.</summary>
public sealed class PdfTextExtractor
{
    /// <summary>Opens the document just to count its pages.</summary>
    public int GetPageCount(string path)
    {
        using var stream = File.OpenRead(path);
        using var document = PdfDocument.Open(stream);
        return document.NumberOfPages;
    }

    /// <summary>Reads document metadata and the requested pages from the text layer.</summary>
    public (int PageCount, IReadOnlyList<ExtractedPage> Pages, DocumentInfo Info) Extract(string path, IReadOnlyList<int> pageNumbers)
    {
        using var stream = File.OpenRead(path);
        using var document = PdfDocument.Open(stream);

        var pages = new List<ExtractedPage>(pageNumbers.Count);
        foreach (var number in pageNumbers)
        {
            if (number < 1 || number > document.NumberOfPages)
            {
                continue;
            }

            pages.Add(ExtractPage(document.GetPage(number)));
        }

        return (document.NumberOfPages, pages, ExtractDocumentInfo(document));
    }

    /// <summary>
    /// Reads document metadata and the requested pages in a single document open.
    /// Preferred over <see cref="Extract(string, IReadOnlyList{int})"/> when the caller
    /// only has a page-range string: it avoids a separate <see cref="GetPageCount"/> pass.
    /// </summary>
    public (int PageCount, IReadOnlyList<ExtractedPage> Pages, DocumentInfo Info) Extract(string path, string? pageRange)
    {
        using var stream = File.OpenRead(path);
        using var document = PdfDocument.Open(stream);

        var pageNumbers = PageRangeParser.Parse(pageRange, document.NumberOfPages);
        var pages = new List<ExtractedPage>(pageNumbers.Count);
        foreach (var number in pageNumbers)
        {
            if (number < 1 || number > document.NumberOfPages)
            {
                continue;
            }

            pages.Add(ExtractPage(document.GetPage(number)));
        }

        return (document.NumberOfPages, pages, ExtractDocumentInfo(document));
    }

    private static DocumentInfo ExtractDocumentInfo(UglyToad.PdfPig.PdfDocument document)
    {
        var info = document.Information;
        return new DocumentInfo
        {
            Title = string.IsNullOrWhiteSpace(info.Title) ? null : info.Title,
            Author = string.IsNullOrWhiteSpace(info.Author) ? null : info.Author,
            Subject = string.IsNullOrWhiteSpace(info.Subject) ? null : info.Subject,
            Keywords = string.IsNullOrWhiteSpace(info.Keywords) ? null : info.Keywords,
            Creator = string.IsNullOrWhiteSpace(info.Creator) ? null : info.Creator,
            Producer = string.IsNullOrWhiteSpace(info.Producer) ? null : info.Producer,
            PagesCount = document.NumberOfPages,
            // PdfPig does not expose document language directly; leave null for now.
            Language = null,
        };
    }

    private static ExtractedPage ExtractPage(Page page)
    {
        var words = new List<WordInfo>();
        foreach (var word in page.GetWords())
        {
            var bbox = word.BoundingBox;
            var fontSize = 0.0;
            var baselineY = bbox.Bottom;
            if (word.Letters.Count > 0)
            {
                fontSize = word.Letters.Max(letter => letter.FontSize);
                baselineY = word.Letters[0].StartBaseLine.Y;
            }

            words.Add(new WordInfo(
                word.Text,
                bbox.Left,
                bbox.Bottom,
                bbox.Width,
                bbox.Height,
                fontSize,
                baselineY));
        }

        var blocks = BlockBuilder.Build(words, page.Height);

        // Detect tables and update block types.
        var updatedBlocks = TableDetector.DetectTables(words, blocks);

        return new ExtractedPage(
            page.Number,
            page.Width,
            page.Height,
            page.Text,
            page.NumberOfImages,
            new BlockBuildResult(updatedBlocks, blocks.MedianLineHeight, blocks.MedianFontSize));
    }
}