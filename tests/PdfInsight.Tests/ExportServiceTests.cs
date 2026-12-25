using PdfInsight.Core.Export;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for export service (stage 12.3).
/// </summary>
public class ExportServiceTests
{
    private readonly ExportService _service = new();

    [Fact]
    public void Export_TextFormat_ReturnsOriginal()
    {
        var content = "Hello world";
        var result = _service.Export(content, ExportFormat.Text);

        Assert.Equal(content, result);
    }

    [Fact]
    public void Export_MarkdownFormat_ConvertsToMarkdown()
    {
        var content = "Hello world\nThis is a test";
        var result = _service.Export(content, ExportFormat.Markdown);

        Assert.Contains("Hello world", result);
        Assert.Contains("This is a test", result);
    }

    [Fact]
    public void Export_LaTeXFormat_WrapsInDocument()
    {
        var content = "Hello world";
        var result = _service.Export(content, ExportFormat.LaTeX);

        Assert.Contains("\\documentclass{article}", result);
        Assert.Contains("\\begin{document}", result);
        Assert.Contains("\\end{document}", result);
        Assert.Contains("Hello world", result);
    }

    [Fact]
    public void Export_LaTeXFormat_EscapesSpecialChars()
    {
        var content = "Cost: $100 & 50%";
        var result = _service.Export(content, ExportFormat.LaTeX);

        Assert.Contains("\\$", result);
        Assert.Contains("\\&", result);
        Assert.Contains("\\%", result);
    }

    [Fact]
    public void Export_HTMLFormat_WrapsInHtml()
    {
        var content = "Hello world";
        var result = _service.Export(content, ExportFormat.HTML);

        Assert.Contains("<!DOCTYPE html>", result);
        Assert.Contains("<html>", result);
        Assert.Contains("<body>", result);
        Assert.Contains("Hello world", result);
        Assert.Contains("</html>", result);
    }

    [Fact]
    public void Export_HTMLFormat_EscapesSpecialChars()
    {
        var content = "<script>alert('test')</script>";
        var result = _service.Export(content, ExportFormat.HTML);

        Assert.Contains("&lt;", result);
        Assert.Contains("&gt;", result);
        Assert.DoesNotContain("<script>", result);
    }

    [Fact]
    public void ExportPages_MultiplePages_Concatenates()
    {
        var pages = new Dictionary<int, string>
        {
            [1] = "Page 1",
            [2] = "Page 2"
        };

        var result = _service.ExportPages(pages, ExportFormat.Text);

        Assert.Contains("Page 1", result);
        Assert.Contains("Page 2", result);
    }

    [Fact]
    public void ExportPages_MarkdownFormat_AddsSeparators()
    {
        var pages = new Dictionary<int, string>
        {
            [1] = "Page 1",
            [2] = "Page 2"
        };

        var result = _service.ExportPages(pages, ExportFormat.Markdown);

        Assert.Contains("---", result);
    }

    [Fact]
    public void ExportPages_LaTeXFormat_AddsNewpage()
    {
        var pages = new Dictionary<int, string>
        {
            [1] = "Page 1",
            [2] = "Page 2"
        };

        var result = _service.ExportPages(pages, ExportFormat.LaTeX);

        Assert.Contains("\\newpage", result);
    }

    [Fact]
    public void ExportFormat_Enum_HasAllValues()
    {
        Assert.Equal(0, (int)ExportFormat.Text);
        Assert.Equal(1, (int)ExportFormat.Markdown);
        Assert.Equal(2, (int)ExportFormat.LaTeX);
        Assert.Equal(3, (int)ExportFormat.HTML);
    }
}