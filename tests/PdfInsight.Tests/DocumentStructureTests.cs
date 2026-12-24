using PdfInsight.Core.Parsing;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// CORE-16: document structure extraction. A synthetic PDF with an outline, a link,
/// a note annotation and an image must be read back faithfully.
/// </summary>
public class DocumentStructureTests : IDisposable
{
    private readonly string _path = MinimalPdfBuilder.WriteBytesToTempFile(MinimalPdfBuilder.BuildWithStructure());

    public void Dispose()
    {
        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public void Outline_is_read_with_nesting_and_target_pages()
    {
        var structure = new PdfStructureExtractor().Extract(_path);

        Assert.Equal(2, structure.PagesTotal);
        Assert.Equal(2, structure.Outline.Count);

        var chapter1 = structure.Outline[0];
        Assert.Equal("Chapter 1", chapter1.Title);
        Assert.Equal(0, chapter1.Level);
        Assert.Equal(1, chapter1.Page);

        var section = Assert.Single(chapter1.Children);
        Assert.Equal("Section 1.1", section.Title);
        Assert.Equal(1, section.Level);
        Assert.Equal(1, section.Page);

        var chapter2 = structure.Outline[1];
        Assert.Equal("Chapter 2", chapter2.Title);
        Assert.Equal(0, chapter2.Level);
        Assert.Equal(2, chapter2.Page);
        Assert.Empty(chapter2.Children);
    }

    [Fact]
    public void Hyperlinks_are_read_with_uri_text_and_bounds()
    {
        var structure = new PdfStructureExtractor().Extract(_path);

        var link = Assert.Single(structure.Links);
        Assert.Equal(1, link.Page);
        Assert.Equal("https://example.com/docs", link.Uri);
        Assert.Contains("Chapter one introduction", link.Text);
        Assert.Equal(4, link.Bounds.Length);
    }

    [Fact]
    public void Non_link_annotations_are_read_with_type_and_content()
    {
        var structure = new PdfStructureExtractor().Extract(_path);

        var annotation = Assert.Single(structure.Annotations);
        Assert.Equal(1, annotation.Page);
        Assert.Equal("text", annotation.Type);
        Assert.Equal("Reviewer note", annotation.Content);
        Assert.Equal(4, annotation.Bounds.Length);
    }

    [Fact]
    public void Images_are_read_with_pixel_size_and_bounds()
    {
        var structure = new PdfStructureExtractor().Extract(_path);

        var image = Assert.Single(structure.Images);
        Assert.Equal(1, image.Page);
        Assert.Equal(1, image.WidthInSamples);
        Assert.Equal(1, image.HeightInSamples);
        Assert.Equal(4, image.Bounds.Length);
    }

    [Fact]
    public void Page_range_limits_links_and_images_but_keeps_the_whole_outline()
    {
        var structure = new PdfStructureExtractor().Extract(_path, "2");

        Assert.Equal(2, structure.PagesTotal);
        Assert.Equal(2, structure.Outline.Count);
        Assert.Empty(structure.Links);
        Assert.Empty(structure.Annotations);
        Assert.Empty(structure.Images);
    }

    [Fact]
    public void Document_without_structure_returns_empty_lists()
    {
        var plain = MinimalPdfBuilder.WriteToTempFile("Plain text without structure");
        try
        {
            var structure = new PdfStructureExtractor().Extract(plain);

            Assert.Equal(1, structure.PagesTotal);
            Assert.Empty(structure.Outline);
            Assert.Empty(structure.Links);
            Assert.Empty(structure.Annotations);
            Assert.Empty(structure.Images);
        }
        finally
        {
            File.Delete(plain);
        }
    }
}