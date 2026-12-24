using System.Net;
using System.Text;
using System.Text.Json;

namespace PdfInsight.Extract;

/// <summary>
/// Small MCP HTTP client for extract-book. Performs the stateful <c>initialize</c>
/// handshake, retries transient failures (5xx / network errors) with exponential
/// backoff, recreates the session when the server answers 404/401 to a tool call,
/// and parses both JSON and SSE responses (including multi-line <c>data:</c> fields).
/// </summary>
public sealed class McpHttpClient(
    HttpClient http,
    string endpoint,
    string? apiKey,
    int maxAttempts = 3,
    TimeSpan? baseDelay = null)
{
    private readonly int _maxAttempts = Math.Max(1, maxAttempts);
    private readonly TimeSpan _baseDelay = baseDelay ?? TimeSpan.FromMilliseconds(500);
    private string? _sessionId;

    public string? SessionId => _sessionId;

    /// <summary>Performs the initialize handshake and stores the session id (if any).</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        using var response = await SendWithRetryAsync(CreateInitializeRequest, cancellationToken);
        _sessionId = response.Headers.TryGetValues("Mcp-Session-Id", out var values)
            ? values.FirstOrDefault()
            : null;

        if (!string.IsNullOrEmpty(_sessionId))
        {
            using var notify = await SendWithRetryAsync(
                () => CreateNotificationRequest(_sessionId),
                cancellationToken);
        }
    }

    /// <summary>Calls an MCP tool and returns its text payload.</summary>
    public async Task<string> CallToolAsync(string tool, object arguments, CancellationToken cancellationToken = default)
    {
        var sessionRetried = false;
        while (true)
        {
            using var response = await SendWithRetryAsync(
                () => CreateToolRequest(tool, arguments, _sessionId),
                cancellationToken);

            // An expired or unknown session is answered with 404/401: re-run the
            // handshake once and repeat the call.
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized && !sessionRetried)
            {
                sessionRetried = true;
                await InitializeAsync(cancellationToken);
                continue;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"tool '{tool}' failed with HTTP {(int)response.StatusCode}: {Truncate(body)}");
            }

            return ParseToolResult(tool, body);
        }
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(
        Func<HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken)
    {
        var delay = _baseDelay;
        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage? response = null;
            try
            {
                using var request = requestFactory();
                response = await http.SendAsync(request, cancellationToken);
                if (!IsTransient(response.StatusCode) || attempt >= _maxAttempts)
                {
                    return response;
                }
            }
            catch (HttpRequestException) when (attempt < _maxAttempts)
            {
                response?.Dispose();
            }

            response?.Dispose();
            await Task.Delay(delay, cancellationToken);
            delay = TimeSpan.FromMilliseconds(Math.Max(1, delay.TotalMilliseconds * 2));
        }
    }

    private static bool IsTransient(HttpStatusCode status) => (int)status >= 500;

    private HttpRequestMessage CreateInitializeRequest()
    {
        var payload = new
        {
            jsonrpc = "2.0",
            id = 0,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2025-06-18",
                capabilities = new { },
                clientInfo = new { name = "extract-book", version = "1.0" },
            },
        };
        return CreateJsonRequest(payload, sessionId: null);
    }

    private HttpRequestMessage CreateNotificationRequest(string sessionId) =>
        CreateJsonRequest(
            new { jsonrpc = "2.0", method = "notifications/initialized" },
            sessionId);

    private HttpRequestMessage CreateToolRequest(string tool, object arguments, string? sessionId)
    {
        var payload = new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new { name = tool, arguments },
        };
        return CreateJsonRequest(payload, sessionId);
    }

    private HttpRequestMessage CreateJsonRequest(object payload, string? sessionId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (!string.IsNullOrEmpty(sessionId))
        {
            request.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        }

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
        }

        return request;
    }

    private static string ParseToolResult(string tool, string body)
    {
        var payloads = body.Contains("data:", StringComparison.Ordinal)
            ? SseParser.ParseEvents(body)
            : [body];

        foreach (var payload in payloads)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(payload);
            }
            catch (JsonException)
            {
                continue;
            }

            using (document)
            {
                var root = document.RootElement;
                if (root.TryGetProperty("error", out var error))
                {
                    throw new InvalidOperationException($"MCP error for '{tool}': {error}");
                }

                if (!root.TryGetProperty("result", out var result))
                {
                    continue;
                }

                if (result.TryGetProperty("isError", out var isError) && isError.GetBoolean())
                {
                    var message = result.TryGetProperty("content", out var content) &&
                                  content.ValueKind == JsonValueKind.Array &&
                                  content.GetArrayLength() > 0
                        ? content[0].GetProperty("text").GetString()
                        : "unknown error";
                    throw new InvalidOperationException($"tool '{tool}' errored: {message}");
                }

                return result.GetProperty("content")[0].GetProperty("text").GetString() ?? string.Empty;
            }
        }

        throw new InvalidOperationException($"Unexpected response for '{tool}': {Truncate(body)}");
    }

    private static string Truncate(string value) => value.Length <= 400 ? value : value[..400] + "…";
}