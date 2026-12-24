using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PdfInsight.Tests.Support;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// End-to-end check of the <c>pdfinsight://cached/{sha1}</c> MCP resource:
/// parse_pdf returns a resource link, and the full parse result can be read back
/// through the MCP resources API even when the inline response was shaped.
/// </summary>
public class CachedParseResultResourceTests : IClassFixture<WebApplicationFactory<Program>>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), $"pdfinsight-resource-{Guid.NewGuid():N}");

    public CachedParseResultResourceTests(WebApplicationFactory<Program> factory)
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

    private static HttpRequestMessage MessageRequest(string method, object? @params, string? sessionId = null)
    {
        var body = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
        };
        body["method"] = method;
        if (@params is not null)
        {
            body["params"] = JsonSerializer.SerializeToNode(@params);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json");
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (sessionId is not null)
        {
            request.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        }

        return request;
    }

    private static async Task<string> InitializeAsync(HttpClient client)
    {
        using var request = MessageRequest("initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "test-client", version = "1.0" },
        });

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var sessionId = response.Headers.GetValues("Mcp-Session-Id").Single();

        using var notify = MessageRequest("notifications/initialized", null, sessionId);
        using var notifyResponse = await client.SendAsync(notify);
        notifyResponse.EnsureSuccessStatusCode();
        return sessionId;
    }

    private static async Task<JsonElement> ReadEnvelopeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var payload = body;
        if (body.Contains("data:", StringComparison.Ordinal))
        {
            var dataLine = body
                .Split('\n')
                .First(line => line.StartsWith("data:", StringComparison.Ordinal));
            payload = dataLine["data:".Length..].Trim();
        }

        using var document = JsonDocument.Parse(payload);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task Parse_pdf_returns_a_resource_link_and_the_result_is_readable()
    {
        var client = _factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        var pdfPath = Path.Combine(_tempDir, "resource.pdf");
        File.WriteAllBytes(pdfPath, MinimalPdfBuilder.Build("Resource link integration text"));

        // Inline response is shaped: markdown is dropped, so the resource link is the
        // only way to reach the full result.
        using var parseRequest = MessageRequest("tools/call", new
        {
            name = "parse_pdf",
            arguments = new { path = pdfPath, mode = "fast", include_blocks = false, include_markdown = false },
        }, sessionId);
        using var parseResponse = await client.SendAsync(parseRequest);
        parseResponse.EnsureSuccessStatusCode();

        var envelope = await ReadEnvelopeAsync(parseResponse);
        var result = envelope.GetProperty("result");
        var content = result.GetProperty("content");

        var text = content.EnumerateArray()
            .Select(block => block.TryGetProperty("type", out var type) && type.GetString() == "text"
                ? block.GetProperty("text").GetString()
                : null)
            .FirstOrDefault(value => value is not null);
        Assert.NotNull(text);

        var blocks = content.EnumerateArray().ToList();
        var link = Assert.Single(
            blocks,
            block => block.TryGetProperty("type", out var type) &&
                     type.GetString() == "resource_link");

        var uri = link.GetProperty("uri").GetString();
        Assert.NotNull(uri);
        Assert.StartsWith("pdfinsight://cached/", uri);

        // The resource must serve the full parse result, including the markdown that
        // was dropped from the inline response.
        using var readRequest = MessageRequest("resources/read", new { uri }, sessionId);
        using var readResponse = await client.SendAsync(readRequest);
        readResponse.EnsureSuccessStatusCode();

        var readEnvelope = await ReadEnvelopeAsync(readResponse);
        var resource = readEnvelope.GetProperty("result").GetProperty("contents")[0];
        Assert.Equal("application/json", resource.GetProperty("mimeType").GetString());
        Assert.Contains("Resource link integration text", resource.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Reading_an_unknown_sha1_returns_an_error()
    {
        var client = _factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        using var request = MessageRequest(
            "resources/read",
            new { uri = "pdfinsight://cached/" + new string('0', 40) },
            sessionId);
        using var response = await client.SendAsync(request);

        var envelope = await ReadEnvelopeAsync(response);
        Assert.True(
            envelope.TryGetProperty("error", out _) ||
            envelope.GetProperty("result").GetProperty("contents").GetArrayLength() == 0,
            $"Unknown sha1 must not return content: {envelope}");
    }

    [Fact]
    public async Task Parse_pdf_accepts_a_url_without_a_local_path()
    {
        await using var files = FakeFileServer.Start();
        files.Payload = MinimalPdfBuilder.Build("Url integration text with enough characters");

        var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
                    ["FileAccess:Enabled"] = "false",
                    ["Cache:Directory"] = Path.Combine(_tempDir, "cache-url"),
                    ["Fetch:Directory"] = Path.Combine(_tempDir, "fetch"),
                    ["Fetch:AllowPrivateNetworks"] = "true",
                })));

        var client = factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        using var parseRequest = MessageRequest("tools/call", new
        {
            name = "parse_pdf",
            arguments = new { url = $"{files.BaseUrl}/remote.pdf", mode = "fast", include_blocks = false, include_markdown = false },
        }, sessionId);
        using var parseResponse = await client.SendAsync(parseRequest);
        parseResponse.EnsureSuccessStatusCode();

        var envelope = await ReadEnvelopeAsync(parseResponse);
        var result = envelope.GetProperty("result");
        Assert.False(
            result.TryGetProperty("isError", out var isError) && isError.GetBoolean(),
            $"parse_pdf must accept a url: {result}");

        var text = result.GetProperty("content").EnumerateArray()
            .Where(block => block.GetProperty("type").GetString() == "text")
            .Select(block => block.GetProperty("text").GetString())
            .Single();
        Assert.Contains("\"pages_total\":1", text);
        Assert.Equal(1, files.Requests);
        Assert.Equal("/remote.pdf", files.LastPath);
    }
}
