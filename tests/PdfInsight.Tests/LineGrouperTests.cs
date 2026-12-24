using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// Golden tests for reading order: a two-column PDF must be read left column
/// first, full-width headings must stay in place, and running furniture
/// (headers, footers, footnotes) must be marked with its own block type.
/// </summary>
public class LineGrouperTests
{
    private static WordInfo Word(
        string text,
        double x,
        double baseline,
        double width = 40,
        double fontSize = 10) =>
        new(text, x, baseline, width, 10, fontSize, baseline);

    [Fact]
    public void Two_column_lines_are_ordered_left_column_first()
    {
        var words = new List<WordInfo>();
        for (var i = 0; i < 4; i++)
        {
            var y = 700 - i * 14;
            words.Add(Word($"Left{i}", 72, y));
            words.Add(Word($"Right{i}", 330, y));
        }

        var lines = LineGrouper.OrderForReading(words);

        Assert.Equal(8, lines.Count);
        Assert.Equal([0, 1, 2, 3], lines.Take(4).Select(l => l.Text[^1] - '0'));
        Assert.All(lines.Take(4), l => Assert.StartsWith("Left", l.Text));
        Assert.All(lines.Skip(4), l => Assert.StartsWith("Right", l.Text));
    }

    [Fact]
    public void Full_width_heading_stays_before_both_columns()
    {
        var words = new List<WordInfo>
        {
            // Heading: words run across the whole width with no gap.
            Word("Chapter", 72, 760, width: 60),
            Word("One", 140, 760, width: 40),
            Word("Two", 190, 760, width: 40),
            Word("Three", 240, 760, width: 50),
        };

        for (var i = 0; i < 3; i++)
        {
            var y = 700 - i * 14;
            words.Add(Word($"Left{i}", 72, y));
            words.Add(Word($"Right{i}", 330, y));
        }

        var lines = LineGrouper.OrderForReading(words);

        Assert.Equal("Chapter One Two Three", lines[0].Text);
        Assert.StartsWith("Left", lines[1].Text);
        Assert.StartsWith("Right", lines[lines.Count - 1].Text);
    }

    [Fact]
    public void Single_line_with_two_words_is_not_split_into_columns()
    {
        var words = new List<WordInfo>
        {
            Word("Right", 320, 700),
            Word("Left", 72, 700),
        };

        var lines = LineGrouper.OrderForReading(words);

        var line = Assert.Single(lines);
        Assert.Equal("Left Right", line.Text);
    }

    [Fact]
    public void Running_furniture_is_marked_by_position_and_font_size()
    {
        var words = new List<WordInfo>
        {
            Word("Header", 72, 770, fontSize: 10),
            Word("Body", 72, 700, fontSize: 11),
            Word("Text", 110, 700, fontSize: 11),
            Word("Page", 72, 20, fontSize: 10),
            Word("1", 100, 20, fontSize: 10),
            Word("1", 72, 60, width: 8, fontSize: 6),
            Word("Footnote", 85, 60, width: 60, fontSize: 6),
        };

        var result = BlockBuilder.Build(words, pageHeight: 792);

        Assert.Contains(result.Blocks, b => b.Type == BlockType.Header && b.Text.Contains("Header"));
        Assert.Contains(result.Blocks, b => b.Type == BlockType.Footer && b.Text.Contains("Page"));
        Assert.Contains(result.Blocks, b => b.Type == BlockType.Footnote && b.Text.Contains("Footnote"));
        Assert.Contains(result.Blocks, b => b.Type == BlockType.Paragraph && b.Text.Contains("Body"));
    }

    [Fact]
    public void Two_column_pdf_is_read_left_column_first()
    {
        var bytes = MinimalPdfBuilder.BuildTwoColumn(
            ["Left one", "Left two", "Left three", "Left four"],
            ["Right one", "Right two", "Right three", "Right four"]);
        var path = MinimalPdfBuilder.WriteBytesToTempFile(bytes);

        try
        {
            var (_, pages, _) = new PdfTextExtractor().Extract(path, [1]);

            var page = Assert.Single(pages);
            var blocks = page.Blocks.Blocks;

            Assert.Equal(2, blocks.Count);
            Assert.StartsWith("Left one", blocks[0].Text);
            Assert.Contains("Left four", blocks[0].Text);
            Assert.DoesNotContain("Right", blocks[0].Text);
            Assert.StartsWith("Right one", blocks[1].Text);
            Assert.Contains("Right four", blocks[1].Text);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
