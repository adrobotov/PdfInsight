using PdfInsight.Core.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Outline;

namespace PdfInsight.Core.Parsing;

/// <summary>
/// Thin PdfPig adapter for document-level structure: bookmarks (outline), hyperlinks,
/// annotations and placed images. Complements <see cref="PdfTextExtractor"/>, which
/// only reads the text layer.
/// </summary>
public sealed class PdfStructureExtractor
{
    /// <summary>
    /// Reads the document structure. <paramref name="pageRange"/> limits which pages are
    /// scanned for links, annotations and images; the outline always covers the whole
    /// document. An empty range means all pages.
    /// </summary>
    public DocumentStructure Extract(string path, string? pageRange = null)
    {
        using var stream = File.OpenRead(path);
        using var document = PdfDocument.Open(stream);

        var pageNumbers = PageRangeParser.Parse(pageRange, document.NumberOfPages);
        var links = new List<DocumentLink>();
        var annotations = new List<DocumentAnnotation>();
        var images = new List<DocumentImage>();

        foreach (var number in pageNumbers)
        {
            var page = document.GetPage(number);
            ReadPage(page, number, links, annotations, images);
        }

        var outline = ReadOutline(document);

        return new DocumentStructure
        {
            File = Path.GetFileName(path),
            PagesTotal = document.NumberOfPages,
            Outline = outline,
            Links = links,
            Annotations = annotations,
            Images = images,
        };
    }

    private static void ReadPage(
        Page page,
        int number,
        List<DocumentLink> links,
        List<DocumentAnnotation> annotations,
        List<DocumentImage> images)
    {
        foreach (var hyperlink in page.GetHyperlinks())
        {
            links.Add(new DocumentLink
            {
                Page = number,
                Uri = hyperlink.Uri,
                Text = string.IsNullOrWhiteSpace(hyperlink.Text) ? null : hyperlink.Text,
                Bounds = ToArray(hyperlink.Bounds),
            });
        }

        foreach (var annotation in page.GetAnnotations())
        {
            // Link annotations are reported through the links list; keeping them out of
            // the annotations list avoids duplicates in the response.
            if (annotation.Type == AnnotationType.Link)
            {
                continue;
            }

            annotations.Add(new DocumentAnnotation
            {
                Page = number,
                Type = ToSnakeCase(annotation.Type.ToString()),
                Content = string.IsNullOrWhiteSpace(annotation.Content) ? null : annotation.Content,
                Name = string.IsNullOrWhiteSpace(annotation.Name) ? null : annotation.Name,
                Bounds = ToArray(annotation.Rectangle),
            });
        }

        foreach (var image in page.GetImages())
        {
            images.Add(new DocumentImage
            {
                Page = number,
                WidthInSamples = image.WidthInSamples,
                HeightInSamples = image.HeightInSamples,
                Bounds = ToArray(image.BoundingBox),
            });
        }
    }

    private static IReadOnlyList<OutlineNode> ReadOutline(PdfDocument document)
    {
        if (!document.TryGetBookmarks(out var bookmarks) || bookmarks is null)
        {
            return [];
        }

        return bookmarks.Roots.Select(root => ToNode(root, level: 0)).ToList();
    }

    private static OutlineNode ToNode(BookmarkNode node, int level)
    {
        var page = node is DocumentBookmarkNode documentNode ? documentNode.PageNumber : (int?)null;
        var uri = node is UriBookmarkNode uriNode ? uriNode.Uri : null;
        var file = node is ExternalBookmarkNode externalNode ? externalNode.FileName : null;

        return new OutlineNode
        {
            Title = node.Title ?? string.Empty,
            Level = level,
            Page = page,
            Uri = uri,
            File = file,
            Children = node.Children.Select(child => ToNode(child, level + 1)).ToList(),
        };
    }

    private static double[] ToArray(UglyToad.PdfPig.Core.PdfRectangle rectangle) =>
        [rectangle.Left, rectangle.Bottom, rectangle.Width, rectangle.Height];

    private static string ToSnakeCase(string value) =>
        System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(value);
}