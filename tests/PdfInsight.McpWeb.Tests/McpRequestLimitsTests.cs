using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using PdfInsight.McpWeb.Mcp;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// WEB-9: unit tests for the MCP request timeout and the concurrent-session limit.
/// Both middlewares are exercised directly with a synthetic RequestDelegate so the
/// behaviour does not depend on a full MCP handshake.
/// </summary>
public class McpRequestLimitsTests
{
    private static McpRequestLimitsOptions Limits(
        int requestTimeoutSeconds = 600,
        int maxConcurrentSessions = 100,
        int sessionIdleTimeoutSeconds = 300) =>
        new()
        {
            RequestTimeoutSeconds = requestTimeoutSeconds,
            MaxConcurrentSessions = maxConcurrentSessions,
            SessionIdleTimeoutSeconds = sessionIdleTimeoutSeconds,
        };

    private static DefaultHttpContext McpContext(string? sessionId = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/mcp";
        if (sessionId is not null)
        {
            context.Request.Headers["Mcp-Session-Id"] = sessionId;
        }

        return context;
    }

    [Fact]
    public async Task Request_timeout_returns_504_when_the_work_exceeds_the_deadline()
    {
        var middleware = new McpRequestTimeoutMiddleware(
            _ => Task.Delay(TimeSpan.FromSeconds(5)),
            Options.Create(Limits(requestTimeoutSeconds: 1)));

        var context = McpContext();
        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status504GatewayTimeout, context.Response.StatusCode);
        Assert.Equal("application/json", context.Response.ContentType);
    }

    [Fact]
    public async Task Request_timeout_passes_through_when_the_work_finishes_in_time()
    {
        var middleware = new McpRequestTimeoutMiddleware(
            _ => Task.CompletedTask,
            Options.Create(Limits(requestTimeoutSeconds: 30)));

        var context = McpContext();
        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Non_mcp_requests_are_not_limited()
    {
        var middleware = new McpRequestTimeoutMiddleware(
            _ => Task.CompletedTask,
            Options.Create(Limits(requestTimeoutSeconds: 1)));

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/health/live";

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Session_limit_rejects_a_second_concurrent_session()
    {
        var middleware = new McpSessionLimitMiddleware(
            _ => Task.CompletedTask,
            Options.Create(Limits(maxConcurrentSessions: 1, sessionIdleTimeoutSeconds: 300)));

        var first = McpContext("session-a");
        await middleware.InvokeAsync(first);
        Assert.Equal(StatusCodes.Status200OK, first.Response.StatusCode);

        var second = McpContext("session-b");
        await middleware.InvokeAsync(second);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, second.Response.StatusCode);
    }

    [Fact]
    public async Task Session_limit_allows_the_same_session_to_continue()
    {
        var middleware = new McpSessionLimitMiddleware(
            _ => Task.CompletedTask,
            Options.Create(Limits(maxConcurrentSessions: 1, sessionIdleTimeoutSeconds: 300)));

        var first = McpContext("session-a");
        await middleware.InvokeAsync(first);

        var second = McpContext("session-a");
        await middleware.InvokeAsync(second);

        Assert.Equal(StatusCodes.Status200OK, second.Response.StatusCode);
    }

    [Fact]
    public async Task Session_limit_releases_idle_sessions()
    {
        var middleware = new McpSessionLimitMiddleware(
            _ => Task.CompletedTask,
            Options.Create(Limits(maxConcurrentSessions: 1, sessionIdleTimeoutSeconds: 1)));

        var first = McpContext("session-a");
        await middleware.InvokeAsync(first);

        // Simulate the session going idle beyond the window.
        await Task.Delay(TimeSpan.FromSeconds(2));

        var second = McpContext("session-b");
        await middleware.InvokeAsync(second);

        Assert.Equal(StatusCodes.Status200OK, second.Response.StatusCode);
    }

    [Fact]
    public async Task Session_limit_ignores_requests_without_a_session_id()
    {
        var middleware = new McpSessionLimitMiddleware(
            _ => Task.CompletedTask,
            Options.Create(Limits(maxConcurrentSessions: 1)));

        var context = McpContext(); // initialize: no Mcp-Session-Id yet
        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }
}