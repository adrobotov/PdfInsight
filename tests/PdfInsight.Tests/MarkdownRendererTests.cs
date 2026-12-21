using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;

namespace PdfInsight.Tests;

/// <summary>Markdown output for scored blocks.</summary>
public class MarkdownRendererTests
{
    private static PdfBlock Block(string text, BlockType type = BlockType.Paragraph) => new()
    {
        Index = 0,
        Text = text,
        Type = type,
        Bbox = new PdfRect(0, 0, 100, 12),
    };

    [Fact]
    public void Empty_input_renders_empty_string()
    {
        Assert.Equal(string.Empty, MarkdownRenderer.Render([]));
    }

    [Fact]
    public void Paragraphs_are_joined_with_a_blank_line()
    {
        var markdown = MarkdownRenderer.Render(
        [
            Block("First paragraph"),
            Block("Second paragraph"),
        ]);

        // AppendLine uses the platform newline (CRLF on Windows), so compare
        // by splitting on line breaks rather than a hard-coded "\n\n".
        Assert.Equal(["First paragraph", "", "Second paragraph"], markdown.Split("\n").Select(l => l.TrimEnd('\r')));
    }

    [Fact]
    public void Headings_are_prefixed_with_double_hash()
    {
        var markdown = MarkdownRenderer.Render([Block("Chapter One", BlockType.Heading)]);

        Assert.Equal("## Chapter One", markdown);
    }

    [Fact]
    public void Internal_whitespace_runs_are_collapsed()
    {
        var markdown = MarkdownRenderer.Render([Block("  too   many\t\tspaces  ")]);

        Assert.Equal("too many spaces", markdown);
    }

    [Fact]
    public void Whitespace_only_blocks_are_skipped()
    {
        var markdown = MarkdownRenderer.Render(
        [
            Block("   "),
            Block("kept"),
        ]);

        Assert.Equal("kept", markdown);
    }

    [Fact]
    public void Table_blocks_keep_their_markdown_line_breaks()
    {
        // TableDetector rebuilds table blocks as Markdown tables; the renderer must
        // preserve their line breaks instead of collapsing whitespace into one line.
        var table = "| Name | Age |\n| --- | --- |\n| Alice | 30 |";
        var markdown = MarkdownRenderer.Render([Block(table, BlockType.TableGuess)]);

        Assert.Equal(table, markdown);
    }

    [Fact]
    public void Table_block_is_separated_from_neighbour_by_a_blank_line()
    {
        var markdown = MarkdownRenderer.Render(
        [
            Block("Intro text"),
            Block("| A |\n| --- |\n| 1 |", BlockType.TableGuess),
        ]);

        Assert.Equal(
            ["Intro text", "", "| A |", "| --- |", "| 1 |"],
            markdown.Split("\n").Select(l => l.TrimEnd('\r')));
    }
}
