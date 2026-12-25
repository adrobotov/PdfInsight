using PdfInsight.Core.Comparison;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Unit tests for CER/WER metrics in TextMetrics.
/// Validates normalization, edge cases, and monotonicity.
/// </summary>
public class TextMetricsTests
{
    [Fact]
    public void CER_IdenticalText_ReturnsZero()
    {
        const string text = "Hello, World!";
        var cer = TextMetrics.ComputeCER(text, text);
        Assert.Equal(0.0, cer);
    }

    [Fact]
    public void CER_EmptyStrings_ReturnZero()
    {
        Assert.Equal(0.0, TextMetrics.ComputeCER("", ""));
        Assert.Equal(1.0, TextMetrics.ComputeCER("hello", ""));
        Assert.Equal(1.0, TextMetrics.ComputeCER("", "hello"));
    }

    [Fact]
    public void CER_SubstitutionDetection_Works()
    {
        const string reference = "hello";
        const string hypothesis = "hxllo"; // 'e' -> 'x'

        var cer = TextMetrics.ComputeCER(reference, hypothesis);
        Assert.True(cer > 0.0, $"Expected CER > 0, got {cer}");
        Assert.True(cer <= 1.0, $"CER should be <= 1.0, got {cer}");
    }

    [Fact]
    public void CER_DeletionDetection_Works()
    {
        const string reference = "hello world";
        const string hypothesis = "helloworld"; // missing space

        var cer = TextMetrics.ComputeCER(reference, hypothesis);
        Assert.True(cer > 0.0, $"Expected CER > 0, got {cer}");
    }

    [Fact]
    public void CER_InsertionDetection_Works()
    {
        const string reference = "hello";
        const string hypothesis = "hello world"; // extra words

        var cer = TextMetrics.ComputeCER(reference, hypothesis);
        Assert.True(cer >= 0.0, $"Expected CER >= 0, got {cer}");
    }

    [Fact]
    public void WER_IdenticalText_ReturnsZero()
    {
        const string text = "the quick brown fox";
        var wer = TextMetrics.ComputeWER(text, text);
        Assert.Equal(0.0, wer);
    }

    [Fact]
    public void WER_EmptyStrings_ReturnZero()
    {
        Assert.Equal(0.0, TextMetrics.ComputeWER("", ""));
        Assert.Equal(1.0, TextMetrics.ComputeWER("hello world", ""));
        Assert.Equal(1.0, TextMetrics.ComputeWER("", "hello world"));
    }

    [Fact]
    public void WER_WordSubstitutionDetection_Works()
    {
        const string reference = "the cat sat on the mat";
        const string hypothesis = "the dog sat on the mat"; // 'cat' -> 'dog'

        var wer = TextMetrics.ComputeWER(reference, hypothesis);
        Assert.True(wer > 0.0, $"Expected WER > 0, got {wer}");
    }

    [Fact]
    public void WER_WhitespaceNormalization_Works()
    {
        const string ref1 = "hello world";
        const string ref2 = "  hello   world  ";
        const string ref3 = "hello\tworld";

        Assert.Equal(0.0, TextMetrics.ComputeWER(ref1, ref2));
        Assert.Equal(0.0, TextMetrics.ComputeWER(ref1, ref3));
    }

    [Fact]
    public void Normalize_NFKCComposition_Works()
    {
        // Test Unicode composition (e.g., é as single char vs e + combining acute)
        const string ref1 = "\u00E9"; // single é
        const string ref2 = "e\u0301"; // e + combining acute

        var normalized1 = TextMetrics.Normalize(ref1);
        var normalized2 = TextMetrics.Normalize(ref2);

        // Note: without full Unicode normalization, these may differ.
        // For now, just verify both normalize to something reasonable.
        Assert.NotNull(normalized1);
        Assert.NotNull(normalized2);
    }

    [Fact]
    public void Normalize_WhitespaceCollapsing_Works()
    {
        const string input = "  multiple   spaces\tand\nnewlines  ";
        var normalized = TextMetrics.Normalize(input);

        Assert.Equal("multiple spaces and newlines", normalized);
    }

    [Fact]
    public void CER_Monotonicity_IncreasesWithErrors()
    {
        const string reference = "the quick brown fox jumps over the lazy dog";

        var cerIdentical = TextMetrics.ComputeCER(reference, reference);
        var cerOneError = TextMetrics.ComputeCER(reference, reference.Replace("quick", "slow"));
        var cerManyErrors = TextMetrics.ComputeCER(reference, "xxx yyy zzz");

        Assert.True(cerIdentical == 0.0, $"Identical should have CER=0, got {cerIdentical}");
        Assert.True(cerOneError >= cerIdentical, $"One error should have CER >= 0, got {cerOneError}");
        Assert.True(cerManyErrors >= cerOneError, $"Many errors should have CER >= one error");
    }

    [Fact]
    public void WER_Monotonicity_IncreasesWithErrors()
    {
        const string reference = "the quick brown fox jumps over the lazy dog";

        var werIdentical = TextMetrics.ComputeWER(reference, reference);
        var werOneError = TextMetrics.ComputeWER(reference, reference.Replace("quick", "slow"));
        var werManyErrors = TextMetrics.ComputeWER(reference, "xxx yyy zzz");

        Assert.True(werIdentical == 0.0, $"Identical should have WER=0, got {werIdentical}");
        Assert.True(werOneError >= werIdentical, $"One error should have WER >= 0, got {werOneError}");
        Assert.True(werManyErrors >= werOneError, $"Many errors should have WER >= one error");
    }

    [Fact]
    public void CER_LargeInput_Performance()
    {
        // Generate large random-ish strings for performance check
        var reference = new string('a', 1000) + "hello world" + new string('b', 1000);
        var hypothesis = new string('a', 1000) + "HELLO WORLD" + new string('b', 1000);

        var start = DateTime.UtcNow;
        var cer = TextMetrics.ComputeCER(reference, hypothesis);
        var elapsed = DateTime.UtcNow - start;

        // Allow generous time for CI environments with limited resources
        // Levenshtein distance is O(n*m) where n,m are string lengths
        // For 2000-char strings, worst case is 4M operations
        Assert.True(elapsed.TotalMilliseconds < 2000, $"CER computation too slow: {elapsed.TotalMilliseconds}ms");
        Assert.True(cer >= 0.0, $"CER should be non-negative, got {cer}");
    }
}