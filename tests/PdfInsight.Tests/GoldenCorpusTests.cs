using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// TEST-3: golden-corpus snapshot tests. Each fixture in <c>tests/fixtures</c> is a
/// synthetic PDF with a known layout; the tests pin the extraction quality (reading
/// order, table reconstruction, furniture classification, formula text, scanned routing).
/// </summary>
public class GoldenCorpusTests
{
    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    /// <summary>Runs the text-layer part of the pipeline on a fixture page.</summary>
    private static ParsedPage Parse(string name)
    {
        var path = Fixture(name);
        Assert.True(File.Exists(path), $"Fixture missing: {path}");

        var (_, pages, _) = new PdfTextExtractor().Extract(path, [1]);
        var page = Assert.Single(pages);

        var router = new PageRouter(new RouterOptions());
        var scorer = new ConfidenceScorer(new ScoringOptions());

        var kind = router.Classify(page.Text, page.ImageCount);
        var scored = page.Blocks.Blocks
            .Select(block => scorer.Score(block, new ScoringContext(false, false)))
            .ToList();

        var markdown = kind == PageKind.Scanned
            ? string.Empty
            : MarkdownRenderer.Render(scored);

        return new ParsedPage
        {
            Page = page.Number,
            Kind = kind,
            Engine = "text_layer",
            Markdown = markdown,
            Confidence = Math.Round(scorer.ComputePageConfidence(scored), 3),
            Blocks = scored,
        };
    }

    [Fact]
    public void Single_column_fixture_preserves_reading_order()
    {
        var page = Parse("single-column.pdf");

        Assert.Equal(PageKind.Text, page.Kind);
        var markdown = page.Markdown;
        var first = markdown.IndexOf("Annual Report 2026", StringComparison.Ordinal);
        var second = markdown.IndexOf("Revenue grew", StringComparison.Ordinal);
        var third = markdown.IndexOf("Operating costs", StringComparison.Ordinal);
        var fourth = markdown.IndexOf("Net profit", StringComparison.Ordinal);

        Assert.True(first >= 0, markdown);
        Assert.True(second > first, markdown);
        Assert.True(third > second, markdown);
        Assert.True(fourth > third, markdown);
    }

    [Fact]
    public void Two_column_fixture_reads_the_left_column_before_the_right_one()
    {
        var page = Parse("two-column.pdf");

        Assert.Equal(PageKind.Text, page.Kind);
        var markdown = page.Markdown;

        var intro = markdown.IndexOf("Introduction", StringComparison.Ordinal);
        var leftEnd = markdown.IndexOf("Costs stayed flat.", StringComparison.Ordinal);
        var abstractStart = markdown.IndexOf("Abstract", StringComparison.Ordinal);
        var rightEnd = markdown.IndexOf("Further work is needed.", StringComparison.Ordinal);

        Assert.True(intro >= 0, markdown);
        Assert.True(leftEnd > intro, markdown);
        Assert.True(abstractStart > leftEnd, markdown);
        Assert.True(rightEnd > abstractStart, markdown);
    }

    [Fact]
    public void Table_fixture_renders_a_markdown_table()
    {
        var page = Parse("table.pdf");
        var actual = GoldenFile.Normalise(page.Markdown);

        Assert.Contains(page.Blocks, block => block.Type == BlockType.TableGuess);
        Assert.Equal(GoldenFile.Expected("table.md", actual), actual);
    }

    [Fact]
    public void Two_column_table_fixture_renders_a_markdown_table()
    {
        var page = Parse("table-2col.pdf");
        var actual = GoldenFile.Normalise(page.Markdown);

        Assert.Contains(page.Blocks, block => block.Type == BlockType.TableGuess);
        Assert.Equal(GoldenFile.Expected("table-2col.md", actual), actual);
    }

    [Fact]
    public void Furniture_fixture_marks_running_header_and_footer()
    {
        var page = Parse("furniture.pdf");

        var header = Assert.Single(page.Blocks, block => block.Type == BlockType.Header);
        var footer = Assert.Single(page.Blocks, block => block.Type == BlockType.Footer);
        Assert.Contains("Annual Report 2026", header.Text);
        Assert.Contains("Page 1 of 1", footer.Text);

        // The body stays a plain paragraph between the furniture blocks.
        var body = Assert.Single(page.Blocks, block =>
            block.Type == BlockType.Paragraph && block.Text.Contains("ordinary text"));
        Assert.True(header.Bbox.Top > body.Bbox.Top);
        Assert.True(footer.Bbox.Bottom < body.Bbox.Bottom);
    }

    [Fact]
    public void Formula_fixture_keeps_formula_text_at_full_confidence()
    {
        var page = Parse("formula.pdf");

        Assert.Contains("E = mc^2", page.Markdown);
        Assert.Contains("a^2 + b^2 = c^2", page.Markdown);
        Assert.Empty(page.Blocks.SelectMany(block => block.Flags));
        Assert.True(page.Confidence >= 0.9, $"confidence was {page.Confidence}");
    }

    [Fact]
    public void Scanned_fixture_is_routed_as_scanned_with_empty_markdown()
    {
        var page = Parse("scanned-like.pdf");

        Assert.Equal(PageKind.Scanned, page.Kind);
        Assert.Equal(string.Empty, page.Markdown);
        Assert.Empty(page.Blocks);
    }

    /// <summary>
    /// CORE-15 calibration: on the clean fixtures the scorer must not raise any
    /// garbage flag and must keep every block above the low-confidence threshold,
    /// i.e. no false positives on real document text.
    /// </summary>
    [Theory]
    [InlineData("single-column.pdf")]
    [InlineData("two-column.pdf")]
    [InlineData("table.pdf")]
    [InlineData("table-2col.pdf")]
    [InlineData("furniture.pdf")]
    [InlineData("formula.pdf")]
    public void Clean_fixtures_produce_no_garbage_flags(string fixture)
    {
        var page = Parse(fixture);
        var options = new ScoringOptions();

        Assert.NotEmpty(page.Blocks);
        foreach (var block in page.Blocks)
        {
            Assert.DoesNotContain("digit_garbage", block.Flags);
            Assert.DoesNotContain("replacement_chars", block.Flags);
            Assert.DoesNotContain("garbled_words", block.Flags);
            Assert.True(
                block.Confidence >= options.LowConfidenceThreshold,
                $"block '{block.Text}' scored {block.Confidence} with flags [{string.Join(", ", block.Flags)}]");
        }
    }
}