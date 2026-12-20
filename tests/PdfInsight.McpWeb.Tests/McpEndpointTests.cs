using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// Boots the real MCP web host in-memory and drives its <c>/mcp</c> endpoint over
/// the MCP JSON-RPC protocol. Stateless HTTP transport means each POST is a
/// self-contained request; <c>initialize</c> then <c>tools/list</c> must succeed
/// and surface the three tools the server advertises.
/// </summary>
public class McpEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public McpEndpointTests(WebApplicationFactory<Program> factory)
    {
        // Force a fixed VLM base URL so the host starts even if appsettings.json
        // points at an unreachable host; the health probe is the only thing touched.
        _factory = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Vlm:BaseUrl", "http://127.0.0.1:1"));
    }

    private static HttpRequestMessage MessageRequest(string method, object? @params)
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
        return request;
    }

    [Fact]
    public async Task Mcp_endpoint_completes_initialize_handshake()
    {
        var client = _factory.CreateClient();

        using var request = MessageRequest("initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "test-client", version = "1.0" },
        });

        using var response = await client.SendAsync(request);

        // The stateless MCP handler answers the initialize request successfully.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_endpoint_lists_the_three_tools()
    {
        var client = _factory.CreateClient();

        using var initRequest = MessageRequest("initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "test-client", version = "1.0" },
        });
        using var initResponse = await client.SendAsync(initRequest);
        initResponse.EnsureSuccessStatusCode();

        using var listRequest = MessageRequest("tools/list", new { });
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

        // Some tools require pdftoppm / a VLM; the point is that the host routes the
        // call to the tool layer and answers with JSON-RPC, not a 500 page.
        var arguments = toolName == "parse_pdf"
            ? new { path = Path.Combine(Path.GetTempPath(), "missing-doc.pdf"), mode = "fast" }
            : (object)new { };

        using var request = MessageRequest("tools/call", new { name = toolName, arguments });
        using var response = await client.SendAsync(request);

        // Routed to the tool: we expect a well-formed MCP response (possibly an
        // isError payload for the missing file), but never an unhandled crash.
        Assert.True(
            response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.Accepted,
            $"Unexpected status {(int)response.StatusCode} for {toolName}");
    }
}
