using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace PdfInsight.Core.Vlm;

/// <summary>
/// Client for Ollama's generate API with vision support.
/// Ollama provides a simpler API than llama-server's OpenAI-compatible endpoint.
/// </summary>
public sealed class OllamaVlmEngine : IVlmEngine
{
    private readonly HttpClient _http;
    private readonly VlmOptions _options;
    private readonly ILogger<OllamaVlmEngine> _logger;

    public OllamaVlmEngine(HttpClient http, VlmOptions options, ILogger<OllamaVlmEngine> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;

        http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
    }

    /// <summary>Checks if Ollama is available by probing the /api/version endpoint.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(Math.Max(1, _options.HealthTimeoutSeconds)));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

        try
        {
            using var response = await _http.GetAsync("/api/version", linked.Token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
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
    /// Sends one PNG plus an instruction and returns the text together with token usage.
    /// Ollama's API is simpler than llama-server's and doesn't provide logprobs.
    /// </summary>
    public async Task<VlmResponse> ExtractDetailedAsync(byte[] png, string instruction, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            model = _options.Model,
            prompt = instruction,
            images = new[] { Convert.ToBase64String(png) },
            stream = false,
            options = new
            {
                temperature = _options.Temperature,
                num_predict = _options.MaxTokens,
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
                response = await _http.PostAsJsonAsync("/api/generate", payload, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                lastError = new VlmUnavailableException($"Ollama request failed: {ex.Message}", ex);
                if (attempt < maxAttempts)
                {
                    await Task.Delay(ComputeBackoff(attempt), cancellationToken);
                    continue;
                }
                throw;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"Ollama did not respond within {_options.TimeoutSeconds} s.");
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    return await ReadResponseAsync(response, _options.MaxResponseBodyBytes, cancellationToken);
                }

                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var statusCode = (int)response.StatusCode;
                lastError = new VlmUnavailableException($"Ollama returned {statusCode}: {Trim(body)}");

                if (statusCode >= 500 && attempt < maxAttempts)
                {
                    await Task.Delay(ComputeBackoff(attempt), cancellationToken);
                    continue;
                }

                throw lastError;
            }
        }

        throw lastError ?? new VlmUnavailableException("Ollama request failed after all attempts.");
    }

    private async Task<VlmResponse> ReadResponseAsync(
        HttpResponseMessage response,
        long maxBodyBytes,
        CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        var totalRead = 0;
        int read;

        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (totalRead + read > maxBodyBytes)
            {
                throw new VlmUnavailableException($"Ollama response exceeds {maxBodyBytes} bytes.");
            }
            await ms.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;
        }

        var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        // Ollama returns: { "response": "...", "done": true, "prompt_eval_count": N, "eval_count": N }
        var text = root.TryGetProperty("response", out var responseElement)
            ? responseElement.GetString() ?? string.Empty
            : string.Empty;

        long? inputTokens = null;
        long? outputTokens = null;

        if (root.TryGetProperty("prompt_eval_count", out var promptCount))
        {
            inputTokens = promptCount.GetInt64();
        }
        if (root.TryGetProperty("eval_count", out var evalCount))
        {
            outputTokens = evalCount.GetInt64();
        }

        return new VlmResponse(text, null)
        {
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            TotalTokens = inputTokens.HasValue && outputTokens.HasValue
                ? inputTokens.Value + outputTokens.Value
                : null,
        };
    }

    private static TimeSpan ComputeBackoff(int attempt)
    {
        // Exponential backoff: 500ms, 1s, 2s, 4s, etc.
        var delay = Math.Pow(2, attempt - 1) * 500;
        return TimeSpan.FromMilliseconds(Math.Min(delay, 5000));
    }

    private static string Trim(string text, int maxLength = 500)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
        {
            return text;
        }
        return text.Substring(0, maxLength) + "...";
    }
}