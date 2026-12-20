using PdfInsight.Core.Comparison;

namespace PdfInsight.Tests;

public class TextComparerTests
{
    [Fact]
    public void Tokenize_splits_on_non_alphanumeric_and_lowercases()
    {
        var tokens = TextComparer.Tokenize("Total: 1,234.56 USD");

        Assert.Equal(["total", "1", "234", "56", "usd"], tokens);
    }

    [Fact]
    public void Tokenize_of_empty_text_is_empty()
    {
        Assert.Empty(TextComparer.Tokenize(""));
        Assert.Empty(TextComparer.Tokenize("   \n  "));
    }

    [Fact]
    public void Identical_sequences_align_perfectly()
    {
        var tokens = TextComparer.Tokenize("The quick brown fox");

        var alignment = TextComparer.Align(tokens, tokens);

        Assert.Equal(1.0, alignment.Similarity);
        Assert.True(alignment.Exact);
        Assert.Empty(alignment.MissingInB);
        Assert.Empty(alignment.ExtraInB);
    }

    [Fact]
    public void One_replaced_token_lowers_similarity_slightly()
    {
        var a = TextComparer.Tokenize("Invoice number 10023 total 500");
        var b = TextComparer.Tokenize("Invoice number 90023 total 500");

        var alignment = TextComparer.Align(a, b);

        // 5 tokens, 1 differs -> 1 - 1/5.
        Assert.Equal(0.8, alignment.Similarity, 3);

        // "missing in B" = present in A (text layer) but absent from B (VLM).
        Assert.Equal(["10023"], alignment.MissingInB);
        Assert.Equal(["90023"], alignment.ExtraInB);
    }

    [Fact]
    public void Disjoint_sequences_have_zero_similarity()
    {
        var alignment = TextComparer.Align(
            TextComparer.Tokenize("alpha beta"),
            TextComparer.Tokenize("gamma delta"));

        Assert.Equal(0, alignment.Similarity);
    }

    [Fact]
    public void Empty_side_yields_zero_similarity()
    {
        var alignment = TextComparer.Align(TextComparer.Tokenize("text"), []);

        Assert.Equal(0, alignment.Similarity);
        Assert.Equal(["text"], alignment.MissingInB);
        Assert.Empty(alignment.ExtraInB);
    }

    [Fact]
    public void Both_empty_is_perfect_agreement()
    {
        var alignment = TextComparer.Align([], []);

        Assert.Equal(1.0, alignment.Similarity);
    }

    [Fact]
    public void Repeated_tokens_are_compared_as_multisets()
    {
        // "the" appears twice on the left and once on the right: one extra token.
        var a = TextComparer.Tokenize("the the cat");
        var b = TextComparer.Tokenize("the cat");

        var alignment = TextComparer.Align(a, b);

        Assert.Equal(["the"], alignment.MissingInB);
        Assert.Equal(0.667, alignment.Similarity, 3);
    }

    [Fact]
    public void Reported_differences_are_capped()
    {
        var a = Enumerable.Range(0, 60).Select(i => $"tok{i}").ToList();
        var alignment = TextComparer.Align(a, []);

        Assert.Equal(TextComparer.MaxReportedTokens, alignment.MissingInB.Count);
    }

    [Fact]
    public void Verdict_maps_similarity_to_labels()
    {
        Assert.Equal("agree", TextComparer.Verdict(0.95, false, false));
        Assert.Equal("agree", TextComparer.Verdict(0.9, false, false));
        Assert.Equal("partial", TextComparer.Verdict(0.75, false, false));
        Assert.Equal("disagree", TextComparer.Verdict(0.2, false, false));
    }

    [Fact]
    public void Verdict_flags_vlm_only_and_text_only_pages()
    {
        Assert.Equal("vlm_only", TextComparer.Verdict(0, true, false));
        Assert.Equal("text_only", TextComparer.Verdict(0, false, true));
    }
}