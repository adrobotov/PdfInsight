using System.Net.Http.Json;
using System.Text.Json;

namespace PdfInsight.Core.Vlm;

/// <summary>Raised when the local llama-server cannot serve a request.</summary>
public sealed class VlmUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Client for a llama.cpp <c>llama-server</c> instance exposing the
/// OpenAI-compatible <c>/v1/chat/completions</c> endpoint with vision input.
/// </summary>
public sealed class VlmClient
{
    private readonly HttpClient _http;
    private readonly VlmOptions _options;

    public VlmClient(HttpClient http, VlmOptions options)
    {
        _http = http;
        _options = options;

        // The client owns its per-request deadline so it behaves the same no matter
        // which composition root built it; the HttpClient default (100 s) would
        // otherwise cut CPU inference short.
        http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
    }

    /// <summary>Cheap readiness probe against llama-server's <c>/health</c>.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _http.GetAsync("/health", cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The probe hit the client timeout; treat the server as unavailable.
            // A caller-initiated cancellation is not caught here and propagates.
            return false;
        }
    }

    /// <summary>Sends one PNG plus an instruction and returns the model's text answer.</summary>
    public async Task<string> ExtractAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            model = _options.Model,
            temperature = _options.Temperature,
            max_tokens = _options.MaxTokens,
            messages = new object[]
            {
                new { role = "system", content = VlmPrompts.SystemRole },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "image_url",
                            image_url = new { url = $"data:image/png;base64,{Convert.ToBase64String(png)}" },
                        },
                        new { type = "text", text = instruction },
                    },
                },
            },
        };

        var maxAttempts = Math.Max(1, _options.MaxAttempts);
        Exception? lastError = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HttpResponseMessage response;
            try
            {
                response = await _http.PostAsJsonAsync("/v1/chat/completions", payload, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                // Connection-level failure (server restarting, socket reset): retry while attempts remain.
                lastError = new VlmUnavailableException($"llama-server request failed: {ex.Message}", ex);
                if (attempt < maxAttempts)
                {
                    await DelayAsync(cancellationToken);
                    continue;
                }

                throw lastError;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The request hit the client timeout, not a caller cancellation.
                throw new TimeoutException($"llama-server did not respond within {_options.TimeoutSeconds} s.");
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    return await ReadContentAsync(response, _options.MaxResponseBodyBytes, cancellationToken);
                }

                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var statusCode = (int)response.StatusCode;
                lastError = new VlmUnavailableException($"llama-server returned {statusCode}: {Trim(body)}");

                // 5xx is a server-side hiccup worth retrying; 4xx will not fix itself.
                if (statusCode >= 500 && attempt < maxAttempts)
                {
                    await DelayAsync(cancellationToken);
                    continue;
                }

                throw lastError;
            }
        }

        throw lastError ?? new VlmUnavailableException("llama-server request failed.");
    }

    private static async Task<string> ReadContentAsync(HttpResponseMessage response, long maxBodyBytes, CancellationToken cancellationToken)
    {
        // Guard against a huge or malicious response: read only up to the limit.
        using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var ms = new MemoryStream(Math.Max(1024, (int)Math.Min(maxBodyBytes, 64 * 1024 * 1024)));
        var buffer = new byte[81920];
        int totalRead = 0;
        int read;
        while ((read = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (totalRead + read > maxBodyBytes)
            {
                throw new VlmUnavailableException($"llama-server response exceeds {maxBodyBytes} bytes.");
            }
            await ms.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;
        }

        var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var root = document.RootElement;

        // Some llama-server builds answer 200 with an error object; surface it instead of
        // reporting a confusing "unexpected response".
        if (root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("error", out var error))
        {
            throw new VlmUnavailableException($"llama-server error: {Trim(error.GetRawText())}");
        }

        try
        {
            return root
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;
        }
        catch (KeyNotFoundException)
        {
            throw new VlmUnavailableException(
                $"Unexpected llama-server response: {Trim(json)}");
        }
    }

    private Task DelayAsync(CancellationToken cancellationToken) =>
        _options.RetryDelayMs > 0
            ? Task.Delay(_options.RetryDelayMs, cancellationToken)
            : Task.CompletedTask;

    private static string Trim(string value) =>
        value.Length <= 400 ? value : value[..400] + "…";
}