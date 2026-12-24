using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using PdfInsight.Tests.Support;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// Transport-security and end-to-end tool tests for the HTTP MCP host. Each test boots
/// its own in-memory <see cref="WebApplicationFactory{T}"/> with a specific configuration
/// (bearer token, CORS origins, allowed file directories) so the security pipeline is
/// exercised exactly as a real deployment would see it.
/// </summary>
public class WebSecurityTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Builds a JSON-RPC envelope; carries the session id when the host is stateful.</summary>
    private static HttpRequestMessage Rpc(string method, object? @params, string? sessionId = null)
    {
        var body = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method };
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

    private static WebApplicationFactory<Program> Factory(Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder> configure)
    {
        var factory = new WebApplicationFactory<Program>();
        return factory.WithWebHostBuilder(configure);
    }

    /// <summary>
    /// Adds test settings as an in-memory configuration source on top of appsettings.json.
    /// <c>UseSetting</c> is a host setting and gets overridden by the appsettings file
    /// loaded in Program.cs, so tests must use ConfigureAppConfiguration to win.
    /// </summary>
    private static void Configure(IWebHostBuilder builder, params (string Key, string? Value)[] settings) =>
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => s.Value)));

    /// <summary>Stateful handshake: initialize, then notifications/initialized; returns the session id.</summary>
    private static async Task<string> HandshakeAsync(HttpClient client)
    {
        using var init = Rpc("initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "sec-test", version = "1.0" },
        });
        using var initResponse = await client.SendAsync(init);
        initResponse.EnsureSuccessStatusCode();
        Assert.True(initResponse.Headers.TryGetValues("Mcp-Session-Id", out var sid), "expected Mcp-Session-Id");
        var sessionId = sid!.Single();

        using var notify = Rpc("notifications/initialized", null, sessionId);
        using var notifyResponse = await client.SendAsync(notify);
        notifyResponse.EnsureSuccessStatusCode();
        return sessionId;
    }

    // -----------------------------------------------------------------------
    // Bearer token
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Bearer_token_is_required_when_configured()
    {
        using var factory = Factory(b => Configure(b, ("Security:ApiKey", "secret-token")));
        using var client = factory.CreateClient();

        // No Authorization header -> 401.
        using var anonymous = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        using var anonymousResponse = await client.SendAsync(anonymous);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        // Wrong token -> 401.
        using var wrong = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        wrong.Headers.TryAddWithoutValidation("Authorization", "Bearer not-the-token");
        using var wrongResponse = await client.SendAsync(wrong);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongResponse.StatusCode);

        // Correct token -> 200 and a session id is issued.
        using var ok = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        ok.Headers.TryAddWithoutValidation("Authorization", "Bearer secret-token");
        using var okResponse = await client.SendAsync(ok);
        Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);
        Assert.True(okResponse.Headers.TryGetValues("Mcp-Session-Id", out _));
    }

    [Fact]
    public async Task Bearer_token_is_disabled_by_default()
    {
        // No Security:ApiKey configured -> anonymous access works (local dev / tests).
        using var factory = Factory(_ => { });
        using var client = factory.CreateClient();

        using var request = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_stays_open_when_auth_is_enabled()
    {
        using var factory = Factory(b => Configure(b, ("Security:ApiKey", "secret-token")));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");
        // Health is not gated by the bearer middleware (200 Healthy or 503 Degraded, but never 401).
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // -----------------------------------------------------------------------
    // Production guard
    // -----------------------------------------------------------------------

    [Fact]
    public void Production_without_api_key_fails_start_when_required()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            Configure(b,
                ("Security:RequireApiKey", "true"),
                ("Vlm:BaseUrl", "http://127.0.0.1:1"));
        });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("Security:ApiKey", ex.ToString());
    }

    [Fact]
    public async Task Production_without_api_key_starts_when_not_required()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            Configure(b, ("Vlm:BaseUrl", "http://127.0.0.1:1"));
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Production_with_api_key_requires_the_token()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            Configure(b,
                ("Security:RequireApiKey", "true"),
                ("Security:ApiKey", "prod-secret"),
                ("Vlm:BaseUrl", "http://127.0.0.1:1"));
        });
        using var client = factory.CreateClient();

        using var anonymous = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        using var anonymousResponse = await client.SendAsync(anonymous);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        using var ok = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        ok.Headers.TryAddWithoutValidation("Authorization", "Bearer prod-secret");
        using var okResponse = await client.SendAsync(ok);
        Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);
    }

    // -----------------------------------------------------------------------
    // CORS
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Cors_allows_configured_origin()
    {
        using var factory = Factory(b => Configure(b, ("Security:AllowedCorsOrigins:0", "https://example.test")));
        using var client = factory.CreateClient();

        using var request = Rpc("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "x", version = "1" } });
        request.Headers.TryAddWithoutValidation("Origin", "https://example.test");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(
            response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins) && origins.Contains("https://example.test"),
            "expected Access-Control-Allow-Origin for the configured origin");
    }

    // -----------------------------------------------------------------------
    // parse_pdf end-to-end (the CI smoke check)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Parse_pdf_through_http_returns_extracted_text()
    {
        // Allow file access to a temp directory and drop a minimal PDF there.
        var allowedDir = Path.Combine(Path.GetTempPath(), $"pdfinsight-sec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(allowedDir);
        try
        {
            var pdfPath = Path.Combine(allowedDir, "smoke.pdf");
            File.WriteAllBytes(pdfPath, MinimalPdfBuilder.Build("PdfInsight smoke test OK"));

            using var factory = Factory(b => Configure(b,
                ("FileAccess:Enabled", "true"),
                ("FileAccess:AllowedDirectories:0", allowedDir),
                ("Vlm:BaseUrl", "http://127.0.0.1:1"))); // unused in fast mode
            using var client = factory.CreateClient();

            var sessionId = await HandshakeAsync(client);

            using var request = Rpc("tools/call", new { name = "parse_pdf", arguments = new { path = pdfPath, mode = "fast" } }, sessionId);
            using var response = await client.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var text = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Access denied", text);
            Assert.Contains("PdfInsight smoke test OK", text);
        }
        finally
        {
            try { Directory.Delete(allowedDir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task Parse_pdf_is_denied_outside_allowed_directories()
    {
        var allowedDir = Path.Combine(Path.GetTempPath(), $"pdfinsight-sec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(allowedDir);
        try
        {
            using var factory = Factory(b => Configure(b,
                ("FileAccess:Enabled", "true"),
                ("FileAccess:AllowedDirectories:0", allowedDir),
                ("Vlm:BaseUrl", "http://127.0.0.1:1")));
            using var client = factory.CreateClient();
            var sessionId = await HandshakeAsync(client);

            // A path outside the allowed directory must be rejected by the file policy.
            using var request = Rpc("tools/call", new { name = "parse_pdf", arguments = new { path = Path.Combine(Path.GetTempPath(), "outside.pdf"), mode = "fast" } }, sessionId);
            using var response = await client.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            Assert.Contains("Access denied", text);
        }
        finally
        {
            try { Directory.Delete(allowedDir, recursive: true); } catch { /* best effort */ }
        }
    }
}
