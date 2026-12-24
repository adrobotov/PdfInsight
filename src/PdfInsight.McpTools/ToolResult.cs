using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using PdfInsight.Core.Models;
using PdfInsight.Core.Vlm;

namespace PdfInsight.McpTools;

/// <summary>
/// Builds MCP tool results. Returning <see cref="CallToolResult"/> explicitly keeps
/// failures readable: an unhandled exception would reach the client as the opaque
/// "An error occurred invoking '&lt;tool&gt;'" message instead of the real cause.
/// </summary>
internal static class ToolResult
{
    /// <summary>URI of the cached parse result resource.</summary>
    public static string CachedResultUri(string sha1) => $"pdfinsight://cached/{sha1}";

    /// <summary>Wraps a JSON payload as a successful tool result.</summary>
    public static CallToolResult Ok(object payload) =>
        new()
        {
            Content = [new TextContentBlock { Text = JsonSerializer.Serialize(payload, ToolJson.Default) }],
        };

    /// <summary>
    /// Wraps a JSON payload as a successful tool result and, when the payload is a
    /// <see cref="ParseResult"/> with a content hash, appends an MCP resource link
    /// to the full cached result (<c>pdfinsight://cached/{sha1}</c>). Clients may read
    /// the whole JSON through the MCP resources API when the inline text was shaped.
    /// </summary>
    public static CallToolResult OkWithResourceLink(object payload) =>
        new()
        {
            Content = BuildContent(payload),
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
    /// Reports a failure with both a human-readable text and the machine-readable
    /// <c>{code, message, details}</c> contract in <see cref="CallToolResult.StructuredContent"/>.
    /// </summary>
    public static CallToolResult Fail(Exception ex)
    {
        var (code, message, details) = Classify(ex);
        return new()
        {
            IsError = true,
            Content = [new TextContentBlock { Text = Describe(ex) }],
            StructuredContent = JsonSerializer.SerializeToElement(new ToolErrorPayload(code, message, details), ErrorJson),
        };
    }

    // Stable snake_case contract for structured errors; null details are kept so the
    // shape is predictable for clients.
    private static readonly JsonSerializerOptions ErrorJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private sealed record ToolErrorPayload(string Code, string Message, string? Details);

    /// <summary>
    /// Runs a tool body, serialising its result, and turns known failures into
    /// readable messages. Cancellation is rethrown so the transport can abort the
    /// request normally. When <paramref name="includeResourceLinks"/> is set and the
    /// payload is a <see cref="ParseResult"/> with a content hash, an MCP resource
    /// link to the full cached result (<c>pdfinsight://cached/{sha1}</c>) is appended.
    /// </summary>
    public static async Task<CallToolResult> RunAsync<T>(
        Func<Task<T>> body,
        CancellationToken cancellationToken,
        bool includeResourceLinks = false)
    {
        try
        {
            var payload = await body();
            return includeResourceLinks && payload is ParseResult
                ? OkWithResourceLink(payload)
                : OkJson(JsonSerializer.Serialize(payload, ToolJson.Default));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Fail(ex);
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
            return Fail(ex);
        }
    }

    private static List<ContentBlock> BuildContent(object payload)
    {
        var content = new List<ContentBlock>
        {
            new TextContentBlock { Text = JsonSerializer.Serialize(payload, ToolJson.Default) },
        };

        if (payload is ParseResult { Sha1: { Length: 40 } sha1 } result)
        {
            content.Add(new ResourceLinkBlock
            {
                Uri = CachedResultUri(sha1),
                MimeType = "application/json",
                Name = $"Parsed result for {result.File}",
            });
        }

        return content;
    }

    /// <summary>Maps a known exception to the stable error code and readable message.</summary>
    public static (string Code, string Message, string? Details) Classify(Exception ex) => ex switch
    {
        FileNotFoundException fileNotFound => ("file_not_found", $"File not found: {fileNotFound.FileName ?? "unknown path"}", fileNotFound.FileName),
        DirectoryNotFoundException => ("not_found", ex.Message, null),
        UnauthorizedAccessException accessDenied => ("access_denied", $"Access denied: {accessDenied.Message}", null),
        ArgumentOutOfRangeException argument => ("invalid_argument", $"Invalid argument: {argument.Message}", argument.ParamName),
        ArgumentException argument => ("invalid_argument", $"Invalid argument: {argument.Message}", argument.ParamName),
        VlmUnavailableException vlm => ("vlm_unavailable", $"VLM unavailable: {vlm.Message}", null),
        TimeoutException timeout => ("timeout", $"Timeout: {timeout.Message}", null),
        InvalidOperationException invalid => ("invalid_operation", invalid.Message, null),
        _ => ("internal_error", $"{ex.GetType().Name}: {ex.Message}", null),
    };

    private static string Describe(Exception ex)
    {
        var (_, message, _) = Classify(ex);
        return message;
    }
}
