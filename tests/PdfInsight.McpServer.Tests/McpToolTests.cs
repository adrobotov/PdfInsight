using PdfInsight.McpServer.Tools;
using PdfInsight.Tests.Support;

namespace PdfInsight.McpServer.Tests;

/// <summary>
/// End-to-end tests for the MCP tool surface: each tool is driven with a real
/// <see cref="PdfInsight.Core.Pipeline.PdfParsePipeline"/> wired to a fake
/// llama-server, and the returned <c>CallToolResult</c> is asserted.
/// </summary>
public class McpToolTests : IAsyncLifetime
{
    private readonly List<string> _tempFiles = [];
    private string _cacheDirectory = string.Empty;
    private FakeLlamaServer _server = null!;

    public Task InitializeAsync()
    {
        _server = FakeLlamaServer.Start();
        _cacheDirectory = TestPipeline.NewCacheDirectory();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var file in _tempFiles)
        {
            try { File.Delete(file); } catch (IOException) { }
        }

        try
        {
            if (Directory.Exists(_cacheDirectory))
            {
                Directory.Delete(_cacheDirectory, recursive: true);
            }
        }
        catch (IOException) { }

        await _server.DisposeAsync();
    }

    private string TempPdf(string text)
    {
        var path = MinimalPdfBuilder.WriteToTempFile(text);
        _tempFiles.Add(path);
        return path;
    }

    private PdfInsight.Core.Pipeline.PdfParsePipeline Pipeline() =>
        TestPipeline.Create(_server.BaseUrl, _cacheDirectory, PopplerLocator.Find());

    /// <summary>Extracts the JSON text payload of a successful tool result.</summary>
    private static string Text(ModelContextProtocol.Protocol.CallToolResult result) =>
        Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(Assert.Single(result.Content)).Text;

    [Fact]
    public async Task Parse_pdf_tool_returns_json_with_pages_and_summary()
    {
        var tool = new ParsePdfTool(Pipeline());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.ParsePdfAsync(path, "fast");

        Assert.NotEqual(true, result.IsError);
        var json = Text(result);
        Assert.Contains("\"pages_total\":1", json);
        Assert.Contains("\"text_layer\"", json);
        Assert.Contains("Quarterly report summary", json);
    }

    [Fact]
    public async Task Parse_pdf_tool_reports_missing_file_as_readable_error()
    {
        var tool = new ParsePdfTool(Pipeline());

        var result = await tool.ParsePdfAsync(Path.Combine(Path.GetTempPath(), "no-such.pdf"), "fast");

        Assert.Equal(true, result.IsError);
        Assert.Contains("File not found", Text(result));
    }

    [Fact]
    public async Task Parse_pdf_tool_reports_unknown_mode_as_invalid_argument()
    {
        var tool = new ParsePdfTool(Pipeline());
        var path = TempPdf("Mode check with enough characters here");

        var result = await tool.ParsePdfAsync(path, "turbo");

        Assert.Equal(true, result.IsError);
        Assert.Contains("Invalid argument", Text(result));
    }

    [Fact]
    public async Task Inspect_region_tool_returns_vlm_markdown_and_png_path()
    {
        var poppler = PopplerLocator.Find();
        if (poppler is null)
        {
            return;
        }

        _server.Reply = "| Total | 500 |";
        var tool = new InspectRegionTool(Pipeline());
        var path = TempPdf("Invoice total 500 units with enough characters");

        var result = await tool.InspectRegionAsync(path, 1, [72, 640, 200, 50]);

        Assert.NotEqual(true, result.IsError);
        var json = Text(result);
        Assert.Contains("| Total | 500 |", json);
        Assert.Contains("markdown", json);
        Assert.Contains(".png", json);
    }

    [Fact]
    public async Task Inspect_region_tool_reports_malformed_bbox_as_error()
    {
        var tool = new InspectRegionTool(Pipeline());
        var path = TempPdf("Anything");

        var result = await tool.InspectRegionAsync(path, 1, [1, 2, 3]);

        Assert.Equal(true, result.IsError);
        Assert.Contains("Invalid argument", Text(result));
    }

    [Fact]
    public async Task Diff_engines_tool_reports_agreement_for_identical_text()
    {
        var poppler = PopplerLocator.Find();
        if (poppler is null)
        {
            return;
        }

        _server.Reply = "Quarterly report summary with enough characters";
        var tool = new DiffEnginesTool(Pipeline());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.DiffEnginesAsync(path, "1");

        Assert.NotEqual(true, result.IsError);
        var json = Text(result);
        Assert.Contains("agree", json);
        Assert.Contains("\"vlm_available\":true", json);
    }

    [Fact]
    public async Task Diff_engines_tool_survives_vlm_being_down()
    {
        _server.Healthy = false;
        var tool = new DiffEnginesTool(Pipeline());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.DiffEnginesAsync(path, "1");

        // The tool must not surface an error: it degrades gracefully.
        Assert.NotEqual(true, result.IsError);
        Assert.Contains("\"vlm_available\":false", Text(result));
    }
}
