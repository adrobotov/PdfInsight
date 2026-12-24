using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PdfInsight.Tests.Support;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// WEB-7: HTTP upload of a PDF into the temporary store, followed by parsing the
/// uploaded file through the MCP tool. Oversized payloads are rejected with 413.
/// </summary>
public class UploadEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public UploadEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
                    ["FileAccess:Enabled"] = "false",
                    // Keep the limit small so the 413 test uploads a tiny payload.
                    ["Uploads:MaxFileSizeMb"] = "1",
                })));
    }

    [Fact]
    public async Task Upload_then_parse_pdf_roundtrip()
    {
        var client = _factory.CreateClient();
        var pdf = MinimalPdfBuilder.Build("Uploaded via HTTP report");

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(pdf), "file", "sample.pdf");

        using var uploadResponse = await client.PostAsync("/api/upload", form);
        Assert.Equal(HttpStatusCode.OK, uploadResponse.StatusCode);

        var payload = await uploadResponse.Content.ReadFromJsonAsync<JsonElement>();
        var path = payload.GetProperty("path").GetString();
        Assert.False(string.IsNullOrWhiteSpace(path));
        Assert.True(File.Exists(path));

        // Parse the uploaded file through the MCP tool.
        var sessionId = await InitializeAsync(client);
        using var request = MessageRequest("tools/call", new
        {
            name = "parse_pdf",
            arguments = new { path, mode = "fast" },
        }, sessionId);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Uploaded via HTTP report", body);
    }

    [Fact]
    public async Task Oversized_upload_returns_413()
    {
        var client = _factory.CreateClient();
        // Limit is 1 MB; send a 2 MB payload.
        var payload = new byte[2 * 1024 * 1024];

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(payload), "file", "big.pdf");

        using var response = await client.PostAsync("/api/upload", form);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Upload_without_a_file_returns_400()
    {
        var client = _factory.CreateClient();

        using var form = new MultipartFormDataContent();
        using var response = await client.PostAsync("/api/upload", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static HttpRequestMessage MessageRequest(string method, object? @params, string? sessionId = null)
    {
        var body = new System.Text.Json.Nodes.JsonObject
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
        request.Content = new StringContent(body.ToString(), System.Text.Encoding.UTF8, "application/json");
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
            clientInfo = new { name = "upload-test", version = "1.0" },
        });

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        Assert.True(
            response.Headers.TryGetValues("Mcp-Session-Id", out var values),
            "Server must issue an Mcp-Session-Id in stateful mode.");
        var sessionId = values!.Single();

        using var notify = MessageRequest("notifications/initialized", null, sessionId);
        using var notifyResponse = await client.SendAsync(notify);
        notifyResponse.EnsureSuccessStatusCode();

        return sessionId;
    }
}