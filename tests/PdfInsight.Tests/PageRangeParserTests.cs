using PdfInsight.Core.Parsing;

namespace PdfInsight.Tests;

public class PageRangeParserTests
{
    [Fact]
    public void Null_spec_returns_all_pages()
    {
        var result = PageRangeParser.Parse(null, 10);

        Assert.Equal(Enumerable.Range(1, 10), result);
    }

    [Fact]
    public void Range_returns_inclusive_pages()
    {
        var result = PageRangeParser.Parse("5-7", 10);

        Assert.Equal([5, 6, 7], result);
    }

    [Fact]
    public void Comma_list_is_sorted_and_deduplicated()
    {
        var result = PageRangeParser.Parse("3,1,3", 10);

        Assert.Equal([1, 3], result);
    }

    [Fact]
    public void Reversed_range_is_normalized()
    {
        var result = PageRangeParser.Parse("10-5", 10);

        Assert.Equal(Enumerable.Range(5, 6), result);
    }

    [Fact]
    public void Out_of_range_pages_are_dropped()
    {
        var result = PageRangeParser.Parse("1-100", 10);

        Assert.Equal(Enumerable.Range(1, 10), result);
        Assert.Empty(PageRangeParser.Parse("0,11", 10));
    }

    [Fact]
    public void Invalid_spec_throws()
    {
        Assert.Throws<FormatException>(() => PageRangeParser.Parse("abc", 10));
    }

    [Fact]
    public void Empty_document_returns_nothing()
    {
        Assert.Empty(PageRangeParser.Parse("1-5", 0));
    }
}