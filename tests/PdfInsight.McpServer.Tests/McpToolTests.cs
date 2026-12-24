using PdfInsight.Core.Rendering;
using PdfInsight.McpTools.Tools;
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
    private string _fetchDirectory = string.Empty;
    private FakeLlamaServer _server = null!;

    public Task InitializeAsync()
    {
        _server = FakeLlamaServer.Start();
        _cacheDirectory = TestPipeline.NewCacheDirectory();
        _fetchDirectory = TestPipeline.NewCacheDirectory();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        foreach (var file in _tempFiles)
        {
            try { File.Delete(file); } catch (IOException) { }
        }

        foreach (var directory in new[] { _cacheDirectory, _fetchDirectory })
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (IOException) { }
        }

        await _server.DisposeAsync();
    }

    private string TempPdf(string text)
    {
        var path = MinimalPdfBuilder.WriteToTempFile(text);
        _tempFiles.Add(path);
        return path;
    }

    private PdfInsight.Core.Pipeline.PdfParsePipeline Pipeline() =>
        TestPipeline.Create(_server.BaseUrl, _cacheDirectory, PopplerLocator.Find(skipOnMissing: true));

    /// <summary>Resolver wired to a local download directory; loopback URLs are allowed in tests.</summary>
    private PdfInsight.McpTools.PdfSourceResolver Resolver()
    {
        var fetch = new PdfInsight.Core.Fetch.RemoteFetchService(
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }),
            Microsoft.Extensions.Options.Options.Create(new PdfInsight.Core.Fetch.FetchOptions
            {
                Directory = _fetchDirectory,
                AllowPrivateNetworks = true,
            }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PdfInsight.Core.Fetch.RemoteFetchService>.Instance);

        return new PdfInsight.McpTools.PdfSourceResolver(
            fetch,
            new PdfInsight.Core.Security.AllowAllFileAccessPolicy());
    }

    /// <summary>Extracts the JSON text payload of a successful tool result.</summary>
    private static string Text(ModelContextProtocol.Protocol.CallToolResult result) =>
        Assert.IsType<ModelContextProtocol.Protocol.TextContentBlock>(
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Single()).Text;

    [Fact]
    public async Task Parse_pdf_tool_returns_json_with_pages_and_summary()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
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
        var tool = new ParsePdfTool(Pipeline(), Resolver());

        var result = await tool.ParsePdfAsync(Path.Combine(Path.GetTempPath(), "no-such.pdf"), "fast");

        Assert.Equal(true, result.IsError);
        Assert.Contains("File not found", Text(result));
    }

    [Fact]
    public async Task Parse_pdf_tool_missing_file_carries_structured_error_contract()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());

        var result = await tool.ParsePdfAsync(Path.Combine(Path.GetTempPath(), "no-such.pdf"), "fast");

        Assert.Equal(true, result.IsError);
        var structured = result.StructuredContent;
        Assert.NotNull(structured);
        Assert.Equal("file_not_found", structured.Value.GetProperty("code").GetString());
        Assert.Contains("File not found", structured.Value.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Parse_pdf_tool_unknown_mode_carries_invalid_argument_code()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Mode check with enough characters here");

        var result = await tool.ParsePdfAsync(path, "turbo");

        Assert.Equal(true, result.IsError);
        var structured = result.StructuredContent;
        Assert.NotNull(structured);
        Assert.Equal("invalid_argument", structured.Value.GetProperty("code").GetString());
        Assert.Equal("mode", structured.Value.GetProperty("details").GetString());
    }

    [Fact]
    public async Task Parse_pdf_tool_reports_progress_while_parsing()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Quarterly report summary with enough characters");
        var received = new List<ModelContextProtocol.ProgressNotificationValue>();
        var progress = new Progress<ModelContextProtocol.ProgressNotificationValue>(value =>
        {
            lock (received)
            {
                received.Add(value);
            }
        });

        var result = await tool.ParsePdfAsync(path, "fast", null, progress: progress);

        Assert.NotEqual(true, result.IsError);
        // Give the Progress<T> callback a moment to drain on the thread pool.
        await Task.Delay(100);
        lock (received)
        {
            Assert.NotEmpty(received);
            Assert.Contains(received, value => value.Message == "Done");
        }
    }

    [Fact]
    public async Task Parse_pdf_tool_reports_unknown_mode_as_invalid_argument()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Mode check with enough characters here");

        var result = await tool.ParsePdfAsync(path, "turbo");

        Assert.Equal(true, result.IsError);
        Assert.Contains("Invalid argument", Text(result));
    }

    [PopplerFact]
    public async Task Parse_pdf_tool_accepts_vlm_mode()
    {
        _server.Reply = "VLM reading.";
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.ParsePdfAsync(path, "vlm");

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        var page = json.GetProperty("pages")[0];
        Assert.Equal("vlm", page.GetProperty("engine").GetString());
        Assert.Equal("VLM reading.", page.GetProperty("markdown").GetString());
        Assert.Equal(1, _server.Completions);
    }

    [PopplerFact]
    public async Task Inspect_region_tool_returns_vlm_markdown_and_png_path()
    {
        _server.Reply = "| Total | 500 |";
        var tool = new InspectRegionTool(Pipeline(), Resolver());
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
        var tool = new InspectRegionTool(Pipeline(), Resolver());
        var path = TempPdf("Anything");

        var result = await tool.InspectRegionAsync(path, 1, [1, 2, 3]);

        Assert.Equal(true, result.IsError);
        Assert.Contains("Invalid argument", Text(result));
    }

    [PopplerFact]
    public async Task Diff_engines_tool_reports_agreement_for_identical_text()
    {
        _server.Reply = "Quarterly report summary with enough characters";
        var tool = new DiffEnginesTool(Pipeline(), Resolver());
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
        var tool = new DiffEnginesTool(Pipeline(), Resolver());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.DiffEnginesAsync(path, "1");

        // The tool must not surface an error: it degrades gracefully.
        Assert.NotEqual(true, result.IsError);
        Assert.Contains("\"vlm_available\":false", Text(result));
    }

    [Fact]
    public async Task Parse_pdf_tool_without_options_is_not_truncated()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.ParsePdfAsync(path, "fast");

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        Assert.False(json.GetProperty("truncated").GetBoolean());
        Assert.Equal(1, json.GetProperty("pages_total").GetInt32());
    }

    [Fact]
    public async Task Parse_pdf_tool_omits_blocks_when_include_blocks_is_false()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.ParsePdfAsync(path, "fast", includeBlocks: false);

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        var page = json.GetProperty("pages")[0];
        Assert.Equal(0, page.GetProperty("blocks").GetArrayLength());
        Assert.NotEqual(string.Empty, page.GetProperty("markdown").GetString());
    }

    [Fact]
    public async Task Parse_pdf_tool_clears_markdown_when_include_markdown_is_false()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await tool.ParsePdfAsync(path, "fast", includeMarkdown: false);

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        var page = json.GetProperty("pages")[0];
        Assert.Equal(string.Empty, page.GetProperty("markdown").GetString());
        Assert.NotEqual(0, page.GetProperty("blocks").GetArrayLength());
    }

    [Fact]
    public async Task Parse_pdf_tool_truncates_markdown_by_max_chars()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = MinimalPdfBuilder.WriteMultiPageToTempFile(
            "The quick brown fox jumps over the lazy dog and keeps running across the field",
            pageCount: 3);
        _tempFiles.Add(path);

        var result = await tool.ParsePdfAsync(path, "fast", maxChars: 50);

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.Equal(3, json.GetProperty("pages_total").GetInt32());

        var totalMarkdown = 0;
        foreach (var page in json.GetProperty("pages").EnumerateArray())
        {
            totalMarkdown += page.GetProperty("markdown").GetString()!.Length;
        }

        Assert.True(totalMarkdown <= 50, $"total markdown {totalMarkdown} exceeds max_chars 50");
    }

    [Fact]
    public async Task Parse_pdf_tool_limits_pages_with_page_size()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = MinimalPdfBuilder.WriteMultiPageToTempFile(
            "Page content with enough characters for classification",
            pageCount: 3);
        _tempFiles.Add(path);

        var result = await tool.ParsePdfAsync(path, "fast", pageSize: 1);

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        Assert.True(json.GetProperty("truncated").GetBoolean());
        Assert.Equal(3, json.GetProperty("pages_total").GetInt32());
        Assert.Equal(1, json.GetProperty("pages").GetArrayLength());
    }

    private static System.Text.Json.JsonElement Json(string payload) =>
        System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(payload);

    [Fact]
    public async Task Get_document_structure_tool_returns_outline_links_annotations_and_images()
    {
        var tool = new GetDocumentStructureTool(new PdfInsight.Core.Pipeline.DocumentStructureService(
            new PdfInsight.Core.Parsing.PdfStructureExtractor(),
            new PdfInsight.Core.Security.AllowAllFileAccessPolicy()), Resolver());
        var path = MinimalPdfBuilder.WriteBytesToTempFile(MinimalPdfBuilder.BuildWithStructure());
        _tempFiles.Add(path);

        var result = await tool.GetDocumentStructureAsync(path);

        Assert.NotEqual(true, result.IsError);
        var json = Json(Text(result));
        Assert.Equal(2, json.GetProperty("pages_total").GetInt32());

        var chapter1 = json.GetProperty("outline")[0];
        Assert.Equal("Chapter 1", chapter1.GetProperty("title").GetString());
        Assert.Equal(1, chapter1.GetProperty("page").GetInt32());
        Assert.Equal("Section 1.1", chapter1.GetProperty("children")[0].GetProperty("title").GetString());

        var link = Assert.Single(json.GetProperty("links").EnumerateArray());
        Assert.Equal("https://example.com/docs", link.GetProperty("uri").GetString());

        var annotation = Assert.Single(json.GetProperty("annotations").EnumerateArray());
        Assert.Equal("text", annotation.GetProperty("type").GetString());
        Assert.Equal("Reviewer note", annotation.GetProperty("content").GetString());

        var image = Assert.Single(json.GetProperty("images").EnumerateArray());
        Assert.Equal(1, image.GetProperty("width_in_samples").GetInt32());
    }

    [Fact]
    public async Task Get_document_structure_tool_reports_missing_file_as_readable_error()
    {
        var tool = new GetDocumentStructureTool(new PdfInsight.Core.Pipeline.DocumentStructureService(
            new PdfInsight.Core.Parsing.PdfStructureExtractor(),
            new PdfInsight.Core.Security.AllowAllFileAccessPolicy()), Resolver());

        var result = await tool.GetDocumentStructureAsync(
            Path.Combine(Path.GetTempPath(), "no-such.pdf"));

        Assert.Equal(true, result.IsError);
        Assert.Contains("File not found", Text(result));
    }

    [Fact]
    public async Task Parse_pdf_tool_downloads_a_url()
    {
        await using var files = FakeFileServer.Start();
        files.Payload = MinimalPdfBuilder.Build("Remote report summary with enough characters");
        var tool = new ParsePdfTool(Pipeline(), Resolver());

        var result = await tool.ParsePdfAsync(url: $"{files.BaseUrl}/report.pdf");

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("\"pages_total\":1", Text(result));
        Assert.Equal(1, files.Requests);
        Assert.Equal("/report.pdf", files.LastPath);
    }

    [Fact]
    public async Task Parse_pdf_tool_accepts_a_quoted_path()
    {
        // Windows' "Copy as path" wraps the path in double quotes.
        var tool = new ParsePdfTool(Pipeline(), Resolver());
        var path = TempPdf("Quoted path report summary with enough characters");

        var result = await tool.ParsePdfAsync($"\"{path}\"");

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("\"pages_total\":1", Text(result));
    }

    [Fact]
    public async Task Parse_pdf_tool_requires_either_path_or_url()
    {
        var tool = new ParsePdfTool(Pipeline(), Resolver());

        var result = await tool.ParsePdfAsync();

        Assert.Equal(true, result.IsError);
        Assert.Contains("'path'", Text(result));
        Assert.Contains("'url'", Text(result));
    }

    [Fact]
    public async Task Parse_pdf_tool_rejects_path_and_url_together()
    {
        await using var files = FakeFileServer.Start();
        files.Payload = MinimalPdfBuilder.Build("Remote report summary with enough characters");
        var tool = new ParsePdfTool(Pipeline(), Resolver());

        var result = await tool.ParsePdfAsync(
            TempPdf("Local report summary with enough characters"),
            url: $"{files.BaseUrl}/report.pdf");

        Assert.Equal(true, result.IsError);
        Assert.Contains("only one", Text(result));
        Assert.Equal(0, files.Requests);
    }

    [Fact]
    public async Task Get_document_structure_tool_downloads_a_url()
    {
        await using var files = FakeFileServer.Start();
        files.Payload = MinimalPdfBuilder.BuildWithStructure();
        var tool = new GetDocumentStructureTool(
            new PdfInsight.Core.Pipeline.DocumentStructureService(
                new PdfInsight.Core.Parsing.PdfStructureExtractor(),
                new PdfInsight.Core.Security.AllowAllFileAccessPolicy()),
            Resolver());

        var result = await tool.GetDocumentStructureAsync(url: $"{files.BaseUrl}/structured.pdf");

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(2, Json(Text(result)).GetProperty("pages_total").GetInt32());
    }

    [PopplerFact]
    public async Task Inspect_region_tool_downloads_a_url()
    {
        _server.Reply = "| Total | 500 |";
        await using var files = FakeFileServer.Start();
        files.Payload = MinimalPdfBuilder.Build("Invoice total 500 units with enough characters");
        var tool = new InspectRegionTool(Pipeline(), Resolver());

        var result = await tool.InspectRegionAsync(url: $"{files.BaseUrl}/invoice.pdf");

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("| Total | 500 |", Text(result));
        Assert.Equal(1, files.Requests);
    }

    [PopplerFact]
    public async Task Diff_engines_tool_downloads_a_url()
    {
        _server.Reply = "Quarterly report summary with enough characters";
        await using var files = FakeFileServer.Start();
        files.Payload = MinimalPdfBuilder.Build("Quarterly report summary with enough characters");
        var tool = new DiffEnginesTool(Pipeline(), Resolver());

        var result = await tool.DiffEnginesAsync(url: $"{files.BaseUrl}/report.pdf", pages: "1");

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("\"vlm_available\":true", Text(result));
        Assert.Equal(1, files.Requests);
    }
}
