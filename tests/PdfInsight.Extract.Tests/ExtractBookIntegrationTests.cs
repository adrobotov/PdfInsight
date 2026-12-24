using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PdfInsight.Extract;
using PdfInsight.Tests.Support;

namespace PdfInsight.Extract.Tests;

/// <summary>
/// CLI-5: end-to-end test of extract-book against the real in-memory McpWeb host.
/// No Docker and no real VLM: the fast mode only needs the text layer.
/// </summary>
public class ExtractBookIntegrationTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), $"pdfinsight-extract-it-{Guid.NewGuid():N}");

    public ExtractBookIntegrationTests(WebApplicationFactory<Program> factory)
    {
        Directory.CreateDirectory(_tempDir);
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
                    ["FileAccess:Enabled"] = "false",
                    ["Cache:Directory"] = Path.Combine(_tempDir, "cache"),
                })));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public async Task Extract_book_writes_markdown_through_in_memory_mcp_web()
    {
        var pdfPath = Path.Combine(_tempDir, "book.pdf");
        File.WriteAllBytes(
            pdfPath,
            MinimalPdfBuilder.BuildMultiPage("Integration page text for extract-book", pageCount: 2));
        var output = Path.Combine(_tempDir, "book.md");

        var http = _factory.CreateClient();
        var client = new McpHttpClient(http, "http://localhost/mcp", null);
        var options = new CliOptions(
            InputPdf: pdfPath,
            OutputMd: output,
            Endpoint: "http://localhost/mcp",
            Mode: "fast",
            BatchSize: 10);
        var writer = new BookWriter(output, pdfPath, "fast");

        await new BookExtractor(client).RunAsync(options, writer, _ => { });

        var content = await File.ReadAllTextAsync(output);
        Assert.Contains("<!-- page 1 -->", content);
        Assert.Contains("<!-- page 2 -->", content);
        Assert.Contains("Integration page text for extract-book", content);
        Assert.False(File.Exists(output + ".progress"));
    }
}