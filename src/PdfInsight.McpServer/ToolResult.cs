using System.Text.Json;
using ModelContextProtocol.Protocol;
using PdfInsight.Core.Vlm;

namespace PdfInsight.McpServer;

/// <summary>
/// Builds MCP tool results. Returning <see cref="CallToolResult"/> explicitly keeps
/// failures readable: an unhandled exception would reach the client as the opaque
/// "An error occurred invoking '&lt;tool&gt;'" message instead of the real cause.
/// </summary>
internal static class ToolResult
{
    /// <summary>Wraps a JSON payload as a successful tool result.</summary>
    public static CallToolResult Ok(object payload) =>
        new()
        {
            Content = [new TextContentBlock { Text = JsonSerializer.Serialize(payload, ToolJson.Default) }],
        };

    /// <summary>Wraps an already-serialised JSON string as a successful tool result.</summary>
    public static CallToolResult OkJson(string json) =>
        new()
        {
            Content = [new TextContentBlock { Text = json }],
        };

    /// <summary>Reports a recoverable failure to the model without breaking the session.</summary>
    public static CallToolResult Fail(string message) =>
        new()
        {
            IsError = true,
            Content = [new TextContentBlock { Text = message }],
        };

    /// <summary>
    /// Runs a tool body, serialising its result, and turns known failures into
    /// readable messages. Cancellation is rethrown so the transport can abort the
    /// request normally.
    /// </summary>
    public static async Task<CallToolResult> RunAsync<T>(Func<Task<T>> body, CancellationToken cancellationToken)
    {
        try
        {
            return OkJson(JsonSerializer.Serialize(await body(), ToolJson.Default));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Fail(Describe(ex));
        }
    }

    /// <summary>Same as <see cref="RunAsync{T}"/> for bodies that already produce JSON.</summary>
    public static async Task<CallToolResult> RunRawAsync(Func<Task<string>> body, CancellationToken cancellationToken)
    {
        try
        {
            return OkJson(await body());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Fail(Describe(ex));
        }
    }

    private static string Describe(Exception ex) => ex switch
    {
        FileNotFoundException fileNotFound => $"File not found: {fileNotFound.FileName ?? "unknown path"}",
        DirectoryNotFoundException => ex.Message,
        UnauthorizedAccessException accessDenied => $"Access denied: {accessDenied.Message}",
        ArgumentException argument => $"Invalid argument: {argument.Message}",
        VlmUnavailableException vlm => $"VLM unavailable: {vlm.Message}",
        TimeoutException timeout => $"Timeout: {timeout.Message}",
        InvalidOperationException invalid => invalid.Message,
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };
}