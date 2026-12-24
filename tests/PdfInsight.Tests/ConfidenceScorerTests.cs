using PdfInsight.Core.Models;
using PdfInsight.Core.Scoring;

namespace PdfInsight.Tests;

public class ConfidenceScorerTests
{
    private static readonly ScoringOptions Options = new();
    private static readonly ScoringContext Clean = new(OverlapsNeighbor: false, ReadingOrderJump: false);

    private static PdfBlock Block(string text) => new()
    {
        Index = 0,
        Text = text,
        Type = BlockType.Paragraph,
        Bbox = new PdfRect(0, 0, 100, 12),
    };

    [Fact]
    public void Clean_text_keeps_full_confidence()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("The quick brown fox jumps"), Clean);

        Assert.Equal(1.0, scored.Confidence);
        Assert.Empty(scored.Flags);
    }

    [Fact]
    public void Digit_garbage_is_flagged()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("1a2b3c4d5e6f7g"), Clean);

        Assert.Contains("digit_garbage", scored.Flags);
        Assert.True(scored.Confidence < 1.0);
    }

    [Fact]
    public void Pure_number_is_not_garbage()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("1234567890"), Clean);

        Assert.DoesNotContain("digit_garbage", scored.Flags);
    }

    [Fact]
    public void Special_characters_are_flagged()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("▒▒▓▓██░░▒▒▓▓██░░"), Clean);

        Assert.Contains("special_chars", scored.Flags);
    }

    [Fact]
    public void Fragmented_words_are_flagged()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("a b c d e f g"), Clean);

        Assert.Contains("fragmented", scored.Flags);
    }

    [Fact]
    public void Neighbor_context_reduces_confidence()
    {
        var context = new ScoringContext(OverlapsNeighbor: true, ReadingOrderJump: true);
        var scored = new ConfidenceScorer(Options).Score(Block("Normal text here"), context);

        Assert.Equal(0.7, scored.Confidence, 3);
        Assert.Contains("overlap", scored.Flags);
        Assert.Contains("reading_order_jump", scored.Flags);
    }

    [Fact]
    public void Confidence_is_clamped_to_zero()
    {
        var context = new ScoringContext(OverlapsNeighbor: true, ReadingOrderJump: true);
        var scored = new ConfidenceScorer(Options).Score(Block("1a2b3c▒▒▓▓██░░ a b c d e"), context);

        Assert.InRange(scored.Confidence, 0.0, 1.0);
    }

    [Fact]
    public void Table_with_digits_is_not_flagged_as_garbage()
    {
        // Tables legitimately contain digits (prices, counts); the digit-garbage and
        // fragmentation heuristics must not fire on TableGuess blocks.
        var table = new PdfBlock
        {
            Index = 0,
            Text = "| Item | Price | Qty |\n| --- | --- | --- |\n| Widget | 12.50 | 3 |",
            Type = BlockType.TableGuess,
            Bbox = new PdfRect(0, 0, 100, 12),
        };

        var scored = new ConfidenceScorer(Options).Score(table, Clean);

        Assert.DoesNotContain("digit_garbage", scored.Flags);
        Assert.DoesNotContain("fragmented", scored.Flags);
        Assert.Equal(1.0, scored.Confidence);
    }

    [Fact]
    public void Replacement_chars_are_flagged()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("Invoice \uFFFD total \uFFFD due"), Clean);

        Assert.Contains("replacement_chars", scored.Flags);
        Assert.True(scored.Confidence < 1.0);
    }

    [Fact]
    public void Control_chars_are_flagged()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("Report\u0001body"), Clean);

        Assert.Contains("replacement_chars", scored.Flags);
    }

    [Fact]
    public void Garbled_words_are_flagged()
    {
        // Vowel-less clusters are typical OCR garbage.
        var scored = new ConfidenceScorer(Options).Score(Block("bdhskf tkrnm qswxpl"), Clean);

        Assert.Contains("garbled_words", scored.Flags);
        Assert.True(scored.Confidence < 1.0);
    }

    [Fact]
    public void Repeated_characters_are_flagged()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("teeeeext hxereee"), Clean);

        Assert.Contains("garbled_words", scored.Flags);
    }

    [Fact]
    public void Normal_words_are_not_garbled()
    {
        var scored = new ConfidenceScorer(Options).Score(Block("The quarterly report summary"), Clean);

        Assert.DoesNotContain("garbled_words", scored.Flags);
        Assert.Equal(1.0, scored.Confidence);
    }
}