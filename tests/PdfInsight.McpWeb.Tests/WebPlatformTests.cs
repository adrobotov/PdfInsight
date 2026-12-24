using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// WEB-3..WEB-6: transport options (stateless mode), rate limiting, observability
/// (/metrics, correlation id, audit log) and security-options validation.
/// </summary>
public class WebPlatformTests
{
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

    private static WebApplicationFactory<Program> Factory(Action<IWebHostBuilder> configure) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(configure);

    private static void Configure(IWebHostBuilder builder, params (string Key, string? Value)[] settings) =>
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => s.Value)));

    private static object InitParams() => new
    {
        protocolVersion = "2025-06-18",
        capabilities = new { },
        clientInfo = new { name = "platform-test", version = "1.0" },
    };

    // -----------------------------------------------------------------------
    // WEB-3: stateless transport
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Stateless_mode_handles_requests_without_a_session_id()
    {
        using var factory = Factory(b => Configure(b,
            ("Mcp:Stateless", "true"),
            ("Vlm:BaseUrl", "http://127.0.0.1:1")));
        using var client = factory.CreateClient();

        using var init = Rpc("initialize", InitParams());
        using var initResponse = await client.SendAsync(init);
        Assert.Equal(HttpStatusCode.OK, initResponse.StatusCode);

        // No Mcp-Session-Id is required (or issued) in stateless mode.
        using var list = Rpc("tools/list", new { });
        using var listResponse = await client.SendAsync(list);

        var body = await listResponse.Content.ReadAsStringAsync();
        Assert.True(listResponse.StatusCode == HttpStatusCode.OK, $"Unexpected {listResponse.StatusCode}: {body}");
        Assert.Contains("parse_pdf", body);
    }

    // -----------------------------------------------------------------------
    // WEB-4: rate limiting
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Exceeding_rate_limit_returns_429_with_retry_after()
    {
        using var factory = Factory(b => Configure(b,
            ("RateLimit:Enabled", "true"),
            ("RateLimit:TokenLimit", "2"),
            ("RateLimit:TokensPerPeriod", "1"),
            ("RateLimit:ReplenishmentPeriodSeconds", "60"),
            ("Vlm:BaseUrl", "http://127.0.0.1:1")));
        using var client = factory.CreateClient();

        using var first = Rpc("initialize", InitParams());
        using var firstResponse = await client.SendAsync(first);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        using var second = Rpc("initialize", InitParams());
        using var secondResponse = await client.SendAsync(second);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        using var third = Rpc("initialize", InitParams());
        using var thirdResponse = await client.SendAsync(third);

        Assert.Equal(HttpStatusCode.TooManyRequests, thirdResponse.StatusCode);
        Assert.True(thirdResponse.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.Equal("60", retryAfter!.Single());
    }

    // -----------------------------------------------------------------------
    // WEB-5: observability
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Metrics_endpoint_exposes_request_counters()
    {
        using var factory = Factory(b => Configure(b, ("Vlm:BaseUrl", "http://127.0.0.1:1")));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/metrics");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("pdfinsight_http_requests_total", text);
        Assert.Contains("pdfinsight_http_responses_total", text);
    }

    [Fact]
    public async Task Correlation_id_is_propagated_and_audit_is_logged()
    {
        var logs = new CapturingLoggerProvider();
        using var factory = Factory(b =>
        {
            Configure(b, ("Vlm:BaseUrl", "http://127.0.0.1:1"));
            b.ConfigureLogging(logging => logging.AddProvider(logs));
        });
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/metrics");
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", "corr-123");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Correlation-Id", out var ids));
        Assert.Equal("corr-123", ids!.Single());

        // Health probes are excluded, but /metrics and /mcp are audited.
        Assert.Contains(logs.Messages, message =>
            message.Contains("audit http GET /metrics") && message.Contains("corr-123"));
    }

    // -----------------------------------------------------------------------
    // WEB-6: WebSecurityOptions validation
    // -----------------------------------------------------------------------

    [Theory]
    [InlineData("Security:ApiKey", "short")]
    [InlineData("Security:HttpsPort", "0")]
    [InlineData("Security:HttpsPort", "70000")]
    public void Invalid_security_options_fail_at_startup(string key, string value)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            Configure(b, (key, value), ("Vlm:BaseUrl", "http://127.0.0.1:1"));
        });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var expected = key == "Security:ApiKey"
            ? "Security:ApiKey must be at least 8 characters"
            : "Security:HttpsPort must be between 1 and 65535";
        Assert.Contains(expected, ex.ToString());
    }

    [Fact]
    public void Wildcard_cors_with_api_key_fails_at_startup()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            Configure(b,
                ("Security:ApiKey", "a-long-enough-secret"),
                ("Security:AllowedCorsOrigins:0", "*"),
                ("Vlm:BaseUrl", "http://127.0.0.1:1"));
        });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("AllowedCorsOrigins must not contain '*'", ex.ToString());
    }

    [Fact]
    public async Task Production_without_api_key_logs_a_warning()
    {
        var logs = new CapturingLoggerProvider();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            Configure(b, ("Vlm:BaseUrl", "http://127.0.0.1:1"));
            b.ConfigureLogging(logging => logging.AddProvider(logs));
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(logs.Messages, message =>
            message.Contains("accessible without authentication in Production"));
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (messages)
                {
                    messages.Add(formatter(state, exception));
                }
            }
        }
    }
}