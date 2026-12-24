using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// Boots the real MCP web host in-memory and drives its <c>/mcp</c> endpoint over
/// the MCP JSON-RPC protocol. The server runs in stateful streamable-HTTP mode:
/// <c>initialize</c> returns an <c>Mcp-Session-Id</c> that subsequent requests must
/// carry. Tests assert the handshake, the tool list and a routed tool call.
/// </summary>
public class McpEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public McpEndpointTests(WebApplicationFactory<Program> factory)
    {
        // Force a fixed VLM base URL so the host starts even if appsettings.json
        // points at an unreachable host; the health probe is the only thing touched.
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
                    ["FileAccess:Enabled"] = "false",
                })));
    }

    private static HttpRequestMessage MessageRequest(string method, object? @params, string? sessionId = null)
    {
        // Build the JSON-RPC envelope by hand to keep full control over the shape.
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

    /// <summary>
    /// Performs the initialize handshake and returns the session id issued by the server.
    /// </summary>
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

        Assert.True(
            response.Headers.TryGetValues("Mcp-Session-Id", out var values),
            "Server must issue an Mcp-Session-Id in stateful mode.");
        var sessionId = values!.Single();

        // Complete the handshake with the initialized notification.
        using var notify = MessageRequest("notifications/initialized", null, sessionId);
        using var notifyResponse = await client.SendAsync(notify);
        notifyResponse.EnsureSuccessStatusCode();

        return sessionId;
    }

    [Fact]
    public async Task Mcp_endpoint_completes_initialize_handshake()
    {
        var client = _factory.CreateClient();

        var sessionId = await InitializeAsync(client);

        Assert.False(string.IsNullOrWhiteSpace(sessionId));
    }

    [Fact]
    public async Task Mcp_endpoint_lists_the_three_tools()
    {
        var client = _factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        using var listRequest = MessageRequest("tools/list", new { }, sessionId);
        using var listResponse = await client.SendAsync(listRequest);

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        var text = await listResponse.Content.ReadAsStringAsync();
        Assert.Contains("parse_pdf", text);
        Assert.Contains("inspect_region", text);
        Assert.Contains("diff_engines", text);
    }

    [Theory]
    [InlineData("parse_pdf")]
    [InlineData("inspect_region")]
    [InlineData("diff_engines")]
    public async Task Tool_call_returns_a_json_payload(string toolName)
    {
        var client = _factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        // Some tools require pdftoppm / a VLM; the point is that the host routes the
        // call to the tool layer and answers with a JSON-RPC envelope, not a 500 page.
        var arguments = toolName == "parse_pdf"
            ? new { path = Path.Combine(Path.GetTempPath(), "missing-doc.pdf"), mode = "fast" }
            : (object)new { };

        using var request = MessageRequest("tools/call", new { name = toolName, arguments }, sessionId);
        using var response = await client.SendAsync(request);

        Assert.True(
            response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Accepted,
            $"Unexpected status {(int)response.StatusCode} for {toolName}");

        // The body must be a JSON-RPC response with either a result or an error.
        var envelope = await ReadEnvelopeAsync(response);
        Assert.True(
            envelope.TryGetProperty("result", out var result) || envelope.TryGetProperty("error", out _),
            $"Expected a JSON-RPC result/error for {toolName}: {envelope}");
        if (envelope.TryGetProperty("result", out result))
        {
            // Tool-level failures are reported as isError, never as a protocol crash.
            if (result.TryGetProperty("isError", out var isError))
            {
                Assert.True(isError.GetBoolean(), "isError must only be true when the tool failed");
            }

            Assert.True(result.TryGetProperty("content", out _), "result must carry content blocks");
        }
    }

    [Fact]
    public async Task Parse_pdf_missing_file_is_reported_as_is_error_with_readable_text()
    {
        var client = _factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        using var request = MessageRequest("tools/call", new
        {
            name = "parse_pdf",
            arguments = new { path = Path.Combine(Path.GetTempPath(), "missing-doc.pdf"), mode = "fast" },
        }, sessionId);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var envelope = await ReadEnvelopeAsync(response);
        var result = envelope.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("File not found", result.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Tool_call_with_unknown_tool_returns_json_rpc_error()
    {
        var client = _factory.CreateClient();
        var sessionId = await InitializeAsync(client);

        using var request = MessageRequest("tools/call", new
        {
            name = "no_such_tool",
            arguments = new { },
        }, sessionId);
        using var response = await client.SendAsync(request);

        var envelope = await ReadEnvelopeAsync(response);
        Assert.True(
            envelope.TryGetProperty("error", out _) || envelope.GetProperty("result").GetProperty("isError").GetBoolean(),
            $"Unknown tool must be an error response: {envelope}");
    }

    /// <summary>Extracts the JSON-RPC envelope from a plain JSON or SSE response body.</summary>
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
}
