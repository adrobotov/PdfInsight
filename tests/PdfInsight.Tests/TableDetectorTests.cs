using PdfInsight.Core.Parsing;
using PdfInsight.Core.Models;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// Unit tests for <see cref="TableDetector"/> using synthetic word layouts, so the
/// column-alignment heuristic can be verified without a fixture PDF.
/// </summary>
public class TableDetectorTests
{
    private static WordInfo Word(string text, double x, double y, double width = 40, double height = 12) =>
        new(text, x, y, width, height, 12, y + 3);

    private static BlockBuildResult BuildResult(params PdfBlock[] blocks) =>
        new(blocks, 12, 12);

    private static PdfBlock Paragraph(string text, PdfRect bbox) => new()
    {
        Index = 0,
        Text = text,
        Type = BlockType.Paragraph,
        Bbox = bbox,
    };

    [Fact]
    public void Aligned_columns_are_marked_as_table()
    {
        // Three rows, three columns with regular ~20pt gaps -> a table.
        var words = new List<WordInfo>
        {
            // Row 1 (y=700)
            Word("Name", 72, 700), Word("Age", 152, 700), Word("City", 232, 700),
            // Row 2 (y=680)
            Word("Alice", 72, 680), Word("30", 152, 680), Word("London", 232, 680),
            // Row 3 (y=660)
            Word("Bob", 72, 660), Word("25", 152, 660), Word("Paris", 232, 660),
        };

        var blocks = new List<PdfBlock>
        {
            Paragraph("Name Age City", new PdfRect(72, 660, 200, 52)),
        };

        var result = TableDetector.DetectTables(words, BuildResult(blocks.ToArray()));

        var block = Assert.Single(result);
        Assert.Equal(BlockType.TableGuess, block.Type);

        // The block text is rebuilt as a Markdown table with one header + separator + body rows.
        var lines = block.Text.Split("\n").Select(l => l.TrimEnd('\r')).ToList();
        Assert.Equal("| Name | Age | City |", lines[0]);
        Assert.Equal("| --- | --- | --- |", lines[1]);
        Assert.Equal("| Alice | 30 | London |", lines[2]);
        Assert.Equal("| Bob | 25 | Paris |", lines[3]);
    }

    [Fact]
    public void Irregular_spacing_is_not_a_table()
    {
        // Three rows but wildly irregular gaps -> not a table.
        var words = new List<WordInfo>
        {
            Word("Name", 72, 700), Word("Age", 400, 700), Word("City", 120, 700),
            Word("Alice", 72, 680), Word("30", 500, 680), Word("London", 90, 680),
            Word("Bob", 72, 660), Word("25", 300, 660), Word("Paris", 200, 660),
        };

        var blocks = new List<PdfBlock>
        {
            Paragraph("Name Age City", new PdfRect(72, 660, 400, 52)),
        };

        var result = TableDetector.DetectTables(words, BuildResult(blocks.ToArray()));

        Assert.All(result, b => Assert.Equal(BlockType.Paragraph, b.Type));
    }

    [Fact]
    public void Fewer_than_three_rows_is_not_a_table()
    {
        // Only two aligned rows -> below the 3-row threshold.
        var words = new List<WordInfo>
        {
            Word("Name", 72, 700), Word("Age", 152, 700), Word("City", 232, 700),
            Word("Alice", 72, 680), Word("30", 152, 680), Word("London", 232, 680),
        };

        var blocks = new List<PdfBlock>
        {
            Paragraph("Name Age City", new PdfRect(72, 680, 200, 32)),
        };

        var result = TableDetector.DetectTables(words, BuildResult(blocks.ToArray()));

        Assert.All(result, b => Assert.Equal(BlockType.Paragraph, b.Type));
    }

    [Fact]
    public void Empty_words_returns_original_blocks()
    {
        var array = new[] { Paragraph("Hello", new PdfRect(72, 700, 100, 12)) };

        var result = TableDetector.DetectTables([], BuildResult(array));

        Assert.Same(array, result);
    }
}