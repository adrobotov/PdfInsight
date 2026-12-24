using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

namespace PdfInsight.Core.Vlm;

/// <summary>Raised when the local llama-server cannot serve a request.</summary>
public sealed class VlmUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A VLM completion: the transcribed text plus the average token logprob when the
/// server was asked for logprobs (CORE-15). <see cref="AverageLogprob"/> is null when
/// the server did not return logprobs.
/// </summary>
public sealed record VlmResponse(string Text, double? AverageLogprob)
{
    /// <summary>Input tokens used (when available from the server).</summary>
    public long? InputTokens { get; init; }

    /// <summary>Output tokens generated (when available from the server).</summary>
    public long? OutputTokens { get; init; }

    /// <summary>Total tokens used (when available from the server).</summary>
    public long? TotalTokens { get; init; }
}

/// <summary>
/// Client for a llama.cpp <c>llama-server</c> instance exposing the
/// OpenAI-compatible <c>/v1/chat/completions</c> endpoint with vision input.
/// </summary>
public sealed class VlmClient : IVlmEngine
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
        // The probe has its own short deadline: the shared HttpClient timeout is
        // sized for full-page inference and would otherwise make a hung server
        // look alive for minutes.
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(Math.Max(1, _options.HealthTimeoutSeconds)));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        try
        {
            using var response = await _http.GetAsync("/health", linked.Token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The probe hit its own deadline; treat the server as unavailable.
            // A caller-initiated cancellation is not caught here and propagates.
            return false;
        }
    }

    /// <summary>Sends one PNG plus an instruction and returns the model's text answer.</summary>
    public async Task<string> ExtractAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var response = await ExtractDetailedAsync(png, instruction, cancellationToken);
        return response.Text;
    }

    /// <summary>
    /// Sends one PNG plus an instruction and returns the text together with the average
    /// token logprob (when available). Used by hybrid repair to temper the confidence of
    /// a repaired block when the model is unsure of its own reading.
    /// </summary>
    public async Task<VlmResponse> ExtractDetailedAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            model = _options.Model,
            temperature = _options.Temperature,
            max_tokens = _options.MaxTokens,
            logprobs = _options.RequestLogprobs,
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
                    await Task.Delay(ComputeBackoff(attempt), cancellationToken);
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
                    // Honour Retry-After when the server sends a sane value; otherwise
                    // fall back to exponential backoff with jitter.
                    var retryAfter = RetryAfterDelay(response, TimeSpan.FromMilliseconds(_options.RetryMaxDelayMs));
                    await Task.Delay(retryAfter ?? ComputeBackoff(attempt), cancellationToken);
                    continue;
                }

                throw lastError;
            }
        }

        throw lastError ?? new VlmUnavailableException("llama-server request failed.");
    }

    private async Task<VlmResponse> ReadContentAsync(HttpResponseMessage response, long maxBodyBytes, CancellationToken cancellationToken)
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
            var choice = root.GetProperty("choices")[0];

            // finish_reason=length means the answer was cut off by max_tokens: returning
            // a partial page as if it were complete would silently corrupt the result.
            var finishReason = choice.TryGetProperty("finish_reason", out var reason) ? reason.GetString() : null;
            if (string.Equals(finishReason, "length", StringComparison.OrdinalIgnoreCase))
            {
                throw new VlmUnavailableException(
                    $"llama-server stopped at max_tokens ({_options.MaxTokens}); the answer is truncated. " +
                    "Increase Vlm:MaxTokens or split the page.");
            }

            var text = choice
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;

            // Try to extract usage information if present (OpenAI-compatible format)
            long? inputTokens = null;
            long? outputTokens = null;
            long? totalTokens = null;

            if (root.TryGetProperty("usage", out var usage))
            {
                if (usage.TryGetProperty("prompt_tokens", out var prompt))
                {
                    inputTokens = prompt.GetInt64();
                }
                if (usage.TryGetProperty("completion_tokens", out var completion))
                {
                    outputTokens = completion.GetInt64();
                }
                if (usage.TryGetProperty("total_tokens", out var total))
                {
                    totalTokens = total.GetInt64();
                }
            }

            return new VlmResponse(text, TryReadAverageLogprob(choice))
            {
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                TotalTokens = totalTokens,
            };
        }
        catch (KeyNotFoundException)
        {
            throw new VlmUnavailableException(
                $"Unexpected llama-server response: {Trim(json)}");
        }
    }

    /// <summary>
    /// Reads the average token logprob from an OpenAI-style completion when the server
    /// returned <c>logprobs.content[].logprob</c>. Returns null when absent.
    /// </summary>
    private static double? TryReadAverageLogprob(JsonElement choice)
    {
        if (!choice.TryGetProperty("logprobs", out var logprobs) ||
            logprobs.ValueKind != System.Text.Json.JsonValueKind.Object ||
            !logprobs.TryGetProperty("content", out var content) ||
            content.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            return null;
        }

        var sum = 0.0;
        var count = 0;
        foreach (var token in content.EnumerateArray())
        {
            if (token.TryGetProperty("logprob", out var logprob) &&
                logprob.ValueKind == System.Text.Json.JsonValueKind.Number)
            {
                sum += logprob.GetDouble();
                count++;
            }
        }

        return count == 0 ? null : sum / count;
    }

    /// <summary>
    /// Exponential backoff with up to 20% jitter, capped at <see cref="VlmOptions.RetryMaxDelayMs"/>.
    /// Jitter prevents synchronized retries when several clients share one VLM.
    /// </summary>
    private TimeSpan ComputeBackoff(int attempt)
    {
        if (_options.RetryDelayMs <= 0 || _options.RetryMaxDelayMs <= 0)
        {
            return TimeSpan.Zero;
        }

        var baseDelay = _options.RetryDelayMs * Math.Pow(2, attempt - 1);
        var capped = Math.Min(baseDelay, _options.RetryMaxDelayMs);
        var jitter = capped * 0.2 * Random.Shared.NextDouble();
        return TimeSpan.FromMilliseconds(capped + jitter);
    }

    /// <summary>
    /// Parses <c>Retry-After</c> (seconds or HTTP-date). Returns null when the header is
    /// missing, unparsable or exceeds <paramref name="maxDelay"/> — the caller then uses
    /// its own backoff instead of waiting for an arbitrarily long server-imposed pause.
    /// </summary>
    private static TimeSpan? RetryAfterDelay(HttpResponseMessage response, TimeSpan maxDelay)
    {
        if (!response.Headers.TryGetValues("Retry-After", out var values))
        {
            return null;
        }

        var raw = values.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (double.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
        {
            var delay = TimeSpan.FromSeconds(seconds);
            return delay <= maxDelay ? delay : null;
        }

        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            var delay = date - DateTimeOffset.UtcNow;
            return delay > TimeSpan.Zero && delay <= maxDelay ? delay : null;
        }

        return null;
    }

    private static string Trim(string value) =>
        value.Length <= 400 ? value : value[..400] + "…";
}