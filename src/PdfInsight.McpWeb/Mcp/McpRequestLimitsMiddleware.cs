using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PdfInsight.McpWeb.Mcp;

/// <summary>
/// WEB-9: bounds for MCP request execution and concurrent sessions. The request
/// timeout is generous by default because hybrid/VLM parses can legitimately run
/// for minutes; the session limit protects a stateful host from unbounded growth.
/// </summary>
public sealed class McpRequestLimitsOptions
{
    public const string SectionName = "Mcp";

    /// <summary>Maximum execution time of a single MCP request, in seconds.</summary>
    public int RequestTimeoutSeconds { get; set; } = 600;

    /// <summary>Maximum number of concurrent stateful sessions tracked at once.</summary>
    public int MaxConcurrentSessions { get; set; } = 100;

    /// <summary>A session is released after this much idle time, in seconds.</summary>
    public int SessionIdleTimeoutSeconds { get; set; } = 300;
}

/// <summary>
/// WEB-9: caps the execution time of one MCP request. When the deadline passes the
/// client receives a 504 JSON-RPC error instead of waiting indefinitely; the
/// underlying work is abandoned (the tool call is idempotent or read-only).
/// </summary>
public sealed class McpRequestTimeoutMiddleware(RequestDelegate next, IOptions<McpRequestLimitsOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsMcpRequest(context))
        {
            await next(context);
            return;
        }

        var timeout = TimeSpan.FromSeconds(Math.Max(1, options.Value.RequestTimeoutSeconds));
        var work = next(context);
        var delay = Task.Delay(timeout, context.RequestAborted);

        var completed = await Task.WhenAny(work, delay);
        if (completed == delay && !work.IsCompleted)
        {
            await WriteErrorAsync(
                context,
                StatusCodes.Status504GatewayTimeout,
                -32001,
                $"MCP request exceeded {timeout.TotalSeconds:0} s.");
            return;
        }

        await work;
    }

    private static bool IsMcpRequest(HttpContext context) =>
        context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase) &&
        HttpMethods.IsPost(context.Request.Method);

    internal static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        int code,
        string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            error = new { code, message },
        }));
    }
}

/// <summary>
/// WEB-9: limits the number of concurrent stateful sessions. A session is any
/// distinct <c>Mcp-Session-Id</c> seen within the idle window; exceeding the limit
/// is answered with 503 so a stateful host cannot be exhausted by abandoned clients.
/// </summary>
public sealed class McpSessionLimitMiddleware(
    RequestDelegate next,
    IOptions<McpRequestLimitsOptions> options)
{
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new(StringComparer.Ordinal);

    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsMcpRequest(context) ||
            !context.Request.Headers.TryGetValue("Mcp-Session-Id", out var values) ||
            string.IsNullOrWhiteSpace(values.FirstOrDefault()))
        {
            await next(context);
            return;
        }

        var sessionId = values.First()!;
        var now = DateTime.UtcNow;
        var idle = TimeSpan.FromSeconds(Math.Max(1, options.Value.SessionIdleTimeoutSeconds));
        var limit = Math.Max(1, options.Value.MaxConcurrentSessions);

        // Drop sessions that have been idle longer than the window.
        foreach (var (id, lastActivity) in _sessions)
        {
            if (now - lastActivity > idle)
            {
                _sessions.TryRemove(id, out _);
            }
        }

        if (!_sessions.ContainsKey(sessionId) && _sessions.Count >= limit)
        {
            await McpRequestTimeoutMiddleware.WriteErrorAsync(
                context,
                StatusCodes.Status503ServiceUnavailable,
                -32002,
                $"Session limit of {limit} reached; retry later.");
            return;
        }

        _sessions[sessionId] = now;
        await next(context);
    }

    private static bool IsMcpRequest(HttpContext context) =>
        context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase) &&
        HttpMethods.IsPost(context.Request.Method);
}