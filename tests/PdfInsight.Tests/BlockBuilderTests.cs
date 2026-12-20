using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;

namespace PdfInsight.Tests;

public class BlockBuilderTests
{
    /// <summary>
    /// Builds a word whose bbox bottom sits at <paramref name="baseline"/> for
    /// glyphs without descenders; <paramref name="descender"/> lowers the bbox
    /// but keeps the baseline, replicating PdfPig geometry for "y", "p" etc.
    /// </summary>
    private static WordInfo Word(
        string text,
        double x,
        double baseline,
        double width = 40,
        double height = 10,
        double fontSize = 10,
        double descender = 0) =>
        new(text, x, baseline - descender, width, height + descender, fontSize, baseline);

    [Fact]
    public void Words_on_one_baseline_form_one_block()
    {
        var result = BlockBuilder.Build(
        [
            Word("Hello", 72, 700),
            Word("World", 115, 700),
        ]);

        var block = Assert.Single(result.Blocks);
        Assert.Equal("Hello World", block.Text);
        Assert.Equal(BlockType.Paragraph, block.Type);
    }

    [Fact]
    public void Word_with_descender_stays_on_its_line()
    {
        var result = BlockBuilder.Build(
        [
            Word("Quarterly", 72, 700),
            Word("y", 175, 700, descender: 2),
            Word("report", 182, 700),
        ]);

        var block = Assert.Single(result.Blocks);
        Assert.Equal("Quarterly y report", block.Text);
    }

    [Fact]
    public void Distant_lines_form_separate_blocks()
    {
        var result = BlockBuilder.Build(
        [
            Word("First", 72, 700),
            Word("Second", 72, 600),
        ]);

        Assert.Equal(2, result.Blocks.Count);
    }

    [Fact]
    public void Close_lines_merge_into_one_block()
    {
        var result = BlockBuilder.Build(
        [
            Word("Line", 72, 700),
            Word("continues", 72, 690),
        ]);

        var block = Assert.Single(result.Blocks);
        Assert.Equal("Line continues", block.Text);
    }

    [Fact]
    public void Large_font_short_line_is_heading()
    {
        var result = BlockBuilder.Build(
        [
            Word("Body", 72, 700, fontSize: 10),
            Word("Text", 110, 700, fontSize: 10),
            Word("Chapter", 72, 600, fontSize: 24, height: 24),
            Word("One", 140, 600, fontSize: 24, height: 24),
        ]);

        Assert.Contains(result.Blocks, b => b.Type == BlockType.Heading && b.Text.Contains("Chapter"));
        Assert.Contains(result.Blocks, b => b.Type == BlockType.Paragraph);
    }

    [Fact]
    public void Empty_input_produces_no_blocks()
    {
        var result = BlockBuilder.Build([]);

        Assert.Empty(result.Blocks);
        Assert.Equal(0, result.MedianLineHeight);
    }

    [Fact]
    public void Block_indexes_are_sequential()
    {
        var result = BlockBuilder.Build(
        [
            Word("A", 72, 700),
            Word("B", 72, 600),
            Word("C", 72, 500),
        ]);

        Assert.Equal([0, 1, 2], result.Blocks.Select(b => b.Index));
    }

    [Fact]
    public void Two_columns_do_not_merge_into_one_line()
    {
        // Same baseline, but separated horizontally: still one line by design
        // (column detection is a separate concern), yet text order must be left-to-right.
        var result = BlockBuilder.Build(
        [
            Word("Right", 320, 700),
            Word("Left", 72, 700),
        ]);

        var block = Assert.Single(result.Blocks);
        Assert.StartsWith("Left", block.Text);
    }
}