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
}
