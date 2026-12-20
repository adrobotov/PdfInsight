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
    public (int PageCount, IReadOnlyList<ExtractedPage> Pages) Extract(string path, IReadOnlyList<int> pageNumbers)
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

        return (document.NumberOfPages, pages);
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

        var blocks = BlockBuilder.Build(words);
        return new ExtractedPage(
            page.Number,
            page.Width,
            page.Height,
            page.Text,
            page.NumberOfImages,
            blocks);
    }
}